// Step 4: how rider input is read. Players behind bxo's aggregation, Player0's Ragdoll bindings,
// the jn snapshot (Harmony prefix/postfix on jn.fhg), rider collision bits.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static unsafe class Script
{
    static int seen;
    public static void Pre(float a, float b, bool c)
    {
        if (seen < 3) Api.Log($"jn.fhg args a={a} b={b} c={c} frame={Time.frameCount} thread={Environment.CurrentManagedThreadId}");
    }
    public static void Post(object __result)
    {
        if (seen++ < 3) { var sb = new StringBuilder(); H.Fields(sb, __result, "    "); Api.Log("jn.fhg result:\n" + sb); }
    }

    public static void Run(StringBuilder o)
    {
        var asm = typeof(RagdollController).Assembly;
        var bxo = asm.GetType("bxo");
        var arr = (Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Rewired.Player>)bxo.GetProperty("bjkd", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
        o.AppendLine("bxo.bjkd (players the input helpers read): " + (arr == null ? "null" : string.Join(", ", Enumerable.Range(0, arr.Length).Select(i => arr[i].id + ":" + arr[i].name))));
        o.AppendLine("main thread id " + Environment.CurrentManagedThreadId);

        var p0 = Rewired.ReInput.players.GetPlayer(0);
        foreach (var cat in new[] { "Ragdoll", "Default", "UI" })
        {
            var catId = Rewired.ReInput.mapping.GetMapCategoryId(cat);
            o.AppendLine("category " + cat + " id=" + catId);
        }
        var maps = p0.controllers.maps.GetMaps(Rewired.ControllerType.Keyboard, 0);
        int nm = maps.Cast<Il2CppSystem.Collections.Generic.ICollection<Rewired.ControllerMap>>().Count;
        for (int i = 0; i < nm; i++)
        {
            var map = maps[i];
            var cat = Rewired.ReInput.mapping.GetMapCategory(map.categoryId);
            o.AppendLine($"Player0 keyboard map category={cat?.name} enabled={map.enabled}");
            if (cat == null || cat.name != "Ragdoll") continue;
            var aems = map.GetElementMaps();
            for (int k = 0; k < aems.Length; k++)
            {
                var e = aems[k];
                var act = Rewired.ReInput.mapping.GetAction(e.actionId);
                o.AppendLine($"   action {e.actionId} {act?.name} <- {e.elementIdentifierName} ({e.axisContribution})");
            }
        }
        for (int pid = 1; pid <= 2; pid++)
        {
            var p = Rewired.ReInput.players.GetPlayer(pid);
            o.AppendLine($"Player{pid}: isPlaying={p.isPlaying} joysticks={p.controllers.joystickCount} hasKeyboard={p.controllers.hasKeyboard}");
        }

        // Rider 1 input state objects.
        var cam = H.All<FollowCam>()[0];
        var r1 = cam.targetRagdoll;
        o.AppendLine("rider1 InputOverride=" + H.Fmt(r1.InputOverride));
        var jx = r1.GetType().GetProperty("ygd")?.GetValue(r1);
        if (jx != null) { o.AppendLine("rider1.ygd (jx):"); H.Fields(o, jx, "    "); }

        // Collision bits per rider body.
        var sc = Mujoco.MjScene.Instance; var m = sc.Model;
        int* ct = (int*)m->body_contype; int* ca = (int*)m->body_conaffinity;
        var t2 = (Transform)Api.Store["p2"];
        foreach (var (name, root) in new[] { ("rider1", r1.transform), ("rider2", t2) })
        {
            var bs = root.GetComponentsInChildren(Il2CppType.Of<Mujoco.MjBody>(), true);
            uint aType = 0, aAff = 0;
            foreach (var b in bs) { int id = b.Cast<Mujoco.MjBody>().MujocoId; if (id >= 0) { aType |= (uint)ct[id]; aAff |= (uint)ca[id]; } }
            o.AppendLine($"{name}: bodies={bs.Length} contype|={aType:X} conaffinity|={aAff:X}");
        }

        // Capture how the game builds a snapshot.
        var fhg = AccessTools.Method(asm.GetType("jn"), "fhg");
        Plugin.H.Patch(fhg, prefix: new HarmonyMethod(typeof(Script).GetMethod("Pre")), postfix: new HarmonyMethod(typeof(Script).GetMethod("Post")));
        o.AppendLine("patched jn.fhg");
    }
}

