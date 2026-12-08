// Full feasibility run, 4 players: baseline fps (1 rider, 1 view), then 3 extra riders placed beside rider 1
// BEFORE the MuJoCo rebuild (overlapping riders make the simulation explode), one cloned FollowCam per rider in
// quadrants, and per-rider input: rider1 <- Player0, rider2 <- Player1, rider3 <- Player2, rider4 <- nobody
// (Rewired defines only three gameplay players). Measures fps again with 4 riders / 4 views.
using System;
using System.Collections.Generic;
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
        FollowCam cam1 = null; foreach (var fc in H.All<FollowCam>()) if (fc.name == "WorldCamera") cam1 = fc;
        var ps = H.All<PlayerSpawner>()[0];
        var r1 = cam1.targetRagdoll;
        var asm = typeof(RagdollController).Assembly;
        var bxo = asm.GetType("bxo");
        var playersProp = bxo.GetProperty("bjkd", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        var fhg = asm.GetType("jn").GetMethod("fhg", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        o.AppendLine($"screen {Screen.width}x{Screen.height}");

        var riders = new List<RagdollController> { r1 };
        var roots = new List<Transform> { r1.transform };
        var cams = new List<FollowCam> { cam1 };
        int phase = 0; float t0 = Time.realtimeSinceStartup; int frames = 0; float fps1 = 0; int builds0 = 0;
        Api.Frame["multi"] = () =>
        {
            frames++;
            float el = Time.realtimeSinceStartup - t0;
            var sc = Mujoco.MjScene.Instance;
            if (phase == 0 && el >= 4f)
            {
                fps1 = frames / el;
                var hips1 = cam1.target.position;
                var side = cam1.transform.right; side.y = 0; side.Normalize();
                for (int i = 1; i <= 3; i++)
                {
                    var t = UnityEngine.Object.Instantiate(ps.skiPrefab, ps.transform);
                    t.name = "SkiCharacter(P" + (i + 1) + ")";
                    var prefabHips = t.Find("QuickRigCharacter_Hips").position; // prefab pose, root at origin
                    t.position += (hips1 - prefabHips) + side * (2.5f * i) + Vector3.up * 0.3f;
                    roots.Add(t);
                    riders.Add(t.GetComponent(Il2CppType.Of<RagdollController>()).Cast<RagdollController>());
                }
                builds0 = sc.FullBuildCount;
                sc.SceneRecreationAtLateUpdateRequested = true; sc.RecreationRequester = "SplitProbe";
                Api.Log($"multi: baseline fps (1 rider, 1 view) = {fps1:F1}; spawned 3 riders, rebuild requested");
                phase = 1;
            }
            else if (phase == 1 && sc.FullBuildCount > builds0)
            {
                for (int i = 1; i <= 3; i++)
                {
                    var go = UnityEngine.Object.Instantiate(cam1.gameObject, cam1.transform.parent);
                    go.name = "WorldCamera(P" + (i + 1) + ")";
                    var fc = go.GetComponent(Il2CppType.Of<FollowCam>()).Cast<FollowCam>();
                    fc.target = roots[i].Find("QuickRigCharacter_Hips");
                    fc.targetRagdoll = riders[i];
                    cams.Add(fc);
                }
                var rects = new[] { new Rect(0, 0.5f, 0.5f, 0.5f), new Rect(0.5f, 0.5f, 0.5f, 0.5f), new Rect(0, 0, 0.5f, 0.5f), new Rect(0.5f, 0, 0.5f, 0.5f) };
                for (int i = 0; i < 4; i++) cams[i].GetComponent(Il2CppType.Of<Camera>()).Cast<Camera>().rect = rects[i];

                var all = (Il2CppReferenceArray<Rewired.Player>)playersProp.GetValue(null);
                var lists = new[]
                {
                    new Il2CppReferenceArray<Rewired.Player>(new[] { Rewired.ReInput.players.GetPlayer(0) }),
                    new Il2CppReferenceArray<Rewired.Player>(new[] { Rewired.ReInput.players.GetPlayer(1) }),
                    new Il2CppReferenceArray<Rewired.Player>(new[] { Rewired.ReInput.players.GetPlayer(2) }),
                    new Il2CppReferenceArray<Rewired.Player>(0),
                };
                Api.Frame["route"] = () =>
                {
                    for (int i = 0; i < 4; i++)
                    {
                        playersProp.SetValue(null, lists[i]);
                        object snap;
                        try { snap = fhg.Invoke(null, new object[] { 0.01f, 0.01f, false }); }
                        finally { playersProp.SetValue(null, all); }
                        riders[i].InputOverride = (dynamic)snap;
                    }
                };
                Api.Log($"multi: rebuilt in {sc.LastRebuildMs:F0} ms; 4 cameras + per-rider input routing on");
                phase = 2; t0 = Time.realtimeSinceStartup; frames = 0;
            }
            else if (phase == 2 && el >= 3f) { phase = 3; t0 = Time.realtimeSinceStartup; frames = 0; }
            else if (phase == 3 && el >= 5f)
            {
                var sb = new StringBuilder();
                for (int i = 0; i < 4; i++) sb.Append($" r{i + 1}={roots[i].Find("QuickRigCharacter_Hips")?.position}");
                Api.Log($"multi: fps 1 rider/1 view={fps1:F1}, 4 riders/4 views={frames / el:F1};{sb}");
                Api.Store["multiRoots"] = roots; Api.Store["multiCams"] = cams;
                phase = 4;
            }
        };
        o.AppendLine("multi test started");
    }
}
