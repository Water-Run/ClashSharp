using System.Text;
using System.Text.Json;
using ClashSharp.Distribution;
using ClashSharp.Installer.Contracts;
using ClashSharp.Installer.Windows.Execution;
using ClashSharp.Installer.Windows.Packages;
using Windows.ApplicationModel;

namespace ClashSharp.Installer.Windows.Tests;

public sealed class WindowsStoreRegistrationTests
{
    private static StoreProduct Preview => MicrosoftStoreCatalog.Current.Preview;
    private static StoreProduct Reserved => new("Sample.LocalStore", "CN=Sample", "Sample",
        "Sample.LocalStore_040afsa2n4qpw", "9TEST0000000", false);

    [Theory]
    [InlineData(false, PackageSignatureKind.Store, true, false)]
    [InlineData(false, PackageSignatureKind.Store, false, false)]
    [InlineData(false, PackageSignatureKind.Store, true, true)]
    [InlineData(true, PackageSignatureKind.Developer, true, false)]
    [InlineData(true, PackageSignatureKind.Enterprise, true, false)]
    public void OnlyExactProductAndSignatureAreRecognized(bool preview, PackageSignatureKind signature, bool healthy, bool stub)
    {
        StoreProduct product = preview ? Preview : Reserved;
        WindowsPackageRegistration entry = Registration(product) with
        {
            SignatureKind = signature,
            IsHealthy = healthy,
            IsStub = stub,
        };
        var packages = new Packages(product, [entry with { IsResourcePackage = true }, entry]);

        InstallerStoreRegistration? result = WindowsStoreRegistrationInspector.Inspect(packages, string.Empty, CancellationToken.None);

        Assert.Equal(new InstallerStoreRegistration("1.1.200.34", healthy && !stub, preview), result);
        Assert.Equal((string.Empty, product.PackageFamilyName), Assert.Single(packages.Queries));
    }

    [Fact]
    public void DisabledOrAbsentListingCannotClaimUnknownFamilies()
    {
        var packages = new Packages(Reserved, []) { StoreIdentities = [] };
        Assert.Null(WindowsStoreRegistrationInspector.Inspect(packages, string.Empty, CancellationToken.None));
        Assert.Throws<InstallerProtocolException>(() =>
            WindowsStoreRegistrationInspector.Inspect(packages, "S-1-5-18", CancellationToken.None));
        Assert.Empty(packages.Queries);
        var absent = new Packages(Reserved, []);
        Assert.Null(WindowsStoreRegistrationInspector.Inspect(absent, "S-1-5-21-100-200-300-1001", CancellationToken.None));
        Assert.Equal(("S-1-5-21-100-200-300-1001", Reserved.PackageFamilyName), Assert.Single(absent.Queries));
    }

