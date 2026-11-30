using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

// SAME WI-FI play (used when Firebase isn't set up): every BUMPER BEASTS on the same Wi-Fi or phone
// hotspot shares one HOME device that keeps the leaderboards, the teams and the World Raid, so a phone
// and a PC can team up with no account. a computer is picked as the home first (it stays on), then the
// device that was there first. the others are GUESTS: they send the home their reads and writes.
// finding each other: UDP port 47779, short text lines BB2|WHO / BB2|HUB / BB2|YIELD.
// the data: TCP port 47780, one JSON line there and one back (LanServer, LanClient)
public class LanLink : MonoBehaviour
{
    public const int FindPort = 47779;
    public const int DataPort = 47780;
    private const string Tag = "BB2";
    private const string LastHomeKey = "BumperBeast.Lan.LastHome";

    public enum Role { Off, Searching, Home, Guest }

    public sealed class Peer
    {
        public string id, name;
        public IPEndPoint data;
        public int priority;
        public float seenAt;
    }

    private static LanLink instance;
    public static Role State { get; private set; } = Role.Off;
    // this device's own data (it's what everyone uses while this device is the home)
    public static LocalStore Data { get; private set; }
    private static Peer home;

    // the home we send everything to, or null when this device is the home
    public static IPEndPoint HomeEndPoint => State == Role.Guest && home != null ? home.data : null;
    public static string HomeName => home != null ? home.name : "";
    public static string MyAddress { get; private set; } = "";
    // true when someone else is really sharing the data with us
    public static bool Together => State == Role.Guest || (State == Role.Home && GuestCount > 0);
    public static int GuestCount => instance != null ? instance.CountGuests() : 0;

    // v1.9: party rooms and the open-party list only live in memory (they change many times a second)
    public static readonly LocalStore LiveData = new LocalStore();
    public static bool IsLivePath(string path)
    {
        string clean = (path ?? "").Trim('/');
        return clean == "live" || clean.StartsWith("live/") || clean == "lobby" || clean.StartsWith("lobby/");
    }
    public static LocalStore StoreFor(string path) => IsLivePath(path) ? LiveData : Data;
    // where a party's live line goes: the home device, or this device's own server while it is the home
    public static IPEndPoint LiveEndPoint => State == Role.Guest && home != null ? home.data
        : instance != null && instance.server != null ? new IPEndPoint(IPAddress.Loopback, instance.server.Port) : null;

    private string nodeId = "";
    private int priority;
    private Socket finder;
    private LanServer server;
    private float searchUntil, nextWho, nextHub, nextPing, nextSave, nextWhoAsHome;
    private int failures;
    private bool moving;
    private readonly Dictionary<string, float> guests = new Dictionary<string, float>();
    private readonly byte[] buffer = new byte[2048];
    private EndPoint anyone = new IPEndPoint(IPAddress.Any, 0);

    public static bool IsComputer => Application.platform == RuntimePlatform.WindowsPlayer ||
        Application.platform == RuntimePlatform.WindowsEditor || Application.platform == RuntimePlatform.OSXPlayer ||
        Application.platform == RuntimePlatform.OSXEditor || Application.platform == RuntimePlatform.LinuxPlayer;

    // starts looking for other players. file = where this device keeps its data between games
    public static void Begin(string playerId, string file)
    {
        if (instance != null)
            return;
        GameObject root = new GameObject("LanLink");
        DontDestroyOnLoad(root);
        instance = root.AddComponent<LanLink>();
        Data = new LocalStore(file);
        instance.nodeId = string.IsNullOrEmpty(playerId) ? Guid.NewGuid().ToString("N").Substring(0, 10) : playerId;
        instance.priority = IsComputer ? 2 : 1;
        instance.OpenFinder();
        instance.StartSearch();
    }

    public static void Stop()
    {
        if (instance != null)
            Destroy(instance.gameObject);
    }

    // SEARCH AGAIN in the TEAM tab
    public static void SearchAgain()
    {
        if (instance != null && State != Role.Home)
            instance.StartSearch();
        else if (instance != null)
            instance.SendWho();
    }

    // a PC's address typed in by hand (when the Wi-Fi blocks the search). done(true) once joined
    public static void ConnectTo(string address, Action<bool> done)
    {
        if (instance == null || !IPAddress.TryParse((address ?? "").Trim(), out IPAddress ip))
        {
            done?.Invoke(false);
            return;
        }
        instance.StartCoroutine(instance.ConnectRoutine(new IPEndPoint(ip, DataPort), done));
    }

