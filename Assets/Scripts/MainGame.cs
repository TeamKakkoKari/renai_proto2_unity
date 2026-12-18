using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

// ことばを紡ぐ恋愛シミュレーション（プロトタイプ2）Unity移植版。
// Godot版 main.gd の移植。全画面ノベルUI: 立ち絵(中央・上段) + 画面下の下段。
// v62: 場面切り替えレイアウト。下段は場面A（セリフ欄＋評価カード）と
// 場面B（質問1行＋単語パレット＋発言パネル）が入れ替わり、使わない側は完全に消える。
public class MainGame : MonoBehaviour
{
    private Dictionary<string, object> dataWords = new Dictionary<string, object>();
    private Dictionary<string, Dictionary<string, object>> wordsByText = new Dictionary<string, Dictionary<string, object>>();
    private List<Dictionary<string, object>> characters = new List<Dictionary<string, object>>();
    private List<Dictionary<string, object>> stages = new List<Dictionary<string, object>>();
    private Dictionary<string, object> stories = new Dictionary<string, object>();
    private Dictionary<string, object> evalCfg = new Dictionary<string, object>();
    private List<object> affectionLevels = new List<object>();
    private float timeLimit = 60f;

    private Dictionary<string, object> currentChar = new Dictionary<string, object>();
    private Dictionary<string, object> currentStage = new Dictionary<string, object>();
    private Dictionary<string, int> affection = new Dictionary<string, int>();
    private Dictionary<string, int> fun = new Dictionary<string, int>();
    private Dictionary<string, int> trust = new Dictionary<string, int>();
    private readonly HashSet<string> favoriteWords = new HashSet<string>();
    private List<Dictionary<string, object>> selected = new List<Dictionary<string, object>>();
    private int selectedChip = -1;
    private int turnCount = 0;
    private List<object> beats = new List<object>();
    private int storyPos = 0;
    private string phase = "story"; // story | ask | reaction
    private Dictionary<string, object> activeQuestion = new Dictionary<string, object>();
    private float timeLeft = 0f;
    private List<string[]> backlog = new List<string[]>();
    private bool typing = false;
    private float typePos = 0f;
    private const float TypeSpeed = 30f;
    private string fullText = "";
    private bool pendingTurn = false;
    // ルート進行（フェーズ制ストーリー用。stories.json に phases を持つキャラだけ使う）
    private Dictionary<string, string> routePhase = new Dictionary<string, string>();
    private Dictionary<string, HashSet<string>> routeFlags = new Dictionary<string, HashSet<string>>();
    private Dictionary<string, string> routeDone = new Dictionary<string, string>();
    // v48: テスト再生（データ編集ツール第3段階）の状態
    private bool testPlayMode;
    private TestPlayState.State testState;
    private int testSkipAsks = -1;
    private GameObject testPlayBadge;
    private Dictionary<string, string> backgrounds = new Dictionary<string, string>();
    private bool phaseMode = false;
    private Dictionary<string, object> currentPhase = new Dictionary<string, object>();
    private Dictionary<string, object> activeBeat = new Dictionary<string, object>();
    private GameObject resultScreen;
    private Text resultTitleLabel;
    private Text resultBodyLabel;
    private int runAsks = 0;
    private int runGreat = 0;
    private int runGood = 0;
    private string pendingEnding = "";
    private string phaseIntroNote = "";
    private int negPhaseEnds = 0;
    private readonly List<Dictionary<string, object>> learnedWords = new List<Dictionary<string, object>>();
    private string pendingTeachWord = "";
    private GameObject teachScreen;
    private Text teachTitleLabel;
    private Text teachBodyLabel;
    private GameObject teachCatGroup;
    private GameObject teachSentGroup;
    private string teachWord = "";
    private string teachCategory = "";
    private string screen = "title"; // title | map | game
    private System.Random rng = new System.Random();

    private Font jpFont;
    private RectTransform root;
    // シーンに生成済みのUIを使う間は、手動編集を尊重してレイアウトを上書きしない
    private bool preserveLayout;
    // v43: UI調整ツール第1段階。配置・文字サイズは UiSettings（設定アセット）から読む。
    // アセットが無ければ UiSettings の初期値（従来のコード内数値と同値）で動く。
    private UiSettings uiSettings;
    private UiSettings S { get { return uiSettings != null ? uiSettings : UiSettings.Defaults; } }
    // 設定適用の対象部品（ロック判定用）。構築・レイアウト処理の入口で切り替える
    private enum UiPart { None, Bubble, Portrait, TopBar, AskPanel, Palette, EvalCard }
    private UiPart currentPart = UiPart.None;
    private bool CurrentPartLocked
    {
        get
        {
            switch (currentPart)
            {
                case UiPart.Bubble: return S.bubbleLocked;
                case UiPart.Portrait: return S.portraitLocked;
                case UiPart.TopBar: return S.topBarLocked;
                case UiPart.AskPanel: return S.askPanelLocked;
                case UiPart.Palette: return S.paletteLocked;
                case UiPart.EvalCard: return S.evalCardLocked;
                default: return false;
            }
        }
    }
    private Image bgSky;
    private Image bgGround;
    private RawImage bgArt;
    private RectTransform portraitBox;
    private RawImage portraitImg;
    // 瞬きアニメーション（characters.json の blink にフレームがあるキャラ・表情だけ動く）
    private System.Collections.Generic.List<Texture2D> blinkFrames;
    private float blinkTimer;
    private float blinkWait = 2f;
    private int blinkIndex = -1; // -1 = 目を開けて待機中
    private Text nameLabel;
    private Text dialogueLabel;
    private Text personalityLabel;
    private Button nextButton;
    private Text affectionLabel;
    private Text funLabel;
    private RectTransform affFillRt;
    private RectTransform funFillRt;
    private Text evalAffValue; // v56: 評価カードの数値欄（ラベルと分けた数値だけの Text）
    private Text evalFunValue;
    private Text evalTrustValue;
    private RawImage evalMini;
    private string searchText = "";
    private InputField searchField;
    private readonly List<Dictionary<string, object>> paletteRecommended = new List<Dictionary<string, object>>();
    private RectTransform msgPanel;
    private GameObject askGroup;
    // v62: 場面切り替えレイアウト用の参照（下段の部品を強制配置・表示切替するため）
    private Image evalCardImg;
    private Image questionPanelImg;
    private Text questionLabel;
    private Image chipsBgImg;
    private Image palettePanelImg;
    private Text hintLabel;
    private Button[] chipButtons;
    private Button pagePrevButton;
    private Button pageNextButton;
    private Button searchConvertButton;
    private Button searchFreeButton;
    private Text timerLabel;
    private Image timerBg;
    private Image timerStripImg;
    private RectTransform timerFillRt;
    private float timerBarW = 908f; // v62: 上段下端のタイマー帯に合わせた幅
    private Image timerFill;
    private Text sentenceLabel;
    private Image bubblePanel;
    // 会話集中モード（ローカル試行ブランチ ui-conversation-focus）:
    // 単語機能を一旦非表示にし、キャラクターを大きく左手前・少し斜めに置き、
    // 心の声バブルと枠なしセリフで、クリック送りだけで進行する状態。
    // GitHub へは未反映（ローカルのみ）。false に戻すと従来表示に戻る。
    private static readonly bool ConversationFocus = true;
    private RawImage focusGradient;
    private RawImage focusThoughtBubble;
    // 会話システム試作（2026-12-18）: 浮かぶ言葉＋枠なしプレイヤーセリフ＋
    // スクロールキーで助詞変更＋気分／警戒／興味による距離・表情・心の声の変化。
    private Text focusPlayerName;
    private Text focusPlayerLine;
    private Button focusSpeakButton;
    private readonly List<Button> focusWordButtons = new List<Button>();
    private readonly List<string> focusWordTexts = new List<string>();
    private Text focusScrollPrev;
    private Text focusScrollCur;
    private Text focusScrollNext;
    private Text focusScrollUp;
    private Text focusScrollDown;
    private readonly Dictionary<string, int> charMood = new Dictionary<string, int>();
    private readonly Dictionary<string, int> charGuard = new Dictionary<string, int>();
    private readonly Dictionary<string, int> charInterest = new Dictionary<string, int>();
    private int apologyStreak = 0;
    private string pendingReactionText = "";
    private string pendingReactionExpr = "default";
    private string pendingReactionThought = "";
    private string focusTypeBuffer = ""; // 自分の言葉の入力中テキスト
    private Text focusHintLabel;
    private Image focusHerShadow;    // 彼女のセリフの薄い黒影
    private Image focusPlayerShadow; // プレイヤーのセリフの薄い黒影
    private static readonly string[] FocusParticles = { "は", "が", "を", "に", "も", "" };
    private static readonly string[] FocusEndings = { "です", "ます", "ですね", "だよ", "ね", "よ", "か", "" };
    private bool focusScrollEnding; // false=助詞を回す / true=文末（助動詞・語尾）を回す
    private Image sentenceBgImg;
    private Image sayPanelImg;
    private RectTransform chipsGroup;
    private RectTransform tabsArea;
    private RectTransform paletteArea;
    private int palettePage = 0;
    private Text palettePageLabel;
    private string activeCategory = "";
    private readonly Dictionary<string, List<Dictionary<string, object>>> paletteGroups =
        new Dictionary<string, List<Dictionary<string, object>>>();
    private readonly List<KeyValuePair<string, Button>> tabButtons = new List<KeyValuePair<string, Button>>();
    private readonly List<KeyValuePair<string, Button>> paletteButtons = new List<KeyValuePair<string, Button>>();
    private readonly List<string> paletteCatOrder = new List<string>();
    private Text resultLabel;
    private Button speakButton;
    private GameObject backlogPanel;
    private RectTransform backlogContent;
    private GameObject titleScreen;
    private GameObject mapScreen;
    private Text mapInfoLabel;
    private Coroutine portraitAnim;
    private Sprite roundedSprite;
    private Sprite buttonSprite;
    private Sprite circleSprite;
    private Dictionary<string, Texture2D> texCache = new Dictionary<string, Texture2D>();

    private static readonly Dictionary<string, float[]> ZonePos = new Dictionary<string, float[]>
    {
        { "forest", new float[] { -42f, 26f } },
        { "mine", new float[] { 42f, 26f } },
        { "mystic_forest", new float[] { -42f, -24f } },
        { "city", new float[] { 42f, -24f } },
        { "savanna", new float[] { 0f, -32f } },
    };
    private const float MapOrtho = 118f;
    // v43: 立ち絵の位置・寸法は UiSettings（portraitX / portraitY / portraitWidth / portraitHeight）へ移行

    private string SavePath { get { return Path.Combine(Application.persistentDataPath, "affection.json"); } }

    // ---------- 起動・データ ----------
    private void Awake()
    {
        EnsureEventSystem();
        uiSettings = Resources.Load<UiSettings>("settings/UiSettings"); // v43: UI設定アセット（無ければ初期値で動く）
        root = FindSceneRoot();
        // シーンに生成済みのUIがあれば再利用し、その間はレイアウトを上書きしない
        preserveLayout = root != null;
        if (root == null) root = CreateCanvasRoot();
        BuildAll();
        preserveLayout = false;
    }

    // エディタの「RenaiProto2 > UIをシーンに生成」から呼ばれる。UI一式をシーン上に実体化する
    public void BuildUiForEditor()
    {
        EnsureEventSystem();
        uiSettings = Resources.Load<UiSettings>("settings/UiSettings"); // v43
        root = FindSceneRoot();
        if (root == null) root = CreateCanvasRoot();
        preserveLayout = false;
        BuildAll();
    }

    // エディタ生成時に混ざった動的部品（単語ボタン等）をシーンから取り除く
    public void ClearDynamicChildrenForEditor()
    {
        ClearChildrenImmediate(paletteArea);
        ClearChildrenImmediate(tabsArea);
        ClearChildrenImmediate(chipsGroup);
        ClearChildrenImmediate(backlogContent);
    }

    private void ClearChildrenImmediate(Transform t)
    {
        if (t == null) return;
        for (int i = t.childCount - 1; i >= 0; i--)
            DestroyImmediate(t.GetChild(i).gameObject);
    }

    private void EnsureEventSystem()
    {
        if (FindObjectOfType<EventSystem>() == null)
        {
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }
    }

    private RectTransform FindSceneRoot()
    {
        var c = GameObject.Find("Canvas");
        if (c == null) return null;
        var r = c.transform.Find("Root");
        return r != null ? r.GetComponent<RectTransform>() : null;
    }

