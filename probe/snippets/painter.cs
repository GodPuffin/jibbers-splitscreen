// The snow painter (TerrainPainter) and the friction component's snow state: fields with native offsets and values
// (instance and static), its methods' signatures, and the riders' positions. Reads only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static string Str(IntPtr p) => p == IntPtr.Zero ? "?" : Marshal.PtrToStringAnsi(p);

    static string Show(object v)
    {
        switch (v)
        {
            case null: return "null";
            case Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<int> a: return $"int[{a.Length}] {string.Join(",", a.Take(8))}";
            case Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<float> a: return $"float[{a.Length}] {string.Join(",", a.Take(8).Select(x => x.ToString("F2")))}";
            case Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte> a: return $"byte[{a.Length}]";
            case Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<bool> a: return $"bool[{a.Length}] {string.Join(",", a.Take(8))}";
            case UnityEngine.Object u: return $"{u.GetIl2CppType().Name} '{(u != null ? u.name : "destroyed")}'";
            case Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase b: return b.GetType().Name;
            default: return v.ToString();
        }
    }

    static void Dump(StringBuilder o, Type t, string asmName, object inst)
    {
        var k = IL2CPP.GetIl2CppClass(asmName, t.Namespace ?? "", t.Name);
        IntPtr iter = IntPtr.Zero, f;
        var offsets = new Dictionary<string, int>();
        var statics = new HashSet<string>();
        while (k != IntPtr.Zero && (f = IL2CPP.il2cpp_class_get_fields(k, ref iter)) != IntPtr.Zero)
        {
            string n = Str(IL2CPP.il2cpp_field_get_name(f));
            if ((IL2CPP.il2cpp_field_get_flags(f) & 0x10) != 0) statics.Add(n);
            offsets[n] = (int)IL2CPP.il2cpp_field_get_offset(f);
        }
        o.AppendLine($"== {t.Name}");
        foreach (var p in t.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).OrderBy(p => offsets.TryGetValue(p.Name, out int x) ? x : 99999))
        {
            if (p.GetIndexParameters().Length > 0 || p.GetMethod == null) continue;
            bool st = p.GetMethod.IsStatic;
            if (!st && inst == null) continue;
            object v;
            try { v = p.GetValue(st ? null : inst); } catch (Exception e) { v = "!" + e.GetType().Name; }
            o.AppendLine($"  {(offsets.TryGetValue(p.Name, out int off) ? off.ToString("X") : "?")}{(st ? " static" : "")} {p.PropertyType.Name} {p.Name} = {Show(v)}");
        }
        foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            if (!m.IsSpecialName) o.AppendLine($"  method {(m.IsStatic ? "static " : "")}{m.ReturnType.Name} {m.Name}({string.Join(", ", m.GetParameters().Select(q => q.ParameterType.Name))})");
    }

    public static void Run(StringBuilder o)
    {
        var painters = UnityEngine.Object.FindObjectsOfType<TerrainPainter>();
        o.AppendLine($"{painters.Length} TerrainPainter(s)");
        Dump(o, typeof(TerrainPainter), "Assembly-CSharp.dll", painters.Length > 0 ? painters[0] : null);
    }
}
