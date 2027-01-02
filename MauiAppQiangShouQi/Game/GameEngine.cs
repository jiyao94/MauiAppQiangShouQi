namespace MauiAppQiangShouQi.Game;

public sealed class GameEngine
{
    public const int BoardColumns = 9;
    public const int BoardRows = 5;
    public const int BuildCost = 500;
    public const int TaxAmount = 800;
    public const int MaxStartingCash = 1_000_000;
    public const int MinPlayers = 2;
    public const int JailSkipTurns = 1;

    public static readonly string[] Stations = { "澳门站", "广州站", "北京站", "上海站" };

    private readonly Random random;

    public List<PlayerState> Players { get; }
    public List<BoardSpaceState> Spaces { get; }
    public GameSpeed Speed { get; set; } = GameSpeed.Balanced;
    public int StartBonus => GetStartBonus(Speed);

    public static int GetStartBonus(GameSpeed speed) => speed switch
    {
        GameSpeed.UltraFast => 500,
        GameSpeed.Fast => 1000,
        GameSpeed.Balanced => 1500,
        _ => 2000
    };

    public GameEngine(Random? random = null)
    {
        this.random = random ?? new Random();
        Players = new List<PlayerState>
        {
            new("玩家 1", "#ff0000", "🍎"),
            new("玩家 2", "#fcf000", "⭐"),
            new("玩家 3", "#00ff00", "🍀"),
            new("玩家 4", "#0099ff", "💎")
        };
        Spaces = CreateSpaces();
    }

    public int ActivePlayerCount => Players.Count(player => !player.IsEliminated);

    private static List<BoardSpaceState> CreateSpaces() => new()
    {
        new("起点", SpaceType.Start, 0),
        new("间谍", SpaceType.Spy, 0),
        new("柳岸街", SpaceType.Property, 600),
        new("桂花巷", SpaceType.Property, 800),
        new("澳门站", SpaceType.Property, 1000),
        new("晨曦街", SpaceType.Property, 1100),
        new("梧桐街", SpaceType.Property, 1200),
        new("机会", SpaceType.Chance, 0),
        new("城市税", SpaceType.Tax, 0),
        new("海港大道", SpaceType.Property, 1300),
        new("广州站", SpaceType.Property, 1500),
        new("星光街", SpaceType.Property, 1600),
        new("坐牢", SpaceType.Jail, 0),
        new("机会", SpaceType.Chance, 0),
        new("翡翠路", SpaceType.Property, 1800),
        new("湖畔路", SpaceType.Property, 1900),
        new("北京站", SpaceType.Property, 2000),
        new("榕树大道", SpaceType.Property, 2200),
        new("银杏路", SpaceType.Property, 2400),
        new("机会", SpaceType.Chance, 0),
        new("公园", SpaceType.Rest, 0),
        new("锦绣路", SpaceType.Property, 2600),
        new("上海站", SpaceType.Property, 2800),
        new("云山路", SpaceType.Property, 3000)
    };

    public static string GetCardName(CardType cardType) => cardType switch
    {
        CardType.Spy => "间谍卡",
        CardType.Property => "购地卡",
        CardType.Build => "建房卡",
        CardType.Demolish => "拆房卡",
        CardType.Rob => "抢钱卡",
        _ => string.Empty
    };

    public static bool IsStation(BoardSpaceState space) =>
        space.Name is "澳门站" or "广州站" or "北京站" or "上海站";

    public static bool CanConstructOn(BoardSpaceState space) =>
        space.Type == SpaceType.Property &&
        !space.HasHotel &&
        !IsStation(space);

    public static bool CanDemolish(BoardSpaceState space) =>
        space.Type == SpaceType.Property && (space.HouseCount > 0 || space.HasHotel);

    public void ResetForLobby(int startingCash)
    {
        foreach (var player in Players)
        {
            player.Position = 0;
            player.Cash = startingCash;
            player.TurnsToSkip = 0;
            player.IsSpy = false;
            player.IsEliminated = player.Control == PlayerControl.Inactive;
            player.Cards.Clear();
        }
        foreach (var space in Spaces)
        {
            space.Owner = -1;
            space.HouseCount = 0;
            space.HasHotel = false;
        }
    }

    public int StartGame(IReadOnlyList<bool> selectedPlayers, int startingCash)
    {
        if (selectedPlayers.Count != Players.Count)
            throw new ArgumentException("selectedPlayers count mismatch", nameof(selectedPlayers));
        if (selectedPlayers.Count(selected => selected) < MinPlayers)
            throw new InvalidOperationException("At least 2 players are required.");

        for (var index = 0; index < Players.Count; index++)
            Players[index].Control = selectedPlayers[index] ? PlayerControl.Manual : PlayerControl.Inactive;
        return StartGame(startingCash);
    }

    public int StartGame(int startingCash)
    {
        if (Players.Count(player => player.Control != PlayerControl.Inactive) < MinPlayers)
            throw new InvalidOperationException("At least 2 players are required.");

        ResetForLobby(startingCash);
        return Players.FindIndex(player => !player.IsEliminated);
    }

