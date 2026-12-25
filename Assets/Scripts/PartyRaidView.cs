using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// v1.9 the party raid on the stage (RaidDirector adds it): your friends' Beasts stand on the launch
// line next to yours with their names, you see their aim lines while they pull, and their shots fly
// across your field (their real paths, sent a few times a second and played back smoothly).
// it also sends your own aim and flight, shows the 3-2-1 and the party board
public class PartyRaidView : MonoBehaviour
{
    const float SampleGap = 1f / 15f;
    const float PlaybackDelay = 0.3f;
    const float SendGap = 0.18f;

    sealed class Sample
    {
        public float t;
        public Vector2 position;
    }

    sealed class Ghost
    {
        public string id = "", name = "";
        public BeastId beast;
        public Color color;
        public Transform root;
        public SpriteRenderer body, ring;
        public TextMeshPro tag;
        public SpriteRenderer[] dots;
        public TrailRenderer trail;
        public Vector3 slot;
        public long flight;
        public bool flying;
        public float clock;
        public readonly List<Sample> samples = new List<Sample>();
        public float lastT = -1f;
        public long lastDamage = -1;
        public long pendingDamage;
        public float nextPopup;
        public float bodyScale;
        public Sprite idle, ball;
        // v1.9b their own launcher on the line (it stays put while their Beast flies)
        public Transform launcherRoot;
    }

    private LaunchController launcher;
    private BeastController beast;
    private SpriteRenderer mySprite;
    private Vector3 pad;
    private float beastHeight = 1f;
    private readonly Dictionary<string, Ghost> ghosts = new Dictionary<string, Ghost>();
    private Material trailMaterial;

    // what we send
    private string sentState = "";
    private Vector2 sentAim;
    private float sentPower = -1f;
    private long sentDamage = -1;
    private float nextSend;
    private long flightId;
    private float flightStart;
    private float nextSample;
    private readonly List<Sample> mine = new List<Sample>();
    private bool flightDirty;

    // the screen
    private TMP_Text countdown, prompt, board;
    private float countdownPop = -1f;
    private int lastShownNumber = -1;

    void Start()
    {
        launcher = Object.FindAnyObjectByType<LaunchController>();
        beast = BeastController.Active;
        if (launcher != null)
        {
            mySprite = launcher.GetComponent<SpriteRenderer>();
            if (mySprite == null)
                mySprite = launcher.GetComponentInChildren<SpriteRenderer>();
            pad = launcher.transform.position;
            TrailRenderer myTrail = launcher.GetComponentInChildren<TrailRenderer>(true);
            if (myTrail != null)
                trailMaterial = myTrail.sharedMaterial;
        }
        if (mySprite != null)
            beastHeight = Mathf.Max(0.4f, mySprite.bounds.size.y);
        LaunchController.Launched += OnLaunched;
        PartyRaid.Republished += SendEverything;
        BuildScreen();
        // our stage is open
        Party.WriteState(new Dictionary<string, object> { { "k", "wait" } });
        sentState = "wait";
    }

    void OnDestroy()
    {
        LaunchController.Launched -= OnLaunched;
        PartyRaid.Republished -= SendEverything;
    }

    void OnLaunched(LaunchController who)
    {
        flightId++;
        flightStart = Time.time;
        nextSample = 0f;
        mine.Clear();
        flightDirty = true;
    }

    void Update()
    {
        SendMine();
        UpdateGhosts();
        UpdateScreen();
    }

    // --- what we send ---

    string MyState()
    {
        if (!PartyRaid.Active)
            return "out";
        if (!PartyRaid.Started)
            return "wait";
        if (PartyRaid.HoldingAim)
            return "lock";
        if (beast == null || beast.State == BeastState.AtPad)
            return "pad";
        return "fly";
    }

