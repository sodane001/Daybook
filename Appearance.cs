using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

/// <summary>One of the ten colours (2.4.0), for the theme and for each event or To Do.</summary>
internal sealed class Hue
{
    public readonly string Key, Name;
    /// <summary>Strong enough for white text in light mode, and light enough for dark text in dark mode.</summary>
    public readonly Color Light, Dark;

    public Hue(string key, string name, string light, string dark)
    {
        Key = key;
        Name = name;
        Light = (Color)ColorConverter.ConvertFromString(light);
        Dark = (Color)ColorConverter.ConvertFromString(dark);
    }
}

internal static class Palette
{
    public const string DefaultKey = "blue";

    // In rainbow order. The blue is the logo blue used since 2.3.2, so nothing changes until another colour is chosen.
    // Each colour is shown pale (blended into the background) behind events and as the light tint of the theme.
    public static readonly Hue[] Hues =
    {
        new Hue("red", "赤", "#B42335", "#FFADB5"),
        new Hue("orange", "オレンジ", "#A94A0B", "#FFBE8F"),
        new Hue("yellow", "黄", "#866200", "#F2D46B"),
        new Hue("lime", "黄緑", "#4C7612", "#C2E58C"),
        new Hue("green", "緑", "#1C7742", "#8FDDAE"),
        new Hue("teal", "水色", "#0B6E80", "#8ED8E8"),
        new Hue("blue", "青", "#1C53B9", "#9DC1FB"),
        new Hue("purple", "紫", "#6B3FB5", "#CDB4FF"),
        new Hue("pink", "ピンク", "#AE2D6C", "#FFB0D5"),
        new Hue("brown", "茶", "#7A5230", "#DDBE9C")
    };

    /// <summary>The colour of the key, or null for none or a key this version does not know.</summary>
    public static Hue Find(string key)
    {
        return key == null ? null : Hues.FirstOrDefault(hue => hue.Key == key);
    }

    public static Hue Theme(string key)
    {
        return Find(key) ?? Find(DefaultKey);
    }
}

/// <summary>An icon for an event or To Do (2.4.0), chosen from the title by its words, or by hand.</summary>
internal sealed class EntryIcon
{
    public readonly string Key, Glyph, Name;
    public readonly string[] Words;

    public EntryIcon(string key, string glyph, string name, params string[] words)
    {
        Key = key;
        Glyph = glyph;
        Name = name;
        Words = words;
    }
}

internal static class EntryIcons
{
    /// <summary>Saved in <see cref="Entry.Icon"/> when the user chose no icon.</summary>
    public const string NoneKey = "none";

