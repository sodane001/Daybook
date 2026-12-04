using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

// The Google page and the sync schedule. Everything here runs on the UI thread except Task.Run bodies.
internal sealed partial class Dayledge
{
    internal const string PrivacyUrl = "https://sodane001.pages.dev/daybook-privacy";
    internal const string TermsUrl = "https://sodane001.pages.dev/daybook-terms";
    internal GoogleClient googleClient = GoogleDrive.LoadClient();
    internal Func<string, bool> confirmGoogle;
    private SyncStore syncStore;
    private GoogleLogin login;
    private GoogleDrive drive;
    private CancellationTokenSource signingIn;
    private Task<bool> syncing;
    private bool syncDirty, closeAllowed;
    private DateTime lastSync = DateTime.MinValue, lastAttempt = DateTime.MinValue;
    private string syncError;
    private DispatcherTimer syncTimer, syncSoon;

    private void StartGoogle()
    {
        syncStore = new SyncStore(store.FolderPath);
        confirmGoogle = text => MessageBox.Show(this, text, "Google 連携", MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        try
        {
            login = syncStore.LoadLogin();
            if (!store.Exists && syncStore.HasState)
            {
                // The data file is gone. Forget what was synced so this is never mistaken for deleting everything.
                var state = syncStore.LoadState();
                state.Records.Clear();
                syncStore.SaveState(state);
            }
        }
        catch (Exception error)
        {
            login = null;
            syncError = "連携の情報を読み込めませんでした。" + error.Message;
        }
        syncTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(2) };
        syncTimer.Tick += (sender, args) => SyncLater();
        syncSoon = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        syncSoon.Tick += (sender, args) => { syncSoon.Stop(); SyncLater(); };
        Loaded += (sender, args) => { syncTimer.Start(); SyncLater(); };
        Activated += (sender, args) => { if (DateTime.UtcNow - lastAttempt > TimeSpan.FromSeconds(30)) SyncLater(); };
        Closing += FinishSync;
        Closed += (sender, args) =>
        {
            syncTimer.Stop();
            syncSoon.Stop();
            if (signingIn != null) signingIn.Cancel();
        };
    }

    private void EntriesChanged()
    {
        syncDirty = true;
        try
        {
            // Stamp the change when it is made, so an old offline change cannot beat a newer one.
            if (syncStore.HasState)
            {
                var state = syncStore.LoadState();
                state.Records = new List<SyncRecord>(SyncMerge.Detect(state.Records, entries).Values);
                syncStore.SaveState(state);
            }
        }
        catch (Exception) { } // The entry itself is saved. The next sync detects and stamps the change.
        syncSoon.Stop();
        syncSoon.Start();
    }

    private async void SyncLater() { await SyncAsync(); }

    private async void FinishSync(object sender, CancelEventArgs args)
    {
        if (closeAllowed || args.Cancel || !syncDirty || !GoogleReady) return;
        args.Cancel = true;
        IsEnabled = false;
        Title = "Dayledge - 同期しています…";
        await Task.WhenAny(SyncAsync(), Task.Delay(10000)); // Unsent changes stay here and go out at the next launch.
        closeAllowed = true;
        Close();
    }

    private bool GoogleReady { get { return googleClient != null && login != null && loadError == null; } }

    /// <summary>Runs one sync, or joins the running one and then syncs again if something changed meanwhile.</summary>
    internal async Task<bool> SyncAsync()
    {
        while (syncing != null)
        {
            bool done = await syncing;
            if (!syncDirty || !done) return done;
        }
        if (!GoogleReady) return false;
        syncing = SyncOnce();
        RefreshGooglePage();
        try { return await syncing; }
        finally
        {
            syncing = null;
            RefreshGooglePage();
        }
    }