    void SendMine()
    {
        if (!PartyRaid.Active)
            return;
        // a locked shot that got cancelled (swap, recall): not locked any more
        if (PartyRaid.HoldingAim && launcher != null && !launcher.PartyAiming)
            PartyRaid.Unlock();

        string state = MyState();
        Dictionary<string, object> values = new Dictionary<string, object>();
        if (state != sentState)
        {
            values["k"] = state;
            sentState = state;
        }

        // the flight path, 15 points a second
        if (state == "fly" && beast != null)
        {
            float t = Time.time - flightStart;
            if (t >= nextSample)
            {
                nextSample = t + SampleGap;
                mine.Add(new Sample { t = t, position = beast.transform.position });
                if (mine.Count > 8)
                    mine.RemoveAt(0);
                flightDirty = true;
            }
        }

        if (Time.unscaledTime < nextSend && values.Count == 0)
            return;

        if (launcher != null && launcher.PartyAiming && state != "fly")
        {
            Vector2 aim = launcher.PartyAimDirection;
            float power = launcher.PartyAimPower;
            if (Vector2.Distance(aim, sentAim) > 0.02f || Mathf.Abs(power - sentPower) > 0.02f)
            {
                values["ax"] = Round(aim.x);
                values["ay"] = Round(aim.y);
                values["p"] = Round(power);
                sentAim = aim;
                sentPower = power;
            }
        }
        else if (sentPower != 0f)
        {
            values["p"] = 0;
            sentPower = 0f;
        }

        long damage = Party.MyDamage;
        if (damage != sentDamage)
        {
            values["d"] = damage;
            sentDamage = damage;
        }

        if (flightDirty && mine.Count > 0)
        {
            values["fl"] = flightId;
            values["f"] = Pack(mine);
            flightDirty = false;
        }

        if (values.Count > 0)
        {
            Party.WriteState(values);
            nextSend = Time.unscaledTime + SendGap;
        }
    }

    // the line came back after a drop: everything again
    void SendEverything()
    {
        sentState = "";
        sentPower = -1f;
        sentDamage = -1;
        flightDirty = mine.Count > 0;
        nextSend = 0f;
    }

    static double Round(float value)
    {
        return System.Math.Round(value, 3);
    }

