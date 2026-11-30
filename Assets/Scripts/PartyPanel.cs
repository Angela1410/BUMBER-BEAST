using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// v1.9 the PARTY RAID card (ONLINE > WORLD RAID > PLAY TOGETHER):
// no party yet   MAKE A PARTY, join with a 4-letter code, or pick one of the open parties
// in a party     the code to share, the 4 places (who's in, who's READY), READY / START RAID, LEAVE
// the raid starts for everyone when the leader taps START (Party does the rest)
public class PartyPanel : MonoBehaviour
{
    private static readonly Vector2 CardSize = new Vector2(1000f, 1560f);
    private static PartyPanel open;
    private static bool openOnMap;

    private RectTransform card, body;
    private TMP_InputField codeField;
    private Party.Phase builtFor = (Party.Phase)(-1);
    private bool dirty = true;
    private float nextRebuild, nextList;
    private RectTransform slotsArea, listArea;
    private TMP_Text problemText, startReason;
    private Button readyButton, startButton;
    private List<Party.OpenParty> openParties = new List<Party.OpenParty>();
    private bool listLoading;
    private readonly Dictionary<string, Sprite> faces = new Dictionary<string, Sprite>();

    public static bool IsOpen => open != null;

    public static void Open()
    {
        if (open != null)
            return;
        GameObject root = new GameObject("PartyPanel", typeof(RectTransform));
        Canvas canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 930;
        CanvasScaler scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.matchWidthOrHeight = 0.5f;
        root.AddComponent<GraphicRaycaster>();
        if (EventSystem.current == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        open = root.AddComponent<PartyPanel>();
        open.Build(root.transform);
        GameAudio.Play(Sfx.Click);
    }

    // after "RAID AGAIN TOGETHER": the card opens by itself back on the map
    public static void OpenOnTheMap()
    {
        openOnMap = true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Hook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!openOnMap || Object.FindAnyObjectByType<GameHubController>() == null)
            return;
        openOnMap = false;
        if (Party.State != Party.Phase.Off)
            Open();
    }

    void OnEnable()
    {
        Party.Changed += MarkDirty;
    }

    void OnDisable()
    {
        Party.Changed -= MarkDirty;
    }

    void OnDestroy()
    {
        if (open == this)
            open = null;
    }

    void MarkDirty()
    {
        dirty = true;
    }

