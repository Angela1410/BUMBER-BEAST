using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;

// v1.9 party raids: a live line to one party room (a small branch of the online data, "live/<code>").
// every change anyone in the party makes comes down this line a moment later, so friends see each
// other aim and launch. two kinds:
// FirebaseLive  over the internet (Firebase sends changes as a stream, no SDK needed)
// LanLive       over the same Wi-Fi, through the home device (LiveHub keeps the rooms in memory)
public interface ILiveLink
{
    // true once the first full copy of the room has arrived
    bool Connected { get; }
    // changed(path, data, patch): path "" = the whole room, "s/<id>" = one player's part...
    // reconnected: the line came back after a drop (send your own parts again)
    void Open(Action<string, object, bool> changed, Action reconnected);
    void Put(string path, object value);
    void Patch(string path, Dictionary<string, object> values);
    // call every frame (hands what arrived over to the game, on the main thread)
    void Tick();
    void Close();
}

// this device's copy of the room, kept up to date by the changes that come in
public class LiveTree
{
    public Dictionary<string, object> Root { get; private set; } = new Dictionary<string, object>();

    static string[] Split(string path)
    {
        return (path ?? "").Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
    }

    public void Clear()
    {
        Root = new Dictionary<string, object>();
    }

    public void Apply(string path, object data, bool patch)
    {
        string[] parts = Split(path);
        if (parts.Length == 0 && !patch)
        {
            Root = MiniJson.Object(data) ?? new Dictionary<string, object>();
            return;
        }
        Dictionary<string, object> node = Root;
        int last = patch ? parts.Length : parts.Length - 1;
        for (int i = 0; i < last; i++)
        {
            if (!node.TryGetValue(parts[i], out object next) || !(next is Dictionary<string, object> child))
            {
                if (data == null)
                    return;
                child = new Dictionary<string, object>();
                node[parts[i]] = child;
            }
            node = child;
        }
        if (patch)
        {
            Dictionary<string, object> values = MiniJson.Object(data);
            if (values == null)
                return;
            foreach (KeyValuePair<string, object> pair in values)
                Set(node, pair.Key, pair.Value);
        }
        else
        {
            Set(node, parts[parts.Length - 1], data);
        }
    }

    static void Set(Dictionary<string, object> node, string key, object value)
    {
        if (value == null)
            node.Remove(key);
        else
            node[key] = value;
    }

    public object Get(string path)
    {
        object node = Root;
        foreach (string part in Split(path))
        {
            if (!(node is Dictionary<string, object> dict) || !dict.TryGetValue(part, out node))
                return null;
        }
        return node;
    }

    public Dictionary<string, object> Node(string path)
    {
        return MiniJson.Object(Get(path));
    }
}

// --- over the internet: Firebase's event stream ---
public class FirebaseLive : ILiveLink
{
    sealed class Op
    {
        public bool patch;
        public object value;
    }

    private readonly FirebaseStore store;
    private readonly string room;
    private readonly MonoBehaviour runner;
    private Action<string, object, bool> changed;
    private Action reconnected;
    private bool closed;
    private bool everConnected;
    private UnityWebRequest stream;
    private float lastHeardAt;
    private readonly Dictionary<string, Op> waiting = new Dictionary<string, Op>();
    private readonly HashSet<string> sending = new HashSet<string>();
    private readonly Queue<KeyValuePair<string, string>> events = new Queue<KeyValuePair<string, string>>();

    public bool Connected { get; private set; }

    public FirebaseLive(FirebaseStore store, string room, MonoBehaviour runner)
    {
        this.store = store;
        this.room = room.Trim('/');
        this.runner = runner;
    }

    public void Open(Action<string, object, bool> changedCallback, Action reconnectedCallback)
    {
        changed = changedCallback;
        reconnected = reconnectedCallback;
        runner.StartCoroutine(Listen());
    }

