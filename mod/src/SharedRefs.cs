// Scene objects the game has one of keep references to the riders that spawned. When a joined rider is destroyed,
// those references dangle, and the game uses them without checking.
//
// CustomContactFriction (Systems/Custom Physics), whose physics-step handler models ski and rail contacts, keeps the
// rider that spawned last (zzh in build 27195833) and the skis of every rider that spawned (zzg). After the last
// joined player left, a hard rail contact called Knockout on their destroyed RagdollController: a
// NullReferenceException in MjScene's step. After a rider is destroyed, a destroyed rider there becomes player 1's,
// and destroyed objects leave its lists.
using System;
using System.Collections.Generic;
using System.Reflection;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace JibbersSplitscreen
{
    internal static class SharedRefs
    {
        static List<PropertyInfo> riderFields, objectLists;

        static void Resolve()
        {
            if (riderFields != null) return;
            riderFields = new List<PropertyInfo>();
            objectLists = new List<PropertyInfo>();
            foreach (var p in typeof(CustomContactFriction).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (p.GetMethod == null || p.GetIndexParameters().Length > 0 || !Refs.HasNativeField(p)) continue;
                var t = p.PropertyType;
                if (t == typeof(RagdollController) && p.SetMethod != null) riderFields.Add(p);
                else if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(Il2CppSystem.Collections.Generic.List<>)
                         && typeof(UnityEngine.Object).IsAssignableFrom(t.GetGenericArguments()[0])) objectLists.Add(p);
            }
        }

        // After a joined rider is destroyed.
        internal static void Repair(RagdollController playerOne)
        {
            Resolve();
            if (riderFields.Count == 0 && objectLists.Count == 0) return;
            foreach (var o in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<CustomContactFriction>(), true))
            {
                var f = o.Cast<CustomContactFriction>();
                foreach (var p in riderFields)
                {
                    try
                    {
                        var v = p.GetValue(f) as RagdollController;
                        // Not `v == null`: Unity's == is true for a destroyed object, the very case here.
                        if (ReferenceEquals(v, null) || v.Pointer == IntPtr.Zero || Session.Alive(v)) continue;
                        p.SetValue(f, Session.Alive(playerOne) ? playerOne : null);
                        Plugin.L.LogInfo($"{p.DeclaringType.Name}.{p.Name} pointed at a rider that left; it's player 1's again");
                    }
                    catch (Exception e) { Plugin.L.LogWarning($"couldn't repair {p.DeclaringType.Name}.{p.Name}: {e.Message}"); }
                }
                foreach (var p in objectLists)
                {
                    try
                    {
                        var list = p.GetValue(f);
                        if (list == null) continue;
                        var t = list.GetType();
                        var count = t.GetProperty("Count");
                        var item = t.GetMethod("get_Item");
                        var removeAt = t.GetMethod("RemoveAt");
                        int removed = 0;
                        for (int i = (int)count.GetValue(list) - 1; i >= 0; i--)
                        {
                            var x = item.Invoke(list, new object[] { i }) as UnityEngine.Object;
                            if (x != null && Session.Alive(x)) continue;
                            removeAt.Invoke(list, new object[] { i });
                            removed++;
                        }
                        if (removed > 0) Plugin.L.LogInfo($"removed {removed} destroyed objects from {p.DeclaringType.Name}.{p.Name}");
                    }
                    catch (Exception e) { Plugin.L.LogWarning($"couldn't clean {p.DeclaringType.Name}.{p.Name}: {(e.InnerException ?? e).Message}"); }
                }
            }
        }
    }
}
