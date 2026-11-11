using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

internal sealed class KeyboardIndicators : IDisposable
{
    private sealed class Device : IDisposable
    {
        internal string Name;
        internal SafeFileHandle Handle;
        internal ushort Unit, ExtraFlags;
        internal ushort? LastFlags;
        internal void Write(int logical,bool scroll,bool force)
        {
            ushort flags=IndicatorFlags.Compose(ExtraFlags,logical,scroll);
            if(!force && LastFlags==flags) return;
            IntPtr input=Marshal.AllocHGlobal(4);
            try {
                Marshal.WriteInt16(input,0,unchecked((short)Unit));
                Marshal.WriteInt16(input,2,unchecked((short)flags));
                uint returned;
                if(!Native.DeviceIoControl(Handle,Native.SetIndicators,input,4,null,0,out returned,IntPtr.Zero)) throw new Win32Exception();
                LastFlags=flags;
            } finally { Marshal.FreeHGlobal(input); }
        }
        public void Dispose() { Handle.Dispose(); }
    }
    private readonly Dictionary<string,Device> devices=new Dictionary<string,Device>();
    private readonly Action<string> log;
    internal int Count { get { return devices.Count; } }
    internal int FailedCount { get; private set; }
    internal KeyboardIndicators(Action<string> log) { this.log=log; }

    internal void Refresh()
    {
        var present=new HashSet<string>();
        int failed=0;
        using(RegistryKey key=Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\KeyboardClass")) {
            if(key==null) throw new InvalidOperationException("KeyboardClass mapping unavailable");
            foreach(string name in key.GetValueNames()) {
                present.Add(name);
                if(devices.ContainsKey(name)) continue;
                SafeFileHandle handle=Native.CreateFile(@"\\?\GLOBALROOT"+name,0,3,IntPtr.Zero,3,0,IntPtr.Zero);
                if(handle.IsInvalid) {
                    int error=Marshal.GetLastWin32Error(); handle.Dispose();
                    // Registry can retain names for devices no longer present.
                    if(error!=2 && error!=3) failed++;
                    continue;
                }
                byte[] data=new byte[4]; uint returned;
                if(!Native.DeviceIoControl(handle,Native.QueryIndicators,IntPtr.Zero,0,data,4,out returned,IntPtr.Zero) || returned!=4) {
                    handle.Dispose(); failed++; continue;
                }
                var device=new Device {Name=name,Handle=handle,Unit=BitConverter.ToUInt16(data,0),ExtraFlags=(ushort)(BitConverter.ToUInt16(data,2)&~7)};
                devices.Add(name,device);
                log("Device connected: "+name);
            }
        }
        foreach(string name in new List<string>(devices.Keys)) {
            if(present.Contains(name)) continue;
            devices[name].Dispose(); devices.Remove(name);
        }
        if(failed!=FailedCount) log("Unavailable devices: "+failed);
        FailedCount=failed;
    }
    internal void Apply(int logical,bool scroll,bool force)
    {
        foreach(string name in new List<string>(devices.Keys)) {
            try { devices[name].Write(logical,scroll,force); }
            catch(Win32Exception error) {
                log("Device failed: "+name+" Win32="+error.NativeErrorCode);
                devices[name].Dispose(); devices.Remove(name); FailedCount++;
            }
        }
    }
    internal void Restore(int logical) { Apply(logical,(logical&1)!=0,true); }
    public void Dispose() { foreach(Device device in devices.Values) device.Dispose(); devices.Clear(); }
}
