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
                    DurationSeconds = duration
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

        var lines = records.Select(item => string.Join('|',
            item.EndedAt.ToString(TimeFormat, CultureInfo.InvariantCulture),
            item.WinnerIndex.ToString(CultureInfo.InvariantCulture),
            item.PlayerCount.ToString(CultureInfo.InvariantCulture),
            item.Rounds.ToString(CultureInfo.InvariantCulture),
            item.DurationSeconds.ToString(CultureInfo.InvariantCulture)));

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);
        File.WriteAllLines(path, lines, Encoding.UTF8);
    }
}
