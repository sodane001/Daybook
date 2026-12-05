using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

/// <summary>How an event repeats (2.4.0). Saved as a number in <see cref="Entry.Repeat"/>.</summary>
internal static class RepeatKind
{
    public const int None = 0, Daily = 1, Weekly = 2, Monthly = 3, Days = 4;
    public const int Weekdays = 0x3E, AllDays = 0x7F; // Monday to Friday; every day.
    public static readonly string[] DayNames = { "日", "月", "火", "水", "木", "金", "土" };

    public static string Key(DateTime day) { return day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }

    public static DateTime? Parse(string text)
    {
        DateTime day;
        return DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day) ? day : (DateTime?)null;
    }

    /// <summary>True when the event is on the day: its own day, or a day its repetition reaches.</summary>
    public static bool Occurs(Entry entry, DateTime day)
    {
        if (!entry.Date.HasValue) return false;
        var start = entry.Date.Value.Date;
        day = day.Date;
        if (entry.Repeat == None || !entry.IsEvent) return start == day;
        if (day < start) return false;
        var end = Parse(entry.RepeatEnd);
        if (end.HasValue && day > end.Value) return false;
        if (entry.Skip != null && entry.Skip.Contains(Key(day))) return false;
        switch (entry.Repeat)
        {
            case Daily: return true;
            case Weekly: return day.DayOfWeek == start.DayOfWeek;
            case Monthly: return day.Day == start.Day;
            case Days: return (entry.RepeatDays >> (int)day.DayOfWeek & 1) == 1;
            default: return start == day; // A kind from a newer version: only its first day.
        }
    }

    /// <summary>Words for the repetition, such as 「毎週金曜日」; empty when it does not repeat.</summary>
    public static string Text(Entry entry)
    {
        if (!entry.IsEvent || entry.Repeat == None || !entry.Date.HasValue) return "";
        var start = entry.Date.Value;
        string text;
        if (entry.Repeat == Daily) text = "毎日";
        else if (entry.Repeat == Weekly) text = "毎週" + DayNames[(int)start.DayOfWeek] + "曜日";
        else if (entry.Repeat == Monthly) text = "毎月" + start.Day + "日";
        else if (entry.Repeat == Days) text = DaysText(entry.RepeatDays);
        else text = "繰り返し";
        var end = Parse(entry.RepeatEnd);
        return end.HasValue ? text + "（" + end.Value.ToString("M/d", CultureInfo.InvariantCulture) + "まで）" : text;
    }

    public static string DaysText(int mask)
    {
        if ((mask & AllDays) == AllDays) return "毎日";
        if ((mask & AllDays) == Weekdays) return "平日（月〜金）";
        if ((mask & AllDays) == 0x41) return "土日";
        return "毎週" + string.Join("・", Enumerable.Range(0, 7).Where(day => (mask >> day & 1) == 1).Select(day => DayNames[day])) + "曜日";
    }
}

internal sealed partial class Dayledge
{
    /// <summary>The events of a day, a repeating event as a copy for that day (marked with <see cref="Entry.Occurrence"/>).</summary>
    internal IEnumerable<Entry> EventsOn(DateTime day)
    {
        day = day.Date;
        foreach (var entry in entries)
        {
            // Wake and sleep events of 2.4.0 are shown as marks of their own since 2.4.1 (see Routine.cs).
            if (!entry.IsEvent || entry.Routine != null || !RepeatKind.Occurs(entry, day)) continue;
            if (entry.Repeat == RepeatKind.None) { yield return entry; continue; }
            var copy = entry.Copy();
            copy.Date = day;
            copy.Occurrence = day;
            yield return copy;
        }
    }

    /// <summary>「・毎週金曜日」 for a repeating event, to follow its time in lists; empty otherwise.</summary>
    private static string RepeatNote(Entry entry)
    {
        string text = RepeatKind.Text(entry);
        return text.Length == 0 ? "" : "・" + text;
    }

