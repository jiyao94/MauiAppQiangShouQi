using MauiAppQiangShouQi.Game;

namespace MauiAppQiangShouQi.Tests;

public class GameEngineTests
{
    private sealed class SequenceRandom(params int[] values) : Random
    {
        private readonly Queue<int> queue = new(values);

        public override int Next(int maxValue)
        {
            var value = queue.Dequeue();
            return value < maxValue ? value : value % maxValue;
        }
    }

    private static GameEngine CreateStartedGame(int startingCash = 8000, params bool[] selected)
    {
        var engine = new GameEngine();
        if (selected.Length == 0)
            selected = new[] { true, true, true, true };
        engine.Speed = GameSpeed.Slow;
        engine.StartGame(selected, startingCash);
        return engine;
    }

    private static BoardSpaceState Space(GameEngine engine, string name) =>
        engine.Spaces.Single(space => space.Name == name);

    [Fact]
    public void StartGame_SelectsPlayers_AssignsCash_AndResetsBoard()
    {
        var engine = new GameEngine();
        Space(engine, "柳岸街").Owner = 0;
        Space(engine, "柳岸街").HouseCount = 2;

        var firstPlayer = engine.StartGame(new[] { false, true, false, true }, 5000);

        Assert.Equal(1, firstPlayer);
        Assert.True(engine.Players[0].IsEliminated);
        Assert.False(engine.Players[1].IsEliminated);
        Assert.True(engine.Players[2].IsEliminated);
        Assert.False(engine.Players[3].IsEliminated);
        Assert.All(engine.Players.Where(player => !player.IsEliminated), player => Assert.Equal(5000, player.Cash));
        Assert.Equal(-1, Space(engine, "柳岸街").Owner);
        Assert.Equal(0, Space(engine, "柳岸街").HouseCount);
    }

    [Fact]
    public void StartGame_RequiresAtLeastTwoPlayers()
    {
        var engine = new GameEngine();
        Assert.Throws<InvalidOperationException>(() =>
            engine.StartGame(new[] { true, false, false, false }, 8000));
    }

    [Fact]
    public void RegularPropertyRent_DoublesPerHouse_AndHotelIsEightTimesBase()
    {
        var engine = CreateStartedGame();
        var space = Space(engine, "柳岸街"); // 600 / 4 = 150
        space.Owner = 1;

        Assert.Equal(150, engine.GetRent(space));
        space.HouseCount = 1;
        Assert.Equal(300, engine.GetRent(space));
        space.HouseCount = 2;
        Assert.Equal(600, engine.GetRent(space));
        space.HouseCount = 4;
        Assert.Equal(2400, engine.GetRent(space));
        space.HasHotel = true;
        Assert.Equal(4800, engine.GetRent(space));
    }

    [Fact]
    public void StationRent_DoublesPerOwnedStation()
    {
        var engine = CreateStartedGame();
        var station = Space(engine, "澳门站"); // price 1000 -> 250
        station.Owner = 1;
        Assert.Equal(250, engine.GetRent(station));

        var guangzhou = Space(engine, "广州站"); // price 1500 -> 375 * 2 = 750
        guangzhou.Owner = 1;
        Assert.Equal(750, engine.GetRent(guangzhou));

        var beijing = Space(engine, "北京站"); // price 2000 -> 500 * 4 = 2000
        beijing.Owner = 1;
        Assert.Equal(2000, engine.GetRent(beijing));
    }

    [Fact]
    public void PassingStart_Gives2000_IncludingLandingOnStart()
    {
        var engine = CreateStartedGame();
        var player = engine.Players[0];
        player.Position = 23;

        var outcome = engine.MovePlayerSteps(player, 1);

        Assert.Equal(0, player.Position);
        Assert.Equal(10000, player.Cash);
        Assert.True(outcome.PassedStart);
        Assert.Contains(outcome.MoneyChanges, change => change.Player == player && change.Amount == 2000);
    }

    [Fact]
    public void PassingSpy_ClearsSpyStatus_ButLandingOnSpyDoesNotCountAsPassing()
    {
        var engine = CreateStartedGame();
        var player = engine.Players[0];
        player.IsSpy = true;
        player.Position = 0;

        var passOutcome = engine.MovePlayerSteps(player, 2); // step on spy, end on 柳岸街
        Assert.Equal(2, player.Position);
        Assert.False(player.IsSpy);
        Assert.True(passOutcome.PassedSpy);

        player.IsSpy = true;
        player.Position = 23;
        var landOutcome = engine.MovePlayerSteps(player, 2); // 起点 then 间谍 (last step)
        Assert.Equal(1, player.Position);
        Assert.False(landOutcome.PassedSpy);
        Assert.True(player.IsSpy);
    }

