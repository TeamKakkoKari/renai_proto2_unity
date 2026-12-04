using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// v55: UI調整ツールの PNG 出力。IMGUI のプレビュー描画はテクスチャへ直接
// 焼けないため、一時的な描画専用シーンに uGUI の Canvas（ScreenSpaceCamera）
// とカメラを構築し、UiSettingsWindow と同じ矩形計算（ComputePvParts /
// PreviewBubbleLayout / PreviewSentenceHeight）と実物素材（背景・立ち絵・
// 角丸パネル・実フォント・サンプル文）でゲーム画面を組み立てて、
// RenderTexture へ描画 → ReadPixels → EncodeToPNG で保存する。
// 対象はゲーム画面部分だけで、編集用表示（選択枠・ハンドル・グリッド・
// 比較の破線枠・部品名の注記ラベル）は含めない。
// 一時シーンは Additive で作り、作業後は必ず閉じる（開いているシーンは
// 汚さない）。描画対象は専用レイヤー（31）に集め、カメラのカリングマスクで
// そのレイヤーだけを映すため、開いているシーンの物体は映り込まない。
// 素材が無い場合はプレビューと同じ単色フォールバックで描く。
// 後片付けは try/finally で保証する。
public static class UiPngExporter
{
    private const int ExportLayer = 31;

    // Sprite.Create で作ったスプライトはシーン破棄では消えないため、後で破棄する。
    private static List<Sprite> createdSprites;

