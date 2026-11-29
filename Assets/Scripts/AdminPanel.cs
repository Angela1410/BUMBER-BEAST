using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// the admin remote's screen. open it from Settings by tapping the SETTINGS title 5 times.
// top: THIS PHONE, the switch that lets an admin control this phone (it shows a code).
// below: CONTROL ANOTHER PHONE: find the phones on the same Wi-Fi or hotspot (or type an address),
// type the code shown on that phone, and then every button sends a command to it (AdminCommands),
// with its live status on top
public class AdminPanel : MonoBehaviour
{
    private static readonly Vector2 CardSize = new Vector2(1000f, 1780f);

    private static AdminPanel open;
    public static bool IsOpen => open != null;

    private RectTransform card;
    private RectTransform body;
    private TMP_Text hostLine;
    private Button hostButton;
    private TMP_Text statusText;
    private TMP_Text resultText;
    private TMP_InputField codeField;
    private TMP_InputField addressField;
    private TMP_InputField sayField;
    private TMP_Text stageLabel;
    private AdminLink.FoundHost picked;
    private int stageChoice = 1;
    private bool triple;
    private float nextSearch;
    private string builtFor = "";

    public static void Open()
    {
        if (open != null)
            return;
        GameObject root = new GameObject("AdminPanel", typeof(RectTransform));
        Canvas canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 960;
        CanvasScaler scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.matchWidthOrHeight = 0.5f;
        root.AddComponent<GraphicRaycaster>();
        if (EventSystem.current == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        open = root.AddComponent<AdminPanel>();
        open.Build(root.transform);
        AdminLink.StartController();
    }

    public static void CloseAll()
    {
        if (open != null)
            Destroy(open.gameObject);
    }

    void Build(Transform root)
    {
        Image dim = LoadingScreen.Ui.Image(root, "Dim", new Color(0.02f, 0.03f, 0.02f, 0.85f), null);
        LoadingScreen.Ui.Stretch(dim.rectTransform);
        dim.raycastTarget = true;

        card = LoadingScreen.Ui.Rect(root, "Card", new Vector2(0.5f, 0.5f), Vector2.zero, CardSize);
        UiTheme.StylePanel(card.gameObject, UiTheme.Panel, UiTheme.Gold, 5f).raycastTarget = true;
        FitToScreen(root as RectTransform);

        float top = CardSize.y * 0.5f;
        TMP_Text heading = LoadingScreen.Ui.Text(card, "Title", "ADMIN REMOTE", 58f, UiTheme.Gold);
        LoadingScreen.Ui.Place(heading.rectTransform, new Vector2(-60f, top - 70f), new Vector2(760f, 80f));
        Button close = Danger(MakeButton(card, "CLOSE", new Vector2(CardSize.x * 0.5f - 110f, top - 70f), new Vector2(170f, 84f), UiButtonRole.Neutral, 30f));
        close.onClick.AddListener(() => Destroy(gameObject));

        // this phone
        TMP_Text thisPhone = LoadingScreen.Ui.Text(card, "ThisPhone", "THIS PHONE", 34f, UiTheme.Cream);
        LoadingScreen.Ui.Place(thisPhone.rectTransform, new Vector2(0f, top - 150f), new Vector2(900f, 50f));
        hostButton = MakeButton(card, "", new Vector2(0f, top - 220f), new Vector2(900f, 96f), UiButtonRole.Secondary, 30f);
        hostButton.onClick.AddListener(() =>
        {
            AdminLink.SetHost(!AdminLink.HostOn);
            RefreshHost();
        });
        hostLine = LoadingScreen.Ui.Text(card, "HostLine", "", 28f, UiTheme.MutedText);
        LoadingScreen.Ui.Place(hostLine.rectTransform, new Vector2(0f, top - 300f), new Vector2(900f, 44f));
        RefreshHost();

        TMP_Text other = LoadingScreen.Ui.Text(card, "OtherPhone", "CONTROL ANOTHER PHONE", 34f, UiTheme.Cream);
        LoadingScreen.Ui.Place(other.rectTransform, new Vector2(0f, top - 370f), new Vector2(900f, 50f));
        body = LoadingScreen.Ui.Rect(card, "Body", new Vector2(0.5f, 1f), new Vector2(0f, -400f), new Vector2(CardSize.x, CardSize.y - 400f));
        body.pivot = new Vector2(0.5f, 1f);
        body.anchoredPosition = new Vector2(0f, -400f);
    }

    // the card shrinks on short screens so it always fits
    void FitToScreen(RectTransform root)
    {
        if (root == null)
            return;
        Canvas.ForceUpdateCanvases();
        Vector2 space = root.rect.size;
        float scale = Mathf.Min(1f, (space.x - 30f) / CardSize.x, (space.y - 30f) / CardSize.y);
        if (scale > 0f)
            card.localScale = new Vector3(scale, scale, 1f);
    }

    void RefreshHost()
    {
        UiTheme.SetLabel(hostButton, AdminLink.HostOn ? "AN ADMIN CAN CONTROL THIS PHONE: ON" : "LET AN ADMIN CONTROL THIS PHONE: OFF");
        hostButton.GetComponent<Image>().color = AdminLink.HostOn ? UiTheme.Green : UiTheme.RoleColor(UiButtonRole.Secondary);
        hostLine.text = AdminLink.HostOn
            ? "code " + AdminLink.HostCode + "   ·   address " + AdminLink.HostAddress + (AdminLink.HostPaired ? "   ·   admin connected" : "")
            : "turn this on for the phone that plays the demo";
    }

    void Update()
    {
        RefreshHost();
        if (!AdminLink.Paired && Time.unscaledTime >= nextSearch)
        {
            nextSearch = Time.unscaledTime + 2f;
            AdminLink.Search();
        }

        // rebuild the lower part when something changes (phones found, paired, the stage's enemy kinds)
        string state = AdminLink.Paired ? "paired:" + string.Join(",", AdminLink.TargetKinds) : "find:" + FoundNames();
        if (state != builtFor)
        {
            builtFor = state;
            Rebuild();
        }
        if (statusText != null)
            statusText.text = AdminLink.StatusFresh ? AdminLink.LastStatus : "waiting for the phone...";
        if (resultText != null)
            resultText.text = AdminLink.LastResult;
        if (stageLabel != null)
            stageLabel.text = "STAGE " + stageChoice;
    }

    static string FoundNames()
    {
        List<string> names = new List<string>();
        foreach (AdminLink.FoundHost host in AdminLink.Found)
            names.Add(host.name);
        return string.Join(",", names);
    }

    void Rebuild()
    {
        for (int i = body.childCount - 1; i >= 0; i--)
            Destroy(body.GetChild(i).gameObject);
        statusText = null;
        resultText = null;
        stageLabel = null;
        if (AdminLink.Paired)
            BuildRemote();
        else
            BuildFinder();
    }

    // --- not connected yet: pick a phone and type its code ---

    void BuildFinder()
    {
        float y = -40f;
        TMP_Text hint = Text("Phones on this Wi-Fi (both on the same Wi-Fi or hotspot):", 28f, y);
        hint.color = UiTheme.MutedText;
        y -= 70f;
        if (AdminLink.Found.Count == 0)
        {
            Text("searching...", 30f, y);
            y -= 80f;
        }
        foreach (AdminLink.FoundHost host in AdminLink.Found)
        {
            AdminLink.FoundHost choice = host;
            bool chosen = picked != null && picked.address.Equals(host.address);
            Button button = MakeButton(body, host.name, new Vector2(0f, y), new Vector2(900f, 90f),
                chosen ? UiButtonRole.Primary : UiButtonRole.Neutral, 30f);
            button.onClick.AddListener(() =>
            {
                picked = choice;
                builtFor = "";
            });
            y -= 104f;
            if (y < -560f)
                break;
        }

        y -= 20f;
        codeField = Field("code on that phone", new Vector2(-170f, y), new Vector2(560f, 96f), TMP_InputField.ContentType.IntegerNumber);
        codeField.characterLimit = 4;
        Button connect = MakeButton(body, "CONNECT", new Vector2(310f, y), new Vector2(280f, 96f), UiButtonRole.Primary, 34f);
        connect.onClick.AddListener(() =>
        {
            AdminLink.FoundHost target = picked ?? (AdminLink.Found.Count > 0 ? AdminLink.Found[0] : null);
            AdminLink.Pair(target, codeField.text);
        });
        y -= 130f;
        TMP_Text manual = Text("Not in the list? Type its address (it's in the corner of that phone):", 26f, y);
        manual.color = UiTheme.MutedText;
        y -= 70f;
        addressField = Field("192.168.1.23", new Vector2(-170f, y), new Vector2(560f, 96f), TMP_InputField.ContentType.Standard);
        Button add = MakeButton(body, "ADD", new Vector2(310f, y), new Vector2(280f, 96f), UiButtonRole.Secondary, 34f);
        add.onClick.AddListener(() => AdminLink.AddByAddress(addressField.text));
    }

    // --- connected: the status, the tabs and their buttons ---

    private static readonly string[] Tabs = { "STAGE", "SPAWN", "BEAST", "FUN" };
    private int tab;

    void BuildRemote()
    {
        float y = -30f;
        statusText = Text("", 26f, y);
        statusText.textWrappingMode = TextWrappingModes.Normal;
        statusText.rectTransform.sizeDelta = new Vector2(920f, 80f);
        y -= 66f;
        resultText = Text("", 28f, y);
        resultText.color = UiTheme.Gold;
        y -= 66f;

        // the tabs
        for (int i = 0; i < Tabs.Length; i++)
        {
            int index = i;
            Button button = MakeButton(body, Tabs[i], new Vector2(-345f + i * 230f, y), new Vector2(218f, 80f),
                i == tab ? UiButtonRole.Primary : UiButtonRole.Neutral, 30f);
            button.onClick.AddListener(() =>
            {
                tab = index;
                builtFor = "";
            });
        }
        y -= 108f;

        switch (tab)
        {
            case 0: y = BuildStageTab(y); break;
            case 1: y = BuildSpawnTab(y); break;
            case 2: y = BuildBeastTab(y); break;
            default: y = BuildFunTab(y); break;
        }

        Button leave = Danger(MakeButton(body, "DISCONNECT", new Vector2(0f, -1230f), new Vector2(420f, 80f), UiButtonRole.Neutral, 30f));
        leave.onClick.AddListener(() =>
        {
            AdminLink.StopController();
            AdminLink.StartController();
            builtFor = "";
        });
    }

    // the stage: waves, the barrier, speed, winning and losing, which stage is open
    float BuildStageTab(float y)
    {
        y = Row(y, new[] { "READY", "PAUSE", "RESUME" }, new[] { "READY", "PAUSE", "RESUME" }, null);
        y = Row(y, new[] { "SKIP WAVE", "CLEAR ALL", "RESTART" }, new[] { "SKIP", "CLEAR", "RESTART" }, null);
        y = Row(y, new[] { "HEAL BARRIER", "SHIELD 20 S", "POWER BUMPER" }, new[] { "HEAL", "SHIELD", "POWER" }, null);
        y = Row(y, new[] { "SPEED x0.5", "SPEED x1", "SPEED x2" }, new[] { "SPEED", "SPEED", "SPEED" }, new[] { "0.5", "1", "2" });
        y = Row(y, new[] { "WIN STAGE", "LOSE STAGE", "CALL BOSS" }, new[] { "WIN", "LOSE", "BOSS" }, null);

        // open a stage or the map
        y -= 10f;
        Button less = MakeButton(body, "-", new Vector2(-400f, y), new Vector2(90f, 86f), UiButtonRole.Neutral, 40f);
        less.onClick.AddListener(() => stageChoice = Mathf.Max(1, stageChoice - 1));
        stageLabel = Text("STAGE 1", 32f, y);
        stageLabel.rectTransform.anchoredPosition = new Vector2(-270f, y);
        stageLabel.rectTransform.sizeDelta = new Vector2(180f, 60f);
        Button more = MakeButton(body, "+", new Vector2(-140f, y), new Vector2(90f, 86f), UiButtonRole.Neutral, 40f);
        more.onClick.AddListener(() => stageChoice = Mathf.Min(ChapterData.StageCount, stageChoice + 1));
        Button go = MakeButton(body, "OPEN", new Vector2(40f, y), new Vector2(220f, 86f), UiButtonRole.Primary, 30f);
        go.onClick.AddListener(() => AdminLink.Command("STAGE", stageChoice.ToString()));
        Button map = MakeButton(body, "WORLD MAP", new Vector2(300f, y), new Vector2(270f, 86f), UiButtonRole.Secondary, 28f);
        map.onClick.AddListener(() => AdminLink.Command("MAP"));
        return y - 104f;
    }

    // spawn: one button for each enemy kind in the player's stage, tap to send 1 (or 3)
    float BuildSpawnTab(float y)
    {
        TMP_Text spawnTitle = Text("enemies of this stage", 28f, y);
        spawnTitle.color = UiTheme.MutedText;
        spawnTitle.rectTransform.anchoredPosition = new Vector2(-170f, y);
        spawnTitle.rectTransform.sizeDelta = new Vector2(560f, 50f);
        Button many = MakeButton(body, triple ? "x3" : "x1", new Vector2(310f, y), new Vector2(280f, 70f), UiButtonRole.Secondary, 30f);
        many.onClick.AddListener(() =>
        {
            triple = !triple;
            UiTheme.SetLabel(many, triple ? "x3" : "x1");
        });
        y -= 90f;
        string[] kinds = AdminLink.TargetKinds;
        if (kinds.Length == 0)
        {
            Text("(open a stage on that phone to spawn)", 26f, y);
            y -= 70f;
        }
        for (int i = 0; i < kinds.Length; i++)
        {
            int column = i % 3;
            string kind = kinds[i];
            Button spawn = MakeButton(body, kind.ToUpperInvariant(), new Vector2(-310f + column * 310f, y), new Vector2(296f, 84f), UiButtonRole.Neutral, 26f);
            spawn.onClick.AddListener(() => AdminLink.Command("SPAWN", kind + (triple ? "*3" : "")));
            if (column == 2 || i == kinds.Length - 1)
                y -= 96f;
        }
        y -= 10f;
        y = Row(y, new[] { "CHAOS 15 S", "FREEZE ALL", "RUSH ALL" }, new[] { "CHAOS", "FREEZE", "RUSH" }, null);
        return y;
    }

    // the player's Beast, coins, unlocks and the campaign's difficulty
    float BuildBeastTab(float y)
    {
        y = Row(y, new[] { "SWAP BEAST", "USE SKILL", "POWER MOVE" }, new[] { "SWAP", "SKILL", "POWERMOVE" }, null);
        y = Row(y, new[] { "AUTO SHOT", "+500 COINS", "+2000 COINS" }, new[] { "AUTOSHOT", "COINS", "COINS" }, new[] { "", "500", "2000" });
        TMP_Text campaign = Text("difficulty (each has its own campaign, on the map only)", 26f, y);
        campaign.color = UiTheme.MutedText;
        y -= 70f;
        string[] levels = { "EASY", "MEDIUM", "HARD", "HELL" };
        for (int i = 0; i < levels.Length; i++)
        {
            string level = levels[i];
            Button button = MakeButton(body, level, new Vector2(-345f + i * 230f, y), new Vector2(218f, 84f), UiButtonRole.Neutral, 28f);
            button.onClick.AddListener(() => AdminLink.Command("DIFFICULTY", level));
        }
        y -= 110f;
        y = Row(y, new[] { "OPEN HARD + HELL", "LOCK THEM AGAIN", "PLAY THE ENDING" }, new[] { "LOCKS", "LOCKS", "ENDING" }, new[] { "open", "close", "" });
        Button unlock = Danger(MakeButton(body, "UNLOCK EVERY STAGE + BEAST", new Vector2(0f, y), new Vector2(760f, 84f), UiButtonRole.Neutral, 28f));
        unlock.onClick.AddListener(() => AdminLink.Command("UNLOCK"));
        return y - 100f;
    }

    // things for the audience: a message on the screen, confetti, lightning, giant or tiny enemies
    float BuildFunTab(float y)
    {
        sayField = Field("message for the player", new Vector2(-170f, y), new Vector2(560f, 90f), TMP_InputField.ContentType.Standard);
        sayField.characterLimit = 24;
        Button say = MakeButton(body, "SHOW", new Vector2(310f, y), new Vector2(280f, 90f), UiButtonRole.Primary, 32f);
        say.onClick.AddListener(() => AdminLink.Command("SAY", sayField.text));
        y -= 112f;
        y = Row(y, new[] { "CONFETTI", "LIGHTNING", "EARTHQUAKE" }, new[] { "CONFETTI", "LIGHTNING", "QUAKE" }, null);
        y = Row(y, new[] { "GIANT ENEMIES", "TINY ENEMIES", "HELLO CLASS!" }, new[] { "GIANT", "TINY", "SAY" }, new[] { "", "", "Hello class!" });
        return y;
    }

    float Row(float y, string[] labels, string[] commands, string[] arguments)
    {
        for (int i = 0; i < labels.Length; i++)
        {
            string command = commands[i];
            string argument = arguments != null ? arguments[i] : "";
            UiButtonRole role = command == "WIN" ? UiButtonRole.Primary : UiButtonRole.Secondary;
            Button button = MakeButton(body, labels[i], new Vector2(-310f + i * 310f, y), new Vector2(296f, 84f), role, 26f);
            if (command == "LOSE")
                Danger(button);
            button.onClick.AddListener(() => AdminLink.Command(command, argument));
        }
        return y - 96f;
    }

    // --- small builders ---

    // red buttons for things that end or undo something
    static Button Danger(Button button)
    {
        button.GetComponent<Image>().color = UiTheme.Danger;
        return button;
    }

    TMP_Text Text(string text, float size, float y)
    {
        TMP_Text label = LoadingScreen.Ui.Text(body, "Text", text, size, UiTheme.Cream);
        LoadingScreen.Ui.Place(label.rectTransform, new Vector2(0f, y), new Vector2(920f, size * 1.6f));
        label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(0.5f, 1f);
        label.rectTransform.anchoredPosition = new Vector2(0f, y);
        return label;
    }

    static Button MakeButton(RectTransform parent, string label, Vector2 position, Vector2 size, UiButtonRole role, float fontSize)
    {
        GameObject buttonObject = new GameObject("Button", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);
        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        LoadingScreen.Ui.Place(rect, position, size);
        if (parent != null && parent.name == "Body")
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.anchoredPosition = position;
        }
        Button button = buttonObject.GetComponent<Button>();
        UiTheme.StyleButton(button, role, false, fontSize);
        UiTheme.SetLabel(button, label);
        return button;
    }