    // the line shown at the top of the ONLINE card
    public static string Status
    {
        get
        {
            switch (State)
            {
                case Role.Searching: return "SAME WI-FI: looking for other players...";
                case Role.Guest: return "SAME WI-FI: playing with " + HomeName + "'s game";
                case Role.Home:
                    int count = GuestCount;
                    return count > 0
                        ? "SAME WI-FI: " + count + (count == 1 ? " other device" : " other devices") + " joined this one"
                        : "SAME WI-FI: waiting for others  (this device: " + MyAddress + ")";
                default: return "local test mode";
            }
        }
    }

    // a guest's request worked (or not). two misses in a row: look for a home again
    public static void Report(bool reached)
    {
        if (instance == null || State != Role.Guest)
            return;
        if (reached)
        {
            instance.failures = 0;
            if (home != null)
                home.seenAt = Time.unscaledTime;
            return;
        }
        if (++instance.failures >= 2)
            instance.StartSearch();
    }

    // --- finding each other ---

    void OpenFinder()
    {
        try
        {
            finder = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            finder.EnableBroadcast = true;
            finder.Blocking = false;
            finder.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            finder.Bind(new IPEndPoint(IPAddress.Any, FindPort));
            // on Windows a message to a phone that left makes the next read fail: turn that off
            if (Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor)
            {
                try { finder.IOControl(-1744830452, new byte[] { 0 }, null); }
                catch (Exception) { }
            }
        }
        catch (Exception error)
        {
            finder = null;
            Debug.LogWarning("Same Wi-Fi play: can't listen on port " + FindPort + " (" + error.Message + ")");
        }
        MyAddress = AdminLink.LocalAddress();
    }

    void StartSearch()
    {
        StopServer();
        State = Role.Searching;
        home = null;
        failures = 0;
        searchUntil = Time.unscaledTime + 2.5f;
        nextWho = 0f;
        // the home we used last time gets asked directly too (some Wi-Fi drops the shouting)
        string last = PlayerPrefs.GetString(LastHomeKey, "");
        if (IPAddress.TryParse(last, out IPAddress lastHome) && last != MyAddress)
            StartCoroutine(ConnectRoutine(new IPEndPoint(lastHome, DataPort), null, true));
    }

    void SendWho()
    {
        Broadcast("WHO|" + nodeId + "|" + priority);
    }

    string HubLine(string kind)
    {
        int port = server != null ? server.Port : DataPort;
        return kind + "|" + nodeId + "|" + port + "|" + priority + "|" + Clean(DeviceName());
    }

    void Update()
    {
        if (finder == null)
            return;
        Receive();
        float now = Time.unscaledTime;
        switch (State)
        {
            case Role.Searching:
                if (now >= nextWho)
                {
                    nextWho = now + 0.7f;
                    SendWho();
                }
                if (now >= searchUntil && !moving)
                    BecomeHome();
                break;
            case Role.Home:
                if (now >= nextHub)
                {
                    nextHub = now + 2f;
                    Broadcast(HubLine("HUB"));
                }
                // now and then ask too, so other homes answer us directly (when broadcasts don't reach us)
                if (now >= nextWhoAsHome)
                {
                    nextWhoAsHome = now + 6f;
                    SendWho();
                }
                if (now >= nextSave)
                {
                    nextSave = now + 3f;
                    Data.SaveIfChanged();
                }
                break;
            case Role.Guest:
                if (now >= nextPing && !moving && home != null)
                {
                    nextPing = now + 4f;
                    StartCoroutine(Ping(home));
                }
                break;
        }
    }

    void Receive()
    {
        try
        {
            int guard = 0;
            while (finder.Available > 0 && guard++ < 32)
            {
                EndPoint from = anyone;
                int length = finder.ReceiveFrom(buffer, ref from);
                string[] parts = Encoding.UTF8.GetString(buffer, 0, length).Split('|');
                if (parts.Length < 3 || parts[0] != Tag || parts[2] == nodeId)
                    continue;
                OnMessage(parts, (IPEndPoint)from);
            }
        }
        catch (SocketException)
        {
        }
        catch (ObjectDisposedException)
        {
            finder = null;
        }
    }

