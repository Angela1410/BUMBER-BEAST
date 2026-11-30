using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// the ending film. the first time the last boss (Pyrax, stage 20) falls on a difficulty, it plays over
// the stage before the result card:
//   1. the corruption leaves Pyrax            2. the purple rift above the caldera closes
//   3. each land heals, its guardian at peace  4. the five Beasts at sunrise, saying goodbye
//   5. the title card (and HARD or HELL unlocking)
// it's made only from the game's own art, moved like a film camera (slow pushes and pans, light, dust,
// embers, fades), with subtitles. the Beasts "talk" in their own creature voices (Blip_<Beast>_N.wav),
// never a robot voice. to give them real voices, record the six lines and save them as
// Assets/Resources/Audio/Ending/Line_1.wav ... Line_6.wav: they play instead of the creature voices.
// SKIP (tap it twice) or the back button ends it early. the map's FINALE tile plays it again
public partial class EndingCutscene : MonoBehaviour
{
    private const string SeenKey = "BumperBeast.EndingSeen.";
    private static EndingCutscene current;

    public static bool IsPlaying => current != null;

    // the lines of the last scene (who says what). {0} is the player's name
    private static readonly BeastId[] Speakers = { BeastId.Choma, BeastId.Thistle, BeastId.Mossback, BeastId.Voltis, BeastId.Ripple, BeastId.Choma };
    private static readonly string[] Lines =
    {
        "We did it... the wilds are free!",
        "Look! The flowers are opening again.",
        "Hmph. Not bad... for a bunch of youngsters.",
        "Zzzt! Best. Adventure. EVER!",
        "Can we keep bouncing? Just for fun?",
        "{0}... thank you. We couldn't have done it without you."
    };

    // the healing montage: one land per chapter, its picture, its words
    private static readonly string[] HealLines =
    {
        "The thorns pull back. The forest breathes again.",
        "The quarries go quiet. The old stones rest.",
        "The storm breaks into soft summer rain.",
        "The tide runs clear over the drowned arches.",
        "The fire cools to a warm, gentle glow."
    };
    private static readonly string[] BossFrames = { "Thornmaw_0", "Boss_Terrathorn", "Boss_Voltrex", "Boss_Maelith", "Boss_Pyrax" };

    // --- when it plays ---

    public static bool ShouldPlayFor(GameDifficulty difficulty)
    {
        return PlayerPrefs.GetInt(SeenKey + difficulty, 0) == 0;
    }

    public static bool SeenAny()
    {
        for (int d = 0; d <= (int)GameDifficulty.Hell; d++)
        {
            if (!ShouldPlayFor((GameDifficulty)d))
                return true;
        }
        return false;
    }

    public static void ForgetSeen()
    {
        for (int d = 0; d <= (int)GameDifficulty.Hell; d++)
            PlayerPrefs.DeleteKey(SeenKey + (GameDifficulty)d);
        // v1.9: a fresh start shows the story again
        ForgetIntro();
    }

    // StageManager, when a stage is won: after the last stage it opens the next difficulty and plays the film
    // the first time. true = the film is playing (it shows the result card when it ends)
    public static bool PlayIfDue(int stage, Action thenShowCard)
    {
        if (stage < ChapterData.StageCount || RaidDirector.Active || current != null)
            return false;
        GameDifficulty difficulty = Difficulty.Current;
        bool unlocked = Difficulty.MarkFinished(difficulty);
        if (!ShouldPlayFor(difficulty))
        {
            if (unlocked)
                StageToast.Show(Difficulty.Name(difficulty + 1) + " UNLOCKED!", "A harder campaign is open in Settings > DIFFICULTY",
                    Difficulty.ColorOf(difficulty + 1), 2.6f, 0.3f);
            return false;
        }
        PlayerPrefs.SetInt(SeenKey + difficulty, 1);
        PlayerPrefs.Save();
        Play(thenShowCard, difficulty, unlocked);
        return true;
    }

    // plays it (replay = from the map: nothing unlocks, the map's music comes back after)
    public static void Play(Action onDone, GameDifficulty difficulty, bool unlockedNext)
    {
        if (current != null)
            return;
        GameObject root = new GameObject("EndingCutscene", typeof(RectTransform));
        DontDestroyOnLoad(root);
        current = root.AddComponent<EndingCutscene>();
        current.done = onDone;
        current.difficulty = difficulty;
        current.unlockedNext = unlockedNext;
        current.Build();
        current.StartCoroutine(current.Film());
    }

    // the smoke test: jump to the end (the result card shows as usual)
    public static void SkipNow()
    {
        if (current != null)
            current.Finish();
    }

    // the smoke test draws the film through a camera so it can take pictures, and can jump to the title card
    public static Camera TestCamera;

    public static void JumpToTitleForTest()
    {
        if (current == null)
            return;
        current.StopAllCoroutines();
        current.Clear();
        current.subtitleGroup.alpha = 0f;
        current.fade.color = Color.clear;
        current.SetBars(1f);
        current.Backdrop(LoadingArt.ForStage(1), 0.1f);
        current.StartCoroutine(current.ShotTitle());
    }

    // --- the parts of the screen ---

    private sealed class Mote
    {
        public Image image;
        public Sprite[] frames;
        public float fps, age, life, spin, maxAlpha, wobble, wobbleSpeed, grow, fadeIn;
        public Vector2 velocity, position;
    }

    private sealed class Actor
    {
        public RectTransform rect;
        public Image image;
        public Sprite[] frames;
        public float fps, bob, bobSpeed, phase, hop, scale = 1f;
        public Vector2 home;
    }

    private Action done;
    private GameDifficulty difficulty;
    private bool unlockedNext;
    // v1.9: true for the opening story film (IntroFilm.cs)
    private bool intro;
    // v1.9: the group photo stops everything moving for a moment
    private bool frozen;
    private Vector2 size;
    private RectTransform shot;
    private RectTransform cam;
    private Vector2 camPosition;
    private float camScale = 1f;
    private Image tint, flash, fade, glowLayer;
    private RectTransform barTop, barBottom;
    private CanvasGroup subtitleGroup, captionGroup;
    private Image speakerFace;
    private TMP_Text speakerName, speakerLine, captionTitle, captionLine;
    private Button skip;
    private float skipArmedUntil;
    private bool finishing;
    private float shakeUntil, shakeStrength;
    private readonly List<Mote> motes = new List<Mote>();
    private readonly List<Actor> actors = new List<Actor>();
    private readonly Dictionary<BeastId, AudioClip[]> blips = new Dictionary<BeastId, AudioClip[]>();

