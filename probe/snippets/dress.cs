// Apply the player's current outfit (ClothEditMenu's static) to rider 2's GearSpawner and report whether that asks
// MuJoCo for a rebuild.
using System;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var root2 = (Transform)Api.Store["p2"];
        var outfit = ClothEditMenu.blwd;
        var sc = Mujoco.MjScene.Instance;
        o.AppendLine($"before: requested={sc.SceneRecreationAtLateUpdateRequested} builds={sc.FullBuildCount}");
        root2.GetComponent(Il2CppType.Of<GearSpawner>()).Cast<GearSpawner>().Apply(outfit, false);
        o.AppendLine($"after Apply: requested={sc.SceneRecreationAtLateUpdateRequested} requester={sc.RecreationRequester} builds={sc.FullBuildCount}");
    }
}
