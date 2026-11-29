using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Ui = LoadingScreen.Ui;

// the SETTINGS and PLAYER PROFILE cards. you can open them from the title screen, the map header
// and the pause menu. each card is on its own overlay canvas above everything, shrinks to fit any
// screen, and closes with its X, DONE, a tap outside it or the android back button.
// SETTINGS: music and sound volume, difficulty, aim settings, screen shake, the profile, the version.
// PLAYER PROFILE: your name and lead Beast, rank, campaign stats, reset progress.
// everything is saved on the phone (GameSettings, GameProgress), there's no online account
public class GameMenus : MonoBehaviour
{
    private const float CardWidth = 900f;
    private static readonly Color32 SliderTrack = new Color32(20, 25, 20, 255);

    private static GameMenus open;

    private RectTransform frame;
    private Vector2 cardSize;
    private Action closed;
    private int lastWidth;
    private int lastHeight;
    private Rect lastSafeArea;

    // settings card stuff
    private TMP_Text musicValue;
    private TMP_Text sfxValue;
    private Button shakeToggle;
    private TMP_Text sensitivityValue;
    private TMP_Text assistValue;
    private float lastPreviewTime;

    // profile card stuff
    private Button resetButton;
    private float resetArmedUntil = -1f;
    private RectTransform avatarRing;
    private Func<BeastId, Sprite> avatarPortraits;

    public static bool IsOpen => open != null;

    // --- how other scripts open the cards ---

    // showProfileButton: false during a stage (resetting your progress there would end the run)
    public static void OpenSettings(bool showProfileButton, Func<BeastId, Sprite> portraits = null, Action onClosed = null)
    {
        GameMenus menu = Create("SettingsMenu", new Vector2(CardWidth, 1780f), onClosed);
        menu.BuildSettings(showProfileButton, portraits);
    }

    // the daily gift card, if today's gift isn't claimed yet. returns false otherwise
    public static bool OpenDailyGiftIfReady(Action onClosed)
    {
        if (!DailyGift.IsReady)
            return false;
        GameMenus menu = Create("DailyGiftMenu", new Vector2(CardWidth, 1000f), onClosed);
        menu.BuildDailyGift();
        return true;
    }

    public static void OpenProfile(Func<BeastId, Sprite> portraits = null, Action onClosed = null)
    {
        GameMenus menu = Create("ProfileMenu", new Vector2(CardWidth, 1460f), onClosed);
        menu.BuildProfile(portraits);
    }

