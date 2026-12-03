using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// v48: テスト再生（データ編集ツール第3段階）の開始状態の受け渡し。
// エディタ（DataEditorWindow）が開始状態JSONをプロジェクト直下の一時ファイルに書き、
// MainGame が起動時にそれを検出したら通常セーブではなくその状態から開始する。
// 本番セーブ保護のため、テスト再生中は MainGame.SaveAffection が書き込みを抑止する。
// このクラスは「状態の組み立て・検証・内部状態への反映・セーブ抑止の判断」という
// 純粋ロジックをゲーム本体と検証ハーネス（testplaycheck）で共用するためのもの。
// ファイルの読み込みと削除（ワンショット消費）は MainGame 側の責任とする。
public static class TestPlayState
{
    // 一時ファイル名（プロジェクト直下に置く。Assets 外なのでゲームには含まれない）
    public const string FileName = "TestPlayState.json";
    // 開始状態の有効期限（秒）。書き出してから10分以内に起動されなければ失効する
    public const int ValiditySeconds = 600;

    public class State
    {
        public string characterId = "";   // 開始するキャラのID
        public string phaseId = "";       // エルフ等のフェーズ制キャラの開始フェーズID（無ければ ""）
        public int startAsk;              // 何番目の ask beat から始めるか（0始まり）
        public int affection;             // 好感度
        public int trust;                 // 信頼度
        public int fun;                   // 面白さ
        public List<string> flags = new List<string>(); // ルートフラグ（例: helped_herb）
    }

    public static string FilePath()
    {
        return Path.GetFullPath(Path.Combine(Application.dataPath, "..", FileName));
    }

    public static long UnixNow()
    {
        return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
    }

    // 開始状態JSONを組み立てる（エディタ側が使う）
    public static string BuildJson(State st, long nowUnix)
    {
        var fl = new List<string>();
        foreach (var f in st.flags) fl.Add("\"" + Esc(f) + "\"");
        return "{\"version\":1"
            + ",\"character_id\":\"" + Esc(st.characterId) + "\""
            + ",\"phase_id\":\"" + Esc(st.phaseId) + "\""
            + ",\"start_ask\":" + st.startAsk
            + ",\"affection\":" + st.affection
            + ",\"trust\":" + st.trust
            + ",\"fun\":" + st.fun
            + ",\"flags\":[" + string.Join(",", fl.ToArray()) + "]"
            + ",\"created_unix\":" + nowUnix
            + ",\"expires_unix\":" + (nowUnix + ValiditySeconds)
            + "}";
    }

    // 開始状態JSONを検証して読み取る。形式不正・期限切れ・異常な有効期限なら null。
    public static State Parse(string json, long nowUnix)
    {
        try
        {
            var root = J.Dict(JsonParser.Parse(json));
            if (root.Count == 0) return null;
            if (J.GetInt(root, "version") != 1) return null;
            long created = GetLong(root, "created_unix");
            long expires = GetLong(root, "expires_unix");
            if (expires <= nowUnix) return null;                        // 期限切れ
            if (created > nowUnix + 60) return null;                    // 未来の作成時刻は不正
            if (expires - created > ValiditySeconds + 60) return null;  // 異常に長い有効期限は不正
            var st = new State();
            st.characterId = J.GetStr(root, "character_id");
            if (st.characterId == "") return null;
            st.phaseId = J.GetStr(root, "phase_id");
            st.startAsk = J.GetInt(root, "start_ask");
            st.affection = J.GetInt(root, "affection");
            st.trust = J.GetInt(root, "trust");
            st.fun = J.GetInt(root, "fun");
            foreach (var f in J.GetList(root, "flags"))
            {
                string s = J.Str(f);
                if (s != "") st.flags.Add(s);
            }
            return st;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // 一時ファイルを消す（無ければ何もしない）。エディタ側の再生終了時クリーンアップ用。
    public static bool DeleteFile()
    {
        try
        {
            string p = FilePath();
            if (File.Exists(p)) { File.Delete(p); return true; }
        }
        catch (Exception) { }
        return false;
    }

    // 開始状態を MainGame の内部状態（ステータス・ルート進行）へ反映する。
    // 数値はゲーム内の範囲にクランプする。ゲーム本体と検証ハーネスで共用する。
    public static void ApplyTo(State st,
        Dictionary<string, int> affection,
        Dictionary<string, int> trust,
        Dictionary<string, int> fun,
        Dictionary<string, string> routePhase,
        Dictionary<string, string> routeDone,
        Dictionary<string, HashSet<string>> routeFlags)
    {
        if (st == null || st.characterId == "") return;
        string cid = st.characterId;
        affection[cid] = Clamp(st.affection, -20, 100);
        trust[cid] = Clamp(st.trust, 0, 100);
        fun[cid] = Clamp(st.fun, 0, 100);
        if (st.phaseId != "")
        {
            routePhase[cid] = st.phaseId;
            routeDone[cid] = "";
            routeFlags[cid] = new HashSet<string>(st.flags);
        }
    }

    // beats の中から startAsk 番目（0始まり）の ask beat の位置を返す。
    // ask が無ければ 0、startAsk が範囲外なら最後の ask の位置。
    public static int FindAskStartIndex(List<object> beats, int startAsk)
    {
        int firstAsk = -1, lastAsk = -1, count = 0, target = -1;
        for (int i = 0; i < beats.Count; i++)
        {
            var b = beats[i] as Dictionary<string, object>;
            if (b == null) continue;
            if (J.GetStr(b, "type", "narration") != "ask") continue;
            if (firstAsk < 0) firstAsk = i;
            lastAsk = i;
            if (count == startAsk) target = i;
            count++;
        }
        if (firstAsk < 0) return 0;
        if (target >= 0) return target;
        return startAsk < 0 ? firstAsk : lastAsk;
    }

    // テスト再生中は本番セーブへの書き込みを抑止するかの判断。
    // MainGame.SaveAffection と検証ハーネスで共用する。
    public static bool ShouldSuppressSave(bool testPlayMode)
    {
        return testPlayMode;
    }

    private static long GetLong(Dictionary<string, object> d, string key)
    {
        object v = J.Get(d, key);
        return v is double ? (long)(double)v : 0;
    }

    private static int Clamp(int v, int min, int max)
    {
        return v < min ? min : (v > max ? max : v);
    }

    private static string Esc(string s)
    {
        return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}