    private async Task<bool> SyncOnce()
    {
        var current = login;
        lastAttempt = DateTime.UtcNow;
        try
        {
            if (drive == null) drive = new GoogleDrive(googleClient, current.RefreshToken);
            var service = drive;
            var remote = await Task.Run(() => service.Download());
            if (login != current) return false; // Disconnected while waiting.

            var state = syncStore.LoadState();
            if (state.Account != current.AccountId) state = new SyncState { Account = current.AccountId };
            var records = SyncMerge.Detect(state.Records, entries);
            SyncMerge.Merge(records, remote);
            var merged = SyncMerge.Apply(records, entries);
            // Entries first: if the app stops in between, the next sync just finds the same changes again.
            if (merged != null)
            {
                store.Save(merged);
                entries = merged;
            }
            state.Records = new List<SyncRecord>(records.Values);
            syncStore.SaveState(state);
            syncDirty = false;
            if (merged != null)
            {
                Draw();
                if (mini != null && !miniPopup.IsOpen) DrawMini();
            }

            var data = SyncMerge.Pack(records);
            bool uploaded = false;
            try
            {
                await Task.Run(() => service.Upload(state.Device, data));
                uploaded = true;
            }
            finally { if (!uploaded) syncDirty = true; }
            if (login != current) return false;
            lastSync = DateTime.Now;
            syncError = null;
            return true;
        }
        catch (Exception error)
        {
            if (login != current) return false;
            syncError = GoogleDrive.Explain(error);
            var expired = error as SyncException;
            if (expired != null && expired.LoginExpired) Disconnect(syncError);
            return false;
        }
    }

    internal async Task ConnectAsync()
    {
        if (signingIn != null || login != null) return;
        var cancel = signingIn = new CancellationTokenSource();
        syncError = null;
        Draw();
        GoogleLogin found = null;
        var service = new GoogleDrive(googleClient, null);
        try { found = await Task.Run(() => service.SignIn(cancel.Token)); }
        catch (OperationCanceledException) { }
        catch (Exception error) { syncError = GoogleDrive.Explain(error); }
        signingIn = null;
        // Cancelling just as the sign-in completes must not connect.
        if (found != null && !cancel.IsCancellationRequested)
        {
            try
            {
                OpenFromTray(); // The window may be hidden in the notification area.
                var state = syncStore.LoadState();
                string text = (found.Email ?? "選択したアカウント") + " と連携します。\n\nこの PC の予定・To Do（" + entries.Count +
                    "件）を、Google に保存されている Dayledge のデータと一つにまとめます。";
                if (state.Account != null && state.Account != found.AccountId)
                    text += "\n\n※前回とは別のアカウントです。この PC にある前のアカウントの予定・To Do も、新しいアカウントに保存されます。";
                if (confirmGoogle(text + "\n\nよろしいですか？"))
                {
                    syncStore.SaveLogin(found);
                    login = found;
                    drive = service;
                }
            }
            catch (Exception error) { syncError = "連携の情報を保存できませんでした。" + error.Message; }
        }
        Draw();
        if (login != null) await SyncAsync();
    }

    internal void Disconnect(string reason)
    {
        // The grant is shared by all computers of this account, so it is not revoked here.
        try { syncStore.DeleteLogin(); }
        catch (Exception error)
        {
            syncError = "連携を解除できませんでした。" + error.Message;
            RefreshGooglePage();
            return;
        }
        login = null;
        drive = null;
        lastSync = DateTime.MinValue;
        syncError = reason;
        RefreshGooglePage();
    }

    private void RefreshGooglePage() { if (page == 3) Draw(); }

