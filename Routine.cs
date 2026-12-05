using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

/// <summary>
/// The times to wake up and go to bed. Since 2.4.1 they are not events: they are kept in the settings of this PC,
/// one time for each day of the week plus changes for single days, and the schedule shows them as marks of their own
/// (a line for each, and the night shaded). 2.4.0 kept them as repeating events marked with <see cref="Entry.Routine"/>;
/// those are read once into the settings and then left out (see <see cref="Dayledge.MoveRoutineEvents"/>).
/// </summary>
internal static class Routine
{
    public const string Wake = "wake", Sleep = "sleep";

    /// <summary>The days in the order the editor shows them, Monday first.</summary>
    public static readonly int[] DayOrder = { 1, 2, 3, 4, 5, 6, 0 };

    public static string Title(string kind) { return kind == Wake ? "起きる" : "寝る"; }

    private static bool IsTime(string text)
    {
        int minutes;
        return Dayledge.TryMinutes(text, out minutes);
    }

    /// <summary>Puts odd values of a settings file right: seven times or none, and only well-formed day changes.</summary>
    public static void Clean(AppSettings settings)
    {
        settings.WakeTimes = CleanWeek(settings.WakeTimes);
        settings.SleepTimes = CleanWeek(settings.SleepTimes);
        if (settings.RoutineDays != null)
        {
            var kept = settings.RoutineDays.Where(item => ParseDay(item) != null).ToArray();
            settings.RoutineDays = kept.Length == 0 ? null : kept;
        }
    }

    private static string[] CleanWeek(string[] times)
    {
        if (times == null || times.Length != 7) return null;
        var clean = times.Select(time => IsTime(time) ? time : null).ToArray();
        return clean.All(time => time == null) ? null : clean;
    }

    private static Tuple<DateTime, string, string> ParseDay(string item)
    {
        if (item == null) return null;
        var parts = item.Split('|');
        if (parts.Length != 3 || (parts[1] != Wake && parts[1] != Sleep) || (parts[2].Length > 0 && !IsTime(parts[2]))) return null;
        var day = RepeatKind.Parse(parts[0]);
        return day.HasValue ? Tuple.Create(day.Value, parts[1], parts[2]) : null;
    }

    /// <summary>The times for each day of the week (index 0 = Sunday), null where there is none. A new array each time.</summary>
    public static string[] Week(AppSettings settings, string kind)
    {
        var times = kind == Wake ? settings.WakeTimes : settings.SleepTimes;
        return times == null ? new string[7] : (string[])times.Clone();
    }

    public static void SetWeek(AppSettings settings, string kind, string[] times)
    {
        var clean = CleanWeek(times);
        if (kind == Wake) settings.WakeTimes = clean;
        else settings.SleepTimes = clean;
    }

    /// <summary>True when the day has a time of its own (or none of its own) instead of the time of its weekday.</summary>
    public static bool Changed(AppSettings settings, string kind, DateTime day)
    {
        return settings.RoutineDays != null && settings.RoutineDays.Select(ParseDay).Any(item => item != null && item.Item1 == day.Date && item.Item2 == kind);
    }

    /// <summary>The time of the day: its own change, else the time of its weekday; null for none.</summary>
    public static string On(AppSettings settings, string kind, DateTime day)
    {
        if (settings.RoutineDays != null)
            foreach (var item in settings.RoutineDays.Select(ParseDay))
                if (item != null && item.Item1 == day.Date && item.Item2 == kind) return item.Item3.Length == 0 ? null : item.Item3;
        var times = kind == Wake ? settings.WakeTimes : settings.SleepTimes;
        return times == null ? null : times[(int)day.DayOfWeek];
    }

    /// <summary>Sets the time of one day only (null for none that day). Changes older than 60 days are dropped.</summary>
    public static void SetDay(AppSettings settings, string kind, DateTime day, string time)
    {
        var list = (settings.RoutineDays ?? new string[0]).Select(ParseDay)
            .Where(item => item != null && !(item.Item1 == day.Date && item.Item2 == kind) && item.Item1 >= DateTime.Today.AddDays(-60))
            .Select(item => RepeatKind.Key(item.Item1) + "|" + item.Item2 + "|" + item.Item3).ToList();
        list.Add(RepeatKind.Key(day) + "|" + kind + "|" + (time ?? ""));
        settings.RoutineDays = list.ToArray();
    }

    /// <summary>Goes back to the time of the weekday for the day.</summary>
    public static void ClearDay(AppSettings settings, string kind, DateTime day)
    {
        if (settings.RoutineDays == null) return;
        var kept = settings.RoutineDays.Where(item => { var parsed = ParseDay(item); return parsed != null && !(parsed.Item1 == day.Date && parsed.Item2 == kind); }).ToArray();
        settings.RoutineDays = kept.Length == 0 ? null : kept;
    }

