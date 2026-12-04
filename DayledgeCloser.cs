using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

/// <summary>
/// Run by the installer before files are replaced: ends the installed Dayledge (formerly Daybook) of this user,
/// so an update never leaves the old version running in the notification area.
/// </summary>
internal static class DayledgeCloser
{
    private static int Main(string[] args)
    {
        try
        {
            // 2.2.3 renamed the app to Dayledge; an update from an older version ends the Daybook it replaces.
            string programs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");
            var targets = args.Length == 1 ? new[] { Path.GetFullPath(args[0]) }
                : new[] { Path.Combine(programs, "Dayledge", "Dayledge.exe"), Path.Combine(programs, "Daybook", "Daybook.exe") };
            var running = Process.GetProcessesByName("Dayledge").Concat(Process.GetProcessesByName("Daybook"))
                .Where(p => targets.Any(target => IsInstalled(p, target))).ToList();
            if (running.Count == 0) return 0;
            bool asked = false;
            try
            {
                // 2.1.1 and later finish their Google sync and close.
                using (var quit = EventWaitHandle.OpenExisting(@"Local\Daybook.Quit")) asked = quit.Set();
            }
            catch (WaitHandleCannotBeOpenedException) { }
            catch (UnauthorizedAccessException) { }
            foreach (var process in running)
            {
                try
                {
                    if (asked && process.WaitForExit(20000)) continue;
                    // Older versions save every change at once, so only the unsent Google sync waits for the next start.
                    if (!asked && process.CloseMainWindow() && process.WaitForExit(5000)) continue;
                    if (!process.HasExited) process.Kill();
                    process.WaitForExit(5000);
                }
                catch (Exception) { }
            }
        }
        catch (Exception) { }
        return 0; // Never stop the installation.
    }

    private static bool IsInstalled(Process process, string target)
    {
        try { return string.Equals(Path.GetFullPath(process.MainModule.FileName), target, StringComparison.OrdinalIgnoreCase); }
        catch (Exception) { return false; }
    }
}