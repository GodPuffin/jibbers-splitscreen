// Step 3: clone the game's WorldCamera (Camera + FollowCam), aim the clone at rider 2, split the screen left/right.
// Measures average fps for 3 s before and 3 s after the split.
using System;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var cam1 = H.All<FollowCam>()[0];
        var c1 = cam1.GetComponent(Il2CppType.Of<Camera>()).Cast<Camera>();
        var t2 = (Transform)Api.Store["p2"];
        var r2 = t2.GetComponent(Il2CppType.Of<RagdollController>()).Cast<RagdollController>();
        var hips2 = t2.Find("QuickRigCharacter_Hips");
        foreach (var c in cam1.gameObject.GetComponents(Il2CppType.Of<Component>())) o.AppendLine("WorldCamera component: " + c.GetIl2CppType().FullName);
        o.AppendLine("WorldCamera children: " + cam1.transform.childCount);

        int phase = 0; float tStart = Time.realtimeSinceStartup; int frames = 0; float fps1 = 0;
        Api.Frame["split"] = () =>
        {
            frames++;
            float el = Time.realtimeSinceStartup - tStart;
            if (phase == 0 && el >= 3f)
            {
                fps1 = frames / el;
                var go2 = UnityEngine.Object.Instantiate(cam1.gameObject, cam1.transform.parent);
                go2.name = "WorldCamera(P2)";
                var cam2 = go2.GetComponent(Il2CppType.Of<FollowCam>()).Cast<FollowCam>();
                cam2.target = hips2;
                cam2.targetRagdoll = r2;
                var c2 = go2.GetComponent(Il2CppType.Of<Camera>()).Cast<Camera>();
                var al = go2.GetComponent(Il2CppType.Of<AudioListener>());
                if (al != null) UnityEngine.Object.Destroy(al);
                c1.rect = new Rect(0f, 0f, 0.5f, 1f);
                c2.rect = new Rect(0.5f, 0f, 0.5f, 1f);
                Api.Store["cam2"] = cam2;
                Api.Log("split: created " + H.Path(go2.transform) + " target=" + H.Fmt(cam2.target) + $" single-view fps={fps1:F1}");
                phase = 1; tStart = Time.realtimeSinceStartup; frames = 0;
            }
            else if (phase == 1 && el >= 1f) { phase = 2; tStart = Time.realtimeSinceStartup; frames = 0; }
            else if (phase == 2 && el >= 3f)
            {
                var cam2 = (FollowCam)Api.Store["cam2"];
                Api.Log($"split: split-view fps={frames / el:F1} (single {fps1:F1}); cam1 target={H.Fmt(cam1.targetRagdoll)} cam2 target={H.Fmt(cam2.targetRagdoll)} cam2 pos={cam2.transform.position} hips2={hips2.position}");
                Api.Frame.Remove("split");
            }
        };
    }
}
