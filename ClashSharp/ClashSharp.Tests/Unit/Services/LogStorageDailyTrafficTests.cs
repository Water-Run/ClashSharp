using ClashSharp.Model;
using ClashSharp.Service;
using Microsoft.Data.Sqlite;

namespace ClashSharp.Tests.Unit.Services;

/// <summary>Verifies the index-backed daily traffic query returns exactly what the full grouping returns.</summary>
public sealed partial class LogStorageServiceTests
{
    private const string ReferenceDailyTrafficSql = """
        SELECT strftime('%Y-%m-%d', CreatedAtUnixTime, 'unixepoch', 'localtime') AS DayLabel,
               COALESCE(SUM(UploadBytes), 0), COALESCE(SUM(DownloadBytes), 0), COUNT(*), MAX(CreatedAtUnixTime) AS UpdatedAtUnixTime
        FROM TrafficSnapshots GROUP BY DayLabel ORDER BY UpdatedAtUnixTime DESC LIMIT $limit;
        """;

    /// <summary>
    /// Verifies daily rows match the full grouping for histories with dense days, multi-day gaps and
    /// sparse samples, across limits smaller and larger than the number of days with samples.
    /// </summary>
    [Theory]
    [InlineData(11)]
    [InlineData(23)]
    [InlineData(47)]
    [InlineData(101)]
    public async Task GetDailyTrafficRows_MatchesTheFullGroupingAcrossGapsAndLimits(int seed)
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, static () => "profile-a");
        storage.AppendLog("Info", "Daily", "initialize", null);
        Random random = new(seed);
        using (SqliteConnection connection = new($"Data Source={database.Path};Pooling=False"))
        {
            connection.Open();
            using SqliteTransaction transaction = connection.BeginTransaction();
            using SqliteCommand insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = "INSERT INTO TrafficSnapshots (CreatedAtUnixTime, UploadBytes, DownloadBytes) VALUES ($at, $up, $down);";
            SqliteParameter at = insert.Parameters.Add("$at", SqliteType.Integer);
            SqliteParameter up = insert.Parameters.Add("$up", SqliteType.Integer);
            SqliteParameter down = insert.Parameters.Add("$down", SqliteType.Integer);
            long day = 1_900_000_000;
            for (int index = 0; index < 60; index++)
            {
                day -= 86_400L * (random.Next(4) == 0 ? random.Next(2, 12) : 1);
                for (int sample = random.Next(1, 30); sample > 0; sample--)
                {
                    at.Value = day + random.Next(86_400);
                    up.Value = random.Next(1, 10_000);
                    down.Value = random.Next(1, 100_000);
                    insert.ExecuteNonQuery();
                }
            }

            transaction.Commit();
        }

        foreach (int limit in new[] { 1, 2, 7, 14, 30, 59, 60, 200 })
        {
            Assert.Equal(ReadReferenceDailyRows(database.Path, limit), storage.GetDailyTrafficRows(limit));
        }
    }

    /// <summary>
    /// Verifies a gap that leaves exactly <c>limit</c> days in the recent window, the oldest of them cut
    /// mid-day by the window start, falls back to the full grouping instead of reporting a partial day.
    /// </summary>
    [Fact]
    public async Task GetDailyTrafficRows_PartialOldestDayInTheWindowFallsBackToTheFullGrouping()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, static () => "profile-a");
        storage.AppendLog("Info", "Daily", "initialize", null);
        static long LocalTime(int daysBack, int hour) =>
            new DateTimeOffset(new DateTime(2030, 1, 20, hour, 0, 0, DateTimeKind.Local).AddDays(-daysBack)).ToUnixTimeSeconds();
        ExecuteSql(database.Path, $"""
            INSERT INTO TrafficSnapshots (CreatedAtUnixTime, UploadBytes, DownloadBytes) VALUES ({LocalTime(0, 12)}, 1, 10);
            INSERT INTO TrafficSnapshots (CreatedAtUnixTime, UploadBytes, DownloadBytes) VALUES ({LocalTime(1, 12)}, 2, 20);
            INSERT INTO TrafficSnapshots (CreatedAtUnixTime, UploadBytes, DownloadBytes) VALUES ({LocalTime(4, 6)}, 4, 40);
            INSERT INTO TrafficSnapshots (CreatedAtUnixTime, UploadBytes, DownloadBytes) VALUES ({LocalTime(4, 18)}, 8, 80);
            """);

        IReadOnlyList<TrafficStatisticRow> rows = storage.GetDailyTrafficRows(3);

        Assert.Equal(ReadReferenceDailyRows(database.Path, 3), rows);
        Assert.Equal((12L, 120L, 2L), (rows[2].UploadBytes, rows[2].DownloadBytes, rows[2].SampleCount));
    }

    /// <summary>Verifies an empty history returns no rows through the fallback.</summary>
    [Fact]
    public async Task GetDailyTrafficRows_EmptyHistoryReturnsNoRows()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, static () => "profile-a");

        Assert.Empty(storage.GetDailyTrafficRows(14));
    }

    /// <summary>Verifies the recent-days query reads through the time index instead of scanning every snapshot.</summary>
    [Fact]
    public async Task RecentDailyTrafficQuery_ReadsThroughTheTimeIndex()
    {
        using TempDatabase database = new();
        await using LogStorageService storage = new(database.Path, static () => "profile-a");
        storage.AppendLog("Info", "Daily", "initialize", null);
        using SqliteConnection connection = new($"Data Source={database.Path};Pooling=False");
        connection.Open();
        using SqliteCommand plan = connection.CreateCommand();
        plan.CommandText = "EXPLAIN QUERY PLAN " + LogStorageService.RecentDailyTrafficSql;
        plan.Parameters.AddWithValue("$windowSeconds", 15 * 86_400);
        plan.Parameters.AddWithValue("$limit", 15);
        using SqliteDataReader reader = plan.ExecuteReader();
        List<string> details = [];
        while (reader.Read()) { details.Add(reader.GetString(3)); }

        Assert.Contains(details, detail => detail.Contains("IX_TrafficSnapshots_CreatedAtUnixTime (CreatedAtUnixTime>?)", StringComparison.Ordinal));
        Assert.DoesNotContain(details, detail => detail.StartsWith("SCAN TrafficSnapshots", StringComparison.Ordinal));
    }

    private static List<TrafficStatisticRow> ReadReferenceDailyRows(string path, int limit)
    {
        using SqliteConnection connection = new($"Data Source={path};Pooling=False");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = ReferenceDailyTrafficSql;
        command.Parameters.AddWithValue("$limit", limit);
        using SqliteDataReader reader = command.ExecuteReader();
        List<TrafficStatisticRow> rows = [];
        while (reader.Read())
        {
            rows.Add(new TrafficStatisticRow(reader.GetString(0), reader.GetInt64(1), reader.GetInt64(2), reader.GetInt64(3),
                DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(4))));
        }

        return rows;
    }
}
