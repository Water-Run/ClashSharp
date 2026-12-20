using System.Net;
using System.Net.Http.Headers;
using System.Text;
using ClashSharp.Service;
using ClashSharp.ViewModel;

namespace ClashSharp.Tests.Unit.Services;

/// <summary>Tests the bounded, read-only GitHub release checker.</summary>
public sealed class GitHubReleaseUpdateCheckerTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StalledResponseBody_UsesTheRequestDeadlineAndReleasesTheQueue(bool useCache)
    {
        int calls = 0;
        using StubHandler handler = new(_ =>
        {
            ++calls;
            return calls == (useCache ? 2 : 1)
                ? new(HttpStatusCode.OK) { Content = new StreamContent(new StalledReadStream()) }
                : JsonResponse("""{ "tag_name": "v2.0.0" }""");
        });
        using HttpClient client = new(handler) { Timeout = TimeSpan.FromMilliseconds(60) };
        GitHubReleaseUpdateChecker checker = new(client, "1.0.0");
        ApplicationUpdateCheckResult? cached = useCache ? await checker.CheckAsync(CancellationToken.None) : null;

        ApplicationUpdateCheckResult timedOut = await checker.CheckAsync(CancellationToken.None).WaitAsync(TestTimeouts.Completion);

        Assert.Equal(cached?.Availability ?? ApplicationUpdateAvailability.Unavailable, timedOut.Availability);
        Assert.Equal(ApplicationUpdateAvailability.UpdateAvailable,
            (await checker.CheckAsync(CancellationToken.None).WaitAsync(TestTimeouts.Completion)).Availability);
    }

    [Fact]
    public async Task StalledResponseBody_PreservesCallerCancellation()
    {
        using StubHandler handler = new(_ => new(HttpStatusCode.OK) { Content = new StreamContent(new StalledReadStream()) });
        using HttpClient client = new(handler);
        GitHubReleaseUpdateChecker checker = new(client, "1.0.0");
        using CancellationTokenSource caller = new(TimeSpan.FromMilliseconds(60));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => checker.CheckAsync(caller.Token).WaitAsync(TestTimeouts.Completion));
    }

    [Fact]
    public async Task CheckAsync_NewerStableTag_UsesOnlyFixedEndpointAndReportsUpdate()
    {
        Uri? requestUri = null;
        ProductInfoHeaderValue? userAgent = null;
        using StubHandler handler = new(request =>
        {
            requestUri = request.RequestUri;
            userAgent = request.Headers.UserAgent.Single();
            return JsonResponse("""
                {
                  "tag_name": "v1.2.3",
                  "draft": false,
                  "prerelease": false,
                  "html_url": "https://attacker.invalid/installer.exe",
                  "assets": [{ "browser_download_url": "https://attacker.invalid/payload.exe" }]
                }
                """);
        });
        using HttpClient client = new(handler);
        GitHubReleaseUpdateChecker checker = new(client, "1.2.2.0");

        ApplicationUpdateCheckResult result = await checker.CheckAsync(CancellationToken.None);

        Assert.Equal(ApplicationUpdateAvailability.UpdateAvailable, result.Availability);
        Assert.Equal("1.2.3", result.LatestVersion);
        Assert.Equal(GitHubReleaseUpdateChecker.LatestReleaseApiUri, requestUri);
        Assert.Equal("ClashSharp/1.2.2", userAgent?.ToString());
        Assert.Equal("https://github.com/Water-Run/ClashSharp/releases/latest", GitHubReleaseUpdateChecker.LatestReleasePageUri.ToString());
    }

    [Theory]
    [InlineData("v1.2.3", "1.2.3.0", "Current")]
    [InlineData("1.2.2", "1.2.3.0", "Current")]
    [InlineData("v2.0.0+build.4", "1.9.9.0", "UpdateAvailable")]
    [InlineData("v2.0.0-beta.1", "1.9.9.0", "Unavailable")]
    [InlineData("latest", "1.9.9.0", "Unavailable")]
    public async Task CheckAsync_StableVersionComparison_IsDeterministic(
        string tag,
        string currentVersion,
        string expected)
    {
        using StubHandler handler = new(_ => JsonResponse($$"""
            { "tag_name": "{{tag}}", "draft": false, "prerelease": false }
            """));
        using HttpClient client = new(handler);
        GitHubReleaseUpdateChecker checker = new(client, currentVersion);

        ApplicationUpdateCheckResult result = await checker.CheckAsync(CancellationToken.None);

        Assert.Equal(expected, result.Availability.ToString());
    }

    [Fact]
    public async Task SimulatedRelease_PublishRevalidateWithdrawAndRepublish_TracksOnlyTheLiveRelease()
    {
        int step = 0;
        using StubHandler handler = new(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal(GitHubReleaseUpdateChecker.LatestReleaseApiUri, request.RequestUri);
            Assert.Equal(step switch
            {
                1 => "\"stable-100\"",
                2 or 3 => "\"stable-101\"",
                _ => null,
            }, request.Headers.IfNoneMatch.SingleOrDefault()?.Tag);
            return step++ switch
            {
                0 => Published("v1.0.0", "stable-100"),
                1 => Published("v1.0.1", "stable-101"),
                2 => new HttpResponseMessage(HttpStatusCode.NotModified),
                3 => new HttpResponseMessage(HttpStatusCode.NotFound),
                4 => Published("v1.0.10", "stable-110"),
                _ => throw new InvalidOperationException("Unexpected request."),
            };
        });
        using HttpClient client = new(handler);
        GitHubReleaseUpdateChecker checker = new(client, "1.0.0.0");

        Assert.Equal(ApplicationUpdateAvailability.Current, (await checker.CheckAsync(default)).Availability);
        ApplicationUpdateCheckResult published = await checker.CheckAsync(default);
        Assert.Equal("1.0.1", published.LatestVersion);
        Assert.Equal(published, await checker.CheckAsync(default));
        Assert.Equal(ApplicationUpdateAvailability.Unavailable, (await checker.CheckAsync(default)).Availability);
        Assert.Equal("1.0.10", (await checker.CheckAsync(default)).LatestVersion);

        static HttpResponseMessage Published(string tag, string etag)
        {
            HttpResponseMessage response = JsonResponse($$"""
                {"tag_name":"{{tag}}","draft":false,"prerelease":false,
                 "assets":[{"name":"ClashSharp-win-x64.zip"},{"name":"SHA256SUMS.txt"}]}
                """);
            response.Headers.ETag = new EntityTagHeaderValue($"\"{etag}\"");
            return response;
        }
    }

    [Theory]
    [InlineData("""{"tag_name":"v4.0.0","draft":true}""")]
    [InlineData("""{"tag_name":"v4.0.0","prerelease":true}""")]
    [InlineData("""{"tag_name":"v4.0.0","draft":"true"}""")]
    [InlineData("""{"tag_name":"v4.0.0","prerelease":null}""")]
    [InlineData("""{"tag_name":"v4.0.0","draft":true,"draft":false}""")]
    [InlineData("""{"tag_name":"v1.0.0","tag_name":"v4.0.0"}""")]
    [InlineData("""{"tag_name":"v4.0.0\uD800"}""")]
    [InlineData("""{"tag_name":"v4.0.0\u0000"}""")]
    [InlineData("""{"tag_name":"v4.0.0\n"}""")]
    [InlineData("""{"tag_name":" v4.0.0"}""")]
    [InlineData("""{"tag_name":"v4.0.0+build..1"}""")]
    [InlineData("""{"tag_name":"v4.0.0""")]
    public async Task InvalidOrNonStableRelease_IsUnavailableAndDoesNotPoisonRetry(string payload)
    {
        int calls = 0;
        using StubHandler handler = new(_ => JsonResponse(++calls == 1
            ? payload
            : """{"tag_name":"v1.0.1","draft":false,"prerelease":false}"""));
        using HttpClient client = new(handler);
        GitHubReleaseUpdateChecker checker = new(client, "1.0.0");

        Assert.Equal(ApplicationUpdateAvailability.Unavailable, (await checker.CheckAsync(default)).Availability);
        Assert.Equal("1.0.1", (await checker.CheckAsync(default)).LatestVersion);
    }

    [Theory]
    [InlineData(HttpStatusCode.Redirect)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.NotModified)]
    public async Task UnconfirmedCheck_DoesNotClaimCachedCurrentIsStillCurrent(HttpStatusCode status)
    {
        int calls = 0;
        using StubHandler handler = new(_ => ++calls == 1
            ? JsonResponse("""{"tag_name":"v1.0.0","draft":false,"prerelease":false}""")
            : new HttpResponseMessage(status));
        using HttpClient client = new(handler);
        GitHubReleaseUpdateChecker checker = new(client, "1.0.0");
        Assert.Equal(ApplicationUpdateAvailability.Current, (await checker.CheckAsync(default)).Availability);
        Assert.Equal(ApplicationUpdateAvailability.Unavailable, (await checker.CheckAsync(default)).Availability);
    }

    [Theory]
    [InlineData("\"other\"")]
    [InlineData("malformed")]
    [InlineData("*")]
    [InlineData("\"stable\", \"other\"")]
    public async Task ConflictingValidator_DropsTheObsoleteReleaseAndRetriesWithoutConditions(string conflictingTag)
    {
        int step = 0;
        using StubHandler handler = new(request =>
        {
            if (step == 0 || step > 2) { Assert.Empty(request.Headers.IfNoneMatch); }
            else { Assert.Equal("\"stable\"", Assert.Single(request.Headers.IfNoneMatch).Tag); }
            HttpResponseMessage response = step++ switch
            {
                0 => JsonResponse("""{"tag_name":"v2.0.0"}"""),
                1 or 2 => new(HttpStatusCode.NotModified),
                3 => new(HttpStatusCode.BadGateway),
                _ => JsonResponse("""{"tag_name":"v1.0.0"}"""),
            };
            if (step <= 3)
            {
                Assert.True(response.Headers.TryAddWithoutValidation("ETag",
                    step switch { 1 => "\"stable\"", 2 => "W/\"stable\"", _ => conflictingTag }));
            }
            return response;
        });
        using HttpClient client = new(handler);
        GitHubReleaseUpdateChecker checker = new(client, "1.0.0");
        Assert.Equal("2.0.0", (await checker.CheckAsync(default)).LatestVersion);
        Assert.Equal("2.0.0", (await checker.CheckAsync(default)).LatestVersion);
        Assert.Equal(ApplicationUpdateAvailability.Unavailable, (await checker.CheckAsync(default)).Availability);
        Assert.Equal(ApplicationUpdateAvailability.Unavailable, (await checker.CheckAsync(default)).Availability);
        Assert.Equal(ApplicationUpdateAvailability.Current, (await checker.CheckAsync(default)).Availability);
    }

    [Fact]
    public async Task CheckAsync_SecondRequest_UsesETagAndReusesCachedResultOnNotModified()
    {
        int callCount = 0;
        using StubHandler handler = new(request =>
        {
            callCount++;
            if (callCount == 1)
            {
                Assert.Empty(request.Headers.IfNoneMatch);
                HttpResponseMessage first = JsonResponse(
                    """{ "tag_name": "v2.0.0", "draft": false, "prerelease": false }""");
                first.Headers.ETag = new EntityTagHeaderValue("\"release-2\"");
                return first;
            }

            Assert.Equal("\"release-2\"", request.Headers.IfNoneMatch.Single().Tag);
            return new HttpResponseMessage(HttpStatusCode.NotModified);
        });
        using HttpClient client = new(handler);
        GitHubReleaseUpdateChecker checker = new(client, "1.0.0.0");

        ApplicationUpdateCheckResult first = await checker.CheckAsync(CancellationToken.None);
        ApplicationUpdateCheckResult second = await checker.CheckAsync(CancellationToken.None);

        Assert.Equal(first, second);
        Assert.Equal(ApplicationUpdateAvailability.UpdateAvailable, second.Availability);
        Assert.Equal(2, callCount);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task CheckAsync_GitHubFailure_DegradesToUnavailable(HttpStatusCode statusCode)
    {
        using StubHandler handler = new(_ => new HttpResponseMessage(statusCode));
        using HttpClient client = new(handler);
        GitHubReleaseUpdateChecker checker = new(client, "1.0.0.0");

        ApplicationUpdateCheckResult result = await checker.CheckAsync(CancellationToken.None);

        Assert.Equal(ApplicationUpdateAvailability.Unavailable, result.Availability);
    }

    [Fact]
    public async Task CheckAsync_OversizedPayload_IsRejectedBeforeParsing()
    {
        using StubHandler handler = new(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(new byte[(64 * 1024) + 1]),
        });
        using HttpClient client = new(handler);
        GitHubReleaseUpdateChecker checker = new(client, "1.0.0.0");

        ApplicationUpdateCheckResult result = await checker.CheckAsync(CancellationToken.None);

        Assert.Equal(ApplicationUpdateAvailability.Unavailable, result.Availability);
    }

    [Fact]
    public async Task CheckAsync_CachedSuccessSurvivesLaterRateLimit()
    {
        int callCount = 0;
        using StubHandler handler = new(_ => ++callCount == 1
            ? JsonResponse("""{ "tag_name": "v2.0.0" }""")
            : new HttpResponseMessage(HttpStatusCode.Forbidden));
        using HttpClient client = new(handler);
        GitHubReleaseUpdateChecker checker = new(client, "1.0.0.0");

        ApplicationUpdateCheckResult first = await checker.CheckAsync(CancellationToken.None);
        ApplicationUpdateCheckResult second = await checker.CheckAsync(CancellationToken.None);

        Assert.Equal(first, second);
        Assert.Equal(ApplicationUpdateAvailability.UpdateAvailable, second.Availability);
    }

    private static HttpResponseMessage JsonResponse(string json)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responseFactory)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(responseFactory(request));
        }
    }

    private sealed class StalledReadStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
