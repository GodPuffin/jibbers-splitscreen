// What shows the TrickTracker: its OnGlobalToggler's fields and values, and buf's instance fields.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static void Dump(StringBuilder o, Il2CppSystem.Object c, Type t)
    {
        for (; t != null && t.Assembly == typeof(RagdollController).Assembly; t = t.BaseType)
        {
            o.AppendLine($"  [{t.Name}]");
            foreach (var p in t.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (p.GetMethod == null || p.GetIndexParameters().Length > 0) continue;
                string v;
                try { var x = p.GetValue(Activator.CreateInstance(t, c.Pointer)); v = x == null ? "null" : x is UnityEngine.Object u ? $"{u.name} ({u.GetIl2CppType().Name})" : x.ToString(); }
                catch (Exception e) { v = "!" + e.GetType().Name; }
                o.AppendLine($"    {p.PropertyType.Name} {p.Name} = {v}");
            }
        }
    }

    public static void Run(StringBuilder o)
    {
        var tracker = GameObject.Find("UI/MainCanvas/Overlay/InGameOverlay/TrickTracker");
        if (tracker == null)
        {
            foreach (var t in UnityEngine.Object.FindObjectsOfType<RectTransform>(true)) if (t.name == "TrickTracker") { tracker = t.gameObject; break; }
        }
        if (tracker == null) { o.AppendLine("no tracker"); return; }
        o.AppendLine($"active {tracker.activeSelf} / {tracker.activeInHierarchy}");
        foreach (var c in tracker.GetComponents<MonoBehaviour>())
        {
            var name = c.GetIl2CppType().Name;
            o.AppendLine(name);
            var t = typeof(RagdollController).Assembly.GetType(c.GetIl2CppType().FullName);
            if (t != null) Dump(o, c, t);
        }
    }
}