    /// <summary>The events and To Dos of a day.</summary>
    private IEnumerable<Entry> DayItems(DateTime day)
    {
        return EventsOn(day).Concat(entries.Where(e => !e.IsEvent && IsDay(e, day)));
    }

    /// <summary>Which events a change to a repeating event is for: 0 this one, 1 this and later, 2 all; null cancels.</summary>
    internal Func<Window, string, int?> askRepeatScope;

    private int? AskRepeatScope(Window owner, string verb)
    {
        if (askRepeatScope != null) return askRepeatScope(owner, verb);
        int? answer = null;
        var dialog = new Window
        {
            Owner = owner, Title = "繰り返しの予定", Width = 380, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false, Background = theme.Canvas, Foreground = theme.Ink,
            FontFamily = FontFamily
        };
        dialog.SourceInitialized += (sender, args) => theme.ApplyCaption(dialog);
        var body = new StackPanel { Margin = new Thickness(22) };
        body.Children.Add(Label("繰り返しの予定を" + verb, 19, theme.Ink, FontWeights.SemiBold));
        var text = Label("どの予定を" + verb + "かを選んでください。", 13, theme.Muted);
        text.Margin = new Thickness(0, 4, 0, 14);
        text.TextWrapping = TextWrapping.Wrap;
        body.Children.Add(text);
        var choices = new[] { "この予定だけ", "これ以降の予定", "すべての予定" };
        for (int index = 0; index < choices.Length; index++)
        {
            int value = index;
            var choice = Button(choices[index], () => { answer = value; dialog.Close(); }, primary: index == 0, card: index != 0);
            choice.Margin = new Thickness(0, 0, 0, 6);
            choice.HorizontalContentAlignment = HorizontalAlignment.Left;
            body.Children.Add(choice);
        }
        var cancel = Button("キャンセル", () => dialog.Close());
        cancel.IsCancel = true;
        cancel.HorizontalAlignment = HorizontalAlignment.Right;
        cancel.Margin = new Thickness(0, 6, 0, 0);
        body.Children.Add(cancel);
        dialog.Content = body;
        dialog.ShowDialog();
        return answer;
    }

    /// <summary>
    /// Saves an edited event or To Do. For a day of a repeating event, asks whether the change is for that day,
    /// that day and later, or all of them (2.4.0). Returns false when nothing was saved.
    /// </summary>
    private bool CommitEdit(Entry original, Entry edited, Window owner)
    {
        edited.Occurrence = null;
        // 2.4.1: the To Dos of the event, as edited with it (null when the editor did not show them).
        var tasks = edited.IsEvent ? editorTasks : null;
        var before = TasksOf(original).Select(t => t.Id).ToList();
        var series = original == null || !original.Occurrence.HasValue ? null : entries.FirstOrDefault(e => e.Id == original.Id);
        List<Entry> updated;
        Guid eventId = edited.Id;
        if (series == null)
        {
            updated = new List<Entry>(entries);
            int index = updated.FindIndex(item => item.Id == edited.Id);
            if (index < 0) updated.Add(edited);
            else updated[index] = edited;
            // The To Dos of an event move with it to its new day.
            if (index >= 0 && entries[index].IsEvent && entries[index].Date.HasValue && edited.Date.HasValue)
                MoveTasks(updated, edited.Id, d => true, edited.Id, (int)(edited.Date.Value.Date - entries[index].Date.Value.Date).TotalDays);
        }
        else
        {
            var scope = AskRepeatScope(owner, "変更する");
            if (!scope.HasValue) return false;
            updated = ChangeSeries(series, original.Occurrence.Value, edited, scope.Value, out eventId);
        }
        if (tasks != null && edited.Date.HasValue) PutTasks(updated, before, tasks, eventId, edited.Date.Value);
        return Save(updated, owner);
    }

    /// <summary>The entry list after a change to a repeating event, from <paramref name="day"/>, for the scope chosen.</summary>
    internal List<Entry> ChangeSeries(Entry series, DateTime day, Entry edited, int scope)
    {
        Guid eventId;
        return ChangeSeries(series, day, edited, scope, out eventId);
    }

