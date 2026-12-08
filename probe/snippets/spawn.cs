// Step 2: spawn a second rider from PlayerSpawner.skiPrefab and get MuJoCo to simulate it.
using System;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var ps = H.All<PlayerSpawner>()[0];
        var cam = H.All<FollowCam>()[0];
        var r1 = cam.targetRagdoll;
        o.AppendLine("rider1 " + H.Fmt(r1) + " hips " + cam.target.position);
        o.AppendLine("MjScene build count before: " + Mujoco.MjScene.Instance.FullBuildCount);

        var t2 = UnityEngine.Object.Instantiate(ps.skiPrefab, ps.transform);
        t2.name = "SkiCharacter(P2)";
        Api.Store["p2"] = t2;
        var r2 = t2.GetComponent(Il2CppType.Of<RagdollController>()).Cast<RagdollController>();
        Api.Store["r2"] = r2;
        var bodies = t2.GetComponentsInChildren(Il2CppType.Of<Mujoco.MjBody>(), true);
        o.AppendLine("spawned " + H.Path(t2) + " bodies=" + bodies.Length + " active=" + t2.gameObject.activeInHierarchy);
        o.AppendLine("camera after spawn targets " + H.Fmt(cam.targetRagdoll));

        // Ask MjScene to rebuild at its next LateUpdate (the game's own path: MjScene.LateUpdate -> RecreateScene).
        Mujoco.MjScene.Instance.SceneRecreationAtLateUpdateRequested = true;
        Mujoco.MjScene.Instance.RecreationRequester = "SplitProbe";

        float t0 = Time.time;
        int n = 0;
        Api.Frame["p2watch"] = () =>
        {
            float dt = Time.time - t0;
            if (n < 12 && dt >= n * 0.5f)
            {
                n++;
                var hips2 = t2.Find("QuickRigCharacter_Hips");
                var b0 = t2.GetComponentInChildren(Il2CppType.Of<Mujoco.MjBody>(), true).Cast<Mujoco.MjBody>();
                Api.Log($"p2 t={dt:F1} hips={(hips2 != null ? hips2.position.ToString() : "?")} body0 id={b0.MujocoId} pos={b0.transform.position} builds={Mujoco.MjScene.Instance.FullBuildCount} camTarget={H.Fmt(cam.targetRagdoll)}");
            }
            if (n >= 12) Api.Frame.Remove("p2watch");
        };
    }
}
