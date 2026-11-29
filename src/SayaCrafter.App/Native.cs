using System.Drawing;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace SayaCrafter.App;

/// <summary>所有 Win32 呼叫集中在這裡。宣告由 CsWin32 從官方 metadata 產生，不手寫結構。</summary>
internal static class Native
{
    public const ushort VK_LSHIFT = 0xA0, VK_LCONTROL = 0xA2, VK_LMENU = 0xA4, VK_C = 0x43;
    public const uint VK_F1 = 0x70, VK_F2 = 0x71, VK_F3 = 0x72;
    public const int WM_HOTKEY = 0x0312;

    public static nint FindWindow(string title) => PInvoke.FindWindow(null, title);
    public static bool IsWindow(nint hwnd) => hwnd != 0 && PInvoke.IsWindow((HWND)hwnd);
    public static bool IsMinimized(nint hwnd) => PInvoke.IsIconic((HWND)hwnd);
    public static nint GetForegroundWindow() => PInvoke.GetForegroundWindow();
    public static bool SetForegroundWindow(nint hwnd) => PInvoke.SetForegroundWindow((HWND)hwnd);
    public static uint ClipboardSequence => PInvoke.GetClipboardSequenceNumber();

    public static bool RegisterHotKey(nint hwnd, int id, uint vk) =>
        PInvoke.RegisterHotKey((HWND)hwnd, id, HOT_KEY_MODIFIERS.MOD_NOREPEAT, vk);
    public static void UnregisterHotKey(nint hwnd, int id) => PInvoke.UnregisterHotKey((HWND)hwnd, id);

    public static Size ClientSize(nint hwnd)
    {
        PInvoke.GetClientRect((HWND)hwnd, out var rc);
        return new Size(rc.right - rc.left, rc.bottom - rc.top);
    }

    public static Point ClientToScreen(nint hwnd, Point p)
    {
        PInvoke.ClientToScreen((HWND)hwnd, ref p);
        return p;
    }

    public static Point ScreenToClient(nint hwnd, Point p)
    {
        PInvoke.ScreenToClient((HWND)hwnd, ref p);
        return p;
    }

    public static Point CursorPos
    {
        get { PInvoke.GetCursorPos(out var p); return p; }
    }

    /// <summary>用 SendInput 送絕對座標移動（會產生真正的滑鼠移動事件，遊戲才會更新 hover）。</summary>
    public static void MoveMouse(Point screen)
    {
        int vx = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_XVIRTUALSCREEN);
        int vy = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_YVIRTUALSCREEN);
        int vw = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXVIRTUALSCREEN);
        int vh = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYVIRTUALSCREEN);
        var input = new INPUT { type = INPUT_TYPE.INPUT_MOUSE };
        input.Anonymous.mi.dx = (int)Math.Round((screen.X - vx) * 65535.0 / Math.Max(1, vw - 1));
        input.Anonymous.mi.dy = (int)Math.Round((screen.Y - vy) * 65535.0 / Math.Max(1, vh - 1));
        input.Anonymous.mi.dwFlags = MOUSE_EVENT_FLAGS.MOUSEEVENTF_MOVE | MOUSE_EVENT_FLAGS.MOUSEEVENTF_ABSOLUTE | MOUSE_EVENT_FLAGS.MOUSEEVENTF_VIRTUALDESK;
        Send(input, "mouse move");
    }

    public static void MouseButton(bool right, bool down)
    {
        var input = new INPUT { type = INPUT_TYPE.INPUT_MOUSE };
        input.Anonymous.mi.dwFlags = (right, down) switch
        {
            (false, true) => MOUSE_EVENT_FLAGS.MOUSEEVENTF_LEFTDOWN,
            (false, false) => MOUSE_EVENT_FLAGS.MOUSEEVENTF_LEFTUP,
            (true, true) => MOUSE_EVENT_FLAGS.MOUSEEVENTF_RIGHTDOWN,
            (true, false) => MOUSE_EVENT_FLAGS.MOUSEEVENTF_RIGHTUP,
        };
        Send(input, "mouse button");
    }

    /// <summary>以 scan code 送鍵盤事件（只帶 virtual key、scan code 為 0 的事件有些遊戲不認）。</summary>
    public static void Key(ushort vk, bool down)
    {
        var scan = (ushort)PInvoke.MapVirtualKey(vk, MAP_VIRTUAL_KEY_TYPE.MAPVK_VK_TO_VSC);
        var input = new INPUT { type = INPUT_TYPE.INPUT_KEYBOARD };
        input.Anonymous.ki.wScan = scan;
        input.Anonymous.ki.dwFlags = KEYBD_EVENT_FLAGS.KEYEVENTF_SCANCODE | (down ? 0 : KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP);
        Send(input, $"key 0x{vk:X2} {(down ? "down" : "up")}");
    }

    /// <summary>SendInput 失敗時的訊息（例如被 UIPI 擋下）。由 driver 訂閱寫進 log。</summary>
    public static event Action<string>? InputFailed;

    private static void Send(INPUT input, string what)
    {
        ReadOnlySpan<INPUT> span = [input];
        uint sent = PInvoke.SendInput(span, Marshal.SizeOf<INPUT>());
        if (sent != 1)
            InputFailed?.Invoke($"SendInput 失敗（{what}），錯誤碼 {Marshal.GetLastWin32Error()}。若遊戲以系統管理員執行，本程式也要以系統管理員執行。");
    }
}