    static GameMenus Create(string name, Vector2 size, Action onClosed)
    {
        if (open != null)
            open.Close();

        GameObject root = new GameObject(name, typeof(RectTransform));
        Canvas canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 900;
        CanvasScaler scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.matchWidthOrHeight = 0.5f;
        root.AddComponent<GraphicRaycaster>();
        if (EventSystem.current == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

        GameMenus menu = root.AddComponent<GameMenus>();
        menu.cardSize = size;
        menu.closed = onClosed;
        open = menu;

        // tapping the dark background closes the card
        Image dim = Ui.Image(root.transform, "Dim", new Color(0.02f, 0.03f, 0.02f, 0.78f), null);
        Ui.Stretch(dim.rectTransform);
        dim.raycastTarget = true;
        Button dimButton = dim.gameObject.AddComponent<Button>();
        dimButton.transition = Selectable.Transition.None;
        dimButton.onClick.AddListener(menu.Close);

        menu.frame = Ui.Rect(root.transform, "Frame", new Vector2(0.5f, 0.5f), Vector2.zero, size);
        menu.Fit();
        return menu;
    }

    RectTransform CreateCard(string title, UiIcon icon)
    {
        RectTransform card = Ui.Rect(frame, "Card", new Vector2(0.5f, 0.5f), Vector2.zero, cardSize);
        UiTheme.StylePanel(card.gameObject, UiTheme.Panel, UiTheme.Gold, 5f).raycastTarget = true;
        card.gameObject.AddComponent<UiPopIn>();

        float top = cardSize.y * 0.5f;
        Image badge = Ui.Image(card, "TitleIcon", UiTheme.Gold, UiIcons.Get(icon));
        badge.preserveAspect = true;
        Ui.Place(badge.rectTransform, new Vector2(-348f, top - 78f), new Vector2(60f, 60f));
        TMP_Text heading = Ui.Text(card, "Title", title, 60f, UiTheme.Gold);
        heading.alignment = TextAlignmentOptions.Left;
        Ui.Place(heading.rectTransform, new Vector2(10f, top - 78f), new Vector2(580f, 84f));

        Button close = RoundButton(card, "Close", UiIcon.Close, new Vector2(cardSize.x * 0.5f - 78f, top - 78f), 92f, UiTheme.Danger);
        close.onClick.AddListener(Close);
        return card;
    }

    // --- settings ---

    void BuildSettings(bool showProfileButton, Func<BeastId, Sprite> portraits)
    {
        RectTransform card = CreateCard("SETTINGS", UiIcon.Gear);
        float y = cardSize.y * 0.5f - 210f;

        // hidden, for demos: tap the SETTINGS title 5 times to open the admin remote (AdminPanel)
        Transform titleObject = card.Find("Title");
        if (titleObject != null)
        {
            titleObject.GetComponent<TMP_Text>().raycastTarget = true;
            Button secret = titleObject.gameObject.AddComponent<Button>();
            secret.transition = Selectable.Transition.None;
            int taps = 0;
            secret.onClick.AddListener(() =>
            {
                if (++taps < 5)
                    return;
                Close();
                AdminPanel.Open();
            });
        }

        musicValue = VolumeRow(card, y, UiIcon.MusicNote, "MUSIC", GameSettings.MusicVolume, UiTheme.Teal, value =>
        {
            GameSettings.MusicVolume = value;
            musicValue.text = Percent(value);
        });
        y -= 190f;
        sfxValue = VolumeRow(card, y, UiIcon.Speaker, "SOUND EFFECTS", GameSettings.SfxVolume, UiTheme.Orange, value =>
        {
            GameSettings.SfxVolume = value;
            sfxValue.text = Percent(value);
            // let the player hear the new volume while dragging (a few times a second at most)
            if (Time.unscaledTime - lastPreviewTime > 0.18f)
            {
                lastPreviewTime = Time.unscaledTime;
                GameAudio.Play(Sfx.Coin);
            }
        });
        y -= 175f;
        // how fast the aim follows your finger: low = steady (smooths out a shaky finger), high = instant.
        // the launch power comes from FULL-POWER SHOTS or how far you pull, not from this slider
        sensitivityValue = VolumeRow(card, y, UiIcon.ArrowUp, "AIM SENSITIVITY", GameSettings.AimSensitivitySlider, UiTheme.Green, value =>
        {
            GameSettings.AimSensitivitySlider = value;
            sensitivityValue.text = SensitivityText();
        });
        sensitivityValue.text = SensitivityText();
        y -= 165f;
        // how much the game helps your shots: bends flights toward enemies and aim lines onto bumpers.
        // 0 = no help, the middle = normal, full = strong (HELL gives no help at all)
        assistValue = VolumeRow(card, y, UiIcon.Star, "AIM ASSIST", GameSettings.AimAssistLevel, UiTheme.Teal, value =>
        {
            GameSettings.AimAssistLevel = value;
            assistValue.text = AssistText();
        });
        assistValue.text = AssistText();
        y -= 165f;

        DifficultyRow(card, y, !showProfileButton);
        y -= 235f;

        shakeToggle = ToggleRow(card, y, UiIcon.Shake, "SCREEN SHAKE", () => GameSettings.ScreenShake,
            value => GameSettings.ScreenShake = value);
        y -= 110f;
        ToggleRow(card, y, UiIcon.Hand, "DRAG ANYWHERE TO AIM", () => GameSettings.DragAnywhere,
            value => GameSettings.DragAnywhere = value);
        y -= 110f;
        // ON: every launch is full power and the drag only picks the direction
        ToggleRow(card, y, UiIcon.Play, "FULL-POWER SHOTS", () => GameSettings.FullPowerShots,
            value => GameSettings.FullPowerShots = value);
        y -= 140f;

        Button replay = TextButton(card, "ReplayTutorial", "REPLAY TUTORIAL",
            new Vector2(showProfileButton ? -195f : 0f, y), new Vector2(showProfileButton ? 370f : 560f, 104f), UiButtonRole.Neutral, 30f);
        replay.onClick.AddListener(() =>
        {
            TutorialDirector.ResetAll();
            UiTheme.SetLabel(replay, "PLAYS IN STAGE 1 & 2");
            replay.GetComponent<Image>().color = UiTheme.Green;
            GameAudio.Play(Sfx.Tutorial);
        });
        if (showProfileButton)
        {
            Button profile = TextButton(card, "OpenProfile", "PROFILE", new Vector2(195f, y), new Vector2(370f, 104f),
                UiButtonRole.Secondary, 34f);
            AddButtonIcon(profile, UiIcon.Person);
            profile.onClick.AddListener(() =>
            {
                Action after = closed;
                closed = null;
                Close();
                OpenProfile(portraits, after);
            });
        }
        y -= 130f;

        Button done = TextButton(card, "Done", "DONE", new Vector2(0f, y), new Vector2(560f, 116f), UiButtonRole.Primary, 46f);
        done.onClick.AddListener(Close);

        TMP_Text footer = Ui.Text(card, "Version", "BUMPER BEASTS  v" + Application.version + "   ·   Saved on this device", 24f, UiTheme.MutedText);
        Ui.Place(footer.rectTransform, new Vector2(0f, -cardSize.y * 0.5f + 52f), new Vector2(820f, 40f));
    }

    TMP_Text VolumeRow(RectTransform card, float y, UiIcon icon, string label, float value, Color fill, Action<float> changed)
    {
        Image iconImage = Ui.Image(card, label + "Icon", UiTheme.MutedText, UiIcons.Get(icon));
        iconImage.preserveAspect = true;
        Ui.Place(iconImage.rectTransform, new Vector2(-350f, y + 42f), new Vector2(56f, 56f));
        TMP_Text title = Ui.Text(card, label + "Label", label, 38f, UiTheme.Cream);
        title.alignment = TextAlignmentOptions.Left;
        Ui.Place(title.rectTransform, new Vector2(-90f, y + 42f), new Vector2(460f, 56f));
        TMP_Text amount = Ui.Text(card, label + "Value", Percent(value), 36f, UiTheme.Gold);
        amount.alignment = TextAlignmentOptions.Right;
        // "NORMAL 50%" needs more room than "80%", so it may shrink a little
        amount.enableAutoSizing = true;
        amount.fontSizeMin = 24f;
        amount.fontSizeMax = 36f;
        Ui.Place(amount.rectTransform, new Vector2(260f, y + 42f), new Vector2(240f, 56f));

        Slider slider = CreateSlider(card, label + "Slider", new Vector2(0f, y - 34f), 760f, value, fill);
        slider.onValueChanged.AddListener(v => changed(v));
        return amount;
    }

    static Slider CreateSlider(Transform parent, string name, Vector2 position, float width, float value, Color fillColor)
    {
        GameObject sliderObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        RectTransform rect = sliderObject.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        Ui.Place(rect, position, new Vector2(width, 76f));
        Image hitArea = sliderObject.GetComponent<Image>();
        hitArea.color = Color.clear; // the whole row reacts to touch, not just the thin bar
        hitArea.raycastTarget = true;

        Image track = Ui.Image(rect, "Track", SliderTrack, HudVisualUtility.RoundedSprite());
        track.type = Image.Type.Sliced;
        track.pixelsPerUnitMultiplier = 3f;
        TrackRect(track.rectTransform, 28f);
        HudVisualUtility.AddOutline(track.gameObject, UiTheme.Ink, new Vector2(2f, -2f));

        RectTransform fillArea = Ui.Rect(rect, "FillArea", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        TrackRect(fillArea, 28f);
        Image fill = Ui.Image(fillArea, "Fill", fillColor, HudVisualUtility.RoundedSprite());
        fill.type = Image.Type.Sliced;
        fill.pixelsPerUnitMultiplier = 3f;
        fill.rectTransform.anchorMin = Vector2.zero;
        fill.rectTransform.anchorMax = new Vector2(value, 1f);
        fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;

        RectTransform handleArea = Ui.Rect(rect, "HandleArea", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        handleArea.anchorMin = Vector2.zero;
        handleArea.anchorMax = Vector2.one;
        handleArea.offsetMin = new Vector2(30f, 0f);
        handleArea.offsetMax = new Vector2(-30f, 0f);
        Image handle = Ui.Image(handleArea, "Handle", UiTheme.Cream, HudVisualUtility.CircleSprite());
        handle.rectTransform.sizeDelta = new Vector2(68f, -8f);
        HudVisualUtility.AddOutline(handle.gameObject, UiTheme.Ink, new Vector2(3f, -3f));
        Shadow shadow = UiTheme.GetOrAddEffect<Shadow>(handle.gameObject);
        shadow.effectColor = new Color(0f, 0f, 0f, 0.4f);
        shadow.effectDistance = new Vector2(0f, -4f);

        Slider slider = sliderObject.AddComponent<Slider>();
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        Navigation navigation = slider.navigation;
        navigation.mode = Navigation.Mode.None;
        slider.navigation = navigation;
        slider.SetValueWithoutNotify(value);
        return slider;
    }

    static void TrackRect(RectTransform rect, float height)
    {
        rect.anchorMin = new Vector2(0f, 0.5f);
        rect.anchorMax = new Vector2(1f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(0f, height);
    }

    // a label with an ON/OFF pill on the right
    Button ToggleRow(RectTransform card, float y, UiIcon icon, string label, Func<bool> get, Action<bool> set)
    {
        Image iconImage = Ui.Image(card, label + "Icon", UiTheme.MutedText, UiIcons.Get(icon));
        iconImage.preserveAspect = true;
        Ui.Place(iconImage.rectTransform, new Vector2(-350f, y), new Vector2(58f, 58f));
        TMP_Text title = Ui.Text(card, label + "Label", label, 36f, UiTheme.Cream);
        title.alignment = TextAlignmentOptions.Left;
        Ui.Place(title.rectTransform, new Vector2(-95f, y), new Vector2(430f, 60f));
        Button toggle = TextButton(card, label + "Toggle", string.Empty, new Vector2(285f, y), new Vector2(190f, 86f), UiButtonRole.Success, 34f);
        toggle.onClick.AddListener(() =>
        {
            set(!get());
            RefreshToggle(toggle, get());
        });
        RefreshToggle(toggle, get());
        return toggle;
    }

    static void RefreshToggle(Button toggle, bool on)
    {
        toggle.GetComponent<Image>().color = on ? (Color)UiTheme.Green : (Color)UiTheme.Locked;
        UiTheme.SetLabel(toggle, on ? "ON" : "OFF");
    }

    static string SensitivityText()
    {
        float slider = GameSettings.AimSensitivitySlider;
        return (slider < 0.34f ? "STEADY " : slider > 0.66f ? "SNAPPY " : "NORMAL ") + Percent(slider);
    }

    static string AssistText()
    {
        float level = GameSettings.AimAssistLevel;
        string word = level < 0.01f ? "OFF" : level < 0.35f ? "LIGHT" : level <= 0.65f ? "NORMAL" : level < 0.92f ? "STRONG" : "MAX";
        return level < 0.01f ? word : word + " " + Percent(level);
    }

    // DIFFICULTY: four pills and a one-line summary of the one you picked. it's locked during a stage
    // (its enemies, barrier and coins were set when the stage started), so change it on the title or map
    void DifficultyRow(RectTransform card, float y, bool locked)
    {
        Image iconImage = Ui.Image(card, "DifficultyIcon", UiTheme.MutedText, UiIcons.Get(UiIcon.Crown));
        iconImage.preserveAspect = true;
        Ui.Place(iconImage.rectTransform, new Vector2(-350f, y + 42f), new Vector2(56f, 56f));
        TMP_Text title = Ui.Text(card, "DifficultyLabel", "DIFFICULTY", 38f, UiTheme.Cream);
        title.alignment = TextAlignmentOptions.Left;
        Ui.Place(title.rectTransform, new Vector2(-90f, y + 42f), new Vector2(460f, 56f));

        TMP_Text note = Ui.Text(card, "DifficultyNote", string.Empty, 26f, UiTheme.MutedText);
        note.enableAutoSizing = true;
        note.fontSizeMin = 18f;
        note.fontSizeMax = 26f;
        Ui.Place(note.rectTransform, new Vector2(0f, y - 132f), new Vector2(800f, 44f));

        GameDifficulty[] levels = { GameDifficulty.Easy, GameDifficulty.Medium, GameDifficulty.Hard, GameDifficulty.Hell };
        Button[] pills = new Button[levels.Length];
        Image[] padlocks = new Image[levels.Length];
        Action refresh = () =>
        {
            GameDifficulty current = GameSettings.Difficulty;
            for (int i = 0; i < pills.Length; i++)
            {
                bool selected = levels[i] == current;
                bool open = Difficulty.IsUnlocked(levels[i]);
                Color face = Difficulty.ColorOf(levels[i]);
                pills[i].GetComponent<Image>().color = selected ? face : Color.Lerp(face, UiTheme.Panel, open ? 0.72f : 0.88f);
                // HARD and HELL show a padlock until the difficulty before them is finished
                padlocks[i].enabled = !open;
                UiTheme.SetLabel(pills[i], open ? Difficulty.Name(levels[i]) : "<alpha=#88>" + Difficulty.Name(levels[i]));
                Vector3 scale = Vector3.one * (selected ? 1.08f : 1f);
                pills[i].transform.localScale = scale;
                UiButtonFeedback feedback = pills[i].GetComponent<UiButtonFeedback>();
                if (feedback != null)
                    feedback.SetBaseScale(scale);
            }
            // each difficulty is its own campaign (GameProgress): say where you are in this one
            GameProgress progress = GameProgress.Instance;
            string campaign = progress != null
                ? "  ·  own progress: " + Mathf.Min(progress.ClearedFor(current), ChapterData.StageCount) + "/" +
                  ChapterData.StageCount + " stages, <color=#" + Difficulty.StarHex(current) + ">" + progress.StarsFor(current) + " stars</color>"
                : string.Empty;
            note.text = locked ? "Locked during a stage. Change it on the map." : DifficultySummary(current) + campaign;
        };

        const float pillWidth = 182f;
        const float gap = 14f;
        float left = -(levels.Length * pillWidth + (levels.Length - 1) * gap) * 0.5f + pillWidth * 0.5f;
        for (int i = 0; i < levels.Length; i++)
        {
            GameDifficulty level = levels[i];
            pills[i] = TextButton(card, "Difficulty" + Difficulty.Name(level), Difficulty.Name(level),
                new Vector2(left + i * (pillWidth + gap), y - 52f), new Vector2(pillWidth, 84f), UiButtonRole.Neutral, 30f);
            pills[i].interactable = !locked;
            padlocks[i] = Ui.Image(pills[i].transform, "Padlock", UiTheme.Cream, UiIcons.Get(UiIcon.Lock));
            padlocks[i].preserveAspect = true;
            padlocks[i].rectTransform.anchorMin = padlocks[i].rectTransform.anchorMax = new Vector2(0.88f, 0.86f);
            padlocks[i].rectTransform.sizeDelta = new Vector2(34f, 34f);
            pills[i].onClick.AddListener(() =>
            {
                if (!Difficulty.IsUnlocked(level))
                {
                    // still locked: say how to open it
                    GameAudio.Play(Sfx.Denied);
                    note.text = "<color=#" + Difficulty.Hex(level) + ">" + Difficulty.UnlockHint(level) + "</color>";
                    StageToast.Show(Difficulty.Name(level) + " IS LOCKED", Difficulty.UnlockHint(level), Difficulty.ColorOf(level), 2.2f, 0.82f);
                    return;
                }
                bool changed = GameSettings.Difficulty != level;
                GameSettings.Difficulty = level;
                GameAudio.Play(level == GameDifficulty.Hell ? Sfx.PowerBumper : Sfx.Coin);
                refresh();
                // a new difficulty is a new campaign: tell the player where it starts
                GameProgress progress = GameProgress.Instance;
                if (changed && progress != null)
                    StageToast.Show(Difficulty.Name(level) + " CAMPAIGN",
                        progress.ClearedFor(level) == 0 ? "A fresh start from stage 1 - with your Beasts and upgrades"
                            : "Back to stage " + Mathf.Min(progress.HighestUnlockedStage, ChapterData.StageCount),
                        Difficulty.ColorOf(level), 1.8f, 0.82f);
            });
        }
        refresh();
    }

    static string DifficultySummary(GameDifficulty difficulty)
    {
        switch (difficulty)
        {
            case GameDifficulty.Easy: return "Slow enemies, +3 barrier, every shot full power";
            case GameDifficulty.Hard: return "Fast, tough enemies, -1 barrier  ·  coins x1.5";
            case GameDifficulty.Hell: return "Brutal enemies, -2 barrier, no aim help  ·  coins x2";
            default: return "The game as designed";
        }
    }

    static string Percent(float value)
    {
        return Mathf.RoundToInt(value * 100f).ToString(CultureInfo.InvariantCulture) + "%";
    }

    // --- profile ---

    void BuildProfile(Func<BeastId, Sprite> portraits)
    {
        RectTransform card = CreateCard("PLAYER PROFILE", UiIcon.Person);
        GameProgress progress = GameProgress.Instance;
        if (progress == null)
            progress = new GameObject("GameProgress").AddComponent<GameProgress>();

        float top = cardSize.y * 0.5f;

        // picture: your own photo, or the Beast the player picked (tap it for the next one they have),
        // or the squad's lead
        Image ring = Ui.Image(card, "AvatarRing", UiTheme.Gold, HudVisualUtility.CircleSprite());
        Ui.Place(ring.rectTransform, new Vector2(0f, top - 250f), new Vector2(230f, 230f));
        ring.raycastTarget = true;
        // use the map's portraits if it's there (painted ones for Choma and Thistle), otherwise the
        // Beast's art in Resources/Placeholders, otherwise its first letter
        if (portraits == null)
        {
            GameHubController hub = FindAnyObjectByType<GameHubController>();
            if (hub != null)
                portraits = hub.GetBeastPortrait;
        }
        avatarRing = ring.rectTransform;
        avatarPortraits = portraits;
        BeastId shown = ProfileBeast(progress);
        Action refreshPhotoButtons = null;
        ShowAvatar(shown);
        Button changePicture = ring.gameObject.AddComponent<Button>();
        changePicture.targetGraphic = ring;
        changePicture.onClick.AddListener(() =>
        {
            shown = NextUnlockedBeast(progress, shown);
            GameSettings.ProfileAvatar = (int)shown;
            ShowAvatar(shown);
            GameAudio.Play(Sfx.Click);
            refreshPhotoButtons?.Invoke();
        });

        // name (tap to change it)
        TMP_InputField nameField = CreateNameField(card, new Vector2(0f, top - 440f), new Vector2(660f, 104f));
        nameField.SetTextWithoutNotify(GameSettings.PlayerName);
        TMP_Text hint = Ui.Text(card, "NameHint", "TAP THE PICTURE FOR A BEAST, OR UPLOAD YOUR OWN PHOTO", 22f, UiTheme.MutedText);
        Ui.Place(hint.rectTransform, new Vector2(0f, top - 508f), new Vector2(780f, 34f));

        // UPLOAD PHOTO (the phone's gallery or the PC's pictures) and back to a Beast picture
        Button upload = TextButton(card, "UploadPhoto", ProfilePhoto.CanPick ? "UPLOAD PHOTO" : "PHOTOS: PHONE OR PC",
            new Vector2(-205f, top - 580f), new Vector2(380f, 84f), UiButtonRole.Secondary, 28f);
        upload.interactable = ProfilePhoto.CanPick;
        Button switchBack = TextButton(card, "PhotoOrBeast", string.Empty, new Vector2(205f, top - 580f), new Vector2(380f, 84f),
            UiButtonRole.Neutral, 28f);
        refreshPhotoButtons = () =>
        {
            switchBack.gameObject.SetActive(ProfilePhoto.Has);
            UiTheme.SetLabel(switchBack, ProfilePhoto.InUse ? "USE A BEAST" : "USE MY PHOTO");
        };
        refreshPhotoButtons();
        upload.onClick.AddListener(() =>
        {
            UiTheme.SetLabel(upload, "PICKING...");
            ProfilePhoto.Pick(ok =>
            {
                if (upload == null)
                    return;
                UiTheme.SetLabel(upload, "UPLOAD PHOTO");
                GameAudio.Play(ok ? Sfx.Star : Sfx.Click);
                ShowAvatar(shown);
                refreshPhotoButtons();
            });
        });
        switchBack.onClick.AddListener(() =>
        {
            if (ProfilePhoto.InUse)
            {
                ProfilePhoto.StopUsing();
                GameSettings.ProfileAvatar = (int)shown;
            }
            else
                ProfilePhoto.UseAgain();
            GameAudio.Play(Sfx.Click);
            ShowAvatar(shown);
            refreshPhotoButtons();
        });

        int cleared = Mathf.Min(progress.HighestClearedStage, ChapterData.StageCount);
        int bosses = 0;
        for (int chapter = 0; chapter < ChapterData.ChapterCount; chapter++)
        {
            if (cleared >= ChapterData.LastStage(chapter))
                bosses++;
        }
        int beasts = 0;
        foreach (BeastId beast in BeastRoster.AllBeasts)
        {
            if (progress.IsBeastUnlocked(beast))
                beasts++;
        }

        TMP_Text rank = Ui.Text(card, "Rank", RankTitle(bosses, cleared) + "  ·  <color=#" + Difficulty.StarHex(GameSettings.Difficulty) + ">" +
            progress.TotalStars + " STARS</color>", 36f, UiTheme.Gold);
        Ui.Place(rank.rectTransform, new Vector2(0f, top - 665f), new Vector2(760f, 52f));

        // every difficulty's stars in its own color (HARD and HELL say LOCKED until they open)
        string starRow = string.Empty;
        for (int d = (int)GameDifficulty.Easy; d <= (int)GameDifficulty.Hell; d++)
        {
            GameDifficulty level = (GameDifficulty)d;
            starRow += (starRow.Length > 0 ? "   " : string.Empty) + "<color=#" + Difficulty.Hex(level) + ">" + Difficulty.Name(level) + "</color> " +
                (Difficulty.IsUnlocked(level) ? "<color=#" + Difficulty.StarHex(level) + ">" + progress.StarsFor(level) + "</color>" : "<color=#8A8370>LOCKED</color>");
        }
        TMP_Text stars = Ui.Text(card, "StarsByDifficulty", "STARS  " + starRow, 26f, UiTheme.MutedText);
        stars.enableAutoSizing = true;
        stars.fontSizeMin = 18f;
        stars.fontSizeMax = 26f;
        Ui.Place(stars.rectTransform, new Vector2(0f, top - 720f), new Vector2(820f, 40f));

        float gridTop = top - 810f;
        StatTile(card, new Vector2(-205f, gridTop), "STAGES CLEARED", cleared + " / " + ChapterData.StageCount);
        StatTile(card, new Vector2(205f, gridTop), "COINS", progress.Coins.ToString("#,0", CultureInfo.InvariantCulture));
        StatTile(card, new Vector2(-205f, gridTop - 122f), "BEASTS", beasts + " / " + BeastRoster.AllBeasts.Length);
        StatTile(card, new Vector2(205f, gridTop - 122f), "BOSSES DEFEATED", bosses + " / " + ChapterData.ChapterCount);
        StatTile(card, new Vector2(-205f, gridTop - 244f), "LAUNCH POWER", "LV " + progress.LaunchPowerLevel);
        StatTile(card, new Vector2(205f, gridTop - 244f), "SKILL COOLDOWN", "LV " + progress.SkillCooldownLevel);

        // campaign progress bar
        float barY = gridTop - 375f;
        float ratio = cleared / (float)ChapterData.StageCount;
        TMP_Text barLabel = Ui.Text(card, "CampaignLabel", "CAMPAIGN  " + Mathf.RoundToInt(ratio * 100f) + "%", 26f, UiTheme.MutedText);
        barLabel.alignment = TextAlignmentOptions.Left;
        Ui.Place(barLabel.rectTransform, new Vector2(-180f, barY + 30f), new Vector2(420f, 40f));
        Image barBack = Ui.Image(card, "CampaignBar", SliderTrack, HudVisualUtility.RoundedSprite());
        barBack.type = Image.Type.Sliced;
        barBack.pixelsPerUnitMultiplier = 3f;
        Ui.Place(barBack.rectTransform, new Vector2(0f, barY - 8f), new Vector2(780f, 26f));
        Image barFill = Ui.Image(barBack.rectTransform, "Fill", UiTheme.Green, HudVisualUtility.RoundedSprite());
        barFill.type = Image.Type.Sliced;
        barFill.pixelsPerUnitMultiplier = 3f;
        barFill.rectTransform.anchorMin = Vector2.zero;
        barFill.rectTransform.anchorMax = new Vector2(Mathf.Max(0.02f, ratio), 1f);
        barFill.rectTransform.offsetMin = barFill.rectTransform.offsetMax = Vector2.zero;

        float buttonsY = -cardSize.y * 0.5f + 140f;
        resetButton = TextButton(card, "ResetProgress", "RESET PROGRESS", new Vector2(-205f, buttonsY), new Vector2(380f, 104f),
            UiButtonRole.Neutral, 30f);
        resetButton.onClick.AddListener(OnResetPressed);
        Button done = TextButton(card, "Done", "DONE", new Vector2(205f, buttonsY), new Vector2(380f, 104f), UiButtonRole.Primary, 42f);
        done.onClick.AddListener(Close);

        TMP_Text footer = Ui.Text(card, "Saved", "Saved on this device. Your name and picture show on the online ranks.", 24f, UiTheme.MutedText);
        Ui.Place(footer.rectTransform, new Vector2(0f, -cardSize.y * 0.5f + 52f), new Vector2(820f, 40f));
    }

    // the profile picture's Beast: the one picked (if it's still unlocked), else the squad's lead
    static BeastId ProfileBeast(GameProgress progress)
    {
        int picked = GameSettings.ProfileAvatar;
        if (picked >= 0 && picked < BeastRoster.AllBeasts.Length && progress.IsBeastUnlocked(BeastRoster.AllBeasts[picked]))
            return BeastRoster.AllBeasts[picked];
        return progress.Squad.Count > 0 ? progress.Squad[0] : BeastId.Choma;
    }

    static BeastId NextUnlockedBeast(GameProgress progress, BeastId current)
    {
        int start = System.Array.IndexOf(BeastRoster.AllBeasts, current);
        for (int step = 1; step <= BeastRoster.AllBeasts.Length; step++)
        {
            BeastId next = BeastRoster.AllBeasts[(start + step) % BeastRoster.AllBeasts.Length];
            if (progress.IsBeastUnlocked(next))
                return next;
        }
        return current;
    }

    // draws the photo or the Beast inside the profile picture's gold ring (again each time it changes)
    void ShowAvatar(BeastId beast)
    {
        if (avatarRing == null)
            return;
        for (int index = avatarRing.childCount - 1; index >= 0; index--)
            Destroy(avatarRing.GetChild(index).gameObject);

        if (ProfilePhoto.InUse)
        {
            // the player's own photo (already round)
            Image photo = Ui.Image(avatarRing, "Photo", Color.white, ProfilePhoto.Sprite);
            photo.preserveAspect = true;
            Ui.Fill(photo.rectTransform, 0.04f);
            Image swap = Ui.Image(avatarRing, "ChangeBadge", UiTheme.Gold, HudVisualUtility.CircleSprite());
            swap.rectTransform.anchorMin = swap.rectTransform.anchorMax = new Vector2(0.14f, 0.14f);
            swap.rectTransform.sizeDelta = new Vector2(62f, 62f);
            TMP_Text swapArrows = Ui.Text(swap.rectTransform, "Arrows", "<>", 30f, UiTheme.Ink);
            Ui.Stretch(swapArrows.rectTransform);
            return;
        }

        Image face = Ui.Image(avatarRing, "Face", ElementVisuals.GetColor(BeastRoster.GetElement(beast)) * 0.55f, HudVisualUtility.CircleSprite());
        face.color = new Color(face.color.r, face.color.g, face.color.b, 1f);
        Ui.Fill(face.rectTransform, 0.05f);
        Sprite portrait = avatarPortraits != null ? avatarPortraits(beast)
            : PlaceholderArt.HasPaintedArt(beast) ? null : PlaceholderArt.BeastIdle(beast);
        if (portrait != null)
        {
            Image art = Ui.Image(avatarRing, "Portrait", Color.white, portrait);
            art.preserveAspect = true;
            Ui.Fill(art.rectTransform, 0.08f);
        }
        else
        {
            TMP_Text initial = Ui.Text(avatarRing, "Initial", BeastRoster.GetName(beast).Substring(0, 1), 110f, UiTheme.Cream);
            Ui.Stretch(initial.rectTransform);
        }
        Image element = Ui.Image(avatarRing, "Element", Color.white, ElementVisuals.GetIcon(BeastRoster.GetElement(beast)));
        element.rectTransform.anchorMin = element.rectTransform.anchorMax = new Vector2(0.86f, 0.14f);
        element.rectTransform.sizeDelta = new Vector2(70f, 70f);
        // a small swap badge so it's clear the picture can be tapped
        Image badge = Ui.Image(avatarRing, "ChangeBadge", UiTheme.Gold, HudVisualUtility.CircleSprite());
        badge.rectTransform.anchorMin = badge.rectTransform.anchorMax = new Vector2(0.14f, 0.14f);
        badge.rectTransform.sizeDelta = new Vector2(62f, 62f);
        TMP_Text arrows = Ui.Text(badge.rectTransform, "Arrows", "<>", 30f, UiTheme.Ink);
        Ui.Stretch(arrows.rectTransform);
    }

    static string RankTitle(int bosses, int cleared)
    {
        if (cleared >= ChapterData.StageCount) return "LEGENDARY BEAST KEEPER";
        switch (bosses)
        {
            case 0: return cleared > 0 ? "ROOKIE KEEPER" : "NEW KEEPER";
            case 1: return "WILDROOT RANGER";
            case 2: return "STONE WARDEN";
            case 3: return "STORM CHASER";
            default: return "TIDE GUARDIAN";
        }
    }

    static void StatTile(RectTransform card, Vector2 position, string title, string value)
    {
        RectTransform tile = Ui.Rect(card, title + "Tile", new Vector2(0.5f, 0.5f), position, new Vector2(390f, 108f));
        UiTheme.StylePanel(tile.gameObject, UiTheme.PanelDark, UiTheme.PanelBorder, 2f).raycastTarget = false;
        TMP_Text label = Ui.Text(tile, "Label", title, 22f, UiTheme.MutedText);
        Ui.Place(label.rectTransform, new Vector2(0f, 26f), new Vector2(370f, 32f));
        TMP_Text amount = Ui.Text(tile, "Value", value, 40f, UiTheme.Cream);
        Ui.Place(amount.rectTransform, new Vector2(0f, -16f), new Vector2(370f, 54f));
    }

    static TMP_InputField CreateNameField(RectTransform parent, Vector2 position, Vector2 size)
    {
        // made inactive first so the input field only starts once all its parts are connected
        GameObject fieldObject = new GameObject("NameField", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        fieldObject.SetActive(false);
        RectTransform rect = fieldObject.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        Ui.Place(rect, position, size);
        Image back = UiTheme.StylePanel(fieldObject, UiTheme.PanelDark, UiTheme.Gold, 3f);
        back.raycastTarget = true;

        RectTransform viewport = Ui.Rect(rect, "TextArea", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        viewport.anchorMin = Vector2.zero;
        viewport.anchorMax = Vector2.one;
        viewport.offsetMin = new Vector2(24f, 8f);
        viewport.offsetMax = new Vector2(-24f, -8f);
        viewport.gameObject.AddComponent<RectMask2D>();

        TMP_Text text = CreateFieldText(viewport, "Text", UiTheme.Cream);
        TMP_Text placeholder = CreateFieldText(viewport, "Placeholder", new Color32(205, 196, 168, 140));
        placeholder.text = "ENTER YOUR NAME";

        TMP_InputField field = fieldObject.AddComponent<TMP_InputField>();
        field.textViewport = viewport;
        field.textComponent = text;
        field.placeholder = placeholder;
        field.targetGraphic = back;
        field.characterLimit = GameSettings.MaxNameLength;
        field.lineType = TMP_InputField.LineType.SingleLine;
        field.contentType = TMP_InputField.ContentType.Standard;
        field.caretColor = UiTheme.Gold;
        field.customCaretColor = true;
        field.caretWidth = 4;
        field.selectionColor = new Color(1f, 0.8f, 0.26f, 0.35f);
        // only letters, numbers, spaces and dashes (the game font has no other symbols), in upper case
        field.onValidateInput = (input, index, character) =>
        {
            if (character >= 'a' && character <= 'z')
                return char.ToUpperInvariant(character);
            if ((character >= 'A' && character <= 'Z') || (character >= '0' && character <= '9') ||
                character == ' ' || character == '-' || character == '_')
                return character;
            return '\0';
        };
        field.onEndEdit.AddListener(value =>
        {
            GameSettings.PlayerName = value;
            field.SetTextWithoutNotify(GameSettings.PlayerName);
        });
        fieldObject.SetActive(true);
        return field;
    }

    static TMP_Text CreateFieldText(RectTransform viewport, string name, Color color)
    {
        GameObject textObject = new GameObject(name, typeof(RectTransform));
        textObject.transform.SetParent(viewport, false);
        TMP_Text label = textObject.AddComponent<TextMeshProUGUI>();
        HudVisualUtility.ApplyTextStyle(label);
        label.fontSize = 46f;
        label.enableAutoSizing = false;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.richText = false;
        label.color = color;
        Ui.Stretch(label.rectTransform);
        return label;
    }

    void OnResetPressed()
    {
        if (Time.unscaledTime > resetArmedUntil)
        {
            // the first tap only gets it ready, a second tap within a few seconds resets
            resetArmedUntil = Time.unscaledTime + 3f;
            resetButton.GetComponent<Image>().color = UiTheme.Danger;
            UiTheme.SetLabel(resetButton, "TAP AGAIN TO RESET");
            GameAudio.Play(Sfx.Denied);
            return;
        }

        resetArmedUntil = -1f;
        if (GameProgress.Instance != null)
            GameProgress.Instance.ResetProgress();
        // HARD and HELL lock again, and the saved choice goes back to MEDIUM
        Difficulty.ResetUnlocks();
        GameSettings.Difficulty = GameDifficulty.Medium;
        EndingCutscene.ForgetSeen();
        Close();
        // rebuild the map from the new save
        LoadingScreen.LoadHub();
    }

    // --- daily gift ---

    private RectTransform giftTodayTile;
    private float giftClosesAt = -1f;

    void BuildDailyGift()
    {
        RectTransform card = CreateCard("DAILY GIFT", UiIcon.Star);
        float top = cardSize.y * 0.5f;
        int today = DailyGift.CurrentDay;

        TMP_Text intro = Ui.Text(card, "Intro", "Come back every day for bigger gifts!", 32f, UiTheme.MutedText);
        Ui.Place(intro.rectTransform, new Vector2(0f, top - 165f), new Vector2(800f, 48f));

        const float tileWidth = 188f, tileHeight = 196f;
        for (int day = 1; day <= DailyGift.Rewards.Length; day++)
        {
            int row = day <= 4 ? 0 : 1;
            int column = row == 0 ? day - 1 : day - 5;
            int inRow = row == 0 ? 4 : 3;
            float x = (column - (inRow - 1) * 0.5f) * (tileWidth + 18f);
            float y = top - 335f - row * (tileHeight + 22f);
            bool claimed = day < today;
            bool isToday = day == today;
            bool finalDay = day == DailyGift.Rewards.Length;

            RectTransform tile = Ui.Rect(card, "Day" + day, new Vector2(0.5f, 0.5f), new Vector2(x, y), new Vector2(tileWidth, tileHeight));
            Color back = isToday ? new Color32(70, 58, 24, 255) : claimed ? new Color32(40, 62, 36, 255) : (Color)UiTheme.PanelDark;
            UiTheme.StylePanel(tile.gameObject, back, isToday ? UiTheme.Gold : UiTheme.PanelBorder, isToday ? 5f : 2f).raycastTarget = false;
            TMP_Text dayLabel = Ui.Text(tile, "Label", finalDay ? "DAY 7 BONUS" : "DAY " + day, 24f, isToday ? UiTheme.Gold : UiTheme.MutedText);
            Ui.Place(dayLabel.rectTransform, new Vector2(0f, 70f), new Vector2(tileWidth - 12f, 34f));
            Image coin = Ui.Image(tile, "Coin", Color.white, UiIcons.Get(UiIcon.Coin));
            coin.preserveAspect = true;
            Ui.Place(coin.rectTransform, new Vector2(0f, 6f), new Vector2(finalDay ? 86f : 70f, finalDay ? 86f : 70f));
            TMP_Text amount = Ui.Text(tile, "Amount", "+" + DailyGift.RewardFor(day), 36f, UiTheme.Cream);
            Ui.Place(amount.rectTransform, new Vector2(0f, -62f), new Vector2(tileWidth - 12f, 44f));
            if (claimed)
            {
                Image check = Ui.Image(tile, "Claimed", new Color32(150, 236, 110, 255), UiIcons.Get(UiIcon.Check));
                check.preserveAspect = true;
                Ui.Place(check.rectTransform, new Vector2(56f, 52f), new Vector2(54f, 54f));
            }
            if (isToday)
                giftTodayTile = tile;
        }

        int reward = DailyGift.RewardFor(today);
        Button claim = TextButton(card, "Claim", "CLAIM  " + UiTheme.Coin(reward), new Vector2(0f, -top + 190f), new Vector2(620f, 124f),
            UiButtonRole.Primary, 44f);
        claim.onClick.AddListener(() =>
        {
            if (giftClosesAt > 0f)
                return;
            int coins = DailyGift.Claim();
            GameAudio.Play(Sfx.Gift);
            UiTheme.SetLabel(claim, coins > 0 ? "+" + coins + " COINS!" : "COLLECTED");
            claim.GetComponent<Image>().color = UiTheme.Green;
            giftClosesAt = Time.unscaledTime + 1.1f;
        });

        TMP_Text footer = Ui.Text(card, "Rule", "Miss a day and the streak starts again from day 1.", 24f, UiTheme.MutedText);
        Ui.Place(footer.rectTransform, new Vector2(0f, -top + 70f), new Vector2(820f, 40f));
    }

    void AnimateDailyGift()
    {
        if (giftTodayTile != null)
        {
            float pulse = giftClosesAt > 0f ? 1.08f : 1f + 0.04f * Mathf.Sin(Time.unscaledTime * 5f);
            giftTodayTile.localScale = new Vector3(pulse, pulse, 1f);
        }
        if (giftClosesAt > 0f && Time.unscaledTime >= giftClosesAt)
        {
            giftClosesAt = -1f;
            Close();
        }
    }

    // --- shared parts ---

    static Button TextButton(RectTransform parent, string name, string label, Vector2 position, Vector2 size,
        UiButtonRole role, float fontSize)
    {
        GameObject buttonObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);
        Ui.Place(buttonObject.GetComponent<RectTransform>(), position, size);
        Button button = buttonObject.GetComponent<Button>();
        UiTheme.StyleButton(button, role, false, fontSize);
        UiTheme.SetLabel(button, label);
        return button;
    }

    static void AddButtonIcon(Button button, UiIcon icon)
    {
        Image image = Ui.Image(button.transform, "Icon", UiTheme.Cream, UiIcons.Get(icon));
        image.preserveAspect = true;
        image.rectTransform.anchorMin = image.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        image.rectTransform.sizeDelta = new Vector2(56f, 56f);
        image.rectTransform.anchoredPosition = new Vector2(64f, 0f);
    }

    public static Button RoundButton(Transform parent, string name, UiIcon icon, Vector2 position, float size, Color faceColor)
    {
        GameObject buttonObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);
        Ui.Place(buttonObject.GetComponent<RectTransform>(), position, new Vector2(size, size));
        Image bezel = buttonObject.GetComponent<Image>();
        bezel.sprite = HudVisualUtility.CircleSprite();
        bezel.color = UiTheme.Ink;
        bezel.raycastTarget = true;
        Image face = Ui.Image(buttonObject.transform, "Face", faceColor, HudVisualUtility.CircleSprite());
        Ui.Fill(face.rectTransform, 0.08f);
        Image gloss = Ui.Image(buttonObject.transform, "Gloss", new Color(1f, 1f, 1f, 0.16f), HudVisualUtility.CircleSprite());
        gloss.rectTransform.anchorMin = new Vector2(0.24f, 0.54f);
        gloss.rectTransform.anchorMax = new Vector2(0.76f, 0.86f);
        gloss.rectTransform.offsetMin = gloss.rectTransform.offsetMax = Vector2.zero;
        Image glyph = Ui.Image(buttonObject.transform, "Glyph", UiTheme.Cream, UiIcons.Get(icon));
        glyph.preserveAspect = true;
        Ui.Fill(glyph.rectTransform, 0.27f);
        Shadow shadow = UiTheme.GetOrAddEffect<Shadow>(buttonObject);
        shadow.effectColor = new Color(0f, 0f, 0f, 0.4f);
        shadow.effectDistance = new Vector2(0f, -5f);

        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = bezel;
        button.transition = Selectable.Transition.ColorTint;
        buttonObject.AddComponent<UiButtonFeedback>();
        return button;
    }

    // --- update ---

    void Update()
    {
        if (Screen.width != lastWidth || Screen.height != lastHeight || Screen.safeArea != lastSafeArea)
            Fit();

        // android back button
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            Close();
            return;
        }

        AnimateDailyGift();

        if (resetButton != null && resetArmedUntil > 0f && Time.unscaledTime > resetArmedUntil)
        {
            resetArmedUntil = -1f;
            resetButton.GetComponent<Image>().color = UiTheme.Panel;
            UiTheme.SetLabel(resetButton, "RESET PROGRESS");
        }
    }

    // shrinks the card to fit inside the safe area on small or wide screens
    void Fit()
    {
        lastWidth = Screen.width;
        lastHeight = Screen.height;
        lastSafeArea = Screen.safeArea;
        RectTransform canvasRect = transform as RectTransform;
        if (frame == null || canvasRect == null || lastWidth <= 0 || lastHeight <= 0)
            return;

        Canvas.ForceUpdateCanvases();
        Vector2 canvas = canvasRect.rect.size;
        float safeHeight = canvas.y * (lastSafeArea.height / lastHeight);
        float safeWidth = canvas.x * (lastSafeArea.width / lastWidth);
        float scale = Mathf.Min(1f, (safeWidth - 40f) / cardSize.x, (safeHeight - 60f) / cardSize.y);
        frame.localScale = Vector3.one * Mathf.Max(0.3f, scale);
        float safeCenter = (lastSafeArea.center.y / lastHeight - 0.5f) * canvas.y;
        frame.anchoredPosition = new Vector2(0f, safeCenter);
    }

    public void Close()
    {
        if (open == this)
            open = null;
        GameSettings.Save();
        Action callback = closed;
        closed = null;
        Destroy(gameObject);
        if (callback != null)
            callback();
    }

    void OnDestroy()
    {
        if (open == this)
            open = null;
    }
}
