// Chairlifts and T-bars for every rider. Two things about lifts followed player 1 only:
//
// - Seats. A lift carrier is something to grab or sit on only while it has a "shadow": a MuJoCo body from a small
//   pool per kind of carrier (PooledGrabTarget's pools, GrabShadow_chair_0.. in Joyosa Park). A few times a second the
//   game hands the pool out to the carriers nearest the rider in the scene's rider slot (Manager.bbbt), which outside a
//   rider's own code is player 1. So a joined player away from player 1 found no carrier to grab. The hand-out is one
//   static method per kind (etu in build 27195833: kind, pool, centre; found by that signature). During a splitscreen
//   game this splits each pool between the riders: an equal share each, a shadow staying with the rider nearest its
//   carrier. The game's hand-out then runs once per rider, with that rider's share and centre (player 1's centre
//   moved to the rider: the game measures from a point on player 1's body).
//
// - Lift lines. Each line measures three distances from player 1's camera (LiftLine.vjt, a FollowCam). Past the first
//   (vjo in build 27195833, measured to the line's bounds vjn) its cable, masts and chairs are hidden and it stops
//   updating, so player 2 couldn't see a lift until player 1 came near. Past the second (vjp, also to the bounds) it
//   updates only every other frame. Past the third (vjq, per carrier) a carrier stands still, so chairs near a joined
//   player stood still and jumped ahead when player 1 came near. While a joined player's camera is within one of these
//   distances, the line's update runs with that distance at zero, which the game takes as "no limit": the line shows,
//   updates every frame, and all its carriers move. The distances are found by those names, the bounds as LiftLine's
//   one Bounds field; the pause distance is measured to the straight line between the stations, plus a margin.
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;

namespace JibbersSplitscreen
{
    internal static class Lifts
    {
        const int Max = RiderStatics.Max;
        const string SeatLimitation = "lift seats only follow player 1, so other players can't ride lifts far from player 1";
        const string MoveLimitation = "lift chairs far from player 1's camera stand still for the other players";
        // A line counts as near a joined player's camera a little past the pause distance, measured to the straight line
        // between its stations.
        const float Margin = 30f;

        // The hand-out, the pool's list type and its members, and a shadow's carrier.
        static MethodInfo handOut;
        static Type poolType;
        static PropertyInfo poolCount, poolItem, shadowCarrier;
        static MethodInfo poolAdd, poolClear;
        static bool inside, seatsBroken;
        // Each rider's share of a pool, kept per kind of carrier and refilled on each hand-out.
        static readonly Dictionary<string, object[]> shares = new Dictionary<string, object[]>();
        static readonly HashSet<string> logged = new HashSet<string>();

        // A lift line's distances from player 1's camera, by index: hidden past the first, updated every other frame past
        // the second, carriers paused past the third. Names from build 27195833.
        const int Hide = 0, Slow = 1, Pause = 2;
        static readonly string[] distanceNames = { "vjo", "vjp", "vjq" };
        static readonly string[] distanceLimits =
        {
            "lifts far from player 1's camera are invisible to the other players",
            "lifts far from player 1's camera move only every other frame for the other players",
            MoveLimitation,
        };
        static readonly PropertyInfo[] distances = new PropertyInfo[3];
        // Where each sits in a LiftLine, for reading it raw on every line's update (-1: through the property).
        static readonly int[] distanceOffsets = { -1, -1, -1 };
        static readonly bool[] distanceLogged = new bool[3];
        // Where the line's bounds sit, which the game measures the first two distances to (-1: not found).
        static int boundsOffset = -1;
        // Where each line's stations are, for the pause distance.
        static readonly Dictionary<IntPtr, (Vector3 a, Vector3 b)> lineEnds = new Dictionary<IntPtr, (Vector3, Vector3)>();
        // The joined players' camera positions, read once a frame.
        static readonly Vector3[] cameraAt = new Vector3[Max];
        static int cameraFrame = -1, cameraCount;
        static bool linesBroken;

        internal static void Install()
        {
            InstallSeats();
            InstallLines();
        }