    // 成功したら true、失敗したら false を返し、error に理由を入れる。
    public static bool Export(UiSettingsWindow window, UiSettings s, Font font,
        Texture2D bgTex, Texture2D portraitTex, Texture2D panelTex,
        float resW, float resH, string path, out string error)
    {
        error = null;
        if (window == null || s == null)
        {
            error = "設定が読み込まれていません。";
            return false;
        }
        int w = Mathf.Max(16, Mathf.RoundToInt(resW));
        int h = Mathf.Max(16, Mathf.RoundToInt(resH));
        Scene prevActive = SceneManager.GetActiveScene();
        Scene tempScene = default(Scene);
        bool tempCreated = false;
        RenderTexture rt = null;
        Texture2D shot = null;
        createdSprites = new List<Sprite>();
        try
        {
            tempScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            tempCreated = true;

            rt = new RenderTexture(w, h, 24);

            var camGo = new GameObject("UiPngCamera");
            camGo.layer = ExportLayer;
            SceneManager.MoveGameObjectToScene(camGo, tempScene);
            camGo.transform.position = new Vector3(5000f, 5000f, -10f);
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.cullingMask = 1 << ExportLayer;
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane = 100f;
            cam.aspect = w / (float)h;
            cam.targetTexture = rt;

            var canvasGo = new GameObject("UiPngCanvas");
            canvasGo.layer = ExportLayer;
            SceneManager.MoveGameObjectToScene(canvasGo, tempScene);
            // RectTransform を先に付ける（Canvas の土台として確実に持たせるため）
            var root = canvasGo.AddComponent<RectTransform>();
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 10f;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = 1f;

            BuildScreen(window, s, font, bgTex, portraitTex, panelTex, resW, resH, root);

            Canvas.ForceUpdateCanvases();
            cam.Render();

            var prevRt = RenderTexture.active;
            RenderTexture.active = rt;
            try
            {
                shot = new Texture2D(w, h, TextureFormat.RGBA32, false);
                shot.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                shot.Apply();
            }
            finally { RenderTexture.active = prevRt; }

            File.WriteAllBytes(path, shot.EncodeToPNG());
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
        finally
        {
            if (shot != null) UnityEngine.Object.DestroyImmediate(shot);
            if (createdSprites != null)
            {
                foreach (var sp in createdSprites)
                    if (sp != null) UnityEngine.Object.DestroyImmediate(sp);
                createdSprites = null;
            }
            if (rt != null)
            {
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
            if (tempCreated && tempScene.IsValid())
                EditorSceneManager.CloseScene(tempScene, true);
            if (prevActive.IsValid())
                SceneManager.SetActiveScene(prevActive);
        }
    }

    // プレビュー（DrawPvPart 群）と同じ組み立てで、uGUI の部品を並べる。
    // 座標はプレビュー解像度空間（左上原点・下方向が +Y）で統一する。
    private static void BuildScreen(UiSettingsWindow window, UiSettings s, Font font,
        Texture2D bgTex, Texture2D portraitTex, Texture2D panelTex,
        float resW, float resH, RectTransform root)
    {
        float refW = Mathf.Max(100f, s.referenceWidth), refH = Mathf.Max(100f, s.referenceHeight);
        float sx = resW / refW, sy = resH / refH, fs = Mathf.Min(sx, sy);
        var ink = new Color(0.22f, 0.18f, 0.14f);
        var white = new Color(0.96f, 0.96f, 0.96f);
        var parts = window.ComputePvParts(s, resW, resH);

        // 背景
        if (bgTex != null) Raw(root, "Background", new Rect(0f, 0f, resW, resH), bgTex);
        else Solid(root, "Background", new Rect(0f, 0f, resW, resH), new Color(0.66f, 0.78f, 0.90f));

        foreach (var p in parts)
        {
            switch (p.partIndex)
            {
                case 1: BuildPortrait(s, portraitTex, p, sx, sy, root); break;
                case 2: BuildTopBar(s, font, panelTex, p, sx, sy, fs, white, root); break;
                case 4: BuildPalette(s, font, panelTex, p, sx, sy, fs, ink, root); break;
                case 5: BuildEval(s, font, panelTex, p, sy, fs, ink, root); break;
                case 3: BuildAsk(s, font, panelTex, p, sx, sy, fs, white, root); break;
                case 0: BuildBubble(s, font, panelTex, p, sx, sy, fs, ink, white, root); break;
            }
        }
    }

    private static void BuildPortrait(UiSettings s, Texture2D portraitTex,
        UiSettingsWindow.PvPart p, float sx, float sy, RectTransform root)
    {
        if (portraitTex != null)
        {
            // プレビュー（DrawPvPortrait）と同じ: 幅上限と枠の高さで縮小し、枠の中央に置く
            float ts = Mathf.Min(s.portraitMaxWidth / portraitTex.width, s.portraitHeight / portraitTex.height);
            float dw = portraitTex.width * ts * sx, dh = portraitTex.height * ts * sy;
            var tr = new Rect(p.rect.x + (p.rect.width - dw) * 0.5f,
                p.rect.y + (p.rect.height - dh) * 0.5f, dw, dh);
            Raw(root, "Portrait", tr, portraitTex);
        }
        else
        {
            Solid(root, "Portrait", p.rect, new Color(0.87f, 0.80f, 0.93f));
        }
    }

    private static void BuildTopBar(UiSettings s, Font font, Texture2D panelTex,
        UiSettingsWindow.PvPart p, float sx, float sy, float fs, Color white, RectTransform root)
    {
        Panel(root, "TopBand", p.rect,
            UiSettingsWindow.PvPanelColor(s.topBarPanelColorOverride, s.topBarPanelColor,
                new Color(0.05f, 0.06f, 0.12f, 0.95f)),
            panelTex, s.topBarHeight);
        Label(root, "GameTitle", new Rect(148f * sx, 14f * sy, 420f * sx, 26f * sy),
            "ことばを紡ぐ恋愛シミュレーション", Mathf.RoundToInt(18f * fs), white, font,
            TextAnchor.UpperLeft, false);
        var mapRect = new Rect(16f * sx, 16f * sy, 120f * sx, 40f * sy);
        Panel(root, "MapButton", mapRect, new Color(0.96f, 0.96f, 0.96f), panelTex, 40f);
        Label(root, "MapLabel", mapRect, "マップ", Mathf.RoundToInt(15f * fs),
            new Color(0.22f, 0.18f, 0.14f), font, TextAnchor.MiddleCenter, false);
        BuildPill(s, font, panelTex, 588f, "好感度", sx, sy, fs, white, root);
        BuildPill(s, font, panelTex, 836f, "面白さ", sx, sy, fs, white, root);
        var memRect = new Rect(1084f * sx, 8f * sy, 96f * sx, 40f * sy);
        Panel(root, "MemoryButton", memRect, new Color(0.96f, 0.96f, 0.96f), panelTex, 40f);
        Label(root, "MemoryLabel", memRect, "思い出", Mathf.RoundToInt(15f * fs),
            new Color(0.22f, 0.18f, 0.14f), font, TextAnchor.MiddleCenter, false);
    }

    private static void BuildPill(UiSettings s, Font font, Texture2D panelTex, float designX,
        string label, float sx, float sy, float fs, Color white, RectTransform root)
    {
        var r = new Rect(designX * sx, 8f * sy, s.statusPillWidth * sx, s.statusPillHeight * sy);
        Panel(root, "Pill", r, new Color(0.08f, 0.08f, 0.14f, 0.88f), panelTex, s.statusPillHeight);
        Label(root, "PillLabel", new Rect(r.x + 10f * sx, r.y + 6f * sy, r.width - 20f * sx, 20f * sy),
            label, Mathf.RoundToInt(s.statusFontSize * fs), white, font, TextAnchor.UpperLeft, false);
        var barBg = new Rect(r.x + 10f * sx, r.y + 30f * sy, r.width - 20f * sx, 6f * sy);
        Solid(root, "PillBarBg", barBg, new Color(0f, 0f, 0f, 0.45f));
        Solid(root, "PillBarFill", new Rect(barBg.x, barBg.y, barBg.width * 0.6f, barBg.height),
            new Color(0.45f, 0.9f, 0.55f));
    }

    private static void BuildPalette(UiSettings s, Font font, Texture2D panelTex,
        UiSettingsWindow.PvPart p, float sx, float sy, float fs, Color ink, RectTransform root)
    {
        Panel(root, "PalettePanel", p.rect,
            UiSettingsWindow.PvPanelColor(s.palettePanelColorOverride, s.palettePanelColor,
                new Color(0.98f, 0.96f, 0.90f, 0.97f)),
            panelTex, s.paletteHeight);
        float searchY = (s.paletteY + 2f) * sy;
        var search = new Rect((s.paletteX + 16f) * sx, searchY, s.searchFieldWidth * sx, s.searchBarHeight * sy);
        Panel(root, "SearchField", search, new Color(0.96f, 0.96f, 0.96f), panelTex, s.searchBarHeight);
        Label(root, "SearchPlaceholder",
            new Rect(search.x + 10f * sx, search.y, search.width - 16f * sx, search.height),
            "✏ 打つと単語に変換", Mathf.RoundToInt(s.searchPlaceholderFontSize * fs),
            new Color(0.35f, 0.32f, 0.28f), font, TextAnchor.MiddleLeft, false);
        float convX = (s.paletteX + 16f + s.searchFieldWidth + 8f) * sx;
        var conv = new Rect(convX, searchY, s.searchButtonWidth * sx, s.searchBarHeight * sy);
        Panel(root, "SearchConvertButton", conv, new Color(0.82f, 0.86f, 0.93f), panelTex, s.searchBarHeight);
        Label(root, "SearchConvertLabel", conv, "単語にする",
            Mathf.RoundToInt(s.searchButtonFontSize * fs), ink, font, TextAnchor.MiddleCenter, false);
        var free = new Rect(convX + (s.searchButtonWidth + 8f) * sx, searchY,
            s.searchButtonWidth * sx, s.searchBarHeight * sy);
        Panel(root, "SearchFreeButton", free, new Color(0.82f, 0.86f, 0.93f), panelTex, s.searchBarHeight);
        Label(root, "SearchFreeLabel", free, "そのまま使う",
            Mathf.RoundToInt(s.searchButtonFontSize * fs), ink, font, TextAnchor.MiddleCenter, false);
        var tabs = new Rect((s.paletteX + 16f) * sx, s.tabAreaY * sy, s.tabAreaWidth * sx, s.tabAreaHeight * sy);
        Panel(root, "Tabs", tabs, new Color(0.82f, 0.86f, 0.93f), panelTex, s.tabAreaHeight);
        // 単語グリッドのセル（プレビューの簡易描画と同じ計算）
        int cols = Mathf.Max(1, s.paletteColumns);
        int rows = Mathf.Max(1, s.paletteRows);
        float cellW = s.paletteGridWidth / cols;
        float cellH = Mathf.Min(44f, s.paletteGridHeight / rows);
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                Solid(root, "WordCell", new Rect(
                    (s.paletteX + 16f + c * cellW + 5f) * sx, (s.paletteGridY + r * cellH + 3f) * sy,
                    Mathf.Min(cellW - 10f, 300f) * sx, Mathf.Max(1f, cellH - 6f) * sy),
                    new Color(0.97f, 0.97f, 0.95f));
            }
        }
    }

