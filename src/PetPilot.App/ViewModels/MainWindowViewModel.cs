using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using PetPilot.App.Agent;
using PetPilot.App.AI;
using PetPilot.App.Appearance;
using PetPilot.App.Application.Commands;
using PetPilot.App.Application.Tracing;
using PetPilot.App.Capabilities;
using PetPilot.App.Dialogue;
using PetPilot.App.Localization;
using PetPilot.App.Profile;
using PetPilot.App.Settings;
using PetPilot.App.Store;
using PetPilot.Application.ChatHistory;
using PetPilot.Application.Monitoring;
using PetPilot.Application.Processes;
using PetPilot.Application.Settings;
using PetPilot.Domain.Monitoring;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;

namespace PetPilot.App.ViewModels;

public sealed class MainWindowViewModel : INotifyPropertyChanged, IDisposable
{
    private const int MaxDebugMessages = 120;
    private const int WorkDurationSeconds = 24;
    private const int WorkStartEnergyCost = 18;
    private const int WorkStartHungerCost = 5;
    private const int PettingMoodGain = 4;
    private const int PettingEnergyGain = 2;
    private const int PassiveTickInterval = 6;
    private const int SecurityScanIntervalTicks = 5;
    private const string ThinkingReplyKey = "chat.thinking";
    private const string AiUnavailableReplyKey = "chat.agent_unavailable";
    private static readonly string[] OffPersonaReplyKeywords =
    {
        "题目",
        "出题",
        "解题",
        "步骤",
        "第一步",
        "第二步",
        "第三步",
        "给定",
        "已知",
        "设 ",
        "设x",
        "多项式",
        "方程",
        "证明",
        "选项",
        "A.",
        "B.",
        "C.",
        "D.",
    };

    private readonly ISystemStatusService _statusService;
    private readonly IProcessInspectorService _processInspectorService;
    private readonly IMonitorThresholdsProvider _thresholdsProvider;
    private readonly IMonitorThresholdsStore _thresholdsStore;
    private readonly DispatcherTimer _timer;
    private readonly PetDialogueService _dialogueService = new();
    private readonly IAiChatService _aiChatService;
    private readonly PythonAiChatService _pythonAiChatService = new();
    private readonly IWorkService _workService;
    private readonly ISystemMonitorService _systemMonitorService;
    private readonly IProcessSecurityService _processSecurityService;
    private readonly IShopCatalogService _shopCatalogService;
    private readonly IInventoryService _inventoryService;
    private readonly IChatService _chatService;
    private readonly IChatHistoryStore _chatHistoryStore;
    private readonly string _chatClientId;
    private readonly ICommandBus _commandBus;
    private readonly ITraceSink _traceSink;
    private readonly ITraceContextAccessor _traceContextAccessor;
    private ILocalizer _localizer;
    private readonly IPetAppearanceService _appearanceService;
    private readonly Random _random = new();
    private readonly HashSet<string> _reportedSuspiciousSignatures = new(StringComparer.OrdinalIgnoreCase);

    private bool _isRefreshing;
    private int _tickCount;
    private DateTimeOffset _lastBubbleUpdatedAt = DateTimeOffset.MinValue;
    private DateTimeOffset _lastPettingAt = DateTimeOffset.MinValue;

    private string _statusText = "准备就绪";
    private string _metricsText = "CPU: --  内存: --";
    private string _bubbleText = "你好，我会帮你关注电脑状态。";
    private string _timeText = DateTime.Now.ToString("HH:mm:ss");
    private string _processActionText = "尚未读取进程信息。";
    private string _chatInput = string.Empty;
    private bool _isChatOpen;
    private Brush _statusBrush = Brushes.MediumSeaGreen;
    private PetPersona _currentPersona;
    private string _petName = PetDefaults.DefaultPetName;
    private AiChatSettings _aiChatSettings = new();
    private string _appearanceThemeId = "golden";
    private bool _wearHat;
    private bool _wearScarf;
    private string _hatStyleId = "classic";
    private string _scarfStyleId = "classic";
    private MediaColor _bodyLightColor = MediaColor.FromRgb(0xFF, 0xD9, 0xA8);
    private MediaColor _bodyDarkColor = MediaColor.FromRgb(0xE9, 0xAB, 0x66);
    private MediaColor _earColor = MediaColor.FromRgb(0xE9, 0xAB, 0x66);
    private MediaColor _earInnerColor = MediaColor.FromRgb(0xFF, 0xE4, 0xC4);
    private MediaColor _blushColor = MediaColor.FromArgb(0x66, 0xF4, 0x72, 0xB6);
    private MediaColor _hatPrimaryColor = MediaColor.FromRgb(0x1D, 0x4E, 0xD8);
    private MediaColor _hatSecondaryColor = MediaColor.FromRgb(0x25, 0x63, 0xEB);
    private MediaColor _hatAccentColor = MediaColor.FromRgb(0x93, 0xC5, 0xFD);
    private MediaColor _scarfPrimaryColor = MediaColor.FromRgb(0xEC, 0x48, 0x99);
    private MediaColor _scarfSecondaryColor = MediaColor.FromRgb(0xDB, 0x27, 0x77);
    private string? _avatarImagePath;
    private string? _customAvatarImagePath;

    private int _hunger;
    private int _mood;
    private int _energy;
    private int _coins;
    private bool _isWorking;
    private int _workRemainingSeconds;
    private Dictionary<string, int> _foodInventory = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _ownedItemIds = new(StringComparer.OrdinalIgnoreCase);
    private bool _isPetActionPanelVisible;

    private double _cpuWarningPercent;
    private double _cpuCriticalPercent;
    private double _memoryWarningPercent;
    private double _memoryCriticalPercent;

    private ProcessUsageItem? _selectedProcess;
    private MonitorAlertLevel? _lastAlertLevel;
    private SystemSnapshot? _latestSnapshot;
    private string? _lastRetryUserMessage;
    private string? _lastRetryAssistantLine;
    private bool _isRetrying;
    private string _retryStatusText = string.Empty;

    private sealed record ChatReplyResult(
        string Reply,
        string Action = "message",
        string? RequestId = null,
        string? Tool = null,
        string? ArgumentsJson = null,
        string? ErrorCode = null,
        string? ErrorMessage = null);