        static void InstallSeats()
        {
            try
            {
                const BindingFlags S = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                const BindingFlags I = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                var found = new List<MethodInfo>();
                foreach (var m in typeof(PooledGrabTarget).GetMethods(S))
                {
                    var ps = m.GetParameters();
                    if (m.ReturnType == typeof(void) && ps.Length == 3 && ps[0].ParameterType == typeof(string)
                        && ps[1].ParameterType.IsGenericType && ps[1].ParameterType.GetGenericTypeDefinition() == typeof(Il2CppSystem.Collections.Generic.List<>)
                        && ps[2].ParameterType == typeof(Vector3))
                        found.Add(m);
                }
                if (found.Count != 1) { Plugin.L.LogWarning($"can't tell which PooledGrabTarget method hands out lift seats ({found.Count} candidates); {SeatLimitation}"); return; }
                handOut = found[0];
                poolType = handOut.GetParameters()[1].ParameterType;
                var shadowType = poolType.GetGenericArguments()[0];
                foreach (var p in shadowType.GetProperties(I))
                    if (p.PropertyType == typeof(PooledGrabTarget) && Refs.HasNativeField(p)) { shadowCarrier = p; break; }
                poolCount = poolType.GetProperty("Count");
                poolItem = poolType.GetProperty("Item");
                poolAdd = poolType.GetMethod("Add");
                poolClear = poolType.GetMethod("Clear", Type.EmptyTypes);
                if (shadowCarrier == null || poolCount == null || poolItem == null || poolAdd == null || poolClear == null)
                {
                    Plugin.L.LogWarning($"can't read the lift seat pools ({shadowType.Name}: carrier {shadowCarrier?.Name ?? "?"}); {SeatLimitation}");
                    return;
                }
                if (!InputRouter.ClaimCode(handOut)) { Plugin.L.LogWarning($"PooledGrabTarget.{handOut.Name} shares code with a method already patched; {SeatLimitation}"); return; }
                Plugin.Patcher.Patch(handOut, prefix: new HarmonyMethod(typeof(Lifts), nameof(BeforeHandOut)));
                Plugin.L.LogInfo($"lifts: PooledGrabTarget.{handOut.Name} hands out lift seats; in splitscreen each player gets a share near them");
            }
            catch (Exception e) { Plugin.L.LogWarning($"couldn't set up lift seats for every rider: {e.Message}; {SeatLimitation}"); }
        }

        static void InstallLines()
        {
            try
            {
                const BindingFlags I = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                string all = string.Join("; ", distanceLimits);
                var update = AccessTools.Method(typeof(LiftLine), "Update");
                if (update == null) { Plugin.L.LogWarning("can't find LiftLine.Update; " + all); return; }
                var found = new List<string>();
                for (int i = 0; i < distances.Length; i++)
                {
                    var p = typeof(LiftLine).GetProperty(distanceNames[i], I);
                    if (p == null || p.PropertyType != typeof(float) || !Refs.HasNativeField(p))
                    {
                        Plugin.L.LogWarning($"can't find LiftLine's {distanceNames[i]} distance (build 27195833's name); {distanceLimits[i]}");
                        continue;
                    }
                    distances[i] = p;
                    distanceOffsets[i] = Refs.InstanceOffset(p);
                    found.Add(p.Name + (distanceOffsets[i] >= 0 ? $" at 0x{distanceOffsets[i]:X}" : " through Il2CppInterop"));
                }
                if (found.Count == 0) return;
                var boxes = new List<PropertyInfo>();
                foreach (var p in typeof(LiftLine).GetProperties(I))
                    if (p.PropertyType == typeof(Bounds) && Refs.HasNativeField(p)) boxes.Add(p);
                if (boxes.Count == 1)
                {
                    boundsOffset = Refs.InstanceOffset(boxes[0]);
                    if (boundsOffset >= 0) found.Add($"bounds {boxes[0].Name} at 0x{boundsOffset:X}");
                }
                if (boundsOffset < 0) Plugin.L.LogWarning($"can't find LiftLine's bounds field ({boxes.Count} candidates, or no offset); a joined player's distance to a line is measured to the line between its stations");
                if (!InputRouter.ClaimCode(update)) { Plugin.L.LogWarning("LiftLine.Update shares code with a method already patched; " + all); return; }
                Plugin.Patcher.Patch(update, prefix: new HarmonyMethod(typeof(Lifts), nameof(BeforeLineUpdate)),
                    finalizer: new HarmonyMethod(typeof(Lifts), nameof(AfterLineUpdate)));
                Plugin.L.LogInfo($"lifts: lift lines near a joined player show, update every frame and keep their chairs moving ({string.Join(", ", found)})");
            }
            catch (Exception e) { Plugin.L.LogWarning($"couldn't set up lift lines for every rider: {e.Message}; {string.Join("; ", distanceLimits)}"); }
        }

        internal static void End()
        {
            lineEnds.Clear();
            shares.Clear();
        }

        // ------------------------------------------------------------ seats

