// Powder far from player 1: picks a deep-powder slope (painter's dge 0.35 or more, about 14 degrees) Near-Far m from player 1,
// respawns rider K there facing downhill through the mod's own respawn (spawn point Pick is moved there for that and
// put back), then logs every 0.5 s for 15 s (BepInEx log, source "powderslide"): speed, how far the root is above the
// snow surface, the friction pass's powder flag, the map's powder there, whether the rider's cell is in the painter's
// window and has a tile (tracks), the tiles in use, and the distance to player 1.
using System;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    const int K = 1;
    const int Pick = 0;
    const float Near = 350, Far = 600;
    // A fixed spot to compare runs (NaN: search the ring). (-132.5, -324.5): Joyosa Park, 8 m drop over 32 m.
    const float SpotX = -132.46f, SpotZ = -324.55f;

    public static void Run(StringBuilder o)
    {
        Type session = null, friction = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen") { session = a.GetType("JibbersSplitscreen.Session"); friction = a.GetType("JibbersSplitscreen.SharedFriction"); }
        const BindingFlags S = BindingFlags.NonPublic | BindingFlags.Static, I = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var rk = session.GetMethod("Get", S).Invoke(null, new object[] { K });
        var r0 = session.GetMethod("Get", S).Invoke(null, new object[] { 0 });
        var spawner = rk.GetType().GetField("Spawner", I).GetValue(rk) as RagdollSpawner;
        var phys = rk.GetType().GetField("Phys", I).GetValue(rk);
        var phys0 = r0.GetType().GetField("Phys", I).GetValue(r0);
        var rootPos = phys.GetType().GetMethod("RootPosition");
        var p1 = (rootPos.Invoke(phys0, null) as Vector3?) ?? Vector3.zero;

        // The powder spot in the ring whose slope is nearest 8 m of drop over 32 m (about 14 degrees, steep enough to
        // slide), at most 120 m above or below player 1 (the level, not the mountains around it), with powder 16, 32 and
        // 48 m downhill too and an even slope.
        float best = 0, drop32 = 0; Vector3 at = Vector3.zero, down = Vector3.forward;
        bool fixedSpot = !float.IsNaN(SpotX);
        for (float x = fixedSpot ? SpotX : p1.x - Far; x <= (fixedSpot ? SpotX : p1.x + Far); x += 16)
            for (float z = fixedSpot ? SpotZ : p1.z - Far; z <= (fixedSpot ? SpotZ : p1.z + Far); z += 16)
            {
                float d = new Vector2(x - p1.x, z - p1.z).magnitude;
                if (!fixedSpot && (d < Near || d > Far)) continue;
                if (!Powder(x, z, out float h)) continue;
                for (int a8 = 0; a8 < 8; a8++)
                {
                    var dir = Quaternion.Euler(0, a8 * 45, 0) * Vector3.forward;
                    if (Mathf.Abs(h - p1.y) > 120) continue;
                    if (!Powder(x + dir.x * 16, z + dir.z * 16, out float h1) || !Powder(x + dir.x * 32, z + dir.z * 32, out float h2) || !Powder(x + dir.x * 48, z + dir.z * 48, out float h3)) continue;
                    float drop = h - h2;
                    if (h - h1 < 2 || h1 - h2 < 2 || h2 - h3 < 2) continue;
                    float score = 100 - Mathf.Abs(drop - 8);
                    if (score > best) { best = score; at = new Vector3(x, h, z); down = dir; drop32 = drop; }
                }
            }
        if (best <= 0) { o.AppendLine("no powder slope found"); return; }
        o.AppendLine($"spot {at}, {Vector3.Distance(at, p1):F0} m from player 1, drops {drop32:F1} m over 32 m");

        var point = spawner.yqu[Pick];
        var savedPos = point.position; var savedRot = point.rotation;
        point.position = at + Vector3.up * 1.5f;
        // SpawnPointData.rotation is a Vector3: Euler angles if any spawn point has one beyond 1, else a direction.
        bool euler = false;
        for (int i = 0; i < spawner.yqu.Count; i++) { var r = spawner.yqu[i].rotation; if (Mathf.Abs(r.x) > 1.01f || Mathf.Abs(r.y) > 1.01f || Mathf.Abs(r.z) > 1.01f) euler = true; }
        o.AppendLine($"spawn point rotations are {(euler ? "Euler angles" : "directions")} (e.g. {savedRot})");
        point.rotation = euler ? Quaternion.LookRotation(down).eulerAngles : down;
        var runAs = session.Assembly.GetType("JibbersSplitscreen.InputRouter").GetMethod("RunAs", S, null, new[] { typeof(int), typeof(Action) }, null);
        Action select = () => spawner.ftc(point.name);
        runAs.Invoke(null, new object[] { K, select });
        session.GetMethod("Respawn", S).Invoke(null, new object[] { K });
        int frames = 0;
        Api.Frame["powderslide-put-back"] = () => { if (++frames < 3) return; point.position = savedPos; point.rotation = savedRot; Api.Frame.Remove("powderslide-put-back"); };
        o.AppendLine($"respawned player {K + 1} there through spawn point [{Pick}] '{point.name}'; log follows (powderslide)");

        var log = BepInEx.Logging.Logger.CreateLogSource("powderslide");
        var flags = (byte[])friction.GetField("powderFlag", S).GetValue(null);
        var tp = TerrainPainter._wcx_k__BackingField;
        float start = Time.realtimeSinceStartup, next = start + 0.5f;
        Vector3? last = null; float travelled = 0;
        Api.Frame["powderslide"] = () =>
        {
            float t = Time.realtimeSinceStartup;
            if (t < next) return;
            next += 0.5f;
            var p = rootPos.Invoke(phys, null) as Vector3?;
            if (p == null) return;
            var pos = p.Value;
            float step = last.HasValue ? Vector3.Distance(last.Value, pos) : 0;
            travelled += step; last = pos;
            float ground = 0;
            TerrainPainter.dgc(new Vector3(pos.x, pos.y + 50, pos.z), out ground);
            int cx = Mathf.FloorToInt(pos.x / 16), cz = Mathf.FloorToInt(pos.z / 16);
            var w = tp.wdx; int dim = tp.windowDim;
            bool inWindow = cx >= w.x && cx < w.x + dim && cz >= w.y && cz < w.y + dim;
            bool tile = tp.wdr.ContainsKey(new Vector2Int(cx, cz));
            var q = (rootPos.Invoke(phys0, null) as Vector3?) ?? Vector3.zero;
            log.LogInfo($"p{K + 1} t {t - start:F1}: speed {step / 0.5f * 3.6f:F0} km/h, {travelled:F0} m, root {pos.y - ground:F2} m above the snow, flag {flags[K]}, powder {TerrainPainter.dge(new Vector3(pos.x, ground, pos.z)):F2}, cell {cx},{cz} {(inWindow ? "in" : "outside")} the window, tile {tile}, {tp.wdr.Count} tiles in use, {Vector2.Distance(new Vector2(q.x, q.z), new Vector2(pos.x, pos.z)):F0} m from player 1");
            if (t - start > 15) Api.Frame.Remove("powderslide");
        };
    }

    static bool Powder(float x, float z, out float h)
    {
        if (!TerrainPainter.dgc(new Vector3(x, 1000, z), out h)) return false;
        return TerrainPainter.dge(new Vector3(x, h, z)) >= 0.35f;
    }
}
