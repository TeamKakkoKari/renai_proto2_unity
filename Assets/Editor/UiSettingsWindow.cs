using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// v44: UI調整ツール第2段階。「RenaiProto2 > UI調整」ウィンドウ。
// UiSettings（Assets/Resources/settings/UiSettings.asset）を、部品ごとに
// 編集できる。編集はまずメモリ上の作業コピー（プレビュー値）にだけ入り、
// 「設定を保存」を押すまではアセットファイルを書き換えない。
// 値の変更は、シーンに生成済みの UI（UiSceneBuilder で生成された Canvas→Root）へ
// その場でプレビュー反映する。再生中・シーン未生成のときは反映せず、保存のみ行う。
// 部品ごとのロック（UiSettings の 〜Locked）が ON の部品は、プレビュー適用の
// 対象からも外れ、入力は無効化される（シーン側の個別変更が優先される）。
// v45: 第3段階として、ウィンドウ下部に「検証を実行」ボタンと結果エリアを追加。
// 検証本体は UiLayoutValidator（設定値から再計算する決定的なチェック）。
// v49: フッターと検証の間に「予想プレビュー」を追加。シーンの有無・再生状態に
// 依存せず、作業コピーの現在値だけから会話画面の予想図を描く（変更が反映
// されるかどうかを、再生しなくても目で確認できるようにするため）。
// v50: レイアウト不具合の修正。タブより下（項目編集欄・フッター・予想プレビュー・
// 検証）を1つのスクロールビューにまとめ、予想プレビューの縮小率は割り当て幅から
// 決め高さ上限も付けた（以前はプレビューが縦に大きく、編集欄が潰れて編集できず、
// プレビューの右端も見切れていた）。
// v51: 全面改善 Phase 1。タブ形式をやめ、3ペイン構成のレイアウトエディターへ
// 再設計した。左=部品一覧（階層表示・クリックで選択）、中央=大きなプレビュー、
// 右=選択中部品のプロパティ（内部スクロール、最下部にレイアウト検証）。
// プレビューは実物素材（背景 bg_forest・立ち絵リーリア・角丸パネル画像・
// 実際のフォント）で描き、部品のクリック選択・ドラッグ移動・隅/辺ハンドルでの
// リサイズ・ズーム（フィット/50%/75%/100%）・右ドラッグでのパン・解像度切替
// （参照解像度/1920×1080/960×540、確認用で設定値は変えない）に対応した。
// ドラッグの反映先は作業コピーの各部品の X/Y/幅/高さ項目で、既存の
// OnWorkingChanged（変更数カウント・シーンプレビュー・再描画）の流れに乗る。
// 要素の追加・複製・削除・名前変更は対象外（部品は固定モデルのまま）。
// Undo/Redo・設定プロファイル・PNG出力・グリッド/吸着は Phase 2/3 で扱う。
// v52: 本格化 Phase 2。①Undo/Redo: 作業コピーへの変更（数値フィールド・
// ドラッグ・ロック切替・シーン取り込み・推奨値に戻す・編集を取り消す・
// プロファイル読み込み）の直前に Undo.RecordObject を記録し、
// Undo.undoRedoPerformed で画面を同期する。フッターに「元に戻す／やり直す」
// ボタンも置く（保存＝アセットへの書き込み自体は Undo 対象にしない）。
// ②設定プロファイル: 作業コピーを Assets/Settings/Profiles/<名前>.asset へ
// 名前付きで保存・読み込み・削除できる（左ペイン下部の「プロファイル」節）。
// 読み込みは作業コピーへのコピーまでで、アセット本体への確定は従来通り
// 「設定を保存」の2段階を維持する。プロファイル置き場は Resources の外で、
// .gitignore 対象（各自のローカル保存物として扱い、リポジトリには含めない）。
// ③変更前後の比較: 中央ペインの「比較」トグルで、保存済み設定（settings）の
// 部品矩形を灰色の破線枠でプレビューへ重ね描きする。矩形計算は ComputePvParts
// を UiSettings 引数化して作業コピーと保存済みで共用する（描画の二重化なし）。
// PNG出力・グリッド/吸着/整列・デザイン設定拡張は Phase 3 で扱う。
// v53: プレビューのパネル類が表示されない不具合の修正（A案）と堅牢化。
// 真因は rounded_panel.png が読み取り不可（isReadable: 0）なのに、GetTintedPanel
// が GetPixels で色付けコピーを作ろうとして例外になり、BeginGroup〜EndGroup の
// 間で描画が止まって部品が消え、GUIClip 不均衡エラーも出ていたこと。
// 色付けコピーを廃止し、元テクスチャを GUI.color の色指定で描く方式へ変えた
// （ゲーム側 Image の「白スプライト×色指定」と同じ原理）。あわせて
// DrawPreviewArea のグループと左右ペインのスクロールビューを try/finally で
// 囲み、描画中に例外が起きても End 側が必ず実行されるようにした。
// テクスチャが無い場合は単色矩形へフォールバックする（従来通り）。
// リフレクションのフィールドアクセスにも null ガードを追加した。
// エラーになり得る箇所の洗い出し一覧は HANDOVER_引き継ぎ.md に残す。
// v55: 本格化 Phase 3（最終段階）。①PNG出力: 中央ペインの第2ツール列から、
// プレビューのゲーム画面部分だけを選択中の表示解像度で PNG 保存できる
// （描画は UiPngExporter が一時シーン＋カメラで行う。編集中／保存済みの
// 両方を出力できる）。②グリッド表示と吸着（間隔 8/16/32、設計単位）。
// ③整列: 右ペインから、選択中部品を画面または他の部品の端・中央へ揃える。
// ④デザイン設定の拡張: 部品ごとのパネル背景色（上書きスイッチ方式）を
// UiSettings と MainGame に追加し、プレビューにも反映した。検証には
// パネル専用色のアルファ過小チェックを追加した。⑤細かなテキストの
// マウス編集: 左ペインで名前テキスト／セリフテキストを個別に選べ、
// プレビューで文字を直接ドラッグしてオフセットを調整できる
// （幅・高さは自動計算のため、リサイズハンドルは付けない）。
// これで UI調整ツールの本格化計画（Phase 1〜3）は完了。
// v57: プレビューのホバー強調。マウスカーソルが触れている部品・名前テキスト・
// セリフテキストを、プレビュー側で水色の細枠＋薄い色重ねで示し（選択中の
// オレンジ太枠とは区別する。ロック中は灰色）、ステータス行にも「ホバー中：
// 〜」と名前を出す。左ペインの部品一覧の行に乗せた場合も、対応要素が
// プレビューで強調される。当たり判定はドラッグ開始判定と共用する
// （HitTextKind / HitPartOnly）。ドラッグ中はドラッグ対象の強調を維持する。
// あわせて、ドラッグ可能な対象では移動カーソル、選択中部品のハンドルでは
// リサイズ方向のカーソルを EditorGUIUtility.AddCursorRect で出す。
// 強調表示は編集用表示なので PNG 出力には含めない（UiPngExporter は不変）。
// v60: 部品名タグが「黒い箱だけ描かれて文字が出ない」不具合の修正。真因は
// チップ幅 = 推定文字幅 + 10、文字枠 = チップ幅 - 10（= 推定文字幅ちょうど）で、
// PvLabel の安全装置（推定文字幅 > 枠幅 - 2 で描かない）に常時引っかかり、
// 安全装置のない背景だけが残っていたこと。配置計算を純関数 TryPlaceTagChip に
// 切り出し、チップ幅を推定文字幅 + 16（文字枠は推定文字幅 + 6）にして安全装置を
// 必ず通過できるようにし、配置できた場合のみ背景と文字をセットで描く。
// あわせて、パレットのタグは空き帯に収まらない場合にグリッドへ逃がさず
// 描かないようにし、他のタグの逃がし先も他の部品・配置済みタグと重なる
// 場合は採用しない（重なり判定は DrawPreviewArea が pvParts / pvPlacedTags で
// 渡す）。幅計算と配置規則は tagcheck で機械検証する。
public class UiSettingsWindow : EditorWindow
{
    private const string AssetPath = "Assets/Resources/settings/UiSettings.asset";
    private const float LabelWidth = 148f;

    private UiSettings settings;   // 実アセット（保存先）
    private UiSettings working;    // 作業コピー（プレビュー値）
    private SerializedObject workingSO;
    private int selectedPart = 0;  // v51: タブを廃止し、選択中部品のインデックスに一本化
    private Vector2 scrollLeft;
    private Vector2 scrollRight;
    private string captureMessage;
    private readonly HashSet<string> changedFields = new HashSet<string>();
    private UiLayoutValidator.Result validation; // v45: レイアウト検証の結果
    private bool validationStale;
    private bool compareMode;          // v52: 保存済み設定との比較表示（中央ペインのトグル）
    private int selectedText = 0;      // v55: 0=部品本体 1=名前テキスト 2=セリフテキスト（吹き出し配下の個別選択）
    private bool gridMode;             // v55: グリッド表示
    private int gridStep = 16;         // v55: グリッド間隔（設計単位。8/16/32）
    private bool snapMode;             // v55: ドラッグのグリッド吸着
    // v59: プレビューの部品名タグ（注釈）の表示設定。ゲームデータではないため
    // UiSettings には入れず、EditorPrefs に保存して次回も維持する。
    private const string TagVisibleKey = "RenaiProto2.UiSettingsWindow.TagVisible";
    private const string TagSizeKey = "RenaiProto2.UiSettingsWindow.TagSize";
    private bool tagVisible = true;    // v59: 部品名タグの表示/非表示
    private int tagSizeSel = 1;        // v59: タグの大きさ（0=小 1=中 2=大）
    // タグの文字サイズ（画面px）。プレビューの拡大縮小には連動させず、
    // 注釈として常に一定の読みやすさを保つ。
    private int TagFontSize { get { return tagSizeSel == 0 ? 9 : tagSizeSel == 2 ? 14 : 11; } }
    private int alignTargetSel = 0;    // v55: 整列先の選択位置
    private int hoverPart = -1;        // v57: 実効ホバー中の部品（-1=なし）
    private int hoverText = 0;         // v57: 実効ホバー中のテキスト（0=部品本体 1=名前 2=セリフ）
    private int pvHoverPart = -1;      // v57: プレビュー側で算出したホバー部品
    private int pvHoverText = 0;       // v57: プレビュー側で算出したホバーのテキスト種別
    private bool pvHoverValid;         // v57: マウスがプレビュー領域内にある
    private int listHoverPart = -1;    // v57: 左ペインの行ホバーで算出した部品
    private int listHoverText = 0;     // v57: 左ペインの行ホバー（テキスト行のとき 1/2）
    private string profileName = "";   // v52: プロファイル保存名の入力欄
    private List<string> profilePaths; // v52: プロファイル一覧のキャッシュ（null=未取得）

    // ---------- 部品と設定項目の対応 ----------

    private class RectBinding
    {
        public string objName;
        public string xField, yField, wField, hField; // null の軸は触らない
        public float xOffset, yOffset;                // xField/yField への補正（パレット内蔵部品用）
        public bool skipCaptureX, skipCaptureY;       // 位置が他項目から導かれる部品は取り込まない
        public bool topStretchHeight;                 // 上部帯用: 高さだけを引き伸ばしアンカーで扱う
    }

    private class FontBinding
    {
        public string objName;
        public string fontField;
        public bool childText; // ボタンの子 Text を対象にする
    }

    private class PartDef
    {
        public string tabName;
        public string lockField;   // null = ロックなし（共通タブ）
        public bool isCommon;
        public string[] fields;
        public string note;
        public readonly List<RectBinding> rects = new List<RectBinding>();
        public readonly List<FontBinding> fonts = new List<FontBinding>();
    }

    private static List<PartDef> parts;
    private static List<PartDef> Parts
    {
        get { if (parts == null) parts = BuildParts(); return parts; }
    }

    private static List<PartDef> BuildParts()
    {
        var list = new List<PartDef>();

        var bubble = new PartDef
        {
            tabName = "吹き出し",
            lockField = "bubbleLocked",
            fields = new[] { "bubbleX", "bubbleY", "bubbleWidth", "bubblePadding", "bubbleTopPadding",
                "bubblePanelColorOverride", "bubblePanelColor",
                "nameFontSize", "nameHeight", "nameColorOverride", "nameTextColor", "nameOffsetX", "nameOffsetY",
                "personalityFontSize", "personalityMinFontSize", "personalityOffsetX", "personalityOffsetY",
                "dialogueFontSize", "dialogueMinFontSize", "dialogueColorOverride", "dialogueTextColor",
                "dialogueOffsetX", "dialogueOffsetY",
                "nextButtonWidth", "nextButtonHeight", "nextButtonFontSize" },
            note = "余白と最小文字サイズは、実行時に文字量へ合わせて吹き出しを組み直すための値です（シーンプレビューには反映されませんが、プレビューには余白が反映されます）。吹き出しの高さはセリフ量で自動計算されるため、設定項目はありません。名前・評価見出し・セリフには、位置オフセット（自動配置への上乗せ）の細かな設定があります（名前とセリフには専用色のスイッチもあります）。",
        };
        bubble.rects.Add(new RectBinding { objName = "SpeechBubble", xField = "bubbleX", yField = "bubbleY", wField = "bubbleWidth" });
        bubble.rects.Add(new RectBinding { objName = "NameLabel", hField = "nameHeight" });
        bubble.rects.Add(new RectBinding { objName = "NextButton", wField = "nextButtonWidth", hField = "nextButtonHeight" });
        bubble.fonts.Add(new FontBinding { objName = "NameLabel", fontField = "nameFontSize" });
        bubble.fonts.Add(new FontBinding { objName = "PersonalityLabel", fontField = "personalityFontSize" });
        bubble.fonts.Add(new FontBinding { objName = "DialogueLabel", fontField = "dialogueFontSize" });
        bubble.fonts.Add(new FontBinding { objName = "NextButton", fontField = "nextButtonFontSize", childText = true });
        list.Add(bubble);

        var portrait = new PartDef
        {
            tabName = "立ち絵",
            lockField = "portraitLocked",
            fields = new[] { "portraitX", "portraitY", "portraitWidth", "portraitHeight", "portraitMaxWidth" },
            note = "立ち絵はシーン生成時に中央アンカーで置かれます。プレビューは表示枠の矩形そのものを動かします。テクスチャ表示幅の上限は実行時の計算用です（プレビューには反映されません）。",
        };
        portrait.rects.Add(new RectBinding { objName = "PortraitBox", xField = "portraitX", yField = "portraitY", wField = "portraitWidth", hField = "portraitHeight" });
        list.Add(portrait);

        var topBar = new PartDef
        {
            tabName = "上部バー",
            lockField = "topBarLocked",
            fields = new[] { "topBarHeight", "topBarPanelColorOverride", "topBarPanelColor",
                "statusPillWidth", "statusPillHeight", "statusFontSize" },
        };
        topBar.rects.Add(new RectBinding { objName = "TopBand", hField = "topBarHeight", topStretchHeight = true });
        topBar.rects.Add(new RectBinding { objName = "AffectionPill", wField = "statusPillWidth", hField = "statusPillHeight" });
        topBar.rects.Add(new RectBinding { objName = "FunPill", wField = "statusPillWidth", hField = "statusPillHeight" });
        topBar.fonts.Add(new FontBinding { objName = "AffectionLabel", fontField = "statusFontSize" });
        topBar.fonts.Add(new FontBinding { objName = "FunLabel", fontField = "statusFontSize" });
        list.Add(topBar);

        var ask = new PartDef
        {
            tabName = "発言パネル",
            lockField = "askPanelLocked",
            fields = new[] { "askPanelX", "askPanelY", "askPanelWidth", "askPanelHeight",
                "askPanelPanelColorOverride", "askPanelPanelColor",
                "chipsAreaWidth", "chipsAreaHeight", "sentenceFontSize",
                "speakButtonWidth", "speakButtonHeight", "speakButtonFontSize" },
            note = "発言ボタンの縦位置は、実行時に発言プレビューの高さへ合わせて自動でずれるため、プレビューでは大きさだけを変えます。",
        };
        ask.rects.Add(new RectBinding { objName = "SayPanel", xField = "askPanelX", yField = "askPanelY", wField = "askPanelWidth", hField = "askPanelHeight" });
        ask.rects.Add(new RectBinding { objName = "Chips", wField = "chipsAreaWidth", hField = "chipsAreaHeight" });
        ask.rects.Add(new RectBinding { objName = "SpeakButton", wField = "speakButtonWidth", hField = "speakButtonHeight" });
        ask.fonts.Add(new FontBinding { objName = "SentenceLabel", fontField = "sentenceFontSize" });
        ask.fonts.Add(new FontBinding { objName = "SpeakButton", fontField = "speakButtonFontSize", childText = true });
        list.Add(ask);

        var palette = new PartDef
        {
            tabName = "パレット",
            lockField = "paletteLocked",
            fields = new[] { "paletteX", "paletteY", "paletteWidth", "paletteHeight",
                "palettePanelColorOverride", "palettePanelColor",
                "searchBarHeight", "searchFieldWidth", "searchFontSize", "searchPlaceholderFontSize",
                "searchButtonWidth", "searchButtonFontSize",
                "tabAreaY", "tabAreaWidth", "tabAreaHeight", "tabButtonHeight", "tabFontSize",
                "paletteGridY", "paletteGridWidth", "paletteGridHeight",
                "paletteColumns", "paletteRows", "wordButtonFontSize" },
            note = "タブの文字サイズ・タブボタンの高さ・単語ボタンの文字サイズ・列数/行数は、実行時に生成される部品の値です（プレビューには反映されません）。検索ボタンの位置は実行時に再計算されます。",
        };
        palette.rects.Add(new RectBinding { objName = "PalettePanel", xField = "paletteX", yField = "paletteY", wField = "paletteWidth", hField = "paletteHeight" });
        palette.rects.Add(new RectBinding { objName = "SearchField", xField = "paletteX", yField = "paletteY", wField = "searchFieldWidth", hField = "searchBarHeight", xOffset = 16f, yOffset = 2f, skipCaptureX = true, skipCaptureY = true });
        palette.rects.Add(new RectBinding { objName = "SearchConvertButton", wField = "searchButtonWidth", hField = "searchBarHeight" });
        palette.rects.Add(new RectBinding { objName = "SearchFreeButton", wField = "searchButtonWidth", hField = "searchBarHeight" });
        palette.rects.Add(new RectBinding { objName = "Tabs", xField = "paletteX", yField = "tabAreaY", wField = "tabAreaWidth", hField = "tabAreaHeight", xOffset = 16f, skipCaptureX = true });
        palette.rects.Add(new RectBinding { objName = "Palette", xField = "paletteX", yField = "paletteGridY", wField = "paletteGridWidth", hField = "paletteGridHeight", xOffset = 16f, skipCaptureX = true });
        palette.fonts.Add(new FontBinding { objName = "SearchText", fontField = "searchFontSize" });
        palette.fonts.Add(new FontBinding { objName = "SearchPlaceholder", fontField = "searchPlaceholderFontSize" });
        palette.fonts.Add(new FontBinding { objName = "SearchConvertButton", fontField = "searchButtonFontSize", childText = true });
        palette.fonts.Add(new FontBinding { objName = "SearchFreeButton", fontField = "searchButtonFontSize", childText = true });
        list.Add(palette);

        var evalCard = new PartDef
        {
            tabName = "評価カード",
            lockField = "evalCardLocked",
            fields = new[] { "evalCardX", "evalCardY", "evalCardWidth", "evalCardHeight",
                "evalCardPanelColorOverride", "evalCardPanelColor",
                "evalTitleFontSize", "evalFontSize", "evalReasonFontSize",
                "evalValueColorOverride", "evalValueTextColor", "evalValueOffsetX", "evalValueOffsetY" },
            note = "数値（― や +5 → 87 の部分）はラベルの直後に置かれる別の文字です。専用色（スイッチ ON のときだけ有効）と位置オフセット（自動配置への上乗せ）で、数値だけを細かく調整できます。数値の開始位置はラベルの文字幅から決まるため、3行で揃います。プレビューにはサンプルの数値（+12 → 87）を表示します。",
        };
        evalCard.rects.Add(new RectBinding { objName = "EvalCard", xField = "evalCardX", yField = "evalCardY", wField = "evalCardWidth", hField = "evalCardHeight" });
        evalCard.fonts.Add(new FontBinding { objName = "EvalTitle", fontField = "evalTitleFontSize" });
        evalCard.fonts.Add(new FontBinding { objName = "EvalAffLabel", fontField = "evalFontSize" });
        evalCard.fonts.Add(new FontBinding { objName = "EvalFunLabel", fontField = "evalFontSize" });
        evalCard.fonts.Add(new FontBinding { objName = "EvalTrustLabel", fontField = "evalFontSize" });
        evalCard.fonts.Add(new FontBinding { objName = "EvalAffValue", fontField = "evalFontSize" });
        evalCard.fonts.Add(new FontBinding { objName = "EvalFunValue", fontField = "evalFontSize" });
        evalCard.fonts.Add(new FontBinding { objName = "EvalTrustValue", fontField = "evalFontSize" });
        evalCard.fonts.Add(new FontBinding { objName = "EvalResultLabel", fontField = "evalReasonFontSize" });
        list.Add(evalCard);

        var common = new PartDef
        {
            tabName = "共通",
            lockField = null,
            isCommon = true,
            fields = new[] { "referenceWidth", "referenceHeight", "baseFont", "textColor", "buttonTextColor" },
            note = "参照解像度は Canvas の基準値で、中央プレビューの解像度切替（確認用）では変わりません。全体フォントは未設定の場合、実行時に M PLUS Rounded 1c Bold が使われます（プレビューで未設定に戻しても、シーン上のフォントはそのまま残ります）。",
        };
        list.Add(common);

        return list;
    }

