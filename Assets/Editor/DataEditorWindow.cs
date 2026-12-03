using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// v46: データ編集ツール第1段階。「RenaiProto2 > データ編集」ウィンドウ。
// v47: 第2段階として評価シミュレータ（タブ4）を追加。シミュレータは
// evaluation.json と stories.json も読み込むが、書き込みは一切しない。
// v48: 第3段階としてテスト再生（タブ5）を追加し、データ編集ツールは全段階完了。
// テスト再生は開始状態を一時ファイル（プロジェクト直下の TestPlayState.json）で
// MainGame へ受け渡す。本番セーブは読み書きされない（TestPlayState 参照）。
// 対象は characters.json と words.json の3タブ:
//   タブ1 キャラ・質問（基本情報＋質問の編集）
//   タブ2 反応セリフ（キャラ×反応キー10種）
//   タブ3 単語辞書（176語の一覧・検索・追加・編集）
//   タブ4 シミュレータ（ゲーム本体と同じ計算で発言を評価する）
//   タブ5 テスト再生（指定したキャラ・場面・ステータスから Play 開始）
// 編集はメモリ上で行い、「保存」ボタンで一括書き出しする。
// 保存時は DataValidator のチェックを通ったものだけを書き出し、
// 書き出し前に DataBackups/ へ自動バックアップする（DataEditorCore 参照）。
// 書式はファイルごとのプロファイルで保持されるため、保存しても
// JSON の整形が崩れることはない。
public class DataEditorWindow : EditorWindow
{
    private const string DataDir = "Assets/Resources/data";
    private const string BackupRoot = "DataBackups";

    private Dictionary<string, object> charactersRoot;
    private Dictionary<string, object> wordsRoot;
    private Dictionary<string, object> stagesRoot;
    private Dictionary<string, object> evalRoot;
    private Dictionary<string, object> storiesRoot;
    private List<string> knownTags = new List<string>();
    private bool loaded;
    private bool dirty;
    private string loadError = "";
    private string statusMessage = "";
    private List<string> lastErrors = new List<string>();

    private int tabIndex;
    private int charIndex;
    private int questionIndex;
    private int wordIndex = -1;
    private string wordSearch = "";
    private string wordListFilter = "";
    private Vector2 scroll;
    private Vector2 wordListScroll;
    private Vector2 multiSelectScroll;

    private static readonly string[] TabNames = { "キャラ・質問", "反応セリフ", "単語辞書", "シミュレータ", "テスト再生" };
    private static readonly string[] PolarityValues = { "positive", "negative", "any" };
    private static readonly string[] PolarityLabels = { "肯定 (positive)", "否定 (negative)", "どちらでも (any)" };

    // 反応キーの表示名と、MainGame の反応→表情対応（DoSpeak 内の対応をそのまま併記）
    private static readonly string[] ReactionLabels =
    {
        "great（大成功）", "good（成功）", "bad（いまいち）", "terrible（失敗）",
        "confused（困惑）", "clarify（聞き返し）", "absurd（笑える）",
        "offtopic（話題ずれ）", "brief（短い返事）", "minimal（一言）"
    };
    private static readonly string[] ReactionExpressions =
    {
        "楽しそう", "笑顔", "悲しみ", "怒り", "通常",
        "通常", "笑顔", "通常", "笑顔", "通常"
    };

    [MenuItem("RenaiProto2/データ編集")]
    public static void Open()
    {
        GetWindow<DataEditorWindow>("データ編集");
    }

    private void OnEnable()
    {
        Load();
    }

    // ---------- 読み込み ----------

    private void Load()
    {
        loaded = false;
        loadError = "";
        try
        {
            charactersRoot = ReadJson("characters.json");
            wordsRoot = ReadJson("words.json");
            stagesRoot = ReadJson("stages.json");
            evalRoot = ReadJson("evaluation.json");
            storiesRoot = ReadJson("stories.json");
            knownTags = DataSets.CollectKnownTags(charactersRoot, wordsRoot);
            loaded = true;
            dirty = false;
            lastErrors = new List<string>();
            statusMessage = "読み込みました（単語 " + DataSets.WordList(wordsRoot).Count + " 語）";
            charIndex = 0;
            questionIndex = 0;
            wordIndex = -1;
        }
        catch (Exception e)
        {
            loadError = e.Message;
        }
    }

    private static Dictionary<string, object> ReadJson(string fileName)
    {
        string path = Path.Combine(DataDir, fileName);
        string text = File.ReadAllText(path, System.Text.Encoding.UTF8);
        var root = JsonParser.Parse(text) as Dictionary<string, object>;
        if (root == null) throw new InvalidOperationException(fileName + " の形式が不正です");
        return root;
    }

    // ---------- 描画 ----------

