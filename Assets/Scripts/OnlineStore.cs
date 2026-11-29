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

    string Url(string path, string query = "")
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
    private readonly Dictionary<string, object> root = new Dictionary<string, object>();

    public bool Shared => false;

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

    // copies through JSON, like the real database would, so nobody shares the same objects
    static object Copy(object value)
    {
        return value == null ? null : MiniJson.Parse(MiniJson.Write(value));
    }

    public IEnumerator Get(string path, Action<object> done)
    {
        Dictionary<string, object> parent = Parent(path, false, out string leaf);
        object value = null;
        if (parent != null)
            parent.TryGetValue(leaf, out value);
        done(Copy(value));
        yield break;
    }

    public IEnumerator Put(string path, object value, Action<bool> done)
    {
        Parent(path, true, out string leaf)[leaf] = Copy(value);
        done(true);
        yield break;
    }

    public IEnumerator Patch(string path, Dictionary<string, object> values, Action<bool> done)
    {
        Dictionary<string, object> parent = Parent(path, true, out string leaf);
        if (!parent.TryGetValue(leaf, out object existing) || !(existing is Dictionary<string, object>))
        {
            existing = new Dictionary<string, object>();
            parent[leaf] = existing;
        }
        foreach (KeyValuePair<string, object> pair in values)
            ((Dictionary<string, object>)existing)[pair.Key] = Copy(pair.Value);
        done(true);
        yield break;
    }

    public IEnumerator Add(string path, long amount, Action<bool> done)
    {
        Dictionary<string, object> parent = Parent(path, true, out string leaf);
        double current = parent.TryGetValue(leaf, out object value) && value is double d ? d : 0;
        parent[leaf] = current + amount;
        done(true);
        yield break;
    }

    public IEnumerator Top(string path, string orderBy, int count, Action<List<Dictionary<string, object>>> done)
    {
        object all = null;
        yield return Get(path, value => all = value);
        done(Sorted(MiniJson.Object(all), orderBy, count));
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
