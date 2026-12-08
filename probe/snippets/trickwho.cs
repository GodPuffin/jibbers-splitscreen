// Who on a rider owns the trick machinery: game types (components or not) with fields of bh, TrickState, TrickProfile,
// TrickSample or ke, and which of them are components on player 1's rider.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var asm = typeof(RagdollController).Assembly;
        Type[] types;
        try { types = asm.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
        var wanted = new[] { "kg", "ki", "kj" };
        var rider = GameObject.Find("Bodies/SkiCharacter");
        var onRider = rider != null ? rider.GetComponentsInChildren<MonoBehaviour>(true).Select(c => c.GetIl2CppType().FullName).Distinct().ToList() : new System.Collections.Generic.List<string>();
        foreach (var t in types)
        {
            var hits = t.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .Where(p => wanted.Any(w => p.PropertyType.Name == w || (p.PropertyType.IsGenericType && p.PropertyType.GetGenericArguments().Any(g => g.Name == w))))
                .Select(p => $"{p.PropertyType.Name}{(p.PropertyType.IsGenericType ? "<" + string.Join(",", p.PropertyType.GetGenericArguments().Select(g => g.Name)) + ">" : "")} {p.Name}");
            if (!hits.Any()) continue;
            bool comp = typeof(Component).IsAssignableFrom(t);
            o.AppendLine($"{t.FullName}{(comp ? " (component" + (onRider.Contains(t.FullName) ? ", on rider" : "") + ")" : "")}: {string.Join("; ", hits.Take(8))}");
        }
    }
}
