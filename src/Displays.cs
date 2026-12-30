using System.Text;
using Microsoft.Win32;
namespace ProfileEkranow;

/// Podłączony monitor. Adapter/Target/Source są ważne tylko do następnej zmiany układu - nigdy ich nie zapisujemy.
record LiveMonitor(string Id, string Port, string Name, Luid Adapter, uint Target, uint OutputTech, uint[] Sources, bool Active, uint Source, uint Scaling, MonitorSetting? Setting);

static unsafe class Displays
{
    static readonly int[] Scales = [100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500];

    public static List<LiveMonitor> List()
    {
        var (all, _) = Native.Query(Native.AllPaths);
        var (act, modes) = Native.Query(Native.ActivePaths);
        var result = new List<LiveMonitor>();
        foreach (var g in all.Where(p => p.Available != 0).GroupBy(p => (p.TgtAdapter, p.TgtId)))
        {
            var n = new TargetName { H = Native.Head<TargetName>(2, g.Key.TgtAdapter, g.Key.TgtId) };
            if (Native.DisplayConfigGetDeviceInfo(&n) != 0) continue;
            var parts = new string(n.Path).Split('#'); // \\?\DISPLAY#GSM5BD3#5&29b511fe&0&UID176390#{...}
            if (parts.Length < 3) continue;
            string id = $"{parts[1]}:{Serial(parts[1], parts[2])}", port = parts[2][(parts[2].LastIndexOf('&') + 1)..], name = new string(n.Friendly);
            if (name == "") name = parts[1];
            int i = Array.FindIndex(act, p => p.TgtAdapter == g.Key.TgtAdapter && p.TgtId == g.Key.TgtId);
            MonitorSetting? s = null;
            if (i >= 0 && act[i].SrcMode != Native.None)
            {
                var m = modes[act[i].SrcMode];
                if (act[i].Rotation is 2 or 4) (m.Width, m.Height) = (m.Height, m.Width); // CCD podaje rozmiar sprzed obrotu
                s = new MonitorSetting
                {
                    Id = id, Port = port, Name = name, Width = (int)m.Width, Height = (int)m.Height, X = m.X, Y = m.Y, Hz = Math.Round(act[i].Refresh.Value, 3),
                    Rotation = ((int)act[i].Rotation - 1) * 90, Scale = GetScale(act[i].SrcAdapter, act[i].SrcId), Hdr = GetHdr(g.Key.TgtAdapter, g.Key.TgtId)
                };
            }
            result.Add(new(id, port, name, g.Key.TgtAdapter, g.Key.TgtId, g.First().OutputTech, g.Select(p => p.SrcId).Distinct().Order().ToArray(),
                i >= 0, i >= 0 ? act[i].SrcId : Native.None, i >= 0 ? act[i].Scaling : 128, s));
        }
        return result;
    }

    static string Serial(string model, string instance)
    {
        using var k = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{model}\{instance}\Device Parameters");
        if (k?.GetValue("EDID") is not byte[] { Length: >= 128 } e) return "?";
        for (int o = 54; o <= 108; o += 18)
            if (e[o] == 0 && e[o + 1] == 0 && e[o + 3] == 0xFF && Encoding.ASCII.GetString(e, o + 5, 13).Split('\n')[0].Trim() is { Length: > 0 } s) return s;
        return BitConverter.ToUInt32(e, 12).ToString();
    }

    static int GetScale(Luid adapter, uint source)
    {
        var d = new DpiInfo { H = Native.Head<DpiInfo>(-3, adapter, source) };
        if (Native.DisplayConfigGetDeviceInfo(&d) != 0) return 0;
        int i = -d.Min + Math.Clamp(d.Cur, d.Min, d.Max);
        return i >= 0 && i < Scales.Length ? Scales[i] : 0;
    }

    public static int SetScale(LiveMonitor m, int percent)
    {
        var d = new DpiInfo { H = Native.Head<DpiInfo>(-3, m.Adapter, m.Source) };
        int r = Native.DisplayConfigGetDeviceInfo(&d); if (r != 0) return r;
        int i = Array.IndexOf(Scales, percent); if (i < 0 || i + d.Min > d.Max) return 87;
        var s = new SetValue { H = Native.Head<SetValue>(-4, m.Adapter, m.Source), Value = i + d.Min };
        return Native.DisplayConfigSetDeviceInfo(&s);
    }

    /// null = monitor nie obsługuje HDR
    static bool? GetHdr(Luid adapter, uint target)
    {
        var c2 = new ColorInfo2 { H = Native.Head<ColorInfo2>(15, adapter, target) }; // Windows 11 24H2+: odróżnia HDR od szerokiej palety
        if (Native.DisplayConfigGetDeviceInfo(&c2) == 0) return (c2.Value & 0x10) == 0 ? null : (c2.Value & 0x20) != 0;
        var c = new ColorInfo { H = Native.Head<ColorInfo>(9, adapter, target) };
        return Native.DisplayConfigGetDeviceInfo(&c) != 0 || (c.Value & 1) == 0 ? null : (c.Value & 2) != 0;
    }

    public static int SetHdr(LiveMonitor m, bool on)
    {
        var s = new SetValue { H = Native.Head<SetValue>(16, m.Adapter, m.Target), Value = on ? 1 : 0 };
        int r = Native.DisplayConfigSetDeviceInfo(&s); if (r == 0) return 0;
        s.H.Type = 10;
        return Native.DisplayConfigSetDeviceInfo(&s);
    }
}
