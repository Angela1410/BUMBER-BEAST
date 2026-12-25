using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// v1.9 PARTY RAID: up to 4 players fight today's raid boss together, live.
// one player makes a party (a 4-letter code), friends join with the code or from the list of open
// parties, everyone taps READY and the leader starts. in the stage you see your friends' Beasts on
// their own launchers, their aim lines and their shots. the raid starts with one 3-2-1 GO! for
// everyone, then it's FREE LAUNCHING: everyone launches whenever they want, as fast as they can.
// every 30 seconds comes CHAOS TIME (10 seconds of double damage). the boss's health is shared:
// everyone's damage adds up.
// far away it needs Firebase (OnlineConfig.json), without it it works on the same Wi-Fi.
//
// the room ("live/<code>") looks like this:
//   info    lead (leader's id), st (lobby / play), boss, stage, life (boss health per knockout), n (players)
//   m/<id>  a member: n (name), b (Beast), a (avatar), pic (photo version), j (joined), t (last heartbeat), r (ready)
//   s/<id>  in the stage: k (wait / pad / lock / fly / out), ax ay p (aim), d (damage), q f t0 (flight path)
//   g       the leader's calls: go (the raid started), over
public static class Party
{
    public const int MaxPlayers = 4;
    // the 3-2-1 GO! at the start of the raid (a shot pulled back during it flies on GO)
    public const float CountdownSeconds = 3f;
    // CHAOS TIME: the last 10 seconds of every 30 (counted from GO, so the party shares it)
    public const float ChaosCycle = 30f, ChaosLength = 10f;
    const long StaleMs = 15000;
    const string Letters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public enum Phase { Off, Joining, Lobby, Playing, Over }

    public sealed class Member
    {
        public string id = "", name = "";
        public BeastId beast;
        public int avatar = -1, color;
        public long pic, joined, seen, damage;
        public bool ready, isLeader, isMe;
        public string state = "";
        public Vector2 aim;
        public float power;
    }

    public sealed class OpenParty
    {
        public string code = "", leader = "", boss = "";
        public int count;
    }

    // one color per player in the party (by who joined first)
    public static readonly Color32[] Colors =
    {
        new Color32(255, 204, 66, 255),
        new Color32(90, 200, 255, 255),
        new Color32(255, 112, 170, 255),
        new Color32(150, 230, 90, 255)
    };

    public static Phase State { get; private set; } = Phase.Off;
    public static string Code { get; private set; } = "";
    public static string Problem { get; private set; } = "";
    public static LiveTree Room { get; } = new LiveTree();
    public static bool Connected => link != null && link.Connected;
    public static string Me => OnlineService.PlayerId;
    public static bool IsLeader => State != Phase.Off && LeaderId == Me;
    public static string LeaderId => MiniJson.Text(Room.Node("info"), "lead");
    public static string Boss => MiniJson.Text(Room.Node("info"), "boss", OnlineService.Today.boss);
    public static int Stage => (int)MiniJson.Number(Room.Node("info"), "stage", OnlineService.Today.stage);
    public static long BossLife => Math.Max(10, MiniJson.Number(Room.Node("info"), "life", Math.Max(10, GameTuning.Get.raidBossHealth)));
    // something changed (the lobby card redraws)
    public static event Action Changed;
    // the smoke test plugs in its own line (a test home server)
    public static Func<string, ILiveLink> LinkMaker;
    // the smoke test checks the party without opening the raid stage
    public static bool SkipStageForTest;

    static ILiveLink link;
    static Runner runner;
    static bool creating, joinedRoom, sawGo, sawOver;
    static float giveUpAt, nextBeat, nextNote, nextCheck, nextLeaderStep, playingSince;
    static long myDamage;
    static int lastCount = -1;

    // --- can we play here? ---

    public static bool Available(out string why)
    {
        why = "";
        if (LinkMaker != null || OnlineService.UsingFirebase)
            return true;
#if UNITY_WEBGL
        why = "Party raids need Firebase in this browser version.";
        return false;
#else
        if (LanLink.State != LanLink.Role.Off)
            return true;
        why = "Party raids need the internet (Firebase) or the same Wi-Fi.";
        return false;
#endif
    }

