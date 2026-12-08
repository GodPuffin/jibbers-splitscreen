// Lift rider 2 above rider 1 (move its Unity transforms, then MjScene.SyncUnityToMjState) and log the fall.
using System;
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
        var hips2 = t2.Find("QuickRigCharacter_Hips");
        var hips1 = cam.target;
        var offset = (hips1.position + Vector3.up * 2.5f + Vector3.right * 0.3f) - hips2.position;
        o.AppendLine("hips1 " + hips1.position + " hips2 " + hips2.position + " offset " + offset);

        // Move every top-level child of rider 2 (hips chain, skis, poles) by the offset, tilted 70 degrees so it lands badly.
        var pivot = hips2.position;
        var rot = Quaternion.AngleAxis(70f, cam.transform.forward);
        for (int i = 0; i < t2.childCount; i++)
        {
            var c = t2.GetChild(i);
            c.position = pivot + offset + rot * (c.position - pivot);
            c.rotation = rot * c.rotation;
        }
        Mujoco.MjScene.Instance.SyncUnityToMjState();
        o.AppendLine("after sync hips2 " + hips2.position);

        float t0 = Time.time; int n = 0;
        Api.Frame["p2watch"] = () =>
        {
            float dt = Time.time - t0;
            if (dt >= n * 0.2f)
            {
                n++;
                Api.Log($"drop t={dt:F2} hips2={hips2.position} up2={hips2.up} hips1={hips1.position} up1={hips1.up}");
            }
            if (n >= 25) Api.Frame.Remove("p2watch");
        };
    }
}
