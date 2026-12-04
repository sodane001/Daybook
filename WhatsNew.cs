using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

/// <summary>
/// The update tour (2.3.1): the first time Dayledge opens after an update, a few pages, inside the main window,
/// show only what changed since the version this PC ran before. It is not shown after a new install, where the setup guide opens.
/// To add the changes of a new version, add its pages at the end of <see cref="Changes"/>.
/// </summary>
internal sealed partial class Dayledge
{
    /// <summary>One page of the tour.</summary>
    private sealed class Change
    {
        public string Version, Glyph, Title, Text;
        public Func<Dayledge, FrameworkElement> Picture;
    }

    /// <summary>What changed in each version, oldest first, in the order the pages are shown. Only changes a user can see belong here.</summary>
    private static readonly Change[] Changes =
    {
        new Change
        {
            Version = "2.3.1", Glyph = "", Title = "画面の左に、空いている幅で開きます",
            Text = "起動すると、Dayledge は画面の左端に、タスクバーを除いた高さいっぱいで開きます。"
                + "幅は右側にあるほかのアプリのウィンドウの手前まで広がるので、並べたまま使えます。",
            Picture = window => window.PlacementPicture()
        },
        new Change
        {
            Version = "2.3.1", Glyph = "", Title = "アップデートの内容をお知らせします",
            Text = "アップデートのあと最初に開いたときに、そのバージョンで変わったところだけをこのように紹介します。"
                + "\nあとから左の「設定」の「Dayledge について」で、もう一度見られます。"
        }
    };

    /// <summary>The pages being shown. Null while the tour is not shown.</summary>
    private List<Change> tour;
    private int tourStep;

    // In the data folder, not in settings.json, so older versions that save the settings do not drop it.
    private string SeenVersionPath { get { return Path.Combine(store.FolderPath, "seen-version.txt"); } }

    private static Version AppVersion
    {
        get
        {
            var version = typeof(Dayledge).Assembly.GetName().Version;
            return new Version(version.Major, version.Minor, Math.Max(0, version.Build));
        }
    }

    /// <summary>The version this PC last opened, or null before 2.3.1 and on a new install.</summary>
    private Version SeenVersion()
    {
        try
        {
            if (!File.Exists(SeenVersionPath)) return null;
            Version seen;
            return Version.TryParse(File.ReadAllText(SeenVersionPath).Trim(), out seen) ? seen : null;
        }
        catch (Exception) { return null; }
    }

    private void RememberVersion()
    {
        var seen = SeenVersion();
        if (seen != null && seen >= AppVersion) return; // An older version opened again keeps the newer mark.
        try
        {
            Directory.CreateDirectory(store.FolderPath);
            File.WriteAllText(SeenVersionPath, AppVersion.ToString(3));
        }
        catch (Exception) { } // Then the tour comes again next time, which does no harm.
    }

    /// <summary>
    /// Opens the tour when this version is newer than the one this PC opened last. Call it after <see cref="OfferSetupGuide"/>:
    /// a new install gets the setup guide only. Without a mark but with saved settings, the PC was updated from a version
    /// before 2.3.1, so it sees every change up to this version.
    /// </summary>
    private void OfferWhatsNew()
    {
        if (guide != null) { RememberVersion(); return; }
        var seen = SeenVersion();
        var current = AppVersion;
        if (seen != null && seen >= current) return;
        var pages = Changes.Where(change => (seen == null || new Version(change.Version) > seen)
            && new Version(change.Version) <= current).ToList();
        if (pages.Count == 0) { RememberVersion(); return; }
        tour = pages;
        tourStep = 0;
        Draw();
    }

    /// <summary>Shows the changes of this version again (from the settings). A version without its own pages shows the latest ones.</summary>
    private void ShowWhatsNew()
    {
        var current = AppVersion;
        var latest = Changes.Select(change => new Version(change.Version)).Where(version => version <= current)
            .DefaultIfEmpty(null).Max();
        if (latest == null) return;
        tour = Changes.Where(change => new Version(change.Version) == latest).ToList();
        tourStep = 0;
        Draw();
    }