    private void OnGUI()
    {
        EditorGUILayout.LabelField("データ編集（第3段階：編集3タブ＋シミュレータ＋テスト再生）", EditorStyles.boldLabel);
        if (!loaded)
        {
            EditorGUILayout.HelpBox("データを読み込めませんでした: " + loadError, MessageType.Error);
            if (GUILayout.Button("再読み込み")) Load();
            return;
        }

        EditorGUILayout.LabelField(dirty ? "● 未保存の変更があります" : "変更はありません（保存済みの状態です）");
        if (statusMessage != "") EditorGUILayout.LabelField(statusMessage);

        EditorGUILayout.BeginHorizontal();
        EditorGUI.BeginDisabledGroup(!dirty);
        if (GUILayout.Button("保存", GUILayout.Width(120))) Save();
        EditorGUI.EndDisabledGroup();
        if (GUILayout.Button("チェックだけ実行", GUILayout.Width(140))) RunCheckOnly();
        if (GUILayout.Button("再読み込み（変更を破棄）", GUILayout.Width(180)))
        {
            if (!dirty || EditorUtility.DisplayDialog("データ編集", "未保存の変更を破棄して読み直しますか？", "破棄する", "やめる"))
                Load();
        }
        EditorGUILayout.EndHorizontal();

        if (lastErrors.Count > 0)
        {
            EditorGUILayout.HelpBox("保存時チェックのエラー（" + lastErrors.Count + "件）:\n" + string.Join("\n", lastErrors.ToArray()), MessageType.Error);
        }

        tabIndex = GUILayout.Toolbar(tabIndex, TabNames);
        scroll = EditorGUILayout.BeginScrollView(scroll);
        if (tabIndex == 0) DrawCharacterTab();
        else if (tabIndex == 1) DrawReactionTab();
        else if (tabIndex == 2) DrawWordTab();
        else if (tabIndex == 3) DrawSimulatorTab();
        else DrawTestPlayTab();
        EditorGUILayout.EndScrollView();
    }

    // ---------- 共通の編集部品 ----------

    private void MarkDirty()
    {
        dirty = true;
        statusMessage = "";
    }

    private void TextEdit(string label, string current, Action<string> setter)
    {
        string next = EditorGUILayout.TextField(label, current ?? "");
        if (next != (current ?? "")) { setter(next); MarkDirty(); }
    }

    private void TextAreaEdit(string label, string current, Action<string> setter)
    {
        EditorGUILayout.LabelField(label);
        string next = EditorGUILayout.TextArea(current ?? "", GUILayout.Height(40));
        if (next != (current ?? "")) { setter(next); MarkDirty(); }
    }

    private void ToggleEdit(string label, bool current, Action<bool> setter)
    {
        bool next = EditorGUILayout.Toggle(label, current);
        if (next != current) { setter(next); MarkDirty(); }
    }

    private void PopupEdit(string label, int current, string[] options, Action<int> setter)
    {
        int safe = current < 0 ? 0 : (current >= options.Length ? 0 : current);
        int next = EditorGUILayout.Popup(label, safe, options);
        if (next != safe) { setter(next); MarkDirty(); }
    }

    // 選択切り替え専用（データ自体は変えないので未保存扱いにしない）
    private void PopupSelect(string label, int current, string[] options, Action<int> setter)
    {
        int safe = current < 0 ? 0 : (current >= options.Length ? 0 : current);
        int next = EditorGUILayout.Popup(label, safe, options);
        if (next != safe) setter(next);
    }

    // 文字列リストの複数選択（タグ用）。候補は既知の集合だけを渡し、自由入力はさせない。
    private void TagMultiSelect(string label, Dictionary<string, object> owner, string key, List<string> candidates)
    {
        EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
        var current = GetStringList(owner, key);
        var next = new List<string>(current);
        int col = 0;
        EditorGUILayout.BeginHorizontal();
        foreach (var cand in candidates)
        {
            bool on = next.Contains(cand);
            bool nv = EditorGUILayout.Toggle(cand, on, GUILayout.Width(104));
            if (nv != on)
            {
                if (nv) next.Add(cand); else next.Remove(cand);
            }
            col++;
            if (col % 6 == 0) { EditorGUILayout.EndHorizontal(); EditorGUILayout.BeginHorizontal(); }
        }
        EditorGUILayout.EndHorizontal();
        if (!SameList(current, next)) { SetStringList(owner, key, next); MarkDirty(); }
    }

    // 文字列リストの複数選択（単語用）。検索で絞り込めるスクロール付き一覧。
    private void WordMultiSelect(string label, Dictionary<string, object> owner, string key, List<string> candidates)
    {
        EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
        wordListFilter = EditorGUILayout.TextField("絞り込み", wordListFilter);
        var current = GetStringList(owner, key);
        var next = new List<string>(current);
        multiSelectScroll = EditorGUILayout.BeginScrollView(multiSelectScroll, GUILayout.Height(110));
        foreach (var cand in candidates)
        {
            if (wordListFilter != "" && !cand.Contains(wordListFilter)) continue;
            bool on = next.Contains(cand);
            bool nv = EditorGUILayout.Toggle(cand, on);
            if (nv != on)
            {
                if (nv) next.Add(cand); else next.Remove(cand);
            }
        }
        EditorGUILayout.EndScrollView();
        EditorGUILayout.LabelField("選択中: " + string.Join("、", next.ToArray()));
        if (!SameList(current, next)) { SetStringList(owner, key, next); MarkDirty(); }
    }

