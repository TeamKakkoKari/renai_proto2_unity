using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// v44: UI調整ツール第2段階。「RenaiProto2 > UI調整」ウィンドウ。
// UiSettings（Assets/Resources/settings/UiSettings.asset）を、部品ごとのタブで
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
public class UiSettingsWindow : EditorWindow
{
    private const string AssetPath = "Assets/Resources/settings/UiSettings.asset";
    private const float LabelWidth = 200f;

    private UiSettings settings;   // 実アセット（保存先）
    private UiSettings working;    // 作業コピー（プレビュー値）
    private SerializedObject workingSO;
    private int tabIndex = 0;
    private Vector2 scroll;
    private string captureMessage;
    private readonly HashSet<string> changedFields = new HashSet<string>();
    private UiLayoutValidator.Result validation; // v45: レイアウト検証の結果
    private bool validationStale;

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
                "nameFontSize", "nameHeight", "personalityFontSize", "personalityMinFontSize",
                "dialogueFontSize", "dialogueMinFontSize", "nextButtonWidth", "nextButtonHeight", "nextButtonFontSize" },
            note = "余白と最小文字サイズは、実行時に文字量へ合わせて吹き出しを組み直すための値です（シーンプレビューには反映されませんが、予想プレビューには余白が反映されます）。吹き出しの高さはセリフ量で自動計算されるため、設定項目はありません。",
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
            fields = new[] { "topBarHeight", "statusPillWidth", "statusPillHeight", "statusFontSize" },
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
                "evalTitleFontSize", "evalFontSize", "evalReasonFontSize" },
        };
        evalCard.rects.Add(new RectBinding { objName = "EvalCard", xField = "evalCardX", yField = "evalCardY", wField = "evalCardWidth", hField = "evalCardHeight" });
        evalCard.fonts.Add(new FontBinding { objName = "EvalTitle", fontField = "evalTitleFontSize" });
        evalCard.fonts.Add(new FontBinding { objName = "EvalAffLabel", fontField = "evalFontSize" });
        evalCard.fonts.Add(new FontBinding { objName = "EvalFunLabel", fontField = "evalFontSize" });
        evalCard.fonts.Add(new FontBinding { objName = "EvalTrustLabel", fontField = "evalFontSize" });
        evalCard.fonts.Add(new FontBinding { objName = "EvalResultLabel", fontField = "evalReasonFontSize" });
        list.Add(evalCard);

        var common = new PartDef
        {
            tabName = "共通",
            lockField = null,
            isCommon = true,
            fields = new[] { "referenceWidth", "referenceHeight", "baseFont", "textColor", "buttonTextColor" },
            note = "参照解像度は Canvas の基準値で、プレビューには反映されません。全体フォントは未設定の場合、実行時に M PLUS Rounded 1c Bold が使われます（プレビューで未設定に戻しても、シーン上のフォントはそのまま残ります）。",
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
        { "personalityFontSize", "評価見出しの文字サイズ" }, { "personalityMinFontSize", "評価見出しの最小文字サイズ" },
        { "dialogueFontSize", "セリフの文字サイズ" }, { "dialogueMinFontSize", "セリフの最小文字サイズ" },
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
        { "baseFont", "全体のフォント" }, { "textColor", "本文の文字色" }, { "buttonTextColor", "ボタンの文字色" },
    };

    // ---------- ウィンドウの開閉 ----------

    [MenuItem("RenaiProto2/UI調整")]
    public static void Open()
    {
        var win = GetWindow<UiSettingsWindow>("UI調整");
        win.minSize = new Vector2(540f, 480f);
        win.Show();
    }

    private void OnEnable()
    {
        titleContent = new GUIContent("UI調整");
        LoadWorking();
    }

    private void OnDisable()
    {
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

    // ---------- 描画 ----------

    private void OnGUI()
    {
        if (settings == null || working == null || workingSO == null)
        {
            EditorGUILayout.HelpBox("UiSettings.asset（" + AssetPath + "）が見つかりません。", MessageType.Error);
            return;
        }
        workingSO.Update();

        if (EditorApplication.isPlaying)
        {
            EditorGUILayout.HelpBox("再生中はシーンプレビューを反映しません。値の編集と保存、予想プレビューの確認ができます（再生を止めるとシーンプレビューもできます）。", MessageType.Warning);
        }
        else if (FindSceneRoot() == null)
        {
            EditorGUILayout.HelpBox("シーンに生成済みのUIが見つかりません。「RenaiProto2 > UIをシーンに生成」で生成すると、変更がその場でシーンプレビューされます（今は保存と予想プレビューのみ行います）。", MessageType.Info);
        }
        if (captureMessage != null) EditorGUILayout.HelpBox(captureMessage, MessageType.Info);

        var names = new string[Parts.Count];
        for (int i = 0; i < Parts.Count; i++) names[i] = Parts[i].tabName;
        tabIndex = GUILayout.Toolbar(tabIndex, names);

        // v50: タブより下は全て1つのスクロールビューに入れる。以前は項目編集欄
        // だけをスクロールビューにして予想プレビューと検証をその下に積んでいた
        // ため、編集欄のスクロール領域が数十pxに潰れて編集できなかった。
        scroll = EditorGUILayout.BeginScrollView(scroll);
        DrawPart(Parts[tabIndex]);
        DrawFooter();
        DrawExpectedPreview();
        DrawValidation();
        EditorGUILayout.EndScrollView();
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
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("シーン側の個別変更を優先（ロック）", EditorStyles.label, GUILayout.Width(LabelWidth));
        EditorGUI.BeginChangeCheck();
        EditorGUILayout.PropertyField(prop, GUIContent.none);
        if (EditorGUI.EndChangeCheck())
        {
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
    }

    // ---------- 予想プレビュー（v49） ----------

    // 作業コピーの現在値だけから、会話画面の予想図をウィンドウ内に描く。
    // シーンの有無・再生状態には依存しない（シーン側の値は一切読まない）。
    // 座標は UiLayoutValidator と同じ設計座標系（referenceWidth×referenceHeight、
    // 左上原点）で組み立て、割り当てられた幅と高さ上限に合わせて一律に縮小する。
    // 吹き出しの高さは MainGame.LayoutBubble と同じ考え方で、サンプル文の
    // 行数から見積もる（文字幅の係数は検証と同じ: 全角=fs×1.08、半角=fs×0.58、
    // 行高=fs×1.50）。値の編集は OnWorkingChanged→Repaint 経由で即座に追従する。

    private const float PreviewMaxHeight = 340f; // v50: 予想プレビューの高さ上限(px)
    private const string PreviewNameSample = "リーリア";
    private const string PreviewPersonalitySample = "とても嬉しそうにしています。";
    private const string PreviewDialogueSample = "こんにちは。今日は森の奥で薬草を集めるのを、手伝ってくれませんか？";

    private void DrawExpectedPreview()
    {
        var s = working;
        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("予想プレビュー（設定値から描いた会話画面の予想図）", EditorStyles.boldLabel);

        float refW = Mathf.Max(100f, s.referenceWidth);
        float refH = Mathf.Max(100f, s.referenceHeight);
        // v50: 縮小率は「実際に割り当てられる幅」から決め、高さにも上限を付ける。
        // 以前は position.width（ウィンドウ全体の幅）から計算していたため、実際に
        // 割り当てられた矩形より描画が横に広くなり、右端が見切れていた。
        var probe = EditorGUILayout.GetControlRect(false, 0f);
        float scale = Mathf.Min(probe.width / refW, PreviewMaxHeight / refH);
        scale = Mathf.Max(0.05f, scale);
        var area = EditorGUILayout.GetControlRect(false, refH * scale);
        area.width = refW * scale; // 高さ上限が効いた場合は左寄せになり、右端も area 内に収まる
        int labelFs = Mathf.Clamp(Mathf.RoundToInt(30f * scale), 8, 13);
        var border = new Color(0.30f, 0.30f, 0.30f);
        var ink = new Color(0.22f, 0.18f, 0.14f);
        var white = new Color(0.96f, 0.96f, 0.96f);

        // 画面背景
        EditorGUI.DrawRect(area, new Color(0.66f, 0.78f, 0.90f));

        // 立ち絵（背景レイヤーなので先に描く）
        PvBox(area, scale, s.portraitX, s.portraitY, s.portraitWidth, s.portraitHeight,
            PvFill(s.portraitLocked, new Color(0.87f, 0.80f, 0.93f)), border);
        PvPartName(area, scale, labelFs, s.portraitX, s.portraitY, s.portraitWidth, s.portraitHeight,
            "立ち絵", s.portraitLocked, ink, TextAnchor.MiddleCenter);

        // 上部バー（帯＋ステータスピル2つ）
        PvBox(area, scale, 0, 0, refW, s.topBarHeight,
            PvFill(s.topBarLocked, new Color(0.23f, 0.23f, 0.27f)), border);
        PvPartName(area, scale, labelFs, 0, 0, 300, s.topBarHeight,
            "上部バー", s.topBarLocked, white, TextAnchor.MiddleLeft);
        int pillFs = Mathf.Max(8, Mathf.RoundToInt(s.statusFontSize * scale));
        PvBox(area, scale, 588, 8, s.statusPillWidth, s.statusPillHeight,
            PvFill(s.topBarLocked, white), border);
        PvLabel(PvRect(area, scale, 588, 8, s.statusPillWidth, s.statusPillHeight),
            "好感度", pillFs, ink, TextAnchor.MiddleCenter, false);
        PvBox(area, scale, 836, 8, s.statusPillWidth, s.statusPillHeight,
            PvFill(s.topBarLocked, white), border);
        PvLabel(PvRect(area, scale, 836, 8, s.statusPillWidth, s.statusPillHeight),
            "面白さ", pillFs, ink, TextAnchor.MiddleCenter, false);

        // 吹き出し（名前・評価見出し・セリフのサンプルを内側に描く）
        float bubbleH, persH, dlgH;
        int persFs, dlgFs;
        PreviewBubbleLayout(s, out bubbleH, out persH, out dlgH, out persFs, out dlgFs);
        PvBox(area, scale, s.bubbleX, s.bubbleY, s.bubbleWidth, bubbleH,
            PvFill(s.bubbleLocked, new Color(0.99f, 0.97f, 0.90f)), border);
        float boxW = s.bubbleWidth - 2f * s.bubblePadding;
        float textX = s.bubbleX + s.bubblePadding;
        float nameY = s.bubbleY + s.bubbleTopPadding;
        PvLabel(PvRect(area, scale, textX, nameY, boxW, s.nameHeight),
            PreviewNameSample, Mathf.Max(8, Mathf.RoundToInt(s.nameFontSize * scale)),
            new Color(0.25f, 0.45f, 0.25f), TextAnchor.UpperLeft, true);
        float persY = nameY + s.nameHeight + 4f;
        PvWrapText(PvRect(area, scale, textX, persY, boxW, persH),
            PreviewPersonalitySample, Mathf.Max(8, Mathf.RoundToInt(persFs * scale)),
            new Color(0.32f, 0.28f, 0.22f));
        float dlgY = persY + persH + 8f;
        PvWrapText(PvRect(area, scale, textX, dlgY, boxW, dlgH),
            PreviewDialogueSample, Mathf.Max(8, Mathf.RoundToInt(dlgFs * scale)), ink);
        float nextX = s.bubbleX + s.bubbleWidth - s.bubblePadding - s.nextButtonWidth;
        float nextY = s.bubbleY + bubbleH - 12f - s.nextButtonHeight;
        PvBox(area, scale, nextX, nextY, s.nextButtonWidth, s.nextButtonHeight, white, border);
        PvLabel(PvRect(area, scale, nextX, nextY, s.nextButtonWidth, s.nextButtonHeight),
            "つぎへ ▼", Mathf.Max(8, Mathf.RoundToInt(s.nextButtonFontSize * scale)),
            ink, TextAnchor.MiddleCenter, false);

        // 発言パネル（＋チップ欄の枠）
        PvBox(area, scale, s.askPanelX, s.askPanelY, s.askPanelWidth, s.askPanelHeight,
            PvFill(s.askPanelLocked, new Color(0.94f, 0.95f, 0.92f)), border);
        PvPartName(area, scale, labelFs, s.askPanelX, s.askPanelY, s.askPanelWidth, s.askPanelHeight,
            "発言パネル", s.askPanelLocked, ink, TextAnchor.UpperLeft);
        float chipsX = s.askPanelX + 16f, chipsY = s.askPanelY + 38f;
        float chipsW = s.chipsAreaWidth + 8f, chipsH = s.chipsAreaHeight + 8f;
        PvBox(area, scale, chipsX, chipsY, chipsW, chipsH,
            PvFill(s.askPanelLocked, new Color(0.85f, 0.88f, 0.85f)), border);
        PvPartName(area, scale, labelFs, chipsX, chipsY, chipsW, chipsH,
            "チップ欄", false, ink, TextAnchor.UpperLeft);

        // パレット（検索バー・検索ボタン・タブ欄・単語グリッド）
        PvBox(area, scale, s.paletteX, s.paletteY, s.paletteWidth, s.paletteHeight,
            PvFill(s.paletteLocked, new Color(0.90f, 0.90f, 0.87f)), border);
        float searchY = s.paletteY + 2f;
        PvBox(area, scale, s.paletteX + 16f, searchY, s.searchFieldWidth, s.searchBarHeight,
            PvFill(s.paletteLocked, white), border);
        PvLabel(PvRect(area, scale, s.paletteX + 16f, searchY, s.searchFieldWidth, s.searchBarHeight),
            "検索", Mathf.Max(8, Mathf.RoundToInt(s.searchFontSize * scale)),
            ink, TextAnchor.MiddleLeft, false);
        float convX = s.paletteX + 16f + s.searchFieldWidth + 8f;
        PvBox(area, scale, convX, searchY, s.searchButtonWidth, s.searchBarHeight,
            PvFill(s.paletteLocked, new Color(0.82f, 0.86f, 0.93f)), border);
        PvLabel(PvRect(area, scale, convX, searchY, s.searchButtonWidth, s.searchBarHeight),
            "単語にする", Mathf.Max(8, Mathf.RoundToInt(s.searchButtonFontSize * scale)),
            ink, TextAnchor.MiddleCenter, false);
        float freeX = convX + s.searchButtonWidth + 8f;
        PvBox(area, scale, freeX, searchY, s.searchButtonWidth, s.searchBarHeight,
            PvFill(s.paletteLocked, new Color(0.82f, 0.86f, 0.93f)), border);
        PvLabel(PvRect(area, scale, freeX, searchY, s.searchButtonWidth, s.searchBarHeight),
            "そのまま使う", Mathf.Max(8, Mathf.RoundToInt(s.searchButtonFontSize * scale)),
            ink, TextAnchor.MiddleCenter, false);
        PvBox(area, scale, s.paletteX + 16f, s.tabAreaY, s.tabAreaWidth, s.tabAreaHeight,
            PvFill(s.paletteLocked, new Color(0.82f, 0.86f, 0.93f)), border);
        PvPartName(area, scale, labelFs, s.paletteX + 16f, s.tabAreaY, s.tabAreaWidth, s.tabAreaHeight,
            "タブ欄", false, ink, TextAnchor.UpperLeft);
        // 単語グリッド: 枠の中にセルを簡易に描く（MainGame のセル計算と同じ）
        int cols = Mathf.Max(1, s.paletteColumns);
        int rows = Mathf.Max(1, s.paletteRows);
        float cellW = s.paletteGridWidth / cols;
        float cellH = Mathf.Min(44f, s.paletteGridHeight / rows);
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                PvBox(area, scale,
                    s.paletteX + 16f + c * cellW + 5f, s.paletteGridY + r * cellH + 3f,
                    Mathf.Min(cellW - 10f, 300f), Mathf.Max(1f, cellH - 6f),
                    PvFill(s.paletteLocked, new Color(0.97f, 0.97f, 0.95f)), border);
            }
        }
        // パレットの部品名は、グリッドの下に空きがあるときだけそこへ置く（重なり防止）
        float gridBottom = s.paletteGridY + s.paletteGridHeight;
        if (s.paletteY + s.paletteHeight >= gridBottom + 30f)
        {
            PvPartName(area, scale, labelFs, s.paletteX + 16f, gridBottom + 4f, 300f, 26f,
                "単語パレット", s.paletteLocked, ink, TextAnchor.UpperLeft);
        }

        // 評価カード
        PvBox(area, scale, s.evalCardX, s.evalCardY, s.evalCardWidth, s.evalCardHeight,
            PvFill(s.evalCardLocked, new Color(0.98f, 0.93f, 0.85f)), border);
        PvPartName(area, scale, labelFs, s.evalCardX, s.evalCardY, s.evalCardWidth, s.evalCardHeight,
            "評価カード", s.evalCardLocked, ink, TextAnchor.UpperLeft);

        EditorGUILayout.LabelField("凡例：灰色の部品はロック中です（シーン側の値が優先されます）。", EditorStyles.label);
        EditorGUILayout.LabelField("設定値から描いた予想図です。ゲームへの反映は再生開始時です。", EditorStyles.label);
    }

    // ロック中の部品はグレーで描く（値そのものは作業コピーの値を使う）。
    private static Color PvFill(bool locked, Color normal)
    {
        return locked ? new Color(0.62f, 0.62f, 0.62f) : normal;
    }

    // 設計座標（左上原点）→プレビュー座標への変換。
    private static Rect PvRect(Rect area, float scale, float x, float y, float w, float h)
    {
        return new Rect(area.x + x * scale, area.y + y * scale, w * scale, h * scale);
    }

    // 枠線つきの矩形（外側に枠線色、内側に塗り色）。
    private static void PvBox(Rect area, float scale, float x, float y, float w, float h,
        Color fill, Color border)
    {
        var outer = PvRect(area, scale, x, y, w, h);
        if (outer.width < 2f || outer.height < 2f) return;
        EditorGUI.DrawRect(outer, border);
        EditorGUI.DrawRect(new Rect(outer.x + 1f, outer.y + 1f,
            Mathf.Max(0f, outer.width - 2f), Mathf.Max(0f, outer.height - 2f)), fill);
    }

    // 部品名の小さなラベル。部品の内側にだけ置き、収まらない場合は描かない
    // （UI厳守事項: 文字の重なり・はみ出しを出さない）。
    private static void PvPartName(Rect area, float scale, int labelFs,
        float x, float y, float w, float h, string name, bool locked, Color color, TextAnchor anchor)
    {
        string text = name;
        if (locked)
        {
            string withLock = name + "（ロック中）";
            if (PreviewTextW(withLock, labelFs) <= w * scale - 10f) text = withLock;
        }
        var r = PvRect(area, scale, x, y, w, h);
        Rect lr;
        if (anchor == TextAnchor.MiddleCenter) lr = r;
        else if (anchor == TextAnchor.MiddleLeft)
            lr = new Rect(r.x + 4f, r.y, Mathf.Max(0f, r.width - 8f), r.height);
        else
            lr = new Rect(r.x + 4f, r.y + 2f, Mathf.Max(0f, r.width - 8f), labelFs + 4f);
        PvLabel(lr, text, labelFs, color, anchor, false);
    }

    // 単一行ラベル。推定の文字幅が枠を超える場合は描かない（はみ出し防止）。
    private static void PvLabel(Rect r, string text, int fontSize, Color color,
        TextAnchor anchor, bool bold)
    {
        if (r.width < 10f || r.height < fontSize + 2f) return;
        if (PreviewTextW(text, fontSize) > r.width - 2f) return;
        var style = new GUIStyle();
        style.fontSize = fontSize;
        style.wordWrap = false;
        style.alignment = anchor;
        style.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        style.normal.textColor = color;
        GUI.Label(r, text, style);
    }

    // 折り返しありの本文（吹き出し内のサンプル文用）。
    private static void PvWrapText(Rect r, string text, int fontSize, Color color)
    {
        if (r.width < 20f || r.height < fontSize + 2f) return;
        var style = new GUIStyle();
        style.fontSize = fontSize;
        style.wordWrap = true;
        style.alignment = TextAnchor.UpperLeft;
        style.normal.textColor = color;
        GUI.Label(r, text, style);
    }

    // MainGame.LayoutBubble と同じ組み立てで、サンプル文のときの吹き出し高さと
    // 内側の各要素の高さ・フォントサイズを見積もる。
    private static void PreviewBubbleLayout(UiSettings s,
        out float bubbleH, out float persH, out float dlgH, out int persFs, out int dlgFs)
    {
        float boxW = s.bubbleWidth - 2f * s.bubblePadding;
        int persLines;
        PreviewFitLines(PreviewPersonalitySample, s.personalityFontSize, s.personalityMinFontSize,
            boxW, 3, out persFs, out persLines);
        persH = Mathf.Max(30f, persLines * persFs * 1.5f + 12f);
        int dlgLines;
        PreviewFitLines(PreviewDialogueSample, s.dialogueFontSize, s.dialogueMinFontSize,
            boxW, 5, out dlgFs, out dlgLines);
        dlgH = Mathf.Max(44f, dlgLines * dlgFs * 1.5f + 16f);
        float y = s.bubbleTopPadding + s.nameHeight + 4f + persH + 8f;
        // 実行時と同じく、吹き出し全体が上限340pxを超える場合はフォントを下げて見積もる
        while (dlgFs > s.dialogueMinFontSize && y + dlgH + 8f + s.nextButtonHeight + 20f > 340f)
        {
            dlgFs--;
            dlgLines = PreviewLines(PreviewDialogueSample, dlgFs, boxW);
            dlgH = Mathf.Max(44f, dlgLines * dlgFs * 1.5f + 16f);
        }
        bubbleH = y + dlgH + 8f + s.nextButtonHeight + 20f;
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

    private static float GetFloat(UiSettings s, string name)
    {
        var v = FieldOf(name).GetValue(s);
        return v is int ? (float)(int)v : (float)v;
    }

    private static int GetInt(UiSettings s, string name)
    {
        var v = FieldOf(name).GetValue(s);
        return v is int ? (int)v : Mathf.RoundToInt((float)v);
    }

    private static bool GetBool(UiSettings s, string name)
    {
        return (bool)FieldOf(name).GetValue(s);
    }

    private static void SetFloat(UiSettings s, string name, float value)
    {
        var f = FieldOf(name);
        if (f.FieldType == typeof(int)) f.SetValue(s, Mathf.RoundToInt(value));
        else f.SetValue(s, value);
    }

    private static void SetInt(UiSettings s, string name, int value)
    {
        var f = FieldOf(name);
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