    private static readonly Dictionary<string, string> Labels = new Dictionary<string, string>
    {
        { "referenceWidth", "参照解像度（横）" }, { "referenceHeight", "参照解像度（縦）" },
        { "bubbleX", "左端位置" }, { "bubbleY", "上端位置" }, { "bubbleWidth", "幅" },
        { "bubblePadding", "左右の余白" }, { "bubbleTopPadding", "上余白" },
        { "nameFontSize", "名前の文字サイズ" }, { "nameHeight", "名前欄の高さ" },
        { "nameColorOverride", "名前の専用色を使う" }, { "nameTextColor", "名前の専用色" },
        { "nameOffsetX", "名前の横位置オフセット" }, { "nameOffsetY", "名前の縦位置オフセット" },
        { "personalityFontSize", "評価見出しの文字サイズ" }, { "personalityMinFontSize", "評価見出しの最小文字サイズ" },
        { "personalityOffsetX", "評価見出しの横位置オフセット" }, { "personalityOffsetY", "評価見出しの縦位置オフセット" },
        { "dialogueFontSize", "セリフの文字サイズ" }, { "dialogueMinFontSize", "セリフの最小文字サイズ" },
        { "dialogueColorOverride", "セリフの専用色を使う" }, { "dialogueTextColor", "セリフの専用色" },
        { "dialogueOffsetX", "セリフの横位置オフセット" }, { "dialogueOffsetY", "セリフの縦位置オフセット" },
        { "nextButtonWidth", "「つぎへ」ボタンの幅" }, { "nextButtonHeight", "「つぎへ」ボタンの高さ" },
        { "nextButtonFontSize", "「つぎへ」ボタンの文字サイズ" },
        { "portraitX", "左端位置" }, { "portraitY", "上端位置" },
        { "portraitWidth", "表示枠の幅" }, { "portraitHeight", "表示枠の高さ" },
        { "portraitMaxWidth", "テクスチャ表示幅の上限" },
        { "topBarHeight", "上部の帯の高さ" }, { "statusPillWidth", "ステータスピルの幅" },
        { "statusPillHeight", "ステータスピルの高さ" }, { "statusFontSize", "ステータスの文字サイズ" },
        { "askPanelX", "左端位置" }, { "askPanelY", "上端位置" },
        { "askPanelWidth", "幅" }, { "askPanelHeight", "高さ" },
        { "chipsAreaWidth", "チップ欄の幅" }, { "chipsAreaHeight", "チップ欄の高さ" },
        { "sentenceFontSize", "発言プレビューの文字サイズ" },
        { "speakButtonWidth", "発言ボタンの幅" }, { "speakButtonHeight", "発言ボタンの高さ" },
        { "speakButtonFontSize", "発言ボタンの文字サイズ" },
        { "paletteX", "左端位置" }, { "paletteY", "上端位置" },
        { "paletteWidth", "幅" }, { "paletteHeight", "高さ" },
        { "searchBarHeight", "検索バーの高さ" }, { "searchFieldWidth", "検索入力欄の幅" },
        { "searchFontSize", "検索入力欄の文字サイズ" }, { "searchPlaceholderFontSize", "プレースホルダの文字サイズ" },
        { "searchButtonWidth", "検索ボタンの幅" }, { "searchButtonFontSize", "検索ボタンの文字サイズ" },
        { "tabAreaY", "タブ欄の上端位置" }, { "tabAreaWidth", "タブ欄の幅" }, { "tabAreaHeight", "タブ欄の高さ" },
        { "tabButtonHeight", "タブボタンの高さ" }, { "tabFontSize", "タブの文字サイズ" },
        { "paletteGridY", "単語グリッドの上端位置" }, { "paletteGridWidth", "単語グリッドの幅" },
        { "paletteGridHeight", "単語グリッドの高さ" },
        { "paletteColumns", "1ページの列数" }, { "paletteRows", "1ページの行数" },
        { "wordButtonFontSize", "単語ボタンの文字サイズ" },
        { "evalCardX", "左端位置" }, { "evalCardY", "上端位置" },
        { "evalCardWidth", "幅" }, { "evalCardHeight", "高さ" },
        { "evalTitleFontSize", "見出しの文字サイズ" }, { "evalFontSize", "数値行の文字サイズ" },
        { "evalReasonFontSize", "理由文の文字サイズ" },
        { "evalValueColorOverride", "数値の専用色を使う" }, { "evalValueTextColor", "数値の専用色" },
        { "evalValueOffsetX", "数値の横位置オフセット" }, { "evalValueOffsetY", "数値の縦位置オフセット" },
        { "baseFont", "全体のフォント" }, { "textColor", "本文の文字色" }, { "buttonTextColor", "ボタンの文字色" },
        { "bubblePanelColorOverride", "パネルの専用色を使う" }, { "bubblePanelColor", "パネルの専用色" },
        { "topBarPanelColorOverride", "帯の専用色を使う" }, { "topBarPanelColor", "帯の専用色" },
        { "askPanelPanelColorOverride", "パネルの専用色を使う" }, { "askPanelPanelColor", "パネルの専用色" },
        { "palettePanelColorOverride", "パネルの専用色を使う" }, { "palettePanelColor", "パネルの専用色" },
        { "evalCardPanelColorOverride", "パネルの専用色を使う" }, { "evalCardPanelColor", "パネルの専用色" },
    };

    // ---------- ウィンドウの開閉 ----------

    [MenuItem("RenaiProto2/UI調整")]
    public static void Open()
    {
        var win = GetWindow<UiSettingsWindow>("UI調整");
        win.minSize = new Vector2(980f, 620f); // v51: 3ペインが成立する最小サイズ
        win.Show();
    }

    private void OnEnable()
    {
        titleContent = new GUIContent("UI調整");
        wantsMouseMove = true; // v57: ホバー強調をマウス移動へ即追従させる
        Undo.undoRedoPerformed += OnUndoRedoPerformed; // v52
        tagVisible = EditorPrefs.GetBool(TagVisibleKey, true); // v59
        tagSizeSel = Mathf.Clamp(EditorPrefs.GetInt(TagSizeKey, 1), 0, 2); // v59
        LoadWorking();
        LoadPreviewAssets();
    }

    private void OnDisable()
    {
        Undo.undoRedoPerformed -= OnUndoRedoPerformed; // v52
        if (working != null)
        {
            DestroyImmediate(working);
            working = null;
            workingSO = null;
        }
    }

    private void LoadWorking()
    {
        settings = AssetDatabase.LoadAssetAtPath<UiSettings>(AssetPath);
        if (settings == null) { working = null; workingSO = null; return; }
        if (working == null) working = ScriptableObject.CreateInstance<UiSettings>();
        EditorUtility.CopySerialized(settings, working);
        workingSO = new SerializedObject(working);
        captureMessage = null;
        RecomputeChanged();
    }

    // ---------- Undo / Redo（v52） ----------

    // 作業コピーへの変更の直前に呼び、Unity 標準の Undo へ履歴を積む。
    // 保存（アセットへの書き込み）自体は対象にしない。
    private void RecordUndo(string label)
    {
        if (working != null) Undo.RecordObject(working, label);
    }

    // Undo/Redo が実行されたら、作業コピーの内容へ画面表示を同期し直す。
    private void OnUndoRedoPerformed()
    {
        if (working == null || workingSO == null) return;
        workingSO.Update();
        OnWorkingChanged();
    }

    // ---------- 保存・リセット ----------

    private void SaveSettings()
    {
        if (working == null || settings == null) return;
        workingSO.ApplyModifiedProperties();
        EditorUtility.CopySerialized(working, settings);
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
        RecomputeChanged();
        captureMessage = "設定を保存しました。";
        Repaint();
    }

    private void ResetToDefaults()
    {
        RecordUndo("推奨値に戻す");
        // UiSettings クラスの初期値（＝v42基準値）の使い捨てインスタンスから写す
        var fresh = ScriptableObject.CreateInstance<UiSettings>();
        EditorUtility.CopySerialized(fresh, working);
        DestroyImmediate(fresh);
        workingSO.Update();
        captureMessage = "推奨値（初期値）に戻しました。「設定を保存」で確定します。";
        OnWorkingChanged();
    }

    private void ReloadWorking()
    {
        RecordUndo("編集を取り消す");
        EditorUtility.CopySerialized(settings, working);
        workingSO.Update();
        captureMessage = "保存済みの内容に戻しました。";
        OnWorkingChanged();
    }

    private void OnWorkingChanged()
    {
        RecomputeChanged();
        ApplyPreview();
        if (validation != null) validationStale = true; // v45: 値が変わったら検証結果は古い印を付ける
        Repaint();
    }

    // ---------- プレビュー用素材（v51） ----------

    private Texture2D bgTex;        // 背景（bg_forest）
    private Texture2D portraitTex;  // 立ち絵（リーリア）
    private Texture2D panelTex;     // 角丸パネル（白。色は GUI.color の色指定で付ける）
    private Font fallbackFont;      // M PLUS Rounded 1c Bold（baseFont 未設定時）
    private bool texLoadTried;

    private void LoadPreviewAssets()
    {
        if (texLoadTried) return;
        texLoadTried = true;
        bgTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/assets/bg_forest.png");
        portraitTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/assets/lilia.png");
        panelTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/UI/rounded_panel.png");
        fallbackFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/Resources/fonts/MPLUSRounded1c-Bold.ttf");
    }

    // プレビューで使うフォント（作業コピーの全体フォント優先、無ければ同梱フォント）。
    private Font PreviewFont
    {
        get
        {
            if (working != null && working.baseFont != null) return working.baseFont;
            return fallbackFont;
        }
    }

    // v53: パネルの色付けは PvPanel が GUI.color で行う。ピクセルの読み書きは
    // 一切しない（読み取り不可のテクスチャでも例外にならないため）。

    // ---------- 描画（v51: 3ペイン構成） ----------

    private void OnGUI()
    {
        if (settings == null || working == null || workingSO == null)
        {
            EditorGUILayout.HelpBox("UiSettings.asset（" + AssetPath + "）が見つかりません。", MessageType.Error);
            return;
        }
        workingSO.Update();
        LoadPreviewAssets();

        bool playing = EditorApplication.isPlaying;
        bool noScene = !playing && FindSceneRoot() == null;
        if (playing)
        {
            EditorGUILayout.HelpBox("再生中はシーンプレビューを反映しません。値の編集と保存、中央プレビューの確認ができます（再生を止めるとシーンプレビューもできます）。", MessageType.Warning);
        }
        else if (noScene)
        {
            EditorGUILayout.HelpBox("シーンに生成済みのUIが見つかりません。「RenaiProto2 > UIをシーンに生成」で生成すると、変更がその場でシーンプレビューされます（今は保存と中央プレビューのみ行います）。", MessageType.Info);
        }
        if (captureMessage != null) EditorGUILayout.HelpBox(captureMessage, MessageType.Info);

        // ペインの高さ: ウィンドウ高さから上部の注意書きと下部フッターの分を引く。
        // 見積もりは大きめに取り、フッターが画面外へ押し出されないようにする。
        float topReserve = 12f + ((playing || noScene) ? 58f : 0f) + (captureMessage != null ? 42f : 0f);
        float paneH = Mathf.Max(240f, position.height - topReserve - 118f); // v52: フッターに行が増えた分を予約

        EditorGUILayout.BeginHorizontal();
        DrawPartTree(paneH);
        DrawCenterPane(paneH);
        DrawPropertyPane(paneH);
        EditorGUILayout.EndHorizontal();

        DrawFooter();
    }

    // 左ペイン: 部品一覧（階層表示）。Parts のインデックスと対応させる。
    // 会話画面（立ち絵／吹き出し、その子として名前・セリフ）、発言パネル、
    // 単語パレット、評価カード、上部バー、共通。
    private void DrawPartTree(float paneH)
    {
        EditorGUILayout.BeginVertical(GUILayout.Width(180f));
        EditorGUILayout.LabelField("部品一覧", EditorStyles.boldLabel);
        listHoverPart = -1; listHoverText = 0; // v57: 行ホバーは描画のたびに算出し直す
        scrollLeft = EditorGUILayout.BeginScrollView(scrollLeft, GUILayout.Height(Mathf.Max(120f, paneH - 24f)));
        try // v53: 内容で例外が起きても EndScrollView を必ず実行する（GUIClip 不均衡の防止）
        {
            EditorGUILayout.LabelField("会話画面", EditorStyles.boldLabel);
            TreeRow(1, "立ち絵", 1);
            TreeRow(1, "吹き出し", 0);
            TreeTextRow(2, "名前テキスト", 1); // v55: 個別に選んで、プレビューで直接ドラッグできる
            TreeTextRow(2, "セリフテキスト", 2);
            TreeRow(0, "発言パネル", 3);
            TreeRow(0, "単語パレット", 4);
            TreeRow(0, "評価カード", 5);
            TreeRow(0, "上部バー", 2);
            TreeRow(0, "共通", 6);
            EditorGUILayout.Space(10f);
            DrawProfileSection(); // v52: 設定プロファイル（部品一覧とは区切って下部に置く）
        }
        finally { EditorGUILayout.EndScrollView(); }
        EditorGUILayout.EndVertical();
    }

