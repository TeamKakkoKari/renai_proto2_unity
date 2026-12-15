using System.Collections.Generic;
using UnityEngine;

// v45: UI調整ツール第3段階。UiSettings の値（UI調整ウィンドウのプレビュー値）から
// レイアウトを再計算し、UI厳守事項（2026-11-20）のうち自動化できる項目を
// 決定的に検証する。シーンの有無には依存しない（設定値だけから組み立てる）。
//
// 計算式は MainGame の実行時レイアウト（LayoutBubble / LayoutSentence /
// BuildFrame / BuildTimerBar / BuildEvalCard / タブ折り返し / 単語グリッド）と
// 同じ考え方にそろえ、文字幅の見積もりも MainGame.TextWidthPx と同じ係数を
// 使う（全角=フォントサイズ×1.08、半角=×0.58、行高=×1.50。単一行ラベルだけ
// 実測行高×1.32 で見る）。吹き出しの高さは、実行時と同じく想定最長文から
// 最悪値を組み立てる。
//
// ロック中の部品はシーン側の値が正で、設定値からは判定できないため検証対象外にし、
// 対象外にした部品名を結果（skippedParts）に残す。
//
// v54: 吹き出し内の名前・セリフについて、位置オフセット適用後の矩形が
// 吹き出しの枠内に収まるかのチェックを追加した。
// v55: パネル専用色（部品ごとの背景色の上書き）のアルファが低すぎる場合の
// チェックを追加した（スイッチ ON の部品だけが対象。OFF のときは従来色で
// 問題にならないため数えない）。
// v56: 評価カードの数値はラベルと分離し、専用色＋オフセットを適用する。
// 検証は数値欄（ラベル幅の直後から）を対象にし、数値とラベルの重なりも見る。
// v59: 評価見出し（吹き出し中段）にも位置オフセットが付いたため、名前・セリフと
// 同じくオフセット適用後の矩形が吹き出し枠内に収まるかをチェックする。
// v62: 場面切り替えレイアウト。場面A（セリフ欄＋評価カード）と場面B（質問行＋
// 単語パレット＋発言パネル）は同時に出ないため、場面をまたぐ重なりは対象外。
// セリフ欄の高さは下段に固定（bubbleHeight）で、中身が収まるかを見る。
public static class UiLayoutValidator
{
    // 境界がぴったり接する配置（タイマーバーの下端448＝パレット上端448など）を
    // 重なりと誤判定しないための許容誤差。
    private const float Eps = 0.6f;
    // 収まり判定の許容（描画の丸めで生じる1〜2px程度の差は問題にしない）。
    private const float FitTol = 2f;
    // v62: セリフ欄の高さは UiSettings.bubbleHeight（下段固定）。

    // 想定最長文（データ側の最長クラスをカバーする全角換算の文字数）。
    private const int WorstPersonalityChars = 60;  // 評価見出し
    private const int WorstDialogueChars = 120;    // セリフ（最長エンディング等）
    private const int WorstSentenceChars = 60;     // 発言プレビュー
    private const int WorstReasonChars = 90;       // 評価カードの理由文
    private const int WorstWordChars = 6;
    private const int WorstQuestionChars = 60;    // 場面Bの質問行          // 単語ボタンの単語＋「×2」表示

    // タブの表示名（MainGame のタブ定義＋カテゴリ8種のラベルと同じ並び）。
    private static readonly string[] TabLabels =
    {
        "おすすめ", "すべて", "★ お気に入り",
        "肯定", "否定", "感情", "程度", "対象", "動作", "接続・補助", "語尾",
    };

    // 自動化できない項目。ウィンドウの結果エリアに常時表示する手動確認リスト。
    public static readonly string[] ManualChecks =
    {
        "スクロール動作：バックログや単語一覧を実際にスクロールし、滑らかさと端の止まり方を確認する",
        "間隔・位置の統一感：余白や文字の揃いが自然に見えるか目視で確認する（数値では判定できない）",
        "実フォントでの折り返し：最長のセリフ・理由文が実際のフォントで切れていないか、再生して確認する（自動チェックは概算）",
        "16:9以外の画面比：Gameビューを縦長や4:3に変えたときの崩れを確認する（自動チェックは16:9の3解像度のみ）",
        "ロック中の部品：シーン側の値で表示され、隣の部品と重なっていないか目視で確認する",
        "背景の上での読みやすさ：写真背景の上でタイマーやステータスの文字が読めるか確認する",
    };

    public class Result
    {
        public readonly List<string> issues = new List<string>();
        public readonly List<string> skippedParts = new List<string>();
        public int checkCount;
    }

