// What RagdollSpawner.Update sphere-casts from: the obfuscated static getter it calls before the cast
// (BouruesWkgmkzEPBgCOVNaJrUISN.XRdHatsLlODmDhfqTLudOTjhBUVvA in build 27195833). Its signature, what it returns now,
// and Camera.main for comparison. Calls only that getter.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static string Path(Transform t)
    {
        if (t == null) return "null";
        var s = t.name;
        for (var x = t.parent; x != null; x = x.parent) s = x.name + "/" + s;
        return s;
    }

    static string Describe(object v)
    {
        if (v == null) return "null";
        if (v is Component c) return $"{c.GetIl2CppType().Name} {Path(c.transform)} #{c.GetInstanceID()}";
        if (v is GameObject g) return $"GameObject {Path(g.transform)} #{g.GetInstanceID()}";
        return v.GetType().Name + " " + v;
    }

    public static void Run(StringBuilder o)
    {
        var asm = typeof(RagdollSpawner).Assembly;
        Type t = null; foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) { Type[] ts; try { ts = a.GetTypes(); } catch (ReflectionTypeLoadException e) { ts = e.Types.Where(x => x != null).ToArray(); } t = ts.FirstOrDefault(x => x.Name == "BouruesWkgmkzEPBgCOVNaJrUISN"); if (t != null) { o.AppendLine("in " + a.GetName().Name); break; } }
        if (t == null) { o.AppendLine("no type"); return; }
        o.AppendLine($"type {t.FullName} : {t.BaseType?.Name}");
        foreach (var m in t.GetMethods(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            o.AppendLine($"  {(m.IsStatic ? "static " : "")}{m.ReturnType.Name} {m.Name}({string.Join(",", m.GetParameters().Select(p => p.ParameterType.Name))})");
        foreach (var p in t.GetProperties(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            object v; try { v = p.GetValue(null); } catch (Exception e) { v = "? " + e.Message; }
            o.AppendLine($"  static prop {p.PropertyType.Name} {p.Name} = {Describe(v)}");
        }
        var g = t.GetMethod("XRdHatsLlODmDhfqTLudOTjhBUVvA", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        if (g != null && g.GetParameters().Length == 0)
        {
            object v; try { v = g.Invoke(null, null); } catch (Exception e) { v = "? " + (e.InnerException ?? e).Message; }
            o.AppendLine($"XRdHats() = {Describe(v)}");
        }
        o.AppendLine($"Camera.main = {Describe(Camera.main)}");
    }
}

