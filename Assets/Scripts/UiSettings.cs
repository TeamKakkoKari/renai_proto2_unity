using UnityEngine;

// v43: UI調整ツール第1段階。UIの位置・大きさ・文字サイズ・フォントを
// 1つの設定アセット（Assets/Resources/settings/UiSettings.asset）に集約する。
// MainGame は起動時に Resources から読み、無ければこのクラスの初期値
// （＝従来コード内に書かれていた数値と同値）でそのまま動く。
// 部品ごとのロック（〜Locked）が ON の部品は、設定の適用をスキップして
// シーン側で個別に編集した値をそのまま使う（案A「設定に一本化」の例外）。
[CreateAssetMenu(fileName = "UiSettings", menuName = "RenaiProto2/UiSettings", order = 0)]
public class UiSettings : ScriptableObject
{
    [Header("画面全体")]
    [Tooltip("Canvas の参照解像度（横）。設計座標の基準です")]
    public int referenceWidth = 1280;
    [Tooltip("Canvas の参照解像度（縦）。設計座標の基準です")]
    public int referenceHeight = 720;

    [Header("場面切り替え（画面下の下段）")]
    [Tooltip("画面下の下段の高さ。場面A（セリフ欄＋評価カード）と場面B（発言UI）で同じ高さを使い、使わない側は完全に消えます")]
    public float bandHeight = 324f;

    [Header("セリフ欄（画面下・場面A）")]
    [Tooltip("吹き出しの左端位置")]
    public float bubbleX = 16f;
    [Tooltip("吹き出しの上端位置")]
    public float bubbleY = 396f;
    [Tooltip("吹き出しの幅。中の文字幅は、この幅から左右余白を引いて決まります")]
    public float bubbleWidth = 928f;
    [Tooltip("セリフ欄の高さ。下段の高さに合わせて固定し、セリフ量で伸縮しません")]
    public float bubbleHeight = 308f;
    [Tooltip("吹き出しの左右の余白")]
    public float bubblePadding = 16f;
    [Tooltip("吹き出しの上余白")]
    public float bubbleTopPadding = 12f;
    [Tooltip("ONにすると吹き出しのパネル背景色に専用色を使います。OFFのときは従来の生成色になります")]
    public bool bubblePanelColorOverride = false;
    [Tooltip("吹き出しのパネル専用色（「パネルの専用色を使う」が ON のときだけ使われます。透明度は色のアルファで調整します）")]
    public Color bubblePanelColor = new Color(0.98f, 0.96f, 0.90f, 0.97f);
    [Tooltip("名前の文字サイズ")]
    [Range(10, 40)]
    public int nameFontSize = 24;
    [Tooltip("名前欄の高さ")]
    public float nameHeight = 40f;
    [Tooltip("ONにすると名前の文字色に専用色を使います。OFFのときは従来通り、キャラクターのアクセント色から決まる色になります")]
    public bool nameColorOverride = false;
    [Tooltip("名前の専用色（「名前の専用色を使う」が ON のときだけ使われます）")]
    public Color nameTextColor = new Color(0.22f, 0.18f, 0.14f, 1f);
    [Tooltip("名前テキストの横位置の微調整（+で右へ）。自動レイアウトで決まった位置への上乗せで、他の要素の配置には影響しません")]
    [Range(-100, 100)]
    public float nameOffsetX = 0f;
    [Tooltip("名前テキストの縦位置の微調整（+で下へ）。自動レイアウトで決まった位置への上乗せで、他の要素の配置には影響しません")]
    [Range(-100, 100)]
    public float nameOffsetY = 0f;
    [Tooltip("評価見出し（性格欄）の文字サイズ")]
    [Range(8, 30)]
    public int personalityFontSize = 13;
    [Tooltip("評価見出しの最小文字サイズ（長い見出しはここまで縮小します）")]
    [Range(8, 30)]
    public int personalityMinFontSize = 10;
    [Tooltip("評価見出しテキストの横位置の微調整（+で右へ）。自動レイアウトで決まった位置への上乗せで、他の要素の配置には影響しません")]
    [Range(-100, 100)]
    public float personalityOffsetX = 0f;
    [Tooltip("評価見出しテキストの縦位置の微調整（+で下へ）。自動レイアウトで決まった位置への上乗せで、他の要素の配置には影響しません")]
    [Range(-100, 100)]
    public float personalityOffsetY = 0f;
    [Tooltip("セリフの文字サイズ")]
    [Range(10, 40)]
    public int dialogueFontSize = 22;
    [Tooltip("セリフの最小文字サイズ（長いセリフはここまで縮小します）")]
    [Range(8, 40)]
    public int dialogueMinFontSize = 13;
    [Tooltip("ONにするとセリフの文字色に専用色を使います。OFFのときは全体設定の「本文の文字色」が使われます")]
    public bool dialogueColorOverride = false;
    [Tooltip("セリフの専用色（「セリフの専用色を使う」が ON のときだけ使われます）")]
    public Color dialogueTextColor = new Color(0.22f, 0.18f, 0.14f, 1f);
    [Tooltip("セリフテキストの横位置の微調整（+で右へ）。自動レイアウトで決まった位置への上乗せで、他の要素の配置には影響しません")]
    [Range(-100, 100)]
    public float dialogueOffsetX = 0f;
    [Tooltip("セリフテキストの縦位置の微調整（+で下へ）。自動レイアウトで決まった位置への上乗せで、他の要素の配置には影響しません")]
    [Range(-100, 100)]
    public float dialogueOffsetY = 0f;
    [Tooltip("「つぎへ」ボタンの幅")]
    public float nextButtonWidth = 128f;
    [Tooltip("「つぎへ」ボタンの高さ")]
    public float nextButtonHeight = 36f;
    [Tooltip("「つぎへ」ボタンの文字サイズ")]
    [Range(10, 30)]
    public int nextButtonFontSize = 16;
    [Tooltip("ONにすると吹き出しへの設定適用をやめ、シーン側の値をそのまま使います")]
    public bool bubbleLocked = false;

