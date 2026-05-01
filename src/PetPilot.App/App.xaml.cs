using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Forms;
using PetPilot.App.Agent;
using PetPilot.App.AI;
using PetPilot.App.Application.Commands;
using PetPilot.App.Application.Tracing;
using PetPilot.App.Capabilities;
using PetPilot.App.Dialogue;
using PetPilot.App.Localization;
using PetPilot.App.Plugins;
using PetPilot.App.Profile;
using PetPilot.App.Settings;
using PetPilot.App.ViewModels;
using PetPilot.Application.Monitoring;
using PetPilot.Application.Processes;
using PetPilot.Application.Settings;
using PetPilot.Application.ChatHistory;
using PetPilot.Infrastructure.Monitoring;
using PetPilot.Infrastructure.Processes;
using PetPilot.Infrastructure.Settings;
using PetPilot.Infrastructure.ChatHistory;

namespace PetPilot.App;

public partial class App : System.Windows.Application
{
    private readonly Dictionary<PetPersona, ToolStripMenuItem> _personaItems = new();

    private NotifyIcon? _notifyIcon;
    private ToolStripMenuItem? _pluginMenuItem;
    private MainWindow? _mainWindow;
    private MainWindowViewModel? _viewModel;
    private JsonPetProfileStore? _profileStore;
    private JsonAiChatSettingsStore? _aiChatSettingsStore;
    private SettingsWindow? _settingsWindow;
    private AiConnectionTester? _aiConnectionTester;
    private IPluginHost? _pluginHost;
    private PythonServiceSupervisor? _pythonServiceSupervisor;
    private readonly SemaphoreSlim _pythonSupervisorGate = new(1, 1);
    private volatile bool _isShuttingDown;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            var metricsReader = new WindowsSystemMetricsReader();
            var thresholdsStore = new JsonMonitorThresholdsStore();
            var persistedThresholds = thresholdsStore.LoadAsync().AsTask().GetAwaiter().GetResult();

            _profileStore = new JsonPetProfileStore();
            var profile = _profileStore.LoadAsync().AsTask().GetAwaiter().GetResult();
            _aiChatSettingsStore = new JsonAiChatSettingsStore();
            var aiChatSettings = _aiChatSettingsStore.LoadAsync().AsTask().GetAwaiter().GetResult();
            var normalizedSettings = aiChatSettings.Normalize();
            var settingsChanged = false;
            if (string.IsNullOrWhiteSpace(normalizedSettings.ClientId))
            {
                normalizedSettings = normalizedSettings with { ClientId = $"client_{Guid.NewGuid():N}" };
                settingsChanged = true;
            }
            if (settingsChanged && _aiChatSettingsStore is not null)
            {
                _aiChatSettingsStore.SaveAsync(normalizedSettings).AsTask().GetAwaiter().GetResult();
            }

            IMonitorThresholdsProvider thresholdsProvider = new InMemoryMonitorThresholdsProvider(persistedThresholds);
            ISystemStatusService statusService = new SystemStatusService(metricsReader, thresholdsProvider);
            IProcessInspectorService processInspectorService = new WindowsProcessInspectorService();
            IChatHistoryStore chatHistoryStore = new SqliteChatHistoryStore(normalizedSettings.ChatHistoryDbPath);
            ITraceSink traceSink = new JsonlTraceSink(
                baseDirectory: string.IsNullOrWhiteSpace(normalizedSettings.TracePath) ? null : normalizedSettings.TracePath,
                rotateMb: normalizedSettings.TraceRotateMb,
                enabled: normalizedSettings.TraceEnabled);
            ITraceContextAccessor traceContextAccessor = new TraceContextAccessor();
            ICommandBus commandBus = new InMemoryCommandBus(traceSink, traceContextAccessor);
            ILocalizer localizer = new DictionaryLocalizer(normalizedSettings.Locale);

            var commandLineAiChatService = new CommandLineAiChatService();
            IAiChatService aiChatService = new HybridAiChatService(
                new OpenAiCompatibleChatService(),
                commandLineAiChatService);
            _aiConnectionTester = new AiConnectionTester(aiChatService, commandLineAiChatService);