    [Fact]
    public void SpyLanding_TogglesSpyIdentity()
    {
        var engine = CreateStartedGame();
        var player = engine.Players[0];
        player.Position = 1;

        var outcome = engine.ResolveLanding(player, "", false, false);
        Assert.True(player.IsSpy);
        Assert.Contains("成为间谍", outcome.Message);

        engine.ResolveLanding(player, "", false, false);
        Assert.False(player.IsSpy);
    }

    [Fact]
    public void CashZero_IsNotBankrupt_AndKeepsProperties()
    {
        var engine = CreateStartedGame();
        var player = engine.Players[0];
        player.Cash = 0;
        Space(engine, "柳岸街").Owner = 0;

        var eliminated = engine.ApplyEliminations();

        Assert.Empty(eliminated);
        Assert.False(player.IsEliminated);
        Assert.Equal(0, Space(engine, "柳岸街").Owner);
    }

    [Fact]
    public void NegativeCash_IsBankrupt_ReleasesProperty_ButKeepsBuildings()
    {
        var engine = CreateStartedGame();
        var player = engine.Players[0];
        player.Cash = -1;
        var space = Space(engine, "柳岸街");
        space.Owner = 0;
        space.HouseCount = 3;
        space.HasHotel = true;

        var eliminated = engine.ApplyEliminations();

        Assert.Single(eliminated);
        Assert.Same(player, eliminated[0]);
        Assert.True(player.IsEliminated);
        Assert.Equal(-1, space.Owner);
        Assert.Equal(3, space.HouseCount);
        Assert.True(space.HasHotel);
    }

    [Fact]
    public void RentPayment_WhenPayerCannotAfford_PaysOnlyRemainingCash()
    {
        var engine = CreateStartedGame();
        var payer = engine.Players[0];
        var owner = engine.Players[1];
        var station = Space(engine, "北京站"); // price 2000, single station rent 500
        station.Owner = 1;
        payer.Cash = 200;
        payer.Position = engine.Spaces.IndexOf(station);

        var outcome = engine.ResolveLanding(payer, "", false, false);

        Assert.Equal(-300, payer.Cash);
        Assert.Equal(8200, owner.Cash);
        Assert.Contains(outcome.MoneyChanges, c => c.Player == owner && c.Amount == 200);
        Assert.Contains(outcome.MoneyChanges, c => c.Player == payer && c.Amount == -200);
        Assert.Contains("支付 200 金币租金", outcome.Message);

        var eliminated = engine.ApplyEliminations();
        Assert.Single(eliminated);
        Assert.Same(payer, eliminated[0]);
    }

    [Fact]
    public void RentPayment_ExactlyZero_DoesNotEliminatePayer()
    {
        var engine = CreateStartedGame();
        var payer = engine.Players[0];
        var owner = engine.Players[1];
        var station = Space(engine, "北京站"); // rent 500
        station.Owner = 1;
        payer.Cash = 500;
        payer.Position = engine.Spaces.IndexOf(station);

        var outcome = engine.ResolveLanding(payer, "", false, false);

        Assert.Equal(0, payer.Cash);
        Assert.Equal(8500, owner.Cash);
        Assert.Contains("支付 500 金币租金", outcome.Message);
        Assert.Empty(engine.ApplyEliminations());
        Assert.False(payer.IsEliminated);
    }

    [Fact]
    public void SpyRent_ReversesPayment_AndCapsAtLandlordsCash()
    {
        var engine = CreateStartedGame();
        var spy = engine.Players[0];
        var landlord = engine.Players[1];
        var station = Space(engine, "北京站"); // rent 500
        station.Owner = 1;
        spy.IsSpy = true;
        spy.Position = engine.Spaces.IndexOf(station);
        landlord.Cash = 200;

        var outcome = engine.ResolveLanding(spy, "", false, false);

        Assert.Equal(8200, spy.Cash);
        Assert.Equal(-300, landlord.Cash);
        Assert.Contains(outcome.MoneyChanges, c => c.Player == spy && c.Amount == 200);
        Assert.Contains(outcome.MoneyChanges, c => c.Player == landlord && c.Amount == -200);
        Assert.Contains("获得 200 金币", outcome.Message);
        Assert.Single(engine.ApplyEliminations());
        Assert.True(landlord.IsEliminated);
        Assert.False(spy.IsEliminated);
    }