    private static List<string> GetStringList(Dictionary<string, object> owner, string key)
    {
        object v;
        return owner != null && owner.TryGetValue(key, out v) ? J.StrList(v) : new List<string>();
    }

    private static void SetStringList(Dictionary<string, object> owner, string key, List<string> values)
    {
        var list = new List<object>();
        foreach (var s in values) list.Add(s);
        owner[key] = list;
    }

    private static bool SameList(List<string> a, List<string> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
        return true;
    }

    private Dictionary<string, object> SelectedChar()
    {
        var chars = DataSets.CharList(charactersRoot);
        if (chars.Count == 0) return null;
        if (charIndex < 0 || charIndex >= chars.Count) charIndex = 0;
        return chars[charIndex] as Dictionary<string, object>;
    }

    private void DrawCharPopup()
    {
        var chars = DataSets.CharList(charactersRoot);
        var names = new string[chars.Count];
        for (int i = 0; i < chars.Count; i++)
        {
            var c = chars[i] as Dictionary<string, object>;
            names[i] = J.GetStr(c, "name") + "（" + J.GetStr(c, "id") + "）";
        }
        PopupSelect("キャラ", charIndex, names, v => { charIndex = v; questionIndex = 0; });
    }

    // ---------- タブ1: キャラ・質問 ----------

    private void DrawCharacterTab()
    {
        DrawCharPopup();
        var ch = SelectedChar();
        if (ch == null) { EditorGUILayout.LabelField("キャラがありません"); return; }

        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("基本情報", EditorStyles.boldLabel);
        TextEdit("名前", J.GetStr(ch, "name"), v => ch["name"] = v);
        TextAreaEdit("性格", J.GetStr(ch, "personality"), v => ch["personality"] = v);
        EditorGUILayout.LabelField("ステージ: " + J.GetStr(ch, "stage_id") + "（ここでは変更しません）");
        TagMultiSelect("好きな話題タグ (liked_tags)", ch, "liked_tags", knownTags);
        WordMultiSelect("好きな単語 (liked_words)", ch, "liked_words", DataSets.WordTexts(wordsRoot));
        WordMultiSelect("嫌いな単語 (disliked_words)", ch, "disliked_words", DataSets.WordTexts(wordsRoot));
        WordMultiSelect("好みの語尾 (preferred_endings)", ch, "preferred_endings", EndingWordTexts());

        EditorGUILayout.Space(10);
        EditorGUILayout.LabelField("質問", EditorStyles.boldLabel);
        var questions = J.GetList(ch, "questions");
        var qlabels = new string[questions.Count];
        for (int i = 0; i < questions.Count; i++)
        {
            var q = questions[i] as Dictionary<string, object>;
            string t = J.GetStr(q, "text");
            qlabels[i] = "Q" + (i + 1) + ": " + (t.Length > 28 ? t.Substring(0, 28) + "…" : t);
        }
        PopupSelect("質問の選択", questionIndex, qlabels, v => questionIndex = v);
        if (questions.Count == 0) return;
        if (questionIndex < 0 || questionIndex >= questions.Count) questionIndex = 0;
        var qq = questions[questionIndex] as Dictionary<string, object>;
        if (qq == null) return;

        TextAreaEdit("質問文", J.GetStr(qq, "text"), v => qq["text"] = v);
        TagMultiSelect("話題タグ (topic_tags)", qq, "topic_tags", knownTags);
        int polIndex = Array.IndexOf(PolarityValues, J.GetStr(qq, "expected_polarity", "any"));
        PopupEdit("期待する向き (expected_polarity)", polIndex, PolarityLabels, v => qq["expected_polarity"] = PolarityValues[v]);
        ToggleEdit("一言返事OK (short_ok)", J.GetBool(qq, "short_ok"), v => qq["short_ok"] = v);
        bool hasMin = qq.ContainsKey("min_affection");
        ToggleEdit("解放条件 (min_affection) あり", hasMin, v =>
        {
            if (v) qq["min_affection"] = 20.0;
            else qq.Remove("min_affection");
        });
        if (qq.ContainsKey("min_affection"))
        {
            int cur = J.GetInt(qq, "min_affection");
            int next = EditorGUILayout.IntField("解放に必要な好感度", cur);
            if (next != cur) { qq["min_affection"] = (double)next; MarkDirty(); }
        }
    }

    private List<string> EndingWordTexts()
    {
        var result = new List<string>();
        foreach (var o in DataSets.WordList(wordsRoot))
        {
            var w = o as Dictionary<string, object>;
            if (w != null && J.GetStr(w, "category") == "ending") result.Add(J.GetStr(w, "text"));
        }
        return result;
    }

    // ---------- タブ2: 反応セリフ ----------

