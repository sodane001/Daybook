using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

/// <summary>
/// To Dos that belong to an event (2.4.1): the things to do in it. A To Do keeps its own fields and shows in the To Do list as
/// before; <see cref="Entry.EventId"/> names the event, and its date is the day of the event (for a repeating event, the day it is for).
/// </summary>
internal sealed partial class Dayledge
{
    /// <summary>The To Dos of an event on its day (for the copy of a repeating event, that day).</summary>
    internal List<Entry> TasksOf(Entry ev, IEnumerable<Entry> list = null)
    {
        if (ev == null || !ev.IsEvent || !ev.Date.HasValue) return new List<Entry>();
        return (list ?? entries).Where(e => !e.IsEvent && e.EventId == ev.Id && e.Date.HasValue && e.Date.Value.Date == ev.Date.Value.Date)
            .OrderBy(e => e.Done).ThenByDescending(e => e.Priority).ThenBy(e => e.Title, StringComparer.Ordinal).ToList();
    }

    /// <summary>The event a To Do belongs to, as shown on the To Do's day; null when it has none or the event is gone.</summary>
    internal Entry EventOf(Entry task)
    {
        if (task == null || task.IsEvent || !task.EventId.HasValue || !task.Date.HasValue) return null;
        return EventsOn(task.Date.Value).FirstOrDefault(e => e.Id == task.EventId.Value);
    }

    /// <summary>「To Do 1/3」 for an event with To Dos (done of all); empty otherwise.</summary>
    private string TaskCount(Entry ev)
    {
        var tasks = TasksOf(ev);
        return tasks.Count == 0 ? "" : "To Do " + tasks.Count(t => t.Done) + "/" + tasks.Count;
    }

    /// <summary>
    /// Moves the To Dos of an event along with a change to it: those of the days in <paramref name="moved"/> go to the event
    /// <paramref name="to"/> (null leaves them on their own) and shift by <paramref name="days"/>.
    /// </summary>
    private static void MoveTasks(List<Entry> list, Guid from, Func<DateTime, bool> moved, Guid? to, int days)
    {
        for (int index = 0; index < list.Count; index++)
        {
            var task = list[index];
            if (task.IsEvent || task.EventId != from || !task.Date.HasValue || !moved(task.Date.Value.Date)) continue;
            var copy = task.Copy();
            copy.EventId = to;
            if (to.HasValue) copy.Date = task.Date.Value.Date.AddDays(days);
            list[index] = copy;
        }
    }

    /// <summary>
    /// The To Dos edited in the event editor, saved with the event: those removed there are deleted, the rest belong to the
    /// event <paramref name="eventId"/> on <paramref name="day"/>.
    /// </summary>
    private static void PutTasks(List<Entry> list, IEnumerable<Guid> before, List<Entry> tasks, Guid eventId, DateTime day)
    {
        var keep = new HashSet<Guid>(tasks.Select(t => t.Id));
        list.RemoveAll(e => !e.IsEvent && before.Contains(e.Id) && !keep.Contains(e.Id));
        foreach (var task in tasks)
        {
            var copy = task.Copy();
            copy.IsEvent = false;
            copy.EventId = eventId;
            copy.Date = day.Date;
            int at = list.FindIndex(e => e.Id == copy.Id);
            if (at < 0) list.Add(copy);
            else list[at] = copy;
        }
    }

    /// <summary>The To Dos being edited in the event editor; null in the To Do editor. Saved with the event.</summary>
    internal List<Entry> editorTasks;

