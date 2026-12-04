using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

/// <summary>Settings of this computer. They are not synced. Without a settings file the strip is always shown (2.2.1).</summary>
[DataContract]
internal sealed class AppSettings
{
    public const int TaskbarWhenMinimized = 0, TaskbarAlways = 1, TaskbarNever = 2;
    [DataMember] public int TaskbarMode;
    [DataMember] public bool KeepOnFullscreen;
    [DataMember] public bool QuitOnClose;

    // Added in 2.3.3. A settings file from an older version has none of them, so each is 0 or false by default:
    // the strip as wide as the free space allows, everything shown, one line at a time.
    public static readonly int[] StripWidths = { 0, 250, 400, 600 }; // Most width of the strip; 0 is as wide as the free space.
    [DataMember] public int StripWidth;
    [DataMember] public bool StripNoMark;
    [DataMember] public bool StripNoToday;
    [DataMember] public bool StripNoEvents;
    [DataMember] public bool StripNoTimes;
    [DataMember] public bool StripNoTodos;
    [DataMember] public bool StripNoPriority;
    [DataMember] public bool StripSideBySide;
    // More to show (2.3.3), all off unless chosen; "NoPast" hides the events that are over.
    [DataMember] public bool StripDate;
    [DataMember] public bool StripCount;
    [DataMember] public bool StripCountdown;
    [DataMember] public bool StripTomorrow;
    [DataMember] public bool StripNoPast;

    // Not used when a saved file is read, so a saved choice is kept.
    public AppSettings() { TaskbarMode = TaskbarAlways; }

    public static string PathIn(string folder) { return Path.Combine(folder, "settings.json"); }

    public static AppSettings Load(string folder)
    {
        try
        {
            using (var stream = File.OpenRead(PathIn(folder)))
            {
                var loaded = (AppSettings)new DataContractJsonSerializer(typeof(AppSettings)).ReadObject(stream);
                if (loaded != null && loaded.TaskbarMode >= 0 && loaded.TaskbarMode <= 2)
                {
                    if (loaded.StripWidth < 0 || loaded.StripWidth >= StripWidths.Length) loaded.StripWidth = 0;
                    if (loaded.StripNoEvents && loaded.StripNoTodos) loaded.StripNoEvents = loaded.StripNoTodos = false;
                    return loaded;
                }
            }
        }
        catch (Exception) { }
        return new AppSettings();
    }

    public void Save(string folder)
    {
        Directory.CreateDirectory(folder);
        string path = PathIn(folder), temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                new DataContractJsonSerializer(typeof(AppSettings)).WriteObject(stream, this);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public AppSettings Copy()
    {
        return (AppSettings)MemberwiseClone();
    }
}

internal sealed partial class Dayledge
{
    private const int SettingsPage = 5;
    private AppSettings settings;