            var pythonRuntime = new PythonAgentRuntime();
            var csharpRuntime = new CSharpAgentRuntime(aiChatService);
            IChatService chatService = new DefaultChatService(settings =>
                settings.Normalize().AgentRuntime == AgentRuntimeType.CSharp
                    ? csharpRuntime
                    : pythonRuntime);

            ISystemMonitorService systemMonitorService = new DefaultSystemMonitorService(statusService);
            IProcessSecurityService processSecurityService = new DefaultProcessSecurityService(processInspectorService);
            ConfigurePythonSupervisorInBackground(normalizedSettings);

            _viewModel = new MainWindowViewModel(
                statusService,
                processInspectorService,
                thresholdsProvider,
                thresholdsStore,
                aiChatService,
                normalizedSettings,
                profile,
                chatHistoryStore,
                normalizedSettings.ClientId,
                commandBus: commandBus,
                traceSink: traceSink,
                traceContextAccessor: traceContextAccessor,
                chatService: chatService,
                systemMonitorService: systemMonitorService,
                processSecurityService: processSecurityService,
                localizer: localizer);

            _pluginHost = new PluginHost(
                new InMemoryPluginCapabilityRegistry(),
                traceSink,
                enabled: normalizedSettings.PluginsEnabled);

            _viewModel.PersonaChanged += OnPersonaChanged;
            _viewModel.ProfileChanged += OnProfileChanged;
            _viewModel.SummonRequested += OnSummonRequested;

            _mainWindow = new MainWindow { DataContext = _viewModel };
            _mainWindow.Show();
            _mainWindow.WindowState = WindowState.Normal;
            _mainWindow.Activate();

            InitializeTrayIcon();

            _ = Dispatcher.BeginInvoke(() =>
            {
                ShowWindow();
            });

            _ = InitializePluginsAsync();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                ex.ToString(),
                "PetPilot Startup Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _isShuttingDown = true;
        if (_viewModel is not null)
        {
            _viewModel.PersonaChanged -= OnPersonaChanged;
            _viewModel.ProfileChanged -= OnProfileChanged;
            _viewModel.SummonRequested -= OnSummonRequested;
            _viewModel.Dispose();
        }

        _notifyIcon?.Dispose();
        _settingsWindow?.Close();
        if (_pluginHost is not null)
        {
            _pluginHost.DisposeAsync().AsTask().GetAwaiter().GetResult();
            _pluginHost = null;
        }