    IEnumerator Listen()
    {
        while (!closed)
        {
            stream = new UnityWebRequest(store.Url(room), "GET");
            stream.downloadHandler = new StreamReader(this);
            stream.SetRequestHeader("Accept", "text/event-stream");
            stream.timeout = 0;
            lastHeardAt = Time.realtimeSinceStartup;
            stream.SendWebRequest();
            // Firebase says "keep-alive" every 30 s: if it goes quiet for longer, start again
            while (!closed && !stream.isDone && Time.realtimeSinceStartup - lastHeardAt < 75f)
                yield return null;
            Connected = false;
            UnityWebRequest finished = stream;
            stream = null;
            try
            {
                if (!finished.isDone)
                    finished.Abort();
                finished.Dispose();
            }
            catch (Exception)
            {
            }
            if (closed)
                yield break;
            yield return new WaitForSecondsRealtime(2f);
        }
    }

    // called by the download handler (main thread): one event = a name and its data line
    void Heard(string name, string data)
    {
        lastHeardAt = Time.realtimeSinceStartup;
        events.Enqueue(new KeyValuePair<string, string>(name, data));
    }

    public void Tick()
    {
        while (events.Count > 0 && !closed)
        {
            KeyValuePair<string, string> item = events.Dequeue();
            if (item.Key == "put" || item.Key == "patch")
            {
                Dictionary<string, object> json = MiniJson.Object(MiniJson.Parse(item.Value));
                if (json == null)
                    continue;
                json.TryGetValue("data", out object value);
                bool first = !Connected;
                Connected = true;
                changed?.Invoke(MiniJson.Text(json, "path"), value, item.Key == "patch");
                if (first && everConnected)
                    reconnected?.Invoke();
                everConnected = true;
            }
            else if (item.Key == "auth_revoked" || item.Key == "cancel")
            {
                // the sign-in ran out (after an hour) or the rules said no: open the line again
                if (stream != null && !stream.isDone)
                    stream.Abort();
            }
        }
    }

    public void Put(string path, object value)
    {
        Queue(path, new Op { patch = false, value = value });
    }

    public void Patch(string path, Dictionary<string, object> values)
    {
        if (waiting.TryGetValue(path, out Op pending) && pending.value is Dictionary<string, object> before)
        {
            // still waiting to send: just add these values to it
            foreach (KeyValuePair<string, object> pair in values)
                before[pair.Key] = pair.Value;
            return;
        }
        Queue(path, new Op { patch = true, value = new Dictionary<string, object>(values) });
    }

    // one write per path at a time; a newer one waits and replaces anything older still waiting
    void Queue(string path, Op op)
    {
        if (closed)
            return;
        waiting[path] = op;
        if (!sending.Contains(path))
            runner.StartCoroutine(Send(path));
    }

    IEnumerator Send(string path)
    {
        sending.Add(path);
        // keeps going after Close, so the last writes (leaving the party) still arrive
        while (waiting.TryGetValue(path, out Op op))
        {
            waiting.Remove(path);
            string url = store.Url(room + (path.Length > 0 ? "/" + path : ""), "print=silent");
            using (UnityWebRequest request = new UnityWebRequest(url, op.patch ? "PATCH" : "PUT"))
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(MiniJson.Write(op.value)));
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.timeout = 10;
                yield return request.SendWebRequest();
            }
        }
        sending.Remove(path);
    }

    public void Close()
    {
        closed = true;
        Connected = false;
        if (stream != null && !stream.isDone)
            stream.Abort();
    }

    // reads the event stream as it arrives: "event: put" / "data: {...}" / an empty line
    sealed class StreamReader : DownloadHandlerScript
    {
        private readonly FirebaseLive owner;
        private readonly Decoder decoder = Encoding.UTF8.GetDecoder();
        private readonly char[] chars = new char[16500];
        private readonly StringBuilder line = new StringBuilder();
        private readonly StringBuilder data = new StringBuilder();
        private string name = "";

        public StreamReader(FirebaseLive owner) : base(new byte[16384])
        {
            this.owner = owner;
        }

        protected override bool ReceiveData(byte[] bytes, int length)
        {
            if (bytes == null || length <= 0)
                return true;
            int count = decoder.GetChars(bytes, 0, length, chars, 0);
            for (int i = 0; i < count; i++)
            {
                char c = chars[i];
                if (c == '\n')
                {
                    Line(line.ToString());
                    line.Length = 0;
                }
                else if (c != '\r')
                {
                    line.Append(c);
                }
            }
            return true;
        }

        void Line(string text)
        {
            if (text.Length == 0)
            {
                if (name.Length > 0)
                    owner.Heard(name, data.ToString());
                name = "";
                data.Length = 0;
                return;
            }
            if (text.StartsWith("event:"))
                name = text.Substring(6).Trim();
            else if (text.StartsWith("data:"))
            {
                if (data.Length > 0)
                    data.Append('\n');
                data.Append(text.Substring(5).Trim());
            }
        }
    }
}

