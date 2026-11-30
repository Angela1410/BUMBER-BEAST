using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// v1.9 the OPENING STORY FILM (the first time the game opens, and the title screen's STORY button),
// plus the ending's new group photo and credits roll. same camera, captions and creature voices as
// the ending film (EndingCutscene.cs), no narrator voice: the story is told in captions over the
// game's own painted art, with its own music (Music_Intro.wav):
//   1. the five wilds at peace, each with its guardian      2. one night the sky tears open
//   3. the darkness twists each guardian (each roars)       4. the Beasts are locked in their cages
//   5. Choma got away and goes to save them                 6. how to play: aim, launch, bounce
//   7. the title
public partial class EndingCutscene
{
    // the credits (the team, and the student who made it)
    public const string CreditName = "Louie Jay Pisos";
    public const string CreditClass = "BSIT 3A";

    private const string IntroSeenKey = "BumperBeast.IntroSeen";

    // short lines under each guardian's name, when the darkness takes it
    private static readonly string[] CorruptLines =
    {
        "The darkness twisted the guardians into monsters.",
        "The old stones began to shake and crack.",
        "The skies filled with angry storms.",
        "The tides turned dark and cold.",
        "And the fire raged out of control."
    };

    public static bool ShouldPlayIntro()
    {
        return PlayerPrefs.GetInt(IntroSeenKey, 0) == 0;
    }

    // plays the story (markSeen = false for the smoke test, which must not change saved settings)
    public static void PlayIntro(Action onDone, bool markSeen = true)
    {
        if (current != null)
            return;
        if (markSeen)
        {
            PlayerPrefs.SetInt(IntroSeenKey, 1);
            PlayerPrefs.Save();
        }
        GameObject root = new GameObject("StoryFilm", typeof(RectTransform));
        DontDestroyOnLoad(root);
        current = root.AddComponent<EndingCutscene>();
        current.done = onDone;
        current.intro = true;
        current.difficulty = Difficulty.Current;
        current.Build();
        current.StartCoroutine(current.Film());
    }

    static void ForgetIntro()
    {
        PlayerPrefs.DeleteKey(IntroSeenKey);
    }

    IEnumerator IntroFilm()
    {
        GameAudio.PlayMusic(MusicTrack.Intro);
        yield return IntroPeace();
        yield return IntroRift();
        yield return IntroCorruption();
        yield return IntroCages();
        yield return IntroChoma();
        yield return IntroHowToPlay();
        yield return IntroTitle();
    }

    static string TitleCase(string text)
    {
        System.Text.StringBuilder result = new System.Text.StringBuilder(text.ToLowerInvariant());
        for (int i = 0; i < result.Length; i++)
            if (i == 0 || result[i - 1] == ' ')
                result[i] = char.ToUpperInvariant(result[i]);
        return result.ToString();
    }

    // 1. long ago: the five wilds at peace, each one with its great guardian
    IEnumerator IntroPeace()
    {
        Clear();
        Backdrop(LoadingArt.ForStage(1), 0.14f);
        tint.color = new Color(1f, 0.78f, 0.45f, 0.12f);
        Fireflies(24);
        Leaves(10);
        GameAudio.PlayAmbience(0);
        MoveCamera(5f, k => new Vector2(0f, size.y * 0.02f * k), k => 1.02f + 0.06f * Smooth(k));
        yield return Undip(1.4f);
        Caption("THE FIVE WILDS", "Long ago, five wild lands lived in peace...", 2.6f);
        yield return Wait(3.2f);

        // each land and its guardian, calm and glowing
        for (int chapter = 0; chapter < ChapterData.ChapterCount; chapter++)
        {
            yield return Dip(0.22f);
            Clear();
            ChapterInfo info = ChapterData.Get(chapter);
            Backdrop(LoadingArt.ForStage(ChapterData.FirstStage(chapter)), 0.16f);
            tint.color = new Color(1f, 0.85f, 0.55f, 0.1f);
            float drift = (chapter % 2 == 0 ? 1f : -1f) * size.x * 0.03f;
            MoveCamera(1.7f, k => new Vector2(drift * k, 0f), k => 1.05f + 0.05f * k);
            Vector2 at = new Vector2(0f, -size.y * 0.1f);
            Picture(cam, "Halo", HudVisualUtility.GlowSprite(), at + new Vector2(0f, size.x * 0.12f), Vector2.one * size.x * 0.95f, new Color(1f, 0.9f, 0.55f, 0.35f));
            Sprite[] walk = LoadFrames("EnemyFrames/" + BossFrames[chapter]);
            if (walk != null)
            {
                Image guardian = Picture(cam, "Guardian", walk[0], at, Vector2.one * size.x * 0.52f, Color.white);
                StartCoroutine(Flip(guardian, walk, 4f));
            }
            Rising(10, new Color(1f, 0.9f, 0.6f, 1f));
            yield return Undip(0.22f);
            Caption(info.boss, "guardian of the " + TitleCase(info.title), 0.75f);
            yield return Wait(1.3f);
        }
    }