        public static bool BeforeHandOut(string __0, object __1, Vector3 __2)
        {
            if (inside || seatsBroken || __0 == null || __1 == null || !Session.Shared) return true;
            try { return !HandOutPerRider(__0, __1, __2); }
            catch (Exception e)
            {
                seatsBroken = true;
                inside = false;
                Plugin.L.LogWarning($"sharing lift seats failed: {e.Message}; {SeatLimitation} from now on");
                return true;
            }
        }

        // Splits the pool and runs the game's hand-out once per rider. False leaves it to the game (one rider).
        static bool HandOutPerRider(string kind, object pool, Vector3 centre0)
        {
            var r0 = Session.Get(0);
            if (r0 == null || !Refs.Alive(r0.Target)) return false;
            var at0 = r0.Target.position;
            var who = new List<int>();
            var centres = new List<Vector3>();
            for (int k = 0; k < Max; k++)
            {
                var r = Session.Get(k);
                if (r == null || (k > 0 && !Session.Has(k)) || !Refs.Alive(r.Target)) continue;
                who.Add(k);
                centres.Add(k == 0 ? centre0 : centre0 + (r.Target.position - at0));
            }
            int m = who.Count;
            if (m < 2) return false;
            int n = (int)poolCount.GetValue(pool);
            if (n <= 0) return false;

            // Each shadow on a carrier stays with the rider nearest that carrier, nearest first; the rest are spare.
            var owned = new List<(object shadow, float d)>[m];
            for (int i = 0; i < m; i++) owned[i] = new List<(object, float)>();
            var spare = new List<object>();
            for (int i = 0; i < n; i++)
            {
                var shadow = poolItem.GetValue(pool, new object[] { i });
                if (shadow == null) continue;
                var carrier = shadowCarrier.GetValue(shadow) as PooledGrabTarget;
                if (!Refs.Alive(carrier)) { spare.Add(shadow); continue; }
                var p = carrier.transform.position;
                int best = 0; float bestD = float.MaxValue;
                for (int j = 0; j < m; j++) { float d = (centres[j] - p).sqrMagnitude; if (d < bestD) { bestD = d; best = j; } }
                owned[best].Add((shadow, bestD));
            }
            // Equal shares; the riders holding the most get the remainder, so fewer shadows move.
            var quota = new int[m];
            var order = new List<int>();
            for (int i = 0; i < m; i++) { quota[i] = n / m; order.Add(i); }
            order.Sort((a, b) => owned[b].Count != owned[a].Count ? owned[b].Count.CompareTo(owned[a].Count) : a.CompareTo(b));
            for (int i = 0; i < n % m; i++) quota[order[i]]++;

            if (!shares.TryGetValue(kind, out var lists) || lists.Length < Max)
            {
                lists = new object[Max];
                shares[kind] = lists;
            }
            for (int i = 0; i < m; i++)
            {
                int k = who[i];
                lists[k] ??= Activator.CreateInstance(poolType);
                poolClear.Invoke(lists[k], null);
                owned[i].Sort((a, b) => a.d.CompareTo(b.d));
                for (int s = 0; s < owned[i].Count; s++)
                {
                    if (s < quota[i]) poolAdd.Invoke(lists[k], new[] { owned[i][s].shadow });
                    else spare.Add(owned[i][s].shadow);
                }
            }
            for (int i = 0; i < m; i++)
            {
                int k = who[i];
                for (int have = (int)poolCount.GetValue(lists[k]); have < quota[i] && spare.Count > 0; have++)
                {
                    poolAdd.Invoke(lists[k], new[] { spare[spare.Count - 1] });
                    spare.RemoveAt(spare.Count - 1);
                }
            }

            inside = true;
            try
            {
                for (int i = 0; i < m; i++) handOut.Invoke(null, new object[] { kind, lists[who[i]], centres[i] });
            }
            finally { inside = false; }

            string note = $"{kind}|{n}|{m}";
            if (logged.Count < 50 && logged.Add(note))
            {
                var parts = new List<string>();
                for (int i = 0; i < m; i++) parts.Add($"player {who[i] + 1}: {quota[i]}");
                Plugin.L.LogInfo($"lift seats '{kind}': {n} shadows shared between {m} players ({string.Join(", ", parts)})"
                    + (n < m ? "; too few for everyone, so a player with none can't ride that kind of lift" : "") + " (logged once)");
            }
            return true;
        }

        // ------------------------------------------------------------ lift lines

