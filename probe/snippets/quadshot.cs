// A screenshot of every player skiing: respawns each joined rider k on the same powder slope (SpotX, SpotZ), Spread m
// apart across it and facing downhill, through the mod's own respawn (spawn point k is moved there for that and put
// back), closes their menus, and saves a screenshot After seconds later to BepInEx\probe\out\quad.png.
using System;
using System.Reflection;
using System.Text;
using SplitProbe;
using UnityEngine;

public static class Script
{
    const float SpotX = -132.46f, SpotZ = -324.55f, Spread = 9, After = 5;

    public static void Run(StringBuilder o)
    {
        Type session = null, menus = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen") { session = a.GetType("JibbersSplitscreen.Session"); menus = a.GetType("JibbersSplitscreen.Menus"); }
        const BindingFlags S = BindingFlags.NonPublic | BindingFlags.Static, I = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var get = session.GetMethod("Get", S);
        var has = session.GetMethod("Has", S);
        var runAs = session.Assembly.GetType("JibbersSplitscreen.InputRouter").GetMethod("RunAs", S, null, new[] { typeof(int), typeof(Action) }, null);

        TerrainPainter.dgc(new Vector3(SpotX, 1000, SpotZ), out float h);
        Vector3 down = Vector3.forward; float best = 0;
        for (int a8 = 0; a8 < 8; a8++)
        {
            var dir = Quaternion.Euler(0, a8 * 45, 0) * Vector3.forward;
            TerrainPainter.dgc(new Vector3(SpotX + dir.x * 32, 1000, SpotZ + dir.z * 32), out float h2);
            if (h - h2 > best) { best = h - h2; down = dir; }
        }
        var right = Vector3.Cross(Vector3.up, down);

        var points = new System.Collections.Generic.List<(Jibbers.MapTools.SpawnPointData p, Vector3 pos, Vector3 rot)>();
        int n = 0;
        for (int k = 0; k < 4; k++)
        {
            var r = get.Invoke(null, new object[] { k });
            if (r == null || (k > 0 && !(bool)has.Invoke(null, new object[] { k }))) continue;
            n++;
        }
        int i = 0;
        for (int k = 0; k < 4; k++)
        {
            var r = get.Invoke(null, new object[] { k });
            if (r == null || (k > 0 && !(bool)has.Invoke(null, new object[] { k }))) continue;
            var spawner = r.GetType().GetField("Spawner", I).GetValue(r) as RagdollSpawner;
            var point = spawner.yqu[k];
            points.Add((point, point.position, point.rotation));
            var at = new Vector3(SpotX, 0, SpotZ) + right * ((i - (n - 1) / 2f) * Spread);
            TerrainPainter.dgc(new Vector3(at.x, 1000, at.z), out float y);
            point.position = new Vector3(at.x, y + 1.5f, at.z);
            point.rotation = Quaternion.LookRotation(down).eulerAngles;
            string name = point.name;
            int kk = k;
            Action select = () => spawner.ftc(name);
            runAs.Invoke(null, new object[] { kk, select });
            session.GetMethod("Respawn", S).Invoke(null, new object[] { kk });
            if ((bool)menus.GetMethod("IsOpen", S).Invoke(null, new object[] { kk })) menus.GetMethod("Close", S).Invoke(null, new object[] { kk });
            i++;
        }
        o.AppendLine($"respawned {i} riders across the slope at ({SpotX}, {SpotZ}), facing {down}; screenshot in {After} s");
        string path = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "probe", "out", "quad.png");
        int frames = 0; float start = Time.realtimeSinceStartup;
        Api.Frame["quadshot"] = () =>
        {
            if (++frames == 5) foreach (var x in points) { x.p.position = x.pos; x.p.rotation = x.rot; }
            if (Time.realtimeSinceStartup - start < After) return;
            ScreenCapture.CaptureScreenshot(path);
            Api.Log("quadshot: screenshot requested: " + path);
            Api.Frame.Remove("quadshot");
        };
    }
}
