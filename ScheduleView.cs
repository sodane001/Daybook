using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

/// <summary>The schedule page: one day laid out hour by hour.</summary>
internal sealed partial class Dayledge
{
    private const int SchedulePage = 4;
    private const double HourHeight = 52;
    private const int ShortEvent = 30; // Minutes shown for an event without an end time.
    private DateTime scheduleDay = DateTime.Today;
    private bool scheduleJump = true;
    private double scheduleOffset;
    private FrameworkElement nowLine;
    private DateTime nowLineDay;
    private DispatcherTimer nowTimer;

    private sealed class Block
    {
        public Entry Entry;
        public int Start, End, Lane, Lanes;
        public bool Open;
    }

    internal static bool TryMinutes(string text, out int minutes)
    {
        DateTime value;
        minutes = 0;
        if (!DateTime.TryParseExact(text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out value)) return false;
        minutes = value.Hour * 60 + value.Minute;
        return true;
    }

    internal static string TimeRange(Entry entry)
    {
        if (string.IsNullOrEmpty(entry.Time)) return "終日";
        return string.IsNullOrEmpty(entry.EndTime) ? entry.Time : entry.Time + "–" + entry.EndTime;
    }

    /// <summary>Minutes from start to end, or null when either is missing or the end is not after the start.</summary>
    internal static int? DurationOf(string start, string end)
    {
        int from, to;
        if (!TryMinutes(start, out from) || !TryMinutes(end, out to) || to <= from) return null;
        return to - from;
    }

    /// <summary>The end time a length after the start, at most 23:59 of the same day.</summary>
    internal static string EndAfter(string start, int minutes)
    {
        int from;
        if (!TryMinutes(start, out from)) return "";
        return Clock(Math.Min(from + minutes, 23 * 60 + 59));
    }

