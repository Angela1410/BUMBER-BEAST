using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// the ONLINE card from the World Map:
// RANKS      every player on the leaderboard of each difficulty (stars, then best combo), in a list you can scroll
// WORLD RAID today's boss, its shared health, everyone's damage today, and PLAY RAID
// TEAM       make a team or join one with its 5-letter code, who is in it, and the team ranking.
//            without Firebase it also helps phones and PCs on the same Wi-Fi find each other
public class OnlinePanel : MonoBehaviour
{
    private static readonly Vector2 CardSize = new Vector2(1000f, 1760f);
    private const float BodyTop = 200f;
    private const float RowStep = 92f;
    private static readonly string[] Tabs = { "RANKS", "WORLD RAID", "TEAM" };
    private static OnlinePanel open;

    private Func<BeastId, Sprite> portraits;
    private RectTransform card;
    private RectTransform body;
    private TMP_Text statusText;
    private Image statusDot;
    private int tab = 1;
    private GameDifficulty board;
    private TMP_InputField nameField;
    private TMP_InputField codeField;
    private TMP_InputField addressField;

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

        // the connection line sits in its own strip under the title, above the tabs
        Image strip = LoadingScreen.Ui.Image(card, "StatusStrip", new Color(0f, 0f, 0f, 0.3f), HudVisualUtility.RoundedSprite());
        strip.type = Image.Type.Sliced;
        LoadingScreen.Ui.Place(strip.rectTransform, new Vector2(0f, top - 148f), new Vector2(920f, 50f));
        statusDot = LoadingScreen.Ui.Image(strip.transform, "Dot", UiTheme.MutedText, HudVisualUtility.CircleSprite());
        LoadingScreen.Ui.Place(statusDot.rectTransform, new Vector2(-430f, 0f), new Vector2(22f, 22f));
        statusText = LoadingScreen.Ui.Text(strip.transform, "Status", "", 24f, UiTheme.Cream);
        statusText.alignment = TextAlignmentOptions.Left;
        statusText.enableAutoSizing = true;
        statusText.fontSizeMin = 16f;
        statusText.fontSizeMax = 24f;
        LoadingScreen.Ui.Place(statusText.rectTransform, new Vector2(20f, 0f), new Vector2(860f, 44f));

