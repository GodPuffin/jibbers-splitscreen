// The TrickTracker: its hierarchy and components, the classes that take TrickPerformedEvent (bh, qz, buf) with their
// fields and live instances, and the event's own fields.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static string PathOf(Transform p) { string path = p.name; while (p.parent != null) { p = p.parent; path = p.name + "/" + path; } return path; }

    static void Tree(StringBuilder o, Transform t, int depth, int max)
    {
        var comps = t.GetComponents<Component>();
        var names = string.Join(",", comps.Select(c => c.GetIl2CppType().Name).Where(n => n != "CanvasRenderer"));
        var rt = t.TryCast<RectTransform>();
        string r = rt != null ? $" anchor {rt.anchorMin}-{rt.anchorMax} pivot {rt.pivot} pos {rt.anchoredPosition} size {rt.sizeDelta}" : "";
        o.AppendLine($"{new string(' ', depth * 2)}{t.name}{(t.gameObject.activeSelf ? "" : " (off)")} [{names}]{r}");
        if (depth >= max) return;
        for (int i = 0; i < t.childCount; i++) Tree(o, t.GetChild(i), depth + 1, max);
    }

    static void Describe(StringBuilder o, Type t)
    {
        o.AppendLine($"== {t.FullName} : {t.BaseType?.Name}");
        foreach (var p in t.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            o.AppendLine($"   {(p.GetMethod != null && p.GetMethod.IsStatic ? "static " : "")}{p.PropertyType.Name} {p.Name}");
        foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            if (m.Name.StartsWith("get_") || m.Name.StartsWith("set_")) continue;
            string ps;
            try { ps = string.Join(",", m.GetParameters().Select(p => p.ParameterType.Name)); } catch { ps = "?"; }
            o.AppendLine($"   {(m.IsStatic ? "static " : "")}{m.ReturnType.Name} {m.Name}({ps})");
        }
        if (typeof(Component).IsAssignableFrom(t))
        {
            var objs = UnityEngine.Object.FindObjectsOfType(Il2CppInterop.Runtime.Il2CppType.From(t), true);
            foreach (var x in objs) o.AppendLine($"   live: {PathOf(x.Cast<Component>().transform)}");
        }
    }

    public static void Run(StringBuilder o)
    {
        var tracker = GameObject.Find("UI/MainCanvas/Overlay/InGameOverlay/TrickTracker");
        if (tracker != null) Tree(o, tracker.transform, 0, 5);
        var asm = typeof(RagdollController).Assembly;
        foreach (var n in new[] { "bh", "qz", "buf", "TrickPerformedEvent", "TrickLandedEvent" })
        {
            Type[] all; try { all = asm.GetTypes(); } catch (ReflectionTypeLoadException e) { all = e.Types.Where(x => x != null).ToArray(); }
            var t = all.FirstOrDefault(x => x.FullName == n);
            if (t != null) Describe(o, t); else o.AppendLine($"no {n}");
        }
    }
}
