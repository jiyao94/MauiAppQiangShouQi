using System.Globalization;
using System.Text;

namespace MauiAppQiangShouQi.Game;

public sealed class GameRecord
{
    public DateTime EndedAt { get; set; }
    public int WinnerIndex { get; set; }
    public int PlayerCount { get; set; }
    public int Rounds { get; set; }
    public int DurationSeconds { get; set; }
    /// <summary>各座位终局金币；不参与的座位记为 int.MinValue。旧版记录没有此项，为 null。</summary>
    public int[]? FinalCash { get; set; }
}

public static class GameRecordStore
{
    private const string TimeFormat = "yyyy-MM-dd HH:mm:ss";

    public static List<GameRecord> Load(string path)
    {
        var records = new List<GameRecord>();
        if (!File.Exists(path))
            return records;

        try
        {
            foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
            {
                var parts = line.Split('|');
                if (parts.Length < 5)
                    continue;
                if (!DateTime.TryParseExact(parts[0], TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var endedAt))
                    continue;
                if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var winner) ||
                    !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var playerCount) ||
                    !int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var rounds) ||
                    !int.TryParse(parts[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out var duration))
                    continue;
                records.Add(new GameRecord
                {
                    EndedAt = endedAt,
                    WinnerIndex = winner,
                    PlayerCount = playerCount,
                    Rounds = rounds,
                    DurationSeconds = duration,
                    FinalCash = TryParseFinalCash(parts.Length >= 6 ? parts[5] : null)
                });
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        return records;
    }

    public static void Append(string path, GameRecord record, int maxRecords = 100)
    {
        var records = Load(path);
        records.Add(record);
        if (records.Count > maxRecords)
            records = records.Skip(records.Count - maxRecords).ToList();

        var lines = records.Select(item =>
        {
            var fields = new List<string>
            {
                item.EndedAt.ToString(TimeFormat, CultureInfo.InvariantCulture),
                item.WinnerIndex.ToString(CultureInfo.InvariantCulture),
                item.PlayerCount.ToString(CultureInfo.InvariantCulture),
                item.Rounds.ToString(CultureInfo.InvariantCulture),
                item.DurationSeconds.ToString(CultureInfo.InvariantCulture)
            };
            if (item.FinalCash is { Length: > 0 })
                fields.Add(string.Join(",", item.FinalCash.Select(cash => cash.ToString(CultureInfo.InvariantCulture))));
            return string.Join('|', fields);
        });

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);
        File.WriteAllLines(path, lines, Encoding.UTF8);
    }

    private static int[]? TryParseFinalCash(string? field)
    {
        if (string.IsNullOrWhiteSpace(field))
            return null;
        var parts = field.Split(',');
        if (parts.Length != 4)
            return null;
        var result = new int[parts.Length];
        for (var index = 0; index < parts.Length; index++)
        {
            if (!int.TryParse(parts[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out result[index]))
                return null;
        }
        return result;
    }
}