    [Header("立ち絵（中央）")]
    [Tooltip("立ち絵の左端位置")]
    public float portraitX = 450f;
    [Tooltip("立ち絵の上端位置（上部帯の高さ分だけ下げます）")]
    public float portraitY = 60f;
    [Tooltip("立ち絵の表示枠の幅")]
    public float portraitWidth = 380f;
    [Tooltip("立ち絵の表示枠の高さ")]
    public float portraitHeight = 620f;
    [Tooltip("立ち絵テクスチャの表示幅の上限（発言パネルの下に潜らないため）")]
    public float portraitMaxWidth = 340f;
    [Tooltip("ONにすると立ち絵への設定適用をやめ、シーン側の値をそのまま使います")]
    public bool portraitLocked = false;

    [Header("上部バー・ステータス")]
    [Tooltip("上部の濃い帯の高さ")]
    public float topBarHeight = 60f;
    [Tooltip("ONにすると上部の帯の背景色に専用色を使います。OFFのときは従来の生成色になります")]
    public bool topBarPanelColorOverride = false;
    [Tooltip("上部の帯の専用色（「帯の専用色を使う」が ON のときだけ使われます。透明度は色のアルファで調整します）")]
    public Color topBarPanelColor = new Color(0.05f, 0.06f, 0.12f, 0.95f);
    [Tooltip("ステータスピル（好感度・面白さ）の幅")]
    public float statusPillWidth = 240f;
    [Tooltip("ステータスピルの高さ")]
    public float statusPillHeight = 44f;
    [Tooltip("ステータスピルの文字サイズ")]
    [Range(10, 30)]
    public int statusFontSize = 15;
    [Tooltip("ONにすると上部バーへの設定適用をやめ、シーン側の値をそのまま使います")]
    public bool topBarLocked = false;

