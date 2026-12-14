// Every field of each saved character (ee in build 27195833) and of its body data, side by side, to see what differs
// between characters (look, body shape, ski and pole sizes); plus each rider's own copy. Reads only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;

public static class Script
{
    static Dictionary<string, string> Flat(object obj, string prefix)
    {
        var d = new Dictionary<string, string>();
        if (obj == null) return d;
        foreach (var p in obj.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            if (p.GetIndexParameters().Length > 0 || p.GetMethod == null) continue;
            object v;
            try { v = p.GetValue(obj); } catch (Exception e) { d[prefix + p.Name] = "<" + (e.InnerException ?? e).GetType().Name + ">"; continue; }
            if (v is BodyData b) { foreach (var kv in Flat(b, prefix + p.Name + ".")) d[kv.Key] = kv.Value; continue; }
            d[prefix + p.Name] = H.Fmt(v);
        }
        return d;
    }

    public static void Run(StringBuilder o)
    {
        var cols = new List<(string name, Dictionary<string, string> f)>();
        foreach (var c in pp.blme) cols.Add((c.wia, Flat(c, "")));
        foreach (var r in H.All<BaseRagdollController>()) cols.Add((r.transform.root.name.Replace("SkiCharacter", "rider") + "." + r.name, Flat(r.xyi, "")));
        o.AppendLine("field | " + string.Join(" | ", cols.Select(c => c.name)));
        foreach (var key in cols.SelectMany(c => c.f.Keys).Distinct())
        {
            var vals = cols.Select(c => c.f.TryGetValue(key, out var v) ? v : "-").ToList();
            o.AppendLine($"{(vals.Distinct().Count() > 1 ? "*" : " ")} {key} | {string.Join(" | ", vals.Select(v => v.Length > 60 ? v.Substring(0, 60) + "…" : v))}");
        }
    }
}