    void Build(Transform root)
    {
        Image dim = LoadingScreen.Ui.Image(root, "Dim", new Color(0.02f, 0.03f, 0.05f, 0.88f), null);
        LoadingScreen.Ui.Stretch(dim.rectTransform);
        dim.raycastTarget = true;
        card = LoadingScreen.Ui.Rect(root, "Card", new Vector2(0.5f, 0.5f), Vector2.zero, CardSize);
        UiTheme.StylePanel(card.gameObject, UiTheme.Panel, UiTheme.Gold, 5f).raycastTarget = true;
        Canvas.ForceUpdateCanvases();
        if (root is RectTransform space)
        {
            float scale = Mathf.Min(1f, (space.rect.width - 30f) / CardSize.x, (space.rect.height - 30f) / CardSize.y);
            if (scale > 0f)
                card.localScale = new Vector3(scale, scale, 1f);
        }
        float top = CardSize.y * 0.5f;
        TMP_Text heading = LoadingScreen.Ui.Text(card, "Title", "PARTY RAID", 62f, UiTheme.Gold);
        LoadingScreen.Ui.Place(heading.rectTransform, new Vector2(-150f, top - 70f), new Vector2(600f, 80f));
        heading.alignment = TextAlignmentOptions.Left;
        Button close = MakeButton(card, "CLOSE", new Vector2(CardSize.x * 0.5f - 110f, top - 70f), new Vector2(170f, 84f), UiButtonRole.Neutral, 30f);
        close.GetComponent<Image>().color = UiTheme.Danger;
        close.onClick.AddListener(() => Destroy(gameObject));

        TMP_Text how = LoadingScreen.Ui.Text(card, "How", "up to " + Party.MaxPlayers + " players  ·  everyone launches together  ·  " + Party.HowText, 24f, UiTheme.MutedText);
        LoadingScreen.Ui.Place(how.rectTransform, new Vector2(0f, top - 140f), new Vector2(920f, 70f));
        how.textWrappingMode = TextWrappingModes.Normal;
        how.enableAutoSizing = true;
        how.fontSizeMin = 16f;
        how.fontSizeMax = 24f;

        // today's boss
        OnlineService.RaidDay today = OnlineService.Today;
        Image strip = LoadingScreen.Ui.Image(card, "Boss", new Color(0f, 0f, 0f, 0.35f), HudVisualUtility.RoundedSprite());
        strip.type = Image.Type.Sliced;
        LoadingScreen.Ui.Place(strip.rectTransform, new Vector2(0f, top - 240f), new Vector2(920f, 110f));
        Sprite face = PlaceholderArt.BossPortrait(today.boss);
        if (face != null)
        {
            Image ring = LoadingScreen.Ui.Image(strip.transform, "Ring", UiTheme.Ink, HudVisualUtility.CircleSprite());
            LoadingScreen.Ui.Place(ring.rectTransform, new Vector2(-400f, 0f), new Vector2(96f, 96f));
            Image portrait = LoadingScreen.Ui.Image(ring.transform, "Face", Color.white, face);
            LoadingScreen.Ui.Fill(portrait.rectTransform, 0.04f);
        }
        TMP_Text bossText = LoadingScreen.Ui.Text(strip.transform, "Name", "TODAY'S BOSS:  <color=#FFCC42>" + today.boss.ToUpperInvariant() + "</color>", 34f, UiTheme.Cream);
        LoadingScreen.Ui.Place(bossText.rectTransform, new Vector2(40f, 0f), new Vector2(760f, 60f));
        bossText.richText = true;
        bossText.alignment = TextAlignmentOptions.Left;

        body = LoadingScreen.Ui.Rect(card, "Body", new Vector2(0.5f, 1f), Vector2.zero, new Vector2(CardSize.x, CardSize.y - 320f));
        body.pivot = new Vector2(0.5f, 1f);
        body.anchoredPosition = new Vector2(0f, -320f);
    }

    void Update()
    {
        if (body == null)
            return;
        Party.Phase state = Party.State;
        if (state != builtFor)
        {
            builtFor = state;
            BuildBody();
            dirty = false;
        }
        else if (dirty && Time.unscaledTime >= nextRebuild)
        {
            dirty = false;
            nextRebuild = Time.unscaledTime + 0.25f;
            RefreshBody();
        }
        if (state == Party.Phase.Off && Time.unscaledTime >= nextList && !listLoading)
        {
            nextList = Time.unscaledTime + 5f;
            listLoading = true;
            Party.FetchOpenParties(list =>
            {
                listLoading = false;
                if (this == null)
                    return;
                openParties = list;
                FillOpenList();
            });
        }
    }

    void Clear(RectTransform parent)
    {
        for (int i = parent.childCount - 1; i >= 0; i--)
            Destroy(parent.GetChild(i).gameObject);
    }

    void BuildBody()
    {
        Clear(body);
        slotsArea = listArea = null;
        readyButton = startButton = null;
        problemText = startReason = null;
        if (builtFor == Party.Phase.Off)
            BuildStart();
        else if (builtFor == Party.Phase.Joining)
            BuildJoining();
        else if (builtFor == Party.Phase.Lobby)
            BuildLobby();
        else
            Text(body, "the raid is starting...", 40f, -200f, UiTheme.Gold);
    }

    void RefreshBody()
    {
        if (builtFor == Party.Phase.Lobby)
            FillSlots();
        if (problemText != null)
            problemText.text = Party.Problem;
    }

    // --- no party yet ---

