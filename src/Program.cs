using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

internal sealed class IndicatorApplication : ApplicationContext
{
    private sealed class EventWindow : NativeWindow, IDisposable
    {
        internal event Action<int,IntPtr> Received;
        internal EventWindow() { CreateHandle(new CreateParams()); }
        protected override void WndProc(ref Message message) {
            if(Received!=null) Received(message.Msg,message.WParam);
            base.WndProc(ref message);
        }
        public void Dispose() { DestroyHandle(); }
    }
    private readonly NotifyIcon tray=new NotifyIcon();
    private readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
    private readonly EventWindow window=new EventWindow();
    private readonly ToolStripMenuItem status=new ToolStripMenuItem();
    private readonly ToolStripMenuItem pause=new ToolStripMenuItem("Пауза");
    private readonly ToolStripMenuItem startup=new ToolStripMenuItem("Автозапуск");
    private readonly KeyboardIndicators keyboards;
    private readonly EventWaitHandle stop;
    private readonly StreamWriter trace;
    private readonly DateTime deadline;
    private DateTime nextRefresh=DateTime.MinValue;
    private bool locked, sleeping, disposed, force=true;
    private bool consoleConnected, sessionDetached;
    private bool? russian;
    private string layoutName="?", lastStatus;
    private int lastLogical=-1;
    private Icon icon;

