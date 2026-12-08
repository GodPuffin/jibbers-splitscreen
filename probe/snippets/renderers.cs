// Lists the renderers under each rider (name, kind, enabled/active, mesh, material), to see which garments player 2
// lacks or hides.
using System;
using System.Collections.Generic;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static string Rel(Transform root, Transform t) { var s = t.name; for (var p = t.parent; p != null && p != root; p = p.parent) s = p.name + "/" + s; return s; }

    public static void Run(StringBuilder o)
    {
        foreach (var x in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<RagdollController>(), true))
        {
            var root = x.Cast<RagdollController>().transform;
            o.AppendLine("== " + root.name);
            foreach (var c in root.GetComponentsInChildren(Il2CppType.Of<Renderer>(), true))
            {
                var r = c.Cast<Renderer>();
                string mesh = "";
                var smr = r.TryCast<SkinnedMeshRenderer>();
                if (smr != null) mesh = smr.sharedMesh == null ? "mesh=null" : $"mesh={smr.sharedMesh.name} v={smr.sharedMesh.vertexCount}";
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null) mesh = mf.sharedMesh == null ? "mesh=null" : $"mesh={mf.sharedMesh.name}";
                var mat = r.sharedMaterial == null ? "null" : r.sharedMaterial.name;
                o.AppendLine($"  {r.GetIl2CppType().Name} {Rel(root, r.transform)} en={r.enabled} act={r.gameObject.activeInHierarchy} {mesh} mat={mat}");
            }
        }
    }
}