    // Glyphs of Segoe MDL2 Assets, which every Windows 10 and 11 has. The words are compared after
    // NFKC, lower case and katakana as hiragana, so 「ゲーム」「げーむ」「ｹﾞｰﾑ」 all match.
    public static readonly EntryIcon[] All =
    {
        new EntryIcon("study", "\uE7BE", "勉強", "勉強", "宿題", "課題", "予習", "復習", "自習", "学習", "テスト", "試験", "模試", "受験", "塾", "授業",
            "講義", "ゼミ", "学校", "大学", "高校", "中学", "小学校", "補習", "単語", "暗記", "問題集", "参考書", "過去問", "演習",
            "国語", "理科", "社会科", "物理", "化学", "生物", "歴史", "地理", "古文", "漢文", "漢字", "研究", "study", "homework", "exam", "lesson", "school"),
        new EntryIcon("reading", "\uE736", "読書", "読書", "本を読", "読む", "小説", "漫画", "マンガ", "雑誌", "絵本", "新聞", "文庫", "read", "book", "kindle"),
        new EntryIcon("pc", "\uE7F8", "パソコン", "パソコン", "pc", "pc作業", "パソコン作業", "ノートパソコン", "エクセル", "excel", "ワード", "word", "パワポ",
            "powerpoint", "スライド", "資料作成", "タイピング", "インターネット", "ネット", "調べ物", "windows", "mac", "バックアップ", "データ整理", "pc整理"),
        new EntryIcon("code", "\uE756", "プログラミング", "プログラミング", "プログラム", "コード", "コーディング", "開発", "実装", "アプリ",
            "ソフト", "github", "git", "python", "java", "javascript", "c#", "unity", "html", "css", "リリース",
            "ビルド", "dayledge", "code", "coding"),
        new EntryIcon("bug", "\uEBE8", "バグ・不具合", "バグ", "デバッグ", "不具合", "エラー", "バグ修正", "動作確認", "bug", "debug"),
        new EntryIcon("game", "\uE7FC", "ゲーム", "ゲーム", "game", "ゲーセン", "switch", "スイッチ", "ps5", "ps4", "プレステ", "steam", "マイクラ", "minecraft",
            "ポケモン", "スプラ", "フォートナイト", "apex", "valorant", "ガチャ", "周回", "ランクマ", "対戦", "eスポーツ", "ボードゲーム", "ボドゲ", "麻雀",
            "将棋", "囲碁", "チェス", "トランプ"),
        new EntryIcon("music", "\uE8D6", "音楽・楽器", "音楽", "曲", "music", "ピアノ", "ギター", "ベース", "ドラム", "バイオリン", "歌", "カラオケ", "ライブ",
            "コンサート", "合唱", "吹奏楽", "軽音", "バンド", "作曲", "楽器", "発表会", "ボカロ", "dtm"),
        new EntryIcon("listen", "\uE7F6", "聴く", "聴く", "聞く", "イヤホン", "ヘッドホン", "ポッドキャスト", "ラジオ", "bgm", "作業用bgm", "asmr", "spotify",
            "音声", "オーディオブック", "podcast"),
        new EntryIcon("video", "\uE8B2", "動画・映画", "動画", "映画", "youtube", "ユーチューブ", "netflix", "ネトフリ", "アニメ", "ドラマ", "テレビ", "tv",
            "編集", "動画編集", "録画", "鑑賞", "視聴", "プライムビデオ", "映画館"),
        new EntryIcon("broadcast", "\uE93E", "配信・放送", "配信", "ライブ配信", "生配信", "生放送", "放送", "実況", "ゲーム実況", "配信準備", "stream",
            "ツイキャス", "twitch"),
        new EntryIcon("sports", "\uE726", "運動", "運動", "ジム", "筋トレ", "トレーニング", "ランニング", "ジョギング", "マラソン", "部活", "サッカー", "野球",
            "テニス", "バスケ", "バレー", "バドミントン", "卓球", "水泳", "プール", "ヨガ", "ストレッチ", "ダンス", "体育", "スポーツ", "自転車",
            "サイクリング", "登山", "ゴルフ", "スキー", "スノボ", "柔道", "剣道", "空手", "試合", "gym", "workout", "run"),
        new EntryIcon("walk", "\uE805", "散歩", "散歩", "ウォーキング", "歩く", "ハイキング", "walk"),
        new EntryIcon("focus", "\uECAD", "集中・がんばる", "集中", "作業時間", "ポモドーロ", "追い込み", "頑張る", "がんばる", "気合", "本気", "集中タイム", "focus"),
        new EntryIcon("meal", "\uED56", "食事", "食事", "ご飯", "ごはん", "朝食", "昼食", "夕食", "夕飯", "晩ご飯", "晩ごはん", "朝ご飯", "朝ごはん", "昼ご飯",
            "昼ごはん", "ランチ", "ディナー", "飯", "レストラン", "外食", "飲み会", "居酒屋", "焼肉", "ラーメン", "寿司", "弁当", "料理", "自炊",
            "夜ご飯", "夜ごはん", "lunch", "dinner", "breakfast"),
        new EntryIcon("cafe", "\uEC32", "カフェ・おやつ", "カフェ", "喫茶", "喫茶店", "お茶", "コーヒー", "珈琲", "スタバ", "おやつ", "ティー", "紅茶",
            "スイーツ", "ケーキ", "モーニング", "cafe", "coffee", "tea"),
        new EntryIcon("shopping", "\uE7BF", "買い物", "買い物", "買い出し", "購入", "買う", "ショッピング", "スーパー", "コンビニ", "ドラッグストア", "通販",
            "amazon", "アマゾン", "楽天", "注文", "ホームセンター", "百均", "100均", "shopping"),
        new EntryIcon("sale", "\uE8EC", "セール・売る", "セール", "特売", "割引", "クーポン", "ポイント", "福袋", "フリマ", "メルカリ", "出品", "売る",
            "値下げ", "ブラックフライデー", "sale"),
        new EntryIcon("delivery", "\uE7B8", "荷物・配達", "荷物", "宅配", "配達", "再配達", "受け取り", "発送", "置き配", "梱包", "ゆうパック", "ヤマト",
            "佐川", "引き取り", "返品", "届く"),
        new EntryIcon("work", "\uE821", "仕事", "仕事", "出勤", "勤務", "会社", "出社", "業務", "残業", "バイト", "アルバイト", "パート", "シフト", "面接",
            "就活", "転職", "インターン", "営業", "商談", "納品", "決算", "請求", "work", "job"),
        new EntryIcon("meeting", "\uE716", "会議・人と会う", "会議", "ミーティング", "mtg", "meeting", "打ち合わせ", "打合せ", "面談", "定例", "朝礼",
            "1on1", "zoom", "teams", "オンライン会議", "説明会", "懇談会", "保護者会", "集まり", "委員会", "会う"),
        new EntryIcon("phone", "\uE717", "電話", "電話", "通話", "call", "コール", "折り返し"),
        new EntryIcon("chat", "\uE8BD", "連絡・チャット", "連絡", "チャット", "line", "ライン", "slack", "discord", "dm", "返事"),
        new EntryIcon("mail", "\uE715", "メール・手紙", "メール", "mail", "手紙", "返信", "郵便", "年賀状", "投函", "はがき", "ハガキ"),
        new EntryIcon("megaphone", "\uEC24", "告知・SNS", "告知", "宣伝", "広報", "募集", "発信", "投稿", "sns", "ツイート", "インスタ", "tiktok", "選挙",
            "演説", "お知らせ作成"),
        new EntryIcon("document", "\uE8A5", "書類・手続き", "書類", "レポート", "作文", "論文", "卒論", "原稿", "執筆", "日記", "記事", "ブログ", "申請", "手続き",
            "届け出", "契約", "確定申告", "申込", "申し込み", "履歴書", "エントリーシート", "提出", "印刷"),
        new EntryIcon("checklist", "\uE9D5", "やること・準備", "やること", "todo", "タスク", "リスト", "チェックリスト", "準備", "持ち物", "支度", "荷造り",
            "段取り", "整頓"),
        new EntryIcon("travel", "\uE709", "旅行", "旅行", "旅", "出張", "飛行機", "フライト", "空港", "帰省", "観光", "ホテル", "温泉", "海外", "修学旅行",
            "遠足", "trip", "travel"),
        new EntryIcon("car", "\uE804", "車", "車", "運転", "ドライブ", "送迎", "お迎え", "タクシー", "車検", "洗車", "ガソリン", "教習所", "drive"),
        new EntryIcon("train", "\uE7C0", "電車・通勤", "電車", "通勤", "通学", "駅", "新幹線", "乗り換え", "移動", "地下鉄", "train"),
        new EntryIcon("bus", "\uE806", "バス", "バス", "高速バス", "夜行バス", "送迎バス", "スクールバス", "バス停", "bus"),
        new EntryIcon("outing", "\uE707", "お出かけ", "お出かけ", "おでかけ", "外出", "出かける", "遊ぶ", "公園", "動物園", "水族館", "遊園地",
            "博物館", "美術館", "祭り", "花火", "待ち合わせ", "ピクニック", "キャンプ", "海"),
        new EntryIcon("fun", "\uE76E", "楽しみ・息抜き", "楽しみ", "楽しい", "遊び", "息抜き", "気分転換", "お笑い", "漫才", "コント", "バラエティ", "ゆっくり",
            "ごろごろ", "fun"),
        new EntryIcon("party", "\uED55", "お祝い・パーティー", "誕生日", "誕生会", "パーティー", "記念日", "お祝い", "結婚式", "同窓会", "女子会", "歓迎会",
            "送別会", "打ち上げ", "オフ会", "クリスマス", "正月", "party", "birthday"),
        new EntryIcon("friends", "\uEBDA", "友達・家族", "友達", "友人", "家族", "親", "おばあちゃん", "おじいちゃん",
            "親戚", "みんな", "friend", "family"),
        new EntryIcon("pet", "\uF1AD", "ペット", "ペット", "犬", "猫", "ねこ", "いぬ", "わんこ", "にゃんこ", "動物病院", "トリミング", "エサ", "餌", "えさやり",
            "猫砂", "pet", "dog", "cat"),
        new EntryIcon("plant", "\uEC0A", "植物・庭", "水やり", "植物", "花", "ガーデニング", "家庭菜園", "観葉植物", "草むしり", "庭", "畑", "植える", "種まき",
            "芝刈り", "盆栽", "plant", "garden"),
        new EntryIcon("health", "\uE95E", "病院・健康", "病院", "通院", "診察", "歯医者", "歯科", "眼科", "皮膚科", "内科", "健康診断", "健診", "検診", "薬",
            "予防接種", "ワクチン", "整体", "マッサージ", "リハビリ", "治療", "体調", "検査", "クリニック", "薬局", "健康"),
        new EntryIcon("fever", "\uE9CA", "体温・風邪", "発熱", "微熱", "熱が", "熱っぽい", "風邪", "体温", "検温", "インフル", "インフルエンザ", "コロナ",
            "体調不良", "寝込む"),
        new EntryIcon("beauty", "\uE734", "美容", "美容院", "美容室", "床屋", "ヘアカット", "散髪", "カット", "ネイル", "エステ", "美容", "スキンケア", "メイク"),
        new EntryIcon("home", "\uE80F", "家事", "家事", "掃除", "洗濯", "片付け", "片づけ", "整理", "皿洗い", "ゴミ", "ごみ", "ゴミ出し", "布団", "模様替え",
            "引っ越し", "帰宅", "実家", "留守番", "掃除機", "home"),
        new EntryIcon("wake", "\uED39", "起きる", "起きる", "起床", "目覚まし", "早起き", "寝起き", "朝起き", "朝活", "wake", "起きた"),
        new EntryIcon("sleep", "\uE708", "寝る・休む", "睡眠", "寝る", "就寝", "昼寝", "仮眠", "休憩", "休み", "休息", "休日", "休暇", "リラックス",
            "お風呂", "風呂", "入浴", "シャワー", "おやすみ", "sleep", "break"),
        new EntryIcon("weather", "\uE753", "天気", "天気", "天気予報", "雨", "雪", "台風", "傘", "晴れ", "梅雨", "雪かき", "weather"),
        new EntryIcon("money", "\uE8C7", "お金・支払い", "支払い", "支払", "振込", "振り込み", "お金", "家計簿", "給料", "給与", "引き落とし", "税金",
            "保険", "家賃", "請求書", "投資", "口座", "予算", "精算", "経費", "pay"),
        new EntryIcon("chart", "\uE9D2", "分析・記録", "分析", "集計", "データ", "グラフ", "統計", "売上", "成績", "記録", "ダッシュボード", "kpi", "体重",
            "レビュー"),
        new EntryIcon("art", "\uE790", "絵・創作", "絵", "イラスト", "お絵描き", "お絵かき", "デザイン", "工作", "手芸", "裁縫", "編み物", "書道", "習字", "美術",
            "図工", "創作", "ハンドメイド", "3d", "blender", "figma", "photoshop", "色塗り", "スケッチ", "art"),
        new EntryIcon("photo", "\uE722", "写真", "写真", "撮影", "カメラ", "証明写真", "プリクラ", "現像", "photo"),
        new EntryIcon("language", "\uF2B7", "語学", "英語", "英会話", "英検", "toeic", "toefl", "中国語", "韓国語", "フランス語", "ドイツ語", "スペイン語", "語学",
            "留学", "外国語", "翻訳", "duolingo", "english"),
        new EntryIcon("math", "\uE8EF", "計算・数学", "数学", "算数", "計算", "簿記", "会計", "math"),
        new EntryIcon("repair", "\uE90F", "修理・設定", "修理", "点検", "メンテナンス", "設定", "修正", "工事", "修繕", "組み立て", "diy", "整備", "交換",
            "インストール", "セットアップ", "アップデート"),
        new EntryIcon("speech", "\uE720", "発表・録音", "発表", "プレゼン", "スピーチ", "講演", "録音", "朗読", "司会"),
        new EntryIcon("goal", "\uE7C1", "目標・締め切り", "目標", "計画", "大会", "本番", "期限", "締め切り", "締切", "〆切", "デッドライン", "ゴール",
            "達成", "習慣", "deadline"),
        new EntryIcon("favorite", "\uEB51", "推し・好きなこと", "推し", "推し活", "握手会", "ファンミ", "グッズ", "応援", "ボランティア", "趣味"),
        new EntryIcon("idea", "\uEA80", "アイデア・考える", "アイデア", "アイディア", "考える", "企画", "ブレスト", "思考", "構想", "idea"),
        new EntryIcon("puzzle", "\uEA86", "パズル・謎解き", "パズル", "クイズ", "謎解き", "脱出ゲーム", "ルービック"),
        new EntryIcon("website", "\uEB41", "サイト・ネット", "web", "サイト", "ホームページ", "ブラウザ", "検索", "ネットサーフィン", "ウェブ", "url", "website"),
        new EntryIcon("cloud", "\uEBC3", "クラウド・同期", "クラウド", "同期", "googleドライブ", "onedrive", "dropbox", "アップロード", "cloud"),
        new EntryIcon("network", "\uE957", "ネット回線・wi-fi", "wifi", "wi-fi", "ルーター", "回線", "通信", "プロバイダ", "光回線"),
        new EntryIcon("hardware", "\uE950", "パーツ・電子工作", "自作pc", "電子工作", "基板", "arduino", "raspberry", "ラズパイ", "パーツ", "はんだ", "cpu", "gpu"),
        new EntryIcon("lock", "\uE72E", "パスワード・防犯", "パスワード", "セキュリティ", "鍵", "戸締まり", "戸締り", "ロック", "暗証番号", "二段階認証"),
        new EntryIcon("safety", "\uE83D", "防災・安全", "防災", "避難訓練", "避難", "防犯", "安全", "ウイルス対策", "非常食", "地震"),
        new EntryIcon("urgent", "\uE945", "急ぎ", "急ぎ", "至急", "緊急", "大至急", "速攻", "急用", "urgent", "asap"),
        new EntryIcon("reservation", "\uEC92", "予約", "予約", "アポ", "アポイント", "予約確認", "予約日", "キャンセル待ち", "抽選"),
        new EntryIcon("stopwatch", "\uE916", "計測・タイム", "ストップウォッチ", "タイム計測", "計測", "記録会", "タイムアタック", "rta", "測定"),
        new EntryIcon("lookback", "\uE81C", "振り返り", "振り返り", "反省", "反省会", "思い出", "週次レビュー", "月次レビュー"),
        new EntryIcon("look", "\uE7B3", "見学・下見", "見学", "下見", "内見", "内覧", "観察", "視察", "見守り", "オープンキャンパス"),
        new EntryIcon("consult", "\uED15", "相談・質問", "相談", "カウンセリング", "質問", "問い合わせ", "窓口", "サポート", "質問会"),
        new EntryIcon("talk", "\uE8F2", "おしゃべり", "雑談", "おしゃべり", "話し合い", "会話", "世間話", "通話会", "飲みながら話す"),
        new EntryIcon("survey", "\uEADF", "アンケート・調査", "アンケート", "調査", "投票", "リサーチ", "フォーム", "回答"),
        new EntryIcon("thanks", "\uE8E1", "お礼・感謝", "お礼", "感謝", "ありがとう", "いいね", "ほめる", "褒める", "お返し"),
        new EntryIcon("love", "\uEB52", "デート・恋人", "デート", "恋人", "彼女", "彼氏", "告白", "好きな人", "バレンタイン", "ホワイトデー", "記念日デート"),
        new EntryIcon("kids", "\uED53", "子ども・育児", "子ども", "子供", "赤ちゃん", "育児", "保育園", "幼稚園", "寝かしつけ", "授乳", "おむつ", "子育て"),
        new EntryIcon("fashion", "\uE719", "服・ファッション", "服", "洋服", "ファッション", "ユニクロ", "試着", "コーデ", "古着", "靴", "衣替え"),
        new EntryIcon("library", "\uE8F1", "図書館・本屋", "図書館", "本屋", "書店", "本棚", "古本", "返却", "貸出"),
        new EntryIcon("bank", "\uE825", "銀行・役所", "銀行", "atm", "郵便局", "役所", "市役所", "区役所", "窓口手続き", "住民票", "マイナンバー"),
        new EntryIcon("certificate", "\uEB95", "資格・合格", "資格", "検定", "免許", "合格", "合格発表", "表彰", "賞状", "卒業", "修了"),
        new EntryIcon("measure", "\uEB3C", "設計・製図", "設計", "製図", "図面", "採寸", "寸法", "cad", "間取り"),
        new EntryIcon("inventory", "\uEE6F", "在庫・検品", "在庫", "棚卸し", "棚卸", "検品", "バーコード", "入荷", "出荷"),
        new EntryIcon("filming", "\uE714", "撮影・ビデオ通話", "動画撮影", "撮影会", "vlog", "ビデオ通話", "ビデオカメラ", "facetime", "収録"),        new EntryIcon("bell", "\uEA8F", "通知・アラーム", "アラーム", "通知", "お知らせ", "ベル", "呼び出し", "チャイム", "当番"),
        new EntryIcon("clock", "\uE823", "時間・リマインド", "リマインド", "タイマー", "時間", "待つ"),
        new EntryIcon("check", "\uE73A", "確認・チェック", "確認", "チェック", "見直し", "check"),
        new EntryIcon("calendar", "\uE787", "予定", "予定")
    };