    private static string Clock(int minutes)
    {
        return (minutes / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (minutes % 60).ToString("00", CultureInfo.InvariantCulture);
    }

    private void ShowSchedule(DateTime day)
    {
        scheduleDay = day.Date;
        scheduleJump = true;
        Navigate(SchedulePage);
    }

    /// <summary>Places the timed events of a day, side by side where they overlap.</summary>
    internal static List<Tuple<Entry, int, int, int, int>> Arrange(IEnumerable<Entry> events)
    {
        var blocks = PlaceBlocks(events);
        return blocks.Select(b => Tuple.Create(b.Entry, b.Start, b.End, b.Lane, b.Lanes)).ToList();
    }

    private static List<Block> PlaceBlocks(IEnumerable<Entry> events)
    {
        var blocks = new List<Block>();
        foreach (var entry in events)
        {
            int start, end;
            if (!TryMinutes(entry.Time, out start)) continue;
            bool open = !TryMinutes(entry.EndTime, out end) || end <= start;
            if (open) end = Math.Min(start + ShortEvent, 24 * 60);
            blocks.Add(new Block { Entry = entry, Start = start, End = end, Open = open });
        }
        blocks = blocks.OrderBy(b => b.Start).ThenByDescending(b => b.End).ThenBy(b => b.Entry.Title).ToList();
        var group = new List<Block>();
        var laneEnds = new List<int>();
        int groupEnd = -1;
        Action close = () =>
        {
            foreach (var block in group) block.Lanes = laneEnds.Count;
            group.Clear();
            laneEnds.Clear();
        };
        foreach (var block in blocks)
        {
            if (group.Count > 0 && block.Start >= groupEnd) close();
            int lane = laneEnds.FindIndex(end => end <= block.Start);
            if (lane < 0)
            {
                lane = laneEnds.Count;
                laneEnds.Add(block.End);
            }
            else laneEnds[lane] = block.End;
            block.Lane = lane;
            groupEnd = Math.Max(group.Count == 0 ? block.End : groupEnd, block.End);
            group.Add(block);
        }
        close();
        return blocks;
    }

    /// <summary>Minutes of the day covered by events that have both times.</summary>
    internal static int BusyMinutes(IEnumerable<Entry> events)
    {
        var busy = new bool[24 * 60];
        foreach (var entry in events)
        {
            int start, end;
            if (!TryMinutes(entry.Time, out start) || !TryMinutes(entry.EndTime, out end)) continue;
            for (int minute = start; minute < end; minute++) busy[minute] = true;
        }
        return busy.Count(value => value);
    }

    private void DrawSchedule()
    {
        DateTime day = scheduleDay;
        DateTime today = DateTime.Today;
        nowLine = null;
        Header("スケジュール", "1日の予定を時間ごとに管理", "予定を追加", () => Edit(null, true, day));

        var toolbar = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        controls.Children.Add(CalendarButton("今日", "今日へ移動", () => ShowSchedule(DateTime.Today)));
        var previous = CalendarButton("‹", "前の日", () => ShowSchedule(day.AddDays(-1)));
        previous.IsEnabled = day > DateTime.MinValue.Date;
        controls.Children.Add(previous);
        var next = CalendarButton("›", "次の日", () => ShowSchedule(day.AddDays(1)));
        next.IsEnabled = day < DateTime.MaxValue.Date;
        controls.Children.Add(next);
        DockPanel.SetDock(controls, Dock.Right);
        toolbar.Children.Add(controls);

        var events = EventsOn(day).Where(e => !e.NotInSchedule).ToList();
        var timed = events.Where(e => !string.IsNullOrEmpty(e.Time)).ToList();
        var heading = new StackPanel();
        var date = new StackPanel { Orientation = Orientation.Horizontal };
        date.Children.Add(Label(day.ToString("M月d日（dddd）", Ja), 22, WeekendInk(day.DayOfWeek, theme.Ink), FontWeights.SemiBold));
        if (day == today)
        {
            var mark = new Border
            {
                Background = theme.Tint, BorderBrush = theme.Accent, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5), Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center, Child = Label("今日", 12, theme.Accent, FontWeights.SemiBold)
            };
            date.Children.Add(mark);
        }
        heading.Children.Add(date);
        int busy = BusyMinutes(timed);
        string summary = timed.Count == 0 ? "時間の決まった予定はありません"
            : "時間の決まった予定 " + timed.Count + " 件" + (busy > 0 ? "・予定が入っている時間 " + Duration(busy) : "");
        string routine = RoutineText(day);
        heading.Children.Add(Label(summary + (routine == null ? "" : "　" + routine), 13, theme.Muted));
        toolbar.Children.Add(heading);
        content.Children.Add(toolbar);

        var allDay = events.Where(e => string.IsNullOrEmpty(e.Time))
            .Concat(entries.Where(e => !e.IsEvent && IsDay(e, day)).OrderBy(e => e.Done).ThenByDescending(e => e.Priority))
            .ToList();
        int calendarOnly = EventsOn(day).Count(e => e.NotInSchedule);
        if (calendarOnly > 0)
        {
            var note = Label("カレンダーだけに表示する予定が " + calendarOnly + " 件あります。", 12, theme.Muted);
            note.Margin = new Thickness(2, -6, 0, 12);
            content.Children.Add(note);
        }
        if (allDay.Count > 0)
            AddSection(content, "終日の予定・この日の To Do", allDay, null, Button("＋  To Do", () => Edit(null, false, day)));

        var timeline = Timeline(day, timed);
        var frame = new ScrollViewer
        {
            Content = timeline, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false
        };
        frame.Resources.Add(typeof(ScrollBar), scrollbarStyle);
        var card = Card(frame, new Thickness(0));
        content.Children.Add(card);
        if (allDay.Count == 0)
        {
            var hint = Label("空いている時間を押すと、その時刻から予定を追加できます。", 12, theme.Muted);
            hint.Margin = new Thickness(2, 8, 0, 0);
            content.Children.Add(hint);
        }

        // The hours scroll inside the card so the day and its controls stay in view.
        var outer = scroll;
        Action fit = () =>
        {
            if (!card.IsLoaded || outer.ViewportHeight <= 0) return;
            double top = card.TranslatePoint(new Point(0, 0), content).Y;
            frame.Height = Math.Max(300, outer.ViewportHeight - top - 26 - (allDay.Count == 0 ? 26 : 0));
        };
        outer.SizeChanged += (sender, args) => fit();
        frame.ScrollChanged += (sender, args) => { if (frame.IsLoaded) scheduleOffset = frame.VerticalOffset; };
        bool jump = scheduleJump;
        scheduleJump = false;
        double keep = scheduleOffset;
        card.Loaded += (sender, args) =>
        {
            fit();
            frame.UpdateLayout();
            if (!jump)
            {
                frame.ScrollToVerticalOffset(keep);
                return;
            }
            int hour = day == today ? Math.Max(0, DateTime.Now.Hour - 1)
                : timed.Count > 0 ? timed.Min(e => { int m; TryMinutes(e.Time, out m); return m; }) / 60 : 8;
            frame.ScrollToVerticalOffset(hour * HourHeight);
        };

        if (nowTimer == null)
        {
            nowTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            nowTimer.Tick += (sender, args) =>
            {
                if (page != SchedulePage || nowLine == null) return;
                if (nowLineDay != DateTime.Today) Draw();
                else Canvas.SetTop(nowLine, NowTop());
            };
            nowTimer.Start();
            Closed += (sender, args) => nowTimer.Stop();
        }
    }

