using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

#pragma warning disable 0649 // Fields below are filled by the JSON reader.

[DataContract]
internal sealed class SyncRecord
{
    [DataMember] public Guid Id;
    [DataMember] public long Stamp;
    [DataMember] public bool Deleted;
    [DataMember] public Entry Entry;
}

[DataContract]
internal sealed class SyncState
{
    [DataMember] public int Version = 1;
    [DataMember] public string Device = Guid.NewGuid().ToString("N");
    [DataMember] public string Account;
    [DataMember] public List<SyncRecord> Records = new List<SyncRecord>();
}

[DataContract]
internal sealed class SyncFile
{
    [DataMember] public int Version;
    [DataMember] public List<SyncRecord> Records;
}

[DataContract]
internal sealed class GoogleLogin
{
    [DataMember] public string RefreshToken;
    [DataMember] public string AccountId;
    [DataMember] public string Email;
}

[DataContract]
internal sealed class GoogleClientFile
{
    [DataMember(Name = "installed")] public GoogleClient Installed;
}

[DataContract]
internal sealed class GoogleClient
{
    [DataMember(Name = "client_id")] public string Id;
    [DataMember(Name = "client_secret")] public string Secret;
}

[DataContract]
internal sealed class TokenReply
{
    [DataMember(Name = "access_token")] public string AccessToken;
    [DataMember(Name = "refresh_token")] public string RefreshToken;
    [DataMember(Name = "scope")] public string Scope;
    [DataMember(Name = "expires_in")] public int ExpiresIn;
}

[DataContract]
internal sealed class TokenError
{
    [DataMember(Name = "error")] public string Error;
}

[DataContract]
internal sealed class AboutReply
{
    [DataMember(Name = "user")] public AboutUser User;
}

[DataContract]
internal sealed class AboutUser
{
    [DataMember(Name = "permissionId")] public string Id;
    [DataMember(Name = "emailAddress")] public string Email;
}

[DataContract]
internal sealed class DriveList
{
    [DataMember(Name = "nextPageToken")] public string Next;
    [DataMember(Name = "files")] public List<DriveFile> Files;
}

[DataContract]
internal sealed class DriveFile
{
    [DataMember(Name = "id")] public string Id;
    [DataMember(Name = "name")] public string Name;
    [DataMember(Name = "md5Checksum")] public string Hash;
}

/// <summary>An error whose message can be shown to the user.</summary>
internal sealed class SyncException : Exception
{
    public readonly bool LoginExpired;
    public SyncException(string message, bool loginExpired = false) : base(message) { LoginExpired = loginExpired; }
}

internal static class Json
{
    public static byte[] Write<T>(T value)
    {
        using (var stream = new MemoryStream())
        {
            new DataContractJsonSerializer(typeof(T)).WriteObject(stream, value);
            return stream.ToArray();
        }
    }

    public static T Read<T>(byte[] bytes)
    {
        using (var stream = new MemoryStream(bytes))
            return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
    }

    public static void Save(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}

/// <summary>
/// Merges entries between computers. Every computer uploads only its own file, so two computers can never
/// overwrite each other's upload. The newest change to each entry wins, and deletions are kept as records.
/// </summary>
internal static class SyncMerge
{
    private static bool Same(Entry a, Entry b)
    {
        return a.Title == b.Title && (a.Notes ?? "") == (b.Notes ?? "") && a.Date == b.Date
            && (a.Time ?? "") == (b.Time ?? "") && (a.EndTime ?? "") == (b.EndTime ?? "") && a.NotInSchedule == b.NotInSchedule && a.IsEvent == b.IsEvent && a.Done == b.Done && a.Priority == b.Priority
            && a.Color == b.Color && a.Icon == b.Icon && a.Repeat == b.Repeat && a.RepeatDays == b.RepeatDays
            && (a.RepeatEnd ?? "") == (b.RepeatEnd ?? "") && SkipText(a) == SkipText(b) && (a.Routine ?? "") == (b.Routine ?? "") && a.EventId == b.EventId;
    }