    public static string HowText
    {
        get
        {
            if (OnlineService.UsingFirebase)
                return "over the internet: friends anywhere can join";
            return "on this Wi-Fi: friends on the same Wi-Fi can join (set up Firebase to play far away)";
        }
    }

    // --- making, joining and leaving a party ---

    public static void Create()
    {
        if (!Available(out string why))
        {
            Problem = why;
            Changed?.Invoke();
            return;
        }
        OpenRoom(NewCode(), true);
    }

    public static void Join(string code)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        if (code.Length != 4)
        {
            Problem = "a party code has 4 letters";
            Changed?.Invoke();
            return;
        }
        if (!Available(out string why))
        {
            Problem = why;
            Changed?.Invoke();
            return;
        }
        OpenRoom(code, false);
    }

    static string NewCode()
    {
        System.Random random = new System.Random(Guid.NewGuid().GetHashCode());
        char[] code = new char[4];
        for (int i = 0; i < code.Length; i++)
            code[i] = Letters[random.Next(Letters.Length)];
        return new string(code);
    }

    static void OpenRoom(string code, bool make)
    {
        CloseLink();
        EnsureRunner();
        Room.Clear();
        Code = code;
        creating = make;
        joinedRoom = false;
        Problem = "";
        State = Phase.Joining;
        giveUpAt = Time.realtimeSinceStartup + 12f;
        ILiveLink made = MakeLink("live/" + code);
        link = made;
        // an old line (closed a moment ago) can't change the new room
        made.Open((path, data, patch) => { if (link == made) OnChange(path, data, patch); },
            () => { if (link == made) OnReconnected(); });
        Changed?.Invoke();
    }

    static ILiveLink MakeLink(string room)
    {
        if (LinkMaker != null)
            return LinkMaker(room);
        if (OnlineService.Store is FirebaseStore firebase)
            return new FirebaseLive(firebase, room, runner);
        return new LanLive(() => LanLink.LiveEndPoint, room);
    }

    public static void SetReady(bool ready)
    {
        if (State != Phase.Lobby || link == null)
            return;
        link.Patch("m/" + Me, new Dictionary<string, object> { { "r", ready ? Round : -1 } });
        GameAudio.Play(ready ? Sfx.PartyJoin : Sfx.Click);
    }

    public static bool MeReady
    {
        get
        {
            Dictionary<string, object> me = Room.Node("m/" + Me);
            return me != null && MiniJson.Number(me, "r", -1) == Round;
        }
    }

    // the leader can start when everyone else is ready (and at least one friend is here)
    public static bool CanStart(out string why)
    {
        why = "";
        if (!IsLeader || State != Phase.Lobby)
            return false;
        List<Member> members = Members();
        if (members.Count < 2)
        {
            why = "waiting for friends to join...";
            return false;
        }
        foreach (Member member in members)
        {
            if (!member.isMe && !member.ready)
            {
                why = "waiting for " + member.name + " to be READY";
                return false;
            }
        }
        return true;
    }

    public static void StartRaid()
    {
        if (!CanStart(out _))
            return;
        int count = Members().Count;
        long life = (long)Math.Round(Math.Max(10, GameTuning.Get.raidBossHealth) * (1 + 0.75 * (count - 1)));
        OnlineService.RaidDay today = OnlineService.Today;
        link.Put("g", new Dictionary<string, object> { { "go", false }, { "v", 0 }, { "over", false } });
        link.Patch("info", new Dictionary<string, object>
        {
            { "st", "play" }, { "life", life }, { "n", count }, { "boss", today.boss }, { "stage", today.stage }, { "go", Stamp() }
        });
        StoreWrite("lobby/" + Code, null);
    }

    public static void Leave()
    {
        if (link != null && joinedRoom)
        {
            List<Member> others = Members().FindAll(member => !member.isMe);
            if (State == Phase.Lobby || State == Phase.Joining)
            {
                if (others.Count == 0)
                {
                    link.Put("", null);
                    StoreWrite("lobby/" + Code, null);
                }
                else
                {
                    link.Put("m/" + Me, null);
                    link.Put("s/" + Me, null);
                    if (IsLeader)
                        link.Patch("info", new Dictionary<string, object> { { "lead", others[0].id } });
                }
            }
            else
            {
                // after a raid: keep your damage on the board, just leave the member list
                link.Put("m/" + Me, null);
                if (IsLeader && others.Count > 0)
                    link.Patch("info", new Dictionary<string, object> { { "lead", others[0].id } });
                if (others.Count == 0)
                    link.Put("", null);
            }
        }
        CloseLink();
        State = Phase.Off;
        Code = "";
        joinedRoom = false;
        PartyRaid.Reset();
        Changed?.Invoke();
    }

    static void CloseLink()
    {
        if (link != null)
            link.Close();
        link = null;
    }

    static void Fail(string why)
    {
        Problem = why;
        CloseLink();
        State = Phase.Off;
        Code = "";
        joinedRoom = false;
        Changed?.Invoke();
    }

    // --- what arrives on the live line ---

    static void OnChange(string path, object data, bool patch)
    {
        Room.Apply(path, data, patch);
        if (State == Phase.Joining && link != null && link.Connected)
            FirstLook();
        Changed?.Invoke();
    }

    // the line came back after a drop: send our own parts again (a new home device starts empty)
    static void OnReconnected()
    {
        if (!joinedRoom || link == null)
            return;
        WriteMe(MeReady);
        if (State == Phase.Playing)
            PartyRaid.Republish();
    }

    // the first full look at the room decides if we can come in
    static void FirstLook()
    {
        Dictionary<string, object> info = Room.Node("info");
        if (creating)
        {
            if (info != null)
            {
                // that code is taken: pick another one
                OpenRoom(NewCode(), true);
                return;
            }
            link.Put("info", new Dictionary<string, object>
            {
                { "lead", Me }, { "st", "lobby" }, { "boss", OnlineService.Today.boss }, { "stage", OnlineService.Today.stage }, { "made", Stamp() }
            });
            Room.Apply("info", new Dictionary<string, object> { { "lead", Me }, { "st", "lobby" } }, false);
        }
        else
        {
            if (info == null)
            {
                Fail("no party with the code " + Code);
                return;
            }
            if (MiniJson.Text(info, "st") != "lobby")
            {
                Fail("that party already started its raid");
                return;
            }
            if (Members().Count >= MaxPlayers)
            {
                Fail("that party is full (" + MaxPlayers + "/" + MaxPlayers + ")");
                return;
            }
        }
        WriteMe(false);
        joinedRoom = true;
        State = Phase.Lobby;
        lastCount = -1;
        nextBeat = nextNote = 0f;
        GameAudio.Play(Sfx.PartyJoin);
    }

    static void WriteMe(bool ready)
    {
        int beast = BeastController.Active != null ? (int)BeastController.Active.ActiveBeast : Mathf.Max(0, GameSettings.ProfileAvatar);
        Dictionary<string, object> me = new Dictionary<string, object>
        {
            { "n", PlayerName() }, { "b", Mathf.Clamp(beast, 0, 4) }, { "a", GameSettings.ProfileAvatar },
            { "pic", ProfilePhoto.InUse ? ProfilePhoto.Version : 0 }, { "j", Stamp() }, { "t", Stamp() }, { "r", ready ? Round : -1 }
        };
        // keep the first join time when we come back after a drop (so the leader stays the leader)
        Dictionary<string, object> old = Room.Node("m/" + Me);
        if (old != null && MiniJson.Number(old, "j") > 0)
            me["j"] = MiniJson.Number(old, "j");
        link.Put("m/" + Me, me);
        Room.Apply("m/" + Me, me, false);
    }

    static string PlayerName()
    {
        string name = GameSettings.PlayerName;
        return string.IsNullOrEmpty(name) ? "Player" : name;
    }

    // --- every frame ---

    static void Tick()
    {
        if (link != null)
            link.Tick();
        PartyRaid.Tick();
        if (State == Phase.Off)
            return;
        float now = Time.realtimeSinceStartup;

        if (State == Phase.Joining)
        {
            if (now > giveUpAt)
                Fail(OnlineService.UsingFirebase ? "can't reach the party right now" : "can't reach the home device on this Wi-Fi");
            return;
        }

        if (now >= nextBeat)
        {
            nextBeat = now + 4f;
            link.Patch("m/" + Me, new Dictionary<string, object> { { "t", Stamp() } });
        }

        if (now >= nextCheck)
        {
            nextCheck = now + 1f;
            CheckLeader();
        }

        if (State == Phase.Lobby)
        {
            Dictionary<string, object> info = Room.Node("info");
            if (info != null && MiniJson.Text(info, "st") == "play")
            {
                BeginRaid();
                return;
            }
            // the leader keeps the party on the open-party list
            if (IsLeader)
            {
                int count = Members().Count;
                if (now >= nextNote || count != lastCount)
                {
                    nextNote = now + 8f;
                    lastCount = count;
                    StoreWrite("lobby/" + Code, count >= MaxPlayers ? null : new Dictionary<string, object>
                    {
                        { "n", PlayerName() }, { "c", count }, { "b", OnlineService.Today.boss }, { "t", Stamp() }
                    });
                }
            }
        }
        else if (State == Phase.Playing)
        {
            ReadCalls();
            if (IsLeader && now >= nextLeaderStep)
            {
                nextLeaderStep = now + 0.2f;
                LeaderStep(now);
            }
        }
    }

    // a leader who left (or went quiet) is replaced by whoever joined first
    static void CheckLeader()
    {
        List<Member> members = Members();
        if (members.Count == 0)
            return;
        if (!members.Exists(member => member.isLeader) && members[0].isMe)
            link.Patch("info", new Dictionary<string, object> { { "lead", Me } });
        // too many joined at the same moment: the last ones in step out again
        if (State == Phase.Lobby && members.Count > MaxPlayers && members.FindIndex(member => member.isMe) >= MaxPlayers)
        {
            link.Put("m/" + Me, null);
            Fail("the party filled up just before you");
        }
    }

    // --- the raid ---

    static void BeginRaid()
    {
        State = Phase.Playing;
        playingSince = Time.realtimeSinceStartup;
        sawGo = sawOver = false;
        myDamage = 0;
        PartyRaid.Reset();
        // "load" until the stage is open (then the stage says "wait")
        link.Put("s/" + Me, new Dictionary<string, object> { { "k", "load" }, { "d", 0 } });
        Changed?.Invoke();
        if (!SkipStageForTest && !RaidDirector.BeginStage(Stage))
            Fail("couldn't open the raid stage");
    }

    static void ReadCalls()
    {
        Dictionary<string, object> calls = Room.Node("g");
        if (calls == null)
            return;
        if (!sawGo && Bool(calls, "go"))
        {
            sawGo = true;
            PartyRaid.Started = true;
            // 3-2-1 GO! for everyone, then free launching
            PartyRaid.StartCountdown();
        }
        if (!sawOver && Bool(calls, "over"))
        {
            sawOver = true;
            PartyRaid.OverCalled = true;
        }
    }

    // the leader starts the raid when everyone's stage is open (or after 15 seconds, so one slow
    // phone can't hold everyone up). after that nobody waits for anybody: everyone launches freely
    static void LeaderStep(float now)
    {
        Dictionary<string, object> calls = Room.Node("g");
        if (calls == null || Bool(calls, "go"))
            return;
        List<Member> members = Members();
        bool allIn = members.TrueForAll(member => member.state.Length > 0 && member.state != "load");
        if (allIn || now - playingSince > 15f)
            link.Patch("g", new Dictionary<string, object> { { "go", true } });
    }

    // the leader's time is up: everyone's raid ends
    public static void CallOver()
    {
        if (State == Phase.Playing && IsLeader && link != null)
            link.Patch("g", new Dictionary<string, object> { { "over", true } });
    }

    public static void WriteState(Dictionary<string, object> values)
    {
        if (link != null && State == Phase.Playing)
            link.Patch("s/" + Me, values);
    }

    public static void ReportDamage(long damage)
    {
        myDamage = Math.Max(myDamage, damage);
    }

    public static long MyDamage => myDamage;

    // everyone's damage to the boss (players who left still count)
    public static long TotalDamage()
    {
        long total = myDamage;
        Dictionary<string, object> states = Room.Node("s");
        if (states == null)
            return total;
        foreach (KeyValuePair<string, object> pair in states)
        {
            if (pair.Key == Me)
                continue;
            total += MiniJson.Number(MiniJson.Object(pair.Value), "d");
        }
        return total;
    }

    // the board at the end: everyone who played, most damage first
    public static List<KeyValuePair<string, long>> Board()
    {
        List<KeyValuePair<string, long>> board = new List<KeyValuePair<string, long>>();
        Dictionary<string, object> states = Room.Node("s");
        Dictionary<string, object> people = Room.Node("m");
        if (states == null)
            return board;
        foreach (KeyValuePair<string, object> pair in states)
        {
            long damage = pair.Key == Me ? myDamage : MiniJson.Number(MiniJson.Object(pair.Value), "d");
            string name = pair.Key == Me ? PlayerName() : "Player";
            if (people != null && people.TryGetValue(pair.Key, out object person) && MiniJson.Object(person) != null)
                name = MiniJson.Text(MiniJson.Object(person), "n", name);
            board.Add(new KeyValuePair<string, long>(name, damage));
        }
        board.Sort((a, b) => b.Value.CompareTo(a.Value));
        return board;
    }

    // after the end card
    public static void FinishedRaid()
    {
        if (State == Phase.Playing)
            State = Phase.Over;
    }

    // which lobby round this is (READY only counts for this round, so an old READY can't start a new raid)
    public static long Round => MiniJson.Number(Room.Node("info"), "round");

    // after a raid: the leader opens the lobby again when the raid is over for everyone,
    // then the others can follow
    public static bool CanGoAgain
    {
        get
        {
            if (State != Phase.Over || link == null)
                return false;
            if (IsLeader)
                return PartyRaid.OverCalled || Members().TrueForAll(member => member.state == "out");
            return MiniJson.Text(Room.Node("info"), "st") == "lobby";
        }
    }

    public static void Again()
    {
        if (!CanGoAgain)
            return;
        if (IsLeader)
        {
            long round = Round + 1;
            link.Put("g", null);
            link.Put("s", null);
            link.Patch("info", new Dictionary<string, object> { { "st", "lobby" }, { "round", round } });
            Room.Apply("info", new Dictionary<string, object> { { "st", "lobby" }, { "round", round } }, true);
            Room.Apply("s", null, false);
        }
        else
        {
            link.Put("s/" + Me, null);
        }
        link.Patch("m/" + Me, new Dictionary<string, object> { { "r", -1 } });
        State = Phase.Lobby;
        lastCount = -1;
        nextNote = 0f;
        myDamage = 0;
        PartyRaid.Reset();
        Changed?.Invoke();
    }

    // --- who's in the party ---

    public static List<Member> Members()
    {
        List<Member> list = new List<Member>();
        Dictionary<string, object> people = Room.Node("m");
        if (people == null)
            return list;
        long newest = 0;
        foreach (KeyValuePair<string, object> pair in people)
            newest = Math.Max(newest, MiniJson.Number(MiniJson.Object(pair.Value), "t"));
        string lead = LeaderId;
        Dictionary<string, object> states = Room.Node("s");
        foreach (KeyValuePair<string, object> pair in people)
        {
            Dictionary<string, object> data = MiniJson.Object(pair.Value);
            if (data == null)
                continue;
            bool me = pair.Key == Me;
            long seen = MiniJson.Number(data, "t");
            // gone quiet for 15 seconds: they left (closed the game or lost the internet)
            if (!me && newest - seen > StaleMs)
                continue;
            Member member = new Member
            {
                id = pair.Key,
                name = MiniJson.Text(data, "n", "Player"),
                beast = (BeastId)Mathf.Clamp((int)MiniJson.Number(data, "b"), 0, 4),
                avatar = (int)MiniJson.Number(data, "a", -1),
                pic = MiniJson.Number(data, "pic"),
                joined = MiniJson.Number(data, "j"),
                seen = seen,
                ready = MiniJson.Number(data, "r", -1) == Round,
                isLeader = pair.Key == lead,
                isMe = me
            };
            Dictionary<string, object> state = states != null && states.TryGetValue(pair.Key, out object value) ? MiniJson.Object(value) : null;
            if (state != null)
            {
                member.state = MiniJson.Text(state, "k");
                member.damage = me ? myDamage : MiniJson.Number(state, "d");
                member.aim = new Vector2((float)Num(state, "ax"), (float)Num(state, "ay"));
                member.power = (float)Num(state, "p");
            }
            list.Add(member);
        }
        list.Sort((a, b) => a.joined != b.joined ? a.joined.CompareTo(b.joined) : string.CompareOrdinal(a.id, b.id));
        for (int i = 0; i < list.Count; i++)
            list[i].color = i % Colors.Length;
        return list;
    }

    // --- the open-party list ---

    public static void FetchOpenParties(Action<List<OpenParty>> done)
    {
        EnsureRunner();
        if (OnlineService.Store == null || !Available(out _))
        {
            done(new List<OpenParty>());
            return;
        }
        runner.StartCoroutine(FetchOpen(done));
    }

    static IEnumerator FetchOpen(Action<List<OpenParty>> done)
    {
        // the database's clock "now" (our own stamp written and read back), so old parties drop off
        string clockPath = "clock/" + Me;
        yield return OnlineService.Store.Put(clockPath, Stamp(), ok => { });
        long now = 0;
        yield return OnlineService.Store.Get(clockPath, value => now = value is double d ? (long)d : 0);
        object all = null;
        yield return OnlineService.Store.Get("lobby", value => all = value);
        List<OpenParty> list = new List<OpenParty>();
        Dictionary<string, object> parties = MiniJson.Object(all);
        if (parties != null)
        {
            int cleaned = 0;
            foreach (KeyValuePair<string, object> pair in parties)
            {
                Dictionary<string, object> data = MiniJson.Object(pair.Value);
                if (data == null)
                    continue;
                long age = now > 0 ? now - MiniJson.Number(data, "t") : 0;
                if (age > 10 * 60 * 1000 && cleaned < 3)
                {
                    // long gone: tidy it away
                    cleaned++;
                    runner.StartCoroutine(OnlineService.Store.Put("lobby/" + pair.Key, null, ok => { }));
                    continue;
                }
                int count = (int)MiniJson.Number(data, "c");
                if (age > 30000 || count >= MaxPlayers || pair.Key == Code)
                    continue;
                list.Add(new OpenParty { code = pair.Key, leader = MiniJson.Text(data, "n", "Player"), boss = MiniJson.Text(data, "b"), count = count });
            }
        }
        list.Sort((a, b) => a.count != b.count ? b.count.CompareTo(a.count) : string.CompareOrdinal(a.code, b.code));
        if (list.Count > 8)
            list.RemoveRange(8, list.Count - 8);
        done(list);
    }

    static void StoreWrite(string path, object value)
    {
        if (OnlineService.Store == null || runner == null)
            return;
        runner.StartCoroutine(OnlineService.Store.Put(path, value, ok => { }));
    }

    // --- small helpers ---

    public static object Stamp()
    {
        return new Dictionary<string, object> { { ".sv", "timestamp" } };
    }

    public static bool Bool(Dictionary<string, object> data, string key)
    {
        return data != null && data.TryGetValue(key, out object value) && value is bool yes && yes;
    }

    public static double Num(Dictionary<string, object> data, string key)
    {
        if (data == null || !data.TryGetValue(key, out object value) || value == null)
            return 0;
        if (value is double d)
            return d;
        return double.TryParse(value.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double parsed) ? parsed : 0;
    }

    static void EnsureRunner()
    {
        if (runner != null)
            return;
        GameObject root = new GameObject("Party");
        UnityEngine.Object.DontDestroyOnLoad(root);
        runner = root.AddComponent<Runner>();
    }

    // the smoke test: forget everything (no runner left behind)
    public static void ResetForTest()
    {
        CloseLink();
        State = Phase.Off;
        Code = "";
        Problem = "";
        joinedRoom = false;
        Room.Clear();
        PartyRaid.Reset();
        if (runner != null)
            UnityEngine.Object.DestroyImmediate(runner.gameObject);
        runner = null;
    }

    // the smoke test runs the party by hand (no frames in edit mode)
    public static void TickForTest()
    {
        Tick();
    }

    sealed class Runner : MonoBehaviour
    {
        void Update()
        {
            Tick();
        }

        void OnApplicationQuit()
        {
            if (State != Phase.Off)
                Leave();
        }
    }
}