    public StepOutcome StepPlayerOnce(PlayerState player, bool isLastStep)
    {
        var outcome = new StepOutcome();
        player.Position = (player.Position + 1) % Spaces.Count;
        if (player.Position == 0)
        {
            player.Cash += StartBonus;
            outcome.PassedStart = true;
            outcome.MoneyChanges.Add(new MoneyChange(player, StartBonus));
        }
        if (!isLastStep && Spaces[player.Position].Type == SpaceType.Spy && player.IsSpy)
        {
            player.IsSpy = false;
            outcome.PassedSpy = true;
        }
        return outcome;
    }

    public StepOutcome MovePlayerSteps(PlayerState player, int steps)
    {
        var total = new StepOutcome();
        for (var step = 1; step <= steps; step++)
        {
            var outcome = StepPlayerOnce(player, step == steps);
            total.PassedStart |= outcome.PassedStart;
            total.PassedSpy |= outcome.PassedSpy;
            total.MoneyChanges.AddRange(outcome.MoneyChanges);
        }
        return total;
    }

    public LandingOutcome ResolveLanding(PlayerState player, string prefix, bool passedStart, bool passedSpy)
    {
        var outcome = new LandingOutcome();
        var space = Spaces[player.Position];
        var rollerIndex = Players.IndexOf(player);
        if (passedStart)
            prefix += $"经过起点获得 {StartBonus} 金币，";
        if (passedSpy)
            prefix += "经过间谍，间谍身份结束，";
        switch (space.Type)
        {
            case SpaceType.Property when space.Owner >= 0 && space.Owner != rollerIndex:
                var rent = GetRent(space);
                if (player.IsSpy)
                {
                    var paid = Math.Max(0, Math.Min(rent, Players[space.Owner].Cash));
                    player.Cash += paid;
                    Players[space.Owner].Cash -= rent;
                    outcome.MoneyChanges.Add(new MoneyChange(player, paid));
                    outcome.MoneyChanges.Add(new MoneyChange(Players[space.Owner], -paid));
                    outcome.Message = $"{prefix}以间谍身份来到 {space.Name}，从 {Players[space.Owner].Name} 获得 {paid} 金币。";
                }
                else
                {
                    var paid = Math.Max(0, Math.Min(rent, player.Cash));
                    player.Cash -= rent;
                    Players[space.Owner].Cash += paid;
                    outcome.MoneyChanges.Add(new MoneyChange(Players[space.Owner], paid));
                    outcome.MoneyChanges.Add(new MoneyChange(player, -paid));
                    outcome.Message = $"{prefix}来到 {space.Name}，支付 {paid} 金币租金给 {Players[space.Owner].Name}。";
                }
                break;
            case SpaceType.Property when space.Owner >= 0 && space.Owner == rollerIndex:
                outcome.Message = $"{prefix}来到 {space.Name}。";
                break;
            case SpaceType.Property:
                outcome.Message = $"{prefix}来到无人拥有的 {space.Name}。";
                break;
            case SpaceType.Chance:
                var chanceOutcome = random.Next(100);
                if (chanceOutcome < 20)
                {
                    var chanceRoll = random.Next(100);
                    var (cashChange, chanceMessage) = chanceRoll switch
                    {
                        < 30 => (100, "助人为乐，获得 100 金币。"),
                        < 50 => (-200, "付学费，花费 200 金币。"),
                        < 70 => (-300, "生病住院，花费 300 金币。"),
                        < 90 => (-500, "遭遇诈骗，花费 500 金币。"),
                        _ => (900, "中彩票，获得 900 金币。")
                    };
                    player.Cash += cashChange;
                    outcome.MoneyChanges.Add(new MoneyChange(player, cashChange));
                    outcome.Message = $"{prefix}{chanceMessage}";
                    break;
                }

                if (chanceOutcome < 70)
                {
                    var cardType = (CardType)random.Next(Enum.GetValues<CardType>().Length);
                    player.Cards.TryGetValue(cardType, out var cardCount);
                    player.Cards[cardType] = cardCount + 1;
                    outcome.Message = $"{prefix}机会：获得一张 {GetCardName(cardType)}。";
                    break;
                }

                var stationName = Stations[random.Next(Stations.Length)];
                outcome.Message = $"{prefix}机会：获得前往车站的机会，目的地是 {stationName}！";
                outcome.StationToVisit = stationName;
                return outcome;
            case SpaceType.Tax:
                player.Cash -= TaxAmount;
                outcome.MoneyChanges.Add(new MoneyChange(player, -TaxAmount));
                outcome.Message = $"{prefix}缴纳 {TaxAmount} 金币城市税。";
                break;
            case SpaceType.Jail:
                player.TurnsToSkip = JailSkipTurns;
                outcome.Message = $"{prefix}来到坐牢，下一回合停留。";
                break;
            case SpaceType.Spy:
                player.IsSpy = !player.IsSpy;
                outcome.Message = player.IsSpy
                    ? $"{prefix}来到间谍，成为间谍。"
                    : $"{prefix}来到间谍，间谍身份结束。";
                break;
            default:
                outcome.Message = $"{prefix}来到 {space.Name}。";
                break;
        }

        return outcome;
    }