    private void TreeRow(int indent, string label, int partIndex)
    {
        var part = Parts[partIndex];
        bool locked = part.lockField != null && GetBool(working, part.lockField);
        bool sel = selectedPart == partIndex && !(partIndex == 0 && selectedText != 0);
        string text = (sel ? "▶ " : "　 ")
            + new string('　', indent) + label
            + (locked ? "（ロック中）" : "");
        if (GUILayout.Button(text))
        {
            selectedPart = partIndex;
            selectedText = 0;
            Repaint();
        }
        // v57: 行にマウスが乗っていたら、プレビュー側でもその部品を強調する
        if (Event.current != null)
        {
            var rowRect = GUILayoutUtility.GetLastRect();
            if (rowRect.Contains(Event.current.mousePosition)
                && (listHoverPart != partIndex || listHoverText != 0))
            {
                listHoverPart = partIndex;
                listHoverText = 0;
                if (Event.current.type == EventType.MouseMove) Repaint();
            }
        }
    }

    // v55: 吹き出し配下のテキスト行（名前／セリフ）。選ぶと吹き出し部品の
    // プロパティを出しつつ、そのテキストをプレビューで掴める状態にする。
    private void TreeTextRow(int indent, string label, int textKind)
    {
        bool locked = GetBool(working, "bubbleLocked");
        bool sel = selectedPart == 0 && selectedText == textKind;
        string text = (sel ? "▶ " : "　 ") + new string('　', indent) + label
            + (locked ? "（ロック中）" : "");
        if (GUILayout.Button(text))
        {
            selectedPart = 0;
            selectedText = textKind;
            Repaint();
        }
        // v57: テキスト行のホバーでも、プレビュー側の対応テキストを強調する
        if (Event.current != null)
        {
            var rowRect = GUILayoutUtility.GetLastRect();
            if (rowRect.Contains(Event.current.mousePosition)
                && (listHoverPart != 0 || listHoverText != textKind))
            {
                listHoverPart = 0;
                listHoverText = textKind;
                if (Event.current.type == EventType.MouseMove) Repaint();
            }
        }
    }

    // ---------- 設定プロファイル（v52） ----------

    // プロファイルは UiSettings の別アセットとして Assets/Settings/Profiles に
    // 置く（Resources の外。ゲーム側の Resources.Load とは無関係）。
    // このフォルダは .gitignore 対象で、プロファイルは各自のローカル保存物。
    private const string ProfileDir = "Assets/Settings/Profiles";

