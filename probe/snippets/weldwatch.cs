// After each rider reset (RagdollController.fek postfix, after the mod's): which equality constraints are on, then the
// same 1, 2, 5, 20 and 100 frames later, as a string of 0/1 per constraint (eq 0-9 player 2's, 10-19 player 1's in
// this session). Records the first 4 resets; "read" prints and unpatches.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using SplitProbe;
using UnityEngine;

public static unsafe class Script
{
    const string Mode = "on";
    static List<string> lines;
    static int resetFrame = -1, resets;
    static string who;

    static string Eq()
    {
        var m = Mujoco.MjScene.Instance.Model; var d = Mujoco.MjScene.Instance.Data;
        var a = (byte*)d->eq_active; var sb = new StringBuilder();
        for (int i = 0; i < m->neq; i++) { sb.Append(a[i]); if (i % 10 == 9) sb.Append(' '); }
        return sb.ToString();
    }

    public static void Post(RagdollController __instance)
    {
        if (resets >= 4) return;
        resets++;
        who = __instance.name;
        resetFrame = Time.frameCount;
        lines.Add($"reset of {who}: right after {Eq()}");
    }

    public static void Run(StringBuilder o)
    {
        var old = AppDomain.CurrentDomain.GetData("weldwatch.lines") as List<string>;
        if (Mode == "read")
        {
            if (old != null) foreach (var l in old) o.AppendLine(l);
            new Harmony("probe.weldwatch").UnpatchSelf();
            Api.Frame.Remove("weldwatch");
            AppDomain.CurrentDomain.SetData("weldwatch.lines", null);
            return;
        }
        if (old != null) { o.AppendLine("already on; " + old.Count + " lines"); foreach (var l in old) o.AppendLine(l); return; }
        lines = new List<string>();
        AppDomain.CurrentDomain.SetData("weldwatch.lines", lines);
        lines.Add($"now: {Eq()}");
        var fek = typeof(RagdollController).GetMethod("fek", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        new Harmony("probe.weldwatch").Patch(fek, postfix: new HarmonyMethod(typeof(Script), nameof(Post)) { priority = Priority.Last });
        Api.Frame["weldwatch"] = () =>
        {
            if (resetFrame < 0) return;
            int n = Time.frameCount - resetFrame;
            if (n == 1 || n == 2 || n == 5 || n == 20 || n == 100) lines.Add($"  {who} +{n} frames: {Eq()}");
            if (n >= 100) resetFrame = -1;
        };
        o.AppendLine("watching welds at resets; " + lines[0]);
    }
}
