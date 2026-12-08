// Test of a fix for the one-step glitch after a rider's reset: the reset (RagdollController.fek) runs in MjScene's
// ctrlCallback, between mj_step1 and mj_step2, so mj_resetData zeroes what step1 computed (body positions, mass matrix,
// contacts, sensors) and step2 integrates every rider from that; the transforms are then synced from zero positions.
// A postfix on fek (after the mod's, which puts the other riders back) recomputes step1's stages: mj_fwdPosition,
// mj_sensorPos, mj_energyPos, mj_fwdVelocity, mj_sensorVel, mj_energyVel. Logs (source "step1fix") player 1's hips
// body position right after the reset, after the recompute, and at the end of that MjScene.FixedUpdate.
// Mode "on" or "off".
using System;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Mujoco;
using SplitProbe;
using UnityEngine;

public static unsafe class Script
{
    const string Mode = "on";
    static BepInEx.Logging.ManualLogSource log;
    static int hips = -1, logs;
    static bool pending;

    static string At(MujocoLib.mjData_* d) { var p = (double*)d->xpos; return $"({p[3 * hips]:F2}, {p[3 * hips + 2]:F2}, {p[3 * hips + 1]:F2})"; }

    public static void Post()
    {
        try
        {
            var s = MjScene.Instance; var m = s.Model; var d = s.Data;
            string before = At(d);
            MujocoLib.mj_fwdPosition(m, d);
            MujocoLib.mj_sensorPos(m, d);
            MujocoLib.mj_energyPos(m, d);
            MujocoLib.mj_fwdVelocity(m, d);
            MujocoLib.mj_sensorVel(m, d);
            MujocoLib.mj_energyVel(m, d);
            if (logs++ < 10) { log.LogInfo($"frame {Time.frameCount}: after the reset P1 hips {before}, after recomputing step 1 {At(d)}; {d->ncon} contacts"); pending = true; }
        }
        catch (Exception e) { log.LogWarning("step1fix: " + e.Message); }
    }

    public static void FixedPost()
    {
        if (!pending) return;
        pending = false;
        var d = MjScene.Instance.Data;
        log.LogInfo($"frame {Time.frameCount}: end of that FixedUpdate, P1 hips {At(d)}, t={d->time:F3}");
    }

    public static void Run(StringBuilder o)
    {
        log = BepInEx.Logging.Logger.CreateLogSource("step1fix");
        var harmony = new Harmony("probe.step1fix");
        harmony.UnpatchSelf();
        if (Mode == "off") { o.AppendLine("off"); return; }
        foreach (var cm in H.All<ClothManager>())
            if (cm.name == "Cloth")
            {
                var mb = cm.wrb.GetComponent<MjBaseBody>();
                hips = mb != null ? mb.MujocoId : -1;
            }
        if (hips < 0) { o.AppendLine("no hips body"); return; }
        var fek = typeof(RagdollController).GetMethod("fek", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        harmony.Patch(fek, postfix: new HarmonyMethod(typeof(Script), nameof(Post)) { priority = Priority.Last });
        harmony.Patch(AccessTools.Method(typeof(MjScene), "FixedUpdate"), postfix: new HarmonyMethod(typeof(Script), nameof(FixedPost)));
        o.AppendLine($"on (P1 hips = body {hips})");
    }
}
