using System.Text;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Storage;
using MauiAppQiangShouQi.Game;
using MauiAppQiangShouQi.Services;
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
    private const string SaveFileName = "savegame.txt";
    private const string RecordsFileName = "records.txt";
    private static readonly string[] PlayerModeNames = { "手动", "半自动", "全自动", "不参与" };
    private static readonly string[] SpeedNames = { "超快", "快", "平衡", "慢" };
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
    private GameSpeed gameSpeed = GameSpeed.Balanced;
    private Button[][] playerModeButtons = null!;
    private Label[] playerModeLabels = null!;
    private double speedPanStartIndex;
    private string savePath = string.Empty;
    private string recordsPath = string.Empty;
    private readonly List<string> gameLog = new();
    private List<GameRecord> gameRecords = new();
    private int turnNumber = 1;
    private DateTime gameStartedAt;
    private int initialParticipantCount;
    private bool gameRecorded;
    private int automationGeneration;
    private int gameSession;
    private readonly HashSet<Button> hapticButtons = new();
    private StatusTextProxy StatusLabel { get; set; } = null!;
    public static MainPage? Current { get; private set; }
    public static bool IsTvDevice { get; set; }
    private Dictionary<Button, EventHandler> remoteHandlers = null!;
    private Button[] remotePanelOrder = null!;
    private List<Button> remoteSettingsOrder = null!;
    private Button[] remoteCardOrder = null!;
    private Button[] remoteConfirmOrder = null!;
    private Button? remoteFocusedButton;

    public MainPage()
    {
        InitializeComponent();
        Current = this;
        savePath = System.IO.Path.Combine(FileSystem.AppDataDirectory, SaveFileName);
        recordsPath = System.IO.Path.Combine(FileSystem.AppDataDirectory, RecordsFileName);
        LoadSettings();
        StatusLabel = new StatusTextProxy(StatusLabelView, players);
        BuildBoard();
        BuildPlayerSettingsUi();
        tokenBlinkTimer = Dispatcher.CreateTimer();
        tokenBlinkTimer.Interval = TimeSpan.FromMilliseconds(420);
        tokenBlinkTimer.Tick += (_, _) =>
        {
            tokenBlinkHighlight = !tokenBlinkHighlight;
            ApplyTokenBlink();
        };
        tokenBlinkTimer.Start();
        InitializeRemoteNavigation();
        InstructionsLabel.Text = """
            游戏目标
            • 2~4 位玩家轮流掷骰子，每人初始金币可在“游戏设置”中调整（默认 8000，范围 1~1000000，仅开局前可改）。
            • 金币小于 0 即破产出局；金币恰好为 0 不会立刻出局，仍能做不花钱的操作，但若停在他人地产或城市税格，会因付不起而变成负数并出局。
            • 最后剩下的玩家获胜。对局每回合自动保存，退出应用后再次打开可继续上一局。
            • 游戏说明、游戏设置、战绩与日志在右侧菜单靠下的位置，游戏中可随时打开。

            玩家模式（游戏设置中可随时调整；开局后不能改为“不参与”）
            • 手动：所有操作由玩家自己完成。
            • 半自动：自动摇骰子；当有可用卡片、或停在无主地产且金币够买、或可建房时停下来等你决定，否则自动结束回合。
            • 全自动：电脑 AI 自动完成摇骰、买地、建房、使用卡片和结束回合；买地/建房后至少保留 300 金币才会出手。
            • 不参与：该玩家不参与本局，不占回合。

            行棋、起点与节奏
            • 点击“掷骰子”后点数滚动，点击“停！”锁定点数（全自动会自动停下），棋子每次掷出 1~6 点并逐格前进。
            • 经过或停在起点可获得当前节奏对应的金币：超快 500、快 1000、平衡 1500、慢 2000（默认平衡 1500）。
            • 节奏只影响经过起点的奖励；在“游戏设置”里点选或拖动圆点即可调整，对局中立即生效。
            • 坐牢格：下一回合停留一次，不叠加。
            • 公园格：安全休息，无效果。

            地产与租金（详细规则）
            • 停在无主地产可按标价买下；停在他人地产要付租金；停在自有地产可花 500 金币建房：最多 4 栋房屋，再花 500 升级酒店，升级酒店后不能再建。
            • 地产分普通地产和车站（澳门站、广州站、北京站、上海站）。车站不能建房，也不能用建房卡。
            • 普通地产基础租金 = 地价 ÷ 4（整数除法，向下取整）；实际租金 = 基础租金 × 2^（房屋数 + 是否有酒店?1:0）。
              倍率：无房 ×1；1 栋 ×2；2 栋 ×4；3 栋 ×8；4 栋 ×16；酒店 ×32。
              例：澳门站地价 1000，基础租金 250；2 栋房租金 1000；酒店租金 8000。
            • 车站基础租金 = 地价 ÷ 4（整数除法）；实际租金 = 基础租金 × 2^（同一业主拥有的车站数 − 1）。
              即业主拥有 1/2/3/4 个车站时分别 ×1/×2/×4/×8；只数车站，与普通地产无关。
            • 各地基础租金（无房 / 仅拥有 1 个车站时）：
              柳岸街 600→150；桂花巷 800→200；澳门站 1000→250；晨曦街 1100→275；梧桐街 1200→300；
              海港大道 1300→325；广州站 1500→375；星光街 1600→400；翡翠路 1800→450；湖畔路 1900→475；
              北京站 2000→500；榕树大道 2200→550；银杏路 2400→600；锦绣路 2600→650；上海站 2800→700；云山路 3000→750。
            • 付租规则：租金从付款方扣除全额（可能扣成负数而破产）；收款方最多收到付款方付款前拥有的金币。
              例：有 200 金币却要付 500 租金，房东只收到 200，付款方变成 -300 并出局；有 0 金币时房东收到 0，付款方直接破产。
            • 地产有主后，外圈地块和对应内圈格会用同一个亮粉色描边框整体圈起来，内圈颜色代表所属玩家。
            • 玩家出局后，其名下地产变为无主，但已建的房屋/酒店保留，之后其他玩家买下仍按现有房屋计算租金。

            特殊格子
            • 城市税：扣 800 金币（可因此变成负数破产）。
            • 坐牢：下一回合停留一次。
            • 间谍格：停在上面会切换间谍身份（不是间谍→成为间谍；已是间谍→解除身份）；若只是经过而没有停在上面，且自己当时是间谍，则会解除间谍身份。
            • 间谍的限制：不能购买地产，也不能建房；但可以使用卡片。
            • 间谍停在他人地产时不再付租，反而向业主收租：业主被扣全额租金（可能破产），间谍收到“租金与业主现金的较小值”。
            • 机会：概率见下方。

            机会格概率（每次停在机会格独立抽取，三个大类先抽一次）
            • 20% 金币事件（在这 20% 内再抽一次）：
              - 获得 100 金币：30%（总概率 6%）
              - 花费 200 金币：20%（总 4%）
              - 花费 300 金币：20%（总 4%）
              - 花费 500 金币：20%（总 4%）
              - 获得 900 金币：10%（总 2%）
            • 50% 获得一张随机卡片：间谍卡 / 购地卡 / 建房卡 / 拆房卡 / 抢钱卡，各占 10%（总概率各 10%）。
            • 30% 前往随机车站：澳门站 / 广州站 / 北京站 / 上海站，各占 7.5%。
              前往车站时会先停在机会格显示结果，再逐格走到目标车站；途中经过起点照常发奖励，经过间谍格会解除间谍身份；到达车站后按正常停在车站结算（有主付租，无主可购买）。

            卡片（每回合掷骰前可用，用掉一张少一张，不消耗掷骰机会）
            • 间谍卡：立即切换间谍身份（成为或解除），可跳过掷骰先使用。
            • 购地卡：站在他人地产上时，支付该地地价的 2 倍给业主买下该地产（自己现金需足够）。
            • 建房卡：在脚下可建造的地产上免费加 1 栋房屋或升级酒店（不花 500；不限于自己的地产，车站和酒店不可用）。
            • 拆房卡：拆掉脚下地产的 1 栋房屋；若是酒店则降级为 4 栋房屋。
            • 抢钱卡：从现金最多且比你更富的对手那里抢走其一半金币（向下取整）；当你自己现金并列最多时不能使用。

            战绩与日志
            • 累计战绩：按玩家座位（玩家1~4）统计参与对局数、胜场数和胜率。
            • 最近对局：显示最近 12 局的时间、获胜者、人数、回合数、用时，以及该局所有参与者终局金币（负数为出局）。
            • 本局日志：记录本局每一步事件，最多保留 300 条，界面显示最近 150 条。
            • 只有正常分出胜负的对局才会写入战绩（只剩 1 名玩家存活）；中途点“重新开始”放弃的对局不记录。战绩最多保留最近 100 局。

            声音与震动（可在“游戏设置”分别开关）
            • 点击任意按钮会有轻微震动。
            • 以下行为会播放音效：
              1. 每移动一格：脚步声
              2. 经过或停在起点；机会前往车站途中经过起点：金币声
              3. 停在机会格：机会音效
              4. 停在城市税：扣税音效
              5. 停在坐牢：坐牢音效
              6. 停在公园：休息音效
              7. 停在他人地产结算租金（付租或间谍收租）：租金音效
              8. 买下地产：购地音效
              9. 建房或升级酒店（含建房卡）：建房音效
              10. 使用其他卡片（购地卡、拆房卡、抢钱卡）：卡片音效
              11. 成为间谍（停在间谍格或使用间谍卡）：紧张感间谍音效
              12. 解除间谍身份（停在/经过间谍格，或用间谍卡解除）：解除间谍音效
              13. 有人破产出局：破产音效
              14. 决出胜者：胜利音效（若由破产触发，会在破产音效之后播放）
            """;
        var restored = TryRestoreSavedGame();
        RefreshSettingsUi();
        if (restored)
        {
            RefreshGame();
            ScheduleAutomation();
            if (IsTvDevice)
                SetRemoteFocus(RollButton.IsVisible ? RollButton : EndTurnButton);
        }
        else
        {
            StatusLabel.Text = GetPreGameStatusText();
            RefreshGame();
            if (IsTvDevice)
                SetRemoteFocus(StartGameButton);
        }
        AttachButtonHaptics();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        AttachButtonHaptics();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        SaveForBackground();
    }

    public void SaveForBackground()
    {
        if (isTurnBusy || isRollingDice)
            return;
        SaveGame();
    }

    private void LoadSettings()
    {
        startingCash = Math.Clamp(Preferences.Default.Get("startingCash", 8000), 1, GameEngine.MaxStartingCash);
        gameSpeed = (GameSpeed)Math.Clamp(Preferences.Default.Get("gameSpeed", (int)GameSpeed.Balanced), 0, 3);
        for (var index = 0; index < players.Count; index++)
        {
            var control = (PlayerControl)Math.Clamp(Preferences.Default.Get($"playerControl{index}", 0), 0, (int)PlayerControl.Inactive);
            players[index].Control = control;
        }
        if (players.Count(player => player.Control != PlayerControl.Inactive) < 2)
        {
            foreach (var player in players)
                player.Control = PlayerControl.Manual;
        }
        var music = Preferences.Default.Get("music", true);
        var sound = Preferences.Default.Get("sfx", true);
        var vibration = Preferences.Default.Get("vibration", true);
        engine.Speed = gameSpeed;
        gameRecords = GameRecordStore.Load(recordsPath);
        GameAudio.Initialize(music, sound, vibration);
    }

    private void PersistSettings()
    {
        try
        {
            Preferences.Default.Set("startingCash", startingCash);
            Preferences.Default.Set("gameSpeed", (int)gameSpeed);
            for (var index = 0; index < players.Count; index++)
                Preferences.Default.Set($"playerControl{index}", (int)players[index].Control);
            Preferences.Default.Set("music", GameAudio.MusicEnabled);
            Preferences.Default.Set("sfx", GameAudio.SoundEnabled);
            Preferences.Default.Set("vibration", GameAudio.VibrationEnabled);
        }
        catch
        {
            // 忽略本地设置写入失败
        }
    }

    private string GetPreGameStatusText()
    {
        var participants = players.Count(player => player.Control != PlayerControl.Inactive);
        var autoCount = players.Count(player => player.Control is PlayerControl.Auto or PlayerControl.SemiAuto);
        return $"已选 {participants} 位玩家（其中 {autoCount} 位自动/半自动），每人 {startingCash} 金币，节奏“{GetSpeedName(gameSpeed)}”（经过起点 +{GameEngine.GetStartBonus(gameSpeed)}）。点击“开始游戏”开局。";
    }

    private static string GetSpeedName(GameSpeed speed) => speed switch
    {
        GameSpeed.UltraFast => "超快",
        GameSpeed.Fast => "快",
        GameSpeed.Balanced => "平衡",
        _ => "慢"
    };

    private void BuildPlayerSettingsUi()
    {
        PlayerSettingsContainer.Children.Clear();
        playerModeButtons = new Button[players.Count][];
        playerModeLabels = new Label[players.Count];
        for (var index = 0; index < players.Count; index++)
        {
            var row = new Grid
            {
                ColumnSpacing = 4,
                ColumnDefinitions =
                {
                    new ColumnDefinition(new GridLength(84)),
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Star)
                }
            };
            var label = new Label
            {
                Text = $"{players[index].Icon} 玩家{index + 1}",
                FontSize = 12,
                FontAttributes = FontAttributes.Bold,
                TextColor = Color.FromArgb("#173F3A"),
                VerticalOptions = LayoutOptions.Center,
                LineBreakMode = LineBreakMode.TailTruncation
            };
            playerModeLabels[index] = label;
            row.Add(label, 0, 0);
            var buttons = new Button[4];
            for (var modeIndex = 0; modeIndex < 4; modeIndex++)
            {
                var button = new Button
                {
                    Text = PlayerModeNames[modeIndex],
                    CommandParameter = $"{index}:{modeIndex}",
                    FontSize = 11,
                    FontAttributes = FontAttributes.Bold,
                    Padding = new Thickness(0),
                    HeightRequest = 30,
                    MinimumHeightRequest = 30,
                    CornerRadius = 6,
                    BorderWidth = 1,
                    BorderColor = Color.FromArgb("#B9CFCA"),
                    BackgroundColor = Color.FromArgb("#EDF4F0"),
                    TextColor = Color.FromArgb("#173F3A")
                };
                button.Clicked += OnPlayerModeClicked;
                buttons[modeIndex] = button;
                row.Add(button, modeIndex + 1, 0);
            }
            playerModeButtons[index] = buttons;
            PlayerSettingsContainer.Children.Add(row);
        }
    }

    private void RefreshSettingsUi()
    {
        if (playerModeButtons == null)
            return;
        var inGame = !choosingPlayerCount;
        for (var index = 0; index < players.Count; index++)
        {
            var player = players[index];
            playerModeLabels[index].Text = inGame && player.IsEliminated
                ? $"{player.Icon} 已出局"
                : $"{player.Icon} 玩家{index + 1}";
            for (var modeIndex = 0; modeIndex < 4; modeIndex++)
            {
                var mode = (PlayerControl)modeIndex;
                var button = playerModeButtons[index][modeIndex];
                var selected = player.Control == mode;
                var enabled = !inGame || (!player.IsEliminated && mode != PlayerControl.Inactive);
                button.IsEnabled = enabled;
                button.Opacity = enabled ? 1 : 0.45;
                button.BackgroundColor = Color.FromArgb(selected ? "#207C5E" : "#EDF4F0");
                button.TextColor = Color.FromArgb(selected ? "#FFFFFF" : "#173F3A");
                button.BorderColor = Color.FromArgb(selected ? "#145C46" : "#B9CFCA");
            }
        }
        StartingCashSection.IsVisible = !inGame;
        CashMinusButton.IsVisible = !inGame;
        CashPlusButton.IsVisible = !inGame;
        UpdateSpeedUi();
        UpdateAudioUi();
    }

    private void UpdateSpeedUi()
    {
        var dots = new[] { SpeedDot0, SpeedDot1, SpeedDot2, SpeedDot3 };
        var labels = new[] { SpeedLabel0, SpeedLabel1, SpeedLabel2, SpeedLabel3 };
        for (var index = 0; index < labels.Length; index++)
        {
            var selected = (int)gameSpeed == index;
            var size = selected ? 15 : 8;
            dots[index].WidthRequest = size;
            dots[index].HeightRequest = size;
            dots[index].Fill = new SolidColorBrush(Color.FromArgb(selected ? "#207C5E" : "#7FA89D"));
            labels[index].TextColor = Color.FromArgb(selected ? "#207C5E" : "#7A9A93");
            labels[index].FontAttributes = selected ? FontAttributes.Bold : FontAttributes.None;
        }
        SpeedHintLabel.Text = $"当前：{SpeedNames[(int)gameSpeed]}，经过起点获得 {GameEngine.GetStartBonus(gameSpeed)} 金币。";
        UpdateSpeedTrackLine();
    }

    private void UpdateSpeedTrackLine()
    {
        if (SpeedSelector == null || SpeedTrackLine == null)
            return;
        var inset = SpeedSelector.Width > 0 ? SpeedSelector.Width / 8 : 0;
        SpeedTrackLine.Margin = new Thickness(inset, 11, inset, 0);
    }

    private void OnSpeedSelectorSizeChanged(object? sender, EventArgs e) => UpdateSpeedTrackLine();

    private void OnSpeedOptionTapped(object? sender, TappedEventArgs e)
    {
        var index = sender == SpeedCell0 ? 0 : sender == SpeedCell1 ? 1 : sender == SpeedCell2 ? 2 : sender == SpeedCell3 ? 3 : -1;
        if (index >= 0)
            SetGameSpeed((GameSpeed)index);
    }

    private void OnSpeedPanUpdated(object? sender, PanUpdatedEventArgs e)
    {
        if (e.StatusType == GestureStatus.Started)
        {
            speedPanStartIndex = (int)gameSpeed;
            return;
        }
        if (e.StatusType == GestureStatus.Running && SpeedSelector.Width > 0)
        {
            var step = SpeedSelector.Width / 4.0;
            if (step <= 0)
                return;
            var index = Math.Clamp((int)Math.Round(speedPanStartIndex + e.TotalX / step), 0, 3);
            SetGameSpeed((GameSpeed)index);
        }
    }

    private void SetGameSpeed(GameSpeed speed)
    {
        if (StatusLabel == null || speed == gameSpeed)
            return;
        gameSpeed = speed;
        engine.Speed = speed;
        UpdateSpeedUi();
        PersistSettings();
        if (!choosingPlayerCount)
            StatusLabel.Text = $"游戏节奏已调整为“{GetSpeedName(gameSpeed)}”，经过起点获得 {GameEngine.GetStartBonus(gameSpeed)} 金币。";
        else
            StatusLabel.Text = GetPreGameStatusText();
        RefreshGame();
    }

    private void UpdateAudioUi()
    {
        FormatToggleButton(MusicToggleButton, "音乐", GameAudio.MusicEnabled);
        FormatToggleButton(SfxToggleButton, "音效", GameAudio.SoundEnabled);
        FormatToggleButton(VibrateToggleButton, "震动", GameAudio.VibrationEnabled);
    }

    private static void FormatToggleButton(Button button, string label, bool enabled)
    {
        button.Text = $"{label}：{(enabled ? "开" : "关")}";
        button.BackgroundColor = Color.FromArgb(enabled ? "#207C5E" : "#EDF4F0");
        button.TextColor = Color.FromArgb(enabled ? "#FFFFFF" : "#173F3A");
        button.BorderColor = Color.FromArgb(enabled ? "#145C46" : "#B9CFCA");
    }

    private void OnMusicToggleClicked(object? sender, EventArgs e)
    {
        GameAudio.SetMusicEnabled(!GameAudio.MusicEnabled);
        UpdateAudioUi();
        PersistSettings();
    }

    private void OnSfxToggleClicked(object? sender, EventArgs e)
    {
        GameAudio.SetSoundEnabled(!GameAudio.SoundEnabled);
        UpdateAudioUi();
        PersistSettings();
    }

    private void OnVibrateToggleClicked(object? sender, EventArgs e)
    {
        GameAudio.SetVibrationEnabled(!GameAudio.VibrationEnabled);
        UpdateAudioUi();
        PersistSettings();
    }

    private void OnPlayerModeClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: string parameter })
            return;
        var parts = parameter.Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var index) || !int.TryParse(parts[1], out var modeValue))
            return;
        if (index < 0 || index >= players.Count || modeValue < 0 || modeValue > 3)
            return;
        var mode = (PlayerControl)modeValue;
        var player = players[index];
        if (choosingPlayerCount)
        {
            if (mode == PlayerControl.Inactive && player.Control != PlayerControl.Inactive &&
                players.Count(candidate => candidate.Control != PlayerControl.Inactive) <= 2)
            {
                SettingsHintLabel.Text = "至少需要 2 位玩家参与。";
                return;
            }
            player.Control = mode;
        }
        else
        {
            if (player.IsEliminated)
                return;
            if (mode == PlayerControl.Inactive)
            {
                SettingsHintLabel.Text = "游戏进行中不能把玩家改为不参与。";
                return;
            }
            if (player.Control == PlayerControl.Inactive)
                return;
            player.Control = mode;
        }
        SettingsHintLabel.Text = string.Empty;
        PersistSettings();
        RefreshSettingsUi();
        if (choosingPlayerCount)
        {
            StatusLabel.Text = GetPreGameStatusText();
            RefreshGame();
        }
        else
        {
            RefreshGame();
            ScheduleAutomation();
        }
    }

    private void InitializeRemoteNavigation()
    {
        remoteHandlers = new Dictionary<Button, EventHandler>
        {
            [StartGameButton] = OnStartGameClicked,
            [SettingsButton] = OnSettingsClicked,
            [InstructionsButton] = OnInstructionsClicked,
            [LogButton] = OnLogClicked,
            [CloseLogButton] = OnCloseLogClicked,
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
            [CashMinusButton] = OnCashMinusClicked,
            [CashPlusButton] = OnCashPlusClicked,
            [SaveSettingsButton] = OnSaveSettingsClicked,
            [CloseInstructionsButton] = OnCloseInstructionsClicked,
            [CancelRestartButton] = OnCancelRestartClicked,
            [ConfirmRestartButton] = OnConfirmRestartClicked,
            [MusicToggleButton] = OnMusicToggleClicked,
            [SfxToggleButton] = OnSfxToggleClicked,
            [VibrateToggleButton] = OnVibrateToggleClicked,
        };
        foreach (var button in playerModeButtons.SelectMany(row => row))
            remoteHandlers[button] = OnPlayerModeClicked;
        remotePanelOrder = new[]
        {
            StartGameButton, RollButton, StopRollButton, UseCardsButton, BuyButton, BuildButton, EndTurnButton,
            SpyCardButton, PropertyCardButton, BuildCardButton, DemolishCardButton, RobCardButton, BackFromCardsButton,
            InstructionsButton, SettingsButton, LogButton, RestartButton
        };
        remoteSettingsOrder = new List<Button>();
        foreach (var button in playerModeButtons.SelectMany(row => row))
            remoteSettingsOrder.Add(button);
        remoteSettingsOrder.Add(MusicToggleButton);
        remoteSettingsOrder.Add(SfxToggleButton);
        remoteSettingsOrder.Add(VibrateToggleButton);
        remoteSettingsOrder.Add(CashMinusButton);
        remoteSettingsOrder.Add(CashPlusButton);
        remoteSettingsOrder.Add(SaveSettingsButton);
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
            GameAudio.VibrateClick();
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
            if (LogPanel.IsVisible)
                return FilterVisibleButtons(new[] { CloseLogButton });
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
        if (!choosingPlayerCount)
            return;
        var current = int.TryParse(StartingCashEntry.Text?.Trim(), out var value) ? value : startingCash;
        var next = Math.Clamp(current + delta, 1, GameEngine.MaxStartingCash);
        StartingCashEntry.Text = next.ToString();
        SettingsHintLabel.Text = string.Empty;
    }

    private void OnInstructionsClicked(object? sender, EventArgs e)
    {
        if (isModalOpen)
            return;
        if (isRollingDice)
            isRollingDice = false;
        isModalOpen = true;
        InstructionsPanel.IsVisible = true;
        SettingsPanel.IsVisible = false;
        LogPanel.IsVisible = false;
        RestartConfirmPanel.IsVisible = false;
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
        if (isModalOpen)
            return;
        if (isRollingDice)
            isRollingDice = false;
        isModalOpen = true;
        SettingsHintLabel.Text = string.Empty;
        StartingCashEntry.Text = startingCash.ToString();
        RefreshSettingsUi();
        SettingsPanel.IsVisible = true;
        InstructionsPanel.IsVisible = false;
        LogPanel.IsVisible = false;
        RestartConfirmPanel.IsVisible = false;
        ModalLayer.IsVisible = true;
        RightPanel.IsEnabled = false;
        var firstEnabled = playerModeButtons.SelectMany(row => row).FirstOrDefault(button => button.IsEnabled);
        SetRemoteFocus(firstEnabled);
    }

    private void OnLogClicked(object? sender, EventArgs e)
    {
        if (isModalOpen)
            return;
        if (isRollingDice)
            isRollingDice = false;
        isModalOpen = true;
        LogPanel.IsVisible = true;
        InstructionsPanel.IsVisible = false;
        SettingsPanel.IsVisible = false;
        RestartConfirmPanel.IsVisible = false;
        ModalLayer.IsVisible = true;
        RightPanel.IsEnabled = false;
        RefreshLogText();
        SetRemoteFocus(CloseLogButton);
    }

    private void OnCloseLogClicked(object? sender, EventArgs e)
    {
        CloseModal();
        SetRemoteFocus(LogButton.IsVisible ? LogButton : null);
    }

    private void CloseModal()
    {
        isModalOpen = false;
        ModalLayer.IsVisible = false;
        InstructionsPanel.IsVisible = false;
        SettingsPanel.IsVisible = false;
        LogPanel.IsVisible = false;
        RestartConfirmPanel.IsVisible = false;
        RightPanel.IsEnabled = true;
        SetRemoteFocus(null);
        ScheduleAutomation();
    }

    private void OnSaveSettingsClicked(object? sender, EventArgs e)
    {
        if (choosingPlayerCount)
        {
            if (!int.TryParse(StartingCashEntry.Text?.Trim(), out var cash) || cash <= 0 || cash > GameEngine.MaxStartingCash)
            {
                SettingsHintLabel.Text = "请输入 1 ~ 1000000 之间的整数金币数。";
                return;
            }
            startingCash = cash;
        }
        PersistSettings();
        CloseModal();
        if (choosingPlayerCount)
        {
            StatusLabel.Text = GetPreGameStatusText();
            RefreshGame();
            SetRemoteFocus(StartGameButton.IsVisible ? StartGameButton : null);
        }
        else
        {
            SetRemoteFocus(RollButton.IsVisible ? RollButton : (EndTurnButton.IsVisible ? EndTurnButton : null));
        }
    }

    private void OnStartGameClicked(object? sender, EventArgs e)
    {
        if (isModalOpen || !choosingPlayerCount)
            return;
        if (players.Count(player => player.Control != PlayerControl.Inactive) < 2)
        {
            StatusLabel.Text = "至少需要选择 2 位玩家。";
            return;
        }
        gameSession++;
        automationGeneration++;
        engine.Speed = gameSpeed;
        currentPlayer = engine.StartGame(startingCash);
        awaitingDecision = false;
        awaitingConstruction = false;
        choosingCard = false;
        choosingPlayerCount = false;
        rolledThisTurn = false;
        gameOver = false;
        isTurnBusy = false;
        isRollingDice = false;
        gameRecorded = false;
        gameStartedAt = DateTime.Now;
        initialParticipantCount = players.Count(player => !player.IsEliminated);
        turnNumber = 1;
        gameLog.Clear();
        var starter = players[currentPlayer];
        StatusLabel.Text = $"新的一局开始，{starter.Name} 先行动。";
        AddLog(StatusLabel.Text);
        RefreshGame();
        SetRemoteFocus(RollButton.IsVisible ? RollButton : null);
        SaveGame();
        ScheduleAutomation();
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

        // 每对“外圈地块 + 内圈格”用一个整体描边框包起来，而不是两个分开的粉框
        foreach (var innerSpace in innerSpaces)
        {
            var outerIndex = spaces.FindIndex(space => space.Name.StartsWith(innerSpace.PropertyName, StringComparison.Ordinal));
            if (outerIndex < 0)
                continue;
            var outerPosition = GetBoardPosition(outerIndex);
            var top = Math.Min(outerPosition.Row, innerSpace.Row);
            var left = Math.Min(outerPosition.Column, innerSpace.Column);
            var bottom = Math.Max(outerPosition.Row, innerSpace.Row);
            var right = Math.Max(outerPosition.Column, innerSpace.Column);
            var frame = new Border
            {
                BackgroundColor = Colors.Transparent,
                Stroke = Colors.Transparent,
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 5 },
                InputTransparent = true,
                IsVisible = false,
                ZIndex = 5
            };
            Grid.SetRow(frame, top);
            Grid.SetColumn(frame, left);
            Grid.SetRowSpan(frame, bottom - top + 1);
            Grid.SetColumnSpan(frame, right - left + 1);
            BoardGrid.Add(frame);
            innerSpace.Frame = frame;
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
        if (isModalOpen)
            return;
        await RollAsync(autoStop: false);
    }

    private async Task RollAsync(bool autoStop)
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

        var ticks = 0;
        while (isRollingDice)
        {
            if (session != gameSession)
            {
                isRollingDice = false;
                return;
            }
            // 每次随机跳到与上一跳不同的点数，避免看起来按顺序或原地不动
            diceFace = (diceFace - 1 + random.Next(1, 6)) % 6 + 1;
            SetDiceFace(diceFace);
            diceBox.Rotation = random.Next(0, 4) * 90;
            StopRollButton.Text = "停！";
            StatusLabel.Text = "骰子转动中……（点击“停”确定点数）";
            await Task.Delay(95);
            if (session != gameSession)
            {
                isRollingDice = false;
                return;
            }
            ticks++;
            if (autoStop && ticks >= 9)
            {
                isRollingDice = false;
                break;
            }
        }

        if (session != gameSession)
            return;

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
        AddLog(landingOutcome.Message);
        if (landingOutcome.MoneyChanges.Count > 0)
            ShowMoneyChanges(landingOutcome.MoneyChanges.Select(change => (change.Player, change.Amount)).ToArray());
        PlayLandingSound(player, spaces[player.Position], passedStart);
        var chanceStation = landingOutcome.StationToVisit;
        if (chanceStation != null)
        {
            RefreshGame();
            await Task.Delay(1500);
            if (session != gameSession)
                return;

            var chanceMessage = landingOutcome.Message;
            var stationPosition = spaces.FindIndex(candidate => candidate.Name == chanceStation);
            var stepsToStation = (stationPosition - player.Position + spaces.Count) % spaces.Count;
            var (chancePassedStart, chancePassedSpy) = await MovePlayerStepsAsync(player, stepsToStation, 150, session, $"机会前往 {chanceStation}");
            if (session != gameSession)
                return;

            var stationOutcome = engine.ResolveLanding(player, "", chancePassedStart, chancePassedSpy);
            if (stationOutcome.MoneyChanges.Count > 0)
                ShowMoneyChanges(stationOutcome.MoneyChanges.Select(change => (change.Player, change.Amount)).ToArray());
            StatusLabel.Text = $"{chanceMessage}\n{stationOutcome.Message}";
            AddLog(stationOutcome.Message);
            PlayLandingSound(player, spaces[player.Position], chancePassedStart);
        }

        ApplyEliminations();
        var landedSpace = spaces[player.Position];
        awaitingDecision = !player.IsEliminated && !player.IsSpy && landedSpace.Type == SpaceType.Property && landedSpace.Owner == -1;
        awaitingConstruction = !player.IsEliminated && !player.IsSpy && landedSpace.Owner == currentPlayer && GameEngine.CanConstructOn(landedSpace) && player.Cash >= GameEngine.BuildCost;
        isTurnBusy = false;
        RefreshGame();
        SetRemoteFocus(BuyButton.IsVisible ? BuyButton : (BuildButton.IsVisible ? BuildButton : (EndTurnButton.IsVisible ? EndTurnButton : null)));
        SaveGame();
        ScheduleAutomation();
    }

    private void PlayLandingSound(Player player, BoardSpace space, bool passedStart)
    {
        var rollerIndex = players.IndexOf(player);
        var coinPlayed = false;
        if (passedStart)
        {
            GameAudio.Play(GameSound.Coin);
            coinPlayed = true;
        }
        switch (space.Type)
        {
            case SpaceType.Chance:
                GameAudio.Play(GameSound.Chance);
                break;
            case SpaceType.Tax:
                GameAudio.Play(GameSound.Tax);
                break;
            case SpaceType.Jail:
                GameAudio.Play(GameSound.Jail);
                break;
            case SpaceType.Rest:
                GameAudio.Play(GameSound.Rest);
                break;
            case SpaceType.Spy:
                GameAudio.Play(player.IsSpy ? GameSound.SpyEnter : GameSound.SpyExit);
                break;
            case SpaceType.Start:
                if (!coinPlayed)
                    GameAudio.Play(GameSound.Coin);
                break;
            case SpaceType.Property when space.Owner >= 0 && space.Owner != rollerIndex:
                // 向他人支付租金，或间谍向业主收取租金
                GameAudio.Play(GameSound.Rent);
                break;
        }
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

    private async Task<(bool PassedStart, bool PassedSpy)> MovePlayerStepsAsync(Player player, int steps, int delayMs, int session, string? stepCaption = null)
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
            {
                passedSpy = true;
                GameAudio.Play(GameSound.SpyExit);
            }
            foreach (var change in stepOutcome.MoneyChanges)
                ShowMoneyChanges((change.Player, change.Amount));
            GameAudio.Play(GameSound.Step);
            StatusLabel.Text = stepCaption != null
                ? $"{stepCaption}（{step}/{steps}）"
                : $"{player.Name} 前进中（{step}/{steps}）……";
            RefreshGame();
            await Task.Delay(delayMs);
            if (session != gameSession)
                return (false, false);
        }

        return (passedStart, passedSpy);
    }

    private void ApplyEliminations()
    {
        var eliminatedPlayers = engine.ApplyEliminations();
        if (eliminatedPlayers.Count > 0)
            GameAudio.Play(GameSound.Bankrupt);
        foreach (var eliminatedPlayer in eliminatedPlayers)
        {
            var eliminationMessage = $"{eliminatedPlayer.Name} 的金币不足，退出游戏。";
            StatusLabel.Text += $" {eliminationMessage}";
            AddLog(eliminationMessage);
        }
        if (!gameOver && ActivePlayerCount == 1)
        {
            gameOver = true;
            currentPlayer = players.FindIndex(candidate => !candidate.IsEliminated);
            var winMessage = $"{players[currentPlayer].Name} 获胜！";
            StatusLabel.Text += $" {winMessage}";
            AddLog(winMessage);
            RecordGameResult(delayWinSound: eliminatedPlayers.Count > 0);
            DeleteSave();
        }
    }

    private void RecordGameResult(bool delayWinSound = false)
    {
        if (gameRecorded || !gameOver)
            return;
        gameRecorded = true;
        var record = new GameRecord
        {
            EndedAt = DateTime.Now,
            WinnerIndex = currentPlayer,
            PlayerCount = Math.Max(2, initialParticipantCount),
            Rounds = turnNumber,
            DurationSeconds = Math.Max(1, (int)(DateTime.Now - gameStartedAt).TotalSeconds),
            FinalCash = players.Select(player => player.Control == PlayerControl.Inactive ? int.MinValue : player.Cash).ToArray()
        };
        gameRecords.Add(record);
        if (gameRecords.Count > 100)
            gameRecords.RemoveRange(0, gameRecords.Count - 100);
        try
        {
            GameRecordStore.Append(recordsPath, record);
        }
        catch
        {
            // 战绩写入失败不影响游戏
        }
        if (delayWinSound)
            Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(650), () => GameAudio.Play(GameSound.Win));
        else
            GameAudio.Play(GameSound.Win);
    }

    private void OnBuyClicked(object? sender, EventArgs e)
    {
        if (isTurnBusy || isRollingDice || choosingCard || !awaitingDecision)
            return;
        BuyCurrentProperty(players[currentPlayer]);
    }

    private bool BuyCurrentProperty(Player player)
    {
        var space = spaces[player.Position];
        if (!engine.BuyProperty(player, space))
            return false;
        ShowMoneyChanges((player, -space.Price));
        StatusLabel.Text = $"{player.Name} 以 {space.Price} 金币买下了 {space.Name}。";
        AddLog(StatusLabel.Text);
        GameAudio.Play(GameSound.Buy);
        awaitingDecision = false;
        RefreshGame();
        SetRemoteFocus(EndTurnButton.IsVisible ? EndTurnButton : null);
        SaveGame();
        ScheduleAutomation();
        return true;
    }

    private void OnBuildClicked(object? sender, EventArgs e)
    {
        if (isTurnBusy || isRollingDice || choosingCard || !awaitingConstruction)
            return;
        BuildCurrentHouse(players[currentPlayer]);
    }

    private bool BuildCurrentHouse(Player player)
    {
        var space = spaces[player.Position];
        if (!engine.BuildHouse(player, space))
            return false;
        ShowMoneyChanges((player, -GameEngine.BuildCost));
        StatusLabel.Text = space.HasHotel
            ? $"{player.Name} 花费 {GameEngine.BuildCost} 金币，将 {space.Name} 升级为酒店。"
            : $"{player.Name} 花费 {GameEngine.BuildCost} 金币，在 {space.Name} 建造了第 {space.HouseCount} 栋房屋。";
        AddLog(StatusLabel.Text);
        GameAudio.Play(GameSound.Build);
        awaitingConstruction = false;
        RefreshGame();
        SetRemoteFocus(EndTurnButton.IsVisible ? EndTurnButton : null);
        SaveGame();
        ScheduleAutomation();
        return true;
    }

    private void OnUseCardsClicked(object? sender, EventArgs e)
    {
        if (isTurnBusy || isRollingDice || rolledThisTurn || choosingCard)
            return;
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

    private void OnSpyCardClicked(object? sender, EventArgs e) => UseSpyCard(players[currentPlayer]);

    private bool UseSpyCard(Player player)
    {
        if (!player.HasCard(CardType.Spy))
            return false;
        player.IsSpy = !player.IsSpy;
        UseCard(player, CardType.Spy, player.IsSpy
            ? $"{player.Name} 使用间谍卡，立即成为间谍。"
            : $"{player.Name} 使用间谍卡，立即结束间谍身份。",
            player.IsSpy ? GameSound.SpyEnter : GameSound.SpyExit);
        return true;
    }

    private void OnPropertyCardClicked(object? sender, EventArgs e) => UsePropertyCardOnCurrent(players[currentPlayer]);

    private bool UsePropertyCardOnCurrent(Player player)
    {
        var space = spaces[player.Position];
        var (success, seller, purchasePrice) = engine.UsePropertyCard(player, space);
        if (!success || seller == null)
            return false;
        ShowMoneyChanges((seller, purchasePrice), (player, -purchasePrice));
        UseCard(player, CardType.Property, $"{player.Name} 使用购地卡，支付 {purchasePrice} 金币给 {seller.Name} 买下了 {space.Name}。");
        return true;
    }

    private void OnBuildCardClicked(object? sender, EventArgs e) => UseBuildCardOnCurrent(players[currentPlayer]);

    private bool UseBuildCardOnCurrent(Player player)
    {
        var space = spaces[player.Position];
        if (!player.HasCard(CardType.Build) || !GameEngine.ApplyBuildCard(space))
            return false;
        var result = space.HasHotel ? $"将 {space.Name} 升级为酒店。" : $"在 {space.Name} 建造了第 {space.HouseCount} 栋房屋。";
        UseCard(player, CardType.Build, $"{player.Name} 使用建房卡，{result}", GameSound.Build);
        return true;
    }

    private void OnDemolishCardClicked(object? sender, EventArgs e) => UseDemolishCardOnCurrent(players[currentPlayer]);

    private bool UseDemolishCardOnCurrent(Player player)
    {
        var space = spaces[player.Position];
        if (!player.HasCard(CardType.Demolish))
            return false;
        var wasHotel = space.HasHotel;
        if (!GameEngine.ApplyDemolishCard(space))
            return false;
        UseCard(player, CardType.Demolish, wasHotel
            ? $"{player.Name} 使用拆房卡，将 {space.Name} 的酒店降级为 4 栋房屋。"
            : $"{player.Name} 使用拆房卡，拆除了 {space.Name} 的一栋房屋。");
        return true;
    }

    private void OnRobCardClicked(object? sender, EventArgs e) => UseRobCardOnCurrent(players[currentPlayer]);

    private bool UseRobCardOnCurrent(Player player)
    {
        if (!player.HasCard(CardType.Rob))
            return false;
        var (success, victim, stolenCash) = engine.UseRobCard(player);
        if (!success || victim == null)
            return false;
        ShowMoneyChanges((player, stolenCash), (victim, -stolenCash));
        UseCard(player, CardType.Rob, $"{player.Name} 使用抢钱卡，从金币最多的 {victim.Name} 手中抢走了 {stolenCash} 金币。");
        return true;
    }

    private void UseCard(Player player, CardType cardType, string message, GameSound sound = GameSound.Card)
    {
        player.Cards[cardType]--;
        choosingCard = false;
        StatusLabel.Text = message.TrimEnd();
        AddLog(StatusLabel.Text);
        GameAudio.Play(sound);
        RefreshGame();
        SetRemoteFocus(RollButton.IsVisible ? RollButton : (EndTurnButton.IsVisible ? EndTurnButton : null));
        SaveGame();
        ScheduleAutomation();
    }

    private void OnEndTurnClicked(object? sender, EventArgs e)
    {
        if (isModalOpen || isTurnBusy || isRollingDice)
            return;
        EndTurnCore();
    }

    private void EndTurnCore()
    {
        if (isTurnBusy || isRollingDice || choosingPlayerCount || gameOver)
            return;
        awaitingDecision = false;
        awaitingConstruction = false;
        choosingCard = false;
        rolledThisTurn = false;
        currentPlayer = engine.GetNextActivePlayer(currentPlayer);
        turnNumber++;
        var skippedPlayers = new List<string>();
        while (players[currentPlayer].TurnsToSkip > 0)
        {
            var skippedPlayer = players[currentPlayer];
            skippedPlayer.TurnsToSkip--;
            skippedPlayers.Add(skippedPlayer.Name);
            currentPlayer = engine.GetNextActivePlayer(currentPlayer);
        }
        var skippedMessage = skippedPlayers.Count > 0 ? $"{string.Join("、", skippedPlayers)} 在坐牢，本回合停留。" : string.Empty;
        if (skippedMessage.Length > 0)
            AddLog(skippedMessage);
        StatusLabel.Text = $"{skippedMessage}轮到 {players[currentPlayer].Name}。掷骰子开始你的回合。";
        AddLog($"轮到 {players[currentPlayer].Name}。");
        RefreshGame();
        SetRemoteFocus(RollButton.IsVisible ? RollButton : null);
        SaveGame();
        ScheduleAutomation();
    }

    private void ScheduleAutomation()
    {
        automationGeneration++;
        if (choosingPlayerCount || gameOver || isModalOpen)
            return;
        var generation = automationGeneration;
        var session = gameSession;
        _ = AutomationLoopAsync(generation, session);
    }

    private async Task AutomationLoopAsync(int generation, int session)
    {
        while (true)
        {
            if (generation != automationGeneration || session != gameSession)
                return;
            if (choosingPlayerCount || gameOver || isModalOpen || isTurnBusy || isRollingDice || choosingCard)
                return;
            var player = players[currentPlayer];
            var mode = player.Control;
            if (mode != PlayerControl.Auto && mode != PlayerControl.SemiAuto)
                return;

            await Task.Delay(mode == PlayerControl.Auto ? 560 : 620);
            if (generation != automationGeneration || session != gameSession)
                return;
            if (choosingPlayerCount || gameOver || isModalOpen || isTurnBusy || isRollingDice || choosingCard)
                return;
            player = players[currentPlayer];
            mode = player.Control;
            if (mode != PlayerControl.Auto && mode != PlayerControl.SemiAuto)
                return;

            if (!rolledThisTurn)
            {
                if (engine.HasUsableCard(player, spaces[player.Position]))
                {
                    if (mode == PlayerControl.SemiAuto)
                        return; // 有可用卡片，等待玩家决定；也可手动点击“掷骰子”
                    if (TryAutoUseCard(player))
                        return; // 出牌后会重新调度自动流程
                }
                await RollAsync(autoStop: true);
                return;
            }

            var space = spaces[player.Position];
            if (mode == PlayerControl.SemiAuto)
            {
                var canBuy = awaitingDecision && player.Cash >= space.Price;
                var canBuild = awaitingConstruction;
                if (canBuy || canBuild)
                    return;
                EndTurnCore();
                return;
            }

            if (awaitingDecision && player.Cash - space.Price >= 300 && BuyCurrentProperty(player))
                return;
            if (awaitingConstruction && player.Cash - GameEngine.BuildCost >= 300 && BuildCurrentHouse(player))
                return;
            EndTurnCore();
            return;
        }
    }

    private bool TryAutoUseCard(Player player)
    {
        var space = spaces[player.Position];
        var playerIndex = players.IndexOf(player);
        if (engine.IsRobCardUsable(player))
            return UseRobCardOnCurrent(player);
        if (engine.CanUsePropertyCard(player, space) && player.Cash - space.Price * 2 >= 500)
            return UsePropertyCardOnCurrent(player);
        if (player.HasCard(CardType.Build) && space.Owner == playerIndex && GameEngine.CanConstructOn(space))
            return UseBuildCardOnCurrent(player);
        if (player.HasCard(CardType.Demolish) && space.Owner >= 0 && space.Owner != playerIndex && GameEngine.CanDemolish(space))
            return UseDemolishCardOnCurrent(player);
        if (player.HasCard(CardType.Spy) && !player.IsSpy)
        {
            var opponentProperties = spaces.Count(candidate =>
                candidate.Type == SpaceType.Property && candidate.Owner >= 0 && candidate.Owner != playerIndex);
            if (opponentProperties >= 2 && player.Cash < 3000)
                return UseSpyCard(player);
        }
        return false;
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
            LogPanel.IsVisible = false;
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
        automationGeneration++;
        DeleteSave();
        isTurnBusy = false;
        isRollingDice = false;
        StopRollButton.IsEnabled = true;
        diceBox.Rotation = 0;
        diceBox.Scale = 1;
        FloatingLayer.Children.Clear();
        engine.Speed = gameSpeed;
        engine.ResetForLobby(startingCash);
        currentPlayer = 0;
        awaitingDecision = false;
        awaitingConstruction = false;
        choosingCard = false;
        choosingPlayerCount = true;
        rolledThisTurn = false;
        gameOver = false;
        gameRecorded = false;
        turnNumber = 1;
        gameLog.Clear();
        StatusLabel.Text = GetPreGameStatusText();
        RefreshSettingsUi();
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
            if (choosingPlayerCount)
            {
                var player = players[index];
                scoreLabels[index].Text = player.Control == PlayerControl.Inactive
                    ? $"{player.Icon}: 不参与"
                    : $"{player.Icon}: {startingCash} 金币";
            }
            else
            {
                scoreLabels[index].Text = players[index].IsEliminated
                    ? $"{players[index].Icon}: 出局"
                    : $"{players[index].Icon}: {players[index].Cash} 金币";
            }
        }
        var currentSpace = spaces[active.Position];
        var busy = isTurnBusy || isRollingDice;
        StartGameButton.IsVisible = choosingPlayerCount;
        SettingsButton.IsVisible = true;
        InstructionsButton.IsVisible = true;
        LogButton.IsVisible = true;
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
            spaceTiles[index].Stroke = Color.FromArgb("#BEE0D7");
            spaceTiles[index].StrokeThickness = 1;
        }
        var innerRowHeight = BoardGrid.HeightRequest / BoardRows;
        foreach (var innerSpace in innerSpaces)
        {
            var property = spaces.Single(space => space.Name.StartsWith(innerSpace.PropertyName, StringComparison.Ordinal));
            var owned = property.Owner >= 0;
            innerSpace.Tile!.BackgroundColor = owned ? Color.FromArgb(players[property.Owner].Color) : GetSpaceColor(SpaceType.Property);
            innerSpace.Tile.Stroke = Color.FromArgb("#BEE0D7");
            innerSpace.Tile.StrokeThickness = 1;
            if (innerSpace.Frame != null)
            {
                innerSpace.Frame.IsVisible = owned;
                innerSpace.Frame.Stroke = pairStroke;
                innerSpace.Frame.StrokeThickness = owned ? 2.5 : 0;
            }
            innerSpace.Label!.Text = property.HasHotel ? "🏨" : property.HouseCount > 0 ? string.Concat(Enumerable.Repeat("🏠", property.HouseCount)) : innerSpace.PropertyName;
            innerSpace.Label.FontSize = property.HasHotel ? Math.Clamp(innerRowHeight * 0.55, 12, 36) : Math.Clamp(innerRowHeight * 0.25, 8, 16);
        }
        currentPlayerToken = null;
        for (var index = 0; index < players.Count; index++)
        {
            var player = players[index];
            var inGame = choosingPlayerCount ? player.Control != PlayerControl.Inactive : !player.IsEliminated;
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

    private void AttachButtonHaptics()
    {
        foreach (var element in this.GetVisualTreeDescendants())
        {
            if (element is Button button && hapticButtons.Add(button))
                button.Clicked += (_, _) => GameAudio.VibrateClick();
        }
    }

    private void AddLog(string message)
    {
        message = message.Trim();
        if (message.Length == 0)
            return;
        gameLog.Add($"第 {turnNumber} 回合 · {message}");
        if (gameLog.Count > 300)
            gameLog.RemoveAt(0);
    }

    private void RefreshLogText()
    {
        var builder = new StringBuilder();
        builder.AppendLine("【累计战绩】（仅统计完整结束的对局）");
        if (gameRecords.Count == 0)
        {
            builder.AppendLine("暂无历史战绩。");
        }
        else
        {
            for (var index = 0; index < players.Count; index++)
            {
                var seatRecords = gameRecords.Where(record => Participated(record, index)).ToList();
                var wins = seatRecords.Count(record => record.WinnerIndex == index);
                var rate = seatRecords.Count > 0 ? $"（胜率 {wins * 100.0 / seatRecords.Count:0}%）" : string.Empty;
                builder.AppendLine($"{players[index].Icon} 玩家{index + 1}：{wins} 胜 / {seatRecords.Count} 局{rate}");
            }
        }
        builder.AppendLine();
        builder.AppendLine("【最近对局】");
        if (gameRecords.Count == 0)
        {
            builder.AppendLine("暂无历史对局。");
        }
        else
        {
            foreach (var record in gameRecords.AsEnumerable().Reverse().Take(12))
            {
                var winnerIcon = record.WinnerIndex >= 0 && record.WinnerIndex < players.Count
                    ? players[record.WinnerIndex].Icon
                    : "?";
                builder.AppendLine($"{record.EndedAt:MM-dd HH:mm} · {winnerIcon} 玩家{record.WinnerIndex + 1} 获胜 · {record.PlayerCount} 人 · {record.Rounds} 回合 · {FormatDuration(record.DurationSeconds)}");
                if (record.FinalCash != null)
                {
                    var standings = new List<string>();
                    for (var index = 0; index < record.FinalCash.Length && index < players.Count; index++)
                    {
                        var cash = record.FinalCash[index];
                        if (cash == int.MinValue)
                            continue;
                        standings.Add($"{players[index].Icon} {cash} 金币{(cash < 0 ? "（出局）" : string.Empty)}");
                    }
                    if (standings.Count > 0)
                        builder.AppendLine($"    终局金币：{string.Join("，", standings)}");
                }
            }
        }
        builder.AppendLine();
        builder.AppendLine("【本局日志】");
        if (gameLog.Count == 0)
            builder.AppendLine("暂无记录。");
        else
            foreach (var entry in gameLog.AsEnumerable().Reverse().Take(150))
                builder.AppendLine(entry);
        LogLabel.Text = builder.ToString();
    }

    private static bool Participated(GameRecord record, int seatIndex)
    {
        if (record.FinalCash != null && seatIndex < record.FinalCash.Length)
            return record.FinalCash[seatIndex] != int.MinValue;
        return seatIndex < record.PlayerCount;
    }

    private static string FormatDuration(int seconds)
    {
        if (seconds < 60)
            return $"{seconds} 秒";
        return $"{seconds / 60} 分 {seconds % 60} 秒";
    }

    private void SaveGame()
    {
        if (choosingPlayerCount || gameOver)
        {
            DeleteSave();
            return;
        }
        if (isTurnBusy || isRollingDice)
            return;
        try
        {
            GameSnapshotStore.Save(savePath, engine, currentPlayer, rolledThisTurn, awaitingDecision, awaitingConstruction, turnNumber);
        }
        catch
        {
            // 存档失败不影响游戏
        }
    }

    private void DeleteSave()
    {
        try
        {
            if (File.Exists(savePath))
                File.Delete(savePath);
        }
        catch
        {
            // 忽略删除失败
        }
    }

    private bool TryRestoreSavedGame()
    {
        var snapshot = GameSnapshotStore.Load(savePath);
        if (snapshot == null)
            return false;
        if (snapshot.Players.Count != players.Count || snapshot.Spaces.Count != spaces.Count ||
            snapshot.CurrentPlayer < 0 || snapshot.CurrentPlayer >= players.Count)
        {
            DeleteSave();
            return false;
        }
        if (snapshot.Players[snapshot.CurrentPlayer].IsEliminated ||
            snapshot.Players.Count(player => !player.IsEliminated) < 2)
        {
            DeleteSave();
            return false;
        }
        if (!GameSnapshotStore.Apply(snapshot, engine))
        {
            DeleteSave();
            return false;
        }

        gameSpeed = engine.Speed;
        currentPlayer = snapshot.CurrentPlayer;
        turnNumber = Math.Max(1, snapshot.TurnNumber);
        rolledThisTurn = snapshot.RolledThisTurn;
        choosingPlayerCount = false;
        gameOver = false;
        isTurnBusy = false;
        isRollingDice = false;
        choosingCard = false;
        awaitingDecision = false;
        awaitingConstruction = false;
        gameRecorded = false;
        gameStartedAt = DateTime.Now;
        initialParticipantCount = players.Count(player => !player.IsEliminated);
        gameLog.Clear();
        var active = players[currentPlayer];
        if (rolledThisTurn)
        {
            var space = spaces[active.Position];
            awaitingDecision = snapshot.AwaitingDecision && !active.IsEliminated && !active.IsSpy &&
                space.Type == SpaceType.Property && space.Owner == -1;
            awaitingConstruction = snapshot.AwaitingConstruction && !active.IsEliminated && !active.IsSpy &&
                space.Owner == currentPlayer && GameEngine.CanConstructOn(space) && active.Cash >= GameEngine.BuildCost;
        }
        AddLog($"已恢复上次对局，轮到 {active.Name}。");
        StatusLabel.Text = $"已恢复上次对局，轮到 {active.Name}。";
        PersistSettings();
        return true;
    }

    private static (int Row, int Column) GetBoardPosition(int index) => index switch { <= 8 => (4, 8 - index), <= 11 => (12 - index, 0), <= 20 => (0, index - 12), _ => (index - 20, 8) };

    private static string GetCardButtonText(Player player, CardType cardType)
    {
        var name = GameEngine.GetCardName(cardType);
        return player.Cards.TryGetValue(cardType, out var count) && count > 1 ? $"{name} x{count}" : name;
    }

    private static Color GetSpaceColor(SpaceType type) => Color.FromArgb(type switch { SpaceType.Start => "#1C8C5B", SpaceType.Property => "#167C83", SpaceType.Chance => "#A55F9B", SpaceType.Tax => "#fa756e", SpaceType.Jail => "#76515D", SpaceType.Spy => "#303030", _ => "#3C6D8C" });

    private string GetSpaceDetail(SpaceType type) => type switch { SpaceType.Start => $"经过 +{engine.StartBonus}", SpaceType.Chance => "随机事件", SpaceType.Tax => "缴纳 800", SpaceType.Jail => "停一回合", SpaceType.Spy => "间谍身份", _ => "安全地带" };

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

    private sealed class InnerSpace(string propertyName, int row, int column) { public string PropertyName { get; } = propertyName; public int Row { get; } = row; public int Column { get; } = column; public Border? Tile { get; set; } public Label? Label { get; set; } public Border? Frame { get; set; } }
}
