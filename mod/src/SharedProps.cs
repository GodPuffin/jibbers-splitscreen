// Props around every rider. The map's static props (rails, boxes, trees: about 3000 of them) don't all have colliders
// in MuJoCo: StaticColliderPool keeps 1024 collider slots on the props near one centre, the game's rider (player 1),
// rebuilding the set as that rider moves (every 5 m or quarter second). Far from player 1, the others rode through
// rails and trees. Its gathering offers each candidate prop through one method (rkk in build 27195833: record, centre,
// previous stamp), which takes the prop if it's in range of that centre. On the first offer of each rebuild (the
// pool's stamp moved on), this also offers the props near players 2-4 with their own centre, and then skips player 1's
// offers of props already taken, so none is taken twice. Past 1024 props the pool keeps the nearest, each measured
// from the rider it was offered for.
using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace JibbersSplitscreen
{
    internal static unsafe class SharedProps
    {
        const string Limitation = "props (rails, trees) only have colliders around player 1";
        // Props a little past the pool's range are offered too; the pool checks the range itself.
        const float Margin = 10f;

        static bool installed, broken, injecting;
        static Action<StaticColliderPool, int, Vector3, int> callOffer;
        static int offStamp, offCount, offRange, offRecords, offRecordCount, stride, offPos, offRadius;
        static int lastStamp = int.MinValue;
        static readonly HashSet<int> taken = new HashSet<int>();
        static long offeredFor;
        static bool firstLogged;

        internal static void Install()
        {
            try
            {
                var t = typeof(StaticColliderPool);
                // The offer: the one void instance method taking (int, Vector3, int).
                var found = new List<System.Reflection.MethodInfo>();
                foreach (var m in t.GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                {
                    var ps = m.GetParameters();
                    if (m.ReturnType == typeof(void) && ps.Length == 3 && ps[0].ParameterType == typeof(int) && ps[1].ParameterType == typeof(Vector3) && ps[2].ParameterType == typeof(int))
                        found.Add(m);
                }
                if (found.Count != 1) { Plugin.L.LogWarning($"can't tell which StaticColliderPool method offers a prop ({found.Count} candidates); {Limitation}"); return; }
                var offer = found[0];
                var klass = Il2CppClassPointerStore<StaticColliderPool>.NativeClassPtr;
                var rklass = Il2CppClassPointerStore<StaticColliderPool.Record>.NativeClassPtr;
                offStamp = Offset(klass, "bisq"); offCount = Offset(klass, "bisg"); offRange = Offset(klass, "bisl");
                offRecords = Offset(klass, "birm"); offRecordCount = Offset(klass, "biro");
                uint align = 0;
                stride = rklass == IntPtr.Zero ? 0 : IL2CPP.il2cpp_class_value_size(rklass, ref align);
                // A field's offset in a value type counts the object header (16 bytes) of its boxed form.
                offPos = Offset(rklass, "position") - 0x10; offRadius = Offset(rklass, "boundingRadius") - 0x10;
                if (offStamp < 0 || offCount < 0 || offRange < 0 || offRecords < 0 || offRecordCount < 0 || stride <= 0 || offPos < 0 || offRadius < 0)
                {
                    Plugin.L.LogWarning($"can't find the props pool's fields (stamp 0x{offStamp:X}, count 0x{offCount:X}, range 0x{offRange:X}, records 0x{offRecords:X}/0x{offRecordCount:X}, record {stride} bytes, position {offPos}, radius {offRadius}); {Limitation}");
                    return;
                }
                if (!InputRouter.ClaimCode(offer)) { Plugin.L.LogWarning($"StaticColliderPool.{offer.Name} shares code with a method already patched; {Limitation}"); return; }
                callOffer = (Action<StaticColliderPool, int, Vector3, int>)Delegate.CreateDelegate(typeof(Action<StaticColliderPool, int, Vector3, int>), offer);
                Plugin.Patcher.Patch(offer, prefix: new HarmonyMethod(typeof(SharedProps), nameof(BeforeOffer)));
                installed = true;
                Plugin.L.LogInfo($"props: StaticColliderPool.{offer.Name} also offers the props near players 2-4 in splitscreen");
            }
            catch (Exception e) { Plugin.L.LogWarning($"couldn't set up props around every rider: {e.Message}; {Limitation}"); }
        }

        static int Offset(IntPtr klass, string name)
        {
            if (klass == IntPtr.Zero) return -1;
            var f = IL2CPP.il2cpp_class_get_field_from_name(klass, name);
            return f == IntPtr.Zero ? -1 : (int)IL2CPP.il2cpp_field_get_offset(f);
        }

        public static bool BeforeOffer(StaticColliderPool __instance, int __0, Vector3 __1, int __2)
        {
            if (injecting || broken || !installed || !Session.Shared || __instance == null) return true;
            try
            {
                byte* pool = (byte*)__instance.Pointer;
                int stamp = *(int*)(pool + offStamp);
                if (stamp != lastStamp)
                {
                    lastStamp = stamp;
                    taken.Clear();
                    OfferOthers(__instance, pool, __1, __2);
                }
                return !taken.Contains(__0);
            }
            catch (Exception e)
            {
                broken = true;
                injecting = false;
                Plugin.L.LogWarning($"props around every rider failed: {e.Message}; {Limitation} from now on");
                return true;
            }
        }

        static void OfferOthers(StaticColliderPool pool, byte* p, Vector3 centre0, int previous)
        {
            int n = *(int*)(p + offRecordCount);
            byte* array = *(byte**)(p + offRecords);
            if (array == null || n <= 0) return;
            byte* records = array + 0x20; // an IL2CPP array's elements follow its 32-byte header
            if (n > *(int*)(array + 0x18)) n = *(int*)(array + 0x18);
            float range = *(float*)(p + offRange) + Margin;
            for (int k = 1; k < Session.Max; k++)
            {
                if (!Session.Has(k)) continue;
                var at = Session.Get(k).Phys.RootPosition();
                if (at == null) continue;
                var c = at.Value;
                if ((c - centre0).sqrMagnitude < 1f) continue;
                for (int i = 0; i < n; i++)
                {
                    if (taken.Contains(i)) continue;
                    byte* r = records + (long)i * stride;
                    if ((*(Vector3*)(r + offPos) - c).magnitude - *(float*)(r + offRadius) > range) continue;
                    int before = *(int*)(p + offCount);
                    injecting = true;
                    try { callOffer(pool, i, c, previous); }
                    finally { injecting = false; }
                    if (*(int*)(p + offCount) > before) { taken.Add(i); offeredFor++; }
                }
            }
            if (!firstLogged && offeredFor > 0)
            {
                firstLogged = true;
                Plugin.L.LogInfo($"props: first rebuild with colliders around the other riders ({offeredFor} props for them)");
            }
        }
    }
}