// reads one line at a time from a stream that stays open (keeps what came after the newline)
public sealed class LineReader
{
    private readonly Stream stream;
    private readonly byte[] chunk = new byte[16384];
    private readonly MemoryStream pending = new MemoryStream();

    public LineReader(Stream stream)
    {
        this.stream = stream;
    }

    // null when the other side closed
    public string ReadLine(int limit = 4 * 1024 * 1024)
    {
        while (true)
        {
            byte[] have = pending.GetBuffer();
            int length = (int)pending.Length;
            int newline = Array.IndexOf(have, (byte)'\n', 0, length);
            if (newline >= 0)
            {
                string text = Encoding.UTF8.GetString(have, 0, newline);
                byte[] rest = new byte[length - newline - 1];
                Buffer.BlockCopy(have, newline + 1, rest, 0, rest.Length);
                pending.SetLength(0);
                pending.Write(rest, 0, rest.Length);
                return text;
            }
            if (length > limit)
                return null;
            int read = stream.Read(chunk, 0, chunk.Length);
            if (read <= 0)
                return null;
            pending.Write(chunk, 0, read);
        }
    }
}

// --- over the same Wi-Fi: a line that stays open to the home device ---
public class LanLive : ILiveLink
{
    private readonly Func<IPEndPoint> where;
    private readonly string room;
    private readonly ConcurrentQueue<string> inbox = new ConcurrentQueue<string>();
    private readonly ConcurrentQueue<string> outbox = new ConcurrentQueue<string>();
    private readonly AutoResetEvent wake = new AutoResetEvent(false);
    private readonly object sendGate = new object();
    private Action<string, object, bool> changed;
    private Action reconnected;
    private volatile bool closed;
    private volatile bool snapshotIn;
    private volatile int session;
    private int handedSession = -1;
    private bool everConnected;
    private NetworkStream current;

    public bool Connected { get; private set; }

    // where = the home device right now (it can change while you play)
    public LanLive(Func<IPEndPoint> where, string room)
    {
        this.where = where;
        this.room = room.Trim('/');
    }

    public void Open(Action<string, object, bool> changedCallback, Action reconnectedCallback)
    {
        changed = changedCallback;
        reconnected = reconnectedCallback;
        new Thread(Run) { IsBackground = true, Name = "BumperBeasts party (read)" }.Start();
        new Thread(Write) { IsBackground = true, Name = "BumperBeasts party (send)" }.Start();
    }

