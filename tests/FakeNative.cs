using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

// Only the Windows boundary is replaced. Application and device controller are real.
internal static class Native
{
    internal const uint QueryIndicators=0xB0040, SetIndicators=0xB0008;
    internal static int Logical, Generation=1;
    internal static ushort Language=0x0419;
    internal static bool Connected=true;
    internal static bool SecondDevice, SecondFails;
    internal static bool ConsoleSession=true;
    internal static int OpenAttempts;
    internal static readonly List<SafeFileHandle> OpenedHandles=new List<SafeFileHandle>();
    internal static readonly List<ushort> Writes=new List<ushort>();
    private static readonly Dictionary<IntPtr,int> handles=new Dictionary<IntPtr,int>();
    private static readonly HashSet<IntPtr> secondHandles=new HashSet<IntPtr>();
    private static int nextHandle=10;
    [DllImport("kernel32.dll",SetLastError=true)] private static extern void SetLastError(uint error);
    [DllImport("user32.dll")] internal static extern bool DestroyIcon(IntPtr icon);
    internal static string[] KeyboardNames() { return SecondDevice ? new[] {@"\Device\KeyboardClass0",@"\Device\KeyboardClass1"} : new[] {@"\Device\KeyboardClass0"}; }
    internal static int LogicalFlags() { return Logical; }
    internal static ushort LayoutLanguage() { return Language; }
    internal static bool IsConsoleSession() { return ConsoleSession; }
    internal static bool WTSRegisterSessionNotification(IntPtr window,uint flags) { return true; }
    internal static bool WTSUnRegisterSessionNotification(IntPtr window) { return true; }
    internal static SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template)
    {
        OpenAttempts++;
        if(!Connected) { SetLastError(2); return new SafeFileHandle(new IntPtr(-1),false); }
        var value=new IntPtr(nextHandle++); handles[value]=Generation;
        if(path.EndsWith("KeyboardClass1")) secondHandles.Add(value);
        var handle=new SafeFileHandle(value,false);
        OpenedHandles.Add(handle);
        return handle;
    }
    internal static bool DeviceIoControl(SafeFileHandle file,uint code,IntPtr input,uint inputSize,byte[] output,uint outputSize,out uint returned,IntPtr overlapped)
    {
        returned=0;
        if(!Connected || handles[file.DangerousGetHandle()]!=Generation) { SetLastError(1167); return false; }
        if(SecondFails && secondHandles.Contains(file.DangerousGetHandle())) { SetLastError(5); return false; }
        if(code==QueryIndicators) {
            Buffer.BlockCopy(new byte[] {1,0,0,128},0,output,0,4); returned=4; return true;
        }
        if(code!=SetIndicators || inputSize!=4) throw new Exception("Unexpected device request");
        ushort flags=unchecked((ushort)Marshal.ReadInt16(input,2));
        if((flags&6)!=(Logical&6)) throw new Exception("Num/Caps LED state was overwritten");
        if((flags&0x8000)==0) throw new Exception("Extra device flag was overwritten");
        Writes.Add(flags); return true;
    }
}
