using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Dispatching;
using MauiAppQiangShouQi.Game;
using Player = MauiAppQiangShouQi.Game.PlayerState;
using BoardSpace = MauiAppQiangShouQi.Game.BoardSpaceState;
using SpaceType = MauiAppQiangShouQi.Game.SpaceType;
using CardType = MauiAppQiangShouQi.Game.CardType;

namespace MauiAppQiangShouQi;

public enum RemoteKey { None, Up, Down, Left, Right, Select, Back }

public partial class MainPage : ContentPage
{
    private const int BoardColumns = GameEngine.BoardColumns;
    private const int BoardRows = GameEngine.BoardRows;
    private readonly Random random = new();
    private readonly GameEngine engine = new();
    private List<Player> players => engine.Players;
    private List<BoardSpace> spaces => engine.Spaces;
    private readonly List<Label> spaceDetailsLabels = new();
    private readonly List<HorizontalStackLayout> spaceTokensLayouts = new();
    private readonly List<Border> spaceTiles = new();
    private readonly List<InnerSpace> innerSpaces = new()
    {
        new("星", 1, 1),
        new("翡", 1, 2),
        new("湖", 1, 3),
        new("北", 1, 4),
        new("榕", 1, 5),
        new("银", 1, 6),
        new("锦", 1, 7),
        new("广", 2, 1),
        new("上", 2, 7),
        new("海", 3, 1),
        new("梧", 3, 2),
        new("晨", 3, 3),
        new("澳", 3, 4),
        new("桂", 3, 5),
        new("柳", 3, 6),
        new("云", 3, 7)
    };

    private int currentPlayer;
    private bool awaitingDecision;
    private bool awaitingConstruction;
    private bool choosingCard;
    private bool choosingPlayerCount = true;
    private bool rolledThisTurn;
    private bool gameOver;
    private bool isRollingDice;
    private bool isTurnBusy;
    private int diceFace = 1;
    private Border diceBox = null!;
    private readonly List<Ellipse> dicePips = new();
    private readonly List<Label> scoreLabels = new();
    private View? currentPlayerToken;
    private bool tokenBlinkHighlight;
    private IDispatcherTimer? tokenBlinkTimer;
    private bool isModalOpen;
    private int startingCash = 8000;
    private readonly bool[] selectedPlayers = { true, true, true, true };
    private Button[] playerToggleButtons = null!;
    private StatusTextProxy StatusLabel { get; set; } = null!;
    private int gameSession;
    public static MainPage? Current { get; private set; }
    public static bool IsTvDevice { get; set; }
    private Dictionary<Button, EventHandler> remoteHandlers = null!;
    private Button[] remotePanelOrder = null!;
    private Button[] remoteSettingsOrder = null!;
    private Button[] remoteCardOrder = null!;
    private Button[] remoteConfirmOrder = null!;
    private Button? remoteFocusedButton;

    public MainPage()
    {
        InitializeComponent();
        Current = this;
        StatusLabel = new StatusTextProxy(StatusLabelView, players);
        BuildBoard();
        tokenBlinkTimer = Dispatcher.CreateTimer();
        tokenBlinkTimer.Interval = TimeSpan.FromMilliseconds(420);
        tokenBlinkTimer.Tick += (_, _) =>
        {
            tokenBlinkHighlight = !tokenBlinkHighlight;
            ApplyTokenBlink();
        };
        tokenBlinkTimer.Start();
        playerToggleButtons = new[] { Player1ToggleButton, Player2ToggleButton, Player3ToggleButton, Player4ToggleButton };
        RefreshSettingsUi();
        InstructionsLabel.Text = """
            游戏目标
            • 2~4 位玩家轮流掷骰子，每人初始金币可在“游戏设置”中调整（默认 8000）。
            • 金币小于 0 时破产出局，最后剩下的玩家获胜；金币恰好为 0 不会出局，仍可进行不花钱的操作。
            • 电视遥控器：方向键移动焦点，确认键选择，返回键关闭弹窗或退出卡片菜单。

            行棋与起点
            • 点击“掷骰子”后点数滚动，点击“停！”锁定点数，棋子逐格前进。
            • 经过或停在起点格可获得 2000 金币；经过间谍格（未停在间谍格）会解除间谍身份。

            地产与租金
            • 停在无主地产可以购买；停在他人地产需支付租金；停在自有地产可以花 500 金币建房（最多 4 栋房屋，再建一次升级酒店）。
            • 地产有主后，外圈地块与对应内圈格会用亮粉色描边配对标记，内圈颜色代表所属玩家。
            • 向其他玩家付款时若现金不足，会交出全部剩余金币并破产出局（例如有 200 却要付 500，对方只收到 200）。
            • 淘汰玩家的地产会变为无主，但房屋/酒店保留，其他玩家可以购买。

            特殊格子
            • 机会：随机获得/失去金币、获得一张卡片，或前往随机车站。前往车站时会先停在机会格显示机会结果，再逐格前往车站，途中经过起点和间谍格照常结算。
            • 城市税：缴纳 800 金币。
            • 坐牢：下一回合停留一次。
            • 间谍格：切换间谍身份；间谍停在他人地产时反过来向业主收取租金。

            卡片
            • 间谍卡：立即切换间谍身份。
            • 购地卡：支付 2 倍地价购买所在格的他人地产。
            • 建房卡：免费在所在格建造房屋或升级酒店。
            • 拆房卡：拆除所在格的一栋房屋，或将酒店降级为 4 栋房屋。
            • 抢钱卡：抢走金币最多的对手一半金币；自己金币最多（或并列最多）时不能使用。
            """;
        InitializeRemoteNavigation();
        StatusLabel.Text = GetPreGameStatusText();
        RefreshGame();
        if (IsTvDevice)
            SetRemoteFocus(StartGameButton);
    }

    private string GetPreGameStatusText() =>
        $"已选 {selectedPlayers.Count(selected => selected)} 位玩家，每人 {startingCash} 金币。可打开“游戏设置”调整，点击“开始游戏”开局。";