    [Header("発言パネル（画面下右・場面B）")]
    [Tooltip("発言パネルの左端位置")]
    public float askPanelX = 800f;
    [Tooltip("発言パネルの上端位置")]
    public float askPanelY = 448f;
    [Tooltip("発言パネルの幅")]
    public float askPanelWidth = 464f;
    [Tooltip("発言パネルの高さ")]
    public float askPanelHeight = 256f;
    [Tooltip("ONにすると発言パネルの背景色に専用色を使います。OFFのときは従来の生成色になります")]
    public bool askPanelPanelColorOverride = false;
    [Tooltip("発言パネルの専用色（「パネルの専用色を使う」が ON のときだけ使われます。透明度は色のアルファで調整します）")]
    public Color askPanelPanelColor = new Color(0.10f, 0.11f, 0.18f, 0.96f);
    [Tooltip("選択中チップ欄の幅。チップの折り返し幅もこの値で決まります")]
    public float chipsAreaWidth = 424f;
    [Tooltip("選択中チップ欄の高さ")]
    public float chipsAreaHeight = 64f;
    [Tooltip("発言プレビューの文字サイズ")]
    [Range(10, 40)]
    public int sentenceFontSize = 22;
    [Tooltip("発言ボタンの幅")]
    public float speakButtonWidth = 424f;
    [Tooltip("発言ボタンの高さ")]
    public float speakButtonHeight = 50f;
    [Tooltip("発言ボタンの文字サイズ")]
    [Range(10, 40)]
    public int speakButtonFontSize = 24;
    [Tooltip("ONにすると発言パネルへの設定適用をやめ、シーン側の値をそのまま使います")]
    public bool askPanelLocked = false;

    [Header("単語パレット（画面下左・場面B）")]
    [Tooltip("パレットの左端位置")]
    public float paletteX = 16f;
    [Tooltip("パレットの上端位置")]
    public float paletteY = 448f;
    [Tooltip("パレットの幅")]
    public float paletteWidth = 768f;
    [Tooltip("パレットの高さ")]
    public float paletteHeight = 256f;
    [Tooltip("ONにすると単語パレットの背景色に専用色を使います。OFFのときは従来の生成色になります")]
    public bool palettePanelColorOverride = false;
    [Tooltip("単語パレットの専用色（「パネルの専用色を使う」が ON のときだけ使われます。透明度は色のアルファで調整します）")]
    public Color palettePanelColor = new Color(0.98f, 0.96f, 0.90f, 0.97f);
    [Tooltip("検索バーの高さ")]
    public float searchBarHeight = 42f;
    [Tooltip("検索入力欄の幅")]
    public float searchFieldWidth = 430f;
    [Tooltip("検索入力欄の文字サイズ")]
    [Range(10, 40)]
    public int searchFontSize = 22;
    [Tooltip("検索入力欄のプレースホルダの文字サイズ")]
    [Range(10, 30)]
    public int searchPlaceholderFontSize = 18;
    [Tooltip("検索バー右の2つのボタンの幅")]
    public float searchButtonWidth = 140f;
    [Tooltip("検索バー右の2つのボタンの文字サイズ")]
    [Range(10, 30)]
    public int searchButtonFontSize = 16;
    [Tooltip("タブ欄の上端位置")]
    public float tabAreaY = 504f;
    [Tooltip("タブ欄の幅（タブの折り返し判定にも使います）")]
    public float tabAreaWidth = 736f;
    [Tooltip("タブ欄の高さ")]
    public float tabAreaHeight = 48f;
    [Tooltip("タブボタンの高さ")]
    public float tabButtonHeight = 23f;
    [Tooltip("タブボタンの文字サイズ")]
    [Range(10, 30)]
    public int tabFontSize = 15;
    [Tooltip("単語グリッドの上端位置")]
    public float paletteGridY = 560f;
    [Tooltip("単語グリッドの幅")]
    public float paletteGridWidth = 736f;
    [Tooltip("単語グリッドの高さ")]
    public float paletteGridHeight = 92f;
    [Tooltip("1ページの列数。1ページの単語数 = 列数 × 行数で自動計算します")]
    [Range(1, 10)]
    public int paletteColumns = 5;
    [Tooltip("1ページの行数")]
    [Range(1, 6)]
    public int paletteRows = 3;
    [Tooltip("単語ボタンの文字サイズ（自動計算の基準値）")]
    [Range(10, 30)]
    public int wordButtonFontSize = 15;
    [Tooltip("ONにするとパレットへの設定適用をやめ、シーン側の値をそのまま使います")]
    public bool paletteLocked = false;

