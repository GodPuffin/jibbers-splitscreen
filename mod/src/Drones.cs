// Each player's spawn selector: the drone that flies over the map to pick where to (re)spawn (D-pad up, Alt+Up on the
// keyboard). The game has one: the follow camera spawns a drone under itself (FollowCam+OrbitCam), the rider's
// RagdollSpawner shows a marker per spawn point on one screen-space canvas and remembers the choice in statics.
//
// A joined player's camera and spawner are copies, which already fly their own drone with their own input
// (InputRouter). What they shared with player 1, and what this class gives each player instead:
//  - the drone the camera copy inherited from player 1's camera (inactive, but the copy's drone field pointed at it):
//    removed, so the copy spawns its own;
//  - "the current drone" and the spawner's chosen spawn point (Drone.zkq and RagdollSpawner's statics in build
//    27195833, found by type): per player;
//  - the marker canvas and its marker list: each joined player gets a copy, drawn in their part of the screen;
//  - the marker under the crosshair, which the game looks for at the centre of the screen: at the centre of each
//    player's part instead (InstallHover);
//  - the drone itself runs as its rider once it exists.
using System;
using System.Collections.Generic;
using System.Reflection;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace JibbersSplitscreen
{
    internal static class Drones
    {
        const int Max = RiderStatics.Max;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly GameObject[] canvases = new GameObject[Max];
        static readonly RectTransform[] containers = new RectTransform[Max];
        static readonly HashSet<IntPtr> known = new HashSet<IntPtr>();
        static (Vector2 min, Vector2 max, Vector2 offMin, Vector2 offMax)? container0Before;
        static RectMask2D mask0;
        static bool logged;

        static PropertyInfo currentDrone;
        static List<PropertyInfo> spawnerStatics;

        static void Resolve()
        {
            if (spawnerStatics != null) return;
            foreach (var p in typeof(Drone).GetProperties(Static))
                if (p.PropertyType == typeof(Drone) && Refs.HasNativeField(p) && Refs.IsWritableStatic(p)) currentDrone = p;
            // The spawner's statics: the chosen spawn point (an index into the spawn point list) and what goes with it.
            spawnerStatics = new List<PropertyInfo>();
            foreach (var p in typeof(RagdollSpawner).GetProperties(Static))
                if ((p.PropertyType.IsPrimitive || p.PropertyType == typeof(string)) && Refs.HasNativeField(p) && Refs.IsWritableStatic(p)) spawnerStatics.Add(p);
            Plugin.L.LogInfo($"per-player spawn choice: {string.Join(", ", spawnerStatics.ConvertAll(p => $"{p.Name} ({p.PropertyType.Name})"))}");
            if (currentDrone == null) Plugin.L.LogWarning("can't find the game's current-drone static; players' drones may fight over it");
        }

        internal static bool InSelector(Session.Rider r)
        {
            if (r == null || r.Spawner == null || !Session.Alive(r.Spawner)) return false;
            try { return r.Spawner.yrf; } catch { return false; }
        }

        // Before a joined rider's Start: its own drone and spawn choice slots (it starts with player 1's choice).
        internal static void Prepare(int k, RiderStatics statics)
        {
            Resolve();
            if (currentDrone != null) statics.SetSlot(currentDrone, k, null);
            foreach (var p in spawnerStatics)
            {
                object v = null;
                try { v = p.GetValue(null); } catch { continue; }
                statics.SetSlot(p, k, v, v);
            }
        }

        // A camera copied from player 1's: drop the drone it inherited, so it spawns its own.
        internal static void ClearCopied(FollowCam cam)
        {
            if (cam == null) return;
            int n = 0;
            foreach (var c in cam.GetComponentsInChildren(Il2CppType.Of<Drone>(), true))
            {
                var go = c.Cast<Component>().gameObject;
                go.SetActive(false);
                UnityEngine.Object.Destroy(go);
                n++;
            }
            try { cam.znv = null; } catch (Exception e) { Plugin.L.LogWarning("couldn't clear the copied camera's drone: " + e.Message); }
            if (n > 0) Plugin.L.LogInfo($"removed {n} drone(s) the camera copy inherited from player 1's camera");
        }

        // After the joined rider's camera exists: its own marker canvas.
        internal static void Join(int k, Session.Rider r0, Session.Rider r, RiderStatics statics)
        {
            Leave(k);
            var s0 = r0.Spawner;
            var sk = r.Spawner;
            if (s0 == null || sk == null) return;
            Canvas canvas0 = null;
            Transform container0 = null;
            try { canvas0 = s0.spawnPointCanvas; container0 = s0.yrc; } catch { }
            if (canvas0 == null || container0 == null || !Session.Alive(canvas0))
            {
                Plugin.L.LogWarning($"player 1's spawner has no marker canvas; player {k + 1}'s drone shows no spawn markers");
                return;
            }
            Remember0(container0);
            HideUnlisted(container0, s0.yrd, $"player {k + 1}'s");
            string containerPath = Refs.PathFrom(canvas0.transform, container0);
            var copy = UnityEngine.Object.Instantiate(canvas0.gameObject, canvas0.transform.parent);
            copy.name = canvas0.gameObject.name + $"(P{k + 1})";
            canvases[k] = copy;
            statics.AddExtra(k, copy.transform);
            var canvasK = copy.GetComponent(Il2CppType.Of<Canvas>()).Cast<Canvas>();
            canvasK.enabled = false;
            var containerK = containerPath == "" ? copy.transform : copy.transform.Find(containerPath);
            if (containerK == null) { Plugin.L.LogWarning($"player {k + 1}'s marker canvas has no '{containerPath}'"); return; }
            containers[k] = containerK.TryCast<RectTransform>();
            Clip(containers[k]);

            // The markers, matched to player 1's by their place under the container.
            var markers = new Il2CppSystem.Collections.Generic.Dictionary<Jibbers.MapTools.SpawnPointData, SpawnPointMenu>();
            int matched = 0, total = 0;
            var markers0 = s0.yrd;
            if (markers0 != null)
                foreach (var kv in markers0)
                {
                    total++;
                    var m0 = kv.Value;
                    if (m0 == null || !Session.Alive(m0)) continue;
                    // By sibling index, not name: every marker is called SpawnPoint(Clone).
                    var mk = Twin(container0, containerK, m0.transform);
                    var menu = mk?.GetComponent(Il2CppType.Of<SpawnPointMenu>())?.Cast<SpawnPointMenu>();
                    if (menu == null) continue;
                    markers[kv.Key] = menu;
                    matched++;
                }
            // Markers player 1's spawner doesn't list (none expected) would sit on the copy unmoved.
            foreach (var c in containerK.GetComponentsInChildren(Il2CppType.Of<SpawnPointMenu>(), true))
            {
                var m = c.Cast<SpawnPointMenu>();
                bool listed = false;
                foreach (var kv in markers) if (kv.Value.Pointer == m.Pointer) { listed = true; break; }
                if (!listed) m.gameObject.SetActive(false);
            }
            try
            {
                sk.spawnPointCanvas = canvasK;
                sk.yrc = containerK;
                sk.yrd = markers;
            }
            catch (Exception e) { Plugin.L.LogWarning($"couldn't give player {k + 1} their own spawn markers: " + e.Message); return; }
            Plugin.L.LogInfo($"player {k + 1} has their own spawn marker canvas ({matched} of {total} markers)");
        }

        // The object under `to` at the same place (by sibling index at each level) as `t` under `from`.
        static Transform Twin(Transform from, Transform to, Transform t)
        {
            var indices = new List<int>();
            for (var x = t; x != null && x.Pointer != from.Pointer; x = x.parent) indices.Add(x.GetSiblingIndex());
            var y = to;
            for (int i = indices.Count - 1; i >= 0 && y != null; i--) y = indices[i] < y.childCount ? y.GetChild(indices[i]) : null;
            return y;
        }

        // Each frame: drones run as their rider, and each player's markers are drawn in their part of the screen.
        internal static void Frame()
        {
            var (rects, _) = Session.Screens();
            for (int k = 0; k < Max; k++)
            {
                var r = Session.Get(k);
                if (r == null || (k > 0 && !r.Joined)) continue;
                if (k > 0 && Session.Alive(r.CamObject))
                    foreach (var c in r.CamObject.GetComponentsInChildren(Il2CppType.Of<Drone>(), true))
                        if (known.Add(c.Pointer))
                        {
                            InputRouter.AddPart(c.Cast<Component>(), k);
                            Plugin.L.LogInfo($"player {k + 1}'s drone runs as player {k + 1}");
                        }
                var container = k == 0 ? Container0() : containers[k];
                if (container != null && Session.Alive(container)) Fit(container, rects[k]);
                Canvas canvas = null;
                if (k == 0) { try { canvas = r.Spawner != null && Session.Alive(r.Spawner) ? r.Spawner.spawnPointCanvas : null; } catch { } }
                else if (canvases[k] != null && Session.Alive(canvases[k])) canvas = canvases[k].GetComponent(Il2CppType.Of<Canvas>())?.Cast<Canvas>();
                if (canvas != null && Session.Alive(canvas)) CenterCrosshair(canvas, rects[k], k == 0);
                if (k > 0 && canvases[k] != null && Session.Alive(canvases[k]) && r.Spawner != null && Session.Alive(r.Spawner))
                {
                    // The spawner looks its canvas up again in some cases (a map's spawn points reloaded); keep its own.
                    var mine = canvas;
                    if (mine != null && (r.Spawner.spawnPointCanvas == null || r.Spawner.spawnPointCanvas.Pointer != mine.Pointer)) r.Spawner.spawnPointCanvas = mine;
                }
                if (!logged && InSelector(r)) LogMarkers(k, r);
                bool sel = InSelector(r);
                if (sel && !inSelector[k])
                {
                    controlsOwner = k;
                    if (k == 0 && container != null) { try { HideUnlisted(container, r.Spawner.yrd, "other players'"); } catch { } }
                }
                inSelector[k] = sel;
            }
            if (controlsOwner >= 0) PlaceControls(rects[controlsOwner]);
        }

        static readonly bool[] inSelector = new bool[Max];

        // The selector's controls panel (one, on the game's HUD canvas, at the edge of the screen; the spawners' yrk
        // glyph helper sits on it) goes in the part of the screen of whoever last opened their drone.
        static int controlsOwner = -1;
        static RectTransform controls;
        static (Vector2 min, Vector2 max)? controlsBefore;

        static void PlaceControls(Rect rect)
        {
            if (rect.width <= 0) return;
            if (controls == null || !Session.Alive(controls))
            {
                controls = null;
                var r = Session.Get(controlsOwner);
                try { var helper = r?.Spawner != null && Session.Alive(r.Spawner) ? r.Spawner.yrk : null; controls = helper?.transform.TryCast<RectTransform>(); } catch { }
                if (controls == null) return;
                controlsBefore = (controls.anchorMin, controls.anchorMax);
            }
            var b = controlsBefore.Value;
            var min = rect.min + Vector2.Scale(b.min, rect.size);
            var max = rect.min + Vector2.Scale(b.max, rect.size);
            if (controls.anchorMin != min) controls.anchorMin = min;
            if (controls.anchorMax != max) controls.anchorMax = max;
        }

        // A joined rider's spawner makes markers of its own on player 1's canvas when it wakes up (it finds the canvas
        // by name), then gets its own canvas's instead (Join); nothing moves the ones it made, so they'd sit on player
        // 1's screen in the spawn selector. Hidden: whatever player 1's spawner doesn't list.
        static void HideUnlisted(Transform container, Il2CppSystem.Collections.Generic.Dictionary<Jibbers.MapTools.SpawnPointData, SpawnPointMenu> listed, string whose)
        {
            if (container == null || listed == null) return;
            var mine = new HashSet<IntPtr>();
            foreach (var kv in listed) if (kv.Value != null) mine.Add(kv.Value.Pointer);
            int n = 0;
            foreach (var c in container.GetComponentsInChildren(Il2CppType.Of<SpawnPointMenu>(), true))
            {
                var m = c.Cast<SpawnPointMenu>();
                if (mine.Contains(m.Pointer) || !m.gameObject.activeSelf) continue;
                m.gameObject.SetActive(false);
                n++;
            }
            if (n > 0) Plugin.L.LogInfo($"hid {n} of {whose} spawn markers left on player 1's canvas");
        }

        static RectTransform Container0()
        {
            var r0 = Session.Get(0);
            if (r0?.Spawner == null || !Session.Alive(r0.Spawner)) return null;
            Transform c = null;
            try { c = r0.Spawner.yrc; } catch { }
            if (c == null) return null;
            Remember0(c);
            if (mask0 == null) mask0 = Clip(c.TryCast<RectTransform>());
            return c.TryCast<RectTransform>();
        }

        static void Remember0(Transform c)
        {
            if (container0Before != null) return;
            var rt = c.TryCast<RectTransform>();
            if (rt == null) return;
            container0Before = (rt.anchorMin, rt.anchorMax, rt.offsetMin, rt.offsetMax);
            Plugin.L.LogInfo($"spawn marker container: anchors {rt.anchorMin}-{rt.anchorMax}, offsets {rt.offsetMin}/{rt.offsetMax}, pivot {rt.pivot}");
        }

        // The markers are placed relative to their container, which covers the whole screen; it covers the player's
        // part of the screen instead, and clips the markers to it.
        static void Fit(RectTransform c, Rect rect)
        {
            if (rect.width <= 0) return;
            if (c.anchorMin != rect.min) c.anchorMin = rect.min;
            if (c.anchorMax != rect.max) c.anchorMax = rect.max;
            if (c.offsetMin != Vector2.zero) c.offsetMin = Vector2.zero;
            if (c.offsetMax != Vector2.zero) c.offsetMax = Vector2.zero;
        }

        // The drone's crosshair (a sibling of the markers on the same canvas) marks the screen's centre, where the
        // spawn point a drone would pick is (InstallHover). A player's view is centred on their part of the screen, so
        // their crosshair goes there.
        static void CenterCrosshair(Canvas canvas, Rect rect, bool playerOne)
        {
            if (rect.width <= 0) return;
            var t = canvas.transform.Find("Crosshair");
            var rt = t != null ? t.TryCast<RectTransform>() : null;
            if (rt == null) return;
            if (playerOne && crosshair0Before == null) { crosshair0Before = (rt.anchorMin, rt.anchorMax); crosshair0 = rt; }
            var c = rect.center;
            if (rt.anchorMin != c) rt.anchorMin = c;
            if (rt.anchorMax != c) rt.anchorMax = c;
        }

        static (Vector2 min, Vector2 max)? crosshair0Before;
        static RectTransform crosshair0;

        // The spawn point a drone would pick (RagdollSpawner.ftn in build 27195833, which LateUpdate calls; the
        // marker it returns is the one Select Spawn takes) is the marker nearest the centre of the screen, where the
        // crosshair is in a single-player game. Each player's markers are drawn around the centre of their own part
        // of the screen, so while that check runs their container is moved to put that centre on the screen's.
        internal static void InstallHover()
        {
            var found = new List<MethodInfo>();
            foreach (var m in typeof(RagdollSpawner).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                if (!m.IsSpecialName && m.GetParameters().Length == 0 && m.ReturnType == typeof(Jibbers.MapTools.SpawnPointData)) found.Add(m);
            var target = found.Count == 1 ? found[0] : found.Find(m => m.Name == "ftn");
            if (target == null)
            {
                Plugin.L.LogWarning($"can't tell which RagdollSpawner method picks the spawn under the crosshair ({found.Count} candidates); only a player whose view is at the centre of the screen can select a spawn point with their drone");
                return;
            }
            if (!InputRouter.ClaimCode(target)) { Plugin.L.LogWarning($"not patching RagdollSpawner.{target.Name}: its code is shared with a method already patched"); return; }
            try
            {
                Plugin.Patcher.Patch(target, prefix: new HarmonyLib.HarmonyMethod(typeof(Drones), nameof(BeforeHover)),
                    postfix: new HarmonyLib.HarmonyMethod(typeof(Drones), nameof(AfterHover)));
                Plugin.L.LogInfo($"spawn selection: RagdollSpawner.{target.Name} looks around each player's own crosshair");
            }
            catch (Exception e) { Plugin.L.LogWarning($"couldn't patch RagdollSpawner.{target.Name}: {e.Message}"); }
        }

        public static void BeforeHover(RagdollSpawner __instance, out bool __state)
        {
            __state = false;
            if (!Session.IsActive) return;
            try
            {
                var c = MarkerContainer(__instance)?.TryCast<RectTransform>();
                if (c == null) return;
                var centre = (Vector3)c.TransformPoint(c.rect.center);
                var shift = new Vector3(Screen.width / 2f - centre.x, Screen.height / 2f - centre.y, 0);
                if (shift.sqrMagnitude < 0.25f) return;
                hoverKeep = c.position;
                c.position = hoverKeep + shift;
                __state = true;
            }
            catch (Exception e) { if (!hoverWarned) { hoverWarned = true; Plugin.L.LogWarning("spawn hover: " + e.Message); } }
        }

        public static void AfterHover(RagdollSpawner __instance, bool __state)
        {
            if (!__state) return;
            try { var c = MarkerContainer(__instance); if (c != null) c.position = hoverKeep; }
            catch (Exception e) { if (!hoverWarned) { hoverWarned = true; Plugin.L.LogWarning("spawn hover: " + e.Message); } }
        }

        // The spawner's marker container (yrc in build 27195833). In its own method, so a game update that renames it
        // throws in the hover patches' try, and the game's own spawn selection still runs (tools\Names.cs).
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static Transform MarkerContainer(RagdollSpawner spawner) => spawner.yrc;

        static Vector3 hoverKeep;
        static bool hoverWarned;

        static RectMask2D Clip(RectTransform c)
        {
            if (c == null) return null;
            var existing = c.GetComponent(Il2CppType.Of<RectMask2D>());
            if (existing != null) return null;
            try { return c.gameObject.AddComponent(Il2CppType.Of<RectMask2D>()).Cast<RectMask2D>(); }
            catch (Exception e) { Plugin.L.LogWarning("couldn't clip the spawn markers: " + e.Message); return null; }
        }

        // Once, the first time a player is in the selector: where the game put a visible marker, for checking.
        static void LogMarkers(int k, Session.Rider r)
        {
            try
            {
                var d = r.Spawner.yrd;
                if (d == null) return;
                foreach (var kv in d)
                {
                    var m = kv.Value;
                    if (m == null || !m.gameObject.activeInHierarchy) continue;
                    var rt = m.transform.Cast<RectTransform>();
                    Plugin.L.LogInfo($"player {k + 1} is in the spawn selector; a marker: anchors {rt.anchorMin}-{rt.anchorMax}, anchored {rt.anchoredPosition}, position {rt.position}; camera rect {r.Camera?.rect}");
                    logged = true;
                    return;
                }
            }
            catch (Exception e) { Plugin.L.LogDebug("marker log: " + e.Message); logged = true; }
        }

        internal static void Leave(int k)
        {
            if (k < 1) return;
            inSelector[k] = false;
            if (controlsOwner == k) controlsOwner = 0;
            if (canvases[k] != null && Session.Alive(canvases[k])) UnityEngine.Object.Destroy(canvases[k]);
            canvases[k] = null;
            containers[k] = null;
        }

        internal static void End()
        {
            for (int k = 1; k < Max; k++) Leave(k);
            var r0 = Session.Get(0);
            try
            {
                Transform c = r0?.Spawner != null && Session.Alive(r0.Spawner) ? r0.Spawner.yrc : null;
                var rt = c?.TryCast<RectTransform>();
                if (rt != null && container0Before != null)
                {
                    var b = container0Before.Value;
                    rt.anchorMin = b.min; rt.anchorMax = b.max; rt.offsetMin = b.offMin; rt.offsetMax = b.offMax;
                }
            }
            catch (Exception e) { Plugin.L.LogWarning("couldn't put player 1's spawn markers back: " + e.Message); }
            if (mask0 != null && Session.Alive(mask0)) UnityEngine.Object.Destroy(mask0);
            mask0 = null;
            container0Before = null;
            if (crosshair0 != null && crosshair0Before != null && Session.Alive(crosshair0))
            {
                crosshair0.anchorMin = crosshair0Before.Value.min;
                crosshair0.anchorMax = crosshair0Before.Value.max;
            }
            crosshair0 = null; crosshair0Before = null;
            if (controls != null && controlsBefore != null && Session.Alive(controls))
            {
                controls.anchorMin = controlsBefore.Value.min;
                controls.anchorMax = controlsBefore.Value.max;
            }
            controls = null; controlsBefore = null; controlsOwner = -1;
            Array.Clear(inSelector, 0, inSelector.Length);
            known.Clear();
            logged = false;
        }
    }
}
