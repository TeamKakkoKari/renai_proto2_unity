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
            note = "余白と最小文字サイズは、実行時に文字量へ合わせて吹き出しを組み直すための値です（プレビューには反映されません）。吹き出しの高さはセリフ量で自動計算されるため、設定項目はありません。",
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
            EditorGUILayout.HelpBox("再生中はプレビューを反映しません。値の編集と保存のみできます（再生を止めるとプレビューできます）。", MessageType.Warning);
        }
        else if (FindSceneRoot() == null)
        {
            EditorGUILayout.HelpBox("シーンに生成済みのUIが見つかりません。「RenaiProto2 > UIをシーンに生成」で生成すると、変更がその場でプレビューされます（今は保存のみ行います）。", MessageType.Info);
        }
        if (captureMessage != null) EditorGUILayout.HelpBox(captureMessage, MessageType.Info);

        var names = new string[Parts.Count];
        for (int i = 0; i < Parts.Count; i++) names[i] = Parts[i].tabName;
        tabIndex = EditorGUILayout.Toolbar(tabIndex, names);

        scroll = EditorGUILayout.BeginScrollView(scroll);
        DrawPart(Parts[tabIndex]);
        EditorGUILayout.EndScrollView();

        DrawFooter();
        DrawValidation();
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
