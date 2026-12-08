// Who reacts to tricks: types with methods or fields that use TrickLandedEvent / TrickPerformedEvent, and every text
// element in the scene with its canvas path and current text (to spot the announcer).
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static string PathOf(Transform p) { string path = p.name; while (p.parent != null) { p = p.parent; path = p.name + "/" + path; } return path; }

    public static void Run(StringBuilder o)
    {
        var asm = typeof(RagdollController).Assembly;
        Type[] types;
        try { types = asm.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
        var hits = new[] { "TrickLandedEvent", "TrickPerformedEvent" };
        foreach (var t in types)
        {
            var found = new System.Collections.Generic.List<string>();
            foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                ParameterInfo[] ps;
                try { ps = m.GetParameters(); } catch { continue; }
                if (ps.Any(p => hits.Any(h => p.ParameterType.Name.Contains(h))) || hits.Any(h => m.ReturnType.Name.Contains(h)))
                    found.Add($"{m.Name}({string.Join(",", ps.Select(p => p.ParameterType.Name))})");
            }
            foreach (var p in t.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                if (hits.Any(h => p.PropertyType.Name.Contains(h))) found.Add($"field {p.PropertyType.Name} {p.Name}");
            if (found.Count > 0) o.AppendLine($"{t.FullName}: {string.Join("; ", found.Take(12))}");
        }
        o.AppendLine("--- texts");
        var texts = UnityEngine.Object.FindObjectsOfType<TMPro.TMP_Text>(true);
        foreach (var x in texts)
        {
            var path = PathOf(x.transform);
            if (path.Contains("SettingsMenu") || path.Contains("Menu/") || path.Contains("KeyboardVisualizer")) continue;
            var txt = (x.text ?? "").Replace("\n", "\\n");
            if (txt.Length > 60) txt = txt.Substring(0, 60);
            o.AppendLine($"{(x.gameObject.activeInHierarchy ? "+" : "-")} {path} '{txt}'");
        }
    }
}