    private void DrawProfileSection()
    {
        EditorGUILayout.LabelField("プロファイル", EditorStyles.boldLabel);
        profileName = EditorGUILayout.TextField("名前", profileName);
        if (GUILayout.Button("プロファイルとして保存")) SaveProfile();
        EditorGUILayout.Space(4f);
        var paths = GetProfilePaths();
        if (paths.Count == 0)
        {
            EditorGUILayout.LabelField("（保存済みプロファイルなし）");
            return;
        }
        foreach (var path in paths)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            EditorGUILayout.LabelField(name);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("読み込み")) LoadProfile(path);
            if (GUILayout.Button("削除")) DeleteProfile(path, name);
            EditorGUILayout.EndHorizontal();
        }
    }

    private List<string> GetProfilePaths()
    {
        if (profilePaths != null) return profilePaths;
        profilePaths = new List<string>();
        if (AssetDatabase.IsValidFolder(ProfileDir))
        {
            foreach (var guid in AssetDatabase.FindAssets("t:UiSettings", new[] { ProfileDir }))
            {
                var p = AssetDatabase.GUIDToAssetPath(guid);
                if (!string.IsNullOrEmpty(p)) profilePaths.Add(p);
            }
            profilePaths.Sort();
        }
        return profilePaths;
    }

    private static void EnsureProfileFolder()
    {
        if (AssetDatabase.IsValidFolder(ProfileDir)) return;
        if (!AssetDatabase.IsValidFolder("Assets/Settings"))
            AssetDatabase.CreateFolder("Assets", "Settings");
        AssetDatabase.CreateFolder("Assets/Settings", "Profiles");
    }

    // ファイル名に使えない文字を取り除く（空になったら保存しない）。
    private static string SanitizeProfileName(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        var sb = new System.Text.StringBuilder();
        var invalid = Path.GetInvalidFileNameChars();
        foreach (char c in raw.Trim())
        {
            if (c == '/' || c == '\\') continue;
            if (Array.IndexOf(invalid, c) >= 0) continue;
            sb.Append(c);
        }
        return sb.ToString().Trim();
    }

    private void SaveProfile()
    {
        string name = SanitizeProfileName(profileName);
        if (string.IsNullOrEmpty(name))
        {
            EditorUtility.DisplayDialog("プロファイルの保存",
                "プロファイル名を入力してください（ファイル名に使えない文字だけの名前は使えません）。", "OK");
            return;
        }
        workingSO.ApplyModifiedProperties();
        EnsureProfileFolder();
        string path = ProfileDir + "/" + name + ".asset";
        var existing = AssetDatabase.LoadAssetAtPath<UiSettings>(path);
        if (existing != null)
        {
            if (!EditorUtility.DisplayDialog("プロファイルの保存",
                    "同じ名前のプロファイル「" + name + "」が既にあります。上書きしますか？",
                    "上書きする", "キャンセル"))
                return;
            EditorUtility.CopySerialized(working, existing);
            EditorUtility.SetDirty(existing);
        }
        else
        {
            var inst = ScriptableObject.CreateInstance<UiSettings>();
            EditorUtility.CopySerialized(working, inst);
            AssetDatabase.CreateAsset(inst, path);
        }
        AssetDatabase.SaveAssets();
        profilePaths = null;
        captureMessage = "プロファイル「" + name + "」を保存しました。";
        Repaint();
    }

    // 読み込みは作業コピーへのコピーまで。アセット本体への確定は
    // 従来通り「設定を保存」で行う（2段階を維持）。
    private void LoadProfile(string path)
    {
        var prof = AssetDatabase.LoadAssetAtPath<UiSettings>(path);
        if (prof == null) return;
        RecordUndo("プロファイルの読み込み");
        EditorUtility.CopySerialized(prof, working);
        workingSO.Update();
        captureMessage = "プロファイル「" + Path.GetFileNameWithoutExtension(path) +
            "」を読み込みました。「設定を保存」でアセットへ確定します。";
        OnWorkingChanged();
    }

    private void DeleteProfile(string path, string name)
    {
        if (!EditorUtility.DisplayDialog("プロファイルの削除",
                "プロファイル「" + name + "」を削除しますか？", "削除する", "キャンセル"))
            return;
        AssetDatabase.DeleteAsset(path);
        profilePaths = null;
        Repaint();
    }

    // 右ペイン: 選択中部品のプロパティ（内部スクロール）。
    // 先頭に現在の矩形（設計座標）を読み取り専用で出し、その下に項目、
    // 最下部にレイアウト検証を置く。
    private void DrawPropertyPane(float paneH)
    {
        var part = Parts[selectedPart];
        scrollRight = EditorGUILayout.BeginScrollView(scrollRight,
            GUILayout.Width(316f), GUILayout.Height(paneH));
        try // v53: 内容で例外が起きても EndScrollView を必ず実行する（同上）
        {
            EditorGUILayout.LabelField(part.tabName, EditorStyles.boldLabel);
            if (selectedText != 0 && selectedPart == 0)
                EditorGUILayout.HelpBox("選択中： " + (selectedText == 1 ? "名前テキスト" : "セリフテキスト") +
                    "。下の吹き出しの項目のうち、対応する位置オフセットと専用色がこのテキストの設定です。" +
                    "プレビューでは文字を直接ドラッグしても調整できます。", MessageType.None);
            DrawCurrentRect(part);
            DrawAlignSection(part);
            DrawPart(part);
            DrawValidation();
        }
        finally { EditorGUILayout.EndScrollView(); }
    }

    // 選択中部品の現在の矩形（参照解像度での設計座標）を読み取り専用で表示する。
    private void DrawCurrentRect(PartDef part)
    {
        if (part.isCommon)
        {
            EditorGUILayout.LabelField("現在の矩形： なし（全体設定）");
            return;
        }
        var s = working;
        var p = FindPvPart(ComputePvParts(s, s.referenceWidth, s.referenceHeight), selectedPart);
        if (p == null)
        {
            EditorGUILayout.LabelField("現在の矩形： なし");
            return;
        }
        if (selectedText != 0 && p.hasTextRects)
        {
            var tr = selectedText == 1 ? p.nameRect : p.dlgRect;
            string tfx = selectedText == 1 ? "nameOffsetX" : "dialogueOffsetX";
            string tfy = selectedText == 1 ? "nameOffsetY" : "dialogueOffsetY";
            EditorGUILayout.LabelField("現在の矩形（設計座標）", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("X： " + Mathf.RoundToInt(tr.x) + "　Y： " + Mathf.RoundToInt(tr.y) + "（吹き出し内の表示位置）");
            EditorGUILayout.LabelField("幅： " + Mathf.RoundToInt(tr.width) + "　高さ： " + Mathf.RoundToInt(tr.height) + "（自動計算）");
            EditorGUILayout.LabelField("オフセット： X " + Mathf.RoundToInt(GetFloat(s, tfx)) + " / Y " + Mathf.RoundToInt(GetFloat(s, tfy)));
            return;
        }
        EditorGUILayout.LabelField("現在の矩形（設計座標）", EditorStyles.boldLabel);
        string xs = p.xField != null ? Mathf.RoundToInt(GetFloat(s, p.xField)).ToString() : "0（固定）";
        string ys = p.yField != null ? Mathf.RoundToInt(GetFloat(s, p.yField)).ToString() : "0（固定）";
        EditorGUILayout.LabelField("X： " + xs + "　Y： " + ys);
        string ws = p.wField != null ? Mathf.RoundToInt(GetFloat(s, p.wField)).ToString() : "画面幅";
        string hs;
        if (p.hField != null) hs = Mathf.RoundToInt(GetFloat(s, p.hField)).ToString();
        else if (p.partIndex == 0) hs = "自動計算（サンプル文で約 " + Mathf.RoundToInt(p.rect.height) + "）";
        else hs = Mathf.RoundToInt(p.rect.height).ToString();
        EditorGUILayout.LabelField("幅： " + ws + "　高さ： " + hs);
    }

    // ---------- 整列（v55） ----------

    // 整列先の選択肢（表示名と、対応する PvPart.partIndex。-1 は画面全体）。
    private static readonly string[] AlignTargetNames =
        { "画面", "吹き出し", "立ち絵", "上部バー", "発言パネル", "単語パレット", "評価カード" };
    private static readonly int[] AlignTargetParts = { -1, 0, 1, 2, 3, 4, 5 };

    // 選択中部品を、画面または他の部品の端・中央へ揃える操作。
    // 結果は部品の直接項目（X/Y）へ数値で反映する。位置が自動計算の部品
    // （X/Y の項目を持たない）と、テキスト選択中は対象外として無効表示にする。
    private void DrawAlignSection(PartDef part)
    {
        if (part.isCommon) return;
        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("整列", EditorStyles.boldLabel);
        var s = working;
        float resW = Mathf.Max(100f, s.referenceWidth), resH = Mathf.Max(100f, s.referenceHeight);
        var pvParts = ComputePvParts(s, resW, resH);
        var sel = FindPvPart(pvParts, selectedPart);
        bool canX = sel != null && sel.xField != null && selectedText == 0;
        bool canY = sel != null && sel.yField != null && selectedText == 0;
        if (!canX && !canY)
        {
            EditorGUILayout.LabelField(selectedText != 0
                ? "テキストは整列の対象外です（ドラッグで調整してください）"
                : "この部品は位置が自動計算のため整列できません");
            return;
        }
        var options = new List<string>();
        var optionParts = new List<int>();
        for (int i = 0; i < AlignTargetNames.Length; i++)
        {
            if (AlignTargetParts[i] == selectedPart) continue; // 自分自身は除く
            options.Add(AlignTargetNames[i]);
            optionParts.Add(AlignTargetParts[i]);
        }
        if (alignTargetSel >= options.Count) alignTargetSel = 0;
        alignTargetSel = EditorGUILayout.Popup("整列先", alignTargetSel, options.ToArray());
        int targetPart = optionParts[alignTargetSel];
        var targetPv = targetPart >= 0 ? FindPvPart(pvParts, targetPart) : null;
        Rect target = targetPv != null ? targetPv.rect : new Rect(0f, 0f, resW, resH);

        EditorGUI.BeginDisabledGroup(!canX);
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("左端")) ApplyAlign(sel, target, 0);
        if (GUILayout.Button("水平中央")) ApplyAlign(sel, target, 1);
        if (GUILayout.Button("右端")) ApplyAlign(sel, target, 2);
        EditorGUILayout.EndHorizontal();
        EditorGUI.EndDisabledGroup();
        EditorGUI.BeginDisabledGroup(!canY);
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("上端")) ApplyAlign(sel, target, 3);
        if (GUILayout.Button("垂直中央")) ApplyAlign(sel, target, 4);
        if (GUILayout.Button("下端")) ApplyAlign(sel, target, 5);
        EditorGUILayout.EndHorizontal();
        EditorGUI.EndDisabledGroup();
    }

    // mode: 0=左端 1=水平中央 2=右端 3=上端 4=垂直中央 5=下端。
    // 矩形は参照解像度で計算しているため、そのまま設計座標として書き戻せる。
    private void ApplyAlign(PvPart sel, Rect target, int mode)
    {
        RecordUndo("整列");
        bool dirty = false;
        if (mode <= 2 && sel.xField != null)
        {
            float nx = mode == 0 ? target.x
                : mode == 1 ? target.x + (target.width - sel.rect.width) * 0.5f
                : target.xMax - sel.rect.width;
            dirty |= SetDragField(sel.xField, nx);
        }
        if (mode >= 3 && sel.yField != null)
        {
            float ny = mode == 3 ? target.y
                : mode == 4 ? target.y + (target.height - sel.rect.height) * 0.5f
                : target.yMax - sel.rect.height;
            dirty |= SetDragField(sel.yField, ny);
        }
        if (dirty)
        {
            workingSO.Update();
            captureMessage = null;
            OnWorkingChanged();
        }
    }

    private void DrawPart(PartDef part)
    {
        bool locked = false;
        if (part.lockField != null) locked = DrawLockRow(part);
        EditorGUI.BeginDisabledGroup(locked);
        foreach (var field in part.fields) DrawField(field);
        EditorGUI.EndDisabledGroup();
        if (part.note != null) EditorGUILayout.HelpBox(part.note, MessageType.Info);
    }

    private bool DrawLockRow(PartDef part)
    {
        var prop = workingSO.FindProperty(part.lockField);
        if (prop == null) return false; // v53: フィールドが見つからなければ描かずに素通りする
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("シーン側の個別変更を優先（ロック）", EditorStyles.label, GUILayout.Width(LabelWidth));
        EditorGUI.BeginChangeCheck();
        EditorGUILayout.PropertyField(prop, GUIContent.none);
        if (EditorGUI.EndChangeCheck())
        {
            RecordUndo("ロックの切り替え");
            workingSO.ApplyModifiedProperties();
            OnWorkingChanged();
        }
        EditorGUILayout.EndHorizontal();

        bool locked = GetBool(working, part.lockField);
        if (locked)
        {
            EditorGUILayout.HelpBox("ロック中：シーン側が優先されます。この部品には設定が適用されません。", MessageType.Info);
            if (GUILayout.Button("シーンの現在値を設定に取り込む")) CapturePart(part);
        }
        return locked;
    }

    private void DrawField(string fieldName)
    {
        var prop = workingSO.FindProperty(fieldName);
        if (prop == null) return;
        string label;
        if (!Labels.TryGetValue(fieldName, out label)) label = fieldName;
        var fi = typeof(UiSettings).GetField(fieldName);
        var range = fi != null ? Attribute.GetCustomAttribute(fi, typeof(RangeAttribute)) as RangeAttribute : null;

        EditorGUILayout.BeginHorizontal();
        var style = changedFields.Contains(fieldName) ? EditorStyles.boldLabel : EditorStyles.label;
        EditorGUILayout.LabelField(label, style, GUILayout.Width(LabelWidth));
        EditorGUI.BeginChangeCheck();
        if (range != null && prop.propertyType == SerializedPropertyType.Integer)
            EditorGUILayout.IntSlider(prop, Mathf.RoundToInt(range.min), Mathf.RoundToInt(range.max), GUIContent.none);
        else if (range != null && prop.propertyType == SerializedPropertyType.Float)
            EditorGUILayout.Slider(prop, range.min, range.max, GUIContent.none);
        else
            EditorGUILayout.PropertyField(prop, GUIContent.none);
        if (EditorGUI.EndChangeCheck())
        {
            RecordUndo("UI設定の変更");
            workingSO.ApplyModifiedProperties();
            captureMessage = null;
            OnWorkingChanged();
        }
        EditorGUILayout.EndHorizontal();
    }

    private void DrawFooter()
    {
        EditorGUILayout.Space(6f);
        if (changedFields.Count > 0)
            EditorGUILayout.LabelField("● 未保存の変更あり（" + changedFields.Count + "項目）", EditorStyles.boldLabel);
        else
            EditorGUILayout.LabelField("保存済みの内容と一致しています", EditorStyles.label);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("推奨値に戻す"))
        {
            if (EditorUtility.DisplayDialog("推奨値に戻す",
                    "全ての項目を推奨値（初期値）に戻します。保存するまでは確定しません。よろしいですか？",
                    "戻す", "キャンセル"))
                ResetToDefaults();
        }
        if (GUILayout.Button("編集を取り消す"))
        {
            if (changedFields.Count == 0 ||
                EditorUtility.DisplayDialog("編集を取り消す",
                    "未保存の変更を破棄して、保存済みの内容に戻します。よろしいですか？",
                    "取り消す", "キャンセル"))
                ReloadWorking();
        }
        if (GUILayout.Button("設定を保存")) SaveSettings();
        EditorGUILayout.EndHorizontal();
        // v52: Undo/Redo ボタン（履歴が無いときに押しても何も起きない）
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("元に戻す")) Undo.PerformUndo();
        if (GUILayout.Button("やり直す")) Undo.PerformRedo();
        EditorGUILayout.LabelField("Ctrl+Z / Ctrl+Y でも操作できます（作業コピーの編集のみ対象。保存は対象外）", EditorStyles.label);
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.LabelField("設定値から描いた予想図です。ゲームへの反映は再生開始時です。", EditorStyles.label);
    }

    // ---------- 中央プレビュー（v51: レイアウトエディター） ----------

    // 作業コピーの現在値だけから会話画面を描く。シーンの有無・再生状態には
    // 依存しない。座標は UiLayoutValidator と同じ設計座標系（参照解像度を
    // 左上原点とし、プレビュー解像度へは sx・sy・fs で換算する）。
    // 吹き出しの高さは MainGame.LayoutBubble と同じ組み立てでサンプル文の
    // 行数から見積もる（文字幅の係数は検証と同じ: 全角=fs×1.08、半角=fs×0.58、
    // 行高=fs×1.50）。

    internal const string PreviewNameSample = "リーリア";
    internal const string PreviewPersonalitySample = "とても嬉しそうにしています。";
    internal const string PreviewDialogueSample = "こんにちは。今日は森の奥で薬草を集めるのを、手伝ってくれませんか？";
    internal const string PreviewSentenceSample = "あなたと一緒に森を歩きたいです";

    // プレビュー上の1部品。rect はプレビュー解像度空間（resW×resH）の矩形。
    // xField 等はドラッグの反映先（設計座標の項目）。null の軸は操作できない。
    internal class PvPart
    {
        public int partIndex;
        public string name;
        public Rect rect;
        public bool locked;
        public string xField, yField, wField, hField;
        // v55: 吹き出し専用。名前・セリフの表示矩形（プレビュー解像度空間、
        // オフセット適用後）。テキストのマウス選択・ドラッグと PNG 出力に使う。
        public Rect nameRect, dlgRect;
        public bool hasTextRects;
    }

    private int previewRes = 0;      // 0=参照解像度 1=1920×1080 2=960×540
    private int zoomMode = 0;        // 0=フィット 1=50% 2=75% 3=100%
    private Vector2 pan = Vector2.zero;
    private bool centerPanRequest = true;
    private string statusText = "";
    private string dragInfo;

    private enum DragMode { None, Move, Resize, Pan, TextDrag } // v55: TextDrag を追加
    private DragMode dragMode = DragMode.None;
    private PvPart dragPartRef;
    private int dragEdx, dragEdy;                    // リサイズ方向（有効成分のみ）
    private Vector2 dragStartCp;                     // ドラッグ開始時のキャンバス座標
    private Vector2 dragStartMouse;
    private Vector2 dragStartPan;
    private float dragStartX, dragStartY, dragStartW, dragStartH; // 設計座標
    private int dragTextKind;                        // v55: テキストドラッグの対象（1=名前 2=セリフ）
    private float dragStartOffX, dragStartOffY;      // v55: テキストドラッグ開始時のオフセット
    private float dragSx = 1f, dragSy = 1f;

    private void GetPreviewRes(out float resW, out float resH)
    {
        if (previewRes == 1) { resW = 1920f; resH = 1080f; }
        else if (previewRes == 2) { resW = 960f; resH = 540f; }
        else { resW = Mathf.Max(100f, working.referenceWidth); resH = Mathf.Max(100f, working.referenceHeight); }
    }

    // 指定解像度での部品矩形を、描画順（奥→手前）で返す。
    internal List<PvPart> ComputePvParts(UiSettings s, float resW, float resH)
    {
        float refW = Mathf.Max(100f, s.referenceWidth), refH = Mathf.Max(100f, s.referenceHeight);
        float sx = resW / refW, sy = resH / refH, fs = Mathf.Min(sx, sy);
        var list = new List<PvPart>();
        list.Add(new PvPart
        {
            partIndex = 1, name = "立ち絵", locked = s.portraitLocked,
            rect = new Rect(s.portraitX * sx, s.portraitY * sy, s.portraitWidth * sx, s.portraitHeight * sy),
            xField = "portraitX", yField = "portraitY", wField = "portraitWidth", hField = "portraitHeight",
        });
        list.Add(new PvPart
        {
            partIndex = 2, name = "上部バー", locked = s.topBarLocked,
            rect = new Rect(0f, 0f, resW, s.topBarHeight * sy),
            hField = "topBarHeight",
        });
        list.Add(new PvPart
        {
            partIndex = 4, name = "単語パレット", locked = s.paletteLocked,
            rect = new Rect(s.paletteX * sx, s.paletteY * sy, s.paletteWidth * sx, s.paletteHeight * sy),
            xField = "paletteX", yField = "paletteY", wField = "paletteWidth", hField = "paletteHeight",
        });
        list.Add(new PvPart
        {
            partIndex = 5, name = "評価カード", locked = s.evalCardLocked,
            rect = new Rect(s.evalCardX * sx, s.evalCardY * sy, s.evalCardWidth * sx, s.evalCardHeight * sy),
            xField = "evalCardX", yField = "evalCardY", wField = "evalCardWidth", hField = "evalCardHeight",
        });
        list.Add(new PvPart
        {
            partIndex = 3, name = "発言パネル", locked = s.askPanelLocked,
            rect = new Rect(s.askPanelX * sx, s.askPanelY * sy, s.askPanelWidth * sx, s.askPanelHeight * sy),
            xField = "askPanelX", yField = "askPanelY", wField = "askPanelWidth", hField = "askPanelHeight",
        });
        float bubbleH, persH, dlgH;
        int persFs, dlgFs;
        PreviewBubbleLayout(s, sx, sy, fs, out bubbleH, out persH, out dlgH, out persFs, out dlgFs);
        // v55: 名前・セリフの表示矩形（DrawPvBubble の描画位置と同じ組み立て）
        float textBoxW = s.bubbleWidth * sx - 2f * s.bubblePadding * sx;
        float textX = (s.bubbleX + s.bubblePadding) * sx;
        float nameTopY = s.bubbleY * sy + s.bubbleTopPadding * sy;
        float dlgTopY = nameTopY + s.nameHeight * sy + 4f * sy + persH + 8f * sy;
        list.Add(new PvPart
        {
            partIndex = 0, name = "吹き出し", locked = s.bubbleLocked,
            rect = new Rect(s.bubbleX * sx, s.bubbleY * sy, s.bubbleWidth * sx, bubbleH),
            xField = "bubbleX", yField = "bubbleY", wField = "bubbleWidth",
            nameRect = new Rect(textX + s.nameOffsetX * sx, nameTopY + s.nameOffsetY * sy,
                textBoxW, s.nameHeight * sy),
            dlgRect = new Rect(textX + s.dialogueOffsetX * sx, dlgTopY + s.dialogueOffsetY * sy,
                textBoxW, dlgH),
            hasTextRects = true,
        });
        return list;
    }

    private static PvPart FindPvPart(List<PvPart> parts, int partIndex)
    {
        foreach (var p in parts) if (p.partIndex == partIndex) return p;
        return null;
    }

    // MainGame.LayoutBubble と同じ組み立てで、サンプル文のときの吹き出し高さと
    // 内側の各要素の高さ・フォントサイズを見積もる（プレビュー解像度空間）。
    // sx=sy=fs=1 のとき、従来（v49）の見積もりと一致する。
    internal static void PreviewBubbleLayout(UiSettings s, float sx, float sy, float fs,
        out float bubbleH, out float persH, out float dlgH, out int persFs, out int dlgFs)
    {
        float boxW = s.bubbleWidth * sx - 2f * s.bubblePadding * sx;
        int persLines;
        PreviewFitLines(PreviewPersonalitySample,
            Mathf.Max(1, Mathf.RoundToInt(s.personalityFontSize * fs)),
            Mathf.Max(1, Mathf.RoundToInt(s.personalityMinFontSize * fs)),
            boxW, 3, out persFs, out persLines);
        persH = Mathf.Max(30f * sy, persLines * persFs * 1.5f + 12f * sy);
        int dlgLines;
        int dlgMin = Mathf.Max(1, Mathf.RoundToInt(s.dialogueMinFontSize * fs));
        PreviewFitLines(PreviewDialogueSample,
            Mathf.Max(1, Mathf.RoundToInt(s.dialogueFontSize * fs)), dlgMin,
            boxW, 5, out dlgFs, out dlgLines);
        dlgH = Mathf.Max(44f * sy, dlgLines * dlgFs * 1.5f + 16f * sy);
        // 実行時と同じく、吹き出し全体が上限340px（解像度換算）を超える場合は
        // セリフのフォントを下げて見積もる
        while (dlgFs > dlgMin && BubbleTotal(s, sy, persH, dlgH) > 340f * sy)
        {
            dlgFs--;
            dlgLines = PreviewLines(PreviewDialogueSample, dlgFs, boxW);
            dlgH = Mathf.Max(44f * sy, dlgLines * dlgFs * 1.5f + 16f * sy);
        }
        bubbleH = BubbleTotal(s, sy, persH, dlgH);
    }

    private static float BubbleTotal(UiSettings s, float sy, float persH, float dlgH)
    {
        return s.bubbleTopPadding * sy + s.nameHeight * sy + 4f * sy + persH + 8f * sy
            + dlgH + 8f * sy + s.nextButtonHeight * sy + 20f * sy;
    }

    // UiLayoutValidator.ComputeSentenceHeight と同じ組み立てで、サンプル文の
    // ときの発言プレビューの高さを見積もる（プレビュー解像度空間）。
    internal static float PreviewSentenceHeight(UiSettings s, float sx, float sy, float fs)
    {
        float boxW = s.chipsAreaWidth * sx;
        int baseFs = Mathf.Max(1, Mathf.RoundToInt(s.sentenceFontSize * fs));
        int minFs = Mathf.Max(1, Mathf.RoundToInt(13f * fs));
        int useFs = minFs;
        for (int f = baseFs; f >= minFs; f--)
        {
            if (PreviewLines(PreviewSentenceSample, f, boxW) * f * 1.5f <= 3 * baseFs * 1.5f) { useFs = f; break; }
        }
        int lines = Mathf.Min(3, PreviewLines(PreviewSentenceSample, useFs, boxW));
        return Mathf.Max(46f * sy, lines * useFs * 1.5f + 12f * sy);
    }

    // v56: PreviewTextW と同じ見積もりだが、絵文字（サロゲートペア）を1文字分と
    // 数える。MainGame.TextWidthPxGlyphs と同じ考え方で、評価カードの数値の
    // 開始位置をプレビューでもゲームと同じ位置にする。
    private static float PreviewTextWGlyphs(string text, int fontSize)
    {
        if (string.IsNullOrEmpty(text)) return 0f;
        float w = 0f;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n') continue;
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                w += fontSize * 1.08f;
                i++;
                continue;
            }
            w += (text[i] < 128) ? fontSize * 0.58f : fontSize * 1.08f;
        }
        return w;
    }

    // UiLayoutValidator / MainGame.TextWidthPx と同じ文字幅の見積もり。
    private static float PreviewTextW(string text, int fontSize)
    {
        if (string.IsNullOrEmpty(text)) return 0f;
        float w = 0f;
        foreach (char c in text)
        {
            if (c == '\n') continue;
            w += (c < 128) ? fontSize * 0.58f : fontSize * 1.08f;
        }
        return w;
    }

    private static int PreviewLines(string text, int fontSize, float boxW)
    {
        if (string.IsNullOrEmpty(text) || boxW <= 0f) return 1;
        int lines = 0;
        foreach (string part in text.Split('\n'))
            lines += Mathf.Max(1, Mathf.CeilToInt(PreviewTextW(part, fontSize) / boxW));
        return Mathf.Max(1, lines);
    }

    private static void PreviewFitLines(string text, int baseSize, int minSize, float boxW,
        int maxLines, out int fontSize, out int lines)
    {
        for (int f = baseSize; f >= minSize; f--)
        {
            int n = PreviewLines(text, f, boxW);
            if (n <= maxLines) { fontSize = f; lines = n; return; }
        }
        fontSize = minSize;
        lines = PreviewLines(text, minSize, boxW);
    }

    // ---------- PNG出力（v55） ----------

    // プレビューのゲーム画面部分だけを、選択中の表示解像度で PNG 保存する。
    // 描画は UiPngExporter（一時シーン＋カメラ方式）が行い、結果は
    // フッター上のメッセージ欄へ出す。再生中はボタン側で無効化している。
    private void ExportPreviewPng(UiSettings s, string whichLabel)
    {
        if (s == null) return;
        float resW, resH;
        GetPreviewRes(out resW, out resH);
        string defaultName = "ui_preview_" + (s == working ? "working" : "saved") +
            "_" + Mathf.RoundToInt(resW) + "x" + Mathf.RoundToInt(resH) + ".png";
        string path = EditorUtility.SaveFilePanel("プレビューを PNG で保存", "", defaultName, "png");
        if (string.IsNullOrEmpty(path)) return;
        string error;
        if (UiPngExporter.Export(this, s, PreviewFontFor(s), bgTex, portraitTex, panelTex,
                resW, resH, path, out error))
        {
            captureMessage = "PNGを出力しました（" + whichLabel + "、" +
                Mathf.RoundToInt(resW) + "×" + Mathf.RoundToInt(resH) + "）: " + path;
        }
        else
        {
            captureMessage = "PNG出力に失敗しました: " + error;
        }
        Repaint();
    }

    // 指定した設定に対するプレビュー用フォント（全体フォント優先、無ければ同梱フォント）。
    private Font PreviewFontFor(UiSettings s)
    {
        return s != null && s.baseFont != null ? s.baseFont : fallbackFont;
    }

    // ---------- 中央ペイン ----------

    private void DrawCenterPane(float paneH)
    {
        EditorGUILayout.BeginVertical();
        // ツール列: 解像度切替とズーム切替
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("解像度", GUILayout.Width(42f));
        string refLabel = working.referenceWidth + "×" + working.referenceHeight;
        if (GUILayout.Button((previewRes == 0 ? "✓ " : "") + refLabel)) { previewRes = 0; centerPanRequest = true; }
        if (GUILayout.Button((previewRes == 1 ? "✓ " : "") + "1920×1080")) { previewRes = 1; centerPanRequest = true; }
        if (GUILayout.Button((previewRes == 2 ? "✓ " : "") + "960×540")) { previewRes = 2; centerPanRequest = true; }
        EditorGUILayout.LabelField("ズーム", GUILayout.Width(38f));
        if (GUILayout.Button((zoomMode == 0 ? "✓ " : "") + "フィット")) { zoomMode = 0; centerPanRequest = true; }
        if (GUILayout.Button((zoomMode == 1 ? "✓ " : "") + "50%")) { zoomMode = 1; centerPanRequest = true; }
        if (GUILayout.Button((zoomMode == 2 ? "✓ " : "") + "75%")) { zoomMode = 2; centerPanRequest = true; }
        if (GUILayout.Button((zoomMode == 3 ? "✓ " : "") + "100%")) { zoomMode = 3; centerPanRequest = true; }
        if (GUILayout.Button((compareMode ? "✓ " : "") + "比較")) { compareMode = !compareMode; Repaint(); } // v52
        EditorGUILayout.EndHorizontal();

        // v55: 第2ツール列（PNG出力・グリッド・吸着）
        EditorGUILayout.BeginHorizontal();
        EditorGUI.BeginDisabledGroup(EditorApplication.isPlaying);
        if (GUILayout.Button("PNG出力（編集中）")) ExportPreviewPng(working, "編集中");
        if (GUILayout.Button("PNG出力（保存済み）")) ExportPreviewPng(settings, "保存済み");
        EditorGUI.EndDisabledGroup();
        if (GUILayout.Button((gridMode ? "✓ " : "") + "グリッド")) { gridMode = !gridMode; Repaint(); }
        EditorGUILayout.LabelField("間隔", GUILayout.Width(30f));
        if (GUILayout.Button((gridStep == 8 ? "✓ " : "") + "8")) { gridStep = 8; Repaint(); }
        if (GUILayout.Button((gridStep == 16 ? "✓ " : "") + "16")) { gridStep = 16; Repaint(); }
        if (GUILayout.Button((gridStep == 32 ? "✓ " : "") + "32")) { gridStep = 32; Repaint(); }
        if (GUILayout.Button((snapMode ? "✓ " : "") + "吸着")) { snapMode = !snapMode; Repaint(); }
        // v59: 部品名タグの表示切替と大きさ（ゲームデータではないため EditorPrefs に保存）
        if (GUILayout.Button((tagVisible ? "✓ " : "") + "タグ")) { tagVisible = !tagVisible; EditorPrefs.SetBool(TagVisibleKey, tagVisible); Repaint(); }
        EditorGUI.BeginDisabledGroup(!tagVisible);
        EditorGUILayout.LabelField("大きさ", GUILayout.Width(36f));
        if (GUILayout.Button((tagSizeSel == 0 ? "✓ " : "") + "小")) { tagSizeSel = 0; EditorPrefs.SetInt(TagSizeKey, 0); Repaint(); }
        if (GUILayout.Button((tagSizeSel == 1 ? "✓ " : "") + "中")) { tagSizeSel = 1; EditorPrefs.SetInt(TagSizeKey, 1); Repaint(); }
        if (GUILayout.Button((tagSizeSel == 2 ? "✓ " : "") + "大")) { tagSizeSel = 2; EditorPrefs.SetInt(TagSizeKey, 2); Repaint(); }
        EditorGUI.EndDisabledGroup();
        EditorGUILayout.EndHorizontal();

        float areaH = Mathf.Max(120f, paneH - (compareMode ? 166f : 144f)); // v55: 第2ツール列ぶんを差し引く
        var area = EditorGUILayout.GetControlRect(false, areaH);
        DrawPreviewArea(area);

        EditorGUILayout.LabelField(statusText);
        if (compareMode)
            EditorGUILayout.LabelField("比較表示中： 灰色の破線枠＝保存済みの設定、色付きの部品＝編集中の設定");
        EditorGUILayout.HelpBox("操作： プレビュー上の部品をクリックで選択、ドラッグで移動、隅・辺の四角（ハンドル）でサイズ変更、右ドラッグで画面をパンできます。マウスを乗せた部品や文字は水色の枠で強調され、ステータス行にも「ホバー中」と名前が出ます（左の部品一覧の行に乗せても連動します）。名前・セリフの文字は直接ドラッグすると位置オフセットを調整できます。「吸着」を ON にすると、ドラッグした値がグリッド間隔に吸着します。各部品の名前タグは「タグ」で表示を切り替え、「大きさ」で文字の大きさを変更できます（この設定はこのPCのエディタ内にだけ保存されます）。解像度はプレビュー確認用で、設定の参照解像度は変わりません。", MessageType.None);
        EditorGUILayout.EndVertical();
    }

    // プレビューの表示変換（現在のフレームの値）。描画とマウス処理で共有する。
    private Vector2 pvPan;
    private float pvScale = 1f, pvSx = 1f, pvSy = 1f, pvFs = 1f;
    private List<PvPart> pvParts; // v60: 描画中の部品一覧（タグの重なり判定用）
    private readonly List<Rect> pvPlacedTags = new List<Rect>(); // v60: 配置済みタグの画面矩形

    // プレビュー解像度空間の矩形 → 画面（グループ内ローカル）座標への変換。
    private Rect LR(float x, float y, float w, float h)
    {
        return new Rect(pvPan.x + x * pvScale, pvPan.y + y * pvScale, w * pvScale, h * pvScale);
    }

    private Rect LR(Rect r) { return LR(r.x, r.y, r.width, r.height); }

    private void DrawPreviewArea(Rect area)
    {
        var s = working;
        float resW, resH;
        GetPreviewRes(out resW, out resH);
        float refW = Mathf.Max(100f, s.referenceWidth), refH = Mathf.Max(100f, s.referenceHeight);
        float sx = resW / refW, sy = resH / refH, fs = Mathf.Min(sx, sy);
        float scale = zoomMode == 0
            ? Mathf.Min(area.width / resW, area.height / resH)
            : (zoomMode == 1 ? 0.5f : zoomMode == 2 ? 0.75f : 1f);
        scale = Mathf.Max(0.05f, scale);
        var centered = new Vector2((area.width - resW * scale) * 0.5f, (area.height - resH * scale) * 0.5f);
        if (centerPanRequest) { pan = centered; centerPanRequest = false; }
        Vector2 panEff = zoomMode == 0 ? centered : ClampPan(pan, area, resW, resH, scale);
        pvPan = panEff; pvScale = scale; pvSx = sx; pvSy = sy; pvFs = fs;

        var parts = ComputePvParts(working, resW, resH);
        pvParts = parts; // v60: タグ配置の重なり判定に使う
        pvPlacedTags.Clear();
        HandlePreviewMouse(area, parts, panEff, scale, sx, sy);
        UpdateEffectiveHover(); // v57

        // ----- 描画（グループ内でクリップし、他ペインへはみ出さない） -----
        var border = new Color(0.30f, 0.30f, 0.30f);
        var ink = new Color(0.22f, 0.18f, 0.14f);
        var white = new Color(0.96f, 0.96f, 0.96f);
        GUI.BeginGroup(area);
        try // v53: 描画中に例外が起きても EndGroup を必ず実行する（GUIClip 不均衡の防止）
        {
            // キャンバス（背景は実物テクスチャ。無ければ単色）
            var canvas = new Rect(panEff.x, panEff.y, resW * scale, resH * scale);
            if (bgTex != null) GUI.DrawTexture(canvas, bgTex, ScaleMode.ScaleAndCrop);
            else EditorGUI.DrawRect(canvas, new Color(0.66f, 0.78f, 0.90f));
            PvFrame(canvas, border, 1f);
            if (gridMode) DrawGrid(canvas, scale); // v55

            foreach (var p in parts) DrawPvPart(p, border, ink, white);
            if (compareMode) DrawSavedOverlay(resW, resH); // v52: 保存済み設定の枠を重ねる
            DrawHoverOverlay(parts); // v57: ホバー強調（選択枠より下に描く）
            DrawSelectionOverlay(parts);
        }
        finally { GUI.EndGroup(); }

        DrawHoverCursors(parts, area); // v57: カーソル表示の補助
        UpdateStatusText(parts);
    }

    // v55: グリッド線（キャンバスの中にだけ、設計単位の間隔で引く）。
    // 画面上で細かくなりすぎる間隔では描かない（線だらけで見えなくなるため）。
    private void DrawGrid(Rect canvas, float scale)
    {
        var col = new Color(1f, 1f, 1f, 0.16f);
        float stepX = gridStep * pvSx * scale, stepY = gridStep * pvSy * scale;
        if (stepX < 3f || stepY < 3f) return;
        for (float x = canvas.x + stepX; x < canvas.xMax - 0.5f; x += stepX)
            EditorGUI.DrawRect(new Rect(x, canvas.y, 1f, canvas.height), col);
        for (float y = canvas.y + stepY; y < canvas.yMax - 0.5f; y += stepY)
            EditorGUI.DrawRect(new Rect(canvas.x, y, canvas.width, 1f), col);
    }

    // v57: 実効ホバーの決定。ドラッグ中はドラッグ対象を維持し、それ以外は
    // プレビュー内ホバーを優先し、プレビュー外では左ペインの行ホバーを使う。
    private void UpdateEffectiveHover()
    {
        if (dragMode == DragMode.Move || dragMode == DragMode.Resize)
        {
            hoverPart = dragPartRef != null ? dragPartRef.partIndex : -1;
            hoverText = 0;
        }
        else if (dragMode == DragMode.TextDrag)
        {
            hoverPart = 0;
            hoverText = dragTextKind;
        }
        else if (pvHoverValid)
        {
            hoverPart = pvHoverPart;
            hoverText = pvHoverText;
        }
        else if (listHoverPart >= 0)
        {
            hoverPart = listHoverPart;
            hoverText = listHoverText;
        }
        else
        {
            hoverPart = -1;
            hoverText = 0;
        }
    }

    // v57: ホバー強調。選択中（オレンジの太枠）とは区別するため、明るい水色の
    // 細枠＋薄い色重ねで示す。ロック中の部品は灰色にする。選択中と同じ対象の
    // ときは描かない（選択枠だけが残り、どちらを編集中かはステータスでも分かる）。
    private void DrawHoverOverlay(List<PvPart> parts)
    {
        if (hoverPart < 0) return;
        if (hoverPart == selectedPart && hoverText == selectedText) return;
        var p = FindPvPart(parts, hoverPart);
        if (p == null) return;
        Rect target;
        if (hoverText != 0)
        {
            if (!p.hasTextRects) return;
            target = hoverText == 1 ? p.nameRect : p.dlgRect;
        }
        else target = p.rect;
        var r = LR(target);
        if (p.locked)
        {
            EditorGUI.DrawRect(r, new Color(0.55f, 0.55f, 0.55f, 0.20f));
            PvFrame(r, new Color(0.55f, 0.55f, 0.55f, 0.95f), 1.5f);
        }
        else
        {
            EditorGUI.DrawRect(r, new Color(0.35f, 0.75f, 1f, 0.16f));
            PvFrame(r, new Color(0.35f, 0.75f, 1f, 0.95f), 1.5f);
        }
    }

    // v57: カーソル表示の補助。ドラッグできる対象の上では移動カーソル、
    // 選択中部品のハンドルの上ではリサイズ方向のカーソルを出す。
    // 座標はグループ内ローカル（LR と同じ空間）からウィンドウ座標へ直す。
    private void DrawHoverCursors(List<PvPart> parts, Rect area)
    {
        var sel = FindPvPart(parts, selectedPart);
        if (sel != null && selectedText == 0 && !sel.locked)
        {
            foreach (var h in GetHandles(sel))
            {
                var c = HandleCenter(sel, h, pvPan, pvScale);
                var hr = new Rect(area.x + c.x - 7f, area.y + c.y - 7f, 14f, 14f);
                var cur = h.edx != 0 && h.edy != 0 ? MouseCursor.ResizeUpRight
                    : h.edx != 0 ? MouseCursor.SplitResizeLeftRight
                    : MouseCursor.SplitResizeUpDown;
                EditorGUIUtility.AddCursorRect(hr, cur);
            }
        }
        if (hoverPart < 0) return;
        var p = FindPvPart(parts, hoverPart);
        if (p == null || p.locked) return;
        Rect target;
        if (hoverText != 0)
        {
            if (!p.hasTextRects) return;
            target = hoverText == 1 ? p.nameRect : p.dlgRect;
        }
        else
        {
            if (p.xField == null && p.yField == null && p.wField == null && p.hField == null) return;
            target = p.rect;
        }
        var lr = LR(target);
        EditorGUIUtility.AddCursorRect(
            new Rect(area.x + lr.x, area.y + lr.y, lr.width, lr.height), MouseCursor.MoveArrow);
    }

    // v57: ホバー中の要素名（ステータス行の末尾に付ける）。選択中と同じ
    // 対象のとき、プレビューに矩形が無い部品（共通）のときは何も付けない。
    private string HoverStatusSuffix(List<PvPart> parts)
    {
        if (hoverPart < 0) return "";
        if (hoverPart == selectedPart && hoverText == selectedText) return "";
        var hp = FindPvPart(parts, hoverPart);
        if (hp == null) return "";
        string name = hoverText == 1 ? "名前テキスト（吹き出し内）"
            : hoverText == 2 ? "セリフテキスト（吹き出し内）" : hp.name;
        return "　ホバー中： " + name + (hp.locked ? "（ロック中）" : "");
    }

    private static Vector2 ClampPan(Vector2 p, Rect area, float resW, float resH, float scale)
    {
        p.x = Mathf.Clamp(p.x, -(resW * scale) + 80f, area.width - 80f);
        p.y = Mathf.Clamp(p.y, -(resH * scale) + 80f, area.height - 80f);
        return p;
    }

    private void UpdateStatusText(List<PvPart> parts)
    {
        if (dragMode != DragMode.None && dragInfo != null)
        {
            statusText = dragInfo;
            return;
        }
        if (selectedText != 0)
        {
            var bp = FindPvPart(parts, 0);
            if (bp != null && bp.hasTextRects)
            {
                var s2 = working;
                string tfx = selectedText == 1 ? "nameOffsetX" : "dialogueOffsetX";
                string tfy = selectedText == 1 ? "nameOffsetY" : "dialogueOffsetY";
                statusText = "選択中： " + (selectedText == 1 ? "名前テキスト" : "セリフテキスト") +
                    "（吹き出し内）　オフセット X " + Mathf.RoundToInt(GetFloat(s2, tfx)) +
                    " / Y " + Mathf.RoundToInt(GetFloat(s2, tfy)) + "（設計座標）"
                    + (bp.locked ? "　※ロック中のためドラッグできません" : "　ドラッグで位置を微調整できます")
                    + HoverStatusSuffix(parts); // v57
                return;
            }
        }
        var p = FindPvPart(parts, selectedPart);
        if (p == null)
        {
            statusText = "共通設定には矩形がありません。左の一覧か、プレビュー上の部品クリックで選べます。"
                + HoverStatusSuffix(parts); // v57
            return;
        }
        var s = working;
        string xs = p.xField != null ? Mathf.RoundToInt(GetFloat(s, p.xField)).ToString() : "0（固定）";
        string ys = p.yField != null ? Mathf.RoundToInt(GetFloat(s, p.yField)).ToString() : "0（固定）";
        string ws = p.wField != null ? Mathf.RoundToInt(GetFloat(s, p.wField)).ToString() : "画面幅";
        string hs = p.hField != null ? Mathf.RoundToInt(GetFloat(s, p.hField)).ToString() : "自動";
        statusText = "選択中： " + p.name + "　X " + xs + " / Y " + ys + " / 幅 " + ws + " / 高さ " + hs + "（設計座標）"
            + (p.locked ? "　※ロック中のためドラッグできません" : "")
            + HoverStatusSuffix(parts); // v57
    }

    // ---------- プレビューのマウス操作 ----------

    private void HandlePreviewMouse(Rect area, List<PvPart> parts, Vector2 panEff, float scale, float sx, float sy)
    {
        var e = Event.current;
        if (e == null) return;
        Vector2 mouse = e.mousePosition; // ウィンドウ座標
        int cid = GUIUtility.GetControlID(FocusType.Passive);

        // v57: ホバー対象の算出（全イベントで毎回行い、マウス移動へ即追従させる）。
        // 当たり判定はドラッグ開始と同じ規則を共用する（テキスト優先→部品を手前から）。
        {
            Vector2 hcp = (mouse - area.position - panEff) / scale; // プレビュー解像度座標
            int prevPart = pvHoverPart, prevText = pvHoverText;
            bool prevValid = pvHoverValid;
            pvHoverValid = area.Contains(mouse);
            if (pvHoverValid)
            {
                int tk = HitTextKind(FindPvPart(parts, 0), hcp);
                if (tk != 0) { pvHoverPart = 0; pvHoverText = tk; }
                else
                {
                    var hp = HitPartOnly(parts, hcp);
                    pvHoverPart = hp != null ? hp.partIndex : -1;
                    pvHoverText = 0;
                }
            }
            else { pvHoverPart = -1; pvHoverText = 0; }
            if (e.type == EventType.MouseMove
                && (pvHoverPart != prevPart || pvHoverText != prevText || pvHoverValid != prevValid))
                Repaint();
        }

        if (e.type == EventType.MouseDown && area.Contains(mouse))
        {
            Vector2 cp = (mouse - area.position - panEff) / scale; // プレビュー解像度座標
            if (e.button == 1 || e.button == 2)
            {
                dragMode = DragMode.Pan;
                dragStartMouse = mouse; dragStartPan = panEff;
                GUIUtility.hotControl = cid;
                e.Use();
                return;
            }
            if (e.button != 0) return;

            // v55: 名前・セリフのテキストを、吹き出し本体より先に当てる。
            // v57: 判定はホバー判定と共用の HitTextKind を使う（規則は従来通り）。
            var bubblePv = FindPvPart(parts, 0);
            int kind = HitTextKind(bubblePv, cp);
            if (kind != 0)
            {
                selectedPart = 0;
                selectedText = kind;
                if (!bubblePv.locked)
                {
                    dragMode = DragMode.TextDrag;
                    dragPartRef = bubblePv;
                    dragTextKind = kind;
                    dragStartCp = cp;
                    CaptureTextDragStart(kind, sx, sy);
                    RecordUndo("テキスト位置の調整"); // v52: ドラッグ開始時に1回だけ記録する
                    GUIUtility.hotControl = cid;
                }
                e.Use();
                Repaint();
                return;
            }

            bool started = false;
            var sel = FindPvPart(parts, selectedPart);
            if (sel != null && !sel.locked)
            {
                int edx, edy;
                if (HitHandle(sel, area, panEff, scale, mouse, out edx, out edy))
                {
                    dragMode = DragMode.Resize;
                    dragPartRef = sel; dragEdx = edx; dragEdy = edy;
                    dragStartCp = cp; CaptureDragStart(sel, sx, sy);
                    RecordUndo("サイズ変更"); // v52: ドラッグ開始時に1回だけ記録する
                    GUIUtility.hotControl = cid;
                    started = true;
                }
            }
            if (!started)
            {
                // 手前の部品から当てる（描画順の逆。v57: ホバー判定と共用）
                var hit = HitPartOnly(parts, cp);
                if (hit != null)
                {
                    selectedPart = hit.partIndex;
                    selectedText = 0; // v55: 部品本体を選んだらテキスト選択は解除する
                    if (!hit.locked && (hit.xField != null || hit.yField != null))
                    {
                        dragMode = DragMode.Move;
                        dragPartRef = hit;
                        dragStartCp = cp; CaptureDragStart(hit, sx, sy);
                        RecordUndo("移動"); // v52: ドラッグ開始時に1回だけ記録する
                        GUIUtility.hotControl = cid;
                    }
                    started = true;
                }
            }
            if (!started)
            {
                // 空き地の左ドラッグもパンにする
                dragMode = DragMode.Pan;
                dragStartMouse = mouse; dragStartPan = panEff;
                GUIUtility.hotControl = cid;
            }
            e.Use();
            Repaint();
        }
        else if (e.type == EventType.MouseDrag && GUIUtility.hotControl == cid && dragMode != DragMode.None)
        {
            if (dragMode == DragMode.Pan)
            {
                if (zoomMode != 0) pan = dragStartPan + (mouse - dragStartMouse);
            }
            else
            {
                Vector2 cp = (mouse - area.position - panEff) / scale;
                ApplyDrag(cp);
            }
            e.Use();
            Repaint();
        }
        else if (e.type == EventType.MouseUp && GUIUtility.hotControl == cid && dragMode != DragMode.None)
        {
            dragMode = DragMode.None;
            dragPartRef = null;
            dragInfo = null;
            GUIUtility.hotControl = 0;
            e.Use();
            Repaint();
        }
    }

    // v57: 吹き出しのテキスト当たり判定（セリフ→名前の順。セリフは名前より
    // 後に描かれて上に重なるため先に当てる）。ドラッグ開始判定（v55）と
    // ホバー判定で共用し、規則を二重化しない。
    private static int HitTextKind(PvPart bubblePv, Vector2 cp)
    {
        if (bubblePv == null || !bubblePv.hasTextRects) return 0;
        if (bubblePv.dlgRect.Contains(cp)) return 2;
        if (bubblePv.nameRect.Contains(cp)) return 1;
        return 0;
    }

    // v57: 部品本体の当たり判定（描画順の逆＝手前から）。ドラッグ開始判定と
    // ホバー判定で共用する。
    private static PvPart HitPartOnly(List<PvPart> parts, Vector2 cp)
    {
        for (int i = parts.Count - 1; i >= 0; i--)
            if (parts[i].rect.Contains(cp)) return parts[i];
        return null;
    }

    private void CaptureDragStart(PvPart p, float sx, float sy)
    {
        dragSx = sx; dragSy = sy;
        dragStartX = p.xField != null ? GetFloat(working, p.xField) : p.rect.x / sx;
        dragStartY = p.yField != null ? GetFloat(working, p.yField) : p.rect.y / sy;
        dragStartW = p.wField != null ? GetFloat(working, p.wField) : p.rect.width / sx;
        dragStartH = p.hField != null ? GetFloat(working, p.hField) : p.rect.height / sy;
        UpdateDragInfo(p);
    }

    // ドラッグ量（プレビュー解像度座標→設計座標）を反映先の項目へ書き戻す。
    // v55: 吸着が ON のとき、設計座標の値をグリッド間隔の倍数へ丸める。
    private float SnapDragValue(float v)
    {
        if (!snapMode || gridStep <= 0) return v;
        return Mathf.Round(v / gridStep) * gridStep;
    }

    private void CaptureTextDragStart(int kind, float sx, float sy)
    {
        dragSx = sx; dragSy = sy;
        dragStartOffX = GetFloat(working, kind == 1 ? "nameOffsetX" : "dialogueOffsetX");
        dragStartOffY = GetFloat(working, kind == 1 ? "nameOffsetY" : "dialogueOffsetY");
        UpdateTextDragInfo(kind);
    }

    private void UpdateTextDragInfo(int kind)
    {
        var s = working;
        dragInfo = "テキスト移動中： " + (kind == 1 ? "名前テキスト" : "セリフテキスト") +
            "　オフセット X " + Mathf.RoundToInt(GetFloat(s, kind == 1 ? "nameOffsetX" : "dialogueOffsetX")) +
            " / Y " + Mathf.RoundToInt(GetFloat(s, kind == 1 ? "nameOffsetY" : "dialogueOffsetY")) + "（設計座標）";
    }

    private void ApplyDrag(Vector2 cp)
    {
        var p = dragPartRef;
        if (p == null) return;
        float ddx = (cp.x - dragStartCp.x) / dragSx;
        float ddy = (cp.y - dragStartCp.y) / dragSy;
        // v55: テキストのドラッグは、対応するオフセット項目だけを動かす
        // （範囲は項目の Range と同じ -100〜100。吸着もここに効く）。
        if (dragMode == DragMode.TextDrag)
        {
            string tfx = dragTextKind == 1 ? "nameOffsetX" : "dialogueOffsetX";
            string tfy = dragTextKind == 1 ? "nameOffsetY" : "dialogueOffsetY";
            bool td = false;
            td |= SetDragField(tfx, SnapDragValue(Mathf.Clamp(dragStartOffX + ddx, -100f, 100f)));
            td |= SetDragField(tfy, SnapDragValue(Mathf.Clamp(dragStartOffY + ddy, -100f, 100f)));
            if (td)
            {
                workingSO.Update();
                OnWorkingChanged();
            }
            UpdateTextDragInfo(dragTextKind);
            return;
        }
        bool dirty = false;
        if (dragMode == DragMode.Move)
        {
            if (p.xField != null) dirty |= SetDragField(p.xField, SnapDragValue(dragStartX + ddx));
            if (p.yField != null) dirty |= SetDragField(p.yField, SnapDragValue(dragStartY + ddy));
        }
        else if (dragMode == DragMode.Resize)
        {
            float nx = dragStartX, ny = dragStartY, nw = dragStartW, nh = dragStartH;
            if (dragEdx < 0 && p.xField != null && p.wField != null) { nx = dragStartX + ddx; nw = dragStartW - ddx; }
            else if (dragEdx > 0 && p.wField != null) { nw = dragStartW + ddx; }
            if (dragEdy < 0)
            {
                if (p.yField != null && p.hField != null) { ny = dragStartY + ddy; nh = dragStartH - ddy; }
                else if (p.yField != null) { ny = dragStartY + ddy; } // 高さ自動の部品は上辺＝移動
            }
            else if (dragEdy > 0 && p.hField != null) { nh = dragStartH + ddy; }
            nx = SnapDragValue(nx); ny = SnapDragValue(ny); // v55: 吸着
            nw = SnapDragValue(nw); nh = SnapDragValue(nh);
            if (p.wField != null)
            {
                if (nw < 20f) { if (dragEdx < 0 && p.xField != null) nx = dragStartX + (dragStartW - 20f); nw = 20f; }
                dirty |= SetDragField(p.wField, nw);
            }
            if (p.hField != null)
            {
                if (nh < 10f) { if (dragEdy < 0 && p.yField != null) ny = dragStartY + (dragStartH - 10f); nh = 10f; }
                dirty |= SetDragField(p.hField, nh);
            }
            if (p.xField != null) dirty |= SetDragField(p.xField, nx);
            if (p.yField != null) dirty |= SetDragField(p.yField, ny);
        }
        if (dirty)
        {
            workingSO.Update();
            OnWorkingChanged();
        }
        UpdateDragInfo(p);
    }

    private bool SetDragField(string field, float value)
    {
        value = Mathf.Round(value);
        if (Mathf.Abs(GetFloat(working, field) - value) < 0.01f) return false;
        SetFloat(working, field, value);
        return true;
    }

    private void UpdateDragInfo(PvPart p)
    {
        var s = working;
        string xs = p.xField != null ? Mathf.RoundToInt(GetFloat(s, p.xField)).ToString() : "0（固定）";
        string ys = p.yField != null ? Mathf.RoundToInt(GetFloat(s, p.yField)).ToString() : "0（固定）";
        string ws = p.wField != null ? Mathf.RoundToInt(GetFloat(s, p.wField)).ToString() : "画面幅";
        string hs = p.hField != null ? Mathf.RoundToInt(GetFloat(s, p.hField)).ToString() : "自動";
        dragInfo = (dragMode == DragMode.Resize ? "サイズ変更中： " : "移動中： ")
            + p.name + "　X " + xs + " / Y " + ys + " / 幅 " + ws + " / 高さ " + hs + "（設計座標）";
    }

    // リサイズハンドル（隅・辺）。部品が持つ項目に応じて有効な方向だけを返す。
    // 返る edx/edy は「効く成分」だけに絞った方向（例: 上部バーの隅は下辺として扱う）。
    private struct HandleInfo { public float nx, ny; public int edx, edy; }

    private static List<HandleInfo> GetHandles(PvPart p)
    {
        var list = new List<HandleInfo>();
        if (p.locked) return list;
        float[] ns = { 0f, 0.5f, 1f };
        foreach (float nx in ns)
        {
            foreach (float ny in ns)
            {
                if (nx == 0.5f && ny == 0.5f) continue;
                int dx = nx == 0f ? -1 : nx == 1f ? 1 : 0;
                int dy = ny == 0f ? -1 : ny == 1f ? 1 : 0;
                int edx = 0, edy = 0;
                if (dx < 0 && p.xField != null && p.wField != null) edx = -1;
                else if (dx > 0 && p.wField != null) edx = 1;
                if (dy < 0 && p.yField != null) edy = -1;      // 高さ項目が無い部品では上辺＝移動
                else if (dy > 0 && p.hField != null) edy = 1;
                if (edx == 0 && edy == 0) continue;
                list.Add(new HandleInfo { nx = nx, ny = ny, edx = edx, edy = edy });
            }
        }
        return list;
    }

    private static Vector2 HandleCenter(PvPart p, HandleInfo h, Vector2 panEff, float scale)
    {
        return new Vector2(
            panEff.x + (p.rect.x + h.nx * p.rect.width) * scale,
            panEff.y + (p.rect.y + h.ny * p.rect.height) * scale);
    }

    private bool HitHandle(PvPart p, Rect area, Vector2 panEff, float scale, Vector2 mouse,
        out int edx, out int edy)
    {
        edx = 0; edy = 0;
        Vector2 local = mouse - area.position;
        foreach (var h in GetHandles(p))
        {
            var c = HandleCenter(p, h, panEff, scale);
            if (Mathf.Abs(local.x - c.x) <= 7f && Mathf.Abs(local.y - c.y) <= 7f)
            {
                edx = h.edx; edy = h.edy;
                return true;
            }
        }
        return false;
    }

    // 選択中部品の枠線とハンドルを描く。
    private void DrawSelectionOverlay(List<PvPart> parts)
    {
        var p = FindPvPart(parts, selectedPart);
        if (p == null) return;
        var accent = new Color(1f, 0.55f, 0.10f);
        // v55: テキスト選択中は、そのテキストの矩形だけを枠で示す
        // （幅・高さは自動計算のためハンドルは付けない）。
        if (selectedText != 0 && p.hasTextRects)
        {
            PvFrame(LR(selectedText == 1 ? p.nameRect : p.dlgRect), accent, 2.5f);
            return;
        }
        var sr = LR(p.rect);
        PvFrame(sr, accent, 2.5f);
        foreach (var h in GetHandles(p))
        {
            var c = HandleCenter(p, h, pvPan, pvScale);
            EditorGUI.DrawRect(new Rect(c.x - 4.5f, c.y - 4.5f, 9f, 9f), accent);
            EditorGUI.DrawRect(new Rect(c.x - 2.5f, c.y - 2.5f, 5f, 5f), Color.white);
        }
    }

    // 枠線だけの矩形（4辺を細い矩形で描く）。
    private static void PvFrame(Rect r, Color color, float thickness)
    {
        if (r.width < 2f || r.height < 2f) return;
        EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, thickness), color);
        EditorGUI.DrawRect(new Rect(r.x, r.yMax - thickness, r.width, thickness), color);
        EditorGUI.DrawRect(new Rect(r.x, r.y, thickness, r.height), color);
        EditorGUI.DrawRect(new Rect(r.xMax - thickness, r.y, thickness, r.height), color);
    }

    // v52: 比較表示。保存済み設定（settings）の部品矩形を、灰色の破線枠で
    // 編集中のプレビューへ重ねる。矩形計算は ComputePvParts を共用する。
    private void DrawSavedOverlay(float resW, float resH)
    {
        if (settings == null) return;
        var savedParts = ComputePvParts(settings, resW, resH);
        var gray = new Color(0.55f, 0.55f, 0.55f, 0.9f);
        foreach (var p in savedParts) PvDashedFrame(LR(p.rect), gray);
    }

    // 破線の枠線（比較表示の保存済み矩形用。通常の枠線と区別するためのもの）。
    private static void PvDashedFrame(Rect r, Color color)
    {
        if (r.width < 4f || r.height < 4f) return;
        const float dash = 6f, gap = 4f, t = 1.5f;
        for (float x = r.x; x < r.xMax; x += dash + gap)
        {
            float w = Mathf.Min(dash, r.xMax - x);
            EditorGUI.DrawRect(new Rect(x, r.y, w, t), color);
            EditorGUI.DrawRect(new Rect(x, r.yMax - t, w, t), color);
        }
        for (float y = r.y; y < r.yMax; y += dash + gap)
        {
            float h = Mathf.Min(dash, r.yMax - y);
            EditorGUI.DrawRect(new Rect(r.x, y, t, h), color);
            EditorGUI.DrawRect(new Rect(r.xMax - t, y, t, h), color);
        }
    }

    // ---------- プレビューの部品描画 ----------

    // 色は実行時（MainGame の生成色）に合わせる。ロック中の部品はグレーで描く。
    private void DrawPvPart(PvPart p, Color border, Color ink, Color white)
    {
        switch (p.partIndex)
        {
            case 1: DrawPvPortrait(p, border, ink); break;
            case 2: DrawPvTopBar(p, border, white); break;
            case 4: DrawPvPalette(p, border, ink); break;
            case 5: DrawPvEval(p, ink); break;
            case 3: DrawPvAsk(p, border, white); break;
            case 0: DrawPvBubble(p, border, ink, white); break;
        }
    }

    private void DrawPvPortrait(PvPart p, Color border, Color ink)
    {
        var s = working;
        var r = p.rect; // プレビュー解像度空間
        PvFrame(LR(r), new Color(border.r, border.g, border.b, 0.6f), 1f);
        if (portraitTex != null)
        {
            // 実行時（SetPortraitTex）と同じ: 幅上限と枠の高さで縮小し、枠の中央に置く
            float ts = Mathf.Min(s.portraitMaxWidth / portraitTex.width, s.portraitHeight / portraitTex.height);
            float dw = portraitTex.width * ts * pvSx, dh = portraitTex.height * ts * pvSy;
            var tr = new Rect(r.x + (r.width - dw) * 0.5f, r.y + (r.height - dh) * 0.5f, dw, dh);
            GUI.DrawTexture(LR(tr), portraitTex, ScaleMode.StretchToFill);
            PvTag(p, r, "立ち絵", p.locked, false, true);
        }
        else
        {
            PvBox(r, PvFill(p.locked, new Color(0.87f, 0.80f, 0.93f)), border);
            PvTag(p, r, "立ち絵", p.locked, false, true);
        }
    }

    private void DrawPvTopBar(PvPart p, Color border, Color white)
    {
        var s = working;
        PvPanel(p.rect, PvPanelColor(s.topBarPanelColorOverride, s.topBarPanelColor, new Color(0.05f, 0.06f, 0.12f, 0.95f)), p.locked);
        // タイトル（実行時と同じ文言・位置）。部品名ラベルはタイトルと重なるため置かない
        PvLabel(LR(new Rect(148f * pvSx, 14f * pvSy, 420f * pvSx, 26f * pvSy)),
            "ことばを紡ぐ恋愛シミュレーション",
            Mathf.Max(8, Mathf.RoundToInt(18f * pvFs * pvScale)), white, TextAnchor.UpperLeft, false);
        // マップボタン（左端）
        PvPanel(new Rect(16f * pvSx, 16f * pvSy, 120f * pvSx, 40f * pvSy), new Color(0.96f, 0.96f, 0.96f), p.locked);
        PvLabel(LR(new Rect(16f * pvSx, 16f * pvSy, 120f * pvSx, 40f * pvSy)),
            "マップ", Mathf.Max(8, Mathf.RoundToInt(15f * pvFs * pvScale)),
            new Color(0.22f, 0.18f, 0.14f), TextAnchor.MiddleCenter, false);
        // ステータスピル2つ＋思い出ボタン
        DrawPvPill(588f, "好感度", p.locked, white);
        DrawPvPill(836f, "面白さ", p.locked, white);
        PvPanel(new Rect(1084f * pvSx, 8f * pvSy, 96f * pvSx, 40f * pvSy), new Color(0.96f, 0.96f, 0.96f), p.locked);
        PvLabel(LR(new Rect(1084f * pvSx, 8f * pvSy, 96f * pvSx, 40f * pvSy)),
            "思い出", Mathf.Max(8, Mathf.RoundToInt(15f * pvFs * pvScale)),
            new Color(0.22f, 0.18f, 0.14f), TextAnchor.MiddleCenter, false);
    }

    private void DrawPvPill(float designX, string label, bool locked, Color white)
    {
        var s = working;
        var r = new Rect(designX * pvSx, 8f * pvSy, s.statusPillWidth * pvSx, s.statusPillHeight * pvSy);
        PvPanel(r, new Color(0.08f, 0.08f, 0.14f, 0.88f), locked);
        PvLabel(LR(new Rect(r.x + 10f * pvSx, r.y + 6f * pvSy, r.width - 20f * pvSx, 20f * pvSy)),
            label, Mathf.Max(8, Mathf.RoundToInt(s.statusFontSize * pvFs * pvScale)),
            white, TextAnchor.UpperLeft, false);
        // ゲージ（背景と中身。値はダミーで6割）
        var barBg = new Rect(r.x + 10f * pvSx, r.y + 30f * pvSy, r.width - 20f * pvSx, 6f * pvSy);
        EditorGUI.DrawRect(LR(barBg), new Color(0f, 0f, 0f, 0.45f));
        var barFill = new Rect(barBg.x, barBg.y, barBg.width * 0.6f, barBg.height);
        EditorGUI.DrawRect(LR(barFill), new Color(0.45f, 0.9f, 0.55f));
    }

    private void DrawPvBubble(PvPart p, Color border, Color ink, Color white)
    {
        var s = working;
        float bubbleH, persH, dlgH;
        int persFs, dlgFs;
        PreviewBubbleLayout(s, pvSx, pvSy, pvFs, out bubbleH, out persH, out dlgH, out persFs, out dlgFs);
        PvPanel(p.rect, PvPanelColor(s.bubblePanelColorOverride, s.bubblePanelColor, new Color(0.98f, 0.96f, 0.90f, 0.97f)), p.locked);
        float boxW = s.bubbleWidth * pvSx - 2f * s.bubblePadding * pvSx;
        float textX = (s.bubbleX + s.bubblePadding) * pvSx;
        float nameY = s.bubbleY * pvSy + s.bubbleTopPadding * pvSy;
        PvLabel(LR(new Rect(textX + s.nameOffsetX * pvSx, nameY + s.nameOffsetY * pvSy, boxW, s.nameHeight * pvSy)),
            PreviewNameSample, Mathf.Max(8, Mathf.RoundToInt(s.nameFontSize * pvFs * pvScale)),
            s.nameColorOverride ? s.nameTextColor : new Color(0.25f, 0.45f, 0.25f), TextAnchor.UpperLeft, true); // v54
        float persY = nameY + s.nameHeight * pvSy + 4f * pvSy;
        PvWrapText(LR(new Rect(textX + s.personalityOffsetX * pvSx, persY + s.personalityOffsetY * pvSy, boxW, persH)),
            PreviewPersonalitySample, Mathf.Max(8, Mathf.RoundToInt(persFs * pvScale)),
            new Color(0.32f, 0.28f, 0.22f)); // v59: 評価見出しオフセット
        float dlgY = persY + persH + 8f * pvSy;
        PvWrapText(LR(new Rect(textX + s.dialogueOffsetX * pvSx, dlgY + s.dialogueOffsetY * pvSy, boxW, dlgH)),
            PreviewDialogueSample, Mathf.Max(8, Mathf.RoundToInt(dlgFs * pvScale)),
            s.dialogueColorOverride ? s.dialogueTextColor : ink); // v54
        float nextX = (s.bubbleX + s.bubbleWidth - s.bubblePadding - s.nextButtonWidth) * pvSx;
        float nextY = s.bubbleY * pvSy + bubbleH - 12f * pvSy - s.nextButtonHeight * pvSy;
        var nextRect = new Rect(nextX, nextY, s.nextButtonWidth * pvSx, s.nextButtonHeight * pvSy);
        PvPanel(nextRect, white, p.locked);
        PvLabel(LR(nextRect), "つぎへ ▼", Mathf.Max(8, Mathf.RoundToInt(s.nextButtonFontSize * pvFs * pvScale)),
            ink, TextAnchor.MiddleCenter, false);
    }

    private void DrawPvAsk(PvPart p, Color border, Color white)
    {
        var s = working;
        var light = new Color(0.92f, 0.93f, 0.96f);
        PvPanel(p.rect, PvPanelColor(s.askPanelPanelColorOverride, s.askPanelPanelColor, new Color(0.10f, 0.11f, 0.18f, 0.96f)), p.locked);
        PvTag(p, p.rect, "発言パネル", p.locked, false, true);
        // チップ欄（パネル相対 +16,+38。検証の絶対座標 816,130 と等価）
        var chips = new Rect((s.askPanelX + 16f) * pvSx, (s.askPanelY + 38f) * pvSy,
            (s.chipsAreaWidth + 8f) * pvSx, (s.chipsAreaHeight + 8f) * pvSy);
        PvPanel(chips, new Color(0.17f, 0.19f, 0.30f, 0.95f), p.locked);
        PvTag(p, chips, "チップ欄", false, false, true);
        // 発言プレビュー（パネル相対 +16,+156）と発言ボタン（+20, プレビュー下+20）
        float sentH = PreviewSentenceHeight(s, pvSx, pvSy, pvFs);
        var sent = new Rect((s.askPanelX + 16f) * pvSx, s.askPanelY * pvSy + 156f * pvSy,
            (s.chipsAreaWidth + 8f) * pvSx, sentH + 12f * pvSy);
        PvPanel(sent, new Color(0.17f, 0.19f, 0.30f, 0.95f), p.locked);
        PvWrapText(LR(new Rect(sent.x + 8f * pvSx, sent.y + 6f * pvSy, sent.width - 16f * pvSx, sent.height - 12f * pvSy)),
            PreviewSentenceSample, Mathf.Max(8, Mathf.RoundToInt(s.sentenceFontSize * pvFs * pvScale)), light);
        var speak = new Rect((s.askPanelX + 20f) * pvSx, sent.y + sent.height + 20f * pvSy,
            s.speakButtonWidth * pvSx, s.speakButtonHeight * pvSy);
        PvPanel(speak, new Color(0.30f, 0.42f, 0.65f), p.locked);
        PvLabel(LR(speak), "発言する", Mathf.Max(8, Mathf.RoundToInt(s.speakButtonFontSize * pvFs * pvScale)),
            white, TextAnchor.MiddleCenter, false);
    }

    private void DrawPvPalette(PvPart p, Color border, Color ink)
    {
        var s = working;
        PvPanel(p.rect, PvPanelColor(s.palettePanelColorOverride, s.palettePanelColor, new Color(0.98f, 0.96f, 0.90f, 0.97f)), p.locked);
        float searchY = (s.paletteY + 2f) * pvSy;
        var search = new Rect((s.paletteX + 16f) * pvSx, searchY, s.searchFieldWidth * pvSx, s.searchBarHeight * pvSy);
        PvPanel(search, new Color(0.96f, 0.96f, 0.96f), p.locked);
        PvLabel(LR(search), "検索", Mathf.Max(8, Mathf.RoundToInt(s.searchFontSize * pvFs * pvScale)),
            ink, TextAnchor.MiddleLeft, false);
        float convX = (s.paletteX + 16f + s.searchFieldWidth + 8f) * pvSx;
        var conv = new Rect(convX, searchY, s.searchButtonWidth * pvSx, s.searchBarHeight * pvSy);
        PvPanel(conv, new Color(0.82f, 0.86f, 0.93f), p.locked);
        PvLabel(LR(conv), "単語にする", Mathf.Max(8, Mathf.RoundToInt(s.searchButtonFontSize * pvFs * pvScale)),
            ink, TextAnchor.MiddleCenter, false);
        var free = new Rect(convX + (s.searchButtonWidth + 8f) * pvSx, searchY,
            s.searchButtonWidth * pvSx, s.searchBarHeight * pvSy);
        PvPanel(free, new Color(0.82f, 0.86f, 0.93f), p.locked);
        PvLabel(LR(free), "そのまま使う", Mathf.Max(8, Mathf.RoundToInt(s.searchButtonFontSize * pvFs * pvScale)),
            ink, TextAnchor.MiddleCenter, false);
        var tabs = new Rect((s.paletteX + 16f) * pvSx, s.tabAreaY * pvSy, s.tabAreaWidth * pvSx, s.tabAreaHeight * pvSy);
        PvPanel(tabs, new Color(0.82f, 0.86f, 0.93f), p.locked);
        // 真上へ逃がす場合に検索行（検索欄・変換ボタン2つ）と重ならないよう、それらを blockers に渡す
        PvTag(p, tabs, "タブ欄", false, false, true, search, conv, free);
        // 単語グリッド: 枠の中にセルを簡易に描く（MainGame のセル計算と同じ）
        int cols = Mathf.Max(1, s.paletteColumns);
        int rows = Mathf.Max(1, s.paletteRows);
        float cellW = s.paletteGridWidth / cols;
        float cellH = Mathf.Min(44f, s.paletteGridHeight / rows);
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                PvBox(new Rect(
                    (s.paletteX + 16f + c * cellW + 5f) * pvSx, (s.paletteGridY + r * cellH + 3f) * pvSy,
                    Mathf.Min(cellW - 10f, 300f) * pvSx, Mathf.Max(1f, cellH - 6f) * pvSy),
                    PvFill(p.locked, new Color(0.97f, 0.97f, 0.95f)), border);
            }
        }
        // パレットの部品名は、グリッドの下の空きスペースに置く（重なり防止）。
        // v60: 空きに収まらない場合はグリッドへ重ねて描かず、タグ自体を出さない
        // （allowAbove: false。v59 の「真上へ逃がす」はグリッドに重なって見えた）。
        float gridBottom = (s.paletteGridY + s.paletteGridHeight) * pvSy;
        float slotH = p.rect.yMax - (gridBottom + 4f * pvSy);
        if (slotH > 4f)
        {
            PvTag(p, new Rect((s.paletteX + 16f) * pvSx, gridBottom + 4f * pvSy, 300f * pvSx, slotH),
                "単語パレット", p.locked, false, false);
        }
    }

    private void DrawPvEval(PvPart p, Color ink)
    {
        var s = working;
        PvPanel(p.rect, PvPanelColor(s.evalCardPanelColorOverride, s.evalCardPanelColor, new Color(0.98f, 0.96f, 0.90f, 0.97f)), p.locked);
        // 見出し（実行時と同じ位置: カード上端+10、幅いっぱい中央）
        PvLabel(LR(new Rect(p.rect.x, p.rect.y + 10f * pvSy, p.rect.width, 24f * pvSy)),
            "今回の評価", Mathf.Max(8, Mathf.RoundToInt(s.evalTitleFontSize * pvFs * pvScale)),
            ink, TextAnchor.MiddleCenter, true);
        // v56: 数値行（ラベル＋数値）。数値はラベルの直後からで、専用色と
        // オフセットを反映する。
        // v58: サンプル数値は実行時と同じ「変更前 → 現在（増減）」形式にし、
        // 増減部分は実行時と同じ色分け（プラス=青緑、ゼロ=灰色）で別々に描く。
        var evalRowColor = new Color(0.30f, 0.22f, 0.18f);
        var evalValueColor = s.evalValueColorOverride ? s.evalValueTextColor : evalRowColor;
        int evalFs = Mathf.Max(8, Mathf.RoundToInt(s.evalFontSize * pvFs * pvScale));
        string[] evalLabels = { "♥ 好感度", "😊 面白さ", "🤝 信頼度" };
        float[] evalRows = { 42f, 70f, 98f };
        string[] evalMains = { "75 → 87", "35 → 37", "9 → 9" }; // v58: サンプルの「変更前 → 現在」
        string[] evalDeltas = { "（+12）", "（+2）", "（+0）" }; // v58: サンプルの増減部分
        Color[] evalDeltaColors = { new Color(0.12f, 0.54f, 0.44f), new Color(0.12f, 0.54f, 0.44f), new Color(0.54f, 0.54f, 0.54f) };
        for (int i = 0; i < 3; i++)
        {
            float rowY = p.rect.y + (evalRows[i] + s.evalValueOffsetY) * pvSy;
            float labelW = PreviewTextWGlyphs(evalLabels[i] + "　", s.evalFontSize);
            PvLabel(LR(new Rect(p.rect.x + 16f * pvSx, rowY,
                    (PreviewTextW(evalLabels[i], s.evalFontSize) + 4f) * pvSx, 24f * pvSy)),
                evalLabels[i], evalFs, evalRowColor, TextAnchor.UpperLeft, true);
            float valueX = p.rect.x + (16f + labelW + s.evalValueOffsetX) * pvSx;
            float valueW = Mathf.Max(40f, s.evalCardWidth - 32f - labelW - s.evalValueOffsetX) * pvSx;
            PvLabel(LR(new Rect(valueX, rowY, valueW, 24f * pvSy)),
                evalMains[i], evalFs, evalValueColor, TextAnchor.UpperLeft, true);
            float mainW = PreviewTextW(evalMains[i], evalFs);
            if (valueW - mainW > 10f)
                PvLabel(LR(new Rect(valueX + mainW, rowY, valueW - mainW, 24f * pvSy)),
                    evalDeltas[i], evalFs, evalDeltaColors[i], TextAnchor.UpperLeft, true);
        }
        // 部品名タグは見出し（上部中央）と重ならないよう左下に置く（v59: チップ形式）
        PvTag(p, p.rect, "評価カード", p.locked, true, true);
    }

    // v55: パネルの表示色。専用色スイッチ ON のときだけ設定色を使い、それ以外は
    // 実行時の生成色（引数の従来色）を返す。MainGame.PanelCol と同じ規則で、
    // プレビューではこの後にロック中のグレー表示（PvFill）が別に掛かる。
    internal static Color PvPanelColor(bool useOverride, Color settingColor, Color fallback)
    {
        return useOverride ? settingColor : fallback;
    }

    // ロック中の部品はグレーで描く（値そのものは作業コピーの値を使う）。
    private static Color PvFill(bool locked, Color normal)
    {
        return locked ? new Color(0.62f, 0.62f, 0.62f) : normal;
    }

    // 角丸パネルを描く（プレビュー解像度空間の矩形を受け取る）。
    // 実物の角丸画像（白）を GUI.color の色指定で9スライス描画する
    // （v53: 色付けコピーを作らない。ゲーム側 Image の「白スプライト×色指定」と
    // 同じ原理で、読み取り不可のテクスチャでも例外にならない）。
    // 画像が無い場合は単色＋枠線へフォールバックする。
    private void PvPanel(Rect resRect, Color color, bool locked)
    {
        var r = LR(resRect);
        if (r.width < 3f || r.height < 3f) return;
        Color c = PvFill(locked, color);
        if (panelTex == null)
        {
            PvBox(resRect, c, new Color(0.30f, 0.30f, 0.30f));
            return;
        }
        // 角の大きさ: 実行時のスプライトと同じ半径26px（設計座標）を換算する
        float cx = Mathf.Min(26f * pvSx * pvScale, r.width * 0.5f);
        float cy = Mathf.Min(26f * pvSy * pvScale, r.height * 0.5f);
        float bx = 26f / 64f, by = 26f / 64f;
        float[] dxs = { r.x, r.x + cx, r.xMax - cx, r.xMax };
        float[] dys = { r.y, r.y + cy, r.yMax - cy, r.yMax };
        float[] tus = { 0f, bx, 1f - bx, 1f };
        float[] tvs = { 1f - by, by, 0f };       // 上・中・下の v 開始位置
        float[] tvh = { by, 1f - 2f * by, by };  // 上・中・下の v 高さ
        var prevColor = GUI.color;
        GUI.color = c;
        try
        {
            for (int j = 0; j < 3; j++)
            {
                for (int i = 0; i < 3; i++)
                {
                    float dw = dxs[i + 1] - dxs[i], dh = dys[j + 1] - dys[j];
                    if (dw <= 0.5f || dh <= 0.5f) continue;
                    GUI.DrawTextureWithTexCoords(
                        new Rect(dxs[i], dys[j], dw, dh), panelTex,
                        new Rect(tus[i], tvs[j], tus[i + 1] - tus[i], tvh[j]));
                }
            }
        }
        finally { GUI.color = prevColor; } // v53: 色指定は必ず元へ戻す
    }

    // 枠線つきの単色矩形（プレビュー解像度空間の矩形を受け取る）。
    private void PvBox(Rect resRect, Color fill, Color border)
    {
        var outer = LR(resRect);
        if (outer.width < 2f || outer.height < 2f) return;
        EditorGUI.DrawRect(outer, border);
        EditorGUI.DrawRect(new Rect(outer.x + 1f, outer.y + 1f,
            Mathf.Max(0f, outer.width - 2f), Mathf.Max(0f, outer.height - 2f)), fill);
    }

    // 部品名タグ（v59 でチップ形式に統一、v60 で配置計算とセット描画を保証）。
    // 半透明の濃色チップ＋白文字で、部品の左上内側（bottom=true のときは
    // 左下内側）に置く。大きさと表示/非表示は EditorPrefs の個人設定
    // （TagFontSize / tagVisible）で、ゲームデータ（UiSettings）には含めない。
    // v60: v59 ではチップ幅 = 推定文字幅 + 10、文字枠 = チップ幅 - 10（= 推定
    // 文字幅ちょうど）だったため、PvLabel の安全装置（推定文字幅 > 枠幅 - 2 で
    // 描かない）に常時引っかかり、背景だけが描かれる不具合があった。
    // 対策として、配置計算を純関数 TryPlaceTagChip に切り出し、配置が決まった
    // ときだけ背景と文字を必ずセットで描く。配置できない（収まらない・逃がし
    // 先が他の部品や配置済みタグと重なる）場合はタグ自体を描かない。

    // チップ幅 = 推定文字幅 + TagChipWidthPad。文字枠はチップの左右
    // TagChipTextInset 内側に取るため、文字枠の幅は
    // 推定文字幅 + (TagChipWidthPad - 2 * TagChipTextInset) = 推定文字幅 + 6 と
    // なり、PvLabel の安全装置を必ず通過する（tagcheck で機械検証する）。
    internal const float TagChipWidthPad = 16f;
    internal const float TagChipTextInset = 5f;

    // タグの配置計算（純関数・画面座標）。host はタグを置く部品（または部品内の
    // 帯）の画面矩形。候補は ①ホスト内側（2px の余白を持って完全に収まる場合
    // のみ）→ ②ホストの真上（allowAbove のときだけ）。
    // blockers の使い分け: ①は所属部品の中の話なので、他の部品の矩形は障害に
    // しない（このレイアウトでは部品矩形同士が重なる箇所があり、所属部品は
    // 描画順で上に来る）。配置済みタグと部品内の他の要素（insideBlockers）だけ
    // を避ける。②は所属部品の外へ出るため、他の部品の矩形（aboveBlockers に
    // 含めて渡す）とも重なる場合は不採用で、キャンバス上端より上も不採用。
    // true のときだけ chip（背景）と label（文字枠）の両方が返る。
    internal static bool TryPlaceTagChip(string text, int fontSize, Rect host, bool bottom,
        bool allowAbove, float canvasTop, List<Rect> insideBlockers,
        List<Rect> aboveBlockers, out Rect chip, out Rect label)
    {
        chip = new Rect();
        label = new Rect();
        if (string.IsNullOrEmpty(text) || fontSize <= 0) return false;
        float chipW = PreviewTextW(text, fontSize) + TagChipWidthPad;
        float chipH = fontSize + 5f;
        // 文字枠（チップの左右内側）が PvLabel の安全装置を通過できることを
        // 配置より先に保証する。通過できない場合はチップごと描かない。
        if (!PvLabelFits(text, fontSize,
                new Rect(0f, 0f, chipW - TagChipTextInset * 2f, chipH)))
            return false;
        var inner = new Rect(host.x + 2f, host.y + 2f,
            Mathf.Max(0f, host.width - 4f), Mathf.Max(0f, host.height - 4f));
        // 候補①: ホスト内側（bottom=false は左上、true は左下）
        var inside = new Rect(inner.x, bottom ? inner.yMax - chipH : inner.y, chipW, chipH);
        if (TagChipContained(inner, inside) && !TagChipOverlaps(inside, insideBlockers))
        {
            chip = inside;
            label = new Rect(inside.x + TagChipTextInset, inside.y,
                inside.width - TagChipTextInset * 2f, inside.height);
            return true;
        }
        // 候補②: ホストの真上へ逃がす
        if (allowAbove)
        {
            var above = new Rect(host.x + 2f, host.y - chipH - 2f, chipW, chipH);
            if (above.y >= canvasTop && !TagChipOverlaps(above, aboveBlockers))
            {
                chip = above;
                label = new Rect(above.x + TagChipTextInset, above.y,
                    above.width - TagChipTextInset * 2f, above.height);
                return true;
            }
        }
        return false;
    }

    private static bool TagChipContained(Rect outer, Rect inner)
    {
        return inner.x >= outer.x && inner.y >= outer.y
            && inner.xMax <= outer.xMax && inner.yMax <= outer.yMax;
    }

    private static bool TagChipOverlaps(Rect r, List<Rect> blockers)
    {
        if (blockers == null) return false;
        for (int i = 0; i < blockers.Count; i++)
        {
            var b = blockers[i];
            if (r.x < b.xMax && b.x < r.xMax && r.y < b.yMax && b.y < r.yMax)
                return true;
        }
        return false;
    }

    private void PvTag(PvPart owner, Rect resRect, string name, bool locked, bool bottom,
        bool allowAbove, params Rect[] extraBlockersRes)
    {
        if (!tagVisible) return;
        int fs = TagFontSize;
        float chipH = fs + 5f;
        var r = LR(resRect); // 画面座標
        string text = name;
        if (locked)
        {
            // 「（ロック中）」付きが内側に収まる場合だけ付ける（収まらなければ名前のみ）
            string withLock = name + "（ロック中）";
            if (PreviewTextW(withLock, fs) + TagChipWidthPad <= r.width - 4f && chipH <= r.height - 4f)
                text = withLock;
        }
        // 重なってはいけない矩形（画面座標）。内側配置では配置済みタグと部品内の
        // 他の要素だけを避け、真上への逃がしでは他の部品の矩形も避ける
        // （TryPlaceTagChip のコメント参照）。
        var insideBlockers = new List<Rect>();
        insideBlockers.AddRange(pvPlacedTags);
        var aboveBlockers = new List<Rect>();
        if (pvParts != null)
        {
            foreach (var q in pvParts)
                if (owner == null || q.partIndex != owner.partIndex) aboveBlockers.Add(LR(q.rect));
        }
        aboveBlockers.AddRange(pvPlacedTags);
        if (extraBlockersRes != null)
        {
            foreach (var e in extraBlockersRes)
            {
                var er = LR(e);
                insideBlockers.Add(er);
                aboveBlockers.Add(er);
            }
        }
        Rect chip, label;
        if (!TryPlaceTagChip(text, fs, r, bottom, allowAbove, pvPan.y,
                insideBlockers, aboveBlockers, out chip, out label))
            return; // 配置できない場合はタグ自体を描かない（背景だけ/文字だけにしない）
        EditorGUI.DrawRect(chip, new Color(0.08f, 0.09f, 0.12f, 0.80f));
        PvLabel(label, text, fs, new Color(0.96f, 0.96f, 0.96f), TextAnchor.MiddleLeft, false);
        pvPlacedTags.Add(chip);
    }

    // PvLabel の安全装置（はみ出し防止）と同じ条件。推定の文字幅が枠に
    // 収まらないラベルは描かれない。タグ配置の事前判定にも使う（v60）。
    internal static bool PvLabelFits(string text, int fontSize, Rect r)
    {
        if (r.width < 10f || r.height < fontSize + 2f) return false;
        return PreviewTextW(text, fontSize) <= r.width - 2f;
    }

    // 単一行ラベル（画面座標の矩形を受け取る）。推定の文字幅が枠を超える場合は
    // 描かない（はみ出し防止）。
    private void PvLabel(Rect r, string text, int fontSize, Color color, TextAnchor anchor, bool bold)
    {
        if (!PvLabelFits(text, fontSize, r)) return;
        var style = new GUIStyle();
        style.font = PreviewFont;
        style.fontSize = fontSize;
        style.wordWrap = false;
        style.alignment = anchor;
        style.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        style.normal.textColor = color;
        GUI.Label(r, text, style);
    }

    // 折り返しありの本文（画面座標の矩形を受け取る）。
    private void PvWrapText(Rect r, string text, int fontSize, Color color)
    {
        if (r.width < 20f || r.height < fontSize + 2f) return;
        var style = new GUIStyle();
        style.font = PreviewFont;
        style.fontSize = fontSize;
        style.wordWrap = true;
        style.alignment = TextAnchor.UpperLeft;
        style.normal.textColor = color;
        GUI.Label(r, text, style);
    }

    // ---------- レイアウト検証（v45: 第3段階） ----------

    // UiSettings の現在値（プレビュー値）からレイアウトを再計算して検証する。
    // シーンの有無に依存しない決定的なチェックで、保存前でも実行できる。
    private void DrawValidation()
    {
        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("レイアウト検証（UI厳守事項の自動チェック）", EditorStyles.boldLabel);
        if (GUILayout.Button("検証を実行"))
        {
            validation = UiLayoutValidator.Validate(working);
            validationStale = false;
        }
        if (validation != null)
        {
            if (validationStale)
                EditorGUILayout.HelpBox("値が変更されています。以下の結果は古い内容です。「検証を実行」を押し直してください。", MessageType.Warning);
            if (validation.issues.Count == 0)
            {
                EditorGUILayout.HelpBox("問題は見つかりませんでした（自動チェック " + validation.checkCount + " 項目）。", MessageType.Info);
            }
            else
            {
                EditorGUILayout.HelpBox(validation.issues.Count + " 件の問題が見つかりました。", MessageType.Warning);
                foreach (var issue in validation.issues)
                    EditorGUILayout.HelpBox(issue, MessageType.Warning);
            }
            if (validation.skippedParts.Count > 0)
                EditorGUILayout.HelpBox("ロック中のため検証対象外の部品: " +
                    string.Join("、", validation.skippedParts.ToArray()) +
                    "（シーン側の値が優先されるため、設定値では判定できません）", MessageType.Info);
        }
        // 自動化できない項目は、手動確認リストとして常時表示する
        EditorGUILayout.HelpBox("手動確認リスト（自動化できない項目）:\n・ " +
            string.Join("\n・ ", UiLayoutValidator.ManualChecks), MessageType.None);
    }

    // ---------- 変更検知（作業コピーと実アセットの比較） ----------

    private void RecomputeChanged()
    {
        changedFields.Clear();
        if (working == null || settings == null) return;
        foreach (var f in typeof(UiSettings).GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!ValuesEqual(f.GetValue(working), f.GetValue(settings))) changedFields.Add(f.Name);
        }
    }

    private static bool ValuesEqual(object a, object b)
    {
        if (a == null && b == null) return true;
        if (a == null || b == null) return false;
        if (a is Color && b is Color)
        {
            var x = (Color)a; var y = (Color)b;
            return x.r == y.r && x.g == y.g && x.b == y.b && x.a == y.a;
        }
        if (a is float && b is float) return Mathf.Abs((float)a - (float)b) < 0.0001f;
        if (a is UnityEngine.Object) return object.ReferenceEquals(a, b);
        return a.Equals(b);
    }

    // ---------- UiSettings の値アクセス（リフレクション） ----------

    private static FieldInfo FieldOf(string name) { return typeof(UiSettings).GetField(name); }

    // v53: フィールド名が見つからない場合は例外にせず既定値を返す／何もしない
    // （項目名は全て実在を確認済みだが、将来の改名等で落とさないための保険）。
    private static float GetFloat(UiSettings s, string name)
    {
        var f = FieldOf(name);
        if (f == null) return 0f;
        var v = f.GetValue(s);
        return v is int ? (float)(int)v : (float)v;
    }

    private static int GetInt(UiSettings s, string name)
    {
        var f = FieldOf(name);
        if (f == null) return 0;
        var v = f.GetValue(s);
        return v is int ? (int)v : Mathf.RoundToInt((float)v);
    }

    private static bool GetBool(UiSettings s, string name)
    {
        var f = FieldOf(name);
        if (f == null) return false;
        return (bool)f.GetValue(s);
    }

    private static void SetFloat(UiSettings s, string name, float value)
    {
        var f = FieldOf(name);
        if (f == null) return;
        if (f.FieldType == typeof(int)) f.SetValue(s, Mathf.RoundToInt(value));
        else f.SetValue(s, value);
    }

    private static void SetInt(UiSettings s, string name, int value)
    {
        var f = FieldOf(name);
        if (f == null) return;
        if (f.FieldType == typeof(int)) f.SetValue(s, value);
        else f.SetValue(s, (float)value);
    }

    // ---------- 即時プレビュー ----------

    private void ApplyPreview()
    {
        if (working == null) return;
        if (EditorApplication.isPlaying) return; // 再生中はシーンを汚さない
        var root = FindSceneRoot();
        if (root == null) return;               // シーン未生成なら保存のみ

        int changed = 0;
        foreach (var part in Parts)
        {
            if (part.lockField != null && GetBool(working, part.lockField)) continue; // ロック中は適用しない
            if (part.isCommon) { changed += ApplyCommon(root); continue; }
            foreach (var b in part.rects) changed += ApplyRectBinding(root, b);
            foreach (var f in part.fonts) changed += ApplyFontBinding(root, f);
        }
        if (changed > 0) EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
    }

    private int ApplyRectBinding(RectTransform root, RectBinding b)
    {
        var t = FindNamed(root, b.objName);
        var rt = t != null ? t as RectTransform : null;
        if (rt == null) return 0;

        if (b.topStretchHeight)
        {
            if (!IsTopStretch(rt)) return 0;
            float h = GetFloat(working, b.hField);
            if (Mathf.Abs(rt.offsetMin.y + h) < 0.01f) return 0;
            rt.offsetMin = new Vector2(rt.offsetMin.x, -h);
            rt.offsetMax = new Vector2(rt.offsetMax.x, 0f);
            return 1;
        }

        Rect cur;
        if (!TryGetDesignRect(rt, out cur)) return 0;
        float nx = b.xField != null ? GetFloat(working, b.xField) + b.xOffset : cur.x;
        float ny = b.yField != null ? GetFloat(working, b.yField) + b.yOffset : cur.y;
        float nw = b.wField != null ? GetFloat(working, b.wField) : cur.width;
        float nh = b.hField != null ? GetFloat(working, b.hField) : cur.height;
        if (Mathf.Abs(nx - cur.x) < 0.01f && Mathf.Abs(ny - cur.y) < 0.01f &&
            Mathf.Abs(nw - cur.width) < 0.01f && Mathf.Abs(nh - cur.height) < 0.01f) return 0;
        SetDesignRect(rt, nx, ny, nw, nh);
        return 1;
    }

    private int ApplyFontBinding(RectTransform root, FontBinding f)
    {
        var txt = FindText(root, f);
        if (txt == null) return 0;
        int v = GetInt(working, f.fontField);
        if (txt.fontSize == v) return 0;
        txt.fontSize = v;
        return 1;
    }

    private int ApplyCommon(RectTransform root)
    {
        int changed = 0;
        // 全体フォント: 指定がある場合だけ全 Text へ反映する（未設定へは戻さない）
        if (working.baseFont != null)
        {
            var texts = root.GetComponentsInChildren<Text>(true);
            foreach (var t in texts)
            {
                if (t.font != working.baseFont) { t.font = working.baseFont; changed++; }
            }
        }
        var dlg = FindNamed(root, "DialogueLabel");
        var dlgText = dlg != null ? dlg.GetComponent<Text>() : null;
        if (dlgText != null && !ColorEq(dlgText.color, working.textColor)) { dlgText.color = working.textColor; changed++; }
        var nextText = FindText(root, new FontBinding { objName = "NextButton", childText = true });
        if (nextText != null && !ColorEq(nextText.color, working.buttonTextColor)) { nextText.color = working.buttonTextColor; changed++; }
        return changed;
    }

    private static bool ColorEq(Color a, Color b)
    {
        return a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;
    }

    // ---------- シーンの現在値を設定へ取り込む（ロック中の部品用） ----------

    private void CapturePart(PartDef part)
    {
        var root = FindSceneRoot();
        if (root == null)
        {
            EditorUtility.DisplayDialog("シーンの現在値を取り込む",
                "シーンに生成済みのUIが見つからないため、取り込めませんでした。", "OK");
            return;
        }
        RecordUndo("シーンの現在値を取り込む");
        int count = 0;
        foreach (var b in part.rects)
        {
            var t = FindNamed(root, b.objName);
            var rt = t != null ? t as RectTransform : null;
            if (rt == null) continue;
            Rect cur;
            if (!TryGetDesignRect(rt, out cur)) continue;
            if (b.xField != null && !b.skipCaptureX) { SetFloat(working, b.xField, cur.x - b.xOffset); count++; }
            if (b.yField != null && !b.skipCaptureY) { SetFloat(working, b.yField, cur.y - b.yOffset); count++; }
            if (b.wField != null) { SetFloat(working, b.wField, cur.width); count++; }
            if (b.hField != null) { SetFloat(working, b.hField, cur.height); count++; }
        }
        foreach (var f in part.fonts)
        {
            var txt = FindText(root, f);
            if (txt == null) continue;
            SetInt(working, f.fontField, txt.fontSize);
            count++;
        }
        workingSO.Update();
        RecomputeChanged();
        captureMessage = part.tabName + "：シーンの現在値を " + count + " 項目取り込みました。「設定を保存」で確定します（ロックを外すと、この値がそのまま適用されます）。";
        Repaint();
    }

    // ---------- シーン探索と矩形の読み書き ----------

    private static RectTransform FindSceneRoot()
    {
        var canvas = GameObject.Find("Canvas");
        if (canvas == null) return null;
        var r = canvas.transform.Find("Root");
        return r != null ? r as RectTransform : null;
    }

    private static Transform FindNamed(Transform parent, string name)
    {
        if (parent == null) return null;
        if (parent.name == name) return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            var f = FindNamed(parent.GetChild(i), name);
            if (f != null) return f;
        }
        return null;
    }

    private static Text FindText(RectTransform root, FontBinding f)
    {
        var t = FindNamed(root, f.objName);
        if (t == null) return null;
        return f.childText ? t.GetComponentInChildren<Text>(true) : t.GetComponent<Text>();
    }

    // 親ローカル空間での矩形を、デザイン座標（左端x・上端y・幅・高さ）で読む。
    // アンカーの付き方に依らず、表示されている見た目の矩形が返る。
    private static bool TryGetDesignRect(RectTransform rt, out Rect rect)
    {
        rect = new Rect(0, 0, 0, 0);
        var parent = rt.parent as RectTransform;
        if (parent == null) return false;
        var corners = new Vector3[4];
        rt.GetWorldCorners(corners); // 0:左下 1:左上 2:右上 3:右下
        var lo = parent.InverseTransformPoint(corners[0]);
        var hi = parent.InverseTransformPoint(corners[2]);
        float parentH = parent.rect.height;
        rect = new Rect(lo.x, parentH - hi.y, hi.x - lo.x, hi.y - lo.y);
        return true;
    }

    // デザイン座標の矩形を、アンカー設定を保ったまま書き込む（引き伸ばしアンカーは対象外）。
    private static void SetDesignRect(RectTransform rt, float x, float yTop, float w, float h)
    {
        var parent = rt.parent as RectTransform;
        if (parent == null) return;
        if (rt.anchorMin.x != rt.anchorMax.x || rt.anchorMin.y != rt.anchorMax.y) return;
        float pw = parent.rect.width, ph = parent.rect.height;
        float minX = x, minY = ph - yTop - h;
        rt.sizeDelta = new Vector2(w, h);
        rt.anchoredPosition = new Vector2(
            minX + rt.pivot.x * w - rt.anchorMin.x * pw,
            minY + rt.pivot.y * h - rt.anchorMin.y * ph);
    }

    private static bool IsTopStretch(RectTransform rt)
    {
        return rt.anchorMin.x == 0f && rt.anchorMin.y == 1f && rt.anchorMax.x == 1f && rt.anchorMax.y == 1f;
    }
}