    public MainWindowViewModel(
        ISystemStatusService statusService,
        IProcessInspectorService processInspectorService,
        IMonitorThresholdsProvider thresholdsProvider,
        IMonitorThresholdsStore thresholdsStore,
        IAiChatService aiChatService,
        AiChatSettings aiChatSettings,
        PetProfile initialProfile,
        IChatHistoryStore chatHistoryStore,
        string chatClientId,
        ICommandBus? commandBus = null,
        ITraceSink? traceSink = null,
        ITraceContextAccessor? traceContextAccessor = null,
        IChatService? chatService = null,
        IWorkService? workService = null,
        ISystemMonitorService? systemMonitorService = null,
        IProcessSecurityService? processSecurityService = null,
        IShopCatalogService? shopCatalogService = null,
        IInventoryService? inventoryService = null,
        IPetAppearanceService? appearanceService = null,
        ILocalizer? localizer = null)
    {
        _statusService = statusService;
        _processInspectorService = processInspectorService;
        _thresholdsProvider = thresholdsProvider;
        _thresholdsStore = thresholdsStore;
        _aiChatService = aiChatService;
        _aiChatSettings = aiChatSettings.Normalize();
        _chatHistoryStore = chatHistoryStore;
        _chatClientId = string.IsNullOrWhiteSpace(chatClientId) ? "client_default" : chatClientId.Trim();
        _traceSink = traceSink ?? NullTraceSink.Instance;
        _traceContextAccessor = traceContextAccessor ?? new TraceContextAccessor();
        _localizer = localizer ?? new DictionaryLocalizer(_aiChatSettings.Locale);
        _appearanceService = appearanceService ?? new DefaultPetAppearanceService();
        _shopCatalogService = shopCatalogService ?? new DefaultShopCatalogService();
        _inventoryService = inventoryService ?? new DefaultInventoryService();
        _commandBus = commandBus ?? new InMemoryCommandBus(_traceSink, _traceContextAccessor);

        _systemMonitorService = systemMonitorService ?? new DefaultSystemMonitorService(_statusService);
        _processSecurityService = processSecurityService ?? new DefaultProcessSecurityService(_processInspectorService);
        _workService = workService ?? new DefaultWorkService(_dialogueService, WorkDurationSeconds, WorkStartEnergyCost, WorkStartHungerCost);

        var pythonRuntime = new PythonAgentRuntime();
        var csharpRuntime = new CSharpAgentRuntime(_aiChatService);
        _chatService = chatService ?? new DefaultChatService(settings =>
            settings.Normalize().AgentRuntime == AgentRuntimeType.CSharp ? csharpRuntime : pythonRuntime);

        var normalizedProfile = NormalizeProfile(initialProfile);
        _currentPersona = normalizedProfile.Persona;
        _dialogueService.SetPersona(_currentPersona);

        _hunger = normalizedProfile.Hunger;
        _mood = normalizedProfile.Mood;
        _energy = normalizedProfile.Energy;
        _coins = normalizedProfile.Coins;
        _petName = normalizedProfile.PetName;
        _appearanceThemeId = normalizedProfile.AppearanceThemeId;
        _wearHat = normalizedProfile.WearHat;
        _wearScarf = normalizedProfile.WearScarf;
        _hatStyleId = normalizedProfile.HatStyleId;
        _scarfStyleId = normalizedProfile.ScarfStyleId;
        _customAvatarImagePath = string.IsNullOrWhiteSpace(normalizedProfile.CustomAvatarImagePath)
            ? null
            : normalizedProfile.CustomAvatarImagePath.Trim();
        _foodInventory = new Dictionary<string, int>(normalizedProfile.FoodInventory ?? new Dictionary<string, int>(), StringComparer.OrdinalIgnoreCase);
        _ownedItemIds = new HashSet<string>(normalizedProfile.OwnedItemIds ?? [], StringComparer.OrdinalIgnoreCase);
        EnsureStarterOwnedInventory();
        ApplyAppearanceTheme(_appearanceService.GetById(_appearanceThemeId));
        ApplyHatStyle(_appearanceService.GetHatStyleById(_hatStyleId));
        ApplyScarfStyle(_appearanceService.GetScarfStyleById(_scarfStyleId));

        ApplyOfflineStateChange(normalizedProfile.LastUpdatedUtc);

        var thresholds = _thresholdsProvider.Current;
        _cpuWarningPercent = thresholds.CpuWarningPercent;
        _cpuCriticalPercent = thresholds.CpuCriticalPercent;
        _memoryWarningPercent = thresholds.MemoryWarningPercent;
        _memoryCriticalPercent = thresholds.MemoryCriticalPercent;

        TopProcesses = new ObservableCollection<ProcessUsageItem>();
        ChatMessages = new ObservableCollection<string>();
        DebugMessages = new ObservableCollection<string>();
        _ = RestoreChatHistoryAsync();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += OnTick;
        _timer.Start();

        RegisterCommandHandlers();

        _ = RefreshAllAsync(forceProcessRefresh: true);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler<PetPersona>? PersonaChanged;
    public event EventHandler? SummonRequested;
    public event EventHandler<PetProfile>? ProfileChanged;
    public event EventHandler<PetActionVisualType>? PetActionVisualRequested;

    public ObservableCollection<ProcessUsageItem> TopProcesses { get; }
    public ObservableCollection<string> ChatMessages { get; }
    public ObservableCollection<string> DebugMessages { get; }

    public string StatusText
    {
        get => _statusText;
        private set => SetField(ref _statusText, value);
    }

    public string MetricsText
    {
        get => _metricsText;
        private set => SetField(ref _metricsText, value);
    }

    public string BubbleText
    {
        get => _bubbleText;
        private set => SetField(ref _bubbleText, value);
    }

    public string TimeText
    {
        get => _timeText;
        private set => SetField(ref _timeText, value);
    }

    public string ProcessActionText
    {
        get => _processActionText;
        private set => SetField(ref _processActionText, value);
    }

    public string ChatInput
    {
        get => _chatInput;
        set => SetField(ref _chatInput, value);
    }

    public Brush StatusBrush
    {
        get => _statusBrush;
        private set => SetField(ref _statusBrush, value);
    }

    public PetPersona CurrentPersona
    {
        get => _currentPersona;
        private set => SetField(ref _currentPersona, value);
    }

    public int Hunger
    {
        get => _hunger;
        private set
        {
            value = Math.Clamp(value, 0, 100);
            if (SetField(ref _hunger, value))
            {
                NotifyPetStateDisplayChanged();
            }
        }
    }

    public int Mood
    {
        get => _mood;
        private set
        {
            value = Math.Clamp(value, 0, 100);
            if (SetField(ref _mood, value))
            {
                NotifyPetStateDisplayChanged();
            }
        }
    }

    public int Energy
    {
        get => _energy;
        private set
        {
            value = Math.Clamp(value, 0, 100);
            if (SetField(ref _energy, value))
            {
                NotifyPetStateDisplayChanged();
            }
        }
    }

    public int Coins
    {
        get => _coins;
        private set
        {
            value = Math.Max(0, value);
            if (SetField(ref _coins, value))
            {
                NotifyPetStateDisplayChanged();
            }
        }
    }

    public bool IsWorking
    {
        get => _isWorking;
        private set
        {
            if (SetField(ref _isWorking, value))
            {
                OnPropertyChanged(nameof(WorkStatusText));
                OnPropertyChanged(nameof(WorkButtonText));
            }
        }
    }

    public string PersonaText => CurrentPersona switch
    {
        PetPersona.Healing => "治愈",
        PetPersona.Energetic => "元气",
        PetPersona.Professional => "专业",
        _ => "俏皮",
    };

    public bool IsChatOpen
    {
        get => _isChatOpen;
        private set => SetField(ref _isChatOpen, value);
    }

    public string ChatToggleText => IsChatOpen ? "收起聊天" : "聊聊天";
    public bool CanRetryLastFailedMessage => !_isRetrying && !string.IsNullOrWhiteSpace(_lastRetryUserMessage);
    public bool IsRetrying => _isRetrying;
    public string RetryStatusText => _retryStatusText;
    public bool IsRetryStatusVisible => !string.IsNullOrWhiteSpace(_retryStatusText);
    public bool IsPetActionPanelVisible
    {
        get => _isPetActionPanelVisible;
        private set => SetField(ref _isPetActionPanelVisible, value);
    }

    public string PetStatsText => $"饱腹 {Hunger}%  心情 {Mood}%  体力 {Energy}%  金币 {Coins}  食物 {TotalFoodCount}";
    public int TotalFoodCount => _foodInventory.Values.Sum();
    public IReadOnlyList<WardrobeItemRow> ThemeWardrobeItems => BuildWardrobeItems(ShopItemType.Theme);
    public IReadOnlyList<WardrobeItemRow> ClothingWardrobeItems => BuildWardrobeItems(ShopItemType.Theme);
    public IReadOnlyList<WardrobeItemRow> HatWardrobeItems => BuildWardrobeItems(ShopItemType.Hat);
    public IReadOnlyList<WardrobeItemRow> ScarfWardrobeItems => BuildWardrobeItems(ShopItemType.Scarf);
    public IReadOnlyList<ShopItemRow> ShopItems => BuildShopItems();
    public IReadOnlyList<ShopItemRow> FoodShopItems => BuildShopItemsByType(ShopItemType.Food);
    public IReadOnlyList<ShopItemRow> ClothingShopItems => BuildShopItemsByType(ShopItemType.Theme);
    public IReadOnlyList<ShopItemRow> HatShopItems => BuildShopItemsByType(ShopItemType.Hat);
    public IReadOnlyList<ShopItemRow> ScarfShopItems => BuildShopItemsByType(ShopItemType.Scarf);
    public string OutfitSummaryText => $"衣服：{ResolveThemeDisplayName(_appearanceThemeId)}  帽子：{ResolveHatDisplayName(_hatStyleId, _wearHat)}  围巾：{ResolveScarfDisplayName(_scarfStyleId, _wearScarf)}";

    public string WorkStatusText => IsWorking
        ? $"正在打工，剩余 {_workRemainingSeconds} 秒"
        : "空闲中";

    public string WorkButtonText => IsWorking ? "打工中..." : "去打工";

    public double CpuWarningPercent
    {
        get => _cpuWarningPercent;
        set => SetField(ref _cpuWarningPercent, value);
    }

    public double CpuCriticalPercent
    {
        get => _cpuCriticalPercent;
        set => SetField(ref _cpuCriticalPercent, value);
    }

    public double MemoryWarningPercent
    {
        get => _memoryWarningPercent;
        set => SetField(ref _memoryWarningPercent, value);
    }

    public double MemoryCriticalPercent
    {
        get => _memoryCriticalPercent;
        set => SetField(ref _memoryCriticalPercent, value);
    }

    public ProcessUsageItem? SelectedProcess
    {
        get => _selectedProcess;
        set => SetField(ref _selectedProcess, value);
    }

    public AiChatSettings CurrentAiChatSettings => _aiChatSettings;

    public string PetName
    {
        get => _petName;
        private set
        {
            var normalized = string.IsNullOrWhiteSpace(value) ? PetDefaults.DefaultPetName : value.Trim();
            if (SetField(ref _petName, normalized))
            {
                OnPropertyChanged(nameof(PetDisplayName));
                OnPropertyChanged(nameof(ChatHeaderText));
                OnPropertyChanged(nameof(ChatWindowTitle));
            }
        }
    }

    public string PetDisplayName => PetName;
    public string ChatHeaderText => $"和{PetDisplayName}聊天";
    public string ChatWindowTitle => $"{PetDisplayName} 聊天";
    public string AppearanceThemeId => _appearanceThemeId;
    public MediaColor BodyLightColor => _bodyLightColor;
    public MediaColor BodyDarkColor => _bodyDarkColor;
    public MediaColor EarColor => _earColor;
    public MediaColor EarInnerColor => _earInnerColor;
    public MediaColor BlushColor => _blushColor;
    public string HatStyleId => _hatStyleId;
    public string ScarfStyleId => _scarfStyleId;
    public MediaColor HatPrimaryColor => _hatPrimaryColor;
    public MediaColor HatSecondaryColor => _hatSecondaryColor;
    public MediaColor HatAccentColor => _hatAccentColor;
    public MediaColor ScarfPrimaryColor => _scarfPrimaryColor;
    public MediaColor ScarfSecondaryColor => _scarfSecondaryColor;
    public string? AvatarImagePath => string.IsNullOrWhiteSpace(_customAvatarImagePath) ? _avatarImagePath : _customAvatarImagePath;
    public Visibility AvatarImageVisibility => string.IsNullOrWhiteSpace(AvatarImagePath) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility VectorPetVisibility => string.IsNullOrWhiteSpace(AvatarImagePath) ? Visibility.Visible : Visibility.Collapsed;
    public bool WearHat => _wearHat;
    public bool WearScarf => _wearScarf;
    public Visibility HatVisibility => _wearHat ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ScarfVisibility => _wearScarf ? Visibility.Visible : Visibility.Collapsed;

    private string ThinkingReplyText => _localizer.Get(ThinkingReplyKey);
    private string AiUnavailableReplyText => _localizer.Get(AiUnavailableReplyKey);

    public void Dispose()
    {
        _timer.Tick -= OnTick;
        _timer.Stop();
    }

    private void RegisterCommandHandlers()
    {
        _commandBus.Register<PetPetCommand, string>((_, _) => Task.FromResult(PetPet()));
        _commandBus.Register<FeedPetCommand, string>((_, _) => Task.FromResult(FeedPet()));
        _commandBus.Register<StartWorkCommand, string>((_, _) => Task.FromResult(StartWork()));
        _commandBus.Register<ShowSystemStatusCommand, string>(async (_, token) =>
        {
            await ShowSystemStatusAsync(token);
            return BubbleText;
        });
        _commandBus.Register<ShowTopProcessesCommand, string>(async (cmd, token) =>
        {
            await ShowTopProcessesAsync(cmd.Count, token);
            return BubbleText;
        });
        _commandBus.Register<ScanSuspiciousProcessesCommand, string>(async (_, token) =>
        {
            await ShowSecurityScanAsync(token);
            return BubbleText;
        });
        _commandBus.Register<RefreshProcessesCommand, bool>(async (_, token) =>
        {
            await RefreshProcessesCoreAsync(token);
            return true;
        });
    }

    public void ToggleChat()
    {
        IsChatOpen = !IsChatOpen;
        OnPropertyChanged(nameof(ChatToggleText));
        EnsureGreetingMessage();
    }

    public void OpenChat()
    {
        if (!IsChatOpen)
        {
            IsChatOpen = true;
            OnPropertyChanged(nameof(ChatToggleText));
        }

        EnsureGreetingMessage();
    }

    public void CloseChat()
    {
        if (!IsChatOpen)
        {
            return;
        }

        IsChatOpen = false;
        OnPropertyChanged(nameof(ChatToggleText));
    }

    public void ShowPetActionPanel()
    {
        IsPetActionPanelVisible = true;
    }

    public void HidePetActionPanel()
    {
        IsPetActionPanelVisible = false;
    }

    public string PurchaseShopItem(string itemId)
    {
        var item = _shopCatalogService.GetById(itemId);
        if (item is null)
        {
            return "商品不存在，购买失败。";
        }

        var result = _inventoryService.Purchase(BuildInventorySnapshot(), item, Coins);
        if (!result.Success)
        {
            return result.ErrorMessage ?? "购买失败。";
        }

        Coins = result.Coins;
        ApplyInventorySnapshot(result.Inventory);
        var message = item.Type == ShopItemType.Food
            ? $"购买成功：{item.DisplayName} +1。金币剩余 {Coins}。"
            : $"购买成功：已解锁「{item.DisplayName}」。金币剩余 {Coins}。";
        BubbleText = message;
        _lastBubbleUpdatedAt = DateTimeOffset.Now;
        RaiseProfileChanged();
        return message;
    }

    public string EquipWardrobeItem(string itemId)
    {
        var item = _shopCatalogService.GetById(itemId);
        if (item is null)
        {
            return "外观不存在。";
        }

        var result = _inventoryService.Equip(BuildInventorySnapshot(), item);
        if (!result.Success)
        {
            return result.ErrorMessage ?? "装备失败。";
        }

        ApplyInventorySnapshot(result.Inventory);
        var message = ApplyEquippedStyle(item);
        _lastBubbleUpdatedAt = DateTimeOffset.Now;
        RaiseProfileChanged();
        return message;
    }

    public string ToggleHatFromWardrobe()
    {
        ToggleHat();
        return BubbleText;
    }

    public string ToggleScarfFromWardrobe()
    {
        ToggleScarf();
        return BubbleText;
    }

    public string SetCustomAvatarImage(string imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
        {
            return "图片路径为空。";
        }

        var fullPath = Path.GetFullPath(imagePath.Trim());
        if (!File.Exists(fullPath))
        {
            return "未找到该图片文件。";
        }

        _customAvatarImagePath = fullPath;
        OnPropertyChanged(nameof(AvatarImagePath));
        OnPropertyChanged(nameof(AvatarImageVisibility));
        OnPropertyChanged(nameof(VectorPetVisibility));
        BubbleText = "角色图已替换，已应用到宠物形象。";
        _lastBubbleUpdatedAt = DateTimeOffset.Now;
        RaiseProfileChanged();
        return BubbleText;
    }

    public string ClearCustomAvatarImage()
    {
        _customAvatarImagePath = null;
        OnPropertyChanged(nameof(AvatarImagePath));
        OnPropertyChanged(nameof(AvatarImageVisibility));
        OnPropertyChanged(nameof(VectorPetVisibility));
        BubbleText = "已恢复主题默认形象。";
        _lastBubbleUpdatedAt = DateTimeOffset.Now;
        RaiseProfileChanged();
        return BubbleText;
    }

    public async Task ExecuteFeedAsync(CancellationToken cancellationToken = default)
    {
        _ = await _commandBus.SendAsync(new FeedPetCommand(), cancellationToken);
    }

    public async Task ExecutePettingAsync(CancellationToken cancellationToken = default)
    {
        _ = await _commandBus.SendAsync(new PetPetCommand(), cancellationToken);
    }

    public async Task ExecuteWorkAsync(CancellationToken cancellationToken = default)
    {
        _ = await _commandBus.SendAsync(new StartWorkCommand(), cancellationToken);
    }

    public async Task ExecuteShowSystemStatusAsync(CancellationToken cancellationToken = default)
    {
        _ = await _commandBus.SendAsync(new ShowSystemStatusCommand(), cancellationToken);
    }

    public async Task ExecuteShowTopProcessesAsync(int count = 3, CancellationToken cancellationToken = default)
    {
        _ = await _commandBus.SendAsync(new ShowTopProcessesCommand(count), cancellationToken);
    }

    public async Task ExecuteSecurityScanAsync(CancellationToken cancellationToken = default)
    {
        _ = await _commandBus.SendAsync(new ScanSuspiciousProcessesCommand(), cancellationToken);
    }

    public void CycleAppearanceTheme()
    {
        var nextItem = GetNextOwnedAppearanceItem(ShopItemType.Theme, _appearanceThemeId);
        if (nextItem is null)
        {
            BubbleText = "当前没有可切换的已拥有皮肤。";
            _lastBubbleUpdatedAt = DateTimeOffset.Now;
            return;
        }

        _ = EquipWardrobeItem(nextItem.Id);
    }

    public void ToggleHat()
    {
        _wearHat = !_wearHat;
        OnPropertyChanged(nameof(WearHat));
        OnPropertyChanged(nameof(HatVisibility));
        NotifyStoreCollectionsChanged();
        BubbleText = _wearHat ? "给我戴上了小帽子！" : "帽子先收起来啦。";
        _lastBubbleUpdatedAt = DateTimeOffset.Now;
        RaiseProfileChanged();
    }

    public void CycleHatStyle()
    {
        var nextItem = GetNextOwnedAppearanceItem(ShopItemType.Hat, _hatStyleId);
        if (nextItem is null)
        {
            BubbleText = "当前没有可切换的已拥有帽子。";
            _lastBubbleUpdatedAt = DateTimeOffset.Now;
            return;
        }

        _ = EquipWardrobeItem(nextItem.Id);
    }

    public void ToggleScarf()
    {
        _wearScarf = !_wearScarf;
        OnPropertyChanged(nameof(WearScarf));
        OnPropertyChanged(nameof(ScarfVisibility));
        NotifyStoreCollectionsChanged();
        BubbleText = _wearScarf ? "围巾暖暖的，喜欢。" : "围巾先放回衣柜。";
        _lastBubbleUpdatedAt = DateTimeOffset.Now;
        RaiseProfileChanged();
    }

    public void CycleScarfStyle()
    {
        var nextItem = GetNextOwnedAppearanceItem(ShopItemType.Scarf, _scarfStyleId);
        if (nextItem is null)
        {
            BubbleText = "当前没有可切换的已拥有围巾。";
            _lastBubbleUpdatedAt = DateTimeOffset.Now;
            return;
        }

        _ = EquipWardrobeItem(nextItem.Id);
    }

    public void UpdateAiChatSettings(AiChatSettings settings)
    {
        _aiChatSettings = settings.Normalize();
        _localizer = new DictionaryLocalizer(_aiChatSettings.Locale);
        EmitDebug($"Debug 模式：{(_aiChatSettings.DebugMode ? "已开启" : "已关闭")}。");
    }

    public void UpdatePetName(string petName)
    {
        PetName = petName;
        RaiseProfileChanged();
    }

    public async Task SendChatAsync(CancellationToken cancellationToken = default)
    {
        var text = ChatInput.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        if (IsRetryCommand(text))
        {
            ChatInput = string.Empty;
            await RetryLastFailedChatAsync(cancellationToken);
            return;
        }

        SetRetryStatus(string.Empty);

        var trace = TraceContext.CreateRoot();
        using var _ = _traceContextAccessor.Push(trace);

        await _traceSink.WriteAsync(new TraceEvent(
            TimestampUtc: DateTimeOffset.UtcNow,
            TraceId: trace.TraceId,
            SpanId: trace.SpanId,
            ParentSpanId: trace.ParentSpanId,
            Stage: "chat.input",
            Component: "MainWindowViewModel",
            Action: "SendChatAsync",
            DurationMs: null,
            Status: TraceStatus.Ok,
            Error: null,
            Metadata: new Dictionary<string, string> { ["preview"] = Compact(text) }),
            cancellationToken);

        EmitDebug($"[{trace.TraceId[..8]}] 收到用户消息：{Compact(text)}");
        AddChat(UserLine(text));
        await AppendChatHistoryAsync(
            new ChatHistoryWriteRequest(
                ClientId: _chatClientId,
                Role: ChatHistoryRoles.User,
                Content: text,
                CreatedAtUtc: DateTimeOffset.UtcNow),
            cancellationToken);
        ChatInput = string.Empty;

        var pendingLine = AssistantLine(ThinkingReplyText);
        AddChat(pendingLine);

        var result = await BuildReplyWithFallbackAsync(text, trace, cancellationToken);

        var finalAssistantLine = AssistantLine(result.Reply);
        ReplacePendingAssistantLine(pendingLine, finalAssistantLine);
        BubbleText = result.Reply;
        _lastBubbleUpdatedAt = DateTimeOffset.Now;
        if (string.Equals(result.Action, PythonChatActionTypes.Error, StringComparison.OrdinalIgnoreCase))
        {
            SetRetryCandidate(text, finalAssistantLine);
            SetRetryStatus("请求失败，可点击“重发上条”。");
        }
        else
        {
            SetRetryCandidate(null, null);
        }
        await AppendChatHistoryAsync(
            new ChatHistoryWriteRequest(
                ClientId: _chatClientId,
                Role: ChatHistoryRoles.Assistant,
                Content: result.Reply,
                CreatedAtUtc: DateTimeOffset.UtcNow,
                RequestId: result.RequestId,
                Action: result.Action,
                Tool: result.Tool,
                ArgumentsJson: result.ArgumentsJson,
                ErrorCode: result.ErrorCode,
                ErrorMessage: result.ErrorMessage),
            cancellationToken);
        EmitDebug("AI 回复完成。");
    }

    public async Task RetryLastFailedChatAsync(CancellationToken cancellationToken = default)
    {
        if (_isRetrying)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_lastRetryUserMessage))
        {
            SetRetryStatus("当前没有可重发的消息。");
            return;
        }

