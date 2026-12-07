using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Microsoft.Win32;

internal static class Native
{
    internal const uint QueryIndicators=0xB0040, SetIndicators=0xB0008;
    private static readonly uint sessionId=unchecked((uint)Process.GetCurrentProcess().SessionId);
    [DllImport("kernel32.dll")] private static extern uint WTSGetActiveConsoleSessionId();
    internal static bool IsConsoleSession() { return WTSGetActiveConsoleSessionId()==sessionId; }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] internal static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)] internal static extern bool DeviceIoControl(SafeFileHandle file,uint code,IntPtr input,uint inputSize,byte[] output,uint outputSize,out uint returned,IntPtr overlapped);
    [DllImport("user32.dll")] internal static extern short GetKeyState(int key);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
    [DllImport("user32.dll")] internal static extern IntPtr GetKeyboardLayout(uint thread);
    [DllImport("wtsapi32.dll",SetLastError=true)] internal static extern bool WTSRegisterSessionNotification(IntPtr window,uint flags);
    [DllImport("wtsapi32.dll")] internal static extern bool WTSUnRegisterSessionNotification(IntPtr window);
    [DllImport("user32.dll")] internal static extern bool DestroyIcon(IntPtr icon);

    internal static string[] KeyboardNames()
    {
        using(RegistryKey key=Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\KeyboardClass")) {
            if(key==null) throw new InvalidOperationException("KeyboardClass mapping unavailable");
            return key.GetValueNames();
        }
    }

    internal static int LogicalFlags()
    {
        return (GetKeyState(0x91)&1)|((GetKeyState(0x90)&1)<<1)|((GetKeyState(0x14)&1)<<2);
    }
    internal static ushort LayoutLanguage()
    {
        IntPtr window=GetForegroundWindow();
        if(window==IntPtr.Zero) return 0;
        uint process;
        uint thread=GetWindowThreadProcessId(window,out process);
        return thread==0 ? (ushort)0 : unchecked((ushort)GetKeyboardLayout(thread).ToInt64());
    }
}
