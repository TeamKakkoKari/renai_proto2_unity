using UnityEngine;
using UnityEngine.SceneManagement;

// タイトル画面だけにBGMを流す部品（v63）。
//
// ■ 曲の入れ方・変え方・消し方
//   ・曲ファイル（mp3 / ogg / wav）を Assets/Resources/audio/title_bgm.mp3
//     という名前で置くと、タイトル画面で自動でループ再生されます。
//   ・曲を変えたいときは、そのファイルを同名で差し替えるだけです。
//   ・曲を消したいときは、そのファイルを削除するだけです
//     （ファイルが無い間は無音で、ゲームは今まで通り動きます）。
//   ・BGM機能そのものを無くしたいときは、このファイル
//     （TitleBgmPlayer.cs と .cs.meta）を削除するだけです。
//     Title.unity / TitleScreen.cs / MainGame.cs には一切手を入れていないため、
//     削除すれば元の状態に完全に戻ります。
//   ・一時的に止めたいだけなら、下の Enabled を false にしてください。
//
// ■ 動き
//   ・Title シーンに入ったときだけ再生を始め、フェードインします。
//   ・Title 以外のシーン（Main など）へ移ったらフェードアウトして消えます。
//     本編では鳴りません。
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

    private static TitleBgmPlayer instance;
    private static bool warnedMissingClip;

    private AudioSource source;
    private float targetVolume;
    private float fadeSeconds = FadeInSeconds;
    private bool fadingOut;

    // 起動直後（最初のシーンが読み込まれた後）に一度だけ呼ばれる。
    // 以後はシーン遷移のたびに OnSceneLoaded で判定する。
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        if (SceneManager.GetActiveScene().name == "Title")
        {
            EnsurePlaying();
        }
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == "Title")
        {
            EnsurePlaying();
        }
        else if (instance != null)
        {
            // タイトル以外へ移ったら、フェードアウトしてから消える
            instance.BeginFadeOut();
        }
    }

    private static void EnsurePlaying()
    {
        if (!Enabled) return;
        if (instance != null)
        {
            // 既に鳴っている（フェードアウト中なら戻す）
            instance.BeginFadeIn();
            return;
        }

        var clip = Resources.Load<AudioClip>(ResourcePath);
        if (clip == null)
        {
            // 曲ファイルがまだ無い間は無音のまま（エラーにはしない）
            if (!warnedMissingClip)
            {
                warnedMissingClip = true;
                Debug.LogWarning("TitleBgmPlayer: Assets/Resources/" + ResourcePath +
                    ".mp3（.ogg / .wav でも可）が無いため、タイトルBGMは無音です。" +
                    "曲ファイルをその名前で置くと自動で鳴ります。");
            }
            return;
        }

        var go = new GameObject("TitleBgmPlayer");
        // Main へ移る瞬間にブツ切りにならないよう、フェードアウトが終わるまで残す。
        // フェードアウト完了後に自分で消えるので、本編で鳴り続けることはない。
        DontDestroyOnLoad(go);
        instance = go.AddComponent<TitleBgmPlayer>();
        instance.source = go.AddComponent<AudioSource>();
        instance.source.clip = clip;
        instance.source.loop = true;
        instance.source.playOnAwake = false;
        instance.source.spatialBlend = 0f; // 2D再生（位置に左右されない）
        instance.source.volume = 0f;
        instance.BeginFadeIn();
        instance.source.Play();
    }

    private void BeginFadeIn()
    {
        fadingOut = false;
        targetVolume = Volume;
        fadeSeconds = FadeInSeconds;
    }

    private void BeginFadeOut()
    {
        fadingOut = true;
        targetVolume = 0f;
        fadeSeconds = FadeOutSeconds;
    }

    private void Update()
    {
        if (source == null) return;
        float step = (fadeSeconds > 0f ? Volume / fadeSeconds : Volume) * Time.unscaledDeltaTime;
        source.volume = Mathf.MoveTowards(source.volume, targetVolume, step);
        if (fadingOut && source.volume <= 0.001f)
        {
            Destroy(gameObject);
        }
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }
}
