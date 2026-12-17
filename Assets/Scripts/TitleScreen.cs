using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

// タイトル画面（v61）。Title.unity の TitleRoot に付ける。
// 背景は提供画像（タイトル文字と「ゲームスタート」ボタンが描かれた絵）を
// 画面いっぱいに敷き（アスペクト維持・中央基準で切り取る）、
// 描かれたボタンの位置に透明ボタンを重ねてクリック判定にする。
// ホバー時はボタンの周りに光る枠を表示し、クリックで Main シーンへ遷移する。
// 既存の Main.unity には手を入れない（タイトルは独立シーン）。
public class TitleScreen : MonoBehaviour
{
    // v64: このタイトル画面の「ゲームスタート」から Main へ進んだことを
    // MainGame へ伝える印。Main 側のタイトルを二重に表示せず、
    // そのままマップへ進むために使う（MainGame が読んだら false に戻す）。
    public static bool SkipMainTitle;

    // 背景画像の寸法（title_bg.png = 2048x1152）
    private const float ImageWidth = 2048f;
    private const float ImageHeight = 1152f;

    // 画像の中で「ゲームスタート」ボタンが描かれている範囲（実測、画像全体に対する割合）。
    // 横: 745/2048 〜 1305/2048、縦（上から）: 1018/1152 〜 1112/1152。
    // Unity の座標（下から）に直すため縦は反転して持つ。
    private const float ButtonLeftRate = 745f / 2048f;
    private const float ButtonRightRate = 1305f / 2048f;
    private const float ButtonBottomRate = 1f - 1112f / 1152f;
    private const float ButtonTopRate = 1f - 1018f / 1152f;

    private RectTransform canvasRect;
    private RectTransform backgroundRect;
    private RectTransform buttonRect;
    private GameObject hoverFrame;
    private Vector2 lastCanvasSize = Vector2.zero;
    private bool started;

    // 画面（Canvas）の大きさから、背景画像の表示矩形とボタン矩形を求める。
    // 座標は Canvas 左下原点。背景は画面を覆う最小サイズで中央に置き、
    // はみ出した分は切り取る（タイトル文字と5人が切れにくい中央基準）。
    // ボタンは背景矩形に対する割合で置くため、解像度や画面比が変わっても
    // 描かれたボタンと常に同じ位置に重なる。
    public static void ComputeLayout(float canvasWidth, float canvasHeight,
        out Rect background, out Rect button)
    {
        float scale = Mathf.Max(canvasWidth / ImageWidth, canvasHeight / ImageHeight);
        float width = ImageWidth * scale;
        float height = ImageHeight * scale;
        float x = (canvasWidth - width) * 0.5f;
        float y = (canvasHeight - height) * 0.5f;
        // 超横長画面では中央基準だとボタンが下に切れてしまうため、
        // ボタン全体が見える位置まで背景を上へ寄せる（切り取りは上側に寄る）
        y = Mathf.Max(y, -height * ButtonBottomRate);
        background = new Rect(x, y, width, height);
        button = new Rect(
            x + width * ButtonLeftRate,
            y + height * ButtonBottomRate,
            width * (ButtonRightRate - ButtonLeftRate),
            height * (ButtonTopRate - ButtonBottomRate));
    }