    private struct PartRect
    {
        public string name;  // 表示名
        public string part;  // ロック判定キー（""=常時対象）
        public float x, y, w, h;
        public PartRect(string name, string part, float x, float y, float w, float h)
        {
            this.name = name; this.part = part;
            this.x = x; this.y = y; this.w = w; this.h = h;
        }
        public float Right { get { return x + w; } }
        public float Bottom { get { return y + h; } }
    }

    // 1回の解像度ぶんの計算文脈。
    private class Ctx
    {
        public UiSettings s;
        public float sx, sy, fs; // 横・縦の縮尺と、フォントの縮尺（小さい方）
        public Dictionary<string, bool> locked;
        public List<KeyValuePair<string, string>> issues;
        public int count;
        public bool baseRun;
        public float X(float v) { return v * sx; }
        public float Y(float v) { return v * sy; }
        public float W(float v) { return v * sx; }
        public float H(float v) { return v * sy; }
        public int F(int v) { return Mathf.Max(1, Mathf.RoundToInt(v * fs)); }
        public bool Active(string part) { return part == "" || !locked[part]; }
        public void Count() { if (baseRun) count++; }
        public void Issue(string key, string msg)
        {
            issues.Add(new KeyValuePair<string, string>(key, msg));
        }
    }

    private static string PartLabel(string part)
    {
        switch (part)
        {
            case "bubble": return "吹き出し";
            case "portrait": return "立ち絵";
            case "topbar": return "上部バー";
            case "ask": return "発言パネル";
            case "palette": return "パレット";
            case "eval": return "評価カード";
            default: return "共通";
        }
    }

    // 部品名の接頭辞（検証結果で問題箇所の部品を示す）。
    private static string P(string part) { return "【" + PartLabel(part) + "】"; }

    private static string Worst(int chars) { return new string('あ', chars); }

    // MainGame.TextWidthPx と同じ見積もり。
    private static float TextW(string text, int fontSize)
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

    // v56: TextW と同じ見積もりだが、絵文字（サロゲートペア）を1文字分と数える。
    // MainGame.TextWidthPxGlyphs と同じ考え方。評価カードのラベル幅を測るときに使う。
    private static float TextWGlyphs(string text, int fontSize)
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

    // MainGame.LinesFor と同じ行数見積もり。
    private static int Lines(string text, int fontSize, float boxW)
    {
        if (string.IsNullOrEmpty(text) || boxW <= 0f) return 1;
        int lines = 0;
        foreach (string part in text.Split('\n'))
            lines += Mathf.Max(1, Mathf.CeilToInt(TextW(part, fontSize) / boxW));
        return Mathf.Max(1, lines);
    }

    // MainGame.FitWrapped と同じく、maxLines 行に収まる最大のフォントサイズと、
    // そのときの行数を返す（収まらなければ最小サイズとその行数）。
    private static void FitLines(string text, int baseSize, int minSize, float boxW, int maxLines,
        out int fontSize, out int lines)
    {
        for (int f = baseSize; f >= minSize; f--)
        {
            int n = Lines(text, f, boxW);
            if (n <= maxLines) { fontSize = f; lines = n; return; }
        }
        fontSize = minSize;
        lines = Lines(text, minSize, boxW);
    }

    private static bool Overlaps(PartRect a, PartRect b)
    {
        float iw = Mathf.Min(a.Right, b.Right) - Mathf.Max(a.x, b.x);
        float ih = Mathf.Min(a.Bottom, b.Bottom) - Mathf.Max(a.y, b.y);
        return iw > Eps && ih > Eps;
    }

    private static bool Inside(PartRect inner, PartRect outer, float tol)
    {
        return inner.x >= outer.x - tol && inner.y >= outer.y - tol &&
               inner.Right <= outer.Right + tol && inner.Bottom <= outer.Bottom + tol;
    }

