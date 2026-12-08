// Native field offsets of the classes CustomContactFriction's physics step touches, straight from il2cpp metadata
// (all fields, including any the interop assemblies leave out), so the offline disassembly can be read.
// Reads metadata only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;

public static class Script
{
    static string Str(IntPtr p) => p == IntPtr.Zero ? "?" : Marshal.PtrToStringAnsi(p);

    public static void Run(StringBuilder o)
    {
        var names = new[] { "CustomContactFriction", "RagdollController", "jx", "ki", "SegmentSki", "SkiPart", "RagdollPart", "Pole",
                            "Surface", "TerrainPainter", "RagdollSpawner", "MjBody", "MjGeom" };
        foreach (var name in names)
        {
            IntPtr k = IntPtr.Zero;
            foreach (var asm in new[] { "Assembly-CSharp.dll", "Mujoco.dll", "Unity.Mujoco.dll" })
            {
                try { k = IL2CPP.GetIl2CppClass(asm, name == "MjBody" || name == "MjGeom" ? "Mujoco" : "", name); } catch { }
                if (k != IntPtr.Zero) break;
            }
            if (k == IntPtr.Zero) { o.AppendLine($"== {name}: no class"); continue; }
            var parent = IL2CPP.il2cpp_class_get_parent(k);
            o.AppendLine($"== {name} : {Str(IL2CPP.il2cpp_class_get_name(parent))} instance size {IL2CPP.il2cpp_class_instance_size(k):X}");
            var rows = new List<(uint off, string line)>();
            IntPtr iter = IntPtr.Zero, f;
            while ((f = IL2CPP.il2cpp_class_get_fields(k, ref iter)) != IntPtr.Zero)
            {
                var flags = IL2CPP.il2cpp_field_get_flags(f);
                bool st = (flags & 0x10) != 0;
                var off = IL2CPP.il2cpp_field_get_offset(f);
                var type = Str(IL2CPP.il2cpp_type_get_name(IL2CPP.il2cpp_field_get_type(f)));
                rows.Add((st ? 0x100000u + off : off, $"  {(st ? "static " : "")}{off:X} {type} {Str(IL2CPP.il2cpp_field_get_name(f))}"));
            }
            foreach (var r in rows.OrderBy(r => r.off)) o.AppendLine(r.line);
        }
    }
}
