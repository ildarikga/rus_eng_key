// KeyboardClass LED mask: Scroll=1, Num=2, Caps=4.
// Preserve device-specific bits; only Scroll LED differs from logical toggles.
internal static class IndicatorFlags
{
    internal static ushort Compose(ushort deviceFlags, int logicalFlags, bool scroll)
    {
        return (ushort)((deviceFlags & ~7) | (logicalFlags & 6) | (scroll ? 1 : 0));
    }
}
