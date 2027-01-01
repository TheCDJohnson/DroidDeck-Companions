using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace NeedleDeck;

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
            case float f: Number(sb, f); break;
            case double d: Number(sb, d); break;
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

    // Late runs reach damage beyond what a long holds, so large numbers go out with an exponent.
    static void Number(StringBuilder sb, double d)
    {
        if (!double.IsFinite(d)) d = d > 0 ? 1e300 : 0;
        sb.Append(d.ToString(System.Math.Abs(d) < 1e6 ? "0.###" : "0.####E+0", CultureInfo.InvariantCulture));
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