    private void DrawGoogle()
    {
        content.Children.Add(Label("Google 連携", 32, theme.Ink, FontWeights.SemiBold));
        var sub = Label("予定と To Do を、同じ Google アカウントの PC で共有", 14, theme.Muted);
        sub.Margin = new Thickness(0, 5, 0, 23);
        content.Children.Add(sub);

        var body = new StackPanel { Margin = new Thickness(20) };
        content.Children.Add(Card(body, new Thickness(0, 0, 0, 19)));
        string heading, detail;
        if (googleClient == null)
        {
            heading = "準備が必要です";
            detail = "この Dayledge には、Google 連携用の設定（google-client.json）が組み込まれていません。";
        }
        else if (signingIn != null)
        {
            heading = "ブラウザーでログインしてください";
            detail = "開いた Google の画面でアカウントを選び、許可してください。";
        }
        else if (login == null)
        {
            heading = "連携していません";
            detail = "連携すると、別の PC でも同じ予定と To Do を使えます。";
        }
        else
        {
            heading = login.Email ?? "連携中";
            detail = syncing != null ? "同期しています…" : lastSync == DateTime.MinValue ? "まだ同期していません"
                : "最終同期：" + lastSync.ToString("M月d日 HH:mm", Ja);
        }
        body.Children.Add(Label(heading, 18, theme.Ink, FontWeights.SemiBold));
        AddGoogleText(body, detail, theme.Muted);
        if (syncError != null) AddGoogleText(body, syncError, theme.Warning);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        if (signingIn != null)
            buttons.Children.Add(Button("キャンセル", () => { if (signingIn != null) signingIn.Cancel(); }, card: true));
        else if (login == null)
        {
            var connect = Button("Google アカウントと連携", async () => await ConnectAsync(), primary: true);
            connect.IsEnabled = googleClient != null && loadError == null && syncing == null;
            buttons.Children.Add(connect);
        }
        else
        {
            var now = Button("今すぐ同期", SyncLater, primary: true);
            now.IsEnabled = GoogleReady && syncing == null;
            buttons.Children.Add(now);
            var leave = Button("連携を解除", () =>
            {
                if (confirmGoogle("この PC の連携を解除しますか？\n\n予定・To Do は、この PC にも Google にも残ります。")) Disconnect(null);
            }, card: true);
            leave.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(leave);
        }
        body.Children.Add(buttons);

        var about = new StackPanel { Margin = new Thickness(20, 12, 20, 20) };
        content.Children.Add(Card(about, new Thickness(0)));
        AddGoogleText(about, "・保存先は、Google ドライブの Dayledge 専用領域です。", theme.Ink);
        AddGoogleText(about, "・Google カレンダー、Gmail、ドライブのほかのファイルは読み取りません。", theme.Ink);
        AddGoogleText(about, "・変更の数秒後、起動時、2分ごとに自動で同期します。オフラインの間の変更は、接続後に同期します。", theme.Ink);
        AddGoogleText(about, "・同じ項目を複数の PC で変更したときは、新しい変更が残ります。", theme.Ink);

        var links = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
        AddGoogleLink(links, "プライバシーポリシー", PrivacyUrl);
        AddGoogleLink(links, "利用規約", TermsUrl);
        about.Children.Add(links);
    }

    private void AddGoogleLink(Panel panel, string caption, string url)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Label(caption, 13, theme.Accent));
        var icon = Glyph("\uE8A7", theme.Accent, 12);
        icon.Margin = new Thickness(7, 0, 0, 0);
        row.Children.Add(icon);
        var button = Button(row, () =>
        {
            try { GoogleDrive.OpenBrowser(url); }
            catch (Exception error)
            {
                syncError = "ページを開けませんでした。" + url + " をブラウザーで開いてください。" + error.Message;
                RefreshGooglePage();
            }
        }, card: true);
        button.Margin = new Thickness(0, 0, 8, 6);
        button.ToolTip = url;
        System.Windows.Automation.AutomationProperties.SetName(button, caption + "をブラウザーで開く");
        panel.Children.Add(button);
    }

    private static void AddGoogleText(Panel panel, string text, System.Windows.Media.Brush color)
    {
        var label = Label(text, 13, color);
        label.TextWrapping = TextWrapping.Wrap;
        label.Margin = new Thickness(0, 8, 0, 0);
        panel.Children.Add(label);
    }
}
