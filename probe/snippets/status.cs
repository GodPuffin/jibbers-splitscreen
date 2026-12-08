// Splitscreen plugin status: riders under Bodies, cameras and their targets, Rewired players' controllers.
using System;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        foreach (var rc in H.All<RagdollController>())
        {
            var hips = rc.transform.Find("QuickRigCharacter_Hips");
            o.AppendLine($"rider '{rc.transform.name}' hips={hips?.position} active={rc.isActiveAndEnabled}");
        }
        foreach (var fc in H.All<FollowCam>())
        {
            var cam = fc.GetComponent(Il2CppType.Of<Camera>()).Cast<Camera>();
            o.AppendLine($"camera '{fc.name}' at {fc.transform.position} rect={cam.rect} target={H.Fmt(fc.target)} ragdoll={H.Fmt(fc.targetRagdoll)}");
        }
        for (int i = 0; i < 3; i++)
        {
            var p = Rewired.ReInput.players.GetPlayer(i);
            o.AppendLine($"Player{i}: keyboard={p.controllers.hasKeyboard} mouse={p.controllers.hasMouse} joysticks={p.controllers.joystickCount}");
        }
        o.AppendLine("joysticks connected: " + Rewired.ReInput.controllers.joystickCount);
    }
}