    TMP_InputField Field(string placeholder, Vector2 position, Vector2 size, TMP_InputField.ContentType type)
    {
        GameObject boxObject = new GameObject("Field", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        boxObject.SetActive(false);
        boxObject.transform.SetParent(body, false);
        RectTransform rect = boxObject.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        Image box = boxObject.GetComponent<Image>();
        box.sprite = HudVisualUtility.RoundedSprite();
        box.type = Image.Type.Sliced;
        box.color = UiTheme.PanelDark;

        RectTransform area = LoadingScreen.Ui.Rect(boxObject.transform, "TextArea", new Vector2(0.5f, 0.5f), Vector2.zero, size - new Vector2(40f, 16f));
        area.gameObject.AddComponent<RectMask2D>();
        TMP_Text text = LoadingScreen.Ui.Text(area, "Text", "", 36f, UiTheme.Cream);
        LoadingScreen.Ui.Stretch(text.rectTransform);
        text.alignment = TextAlignmentOptions.MidlineLeft;
        TMP_Text hint = LoadingScreen.Ui.Text(area, "Placeholder", placeholder, 32f, UiTheme.MutedText);
        LoadingScreen.Ui.Stretch(hint.rectTransform);
        hint.alignment = TextAlignmentOptions.MidlineLeft;

        TMP_InputField field = boxObject.AddComponent<TMP_InputField>();
        field.textViewport = area;
        field.textComponent = text;
        field.placeholder = hint;
        field.contentType = type;
        field.targetGraphic = box;
        boxObject.SetActive(true);
        return field;
    }

    void OnDestroy()
    {
        if (open == this)
            open = null;
    }
}
