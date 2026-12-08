// For every game component type that has a method taking a ResetEvent, lists each instance in the scene with its path
// and which rider it sits under, to see why player 2's clone has fewer reset handlers than player 1.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    static string Path(Transform t)
    {
        var s = t.name;
        for (var p = t.parent; p != null; p = p.parent) s = p.name + "/" + s;
        return s;
    }

    public static void Run(StringBuilder o)
    {
        var game = typeof(RagdollController).Assembly;
        const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        Transform root1 = null, root2 = null;
        foreach (var rc in H.All<RagdollController>())
            if (rc.transform.name.EndsWith("(P2)")) root2 = rc.transform; else root1 = rc.transform;
        o.AppendLine($"root1={(root1 == null ? "-" : root1.name)} root2={(root2 == null ? "-" : root2.name)}");
        Type[] all; try { all = game.GetTypes(); } catch (ReflectionTypeLoadException e) { all = e.Types; }
        foreach (var t in all)
        {
            if (t == null || !typeof(Component).IsAssignableFrom(t)) continue;
            var ms = t.GetMethods(F).Where(m => m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType.Name == "ResetEvent").ToList();
            if (ms.Count == 0) continue;
            o.AppendLine($"{t.Name}: {string.Join(", ", ms.Select(m => m.Name + "->" + m.ReturnType.Name))}");
            Il2CppSystem.Type it;
            try { it = Il2CppType.From(t); } catch { o.AppendLine("  (no il2cpp type)"); continue; }
            foreach (var c in UnityEngine.Object.FindObjectsOfType(it, true))
            {
                var tr = c.Cast<Component>().transform;
                var who = root1 != null && tr.IsChildOf(root1) ? "P1" : root2 != null && tr.IsChildOf(root2) ? "P2" : "--";
                o.AppendLine($"  {who} {Path(tr)} active={tr.gameObject.activeInHierarchy}");
            }
        }
    }
}