        body = LoadingScreen.Ui.Rect(card, "Body", new Vector2(0.5f, 1f), Vector2.zero, new Vector2(CardSize.x, CardSize.y - BodyTop));
        body.pivot = new Vector2(0.5f, 1f);
        body.anchoredPosition = new Vector2(0f, -BodyTop);
        Rebuild();
    }

    void Update()
    {
        if (statusText == null)
            return;
        statusText.text = OnlineService.StatusText;
        // green: playing with others, gold: alone for now, grey: test mode or offline
        bool firebase = OnlineService.UsingFirebase;
        statusDot.color = OnlineService.Together ? (Color)UiTheme.Green
            : firebase || LanLink.State != LanLink.Role.Off ? (Color)UiTheme.Gold : (Color)UiTheme.MutedText;
    }

    void Rebuild()
    {
        for (int i = body.childCount - 1; i >= 0; i--)
            Destroy(body.GetChild(i).gameObject);
        for (int i = 0; i < Tabs.Length; i++)
        {
            int index = i;
            Button button = MakeButton(body, Tabs[i], new Vector2(-310f + i * 310f, -46f), new Vector2(296f, 84f),
                i == tab ? UiButtonRole.Primary : UiButtonRole.Neutral, 30f);
            button.onClick.AddListener(() =>
            {
                tab = index;
                GameAudio.Play(Sfx.Click);
                Rebuild();
            });
        }
        float y = -150f;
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
        y -= 88f;
        GameProgress progress = GameProgress.Instance;
        TMP_Text mine = Text(progress != null ? "you: " + Stars(progress.StarsFor(board), board) + "  ·  best combo x" + OnlineService.BestCombo(board) : "",
            28f, y, UiTheme.Cream);
        y -= 50f;
        RectTransform list = List(y, out ScrollRect scroll);
        TMP_Text loading = ListText(list, "loading...");
        GameDifficulty shown = board;
        // send this player's score first, so they're on the board, then show everyone
        OnlineService.SubmitScores(ok => OnlineService.FetchLeaderboard(shown, entries =>
        {
            if (this == null || list == null || board != shown || tab != 0)
                return;
            loading.text = entries.Count == 0 ? "no one yet: be the first!" : string.Empty;
            int myRank = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                OnlineService.Entry entry = entries[i];
                if (entry.id == OnlineService.PlayerId)
                    myRank = i + 1;
                Row(list, i, "#" + (i + 1), entry, Stars(entry.stars, shown), "x" + entry.combo);
            }
            Grow(list, entries.Count);
            if (progress != null && mine != null)
                mine.text = (myRank > 0 ? "you are #" + myRank + " of " + entries.Count + "  ·  " : "") +
                    Stars(progress.StarsFor(shown), shown) + "  ·  best combo x" + OnlineService.BestCombo(shown);
            ScrollTo(scroll, list, myRank - 1);
        }));
    }

    // "45 STARS" in the color of that difficulty's stars
    static string Stars(int count, GameDifficulty difficulty)
    {
        return "<color=#" + Difficulty.StarHex(difficulty) + ">" + count + " STARS</color>";
    }

    // --- WORLD RAID ---

    void BuildRaid(float y)
    {
        OnlineService.RaidDay today = OnlineService.Today;
        // the boss's arena (its stage's painted picture) as a banner, with the boss's face on it
        RectTransform mask = Rect(body, "BannerMask", new Vector2(0f, y - 100f), new Vector2(920f, 250f));
        mask.gameObject.AddComponent<RectMask2D>();
        Sprite art = LoadingArt.ForStage(today.stage);
        if (art != null)
        {
            Image banner = LoadingScreen.Ui.Image(mask, "Banner", new Color(0.62f, 0.62f, 0.66f, 1f), art);
            banner.rectTransform.anchorMin = banner.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            float aspect = art.rect.width / Mathf.Max(1f, art.rect.height);
            banner.rectTransform.sizeDelta = new Vector2(920f, 920f / aspect);
        }
        Sprite face = PlaceholderArt.BossPortrait(today.boss);
        if (face != null)
        {
            Image ring = LoadingScreen.Ui.Image(mask, "BossRing", UiTheme.Ink, HudVisualUtility.CircleSprite());
            LoadingScreen.Ui.Place(ring.rectTransform, new Vector2(-325f, 0f), new Vector2(220f, 220f));
            Image portrait = LoadingScreen.Ui.Image(ring.transform, "Boss", Color.white, face);
            LoadingScreen.Ui.Fill(portrait.rectTransform, 0.04f);
        }
        float textX = face != null ? 110f : 0f;
        TMP_Text bossName = LoadingScreen.Ui.Text(mask, "BossName", today.boss.ToUpperInvariant(), 72f, UiTheme.Gold);
        LoadingScreen.Ui.Place(bossName.rectTransform, new Vector2(textX, 32f), new Vector2(660f, 90f));
        bossName.outlineWidth = 0.25f;
        ElementType counter = ElementVisuals.GetCounter(today.element);
        TMP_Text weak = LoadingScreen.Ui.Text(mask, "Weak", "weak to <color=#" + ElementVisuals.GetHex(counter) + ">" +
            ElementVisuals.GetName(counter).ToUpperInvariant() + "</color>   ·   new boss in " + OnlineService.TimeLeftToday(), 28f, UiTheme.Cream);
        LoadingScreen.Ui.Place(weak.rectTransform, new Vector2(textX, -44f), new Vector2(660f, 44f));
        weak.enableAutoSizing = true;
        weak.fontSizeMin = 18f;
        weak.fontSizeMax = 28f;
        y -= 270f;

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
        y -= 64f;
        TMP_Text mine = Text("", 26f, y, UiTheme.Cream);
        y -= 84f;

        Button play = MakeButton(body, "PLAY RAID  (" + Mathf.RoundToInt(GameTuning.Get.raidSeconds) + " s)", new Vector2(-230f, y), new Vector2(440f, 116f), UiButtonRole.Primary, 36f);
        play.onClick.AddListener(() =>
        {
            GameAudio.Play(Sfx.Play);
            Destroy(gameObject);
            RaidDirector.Begin();
        });
        // v1.9: the same raid live with up to 3 friends (PartyPanel)
        Button together = MakeButton(body, "PLAY TOGETHER", new Vector2(230f, y), new Vector2(440f, 116f), UiButtonRole.Secondary, 36f);
        together.onClick.AddListener(() =>
        {
            GameAudio.Play(Sfx.Click);
            PartyPanel.Open();
        });
        y -= 100f;
        Text("EVERYONE'S DAMAGE TODAY", 30f, y, UiTheme.Gold);
        y -= 36f;
        RectTransform list = List(y, out ScrollRect scroll);
        TMP_Text loading = ListText(list, "loading...");

        OnlineService.FetchRaid(state =>
        {
            if (this == null || list == null || tab != 1)
                return;
            long max = today.maxHealth;
            long left = Math.Max(0, max - state.total);
            float part = Mathf.Clamp01(left / (float)max);
            fillRect.anchorMax = new Vector2(part, 1f);
            barText.text = left == 0 ? "BEATEN TODAY! (keep raiding for the ranks)" : left + " / " + max + " health left";
            mine.text = "your damage today: " + state.mine +
                (string.IsNullOrEmpty(OnlineService.TeamCode) ? "   ·   join a team in TEAM" : "   ·   team " + OnlineService.TeamName + ": " + state.teamTotal);
            int myRank = 0;
            for (int i = 0; i < state.players.Count; i++)
            {
                if (state.players[i].id == OnlineService.PlayerId)
                    myRank = i + 1;
                Row(list, i, "#" + (i + 1), state.players[i], state.players[i].damage.ToString(), "dmg");
            }
            Grow(list, state.players.Count);
            loading.text = state.players.Count == 0 ? "no damage yet today: you could be first!" : string.Empty;
            ScrollTo(scroll, list, myRank - 1);
        });
    }

    // --- TEAM ---

    void BuildTeam(float y)
    {
        if (string.IsNullOrEmpty(OnlineService.TeamCode))
        {
            Text("Team up! Every point of raid damage also counts for your team.", 27f, y, UiTheme.Cream);
            y -= 86f;
            nameField = Field("team name", new Vector2(-170f, y), new Vector2(560f, 96f));
            nameField.characterLimit = 14;
            Button create = MakeButton(body, "CREATE TEAM", new Vector2(310f, y), new Vector2(280f, 96f), UiButtonRole.Primary, 30f);
            TMP_Text answer = Text("", 26f, y - 172f, UiTheme.Gold);
            create.onClick.AddListener(() => OnlineService.CreateTeam(nameField.text, code =>
            {
                if (this == null) return;
                if (code == null) answer.text = "couldn't make the team (offline?)";
                else Rebuild();
            }));
            y -= 112f;
            codeField = Field("5-letter code", new Vector2(-170f, y), new Vector2(560f, 96f));
            codeField.characterLimit = 5;
            Button join = MakeButton(body, "JOIN", new Vector2(310f, y), new Vector2(280f, 96f), UiButtonRole.Secondary, 34f);
            join.onClick.AddListener(() => OnlineService.JoinTeam(codeField.text, ok =>
            {
                if (this == null) return;
                if (!ok) answer.text = OnlineService.Together ? "no team with that code" : "no team with that code here: is the other game on the same Wi-Fi?";
                else Rebuild();
            }));
            y -= 116f;
        }
        else
        {
            TMP_Text team = Text(OnlineService.TeamName, 60f, y - 6f, UiTheme.Gold);
            team.outlineWidth = 0.2f;
            y -= 78f;
            Text("code  " + OnlineService.TeamCode + "   (tell your friends)", 32f, y, UiTheme.Cream);
            y -= 52f;
            TMP_Text members = Text("members: loading...", 25f, y, UiTheme.MutedText);
            members.textWrappingMode = TextWrappingModes.Normal;
            members.enableAutoSizing = true;
            members.fontSizeMin = 18f;
            members.fontSizeMax = 25f;
            members.rectTransform.sizeDelta = new Vector2(900f, 64f);
            OnlineService.FetchTeamMembers(OnlineService.TeamCode, names =>
            {
                if (members != null)
                    members.text = names.Count > 0 ? "members: " + string.Join(",  ", names) : "members: just you so far";
            });
            y -= 74f;
            Button leave = MakeButton(body, "LEAVE TEAM", new Vector2(0f, y), new Vector2(360f, 80f), UiButtonRole.Neutral, 28f);
            leave.GetComponent<Image>().color = UiTheme.Danger;
            leave.onClick.AddListener(() =>
            {
                OnlineService.LeaveTeam();
                Rebuild();
            });
            y -= 84f;
        }

        // without Firebase: help a phone find the PC's game (same Wi-Fi or hotspot)
        if (!OnlineService.UsingFirebase && LanLink.State != LanLink.Role.Off)
        {
            Image box = LoadingScreen.Ui.Image(body, "WifiBox", new Color(0f, 0f, 0f, 0.28f), HudVisualUtility.RoundedSprite());
            box.type = Image.Type.Sliced;
            Place(box.rectTransform, new Vector2(0f, y - 78f), new Vector2(920f, 176f));
            TMP_Text help = LoadingScreen.Ui.Text(box.transform, "Help", "PLAY TOGETHER ON ONE WI-FI  ·  this device: " + LanLink.MyAddress, 24f, UiTheme.Gold);
            LoadingScreen.Ui.Place(help.rectTransform, new Vector2(0f, 62f), new Vector2(880f, 40f));
            help.enableAutoSizing = true;
            help.fontSizeMin = 16f;
            help.fontSizeMax = 24f;
            addressField = Field("other game's address", new Vector2(-190f, y - 116f), new Vector2(500f, 84f));
            addressField.characterLimit = 15;
            addressField.contentType = TMP_InputField.ContentType.Standard;
            Button connect = MakeButton(body, "CONNECT", new Vector2(165f, y - 116f), new Vector2(190f, 84f), UiButtonRole.Secondary, 28f);
            Button search = MakeButton(body, "SEARCH", new Vector2(365f, y - 116f), new Vector2(170f, 84f), UiButtonRole.Neutral, 28f);
            TMP_Text result = LoadingScreen.Ui.Text(box.transform, "Result", "", 22f, UiTheme.MutedText);
            result.enableAutoSizing = true;
            result.fontSizeMin = 15f;
            result.fontSizeMax = 22f;
            LoadingScreen.Ui.Place(result.rectTransform, new Vector2(0f, 24f), new Vector2(880f, 34f));
            // on a PC the Windows firewall must let the game in, on Public networks too (home Wi-Fi often is one)
            result.text = LanLink.IsComputer
                ? "Windows firewall: allow BUMPER BEASTS on Private AND Public networks"
                : "the address is shown at the top of the other game's TEAM tab";
            connect.onClick.AddListener(() =>
            {
                result.text = "connecting...";
                LanLink.ConnectTo(addressField.text, ok =>
                {
                    if (this == null || result == null) return;
                    result.text = ok ? "connected!" : "couldn't reach " + addressField.text + " (same Wi-Fi? game open?)";
                });
            });
            search.onClick.AddListener(() =>
            {
                LanLink.SearchAgain();
                result.text = "looking for games on this Wi-Fi...";
                GameAudio.Play(Sfx.Click);
            });
            y -= 196f;
        }

        Text("TEAMS TODAY (World Raid damage)", 30f, y, UiTheme.Gold);
        y -= 36f;
        RectTransform list = List(y, out ScrollRect scroll);
        TMP_Text loading = ListText(list, "loading...");
        OnlineService.FetchRaid(state =>
        {
            if (this == null || list == null || tab != 2)
                return;
            for (int i = 0; i < state.teams.Count; i++)
            {
                OnlineService.Entry entry = state.teams[i];
                entry.avatar = -2;
                entry.pic = 0;
                Row(list, i, "#" + (i + 1), entry, entry.damage.ToString(), entry.id);
            }
            Grow(list, state.teams.Count);
            loading.text = state.teams.Count == 0 ? "no team has raided today yet" : string.Empty;
        });
    }

    // --- the scrolling list ---

    // a list from y down to the bottom of the card. rows go into the returned content
    RectTransform List(float y, out ScrollRect scroll)
    {
        float bottom = -(CardSize.y - BodyTop) + 36f;
        float height = Mathf.Max(200f, y - bottom);
        RectTransform viewport = Rect(body, "List", new Vector2(0f, y - height * 0.5f), new Vector2(940f, height));
        viewport.gameObject.AddComponent<RectMask2D>();
        // an invisible back so a drag anywhere in the list scrolls it
        Image back = viewport.gameObject.AddComponent<Image>();
        back.color = new Color(0f, 0f, 0f, 0.001f);
        back.raycastTarget = true;
        RectTransform content = LoadingScreen.Ui.Rect(viewport, "Content", new Vector2(0.5f, 1f), Vector2.zero, new Vector2(940f, height));
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;
        scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.content = content;
        scroll.viewport = viewport;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Elastic;
        scroll.scrollSensitivity = 40f;
        scroll.inertia = true;
        return content;
    }

    TMP_Text ListText(RectTransform list, string text)
    {
        TMP_Text label = LoadingScreen.Ui.Text(list, "Note", text, 26f, UiTheme.MutedText);
        Place(label.rectTransform, new Vector2(0f, -40f), new Vector2(900f, 40f));
        return label;
    }

    // the list gets as tall as its rows
    static void Grow(RectTransform list, int rows)
    {
        list.sizeDelta = new Vector2(list.sizeDelta.x, Mathf.Max(list.sizeDelta.y, rows * RowStep + 20f));
    }

    // shows row "index" (the player) in the middle when it's further down
    static void ScrollTo(ScrollRect scroll, RectTransform list, int index)
    {
        if (scroll == null || index < 0)
            return;
        float viewHeight = scroll.viewport.rect.height;
        float rowY = index * RowStep + RowStep * 0.5f;
        if (rowY < viewHeight * 0.8f)
            return;
        float most = Mathf.Max(0f, list.sizeDelta.y - viewHeight);
        list.anchoredPosition = new Vector2(0f, Mathf.Clamp(rowY - viewHeight * 0.5f, 0f, most));
    }

    // one line: rank, picture, name (and team), two numbers
    void Row(RectTransform list, int index, string rank, OnlineService.Entry entry, string first, string second)
    {
        bool me = entry.id == OnlineService.PlayerId;
        Image back = LoadingScreen.Ui.Image(list, "Row", me ? new Color(0.45f, 0.32f, 0.08f, 0.9f) : new Color(0f, 0f, 0f, 0.25f), HudVisualUtility.RoundedSprite());
        back.type = Image.Type.Sliced;
        Place(back.rectTransform, new Vector2(0f, -RowStep * 0.5f - index * RowStep), new Vector2(920f, 82f));
        TMP_Text rankText = LoadingScreen.Ui.Text(back.transform, "Rank", rank, 32f, index < 3 ? UiTheme.Gold : UiTheme.Cream);
        LoadingScreen.Ui.Place(rankText.rectTransform, new Vector2(-400f, 0f), new Vector2(90f, 60f));
        Sprite avatar = Avatar(entry.avatar);
        Image face = null;
        if (avatar != null || entry.pic != 0)
        {
            face = LoadingScreen.Ui.Image(back.transform, "Avatar", Color.white, avatar != null ? avatar : HudVisualUtility.CircleSprite());
            face.preserveAspect = true;
            if (avatar == null)
                face.color = new Color(1f, 1f, 1f, 0.15f);
            LoadingScreen.Ui.Place(face.rectTransform, new Vector2(-320f, 0f), new Vector2(70f, 70f));
        }
        // the player's own photo comes in when it's loaded
        if (entry.pic != 0 && face != null)
        {
            Image target = face;
            OnlineService.FetchPicture(entry.id, entry.pic, photo =>
            {
                if (target == null || photo == null)
                    return;
                target.sprite = photo;
                target.color = Color.white;
            });
        }
        string who = entry.name + (string.IsNullOrEmpty(entry.team) ? "" : "  <size=70%><color=#CDC4A8>" + entry.team + "</color></size>");
        TMP_Text nameText = LoadingScreen.Ui.Text(back.transform, "Name", who, 30f, UiTheme.Cream);
        nameText.richText = true;
        nameText.alignment = TextAlignmentOptions.Left;
        nameText.overflowMode = TextOverflowModes.Ellipsis;
        LoadingScreen.Ui.Place(nameText.rectTransform, new Vector2(-40f, 0f), new Vector2(480f, 60f));
        TMP_Text a = LoadingScreen.Ui.Text(back.transform, "First", first, 30f, UiTheme.Gold);
        a.richText = true;
        LoadingScreen.Ui.Place(a.rectTransform, new Vector2(262f, 0f), new Vector2(190f, 60f));
        TMP_Text b = LoadingScreen.Ui.Text(back.transform, "Second", second, 28f, UiTheme.MutedText);
        LoadingScreen.Ui.Place(b.rectTransform, new Vector2(400f, 0f), new Vector2(110f, 60f));
    }

    Sprite Avatar(int avatar)
    {
        // -2 = a team (no picture), -3 = a photo (fetched later), -1 = the player's lead Beast (shown as Choma)
        if (portraits == null || avatar < -1)
            return null;
        BeastId beast = avatar >= 0 && avatar <= (int)BeastId.Ripple ? (BeastId)avatar : BeastId.Choma;
        return portraits(beast);
    }

    // --- small builders ---

    TMP_Text Text(string text, float size, float y, Color color)
    {
        TMP_Text label = LoadingScreen.Ui.Text(body, "Text", text, size, color);
        Place(label.rectTransform, new Vector2(0f, y), new Vector2(920f, size * 1.5f));
        label.alignment = TextAlignmentOptions.Center;
        label.enableAutoSizing = true;
        label.fontSizeMin = Mathf.Min(size, 18f);
        label.fontSizeMax = size;
        return label;
    }

    static RectTransform Rect(RectTransform parent, string name, Vector2 position, Vector2 size)
    {
        RectTransform rect = LoadingScreen.Ui.Rect(parent, name, new Vector2(0.5f, 1f), position, size);
        return rect;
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
