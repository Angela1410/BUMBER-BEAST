using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

// where the online data lives. the game only needs a few things: read a path, write or merge it,
// add a number to it (damage), and get the top entries sorted by one value (leaderboards).
// FirebaseStore talks to a Firebase Realtime Database over plain web requests (free plan, no SDK).
// LocalStore keeps everything in memory on this device: it's used when Firebase isn't set up yet
// (so the menus still work for a demo) and by the smoke test
public interface IOnlineStore
{
    bool Shared { get; }
    IEnumerator Get(string path, Action<object> done);
    IEnumerator Put(string path, object value, Action<bool> done);
    IEnumerator Patch(string path, Dictionary<string, object> values, Action<bool> done);
    IEnumerator Add(string path, long amount, Action<bool> done);
    IEnumerator Top(string path, string orderBy, int count, Action<List<Dictionary<string, object>>> done);
}

public class FirebaseStore : IOnlineStore
{
    private readonly string databaseUrl;
    private readonly Func<string> token;

    public bool Shared => true;

    public FirebaseStore(string databaseUrl, Func<string> token)
    {
        this.databaseUrl = databaseUrl.TrimEnd('/');
        this.token = token;
    }

    public string Url(string path, string query = "")
    {
        string auth = token != null ? token() : null;
        string url = databaseUrl + "/" + path.Trim('/') + ".json";
        string q = query;
        if (!string.IsNullOrEmpty(auth))
            q += (q.Length > 0 ? "&" : "") + "auth=" + UnityWebRequest.EscapeURL(auth);
        return q.Length > 0 ? url + "?" + q : url;
    }

    static UnityWebRequest Body(string url, string method, string json)
    {
        UnityWebRequest request = new UnityWebRequest(url, method);
        request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json");
        request.timeout = 12;
        return request;
    }

    public IEnumerator Get(string path, Action<object> done)
    {
        using (UnityWebRequest request = UnityWebRequest.Get(Url(path)))
        {
            request.timeout = 12;
            yield return request.SendWebRequest();
            done(request.result == UnityWebRequest.Result.Success ? MiniJson.Parse(request.downloadHandler.text) : null);
        }
    }

    public IEnumerator Put(string path, object value, Action<bool> done)
    {
        using (UnityWebRequest request = Body(Url(path), "PUT", MiniJson.Write(value)))
        {
            yield return request.SendWebRequest();
            done(request.result == UnityWebRequest.Result.Success);
        }
    }

    public IEnumerator Patch(string path, Dictionary<string, object> values, Action<bool> done)
    {
        using (UnityWebRequest request = Body(Url(path), "PATCH", MiniJson.Write(values)))
        {
            yield return request.SendWebRequest();
            done(request.result == UnityWebRequest.Result.Success);
        }
    }

    // the database adds it on its side, so two players hitting the boss at once both count
    public IEnumerator Add(string path, long amount, Action<bool> done)
    {
        Dictionary<string, object> increment = new Dictionary<string, object>
        {
            { ".sv", new Dictionary<string, object> { { "increment", amount } } }
        };
        yield return Put(path, increment, done);
    }

    public IEnumerator Top(string path, string orderBy, int count, Action<List<Dictionary<string, object>>> done)
    {
        string query = "orderBy=" + UnityWebRequest.EscapeURL("\"" + orderBy + "\"") + "&limitToLast=" + count;
        using (UnityWebRequest request = UnityWebRequest.Get(Url(path, query)))
        {
            request.timeout = 12;
            yield return request.SendWebRequest();
            Dictionary<string, object> all = request.result == UnityWebRequest.Result.Success
                ? MiniJson.Object(MiniJson.Parse(request.downloadHandler.text)) : null;
            done(LocalStore.Sorted(all, orderBy, count));
        }
    }
}

public class LocalStore : IOnlineStore
{
    private Dictionary<string, object> root = new Dictionary<string, object>();
    // where it's kept between games (empty = only in memory, like in the smoke test)
    private readonly string file;
    private bool dirty;

    public bool Shared => false;

    public LocalStore(string file = "")
    {
        this.file = file ?? "";
        if (this.file.Length == 0)
            return;
        try
        {
            if (System.IO.File.Exists(this.file))
                root = MiniJson.Object(MiniJson.Parse(System.IO.File.ReadAllText(this.file))) ?? root;
        }
        catch (Exception)
        {
            // a broken file: start empty
        }
    }

    // the same-Wi-Fi link reads and writes from its own thread, so every change goes through this lock
    readonly object gate = new object();