    void Run()
    {
        while (!closed)
        {
            IPEndPoint home = null;
            try
            {
                home = where();
            }
            catch (Exception)
            {
            }
            if (home == null)
            {
                Thread.Sleep(800);
                continue;
            }
            try
            {
                using (TcpClient client = new TcpClient())
                {
                    client.NoDelay = true;
                    IAsyncResult connecting = client.BeginConnect(home.Address, home.Port, null, null);
                    if (connecting.AsyncWaitHandle.WaitOne(3000))
                    {
                        client.EndConnect(connecting);
                        client.ReceiveTimeout = 30000;
                        client.SendTimeout = 4000;
                        NetworkStream stream = client.GetStream();
                        byte[] hello = Encoding.UTF8.GetBytes(MiniJson.Write(new Dictionary<string, object> { { "op", "live" }, { "path", room } }) + "\n");
                        stream.Write(hello, 0, hello.Length);
                        LineReader reader = new LineReader(stream);
                        string first = reader.ReadLine();
                        if (first != null)
                        {
                            inbox.Enqueue(first);
                            session++;
                            lock (sendGate)
                                current = stream;
                            snapshotIn = true;
                            wake.Set();
                            while (!closed)
                            {
                                string next = reader.ReadLine();
                                if (next == null)
                                    break;
                                inbox.Enqueue(next);
                            }
                        }
                    }
                }
            }
            catch (Exception)
            {
                // the home went away or the Wi-Fi dropped: try again in a moment
            }
            lock (sendGate)
                current = null;
            snapshotIn = false;
            inbox.Enqueue("{\"event\":\"lost\"}");
            if (!closed)
                Thread.Sleep(1500);
        }
    }

    void Write()
    {
        DateTime lastSent = DateTime.UtcNow;
        while (!closed)
        {
            wake.WaitOne(1000);
            if (!snapshotIn)
                continue;
            while (outbox.TryDequeue(out string line))
            {
                if (!SendNow(line))
                    break;
                lastSent = DateTime.UtcNow;
            }
            // a ping now and then so the home knows we are still here
            if ((DateTime.UtcNow - lastSent).TotalSeconds > 8 && SendNow("{\"op\":\"ping\"}"))
                lastSent = DateTime.UtcNow;
        }
    }

    bool SendNow(string line)
    {
        lock (sendGate)
        {
            if (current == null)
                return false;
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
                current.Write(bytes, 0, bytes.Length);
                return true;
            }
            catch (Exception)
            {
                current = null;
                return false;
            }
        }
    }

    public void Tick()
    {
        while (!closed && inbox.TryDequeue(out string line))
        {
            Dictionary<string, object> message = MiniJson.Object(MiniJson.Parse(line));
            if (message == null)
                continue;
            string kind = MiniJson.Text(message, "event");
            if (kind == "lost")
            {
                Connected = false;
                continue;
            }
            if (kind != "put" && kind != "patch")
                continue;
            message.TryGetValue("data", out object value);
            bool first = !Connected || handedSession != session;
            handedSession = session;
            Connected = true;
            changed?.Invoke(MiniJson.Text(message, "path"), value, kind == "patch");
            if (first && everConnected)
                reconnected?.Invoke();
            everConnected = true;
        }
    }

    public void Put(string path, object value)
    {
        outbox.Enqueue(MiniJson.Write(new Dictionary<string, object> { { "op", "put" }, { "path", path }, { "value", value } }));
        wake.Set();
    }

    public void Patch(string path, Dictionary<string, object> values)
    {
        outbox.Enqueue(MiniJson.Write(new Dictionary<string, object> { { "op", "patch" }, { "path", path }, { "value", values } }));
        wake.Set();
    }

    public void Close()
    {
        // the last writes (leaving the party) still go out before the line closes
        DateTime until = DateTime.UtcNow.AddMilliseconds(400);
        while (!outbox.IsEmpty && snapshotIn && DateTime.UtcNow < until)
        {
            wake.Set();
            Thread.Sleep(20);
        }
        closed = true;
        wake.Set();
        lock (sendGate)
        {
            try
            {
                current?.Close();
            }
            catch (Exception)
            {
            }
            current = null;
        }
    }
}

// the home device's side: party rooms in memory, and everyone in a room hears every change
public class LiveHub
{
    sealed class Session
    {
        public TcpClient client;
        public NetworkStream stream;
        public string room;
        public readonly ConcurrentQueue<string> outbox = new ConcurrentQueue<string>();
        public readonly AutoResetEvent wake = new AutoResetEvent(false);
        public volatile bool gone;
    }