    public static EntryIcon Find(string key)
    {
        return key == null ? null : All.FirstOrDefault(icon => icon.Key == key);
    }

    private static readonly Dictionary<EntryIcon, string[]> normalized =
        All.ToDictionary(icon => icon, icon => icon.Words.Select(Normalize).ToArray());

    /// <summary>NFKC, lower case and katakana as hiragana, so the same word in any of those forms matches.</summary>
    internal static string Normalize(string text)
    {
        var chars = (text ?? "").Normalize(NormalizationForm.FormKC).ToLowerInvariant().ToCharArray();
        for (int index = 0; index < chars.Length; index++)
            if (chars[index] >= 'ァ' && chars[index] <= 'ヶ') chars[index] = (char)(chars[index] - 0x60);
        return new string(chars);
    }

    private static bool IsAsciiWord(char value) { return value < 128 && char.IsLetterOrDigit(value); }

    /// <summary>True when the word is in the text; a word in Latin letters must stand on its own ("pc", not "pcb").</summary>
    private static bool Contains(string text, string word)
    {
        if (word.Length == 0) return false;
        bool latin = word.All(c => c < 128);
        for (int at = text.IndexOf(word, StringComparison.Ordinal); at >= 0; at = text.IndexOf(word, at + 1, StringComparison.Ordinal))
        {
            if (!latin) return true;
            bool before = at > 0 && IsAsciiWord(text[at - 1]) && IsAsciiWord(word[0]);
            bool after = at + word.Length < text.Length && IsAsciiWord(text[at + word.Length]) && IsAsciiWord(word[word.Length - 1]);
            if (!before && !after) return true;
        }
        return false;
    }

