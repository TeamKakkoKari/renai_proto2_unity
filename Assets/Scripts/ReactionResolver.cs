using System.Collections.Generic;

// v47: 反応決定の共通計算。
// もともと MainGame.DoSpeak の中にあった「Evaluator の結果＋文章解析の補正から
// 最終的な好感度変化・反応キー・面白さ/信頼度の変化を決める」純粋計算だけを
// ここに切り出した。ゲーム本体（MainGame）とデータ編集ツールの評価シミュレータは
// どちらもこのクラスを使うため、両者の結果がズレることはない。
// UI 反映・ステータスの保存・クランプ（範囲制限）は呼び出し側の責任とする。
public static class ReactionResolver
{
    public class Outcome
    {
        public int delta;            // 最終的な好感度変化（マイナス半減の適用後）
        public string key;           // 好感度段位キー（great / good / bad / terrible）
        public string reactionKey;   // 実際に表示する反応キー（key への上書き適用後）
        public string unknownWord;   // 含まれていた未知の言葉（無ければ ""）
        public bool confused;        // 文が崩れていたか
        public bool offtopic;        // 話題がずれていたか
        public bool minimal;         // 一言返事だったか
        public bool brief;           // 短いが立派な答えだったか
        public int funDelta;         // 面白さの変化
        public int trustDelta;       // 信頼度の変化
        public bool flagReached;     // flag_on_good の条件を満たしたか
    }

    // tokens: 選択された単語、evalResult: Evaluator.Evaluate の戻り値、
    // analysis: SentenceAnalyzer.Analyze の戻り値、currentAffection: 発言前の好感度。
    public static Outcome Resolve(
        List<Dictionary<string, object>> tokens,
        Dictionary<string, object> evalResult,
        SentenceAnalyzer.Analysis analysis,
        int currentAffection)
    {
        var o = new Outcome();
        o.delta = J.GetInt(evalResult, "score") + analysis.modifier;
        // 好感度対策: すでにマイナスの相手は、さらに大きくは下がりにくい（掘り下げ防止）
        if (o.delta < 0 && currentAffection < 0) o.delta = o.delta / 2;
        o.key = Evaluator.ReactionKey(o.delta);
        o.confused = J.GetBool(evalResult, "confused");
        o.offtopic = J.GetBool(evalResult, "offtopic");
        o.minimal = J.GetBool(evalResult, "minimal");
        o.brief = J.GetBool(evalResult, "brief");
        o.unknownWord = "";
        foreach (var tk in tokens)
        {
            if (J.GetStr(tk, "category") == "free") { o.unknownWord = J.GetStr(tk, "text"); break; }
        }
        // 反応の優先順位: 崩れた文 → 現実には難しい関係（笑い） → 聞き返し →
        // 短いが立派な答え → 話題逸脱（質問の形のときは通常反応） → 一言返事 → 好感度段位
        string rkey = o.key;
        if (o.confused) rkey = "confused";
        else if (analysis.absurd) rkey = "absurd";
        else if (analysis.clarify) rkey = "clarify";
        else if (o.brief) rkey = "brief";
        else if (o.offtopic && !analysis.questionForm) rkey = "offtopic";
        else if (o.minimal) rkey = "minimal";
        // 知らない言葉が含まれていたら意味を聞き返す（崩れた文・笑える文のときはそちらを優先）
        if (o.unknownWord != "" && rkey != "confused" && rkey != "absurd") rkey = "clarify";
        o.reactionKey = rkey;
        // 面白さは好感度とは別の物差しで動く（笑える失敗は好感度が低くても面白い）
        int funDelta = 0;
        if (analysis.absurd) funDelta += 8;
        if (rkey == "great") funDelta += 5;
        else if (rkey == "good") funDelta += 3;
        else if (rkey == "confused" || rkey == "clarify") funDelta += 2;
        else if (rkey == "offtopic") funDelta += 1;
        else if (rkey == "terrible") funDelta -= 3;
        o.funDelta = funDelta;
        // 信頼度はゆっくり積み上がり、傷つける発言で下がる
        int trustDelta = 0;
        if (rkey == "great") trustDelta += 2;
        else if (rkey == "good") trustDelta += 1;
        else if (analysis.absurd) trustDelta += 1;
        else if (rkey == "terrible") trustDelta -= 2;
        o.trustDelta = trustDelta;
        // 物語のフラグ（flag_on_good）は、評価が相手に届いたときだけ立つ
        o.flagReached = (o.key == "great" || o.key == "good")
            && !o.confused && !o.offtopic && !o.minimal && o.unknownWord == "";
        return o;
    }
}