    private static string SkipText(Entry entry)
    {
        return entry.Skip == null ? "" : string.Join(",", entry.Skip.OrderBy(key => key, StringComparer.Ordinal));
    }

    /// <summary>The fields every version has.</summary>
    private static bool SameBefore21(Entry a, Entry b)
    {
        return a.Title == b.Title && (a.Notes ?? "") == (b.Notes ?? "") && a.Date == b.Date
            && (a.Time ?? "") == (b.Time ?? "") && a.IsEvent == b.IsEvent && a.Done == b.Done && a.Priority == b.Priority;
    }

    /// <summary>How many fields added since 2.1.0 are set: the end time (2.1.0), calendar only (2.2.0), colour, icon and repetition (2.4.0).</summary>
    private static int Newer(Entry entry)
    {
        return (string.IsNullOrEmpty(entry.EndTime) ? 0 : 1) + (entry.NotInSchedule ? 1 : 0)
            + (entry.Color == null ? 0 : 1) + (entry.Icon == null ? 0 : 1)
            + (entry.Repeat == 0 ? 0 : 1) + (entry.RepeatDays == 0 ? 0 : 1) + (entry.RepeatEnd == null ? 0 : 1)
            + (entry.Skip == null || entry.Skip.Count == 0 ? 0 : 1) + (entry.Routine == null ? 0 : 1) + (entry.EventId == null ? 0 : 1);
    }

    /// <summary>Returns the known records updated with whatever changed locally since the last sync.</summary>
    public static Dictionary<Guid, SyncRecord> Detect(IEnumerable<SyncRecord> known, List<Entry> entries)
    {
        var records = known.ToDictionary(record => record.Id);
        long stamp = DateTime.UtcNow.Ticks;
        foreach (var record in records.Values) stamp = Math.Max(stamp, record.Stamp + 1);
        var present = new HashSet<Guid>();
        foreach (var entry in entries)
        {
            if (!present.Add(entry.Id)) throw new SyncException("このPCのデータに重複した項目があるため、同期できません。");
            SyncRecord old;
            if (!records.TryGetValue(entry.Id, out old))
                // Never synced from here: lose to any record another computer already holds.
                records[entry.Id] = new SyncRecord { Id = entry.Id, Stamp = 1, Entry = entry };
            else if (old.Deleted || !Same(old.Entry, entry))
                records[entry.Id] = new SyncRecord { Id = entry.Id, Stamp = stamp, Entry = entry };
        }
        foreach (var gone in records.Values.Where(record => !record.Deleted && !present.Contains(record.Id)).ToList())
            records[gone.Id] = new SyncRecord { Id = gone.Id, Stamp = stamp, Deleted = true };
        return records;
    }

    public static void Merge(Dictionary<Guid, SyncRecord> records, IEnumerable<SyncRecord> remote)
    {
        foreach (var theirs in remote)
        {
            SyncRecord ours;
            if (records.TryGetValue(theirs.Id, out ours) && theirs.Stamp == ours.Stamp && !theirs.Deleted && !ours.Deleted
                && SameBefore21(theirs.Entry, ours.Entry) && Newer(theirs.Entry) != Newer(ours.Entry))
            {
                // An older computer sends the same change without the fields it does not know.
                if (Newer(theirs.Entry) > Newer(ours.Entry)) records[theirs.Id] = theirs;
                continue;
            }
            if (ours == null || theirs.Stamp > ours.Stamp || (theirs.Stamp == ours.Stamp
                && string.CompareOrdinal(Encoding.UTF8.GetString(Json.Write(theirs)),
                    Encoding.UTF8.GetString(Json.Write(ours))) > 0))
                records[theirs.Id] = theirs;
        }
    }

