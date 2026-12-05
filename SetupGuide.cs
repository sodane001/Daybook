using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

/// <summary>
/// The guide shown the first time Dayledge opens (2.2.2): a few pages, inside the main window, that choose the settings of this PC.
/// It appears while no settings file exists, and finishing or skipping it writes one, so it is shown only once.
/// </summary>
internal sealed partial class Dayledge
{
    private const int GuidePages = 5;

    /// <summary>What has been chosen so far. Null while the guide is not shown.</summary>
    private sealed class GuideState
    {
        public AppSettings Draft;
        public bool Left, AutoStart, CurrentAutoStart;
        public int Step;
        public string[] Wake, Sleep; // 2.4.0: times to wake up and go to bed, Sunday first; null for none.
    }

    private GuideState guide;

    /// <summary>Opens the guide in place of the pages, when this PC has no settings yet.</summary>
    private void OfferSetupGuide()
    {
        if (!File.Exists(AppSettings.PathIn(store.FolderPath))) StartGuide();
    }

    internal void StartGuide()
    {
        bool autoStart;
        try { autoStart = AutoStart; }
        catch (Exception) { autoStart = false; }
        guide = new GuideState { Draft = settings.Copy(), Left = miniOnLeft, AutoStart = autoStart, CurrentAutoStart = autoStart,
            Wake = Routine.Week(settings, Routine.Wake), Sleep = Routine.Week(settings, Routine.Sleep) };
        Draw();
    }

    /// <summary>Leaves the guide. With apply, the choices are saved and used; without, the current settings are kept.</summary>
    private void EndGuide(bool apply)
    {
        var state = guide;
        if (apply)
        {
            // 2.4.1: the wake and sleep times are settings of their own.
            Routine.SetWeek(state.Draft, Routine.Wake, state.Wake);
            Routine.SetWeek(state.Draft, Routine.Sleep, state.Sleep);
        }
        var chosen = apply ? state.Draft : settings;
        try { if (apply || !File.Exists(AppSettings.PathIn(store.FolderPath))) chosen.Save(store.FolderPath); }
        catch (Exception error)
        {
            MessageBox.Show(this, "設定を保存できませんでした。\n" + error.Message, "Dayledge", MessageBoxButton.OK, MessageBoxImage.Error);
            if (apply) return;
        }
        guide = null;
        if (apply)
        {
            settings = chosen;
            if (state.Left != miniOnLeft) ChooseMiniSide(state.Left);
            if (state.AutoStart != state.CurrentAutoStart)
            {
                try { SetAutoStart(state.AutoStart); }
                catch (Exception error) { MessageBox.Show(this, "自動起動の設定を変更できませんでした。\n" + error.Message, "Dayledge"); }
            }
        }
        page = 0;
        scroll = null;
        ApplyTaskbarMode();
        Draw();
    }