    private void DrawReactionTab()
    {
        DrawCharPopup();
        var ch = SelectedChar();
        if (ch == null) return;
        EditorGUILayout.LabelField("反応キーごとに、表示されるセリフを編集します。数値と演出が一致するよう、対応する表情も併記しています。");
        var reactions = ch.ContainsKey("reactions") ? ch["reactions"] as Dictionary<string, object> : null;
        if (reactions == null) { EditorGUILayout.LabelField("reactions がありません"); return; }

        for (int k = 0; k < DataValidator.ReactionKeys.Length; k++)
        {
            string key = DataValidator.ReactionKeys[k];
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField(ReactionLabels[k] + "　対応する表情: " + ReactionExpressions[k], EditorStyles.boldLabel);
            object raw;
            var lines = reactions.TryGetValue(key, out raw) ? raw as List<object> : null;
            if (lines == null)
            {
                EditorGUILayout.LabelField("（未登録です）");
                if (GUILayout.Button("セリフを追加して作成", GUILayout.Width(180)))
                {
                    reactions[key] = new List<object> { "" };
                    MarkDirty();
                }
                continue;
            }
            for (int i = 0; i < lines.Count; i++)
            {
                int idx = i;
                EditorGUILayout.BeginHorizontal();
                string cur = lines[idx] as string ?? "";
                string next = EditorGUILayout.TextField(cur);
                if (next != cur) { lines[idx] = next; MarkDirty(); }
                if (GUILayout.Button("削除", GUILayout.Width(52)))
                {
                    lines.RemoveAt(idx);
                    MarkDirty();
                    EditorGUILayout.EndHorizontal();
                    break;
                }
                EditorGUILayout.EndHorizontal();
            }
            if (GUILayout.Button("＋ セリフを追加", GUILayout.Width(140)))
            {
                lines.Add("");
                MarkDirty();
            }
        }
    }

    // ---------- タブ3: 単語辞書 ----------

    private void DrawWordTab()
    {
        var words = DataSets.WordList(wordsRoot);
        EditorGUILayout.BeginHorizontal();
        wordSearch = EditorGUILayout.TextField("検索（表記・読み仮名）", wordSearch);
        if (GUILayout.Button("＋ 新しい単語を追加", GUILayout.Width(160)))
        {
            var nw = new Dictionary<string, object>();
            nw["text"] = "新しい単語";
            nw["reading"] = "";
            nw["category"] = "target";
            nw["tags"] = new List<object>();
            words.Add(nw);
            wordIndex = words.Count - 1;
            MarkDirty();
        }
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.LabelField("単語数: " + words.Count);

        EditorGUILayout.BeginHorizontal();
        // 左: 一覧
        wordListScroll = EditorGUILayout.BeginScrollView(wordListScroll, GUILayout.Width(300), GUILayout.Height(420));
        for (int i = 0; i < words.Count; i++)
        {
            var w = words[i] as Dictionary<string, object>;
            if (w == null) continue;
            string t = J.GetStr(w, "text");
            string r = J.GetStr(w, "reading");
            if (wordSearch != "" && !t.Contains(wordSearch) && !r.Contains(wordSearch)) continue;
            string label = (i == wordIndex ? "▶ " : "") + t + "（" + r + "）";
            if (GUILayout.Button(label)) wordIndex = i;
        }
        EditorGUILayout.EndScrollView();

        // 右: 編集
        EditorGUILayout.BeginVertical();
        if (wordIndex >= 0 && wordIndex < words.Count)
        {
            var w = words[wordIndex] as Dictionary<string, object>;
            if (w != null)
            {
                TextEdit("表記 (text)", J.GetStr(w, "text"), v => w["text"] = v);
                TextEdit("読み仮名 (reading)", J.GetStr(w, "reading"), v => w["reading"] = v);
                List<string> catIds, catLabels;
                DataSets.Categories(wordsRoot, out catIds, out catLabels);
                var catDisplay = new string[catIds.Count];
                for (int i = 0; i < catIds.Count; i++) catDisplay[i] = catLabels[i] + " (" + catIds[i] + ")";
                int catIndex = catIds.IndexOf(J.GetStr(w, "category"));
                PopupEdit("カテゴリ (category)", catIndex, catDisplay, v => w["category"] = catIds[v]);
                TagMultiSelect("タグ (tags)", w, "tags", knownTags);
                EditorGUILayout.Space(8);
                if (GUILayout.Button("この単語を削除", GUILayout.Width(160)))
                {
                    string t = J.GetStr(w, "text");
                    if (EditorUtility.DisplayDialog("単語の削除", "「" + t + "」を削除しますか？\nキャラの好きな単語などから参照されている場合は、保存時チェックで検出されます。", "削除する", "やめる"))
                    {
                        words.RemoveAt(wordIndex);
                        wordIndex = -1;
                        MarkDirty();
                    }
                }
            }
        }
        else
        {
            EditorGUILayout.LabelField("左の一覧から単語を選んでください");
        }
        EditorGUILayout.EndVertical();
        EditorGUILayout.EndHorizontal();
    }

    // ---------- タブ4: 評価シミュレータ ----------

    private int simCharIndex;
    private int simQuestionIndex;
    private int simAffection;
    private int simTrust;
    private int simFun;
    private string simSearch = "";
    private string simConvertText = "";
    private string simConvertNote = "";
    private List<Dictionary<string, object>> simTokens = new List<Dictionary<string, object>>();
    private bool simHasResult;
    private Dictionary<string, object> simEvalResult;
    private SentenceAnalyzer.Analysis simAnalysis;
    private ReactionResolver.Outcome simOutcome;
    private Vector2 simWordScroll;