    void Build()
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 990;
        if (TestCamera != null)
        {
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = TestCamera;
            canvas.planeDistance = TestCamera.nearClipPlane + 0.5f;
        }
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.matchWidthOrHeight = 0.5f;
        gameObject.AddComponent<GraphicRaycaster>();
        if (EventSystem.current == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        Canvas.ForceUpdateCanvases();
        RectTransform screen = (RectTransform)transform;
        size = screen.rect.size;
        if (size.x < 10f || size.y < 10f)
            size = new Vector2(1080f, 1920f);

        // black under everything (and it stops taps reaching the stage)
        Image back = Full(screen, "Back", Color.black);
        back.raycastTarget = true;
        shot = LoadingScreen.Ui.Rect(screen, "Shot", new Vector2(0.5f, 0.5f), Vector2.zero, size);
        cam = LoadingScreen.Ui.Rect(shot, "Camera", new Vector2(0.5f, 0.5f), Vector2.zero, size);
        tint = Full(screen, "Tint", Color.clear);
        glowLayer = Full(screen, "Glow", Color.clear);
        glowLayer.sprite = HudVisualUtility.GlowSprite();

        // the film look: a soft dark edge and the wide-screen bars
        Sprite[] vignetteFrames = FxArt.Frames("AmbVignette");
        Image vignette = Full(screen, "Vignette", new Color(0f, 0f, 0f, 0.55f));
        if (vignetteFrames != null)
            vignette.sprite = vignetteFrames[0];
        else
            vignette.color = Color.clear;
        barTop = Bar(screen, "BarTop", true);
        barBottom = Bar(screen, "BarBottom", false);

        // captions at the top (the lands), subtitles at the bottom (the Beasts)
        // a phone's screen is only about 960 wide in these units, so everything is sized from the real width
        float wide = Mathf.Min(1000f, size.x - 50f);
        captionGroup = Group(screen, "Caption", new Vector2(0.5f, 1f), new Vector2(0f, -size.y * 0.125f - 70f), new Vector2(wide, 170f));
        captionTitle = LoadingScreen.Ui.Text(captionGroup.transform, "Title", "", 52f, UiTheme.Gold);
        LoadingScreen.Ui.Place(captionTitle.rectTransform, new Vector2(0f, 34f), new Vector2(wide, 70f));
        captionTitle.outlineWidth = 0.2f;
        captionTitle.enableAutoSizing = true;
        captionTitle.fontSizeMin = 30f;
        captionTitle.fontSizeMax = 52f;
        captionLine = LoadingScreen.Ui.Text(captionGroup.transform, "Line", "", 32f, UiTheme.Cream);
        LoadingScreen.Ui.Place(captionLine.rectTransform, new Vector2(0f, -32f), new Vector2(wide, 56f));
        captionLine.fontStyle = FontStyles.Italic;
        captionLine.enableAutoSizing = true;
        captionLine.fontSizeMin = 20f;
        captionLine.fontSizeMax = 32f;
        captionGroup.alpha = 0f;

        subtitleGroup = Group(screen, "Subtitle", new Vector2(0.5f, 0f), new Vector2(0f, size.y * 0.1f + 120f), new Vector2(wide, 220f));
        Image plate = LoadingScreen.Ui.Image(subtitleGroup.transform, "Plate", new Color(0.04f, 0.05f, 0.04f, 0.78f), HudVisualUtility.RoundedSprite());
        plate.type = Image.Type.Sliced;
        LoadingScreen.Ui.Stretch(plate.rectTransform);
        // the speaker's face on the left, the name and words to its right
        float left = -wide * 0.5f;
        Image ring = LoadingScreen.Ui.Image(subtitleGroup.transform, "FaceRing", UiTheme.Gold, HudVisualUtility.CircleSprite());
        LoadingScreen.Ui.Place(ring.rectTransform, new Vector2(left + 106f, 0f), new Vector2(168f, 168f));
        Image faceBack = LoadingScreen.Ui.Image(ring.transform, "FaceBack", UiTheme.PanelDark, HudVisualUtility.CircleSprite());
        LoadingScreen.Ui.Fill(faceBack.rectTransform, 0.05f);
        speakerFace = LoadingScreen.Ui.Image(ring.transform, "Face", Color.white, null);
        speakerFace.preserveAspect = true;
        LoadingScreen.Ui.Fill(speakerFace.rectTransform, 0.08f);
        float textLeft = left + 210f, textWidth = wide - 240f;
        speakerName = LoadingScreen.Ui.Text(subtitleGroup.transform, "Name", "", 38f, UiTheme.Gold);
        speakerName.alignment = TextAlignmentOptions.Left;
        LoadingScreen.Ui.Place(speakerName.rectTransform, new Vector2(textLeft + textWidth * 0.5f, 66f), new Vector2(textWidth, 50f));
        speakerLine = LoadingScreen.Ui.Text(subtitleGroup.transform, "Line", "", 36f, UiTheme.Cream);
        speakerLine.alignment = TextAlignmentOptions.TopLeft;
        speakerLine.textWrappingMode = TextWrappingModes.Normal;
        speakerLine.enableAutoSizing = true;
        speakerLine.fontSizeMin = 24f;
        speakerLine.fontSizeMax = 36f;
        LoadingScreen.Ui.Place(speakerLine.rectTransform, new Vector2(textLeft + textWidth * 0.5f, -26f), new Vector2(textWidth, 130f));
        subtitleGroup.alpha = 0f;

        flash = Full(screen, "Flash", Color.clear);
        fade = Full(screen, "Fade", Color.black);

        // SKIP, top right inside the safe area (tap twice so a stray tap doesn't end it)
        RectTransform safe = LoadingScreen.Ui.SafeArea(screen);
        GameObject skipObject = new GameObject("Skip", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        skipObject.transform.SetParent(safe, false);
        RectTransform skipRect = skipObject.GetComponent<RectTransform>();
        skipRect.anchorMin = skipRect.anchorMax = new Vector2(1f, 1f);
        skipRect.pivot = new Vector2(1f, 1f);
        skipRect.anchoredPosition = new Vector2(-28f, -28f);
        skipRect.sizeDelta = new Vector2(250f, 78f);
        skip = skipObject.GetComponent<Button>();
        UiTheme.StyleButton(skip, UiButtonRole.Neutral, false, 28f);
        skip.GetComponent<Image>().color = new Color(0.1f, 0.12f, 0.1f, 0.7f);
        UiTheme.SetLabel(skip, "SKIP  >>");
        skip.onClick.AddListener(OnSkip);
    }

    Image Full(RectTransform parent, string name, Color color)
    {
        Image image = LoadingScreen.Ui.Image(parent, name, color, null);
        LoadingScreen.Ui.Stretch(image.rectTransform);
        return image;
    }

    RectTransform Bar(RectTransform parent, string name, bool top)
    {
        Image bar = LoadingScreen.Ui.Image(parent, name, Color.black, null);
        RectTransform rect = bar.rectTransform;
        rect.anchorMin = new Vector2(0f, top ? 1f : 0f);
        rect.anchorMax = new Vector2(1f, top ? 1f : 0f);
        rect.pivot = new Vector2(0.5f, top ? 1f : 0f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(0f, 0f);
        return rect;
    }

    CanvasGroup Group(RectTransform parent, string name, Vector2 anchor, Vector2 position, Vector2 boxSize)
    {
        RectTransform rect = LoadingScreen.Ui.Rect(parent, name, anchor, position, boxSize);
        CanvasGroup group = rect.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
        return group;
    }

    // --- the film ---

    IEnumerator Film()
    {
        // everything but the effects goes quiet, the music comes in when the rift closes
        GameAudio.PlayMusic(MusicTrack.None);
        GameAudio.PlayAmbience(-1);
        StartCoroutine(Tween(0.9f, k => SetBars(Smooth(k))));
        // v1.9: the opening story film uses the same camera, captions and voices (IntroFilm.cs)
        if (intro)
        {
            yield return IntroFilm();
            yield break;
        }
        yield return ShotTheFall();
        yield return ShotTheRift();
        yield return ShotHealing();
        yield return ShotHome();
        // v1.9: the group photo, then the credits roll
        yield return ShotPhoto();
        yield return ShotCredits();
        yield return ShotTitle();
    }

    void SetBars(float k)
    {
        float height = size.y * 0.085f * k;
        barTop.sizeDelta = new Vector2(0f, height);
        barBottom.sizeDelta = new Vector2(0f, height);
    }

    // 1. the corruption leaves Pyrax
    IEnumerator ShotTheFall()
    {
        Clear();
        Backdrop(LoadingArt.ForStage(ChapterData.StageCount), 0.18f);
        tint.color = new Color(0.32f, 0.08f, 0.46f, 0.32f);
        Sprite pyraxArt = PlaceholderArt.Boss("Pyrax");
        Vector2 pyraxHome = new Vector2(0f, -size.y * 0.06f);
        Image aura = null;
        Sprite[] auraFrames = FxArt.Frames("RageAura");
        if (auraFrames != null)
        {
            aura = Picture(cam, "Aura", auraFrames[0], pyraxHome, Vector2.one * size.x * 1.05f, new Color(0.75f, 0.35f, 1f, 0.8f));
            StartCoroutine(Flip(aura, auraFrames, 12f));
        }
        Image pyrax = pyraxArt != null ? Picture(cam, "Pyrax", pyraxArt, pyraxHome, Vector2.one * size.x * 0.82f, new Color(0.72f, 0.52f, 0.96f, 1f)) : null;
        Embers(26, new Color(1f, 0.55f, 0.2f, 0.9f));

        MoveCamera(10f, k => new Vector2(0f, -40f * k), k => 1f + 0.12f * Smooth(k));
        StartCoroutine(Tween(1.1f, k => fade.color = new Color(0f, 0f, 0f, 1f - Smooth(k))));
        GameAudio.Play(Sfx.Rumble);
        yield return Wait(1.4f);

        // it fights the end: shaking harder, then a last roar
        Shake(1.4f, 10f);
        yield return Wait(1.2f);
        GameAudio.PlayBossRoar("Pyrax", 1.1f);
        Flash(new Color(0.85f, 0.6f, 1f, 1f), 0.55f, 0.9f);
        Shake(1.0f, 26f);
        yield return Wait(0.7f);

        // the purple pours out of it and up toward the rift (v1.9: with Pyrax's own cry)
        Wisps(pyraxHome, 90, 2.4f);
        GameAudio.Play(Sfx.Rise);
        GameAudio.Play(Sfx.DefeatPyrax, 0.85f);
        StartCoroutine(Tween(3.2f, k =>
        {
            float e = Smooth(k);
            if (pyrax != null)
                pyrax.color = Color.Lerp(new Color(0.72f, 0.52f, 0.96f, 1f), Color.white, e);
            if (aura != null)
                aura.color = new Color(0.75f, 0.35f, 1f, 0.8f * (1f - e));
            tint.color = new Color(0.32f, 0.08f, 0.46f, 0.32f * (1f - e * 0.6f));
        }));
        yield return Wait(3.0f);

        // calm now: it breathes, the embers drift
        if (pyrax != null)
            Breathe(pyrax.rectTransform, pyraxHome, 0.012f, 1.6f);
        Caption("EMBERFALL CALDERA", "The corruption lets go of Pyrax at last.", 3.2f);
        yield return Wait(3.6f);
    }

    // 2. the purple rift over the caldera closes
    IEnumerator ShotTheRift()
    {
        yield return Dip(0.35f);
        Clear();
        Sprite arena = LoadingArt.ForStage(ChapterData.StageCount);
        Image backdrop = Backdrop(arena, 0.7f);
        // look at the top of the picture: the rift is painted there, about 7% down from its top edge
        float height = backdrop.rectTransform.sizeDelta.y;
        float top = size.y * 0.45f;
        backdrop.rectTransform.anchoredPosition = new Vector2(0f, top - height * 0.5f);
        tint.color = new Color(0.32f, 0.08f, 0.46f, 0.18f);
        Vector2 riftAt = new Vector2(0f, top - height * 0.075f);
        // the moving rift sits right on the painted one, so it comes alive
        Image riftGlow = Picture(cam, "RiftGlow", HudVisualUtility.GlowSprite(), riftAt, Vector2.one * size.x * 1.1f, new Color(0.7f, 0.3f, 1f, 0.55f));
        Image rift = null;
        Sprite[] portal = FxArt.Frames("Portal");
        if (portal != null)
        {
            rift = Picture(cam, "Rift", portal[0], riftAt, Vector2.one * size.x * 0.62f, new Color(0.9f, 0.6f, 1f, 0.9f));
            StartCoroutine(Flip(rift, portal, 16f));
        }
        Inflow(riftAt, 46);
        // the camera leans in toward the rift (zooming around it, so the picture's top edge stays hidden)
        MoveCamera(6.4f, k => -riftAt * (0.32f * Smooth(k)), k => 1f + 0.32f * Smooth(k));
        yield return Undip(0.45f);
        yield return Wait(1.0f);

        GameAudio.Play(Sfx.Thunder);
        Shake(0.8f, 14f);
        yield return Wait(0.9f);

        // it pulls in on itself, spinning faster, then it's gone
        GameAudio.Play(Sfx.Rise);
        float spin = 0f;
        yield return Tween(2.0f, k =>
        {
            float e = k * k;
            float scale = Mathf.Lerp(1f, 0.04f, e);
            spin += (90f + 900f * e) * Time.unscaledDeltaTime;
            if (rift != null)
            {
                rift.rectTransform.localScale = Vector3.one * scale;
                rift.rectTransform.localEulerAngles = new Vector3(0f, 0f, -spin);
            }
            riftGlow.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 0.25f, e);
        });
        if (rift != null)
            rift.enabled = false;
        riftGlow.enabled = false;
        GameAudio.Play(Sfx.Unlock);
        Flash(new Color(1f, 0.97f, 0.9f, 1f), 1f, 1.8f);
        Shake(0.5f, 12f);
        // the music starts with the light
        GameAudio.PlayMusic(MusicTrack.Ending);

        // under the white light the caldera changes: the corrupted arena gives way to the calm road below it
        shotId++;
        Sprite calm = LoadingArt.ForStage(ChapterData.FirstStage(ChapterData.ChapterCount - 1));
        if (calm != null)
        {
            backdrop.sprite = calm;
            float aspect = calm.rect.width / Mathf.Max(1f, calm.rect.height);
            float w = size.x, h = size.y;
            if (w / h > aspect) h = w / aspect;
            else w = h * aspect;
            backdrop.rectTransform.sizeDelta = new Vector2(w, h) * 1.16f;
            backdrop.rectTransform.anchoredPosition = Vector2.zero;
        }
        SetCamera(Vector2.zero, 1.02f);
        MoveCamera(3f, k => new Vector2(0f, size.y * 0.015f * k), k => 1.02f + 0.04f * k);
        StartCoroutine(Tween(1.8f, k => tint.color = new Color(1f, 0.8f, 0.52f, 0.14f * k)));
        Sparkles(Vector2.zero, 40, new Color(1f, 0.9f, 0.6f, 1f));
        Rising(26, new Color(1f, 0.86f, 0.55f, 1f));
        yield return Wait(2.6f);
    }

    // 3. every land heals, each guardian at peace
    IEnumerator ShotHealing()
    {
        Color[] glows =
        {
            new Color(0.6f, 1f, 0.45f, 1f), new Color(1f, 0.82f, 0.5f, 1f), new Color(1f, 0.95f, 0.5f, 1f),
            new Color(0.55f, 0.85f, 1f, 1f), new Color(1f, 0.7f, 0.4f, 1f)
        };
        for (int chapter = 0; chapter < ChapterData.ChapterCount; chapter++)
        {
            yield return Dip(0.4f);
            Clear();
            ChapterInfo info = ChapterData.Get(chapter);
            // the least corrupted picture of each land (the purple grows toward each boss)
            int[] healStages = { 2, 5, 9, 13, 18 };
            Backdrop(LoadingArt.ForStage(healStages[chapter]), 0.16f);
            tint.color = new Color(0.36f, 0.1f, 0.5f, 0.42f);
            float drift = (chapter % 2 == 0 ? 1f : -1f) * size.x * 0.03f;
            MoveCamera(3.9f, k => new Vector2(drift * k, 0f), k => 1.04f + 0.07f * k);

            // the guardian, free now, walks toward us slowly
            Sprite[] walk = LoadFrames("EnemyFrames/" + BossFrames[chapter]);
            Image guardian = null;
            if (walk != null)
            {
                Vector2 from = new Vector2(0f, -size.y * 0.02f), to = new Vector2(0f, -size.y * 0.1f);
                guardian = Picture(cam, "Guardian", walk[0], from, Vector2.one * size.x * 0.6f, new Color(1f, 1f, 1f, 0f));
                StartCoroutine(Flip(guardian, walk, 5f));
                Image g = guardian;
                StartCoroutine(Tween(3.9f, k =>
                {
                    if (g == null) return;
                    g.rectTransform.anchoredPosition = Vector2.Lerp(from, to, k);
                    g.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.92f, 1.04f, k);
                    g.color = new Color(1f, 1f, 1f, Mathf.Clamp01(k * 3f));
                }));
            }
            yield return Undip(0.4f);

            // the purple fades out from the middle in a wave of light
            GameAudio.Play(Sfx.Heal);
            Image wave = Picture(cam, "HealWave", HudVisualUtility.GlowSprite(), Vector2.zero, Vector2.one * size.x * 0.4f, glows[chapter]);
            // the light goes behind the guardian, just above the land
            wave.transform.SetSiblingIndex(1);
            StartCoroutine(Tween(1.6f, k =>
            {
                float e = OutCubic(k);
                if (wave != null)
                {
                    wave.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.3f, 6f, e);
                    wave.color = new Color(glows[chapter].r, glows[chapter].g, glows[chapter].b, 0.45f * (1f - k));
                }
                tint.color = new Color(0.36f, 0.1f, 0.5f, 0.42f * (1f - e));
            }));
            Sparkles(Vector2.zero, 26, glows[chapter]);
            Rising(34, glows[chapter]);
            Caption(info.title, HealLines[chapter], 2.7f);
            yield return Wait(3.3f);
        }
    }

    // 4. sunrise in the first forest, the five Beasts together
    IEnumerator ShotHome()
    {
        yield return Dip(0.6f);
        Clear();
        Backdrop(LoadingArt.ForStage(1), 0.14f);
        tint.color = new Color(1f, 0.62f, 0.32f, 0.16f);
        // warm morning light from the top
        Image sun = Picture(cam, "Sun", HudVisualUtility.GlowSprite(), new Vector2(-size.x * 0.28f, size.y * 0.42f), Vector2.one * size.x * 1.6f, new Color(1f, 0.82f, 0.5f, 0.55f));
        Sprite[] rays = FxArt.Frames("AmbRay");
        if (rays != null)
        {
            for (int i = 0; i < 3; i++)
            {
                Image ray = Picture(cam, "Ray" + i, rays[0], new Vector2(-size.x * (0.2f - i * 0.18f), size.y * 0.12f), new Vector2(size.x * 0.5f, size.y * 0.9f), new Color(1f, 0.9f, 0.65f, 0.22f));
                ray.rectTransform.localEulerAngles = new Vector3(0f, 0f, 18f - i * 6f);
                ray.preserveAspect = false;
                StartCoroutine(Flip(ray, rays, 6f));
            }
        }
        Fireflies(22);
        Leaves(14);
        GameAudio.PlayAmbience(0);
        MoveCamera(22f, k => new Vector2(0f, size.y * 0.02f * k), k => 1.03f + 0.06f * Smooth(k));
        StartCoroutine(Tween(22f, k => sun.color = new Color(1f, 0.82f, 0.5f, 0.45f + 0.2f * Mathf.Sin(k * 6f))));

        // the Beasts hop in, one by one: Thistle and Voltis a step back, Mossback and Ripple at the sides,
        // Choma in front in the middle (made in that order, so the ones in front are drawn last)
        BeastId[] order = { BeastId.Thistle, BeastId.Voltis, BeastId.Mossback, BeastId.Ripple, BeastId.Choma };
        Vector2[] spots = { new Vector2(-0.22f, -0.09f), new Vector2(0.22f, -0.09f), new Vector2(-0.31f, -0.2f), new Vector2(0.31f, -0.2f), new Vector2(0f, -0.23f) };
        float[] sizes = { 0.34f, 0.34f, 0.41f, 0.37f, 0.43f };
        Dictionary<BeastId, Actor> cast = new Dictionary<BeastId, Actor>();
        yield return Undip(0.7f);
        for (int i = 0; i < order.Length; i++)
        {
            Actor actor = AddBeast(order[i], new Vector2(size.x * spots[i].x, size.y * spots[i].y), size.x * sizes[i], i);
            if (actor == null)
                continue;
            cast[order[i]] = actor;
            StartCoroutine(HopIn(actor, i % 2 == 0 ? -1f : 1f));
            GameAudio.PlayPitched(Sfx.Pop, 0.7f, 0.9f + i * 0.08f);
            yield return Wait(0.32f);
        }
        yield return Wait(0.8f);

        // the goodbye: each one says something, Choma speaks last
        for (int i = 0; i < Lines.Length; i++)
        {
            BeastId who = Speakers[i];
            if (cast.TryGetValue(who, out Actor speaker))
                StartCoroutine(Hop(speaker, 34f, 0.32f));
            yield return Say(who, string.Format(Lines[i], GameSettings.PlayerName), i);
        }
        StartCoroutine(Tween(0.5f, k => subtitleGroup.alpha = 1f - k));
        // everyone jumps for joy
        foreach (Actor actor in cast.Values)
            StartCoroutine(Hop(actor, 70f + UnityEngine.Random.value * 30f, 0.45f));
        GameAudio.Play(Sfx.Star);
        Sparkles(new Vector2(0f, -size.y * 0.12f), 40, new Color(1f, 0.9f, 0.55f, 1f));
        yield return Wait(1.8f);
    }

    // 5. the title card
    IEnumerator ShotTitle()
    {
        // as wide as the screen allows (a phone is about 960 wide in these units)
        float cardWidth = Mathf.Min(1000f, size.x - 60f);
        Image dark = Picture(shot, "Dark", null, Vector2.zero, size * 1.2f, new Color(0f, 0f, 0f, 0f));
        yield return Tween(1.2f, k => dark.color = new Color(0.02f, 0.03f, 0.02f, 0.62f * Smooth(k)));
        CanvasGroup card = Group((RectTransform)transform, "TitleCard", new Vector2(0.5f, 0.5f), new Vector2(0f, size.y * 0.04f), new Vector2(cardWidth, 900f));
        card.transform.SetSiblingIndex(flash.transform.GetSiblingIndex());
        card.alpha = 0f;
        TMP_Text logo = LoadingScreen.Ui.Text(card.transform, "Logo", "BUMPER BEASTS", 118f, UiTheme.Gold);
        LoadingScreen.Ui.Place(logo.rectTransform, new Vector2(0f, 300f), new Vector2(cardWidth, 150f));
        logo.outlineWidth = 0.28f;
        logo.enableAutoSizing = true;
        logo.fontSizeMin = 60f;
        logo.fontSizeMax = 118f;
        TMP_Text safe = LoadingScreen.Ui.Text(card.transform, "Safe", "THE WILDS ARE SAFE", 50f, UiTheme.Cream);
        LoadingScreen.Ui.Place(safe.rectTransform, new Vector2(0f, 190f), new Vector2(cardWidth, 70f));
        GameProgress progress = GameProgress.Instance;
        int stars = progress != null ? progress.StarsFor(difficulty) : 0;
        bool finished = progress != null && progress.ClearedFor(difficulty) >= ChapterData.StageCount;
        TMP_Text complete = LoadingScreen.Ui.Text(card.transform, "Complete", !finished ? "" :
            "<color=#" + Difficulty.Hex(difficulty) + ">" + Difficulty.Name(difficulty) + "</color> CAMPAIGN COMPLETE  ·  <color=#" +
            Difficulty.StarHex(difficulty) + ">" + stars + " STARS</color>", 36f, UiTheme.Cream);
        LoadingScreen.Ui.Place(complete.rectTransform, new Vector2(0f, 100f), new Vector2(cardWidth, 56f));
        complete.enableAutoSizing = true;
        complete.fontSizeMin = 22f;
        complete.fontSizeMax = 36f;
        TMP_Text unlocked = null;
        if (unlockedNext && difficulty < GameDifficulty.Hell)
        {
            GameDifficulty next = difficulty + 1;
            unlocked = LoadingScreen.Ui.Text(card.transform, "Unlocked", Difficulty.Name(next) + " MODE UNLOCKED!", 60f, Difficulty.ColorOf(next));
            LoadingScreen.Ui.Place(unlocked.rectTransform, new Vector2(0f, -20f), new Vector2(cardWidth, 84f));
            unlocked.outlineWidth = 0.22f;
            unlocked.enableAutoSizing = true;
            unlocked.fontSizeMin = 34f;
            unlocked.fontSizeMax = 60f;
        }
        TMP_Text thanks = LoadingScreen.Ui.Text(card.transform, "Thanks", "THANK YOU FOR PLAYING, " + GameSettings.PlayerName + "!", 40f, UiTheme.Cream);
        LoadingScreen.Ui.Place(thanks.rectTransform, new Vector2(0f, -140f), new Vector2(cardWidth, 60f));
        thanks.enableAutoSizing = true;
        thanks.fontSizeMin = 24f;
        thanks.fontSizeMax = 40f;
        TMP_Text credits = LoadingScreen.Ui.Text(card.transform, "Credits", "made by the BUMPER BEASTS team  ·  " + CreditName + ", " + CreditClass, 28f, UiTheme.MutedText);
        LoadingScreen.Ui.Place(credits.rectTransform, new Vector2(0f, -210f), new Vector2(cardWidth, 44f));
        credits.enableAutoSizing = true;
        credits.fontSizeMin = 18f;
        credits.fontSizeMax = 28f;
        TMP_Text tap = LoadingScreen.Ui.Text(card.transform, "Tap", "tap to continue", 32f, UiTheme.MutedText);
        LoadingScreen.Ui.Place(tap.rectTransform, new Vector2(0f, -360f), new Vector2(cardWidth, 50f));
        tap.alpha = 0f;

        yield return Tween(1.2f, k =>
        {
            card.alpha = Smooth(k);
            logo.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.12f, 1f, OutCubic(k));
        });
        if (unlocked != null)
        {
            GameAudio.Play(Sfx.Unlock);
            Sparkles(new Vector2(0f, size.y * 0.02f), 30, Difficulty.ColorOf(difficulty + 1));
        }

        // wait for a tap (it pulses so it's clear)
        float readyAt = Time.unscaledTime + 1.6f;
        bool tapped = false;
        Image catcher = Full((RectTransform)transform, "TapToContinue", new Color(0f, 0f, 0f, 0.001f));
        catcher.transform.SetSiblingIndex(skip.transform.parent.GetSiblingIndex());
        catcher.raycastTarget = true;
        Button tapButton = catcher.gameObject.AddComponent<Button>();
        tapButton.transition = Selectable.Transition.None;
        tapButton.onClick.AddListener(() =>
        {
            if (Time.unscaledTime >= readyAt)
                tapped = true;
        });
        float giveUp = Time.unscaledTime + 60f;
        while (!tapped && Time.unscaledTime < giveUp)
        {
            if (Time.unscaledTime >= readyAt)
                tap.alpha = 0.55f + 0.45f * Mathf.Sin((Time.unscaledTime - readyAt) * 3f);
            if (unlocked != null)
                unlocked.rectTransform.localScale = Vector3.one * (1f + 0.04f * Mathf.Sin(Time.unscaledTime * 4f));
            yield return null;
        }
        Finish();
    }

    // --- the Beasts ---

    Actor AddBeast(BeastId beast, Vector2 home, float width, int index)
    {
        Sprite[] frames = beast == BeastId.Choma || beast == BeastId.Thistle ? null : PlaceholderArt.BeastIdleFrames(beast);
        Sprite still = PlaceholderArt.BeastPortraitArt(beast);
        if (still == null && frames == null)
            return null;
        Sprite first = frames != null ? frames[0] : still;
        Image image = Picture(cam, BeastRoster.GetName(beast), first, home - new Vector2(0f, size.y * 0.5f), Vector2.one * width, Color.white);
        image.rectTransform.pivot = new Vector2(0.5f, 0.1f);
        Actor actor = new Actor
        {
            rect = image.rectTransform,
            image = image,
            frames = frames,
            fps = 9f,
            bob = 6f + index,
            bobSpeed = 2.2f + index * 0.35f,
            phase = index * 1.3f,
            home = home
        };
        actors.Add(actor);
        return actor;
    }

    IEnumerator HopIn(Actor actor, float side)
    {
        Vector2 from = actor.home + new Vector2(side * size.x * 0.25f, -size.y * 0.3f);
        Vector2 to = actor.home;
        float start = Time.unscaledTime;
        const float seconds = 0.7f;
        while (actor.rect != null)
        {
            float k = Mathf.Clamp01((Time.unscaledTime - start) / seconds);
            Vector2 p = Vector2.Lerp(from, to, OutCubic(k));
            p.y += Mathf.Sin(k * Mathf.PI) * size.y * 0.08f;
            actor.home = p;
            if (k >= 1f)
                break;
            yield return null;
        }
        actor.home = to;
        yield return Hop(actor, 22f, 0.22f);
    }

    IEnumerator Hop(Actor actor, float height, float seconds)
    {
        yield return Tween(seconds, k =>
        {
            actor.hop = Mathf.Sin(k * Mathf.PI) * height;
            actor.scale = 1f + 0.06f * Mathf.Sin(k * Mathf.PI);
        });
        actor.hop = 0f;
        actor.scale = 1f;
    }

    // one subtitle: the face, the name, the words typed out with the creature voice (or the recorded line).
    // recorded = where a real recording of the line would be (the opening film has its own folder)
    IEnumerator Say(BeastId who, string line, int index, string recorded = "Audio/Ending/Line_")
    {
        speakerFace.sprite = PlaceholderArt.BeastPortraitArt(who);
        speakerFace.enabled = speakerFace.sprite != null;
        speakerName.text = BeastRoster.GetName(who).ToUpperInvariant();
        speakerName.color = Color.Lerp(ElementVisuals.GetColor(BeastRoster.GetElement(who)), Color.white, 0.35f);
        speakerLine.text = line;
        speakerLine.maxVisibleCharacters = 0;
        if (subtitleGroup.alpha < 0.99f)
            StartCoroutine(Tween(0.3f, k => subtitleGroup.alpha = Mathf.Max(subtitleGroup.alpha, k)));

        AudioClip recording = Resources.Load<AudioClip>(recorded + (index + 1));
        if (recording != null)
            GameAudio.PlayLine(recording, 1f);
        AudioClip[] voice = recording == null ? Blips(who) : null;
        float start = Time.unscaledTime;
        const float lettersPerSecond = 32f;
        int shown = 0, sinceBlip = 99;
        while (shown < line.Length)
        {
            int target = Mathf.Min(line.Length, Mathf.FloorToInt((Time.unscaledTime - start) * lettersPerSecond));
            while (shown < target)
            {
                char c = line[shown++];
                // a sound every few letters, not on spaces and stops
                if (voice != null && char.IsLetterOrDigit(c) && ++sinceBlip >= 3)
                {
                    sinceBlip = 0;
                    GameAudio.PlayClip(voice[UnityEngine.Random.Range(0, voice.Length)], 0.62f, UnityEngine.Random.Range(0.95f, 1.06f));
                }
                if (c == '.' || c == '!' || c == '?')
                    sinceBlip = 99;
            }
            speakerLine.maxVisibleCharacters = shown;
            yield return null;
        }
        float hold = recording != null ? Mathf.Max(1.2f, recording.length - (Time.unscaledTime - start) + 0.6f) : 1.2f + line.Length * 0.018f;
        yield return Wait(hold);
    }

    AudioClip[] Blips(BeastId beast)
    {
        if (blips.TryGetValue(beast, out AudioClip[] cached))
            return cached;
        List<AudioClip> found = new List<AudioClip>();
        for (int n = 0; n < 8; n++)
        {
            AudioClip clip = Resources.Load<AudioClip>("Audio/Blip_" + beast + "_" + n);
            if (clip != null)
                found.Add(clip);
        }
        AudioClip[] result = found.Count > 0 ? found.ToArray() : null;
        blips[beast] = result;
        return result;
    }

    // --- pictures, light and particles ---

    void Clear()
    {
        // the old shot's camera move and caption stop here (its pictures go too)
        shotId++;
        if (captionRoutine != null)
            StopCoroutine(captionRoutine);
        captionRoutine = null;
        for (int i = cam.childCount - 1; i >= 0; i--)
            Destroy(cam.GetChild(i).gameObject);
        motes.Clear();
        actors.Clear();
        SetCamera(Vector2.zero, 1f);
        tint.color = Color.clear;
        captionGroup.alpha = 0f;
    }

    private int shotId;
    private Coroutine captionRoutine;

    // a slow camera move for this shot only (a newer shot takes the camera over)
    void MoveCamera(float seconds, Func<float, Vector2> position, Func<float, float> scale)
    {
        int id = shotId;
        StartCoroutine(Tween(seconds, k =>
        {
            if (id == shotId)
                SetCamera(position(k), scale(k));
        }));
    }

    void SetCamera(Vector2 position, float scale)
    {
        camPosition = position;
        camScale = scale;
    }

    Image Backdrop(Sprite sprite, float overscan)
    {
        if (sprite == null)
            return Picture(cam, "Backdrop", null, Vector2.zero, size, new Color(0.08f, 0.1f, 0.08f, 1f));
        float aspect = sprite.rect.width / Mathf.Max(1f, sprite.rect.height);
        float w = size.x, h = size.y;
        if (w / h > aspect) h = w / aspect;
        else w = h * aspect;
        Image image = Picture(cam, "Backdrop", sprite, Vector2.zero, new Vector2(w, h) * (1f + overscan), Color.white);
        image.preserveAspect = false;
        return image;
    }

    Image Picture(RectTransform parent, string name, Sprite sprite, Vector2 position, Vector2 boxSize, Color color)
    {
        Image image = LoadingScreen.Ui.Image(parent, name, color, sprite);
        image.preserveAspect = sprite != null;
        LoadingScreen.Ui.Place(image.rectTransform, position, boxSize);
        return image;
    }

    static Sprite[] LoadFrames(string folder)
    {
        Sprite[] loaded = Resources.LoadAll<Sprite>(folder);
        if (loaded == null || loaded.Length == 0)
            return null;
        Array.Sort(loaded, (a, b) => string.CompareOrdinal(a.name, b.name));
        return loaded;
    }

    IEnumerator Flip(Image image, Sprite[] frames, float fps)
    {
        float start = Time.unscaledTime;
        while (image != null && frames != null && frames.Length > 0)
        {
            image.sprite = frames[Mathf.FloorToInt((Time.unscaledTime - start) * fps) % frames.Length];
            yield return null;
        }
    }

    void Breathe(RectTransform rect, Vector2 home, float amount, float speed)
    {
        StartCoroutine(BreatheRoutine(rect, home, amount, speed));
    }

    IEnumerator BreatheRoutine(RectTransform rect, Vector2 home, float amount, float speed)
    {
        float start = Time.unscaledTime;
        while (rect != null)
        {
            float t = (Time.unscaledTime - start) * speed;
            rect.localScale = new Vector3(1f - amount * 0.5f * Mathf.Sin(t), 1f + amount * Mathf.Sin(t), 1f);
            rect.anchoredPosition = home + new Vector2(0f, amount * 40f * Mathf.Sin(t));
            yield return null;
        }
    }

    void Caption(string title, string line, float hold)
    {
        if (captionRoutine != null)
            StopCoroutine(captionRoutine);
        captionTitle.text = title;
        captionLine.text = line;
        captionRoutine = StartCoroutine(CaptionRoutine(hold));
    }

    IEnumerator CaptionRoutine(float hold)
    {
        yield return Tween(0.5f, k => captionGroup.alpha = Smooth(k));
        yield return Wait(hold);
        yield return Tween(0.5f, k => captionGroup.alpha = 1f - Smooth(k));
    }

    void Flash(Color color, float strength, float seconds)
    {
        StartCoroutine(Tween(seconds, k => flash.color = new Color(color.r, color.g, color.b, strength * (1f - Smooth(k)))));
    }

    void Shake(float seconds, float strength)
    {
        shakeUntil = Time.unscaledTime + seconds;
        shakeStrength = strength;
    }

    // a quick dip to black between shots
    IEnumerator Dip(float seconds)
    {
        yield return Tween(seconds, k => fade.color = new Color(0f, 0f, 0f, Smooth(k)));
    }

    IEnumerator Undip(float seconds)
    {
        yield return Tween(seconds, k => fade.color = new Color(0f, 0f, 0f, 1f - Smooth(k)));
    }

    Mote Emit(Sprite[] frames, Sprite sprite, Vector2 position, float width, Color color, Vector2 velocity, float life)
    {
        Image image = Picture(cam, "Mote", frames != null ? frames[0] : sprite, position, Vector2.one * width, new Color(color.r, color.g, color.b, 0f));
        Mote mote = new Mote
        {
            image = image,
            frames = frames,
            fps = 10f,
            life = life,
            maxAlpha = color.a,
            velocity = velocity,
            position = position,
            fadeIn = Mathf.Min(0.6f, life * 0.3f),
            spin = UnityEngine.Random.Range(-40f, 40f),
            wobble = UnityEngine.Random.Range(0f, 18f),
            wobbleSpeed = UnityEngine.Random.Range(1f, 3f),
            grow = 0f
        };
        motes.Add(mote);
        return mote;
    }

    void Embers(int count, Color color)
    {
        Sprite[] frames = FxArt.Frames("AmbEmber");
        for (int i = 0; i < count; i++)
        {
            Vector2 at = new Vector2(UnityEngine.Random.Range(-0.5f, 0.5f) * size.x, UnityEngine.Random.Range(-0.6f, 0.4f) * size.y);
            Mote m = Emit(frames, HudVisualUtility.GlowSprite(), at, UnityEngine.Random.Range(18f, 42f), color,
                new Vector2(UnityEngine.Random.Range(-20f, 20f), UnityEngine.Random.Range(40f, 110f)), UnityEngine.Random.Range(5f, 10f));
            m.age = UnityEngine.Random.Range(0f, m.life * 0.5f);
        }
    }

    // the corruption pouring out of the boss and up toward the rift: bright purple sparks shooting up,
    // with a thin trail of smoke (a few at a time, spread over a couple of seconds)
    void Wisps(Vector2 from, int count, float spread)
    {
        for (int i = 0; i < count; i++)
        {
            bool spark = i % 3 != 0;
            Vector2 at = from + new Vector2(UnityEngine.Random.Range(-0.22f, 0.22f) * size.x, UnityEngine.Random.Range(-0.12f, 0.22f) * size.x);
            Mote m = spark
                ? Emit(null, HudVisualUtility.GlowSprite(), at, UnityEngine.Random.Range(14f, 34f), new Color(0.88f, 0.58f, 1f, 0.9f),
                    new Vector2(UnityEngine.Random.Range(-30f, 30f), UnityEngine.Random.Range(420f, 760f)), UnityEngine.Random.Range(0.9f, 1.6f))
                : Emit(null, HudVisualUtility.SmokeSprite(), at, UnityEngine.Random.Range(50f, 110f), new Color(0.55f, 0.2f, 0.85f, 0.22f),
                    new Vector2(UnityEngine.Random.Range(-30f, 30f), UnityEngine.Random.Range(160f, 320f)), UnityEngine.Random.Range(1.6f, 2.6f));
            m.age = -UnityEngine.Random.Range(0f, spread);
            m.grow = spark ? 0f : 0.35f;
            m.wobble = spark ? UnityEngine.Random.Range(4f, 14f) : UnityEngine.Random.Range(10f, 30f);
        }
    }

    // the last purple being pulled into the rift
    void Inflow(Vector2 rift, int count)
    {
        for (int i = 0; i < count; i++)
        {
            Vector2 at = rift + new Vector2(UnityEngine.Random.Range(-0.5f, 0.5f) * size.x, -UnityEngine.Random.Range(0.25f, 0.6f) * size.y);
            Vector2 toRift = (rift - at) / UnityEngine.Random.Range(1.8f, 3.2f);
            Mote m = Emit(null, HudVisualUtility.SmokeSprite(), at, UnityEngine.Random.Range(40f, 100f), new Color(0.62f, 0.28f, 0.96f, 0.4f),
                toRift, UnityEngine.Random.Range(1.8f, 3.2f));
            m.age = -UnityEngine.Random.Range(0f, 2.2f);
            m.grow = -0.3f;
        }
    }

    void Sparkles(Vector2 at, int count, Color color)
    {
        for (int i = 0; i < count; i++)
        {
            float angle = UnityEngine.Random.value * Mathf.PI * 2f;
            float speed = UnityEngine.Random.Range(120f, 520f);
            Mote m = Emit(null, HudVisualUtility.GlowSprite(), at, UnityEngine.Random.Range(16f, 40f), color,
                new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed, UnityEngine.Random.Range(0.8f, 1.8f));
            m.fadeIn = 0.05f;
            m.wobble = 0f;
        }
    }

    // soft lights rising off the healed land
    void Rising(int count, Color color)
    {
        Sprite[] frames = FxArt.Frames("AmbFirefly");
        for (int i = 0; i < count; i++)
        {
            Vector2 at = new Vector2(UnityEngine.Random.Range(-0.5f, 0.5f) * size.x, UnityEngine.Random.Range(-0.5f, 0.1f) * size.y);
            Mote m = Emit(frames, HudVisualUtility.GlowSprite(), at, UnityEngine.Random.Range(20f, 46f), new Color(color.r, color.g, color.b, 0.9f),
                new Vector2(UnityEngine.Random.Range(-15f, 15f), UnityEngine.Random.Range(50f, 140f)), UnityEngine.Random.Range(2.2f, 3.6f));
            m.age = -UnityEngine.Random.Range(0f, 0.8f);
        }
    }

    void Fireflies(int count)
    {
        Sprite[] frames = FxArt.Frames("AmbFirefly");
        for (int i = 0; i < count; i++)
        {
            Vector2 at = new Vector2(UnityEngine.Random.Range(-0.5f, 0.5f) * size.x, UnityEngine.Random.Range(-0.4f, 0.35f) * size.y);
            Mote m = Emit(frames, HudVisualUtility.GlowSprite(), at, UnityEngine.Random.Range(18f, 34f), new Color(1f, 0.95f, 0.6f, 0.9f),
                new Vector2(UnityEngine.Random.Range(-12f, 12f), UnityEngine.Random.Range(-6f, 18f)), 30f);
            m.wobble = UnityEngine.Random.Range(14f, 40f);
        }
    }

    void Leaves(int count)
    {
        Sprite[] frames = FxArt.Frames("AmbLeaf");
        if (frames == null)
            return;
        for (int i = 0; i < count; i++)
        {
            Vector2 at = new Vector2(UnityEngine.Random.Range(-0.6f, 0.6f) * size.x, UnityEngine.Random.Range(0.1f, 0.6f) * size.y);
            Mote m = Emit(frames, null, at, UnityEngine.Random.Range(34f, 60f), new Color(1f, 1f, 1f, 0.95f),
                new Vector2(UnityEngine.Random.Range(30f, 70f), -UnityEngine.Random.Range(40f, 90f)), UnityEngine.Random.Range(9f, 16f));
            m.age = -UnityEngine.Random.Range(0f, 8f);
            m.spin = UnityEngine.Random.Range(-90f, 90f);
        }
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        float now = Time.unscaledTime;

        // the camera: its move plus a shake that dies down
        Vector2 offset = Vector2.zero;
        if (now < shakeUntil)
        {
            float left = Mathf.Clamp01((shakeUntil - now) / 0.6f);
            offset = new Vector2(Mathf.PerlinNoise(now * 22f, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, now * 22f) - 0.5f) * 2f * shakeStrength * left;
        }
        if (cam != null)
        {
            cam.anchoredPosition = camPosition + offset;
            cam.localScale = Vector3.one * camScale;
        }

        // the group photo: everything holds still
        if (frozen)
        {
            if (Input.GetKeyDown(KeyCode.Escape))
                OnSkip();
            return;
        }

        for (int i = motes.Count - 1; i >= 0; i--)
        {
            Mote m = motes[i];
            if (m.image == null)
            {
                motes.RemoveAt(i);
                continue;
            }
            m.age += dt;
            if (m.age < 0f)
                continue;
            if (m.age >= m.life)
            {
                Destroy(m.image.gameObject);
                motes.RemoveAt(i);
                continue;
            }
            m.position += m.velocity * dt;
            float sway = m.wobble * Mathf.Sin(m.age * m.wobbleSpeed * 2f);
            RectTransform rect = m.image.rectTransform;
            rect.anchoredPosition = m.position + new Vector2(sway, 0f);
            rect.localEulerAngles = new Vector3(0f, 0f, m.spin * m.age);
            if (m.grow != 0f)
                rect.localScale = Vector3.one * Mathf.Max(0.05f, 1f + m.grow * m.age);
            float fadeOut = Mathf.Min(0.8f, m.life * 0.35f);
            float alpha = m.age < m.fadeIn ? m.age / Mathf.Max(0.01f, m.fadeIn) : m.age > m.life - fadeOut ? (m.life - m.age) / fadeOut : 1f;
            Color c = m.image.color;
            c.a = m.maxAlpha * Mathf.Clamp01(alpha);
            m.image.color = c;
            if (m.frames != null && m.frames.Length > 1)
                m.image.sprite = m.frames[Mathf.FloorToInt(m.age * m.fps) % m.frames.Length];
        }

        foreach (Actor a in actors)
        {
            if (a.rect == null)
                continue;
            float t = now * a.bobSpeed + a.phase;
            a.rect.anchoredPosition = a.home + new Vector2(0f, Mathf.Abs(Mathf.Sin(t)) * a.bob + a.hop);
            a.rect.localScale = new Vector3(a.scale * (1f + 0.015f * Mathf.Sin(t * 2f)), a.scale * (1f - 0.015f * Mathf.Sin(t * 2f)), 1f);
            if (a.frames != null && a.frames.Length > 1)
                a.image.sprite = a.frames[Mathf.FloorToInt(now * a.fps) % a.frames.Length];
        }

        // the back button (Escape on a PC) works like SKIP
        if (Input.GetKeyDown(KeyCode.Escape))
            OnSkip();
    }

    void OnSkip()
    {
        if (finishing)
            return;
        if (Time.unscaledTime > skipArmedUntil)
        {
            skipArmedUntil = Time.unscaledTime + 2.5f;
            UiTheme.SetLabel(skip, "TAP AGAIN TO SKIP");
            GameAudio.Play(Sfx.Click);
            StartCoroutine(ResetSkipLabel());
            return;
        }
        Finish();
    }

    IEnumerator ResetSkipLabel()
    {
        yield return Wait(2.6f);
        if (skip != null && !finishing && Time.unscaledTime > skipArmedUntil)
            UiTheme.SetLabel(skip, "SKIP  >>");
    }

    // fades to black, then hands back to the game (the result card, or the map)
    void Finish()
    {
        if (finishing)
            return;
        finishing = true;
        StopAllCoroutines();
        StartCoroutine(FinishRoutine());
    }

    IEnumerator FinishRoutine()
    {
        float from = fade.color.a;
        yield return Tween(0.45f, k => fade.color = new Color(0f, 0f, 0f, Mathf.Lerp(from, 1f, k)));
        // the ending music keeps playing under the result card (after the opening film: the map's music)
        GameAudio.PlayMusic(intro ? MusicTrack.Hub : MusicTrack.Ending);
        GameAudio.PlayAmbience(-1);
        Action after = done;
        done = null;
        Destroy(gameObject);
        after?.Invoke();
    }

    void OnDestroy()
    {
        if (current == this)
            current = null;
    }

    // --- timing helpers (all on real time: the stage is paused under the film) ---

    static IEnumerator Wait(float seconds)
    {
        float until = Time.unscaledTime + seconds;
        while (Time.unscaledTime < until)
            yield return null;
    }

    static IEnumerator Tween(float seconds, Action<float> step)
    {
        float start = Time.unscaledTime;
        while (true)
        {
            float k = seconds <= 0f ? 1f : Mathf.Clamp01((Time.unscaledTime - start) / seconds);
            step(k);
            if (k >= 1f)
                yield break;
            yield return null;
        }
    }

    static float Smooth(float k)
    {
        return k * k * (3f - 2f * k);
    }

    static float OutCubic(float k)
    {
        return 1f - Mathf.Pow(1f - k, 3f);
    }
}