        var retryText = _lastRetryUserMessage;
        SetRetrying(true);
        SetRetryStatus("重试中...");

        try
        {
            var retryAssistantIndex = FindRetryAssistantLineIndex();
            if (retryAssistantIndex >= 0)
            {
                ChatMessages[retryAssistantIndex] = AssistantLine(ThinkingReplyText);
            }

            var trace = TraceContext.CreateRoot();
            using var _ = _traceContextAccessor.Push(trace);
            await _traceSink.WriteAsync(new TraceEvent(
                TimestampUtc: DateTimeOffset.UtcNow,
                TraceId: trace.TraceId,
                SpanId: trace.SpanId,
                ParentSpanId: trace.ParentSpanId,
                Stage: "chat.retry",
                Component: "MainWindowViewModel",
                Action: "RetryLastFailedChatAsync",
                DurationMs: null,
                Status: TraceStatus.Ok,
                Error: null,
                Metadata: new Dictionary<string, string> { ["preview"] = Compact(retryText) }),
                cancellationToken);

            var result = await BuildReplyWithFallbackAsync(retryText, trace, cancellationToken);
            var finalAssistantLine = AssistantLine(result.Reply);

            if (retryAssistantIndex >= 0)
            {
                ChatMessages[retryAssistantIndex] = finalAssistantLine;
            }
            else
            {
                AddChat(finalAssistantLine);
            }

            BubbleText = result.Reply;
            _lastBubbleUpdatedAt = DateTimeOffset.Now;

            var updatedInPlace = false;
            if (!string.IsNullOrWhiteSpace(_lastRetryAssistantLine))
            {
                updatedInPlace = await TryUpdateLastFailedAssistantAsync(result, cancellationToken);
            }

            if (!updatedInPlace)
            {
                await AppendChatHistoryAsync(
                    new ChatHistoryWriteRequest(
                        ClientId: _chatClientId,
                        Role: ChatHistoryRoles.Assistant,
                        Content: result.Reply,
                        CreatedAtUtc: DateTimeOffset.UtcNow,
                        RequestId: result.RequestId,
                        Action: result.Action,
                        Tool: result.Tool,
                        ArgumentsJson: result.ArgumentsJson,
                        ErrorCode: result.ErrorCode,
                        ErrorMessage: result.ErrorMessage),
                    cancellationToken);
            }

            if (string.Equals(result.Action, PythonChatActionTypes.Error, StringComparison.OrdinalIgnoreCase))
            {
                SetRetryCandidate(retryText, finalAssistantLine);
                SetRetryStatus("重试失败，可继续重发。");
            }
            else
            {
                SetRetryCandidate(null, null);
                SetRetryStatus("重试成功。");
            }

            EmitDebug("重试完成。");
        }
        catch (Exception ex)
        {
            EmitDebug("重试异常：" + ex.Message);
            SetRetryStatus("重试失败，请稍后再试。");
        }
        finally
        {
            SetRetrying(false);
        }
    }

    public void SetPersona(PetPersona persona)
    {
        if (persona == CurrentPersona)
        {
            return;
        }

        CurrentPersona = persona;
        _dialogueService.SetPersona(persona);

        BubbleText = _dialogueService.CreatePersonaSwitchedMessage(persona);
        _lastBubbleUpdatedAt = DateTimeOffset.Now;

        OnPropertyChanged(nameof(PersonaText));
        PersonaChanged?.Invoke(this, persona);
        RaiseProfileChanged();
    }

    public void ReactToPetTap()
    {
        _ = PetPet();
    }

    public string PetPet()
    {
        var now = DateTimeOffset.Now;
        var rapidRepeat = (now - _lastPettingAt) < TimeSpan.FromMilliseconds(450);
        _lastPettingAt = now;

        if (!rapidRepeat)
        {
            Mood = Math.Clamp(Mood + PettingMoodGain, 0, 100);
            Energy = Math.Clamp(Energy + PettingEnergyGain, 0, 100);
        }

        var message = _dialogueService.CreatePettingMessage(Mood, Energy);
        BubbleText = message;
        _lastBubbleUpdatedAt = now;
        PetActionVisualRequested?.Invoke(this, PetActionVisualType.Petting);
        RaiseProfileChanged();
        return message;
    }

    public string FeedPet()
    {
        var foodItem = ResolveFeedItem();
        if (foodItem is null)
        {
            var emptyMessage = "背包里没有食物了，先去商店买点吃的吧。";
            BubbleText = emptyMessage;
            _lastBubbleUpdatedAt = DateTimeOffset.Now;
            return emptyMessage;
        }

        var consumeResult = _inventoryService.ConsumeFood(BuildInventorySnapshot(), foodItem);
        if (!consumeResult.Success)
        {
            var failed = "背包里没有食物了，先去商店买点吃的吧。";
            BubbleText = failed;
            _lastBubbleUpdatedAt = DateTimeOffset.Now;
            return failed;
        }

        ApplyInventorySnapshot(consumeResult.Inventory);
        Hunger = Math.Clamp(Hunger + consumeResult.HungerGain, 0, 100);
        Mood = Math.Clamp(Mood + consumeResult.MoodGain, 0, 100);

        var message = $"{_dialogueService.CreateFeedMessage(Hunger, Coins)}（消耗：{foodItem.DisplayName} x1）";
        PetActionVisualRequested?.Invoke(this, PetActionVisualType.Feed);
        BubbleText = message;
        _lastBubbleUpdatedAt = DateTimeOffset.Now;

        RaiseProfileChanged();
        return message;
    }

    public string StartWork()
    {
        var result = _workService.StartWork(IsWorking, Hunger, Mood, Energy);
        IsWorking = result.IsWorking;
        _workRemainingSeconds = result.WorkRemainingSeconds;
        Hunger = result.Hunger;
        Mood = result.Mood;
        Energy = result.Energy;

        OnPropertyChanged(nameof(WorkStatusText));
        var message = result.Message;
        if (result.IsWorking)
        {
            PetActionVisualRequested?.Invoke(this, PetActionVisualType.WorkStarted);
        }
        BubbleText = message;
        _lastBubbleUpdatedAt = DateTimeOffset.Now;

        RaiseProfileChanged();
        return message;
    }

    public async Task ShowSystemStatusAsync(CancellationToken cancellationToken = default)
    {
        var snapshot = await _systemMonitorService.ReadSnapshotAsync(cancellationToken);
        _latestSnapshot = snapshot;

        var summary = $"系统{ToAlertLevelText(snapshot.AlertLevel)}：CPU {snapshot.CpuUsagePercent:0.0}% / 内存 {snapshot.MemoryUsagePercent:0.0}%";
        ProcessActionText = $"系统状态已刷新（{snapshot.CapturedAt:HH:mm:ss}）。";
        BubbleText = summary;
        _lastBubbleUpdatedAt = DateTimeOffset.Now;
    }

    public async Task ShowTopProcessesAsync(int count = 3, CancellationToken cancellationToken = default)
    {
        await RefreshProcessesCoreAsync(cancellationToken);

        if (TopProcesses.Count == 0)
        {
            BubbleText = _localizer.Get("system.no_process_data");
            ProcessActionText = "高占用进程：暂无数据。";
            _lastBubbleUpdatedAt = DateTimeOffset.Now;
            return;
        }

        var take = Math.Clamp(count, 1, 6);
        var top = TopProcesses
            .Take(take)
            .Select((x, i) => $"{i + 1}.{x.ProcessName} {x.MemoryText}");

        var summary = "高占用进程：" + string.Join("，", top);
        BubbleText = summary;
        ProcessActionText = $"已通过右键菜单刷新，展示前 {Math.Min(take, TopProcesses.Count)} 项。";
        _lastBubbleUpdatedAt = DateTimeOffset.Now;
    }

    public async Task ShowSecurityScanAsync(CancellationToken cancellationToken = default)
    {
        var findings = await _processSecurityService.ScanSuspiciousAsync(5, cancellationToken);
        if (findings.Count == 0)
        {
            BubbleText = "这次扫描没有发现可疑进程。";
            ProcessActionText = "安全扫描完成：未发现异常。";
            _lastBubbleUpdatedAt = DateTimeOffset.Now;
            return;
        }

        var top = findings
            .Take(3)
            .Select(x => $"{x.ProcessName}({x.ProcessId}) {ToSeverityText(x.Severity)}")
            .ToArray();

        var summary = "发现可疑项：" + string.Join("，", top);
        BubbleText = summary;
        ProcessActionText = $"安全扫描完成：发现 {findings.Count} 个可疑进程。";
        _lastBubbleUpdatedAt = DateTimeOffset.Now;
    }

    public Task RefreshProcessesAsync(CancellationToken cancellationToken = default)
    {
        return _commandBus.SendAsync(new RefreshProcessesCommand(), cancellationToken);
    }

    public async Task TerminateSelectedProcessAsync(CancellationToken cancellationToken = default)
    {
        if (SelectedProcess is null)
        {
            ProcessActionText = "请先在列表中选择一个进程。";
            return;
        }

        var result = await _processSecurityService.TerminateAsync(SelectedProcess.ProcessId, cancellationToken);
        ProcessActionText = result.Message;
        BubbleText = _dialogueService.CreateProcessActionMessage(result);
        _lastBubbleUpdatedAt = DateTimeOffset.Now;

        if (result.IsSuccess)
        {
            await RefreshProcessesCoreAsync(cancellationToken);
        }
    }

    public async Task SaveThresholdsAsync(CancellationToken cancellationToken = default)
    {
        if (!ValidateThresholds(out var error))
        {
            BubbleText = error;
            _lastBubbleUpdatedAt = DateTimeOffset.Now;
            return;
        }

        var thresholds = new MonitorThresholds(
            CpuWarningPercent,
            CpuCriticalPercent,
            MemoryWarningPercent,
            MemoryCriticalPercent);

        _thresholdsProvider.Update(thresholds);
        await _thresholdsStore.SaveAsync(thresholds, cancellationToken);

        BubbleText = _dialogueService.CreateThresholdSavedMessage();
        ProcessActionText = "阈值配置已更新。";
        _lastBubbleUpdatedAt = DateTimeOffset.Now;
    }

    private async void OnTick(object? sender, EventArgs e)
    {
        await RefreshAllAsync(forceProcessRefresh: false);
    }

    private async Task RefreshAllAsync(bool forceProcessRefresh)
    {
        if (_isRefreshing)
        {
            return;
        }

        _isRefreshing = true;
        try
        {
        var snapshot = await _systemMonitorService.ReadSnapshotAsync();
            _latestSnapshot = snapshot;
            UpdateStatus(snapshot);

            _tickCount++;
            AdvanceWork();

            if (_tickCount % PassiveTickInterval == 0)
            {
                ApplyPassiveStateChange();
            }

            if (forceProcessRefresh || _tickCount % 4 == 0)
            {
                await RefreshProcessesCoreAsync();
            }

            if (_tickCount % SecurityScanIntervalTicks == 0)
            {
                await ScanSuspiciousProcessesCoreAsync();
            }
        }
        catch
        {
            StatusText = "状态：监控异常";
            MetricsText = "CPU: --  内存: --";
            BubbleText = _dialogueService.CreateMonitorErrorMessage();
            StatusBrush = Brushes.IndianRed;
            TimeText = DateTime.Now.ToString("HH:mm:ss");
            _lastBubbleUpdatedAt = DateTimeOffset.Now;
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    private void UpdateStatus(SystemSnapshot snapshot)
    {
        TimeText = snapshot.CapturedAt.ToString("HH:mm:ss");
        MetricsText = $"CPU: {snapshot.CpuUsagePercent,5:0.0}%   内存: {snapshot.MemoryUsagePercent,5:0.0}%";

        var recovered = _lastAlertLevel is not null
            && _lastAlertLevel != MonitorAlertLevel.Normal
            && snapshot.AlertLevel == MonitorAlertLevel.Normal;

        if (recovered)
        {
            BubbleText = _dialogueService.CreateRecoveredMessage(snapshot);
            _lastBubbleUpdatedAt = DateTimeOffset.Now;
        }
        else if (ShouldUpdateBubble(snapshot))
        {
            BubbleText = _dialogueService.CreateStatusMessage(snapshot);
            _lastBubbleUpdatedAt = DateTimeOffset.Now;
        }

        switch (snapshot.AlertLevel)
        {
            case MonitorAlertLevel.Critical:
                StatusText = "状态：告警";
                StatusBrush = Brushes.OrangeRed;
                break;
            case MonitorAlertLevel.Warning:
                StatusText = "状态：注意";
                StatusBrush = Brushes.Goldenrod;
                break;
            default:
                StatusText = "状态：正常";
                StatusBrush = Brushes.MediumSeaGreen;
                break;
        }

        _lastAlertLevel = snapshot.AlertLevel;
    }

    private void AdvanceWork()
    {
        if (!IsWorking)
        {
            return;
        }

        _workRemainingSeconds = Math.Max(0, _workRemainingSeconds - 2);
        OnPropertyChanged(nameof(WorkStatusText));

        if (_workRemainingSeconds > 0)
        {
            return;
        }

        IsWorking = false;
        var reward = 18 + _random.Next(8, 15) + (Mood / 20);
        Coins += reward;
        Mood += 8;
        Hunger -= 6;

        BubbleText = _dialogueService.CreateWorkFinishedMessage(reward, Coins);
        _lastBubbleUpdatedAt = DateTimeOffset.Now;
        PetActionVisualRequested?.Invoke(this, PetActionVisualType.WorkCompleted);
        RaiseProfileChanged();
    }

    private void ApplyPassiveStateChange()
    {
        var before = (Hunger, Mood, Energy, Coins);

        Hunger -= 1;

        if (Hunger < 30)
        {
            Mood -= 1;
        }

        if (!IsWorking)
        {
            Energy += 1;
        }

        if (Hunger <= 20 || Energy <= 20)
        {
            var reminder = _dialogueService.CreateNeedsReminder(Hunger, Energy);
            if (!string.IsNullOrWhiteSpace(reminder) && (DateTimeOffset.Now - _lastBubbleUpdatedAt) > TimeSpan.FromSeconds(10))
            {
                BubbleText = reminder;
                _lastBubbleUpdatedAt = DateTimeOffset.Now;
            }
        }

        if (before != (Hunger, Mood, Energy, Coins))
        {
            RaiseProfileChanged();
        }
    }

    private async Task<ChatReplyResult> BuildChatReplyAsync(string input, CancellationToken cancellationToken)
    {
        if (ContainsAny(input, "帮助", "help", "你会什么"))
        {
            return new ChatReplyResult(_dialogueService.CreateHelpMessage());
        }

        if (ContainsAny(input, "商店", "衣柜", "买吃的", "买食物", "买帽子", "买围巾", "买皮肤"))
        {
            return new ChatReplyResult("把鼠标移到我身上，点“商店”就可以购买食物和外观啦。");
        }

        if (ContainsAny(input, "摸摸", "摸头", "rua", "贴贴"))
        {
            return new ChatReplyResult(await _commandBus.SendAsync(new PetPetCommand(), cancellationToken));
        }

        if (ContainsAny(input, "喂食", "喂你", "投喂", "吃饭"))
        {
            return new ChatReplyResult(await _commandBus.SendAsync(new FeedPetCommand(), cancellationToken));
        }

        if (ContainsAny(input, "打工", "赚钱", "搬砖", "上班"))
        {
            return new ChatReplyResult(await _commandBus.SendAsync(new StartWorkCommand(), cancellationToken));
        }

        if (ContainsAny(input, "状态值", "饱腹", "心情", "体力", "金币"))
        {
            return new ChatReplyResult($"当前状态：{PetStatsText}，{WorkStatusText}。");
        }

        if (ContainsAny(input, "过来", "来这边", "来我这"))
        {
            SummonRequested?.Invoke(this, EventArgs.Empty);
            return new ChatReplyResult("我来啦，已经往你鼠标边上靠过去了。");
        }

        if (TryResolvePersona(input, out var persona))
        {
            SetPersona(persona);
            return new ChatReplyResult(_dialogueService.CreatePersonaSwitchedMessage(persona));
        }

        if (_aiChatSettings.Enabled
            && _aiChatSettings.Backend == AiBackendType.CodexCli
            && !ShouldInvokeTaskAiForInput(input))
        {
            EmitDebug("检测到普通聊天，跳过 Codex 干活链路。");
            return new ChatReplyResult(_dialogueService.CreateSmallTalkReply(input, _latestSnapshot));
        }

        var aiReply = await TryBuildAiReplyAsync(input, cancellationToken);
        if (aiReply is not null && !string.IsNullOrWhiteSpace(aiReply.Reply))
        {
            var normalizedAiReply = NormalizeAiReply(aiReply.Reply);
            if (LooksLikeOffPersonaReply(input, normalizedAiReply))
            {
                EmitDebug("AI 输出偏离宠物风格，已回退本地宠物回复。");
                return new ChatReplyResult(_dialogueService.CreateAiDriftFallbackMessage(input, _latestSnapshot));
            }

            return aiReply with { Reply = normalizedAiReply };
        }

        if (_aiChatSettings.Enabled)
        {
            if (_aiChatSettings.Backend == AiBackendType.CodexCli)
            {
                return new ChatReplyResult("这次没接上。我更擅长“具体任务”指令，比如：`帮我分析当前高占用进程`、`帮我写一条压缩日志命令`。");
            }

            return new ChatReplyResult(AiUnavailableReplyText);
        }

        return new ChatReplyResult(_dialogueService.CreateSmallTalkReply(input, null));
    }

    private async Task<ChatReplyResult?> TryBuildAiReplyAsync(string input, CancellationToken cancellationToken)
    {
        if (!_aiChatSettings.Enabled)
        {
            EmitDebug("AI 开关关闭，跳过 AI。");
            return null;
        }

        var history = BuildAiHistory();
        EmitDebug($"调用 AI，历史消息条数：{history.Count}。");

        if (_aiChatSettings.Backend == AiBackendType.PythonService)
        {
            var action = await _pythonAiChatService.GenerateActionAsync(
                input,
                history,
                _aiChatSettings,
                debugLog: EmitDebug,
                cancellationToken: cancellationToken,
                clientId: _chatClientId);
            return await ResolvePythonActionReplyAsync(action, cancellationToken);
        }

        var reply = await _chatService.GenerateReplyAsync(input, history, _aiChatSettings, EmitDebug, cancellationToken);
        if (string.IsNullOrWhiteSpace(reply))
        {
            return null;
        }

        return new ChatReplyResult(reply);
    }

    private async Task<ChatReplyResult?> ResolvePythonActionReplyAsync(PythonChatAction? action, CancellationToken cancellationToken)
    {
        if (action is null)
        {
            EmitDebug("PythonService: 未返回有效 action。");
            return null;
        }

        if (string.Equals(action.Action, PythonChatActionTypes.Message, StringComparison.OrdinalIgnoreCase))
        {
            return new ChatReplyResult(
                Reply: action.Message ?? string.Empty,
                Action: PythonChatActionTypes.Message,
                RequestId: action.RequestId);
        }

        if (string.Equals(action.Action, PythonChatActionTypes.ToolCall, StringComparison.OrdinalIgnoreCase))
        {
            var tool = (action.Tool ?? string.Empty).Trim();
            EmitDebug($"PythonService: 执行 tool-call `{tool}`。");
            var toolReply = tool switch
            {
                "get_system_status" => await _commandBus.SendAsync(new ShowSystemStatusCommand(), cancellationToken),
                "list_top_processes" => await _commandBus.SendAsync(
                    new ShowTopProcessesCommand(Math.Clamp(action.GetIntArgument("count", 3), 1, 8)),
                    cancellationToken),
                "scan_suspicious_processes" => await _commandBus.SendAsync(new ScanSuspiciousProcessesCommand(), cancellationToken),
                "get_time" => $"现在时间：{DateTime.Now:HH:mm:ss}。",
                _ => "这个工具暂时不支持执行。",
            };
            return new ChatReplyResult(
                Reply: toolReply,
                Action: PythonChatActionTypes.ToolCall,
                RequestId: action.RequestId,
                Tool: tool,
                ArgumentsJson: action.GetArgumentsJson());
        }

        if (string.Equals(action.Action, PythonChatActionTypes.Error, StringComparison.OrdinalIgnoreCase))
        {
            var code = string.IsNullOrWhiteSpace(action.ErrorCode) ? "upstream_error" : action.ErrorCode;
            var message = string.IsNullOrWhiteSpace(action.ErrorMessage) ? "模型返回错误。" : action.ErrorMessage;
            EmitDebug($"PythonService: error action `{code}` - {message}");
            return new ChatReplyResult(
                Reply: message,
                Action: PythonChatActionTypes.Error,
                RequestId: action.RequestId,
                ErrorCode: code,
                ErrorMessage: message);
        }

        EmitDebug($"PythonService: 未知 action `{action.Action}`。");
        return new ChatReplyResult(
            Reply: "我这次没接上模型服务，请稍后重试或检查上游连接。",
            Action: PythonChatActionTypes.Error,
            RequestId: action.RequestId,
            ErrorCode: "unknown_action",
            ErrorMessage: $"Unknown action: {action.Action}");
    }

    private IReadOnlyList<string> BuildAiHistory()
    {
        var filtered = ChatMessages
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Where(x => !x.StartsWith("[调试 ", StringComparison.Ordinal))
            .Where(x => !x.Contains(ThinkingReplyText, StringComparison.Ordinal))
            .ToList();

        // DeepSeek-R1 is prone to amplifying its own long reasoning in multi-turn chat.
        // Keep only user lines to avoid self-reinforcing "出题/解题" loops.
        if ((_aiChatSettings.Backend == AiBackendType.OpenAiCompatible
             || _aiChatSettings.Backend == AiBackendType.PythonService)
            && _aiChatSettings.Model.Contains("deepseek-r1", StringComparison.OrdinalIgnoreCase))
        {
            return filtered
                .Where(IsUserChatLine)
                .TakeLast(8)
                .ToList();
        }

        return filtered.TakeLast(12).ToList();
    }

    private static bool IsUserChatLine(string line)
    {
        return line.StartsWith("你：", StringComparison.Ordinal)
            || line.StartsWith("你:", StringComparison.Ordinal);
    }

    private static bool ShouldInvokeTaskAiForInput(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        if (ContainsAny(input, "帮我", "请你", "执行", "运行", "打开", "关闭", "创建", "修改", "写", "生成", "命令", "终端"))
        {
            return true;
        }

        if (ContainsAny(input, "脚本", "文件", "代码", "排查", "分析", "优化", "修复", "扫描", "日志", "进程", "安全"))
        {
            return true;
        }

        if (ContainsAny(input, "你好", "在吗", "聊聊", "晚安", "早安", "谢谢", "叫什么", "你是谁", "心情", "哈哈", "在干嘛", "干嘛呢", "抱抱", "贴贴"))
        {
            return false;
        }

        return false;
    }

    private static bool ShouldUsePetSmallTalk(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return true;
        }

        return ContainsAny(
            input,
            "你好",
            "嗨",
            "在吗",
            "聊聊",
            "晚安",
            "早安",
            "在干嘛",
            "干嘛呢",
            "忙啥",
            "在做什么",
            "谢谢",
            "辛苦了",
            "叫什么",
            "你是谁",
            "今天怎么样",
            "心情",
            "哈哈",
            "可爱",
            "抱抱",
            "摸摸",
            "贴贴",
            "想你",
            "无聊");
    }

    private bool LooksLikeOffPersonaReply(string userInput, string reply)
    {
        if (string.IsNullOrWhiteSpace(reply))
        {
            return true;
        }

        var keywordHits = OffPersonaReplyKeywords.Count(x => reply.Contains(x, StringComparison.OrdinalIgnoreCase));
        if (keywordHits >= 2)
        {
            return true;
        }

        if (!ContainsAny(userInput, "题", "数学", "计算", "解答", "分析")
            && keywordHits >= 1
            && reply.Length > 80)
        {
            return true;
        }

        if (reply.Count(c => c == '\n') >= 4 && ContainsAny(reply, "1.", "2.", "3."))
        {
            return true;
        }

        return false;
    }

    private static string NormalizeAiReply(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var compact = text.Replace("\r", string.Empty).Trim();
        compact = Regex.Replace(compact, @"\n{3,}", "\n\n");
        return compact;
    }

    private void EnsureGreetingMessage()
    {
        if (ChatMessages.Count == 0 && IsChatOpen)
        {
            AddChat(AssistantLine(_dialogueService.CreateGreetingMessage()));
        }
    }

    private async Task RestoreChatHistoryAsync()
    {
        try
        {
            var history = await _chatHistoryStore.LoadTimelineAsync(_chatClientId).ConfigureAwait(false);
            if (history.Count == 0)
            {
                return;
            }

            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher is null)
            {
                return;
            }

            await dispatcher.InvokeAsync(() =>
            {
                foreach (var item in history)
                {
                    if (string.Equals(item.Role, ChatHistoryRoles.User, StringComparison.OrdinalIgnoreCase))
                    {
                        AddChat(UserLine(item.Content));
                        continue;
                    }

                    AddChat(AssistantLine(item.Content));
                }

                var lastItem = history[^1];
                if (string.Equals(lastItem.Role, ChatHistoryRoles.User, StringComparison.OrdinalIgnoreCase))
                {
                    SetRetryCandidate(lastItem.Content, null);
                }
                else if (string.Equals(lastItem.Role, ChatHistoryRoles.Assistant, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(lastItem.Action, PythonChatActionTypes.Error, StringComparison.OrdinalIgnoreCase))
                {
                    var lastUser = history
                        .Take(history.Count - 1)
                        .LastOrDefault(x => string.Equals(x.Role, ChatHistoryRoles.User, StringComparison.OrdinalIgnoreCase));
                    SetRetryCandidate(lastUser?.Content, AssistantLine(lastItem.Content));
                }
                else
                {
                    SetRetryCandidate(null, null);
                }

                EmitDebug($"聊天历史已恢复：{history.Count} 条。");
            });
        }
        catch (Exception ex)
        {
            EmitDebug("聊天历史恢复失败：" + ex.Message);
        }
    }

    private async Task AppendChatHistoryAsync(ChatHistoryWriteRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await _chatHistoryStore.AppendAsync(request, cancellationToken);
        }
        catch (Exception ex)
        {
            EmitDebug("聊天历史写入失败：" + ex.Message);
        }
    }

    private void AddChat(string message)
    {
        ChatMessages.Add(message);
    }

    private void AddDebug(string message)
    {
        DebugMessages.Add(message);
        while (DebugMessages.Count > MaxDebugMessages)
        {
            DebugMessages.RemoveAt(0);
        }
    }

    private void ReplacePendingAssistantLine(string pendingLine, string finalLine)
    {
        if (ChatMessages.Count > 0 && string.Equals(ChatMessages[^1], pendingLine, StringComparison.Ordinal))
        {
            ChatMessages[^1] = finalLine;
            return;
        }

        AddChat(finalLine);
    }

    private void EmitDebug(string message)
    {
        if (!_aiChatSettings.DebugMode || string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        var line = $"[调试 {DateTime.Now:HH:mm:ss}] {message}";
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            _ = dispatcher.InvokeAsync(() => AddDebug(line));
            return;
        }

        AddDebug(line);
    }

    private async Task<ChatReplyResult> BuildReplyWithFallbackAsync(
        string input,
        TraceContext trace,
        CancellationToken cancellationToken)
    {
        try
        {
            return await BuildChatReplyAsync(input, cancellationToken);
        }
        catch (Exception ex)
        {
            EmitDebug("处理消息异常，已返回兜底文案。");
            await _traceSink.WriteAsync(new TraceEvent(
                TimestampUtc: DateTimeOffset.UtcNow,
                TraceId: trace.TraceId,
                SpanId: trace.SpanId,
                ParentSpanId: trace.ParentSpanId,
                Stage: "chat.error",
                Component: "MainWindowViewModel",
                Action: "BuildChatReplyAsync",
                DurationMs: null,
                Status: TraceStatus.Error,
                Error: ex.Message,
                Metadata: null),
                cancellationToken);
            return new ChatReplyResult(
                Reply: "我刚刚没接住这句，能再发一次吗？",
                Action: PythonChatActionTypes.Error,
                ErrorCode: "chat_exception",
                ErrorMessage: ex.Message);
        }
    }

    private async Task<bool> TryUpdateLastFailedAssistantAsync(ChatReplyResult result, CancellationToken cancellationToken)
    {
        try
        {
            return await _chatHistoryStore.TryUpdateLastFailedAssistantAsync(
                _chatClientId,
                new ChatHistoryAssistantUpdateRequest(
                    Content: result.Reply,
                    RequestId: result.RequestId,
                    Action: result.Action,
                    Tool: result.Tool,
                    ArgumentsJson: result.ArgumentsJson,
                    ErrorCode: result.ErrorCode,
                    ErrorMessage: result.ErrorMessage),
                cancellationToken);
        }
        catch (Exception ex)
        {
            EmitDebug("聊天历史重试更新失败：" + ex.Message);
            return false;
        }
    }

    private void SetRetryCandidate(string? userMessage, string? assistantLine)
    {
        var normalizedUserMessage = string.IsNullOrWhiteSpace(userMessage) ? null : userMessage.Trim();
        var normalizedAssistantLine = string.IsNullOrWhiteSpace(assistantLine) ? null : assistantLine.Trim();
        if (string.Equals(_lastRetryUserMessage, normalizedUserMessage, StringComparison.Ordinal)
            && string.Equals(_lastRetryAssistantLine, normalizedAssistantLine, StringComparison.Ordinal))
        {
            return;
        }

        _lastRetryUserMessage = normalizedUserMessage;
        _lastRetryAssistantLine = normalizedAssistantLine;
        OnPropertyChanged(nameof(CanRetryLastFailedMessage));
    }

    private int FindRetryAssistantLineIndex()
    {
        if (string.IsNullOrWhiteSpace(_lastRetryAssistantLine))
        {
            return -1;
        }

        for (var i = ChatMessages.Count - 1; i >= 0; i--)
        {
            if (string.Equals(ChatMessages[i], _lastRetryAssistantLine, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private void SetRetryStatus(string text)
    {
        if (SetField(ref _retryStatusText, text ?? string.Empty, nameof(RetryStatusText)))
        {
            OnPropertyChanged(nameof(IsRetryStatusVisible));
        }
    }

    private void SetRetrying(bool isRetrying)
    {
        if (SetField(ref _isRetrying, isRetrying, nameof(IsRetrying)))
        {
            OnPropertyChanged(nameof(CanRetryLastFailedMessage));
        }
    }

    private static bool IsRetryCommand(string text)
    {
        return string.Equals(text, "/retry", StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, "重发", StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, "重发上条", StringComparison.OrdinalIgnoreCase);
    }

    private static string Compact(string text, int max = 72)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var oneLine = text.Replace("\r", " ").Replace("\n", " ").Trim();
        return oneLine.Length <= max ? oneLine : oneLine[..max] + "...";
    }

    private bool ShouldUpdateBubble(SystemSnapshot snapshot)
    {
        var now = DateTimeOffset.Now;
        if (_lastAlertLevel is null || snapshot.AlertLevel != _lastAlertLevel)
        {
            return true;
        }

        if ((now - _lastBubbleUpdatedAt) < TimeSpan.FromSeconds(8))
        {
            return false;
        }

        if (snapshot.AlertLevel != MonitorAlertLevel.Normal)
        {
            return true;
        }

        return _tickCount % 5 == 0;
    }

    private async Task RefreshProcessesCoreAsync(CancellationToken cancellationToken = default)
    {
        var processes = await _processSecurityService.GetTopProcessesAsync(6, cancellationToken);

        TopProcesses.Clear();
        foreach (var process in processes)
        {
            TopProcesses.Add(new ProcessUsageItem(
                process.ProcessId,
                process.ProcessName,
                $"{process.MemoryMb:0.0} MB",
                process.IsResponding ? "响应中" : "无响应"));
        }

        ProcessActionText = TopProcesses.Count == 0
            ? "未读取到可用进程信息。"
            : $"已刷新进程列表，共 {TopProcesses.Count} 项。";
    }

    private async Task ScanSuspiciousProcessesCoreAsync(CancellationToken cancellationToken = default)
    {
        var findings = await _processSecurityService.ScanSuspiciousAsync(5, cancellationToken);
        if (findings.Count == 0)
        {
            return;
        }

        var newFindings = findings
            .Where(IsNewSuspiciousFinding)
            .ToList();

        if (newFindings.Count == 0)
        {
            return;
        }

        var alertMessage = _dialogueService.CreateSecurityAlertMessage(newFindings);
        BubbleText = alertMessage;
        _lastBubbleUpdatedAt = DateTimeOffset.Now;
        ProcessActionText = $"安全提醒：发现 {newFindings.Count} 个可疑进程。";
        AddChat(AssistantLine(alertMessage));
    }

    private bool IsNewSuspiciousFinding(SuspiciousProcessFinding finding)
    {
        if (_reportedSuspiciousSignatures.Count > 320)
        {
            _reportedSuspiciousSignatures.Clear();
        }

        var signature = $"{finding.ProcessId}|{finding.ProcessName}|{finding.Reason}";
        return _reportedSuspiciousSignatures.Add(signature);
    }

    private static bool ContainsAny(string text, params string[] keywords)
    {
        foreach (var keyword in keywords)
        {
            if (text.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string ToAlertLevelText(MonitorAlertLevel level)
    {
        return level switch
        {
            MonitorAlertLevel.Critical => "告警",
            MonitorAlertLevel.Warning => "注意",
            _ => "正常",
        };
    }

    private static string ToSeverityText(SuspiciousProcessSeverity severity)
    {
        return severity switch
        {
            SuspiciousProcessSeverity.High => "高风险",
            SuspiciousProcessSeverity.Medium => "中风险",
            _ => "低风险",
        };
    }

    private static bool TryResolvePersona(string text, out PetPersona persona)
    {
        persona = PetPersona.Healing;

        if (ContainsAny(text, "治愈", "温柔"))
        {
            persona = PetPersona.Healing;
            return true;
        }

        if (ContainsAny(text, "元气", "活力"))
        {
            persona = PetPersona.Energetic;
            return true;
        }

        if (ContainsAny(text, "专业", "严肃"))
        {
            persona = PetPersona.Professional;
            return true;
        }

        if (ContainsAny(text, "俏皮", "可爱", "调皮"))
        {
            persona = PetPersona.Playful;
            return true;
        }

        return false;
    }

    private bool ValidateThresholds(out string error)
    {
        error = string.Empty;

        if (CpuWarningPercent >= CpuCriticalPercent)
        {
            error = "CPU 预警阈值必须低于 CPU 告警阈值。";
            return false;
        }

        if (MemoryWarningPercent >= MemoryCriticalPercent)
        {
            error = "内存预警阈值必须低于内存告警阈值。";
            return false;
        }

        return true;
    }

    private void ApplyOfflineStateChange(DateTimeOffset lastUpdatedUtc)
    {
        if (lastUpdatedUtc == default)
        {
            return;
        }

        var elapsed = DateTimeOffset.UtcNow - lastUpdatedUtc;
        if (elapsed <= TimeSpan.Zero)
        {
            return;
        }

        var hungerLoss = (int)Math.Min(30, elapsed.TotalMinutes / 12);
        var energyGain = (int)Math.Min(24, elapsed.TotalMinutes / 8);

        Hunger -= hungerLoss;
        Energy += energyGain;

        if (Hunger < 35)
        {
            Mood -= 3;
        }
    }

    private void EnsureStarterOwnedInventory()
    {
        var merged = _inventoryService.EnsureStarterOwned(BuildInventorySnapshot(), _shopCatalogService.StarterOwnedItemIds);
        _foodInventory = new Dictionary<string, int>(merged.FoodInventory, StringComparer.OrdinalIgnoreCase);
        _ownedItemIds = new HashSet<string>(merged.OwnedItemIds, StringComparer.OrdinalIgnoreCase);

        foreach (var appearanceItem in _shopCatalogService.Items.Where(x => x.Type != ShopItemType.Food))
        {
            var targetStyleId = string.IsNullOrWhiteSpace(appearanceItem.TargetStyleId) ? appearanceItem.Id : appearanceItem.TargetStyleId.Trim();
            if (appearanceItem.Type == ShopItemType.Theme && string.Equals(targetStyleId, _appearanceThemeId, StringComparison.OrdinalIgnoreCase))
            {
                _ownedItemIds.Add(appearanceItem.Id);
            }
            else if (appearanceItem.Type == ShopItemType.Hat && string.Equals(targetStyleId, _hatStyleId, StringComparison.OrdinalIgnoreCase))
            {
                _ownedItemIds.Add(appearanceItem.Id);
            }
            else if (appearanceItem.Type == ShopItemType.Scarf && string.Equals(targetStyleId, _scarfStyleId, StringComparison.OrdinalIgnoreCase))
            {
                _ownedItemIds.Add(appearanceItem.Id);
            }
        }

        NotifyStoreCollectionsChanged();
    }

    private InventorySnapshot BuildInventorySnapshot()
    {
        return new InventorySnapshot(
            FoodInventory: new Dictionary<string, int>(_foodInventory, StringComparer.OrdinalIgnoreCase),
            OwnedItemIds: _ownedItemIds.ToArray(),
            EquippedThemeId: _appearanceThemeId,
            EquippedHatStyleId: _hatStyleId,
            EquippedScarfStyleId: _scarfStyleId);
    }

    private void ApplyInventorySnapshot(InventorySnapshot snapshot)
    {
        _foodInventory = new Dictionary<string, int>(snapshot.FoodInventory, StringComparer.OrdinalIgnoreCase);
        _ownedItemIds = new HashSet<string>(snapshot.OwnedItemIds, StringComparer.OrdinalIgnoreCase);
        NotifyStoreCollectionsChanged();
    }

    private string ApplyEquippedStyle(ShopItem item)
    {
        var targetStyleId = string.IsNullOrWhiteSpace(item.TargetStyleId) ? item.Id : item.TargetStyleId.Trim();
        string message;
        switch (item.Type)
        {
            case ShopItemType.Theme:
            {
                _appearanceThemeId = targetStyleId;
                var theme = _appearanceService.GetById(targetStyleId);
                ApplyAppearanceTheme(theme);
                message = $"已装备皮肤「{theme.DisplayName}」。";
                break;
            }
            case ShopItemType.Hat:
            {
                _hatStyleId = targetStyleId;
                var hat = _appearanceService.GetHatStyleById(targetStyleId);
                ApplyHatStyle(hat);
                if (!_wearHat)
                {
                    _wearHat = true;
                    OnPropertyChanged(nameof(WearHat));
                    OnPropertyChanged(nameof(HatVisibility));
                }

                message = $"已装备帽子「{hat.DisplayName}」。";
                break;
            }
            case ShopItemType.Scarf:
            {
                _scarfStyleId = targetStyleId;
                var scarf = _appearanceService.GetScarfStyleById(targetStyleId);
                ApplyScarfStyle(scarf);
                if (!_wearScarf)
                {
                    _wearScarf = true;
                    OnPropertyChanged(nameof(WearScarf));
                    OnPropertyChanged(nameof(ScarfVisibility));
                }

                message = $"已装备围巾「{scarf.DisplayName}」。";
                break;
            }
            default:
                message = "装备完成。";
                break;
        }

        NotifyStoreCollectionsChanged();
        BubbleText = message;
        return message;
    }

    private ShopItem? ResolveFeedItem()
    {
        var defaultFood = _shopCatalogService.GetById(_shopCatalogService.DefaultFoodItemId);
        if (defaultFood is not null
            && _foodInventory.TryGetValue(defaultFood.Id, out var defaultCount)
            && defaultCount > 0)
        {
            return defaultFood;
        }

        foreach (var food in _shopCatalogService.GetByType(ShopItemType.Food))
        {
            if (_foodInventory.TryGetValue(food.Id, out var count) && count > 0)
            {
                return food;
            }
        }

        return null;
    }

    private IReadOnlyList<WardrobeItemRow> BuildWardrobeItems(ShopItemType type)
    {
        return _shopCatalogService
            .GetByType(type)
            .Where(IsOwnedAppearanceItem)
            .Select(item =>
            {
                var targetStyleId = string.IsNullOrWhiteSpace(item.TargetStyleId) ? item.Id : item.TargetStyleId!.Trim();
                return new WardrobeItemRow(
                    ItemId: item.Id,
                    DisplayName: item.DisplayName,
                    Type: item.Type,
                    TargetStyleId: targetStyleId,
                    PreviewImagePath: item.PreviewImagePath,
                    PreviewColor: ResolvePreviewColor(item),
                    IsOwned: true,
                    IsEquipped: IsAppearanceItemEquipped(item));
            })
            .ToList();
    }

    private IReadOnlyList<ShopItemRow> BuildShopItems()
    {
        return _shopCatalogService.Items
            .Select(item =>
            {
                var isOwned = item.Type != ShopItemType.Food && IsOwnedAppearanceItem(item);
                var inventoryCount = item.Type == ShopItemType.Food
                    ? (_foodInventory.TryGetValue(item.Id, out var count) ? count : 0)
                    : 0;
                return new ShopItemRow(
                    ItemId: item.Id,
                    Type: item.Type,
                    DisplayName: item.DisplayName,
                    Price: item.Price,
                    Description: item.Description,
                    HungerGain: item.HungerGain,
                    MoodGain: item.MoodGain,
                    PreviewImagePath: item.PreviewImagePath,
                    PreviewColor: ResolvePreviewColor(item),
                    IsOwned: isOwned,
                    InventoryCount: inventoryCount);
            })
            .ToList();
    }

    private IReadOnlyList<ShopItemRow> BuildShopItemsByType(ShopItemType type)
    {
        return BuildShopItems()
            .Where(x => x.Type == type)
            .ToList();
    }

    private bool IsOwnedAppearanceItem(ShopItem item)
    {
        return item.Type != ShopItemType.Food && _ownedItemIds.Contains(item.Id);
    }

    private MediaColor ResolvePreviewColor(ShopItem item)
    {
        var targetStyleId = string.IsNullOrWhiteSpace(item.TargetStyleId) ? item.Id : item.TargetStyleId.Trim();
        return item.Type switch
        {
            ShopItemType.Food => MediaColor.FromRgb(0xF5, 0x9E, 0x0B),
            ShopItemType.Theme => _appearanceService.GetById(targetStyleId).BodyLightColor,
            ShopItemType.Hat => _appearanceService.GetHatStyleById(targetStyleId).PrimaryColor,
            ShopItemType.Scarf => _appearanceService.GetScarfStyleById(targetStyleId).PrimaryColor,
            _ => MediaColor.FromRgb(0x94, 0xA3, 0xB8),
        };
    }

    private bool IsAppearanceItemEquipped(ShopItem item)
    {
        var targetStyleId = string.IsNullOrWhiteSpace(item.TargetStyleId) ? item.Id : item.TargetStyleId.Trim();
        return item.Type switch
        {
            ShopItemType.Theme => string.Equals(_appearanceThemeId, targetStyleId, StringComparison.OrdinalIgnoreCase),
            ShopItemType.Hat => _wearHat && string.Equals(_hatStyleId, targetStyleId, StringComparison.OrdinalIgnoreCase),
            ShopItemType.Scarf => _wearScarf && string.Equals(_scarfStyleId, targetStyleId, StringComparison.OrdinalIgnoreCase),
            _ => false,
        };
    }

    private ShopItem? GetNextOwnedAppearanceItem(ShopItemType type, string currentStyleId)
    {
        var ownedItems = _shopCatalogService
            .GetByType(type)
            .Where(IsOwnedAppearanceItem)
            .ToList();
        if (ownedItems.Count == 0)
        {
            return null;
        }

        var currentIndex = ownedItems.FindIndex(x =>
        {
            var target = string.IsNullOrWhiteSpace(x.TargetStyleId) ? x.Id : x.TargetStyleId!.Trim();
            return string.Equals(target, currentStyleId, StringComparison.OrdinalIgnoreCase);
        });

        if (currentIndex < 0)
        {
            return ownedItems[0];
        }

        return ownedItems[(currentIndex + 1) % ownedItems.Count];
    }

    private void NotifyStoreCollectionsChanged()
    {
        OnPropertyChanged(nameof(TotalFoodCount));
        OnPropertyChanged(nameof(PetStatsText));
        OnPropertyChanged(nameof(OutfitSummaryText));
        OnPropertyChanged(nameof(ThemeWardrobeItems));
        OnPropertyChanged(nameof(ClothingWardrobeItems));
        OnPropertyChanged(nameof(HatWardrobeItems));
        OnPropertyChanged(nameof(ScarfWardrobeItems));
        OnPropertyChanged(nameof(ShopItems));
        OnPropertyChanged(nameof(FoodShopItems));
        OnPropertyChanged(nameof(ClothingShopItems));
        OnPropertyChanged(nameof(HatShopItems));
        OnPropertyChanged(nameof(ScarfShopItems));
    }

    private string ResolveThemeDisplayName(string themeId)
    {
        return _appearanceService.GetById(themeId).DisplayName;
    }

    private string ResolveHatDisplayName(string hatStyleId, bool wearHat)
    {
        if (!wearHat)
        {
            return "未佩戴";
        }

        return _appearanceService.GetHatStyleById(hatStyleId).DisplayName;
    }

    private string ResolveScarfDisplayName(string scarfStyleId, bool wearScarf)
    {
        if (!wearScarf)
        {
            return "未佩戴";
        }

        return _appearanceService.GetScarfStyleById(scarfStyleId).DisplayName;
    }

    private static PetProfile NormalizeProfile(PetProfile profile)
    {
        var equippedThemeId = NormalizeId(
            string.IsNullOrWhiteSpace(profile.EquippedThemeId) ? profile.AppearanceThemeId : profile.EquippedThemeId,
            "golden");
        var equippedHatStyleId = NormalizeId(
            string.IsNullOrWhiteSpace(profile.EquippedHatStyleId) ? profile.HatStyleId : profile.EquippedHatStyleId,
            "classic");
        var equippedScarfStyleId = NormalizeId(
            string.IsNullOrWhiteSpace(profile.EquippedScarfStyleId) ? profile.ScarfStyleId : profile.EquippedScarfStyleId,
            "classic");

        var foodInventory = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (profile.FoodInventory is not null)
        {
            foreach (var (itemId, count) in profile.FoodInventory)
            {
                if (!string.IsNullOrWhiteSpace(itemId) && count > 0)
                {
                    foodInventory[itemId.Trim()] = count;
                }
            }
        }

        var ownedItemIds = (profile.OwnedItemIds ?? [])
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return profile with
        {
            Hunger = Math.Clamp(profile.Hunger, 0, 100),
            Mood = Math.Clamp(profile.Mood, 0, 100),
            Energy = Math.Clamp(profile.Energy, 0, 100),
            Coins = Math.Max(0, profile.Coins),
            PetName = string.IsNullOrWhiteSpace(profile.PetName) ? PetDefaults.DefaultPetName : profile.PetName.Trim(),
            AppearanceThemeId = equippedThemeId,
            HatStyleId = equippedHatStyleId,
            ScarfStyleId = equippedScarfStyleId,
            FoodInventory = foodInventory,
            OwnedItemIds = ownedItemIds,
            EquippedThemeId = equippedThemeId,
            EquippedHatStyleId = equippedHatStyleId,
            EquippedScarfStyleId = equippedScarfStyleId,
            CustomAvatarImagePath = string.IsNullOrWhiteSpace(profile.CustomAvatarImagePath) ? string.Empty : profile.CustomAvatarImagePath.Trim(),
        };
    }

    private static string NormalizeId(string? value, string fallback)
    {
        return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
    }

    private void NotifyPetStateDisplayChanged()
    {
        OnPropertyChanged(nameof(PetStatsText));
        OnPropertyChanged(nameof(WorkButtonText));
    }

    private void RaiseProfileChanged()
    {
        ProfileChanged?.Invoke(this, new PetProfile(
            CurrentPersona,
            Hunger,
            Mood,
            Energy,
            Coins,
            DateTimeOffset.UtcNow,
            PetName,
            _appearanceThemeId,
            _wearHat,
            _wearScarf,
            _hatStyleId,
            _scarfStyleId,
            new Dictionary<string, int>(_foodInventory, StringComparer.OrdinalIgnoreCase),
            _ownedItemIds.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList(),
            _appearanceThemeId,
            _hatStyleId,
            _scarfStyleId,
            _customAvatarImagePath ?? string.Empty));
    }

    private void ApplyAppearanceTheme(PetAppearanceTheme theme)
    {
        _bodyLightColor = theme.BodyLightColor;
        _bodyDarkColor = theme.BodyDarkColor;
        _earColor = theme.EarColor;
        _earInnerColor = theme.EarInnerColor;
        _blushColor = theme.BlushColor;
        _avatarImagePath = theme.AvatarImagePath;
        OnPropertyChanged(nameof(AppearanceThemeId));
        OnPropertyChanged(nameof(BodyLightColor));
        OnPropertyChanged(nameof(BodyDarkColor));
        OnPropertyChanged(nameof(EarColor));
        OnPropertyChanged(nameof(EarInnerColor));
        OnPropertyChanged(nameof(BlushColor));
        OnPropertyChanged(nameof(AvatarImagePath));
        OnPropertyChanged(nameof(AvatarImageVisibility));
        OnPropertyChanged(nameof(VectorPetVisibility));
    }

    private void ApplyHatStyle(PetWearableStyle style)
    {
        _hatPrimaryColor = style.PrimaryColor;
        _hatSecondaryColor = style.SecondaryColor;
        _hatAccentColor = style.AccentColor;
        OnPropertyChanged(nameof(HatStyleId));
        OnPropertyChanged(nameof(HatPrimaryColor));
        OnPropertyChanged(nameof(HatSecondaryColor));
        OnPropertyChanged(nameof(HatAccentColor));
    }

    private void ApplyScarfStyle(PetWearableStyle style)
    {
        _scarfPrimaryColor = style.PrimaryColor;
        _scarfSecondaryColor = style.SecondaryColor;
        OnPropertyChanged(nameof(ScarfStyleId));
        OnPropertyChanged(nameof(ScarfPrimaryColor));
        OnPropertyChanged(nameof(ScarfSecondaryColor));
    }

    private string AssistantLine(string text)
    {
        return $"{PetDisplayName}：{text}";
    }

    private static string UserLine(string text)
    {
        return $"你：{text}";
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}


