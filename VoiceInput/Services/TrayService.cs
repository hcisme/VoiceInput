using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Serilog;

namespace VoiceInput.Services;

public sealed partial class TrayService
{
    private const string TrayIconResourceName = "VoiceInput.Assets.favicon.ico";
    private static readonly string WindowClassName = $"VoiceInput.TrayWindow.{Environment.ProcessId}";

    private const uint TrayIconId = 1;
    private const uint TrayCallbackMessage = 0x8001;
    private const int WM_CONTEXTMENU = 0x007B;
    private const int WM_RBUTTONUP = 0x0205;

    private const uint NIM_ADD = 0x00000000;
    private const uint NIM_DELETE = 0x00000002;
    private const uint NIM_SETVERSION = 0x00000004;
    private const uint NIF_MESSAGE = 0x00000001;
    private const uint NIF_ICON = 0x00000002;
    private const uint NIF_TIP = 0x00000004;
    private const uint NIF_SHOWTIP = 0x00000080;
    private const uint NOTIFYICON_VERSION_4 = 4;

    private const uint WS_POPUP = 0x80000000;
    private const int SM_CXSMICON = 49;
    private const int SM_CYSMICON = 50;
    private const int IDI_APPLICATION = 32512;

    private static TrayService? s_instance;

    private readonly object _disposeLock = new();
    private bool _disposed;
    private Action<int, int>? _showMenuAt;
    private string _appName = string.Empty;
    private uint _taskbarCreatedMessage;
    private IntPtr _hInstance;
    private IntPtr _hwnd;
    private IntPtr _icon;
    private ushort _classAtom;
    private bool _iconOwned;
    private bool _trayIconAdded;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(out NativePoint point);

