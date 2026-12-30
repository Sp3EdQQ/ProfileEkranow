using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
namespace ProfileEkranow;

partial class MainWindow : Window
{
    record Row(Profile Profile, string Name, string Sub);
    record AudioRow(AudioDevice? Device, string Text);

    readonly Tray app;
    List<LiveMonitor> live = [];
    bool loading;

    Profile? Selected => (List.SelectedItem as Row)?.Profile;

    public MainWindow(Tray app)
    {
        this.app = app;
        InitializeComponent();
        app.Changed += Refresh;
        SystemEvents.DisplaySettingsChanged += OnDisplays;
        Activated += (_, _) => { if (!app.Busy) Refresh(); };
        Closed += (_, _) => { app.Changed -= Refresh; SystemEvents.DisplaySettingsChanged -= OnDisplays; app.ResumeHotkeys(); };
        Refresh();
    }

    void OnDisplays(object? s, EventArgs e) => Dispatcher.BeginInvoke(() => { if (!app.Busy) Refresh(); });

    void Refresh() => Refresh(Selected?.Name);
    void Refresh(string? select)
    {
        if (!app.Busy) try { live = Displays.List(); } catch (InvalidOperationException) { } // układ właśnie się zmienia; przyjdzie kolejne zdarzenie
        loading = true;
        var rows = app.Cfg.Profiles.Select(p => new Row(p, p.Name, string.Join("  ·  ", new[] { IsOn(p) ? "Włączony" : "", Tray.Pretty(p.Hotkey) }.Where(x => x != "")) is { Length: > 0 } s ? s : "Bez skrótu")).ToList();
        List.ItemsSource = rows;
        List.SelectedItem = rows.FirstOrDefault(r => r.Name == select) ?? rows.FirstOrDefault(r => IsOn(r.Profile)) ?? rows.FirstOrDefault();
        AutostartBox.IsChecked = Tray.Autostart;
        Empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        NewButton.Visibility = rows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        Details.Visibility = rows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        loading = false;
        ShowProfile();
    }

    bool IsOn(Profile p) => live.Count > 0 && Engine.Diff(p, live).Count == 0;

    void ShowProfile()
    {
        if (Selected is not { } p) return;
        loading = true;
        if (!NameBox.IsKeyboardFocused) NameBox.Text = p.Name;
        bool on = IsOn(p);
        ApplyButton.Content = app.Busy ? "Przełączam…" : on ? "Włączony" : "Włącz";
        ApplyButton.IsEnabled = !app.Busy && !on;
        if (!HotkeyBox.IsKeyboardFocused) { HotkeyBox.Text = p.Hotkey == null ? "Kliknij i naciśnij klawisze" : Tray.Pretty(p.Hotkey); HotkeyError(app.TakenHotkeys.Contains(p.Name) ? "Ten skrót zajmuje inny program. Wybierz inny." : null); }
        ClearHotkey.IsEnabled = p.Hotkey != null;
        FillAudio(PlaybackBox, 0, p.Playback); FillAudio(CaptureBox, 1, p.Capture);
        StartupBox.IsChecked = app.Cfg.StartupProfile == p.Name;
        var known = live.Select(m => (m.Id, m.Name)).Concat(app.Cfg.Profiles.SelectMany(q => q.Monitors).Select(m => (m.Id, m.Name))).DistinctBy(m => m.Id);
        var off = known.Where(k => p.Monitors.All(m => m.Id != k.Id)).Select(k => k.Name).ToList();
        OffText.Text = off.Count == 0 ? "" : "Wyłączone w tym profilu: " + string.Join(", ", off);
        OffText.Visibility = off.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        DrawPreview();
        loading = false;
    }

