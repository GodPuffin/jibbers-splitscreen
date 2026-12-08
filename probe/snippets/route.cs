// Step 4 test: per-rider input. Every frame, build a jn snapshot from ONE Rewired player by narrowing bxo's
// cached player list around the game's own jn.fhg(0.01, 0.01, false), and hand it to a rider via InputOverride.
//   rider 2 <- Player0 (keyboard/mouse, the only player with a device right now)
//   rider 1 <- Player1 (no device -> neutral)
// If only rider 2 reacts to keys, per-rider routing works.
using System;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var asm = typeof(RagdollController).Assembly;
        var bxo = asm.GetType("bxo");
        var jnT = asm.GetType("jn");
        var playersProp = bxo.GetProperty("bjkd", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        var fhg = jnT.GetMethod("fhg", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        var all = (Il2CppReferenceArray<Rewired.Player>)playersProp.GetValue(null);
        var p0 = new Il2CppReferenceArray<Rewired.Player>(new[] { Rewired.ReInput.players.GetPlayer(0) });
        var p1 = new Il2CppReferenceArray<Rewired.Player>(new[] { Rewired.ReInput.players.GetPlayer(1) });

        FollowCam cam = null; foreach (var fc in H.All<FollowCam>()) if (fc.name == "WorldCamera") cam = fc;
        var r1 = cam.targetRagdoll;
        var t2 = (Transform)Api.Store["p2"];
        var r2 = t2.GetComponent(Il2CppType.Of<RagdollController>()).Cast<RagdollController>();
        var hips1 = cam.target; var hips2 = t2.Find("QuickRigCharacter_Hips");
        var yjy = jnT.GetProperty("yjy");

        object Build(Il2CppReferenceArray<Rewired.Player> players)
        {
            playersProp.SetValue(null, players);
            try { return fhg.Invoke(null, new object[] { 0.01f, 0.01f, false }); }
            finally { playersProp.SetValue(null, all); }
        }

        float t0 = Time.time; int n = 0;
        Api.Frame["route"] = () =>
        {
            var a = Build(p0);
            var b = Build(p1);
            r2.InputOverride = (dynamic)a;
            r1.InputOverride = (dynamic)b;
            float dt = Time.time - t0;
            if (dt >= n * 0.5f && n < 60)
            {
                n++;
                Api.Log($"route t={dt:F1} P0.leftStick={yjy.GetValue(a)} P1.leftStick={yjy.GetValue(b)} fwd1={hips1.forward} fwd2={hips2.forward} pos1={hips1.position} pos2={hips2.position}");
            }
        };
        o.AppendLine("routing on: rider2 <- Player0, rider1 <- Player1");
    }
}

