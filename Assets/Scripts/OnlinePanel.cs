using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// the ONLINE card from the World Map:
// RANKS      the leaderboard of each difficulty (stars, then best combo)
// WORLD RAID today's boss, its shared health, the top damage dealers, and PLAY RAID
// TEAM       make a team or join one with its 5-letter code, and the team ranking
public class OnlinePanel : MonoBehaviour
{
    private static readonly Vector2 CardSize = new Vector2(1000f, 1700f);
    private static readonly string[] Tabs = { "RANKS", "WORLD RAID", "TEAM" };
    private static OnlinePanel open;

    private Func<BeastId, Sprite> portraits;
    private RectTransform card;
    private RectTransform body;
    private TMP_Text statusText;
    private int tab = 1;
    private GameDifficulty board;
    private TMP_InputField nameField;
    private TMP_InputField codeField;

    public static void Open(Func<BeastId, Sprite> portraits)
    {
        if (open != null)
            return;
        GameObject root = new GameObject("OnlinePanel", typeof(RectTransform));
        Canvas canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 920;
        CanvasScaler scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.matchWidthOrHeight = 0.5f;
        root.AddComponent<GraphicRaycaster>();
        if (EventSystem.current == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        open = root.AddComponent<OnlinePanel>();
        open.portraits = portraits;
        open.board = GameSettings.Difficulty;
        open.Build(root.transform);
        GameAudio.Play(Sfx.Click);
    }

    public static bool IsOpen => open != null;

    void Build(Transform root)
    {
        Image dim = LoadingScreen.Ui.Image(root, "Dim", new Color(0.02f, 0.03f, 0.02f, 0.85f), null);
        LoadingScreen.Ui.Stretch(dim.rectTransform);
        dim.raycastTarget = true;
        card = LoadingScreen.Ui.Rect(root, "Card", new Vector2(0.5f, 0.5f), Vector2.zero, CardSize);
        UiTheme.StylePanel(card.gameObject, UiTheme.Panel, UiTheme.Gold, 5f).raycastTarget = true;
        Canvas.ForceUpdateCanvases();
        RectTransform space = root as RectTransform;
        if (space != null)
        {
            float scale = Mathf.Min(1f, (space.rect.width - 30f) / CardSize.x, (space.rect.height - 30f) / CardSize.y);
            if (scale > 0f)
                card.localScale = new Vector3(scale, scale, 1f);
        }

        float top = CardSize.y * 0.5f;
        TMP_Text heading = LoadingScreen.Ui.Text(card, "Title", "ONLINE", 62f, UiTheme.Gold);
        LoadingScreen.Ui.Place(heading.rectTransform, new Vector2(-150f, top - 70f), new Vector2(600f, 80f));
        heading.alignment = TextAlignmentOptions.Left;
        Button close = MakeButton(card, "CLOSE", new Vector2(CardSize.x * 0.5f - 110f, top - 70f), new Vector2(170f, 84f), UiButtonRole.Neutral, 30f);
        close.GetComponent<Image>().color = UiTheme.Danger;
        close.onClick.AddListener(() => Destroy(gameObject));
        statusText = LoadingScreen.Ui.Text(card, "Status", "", 24f, UiTheme.MutedText);
        LoadingScreen.Ui.Place(statusText.rectTransform, new Vector2(0f, top - 136f), new Vector2(920f, 40f));

        body = LoadingScreen.Ui.Rect(card, "Body", new Vector2(0.5f, 1f), new Vector2(0f, -170f), new Vector2(CardSize.x, CardSize.y - 170f));
        body.pivot = new Vector2(0.5f, 1f);
        body.anchoredPosition = new Vector2(0f, -170f);
        Rebuild();
    }

    void Update()
    {
        if (statusText != null)
            statusText.text = (OnlineService.UsingFirebase ? "ONLINE · " : "") + OnlineService.StatusText;
    }

    void Rebuild()
    {
        for (int i = body.childCount - 1; i >= 0; i--)
            Destroy(body.GetChild(i).gameObject);
        float y = -10f;
        for (int i = 0; i < Tabs.Length; i++)
        {
            int index = i;
            Button button = MakeButton(body, Tabs[i], new Vector2(-310f + i * 310f, y), new Vector2(296f, 84f),
                i == tab ? UiButtonRole.Primary : UiButtonRole.Neutral, 30f);
            button.onClick.AddListener(() =>
            {
                tab = index;
                GameAudio.Play(Sfx.Click);
                Rebuild();
            });
        }
        y -= 110f;
        if (tab == 0) BuildRanks(y);
        else if (tab == 1) BuildRaid(y);
        else BuildTeam(y);
    }

    // --- RANKS ---

    void BuildRanks(float y)
    {
        string[] names = { "EASY", "MEDIUM", "HARD", "HELL" };
        for (int i = 0; i < names.Length; i++)
        {
            GameDifficulty level = (GameDifficulty)i;
            Button pill = MakeButton(body, names[i], new Vector2(-345f + i * 230f, y), new Vector2(218f, 76f), UiButtonRole.Neutral, 28f);
            Color face = Difficulty.ColorOf(level);
            pill.GetComponent<Image>().color = level == board ? face : Color.Lerp(face, UiTheme.Panel, 0.72f);
            pill.onClick.AddListener(() =>
            {
                board = level;
                Rebuild();
            });
        }
        y -= 96f;
        GameProgress progress = GameProgress.Instance;
        string mine = progress != null
            ? "you on " + Difficulty.Name(board) + ": " + progress.StarsFor(board) + " stars, best combo x" + OnlineService.BestCombo(board)
            : "";
        Text(mine, 28f, y, UiTheme.Cream);
        y -= 60f;
        TMP_Text loading = Text("loading...", 28f, y, UiTheme.MutedText);
        float listTop = y;
        GameDifficulty shown = board;
        // send this player's score first, so they're on the board, then show it
        OnlineService.SubmitScores(ok => OnlineService.FetchLeaderboard(shown, entries =>
        {
            if (this == null || board != shown || tab != 0)
                return;
            if (loading != null)
                loading.text = entries.Count == 0 ? "no one yet: be the first!" : string.Empty;
            float rowY = listTop;
            for (int i = 0; i < entries.Count && i < 12; i++)
            {
                OnlineService.Entry entry = entries[i];
                Row(rowY, "#" + (i + 1), entry, entry.stars + " STARS", "x" + entry.combo);
                rowY -= 92f;
            }
        }));
    }

    // one leaderboard line: rank, avatar, name (and team), two numbers
    void Row(float y, string rank, OnlineService.Entry entry, string first, string second)
    {
        bool me = entry.id == OnlineService.PlayerId;
        Image back = LoadingScreen.Ui.Image(body, "Row", me ? new Color(0.45f, 0.32f, 0.08f, 0.9f) : new Color(0f, 0f, 0f, 0.25f), HudVisualUtility.RoundedSprite());
        back.type = Image.Type.Sliced;
        Place(back.rectTransform, new Vector2(0f, y), new Vector2(920f, 82f));
        TMP_Text rankText = LoadingScreen.Ui.Text(back.transform, "Rank", rank, 32f, RankNumber(rank) <= 3 ? UiTheme.Gold : UiTheme.Cream);
        LoadingScreen.Ui.Place(rankText.rectTransform, new Vector2(-400f, 0f), new Vector2(90f, 60f));
        Sprite avatar = Avatar(entry.avatar);
        if (avatar != null)
        {
            Image face = LoadingScreen.Ui.Image(back.transform, "Avatar", Color.white, avatar);
            face.preserveAspect = true;
            LoadingScreen.Ui.Place(face.rectTransform, new Vector2(-320f, 0f), new Vector2(70f, 70f));
        }
        string who = entry.name + (string.IsNullOrEmpty(entry.team) ? "" : "  <size=70%><color=#CDC4A8>" + entry.team + "</color></size>");
        TMP_Text nameText = LoadingScreen.Ui.Text(back.transform, "Name", who, 30f, UiTheme.Cream);
        nameText.richText = true;
        nameText.alignment = TextAlignmentOptions.Left;
        LoadingScreen.Ui.Place(nameText.rectTransform, new Vector2(-40f, 0f), new Vector2(480f, 60f));
        TMP_Text a = LoadingScreen.Ui.Text(back.transform, "First", first, 30f, UiTheme.Gold);
        LoadingScreen.Ui.Place(a.rectTransform, new Vector2(270f, 0f), new Vector2(170f, 60f));
        TMP_Text b = LoadingScreen.Ui.Text(back.transform, "Second", second, 28f, UiTheme.MutedText);
        LoadingScreen.Ui.Place(b.rectTransform, new Vector2(400f, 0f), new Vector2(110f, 60f));
    }

    static int RankNumber(string rank)
    {
        return int.TryParse(rank.TrimStart('#'), out int value) ? value : 99;
    }

    Sprite Avatar(int avatar)
    {
        // -2 = a team (no picture), -1 = the player's lead Beast (shown as Choma)
        if (portraits == null || avatar < -1)
            return null;
        BeastId beast = avatar >= 0 && avatar <= (int)BeastId.Ripple ? (BeastId)avatar : BeastId.Choma;
        return portraits(beast);
    }

    // --- WORLD RAID ---

    void BuildRaid(float y)
    {
        OnlineService.RaidDay today = OnlineService.Today;
        // the boss's arena (its stage's painted picture) as a banner
        Sprite art = LoadingArt.ForStage(today.stage);
        if (art != null)
        {
            Image banner = LoadingScreen.Ui.Image(body, "Banner", Color.white, art);
            banner.preserveAspect = false;
            RectTransform mask = LoadingScreen.Ui.Rect(body, "BannerMask", new Vector2(0.5f, 1f), new Vector2(0f, y - 130f), new Vector2(920f, 260f));
            mask.gameObject.AddComponent<RectMask2D>();
            banner.transform.SetParent(mask, false);
            float aspect = art.rect.width / Mathf.Max(1f, art.rect.height);
            banner.rectTransform.anchorMin = banner.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            banner.rectTransform.sizeDelta = new Vector2(920f, 920f / aspect);
        }
        TMP_Text bossName = Text(today.boss.ToUpperInvariant(), 72f, y - 90f, UiTheme.Gold);
        bossName.outlineWidth = 0.25f;
        ElementType counter = ElementVisuals.GetCounter(today.element);
        TMP_Text weak = Text("weak to <color=#" + ElementVisuals.GetHex(counter) + ">" + ElementVisuals.GetName(counter).ToUpperInvariant() +
            "</color>   ·   new boss in " + OnlineService.TimeLeftToday(), 28f, y - 170f, UiTheme.Cream);
        weak.richText = true;
        y -= 300f;

        // the shared health bar
        Image barBack = LoadingScreen.Ui.Image(body, "BarBack", new Color(0f, 0f, 0f, 0.5f), HudVisualUtility.RoundedSprite());
        barBack.type = Image.Type.Sliced;
        Place(barBack.rectTransform, new Vector2(0f, y), new Vector2(900f, 64f));
        Image fill = LoadingScreen.Ui.Image(barBack.transform, "Fill", new Color(0.86f, 0.25f, 0.25f, 1f), HudVisualUtility.RoundedSprite());
        fill.type = Image.Type.Sliced;
        RectTransform fillRect = fill.rectTransform;
        fillRect.anchorMin = new Vector2(0f, 0f);
        fillRect.anchorMax = new Vector2(1f, 1f);
        fillRect.offsetMin = new Vector2(6f, 6f);
        fillRect.offsetMax = new Vector2(-6f, -6f);
        TMP_Text barText = LoadingScreen.Ui.Text(barBack.transform, "Health", "loading...", 30f, UiTheme.Cream);
        LoadingScreen.Ui.Stretch(barText.rectTransform);
        barText.alignment = TextAlignmentOptions.Center;
        y -= 70f;
        TMP_Text mine = Text("", 28f, y, UiTheme.Cream);
        y -= 66f;

        Button play = MakeButton(body, "PLAY RAID  (" + Mathf.RoundToInt(GameTuning.Get.raidSeconds) + " s)", new Vector2(0f, y - 10f), new Vector2(700f, 120f), UiButtonRole.Primary, 44f);
        play.onClick.AddListener(() =>
        {
            GameAudio.Play(Sfx.Play);
            Destroy(gameObject);
            RaidDirector.Begin();
        });
        y -= 150f;
        Text("TOP DAMAGE TODAY", 30f, y, UiTheme.Gold);
        y -= 66f;
        float listTop = y;

        OnlineService.FetchRaid(state =>
        {
            if (this == null || tab != 1)
                return;
            long max = today.maxHealth;
            long left = Math.Max(0, max - state.total);
            float part = Mathf.Clamp01(left / (float)max);
            fillRect.anchorMax = new Vector2(part, 1f);
            barText.text = left == 0 ? "BEATEN TODAY! (keep raiding for the ranks)" : left + " / " + max + " health left";
            mine.text = "your damage today: " + state.mine +
                (string.IsNullOrEmpty(OnlineService.TeamCode) ? "   ·   join a team in TEAM" : "   ·   team " + OnlineService.TeamName + ": " + state.teamTotal);
            float rowY = listTop;
            for (int i = 0; i < state.players.Count && i < 5; i++)
            {
                Row(rowY, "#" + (i + 1), state.players[i], state.players[i].damage.ToString(), "dmg");
                rowY -= 92f;
            }
            if (state.players.Count == 0)
                Text("no damage yet today: you could be first!", 26f, rowY, UiTheme.MutedText);
        });
    }

    // --- TEAM ---

    void BuildTeam(float y)
    {
        if (string.IsNullOrEmpty(OnlineService.TeamCode))
        {
            Text("Team up! Every point of raid damage also counts for your team.", 28f, y, UiTheme.Cream);
            y -= 90f;
            nameField = Field("team name", new Vector2(-170f, y), new Vector2(560f, 96f));
            nameField.characterLimit = 14;
            Button create = MakeButton(body, "CREATE TEAM", new Vector2(310f, y), new Vector2(280f, 96f), UiButtonRole.Primary, 30f);
            TMP_Text answer = Text("", 26f, y - 180f, UiTheme.Gold);
            create.onClick.AddListener(() => OnlineService.CreateTeam(nameField.text, code =>
            {
                if (this == null) return;
                if (code == null) answer.text = "couldn't make the team (offline?)";
                else Rebuild();
            }));
            y -= 116f;
            codeField = Field("5-letter code", new Vector2(-170f, y), new Vector2(560f, 96f));
            codeField.characterLimit = 5;
            Button join = MakeButton(body, "JOIN", new Vector2(310f, y), new Vector2(280f, 96f), UiButtonRole.Secondary, 34f);
            join.onClick.AddListener(() => OnlineService.JoinTeam(codeField.text, ok =>
            {
                if (this == null) return;
                if (!ok) answer.text = "no team with that code";
                else Rebuild();
            }));
            y -= 130f;
        }
        else
        {
            TMP_Text team = Text(OnlineService.TeamName, 64f, y - 10f, UiTheme.Gold);
            team.outlineWidth = 0.2f;
            y -= 90f;
            Text("code  " + OnlineService.TeamCode + "   (tell your friends)", 34f, y, UiTheme.Cream);
            y -= 80f;
            Button leave = MakeButton(body, "LEAVE TEAM", new Vector2(0f, y), new Vector2(360f, 84f), UiButtonRole.Neutral, 28f);
            leave.GetComponent<Image>().color = UiTheme.Danger;
            leave.onClick.AddListener(() =>
            {
                OnlineService.LeaveTeam();
                Rebuild();
            });
            y -= 110f;
        }

        Text("TEAMS TODAY (World Raid damage)", 30f, y, UiTheme.Gold);
        y -= 70f;
        float listTop = y;
        OnlineService.FetchRaid(state =>
        {
            if (this == null || tab != 2)
                return;
            float rowY = listTop;
            for (int i = 0; i < state.teams.Count && i < 8; i++)
            {
                OnlineService.Entry entry = state.teams[i];
                entry.avatar = -2;
                Row(rowY, "#" + (i + 1), entry, entry.damage.ToString(), entry.id);
                rowY -= 92f;
            }
            if (state.teams.Count == 0)
                Text("no team has raided today yet", 26f, rowY, UiTheme.MutedText);
        });
    }

    // --- small builders ---

    TMP_Text Text(string text, float size, float y, Color color)
    {
        TMP_Text label = LoadingScreen.Ui.Text(body, "Text", text, size, color);
        Place(label.rectTransform, new Vector2(0f, y), new Vector2(920f, size * 1.5f));
        label.alignment = TextAlignmentOptions.Center;
        return label;
    }

    static void Place(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
    }

    Button MakeButton(RectTransform parent, string label, Vector2 position, Vector2 size, UiButtonRole role, float fontSize)
    {
        GameObject buttonObject = new GameObject("Button", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);
        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        if (parent == body)
            Place(rect, position, size);
        else
            LoadingScreen.Ui.Place(rect, position, size);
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
        Place(boxObject.GetComponent<RectTransform>(), position, size);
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