    void BuildStart()
    {
        float y = -30f;
        bool can = Party.Available(out string why);
        problemText = Text(body, can ? Party.Problem : why, 28f, y, UiTheme.Danger);
        problemText.textWrappingMode = TextWrappingModes.Normal;
        problemText.rectTransform.sizeDelta = new Vector2(900f, 70f);
        y -= 100f;
        Button make = MakeButton(body, "MAKE A PARTY", new Vector2(0f, y), new Vector2(700f, 116f), UiButtonRole.Primary, 44f);
        make.interactable = can;
        make.onClick.AddListener(() =>
        {
            GameAudio.Play(Sfx.Play);
            Party.Create();
        });
        y -= 150f;
        Text(body, "or join a friend's party with its code:", 28f, y, UiTheme.Cream);
        y -= 80f;
        codeField = Field("CODE", new Vector2(-150f, y), new Vector2(360f, 100f));
        codeField.characterLimit = 4;
        // letters and numbers only, always in capitals
        codeField.onValidateInput = (text, index, letter) => char.IsLetterOrDigit(letter) ? char.ToUpperInvariant(letter) : '\0';
        Button join = MakeButton(body, "JOIN", new Vector2(210f, y), new Vector2(300f, 100f), UiButtonRole.Secondary, 40f);
        join.interactable = can;
        join.onClick.AddListener(() =>
        {
            GameAudio.Play(Sfx.Click);
            Party.Join(codeField.text);
        });
        y -= 120f;
        Text(body, "OPEN PARTIES", 32f, y, UiTheme.Gold);
        y -= 50f;
        listArea = LoadingScreen.Ui.Rect(body, "OpenParties", new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(920f, 480f));
        listArea.pivot = new Vector2(0.5f, 1f);
        FillOpenList();
    }

    void FillOpenList()
    {
        if (listArea == null)
            return;
        Clear(listArea);
        if (openParties.Count == 0)
        {
            TMP_Text none = LoadingScreen.Ui.Text(listArea, "None", listLoading && nextList < 1f ? "looking..." : "no open parties right now: make one and share the code!", 26f, UiTheme.MutedText);
            LoadingScreen.Ui.Place(none.rectTransform, new Vector2(0f, 200f), new Vector2(900f, 60f));
            none.alignment = TextAlignmentOptions.Center;
            return;
        }
        for (int i = 0; i < openParties.Count && i < 5; i++)
        {
            Party.OpenParty party = openParties[i];
            float rowY = 240f - 46f - i * 94f;
            Image row = LoadingScreen.Ui.Image(listArea, "Row", new Color(0f, 0f, 0f, 0.3f), HudVisualUtility.RoundedSprite());
            row.type = Image.Type.Sliced;
            LoadingScreen.Ui.Place(row.rectTransform, new Vector2(0f, rowY), new Vector2(900f, 84f));
            TMP_Text name = LoadingScreen.Ui.Text(row.transform, "Name", party.leader + "'s party   <color=#CDC4A8>" + party.count + "/" + Party.MaxPlayers + "</color>", 30f, UiTheme.Cream);
            LoadingScreen.Ui.Place(name.rectTransform, new Vector2(-130f, 0f), new Vector2(600f, 60f));
            name.alignment = TextAlignmentOptions.Left;
            name.richText = true;
            string code = party.code;
            Button join = MakeButton((RectTransform)row.transform, "JOIN", new Vector2(330f, 0f), new Vector2(200f, 70f), UiButtonRole.Secondary, 30f);
            join.onClick.AddListener(() =>
            {
                GameAudio.Play(Sfx.Click);
                Party.Join(code);
            });
        }
    }

    // --- joining ---

    void BuildJoining()
    {
        Text(body, "joining party " + Party.Code + "...", 40f, -160f, UiTheme.Gold);
        Text(body, Party.HowText, 24f, -230f, UiTheme.MutedText);
        Button cancel = MakeButton(body, "CANCEL", new Vector2(0f, -400f), new Vector2(400f, 100f), UiButtonRole.Neutral, 36f);
        cancel.onClick.AddListener(() =>
        {
            GameAudio.Play(Sfx.Click);
            Party.Leave();
        });
    }

    // --- in a party ---