    [Fact]
    public void TaxAndChance_ApplyMoneyChanges()
    {
        var engine = new GameEngine(new SequenceRandom(10, 95)); // chance cash outcome +900
        engine.StartGame(new[] { true, true, true, true }, 8000);
        var player = engine.Players[0];
        player.Position = 8; // 城市税

        var tax = engine.ResolveLanding(player, "", false, false);
        Assert.Equal(7200, player.Cash);
        Assert.Contains(tax.MoneyChanges, c => c.Player == player && c.Amount == -800);

        player.Position = 7; // 机会
        var chance = engine.ResolveLanding(player, "", false, false);
        Assert.Equal(8100, player.Cash);
        Assert.Contains("中彩票", chance.Message);
        Assert.Contains(chance.MoneyChanges, c => c.Player == player && c.Amount == 900);
    }

    [Fact]
    public void ChanceCard_AddsCardToInventory()
    {
        var engine = new GameEngine(new SequenceRandom(20, (int)CardType.Build));
        engine.StartGame(new[] { true, true, true, true }, 8000);
        var player = engine.Players[0];
        player.Position = 7; // 机会

        var outcome = engine.ResolveLanding(player, "", false, false);

        Assert.Equal(1, player.Cards[CardType.Build]);
        Assert.Contains("获得一张 建房卡", outcome.Message);
        Assert.Null(outcome.StationToVisit);
    }

    [Fact]
    public void ChanceStation_ReturnsStationWithoutMoving()
    {
        var engine = new GameEngine(new SequenceRandom(70, 2)); // stations[2] = 北京站
        engine.StartGame(new[] { true, true, true, true }, 8000);
        var player = engine.Players[0];
        player.Position = 7; // 机会

        var outcome = engine.ResolveLanding(player, "", false, false);

        Assert.Equal("北京站", outcome.StationToVisit);
        Assert.Equal(7, player.Position);
        Assert.Contains("目的地是 北京站", outcome.Message);
    }

    [Fact]
    public void BuyProperty_AllowsSpendingDownToZero_AndRejectsInsufficientOrOwned()
    {
        var engine = CreateStartedGame();
        var player = engine.Players[0];
        var space = Space(engine, "柳岸街"); // price 600
        player.Cash = 600;

        Assert.True(engine.BuyProperty(player, space));
        Assert.Equal(0, player.Cash);
        Assert.Equal(0, space.Owner);
        Assert.Empty(engine.ApplyEliminations());
        Assert.False(engine.BuyProperty(player, space));

        var other = engine.Players[1];
        other.Cash = 599;
        var space2 = Space(engine, "桂花巷"); // 800
        Assert.False(engine.BuyProperty(other, space2));
        Assert.Equal(599, other.Cash);
        Assert.Equal(-1, space2.Owner);
    }

    [Fact]
    public void SpyCannotBuyProperty_OrBuildHouse()
    {
        var engine = CreateStartedGame();
        var player = engine.Players[0];
        player.IsSpy = true;
        var space = Space(engine, "柳岸街");
        Assert.False(engine.BuyProperty(player, space));

        space.Owner = 0;
        Assert.False(engine.CanBuild(player, space));
        Assert.False(engine.BuildHouse(player, space));
    }

    [Fact]
    public void BuildHouse_Costs500_BuildsUpToHotel_AndWorksAtZeroBalance()
    {
        var engine = CreateStartedGame();
        var player = engine.Players[0];
        var space = Space(engine, "柳岸街");
        space.Owner = 0;
        player.Cash = 2500;

        for (var i = 0; i < 4; i++)
            Assert.True(engine.BuildHouse(player, space));
        Assert.Equal(4, space.HouseCount);
        Assert.False(space.HasHotel);
        Assert.Equal(500, player.Cash);

        Assert.True(engine.BuildHouse(player, space));
        Assert.True(space.HasHotel);
        Assert.Equal(0, player.Cash);
        Assert.False(engine.BuildHouse(player, space));
    }

    [Fact]
    public void BuildHouse_NotAllowedOnStation()
    {
        var engine = CreateStartedGame();
        var player = engine.Players[0];
        var station = Space(engine, "澳门站");
        station.Owner = 0;
        Assert.False(engine.CanBuild(player, station));
    }