    void OnMessage(string[] parts, IPEndPoint from)
    {
        if (parts[1] == "WHO")
        {
            if (State == Role.Home)
                SendTo(new IPEndPoint(from.Address, FindPort), HubLine("HUB"));
            return;
        }
        if ((parts[1] != "HUB" && parts[1] != "YIELD") || parts.Length < 6 ||
            !int.TryParse(parts[3], out int port) || !int.TryParse(parts[4], out int theirPriority))
            return;
        Peer peer = new Peer
        {
            id = parts[2],
            data = new IPEndPoint(from.Address, port),
            priority = theirPriority,
            name = parts[5],
            seenAt = Time.unscaledTime
        };
        OnHomeFound(peer);
    }

    // is that device a better home than this one? (a computer first, then the smaller id)
    bool Beats(Peer peer, int myPriority, string myId)
    {
        return peer.priority > myPriority || (peer.priority == myPriority && string.CompareOrdinal(peer.id, myId) < 0);
    }

    void OnHomeFound(Peer peer)
    {
        if (moving)
            return;
        switch (State)
        {
            case Role.Searching:
                // one is already there: use it (and hand it anything this device kept from being a home
                // before), unless this device is a computer and it's a phone
                if (peer.priority >= priority)
                    StartCoroutine(MoveTo(peer));
                else
                {
                    BecomeHome();
                    SendTo(new IPEndPoint(peer.data.Address, FindPort), HubLine("YIELD"));
                }
                break;
            case Role.Home:
                if (Beats(peer, priority, nodeId))
                    StartCoroutine(MoveTo(peer));
                else
                    SendTo(new IPEndPoint(peer.data.Address, FindPort), HubLine("YIELD"));
                break;
            case Role.Guest:
                if (home != null && peer.id == home.id)
                {
                    home.seenAt = Time.unscaledTime;
                    home.data = peer.data;
                }
                else if (home == null || Beats(peer, home.priority, home.id))
                    JoinHome(peer);
                break;
        }
    }

    void BecomeHome()
    {
        if (server == null)
        {
            server = new LanServer(Data, () => DeviceName(), nodeId, priority);
            if (!server.Start(DataPort))
            {
                server = null;
                Debug.LogWarning("Same Wi-Fi play: can't open the data port");
            }
        }
        State = Role.Home;
        home = null;
        nextHub = 0f;
        nextWhoAsHome = Time.unscaledTime + 3f;
        Debug.Log("Same Wi-Fi play: this device is the home (" + MyAddress + ", data port " + (server != null ? server.Port : 0) + ")");
    }

    void JoinHome(Peer peer)
    {
        StopServer();
        home = peer;
        State = Role.Guest;
        failures = 0;
        nextPing = Time.unscaledTime + 4f;
        PlayerPrefs.SetString(LastHomeKey, peer.data.Address.ToString());
        Debug.Log("Same Wi-Fi play: joined " + peer.name + " at " + peer.data);
    }

    // this device was a home, but a better one is here: hand it our data, then use it
    IEnumerator MoveTo(Peer peer)
    {
        moving = true;
        StopServer();
        Dictionary<string, object> mine = MiniJson.Object(Data.GetNow(""));
        bool handed = true;
        if (mine != null && mine.Count > 0)
        {
            Dictionary<string, object> reply = null;
            yield return LanClient.Ask(peer.data, new Dictionary<string, object> { { "op", "merge" }, { "value", mine } }, r => reply = r);
            handed = LanClient.Ok(reply);
        }
        if (handed)
        {
            Data.TakeAll();
            Data.SaveIfChanged();
            JoinHome(peer);
        }
        else
        {
            // couldn't reach it: stay the home
            BecomeHome();
        }
        moving = false;
    }

    IEnumerator Ping(Peer target)
    {
        Dictionary<string, object> reply = null;
        yield return LanClient.Ask(target.data, new Dictionary<string, object> { { "op", "ping" } }, r => reply = r);
        if (target != home)
            yield break;
        if (LanClient.Ok(reply))
            home.name = MiniJson.Text(reply, "name", home.name);
        Report(LanClient.Ok(reply));
    }

