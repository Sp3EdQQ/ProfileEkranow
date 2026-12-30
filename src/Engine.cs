namespace ProfileEkranow;

record ApplyResult(bool Ok, List<string> Problems);
enum Kind { Missing, Off, Layout, Look }
record Problem(Kind Kind, string Text) { public override string ToString() => Text; }

static class Engine
{
    /// Dopasowanie po EDID. Port rozstrzyga tylko przy dwóch monitorach o tym samym Id.
    public static LiveMonitor? Match(MonitorSetting s, IEnumerable<LiveMonitor> live)
    {
        var c = live.Where(m => m.Id == s.Id).ToList();
        return c.Count <= 1 ? c.FirstOrDefault() : c.FirstOrDefault(m => m.Port == s.Port);
    }

    /// Działający monitor zawsze zostaje na swoim numerze źródła; włączany dostaje najpierw numer, którego nikt teraz nie używa.
    /// Przenoszenie działającego monitora na inny numer Windows odrzuca błędem 87.
    public static uint[] AssignSources(IReadOnlyList<(uint? Current, uint[] Allowed)> wanted, IReadOnlySet<uint> inUse)
    {
        var taken = wanted.Where(w => w.Current != null).Select(w => w.Current!.Value).ToHashSet();
        return wanted.Select(w =>
        {
            if (w.Current is { } c) return c;
            var free = w.Allowed.Where(s => !taken.Contains(s)).OrderBy(inUse.Contains).ThenBy(s => s).ToList();
            if (free.Count == 0) throw new InvalidOperationException("Karta graficzna nie ma wolnego wyjścia dla kolejnego monitora.");
            taken.Add(free[0]); return free[0];
        }).ToArray();
    }

    static (PathInfo[], ModeInfo[]) Build(List<(MonitorSetting S, LiveMonitor L)> pairs, List<LiveMonitor> live)
    {
        // Główny monitor to ten w (0,0). Gdy go nie ma, przesuwamy resztę.
        var origin = pairs.Any(p => p.S.X == 0 && p.S.Y == 0) ? (X: 0, Y: 0) : (pairs[0].S.X, pairs[0].S.Y);
        var src = AssignSources(pairs.Select(p => (p.L.Active ? (uint?)p.L.Source : null, p.L.Sources)).ToList(), live.Where(m => m.Active).Select(m => m.Source).ToHashSet());
        var paths = new PathInfo[pairs.Count]; var modes = new ModeInfo[pairs.Count];
        for (int i = 0; i < pairs.Count; i++)
        {
            var (s, l) = pairs[i];
            var (w, h) = s.Rotation is 90 or 270 ? (s.Height, s.Width) : (s.Width, s.Height); // CCD chce rozmiaru sprzed obrotu
            modes[i] = new ModeInfo { Type = 1, Id = src[i], Adapter = l.Adapter, Width = (uint)w, Height = (uint)h, PixelFormat = 4, X = s.X - origin.X, Y = s.Y - origin.Y };
            paths[i] = new PathInfo
            {
                SrcAdapter = l.Adapter, SrcId = src[i], SrcMode = (uint)i, TgtAdapter = l.Adapter, TgtId = l.Target, TgtMode = Native.None, OutputTech = l.OutputTech,
                Rotation = (uint)(s.Rotation / 90 + 1), Scaling = l.Scaling, Refresh = new Rational { Num = (uint)Math.Round(s.Hz * 1000), Den = 1000 }, ScanLine = 1, Available = 1, Flags = 1
            };
        }
        return (paths, modes);
    }

    static List<(MonitorSetting S, LiveMonitor L)> Pair(Profile p, List<LiveMonitor> live) =>
        p.Monitors.Select(s => (S: s, L: Match(s, live))).Where(x => x.L != null).Select(x => (x.S, x.L!)).ToList();

    /// Pyta Windows, czy profil da się zastosować. Niczego nie zmienia.
    public static int Validate(Profile p)
    {
        var live = Displays.List(); var (paths, modes) = Build(Pair(p, live), live);
        return Native.Set(paths, modes, Native.Validate | Native.Supplied | Native.AllowChanges);
    }

