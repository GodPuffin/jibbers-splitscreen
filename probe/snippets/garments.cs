// Skinned renderers outside both riders (garments may be built outside the rider), with their root bone's rider.
using System;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static string PathOf(Transform t) { var s = t.name; for (var p = t.parent; p != null; p = p.parent) s = p.name + "/" + s; return s; }

    public static void Run(StringBuilder o)
    {
        Transform r1 = null, r2 = null;
        foreach (var x in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<RagdollController>(), true))
        {
            var r = x.Cast<RagdollController>();
            if (r.name.EndsWith("(P2)")) r2 = r.transform; else r1 = r.transform;
        }
        int n = 0;
        foreach (var x in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<SkinnedMeshRenderer>(), true))
        {
            var s = x.Cast<SkinnedMeshRenderer>();
            if (s.transform.IsChildOf(r1) || (r2 != null && s.transform.IsChildOf(r2))) continue;
            var bone = s.rootBone;
            string owner = bone == null ? "no root bone" : bone.IsChildOf(r1) ? "bones of P1" : r2 != null && bone.IsChildOf(r2) ? "bones of P2" : "bones elsewhere";
            o.AppendLine($"{PathOf(s.transform)} en={s.enabled} act={s.gameObject.activeInHierarchy} mesh={(s.sharedMesh == null ? "null" : s.sharedMesh.name)} mat={(s.sharedMaterial == null ? "null" : s.sharedMaterial.name)} {owner}");
            if (++n > 60) { o.AppendLine("..."); break; }
        }
        o.AppendLine($"{n} skinned renderers outside the riders");
    }
}
