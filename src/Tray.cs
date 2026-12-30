using System.Windows.Forms;
using Microsoft.Win32;
namespace ProfileEkranow;

/// Ikona w zasobniku, skróty klawiszowe i stan aplikacji. Okno jest tylko widokiem na ten obiekt.
class Tray
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "ProfileEkranow";
    readonly NotifyIcon icon;
    readonly HotkeyWindow hotkeys;
    MainWindow? window;
    bool paused;

    public Config Cfg { get; private set; } = new();
    public bool Busy { get; private set; }
    public HashSet<string> TakenHotkeys { get; } = []; // nazwy profili, których skrót zajmuje inny program
    public event Action? Changed;

    public Tray(bool hidden)
    {
        icon = new NotifyIcon { Icon = LoadIcon(), Text = "Profile ekranów", Visible = true, ContextMenuStrip = new ContextMenuStrip() };
        icon.ContextMenuStrip.Opening += (_, e) => { BuildMenu(); e.Cancel = false; };
        icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowWindow(); };
        icon.BalloonTipClicked += (_, _) => ShowWindow();
        hotkeys = new HotkeyWindow(i => { if (i < Cfg.Profiles.Count) _ = Switch(Cfg.Profiles[i]); });
        try { Cfg = Config.Load(); } catch (Exception e) { Log.Write("profiles.json: " + e.Message); Tell("Nie można wczytać profili", e.Message, ToolTipIcon.Error); }
        RegisterHotkeys();
        if (TakenHotkeys.Count > 0) Tell("Skróty zajęte przez inny program", string.Join("\n", TakenHotkeys), ToolTipIcon.Warning);
        // Po starcie Windows monitory mogą zgłaszać się z opóźnieniem, stąd dłuższe czekanie.
        if (hidden && Cfg.Profiles.FirstOrDefault(p => p.Name == Cfg.StartupProfile) is { } sp) _ = Switch(sp, 20000);
        if (!hidden) ShowWindow();
    }

    static System.Drawing.Icon LoadIcon()
    {
        using var s = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/ikona.ico"))!.Stream;
        return new System.Drawing.Icon(s, SystemInformation.SmallIconSize);
    }

    public void ShowWindow()
    {
        if (window == null) { window = new MainWindow(this); window.Closed += (_, _) => window = null; window.Show(); }
        if (window.WindowState == System.Windows.WindowState.Minimized) window.WindowState = System.Windows.WindowState.Normal;
        window.Activate();
    }

    public void RegisterHotkeys()
    {
        if (paused) return;
        hotkeys.Clear(); TakenHotkeys.Clear();
        for (int i = 0; i < Cfg.Profiles.Count; i++)
            if (Cfg.Profiles[i].Hotkey is { } h && !(ParseHotkey(h, out var mods, out var key) && hotkeys.Register(i, mods, key))) TakenHotkeys.Add(Cfg.Profiles[i].Name);
        if (TakenHotkeys.Count > 0) Log.Write("Skróty zajęte lub błędne: " + string.Join(", ", TakenHotkeys));
    }
    /// Na czas wpisywania skrótu w oknie; inaczej naciśnięcie istniejącego skrótu przełączyłoby ekrany.
    public void PauseHotkeys() { paused = true; hotkeys.Clear(); }
    public void ResumeHotkeys() { paused = false; RegisterHotkeys(); }

    public void Save() { Cfg.Store(); RegisterHotkeys(); Changed?.Invoke(); }

    public async Task<ApplyResult?> Switch(Profile p, int wait = 3000)
    {
        if (Busy) return null;
        Busy = true; Changed?.Invoke();
        ApplyResult r;
        try { r = await Task.Run(() => Engine.Apply(p, wait)); } finally { Busy = false; }
        if (window is { IsActive: true }) window.ShowResult(p, r);
        else if (!r.Ok) Tell($"Profil „{p.Name}” nie w pełni włączony", string.Join("\n", r.Problems), ToolTipIcon.Warning);
        Changed?.Invoke();
        return r;
    }

    void BuildMenu()
    {
        var m = icon.ContextMenuStrip!.Items; m.Clear();
        List<LiveMonitor> live; try { live = Displays.List(); } catch { live = []; }
        foreach (var p in Cfg.Profiles)
            m.Add(new ToolStripMenuItem(p.Name.Replace("&", "&&"), null, (_, _) => _ = Switch(p)) { Checked = live.Count > 0 && Engine.Diff(p, live).Count == 0, ShortcutKeyDisplayString = Pretty(p.Hotkey), Enabled = !Busy });
        if (Cfg.Profiles.Count > 0) m.Add(new ToolStripSeparator());
        m.Add("Otwórz okno", null, (_, _) => ShowWindow());
        m.Add("Zakończ", null, (_, _) => { icon.Visible = false; hotkeys.Clear(); System.Windows.Application.Current.Shutdown(); });
    }

    void Tell(string title, string text, ToolTipIcon i) => icon.ShowBalloonTip(6000, title, text == "" ? " " : text, i);

    public static bool Autostart
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue(RunName) is string s && s.Contains(Environment.ProcessPath!, StringComparison.OrdinalIgnoreCase); }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) k.SetValue(RunName, $"\"{Environment.ProcessPath}\" --tray"); else k.DeleteValue(RunName, false);
        }
    }

    public static string Pretty(string? h) => h == null ? "" : System.Text.RegularExpressions.Regex.Replace(h, @"\+D(\d)$", "+$1").Replace("+", " + ");

    public static bool ParseHotkey(string text, out uint mods, out uint key)
    {
        mods = 0x4000; key = 0; // MOD_NOREPEAT
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        foreach (var p in parts[..^1])
            switch (p.ToLowerInvariant()) { case "alt": mods |= 1; break; case "ctrl" or "control": mods |= 2; break; case "shift": mods |= 4; break; case "win": mods |= 8; break; default: return false; }
        var last = parts[^1]; if (last.Length == 1 && char.IsDigit(last[0])) last = "D" + last;
        if (last == "" || !Enum.TryParse<Keys>(last, true, out var k)) return false;
        key = (uint)k; return true;
    }

    sealed class HotkeyWindow : NativeWindow
    {
        readonly Action<int> pressed; readonly List<int> ids = [];
        public HotkeyWindow(Action<int> pressed) { this.pressed = pressed; CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); }
        public bool Register(int id, uint mods, uint key) { if (!Native.RegisterHotKey(Handle, id, mods, key)) return false; ids.Add(id); return true; }
        public void Clear() { foreach (var i in ids) Native.UnregisterHotKey(Handle, i); ids.Clear(); }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x312) pressed((int)m.WParam); base.WndProc(ref m); }
    }
}
