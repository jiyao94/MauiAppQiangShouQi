using System.Globalization;
using System.Text;

namespace MauiAppQiangShouQi.Game;

public sealed class PlayerSnapshot
{
    public PlayerControl Control { get; set; }
    public int Position { get; set; }
    public int Cash { get; set; }
    public int TurnsToSkip { get; set; }
    public bool IsSpy { get; set; }
    public bool IsEliminated { get; set; }
    public int[] Cards { get; set; } = new int[Enum.GetValues<CardType>().Length];
}

public sealed class SpaceSnapshot
{
    public int Owner { get; set; }
    public int HouseCount { get; set; }
    public bool HasHotel { get; set; }
}

public sealed class GameSnapshot
{
    public GameSpeed Speed { get; set; } = GameSpeed.Balanced;
    public int CurrentPlayer { get; set; }
    public int TurnNumber { get; set; } = 1;
    public bool RolledThisTurn { get; set; }
    public bool AwaitingDecision { get; set; }
    public bool AwaitingConstruction { get; set; }
    public List<PlayerSnapshot> Players { get; } = new();
    public List<SpaceSnapshot> Spaces { get; } = new();
}

/// <summary>
/// 以简单的逐行文本保存对局快照，避免裁剪或反射序列化带来的兼容问题。
/// 该类型不依赖任何 MAUI API，可在单元测试中直接使用。
/// </summary>
public static class GameSnapshotStore
{
    private const string Header = "v1";
    private static int CardTypeCount => Enum.GetValues<CardType>().Length;