    // asks a device straight away (an address typed in, or last time's home)
    IEnumerator ConnectRoutine(IPEndPoint address, Action<bool> done, bool quiet = false)
    {
        Dictionary<string, object> reply = null;
        yield return LanClient.Ask(address, new Dictionary<string, object> { { "op", "ping" } }, r => reply = r);
        if (!LanClient.Ok(reply) || MiniJson.Text(reply, "id") == nodeId)
        {
            done?.Invoke(false);
            yield break;
        }
        Peer peer = new Peer
        {
            id = MiniJson.Text(reply, "id", "?"),
            name = MiniJson.Text(reply, "name", address.Address.ToString()),
            priority = (int)MiniJson.Number(reply, "priority", 1),
            data = address,
            seenAt = Time.unscaledTime
        };
        if (quiet)
        {
            // last time's home: join it only if we're still looking
            if (State == Role.Searching)
                OnHomeFound(peer);
        }
        else if (State == Role.Home || State == Role.Searching)
        {
            // typed in by hand: always join that one (with anything this device kept as a home)
            yield return MoveTo(peer);
        }
        else
            JoinHome(peer);
        done?.Invoke(State == Role.Guest && home == peer);
    }

    void StopServer()
    {
        if (server == null)
            return;
        server.Stop();
        server = null;
        Data.SaveIfChanged();
    }

    int CountGuests()
    {
        if (server == null)
            return 0;
        int count = 0;
        foreach (KeyValuePair<string, DateTime> pair in server.Guests())
        {
            if ((DateTime.UtcNow - pair.Value).TotalSeconds < 30)
                count++;
        }
        return count;
    }

    // --- small helpers ---

    void Broadcast(string message)
    {
        List<IPAddress> targets = new List<IPAddress> { IPAddress.Broadcast, IPAddress.Loopback };
        if (IPAddress.TryParse(MyAddress, out IPAddress local) && !IPAddress.IsLoopback(local))
        {
            byte[] bytes = local.GetAddressBytes();
            bytes[3] = 255;
            targets.Add(new IPAddress(bytes));
        }
        foreach (IPAddress address in targets)
            SendTo(new IPEndPoint(address, FindPort), message);
    }

    void SendTo(EndPoint to, string message)
    {
        if (finder == null)
            return;
        try
        {
            byte[] data = Encoding.UTF8.GetBytes(Tag + "|" + message);
            finder.SendTo(data, to);
        }
        catch (SocketException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }

    static string Clean(string text)
    {
        return (text ?? "").Replace('|', '/');
    }

    // the name other players see: the player's name, then the device
    static string DeviceName()
    {
        string device = SystemInfo.deviceModel;
        if (string.IsNullOrEmpty(device) || device == SystemInfo.unsupportedIdentifier)
            device = IsComputer ? "PC" : "Phone";
        return GameSettings.PlayerName + " (" + device + ")";
    }

    // the phone is going to the background: keep what we have
    void OnApplicationPause(bool paused)
    {
        if (paused && Data != null)
            Data.SaveIfChanged();
    }

    void OnDestroy()
    {
        StopServer();
        if (Data != null)
            Data.SaveIfChanged();
        if (finder != null)
            finder.Close();
        finder = null;
        if (instance == this)
        {
            instance = null;
            State = Role.Off;
            home = null;
        }
    }
}

// the home's server: one JSON line in ({"op":"get","path":...}), one JSON line out ({"ok":true,"value":...}).
// it runs on its own thread, the data (LocalStore) has its own lock
public class LanServer
{
    private readonly LocalStore data;
    private readonly Func<string> nameOf;
    private string name = "";
    private TcpListener listener;
    private volatile bool running;
    private readonly Dictionary<string, DateTime> guests = new Dictionary<string, DateTime>();
    private readonly string id;
    private readonly int priority;
    // v1.9: the party rooms' live lines
    private readonly LiveHub hub = new LiveHub(LanLink.LiveData);

    public int Port { get; private set; }

    public LanServer(LocalStore data, Func<string> nameOf, string id = "", int priority = 0)
    {
        this.data = data;
        this.nameOf = nameOf;
        this.id = id;
        this.priority = priority;
    }

    public bool Start(int port)
    {
        // the name is read here, on the main thread (Unity's settings can't be read from the server thread)
        name = nameOf != null ? nameOf() : "";
        foreach (int tryPort in new[] { port, 0 })
        {
            try
            {
                listener = new TcpListener(IPAddress.Any, tryPort);
                listener.Start();
                Port = ((IPEndPoint)listener.LocalEndpoint).Port;
                running = true;
                Thread thread = new Thread(Serve) { IsBackground = true, Name = "BumperBeasts same Wi-Fi" };
                thread.Start();
                return true;
            }
            catch (Exception)
            {
                listener = null;
            }
        }
        return false;
    }