    private void InitializeRemoteNavigation()
    {
        remoteHandlers = new Dictionary<Button, EventHandler>
        {
            [StartGameButton] = OnStartGameClicked,
            [SettingsButton] = OnSettingsClicked,
            [InstructionsButton] = OnInstructionsClicked,
            [RollButton] = OnRollClicked,
            [StopRollButton] = OnStopRollClicked,
            [UseCardsButton] = OnUseCardsClicked,
            [BuyButton] = OnBuyClicked,
            [BuildButton] = OnBuildClicked,
            [EndTurnButton] = OnEndTurnClicked,
            [SpyCardButton] = OnSpyCardClicked,
            [PropertyCardButton] = OnPropertyCardClicked,
            [BuildCardButton] = OnBuildCardClicked,
            [DemolishCardButton] = OnDemolishCardClicked,
            [RobCardButton] = OnRobCardClicked,
            [BackFromCardsButton] = OnBackFromCardsClicked,
            [RestartButton] = OnRestartClicked,
            [Player1ToggleButton] = OnPlayerToggleClicked,
            [Player2ToggleButton] = OnPlayerToggleClicked,
            [Player3ToggleButton] = OnPlayerToggleClicked,
            [Player4ToggleButton] = OnPlayerToggleClicked,
            [CashMinusButton] = OnCashMinusClicked,
            [CashPlusButton] = OnCashPlusClicked,
            [SaveSettingsButton] = OnSaveSettingsClicked,
            [CloseInstructionsButton] = OnCloseInstructionsClicked,
            [CancelRestartButton] = OnCancelRestartClicked,
            [ConfirmRestartButton] = OnConfirmRestartClicked,
        };
        remotePanelOrder = new[]
        {
            StartGameButton, SettingsButton, InstructionsButton,
            RollButton, StopRollButton, UseCardsButton, BuyButton, BuildButton, EndTurnButton,
            SpyCardButton, PropertyCardButton, BuildCardButton, DemolishCardButton, RobCardButton, BackFromCardsButton,
            RestartButton
        };
        remoteSettingsOrder = new[] { Player1ToggleButton, Player2ToggleButton, Player3ToggleButton, Player4ToggleButton, CashMinusButton, CashPlusButton, SaveSettingsButton };
        remoteCardOrder = new[] { SpyCardButton, PropertyCardButton, BuildCardButton, DemolishCardButton, RobCardButton, BackFromCardsButton };
        remoteConfirmOrder = new[] { CancelRestartButton, ConfirmRestartButton };
    }

    public bool HandleRemoteKey(RemoteKey key)
    {
        if (key == RemoteKey.Back)
        {
            if (isModalOpen)
            {
                CloseModal();
                SetRemoteFocus(choosingPlayerCount ? StartGameButton : (RestartButton.IsVisible ? RestartButton : null));
                return true;
            }
            if (choosingCard)
            {
                OnBackFromCardsClicked(null, EventArgs.Empty);
                return true;
            }
            return false;
        }

        if (InstructionsPanel.IsVisible && (key == RemoteKey.Up || key == RemoteKey.Down))
        {
            _ = ScrollInstructionsAsync(key == RemoteKey.Down ? 90 : -90);
            return true;
        }

        var buttons = GetRemoteButtons();
        if (buttons.Count == 0)
            return true;

        if (key == RemoteKey.Select)
        {
            var target = remoteFocusedButton != null && buttons.Contains(remoteFocusedButton) ? remoteFocusedButton : buttons[0];
            SetRemoteFocus(target);
            if (remoteHandlers.TryGetValue(target, out var handler))
                handler(target, EventArgs.Empty);
            return true;
        }

        var currentIndex = remoteFocusedButton != null ? buttons.IndexOf(remoteFocusedButton) : -1;
        int nextIndex;
        if (currentIndex < 0)
            nextIndex = key == RemoteKey.Up || key == RemoteKey.Left ? buttons.Count - 1 : 0;
        else if (key == RemoteKey.Up || key == RemoteKey.Left)
            nextIndex = (currentIndex - 1 + buttons.Count) % buttons.Count;
        else
            nextIndex = (currentIndex + 1) % buttons.Count;
        SetRemoteFocus(buttons[nextIndex]);
        return true;
    }

    private List<Button> GetRemoteButtons()
    {
        if (isModalOpen)
        {
            if (RestartConfirmPanel.IsVisible)
                return FilterVisibleButtons(remoteConfirmOrder);
            if (InstructionsPanel.IsVisible)
                return FilterVisibleButtons(new[] { CloseInstructionsButton });
            if (SettingsPanel.IsVisible)
                return FilterVisibleButtons(remoteSettingsOrder);
            return new List<Button>();
        }
        if (choosingCard)
            return FilterVisibleButtons(remoteCardOrder);
        return FilterVisibleButtons(remotePanelOrder);
    }

    private static List<Button> FilterVisibleButtons(IEnumerable<Button> buttons) =>
        buttons.Where(button => button.IsVisible && button.IsEnabled).ToList();

    private void SetRemoteFocus(Button? button)
    {
        if (button != null && (!button.IsVisible || !button.IsEnabled))
            button = null;
        if (remoteFocusedButton == button)
            return;
        if (remoteFocusedButton != null)
        {
            remoteFocusedButton.Scale = 1;
            remoteFocusedButton.ClearValue(VisualElement.ShadowProperty);
        }
        remoteFocusedButton = button;
        if (button == null)
            return;
        button.Scale = 1.05;
        button.Shadow = new Shadow { Brush = new SolidColorBrush(Color.FromArgb("#FFD84D")), Opacity = 1, Radius = 14, Offset = new Point(0, 0) };
        if (SettingsPanel.IsVisible && remoteSettingsOrder.Contains(button))
            _ = SettingsScrollView.ScrollToAsync(button, ScrollToPosition.MakeVisible, false);
        else if (remotePanelOrder.Contains(button))
            _ = RightScrollView.ScrollToAsync(button, ScrollToPosition.MakeVisible, false);
    }

