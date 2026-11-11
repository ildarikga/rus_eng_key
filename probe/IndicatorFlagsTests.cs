using System;
class IndicatorFlagsTests
{
    static void Main()
    {
        int checkedCases=0;
        foreach(ushort device in new ushort[] {0,7,8,0x4000,0x8000,0xFFFF})
        for(int logical=0;logical<8;logical++)
        foreach(bool scroll in new bool[] {false,true}) {
            ushort result=IndicatorFlags.Compose(device,logical,scroll);
            if((result & 6)!=(logical & 6)) throw new Exception("Num/Caps overwritten");
            if((result & 1)!=(scroll ? 1 : 0)) throw new Exception("Scroll LED incorrect");
            if((result & ~7)!=(device & ~7)) throw new Exception("Other device bits overwritten");
            ushort restored=IndicatorFlags.Compose(device,logical,(logical & 1)!=0);
            if((restored & 7)!=logical) throw new Exception("Restore does not follow current logical toggles");
            checkedCases++;
        }
        Console.WriteLine("PASS: {0} cases; Num/Caps preserved, Scroll selected, other bits preserved, restore matches logical state.",checkedCases);
    }
}