    private void Awake()
    {
        EnsureEventSystem();

        var canvasGo = new GameObject("TitleCanvas");
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();
        canvasRect = canvasGo.GetComponent<RectTransform>();

        // 背景画像
        var backgroundGo = new GameObject("TitleBackground");
        backgroundGo.transform.SetParent(canvasGo.transform, false);
        var backgroundImage = backgroundGo.AddComponent<Image>();
        var sprite = Resources.Load<Sprite>("assets/title_bg");
        if (sprite != null)
        {
            backgroundImage.sprite = sprite;
        }
        else
        {
            // 素材が無い場合も画面が真っ黒にならないよう単色で代用する
            backgroundImage.color = new Color(0.16f, 0.18f, 0.28f, 1f);
            Debug.LogWarning("TitleScreen: assets/title_bg が見つかりません");
        }
        backgroundImage.raycastTarget = false;
        backgroundRect = backgroundGo.GetComponent<RectTransform>();
        SetupRect(backgroundRect);

        // 描かれたボタンに重ねる透明ボタン
        var buttonGo = new GameObject("StartButton");
        buttonGo.transform.SetParent(canvasGo.transform, false);
        var buttonImage = buttonGo.AddComponent<Image>();
        buttonImage.color = new Color(1f, 1f, 1f, 0f);
        buttonImage.raycastTarget = true;
        var button = buttonGo.AddComponent<Button>();
        button.transition = Selectable.Transition.None;
        button.targetGraphic = buttonImage;
        button.onClick.AddListener(OnStartClicked);
        var trigger = buttonGo.AddComponent<EventTrigger>();
        var enter = new EventTrigger.Entry();
        enter.eventID = EventTriggerType.PointerEnter;
        enter.callback.AddListener(delegate(BaseEventData data) { SetHoverFrameVisible(true); });
        trigger.triggers.Add(enter);
        var exit = new EventTrigger.Entry();
        exit.eventID = EventTriggerType.PointerExit;
        exit.callback.AddListener(delegate(BaseEventData data) { SetHoverFrameVisible(false); });
        trigger.triggers.Add(exit);
        buttonRect = buttonGo.GetComponent<RectTransform>();
        SetupRect(buttonRect);

        // ホバー時の光る枠（ボタンの子。上下左右の細い帯4本）
        hoverFrame = new GameObject("HoverFrame");
        hoverFrame.transform.SetParent(buttonGo.transform, false);
        var frameRect = hoverFrame.AddComponent<RectTransform>();
        frameRect.anchorMin = Vector2.zero;
        frameRect.anchorMax = Vector2.one;
        frameRect.offsetMin = new Vector2(-6f, -6f);
        frameRect.offsetMax = new Vector2(6f, 6f);
        var frameColor = new Color(1f, 0.85f, 0.45f, 0.9f);
        AddFrameEdge(frameRect, new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, -4f), Vector2.zero, frameColor); // 上
        AddFrameEdge(frameRect, Vector2.zero, new Vector2(1f, 0f),
            Vector2.zero, new Vector2(0f, 4f), frameColor); // 下
        AddFrameEdge(frameRect, Vector2.zero, new Vector2(0f, 1f),
            Vector2.zero, new Vector2(4f, 0f), frameColor); // 左
        AddFrameEdge(frameRect, new Vector2(1f, 0f), Vector2.one,
            new Vector2(-4f, 0f), Vector2.zero, frameColor); // 右
        hoverFrame.SetActive(false);

        ApplyLayout();
    }

    private void Update()
    {
        // ウィンドウサイズ変更に追随する（Canvas の大きさが変わったときだけ再配置）
        if (canvasRect != null && canvasRect.rect.size != lastCanvasSize)
        {
            ApplyLayout();
        }
    }

    private void ApplyLayout()
    {
        Vector2 size = canvasRect.rect.size;
        if (size.x <= 0f || size.y <= 0f) return;
        lastCanvasSize = size;
        Rect background;
        Rect button;
        ComputeLayout(size.x, size.y, out background, out button);
        PlaceRect(backgroundRect, background);
        PlaceRect(buttonRect, button);
    }

    private static void SetupRect(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.zero;
        rect.pivot = Vector2.zero;
    }

    private static void PlaceRect(RectTransform rect, Rect area)
    {
        rect.anchoredPosition = new Vector2(area.x, area.y);
        rect.sizeDelta = new Vector2(area.width, area.height);
    }

    private static void AddFrameEdge(RectTransform parent, Vector2 anchorMin, Vector2 anchorMax,
        Vector2 offsetMin, Vector2 offsetMax, Color color)
    {
        var edgeGo = new GameObject("Edge");
        edgeGo.transform.SetParent(parent, false);
        var image = edgeGo.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        var rect = edgeGo.GetComponent<RectTransform>();
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }

    private void SetHoverFrameVisible(bool visible)
    {
        if (hoverFrame != null) hoverFrame.SetActive(visible);
    }

    private void OnStartClicked()
    {
        if (started) return;
        started = true;
        SkipMainTitle = true; // v64: Main 側のタイトルは経由しない
        SceneManager.LoadScene("Main");
    }

    private static void EnsureEventSystem()
    {
        if (FindObjectOfType<EventSystem>() == null)
        {
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }
    }
}
