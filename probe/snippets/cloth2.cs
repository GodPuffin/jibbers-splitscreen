// Step 1 of dressing player 2 in cloth: a copy of player 1's cloth simulation (Systems/Cloth), made under an inactive
// holder so its Awake waits, with bodyContainer pointed at player 2's rider, then activated. Reports the static
// singleton before and after, and puts player 1's back. The copy is kept in Api.Store["cloth2"].
using System;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        RagdollController r1 = null, r2 = null;
        foreach (var x in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<RagdollController>(), true))
        {
            var r = x.Cast<RagdollController>();
            if (r.name.EndsWith("(P2)")) r2 = r; else r1 = r;
        }
        if (r2 == null) { o.AppendLine("no player 2"); return; }
        ClothManager cm1 = null;
        foreach (var x in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<ClothManager>(), true))
        {
            var c = x.Cast<ClothManager>();
            o.AppendLine($"cloth {H.Path(c.transform)} rider={(c.wqz == null ? "null" : c.wqz.name)} scene={c.gameObject.scene.name}");
            if (c.wqz != null && c.wqz.Pointer == r1.Pointer) cm1 = c;
        }
        if (cm1 == null) { o.AppendLine("no cloth for player 1"); return; }
        var single = ClothManager.wmy;
        o.AppendLine($"singleton before: {H.Fmt(single)}");

        var holder = new GameObject("ClothHolder(P2)");
        holder.SetActive(false);
        var go = UnityEngine.Object.Instantiate(cm1.gameObject, holder.transform);
        go.name = cm1.gameObject.name + "(P2)";
        var cm2 = go.GetComponent<ClothManager>();
        cm2.bodyContainer = r2.transform;
        o.AppendLine($"copy made: rider={(cm2.wqz == null ? "null" : cm2.wqz.name)} bodyContainer={H.Fmt(cm2.bodyContainer)}");
        go.transform.SetParent(cm1.transform.parent, false);
        UnityEngine.Object.Destroy(holder);
        o.AppendLine($"activated: active={go.activeInHierarchy} singleton now: {H.Fmt(ClothManager.wmy)}");
        if (ClothManager.wmy == null || ClothManager.wmy.Pointer != single.Pointer) { ClothManager.wmy = single; o.AppendLine("put player 1's back"); }
        Api.Store["cloth2"] = cm2;
    }
}
