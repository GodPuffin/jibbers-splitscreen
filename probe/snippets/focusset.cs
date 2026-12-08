// Which snow painter method moves its focus (wec): a prefix and postfix on each of its methods with simple parameters
// (no ref, no collections) compare wec before and after, for 3 s; then they're removed and the methods that moved it are
// logged with how often, by which rider's code (the input routing's current rider), and the last value.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static readonly Stack<Vector2> before = new Stack<Vector2>();
    static readonly Dictionary<string, (int n, string last)> moved = new Dictionary<string, (int, string)>();
    static readonly Dictionary<string, int> calls = new Dictionary<string, int>();
    static PropertyInfo current;

    public static void Pre() { var tp = TerrainPainter._wcx_k__BackingField; before.Push(tp != null ? tp.wec : Vector2.zero); }

    public static void Post(MethodBase __originalMethod)
    {
        var tp = TerrainPainter._wcx_k__BackingField;
        var b = before.Count > 0 ? before.Pop() : Vector2.zero;
        string name = __originalMethod.Name;
        calls[name] = calls.TryGetValue(name, out int c) ? c + 1 : 1;
        if (tp == null) return;
        var a = tp.wec;
        if ((a - b).sqrMagnitude > 0.01f)
        {
            int rider = current != null ? (int)current.GetValue(null) : -9;
            moved.TryGetValue(name + " as " + rider, out var m);
            moved[name + " as " + rider] = (m.n + 1, $"{b} -> {a}");
        }
    }

    public static void Run(StringBuilder o)
    {
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            if (asm.GetName().Name == "JibbersSplitscreen") current = asm.GetType("JibbersSplitscreen.InputRouter").GetProperty("Current", BindingFlags.NonPublic | BindingFlags.Static);
        var h = new Harmony("probe.focusset");
        var simple = new HashSet<Type> { typeof(float), typeof(int), typeof(bool), typeof(Vector3), typeof(Quaternion) };
        int n = 0;
        foreach (var m in typeof(TerrainPainter).GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            if (m.IsSpecialName || m.IsGenericMethodDefinition || m.Name == "Awake" || m.Name == "OnDestroy" || m.Name == "Start") continue;
            bool ok = true;
            foreach (var p in m.GetParameters()) if (!simple.Contains(p.ParameterType)) ok = false;
            if (!ok) continue;
            try { h.Patch(m, prefix: new HarmonyMethod(typeof(Script).GetMethod(nameof(Pre))), postfix: new HarmonyMethod(typeof(Script).GetMethod(nameof(Post)))); n++; }
            catch (Exception e) { o.AppendLine($"couldn't patch {m.Name}: {e.Message}"); }
        }
        var log = BepInEx.Logging.Logger.CreateLogSource("focusset");
        float until = Time.realtimeSinceStartup + 3;
        Api.Frame["focusset"] = () =>
        {
            if (Time.realtimeSinceStartup < until) return;
            Api.Frame.Remove("focusset");
            h.UnpatchSelf();
            var sb = new StringBuilder("calls:");
            foreach (var kv in calls) sb.Append($" {kv.Key} {kv.Value}");
            sb.Append("; moved the focus:");
            foreach (var kv in moved) sb.Append($" [{kv.Key}: {kv.Value.n} times, last {kv.Value.last}]");
            log.LogInfo(sb.ToString());
        };
        o.AppendLine($"watching {n} methods for 3 s; result in the BepInEx log");
    }
}
