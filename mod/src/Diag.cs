// Optional trace for debugging joins and leaves: where player 1's root body is in MuJoCo and in Unity, at each step of
// a join and for a few frames after. Off unless Debug.TraceJoin is set in the config.
using System;
using Il2CppInterop.Runtime;
using Mujoco;
using UnityEngine;

namespace JibbersSplitscreen
{
    internal static unsafe class Diag
    {
        static MjBaseJoint free;
        static Transform body;
        static int framesLeft;

        internal static bool On => Plugin.TraceJoin.Value;

        internal static void Start(Transform root1, int frames)
        {
            if (!On) return;
            free = null; body = null;
            foreach (var c in root1.GetComponentsInChildren(Il2CppType.Of<MjBaseJoint>(), true))
            {
                var j = c.Cast<MjBaseJoint>();
                if (j.name == "Free") { free = j; body = j.transform.parent; break; }
            }
            framesLeft = frames;
        }

        // Logs only while a trace is running.
        internal static void Point(string where)
        {
            if (!On || free == null || framesLeft <= 0) return;
            var scene = MjScene.Instance;
            string mj = "-";
            if (scene != null && scene.Model != null && scene.Data != null)
            {
                int id = free.MujocoId, qa = free.QposAddress;
                if (id >= 0 && id < scene.Model->njnt && qa >= 0 && qa == ((int*)scene.Model->jnt_qposadr)[id])
                {
                    var q = (double*)scene.Data->qpos;
                    mj = $"({q[qa]:F2}, {q[qa + 2]:F2}, {q[qa + 1]:F2}) @{qa}";
                }
                else mj = $"unbound id={id} qa={qa}";
            }
            Plugin.L.LogInfo($"trace f={Time.frameCount} {where}: p1 mujoco={mj} unity={(Session.Alive(body) ? body.position.ToString("F2") : "-")} builds={scene?.FullBuildCount} lastMs={(scene != null ? scene.LastRebuildMs : 0):F0}");
        }

        static Vector3 last;

        // Logs when player 1's root body has jumped since the last check; used after every wrapped game method.
        internal static void Moved(string where)
        {
            if (!On || free == null || framesLeft <= 0) return;
            var scene = MjScene.Instance;
            if (scene == null || scene.Model == null || scene.Data == null) return;
            int id = free.MujocoId, qa = free.QposAddress;
            if (id < 0 || id >= scene.Model->njnt || qa < 0 || qa != ((int*)scene.Model->jnt_qposadr)[id]) return;
            var q = (double*)scene.Data->qpos;
            var now = new Vector3((float)q[qa], (float)q[qa + 2], (float)q[qa + 1]);
            if ((now - last).sqrMagnitude > 0.25f) Plugin.L.LogInfo($"trace f={Time.frameCount} p1 moved {last.ToString("F2")} -> {now.ToString("F2")} in {where}");
            last = now;
        }

        internal static void EndFrame()
        {
            if (framesLeft > 0) framesLeft--;
        }
    }
}
