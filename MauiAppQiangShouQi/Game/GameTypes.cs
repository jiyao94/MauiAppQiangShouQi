namespace MauiAppQiangShouQi.Game;

public enum SpaceType { Start, Property, Chance, Tax, Rest, Jail, Spy }

public enum CardType { Spy, Property, Build, Demolish, Rob }

public enum PlayerControl { Manual = 0, SemiAuto = 1, Auto = 2, Inactive = 3 }

public enum GameSpeed { UltraFast = 0, Fast = 1, Balanced = 2, Slow = 3 }

public sealed class PlayerState(string name, string color, string icon, int startingCash = 8000)
{
    public string Name { get; } = name;
    public string Color { get; } = color;
    public string Icon { get; } = icon;
    public string DisplayName => $"玩家{Icon}";
    public int Position { get; set; }
    public int Cash { get; set; } = startingCash;
    public int TurnsToSkip { get; set; }
    public bool IsSpy { get; set; }
    public bool IsEliminated { get; set; }
    public PlayerControl Control { get; set; } = PlayerControl.Manual;
    public Dictionary<CardType, int> Cards { get; } = new();
    public int CardCount => Cards.Values.Sum();
    public bool HasCard(CardType cardType) => Cards.TryGetValue(cardType, out var count) && count > 0;
}

public sealed class BoardSpaceState(string name, SpaceType type, int price)
{
    public string Name { get; } = name;
    public SpaceType Type { get; } = type;
    public int Price { get; } = price;
    public int Owner { get; set; } = -1;
    public int HouseCount { get; set; }
    public bool HasHotel { get; set; }
}

public readonly record struct MoneyChange(PlayerState Player, int Amount);

public sealed class LandingOutcome
{
    public string Message { get; set; } = string.Empty;
    public string? StationToVisit { get; set; }
    public List<MoneyChange> MoneyChanges { get; } = new();
}

public sealed class StepOutcome
{
    public bool PassedStart { get; set; }
    public bool PassedSpy { get; set; }
    public List<MoneyChange> MoneyChanges { get; } = new();
}
