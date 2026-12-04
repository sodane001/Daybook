using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

// Where the main window opens: at the left of the screen, beside the taskbar, as wide as the free space allows.
internal sealed partial class Dayledge
{
    private delegate bool EnumWindowsProc(IntPtr window, IntPtr data);
    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr data);
    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")]
    private static extern int GetWindowTextLength(IntPtr window);
    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr window, uint command);
    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out BarRect value, int size);

    private Drawing.Rectangle placedFrame = Drawing.Rectangle.Empty;

    /// <summary>Sets the first position of the window, before it is shown.</summary>
    private void PlaceInFreeSpace()
    {
        var handle = new WindowInteropHelper(this).Handle;
        var source = HwndSource.FromHwnd(handle);
        if (handle == IntPtr.Zero || source == null || source.CompositionTarget == null) return;
        var toDevice = source.CompositionTarget.TransformToDevice;
        var work = Forms.Screen.PrimaryScreen.WorkingArea; // The screen without the taskbar, wherever the taskbar is.
        int minWidth = (int)Math.Ceiling(MinWidth * toDevice.M11);
        int right = work.Right;
        foreach (var other in VisibleWindows(handle))
        {
            var part = Drawing.Rectangle.Intersect(other, work);
            if (part.Width <= 0 || part.Height <= 0) continue;
            // A maximized window, or one already at the left edge, cannot be kept clear of; open over it as before.
            if (part.Width >= work.Width * 9 / 10 || part.Left < work.Left + minWidth) continue;
            right = Math.Min(right, part.Left);
        }
        placedFrame = new Drawing.Rectangle(work.Left, work.Top, Math.Max(minWidth, right - work.Left), work.Height);
        FitFrame(handle, source);
    }

    /// <summary>Moves the window so that its visible frame, not its invisible resize border, lines up with the free space.</summary>
    private void FitFrame(IntPtr handle, HwndSource source)
    {
        if (placedFrame.IsEmpty || source.CompositionTarget == null) return;
        BarRect outer, frame;
        int left = 0, top = 0, right = 0, bottom = 0;
        if (GetWindowRect(handle, out outer) && DwmGetWindowAttribute(handle, 9, out frame, Marshal.SizeOf(typeof(BarRect))) == 0)
        {
            left = Math.Max(0, frame.Left - outer.Left);
            top = Math.Max(0, frame.Top - outer.Top);
            right = Math.Max(0, outer.Right - frame.Right);
            bottom = Math.Max(0, outer.Bottom - frame.Bottom);
        }
        var fromDevice = source.CompositionTarget.TransformFromDevice;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = (placedFrame.Left - left) * fromDevice.M11;
        Top = (placedFrame.Top - top) * fromDevice.M22;
        Width = (placedFrame.Width + left + right) * fromDevice.M11;
        Height = (placedFrame.Height + top + bottom) * fromDevice.M22;
    }

    /// <summary>Lines the frame up again once Windows has drawn it, when its border is known for sure.</summary>
    private void FitFrameOnce()
    {
        var handle = new WindowInteropHelper(this).Handle;
        var source = HwndSource.FromHwnd(handle);
        if (handle != IntPtr.Zero && source != null && WindowState == WindowState.Normal) FitFrame(handle, source);
        placedFrame = Drawing.Rectangle.Empty;
    }

    /// <summary>The visible frames of the other apps' windows on the desktop, in screen pixels.</summary>
    private static List<Drawing.Rectangle> VisibleWindows(IntPtr own)
    {
        var found = new List<Drawing.Rectangle>();
        uint ownProcess;
        GetWindowThreadProcessId(own, out ownProcess);
        EnumWindows((window, data) =>
        {
            uint process;
            GetWindowThreadProcessId(window, out process);
            if (process == ownProcess || !IsWindowVisible(window) || IsIconic(window) || GetWindowTextLength(window) == 0) return true;
            int style = GetWindowLong(window, -20); // Extended style
            if ((style & 0x80) != 0 && (style & 0x40000) == 0) return true; // A tool window, not an app window
            if (GetWindow(window, 4) != IntPtr.Zero && (style & 0x40000) == 0) return true; // An owned popup or dialog
            int cloaked;
            if (DwmGetWindowAttribute(window, 14, out cloaked, sizeof(int)) == 0 && cloaked != 0) return true; // On another desktop
            var name = new StringBuilder(64);
            GetClassName(window, name, name.Capacity);
            if (Array.IndexOf(ShellClasses, name.ToString()) >= 0) return true; // The desktop and the taskbar
            BarRect bounds;
            if (DwmGetWindowAttribute(window, 9, out bounds, Marshal.SizeOf(typeof(BarRect))) != 0 && !GetWindowRect(window, out bounds))
                return true;
            if (bounds.Right > bounds.Left && bounds.Bottom > bounds.Top)
                found.Add(Drawing.Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom));
            return true;
        }, IntPtr.Zero);
        return found;
    }
}