    private Dictionary<string, object> SimChar()
    {
        var chars = DataSets.CharList(charactersRoot);
        if (chars.Count == 0) return null;
        if (simCharIndex < 0 || simCharIndex >= chars.Count) simCharIndex = 0;
        return chars[simCharIndex] as Dictionary<string, object>;
    }

    private void DrawSimulatorTab()
    {
        EditorGUILayout.LabelField("ゲーム本体と同じ計算（Evaluator／SentenceAnalyzer／ReactionResolver）で発言を評価します。", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("このウィンドウで編集中のデータ（未保存分を含みます）を使って計算します。データファイルへの書き込みはしません。");

        var chars = DataSets.CharList(charactersRoot);
        var names = new string[chars.Count];
        for (int i = 0; i < chars.Count; i++)
        {
            var c = chars[i] as Dictionary<string, object>;
            names[i] = J.GetStr(c, "name") + "（" + J.GetStr(c, "id") + "）";
        }
        PopupSelect("キャラ", simCharIndex, names, v => { simCharIndex = v; simQuestionIndex = 0; simHasResult = false; });
        var ch = SimChar();
        if (ch == null) { EditorGUILayout.LabelField("キャラがありません"); return; }

        var questions = J.GetList(ch, "questions");
        var qlabels = new string[questions.Count];
        for (int i = 0; i < questions.Count; i++)
        {
            var q = questions[i] as Dictionary<string, object>;
            string t = J.GetStr(q, "text");
            qlabels[i] = "Q" + (i + 1) + ": " + (t.Length > 28 ? t.Substring(0, 28) + "…" : t);
        }
        PopupSelect("質問", simQuestionIndex, qlabels, v => { simQuestionIndex = v; simHasResult = false; });
        if (questions.Count == 0) return;
        if (simQuestionIndex < 0 || simQuestionIndex >= questions.Count) simQuestionIndex = 0;

        simAffection = EditorGUILayout.IntField("現在の好感度（-20〜100）", simAffection);
        simTrust = EditorGUILayout.IntField("現在の信頼度（0〜100）", simTrust);
        simFun = EditorGUILayout.IntField("現在の面白さ（0〜100）", simFun);

        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("文の組み立て", EditorStyles.boldLabel);
        var texts = new List<string>();
        foreach (var tk in simTokens) texts.Add(J.GetStr(tk, "text"));
        EditorGUILayout.LabelField("文: " + (texts.Count > 0 ? "「" + string.Join("", texts.ToArray()) + "」" : "（無言）"));
        int removeIndex = -1;
        int col = 0;
        EditorGUILayout.BeginHorizontal();
        for (int i = 0; i < simTokens.Count; i++)
        {
            string label = J.GetStr(simTokens[i], "text") + (J.GetStr(simTokens[i], "category") == "free" ? "（自由）" : "") + " ✕";
            if (GUILayout.Button(label, GUILayout.Width(150))) removeIndex = i;
            col++;
            if (col % 4 == 0) { EditorGUILayout.EndHorizontal(); EditorGUILayout.BeginHorizontal(); }
        }
        EditorGUILayout.EndHorizontal();
        if (removeIndex >= 0) { simTokens.RemoveAt(removeIndex); simHasResult = false; }
        if (simTokens.Count > 0 && GUILayout.Button("全ての単語を外す", GUILayout.Width(160))) { simTokens.Clear(); simHasResult = false; }

        EditorGUILayout.Space(6);
        simSearch = EditorGUILayout.TextField("単語検索（表記・読み仮名）", simSearch);
        var candidates = SimCandidates();
        simWordScroll = EditorGUILayout.BeginScrollView(simWordScroll, GUILayout.Height(120));
        col = 0;
        EditorGUILayout.BeginHorizontal();
        foreach (var cand in candidates)
        {
            if (GUILayout.Button(J.GetStr(cand, "text"), GUILayout.Width(150))) { simTokens.Add(cand); simHasResult = false; }
            col++;
            if (col % 4 == 0) { EditorGUILayout.EndHorizontal(); EditorGUILayout.BeginHorizontal(); }
        }
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.EndScrollView();

        EditorGUILayout.Space(6);
        simConvertText = EditorGUILayout.TextField("打って変換する文章", simConvertText);
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("⌨ 打って変換", GUILayout.Width(140))) SimConvert();
        if (GUILayout.Button("そのまま使う（自由ワード）", GUILayout.Width(200))) SimAddFree();
        EditorGUILayout.EndHorizontal();
        if (simConvertNote != "") EditorGUILayout.LabelField(simConvertNote);

        EditorGUILayout.Space(8);
        if (GUILayout.Button("▶ 評価する", GUILayout.Width(160))) RunSimulator(ch, questions[simQuestionIndex] as Dictionary<string, object>);

        if (simHasResult && simOutcome != null) DrawSimulatorResult(ch);
    }