    /// Różnice między profilem a tym, co naprawdę jest na ekranach. Pusta lista = profil aktywny.
    public static List<Problem> Diff(Profile p, List<LiveMonitor> live)
    {
        var d = new List<Problem>();
        foreach (var s in p.Monitors)
        {
            void Add(Kind k, string text) => d.Add(new(k, $"{s.Name}: {text}"));
            if (Match(s, live) is not { } l) { Add(Kind.Missing, "niepodłączony"); continue; }
            if (l.Setting is not { } n) { Add(Kind.Off, "wyłączony"); continue; }
            if ((n.Width, n.Height) != (s.Width, s.Height)) Add(Kind.Layout, $"{n.Width}x{n.Height} zamiast {s.Width}x{s.Height}");
            if (Math.Abs(n.Hz - s.Hz) > 1) Add(Kind.Layout, $"{n.Hz} Hz zamiast {s.Hz}");
            if (n.Rotation != s.Rotation) Add(Kind.Layout, $"obrót {n.Rotation}° zamiast {s.Rotation}°");
            if ((n.X, n.Y) != (s.X, s.Y)) Add(Kind.Layout, $"pozycja {n.X},{n.Y} zamiast {s.X},{s.Y}");
            if (s.Scale != 0 && n.Scale != s.Scale) Add(Kind.Look, $"skala {n.Scale}% zamiast {s.Scale}%");
            if (s.Hdr != null && n.Hdr != null && n.Hdr != s.Hdr) Add(Kind.Look, $"HDR {(n.Hdr == true ? "włączony" : "wyłączony")}");
        }
        foreach (var l in live.Where(l => l.Active && !p.Monitors.Any(s => Match(s, live) == l))) d.Add(new(Kind.Layout, $"{l.Name}: powinien być wyłączony"));
        return d;
    }

    public static ApplyResult Apply(Profile p, int waitForMonitorsMs = 3000)
    {
        using var mutex = new Mutex(false, @"Local\ProfileEkranow.Apply");
        try { if (!mutex.WaitOne(30000)) return new(false, ["Inne przełączanie jeszcze trwa."]); } catch (AbandonedMutexException) { }
        try { return ApplyLocked(p, waitForMonitorsMs); }
        catch (Exception e) { Log.Write("BŁĄD: " + e); return new(false, [e.Message]); }
        finally { mutex.ReleaseMutex(); }
    }

    const uint Go = Native.Apply | Native.Supplied | Native.AllowChanges;

    static ApplyResult ApplyLocked(Profile p, int waitMs)
    {
        Log.Write($"Profil „{p.Name}”: start");
        var until = Environment.TickCount64 + waitMs;
        var live = Displays.List();
        while (p.Monitors.Any(s => Match(s, live) == null) && Environment.TickCount64 < until) { Thread.Sleep(500); live = Displays.List(); }
        if (Pair(p, live).Count == 0) return new(false, ["Żaden monitor z tego profilu nie jest podłączony."]);

        var before = Native.Query(Native.ActivePaths);
        try
        {
            if (SwitchLayout(p, ref live) is { } error)
            {
                Restore(before);
                Log.Write("  " + error);
                return new(false, [error, "Przywrócono poprzedni układ."]);
            }
        }
        catch { Restore(before); throw; }

        for (int attempt = 0; attempt < 3; attempt++)
        {
            bool changed = false;
            foreach (var (s, l) in Pair(p, live))
            {
                if (l.Setting is not { } n) continue;
                if (s.Hdr is { } h && n.Hdr is { } nh && nh != h) { Log.Write($"  HDR {s.Name} → {h} = {Displays.SetHdr(l, h)}"); changed = true; }
                if (s.Scale != 0 && n.Scale != s.Scale) { Log.Write($"  skala {s.Name} → {s.Scale}% = {Displays.SetScale(l, s.Scale)}"); changed = true; }
            }
            if (!changed) break;
            Thread.Sleep(700); live = Displays.List();
        }

        var problems = Diff(p, live).Select(d => d.Text).ToList();
        // Wyjście audio telewizora pojawia się dopiero chwilę po włączeniu obrazu.
        foreach (var a in new[] { p.Playback, p.Capture })
            if (a != null && !Audio.SetDefault(a, 8000)) problems.Add($"Dźwięk: brak urządzenia {a.Name}");
        Log.Write($"Profil „{p.Name}”: " + (problems.Count == 0 ? "OK" : string.Join("; ", problems)));
        return new(problems.Count == 0, problems);
    }