    // 設定値を受け取り、参照解像度・1920×1080・960×540 の3解像度で検証する。
    // 同じ問題が複数解像度で出ても1件にまとめ、参照解像度で出ない問題には
    // 発生する解像度を注記する。
    public static Result Validate(UiSettings s)
    {
        var result = new Result();
        var locked = new Dictionary<string, bool>
        {
            { "bubble", s.bubbleLocked }, { "portrait", s.portraitLocked },
            { "topbar", s.topBarLocked }, { "ask", s.askPanelLocked },
            { "palette", s.paletteLocked }, { "eval", s.evalCardLocked },
        };
        string[] order = { "bubble", "portrait", "topbar", "ask", "palette", "eval" };
        foreach (var p in order) if (locked[p]) result.skippedParts.Add(PartLabel(p));

        var resList = new[]
        {
            new[] { s.referenceWidth, s.referenceHeight },
            new[] { 1920, 1080 },
            new[] { 960, 540 },
        };
        var msgByKey = new Dictionary<string, string>();
        var resByKey = new Dictionary<string, List<string>>();
        var keyOrder = new List<string>();
        for (int i = 0; i < resList.Length; i++)
        {
            var ctx = new Ctx();
            ctx.s = s;
            ctx.locked = locked;
            ctx.sx = resList[i][0] / (float)s.referenceWidth;
            ctx.sy = resList[i][1] / (float)s.referenceHeight;
            ctx.fs = Mathf.Min(ctx.sx, ctx.sy);
            ctx.baseRun = i == 0;
            ctx.issues = new List<KeyValuePair<string, string>>();
            RunChecks(ctx);
            if (i == 0) result.checkCount = ctx.count;
            string label = resList[i][0] + "×" + resList[i][1];
            foreach (var kv in ctx.issues)
            {
                if (!msgByKey.ContainsKey(kv.Key))
                {
                    msgByKey[kv.Key] = kv.Value;
                    resByKey[kv.Key] = new List<string>();
                    keyOrder.Add(kv.Key);
                }
                if (!resByKey[kv.Key].Contains(label)) resByKey[kv.Key].Add(label);
            }
        }
        string baseLabel = s.referenceWidth + "×" + s.referenceHeight;
        foreach (var key in keyOrder)
        {
            string msg = msgByKey[key];
            if (!resByKey[key].Contains(baseLabel))
                msg += "（この問題は " + string.Join("・", resByKey[key].ToArray()) + " でのみ発生します）";
            result.issues.Add(msg);
        }
        return result;
    }