    private void EndWhatsNew()
    {
        RememberVersion();
        tour = null;
        scroll = null;
        Draw();
    }

    /// <summary>The tour fills the window; the pages and their sidebar come back when it ends.</summary>
    private void DrawWhatsNew()
    {
        var pages = tour;
        int step = Math.Min(tourStep, pages.Count - 1);
        var change = pages[step];
        // At the top, not centered, so the buttons stay in the same place from page to page.
        var body = new StackPanel { Width = 560, Margin = new Thickness(28, 48, 28, 28), HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top };
        var outer = new ScrollViewer
        {
            Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Background = theme.Canvas
        };
        outer.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), scrollbarStyle);
        Content = outer;

        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
        var mark = BrandMark(28, 14);
        mark.Margin = new Thickness(0, 0, 10, 0);
        top.Children.Add(mark);
        var versions = pages.Select(page => page.Version).Distinct().ToList();
        var caption = Label("Dayledge " + change.Version + " の新しいところ"
            + (versions.Count > 1 ? "（" + versions.First() + " から " + versions.Last() + " まで）" : ""), 13, theme.Muted, FontWeights.SemiBold);
        caption.VerticalAlignment = VerticalAlignment.Center;
        top.Children.Add(caption);
        body.Children.Add(top);

        if (pages.Count > 1)
        {
            var dots = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 18) };
            for (int index = 0; index < pages.Count; index++)
                dots.Children.Add(new Border { Width = index == step ? 22 : 8, Height = 8, CornerRadius = new CornerRadius(4),
                    Margin = new Thickness(0, 0, 6, 0), Background = index <= step ? theme.Accent : theme.Line });
            var count = Label((step + 1) + " / " + pages.Count, 12, theme.Muted);
            count.Margin = new Thickness(6, 0, 0, 0);
            dots.Children.Add(count);
            body.Children.Add(dots);
        }

        // Every page is at least as tall as one with a picture, so the buttons stay in the same place.
        var sheet = new StackPanel { MinHeight = 340 };
        body.Children.Add(sheet);
        var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var icon = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(9), Margin = new Thickness(0, 0, 12, 0),
            Background = theme.Tint, Child = Glyph(change.Glyph, theme.Accent, 18), VerticalAlignment = VerticalAlignment.Top };
        heading.Children.Add(icon);
        var title = Label(change.Title, 24, theme.Ink, FontWeights.SemiBold);
        title.TextWrapping = TextWrapping.Wrap;
        title.VerticalAlignment = VerticalAlignment.Center;
        heading.Children.Add(title);
        sheet.Children.Add(heading);
        var text = Label(change.Text, 14, theme.Muted);
        text.TextWrapping = TextWrapping.Wrap;
        text.Margin = new Thickness(0, 6, 0, 16);
        sheet.Children.Add(text);
        if (change.Picture != null) sheet.Children.Add(change.Picture(this));

        bool last = step == pages.Count - 1;
        var actions = new DockPanel { Margin = new Thickness(0, 22, 0, 0), LastChildFill = false };
        if (!last)
        {
            var skip = Button("閉じる", EndWhatsNew);
            skip.ToolTip = "残りを飛ばして Dayledge を使い始めます";
            actions.Children.Add(skip);
        }
        var next = Button(last ? "OK" : "次へ", () =>
        {
            if (last) EndWhatsNew();
            else { tourStep = step + 1; Draw(); }
        }, primary: true);
        next.MinWidth = 96;
        DockPanel.SetDock(next, Dock.Right);
        actions.Children.Add(next);
        if (step > 0)
        {
            var back = Button("戻る", () => { tourStep = step - 1; Draw(); }, card: true);
            back.Margin = new Thickness(0, 0, 8, 0);
            back.MinWidth = 76;
            DockPanel.SetDock(back, Dock.Right);
            actions.Children.Add(back);
        }
        body.Children.Add(actions);
        Dispatcher.BeginInvoke(new Action(() => { if (IsActive) next.Focus(); }), System.Windows.Threading.DispatcherPriority.Input);
    }

    /// <summary>A small picture of the screen: Dayledge at the left, full height, beside another app's window.</summary>
    private FrameworkElement PlacementPicture()
    {
        var screen = new Grid { Height = 200 };
        screen.RowDefinitions.Add(new RowDefinition());
        screen.RowDefinitions.Add(new RowDefinition { Height = new GridLength(18) });
        screen.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        screen.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        var frame = new Border { CornerRadius = new CornerRadius(8), BorderBrush = theme.Line, BorderThickness = new Thickness(1),
            Background = theme.Sidebar, Child = screen, ClipToBounds = true };

        // Dayledge: sidebar and a few lines, from the top of the screen to the taskbar.
        var own = new Grid();
        own.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
        own.ColumnDefinitions.Add(new ColumnDefinition());
        var ownFrame = new Border { CornerRadius = new CornerRadius(5), BorderBrush = theme.Accent, BorderThickness = new Thickness(2),
            Background = theme.Card, Child = own, Margin = new Thickness(6, 6, 3, 4) };
        var side = new StackPanel { Background = theme.Tint };
        var brand = BrandMark(16, 9);
        brand.Margin = new Thickness(6, 6, 0, 8);
        brand.HorizontalAlignment = HorizontalAlignment.Left;
        side.Children.Add(brand);
        for (int index = 0; index < 4; index++)
            side.Children.Add(new Border { Height = 5, CornerRadius = new CornerRadius(2), Margin = new Thickness(6, 3, 8, 3),
                Background = index == 0 ? theme.Accent : theme.Line });
        own.Children.Add(side);
        var lines = new StackPanel { Margin = new Thickness(8, 8, 8, 0) };
        lines.Children.Add(new Border { Height = 8, Width = 60, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(2),
            Background = theme.Ink, Opacity = 0.7, Margin = new Thickness(0, 0, 0, 8) });
        for (int index = 0; index < 5; index++)
            lines.Children.Add(new Border { Height = 14, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 0, 5),
                Background = index == 1 ? theme.Tint : theme.Canvas, BorderBrush = theme.Line, BorderThickness = new Thickness(1) });
        Grid.SetColumn(lines, 1);
        own.Children.Add(lines);
        var name = Label("Dayledge", 10, theme.Accent, FontWeights.SemiBold);
        name.HorizontalAlignment = HorizontalAlignment.Right;
        name.VerticalAlignment = VerticalAlignment.Bottom;
        name.Margin = new Thickness(0, 0, 6, 4);
        Grid.SetColumn(name, 1);
        own.Children.Add(name);
        screen.Children.Add(ownFrame);

        // Another app's window, at the right, which Dayledge stops short of.
        var other = new Border { CornerRadius = new CornerRadius(5), BorderBrush = theme.Line, BorderThickness = new Thickness(1),
            Background = theme.Canvas, Margin = new Thickness(3, 22, 6, 18) };
        var otherBody = new StackPanel();
        otherBody.Children.Add(new Border { Height = 12, Background = theme.Line, CornerRadius = new CornerRadius(4, 4, 0, 0) });
        var otherName = Label("ほかのアプリ", 10, theme.Muted);
        otherName.Margin = new Thickness(8, 8, 0, 0);
        otherBody.Children.Add(otherName);
        other.Child = otherBody;
        Grid.SetColumn(other, 1);
        screen.Children.Add(other);

        var taskbar = new Border { Background = theme.Line };
        Grid.SetRow(taskbar, 1);
        Grid.SetColumnSpan(taskbar, 2);
        screen.Children.Add(taskbar);

        var caption = Label("タスクバーを除いた高さいっぱいに、右のウィンドウの手前まで広がります。", 12, theme.Muted);
        caption.TextWrapping = TextWrapping.Wrap;
        caption.Margin = new Thickness(2, 6, 0, 0);
        var picture = new StackPanel();
        picture.Children.Add(frame);
        picture.Children.Add(caption);
        return picture;
    }
}
