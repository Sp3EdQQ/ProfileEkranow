using System.Runtime.InteropServices;
namespace ProfileEkranow;

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceEnumerator
{
    [PreserveSig] int EnumAudioEndpoints(int flow, int states, out IMMDeviceCollection devices);
    [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
}
[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceCollection { [PreserveSig] int GetCount(out int n); [PreserveSig] int Item(int i, out IMMDevice device); }
[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDevice
{
    [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, out IntPtr o);
    [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
    [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
}
[StructLayout(LayoutKind.Sequential)] struct PropKey { public Guid Fmt; public int Pid; }
[StructLayout(LayoutKind.Sequential)] struct PropVariant { public ushort Type, R1, R2, R3; public IntPtr P1, P2; }
[ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPropertyStore { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetAt(int i, out PropKey k); [PreserveSig] int GetValue(ref PropKey k, out PropVariant v); }

// Nieudokumentowany interfejs, którego używa panel dźwięku; jedyny sposób na zmianę domyślnego urządzenia.
[ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPolicyConfig
{
    void M1(); void M2(); void M3(); void M4(); void M5(); void M6(); void M7(); void M8(); void M9(); void M10();
    [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
}

static class Audio
{
    [DllImport("ole32")] static extern int PropVariantClear(ref PropVariant v);
    static T Create<T>(string clsid) => (T)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid(clsid))!)!;
    static IMMDeviceEnumerator Enumerator() => Create<IMMDeviceEnumerator>("BCDE0395-E52F-467C-8E3D-C4579291692E");

    static AudioDevice Describe(IMMDevice d)
    {
        d.GetId(out var id); var name = "";
        if (d.OpenPropertyStore(0, out var store) == 0)
        {
            var key = new PropKey { Fmt = new("a45c254e-df1c-4efd-8020-67d146a850e0"), Pid = 14 };
            if (store.GetValue(ref key, out var v) == 0) { name = v.Type == 31 ? Marshal.PtrToStringUni(v.P1) ?? "" : ""; PropVariantClear(ref v); }
        }
        return new(id, name);
    }

    public static AudioDevice? GetDefault(int flow) => Enumerator().GetDefaultAudioEndpoint(flow, 0, out var d) == 0 ? Describe(d) : null;

    public static List<AudioDevice> Active(int flow)
    {
        var list = new List<AudioDevice>();
        if (Enumerator().EnumAudioEndpoints(flow, 1, out var c) != 0) return list;
        c.GetCount(out int n);
        for (int i = 0; i < n; i++) if (c.Item(i, out var d) == 0) list.Add(Describe(d));
        return list;
    }

    public static bool SetDefault(AudioDevice want, int waitMs)
    {
        int flow = want.Id.StartsWith("{0.0.1.") ? 1 : 0;
        var until = Environment.TickCount64 + waitMs;
        while (true)
        {
            var act = Active(flow);
            var dev = act.FirstOrDefault(a => a.Id.Equals(want.Id, StringComparison.OrdinalIgnoreCase)) ?? act.FirstOrDefault(a => a.Name == want.Name);
            if (dev != null)
            {
                if (GetDefault(flow)?.Id == dev.Id) return true;
                var pc = Create<IPolicyConfig>("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9");
                for (int role = 0; role < 3; role++) pc.SetDefaultEndpoint(dev.Id, role);
                if (GetDefault(flow)?.Id == dev.Id) { Log.Write($"  dźwięk → {dev.Name}"); return true; }
            }
            if (Environment.TickCount64 >= until) return false;
            Thread.Sleep(500);
        }
    }
}
