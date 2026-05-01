using System.Globalization;
using System.Windows;
using PetPilot.App.Agent;
using PetPilot.App.AI;
using PetPilot.App.Settings;

namespace PetPilot.App;

public partial class SettingsWindow : Window
{
    private readonly Action<string, AiChatSettings> _onSave;
    private readonly Func<AiChatSettings, CancellationToken, Task<AiConnectionTestResult>> _onTestConnection;
    private AiChatSettings _originalSettings = new();

    public SettingsWindow(
        string petName,
        AiChatSettings settings,
        Action<string, AiChatSettings> onSave,
        Func<AiChatSettings, CancellationToken, Task<AiConnectionTestResult>> onTestConnection)
    {
        _onSave = onSave;
        _onTestConnection = onTestConnection;

        InitializeComponent();
        BindSettings(petName, settings.Normalize());
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        var settings = BuildSettings();
        _onSave(PetNameBox.Text, settings);
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private async void OnTestConnectionClick(object sender, RoutedEventArgs e)
    {
        var settings = BuildSettings();

        TestConnectionButton.IsEnabled = false;
        ConnectionStatusText.Text = "测试中...";

        try
        {
            var result = await _onTestConnection(settings, CancellationToken.None);
            ConnectionStatusText.Text = result.IsSuccess
                ? "连接测试成功：" + result.Message
                : "连接测试失败：" + result.Message;
        }
        catch (Exception ex)
        {
            ConnectionStatusText.Text = "连接测试异常：" + ex.Message;
        }
        finally
        {
            TestConnectionButton.IsEnabled = true;
        }
    }

    private void BindSettings(string petName, AiChatSettings settings)
    {
        _originalSettings = settings;
        PetNameBox.Text = string.IsNullOrWhiteSpace(petName) ? PetDefaults.DefaultPetName : petName.Trim();
        LocaleComboBox.SelectedIndex = settings.Locale.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? 1 : 0;

        EnableAiCheckBox.IsChecked = settings.Enabled;
        DebugModeCheckBox.IsChecked = settings.DebugMode;
        AgentRuntimeComboBox.SelectedIndex = settings.AgentRuntime == AgentRuntimeType.CSharp ? 1 : 0;
        BackendComboBox.SelectedIndex = settings.Backend switch
        {
            AiBackendType.PythonService => 0,
            AiBackendType.OpenAiCompatible => 1,
            AiBackendType.CodexCli => 2,
            AiBackendType.CustomCommand => 3,
            _ => 0,
        };

        PythonServiceUrlBox.Text = settings.PythonServiceUrl;
        PythonServiceTokenBox.Password = settings.PythonServiceToken;

        BaseUrlBox.Text = settings.BaseUrl;
        ApiKeyBox.Password = settings.ApiKey;
        ModelBox.Text = settings.Model;
        TemperatureBox.Text = settings.Temperature.ToString("0.0", CultureInfo.InvariantCulture);

        CodexCommandTemplateBox.Text = settings.CodexCommandTemplate;
        CodexHttpOnlyCheckBox.IsChecked = settings.CodexHttpOnly;
        CodexDisablePluginsCheckBox.IsChecked = settings.CodexDisablePlugins;
        CodexPermissionComboBox.SelectedIndex = settings.CodexPermission switch
        {
            CodexPermissionLevel.ReadOnly => 0,
            CodexPermissionLevel.WorkspaceWrite => 1,
            CodexPermissionLevel.DangerFullAccess => 2,
            _ => 1,
        };
        CustomCommandTemplateBox.Text = settings.CustomCommandTemplate;
        CommandTimeoutBox.Text = settings.CommandTimeoutSeconds.ToString(CultureInfo.InvariantCulture);

        SystemPromptBox.Text = settings.SystemPrompt;
        ConnectionStatusText.Text = "尚未测试。";
    }

    private AiChatSettings BuildSettings()
    {
        var temperature = 0.7;
        if (!double.TryParse(TemperatureBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out temperature))
        {
            temperature = 0.7;
        }

        var timeoutSeconds = 45;
        if (!int.TryParse(CommandTimeoutBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out timeoutSeconds))
        {
            timeoutSeconds = 45;
        }

        var backend = BackendComboBox.SelectedIndex switch
        {
            1 => AiBackendType.OpenAiCompatible,
            2 => AiBackendType.CodexCli,
            3 => AiBackendType.CustomCommand,
            _ => AiBackendType.PythonService,
        };
        var runtime = AgentRuntimeComboBox.SelectedIndex == 1 ? AgentRuntimeType.CSharp : AgentRuntimeType.Python;
        var locale = LocaleComboBox.SelectedIndex == 1 ? "en-US" : "zh-CN";

        var codexPermission = CodexPermissionComboBox.SelectedIndex switch
        {
            0 => CodexPermissionLevel.ReadOnly,
            2 => CodexPermissionLevel.DangerFullAccess,
            _ => CodexPermissionLevel.WorkspaceWrite,
        };

        return new AiChatSettings(
            Enabled: EnableAiCheckBox.IsChecked == true,
            DebugMode: DebugModeCheckBox.IsChecked == true,
            Locale: locale,
            AgentRuntime: runtime,
            Backend: backend,
            PythonServiceUrl: PythonServiceUrlBox.Text,
            PythonServiceToken: PythonServiceTokenBox.Password,
            PythonAutoStartEnabled: _originalSettings.PythonAutoStartEnabled,
            PythonServiceConfigPath: _originalSettings.PythonServiceConfigPath,
            BaseUrl: BaseUrlBox.Text,
            ApiKey: ApiKeyBox.Password,
            Model: ModelBox.Text,
            SystemPrompt: SystemPromptBox.Text,
            Temperature: temperature,
            CodexCommandTemplate: CodexCommandTemplateBox.Text,
            CodexHttpOnly: CodexHttpOnlyCheckBox.IsChecked != false,
            CodexDisablePlugins: CodexDisablePluginsCheckBox.IsChecked != false,
            CodexPermission: codexPermission,
            CustomCommandTemplate: CustomCommandTemplateBox.Text,
            CommandTimeoutSeconds: timeoutSeconds,
            TraceEnabled: _originalSettings.TraceEnabled,
            TracePath: _originalSettings.TracePath,
            TraceRotateMb: _originalSettings.TraceRotateMb,
            TraceLevel: _originalSettings.TraceLevel,
            PluginsEnabled: _originalSettings.PluginsEnabled,
            PluginsSources: _originalSettings.PluginsSources,
            PluginsDevModeAllowAll: _originalSettings.PluginsDevModeAllowAll,
            ClientId: _originalSettings.ClientId,
            ChatHistoryDbPath: _originalSettings.ChatHistoryDbPath).Normalize();
    }
}