    void BuildLobby()
    {
        float y = -20f;
        Text(body, "PARTY CODE", 28f, y, UiTheme.MutedText);
        y -= 80f;
        TMP_Text code = Text(body, Party.Code, 100f, y, UiTheme.Gold);
        code.characterSpacing = 18f;
        y -= 80f;
        Text(body, "share it with your friends (they tap PLAY TOGETHER > JOIN)", 24f, y, UiTheme.Cream);
        y -= 50f;
        slotsArea = LoadingScreen.Ui.Rect(body, "Slots", new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(920f, 440f));
        slotsArea.pivot = new Vector2(0.5f, 1f);
        y -= 470f;
        startReason = Text(body, "", 26f, y, UiTheme.MutedText);
        y -= 90f;
        if (Party.IsLeader)
        {
            startButton = MakeButton(body, "START RAID", new Vector2(-210f, y), new Vector2(400f, 116f), UiButtonRole.Primary, 40f);
            startButton.onClick.AddListener(() =>
            {
                if (!Party.CanStart(out _))
                {
                    GameAudio.Play(Sfx.Denied);
                    return;
                }
                GameAudio.Play(Sfx.Play);
                Party.StartRaid();
            });
        }
        else
        {
            readyButton = MakeButton(body, "READY", new Vector2(-210f, y), new Vector2(400f, 116f), UiButtonRole.Primary, 40f);
            readyButton.onClick.AddListener(() => Party.SetReady(!Party.MeReady));
        }
        Button leave = MakeButton(body, "LEAVE PARTY", new Vector2(210f, y), new Vector2(400f, 116f), UiButtonRole.Neutral, 34f);
        leave.GetComponent<Image>().color = UiTheme.Danger;
        leave.onClick.AddListener(() =>
        {
            GameAudio.Play(Sfx.Click);
            Party.Leave();
        });
        FillSlots();
    }

    void FillSlots()
    {
        if (slotsArea == null)
            return;
        Clear(slotsArea);
        List<Party.Member> members = Party.Members();
        for (int i = 0; i < Party.MaxPlayers; i++)
        {
            float x = i % 2 == 0 ? -232f : 232f;
            float rowY = -110f - (i / 2) * 220f;
            Image slot = LoadingScreen.Ui.Image(slotsArea, "Slot" + i, new Color(0f, 0f, 0f, 0.32f), HudVisualUtility.RoundedSprite());
            slot.type = Image.Type.Sliced;
            RectTransform slotRect = slot.rectTransform;
            slotRect.anchorMin = slotRect.anchorMax = new Vector2(0.5f, 1f);
            slotRect.sizeDelta = new Vector2(450f, 200f);
            slotRect.anchoredPosition = new Vector2(x, rowY);
            if (i >= members.Count)
            {
                TMP_Text empty = LoadingScreen.Ui.Text(slot.transform, "Empty", "waiting for a friend...", 26f, UiTheme.MutedText);
                LoadingScreen.Ui.Stretch(empty.rectTransform);
                empty.alignment = TextAlignmentOptions.Center;
                continue;
            }
            Party.Member member = members[i];
            Color color = Party.Colors[member.color];
            HudVisualUtility.AddOutline(slot.gameObject, color, new Vector2(3f, -3f));
            Image ring = LoadingScreen.Ui.Image(slot.transform, "Ring", color, HudVisualUtility.CircleSprite());
            LoadingScreen.Ui.Place(ring.rectTransform, new Vector2(-150f, 0f), new Vector2(130f, 130f));
            Image face = LoadingScreen.Ui.Image(ring.transform, "Face", Color.white, FaceOf(member));
            LoadingScreen.Ui.Fill(face.rectTransform, 0.06f);
            face.preserveAspect = true;
            TMP_Text name = LoadingScreen.Ui.Text(slot.transform, "Name", member.name + (member.isMe ? " (you)" : ""), 30f, color);
            LoadingScreen.Ui.Place(name.rectTransform, new Vector2(70f, 40f), new Vector2(290f, 50f));
            name.alignment = TextAlignmentOptions.Left;
            name.enableAutoSizing = true;
            name.fontSizeMin = 18f;
            name.fontSizeMax = 30f;
            string status = member.isLeader ? "LEADER" : member.ready ? "<color=#7CFF8A>READY!</color>" : "not ready yet";
            TMP_Text state = LoadingScreen.Ui.Text(slot.transform, "State", status, 26f, UiTheme.Cream);
            LoadingScreen.Ui.Place(state.rectTransform, new Vector2(70f, -10f), new Vector2(290f, 44f));
            state.alignment = TextAlignmentOptions.Left;
            state.richText = true;
            TMP_Text beastName = LoadingScreen.Ui.Text(slot.transform, "Beast", BeastRoster.GetName(member.beast), 22f, UiTheme.MutedText);
            LoadingScreen.Ui.Place(beastName.rectTransform, new Vector2(70f, -55f), new Vector2(290f, 40f));
            beastName.alignment = TextAlignmentOptions.Left;
        }
        if (startReason != null)
        {
            Party.CanStart(out string why);
            startReason.text = Party.IsLeader ? (why.Length > 0 ? why : "everyone is READY: start when you like!")
                : Party.MeReady ? "READY! the leader starts the raid" : "tap READY when you're set";
        }
        if (startButton != null)
            startButton.interactable = Party.CanStart(out _);
        if (readyButton != null)
            UiTheme.SetLabel(readyButton, Party.MeReady ? "NOT READY" : "READY");
        // the leader can change (when the leader leaves): rebuild the buttons for the new leader
        if ((startButton != null) != Party.IsLeader)
            builtFor = (Party.Phase)(-1);
    }

