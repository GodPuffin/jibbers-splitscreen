// What one call of each primitive the per-rider switch uses costs on the game's heap and in time: 20000 calls each,
// IL2CPP used-heap growth per call (a collection in between spoils a row; it's marked).
using System;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;
using UnityEngine.Profiling;

public static class Script
{
    static void Measure(StringBuilder o, string what, Action a, int n = 20000)
    {
        a();
        long gc0 = Il2CppSystem.GC.CollectionCount(0);
        long u0 = Profiler.GetMonoUsedSizeLong();
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < n; i++) a();
        sw.Stop();
        long u1 = Profiler.GetMonoUsedSizeLong();
        long gc1 = Il2CppSystem.GC.CollectionCount(0);
        o.AppendLine($"  {what}: {(u1 - u0) / (double)n:F1} bytes, {sw.Elapsed.TotalMilliseconds * 1000 / n:F2} us a call{(gc1 != gc0 ? " (a collection ran)" : "")}");
    }

    static MethodInfo AccessTools_Method(Type t, string n) => t.GetMethod(n, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

    public static void Run(StringBuilder o)
    {
        Assembly mod = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies()) if (a.GetName().Name == "JibbersSplitscreen") mod = a;
        var gr = mod.GetType("JibbersSplitscreen.GameRegistry");
        var refs = mod.GetType("JibbersSplitscreen.Refs");
        var d = gr.GetMethod("Get", BindingFlags.NonPublic | BindingFlags.Static, null, Type.EmptyTypes, null).Invoke(null, null) as Il2CppSystem.Collections.Generic.Dictionary<Il2CppSystem.Type, MonoBehaviour>;
        var key = Il2CppType.Of<FollowCam>();
        MonoBehaviour cam = null;
        d.TryGetValue(key, out cam);
        o.AppendLine($"registry has FollowCam: {cam != null}");
        var alive = (Func<object, bool>)Delegate.CreateDelegate(typeof(Func<object, bool>), refs.GetMethod("Alive", BindingFlags.NonPublic | BindingFlags.Static));
        var ptrOf = (Func<object, IntPtr>)Delegate.CreateDelegate(typeof(Func<object, IntPtr>), refs.GetMethod("PtrOf", BindingFlags.NonPublic | BindingFlags.Static));
        Measure(o, "nothing", () => { });
        Measure(o, "registry[key] = same", () => d[key] = cam);
        Measure(o, "registry.TryGetValue", () => d.TryGetValue(key, out var _));
        Measure(o, "registry.ContainsKey", () => d.ContainsKey(key));
        Measure(o, "Refs.Alive", () => alive(cam));
        Measure(o, "Refs.PtrOf", () => ptrOf(cam));
        Measure(o, "cam.Pointer", () => { var p = cam.Pointer; });
        Measure(o, "Unity ==", () => { bool b = cam != null; });
        Measure(o, "cam.transform", () => { var t = cam.transform; });
        Measure(o, "Il2CppSystem.GC.CollectionCount", () => Il2CppSystem.GC.CollectionCount(0));
        var camPtr = cam.Pointer;
        Measure(o, "new FollowCam(ptr) wrapper", () => { var w = new FollowCam(camPtr); });
        var fu = AccessTools_Method(typeof(FollowCam), "LateUpdate");
        o.AppendLine($"  (FollowCam.LateUpdate found: {fu != null})");
        var router = mod.GetType("JibbersSplitscreen.InputRouter");
        var statics = router.GetField("statics", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        var apply = (Action<int>)Delegate.CreateDelegate(typeof(Action<int>), statics, statics.GetType().GetMethod("Apply", BindingFlags.NonPublic | BindingFlags.Instance));
        var rs = statics.GetType();
        var slots = (System.Collections.IList)rs.GetField("slots", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(statics);
        foreach (var sl in slots)
        {
            var t = sl.GetType();
            var prop = t.GetField("Prop", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(sl) as PropertyInfo;
            var k = t.GetField("Key", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(sl);
            var field = (IntPtr)t.GetProperty("Field", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(sl);
            o.AppendLine($"  slot {(prop != null ? prop.DeclaringType.Name + "." + prop.Name + " (" + prop.PropertyType.Name + ")" : "registry")}: field 0x{field.ToInt64():X}");
        }
        Measure(o, "Apply(1) + Apply(0)", () => { apply(1); apply(0); }, 1000); Measure(o, "Apply(1) + Apply(0) again", () => { apply(1); apply(0); }, 1000);
        var readStatic = (Func<IntPtr, IntPtr>)Delegate.CreateDelegate(typeof(Func<IntPtr, IntPtr>), refs.GetMethod("ReadStatic", BindingFlags.NonPublic | BindingFlags.Static));
        var getReg = Array.Find(gr.GetMethods(BindingFlags.NonPublic | BindingFlags.Static), m => m.Name == "Get" && m.GetParameters().Length == 1);
        var regArgs = new object[] { IntPtr.Zero };
        Measure(o, "GameRegistry.Get(out ptr) by reflection", () => getReg.Invoke(null, regArgs));
    }
}
