using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Serilog;

namespace VoiceInput.Views;

public partial class TrayMenuWindow : Window
{
    private readonly Border _mainBorder;
    private int _animationToken;

    public TrayMenuWindow()
    {
        InitializeComponent();

        _mainBorder = this.FindControl<Border>("MainBorder")
                      ?? throw new InvalidOperationException("找不到控件: MainBorder");

        Deactivated += (s, e) => { _ = HideWithAnimation(); };
    }

    public static TrayMenuWindow CreateWarmedUp()
    {
        var window = new TrayMenuWindow
        {
            ShowActivated = false,
            Position = new PixelPoint(-32000, -32000)
        };

        window.Show();
        window.Hide();
        return window;
    }

    public void ShowWithAnimation(int x, int y)
    {
        _animationToken += 1;

        _mainBorder.Opacity = 0;
        _mainBorder.Margin = new Thickness(0, 10, 0, 0);

        Position = new PixelPoint(x, y);
        Topmost = false;
        Topmost = true;
        Show();
        Activate();

        _mainBorder.Opacity = 1;
        _mainBorder.Margin = new Thickness(0);
    }

    private async Task HideWithAnimation()
    {
        _animationToken += 1;
        var currentToken = _animationToken;

        _mainBorder.Opacity = 0;
        _mainBorder.Margin = new Thickness(0, 10, 0, 0);

        await Task.Delay(100);

        if (_animationToken == currentToken) Hide();
    }

    private async void Settings_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            await HideWithAnimation();
            (Application.Current as App)?.OpenSettingsWindow();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "打开设置窗口时发生异常");
        }
    }

    private async void Exit_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            await HideWithAnimation();
            (Application.Current as App)?.ExitApplication();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "退出时发生异常");
        }
    }
}