    Dictionary<string, object> Parent(string path, bool create, out string leaf)
    {
        string[] parts = path.Trim('/').Split('/');
        Dictionary<string, object> node = root;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            if (!node.TryGetValue(parts[i], out object next) || !(next is Dictionary<string, object>))
            {
                if (!create) { leaf = null; return null; }
                next = new Dictionary<string, object>();
                node[parts[i]] = next;
            }
            node = (Dictionary<string, object>)next;
        }
        leaf = parts[parts.Length - 1];
        return node;
    }

    // copies through JSON, like the real database would, so nobody shares the same objects.
    // v1.9: {".sv": "timestamp"} turns into the time now, the same as Firebase does it
    static object Copy(object value)
    {
        return value == null ? null : ServerValues(MiniJson.Parse(MiniJson.Write(value)), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }

    public static object ServerValues(object value, long now)
    {
        if (value is Dictionary<string, object> dict)
        {
            if (dict.Count == 1 && dict.TryGetValue(".sv", out object kind) && kind is string text && text == "timestamp")
                return (double)now;
            foreach (string key in new List<string>(dict.Keys))
                dict[key] = ServerValues(dict[key], now);
            return dict;
        }
        if (value is List<object> list)
        {
            for (int i = 0; i < list.Count; i++)
                list[i] = ServerValues(list[i], now);
        }
        return value;
    }

    // --- the same jobs without waiting (the coroutines below and the Wi-Fi link use these) ---

    public object GetNow(string path)
    {
        lock (gate)
        {
            if (path.Trim('/').Length == 0)
                return Copy(root);
            Dictionary<string, object> parent = Parent(path, false, out string leaf);
            object value = null;
            if (parent != null)
                parent.TryGetValue(leaf, out value);
            return Copy(value);
        }
    }

    public void PutNow(string path, object value)
    {
        lock (gate)
        {
            Parent(path, true, out string leaf)[leaf] = Copy(value);
            dirty = true;
        }
    }

    public void PatchNow(string path, Dictionary<string, object> values)
    {
        lock (gate)
        {
            Dictionary<string, object> parent = Parent(path, true, out string leaf);
            if (!parent.TryGetValue(leaf, out object existing) || !(existing is Dictionary<string, object>))
            {
                existing = new Dictionary<string, object>();
                parent[leaf] = existing;
            }
            foreach (KeyValuePair<string, object> pair in values)
                ((Dictionary<string, object>)existing)[pair.Key] = Copy(pair.Value);
            dirty = true;
        }
    }

    public void AddNow(string path, long amount)
    {
        lock (gate)
        {
            Dictionary<string, object> parent = Parent(path, true, out string leaf);
            double current = parent.TryGetValue(leaf, out object value) && value is double d ? d : 0;
            parent[leaf] = current + amount;
            dirty = true;
        }
    }

    public List<Dictionary<string, object>> TopNow(string path, string orderBy, int count)
    {
        return Sorted(MiniJson.Object(GetNow(path)), orderBy, count);
    }

    // another device's data joins ours (when two homes on one Wi-Fi meet): "damage" adds up,
    // other numbers keep the bigger one, anything we don't have yet is copied
    public void MergeNow(Dictionary<string, object> incoming)
    {
        lock (gate)
        {
            Merge(root, incoming);
            dirty = true;
        }
    }

    static void Merge(Dictionary<string, object> into, Dictionary<string, object> from)
    {
        if (from == null)
            return;
        foreach (KeyValuePair<string, object> pair in from)
        {
            if (!into.TryGetValue(pair.Key, out object mine) || mine == null)
                into[pair.Key] = Copy(pair.Value);
            else if (mine is Dictionary<string, object> a && pair.Value is Dictionary<string, object> b)
                Merge(a, b);
            else if (mine is double x && pair.Value is double y)
                into[pair.Key] = pair.Key == "damage" ? x + y : Math.Max(x, y);
        }
    }

    // everything, then empty (after it was handed to another device)
    public Dictionary<string, object> TakeAll()
    {
        lock (gate)
        {
            Dictionary<string, object> all = root;
            root = new Dictionary<string, object>();
            dirty = true;
            return all;
        }
    }

    // writes the file if something changed (the Wi-Fi link calls it every few seconds)
    public void SaveIfChanged()
    {
        if (file.Length == 0)
            return;
        string json;
        lock (gate)
        {
            if (!dirty)
                return;
            dirty = false;
            json = MiniJson.Write(root);
        }
        try
        {
            System.IO.File.WriteAllText(file, json);
        }
        catch (Exception)
        {
            // full disk or no access: try again next time
            dirty = true;
        }
    }

    public IEnumerator Get(string path, Action<object> done)
    {
        done(GetNow(path));
        yield break;
    }

    public IEnumerator Put(string path, object value, Action<bool> done)
    {
        PutNow(path, value);
        done(true);
        yield break;
    }

    public IEnumerator Patch(string path, Dictionary<string, object> values, Action<bool> done)
    {
        PatchNow(path, values);
        done(true);
        yield break;
    }

    public IEnumerator Add(string path, long amount, Action<bool> done)
    {
        AddNow(path, amount);
        done(true);
        yield break;
    }

    public IEnumerator Top(string path, string orderBy, int count, Action<List<Dictionary<string, object>>> done)
    {
        done(TopNow(path, orderBy, count));
        yield break;
    }

    // the children of a node, highest "orderBy" first, at most "count" of them. each one gets its
    // key as "id"
    public static List<Dictionary<string, object>> Sorted(Dictionary<string, object> all, string orderBy, int count)
    {
        List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
        if (all == null)
            return list;
        foreach (KeyValuePair<string, object> pair in all)
        {
            Dictionary<string, object> entry = MiniJson.Object(pair.Value);
            if (entry == null)
                continue;
            entry["id"] = pair.Key;
            list.Add(entry);
        }
        list.Sort((a, b) => MiniJson.Number(b, orderBy).CompareTo(MiniJson.Number(a, orderBy)));
        if (list.Count > count)
            list.RemoveRange(count, list.Count - count);
        return list;
    }
}
