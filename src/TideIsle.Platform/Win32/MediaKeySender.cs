using System.Runtime.InteropServices;

namespace TideIsle.Platform.Win32;

/// <summary>
/// 发送系统媒体键（播放/暂停、上一首、下一首）。依据：Win32 <c>SendInput</c>（公开 API），
/// 主路径失败时回退到同样公开的 <c>keybd_event</c>，不引入任何第三方依赖。
/// 用途：实测网易云音乐的 SMTC <c>Try*Async</c> 返回 true 却不执行播放控制，只响应系统媒体键，
/// 这类播放器必须走媒体键这条系统通路（见 <c>MediaModule</c> 的“先 SMTC、无效再回退媒体键”）。
/// </summary>
public static class MediaKeySender
{
    public const byte VkMediaNextTrack = 0xB0;
    public const byte VkMediaPrevTrack = 0xB1;
    public const byte VkMediaPlayPause = 0xB3;

    private const uint InputKeyboard = 1;
    private const uint KeyeventfExtendedKey = 0x0001;
    private const uint KeyeventfKeyUp = 0x0002;

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public INPUTUNION u;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct INPUTUNION
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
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

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, int dwExtraInfo);

    /// <summary>发一次“按下 + 抬起”的媒体键，返回系统是否接收。</summary>
    public static bool Send(byte vk)
    {
        try
        {
            var inputs = new INPUT[2];
            inputs[0].type = InputKeyboard;
            inputs[0].u.ki = new KEYBDINPUT { wVk = vk, dwFlags = KeyeventfExtendedKey };
            inputs[1].type = InputKeyboard;
            inputs[1].u.ki = new KEYBDINPUT { wVk = vk, dwFlags = KeyeventfExtendedKey | KeyeventfKeyUp };

            var sent = SendInput(2, inputs, Marshal.SizeOf<INPUT>());
            if (sent == 2)
            {
                return true;
            }
        }
        catch (Exception)
        {
            // 落到 keybd_event 兜底
        }

        try
        {
            keybd_event(vk, 0, KeyeventfExtendedKey, 0);
            keybd_event(vk, 0, KeyeventfExtendedKey | KeyeventfKeyUp, 0);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
