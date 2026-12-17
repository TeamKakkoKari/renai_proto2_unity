using UnityEngine;
using UnityEngine.SceneManagement;

// タイトル画面だけにBGMを流す部品（v63で追加、v64で本編側タイトルにも対応）。
//
// ■ BGMの管理場所
//   ・曲ファイル: Assets/Resources/audio/title_bgm.mp3
//     Projectウィンドウでこのファイルを選ぶと、Inspectorで試聴や
//     読み込み方式（Load Type など）を確認・変更できます。
//   ・再生の管理: このファイル（Assets/Scripts/TitleBgmPlayer.cs）の
//     先頭の設定欄（Enabled / Volume / フェード秒数）。
//   ・シーンのHierarchyには置いていません。再生中に自動で用意されるため、
//     Play中にHierarchyへ現れる「TitleBgmPlayer」を選ぶと、Inspectorで
//     AudioSource（再生中かどうか・音量）を確認できます。
//
// ■ 曲の変え方・消し方
//   ・曲を変えたいときは、曲ファイルを同名で差し替えるだけです
//     （.ogg / .wav でも可）。
//   ・曲を消したいときは、曲ファイルを削除するだけです
//     （ファイルが無い間は無音で、ゲームは今まで通り動きます）。
//   ・BGM機能そのものを無くしたいときは、このファイル
//     （TitleBgmPlayer.cs と .cs.meta）を削除するだけです。
//     他のコードはこの部品に依存していないため、削除すれば完全に戻ります。
//   ・一時的に止めたいだけなら、下の Enabled を false にしてください。
//
// ■ 動き
//   ・タイトル画面が出ている間だけ再生します。対象は2つです。
//       1. Title シーン（起動直後のタイトル画面）
//       2. Main シーン内のタイトル画面（TitlePanel が表示中）
//   ・マップや本編へ進むとフェードアウトして止まり、タイトルへ戻ると
//     続きからフェードインして再開します。
//   ・シーン側にオブジェクトを置く必要はありません（起動時に自動で用意します）。
public class TitleBgmPlayer : MonoBehaviour
{
    // ===== 設定（ここだけ触れば調整できます）=====
    // false にするとBGMは一切鳴りません。
    private const bool Enabled = true;
    // 曲ファイルの場所（Assets/Resources/ からの相対パス、拡張子なし）。
    // 実ファイルは Assets/Resources/audio/title_bgm.mp3（.ogg / .wav でも可）。
    private const string ResourcePath = "audio/title_bgm";
    // 音量（0〜1）。タイトル画面は長く聞く場所なので控えめにしています。
    private const float Volume = 0.35f;
    // フェードイン／アウトの秒数。
    private const float FadeInSeconds = 1.5f;
    private const float FadeOutSeconds = 0.8f;
    // =============================================

    private AudioSource source;
    private GameObject mainTitlePanel;
    private float checkTimer;
    private bool shouldPlay;

    // 起動直後（最初のシーンが読み込まれた後）に一度だけ呼ばれる。
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (!Enabled) return;
        if (FindObjectOfType<TitleBgmPlayer>() != null) return;

        var clip = Resources.Load<AudioClip>(ResourcePath);
        if (clip == null)
        {
            // 曲ファイルがまだ無い間は無音のまま（エラーにはしない）
            Debug.LogWarning("TitleBgmPlayer: Assets/Resources/" + ResourcePath +
                ".mp3（.ogg / .wav でも可）が無いため、タイトルBGMは無音です。" +
                "曲ファイルをその名前で置くと自動で鳴ります。");
            return;
        }

        var go = new GameObject("TitleBgmPlayer");
        // シーンが切り替わっても残り、タイトル画面の表示状態を見張る。
        // 鳴るのはタイトル画面が出ている間だけなので、本編では鳴り続けない。
        DontDestroyOnLoad(go);
        var player = go.AddComponent<TitleBgmPlayer>();
        player.source = go.AddComponent<AudioSource>();
        player.source.clip = clip;
        player.source.loop = true;
        player.source.playOnAwake = false;
        player.source.spatialBlend = 0f; // 2D再生（位置に左右されない）
        player.source.volume = 0f;
    }

    private void Update()
    {
        if (source == null) return;

        // タイトル画面が出ているかを少し間隔を空けて確認する
        checkTimer -= Time.unscaledDeltaTime;
        if (checkTimer <= 0f)
        {
            checkTimer = 0.2f;
            shouldPlay = IsTitleVisible();
        }

        float target = shouldPlay ? Volume : 0f;
        float fadeSeconds = shouldPlay ? FadeInSeconds : FadeOutSeconds;
        float step = (fadeSeconds > 0f ? Volume / fadeSeconds : Volume) * Time.unscaledDeltaTime;
        source.volume = Mathf.MoveTowards(source.volume, target, step);

        if (shouldPlay && !source.isPlaying)
        {
            // 初回は頭から、タイトルへ戻ったときは止めた続きから再開する
            source.UnPause();
            if (!source.isPlaying) source.Play();
        }
        else if (!shouldPlay && source.isPlaying && source.volume <= 0.001f)
        {
            source.Pause();
        }
    }

    // Title シーン、または Main シーン内のタイトル画面（TitlePanel）が
    // 表示されているときに true。
    private bool IsTitleVisible()
    {
        if (SceneManager.GetActiveScene().name == "Title") return true;
        if (mainTitlePanel == null)
        {
            // GameObject.Find は表示中のものしか見つけないため、
            // 見つかること自体が「タイトル表示中」の判定になる。
            // 一度見つけたら参照を保持し、表示・非表示を直接見る。
            mainTitlePanel = GameObject.Find("TitlePanel");
            if (mainTitlePanel == null) return false;
        }
        return mainTitlePanel.activeInHierarchy;
    }
}
