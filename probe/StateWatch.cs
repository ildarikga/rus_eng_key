using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Read-only observation: active layout and the three logical Lock states.
class StateWatch
{
    [DllImport("user32.dll")] static extern short GetKeyState(int key);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
    [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);
    static int Flags() { return (GetKeyState(0x91)&1)|((GetKeyState(0x90)&1)<<1)|((GetKeyState(0x14)&1)<<2); }
    [STAThread] static void Main() {
        var timer=new Timer(); timer.Interval=100;
        var stop=DateTime.UtcNow.AddSeconds(90);
        string last=null;
        timer.Tick+=delegate {
            uint pid;
            uint thread=GetWindowThreadProcessId(GetForegroundWindow(),out pid);
            long layout=thread==0 ? 0 : GetKeyboardLayout(thread).ToInt64();
            string state=String.Format("layout={0:X8} Scroll={1} Num={2} Caps={3}",layout,Flags()&1,(Flags()>>1)&1,(Flags()>>2)&1);
            if(last!=state) { Console.WriteLine("{0:HH:mm:ss.fff} {1}",DateTime.Now,state); last=state; }
            if(DateTime.UtcNow>=stop) Application.ExitThread();
        };
        timer.Start();
        Console.WriteLine("Read-only StateWatch, 90 seconds. No LED writes and no injected input.");
        Application.Run();
        timer.Dispose();
    }
}
