using System.Windows;
using System.Windows.Input;
using GeminiDesktopPet.Models;
using GeminiDesktopPet.Services;

namespace GeminiDesktopPet;

public partial class AssistantPopupWindow : Window
{
    private readonly PetConfig _config;
    private readonly Action<string, bool> _onPetSpeak;

    public AssistantPopupWindow(PetConfig config, Action<string, bool> onPetSpeak, bool openSettings = false)
    {
        InitializeComponent();
        _config = config;
        _onPetSpeak = onPetSpeak;

        ApiKeyBox.Password = _config.GeminiApiKey;
        ModelBox.Text = _config.GeminiModel;
        AntigravityPathBox.Text = _config.AntigravityPath;
        GeminiUrlBox.Text = _config.GeminiAppUrl;
        SettingsExpander.IsExpanded = openSettings;

        UpdateHint();
        Loaded += (_, _) => PromptBox.Focus();
    }

    private void UpdateHint()
    {
        HintText.Text = string.IsNullOrWhiteSpace(_config.GeminiApiKey)
            ? "提示：未配 API Key 时，发送会自动复制问题并打开 Gemini~"
            : $"已配置 API Key（模型：{_config.GeminiModel}），直接发消息即可在气泡回复！";
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void BtnAntigravity_Click(object sender, RoutedEventArgs e)
    {
        var (_, msg) = AppBridgeService.FocusOrLaunchAntigravity(_config);
        _onPetSpeak(msg, true);
        Close();
    }

    private void BtnGemini_Click(object sender, RoutedEventArgs e)
    {
        var (_, msg) = AppBridgeService.OpenGemini(_config);
        _onPetSpeak(msg, true);
        Close();
    }

    private void PromptBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _ = SendPromptAsync();
        }
        else if (e.Key == Key.Escape)
        {
            Close();
        }
    }

    private void BtnSend_Click(object sender, RoutedEventArgs e)
    {
        _ = SendPromptAsync();
    }

    private async Task SendPromptAsync()
    {
        string text = PromptBox.Text.Trim();
        if (string.IsNullOrEmpty(text)) return;

        if (string.IsNullOrWhiteSpace(_config.GeminiApiKey))
        {
            var (_, msg) = AppBridgeService.OpenGemini(_config, text);
            _onPetSpeak(msg, true);
            Close();
            return;
        }

        BtnSend.IsEnabled = false;
        PromptBox.IsEnabled = false;
        _onPetSpeak("嗯嗯，让 Gemini 娘想想……✦", false);

        var (ok, reply) = await GeminiChatService.AskAsync(_config, text);
        _onPetSpeak(reply, ok);

        PromptBox.Text = string.Empty;
        BtnSend.IsEnabled = true;
        PromptBox.IsEnabled = true;
        Close();
    }

    private void BtnSaveSettings_Click(object sender, RoutedEventArgs e)
    {
        _config.GeminiApiKey = ApiKeyBox.Password.Trim();
        _config.GeminiModel = string.IsNullOrWhiteSpace(ModelBox.Text) ? "gemini-2.5-flash" : ModelBox.Text.Trim();
        _config.AntigravityPath = AntigravityPathBox.Text.Trim();
        _config.GeminiAppUrl = string.IsNullOrWhiteSpace(GeminiUrlBox.Text) ? "https://gemini.google.com/app" : GeminiUrlBox.Text.Trim();
        _config.Save();

        UpdateHint();
        _onPetSpeak("设置保存好啦！随时听候差遣~", true);
        SettingsExpander.IsExpanded = false;
    }
}
