using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PitDeck;

/// <summary>Writes dictionaries, lists, strings, numbers and booleans as one line of JSON.</summary>
internal static class Json
{
    public static string Write(object value)
    {
        var sb = new StringBuilder();
        Write(sb, value);
        return sb.ToString();
    }

    static void Write(StringBuilder sb, object v)
    {
        switch (v)
        {
            case null: sb.Append("null"); break;
            case string s: Text(sb, s); break;
            case bool b: sb.Append(b ? "true" : "false"); break;
            case int or long: sb.Append(System.Convert.ToInt64(v).ToString(CultureInfo.InvariantCulture)); break;
            case IDictionary<string, object> map:
                sb.Append('{');
                bool first = true;
                foreach (var e in map)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    Text(sb, e.Key);
                    sb.Append(':');
                    Write(sb, e.Value);
                }
                sb.Append('}');
                break;
            case System.Collections.IEnumerable list:
                sb.Append('[');
                bool head = true;
                foreach (var e in list)
                {
                    if (!head) sb.Append(',');
                    head = false;
                    Write(sb, e);
                }
                sb.Append(']');
                break;
            default: Text(sb, v.ToString()); break;
        }
    }

    static void Text(StringBuilder sb, string s)
    {
        sb.Append('"');
        foreach (char c in s)
        {
            if (c == '"' || c == '\\') sb.Append('\\').Append(c);
            else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
            else sb.Append(c);
        }
        sb.Append('"');
    }
}
