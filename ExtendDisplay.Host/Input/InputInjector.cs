using System.Runtime.InteropServices;

namespace ExtendDisplay.Host.Input;

/// <summary>
/// Injects mouse input events at the OS level using the Windows SendInput API.
/// Used to translate touch events received from the Android client into mouse actions.
/// </summary>
public static class InputInjector
{
    // --- Win32 SendInput structures ---

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public MOUSEINPUT mi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    private const uint INPUT_MOUSE = 0;
    private const uint MOUSEEVENTF_MOVE = 0x0001;
    private const uint MOUSEEVENTF_ABSOLUTE = 0x8000;
    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;
    private const uint MOUSEEVENTF_VIRTUALDESK = 0x4000;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    private const int SM_CXVIRTUALSCREEN = 78;
    private const int SM_CYVIRTUALSCREEN = 79;
    private const int SM_XVIRTUALSCREEN = 76;
    private const int SM_YVIRTUALSCREEN = 77;

    /// <summary>
    /// Moves the mouse cursor to a specific screen position.
    /// </summary>
    /// <param name="screenX">Absolute X position on the virtual desktop.</param>
    /// <param name="screenY">Absolute Y position on the virtual desktop.</param>
    public static void MoveMouse(int screenX, int screenY)
    {
        int vx = GetSystemMetrics(SM_XVIRTUALSCREEN);
        int vy = GetSystemMetrics(SM_YVIRTUALSCREEN);
        int vw = GetSystemMetrics(SM_CXVIRTUALSCREEN);
        int vh = GetSystemMetrics(SM_CYVIRTUALSCREEN);

        // Normalize to 0-65535 range for absolute positioning
        int normalizedX = (int)(((screenX - vx) * 65535.0) / (vw - 1));
        int normalizedY = (int)(((screenY - vy) * 65535.0) / (vh - 1));

        var input = new INPUT
        {
            type = INPUT_MOUSE,
            mi = new MOUSEINPUT
            {
                dx = normalizedX,
                dy = normalizedY,
                dwFlags = MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK
            }
        };

        SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
    }

    /// <summary>
    /// Simulates a left mouse button click at the specified screen position.
    /// </summary>
    public static void LeftClick(int screenX, int screenY)
    {
        MoveMouse(screenX, screenY);

        var inputs = new INPUT[]
        {
            new()
            {
                type = INPUT_MOUSE,
                mi = new MOUSEINPUT { dwFlags = MOUSEEVENTF_LEFTDOWN }
            },
            new()
            {
                type = INPUT_MOUSE,
                mi = new MOUSEINPUT { dwFlags = MOUSEEVENTF_LEFTUP }
            }
        };

        SendInput(2, inputs, Marshal.SizeOf<INPUT>());
    }

    /// <summary>
    /// Simulates a left mouse button press (down only).
    /// </summary>
    public static void LeftDown(int screenX, int screenY)
    {
        MoveMouse(screenX, screenY);

        var input = new INPUT
        {
            type = INPUT_MOUSE,
            mi = new MOUSEINPUT { dwFlags = MOUSEEVENTF_LEFTDOWN }
        };

        SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
    }

    /// <summary>
    /// Simulates a left mouse button release (up only).
    /// </summary>
    public static void LeftUp()
    {
        var input = new INPUT
        {
            type = INPUT_MOUSE,
            mi = new MOUSEINPUT { dwFlags = MOUSEEVENTF_LEFTUP }
        };

        SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
    }

    /// <summary>
    /// Translates a touch coordinate from the Android client's viewport to an absolute
    /// screen coordinate on the target monitor, then moves the mouse.
    /// </summary>
    /// <param name="touchX">X position in the client's viewport (0.0 to 1.0).</param>
    /// <param name="touchY">Y position in the client's viewport (0.0 to 1.0).</param>
    /// <param name="monitorLeft">Left edge of the target monitor in screen coordinates.</param>
    /// <param name="monitorTop">Top edge of the target monitor in screen coordinates.</param>
    /// <param name="monitorWidth">Width of the target monitor.</param>
    /// <param name="monitorHeight">Height of the target monitor.</param>
    public static void MoveFromTouch(float touchX, float touchY,
        int monitorLeft, int monitorTop, int monitorWidth, int monitorHeight)
    {
        int screenX = monitorLeft + (int)(touchX * monitorWidth);
        int screenY = monitorTop + (int)(touchY * monitorHeight);
        MoveMouse(screenX, screenY);
    }
}