    // "t,x,y|t,x,y|..." (the last few points, so a lost message leaves no gap)
    static string Pack(List<Sample> samples)
    {
        StringBuilder text = new StringBuilder();
        foreach (Sample sample in samples)
        {
            if (text.Length > 0)
                text.Append('|');
            text.Append(sample.t.ToString("0.00", CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.position.x.ToString("0.00", CultureInfo.InvariantCulture)).Append(',')
                .Append(sample.position.y.ToString("0.00", CultureInfo.InvariantCulture));
        }
        return text.ToString();
    }

    static void Unpack(string text, Ghost ghost)
    {
        if (string.IsNullOrEmpty(text))
            return;
        foreach (string part in text.Split('|'))
        {
            string[] numbers = part.Split(',');
            if (numbers.Length != 3)
                continue;
            if (!float.TryParse(numbers[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float t) ||
                !float.TryParse(numbers[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) ||
                !float.TryParse(numbers[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float y))
                continue;
            if (t <= ghost.lastT)
                continue;
            ghost.samples.Add(new Sample { t = t, position = new Vector2(x, y) });
            ghost.lastT = t;
        }
    }

    // --- friends ---

    void UpdateGhosts()
    {
        List<Party.Member> members = Party.Members();
        HashSet<string> here = new HashSet<string>();
        int slotIndex = 0;
        foreach (Party.Member member in members)
        {
            if (member.isMe)
                continue;
            here.Add(member.id);
            if (!ghosts.TryGetValue(member.id, out Ghost ghost))
            {
                ghost = MakeGhost(member);
                ghosts[member.id] = ghost;
            }
            ghost.slot = Slot(slotIndex++);
            Animate(ghost, member);
        }
        // friends who left: their Beast fades away
        List<string> gone = null;
        foreach (KeyValuePair<string, Ghost> pair in ghosts)
        {
            if (here.Contains(pair.Key))
                continue;
            if (gone == null)
                gone = new List<string>();
            gone.Add(pair.Key);
        }
        if (gone != null)
        {
            foreach (string id in gone)
            {
                if (ghosts[id].root != null)
                    Destroy(ghosts[id].root.gameObject);
                if (ghosts[id].launcherRoot != null)
                    Destroy(ghosts[id].launcherRoot.gameObject);
                ghosts.Remove(id);
            }
        }
    }

    // the launch line: left, right, then further out, inside the camera
    Vector3 Slot(int index)
    {
        Camera cam = Camera.main;
        float halfWidth = cam != null && cam.orthographic ? cam.orthographicSize * cam.aspect : 4f;
        float center = cam != null ? cam.transform.position.x : 0f;
        float step = Mathf.Clamp(halfWidth * 0.36f, 1.05f, 1.8f);
        float left = center - halfWidth + 0.55f, right = center + halfWidth - 0.55f;
        float[] offsets = { -step, step, -2f * step, 2f * step };
        float x = pad.x + offsets[Mathf.Clamp(index, 0, offsets.Length - 1)];
        float y = pad.y - 0.12f;
        if (x < left || x > right)
        {
            // no room further out: one step back from the line instead
            x = Mathf.Clamp(pad.x + (index % 2 == 0 ? -step * 0.55f : step * 0.55f), left, right);
            y -= beastHeight * 0.75f;
        }
        return new Vector3(x, y, pad.z + 0.05f);
    }

    Ghost MakeGhost(Party.Member member)
    {
        Ghost ghost = new Ghost { id = member.id, name = member.name, beast = member.beast, color = Party.Colors[member.color] };
        GameObject root = new GameObject("PartyFriend_" + member.name);
        root.transform.SetParent(transform, false);
        ghost.root = root.transform;
        ghost.idle = PlaceholderArt.BeastIdle(member.beast);
        ghost.ball = PlaceholderArt.BeastBall(member.beast);
        if (ghost.ball == null)
            ghost.ball = ghost.idle;
        int layer = mySprite != null ? mySprite.sortingLayerID : 0;
        int order = mySprite != null ? mySprite.sortingOrder - 1 : 10;

        ghost.ring = NewSprite(ghost.root, "Ring", HudVisualUtility.RingSprite(), layer, order - 1);
        ghost.ring.color = new Color(ghost.color.r, ghost.color.g, ghost.color.b, 0.85f);
        float ringSize = beastHeight * 0.95f;
        ghost.ring.transform.localScale = ScaleFor(ghost.ring.sprite, ringSize, ringSize * 0.42f);

        ghost.body = NewSprite(ghost.root, "Beast", ghost.idle != null ? ghost.idle : HudVisualUtility.CircleSprite(), layer, order);
        if (ghost.idle == null)
            ghost.body.color = BeastRoster.GetColor(member.beast);
        ghost.bodyScale = ghost.body.sprite != null ? beastHeight * 0.92f / Mathf.Max(0.01f, ghost.body.sprite.bounds.size.y) : 1f;
        ghost.body.transform.localScale = Vector3.one * ghost.bodyScale;

        ghost.dots = new SpriteRenderer[8];
        for (int i = 0; i < ghost.dots.Length; i++)
        {
            ghost.dots[i] = NewSprite(ghost.root, "AimDot", HudVisualUtility.CircleSprite(), layer, order + 1);
            ghost.dots[i].transform.localScale = ScaleFor(ghost.dots[i].sprite, 0.13f, 0.13f);
            ghost.dots[i].enabled = false;
        }

        GameObject tagObject = new GameObject("Name");
        tagObject.transform.SetParent(ghost.root, false);
        ghost.tag = tagObject.AddComponent<TextMeshPro>();
        ghost.tag.text = member.name;
        ghost.tag.alignment = TextAlignmentOptions.Center;
        ghost.tag.fontSize = 2.4f;
        ghost.tag.fontStyle = FontStyles.Bold;
        ghost.tag.color = ghost.color;
        ghost.tag.textWrappingMode = TextWrappingModes.NoWrap;
        ghost.tag.rectTransform.sizeDelta = new Vector2(4f, 0.8f);
        Renderer tagRenderer = tagObject.GetComponent<Renderer>();
        if (tagRenderer != null)
        {
            tagRenderer.sortingLayerID = layer;
            tagRenderer.sortingOrder = 60;
        }

        if (trailMaterial != null)
        {
            ghost.trail = ghost.body.gameObject.AddComponent<TrailRenderer>();
            ghost.trail.sharedMaterial = trailMaterial;
            ghost.trail.time = 0.28f;
            ghost.trail.startWidth = beastHeight * 0.35f;
            ghost.trail.endWidth = 0f;
            ghost.trail.startColor = new Color(ghost.color.r, ghost.color.g, ghost.color.b, 0.65f);
            ghost.trail.endColor = new Color(ghost.color.r, ghost.color.g, ghost.color.b, 0f);
            ghost.trail.sortingLayerID = layer;
            ghost.trail.sortingOrder = order - 2;
            ghost.trail.emitting = false;
        }
        ghost.root.position = Slot(ghosts.Count);
        ghost.launcherRoot = CopyLauncher(ghost, ghost.root.position);
        GameAudio.Play(Sfx.PartyJoin);
        return ghost;
    }

    // v1.9b a friend's launcher: a copy of this stage's own launch pad (the vine stump, or the painted
    // slingshot from chapter 3 on), a little smaller, at their spot on the line
    Transform CopyLauncher(Ghost ghost, Vector3 slot)
    {
        LaunchPadFeedback padObject = Object.FindAnyObjectByType<LaunchPadFeedback>();
        if (padObject == null)
            return null;
        const float shrink = 0.9f;
        GameObject rootObject = new GameObject("PartyLauncher_" + ghost.name);
        rootObject.transform.SetParent(transform, false);
        rootObject.transform.position = new Vector3(slot.x, slot.y + 0.12f, pad.z);
        foreach (SpriteRenderer source in padObject.GetComponentsInChildren<SpriteRenderer>())
        {
            if (!source.enabled || source.sprite == null || source.color.a < 0.05f)
                continue;
            // never copy our own Beast (or anything riding on it)
            if (launcher != null && source.transform.IsChildOf(launcher.transform))
                continue;
            GameObject copy = new GameObject(source.name);
            copy.transform.SetParent(rootObject.transform, false);
            copy.transform.localPosition = (source.transform.position - pad) * shrink;
            copy.transform.rotation = source.transform.rotation;
            copy.transform.localScale = source.transform.lossyScale * shrink;
            SpriteRenderer renderer = copy.AddComponent<SpriteRenderer>();
            renderer.sprite = source.sprite;
            renderer.sharedMaterial = source.sharedMaterial;
            renderer.color = source.color;
            renderer.flipX = source.flipX;
            renderer.flipY = source.flipY;
            renderer.sortingLayerID = source.sortingLayerID;
            renderer.sortingOrder = source.sortingOrder;
        }
        return rootObject.transform;
    }

    static SpriteRenderer NewSprite(Transform parent, string name, Sprite sprite, int layer, int order)
    {
        GameObject child = new GameObject(name);
        child.transform.SetParent(parent, false);
        SpriteRenderer renderer = child.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingLayerID = layer;
        renderer.sortingOrder = order;
        return renderer;
    }

    static Vector3 ScaleFor(Sprite sprite, float width, float height)
    {
        if (sprite == null)
            return Vector3.one;
        Vector3 size = sprite.bounds.size;
        return new Vector3(width / Mathf.Max(0.001f, size.x), height / Mathf.Max(0.001f, size.y), 1f);
    }

    void Animate(Ghost ghost, Party.Member member)
    {
        Dictionary<string, object> state = Party.Room.Node("s/" + member.id);
        long flight = MiniJson.Number(state, "fl");
        if (flight > 0 && flight != ghost.flight)
        {
            // a new shot: start playing it back a moment behind, so it runs smoothly
            ghost.flight = flight;
            ghost.samples.Clear();
            ghost.lastT = -1f;
            ghost.clock = -PlaybackDelay;
            ghost.flying = true;
            if (ghost.trail != null)
            {
                ghost.trail.Clear();
                ghost.trail.emitting = true;
            }
        }
        if (state != null)
            Unpack(MiniJson.Text(state, "f"), ghost);

        float dt = Time.deltaTime;
        Vector3 target;
        if (ghost.flying)
        {
            ghost.clock += dt;
            Vector2 position = PathAt(ghost, Mathf.Max(0f, ghost.clock));
            // it starts from the friend's spot on the line and joins their real path
            float blend = Mathf.Clamp01(1f - ghost.clock / 0.4f);
            target = (Vector3)position + (ghost.slot - pad) * blend;
            target.z = ghost.slot.z;
            ghost.body.sprite = ghost.ball;
            ghost.body.transform.localScale = Vector3.one * (ghost.ball != null && ghost.ball.bounds.size.y > 0.01f
                ? beastHeight * 0.92f / ghost.ball.bounds.size.y : ghost.bodyScale);
            ghost.body.transform.Rotate(0f, 0f, -540f * dt);
            // landed back on the pad (and the path played out): back to its spot
            bool done = member.state != "fly" && member.state.Length > 0 && ghost.clock > ghost.lastT + 0.25f;
            if (done || ghost.clock > 25f)
            {
                ghost.flying = false;
                if (ghost.trail != null)
                    ghost.trail.emitting = false;
            }
            ghost.root.position = target;
            ghost.ring.enabled = false;
        }
        else
        {
            target = ghost.slot + Vector3.up * Mathf.Abs(Mathf.Sin(Time.time * 3f + ghost.id.GetHashCode() * 0.01f)) * 0.06f;
            // pulling back on their launcher while they aim
            if (member.power > 0.02f && member.state != "out")
                target += Vector3.down * Mathf.Clamp01(member.power) * beastHeight * 0.4f;
            ghost.root.position = Vector3.Lerp(ghost.root.position, target, 1f - Mathf.Exp(-10f * dt));
            ghost.body.sprite = ghost.idle != null ? ghost.idle : ghost.body.sprite;
            ghost.body.transform.localRotation = Quaternion.identity;
            ghost.body.transform.localScale = Vector3.one * ghost.bodyScale;
            ghost.ring.enabled = true;
        }
        ghost.ring.transform.localPosition = new Vector3(0f, -beastHeight * 0.42f, 0f);
        // their launcher stays on their spot (spots can shift when someone leaves)
        if (ghost.launcherRoot != null)
            ghost.launcherRoot.position = new Vector3(ghost.slot.x, ghost.slot.y + 0.12f, pad.z);
        ghost.tag.transform.localPosition = new Vector3(0f, beastHeight * 0.78f, 0f);

        bool locked = member.state == "lock";
        bool outOfIt = member.state == "out";
        ghost.tag.text = member.name + (locked ? "  <color=#7CFF8A>READY</color>" : outOfIt ? "  (out)" : "");
        Color tint = outOfIt ? new Color(0.55f, 0.55f, 0.6f, 0.55f) : Color.white;
        if (ghost.idle == null)
            tint = BeastRoster.GetColor(ghost.beast);
        ghost.body.color = tint;

        // the aim line while they pull (it pulses once they've locked in)
        bool aiming = !ghost.flying && member.power > 0.02f && !outOfIt;
        Vector2 direction = member.aim.sqrMagnitude > 0.0001f ? member.aim.normalized : Vector2.up;
        float pulse = locked ? 0.75f + 0.25f * Mathf.Sin(Time.time * 10f) : 1f;
        for (int i = 0; i < ghost.dots.Length; i++)
        {
            SpriteRenderer dot = ghost.dots[i];
            dot.enabled = aiming;
            if (!aiming)
                continue;
            float along = 0.45f + (i + 1) * (0.22f + 0.38f * member.power);
            dot.transform.localPosition = (Vector3)(direction * along);
            dot.color = new Color(ghost.color.r, ghost.color.g, ghost.color.b, (1f - i / (float)ghost.dots.Length) * 0.9f * pulse);
        }

        // their hits on the boss show up here too
        if (ghost.lastDamage < 0)
            ghost.lastDamage = member.damage;
        if (member.damage > ghost.lastDamage)
        {
            ghost.pendingDamage += member.damage - ghost.lastDamage;
            ghost.lastDamage = member.damage;
        }
        if (ghost.pendingDamage > 0 && Time.unscaledTime >= ghost.nextPopup)
        {
            Enemy boss = FindBoss();
            if (boss != null)
                DamagePopup.ShowText(boss.transform.position + new Vector3(Random.Range(-0.6f, 0.6f), Random.Range(0.3f, 1.1f), 0f),
                    ghost.name + " -" + ghost.pendingDamage, ghost.color);
            ghost.pendingDamage = 0;
            ghost.nextPopup = Time.unscaledTime + 0.35f;
        }
    }

    static Vector2 PathAt(Ghost ghost, float t)
    {
        List<Sample> samples = ghost.samples;
        if (samples.Count == 0)
            return ghost.slot;
        if (t <= samples[0].t)
            return samples[0].position;
        for (int i = 0; i < samples.Count - 1; i++)
        {
            if (t <= samples[i + 1].t)
            {
                float span = Mathf.Max(0.001f, samples[i + 1].t - samples[i].t);
                return Vector2.Lerp(samples[i].position, samples[i + 1].position, (t - samples[i].t) / span);
            }
        }
        return samples[samples.Count - 1].position;
    }

    static Enemy FindBoss()
    {
        foreach (Enemy enemy in Enemy.ActiveEnemies)
            if (enemy != null && enemy.isBoss && !enemy.IsDead)
                return enemy;
        return null;
    }

    // --- the screen: 3-2-1, what to do now, the party board ---

    void BuildScreen()
    {
        GameObject root = new GameObject("PartyScreen", typeof(RectTransform));
        root.transform.SetParent(transform, false);
        Canvas canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 140;
        CanvasScaler scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.matchWidthOrHeight = 0.5f;

        countdown = LoadingScreen.Ui.Text(root.transform, "Countdown", "", 220f, UiTheme.Gold);
        LoadingScreen.Ui.Place(countdown.rectTransform, new Vector2(0f, 260f), new Vector2(1000f, 420f));
        countdown.alignment = TextAlignmentOptions.Center;
        countdown.outlineWidth = 0.22f;
        countdown.outlineColor = new Color32(43, 26, 14, 255);
        countdown.raycastTarget = false;
        countdown.richText = true;
        countdown.lineSpacing = -18f;

        prompt = LoadingScreen.Ui.Text(root.transform, "Prompt", "", 34f, UiTheme.Cream);
        RectTransform promptRect = prompt.rectTransform;
        promptRect.anchorMin = promptRect.anchorMax = new Vector2(0.5f, 0f);
        promptRect.pivot = new Vector2(0.5f, 0f);
        promptRect.anchoredPosition = new Vector2(0f, 250f);
        promptRect.sizeDelta = new Vector2(980f, 60f);
        prompt.alignment = TextAlignmentOptions.Center;
        prompt.enableAutoSizing = true;
        prompt.fontSizeMin = 22f;
        prompt.fontSizeMax = 34f;
        prompt.outlineWidth = 0.2f;
        prompt.outlineColor = new Color32(43, 26, 14, 255);
        prompt.raycastTarget = false;

        Image back = LoadingScreen.Ui.Image(root.transform, "BoardBack", new Color(0.08f, 0.1f, 0.16f, 0.72f), HudVisualUtility.RoundedSprite());
        back.type = Image.Type.Sliced;
        back.raycastTarget = false;
        RectTransform backRect = back.rectTransform;
        backRect.anchorMin = backRect.anchorMax = new Vector2(0f, 1f);
        backRect.pivot = new Vector2(0f, 1f);
        backRect.anchoredPosition = new Vector2(36f, -380f);
        backRect.sizeDelta = new Vector2(400f, 210f);
        board = LoadingScreen.Ui.Text(back.transform, "Board", "", 26f, UiTheme.Cream);
        LoadingScreen.Ui.Stretch(board.rectTransform);
        board.rectTransform.offsetMin = new Vector2(18f, 10f);
        board.rectTransform.offsetMax = new Vector2(-14f, -10f);
        board.alignment = TextAlignmentOptions.TopLeft;
        board.richText = true;
        board.enableAutoSizing = true;
        board.fontSizeMin = 16f;
        board.fontSizeMax = 26f;
        board.raycastTarget = false;
    }

    void UpdateScreen()
    {
        // 3, 2, 1, GO! at the start, then CHAOS TIME every 30 seconds (with a little 3-2-1 before it)
        float left = PartyRaid.CountdownLeft;
        float now = Time.unscaledTime;
        bool chaos = PartyRaid.ChaosTime;
        string big = "";
        if (left >= 0f)
        {
            int number = Mathf.Clamp(Mathf.CeilToInt(left / (Party.CountdownSeconds / 3f)), 1, 3);
            big = "<size=38%>GET READY!</size>\n" + number;
            if (number != lastShownNumber)
            {
                lastShownNumber = number;
                countdownPop = now;
                GameAudio.Play(Sfx.PartyTick, number == 1 ? 1f : 0.75f);
            }
        }
        else
        {
            lastShownNumber = -1;
            if (now - PartyRaid.GoAt < 0.9f)
            {
                big = "GO!";
                if (countdownPop < PartyRaid.GoAt)
                    countdownPop = PartyRaid.GoAt;
            }
            else if (chaos && now - PartyRaid.ChaosStartedAt < 1.3f)
            {
                big = "CHAOS TIME!\n<size=45%>x2 DAMAGE</size>";
                if (countdownPop < PartyRaid.ChaosStartedAt)
                    countdownPop = PartyRaid.ChaosStartedAt;
            }
            else if (chaos)
            {
                big = "<size=24%>CHAOS TIME  x2 DAMAGE  " + Mathf.CeilToInt(PartyRaid.ChaosLeft) + "</size>";
            }
            else if (PartyRaid.CanLaunch && PartyRaid.ChaosIn > 0f && PartyRaid.ChaosIn <= 3f)
            {
                big = "<size=24%>CHAOS TIME IN " + Mathf.CeilToInt(PartyRaid.ChaosIn) + "</size>";
            }
        }
        countdown.text = big;
        float pop = Mathf.Clamp01((now - countdownPop) / 0.25f);
        countdown.rectTransform.localScale = Vector3.one * (1f + (1f - pop) * 0.5f);
        // the last second of the 3-2-1 shakes a little, so it feels like it's about to go off
        float shake = left >= 0f && left < Party.CountdownSeconds / 3f ? 6f : 0f;
        countdown.rectTransform.localEulerAngles = new Vector3(0f, 0f, shake > 0f ? Mathf.Sin(now * 40f) * shake * 0.5f : 0f);
        bool orange = chaos || big == "GO!" || big.StartsWith("<size=24%>CHAOS");
        countdown.color = orange ? new Color(1f, 0.42f, 0.16f) : (Color)UiTheme.Gold;

        // what to do now
        List<Party.Member> members = Party.Members();
        string text;
        if (!PartyRaid.Active)
            text = "";
        else if (!PartyRaid.Started)
            text = "GET READY... the raid starts when everyone is here";
        else if (left >= 0f)
            text = PartyRaid.HoldingAim ? "READY! it flies on GO!" : "pull back now: your shot flies on GO!";
        else if (chaos)
            text = "EVERY HIT COUNTS DOUBLE!  launch, launch, launch!";
        else if (now - PartyRaid.GoAt < 3f)
            text = "LAUNCH AS MUCH AS YOU WANT!";
        else
            text = "";
        prompt.text = text;

        StringBuilder lines = new StringBuilder();
        lines.Append("<color=#FFCC42>PARTY</color>   team ").Append(Party.TotalDamage()).Append('\n');
        foreach (Party.Member member in members)
        {
            Color32 color = Party.Colors[member.color];
            lines.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(color)).Append(">").Append(member.name)
                .Append(member.isMe ? " (you)" : "").Append("</color>  ").Append(member.damage);
            if (member.state == "lock")
                lines.Append("  <color=#7CFF8A>READY</color>");
            lines.Append('\n');
        }
        board.text = lines.ToString();
    }
}
