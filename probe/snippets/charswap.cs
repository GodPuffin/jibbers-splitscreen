// Starts the game's own character-change coroutine (BaseRagdollController.ewc(ee) in build 27195833, what the
// CharacterChangeEvent handler ewg starts) on rider K with saved character Pick (or the first saved one rider K doesn't
// have), and for 15 s logs (source "charswap") what runs: the body setters (evw look copy, evy shape/skis/poles, ewa
// look, evz, ewb), the cloth simulations' setup (ClothManager.dpo), MuJoCo rebuilds, and rider K's character and hips.
// Each method is patched only if its native code isn't already patched (the mod's InputRouter.ClaimCode).
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Mujoco;
using SplitProbe;
using UnityEngine;

public static class Script
{
    const int K = 1;
    const string Pick = "";

    static BepInEx.Logging.ManualLogSource log;
    static Func<int> current;

    static string Who(Component c) => c == null ? "null" : c.transform.root.name + "/" + c.name;
    static string Name(ee c) => c == null ? "null" : $"\"{c.wia}\"";
    static string Scene() { var s = MjScene.Instance; return s == null ? "no scene" : $"builds {s.FullBuildCount}, last {s.LastRebuildMs:F0} ms"; }

    public static void Post(MethodBase __originalMethod, Component __instance, object[] __args)
    {
        try
        {
            var a = string.Join(", ", __args.Select(x => x is ee c ? Name(c) : x?.ToString() ?? "null"));
            log.LogInfo($"frame {Time.frameCount}: {__originalMethod.DeclaringType.Name}.{__originalMethod.Name}({a}) on {Who(__instance)} as rider {current()}; {Scene()}");
        }
        catch (Exception e) { log.LogWarning(e.Message); }
    }

    public static void Run(StringBuilder o)
    {
        log = BepInEx.Logging.Logger.CreateLogSource("charswap");
        Type router = null, session = null;
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            if (asm.GetName().Name == "JibbersSplitscreen") { router = asm.GetType("JibbersSplitscreen.InputRouter"); session = asm.GetType("JibbersSplitscreen.Session"); }
        const BindingFlags S = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        var cur = router.GetProperty("Current", S);
        current = () => (int)cur.GetValue(null);
        var claim = router.GetMethod("ClaimCode", S);

        var r = session.GetMethod("Get", S).Invoke(null, new object[] { K });
        if (r == null) { o.AppendLine($"no player {K + 1}"); return; }
        var rag = (RagdollController)r.GetType().GetField("Ragdoll", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(r);
        var rk = rag.Cast<BaseRagdollController>();

        var saved = pp.blme;
        ee pick = null;
        foreach (var c in saved) if (Pick != "" ? c.wia == Pick : (rk.xyi == null || c.whz != rk.xyi.whz)) { pick = c; break; }
        if (pick == null) { o.AppendLine("no character to pick"); return; }

        var h = new Harmony("probe.charswap");
        const BindingFlags I = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var targets = typeof(BaseRagdollController).GetMethods(I).Where(m => new[] { "evw", "evy", "ewa", "evz", "ewb" }.Contains(m.Name))
            .Concat(typeof(ClothManager).GetMethods(I).Where(m => m.Name == "dpo"));
        foreach (var m in targets)
        {
            if (!(bool)claim.Invoke(null, new object[] { m })) { o.AppendLine($"skip {m.Name}: its code is already patched"); continue; }
            try { h.Patch(m, postfix: new HarmonyMethod(typeof(Script), nameof(Post))); o.AppendLine("watching " + m.DeclaringType.Name + "." + m.Name); }
            catch (Exception e) { o.AppendLine($"{m.Name}: {e.Message}"); }
        }

        var hips = rag.transform.Find("QuickRigCharacter_Hips") ?? rag.transform;
        log.LogInfo($"frame {Time.frameCount}: player {K + 1} has {Name(rk.xyi)}; starting the change to {Name(pick)}; hips {hips.position}; {Scene()}");
        if (rk.xyh != null) rk.StopCoroutine(rk.xyh);
        rk.xyh = rk.StartCoroutine(rk.ewc(pick));

        float end = Time.realtimeSinceStartup + 15, next = 0;
        string lastScene = Scene();
        Api.Frame["charswap"] = () =>
        {
            try
            {
                var s = Scene();
                if (s != lastScene) { log.LogInfo($"frame {Time.frameCount}: scene {s}"); lastScene = s; }
                if (Time.realtimeSinceStartup > next) { next = Time.realtimeSinceStartup + 1; log.LogInfo($"frame {Time.frameCount}: player {K + 1} has {Name(rk.xyi)}, hips {hips.position}, coroutine {(rk.xyh == null ? "done" : "set")}"); }
                if (Time.realtimeSinceStartup < end) return;
                Api.Frame.Remove("charswap");
                try { h.UnpatchSelf(); } catch (Exception e) { log.LogWarning("unpatch: " + e.Message); }
                log.LogInfo("done");
            }
            catch (Exception e) { Api.Frame.Remove("charswap"); log.LogWarning(e.ToString()); }
        };
        o.AppendLine($"player {K + 1}: {Name(rk.xyi)} -> {Name(pick)}; watching for 15 s (source charswap)");
    }
}