    public static bool Same(string[] a, string[] b)
    {
        for (int day = 0; day < 7; day++)
            if ((a[day] ?? "") != (b[day] ?? "")) return false;
        return true;
    }

    /// <summary>The time for each day of the week from the wake or sleep events of 2.4.0 that still go on.</summary>
    public static string[] FromEvents(IEnumerable<Entry> entries, string kind, DateTime today)
    {
        var times = new string[7];
        foreach (var entry in entries.Where(e => e.Routine == kind && e.IsEvent && e.Repeat != RepeatKind.None && e.Date.HasValue
            && !string.IsNullOrEmpty(e.Time) && !(RepeatKind.Parse(e.RepeatEnd) < today)).OrderBy(e => e.Date.Value))
        {
            int mask = entry.Repeat == RepeatKind.Daily ? RepeatKind.AllDays : entry.Repeat == RepeatKind.Weekly ? 1 << (int)entry.Date.Value.DayOfWeek
                : entry.Repeat == RepeatKind.Days ? entry.RepeatDays & RepeatKind.AllDays : 0;
            for (int day = 0; day < 7; day++)
                if ((mask >> day & 1) == 1) times[day] = entry.Time;
        }
        return times;
    }

    /// <summary>「平日（月〜金） 07:00、土日 09:00」; 「設定しない」 when there are no times.</summary>
    public static string Summary(string[] times)
    {
        var groups = DayOrder.Where(day => !string.IsNullOrEmpty(times[day])).GroupBy(day => times[day]).ToList();
        if (groups.Count == 0) return "設定しない";
        return string.Join("、", groups.Select(g => RepeatKind.DaysText(g.Aggregate(0, (sum, day) => sum | 1 << day)) + " " + g.Key));
    }
}

internal sealed partial class Dayledge
{
    /// <summary>
    /// 2.4.1: wake and sleep events made by 2.4.0 become the times of the settings (when none are set yet), and the events
    /// are taken out of the data, so they are not shown twice. Runs once when the data is read.
    /// </summary>
    internal void MoveRoutineEvents()
    {
        if (loadError != null || !entries.Any(e => e.Routine != null)) return;
        var updated = settings.Copy();
        bool changed = false;
        foreach (var kind in new[] { Routine.Wake, Routine.Sleep })
        {
            if (Routine.Week(settings, kind).Any(time => time != null)) continue;
            var times = Routine.FromEvents(entries, kind, DateTime.Today);
            if (times.All(time => time == null)) continue;
            Routine.SetWeek(updated, kind, times);
            changed = true;
        }
        try
        {
            if (changed) updated.Save(store.FolderPath);
            var kept = entries.Where(e => e.Routine == null).ToList();
            store.Save(kept);
            entries = kept;
            settings = updated;
        }
        catch (Exception) { } // Then it is tried again next time; the events are left out of every view meanwhile.
    }

    /// <summary>The marks of the wake and sleep times on a day of the schedule: the night shaded, and a line with a label for each.</summary>
    private void AddRoutineMarks(DateTime day, Canvas layer, List<Action<double>> resize)
    {
        int wake, sleep, lateSleep;
        bool hasWake = TryMinutes(Routine.On(settings, Routine.Wake, day), out wake);
        bool hasSleep = TryMinutes(Routine.On(settings, Routine.Sleep, day), out sleep);
        // Going to bed after midnight belongs to the evening before: 01:00 of Friday night is drawn early on Saturday.
        bool sleepsLate = hasSleep && sleep < 12 * 60;
        bool hasLateSleep = TryMinutes(Routine.On(settings, Routine.Sleep, day.AddDays(-1)), out lateSleep) && lateSleep < 12 * 60;
        Action<int, int> shade = (from, to) =>
        {
            if (to <= from) return;
            var night = new Border { Background = theme.Hover, Opacity = 0.75, IsHitTestVisible = false, Height = (to - from) * HourHeight / 60 };
            Canvas.SetTop(night, from * HourHeight / 60);
            layer.Children.Insert(0, night);
            resize.Add(width => { night.Width = width + 2; });
        };
        if (hasWake) shade(hasLateSleep ? lateSleep : 0, wake);
        if (hasSleep && !sleepsLate) shade(sleep, 24 * 60);
        if (hasWake) RoutineMark(day, Routine.Wake, wake, layer, resize);
        if (hasSleep && !sleepsLate) RoutineMark(day, Routine.Sleep, sleep, layer, resize);
        if (hasLateSleep) RoutineMark(day.AddDays(-1), Routine.Sleep, lateSleep, layer, resize);
    }

