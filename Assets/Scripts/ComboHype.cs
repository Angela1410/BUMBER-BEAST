using TMPro;
using UnityEngine;
using UnityEngine.UI;

// makes combos feel great: a big combo counter on the side of the screen that pops on every hit and
// gets hotter in color as it grows, and at 3, 5, 8, 12 and 16 hits an announcer shouts
// "Nice!", "Great combo!", "Amazing!", "Legendary!" or "Unstoppable!" with a burst of sparks around
// the counter, a quick flash and a shake.
// StageStats counts the combo (and shows COMBO xN and the big callouts at 5, 8 and 12). this only
// listens to its EnemyHit event, so nothing there changes. it starts by itself in every stage
public class ComboHype : MonoBehaviour
{
    private const float PopSeconds = 0.2f;
    private const float FadeSeconds = 0.3f;
    private const int SparkCount = 18;

    private static readonly Color Warm = new Color(1f, 0.86f, 0.36f, 1f);
    private static readonly Color Hot = new Color(1f, 0.55f, 0.18f, 1f);
    private static readonly Color Wild = new Color(0.86f, 0.42f, 1f, 1f);
    private static readonly Color Blazing = new Color(0.35f, 0.95f, 1f, 1f);

    private static ComboHype instance;

    // for the smoke test: the last combo shown and the last line the announcer said
    public static int ShownCombo { get; private set; }
    public static Sfx LastVoice { get; private set; } = Sfx.Click;

    private RectTransform counter;
    private CanvasGroup group;
    private TMP_Text number;
    private TMP_Text label;
    private Image glow;
    private RectTransform sparkRoot;
    private RectTransform[] sparks;
    private Image[] sparkImages;
    private Vector2[] sparkVelocity;
    private float sparkAge = 10f;
    private float lastHitAt = -10f;
    private float punchAt = -10f;
    private float punchSize = 1.35f;
    private float fadeStartedAt = -1f;
    private int combo;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Hook()
    {
        StageStats.EnemyHit -= OnHit;
        StageStats.EnemyHit += OnHit;
    }

    static void OnHit(Vector3 position, bool superEffective, bool knockedOut)
    {
        int now = StageStats.Combo;
        if (now < 2)
            return;
        if (instance == null)
            instance = Create();
        instance.Hit(now);
    }

    static ComboHype Create()
    {
        GameObject root = new GameObject("ComboHype", typeof(RectTransform));
        Canvas canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // under the callouts (260) and the pause menu
        canvas.sortingOrder = 250;
        CanvasScaler scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.matchWidthOrHeight = 0.5f;
        ComboHype hype = root.AddComponent<ComboHype>();
        hype.Build(root.transform);
        return hype;
    }

    void Build(Transform root)
    {
        // top right, under the wave banner (the big callouts go lower, at 68% of the screen)
        GameObject holder = new GameObject("Counter", typeof(RectTransform));
        holder.transform.SetParent(root, false);
        counter = holder.GetComponent<RectTransform>();
        counter.anchorMin = counter.anchorMax = new Vector2(1f, 0.84f);
        counter.pivot = new Vector2(1f, 0.5f);
        counter.anchoredPosition = new Vector2(-36f, 0f);
        counter.sizeDelta = new Vector2(330f, 230f);
        group = holder.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        GameObject glowObject = new GameObject("Glow", typeof(RectTransform), typeof(Image));
        glowObject.transform.SetParent(counter, false);
        glow = glowObject.GetComponent<Image>();
        glow.sprite = HudVisualUtility.GlowSprite();
        glow.raycastTarget = false;
        glow.rectTransform.sizeDelta = new Vector2(420f, 320f);

        GameObject sparkHolder = new GameObject("Sparks", typeof(RectTransform));
        sparkHolder.transform.SetParent(counter, false);
        sparkRoot = sparkHolder.GetComponent<RectTransform>();
        sparks = new RectTransform[SparkCount];
        sparkImages = new Image[SparkCount];
        sparkVelocity = new Vector2[SparkCount];
        for (int i = 0; i < SparkCount; i++)
        {
            GameObject spark = new GameObject("Spark", typeof(RectTransform), typeof(Image));
            spark.transform.SetParent(sparkRoot, false);
            Image image = spark.GetComponent<Image>();
            image.sprite = HudVisualUtility.GlowSprite();
            image.raycastTarget = false;
            sparkImages[i] = image;
            sparks[i] = image.rectTransform;
            spark.SetActive(false);
        }

        number = MakeText("Number", 150f, new Vector2(0f, 24f));
        label = MakeText("Label", 46f, new Vector2(0f, -70f));
        label.text = "COMBO";
        holder.SetActive(false);
    }

    TMP_Text MakeText(string name, float size, Vector2 at)
    {
        GameObject textObject = new GameObject(name, typeof(RectTransform));
        textObject.transform.SetParent(counter, false);
        TMP_Text text = textObject.AddComponent<TextMeshProUGUI>();
        UiTheme.StyleLabel(text, size, TextAlignmentOptions.Center);
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.rectTransform.sizeDelta = new Vector2(330f, size * 1.25f);
        text.rectTransform.anchoredPosition = at;
        return text;
    }

