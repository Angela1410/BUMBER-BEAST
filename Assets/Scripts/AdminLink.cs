using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using UnityEngine;

// the admin remote for demos: one phone (or the laptop) controls the game on another phone over the
// same Wi-Fi or hotspot. no internet and no account needed.
// the player's phone is the HOST: it listens on UDP port 47777, shows a 4-digit code, says "I'm here"
// every second, and does what a paired admin asks (AdminCommands). the admin's phone is the
// CONTROLLER: it finds the hosts, pairs with the code, sends commands and reads the host's status.
// messages are short text lines: BB1|<what>|<more>|...
public class AdminLink : MonoBehaviour
{
    public const int Port = 47777;
    private const string Tag = "BB1";
    private const string HostKey = "BumperBeast.AdminHost";

    public sealed class FoundHost
    {
        public string name;
        public IPEndPoint address;
        public float seenAt;
    }

    private static AdminLink instance;

    // --- host side ---
    public static bool HostOn => instance != null && instance.hostSocket != null;
    public static string HostCode { get; private set; } = "";
    public static string HostAddress { get; private set; } = "";
    public static bool HostPaired => instance != null && instance.pairedController != null &&
        Time.unscaledTime - instance.pairedSeenAt < 6f;

    // --- controller side ---
    public static readonly List<FoundHost> Found = new List<FoundHost>();
    public static FoundHost Target { get; private set; }
    public static bool Paired { get; private set; }
    public static string LastStatus { get; private set; } = "";
    // the answer to the last command ("3 Steam Wisps sent in")
    public static string LastResult { get; private set; } = "";
    public static string[] TargetKinds { get; private set; } = new string[0];
    public static event Action StatusChanged;
    public static event Action<bool> PairResult;

    private Socket hostSocket;
    private IPEndPoint pairedController;
    private float pairedSeenAt;
    private float nextAnnounce;
    private float nextStatus;
    private Socket controllerSocket;
    private string controllerCode = "";
    private int sequence;
    private float statusAt = -10f;
    private readonly byte[] buffer = new byte[2048];
    private EndPoint anyone = new IPEndPoint(IPAddress.Any, 0);

    // the host switch is remembered, so a phone that was set up for the demo stays ready after a restart.
    // on a computer (the Windows version) the link is always there, so F1 can open the admin remote
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void StartIfWanted()
    {
        if (PlayerPrefs.GetInt(HostKey, 0) == 1)
            SetHost(true);
        if (IsComputer)
            Ensure();
    }

    static bool IsComputer => Application.platform == RuntimePlatform.WindowsPlayer ||
        Application.platform == RuntimePlatform.WindowsEditor || Application.platform == RuntimePlatform.OSXPlayer ||
        Application.platform == RuntimePlatform.LinuxPlayer;

    // timed admin effects (barrier shield, chaos mode) run here, so they keep going across frames
    public static void Run(System.Collections.IEnumerator routine)
    {
        Ensure().StartCoroutine(routine);
    }

    static AdminLink Ensure()
    {
        if (instance == null)
        {
            GameObject root = new GameObject("AdminLink");
            DontDestroyOnLoad(root);
            instance = root.AddComponent<AdminLink>();
        }
        return instance;
    }

    // --- host: let an admin control this phone ---

    // remember = false: only for now (the smoke test uses that, so it never changes the saved switch)
    public static void SetHost(bool on, bool remember = true)
    {
        if (remember)
        {
            PlayerPrefs.SetInt(HostKey, on ? 1 : 0);
            PlayerPrefs.Save();
        }
        AdminLink link = Ensure();
        if (on && link.hostSocket == null)
        {
            try
            {
                link.hostSocket = NewSocket(Port);
                HostCode = UnityEngine.Random.Range(1000, 10000).ToString();
                HostAddress = LocalAddress();
                AdminBadge.Show();
            }
            catch (Exception error)
            {
                link.hostSocket = null;
                Debug.LogWarning("Admin remote: can't listen on port " + Port + " (" + error.Message + ")");
            }
        }
        else if (!on && link.hostSocket != null)
        {
            link.hostSocket.Close();
            link.hostSocket = null;
            link.pairedController = null;
            AdminBadge.Hide();
        }
    }

    // --- controller: find phones, pair, send commands ---