    [Fact]
    public void PropertyCard_PaysDoublePrice_ToOwner_AndTransfersOwnership()
    {
        var engine = CreateStartedGame();
        var buyer = engine.Players[0];
        var seller = engine.Players[1];
        var space = Space(engine, "柳岸街"); // 600 -> 1200
        space.Owner = 1;
        buyer.Cards[CardType.Property] = 1;
        buyer.Cash = 1200;

        Assert.True(engine.CanUsePropertyCard(buyer, space));
        var (success, sellerResult, price) = engine.UsePropertyCard(buyer, space);

        Assert.True(success);
        Assert.Same(seller, sellerResult);
        Assert.Equal(1200, price);
        Assert.Equal(0, buyer.Cash);
        Assert.Equal(9200, seller.Cash);
        Assert.Equal(0, space.Owner);
    }

    [Fact]
    public void PropertyCard_NotUsableWhenInsufficientCash_OrOwnProperty_OrUnowned()
    {
        var engine = CreateStartedGame();
        var player = engine.Players[0];
        player.Cards[CardType.Property] = 1;
        var space = Space(engine, "柳岸街");
        Assert.False(engine.CanUsePropertyCard(player, space)); // unowned

        space.Owner = 0;
        Assert.False(engine.CanUsePropertyCard(player, space)); // own

        space.Owner = 1;
        player.Cash = 1199;
        Assert.False(engine.CanUsePropertyCard(player, space)); // insufficient 2x price

        player.Cash = 1200;
        Assert.True(engine.CanUsePropertyCard(player, space));
    }

    [Fact]
    public void RobCard_OnlyUsableWhenAnOpponentHasStrictlyMoreCash()
    {
        var engine = CreateStartedGame();
        var player = engine.Players[0];
        player.Cards[CardType.Rob] = 1;

        // Richest (strictly): cannot use
        player.Cash = 9000;
        Assert.False(engine.IsRobCardUsable(player));
        Assert.False(engine.UseRobCard(player).Success);

        // Tied richest: cannot use
        player.Cash = 8000;
        Assert.False(engine.IsRobCardUsable(player));

        // Someone richer: steals half from the richest opponent
        player.Cash = 1000;
        engine.Players[1].Cash = 5000;
        engine.Players[2].Cash = 3000;
        engine.Players[3].IsEliminated = true;
        Assert.True(engine.IsRobCardUsable(player));

        var (success, victim, stolen) = engine.UseRobCard(player);
        Assert.True(success);
        Assert.Same(engine.Players[1], victim);
        Assert.Equal(2500, stolen);
        Assert.Equal(3500, player.Cash);
        Assert.Equal(2500, engine.Players[1].Cash);
    }

    [Fact]
    public void BuildAndDemolishCards_FreeEffects_AllowNonOwnedProperty()
    {
        var engine = CreateStartedGame();
        var space = Space(engine, "柳岸街");
        space.Owner = 2; // 别人的地也可以使用建房/拆房卡（故意设计）

        Assert.True(GameEngine.ApplyBuildCard(space));
        Assert.True(GameEngine.ApplyBuildCard(space));
        Assert.True(GameEngine.ApplyBuildCard(space));
        Assert.True(GameEngine.ApplyBuildCard(space));
        Assert.Equal(4, space.HouseCount);
        Assert.True(GameEngine.ApplyBuildCard(space));
        Assert.True(space.HasHotel);
        Assert.False(GameEngine.ApplyBuildCard(space));

        Assert.True(GameEngine.ApplyDemolishCard(space));
        Assert.False(space.HasHotel);
        Assert.Equal(4, space.HouseCount);
        Assert.True(GameEngine.ApplyDemolishCard(space));
        Assert.Equal(3, space.HouseCount);
        Assert.Equal(2, space.Owner);
    }

    [Fact]
    public void DemolishCard_NotUsableWithoutBuildings()
    {
        var space = Space(CreateStartedGame(), "柳岸街");
        Assert.False(GameEngine.CanDemolish(space));
        Assert.False(GameEngine.ApplyDemolishCard(space));
        Assert.False(GameEngine.ApplyDemolishCard(Space(CreateStartedGame(), "澳门站")));
    }

