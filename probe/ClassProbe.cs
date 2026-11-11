using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

// Default: inventory/query only. --led-test: finite indicator test, no key injection.
class ClassProbe
{
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFile(string name,uint access,uint share,IntPtr security,uint disposition,uint flags,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle handle,uint code,IntPtr input,uint inputSize,byte[] output,uint outputSize,out uint returned,IntPtr overlapped);
    [DllImport("user32.dll")] static extern short GetKeyState(int key);
    static int Toggles() { return (GetKeyState(0x91)&1) | ((GetKeyState(0x90)&1)<<1) | ((GetKeyState(0x14)&1)<<2); }
    static byte[] Query(SafeFileHandle file) {
        byte[] result=new byte[4]; uint returned;
        if(!DeviceIoControl(file,0xB0040,IntPtr.Zero,0,result,4,out returned,IntPtr.Zero)) throw new System.ComponentModel.Win32Exception();
        if(returned!=4) throw new Exception("Unexpected query size: "+returned);
        return result;
    }
    static void Set(SafeFileHandle file,ushort unit,ushort flags) {
        // The IOCTL writes the entire LED mask, not just Scroll Lock.
        // Never send a mask that disagrees with current Caps/Num toggle state.
        int otherToggles=Toggles() & 6;
        if((flags & 6)!=otherToggles) throw new Exception("Refusing to change Num/Caps indicators");
        byte[] report=new byte[4];
        Buffer.BlockCopy(BitConverter.GetBytes(unit),0,report,0,2);
        Buffer.BlockCopy(BitConverter.GetBytes(flags),0,report,2,2);
        IntPtr input=Marshal.AllocHGlobal(4);
        try {
            Marshal.Copy(report,0,input,4); uint returned;
            if(!DeviceIoControl(file,0xB0008,input,4,null,0,out returned,IntPtr.Zero)) {
                int error=Marshal.GetLastWin32Error();
                throw new Exception("SET failed Win32="+error);
            }
            Console.WriteLine("  SET accepted {0}; QUERY={1}; logical={2}",BitConverter.ToString(report),BitConverter.ToString(Query(file)),Toggles());
        } finally { Marshal.FreeHGlobal(input); }
    }
    static void Test(SafeFileHandle file,byte[] baseline) {
        ushort unit=BitConverter.ToUInt16(baseline,0), original=BitConverter.ToUInt16(baseline,2);
        int logical=Toggles();
        Console.WriteLine("  TEST before logical={0}; baseline={1}",logical,BitConverter.ToString(baseline));
        try {
            Set(file,unit,IndicatorFlags.Compose(original,logical,true));
            Console.WriteLine("  Scroll LED requested ON for 4 seconds");
            System.Threading.Thread.Sleep(4000);
            if(Toggles()!=logical) throw new Exception("Logical toggles changed");
            Set(file,unit,IndicatorFlags.Compose(original,Toggles(),false));
            Console.WriteLine("  Scroll LED requested OFF for 4 seconds");
            System.Threading.Thread.Sleep(4000);
            if(Toggles()!=logical) throw new Exception("Logical toggles changed");
        } finally {
            try { int current=Toggles(); Set(file,unit,IndicatorFlags.Compose(original,current,(current & 1)!=0)); Console.WriteLine("  Normal LED flags requested"); }
            catch(Exception e) { Console.WriteLine("  Restore failed: "+e.Message); }
        }
        Console.WriteLine("  API calls completed; physical LED change UNCONFIRMED. GetKeyState snapshots unchanged.");
    }
    static void Main(string[] args) {
        try {
            using(RegistryKey key=Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\KeyboardClass")) {
                if(key==null) throw new Exception("KeyboardClass registry mapping not found");
                foreach(string name in key.GetValueNames()) {
                    string path=@"\\?\GLOBALROOT"+name;
                    using(SafeFileHandle file=CreateFile(path,0,3,IntPtr.Zero,3,0,IntPtr.Zero)) {
                        int error=Marshal.GetLastWin32Error();
                        if(file.IsInvalid) { Console.WriteLine("{0}: OPEN failed Win32={1}",name,error); continue; }
                        byte[] result=new byte[4]; uint returned;
                        bool ok=DeviceIoControl(file,0xB0040,IntPtr.Zero,0,result,4,out returned,IntPtr.Zero);
                        error=Marshal.GetLastWin32Error();
                        Console.WriteLine("{0}: OPEN OK; QUERY={1}; Win32={2}; bytes={3}; data={4}",name,ok,error,returned,BitConverter.ToString(result));
                        if(ok && Array.IndexOf(args,"--led-test")>=0) Test(file,result);
                    }
                }
            }
        } catch(Exception e) { Console.WriteLine("FAILED: "+e.Message); Environment.ExitCode=1; }
    }
}