    private RectTransform CreateCanvasRoot()
    {
        var canvasGo = new GameObject("Canvas");
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(S.referenceWidth, S.referenceHeight); // v43: UiSettings
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();
        var rt = new GameObject("Root").AddComponent<RectTransform>();
        rt.SetParent(canvas.transform, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        return rt;
    }

    private void BuildAll()
    {
        // v43: UiSettings の baseFont が指定されていればそちらを優先する
        jpFont = (uiSettings != null && uiSettings.baseFont != null) ? uiSettings.baseFont : Resources.Load<Font>("fonts/MPLUSRounded1c-Bold");
        LoadData();
        LoadAffection();
        BuildUi();
        if (ConversationFocus) BuildFocusChrome();
        ApplyBandLayout(); // v62: 下段の部品を設定値どおりに強制配置（シーン生成済みUIの旧配置を上書き）
        BuildTestPlayBadge();
        if (testPlayMode && testState != null)
        {
            // v48: テスト再生ではタイトルを経由せず、指定キャラのステージへ直接入る
            foreach (var c in characters)
            {
                if (J.GetStr(c, "id") == testState.characterId)
                {
                    EnterStage(J.GetStr(c, "stage_id"));
                    return;
                }
            }
        }
        if (characters.Count > 0)
            SelectStage(J.GetStr(characters[0], "stage_id"));
        // v64: Title シーンの「ゲームスタート」から来た場合は、タイトルを
        // 二重に表示せず、そのままマップへ進む。Main シーンを直接再生した
        // 場合と、マップの「タイトルへ」で戻った場合はタイトルを表示する。
        if (TitleScreen.SkipMainTitle)
        {
            TitleScreen.SkipMainTitle = false;
            ShowMap();
        }
        else
        {
            ShowTitle();
        }
    }

    // v48: テスト再生中の小さな表示。上部バー（y0〜60）と吹き出し（y92〜）の間の帯に置き、
    // 幾何検証の対象部品とは重ならない。UiSettings の値には依存しない固定配置にし、
    // テスト再生でないときは非表示。
    private void BuildTestPlayBadge()
    {
        var bg = MkRectA(root, new Color(0.55f, 0.2f, 0.1f, 0.92f), 16, 64, 264, 26, 0, 0, "TestPlayBadgeBg");
        bg.raycastTarget = false;
        var lb = MkLabelA(root, "🧪 テスト再生中（セーブされません）", 13, Color.white, 24, 66, 252, 22, 0, 0, TextAnchor.UpperLeft, "TestPlayBadge");
        lb.raycastTarget = false;
        testPlayBadge = bg.gameObject;
        bg.gameObject.SetActive(testPlayMode);
        lb.gameObject.SetActive(testPlayMode);
    }

    private Dictionary<string, object> LoadJson(string resPath)
    {
        var ta = Resources.Load<TextAsset>(resPath);
        if (ta == null)
        {
            Debug.LogError("Cannot load " + resPath);
            return new Dictionary<string, object>();
        }
        return J.Dict(JsonParser.Parse(ta.text));
    }

    private void LoadData()
    {
        dataWords = LoadJson("data/words");
        var chars = LoadJson("data/characters");
        var stgs = LoadJson("data/stages");
        var eval = LoadJson("data/evaluation");
        var strs = LoadJson("data/stories");
        foreach (var c in J.GetList(chars, "characters")) characters.Add(J.Dict(c));
        foreach (var s in J.GetList(stgs, "stages")) stages.Add(J.Dict(s));
        stories = J.GetDict(strs, "stories");
        var bgd = J.GetDict(stgs, "backgrounds");
        foreach (var kv in bgd) backgrounds[kv.Key] = J.GetStr(bgd, kv.Key);
        evalCfg = J.GetDict(eval, "scores");
        affectionLevels = J.GetList(eval, "affection_levels");
        var tl = J.Get(eval, "time_limit_seconds");
        if (tl is double) timeLimit = (float)(double)tl;
        foreach (var w in J.GetList(dataWords, "words"))
        {
            var d = J.Dict(w);
            wordsByText[J.GetStr(d, "text")] = d;
        }
    }

    // v48: テスト再生の開始状態ファイルがあれば読み取り、その場で削除する（ワンショット消費）。
    // 期限切れ・形式不正のファイルも残さないため、次回の通常起動には影響しない。
    private TestPlayState.State TryConsumeTestPlayState()
    {
        try
        {
            string path = TestPlayState.FilePath();
            if (!File.Exists(path)) return null;
            string json = File.ReadAllText(path);
            try { File.Delete(path); } catch (Exception) { }
            return TestPlayState.Parse(json, TestPlayState.UnixNow());
        }
        catch (Exception) { return null; }
    }

    private void LoadAffection()
    {
        foreach (var c in characters)
        {
            string id = J.GetStr(c, "id");
            affection[id] = 0;
            fun[id] = 0;
            trust[id] = 0;
        }
        // v48: テスト再生の開始状態があれば、本番セーブを読まずにその状態から始める
        testState = TryConsumeTestPlayState();
        if (testState != null)
        {
            testPlayMode = true;
            TestPlayState.ApplyTo(testState, affection, trust, fun, routePhase, routeDone, routeFlags);
            testSkipAsks = testState.startAsk;
            return;
        }
        if (File.Exists(SavePath))
        {
            try
            {
                var root = J.Dict(JsonParser.Parse(File.ReadAllText(SavePath)));
                var aff = root;
                if (root.ContainsKey("affection"))
                {
                    // v13形式: 好感度・面白さ・お気に入り単語をまとめて保存
                    aff = J.GetDict(root, "affection");
                    var fd = J.GetDict(root, "fun");
                    foreach (var kv in fd) fun[kv.Key] = J.GetInt(fd, kv.Key);
                    var td = J.GetDict(root, "trust");
                    foreach (var kv in td) trust[kv.Key] = J.GetInt(td, kv.Key);
                    var sd = J.GetDict(root, "state");
                    foreach (var kv in sd)
                    {
                        var sv = J.GetDict(sd, kv.Key);
                        charMood[kv.Key] = J.GetInt(sv, "mood");
                        charGuard[kv.Key] = J.GetInt(sv, "guard", 55);
                        charInterest[kv.Key] = J.GetInt(sv, "interest", 50);
                    }
                    foreach (var fo in J.GetList(root, "favorites")) favoriteWords.Add(J.Str(fo));
                    var rd = J.GetDict(root, "route");
                    foreach (var kv in rd)
                    {
                        var rv = J.GetDict(rd, kv.Key);
                        routePhase[kv.Key] = J.GetStr(rv, "phase");
                        routeDone[kv.Key] = J.GetStr(rv, "done");
                        var fs = new HashSet<string>();
                        foreach (var f in J.GetList(rv, "flags")) fs.Add(J.Str(f));
                        routeFlags[kv.Key] = fs;
                    }
                }
                // v38: 教えて覚えてもらった言葉（学習した語彙）を語彙データへ戻す
                foreach (var lo in J.GetList(root, "learned"))
                {
                    var lw = J.Dict(lo);
                    string lt = J.GetStr(lw, "text");
                    if (lt == "" || wordsByText.ContainsKey(lt)) continue;
                    var nw = new Dictionary<string, object>();
                    nw["text"] = lt;
                    nw["category"] = J.GetStr(lw, "category", "target");
                    var ntags = new List<object>();
                    foreach (var tg in J.List(J.Get(lw, "tags"))) ntags.Add(J.Str(tg));
                    nw["tags"] = ntags;
                    nw["learned"] = true;
                    var wlist = J.GetList(dataWords, "words");
                    wlist.Add(nw);
                    dataWords["words"] = wlist;
                    learnedWords.Add(nw);
                    wordsByText[lt] = nw;
                }
                // 旧形式（好感度だけのフラットなJSON）もそのまま読み込める
                foreach (var kv in aff) affection[kv.Key] = J.GetInt(aff, kv.Key);
            }
            catch (Exception) { /*壊れたセーブは初期値で続行*/ }
        }
    }

    private void SaveAffection()
    {
        // v48: テスト再生中は本番セーブへ一切書き込まない（最重要の保護）
        if (TestPlayState.ShouldSuppressSave(testPlayMode)) return;
        try
        {
            var ap = new List<string>();
            foreach (var kv in affection) ap.Add("\"" + kv.Key + "\":" + kv.Value);
            var fp = new List<string>();
            foreach (var kv in fun) fp.Add("\"" + kv.Key + "\":" + kv.Value);
            var tp = new List<string>();
            foreach (var kv in trust) tp.Add("\"" + kv.Key + "\":" + kv.Value);
            var fv = new List<string>();
            foreach (var t in favoriteWords) fv.Add("\"" + t + "\"");
            var rp = new List<string>();
            var rkeys = new HashSet<string>();
            foreach (var k in routePhase.Keys) rkeys.Add(k);
            foreach (var k in routeDone.Keys) rkeys.Add(k);
            foreach (var k in routeFlags.Keys) rkeys.Add(k);
            foreach (var k in rkeys)
            {
                string pv; if (!routePhase.TryGetValue(k, out pv)) pv = "";
                string dv; if (!routeDone.TryGetValue(k, out dv)) dv = "";
                var fl = new List<string>();
                HashSet<string> fset;
                if (routeFlags.TryGetValue(k, out fset)) foreach (var f in fset) fl.Add("\"" + f + "\"");
                rp.Add("\"" + k + "\":{\"phase\":\"" + pv + "\",\"done\":\"" + dv + "\",\"flags\":[" + string.Join(",", fl) + "]}");
            }
            var lp = new List<string>();
            foreach (var lw in learnedWords)
            {
                var lt2 = new List<string>();
                foreach (var tg in J.List(J.Get(lw, "tags"))) lt2.Add("\"" + J.Str(tg) + "\"");
                lp.Add("{\"text\":\"" + J.GetStr(lw, "text") + "\",\"category\":\"" + J.GetStr(lw, "category") + "\",\"tags\":[" + string.Join(",", lt2) + "]}");
            }
            var stp = new List<string>();
            var stkeys = new HashSet<string>();
            foreach (var k in charMood.Keys) stkeys.Add(k);
            foreach (var k in charGuard.Keys) stkeys.Add(k);
            foreach (var k in charInterest.Keys) stkeys.Add(k);
            foreach (var k in stkeys)
                stp.Add("\"" + k + "\":{\"mood\":" + MoodOf(k) + ",\"guard\":" + GuardOf(k) + ",\"interest\":" + InterestOf(k) + "}");
            File.WriteAllText(SavePath,
                "{\"affection\":{" + string.Join(",", ap)
                + "},\"fun\":{" + string.Join(",", fp)
                + "},\"trust\":{" + string.Join(",", tp)
                + "},\"state\":{" + string.Join(",", stp)
                + "},\"favorites\":[" + string.Join(",", fv) + "],\"route\":{" + string.Join(",", rp) + "},\"learned\":[" + string.Join(",", lp) + "]}}");
        }
        catch (Exception) { /*保存に失敗してもゲームは続行*/ }
    }

    private int AffectionOf(string cid)
    {
        int v;
        return affection.TryGetValue(cid, out v) ? v : 0;
    }

    private int FunOf(string cid)
    {
        int v;
        return fun.TryGetValue(cid, out v) ? v : 0;
    }

    private int TrustOf(string cid)
    {
        int v;
        return trust.TryGetValue(cid, out v) ? v : 0;
    }

    private int MoodOf(string cid)
    {
        int v;
        return charMood.TryGetValue(cid, out v) ? v : 0;
    }

    private int GuardOf(string cid)
    {
        int v;
        return charGuard.TryGetValue(cid, out v) ? v : 55;
    }

    private int InterestOf(string cid)
    {
        int v;
        return charInterest.TryGetValue(cid, out v) ? v : 50;
    }

    // ---------- UI部品ヘルパー ----------
    private Sprite RoundedSprite()
    {
        if (roundedSprite != null) return roundedSprite;
        int s = 64, r = 26;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        var px = new Color32[s * s];
        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                float qx = Mathf.Abs(x - (s - 1) / 2f) - (s / 2f - r);
                float qy = Mathf.Abs(y - (s - 1) / 2f) - (s / 2f - r);
                float d = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f));
                float a = Mathf.Clamp01(1f - d);
                px[y * s + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(px);
        tex.Apply();
        roundedSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(r, r, r, r));
        return roundedSprite;
    }

    // v25: 小さいボタン・ピル・帯用の角丸スプライト。角半径10px・ボーダー10px。
    // RoundedSprite は角半径26px・ボーダー26pxで、上下合計52pxあるため、
    // 高さ29〜54pxのボタンでは Sliced 描画が潰れて1pxの線にしかならず、
    // ボタンの背景が消えて白文字がクリーム色のパネルに溶けていた（スクショで確認）。
    // ボーダー合計20pxなら高さ28px以上の部品はすべて正しく描画される。
    private Sprite ButtonSprite()
    {
        if (buttonSprite != null) return buttonSprite;
        int s = 64, r = 10;
        var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
        var px = new Color32[s * s];
        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                float cx = (s - 1) / 2f;
                float ax = Mathf.Abs(x - cx);
                float ay = Mathf.Abs(y - cx);
                float qx = ax - (s / 2f - r);
                float qy = ay - (s / 2f - r);
                float d = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f));
                float a = Mathf.Clamp01(1f - d);
                // v26: 2pxの枠線を入れる。白いボタンがクリーム色のパネル上で
                // 溶けて見えなくならないようにする。内側2pxより外は灰色。
                bool inner = ax <= (s / 2f - 2f) && ay <= (s / 2f - 2f);
                byte alpha = (byte)(a * 255f);
                px[y * s + x] = (a > 0f && !inner)
                    ? new Color32(110, 110, 120, alpha)
                    : new Color32(255, 255, 255, alpha);
            }
        }
        tex.SetPixels32(px);
        tex.Apply();
        buttonSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(r, r, r, r));
        return buttonSprite;
    }

    // v70: 小さい円形部品用のスプライト。RoundedSprite は角半径26px・ボーダー26pxで、
    // 高さ52px以下の部品では Sliced 描画が潰れて消えてしまう（v25のボタンと同じ問題）。
    // マップのメダリオン・花びら・レース・顔マスクがこれで見えなくなっていたため、
    // ボーダーなしの円スプライトを Simple 描画で使う。
    private Sprite CircleSprite()
    {
        if (circleSprite != null) return circleSprite;
        int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var px = new Color32[size * size];
        float center = (size - 1) / 2f;
        float radius = size / 2f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - center, dy = y - center;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(radius - d);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(px);
        tex.Apply();
        circleSprite = Sprite.Create(tex, new Rect(0, 0, size, size),
            new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        return circleSprite;
    }

    private RectTransform SetRect(RectTransform rt, float x, float y, float w, float h)
    {
        if (preserveLayout || CurrentPartLocked) return rt; // v43: ロック中の部品はシーン側の値を尊重
        rt.anchorMin = new Vector2(0, 1);
        rt.anchorMax = new Vector2(0, 1);
        rt.pivot = new Vector2(0, 1);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
        return rt;
    }

    // v27: SetRect と同じ配置を、preserveLayout に関わらず必ず適用する。
    // 吹き出しのレイアウトは、シーンの値や preserveLayout の状態に左右されては
    // ならない。LayoutBubble() はこの関数だけを使って配置する。
    private RectTransform SetRectForce(RectTransform rt, float x, float y, float w, float h)
    {
        // v43: UiSettings でロックされた部品は、設定の適用をスキップして
        // シーン側で個別に編集した値をそのまま使う（SetRectForce の「強制」の例外）。
        if (CurrentPartLocked) return rt;
        rt.anchorMin = new Vector2(0, 1);
        rt.anchorMax = new Vector2(0, 1);
        rt.pivot = new Vector2(0, 1);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
        return rt;
    }


    // アンカー基準の矩形設定。(ax, ay) は基準の隅: ax 0=左/1=右、ay 1=上/0=下。
    // x は基準の端からの内向き距離、y は上基準なら上から・下基準なら下からの距離。
    // 画面サイズが変わっても、要素が基準の端に張り付いたまま画面外へ出ないための仕組み。
    private RectTransform SetRectA(RectTransform rt, float ax, float ay, float x, float y, float w, float h)
    {
        if (preserveLayout || CurrentPartLocked) return rt; // v43: ロック中の部品はシーン側の値を尊重
        rt.anchorMin = new Vector2(ax, ay);
        rt.anchorMax = new Vector2(ax, ay);
        rt.pivot = new Vector2(ax, ay);
        rt.anchoredPosition = new Vector2(ax == 0f ? x : -x, ay == 1f ? -y : y);
        rt.sizeDelta = new Vector2(w, h);
        return rt;
    }

    // 親いっぱいに広げる矩形設定（余白は 左, 上, 右, 下）
    private RectTransform SetRectStretch(RectTransform rt, float left, float top, float right, float bottom)
    {
        if (preserveLayout) return rt;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
        return rt;
    }

    // 設計座標(1280×720)からアンカー端までの距離への変換
    private float AnchorX(float ax, float x, float w) { return ax == 1f ? S.referenceWidth - (x + w) : x; }
    private float AnchorY(float ay, float y, float h) { return ay == 0f ? S.referenceHeight - (y + h) : y; }

    private GameObject NewObj(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.AddComponent<RectTransform>();
        go.transform.SetParent(parent, false);
        return go;
    }

    // シーンに生成済みの同名オブジェクトがあれば再利用する（なければ新規作成）
    private GameObject FindOrNew(Transform parent, string name)
    {
        var t = FindNamed(parent, name);
        return t != null ? t.gameObject : NewObj(parent, name);
    }

    // v42: 名前で探すときは子孫まで再帰する。LayoutBubble() が NextButton 等を
    // 吹き出しの子へ移動させたあとでも見つかる。直下だけ探すと見つからず、
    // 新しいボタンを作ってしまい「つぎへ」が2個になる。
    private Transform FindNamed(Transform parent, string name)
    {
        if (name == null || parent == null) return null;
        var direct = parent.Find(name);
        if (direct != null) return direct;
        foreach (Transform child in parent)
        {
            var found = FindNamed(child, name);
            if (found != null) return found;
        }
        return null;
    }

    private T GetOrAdd<T>(GameObject go) where T : Component
    {
        var c = go.GetComponent<T>();
        return c != null ? c : go.AddComponent<T>();
    }

    private Text MkLabel(Transform parent, string text, int size, Color color, float x, float y, float w, float h, TextAnchor anchor = TextAnchor.UpperLeft, string objName = null)
    {
        var found = FindNamed(parent, objName);
        if (found != null)
        {
            // シーン生成済みのラベルを再利用する（手動編集した見た目を尊重）
            var et = found.GetComponent<Text>();
            if (et == null) et = found.gameObject.AddComponent<Text>();
            if (et.font == null) et.font = jpFont;
            et.horizontalOverflow = HorizontalWrapMode.Wrap;
            et.verticalOverflow = VerticalWrapMode.Overflow; // v29: シーンの Truncate を上書きし、切れを防ぐ
            et.raycastTarget = false;
            return et;
        }
        var go = NewObj(parent, objName ?? "Label");
        var t = go.AddComponent<Text>();
        t.font = jpFont;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = anchor;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow; // v29: 高さ不足で文字を切らない（Truncate が最下行を切っていた）
        t.alignByGeometry = true; // 文字の表示をくっきりさせる
        t.raycastTarget = false;
        SetRect(t.rectTransform, x, y, w, h);
        return t;
    }

    // 長い文章でも枠からはみ出さないよう、フォントサイズを自動調整する
    private void FitText(Text t, int minSize, int maxSize)
    {
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = minSize;
        t.resizeTextMaxSize = maxSize;
    }
    // ---------- v23: 文字量に応じた自動フィット（BestFitに頼らない） ----------
    // スクリーンショットで確認された問題: Unityの BestFit は日本語の太字を
    // 1行に詰めようとしてフォントを小さくし、枠幅より広い1行を作って枠外にはみ出す。
    // そのため文字幅を自分で見積もり、フォントサイズと行数を先に決めてから代入する。
    // 日本語の全角1文字はフォントサイズの約1.08倍、半角は約0.58倍として見積もる
    // （M PLUS Rounded 1c Bold の実測に合わせた保守的な値。少し余裕を持たせてある）。
    private float TextWidthPx(string text, int fontSize)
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

    private int LinesFor(string text, int fontSize, float boxW)
    {
        if (string.IsNullOrEmpty(text)) return 1;
        if (boxW <= 0f) return 1;
        int lines = 0;
        foreach (string part in text.Split('\n'))
        {
            float w = TextWidthPx(part, fontSize);
            lines += Mathf.Max(1, Mathf.CeilToInt(w / boxW));
        }
        return Mathf.Max(1, lines);
    }

    // boxW x boxH に収まる最大のフォントサイズを返す（baseSize から minSize まで1pxずつ下げる）
    private int FitFontForBox(string text, int baseSize, int minSize, float boxW, float boxH)
    {
        for (int fs = baseSize; fs >= minSize; fs--)
        {
            float lineH = fs * 1.50f; // v29: 実際の行高に合わせ、余裕を持たせる（1.32 では最下行が切れた）
            if (LinesFor(text, fs, boxW) * lineH <= boxH) return fs;
        }
        return minSize;
    }

    // ラベルに文字を入れる唯一の入口（吹き出し・発言プレビュー・評価カード用）。
    // BestFitは切る（BestFitを残すと Unity が勝手に縮小して1行化するため）。
    // 収まらない場合は末尾を「…」で切り、枠外には絶対に出さない。
    private int SetFittedText(Text t, string text, int baseSize, int minSize)
    {
        if (t == null) return baseSize;
        t.resizeTextForBestFit = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow; // v29: 切れ防止（文字数自体は下の … 処理で調整）
        var rt = t.rectTransform;
        float boxW = rt.sizeDelta.x;
        float boxH = rt.sizeDelta.y;
        int fs = FitFontForBox(text, baseSize, minSize, boxW, boxH);
        string shown = text ?? "";
        if (LinesFor(shown, fs, boxW) * fs * 1.50f > boxH)
        {
            // 最小フォントでも収まらない: 入る分だけ残して「…」を付ける
            int maxChars = Mathf.Max(1, (int)(boxW / (fs * 1.08f)) * Mathf.Max(1, (int)(boxH / (fs * 1.50f))));
            if (shown.Length > maxChars) shown = shown.Substring(0, Mathf.Max(0, maxChars - 1)) + "…";
        }
        t.fontSize = fs;
        t.text = shown;
        if (LinesFor(shown, fs, boxW) * fs * 1.50f > boxH + 1f)
            Debug.LogWarning("[UI] text still does not fit: " + shown + " in " + boxW + "x" + boxH + " @" + fs + "px");
        return fs;
    }


    // v28: テキストを自分で改行する。Unity の Text は、シーンの値や BestFit の
    // 残りで折り返さないことがある（ユーザーのスクショで確認：RectTransform は
    // 正しいのに1行ではみ出した）。そこで、文字幅を測って適切な位置に "\n" を
    // 入れ、Text の折り返し設定に依存せず、必ず複数行になるようにする。
    // 既存の "\n" で先に分割するので、何度呼んでも同じ結果になる（冪等）。
    // 人名（リーリア等）が行またぎで割れないよう、名前の途中で切らない。
    // 行頭に「。」 「、」 「」」 「）」が来ないよう、禁則も避ける。
    private string WrapText(string text, int fontSize, float boxW)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        string[] names = new string[] { "リーリア", "グリム", "レオ", "ユイ", "ピピ" };
        var sb = new System.Text.StringBuilder();
        foreach (string part in text.Split('\n'))
        {
            if (sb.Length > 0) sb.Append('\n');
            int i = 0;
            while (i < part.Length)
            {
                float w = 0f;
                int j = i;
                while (j < part.Length)
                {
                    char c = part[j];
                    float cw = (c < 128) ? fontSize * 0.58f : fontSize * 1.08f;
                    if (w + cw > boxW && j > i) break;
                    w += cw;
                    j++;
                }
                // 人名の途中で切れそうなら、名前の直前で切る（名前全体を次行へ）。
                foreach (string nm in names)
                {
                    int ni = part.IndexOf(nm, i);
                    if (ni >= i && ni < j && ni + nm.Length > j)
                    {
                        if (ni > i) j = ni;
                        break;
                    }
                }
                // 禁則：次行の先頭が「。」 「、」 「」」 「）」なら、その文字も今行に入れる。
                if (j < part.Length)
                {
                    char nc = part[j];
                    if (nc == '。' || nc == '、' || nc == '」' || nc == '）' || nc == '』' || nc == '…')
                    {
                        float cw = (nc < 128) ? fontSize * 0.58f : fontSize * 1.08f;
                        if (w + cw <= boxW * 1.06f) j++;
                    }
                }
                sb.Append(part.Substring(i, j - i));
                if (j < part.Length) sb.Append('\n');
                i = j;
            }
        }
        return sb.ToString();
    }

    // v42: フォントサイズと改行済みテキスト、実際の行数をまとめて決める。
    // LinesFor は文字幅の合計から行数を「見積もる」だけなので、人名が行またぎで
    // 次行へ送られた分だけ実際は1行増えることがあった。高さは改行後の実測で決める。
    private void FitWrapped(string text, int baseSize, int minSize, float boxW, int maxLines, out string wrapped, out int fontSize, out int lines)
    {
        fontSize = baseSize;
        wrapped = text ?? "";
        lines = 1;
        for (int fs = baseSize; fs >= minSize; fs--)
        {
            string w = WrapText(text, fs, boxW);
            int n = w.Split('\n').Length;
            if (n <= maxLines)
            {
                fontSize = fs;
                wrapped = w;
                lines = n;
                return;
            }
        }
        fontSize = minSize;
        wrapped = WrapText(text, minSize, boxW);
        lines = wrapped.Split('\n').Length;
    }

    // v25: 人名が1行の途中で割れるかどうかを調べる（行またぎ防止用）。
    private bool NameSplitsAt(string text, int fs, float boxW)
    {
        if (string.IsNullOrEmpty(text)) return false;
        int perLine = Mathf.Max(1, (int)(boxW / (fs * 1.08f)));
        string[] names = { "リーリア", "グリム", "レオ", "ユイ", "ピピ" };
        foreach (var n in names)
        {
            int i = text.IndexOf(n);
            while (i >= 0)
            {
                int startCol = i % perLine;
                if (startCol + n.Length > perLine) return true;
                i = text.IndexOf(n, i + 1);
            }
        }
        return false;
    }

    // 吹き出しの高さを中身に合わせて組み直す（v22対応版）。
    // v22ではラベルは吹き出しの子ではなく FramePanel(pt) の子で、名前はシーン再利用のため
    // NameLabel / PersonalityLabel / DialogueLabel / NextButton のままにする。
    // シーン生成時に親を変えると、既にある同名ラベルが重複して残るため、生成時は親は変えない。
    // ただし v26 から、実行時（LayoutBubble）に既存オブジェクトを吹き出しの子へ移動させる
    // だけなら重複は起きないので、文字を吹き出し内に収めるために付け替えを行う。
    // LayoutBubble() は Awake 完了後（preserveLayout=false）にだけ呼ばれるので、SetRect は有効。
    // 吹き出しのレイアウトを、文字量に合わせて組み直す（最大4行）。
    // v26: 名前・性格・セリフ・次へボタンを吹き出し本体の子にして、吹き出し内座標で配置する。
    // シーン生成時の FramePanel 直下の位置が残っていると、文字が吹き出しの端に寄って
    // はみ出すことがあった。子にすれば、吹き出しの位置・大きさが変わっても文字は
    // 必ず吹き出しの中（左右16px・上10pxの余白つき）に収まる。ランタイムだけの
    // 付け替えで、シーン自体は変えない（次にシーン生成しても、また付け替え直す）。
    // v54: 名前・セリフの専用色。スイッチ ON かつ吹き出しがロックされていない
    // ときだけ専用色を使い、それ以外は呼び出し側が渡した従来の色をそのまま返す。
    // スイッチ OFF のときは従来と完全に同じ色になる。
    private Color NameColor(Color fallback)
    {
        return (S.nameColorOverride && !S.bubbleLocked) ? S.nameTextColor : fallback;
    }

    private Color DialogueColor(Color fallback)
    {
        return (S.dialogueColorOverride && !S.bubbleLocked) ? S.dialogueTextColor : fallback;
    }

    // v55: パネル背景の専用色。部品ごとのスイッチ ON かつその部品がロック
    // されていないときだけ設定色を使い、それ以外は呼び出し側が渡した従来の
    // 生成色をそのまま返す。スイッチ OFF のときは従来と完全に同じ色になる。
    // なお MkPanel はシーン再利用時に色を変えないため、色が効くのは新規生成時。
    private Color PanelCol(bool useOverride, Color settingColor, bool locked, Color fallback)
    {
        return (useOverride && !locked) ? settingColor : fallback;
    }

    // v56: 評価カードの数値の専用色。スイッチ ON かつ評価カードがロックされて
    // いないときだけ専用色を使い、それ以外は呼び出し側が渡した従来の色を返す。
    // 名前・セリフの NameColor / DialogueColor（v54）と同じ考え方。
    private Color EvalValueColor(Color fallback)
    {
        return (S.evalValueColorOverride && !S.evalCardLocked) ? S.evalValueTextColor : fallback;
    }

    // v56: TextWidthPx と同じ見積もりだが、絵文字（サロゲートペア）を1文字分と
    // 数える。char 単位で数えると絵文字が2文字分になり、行ごとに数値の開始位置が
    // ずれる（「😊」「🤝」はサロゲートペア、「♥」は1 char）。
    private float TextWidthPxGlyphs(string text, int fontSize)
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

    // v56: 評価カードの数値欄の左端。ラベル（絵文字＋3文字＋全角スペース）の
    // 表示幅の直後。3行とも同じ字数なので、数値の左端は3行で揃う。
    // オフセットはその位置への上乗せ。
    private float EvalValueX(string labelText)
    {
        // v71: ラベルを右へ寄せた分、数値も一緒に右へずらす。
        return 28f + TextWidthPxGlyphs(labelText + "　", S.evalFontSize) + S.evalValueOffsetX;
    }

    // v56: 評価カードの数値欄の幅。カードの右余白（16px）まで。オフセットで
    // 右へ寄せた分だけ狭くなる。極端に狭くなっても 40px は残す。
    private float EvalValueWidth(string labelText)
    {
        return Mathf.Max(40f, S.evalCardWidth - 44f - TextWidthPxGlyphs(labelText + "　", S.evalFontSize) - S.evalValueOffsetX);
    }

    // v56: 評価カードの数値欄の配置。SetRectForce と同じくロック中はシーン側を
    // 尊重するが、v56 で新設した数値欄はシーン再生成前のシーンには存在せず、
    // そのままではサイズ 0 のまま見えなくなる。まだ一度も配置されていない
    // ときだけ計算値を直接入れ、シーンに値がある場合はそちらを尊重する。
    private void PlaceEvalValue(Text value, string labelText, float rowY)
    {
        float x = EvalValueX(labelText);
        float y = rowY + S.evalValueOffsetY;
        float w = EvalValueWidth(labelText);
        var rt = value.rectTransform;
        if (rt.sizeDelta == Vector2.zero)
        {
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, 24f);
        }
        else SetRectForce(rt, x, y, w, 24f);
    }

    // v58: 評価の数値表示は「変更前 → 現在（増減）」形式に統一する（旧形式の
    // 「増減 → 現在」では、左の数字が変化量だと分かりにくかった）。増減は
    // クランプ後の実績値（現在 − 変更前）で出すので、3つの数字は常に
    // つじつまが合う。変更前は適用直前の実値を控えて渡すこと（現在値から
    // 変化量を逆算すると、クランプで張り付いたときに実際の変更前とずれる）。
    private static string FormatStatChange(int before, int now)
    {
        int d = now - before;
        return before + " → " + now + "（" + (d >= 0 ? "+" + d : d.ToString()) + "）";
    }

    // v58: 評価カード用。増減の括弧部分だけ色分けする（プラス=青緑、
    // マイナス=赤、ゼロ=灰色）。数値全体の色は Text.color 側（v56 の
    // evalValueTextColor 設定）に従い、色タグは増減部分にだけ付ける。
    private static string FormatStatChangeRich(int before, int now)
    {
        int d = now - before;
        string col = d > 0 ? "#1F8A70" : (d < 0 ? "#D64545" : "#8A8A8A");
        return before + " → " + now + "<color=" + col + ">（" + (d >= 0 ? "+" + d : d.ToString()) + "）</color>";
    }

    // v56: 評価カードの数値行1行分（ラベル＋数値）を作る。数値はラベルの直後に
    // 置く別の Text で、位置オフセットと専用色は数値だけに効く。ラベルの文字・
    // サイズ・色は従来通り。シーン再利用時は MkLabel が文字等を設定しないため、
    // ここで明示的に設定し直す（旧シーンの「♥ 好感度　―」のような合成テキストが
    // ラベルに残らないようにする）。ラベルは作ったあと触らないので、返すのは数値だけ。
    private void MkEvalRow(Transform ct, string labelText, float rowY, string labelName, string valueName, out Text value)
    {
        var rowColor = new Color(0.30f, 0.22f, 0.18f);
        var label = MkLabel(ct, labelText, S.evalFontSize, rowColor, 28, rowY, S.evalCardWidth - 44f, 24, TextAnchor.UpperLeft, labelName);
        label.text = labelText;
        // v71: ラベルがカード左端に張り付いて見切れていたため右へ寄せ、位置を確定させる。
        SetRectForce(label.rectTransform, 28, rowY, S.evalCardWidth - 44f, 24);
        value = MkLabel(ct, "―", S.evalFontSize, EvalValueColor(rowColor), EvalValueX(labelText), rowY + S.evalValueOffsetY, EvalValueWidth(labelText), 24, TextAnchor.UpperLeft, valueName);
        value.text = "―";
        // v58: 数値は「変更前 → 現在（増減）」で長くなったため、折り返しで
        // 2行目が消えるのを防いで1行表示を保証する。最長でも（到達し得る
        // 変化量の範囲では）カードの右余白の内側に収まる幅しかない。
        value.horizontalOverflow = HorizontalWrapMode.Overflow;
        if (!S.evalCardLocked)
        {
            label.fontSize = S.evalFontSize;
            value.fontSize = S.evalFontSize;
            value.color = EvalValueColor(rowColor);
        }
        PlaceEvalValue(value, labelText, rowY);
    }

    private void LayoutBubble()
    {
        if (ConversationFocus) { LayoutFocusText(); return; }
        if (bubblePanel == null || nameLabel == null || personalityLabel == null || dialogueLabel == null) return;
        currentPart = UiPart.Bubble; // v43
        if (nameLabel.transform.parent != bubblePanel.transform) nameLabel.transform.SetParent(bubblePanel.transform, false);
        if (personalityLabel.transform.parent != bubblePanel.transform) personalityLabel.transform.SetParent(bubblePanel.transform, false);
        if (dialogueLabel.transform.parent != bubblePanel.transform) dialogueLabel.transform.SetParent(bubblePanel.transform, false);
        if (nextButton != null && nextButton.transform.parent != bubblePanel.transform) nextButton.transform.SetParent(bubblePanel.transform, false);
        bubblePanel.transform.SetAsFirstSibling();
        nameLabel.transform.SetAsLastSibling();
        personalityLabel.transform.SetAsLastSibling();
        dialogueLabel.transform.SetAsLastSibling();
        if (nextButton != null) nextButton.transform.SetAsLastSibling();
        // 吹き出し本体の位置もここで確定する（シーンの値が違っていても、文字とずれないように）。
        // v27: SetRectForce で、preserveLayout に関わらず必ず適用する。
        SetRectForce(bubblePanel.rectTransform, S.bubbleX, S.bubbleY, S.bubbleWidth, bubblePanel.rectTransform.sizeDelta.y);
        // v71: 文字が枠の左端・上端に張り付いて見切れていたため、内側へ少し寄せる。
        float boxW = S.bubbleWidth - 2f * S.bubblePadding - 8f;
        float padX = S.bubblePadding + 8f, padTop = S.bubbleTopPadding + 6f; // v29: 上余白も広げる
        float y = padTop; // 吹き出し内座標（上端からの距離）
        nameLabel.resizeTextForBestFit = false;
        if (!S.bubbleLocked) nameLabel.fontSize = S.nameFontSize; // v43: ロック時はシーン側の文字サイズを尊重
        nameLabel.color = NameColor(new Color(0.25f, 0.45f, 0.25f)); // v54: 専用色スイッチ対応（OFF時は従来色）
        nameLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
        nameLabel.verticalOverflow = VerticalWrapMode.Overflow; // v29
        SetRectForce(nameLabel.rectTransform, padX + S.nameOffsetX, y + S.nameOffsetY, boxW, S.nameHeight); // v54: 名前オフセット // v29: 24pxの名前は28pxでは足りない（31.7px必要）→40px
        y += S.nameHeight + 4f;
        float persH = 0f;
        if (personalityLabel.gameObject.activeSelf && !string.IsNullOrEmpty(personalityLabel.text))
        {
            // v42: 高さは見積もり（LinesFor）ではなく、実際に改行した行数で決める。
            // 人名が行またぎで次行へ送られると、見積もりより1行増えて重なることがあった。
            string persWrapped;
            int persFs, persLines;
            int persBase = S.bubbleLocked ? personalityLabel.fontSize : S.personalityFontSize; // v43
            FitWrapped(personalityLabel.text, persBase, S.personalityMinFontSize, boxW, 3, out persWrapped, out persFs, out persLines);
            persH = Mathf.Max(30f, persLines * persFs * 1.50f + 12f); // v29: 行高1.50＋余白12px
            personalityLabel.resizeTextForBestFit = false;
            personalityLabel.fontSize = persFs;
            personalityLabel.color = new Color(0.32f, 0.28f, 0.22f); // v25: シーン再利用時も濃い色に
            personalityLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            personalityLabel.verticalOverflow = VerticalWrapMode.Overflow; // v29
            personalityLabel.text = persWrapped;
            SetRectForce(personalityLabel.rectTransform, padX + S.personalityOffsetX, y + S.personalityOffsetY, boxW, persH); // v59: 評価見出しオフセット（v54の名前・セリフと同じ方式。積み上げ位置への上乗せのみで、後続の配置には影響しない）
            y += persH + 8f;
        }
        else if (personalityLabel.gameObject.activeSelf)
        {
            // v42: 文字がないのに表示だけ残っていると、空きスペースや重なりの元になる。
            personalityLabel.gameObject.SetActive(false);
        }
        string dlg = string.IsNullOrEmpty(fullText) ? (dialogueLabel.text ?? "") : fullText;
        // v27: セリフの最大行数を 4 -> 5 にする。最長のエンディング（57文字）は
        // 4行でぎりぎりなので、文字幅の見積もり誤差で切れないよう余裕を持たせる。
        // v62: セリフ欄は下段（y396〜704）に固定され、横幅が広いので行数は少なくなる。
        // v42: 高さは実際に改行した行数で決める（LinesFor の見積もりだと、人名が
        // 行またぎで次行へ送られたときに1行足りず、吹き出しからはみ出していた）。
        // WrapText 自体が人名の行またぎを避けるので、NameSplitsAt での縮小は不要。
        string dlgWrapped;
        int dlgFs, dlgLines;
        int dlgBase = S.bubbleLocked ? dialogueLabel.fontSize : S.dialogueFontSize; // v43
        FitWrapped(dlg, dlgBase, S.dialogueMinFontSize, boxW, 5, out dlgWrapped, out dlgFs, out dlgLines);
        float dlgH = Mathf.Max(44f, dlgLines * dlgFs * 1.50f + 16f); // v29: 行高1.50＋余白16px
        // v62: セリフ欄の高さは下段に合わせて固定（bubbleHeight）。固定高に
        // 収まらない長いセリフだけフォントを1pxずつ小さくし、文字を切らずに収める。
        while (dlgFs > S.dialogueMinFontSize && y + dlgH + 8f + S.nextButtonHeight + 12f > S.bubbleHeight)
        {
            dlgFs--;
            dlgWrapped = WrapText(dlg, dlgFs, boxW);
            dlgLines = dlgWrapped.Split('\n').Length;
            dlgH = Mathf.Max(44f, dlgLines * dlgFs * 1.50f + 16f);
        }
        // v28: セリフも自分で改行して fullText に入れる。タイプライターは
        // fullText を1文字ずつ出すので、改行も正しいタイミングで現れる。
        // これで、Text の折り返し設定がどうなっていても、必ず複数行になる。
        fullText = dlgWrapped;
        dialogueLabel.resizeTextForBestFit = false;
        dialogueLabel.fontSize = dlgFs;
        if (S.dialogueColorOverride && !S.bubbleLocked) dialogueLabel.color = S.dialogueTextColor; // v54: 専用色スイッチ ON のときだけ適用
        dialogueLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
        dialogueLabel.verticalOverflow = VerticalWrapMode.Overflow; // v29
        SetRectForce(dialogueLabel.rectTransform, padX + S.dialogueOffsetX, y + S.dialogueOffsetY, boxW, dlgH); // v54: セリフオフセット
        y += dlgH + 8f;
        float bubbleH = S.bubbleHeight; // v62: 下段の高さに固定（場面Bと切り替えても下段が動かない）
        if (!S.bubbleLocked) bubblePanel.rectTransform.sizeDelta = new Vector2(S.bubbleWidth, bubbleH); // v43: ロック時はシーン側の大きさを尊重
        if (nextButton != null)
        {
            DedupeButton("NextButton", nextButton); // v42: 2個目の「つぎへ」を残さない
            SetRectForce(nextButton.GetComponent<RectTransform>(), S.bubbleWidth - S.bubblePadding - S.nextButtonWidth, bubbleH - 12f - S.nextButtonHeight, S.nextButtonWidth, S.nextButtonHeight);
            // v26: 次へボタンも白背景＋黒文字にする（クリーム色の吹き出しの上で、枠線つきで見える）
            var nimg = nextButton.GetComponent<Image>();
            if (nimg != null) nimg.color = new Color(1f, 1f, 1f, 1f);
            var nlab = nextButton.GetComponentInChildren<Text>();
            if (nlab != null) nlab.color = S.buttonTextColor; // v43
        }
        currentPart = UiPart.None; // v43
    }

    // v62: 発言プレビューは下段の発言パネル内に固定配置。文章量に合わせて
    // フォントだけを調整し、発言ボタンの位置は動かさない（下段の安定優先）。
    private void LayoutSentence()
    {
        if (sentenceLabel == null || speakButton == null || sentenceBgImg == null || sayPanelImg == null) return;
        float boxW = S.chipsAreaWidth; // v43
        string s = sentenceLabel.text ?? "";
        int fs = FitFontForBox(s, S.sentenceFontSize, 13, boxW, 56f);
        sentenceLabel.resizeTextForBestFit = false;
        sentenceLabel.verticalOverflow = VerticalWrapMode.Overflow; // v29
        sentenceLabel.fontSize = fs;
        if (!S.askPanelLocked)
        {
            sentenceLabel.rectTransform.sizeDelta = new Vector2(boxW, 56f);
            sentenceBgImg.rectTransform.sizeDelta = new Vector2(S.chipsAreaWidth + 8f, 64f);
            speakButton.GetComponent<RectTransform>().sizeDelta = new Vector2(S.speakButtonWidth, S.speakButtonHeight);
        }
    }

    // 文字の縁取り（背景が写真・イラストでも読みやすくする）
    private void AddOutline(Text t, Color c, float d)
    {
        var o = GetOrAdd<Outline>(t.gameObject);
        o.effectColor = c;
        o.effectDistance = new Vector2(d, -d);
    }

    // 文字の影（立体感と視認性の補助）
    private void AddShadowFx(Text t, Color c, float d)
    {
        var sh = GetOrAdd<Shadow>(t.gameObject);
        sh.effectColor = c;
        sh.effectDistance = new Vector2(d, -d);
    }

    private Image MkPanel(Transform parent, Color color, float x, float y, float w, float h, string objName = null)
    {
        var found = FindNamed(parent, objName);
        if (found != null)
        {
            var ei = found.GetComponent<Image>();
            if (ei == null) ei = found.gameObject.AddComponent<Image>();
            // v25: シーン再利用時もスプライトだけは直す。シーンの RoundedSprite
            // （ボーダー26px）は高さ80px未満のパネルで潰れるため、ButtonSprite に替える。
            // 位置・大きさ・色はシーンの手動編集を尊重して変えない。
            ei.sprite = (h < 80f) ? ButtonSprite() : RoundedSprite();
            ei.type = Image.Type.Sliced;
            return ei;
        }
        var go = NewObj(parent, objName ?? "Panel");
        var img = go.AddComponent<Image>();
        // v25: 高さ80px未満のパネル（上部帯・ピル等）は角半径の小さいスプライトを使う。
        // RoundedSprite（ボーダー26px）だと高さが潰れて背景が1pxの線になる。
        img.sprite = (h < 80f) ? ButtonSprite() : RoundedSprite();
        img.type = Image.Type.Sliced;
        img.color = color;
        SetRect(img.rectTransform, x, y, w, h);
        return img;
    }

    private Image MkRect(Transform parent, Color color, float x, float y, float w, float h, string objName = null)
    {
        var found = FindNamed(parent, objName);
        if (found != null)
        {
            var ei = found.GetComponent<Image>();
            return ei != null ? ei : found.gameObject.AddComponent<Image>();
        }
        var go = NewObj(parent, objName ?? "Rect");
        var img = go.AddComponent<Image>();
        img.color = color;
        SetRect(img.rectTransform, x, y, w, h);
        return img;
    }


    // アンカー指定版（座標は通常版と同じ設計座標で渡す）
    private Text MkLabelA(Transform parent, string text, int size, Color color, float x, float y, float w, float h, float ax, float ay, TextAnchor anchor = TextAnchor.UpperLeft, string objName = null)
    {
        var t = MkLabel(parent, text, size, color, x, y, w, h, anchor, objName);
        SetRectA(t.rectTransform, ax, ay, AnchorX(ax, x, w), AnchorY(ay, y, h), w, h);
        return t;
    }

    private Image MkPanelA(Transform parent, Color color, float x, float y, float w, float h, float ax, float ay, string objName = null)
    {
        var img = MkPanel(parent, color, x, y, w, h, objName);
        SetRectA(img.rectTransform, ax, ay, AnchorX(ax, x, w), AnchorY(ay, y, h), w, h);
        return img;
    }

    private Image MkRectA(Transform parent, Color color, float x, float y, float w, float h, float ax, float ay, string objName = null)
    {
        var img = MkRect(parent, color, x, y, w, h, objName);
        SetRectA(img.rectTransform, ax, ay, AnchorX(ax, x, w), AnchorY(ay, y, h), w, h);
        return img;
    }

    // 全面に広がるパネル/矩形
    private Image MkPanelStretch(Transform parent, Color color, string objName = null)
    {
        var img = MkPanel(parent, color, 0, 0, 1280, 720, objName);
        SetRectStretch(img.rectTransform, 0, 0, 0, 0);
        return img;
    }

    private Image MkRectStretch(Transform parent, Color color, string objName = null)
    {
        var img = MkRect(parent, color, 0, 0, 1280, 720, objName);
        SetRectStretch(img.rectTransform, 0, 0, 0, 0);
        return img;
    }

    // 上端に張り付いて横いっぱいに広がる帯
    private Image MkPanelTopBand(Transform parent, Color color, float height, string objName = null)
    {
        var img = MkPanel(parent, color, 0, 0, 1280, height, objName);
        if (preserveLayout) return img;
        var rt = img.rectTransform;
        rt.anchorMin = new Vector2(0, 1);
        rt.anchorMax = new Vector2(1, 1);
        rt.offsetMin = new Vector2(0, -height);
        rt.offsetMax = Vector2.zero;
        return img;
    }

    // 下端に張り付いて横いっぱいに広がる帯
    private Image MkPanelBottomBand(Transform parent, Color color, float height, string objName = null)
    {
        var img = MkPanel(parent, color, 0, 720 - height, 1280, height, objName);
        if (preserveLayout) return img;
        var rt = img.rectTransform;
        rt.anchorMin = new Vector2(0, 0);
        rt.anchorMax = new Vector2(1, 0);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = new Vector2(0, height);
        return img;
    }

    // 下端に張り付いて横いっぱいに広がる矩形
    private Image MkRectBottomBand(Transform parent, Color color, float height, string objName = null)
    {
        var img = MkRect(parent, color, 0, 720 - height, 1280, height, objName);
        if (preserveLayout) return img;
        var rt = img.rectTransform;
        rt.anchorMin = new Vector2(0, 0);
        rt.anchorMax = new Vector2(1, 0);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = new Vector2(0, height);
        return img;
    }

    // 横いっぱいに広がるラベル（中央寄せタイトルなど）
    private Text MkLabelWide(Transform parent, string text, int size, Color color, float y, float h, TextAnchor anchor = TextAnchor.MiddleCenter, string objName = null)
    {
        var t = MkLabel(parent, text, size, color, 0, y, 1280, h, anchor, objName);
        if (preserveLayout) return t;
        var rt = t.rectTransform;
        rt.anchorMin = new Vector2(0, 1);
        rt.anchorMax = new Vector2(1, 1);
        rt.offsetMin = new Vector2(0, -(y + h));
        rt.offsetMax = new Vector2(0, -y);
        return t;
    }

    private void Deselect()
    {
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
    }

    // v42: 同名のボタンが2個以上あったら、指定した1個だけ残して他を消す。
    // 「つぎへ」が2個出たのは、シーン再生成や再レイアウトで同名ボタンが
    // 別々の親の下にできてしまったため。実行時に必ず1個にする。
    private void DedupeButton(string objName, Button keep)
    {
        if (root == null || keep == null) return;
        var all = root.GetComponentsInChildren<Button>(true);
        foreach (var b in all)
        {
            if (b != null && b.name == objName && b != keep)
                Destroy(b.gameObject);
        }
    }

    private Button MkButton(Transform parent, string text, int fontSize, float x, float y, float w, float h, Action onClick, string objName = null)
    {
        var found = FindNamed(parent, objName);
        if (found != null)
        {
            // シーン生成済みのボタンを再利用する（クリック処理だけ付け直す）
            var eb = found.GetComponent<Button>();
            if (eb == null) eb = found.gameObject.AddComponent<Button>();
            if (eb.targetGraphic == null) eb.targetGraphic = found.GetComponent<Image>();
            // v25: シーン再利用時もスプライトと遷移だけは直す。シーンの
            // RoundedSprite（ボーダー26px）は小さいボタンで潰れ、ColorTint は
            // 白でボタンの色を上書きしてしまう。位置・大きさ・色は変えない。
            var eimg = found.GetComponent<Image>();
            if (eimg != null) { eimg.sprite = ButtonSprite(); eimg.type = Image.Type.Sliced; }
            // v42: 再利用時も表示文字を必ず入れる。シーンの Caption が空や古いままだと
            // 文字なし／古い文字のボタンが残る。
            var ecap = found.GetComponentInChildren<Text>();
            if (ecap != null) { ecap.text = text; ecap.fontSize = fontSize; }
            eb.transition = Selectable.Transition.None;
            if (onClick != null) eb.onClick.AddListener(() => { Deselect(); onClick(); });
            return eb;
        }
        var go = NewObj(parent, objName ?? "Button");
        var img = go.AddComponent<Image>();
        img.sprite = ButtonSprite();
        img.type = Image.Type.Sliced;
        img.color = new Color(0.23f, 0.24f, 0.35f, 1f);
        SetRect(img.rectTransform, x, y, w, h);
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        // v25: Button の ColorTint は normalColor（白）で Image の色を上書きして
        // しまうため、設定した紺色のボタンが白くなり、白文字が見えなくなっていた。
        // 色は img.color で直接決め、選択状態も直接変えるので、遷移は使わない。
        btn.transition = Selectable.Transition.None;
        var nav = btn.navigation;
        nav.mode = Navigation.Mode.None;
        btn.navigation = nav;
        var label = MkLabel(go.transform, text, fontSize, Color.white, 0, 0, w, h, TextAnchor.MiddleCenter, "Caption");
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        if (onClick != null) btn.onClick.AddListener(() => { Deselect(); onClick(); });
        return btn;
    }


    // v26: 小さい操作ボタン（チップの移動・削除、ページ送り）は白背景＋黒文字にする。
    // 紺背景＋白文字だと、暗い発言パネルやクリーム色のパレットの上で沈んで見えたため。
    private void LightButton(Button b)
    {
        if (b == null) return;
        var img = b.GetComponent<Image>();
        if (img != null) img.color = new Color(1f, 1f, 1f, 1f);
        var lab = b.GetComponentInChildren<Text>();
        if (lab != null) lab.color = S.buttonTextColor; // v43
    }

    private Button MkButtonA(Transform parent, string text, int fontSize, float x, float y, float w, float h, Action onClick, float ax, float ay, string objName = null)
    {
        var btn = MkButton(parent, text, fontSize, x, y, w, h, onClick, objName);
        SetRectA(btn.GetComponent<RectTransform>(), ax, ay, AnchorX(ax, x, w), AnchorY(ay, y, h), w, h);
        return btn;
    }

    private void AddPointerDown(GameObject go, Action a)
    {
        var et = GetOrAdd<EventTrigger>(go);
        et.triggers.Clear();
        var entry = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
        entry.callback.AddListener(delegate { a(); });
        et.triggers.Add(entry);
    }

    private void AddPointerExit(GameObject go, Action a)
    {
        var et = GetOrAdd<EventTrigger>(go);
        var entry = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
        entry.callback.AddListener(delegate { a(); });
        et.triggers.Add(entry);
    }

    private void AddPointerEnter(GameObject go, Action a)
    {
        var et = GetOrAdd<EventTrigger>(go);
        et.triggers.Clear();
        var entry = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
        entry.callback.AddListener(delegate { a(); });
        et.triggers.Add(entry);
    }

    private Color HexColor(string hex, Color def)
    {
        Color c;
        if (!string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out c)) return c;
        return def;
    }

    private Texture2D LoadTex(string godotPath)
    {
        // "res://assets/lilia.png" -> Resources "assets/lilia"
        string p = godotPath ?? "";
        if (p.StartsWith("res://")) p = p.Substring(6);
        int dot = p.LastIndexOf('.');
        if (dot > 0) p = p.Substring(0, dot);
        Texture2D tex;
        if (texCache.TryGetValue(p, out tex)) return tex;
        tex = Resources.Load<Texture2D>(p);
        texCache[p] = tex;
        return tex;
    }

    // ---------- 画面構築 ----------
    private void BuildUi()
    {
        bgSky = MkRectStretch(root, Color.white, "BgSky");
        bgSky.raycastTarget = false;
        bgGround = MkRectBottomBand(root, Color.white, 160, "BgGround");
        bgGround.raycastTarget = false;
        var bgArtGo = FindOrNew(root, "BgArt");
        bgArt = GetOrAdd<RawImage>(bgArtGo);
        bgArt.raycastTarget = false;
        bgArtGo.SetActive(false);

        currentPart = UiPart.Portrait; // v43
        portraitBox = SetRect(FindOrNew(root, "PortraitBox").GetComponent<RectTransform>(), S.portraitX, S.portraitY, S.portraitWidth, S.portraitHeight);
        // 立ち絵は画面上端の中央にアンカーする（横幅が変わっても中央を保つ）
        if (!preserveLayout && !S.portraitLocked)
        {
            portraitBox.anchorMin = new Vector2(0.5f, 1);
            portraitBox.anchorMax = new Vector2(0.5f, 1);
            portraitBox.pivot = new Vector2(0.5f, 1);
            portraitBox.anchoredPosition = new Vector2(0, -S.portraitY);
        }
        currentPart = UiPart.None; // v43
        var pgo = FindOrNew(portraitBox, "Portrait");
        portraitImg = GetOrAdd<RawImage>(pgo);
        portraitImg.raycastTarget = false;
        var prt = portraitImg.rectTransform;
        if (!preserveLayout)
        {
            prt.anchorMin = new Vector2(0.5f, 0.5f);
            prt.anchorMax = new Vector2(0.5f, 0.5f);
            prt.pivot = new Vector2(0.5f, 0.5f);
            prt.anchoredPosition = Vector2.zero;
        }

        // 全面クリックで進む（ボタン類より下の層に置く）
        var catcher = MkRectStretch(root, new Color(0, 0, 0, 0), "ClickCatcher");
        AddPointerDown(catcher.gameObject, OnClickAdvance);

        // 上部: 浮いたピル型ステータス表示（参考画像風）
        currentPart = UiPart.TopBar; // v43
        var top = SetRect(FindOrNew(root, "TopBar").GetComponent<RectTransform>(), 0, 0, S.referenceWidth, S.referenceHeight).transform;
        // v23: 上部に濃い帯を追加（タイトル/ピルが背景・立ち絵に浮かないように）。
        // 新規要素なので preserveLayout に関わらず帯の配置をここで確定する。
        var topBand = MkPanelTopBand(top, PanelCol(S.topBarPanelColorOverride, S.topBarPanelColor, S.topBarLocked, new Color(0.05f, 0.06f, 0.12f, 0.95f)), S.topBarHeight, "TopBand"); // v55: パネル専用色
        topBand.raycastTarget = false;
        var tbRt = topBand.rectTransform;
        tbRt.anchorMin = new Vector2(0, 1); tbRt.anchorMax = new Vector2(1, 1);
        tbRt.offsetMin = new Vector2(0, -S.topBarHeight); tbRt.offsetMax = Vector2.zero;
        AttachHoverPop(MkButton(top, "🗺 マップ", 16, 16, 8, 120, 40, ShowMap, "MapButton"), 1.045f, 1.025f);
        var titleLbl = MkLabel(top, "ことばを紡ぐ恋愛シミュレーション", 18, new Color(1, 1, 1, 1f), 148, 14, 420, 26, TextAnchor.UpperLeft, "GameTitleLabel");
        titleLbl.raycastTarget = false;
        AddOutline(titleLbl, new Color(0, 0, 0, 0.55f), 1.5f);
        var affPill = MkPanelA(top, new Color(0.08f, 0.08f, 0.14f, 0.88f), 588, 8, S.statusPillWidth, S.statusPillHeight, 1, 1, "AffectionPill");
        affPill.raycastTarget = false;
        affectionLabel = MkLabel(affPill.transform, "", S.statusFontSize, new Color(1f, 1f, 1f), 10, 6, S.statusPillWidth - 20f, 20, TextAnchor.UpperLeft, "AffectionLabel");
        affectionLabel.raycastTarget = false;
        AddOutline(affectionLabel, new Color(0, 0, 0, 0.45f), 1f);
        var affBarBg = MkRect(affPill.transform, new Color(0, 0, 0, 0.45f), 10, 30, S.statusPillWidth - 20f, 6, "AffectionBarBg");
        affBarBg.raycastTarget = false;
        var affFill = MkRect(affPill.transform, new Color(0.45f, 0.9f, 0.55f), 10, 30, S.statusPillWidth - 20f, 6, "AffectionBarFill");
        affFill.raycastTarget = false;
        affFillRt = affFill.rectTransform;
        var funPill = MkPanelA(top, new Color(0.08f, 0.08f, 0.14f, 0.88f), 836, 8, S.statusPillWidth, S.statusPillHeight, 1, 1, "FunPill");
        funPill.raycastTarget = false;
        funLabel = MkLabel(funPill.transform, "", S.statusFontSize, new Color(1f, 1f, 1f), 10, 6, S.statusPillWidth - 20f, 20, TextAnchor.UpperLeft, "FunLabel");
        funLabel.raycastTarget = false;
        AddOutline(funLabel, new Color(0, 0, 0, 0.45f), 1f);
        var funBarBg = MkRect(funPill.transform, new Color(0, 0, 0, 0.45f), 10, 30, S.statusPillWidth - 20f, 6, "FunBarBg");
        funBarBg.raycastTarget = false;
        var funFill = MkRect(funPill.transform, new Color(1f, 0.75f, 0.3f), 10, 30, S.statusPillWidth - 20f, 6, "FunBarFill");
        funFill.raycastTarget = false;
        funFillRt = funFill.rectTransform;
        AttachHoverPop(MkButtonA(top, "📖 思い出", 15, 1084, 8, 96, 40, ToggleBacklog, 1, 1, "BacklogButton"), 1.045f, 1.025f);
        currentPart = UiPart.None; // v43

        BuildTimerBar();
        BuildFrame();
        BuildEvalCard();
        BuildTitleScreen();
        BuildMapScreen();
        BuildResultScreen();
        BuildTeachPanel();
        BuildBacklog();
    }

    private void BuildTimerBar()
    {
        // v25: タイマー文字とバーは、立ち絵や背景写真の上に直接置くと読めないため、
        // 濃い帯の上にまとめて置く（帯は MkRect＝スプライト無しなので潰れない）。
        // v62: タイマーは場面Bでのみ、上段の下端（下段の真上）に小さく出す
        timerStripImg = MkRectA(root, new Color(0.05f, 0.06f, 0.12f, 0.85f), 12, 350, 1256, 42, 0, 0, "TimerStrip");
        timerStripImg.raycastTarget = false;
        timerLabel = MkLabelA(root, "", 17, new Color(1f, 0.95f, 0.85f), 24, 356, 300, 30, 0, 0, TextAnchor.UpperLeft, "TimerLabel"); // v29: 17pxは22pxでは足りない→30
        AddOutline(timerLabel, new Color(0, 0, 0, 0.55f), 1.5f);
        timerBg = MkRectA(root, new Color(0.05f, 0.05f, 0.1f, 0.75f), 340, 365, 908, 12, 0, 0, "TimerBarBg");
        timerBg.raycastTarget = false;
        var fill = MkRectA(root, new Color(0.45f, 0.9f, 0.5f), 340, 365, 908, 12, 0, 0, "TimerBarFill");
        fill.raycastTarget = false;
        timerFill = fill;
        timerFillRt = fill.rectTransform;
        SetTimerVisible(false);
    }

    private void BuildEvalCard()
    {
        currentPart = UiPart.EvalCard; // v43
        // 右下の「今回の評価」カード（参考画像風）
        var card = MkPanelA(root, PanelCol(S.evalCardPanelColorOverride, S.evalCardPanelColor, S.evalCardLocked, new Color(0.98f, 0.96f, 0.90f, 0.97f)), S.evalCardX, S.evalCardY, S.evalCardWidth, S.evalCardHeight, 1, 0, "EvalCard"); // v55: パネル専用色
        card.raycastTarget = false;
        evalCardImg = card; // v62: 場面A/Bの表示切替用
        var ct = card.transform;
        var title = MkLabel(ct, "✨ 今回の評価 ✨", S.evalTitleFontSize, new Color(0.35f, 0.28f, 0.15f), 12, 14, S.evalCardWidth - 24f, 28, TextAnchor.MiddleCenter, "EvalTitle");
        title.raycastTarget = false;
        // v71: 見出しがカード上端に張り付いて見づらかったため少し下げ、位置を確定させる。
        SetRectForce(title.rectTransform, 12, 14, S.evalCardWidth - 24f, 28);
        MkEvalRow(ct, "♥ 好感度", 42, "EvalAffLabel", "EvalAffValue", out evalAffValue); // v56: ラベルと数値を分離
        MkEvalRow(ct, "😊 面白さ", 70, "EvalFunLabel", "EvalFunValue", out evalFunValue);
        MkEvalRow(ct, "🤝 信頼度", 98, "EvalTrustLabel", "EvalTrustValue", out evalTrustValue);
        var miniGo = FindOrNew(ct, "EvalMini");
        SetRect(miniGo.GetComponent<RectTransform>(), 16, 130, 76, 112);
        evalMini = GetOrAdd<RawImage>(miniGo);
        evalMini.raycastTarget = false;
        resultLabel = MkLabel(ct, "", S.evalReasonFontSize, new Color(0.25f, 0.22f, 0.18f), 104, 130, S.evalCardWidth - 120f, 150, TextAnchor.UpperLeft, "EvalResultLabel"); // v62: カード高308に合わせて理由欄を150に（y130+150=280<308）
        resultLabel.resizeTextForBestFit = false; // v23: SetFittedText() が文字量で決める
        currentPart = UiPart.None; // v43
    }

    private void SetTimerVisible(bool v)
    {
        if (timerStripImg != null) timerStripImg.gameObject.SetActive(v);
        timerLabel.gameObject.SetActive(v);
        timerBg.gameObject.SetActive(v);
        timerFill.gameObject.SetActive(v);
    }

    private void BuildFrame()
    {
        // 画面全体を覆う透明な土台（中身は吹き出し・発言パネル・単語パレットに分離）
        var panel = MkPanelStretch(root, new Color(0, 0, 0, 0), "FramePanel");
        panel.raycastTarget = false;
        msgPanel = panel.rectTransform;
        var pt = panel.transform;

        // v62: 場面Aのセリフ欄（画面下の下段・左側を大きく使う）。
        // 高さは下段に合わせて固定し、LayoutBubble() が中身を組み直す。
        currentPart = UiPart.Bubble; // v43
        var bubble = MkPanel(pt, PanelCol(S.bubblePanelColorOverride, S.bubblePanelColor, S.bubbleLocked, new Color(0.98f, 0.96f, 0.90f, 0.97f)), S.bubbleX, S.bubbleY, S.bubbleWidth, S.bubbleHeight, "SpeechBubble"); // v55: パネル専用色
        bubble.raycastTarget = false;
        bubblePanel = bubble;
        nameLabel = MkLabel(pt, "", S.nameFontSize, NameColor(new Color(0.25f, 0.45f, 0.25f)), S.bubbleX + S.bubblePadding, S.bubbleY + S.bubbleTopPadding, S.bubbleWidth - 2f * S.bubblePadding, S.nameHeight, TextAnchor.UpperLeft, "NameLabel");
        AddOutline(nameLabel, new Color(1, 1, 1, 0.55f), 1f);
        personalityLabel = MkLabel(pt, "", S.personalityFontSize, new Color(0.32f, 0.28f, 0.22f), S.bubbleX + S.bubblePadding, S.bubbleY + 56, S.bubbleWidth - 2f * S.bubblePadding, 48, TextAnchor.UpperLeft, "PersonalityLabel");
        personalityLabel.resizeTextForBestFit = false;
        dialogueLabel = MkLabel(pt, "", S.dialogueFontSize, DialogueColor(S.textColor), S.bubbleX + S.bubblePadding, S.bubbleY + 112, S.bubbleWidth - 2f * S.bubblePadding, 150, TextAnchor.UpperLeft, "DialogueLabel");
        dialogueLabel.resizeTextForBestFit = false;
        AddShadowFx(dialogueLabel, new Color(0, 0, 0, 0.15f), 1f);
        nextButton = MkButton(pt, "つぎへ ▼", S.nextButtonFontSize, S.bubbleX + S.bubbleWidth - S.bubblePadding - S.nextButtonWidth, S.bubbleY + S.bubbleHeight - 12 - S.nextButtonHeight, S.nextButtonWidth, S.nextButtonHeight, OnNext, "NextButton");
        AttachHoverPop(nextButton, 1.06f, 1.03f, 0.2f); // v69: 主ボタンは中くらい
        DedupeButton("NextButton", nextButton); // v42: 2個目の「つぎへ」を残さない

        // v62: 場面Bの発言UI（下段全体）。上端に質問を1行残し、下は
        // 左＝単語パレット／右＝発言パネルの2列にする。場面Aでは丸ごと消える。
        askGroup = FindOrNew(pt, "AskGroup");
        SetRectStretch(askGroup.GetComponent<RectTransform>(), 0, 0, 0, 0);
        var at = askGroup.transform;
        float bandTop = S.referenceHeight - S.bandHeight; // 下段の上端（396）
        currentPart = UiPart.Palette; // v43
        var qPanel = MkPanel(at, PanelCol(S.bubblePanelColorOverride, S.bubblePanelColor, S.bubbleLocked, new Color(0.98f, 0.96f, 0.90f, 0.97f)), 16, bandTop, S.referenceWidth - 32, 44, "QuestionPanel");
        qPanel.raycastTarget = false;
        questionPanelImg = qPanel;
        questionLabel = MkLabel(at, "", 17, S.textColor, 40, bandTop + 11, S.referenceWidth - 80, 28, TextAnchor.UpperLeft, "QuestionLabel");
        // v71: 文字が枠の上端・左端に張り付いて見切れていたため、少し下・右へ寄せて
        // シーン再利用時も位置を確定させる（枠自体は変えない）。
        SetRectForce(questionLabel.rectTransform, 40, bandTop + 11, S.referenceWidth - 80, 28);
        questionLabel.resizeTextForBestFit = false;
        questionLabel.raycastTarget = false;
        // 旧「あなたの発言」見出しは場面Bでは質問行が代わりになるため消す
        var oldSayTitle = FindNamed(at, "SayTitleLabel");
        if (oldSayTitle != null) oldSayTitle.gameObject.SetActive(false);
        currentPart = UiPart.AskPanel; // v43
        var sayPanel = MkPanelA(at, PanelCol(S.askPanelPanelColorOverride, S.askPanelPanelColor, S.askPanelLocked, new Color(0.10f, 0.11f, 0.18f, 0.96f)), S.askPanelX, S.askPanelY, S.askPanelWidth, S.askPanelHeight, 1, 1, "SayPanel"); // v55: パネル専用色
        sayPanelImg = sayPanel;
        sayPanel.raycastTarget = false;
        var chipsBg = MkRectA(at, new Color(0, 0, 0, 0.20f), S.askPanelX + 16, S.askPanelY + 8, S.chipsAreaWidth + 8f, S.chipsAreaHeight + 8f, 1, 1, "ChipsBg");
        chipsBg.raycastTarget = false;
        chipsBgImg = chipsBg;
        chipsGroup = SetRectA(FindOrNew(at, "Chips").GetComponent<RectTransform>(), 1, 1, AnchorX(1, S.askPanelX + 20, S.chipsAreaWidth), AnchorY(1, S.askPanelY + 12, S.chipsAreaHeight), S.chipsAreaWidth, S.chipsAreaHeight);
        chipButtons = new Button[5];
        chipButtons[0] = MkButtonA(at, "◀", 15, S.askPanelX + 20, S.askPanelY + 88, 40, 30, () => MoveChip(-1), 1, 1, "ChipPrevButton");
        chipButtons[1] = MkButtonA(at, "▶", 15, S.askPanelX + 64, S.askPanelY + 88, 40, 30, () => MoveChip(1), 1, 1, "ChipNextButton");
        chipButtons[2] = MkButtonA(at, "削除", 15, S.askPanelX + 108, S.askPanelY + 88, 64, 30, DeleteChip, 1, 1, "ChipDeleteButton");
        chipButtons[3] = MkButtonA(at, "↩ 一つ戻す", 14, S.askPanelX + 176, S.askPanelY + 88, 118, 30, UndoLast, 1, 1, "ChipUndoButton");
        chipButtons[4] = MkButtonA(at, "全解除", 15, S.askPanelX + 298, S.askPanelY + 88, 146, 30, ClearSelected, 1, 1, "ChipClearButton");
        foreach (var cb in chipButtons) { LightButton(cb); AttachHoverPop(cb, 1.03f, 1.015f, 0.15f); } // v69: 密集ボタンはごく弱
        var sentenceBg = MkRectA(at, new Color(1, 1, 1, 0.08f), S.askPanelX + 16, S.askPanelY + 126, S.chipsAreaWidth + 8f, 64, 1, 1, "SentenceBg");
        sentenceBgImg = sentenceBg;
        sentenceBg.raycastTarget = false;
        sentenceLabel = MkLabelA(at, "（まだ何も選んでいません）", S.sentenceFontSize, new Color(0.9f, 0.97f, 1f), S.askPanelX + 20, S.askPanelY + 130, S.chipsAreaWidth, 56, 1, 1, TextAnchor.UpperLeft, "SentenceLabel");
        sentenceLabel.resizeTextForBestFit = false; // v23: LayoutSentence() が文字量で決める
        AddOutline(sentenceLabel, new Color(0, 0, 0, 0.5f), 1f);
        speakButton = MkButtonA(at, "✨ 発言する ▶", S.speakButtonFontSize, S.askPanelX + 20, S.askPanelY + 198, S.speakButtonWidth, S.speakButtonHeight, () => DoSpeak(false), 1, 1, "SpeakButton");
        speakButton.GetComponent<Image>().color = new Color(0.20f, 0.42f, 0.24f); // v25: 色だけはシーンでも上書きする（白文字のコントラストのため。位置・大きさは変えない）
        AttachHoverPop(speakButton, 1.06f, 1.03f, 0.2f); // v69: 主ボタンは中くらい
        currentPart = UiPart.Palette; // v43
        var palPanel = MkPanelA(at, PanelCol(S.palettePanelColorOverride, S.palettePanelColor, S.paletteLocked, new Color(0.98f, 0.96f, 0.90f, 0.97f)), S.paletteX, S.paletteY, S.paletteWidth, S.paletteHeight, 0, 0, "PalettePanel"); // v55: パネル専用色
        palPanel.raycastTarget = false;
        palettePanelImg = palPanel;
        tabsArea = SetRectForce(FindOrNew(at, "Tabs").GetComponent<RectTransform>(), S.paletteX + 16f, S.tabAreaY, S.tabAreaWidth, S.tabAreaHeight);
        BuildSearchField(at, S.paletteX + 16f, S.paletteY + 8f, S.searchFieldWidth, S.searchBarHeight); // v62: パレット上端から8px
        paletteArea = SetRectForce(FindOrNew(at, "Palette").GetComponent<RectTransform>(), S.paletteX + 16f, S.paletteGridY, S.paletteGridWidth, S.paletteGridHeight);
        var hint = MkLabelA(at, "ⓘ 単語を選んで、自由に文章を作りましょう！", 14, new Color(0.32f, 0.28f, 0.22f), S.paletteX + 16, S.paletteY + 212, 520, 28, 0, 0, TextAnchor.UpperLeft, "PaletteHintLabel");
        hint.color = new Color(0.32f, 0.28f, 0.22f); // v25: シーン再利用時も色を直す
        hint.raycastTarget = false;
        hintLabel = hint;
        // パレットのページ送り（ヒント文と重ならない右側）
        pagePrevButton = MkButtonA(at, "◀", 14, S.paletteX + 604, S.paletteY + 212, 36, 24, () => ChangePalettePage(-1), 0, 0, "PalettePrevButton");
        LightButton(pagePrevButton);
        AttachHoverPop(pagePrevButton, 1.03f, 1.015f, 0.15f);
        palettePageLabel = MkLabelA(at, "1 / 1", 14, new Color(0.32f, 0.28f, 0.22f), S.paletteX + 644, S.paletteY + 212, 56, 28, 0, 0, TextAnchor.MiddleCenter, "PalettePageLabel");
        palettePageLabel.color = new Color(0.32f, 0.28f, 0.22f); // v25: シーン再利用時も色を直す
        palettePageLabel.raycastTarget = false;
        pageNextButton = MkButtonA(at, "▶", 14, S.paletteX + 704, S.paletteY + 212, 36, 24, () => ChangePalettePage(1), 0, 0, "PaletteNextButton");
        LightButton(pageNextButton);
        AttachHoverPop(pageNextButton, 1.03f, 1.015f, 0.15f);
        askGroup.SetActive(false);
        currentPart = UiPart.None; // v43
    }

    private void BuildSearchField(Transform parent, float x, float y, float w, float h)
    {
        var go = FindOrNew(parent, "SearchField");
        // v40: 検索欄の位置・大きさはレイアウト変更をシーン側にも反映するため強制する
        SetRectForce(go.GetComponent<RectTransform>(), x, y, w, h);
        var img = go.GetComponent<Image>();
        if (img == null) img = go.AddComponent<Image>();
        // v25: シーン再利用時もスプライトを ButtonSprite に直す（RoundedSprite は高さ30pxで潰れる）。
        img.sprite = ButtonSprite();
        img.type = Image.Type.Sliced;
        img.color = new Color(1f, 1f, 1f, 0.95f);
        var field = GetOrAdd<InputField>(go);
        var textComp = MkLabel(go.transform, "", S.searchFontSize, new Color(0.25f, 0.22f, 0.18f), 10, 0, w - 16, h, TextAnchor.MiddleLeft, "SearchText");
        textComp.supportRichText = false;
        var ph = MkLabel(go.transform, "✏ 打つと単語に変換", S.searchPlaceholderFontSize, new Color(0.35f, 0.32f, 0.28f), 10, 0, w - 16, h, TextAnchor.MiddleLeft, "SearchPlaceholder");
        ph.color = new Color(0.35f, 0.32f, 0.28f); // v25: シーン再利用時も色を直す
        field.textComponent = textComp;
        field.placeholder = ph;
        field.onValueChanged.AddListener((string s) => { searchText = s; palettePage = 0; RenderPaletteGrid(); });
        searchField = field;
        // 案1「打って変換」: Enterで入力を終えたら、打った文字を単語に変換して文に加える
        field.onEndEdit.AddListener((string s) => ConvertSearchToWords());
        // v40: ボタンは入力欄の下ではなく右隣に、入力欄と同じ高さで大きく置く（位置は強制）
        var convB = MkButtonA(parent, "⌨ 単語にする", S.searchButtonFontSize, x + w + 8, y, S.searchButtonWidth, h, () => ConvertSearchToWords(), 0, 0, "SearchConvertButton");
        LightButton(convB);
        searchConvertButton = convB; // v62: 強制配置用
        SetRectForce(convB.GetComponent<RectTransform>(), x + w + 8, y, S.searchButtonWidth, h);
        AttachHoverPop(convB, 1.04f, 1.02f); // v69: 選択肢は中弱
        var freeB = MkButtonA(parent, "そのまま使う", S.searchButtonFontSize, x + w + 8 + S.searchButtonWidth + 8, y, S.searchButtonWidth, h, () => AddFreeWord(), 0, 0, "SearchFreeButton");
        LightButton(freeB);
        searchFreeButton = freeB; // v62: 強制配置用
        SetRectForce(freeB.GetComponent<RectTransform>(), x + w + 8 + S.searchButtonWidth + 8, y, S.searchButtonWidth, h);
        AttachHoverPop(freeB, 1.04f, 1.02f);
    }

    // 打った文字を語彙の単語列に変換して、発言のチップとして追加する。
    // 変換できなかった部分は入力欄に残し、直したりパレットから探したりできるようにする
    private void ConvertSearchToWords()
    {
        if (searchField == null || phase != "ask") return;
        string s = searchField.text;
        if (string.IsNullOrEmpty(s)) return;
        string unmatched;
        var words = WordSegmenter.Segment(s, J.GetList(dataWords, "words"), out unmatched);
        if (words.Count == 0) return;
        foreach (var w in words) AddWord(w);
        searchField.text = unmatched;
        RefreshSentence();
        if (unmatched != "" && hintLabel != null) // v62: 評価カードは場面Bで消えるためヒント欄に出す
            hintLabel.text = "『" + unmatched + "』は未登録の言葉でした。近い言葉をパレットに出しています。そのまま使うこともできます。";
    }

    // 入力欄の言葉を、まだ彼女が知らない言葉（free）としてそのまま文に入れる。
    // 発言すると彼女が聞き返し、意味を教えると語彙に定着する
    private void AddFreeWord()
    {
        if (searchField == null || phase != "ask") return;
        string s = searchField.text;
        if (string.IsNullOrEmpty(s)) return;
        s = s.Replace(" ", "").Replace("　", "").Replace("、", "").Replace("。", "")
             .Replace("\"", "").Replace("\\", "");
        if (s.Length == 0) return;
        if (s.Length > 12) s = s.Substring(0, 12);
        var w = new Dictionary<string, object>();
        w["text"] = s;
        w["category"] = "free";
        w["tags"] = new List<object>();
        AddWord(w);
        searchField.text = "";
        RefreshSentence();
    }

    // v62: 場面切り替え。場面A（キャラが喋る）はセリフ欄＋評価カードだけ、
    // 場面B（言葉を考えて発言）は質問行＋単語パレット＋発言パネルだけを出し、
    // 使わない側は完全に消す。タイマーは場面Bでのみ出す。
    private void LayoutFrame(bool ask, bool animate)
    {
        if (ConversationFocus)
        {
            if (bubblePanel != null) bubblePanel.gameObject.SetActive(false);
            if (evalCardImg != null) evalCardImg.gameObject.SetActive(false);
            if (askGroup != null) askGroup.SetActive(false);
            SetTimerVisible(false);
            return;
        }
        if (bubblePanel != null) bubblePanel.gameObject.SetActive(!ask);
        if (evalCardImg != null) evalCardImg.gameObject.SetActive(!ask);
        if (askGroup != null) askGroup.SetActive(ask);
        SetTimerVisible(ask);
    }

    // ---------- 会話集中モード（ローカル試行） ----------
    // 上部バーの帯・タイトル・好感度／面白さピルを消し、マップ／思い出だけを
    // 隅に小さく残す。下部グラデーションと心の声バブル（雲形）を生成する。
    private void BuildFocusChrome()
    {
        string[] hideNames = { "TopBand", "GameTitleLabel", "AffectionPill", "FunPill" };
        foreach (var n in hideNames)
        {
            var t = FindNamed(root, n);
            if (t != null) t.gameObject.SetActive(false);
        }
        string[] cornerButtons = { "MapButton", "BacklogButton" };
        foreach (var n in cornerButtons)
        {
            var t = FindNamed(root, n);
            if (t == null) continue;
            var img = t.GetComponent<Image>();
            if (img != null) img.color = new Color(0f, 0f, 0f, 0f);
            var lab = t.GetComponentInChildren<Text>();
            if (lab != null)
            {
                lab.color = Color.white;
                AddOutline(lab, new Color(0.08f, 0.10f, 0.08f, 0.9f), 1.5f);
            }
        }
        var gradGo = FindOrNew(root, "FocusGradient");
        focusGradient = GetOrAdd<RawImage>(gradGo);
        focusGradient.texture = MakeGradientTexture();
        focusGradient.raycastTarget = false;
        SetRectForce(focusGradient.rectTransform, 0, 500, 1280, 220);
        var bubGo = FindOrNew(root, "FocusThoughtBubble");
        focusThoughtBubble = GetOrAdd<RawImage>(bubGo);
        focusThoughtBubble.texture = MakeThoughtTexture();
        focusThoughtBubble.raycastTarget = false;
        SetRectForce(focusThoughtBubble.rectTransform, 734, 42, 460, 170);
        focusThoughtBubble.gameObject.SetActive(false);
        // プレイヤーのセリフ（枠なし・名前は青で区別）
        focusPlayerName = MkLabel(root, "あなた", 24, new Color(0.67f, 0.82f, 0.96f),
            176, 492, 300, 34, TextAnchor.UpperLeft, "FocusPlayerName");
        AddOutline(focusPlayerName, new Color(0.06f, 0.09f, 0.13f, 0.95f), 1.5f);
        focusPlayerLine = MkLabel(root, "", 31, Color.white,
            64, 600, 980, 44, TextAnchor.UpperLeft, "FocusPlayerLine");
        AddOutline(focusPlayerLine, new Color(0.06f, 0.09f, 0.13f, 0.95f), 2f);
        // preserveLayout 時は MkLabel の配置が省略されるため、強制配置する
        focusHerShadow = MkShadowPanel("FocusHerShadow");
        focusPlayerShadow = MkShadowPanel("FocusPlayerShadow");
        focusHintLabel = MkLabel(root, "右クリック／Backspaceで消す　スクロールで助詞・Tabで文末に切替　キーボード入力も可", 17,
            new Color(0.92f, 0.95f, 0.97f, 0.85f), 64, 656, 760, 24, TextAnchor.UpperLeft, "FocusHint");
        focusHintLabel.fontStyle = FontStyle.Bold;
        AddOutline(focusHintLabel, new Color(0.06f, 0.09f, 0.13f, 0.9f), 1.5f);
        SetRectForce(focusHintLabel.rectTransform, 64, 656, 760, 24);
        focusHintLabel.gameObject.SetActive(false);
        SetRectForce(focusPlayerName.rectTransform, 176, 492, 300, 34);
        SetRectForce(focusPlayerLine.rectTransform, 64, 600, 980, 44);
        focusPlayerName.gameObject.SetActive(false);
        focusPlayerLine.gameObject.SetActive(false);
        // 浮かぶ言葉（5個）。位置は右側に散らす（完成イラストの配置）
        float[][] slots = {
            new float[] { 800, 286 }, new float[] { 968, 348 }, new float[] { 716, 404 },
            new float[] { 896, 452 }, new float[] { 1064, 262 } };
        for (int i = 0; i < slots.Length; i++)
        {
            int idx = i;
            var b = MkButton(root, "", 22, slots[i][0], slots[i][1], 168, 46,
                () => OnFocusWord(idx), "FocusWord" + i);
            b.GetComponent<Image>().color = new Color(1f, 0.99f, 0.96f, 0.94f);
            var cap = b.GetComponentInChildren<Text>();
            if (cap != null) cap.color = new Color(0.20f, 0.17f, 0.14f);
            AddPointerEnter(b.gameObject, () => b.transform.localScale = new Vector3(1.14f, 1.14f, 1f));
            AddPointerExit(b.gameObject, () => b.transform.localScale = Vector3.one);
            SetRectForce(b.GetComponent<RectTransform>(), slots[i][0], slots[i][1], 168, 46);
            ForceCaptionStretch(b);
            b.gameObject.SetActive(false);
            focusWordButtons.Add(b);
            focusWordTexts.Add("");
        }
        // スクロールキー（助詞の真上に小さく。枠なし、選択は文字色と大きさだけ）
        focusScrollUp = MkLabel(root, "▲", 13, new Color(1f, 0.94f, 0.80f),
            0, 0, 40, 20, TextAnchor.MiddleCenter, "FocusScrollUp");
        focusScrollPrev = MkLabel(root, "", 19, new Color(1f, 0.97f, 0.92f, 0.85f),
            0, 0, 80, 26, TextAnchor.MiddleCenter, "FocusScrollPrev");
        focusScrollCur = MkLabel(root, "", 26, new Color(1f, 0.84f, 0.47f),
            0, 0, 80, 32, TextAnchor.MiddleCenter, "FocusScrollCur");
        focusScrollNext = MkLabel(root, "", 19, new Color(1f, 0.97f, 0.92f, 0.85f),
            0, 0, 80, 26, TextAnchor.MiddleCenter, "FocusScrollNext");
        focusScrollDown = MkLabel(root, "▼", 13, new Color(1f, 0.94f, 0.80f),
            0, 0, 40, 20, TextAnchor.MiddleCenter, "FocusScrollDown");
        foreach (var t in new[] { focusScrollUp, focusScrollPrev, focusScrollCur, focusScrollNext, focusScrollDown })
        {
            AddOutline(t, new Color(0.12f, 0.10f, 0.08f, 0.9f), 1.5f);
            t.gameObject.SetActive(false);
        }
        focusSpeakButton = MkButton(root, "発言する", 23, 1058, 640, 168, 52,
            () => OnFocusSpeak(), "FocusSpeakButton");
        focusSpeakButton.GetComponent<Image>().color = new Color(0.34f, 0.55f, 0.38f, 1f);
        SetRectForce(focusSpeakButton.GetComponent<RectTransform>(), 1058, 640, 168, 52);
        ForceCaptionStretch(focusSpeakButton);
        focusSpeakButton.gameObject.SetActive(false);
    }

    // 枠なしセリフ（画面下・太字・縁取り）と心の声バブルの配置。
    // LayoutBubble の集中モード版。吹き出しパネル・単語UI・評価カード・
    // タイマー・つぎへボタンは出さない（進行は全面クリック／Enter／Space）。
    private void LayoutFocusText()
    {
        if (nameLabel == null || dialogueLabel == null || personalityLabel == null) return;
        if (nameLabel.transform.parent != root) nameLabel.transform.SetParent(root, false);
        if (dialogueLabel.transform.parent != root) dialogueLabel.transform.SetParent(root, false);
        if (personalityLabel.transform.parent != root) personalityLabel.transform.SetParent(root, false);
        if (bubblePanel != null) bubblePanel.gameObject.SetActive(false);
        if (nextButton != null) nextButton.gameObject.SetActive(false);
        if (askGroup != null) askGroup.SetActive(false);
        if (evalCardImg != null) evalCardImg.gameObject.SetActive(false);
        SetTimerVisible(false);
        if (focusGradient != null) focusGradient.transform.SetAsLastSibling();
        if (focusThoughtBubble != null) focusThoughtBubble.transform.SetAsLastSibling();
        personalityLabel.transform.SetAsLastSibling();
        nameLabel.transform.SetAsLastSibling();
        dialogueLabel.transform.SetAsLastSibling();
        // マップ・タイトル・リザルト・思い出（バックログ）の上には出さない
        bool showFocus = screen == "game" && (backlogPanel == null || !backlogPanel.activeSelf);
        if (focusGradient != null) focusGradient.gameObject.SetActive(showFocus);
        dialogueLabel.gameObject.SetActive(showFocus);
        // セリフ: 幅1152・32px基準・最大3行。行数に応じて下端から積む。
        // 質問中は下段をプレイヤーのセリフに譲り、彼女のセリフは上へ寄せる。
        bool askMode = phase == "ask";
        string dlg = string.IsNullOrEmpty(fullText) ? (dialogueLabel.text ?? "") : fullText;
        string wrapped;
        int fs, lines;
        float dlgW = phase == "ask" ? 620f : 1152f;
        FitWrapped(dlg, 32, 22, dlgW, 3, out wrapped, out fs, out lines);
        fullText = wrapped;
        float dlgH = lines * fs * 1.5f;
        float dlgY = askMode ? 388f : 720f - 24f - dlgH;
        if (phase == "player_spoke") dlgY = 720f - 24f - dlgH;
        dialogueLabel.resizeTextForBestFit = false;
        dialogueLabel.fontSize = fs;
        // 質問中は彼女のセリフを少し薄くし、プレイヤーの発言と混ざって見えないようにする
        dialogueLabel.color = askMode ? new Color(1f, 1f, 1f, 0.55f) : Color.white;
        dialogueLabel.alignment = TextAnchor.UpperLeft;
        dialogueLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
        dialogueLabel.verticalOverflow = VerticalWrapMode.Overflow;
        AddOutline(dialogueLabel, new Color(0.06f, 0.09f, 0.07f, 0.95f), 2f);
        SetRectForce(dialogueLabel.rectTransform, 64, dlgY, dlgW, dlgH);
        if (focusHerShadow != null)
        {
            // 単語入力中（質問中）は彼女のセリフに影を付けない
            bool showHer = showFocus && phase != "player_spoke" && phase != "ask";
            focusHerShadow.gameObject.SetActive(showHer);
            float herShadowH = Mathf.Min(dlgH + 72, 472 - (dlgY - 48));
            SetRectForce(focusHerShadow.rectTransform, 44, dlgY - 48, dlgW + 40, Mathf.Max(herShadowH, 40));
            focusHerShadow.transform.SetSiblingIndex(dialogueLabel.transform.GetSiblingIndex());
            nameLabel.transform.SetAsLastSibling();
            dialogueLabel.transform.SetAsLastSibling();
        }
        // 名前: セリフのすぐ上。空のとき（ナレーション）は出さない。
        // 集中モードでは種族表記を外し、名前だけにする（モックFの形）。
        int racePos = nameLabel.text.IndexOf(" (");
        if (racePos > 0) nameLabel.text = nameLabel.text.Substring(0, racePos);
        bool hasName = !string.IsNullOrEmpty(nameLabel.text);
        nameLabel.gameObject.SetActive(hasName && showFocus && phase != "player_spoke");
        if (phase == "player_spoke") dialogueLabel.gameObject.SetActive(false);
        if (hasName)
        {
            nameLabel.resizeTextForBestFit = false;
            nameLabel.fontSize = 24;
            nameLabel.color = new Color(0.75f, 0.94f, 0.75f);
            nameLabel.alignment = TextAnchor.UpperLeft;
            AddOutline(nameLabel, new Color(0.06f, 0.11f, 0.07f, 0.95f), 1.5f);
            SetRectForce(nameLabel.rectTransform, 64, dlgY - 40f, 800, 34);
        }
        // 心の声: personalityLabel の文字を雲形バブルの中に出す。
        bool hasThought = !string.IsNullOrEmpty(personalityLabel.text);
        if (focusThoughtBubble != null) focusThoughtBubble.gameObject.SetActive(hasThought && showFocus);
        personalityLabel.gameObject.SetActive(hasThought && showFocus);
        if (hasThought)
        {
            personalityLabel.resizeTextForBestFit = false;
            personalityLabel.fontSize = 21;
            personalityLabel.color = new Color(0.24f, 0.20f, 0.16f);
            personalityLabel.alignment = TextAnchor.MiddleCenter;
            personalityLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            personalityLabel.verticalOverflow = VerticalWrapMode.Overflow;
            SetRectForce(personalityLabel.rectTransform, 852, 80, 308, 92);
        }
        RefreshFocusAskUi(showFocus);
    }

    // セリフの後ろに敷く、薄い黒の影（枠の代わり）。
    private Image MkShadowPanel(string objName)
    {
        var go = FindOrNew(root, objName);
        var img = GetOrAdd<Image>(go);
        img.sprite = RoundedSprite();
        img.type = Image.Type.Sliced;
        img.color = new Color(0f, 0f, 0f, 0.26f);
        img.raycastTarget = false;
        go.SetActive(false);
        return img;
    }

    // ボタンのキャプションを全面に広げる（preserveLayout 時の配置省略対策）。
    private void ForceCaptionStretch(Button b)
    {
        var cap = b.GetComponentInChildren<Text>();
        if (cap == null) return;
        var rt = cap.rectTransform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = Vector2.zero;
        cap.alignment = TextAnchor.MiddleCenter;
    }

    // 質問中だけ浮かぶ言葉・プレイヤーのセリフ・発言ボタン・スクロールキーを出す。
    // 発言直後（player_spoke）はプレイヤーのセリフだけを残す。
    private void RefreshFocusAskUi(bool showFocus)
    {
        bool ask = showFocus && phase == "ask";
        bool spoke = showFocus && phase == "player_spoke";
        if (focusPlayerName != null) focusPlayerName.gameObject.SetActive(ask || spoke);
        if (focusPlayerLine != null)
        {
            focusPlayerLine.gameObject.SetActive(ask || spoke);
            if (ask || spoke)
            {
                focusPlayerLine.transform.SetAsLastSibling();
                if (focusPlayerName != null) focusPlayerName.transform.SetAsLastSibling();
            }
        }
        if (focusSpeakButton != null)
        {
            focusSpeakButton.gameObject.SetActive(ask);
        if (focusHintLabel != null) focusHintLabel.gameObject.SetActive(ask);
        if (focusPlayerShadow != null)
        {
            focusPlayerShadow.gameObject.SetActive(ask || phase == "player_spoke");
            SetRectForce(focusPlayerShadow.rectTransform, 44, 480, 1012, 216);
            if (focusPlayerName != null) focusPlayerName.transform.SetAsLastSibling();
            if (focusPlayerLine != null) focusPlayerLine.transform.SetAsLastSibling();
            if (focusHintLabel != null) focusHintLabel.transform.SetAsLastSibling();
        }
            if (ask) focusSpeakButton.transform.SetAsLastSibling();
        }
        for (int i = 0; i < focusWordButtons.Count; i++)
        {
            bool on = ask && i < focusWordTexts.Count && focusWordTexts[i] != "";
            focusWordButtons[i].gameObject.SetActive(on);
            if (on) focusWordButtons[i].transform.SetAsLastSibling();
        }
        RefreshFocusScrollKey(ask);
    }

    // 選択中の助詞の真上に、前後の候補を小さく出す（枠なし）。
    private void RefreshFocusScrollKey(bool ask)
    {
        int pi = focusScrollEnding ? FocusEndingIndex() : FocusParticleIndex();
        bool on = ask && pi >= 0;
        foreach (var t in new[] { focusScrollUp, focusScrollPrev, focusScrollCur, focusScrollNext, focusScrollDown })
            if (t != null) t.gameObject.SetActive(on);
        if (!on) return;
        string cur = J.GetStr(selected[pi], "text");
        var cands = focusScrollEnding ? FocusEndings : FocusParticles;
        int ci = Array.IndexOf(cands, cur);
        if (ci < 0) ci = focusScrollEnding ? 0 : 1;
        float cx = FocusParticleCenterX(pi);
        focusScrollPrev.text = ci > 0 ? FocusParticleLabel(cands[ci - 1]) : "";
        focusScrollCur.text = FocusParticleLabel(cur);
        focusScrollNext.text = ci < cands.Length - 1 ? FocusParticleLabel(cands[ci + 1]) : "";
        SetRectForce(focusScrollUp.rectTransform, cx - 20, 492, 40, 18);
        SetRectForce(focusScrollPrev.rectTransform, cx - 40, 510, 80, 24);
        SetRectForce(focusScrollCur.rectTransform, cx - 40, 534, 80, 30);
        SetRectForce(focusScrollNext.rectTransform, cx - 40, 564, 80, 24);
        SetRectForce(focusScrollDown.rectTransform, cx - 20, 588, 40, 12);
        foreach (var t in new[] { focusScrollUp, focusScrollPrev, focusScrollCur, focusScrollNext, focusScrollDown })
            t.transform.SetAsLastSibling();
    }

    private string FocusParticleLabel(string p)
    {
        return p == "" ? "（なし）" : p;
    }

    // selected の中で最後の助詞トークンの位置（スクロール対象）。なければ -1。
    private int FocusParticleIndex()
    {
        for (int i = selected.Count - 1; i >= 0; i--)
        {
            var tags = J.List(J.Get(selected[i], "tags"));
            foreach (var tg in tags) if (J.Str(tg) == "particle") return i;
            if (J.GetStr(selected[i], "category") == "particle") return i;
        }
        return -1;
    }

    // プレイヤーのセリフ行の中で助詞が占める中心X（設計座標）。
    private float FocusParticleCenterX(int pi)
    {
        float x = 64f + TextWidthPx("「", 31);
        for (int i = 0; i < selected.Count; i++)
        {
            string t = J.GetStr(selected[i], "text");
            float w = Mathf.Max(TextWidthPx(t, 31), i == pi ? 20f : 0f);
            if (i == pi) return x + w / 2f;
            x += TextWidthPx(t, 31);
        }
        return x;
    }

    // 最後の言葉を消す（助詞が付いていれば一緒に消す）。
    private void DeleteLastFocusWord()
    {
        if (selected.Count == 0) return;
        int last = selected.Count - 1;
        string cat = J.GetStr(selected[last], "category");
        var tags = J.List(J.Get(selected[last], "tags"));
        bool isParticle = cat == "connect";
        foreach (var tg in tags) if (J.Str(tg) == "particle") isParticle = true;
        selected.RemoveAt(last);
        // 内容語＋助詞の組で入れた場合は、助詞だけ消したら内容語も消す
        if (isParticle && selected.Count > 0)
        {
            string pc = J.GetStr(selected[selected.Count - 1], "category");
            if (pc == "target" || pc == "emotion") selected.RemoveAt(selected.Count - 1);
        }
        RefreshFocusPlayerLine();
        RefreshFocusAskUi(true);
    }

    // 自分の言葉の入力を確定する。知らない言葉は彼女が学習する。
    private void ConfirmFocusTypeBuffer()
    {
        string buf = focusTypeBuffer.Trim();
        focusTypeBuffer = "";
        if (buf.Length == 0) { RefreshFocusPlayerLine(); return; }
        string unmatched;
        var words = WordSegmenter.Segment(buf, J.GetList(dataWords, "words"), out unmatched);
        bool learnedNew = false;
        foreach (var w in words) selected.Add(w);
        if (!string.IsNullOrEmpty(unmatched))
        {
            string u = unmatched;
            var nw = new Dictionary<string, object>
            {
                { "text", u }, { "category", "target" }, { "tags", new List<object>() },
                { "learned", true }, { "sentiment", "none" },
            };
            bool exists = false;
            foreach (var lw in learnedWords) if (J.GetStr(lw, "text") == u) exists = true;
            if (!exists) { learnedWords.Add(nw); learnedNew = true; }
            selected.Add(nw);
        }
        if (learnedNew)
        {
            SaveAffection();
            personalityLabel.text = "（" + buf + "…？　新しい言葉、覚えた）";
            SetExpression("default");
            LayoutBubble();
        }
        RefreshFocusPlayerLine();
        RefreshFocusAskUi(true);
    }

    // プレイヤーのセリフ行を更新する。選択中の助詞だけ文字色を変える（枠なし）。
    private void RefreshFocusPlayerLine()
    {
        if (focusPlayerLine == null) return;
        int pi = focusScrollEnding ? FocusEndingIndex() : FocusParticleIndex();
        var sb = new System.Text.StringBuilder();
        sb.Append("「");
        for (int i = 0; i < selected.Count; i++)
        {
            string t = J.GetStr(selected[i], "text");
            if (i == pi)
            {
                if (t == "") sb.Append("<color=#FFD678><size=38>＿</size></color>");
                else sb.Append("<color=#FFD678><size=38>").Append(t).Append("</size></color>");
            }
            else sb.Append(t);
        }
        string composing = Input.compositionString ?? "";
        if (focusTypeBuffer.Length > 0 || composing.Length > 0)
            sb.Append("<color=#BEE1FF>").Append(focusTypeBuffer).Append(composing).Append("</color><color=#AAD2F5>|</color>");
        sb.Append("」");
        focusPlayerLine.text = sb.ToString();
    }

    // 下部グラデーション（枠の代わりに文字を読みやすくする薄い暗幕）
    private Texture2D MakeGradientTexture()
    {
        var tex = new Texture2D(1, 220);
        var cols = new Color[220];
        for (int j = 0; j < 220; j++)
        {
            // テクスチャは下原点。j=0 が画面下端で最も濃く、上へ向けて透明になる。
            float t = 1f - j / 219f;
            cols[j] = new Color(0.03f, 0.05f, 0.04f, 0.47f * Mathf.Pow(t, 1.6f));
        }
        tex.SetPixels(cols);
        tex.Apply();
        return tex;
    }

    // 心の声バブル（雲形＋頭へ向かう小さい丸）をコードで描く。
    // 画像ファイルを持たないため、試行ブランチの変更はこのファイルだけで完結する。
    private Texture2D MakeThoughtTexture()
    {
        int w = 460, h = 170;
        var tex = new Texture2D(w, h);
        var cols = new Color[w * h];
        // 雲本体（中心・半径はモックFの配置に合わせた画面座標→テクスチャ座標）
        float cx = 272f, cy = 84f, rx = 188f, ry = 68f;
        for (int j = 0; j < h; j++)
        {
            float sy = (h - 1 - j); // 画面座標（上原点）に直す
            for (int i = 0; i < w; i++)
            {
                float sx = i;
                bool inside = ThoughtInside(sx, sy, cx, cy, rx, ry, 1f);
                bool edge = !inside && ThoughtInside(sx, sy, cx, cy, rx, ry, 1.045f);
                if (inside) cols[j * w + i] = new Color(1f, 0.99f, 0.97f, 0.95f);
                else if (edge) cols[j * w + i] = new Color(0.27f, 0.24f, 0.20f, 1f);
                else cols[j * w + i] = new Color(0f, 0f, 0f, 0f);
            }
        }
        tex.SetPixels(cols);
        tex.Apply();
        return tex;
    }

    private bool ThoughtInside(float x, float y, float cx, float cy, float rx, float ry, float grow)
    {
        float dx = x - cx, dy = y - cy;
        float a = Mathf.Atan2(dy / ry, dx / rx);
        float wob = 1f + 0.07f * Mathf.Sin(a * 9f) + 0.04f * Mathf.Sin(a * 5f + 1.3f);
        float ex = dx / (rx * wob * grow), ey = dy / (ry * wob * grow);
        if (ex * ex + ey * ey <= 1f) return true;
        // しっぽの小さい丸（頭の方向＝左下）
        float t1x = x - 60f, t1y = y - 94f;
        if (t1x * t1x + t1y * t1y <= 13f * 13f * grow * grow) return true;
        float t2x = x - 28f, t2y = y - 70f;
        if (t2x * t2x + t2y * t2y <= 8f * 8f * grow * grow) return true;
        return false;
    }

    // v62: 下段の部品を設定値どおりの位置へ強制配置する。シーンに生成済みの
    // UI（旧レイアウトの配置）を使い回す場合でも、新レイアウトで表示される
    // ようにするため。ロック中の部品はシーン側の値を尊重して触らない。
    private void ApplyBandLayout()
    {
        if (ConversationFocus)
        {
            // 立ち絵: 左手前に大きく、少し斜め（時計回り4度）。モックFの配置。
            // 心理的距離: 警戒が高いほど遠く小さく、好感度・信頼が高いほど近く大きく。
            if (portraitBox != null)
            {
                string dcid = J.GetStr(currentChar, "id");
                float closeness = Mathf.Clamp01(
                    0.5f + (AffectionOf(dcid) + TrustOf(dcid)) / 220f - (GuardOf(dcid) - 45) / 160f);
                float scale = Mathf.Lerp(0.84f, 1.10f, closeness);
                portraitBox.anchorMin = new Vector2(0.5f, 1);
                portraitBox.anchorMax = new Vector2(0.5f, 1);
                portraitBox.pivot = new Vector2(0.5f, 1);
                portraitBox.anchoredPosition = new Vector2(Mathf.Lerp(-230f, -90f, closeness), -10f);
                portraitBox.sizeDelta = new Vector2(1110f * scale, 1480f * scale);
            }
            if (portraitImg != null)
                portraitImg.rectTransform.localEulerAngles = new Vector3(0f, 0f, -4f);
            LayoutBubble();
            return;
        }
        float bandTop = S.referenceHeight - S.bandHeight;
        // 立ち絵: 中央アンカーのまま、枠の高さを下段の裏まで伸ばして大きく見せる
        currentPart = UiPart.Portrait;
        if (portraitBox != null && !S.portraitLocked)
        {
            portraitBox.anchorMin = new Vector2(0.5f, 1);
            portraitBox.anchorMax = new Vector2(0.5f, 1);
            portraitBox.pivot = new Vector2(0.5f, 1);
            portraitBox.anchoredPosition = new Vector2(0, -S.portraitY);
            portraitBox.sizeDelta = new Vector2(S.portraitWidth, S.portraitHeight);
        }
        // タイマー帯（上段の下端）
        currentPart = UiPart.None;
        if (timerStripImg != null) SetRectForce(timerStripImg.rectTransform, 12, bandTop - 46, S.referenceWidth - 24, 42);
        if (timerLabel != null) SetRectForce(timerLabel.rectTransform, 24, bandTop - 40, 300, 30);
        if (timerBg != null) SetRectForce(timerBg.rectTransform, 340, bandTop - 31, timerBarW, 12);
        if (timerFillRt != null) SetRectForce(timerFillRt, 340, bandTop - 31, timerBarW, 12);
        // 場面A: 評価カード（セリフ欄は LayoutBubble が配置する）
        currentPart = UiPart.EvalCard;
        if (evalCardImg != null) SetRectForce(evalCardImg.rectTransform, S.evalCardX, S.evalCardY, S.evalCardWidth, S.evalCardHeight);
        if (resultLabel != null) SetRectForce(resultLabel.rectTransform, 104, 130, S.evalCardWidth - 120f, 150);
        // 場面B: 質問行
        currentPart = UiPart.Palette;
        if (questionPanelImg != null) SetRectForce(questionPanelImg.rectTransform, 16, bandTop, S.referenceWidth - 32, 44);
        if (questionLabel != null) SetRectForce(questionLabel.rectTransform, 32, bandTop + 6, S.referenceWidth - 64, 34);
        // 場面B: 単語パレット（左列）
        if (palettePanelImg != null) SetRectForce(palettePanelImg.rectTransform, S.paletteX, S.paletteY, S.paletteWidth, S.paletteHeight);
        if (searchField != null)
        {
            SetRectForce(searchField.GetComponent<RectTransform>(), S.paletteX + 16, S.paletteY + 8, S.searchFieldWidth, S.searchBarHeight);
            var st = searchField.textComponent;
            if (st != null) SetRectForce(st.rectTransform, 10, 0, S.searchFieldWidth - 16, S.searchBarHeight);
            var ph = searchField.placeholder as Text;
            if (ph != null) SetRectForce(ph.rectTransform, 10, 0, S.searchFieldWidth - 16, S.searchBarHeight);
        }
        if (searchConvertButton != null) SetRectForce(searchConvertButton.GetComponent<RectTransform>(), S.paletteX + 16 + S.searchFieldWidth + 8, S.paletteY + 8, S.searchButtonWidth, S.searchBarHeight);
        if (searchFreeButton != null) SetRectForce(searchFreeButton.GetComponent<RectTransform>(), S.paletteX + 16 + S.searchFieldWidth + 8 + S.searchButtonWidth + 8, S.paletteY + 8, S.searchButtonWidth, S.searchBarHeight);
        if (tabsArea != null) SetRectForce(tabsArea, S.paletteX + 16, S.tabAreaY, S.tabAreaWidth, S.tabAreaHeight);
        if (paletteArea != null) SetRectForce(paletteArea, S.paletteX + 16, S.paletteGridY, S.paletteGridWidth, S.paletteGridHeight);
        if (hintLabel != null) SetRectForce(hintLabel.rectTransform, S.paletteX + 16, S.paletteY + 212, 520, 28);
        if (pagePrevButton != null) SetRectForce(pagePrevButton.GetComponent<RectTransform>(), S.paletteX + 604, S.paletteY + 212, 36, 24);
        if (palettePageLabel != null) SetRectForce(palettePageLabel.rectTransform, S.paletteX + 644, S.paletteY + 212, 56, 28);
        if (pageNextButton != null) SetRectForce(pageNextButton.GetComponent<RectTransform>(), S.paletteX + 704, S.paletteY + 212, 36, 24);
        // 場面B: 発言パネル（右列）
        currentPart = UiPart.AskPanel;
        if (sayPanelImg != null) SetRectForce(sayPanelImg.rectTransform, S.askPanelX, S.askPanelY, S.askPanelWidth, S.askPanelHeight);
        if (chipsBgImg != null) SetRectForce(chipsBgImg.rectTransform, S.askPanelX + 16, S.askPanelY + 8, S.chipsAreaWidth + 8f, S.chipsAreaHeight + 8f);
        if (chipsGroup != null) SetRectForce(chipsGroup, S.askPanelX + 20, S.askPanelY + 12, S.chipsAreaWidth, S.chipsAreaHeight);
        if (chipButtons != null)
        {
            float[] bx = { 20, 64, 108, 176, 298 };
            float[] bw = { 40, 40, 64, 118, 146 };
            for (int i = 0; i < chipButtons.Length && i < bx.Length; i++)
                if (chipButtons[i] != null) SetRectForce(chipButtons[i].GetComponent<RectTransform>(), S.askPanelX + bx[i], S.askPanelY + 88, bw[i], 30);
        }
        if (sentenceBgImg != null) SetRectForce(sentenceBgImg.rectTransform, S.askPanelX + 16, S.askPanelY + 126, S.chipsAreaWidth + 8f, 64);
        if (sentenceLabel != null) SetRectForce(sentenceLabel.rectTransform, S.askPanelX + 20, S.askPanelY + 130, S.chipsAreaWidth, 56);
        if (speakButton != null) SetRectForce(speakButton.GetComponent<RectTransform>(), S.askPanelX + 20, S.askPanelY + 198, S.speakButtonWidth, S.speakButtonHeight);
        currentPart = UiPart.None;
        LayoutBubble();
    }

    private void BuildBacklog()
    {
        var panel = MkPanelStretch(root, new Color(0.03f, 0.03f, 0.08f, 0.96f), "BacklogPanel");
        backlogPanel = panel.gameObject;
        var pt = panel.transform;
        MkLabel(pt, "バックログ", 22, new Color(1f, 0.95f, 0.8f), 20, 14, 400, 30, TextAnchor.UpperLeft, "BacklogTitleLabel");
        var scrollGo = FindOrNew(pt, "Scroll");
        SetRectStretch(scrollGo.GetComponent<RectTransform>(), 16, 52, 16, 72);
        var scroll = GetOrAdd<ScrollRect>(scrollGo);
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        var viewport = FindOrNew(scrollGo.transform, "Viewport");
        var vrt = viewport.GetComponent<RectTransform>();
        if (!preserveLayout)
        {
            vrt.anchorMin = Vector2.zero;
            vrt.anchorMax = Vector2.one;
            vrt.offsetMin = Vector2.zero;
            vrt.offsetMax = Vector2.zero;
        }
        var vimg = GetOrAdd<Image>(viewport);
        if (!preserveLayout) vimg.color = new Color(1, 1, 1, 0.02f);
        GetOrAdd<RectMask2D>(viewport);
        var content = FindOrNew(viewport.transform, "Content");
        backlogContent = content.GetComponent<RectTransform>();
        if (!preserveLayout)
        {
            backlogContent.anchorMin = new Vector2(0, 1);
            backlogContent.anchorMax = new Vector2(1, 1);
            backlogContent.pivot = new Vector2(0.5f, 1);
            backlogContent.anchoredPosition = Vector2.zero;
            backlogContent.sizeDelta = new Vector2(0, 0);
        }
        var vlg = GetOrAdd<VerticalLayoutGroup>(content);
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;
        vlg.spacing = 4;
        var fitter = GetOrAdd<ContentSizeFitter>(content);
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.viewport = vrt;
        scroll.content = backlogContent;
        AttachHoverPop(MkButtonA(pt, "閉じる", 15, 16, 664, 120, 40, ToggleBacklog, 0, 0, "BacklogCloseButton"), 1.045f, 1.025f);
        backlogPanel.SetActive(false);
    }

    private void ToggleBacklog()
    {
        backlogPanel.SetActive(!backlogPanel.activeSelf);
        if (ConversationFocus) LayoutBubble(); // 思い出の上では集中モードの文字を隠す
    }

    private void LogLine(string speaker, string text)
    {
        backlog.Add(new string[] { speaker, text });
        string shown = (speaker != "" ? speaker + ": " : "") + text;
        var l = MkLabel(backlogContent, shown, 16, new Color(0.9f, 0.92f, 1f), 0, 0, 1220, 26);
        var fitter = l.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var le = l.gameObject.AddComponent<LayoutElement>();
        le.minHeight = 24;
        while (backlogContent.childCount > 200)
            Destroy(backlogContent.GetChild(0).gameObject);
    }

    // ---------- タイトル / マップ ----------
    private void SetCover(RawImage img, Texture2D tex)
    {
        img.texture = tex;
        if (tex == null) return;
        float scale = Mathf.Max(1280f / tex.width, 720f / tex.height);
        var rt = img.rectTransform;
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(tex.width * scale, tex.height * scale);
    }

    private void BuildResultScreen()
    {
        // リザルト画面は v31 で追加した新規画面。シーン生成済みUIにまだ含まれていないため、
        // この画面だけはレイアウトをコードで確定させる（preserveLayout を一時的に外す）。
        // ユーザーが「UIをシーンに生成」を再実行すれば、この画面もヒエラルキーに載る。
        bool saved = preserveLayout;
        preserveLayout = false;
        var panel = MkPanelStretch(root, new Color(0.05f, 0.08f, 0.16f, 1f), "ResultPanel");
        resultScreen = panel.gameObject;
        var pt = panel.transform;
        var card = MkPanel(pt, new Color(0.10f, 0.12f, 0.20f, 0.97f), 340, 100, 600, 520, "ResultCard");
        resultTitleLabel = MkLabel(card.transform, "", 28, new Color(1f, 0.97f, 0.9f), 40, 28, 520, 44, TextAnchor.MiddleCenter, "ResultTitleLabel");
        resultBodyLabel = MkLabel(card.transform, "", 17, new Color(0.95f, 0.96f, 1f), 40, 92, 520, 330, TextAnchor.UpperLeft, "ResultBodyLabel");
        AttachHoverPop(MkButton(card.transform, "🗺 マップに戻る", 18, 60, 444, 200, 48, () => { resultScreen.SetActive(false); ShowMap(); }, "ResultToMapButton"), 1.06f, 1.03f, 0.2f);
        AttachHoverPop(MkButton(card.transform, "🔁 もう一周する", 18, 340, 444, 200, 48, () => { resultScreen.SetActive(false); EnterStage(J.GetStr(currentStage, "id")); }, "ResultRetryButton"), 1.06f, 1.03f, 0.2f);
        resultScreen.SetActive(false);
        preserveLayout = saved;
    }

    // v38: 知らない言葉の意味を教えるパネル。リザルト画面と同じく、
    // シーン生成済みUIに含まれていないためレイアウトはコードで確定させる
    private void BuildTeachPanel()
    {
        bool saved = preserveLayout;
        preserveLayout = false;
        var panel = MkPanelStretch(root, new Color(0.05f, 0.08f, 0.16f, 0.92f), "TeachPanel");
        teachScreen = panel.gameObject;
        var pt = panel.transform;
        var card = MkPanel(pt, new Color(0.10f, 0.12f, 0.20f, 0.97f), 330, 130, 620, 460, "TeachCard");
        var ct = card.transform;
        teachTitleLabel = MkLabel(ct, "", 24, new Color(1f, 0.97f, 0.9f), 36, 26, 548, 40, TextAnchor.MiddleCenter, "TeachTitleLabel");
        teachBodyLabel = MkLabel(ct, "", 16, new Color(0.95f, 0.96f, 1f), 36, 78, 548, 56, TextAnchor.UpperCenter, "TeachBodyLabel");
        var catGo = FindOrNew(ct, "TeachCatGroup");
        SetRectStretch(catGo.GetComponent<RectTransform>(), 0, 0, 0, 0);
        teachCatGroup = catGo;
        var cg = catGo.transform;
        AttachHoverPop(MkButton(cg, "もの・こと", 18, 36, 150, 264, 64, () => TeachPickCategory("target"), "TeachCatTarget"), 1.04f, 1.02f);
        AttachHoverPop(MkButton(cg, "気持ち・様子", 18, 320, 150, 264, 64, () => TeachPickCategory("emotion"), "TeachCatEmotion"), 1.04f, 1.02f);
        AttachHoverPop(MkButton(cg, "すること", 18, 36, 226, 264, 64, () => TeachPickCategory("action"), "TeachCatAction"), 1.04f, 1.02f);
        AttachHoverPop(MkButton(cg, "つなぎ言葉・その他", 18, 320, 226, 264, 64, () => TeachPickCategory("connect"), "TeachCatConnect"), 1.04f, 1.02f);
        var sentGo = FindOrNew(ct, "TeachSentGroup");
        SetRectStretch(sentGo.GetComponent<RectTransform>(), 0, 0, 0, 0);
        teachSentGroup = sentGo;
        var sg = sentGo.transform;
        AttachHoverPop(MkButton(sg, "良い・好きな感じ", 18, 36, 150, 548, 56, () => TeachPickSentiment("positive"), "TeachSentPositive"), 1.04f, 1.02f);
        AttachHoverPop(MkButton(sg, "普通・どちらでもない", 18, 36, 218, 548, 56, () => TeachPickSentiment("none"), "TeachSentNone"), 1.04f, 1.02f);
        AttachHoverPop(MkButton(sg, "悪い・嫌いな感じ", 18, 36, 286, 548, 56, () => TeachPickSentiment("negative"), "TeachSentNegative"), 1.04f, 1.02f);
        AttachHoverPop(MkButton(ct, "やめておく", 16, 36, 386, 180, 48, () => FinishTeach(false), "TeachSkipButton"), 1.045f, 1.025f);
        teachScreen.SetActive(false);
        preserveLayout = saved;
    }

    private void ShowTeachPanel()
    {
        teachWord = pendingTeachWord;
        teachCategory = "";
        teachTitleLabel.text = "『" + teachWord + "』って、どういう意味？";
        teachBodyLabel.text = J.GetStr(currentChar, "name") + "は、その言葉を知らないみたい。意味を教えてあげよう。";
        teachCatGroup.SetActive(true);
        teachSentGroup.SetActive(false);
        teachScreen.SetActive(true);
    }

    private void TeachPickCategory(string cat)
    {
        teachCategory = cat;
        teachBodyLabel.text = "『" + teachWord + "』は、どんな感じの言葉？";
        teachCatGroup.SetActive(false);
        teachSentGroup.SetActive(true);
    }

    private void TeachPickSentiment(string sent)
    {
        var tags = new List<object>();
        if (sent == "positive") { tags.Add("positive"); tags.Add("like"); }
        else if (sent == "negative") { tags.Add("negative"); tags.Add("dislike"); }
        var nw = new Dictionary<string, object>();
        nw["text"] = teachWord;
        nw["category"] = teachCategory == "" ? "target" : teachCategory;
        nw["tags"] = tags;
        nw["learned"] = true;
        var wlist = J.GetList(dataWords, "words");
        wlist.Add(nw);
        dataWords["words"] = wlist;
        learnedWords.Add(nw);
        wordsByText[teachWord] = nw;
        SaveAffection();
        FinishTeach(true);
    }

    // 教え終わったら（または やめておく を選んだら）物語を次へ進める
    private void FinishTeach(bool learned)
    {
        if (learned) LogLine("システム", "『" + teachWord + "』を覚えてもらった");
        teachScreen.SetActive(false);
        pendingTeachWord = "";
        teachWord = "";
        storyPos++;
        ShowBeat();
    }

    private void BuildTitleScreen()
    {
        // v64: タイトル画面を、5人が並んだ提供画像（assets/title_bg.png、
        // タイトル文字と「ゲームスタート」ボタンが描かれた絵）に差し替えた。
        // Title シーン（TitleScreen.cs）と同じ絵・同じボタン位置を使うため、
        // どちらの経路で来ても同じタイトル画面になる。アニメーションは今後追加予定。
        // 旧タイトルの文字・ボタン（シーンに生成済みのもの）は非表示にする。
        var panel = MkPanelStretch(root, new Color(0.05f, 0.08f, 0.16f, 1f), "TitlePanel");
        titleScreen = panel.gameObject;
        var pt = panel.transform;
        var bgGo = FindOrNew(pt, "TitleBg");
        var bg = GetOrAdd<RawImage>(bgGo);
        bg.raycastTarget = false;
        var titleTex = LoadTex("res://assets/title_bg.png");
        if (titleTex != null)
        {
            // シーン再利用時に旧タイトルの暗い色（0.55）が残るため、白へ戻す
            bg.color = Color.white;
            SetCover(bg, titleTex);
            HideTitlePart(pt, "TitleDim");
            HideTitlePart(pt, "TitleMainLabel");
            HideTitlePart(pt, "TitleSubLabel");
            HideTitlePart(pt, "TitleQuitButton");
        }
        else
        {
            // 素材が無い場合は旧タイトル表示のままにする（真っ黒にしない）
            if (!preserveLayout) bg.color = new Color(0.55f, 0.55f, 0.6f, 1f);
            SetCover(bg, LoadTex("res://assets/world_map_top.png"));
            var dim = MkRectStretch(pt, new Color(0.03f, 0.04f, 0.1f, 0.45f), "TitleDim");
            dim.raycastTarget = false;
            MkLabelWide(pt, "ことばを紡ぐ恋愛シミュレーション", 52, new Color(1f, 0.97f, 0.9f), 218, 72, TextAnchor.MiddleCenter, "TitleMainLabel");
            MkLabelWide(pt, "〜 プロトタイプ2 〜　5つの地域で、ことばを組み合わせて物語を紡ごう", 20, new Color(0.9f, 0.93f, 1f), 300, 30, TextAnchor.MiddleCenter, "TitleSubLabel");
            AttachHoverPop(MkButton(pt, "おわる", 16, 560, 436, 160, 40, () => Application.Quit(), "TitleQuitButton"), 1.045f, 1.025f);
        }

        // 描かれた「ゲームスタート」に重ねる透明ボタン。
        // 位置は TitleScreen.cs の実測割合（横745〜1305/2048、縦1018〜1112/1152）を
        // 設計座標1280x720へ換算したもの。シーンの旧配置に左右されないよう直接確定する。
        var startBtn = MkButton(pt, titleTex != null ? "" : "▶ ゲームスタート", 26, 465.6f, 636.3f, 350f, 58.8f, ShowMap, "TitleStartButton");
        if (titleTex != null)
        {
            var srt = startBtn.GetComponent<RectTransform>();
            srt.anchorMin = new Vector2(0f, 1f);
            srt.anchorMax = new Vector2(0f, 1f);
            srt.pivot = new Vector2(0f, 1f);
            srt.anchoredPosition = new Vector2(465.6f, -636.3f);
            srt.sizeDelta = new Vector2(350f, 58.8f);
            var simg = startBtn.GetComponent<Image>();
            if (simg != null)
            {
                simg.sprite = null;
                simg.color = new Color(1f, 1f, 1f, 0f);
                simg.raycastTarget = true;
            }
            var scap = startBtn.GetComponentInChildren<Text>();
            if (scap != null) scap.text = "";
            startBtn.transition = Selectable.Transition.None;
            AddTitleStartHoverFrame(startBtn);
        }
        else if (!preserveLayout)
        {
            var srt = startBtn.GetComponent<RectTransform>();
            srt.anchorMin = new Vector2(0.5f, 1);
            srt.anchorMax = new Vector2(0.5f, 1);
            srt.pivot = new Vector2(0.5f, 1);
            srt.anchoredPosition = new Vector2(0, -356);
            srt.sizeDelta = new Vector2(320f, 64f);
        }

        // v27: 版数ラベルは、シーン再利用時に MkLabel がテキストを設定しないため、
        // シーン生成時（v22）の「Prototype 2 v22 (Unity版)」のまま残ってしまう。
        // 戻り値の Text に直接テキストを入れて、実行中の版数を必ず表示する。
        // これで、タイトル画面右下の版数を見れば、どの版のコードで動いているか分かる。
        var versionLabel = MkLabelA(pt, "Prototype 2 v71 (Unity版)", 13, new Color(1, 1, 1, 0.6f), 1080, 688, 184, 20, 1, 0, TextAnchor.UpperRight, "VersionLabel");
        versionLabel.text = "Prototype 2 v71 (Unity版)";
        versionLabel.fontSize = 13;
    }

    // v67: ボタンのホバー拡大アニメーション（重要度で強さを変える）。
    // 強い版（タイトルスタート等の主ボタン）: peak 1.10 / settle 1.05
    // 弱い版（マップ上部の補助ボタン等）: peak 1.045 / settle 1.025
    // 一度少し行き過ぎてから落ち着く「ぎゅんっ」という動き。
    private System.Collections.IEnumerator AnimateHoverPop(RectTransform target,
        float peak, float settle, float duration, bool on)
    {
        float start = target.localScale.x;
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / duration);
            float scale;
            if (on)
            {
                if (u < 0.55f)
                {
                    float k = u / 0.55f;
                    k = 1f - (1f - k) * (1f - k);
                    scale = Mathf.Lerp(start, peak, k);
                }
                else
                {
                    float k = (u - 0.55f) / 0.45f;
                    k = k * k * (3f - 2f * k);
                    scale = Mathf.Lerp(peak, settle, k);
                }
            }
            else
            {
                float k = 1f - (1f - u) * (1f - u);
                scale = Mathf.Lerp(start, 1f, k);
            }
            target.localScale = new Vector3(scale, scale, 1f);
            yield return null;
        }
        float finalScale = on ? settle : 1f;
        target.localScale = new Vector3(finalScale, finalScale, 1f);
    }

    private void AddHoverPop(GameObject go, RectTransform target,
        float peak, float settle, float duration,
        System.Action onEnter = null, System.Action onExit = null)
    {
        var trigger = GetOrAdd<EventTrigger>(go);
        trigger.triggers.Clear();
        Coroutine anim = null;
        var enter = new EventTrigger.Entry();
        enter.eventID = EventTriggerType.PointerEnter;
        enter.callback.AddListener(delegate
        {
            if (onEnter != null) onEnter();
            if (anim != null) StopCoroutine(anim);
            anim = StartCoroutine(AnimateHoverPop(target, peak, settle, duration, true));
        });
        trigger.triggers.Add(enter);
        var exit = new EventTrigger.Entry();
        exit.eventID = EventTriggerType.PointerExit;
        exit.callback.AddListener(delegate
        {
            if (anim != null) StopCoroutine(anim);
            anim = StartCoroutine(AnimateHoverPop(target, peak, settle, duration, false));
            if (onExit != null) onExit();
        });
        trigger.triggers.Add(exit);
    }

    // v69: ボタンに重要度別のホバー拡大を付ける。
    // pivot が隅のボタンでも中心から膨らむよう、ホバー開始時に中心へ補正する
    // （LayoutBubble 等が配置し直しても、次のホバーで再補正される）。
    private void AttachHoverPop(Button btn, float peak, float settle, float duration = 0.18f)
    {
        if (btn == null) return;
        var rt = btn.GetComponent<RectTransform>();
        AddHoverPop(btn.gameObject, rt, peak, settle, duration, delegate
        {
            float scale = rt.localScale.x;
            Vector2 center = rt.anchoredPosition
                + new Vector2((0.5f - rt.pivot.x) * rt.sizeDelta.x,
                              (0.5f - rt.pivot.y) * rt.sizeDelta.y) * scale;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = center;
            rt.transform.SetAsLastSibling();
        });
    }

    // v64: シーンに生成済みの旧タイトル部品があれば非表示にする
    private void HideTitlePart(Transform parent, string objName)
    {
        var found = FindNamed(parent, objName);
        if (found != null) found.gameObject.SetActive(false);
    }

    // v64: 透明なスタートボタンに、マウスを乗せたときだけ光る枠を表示する
    // （TitleScreen.cs のホバー枠と同じ見た目）
    private void AddTitleStartHoverFrame(Button startBtn)
    {
        var frameGo = FindOrNew(startBtn.transform, "TitleStartHoverFrame");
        var frameRect = GetOrAdd<RectTransform>(frameGo);
        frameRect.anchorMin = Vector2.zero;
        frameRect.anchorMax = Vector2.one;
        frameRect.pivot = new Vector2(0.5f, 0.5f);
        frameRect.offsetMin = new Vector2(-6f, -6f);
        frameRect.offsetMax = new Vector2(6f, 6f);
        frameRect.localScale = Vector3.one;
        // 枠の内側をほんのり光らせて、ボタン自体が膨らむ感じにする
        var fillGo = FindOrNew(frameGo.transform, "EdgeFill");
        var fillImg = GetOrAdd<Image>(fillGo);
        fillImg.sprite = null;
        fillImg.color = new Color(1f, 0.85f, 0.45f, 0.13f);
        fillImg.raycastTarget = false;
        var fillRect = fillGo.GetComponent<RectTransform>();
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.offsetMin = Vector2.zero;
        fillRect.offsetMax = Vector2.zero;
        fillGo.transform.SetAsFirstSibling();
        // v68: 描かれたボタン自体の切り抜き素材を重ね、枠と一緒に拡大する。
        // 素材が無い場合は枠だけの拡大に戻る。
        var btnSprite = Resources.Load<Sprite>("assets/title_start_button");
        if (btnSprite != null)
        {
            var overlayGo = FindOrNew(frameGo.transform, "TitleStartButtonOverlay");
            var overlayImg = GetOrAdd<Image>(overlayGo);
            overlayImg.sprite = btnSprite;
            overlayImg.type = Image.Type.Simple;
            overlayImg.preserveAspect = false;
            overlayImg.color = Color.white;
            overlayImg.raycastTarget = false;
            var overlayRect = overlayGo.GetComponent<RectTransform>();
            overlayRect.anchorMin = Vector2.zero;
            overlayRect.anchorMax = Vector2.one;
            overlayRect.offsetMin = Vector2.zero;
            overlayRect.offsetMax = Vector2.zero;
            overlayGo.transform.SetSiblingIndex(1);
        }
        var frameColor = new Color(1f, 0.85f, 0.45f, 0.9f);
        AddTitleFrameEdge(frameRect, "EdgeTop", new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, -4f), Vector2.zero, frameColor);
        AddTitleFrameEdge(frameRect, "EdgeBottom", Vector2.zero, new Vector2(1f, 0f),
            Vector2.zero, new Vector2(0f, 4f), frameColor);
        AddTitleFrameEdge(frameRect, "EdgeLeft", Vector2.zero, new Vector2(0f, 1f),
            Vector2.zero, new Vector2(4f, 0f), frameColor);
        AddTitleFrameEdge(frameRect, "EdgeRight", new Vector2(1f, 0f), Vector2.one,
            new Vector2(-4f, 0f), Vector2.zero, frameColor);
        frameGo.SetActive(false);

        // 主ボタンなので強めの「ぎゅんっ」（透明ボタンのため枠と光を拡大する）
        AddHoverPop(startBtn.gameObject, frameRect, 1.10f, 1.05f, 0.22f,
            delegate { frameGo.SetActive(true); },
            delegate { frameGo.SetActive(false); });
    }

    private void AddTitleFrameEdge(RectTransform parent, string objName, Vector2 anchorMin, Vector2 anchorMax,
        Vector2 offsetMin, Vector2 offsetMax, Color color)
    {
        var edgeGo = FindOrNew(parent, objName);
        var image = GetOrAdd<Image>(edgeGo);
        image.sprite = null;
        image.color = color;
        image.raycastTarget = false;
        var rect = edgeGo.GetComponent<RectTransform>();
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }

    private string StageDesc(Dictionary<string, object> s, Dictionary<string, object> ch)
    {
        string desc = J.GetStr(s, "name") + "：" + J.GetStr(s, "description") + "\nクリックすると、この場所へ移動します。";
        string cid = J.GetStr(ch, "id");
        var phases = J.GetList(J.GetDict(stories, cid), "phases");
        if (phases.Count > 0)
        {
            if (RouteDoneOf(cid) != "") desc += "\nルート完了（もう一周できます）";
            else
            {
                var ph = PhaseById(phases, RoutePhaseOf(cid));
                if (ph.Count == 0) ph = J.Dict(phases[0]);
                desc += "\n進行中： " + J.GetStr(ph, "title");
            }
        }
        return desc;
    }

    private Dictionary<string, object> CharForStage(string stageId)
    {
        foreach (var c in characters)
            if (J.GetStr(c, "stage_id") == stageId) return c;
        return new Dictionary<string, object>();
    }

    private Vector2 RegionCenter(string stageId)
    {
        float[] bp;
        if (!ZonePos.TryGetValue(stageId, out bp)) bp = new float[] { 0f, 0f };
        float hCov = MapOrtho * 1280f / 720f;
        return new Vector2((0.5f + bp[0] / hCov) * 1280f, (0.5f - bp[1] / MapOrtho) * 720f);
    }

    // v65: 新しいワールドマップ絵（world_map_fantasy.jpg）の地域位置に合わせた
    // 名前プレートの中心（1280x720 設計座標）。未知のステージは従来の計算位置を使う。
    private Vector2 MapPlateCenter(string stageId)
    {
        switch (stageId)
        {
            case "forest": return new Vector2(300f, 205f);
            case "mine": return new Vector2(965f, 220f);
            case "mystic_forest": return new Vector2(250f, 510f);
            case "savanna": return new Vector2(640f, 560f);
            case "city": return new Vector2(1015f, 505f);
            default: return RegionCenter(stageId);
        }
    }

    // 背景マップは画面中央基準で敷かれるため、プレートと当たり判定も中央基準にする。
    // 画面比率が16:9からずれても、絵の地域とプレートの位置関係が保たれる。
    private void SetRectCenter(RectTransform rt, Vector2 center, float w, float h)
    {
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(center.x - 640f, 360f - center.y);
        rt.sizeDelta = new Vector2(w, h);
    }

    // シーン生成済みの部品を再利用する場合、MkLabel / MkPanel は文字・色・位置を
    // 上書きしない。マップ画面は新しい見た目を確実に出すため、ここで明示的に整える。
    private void StyleMapLabel(Text t, string text, int size, Color color,
        float x, float y, float w, float h, TextAnchor anchor)
    {
        t.text = text;
        t.font = jpFont;
        t.fontSize = size;
        t.color = color;
        t.alignment = anchor;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        SetRect(t.rectTransform, x, y, w, h);
    }

    private void StyleMapPanel(Image img, Color color, float x, float y, float w, float h, Sprite sprite)
    {
        img.sprite = sprite;
        img.type = Image.Type.Sliced;
        img.color = color;
        img.raycastTarget = false;
        SetRect(img.rectTransform, x, y, w, h);
    }

    private Image AddMapFrameEdge(Transform parent, string objName,
        float x, float y, float w, float h, Color color)
    {
        var go = FindOrNew(parent, objName);
        var img = GetOrAdd<Image>(go);
        img.sprite = null;
        img.color = color;
        img.raycastTarget = false;
        SetRect(img.rectTransform, x, y, w, h);
        return img;
    }

    private void SetMapZoneHighlight(Image glow, Image plate, List<Image> edges, Color accent, Color plateBase, bool on)
    {
        glow.color = new Color(accent.r, accent.g, accent.b, on ? 0.42f : 0.16f);
        plate.color = new Color(plateBase.r, plateBase.g, plateBase.b, on ? 0.78f : 0.67f);
        Color edge = Color.Lerp(accent, Color.white, on ? 0.35f : 0.15f);
        edge.a = on ? 1f : 0.85f;
        foreach (var e in edges) e.color = edge;
    }

    // v66: ホバーでプレートが「ぎゅんっ」と大きくなるアニメーション。
    // 一度少し行き過ぎて（1.14倍）から 1.08倍に落ち着く。外すと元の大きさへ戻る。
    private System.Collections.IEnumerator AnimateMapZoneScale(Image glow, Image plate, bool on)
    {
        float start = plate.rectTransform.localScale.x;
        float duration = on ? 0.22f : 0.18f;
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(t / duration);
            float scale;
            if (on)
            {
                // 前半で一気に膨らみ、後半で少し戻って落ち着く
                float peak = 1.14f, settle = 1.08f;
                if (u < 0.55f)
                {
                    float k = u / 0.55f;
                    k = 1f - (1f - k) * (1f - k); // easeOut
                    scale = Mathf.Lerp(start, peak, k);
                }
                else
                {
                    float k = (u - 0.55f) / 0.45f;
                    k = k * k * (3f - 2f * k); // smoothstep
                    scale = Mathf.Lerp(peak, settle, k);
                }
            }
            else
            {
                float k = 1f - (1f - u) * (1f - u); // easeOut
                scale = Mathf.Lerp(start, 1f, k);
            }
            plate.rectTransform.localScale = new Vector3(scale, scale, 1f);
            float glowScale = 1f + (scale - 1f) * 1.15f;
            glow.rectTransform.localScale = new Vector3(glowScale, glowScale, 1f);
            yield return null;
        }
        float finalScale = on ? 1.08f : 1f;
        plate.rectTransform.localScale = new Vector3(finalScale, finalScale, 1f);
        float finalGlow = 1f + (finalScale - 1f) * 1.15f;
        glow.rectTransform.localScale = new Vector3(finalGlow, finalGlow, 1f);
    }

    private void AddMapZoneHover(GameObject go, Image glow, Image plate, List<Image> edges,
        Color accent, Color plateBase, Dictionary<string, object> stage, Dictionary<string, object> ch)
    {
        var trigger = GetOrAdd<EventTrigger>(go);
        trigger.triggers.Clear();
        Coroutine scaleAnim = null;
        var enter = new EventTrigger.Entry();
        enter.eventID = EventTriggerType.PointerEnter;
        enter.callback.AddListener(delegate
        {
            if (mapInfoLabel != null) mapInfoLabel.text = StageDesc(stage, ch);
            SetMapZoneHighlight(glow, plate, edges, accent, plateBase, true);
            glow.transform.SetAsLastSibling();
            plate.transform.SetAsLastSibling();
            if (scaleAnim != null) StopCoroutine(scaleAnim);
            scaleAnim = StartCoroutine(AnimateMapZoneScale(glow, plate, true));
        });
        trigger.triggers.Add(enter);
        var exit = new EventTrigger.Entry();
        exit.eventID = EventTriggerType.PointerExit;
        exit.callback.AddListener(delegate
        {
            SetMapZoneHighlight(glow, plate, edges, accent, plateBase, false);
            if (scaleAnim != null) StopCoroutine(scaleAnim);
            scaleAnim = StartCoroutine(AnimateMapZoneScale(glow, plate, false));
        });
        trigger.triggers.Add(exit);
    }

    // 小さい装飾部品（円・ダイヤ・花びら等）をプレート内座標で置く。
    private Image AddMapDecor(Transform parent, string objName, float cx, float cy,
        float w, float h, Color color, float rotation = 0f, bool rounded = true)
    {
        var go = FindOrNew(parent, objName);
        go.SetActive(true);
        var img = GetOrAdd<Image>(go);
        img.sprite = rounded ? CircleSprite() : null;
        img.type = Image.Type.Simple;
        img.color = color;
        img.raycastTarget = false;
        SetRect(img.rectTransform, cx - w / 2f, cy - h / 2f, w, h);
        img.rectTransform.localRotation = Quaternion.Euler(0f, 0f, rotation);
        return img;
    }

    // 立ち絵の中で顔まわりが占める範囲（UV座標、下原点）。
    private Rect MapFaceUv(string sid)
    {
        switch (sid)
        {
            case "mine": return new Rect(0.22f, 0.70f, 0.56f, 0.28f);
            case "mystic_forest": return new Rect(0.28f, 0.74f, 0.44f, 0.22f);
            case "savanna": return new Rect(0.20f, 0.70f, 0.60f, 0.30f);
            default: return new Rect(0.20f, 0.70f, 0.60f, 0.28f);
        }
    }

    // 地域モチーフのアイコン（顔素材が無い場合のフォールバック）。
    private void AddMapIcon(Transform plate, string sid, float cx, float cy, Color accent, Color accentDark)
    {
        Color white = new Color(1f, 1f, 1f, 0.92f);
        switch (sid)
        {
            case "forest": // 葉
                AddMapDecor(plate, "ZoneIconLeaf_" + sid, cx, cy, 30, 16, accent, 35f);
                AddMapDecor(plate, "ZoneIconLeafStem_" + sid, cx, cy, 26, 2, white, 35f, false);
                break;
            case "mine": // 宝石
                AddMapDecor(plate, "ZoneIconGem_" + sid, cx, cy, 22, 30, accent, 0f, false);
                AddMapDecor(plate, "ZoneIconGemLine_" + sid, cx, cy - 4, 22, 2, white, 0f, false);
                break;
            case "mystic_forest": // キノコ
                AddMapDecor(plate, "ZoneIconCap_" + sid, cx, cy - 6, 32, 18, accent);
                AddMapDecor(plate, "ZoneIconStem_" + sid, cx, cy + 8, 10, 14, new Color(1f, 0.98f, 0.95f, 1f), 0f, false);
                AddMapDecor(plate, "ZoneIconDot1_" + sid, cx - 8, cy - 9, 5, 5, white);
                AddMapDecor(plate, "ZoneIconDot2_" + sid, cx + 3, cy - 13, 5, 5, white);
                AddMapDecor(plate, "ZoneIconDot3_" + sid, cx + 10, cy - 7, 5, 5, white);
                break;
            case "savanna": // 肉球
                AddMapDecor(plate, "ZoneIconPawMain_" + sid, cx, cy + 7, 20, 15, accent);
                AddMapDecor(plate, "ZoneIconPaw1_" + sid, cx - 13, cy - 5, 8, 10, accent);
                AddMapDecor(plate, "ZoneIconPaw2_" + sid, cx - 5, cy - 11, 8, 10, accent);
                AddMapDecor(plate, "ZoneIconPaw3_" + sid, cx + 5, cy - 11, 8, 10, accent);
                AddMapDecor(plate, "ZoneIconPaw4_" + sid, cx + 13, cy - 5, 8, 10, accent);
                break;
            default: // 家（都会）
                AddMapDecor(plate, "ZoneIconRoof_" + sid, cx, cy - 9, 24, 24, accentDark, 45f, false);
                AddMapDecor(plate, "ZoneIconHouse_" + sid, cx, cy + 5, 22, 18, new Color(1f, 0.98f, 0.95f, 1f), 0f, false);
                AddMapDecor(plate, "ZoneIconDoor_" + sid, cx, cy + 8, 8, 12, accent, 0f, false);
                break;
        }
    }

    private void BuildMapScreen()
    {
        // v65: マップ画面はシーン生成済みの旧配置に左右されず、新しい絵と
        // プレート配置をコードで確定させる（リザルト画面と同じ方式）。
        bool saved = preserveLayout;
        preserveLayout = false;

        var panel = MkPanelStretch(root, new Color(0.23f, 0.16f, 0.22f, 1f), "MapPanel");
        panel.color = new Color(0.23f, 0.16f, 0.22f, 1f);
        panel.raycastTarget = false;
        mapScreen = panel.gameObject;
        var pt = panel.transform;

        var bgGo = FindOrNew(pt, "MapBg");
        var bg = GetOrAdd<RawImage>(bgGo);
        bg.color = Color.white;
        bg.raycastTarget = false;
        // v65: 5地域を描き込んだ新しいワールドマップ。素材が無い環境では旧マップへ戻す。
        var mapTex = LoadTex("res://assets/world_map_fantasy.jpg");
        if (mapTex == null) mapTex = LoadTex("res://assets/world_map_top.png");
        SetCover(bg, mapTex);
        bgGo.transform.SetAsFirstSibling();

        // 絵の鮮やかさを残しつつ、プレートと上下の帯が読みやすくなる程度にだけ沈める。
        var shade = MkRectStretch(pt, new Color(0.31f, 0.14f, 0.27f, 0.05f), "MapShade");
        shade.sprite = null;
        shade.color = new Color(0.31f, 0.14f, 0.27f, 0.05f);
        shade.raycastTarget = false;
        SetRectStretch(shade.rectTransform, 0, 0, 0, 0);
        shade.transform.SetSiblingIndex(1);

        var header = MkPanelTopBand(pt, new Color(0.29f, 0.19f, 0.27f, 0.89f), 56, "MapHeader");
        header.sprite = null;
        header.color = new Color(0.29f, 0.19f, 0.27f, 0.89f);
        header.raycastTarget = false;
        var headerLine = AddMapFrameEdge(header.transform, "MapHeaderLine", 0, 54, 1280, 2,
            new Color(0.96f, 0.77f, 0.42f, 0.75f));
        headerLine.rectTransform.anchorMin = new Vector2(0f, 0f);
        headerLine.rectTransform.anchorMax = new Vector2(1f, 0f);
        headerLine.rectTransform.offsetMin = Vector2.zero;
        headerLine.rectTransform.offsetMax = new Vector2(0f, 2f);
        var headerLabel = MkLabel(header.transform, "行き先を選んでください", 23, Color.white,
            22, 13, 700, 32, TextAnchor.UpperLeft, "MapHeaderLabel");
        StyleMapLabel(headerLabel, "行き先を選んでください", 23, Color.white,
            22, 13, 700, 32, TextAnchor.UpperLeft);

        var resetBtn = MkButtonA(header.transform, "好感度リセット", 14, 996, 10, 132, 36,
            ResetAffection, 1, 1, "MapResetButton");
        var titleBtn = MkButtonA(header.transform, "タイトルへ", 15, 1140, 10, 120, 36,
            ShowTitle, 1, 1, "MapToTitleButton");
        foreach (var hb in new Button[] { resetBtn, titleBtn })
        {
            var himg = hb.GetComponent<Image>();
            if (himg != null)
            {
                himg.sprite = ButtonSprite();
                himg.type = Image.Type.Sliced;
                himg.color = new Color(1f, 0.96f, 0.97f, 0.95f);
                himg.raycastTarget = true;
            }
            var hcap = hb.GetComponentInChildren<Text>();
            if (hcap != null)
            {
                hcap.color = new Color(0.31f, 0.18f, 0.28f, 1f);
                hcap.alignment = TextAnchor.MiddleCenter;
                hcap.raycastTarget = false;
            }
        }
        SetRectA(resetBtn.GetComponent<RectTransform>(), 1, 1, AnchorX(1, 996, 132), 10, 132, 36);
        SetRectA(titleBtn.GetComponent<RectTransform>(), 1, 1, AnchorX(1, 1140, 120), 10, 120, 36);
        // 補助ボタンなので弱めの拡大（主役のプレートより目立たせない）。
        // 中心から膨らむよう pivot を中央にし、位置を補正する。
        foreach (var hb in new Button[] { resetBtn, titleBtn })
        {
            var hrt = hb.GetComponent<RectTransform>();
            float hw = hrt.sizeDelta.x, hh = hrt.sizeDelta.y;
            float rightDist = -hrt.anchoredPosition.x;
            float topDist = -hrt.anchoredPosition.y;
            hrt.pivot = new Vector2(0.5f, 0.5f);
            hrt.anchoredPosition = new Vector2(-(rightDist + hw / 2f), -(topDist + hh / 2f));
            hrt.localScale = Vector3.one;
            AddHoverPop(hb.gameObject, hrt, 1.045f, 1.025f, 0.18f);
        }

        foreach (var s in stages)
        {
            string sid = J.GetStr(s, "id");
            var stage = s;
            var ch = CharForStage(sid);
            Vector2 center = MapPlateCenter(sid);
            Color accent = HexColor(J.GetStr(ch, "accent"),
                HexColor(J.GetStr(s, "color"), new Color(0.95f, 0.77f, 0.42f)));
            Color accentLight = Color.Lerp(accent, Color.white, 0.38f);

            float plateW = sid == "savanna" ? 292f : 272f;
            float plateH = sid == "savanna" ? 98f : 94f;
            Color plateBase = Color.Lerp(Color.white, accent, 0.22f);
            Color accentDark = Color.Lerp(accent, Color.black, 0.38f);
            Color gold = new Color(0.87f, 0.68f, 0.36f, 1f);
            Color pink = new Color(0.96f, 0.45f, 0.71f, 0.92f);
            float plateX = center.x - plateW / 2f;
            float plateY = center.y - plateH / 2f;

            var glow = MkPanel(pt, new Color(accent.r, accent.g, accent.b, 0.16f),
                plateX - 8, plateY - 8, plateW + 16, plateH + 16, "ZoneGlow_" + sid);
            StyleMapPanel(glow, new Color(accent.r, accent.g, accent.b, 0.16f),
                plateX - 8, plateY - 8, plateW + 16, plateH + 16, RoundedSprite());
            SetRectCenter(glow.rectTransform, center, plateW + 16, plateH + 16);

            var plate = MkPanel(pt, new Color(plateBase.r, plateBase.g, plateBase.b, 0.67f),
                plateX, plateY, plateW, plateH, "ZonePlate_" + sid);
            StyleMapPanel(plate, new Color(plateBase.r, plateBase.g, plateBase.b, 0.67f),
                plateX, plateY, plateW, plateH, ButtonSprite());
            SetRectCenter(plate.rectTransform, center, plateW, plateH);

            Color edgeColor = Color.Lerp(accent, Color.white, 0.15f);
            edgeColor.a = 0.85f;
            var edges = new List<Image>
            {
                AddMapFrameEdge(plate.transform, "ZoneFrameTop_" + sid, 10, 1, plateW - 20, 2, edgeColor),
                AddMapFrameEdge(plate.transform, "ZoneFrameBottom_" + sid, 10, plateH - 3, plateW - 20, 2, edgeColor),
                AddMapFrameEdge(plate.transform, "ZoneFrameLeft_" + sid, 1, 10, 2, plateH - 20, edgeColor),
                AddMapFrameEdge(plate.transform, "ZoneFrameRight_" + sid, plateW - 3, 10, 2, plateH - 20, edgeColor),
            };

            // 旧版（キャラ入りプレート）の部品が残っていたら隠す。
            foreach (string oldName in new string[] { "ZonePortraitFrame_" + sid, "ZonePortraitBg_" + sid, "ZoneCharLabel_" + sid })
            {
                var oldObj = plate.transform.Find(oldName);
                if (oldObj != null) oldObj.gameObject.SetActive(false);
            }

            // 金の内枠
            AddMapFrameEdge(plate.transform, "ZoneInnerTop_" + sid, 12, 5, plateW - 24, 1, gold);
            AddMapFrameEdge(plate.transform, "ZoneInnerBottom_" + sid, 12, plateH - 6, plateW - 24, 1, gold);
            AddMapFrameEdge(plate.transform, "ZoneInnerLeft_" + sid, 5, 12, 1, plateH - 24, gold);
            AddMapFrameEdge(plate.transform, "ZoneInnerRight_" + sid, plateW - 6, 12, 1, plateH - 24, gold);

            // 下地の星模様（控えめ）
            for (int i = 0; i < 18; i++)
            {
                float px = 16f + (i * 53) % (plateW - 32f);
                float py = 14f + (i * 37) % (plateH - 28f);
                AddMapDecor(plate.transform, "ZoneStar_" + sid + "_" + i, px, py, 6, 6,
                    new Color(1f, 1f, 1f, 0.22f), 45f, false);
            }

            // 上下のレース（スカラップ）
            Color lace = Color.Lerp(Color.white, accent, 0.45f);
            lace.a = 0.74f;
            int laceCount = Mathf.FloorToInt((plateW - 28f) / 16f);
            for (int i = 0; i <= laceCount; i++)
            {
                float lx = 14f + i * 16f;
                AddMapDecor(plate.transform, "ZoneLaceTop_" + sid + "_" + i, lx, 1, 14, 14, lace);
                AddMapDecor(plate.transform, "ZoneLaceBottom_" + sid + "_" + i, lx, plateH - 1, 14, 14, lace);
            }

            // 四隅のダイヤと花びら、上中央の宝石、左右の飾り、下中央のハート
            AddMapDecor(plate.transform, "ZoneCornerTL_" + sid, 1, 1, 11, 11, gold, 45f, false);
            AddMapDecor(plate.transform, "ZoneCornerTR_" + sid, plateW - 1, 1, 11, 11, gold, 45f, false);
            AddMapDecor(plate.transform, "ZoneCornerBL_" + sid, 1, plateH - 1, 11, 11, gold, 45f, false);
            AddMapDecor(plate.transform, "ZoneCornerBR_" + sid, plateW - 1, plateH - 1, 11, 11, gold, 45f, false);
            AddMapDecor(plate.transform, "ZoneTopGem_" + sid, plateW / 2f, 0, 13, 13, pink, 45f, false);
            AddMapDecor(plate.transform, "ZoneSideL_" + sid, -2, plateH / 2f, 14, 14, pink, 45f, false);
            AddMapDecor(plate.transform, "ZoneSideR_" + sid, plateW + 2, plateH / 2f, 14, 14, pink, 45f, false);
            AddMapDecor(plate.transform, "ZoneHeartL_" + sid, plateW / 2f - 4, plateH + 1, 9, 9, pink);
            AddMapDecor(plate.transform, "ZoneHeartR_" + sid, plateW / 2f + 4, plateH + 1, 9, 9, pink);
            AddMapDecor(plate.transform, "ZoneHeartTip_" + sid, plateW / 2f, plateH + 6, 10, 10, pink, 45f, false);
            // リボンの垂れ
            AddMapDecor(plate.transform, "ZoneRibbonL_" + sid, 26, plateH + 4, 16, 16, pink, 45f, false);
            AddMapDecor(plate.transform, "ZoneRibbonR_" + sid, plateW - 26, plateH + 4, 16, 16, pink, 45f, false);
            // 吊り水晶
            foreach (float hx in new float[] { 22f, plateW - 22f })
            {
                string side = hx < plateW / 2f ? "L" : "R";
                for (int k = 0; k < 3; k++)
                    AddMapDecor(plate.transform, "ZoneChain" + side + "_" + sid + "_" + k, hx, 12 + k * 7, 4, 4, gold);
                AddMapDecor(plate.transform, "ZoneCrystal" + side + "_" + sid, hx, 38, 11, 16,
                    new Color(0.75f, 0.88f, 1f, 0.92f), 45f, false);
            }

            // アイコンのメダリオン（花びらリング＋白い円）
            float icx = 38f, icy = plateH / 2f;
            for (int k = 0; k < 12; k++)
            {
                float ang = k * 30f * Mathf.Deg2Rad;
                Color petal = Color.Lerp(Color.white, accent, 0.5f);
                petal.a = 0.88f;
                AddMapDecor(plate.transform, "ZoneMedalPetal_" + sid + "_" + k,
                    icx + Mathf.Cos(ang) * 27f, icy + Mathf.Sin(ang) * 27f, 12, 12, petal);
            }
            AddMapDecor(plate.transform, "ZoneMedalRing_" + sid, icx, icy, 52, 52, gold);
            // アイコンの背景は透過（顔の切り抜きの透明部分からプレートが透ける）
            AddMapDecor(plate.transform, "ZoneMedalFace_" + sid, icx, icy, 46, 46,
                new Color(1f, 1f, 1f, 0f));
            // v69: アイコンは地域モチーフではなく担当キャラの顔にする。
            // 立ち絵の顔まわりを円形に切り抜いてメダリオンへ入れる。
            // 素材が無い場合は従来のモチーフアイコンに戻る。
            foreach (Transform child in plate.transform)
                if (child.name.StartsWith("ZoneIcon")) child.gameObject.SetActive(false);
            var faceTex = LoadTex(J.GetStr(ch, "portrait"));
            if (faceTex != null)
            {
                var maskGo = FindOrNew(plate.transform, "ZoneFaceMask_" + sid);
                maskGo.SetActive(true);
                var maskImg = GetOrAdd<Image>(maskGo);
                maskImg.sprite = CircleSprite();
                maskImg.type = Image.Type.Simple;
                maskImg.color = Color.white;
                maskImg.raycastTarget = false;
                var mask = GetOrAdd<Mask>(maskGo);
                mask.showMaskGraphic = false;
                SetRect(maskGo.GetComponent<RectTransform>(), icx - 23f, icy - 23f, 46f, 46f);
                var faceGo = FindOrNew(maskGo.transform, "ZoneFace_" + sid);
                faceGo.SetActive(true);
                var faceImg = GetOrAdd<RawImage>(faceGo);
                faceImg.texture = faceTex;
                faceImg.color = Color.white;
                faceImg.raycastTarget = false;
                faceImg.uvRect = MapFaceUv(sid);
                var frt = faceGo.GetComponent<RectTransform>();
                frt.anchorMin = Vector2.zero;
                frt.anchorMax = Vector2.one;
                frt.offsetMin = Vector2.zero;
                frt.offsetMax = Vector2.zero;
            }
            else
            {
                AddMapIcon(plate.transform, sid, icx, icy, accent, accentDark);
            }

            Color plum = new Color(0.26f, 0.16f, 0.24f, 1f);
            var stageLabel = MkLabel(plate.transform, J.GetStr(s, "name"), sid == "savanna" ? 21 : 20, plum,
                74, 11, plateW - 86, 30, TextAnchor.UpperLeft, "ZoneStageLabel_" + sid);
            StyleMapLabel(stageLabel, J.GetStr(s, "name"), sid == "savanna" ? 21 : 20, plum,
                74, 11, plateW - 86, 30, TextAnchor.UpperLeft);
            var stageOutline = GetOrAdd<Outline>(stageLabel.gameObject);
            stageOutline.effectColor = new Color(1f, 1f, 1f, 0.75f);
            stageOutline.effectDistance = new Vector2(1f, -1f);
            // 地域名の下の金の飾り線と宝石
            AddMapFrameEdge(plate.transform, "ZoneNameLine_" + sid, 74, 40, 128, 2, gold);
            AddMapDecor(plate.transform, "ZoneNameGem_" + sid, 74 + 64, 41, 9, 9, pink, 45f, false);

            string descText = WrapText(J.GetStr(s, "description"), 14, plateW - 88f);
            var descLabel = MkLabel(plate.transform, descText, 14, new Color(0.33f, 0.20f, 0.29f, 1f),
                74, 47, plateW - 86, 42, TextAnchor.UpperLeft, "ZoneDescLabel_" + sid);
            StyleMapLabel(descLabel, descText, 14, new Color(0.33f, 0.20f, 0.29f, 1f),
                74, 47, plateW - 86, 42, TextAnchor.UpperLeft);
            descLabel.lineSpacing = 1.15f;
            var descOutline = GetOrAdd<Outline>(descLabel.gameObject);
            descOutline.effectColor = new Color(1f, 1f, 1f, 0.65f);
            descOutline.effectDistance = new Vector2(1f, -1f);

            // 当たり判定はプレートより広く取り、地域の絵そのものを押せる感覚にする。
            // 見た目はプレート側が担当するので、ボタン自体は透明にする。
            var b = MkButton(pt, "", 17, center.x - 150, center.y - 75, 300, 150,
                () => EnterStage(sid), "Zone_" + sid);
            SetRectCenter(b.GetComponent<RectTransform>(), center, 300, 150);
            var bimg = b.GetComponent<Image>();
            if (bimg != null)
            {
                bimg.sprite = null;
                bimg.color = new Color(1f, 1f, 1f, 0f);
                bimg.raycastTarget = true;
            }
            b.targetGraphic = bimg;
            b.transition = Selectable.Transition.None;
            var nav = b.navigation;
            nav.mode = Navigation.Mode.None;
            b.navigation = nav;
            var cap = b.GetComponentInChildren<Text>();
            if (cap != null)
            {
                cap.text = "";
                cap.raycastTarget = false;
            }
            AddMapZoneHover(b.gameObject, glow, plate, edges, accent, plateBase, stage, ch);
        }

        var info = MkPanelBottomBand(pt, new Color(0.29f, 0.19f, 0.27f, 0.89f), 84, "MapInfoBar");
        info.sprite = null;
        info.color = new Color(0.29f, 0.19f, 0.27f, 0.89f);
        info.raycastTarget = false;
        var infoLine = AddMapFrameEdge(info.transform, "MapInfoLine", 0, 0, 1280, 2,
            new Color(0.96f, 0.77f, 0.42f, 0.75f));
        infoLine.rectTransform.anchorMin = new Vector2(0f, 1f);
        infoLine.rectTransform.anchorMax = new Vector2(1f, 1f);
        infoLine.rectTransform.offsetMin = new Vector2(0f, -2f);
        infoLine.rectTransform.offsetMax = Vector2.zero;
        mapInfoLabel = MkLabel(info.transform,
            "地域にカーソルを合わせると説明が出ます。クリックでその地域へ出発します。",
            15, new Color(0.95f, 0.96f, 1f), 22, 9, 1236, 68,
            TextAnchor.UpperLeft, "MapInfoLabel");
        StyleMapLabel(mapInfoLabel,
            "地域にカーソルを合わせると説明が出ます。クリックでその地域へ出発します。",
            15, new Color(0.95f, 0.96f, 1f), 22, 9, 1236, 68, TextAnchor.UpperLeft);
        mapInfoLabel.lineSpacing = 1.05f;
        SetRectStretch(mapInfoLabel.rectTransform, 22, 9, 22, 7);
        FitText(mapInfoLabel, 11, 15);

        mapScreen.SetActive(false);
        preserveLayout = saved;
    }

    private void ShowTitle()
    {
        screen = "title";
        titleScreen.SetActive(true);
        mapScreen.SetActive(false);
        if (resultScreen != null) resultScreen.SetActive(false);
        if (ConversationFocus) LayoutBubble();
    }

    private void ShowMap()
    {
        screen = "map";
        titleScreen.SetActive(false);
        mapScreen.SetActive(true);
        if (resultScreen != null) resultScreen.SetActive(false);
        if (ConversationFocus) LayoutBubble();
    }

    private void EnterStage(string stageId)
    {
        screen = "game";
        titleScreen.SetActive(false);
        mapScreen.SetActive(false);
        if (resultScreen != null) resultScreen.SetActive(false);
        SelectStage(stageId);
    }

    // ---------- ステージ・物語 ----------
    private void SelectStage(string stageId)
    {
        foreach (var s in stages)
            if (J.GetStr(s, "id") == stageId) currentStage = s;
        foreach (var c in characters)
            if (J.GetStr(c, "stage_id") == stageId) currentChar = c;
        selected.Clear();
        bgSky.color = HexColor(J.GetStr(currentStage, "bg"), Color.white);
        bgGround.color = HexColor(J.GetStr(currentStage, "ground"), Color.white);
        string bgi = J.GetStr(currentStage, "bg_image");
        var bgTex = bgi != "" ? LoadTex(bgi) : null;
        if (bgTex != null)
        {
            SetCover(bgArt, bgTex);
            bgArt.gameObject.SetActive(true);
        }
        else bgArt.gameObject.SetActive(false);
        string p = J.GetStr(currentChar, "portrait");
        if (p != "") SetPortraitTex(LoadTex(p));
        nameLabel.color = NameColor(Color.Lerp(HexColor(J.GetStr(currentChar, "accent"), Color.white), new Color(0.12f, 0.16f, 0.10f), 0.65f)); // v54: 専用色スイッチ対応（OFF時は従来色）
        if (evalAffValue != null)
        {
            evalAffValue.text = "―"; // v56: 数値は分離した数値欄にだけ書く（ラベルは BuildEvalCard で固定済み）
            evalFunValue.text = "―";
            evalTrustValue.text = "―";
            resultLabel.text = "";
        }
        RefreshCharPanel();
        StartStory();
    }

    private void SetPortraitTex(Texture2D tex)
    {
        portraitImg.texture = tex;
        if (evalMini != null) evalMini.texture = tex;
        if (tex == null) return;
        // v23: 幅上限で発言パネルの下に潜らないように。高さ上限は portraitHeight
        float scale;
        if (ConversationFocus)
        {
            // 全身絵は高さ1480で大きく。バストアップの表情絵（横長寄り）は
            // 同じ高さにすると顔が巨大化して見切れるため、高さ880に抑える。
            float targetH = (float)tex.width / tex.height <= 0.55f ? 1480f : 880f;
            scale = Mathf.Min(1110f / tex.width, targetH / tex.height);
        }
        else
        {
            scale = Mathf.Min(S.portraitMaxWidth / tex.width, S.portraitHeight / tex.height); // v43: UiSettings
        }
        portraitImg.rectTransform.sizeDelta = new Vector2(tex.width * scale, tex.height * scale);
        // 集中モードでは画像の上端を画面上部（y=10）に合わせる。
        // 枠（高さ1480）の中心基準で、上へずらす量を計算する。
        portraitImg.rectTransform.anchoredPosition = ConversationFocus
            ? new Vector2(0f, 740f - tex.height * scale / 2f)
            : Vector2.zero;
        portraitImg.rectTransform.localScale = Vector3.one;
    }

    private void RefreshCharPanel()
    {
        if (currentChar.Count == 0) return;
        string cid = J.GetStr(currentChar, "id");
        int aff = AffectionOf(cid);
        var lv = Evaluator.AffectionLevel(aff, affectionLevels);
        string hearts = "";
        int hcount = Mathf.Clamp(aff / 10, 0, 10);
        for (int i = 0; i < hcount; i++) hearts += "♥";
        affectionLabel.color = Color.white; // v25: シーン再利用時も白文字に
        funLabel.color = Color.white;
        affectionLabel.text = "♥ 好感度 " + aff + "/100";
        if (affFillRt != null) affFillRt.sizeDelta = new Vector2((S.statusPillWidth - 20f) * Mathf.Clamp01(aff / 100f), 6); // v43
        if (funLabel != null) funLabel.text = "😊 面白さ " + FunOf(cid) + "/100";
        if (funFillRt != null) funFillRt.sizeDelta = new Vector2((S.statusPillWidth - 20f) * Mathf.Clamp01(FunOf(cid) / 100f), 6); // v43
    }

    private void StartStory()
    {
        string cid = J.GetStr(currentChar, "id");
        if (ConversationFocus && cid != "")
        {
            // 場面開始時: 気分が少し揺れ、警戒は基準（45）へ少し戻る（時間を置く修復）。
            charMood[cid] = Mathf.Clamp(MoodOf(cid) + rng.Next(-12, 13), -50, 50);
            int g = GuardOf(cid);
            charGuard[cid] = g + (int)Math.Round((45 - g) * 0.2f);
            charInterest[cid] = Mathf.Clamp(InterestOf(cid) + rng.Next(-6, 7), 0, 100);
            SaveAffection();
        }
        // 好感度対策: 物語の始まり（周回・入場時）に、冷めた気持ちは時間経過で少し回復する
        int aff = AffectionOf(cid);
        if (aff < 0)
        {
            affection[cid] = Math.Min(0, aff + 10);
            SaveAffection();
            LogLine("システム", "（時間が経ち、" + J.GetStr(currentChar, "name") + "の気持ちが少し落ち着いたようだ）");
            RefreshCharPanel();
        }
        var story = J.GetDict(stories, cid);
        var phases = J.GetList(story, "phases");
        phaseMode = phases.Count > 0;
        if (phaseMode)
        {
            // ルート完了済みなら第1章から新しい周回を始める（ステータスは保持）
            if (RouteDoneOf(cid) != "") StartRouteRun(cid, phases);
            var ph = PhaseById(phases, RoutePhaseOf(cid));
            if (ph.Count == 0) ph = J.Dict(phases[0]);
            StartPhase(ph);
            return;
        }
        beats = J.GetList(story, "beats");
        storyPos = 0;
        ApplyTestAskSkip();
        ShowBeat();
    }

    private string RoutePhaseOf(string cid)
    {
        string v;
        return routePhase.TryGetValue(cid, out v) ? v : "";
    }

    private string RouteDoneOf(string cid)
    {
        string v;
        return routeDone.TryGetValue(cid, out v) ? v : "";
    }

    private bool HasFlag(string cid, string flag)
    {
        HashSet<string> s;
        return routeFlags.TryGetValue(cid, out s) && s.Contains(flag);
    }

    private void SetFlag(string cid, string flag)
    {
        HashSet<string> s;
        if (!routeFlags.TryGetValue(cid, out s))
        {
            s = new HashSet<string>();
            routeFlags[cid] = s;
        }
        s.Add(flag);
    }

    private Dictionary<string, object> PhaseById(List<object> phases, string pid)
    {
        foreach (var o in phases)
        {
            var d = J.Dict(o);
            if (J.GetStr(d, "id") == pid) return d;
        }
        return new Dictionary<string, object>();
    }

    private void StartRouteRun(string cid, List<object> phases)
    {
        routeDone[cid] = "";
        routePhase[cid] = J.GetStr(J.Dict(phases[0]), "id");
        routeFlags[cid] = new HashSet<string>();
        runAsks = 0; negPhaseEnds = 0;
        runGreat = 0;
        runGood = 0;
        SaveAffection();
    }

    // v48: テスト再生で「N番目の質問から始める」が指定されたときだけ、
    // 開始位置をその ask beat へ進める（消費は1回限り。以後のフェーズ遷移には影響しない）
    private void ApplyTestAskSkip()
    {
        if (testSkipAsks < 0) return;
        int skip = testSkipAsks;
        testSkipAsks = -1;
        storyPos = TestPlayState.FindAskStartIndex(beats, skip);
    }

    private void StartPhase(Dictionary<string, object> ph)
    {
        currentPhase = ph;
        string cid = J.GetStr(currentChar, "id");
        routePhase[cid] = J.GetStr(ph, "id");
        ApplyBackground(J.GetStr(ph, "bg"));
        var list = new List<object>();
        string title = J.GetStr(ph, "title");
        if (title != "")
        {
            var tb = new Dictionary<string, object>();
            tb["type"] = "narration";
            tb["text"] = "―― " + title + " ――";
            list.Add(tb);
        }
        if (phaseIntroNote != "")
        {
            var nb = new Dictionary<string, object>();
            nb["type"] = "narration";
            nb["text"] = phaseIntroNote;
            list.Add(nb);
            phaseIntroNote = "";
        }
        foreach (var b in J.GetList(ph, "beats")) list.Add(b);
        beats = list;
        storyPos = 0;
        ApplyTestAskSkip();
        ShowBeat();
    }

    private void ApplyBackground(string bgId)
    {
        if (bgId == "") return;
        string path;
        if (!backgrounds.TryGetValue(bgId, out path) || path == "") return;
        var tex = LoadTex(path);
        if (tex == null) return;
        SetCover(bgArt, tex);
        bgArt.gameObject.SetActive(true);
    }

    private bool BeatConditionMet(Dictionary<string, object> beat)
    {
        var cond = J.GetDict(beat, "if");
        if (cond.Count == 0) return true;
        string cid = J.GetStr(currentChar, "id");
        if (cond.ContainsKey("aff_min") && AffectionOf(cid) < J.GetInt(cond, "aff_min")) return false;
        if (cond.ContainsKey("trust_min") && TrustOf(cid) < J.GetInt(cond, "trust_min")) return false;
        string fl = J.GetStr(cond, "flag");
        if (fl != "" && !HasFlag(cid, fl)) return false;
        string nf = J.GetStr(cond, "not_flag");
        if (nf != "" && HasFlag(cid, nf)) return false;
        return true;
    }

    private void ResetAffection()
    {
        var keys = new List<string>(affection.Keys);
        foreach (var k in keys) affection[k] = 0;
        var fkeys = new List<string>(fun.Keys);
        foreach (var k in fkeys) fun[k] = 0;
        var tkeys = new List<string>(trust.Keys);
        foreach (var k in tkeys) trust[k] = 0;
        routePhase.Clear();
        routeFlags.Clear();
        routeDone.Clear();
        // 覚えた言葉もリセットする（語彙を初期状態に戻す）
        var baseWords = new List<object>();
        foreach (var wo in J.GetList(dataWords, "words"))
        {
            var w = J.Dict(wo);
            if (J.GetBool(w, "learned")) { wordsByText.Remove(J.GetStr(w, "text")); continue; }
            baseWords.Add(wo);
        }
        dataWords["words"] = baseWords;
        learnedWords.Clear();
        SaveAffection();
        RefreshCharPanel();
        mapInfoLabel.text = "好感度・面白さ・信頼度・ルート進行・覚えた言葉をリセットしました（全キャラクター）。地域をクリックでその地域へ出発します。";
    }

    private void SetSpeaker(bool isLine)
    {
        if (isLine)
        {
            nameLabel.text = J.GetStr(currentChar, "name") + " ( " + J.GetStr(currentChar, "race") + " )";
            portraitImg.color = Color.white;
        }
        else
        {
            nameLabel.text = "";
            portraitImg.color = new Color(0.82f, 0.82f, 0.88f);
        }
        // v42: 性格文＋ステージ説明は吹き出しに表示しない。セリフと重なって読めなくなる
        // ことがあったため（ユーザーの指摘）。性格・ステージの説明はマップ画面で見られる。
        // 吹き出しの性格欄は、発言後の評価見出し（DoSpeak）だけに使う。
        personalityLabel.gameObject.SetActive(false);
        LayoutBubble();
    }

    private void ShowStoryBox()
    {
        // v42: 性格文は吹き出しに出さない（SetSpeaker 参照）。ここで有効化しない。
        askGroup.SetActive(false);
        LayoutFrame(false, true);
    }

    private void ShowBeat()
    {
        if (storyPos >= beats.Count)
        {
            if (phaseMode) { PhaseEnd(); return; }
            StartStory();
            return;
        }
        var beat = J.Dict(beats[storyPos]);
        string btype = J.GetStr(beat, "type", "narration");
        if (phaseMode)
        {
            // 条件を満たさない beat は読み飛ばす（ifルートの土台）
            if (!BeatConditionMet(beat)) { storyPos++; ShowBeat(); return; }
            string bgb = J.GetStr(beat, "bg");
            if (bgb != "") ApplyBackground(bgb);
            string sf = J.GetStr(beat, "set_flag");
            if (sf != "") { SetFlag(J.GetStr(currentChar, "id"), sf); SaveAffection(); }
        }
        phase = "story";
        ShowStoryBox();
        SetExpression("default");
        nextButton.gameObject.SetActive(true);
        if (btype == "ask")
        {
            var q = QuestionByIndex(J.GetInt(beat, "question_index", 0));
            if (q.Count == 0)
            {
                storyPos++;
                ShowBeat();
                return;
            }
            activeBeat = beat;
            EnterAsk(q);
        }
        else if (btype == "ending")
        {
            if (ConversationFocus) personalityLabel.text = "";
            SetSpeaker(false);
            SetExpression(EndingExpression());
            ShowDialogue(EndingText(), "");
        }
        else if (btype == "line")
        {
            SetSpeaker(true);
            ShowDialogue("「" + J.GetStr(beat, "text") + "」", J.GetStr(currentChar, "name"));
        }
        else
        {
            if (ConversationFocus) personalityLabel.text = "";
            SetSpeaker(false);
            ShowDialogue(J.GetStr(beat, "text"), "");
        }
    }

    private string EndingText()
    {
        string cid = J.GetStr(currentChar, "id");
        var endings = J.GetDict(J.GetDict(stories, cid), "endings");
        int aff = AffectionOf(cid);
        if (aff >= 40) return J.GetStr(endings, "high");
        if (aff < 10) return J.GetStr(endings, "low");
        return J.GetStr(endings, "normal");
    }

    private string EndingExpression()
    {
        int aff = AffectionOf(J.GetStr(currentChar, "id"));
        if (aff >= 40) return "fun";
        if (aff < 10) return "cry";
        return "default";
    }

    // フェーズの beats を使い切ったときの判定と遷移
    private void PhaseEnd()
    {
        // 会話システム試作でも発言で好感度・信頼度・フラグが動くため、
        // 章の判定は通常版と同じに行う。
        string cid = J.GetStr(currentChar, "id");
        // 好感度が下限まで下がっていたら、章の判定より先に別れ（攻略失敗）で区切る。
        // マイナスのまま章をループし続けて先に進めなくなる状態を防ぐため。
        if (AffectionOf(cid) <= -20) { FinishRoute("breakup"); return; }
        // マイナスのまま章末を2回続けて迎えたら、関係が続かず別れになる
        // （1回だけなら章を繰り返して立て直す余地を残す）
        if (AffectionOf(cid) < 0)
        {
            negPhaseEnds++;
            if (negPhaseEnds >= 2) { FinishRoute("breakup"); return; }
        }
        else negPhaseEnds = 0;
        var story = J.GetDict(stories, cid);
        var phases = J.GetList(story, "phases");
        var clear = J.GetDict(currentPhase, "clear");
        bool ok = true;
        if (clear.ContainsKey("aff_min") && AffectionOf(cid) < J.GetInt(clear, "aff_min")) ok = false;
        if (clear.ContainsKey("trust_min") && TrustOf(cid) < J.GetInt(clear, "trust_min")) ok = false;
        string cf = J.GetStr(clear, "flag");
        if (cf != "" && !HasFlag(cid, cf)) ok = false;
        if (ok)
        {
            string next = J.GetStr(currentPhase, "next");
            if (next != "")
            {
                var np = PhaseById(phases, next);
                if (np.Count > 0) { SaveAffection(); StartPhase(np); return; }
            }
            // 最終フェーズ到達 = 結婚エンディング（好感度 80 以上で特別版）
            FinishRoute(AffectionOf(cid) >= 80 ? "marriage_high" : "marriage");
            return;
        }
        string fe = J.GetStr(currentPhase, "fail_ending");
        if (fe != "") { FinishRoute(fe); return; }
        // 条件未達: 同じフェーズをもう一周して関係を深める
        LogLine("システム", "（まだ時が満ちていないようだ。もう少し関係を深めよう）");
        phaseIntroNote = "（まだ心の距離があるようだ。彼女の好きな話題を、丁寧な言葉で話してみよう）";
        StartPhase(currentPhase);
    }

    private void FinishRoute(string kind)
    {
        string cid = J.GetStr(currentChar, "id");
        routeDone[cid] = kind;
        SaveAffection();
        pendingEnding = kind;
        var endings = J.GetDict(J.GetDict(stories, cid), "endings");
        SetSpeaker(false);
        SetExpression(kind == "friends" ? "sad" : (kind == "breakup" ? "cry" : "fun"));
        ShowStoryBox();
        ShowDialogue(J.GetStr(endings, kind), "");
        nextButton.gameObject.SetActive(true);
        phase = "route_ending";
    }

    private void ShowResult()
    {
        string cid = J.GetStr(currentChar, "id");
        string kind = pendingEnding;
        string title = kind == "friends" ? "友情エンディング" : (kind == "breakup" ? "攻略失敗 ― 別れ" : (kind == "marriage_high" ? "結婚エンディング（特別）" : "結婚エンディング"));
        resultTitleLabel.text = "🏁 リザルト ― " + title;
        int aff = AffectionOf(cid);
        string level = "";
        foreach (var o in affectionLevels)
        {
            var d = J.Dict(o);
            if (aff >= J.GetInt(d, "min")) level = J.GetStr(d, "name");
        }
        var lines = new List<string>();
        lines.Add("相手： " + J.GetStr(currentChar, "name") + "（" + J.GetStr(currentChar, "race") + "）");
        lines.Add("到達フェーズ： " + J.GetStr(currentPhase, "title"));
        lines.Add("");
        lines.Add("♥ 好感度： " + aff + "（" + level + "）");
        lines.Add("😊 面白さ： " + FunOf(cid));
        lines.Add("🤝 信頼度： " + TrustOf(cid));
        lines.Add("");
        lines.Add("ルート中の回答： " + runAsks + " 回（great " + runGreat + " 回 / good " + runGood + " 回）");
        var story = J.GetDict(stories, cid);
        var labels = J.GetDict(story, "flag_labels");
        var flines = new List<string>();
        foreach (var kv in labels)
            if (HasFlag(cid, kv.Key)) flines.Add("・" + J.GetStr(labels, kv.Key));
        if (flines.Count > 0)
        {
            lines.Add("");
            lines.Add("出来事：");
            lines.AddRange(flines);
        }
        if (kind == "friends")
        {
            lines.Add("");
            lines.Add("（ステータスは保持されます。もう一周して告白に再挑戦できます）");
        }
        if (kind == "breakup")
        {
            lines.Add("");
            lines.Add("（好感度が下がりきってしまった。彼女の好きな話題と丁寧な言葉を心がけて、もう一周してみよう）");
        }
        // v42: リザルトの行数が増える（出来事フラグ等）と、固定17pxでは330pxの枠を
        // 超えて下のボタンに重なる。文字量に合わせて縮小する。
        SetFittedText(resultBodyLabel, string.Join("\n", lines), 17, 12);
        resultScreen.SetActive(true);
        screen = "result";
        if (ConversationFocus) LayoutBubble(); // リザルトではセリフと心の声を隠す
    }

    private Dictionary<string, object> QuestionByIndex(int idx)
    {
        var qs = J.GetList(currentChar, "questions");
        if (idx < 0 || idx >= qs.Count) return new Dictionary<string, object>();
        var q = J.Dict(qs[idx]);
        string cid = J.GetStr(currentChar, "id");
        // min_affection が明記された質問だけを好感度で制限する。未指定の質問は
        // 好感度がマイナスでも必ず出す（未指定=既定0のままだと、マイナス時に
        // 全ての質問が消えて回復手段がなくなり、章が無限ループしていた）。
        if (q.ContainsKey("min_affection") && AffectionOf(cid) < J.GetInt(q, "min_affection")) return new Dictionary<string, object>();
        return q;
    }

    private void ShowDialogue(string text, string speaker)
    {
        fullText = text;
        dialogueLabel.text = "";
        typePos = 0f;
        typing = true;
        // v23: タイプライター表示中もフォントサイズと吹き出し高さは全文で決めて固定する
        LayoutBubble();
        LogLine(speaker, text);
    }

    private void FinishTyping()
    {
        typing = false;
        dialogueLabel.text = fullText;
        LayoutBubble();
        dialogueLabel.text = fullText;
    }

    private void OnClickAdvance()
    {
        if (screen != "game") return;
        if (backlogPanel.activeSelf) return;
        if (typing)
        {
            FinishTyping();
            return;
        }
        if (phase != "ask") OnNext();
    }

    private void OnNext()
    {
        if (phase == "player_spoke") { ShowFocusReaction(); return; }
        if (phase == "ask") return;
        if (phase == "route_ending") { ShowResult(); return; }
        if (teachScreen != null && teachScreen.activeSelf) return;
        if (pendingTeachWord != "") { ShowTeachPanel(); return; }
        storyPos++;
        ShowBeat();
    }

    private void Update()
    {
        TickBlink();
        // v27: 吹き出しの配置がずれているのを検出したら、すぐ直す安全網。
        // シーンの値や他の処理でラベルの位置・幅・折り返しが戻ってしまっても、
        // 次のフレームで LayoutBubble() が直す。表示中だけ確認する（軽い比較のみ）。
        if (screen == "game" && bubblePanel != null && bubblePanel.gameObject.activeInHierarchy
            && dialogueLabel != null
            && (dialogueLabel.transform.parent != bubblePanel.transform
                || dialogueLabel.rectTransform.sizeDelta.x != S.bubbleWidth - 2f * S.bubblePadding
                || dialogueLabel.horizontalOverflow != HorizontalWrapMode.Wrap
                || dialogueLabel.verticalOverflow != VerticalWrapMode.Overflow // v29
                || dialogueLabel.rectTransform.sizeDelta.y < 44f)) // v29: 高さが小さいままなら直す
        {
            LayoutBubble();
        }
        if (typing)
        {
            typePos += TypeSpeed * Time.deltaTime;
            int total = fullText.Length;
            int n = Math.Min(total, (int)typePos);
            if (n > 0 && n < total && char.IsHighSurrogate(fullText[n - 1])) n++;
            dialogueLabel.text = fullText.Substring(0, n);
            // v26: タイプライターが自然に終わったときも FinishTyping() を呼ぶ。
            // 従来は typing=false だけだったため、表示完了時の再レイアウトが
            // 走らず、吹き出しの高さが途中のまま残ることがあった。
            if ((int)typePos >= total) FinishTyping();
        }
        if (ConversationFocus && phase == "ask" && screen == "game")
        {
            // 自分の言葉の入力（IME確定文字列を含む）
            foreach (char ch in Input.inputString)
            {
                if (ch == '\b')
                {
                    if (focusTypeBuffer.Length > 0) focusTypeBuffer = focusTypeBuffer.Substring(0, focusTypeBuffer.Length - 1);
                    else DeleteLastFocusWord();
                    RefreshFocusPlayerLine();
                }
                else if (ch == '\n' || ch == '\r')
                {
                    if (focusTypeBuffer.Length > 0) ConfirmFocusTypeBuffer();
                }
                else if (!char.IsControl(ch))
                {
                    focusTypeBuffer += ch;
                    RefreshFocusPlayerLine();
                }
            }
            if (Input.GetKeyDown(KeyCode.Tab))
            {
                focusScrollEnding = !focusScrollEnding;
                RefreshFocusPlayerLine();
                LayoutBubble();
            }
            if ((Input.compositionString ?? "").Length > 0) RefreshFocusPlayerLine();
            if (Input.GetMouseButtonDown(1)) DeleteLastFocusWord(); // 右クリックで消す
            float scroll = Input.mouseScrollDelta.y;
            if (scroll > 0.01f) CycleFocusParticle(-1);
            else if (scroll < -0.01f) CycleFocusParticle(1);
            return; // 集中モードではタイマーを出さず、時間切れもない
        }
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space))
        {
            if (EventSystem.current == null || EventSystem.current.currentSelectedGameObject == null)
                OnClickAdvance();
        }
        if (phase != "ask" || screen != "game") return;
        timeLeft -= Time.deltaTime;
        if (timeLeft <= 0f)
        {
            timeLeft = 0f;
            UpdateTimerUi();
            OnTimeout();
            return;
        }
        UpdateTimerUi();
    }

    private void UpdateTimerUi()
    {
        int sec = Mathf.CeilToInt(timeLeft);
        timerLabel.text = "⏱ 制限時間: 残り " + sec + " 秒";
        float ratio = timeLimit > 0f ? Mathf.Clamp01(timeLeft / timeLimit) : 0f;
        timerFillRt.sizeDelta = new Vector2(timerBarW * ratio, 12);
        timerFill.color = Color.HSVToRGB(0.33f * ratio, 0.85f, 0.95f);
        timerLabel.color = sec <= 10 ? new Color(1f, 0.45f, 0.45f) : new Color(1f, 0.95f, 0.85f);
    }

    private void OnTimeout()
    {
        selected.Clear();
        RefreshSentence();
        DoSpeak(true);
    }

    // ---------- 質問フェーズ ----------
    private void EnterAsk(Dictionary<string, object> q)
    {
        if (ConversationFocus)
        {
            // 会話システム試作: 質問はセリフとして出し、浮かぶ言葉と
            // プレイヤーのセリフ（枠なし）で答える。タイマーは出さない。
            phase = "ask";
            activeQuestion = q;
            selected.Clear();
            focusTypeBuffer = "";
            Input.imeCompositionMode = IMECompositionMode.On; // 日本語入力を有効にする
            apologyStreak = 0;
            SetSpeaker(true);
            personalityLabel.text = FocusInnerVoice("ask");
            ShowDialogue("「" + J.GetStr(q, "text") + "」", J.GetStr(currentChar, "name"));
            if (nextButton != null) nextButton.gameObject.SetActive(false);
            BuildFocusFloatingWords(q);
            RefreshFocusPlayerLine();
            ApplyBandLayout();
            return;
        }
        phase = "ask";
        bool turned = false;
        if (pendingTurn)
        {
            pendingTurn = false;
            var tqs = J.GetList(currentChar, "turn_questions");
            if (tqs.Count > 0)
            {
                q = J.Dict(tqs[turnCount % tqs.Count]);
                turned = true;
            }
        }
        activeQuestion = q;
        // v62: 場面Bではセリフ欄が消えるため、質問を下段上端の1行に残す
        if (questionLabel != null)
        {
            string qtext = J.GetStr(currentChar, "name") + "「" + J.GetStr(q, "text") + "」";
            questionLabel.fontSize = FitFontForBox(qtext, 17, 12, S.referenceWidth - 80, 28f);
            questionLabel.text = WrapText(qtext, questionLabel.fontSize, S.referenceWidth - 80);
        }
        if (hintLabel != null) hintLabel.text = "ⓘ 単語を選んで、自由に文章を作りましょう！";
        personalityLabel.gameObject.SetActive(false);
        askGroup.SetActive(true);
        LayoutFrame(true, true);
        SetSpeaker(true);
        if (turned) personalityLabel.text = "（転換の言葉で、話題がふわりと変わった）";
        ShowDialogue("「" + J.GetStr(q, "text") + "」", J.GetStr(currentChar, "name"));
        nextButton.gameObject.SetActive(false);
        speakButton.interactable = true;
        SetFittedText(resultLabel, "単語を選んで文章を作りましょう。時間切れは無言 (-10) です。", 13, 10);
        timeLeft = timeLimit;
        UpdateTimerUi();
        activeCategory = "__rec";
        palettePage = 0;
        BuildPalette(OfferedWords(activeQuestion));
        RefreshSentence();
    }

    private Dictionary<string, Dictionary<string, object>> OfferedWords(Dictionary<string, object> q)
    {
        var offered = new Dictionary<string, Dictionary<string, object>>();
        var wantTags = new HashSet<string>();
        foreach (var tag in J.List(J.Get(currentChar, "liked_tags"))) wantTags.Add(J.Str(tag));
        foreach (var tag in J.List(J.Get(q, "topic_tags"))) wantTags.Add(J.Str(tag));
        var likedWords = J.StrList(J.Get(currentChar, "liked_words"));
        var quirky = new List<Dictionary<string, object>>();
        var basics = new List<string> { "好き", "嫌い", "あなた", "一緒に", "とても" };
        foreach (var wo in J.GetList(dataWords, "words"))
        {
            var w = J.Dict(wo);
            string cat = J.GetStr(w, "category");
            string text = J.GetStr(w, "text");
            bool hit = false;
            if (cat == "affirm" || cat == "negate" || cat == "ending") hit = true;
            if (likedWords.Contains(text)) hit = true;
            if (basics.Contains(text)) hit = true;
            foreach (var tag in J.List(J.Get(w, "tags")))
            {
                string tg = J.Str(tag);
                if (wantTags.Contains(tg) || tg == "turn") hit = true;
                if (tg == "particle") hit = true; // 助詞はいつでも使えるように提示する
            }
            if (hit) offered[text] = w;
            else quirky.Add(w);
        }
        Shuffle(quirky);
        for (int i = 0; i < Math.Min(8, quirky.Count); i++)
            offered[J.GetStr(quirky[i], "text")] = quirky[i];
        return offered;
    }

    private void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            T tmp = list[i];
            list[i] = list[j];
            list[j] = tmp;
        }
    }

    // v11: 単語は散らばさず、カテゴリー別タブ＋整列グリッドで提示する
    private void BuildPalette(Dictionary<string, Dictionary<string, object>> offered)
    {
        paletteGroups.Clear();
        foreach (var w in offered.Values)
        {
            string cat = J.GetStr(w, "category");
            List<Dictionary<string, object>> list;
            if (!paletteGroups.TryGetValue(cat, out list))
            {
                list = new List<Dictionary<string, object>>();
                paletteGroups[cat] = list;
            }
            list.Add(w);
        }
        // おすすめ（案3）: この質問の話題に合う内容語→彼女の好きな話題の内容語→文の基本語。
        // 1ページ（24語）に収まる量にして、探す手間をなくす
        paletteRecommended.Clear();
        {
            var recAdded = new HashSet<string>();
            var byText = new Dictionary<string, Dictionary<string, object>>();
            foreach (var wo in J.GetList(dataWords, "words"))
            {
                var w = J.Dict(wo);
                string t = J.GetStr(w, "text");
                if (t != "" && !byText.ContainsKey(t)) byText[t] = w;
            }
            var q = activeQuestion ?? new Dictionary<string, object>();
            var topicTags = new HashSet<string>();
            foreach (var t in J.List(J.Get(q, "topic_tags"))) topicTags.Add(J.Str(t));
            var likedTags = new HashSet<string>();
            foreach (var t in J.List(J.Get(currentChar, "liked_tags"))) likedTags.Add(J.Str(t));
            // 優先順: 話題の内容語（最大8語）→ 文の基本語 → 好きな話題の内容語。
            // 基本語13語が上限24語で切れないよう、話題の内容語に枠を設ける
            int topicAdded = 0;
            foreach (var tagSet in new List<HashSet<string>> { topicTags, null, likedTags })
            {
                if (tagSet == null)
                {
                    var basics0 = new List<string> { "はい", "もちろん", "いいえ", "あなた", "私", "は", "が", "を", "とても", "な", "です", "ます", "ですね" };
                    foreach (var bt in basics0)
                    {
                        Dictionary<string, object> bw;
                        if (byText.TryGetValue(bt, out bw) && !recAdded.Contains(bt))
                        {
                            paletteRecommended.Add(bw);
                            recAdded.Add(bt);
                        }
                    }
                    continue;
                }
                foreach (var wo in J.GetList(dataWords, "words"))
                {
                    var w = J.Dict(wo);
                    string cat = J.GetStr(w, "category");
                    if (cat != "target" && cat != "emotion" && cat != "action") continue;
                    string text = J.GetStr(w, "text");
                    if (recAdded.Contains(text)) continue;
                    bool hit = false;
                    foreach (var tg in J.List(J.Get(w, "tags"))) if (tagSet.Contains(J.Str(tg))) { hit = true; break; }
                    if (hit)
                    {
                        if (tagSet == topicTags)
                        {
                            if (topicAdded >= 8) continue;
                            topicAdded++;
                        }
                        paletteRecommended.Add(w);
                        recAdded.Add(text);
                    }
                }
            }
            if (paletteRecommended.Count > 24)
                paletteRecommended.RemoveRange(24, paletteRecommended.Count - 24);
        }

        // タブは words.json の categories の順に並べる
        var catOrder = new List<string>();
        var catLabels = new Dictionary<string, string>();
        foreach (var co in J.GetList(dataWords, "categories"))
        {
            var c = J.Dict(co);
            string id = J.GetStr(c, "id");
            catOrder.Add(id);
            catLabels[id] = J.GetStr(c, "label", id);
        }
        foreach (var cat in paletteGroups.Keys)
            if (!catOrder.Contains(cat)) catOrder.Add(cat);
        paletteCatOrder.Clear();
        paletteCatOrder.AddRange(catOrder);

        // タブ: すべて / お気に入り / カテゴリー別
        var tabDefs = new List<KeyValuePair<string, string>>();
        tabDefs.Add(new KeyValuePair<string, string>("__rec", "おすすめ"));
        tabDefs.Add(new KeyValuePair<string, string>("__all", "すべて"));
        tabDefs.Add(new KeyValuePair<string, string>("__fav", "★ お気に入り"));
        foreach (var cat in catOrder)
        {
            List<Dictionary<string, object>> list;
            if (!paletteGroups.TryGetValue(cat, out list) || list.Count == 0) continue;
            string label;
            if (!catLabels.TryGetValue(cat, out label)) label = cat;
            tabDefs.Add(new KeyValuePair<string, string>(cat, label));
        }
        for (int i = tabsArea.childCount - 1; i >= 0; i--)
            Destroy(tabsArea.GetChild(i).gameObject);
        tabButtons.Clear();
        float x = 0f, ty = 0f;
        foreach (var def in tabDefs)
        {
            string catId = def.Key;
            float tw = def.Value.Length * 18f + 28f;
            // タブが横に収まらない場合は2行目に折り返す（検索欄と重ねない）
            if (x > 0f && x + tw > S.tabAreaWidth) { x = 0f; ty += S.tabButtonHeight + 2f; } // v43
            var tab = MkButton(tabsArea, def.Value, S.tabFontSize, x, ty, tw, S.tabButtonHeight, () =>
            {
                activeCategory = catId;
                palettePage = 0;
                RefreshTabs();
                RenderPaletteGrid();
            });
            AttachHoverPop(tab, 1.03f, 1.015f, 0.15f); // v69: 密集ボタンはごく弱
            tabButtons.Add(new KeyValuePair<string, Button>(catId, tab));
            x += tw + 6f;
        }
        if (activeCategory == "" ||
            (activeCategory != "__rec" && activeCategory != "__all" && activeCategory != "__fav" && !paletteGroups.ContainsKey(activeCategory)))
            activeCategory = "__rec";
        RefreshTabs();
        RenderPaletteGrid();
    }

    private void RefreshTabs()
    {
        foreach (var kv in tabButtons)
        {
            var img = kv.Value.GetComponent<Image>();
            if (img == null) continue;
            bool active = kv.Key == activeCategory;
            // v26: タブも白背景＋黒文字にする。選択中だけ淡い緑で示す。
            img.color = active
                ? new Color(0.78f, 0.90f, 0.80f, 1f)
                : new Color(1f, 1f, 1f, 1f);
            var lab = kv.Value.GetComponentInChildren<Text>();
            if (lab != null) lab.color = active
                ? new Color(0.16f, 0.35f, 0.20f, 1f)
                : new Color(0.25f, 0.22f, 0.18f, 1f);
        }
    }

    private void ChangePalettePage(int dir)
    {
        palettePage += dir;
        RenderPaletteGrid();
    }

    private void RenderPaletteGrid()
    {
        for (int i = paletteArea.childCount - 1; i >= 0; i--)
            Destroy(paletteArea.GetChild(i).gameObject);
        List<Dictionary<string, object>> items;
        if (!string.IsNullOrEmpty(searchText))
        {
            // 検索中は全単語から部分一致で探す
            items = new List<Dictionary<string, object>>();
            // 言い換え提案: 表記・読みが近い単語を先に並べる（そのまま使える候補）
            var seenTexts = new HashSet<string>();
            foreach (var sw in WordSegmenter.Suggest(searchText, J.GetList(dataWords, "words"), 8))
            {
                items.Add(sw);
                seenTexts.Add(J.GetStr(sw, "text"));
            }
            foreach (var wo in J.GetList(dataWords, "words"))
            {
                var w = J.Dict(wo);
                if (seenTexts.Contains(J.GetStr(w, "text"))) continue;
                if (J.GetStr(w, "text").Contains(searchText) || J.GetStr(w, "reading").Contains(searchText)) items.Add(w);
            }
        }
        else if (activeCategory == "__rec")
        {
            items = new List<Dictionary<string, object>>(paletteRecommended);
        }
        else if (activeCategory == "__all")
        {
            items = new List<Dictionary<string, object>>();
            foreach (var cat in paletteCatOrder)
            {
                List<Dictionary<string, object>> l;
                if (paletteGroups.TryGetValue(cat, out l)) items.AddRange(l);
            }
        }
        else if (activeCategory == "__fav")
        {
            // お気に入りは、今回提示されていない単語からも選べる
            items = new List<Dictionary<string, object>>();
            foreach (var wo in J.GetList(dataWords, "words"))
            {
                var w = J.Dict(wo);
                if (favoriteWords.Contains(J.GetStr(w, "text"))) items.Add(w);
            }
        }
        else if (!paletteGroups.TryGetValue(activeCategory, out items)) return;
        // 1ページは最大18語（6列×3行）。v40で検索バーを最上段に置いたぶん行数を
        // 4→3にし、単語ボタンと文字の大きさは従来通り保つ。超えた分はページ送りで表示する。
        int pageSize = S.paletteColumns * S.paletteRows; // v43: UiSettings（初期値 6列×3行 = 18）
        int pageCount = Mathf.Max(1, Mathf.CeilToInt(items.Count / (float)pageSize));
        palettePage = Mathf.Clamp(palettePage, 0, pageCount - 1);
        if (palettePageLabel != null)
            palettePageLabel.text = items.Count == 0 ? "—" : (palettePage + 1) + " / " + pageCount;
        items = items.GetRange(palettePage * pageSize, Mathf.Min(pageSize, items.Count - palettePage * pageSize));
        var catColors = new Dictionary<string, string>();
        foreach (var co in J.GetList(dataWords, "categories"))
        {
            var c = J.Dict(co);
            catColors[J.GetStr(c, "id")] = J.GetStr(c, "color", "#ffffff");
        }
        // 文章に選ばれている単語は、パレット側でも色を変えて示す
        var selectedCounts = new Dictionary<string, int>();
        foreach (var tok in selected)
        {
            string tt = J.GetStr(tok, "text");
            int cc;
            selectedCounts.TryGetValue(tt, out cc);
            selectedCounts[tt] = cc + 1;
        }
        paletteButtons.Clear();
        int n = items.Count;
        int cols = n <= 2 ? Math.Max(1, n) : (n <= 6 ? 3 : S.paletteColumns); // v43
        int rows = Mathf.Max(1, Mathf.CeilToInt(n / (float)cols));
        var paSize = ((RectTransform)paletteArea).sizeDelta;
        float cellW = paSize.x / cols;
        float cellH = Mathf.Min(44f, paSize.y / rows);
        float bh = Mathf.Max(24f, cellH - 6f);
        int wordFont = bh >= 36f ? 20 : (bh >= 28f ? 17 : S.wordButtonFontSize); // v43
        // ボタン幅は全てそろえ、間隔を均一にする
        float bw = Mathf.Min(cellW - 10f, 300f);
        for (int idx = 0; idx < n; idx++)
        {
            var w = items[idx];
            string text = J.GetStr(w, "text");
            string hex;
            if (!catColors.TryGetValue(J.GetStr(w, "category"), out hex)) hex = "#ffffff";
            Color catCol = HexColor(hex, Color.white);
            int selCount;
            selectedCounts.TryGetValue(text, out selCount);
            var token = w;
            var b = MkButton(paletteArea, text, wordFont, 0, 0, 60, 34, () => AddWord(token));
            AttachHoverPop(b, 1.03f, 1.015f, 0.15f); // v69: 星には付けない（親と二重に膨らむため）
            paletteButtons.Add(new KeyValuePair<string, Button>(text, b));
            var img = b.GetComponent<Image>();
            // v26: 単語ボタンは白背景＋黒文字にする。選ばれている単語は淡い緑で示す。
            // （v25の紺背景＋白文字は「文字の背景が黒い」ように見えて重かったため）
            img.color = selCount > 0 ? new Color(0.78f, 0.90f, 0.80f, 1f) : new Color(1f, 1f, 1f, 1f);
            var label = b.GetComponentInChildren<Text>();
            label.color = new Color(0.22f, 0.18f, 0.14f, 1f);
            if (selCount >= 2) label.text = text + " ×" + selCount;
            // v23: BestFitをやめ、文字量でフォントを決める。「×2」が入らない場合は回数表示を落とす
            label.resizeTextForBestFit = false;
            string labelText = label.text;
            int pf = FitFontForBox(labelText, wordFont, 11, bw - 30f, bh);
            if (LinesFor(labelText, pf, bw - 30f) * pf * 1.50f > bh) label.text = text; // v29
            label.fontSize = FitFontForBox(label.text, wordFont, 11, bw - 30f, bh);
            var rt = b.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(bw, bh);
            // 文字の領域は、左端の色帯と右端の星を避けた範囲にする
            label.rectTransform.sizeDelta = new Vector2(bw - 34f, bh);
            label.rectTransform.anchoredPosition = new Vector2(10f, 0f);
            float cx = (idx % cols) * cellW + (cellW - bw) / 2f;
            float cy = (idx / cols) * cellH + (cellH - bh) / 2f;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(cx + bw / 2f, -(cy + bh / 2f));
            // 左端の色帯でカテゴリーを示す
            var stripe = MkRect(b.transform, catCol, 0, 4, 5, bh - 8);
            stripe.raycastTarget = false;
            // 右端の星でお気に入りに登録/解除
            bool fav = favoriteWords.Contains(text);
            string wordText = text;
            float ss = Mathf.Min(26f, bh - 2f);
            var star = MkButton(b.transform, fav ? "★" : "☆", ss < 26f ? 11 : 14, bw - ss - 2f, (bh - ss) / 2f, ss, ss, () => ToggleFavorite(wordText));
            star.GetComponent<Image>().color = new Color(0, 0, 0, 0);
            var sl = star.GetComponentInChildren<Text>();
            if (sl != null) sl.color = fav ? new Color(0.75f, 0.55f, 0.10f) : new Color(0.45f, 0.45f, 0.50f); // v26: 白背景の上で見える濃い色に
        }
    }

    // 文章の選択状態を、パレットの単語ボタンの色・表示に反映する（再描画はしない）
    private void RefreshPaletteSelection()
    {
        if (paletteButtons.Count == 0) return;
        var counts = new Dictionary<string, int>();
        foreach (var tok in selected)
        {
            string tt = J.GetStr(tok, "text");
            int cc;
            counts.TryGetValue(tt, out cc);
            counts[tt] = cc + 1;
        }
        foreach (var kv in paletteButtons)
        {
            if (kv.Value == null) continue;
            int c;
            counts.TryGetValue(kv.Key, out c);
            var img = kv.Value.GetComponent<Image>();
            if (img != null)
                img.color = c > 0 ? new Color(0.78f, 0.90f, 0.80f, 1f) : new Color(1f, 1f, 1f, 1f); // v26: 白背景＋黒文字
            var lab = kv.Value.GetComponentInChildren<Text>();
            if (lab != null) { lab.text = c >= 2 ? kv.Key + " ×" + c : kv.Key; lab.color = new Color(0.22f, 0.18f, 0.14f, 1f); }
        }
    }

    private void ToggleFavorite(string text)
    {
        if (!favoriteWords.Add(text)) favoriteWords.Remove(text);
        SaveAffection();
        RenderPaletteGrid();
    }

    // v27: 選べる単語は12個まで。無制限だと発言プレビューが3行（13pxで約90文字）に
    // 収まらず「…」で切れ、チップもボタン列にはみ出す。12個あれば十分な長さの
    // 文章が作れる（平均4文字×12語＝48文字）。上限に達したら、それ以上は選べない。
    private const int MaxSelectedWords = 12;
    private void AddWord(Dictionary<string, object> token)
    {
        if (selected.Count >= MaxSelectedWords)
        {
            if (hintLabel != null) // v62: 評価カードは場面Bで消えるためヒント欄に出す
                hintLabel.text = "単語は12個までです。いらない単語はチップの × で消せます。";
            return;
        }
        selected.Add(new Dictionary<string, object>(token));
        selectedChip = selected.Count - 1;
        RefreshSentence();
    }

    private void ClearSelected()
    {
        selected.Clear();
        selectedChip = -1;
        RefreshSentence();
    }

    private void RefreshSentence()
    {
        RefreshPaletteSelection();
        if (selected.Count == 0)
        {
            for (int i = chipsGroup.childCount - 1; i >= 0; i--)
                Destroy(chipsGroup.GetChild(i).gameObject);
            sentenceLabel.text = "（まだ何も選んでいません）";
            LayoutSentence();
            return;
        }
        var parts = new List<string>();
        foreach (var w in selected) parts.Add(J.GetStr(w, "text"));
        sentenceLabel.text = "「" + string.Join("", parts) + "」";
        LayoutSentence();
        BuildChips(false);
    }

    // 選択中カードの描画。2行に収まらない場合は小型カードにして3行以内に収める（下のボタン類と重ねない）
    private void BuildChips(bool compact)
    {
        for (int i = chipsGroup.childCount - 1; i >= 0; i--)
            Destroy(chipsGroup.GetChild(i).gameObject);
        float chipH = compact ? 23f : 30f; // v62: チップ欄64pxに2行収める
        int font = compact ? 13 : 17;
        float pitch = compact ? 25f : 34f;
        float pad = compact ? 30f : 40f;
        float x = 0f, y = 0f;
        int row = 0;
        for (int i = 0; i < selected.Count; i++)
        {
            string text = J.GetStr(selected[i], "text");
            int idx = i;
            // カード本体を押すと選択（◀▶で並べ替え）、右端の × で削除
            var chip = MkButton(chipsGroup, text, font, x, y, 60, chipH, () => { selectedChip = idx; RefreshSentence(); });
            AttachHoverPop(chip, 1.03f, 1.015f, 0.15f); // v69: ×には付けない（親と二重に膨らむため）
            var label = chip.GetComponentInChildren<Text>();
            // v26: チップも白背景＋黒文字にする（暗い発言パネルの上で、白いチップがよく見える）
            if (label != null) label.color = new Color(0.22f, 0.18f, 0.14f, 1f);
            var chipImg = chip.GetComponent<Image>();
            if (chipImg != null) chipImg.color = new Color(1f, 1f, 1f, 1f);
            float cw = Mathf.Max(label.preferredWidth + pad, text.Length * (font - 2) + pad);
            var rt = chip.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(cw, chipH);
            label.rectTransform.sizeDelta = new Vector2(cw, chipH);
            if (i == selectedChip)
            {
                if (chipImg != null) chipImg.color = new Color(0.78f, 0.90f, 0.80f, 1f);
            }
            float delSize = compact ? 19f : 26f;
            var del = MkButton(chip.transform, "×", compact ? 11 : 14, cw - delSize - 2f, (chipH - delSize) / 2f, delSize, delSize, () =>
            {
                selected.RemoveAt(idx);
                if (selectedChip >= selected.Count) selectedChip = selected.Count - 1;
                RefreshSentence();
            });
            del.GetComponent<Image>().color = new Color(0, 0, 0, 0);
            var dl = del.GetComponentInChildren<Text>();
            if (dl != null) dl.color = new Color(0.40f, 0.38f, 0.35f); // v26: 白いチップの上で見える濃い色に
            x += cw + 6f;
            if (x > S.chipsAreaWidth && i + 1 < selected.Count) // v43
            {
                x = 0f;
                y += pitch;
                row++;
            }
        }
        if (!compact && row >= 2) BuildChips(true);
    }

    private void MoveChip(int dir)
    {
        if (selectedChip < 0) return;
        int j = selectedChip + dir;
        if (j < 0 || j >= selected.Count) return;
        var tmp = selected[selectedChip];
        selected[selectedChip] = selected[j];
        selected[j] = tmp;
        selectedChip = j;
        RefreshSentence();
    }

    private void DeleteChip()
    {
        if (selectedChip < 0 || selectedChip >= selected.Count) return;
        selected.RemoveAt(selectedChip);
        if (selectedChip >= selected.Count) selectedChip = selected.Count - 1;
        RefreshSentence();
    }

    private void UndoLast()
    {
        if (selected.Count == 0) return;
        selected.RemoveAt(selected.Count - 1);
        if (selectedChip >= selected.Count) selectedChip = selected.Count - 1;
        RefreshSentence();
    }

    // ---------- 会話システム試作（2026-12-18） ----------
    // 浮かぶ言葉: 質問の話題・彼女の好きな話題に合う内容語を中心に5個。
    // 警戒が高いときは「ごめん」を混ぜ、修復の入口を見せる。
    private void BuildFocusFloatingWords(Dictionary<string, object> q)
    {
        var offered = OfferedWords(q);
        var cands = new List<Dictionary<string, object>>();
        foreach (var w in offered.Values)
        {
            string cat = J.GetStr(w, "category");
            if (cat == "connect" || cat == "ending") continue; // 助詞・語尾は浮かべない
            cands.Add(w);
        }
        Shuffle(cands);
        // 話題タグ・好きな話題に合う語を前に寄せる
        var wantTags = new HashSet<string>();
        foreach (var tag in J.List(J.Get(currentChar, "liked_tags"))) wantTags.Add(J.Str(tag));
        foreach (var tag in J.List(J.Get(q, "topic_tags"))) wantTags.Add(J.Str(tag));
        cands.Sort((a, b) => FocusWordScore(b, wantTags).CompareTo(FocusWordScore(a, wantTags)));
        var picked = new List<string>();
        string cid = J.GetStr(currentChar, "id");
        if (GuardOf(cid) >= 65) picked.Add("ごめん");
        foreach (var w in cands)
        {
            if (picked.Count >= 5) break;
            string t = J.GetStr(w, "text");
            if (!picked.Contains(t)) picked.Add(t);
        }
        // 語尾は最後の1枠で選べるようにする（言い方の印象を選ぶ楽しみ）
        if (picked.Count >= 5) picked[4] = MoodOf(cid) >= 10 ? "ですね" : "です";
        else picked.Add("です");
        for (int i = 0; i < focusWordButtons.Count; i++)
        {
            string t = i < picked.Count ? picked[i] : "";
            focusWordTexts[i] = t;
            var cap = focusWordButtons[i].GetComponentInChildren<Text>();
            if (cap != null) cap.text = t;
        }
    }

    private int FocusWordScore(Dictionary<string, object> w, HashSet<string> wantTags)
    {
        int score = 0;
        foreach (var tag in J.List(J.Get(w, "tags")))
            if (wantTags.Contains(J.Str(tag))) score += 2;
        if (J.StrList(J.Get(currentChar, "liked_words")).Contains(J.GetStr(w, "text"))) score += 3;
        return score;
    }

    private Dictionary<string, object> FocusWordToken(string text)
    {
        Dictionary<string, object> w;
        if (wordsByText.TryGetValue(text, out w)) return w;
        var nw = new Dictionary<string, object>();
        nw["text"] = text;
        nw["category"] = text == "ごめん" ? "emotion" : "target";
        nw["tags"] = new List<object>();
        return nw;
    }

    // 浮かぶ言葉を選ぶ: セリフに入り、内容語の直後には助詞（が）が自動で付く。
    // 助詞はスクロールキーで付け替え・削除できる。選んだ言葉は関連語と入れ替わる。
    private void OnFocusWord(int idx)
    {
        if (phase != "ask" || idx < 0 || idx >= focusWordTexts.Count) return;
        string text = focusWordTexts[idx];
        if (text == "") return;
        var token = FocusWordToken(text);
        selected.Add(token);
        string cat = J.GetStr(token, "category");
        var wtags = J.List(J.Get(token, "tags"));
        bool noParticle = false;
        foreach (var tg in wtags) { string t = J.Str(tg); if (t == "greeting" || t == "apology" || t == "gratitude") noParticle = true; }
        bool needsParticle = (cat == "target" || cat == "emotion") && !noParticle;
        if (needsParticle)
        {
            var p = new Dictionary<string, object>(FocusWordToken("が"));
            selected.Add(p);
        }
        // 組み立て中の手応え: 好きな言葉で表情が緩み、嫌いな言葉で曇る
        if (J.StrList(J.Get(currentChar, "liked_words")).Contains(text)) SetExpression("joy");
        else if (J.StrList(J.Get(currentChar, "disliked_words")).Contains(text)) SetExpression("sad");
        // 選んだ枠は別の言葉と入れ替える（連想で文が育つ感覚）
        var offered = OfferedWords(activeQuestion);
        var pool = new List<string>();
        foreach (var w in offered.Values)
        {
            string c = J.GetStr(w, "category");
            if (c == "connect" || c == "ending") continue;
            string t = J.GetStr(w, "text");
            if (!focusWordTexts.Contains(t)) pool.Add(t);
        }
        Shuffle(pool);
        focusWordTexts[idx] = pool.Count > 0 ? pool[0] : "";
        var cap = focusWordButtons[idx].GetComponentInChildren<Text>();
        if (cap != null) cap.text = focusWordTexts[idx];
        RefreshFocusPlayerLine();
        LayoutBubble();
    }

    // 文末トークンの位置（なければ-1）。
    private int FocusEndingIndex()
    {
        for (int i = selected.Count - 1; i >= 0; i--)
            if (J.GetStr(selected[i], "category") == "ending") return i;
        return -1;
    }

    // スクロールキー: 助詞（は→が→を→に→も→なし）または文末（です→ます→ですね→だよ→ね→よ→か→なし）を回す。
    private void CycleFocusParticle(int dir)
    {
        if (focusScrollEnding)
        {
            int ei = FocusEndingIndex();
            if (ei < 0)
            {
                var et = new Dictionary<string, object>();
                et["text"] = FocusEndings[0];
                et["category"] = "ending";
                et["tags"] = new List<object>();
                selected.Add(et);
                RefreshFocusPlayerLine();
                LayoutBubble();
                return;
            }
            string ecur = J.GetStr(selected[ei], "text");
            int eci = Array.IndexOf(FocusEndings, ecur);
            if (eci < 0) eci = 0;
            int eni = eci + dir;
            if (eni < 0) eni = FocusEndings.Length - 1;
            if (eni >= FocusEndings.Length) eni = 0;
            var etoken = new Dictionary<string, object>();
            etoken["text"] = FocusEndings[eni];
            etoken["category"] = "ending";
            etoken["tags"] = new List<object>();
            selected[ei] = etoken;
            RefreshFocusPlayerLine();
            LayoutBubble();
            return;
        }
        int pi = FocusParticleIndex();
        if (pi < 0)
        {
            // 助詞がないときは文末の追加として扱う（言葉を選ぶ前でもスクロールで付く）
            focusScrollEnding = true;
            CycleFocusParticle(dir);
            return;
        }
        string cur = J.GetStr(selected[pi], "text");
        int ci = Array.IndexOf(FocusParticles, cur);
        if (ci < 0) ci = 1;
        int ni = ci + dir;
        if (ni < 0) ni = FocusParticles.Length - 1;
        if (ni >= FocusParticles.Length) ni = 0;
        string next = FocusParticles[ni];
        var token = new Dictionary<string, object>();
        token["text"] = next;
        token["category"] = "connect";
        token["tags"] = new List<object> { "particle" };
        selected[pi] = token;
        RefreshFocusPlayerLine();
        LayoutBubble();
    }

    private void OnFocusSpeak()
    {
        if (phase != "ask") return;
        // （なし）の助詞トークンは評価前に取り除く
        selected.RemoveAll(t => J.GetStr(t, "text") == "");
        if (selected.Count == 0)
        {
            // 無言も選択肢: 沈黙として評価する（タイマーはない）
            DoSpeak(false);
            return;
        }
        DoSpeak(false);
    }

    // 発言直後のクリックで彼女の反応を出す。
    private void ShowFocusReaction()
    {
        phase = "reaction";
        SetExpression(pendingReactionExpr);
        personalityLabel.text = pendingReactionThought;
        ShowStoryBox();
        SetSpeaker(true);
        ShowDialogue("「" + pendingReactionText + "」", J.GetStr(currentChar, "name"));
        selected.Clear();
        if (nextButton != null) nextButton.gameObject.SetActive(false);
        ApplyBandLayout();
        LayoutBubble();
        RefreshCharPanel();
    }

    private string FocusReactionExpression(string key, string rkey)
    {
        if (rkey == "confused" || rkey == "offtopic" || rkey == "clarify") return "neutral";
        if (rkey == "absurd" || rkey == "brief") return "joy";
        if (rkey == "minimal") return "neutral";
        if (key == "great") return "fun";
        if (key == "good") return "joy";
        if (key == "bad") return "sad";
        if (key == "terrible") return "angry";
        return "default";
    }

    // 状態更新: 1回で態度が一変しない幅。謝罪は警戒を下げるが連発は効かなくなる。
    private void UpdateFocusState(string cid, string key, string rkey, int delta)
    {
        int mood = MoodOf(cid);
        int guard = GuardOf(cid);
        int interest = InterestOf(cid);
        bool apologized = false;
        foreach (var t in selected)
        {
            string tx = J.GetStr(t, "text");
            if (tx == "ごめん" || tx == "ごめんなさい" || tx == "すみません") apologized = true;
        }
        if (apologized)
        {
            apologyStreak++;
            int relief = apologyStreak == 1 ? 14 : apologyStreak == 2 ? 7 : 2;
            guard -= relief;
            mood += 4;
        }
        else apologyStreak = 0;
        if (key == "great") { mood += 10; guard -= 8; interest += 8; }
        else if (key == "good") { mood += 6; guard -= 5; interest += 5; }
        else if (key == "bad") { mood -= 8; guard += 10; interest -= 3; }
        else if (key == "terrible") { mood -= 14; guard += 18; interest -= 6; }
        else if (rkey == "absurd") { mood += 5; interest += 10; }
        else if (rkey == "confused" || rkey == "clarify") { guard += 3; interest += 2; }
        else if (rkey == "offtopic") { interest -= 6; guard += 2; }
        else if (rkey == "minimal") { guard -= 2; interest -= 4; }
        charMood[cid] = Mathf.Clamp(mood, -50, 50);
        charGuard[cid] = Mathf.Clamp(guard, 0, 100);
        charInterest[cid] = Mathf.Clamp(interest, 0, 100);
        SaveAffection();
    }

    // 心の声: 状態と反応で文体が変わる。警戒が高いと閉ざされ、
    // 関係が深まると本音に近づく。数値の代わりの手がかり。
    private string FocusInnerVoice(string kind)
    {
        string cid = J.GetStr(currentChar, "id");
        int guard = GuardOf(cid);
        int mood = MoodOf(cid);
        int aff = AffectionOf(cid);
        if (kind == "ask")
        {
            if (guard >= 75) return "（……）";
            if (guard >= 60) return "（何を考えているのか分からない…）";
            if (aff >= 40) return "（この人になら、話してもいいかな…）";
            if (mood >= 15) return "（今日はいい気分。何て答えてくれるかな）";
            if (mood <= -15) return "（今日は少し疲れてる…）";
            return "（どう答えるかな…）";
        }
        if (kind == "great" || kind == "good")
            return aff >= 40 ? "（もっと一緒にいたいな…）" : "（この人、悪い人じゃなさそう…）";
        if (kind == "bad" || kind == "terrible")
            return guard >= 70 ? "（やっぱり、そういう人なんだ…）" : "（そんなこと、言わないでほしかった…）";
        if (kind == "absurd") return "（えっ…？ ふふ、変な人）";
        if (kind == "confused" || kind == "clarify") return "（どういう意味だろう…）";
        if (kind == "offtopic") return "（話がずれてる…？）";
        if (kind == "minimal") return "（何か言ってくれるかな…）";
        if (kind == "brief") return "（短いけど、伝わった）";
        return "（……）";
    }

    private void DoSpeak(bool isTimeout)
    {
        if (phase != "ask") return;
        var res = Evaluator.Evaluate(selected, currentChar, activeQuestion, evalCfg);
        var ptexts = new List<string>();
        foreach (var tk in selected) ptexts.Add(J.GetStr(tk, "text"));
        LogLine("あなた", ptexts.Count > 0 ? "「" + string.Join("", ptexts) + "」" : "（無言）");
        string cid = J.GetStr(currentChar, "id");
        // v10: 助詞による文章解析（関係・解釈・理解度）。好感度とは独立に判定し、
        // 補正は解釈の内容に対してのみ小さく加える
        var ana = SentenceAnalyzer.Analyze(selected, currentChar, activeQuestion, evalCfg, AffectionOf(cid), res);
        // v47: 反応決定の純粋計算は ReactionResolver に共通化した
        // （データ編集ツールの評価シミュレータと同一の計算を使うため）。
        // ここでは結果を受け取ってステータスへ反映し、保存するだけ。
        var outcome = ReactionResolver.Resolve(selected, res, ana, AffectionOf(cid));
        int delta = outcome.delta;
        int affBefore = AffectionOf(cid); // v58: 表示用に変更前の実値を控える（クランプされるため現在値から逆算できない）
        affection[cid] = Mathf.Clamp(AffectionOf(cid) + delta, -20, 100);
        SaveAffection();
        turnCount++;
        phase = "reaction";
        string key = outcome.key;
        string unknownWord = outcome.unknownWord;
        string rkey = outcome.reactionKey;
        if (unknownWord != "") pendingTeachWord = unknownWord;
        // 表情は反応キーに連動させる
        if (rkey == "confused" || rkey == "offtopic" || rkey == "clarify") SetExpression("neutral");
        else if (rkey == "absurd") SetExpression("joy");
        else if (rkey == "brief") SetExpression("joy");
        else if (rkey == "minimal") SetExpression("neutral");
        else
        {
            string expr = "default";
            if (key == "great") expr = "fun";
            else if (key == "good") expr = "joy";
            else if (key == "bad") expr = "sad";
            else if (key == "terrible") expr = "angry";
            SetExpression(expr);
        }
        // 面白さ・信頼度の変化量も ReactionResolver が決める（好感度とは別の物差し）
        int funDelta = outcome.funDelta;
        int funBefore = FunOf(cid); // v58: 表示用に変更前の実値を控える
        fun[cid] = Mathf.Clamp(FunOf(cid) + funDelta, 0, 100);
        int trustDelta = outcome.trustDelta;
        int trustBefore = TrustOf(cid); // v58: 表示用に変更前の実値を控える
        trust[cid] = Mathf.Clamp(TrustOf(cid) + trustDelta, 0, 100);
        SaveAffection();
        // フェーズ制: 質問に紐づくフラグ（評価が届いたときだけ）と、リザルト用のラン統計
        if (phaseMode)
        {
            runAsks++;
            if (key == "great") runGreat++;
            else if (key == "good") runGood++;
            string fog = J.GetStr(activeBeat, "flag_on_good");
            bool reached = outcome.flagReached;
            if (fog != "" && reached) { SetFlag(cid, fog); SaveAffection(); }
        }
        var reactions = J.GetList(J.GetDict(currentChar, "reactions"), rkey);
        string reaction = reactions.Count > 0 ? J.Str(reactions[turnCount % reactions.Count], "……") : "……";
        if (ConversationFocus)
        {
            // 状態（気分・警戒・興味）を更新し、まずプレイヤーのセリフだけを見せる。
            // 彼女の反応は次のクリックで出す（会話の往復として見せるため）。
            UpdateFocusState(cid, key, rkey, delta);
            pendingReactionText = reaction;
            pendingReactionExpr = FocusReactionExpression(key, rkey);
            pendingReactionThought = FocusInnerVoice(rkey);
            phase = "player_spoke";
            LogLine("評価", "好感度 " + FormatStatChange(affBefore, AffectionOf(cid))
                + " ｜ 気分 " + MoodOf(cid) + " 警戒 " + GuardOf(cid) + " 興味 " + InterestOf(cid)
                + " ｜ 解析: " + ana.Summary());
            ApplyBandLayout();
            LayoutBubble();
            return;
        }
        ShowStoryBox();
        SetSpeaker(true);
        ShowDialogue("「" + reaction + "」", J.GetStr(currentChar, "name"));
        var reasons = res["reasons"] as List<string> ?? new List<string>();
        // v27: 評価カードの結果欄は 168x112（13pxで約66文字）しかないため、
        // 理由が5〜8個並ぶと「…」で切れてしまう。表示は先頭3件までにして、
        // 全文はバックログに残す（LogLine は全理由を出す）。
        var rparts = new List<string>();
        foreach (var r in reasons.GetRange(0, Mathf.Min(3, reasons.Count))) rparts.Add("・" + r);
        string head = "好感度 " + FormatStatChange(affBefore, AffectionOf(cid))
            + " ｜ 面白さ " + FormatStatChange(funBefore, FunOf(cid));
        if (isTimeout) head = "⏱ 時間切れで無言になってしまった… " + head;
        if (J.GetBool(res, "scene_change"))
        {
            pendingTurn = true;
            head += " / 転換の言葉で次の話題が変わりそうだ";
        }
        // v42: 評価見出しだけは吹き出しの性格欄に表示する（短い1〜3行で、重ならないよう
        // LayoutBubble が実際の行数で高さを決める）。表示するときだけ有効化する。
        personalityLabel.gameObject.SetActive(true);
        personalityLabel.text = head;
        LayoutBubble();
        if (evalAffValue != null)
        {
            evalAffValue.text = FormatStatChangeRich(affBefore, AffectionOf(cid)); // v58: 「変更前 → 現在（増減）」、増減だけ色分け
            evalFunValue.text = FormatStatChangeRich(funBefore, FunOf(cid));
            evalTrustValue.text = FormatStatChangeRich(trustBefore, TrustOf(cid));
            SetFittedText(resultLabel, string.Join(" ", rparts), 13, 10);
        }
        LogLine("評価", head + " " + string.Join(" ", rparts) + " ｜ 解析: " + ana.Summary());
        selected.Clear();
        selectedChip = -1;
        speakButton.interactable = false;
        nextButton.gameObject.SetActive(true);
        PortraitReact(delta);
        RefreshCharPanel();
        RefreshSentence();
    }

    private void SetExpression(string expr)
    {
        var exprs = J.GetDict(currentChar, "expressions");
        if (exprs.Count != 0)
        {
            string path = "";
            if (expr == "default") path = J.GetStr(currentChar, "portrait");
            else path = J.GetStr(exprs, expr);
            if (path != "")
            {
                var tex = LoadTex(path);
                if (tex != null) SetPortraitTex(tex);
            }
        }
        SetupBlink(expr);
    }

    // 瞬きフレームが登録されている表情なら、瞬きアニメーションを開始する
    private void SetupBlink(string expr)
    {
        StopBlink();
        var blink = J.GetDict(currentChar, "blink");
        if (blink.Count == 0) return;
        var sets = J.GetList(blink, expr);
        if (sets.Count == 0) return;
        var set = sets[UnityEngine.Random.Range(0, sets.Count)] as System.Collections.Generic.List<object>;
        if (set == null) return;
        var frames = new System.Collections.Generic.List<Texture2D>();
        foreach (var o in set)
        {
            string fp = o as string;
            if (fp == null || fp == "") continue;
            var t = LoadTex(fp);
            if (t != null) frames.Add(t);
        }
        if (frames.Count < 2) return;
        blinkFrames = frames;
        blinkWait = UnityEngine.Random.Range(1.0f, 2.4f);
        SetPortraitTex(frames[0]);
    }

    private void StopBlink()
    {
        blinkFrames = null;
        blinkIndex = -1;
        blinkTimer = 0f;
    }

    // 瞬きの進行: しばらく目を開けて待ち、フレーム列を1回再生して、また待つ
    private void TickBlink()
    {
        if (blinkFrames == null || portraitImg == null) return;
        blinkTimer += Time.deltaTime;
        if (blinkIndex < 0)
        {
            if (blinkTimer >= blinkWait)
            {
                blinkTimer = 0f;
                blinkIndex = 1;
                portraitImg.texture = blinkFrames[blinkIndex];
            }
        }
        else if (blinkTimer >= 0.11f)
        {
            blinkTimer = 0f;
            blinkIndex++;
            if (blinkIndex >= blinkFrames.Count)
            {
                blinkIndex = -1;
                portraitImg.texture = blinkFrames[0];
                blinkWait = UnityEngine.Random.Range(2.2f, 4.6f);
            }
            else portraitImg.texture = blinkFrames[blinkIndex];
        }
    }

    private void PortraitReact(int delta)
    {
        if (portraitAnim != null) StopCoroutine(portraitAnim);
        portraitAnim = StartCoroutine(PortraitAnim(delta));
    }

    private IEnumerator PortraitAnim(int delta)
    {
        var rt = portraitImg.rectTransform;
        float t = 0f;
        if (delta >= 1)
        {
            rt.localScale = new Vector3(1.04f, 1.04f, 1f);
            while (t < 1f)
            {
                t += Time.deltaTime / 0.35f;
                float s = Mathf.Lerp(1.04f, 1f, Mathf.Clamp01(t));
                rt.localScale = new Vector3(s, s, 1f);
                yield return null;
            }
            rt.localScale = Vector3.one;
        }
        else
        {
            rt.anchoredPosition = new Vector2(0, -6);
            while (t < 1f)
            {
                t += Time.deltaTime / 0.35f;
                rt.anchoredPosition = new Vector2(0, Mathf.Lerp(-6f, 0f, Mathf.Clamp01(t)));
                yield return null;
            }
            rt.anchoredPosition = Vector2.zero;
        }
        portraitAnim = null;
    }
}