    /// <summary>
    /// As above; <paramref name="eventId"/> is the event that <paramref name="day"/> is part of afterwards. The To Dos of the days
    /// changed go with them (2.4.1).
    /// </summary>
    internal List<Entry> ChangeSeries(Entry series, DateTime day, Entry edited, int scope, out Guid eventId)
    {
        var list = new List<Entry>(entries);
        day = day.Date;
        int shift = edited.Date.HasValue ? (int)(edited.Date.Value.Date - day).TotalDays : 0;
        int at = list.FindIndex(e => e.Id == series.Id);
        if (scope == 1 && day <= series.Date.Value.Date) scope = 2; // From the first day on is all of them.
        if (scope == 0)
        {
            var kept = series.Copy();
            kept.Skip = (kept.Skip ?? new List<string>()).Concat(new[] { RepeatKind.Key(day) }).Distinct().ToList();
            list[at] = kept;
            var single = edited.Copy();
            single.Id = Guid.NewGuid();
            single.Repeat = RepeatKind.None;
            single.RepeatDays = 0;
            single.RepeatEnd = null;
            single.Skip = null;
            list.Add(single);
            MoveTasks(list, series.Id, d => d == day, single.Id, shift);
            eventId = single.Id;
        }
        else if (scope == 1)
        {
            var before = series.Copy();
            before.RepeatEnd = RepeatKind.Key(day.AddDays(-1));
            list[at] = before;
            var later = edited.Copy();
            later.Id = Guid.NewGuid();
            if (later.Repeat != RepeatKind.None)
            {
                later.RepeatEnd = series.RepeatEnd;
                var skips = (series.Skip ?? new List<string>()).Where(key => string.CompareOrdinal(key, RepeatKind.Key(day)) >= 0).ToList();
                later.Skip = skips.Count == 0 ? null : skips;
            }
            list.Add(later);
            MoveTasks(list, series.Id, d => d >= day, later.Id, shift);
            eventId = later.Id;
        }
        else
        {
            var all = edited.Copy();
            all.Id = series.Id;
            // A new day moves the whole series by as many days.
            all.Date = series.Date.Value.Date.AddDays((edited.Date.Value.Date - day).TotalDays);
            if (all.Repeat != RepeatKind.None)
            {
                all.RepeatEnd = series.RepeatEnd;
                all.Skip = series.Skip == null ? null : new List<string>(series.Skip);
            }
            list[at] = all;
            MoveTasks(list, series.Id, d => true, series.Id, shift);
            eventId = series.Id;
        }
        return list;
    }

