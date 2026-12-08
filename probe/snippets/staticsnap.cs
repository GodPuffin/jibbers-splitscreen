// Writes the static field values of the rider's game component types (plus Manager, FollowCam, PlayerSpawner) to
// BepInEx/probe/out/statics-<n>.txt, for diffing two moments. Reading every game type's statics crashed the runtime,
// so this sticks to the types the mod's statics routing already reads, and writes each line as it goes.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Common;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static string Show(object v)
    {
        if (v == null) return "null";
        if (v is UnityEngine.Object u)
        {
            if (u.Pointer == IntPtr.Zero) return "null";
            if (!u) return "DEAD";
            var c = u.TryCast<Component>();
            return c != null ? $"{u.GetIl2CppType().Name}@{c.transform.name}" : $"{u.GetIl2CppType().Name}:{u.name}";
        }
        if (v is Il2CppObjectBase b)
        {
            if (b.Pointer == IntPtr.Zero) return "null";
            var t = v.GetType();
            var count = t.GetProperty("Count") ?? t.GetProperty("Length");
            if (count != null) { try { return $"{t.Name}[{count.GetValue(v)}]@{b.Pointer}"; } catch { } }
            return $"{t.Name}@{b.Pointer}";
        }
        return v.ToString();
    }

    static readonly Assembly Game = typeof(RagdollController).Assembly;

    static Type Interop(Component c)
    {
        var name = c.GetIl2CppType().FullName;
        return Game.GetType(name) ?? AppDomain.CurrentDomain.GetAssemblies().Select(a => { try { return a.GetType(name); } catch { return null; } })
            .FirstOrDefault(t => t != null && typeof(Il2CppObjectBase).IsAssignableFrom(t));
    }

    static bool IsGame(Type t) => t != null && (t.Assembly == Game || t.Assembly.GetName().Name == "Assembly-CSharp-firstpass");

    public static void Run(StringBuilder o)
    {
        FollowCam cam = null;
        foreach (var x in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<FollowCam>(), false))
        {
            var f = x.Cast<FollowCam>();
            if (f.targetRagdoll != null) { cam = f; break; }
        }
        if (cam == null) { o.AppendLine("no FollowCam with a rider"); return; }
        var root = cam.targetRagdoll.transform;
        var types = new List<Type>();
        foreach (var c in root.GetComponentsInChildren(Il2CppType.Of<Component>(), true))
            for (var t = Interop(c); IsGame(t); t = t.BaseType)
                if (!types.Contains(t)) types.Add(t);
        foreach (var t in new[] { typeof(Manager), typeof(FollowCam), typeof(PlayerSpawner), typeof(RagdollSpawner) })
            if (!types.Contains(t)) types.Add(t);
        types.Sort((a, b) => string.CompareOrdinal(a.FullName, b.FullName));

        int n = Directory.GetFiles(Path.Combine(Plugin.Dir, "out"), "statics-*.txt").Length + 1;
        var file = Path.Combine(Plugin.Dir, "out", $"statics-{n}.txt");
        int lines = 0;
        using (var w = new StreamWriter(file) { AutoFlush = true })
        {
            foreach (var t in types)
            {
                if (t.IsGenericTypeDefinition || t.ContainsGenericParameters) continue;
                w.WriteLine($"# {t.FullName}");
                foreach (var p in t.GetProperties(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    if (p.GetMethod == null || p.GetIndexParameters().Length > 0) continue;
                    FieldInfo native = null;
                    try { native = Il2CppInteropUtils.GetIl2CppFieldInfoPointerFieldForGeneratedFieldAccessor(p.GetMethod); } catch { }
                    if (native == null) continue;
                    if (p.PropertyType.IsGenericType && p.PropertyType.GetGenericTypeDefinition() == typeof(Il2CppSystem.Nullable<>)) { w.WriteLine($"{t.Name}.{p.Name} = (nullable, skipped)"); continue; }
                    string v; try { v = Show(p.GetValue(null)); } catch (Exception e) { v = "!" + (e.InnerException ?? e).GetType().Name; }
                    w.WriteLine($"{t.Name}.{p.Name} ({p.PropertyType.Name}) = {v}");
                    lines++;
                }
            }
        }
        o.AppendLine($"rider {root.name}; {types.Count} types, {lines} statics written to {file}");
    }
}
