// Field flags and offsets of RagdollSpawner's and Drone's static fields (read only; nothing is written).
using System;
using System.Reflection;
using System.Text;
using Il2CppInterop.Common;
using Il2CppInterop.Runtime;
using SplitProbe;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        foreach (var t in new[] { typeof(RagdollSpawner), typeof(Drone) })
            foreach (var p in t.GetProperties(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (p.GetMethod == null) continue;
                FieldInfo f = null;
                try { f = Il2CppInteropUtils.GetIl2CppFieldInfoPointerFieldForGeneratedFieldAccessor(p.GetMethod); } catch { }
                if (f == null) continue;
                var field = (IntPtr)f.GetValue(null);
                int flags = IL2CPP.il2cpp_field_get_flags(field);
                uint offset = IL2CPP.il2cpp_field_get_offset(field);
                o.AppendLine($"{t.Name}.{p.Name} : {p.PropertyType.Name} flags=0x{flags:X} offset={(offset == uint.MaxValue ? "thread-static" : offset.ToString())}");
            }
    }
}