    Sprite FaceOf(Party.Member member)
    {
        if (member.isMe && ProfilePhoto.InUse && ProfilePhoto.Sprite != null)
            return ProfilePhoto.Sprite;
        if (member.pic != 0)
        {
            Sprite cached = ProfilePhoto.Cached(member.id, member.pic);
            if (cached != null)
                return cached;
            string key = member.id + ":" + member.pic;
            if (!faces.ContainsKey(key))
            {
                faces[key] = null;
                OnlineService.FetchPicture(member.id, member.pic, sprite =>
                {
                    if (this != null && sprite != null)
                    {
                        faces[key] = sprite;
                        dirty = true;
                    }
                });
            }
            else if (faces[key] != null)
            {
                return faces[key];
            }
        }
        BeastId beast = member.avatar >= 0 && member.avatar <= 4 ? (BeastId)member.avatar : member.beast;
        Sprite art = PlaceholderArt.BeastPortraitArt(beast);
        return art != null ? art : PlaceholderArt.BeastIdle(beast);
    }

    // --- small UI helpers ---

    TMP_Text Text(RectTransform parent, string text, float size, float y, Color color)
    {
        TMP_Text label = LoadingScreen.Ui.Text(parent, "Text", text, size, color);
        RectTransform rect = label.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.sizeDelta = new Vector2(920f, size * 1.5f);
        rect.anchoredPosition = new Vector2(0f, y);
        label.alignment = TextAlignmentOptions.Center;
        label.richText = true;
        return label;
    }

    Button MakeButton(RectTransform parent, string label, Vector2 position, Vector2 size, UiButtonRole role, float fontSize)
    {
        GameObject buttonObject = new GameObject("Button", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);
        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        if (parent == body)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
        }
        else
        {
            LoadingScreen.Ui.Place(rect, position, size);
        }
        Button button = buttonObject.GetComponent<Button>();
        UiTheme.StyleButton(button, role, false, fontSize);
        UiTheme.SetLabel(button, label);
        return button;
    }

    TMP_InputField Field(string placeholder, Vector2 position, Vector2 size)
    {
        GameObject boxObject = new GameObject("Field", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        boxObject.SetActive(false);
        boxObject.transform.SetParent(body, false);
        RectTransform boxRect = boxObject.GetComponent<RectTransform>();
        boxRect.anchorMin = boxRect.anchorMax = new Vector2(0.5f, 1f);
        boxRect.sizeDelta = size;
        boxRect.anchoredPosition = position;
        Image box = boxObject.GetComponent<Image>();
        box.sprite = HudVisualUtility.RoundedSprite();
        box.type = Image.Type.Sliced;
        box.color = UiTheme.PanelDark;
        RectTransform area = LoadingScreen.Ui.Rect(boxObject.transform, "TextArea", new Vector2(0.5f, 0.5f), Vector2.zero, size - new Vector2(40f, 16f));
        area.gameObject.AddComponent<RectMask2D>();
        TMP_Text text = LoadingScreen.Ui.Text(area, "Text", "", 48f, UiTheme.Gold);
        LoadingScreen.Ui.Stretch(text.rectTransform);
        text.alignment = TextAlignmentOptions.Center;
        TMP_Text hint = LoadingScreen.Ui.Text(area, "Placeholder", placeholder, 40f, UiTheme.MutedText);
        LoadingScreen.Ui.Stretch(hint.rectTransform);
        hint.alignment = TextAlignmentOptions.Center;
        TMP_InputField field = boxObject.AddComponent<TMP_InputField>();
        field.textViewport = area;
        field.textComponent = text;
        field.placeholder = hint;
        field.targetGraphic = box;
        boxObject.SetActive(true);
        return field;
    }
}