    private static string Duration(int minutes)
    {
        if (minutes < 60) return minutes + "分";
        return minutes / 60 + "時間" + (minutes % 60 > 0 ? minutes % 60 + "分" : "");
    }

    private static double NowTop()
    {
        var now = DateTime.Now;
        return (now.Hour * 60 + now.Minute) * HourHeight / 60 - 5;
    }

    private Grid Timeline(DateTime day, List<Entry> timed)
    {
        var grid = new Grid { Height = 24 * HourHeight, Margin = new Thickness(0, 12, 14, 12) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(62) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int hour = 0; hour < 24; hour++)
        {
            double top = hour * HourHeight;
            var label = Label(Clock(hour * 60), 12, theme.Muted);
            label.VerticalAlignment = VerticalAlignment.Top;
            label.HorizontalAlignment = HorizontalAlignment.Right;
            label.Margin = new Thickness(0, Math.Max(0, top - 8), 12, 0);
            grid.Children.Add(label);

            int start = hour * 60;
            int end = hour == 23 ? 23 * 60 + 59 : start + 60;
            var slot = Button(null, () => Edit(null, true, day, Clock(start), Clock(end)));
            slot.Height = HourHeight;
            slot.MinHeight = 0;
            slot.VerticalAlignment = VerticalAlignment.Top;
            slot.Margin = new Thickness(0, top, 0, 0);
            slot.ToolTip = Clock(start) + " から予定を追加";
            System.Windows.Automation.AutomationProperties.SetName(slot, day.ToString("M月d日", Ja) + " " + Clock(start) + " から予定を追加");
            Grid.SetColumn(slot, 1);
            grid.Children.Add(slot);

            grid.Children.Add(Rule(top, theme.Line, 1));
            grid.Children.Add(Rule(top + HourHeight / 2, theme.Line, 0.45));
        }
        grid.Children.Add(Rule(24 * HourHeight - 1, theme.Line, 1));

        var layer = new Canvas();
        Grid.SetColumn(layer, 1);
        grid.Children.Add(layer);
        // 2.4.1: the wake and sleep times, as marks of their own under and over the events.
        var routineSizes = new List<Action<double>>();
        AddRoutineMarks(day, layer, routineSizes);
        var blocks = PlaceBlocks(timed);
        var placed = new List<KeyValuePair<FrameworkElement, Block>>();
        foreach (var block in blocks)
        {
            var element = EventBlock(block);
            Canvas.SetTop(element, block.Start * HourHeight / 60 + 1);
            layer.Children.Add(element);
            placed.Add(new KeyValuePair<FrameworkElement, Block>(element, block));
        }
        if (day == DateTime.Today)
        {
            var line = new Grid { Height = 10, IsHitTestVisible = false };
            line.Children.Add(new Border { Height = 2, Background = theme.Warning, Margin = new Thickness(4, 0, 0, 0) });
            line.Children.Add(new Ellipse { Width = 10, Height = 10, Fill = theme.Warning, HorizontalAlignment = HorizontalAlignment.Left });
            Canvas.SetTop(line, NowTop());
            Canvas.SetLeft(line, -5);
            layer.Children.Add(line);
            nowLine = line;
            nowLineDay = day;
            System.Windows.Automation.AutomationProperties.SetName(line, "現在の時刻");
        }
        layer.SizeChanged += (sender, args) =>
        {
            double width = Math.Max(0, layer.ActualWidth - 2);
            foreach (var item in placed)
            {
                double lane = width / item.Value.Lanes;
                Canvas.SetLeft(item.Key, item.Value.Lane * lane + 2);
                item.Key.Width = Math.Max(0, lane - 3);
            }
            if (nowLine != null) nowLine.Width = width + 5;
            foreach (var size in routineSizes) size(width);
        };
        return grid;
    }

