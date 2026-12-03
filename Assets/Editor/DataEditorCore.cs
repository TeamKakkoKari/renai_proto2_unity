using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

// v46: データ編集ツール第1段階の中核ロジック（Unity 非依存）。
// 「RenaiProto2 > データ編集」ウィンドウ（DataEditorWindow）から使う。
// 役割は3つ:
//   1) DataJsonWriter: characters.json / words.json の既存書式を守って書き出す
//      （ファイルごとの書式プロファイル。無編集で読み込んで保存し直すと
//        バイト単位で同一になることを datacheck の往復テストで確認済み）
//   2) DataValidator: 保存時チェック（参照の整合性・重複・必須項目）
//   3) DataFileStore: 保存時の自動バックアップ（DataBackups/ へ日時付き、直近20件）
// Unity の API に依存しないので、エディタ外のスタブ実行でも検証できる。

// ---------- 書式プロファイル ----------

// ファイルごとの書式の違いを表す設定。
// characters.json: インデント1スペース、キー順は元の並びを保持、末尾改行なし。
//   ただし blink の中にある「配列の中の配列」（瞬きフレーム一覧）だけは
//   1行に inline で書かれている（実ファイルで確認済みの例外ルール）。
// words.json: インデント2スペース、キー順は元の並びを保持、末尾改行なし。
public class DataJsonProfile
{
    public int IndentSpaces;
    public bool InlineBlinkChildArrays;

    public static readonly DataJsonProfile Characters = new DataJsonProfile
    {
        IndentSpaces = 1,
        InlineBlinkChildArrays = true
    };

    public static readonly DataJsonProfile Words = new DataJsonProfile
    {
        IndentSpaces = 2,
        InlineBlinkChildArrays = false
    };
}

// ---------- JSON 書き出し（書式保持） ----------

public static class DataJsonWriter
{
    public static string Serialize(object root, DataJsonProfile profile)
    {
        var sb = new StringBuilder();
        WriteValue(sb, root, 0, profile, false, false);
        return sb.ToString();
    }

    private static void WriteValue(StringBuilder sb, object value, int level, DataJsonProfile profile, bool inBlink, bool parentIsList)
    {
        if (value == null) { sb.Append("null"); return; }
        if (value is bool) { sb.Append((bool)value ? "true" : "false"); return; }
        if (value is double) { sb.Append(FormatNumber((double)value)); return; }
        var str = value as string;
        if (str != null) { WriteString(sb, str); return; }

        var list = value as List<object>;
        if (list != null)
        {
            // characters.json の例外: blink 配下で「配列の要素である配列」は1行に書く
            if (profile.InlineBlinkChildArrays && inBlink && parentIsList)
            {
                sb.Append("[");
                for (int i = 0; i < list.Count; i++)
                {
                    if (i > 0) sb.Append(", ");
                    WriteValue(sb, list[i], level, profile, false, false);
                }
                sb.Append("]");
                return;
            }
            if (list.Count == 0) { sb.Append("[]"); return; }
            string indent = new string(' ', profile.IndentSpaces * (level + 1));
            sb.Append("[\n");
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(",\n");
                sb.Append(indent);
                WriteValue(sb, list[i], level + 1, profile, inBlink, true);
            }
            sb.Append("\n").Append(new string(' ', profile.IndentSpaces * level)).Append("]");
            return;
        }

        var dict = value as Dictionary<string, object>;
        if (dict != null)
        {
            if (dict.Count == 0) { sb.Append("{}"); return; }
            string indent = new string(' ', profile.IndentSpaces * (level + 1));
            sb.Append("{\n");
            bool first = true;
            foreach (var kv in dict)
            {
                if (!first) sb.Append(",\n");
                first = false;
                sb.Append(indent);
                WriteString(sb, kv.Key);
                sb.Append(": ");
                WriteValue(sb, kv.Value, level + 1, profile, inBlink || kv.Key == "blink", false);
            }
            sb.Append("\n").Append(new string(' ', profile.IndentSpaces * level)).Append("}");
            return;
        }

        // JsonParser が返す型は上記のみ。それ以外は文字列化して逃がす。
        WriteString(sb, value.ToString());
    }

    private static string FormatNumber(double d)
    {
        if (d == Math.Truncate(d) && Math.Abs(d) < 1e15)
            return ((long)d).ToString(CultureInfo.InvariantCulture);
        return d.ToString("R", CultureInfo.InvariantCulture);
    }

    private static void WriteString(StringBuilder sb, string s)
    {
        sb.Append('"');
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
    }
}

// ---------- データ集合の収集 ----------

public static class DataSets
{
    public static List<object> CharList(Dictionary<string, object> charactersRoot)
    {
        return J.GetList(charactersRoot, "characters");
    }

