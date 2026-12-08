// Where player 1's hips are, as Unity sees them (transform) and as MuJoCo has them (xpos of the hips body), at each
// point of a frame: MjScene.FixedUpdate start and end, the rider reset (RagdollController.fek) start and end, each
// ClothManager.FixedUpdate and Update start, MjScene.LateUpdate start and end, and the probe's frame callback. Records
// are kept for the last 2 frames; when a reset runs they are logged (source "clothorder") for the frame before, the
// reset frame and the frame after. Runs for 90 s; respawn player 2 meanwhile.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Mujoco;
using SplitProbe;
using UnityEngine;

public static unsafe class Script
{
    static BepInEx.Logging.ManualLogSource log;
    static Transform hips;
    static int hipsBody = -1;
    static IntPtr cloth1;
    static readonly List<string> prev = new List<string>(), cur = new List<string>();
    static int frame = -1, dumpUntil = -1, dumps;
    static Vector3 last;

    static void Note(string what)
    {
        try
        {
            if (Time.frameCount != frame)
            {
                if (frame >= 0 && frame <= dumpUntil) foreach (var l in cur) log.LogInfo(l);
                prev.Clear(); prev.AddRange(cur); cur.Clear(); frame = Time.frameCount;
            }
            var h = hips.position;
            string x = "";
            var sc = MjScene.Instance; var d = sc != null ? sc.Data : null;
            if (d != null && hipsBody >= 0) { var p = (double*)d->xpos; x = $", MuJoCo ({p[3 * hipsBody]:F2}, {p[3 * hipsBody + 2]:F2}, {p[3 * hipsBody + 1]:F2}) t={d->time:F3}"; }
            cur.Add($"frame {Time.frameCount} {what}: P1 hips transform ({h.x:F2}, {h.y:F2}, {h.z:F2}){((h - last).magnitude > 0.5f ? " JUMP" : "")}{x}");
            last = h;
        }
        catch (Exception e) { cur.Add("error " + e.Message); }
    }

    public static void FixedPre() => Note("MjScene.FixedUpdate start");
    public static void FixedPost() => Note("MjScene.FixedUpdate end");
    public static void LatePre() => Note("MjScene.LateUpdate start");
    public static void LatePost() => Note("MjScene.LateUpdate end");
    public static void ResetPre(RagdollController __instance)
    {
        Note($"reset start ({__instance.transform.name})");
        if (dumps < 4) { dumps++; foreach (var l in prev) log.LogInfo(l); dumpUntil = Time.frameCount + 1; }
    }
    public static void ResetPost() => Note("reset end");
    public static void ClothFixed(ClothManager __instance) => Note($"ClothManager.FixedUpdate start ({(__instance.Pointer == cloth1 ? "P1's" : "P2's")})");
    public static void ClothUpdate(ClothManager __instance) => Note($"ClothManager.Update start ({(__instance.Pointer == cloth1 ? "P1's" : "P2's")})");

    public static void Run(StringBuilder o)
    {
        log = BepInEx.Logging.Logger.CreateLogSource("clothorder");
        var harmony = new Harmony("probe.clothorder");
        harmony.UnpatchSelf();
        foreach (var cm in H.All<ClothManager>())
            if (cm.name == "Cloth") { cloth1 = cm.Pointer; hips = cm.wrb; }
        var mb = hips.GetComponent<MjBaseBody>();
        if (mb == null) foreach (var b in hips.GetComponentsInParent<MjBaseBody>()) { mb = b; break; }
        hipsBody = mb != null ? mb.MujocoId : -1;
        const BindingFlags I = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        HarmonyMethod M(string n) => new HarmonyMethod(typeof(Script), n);
        harmony.Patch(AccessTools.Method(typeof(MjScene), "FixedUpdate"), prefix: M(nameof(FixedPre)), postfix: M(nameof(FixedPost)));
        harmony.Patch(AccessTools.Method(typeof(MjScene), "LateUpdate"), prefix: M(nameof(LatePre)), postfix: M(nameof(LatePost)));
        harmony.Patch(typeof(RagdollController).GetMethod("fek", I), prefix: M(nameof(ResetPre)), postfix: M(nameof(ResetPost)));
        harmony.Patch(typeof(ClothManager).GetMethod("FixedUpdate", I), prefix: M(nameof(ClothFixed)));
        harmony.Patch(typeof(ClothManager).GetMethod("Update", I), prefix: M(nameof(ClothUpdate)));
        float end = Time.realtimeSinceStartup + 90;
        Api.Frame["clothorder"] = () =>
        {
            Note("probe frame callback");
            if (Time.realtimeSinceStartup > end) { Api.Frame.Remove("clothorder"); harmony.UnpatchSelf(); log.LogInfo("done"); }
        };
        o.AppendLine($"hips {H.Path(hips)} = MuJoCo body {hipsBody}; watching for 90 s");
    }
}
