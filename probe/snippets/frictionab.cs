// A/B switches for the mod's per-rider friction passes at runtime (JibbersSplitscreen.SharedFriction):
//   Passes:  false sets `broken` (the game's own step runs);
//   Values:  false empties `ranges` (riders share the step's carried values; saved first, restored on true).
// Also prints the carried value ranges with their field names.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;

public static class Script
{
    const bool Passes = true;
    const bool Values = false;
    static object saved;

    public static void Run(StringBuilder o)
    {
        Type t = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen") t = a.GetType("JibbersSplitscreen.SharedFriction");
        if (t == null) { o.AppendLine("SharedFriction not found"); return; }
        const BindingFlags S = BindingFlags.NonPublic | BindingFlags.Static;
        var broken = t.GetField("broken", S);
        var ranges = t.GetField("ranges", S);
        var store = AppDomain.CurrentDomain.GetData("frictionab.ranges");
        var cur = (Array)ranges.GetValue(null);
        if (store == null && cur.Length > 0) { AppDomain.CurrentDomain.SetData("frictionab.ranges", cur); store = cur; }
        // names of the carried fields
        var klass = Il2CppClassPointerStore<CustomContactFriction>.NativeClassPtr;
        var names = new Dictionary<int, string>();
        IntPtr iter = IntPtr.Zero, f;
        while ((f = IL2CPP.il2cpp_class_get_fields(klass, ref iter)) != IntPtr.Zero)
            if ((IL2CPP.il2cpp_field_get_flags(f) & 0x10) == 0)
                names[(int)IL2CPP.il2cpp_field_get_offset(f)] = Marshal.PtrToStringAnsi(IL2CPP.il2cpp_field_get_name(f));
        if (store != null)
            foreach (var r in (Array)store)
            {
                var (off, size) = ((int, int))r;
                o.Append($"0x{off:X}:{size}:{(names.TryGetValue(off, out var n) ? n : "?")} ");
            }
        o.AppendLine();
        o.AppendLine($"before: broken={broken.GetValue(null)} ranges={cur.Length}");
        broken.SetValue(null, !Passes);
        ranges.SetValue(null, Values && store != null ? store : Array.CreateInstance(cur.GetType().GetElementType(), 0));
        o.AppendLine($"after: broken={broken.GetValue(null)} ranges={((Array)ranges.GetValue(null)).Length}");
    }
}