    public static List<object> WordList(Dictionary<string, object> wordsRoot)
    {
        return J.GetList(wordsRoot, "words");
    }

    public static List<string> WordTexts(Dictionary<string, object> wordsRoot)
    {
        var result = new List<string>();
        foreach (var o in WordList(wordsRoot))
        {
            var w = J.Dict(o);
            if (w != null) result.Add(J.GetStr(w, "text"));
        }
        return result;
    }

    public static void Categories(Dictionary<string, object> wordsRoot, out List<string> ids, out List<string> labels)
    {
        ids = new List<string>();
        labels = new List<string>();
        foreach (var o in J.GetList(wordsRoot, "categories"))
        {
            var c = J.Dict(o);
            if (c == null) continue;
            ids.Add(J.GetStr(c, "id"));
            labels.Add(J.GetStr(c, "label"));
        }
    }

    public static List<string> StageIds(Dictionary<string, object> stagesRoot)
    {
        var result = new List<string>();
        foreach (var o in J.GetList(stagesRoot, "stages"))
        {
            var s = J.Dict(o);
            if (s != null) result.Add(J.GetStr(s, "id"));
        }
        return result;
    }

    // 既知タグ = 単語の tags + キャラの liked_tags + 質問（通常・場面転換）の topic_tags の和集合。
    // 読み込み時点のデータから作るので、編集で紛れ込んだ未知タグを保存時に検出できる。
    public static List<string> CollectKnownTags(Dictionary<string, object> charactersRoot, Dictionary<string, object> wordsRoot)
    {
        var set = new HashSet<string>();
        foreach (var o in WordList(wordsRoot))
        {
            var w = J.Dict(o);
            if (w != null) foreach (var t in J.StrList(w.ContainsKey("tags") ? w["tags"] : null)) set.Add(t);
        }
        foreach (var o in CharList(charactersRoot))
        {
            var ch = J.Dict(o);
            if (ch == null) continue;
            foreach (var t in J.StrList(ch.ContainsKey("liked_tags") ? ch["liked_tags"] : null)) set.Add(t);
            CollectQuestionTags(ch, "questions", set);
            CollectQuestionTags(ch, "turn_questions", set);
        }
        var result = new List<string>(set);
        result.Sort(StringComparer.Ordinal);
        return result;
    }

    private static void CollectQuestionTags(Dictionary<string, object> ch, string key, HashSet<string> set)
    {
        foreach (var o in J.GetList(ch, key))
        {
            var q = J.Dict(o);
            if (q != null) foreach (var t in J.StrList(q.ContainsKey("topic_tags") ? q["topic_tags"] : null)) set.Add(t);
        }
    }
}

// ---------- 保存時チェック ----------

public static class DataValidator
{
    // 反応キーは MainGame の反応決定と同じ10種。表情対応はウィンドウ側の表示用。
    public static readonly string[] ReactionKeys =
    {
        "great", "good", "bad", "terrible", "confused",
        "clarify", "absurd", "offtopic", "brief", "minimal"
    };