// what the stage needs to know about the party raid (the launch pad asks this every frame)
public static class PartyRaid
{
    public static bool Active => Party.State == Party.Phase.Playing;
    public static bool Started { get; set; }
    public static bool OverCalled { get; set; }
    public static bool HoldingAim { get; private set; }
    public static Vector2 HeldAimPoint { get; private set; }
    // seconds left in the 3-2-1 at the start, or -1 when there is no countdown
    public static float CountdownLeft => countdownEnd < 0f ? -1f : Mathf.Max(0f, countdownEnd - Time.unscaledTime);
    // when GO! came (everyone's clock for CHAOS TIME starts here)
    public static float GoAt { get; private set; } = -10f;
    public static event Action Republished;
    // after GO! everyone launches freely, whenever they want
    public static bool CanLaunch => Started && GoAt > 0f;
    // CHAOS TIME: the last 10 seconds of every 30 after GO!, every hit counts double
    public static bool ChaosTime => CanLaunch && Since() % Party.ChaosCycle >= Party.ChaosCycle - Party.ChaosLength;
    // seconds of CHAOS TIME left (0 when it's not on)
    public static float ChaosLeft => ChaosTime ? Party.ChaosCycle - Since() % Party.ChaosCycle : 0f;
    // seconds until the next CHAOS TIME (0 while it's on)
    public static float ChaosIn => !CanLaunch || ChaosTime ? 0f : Party.ChaosCycle - Party.ChaosLength - Since() % Party.ChaosCycle;
    // when the current CHAOS TIME started (for the screen's pop)
    public static float ChaosStartedAt { get; private set; } = -10f;

