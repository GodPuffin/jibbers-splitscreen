// 4 riders / 4 views: measure fps with the current 2 riders + 2 views, then add riders 3 and 4 with their own
// cloned FollowCam, split into quadrants, and measure again. Also reports MuJoCo rebuild time and screen size.
using System;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        FollowCam cam1 = null; foreach (var fc in H.All<FollowCam>()) if (fc.name == "WorldCamera") cam1 = fc;
        var cam2 = (FollowCam)Api.Store["cam2"];
        var ps = H.All<PlayerSpawner>()[0];
        o.AppendLine($"screen {Screen.width}x{Screen.height}");

        int phase = 0; float t0 = Time.realtimeSinceStartup; int frames = 0; float fps2 = 0; int builds0 = 0;
        Transform t3 = null, t4 = null;
        Api.Frame["quad"] = () =>
        {
            frames++;
            float el = Time.realtimeSinceStartup - t0;
            var sc = Mujoco.MjScene.Instance;
            if (phase == 0 && el >= 4f)
            {
                fps2 = frames / el;
                builds0 = sc.FullBuildCount;
                t3 = UnityEngine.Object.Instantiate(ps.skiPrefab, ps.transform); t3.name = "SkiCharacter(P3)";
                t4 = UnityEngine.Object.Instantiate(ps.skiPrefab, ps.transform); t4.name = "SkiCharacter(P4)";
                sc.SceneRecreationAtLateUpdateRequested = true; sc.RecreationRequester = "SplitProbe";
                phase = 1;
            }
            else if (phase == 1 && sc.FullBuildCount > builds0)
            {
                var cams = new[] { cam1, cam2, null, null };
                var riders = new[] { t3, t4 };
                for (int i = 0; i < 2; i++)
                {
                    var go = UnityEngine.Object.Instantiate(cam1.gameObject, cam1.transform.parent);
                    go.name = "WorldCamera(P" + (i + 3) + ")";
                    var fc = go.GetComponent(Il2CppType.Of<FollowCam>()).Cast<FollowCam>();
                    fc.target = riders[i].Find("QuickRigCharacter_Hips");
                    fc.targetRagdoll = riders[i].GetComponent(Il2CppType.Of<RagdollController>()).Cast<RagdollController>();
                    cams[i + 2] = fc;
                }
                var rects = new[] { new Rect(0, 0.5f, 0.5f, 0.5f), new Rect(0.5f, 0.5f, 0.5f, 0.5f), new Rect(0, 0, 0.5f, 0.5f), new Rect(0.5f, 0, 0.5f, 0.5f) };
                for (int i = 0; i < 4; i++) cams[i].GetComponent(Il2CppType.Of<Camera>()).Cast<Camera>().rect = rects[i];
                Api.Log($"quad: rebuilt in {sc.LastRebuildMs:F0} ms ({sc.LastFullBuildBreakdown}); 4 cameras set");
                phase = 2; t0 = Time.realtimeSinceStartup; frames = 0;
            }
            else if (phase == 2 && el >= 3f) { phase = 3; t0 = Time.realtimeSinceStartup; frames = 0; }
            else if (phase == 3 && el >= 5f)
            {
                Api.Log($"quad: fps 2 riders/2 views={fps2:F1}, 4 riders/4 views={frames / el:F1}; physics step {Mujoco.MjScene.StepDeltaTime * 1000:F1} ms sim dt");
                Api.Frame.Remove("quad");
            }
        };
        o.AppendLine("quad test started");
    }
}

