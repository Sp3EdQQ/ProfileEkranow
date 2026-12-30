using System.Text;
namespace ProfileEkranow;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 0 || args[0] == "--tray") return RunTray(hidden: args.Length > 0);
        if (!Console.IsOutputRedirected) Native.AttachConsole(-1);
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            switch (args[0])
            {
                case "--list":
                    foreach (var m in Displays.List())
                        Console.WriteLine($"{m.Id} [{m.Port}] {m.Name}: " + (m.Setting is { } s ? $"źródło {m.Source}, {s.Width}x{s.Height}@{s.Hz} poz {s.X},{s.Y} obrót {s.Rotation} skala {s.Scale}% hdr {s.Hdr?.ToString() ?? "brak"}" : "wyłączony"));
                    return 0;
                case "--status":
                    foreach (var p in Config.Load().Profiles)
                    { var d = Engine.Diff(p, Displays.List()); Console.WriteLine($"{p.Name}: {(d.Count == 0 ? "AKTYWNY" : string.Join("; ", d))}"); }
                    return 0;
                case "--validate":
                    int bad = 0;
                    foreach (var p in Config.Load().Profiles) { int r = Engine.Validate(p); Console.WriteLine($"{p.Name}: {(r == 0 ? "OK" : "błąd " + r)}"); if (r != 0) bad = 1; }
                    return bad;
                case "--apply": return Engine.Apply(Config.Load().Find(args[1])).Ok ? 0 : 1;
                case "--save": { var c = Config.Load(); c.Put(Engine.Capture(args[1], c.Profiles.FirstOrDefault(p => p.Name == args[1]))); c.Store(); return 0; }
                case "--import-dpm":
                    if (File.Exists(Config.File)) throw new InvalidOperationException("profiles.json już istnieje; import by go nadpisał.");
                    Config.ImportDpm().Store(); return 0;
                case "--selftest": return SelfTest.Run();
                default: Console.WriteLine("--tray | --list | --status | --validate | --apply NAZWA | --save NAZWA | --import-dpm | --selftest"); return 2;
            }
        }
        catch (Exception e) { Console.WriteLine("BŁĄD: " + e.Message); return 1; }
    }

    static int RunTray(bool hidden)
    {
        using var one = new Mutex(true, @"Local\ProfileEkranow.Tray", out bool first);
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\ProfileEkranow.Show");
        if (!first) { if (!hidden) show.Set(); return 0; } // apka już działa: pokaż jej okno

        System.Windows.Forms.Application.EnableVisualStyles();
        var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown, ThemeMode = System.Windows.ThemeMode.System };
        app.Startup += (_, _) =>
        {
            var tray = new Tray(hidden);
            ThreadPool.RegisterWaitForSingleObject(show, (_, _) => app.Dispatcher.BeginInvoke(tray.ShowWindow), null, -1, false);
        };
        return app.Run();
    }
}

static class SelfTest
{
    public static int Run()
    {
        int fail = 0;
        void Eq(string name, IEnumerable<uint> got, params uint[] want)
        { bool ok = got.SequenceEqual(want); if (!ok) fail++; Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}: {string.Join(",", got)}"); }
        uint[] all = [0, 1, 2, 3];
        // Kolejność: lewy Dell, LG, prawy Dell, TV
        Eq("30.12 po restarcie: prawy Dell zostaje na 3", Engine.AssignSources([(0, all), (1, all), (3, all)], new HashSet<uint> { 0, 1, 3 }), 0, 1, 3);
        Eq("z tego stanu na TV: bierze wolne 2", Engine.AssignSources([(null, all)], new HashSet<uint> { 0, 1, 3 }), 2);
        Eq("TV na 2 → trzy monitory omijają 2", Engine.AssignSources([(null, all), (null, all), (null, all)], new HashSet<uint> { 2 }), 0, 1, 3);
        Eq("TV+LG → trzy monitory, LG bez zmian", Engine.AssignSources([(null, all), (1, all), (null, all)], new HashSet<uint> { 1, 3 }), 0, 1, 2);
        Eq("cztery ekrany: zwalniany numer dopiero na końcu", Engine.AssignSources([(null, all), (null, all), (null, all), (null, all)], new HashSet<uint> { 0 }), 1, 2, 3, 0);

        LiveMonitor M(string id, string port, uint t) => new(id, port, id, default, t, 0, all, false, 0, 128, null);
        var live = new[] { M("DEL:A", "UID1", 1), M("DEL:A", "UID2", 2), M("GSM:B", "UID9", 3) };
        void T(string name, uint? got, uint? want) { if (got != want) fail++; Console.WriteLine($"{(got == want ? "ok  " : "FAIL")} {name}"); }
        T("bliźniaki rozróżnia port", Engine.Match(new() { Id = "DEL:A", Port = "UID2" }, live)?.Target, 2);
        T("inny kabel, ten sam monitor", Engine.Match(new() { Id = "GSM:B", Port = "UID1" }, live)?.Target, 3);
        T("nieznany monitor", Engine.Match(new() { Id = "XXX:1" }, live)?.Target, null);
        foreach (var (s, ok) in new[] { ("Ctrl+Alt+Shift+D1", true), ("Ctrl+Alt+Shift+F5", true), ("Ctrl+", false), ("Bzdura+1", false) })
            T("skrót " + s, Tray.ParseHotkey(s, out _, out _) ? 1u : 0, ok ? 1u : 0);
        Console.WriteLine(fail == 0 ? "WSZYSTKO OK" : $"BŁĘDY: {fail}");
        return fail;
    }
}