    private static void BuildEval(UiSettings s, Font font, Texture2D panelTex,
        UiSettingsWindow.PvPart p, float sy, float fs, Color ink, RectTransform root)
    {
        Panel(root, "EvalCard", p.rect,
            UiSettingsWindow.PvPanelColor(s.evalCardPanelColorOverride, s.evalCardPanelColor,
                new Color(0.98f, 0.96f, 0.90f, 0.97f)),
            panelTex, s.evalCardHeight);
        Label(root, "EvalTitle", new Rect(p.rect.x, p.rect.y + 10f * sy, p.rect.width, 24f * sy),
            "今回の評価", Mathf.RoundToInt(s.evalTitleFontSize * fs), ink, font,
            TextAnchor.MiddleCenter, false);
    }

    private static void BuildAsk(UiSettings s, Font font, Texture2D panelTex,
        UiSettingsWindow.PvPart p, float sx, float sy, float fs, Color white, RectTransform root)
    {
        var light = new Color(0.92f, 0.93f, 0.96f);
        Panel(root, "SayPanel", p.rect,
            UiSettingsWindow.PvPanelColor(s.askPanelPanelColorOverride, s.askPanelPanelColor,
                new Color(0.10f, 0.11f, 0.18f, 0.96f)),
            panelTex, s.askPanelHeight);
        var chips = new Rect((s.askPanelX + 16f) * sx, (s.askPanelY + 38f) * sy,
            (s.chipsAreaWidth + 8f) * sx, (s.chipsAreaHeight + 8f) * sy);
        Panel(root, "Chips", chips, new Color(0.17f, 0.19f, 0.30f, 0.95f), panelTex, s.chipsAreaHeight + 8f);
        float sentH = UiSettingsWindow.PreviewSentenceHeight(s, sx, sy, fs);
        var sent = new Rect((s.askPanelX + 16f) * sx, s.askPanelY * sy + 156f * sy,
            (s.chipsAreaWidth + 8f) * sx, sentH + 12f * sy);
        Panel(root, "Sentence", sent, new Color(0.17f, 0.19f, 0.30f, 0.95f), panelTex, sentH / Mathf.Max(0.01f, sy) + 12f);
        Label(root, "SentenceText", new Rect(sent.x + 8f * sx, sent.y + 6f * sy,
                sent.width - 16f * sx, sent.height - 12f * sy),
            UiSettingsWindow.PreviewSentenceSample, Mathf.RoundToInt(s.sentenceFontSize * fs),
            light, font, TextAnchor.UpperLeft, true);
        var speak = new Rect((s.askPanelX + 20f) * sx, sent.y + sent.height + 20f * sy,
            s.speakButtonWidth * sx, s.speakButtonHeight * sy);
        Panel(root, "SpeakButton", speak, new Color(0.30f, 0.42f, 0.65f), panelTex, s.speakButtonHeight);
        Label(root, "SpeakLabel", speak, "発言する",
            Mathf.RoundToInt(s.speakButtonFontSize * fs), white, font, TextAnchor.MiddleCenter, false);
    }

