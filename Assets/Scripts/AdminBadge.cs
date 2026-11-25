using TMPro;
using UnityEngine;
using UnityEngine.UI;

// a small tag at the bottom of the screen while this phone lets an admin control it:
// "ADMIN 4821 · 192.168.1.23", so the presenter can read the code and the address. it turns green
// when an admin is connected. AdminLink shows and hides it
public class AdminBadge : MonoBehaviour
{
    private static AdminBadge instance;
    private TMP_Text label;
    private Image back;

    public static void Show()
    {
        if (instance != null)
            return;
        GameObject root = new GameObject("AdminBadge", typeof(RectTransform));
        DontDestroyOnLoad(root);
        Canvas canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 950;
        CanvasScaler scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.matchWidthOrHeight = 0.5f;
        instance = root.AddComponent<AdminBadge>();

        instance.back = LoadingScreen.Ui.Image(root.transform, "Back", new Color(0f, 0f, 0f, 0.45f), HudVisualUtility.RoundedSprite());
        instance.back.type = Image.Type.Sliced;
        instance.back.raycastTarget = false;
        RectTransform rect = instance.back.rectTransform;
        // bottom middle, under the launch pad (the top has the wave banner, the corners the buttons)
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 0f);
        rect.anchoredPosition = new Vector2(0f, 8f);
        rect.sizeDelta = new Vector2(430f, 46f);
        instance.label = LoadingScreen.Ui.Text(instance.back.transform, "Text", "", 26f, UiTheme.Cream);
        instance.label.alignment = TextAlignmentOptions.Center;
        instance.label.raycastTarget = false;
        LoadingScreen.Ui.Stretch(instance.label.rectTransform);
    }

    public static void Hide()
    {
        if (instance != null)
            Destroy(instance.gameObject);
    }

    void Update()
    {
        bool paired = AdminLink.HostPaired;
        label.text = (paired ? "ADMIN ON · " : "ADMIN ") + AdminLink.HostCode + " · " + AdminLink.HostAddress;
        back.color = paired ? new Color(0.1f, 0.45f, 0.15f, 0.6f) : new Color(0f, 0f, 0f, 0.45f);
    }

    void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }
}
