using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

// everything online: leaderboards (one for each difficulty, because each difficulty is its own
// campaign), the daily WORLD RAID where every player hits the same boss and its health is shared,
// and teams (make one, share its 5-letter code, and your damage counts for the team too).
//
// it uses a free Firebase Realtime Database. put its two values in Assets/Resources/OnlineConfig.json:
//   { "apiKey": "...", "databaseUrl": "https://<project>-default-rtdb.<region>.firebasedatabase.app" }
// players sign in without an account (anonymous sign-in). with the file empty the game plays over the
// SAME WI-FI instead (LanLink): phones and PCs on one Wi-Fi or hotspot share one home device's data
public class OnlineService : MonoBehaviour
{
    public class Entry
    {
        public string id, name, team;
        public int avatar, stars, cleared, combo;
        public long score, damage;
        // the version of the player's own photo (0 = none, then the avatar Beast is shown)
        public long pic;
    }

    public class RaidState
    {
        public long total;          // everyone's damage today
        public long mine;           // this player's damage today
        public long teamTotal;      // this player's team's damage today
        public List<Entry> players = new List<Entry>();
        public List<Entry> teams = new List<Entry>();
    }

    // today's raid boss. a new one every day (UTC), the five bosses take turns
    public struct RaidDay
    {
        public int id;
        public string boss;
        public ElementType element;
        public int stage;
        public long maxHealth;
    }

    private static readonly string[] Bosses = { "Thornmaw", "Terrathorn", "Voltrex", "Maelith", "Pyrax" };
    private static readonly ElementType[] BossElements = { ElementType.Grass, ElementType.Earth, ElementType.Electric, ElementType.Water, ElementType.Fire };

    private const string UidKey = "BumperBeast.Online.Uid";
    private const string RefreshKey = "BumperBeast.Online.Refresh";
    private const string TeamKey = "BumperBeast.Online.Team";
    private const string TeamNameKey = "BumperBeast.Online.TeamName";
    private const string BestComboKey = "BumperBeast.BestCombo.";

    private static OnlineService instance;
    private static string apiKey = "";
    private static string databaseUrl = "";
    private static string idToken;
    private static float tokenExpires;
    private static string refreshToken;
    private static bool signingIn;

    public static IOnlineStore Store { get; private set; }
    public static string PlayerId { get; private set; } = "";
    public static bool UsingFirebase => Store is FirebaseStore;
    // true while other players really share the data (Firebase, or someone on the same Wi-Fi)
    public static bool Together => Store != null && Store.Shared;
    private static string statusText = "starting...";
    public static string StatusText => Store is LanStore ? LanLink.Status : statusText;
    // the smoke test: a local store and nothing saved in PlayerPrefs
    public static bool TestMode { get; private set; }