    private static void RunChecks(Ctx ctx)
    {
        var S = ctx.s;
        float scrW = ctx.X(S.referenceWidth);
        float scrH = ctx.Y(S.referenceHeight);

        // ---------- 部品矩形（MainGame の配置と同じ組み立て） ----------
        float persH, dlgH;
        float bubbleH = ComputeBubbleHeight(ctx, out persH, out dlgH);
        float sentenceH = ComputeSentenceHeight(ctx);
        var topBand = new PartRect("上部の帯", "topbar", 0, 0, scrW, ctx.H(S.topBarHeight));
        var affPill = new PartRect("好感度ピル", "topbar", ctx.X(588), ctx.Y(8), ctx.W(S.statusPillWidth), ctx.H(S.statusPillHeight));
        var funPill = new PartRect("面白さピル", "topbar", ctx.X(836), ctx.Y(8), ctx.W(S.statusPillWidth), ctx.H(S.statusPillHeight));
        var backlog = new PartRect("思い出ボタン", "topbar", ctx.X(1084), ctx.Y(8), ctx.W(96), ctx.H(40));
        var portrait = new PartRect("立ち絵", "portrait", ctx.X(S.portraitX), ctx.Y(S.portraitY), ctx.W(S.portraitWidth), ctx.H(S.portraitHeight));
        var bubble = new PartRect("吹き出し", "bubble", ctx.X(S.bubbleX), ctx.Y(S.bubbleY), ctx.W(S.bubbleWidth), ctx.H(S.bubbleHeight));
        // v62: タイマー帯は場面Bでのみ上段の下端（下段の真上）に出る。
        float bandTop = S.referenceHeight - S.bandHeight;
        var timer = new PartRect("タイマー帯", "", ctx.X(12), ctx.Y(bandTop - 46), ctx.W(S.referenceWidth - 24), ctx.H(42));
        var question = new PartRect("質問行", "palette", ctx.X(16), ctx.Y(bandTop), ctx.W(S.referenceWidth - 32), ctx.H(44));
        var say = new PartRect("発言パネル", "ask", ctx.X(S.askPanelX), ctx.Y(S.askPanelY), ctx.W(S.askPanelWidth), ctx.H(S.askPanelHeight));
        var evalCard = new PartRect("評価カード", "eval", ctx.X(S.evalCardX), ctx.Y(S.evalCardY), ctx.W(S.evalCardWidth), ctx.H(S.evalCardHeight));
        var palette = new PartRect("単語パレット", "palette", ctx.X(S.paletteX), ctx.Y(S.paletteY), ctx.W(S.paletteWidth), ctx.H(S.paletteHeight));
        var all = new[] { topBand, affPill, funPill, backlog, portrait, bubble, timer, question, say, evalCard, palette };

        // ---------- 画面への収まり ----------
        foreach (var r in all)
        {
            if (!ctx.Active(r.part)) continue;
            ctx.Count();
            if (r.x < -Eps || r.y < -Eps || r.Right > scrW + Eps || r.Bottom > scrH + Eps)
                ctx.Issue("screen:" + r.name,
                    P(r.part) + "「" + r.name + "」が画面（" +
                    Mathf.RoundToInt(scrW) + "×" + Mathf.RoundToInt(scrH) + "）からはみ出しています");
        }

        // ---------- 部品同士の重なり ----------
        // 対象外（意図的な重なり。理由）:
        // - 立ち絵×各パネル・タイマー帯: 立ち絵は背景レイヤーで、上に描かれる部品と
        //   重なるのが前提。実際に見えるテクスチャ幅は portraitMaxWidth で制限され、
        //   発言パネルに届かないことを下の別チェックで確認する。
        // - 上部の帯×立ち絵: 立ち絵の上端は帯の下端に接する位置が基準で、帯が上に描かれる。
        // - タイマー帯×吹き出し: タイマーは質問中のみ表示され、そのときの吹き出しは
        //   質問文（短文）だけになる。最長セリフの表示時にタイマーは出ない。
        // - タイマー帯×発言パネル: 帯の右端は発言パネルの下に隠れる前提の幅（956px）。
        // - 部品×その内側の文字・ボタン: 親子関係は下の「はみ出し」チェックで見る。
        // v62: 場面A（bubble/evalCard）と場面B（question/say/palette）は
        // 同時に表示されないため、場面をまたぐ組み合わせは重なり判定の対象外。
        var pairs = new[]
        {
            new[] { topBand, bubble }, new[] { topBand, say },
            new[] { affPill, funPill }, new[] { funPill, backlog },
            new[] { bubble, evalCard },
            new[] { timer, bubble }, new[] { timer, question },
            new[] { question, say }, new[] { question, palette },
            new[] { say, palette },
        };
        foreach (var p in pairs)
        {
            if (!ctx.Active(p[0].part) || !ctx.Active(p[1].part)) continue;
            ctx.Count();
            if (Overlaps(p[0], p[1]))
                ctx.Issue("overlap:" + p[0].name + "/" + p[1].name,
                    "「" + p[0].name + "」と「" + p[1].name + "」が重なっています");
        }

        // ---------- 上部バーの内側 ----------
        if (ctx.Active("topbar"))
        {
            foreach (var r in new[] { affPill, funPill, backlog })
            {
                ctx.Count();
                if (!Inside(r, topBand, FitTol))
                    ctx.Issue("inside-top:" + r.name,
                        P("topbar") + "「" + r.name + "」が上部の帯からはみ出しています");
            }
        }

        // ---------- パレットの内側 ----------
        if (ctx.Active("palette"))
        {
            float px = S.paletteX, py = S.paletteY;
            var cSearch = new PartRect("検索入力欄", "palette", ctx.X(px + 16), ctx.Y(py + 8), ctx.W(S.searchFieldWidth), ctx.H(S.searchBarHeight));
            var cConv = new PartRect("検索ボタン（単語にする）", "palette", ctx.X(px + 16 + S.searchFieldWidth + 8), ctx.Y(py + 8), ctx.W(S.searchButtonWidth), ctx.H(S.searchBarHeight));
            var cFree = new PartRect("検索ボタン（そのまま使う）", "palette", ctx.X(px + 16 + S.searchFieldWidth + 8 + S.searchButtonWidth + 8), ctx.Y(py + 8), ctx.W(S.searchButtonWidth), ctx.H(S.searchBarHeight));
            var cTabs = new PartRect("タブ欄", "palette", ctx.X(px + 16), ctx.Y(S.tabAreaY), ctx.W(S.tabAreaWidth), ctx.H(S.tabAreaHeight));
            var cGrid = new PartRect("単語グリッド", "palette", ctx.X(px + 16), ctx.Y(S.paletteGridY), ctx.W(S.paletteGridWidth), ctx.H(S.paletteGridHeight));
            var cHint = new PartRect("ヒント文", "palette", ctx.X(px + 16), ctx.Y(py + 212), ctx.W(520), ctx.H(28));
            var cPrev = new PartRect("ページ送りボタン（前）", "palette", ctx.X(px + 604), ctx.Y(py + 212), ctx.W(36), ctx.H(24));
            var cPage = new PartRect("ページ番号", "palette", ctx.X(px + 644), ctx.Y(py + 212), ctx.W(56), ctx.H(28));
            var cNext = new PartRect("ページ送りボタン（次）", "palette", ctx.X(px + 704), ctx.Y(py + 212), ctx.W(36), ctx.H(24));
            var children = new[] { cSearch, cConv, cFree, cTabs, cGrid, cHint, cPrev, cPage, cNext };
            foreach (var c in children)
            {
                ctx.Count();
                if (!Inside(c, palette, FitTol))
                    ctx.Issue("inside-palette:" + c.name,
                        P("palette") + "「" + c.name + "」が単語パレットの枠からはみ出しています");
            }
            var childPairs = new[]
            {
                new[] { cSearch, cTabs }, new[] { cTabs, cGrid },
                new[] { cGrid, cHint }, new[] { cGrid, cPage },
            };
            foreach (var p in childPairs)
            {
                ctx.Count();
                if (Overlaps(p[0], p[1]))
                    ctx.Issue("overlap-palette:" + p[0].name + "/" + p[1].name,
                        P("palette") + "「" + p[0].name + "」と「" + p[1].name + "」が重なっています");
            }
        }

        // ---------- 発言パネルの内側 ----------
        if (ctx.Active("ask"))
        {
            var aChips = new PartRect("チップ欄", "ask", ctx.X(S.askPanelX + 16), ctx.Y(S.askPanelY + 8), ctx.W(S.chipsAreaWidth + 8), ctx.H(S.chipsAreaHeight + 8));
            var aChipBtns = new PartRect("チップ操作ボタン列", "ask", ctx.X(S.askPanelX + 20), ctx.Y(S.askPanelY + 88), ctx.W(424), ctx.H(30));
            var aSent = new PartRect("発言プレビュー", "ask", ctx.X(S.askPanelX + 16), ctx.Y(S.askPanelY + 126), ctx.W(S.chipsAreaWidth + 8), ctx.H(64));
            var aSpeak = new PartRect("発言ボタン", "ask", ctx.X(S.askPanelX + 20), ctx.Y(S.askPanelY + 198), ctx.W(S.speakButtonWidth), ctx.H(S.speakButtonHeight));
            foreach (var c in new[] { aChips, aChipBtns, aSent, aSpeak })
            {
                ctx.Count();
                if (!Inside(c, say, FitTol))
                    ctx.Issue("inside-ask:" + c.name,
                        P("ask") + "「" + c.name + "」が発言パネルの枠からはみ出しています");
            }
        }

        // ---------- 評価カードの内側 ----------
        if (ctx.Active("eval"))
        {
            float ex = S.evalCardX, ey = S.evalCardY;
            // v56: 数値はラベルと分離したため、数値行は「ラベル幅の直後から」の数値欄で見る。
            // 3行とも同じ字数なので横位置は同じ。最も上の行（y+42）から最も下の行
            // （y+98+24）までを1つの矩形にして、縦オフセットでの枠外れも判定する。
            float evalLabelW = TextWGlyphs("🤝 信頼度　", S.evalFontSize);
            float evalValueX = ex + 16f + evalLabelW + S.evalValueOffsetX;
            float evalValueW = S.evalCardWidth - 32f - evalLabelW - S.evalValueOffsetX;
            var eTitle = new PartRect("評価カードの見出し", "eval", ctx.X(ex), ctx.Y(ey + 10), ctx.W(S.evalCardWidth), ctx.H(24));
            var eRow = new PartRect("評価カードの数値", "eval", ctx.X(evalValueX), ctx.Y(ey + 42 + S.evalValueOffsetY), ctx.W(evalValueW), ctx.H(80));
            var eMini = new PartRect("評価カードのミニ立ち絵", "eval", ctx.X(ex + 16), ctx.Y(ey + 130), ctx.W(76), ctx.H(112));
            var eReason = new PartRect("評価カードの理由文", "eval", ctx.X(ex + 104), ctx.Y(ey + 130), ctx.W(S.evalCardWidth - 120), ctx.H(150));
            foreach (var c in new[] { eTitle, eRow, eMini, eReason })
            {
                ctx.Count();
                if (!Inside(c, evalCard, FitTol))
                    ctx.Issue("inside-eval:" + c.name,
                        P("eval") + "「" + c.name + "」が評価カードの枠からはみ出しています");
            }
            // v56: 横オフセットを大きくマイナスにすると数値がラベルの文字に重なる。
            // ラベルの表示幅（末尾の全角スペースは空白なので除く）と数値欄で重なりを判定する。
            var eLabel = new PartRect("評価カードの数値ラベル", "eval", ctx.X(ex + 16), ctx.Y(ey + 98), ctx.W(TextWGlyphs("🤝 信頼度", S.evalFontSize)), ctx.H(24));
            ctx.Count();
            if (Overlaps(eRow, eLabel))
                ctx.Issue("overlap-eval-value",
                    P("eval") + "数値の横位置オフセットが大きすぎて、数値がラベルの文字に重なっています");
        }

        // ---------- 立ち絵のテクスチャ幅（発言パネルに届かないこと） ----------
        if (ctx.Active("portrait") && ctx.Active("ask"))
        {
            ctx.Count();
            if (ctx.X(S.portraitX) + ctx.W(S.portraitMaxWidth) > ctx.X(S.referenceWidth) + FitTol)
                ctx.Issue("portrait-cap",
                    P("portrait") + "表示幅の上限（portraitMaxWidth）の右端が発言パネルに届いています。立ち絵がパネルの下に潜って見えます");
        }

        // ---------- セリフ欄の中身が固定高に収まるか ----------
        if (ctx.Active("bubble"))
        {
            ctx.Count();
            if (bubbleH > ctx.H(S.bubbleHeight) + FitTol)
                ctx.Issue("bubble-height",
                    P("bubble") + "想定最長文ではセリフ欄の中身が固定の高さ（bubbleHeight）を超えます。セリフ欄を高くするか幅を広げてください");
        }

        // ---------- 吹き出しの内側（名前・評価見出し・セリフ。v54/v59: オフセット適用後） ----------
        if (ctx.Active("bubble"))
        {
            var bName = new PartRect("名前テキスト", "bubble",
                bubble.x + ctx.X(S.bubblePadding + S.nameOffsetX),
                bubble.y + ctx.Y(S.bubbleTopPadding + S.nameOffsetY),
                ctx.W(S.bubbleWidth - 2f * S.bubblePadding), ctx.H(S.nameHeight));
            var bPers = new PartRect("評価見出しテキスト", "bubble",
                bubble.x + ctx.X(S.bubblePadding + S.personalityOffsetX),
                bubble.y + ctx.Y(S.bubbleTopPadding) + ctx.H(S.nameHeight) + ctx.Y(4)
                    + ctx.Y(S.personalityOffsetY),
                ctx.W(S.bubbleWidth - 2f * S.bubblePadding), persH);
            var bDlg = new PartRect("セリフテキスト", "bubble",
                bubble.x + ctx.X(S.bubblePadding + S.dialogueOffsetX),
                bubble.y + ctx.Y(S.bubbleTopPadding) + ctx.H(S.nameHeight) + ctx.Y(4)
                    + persH + ctx.Y(8) + ctx.Y(S.dialogueOffsetY),
                ctx.W(S.bubbleWidth - 2f * S.bubblePadding), dlgH);
            foreach (var c in new[] { bName, bPers, bDlg })
            {
                ctx.Count();
                if (!Inside(c, bubble, FitTol))
                    ctx.Issue("inside-bubble:" + c.name,
                        P("bubble") + "「" + c.name + "」が吹き出しの枠からはみ出しています（位置オフセットの影響を含みます）");
            }
        }

        if (ctx.baseRun) RunTextFitChecks(ctx, sentenceH);
    }

