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
            Console.WriteLine("PASS: "+checks+" lifecycle checks; simulated Windows events, no real LED writes.");
            return 0;
        } catch(Exception error) { Console.WriteLine("FAIL: "+error); return 1; }
    }
}
