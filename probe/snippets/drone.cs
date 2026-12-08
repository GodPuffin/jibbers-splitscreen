// Spawn selector (drone) state: drones, each FollowCam's state and drone, the input context, each spawner's selector
// fields and the spawn point canvas.
using System;
using System.Linq;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        foreach (var d in H.AllAssets<Drone>())
        {
            if (!H.Alive(d) || d.gameObject.scene.name == null) continue;
            o.AppendLine($"drone {H.Path(d.transform)} scene={d.gameObject.scene.name} enabled={d.enabled} active={d.gameObject.activeInHierarchy} pos={d.transform.position}");
            H.Fields(o, d, "    ");
            foreach (var c in d.GetComponentsInChildren(Il2CppType.Of<Component>(), true)) o.AppendLine("    comp " + c.GetIl2CppType().Name + " at " + c.name);
        }
        o.AppendLine($"Drone.zkq={H.Fmt(Drone.zkq)} count={Drone.zkn?.Count}");
        foreach (var fc in H.All<FollowCam>())
            o.AppendLine($"FollowCam {H.Path(fc.transform)} state={fc.zlv} drone={H.Fmt(fc.znv)} photo={fc.photoMode} target={H.Fmt(fc.target)} pos={fc.transform.position} qa={H.Fmt(fc.zlw)}");
        foreach (var q in H.All<qa>()) o.AppendLine($"qa {H.Path(q.transform)} context={q.bban} pending={(q.bbao.HasValue ? q.bbao.Value.ToString() : "none")} bbap={q.bbap} bbaq={q.bbaq} bbar={q.bbar} bbas={q.bbas} bbal={q.bbal} bbam={q.bbam}");
        foreach (var s in H.All<RagdollSpawner>())
        {
            o.AppendLine($"spawner {H.Path(s.transform)} canChange={s.canChangeSpawn} yrf={s.yrf} yrg={s.yrg} yrh={s.yrh} yqt={s.yqt} yqs={s.yqs} chosen={H.Fmt(s.yre)} cam={H.Fmt(s.yra)} camera={H.Fmt(s.yrb)} yrc={H.Fmt(s.yrc)} canvas={H.Fmt(s.spawnPointCanvas)} canvasOn={(s.spawnPointCanvas != null && s.spawnPointCanvas.enabled)} markers={s.yrd?.Count} name={H.Fmt(s.spawnNameText)} yqy={s.yqy} yrl={s.yrl}");
        }
        foreach (var c in H.All<Camera>()) o.AppendLine($"camera {H.Path(c.transform)} enabled={c.enabled} rect={c.rect} depth={c.depth} tag={c.tag}");
    }
}