        if (_pythonServiceSupervisor is not null)
        {
            _pythonSupervisorGate.Wait();
            try
            {
                _pythonServiceSupervisor.DisposeAsync().AsTask().GetAwaiter().GetResult();
                _pythonServiceSupervisor = null;
            }
            finally
            {
                _pythonSupervisorGate.Release();
            }
        }
        _pythonSupervisorGate.Dispose();
        base.OnExit(e);
    }

    private void InitializeTrayIcon()
    {
        var menu = new ContextMenuStrip();

        var summonItem = new ToolStripMenuItem("叫宠物过来", null, (_, _) => SummonPetToCursor());
        var chatItem = new ToolStripMenuItem("和我聊天", null, (_, _) => OpenChatFromTray());
        var settingsItem = new ToolStripMenuItem("设置", null, (_, _) => OpenSettings());
        var toggleItem = new ToolStripMenuItem("显示/隐藏桌宠", null, (_, _) => ToggleWindowVisibility());
        var refreshItem = new ToolStripMenuItem("刷新进程", null, (_, _) => RefreshProcessesFromTray());
        var personaMenu = CreatePersonaMenu();
        _pluginMenuItem = CreatePluginMenu();
        var exitItem = new ToolStripMenuItem("退出", null, (_, _) => ExitFromTray());

        menu.Items.Add(summonItem);
        menu.Items.Add(chatItem);
        menu.Items.Add(settingsItem);
        menu.Items.Add(toggleItem);
        menu.Items.Add(refreshItem);
        menu.Items.Add(personaMenu);
        menu.Items.Add(_pluginMenuItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Text = "PetPilot 桌面助手",
            Icon = SystemIcons.Information,
            Visible = true,
            ContextMenuStrip = menu,
        };

        _notifyIcon.BalloonTipTitle = "PetPilot 已启动";
        _notifyIcon.BalloonTipText = "如果没看到窗口，请双击托盘图标恢复。";
        _notifyIcon.ShowBalloonTip(1800);

        _notifyIcon.DoubleClick += (_, _) => ShowWindow();
        UpdatePersonaCheckedState();
    }

    private ToolStripMenuItem CreatePersonaMenu()
    {
        var personaMenu = new ToolStripMenuItem("性格模式");

        AddPersonaItem(personaMenu, PetPersona.Healing, "治愈");
        AddPersonaItem(personaMenu, PetPersona.Energetic, "元气");
        AddPersonaItem(personaMenu, PetPersona.Professional, "专业");
        AddPersonaItem(personaMenu, PetPersona.Playful, "俏皮");

        return personaMenu;
    }

    private ToolStripMenuItem CreatePluginMenu()
    {
        var pluginMenu = new ToolStripMenuItem("插件");
        PopulatePluginMenuItems(pluginMenu);
        return pluginMenu;
    }

    private void PopulatePluginMenuItems(ToolStripMenuItem pluginMenu)
    {
        pluginMenu.DropDownItems.Clear();

        if (_pluginHost is null || _pluginHost.Plugins.Count == 0)
        {
            pluginMenu.DropDownItems.Add(new ToolStripMenuItem("暂无插件") { Enabled = false });
            return;
        }

        foreach (var plugin in _pluginHost.Plugins)
        {
            var capabilities = plugin.Capabilities.Count == 0
                ? "无能力声明"
                : string.Join(", ", plugin.Capabilities);
            var item = new ToolStripMenuItem($"{plugin.Name} ({plugin.Version})")
            {
                ToolTipText = capabilities,
                Enabled = false,
            };
            pluginMenu.DropDownItems.Add(item);
        }
    }

    private void RefreshPluginMenu()
    {
        if (_pluginMenuItem is null)
        {
            return;
        }

        PopulatePluginMenuItems(_pluginMenuItem);
    }

    private void AddPersonaItem(ToolStripMenuItem parent, PetPersona persona, string label)
    {
        var item = new ToolStripMenuItem(label)
        {
            CheckOnClick = false,
        };

        item.Click += (_, _) => SetPersonaFromTray(persona);
        parent.DropDownItems.Add(item);
        _personaItems[persona] = item;
    }

    private void SummonPetToCursor()
    {
        Dispatcher.Invoke(() =>
        {
            if (_mainWindow is null)
            {
                return;
            }

            var cursor = Cursor.Position;
            _mainWindow.SummonNearScreenPoint(cursor);
            ShowWindow();
        });
    }

    private void OpenChatFromTray()
    {
        Dispatcher.Invoke(() =>
        {
            ShowWindow();
            _mainWindow?.OpenChatPanel();
        });
    }

    private void OpenSettings()
    {
        Dispatcher.Invoke(() =>
        {
            if (_viewModel is null)
            {
                return;
            }

            if (_settingsWindow is not null)
            {
                _settingsWindow.Activate();
                return;
            }

            _settingsWindow = new SettingsWindow(
                _viewModel.PetName,
                _viewModel.CurrentAiChatSettings,
                OnAiSettingsSaved,
                OnAiConnectionTestAsync);
            _settingsWindow.Owner = _mainWindow;
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
            _settingsWindow.Activate();
        });
    }

    public void OpenSettingsWindow()
    {
        OpenSettings();
    }

    private void RefreshProcessesFromTray()
    {
        _ = Dispatcher.InvokeAsync(async () =>
        {
            if (_viewModel is not null)
            {
                await _viewModel.RefreshProcessesAsync();
            }
        });
    }

    private void SetPersonaFromTray(PetPersona persona)
    {
        Dispatcher.Invoke(() =>
        {
            _viewModel?.SetPersona(persona);
            UpdatePersonaCheckedState();
        });
    }

    private void OnPersonaChanged(object? sender, PetPersona persona)
    {
        UpdatePersonaCheckedState();
    }

    private void OnProfileChanged(object? sender, PetProfile profile)
    {
        if (_profileStore is null)
        {
            return;
        }

        _ = _profileStore.SaveAsync(profile);
    }

    private void OnSummonRequested(object? sender, EventArgs e)
    {
        SummonPetToCursor();
    }

    private void OnAiSettingsSaved(string petName, AiChatSettings settings)
    {
        if (_viewModel is null)
        {
            return;
        }

        _viewModel.UpdatePetName(petName);

        var normalized = settings.Normalize();
        if (string.IsNullOrWhiteSpace(normalized.ClientId))
        {
            normalized = normalized with { ClientId = $"client_{Guid.NewGuid():N}" };
        }
        _viewModel.UpdateAiChatSettings(normalized);

        if (_aiChatSettingsStore is not null)
        {
            _ = _aiChatSettingsStore.SaveAsync(normalized);
        }

        ConfigurePythonSupervisorInBackground(normalized);
    }

    private async Task<AiConnectionTestResult> OnAiConnectionTestAsync(AiChatSettings settings, CancellationToken cancellationToken)
    {
        if (_aiConnectionTester is null)
        {
            return new AiConnectionTestResult(false, "连接测试服务未初始化。");
        }

        return await _aiConnectionTester.TestAsync(settings, cancellationToken);
    }

    private void UpdatePersonaCheckedState()
    {
        if (_viewModel is null)
        {
            return;
        }

        foreach (var (persona, item) in _personaItems)
        {
            item.Checked = persona == _viewModel.CurrentPersona;
        }
    }

    private void ToggleWindowVisibility()
    {
        if (_mainWindow is null)
        {
            return;
        }

        if (_mainWindow.IsVisible)
        {
            _mainWindow.Hide();
            return;
        }

        ShowWindow();
    }

    private void ShowWindow()
    {
        if (_mainWindow is null)
        {
            return;
        }

        if (!_mainWindow.IsVisible)
        {
            _mainWindow.Show();
        }

        _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
    }

    private void ExitFromTray()
    {
        _isShuttingDown = true;
        if (_mainWindow is not null)
        {
            _mainWindow.AllowClose();
            _mainWindow.Close();
        }

        Shutdown();
    }

    private async Task InitializePluginsAsync()
    {
        if (_pluginHost is null)
        {
            return;
        }

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            await _pluginHost.InitializeAsync(cts.Token);
            await Dispatcher.InvokeAsync(RefreshPluginMenu);
        }
        catch
        {
            // Plugin startup should never block or crash the main UI startup path.
        }
    }
    private void ConfigurePythonSupervisorInBackground(AiChatSettings settings)
    {
        if (_isShuttingDown)
        {
            return;
        }

        var normalized = settings.Normalize();
        _ = Task.Run(async () =>
        {
            var entered = false;
            try
            {
                await _pythonSupervisorGate.WaitAsync().ConfigureAwait(false);
                entered = true;

                if (_isShuttingDown)
                {
                    if (_pythonServiceSupervisor is not null)
                    {
                        await _pythonServiceSupervisor.DisposeAsync().ConfigureAwait(false);
                        _pythonServiceSupervisor = null;
                    }

                    return;
                }

                if (_pythonServiceSupervisor is not null)
                {
                    await _pythonServiceSupervisor.DisposeAsync().ConfigureAwait(false);
                    _pythonServiceSupervisor = null;
                }

                if (!normalized.PythonAutoStartEnabled)
                {
                    LogStartup($"Python supervisor disabled. url={normalized.PythonServiceUrl}");
                    return;
                }

                _pythonServiceSupervisor = new PythonServiceSupervisor(normalized);
                await _pythonServiceSupervisor.EnsureRunningAsync(CancellationToken.None).ConfigureAwait(false);
                LogStartup($"Python supervisor ensured. url={normalized.PythonServiceUrl}");
            }
            catch (Exception ex)
            {
                LogStartup("Python supervisor start failed.", ex);
            }
            finally
            {
                if (entered)
                {
                    _pythonSupervisorGate.Release();
                }
            }
        });
    }

    private static void LogStartup(string message, Exception? ex = null)
    {
        try
        {
            var logDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "PetPilot",
                "logs");
            Directory.CreateDirectory(logDir);
            var logPath = Path.Combine(logDir, "app-startup.log");
            var line = ex is null
                ? $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}"
                : $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message} {ex}";
            File.AppendAllText(logPath, line + Environment.NewLine);
        }
        catch
        {
            // Logging should never fail startup.
        }
    }
}