    private static string teamCode = "";
    private static string teamName = "";
    public static string TeamCode => teamCode;
    public static string TeamName => teamName;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        Ensure();
    }

    static OnlineService Ensure()
    {
        if (instance == null)
        {
            GameObject root = new GameObject("OnlineService");
            DontDestroyOnLoad(root);
            instance = root.AddComponent<OnlineService>();
            instance.Setup();
        }
        return instance;
    }

    void Setup()
    {
        TextAsset config = Resources.Load<TextAsset>("OnlineConfig");
        Dictionary<string, object> values = config != null ? MiniJson.Object(MiniJson.Parse(config.text)) : null;
        apiKey = MiniJson.Text(values, "apiKey").Trim();
        databaseUrl = MiniJson.Text(values, "databaseUrl").Trim();
        teamCode = PlayerPrefs.GetString(TeamKey, "");
        teamName = PlayerPrefs.GetString(TeamNameKey, "");
        GameProgress.StageCompleted += OnStageCompleted;

        if (apiKey.Length > 0 && databaseUrl.StartsWith("https://"))
        {
            Store = new FirebaseStore(databaseUrl, () => idToken);
            statusText = "signing in...";
            StartCoroutine(SignIn());
        }
        else
        {
            UseLocal("local test mode: set up Firebase (OnlineConfig.json) to play with others");
#if !UNITY_WEBGL
            // no Firebase: play with everyone on the same Wi-Fi (not in batch runs like the smoke test)
            if (!Application.isBatchMode)
            {
                LanLink.Begin(PlayerId, System.IO.Path.Combine(Application.persistentDataPath, "same-wifi.json"));
                Store = new LanStore();
            }
#endif
        }
        ProfilePhoto.Changed += () => SubmitScores(null);
    }

    static void UseLocal(string status)
    {
        Store = new LocalStore();
        PlayerId = TestMode ? "test-player" : PlayerPrefs.GetString(UidKey, "");
        if (string.IsNullOrEmpty(PlayerId))
        {
            PlayerId = "local-" + Guid.NewGuid().ToString("N").Substring(0, 10);
            if (!TestMode)
                PlayerPrefs.SetString(UidKey, PlayerId);
        }
        statusText = status;
    }

    // the smoke test: a fresh local store, a fixed player, no team, nothing written to PlayerPrefs
    public static void StartTestMode()
    {
        Ensure();
        TestMode = true;
        teamCode = "";
        teamName = "";
        LanLink.Stop();
        UseLocal("test mode");
    }

    // the smoke test plays two devices: it swaps the store and the player between "PC" and "phone"
    public static void UseForTest(IOnlineStore store, string playerId, string team = "", string teamTitle = "")
    {
        TestMode = true;
        Store = store;
        PlayerId = playerId;
        teamCode = team;
        teamName = teamTitle;
    }

    void OnDestroy()
    {
        GameProgress.StageCompleted -= OnStageCompleted;
    }

    // --- signing in (Firebase anonymous accounts, over plain web requests) ---

    IEnumerator SignIn()
    {
        signingIn = true;
        refreshToken = PlayerPrefs.GetString(RefreshKey, "");
        string url;
        string body;
        if (refreshToken.Length > 0)
        {
            url = "https://securetoken.googleapis.com/v1/token?key=" + apiKey;
            body = MiniJson.Write(new Dictionary<string, object> { { "grant_type", "refresh_token" }, { "refresh_token", refreshToken } });
        }
        else
        {
            url = "https://identitytoolkit.googleapis.com/v1/accounts:signUp?key=" + apiKey;
            body = MiniJson.Write(new Dictionary<string, object> { { "returnSecureToken", true } });
        }
        using (UnityWebRequest request = new UnityWebRequest(url, "POST"))
        {
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            request.timeout = 12;
            yield return request.SendWebRequest();
            Dictionary<string, object> reply = MiniJson.Object(MiniJson.Parse(request.downloadHandler != null ? request.downloadHandler.text : ""));
            if (request.result != UnityWebRequest.Result.Success || reply == null)
            {
                // a dead refresh token: start a new account next time
                if (refreshToken.Length > 0 && request.responseCode == 400)
                    PlayerPrefs.DeleteKey(RefreshKey);
                statusText = "offline: can't reach the server";
                signingIn = false;
                yield break;
            }
            // the two answers name things differently
            idToken = MiniJson.Text(reply, "idToken", MiniJson.Text(reply, "id_token"));
            refreshToken = MiniJson.Text(reply, "refreshToken", MiniJson.Text(reply, "refresh_token"));
            PlayerId = MiniJson.Text(reply, "localId", MiniJson.Text(reply, "user_id"));
            long seconds = MiniJson.Number(reply, "expiresIn", MiniJson.Number(reply, "expires_in", 3600));
            tokenExpires = Time.realtimeSinceStartup + seconds - 120f;
            PlayerPrefs.SetString(RefreshKey, refreshToken);
            PlayerPrefs.SetString(UidKey, PlayerId);
            PlayerPrefs.Save();
            statusText = "online";
        }
        signingIn = false;
    }

    // waits until signed in (and renews the sign-in after an hour)
    static IEnumerator Ready()
    {
        if (!UsingFirebase)
            yield break;
        if ((string.IsNullOrEmpty(idToken) || Time.realtimeSinceStartup > tokenExpires) && !signingIn)
            instance.StartCoroutine(instance.SignIn());
        float giveUp = Time.realtimeSinceStartup + 15f;
        while (signingIn && Time.realtimeSinceStartup < giveUp)
            yield return null;
    }

    static bool CanWrite => !string.IsNullOrEmpty(PlayerId) && (!UsingFirebase || !string.IsNullOrEmpty(idToken));

    static void Run(IEnumerator routine)
    {
        Ensure().StartCoroutine(routine);
    }

    // --- leaderboards ---

    public static int BestCombo(GameDifficulty difficulty)
    {
        return PlayerPrefs.GetInt(BestComboKey + difficulty, 0);
    }

    void OnStageCompleted(int stage)
    {
        GameDifficulty difficulty = GameSettings.Difficulty;
        if (StageStats.BestCombo > BestCombo(difficulty) && !TestMode)
            PlayerPrefs.SetInt(BestComboKey + difficulty, StageStats.BestCombo);
        SubmitScores(null);
    }

    // stars first, then the best combo
    public static long Score(int stars, int combo)
    {
        return stars * 1000L + Mathf.Clamp(combo, 0, 999);
    }

    public static Dictionary<string, object> Me()
    {
        return new Dictionary<string, object>
        {
            { "name", GameSettings.PlayerName },
            { "avatar", GameSettings.ProfileAvatar },
            { "pic", ProfilePhoto.Version },
            { "team", teamName },
            { "at", DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm") }
        };
    }

    // --- profile photos: a small copy at pictures/<player>, fetched once per version ---

    private const string PicSentKey = "BumperBeast.Online.PicSent";

    static IEnumerator SendPhotoIfNew()
    {
        long version = ProfilePhoto.Version;
        string sent = PlayerPrefs.GetString(PicSentKey, "");
        string now = version + "@" + (UsingFirebase ? "firebase" : LanLink.HomeName);
        if (version == 0 || sent == now || TestMode)
            yield break;
        bool ok = false;
        Dictionary<string, object> picture = new Dictionary<string, object> { { "v", version }, { "img", ProfilePhoto.SmallBase64 } };
        yield return Store.Put("pictures/" + PlayerId, picture, result => ok = result);
        if (ok)
            PlayerPrefs.SetString(PicSentKey, now);
    }

    // another player's photo (done gets null if there is none)
    public static void FetchPicture(string playerId, long version, Action<Sprite> done)
    {
        if (string.IsNullOrEmpty(playerId) || version == 0)
        {
            done(null);
            return;
        }
        if (playerId == PlayerId && ProfilePhoto.InUse)
        {
            done(ProfilePhoto.Sprite);
            return;
        }
        Sprite known = ProfilePhoto.Cached(playerId, version);
        if (known != null)
        {
            done(known);
            return;
        }
        Run(FetchPictureRoutine(playerId, version, done));
    }

    static IEnumerator FetchPictureRoutine(string playerId, long version, Action<Sprite> done)
    {
        yield return Ready();
        object value = null;
        yield return Store.Get("pictures/" + playerId, result => value = result);
        Dictionary<string, object> picture = MiniJson.Object(value);
        done(picture != null ? ProfilePhoto.Remember(playerId, version, MiniJson.Text(picture, "img")) : null);
    }

    // puts this player's campaign on the leaderboard of the difficulty being played
    public static void SubmitScores(Action<bool> done)
    {
        Run(SubmitRoutine(GameSettings.Difficulty, done));
    }

    static IEnumerator SubmitRoutine(GameDifficulty difficulty, Action<bool> done)
    {
        yield return Ready();
        GameProgress progress = GameProgress.Instance;
        if (progress == null || !CanWrite)
        {
            done?.Invoke(false);
            yield break;
        }
        Dictionary<string, object> entry = Me();
        int stars = progress.StarsFor(difficulty);
        int combo = BestCombo(difficulty);
        entry["stars"] = stars;
        entry["cleared"] = Mathf.Min(progress.ClearedFor(difficulty), ChapterData.StageCount);
        entry["combo"] = combo;
        entry["score"] = Score(stars, combo);
        bool ok = false;
        yield return Store.Put("leaderboards/" + difficulty + "/" + PlayerId, entry, result => ok = result);
        yield return SendPhotoIfNew();
        done?.Invoke(ok);
    }

    public static void FetchLeaderboard(GameDifficulty difficulty, Action<List<Entry>> done)
    {
        Run(FetchLeaderboardRoutine(difficulty, done));
    }

    // every player on the board (up to 500), best first
    static IEnumerator FetchLeaderboardRoutine(GameDifficulty difficulty, Action<List<Entry>> done)
    {
        yield return Ready();
        List<Dictionary<string, object>> top = null;
        yield return Store.Top("leaderboards/" + difficulty, "score", 500, list => top = list);
        done(ToEntries(top));
    }

    static List<Entry> ToEntries(List<Dictionary<string, object>> rows)
    {
        List<Entry> entries = new List<Entry>();
        if (rows == null)
            return entries;
        foreach (Dictionary<string, object> row in rows)
        {
            entries.Add(new Entry
            {
                id = MiniJson.Text(row, "id"),
                name = MiniJson.Text(row, "name", "PLAYER"),
                team = MiniJson.Text(row, "team"),
                avatar = (int)MiniJson.Number(row, "avatar", -1),
                stars = (int)MiniJson.Number(row, "stars"),
                cleared = (int)MiniJson.Number(row, "cleared"),
                combo = (int)MiniJson.Number(row, "combo"),
                score = MiniJson.Number(row, "score"),
                damage = MiniJson.Number(row, "damage"),
                pic = MiniJson.Number(row, "pic")
            });
        }
        return entries;
    }

    // --- the World Raid ---

    public static RaidDay Today
    {
        get
        {
            int day = (int)Math.Floor((DateTime.UtcNow - new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalDays);
            int boss = ((day % Bosses.Length) + Bosses.Length) % Bosses.Length;
            return new RaidDay
            {
                id = day,
                boss = Bosses[boss],
                element = BossElements[boss],
                stage = (boss + 1) * ChapterData.StagesPerChapter,
                maxHealth = Math.Max(100, GameTuning.Get.raidWorldHealth)
            };
        }
    }

    // hours and minutes until the next boss
    public static string TimeLeftToday()
    {
        TimeSpan left = DateTime.UtcNow.Date.AddDays(1) - DateTime.UtcNow;
        return left.Hours + "h " + left.Minutes.ToString("00") + "m";
    }

    public static void FetchRaid(Action<RaidState> done)
    {
        Run(FetchRaidRoutine(done));
    }

    static IEnumerator FetchRaidRoutine(Action<RaidState> done)
    {
        yield return Ready();
        RaidState state = new RaidState();
        string raid = "raids/" + Today.id;
        object total = null;
        yield return Store.Get(raid + "/damage", value => total = value);
        state.total = total is double d ? (long)d : 0;
        object mine = null;
        if (!string.IsNullOrEmpty(PlayerId))
            yield return Store.Get(raid + "/players/" + PlayerId + "/damage", value => mine = value);
        state.mine = mine is double m ? (long)m : 0;
        List<Dictionary<string, object>> players = null, teams = null;
        yield return Store.Top(raid + "/players", "damage", 200, list => players = list);
        yield return Store.Top(raid + "/teams", "damage", 50, list => teams = list);
        state.players = ToEntries(players);
        state.teams = ToEntries(teams);
        foreach (Entry team in state.teams)
        {
            if (team.id == teamCode)
                state.teamTotal = team.damage;
        }
        done(state);
    }

    // adds this attempt's damage to today's boss (and to this player and their team)
    public static void SubmitRaidDamage(long damage, Action<bool> done)
    {
        Run(SubmitRaidRoutine(damage, done));
    }

    static IEnumerator SubmitRaidRoutine(long damage, Action<bool> done)
    {
        yield return Ready();
        if (!CanWrite || damage <= 0)
        {
            done?.Invoke(false);
            yield break;
        }
        string raid = "raids/" + Today.id;
        bool ok = true;
        yield return Store.Add(raid + "/damage", damage, result => ok &= result);
        yield return Store.Patch(raid + "/players/" + PlayerId, Me(), result => ok &= result);
        yield return Store.Add(raid + "/players/" + PlayerId + "/damage", damage, result => ok &= result);
        if (!string.IsNullOrEmpty(teamCode))
        {
            yield return Store.Patch(raid + "/teams/" + teamCode, new Dictionary<string, object> { { "name", teamName } }, result => ok &= result);
            yield return Store.Add(raid + "/teams/" + teamCode + "/damage", damage, result => ok &= result);
        }
        done?.Invoke(ok);
    }

    // --- teams ---

    public static void CreateTeam(string name, Action<string> done)
    {
        Run(CreateTeamRoutine(name, done));
    }

    static IEnumerator CreateTeamRoutine(string name, Action<string> done)
    {
        yield return Ready();
        if (!CanWrite)
        {
            done(null);
            yield break;
        }
        string clean = GameSettings.CleanName(name);
        // 5 letters people can read out loud (no 0/O or 1/I mix-ups)
        const string letters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        StringBuilder code = new StringBuilder();
        for (int i = 0; i < 5; i++)
            code.Append(letters[UnityEngine.Random.Range(0, letters.Length)]);
        Dictionary<string, object> team = new Dictionary<string, object>
        {
            { "name", clean }, { "owner", PlayerId },
            { "members", new Dictionary<string, object> { { PlayerId, GameSettings.PlayerName } } }
        };
        bool ok = false;
        yield return Store.Put("teams/" + code, team, result => ok = result);
        if (ok)
            SetTeam(code.ToString(), clean);
        done(ok ? code.ToString() : null);
    }

    public static void JoinTeam(string code, Action<bool> done)
    {
        Run(JoinTeamRoutine((code ?? "").Trim().ToUpperInvariant(), done));
    }

    static IEnumerator JoinTeamRoutine(string code, Action<bool> done)
    {
        yield return Ready();
        if (!CanWrite || code.Length != 5)
        {
            done(false);
            yield break;
        }
        object team = null;
        yield return Store.Get("teams/" + code, value => team = value);
        Dictionary<string, object> found = MiniJson.Object(team);
        if (found == null)
        {
            done(false);
            yield break;
        }
        bool ok = false;
        yield return Store.Put("teams/" + code + "/members/" + PlayerId, GameSettings.PlayerName, result => ok = result);
        if (ok)
            SetTeam(code, MiniJson.Text(found, "name", "TEAM"));
        done(ok);
    }

    public static void LeaveTeam()
    {
        if (teamCode.Length == 5 && CanWrite)
            Run(Store.Put("teams/" + teamCode + "/members/" + PlayerId, null, ok => { }));
        SetTeam("", "");
    }

    // the names of everyone in a team (done gets an empty list if it can't be read)
    public static void FetchTeamMembers(string code, Action<List<string>> done)
    {
        Run(FetchTeamMembersRoutine(code, done));
    }

    static IEnumerator FetchTeamMembersRoutine(string code, Action<List<string>> done)
    {
        yield return Ready();
        List<string> names = new List<string>();
        object members = null;
        if (!string.IsNullOrEmpty(code))
            yield return Store.Get("teams/" + code + "/members", value => members = value);
        Dictionary<string, object> all = MiniJson.Object(members);
        if (all != null)
        {
            foreach (KeyValuePair<string, object> pair in all)
            {
                if (pair.Value != null)
                    names.Add((pair.Key == PlayerId ? "you: " : "") + pair.Value);
            }
        }
        done(names);
    }

    static void SetTeam(string code, string name)
    {
        teamCode = code;
        teamName = name;
        if (TestMode)
            return;
        PlayerPrefs.SetString(TeamKey, code);
        PlayerPrefs.SetString(TeamNameKey, name);
        PlayerPrefs.Save();
    }
}
