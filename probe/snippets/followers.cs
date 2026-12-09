// Game parts that follow one camera or one gamepad, found by reading the game's code (session 7), and whether this map
// uses them: the LOD system and the terrain scatter (Camera.main), the sky and background (Camera.main), missions
// (rider and camera of their own, hear every rider's knockouts), and rumble (the gamepad used last). Reads only.
using System;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    const BindingFlags F = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    static Type Find(string name)
    {
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
        {
            var t = a.GetType(name, false);
            if (t != null) return t;
        }
        return null;
    }

    static object Get(object o, string name)
    {
        try { return o.GetType().GetProperty(name, F)?.GetValue(o); } catch (Exception e) { return "<" + e.GetType().Name + ">"; }
    }

    static UnityEngine.Object[] Instances(Type t) =>
        t == null ? new UnityEngine.Object[0] : (UnityEngine.Object[])UnityEngine.Object.FindObjectsOfType(Il2CppType.From(t), true);

    static object As(UnityEngine.Object o, Type t) => Activator.CreateInstance(t, o.Pointer);

    public static void Run(StringBuilder o)
    {
        var main = Camera.main;
        o.AppendLine($"Camera.main: {H.Fmt(main)} at {(main != null ? main.transform.position.ToString() : "-")}");
        foreach (var fc in H.All<FollowCam>()) o.AppendLine($"  follow camera {H.Path(fc.transform)} tag={fc.tag} at {fc.transform.position}");

        var lod = Find("MTAssets.UltimateLODSystem.UltimateLevelOfDetail");
        var lods = Instances(lod);
        o.AppendLine($"UltimateLevelOfDetail (picks detail by Camera.main): {(lod == null ? "type not found" : lods.Length + " in the scene")}");
        for (int i = 0; i < Math.Min(lods.Length, 5); i++) o.AppendLine($"  {H.Path(((Component)As(lods[i], lod)).transform)}");

        var scatter = Find("byj");
        foreach (var s in Instances(scatter))
        {
            var b = (Behaviour)As(s, scatter);
            o.AppendLine($"terrain scatter (byj, drawn around Camera.main) {H.Path(b.transform)} enabled={b.isActiveAndEnabled} drawRadius={Get(b, "drawRadius")} terrain={H.Fmt(Get(b, "terrain"))}");
            var arr = Get(b, "entries");
            if (arr != null)
            {
                var len = arr.GetType().GetProperty("Length")?.GetValue(arr);
                var item = arr.GetType().GetProperty("Item");
                for (int i = 0; len is int n && i < n && i < 10; i++)
                {
                    var e = item.GetValue(arr, new object[] { i });
                    o.AppendLine($"  entry mesh={H.Fmt(Get(e, "mesh"))} weight={Get(e, "weight")}");
                }
            }
        }

        foreach (var e in H.All<EnvironmentManager>())
            o.AppendLine($"EnvironmentManager (background follows Camera.main) {H.Path(e.transform)} mountains={H.Fmt(e.bgMountainsPrefab)}");
        var sky = Find("byh");
        foreach (var s in Instances(sky))
        {
            var b = (Behaviour)As(s, sky);
            o.AppendLine($"sky (byh, uses Camera.main) {H.Path(b.transform)} enabled={b.isActiveAndEnabled} addCameraHeight={Get(b, "addCameraHeight")}");
        }

        var missions = Find("qz");
        foreach (var m in Instances(missions))
        {
            var b = (Behaviour)As(m, missions);
            o.AppendLine($"missions (qz) {H.Path(b.transform)} enabled={b.isActiveAndEnabled} phase={Get(b, "bbfx")} rider={H.Fmt(Get(b, "bbgc"))} camera={H.Fmt(Get(b, "bbgk"))}");
        }
        foreach (var h in H.All<MissionHud>()) o.AppendLine($"MissionHud {H.Path(h.transform)} active={h.isActiveAndEnabled} camera={H.Fmt(Get(h, "bgmy"))}");

        var rumble = Find("Rumble");
        var r = rumble?.GetProperty("bdor", F)?.GetValue(null);
        if (r == null) o.AppendLine("Rumble: no instance");
        else
        {
            var pad = Get(r, "bdoy") as Rewired.Joystick;
            o.AppendLine($"Rumble (vibrates the controller used last): pad={(pad == null ? "none" : $"'{pad.name}' id {pad.id}")}");
            if (pad != null)
                for (int p = 0; p < Rewired.ReInput.players.playerCount; p++)
                    if (Rewired.ReInput.players.GetPlayer(p).controllers.ContainsController(pad)) o.AppendLine($"  that pad belongs to Rewired player {p}");
        }
        o.AppendLine($"last active controller: {Rewired.ReInput.controllers.GetLastActiveController()?.name ?? "none"}");
    }
}
