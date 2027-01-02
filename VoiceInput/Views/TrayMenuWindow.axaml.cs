using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform;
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

    public void ShowAt(int cursorX, int cursorY)
    {
        // 获取光标所在屏幕（若未匹配到则回退至主屏幕或首个可用屏幕）
        Screen? screen = null;
        if (cursorX >= 0 && cursorY >= 0)
        {
            screen = Screens.ScreenFromPoint(new PixelPoint(cursorX, cursorY));
        }

        screen ??= Screens.Primary ?? (Screens.All.Count > 0 ? Screens.All[0] : null);

        if (screen == null)
        {
            // 极端兜底
            ShowWithAnimation(Math.Max(0, cursorX - 100), Math.Max(0, cursorY - 95));
            return;
        }

        var workArea = screen.WorkingArea;
        var scale = screen.Scaling;

        // 如果坐标无效（例如键盘唤起或未获取到光标位置），默认定位到工作区右下角
        if (cursorX < 0 || cursorY < 0)
        {
            cursorX = workArea.Right - (int)Math.Round(40 * scale);
            cursorY = workArea.Bottom;
        }

        // 测量窗口在稳定状态下的真实逻辑尺寸（DIP）
        var sizeDips = GetStableContentSizeDips();
        var outerBorder = Content as Border;
        var paddingDips = outerBorder?.Padding ?? new Thickness(12);

        var cardWidthDips = Math.Max(0, sizeDips.Width - paddingDips.Left - paddingDips.Right);
        var cardHeightDips = Math.Max(0, sizeDips.Height - paddingDips.Top - paddingDips.Bottom);

        // 将 DIP 转换为目标屏幕的物理像素
        var paddingLeft = (int)Math.Round(paddingDips.Left * scale);
        var paddingTop = (int)Math.Round(paddingDips.Top * scale);

        var cardPixelWidth = (int)Math.Round(cardWidthDips * scale);
        var cardPixelHeight = (int)Math.Round(cardHeightDips * scale);

        var gap = (int)Math.Round(6 * scale);
        var edgeMargin = (int)Math.Round(8 * scale);

        // 水平定位：实体卡片向左侧弹出（右侧对齐光标偏右微距，卡片整体在光标左侧），且限制在屏幕工作区内部
        var cardRightOffset = (int)Math.Round(6 * scale);
        var cardX = cursorX - cardPixelWidth + cardRightOffset;
        var minCardX = workArea.X + edgeMargin;
        var maxCardX = workArea.Right - cardPixelWidth - edgeMargin;
        if (maxCardX >= minCardX)
        {
            cardX = Math.Clamp(cardX, minCardX, maxCardX);
        }
        else
        {
            cardX = workArea.X;
        }

        // 垂直定位：根据光标在屏幕上半区还是下半区判断弹出方向
        var isNearBottom = cursorY >= (workArea.Y + workArea.Height / 2);
        int cardY;

        if (isNearBottom)
        {
            // 底部任务栏：实体卡片在光标/任务栏上方弹出
            var anchorBottom = Math.Min(cursorY, workArea.Bottom);
            var targetBottom = anchorBottom - gap;
            cardY = targetBottom - cardPixelHeight;

            // 避免超出工作区顶部
            if (cardY < workArea.Y + edgeMargin)
            {
                cardY = workArea.Y + edgeMargin;
            }
        }
        else
        {
            // 顶部任务栏：实体卡片在光标/任务栏下方弹出
            var anchorTop = Math.Max(cursorY, workArea.Y);
            var targetTop = anchorTop + gap;
            cardY = targetTop;

            // 避免超出工作区底部
            if (cardY + cardPixelHeight > workArea.Bottom - edgeMargin)
            {
                cardY = workArea.Bottom - cardPixelHeight - edgeMargin;
            }
        }

        // 实体卡片物理坐标转换为窗口物理坐标（扣除外层 Padding 阴影区域）
        var windowX = cardX - paddingLeft;
        var windowY = cardY - paddingTop;

        Log.Debug("[TrayMenu] ShowAt: cursor=({CursorX}, {CursorY}), scale={Scale}, cardPixel=({CardW}x{CardH}), windowPos=({WinX},{WinY})",
            cursorX, cursorY, scale, cardPixelWidth, cardPixelHeight, windowX, windowY);

        ShowWithAnimation(windowX, windowY);
    }

    private Size GetStableContentSizeDips()
    {
        var prevMargin = _mainBorder.Margin;
        _mainBorder.Margin = new Thickness(0);
        Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = DesiredSize;
        _mainBorder.Margin = prevMargin;

        var width = size.Width > 0 ? size.Width : (Bounds.Width > 0 ? Bounds.Width : 120);
        var height = size.Height > 0 ? size.Height : (Bounds.Height > 0 ? Bounds.Height : 90);
        return new Size(width, height);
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