    [Fact]
    public void NextActivePlayer_SkipsEliminatedPlayers()
    {
        var engine = CreateStartedGame();
        engine.Players[1].IsEliminated = true;
        engine.Players[2].IsEliminated = true;
        Assert.Equal(3, engine.GetNextActivePlayer(0));
        Assert.Equal(0, engine.GetNextActivePlayer(3));
        Assert.Equal(3, engine.GetNextActivePlayer(1));
    }

    [Fact]
    public void CardSelectionHelpers_ReflectPossession()
    {
        var engine = CreateStartedGame();
        var player = engine.Players[0];
        var space = Space(engine, "柳岸街");
        space.Owner = 1;
        player.Cash = 100; // cannot afford property card
        Assert.False(engine.HasUsableCard(player, space));

        player.Cards[CardType.Spy] = 1;
        Assert.True(player.HasCard(CardType.Spy));
        Assert.True(engine.HasUsableCard(player, space));

        player.Cards[CardType.Spy] = 0;
        player.Cards[CardType.Demolish] = 1;
        Assert.False(engine.HasUsableCard(player, space));
        space.HouseCount = 1;
        Assert.True(engine.HasUsableCard(player, space));
    }

    [Fact]
    public void ResetForLobby_RestoresPlayersAndBoard()
    {
        var engine = CreateStartedGame();
        var player = engine.Players[0];
        player.Position = 10;
        player.IsSpy = true;
        player.IsEliminated = true;
        player.TurnsToSkip = 1;
        player.Cards[CardType.Rob] = 2;
        var space = Space(engine, "柳岸街");
        space.Owner = 0;
        space.HouseCount = 4;
        space.HasHotel = true;

        engine.ResetForLobby(6000);

        Assert.All(engine.Players, p =>
        {
            Assert.Equal(0, p.Position);
            Assert.Equal(6000, p.Cash);
            Assert.False(p.IsSpy);
            Assert.False(p.IsEliminated);
            Assert.Equal(0, p.TurnsToSkip);
            Assert.Empty(p.Cards);
        });
        Assert.Equal(-1, space.Owner);
        Assert.Equal(0, space.HouseCount);
        Assert.False(space.HasHotel);
    }

    [Fact]
    public void GameSpeed_ControlsStartBonus_WithBalancedDefault()
    {
        var engine = new GameEngine();
        Assert.Equal(GameSpeed.Balanced, engine.Speed);
        Assert.Equal(1500, engine.StartBonus);

        var expected = new Dictionary<GameSpeed, int>
        {
            [GameSpeed.UltraFast] = 500,
            [GameSpeed.Fast] = 1000,
            [GameSpeed.Balanced] = 1500,
            [GameSpeed.Slow] = 2000
        };
        foreach (var pair in expected)
        {
            var game = CreateStartedGame();
            game.Speed = pair.Key;
            var player = game.Players[0];
            player.Position = 23;
            game.MovePlayerSteps(player, 1);
            Assert.Equal(8000 + pair.Value, player.Cash);
        }
    }

    [Fact]
    public void StartGame_UsesPlayerControlModes_AndSkipsInactivePlayers()
    {
        var engine = new GameEngine();
        engine.Players[0].Control = PlayerControl.Auto;
        engine.Players[1].Control = PlayerControl.Inactive;
        engine.Players[2].Control = PlayerControl.SemiAuto;
        engine.Players[3].Control = PlayerControl.Inactive;

        Assert.Equal(0, engine.StartGame(4000));
        Assert.False(engine.Players[0].IsEliminated);
        Assert.True(engine.Players[1].IsEliminated);
        Assert.False(engine.Players[2].IsEliminated);
        Assert.True(engine.Players[3].IsEliminated);
        Assert.Equal(PlayerControl.Auto, engine.Players[0].Control);
        Assert.Equal(PlayerControl.SemiAuto, engine.Players[2].Control);
        Assert.Equal(4000, engine.Players[0].Cash);
        Assert.Equal(4000, engine.Players[2].Cash);

        engine.Players[0].Control = PlayerControl.Inactive;
        engine.Players[2].Control = PlayerControl.Inactive;
        Assert.Throws<InvalidOperationException>(() => engine.StartGame(4000));
    }