    private readonly LocalStore store;
    private readonly object gate = new object();
    private readonly Dictionary<string, List<Session>> rooms = new Dictionary<string, List<Session>>();

    public LiveHub(LocalStore store)
    {
        this.store = store;
    }

    public int Listeners(string room)
    {
        lock (gate)
            return rooms.TryGetValue(room.Trim('/'), out List<Session> list) ? list.Count : 0;
    }

    // a new live line: send the room as it is now, then keep the line for changes
    public bool Join(TcpClient client, string question)
    {
        string room = MiniJson.Text(MiniJson.Object(MiniJson.Parse(question)), "path").Trim('/');
        if (!LanLink.IsLivePath(room) || room.Split('/').Length < 2)
            return false;
        Session session = new Session { client = client, stream = client.GetStream(), room = room };
        client.ReceiveTimeout = 30000;
        client.SendTimeout = 4000;
        client.NoDelay = true;
        lock (gate)
        {
            if (!rooms.TryGetValue(room, out List<Session> list))
                rooms[room] = list = new List<Session>();
            list.Add(session);
            session.outbox.Enqueue(Event("put", "/", store.GetNow(room)));
        }
        new Thread(() => Read(session)) { IsBackground = true, Name = "BumperBeasts party room" }.Start();
        new Thread(() => Send(session)) { IsBackground = true, Name = "BumperBeasts party room (send)" }.Start();
        session.wake.Set();
        return true;
    }

    static string Event(string kind, string path, object data)
    {
        return MiniJson.Write(new Dictionary<string, object> { { "event", kind }, { "path", path }, { "data", data } });
    }

    void Read(Session session)
    {
        try
        {
            LineReader reader = new LineReader(session.stream);
            while (!session.gone)
            {
                string line = reader.ReadLine();
                if (line == null)
                    break;
                Dictionary<string, object> ask = MiniJson.Object(MiniJson.Parse(line));
                if (ask == null)
                    continue;
                string op = MiniJson.Text(ask, "op");
                if (op != "put" && op != "patch")
                    continue;
                ask.TryGetValue("value", out object value);
                Write(session.room, MiniJson.Text(ask, "path").Trim('/'), op == "patch", value);
            }
        }
        catch (Exception)
        {
            // the player left or the Wi-Fi dropped
        }
        Drop(session);
    }

    void Send(Session session)
    {
        try
        {
            while (!session.gone)
            {
                session.wake.WaitOne(1000);
                while (session.outbox.TryDequeue(out string line))
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(line + "\n");
                    session.stream.Write(bytes, 0, bytes.Length);
                }
            }
        }
        catch (Exception)
        {
        }
        Drop(session);
    }

    void Drop(Session session)
    {
        session.gone = true;
        session.wake.Set();
        lock (gate)
        {
            if (rooms.TryGetValue(session.room, out List<Session> list))
            {
                list.Remove(session);
                if (list.Count == 0)
                    rooms.Remove(session.room);
            }
        }
        try
        {
            session.client.Close();
        }
        catch (Exception)
        {
        }
    }

    // a change: keep it, then tell everyone in the room (the sender too, like Firebase does)
    public void Write(string room, string path, bool patch, object value)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        value = LocalStore.ServerValues(value, now);
        string full = room + (path.Length > 0 ? "/" + path : "");
        lock (gate)
        {
            string line;
            if (patch)
            {
                Dictionary<string, object> values = MiniJson.Object(value) ?? new Dictionary<string, object>();
                store.PatchNow(full, values);
                line = Event("patch", "/" + path, values);
            }
            else
            {
                store.PutNow(full, value);
                line = Event("put", "/" + path, value);
            }
            if (rooms.TryGetValue(room, out List<Session> list))
            {
                foreach (Session session in list)
                {
                    session.outbox.Enqueue(line);
                    session.wake.Set();
                }
            }
        }
    }
}
