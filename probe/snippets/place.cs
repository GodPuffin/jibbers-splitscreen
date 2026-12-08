// Move rider 2 next to rider 1 through its own RagdollSpawner (fte(position, direction, velocity?, int)), then log its fall.
using System;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var cam = H.All<FollowCam>()[0];
        var t2 = (Transform)Api.Store["p2"];
        var sp2 = t2.GetComponent(Il2CppType.Of<RagdollSpawner>()).Cast<RagdollSpawner>();
        var hips1 = cam.target.position;
        var fwd = cam.transform.forward; fwd.y = 0; fwd.Normalize();
        var right = Vector3.Cross(Vector3.up, fwd);
        var pos = hips1 + right * 2.5f + Vector3.up * 3f;
        o.AppendLine("rider1 hips " + hips1 + " -> placing rider2 at " + pos);
        sp2.fte(pos, fwd, new Il2CppSystem.Nullable<Vector3>(), 0);
        var hips2 = t2.Find("QuickRigCharacter_Hips");
        o.AppendLine("rider2 hips right after: " + hips2.position);

        float t0 = Time.time; int n = 0;
        Api.Frame["p2watch"] = () =>
        {
            float dt = Time.time - t0;
            if (dt >= n * 0.25f)
            {
                n++;
                var r2 = t2.GetComponent(Il2CppType.Of<RagdollController>()).Cast<RagdollController>();
                Api.Log($"p2 t={dt:F2} hips2={hips2.position} hips1={cam.target.position}");
            }
            if (n >= 16) Api.Frame.Remove("p2watch");
        };
    }
}
