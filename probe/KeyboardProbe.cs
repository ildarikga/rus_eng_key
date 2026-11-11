using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

// Inventory and access checks only. Does not read keys or send output reports.
class KeyboardProbe
{
    static bool useWriteFile;
    [StructLayout(LayoutKind.Sequential)] struct Overlapped
    { public IntPtr Internal, InternalHigh; public uint Offset, OffsetHigh; public IntPtr Event; }
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool WriteFile(SafeFileHandle file, IntPtr buffer, uint length, out uint written, IntPtr overlapped);
    [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr CreateEvent(IntPtr attr, bool manual, bool initial, string name);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle,uint milliseconds);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetOverlappedResult(SafeFileHandle file,IntPtr overlapped,out uint transferred,bool wait);
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool CancelIoEx(SafeFileHandle file,IntPtr overlapped);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [StructLayout(LayoutKind.Sequential)] struct InterfaceData
    { public int Size; public Guid ClassGuid; public int Flags; public IntPtr Reserved; }
    [StructLayout(LayoutKind.Sequential)] struct Attributes
    { public int Size; public ushort Vendor, Product, Version; }
    [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid guid);
    [DllImport("setupapi.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern IntPtr SetupDiGetClassDevs(ref Guid guid, string enumerator, IntPtr parent, uint flags);
    [DllImport("setupapi.dll", SetLastError=true)]
    static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr device, ref Guid guid, uint index, ref InterfaceData data);
    [DllImport("setupapi.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref InterfaceData data, IntPtr detail, uint size, out uint needed, IntPtr device);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("hid.dll", SetLastError=true)] static extern bool HidD_GetAttributes(SafeFileHandle file, ref Attributes attributes);
    [DllImport("hid.dll", SetLastError=true)] static extern bool HidD_GetPreparsedData(SafeFileHandle file, out IntPtr data);
    [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr data);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr data, IntPtr caps);
    [DllImport("user32.dll")] static extern short GetKeyState(int key);
    [DllImport("hid.dll")] static extern int HidP_InitializeReportForID(int type, byte id, IntPtr data, byte[] report, uint length);
    [DllImport("hid.dll")] static extern int HidP_SetUsages(int type, ushort page, ushort collection, ushort[] usages, ref uint count, IntPtr data, byte[] report, uint length);
    [DllImport("hid.dll", SetLastError=true)] static extern bool HidD_SetOutputReport(SafeFileHandle file, byte[] report, uint length);

    static int Toggles() {
        return (GetKeyState(0x90)&1) | ((GetKeyState(0x14)&1)<<1) | ((GetKeyState(0x91)&1)<<2);
    }
    static void WriteLed(SafeFileHandle file, IntPtr pp, int flags) {
        byte[] report=new byte[2];
        int status=HidP_InitializeReportForID(1,0,pp,report,2);
        if(status!=0x110000) throw new Exception("InitializeReport status="+status.ToString("X8"));
        var usages=new System.Collections.Generic.List<ushort>();
        for(ushort bit=0;bit<3;bit++) if((flags & (1<<bit))!=0) usages.Add((ushort)(bit+1));
        if(usages.Count>0) {
            uint count=(uint)usages.Count;
            status=HidP_SetUsages(1,8,0,usages.ToArray(),ref count,pp,report,2);
            if(status!=0x110000) throw new Exception("SetUsages status="+status.ToString("X8"));
        }
        if(useWriteFile) SendWrite(file,report);
        else if(!HidD_SetOutputReport(file,report,2)) {
            int error=Marshal.GetLastWin32Error();
            throw new System.ComponentModel.Win32Exception(error,"SetOutputReport failed; Win32="+error);
        }
        Console.WriteLine("  Output report accepted: {0}; logical flags={1}",BitConverter.ToString(report),Toggles());
    }
    static void SendWrite(SafeFileHandle file,byte[] report) {
        IntPtr buffer=Marshal.AllocHGlobal(report.Length);
        IntPtr ov=Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Overlapped)));
        IntPtr ev=CreateEvent(IntPtr.Zero,true,false,null);
        if(ev==IntPtr.Zero) { Marshal.FreeHGlobal(ov); Marshal.FreeHGlobal(buffer); throw new System.ComponentModel.Win32Exception(); }
        try {
            Marshal.Copy(report,0,buffer,report.Length);
            Overlapped value=new Overlapped(); value.Event=ev;
            Marshal.StructureToPtr(value,ov,false);
            uint written;
            if(!WriteFile(file,buffer,(uint)report.Length,out written,ov)) {
                int error=Marshal.GetLastWin32Error();
                if(error!=997) throw new Exception("WriteFile failed; Win32="+error);
                uint wait=WaitForSingleObject(ev,3000);
                if(wait!=0) {
                    CancelIoEx(file,ov);
                    GetOverlappedResult(file,ov,out written,true);
                    throw new Exception("WriteFile timed out/cancelled; wait="+wait);
                }
                if(!GetOverlappedResult(file,ov,out written,false)) throw new System.ComponentModel.Win32Exception();
            }
            if(written!=report.Length) throw new Exception("Incomplete output report: "+written);
        } finally { CloseHandle(ev); Marshal.FreeHGlobal(ov); Marshal.FreeHGlobal(buffer); }
    }
    static void TestLed(SafeFileHandle file, IntPtr pp) {
        int before=Toggles();
        Console.WriteLine("LED TEST starting. Logical flags before={0} (Num=1 Caps=2 Scroll=4)",before);
        try {
            WriteLed(file,pp,(before & 3)|4);
            Console.WriteLine("  Scroll LED requested ON for 4 seconds.");
            System.Threading.Thread.Sleep(4000);
            if(Toggles()!=before) throw new Exception("Logical toggle changed; stopping test.");
            WriteLed(file,pp,before & 3);
            Console.WriteLine("  Scroll LED requested OFF for 4 seconds.");
            System.Threading.Thread.Sleep(4000);
            if(Toggles()!=before) throw new Exception("Logical toggle changed; stopping test.");
        } finally {
            try { WriteLed(file,pp,Toggles()); Console.WriteLine("  Normal LED state restored."); }
            catch(Exception e) { Console.WriteLine("  Restore request failed: "+e.Message); }
        }
        Console.WriteLine("LED TEST API calls passed; physical observation still required.");
    }

    static void Main(string[] args)
    {
        try { Run(args); }
        catch(Exception e) { Console.WriteLine("FAILED: "+e.Message); Environment.ExitCode=1; }
    }
    static void Run(string[] args)
    {
        useWriteFile=Array.IndexOf(args,"--led-test-write")>=0;
        Console.WriteLine("UTC={0:o} session={1} 64bit={2}", DateTime.UtcNow, System.Diagnostics.Process.GetCurrentProcess().SessionId, Environment.Is64BitProcess);
        Console.WriteLine("Logical toggles: Scroll={0} Caps={1} Num={2}", GetKeyState(0x91)&1, GetKeyState(0x14)&1, GetKeyState(0x90)&1);
        Guid guid; HidD_GetHidGuid(out guid);
        IntPtr set=SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, 0x12);
        if(set==new IntPtr(-1)) throw new System.ComponentModel.Win32Exception();
        int total=0, keyboards=0;
        try {
            for(uint index=0;;index++) {
                InterfaceData data=new InterfaceData(); data.Size=Marshal.SizeOf(typeof(InterfaceData));
                if(!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, index, ref data)) {
                    int err=Marshal.GetLastWin32Error();
                    if(err!=259) throw new System.ComponentModel.Win32Exception(err);
                    break;
                }
                uint size;
                SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, out size, IntPtr.Zero);
                IntPtr detail=Marshal.AllocHGlobal((int)size);
                try {
                    Marshal.WriteInt32(detail, IntPtr.Size==8 ? 8 : 6);
                    if(!SetupDiGetDeviceInterfaceDetail(set, ref data, detail, size, out size, IntPtr.Zero)) throw new System.ComponentModel.Win32Exception();
                    string path=Marshal.PtrToStringUni(IntPtr.Add(detail,4)); total++;
                    using(SafeFileHandle file=CreateFile(path,0,3,IntPtr.Zero,3,0,IntPtr.Zero)) {
                        if(file.IsInvalid) { Console.WriteLine("HID metadata open failed: {0}", Marshal.GetLastWin32Error()); continue; }
                        Attributes attr=new Attributes(); attr.Size=Marshal.SizeOf(typeof(Attributes));
                        if(!HidD_GetAttributes(file,ref attr)) throw new System.ComponentModel.Win32Exception();
                        IntPtr pp;
                        if(!HidD_GetPreparsedData(file,out pp)) throw new System.ComponentModel.Win32Exception();
                        IntPtr caps=Marshal.AllocHGlobal(64);
                        try {
                            int status=HidP_GetCaps(pp,caps);
                            if(status!=0x110000) throw new Exception("HidP_GetCaps status="+status.ToString("X8"));
                            int usage=(ushort)Marshal.ReadInt16(caps,0), page=(ushort)Marshal.ReadInt16(caps,2);
                            if(page!=1 || usage!=6) continue;
                            keyboards++;
                            Console.WriteLine("Keyboard VID={0:X4} PID={1:X4} outputBytes={2}", attr.Vendor,attr.Product,(ushort)Marshal.ReadInt16(caps,6));
                            // Omit unique instance/serial portion from logs.
                            using(SafeFileHandle write=CreateFile(path,0x40000000,3,IntPtr.Zero,3,useWriteFile ? 0x40000000u : 0u,IntPtr.Zero)) {
                                int error=Marshal.GetLastWin32Error();
                                Console.WriteLine("  GENERIC_WRITE: {0}", write.IsInvalid ? "DENIED error="+error : "OPEN");
                                if((useWriteFile || Array.IndexOf(args,"--led-test")>=0) && attr.Vendor==0x046D && attr.Product==0xC31C) {
                                    if(write.IsInvalid) throw new System.ComponentModel.Win32Exception(error);
                                    if((ushort)Marshal.ReadInt16(caps,6)!=2) throw new Exception("Unexpected K120 output report size");
                                    TestLed(write,pp);
                                }
                            }
                        } finally { Marshal.FreeHGlobal(caps); HidD_FreePreparsedData(pp); }
                    }
                } finally { Marshal.FreeHGlobal(detail); }
            }
        } finally { SetupDiDestroyDeviceInfoList(set); }
        Console.WriteLine("HID interfaces={0}, keyboard collections={1}; mode={2}.",total,keyboards,useWriteFile ? "WriteFile LED test" : Array.IndexOf(args,"--led-test")>=0 ? "SetOutputReport LED test" : "inventory only");
    }
}