    /// <summary>The entry list for the merged records, or null when it equals the current list.</summary>
    public static List<Entry> Apply(Dictionary<Guid, SyncRecord> records, List<Entry> entries)
    {
        var result = new List<Entry>();
        bool changed = false;
        var present = new HashSet<Guid>();
        foreach (var entry in entries)
        {
            present.Add(entry.Id);
            var record = records[entry.Id];
            if (record.Deleted) { changed = true; continue; }
            if (!Same(record.Entry, entry)) changed = true;
            result.Add(record.Entry);
        }
        foreach (var record in records.Values.Where(record => !record.Deleted && !present.Contains(record.Id)))
        {
            result.Add(record.Entry);
            changed = true;
        }
        return changed ? result : null;
    }

    public static bool Valid(IEnumerable<SyncRecord> records)
    {
        var ids = new HashSet<Guid>();
        return records != null && records.All(record => record != null && ids.Add(record.Id)
            && record.Stamp > 0 && record.Stamp < DateTime.MaxValue.Ticks
            && (record.Deleted || (record.Entry != null && record.Entry.Id == record.Id
                && !string.IsNullOrWhiteSpace(record.Entry.Title)
                && (!record.Entry.IsEvent || record.Entry.Date.HasValue))));
    }

    public static byte[] Pack(Dictionary<Guid, SyncRecord> records)
    {
        return Json.Write(new SyncFile { Version = 1, Records = records.Values.OrderBy(record => record.Id).ToList() });
    }
}

/// <summary>Local files used by the sync. The Google login is encrypted for the current Windows user.</summary>
internal sealed class SyncStore
{
    private readonly string statePath, loginPath;

    public SyncStore(string directory)
    {
        statePath = Path.Combine(directory, "google-sync.json");
        loginPath = Path.Combine(directory, "google-login.dat");
    }

    public SyncState LoadState()
    {
        if (!File.Exists(statePath)) return new SyncState();
        try
        {
            var state = Json.Read<SyncState>(File.ReadAllBytes(statePath));
            if (state != null && state.Version == 1 && !string.IsNullOrEmpty(state.Device) && SyncMerge.Valid(state.Records))
                return state;
        }
        catch (SerializationException) { }
        return new SyncState(); // A fresh state never deletes or overwrites anything held by another computer.
    }

    public void SaveState(SyncState state) { Json.Save(statePath, Json.Write(state)); }
    public bool HasState { get { return File.Exists(statePath); } }

    public GoogleLogin LoadLogin()
    {
        if (!File.Exists(loginPath)) return null;
        try
        {
            var login = Json.Read<GoogleLogin>(ProtectedData.Unprotect(File.ReadAllBytes(loginPath), null, DataProtectionScope.CurrentUser));
            return login == null || string.IsNullOrEmpty(login.RefreshToken) || string.IsNullOrEmpty(login.AccountId) ? null : login;
        }
        catch (CryptographicException) { return null; }
        catch (SerializationException) { return null; }
    }

    public void SaveLogin(GoogleLogin login)
    {
        Json.Save(loginPath, ProtectedData.Protect(Json.Write(login), null, DataProtectionScope.CurrentUser));
    }

    public void DeleteLogin() { if (File.Exists(loginPath)) File.Delete(loginPath); }
}

/// <summary>Blocking Google calls. Used from a worker thread, one operation at a time.</summary>
internal sealed class GoogleDrive
{
    // Only Dayledge's own hidden folder: this scope cannot see other Drive files, Calendar or Gmail.
    internal const string Scope = "https://www.googleapis.com/auth/drive.appdata";
    internal static string AuthUrl = "https://accounts.google.com/o/oauth2/v2/auth";
    internal static string TokenUrl = "https://oauth2.googleapis.com/token";
    internal static string ApiUrl = "https://www.googleapis.com";
    internal static Action<string> OpenBrowser = url => Process.Start(url);

    // Kept from Daybook: other PCs, older versions and Dayledge Web (sync.js) read and write these names.
    private const string Prefix = "daybook-sync-";
    private readonly GoogleClient client;
    private readonly Dictionary<string, KeyValuePair<string, SyncFile>> cache = new Dictionary<string, KeyValuePair<string, SyncFile>>();
    private string refreshToken, accessToken;
    private DateTime expires;