    private List<Dictionary<string, object>> SimCandidates()
    {
        var words = DataSets.WordList(wordsRoot);
        var result = new List<Dictionary<string, object>>();
        if (simSearch == "")
        {
            foreach (var o in words)
            {
                var w = o as Dictionary<string, object>;
                if (w != null) result.Add(w);
                if (result.Count >= 24) break;
            }
            return result;
        }
        foreach (var w in WordSegmenter.Suggest(simSearch, words, 8)) result.Add(w);
        foreach (var o in words)
        {
            var w = o as Dictionary<string, object>;
            if (w == null || result.Contains(w)) continue;
            if (J.GetStr(w, "text").Contains(simSearch) || J.GetStr(w, "reading").Contains(simSearch)) result.Add(w);
            if (result.Count >= 24) break;
        }
        return result;
    }

    private void SimConvert()
    {
        if (simConvertText == "") return;
        string unmatched;
        var seg = WordSegmenter.Segment(simConvertText, DataSets.WordList(wordsRoot), out unmatched);
        foreach (var w in seg) simTokens.Add(w);
        if (unmatched != "")
        {
            simConvertText = unmatched;
            simConvertNote = "変換できなかった部分: 「" + unmatched + "」（単語検索で探すか、「そのまま使う」で自由ワードにできます）";
        }
        else
        {
            simConvertText = "";
            simConvertNote = seg.Count > 0 ? "変換しました: " + seg.Count + " 語" : "変換できる単語がありませんでした";
        }
        simHasResult = false;
    }

    private void SimAddFree()
    {
        string s = simConvertText ?? "";
        s = s.Replace(" ", "").Replace("　", "").Replace("、", "").Replace("。", "")
             .Replace("\"", "").Replace("\\", "");
        if (s.Length == 0) { simConvertNote = "自由ワードにする文章が入力されていません"; return; }
        if (s.Length > 12) s = s.Substring(0, 12);
        var w = new Dictionary<string, object>();
        w["text"] = s;
        w["category"] = "free";
        w["tags"] = new List<object>();
        simTokens.Add(w);
        simConvertText = "";
        simConvertNote = "自由ワード「" + s + "」を追加しました（本編では聞き返しになります）";
        simHasResult = false;
    }

    private void RunSimulator(Dictionary<string, object> ch, Dictionary<string, object> question)
    {
        if (ch == null || question == null) return;
        var cfg = J.GetDict(evalRoot, "scores");
        simEvalResult = Evaluator.Evaluate(simTokens, ch, question, cfg);
        simAnalysis = SentenceAnalyzer.Analyze(simTokens, ch, question, cfg, simAffection, simEvalResult);
        simOutcome = ReactionResolver.Resolve(simTokens, simEvalResult, simAnalysis, simAffection);
        simHasResult = true;
    }