    /// <summary>The 「やること（To Do）」 part of the event editor: a checklist with a line to add more.</summary>
    private void TaskListField(Panel panel, Entry existing)
    {
        var tasks = existing == null ? new List<Entry>() : TasksOf(existing).Select(t => t.Copy()).ToList();
        editorTasks = tasks;
        AddFieldLabel(panel, "やること（To Do）");
        var rows = new StackPanel();
        // A long list scrolls, so the editor stays on the screen.
        var scroller = new ScrollViewer { Content = rows, MaxHeight = 160, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        scroller.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), scrollbarStyle);
        panel.Children.Add(scroller);
        var box = new TextBox
        {
            MaxLength = 120, Foreground = theme.Ink, Background = theme.Card, BorderBrush = theme.Line, CaretBrush = theme.Ink,
            SelectionBrush = theme.Accent, Padding = new Thickness(8, 5, 8, 4), FontSize = 13
        };
        System.Windows.Automation.AutomationProperties.SetName(box, "やることを入力");
        Action show = null;
        Action add = () =>
        {
            string text = box.Text.Trim();
            if (text.Length == 0) return;
            tasks.Add(new Entry { Id = Guid.NewGuid(), Title = text, Notes = "", Time = "", IsEvent = false });
            box.Text = "";
            show();
            box.Focus();
        };
        show = () =>
        {
            rows.Children.Clear();
            foreach (var task in tasks)
            {
                var item = task;
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 3) };
                var check = Button(Glyph(item.Done ? "\uE73A" : "\uE739", item.Done ? theme.Accent : theme.Muted, 15), () => { item.Done = !item.Done; show(); });
                check.Width = 28;
                check.Padding = new Thickness(0, 3, 0, 3);
                check.ToolTip = item.Done ? "未完了に戻す" : "完了にする";
                System.Windows.Automation.AutomationProperties.SetName(check, check.ToolTip + " " + item.Title);
                row.Children.Add(check);
                var remove = Button(Glyph("\uE711", theme.Muted, 11), () => { tasks.Remove(item); show(); });
                remove.Padding = new Thickness(6, 3, 6, 3);
                remove.ToolTip = "このやることを削除";
                System.Windows.Automation.AutomationProperties.SetName(remove, "削除 " + item.Title);
                DockPanel.SetDock(remove, Dock.Right);
                row.Children.Add(remove);
                var name = Label(item.Title, 13, item.Done ? theme.Muted : theme.Ink);
                name.VerticalAlignment = VerticalAlignment.Center;
                name.Margin = new Thickness(6, 0, 4, 0);
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                if (item.Done) name.TextDecorations = TextDecorations.Strikethrough;
                row.Children.Add(name);
                rows.Children.Add(row);
            }
        };
        var line = new DockPanel { Margin = new Thickness(0, 2, 0, 3) };
        var addButton = Button("追加", add, card: true);
        addButton.Margin = new Thickness(6, 0, 0, 0);
        System.Windows.Automation.AutomationProperties.SetName(addButton, "やることを追加");
        DockPanel.SetDock(addButton, Dock.Right);
        line.Children.Add(addButton);
        line.Children.Add(box);
        panel.Children.Add(line);
        box.PreviewKeyDown += (sender, args) => { if (args.Key == Key.Enter) { args.Handled = true; add(); } };
        var hint = Label("ここに書いたことは、この日の To Do になります（To Do の一覧にも出ます）。", 12, theme.Muted);
        hint.TextWrapping = TextWrapping.Wrap;
        hint.Margin = new Thickness(2, 0, 0, 9);
        panel.Children.Add(hint);
        show();
    }

    /// <summary>
    /// The 「予定」 field of the To Do editor: the events of the To Do's day to give it to, or none.
    /// Returns an action that shows the events again when the day changes.
    /// </summary>
    private Action EventPickerField(Panel panel, Func<DateTime?> date, Guid? selected, Action<Guid?> change)
    {
        AddFieldLabel(panel, "予定（省略可）");
        var choices = new WrapPanel { Margin = new Thickness(0, 0, 0, 3) };
        panel.Children.Add(choices);
        var hint = Label("", 12, theme.Muted);
        hint.TextWrapping = TextWrapping.Wrap;
        hint.Margin = new Thickness(2, 0, 0, 9);
        panel.Children.Add(hint);
        Action show = null;
        show = () =>
        {
            choices.Children.Clear();
            var day = date();
            var events = day.HasValue ? EventsOn(day.Value).OrderBy(e => e.Time ?? "").ToList() : new List<Entry>();
            if (selected.HasValue && !events.Any(e => e.Id == selected.Value))
            {
                selected = null; // The event is not on the new day.
                change(null);
            }
            Action<string, Guid?, Entry> option = (text, value, ev) =>
            {
                bool active = selected == value;
                FrameworkElement content = Label(text, 13, theme.Ink);
                if (ev != null)
                {
                    var both = new StackPanel { Orientation = Orientation.Horizontal };
                    var mark = Glyph(EntryGlyph(ev), theme.EntryInk(ev.Color), 12);
                    mark.Margin = new Thickness(0, 0, 5, 0);
                    both.Children.Add(mark);
                    both.Children.Add(content);
                    content = both;
                }
                var button = Button(content, () => { selected = value; change(value); show(); }, card: true);
                button.Margin = new Thickness(0, 0, 6, 5);
                button.Padding = new Thickness(9, 4, 9, 4);
                button.Background = active ? theme.Tint : theme.Card;
                button.BorderBrush = active ? theme.Accent : theme.Line;
                System.Windows.Automation.AutomationProperties.SetName(button, "予定 " + text + (active ? "（選択中）" : ""));
                choices.Children.Add(button);
            };
            option("なし", null, null);
            foreach (var ev in events) option((string.IsNullOrEmpty(ev.Time) ? "終日" : ev.Time) + " " + ev.Title, ev.Id, ev);
            hint.Text = !day.HasValue ? "日付を選ぶと、その日の予定に割り振れます。"
                : events.Count == 0 ? "この日の予定はありません。"
                : "選んだ予定の「やること」になります。";
        };
        show();
        return show;
    }

    /// <summary>The To Dos of an event under its row, each with its check button.</summary>
    private UIElement TaskRows(Entry ev)
    {
        var tasks = TasksOf(ev);
        if (tasks.Count == 0) return null;
        var list = new StackPanel { Margin = new Thickness(56, -4, 14, 8) };
        foreach (var task in tasks)
        {
            var item = task;
            var row = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
            var check = Button(Glyph(item.Done ? "\uE73A" : "\uE739", item.Done ? theme.Accent : theme.Muted, 14), () => Toggle(item));
            check.Width = 26;
            check.Padding = new Thickness(0, 2, 0, 2);
            check.ToolTip = item.Done ? "未完了に戻す" : "完了にする";
            System.Windows.Automation.AutomationProperties.SetName(check, check.ToolTip + " " + item.Title);
            row.Children.Add(check);
            var name = Label(item.Title, 13, item.Done ? theme.Muted : theme.Ink);
            name.VerticalAlignment = VerticalAlignment.Center;
            name.Margin = new Thickness(6, 0, 0, 0);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            if (item.Done) name.TextDecorations = TextDecorations.Strikethrough;
            row.Children.Add(name);
            list.Children.Add(row);
        }
        return list;
    }
}
