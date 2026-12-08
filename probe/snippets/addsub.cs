// Prototype recon: (1) FishNet state in singleplayer (for the mod's singleplayer guard), (2) the outfit GhostSpawner
// reports and whether GearSpawner.Apply dresses a spawned rider, (3) whether MjScene.AddSubtree adds a rider without a
// full rebuild (no hitch, no teleport of rider 1). Logs both riders for 3 s.
using System;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static unsafe class Script
{
    public static void Run(StringBuilder o)
    {
        o.AppendLine($"FishNet: IsOffline={FishNet.InstanceFinder.IsOffline} IsServerStarted={FishNet.InstanceFinder.IsServerStarted} IsClientStarted={FishNet.InstanceFinder.IsClientStarted} IsHostStarted={FishNet.InstanceFinder.IsHostStarted} NM={H.Fmt(FishNet.InstanceFinder.NetworkManager)}");

        FollowCam cam1 = null; foreach (var fc in H.All<FollowCam>()) if (fc.name == "WorldCamera") cam1 = fc;
        var r1 = cam1.targetRagdoll; var hips1 = cam1.target;
        var ps = H.All<PlayerSpawner>()[0];
        var sc = Mujoco.MjScene.Instance;
        o.AppendLine($"rider1 root '{r1.transform.name}' at {r1.transform.position}, hips {hips1.position}; builds={sc.FullBuildCount} lastRebuild={sc.LastRebuildMs:F0}ms nbody={sc.Model->nbody}");

        hv outfit = null;
        try { outfit = GhostSpawner.hvb(); o.AppendLine("GhostSpawner.hvb() = " + H.Fmt(outfit) + (outfit != null ? $" xhv={outfit.xhv} xhw={outfit.xhw} version={outfit.version}" : "")); }
        catch (Exception e) { o.AppendLine("GhostSpawner.hvb() threw " + e.GetType().Name + ": " + e.Message); }

        var t = UnityEngine.Object.Instantiate(ps.skiPrefab, ps.transform);
        t.name = "SkiCharacter(P2)";
        var hips2 = t.Find("QuickRigCharacter_Hips");
        var side = cam1.transform.right; side.y = 0; side.Normalize();
        t.position += (hips1.position - hips2.position) + side * 2.5f + Vector3.up * 0.5f;
        if (outfit != null)
        {
            try { t.GetComponent(Il2CppType.Of<GearSpawner>()).Cast<GearSpawner>().Apply(outfit, false); o.AppendLine("Apply(outfit) on rider 2: ok"); }
            catch (Exception e) { o.AppendLine("Apply threw " + e.GetType().Name + ": " + e.Message); }
        }
        int b0 = sc.FullBuildCount;
        try { sc.AddSubtree(t); o.AppendLine($"AddSubtree ok; builds now {sc.FullBuildCount}, requested={sc.SceneRecreationAtLateUpdateRequested}"); }
        catch (Exception e) { o.AppendLine("AddSubtree threw " + e.GetType().Name + ": " + e.Message); }
        Api.Store["p2"] = t;

        var body2 = t.GetComponentInChildren(Il2CppType.Of<Mujoco.MjBody>()).Cast<Mujoco.MjBody>();
        float t0 = Time.realtimeSinceStartup; int n = 0;
        Api.Frame["addsub"] = () =>
        {
            float el = Time.realtimeSinceStartup - t0;
            if (el < n * 0.25f) return;
            n++;
            var s = Mujoco.MjScene.Instance;
            Api.Log($"addsub t={el:F2} builds={s.FullBuildCount} lastRebuild={s.LastRebuildMs:F0}ms nbody={s.Model->nbody} body2.id={body2.MujocoId} hips1={hips1.position} hips2={hips2.position}");
            if (el > 3f) Api.Frame.Remove("addsub");
        };
        o.AppendLine("watching for 3 s");
    }
}
