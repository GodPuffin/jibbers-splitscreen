// Finds which game component raises a ResetEvent from outside the rider (the hold-R respawn): wraps Update, LateUpdate
// and FixedUpdate of every game component type present in the scene, and logs the running one when a reset arrives.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Il2CppInterop.Common;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static readonly Stack<string> running = new Stack<string>();
    static int logs;

    public static void Enter(MethodBase __originalMethod) => running.Push(__originalMethod.DeclaringType.Name + "." + __originalMethod.Name);
    public static void Exit() { if (running.Count > 0) running.Pop(); }
    public static void OnReset(object __instance)
    {
        if (logs++ < 30) Api.Log($"whoreset: ResetEvent at {__instance?.GetType().Name} while running [{string.Join(" < ", running)}]");
    }

    static unsafe IntPtr Code(MethodBase m)
    {
        try
        {
            var f = Il2CppInteropUtils.GetIl2CppMethodInfoPointerFieldForGeneratedMethod(m);
            if (f == null) return IntPtr.Zero;
            var info = (IntPtr)f.GetValue(null);
            return info == IntPtr.Zero ? IntPtr.Zero : *(IntPtr*)info;
        }
        catch { return IntPtr.Zero; }
    }

    public static void Run(StringBuilder o)
    {
        var h = new Harmony("probe.whoreset");
        var game = typeof(RagdollController).Assembly;
        var codes = new HashSet<IntPtr>();
        foreach (var m in Harmony.GetAllPatchedMethods()) codes.Add(Code(m));
        var types = new HashSet<Type>();
        foreach (var c in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<MonoBehaviour>()))
        {
            var name = c.GetIl2CppType().FullName;
            var t = game.GetType(name);
            if (t != null) types.Add(t);
        }
        int n = 0;
        foreach (var t in types)
            foreach (var mname in new[] { "Update", "LateUpdate", "FixedUpdate" })
            {
                var m = t.GetMethod(mname, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                if (m == null) continue;
                var code = Code(m);
                if (code == IntPtr.Zero || !codes.Add(code)) continue;
                try { h.Patch(m, prefix: new HarmonyMethod(typeof(Script), nameof(Enter)), postfix: new HarmonyMethod(typeof(Script), nameof(Exit))); n++; }
                catch (Exception e) { o.AppendLine($"skip {t.Name}.{mname}: {e.Message}"); }
            }
        foreach (var tn in new[] { "in", "kb", "Grabber", "RagdollSpawner" })
        {
            var t = game.GetType(tn);
            var m = t?.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .FirstOrDefault(x => x.GetParameters().Length == 1 && x.GetParameters()[0].ParameterType.Name == "ResetEvent");
            if (m != null) h.Patch(m, prefix: new HarmonyMethod(typeof(Script), nameof(OnReset)));
        }
        o.AppendLine($"wrapped {n} Update methods of {types.Count} game types; hold R now");
    }
}