    private static void BuildBubble(UiSettings s, Font font, Texture2D panelTex,
        UiSettingsWindow.PvPart p, float sx, float sy, float fs, Color ink, Color white, RectTransform root)
    {
        float bubbleH, persH, dlgH;
        int persFs, dlgFs;
        UiSettingsWindow.PreviewBubbleLayout(s, sx, sy, fs, out bubbleH, out persH, out dlgH, out persFs, out dlgFs);
        Panel(root, "SpeechBubble", p.rect,
            UiSettingsWindow.PvPanelColor(s.bubblePanelColorOverride, s.bubblePanelColor,
                new Color(0.98f, 0.96f, 0.90f, 0.97f)),
            panelTex, p.rect.height / Mathf.Max(0.01f, sy));
        float boxW = s.bubbleWidth * sx - 2f * s.bubblePadding * sx;
        float textX = (s.bubbleX + s.bubblePadding) * sx;
        float nameY = s.bubbleY * sy + s.bubbleTopPadding * sy;
        Label(root, "NameLabel", p.nameRect, UiSettingsWindow.PreviewNameSample,
            Mathf.RoundToInt(s.nameFontSize * fs),
            s.nameColorOverride ? s.nameTextColor : new Color(0.25f, 0.45f, 0.25f),
            font, TextAnchor.UpperLeft, false);
        float persY = nameY + s.nameHeight * sy + 4f * sy;
        Label(root, "PersonalityText", new Rect(textX, persY, boxW, persH),
            UiSettingsWindow.PreviewPersonalitySample, persFs,
            new Color(0.32f, 0.28f, 0.22f), font, TextAnchor.UpperLeft, true);
        Label(root, "DialogueText", p.dlgRect, UiSettingsWindow.PreviewDialogueSample, dlgFs,
            s.dialogueColorOverride ? s.dialogueTextColor : ink, font, TextAnchor.UpperLeft, true);
        float nextX = (s.bubbleX + s.bubbleWidth - s.bubblePadding - s.nextButtonWidth) * sx;
        float nextY = s.bubbleY * sy + bubbleH - 12f * sy - s.nextButtonHeight * sy;
        var nextRect = new Rect(nextX, nextY, s.nextButtonWidth * sx, s.nextButtonHeight * sy);
        Panel(root, "NextButton", nextRect, white, panelTex, s.nextButtonHeight);
        Label(root, "NextLabel", nextRect, "つぎへ ▼",
            Mathf.RoundToInt(s.nextButtonFontSize * fs), ink, font, TextAnchor.MiddleCenter, false);
    }