    public static void Save(string path, GameEngine engine, int currentPlayer, bool rolledThisTurn, bool awaitingDecision, bool awaitingConstruction, int turnNumber = 1)
    {
        var builder = new StringBuilder();
        builder.AppendLine(Header);
        builder.AppendLine(string.Create(CultureInfo.InvariantCulture, $"speed|{(int)engine.Speed}"));
        builder.AppendLine(string.Create(CultureInfo.InvariantCulture, $"current|{currentPlayer}"));
        builder.AppendLine(string.Create(CultureInfo.InvariantCulture, $"turn|{turnNumber}"));
        builder.AppendLine(string.Create(CultureInfo.InvariantCulture, $"rolled|{(rolledThisTurn ? 1 : 0)}"));
        builder.AppendLine(string.Create(CultureInfo.InvariantCulture, $"decision|{(awaitingDecision ? 1 : 0)}"));
        builder.AppendLine(string.Create(CultureInfo.InvariantCulture, $"construction|{(awaitingConstruction ? 1 : 0)}"));

        foreach (var player in engine.Players)
        {
            var parts = new List<string>
            {
                "player",
                ((int)player.Control).ToString(CultureInfo.InvariantCulture),
                player.Position.ToString(CultureInfo.InvariantCulture),
                player.Cash.ToString(CultureInfo.InvariantCulture),
                player.TurnsToSkip.ToString(CultureInfo.InvariantCulture),
                player.IsSpy ? "1" : "0",
                player.IsEliminated ? "1" : "0"
            };
            for (var cardIndex = 0; cardIndex < CardTypeCount; cardIndex++)
            {
                player.Cards.TryGetValue((CardType)cardIndex, out var count);
                parts.Add(count.ToString(CultureInfo.InvariantCulture));
            }
            builder.AppendLine(string.Join('|', parts));
        }

        foreach (var space in engine.Spaces)
        {
            builder.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"space|{space.Owner}|{space.HouseCount}|{(space.HasHotel ? 1 : 0)}"));
        }

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);
        File.WriteAllText(path, builder.ToString(), Encoding.UTF8);
    }

    public static GameSnapshot? Load(string path)
    {
        if (!File.Exists(path))
            return null;

        try
        {
            var lines = File.ReadAllLines(path, Encoding.UTF8);
            if (lines.Length == 0 || !string.Equals(lines[0].Trim(), Header, StringComparison.Ordinal))
                return null;

            var snapshot = new GameSnapshot();
            for (var lineIndex = 1; lineIndex < lines.Length; lineIndex++)
            {
                var line = lines[lineIndex].Trim();
                if (line.Length == 0)
                    continue;
                var parts = line.Split('|');
                switch (parts[0])
                {
                    case "speed":
                        if (!TryParseInt(parts, 1, out var speed) || !Enum.IsDefined(typeof(GameSpeed), speed))
                            return null;
                        snapshot.Speed = (GameSpeed)speed;
                        break;
                    case "current":
                        if (!TryParseInt(parts, 1, out var current))
                            return null;
                        snapshot.CurrentPlayer = current;
                        break;
                    case "turn":
                        if (!TryParseInt(parts, 1, out var turn))
                            return null;
                        snapshot.TurnNumber = Math.Max(1, turn);
                        break;
                    case "rolled":
                        snapshot.RolledThisTurn = ParseBool(parts, 1);
                        break;
                    case "decision":
                        snapshot.AwaitingDecision = ParseBool(parts, 1);
                        break;
                    case "construction":
                        snapshot.AwaitingConstruction = ParseBool(parts, 1);
                        break;
                    case "player":
                        if (parts.Length < 7 + CardTypeCount)
                            return null;
                        var player = new PlayerSnapshot();
                        if (!TryParseInt(parts, 1, out var control) || !Enum.IsDefined(typeof(PlayerControl), control))
                            return null;
                        player.Control = (PlayerControl)control;
                        if (!TryParseInt(parts, 2, out var position) ||
                            !TryParseInt(parts, 3, out var cash) ||
                            !TryParseInt(parts, 4, out var skip))
                            return null;
                        player.Position = position;
                        player.Cash = cash;
                        player.TurnsToSkip = skip;
                        player.IsSpy = ParseBool(parts, 5);
                        player.IsEliminated = ParseBool(parts, 6);
                        var cards = new int[CardTypeCount];
                        for (var cardIndex = 0; cardIndex < CardTypeCount; cardIndex++)
                        {
                            if (!TryParseInt(parts, 7 + cardIndex, out var count))
                                return null;
                            cards[cardIndex] = count;
                        }
                        player.Cards = cards;
                        snapshot.Players.Add(player);
                        break;
                    case "space":
                        if (parts.Length < 4 ||
                            !TryParseInt(parts, 1, out var owner) ||
                            !TryParseInt(parts, 2, out var houses))
                            return null;
                        snapshot.Spaces.Add(new SpaceSnapshot
                        {
                            Owner = owner,
                            HouseCount = houses,
                            HasHotel = ParseBool(parts, 3)
                        });
                        break;
                }
            }

            return snapshot;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    public static bool Apply(GameSnapshot snapshot, GameEngine engine)
    {
        if (snapshot.Players.Count != engine.Players.Count || snapshot.Spaces.Count != engine.Spaces.Count)
            return false;
        if (snapshot.CurrentPlayer < 0 || snapshot.CurrentPlayer >= engine.Players.Count)
            return false;

        engine.Speed = snapshot.Speed;
        for (var index = 0; index < engine.Players.Count; index++)
        {
            var target = engine.Players[index];
            var source = snapshot.Players[index];
            target.Control = source.Control;
            target.Position = Math.Clamp(source.Position, 0, engine.Spaces.Count - 1);
            target.Cash = source.Cash;
            target.TurnsToSkip = Math.Max(0, source.TurnsToSkip);
            target.IsSpy = source.IsSpy;
            target.IsEliminated = source.IsEliminated;
            target.Cards.Clear();
            for (var cardIndex = 0; cardIndex < CardTypeCount; cardIndex++)
            {
                var count = cardIndex < source.Cards.Length ? source.Cards[cardIndex] : 0;
                if (count > 0)
                    target.Cards[(CardType)cardIndex] = count;
            }
        }

        for (var index = 0; index < engine.Spaces.Count; index++)
        {
            var target = engine.Spaces[index];
            var source = snapshot.Spaces[index];
            target.Owner = source.Owner;
            target.HouseCount = Math.Clamp(source.HouseCount, 0, 4);
            target.HasHotel = source.HasHotel;
        }

        return true;
    }

    private static bool TryParseInt(string[] parts, int index, out int value)
    {
        value = 0;
        return parts.Length > index && int.TryParse(parts[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    private static bool ParseBool(string[] parts, int index) => TryParseInt(parts, index, out var value) && value != 0;
}