    /// <summary>The icon whose longest word is in the title; on a tie, the one earlier in the list. Null when none matches.</summary>
    public static EntryIcon Auto(string title)
    {
        string text = Normalize(title);
        EntryIcon best = null;
        int length = 0;
        foreach (var icon in All)
            foreach (var word in normalized[icon])
                if (word.Length > length && Contains(text, word))
                {
                    best = icon;
                    length = word.Length;
                }
        return best;
    }

    /// <summary>The icon shown for the entry: the one chosen, or the one its title suggests; null for none.</summary>
    public static EntryIcon For(Entry entry)
    {
        if (entry == null || entry.Icon == NoneKey) return null;
        return Find(entry.Icon) ?? Auto(entry.Title);
    }
}

internal sealed partial class Dayledge
{
    /// <summary>The glyph shown for an entry: its icon, else the calendar for an event, else null.</summary>
    private static string EntryGlyph(Entry entry)
    {
        var icon = EntryIcons.For(entry);
        if (icon != null) return icon.Glyph;
        return entry.IsEvent ? "\uE787" : null;
    }

    /// <summary>A rounded square in the entry's pale colour, with its icon in the strong colour.</summary>
    private Border IconBadge(Entry entry, double size, double glyphSize)
    {
        string glyph = EntryGlyph(entry) ?? "\uE73A";
        var badge = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 4.2), Background = theme.EntryTint(entry.Color),
            // The icon fills more of the badge, so it reads at a glance.
            Child = Glyph(glyph, theme.EntryInk(entry.Color), Math.Round(Math.Max(glyphSize, size * 0.56))), VerticalAlignment = VerticalAlignment.Center
        };
        var icon = EntryIcons.For(entry);
        if (icon != null) System.Windows.Automation.AutomationProperties.SetName(badge, "アイコン " + icon.Name);
        return badge;
    }

    private static string ColorName(string key)
    {
        var hue = Palette.Find(key);
        return hue == null ? "テーマの色" : hue.Name;
    }

    /// <summary>A round sample of a colour; null is the theme colour, drawn with a ring.</summary>
    private FrameworkElement Swatch(string key, double size)
    {
        var hue = Palette.Find(key);
        Brush fill = hue == null ? theme.Accent : new SolidColorBrush(theme.Dark ? hue.Dark : hue.Light);
        var dot = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = fill };
        if (hue != null || theme.HighContrast) return dot;
        // The theme colour: a smaller dot inside a ring, so it reads as "follow the theme".
        dot.Width = dot.Height = size * 0.5;
        dot.CornerRadius = new CornerRadius(size / 4);
        return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), BorderBrush = theme.Accent,
            BorderThickness = new Thickness(2), Child = dot };
    }

    /// <summary>A row of colour buttons; the first is "no colour of its own" when <paramref name="withNone"/>.</summary>
    private void ColorChoices(Panel panel, string caption, string selected, bool withNone, Action<string> change, Thickness margin)
    {
        var row = new WrapPanel { Margin = margin };
        var buttons = new Dictionary<string, Button>();
        var keys = (withNone ? new string[] { null } : new string[0]).Concat(Palette.Hues.Select(hue => hue.Key)).ToList();
        Action<string> choose = null;
        Action<string> show = value =>
        {
            foreach (var key in keys)
            {
                var button = buttons[key ?? ""];
                bool active = key == value;
                button.BorderBrush = active ? theme.Ink : Brushes.Transparent;
                button.Background = active ? theme.Hover : Brushes.Transparent;
                System.Windows.Automation.AutomationProperties.SetName(button, caption + " " + (key == null ? "テーマの色" : ColorName(key))
                    + (active ? "（選択中）" : ""));
            }
        };
        choose = value => { show(value); change(value); };
        foreach (var key in keys)
        {
            string value = key;
            var button = Button(Swatch(key, 20), () => choose(value));
            button.Padding = new Thickness(4);
            button.MinHeight = 0;
            button.Margin = new Thickness(0, 0, 3, 4);
            button.ToolTip = key == null ? "テーマの色（色をつけない）" : ColorName(key);
            buttons[key ?? ""] = button;
            row.Children.Add(button);
        }
        panel.Children.Add(row);
        show(selected);
    }

    /// <summary>
    /// The icon field of the editor. The icon follows the title until one is chosen by hand.
    /// The returned action shows the icon the current title suggests.
    /// </summary>
    private Action IconPickerField(Panel panel, Func<string> title, string selected, Action<string> change, Func<string> color)
    {
        const string caption = "アイコン";
        AddFieldLabel(panel, caption);
        var options = new StackPanel { Width = 372, Margin = new Thickness(12) };
        var popup = new Popup();
        string chosen = selected;
        var anchor = Button(null, () => popup.IsOpen = true, card: true);
        anchor.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        anchor.Margin = new Thickness(0, 0, 0, 9);
        Action show = () =>
        {
            var auto = EntryIcons.Auto(title());
            var icon = chosen == EntryIcons.NoneKey ? null : EntryIcons.Find(chosen) ?? auto;
            string text = chosen == EntryIcons.NoneKey ? "なし"
                : EntryIcons.Find(chosen) != null ? icon.Name
                : auto != null ? "自動：" + auto.Name : "自動（タイトルに合うアイコンはまだありません）";
            var row = new DockPanel();
            var badge = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 9, 0),
                Background = theme.EntryTint(color()), Child = Glyph(icon == null ? "" : icon.Glyph, theme.EntryInk(color()), 14) };
            row.Children.Add(badge);
            var arrow = Glyph("\uE70D", theme.Muted, 11);
            DockPanel.SetDock(arrow, Dock.Right);
            row.Children.Add(arrow);
            row.Children.Add(Label(text, 14, theme.Ink));
            anchor.Content = row;
            System.Windows.Automation.AutomationProperties.SetName(anchor, caption + " " + text);
        };
        Action<string> pick = value =>
        {
            chosen = value;
            change(value);
            show();
            ClosePicker(popup, anchor);
        };
        var top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        var automatic = Button("自動（タイトルから）", () => pick(null), card: true);
        System.Windows.Automation.AutomationProperties.SetName(automatic, "アイコン 自動");
        top.Children.Add(automatic);
        var none = Button("なし", () => pick(EntryIcons.NoneKey), card: true);
        none.Margin = new Thickness(6, 0, 0, 0);
        System.Windows.Automation.AutomationProperties.SetName(none, "アイコン なし");
        top.Children.Add(none);
        options.Children.Add(top);
        // Each icon with its name under it, so what it stands for is clear (2.4.0).
        var grid = new UniformGrid { Columns = 6 };
        foreach (var icon in EntryIcons.All)
        {
            string key = icon.Key;
            var cell = new StackPanel();
            var mark = Glyph(icon.Glyph, theme.Ink, 20);
            mark.HorizontalAlignment = HorizontalAlignment.Center;
            cell.Children.Add(mark);
            var name = Label(icon.Name.Split('・')[0], 10, theme.Muted);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.Margin = new Thickness(0, 3, 0, 0);
            cell.Children.Add(name);
            var button = Button(cell, () => pick(key), selected: key == selected);
            button.Padding = new Thickness(1, 7, 1, 5);
            button.Margin = new Thickness(1);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.ToolTip = icon.Name;
            System.Windows.Automation.AutomationProperties.SetName(button, "アイコン " + icon.Name);
            grid.Children.Add(button);
        }
        var gridScroll = new ScrollViewer { Content = grid, MaxHeight = 330, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        gridScroll.Resources.Add(typeof(ScrollBar), scrollbarStyle);
        options.Children.Add(gridScroll);
        var hint = Label("自動にすると、予定の名前に合わせてアイコンが決まります。", 12, theme.Muted);
        hint.TextWrapping = TextWrapping.Wrap;
        hint.Margin = new Thickness(2, 8, 0, 0);
        options.Children.Add(hint);
        panel.Children.Add(anchor);
        ConfigurePicker(panel, popup, anchor, options);
        popup.Opened += (sender, args) => automatic.Focus();
        show();
        return show;
    }

    private Popup dayPeek;

    /// <summary>What a right click on a calendar day shows (2.4.0): that day's events and To Dos, without leaving the calendar.</summary>
    internal Border DayPeekContent(DateTime day)
    {
        var body = new StackPanel { Width = 320, Margin = new Thickness(14, 12, 14, 12) };
        var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var close = Button("×", () => { if (dayPeek != null) dayPeek.IsOpen = false; });
        close.ToolTip = "閉じる";
        System.Windows.Automation.AutomationProperties.SetName(close, "閉じる");
        DockPanel.SetDock(close, Dock.Right);
        heading.Children.Add(close);
        heading.Children.Add(Label(day.ToString("M月d日（ddd）", Ja), 18, WeekendInk(day.DayOfWeek, theme.Ink), FontWeights.SemiBold));
        body.Children.Add(heading);
        var items = DayItems(day)
            .OrderBy(e => !e.IsEvent).ThenBy(e => string.IsNullOrEmpty(e.Time) ? "" : e.Time).ThenBy(e => e.Done).ThenByDescending(e => e.Priority).ToList();
        var rows = new StackPanel();
        foreach (var entry in items)
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var badge = IconBadge(entry, 26, 13);
            badge.Margin = new Thickness(0, 0, 9, 0);
            row.Children.Add(badge);
            var words = new StackPanel();
            var name = Label(entry.Title, 13, entry.Done ? theme.Muted : theme.Ink, FontWeights.SemiBold);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            if (entry.Done) name.TextDecorations = TextDecorations.Strikethrough;
            words.Children.Add(name);
            string count = entry.IsEvent ? TaskCount(entry) : "";
            var owner = entry.IsEvent ? null : EventOf(entry);
            string detail = entry.IsEvent ? TimeRange(entry) + RepeatNote(entry) + (entry.NotInSchedule ? "・カレンダーだけ" : "") + (count.Length > 0 ? "・" + count : "")
                : "To Do・重要度 " + PriorityName(entry.Priority) + (entry.Done ? "・完了" : "") + (owner == null ? "" : "・予定：" + owner.Title);
            words.Children.Add(Label(detail, 11, theme.Muted));
            row.Children.Add(words);
            var open = Button(row, () => { dayPeek.IsOpen = false; Edit(entry, entry.IsEvent, entry.Date); });
            open.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            open.Padding = new Thickness(6, 4, 6, 4);
            open.ToolTip = "編集";
            System.Windows.Automation.AutomationProperties.SetName(open, detail + " " + entry.Title + "、編集");
            rows.Children.Add(open);
        }
        if (items.Count == 0)
        {
            var empty = Label("この日の予定・To Do はありません。", 13, theme.Muted);
            empty.Margin = new Thickness(2, 4, 0, 6);
            rows.Children.Add(empty);
        }
        var scroller = new ScrollViewer { Content = rows, MaxHeight = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        scroller.Resources.Add(typeof(ScrollBar), scrollbarStyle);
        body.Children.Add(scroller);
        body.Children.Add(new Border { Height = 1, Background = theme.Line, Margin = new Thickness(0, 8, 0, 8) });
        var actions = new WrapPanel();
        var add = Button("＋  予定を追加", () => { dayPeek.IsOpen = false; Edit(null, true, day); }, card: true);
        add.Margin = new Thickness(0, 0, 6, 0);
        actions.Children.Add(add);
        var schedule = Button("スケジュールで見る", () => { dayPeek.IsOpen = false; ShowSchedule(day); }, card: true);
        actions.Children.Add(schedule);
        body.Children.Add(actions);
        var frame = Card(body, new Thickness(0));
        frame.BorderBrush = theme.Muted;
        frame.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, FontFamily);
        KeyboardNavigation.SetTabNavigation(frame, KeyboardNavigationMode.Cycle);
        frame.PreviewKeyDown += (sender, args) =>
        {
            if (args.Key != Key.Escape || dayPeek == null) return;
            args.Handled = true;
            dayPeek.IsOpen = false;
        };
        return frame;
    }

    private void OpenDayPeek(Button cell, DateTime day, bool atPointer)
    {
        if (dayPeek != null) dayPeek.IsOpen = false;
        dayPeek = new Popup
        {
            PlacementTarget = cell, Placement = atPointer ? PlacementMode.MousePoint : PlacementMode.Bottom,
            StaysOpen = false, AllowsTransparency = true, Child = DayPeekContent(day)
        };
        dayPeek.Closed += (sender, args) => { if (cell.IsVisible) cell.Focus(); };
        dayPeek.IsOpen = true;
        dayPeek.Child.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }
}