    public int GetRent(BoardSpaceState space)
    {
        if (IsStation(space))
        {
            var ownedStationCount = Spaces.Count(candidate => candidate.Owner == space.Owner && IsStation(candidate));
            return space.Price / 4 * (1 << (ownedStationCount - 1));
        }

        return space.Price / 4 * (1 << (space.HouseCount + (space.HasHotel ? 1 : 0)));
    }

    public bool EliminatePlayer(int playerIndex)
    {
        var player = Players[playerIndex];
        // 现金小于 0 才破产；0 金币仍可保留并做不花钱的操作
        if (player.Cash >= 0) return false;

        player.IsEliminated = true;
        foreach (var space in Spaces.Where(space => space.Owner == playerIndex))
            space.Owner = -1;
        return true;
    }

    public List<PlayerState> ApplyEliminations()
    {
        var eliminated = new List<PlayerState>();
        for (var index = 0; index < Players.Count; index++)
        {
            if (!Players[index].IsEliminated && EliminatePlayer(index))
                eliminated.Add(Players[index]);
        }
        return eliminated;
    }

    public int GetNextActivePlayer(int playerIndex)
    {
        for (var offset = 1; offset <= Players.Count; offset++)
        {
            var nextPlayerIndex = (playerIndex + offset) % Players.Count;
            if (!Players[nextPlayerIndex].IsEliminated)
                return nextPlayerIndex;
        }

        return playerIndex;
    }

    public bool BuyProperty(PlayerState player, BoardSpaceState space)
    {
        if (player.IsEliminated || player.IsSpy ||
            space.Type != SpaceType.Property || space.Owner != -1 ||
            player.Cash < space.Price)
            return false;

        player.Cash -= space.Price;
        space.Owner = Players.IndexOf(player);
        return true;
    }

    public bool CanBuild(PlayerState player, BoardSpaceState space) =>
        !player.IsEliminated && !player.IsSpy &&
        space.Owner == Players.IndexOf(player) &&
        CanConstructOn(space) &&
        player.Cash >= BuildCost;

    public bool BuildHouse(PlayerState player, BoardSpaceState space)
    {
        if (!CanBuild(player, space))
            return false;

        player.Cash -= BuildCost;
        if (space.HouseCount < 4)
            space.HouseCount++;
        else
            space.HasHotel = true;
        return true;
    }

    public bool CanUsePropertyCard(PlayerState player, BoardSpaceState space) =>
        player.HasCard(CardType.Property) &&
        space.Type == SpaceType.Property &&
        space.Owner >= 0 &&
        space.Owner != Players.IndexOf(player) &&
        player.Cash >= space.Price * 2;

    public (bool Success, PlayerState? Seller, int Price) UsePropertyCard(PlayerState buyer, BoardSpaceState space)
    {
        if (!CanUsePropertyCard(buyer, space))
            return (false, null, 0);

        var price = space.Price * 2;
        var seller = Players[space.Owner];
        buyer.Cash -= price;
        seller.Cash += price;
        space.Owner = Players.IndexOf(buyer);
        return (true, seller, price);
    }

    public static bool ApplyBuildCard(BoardSpaceState space)
    {
        if (!CanConstructOn(space))
            return false;

        if (space.HouseCount < 4)
            space.HouseCount++;
        else
            space.HasHotel = true;
        return true;
    }

    public static bool ApplyDemolishCard(BoardSpaceState space)
    {
        if (!CanDemolish(space))
            return false;

        if (space.HasHotel)
        {
            space.HasHotel = false;
            space.HouseCount = 4;
        }
        else
        {
            space.HouseCount--;
        }
        return true;
    }

    public bool IsRobCardUsable(PlayerState player) =>
        player.HasCard(CardType.Rob) &&
        Players.Any(candidate => candidate != player && !candidate.IsEliminated && candidate.Cash > player.Cash);

    public (bool Success, PlayerState? Victim, int StolenCash) UseRobCard(PlayerState player)
    {
        if (!IsRobCardUsable(player))
            return (false, null, 0);

        var victim = Players
            .Where(candidate => candidate != player && !candidate.IsEliminated && candidate.Cash > player.Cash)
            .MaxBy(candidate => candidate.Cash)!;
        var stolenCash = victim.Cash / 2;
        victim.Cash -= stolenCash;
        player.Cash += stolenCash;
        return (true, victim, stolenCash);
    }

    public bool HasUsableCard(PlayerState player, BoardSpaceState currentSpace) =>
        player.HasCard(CardType.Spy) ||
        CanUsePropertyCard(player, currentSpace) ||
        (player.HasCard(CardType.Build) && CanConstructOn(currentSpace)) ||
        (player.HasCard(CardType.Demolish) && CanDemolish(currentSpace)) ||
        IsRobCardUsable(player);
}