    private void ChangeSettings(Action<AppSettings> change)
    {
        var updated = settings.Copy();
        change(updated);
        try { updated.Save(store.FolderPath); }
        catch (Exception error)
        {
            MessageBox.Show(this, "設定を保存できませんでした。\n" + error.Message, "Dayledge", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        settings = updated;
        ApplyTaskbarMode();
        if (mini != null) { DrawMini(); PositionMini(); }
        Draw();
    }

    /// <summary>Shows or closes the taskbar strip to match the setting.</summary>
    private void ApplyTaskbarMode()
    {
        if (hiddenInTray == null) return; // No notification area, no strip.
        if (settings.TaskbarMode == AppSettings.TaskbarAlways)
        {
            if (mini == null) ShowMini();
        }
        else if (mini != null && (settings.TaskbarMode == AppSettings.TaskbarNever || !IsVisible
            || WindowState != WindowState.Minimized))
            mini.Close();
    }

    private void DrawSettings()
    {
        var heading = new StackPanel { Margin = new Thickness(0, 0, 0, 23) };
        heading.Children.Add(Label("設定", 32, theme.Ink, FontWeights.SemiBold));
        var sub = Label("この PC での Dayledge の動作を設定します。設定は Google 連携では同期されません。", 14, theme.Muted);
        sub.TextWrapping = TextWrapping.Wrap;
        sub.Margin = new Thickness(0, 5, 0, 0);
        heading.Children.Add(sub);
        content.Children.Add(heading);

        var strip = SettingsGroup("タスクバーの表示");
        SettingRow(strip, "表示するとき", "今日の予定と To Do を、タスクバーの上に小さく表示します。",
            new[] { "最小化したとき", "常に表示", "表示しない" }, settings.TaskbarMode,
            value => ChangeSettings(s => s.TaskbarMode = value));
        SettingRow(strip, "全画面表示のとき", "動画、ゲーム、スライドショーなどを全画面で表示している間は、タスクバーの表示を隠します。",
            new[] { "隠す", "隠さない" }, settings.KeepOnFullscreen ? 1 : 0,
            value => ChangeSettings(s => s.KeepOnFullscreen = value == 1));
        SettingRow(strip, "表示する位置", "タスクバーの左側か右側を選べます。",
            new[] { "左側", "右側" }, miniOnLeft ? 0 : 1,
            value => { ChooseMiniSide(value == 0); Draw(); });
        // 2.3.3: the strip widens into the free part of the taskbar, up to the width chosen here.
        int widthChoice = settings.StripWidth == 0 ? 3 : settings.StripWidth - 1;
        SettingRow(strip, "表示の広さ", "タスクバーのアイコンや通知領域と重ならない範囲で、文字の長さに合わせて広がります。ここで選んだ広さより広くはなりません。"
            + "空きが少ないときは、表示する位置を反対側にすると広く使えることがあります。",
            new[] { "標準", "広め", "とても広く", "空いている幅いっぱい" }, widthChoice,
            value => ChangeSettings(s => s.StripWidth = value == 3 ? 0 : value + 1));
        ToggleRow(strip, "表示する内容", "選んだものをタスクバーに表示します。クリックで開く今日の一覧には、すべて表示されます。",
            new[] { "ロゴ", "「今日」", "日付", "件数" },
            new[] { !settings.StripNoMark, !settings.StripNoToday, settings.StripDate, settings.StripCount },
            index => ChangeSettings(s =>
            {
                if (index == 0) s.StripNoMark = !s.StripNoMark;
                else if (index == 1) s.StripNoToday = !s.StripNoToday;
                else if (index == 2) s.StripDate = !s.StripDate;
                else s.StripCount = !s.StripCount;
            }));
        ToggleRow(strip, "予定と To Do", "「残り時間」は、始まるまでの時間と、いまの予定が終わるまでの時間です。予定と To Do のどちらかは表示されます。",
            new[] { "予定", "予定の時刻", "残り時間", "終わった予定", "明日の予定", "To Do", "To Do の重要度" },
            new[] { !settings.StripNoEvents, !settings.StripNoTimes, settings.StripCountdown, !settings.StripNoPast, settings.StripTomorrow,
                !settings.StripNoTodos, !settings.StripNoPriority },
            index => ChangeSettings(s =>
            {
                if (index == 0) s.StripNoEvents = !s.StripNoEvents;
                else if (index == 1) s.StripNoTimes = !s.StripNoTimes;
                else if (index == 2) s.StripCountdown = !s.StripCountdown;
                else if (index == 3) s.StripNoPast = !s.StripNoPast;
                else if (index == 4) s.StripTomorrow = !s.StripTomorrow;
                else if (index == 5) s.StripNoTodos = !s.StripNoTodos;
                else s.StripNoPriority = !s.StripNoPriority;
                // Something is always shown: turning off the last of the two shows the other again.
                if (s.StripNoEvents && s.StripNoTodos)
                {
                    if (index == 0) s.StripNoTodos = false;
                    else s.StripNoEvents = false;
                }
            }));
        SettingRow(strip, "予定や To Do が複数あるとき", "1 件ずつ 5 秒ごとに切り替えるか、広さに入るだけ並べて表示するかを選べます。",
            new[] { "1 件ずつ切り替える", "入るだけ並べる" }, settings.StripSideBySide ? 1 : 0,
            value => ChangeSettings(s => s.StripSideBySide = value == 1));

        var app = SettingsGroup("起動と終了");
        SettingRow(app, "閉じるボタン（×）", "通知領域に残すと、画面を閉じている間も Google 連携の同期とタスクバーの表示が続きます。",
            new[] { "通知領域に残す", "終了する" }, settings.QuitOnClose ? 1 : 0,
            value => ChangeSettings(s => s.QuitOnClose = value == 1));
        bool autoStart;
        try { autoStart = AutoStart; }
        catch (Exception) { autoStart = false; }
        SettingRow(app, "Windows の起動時", "自動で起動すると、画面は開かずに通知領域だけで動きます。",
            new[] { "自動で起動する", "起動しない" }, autoStart ? 0 : 1, value =>
            {
                try { SetAutoStart(value == 0); }
                catch (Exception error) { MessageBox.Show(this, "自動起動の設定を変更できませんでした。\n" + error.Message, "Dayledge"); }
                Draw();
            });

        var data = SettingsGroup("データ");
        var place = Label("予定と To Do の保存先：" + store.FolderPath, 13, theme.Muted);
        place.TextWrapping = TextWrapping.Wrap;
        place.Margin = new Thickness(16, 12, 16, 14);
        data.Children.Add(place);

        var about = SettingsGroup("Dayledge について");
        var aboutRow = new DockPanel { Margin = new Thickness(16, 12, 16, 14), LastChildFill = false };
        var version = Label("バージョン " + AppVersion.ToString(3), 13, theme.Muted);
        version.VerticalAlignment = VerticalAlignment.Center;
        aboutRow.Children.Add(version);
        var whatsNew = Button("このバージョンの新しいところを見る", ShowWhatsNew, card: true);
        DockPanel.SetDock(whatsNew, Dock.Right);
        aboutRow.Children.Add(whatsNew);
        about.Children.Add(aboutRow);
    }

    private StackPanel SettingsGroup(string title)
    {
        var caption = Label(title, 18, theme.Ink, FontWeights.SemiBold);
        caption.Margin = new Thickness(0, 0, 0, 8);
        content.Children.Add(caption);
        var rows = new StackPanel();
        content.Children.Add(Card(rows, new Thickness(0, 0, 0, 22)));
        return rows;
    }

    private void SettingRow(Panel group, string title, string description, string[] options, int selected, Action<int> choose)
    {
        if (group.Children.Count > 0)
            group.Children.Add(new Border { Height = 1, Background = theme.Line, Margin = new Thickness(16, 0, 16, 0) });
        var row = new StackPanel { Margin = new Thickness(16, 12, 16, 14) };
        var name = Label(title, 14, theme.Ink, FontWeights.SemiBold);
        row.Children.Add(name);
        var text = Label(description, 12, theme.Muted);
        text.TextWrapping = TextWrapping.Wrap;
        text.Margin = new Thickness(0, 2, 0, 9);
        row.Children.Add(text);
        var buttons = new WrapPanel();
        for (int index = 0; index < options.Length; index++)
        {
            int value = index;
            var button = Button(options[index], () => { if (value != selected) choose(value); }, selected: index == selected, card: true);
            button.Margin = new Thickness(0, 0, 6, 4);
            button.MinWidth = 76;
            System.Windows.Automation.AutomationProperties.SetName(button,
                title + " " + options[index] + (index == selected ? "（選択中）" : ""));
            buttons.Children.Add(button);
        }
        row.Children.Add(buttons);
        group.Children.Add(row);
    }

    /// <summary>A row of buttons that are each turned on or off, unlike SettingRow where one is chosen.</summary>
    private void ToggleRow(Panel group, string title, string description, string[] options, bool[] on, Action<int> toggle)
    {
        if (group.Children.Count > 0)
            group.Children.Add(new Border { Height = 1, Background = theme.Line, Margin = new Thickness(16, 0, 16, 0) });
        var row = new StackPanel { Margin = new Thickness(16, 12, 16, 14) };
        row.Children.Add(Label(title, 14, theme.Ink, FontWeights.SemiBold));
        var text = Label(description, 12, theme.Muted);
        text.TextWrapping = TextWrapping.Wrap;
        text.Margin = new Thickness(0, 2, 0, 9);
        row.Children.Add(text);
        var buttons = new WrapPanel();
        for (int index = 0; index < options.Length; index++)
        {
            int value = index;
            var button = Button((on[index] ? "✓ " : "") + options[index], () => toggle(value), selected: on[index], card: true);
            button.Margin = new Thickness(0, 0, 6, 4);
            button.MinWidth = 76;
            System.Windows.Automation.AutomationProperties.SetName(button,
                title + " " + options[index] + (on[index] ? "（表示中）" : "（非表示）"));
            buttons.Children.Add(button);
        }
        row.Children.Add(buttons);
        group.Children.Add(row);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public BarRect Monitor, Work;
        public int Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, StringBuilder name, int length);
    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    /// <summary>True when the window in front covers the whole screen that holds the taskbar.</summary>
    private static bool FullscreenInFront(IntPtr own)
    {
        var front = GetForegroundWindow();
        return front != own && IsFullscreen(front);
    }

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

    // Windows' own overlays (Alt+Tab, Start, search, notifications, task view) can cover the whole screen for a moment.
    // They are not full-screen apps, so the strip stays (2.2.3).
    private static readonly string[] ShellClasses =
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "MultitaskingViewFrame", "XamlExplorerHostIslandWindow",
        "ForegroundStaging", "Windows.UI.Core.CoreWindow", "TopLevelWindowForOverflowXamlIsland", "NotifyIconOverflowWindow",
        "Shell_InputSwitchTopLevelWindow", "LockScreenControllerProxyWindow"
    };
    private static readonly string[] ShellProcesses =
    {
        "explorer", "StartMenuExperienceHost", "ShellExperienceHost", "SearchHost", "SearchApp", "ShellHost", "TextInputHost", "LockApp"
    };

    private static bool IsShellWindow(IntPtr window, string kind)
    {
        if (Array.IndexOf(ShellClasses, kind) >= 0) return true;
        uint id;
        GetWindowThreadProcessId(window, out id);
        try
        {
            using (var process = System.Diagnostics.Process.GetProcessById((int)id))
                return Array.IndexOf(ShellProcesses, process.ProcessName) >= 0;
        }
        catch (Exception) { return false; }
    }

    /// <summary>True when the window covers the whole screen that holds the taskbar.</summary>
    internal static bool IsFullscreen(IntPtr front)
    {
        if (front == IntPtr.Zero || !IsWindowVisible(front)) return false;
        int cloaked;
        if (DwmGetWindowAttribute(front, 14, out cloaked, sizeof(int)) == 0 && cloaked != 0) return false; // Hidden by Windows.
        var name = new StringBuilder(64);
        GetClassName(front, name, name.Capacity);
        string kind = name.ToString();
        if (IsShellWindow(front, kind)) return false;
        var bar = FindWindow("Shell_TrayWnd", null);
        var screen = MonitorFromWindow(front, 2);
        if (bar == IntPtr.Zero || screen != MonitorFromWindow(bar, 2)) return false;
        BarRect window;
        var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
        if (!GetWindowRect(front, out window) || !GetMonitorInfo(screen, ref info)) return false;
        return window.Left <= info.Monitor.Left && window.Top <= info.Monitor.Top
            && window.Right >= info.Monitor.Right && window.Bottom >= info.Monitor.Bottom;
    }

    private DateTime fullscreenSince = DateTime.MinValue;
    private const int FullscreenDelay = 700;

    /// <summary>Hides the strip while something runs full screen, and brings it back afterwards.</summary>
    private bool KeepMiniVisible()
    {
        bool covered = !settings.KeepOnFullscreen && FullscreenInFront(new WindowInteropHelper(mini).Handle);
        // Hide only when the full-screen window stays a moment, so a brief switch does not make the strip blink (2.2.3).
        if (!covered) fullscreenSince = DateTime.MinValue;
        else if (fullscreenSince == DateTime.MinValue) fullscreenSince = DateTime.UtcNow;
        bool hide = covered && (!mini.IsVisible || DateTime.UtcNow - fullscreenSince >= TimeSpan.FromMilliseconds(FullscreenDelay));
        if (hide)
        {
            if (mini.IsVisible)
            {
                if (miniPopup != null) miniPopup.IsOpen = false;
                mini.Hide();
            }
            return false;
        }
        if (!mini.IsVisible) mini.Show();
        return true;
    }
}
