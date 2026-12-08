// Which Rewired map categories each player has enabled (per controller type), and how the spawn point canvas renders.
using System;
using System.Linq;
using System.Text;
using Rewired;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        o.AppendLine("players: " + ReInput.players.playerCount + " joysticks: " + ReInput.controllers.joystickCount);
        for (int pid = 0; pid < ReInput.players.playerCount; pid++)
        {
            var p = ReInput.players.GetPlayer(pid);
            var sb = new StringBuilder($"Player{pid} '{p.name}' playing={p.isPlaying} kb={p.controllers.hasKeyboard} mouse={p.controllers.hasMouse} joy={p.controllers.joystickCount}:");
            foreach (var ct in new[] { ControllerType.Keyboard, ControllerType.Mouse, ControllerType.Joystick })
            {
                if (ct == ControllerType.Joystick && p.controllers.joystickCount == 0) continue;
                var maps = p.controllers.maps.GetMaps(ct, ct == ControllerType.Joystick ? p.controllers.Joysticks[0].id : 0);
                if (maps == null) continue;
                int n = maps.Cast<Il2CppSystem.Collections.Generic.ICollection<ControllerMap>>().Count;
                for (int i = 0; i < n; i++)
                {
                    var m = maps[i];
                    sb.Append($" {ct.ToString()[0]}:{ReInput.mapping.GetMapCategory(m.categoryId)?.name}={(m.enabled ? "on" : "off")}");
                }
            }
            o.AppendLine(sb.ToString());
        }
        foreach (var c in H.AllAssets<Canvas>())
        {
            if (!H.Alive(c) || c.gameObject.scene.name == null || !c.name.Contains("SpawnPoint")) continue;
            var scaler = c.GetComponent<UnityEngine.UI.CanvasScaler>();
            o.AppendLine($"canvas {H.Path(c.transform)} mode={c.renderMode} cam={H.Fmt(c.worldCamera)} enabled={c.enabled} active={c.gameObject.activeInHierarchy} scale={c.scaleFactor} scaler={(scaler == null ? "none" : scaler.uiScaleMode + " ref=" + scaler.referenceResolution)} sort={c.sortingOrder}");
        }
    }
}