    static float countdownEnd = -1f;
    static bool goNow, wasChaos;

    static float Since()
    {
        return Time.unscaledTime - GoAt;
    }

    // letting go before GO!: the shot waits for it
    public static void Lock(Vector2 point)
    {
        HoldingAim = true;
        HeldAimPoint = point;
        GameAudio.Play(Sfx.PartyTick);
    }

    // touching the Beast again: aim again
    public static void Unlock()
    {
        HoldingAim = false;
    }

    // the launch pad asks "is it GO?" while a shot waits for it
    public static bool ConsumeGo()
    {
        if (!goNow || !HoldingAim)
            return false;
        goNow = false;
        HoldingAim = false;
        return true;
    }

    // the 3-2-1 at the start of the raid
    public static void StartCountdown()
    {
        countdownEnd = Time.unscaledTime + Party.CountdownSeconds;
    }

    public static void Tick()
    {
        if (countdownEnd >= 0f && Time.unscaledTime >= countdownEnd)
        {
            countdownEnd = -1f;
            goNow = true;
            GoAt = Time.unscaledTime;
            GameAudio.Play(Sfx.PartyGo);
        }
        // the shots pulled back during the 3-2-1 fly on GO!, then it's free launching
        if (goNow && Time.unscaledTime - GoAt > 0.3f)
            goNow = false;

        // CHAOS TIME starts: the whole field shakes, an orange flash and thunder
        bool chaos = ChaosTime;
        if (chaos && !wasChaos)
        {
            ChaosStartedAt = Time.unscaledTime;
            CameraShake.Shake(true);
            ScreenFlash.Show(new Color(1f, 0.45f, 0.1f), 0.45f, 0.5f);
            GameAudio.Play(Sfx.Thunder, 0.8f);
        }
        wasChaos = chaos;
    }

    public static void Republish()
    {
        Republished?.Invoke();
    }

    public static void Reset()
    {
        Started = false;
        OverCalled = false;
        HoldingAim = false;
        goNow = false;
        wasChaos = false;
        countdownEnd = -1f;
        GoAt = -10f;
        ChaosStartedAt = -10f;
    }
}
