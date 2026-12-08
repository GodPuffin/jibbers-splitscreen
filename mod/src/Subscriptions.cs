// MuJoCo step-event handlers that belong to a rider. The game does not unsubscribe a rider's parts (skis, poles,
// ragdoll parts) when the rider is destroyed, so a removed player 2 would still be called on every physics step: it
// throws there, and it could write into the simulation at addresses that now belong to another body. Leave takes
// player 2's handlers out first.
using System;
using System.Collections.Generic;
using System.Reflection;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;

namespace JibbersSplitscreen
{
    internal static class Subscriptions
    {
        static List<(PropertyInfo field, MethodInfo remove)> events;

        // MjScene's events: the delegate field (instance or static) and its remove_ accessor.
        static List<(PropertyInfo, MethodInfo)> Events()
        {
            if (events != null) return events;
            events = new List<(PropertyInfo, MethodInfo)>();
            var t = typeof(Mujoco.MjScene);
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            foreach (var m in t.GetMethods(all))
            {
                if (!m.Name.StartsWith("remove_") || m.GetParameters().Length != 1) continue;
                var p = t.GetProperty(m.Name.Substring(7), all);
                if (p?.GetMethod == null || p.GetMethod.IsStatic != m.IsStatic) continue;
                if (!typeof(Il2CppSystem.Delegate).IsAssignableFrom(p.PropertyType)) continue;
                events.Add((p, m));
            }
            return events;
        }

        // Removes every handler whose owner is under `root`, or whose owner was destroyed (those can only throw).
        // With root null, only the destroyed ones. Returns how many handlers were removed.
        internal static int RemoveOwnedBy(Transform root)
        {
            var scene = Mujoco.MjScene.Instance;
            int removed = 0;
            foreach (var (field, remove) in Events())
            {
                object target = field.GetMethod.IsStatic ? null : scene;
                if (target == null && !field.GetMethod.IsStatic) continue;
                Il2CppSystem.Delegate d;
                try { d = field.GetValue(target) as Il2CppSystem.Delegate; } catch { continue; }
                if (d == null) continue;
                var list = d.GetInvocationList();
                for (int i = 0; i < list.Length; i++)
                {
                    var e = list[i];
                    if (!Owned(e.Target, root)) continue;
                    try
                    {
                        var typed = Activator.CreateInstance(remove.GetParameters()[0].ParameterType, e.Pointer);
                        remove.Invoke(target, new[] { typed });
                        removed++;
                    }
                    catch (Exception ex) { Plugin.L.LogWarning($"couldn't remove a {field.Name} handler: {ex.Message}"); }
                }
            }
            return removed;
        }

        static bool Owned(Il2CppSystem.Object target, Transform root)
        {
            if (target == null) return false;
            // Unity's == treats destroyed objects as null, so test the reference itself.
            var unity = target.TryCast<UnityEngine.Object>();
            if (unity is not null)
            {
                if (!Session.Alive(unity)) return true;
                var c = target.TryCast<Component>();
                return c != null && root != null && c.transform.IsChildOf(root);
            }
            // A helper object (a compiler-made closure) that keeps its owning component in a field.
            var type = Refs.InteropType(target);
            if (type == null) return false;
            Il2CppObjectBase holder;
            try { holder = (Il2CppObjectBase)Activator.CreateInstance(type, target.Pointer); } catch { return false; }
            for (var t = type; t != null && Refs.IsGameType(t); t = t.BaseType)
                foreach (var p in Refs.FieldProperties(t, false))
                {
                    UnityEngine.Object value;
                    try { value = p.GetValue(holder) as UnityEngine.Object; } catch { continue; }
                    if (value is null || value.Pointer == IntPtr.Zero) continue;
                    if (!Session.Alive(value)) return true;
                    if (root != null && value is Component c && c.transform.IsChildOf(root)) return true;
                }
            return false;
        }
    }
}