    [Header("評価カード（画面下右・場面A）")]
    [Tooltip("評価カードの左端位置")]
    public float evalCardX = 960f;
    [Tooltip("評価カードの上端位置")]
    public float evalCardY = 396f;
    [Tooltip("評価カードの幅")]
    public float evalCardWidth = 304f;
    [Tooltip("評価カードの高さ")]
    public float evalCardHeight = 308f;
    [Tooltip("ONにすると評価カードの背景色に専用色を使います。OFFのときは従来の生成色になります")]
    public bool evalCardPanelColorOverride = false;
    [Tooltip("評価カードの専用色（「パネルの専用色を使う」が ON のときだけ使われます。透明度は色のアルファで調整します）")]
    public Color evalCardPanelColor = new Color(0.98f, 0.96f, 0.90f, 0.97f);
    [Tooltip("評価カードの見出しの文字サイズ")]
    [Range(10, 30)]
    public int evalTitleFontSize = 17;
    [Tooltip("評価カードの数値行の文字サイズ")]
    [Range(10, 30)]
    public int evalFontSize = 18;
    [Tooltip("評価カードの理由文の文字サイズ")]
    [Range(8, 24)]
    public int evalReasonFontSize = 13;
    [Tooltip("ONにすると評価カードの数値（― や +5 → 87 の部分）の文字色に専用色を使います。OFFのときは従来通り、行全体と同じ色になります")]
    public bool evalValueColorOverride = false;
    [Tooltip("評価カードの数値の専用色（「数値の専用色を使う」が ON のときだけ使われます）。カードの背景は薄いクリーム色なので、濃い色ほど読みやすくなります")]
    public Color evalValueTextColor = new Color(0.16f, 0.12f, 0.10f, 1f);
    [Tooltip("評価カードの数値の横位置の微調整（+で右へ）。ラベルの直後に置かれる数値への上乗せで、他の要素の配置には影響しません")]
    [Range(-100, 100)]
    public float evalValueOffsetX = 0f;
    [Tooltip("評価カードの数値の縦位置の微調整（+で下へ）。行の位置への上乗せで、他の要素の配置には影響しません")]
    [Range(-100, 100)]
    public float evalValueOffsetY = 0f;
    [Tooltip("ONにすると評価カードへの設定適用をやめ、シーン側の値をそのまま使います")]
    public bool evalCardLocked = false;

    [Header("共通のフォント")]
    [Tooltip("全体のフォント。未設定なら Resources の M PLUS Rounded 1c Bold を使います")]
    public Font baseFont;
    [Tooltip("本文の文字色")]
    public Color textColor = new Color(0.22f, 0.18f, 0.14f, 1f);
    [Tooltip("ボタンの文字色")]
    public Color buttonTextColor = new Color(0.22f, 0.18f, 0.14f, 1f);

    // アセットが無い環境でも初期値のまま動かすための共有インスタンス
    private static UiSettings defaultsInstance;
    public static UiSettings Defaults
    {
        get
        {
            if (defaultsInstance == null) defaultsInstance = CreateInstance<UiSettings>();
            return defaultsInstance;
        }
    }
}