    // エラーの一覧を返す。1件でもあれば保存を止める（呼び出し側の責務）。
    public static List<string> Validate(
        Dictionary<string, object> charactersRoot,
        Dictionary<string, object> wordsRoot,
        Dictionary<string, object> stagesRoot,
        ICollection<string> knownTags)
    {
        var errors = new List<string>();
        var knownTagSet = new HashSet<string>(knownTags);

        // --- 単語辞書 ---
        List<string> categoryIds, categoryLabels;
        DataSets.Categories(wordsRoot, out categoryIds, out categoryLabels);
        var categorySet = new HashSet<string>(categoryIds);
        var words = DataSets.WordList(wordsRoot);
        var textCount = new Dictionary<string, int>();
        var pairCount = new Dictionary<string, int>();
        var wordTexts = new HashSet<string>();
        for (int i = 0; i < words.Count; i++)
        {
            var w = J.Dict(words[i]);
            if (w == null) { errors.Add("単語辞書: " + (i + 1) + "件目の単語の形式が不正です"); continue; }
            string text = J.GetStr(w, "text");
            string reading = J.GetStr(w, "reading");
            string category = J.GetStr(w, "category");
            if (text == "") errors.Add("単語辞書: " + (i + 1) + "件目の単語は表記が空です");
            if (reading == "") errors.Add("単語辞書: 「" + text + "」の読み仮名が空です");
            if (!categorySet.Contains(category)) errors.Add("単語辞書: 「" + text + "」のカテゴリ「" + category + "」が定義にありません");
            if (text != "")
            {
                wordTexts.Add(text);
                textCount[text] = textCount.ContainsKey(text) ? textCount[text] + 1 : 1;
                string pair = text + "\t" + reading;
                pairCount[pair] = pairCount.ContainsKey(pair) ? pairCount[pair] + 1 : 1;
            }
        }
        foreach (var kv in textCount)
            if (kv.Value > 1) errors.Add("単語辞書: 表記「" + kv.Key + "」が重複しています");
        foreach (var kv in pairCount)
            if (kv.Value > 1) errors.Add("単語辞書: 表記と読み仮名の組み合わせ「" + kv.Key.Replace("\t", " / ") + "」が重複しています");

        // --- キャラ・質問・反応 ---
        var stageSet = new HashSet<string>(DataSets.StageIds(stagesRoot));
        foreach (var o in DataSets.CharList(charactersRoot))
        {
            var ch = J.Dict(o);
            if (ch == null) continue;
            string id = J.GetStr(ch, "id");
            string name = J.GetStr(ch, "name");
            string who = name != "" ? name : id;
            if (name == "") errors.Add("キャラ「" + id + "」: 名前が空です");
            string stageId = J.GetStr(ch, "stage_id");
            if (!stageSet.Contains(stageId)) errors.Add(who + ": stage_id「" + stageId + "」が stages.json にありません");

            CheckWordList(ch, "liked_words", who, wordTexts, errors);
            CheckWordList(ch, "disliked_words", who, wordTexts, errors);
            CheckWordList(ch, "preferred_endings", who, wordTexts, errors);

            var questions = J.GetList(ch, "questions");
            for (int i = 0; i < questions.Count; i++)
            {
                var q = J.Dict(questions[i]);
                if (q == null) continue;
                string qlabel = who + " の質問" + (i + 1);
                if (J.GetStr(q, "text") == "") errors.Add(qlabel + ": 質問文が空です");
                foreach (var t in J.StrList(q.ContainsKey("topic_tags") ? q["topic_tags"] : null))
                    if (!knownTagSet.Contains(t)) errors.Add(qlabel + ": 話題タグ「" + t + "」が既知のタグにありません");
                string pol = J.GetStr(q, "expected_polarity");
                if (pol != "positive" && pol != "negative" && pol != "any")
                    errors.Add(qlabel + ": expected_polarity「" + pol + "」が不正です（positive / negative / any）");
            }

            var reactions = J.GetDict(ch, "reactions");
            foreach (var key in ReactionKeys)
            {
                var lines = reactions != null ? J.StrList(reactions.ContainsKey(key) ? reactions[key] : null) : new List<string>();
                if (lines.Count == 0)
                {
                    errors.Add(who + ": 反応「" + key + "」のセリフがありません");
                    continue;
                }
                foreach (var line in lines)
                    if (line == "") { errors.Add(who + ": 反応「" + key + "」に空のセリフがあります"); break; }
            }
        }
        return errors;
    }

    private static void CheckWordList(Dictionary<string, object> ch, string key, string who, HashSet<string> wordTexts, List<string> errors)
    {
        foreach (var t in J.StrList(ch.ContainsKey(key) ? ch[key] : null))
            if (!wordTexts.Contains(t))
                errors.Add(who + ": " + key + " に単語辞書にない単語「" + t + "」があります");
    }
}

// ---------- 保存（バックアップ付き） ----------

public static class DataFileStore
{
    public const int MaxBackups = 20;

    public class FileContent
    {
        public string Path;
        public string Text;
    }

    // 現在のファイルを DataBackups/yyyyMMdd_HHmmss/ へコピーしてから新しい内容を書く。
    // 戻り値は作ったバックアップフォルダのパス。
    public static string BackupAndWriteAll(string backupRoot, DateTime now, List<FileContent> files)
    {
        string stamp = now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
        string dir = Path.Combine(backupRoot, stamp);
        int suffix = 2;
        while (Directory.Exists(dir))
        {
            dir = Path.Combine(backupRoot, stamp + "_" + suffix);
            suffix++;
        }
        Directory.CreateDirectory(dir);
        foreach (var f in files)
        {
            if (File.Exists(f.Path))
                File.Copy(f.Path, Path.Combine(dir, Path.GetFileName(f.Path)), true);
        }
        var utf8NoBom = new UTF8Encoding(false);
        foreach (var f in files)
            File.WriteAllText(f.Path, f.Text, utf8NoBom);
        PruneBackups(backupRoot);
        return dir;
    }

    public static void PruneBackups(string backupRoot)
    {
        if (!Directory.Exists(backupRoot)) return;
        var dirs = new List<string>(Directory.GetDirectories(backupRoot));
        dirs.Sort(StringComparer.Ordinal);
        while (dirs.Count > MaxBackups)
        {
            Directory.Delete(dirs[0], true);
            dirs.RemoveAt(0);
        }
    }
}