    /// <summary>The guide fills the window; the pages and their sidebar come back when it ends.</summary>
    private void DrawGuide()
    {
        var state = guide;
        var draft = state.Draft;
        int step = state.Step;
        var body = new StackPanel { Width = 560, Margin = new Thickness(28, 36, 28, 28), HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center };
        var outer = new ScrollViewer
        {
            Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Background = theme.Canvas
        };
        outer.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), scrollbarStyle);
        Content = outer;
        Action redraw = Draw;

        var dots = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 18) };
        for (int index = 0; index < GuidePages; index++)
            dots.Children.Add(new Border { Width = index == step ? 22 : 8, Height = 8, CornerRadius = new CornerRadius(4),
                Margin = new Thickness(0, 0, 6, 0), Background = index <= step ? theme.Accent : theme.Line });
        var count = Label((step + 1) + " / " + GuidePages, 12, theme.Muted);
        count.Margin = new Thickness(6, 0, 0, 0);
        dots.Children.Add(count);
        body.Children.Add(dots);

        if (step == 0) GuideWelcome(body);
        else if (step == 1)
        {
            GuideHeading(body, "タスクバーの表示", "今日の予定と To Do を、タスクバーの上に小さく表示します。");
            body.Children.Add(GuideStripPreview(draft.TaskbarMode, state.Left));
            var rows = new StackPanel();
            SettingRow(rows, "表示するとき", "「常に表示」にすると、Dayledge を開いている間も閉じている間も表示します。",
                new[] { "最小化したとき", "常に表示", "表示しない" }, draft.TaskbarMode, value => { draft.TaskbarMode = value; redraw(); });
            SettingRow(rows, "表示する位置", "タスクバーの左側か右側を選べます。",
                new[] { "左側", "右側" }, state.Left ? 0 : 1, value => { state.Left = value == 0; redraw(); });
            SettingRow(rows, "全画面表示のとき", "動画、ゲーム、スライドショーなどを全画面で表示している間は隠します。",
                new[] { "隠す", "隠さない" }, draft.KeepOnFullscreen ? 1 : 0, value => { draft.KeepOnFullscreen = value == 1; redraw(); });
            body.Children.Add(Card(rows, new Thickness(0)));
        }
        else if (step == 2)
        {
            GuideHeading(body, "起動と終了", "Dayledge を閉じたときと、Windows を起動したときの動きを選びます。");
            var rows = new StackPanel();
            SettingRow(rows, "閉じるボタン（×）", "通知領域に残すと、画面を閉じている間も Google 連携の同期とタスクバーの表示が続きます。",
                new[] { "通知領域に残す", "終了する" }, draft.QuitOnClose ? 1 : 0, value => { draft.QuitOnClose = value == 1; redraw(); });
            SettingRow(rows, "Windows の起動時", "自動で起動すると、画面は開かずに通知領域だけで動きます。",
                new[] { "自動で起動する", "起動しない" }, state.AutoStart ? 0 : 1, value => { state.AutoStart = value == 0; redraw(); });
            body.Children.Add(Card(rows, new Thickness(0)));
        }
        else if (step == 3)
        {
            GuideHeading(body, "起きる・寝る時刻", "毎日何時に起きて何時に寝るかを、曜日ごとに設定できます。スケジュールに「起きる」「寝る」の印と、寝ている時間の色で表示します（予定とは別です）。"
                + "設定しないときは「なし」のまま次へ進んでください。あとから「設定」やスケジュールで変えられます。");
            var rows = new StackPanel { Margin = new Thickness(16, 12, 16, 10) };
            RoutineEditor(rows, state.Wake, state.Sleep, () => { });
            body.Children.Add(Card(rows, new Thickness(0)));
        }
        else
        {
            GuideHeading(body, "準備ができました", "次の設定で始めます。あとから左の「設定」でいつでも変えられます。");
            var rows = new StackPanel { Margin = new Thickness(16, 10, 16, 10) };
            GuideSummary(rows, "タスクバーの表示", new[] { "最小化したとき", "常に表示", "表示しない" }[draft.TaskbarMode]
                + (draft.TaskbarMode == AppSettings.TaskbarNever ? "" : "・" + (state.Left ? "左側" : "右側")));
            GuideSummary(rows, "全画面表示のとき", draft.KeepOnFullscreen ? "隠さない" : "隠す");
            GuideSummary(rows, "閉じるボタン（×）", draft.QuitOnClose ? "終了する" : "通知領域に残す");
            GuideSummary(rows, "Windows の起動時", state.AutoStart ? "自動で起動する" : "起動しない");
            GuideSummary(rows, "起きる時刻", Routine.Summary(state.Wake));
            GuideSummary(rows, "寝る時刻", Routine.Summary(state.Sleep));
            body.Children.Add(Card(rows, new Thickness(0, 0, 0, 14)));
            var google = Label("ほかの PC と予定や To Do を共有したいときは、左の「Google 連携」から設定できます（任意）。", 13, theme.Muted);
            google.TextWrapping = TextWrapping.Wrap;
            body.Children.Add(google);
        }

        var actions = new DockPanel { Margin = new Thickness(0, 22, 0, 0), LastChildFill = false };
        if (step < GuidePages - 1)
        {
            var skip = Button("スキップ", () => EndGuide(false));
            skip.ToolTip = "今の設定のまま始めます";
            actions.Children.Add(skip);
        }
        var next = Button(step == 0 ? "設定を始める" : step == GuidePages - 1 ? "始める" : "次へ", () =>
        {
            if (step == GuidePages - 1) EndGuide(true);
            else { state.Step++; redraw(); }
        }, primary: true);
        next.MinWidth = 96;
        DockPanel.SetDock(next, Dock.Right);
        actions.Children.Add(next);
        if (step > 0)
        {
            var back = Button("戻る", () => { state.Step--; redraw(); }, card: true);
            back.Margin = new Thickness(0, 0, 8, 0);
            back.MinWidth = 76;
            DockPanel.SetDock(back, Dock.Right);
            actions.Children.Add(back);
        }
        body.Children.Add(actions);
        Dispatcher.BeginInvoke(new Action(() => { if (IsActive) next.Focus(); }), System.Windows.Threading.DispatcherPriority.Input);
    }
    private void GuideWelcome(Panel body)
    {
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
        var mark = BrandMark(48, 24);
        mark.Margin = new Thickness(0, 0, 14, 0);
        top.Children.Add(mark);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(Label("Dayledge へようこそ", 26, theme.Ink, FontWeights.SemiBold));
        titles.Children.Add(Label("予定と To Do を、ひとつの画面で。", 14, theme.Muted));
        top.Children.Add(titles);
        body.Children.Add(top);

        var rows = new StackPanel { Margin = new Thickness(16, 10, 16, 10) };
        foreach (var item in new[]
        {
            new[] { "", "今日", "今日の予定、未完了の To Do、期限切れをまとめて確認" },
            new[] { "", "スケジュール", "1日を時間ごとに組み立てる" },
            new[] { "", "カレンダー", "月の予定と To Do の期限を一覧" },
            new[] { "", "タスクバー", "今日の予定をタスクバーの上に小さく表示" }
        })
        {
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 6) };
            var icon = Glyph(item[0], theme.Accent, 16);
            icon.Width = 26;
            icon.Margin = new Thickness(0, 0, 10, 0);
            row.Children.Add(icon);
            var name = Label(item[1], 14, theme.Ink, FontWeights.SemiBold);
            name.Width = 96;
            row.Children.Add(name);
            var text = Label(item[2], 13, theme.Muted);
            text.TextWrapping = TextWrapping.Wrap;
            row.Children.Add(text);
            rows.Children.Add(row);
        }
        body.Children.Add(Card(rows, new Thickness(0, 0, 0, 14)));
        var note = Label("最初に、この PC での動作をいくつか選びます。1 分ほどで終わります。あとから「設定」でいつでも変えられます。", 13, theme.Muted);
        note.TextWrapping = TextWrapping.Wrap;
        body.Children.Add(note);
    }

    private void GuideHeading(Panel body, string title, string description)
    {
        body.Children.Add(Label(title, 24, theme.Ink, FontWeights.SemiBold));
        var text = Label(description, 13, theme.Muted);
        text.TextWrapping = TextWrapping.Wrap;
        text.Margin = new Thickness(0, 4, 0, 14);
        body.Children.Add(text);
    }

    private void GuideSummary(Panel rows, string name, string value)
    {
        var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
        var caption = Label(name, 13, theme.Muted);
        caption.Width = 150;
        row.Children.Add(caption);
        row.Children.Add(Label(value, 13, theme.Ink, FontWeights.SemiBold));
        rows.Children.Add(row);
    }

    /// <summary>A small picture of the taskbar with the strip where it will be.</summary>
    private FrameworkElement GuideStripPreview(int mode, bool left)
    {
        var bar = TaskbarColors.Current(theme);
        var taskbar = new Grid { Height = 40 };
        var surface = new Border { CornerRadius = new CornerRadius(8), BorderBrush = theme.Line, BorderThickness = new Thickness(1),
            Background = theme.HighContrast ? SystemColors.WindowBrush : Theme.Paint(bar.Dark ? "#1C1C1C" : "#EEF0F4") };
        Grid.SetColumnSpan(surface, 3);
        taskbar.Children.Add(surface);
        taskbar.ColumnDefinitions.Add(new ColumnDefinition());
        taskbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        taskbar.ColumnDefinitions.Add(new ColumnDefinition());
        var icons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };
        for (int index = 0; index < 4; index++)
            icons.Children.Add(new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(4), Margin = new Thickness(4, 0, 4, 0),
                Background = index == 0 ? theme.Accent : bar.Muted, Opacity = index == 0 ? 1 : 0.45 });
        Grid.SetColumn(icons, 1);
        taskbar.Children.Add(icons);
        var clock = Label("10:40", 11, bar.Ink);
        clock.HorizontalAlignment = HorizontalAlignment.Right;
        clock.Margin = new Thickness(0, 0, 12, 0);
        Grid.SetColumn(clock, 2);
        taskbar.Children.Add(clock);
        if (mode != AppSettings.TaskbarNever)
        {
            var strip = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                Margin = left ? new Thickness(12, 0, 0, 0) : new Thickness(0, 0, 50, 0) };
            Grid.SetColumn(strip, left ? 0 : 2);
            var mark = BrandMark(18, 10);
            mark.Margin = new Thickness(0, 0, 6, 0);
            strip.Children.Add(mark);
            var today = Label("今日", 11, bar.Accent, FontWeights.SemiBold);
            today.Margin = new Thickness(0, 0, 6, 0);
            strip.Children.Add(today);
            strip.Children.Add(Label("10:00　打ち合わせ", 11, bar.Ink));
            taskbar.Children.Add(strip);
        }
        var caption = Label(mode == AppSettings.TaskbarNever ? "タスクバーには表示しません。"
            : mode == AppSettings.TaskbarAlways ? "いつも表示します。" : "Dayledge を最小化している間だけ表示します。", 12, theme.Muted);
        caption.Margin = new Thickness(2, 6, 0, 14);
        var frame = new StackPanel();
        frame.Children.Add(taskbar);
        frame.Children.Add(caption);
        return frame;
    }
}