    [Fact]
    public void SnapshotStore_RoundTripsFullGameState()
    {
        var engine = CreateStartedGame(7000, true, true, true, false);
        var player = engine.Players[0];
        player.Position = 9;
        player.Cash = 4321;
        player.TurnsToSkip = 2;
        player.IsSpy = true;
        player.Control = PlayerControl.Auto;
        player.Cards[CardType.Rob] = 2;
        player.Cards[CardType.Spy] = 1;
        engine.Players[2].Control = PlayerControl.SemiAuto;
        engine.Speed = GameSpeed.Fast;
        var space = Space(engine, "柳岸街");
        space.Owner = 0;
        space.HouseCount = 3;
        space.HasHotel = true;

        var path = Path.Combine(Path.GetTempPath(), $"qiangshouqi-snapshot-{Guid.NewGuid():N}.txt");
        try
        {
            GameSnapshotStore.Save(path, engine, 2, true, false, true, 7);
            var snapshot = GameSnapshotStore.Load(path);
            Assert.NotNull(snapshot);

            var restored = new GameEngine();
            Assert.True(GameSnapshotStore.Apply(snapshot!, restored));
            Assert.Equal(2, snapshot!.CurrentPlayer);
            Assert.Equal(7, snapshot.TurnNumber);
            Assert.True(snapshot.RolledThisTurn);
            Assert.False(snapshot.AwaitingDecision);
            Assert.True(snapshot.AwaitingConstruction);
            Assert.Equal(GameSpeed.Fast, restored.Speed);
            Assert.Equal(1000, restored.StartBonus);

            var restoredPlayer = restored.Players[0];
            Assert.Equal(PlayerControl.Auto, restoredPlayer.Control);
            Assert.Equal(9, restoredPlayer.Position);
            Assert.Equal(4321, restoredPlayer.Cash);
            Assert.Equal(2, restoredPlayer.TurnsToSkip);
            Assert.True(restoredPlayer.IsSpy);
            Assert.False(restoredPlayer.IsEliminated);
            Assert.Equal(2, restoredPlayer.Cards[CardType.Rob]);
            Assert.Equal(1, restoredPlayer.Cards[CardType.Spy]);
            Assert.Equal(PlayerControl.SemiAuto, restored.Players[2].Control);
            Assert.True(restored.Players[3].IsEliminated);

            var restoredSpace = Space(restored, "柳岸街");
            Assert.Equal(0, restoredSpace.Owner);
            Assert.Equal(3, restoredSpace.HouseCount);
            Assert.True(restoredSpace.HasHotel);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void SnapshotStore_ReturnsNullForMissingOrCorruptFile()
    {
        var missing = Path.Combine(Path.GetTempPath(), $"qiangshouqi-missing-{Guid.NewGuid():N}.txt");
        Assert.Null(GameSnapshotStore.Load(missing));

        var corrupt = Path.Combine(Path.GetTempPath(), $"qiangshouqi-corrupt-{Guid.NewGuid():N}.txt");
        try
        {
            File.WriteAllText(corrupt, "not-a-snapshot");
            Assert.Null(GameSnapshotStore.Load(corrupt));
        }
        finally
        {
            if (File.Exists(corrupt))
                File.Delete(corrupt);
        }
    }

    [Fact]
    public void RecordStore_AppendsLoadsAndKeepsMostRecentEntries()
    {
        var path = Path.Combine(Path.GetTempPath(), $"qiangshouqi-records-{Guid.NewGuid():N}.txt");
        try
        {
            GameRecordStore.Append(path, new GameRecord
            {
                EndedAt = new DateTime(2027, 1, 2, 10, 0, 0),
                WinnerIndex = 1,
                PlayerCount = 3,
                Rounds = 12,
                DurationSeconds = 95
            });
            GameRecordStore.Append(path, new GameRecord
            {
                EndedAt = new DateTime(2027, 1, 2, 11, 30, 0),
                WinnerIndex = 3,
                PlayerCount = 4,
                Rounds = 20,
                DurationSeconds = 200,
                FinalCash = new[] { 1200, -300, 4500, int.MinValue }
            }, maxRecords: 1);

            var records = GameRecordStore.Load(path);
            var record = Assert.Single(records);
            Assert.Equal(new DateTime(2027, 1, 2, 11, 30, 0), record.EndedAt);
            Assert.Equal(3, record.WinnerIndex);
            Assert.Equal(4, record.PlayerCount);
            Assert.Equal(20, record.Rounds);
            Assert.Equal(200, record.DurationSeconds);
            Assert.Equal(new[] { 1200, -300, 4500, int.MinValue }, record.FinalCash);
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }
}