    // 2. then one night the sky tore open
    IEnumerator IntroRift()
    {
        yield return Dip(0.3f);
        Clear();
        Sprite arena = LoadingArt.ForStage(ChapterData.StageCount);
        Image backdrop = Backdrop(arena, 0.7f);
        float height = backdrop.rectTransform.sizeDelta.y;
        float top = size.y * 0.45f;
        backdrop.rectTransform.anchoredPosition = new Vector2(0f, top - height * 0.5f);
        tint.color = new Color(0.05f, 0.03f, 0.14f, 0.62f);
        Vector2 riftAt = new Vector2(0f, top - height * 0.075f);
        // (a small glow: the camera starts zoomed in on the rift, so a big one would fill the screen)
        Image riftGlow = Picture(cam, "RiftGlow", HudVisualUtility.GlowSprite(), riftAt, Vector2.one * size.x * 0.62f, new Color(0.7f, 0.3f, 1f, 0f));
        Image rift = null;
        Sprite[] portal = FxArt.Frames("Portal");
        if (portal != null)
        {
            rift = Picture(cam, "Rift", portal[0], riftAt, Vector2.one * size.x * 0.66f, new Color(0.9f, 0.6f, 1f, 0.95f));
            rift.rectTransform.localScale = Vector3.one * 0.02f;
            StartCoroutine(Flip(rift, portal, 16f));
        }
        // start close on the sky, then pull back as the darkness pours out
        SetCamera(-riftAt * 0.3f, 1.3f);
        MoveCamera(7.2f, k => -riftAt * (0.3f * (1f - Smooth(k))), k => 1.3f - 0.24f * Smooth(k));
        yield return Undip(0.5f);
        Caption("", "Then, one night, the sky tore open.", 2.6f);
        GameAudio.Play(Sfx.Thunder);
        Flash(new Color(0.8f, 0.75f, 1f, 1f), 0.35f, 0.4f);
        yield return Wait(0.8f);

        GameAudio.Play(Sfx.Spawn);
        float spin = 0f;
        StartCoroutine(Tween(2.4f, k =>
        {
            float e = OutCubic(k);
            spin += (300f - 200f * e) * Time.unscaledDeltaTime;
            if (rift != null)
            {
                rift.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.02f, 1f, e);
                rift.rectTransform.localEulerAngles = new Vector3(0f, 0f, spin);
            }
            riftGlow.color = new Color(0.7f, 0.3f, 1f, 0.38f * e);
        }));
        Shake(1.6f, 16f);
        Outflow(riftAt, 70, 4.5f);
        yield return Wait(1.6f);
        GameAudio.Play(Sfx.Thunder);
        Flash(new Color(0.85f, 0.6f, 1f, 1f), 0.4f, 0.45f);
        Shake(0.8f, 22f);
        StartCoroutine(Tween(3.5f, k => tint.color = new Color(0.2f, 0.04f, 0.3f, Mathf.Lerp(0.62f, 0.45f, k))));
        yield return Wait(4.3f);
    }

    // the darkness falling out of the rift and spreading over the land
    void Outflow(Vector2 rift, int count, float spread)
    {
        for (int i = 0; i < count; i++)
        {
            bool spark = i % 3 != 0;
            Vector2 at = rift + new Vector2(UnityEngine.Random.Range(-0.08f, 0.08f) * size.x, UnityEngine.Random.Range(-0.04f, 0.04f) * size.x);
            Vector2 velocity = new Vector2(UnityEngine.Random.Range(-0.45f, 0.45f) * size.x, -UnityEngine.Random.Range(0.25f, 0.6f) * size.y) / UnityEngine.Random.Range(1.6f, 2.6f);
            Mote m = spark
                ? Emit(null, HudVisualUtility.GlowSprite(), at, UnityEngine.Random.Range(14f, 30f), new Color(0.86f, 0.55f, 1f, 0.9f), velocity * 1.3f, UnityEngine.Random.Range(1.2f, 2.2f))
                : Emit(null, HudVisualUtility.SmokeSprite(), at, UnityEngine.Random.Range(40f, 90f), new Color(0.3f, 0.08f, 0.45f, 0.18f), velocity, UnityEngine.Random.Range(2.2f, 3.4f));
            m.age = -UnityEngine.Random.Range(0f, spread);
            m.grow = spark ? 0f : 0.25f;
        }
    }

    // 3. the darkness twists each guardian: one fast cut each, with its own roar
    IEnumerator IntroCorruption()
    {
        string[] names = { "Thornmaw", "Terrathorn", "Voltrex", "Maelith", "Pyrax" };
        for (int chapter = 0; chapter < names.Length; chapter++)
        {
            yield return Dip(0.12f);
            Clear();
            ChapterInfo info = ChapterData.Get(chapter);
            Backdrop(LoadingArt.ForStage(ChapterData.LastStage(chapter)), 0.18f);
            tint.color = new Color(0.3f, 0.06f, 0.42f, 0.4f);
            Vector2 at = new Vector2(0f, -size.y * 0.05f);
            Sprite[] auraFrames = FxArt.Frames("RageAura");
            if (auraFrames != null)
            {
                Image aura = Picture(cam, "Aura", auraFrames[0], at, Vector2.one * size.x * 1.05f, new Color(0.75f, 0.35f, 1f, 0.75f));
                StartCoroutine(Flip(aura, auraFrames, 12f));
            }
            // the boss's big picture, or its walking frames (Thornmaw and Terrathorn only have those)
            Sprite art = PlaceholderArt.Boss(names[chapter]);
            Sprite[] walk = art == null ? LoadFrames("EnemyFrames/" + BossFrames[chapter]) : null;
            if (art == null && walk != null)
                art = walk[0];
            Image boss = art != null ? Picture(cam, "Boss", art, at, Vector2.one * size.x * (walk != null ? 0.7f : 0.78f), new Color(0.82f, 0.62f, 1f, 1f)) : null;
            if (boss != null && walk != null)
                StartCoroutine(Flip(boss, walk, 6f));
            Color element = ElementVisuals.GetColor(info.bossElement);
            Embers(14, new Color(element.r, element.g, element.b, 0.85f));
            MoveCamera(2.3f, k => new Vector2(0f, -size.y * 0.02f * k), k => 1f + 0.16f * OutCubic(k));
            yield return Undip(0.12f);
            Caption(info.boss, CorruptLines[chapter], 1.15f);
            yield return Wait(0.2f);
            GameAudio.PlayBossRoar(names[chapter], 1f);
            Shake(0.9f, 20f);
            Flash(new Color(0.8f, 0.45f, 1f, 1f), 0.25f, 0.35f);
            if (boss != null)
            {
                Image b = boss;
                StartCoroutine(Tween(0.5f, k => { if (b != null) b.rectTransform.localScale = Vector3.one * (1f + 0.07f * Mathf.Sin(k * Mathf.PI)); }));
            }
            Wisps(at, 18, 1.2f);
            yield return Wait(1.85f);
        }
    }

    // 4. the Beasts of the wilds, locked away (each in its own cage)
    IEnumerator IntroCages()
    {
        yield return Dip(0.4f);
        Clear();
        Backdrop(LoadingArt.ForStage(ChapterData.LastStage(0)), 0.12f);
        tint.color = new Color(0.04f, 0.02f, 0.1f, 0.72f);
        MoveCamera(8f, k => Vector2.zero, k => 1f + 0.05f * Smooth(k));
        BeastId[] captives = { BeastId.Thistle, BeastId.Mossback, BeastId.Voltis, BeastId.Ripple };
        float cageScale = Mathf.Min(size.x * 0.46f / 470f, size.y * 0.27f / 550f);
        List<RescueCage> cages = new List<RescueCage>();
        List<CanvasGroup> cells = new List<CanvasGroup>();
        for (int i = 0; i < captives.Length; i++)
        {
            Vector2 at = new Vector2((i % 2 == 0 ? -1f : 1f) * size.x * 0.24f, (i < 2 ? 0.15f : -0.16f) * size.y);
            RectTransform cell = LoadingScreen.Ui.Rect(cam, "Cell" + i, new Vector2(0.5f, 0.5f), at, Vector2.zero);
            CanvasGroup group = cell.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            cells.Add(group);
            RectTransform back = LoadingScreen.Ui.Rect(cell, "Back", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Sprite face = PlaceholderArt.BeastPortraitArt(captives[i]);
            Image beast = Picture(cell, BeastRoster.GetName(captives[i]), face, Vector2.zero, Vector2.one * 330f * cageScale, new Color(0.55f, 0.55f, 0.65f, 1f));
            Breathe(beast.rectTransform, Vector2.zero, 0.01f, 1.2f + i * 0.2f);
            RectTransform front = LoadingScreen.Ui.Rect(cell, "Front", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            cages.Add(RescueCage.Build(RescueCage.For(captives[i]), back, front, Vector2.zero, cageScale));
            ChapterInfo info = ChapterData.Get(i);
            TMP_Text label = LoadingScreen.Ui.Text(cell, "Land", BeastRoster.GetName(captives[i]).ToUpperInvariant() + "  ·  " + TitleCase(info.title), 26f, UiTheme.Cream);
            LoadingScreen.Ui.Place(label.rectTransform, new Vector2(0f, -300f * cageScale), new Vector2(size.x * 0.46f, 40f));
            label.enableAutoSizing = true;
            label.fontSizeMin = 16f;
            label.fontSizeMax = 26f;
        }
        StartCoroutine(TickCages(cages));
        yield return Undip(0.4f);
        Caption("", "...and the Beasts of the wilds were locked away.", 4.6f);
        for (int i = 0; i < cells.Count; i++)
        {
            CanvasGroup group = cells[i];
            RectTransform rect = (RectTransform)group.transform;
            StartCoroutine(Tween(0.45f, k =>
            {
                if (group == null) return;
                group.alpha = Smooth(k);
                rect.localScale = Vector3.one * Mathf.Lerp(1.12f, 1f, OutCubic(k));
            }));
            GameAudio.PlayPitched(Sfx.Block, 0.8f, 0.8f + i * 0.08f);
            yield return Wait(0.55f);
        }
        yield return Wait(5.4f);
    }

    // the cages keep crackling, swirling and glowing while they're on screen
    IEnumerator TickCages(List<RescueCage> cages)
    {
        int id = shotId;
        while (id == shotId)
        {
            foreach (RescueCage cage in cages)
                if (cage.Front != null)
                    cage.Tick(Time.unscaledDeltaTime, 0.12f);
            yield return null;
        }
    }

    // 5. all but one: Choma got away
    IEnumerator IntroChoma()
    {
        yield return Dip(0.4f);
        Clear();
        Backdrop(LoadingArt.ForStage(1), 0.14f);
        tint.color = new Color(0.55f, 0.3f, 0.6f, 0.28f);
        Leaves(8);
        MoveCamera(8f, k => new Vector2(0f, size.y * 0.015f * k), k => 1.04f + 0.05f * Smooth(k));
        yield return Undip(0.5f);
        Caption("", "All but one.", 1.8f);
        yield return Wait(1.2f);
        Actor choma = AddBeast(BeastId.Choma, new Vector2(0f, -size.y * 0.14f), size.x * 0.46f, 0);
        if (choma != null)
        {
            StartCoroutine(HopIn(choma, -1f));
            GameAudio.Play(Sfx.Pop);
        }
        yield return Wait(1.2f);
        // looks around... then makes up its mind
        if (choma != null)
        {
            yield return Hop(choma, 26f, 0.25f);
            yield return Wait(0.25f);
            yield return Hop(choma, 26f, 0.25f);
        }
        StartCoroutine(Tween(2f, k => tint.color = new Color(1f, 0.75f, 0.45f, Mathf.Lerp(0.28f, 0.14f, k))));
        yield return Say(BeastId.Choma, "Hang on, everyone... I'm coming to get you!", 0, "Audio/Intro/Line_");
        StartCoroutine(Tween(0.4f, k => subtitleGroup.alpha = 1f - k));
        yield return Wait(0.3f);
    }

    // 6. how to play: pull back, let go, bounce
    IEnumerator IntroHowToPlay()
    {
        Actor choma = actors.Count > 0 ? actors[0] : null;
        Caption("AIM  ·  LAUNCH  ·  BOUNCE", "Pull back, let go, and bounce through the wilds to free your friends!", 3.8f);
        Image bumper = Picture(cam, "Bumper", HudVisualUtility.GlowSprite(), new Vector2(size.x * 0.28f, size.y * 0.16f), Vector2.one * size.x * 0.22f, new Color(1f, 0.82f, 0.35f, 0.85f));
        Breathe(bumper.rectTransform, bumper.rectTransform.anchoredPosition, 0.04f, 4f);
        yield return Wait(0.8f);
        if (choma != null)
        {
            // it pulls back a little, then flies up into the light and bounces off
            Vector2 start = choma.home;
            Sprite[] spin = PlaceholderArt.BeastSpinFrames(BeastId.Choma);
            yield return Tween(0.45f, k => choma.home = start + new Vector2(0f, -size.y * 0.03f * Smooth(k)));
            GameAudio.Play(Sfx.Launch);
            if (spin != null)
                choma.frames = spin;
            else
                choma.image.sprite = PlaceholderArt.BeastBall(BeastId.Choma) ?? choma.image.sprite;
            choma.fps = 18f;
            Vector2 from = choma.home, hit = bumper.rectTransform.anchoredPosition - new Vector2(size.x * 0.06f, size.x * 0.06f);
            yield return Tween(0.55f, k => choma.home = Vector2.Lerp(from, hit, k) + new Vector2(0f, Mathf.Sin(k * Mathf.PI) * size.y * 0.05f));
            GameAudio.Play(Sfx.Bumper);
            Sparkles(hit, 24, new Color(1f, 0.85f, 0.4f, 1f));
            Shake(0.3f, 10f);
            Vector2 away = hit + new Vector2(-size.x * 0.9f, size.y * 0.35f);
            yield return Tween(0.7f, k => choma.home = Vector2.Lerp(hit, away, OutCubic(k)));
        }
        yield return Wait(1.6f);
    }

    // 7. the title: the adventure begins
    IEnumerator IntroTitle()
    {
        float cardWidth = Mathf.Min(1000f, size.x - 60f);
        Image dark = Picture(shot, "Dark", null, Vector2.zero, size * 1.2f, new Color(0f, 0f, 0f, 0f));
        yield return Tween(1.0f, k => dark.color = new Color(0.02f, 0.03f, 0.02f, 0.55f * Smooth(k)));
        CanvasGroup card = Group((RectTransform)transform, "TitleCard", new Vector2(0.5f, 0.5f), new Vector2(0f, size.y * 0.04f), new Vector2(cardWidth, 700f));
        card.transform.SetSiblingIndex(flash.transform.GetSiblingIndex());
        card.alpha = 0f;
        TMP_Text logo = LoadingScreen.Ui.Text(card.transform, "Logo", "BUMPER BEASTS", 118f, UiTheme.Gold);
        LoadingScreen.Ui.Place(logo.rectTransform, new Vector2(0f, 140f), new Vector2(cardWidth, 150f));
        logo.outlineWidth = 0.28f;
        logo.enableAutoSizing = true;
        logo.fontSizeMin = 60f;
        logo.fontSizeMax = 118f;
        TMP_Text begins = LoadingScreen.Ui.Text(card.transform, "Begins", "THE ADVENTURE BEGINS", 50f, UiTheme.Cream);
        LoadingScreen.Ui.Place(begins.rectTransform, new Vector2(0f, 30f), new Vector2(cardWidth, 70f));
        begins.enableAutoSizing = true;
        begins.fontSizeMin = 28f;
        begins.fontSizeMax = 50f;
        TMP_Text tap = LoadingScreen.Ui.Text(card.transform, "Tap", "tap to begin", 34f, UiTheme.MutedText);
        LoadingScreen.Ui.Place(tap.rectTransform, new Vector2(0f, -170f), new Vector2(cardWidth, 50f));
        tap.alpha = 0f;
        GameAudio.Play(Sfx.Star);
        yield return Tween(1.1f, k =>
        {
            card.alpha = Smooth(k);
            logo.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.15f, 1f, OutCubic(k));
        });
        yield return WaitForTap(tap, 1.0f);
        Finish();
    }

    // waits for a tap anywhere (the hint pulses), or gives up after a minute
    IEnumerator WaitForTap(TMP_Text hint, float delay)
    {
        float readyAt = Time.unscaledTime + delay;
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
            if (Time.unscaledTime >= readyAt && hint != null)
                hint.alpha = 0.55f + 0.45f * Mathf.Sin((Time.unscaledTime - readyAt) * 3f);
            yield return null;
        }
    }

    // --- the ending's new parts ---

    // "everyone, look here!": a shutter, a white flash, and the moment freezes into a photo
    IEnumerator ShotPhoto()
    {
        yield return Wait(0.2f);
        GameAudio.Play(Sfx.Click);
        GameAudio.PlayPitched(Sfx.Pop, 0.8f, 1.3f);
        Flash(Color.white, 1f, 0.7f);
        frozen = true;
        RectTransform photo = LoadingScreen.Ui.Rect(shot, "Photo", new Vector2(0.5f, 0.5f), Vector2.zero, size);
        CanvasGroup group = photo.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.alpha = 0f;
        // the picture's window: around the five Beasts, a white border, a thick bottom like an instant photo
        float w = size.x * 0.84f, h = Mathf.Min(size.y * 0.4f, w * 0.95f), border = 22f, bottom = 120f;
        Vector2 c = new Vector2(0f, -size.y * 0.13f);
        float left = c.x - w * 0.5f, right = c.x + w * 0.5f, top = c.y + h * 0.5f, low = c.y - h * 0.5f;
        Color outside = new Color(0.02f, 0.03f, 0.02f, 0.88f), paper = new Color(0.98f, 0.97f, 0.93f, 1f);
        float big = Mathf.Max(size.x, size.y) * 2f;
        Picture(photo, "OutTop", null, new Vector2(0f, top + border + big * 0.5f), new Vector2(big * 2f, big), outside);
        Picture(photo, "OutBottom", null, new Vector2(0f, low - bottom - big * 0.5f), new Vector2(big * 2f, big), outside);
        Picture(photo, "OutLeft", null, new Vector2(left - border - big * 0.5f, c.y), new Vector2(big, h + border + bottom + 4f), outside);
        Picture(photo, "OutRight", null, new Vector2(right + border + big * 0.5f, c.y), new Vector2(big, h + border + bottom + 4f), outside);
        Picture(photo, "PaperTop", null, new Vector2(0f, top + border * 0.5f), new Vector2(w + border * 2f, border), paper);
        Picture(photo, "PaperBottom", null, new Vector2(0f, low - bottom * 0.5f), new Vector2(w + border * 2f, bottom), paper);
        Picture(photo, "PaperLeft", null, new Vector2(left - border * 0.5f, c.y - (bottom - border) * 0.25f), new Vector2(border, h + border * 0.5f + bottom * 0.5f), paper);
        Picture(photo, "PaperRight", null, new Vector2(right + border * 0.5f, c.y - (bottom - border) * 0.25f), new Vector2(border, h + border * 0.5f + bottom * 0.5f), paper);
        TMP_Text note = LoadingScreen.Ui.Text(photo, "Note", "the wilds are safe  ·  " + GameSettings.PlayerName + " & friends", 40f, new Color(0.17f, 0.1f, 0.06f, 1f));
        LoadingScreen.Ui.Place(note.rectTransform, new Vector2(0f, low - bottom * 0.5f), new Vector2(w - 40f, bottom - 20f));
        note.fontStyle = FontStyles.Italic;
        note.enableAutoSizing = true;
        note.fontSizeMin = 22f;
        note.fontSizeMax = 40f;
        yield return Wait(0.35f);
        yield return Tween(0.9f, k =>
        {
            float e = Smooth(k);
            group.alpha = e;
            shot.localEulerAngles = new Vector3(0f, 0f, -3.5f * e);
            shot.localScale = Vector3.one * Mathf.Lerp(1f, 0.9f, e);
        });
        yield return Wait(2.8f);
        yield return Dip(0.8f);
        Destroy(photo.gameObject);
        shot.localEulerAngles = Vector3.zero;
        shot.localScale = Vector3.one;
        frozen = false;
    }

    // the credits roll up over the forest at night
    IEnumerator ShotCredits()
    {
        Clear();
        Backdrop(LoadingArt.ForStage(1), 0.1f);
        tint.color = new Color(0.03f, 0.05f, 0.12f, 0.7f);
        Fireflies(30);
        MoveCamera(18f, k => new Vector2(0f, size.y * 0.02f * k), k => 1.04f + 0.04f * k);
        yield return Undip(0.9f);

        float wide = Mathf.Min(1000f, size.x - 60f);
        RectTransform roll = LoadingScreen.Ui.Rect((RectTransform)transform, "CreditsRoll", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(wide, 10f));
        roll.SetSiblingIndex(flash.transform.GetSiblingIndex());
        float y = 0f;
        void Line(string text, float fontSize, Color color, float gapAfter)
        {
            TMP_Text label = LoadingScreen.Ui.Text(roll, "Line", text, fontSize, color);
            LoadingScreen.Ui.Place(label.rectTransform, new Vector2(0f, y - fontSize * 0.7f), new Vector2(wide, fontSize * 1.4f));
            label.alignment = TextAlignmentOptions.Center;
            label.enableAutoSizing = true;
            label.fontSizeMin = fontSize * 0.55f;
            label.fontSizeMax = fontSize;
            label.outlineWidth = 0.15f;
            y -= fontSize * 1.4f + gapAfter;
        }
        void Faces(Func<int, Sprite> art, int count)
        {
            float cell = Mathf.Min(150f, wide / count);
            for (int i = 0; i < count; i++)
            {
                Sprite sprite = art(i);
                if (sprite == null)
                    continue;
                Image ring = LoadingScreen.Ui.Image(roll, "Ring", UiTheme.Gold, HudVisualUtility.CircleSprite());
                LoadingScreen.Ui.Place(ring.rectTransform, new Vector2((i - (count - 1) * 0.5f) * cell, y - cell * 0.45f), Vector2.one * cell * 0.86f);
                Image face = LoadingScreen.Ui.Image(ring.transform, "Face", Color.white, sprite);
                face.preserveAspect = true;
                LoadingScreen.Ui.Fill(face.rectTransform, 0.06f);
            }
            y -= cell + 10f;
        }
        Color muted = UiTheme.MutedText, cream = UiTheme.Cream, gold = UiTheme.Gold;
        Line("BUMPER BEASTS", 86f, gold, 70f);
        Line("A GAME BY", 30f, muted, 6f);
        Line("THE BUMPER BEASTS TEAM", 48f, cream, 56f);
        Line(CreditName.ToUpperInvariant(), 58f, gold, 4f);
        Line(CreditClass, 36f, cream, 80f);
        Line("STARRING", 30f, muted, 14f);
        BeastId[] stars = { BeastId.Choma, BeastId.Thistle, BeastId.Mossback, BeastId.Voltis, BeastId.Ripple };
        Faces(i => PlaceholderArt.BeastPortraitArt(stars[i]), stars.Length);
        Line("CHOMA  ·  THISTLE  ·  MOSSBACK  ·  VOLTIS  ·  RIPPLE", 30f, cream, 60f);
        Line("AND THE GUARDIANS", 30f, muted, 14f);
        string[] guardians = { "Thornmaw", "Terrathorn", "Voltrex", "Maelith", "Pyrax" };
        Faces(i => PlaceholderArt.BossPortrait(guardians[i]), guardians.Length);
        Line("THORNMAW  ·  TERRATHORN  ·  VOLTREX  ·  MAELITH  ·  PYRAX", 28f, cream, 70f);
        Line("MADE WITH UNITY", 30f, muted, 70f);
        Line("SPECIAL THANKS", 30f, muted, 8f);
        Line("everyone who played and tested the game", 36f, cream, 10f);
        Line("and you, " + GameSettings.PlayerName + "!", 48f, gold, 0f);
        float contentHeight = -y;
        float from = -size.y * 0.5f - 20f, to = size.y * 0.5f + contentHeight + 20f;
        float seconds = Mathf.Clamp((to - from) / 210f, 12f, 22f);
        yield return Tween(seconds, k => roll.anchoredPosition = new Vector2(0f, Mathf.Lerp(from, to, k)));
        Destroy(roll.gameObject);
    }

    // the picture test: skip to the five Beasts at home, then the photo, the credits and the title
    public static void JumpToHomeForTest()
    {
        if (current == null)
            return;
        current.StopAllCoroutines();
        current.Clear();
        current.subtitleGroup.alpha = 0f;
        current.SetBars(1f);
        current.StartCoroutine(current.FromHome());
    }

    IEnumerator FromHome()
    {
        yield return ShotHome();
        yield return ShotPhoto();
        yield return ShotCredits();
        yield return ShotTitle();
    }
}