    private async Task ScrollInstructionsAsync(double delta)
    {
        var max = Math.Max(0, InstructionsScrollView.ContentSize.Height - InstructionsScrollView.Height);
        var target = Math.Clamp(InstructionsScrollView.ScrollY + delta, 0, max);
        await InstructionsScrollView.ScrollToAsync(0, target, false);
    }

    private void OnCashMinusClicked(object? sender, EventArgs e) => AdjustStartingCash(-1000);

    private void OnCashPlusClicked(object? sender, EventArgs e) => AdjustStartingCash(1000);

    private void AdjustStartingCash(int delta)
    {
        var current = int.TryParse(StartingCashEntry.Text?.Trim(), out var value) ? value : startingCash;
        var next = Math.Clamp(current + delta, 1, GameEngine.MaxStartingCash);
        StartingCashEntry.Text = next.ToString();
        SettingsHintLabel.Text = string.Empty;
    }

    private void RefreshSettingsUi()
    {
        if (playerToggleButtons == null)
            return;
        for (var index = 0; index < playerToggleButtons.Length; index++)
        {
            var selected = selectedPlayers[index];
            var button = playerToggleButtons[index];
            button.Text = (selected ? "✓ " : "") + $"{players[index].Name}：{players[index].Icon}";
            button.BackgroundColor = Color.FromArgb(selected ? "#207C5E" : "#EDF4F0");
            button.TextColor = Color.FromArgb(selected ? "#FFFFFF" : "#173F3A");
            button.BorderColor = Color.FromArgb(selected ? "#145C46" : "#B9CFCA");
        }
    }

    private void OnInstructionsClicked(object? sender, EventArgs e)
    {
        if (!choosingPlayerCount || isModalOpen)
            return;
        isModalOpen = true;
        InstructionsPanel.IsVisible = true;
        SettingsPanel.IsVisible = false;
        ModalLayer.IsVisible = true;
        RightPanel.IsEnabled = false;
        SetRemoteFocus(CloseInstructionsButton);
    }

    private void OnCloseInstructionsClicked(object? sender, EventArgs e)
    {
        CloseModal();
        SetRemoteFocus(InstructionsButton.IsVisible ? InstructionsButton : null);
    }

    private void OnSettingsClicked(object? sender, EventArgs e)
    {
        if (!choosingPlayerCount || isModalOpen)
            return;
        isModalOpen = true;
        SettingsHintLabel.Text = string.Empty;
        StartingCashEntry.Text = startingCash.ToString();
        RefreshSettingsUi();
        SettingsPanel.IsVisible = true;
        InstructionsPanel.IsVisible = false;
        ModalLayer.IsVisible = true;
        RightPanel.IsEnabled = false;
        SetRemoteFocus(Player1ToggleButton);
    }

    private void CloseModal()
    {
        isModalOpen = false;
        ModalLayer.IsVisible = false;
        InstructionsPanel.IsVisible = false;
        SettingsPanel.IsVisible = false;
        RestartConfirmPanel.IsVisible = false;
        RightPanel.IsEnabled = true;
        SetRemoteFocus(null);
    }