    private void RoutineMark(DateTime day, string kind, int minute, Canvas layer, List<Action<double>> resize)
    {
        bool wake = kind == Routine.Wake;
        var ink = wake ? theme.Warning : theme.Accent;
        var line = new Border { Height = 2, Background = ink, Opacity = 0.7, IsHitTestVisible = false };
        Canvas.SetTop(line, minute * HourHeight / 60 - 1);
        layer.Children.Add(line);
        var words = new StackPanel { Orientation = Orientation.Horizontal };
        var glyph = Glyph(wake ? "\uED39" : "\uE708", ink, 12);
        glyph.Margin = new Thickness(0, 0, 5, 0);
        words.Children.Add(glyph);
        words.Children.Add(Label(Routine.Title(kind) + "  " + Clock(minute), 12, theme.Ink, FontWeights.SemiBold));
        var tag = Button(words, () => EditRoutineDay(day, kind), card: true);
        tag.MinHeight = 0;
        tag.Height = 22;
        tag.Padding = new Thickness(8, 0, 9, 0);
        tag.BorderBrush = ink;
        tag.ToolTip = Routine.Title(kind) + "時刻（" + day.ToString("M月d日", Ja) + "）。押すと、この日だけ、または毎週の時刻を変えられます。";
        System.Windows.Automation.AutomationProperties.SetName(tag, Routine.Title(kind) + " " + Clock(minute) + "、変更");
        Canvas.SetTop(tag, Math.Max(0, Math.Min(24 * HourHeight - 22, minute * HourHeight / 60 - 11)));
        Panel.SetZIndex(tag, 6);
        Panel.SetZIndex(line, 6);
        layer.Children.Add(tag);
        resize.Add(width =>
        {
            line.Width = width + 2;
            tag.Measure(new Size(double.PositiveInfinity, 22));
            Canvas.SetLeft(tag, Math.Max(0, width - tag.DesiredSize.Width - 4));
        });
    }

    /// <summary>
    /// Changes the wake or sleep time of a day: for that day only, or for that weekday every week.
    /// </summary>
    private void EditRoutineDay(DateTime day, string kind)
    {
        string time = Routine.On(settings, kind, day) ?? "";
        int scope = 0;
        var dialog = new Window
        {
            Owner = this, Title = Routine.Title(kind) + "時刻", Width = 400, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, Background = theme.Canvas, Foreground = theme.Ink,
            FontFamily = FontFamily
        };
        dialog.SourceInitialized += (sender, args) => theme.ApplyCaption(dialog);
        var body = RoutineDayContent(dialog, day, kind, time, value => time = value, value => scope = value, () =>
        {
            ChangeSettings(s =>
            {
                if (scope == 0) Routine.SetDay(s, kind, day, time.Length == 0 ? null : time);
                else
                {
                    var week = Routine.Week(s, kind);
                    week[(int)day.DayOfWeek] = time.Length == 0 ? null : time;
                    Routine.SetWeek(s, kind, week);
                    Routine.ClearDay(s, kind, day);
                }
            });
            dialog.DialogResult = true;
        }, () =>
        {
            ChangeSettings(s => Routine.ClearDay(s, kind, day));
            dialog.DialogResult = true;
        });
        dialog.Content = body;
        dialog.ShowDialog();
    }

    /// <summary>The body of the dialog for one day's wake or sleep time; separate so that it can be drawn without a dialog.</summary>
    internal StackPanel RoutineDayContent(Window dialog, DateTime day, string kind, string time, Action<string> timeChanged, Action<int> scopeChanged,
        Action save, Action reset)
    {
        var body = new StackPanel { Margin = new Thickness(22) };
        body.Children.Add(Label(Routine.Title(kind) + "時刻", 21, theme.Ink, FontWeights.SemiBold));
        var when = Label(day.ToString("M月d日（dddd）", Ja), 13, WeekendInk(day.DayOfWeek, theme.Muted));
        when.Margin = new Thickness(0, 2, 0, 14);
        body.Children.Add(when);
        TimePickerField(body, Routine.Title(kind) + "時刻", "なし", time, timeChanged, () => DateTime.Today.AddHours(kind == Routine.Wake ? 7 : 23));
        string weekday = RepeatKind.DayNames[(int)day.DayOfWeek] + "曜日";
        ChoiceField(body, "変える範囲", new[] { "この日だけ", "毎週" + weekday }, 0, scopeChanged);
        var note = Label("「毎週" + weekday + "」にすると、設定の「起きる・寝る時刻」の" + weekday + "も変わります。", 12, theme.Muted);
        note.TextWrapping = TextWrapping.Wrap;
        note.Margin = new Thickness(0, 0, 0, 12);
        body.Children.Add(note);
        var footer = new DockPanel { LastChildFill = false };
        if (Routine.Changed(settings, kind, day))
        {
            var back = Button("毎週の時刻に戻す", reset);
            footer.Children.Add(back);
        }
        var ok = Button("保存", save, primary: true);
        ok.IsDefault = true;
        DockPanel.SetDock(ok, Dock.Right);
        footer.Children.Add(ok);
        var cancel = Button("キャンセル", () => dialog.DialogResult = false);
        cancel.IsCancel = true;
        cancel.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(cancel, Dock.Right);
        footer.Children.Add(cancel);
        body.Children.Add(footer);
        return body;
    }