    // ---------- 部品の生成ヘルパー（座標はプレビュー解像度空間） ----------

    private static RectTransform Box(Transform parent, string name, Rect r)
    {
        var go = new GameObject(name);
        go.layer = ExportLayer;
        var rt = go.AddComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(r.x, -r.y);
        rt.sizeDelta = new Vector2(r.width, r.height);
        return rt;
    }

    // 角丸パネル。実行時（MainGame）と同じく、高さ80px未満は角の小さい
    // スプライト（ボーダー10）、それ以外はボーダー26で9スライスする。
    // 画像が無い場合は単色のパネルにする。
    private static void Panel(Transform parent, string name, Rect r, Color color,
        Texture2D panelTex, float designH)
    {
        var rt = Box(parent, name, r);
        var img = rt.gameObject.AddComponent<Image>();
        if (panelTex != null)
        {
            float border = designH < 80f ? 10f : 26f;
            var sp = Sprite.Create(panelTex, new Rect(0f, 0f, panelTex.width, panelTex.height),
                new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(border, border, border, border));
            if (sp != null)
            {
                if (createdSprites != null) createdSprites.Add(sp);
                img.sprite = sp;
                img.type = Image.Type.Sliced;
            }
        }
        img.color = color;
        img.raycastTarget = false;
    }

    private static void Solid(Transform parent, string name, Rect r, Color color)
    {
        var rt = Box(parent, name, r);
        var img = rt.gameObject.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
    }

    private static void Raw(Transform parent, string name, Rect r, Texture tex)
    {
        var rt = Box(parent, name, r);
        var img = rt.gameObject.AddComponent<RawImage>();
        img.texture = tex;
        img.raycastTarget = false;
    }

    private static void Label(Transform parent, string name, Rect r, string text, int fontSize,
        Color color, Font font, TextAnchor anchor, bool wrap)
    {
        var rt = Box(parent, name, r);
        var t = rt.gameObject.AddComponent<Text>();
        t.text = text;
        if (font != null) t.font = font;
        t.fontSize = Mathf.Max(8, fontSize);
        t.color = color;
        t.alignment = anchor;
        t.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
    }
}
