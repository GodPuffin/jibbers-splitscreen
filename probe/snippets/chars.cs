// Saved characters (character creator: body, face, hair) and what each rider has. Reads only.
// The game's character type is ee in build 27195833: pp.blme (array) and pp.baun (dictionary) hold the saved ones,
// pp.blmf one more; each rider's BaseRagdollController has four fields of that type (xyi, xyj, xyk, blej).
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime.InteropTypes;

public static class Script
{
    static string Ptr(object o) => o is Il2CppObjectBase b ? b.Pointer.ToString("X") : "null";

    static string Desc(ee c)
    {
        if (c == null) return "null";
        string s = $"{Ptr(c)} whz=\"{c.whz}\" wia=\"{c.wia}\" wib=\"{c.wib}\" version=\"{c.version}\" wiv=\"{c.wiv}\" wiw=\"{c.wiw}\" body={c.wjl}";
        try { s += $" blax=\"{c.blax}\""; } catch (Exception e) { s += " blax=<" + e.GetType().Name + ">"; }
        try { s += $" blay=\"{c.blay}\""; } catch (Exception e) { s += " blay=<" + e.GetType().Name + ">"; }
        try { s += $" models={c.wit?.Count}"; } catch { }
        return s;
    }

    public static void Run(StringBuilder o)
    {
        var arr = pp.blme;
        o.AppendLine($"pp.blme: {(arr == null ? "null" : arr.Length.ToString())}");
        if (arr != null) for (int i = 0; i < arr.Length; i++) o.AppendLine($"  [{i}] {Desc(arr[i])}");
        var d = pp.baun;
        o.AppendLine($"pp.baun: {(d == null ? "null" : d.Count.ToString())}");
        if (d != null) foreach (var kv in d) o.AppendLine($"  \"{kv.Key}\" -> {Ptr(kv.Value)}");
        o.AppendLine($"pp.blmf: {Desc(pp.blmf)}");
        foreach (var name in new[] { "nil" })
        {
            var m = typeof(CharacterCustomizationMenu).GetMethod(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (m != null && arr != null && arr.Length > 0) try { o.AppendLine($"CharacterCustomizationMenu.{name}([0]) = \"{m.Invoke(null, new object[] { arr[0] })}\""); } catch (Exception e) { o.AppendLine(name + ": " + (e.InnerException ?? e).Message); }
        }
        o.AppendLine($"MovementCustomizationMenu.blye: {Desc(MovementCustomizationMenu.blye)}");
        foreach (var r in H.All<BaseRagdollController>())
        {
            o.AppendLine($"{H.Path(r.transform)}:");
            o.AppendLine($"  xyi {Desc(r.xyi)}");
            o.AppendLine($"  xyj {Desc(r.xyj)}");
            o.AppendLine($"  xyk {Desc(r.xyk)}");
            o.AppendLine($"  blej {Desc(r.blej)}");
            if (arr != null)
                foreach (var f in new[] { ("xyi", r.xyi), ("xyj", r.xyj), ("xyk", r.xyk), ("blej", r.blej) })
                    for (int i = 0; i < arr.Length; i++) if (f.Item2 != null && f.Item2.Pointer == arr[i].Pointer) o.AppendLine($"  {f.Item1} is pp.blme[{i}]");
        }
        foreach (var c in H.All<Character>()) o.AppendLine($"Character asset '{c.name}' id={c.id}");
    }
}