    /// null = układ ustawiony, inaczej opis błędu.
    static string? SwitchLayout(Profile p, ref List<LiveMonitor> live)
    {
        bool Done(List<LiveMonitor> l) => Diff(p, l).All(d => d.Kind is Kind.Missing or Kind.Look);
        bool AllOn(List<LiveMonitor> l) => Diff(p, l).All(d => d.Kind != Kind.Off);
        if (Done(live)) return null;

        // Gdy żaden z docelowych ekranów jeszcze nie działa (np. monitory → TV), jeden obecny zostaje włączony,
        // dopóki nowy naprawdę się nie zapali. Inaczej uśpiony telewizor zostawia komputer bez obrazu.
        if (Pair(p, live).All(x => !x.L.Active) && live.Where(m => m.Setting != null).OrderBy(m => Math.Abs(m.Setting!.X) + Math.Abs(m.Setting.Y)).FirstOrDefault() is { } anchor)
        {
            var pairs = Pair(p, live);
            var right = pairs.Max(x => x.S.X + x.S.Width);
            pairs.Add((anchor.Setting! with { X = right, Y = 0 }, anchor));
            if (Try("włączam obok obecnego", pairs, ref live, AllOn) is var c && !AllOn(live)) return NotLit(p, live, c);
        }
        int code = 0;
        for (int attempt = 1; attempt <= 2 && !Done(live); attempt++) code = Try($"próba {attempt}", Pair(p, live), ref live, Done);
        if (!AllOn(live)) return NotLit(p, live, code);
        return code == 0 || Done(live) ? null : $"Windows odrzucił układ (błąd {code}).";
    }

    static string NotLit(Profile p, List<LiveMonitor> live, int code) =>
        $"Nie zapalił się: {string.Join(", ", p.Monitors.Where(s => Match(s, live) is { Active: false }).Select(s => s.Name))}. Sprawdź, czy jest włączony{(code == 0 ? "" : $" (błąd {code})")}.";

    static int Try(string what, List<(MonitorSetting S, LiveMonitor L)> pairs, ref List<LiveMonitor> live, Func<List<LiveMonitor>, bool> ok)
    {
        var (paths, modes) = Build(pairs, live);
        int code = Native.Set(paths, modes, Go | Native.Save);
        Log.Write($"  {what}: " + string.Join(", ", pairs.Select((x, i) => $"{x.S.Name}→źródło {paths[i].SrcId}")) + $" = {code}");
        // Układ musi być dobry w dwóch odczytach z rzędu: Windows potrafi go przyjąć i zaraz zgubić ekran, który nie odpowiada.
        for (int i = 0, good = 0; i < 8 && good < 2; i++) { Thread.Sleep(400); live = Displays.List(); good = ok(live) ? good + 1 : 0; }
        return code;
    }

    static void Restore((PathInfo[] Paths, ModeInfo[] Modes) before)
    {
        for (int i = 0; i < 4; i++)
        {
            // Ostatnia deska ratunku: „Rozszerz”, czyli to samo co Win+P.
            int r = i < 2 ? Native.Set(before.Paths, before.Modes, Go | Native.Save) : Native.Extend();
            Thread.Sleep(1200);
            int on = Displays.List().Count(m => m.Active);
            Log.Write($"  przywracanie{(i < 2 ? "" : " (Rozszerz)")} = {r}, działa ekranów: {on}");
            if (on >= (i < 2 ? before.Paths.Length : 1)) return;
        }
    }

    public static Profile Capture(string name, Profile? old) => new()
    {
        Name = name, Hotkey = old?.Hotkey,
        Monitors = Displays.List().Where(m => m.Setting != null).Select(m => m.Setting!).OrderBy(m => m.X).ToList(),
        Playback = Audio.GetDefault(0), Capture = Audio.GetDefault(1)
    };
}