    void Hit(int now)
    {
        combo = now;
        ShownCombo = now;
        fadeStartedAt = -1f;
        lastHitAt = Time.unscaledTime;
        punchAt = Time.unscaledTime;
        punchSize = 1.35f;

        bool first = !counter.gameObject.activeSelf;
        counter.gameObject.SetActive(true);
        Color color = ColorFor(now);
        number.text = "x" + now;
        if (first)
        {
            // TMP outlines need an active object, so the style goes on after it's turned on
            HudVisualUtility.ApplyTextStyle(number);
            HudVisualUtility.ApplyTextStyle(label);
            number.outlineWidth = 0.32f;
        }
        number.color = color;
        label.color = UiTheme.Cream;
        Color glowColor = color;
        glowColor.a = 0.45f;
        glow.color = glowColor;

        Sfx line;
        if (!TierLine(now, out line))
            return;

        // a big moment: the counter jumps, sparks fly, the screen flashes and the announcer speaks
        punchSize = 1.8f;
        SparkBurst(color);
        if (now >= 5)
        {
            ScreenFlash.Show(color, 0.12f, 0.3f);
            CameraShake.Shake(false);
        }
        // StageStats already shows a callout at 5, 8 and 12; past that the counter brings its own
        if (now >= 16)
            StageToast.Show("UNSTOPPABLE!", "COMBO x" + now, Blazing, 1.1f, 0.68f);
        if (GameTuning.Get.comboVoice)
        {
            GameAudio.Play(line);
            LastVoice = line;
        }
    }

    // which combos get a callout, and what the announcer says
    static bool TierLine(int now, out Sfx line)
    {
        line = Sfx.VoiceNice;
        switch (now)
        {
            case 3: line = Sfx.VoiceNice; return true;
            case 5: line = Sfx.VoiceGreat; return true;
            case 8: line = Sfx.VoiceAmazing; return true;
            case 12: line = Sfx.VoiceLegendary; return true;
        }
        // 16, then every 6 more hits
        if (now >= 16 && (now - 16) % 6 == 0)
        {
            line = Sfx.VoiceUnstoppable;
            return true;
        }
        return false;
    }

    static Color ColorFor(int now)
    {
        if (now >= 16)
            return Color.Lerp(Blazing, Color.white, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 12f));
        return now >= 12 ? Blazing : now >= 8 ? Wild : now >= 4 ? Hot : Warm;
    }

    void SparkBurst(Color color)
    {
        sparkAge = 0f;
        for (int i = 0; i < SparkCount; i++)
        {
            float angle = (i / (float)SparkCount) * Mathf.PI * 2f + Random.Range(-0.15f, 0.15f);
            float speed = Random.Range(520f, 900f);
            sparkVelocity[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed;
            sparks[i].anchoredPosition = new Vector2(0f, 20f);
            float size = Random.Range(26f, 48f);
            sparks[i].sizeDelta = new Vector2(size, size);
            Color c = i % 3 == 0 ? Color.white : color;
            sparkImages[i].color = c;
            sparks[i].gameObject.SetActive(true);
        }
    }

    void Update()
    {
        if (counter == null || !counter.gameObject.activeSelf)
            return;
        float now = Time.unscaledTime;

        // a new launch starts a new combo, and a combo goes away after a while
        float stay = Mathf.Max(0.5f, GameTuning.Get.comboCounterSeconds);
        bool over = StageStats.Combo < combo || now - lastHitAt > stay;
        if (over && fadeStartedAt < 0f)
            fadeStartedAt = now;
        group.alpha = over ? 1f - Mathf.Clamp01((now - fadeStartedAt) / FadeSeconds) : 1f;
        if (over && group.alpha <= 0.01f)
        {
            counter.gameObject.SetActive(false);
            combo = 0;
            ShownCombo = 0;
            return;
        }

        // pop on every hit, then a little wobble
        float punch = (now - punchAt) / PopSeconds;
        float scale = punch < 1f ? Mathf.Lerp(punchSize, 1f, punch * punch * (3f - 2f * punch)) : 1f;
        counter.localScale = new Vector3(scale, scale, 1f);
        counter.localRotation = Quaternion.Euler(0f, 0f, -6f + Mathf.Sin(now * 7f) * (combo >= 8 ? 3f : 1.5f));
        if (combo >= 16)
            number.color = ColorFor(combo);
        Color glowColor = glow.color;
        glowColor.a = 0.3f + 0.2f * Mathf.Sin(now * 9f);
        glow.color = glowColor;

        // the sparks fly out and fade
        if (sparkAge < 0.7f)
        {
            sparkAge += Time.unscaledDeltaTime;
            float fade = 1f - Mathf.Clamp01(sparkAge / 0.7f);
            for (int i = 0; i < SparkCount; i++)
            {
                sparkVelocity[i] *= 1f - 3.5f * Time.unscaledDeltaTime;
                sparks[i].anchoredPosition += sparkVelocity[i] * Time.unscaledDeltaTime;
                Color c = sparkImages[i].color;
                c.a = fade;
                sparkImages[i].color = c;
                if (fade <= 0f)
                    sparks[i].gameObject.SetActive(false);
            }
        }
    }

    void OnDestroy()
    {
        if (instance == this)
            instance = null;
    }
}