    /// <summary>Deletes an event or To Do; for a day of a repeating event, asks which ones (2.4.0).</summary>
    private bool CommitDelete(Entry original, Window owner)
    {
        var series = original.Occurrence.HasValue ? entries.FirstOrDefault(e => e.Id == original.Id) : null;
        if (series == null)
        {
            if (MessageBox.Show(owner, "「" + original.Title + "」を削除しますか？", "削除の確認",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return false;
            var left = entries.Where(item => item.Id != original.Id).ToList();
            MoveTasks(left, original.Id, d => true, null, 0); // Its To Dos stay, on their own (2.4.1).
            return Save(left, owner);
        }
        var scope = AskRepeatScope(owner, "削除する");
        if (!scope.HasValue) return false;
        return Save(DeleteFromSeries(series, original.Occurrence.Value, scope.Value), owner);
    }

    internal List<Entry> DeleteFromSeries(Entry series, DateTime day, int scope)
    {
        var list = new List<Entry>(entries);
        int at = list.FindIndex(e => e.Id == series.Id);
        if (scope == 1 && day <= series.Date.Value.Date) scope = 2;
        day = day.Date;
        // The To Dos of the days deleted stay, on their own (2.4.1).
        MoveTasks(list, series.Id, scope == 2 ? (Func<DateTime, bool>)(d => true) : scope == 1 ? (Func<DateTime, bool>)(d => d >= day) : d => d == day, null, 0);
        if (scope == 2) { list.RemoveAt(at); return list; }
        var kept = series.Copy();
        if (scope == 0) kept.Skip = (kept.Skip ?? new List<string>()).Concat(new[] { RepeatKind.Key(day) }).Distinct().ToList();
        else kept.RepeatEnd = RepeatKind.Key(day.AddDays(-1));
        list[at] = kept;
        return list;
    }

    /// <summary>The repeat field of the event editor. Returns nothing; the choice goes to <paramref name="change"/>.</summary>
    private Action RepeatField(Panel panel, int kind, int days, Func<DateTime?> date, Action<int, int> change)
    {
        AddFieldLabel(panel, "繰り返し");
        var options = new[] { "しない", "毎日", "毎週", "毎月", "曜日を選ぶ" };
        var row = new UniformGrid { Columns = options.Length, Margin = new Thickness(0, 0, -6, 6) };
        var dayRow = new UniformGrid { Columns = 7, Margin = new Thickness(0, 0, -4, 4) };
        var hint = Label("", 12, theme.Muted);
        hint.Margin = new Thickness(2, 0, 0, 9);
        hint.TextWrapping = TextWrapping.Wrap;
        var buttons = new List<Button>();
        var dayButtons = new List<Button>();
        Action show = null;
        show = () =>
        {
            for (int index = 0; index < buttons.Count; index++)
            {
                bool active = index == kind;
                buttons[index].Background = active ? theme.Tint : theme.Card;
                buttons[index].BorderBrush = active ? theme.Accent : theme.Line;
                System.Windows.Automation.AutomationProperties.SetName(buttons[index], "繰り返し " + options[index] + (active ? "（選択中）" : ""));
            }
            for (int day = 0; day < 7; day++)
            {
                bool on = (days >> day & 1) == 1;
                dayButtons[day].Background = on ? theme.Accent : theme.Card;
                dayButtons[day].Foreground = on ? theme.AccentInk : theme.Ink;
                dayButtons[day].BorderBrush = on ? theme.Accent : theme.Line;
                System.Windows.Automation.AutomationProperties.SetName(dayButtons[day], "曜日 " + RepeatKind.DayNames[day] + (on ? "（選択中）" : ""));
            }
            dayRow.Visibility = kind == RepeatKind.Days ? Visibility.Visible : Visibility.Collapsed;
            var start = date() ?? DateTime.Today;
            var sample = new Entry { IsEvent = true, Date = start, Repeat = kind, RepeatDays = days };
            hint.Text = kind == RepeatKind.None ? "この日だけの予定です。"
                : kind == RepeatKind.Days && (days & RepeatKind.AllDays) == 0 ? "繰り返す曜日を選んでください。"
                : RepeatKind.Text(sample) + "、" + start.ToString("M月d日", Ja) + "から繰り返します。変更や削除のときに、その日だけかどうかを選べます。";
        };
        for (int index = 0; index < options.Length; index++)
        {
            int value = index;
            var button = Button(options[index], () =>
            {
                kind = value;
                if (kind == RepeatKind.Days && (days & RepeatKind.AllDays) == 0) days = 1 << (int)(date() ?? DateTime.Today).DayOfWeek;
                change(kind, days);
                show();
            }, card: true);
            button.Margin = new Thickness(0, 0, 6, 0);
            button.Padding = new Thickness(2, 6, 2, 6);
            buttons.Add(button);
            row.Children.Add(button);
        }
        for (int day = 0; day < 7; day++)
        {
            int value = day;
            var button = Button(RepeatKind.DayNames[day], () => { days ^= 1 << value; change(kind, days); show(); }, card: true);
            button.Margin = new Thickness(0, 0, 4, 0);
            button.Padding = new Thickness(0, 5, 0, 5);
            dayButtons.Add(button);
            dayRow.Children.Add(button);
        }
        panel.Children.Add(row);
        panel.Children.Add(dayRow);
        panel.Children.Add(hint);
        show();
        return show;
    }
}
