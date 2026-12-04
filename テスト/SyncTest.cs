using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

internal static class SyncTest
{
    static readonly Dictionary<string, KeyValuePair<string, byte[]>> files = new Dictionary<string, KeyValuePair<string, byte[]>>();
    static volatile string lastPage, lastPolicy;
    static string account = "acct1", challenge, mode = "", lastScope;
    static int uploads, next, failed, passed, refreshes;
    static readonly object gate = new object();
    const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public;

    static void Serve(HttpListenerContext c)
    {
        string path = c.Request.Url.AbsolutePath, q = c.Request.Url.Query, method = c.Request.HttpMethod;
        byte[] body; using (var m = new MemoryStream()) { c.Request.InputStream.CopyTo(m); body = m.ToArray(); }
        string text = Encoding.UTF8.GetString(body); byte[] reply = new byte[0]; int status = 200;
        lock (gate)
        {
            if (mode == "down" ) status = 500;
            else if (path == "/token")
            {
                if (text.Contains("grant_type=authorization_code"))
                {
                    string v = Regex.Match(text, "code_verifier=([^&]+)").Groups[1].Value;
                    string h; using (var s = SHA256.Create()) h = Convert.ToBase64String(s.ComputeHash(Encoding.ASCII.GetBytes(v))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
                    if (h != challenge) { status = 400; reply = Encoding.UTF8.GetBytes("{\"error\":\"pkce\"}"); }
                    else reply = Encoding.UTF8.GetBytes("{\"access_token\":\"A\",\"refresh_token\":\"R\",\"expires_in\":3600,\"scope\":\"" + (mode == "noscope" ? "other" : GoogleDrive.Scope) + "\"}");
                }
                else if (mode == "expired") { status = 400; reply = Encoding.UTF8.GetBytes("{\"error\":\"invalid_grant\"}"); }
                else { refreshes++; reply = Encoding.UTF8.GetBytes("{\"access_token\":\"A\",\"expires_in\":3600}"); }
            }
            else if (c.Request.Headers["Authorization"] != "Bearer A" || mode == "expired") status = 401;
            else if (mode == "401once") { mode = ""; status = 401; }
            else if (path.EndsWith("/about")) reply = Encoding.UTF8.GetBytes("{\"user\":{\"permissionId\":\"" + account + "\",\"emailAddress\":\"user@example.com\"}}");
            else if (path.StartsWith("/upload/"))
            {
                if (mode == "noupload") status = 403;
                else
                {
                    uploads++;
                    if (method == "POST")
                    {
                        var m = Regex.Match(text, "\"name\":\"([^\"]+)\",\"parents\":\\[\"appDataFolder\"\\].*?application/json\r\n\r\n(.*)\r\n--dayledge", RegexOptions.Singleline);
                        files[account + "/f" + (++next)] = new KeyValuePair<string, byte[]>(m.Groups[1].Value, Encoding.UTF8.GetBytes(m.Groups[2].Value));
                        reply = Encoding.UTF8.GetBytes("{}");
                    }
                    else { string id = account + "/" + path.Split('/').Last(); files[id] = new KeyValuePair<string, byte[]>(files[id].Key, body); }
                }
            }
            else if (path == "/drive/v3/files")
            {
                // One file per page, to exercise paging.
                var all = files.Where(f => f.Key.StartsWith(account + "/")).OrderBy(f => f.Key).ToList();
                var pm = Regex.Match(q, "pageToken=(\\d+)"); int p = pm.Success ? int.Parse(pm.Groups[1].Value) : 0;
                string item = "";
                if (p < all.Count) using (var md5 = MD5.Create())
                    item = "{\"id\":\"" + all[p].Key.Split('/')[1] + "\",\"name\":\"" + all[p].Value.Key + "\",\"md5Checksum\":\"" + BitConverter.ToString(md5.ComputeHash(all[p].Value.Value)).Replace("-", "").ToLower() + "\"}";
                reply = Encoding.UTF8.GetBytes("{" + (p + 1 < all.Count ? "\"nextPageToken\":\"" + (p + 1) + "\"," : "") + "\"files\":[" + item + "]}");
            }
            else reply = files[account + "/" + path.Split('/').Last()].Value;
        }
        c.Response.StatusCode = status;
        c.Response.OutputStream.Write(reply, 0, reply.Length);
        c.Response.Close();
    }

    static void Check(bool ok, string name) { if (ok) passed++; else failed++; Console.WriteLine((ok ? "OK   " : "FAIL ") + name); }

    static T Wait<T>(Task<T> t) { WaitAny(t); return t.Result; }
    static void WaitAny(Task t)
    {
        var f = new DispatcherFrame();
        t.ContinueWith(x => f.Continue = false);
        var until = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
        until.Tick += (s, e) => { Console.WriteLine("TIMEOUT"); Environment.Exit(2); }; until.Start();
        if (!t.IsCompleted) Dispatcher.PushFrame(f);
        until.Stop();
        if (t.IsFaulted) throw t.Exception;
    }
    static void Today(Dayledge d)
    {
        var keep = E(d);
        Func<string, int, Priority, bool, Entry> t = (n, day, p, done) => new Entry { Id = Guid.NewGuid(), Title = n, Date = day == 99 ? (DateTime?)null : DateTime.Today.AddDays(day), Priority = p, Done = done };
        Func<Entry[], List<string>> show = list =>
        {
            Set(d, "entries", list.ToList()); Set(d, "page", 0); typeof(Dayledge).GetMethod("Draw", Any).Invoke(d, null);
            var texts = new List<string>(); Action<DependencyObject> walk = null;
            walk = x => { var l = x as System.Windows.Controls.TextBlock; if (l != null) texts.Add(l.Text); foreach (var c in LogicalTreeHelper.GetChildren(x).OfType<DependencyObject>()) walk(c); };
            walk((DependencyObject)d.Content); return texts;
        };
        var future = new[] { t("none", 99, Priority.High, false), t("later", 5, Priority.High, false), t("soonLow", 1, Priority.Low, false), t("soonHigh", 1, Priority.High, false), t("finished", 0, Priority.High, true) };
        var r = show(future);
        Check(r.Contains("全体の To Do") && !r.Contains("今日までの To Do"), "nothing due: whole list heading");
        Check(string.Join(",", r.Where(x => future.Any(f => f.Title == x))) == "soonHigh,soonLow,later,none", "whole list: open only, by date and priority");
        r = show(future.Concat(new[] { t("dueToday", 0, Priority.Low, false) }).ToArray());
        Check(r.Contains("今日までの To Do") && r.Contains("dueToday") && !r.Contains("later") && !r.Contains("全体の To Do"), "due today: only due items");
        r = show(future.Concat(new[] { t("overdue", -1, Priority.Low, false) }).ToArray());
        Check(r.Contains("今日までの To Do") && r.Contains("overdue") && !r.Contains("later"), "overdue counts as due");
        r = show(new[] { t("finished", 3, Priority.Low, true) });
        Check(r.Contains("未完了の To Do はありません。") && !r.Contains("finished"), "nothing open: empty message");
        Check(show(new Entry[0]).Contains("未完了の To Do はありません。"), "no data: empty message");
        r = show(new[] { new Entry { Id = Guid.NewGuid(), Title = "event", Date = DateTime.Today.AddDays(2), IsEvent = true } });
        Check(!r.Contains("event"), "events are not listed as to-dos");
        Set(d, "entries", keep); typeof(Dayledge).GetMethod("Draw", Any).Invoke(d, null);
    }
    static void Schedule(Dayledge d)
    {
        var keep = E(d);
        Func<string, string, string, Entry> ev = (n, s, e) => new Entry { Id = Guid.NewGuid(), Title = n, Date = DateTime.Today, IsEvent = true, Time = s, EndTime = e };
        var a = ev("A", "10:00", "11:00"); var b = ev("B", "10:30", "12:00"); var c = ev("C", "13:00", null); var z = ev("Z", "14:00", "13:00");
        var r = Dayledge.Arrange(new[] { c, b, a, z }).ToDictionary(x => x.Item1.Title);
        Check(r["A"].Item4 == 0 && r["B"].Item4 == 1 && r["A"].Item5 == 2 && r["B"].Item5 == 2, "overlapping events side by side");
        Check(r["C"].Item4 == 0 && r["C"].Item5 == 1 && r["C"].Item3 == 13 * 60 + 30, "no end time: short block alone");
        Check(r["Z"].Item3 == 14 * 60 + 30, "end before start: treated as no end");
        var d1 = ev("D", "10:00", "11:00"); var d2 = ev("E", "11:00", "12:00");
        Check(Dayledge.Arrange(new[] { d1, d2 }).All(x => x.Item5 == 1), "back to back: full width");
        Check(Dayledge.BusyMinutes(new[] { a, b, c }) == 120, "busy time counts overlap once");
        Check(Dayledge.TimeRange(a) == "10:00–11:00" && Dayledge.TimeRange(c) == "13:00" && Dayledge.TimeRange(ev("F", "", null)) == "終日", "time range text");
        Func<List<string>> texts = () =>
        {
            typeof(Dayledge).GetMethod("Draw", Any).Invoke(d, null);
            var list = new List<string>(); Action<DependencyObject> walk = null;
            walk = x => { var l = x as System.Windows.Controls.TextBlock; if (l != null) list.Add(l.Text); foreach (var y in LogicalTreeHelper.GetChildren(x).OfType<DependencyObject>()) walk(y); };
            walk((DependencyObject)d.Content); return list;
        };
        var tomorrow = ev("tomorrow", "09:00", "10:00"); tomorrow.Date = DateTime.Today.AddDays(1);
        var todo = new Entry { Id = Guid.NewGuid(), Title = "todoToday", Date = DateTime.Today };
        Set(d, "entries", new List<Entry> { a, b, c, ev("allday", "", null), todo, tomorrow });
        Set(d, "scheduleDay", DateTime.Today); Set(d, "page", 4);
        var t = texts();
        Check(t.Contains("スケジュール") && t.Contains("A") && t.Contains("B") && !t.Contains("tomorrow"), "schedule shows the day only");
        Check(t.Contains("終日の予定・この日の To Do") && t.Contains("allday") && t.Contains("todoToday"), "all-day events and to-dos listed");
        Check(t.Any(x => x.Contains("3 件") && x.Contains("2時間")), "summary counts events and busy time: " + string.Join("|", t.Where(x => x.Contains("件"))));
        Check(t.Contains("00:00") && t.Contains("23:00"), "all 24 hours shown");
        Set(d, "scheduleDay", DateTime.Today.AddDays(1)); t = texts();
        Check(t.Contains("tomorrow") && !t.Contains("A") && t.Any(x => x.Contains("1 件")), "next day");
        // An older version (before 2.1.0) sends the same change without the end time.
        var mine = new Dictionary<Guid, SyncRecord> { { a.Id, new SyncRecord { Id = a.Id, Stamp = 5, Entry = a } } };
        var old = new Entry { Id = a.Id, Title = a.Title, Date = a.Date, IsEvent = true, Time = a.Time };
        SyncMerge.Merge(mine, new[] { new SyncRecord { Id = a.Id, Stamp = 5, Entry = old } });
        Check(mine[a.Id].Entry.EndTime == "11:00", "older version does not erase the end time");
        mine[a.Id] = new SyncRecord { Id = a.Id, Stamp = 5, Entry = old };
        SyncMerge.Merge(mine, new[] { new SyncRecord { Id = a.Id, Stamp = 5, Entry = a } });
        Check(mine[a.Id].Entry.EndTime == "11:00", "end time is taken from a newer version");
        SyncMerge.Merge(mine, new[] { new SyncRecord { Id = a.Id, Stamp = 6, Entry = old } });
        Check(mine[a.Id].Entry.EndTime == null, "a newer change still wins");
        var known = new[] { new SyncRecord { Id = a.Id, Stamp = 5, Entry = old } };
        Check(SyncMerge.Detect(known, new List<Entry> { a })[a.Id].Stamp > 5, "end time edit is detected");
        Set(d, "entries", keep); Set(d, "page", 0); typeof(Dayledge).GetMethod("Draw", Any).Invoke(d, null);
    }
    static List<string> Texts(Dayledge d)
    {
        typeof(Dayledge).GetMethod("Draw", Any).Invoke(d, null);
        var list = new List<string>(); Action<DependencyObject> walk = null;
        walk = x => { var l = x as System.Windows.Controls.TextBlock; if (l != null) list.Add(l.Text); var c = x as System.Windows.Controls.ContentControl; if (c != null && c.Content is string) list.Add((string)c.Content); foreach (var y in LogicalTreeHelper.GetChildren(x).OfType<DependencyObject>()) walk(y); };
        walk((DependencyObject)d.Content); return list;
    }
    static void Click(Dayledge d, string name)
    {
        System.Windows.Controls.Button found = null; Action<DependencyObject> walk = null;
        walk = x => { var b = x as System.Windows.Controls.Button; if (b != null && System.Windows.Automation.AutomationProperties.GetName(b) == name) found = b; foreach (var y in LogicalTreeHelper.GetChildren(x).OfType<DependencyObject>()) walk(y); };
        walk((DependencyObject)d.Content);
        if (found == null) throw new Exception("no button " + name);
        found.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }
    static void Settings(Dayledge d)
    {
        var keep = E(d); var folder = Path.GetDirectoryName((string)typeof(EntryStore).GetField("path", Any).GetValue(Get(d, "store")));
        Set(d, "page", 5); var t = Texts(d);
        Check(t.Contains("設定") && t.Contains("表示するとき") && t.Contains("全画面表示のとき") && t.Contains("閉じるボタン（×）"), "settings page");
        Click(d, "表示するとき 表示しない"); Click(d, "表示するとき 常に表示"); Click(d, "全画面表示のとき 隠さない"); Click(d, "閉じるボタン（×） 終了する");
        var saved = AppSettings.Load(folder);
        Check(saved.TaskbarMode == 1 && saved.KeepOnFullscreen && saved.QuitOnClose, "settings saved");
        t = Texts(d); Check(t.Count > 0 && Get(d, "settings") == null ? false : ((AppSettings)Get(d, "settings")).TaskbarMode == 1, "settings applied");
        Click(d, "表示するとき 最小化したとき"); Click(d, "全画面表示のとき 隠す"); Click(d, "閉じるボタン（×） 通知領域に残す");
        saved = AppSettings.Load(folder); Check(saved.TaskbarMode == 0 && !saved.KeepOnFullscreen && !saved.QuitOnClose, "settings back to default");
        Check(new AppSettings().TaskbarMode == AppSettings.TaskbarAlways, "default: always shown");
        File.WriteAllText(AppSettings.PathIn(folder), "{broken"); Check(AppSettings.Load(folder).TaskbarMode == AppSettings.TaskbarAlways, "broken settings file: defaults");
        File.WriteAllText(AppSettings.PathIn(folder), "{\"TaskbarMode\":9}"); Check(AppSettings.Load(folder).TaskbarMode == AppSettings.TaskbarAlways, "unknown setting value: defaults");
        File.WriteAllText(AppSettings.PathIn(folder), "{\"TaskbarMode\":0}"); Check(AppSettings.Load(folder).TaskbarMode == AppSettings.TaskbarWhenMinimized, "saved choice is kept");
        File.Delete(AppSettings.PathIn(folder));
        // Today page: short look at the schedule.
        Func<string, int, int, Entry> at = (n, s, e) => new Entry { Id = Guid.NewGuid(), Title = n, Date = DateTime.Today, IsEvent = true, Time = DateTime.Today.AddMinutes(s).ToString("HH:mm"), EndTime = DateTime.Today.AddMinutes(e).ToString("HH:mm") };
        int now = DateTime.Now.Hour * 60 + DateTime.Now.Minute;
        var cur = at("curEv", Math.Max(0, now - 10), Math.Min(1439, now + 50)); var nxt = at("nextEv", Math.Min(1430, now + 60), Math.Min(1439, now + 90));
        var hidden = at("calOnly", Math.Max(0, now - 5), Math.Min(1439, now + 5)); hidden.NotInSchedule = true;
        Set(d, "entries", new List<Entry> { cur, nxt, hidden }); Set(d, "page", 0); t = Texts(d);
        Check(t.Contains("今日のスケジュール") && t.Contains("いま") && t.Any(x => x.Contains("curEv")) && t.Any(x => x.Contains("nextEv")), "today: now and next " + now);
        Check(!t.Any(x => x.Contains("calOnly") && x.Contains("　")) && t.Contains("calOnly"), "today: calendar-only event not in the schedule look, still in the list");
        Set(d, "entries", new List<Entry>()); t = Texts(d); Check(t.Contains("時間の決まった予定はありません。"), "today: no schedule");
        // Calendar only events stay out of the schedule.
        Set(d, "entries", new List<Entry> { cur, hidden }); Set(d, "scheduleDay", DateTime.Today); Set(d, "page", 4); t = Texts(d);
        Check(t.Contains("curEv") && !t.Contains("calOnly") && t.Any(x => x.Contains("カレンダーだけに表示する予定が 1 件")), "schedule leaves out calendar-only events");
        Set(d, "page", 2); Set(d, "selectedDay", DateTime.Today); Set(d, "month", new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1)); t = Texts(d);
        Check(t.Contains("calOnly") && t.Any(x => x.Contains("カレンダーだけ")) && t.Any(x => x.Contains(cur.Time + "–" + cur.EndTime)), "calendar shows both, with end times");
        Check(t.Contains("スケジュールで見る"), "calendar links to the schedule");
        // Older versions do not know the flag.
        var old = new Entry { Id = hidden.Id, Title = hidden.Title, Date = hidden.Date, IsEvent = true, Time = hidden.Time, EndTime = hidden.EndTime };
        var mine = new Dictionary<Guid, SyncRecord> { { hidden.Id, new SyncRecord { Id = hidden.Id, Stamp = 7, Entry = hidden } } };
        SyncMerge.Merge(mine, new[] { new SyncRecord { Id = hidden.Id, Stamp = 7, Entry = old } });
        Check(mine[hidden.Id].Entry.NotInSchedule, "older version does not erase calendar only");
        Check(SyncMerge.Detect(new[] { new SyncRecord { Id = hidden.Id, Stamp = 7, Entry = old } }, new List<Entry> { hidden })[hidden.Id].Stamp > 7, "calendar only change is detected");
        Set(d, "entries", keep); Set(d, "page", 0); typeof(Dayledge).GetMethod("Draw", Any).Invoke(d, null);
    }
    static List<System.Windows.Controls.Button> Buttons(Window w)
    {
        var list = new List<System.Windows.Controls.Button>(); Action<DependencyObject> walk = null;
        walk = x => { var b = x as System.Windows.Controls.Button; if (b != null) list.Add(b); foreach (var y in LogicalTreeHelper.GetChildren(x).OfType<DependencyObject>()) walk(y); };
        walk((DependencyObject)w.Content); return list;
    }
    static List<string> WinTexts(Window w)
    {
        var list = new List<string>(); Action<DependencyObject> walk = null;
        walk = x => { var l = x as System.Windows.Controls.TextBlock; if (l != null) list.Add(l.Text); var c = x as System.Windows.Controls.ContentControl; if (c != null && c.Content is string) list.Add((string)c.Content); foreach (var y in LogicalTreeHelper.GetChildren(x).OfType<DependencyObject>()) walk(y); };
        walk((DependencyObject)w.Content); return list;
    }
    static void Press(Window w, string name)
    {
        var b = Buttons(w).FirstOrDefault(x => System.Windows.Automation.AutomationProperties.GetName(x) == name || (x.Content as string) == name);
        if (b == null) throw new Exception("no button " + name);
        b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }
    static void GuideShot(Window w, string file)
    {
        var v = (FrameworkElement)w.Content; v.Measure(new Size(1000, 760)); v.Arrange(new Rect(0, 0, 1000, 760)); v.UpdateLayout();
        var r = new RenderTargetBitmap(1000, 760, 96, 96, PixelFormats.Pbgra32); r.Render(v);
        var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(r)); using (var s = File.Create(file)) p.Save(s);
    }
    static void Guide(Dayledge d, string shots)
    {
        var folder = Path.GetDirectoryName((string)typeof(EntryStore).GetField("path", Any).GetValue(Get(d, "store")));
        var keepSettings = Get(d, "settings"); var keepLeft = Get(d, "miniOnLeft");
        if (File.Exists(AppSettings.PathIn(folder))) File.Delete(AppSettings.PathIn(folder));
        Set(d, "settings", new AppSettings());
        d.StartGuide(); var t = WinTexts(d);
        Check(t.Contains("Dayledge へようこそ") && t.Contains("1 / 4") && t.Contains("スキップ") && !t.Contains("戻る") && !t.Contains("Google 連携") , "guide: welcome page fills the window");
        GuideShot(d, shots + "\\guide-1.png");
        Press(d, "設定を始める"); t = WinTexts(d);
        Check(t.Contains("タスクバーの表示") && t.Contains("2 / 4") && t.Contains("いつも表示します。") && t.Contains("戻る"), "guide: taskbar page, always by default");
        GuideShot(d, shots + "\\guide-2.png");
        Press(d, "表示するとき 表示しない"); t = WinTexts(d); Check(t.Contains("タスクバーには表示しません。"), "guide: preview follows the choice");
        Press(d, "表示するとき 最小化したとき"); Press(d, "表示する位置 左側"); Press(d, "全画面表示のとき 隠さない");
        Check(!File.Exists(AppSettings.PathIn(folder)) && !(bool)Get(d, "miniOnLeft"), "guide: nothing saved before finishing");
        typeof(Dayledge).GetMethod("Draw", Any).Invoke(d, null); t = WinTexts(d); Check(t.Contains("2 / 4"), "guide: stays on redraw");
        Press(d, "次へ"); t = WinTexts(d);
        Check(t.Contains("起動と終了") && t.Contains("3 / 4"), "guide: start and close page");
        Press(d, "閉じるボタン（×） 終了する");
        Press(d, "戻る"); t = WinTexts(d); Check(t.Contains("2 / 4") && t.Contains("Dayledge を最小化している間だけ表示します。"), "guide: back keeps choices");
        Press(d, "次へ"); Press(d, "次へ"); t = WinTexts(d);
        Check(t.Contains("準備ができました") && t.Contains("最小化したとき・左側") && t.Contains("隠さない") && t.Contains("終了する") && !t.Contains("スキップ"), "guide: summary");
        GuideShot(d, shots + "\\guide-4.png");
        Press(d, "始める");
        var saved = AppSettings.Load(folder);
        Check(File.Exists(AppSettings.PathIn(folder)) && saved.TaskbarMode == 0 && saved.KeepOnFullscreen && saved.QuitOnClose && (bool)Get(d, "miniOnLeft"), "guide: choices saved on finish");
        t = WinTexts(d); Check(Get(d, "guide") == null && t.Contains("Google 連携") && ((AppSettings)Get(d, "settings")).QuitOnClose, "guide: pages come back, settings applied");
        // Skipping keeps the defaults and is not asked again.
        File.Delete(AppSettings.PathIn(folder)); Set(d, "settings", new AppSettings());
        d.StartGuide(); Press(d, "設定を始める"); Press(d, "表示するとき 表示しない"); Press(d, "スキップ");
        saved = AppSettings.Load(folder);
        Check(File.Exists(AppSettings.PathIn(folder)) && saved.TaskbarMode == AppSettings.TaskbarAlways && !saved.QuitOnClose && Get(d, "guide") == null, "guide: skip keeps defaults and writes the file");
        var bar = TaskbarColors.Current((Theme)Get(d, "theme")); Check(bar.Ink != null && bar.Rest != null, "taskbar colours");
        File.Delete(AppSettings.PathIn(folder)); Set(d, "settings", keepSettings); Set(d, "miniOnLeft", keepLeft);
        var side = (string)typeof(EntryStore).GetProperty("MiniSidePath", Any).GetValue(Get(d, "store")); if (File.Exists(side)) File.Delete(side);
        Set(d, "page", 0); typeof(Dayledge).GetMethod("Draw", Any).Invoke(d, null);
    }
    // 2.3.3: the strip widens into the free part of the taskbar, and what it shows can be chosen.
    static void Strip(Dayledge d, string shots)
    {
        var folder = Path.GetDirectoryName((string)typeof(EntryStore).GetField("path", Any).GetValue(Get(d, "store")));
        var keep = E(d); var keepSettings = Get(d, "settings");
        Func<int, int, TaskbarSpace.Span> sp = (l, r) => new TaskbarSpace.Span(l, r);
        // Centred icons at 1920: Start 496.., apps to 1425, tray from 1539.
        var bar = new List<TaskbarSpace.Span> { sp(496, 541), sp(543, 763), sp(765, 1425), sp(1539, 1920) };
        var l1 = TaskbarSpace.Free(bar, 0, 1920, true, 100, 6).Value; var r1 = TaskbarSpace.Free(bar, 0, 1920, false, 100, 6).Value;
        Check(l1.Left == 0 && l1.Right == 490 && r1.Left == 1431 && r1.Right == 1533, "free space: centred icons " + l1.Left + "-" + l1.Right + " / " + r1.Left + "-" + r1.Right);
        // Widgets at the far left take that part.
        bar.Add(sp(0, 160)); var l2 = TaskbarSpace.Free(bar, 0, 1920, true, 100, 6).Value;
        Check(l2.Left == 166 && l2.Right == 490, "free space: after widgets");
        // Icons at the left: both sides use the one gap.
        var lefty = new List<TaskbarSpace.Span> { sp(0, 44), sp(46, 600), sp(1600, 1920) };
        var l3 = TaskbarSpace.Free(lefty, 0, 1920, true, 100, 6).Value; var r3 = TaskbarSpace.Free(lefty, 0, 1920, false, 100, 6).Value;
        Check(l3.Left == 606 && l3.Right == 1594 && r3.Left == 606 && r3.Right == 1594, "free space: icons at the left");
        // Small gaps between buttons are not used; with no room the widest gap comes back.
        var full = new List<TaskbarSpace.Span> { sp(0, 900), sp(940, 1920) };
        var w = TaskbarSpace.Free(full, 0, 1920, true, 100, 6).Value; Check(w.Left == 906 && w.Right == 934, "free space: no room, widest gap");
        Check(TaskbarSpace.Free(new[] { sp(0, 1920) }, 0, 1920, true, 100, 6) == null, "free space: none");
        Check(TaskbarSpace.Occupied(IntPtr.Zero, 0, 0, 100, 40) == null, "reading a missing taskbar fails quietly");

        // What the strip shows.
        var now = DateTime.Today.AddHours(12);
        Func<string, int, int, DateTime, Entry> ev = (n, sm, e, day) => new Entry { Id = Guid.NewGuid(), Title = n, Date = day, IsEvent = true, Time = day.AddMinutes(sm).ToString("HH:mm"), EndTime = e < 0 ? null : day.AddMinutes(e).ToString("HH:mm") };
        var list = new List<Entry> { ev("past", 540, 600, DateTime.Today), ev("cur", 690, 750, DateTime.Today), ev("later", 840, 900, DateTime.Today),
            ev("tmr", 600, 660, DateTime.Today.AddDays(1)),
            new Entry { Id = Guid.NewGuid(), Title = "todo1", Priority = Priority.High, Date = DateTime.Today.AddDays(-1) } };
        Set(d, "entries", list);
        var s = new AppSettings(); Set(d, "settings", s);
        Func<List<string>> lines = () => d.StripLines(DateTime.Today, now).ToList();
        var x = lines();
        Check(x.Count == 4 && x[0] == "09:00–10:00　past" && x[3] == "To Do　期限切れ・高　todo1", "strip: same lines as before by default " + string.Join("|", x));
        s.StripCountdown = true; s.StripNoPast = true; s.StripTomorrow = true; x = lines();
        Check(x.Count == 4 && x[0] == "11:30–12:30　cur（いま・残り30分）" && x[1] == "14:00–15:00　later（あと2時間）" && x[2] == "明日　10:00–11:00　tmr", "strip: time left, past hidden, tomorrow " + string.Join("|", x));
        s.StripNoTimes = true; s.StripNoPriority = true; x = lines();
        Check(x[0] == "cur（いま・残り30分）" && x[3] == "To Do　期限切れ　todo1", "strip: no times, no priority");
        s.StripNoEvents = true; x = lines(); Check(x.Count == 1 && x[0].Contains("todo1"), "strip: To Do only");
        s.StripNoEvents = false; s.StripNoTodos = true; x = lines(); Check(x.Count == 3 && !x.Any(t => t.Contains("todo1")), "strip: events only");
        var count = (string)typeof(Dayledge).GetMethod("StripCountText", Any).Invoke(d, new object[] { DateTime.Today });
        Check(count == "予定 3", "strip: count follows the choice " + count);

        // Settings page: choices are saved and shown.
        Set(d, "settings", new AppSettings()); Set(d, "page", 5); typeof(Dayledge).GetMethod("Draw", Any).Invoke(d, null);
        var tx = Texts(d); Check(tx.Contains("表示の広さ") && tx.Contains("表示する内容") && tx.Contains("予定と To Do") && tx.Contains("予定や To Do が複数あるとき"), "settings: strip rows");
        Click(d, "表示の広さ 広め"); Click(d, "表示する内容 ロゴ（表示中）"); Click(d, "表示する内容 日付（非表示）"); Click(d, "予定と To Do 残り時間（非表示）");
        Click(d, "予定と To Do 予定（表示中）"); Click(d, "予定と To Do To Do（表示中）"); Click(d, "予定や To Do が複数あるとき 入るだけ並べる");
        var saved = AppSettings.Load(folder);
        Check(saved.StripWidth == 2 && saved.StripNoMark && saved.StripDate && saved.StripCountdown && saved.StripSideBySide, "settings: strip choices saved");
        Check(saved.StripNoTodos && !saved.StripNoEvents, "settings: turning off both keeps one");
        Click(d, "表示の広さ 空いている幅いっぱい"); Check(AppSettings.Load(folder).StripWidth == 0, "settings: full width");
        File.WriteAllText(AppSettings.PathIn(folder), "{\"TaskbarMode\":1,\"StripWidth\":9,\"StripNoEvents\":true,\"StripNoTodos\":true}");
        var odd = AppSettings.Load(folder); Check(odd.StripWidth == 0 && !odd.StripNoEvents && !odd.StripNoTodos, "settings: odd strip values fixed");
        File.WriteAllText(AppSettings.PathIn(folder), "{\"TaskbarMode\":1}");
        var older = AppSettings.Load(folder); Check(older.StripWidth == 0 && !older.StripNoMark && !older.StripDate && !older.StripSideBySide, "settings: file from 2.3.2 keeps the old look, full width");
        if (shots != null) { Set(d, "page", 5); Shot5(d, shots + "\\strip-settings.png"); }

        // The strip itself, drawn off screen: wider text asks for more width.
        Set(d, "settings", new AppSettings()); Set(d, "entries", list);
        var mini = new Window { Width = 900, Height = 48, WindowStyle = WindowStyle.None, ShowInTaskbar = false, Left = -5000, Top = -5000, AllowsTransparency = true };
        Set(d, "mini", mini); typeof(Dayledge).GetMethod("DrawMini", Any).Invoke(d, null);
        double one = (double)Get(d, "stripNeed");
        var ss = new AppSettings { StripSideBySide = true, StripDate = true, StripCount = true }; Set(d, "settings", ss); typeof(Dayledge).GetMethod("DrawMini", Any).Invoke(d, null);
        double all = (double)Get(d, "stripNeed");
        Check(one > 150 && all > one + 200, "strip: needed width " + one + " / " + all);
        if (shots != null) StripShot(mini, (int)all, shots + "\\strip-wide.png");
        ss.StripSideBySide = false; ss.StripDate = false; ss.StripCount = false; ss.StripNoMark = true; ss.StripNoToday = true; typeof(Dayledge).GetMethod("DrawMini", Any).Invoke(d, null);
        Check((double)Get(d, "stripNeed") < one, "strip: less shown, narrower");
        Set(d, "settings", new AppSettings()); typeof(Dayledge).GetMethod("DrawMini", Any).Invoke(d, null);
        if (shots != null) StripShot(mini, (int)one, shots + "\\strip-default.png");
        Set(d, "mini", null); Set(d, "miniPopup", null); mini.Close();
        File.Delete(AppSettings.PathIn(folder)); Set(d, "settings", keepSettings); Set(d, "entries", keep); Set(d, "page", 0); typeof(Dayledge).GetMethod("Draw", Any).Invoke(d, null);
    }
    static void Shot5(Dayledge d, string file)
    {
        typeof(Dayledge).GetMethod("Draw", Any).Invoke(d, null);
        var v = (FrameworkElement)d.Content; v.Measure(new Size(1000, 1500)); v.Arrange(new Rect(0, 0, 1000, 1500)); v.UpdateLayout();
        var r = new RenderTargetBitmap(1000, 1500, 96, 96, PixelFormats.Pbgra32); r.Render(v);
        var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(r)); using (var st = File.Create(file)) p.Save(st);
    }
    static void StripShot(Window mini, int width, string file)
    {
        var bg = new System.Windows.Controls.Border { Background = new SolidColorBrush(Color.FromRgb(32, 32, 32)), Child = (UIElement)null };
        var v = (FrameworkElement)mini.Content; mini.Content = null; bg.Child = v;
        bg.Measure(new Size(width, 48)); bg.Arrange(new Rect(0, 0, width, 48)); bg.UpdateLayout();
        var r = new RenderTargetBitmap(width, 48, 96, 96, PixelFormats.Pbgra32); r.Render(bg);
        var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(r)); using (var st = File.Create(file)) p.Save(st);
        bg.Child = null; mini.Content = v;
    }
    static string shotDir;
    static void EditorShot(Window w) { var v = (FrameworkElement)w.Content; var r = new RenderTargetBitmap((int)v.ActualWidth + 46, (int)v.ActualHeight + 46, 96, 96, PixelFormats.Pbgra32); r.Render(v); var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(r)); using (var s = File.Create(shotDir + "\\editor.png")) p.Save(s); }
    static void Durations(Dayledge d)
    {
        Check(Dayledge.DurationOf("10:00", "11:30") == 90 && Dayledge.DurationOf("10:00", "") == null && Dayledge.DurationOf("10:00", "09:00") == null, "duration from times");
        Check(Dayledge.EndAfter("10:00", 45) == "10:45" && Dayledge.EndAfter("23:30", 60) == "23:59" && Dayledge.EndAfter("", 30) == "", "end from duration");
        Check(Dayledge.DurationText(45) == "45分" && Dayledge.DurationText(90) == "1時間30分" && Dayledge.DurationText(120) == "2時間", "duration text");
        // The editor: end and length follow each other.
        var ev = new Entry { Id = Guid.NewGuid(), Title = "dur", Date = DateTime.Today, IsEvent = true, Time = "10:00", EndTime = "11:00" };
        var w = new Window(); Entry got = null;
        w.Content = typeof(Dayledge).GetMethod("EditorContent", Any).Invoke(d, new object[] { w, ev, true, DateTime.Today, (Action<Entry>)(x => got = x), null, null });
        w.Background = Brushes.Black; w.Width = 444; w.SizeToContent = SizeToContent.Height; w.Show(); EditorShot(w); var t = WinTexts(w); Check(t.Contains("所要時間") && t.Contains("1時間") && t.Contains("11:00"), "editor shows end and duration");
        Press(w, "所要時間 30分"); t = WinTexts(w); Check(t.Contains("10:30") && t.Contains("30分"), "duration sets the end");
        Press(w, "保存"); Check(got != null && got.EndTime == "10:30", "saved end from duration");
        Press(w, "所要時間 なし"); got = null; Press(w, "保存"); Check(got != null && got.EndTime == null, "no duration: no end");
        // Drag: top, bottom, move; rounded to 5 minutes, kept within the day.
        Func<Tuple<int, int>, string> s = x => x.Item1 + "-" + x.Item2;
        Check(s(Dayledge.DragTimes(2, 600, 660, 31)) == "630-660" && s(Dayledge.DragTimes(2, 600, 660, 200)) == "655-660" && s(Dayledge.DragTimes(2, 30, 60, -100)) == "0-60", "drag top edge");
        Check(s(Dayledge.DragTimes(3, 600, 660, 14)) == "600-675" && s(Dayledge.DragTimes(3, 600, 660, -200)) == "600-605" && s(Dayledge.DragTimes(3, 1400, 1430, 100)) == "1400-1439", "drag bottom edge");
        Check(s(Dayledge.DragTimes(4, 600, 660, 62)) == "660-720" && s(Dayledge.DragTimes(4, 600, 660, -1000)) == "0-60" && s(Dayledge.DragTimes(4, 600, 660, 2000)) == "1379-1439", "move keeps the length");
        w.Close();
        // Each event in the schedule shows its length (2.2.3).
        var keep = E(d);
        var shortEv = new Entry { Id = Guid.NewGuid(), Title = "short", Date = DateTime.Today, IsEvent = true, Time = "13:00", EndTime = "13:30" };
        var openEv = new Entry { Id = Guid.NewGuid(), Title = "open", Date = DateTime.Today, IsEvent = true, Time = "15:00" };
        Set(d, "entries", new List<Entry> { ev, shortEv, openEv }); Set(d, "scheduleDay", DateTime.Today); Set(d, "page", 4);
        var st = Texts(d);
        Check(st.Contains("10:00–11:00（1時間）") && st.Any(x => x.StartsWith("13:00–13:30（30分）")) && st.Any(x => x.StartsWith("15:00  open")), "schedule shows each length: " + string.Join("|", st.Where(x => x.Contains(":"))));
        Set(d, "entries", keep); Set(d, "page", 0); typeof(Dayledge).GetMethod("Draw", Any).Invoke(d, null);
    }    static void Links(Dayledge d, string state)
    {
        var opened = new List<string>(); var keep = GoogleDrive.OpenBrowser;
        Set(d, "page", 3); typeof(Dayledge).GetMethod("Draw", Any).Invoke(d, null);
        var found = new Dictionary<string, System.Windows.Controls.Button>();
        Action<DependencyObject> walk = null;
        walk = x => { var b = x as System.Windows.Controls.Button; if (b != null) found[System.Windows.Automation.AutomationProperties.GetName(b)] = b; foreach (var c in LogicalTreeHelper.GetChildren(x).OfType<DependencyObject>()) walk(c); };
        walk((DependencyObject)d.Content);
        Action<string> click = n => found[n].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        GoogleDrive.OpenBrowser = opened.Add;
        click("プライバシーポリシーをブラウザーで開く"); click("利用規約をブラウザーで開く");
        Check(opened.SequenceEqual(new[] { "https://sodane001.pages.dev/daybook-privacy", "https://sodane001.pages.dev/daybook-terms" }), "links open the right pages: " + state);
        GoogleDrive.OpenBrowser = u => { throw new InvalidOperationException("x"); };
        click("利用規約をブラウザーで開く"); Check(Err(d).Contains("daybook-terms"), "browser failure is shown: " + state);
        GoogleDrive.OpenBrowser = keep; Set(d, "syncError", null); Set(d, "page", 0);
    }
    static object Get(Dayledge d, string n) { return typeof(Dayledge).GetField(n, Any).GetValue(d); }
    static void Set(Dayledge d, string n, object v) { typeof(Dayledge).GetField(n, Any).SetValue(d, v); }
    static List<Entry> E(Dayledge d) { return (List<Entry>)Get(d, "entries"); }
    static bool Save(Dayledge d, List<Entry> e) { return (bool)typeof(Dayledge).GetMethod("Save", Any).Invoke(d, new object[] { e, d }); }
    static void Add(Dayledge d, string t) { Save(d, E(d).Concat(new[] { new Entry { Id = Guid.NewGuid(), Title = t, Date = DateTime.Today, IsEvent = true, Time = "10:30", Notes = "メモ" } }).ToList()); }
    static void Put(Dayledge d, string from, string to) { Save(d, E(d).Select(x => x.Title == from ? new Entry { Id = x.Id, Title = to, Date = x.Date, IsEvent = x.IsEvent, Time = x.Time, Notes = x.Notes } : x).ToList()); }
    static void Del(Dayledge d, string t) { Save(d, E(d).Where(x => x.Title != t).ToList()); }
    static string T(Dayledge d) { return string.Join(",", E(d).Select(x => x.Title).OrderBy(x => x, StringComparer.Ordinal)); }
    static bool Sync(Dayledge d) { return Wait(d.SyncAsync()); }
    static void Both(Dayledge a, Dayledge b) { Sync(a); Sync(b); Sync(a); }
    static string Err(Dayledge d) { return (string)Get(d, "syncError"); }
    static Dayledge Open(string dir)
    {
        var d = new Dayledge(new EntryStore(Path.Combine(dir, "entries.json")));
        d.googleClient = new GoogleClient { Id = "test-id", Secret = "test" };
        d.confirmGoogle = s => true;
        return d;
    }
    static void Shot(Dayledge d, string file)
    {
        Set(d, "page", 3); typeof(Dayledge).GetMethod("Draw", Any).Invoke(d, null);
        var v = (FrameworkElement)d.Content; v.Measure(new Size(1000, 620)); v.Arrange(new Rect(0, 0, 1000, 620)); v.UpdateLayout();
        var r = new RenderTargetBitmap(1000, 620, 96, 96, PixelFormats.Pbgra32); r.Render(v);
        var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(r)); using (var s = File.Create(file)) p.Save(s);
        Set(d, "page", 0);
    }

    [STAThread]
    static int Main(string[] args)
    {
        string root = Path.Combine(args[0], "data" + Guid.NewGuid().ToString("N"));
        new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var probe = new TcpListener(IPAddress.Loopback, 0); probe.Start(); int port = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
        var http = new HttpListener(); http.Prefixes.Add("http://localhost:" + port + "/"); http.Start();
        Task.Run(() => { while (true) { var c = http.GetContext(); Task.Run(() => { try { Serve(c); } catch (Exception x) { Console.WriteLine("server " + x.Message); c.Response.Abort(); } }); } });
        GoogleDrive.TokenUrl = "http://localhost:" + port + "/token"; GoogleDrive.ApiUrl = "http://localhost:" + port;
        bool deny = false, mute = false;
        GoogleDrive.OpenBrowser = url => Task.Run(() =>
        {
            if (mute) return;
            Func<string, string> g = n => Uri.UnescapeDataString(Regex.Match(url, "[?&]" + n + "=([^&]+)").Groups[1].Value);
            challenge = g("code_challenge"); lastScope = g("scope"); string back = g("redirect_uri");
            using (var w = new WebClient()) { try { w.DownloadString(back + "?state=wrong&code=evil"); } catch (WebException) { } }
            using (var w = new WebClient { Encoding = Encoding.UTF8 }) { lastPage = w.DownloadString(back + "?state=" + g("state") + (deny ? "&error=access_denied" : "&code=C%2F1")); lastPolicy = w.ResponseHeaders["Content-Security-Policy"] + w.ResponseHeaders["Cache-Control"]; }
        });

        Dayledge a = Open(root + "\\a"), b = Open(root + "\\b");
        Shot(a, args[0] + "\\page-off.png"); Links(a, "not connected");
        var clientless = a.googleClient; a.googleClient = null; Links(a, "no client"); a.googleClient = clientless;
        Add(a, "A1"); Add(b, "B1");
        Check(!Sync(a) && files.Count == 0, "not connected: nothing sent");
        deny = true; WaitAny(a.ConnectAsync()); Check(Get(a, "login") == null && Err(a) != null, "denied sign-in"); deny = false;
        for (int i = 0; i < 50 && lastPage == null; i++) Thread.Sleep(50);
        Check(lastPage != null && lastPage.Contains("連携をキャンセルしました") && lastPage.TrimEnd().EndsWith("</html>"), "cancel page arrives whole");
        lastPage = null;
        mode = "noscope"; WaitAny(a.ConnectAsync()); Check(Get(a, "login") == null, "scope not granted"); mode = "";
        mute = true; var pending = a.ConnectAsync(); ((CancellationTokenSource)Get(a, "signingIn")).Cancel(); WaitAny(pending); mute = false;
        Check(Get(a, "login") == null && Get(a, "signingIn") == null, "sign-in cancelled");
        a.confirmGoogle = s => false; WaitAny(a.ConnectAsync()); Check(Get(a, "login") == null && files.Count == 0, "confirm No sends nothing"); a.confirmGoogle = s => true;
        WaitAny(a.ConnectAsync()); Check(Get(a, "login") != null && files.Count == 1, "sign-in with PKCE, wrong state ignored");
        Check(lastPage.Contains("ログインを確認しました") && lastPage.TrimEnd().EndsWith("</html>") && !lastPage.Contains("C/1"), "login page arrives whole");
        Check(!Regex.IsMatch(lastPage, "https?://") && lastPolicy.Contains("default-src 'none'") && lastPolicy.Contains("no-store"), "login page loads nothing and is not cached");
        File.WriteAllText(args[0] + "\\login-done.html", GoogleDrive.LoginPage(true)); File.WriteAllText(args[0] + "\\login-stop.html", GoogleDrive.LoginPage(false));
        Today(a);
        Schedule(a);
        Settings(a);
        Guide(a, args[0]);
        Strip(a, args[0]);
        shotDir = args[0]; Durations(a);
        Check(lastScope == GoogleDrive.Scope, "only drive.appdata requested");
        WaitAny(b.ConnectAsync()); Sync(a);
        Check(T(a) == "A1,B1" && T(b) == "A1,B1" && files.Count == 2, "first connect merges both (paging)");
        Check(!Encoding.UTF8.GetString(File.ReadAllBytes(root + "\\a\\google-login.dat")).Contains("RefreshToken"), "login encrypted");
        Shot(a, args[0] + "\\page-on.png"); Links(a, "connected");
        int u = uploads; Sync(a); Sync(b); Check(uploads == u, "no change: no upload");
        Put(a, "A1", "A1x"); Both(a, b); Check(T(b) == "A1x,B1", "edit travels");
        var x1 = E(b).First(e => e.Title == "A1x"); Check(x1.IsEvent && x1.Time == "10:30" && x1.Notes == "メモ" && x1.Date == DateTime.Today, "all fields travel");
        Save(a, E(a).Select(x => x.Title == "A1x" ? new Entry { Id = x.Id, Title = x.Title, Date = x.Date, IsEvent = true, Time = x.Time, EndTime = "11:45", Notes = x.Notes } : x).ToList()); Both(a, b);
        Check(E(b).First(e => e.Title == "A1x").EndTime == "11:45", "end time travels");
        Save(b, E(b).Concat(new[] { new Entry { Id = Guid.NewGuid(), Title = "T", Priority = Priority.High, Done = true } }).ToList()); Both(b, a);
        var t1 = E(a).First(e => e.Title == "T"); Check(t1.Done && !t1.IsEvent && t1.Date == null && t1.Priority == Priority.High, "to-do fields travel"); Del(a, "T"); Both(a, b);
        Del(b, "B1"); Both(b, a); Check(T(a) == "A1x", "delete travels"); Both(a, b); Check(T(a) == "A1x" && T(b) == "A1x", "deleted stays deleted");
        Put(a, "A1x", "fromA"); Sync(a); Put(b, "A1x", "fromB"); Both(b, a); Check(T(a) == T(b), "conflict converges: " + T(a));
        Check(T(a) == "fromB" , "newer detected edit wins");
        Put(a, "fromB", "older"); Thread.Sleep(50); Put(b, "fromB", "fromC"); Sync(b); Both(a, b); Check(T(a) == "fromC" && T(b) == "fromC", "older offline edit loses: " + T(a)); Put(a, "fromC", "fromB"); Both(a, b);
        Add(a, "oA"); Add(b, "oB"); var ta = a.SyncAsync(); var tb = b.SyncAsync(); WaitAny(Task.WhenAll(ta, tb)); Both(a, b); Check(T(a) == "fromB,oA,oB" && T(a) == T(b), "simultaneous sync loses nothing");
        mode = "down"; Add(a, "offline"); Check(!Sync(a) && T(a).Contains("offline") && (bool)Get(a, "syncDirty"), "offline keeps local change"); mode = ""; Both(a, b); Check(T(b).Contains("offline"), "sent after recovery");
        mode = "noupload"; Add(a, "up"); Check(!Sync(a) && (bool)Get(a, "syncDirty"), "upload refused stays pending"); mode = ""; Both(a, b); Check(T(b).Contains("up"), "sent after refusal");
        mode = "401once"; Check(Sync(a) && refreshes > 0, "access token renewed after 401");
        a.Close(); a = Open(root + "\\a"); Check(Get(a, "login") != null, "login kept after restart"); u = uploads; Sync(a); Check(T(a) == T(b) && uploads == u, "restart syncs cleanly");
        string full = T(a);
        // Version 1.0 edits the same data file while this version is not running.
        a.Close(); var store = new EntryStore(root + "\\a\\entries.json"); var l = store.Load(); l.RemoveAll(e => e.Title == "up"); l[0].Title = "by10"; store.Save(l);
        a = Open(root + "\\a"); Both(a, b); Check(T(b) == T(a) && T(b).Contains("by10") && !T(b).Split(',').Contains("up"), "1.0 edits are picked up");
        full = T(b);
        a.Close(); File.Delete(root + "\\a\\entries.json"); a = Open(root + "\\a"); Add(a, "afterloss"); Set(a, "closeAllowed", true); a.Close(); a = Open(root + "\\a"); Both(a, b);
        Check(T(b) == string.Join(",", (full + ",afterloss").Split(',').OrderBy(s => s, StringComparer.Ordinal)) && T(a) == T(b), "lost data file never deletes remote");
        full = T(a); a.Close(); File.WriteAllText(root + "\\a\\google-sync.json", "{broken"); a = Open(root + "\\a"); Both(a, b); Check(T(a) == full && T(b) == full, "broken state file is safe");
        a.Close(); File.WriteAllText(root + "\\a\\entries.json", "{broken"); a = Open(root + "\\a"); Check(!Sync(a) && File.ReadAllText(root + "\\a\\entries.json") == "{broken", "broken data file is not synced"); a.Close();
        File.Delete(root + "\\a\\entries.json"); a = Open(root + "\\a"); Both(a, b); Check(T(a) == full && T(b) == full, "recovers from Google");
        string key = "acct1/f99"; files[key] = new KeyValuePair<string, byte[]>("daybook-sync-z.json", Encoding.UTF8.GetBytes("{bad")); Check(!Sync(a) && T(a) == full, "damaged remote stops sync");
        files[key] = new KeyValuePair<string, byte[]>("daybook-sync-z.json", Encoding.UTF8.GetBytes("{\"Version\":2,\"Records\":[]}")); Check(!Sync(a) && Err(a).Contains("新しいバージョン"), "newer format stops sync"); files.Remove(key);
        mode = "expired"; Check(!Sync(a) && Get(a, "login") == null && T(a) == full, "expired login disconnects, data stays"); mode = "";
        Del(a, "afterloss"); WaitAny(a.ConnectAsync()); Sync(b); Check(!T(b).Contains("afterloss") && T(a) == T(b), "delete while disconnected travels after reconnect");
        full = T(a); a.Disconnect(null); Check(T(a) == full && !File.Exists(root + "\\a\\google-login.dat") && Sync(b), "disconnect keeps data and the other PC");
        account = "acct2"; string seen = ""; a.confirmGoogle = s => { seen = s; return true; }; WaitAny(a.ConnectAsync()); Check(seen.Contains("別のアカウント") && T(a) == full, "other account: warned, nothing deleted");
        // Edits made while a sync is in flight are kept and sent.
        var run = a.SyncAsync(); Add(a, "inflight"); WaitAny(run); Sync(a); Check(files.Where(f => f.Key.StartsWith("acct2")).Any(f => Encoding.UTF8.GetString(f.Value.Value).Contains("inflight")), "edit during sync is sent");
        // Closing with unsent changes sends them first.
        a.ShowInTaskbar = false; a.WindowStartupLocation = WindowStartupLocation.Manual; a.Left = -5000; a.Show(); Sync(a);
        Add(a, "onclose"); var closed = new TaskCompletionSource<bool>(); a.Closed += (s, e) => closed.SetResult(true); a.Close(); WaitAny(closed.Task);
        Check(files.Where(f => f.Key.StartsWith("acct2")).Any(f => Encoding.UTF8.GetString(f.Value.Value).Contains("onclose")), "closing sends pending changes");
        Console.WriteLine(passed + " passed, " + failed + " failed");
        return failed;
    }
}