    public void Stop()
    {
        running = false;
        try
        {
            if (listener != null)
                listener.Stop();
        }
        catch (Exception)
        {
        }
        listener = null;
    }

    // who asked something lately (address -> when)
    public List<KeyValuePair<string, DateTime>> Guests()
    {
        lock (guests)
            return new List<KeyValuePair<string, DateTime>>(guests);
    }

    void Serve()
    {
        TcpListener mine = listener;
        while (running && mine != null)
        {
            TcpClient client;
            try
            {
                client = mine.AcceptTcpClient();
            }
            catch (Exception)
            {
                if (!running)
                    return;
                Thread.Sleep(50);
                continue;
            }
            bool keep = false;
            try
            {
                client.ReceiveTimeout = 5000;
                client.SendTimeout = 5000;
                NetworkStream stream = client.GetStream();
                string question = ReadLine(stream, 16 * 1024 * 1024);
                if (client.Client.RemoteEndPoint is IPEndPoint from && !IPAddress.IsLoopback(from.Address))
                {
                    lock (guests)
                        guests[from.Address.ToString()] = DateTime.UtcNow;
                }
                // v1.9: a party room's live line stays open (LiveHub looks after it on its own threads)
                if (MiniJson.Text(MiniJson.Object(MiniJson.Parse(question)), "op") == "live")
                {
                    keep = hub.Join(client, question);
                }
                else
                {
                    byte[] answer = Encoding.UTF8.GetBytes(Answer(question) + "\n");
                    stream.Write(answer, 0, answer.Length);
                }
            }
            catch (Exception)
            {
                // a guest left halfway: next one
            }
            if (!keep)
            {
                try
                {
                    client.Close();
                }
                catch (Exception)
                {
                }
            }
        }
    }

    public static string ReadLine(Stream stream, int limit)
    {
        MemoryStream bytes = new MemoryStream();
        byte[] chunk = new byte[16384];
        while (bytes.Length < limit)
        {
            int read = stream.Read(chunk, 0, chunk.Length);
            if (read <= 0)
                break;
            int newline = Array.IndexOf(chunk, (byte)'\n', 0, read);
            if (newline >= 0)
            {
                bytes.Write(chunk, 0, newline);
                break;
            }
            bytes.Write(chunk, 0, read);
        }
        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    string Answer(string question)
    {
        Dictionary<string, object> ask = MiniJson.Object(MiniJson.Parse(question));
        Dictionary<string, object> reply = new Dictionary<string, object> { { "ok", ask != null } };
        if (ask == null)
            return MiniJson.Write(reply);
        string path = MiniJson.Text(ask, "path");
        ask.TryGetValue("value", out object value);
        // party rooms and the open-party list stay in memory, everything else is the saved data
        LocalStore store = LanLink.IsLivePath(path) ? LanLink.LiveData : data;
        switch (MiniJson.Text(ask, "op"))
        {
            case "get": reply["value"] = store.GetNow(path); break;
            case "put": store.PutNow(path, value); break;
            case "patch": store.PatchNow(path, MiniJson.Object(value) ?? new Dictionary<string, object>()); break;
            case "add": store.AddNow(path, MiniJson.Number(ask, "amount")); break;
            case "top": reply["value"] = store.TopNow(path, MiniJson.Text(ask, "orderBy"), (int)MiniJson.Number(ask, "count", 100)); break;
            case "merge": data.MergeNow(MiniJson.Object(value)); break;
            case "ping":
                reply["name"] = name;
                reply["id"] = id;
                reply["priority"] = priority;
                break;
            default: reply["ok"] = false; break;
        }
        return MiniJson.Write(reply);
    }
}

// a guest's questions to the home, each on a worker thread so the game never stutters
public static class LanClient
{
    public static IEnumerator Ask(IPEndPoint home, Dictionary<string, object> question, Action<Dictionary<string, object>> done)
    {
        string json = MiniJson.Write(question);
        Task<string> task = Task.Run(() => Send(home, json));
        float giveUp = Time.realtimeSinceStartup + 8f;
        while (!task.IsCompleted && Time.realtimeSinceStartup < giveUp)
            yield return null;
        string answer = task.IsCompleted && !task.IsFaulted && !task.IsCanceled ? task.Result : null;
        done(MiniJson.Object(MiniJson.Parse(answer)));
    }

