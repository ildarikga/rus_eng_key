using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

internal static class LifecycleTests
{
    private static IndicatorApplication app;
    private static int checks;
    private static void Call(string name,params object[] args)
    {
        try { typeof(IndicatorApplication).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(app,args); }
        catch(TargetInvocationException error) { throw error.InnerException; }
    }
    private static T Field<T>(string name) { return (T)typeof(IndicatorApplication).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(app); }
    private static void Expect(bool condition,string name) { if(!condition) throw new Exception(name); checks++; Console.WriteLine("PASS: "+name); }
    private static ushort Last { get { return Native.Writes[Native.Writes.Count-1]; } }
    private static void Tick() { Call("Tick"); }
    private static void Event(int message,int value) { Call("OnMessage",message,new IntPtr(value)); }
    private static void CheckSessionTransitions()
    {
        Native.SecondDevice=false; Native.SecondFails=false;
        Native.ConsoleSession=false;
        int opens=Native.OpenAttempts, writes=Native.Writes.Count;
        using(var stop=new EventWaitHandle(false,EventResetMode.ManualReset))
        using(app=new IndicatorApplication(0,null,stop)) {
            Tick();
            Expect(Native.OpenAttempts==opens,"Starting in RDP does not open keyboard devices");
            Event(0x2B1,3); Event(0x2B1,8); Tick();
            Expect(Native.OpenAttempts==opens && Native.Writes.Count==writes,"RDP connect and unlock do not access keyboard devices");

            Native.ConsoleSession=true; Event(0x2B1,1); Tick();
            Expect(Native.OpenAttempts==opens,"Console handover waits for local unlock before opening hardware");
            Event(0x2B1,8); Tick();
            Expect(Field<KeyboardIndicators>("keyboards").Count==1,"Returning to console opens the local keyboard");
            var oldHandle=Native.OpenedHandles[Native.OpenedHandles.Count-1];
            writes=Native.Writes.Count;
            // The disconnect notification can precede the active-console query changing.
            Event(0x2B1,2);
            Expect(oldHandle.IsClosed && Native.Writes.Count==writes,"Console disconnect closes handles without LED writes");
            opens=Native.OpenAttempts; Tick();
            Expect(Native.OpenAttempts==opens,"Disconnect stays inactive while the console query still reports the old session");
            Native.ConsoleSession=false; Native.SecondDevice=true;
            opens=Native.OpenAttempts;
            Event(0x2B1,3); Event(0x2B1,8); Event(0x219,7); Tick();
            Event(0x2B1,4); Event(0x2B1,7); Event(0x218,4); Event(0x218,18); Tick();
            var pause=Field<ToolStripMenuItem>("pause"); pause.PerformClick();
            Expect(Native.OpenAttempts==opens && Native.Writes.Count==writes,"RDP lifecycle and manual pause never access keyboard devices");

            Native.SecondDevice=false; Native.ConsoleSession=true;
            Event(0x2B1,1); Event(0x2B1,8); Tick();
            Expect(Field<KeyboardIndicators>("keyboards").Count==1 && Native.Writes.Count==writes,"Console return preserves manual pause");
            pause.PerformClick(); Tick();
            Expect(Native.Writes.Count>writes && !Object.ReferenceEquals(oldHandle,Native.OpenedHandles[Native.OpenedHandles.Count-1]),"Console return uses a fresh keyboard handle");

            // A missed notification must not keep hardware open in a remote session.
            var current=Native.OpenedHandles[Native.OpenedHandles.Count-1];
            Native.ConsoleSession=false; writes=Native.Writes.Count; Tick();
            Expect(current.IsClosed && Native.Writes.Count==writes,"Timer releases hardware when the session is no longer local");
            app.Dispose();
            Expect(Native.Writes.Count==writes,"Exiting in RDP does not restore physical LEDs");
        }
        Native.ConsoleSession=true;
    }
    [STAThread] private static int Main()
    {
        try {
            Application.EnableVisualStyles();
            using(var stop=new EventWaitHandle(false,EventResetMode.ManualReset))
            using(app=new IndicatorApplication(0,null,stop)) {
                Tick(); Expect(Last==0x8001,"RU lights Scroll without changing logical toggles");
                int writes=Native.Writes.Count; Tick(); Expect(writes==Native.Writes.Count,"Unchanged state does not write LEDs");
                Native.Language=0x0409; Tick(); Expect(Last==0x8000,"ENG clears Scroll LED");
                Native.Language=0; Tick(); Expect(writes+1==Native.Writes.Count,"Unknown layout retains last confirmed state");
                Native.Language=0x0419; Native.Logical=6; Tick(); Expect(Last==0x8007,"Both Num and Caps survive RU indicator");

                var pause=Field<ToolStripMenuItem>("pause");
                pause.PerformClick(); Expect(Last==0x8006,"Pause restores normal LEDs");
                writes=Native.Writes.Count; Native.Language=0x0409; Tick(); Expect(writes==Native.Writes.Count,"Paused application does not override LEDs");
                pause.PerformClick(); Tick(); Expect(Last==0x8006,"Resume reapplies ENG with Num/Caps intact");

                Native.Language=0x0419; Tick();
                Event(0x2B1,7); Expect(Last==0x8006,"Lock restores normal LEDs");
                writes=Native.Writes.Count; Tick(); Expect(writes==Native.Writes.Count,"Locked application does not override LEDs");
                Event(0x2B1,8); Tick(); Expect(Last==0x8007,"Unlock reapplies layout indicator");
                pause.PerformClick(); Event(0x2B1,7); Event(0x2B1,8);
                writes=Native.Writes.Count; Tick(); Expect(writes==Native.Writes.Count,"Unlock preserves manual pause");
                pause.PerformClick(); Tick();

                Event(0x218,4); Expect(Last==0x8006,"Suspend restores normal LEDs");
                writes=Native.Writes.Count; Tick(); Expect(writes==Native.Writes.Count,"Suspended application does not override LEDs");
                Event(0x218,18); Tick(); Expect(Last==0x8007,"Automatic resume reapplies layout");

                Native.Connected=false; Event(0x219,0); Tick();
                Expect(Field<KeyboardIndicators>("keyboards").Count==0,"Unplug removes failed stale handle even when registry retains name");
                Native.Connected=true; Native.Generation++; Event(0x219,0); Tick();
                Expect(Field<KeyboardIndicators>("keyboards").Count==1 && Last==0x8007,"Replug opens fresh handle and reapplies LEDs");

                Native.SecondDevice=true; Event(0x219,0); Tick();
                Expect(Field<KeyboardIndicators>("keyboards").Count==2,"Second keyboard receives the layout indicator");
                Native.SecondFails=true; Native.Language=0x0409; Tick();
                Expect(Field<KeyboardIndicators>("keyboards").Count==1 && Last==0x8006,"Failure of one keyboard preserves service on the other");

                Native.Logical=3; app.Dispose(); Expect(Last==0x8003,"Exit restores CURRENT logical state, not startup state");
            }
            CheckSessionTransitions();
            Console.WriteLine("PASS: "+checks+" lifecycle checks; simulated Windows events, no real LED writes.");
            return 0;
        } catch(Exception error) { Console.WriteLine("FAIL: "+error); return 1; }
    }
}
