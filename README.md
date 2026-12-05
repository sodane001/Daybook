# Dayledge

Windows 用の予定・To Do 管理アプリです（2.2.2 までの名前は Daybook）。今日やること、時間ごとのスケジュール、月のカレンダーをひとつの画面で扱えます。

[![Dayledge の紹介動画（1分）](https://img.youtube.com/vi/wpKKxi3RuSs/maxresdefault.jpg)](https://www.youtube.com/watch?v=wpKKxi3RuSs)

▶ [紹介動画（1分）を YouTube で見る](https://www.youtube.com/watch?v=wpKKxi3RuSs)

- 紹介ページ：https://sodane001.pages.dev/daybook-app
- プライバシーポリシー：https://sodane001.pages.dev/daybook-privacy
- 利用規約：https://sodane001.pages.dev/daybook-terms

## ダウンロード

[Releases](https://github.com/sodane001/Dayledge/releases) から `DayledgeSetup-バージョン.msi`（2.2.2 までは `DaybookSetup-バージョン.msi`）をダウンロードして実行します。Daybook から更新すると、To Do・予定・設定はそのまま引き継がれます。管理者権限は不要です（現在のユーザーにインストールします）。

「Pre-release」と表示されている版は開発版です。

## 動作環境

- Windows 11
- .NET Framework 4.5 以降（Windows 11 に付属）

## 主な機能

- 今日：未完了の To Do、今日のスケジュール、期限切れの確認
- スケジュール：1日を時間ごとに表示、起きる・寝る時刻の印
- 予定の繰り返し、予定の中の「やること（To Do）」、色とアイコン、テーマカラー（2.4 から）
- To Do：重要度、期限、絞り込み
- カレンダー：月の予定と To Do の期限
- タスクバーのミニ表示、通知領域のアイコン、Windows の起動時に自動で起動
- Google 連携（任意）：同じ Google アカウントで連携した PC 同士で予定と To Do を共有

各バージョンで何ができるかは、タグごとのソースと Releases のメモで確認できます。

## ビルド

追加のツールは不要です。Windows に付属する .NET Framework 4 の C# コンパイラーを使います。

```powershell
.\Build.ps1             # Dayledge.exe を作る
.\Build-Installer.ps1   # DayledgeSetup.msi を作る
```

自動テストは `テスト\SyncTest.cs` です。アプリのソースと一緒に `/main:SyncTest` でコンパイルし、作業用フォルダのパスを引数にして実行します（実際の保存データには触れません）。

Google 連携を使うには、Google の OAuth クライアント（`google-client.json`）が必要です。このファイルはリポジトリに含めていません。ファイルがなくてもビルドはでき、Google 連携だけが使えない状態になります。

## 作者

そだねー（[sodane001](https://sodane001.pages.dev/)）
