// Lights and lift lines far from player 1. For each DynamicLight within 150 m of any rider's camera: its distance to
// each camera, the distance it last measured (vik in build 27195833) and whether its first Light is on, at what
// intensity. For each LiftLine: its hide, slow-update and pause distances (vjo, vjp, vjq), each camera's distance to its
// bounds (vjn), and whether its first renderer is shown. Lights.cs and Lifts.cs make these follow every rider. Reads only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var cams = H.All<FollowCam>().Where(c => c.isActiveAndEnabled).ToArray();
        o.AppendLine("cameras: " + string.Join(", ", cams.Select(c => $"{H.Path(c.transform)} at {c.transform.position}")));

        int listed = 0, on = 0, near = 0;
        foreach (var l in H.All<DynamicLight>())
        {
            var p = l.transform.position;
            var d = cams.Select(c => (c.transform.position - p).magnitude).ToArray();
            if (d.Length == 0 || d.Min() > 150f) continue;
            near++;
            bool lit = false; float intensity = 0;
            var lights = l.vio;
            if (lights != null && lights.Length > 0 && H.Alive(lights[0].Item1)) { lit = lights[0].Item1.enabled && lights[0].Item1.gameObject.activeInHierarchy; intensity = lights[0].Item1.intensity; }
            if (lit) on++;
            if (listed++ < 40)
                o.AppendLine($"light {H.Path(l.transform)}: m to cameras {string.Join("/", d.Select(x => x.ToString("0")))}, measured {l.vik:0}, near {l.vic:0}, far {l.vib:0}, on {lit} ({intensity:0.00})");
        }
        o.AppendLine($"{near} lights within 150 m of a camera, {on} on");

        foreach (var line in H.All<LiftLine>())
        {
            var b = line.vjn;
            var d = cams.Select(c => Mathf.Sqrt(b.SqrDistance(c.transform.position))).ToArray();
            var renderers = line.vjm;
            string shown = renderers == null || renderers.Count == 0 || !H.Alive(renderers[0]) ? "?" : renderers[0].enabled.ToString();
            o.AppendLine($"LiftLine {H.Path(line.transform)}: hide {line.vjo:0}, slow {line.vjp:0}, pause {line.vjq:0}; m from cameras to its bounds {string.Join("/", d.Select(x => x.ToString("0")))}; first renderer shown {shown}");
        }
    }
}
