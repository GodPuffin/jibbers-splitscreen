// CustomContactFriction (whose physics-step handler threw a NullReferenceException in RagdollController.Knockout on
// a destroyed MjBody right after a player left): where its instances are, and their object fields and collections,
// flagging destroyed objects. Reads only.
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using SplitProbe;
using UnityEngine;

public static class Script
{
    const BindingFlags NI = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly;
    const BindingFlags SD = BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly;

    static string Path(Transform t)
    {
        var s = t.name;
        for (var x = t.parent; x != null; x = x.parent) s = x.name + "/" + s;
        return s;
    }

    static string Describe(object v)
    {
        if (v == null) return "null";
        if (v is UnityEngine.Object u)
        {
            if (u == null) return $"DESTROYED {u.GetIl2CppType()?.Name}";
            if (u is Component c) return $"{c.GetIl2CppType().Name} {Path(c.transform)}";
            if (u is GameObject g) return $"GameObject {Path(g.transform)}";
            return u.name;
        }
        return v.ToString();
    }

    static void Dump(StringBuilder o, Type t, object inst, string indent)
    {
        foreach (var p in t.GetProperties(inst == null ? SD : NI))
        {
            if (p.GetMethod == null || p.GetIndexParameters().Length > 0) continue;
            object v;
            try { v = p.GetValue(inst); } catch (Exception e) { o.AppendLine($"{indent}{p.Name}: ? {e.GetType().Name}"); continue; }
            var pt = p.PropertyType;
            if (v is Il2CppObjectBase b && !(v is UnityEngine.Object) && pt.Name.Contains("`"))
            {
                // A collection: count and destroyed entries.
                int n = 0, dead = 0; string sample = "";
                try
                {
                    var countProp = v.GetType().GetProperty("Count");
                    var getEnum = v.GetType().GetMethod("GetEnumerator", Type.EmptyTypes);
                    var e = getEnum?.Invoke(v, null);
                    var moveNext = e?.GetType().GetMethod("MoveNext");
                    var current = e?.GetType().GetProperty("Current");
                    while (e != null && (bool)moveNext.Invoke(e, null) && n < 2000)
                    {
                        n++;
                        var item = current.GetValue(e);
                        foreach (var part in Parts(item))
                            if (part is UnityEngine.Object uo && uo == null) { dead++; if (sample == "") sample = Describe(part); }
                    }
                }
                catch (Exception ex) { sample = "? " + ex.Message; }
                o.AppendLine($"{indent}{p.Name}: {pt.Name} count {n}, destroyed entries {dead} {sample}");
                continue;
            }
            if (typeof(UnityEngine.Object).IsAssignableFrom(pt) || pt.IsPrimitive) o.AppendLine($"{indent}{p.Name}: {pt.Name} = {Describe(v)}");
        }
    }

    static object[] Parts(object item)
    {
        if (item == null) return new object[0];
        var t = item.GetType();
        var key = t.GetProperty("Key"); var val = t.GetProperty("Value");
        if (key != null && val != null) return new[] { key.GetValue(item), val.GetValue(item) };
        return new[] { item };
    }

    public static void Run(StringBuilder o)
    {
        var all = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<CustomContactFriction>(), true);
        o.AppendLine($"{all.Length} CustomContactFriction");
        foreach (var x in all)
        {
            var c = x.Cast<CustomContactFriction>();
            o.AppendLine($"== {Path(c.transform)} enabled={c.enabled}");
            Dump(o, typeof(CustomContactFriction), c, "  ");
        }
        o.AppendLine("== statics");
        Dump(o, typeof(CustomContactFriction), null, "  ");
    }
}
