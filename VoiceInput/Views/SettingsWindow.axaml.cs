using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using VoiceInput.Utils;

namespace VoiceInput.Views;

public partial class SettingsWindow : Window
{
    private readonly TextBox _appIdTextBox;
    private readonly TextBox _apiSecretTextBox;
    private readonly TextBox _apiKeyTextBox;
    private readonly Action<AppConfig>? _onSaved;

    public SettingsWindow(AppConfig initialConfig, Action<AppConfig>? onSaved)
    {
        _onSaved = onSaved;
        InitializeComponent();

        _appIdTextBox = this.FindControl<TextBox>("AppIdTextBox")
                        ?? throw new InvalidOperationException("找不到控件: AppIdTextBox");
        _apiSecretTextBox = this.FindControl<TextBox>("ApiSecretTextBox")
                            ?? throw new InvalidOperationException("找不到控件: ApiSecretTextBox");
        _apiKeyTextBox = this.FindControl<TextBox>("ApiKeyTextBox")
                         ?? throw new InvalidOperationException("找不到控件: ApiKeyTextBox");

        _appIdTextBox.Text = initialConfig.AppId ?? string.Empty;
        _apiSecretTextBox.Text = initialConfig.ApiSecret ?? string.Empty;
        _apiKeyTextBox.Text = initialConfig.ApiKey ?? string.Empty;
    }

    private void Confirm_Click(object? sender, RoutedEventArgs e)
    {
        var config = new AppConfig
        {
            AppId = _appIdTextBox.Text?.Trim() ?? string.Empty,
            ApiSecret = _apiSecretTextBox.Text?.Trim() ?? string.Empty,
            ApiKey = _apiKeyTextBox.Text?.Trim() ?? string.Empty
        };

        if (ConfigManager.SaveConfig(config))
        {
            _onSaved?.Invoke(config);
        }

        Close();
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}