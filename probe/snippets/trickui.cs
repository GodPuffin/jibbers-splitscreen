// Where the trick announcement lives: the game's types whose names mention tricks, combos, scores or popups (with their
// instance fields of text, rider or transform types), the scene objects that carry them, and the HUD canvas hierarchy.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static void Tree(StringBuilder o, Transform t, int depth, int max)
    {
        var comps = t.GetComponents<Component>();
        var names = string.Join(",", comps.Select(c => c.GetIl2CppType().Name).Where(n => n != "RectTransform" && n != "CanvasRenderer"));
        o.AppendLine($"{new string(' ', depth * 2)}{t.name}{(t.gameObject.activeSelf ? "" : " (off)")} [{names}]");
        if (depth >= max) return;
        for (int i = 0; i < t.childCount; i++) Tree(o, t.GetChild(i), depth + 1, max);
    }

    public static void Run(StringBuilder o)
    {
        var asm = typeof(RagdollController).Assembly;
        Type[] types;
        try { types = asm.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
        foreach (var t in types)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(t.Name, "Trick|Combo|Score|Announce|Popup|Points|Style", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) continue;
            if (t.IsNested && !typeof(Component).IsAssignableFrom(t)) continue;
            var fields = t.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Where(p => p.PropertyType.Name.Contains("Text") || p.PropertyType == typeof(RagdollController) || p.PropertyType.Name.Contains("Transform") || p.PropertyType.Name.Contains("Canvas") || p.PropertyType.Name.Contains("Animator"))
                .Select(p => $"{p.PropertyType.Name} {p.Name}");
            int live = 0;
            string where = "";
            if (typeof(Component).IsAssignableFrom(t))
            {
                try
                {
                    var objs = UnityEngine.Object.FindObjectsOfType(Il2CppInterop.Runtime.Il2CppType.From(t), true);
                    live = objs.Length;
                    where = string.Join("; ", objs.Take(4).Select(x => { var c = x.Cast<Component>(); var p = c.transform; string path = p.name; while (p.parent != null) { p = p.parent; path = p.name + "/" + path; } return path; }));
                }
                catch (Exception e) { where = "!" + e.Message; }
            }
            o.AppendLine($"{t.FullName} ({(typeof(Component).IsAssignableFrom(t) ? "component" : "class")}, {live} live{(where != "" ? ": " + where : "")}) {string.Join(", ", fields)}");
        }
        var canvas = GameObject.Find("UI/MainCanvas");
        if (canvas != null) { o.AppendLine("--- UI/MainCanvas"); Tree(o, canvas.transform, 0, 2); }
    }
}