    static string Send(IPEndPoint home, string json)
    {
        using (TcpClient client = new TcpClient())
        {
            IAsyncResult connecting = client.BeginConnect(home.Address, home.Port, null, null);
            if (!connecting.AsyncWaitHandle.WaitOne(3000))
                return null;
            client.EndConnect(connecting);
            client.ReceiveTimeout = 6000;
            client.SendTimeout = 6000;
            NetworkStream stream = client.GetStream();
            byte[] bytes = Encoding.UTF8.GetBytes(json + "\n");
            stream.Write(bytes, 0, bytes.Length);
            return LanServer.ReadLine(stream, 16 * 1024 * 1024);
        }
    }

    public static bool Ok(Dictionary<string, object> reply)
    {
        return reply != null && reply.TryGetValue("ok", out object ok) && ok is bool yes && yes;
    }
}

// the store OnlineService uses without Firebase: this device's own data while it is the home (or alone),
// otherwise the home's data over the Wi-Fi
public class LanStore : IOnlineStore
{
    // the smoke test points a store at its own home server; the game leaves it empty (LanLink decides)
    private readonly IPEndPoint fixedHome;

    public LanStore(IPEndPoint fixedHome = null)
    {
        this.fixedHome = fixedHome;
    }

    public bool Shared => fixedHome != null || LanLink.Together;
    IPEndPoint Home => fixedHome ?? LanLink.HomeEndPoint;

    static Dictionary<string, object> Question(string op, string path)
    {
        return new Dictionary<string, object> { { "op", op }, { "path", path } };
    }

    // sends a question to the home (or answers it here) and hands back the reply
    IEnumerator Ask(Dictionary<string, object> question, Action<Dictionary<string, object>> done)
    {
        IPEndPoint home = Home;
        if (home == null)
        {
            done(null);
            yield break;
        }
        Dictionary<string, object> reply = null;
        yield return LanClient.Ask(home, question, r => reply = r);
        if (fixedHome == null)
            LanLink.Report(reply != null);
        done(reply);
    }

    public IEnumerator Get(string path, Action<object> done)
    {
        if (Home == null)
        {
            done(LanLink.StoreFor(path).GetNow(path));
            yield break;
        }
        Dictionary<string, object> reply = null;
        yield return Ask(Question("get", path), r => reply = r);
        done(reply != null && reply.TryGetValue("value", out object value) ? value : null);
    }

    public IEnumerator Put(string path, object value, Action<bool> done)
    {
        if (Home == null)
        {
            LanLink.StoreFor(path).PutNow(path, value);
            done(true);
            yield break;
        }
        Dictionary<string, object> question = Question("put", path);
        question["value"] = value;
        Dictionary<string, object> reply = null;
        yield return Ask(question, r => reply = r);
        done(LanClient.Ok(reply));
    }

    public IEnumerator Patch(string path, Dictionary<string, object> values, Action<bool> done)
    {
        if (Home == null)
        {
            LanLink.StoreFor(path).PatchNow(path, values);
            done(true);
            yield break;
        }
        Dictionary<string, object> question = Question("patch", path);
        question["value"] = values;
        Dictionary<string, object> reply = null;
        yield return Ask(question, r => reply = r);
        done(LanClient.Ok(reply));
    }

    public IEnumerator Add(string path, long amount, Action<bool> done)
    {
        if (Home == null)
        {
            LanLink.StoreFor(path).AddNow(path, amount);
            done(true);
            yield break;
        }
        Dictionary<string, object> question = Question("add", path);
        question["amount"] = amount;
        Dictionary<string, object> reply = null;
        yield return Ask(question, r => reply = r);
        done(LanClient.Ok(reply));
    }

    public IEnumerator Top(string path, string orderBy, int count, Action<List<Dictionary<string, object>>> done)
    {
        if (Home == null)
        {
            done(LanLink.StoreFor(path).TopNow(path, orderBy, count));
            yield break;
        }
        Dictionary<string, object> question = Question("top", path);
        question["orderBy"] = orderBy;
        question["count"] = count;
        Dictionary<string, object> reply = null;
        yield return Ask(question, r => reply = r);
        List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
        if (reply != null && reply.TryGetValue("value", out object value) && value is List<object> rows)
        {
            foreach (object row in rows)
            {
                Dictionary<string, object> entry = MiniJson.Object(row);
                if (entry != null)
                    list.Add(entry);
            }
        }
        done(list);
    }
}
