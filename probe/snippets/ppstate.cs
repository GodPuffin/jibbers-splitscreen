// pp.ibi<T>() looks like a service locator. Lists pp's static dictionaries (key/value types, counts) and the entries
// of those holding Unity objects, alive or dead.
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Common;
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
            if (!u) return $"DEAD {u.GetIl2CppType().Name}";
            var c = u.TryCast<Component>();
            return c != null ? $"{u.GetIl2CppType().Name}@{c.transform.root.name}/{c.name}" : $"{u.GetIl2CppType().Name}:{u.name}";
        }
        if (v is Il2CppSystem.Type ty) return "typeof " + ty.FullName;
        if (v is Il2CppSystem.Object io) { try { return io.GetIl2CppType().Name + ":" + io.ToString(); } catch { } }
        return v.ToString();
    }

    public static void Run(StringBuilder o)
    {
        var ibi = typeof(pp).GetMethod("ibi", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        o.AppendLine($"pp.ibi: {ibi}; generic args {string.Join(",", ibi.GetGenericArguments().Select(a => a.Name + ":" + string.Join("/", a.GetGenericParameterConstraints().Select(c => c.Name))))}");
        foreach (var p in typeof(pp).GetProperties(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            if (p.GetMethod == null || p.GetIndexParameters().Length > 0 || !p.PropertyType.IsGenericType) continue;
            FieldInfo native = null;
            try { native = Il2CppInteropUtils.GetIl2CppFieldInfoPointerFieldForGeneratedFieldAccessor(p.GetMethod); } catch { }
            if (native == null) continue;
            var args = p.PropertyType.GetGenericArguments();
            object d; try { d = p.GetValue(null); } catch { continue; }
            if (d == null) continue;
            int count = -1; try { count = (int)p.PropertyType.GetProperty("Count").GetValue(d); } catch { }
            o.AppendLine($"pp.{p.Name}: {p.PropertyType.Name}<{string.Join(",", args.Select(a => a.Name))}> count {count}");
            if (p.PropertyType.Name != "Dictionary`2" || count <= 0 || count > 40) continue;
            bool interesting = args.Any(a => typeof(UnityEngine.Object).IsAssignableFrom(a) || a == typeof(Il2CppSystem.Object) || a == typeof(Il2CppSystem.Type));
            if (!interesting) continue;
            try
            {
                var keys = p.PropertyType.GetProperty("Keys").GetValue(d);
                var en = keys.GetType().GetMethod("GetEnumerator").Invoke(keys, null);
                var moveNext = en.GetType().GetMethod("MoveNext"); var current = en.GetType().GetProperty("Current");
                var item = p.PropertyType.GetProperty("Item");
                while ((bool)moveNext.Invoke(en, null))
                {
                    var k = current.GetValue(en);
                    object v; try { v = item.GetValue(d, new[] { k }); } catch (Exception e) { v = "!" + (e.InnerException ?? e).Message; }
                    o.AppendLine($"   {Show(k)} -> {Show(v)}");
                }
            }
            catch (Exception e) { o.AppendLine("   enumerate failed: " + (e.InnerException ?? e).Message); }
        }
    }
}