        // Each distance a joined camera is within goes to zero for this update; __state holds the old values (0: left).
        public static void BeforeLineUpdate(LiftLine __instance, out Vector3 __state)
        {
            __state = Vector3.zero;
            if (linesBroken || __instance == null || !Session.Shared) return;
            try
            {
                if (JoinedCameras() == 0) return;
                for (int i = 0; i < distances.Length; i++)
                {
                    if (distances[i] == null) continue;
                    float distance = GetDistance(__instance, i);
                    if (distance <= 0 || !NearJoinedCamera(__instance, i, distance)) continue;
                    SetDistance(__instance, i, 0f);
                    Put(ref __state, i, distance);
                    if (!distanceLogged[i])
                    {
                        distanceLogged[i] = true;
                        Plugin.L.LogInfo($"a joined player is within a lift line's {distances[i].Name} distance ({distance:0} m): "
                            + (i == Hide ? "it shows for them" : i == Slow ? "it updates every frame" : "all its chairs keep moving")
                            + " while they are (logged once)");
                    }
                }
            }
            catch (Exception e)
            {
                linesBroken = true;
                Plugin.L.LogWarning($"lift lines for every rider failed: {e.Message}; {string.Join("; ", distanceLimits)} from now on");
            }
        }

        // Runs even if the update threw, and passes the exception on unchanged. A distance the update set itself stays.
        public static Exception AfterLineUpdate(LiftLine __instance, Vector3 __state, Exception __exception)
        {
            for (int i = 0; i < distances.Length; i++)
            {
                float old = At(__state, i);
                if (old <= 0) continue;
                try { if (GetDistance(__instance, i) == 0f) SetDistance(__instance, i, old); }
                catch (Exception e) { Plugin.L.LogWarning($"couldn't put back a lift line's {distanceNames[i]} distance: " + e.Message); }
            }
            return __exception;
        }

        static float At(Vector3 v, int i) => i == 0 ? v.x : i == 1 ? v.y : v.z;

        static void Put(ref Vector3 v, int i, float value)
        {
            if (i == 0) v.x = value;
            else if (i == 1) v.y = value;
            else v.z = value;
        }

        static unsafe float GetDistance(LiftLine line, int i) =>
            distanceOffsets[i] >= 0 ? *(float*)((byte*)line.Pointer + distanceOffsets[i]) : (float)distances[i].GetValue(line);

        static unsafe void SetDistance(LiftLine line, int i, float value)
        {
            if (distanceOffsets[i] >= 0) *(float*)((byte*)line.Pointer + distanceOffsets[i]) = value;
            else distances[i].SetValue(line, value);
        }

        // The joined players' camera positions this frame; how many.
        static int JoinedCameras()
        {
            int frame = Time.frameCount;
            if (frame == cameraFrame) return cameraCount;
            cameraFrame = frame;
            cameraCount = 0;
            for (int k = 1; k < Max; k++)
            {
                if (!Session.Has(k)) continue;
                var cam = Session.Get(k).Camera;
                if (Refs.Alive(cam)) cameraAt[cameraCount++] = cam.transform.position;
            }
            return cameraCount;
        }

        // Whether a joined camera is within the distance as the game measures it: to the line's bounds for the first two
        // (the game hides or slows the line at or past it), and for the pause distance, which the game measures to
        // each carrier, to the straight line between the stations plus a margin.
        static unsafe bool NearJoinedCamera(LiftLine line, int i, float distance)
        {
            if (i != Pause && boundsOffset >= 0)
            {
                // Bounds: centre, then extents (half sizes), three floats each.
                float* box = (float*)((byte*)line.Pointer + boundsOffset);
                float limit = distance * distance;
                for (int c = 0; c < cameraCount; c++)
                {
                    var p = cameraAt[c];
                    float dx = Math.Max(Math.Abs(p.x - box[0]) - box[3], 0f);
                    float dy = Math.Max(Math.Abs(p.y - box[1]) - box[4], 0f);
                    float dz = Math.Max(Math.Abs(p.z - box[2]) - box[5], 0f);
                    if (dx * dx + dy * dy + dz * dz < limit) return true;
                }
                return false;
            }
            if (!lineEnds.TryGetValue(line.Pointer, out var ends))
            {
                var at = line.transform.position;
                var a = line.baseStation;
                var b = line.topStation;
                ends = (Refs.Alive(a) ? a.transform.position : at, Refs.Alive(b) ? b.transform.position : at);
                lineEnds[line.Pointer] = ends;
            }
            float within = distance + Margin;
            for (int c = 0; c < cameraCount; c++)
                if (DistanceToSegment(cameraAt[c], ends.a, ends.b) <= within) return true;
            return false;
        }

        static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            var ab = b - a;
            float len = ab.sqrMagnitude;
            float t = len < 1e-6f ? 0 : Mathf.Clamp01(Vector3.Dot(p - a, ab) / len);
            return (p - (a + ab * t)).magnitude;
        }
    }
}