    // 文字サイズに対して枠が足りないかのチェック（参照解像度でのみ行う。
    // 16:9 のまま拡大縮小する解像度では比率が変わらず、結果も同じになるため）。
    private static void RunTextFitChecks(Ctx ctx, float sentenceH)
    {
        var S = ctx.s;

        if (ctx.Active("bubble"))
        {
            float boxW = S.bubbleWidth - 2f * S.bubblePadding;
            ctx.Count();
            if (S.nameFontSize * 1.32f > S.nameHeight + FitTol)
                ctx.Issue("fit-name-height", P("bubble") + "名前の文字サイズに対して名前欄の高さが足りません");
            ctx.Count();
            if (TextW(Worst(5), S.nameFontSize) > boxW + FitTol)
                ctx.Issue("fit-name-width", P("bubble") + "名前が吹き出しの幅に収まりません");
            ctx.Count();
            if (TextW("つぎへ ▼", S.nextButtonFontSize) > S.nextButtonWidth + FitTol)
                ctx.Issue("fit-next-width", P("bubble") + "「つぎへ」ボタンの文字がボタンの幅に収まりません");
            ctx.Count();
            if (S.nextButtonFontSize * 1.32f > S.nextButtonHeight + FitTol)
                ctx.Issue("fit-next-height", P("bubble") + "「つぎへ」ボタンの文字サイズに対してボタンの高さが足りません");
        }

        if (ctx.Active("topbar"))
        {
            ctx.Count();
            if (S.statusFontSize * 1.32f > 20f + FitTol)
                ctx.Issue("fit-pill-label", P("topbar") + "ステータスの文字サイズに対してピル内のラベル高さ（20px固定）が足りません");
            ctx.Count();
            if (S.statusPillHeight < 40f - FitTol)
                ctx.Issue("fit-pill-height", P("topbar") + "ステータスピルの高さが、ラベルとバーの配置（40px必要）を下回っています");
            ctx.Count();
            if (TextW("😊 面白さ　100", S.statusFontSize) > S.statusPillWidth - 20f + FitTol)
                ctx.Issue("fit-pill-width", P("topbar") + "ステータスの文字がピルの幅に収まりません");
        }

        if (ctx.Active("ask"))
        {
            ctx.Count();
            if (S.chipsAreaHeight < 34f - FitTol)
                ctx.Issue("fit-chips-height", P("ask") + "チップ欄の高さが1行分（34px）を下回っています");
            ctx.Count();
            if (TextW("✨ 発言する ▶", S.speakButtonFontSize) > S.speakButtonWidth + FitTol)
                ctx.Issue("fit-speak-width", P("ask") + "発言ボタンの文字がボタンの幅に収まりません");
            ctx.Count();
            if (S.speakButtonFontSize * 1.32f > S.speakButtonHeight + FitTol)
                ctx.Issue("fit-speak-height", P("ask") + "発言ボタンの文字サイズに対してボタンの高さが足りません");
        }

        if (ctx.Active("palette"))
        {
            ctx.Count();
            if (S.searchFontSize * 1.32f > S.searchBarHeight + FitTol)
                ctx.Issue("fit-search-font", P("palette") + "検索入力欄の文字サイズに対して検索バーの高さが足りません");
            ctx.Count();
            if (S.searchPlaceholderFontSize * 1.32f > S.searchBarHeight + FitTol)
                ctx.Issue("fit-search-ph", P("palette") + "プレースホルダの文字サイズに対して検索バーの高さが足りません");
            ctx.Count();
            if (TextW("⌨ 単語にする", S.searchButtonFontSize) > S.searchButtonWidth + FitTol)
                ctx.Issue("fit-search-conv", P("palette") + "「単語にする」ボタンの文字がボタンの幅に収まりません");
            ctx.Count();
            if (TextW("そのまま使う", S.searchButtonFontSize) > S.searchButtonWidth + FitTol)
                ctx.Issue("fit-search-free", P("palette") + "「そのまま使う」ボタンの文字がボタンの幅に収まりません");
            ctx.Count();
            if (S.searchButtonFontSize * 1.32f > S.searchBarHeight + FitTol)
                ctx.Issue("fit-search-btnfont", P("palette") + "検索ボタンの文字サイズに対して検索バーの高さが足りません");

            // タブの折り返し（MainGame と同じ見積り: 幅 = 文字数×18+28、間隔6px）
            float tx = 0f;
            int tabRows = 1;
            foreach (var label in TabLabels)
            {
                float tw = label.Length * 18f + 28f;
                if (tx > 0f && tx + tw > S.tabAreaWidth) { tabRows++; tx = 0f; }
                tx += tw + 6f;
            }
            ctx.Count();
            if (tabRows * S.tabButtonHeight + (tabRows - 1) * 2f > S.tabAreaHeight + FitTol)
                ctx.Issue("fit-tab-rows", P("palette") + "タブが " + tabRows + " 行に折り返すため、タブ欄の高さが足りません");
            ctx.Count();
            if (S.tabFontSize * 1.32f > S.tabButtonHeight + FitTol)
                ctx.Issue("fit-tab-font", P("palette") + "タブの文字サイズに対してタブボタンの高さが足りません");

            // 単語グリッド（MainGame のセル計算と同じ）
            int cols = Mathf.Max(1, S.paletteColumns);
            int rows = Mathf.Max(1, S.paletteRows);
            float cellW = S.paletteGridWidth / cols;
            float cellH = Mathf.Min(44f, S.paletteGridHeight / rows);
            ctx.Count();
            if (cellH < 30f)
                ctx.Issue("fit-grid-cell", P("palette") + "単語グリッドのセル高さ（" + cellH.ToString("0.0") +
                    "px）が単語ボタンの最小高さ（30px）を下回っています。グリッドを高くするか行数を減らしてください");
            float bh = Mathf.Max(24f, cellH - 6f);
            int wordFont = bh >= 36f ? 20 : (bh >= 28f ? 17 : S.wordButtonFontSize);
            float bw = Mathf.Min(cellW - 10f, 300f);
            string wordText = Worst(WorstWordChars) + " ×2";
            bool wordFits = false;
            for (int f = wordFont; f >= 11; f--)
            {
                if (Lines(wordText, f, bw - 30f) * f * 1.5f <= bh + FitTol) { wordFits = true; break; }
            }
            ctx.Count();
            if (!wordFits)
                ctx.Issue("fit-grid-word", P("palette") + "想定最長の単語が単語ボタンに収まりません");
        }

        if (ctx.Active("eval"))
        {
            ctx.Count();
            if (TextW("✨ 今回の評価 ✨", S.evalTitleFontSize) > S.evalCardWidth + FitTol)
                ctx.Issue("fit-eval-title", P("eval") + "見出しの文字がカードの幅に収まりません");
            // v56: 数値はラベルと分離したため、最長表示（+100 → 100）が数値欄の幅に
            // 収まるかと、行の高さに収まるかを数値欄だけで判定する。
            ctx.Count();
            float evalValueW = S.evalCardWidth - 32f - TextWGlyphs("🤝 信頼度　", S.evalFontSize) - S.evalValueOffsetX;
            if (TextW("+100 → 100", S.evalFontSize) > evalValueW + FitTol || S.evalFontSize * 1.32f > 24f + FitTol)
                ctx.Issue("fit-eval-value", P("eval") + "数値の最長表示（+100 → 100）が数値欄に収まりません");
            bool reasonFits = false;
            for (int f = S.evalReasonFontSize; f >= 10; f--)
            {
                if (Lines(Worst(WorstReasonChars), f, S.evalCardWidth - 120f) * f * 1.5f <= 150f + FitTol)
                {
                    reasonFits = true;
                    break;
                }
            }
            ctx.Count();
            if (!reasonFits)
                ctx.Issue("fit-eval-reason", P("eval") + "想定最長の理由文がカードの理由欄に収まりません");
        }

        // v62: 場面Bの質問行（2行まで許容）
        if (ctx.Active("palette"))
        {
            ctx.Count();
            if (Lines(Worst(WorstQuestionChars), 17, S.referenceWidth - 64f) > 2)
                ctx.Issue("fit-question", P("palette") + "想定最長の質問が質問行（2行）に収まりません");
        }

        // v55: パネル専用色の透明度（アルファ過小）
        CheckPanelAlpha(ctx, "topbar", S.topBarPanelColorOverride, S.topBarPanelColor);
        CheckPanelAlpha(ctx, "bubble", S.bubblePanelColorOverride, S.bubblePanelColor);
        CheckPanelAlpha(ctx, "ask", S.askPanelPanelColorOverride, S.askPanelPanelColor);
        CheckPanelAlpha(ctx, "palette", S.palettePanelColorOverride, S.palettePanelColor);
        CheckPanelAlpha(ctx, "eval", S.evalCardPanelColorOverride, S.evalCardPanelColor);
    }