    public static void StartController()
    {
        AdminLink link = Ensure();
        if (link.controllerSocket != null)
            return;
        // the hosts say "I'm here" to port 47778, so the controller listens there (any free port if it's taken)
        try
        {
            link.controllerSocket = NewSocket(Port + 1);
        }
        catch (Exception)
        {
            try
            {
                link.controllerSocket = NewSocket(0);
            }
            catch (Exception error)
            {
                Debug.LogWarning("Admin remote: can't open a socket (" + error.Message + ")");
            }
        }
        Search();
    }

    public static void StopController()
    {
        if (instance == null || instance.controllerSocket == null)
            return;
        instance.controllerSocket.Close();
        instance.controllerSocket = null;
        Target = null;
        Paired = false;
    }

    // asks every phone on the network (and this computer) who is there
    public static void Search()
    {
        if (instance == null || instance.controllerSocket == null)
            return;
        Found.RemoveAll(host => Time.unscaledTime - host.seenAt > 8f);
        foreach (IPAddress address in BroadcastAddresses())
            instance.Send(instance.controllerSocket, new IPEndPoint(address, Port), "FIND");
    }

    // a phone typed in by hand (when the network blocks the search)
    public static void AddByAddress(string text)
    {
        if (!IPAddress.TryParse((text ?? "").Trim(), out IPAddress address))
            return;
        StartController();
        if (instance != null && instance.controllerSocket != null)
            instance.Send(instance.controllerSocket, new IPEndPoint(address, Port), "FIND");
    }

    public static void Pair(FoundHost host, string code)
    {
        if (instance == null || instance.controllerSocket == null || host == null)
            return;
        Target = host;
        Paired = false;
        instance.controllerCode = (code ?? "").Trim();
        instance.Send(instance.controllerSocket, host.address, "PAIR|" + instance.controllerCode);
    }

    public static void Command(string name, string argument = "")
    {
        if (instance == null || instance.controllerSocket == null || Target == null)
            return;
        instance.sequence++;
        instance.Send(instance.controllerSocket, Target.address,
            "CMD|" + instance.controllerCode + "|" + instance.sequence + "|" + name + "|" + Clean(argument));
    }

    public static bool StatusFresh => instance != null && Time.unscaledTime - instance.statusAt < 3f;

    // --- every frame: read what came in ---

    void Update()
    {
        // F1 on a computer opens (or closes) the admin remote
        if (IsComputer && Input.GetKeyDown(KeyCode.F1))
        {
            if (AdminPanel.IsOpen)
                AdminPanel.CloseAll();
            else
                AdminPanel.Open();
        }

        if (hostSocket != null)
        {
            Receive(hostSocket, true);
            if (Time.unscaledTime >= nextAnnounce)
            {
                nextAnnounce = Time.unscaledTime + 1f;
                foreach (IPAddress address in BroadcastAddresses())
                    Send(hostSocket, new IPEndPoint(address, Port + 1), "HERE|" + DeviceName());
            }
            if (pairedController != null && Time.unscaledTime >= nextStatus)
            {
                nextStatus = Time.unscaledTime + 0.5f;
                Send(hostSocket, pairedController, "STAT|" + Clean(AdminCommands.Status()) + "|" + string.Join(",", AdminCommands.KindNames()));
            }
        }
        if (controllerSocket != null)
            Receive(controllerSocket, false);
    }

    void Receive(Socket socket, bool asHost)
    {
        try
        {
            int guard = 0;
            while (socket.Available > 0 && guard++ < 32)
            {
                EndPoint from = anyone;
                int length = socket.ReceiveFrom(buffer, ref from);
                string message = Encoding.UTF8.GetString(buffer, 0, length);
                string[] parts = message.Split('|');
                if (parts.Length < 2 || parts[0] != Tag)
                    continue;
                if (asHost)
                    OnHostMessage(parts, (IPEndPoint)from);
                else
                    OnControllerMessage(parts, (IPEndPoint)from);
            }
        }
        catch (SocketException)
        {
            // a phone left the network: keep going
        }
        catch (ObjectDisposedException)
        {
        }
    }

    void OnHostMessage(string[] parts, IPEndPoint from)
    {
        switch (parts[1])
        {
            case "FIND":
                Send(hostSocket, from, "HERE|" + DeviceName());
                break;
            case "PAIR":
                bool ok = parts.Length > 2 && parts[2] == HostCode;
                if (ok)
                {
                    pairedController = from;
                    pairedSeenAt = Time.unscaledTime;
                }
                Send(hostSocket, from, ok ? "OK" : "NO");
                break;
            case "CMD":
                // CMD|code|sequence|name|argument
                if (parts.Length < 5 || parts[2] != HostCode)
                {
                    Send(hostSocket, from, "NO");
                    break;
                }
                pairedController = from;
                pairedSeenAt = Time.unscaledTime;
                string result = AdminCommands.Run(parts[4], parts.Length > 5 ? parts[5] : "");
                Send(hostSocket, from, "ACK|" + parts[3] + "|" + Clean(result));
                break;
        }
    }