    private void OnPlayerToggleClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: string value } || !int.TryParse(value, out var index) || index < 0 || index >= selectedPlayers.Length)
            return;
        if (selectedPlayers[index] && selectedPlayers.Count(selected => selected) <= 2)
        {
            SettingsHintLabel.Text = "至少需要选择 2 位玩家。";
            return;
        }
        selectedPlayers[index] = !selectedPlayers[index];
        SettingsHintLabel.Text = string.Empty;
        RefreshSettingsUi();
        StatusLabel.Text = GetPreGameStatusText();
        RefreshGame();
    }

    private void OnSaveSettingsClicked(object? sender, EventArgs e)
    {
        if (!int.TryParse(StartingCashEntry.Text?.Trim(), out var cash) || cash <= 0 || cash > GameEngine.MaxStartingCash)
        {
            SettingsHintLabel.Text = "请输入 1 ~ 1000000 之间的整数金币数。";
            return;
        }
        startingCash = cash;
        CloseModal();
        StatusLabel.Text = GetPreGameStatusText();
        RefreshGame();
        SetRemoteFocus(StartGameButton.IsVisible ? StartGameButton : null);
    }

    private void OnStartGameClicked(object? sender, EventArgs e)
    {
        if (isModalOpen || !choosingPlayerCount)
            return;
        if (selectedPlayers.Count(selected => selected) < 2)
        {
            StatusLabel.Text = "至少需要选择 2 位玩家。";
            return;
        }
        currentPlayer = engine.StartGame(selectedPlayers, startingCash);
        awaitingDecision = false; awaitingConstruction = false; choosingCard = false; choosingPlayerCount = false; rolledThisTurn = false; gameOver = false; isTurnBusy = false; isRollingDice = false;
        StatusLabel.Text = $"新的一局开始，{players[currentPlayer].Name} 先行动。";
        RefreshGame();
        SetRemoteFocus(RollButton.IsVisible ? RollButton : null);
    }

    private void ApplyTokenBlink()
    {
        if (currentPlayerToken == null)
            return;
        currentPlayerToken.Scale = tokenBlinkHighlight ? 1.3 : 1.0;
        currentPlayerToken.Opacity = tokenBlinkHighlight ? 1.0 : 0.35;
    }

    private void ShowMoneyChanges(params (Player Player, int Amount)[] changes)
    {
        var items = changes.Where(change => change.Amount != 0).OrderByDescending(change => change.Amount).ToList();
        if (items.Count == 0)
            return;

        FloatingLayer.Children.Clear();
        var baseFontSize = Math.Clamp(BoardArea.Width / 16, 26, 44) * 3;
        var spacing = 14;
        var texts = items.Select(change => change.Amount > 0 ? $"+{change.Amount}" : change.Amount.ToString()).ToList();
        var totalChars = texts.Sum(text => text.Length);
        var maxRowWidth = Math.Max(120, BoardArea.Width * 0.94);
        var estimatedWidth = totalChars * 0.62 * baseFontSize + spacing * (items.Count - 1);
        var fontSize = estimatedWidth > maxRowWidth
            ? Math.Max(24, (maxRowWidth - spacing * (items.Count - 1)) / (totalChars * 0.62))
            : baseFontSize;
        var row = new HorizontalStackLayout
        {
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            Spacing = spacing,
            Opacity = 0,
            TranslationY = 65
        };
        for (var index = 0; index < items.Count; index++)
        {
            var (player, amount) = items[index];
            row.Children.Add(new Label
            {
                Text = texts[index],
                TextColor = Color.FromArgb(player.Color),
                FontSize = fontSize,
                FontAttributes = FontAttributes.Bold,
                FontAutoScalingEnabled = false,
                Shadow = new Shadow { Brush = new SolidColorBrush(Colors.Black), Opacity = 0.6f, Offset = new Point(0, 3), Radius = 8 }
            });
        }
        FloatingLayer.Children.Add(row);
        _ = AnimateMoneyOverlayAsync(row);
    }

    private async Task AnimateMoneyOverlayAsync(View row)
    {
        await Task.WhenAll(
            row.FadeToAsync(1, 180, Easing.CubicOut),
            row.TranslateToAsync(0, 0, 220, Easing.CubicOut));
        await Task.Delay(600);
        if (row.Parent == null)
            return;
        await Task.WhenAll(
            row.FadeToAsync(0, 450, Easing.CubicIn),
            row.TranslateToAsync(0, -95, 450, Easing.CubicIn));
        if (row.Parent is Layout layout)
            layout.Remove(row);
    }

    private void OnBoardAreaSizeChanged(object? sender, EventArgs e)
    {
        const double boardAspectRatio = 2.0;
        var boardFrameWidth = BoardFrame.Padding.Left + BoardFrame.Padding.Right + BoardFrame.StrokeThickness * 2;
        var boardFrameHeight = BoardFrame.Padding.Top + BoardFrame.Padding.Bottom + BoardFrame.StrokeThickness * 2;
        var availableWidth = Math.Max(0, BoardArea.Width - boardFrameWidth);
        var availableHeight = Math.Max(0, BoardArea.Height - boardFrameHeight);
        var boardWidth = Math.Min(availableWidth, availableHeight * boardAspectRatio);
        if (boardWidth <= 0) return;

        BoardGrid.WidthRequest = boardWidth;
        BoardGrid.HeightRequest = boardWidth / boardAspectRatio;
        RefreshGame();
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (width <= 0 || RootGrid.ColumnDefinitions.Count < 2)
            return;

        var narrow = width < 700;
        RootGrid.ColumnDefinitions[0].Width = new GridLength(narrow ? 1.35 : 1.6, GridUnitType.Star);
        RootGrid.ColumnDefinitions[1].Width = new GridLength(narrow ? 0.65 : 0.4, GridUnitType.Star);
    }

    private void BuildBoard()
    {
        for (var index = 0; index < BoardRows; index++)
        {
            BoardGrid.RowDefinitions.Add(new RowDefinition(GridLength.Star));
        }
        for (var index = 0; index < BoardColumns; index++)
        {
            BoardGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        }

        var scoreGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitionCollection
            {
                new(GridLength.Star),
                new(GridLength.Star)
            },
            RowDefinitions = new RowDefinitionCollection
            {
                new(GridLength.Star),
                new(GridLength.Star)
            },
            ColumnSpacing = 8,
            RowSpacing = 2,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Fill
        };
        for (var index = 0; index < players.Count; index++)
        {
            var scoreLabel = new Label { FontAutoScalingEnabled = false, FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb(players[index].Color), HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center, LineBreakMode = LineBreakMode.TailTruncation };
            scoreLabels.Add(scoreLabel);
            scoreGrid.Add(scoreLabel, index % 2, index / 2);
        }
        var pipGrid = new Grid { Padding = 3 };
        for (var r = 0; r < 3; r++) pipGrid.RowDefinitions.Add(new RowDefinition(GridLength.Star));
        for (var c = 0; c < 3; c++) pipGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        for (var i = 0; i < 9; i++)
        {
            var pip = new Ellipse
            {
                Fill = new SolidColorBrush(Color.FromArgb(i == 4 ? "#D93B3B" : "#1F2D2C")),
                WidthRequest = 8,
                HeightRequest = 8,
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
                IsVisible = false
            };
            dicePips.Add(pip);
            pipGrid.Add(pip, i % 3, i / 3);
        }
        diceBox = new Border
        {
            BackgroundColor = Colors.White,
            Stroke = Color.FromArgb("#173F3A"),
            StrokeThickness = 1.5,
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            WidthRequest = 36,
            HeightRequest = 36,
            VerticalOptions = LayoutOptions.Center,
            HorizontalOptions = LayoutOptions.Center,
            Content = pipGrid
        };
        SetDiceFace(6);

        var centerContent = new Grid
        {
            ColumnDefinitions = new ColumnDefinitionCollection
            {
                new(GridLength.Auto),
                new(GridLength.Auto),
                new(GridLength.Star)
            },
            ColumnSpacing = 8,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Center
        };
        centerContent.Add(new VerticalStackLayout
        {
            HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center, Spacing = 3,
            Children =
            {
                diceBox,
                new Label { Text = "城市大亨", FontAutoScalingEnabled = false, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center }
            }
        }, 0, 0);
        centerContent.Add(new BoxView { WidthRequest = 1, Color = Color.FromArgb("#74B6A1"), VerticalOptions = LayoutOptions.Fill, Margin = new Thickness(0, 6) }, 1, 0);
        centerContent.Add(scoreGrid, 2, 0);

        var center = new Border
        {
            BackgroundColor = Color.FromArgb("#0E5654"), StrokeThickness = 0, Padding = new Thickness(8, 4),
            Content = centerContent
        };
        Grid.SetRow(center, 2); Grid.SetColumn(center, 2); Grid.SetColumnSpan(center, 5);
        BoardGrid.Add(center);

        for (var index = 0; index < spaces.Count; index++)
        {
            var position = GetBoardPosition(index);
            var tile = CreateTile(index);
            Grid.SetRow(tile, position.Row); Grid.SetColumn(tile, position.Column);
            BoardGrid.Add(tile);
        }

        foreach (var innerSpace in innerSpaces)
        {
            var tile = CreateInnerTile(innerSpace);
            Grid.SetRow(tile, innerSpace.Row); Grid.SetColumn(tile, innerSpace.Column);
            BoardGrid.Add(tile);
        }
    }

    private View CreateTile(int index)
    {
        var space = spaces[index];
        var title = new Label { Text = space.Name, FontAutoScalingEnabled = false, FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, HorizontalTextAlignment = TextAlignment.Center, LineBreakMode = LineBreakMode.TailTruncation };
        var details = new Label { FontSize = 12, FontAutoScalingEnabled = false, TextColor = Color.FromArgb("#D9F0E7"), HorizontalTextAlignment = TextAlignment.Center, LineBreakMode = LineBreakMode.TailTruncation };
        var tokens = new HorizontalStackLayout { HorizontalOptions = LayoutOptions.Center, Spacing = 2, HeightRequest = 16 };
        var tile = new Border { BackgroundColor = GetSpaceColor(space.Type), Stroke = Color.FromArgb("#BEE0D7"), StrokeThickness = 1, Content = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { title, details, tokens } } };
        spaceDetailsLabels.Add(details);
        spaceTokensLayouts.Add(tokens);
        spaceTiles.Add(tile);
        return tile;
    }

    private static View CreateInnerTile(InnerSpace innerSpace)
    {
        var label = new Label { Text = innerSpace.PropertyName, FontAutoScalingEnabled = false, FontSize = 20, LineHeight = 0.8, TextColor = Colors.White, Padding = new Thickness(10, 0), HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center };
        var tile = new Border
        {
            BackgroundColor = GetSpaceColor(SpaceType.Property), Stroke = Color.FromArgb("#BEE0D7"), StrokeThickness = 1,
            Content = label
        };
        innerSpace.Tile = tile;
        innerSpace.Label = label;
        return tile;
    }

    private async void OnRollClicked(object? sender, EventArgs e)
    {
        if (isTurnBusy || isRollingDice || rolledThisTurn || gameOver || choosingPlayerCount)
            return;

        var session = gameSession;
        isTurnBusy = true;
        rolledThisTurn = true;
        isRollingDice = true;
        awaitingDecision = false;
        awaitingConstruction = false;
        choosingCard = false;
        diceFace = random.Next(1, 7);
        SetDiceFace(diceFace);
        StopRollButton.IsEnabled = true;
        StopRollButton.Text = "停！";
        RefreshGame();
        SetRemoteFocus(StopRollButton.IsVisible ? StopRollButton : null);

        while (isRollingDice)
        {
            // 每次随机跳到与上一跳不同的点数，避免看起来按顺序或原地不动
            diceFace = (diceFace - 1 + random.Next(1, 6)) % 6 + 1;
            SetDiceFace(diceFace);
            diceBox.Rotation = random.Next(0, 4) * 90;
            StopRollButton.Text = "停！";
            StatusLabel.Text = "骰子转动中……（点击“停”确定点数）";
            await Task.Delay(95);
            if (session != gameSession)
                return;
        }

        var roll = diceFace;
        var player = players[currentPlayer];
        diceBox.Scale = 1;
        StatusLabel.Text = $"{player.Name} 摇出了 {roll} 点！";
        RefreshGame();
        await diceBox.RotateToAsync(0, 180, Easing.CubicOut);
        if (session != gameSession)
            return;
        await Task.Delay(250);
        if (session != gameSession)
            return;

        var (passedStart, passedSpy) = await MovePlayerStepsAsync(player, roll, 260, session);
        if (session != gameSession)
            return;

        var landingOutcome = engine.ResolveLanding(player, $"掷出 {roll}，", passedStart, passedSpy);
        StatusLabel.Text = landingOutcome.Message;
        if (landingOutcome.MoneyChanges.Count > 0)
            ShowMoneyChanges(landingOutcome.MoneyChanges.Select(change => (change.Player, change.Amount)).ToArray());
        var chanceStation = landingOutcome.StationToVisit;
        if (chanceStation != null)
        {
            RefreshGame();
            await Task.Delay(1500);
            if (session != gameSession)
                return;

            var chanceMessage = StatusLabel.Text;
            var stationPosition = spaces.FindIndex(candidate => candidate.Name == chanceStation);
            var stepsToStation = (stationPosition - player.Position + spaces.Count) % spaces.Count;
            var (chancePassedStart, chancePassedSpy) = await MovePlayerStepsAsync(player, stepsToStation, 150, session, $"机会前往 {chanceStation}");
            if (session != gameSession)
                return;

            var stationOutcome = engine.ResolveLanding(player, "", chancePassedStart, chancePassedSpy);
            if (stationOutcome.MoneyChanges.Count > 0)
                ShowMoneyChanges(stationOutcome.MoneyChanges.Select(change => (change.Player, change.Amount)).ToArray());
            StatusLabel.Text = $"{chanceMessage}\n{stationOutcome.Message}";
        }

        ApplyEliminations();
        var landedSpace = spaces[player.Position];
        awaitingDecision = !player.IsEliminated && !player.IsSpy && landedSpace.Type == SpaceType.Property && landedSpace.Owner == -1;
        awaitingConstruction = !player.IsEliminated && !player.IsSpy && landedSpace.Owner == currentPlayer && GameEngine.CanConstructOn(landedSpace) && player.Cash >= 500;
        isTurnBusy = false;
        RefreshGame();
        SetRemoteFocus(BuyButton.IsVisible ? BuyButton : (BuildButton.IsVisible ? BuildButton : (EndTurnButton.IsVisible ? EndTurnButton : null)));
    }

    private void OnStopRollClicked(object? sender, EventArgs e)
    {
        if (!isRollingDice)
            return;
        isRollingDice = false;
        StopRollButton.IsEnabled = false;
    }

    private void SetDiceFace(int face)
    {
        var activePips = face switch
        {
            1 => new[] { 4 },
            2 => new[] { 0, 8 },
            3 => new[] { 0, 4, 8 },
            4 => new[] { 0, 2, 6, 8 },
            5 => new[] { 0, 2, 4, 6, 8 },
            _ => new[] { 0, 2, 3, 5, 6, 8 }
        };
        for (var i = 0; i < dicePips.Count; i++)
            dicePips[i].IsVisible = activePips.Contains(i);
    }

    private async Task<(bool PassedStart, bool PassedSpy)> MovePlayerStepsAsync(Player player, int steps, int stepDelayMs, int session, string? stepCaption = null)
    {
        var passedStart = false;
        var passedSpy = false;
        for (var step = 1; step <= steps; step++)
        {
            if (session != gameSession)
                return (false, false);
            var stepOutcome = engine.StepPlayerOnce(player, step == steps);
            if (stepOutcome.PassedStart)
                passedStart = true;
            if (stepOutcome.PassedSpy)
                passedSpy = true;
            foreach (var change in stepOutcome.MoneyChanges)
                ShowMoneyChanges((change.Player, change.Amount));
            StatusLabel.Text = stepCaption != null
                ? $"{stepCaption}（{step}/{steps}）"
                : $"{player.Name} 前进中（{step}/{steps}）……";
            RefreshGame();
            await Task.Delay(stepDelayMs);
            if (session != gameSession)
                return (false, false);
        }

        return (passedStart, passedSpy);
    }

    private void ApplyEliminations()
    {
        foreach (var eliminatedPlayer in engine.ApplyEliminations())
            StatusLabel.Text += $" {eliminatedPlayer.Name} 的金币不足，退出游戏。";
        if (ActivePlayerCount == 1)
        {
            gameOver = true;
            currentPlayer = players.FindIndex(candidate => !candidate.IsEliminated);
            StatusLabel.Text += $" {players[currentPlayer].Name} 获胜！";
        }
    }

    private void OnBuyClicked(object? sender, EventArgs e)
    {
        var player = players[currentPlayer];
        var space = spaces[player.Position];
        if (!engine.BuyProperty(player, space))
            return;
        ShowMoneyChanges((player, -space.Price));
        StatusLabel.Text = $"{player.Name} 以 {space.Price} 金币买下了 {space.Name}。";
        awaitingDecision = false;
        RefreshGame();
        SetRemoteFocus(EndTurnButton.IsVisible ? EndTurnButton : null);
    }

    private void OnBuildClicked(object? sender, EventArgs e)
    {
        var player = players[currentPlayer];
        var space = spaces[player.Position];
        if (!engine.BuildHouse(player, space))
            return;
        ShowMoneyChanges((player, -500));

        StatusLabel.Text = space.HasHotel
            ? $"{player.Name} 花费 500 金币，将 {space.Name} 升级为酒店。"
            : $"{player.Name} 花费 500 金币，在 {space.Name} 建造了第 {space.HouseCount} 栋房屋。";
        awaitingConstruction = false;
        RefreshGame();
        SetRemoteFocus(EndTurnButton.IsVisible ? EndTurnButton : null);
    }

    private void OnUseCardsClicked(object? sender, EventArgs e)
    {
        choosingCard = true;
        RefreshGame();
        SetRemoteFocus(GetRemoteButtons().FirstOrDefault());
    }

    private void OnBackFromCardsClicked(object? sender, EventArgs e)
    {
        choosingCard = false;
        RefreshGame();
        SetRemoteFocus(UseCardsButton.IsVisible ? UseCardsButton : (RollButton.IsVisible ? RollButton : null));
    }

    private void OnSpyCardClicked(object? sender, EventArgs e)
    {
        var player = players[currentPlayer];
        player.IsSpy = !player.IsSpy;
        UseCard(player, CardType.Spy, player.IsSpy
            ? $"{player.Name} 使用间谍卡，立即成为间谍。"
            : $"{player.Name} 使用间谍卡，立即结束间谍身份。"
        );
    }

    private void OnPropertyCardClicked(object? sender, EventArgs e)
    {
        var player = players[currentPlayer];
        var space = spaces[player.Position];
        var (success, seller, purchasePrice) = engine.UsePropertyCard(player, space);
        if (!success || seller == null)
            return;
        ShowMoneyChanges((seller, purchasePrice), (player, -purchasePrice));
        UseCard(player, CardType.Property, $"{player.Name} 使用购地卡，支付 {purchasePrice} 金币给 {seller.Name} 买下了 {space.Name}。 ");
    }

    private void OnBuildCardClicked(object? sender, EventArgs e)
    {
        var player = players[currentPlayer];
        var space = spaces[player.Position];
        if (!GameEngine.ApplyBuildCard(space))
            return;

        var result = space.HasHotel ? $"将 {space.Name} 升级为酒店。" : $"在 {space.Name} 建造了第 {space.HouseCount} 栋房屋。";
        UseCard(player, CardType.Build, $"{player.Name} 使用建房卡，{result}");
    }

    private void OnDemolishCardClicked(object? sender, EventArgs e)
    {
        var player = players[currentPlayer];
        var space = spaces[player.Position];
        var wasHotel = space.HasHotel;
        if (!GameEngine.ApplyDemolishCard(space))
            return;
        UseCard(player, CardType.Demolish, wasHotel
            ? $"{player.Name} 使用拆房卡，将 {space.Name} 的酒店降级为 4 栋房屋。 "
            : $"{player.Name} 使用拆房卡，拆除了 {space.Name} 的一栋房屋。 ");
    }

    private void OnRobCardClicked(object? sender, EventArgs e)
    {
        var player = players[currentPlayer];
        var (success, victim, stolenCash) = engine.UseRobCard(player);
        if (!success || victim == null)
            return;
        ShowMoneyChanges((player, stolenCash), (victim, -stolenCash));
        UseCard(player, CardType.Rob, $"{player.Name} 使用抢钱卡，从金币最多的 {victim.Name} 手中抢走了 {stolenCash} 金币。 ");
    }

    private void UseCard(Player player, CardType cardType, string message)
    {
        player.Cards[cardType]--;
        choosingCard = false;
        StatusLabel.Text = message.TrimEnd();
        RefreshGame();
        SetRemoteFocus(RollButton.IsVisible ? RollButton : (EndTurnButton.IsVisible ? EndTurnButton : null));
    }

    private void OnEndTurnClicked(object? sender, EventArgs e)
    {
        if (isTurnBusy || isRollingDice)
            return;
        awaitingDecision = false; awaitingConstruction = false; choosingCard = false; rolledThisTurn = false;
        currentPlayer = engine.GetNextActivePlayer(currentPlayer);
        var skippedPlayers = new List<string>();
        while (players[currentPlayer].TurnsToSkip > 0)
        {
            var skippedPlayer = players[currentPlayer];
            skippedPlayer.TurnsToSkip--;
            skippedPlayers.Add(skippedPlayer.Name);
            currentPlayer = engine.GetNextActivePlayer(currentPlayer);
        }
        var skippedMessage = skippedPlayers.Count > 0 ? $"{string.Join("、", skippedPlayers)} 在坐牢，本回合停留。" : string.Empty;
        StatusLabel.Text = $"{skippedMessage}轮到 {players[currentPlayer].Name}。掷骰子开始你的回合。";
        RefreshGame();
        SetRemoteFocus(RollButton.IsVisible ? RollButton : null);
    }

    private void OnRestartClicked(object? sender, EventArgs e)
    {
        if (isModalOpen || choosingPlayerCount || isTurnBusy || isRollingDice)
            return;
        if (!gameOver)
        {
            isModalOpen = true;
            RestartConfirmPanel.IsVisible = true;
            InstructionsPanel.IsVisible = false;
            SettingsPanel.IsVisible = false;
            ModalLayer.IsVisible = true;
            RightPanel.IsEnabled = false;
            SetRemoteFocus(CancelRestartButton);
            return;
        }
        PerformRestart();
    }

    private void OnCancelRestartClicked(object? sender, EventArgs e)
    {
        CloseModal();
        SetRemoteFocus(RestartButton.IsVisible ? RestartButton : null);
    }

    private void OnConfirmRestartClicked(object? sender, EventArgs e)
    {
        CloseModal();
        PerformRestart();
    }

    private void PerformRestart()
    {
        gameSession++;
        isTurnBusy = false;
        isRollingDice = false;
        StopRollButton.IsEnabled = true;
        diceBox.Rotation = 0;
        diceBox.Scale = 1;
        FloatingLayer.Children.Clear();
        engine.ResetForLobby(startingCash);
        currentPlayer = 0; awaitingDecision = false; awaitingConstruction = false; choosingCard = false; choosingPlayerCount = true; rolledThisTurn = false; gameOver = false;
        StatusLabel.Text = GetPreGameStatusText();
        RefreshGame();
        SetRemoteFocus(StartGameButton.IsVisible ? StartGameButton : null);
    }

    private void RefreshGame()
    {
        var active = players[currentPlayer];
        TurnLabel.Text = choosingPlayerCount ? "游戏未开始" : gameOver ? $"{active.DisplayName} 获胜" : active.IsEliminated ? $"{active.DisplayName} 已出局，请结束回合" : $"{active.DisplayName} 的回合";
        TurnBorder.IsEnabled = !choosingPlayerCount;
        TurnBorder.BackgroundColor = choosingPlayerCount ? Color.FromArgb("#537A70") : Color.FromArgb(active.Color);
        var scoreFontSize = Math.Clamp(BoardGrid.WidthRequest / 46, 9, 14);
        for (var index = 0; index < players.Count; index++)
        {
            scoreLabels[index].FontSize = scoreFontSize;
            scoreLabels[index].Text = choosingPlayerCount
                ? (selectedPlayers[index] ? $"{players[index].Icon}: {startingCash} 金币" : $"{players[index].Icon}: 未选择")
                : (players[index].IsEliminated ? $"{players[index].Icon}: 出局" : $"{players[index].Icon}: {players[index].Cash} 金币");
        }
        var currentSpace = spaces[active.Position];
        var busy = isTurnBusy || isRollingDice;
        StartGameButton.IsVisible = choosingPlayerCount;
        SettingsButton.IsVisible = choosingPlayerCount;
        InstructionsButton.IsVisible = choosingPlayerCount;
        RestartButton.IsVisible = !choosingPlayerCount && !busy;
        RollButton.IsVisible = !busy && !choosingPlayerCount && !gameOver && !choosingCard && !rolledThisTurn;
        StopRollButton.IsVisible = isRollingDice;
        UseCardsButton.IsVisible = !busy && !choosingPlayerCount && !gameOver && !choosingCard && !rolledThisTurn && engine.HasUsableCard(active, currentSpace);
        BuyButton.IsVisible = !busy && !choosingPlayerCount && !gameOver && !choosingCard && awaitingDecision && active.Cash >= currentSpace.Price;
        BuildButton.IsVisible = !busy && !choosingPlayerCount && !gameOver && !choosingCard && awaitingConstruction;
        BuildButton.Text = spaces[active.Position].HouseCount == 4 ? "升级酒店（500）" : "建房（500）";
        EndTurnButton.IsVisible = !busy && !choosingPlayerCount && !gameOver && !choosingCard && rolledThisTurn;
        SpyCardButton.IsVisible = !busy && !choosingPlayerCount && !gameOver && choosingCard && active.HasCard(CardType.Spy);
        PropertyCardButton.IsVisible = !busy && !choosingPlayerCount && !gameOver && choosingCard && engine.CanUsePropertyCard(active, currentSpace);
        BuildCardButton.IsVisible = !busy && !choosingPlayerCount && !gameOver && choosingCard && active.HasCard(CardType.Build) && GameEngine.CanConstructOn(currentSpace);
        DemolishCardButton.IsVisible = !busy && !choosingPlayerCount && !gameOver && choosingCard && active.HasCard(CardType.Demolish) && GameEngine.CanDemolish(currentSpace);
        RobCardButton.IsVisible = !busy && !choosingPlayerCount && !gameOver && choosingCard && engine.IsRobCardUsable(active);
        BackFromCardsButton.IsVisible = !busy && !choosingPlayerCount && !gameOver && choosingCard;
        SpyCardButton.Text = GetCardButtonText(active, CardType.Spy);
        PropertyCardButton.Text = GetCardButtonText(active, CardType.Property);
        BuildCardButton.Text = GetCardButtonText(active, CardType.Build);
        DemolishCardButton.Text = GetCardButtonText(active, CardType.Demolish);
        RobCardButton.Text = GetCardButtonText(active, CardType.Rob);
        for (var index = 0; index < spaces.Count; index++)
        {
            var space = spaces[index];
            spaceDetailsLabels[index].Text = space.Type == SpaceType.Property ? $"{space.Price} 金币" : GetSpaceDetail(space.Type);
            spaceTokensLayouts[index].Children.Clear();
        }
        var pairStroke = Color.FromArgb("#FF4DA6");
        for (var index = 0; index < spaces.Count; index++)
        {
            var space = spaces[index];
            if (space.Type != SpaceType.Property)
                continue;
            var owned = space.Owner >= 0;
            spaceTiles[index].Stroke = owned ? pairStroke : Color.FromArgb("#BEE0D7");
            spaceTiles[index].StrokeThickness = owned ? 2.5 : 1;
        }
        var innerRowHeight = BoardGrid.HeightRequest / BoardRows;
        foreach (var innerSpace in innerSpaces)
        {
            var property = spaces.Single(space => space.Name.StartsWith(innerSpace.PropertyName, StringComparison.Ordinal));
            var owned = property.Owner >= 0;
            innerSpace.Tile!.BackgroundColor = owned ? Color.FromArgb(players[property.Owner].Color) : GetSpaceColor(SpaceType.Property);
            innerSpace.Tile.Stroke = owned ? pairStroke : Color.FromArgb("#BEE0D7");
            innerSpace.Tile.StrokeThickness = owned ? 2.5 : 1;
            innerSpace.Label!.Text = property.HasHotel ? "🏨" : property.HouseCount > 0 ? string.Concat(Enumerable.Repeat("🏠", property.HouseCount)) : innerSpace.PropertyName;
            innerSpace.Label.FontSize = property.HasHotel ? Math.Clamp(innerRowHeight * 0.55, 12, 36) : Math.Clamp(innerRowHeight * 0.25, 8, 16);
        }
        currentPlayerToken = null;
        for (var index = 0; index < players.Count; index++)
        {
            var player = players[index];
            var inGame = choosingPlayerCount ? selectedPlayers[index] : !player.IsEliminated;
            if (!inGame)
                continue;
            var token = CreatePlayerToken(player);
            if (!choosingPlayerCount && player == active && !gameOver)
            {
                currentPlayerToken = token;
                ApplyTokenBlink();
            }
            spaceTokensLayouts[player.Position].Children.Add(token);
        }
        if (remoteFocusedButton != null && (!remoteFocusedButton.IsVisible || !remoteFocusedButton.IsEnabled))
            SetRemoteFocus(null);
    }

    private static View CreatePlayerToken(Player player) => new Border
    {
        BackgroundColor = Colors.White,
        Stroke = player.IsSpy ? Colors.Black : Color.FromArgb(player.Color),
        StrokeThickness = 2,
        HeightRequest = 16,
        WidthRequest = 16,
        StrokeShape = new RoundRectangle { CornerRadius = 8 },
        Content = new Label
        {
            Text = player.Icon,
            FontAutoScalingEnabled = false,
            FontSize = 10,
            Padding = 0,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center
        }
    };

    private int ActivePlayerCount => engine.ActivePlayerCount;

    private static (int Row, int Column) GetBoardPosition(int index) => index switch { <= 8 => (4, 8 - index), <= 11 => (12 - index, 0), <= 20 => (0, index - 12), _ => (index - 20, 8) };
    private static string GetCardButtonText(Player player, CardType cardType)
    {
        var name = GameEngine.GetCardName(cardType);
        return player.Cards.TryGetValue(cardType, out var count) && count > 1 ? $"{name} x{count}" : name;
    }
    private static Color GetSpaceColor(SpaceType type) => Color.FromArgb(type switch { SpaceType.Start => "#1C8C5B", SpaceType.Property => "#167C83", SpaceType.Chance => "#A55F9B", SpaceType.Tax => "#fa756e", SpaceType.Jail => "#76515D", SpaceType.Spy => "#303030", _ => "#3C6D8C" });
    private static string GetSpaceDetail(SpaceType type) => type switch { SpaceType.Start => "经过 +2000", SpaceType.Chance => "随机事件", SpaceType.Tax => "缴纳 800", SpaceType.Jail => "停一回合", SpaceType.Spy => "间谍身份", _ => "安全地带" };

    private sealed class StatusTextProxy(Label label, IReadOnlyList<Player> players)
    {
        private string text = string.Empty;

        public string Text
        {
            get => text;
            set
            {
                text = value;
                Render();
            }
        }

        private void Render()
        {
            var formatted = new FormattedString();
            var index = 0;
            while (index < text.Length)
            {
                var earliest = -1;
                Player? matched = null;
                foreach (var player in players)
                {
                    var position = text.IndexOf(player.Name, index, StringComparison.Ordinal);
                    if (position >= 0 && (earliest < 0 || position < earliest))
                    {
                        earliest = position;
                        matched = player;
                    }
                }

                if (matched == null)
                {
                    formatted.Spans.Add(new Span { Text = text[index..], TextColor = Color.FromArgb("#173F3A") });
                    break;
                }

                if (earliest > index)
                    formatted.Spans.Add(new Span { Text = text[index..earliest], TextColor = Color.FromArgb("#173F3A") });
                formatted.Spans.Add(new Span { Text = matched.DisplayName, TextColor = Color.FromArgb(matched.Color), FontAttributes = FontAttributes.Bold });
                index = earliest + matched.Name.Length;
            }

            label.FormattedText = formatted;
        }
    }

    private sealed class InnerSpace(string propertyName, int row, int column) { public string PropertyName { get; } = propertyName; public int Row { get; } = row; public int Column { get; } = column; public Border? Tile { get; set; } public Label? Label { get; set; } }
}