    private void DrawSimulatorResult(Dictionary<string, object> ch)
    {
        var o = simOutcome;
        EditorGUILayout.Space(10);
        EditorGUILayout.LabelField("評価結果", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Evaluator スコア: " + J.GetInt(simEvalResult, "score"));
        var reasons = simEvalResult["reasons"] as List<string> ?? new List<string>();
        foreach (var r in reasons) EditorGUILayout.LabelField("・" + r);
        EditorGUILayout.LabelField("文章解析: " + simAnalysis.Summary());
        EditorGUILayout.LabelField("解析補正: " + Signed(simAnalysis.modifier));
        EditorGUILayout.LabelField("最終delta: " + Signed(o.delta) + "　→　好感度 " + simAffection + " → " + ClampInt(simAffection + o.delta, -20, 100));
        int rk = Array.IndexOf(DataValidator.ReactionKeys, o.reactionKey);
        string rkLabel = rk >= 0 ? ReactionLabels[rk] : o.reactionKey;
        EditorGUILayout.LabelField("段位キー: " + o.key + "　／　反応キー: " + rkLabel + "（" + o.reactionKey + "）");
        EditorGUILayout.LabelField("信頼度: " + Signed(o.trustDelta) + "　→　" + simTrust + " → " + ClampInt(simTrust + o.trustDelta, 0, 100));
        EditorGUILayout.LabelField("面白さ: " + Signed(o.funDelta) + "　→　" + simFun + " → " + ClampInt(simFun + o.funDelta, 0, 100));
        if (o.unknownWord != "")
            EditorGUILayout.LabelField("知らない言葉「" + o.unknownWord + "」が含まれます。本編では聞き返しになり、教えるパネルが出ます。");

        string fog = FindFlagOnGood(J.GetStr(ch, "id"), simQuestionIndex);
        if (fog != "")
        {
            var story = J.GetDict(J.GetDict(storiesRoot, "stories"), J.GetStr(ch, "id"));
            string flagLabel = J.GetStr(J.GetDict(story, "flag_labels"), fog);
            string name = flagLabel != "" ? fog + "（" + flagLabel + "）" : fog;
            EditorGUILayout.LabelField("flag_on_good「" + name + "」: " + (o.flagReached ? "立ちます" : "立ちません") + "（立つ条件: 評価が great/good で、文が崩れず、話題が合っていて、知らない言葉が無いこと）");
        }

        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("表示される反応セリフ（本編では発言回数でローテーションします）", EditorStyles.boldLabel);
        var reactions = J.GetDict(ch, "reactions");
        var lines = J.GetList(reactions, o.reactionKey);
        if (lines.Count == 0) EditorGUILayout.LabelField("（この反応キーのセリフは未登録です）");
        foreach (var line in lines) EditorGUILayout.LabelField("「" + J.Str(line, "") + "」");
    }

    private string FindFlagOnGood(string charId, int questionIndex)
    {
        if (storiesRoot == null) return "";
        var story = J.GetDict(J.GetDict(storiesRoot, "stories"), charId);
        if (story.Count == 0) return "";
        foreach (var phaseObj in J.GetList(story, "phases"))
        {
            var phase = phaseObj as Dictionary<string, object>;
            if (phase == null) continue;
            string f = FindFlagInBeats(J.GetList(phase, "beats"), questionIndex);
            if (f != "") return f;
        }
        return FindFlagInBeats(J.GetList(story, "beats"), questionIndex);
    }

    private static string FindFlagInBeats(List<object> beats, int questionIndex)
    {
        foreach (var b in beats)
        {
            var beat = b as Dictionary<string, object>;
            if (beat == null || !beat.ContainsKey("question_index")) continue;
            if (J.GetInt(beat, "question_index") != questionIndex) continue;
            string f = J.GetStr(beat, "flag_on_good");
            if (f != "") return f;
        }
        return "";
    }

    private static string Signed(int v)
    {
        return v >= 0 ? "+" + v : v.ToString();
    }

    private static int ClampInt(int v, int min, int max)
    {
        return v < min ? min : (v > max ? max : v);
    }

    // ---------- タブ5: テスト再生 ----------

    private int tpCharIndex;
    private int tpPhaseIndex;
    private int tpAskIndex;
    private int tpAffection;
    private int tpTrust;
    private int tpFun;
    private bool tpFlagHerb;
    private bool tpFlagConfession;
    private string tpMessage = "";

    private void DrawTestPlayTab()
    {
        EditorGUILayout.LabelField("指定したキャラ・場面・ステータスから Play モードで開始します。", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("テスト再生中は本番セーブを読み書きしません。開始状態は一時ファイル（プロジェクト直下の TestPlayState.json）で受け渡し、ゲーム起動時に消費（削除）されます。再生終了時にも自動削除され、残っていても10分で失効するので、通常起動に影響しません。", MessageType.Info);

        var chars = DataSets.CharList(charactersRoot);
        var names = new string[chars.Count];
        for (int i = 0; i < chars.Count; i++)
        {
            var c = chars[i] as Dictionary<string, object>;
            names[i] = J.GetStr(c, "name") + "（" + J.GetStr(c, "id") + "）";
        }
        PopupSelect("キャラ", tpCharIndex, names, v => { tpCharIndex = v; tpPhaseIndex = 0; tpAskIndex = 0; });
        if (chars.Count == 0) return;
        if (tpCharIndex < 0 || tpCharIndex >= chars.Count) tpCharIndex = 0;
        var ch = chars[tpCharIndex] as Dictionary<string, object>;
        string cid = J.GetStr(ch, "id");
        var story = J.GetDict(J.GetDict(storiesRoot, "stories"), cid);
        var phases = J.GetList(story, "phases");

        List<object> targetBeats;
        if (phases.Count > 0)
        {
            var plabels = new string[phases.Count];
            for (int i = 0; i < phases.Count; i++)
            {
                var ph = phases[i] as Dictionary<string, object>;
                plabels[i] = J.GetStr(ph, "title", J.GetStr(ph, "id"));
            }
            PopupSelect("開始フェーズ（章）", tpPhaseIndex, plabels, v => { tpPhaseIndex = v; tpAskIndex = 0; });
            if (tpPhaseIndex < 0 || tpPhaseIndex >= phases.Count) tpPhaseIndex = 0;
            targetBeats = J.GetList(phases[tpPhaseIndex] as Dictionary<string, object>, "beats");
        }
        else
        {
            EditorGUILayout.LabelField("このキャラにはフェーズ制がありません。物語の質問位置から開始します。");
            targetBeats = J.GetList(story, "beats");
        }

        var askOptions = new List<string>();
        foreach (var b in targetBeats)
        {
            var beat = b as Dictionary<string, object>;
            if (beat == null || J.GetStr(beat, "type", "narration") != "ask") continue;
            int qi = J.GetInt(beat, "question_index", 0);
            var qs = J.GetList(ch, "questions");
            string qt = (qi >= 0 && qi < qs.Count) ? J.GetStr(qs[qi] as Dictionary<string, object>, "text") : "";
            if (qt.Length > 26) qt = qt.Substring(0, 26) + "…";
            askOptions.Add((askOptions.Count + 1) + "番目の質問（Q" + (qi + 1) + ": " + qt + "）");
        }
        if (askOptions.Count == 0)
        {
            EditorGUILayout.LabelField("（この範囲には質問がありません。先頭から開始します）");
            tpAskIndex = 0;
        }
        else
        {
            PopupSelect("開始する質問", tpAskIndex, askOptions.ToArray(), v => tpAskIndex = v);
            if (tpAskIndex < 0 || tpAskIndex >= askOptions.Count) tpAskIndex = 0;
        }

        tpAffection = EditorGUILayout.IntField("好感度（-20〜100）", tpAffection);
        tpTrust = EditorGUILayout.IntField("信頼度（0〜100）", tpTrust);
        tpFun = EditorGUILayout.IntField("面白さ（0〜100）", tpFun);

        if (phases.Count > 0)
        {
            var flagLabels = J.GetDict(story, "flag_labels");
            string herbLabel = J.GetStr(flagLabels, "helped_herb");
            string confLabel = J.GetStr(flagLabels, "confessed_well");
            tpFlagHerb = EditorGUILayout.Toggle("フラグ helped_herb" + (herbLabel != "" ? "（" + herbLabel + "）" : ""), tpFlagHerb);
            tpFlagConfession = EditorGUILayout.Toggle("フラグ confessed_well" + (confLabel != "" ? "（" + confLabel + "）" : ""), tpFlagConfession);
        }

        EditorGUILayout.Space(8);
        EditorGUI.BeginDisabledGroup(EditorApplication.isPlaying);
        if (GUILayout.Button("▶ この条件でテスト再生開始", GUILayout.Width(220))) StartTestPlay(ch, phases);
        EditorGUI.EndDisabledGroup();
        if (EditorApplication.isPlaying) EditorGUILayout.LabelField("再生中です。停止してから開始してください。");
        if (File.Exists(TestPlayState.FilePath()))
        {
            EditorGUILayout.LabelField("一時ファイルが残っています（未消費）: " + TestPlayState.FileName);
            if (GUILayout.Button("一時ファイルを削除", GUILayout.Width(180)))
            {
                TestPlayState.DeleteFile();
                tpMessage = "一時ファイルを削除しました";
            }
        }
        if (tpMessage != "") EditorGUILayout.LabelField(tpMessage);
    }

    private void StartTestPlay(Dictionary<string, object> ch, List<object> phases)
    {
        var st = new TestPlayState.State();
        st.characterId = J.GetStr(ch, "id");
        if (phases.Count > 0)
        {
            if (tpPhaseIndex < 0 || tpPhaseIndex >= phases.Count) tpPhaseIndex = 0;
            st.phaseId = J.GetStr(phases[tpPhaseIndex] as Dictionary<string, object>, "id");
            if (tpFlagHerb) st.flags.Add("helped_herb");
            if (tpFlagConfession) st.flags.Add("confessed_well");
        }
        st.startAsk = tpAskIndex;
        st.affection = tpAffection;
        st.trust = tpTrust;
        st.fun = tpFun;
        File.WriteAllText(TestPlayState.FilePath(), TestPlayState.BuildJson(st, TestPlayState.UnixNow()));
        tpMessage = "開始状態を書き出しました。Play モードに入ります（10分以内に起動されなければ失効します）";
        EditorApplication.isPlaying = true;
    }

    // ---------- 保存・チェック ----------

    private void RunCheckOnly()
    {
        lastErrors = DataValidator.Validate(charactersRoot, wordsRoot, stagesRoot, knownTags);
        statusMessage = lastErrors.Count == 0
            ? "チェック結果: エラーはありません"
            : "チェック結果: エラーが " + lastErrors.Count + " 件あります";
    }

    private void Save()
    {
        lastErrors = DataValidator.Validate(charactersRoot, wordsRoot, stagesRoot, knownTags);
        if (lastErrors.Count > 0)
        {
            statusMessage = "チェックでエラーが " + lastErrors.Count + " 件あるため、保存を止めました";
            EditorUtility.DisplayDialog("データ編集", "保存時チェックでエラーが " + lastErrors.Count + " 件あります。\nウィンドウ内のエラー一覧を直してから保存してください。", "OK");
            return;
        }
        var files = new List<DataFileStore.FileContent>
        {
            new DataFileStore.FileContent
            {
                Path = Path.Combine(DataDir, "characters.json"),
                Text = DataJsonWriter.Serialize(charactersRoot, DataJsonProfile.Characters)
            },
            new DataFileStore.FileContent
            {
                Path = Path.Combine(DataDir, "words.json"),
                Text = DataJsonWriter.Serialize(wordsRoot, DataJsonProfile.Words)
            }
        };
        string backupDir = DataFileStore.BackupAndWriteAll(BackupRoot, DateTime.Now, files);
        AssetDatabase.Refresh();
        dirty = false;
        statusMessage = "保存しました（バックアップ: " + backupDir + "）";
    }
}

// v48: テスト再生の一時ファイルは、再生が終わってエディタに戻ったときに自動削除する。
// ゲーム側でも起動時に消費（削除）されるため、二重に消えても問題ない。
[InitializeOnLoad]
public static class TestPlayStateCleanup
{
    static TestPlayStateCleanup()
    {
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.EnteredEditMode) TestPlayState.DeleteFile();
    }
}