    [LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16,
        SetLastError = true)]
    private static partial uint RegisterWindowMessage(string lpString);

    [LibraryImport("user32.dll", EntryPoint = "RegisterClassExW", SetLastError = true)]
    private static unsafe partial ushort RegisterClassEx(WndClassEx* windowClass);

    [LibraryImport("user32.dll", EntryPoint = "UnregisterClassW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterClass(IntPtr className, IntPtr hInstance);

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", SetLastError = true)]
    private static partial IntPtr CreateWindowEx(
        uint dwExStyle,
        IntPtr lpClassName,
        IntPtr lpWindowName,
        uint dwStyle,
        int x,
        int y,
        int width,
        int height,
        IntPtr hWndParent,
        IntPtr hMenu,
        IntPtr hInstance,
        IntPtr lpParam
    );

    [LibraryImport("user32.dll", EntryPoint = "DefWindowProcW")]
    private static partial IntPtr DefWindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(IntPtr hWnd);

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW", SetLastError = true)]
    private static partial IntPtr GetModuleHandle(IntPtr lpModuleName);

    [LibraryImport("shell32.dll", EntryPoint = "Shell_NotifyIconW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool ShellNotifyIcon(uint dwMessage, NotifyIconData* data);

    [LibraryImport("shell32.dll", EntryPoint = "ExtractIconExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint ExtractIconEx(
        string lpszFile,
        int nIconIndex,
        out IntPtr phiconLarge,
        out IntPtr phiconSmall,
        uint nIcons
    );

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(IntPtr hIcon);

    [LibraryImport("user32.dll", EntryPoint = "LoadIconW")]
    private static partial IntPtr LoadIcon(IntPtr hInstance, IntPtr lpIconName);

    [LibraryImport("user32.dll", EntryPoint = "CreateIconFromResourceEx")]
    private static partial IntPtr CreateIconFromResourceEx(
        IntPtr presbits,
        uint dwResSize,
        int fIcon,
        uint dwVer,
        int cxDesired,
        int cyDesired,
        uint flags
    );

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int nIndex);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WndClassEx
    {
        public uint cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public IntPtr lpszMenuName;
        public IntPtr lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct NotifyIconData
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        public fixed char szTip[128];
        public uint dwState;
        public uint dwStateMask;
        public fixed char szInfo[256];
        public uint uTimeoutOrVersion;
        public fixed char szInfoTitle[64];
        public uint dwInfoFlags;
        public fixed byte guidItem[16];
        public IntPtr hBalloonIcon;
    }

    public void Initialize(string appName, Action<int, int> showMenuAt)
    {
        _appName = appName;
        _showMenuAt = showMenuAt;
        _taskbarCreatedMessage = RegisterWindowMessage("TaskbarCreated");
        _icon = LoadTrayIcon(out _iconOwned);

        try
        {
            CreateTrayWindow();
            s_instance = this;

            if (!AddTrayIcon())
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "无法添加托盘图标");
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        lock (_disposeLock)
        {
            if (_disposed) return;
            _disposed = true;
        }

        if (ReferenceEquals(s_instance, this))
        {
            s_instance = null;
        }

        var hwnd = _hwnd;
        var icon = _icon;
        var iconOwned = _iconOwned;
        var classAtom = _classAtom;
        var hInstance = _hInstance;
        var trayIconAdded = _trayIconAdded;

        _hwnd = IntPtr.Zero;
        _icon = IntPtr.Zero;
        _iconOwned = false;
        _classAtom = 0;
        _hInstance = IntPtr.Zero;
        _trayIconAdded = false;
        _showMenuAt = null;
        _appName = string.Empty;

        if (trayIconAdded && hwnd != IntPtr.Zero)
        {
            unsafe
            {
                var data = new NotifyIconData
                {
                    cbSize = (uint)sizeof(NotifyIconData),
                    hWnd = hwnd,
                    uID = TrayIconId
                };
                ShellNotifyIcon(NIM_DELETE, &data);
            }
        }

        if (hwnd != IntPtr.Zero)
        {
            DestroyWindow(hwnd);
        }

        if (icon != IntPtr.Zero && iconOwned)
        {
            DestroyIcon(icon);
        }

        if (classAtom != 0)
        {
            UnregisterClass(new IntPtr(classAtom), hInstance);
        }
    }

    private unsafe void CreateTrayWindow()
    {
        _hInstance = GetModuleHandle(IntPtr.Zero);

        fixed (char* className = WindowClassName)
        {
            var windowClass = new WndClassEx
            {
                cbSize = (uint)sizeof(WndClassEx),
                lpfnWndProc = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, IntPtr, IntPtr>)&WndProc,
                hInstance = _hInstance,
                lpszClassName = (IntPtr)className
            };

            _classAtom = RegisterClassEx(&windowClass);
            if (_classAtom == 0)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "无法注册托盘窗口类");
            }

            _hwnd = CreateWindowEx(
                0,
                new IntPtr(_classAtom),
                IntPtr.Zero,
                WS_POPUP,
                0,
                0,
                0,
                0,
                IntPtr.Zero,
                IntPtr.Zero,
                _hInstance,
                IntPtr.Zero
            );
        }

        if (_hwnd == IntPtr.Zero)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "无法创建托盘窗口");
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        var instance = s_instance;
        if (instance is not null)
        {
            if (instance._taskbarCreatedMessage != 0 && msg == instance._taskbarCreatedMessage)
            {
                instance.TryReAddTrayIcon();
                return IntPtr.Zero;
            }

            if (msg == TrayCallbackMessage)
            {
                var notification = (uint)lParam.ToInt64() & 0xFFFFu;
                if (notification == WM_CONTEXTMENU || notification == WM_RBUTTONUP)
                {
                    instance.ShowMenu();
                }

                return IntPtr.Zero;
            }
        }

        return DefWindowProc(hWnd, msg, wParam, lParam);
    }

    private void TryReAddTrayIcon()
    {
        bool added;
        lock (_disposeLock)
        {
            if (_disposed) return;
            added = AddTrayIcon();
        }

        if (!added)
        {
            Log.Warning("[Tray] 任务栏重启后重新添加托盘图标失败，错误码={Error}", Marshal.GetLastWin32Error());
        }
    }

    private void ShowMenu()
    {
        var showMenuAt = _showMenuAt;
        if (showMenuAt is null) return;

        if (GetCursorPos(out var point))
        {
            showMenuAt(point.X, point.Y);
        }
    }

    private static IntPtr LoadTrayIcon(out bool owned)
    {
        try
        {
            using var stream = typeof(TrayService).Assembly.GetManifestResourceStream(TrayIconResourceName);
            if (stream is not null)
            {
                using var buffer = new MemoryStream();
                stream.CopyTo(buffer);
                var icon = CreateIconFromIco(buffer.ToArray());
                if (icon != IntPtr.Zero)
                {
                    owned = true;
                    return icon;
                }
            }
        }
        catch
        {
            // Fall back to the executable icon below.
        }

        owned = false;
        var processPath = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(processPath))
        {
            try
            {
                if (ExtractIconEx(processPath, 0, out var largeIcon, out var smallIcon, 1) > 0)
                {
                    if (largeIcon != IntPtr.Zero) DestroyIcon(largeIcon);
                    if (smallIcon != IntPtr.Zero)
                    {
                        owned = true;
                        return smallIcon;
                    }
                }
            }
            catch
            {
                // Fall back to the default application icon below.
            }
        }

        return LoadIcon(IntPtr.Zero, new IntPtr(IDI_APPLICATION));
    }

    private static unsafe IntPtr CreateIconFromIco(byte[] data)
    {
        if (data.Length < 6 || data[0] != 0 || data[1] != 0 || data[2] != 1 || data[3] != 0)
        {
            return IntPtr.Zero;
        }

        var count = (int)BitConverter.ToUInt16(data, 4);
        if (count == 0) return IntPtr.Zero;

        var width = GetSystemMetrics(SM_CXSMICON);
        var height = GetSystemMetrics(SM_CYSMICON);
        if (width <= 0) width = 16;
        if (height <= 0) height = 16;

        var bestOffset = -1;
        uint bestSize = 0;
        var bestScore = int.MaxValue;

        for (var i = 0; i < count; i++)
        {
            var entryOffset = 6 + i * 16;
            if (entryOffset + 16 > data.Length) break;

            var iconWidth = data[entryOffset] == 0 ? 256 : data[entryOffset];
            var iconHeight = data[entryOffset + 1] == 0 ? 256 : data[entryOffset + 1];
            var bytesInRes = BitConverter.ToUInt32(data, entryOffset + 8);
            var imageOffset = BitConverter.ToUInt32(data, entryOffset + 12);
            if (bytesInRes == 0 || (long)imageOffset + bytesInRes > data.Length) continue;

            var score = Math.Abs(iconWidth - width) + Math.Abs(iconHeight - height);
            if (score >= bestScore) continue;

            bestScore = score;
            bestOffset = (int)imageOffset;
            bestSize = bytesInRes;
        }

        if (bestOffset < 0) return IntPtr.Zero;

        fixed (byte* dataPointer = data)
        {
            return CreateIconFromResourceEx(
                (IntPtr)(dataPointer + bestOffset),
                bestSize,
                1,
                0x00030000u,
                width,
                height,
                0
            );
        }
    }

    private unsafe bool AddTrayIcon()
    {
        if (_hwnd == IntPtr.Zero || _icon == IntPtr.Zero) return false;

        var data = new NotifyIconData
        {
            cbSize = (uint)sizeof(NotifyIconData),
            hWnd = _hwnd,
            uID = TrayIconId,
            uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP,
            uCallbackMessage = TrayCallbackMessage,
            hIcon = _icon
        };

        char* tip = data.szTip;
        const int maxLength = 127;
        var length = Math.Min(_appName.Length, maxLength);
        for (var i = 0; i < length; i++)
        {
            tip[i] = _appName[i];
        }

        tip[length] = '\0';

        if (!ShellNotifyIcon(NIM_ADD, &data))
        {
            return false;
        }

        var versionData = new NotifyIconData
        {
            cbSize = (uint)sizeof(NotifyIconData),
            hWnd = _hwnd,
            uID = TrayIconId,
            uCallbackMessage = TrayCallbackMessage,
            uTimeoutOrVersion = NOTIFYICON_VERSION_4
        };
        ShellNotifyIcon(NIM_SETVERSION, &versionData);

        _trayIconAdded = true;
        return true;
    }
}