    private Border Rule(double top, Brush color, double opacity)
    {
        var rule = new Border { Height = 1, Background = color, Opacity = opacity, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, top, 0, 0), IsHitTestVisible = false };
        Grid.SetColumn(rule, 1);
        return rule;
    }

    private FrameworkElement EventBlock(Block block)
    {
        var entry = block.Entry;
        var button = Button(null, () => Edit(entry, true, entry.Date), card: true);
        button.Background = theme.EntryTint(entry.Color); // 2.4.0: the event's own colour.
        button.MinHeight = 0;
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        ShowEventBlock(button, entry, block.Start, block.End, block.Open);
        System.Windows.Automation.AutomationProperties.SetName(button, (block.Open ? entry.Time : TimeRange(entry)) + " " + entry.Title + "、編集");
        AttachEventDrag(button, block);
        return button;
    }

    /// <summary>Fills an event block for the given times; also used while the block is dragged.</summary>
    private void ShowEventBlock(Button button, Entry entry, int start, int end, bool open)
    {
        double height = Math.Max(20, (end - start) * HourHeight / 60 - 2);
        string range = open ? Clock(start) : Clock(start) + "–" + Clock(end);
        // Each event shows how long it lasts (2.2.3); while dragged, the length follows.
        string length = open ? "" : "（" + DurationText(end - start) + "）";
        // 2.4.1: how many of its To Dos are done.
        var tasks = TasksOf(entry);
        string count = TaskCount(entry);
        if (count.Length > 0) count = "・" + count;
        var words = new StackPanel();
        if (height < 40)
        {
            var line = Label(range + length + "  " + entry.Title + (count.Length > 0 ? "  " + count : ""), 12, theme.Ink, FontWeights.SemiBold);
            line.TextTrimming = TextTrimming.CharacterEllipsis;
            words.Children.Add(WithIcon(entry, line, 12));
        }
        else
        {
            var title = Label(entry.Title, 13, theme.Ink, FontWeights.SemiBold);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            words.Children.Add(WithIcon(entry, title, 13));
            words.Children.Add(Label(range + length + count, 11, theme.Muted));
            if (height >= 80 && !string.IsNullOrWhiteSpace(entry.Notes))
            {
                var notes = Label(entry.Notes, 11, theme.Muted);
                notes.TextWrapping = TextWrapping.Wrap;
                notes.TextTrimming = TextTrimming.CharacterEllipsis;
                notes.MaxHeight = height - 48;
                words.Children.Add(notes);
            }
        }
        var bar = new Border { Width = 3, Background = theme.EntryInk(entry.Color), CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 7, 0) };
        var row = new DockPanel();
        row.Children.Add(bar);
        row.Children.Add(words);
        button.Content = row;
        button.Height = height;
        button.Padding = new Thickness(5, height < 40 ? 1 : 4, 6, 2);
        button.VerticalContentAlignment = height < 40 ? VerticalAlignment.Center : VerticalAlignment.Top;
        button.ToolTip = entry.Title + "\n" + (open ? range + "（終了時刻なし）" : range + length)
            + (string.IsNullOrWhiteSpace(entry.Notes) ? "" : "\n" + entry.Notes)
            + string.Concat(tasks.Select(task => "\n" + (task.Done ? "☑ " : "☐ ") + task.Title))
            + "\n上下の端をドラッグして長さを、長押ししてから上下に動かして時刻を変えられます。";
        Canvas.SetTop(button, start * HourHeight / 60 + 1);
    }

    private const int SnapMinutes = 5;
    private const double EdgeGrip = 7;
    private const int LastMinute = 23 * 60 + 59;
    private const int HoldMilliseconds = 400;
    private const double HoldWobble = 10;

    private enum DragKind { None, Waiting, Top, Bottom, Move }

    /// <summary>
    /// The times a drag gives (2.2.2). Top and Bottom change one end, Move keeps the length.
    /// The change is rounded to 5 minutes and kept within the day, and an event stays at least 5 minutes long.
    /// </summary>
    internal static Tuple<int, int> DragTimes(int kind, int start, int end, double movedMinutes)
    {
        int delta = (int)Math.Round(movedMinutes / SnapMinutes) * SnapMinutes;
        if (kind == (int)DragKind.Top) return Tuple.Create(Math.Max(0, Math.Min(start + delta, end - SnapMinutes)), end);
        if (kind == (int)DragKind.Bottom) return Tuple.Create(start, Math.Min(LastMinute, Math.Max(end + delta, start + SnapMinutes)));
        int length = end - start;
        int moved = Math.Max(0, Math.Min(start + delta, LastMinute - length));
        return Tuple.Create(moved, moved + length);
    }

    /// <summary>
    /// Drag the top or bottom edge to change the start or the end; press and hold, then move up or down, to move the event.
    /// A short press still opens the editor.
    /// </summary>
    private void AttachEventDrag(Button button, Block block)
    {
        var entry = block.Entry;
        Stylus.SetIsPressAndHoldEnabled(button, false);
        var kind = DragKind.None;
        double downY = 0;
        Point downPoint = new Point();
        int start = block.Start, end = block.End;
        var hold = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(HoldMilliseconds) };
        var held = new System.Diagnostics.Stopwatch();
        Func<FrameworkElement> layer = () => VisualTreeHelper.GetParent(button) as FrameworkElement;
        Action beginMove = () =>
        {
            hold.Stop();
            kind = DragKind.Move;
            button.Opacity = 0.85;
            Panel.SetZIndex(button, 5);
            button.Cursor = Cursors.SizeAll;
        };
        Action restore = () =>
        {
            button.Opacity = 1;
            Panel.SetZIndex(button, 0);
            ShowEventBlock(button, entry, block.Start, block.End, block.Open);
        };
        hold.Tick += (sender, args) =>
        {
            hold.Stop();
            if (kind != DragKind.Waiting || Mouse.LeftButton != MouseButtonState.Pressed) return;
            beginMove();
        };
        button.PreviewMouseLeftButtonDown += (sender, args) =>
        {
            if (layer() == null) return;
            var point = args.GetPosition(button);
            kind = point.Y <= EdgeGrip ? DragKind.Top : point.Y >= button.ActualHeight - EdgeGrip ? DragKind.Bottom : DragKind.Waiting;
            if (kind == DragKind.Waiting) { hold.Start(); held.Restart(); }
            else Panel.SetZIndex(button, 5);
            downY = args.GetPosition(layer()).Y;
            downPoint = point;
            start = block.Start;
            end = block.End;
            button.CaptureMouse();
            args.Handled = true;
        };
        button.PreviewMouseMove += (sender, args) =>
        {
            var point = args.GetPosition(button);
            if (kind == DragKind.None)
            {
                button.Cursor = point.Y <= EdgeGrip || point.Y >= button.ActualHeight - EdgeGrip ? Cursors.SizeNS : null;
                return;
            }
            if (kind == DragKind.Waiting)
            {
                // The timer can be late while the pointer already moves, so the time held decides (2.2.3).
                if (held.ElapsedMilliseconds >= HoldMilliseconds) beginMove();
                else
                {
                    // Moving clearly before the press is held long enough is not a move; a small wobble is allowed.
                    if (Math.Abs(point.Y - downPoint.Y) > HoldWobble || Math.Abs(point.X - downPoint.X) > HoldWobble)
                    {
                        hold.Stop();
                        kind = DragKind.None;
                        button.ReleaseMouseCapture();
                    }
                    return;
                }
            }
            var parent = layer();
            if (parent == null) return;
            double y = args.GetPosition(parent).Y;
            var times = DragTimes((int)kind, block.Start, block.End, (y - downY) * 60 / HourHeight);
            start = times.Item1;
            end = times.Item2;
            ShowEventBlock(button, entry, start, end, block.Open && kind != DragKind.Bottom);
            ScrollWhileDragging(button, args);
            args.Handled = true;
        };
        button.PreviewMouseLeftButtonUp += (sender, args) =>
        {
            hold.Stop();
            if (kind == DragKind.Waiting && held.ElapsedMilliseconds >= HoldMilliseconds && layer() != null)
            {
                // Held long enough and let go before the timer came: still a move to where it was let go.
                var times = DragTimes((int)DragKind.Move, block.Start, block.End, (args.GetPosition(layer()).Y - downY) * 60 / HourHeight);
                start = times.Item1;
                end = times.Item2;
                kind = DragKind.Move;
            }
            var finished = kind;
            kind = DragKind.None;
            if (button.IsMouseCaptured) button.ReleaseMouseCapture();
            args.Handled = true;
            if (finished == DragKind.Waiting)
            {
                restore();
                Edit(entry, true, entry.Date);
                return;
            }
            if (finished == DragKind.None) return;
            if (start == block.Start && end == block.End) { restore(); return; }
            var moved = entry.Copy(); // Every field, the colour and icon too (2.4.0).
            moved.Time = Clock(start);
            moved.EndTime = block.Open && finished != DragKind.Bottom ? entry.EndTime : Clock(end);
            if (!CommitEdit(entry, moved, this)) restore(); // A repeating event asks which days (2.4.0).
        };
        button.LostMouseCapture += (sender, args) =>
        {
            if (kind == DragKind.None) return;
            hold.Stop();
            kind = DragKind.None;
            restore();
        };
        button.MouseLeave += (sender, args) => { if (kind == DragKind.None) button.Cursor = null; };
    }

    /// <summary>Scrolls the hours when a dragged event comes near the top or bottom of the visible part.</summary>
    private static void ScrollWhileDragging(FrameworkElement element, MouseEventArgs args)
    {
        DependencyObject parent = element;
        while (parent != null && !(parent is ScrollViewer)) parent = VisualTreeHelper.GetParent(parent);
        var viewer = parent as ScrollViewer;
        if (viewer == null) return;
        double y = args.GetPosition(viewer).Y;
        if (y < 24) viewer.ScrollToVerticalOffset(viewer.VerticalOffset - 12);
        else if (y > viewer.ViewportHeight - 24) viewer.ScrollToVerticalOffset(viewer.VerticalOffset + 12);
    }
    /// <summary>The title with the icon of the event before it (2.4.0).</summary>
    private FrameworkElement WithIcon(Entry entry, TextBlock text, double size)
    {
        var icon = EntryIcons.For(entry);
        if (icon == null) return text;
        var row = new DockPanel();
        var mark = Glyph(icon.Glyph, theme.EntryInk(entry.Color), size);
        mark.Margin = new Thickness(0, 0, 5, 0);
        row.Children.Add(mark);
        row.Children.Add(text);
        return row;
    }

    private bool InSchedule(Entry entry, DateTime day)
    {
        return entry.IsEvent && !entry.NotInSchedule && IsDay(entry, day);
    }

    /// <summary>A short look at today's schedule for the today page.</summary>
    private void AddTodaySchedule(DateTime today)
    {
        var blocks = PlaceBlocks(EventsOn(today).Where(e => !e.NotInSchedule));
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var open = Button("スケジュールを開く", () => ShowSchedule(today));
        DockPanel.SetDock(open, Dock.Right);
        header.Children.Add(open);
        header.Children.Add(Label("今日のスケジュール", 18, theme.Ink, FontWeights.SemiBold));
        content.Children.Add(header);
        var body = new StackPanel { Margin = new Thickness(15, 13, 15, 13) };
        content.Children.Add(Card(body, new Thickness(0, 0, 0, 20)));
        string routine = RoutineText(today);
        if (routine != null)
        {
            var times = Label(routine, 12, theme.Muted);
            times.Margin = new Thickness(0, 0, 0, 8);
            body.Children.Add(times);
        }
        if (blocks.Count == 0)
        {
            body.Children.Add(Label("時間の決まった予定はありません。", 13, theme.Muted));
            var hint = Label("スケジュールで、時間ごとに予定を入れられます。", 12, theme.Muted);
            hint.Margin = new Thickness(0, 3, 0, 0);
            body.Children.Add(hint);
            return;
        }
        var now = DateTime.Now;
        int minute = now.Hour * 60 + now.Minute;
        var current = blocks.Where(b => b.Start <= minute && minute < b.End).OrderBy(b => b.End).FirstOrDefault();
        var next = blocks.Where(b => b.Start > minute).OrderBy(b => b.Start).FirstOrDefault();
        if (current != null) body.Children.Add(StatusLine("いま", TimeRange(current.Entry) + "　" + current.Entry.Title,
            current.Open ? null : "あと " + Duration(current.End - minute)));
        if (next != null) body.Children.Add(StatusLine("次", TimeRange(next.Entry) + "　" + next.Entry.Title,
            Duration(next.Start - minute) + "後"));
        if (current == null && next == null) body.Children.Add(Label("今日の時間の決まった予定は、すべて終わりました。", 13, theme.Muted));

        int first = Math.Min(8, blocks.Min(b => b.Start) / 60), last = Math.Max(20, (blocks.Max(b => b.End) + 59) / 60);
        double span = (last - first) * 60;
        var bar = new Canvas { Height = 18, Background = theme.Hover, Margin = new Thickness(0, 12, 0, 4), ClipToBounds = true };
        var marks = new List<KeyValuePair<FrameworkElement, Block>>();
        foreach (var block in blocks)
        {
            var piece = new Border
            {
                Height = 18, CornerRadius = new CornerRadius(3), Background = block.End <= minute ? theme.Muted : theme.EntryInk(block.Entry.Color),
                Opacity = block.End <= minute ? 0.45 : 1, ToolTip = TimeRange(block.Entry) + " " + block.Entry.Title
            };
            bar.Children.Add(piece);
            marks.Add(new KeyValuePair<FrameworkElement, Block>(piece, block));
        }
        Border line = null;
        if (minute >= first * 60 && minute <= last * 60)
        {
            line = new Border { Width = 2, Height = 18, Background = theme.Warning };
            bar.Children.Add(line);
        }
        bar.SizeChanged += (sender, args) =>
        {
            double width = bar.ActualWidth;
            foreach (var mark in marks)
            {
                double left = (mark.Value.Start - first * 60) / span * width;
                Canvas.SetLeft(mark.Key, left + 1);
                mark.Key.Width = Math.Max(3, (mark.Value.End - mark.Value.Start) / span * width - 2);
            }
            if (line != null) Canvas.SetLeft(line, (minute - first * 60) / span * width - 1);
        };
        var bordered = new Border { CornerRadius = new CornerRadius(4), ClipToBounds = true, Child = bar };
        body.Children.Add(bordered);
        var scale = new Grid();
        foreach (int hour in new[] { first, (first + last) / 2, last })
        {
            var label = Label(Clock(hour * 60), 11, theme.Muted);
            label.HorizontalAlignment = hour == first ? HorizontalAlignment.Left : hour == last ? HorizontalAlignment.Right : HorizontalAlignment.Center;
            scale.Children.Add(label);
        }
        body.Children.Add(scale);
        int done = blocks.Count(b => b.End <= minute);
        var count = Label("時間の決まった予定 " + blocks.Count + " 件のうち " + done + " 件が終了", 12, theme.Muted);
        count.Margin = new Thickness(0, 6, 0, 0);
        body.Children.Add(count);
    }

    private UIElement StatusLine(string caption, string text, string note)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
        var badge = new Border
        {
            Background = theme.Tint, BorderBrush = theme.Accent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5),
            Padding = new Thickness(7, 1, 7, 2), Margin = new Thickness(0, 0, 10, 0), MinWidth = 40,
            VerticalAlignment = VerticalAlignment.Center, Child = Label(caption, 12, theme.Accent, FontWeights.SemiBold)
        };
        ((TextBlock)badge.Child).HorizontalAlignment = HorizontalAlignment.Center;
        row.Children.Add(badge);
        if (note != null)
        {
            var after = Label(note, 12, theme.Muted);
            after.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(after, Dock.Right);
            row.Children.Add(after);
        }
        var words = Label(text, 14, theme.Ink, FontWeights.SemiBold);
        words.TextTrimming = TextTrimming.CharacterEllipsis;
        row.Children.Add(words);
        return row;
    }
}