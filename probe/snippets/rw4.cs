// Rewired players at runtime, and the InputManager's user data.
using System;
using System.Text;
using Rewired;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        o.AppendLine($"ReInput ready={ReInput.isReady} players={ReInput.players.playerCount}");
        for (int i = 0; i < ReInput.players.playerCount; i++) { var p = ReInput.players.GetPlayer(i); o.AppendLine($"  {p.id} {p.name} '{p.descriptiveName}'"); }
        foreach (var m in H.AllAssets<InputManager_Base>())
        {
            if (!H.Alive(m)) continue;
            o.AppendLine($"InputManager {H.Path(m.transform)} type={m.GetIl2CppType().FullName} scene={m.gameObject.scene.name} userData players={m.userData?.playerCount}");
            var d = m.userData;
            for (int i = 0; d != null && i < d.playerCount; i++) { var pe = d.GetPlayer(i); o.AppendLine($"    editor[{i}] id={pe._id} name={pe._name} desc={pe._descriptiveName}"); }
        }
    }
}