    /// <summary>「起きる 07:00・寝る 23:30」 for a day, or null when it has neither.</summary>
    private string RoutineText(DateTime day)
    {
        var parts = new List<string>();
        string wake = Routine.On(settings, Routine.Wake, day), sleep = Routine.On(settings, Routine.Sleep, day);
        if (wake != null) parts.Add("起きる " + wake);
        if (sleep != null) parts.Add("寝る " + sleep);
        return parts.Count == 0 ? null : string.Join("・", parts);
    }

    /// <summary>
    /// A table of the days of the week with a wake and a sleep time each, and a first row that sets every day at once.
    /// <paramref name="changed"/> runs after each change, with the arrays already updated.
    /// </summary>
    private void RoutineEditor(Panel panel, string[] wake, string[] sleep, Action changed)
    {
        var table = new Grid();
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
        table.ColumnDefinitions.Add(new ColumnDefinition());
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        table.ColumnDefinitions.Add(new ColumnDefinition());
        int row = 0;
        Action<UIElement, int, int> place = (element, r, column) =>
        {
            while (table.RowDefinitions.Count <= r) table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(element, r);
            Grid.SetColumn(element, column);
            table.Children.Add(element);
        };
        var wakeHead = Label("起きる時刻", 12, theme.Muted, FontWeights.SemiBold);
        var sleepHead = Label("寝る時刻", 12, theme.Muted, FontWeights.SemiBold);
        wakeHead.Margin = sleepHead.Margin = new Thickness(2, 0, 0, 5);
        place(wakeHead, row, 1);
        place(sleepHead, row, 3);
        row++;
        var wakeShows = new Action<string>[7];
        var sleepShows = new Action<string>[7];
        var everyShows = new Action<string>[2]; // The 「毎日」 row follows the days.
        Func<string, string[], Action<string>[], int, int, Action<string>> cell = null;
        cell = (caption, times, shows, day, r) =>
        {
            var holder = new StackPanel();
            bool all = day < 0;
            string start = all ? Common(times) : times[day] ?? "";
            var show = TimePickerField(holder, caption, "なし", start ?? "", value =>
            {
                if (all)
                {
                    for (int index = 0; index < 7; index++) { times[index] = value.Length == 0 ? null : value; shows[index](value); }
                }
                else
                {
                    times[day] = value.Length == 0 ? null : value;
                    var every = everyShows[times == wake ? 0 : 1];
                    if (every != null) every(Common(times));
                }
                changed();
            }, () => DateTime.Today.AddHours(times == wake ? 7 : 23),
                all ? (Func<string>)(() => times.Any(time => time != null) ? "曜日ごと" : null) : null);
            holder.Children[0].Visibility = Visibility.Collapsed; // The column heading names it.
            ((FrameworkElement)holder.Children[1]).Margin = new Thickness(0, 0, 0, 5);
            if (!all) shows[day] = show;
            place(holder, r, times == wake ? 1 : 3);
            return show;
        };
        // Every day at once.
        var everyLabel = Label("毎日", 13, theme.Ink, FontWeights.SemiBold);
        everyLabel.VerticalAlignment = VerticalAlignment.Center;
        everyLabel.Margin = new Thickness(0, 0, 0, 5);
        place(everyLabel, row, 0);
        int everyRow = row++;
        var line = new Border { Height = 1, Background = theme.Line, Margin = new Thickness(0, 3, 0, 8) };
        Grid.SetColumnSpan(line, 4);
        place(line, row++, 0);
        foreach (int day in Routine.DayOrder)
        {
            var name = Label(RepeatKind.DayNames[day] + "曜日", 13, WeekendInk((DayOfWeek)day, theme.Ink));
            name.VerticalAlignment = VerticalAlignment.Center;
            name.Margin = new Thickness(0, 0, 0, 5);
            place(name, row, 0);
            cell(RepeatKind.DayNames[day] + "曜日 起きる", wake, wakeShows, day, row);
            cell(RepeatKind.DayNames[day] + "曜日 寝る", sleep, sleepShows, day, row);
            row++;
        }
        everyShows[0] = cell("毎日 起きる", wake, wakeShows, -1, everyRow);
        everyShows[1] = cell("毎日 寝る", sleep, sleepShows, -1, everyRow);
        panel.Children.Add(table);
    }

    /// <summary>The time every day shares, or "" when the days differ.</summary>
    private static string Common(string[] times)
    {
        string first = times[0] ?? "";
        return times.All(time => (time ?? "") == first) ? first : "";
    }
}
