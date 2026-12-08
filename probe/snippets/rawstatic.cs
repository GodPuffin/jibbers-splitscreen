// Checks the raw static access the mod uses: reads the game's service registry static raw and through Il2CppInterop,
// writes a different object raw (the registry's own class object... no: a fresh dictionary), reads back both ways,
// and restores the original at once (nothing else runs in between: this is all on the main thread).
using System;
using System.Reflection;
using System.Text;
using Il2CppInterop.Common;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static unsafe class Script
{
    public static void Run(StringBuilder o)
    {
        PropertyInfo prop = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen")
            {
                var gr = a.GetType("JibbersSplitscreen.GameRegistry");
                prop = gr.GetField("prop", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null) as PropertyInfo;
            }
        if (prop == null) { o.AppendLine("registry property not found"); return; }
        var f = Il2CppInteropUtils.GetIl2CppFieldInfoPointerFieldForGeneratedFieldAccessor(prop.GetMethod);
        var field = (IntPtr)f.GetValue(null);
        IntPtr raw = IntPtr.Zero;
        IL2CPP.il2cpp_field_static_get_value(field, &raw);
        var viaProp = prop.GetValue(null) as Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase;
        o.AppendLine($"{prop.DeclaringType.Name}.{prop.Name}: raw 0x{raw.ToInt64():X}, property 0x{viaProp?.Pointer.ToInt64() ?? 0:X}");
        var other = new Il2CppSystem.Collections.Generic.Dictionary<Il2CppSystem.Type, MonoBehaviour>();
        IntPtr op = other.Pointer;
        IL2CPP.il2cpp_field_static_set_value(field, (void*)op);
        IntPtr raw2 = IntPtr.Zero;
        IL2CPP.il2cpp_field_static_get_value(field, &raw2);
        IL2CPP.il2cpp_field_static_set_value(field, (void*)raw);   // restore
        IntPtr raw3 = IntPtr.Zero;
        IL2CPP.il2cpp_field_static_get_value(field, &raw3);
        o.AppendLine($"wrote 0x{op.ToInt64():X} raw, read back 0x{raw2.ToInt64():X}: {(raw2 == op ? "stores the object itself" : "WRONG")}; restored 0x{raw3.ToInt64():X} ({(raw3 == raw ? "ok" : "NOT RESTORED")})");
    }
}