    static GoogleDrive() { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } // TLS 1.2

    public GoogleDrive(GoogleClient client, string refreshToken)
    {
        this.client = client;
        this.refreshToken = refreshToken;
    }

    public static GoogleClient LoadClient()
    {
        using (var stream = typeof(GoogleDrive).Assembly.GetManifestResourceStream("google-client.json"))
        {
            if (stream == null) return null;
            try
            {
                GoogleClientFile file;
                using (var reader = new StreamReader(stream)) // Skips the BOM some editors add.
                    file = Json.Read<GoogleClientFile>(Encoding.UTF8.GetBytes(reader.ReadToEnd()));
                return file == null || file.Installed == null || string.IsNullOrEmpty(file.Installed.Id) ? null : file.Installed;
            }
            catch (SerializationException) { return null; }
        }
    }

    private static string UrlSafe(byte[] bytes)
    {
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static string RandomText()
    {
        var bytes = new byte[32];
        using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
        return UrlSafe(bytes);
    }

    private static byte[] Form(params string[] pairs)
    {
        var parts = new List<string>();
        for (int i = 0; i < pairs.Length; i += 2)
            if (pairs[i + 1] != null) parts.Add(pairs[i] + "=" + Uri.EscapeDataString(pairs[i + 1]));
        return Encoding.ASCII.GetBytes(string.Join("&", parts));
    }

    /// <summary>Signs in with the user's browser and returns the new login. Nothing is stored yet.</summary>
    public GoogleLogin SignIn(CancellationToken cancel)
    {
        string state = RandomText(), verifier = RandomText(), challenge;
        using (var hasher = SHA256.Create()) challenge = UrlSafe(hasher.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            string redirect = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/";
            OpenBrowser(AuthUrl + "?" + Encoding.ASCII.GetString(Form("client_id", client.Id, "redirect_uri", redirect,
                "response_type", "code", "scope", Scope, "state", state, "code_challenge", challenge,
                "code_challenge_method", "S256", "access_type", "offline", "prompt", "select_account consent")));
            string code = WaitForCode(listener, state, cancel);
            var reply = Token(Form("client_id", client.Id, "client_secret", client.Secret, "code", code,
                "code_verifier", verifier, "grant_type", "authorization_code", "redirect_uri", redirect));
            if (reply.Scope == null || !reply.Scope.Split(' ').Contains(Scope))
                throw new SyncException("Google の画面で、Dayledge のデータ保存が許可されませんでした。もう一度連携し、許可を選んでください。");
            if (string.IsNullOrEmpty(reply.RefreshToken))
                throw new SyncException("Google からログイン情報を受け取れませんでした。もう一度お試しください。");
            refreshToken = reply.RefreshToken;
            SetAccess(reply);
        }
        finally { listener.Stop(); }
        var about = Json.Read<AboutReply>(Call("GET", "/drive/v3/about?fields=user(permissionId,emailAddress)", null, null));
        if (about == null || about.User == null || string.IsNullOrEmpty(about.User.Id))
            throw new SyncException("Google アカウントを確認できませんでした。");
        return new GoogleLogin { RefreshToken = refreshToken, AccountId = about.User.Id, Email = about.User.Email };
    }

    /// <summary>The page the browser shows after the Google screen. It loads nothing from anywhere.</summary>
    internal static string LoginPage(bool allowed)
    {
        return @"<!doctype html>
<html lang='ja'>
<meta charset='utf-8'>
<meta name='viewport' content='width=device-width, initial-scale=1'>
<title>Dayledge</title>
<style>
:root { --desk: #cfe0fa; --card: #fff; --ink: #14223c; --muted: #52617c; --line: #d5deec; --blue: #1d50b0; --stop: #8c430d; color-scheme: light }
@media (prefers-color-scheme: dark) {
  :root { --desk: #1b2d4f; --card: #1a202b; --ink: #eef2f9; --muted: #a9b5c9; --line: #303a4b; --blue: #9dc1fb; --stop: #ffbd78; color-scheme: dark }
}
* { box-sizing: border-box }
body { margin: 0; min-height: 100vh; display: grid; place-items: center; padding: 24px; background: var(--desk); color: var(--ink);
  font: 16px/1.8 'Segoe UI', 'Yu Gothic UI', Meiryo, sans-serif }
main { width: 100%; max-width: 460px; background: var(--card); border-radius: 18px; padding: 44px 36px 36px; text-align: center;
  box-shadow: 0 24px 60px -24px rgb(10 30 70 / .5) }
svg { display: block; margin: 0 auto }
h1 { margin: 24px 0 8px; font-size: 1.55rem; line-height: 1.4 }
p { margin: 0 } .close { margin-top: 28px; padding-top: 20px; border-top: 1px solid var(--line); color: var(--muted); font-size: .88rem }
.done h1 { color: var(--blue) } .stop h1 { color: var(--stop) }
.mark { stroke-dasharray: 60; animation: draw .5s .15s ease-out backwards }
@keyframes draw { from { stroke-dashoffset: 60 } }
@media (prefers-reduced-motion: reduce) { .mark { animation: none } }
</style>
<body>
<main class='" + (allowed ? "done" : "stop") + @"'>
<svg width='96' height='96' viewBox='0 0 96 96' role='img' aria-label='Dayledge'>
<defs><linearGradient id='g' x1='0' y1='0' x2='1' y2='1'><stop stop-color='#2f74e0'/><stop offset='1' stop-color='#19459c'/></linearGradient></defs>
<rect x='2' y='2' width='92' height='92' rx='24' fill='url(#g)'/>
<rect x='19' y='26' width='58' height='51' rx='8' fill='#f8fbff'/><path d='M19 42V34a8 8 0 0 1 8-8h42a8 8 0 0 1 8 8v8z' fill='#d0e4ff'/>
<path d='M33 21v13M63 21v13' stroke='#f8fbff' stroke-width='7' stroke-linecap='round'/>
" + (allowed ? "<path class='mark' d='M36 58l9 9 16-17' " : "<path class='mark' d='M39 51l18 17M57 51L39 68' ") +
@"fill='none' stroke='#1d50b0' stroke-width='7' stroke-linecap='round' stroke-linejoin='round'/>
</svg>
" + (allowed ? @"<h1>ログインを確認しました</h1>
<p>Dayledge の画面に戻り、連携の確認に進んでください。</p>" : @"<h1>連携をキャンセルしました</h1>
<p>連携するときは、Dayledge の「Google 連携」からもう一度お試しください。</p>") + @"
<p class='close'>このページは閉じて構いません。</p>
</main>
</body>
</html>";
    }

    private static string WaitForCode(TcpListener listener, string state, CancellationToken cancel)
    {
        var deadline = DateTime.UtcNow.AddMinutes(5);
        while (true)
        {
            cancel.ThrowIfCancellationRequested();
            if (DateTime.UtcNow > deadline) throw new SyncException("時間内にログインが完了しませんでした。");
            if (!listener.Pending()) { Thread.Sleep(100); continue; }
            using (var connection = listener.AcceptTcpClient())
            {
                // Browsers may open spare connections that never send anything.
                connection.ReceiveTimeout = connection.SendTimeout = 2000;
                try
                {
                    var stream = connection.GetStream();
                    var request = new StringBuilder();
                    var buffer = new byte[4096];
                    while (request.Length < 32768 && request.ToString().IndexOf("\r\n\r\n", StringComparison.Ordinal) < 0)
                    {
                        int count = stream.Read(buffer, 0, buffer.Length);
                        if (count == 0) break;
                        request.Append(Encoding.ASCII.GetString(buffer, 0, count));
                    }
                    var line = request.ToString().Split('\r')[0].Split(' ');
                    var query = new Dictionary<string, string>();
                    int mark = line.Length > 1 ? line[1].IndexOf('?') : -1;
                    if (mark >= 0)
                        foreach (var pair in line[1].Substring(mark + 1).Split('&'))
                        {
                            var split = pair.Split(new[] { '=' }, 2);
                            if (split.Length == 2) query[split[0]] = Uri.UnescapeDataString(split[1].Replace('+', ' '));
                        }
                    string value;
                    bool ours = line[0] == "GET" && query.TryGetValue("state", out value) && value == state;
                    bool allowed = ours && query.ContainsKey("code");
                    var body = Encoding.UTF8.GetBytes(ours ? LoginPage(allowed) : "<!doctype html><meta charset=utf-8><title>Dayledge</title>");
                    var head = Encoding.ASCII.GetBytes("HTTP/1.1 " + (ours ? "200 OK" : "404 Not Found") +
                        "\r\nContent-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer" +
                        "\r\nContent-Security-Policy: default-src 'none'; style-src 'unsafe-inline'\r\nConnection: close\r\nContent-Length: " + body.Length + "\r\n\r\n");
                    try { stream.Write(head, 0, head.Length); stream.Write(body, 0, body.Length); }
                    catch (IOException) { }
                    if (allowed) return query["code"];
                    if (ours) throw new SyncException("Google との連携がキャンセルされました。");
                }
                catch (IOException) { }
            }
        }
    }

    private void SetAccess(TokenReply reply)
    {
        accessToken = reply.AccessToken;
        expires = DateTime.UtcNow.AddSeconds(reply.ExpiresIn - 60);
    }

    private static TokenReply Token(byte[] form)
    {
        try
        {
            var reply = Json.Read<TokenReply>(Send("POST", TokenUrl, "application/x-www-form-urlencoded", form, null));
            if (reply == null || string.IsNullOrEmpty(reply.AccessToken)) throw new SyncException("Google から正しい応答がありませんでした。");
            return reply;
        }
        catch (WebException error)
        {
            string code = null;
            if (error.Response != null)
            {
                try
                {
                    using (var stream = error.Response.GetResponseStream())
                    using (var copy = new MemoryStream())
                    {
                        stream.CopyTo(copy);
                        code = Json.Read<TokenError>(copy.ToArray()).Error;
                    }
                }
                catch (SerializationException) { }
                catch (IOException) { }
            }
            if (code == "invalid_grant") throw new SyncException("Google のログイン期限が切れました。もう一度連携してください。", true);
            if (code == "invalid_client" || code == "unauthorized_client")
                throw new SyncException("Google 連携の設定（google-client.json）が正しくありません。");
            throw;
        }
    }

    private static byte[] Send(string method, string url, string type, byte[] body, string bearer)
    {
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.Method = method;
        request.Timeout = request.ReadWriteTimeout = 30000;
        request.ServicePoint.Expect100Continue = false;
        if (bearer != null) request.Headers["Authorization"] = "Bearer " + bearer;
        if (body != null)
        {
            request.ContentType = type;
            request.ContentLength = body.Length;
            using (var stream = request.GetRequestStream()) stream.Write(body, 0, body.Length);
        }
        using (var response = request.GetResponse())
        using (var stream = response.GetResponseStream())
        using (var copy = new MemoryStream())
        {
            stream.CopyTo(copy);
            return copy.ToArray();
        }
    }

    private byte[] Call(string method, string path, string type, byte[] body)
    {
        for (int attempt = 0; ; attempt++)
        {
            if (accessToken == null || DateTime.UtcNow >= expires)
                SetAccess(Token(Form("client_id", client.Id, "client_secret", client.Secret,
                    "refresh_token", refreshToken, "grant_type", "refresh_token")));
            try { return Send(method, ApiUrl + path, type, body, accessToken); }
            catch (WebException error)
            {
                var response = error.Response as HttpWebResponse;
                if (response == null || response.StatusCode != HttpStatusCode.Unauthorized || attempt > 0) throw;
                response.Close();
                accessToken = null;
            }
        }
    }

    private static string Name(string device) { return Prefix + device + ".json"; }

    /// <summary>Reads the records of all computers.</summary>
    public List<SyncRecord> Download()
    {
        var files = List();
        var records = new List<SyncRecord>();
        foreach (var file in files) records.AddRange(Read(file).Records);
        foreach (var id in cache.Keys.Except(files.Select(file => file.Id)).ToList()) cache.Remove(id);
        return records;
    }

    private List<DriveFile> List()
    {
        var files = new List<DriveFile>();
        string page = null;
        do
        {
            var reply = Json.Read<DriveList>(Call("GET",
                "/drive/v3/files?spaces=appDataFolder&pageSize=100&fields=nextPageToken,files(id,name,md5Checksum)" +
                (page == null ? "" : "&pageToken=" + Uri.EscapeDataString(page)), null, null));
            if (reply == null || reply.Files == null) throw new SyncException("Google から正しい応答がありませんでした。");
            files.AddRange(reply.Files.Where(file => file.Name != null && file.Name.StartsWith(Prefix, StringComparison.Ordinal)));
            page = reply.Next;
        } while (!string.IsNullOrEmpty(page));
        return files;
    }

    private SyncFile Read(DriveFile file)
    {
        KeyValuePair<string, SyncFile> known;
        if (file.Hash != null && cache.TryGetValue(file.Id, out known) && known.Key == file.Hash) return known.Value;
        var bytes = Call("GET", "/drive/v3/files/" + Uri.EscapeDataString(file.Id) + "?alt=media", null, null);
        SyncFile data;
        try { data = Json.Read<SyncFile>(bytes); }
        catch (SerializationException) { data = null; }
        if (data != null && data.Version > 1)
            throw new SyncException("別の PC で新しいバージョンの Dayledge が使われています。この PC の Dayledge も更新してください。");
        if (data == null || data.Version != 1 || !SyncMerge.Valid(data.Records))
            throw new SyncException("Google に保存されたデータを読み取れませんでした。データ保護のため、同期を中止しました。");
        if (file.Hash != null) cache[file.Id] = new KeyValuePair<string, SyncFile>(file.Hash, data);
        return data;
    }

    public void Upload(string device, byte[] data)
    {
        string hash;
        using (var md5 = MD5.Create()) hash = BitConverter.ToString(md5.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        var own = List().FirstOrDefault(file => file.Name == Name(device));
        if (own != null)
        {
            if (own.Hash == hash) return;
            Call("PATCH", "/upload/drive/v3/files/" + Uri.EscapeDataString(own.Id) + "?uploadType=media", "application/json", data);
            return;
        }
        string boundary = "dayledge" + Guid.NewGuid().ToString("N");
        var body = new List<byte>(Encoding.UTF8.GetBytes("--" + boundary +
            "\r\nContent-Type: application/json; charset=UTF-8\r\n\r\n{\"name\":\"" + Name(device) +
            "\",\"parents\":[\"appDataFolder\"]}\r\n--" + boundary + "\r\nContent-Type: application/json\r\n\r\n"));
        body.AddRange(data);
        body.AddRange(Encoding.UTF8.GetBytes("\r\n--" + boundary + "--\r\n"));
        Call("POST", "/upload/drive/v3/files?uploadType=multipart", "multipart/related; boundary=" + boundary, body.ToArray());
    }

    public static string Explain(Exception error)
    {
        if (error is SyncException) return error.Message;
        var web = error as WebException;
        if (web == null) return "同期できませんでした。" + error.Message;
        var response = web.Response as HttpWebResponse;
        if (response == null) return "Google に接続できません。インターネット接続を確認してください。";
        int status = (int)response.StatusCode;
        if (status == 403) return "Google に保存を拒否されました（403）。Drive API の設定や空き容量を確認してください。";
        return "Google でエラーが発生しました（" + status + "）。";
    }
}
