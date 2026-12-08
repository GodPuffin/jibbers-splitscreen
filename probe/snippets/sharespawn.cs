// Copies player 1's spawner's spawn point fields (the list, arrays and menu entries kept alongside it, the chosen point)
// into player 2's spawner, as the mod's ShareSpawnPoints does.
using System;
using System.Reflection;
using System.Text;
using Il2CppInterop.Common;
using Il2CppInterop.Runtime.InteropTypes;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        RagdollSpawner s1 = null, s2 = null;
        foreach (var s in H.All<RagdollSpawner>()) if (s.transform.name.EndsWith("(P2)")) s2 = s; else s1 = s;
        const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        foreach (var p in typeof(RagdollSpawner).GetProperties(F))
        {
            var type = p.PropertyType;
            bool spawnPoints = (type.FullName ?? "").Contains("SpawnPoint");
            bool collection = typeof(Il2CppObjectBase).IsAssignableFrom(type) &&
                (type.Name.StartsWith("Il2CppReferenceArray") || type.Name.StartsWith("Il2CppStructArray") || type.Name.StartsWith("Dictionary") || type.Name.StartsWith("List"));
            if (!(spawnPoints || collection) || p.GetMethod == null || p.SetMethod == null) continue;
            FieldInfo native = null;
            try { native = Il2CppInteropUtils.GetIl2CppFieldInfoPointerFieldForGeneratedFieldAccessor(p.GetMethod); } catch { }
            if (native == null) continue;
            if (type.Name.StartsWith("Nullable")) { o.AppendLine($"skipped {p.Name} ({type.Name})"); continue; }
            try { p.SetValue(s2, p.GetValue(s1)); o.AppendLine($"shared {p.Name} ({type.Name})"); }
            catch (Exception e) { o.AppendLine($"failed {p.Name}: {e.InnerException?.Message ?? e.Message}"); }
        }
    }
}