    void OnControllerMessage(string[] parts, IPEndPoint from)
    {
        switch (parts[1])
        {
            case "HERE":
                FoundHost host = Found.Find(h => h.address.Address.Equals(from.Address));
                if (host == null)
                {
                    host = new FoundHost();
                    Found.Add(host);
                }
                host.name = parts.Length > 2 ? parts[2] : "Phone";
                host.address = new IPEndPoint(from.Address, Port);
                host.seenAt = Time.unscaledTime;
                if (StatusChanged != null)
                    StatusChanged();
                break;
            case "OK":
            case "NO":
                Paired = parts[1] == "OK";
                if (PairResult != null)
                    PairResult(Paired);
                break;
            case "ACK":
                if (parts.Length > 3 && !string.IsNullOrEmpty(parts[3]))
                    LastResult = parts[3];
                if (StatusChanged != null)
                    StatusChanged();
                break;
            case "STAT":
                Paired = true;
                statusAt = Time.unscaledTime;
                LastStatus = parts.Length > 2 ? parts[2] : "";
                TargetKinds = parts.Length > 3 && parts[3].Length > 0 ? parts[3].Split(',') : new string[0];
                if (StatusChanged != null)
                    StatusChanged();
                break;
        }
    }

    // --- small helpers ---

    void Send(Socket socket, EndPoint to, string message)
    {
        if (socket == null)
            return;
        try
        {
            byte[] data = Encoding.UTF8.GetBytes(Tag + "|" + message);
            socket.SendTo(data, to);
        }
        catch (SocketException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }

    static Socket NewSocket(int port)
    {
        Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.EnableBroadcast = true;
        socket.Blocking = false;
        socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        socket.Bind(new IPEndPoint(IPAddress.Any, port));
        // on Windows a message to a phone that left makes the next read fail: turn that off
        if (Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor)
        {
            try
            {
                socket.IOControl(-1744830452, new byte[] { 0 }, null);
            }
            catch (Exception)
            {
            }
        }
        return socket;
    }

    // no "|" inside a message part
    static string Clean(string text)
    {
        return (text ?? "").Replace('|', '/');
    }

    static string DeviceName()
    {
        string name = SystemInfo.deviceModel;
        if (string.IsNullOrEmpty(name) || name == SystemInfo.unsupportedIdentifier)
            name = "Phone";
        return Clean(name) + " " + HostAddress;
    }

    // this device's address on the Wi-Fi (the network card that would reach the internet)
    public static string LocalAddress()
    {
        try
        {
            using (Socket probe = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
            {
                probe.Connect("8.8.8.8", 65530);
                if (probe.LocalEndPoint is IPEndPoint local && !IPAddress.IsLoopback(local.Address))
                    return local.Address.ToString();
            }
        }
        catch (SocketException)
        {
        }
        try
        {
            foreach (IPAddress address in Dns.GetHostAddresses(Dns.GetHostName()))
            {
                if (address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address))
                    return address.ToString();
            }
        }
        catch (Exception)
        {
        }
        return "127.0.0.1";
    }

    // everyone on this network (255.255.255.255 and the x.x.x.255 of our own address) and this computer
    static List<IPAddress> BroadcastAddresses()
    {
        List<IPAddress> list = new List<IPAddress> { IPAddress.Broadcast, IPAddress.Loopback };
        if (IPAddress.TryParse(LocalAddressCached(), out IPAddress local))
        {
            byte[] bytes = local.GetAddressBytes();
            bytes[3] = 255;
            list.Add(new IPAddress(bytes));
        }
        return list;
    }

    private static string cachedAddress;
    private static float cachedAt = -100f;
    static string LocalAddressCached()
    {
        if (cachedAddress == null || Time.unscaledTime - cachedAt > 10f)
        {
            cachedAddress = LocalAddress();
            cachedAt = Time.unscaledTime;
        }
        return cachedAddress;
    }

    void OnDestroy()
    {
        if (hostSocket != null)
            hostSocket.Close();
        if (controllerSocket != null)
            controllerSocket.Close();
        if (instance == this)
            instance = null;
    }
}