    static void FillAudio(ComboBox box, int flow, AudioDevice? current)
    {
        var rows = new List<AudioRow> { new(null, "Nie zmieniaj") };
        try { rows.AddRange(Audio.Active(flow).Select(d => new AudioRow(d, d.Name))); } catch (System.Runtime.InteropServices.COMException) { }
        var sel = current == null ? rows[0] : rows.FirstOrDefault(r => r.Device?.Id == current.Id) ?? rows.FirstOrDefault(r => r.Device?.Name == current.Name);
        if (sel == null) rows.Add(sel = new(current, current!.Name + " (teraz niepodłączone)"));
        box.ItemsSource = rows; box.SelectedItem = sel;
    }

    // ---- podgląd układu ----

    void Preview_SizeChanged(object s, SizeChangedEventArgs e) => DrawPreview();
    void DrawPreview()
    {
        Preview.Children.Clear();
        if (Selected is not { } p || p.Monitors.Count == 0 || Preview.ActualWidth < 50) return;
        double minX = p.Monitors.Min(m => m.X), minY = p.Monitors.Min(m => m.Y), w = p.Monitors.Max(m => m.X + m.Width) - minX, h = p.Monitors.Max(m => m.Y + m.Height) - minY;
        double k = Math.Min(Preview.ActualWidth / w, Preview.ActualHeight / h), ox = (Preview.ActualWidth - w * k) / 2, oy = (Preview.ActualHeight - h * k) / 2;
        foreach (var m in p.Monitors)
        {
            bool main = m is { X: 0, Y: 0 }, missing = live.Count > 0 && Engine.Match(m, live) == null;
            var info = new List<string> { $"{m.Width} × {m.Height}", $"{Math.Round(m.Hz)} Hz{(m.Hdr == true ? ", HDR" : "")}" };
            if (main) info.Add("główny"); if (missing) info.Add("niepodłączony");
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(6) };
            var name = new TextBlock { Text = m.Name, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
            var more = new TextBlock { Text = string.Join("\n", info), FontSize = 12, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new(0, 2, 0, 0) };
            text.Children.Add(name); text.Children.Add(more);
            var box = new Border { Width = Math.Max(8, m.Width * k - 4), Height = Math.Max(8, m.Height * k - 4), CornerRadius = new(6), BorderThickness = new(main ? 2 : 1), Child = text, ClipToBounds = true, Opacity = missing ? 0.55 : 1, ToolTip = $"{m.Name}\n{string.Join("\n", info)}" };
            box.SetResourceReference(Border.BackgroundProperty, "ControlFillColorSecondaryBrush");
            box.SetResourceReference(Border.BorderBrushProperty, main ? "AccentFillColorDefaultBrush" : "ControlStrongStrokeColorDefaultBrush");
            name.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
            more.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
            Canvas.SetLeft(box, ox + (m.X - minX) * k + 2); Canvas.SetTop(box, oy + (m.Y - minY) * k + 2);
            Preview.Children.Add(box);
        }
    }

    // ---- akcje ----

    void List_SelectionChanged(object s, SelectionChangedEventArgs e) { if (loading) return; Say(null); ShowProfile(); }

    async void Apply_Click(object s, RoutedEventArgs e) { if (Selected is { } p) { Say(null); await app.Switch(p); } }

    public void ShowResult(Profile p, ApplyResult r) => Say(r.Ok ? null : $"Profil „{p.Name}” nie włączył się w pełni.\n" + string.Join("\n", r.Problems));

    void Say(string? text) { MessageText.Text = text ?? ""; Message.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible; }

    void Change(Profile old, Profile now) { app.Cfg.Replace(old, now); app.Save(); Refresh(now.Name); }

    void New_Click(object s, RoutedEventArgs e)
    {
        var p = Engine.Capture(app.Cfg.FreeName("Nowy profil"), null);
        app.Cfg.Put(p); app.Save(); Refresh(p.Name); Say(null);
        Dispatcher.BeginInvoke(() => { NameBox.Focus(); NameBox.SelectAll(); }, System.Windows.Threading.DispatcherPriority.Input);
    }

