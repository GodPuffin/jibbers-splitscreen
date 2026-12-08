// Shows MapLoadEvent's members and the element types of the spawner's spawn point collections.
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
        const BindingFlags F = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var fto = typeof(RagdollSpawner).GetMethod("fto", F);
        var t = fto.GetParameters()[0].ParameterType;
        o.AppendLine($"{t.FullName} in {t.Assembly.GetName().Name}, base {t.BaseType?.Name}");
        foreach (var p in t.GetProperties(F)) o.AppendLine($"  prop {p.PropertyType.FullName} {p.Name}");
        foreach (var f in t.GetFields(F)) if (!f.Name.StartsWith("NativeFieldInfoPtr")) o.AppendLine($"  field {f.FieldType.FullName} {f.Name}");
        foreach (var n in new[] { "yqu", "yqv", "yrd", "yre", "blge", "blgh" })
        {
            var p = typeof(RagdollSpawner).GetProperty(n, F);
            o.AppendLine($"RagdollSpawner.{n}: {p?.PropertyType}");
        }
        foreach (var m in typeof(RagdollSpawner).GetMethods(F).Where(m => m.GetParameters().Any(p => p.ParameterType.Name.Contains("SpawnPoint") || p.ParameterType.IsArray || p.ParameterType.Name.Contains("Array"))))
            o.AppendLine($"  method {m.Name}({string.Join(", ", m.GetParameters().Select(p => p.ParameterType.ToString()))})");
    }
}
