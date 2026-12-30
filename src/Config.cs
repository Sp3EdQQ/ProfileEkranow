using System.Text.Encodings.Web;
using System.Text.Json;
namespace ProfileEkranow;

/// Monitor w profilu. Id pochodzi z EDID, więc nie zależy od numeru DISPLAYn ani restartu.
record MonitorSetting
{
    public required string Id { get; init; }
    public string Port { get; init; } = "";      // tylko do rozróżnienia dwóch identycznych monitorów
    public string Name { get; init; } = "";
    public int Width { get; init; }
    public int Height { get; init; }
    public double Hz { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
    public int Rotation { get; init; }           // stopnie: 0, 90, 180, 270
    public int Scale { get; init; }              // procenty, 0 = nie zmieniaj
    public bool? Hdr { get; init; }              // null = nie zmieniaj
}
record AudioDevice(string Id, string Name);
record Profile
{
    public required string Name { get; init; }
    public string? Hotkey { get; init; }
    public AudioDevice? Playback { get; init; }
    public AudioDevice? Capture { get; init; }
    public required List<MonitorSetting> Monitors { get; init; }
}
class Config
{
    public string? StartupProfile { get; set; }
    public List<Profile> Profiles { get; set; } = [];

    public static string Dir => AppContext.BaseDirectory;
    public static string File => Path.Combine(Dir, "profiles.json");
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static Config Load() => System.IO.File.Exists(File) ? JsonSerializer.Deserialize<Config>(System.IO.File.ReadAllText(File), Json)! : new();
    public void Store()
    {
        var tmp = File + ".tmp";
        System.IO.File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        System.IO.File.Move(tmp, File, true);
    }
    public Profile Find(string name) => Profiles.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"Nie ma profilu „{name}”.");
    public string FreeName(string wanted)
    {
        for (int i = 1; ; i++) { var n = i == 1 ? wanted : $"{wanted} {i}"; if (!Profiles.Any(p => p.Name.Equals(n, StringComparison.OrdinalIgnoreCase))) return n; }
    }
    /// Podmienia profil na zmienioną wersję i pilnuje, żeby profil startowy poszedł za nową nazwą.
    public void Replace(Profile old, Profile now)
    {
        Profiles[Profiles.IndexOf(old)] = now;
        if (StartupProfile == old.Name) StartupProfile = now.Name;
    }
    public void Remove(Profile p) { Profiles.Remove(p); if (StartupProfile == p.Name) StartupProfile = null; }
    public void Put(Profile p)
    {
        int i = Profiles.FindIndex(x => x.Name.Equals(p.Name, StringComparison.OrdinalIgnoreCase));
        if (i < 0) Profiles.Add(p); else Profiles[i] = p;
    }

    /// Import profili z Display Profile Managera (tylko odczyt).
    public static Config ImportDpm()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DisplayProfileManager");
        var cfg = new Config();
        using var settings = JsonDocument.Parse(System.IO.File.ReadAllText(Path.Combine(root, "settings.json")));
        var startId = settings.RootElement.GetProperty("startupProfileId").GetString();
        foreach (var f in Directory.GetFiles(Path.Combine(root, "Profiles"), "*.dpm"))
        {
            using var doc = JsonDocument.Parse(System.IO.File.ReadAllText(f)); var r = doc.RootElement;
            string S(JsonElement e, string k) => e.GetProperty(k).GetString() ?? "";
            var au = r.GetProperty("audioSettings");
            AudioDevice? Dev(string flag, string id, string name, string prefix) =>
                au.GetProperty(flag).GetBoolean() && S(au, id) != "" ? new(prefix + "{" + S(au, id) + "}", S(au, name)) : null;
            var hk = r.GetProperty("hotkeyConfig");
            var mons = r.GetProperty("displaySettings").EnumerateArray().Where(d => d.GetProperty("isEnabled").GetBoolean()).Select(d =>
            {
                var target = d.GetProperty("targetId").GetInt32();
                var live = Displays.List().FirstOrDefault(m => m.Port == "UID" + target) ?? throw new InvalidOperationException($"Monitor {S(d, "readableDeviceName")} nie jest podłączony.");
                var serial = S(d, "serialNumberID");
                if (!live.Id.EndsWith(":" + serial)) throw new InvalidOperationException($"Numer seryjny {serial} nie pasuje do {live.Id}.");
                return new MonitorSetting
                {
                    Id = live.Id, Port = live.Port, Name = live.Name,
                    Width = d.GetProperty("width").GetInt32(), Height = d.GetProperty("height").GetInt32(), Hz = d.GetProperty("frequency").GetDouble(),
                    X = d.GetProperty("displayPositionX").GetInt32(), Y = d.GetProperty("displayPositionY").GetInt32(),
                    Rotation = (d.GetProperty("rotation").GetInt32() - 1) * 90, Scale = d.GetProperty("dpiScaling").GetInt32(),
                    Hdr = d.GetProperty("isHdrSupported").GetBoolean() ? d.GetProperty("isHdrEnabled").GetBoolean() : null
                };
            }).ToList();
            cfg.Profiles.Add(new Profile
            {
                Name = S(r, "name"), Monitors = mons,
                Hotkey = hk.GetProperty("IsEnabled").GetBoolean() ? S(hk, "ModifierKeys").Replace("Alt, Control, Shift", "Ctrl+Alt+Shift").Replace(", ", "+") + "+" + S(hk, "Key") : null,
                Playback = Dev("applyPlaybackDevice", "defaultPlaybackDeviceId", "playbackDeviceName", "{0.0.0.00000000}."),
                Capture = Dev("applyCaptureDevice", "defaultCaptureDeviceId", "captureDeviceName", "{0.0.1.00000000}.")
            });
            if (S(r, "id") == startId) cfg.StartupProfile = S(r, "name");
        }
        cfg.Profiles.Sort((a, b) => string.CompareOrdinal(a.Hotkey ?? "~", b.Hotkey ?? "~"));
        return cfg;
    }
}

static class Log
{
    static readonly object Gate = new();
    static string LogFile => Path.Combine(Config.Dir, "log.txt");
    public static void Write(string s)
    {
        lock (Gate)
        {
            Console.WriteLine(s);
            try
            {
                if (new FileInfo(LogFile) is { Exists: true, Length: > 1_000_000 }) File.Move(LogFile, LogFile + ".old", true);
                File.AppendAllText(LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {s}\r\n");
            }
            catch (IOException) { } // log nie może zablokować przełączania ekranów
        }
    }
}
