using System.Collections.Generic;
using System.Globalization;
using System.Text;

// a small JSON reader and writer for the online data. Unity's JsonUtility can't read objects whose
// keys are player ids, so this turns JSON into Dictionary<string, object> / List<object> /
// string / double / bool / null, and back
public static class MiniJson
{
    public static object Parse(string json)
    {
        if (string.IsNullOrEmpty(json))
            return null;
        int index = 0;
        try
        {
            return ReadValue(json, ref index);
        }
        catch (System.Exception)
        {
            return null;
        }
    }

    public static Dictionary<string, object> Object(object value)
    {
        return value as Dictionary<string, object>;
    }

    public static string Text(Dictionary<string, object> data, string key, string fallback = "")
    {
        return data != null && data.TryGetValue(key, out object value) && value != null ? value.ToString() : fallback;
    }

    public static long Number(Dictionary<string, object> data, string key, long fallback = 0)
    {
        if (data == null || !data.TryGetValue(key, out object value) || value == null)
            return fallback;
        if (value is double d)
            return (long)d;
        return long.TryParse(value.ToString(), out long parsed) ? parsed : fallback;
    }

    static object ReadValue(string s, ref int i)
    {
        SkipSpace(s, ref i);
        char c = s[i];
        if (c == '{')
        {
            Dictionary<string, object> obj = new Dictionary<string, object>();
            i++;
            SkipSpace(s, ref i);
            if (s[i] == '}') { i++; return obj; }
            while (true)
            {
                SkipSpace(s, ref i);
                string key = ReadString(s, ref i);
                SkipSpace(s, ref i);
                i++; // :
                obj[key] = ReadValue(s, ref i);
                SkipSpace(s, ref i);
                if (s[i] == ',') { i++; continue; }
                i++; // }
                return obj;
            }
        }
        if (c == '[')
        {
            List<object> list = new List<object>();
            i++;
            SkipSpace(s, ref i);
            if (s[i] == ']') { i++; return list; }
            while (true)
            {
                list.Add(ReadValue(s, ref i));
                SkipSpace(s, ref i);
                if (s[i] == ',') { i++; continue; }
                i++; // ]
                return list;
            }
        }
        if (c == '"')
            return ReadString(s, ref i);
        if (s.Length - i >= 4 && string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
        if (s.Length - i >= 5 && string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
        if (s.Length - i >= 4 && string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
        int start = i;
        while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0)
            i++;
        return double.Parse(s.Substring(start, i - start), CultureInfo.InvariantCulture);
    }

    static string ReadString(string s, ref int i)
    {
        StringBuilder text = new StringBuilder();
        i++; // opening quote
        while (s[i] != '"')
        {
            char c = s[i++];
            if (c != '\\')
            {
                text.Append(c);
                continue;
            }
            char e = s[i++];
            switch (e)
            {
                case 'n': text.Append('\n'); break;
                case 't': text.Append('\t'); break;
                case 'r': text.Append('\r'); break;
                case 'b': text.Append('\b'); break;
                case 'f': text.Append('\f'); break;
                case 'u': text.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber)); i += 4; break;
                default: text.Append(e); break;
            }
        }
        i++; // closing quote
        return text.ToString();
    }

    static void SkipSpace(string s, ref int i)
    {
        while (i < s.Length && char.IsWhiteSpace(s[i]))
            i++;
    }

    public static string Write(object value)
    {
        StringBuilder text = new StringBuilder();
        WriteValue(text, value);
        return text.ToString();
    }

    static void WriteValue(StringBuilder text, object value)
    {
        switch (value)
        {
            case null: text.Append("null"); break;
            case string s: WriteString(text, s); break;
            case bool b: text.Append(b ? "true" : "false"); break;
            case int n: text.Append(n.ToString(CultureInfo.InvariantCulture)); break;
            case long n: text.Append(n.ToString(CultureInfo.InvariantCulture)); break;
            case float f: text.Append(f.ToString("R", CultureInfo.InvariantCulture)); break;
            case double d: text.Append(d.ToString("R", CultureInfo.InvariantCulture)); break;
            case IDictionary<string, object> obj:
                text.Append('{');
                bool first = true;
                foreach (KeyValuePair<string, object> pair in obj)
                {
                    if (!first) text.Append(',');
                    first = false;
                    WriteString(text, pair.Key);
                    text.Append(':');
                    WriteValue(text, pair.Value);
                }
                text.Append('}');
                break;
            case System.Collections.IEnumerable list:
                text.Append('[');
                bool firstItem = true;
                foreach (object item in list)
                {
                    if (!firstItem) text.Append(',');
                    firstItem = false;
                    WriteValue(text, item);
                }
                text.Append(']');
                break;
            default: WriteString(text, value.ToString()); break;
        }
    }

    static void WriteString(StringBuilder text, string s)
    {
        text.Append('"');
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': text.Append("\\\""); break;
                case '\\': text.Append("\\\\"); break;
                case '\n': text.Append("\\n"); break;
                case '\r': text.Append("\\r"); break;
                case '\t': text.Append("\\t"); break;
                default:
                    if (c < ' ') text.Append("\\u").Append(((int)c).ToString("x4"));
                    else text.Append(c);
                    break;
            }
        }
        text.Append('"');
    }
}