    [Theory]
    [InlineData("name")]
    [InlineData("publisher")]
    [InlineData("publisher-id")]
    [InlineData("family")]
    [InlineData("full-name")]
    [InlineData("architecture")]
    [InlineData("developer")]
    [InlineData("enterprise")]
    [InlineData("none")]
    [InlineData("framework")]
    [InlineData("optional")]
    [InlineData("unpacked")]
    [InlineData("resource")]
    [InlineData("bundle")]
    [InlineData("resource-id")]
    [InlineData("duplicate")]
    [InlineData("null")]
    [InlineData("preview-store-signed")]
    public void UnverifiedOrAmbiguousIdentityStopsInspection(string change)
    {
        StoreProduct product = change == "preview-store-signed" ? Preview : Reserved;
        WindowsPackageRegistration valid = Registration(product);
        WindowsPackageRegistration[] registrations = change switch
        {
            "name" => [valid with { Name = "ClashSharp" }],
            "publisher" => [valid with { Publisher = "CN=Other" }],
            "publisher-id" => [valid with { PublisherId = "other" }],
            "family" => [valid with { PackageFamilyName = "another" }],
            "full-name" => [valid with { PackageFullName = "not-verified" }],
            "architecture" => [valid with { Architecture = "arm64" }],
            "developer" => [valid with { SignatureKind = PackageSignatureKind.Developer }],
            "enterprise" => [valid with { SignatureKind = PackageSignatureKind.Enterprise }],
            "none" => [valid with { SignatureKind = PackageSignatureKind.None }],
            "framework" => [valid with { IsFramework = true }],
            "optional" => [valid with { IsOptional = true }],
            "unpacked" => [valid with { IsDevelopmentMode = true }],
            "resource" => [valid with { IsResourcePackage = true }],
            "bundle" => [valid with { IsBundle = true }],
            "resource-id" => [valid with { ResourceId = "data" }],
            "duplicate" => [valid, valid],
            "null" => [null!],
            "preview-store-signed" => [valid],
            _ => throw new ArgumentOutOfRangeException(nameof(change)),
        };
        var packages = new Packages(product, registrations);
        var error = Assert.Throws<InstallerProtocolException>(() =>
            WindowsStoreRegistrationInspector.Inspect(packages, string.Empty, CancellationToken.None));
        Assert.Equal("installer.package.store_identity_invalid", error.DiagnosticCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("value#anchor")]
    [InlineData("9TEST000000x")]
    [InlineData("../../secret")]
    [InlineData("9TEST0000000?extra=1")]
    public void InvalidListingCannotBecomeNavigation(string? id)
    {
        StoreProduct invalid = Reserved with { ProductId = id, Published = true };
        Assert.Null(invalid.Listing);
        Assert.Null(invalid.StoreUri);
        Assert.Throws<InvalidDataException>(() => Parse(new(1, Preview, invalid)));
    }

    [Fact]
    public void PreviewCannotBePublishedOrShareIdentityWithReservedPackage()
    {
        Assert.Null(Preview.Listing);
        Assert.Equal(Reserved, Parse(new(1, Preview, Reserved)).Product);
        Assert.Throws<InvalidDataException>(() => Parse(new(1, Preview with { Published = true }, null)));
        Assert.Throws<InvalidDataException>(() => Parse(new(2, Preview, null)));
        Assert.Throws<InvalidDataException>(() => Parse(new(1, Preview, Preview with { ProductId = Reserved.ProductId })));
        Assert.Throws<InvalidDataException>(() => Parse(new(1, Preview, Reserved with { Publisher = Preview.Publisher })));
        Assert.Throws<InvalidDataException>(() => Parse(new(1, Preview, Reserved with { PackageFamilyName = "unbound" })));
        Assert.Throws<InvalidDataException>(() => Parse(new(1, Preview, Reserved with { PackageFamilyName = "Sample.LocalStore_040afsa2n4qpx" })));
        Assert.Throws<InvalidDataException>(() => Parse(new(1, Preview, Reserved with { Publisher = "CN=sample" })));
        using MemoryStream doubled = new(Encoding.UTF8.GetBytes("""{"schemaVersion":1,"schemaVersion":1}"""));
        Assert.Throws<JsonException>(() => MicrosoftStoreCatalog.Read(doubled));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task PublicListingUsesOnlyNativeProductAndHttpsFallback(bool opensNative, bool throws)
    {
        List<Uri> opened = [];
        var links = new WindowsInstallerDistributionLinks(Reserved with { Published = true }, uri =>
        {
            opened.Add(uri);
            if (throws && opened.Count == 1) { throw new InvalidOperationException(); }
            return Task.FromResult(opensNative || opened.Count > 1);
        });

        Assert.True(await links.OpenListingAsync(CancellationToken.None));
        Assert.Equal(opensNative ? 1 : 2, opened.Count);
        Assert.Equal("ms-windows-store://pdp/?ProductId=9TEST0000000", opened[0].OriginalString);
        if (!opensNative) { Assert.Equal("https://apps.microsoft.com/detail/9TEST0000000", opened[1].OriginalString); }
    }

    [Fact]
    public async Task UnpublishedProductStillAllowsSettingsButNeverOpensAPlaceholder()
    {
        List<Uri> opened = [];
        var links = new WindowsInstallerDistributionLinks(Reserved, uri =>
        {
            opened.Add(uri);
            return Task.FromResult(true);
        });
        Assert.False(links.HasPublishedListing);
        Assert.False(await links.OpenListingAsync(CancellationToken.None));
        Assert.True(await links.OpenInstalledAppsAsync(CancellationToken.None));
        Assert.Equal("ms-settings:appsfeatures", Assert.Single(opened).OriginalString);

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => links.OpenInstalledAppsAsync(cancellation.Token));
        Assert.Single(opened);
    }

    private static MicrosoftStoreCatalog Parse(MicrosoftStoreCatalog catalog)
    {
        using MemoryStream bytes = new(JsonSerializer.SerializeToUtf8Bytes(catalog, JsonSerializerOptions.Web));
        return MicrosoftStoreCatalog.Read(bytes);
    }

    private static WindowsPackageRegistration Registration(StoreProduct product)
    {
        string publisherId = product.PackageFamilyName[^13..];
        return new(product.Name, product.Publisher, publisherId, "1.1.200.34", "x64", string.Empty,
            $"{product.Name}_1.1.200.34_x64__{publisherId}", product.PackageFamilyName, true,
            false, false, false, false, false, false)
        {
            SignatureKind = PackageSignatureKind.Store,
        };
    }

    private sealed class Packages(StoreProduct product, IReadOnlyList<WindowsPackageRegistration> entries) : IWindowsPackageManagerFacade
    {
        internal List<(string Sid, string Family)> Queries { get; } = [];
        public IReadOnlyList<StoreProduct> StoreIdentities { get; init; } = [product];

        public IReadOnlyList<WindowsPackageRegistration> FindPackagesForUser(string userSecurityId, string packageFamilyName)
        {
            Queries.Add((userSecurityId, packageFamilyName));
            return entries;
        }

        public Task DeployAsync(WindowsPackageDeploymentRequest request) => throw new NotSupportedException();

        public Task RemoveAsync(string packageFullName) => throw new NotSupportedException();
    }
}