    void Name_KeyDown(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) NameBox.Text = Selected?.Name ?? "";
        if (e.Key is Key.Enter or Key.Escape) { ApplyButton.Focus(); Keyboard.Focus(List); }
    }

    void Name_Commit(object s, KeyboardFocusChangedEventArgs e)
    {
        if (Selected is not { } p) return;
        var name = NameBox.Text.Trim();
        if (name == p.Name) return;
        if (name == "") { NameBox.Text = p.Name; return; }
        if (app.Cfg.Profiles.Any(q => q != p && q.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) { NameBox.Text = p.Name; Say($"Profil „{name}” już istnieje. Wybierz inną nazwę."); return; }
        Dispatcher.BeginInvoke(() => Change(p, p with { Name = name })); // po zakończeniu zmiany fokusu
    }

    void Hotkey_Focus(object s, KeyboardFocusChangedEventArgs e) { app.PauseHotkeys(); HotkeyBox.Text = "Naciśnij klawisze…"; HotkeyError(null); }
    void Hotkey_Blur(object s, KeyboardFocusChangedEventArgs e) { app.ResumeHotkeys(); Dispatcher.BeginInvoke(ShowProfile); }
    void HotkeyError(string? t) { HotkeyNote.Text = t ?? ""; HotkeyNote.Visibility = t == null ? Visibility.Collapsed : Visibility.Visible; }

    void Hotkey_KeyDown(object s, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key; var mods = Keyboard.Modifiers;
        if (key == Key.Tab && mods is ModifierKeys.None or ModifierKeys.Shift && key == Key.Tab) return; // Tab ma przechodzić dalej
        e.Handled = true;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        if (key == Key.Escape) { Keyboard.Focus(List); return; }
        if (Selected is not { } p) return;
        if ((mods & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0) { HotkeyError("Dodaj Ctrl, Alt lub Win, żeby skrót nie przeszkadzał w pisaniu."); return; }
        var text = (mods.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") + (mods.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") + (mods.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") + (mods.HasFlag(ModifierKeys.Windows) ? "Win+" : "") + (System.Windows.Forms.Keys)KeyInterop.VirtualKeyFromKey(key);
        if (app.Cfg.Profiles.FirstOrDefault(q => q != p && q.Hotkey != null && Same(q.Hotkey, text)) is { } other) { HotkeyError($"Tego skrótu używa już profil „{other.Name}”."); return; }
        Keyboard.Focus(List);
        Change(p, p with { Hotkey = text });
    }
    static bool Same(string a, string b) => Tray.ParseHotkey(a, out var m1, out var k1) && Tray.ParseHotkey(b, out var m2, out var k2) && (m1, k1) == (m2, k2);

    void ClearHotkey_Click(object s, RoutedEventArgs e) { if (Selected is { } p) Change(p, p with { Hotkey = null }); }

    void Audio_Changed(object s, SelectionChangedEventArgs e)
    {
        if (loading || Selected is not { } p || ((ComboBox)s).SelectedItem is not AudioRow row) return;
        Change(p, s == PlaybackBox ? p with { Playback = row.Device } : p with { Capture = row.Device });
    }

    void Startup_Click(object s, RoutedEventArgs e) { if (Selected is { } p) { app.Cfg.StartupProfile = StartupBox.IsChecked == true ? p.Name : null; app.Save(); } }
    void Autostart_Click(object s, RoutedEventArgs e) { Tray.Autostart = AutostartBox.IsChecked == true; AutostartBox.IsChecked = Tray.Autostart; }

    void Update_Click(object s, RoutedEventArgs e)
    {
        if (Selected is { } p && Ask($"Zastąpić profil „{p.Name}” obecnym ustawieniem ekranów i dźwięku?")) Change(p, Engine.Capture(p.Name, p));
    }

    void Delete_Click(object s, RoutedEventArgs e)
    {
        if (Selected is not { } p || !Ask($"Usunąć profil „{p.Name}”? Tego nie da się cofnąć.")) return;
        app.Cfg.Remove(p); app.Save(); Refresh(null);
    }

    bool Ask(string q) => MessageBox.Show(this, q, "Profile ekranów", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
}
