using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Automation;

// Where the taskbar has room for the strip (2.3.3).
// The buttons on the taskbar (Start, search, task view, widgets, the apps and the notification area) are read
// with UI Automation, so the strip can widen into the free part without covering them, whatever the screen size
// and wherever Windows puts the icons (centred or at the left).
internal static class TaskbarSpace
{
    internal struct Span
    {
        public int Left, Right;
        public Span(int left, int right) { Left = left; Right = right; }
        public int Width { get { return Right - Left; } }
    }

    /// <summary>
    /// The parts of a horizontal taskbar that buttons take, in screen pixels, or null when they cannot be read.
    /// Slow (a call into Explorer), so it is called away from the window's thread.
    /// </summary>
    public static List<Span> Occupied(IntPtr bar, int barLeft, int barTop, int barRight, int barBottom)
    {
        try
        {
            var root = AutomationElement.FromHandle(bar);
            var cache = new CacheRequest { AutomationElementMode = AutomationElementMode.None, TreeScope = TreeScope.Element };
            cache.Add(AutomationElement.BoundingRectangleProperty);
            cache.Add(AutomationElement.IsOffscreenProperty);
            AutomationElementCollection found;
            using (cache.Activate())
                found = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
            var spans = new List<Span>();
            foreach (AutomationElement element in found)
            {
                var rect = element.Cached.BoundingRectangle;
                if (element.Cached.IsOffscreen || rect.IsEmpty || rect.Width <= 0 || rect.Height <= 0) continue;
                double middle = rect.Top + rect.Height / 2;
                if (middle < barTop || middle > barBottom || rect.Right <= barLeft || rect.Left >= barRight) continue;
                if (rect.Width > (barRight - barLeft) / 2.0) continue; // A frame around everything, not a button.
                spans.Add(new Span((int)Math.Floor(rect.Left), (int)Math.Ceiling(rect.Right)));
            }
            return spans.Count == 0 ? null : spans;
        }
        catch (Exception) { return null; }
    }

    /// <summary>
    /// The free stretch of the bar for the strip: on the left side the first wide enough gap from the left,
    /// on the right side the last one, kept a little away from the buttons around it.
    /// With no wide enough gap the widest one is used. Null when nothing is free.
    /// </summary>
    public static Span? Free(IEnumerable<Span> occupied, int barLeft, int barRight, bool left, int enough, int margin)
    {
        var merged = new List<Span>();
        foreach (var span in occupied.Where(s => s.Right > barLeft && s.Left < barRight).OrderBy(s => s.Left))
        {
            if (merged.Count > 0 && span.Left <= merged[merged.Count - 1].Right + 2)
            {
                var last = merged[merged.Count - 1];
                merged[merged.Count - 1] = new Span(last.Left, Math.Max(last.Right, span.Right));
            }
            else merged.Add(span);
        }
        var gaps = new List<Span>();
        int from = barLeft;
        foreach (var span in merged)
        {
            if (span.Left > from) gaps.Add(new Span(from, span.Left));
            from = Math.Max(from, span.Right);
        }
        if (barRight > from) gaps.Add(new Span(from, barRight));
        // Keep away from the buttons, but not from the ends of the bar.
        gaps = gaps.Select(g => new Span(g.Left == barLeft ? g.Left : g.Left + margin, g.Right == barRight ? g.Right : g.Right - margin))
            .Where(g => g.Width > 0).ToList();
        if (gaps.Count == 0) return null;
        var wide = gaps.Where(g => g.Width >= enough).ToList();
        if (wide.Count == 0) return gaps.OrderByDescending(g => g.Width).First();
        return left ? wide.First() : wide.Last();
    }
}
