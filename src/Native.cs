using System.Runtime.InteropServices;
namespace ProfileEkranow;

[StructLayout(LayoutKind.Sequential)] record struct Luid(uint Low, int High);
[StructLayout(LayoutKind.Sequential)] struct Rational { public uint Num, Den; public readonly double Value => Den == 0 ? 0 : (double)Num / Den; }

[StructLayout(LayoutKind.Sequential)] struct PathInfo
{
    public Luid SrcAdapter; public uint SrcId, SrcMode, SrcStatus;
    public Luid TgtAdapter; public uint TgtId, TgtMode, OutputTech, Rotation, Scaling; public Rational Refresh; public uint ScanLine; public int Available; public uint TgtStatus;
    public uint Flags;
}

[StructLayout(LayoutKind.Explicit, Size = 64)] struct ModeInfo
{
    [FieldOffset(0)] public uint Type; // 1 = source, 2 = target
    [FieldOffset(4)] public uint Id;
    [FieldOffset(8)] public Luid Adapter;
    [FieldOffset(16)] public uint Width;
    [FieldOffset(20)] public uint Height;
    [FieldOffset(24)] public uint PixelFormat;
    [FieldOffset(28)] public int X;
    [FieldOffset(32)] public int Y;
}

[StructLayout(LayoutKind.Sequential)] struct Header { public int Type; public uint Size; public Luid Adapter; public uint Id; }
[StructLayout(LayoutKind.Sequential)] unsafe struct TargetName { public Header H; public uint Flags, Tech; public ushort Mfg, Product; public uint Connector; public fixed char Friendly[64]; public fixed char Path[128]; }
[StructLayout(LayoutKind.Sequential)] unsafe struct SourceName { public Header H; public fixed char Gdi[32]; }
[StructLayout(LayoutKind.Sequential)] struct ColorInfo { public Header H; public uint Value, Encoding, Bits; }
[StructLayout(LayoutKind.Sequential)] struct ColorInfo2 { public Header H; public uint Value, Encoding, Bits, Mode; }
[StructLayout(LayoutKind.Sequential)] struct SetValue { public Header H; public int Value; }
[StructLayout(LayoutKind.Sequential)] struct DpiInfo { public Header H; public int Min, Cur, Max; }

static unsafe class Native
{
    public const uint None = 0xffffffff;
    public const uint AllPaths = 1, ActivePaths = 2;
    public const uint Validate = 0x40, Apply = 0x80, Supplied = 0x20, Save = 0x200, AllowChanges = 0x400;

    [DllImport("user32")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32")] static extern int QueryDisplayConfig(uint flags, ref uint np, [Out] PathInfo[] p, ref uint nm, [Out] ModeInfo[] m, IntPtr topology);
    [DllImport("user32")] static extern int SetDisplayConfig(uint np, PathInfo[] p, uint nm, ModeInfo[] m, uint flags);
    [DllImport("user32", EntryPoint = "SetDisplayConfig")] static extern int SetTopology(uint np, IntPtr p, uint nm, IntPtr m, uint flags);
    [DllImport("user32")] public static extern int DisplayConfigGetDeviceInfo(void* packet);
    [DllImport("user32")] public static extern int DisplayConfigSetDeviceInfo(void* packet);
    [DllImport("user32", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
    [DllImport("user32")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("kernel32")] public static extern bool AttachConsole(int pid);

    public static (PathInfo[] Paths, ModeInfo[] Modes) Query(uint flags)
    {
        for (int i = 0; ; i++)
        {
            int size = GetDisplayConfigBufferSizes(flags, out uint np, out uint nm);
            if (size == 50) return ([], []); // żaden ekran nie działa
            Check(size, "GetDisplayConfigBufferSizes");
            var p = new PathInfo[np]; var m = new ModeInfo[nm];
            int r = QueryDisplayConfig(flags, ref np, p, ref nm, m, IntPtr.Zero);
            if (r == 122 && i < 5) continue; // układ zmienił się między wywołaniami
            Check(r, "QueryDisplayConfig");
            return (p[..(int)np], m[..(int)nm]);
        }
    }

    public static int Set(PathInfo[] p, ModeInfo[] m, uint flags) => SetDisplayConfig((uint)p.Length, p, (uint)m.Length, m, flags);

    public static int Extend() => SetTopology(0, IntPtr.Zero, 0, IntPtr.Zero, Apply | 4);

    static void Check(int r, string what) { if (r != 0) throw new InvalidOperationException($"{what}: błąd {r}"); }
    public static Header Head<T>(int type, Luid adapter, uint id) where T : unmanaged => new() { Type = type, Size = (uint)sizeof(T), Adapter = adapter, Id = id };
}