    // v55: パネル専用色のアルファが低すぎないかを見る。スイッチ OFF のときは
    // 従来の生成色が使われて問題にならないため、チェック自体を数えない。
    // ロック中の部品は Active で対象外になる。
    private static void CheckPanelAlpha(Ctx ctx, string part, bool useOverride, Color color)
    {
        if (!ctx.Active(part) || !useOverride) return;
        ctx.Count();
        if (color.a < 0.2f)
            ctx.Issue("alpha-panel:" + part,
                P(part) + "パネルの専用色が透明すぎます（アルファ " + color.a.ToString("0.00") +
                " < 0.20）。背景に溶け込んで、パネル上の文字が読みにくくなるおそれがあります");
    }

    // MainGame.LayoutBubble と同じ組み立てで、想定最長文のときの吹き出し高さを出す。
    private static float ComputeBubbleHeight(Ctx ctx, out float persH, out float dlgH)
    {
        var S = ctx.s;
        float boxW = ctx.W(S.bubbleWidth) - 2f * ctx.W(S.bubblePadding);
        int persFs, persLines;
        FitLines(Worst(WorstPersonalityChars), ctx.F(S.personalityFontSize), ctx.F(S.personalityMinFontSize),
            boxW, 3, out persFs, out persLines);
        persH = Mathf.Max(ctx.Y(30), persLines * persFs * 1.5f + ctx.Y(12));
        int dlgFs, dlgLines;
        FitLines(Worst(WorstDialogueChars), ctx.F(S.dialogueFontSize), ctx.F(S.dialogueMinFontSize),
            boxW, 5, out dlgFs, out dlgLines);
        dlgH = Mathf.Max(ctx.Y(44), dlgLines * dlgFs * 1.5f + ctx.Y(16));
        return ctx.Y(S.bubbleTopPadding) + ctx.H(S.nameHeight) + ctx.Y(4)
            + persH + ctx.Y(8) + dlgH + ctx.Y(8)
            + ctx.H(S.nextButtonHeight) + ctx.Y(20);
    }

    // v62: MainGame.LayoutSentence と同じく、発言プレビューは固定高56pxの枠に
    // フォントを合わせて収める。戻り値は枠の高さ。
    private static float ComputeSentenceHeight(Ctx ctx)
    {
        return ctx.Y(56);
    }
}