    internal IndicatorApplication(int seconds,string tracePath,EventWaitHandle stop)
    {
        this.stop=stop;
        deadline=seconds==0 ? DateTime.MaxValue : DateTime.UtcNow.AddSeconds(seconds);
        if(tracePath!=null) trace=new StreamWriter(tracePath,false) { AutoFlush=true };
        keyboards=new KeyboardIndicators(Log);
        consoleConnected=Native.IsConsoleSession();
        try {
            status.Enabled=false;
            startup.Checked=StartupEnabled();
            pause.Click+=delegate {
                pause.Checked=!pause.Checked;
                if(pause.Checked) RestoreNormalLeds();
                Log("Manual pause="+pause.Checked);
                force=true;
            };
            startup.Click+=delegate {
                try { SetStartup(!startup.Checked); startup.Checked=StartupEnabled(); }
                catch(Exception error) { MessageBox.Show("Не удалось изменить автозапуск: "+error.Message,"RusEngKey"); }
            };
            var menu=new ContextMenuStrip();
            menu.Items.Add(status); menu.Items.Add(pause); menu.Items.Add(startup);
            menu.Items.Add(new ToolStripSeparator()); menu.Items.Add("Выход",null,delegate { ExitThread(); });
            tray.ContextMenuStrip=menu;
            SetIcon("?"); tray.Text="RusEngKey"; tray.Visible=true;
            window.Received+=delegate(int message,IntPtr parameter) {
                try { OnMessage(message,parameter); }
                catch(Exception error) { Log("Fatal event: "+error.Message); ExitThread(); }
            };
            if(!Native.WTSRegisterSessionNotification(window.Handle,0)) throw new System.ComponentModel.Win32Exception();
            timer.Interval=100;
            timer.Tick+=delegate {
                try { Tick(); }
                catch(Exception error) { Log("Fatal: "+error.Message); ExitThread(); }
            };
            timer.Start();
            Log("Started; testSeconds="+seconds+"; no injected input");
            Log("Session="+Process.GetCurrentProcess().SessionId+" console="+consoleConnected);
        } catch { Dispose(); throw; }
    }
    private void Log(string text) { if(trace!=null) trace.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff")+" "+text); }
    private bool Inactive { get { return !consoleConnected || pause.Checked || locked || sleeping; } }
    private void SetConsoleSession(bool connected)
    {
        if(consoleConnected==connected) return;
        consoleConnected=connected;
        if(!connected) keyboards.CloseDevices();
        russian=null; layoutName="?"; lastLogical=-1;
        force=true; nextRefresh=DateTime.MinValue;
        Log("Console session="+connected+"; keyboards="+keyboards.Count);
    }
    private void RestoreNormalLeds()
    {
        SetConsoleSession(!sessionDetached && Native.IsConsoleSession());
        if(consoleConnected) keyboards.Restore(Native.LogicalFlags());
    }
    private void OnMessage(int message,IntPtr parameter)
    {
        if(message==0x2B1) { // WM_WTSSESSION_CHANGE
            int change=parameter.ToInt32();
            Log("Session event="+change);
            // Release console hardware immediately; do not write LEDs during handover.
            if(change==2 || change==3 || change==4 || change==6) {
                sessionDetached=true; SetConsoleSession(false); return;
            }
            if(change==1 || change==8) sessionDetached=false;
            if(change==1) locked=true; // Wait for the local unlock before reopening hardware.
            SetConsoleSession(!sessionDetached && Native.IsConsoleSession());
            if(change==7) { locked=true; RestoreNormalLeds(); Log("Session locked"); }
            if(parameter.ToInt32()==8) { locked=false; force=true; nextRefresh=DateTime.MinValue; Log("Session unlocked"); }
        }
        if(message==0x218) { // WM_POWERBROADCAST
            if(parameter.ToInt32()==4) { sleeping=true; RestoreNormalLeds(); Log("Suspend"); }
            if(parameter.ToInt32()==7 || parameter.ToInt32()==18) { sleeping=false; force=true; nextRefresh=DateTime.MinValue; Log("Resume event="+parameter.ToInt32()); }
        }
        if(message==0x219) { nextRefresh=DateTime.MinValue; force=true; Log("Device change event="+parameter.ToInt32()); } // WM_DEVICECHANGE
    }
    private void Tick()
    {
        if(stop.WaitOne(0) || DateTime.UtcNow>=deadline) { ExitThread(); return; }
        SetConsoleSession(!sessionDetached && Native.IsConsoleSession());
        if(consoleConnected) {
            int logical=Native.LogicalFlags();
            ushort language=Native.LayoutLanguage();
            if(language!=0) {
                bool current=(language & 0x3FF)==0x19;
                if(russian!=current) { russian=current; force=true; }
                layoutName=current ? "РУС" : ((language & 0x3FF)==9 ? "ENG" : "ДРУГ.");
            }
            if(!locked && !sleeping && DateTime.UtcNow>=nextRefresh) {
                keyboards.Refresh(); nextRefresh=DateTime.UtcNow.AddSeconds(2);
            }
            if(logical!=lastLogical) force=true;
            if(!Inactive && russian.HasValue) {
                var elapsed=Stopwatch.StartNew();
                keyboards.Apply(logical,russian.Value,force);
                if(force) Log(String.Format("Apply layout={0} logical={1} ScrollLED={2} devices={3} writeMs={4:F2}",layoutName,logical,russian.Value ? 1 : 0,keyboards.Count,elapsed.Elapsed.TotalMilliseconds));
                force=false;
            }
            lastLogical=logical;
        }
        string mode=!consoleConnected ? "другой сеанс" : Inactive ? "пауза" : keyboards.Count==0 ? "нет доступа" : "работает";
        string info=String.Format("{0} · {1} · клавиатур: {2}{3}",layoutName,mode,keyboards.Count,keyboards.FailedCount>0 ? " · ошибки" : "");
        if(info!=lastStatus) {
            lastStatus=info; status.Text=info;
            tray.Text="RusEngKey: "+info;
            SetIcon(Inactive ? "Ⅱ" : russian.HasValue ? russian.Value ? "RU" : layoutName=="ENG" ? "EN" : ".." : "?");
        }
    }
    private void SetIcon(string label)
    {
        using(var bitmap=new Bitmap(32,32))
        using(var graphics=Graphics.FromImage(bitmap))
        using(var font=new Font("Segoe UI",12,FontStyle.Bold)) {
            graphics.Clear(Inactive ? Color.DimGray : Color.FromArgb(30,90,170));
            var format=new StringFormat { Alignment=StringAlignment.Center, LineAlignment=StringAlignment.Center };
            graphics.DrawString(label,font,Brushes.White,new RectangleF(0,0,32,32),format);
            format.Dispose();
            IntPtr handle=bitmap.GetHicon();
            Icon next;
            try { next=(Icon)Icon.FromHandle(handle).Clone(); }
            finally { Native.DestroyIcon(handle); }
            tray.Icon=next;
            if(icon!=null) icon.Dispose(); icon=next;
        }
    }
    private static bool StartupEnabled()
    {
        using(RegistryKey key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
            return key!=null && (key.GetValue("RusEngKey") as string)=="\""+Application.ExecutablePath+"\"";
    }
    private static void SetStartup(bool enabled)
    {
        using(RegistryKey key=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) {
            if(enabled) key.SetValue("RusEngKey","\""+Application.ExecutablePath+"\"");
            else key.DeleteValue("RusEngKey",false);
        }
    }
    protected override void ExitThreadCore() { Dispose(); base.ExitThreadCore(); }
    protected override void Dispose(bool disposing)
    {
        if(disposed) return; disposed=true;
        if(disposing) {
            timer.Stop(); timer.Dispose();
            try { RestoreNormalLeds(); Log("Exit; console="+consoleConnected); }
            catch(Exception error) { Log("Restore failed: "+error.Message); }
            keyboards.Dispose();
            Native.WTSUnRegisterSessionNotification(window.Handle); window.Dispose();
            tray.Visible=false;
            if(tray.ContextMenuStrip!=null) tray.ContextMenuStrip.Dispose();
            tray.Dispose();
            if(icon!=null) icon.Dispose();
            if(trace!=null) trace.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal static class Program
{
    [STAThread] private static void Main(string[] args)
    {
        try {
            if(args.Length==1 && args[0]=="--stop") {
                using(var existing=EventWaitHandle.OpenExisting(@"Local\RusEngKey.Stop")) existing.Set();
                return;
            }
            int seconds=0; string trace=null;
            for(int i=0;i<args.Length;i++) {
                if(args[i]=="--test-seconds" && i+1<args.Length) { seconds=int.Parse(args[++i]); if(seconds<1) throw new ArgumentException("Invalid duration"); }
                else if(args[i]=="--trace" && i+1<args.Length) trace=Path.GetFullPath(args[++i]);
                else throw new ArgumentException("Unknown argument: "+args[i]);
            }
            bool created;
            using(var mutex=new Mutex(true,@"Local\RusEngKey.Instance",out created)) {
                if(!created) return;
                try {
                    using(var stop=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\RusEngKey.Stop")) {
                        stop.Reset(); Application.EnableVisualStyles();
                        using(var app=new IndicatorApplication(seconds,trace,stop)) Application.Run(app);
                    }
                } finally { mutex.ReleaseMutex(); }
            }
        } catch(Exception error) { MessageBox.Show(error.Message,"RusEngKey — ошибка"); }
    }
}
