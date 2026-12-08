// The game's ski friction is one scene object, CustomContactFriction (Systems/Custom Physics). Its physics-step handler
// (hbd in build 27195833) goes over every MuJoCo contact once per step, but it was written for one rider: it keeps "the
// player" (the rider that spawned last, zzh) and does several things through that rider only, for every rider's
// contacts and skis (found by disassembling the step; see docs/NOTES.md):
//   - a ski hitting a rail or jib: the approach speed is measured with the player's velocity, and the knockout
//     (RagdollController.fer, which calls Knockout and drops the skis) goes to the player, whoever's ski it was;
//   - skis breaking under force: checked for every rider's skis, but only while the player is going fast;
//   - powder: sinking and drag use the player's state and act on the player's body;
//   - the step's grabs on contact, sounds and rumble go through the player's singletons and gamepad.
//
// While riders share a splitscreen game the step runs once per rider instead ("passes"). Each pass sees only the
// contacts with that rider in them (contacts without a rider go with player 1), that rider as the player, only that
// rider's skis, that rider's own copy of the values the step carries from one step to the next, and that rider's input
// and singletons (InputRouter.RunAs). Player 1 goes last, so what the step leaves for the rest of the frame is player
// 1's, as in singleplayer. Between steps the player stays player 1.
//
// A pass is limited to its contacts by pointing mjData's contact array at a copy of just those contacts (and its count
// at theirs) while the game's step runs, then copying them back and putting the array back. The step reaches contacts
// only through that array; MuJoCo itself runs after the callback, with the real array.
//
// What else a pass keeps per rider:
//   - the requested forces: the step first undoes the forces requested for the previous step, then applies and clears
//     the new requests; only the first pass does that, later passes get empty undo queues;
//   - the "a ski is in deep snow" flag the pre-batch handler sets (baaw), which turns the step's powder on, and the
//     step's snow samples per ski (zzt);
//   - the contact state of the ski parts and ragdoll parts the riders balance on: the step clears it for every part it
//     knows (every rider's) before setting it for the parts its contacts touch, so after each pass the other riders'
//     parts get their values back (plain value fields, from IL2CPP's metadata). Without this the rider whose pass ran
//     first fell over. A contact between two riders goes to one pass, so it sets only that rider's parts.
//
// The snow under a rider comes from TerrainPainter, which keeps a CPU copy of the snow per terrain tile and refreshes
// only the tiles around one point. The friction object's pre-batch handler (hbb, before each batch of physics steps)
// refreshes them around the player, with a radius that grows with the player's speed, and paints the tracks of the
// skis in its list. A rider whose tiles weren't refreshed gets stale snow: a joined rider fell over as soon as it
// respawned. So the pre-batch handler also runs once per rider, as that rider, with only that rider's skis.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Mujoco;
using SkiList = Il2CppSystem.Collections.Generic.List<SegmentSki>;
using IntQueue = Il2CppSystem.Collections.Generic.Queue<int>;

namespace JibbersSplitscreen
{
    internal static unsafe class SharedFriction
    {
        const int Max = RiderStatics.Max;
        // Values of the step's that the rest of the game reads or sets between steps (its on/off and set-up flags, a
        // flag the step sets for its debug text, and the time the pre-batch handler reads once a batch): these stay
        // shared. Names from build 27195833.
        static readonly string[] SharedValueNames = { "baau", "baav", "baax", "baay" };
        // The pre-batch handler's "a ski of the player's is in deep snow" flag (baaw), which turns the step's powder on:
        // set per rider by that rider's pre-batch pass and given to that rider's step passes.
        const string PowderFlagName = "baaw";
        static int powderFlagOffset = -1;
        static readonly byte[] powderFlag = new byte[Max];
        static readonly bool[] hasPowderFlag = new bool[Max];
        // The step's snow samples per ski (zzt, PowderThickness[], by the ski's index in the ski list, kept from step
        // to step): each rider has its own array; player 1's is the game's.
        static PropertyInfo powderField;
        static readonly object[] powderOf = new object[Max];
        // Before going over its contacts the step clears the contact state of every ski part and ragdoll part it knows
        // (zzj, zzi: every rider's), then sets it for the parts its contacts touch, and the riders' controllers balance
        // on it. A pass sees one rider's contacts, so it would leave the other riders' parts cleared: the rider whose
        // pass ran first fell over. The other riders' parts get their values back after each pass.
        static PropertyInfo skiPartsField, ragdollPartsField;
        static IntPtr skiPartsFrom, ragdollPartsFrom;
        static int skiPartsVersion = -1, ragdollPartsVersion = -1, partsMaps = -1;
        // The parts, their owners (as for contacts: none goes with player 1) and their value fields; the wrappers are
        // kept so the objects stay alive while listed.
        static readonly List<Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase> partObjects = new List<Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase>();
        static readonly List<IntPtr> partPtr = new List<IntPtr>();
        static readonly List<int> partOwner = new List<int>();
        static readonly List<(int offset, int size)[]> partRanges = new List<(int, int)[]>();
        static byte[] partSaved = Array.Empty<byte>();
        static readonly Dictionary<IntPtr, (int offset, int size)[]> rangesOfClass = new Dictionary<IntPtr, (int, int)[]>();
        static int partsSaved; // bytes of the parts saved for this pass

        static MethodInfo step, batch;
        static Action<CustomContactFriction, MjStepArgs> callStep;
        static Action<CustomContactFriction> callBatch;
        static PropertyInfo playerField, skisField;
        // The step's two queues of geoms whose requested forces it undoes at its start (zzb and zzc), and empty
        // stand-ins for every pass after the first.
        static PropertyInfo[] undoQueues = Array.Empty<PropertyInfo>();
        static IntQueue[] spareQueues = Array.Empty<IntQueue>();
        static bool installed, broken, inPasses;
        static int stride;
        static CustomContactFriction lastInstance;

        // Who owns what, per scene build and set of riders.
        static IntPtr mapData;
        static int mapBuilds = -1;
        static double mapMs;
        static readonly IntPtr[] mapRiders = new IntPtr[Max];
        static int[] geomOwner = Array.Empty<int>();
        static int[] bodyOwner = Array.Empty<int>();
        static readonly bool[] pass = new bool[Max];
        static readonly RagdollController[] ragdolls = new RagdollController[Max];
        static readonly SkiList[] skis = new SkiList[Max];
        static readonly int[] skiCounts = new int[Max];
        static IntPtr skisFrom;
        static int skisVersion = -1; // the version of the game's list when it was split
        static PropertyInfo skiOwnerField, skiBodyField;
        static int maps, mainThread;

        // Each rider's copy of the values the step carries over (byte ranges of the CustomContactFriction object).
        static (int offset, int size)[] ranges = Array.Empty<(int, int)>();
        static int valueBytes;
        static readonly byte[][] values = new byte[Max][];
        static readonly bool[] hasValues = new bool[Max];
        static byte[] lastLive;

        // The contacts of one pass.
        static IntPtr buffer;
        static int capacity;
        static int[] slot = new int[512];

        // Statistics, logged once per set of riders.
        static int steps, errors, batches;
        static long ticks, batchTicks;
        static readonly long[] contactsOf = new long[Max];
        static bool firstLogged, offThreadLogged;

        internal static bool Active => installed && !broken;

        internal static void Install()
        {
            try
            {
                const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
                var found = new List<MethodInfo>();
                foreach (var m in typeof(CustomContactFriction).GetMethods(F))
                {
                    var ps = m.GetParameters();
                    if (m.ReturnType == typeof(void) && ps.Length == 1 && ps[0].ParameterType == typeof(MjStepArgs)) found.Add(m);
                }
                step = found.Count == 1 ? found[0] : found.Find(m => m.Name == "hbd");
                if (step == null) { Plugin.L.LogWarning($"can't tell which CustomContactFriction method is its physics step ({found.Count} candidates); {Limitation}"); return; }
                var queues = new List<PropertyInfo>();
                var skiParts = new List<PropertyInfo>();
                var ragdollParts = new List<PropertyInfo>();
                foreach (var p in typeof(CustomContactFriction).GetProperties(F))
                {
                    if (!Refs.HasNativeField(p)) continue;
                    if (p.PropertyType == typeof(IntQueue)) queues.Add(p);
                    else if (p.PropertyType == typeof(RagdollController))
                    {
                        if (playerField != null) { Plugin.L.LogWarning($"CustomContactFriction has more than one rider field; {Limitation}"); return; }
                        playerField = p;
                    }
                    else if (p.PropertyType == typeof(SkiList))
                    {
                        if (skisField != null) { Plugin.L.LogWarning($"CustomContactFriction has more than one ski list; {Limitation}"); return; }
                        skisField = p;
                    }
                    else if (p.PropertyType.IsGenericType && p.PropertyType.Name.StartsWith("Il2CppStructArray")
                        && p.PropertyType.GetGenericArguments()[0].Name == "PowderThickness")
                        powderField = powderField == null ? p : null;
                    else if (p.PropertyType == typeof(Il2CppSystem.Collections.Generic.Dictionary<int, SkiPart>))
                        skiParts.Add(p);
                    else if (p.PropertyType == typeof(Il2CppSystem.Collections.Generic.Dictionary<int, RagdollPart>))
                        ragdollParts.Add(p);
                }
                if (skiParts.Count != 1 || ragdollParts.Count != 1)
                {
                    Plugin.L.LogWarning($"can't find CustomContactFriction's ski parts and ragdoll parts ({skiParts.Count}, {ragdollParts.Count}); {Limitation}");
                    return;
                }
                skiPartsField = skiParts[0];
                ragdollPartsField = ragdollParts[0];
                if (powderField == null) Plugin.L.LogWarning("can't find CustomContactFriction's snow samples per ski; riders share them (more snow lookups)");
                if (playerField == null || skisField == null) { Plugin.L.LogWarning($"can't find CustomContactFriction's rider or ski list; {Limitation}"); return; }
                // Each call of the step first undoes the forces the riders requested for the previous step (geoms in
                // these queues), then applies the new requests and queues their geoms. A second call in the same step
                // would undo the first call's, and every rider would lose its balance forces.
                if (queues.Count != 2) { Plugin.L.LogWarning($"CustomContactFriction has {queues.Count} queues of geoms, not the 2 expected; {Limitation}"); return; }
                undoQueues = queues.ToArray();
                // A ski's owner and its MuJoCo body, if each is one field (else whose hierarchy it's in, and no body).
                int owners = 0, bodies = 0;
                foreach (var p in typeof(SegmentSki).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (!Refs.HasNativeField(p)) continue;
                    if (p.PropertyType == typeof(BaseRagdollController)) { skiOwnerField = p; owners++; }
                    else if (p.PropertyType == typeof(MjBody)) { skiBodyField = p; bodies++; }
                }
                if (owners != 1) skiOwnerField = null;
                if (bodies != 1) skiBodyField = null;
                mainThread = Environment.CurrentManagedThreadId;
                stride = (sizeof(MujocoLib.mjContact_) + 7) & ~7;
                if (Refs.HasUnpatchableParameter(step, out var why)) { Plugin.L.LogWarning($"can't patch CustomContactFriction.{step.Name} ({why}); {Limitation}"); return; }
                if (!InputRouter.ClaimCode(step)) { Plugin.L.LogWarning($"CustomContactFriction.{step.Name} shares code with a method already patched; {Limitation}"); return; }
                callStep = (Action<CustomContactFriction, MjStepArgs>)Delegate.CreateDelegate(typeof(Action<CustomContactFriction, MjStepArgs>), step);
                FindValues();
                Plugin.Patcher.Patch(step, prefix: new HarmonyMethod(typeof(SharedFriction), nameof(BeforeStep)));
                installed = true;
                InstallBatch(F);
                Plugin.L.LogInfo($"ski friction: CustomContactFriction.{step.Name} runs once per rider in splitscreen (player {playerField.Name}, skis {skisField.Name}, "
                    + $"ski owner {skiOwnerField?.Name ?? "none"}, ski body {skiBodyField?.Name ?? "none"}, contacts of {stride} bytes, {ranges.Length} carried values in {valueBytes} bytes, "
                    + $"powder flag {(powderFlagOffset >= 0 ? $"at 0x{powderFlagOffset:X}" : "shared")}, snow samples {powderField?.Name ?? "shared"})");
            }
            catch (Exception e) { Plugin.L.LogWarning($"couldn't set up the per-rider ski friction: {e.Message}; {Limitation}"); }
        }

        const string Limitation = "in splitscreen, rail knockouts, ski breaking and powder go through one rider";

        // The pre-batch handler: by name (hbb in build 27195833), checked to be an instance method with no parameters.
        // Of the friction object's methods only it and the step read the player.
        static void InstallBatch(BindingFlags f)
        {
            const string why = "joined riders may ride on stale snow and leave no tracks";
            try
            {
                batch = typeof(CustomContactFriction).GetMethod("hbb", f, null, Type.EmptyTypes, null);
                if (batch == null || batch.ReturnType != typeof(void)) { batch = null; Plugin.L.LogWarning($"can't find CustomContactFriction's pre-batch handler (hbb); {why}"); return; }
                if (!InputRouter.ClaimCode(batch)) { batch = null; Plugin.L.LogWarning($"CustomContactFriction.hbb shares code with a method already patched; {why}"); return; }
                callBatch = (Action<CustomContactFriction>)Delegate.CreateDelegate(typeof(Action<CustomContactFriction>), batch);
                Plugin.Patcher.Patch(batch, prefix: new HarmonyMethod(typeof(SharedFriction), nameof(BeforeBatch)));
                Plugin.L.LogInfo("ski friction: its pre-batch handler (snow around the player, ski tracks) runs once per rider in splitscreen");
            }
            catch (Exception e) { batch = null; callBatch = null; Plugin.L.LogWarning($"couldn't set up the per-rider snow refresh: {e.Message}; {why}"); }
        }

        // The step's own value fields, except the shared ones, from IL2CPP's metadata: the private ones and the public
        // values it works out for the player (the turn value is smoothed from step to step). Public settings stay shared.
        static readonly string[] PerRiderPublic = { "playerSpeedVal", "playerTurnVal" };

        static void FindValues()
        {
            var klass = Il2CppClassPointerStore<CustomContactFriction>.NativeClassPtr;
            var fields = new List<(int offset, bool value, bool isPublic, string name)>();
            IntPtr iter = IntPtr.Zero, f;
            while ((f = IL2CPP.il2cpp_class_get_fields(klass, ref iter)) != IntPtr.Zero)
            {
                int flags = IL2CPP.il2cpp_field_get_flags(f);
                if ((flags & 0x10) != 0) continue; // static
                var type = IL2CPP.il2cpp_field_get_type(f);
                bool value = IL2CPP.il2cpp_class_is_valuetype(IL2CPP.il2cpp_class_from_type(type));
                fields.Add(((int)IL2CPP.il2cpp_field_get_offset(f), value, (flags & 7) == 6, Marshal.PtrToStringAnsi(IL2CPP.il2cpp_field_get_name(f))));
            }
            fields.Sort((a, b) => a.offset.CompareTo(b.offset));
            int size = (int)IL2CPP.il2cpp_class_instance_size(klass);
            var shared = new HashSet<string>(SharedValueNames);
            int sharedFound = 0;
            var list = new List<(int, int)>();
            for (int i = 0; i < fields.Count; i++)
            {
                var x = fields[i];
                int end = i + 1 < fields.Count ? fields[i + 1].offset : size;
                if (shared.Contains(x.name)) { sharedFound++; continue; }
                if (x.name == PowderFlagName) { if (x.value && end - x.offset >= 1) powderFlagOffset = x.offset; continue; }
                if (!x.value || end <= x.offset || x.isPublic && Array.IndexOf(PerRiderPublic, x.name) < 0) continue;
                list.Add((x.offset, end - x.offset));
            }
            if (sharedFound != SharedValueNames.Length || powderFlagOffset < 0)
            {
                powderFlagOffset = -1;
                Plugin.L.LogWarning("don't know which of CustomContactFriction's values the rest of the game uses on this build; riders share the step's running values and powder");
                return;
            }
            ranges = list.ToArray();
            valueBytes = 0;
            foreach (var (_, s) in ranges) valueBytes += s;
        }

        // ------------------------------------------------------------ between steps

        // Before each MjScene.FixedUpdate: the game makes whoever spawned last the player; keep it player 1, so what
        // runs outside the step (the pre-batch handler) follows player 1 as in singleplayer.
        internal static void KeepPlayerOne()
        {
            if (!Active || !Session.Shared || lastInstance == null) return;
            var r0 = Session.Get(0)?.Ragdoll;
            if (r0 == null) return;
            try
            {
                if (!Session.Alive(lastInstance)) { lastInstance = null; return; }
                var now = playerField.GetValue(lastInstance) as RagdollController;
                if (now == null || now.Pointer != r0.Pointer) playerField.SetValue(lastInstance, r0);
            }
            catch (Exception e) { Fail("keeping player 1 as the friction step's player", e); }
        }

        internal static void Reset()
        {
            mapData = IntPtr.Zero; mapBuilds = -1;
            for (int k = 0; k < Max; k++)
            {
                mapRiders[k] = IntPtr.Zero; pass[k] = false; ragdolls[k] = null; hasValues[k] = false; hasPowderFlag[k] = false;
                powderOf[k] = null;
            }
            geomOwner = Array.Empty<int>();
            skisVersion = -1;
            partObjects.Clear(); partPtr.Clear(); partOwner.Clear(); partRanges.Clear();
            skiPartsFrom = ragdollPartsFrom = IntPtr.Zero; partsMaps = -1; partsSaved = 0;
            lastLive = null;
            lastInstance = null;
        }

        // ------------------------------------------------------------ the step

        public static bool BeforeStep(CustomContactFriction __instance, MjStepArgs __0)
        {
            if (inPasses || broken || !Session.Shared || __instance == null || __0 == null) return true;
            if (Environment.CurrentManagedThreadId != mainThread)
            {
                // Everything here touches Unity objects; the game steps physics on the main thread.
                if (!offThreadLogged) { offThreadLogged = true; Plugin.L.LogWarning($"the friction step ran off the main thread; {Limitation}"); }
                return true;
            }
            MujocoLib.mjData_* d;
            try
            {
                d = __0.data;
                if (d == null || !Prepare(__instance, d)) return true;
            }
            catch (Exception e) { Fail("preparing the per-rider friction step", e); return true; }
            try { Passes(__instance, __0, d); }
            catch (Exception e) { Fail("the per-rider friction step", e); }
            return false;
        }

        public static bool BeforeBatch(CustomContactFriction __instance)
        {
            if (inPasses || broken || !Session.Shared || __instance == null || callBatch == null) return true;
            if (Environment.CurrentManagedThreadId != mainThread) return true;
            try { if (!Prepare(__instance, null)) return true; }
            catch (Exception e) { Fail("preparing the per-rider snow refresh", e); return true; }
            try { Batches(__instance); }
            catch (Exception e) { Fail("the per-rider snow refresh", e); }
            return false;
        }

        // Players 2-4, then player 1, so player 1's surroundings are the last refreshed, as in singleplayer.
        static void Batches(CustomContactFriction ccf)
        {
            long start = Stopwatch.GetTimestamp();
            var all = skisField.GetValue(ccf) as SkiList;
            inPasses = true;
            try
            {
                for (int n = 1; n <= Max; n++)
                {
                    int k = n % Max;
                    if (!pass[k]) continue;
                    playerField.SetValue(ccf, ragdolls[k]);
                    skisField.SetValue(ccf, skis[k]);
                    Run(k, "pre-batch handler", () => callBatch(ccf));
                    if (powderFlagOffset >= 0) { powderFlag[k] = ((byte*)ccf.Pointer)[powderFlagOffset]; hasPowderFlag[k] = true; }
                }
            }
            finally
            {
                RestoreSkis(ccf, all);
                var now = playerField.GetValue(ccf) as RagdollController;
                if (ragdolls[0] != null && (now == null || now.Pointer == ragdolls[0].Pointer)) playerField.SetValue(ccf, ragdolls[0]);
                inPasses = false;
            }
            batchTicks += Stopwatch.GetTimestamp() - start;
            batches++;
        }

        static bool Prepare(CustomContactFriction ccf, MujocoLib.mjData_* d)
        {
            lastInstance = ccf;
            var scene = MjScene.Instance;
            if (scene == null) return false;
            var m = scene.Model;
            if (d == null) d = scene.Data; // the pre-batch handler has no step arguments
            if (m == null || d == null || (IntPtr)scene.Data != (IntPtr)d) return false;
            var all = skisField.GetValue(ccf) as SkiList;
            if (all == null) return false;
            // The list's version changes with every add, remove or replace.
            bool changed = (IntPtr)d != mapData || scene.FullBuildCount != mapBuilds || scene.LastRebuildMs != mapMs
                || all.Pointer != skisFrom || all._version != skisVersion;
            for (int k = 0; k < Max && !changed; k++) if (RiderPointer(k) != mapRiders[k]) changed = true;
            if (changed) Map(scene, m, d, all);
            int riders = 0;
            for (int k = 0; k < Max; k++) if (pass[k]) riders++;
            return riders > 1 && pass[0];
        }

        static IntPtr RiderPointer(int k)
        {
            var r = Session.Get(k);
            if (r?.Ragdoll == null || (k != 0 && !Session.Has(k))) return IntPtr.Zero;
            return r.Ragdoll.Pointer;
        }

        // Which rider each geom belongs to. Every MuJoCo body in a rider's hierarchy marks the tree it's in (the trees'
        // roots are the free-floating parts: the body, skis and poles), and so does every ski the game's list has for
        // that rider (a dropped ski can leave the hierarchy). Then a geom belongs to whoever marked its body's tree.
        static void Map(MjScene scene, MujocoLib.mjModel_* m, MujocoLib.mjData_* d, SkiList all)
        {
            mapData = (IntPtr)d; mapBuilds = scene.FullBuildCount; mapMs = scene.LastRebuildMs;
            int nbody = m->nbody, ngeom = m->ngeom;
            var bodyRoot = (int*)m->body_rootid;
            var rootOwner = new int[Math.Max(nbody, 0)];
            for (int b = 0; b < rootOwner.Length; b++) rootOwner[b] = -1;
            var trees = new int[Max];
            int conflicts = 0;
            void Mark(int body, int k)
            {
                if (body <= 0 || body >= nbody) return;
                int root = bodyRoot[body];
                if (root <= 0 || root >= nbody) return;
                if (rootOwner[root] < 0) { rootOwner[root] = k; trees[k]++; }
                else if (rootOwner[root] != k) conflicts++;
            }

            var roots = new UnityEngine.Transform[Max];
            // Joined riders first: should one be inside player 1's hierarchy, its bodies are still its own.
            for (int n = 1; n <= Max; n++)
            {
                int k = n % Max;
                var p = RiderPointer(k);
                if (p != mapRiders[k]) { hasValues[k] = false; hasPowderFlag[k] = false; if (k != 0) powderOf[k] = null; }
                mapRiders[k] = p;
                pass[k] = false; ragdolls[k] = null;
                if (p == IntPtr.Zero) continue;
                var r = Session.Get(k);
                roots[k] = r.Root;
                ragdolls[k] = r.Ragdoll;
                if (!Session.Alive(r.Root)) continue;
                foreach (var c in r.Root.GetComponentsInChildren(Il2CppType.Of<MjBody>(), true))
                    Mark(c.Cast<MjBody>().MujocoId, k);
            }

            // Each rider's skis out of the game's list (in its order); skis of no rider go with player 1's.
            var owners = new int[all.Count];
            int skisOfRiders = 0;
            for (int i = 0; i < owners.Length; i++)
            {
                var ski = all[i];
                owners[i] = ski != null && Session.Alive(ski) ? SkiOwner(ski, roots) : -2;
                if (owners[i] < 0 || skiBodyField == null) continue;
                skisOfRiders++;
                if (skiBodyField.GetValue(ski) is MjBody body && Session.Alive(body)) Mark(body.MujocoId, owners[i]);
            }
            for (int k = 0; k < Max; k++) pass[k] = trees[k] > 0;
            for (int k = 0; k < Max; k++)
            {
                skis[k] ??= new SkiList();
                skis[k].Clear();
            }
            for (int i = 0; i < owners.Length; i++)
            {
                if (owners[i] == -2) continue;
                skis[owners[i] >= 0 && pass[owners[i]] ? owners[i] : 0].Add(all[i]);
            }
            for (int k = 0; k < Max; k++) skiCounts[k] = skis[k].Count;
            skisFrom = all.Pointer;
            skisVersion = all._version;

            bodyOwner = new int[rootOwner.Length];
            for (int b = 0; b < bodyOwner.Length; b++)
            {
                int root = bodyRoot[b];
                bodyOwner[b] = root > 0 && root < nbody ? rootOwner[root] : -1;
            }
            geomOwner = new int[Math.Max(ngeom, 0)];
            var geomBody = (int*)m->geom_bodyid;
            var geoms = new int[Max];
            for (int g = 0; g < geomOwner.Length; g++)
            {
                int b = geomBody[g];
                int root = b >= 0 && b < nbody ? bodyRoot[b] : -1;
                int o = root > 0 && root < nbody ? rootOwner[root] : -1;
                geomOwner[g] = o;
                if (o >= 0) geoms[o]++;
            }
            lastLive = null;
            steps = 0; ticks = 0; batches = 0; batchTicks = 0;
            Array.Clear(contactsOf, 0, Max);
            if (maps++ < 40)
            {
                var parts = new List<string>();
                for (int k = 0; k < Max; k++)
                    if (mapRiders[k] != IntPtr.Zero) parts.Add($"player {k + 1}: {trees[k]} bodies, {geoms[k]} geoms, {skis[k].Count} skis{(pass[k] ? "" : " (not in the simulation)")}");
                Plugin.L.LogInfo($"ski friction per rider: {string.Join("; ", parts)}; {ngeom} geoms, {all.Count} skis in all"
                    + (conflicts > 0 ? $"; {conflicts} bodies found under two riders" : ""));
            }
        }

        // Whose a ski is: its owner field if it has one, else whose hierarchy it's in (joined riders first); -1 for none.
        static int SkiOwner(SegmentSki ski, UnityEngine.Transform[] roots)
        {
            if (skiOwnerField != null && skiOwnerField.GetValue(ski) is Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase o)
                for (int k = 0; k < Max; k++)
                    if (mapRiders[k] != IntPtr.Zero && o.Pointer == mapRiders[k]) return k;
            var t = ski.transform;
            for (int n = 1; n <= Max; n++)
            {
                int k = n % Max;
                if (roots[k] != null && Session.Alive(roots[k]) && t.IsChildOf(roots[k])) return k;
            }
            return -1;
        }

        static int Owner(int geom) => geom >= 0 && geom < geomOwner.Length ? geomOwner[geom] : -1;

        // Testing aid, set by a probe (probe/snippets/fdbg.cs): leave the other riders' parts as each pass leaves them,
        // the way the step behaved before they were kept (the rider whose pass runs first falls over).
        static bool dbgNoParts;

        static void Passes(CustomContactFriction ccf, MjStepArgs args, MujocoLib.mjData_* d)
        {
            long start = Stopwatch.GetTimestamp();
            int ncon = Math.Max(d->ncon, 0);
            IntPtr original = d->contact;
            if (ncon > 0 && original == IntPtr.Zero) throw new InvalidOperationException("MuJoCo reports contacts but has no contact array");
            if (slot.Length < ncon) slot = new int[Math.Max(ncon, slot.Length * 2)];
            if (capacity < ncon)
            {
                if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
                capacity = Math.Max(ncon, 64) * 2;
                buffer = Marshal.AllocHGlobal((IntPtr)((long)capacity * stride));
            }
            byte* src = (byte*)original;
            byte* dst = (byte*)buffer;
            for (int i = 0; i < ncon; i++)
            {
                var c = (MujocoLib.mjContact_*)(src + (long)i * stride);
                int o = Owner(c->geom1);
                if (o < 0) o = Owner(c->geom2);
                slot[i] = o >= 0 && pass[o] ? o : 0;
            }

            ListParts(ccf);
            byte* obj = (byte*)ccf.Pointer;
            StartValues(obj);
            var all = skisField.GetValue(ccf) as SkiList;
            byte flagBefore = powderFlagOffset >= 0 ? obj[powderFlagOffset] : (byte)0;
            object gamePowder = powderField?.GetValue(ccf);
            if (gamePowder != null) powderOf[0] = gamePowder;
            int lastPass = -1;
            if (spareQueues.Length != undoQueues.Length)
            {
                spareQueues = new IntQueue[undoQueues.Length];
                for (int q = 0; q < spareQueues.Length; q++) spareQueues[q] = new IntQueue();
            }
            var realQueues = new IntQueue[undoQueues.Length];
            bool first = true;
            inPasses = true;
            try
            {
                // Players 2-4, then player 1.
                for (int n = 1; n <= Max; n++)
                {
                    int k = n % Max;
                    if (!pass[k]) continue;
                    // Only the first pass undoes the previous step's requested forces and applies this step's (the
                    // step clears the requests once applied, so later passes find none).
                    bool swapped = !first;
                    first = false;
                    if (swapped)
                        for (int q = 0; q < undoQueues.Length; q++)
                        {
                            realQueues[q] = undoQueues[q].GetValue(ccf) as IntQueue;
                            spareQueues[q].Clear();
                            undoQueues[q].SetValue(ccf, spareQueues[q]);
                        }
                    int count = 0;
                    for (int i = 0; i < ncon; i++)
                        if (slot[i] == k) { Buffer.MemoryCopy(src + (long)i * stride, dst + (long)count * stride, stride, stride); count++; }
                    contactsOf[k] += count;
                    d->contact = buffer; d->ncon = count;
                    try
                    {
                        playerField.SetValue(ccf, ragdolls[k]);
                        skisField.SetValue(ccf, skis[k]);
                        LoadValues(obj, k);
                        if (powderFlagOffset >= 0 && hasPowderFlag[k]) obj[powderFlagOffset] = powderFlag[k];
                        if (gamePowder != null)
                        {
                            // An empty array to start: the step makes it as long as the rider's ski list.
                            powderOf[k] ??= Activator.CreateInstance(powderField.PropertyType, 0L);
                            powderField.SetValue(ccf, powderOf[k]);
                        }
                        if (dbgCross && swapped) SnapForces(d);
                        if (!dbgNoParts) SaveParts(k);
                        Run(k, "step", () => callStep(ccf, args));
                    }
                    finally
                    {
                        RestoreParts(k);
                        lastPass = k;
                        if (dbgCross && swapped) CheckForces(d, k);
                        if (gamePowder != null) powderOf[k] = powderField.GetValue(ccf) ?? powderOf[k];
                        if (swapped)
                            for (int q = 0; q < undoQueues.Length; q++)
                            {
                                // Anything this pass queued (requests made during it) is undone at the next step.
                                var spare = spareQueues[q];
                                if (realQueues[q] != null) while (spare.Count > 0) realQueues[q].Enqueue(spare.Dequeue());
                                undoQueues[q].SetValue(ccf, realQueues[q]);
                            }
                        SaveValues(obj, k);
                        d->contact = original;
                        d->ncon = ncon;
                        count = 0;
                        for (int i = 0; i < ncon; i++)
                            if (slot[i] == k) { Buffer.MemoryCopy(dst + (long)count * stride, src + (long)i * stride, stride, stride); count++; }
                    }
                }
            }
            finally
            {
                d->contact = original;
                d->ncon = ncon;
                RestoreSkis(ccf, all);
                // Player 1 ran last, so player 1 is the player unless the game set one during the step (a spawn); that
                // one is left for the game, and KeepPlayerOne puts player 1 back before the next step.
                var now = playerField.GetValue(ccf) as RagdollController;
                if (ragdolls[0] != null && (now == null || now.Pointer == ragdolls[0].Pointer)) playerField.SetValue(ccf, ragdolls[0]);
                if (powderFlagOffset >= 0) obj[powderFlagOffset] = flagBefore;
                if (gamePowder != null) powderField.SetValue(ccf, powderOf[0] ?? gamePowder);
                // Between steps the object holds player 1's values, whichever pass ran last.
                if (lastPass > 0 && hasValues[0]) LoadValues(obj, 0);
                EndValues(obj);
                inPasses = false;
            }
            ticks += Stopwatch.GetTimestamp() - start;
            if (!firstLogged) { firstLogged = true; Plugin.L.LogInfo($"ski friction: first per-rider step ({ncon} contacts)"); }
            if (++steps == 600)
            {
                var per = new List<string>();
                for (int k = 0; k < Max; k++) if (pass[k]) per.Add($"player {k + 1} {contactsOf[k] / (double)steps:F1}");
                string snow = batches > 0 ? $"; snow refresh {batchTicks * 1000.0 / Stopwatch.Frequency / batches:F3} ms a batch for all riders ({batches} batches)" : "";
                Plugin.L.LogInfo($"ski friction per rider: {steps} steps, {ticks * 1000.0 / Stopwatch.Frequency / steps:F3} ms a step for all passes; contacts a step: {string.Join(", ", per)}{snow}"
                    + (dbgCross ? $"; {crossWrites} changes to other riders' applied forces" : ""));
            }
        }

        // Testing aid: does a rider's pass change the applied forces of bodies that aren't that rider's? Only passes
        // after the first count: the first undoes and applies every rider's requested forces, by design.
        static bool dbgCross;
        static double[] crossSnap = Array.Empty<double>();
        static long crossWrites;
        static int crossLogged;

        static void SnapForces(MujocoLib.mjData_* d)
        {
            int n = bodyOwner.Length * 6;
            if (crossSnap.Length < n) crossSnap = new double[n];
            var x = (double*)d->xfrc_applied;
            for (int i = 0; i < n; i++) crossSnap[i] = x[i];
        }

        static void CheckForces(MujocoLib.mjData_* d, int k)
        {
            var x = (double*)d->xfrc_applied;
            for (int b = 0; b < bodyOwner.Length; b++)
            {
                if (bodyOwner[b] == k) continue;
                for (int j = 0; j < 6; j++)
                {
                    int i = b * 6 + j;
                    if (x[i] == crossSnap[i]) continue;
                    crossWrites++;
                    if (crossLogged++ < 30)
                        Plugin.L.LogInfo($"ski friction check: player {k + 1}'s pass changed body {b} (owner {(bodyOwner[b] < 0 ? "none" : $"player {bodyOwner[b] + 1}")}) "
                            + $"force [{crossSnap[b * 6]:F2} {crossSnap[b * 6 + 1]:F2} {crossSnap[b * 6 + 2]:F2}] -> [{x[b * 6]:F2} {x[b * 6 + 1]:F2} {x[b * 6 + 2]:F2}]");
                    break;
                }
            }
        }

        // ------------------------------------------------------------ other riders' parts

        // The step's ski parts and ragdoll parts, keyed by their MuJoCo body, listed again when either dictionary or the
        // map of who owns what changes.
        static void ListParts(CustomContactFriction ccf)
        {
            var a = skiPartsField.GetValue(ccf) as Il2CppSystem.Collections.Generic.Dictionary<int, SkiPart>;
            var b = ragdollPartsField.GetValue(ccf) as Il2CppSystem.Collections.Generic.Dictionary<int, RagdollPart>;
            IntPtr pa = a?.Pointer ?? IntPtr.Zero, pb = b?.Pointer ?? IntPtr.Zero;
            int va = a?._version ?? -1, vb = b?._version ?? -1;
            if (pa == skiPartsFrom && pb == ragdollPartsFrom && va == skiPartsVersion && vb == ragdollPartsVersion && partsMaps == maps) return;
            skiPartsFrom = pa; ragdollPartsFrom = pb; skiPartsVersion = va; ragdollPartsVersion = vb; partsMaps = maps;
            partObjects.Clear(); partPtr.Clear(); partOwner.Clear(); partRanges.Clear();
            var seen = new HashSet<IntPtr>();
            var per = new int[Max];
            int total = 0;
            void Add(int body, Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase part)
            {
                if (part == null || part.Pointer == IntPtr.Zero || !seen.Add(part.Pointer)) return;
                var r = RangesOf(IL2CPP.il2cpp_object_get_class(part.Pointer));
                if (r.Length == 0) return;
                int o = body >= 0 && body < bodyOwner.Length ? bodyOwner[body] : -1;
                o = o >= 0 && pass[o] ? o : 0;
                partObjects.Add(part); partPtr.Add(part.Pointer); partOwner.Add(o); partRanges.Add(r);
                per[o]++;
                foreach (var (_, s) in r) total += s;
            }
            if (a != null) foreach (var kv in a) Add(kv.Key, kv.Value);
            if (b != null) foreach (var kv in b) Add(kv.Key, kv.Value);
            if (partSaved.Length < total) partSaved = new byte[total];
            if (partsLogged++ < 20)
            {
                var parts = new List<string>();
                for (int k = 0; k < Max; k++) if (pass[k]) parts.Add($"player {k + 1} {per[k]}");
                Plugin.L.LogInfo($"ski friction: {partPtr.Count} ski and ragdoll parts ({string.Join(", ", parts)}), {total} bytes of their values kept per pass");
            }
        }

        static int partsLogged;

        // Before rider k's pass: the values of every part that isn't rider k's.
        static void SaveParts(int k)
        {
            int at = 0;
            fixed (byte* buf = partSaved)
                for (int i = 0; i < partPtr.Count; i++)
                {
                    if (partOwner[i] == k) continue;
                    byte* p = (byte*)partPtr[i];
                    foreach (var (offset, size) in partRanges[i])
                    {
                        Buffer.MemoryCopy(p + offset, buf + at, size, size);
                        at += size;
                    }
                }
            partsSaved = at;
        }

        static void RestoreParts(int k)
        {
            int at = 0;
            fixed (byte* buf = partSaved)
                for (int i = 0; i < partPtr.Count && at < partsSaved; i++)
                {
                    if (partOwner[i] == k) continue;
                    byte* p = (byte*)partPtr[i];
                    foreach (var (offset, size) in partRanges[i])
                    {
                        Buffer.MemoryCopy(buf + at, p + offset, size, size);
                        at += size;
                    }
                }
            partsSaved = 0;
        }

        // A part class's own instance fields (and its base classes' up to Unity's) that hold plain values: numbers,
        // flags, enums and structs of those. References are left alone. From IL2CPP's metadata.
        static (int offset, int size)[] RangesOf(IntPtr klass)
        {
            if (klass == IntPtr.Zero) return Array.Empty<(int, int)>();
            if (rangesOfClass.TryGetValue(klass, out var r)) return r;
            var fields = new List<(int offset, bool plain)>();
            for (var c = klass; c != IntPtr.Zero; c = IL2CPP.il2cpp_class_get_parent(c))
            {
                string ns = Marshal.PtrToStringAnsi(IL2CPP.il2cpp_class_get_namespace(c)) ?? "";
                if (ns == "System" || ns.StartsWith("UnityEngine")) break;
                IntPtr iter = IntPtr.Zero, f;
                while ((f = IL2CPP.il2cpp_class_get_fields(c, ref iter)) != IntPtr.Zero)
                {
                    if ((IL2CPP.il2cpp_field_get_flags(f) & 0x10) != 0) continue; // static
                    fields.Add(((int)IL2CPP.il2cpp_field_get_offset(f), Plain(IL2CPP.il2cpp_field_get_type(f), 0)));
                }
            }
            fields.Sort((x, y) => x.offset.CompareTo(y.offset));
            int size = (int)IL2CPP.il2cpp_class_instance_size(klass);
            var list = new List<(int offset, int size)>();
            for (int i = 0; i < fields.Count; i++)
            {
                int end = i + 1 < fields.Count ? fields[i + 1].offset : size;
                if (!fields[i].plain || end <= fields[i].offset) continue;
                if (list.Count > 0 && list[list.Count - 1].offset + list[list.Count - 1].size == fields[i].offset)
                    list[list.Count - 1] = (list[list.Count - 1].offset, end - list[list.Count - 1].offset);
                else list.Add((fields[i].offset, end - fields[i].offset));
            }
            rangesOfClass[klass] = r = list.ToArray();
            return r;
        }

        static bool Plain(IntPtr type, int depth)
        {
            int t = IL2CPP.il2cpp_type_get_type(type);
            if (t >= 0x02 && t <= 0x0D) return true; // bool, char, integers, floats
            if (t != 0x11 && t != 0x15 || depth > 4) return false; // only value types and generic instances go on
            var c = IL2CPP.il2cpp_class_from_type(type);
            if (c == IntPtr.Zero || !IL2CPP.il2cpp_class_is_valuetype(c)) return false;
            if (IL2CPP.il2cpp_class_is_enum(c)) return true;
            IntPtr iter = IntPtr.Zero, f;
            while ((f = IL2CPP.il2cpp_class_get_fields(c, ref iter)) != IntPtr.Zero)
            {
                if ((IL2CPP.il2cpp_field_get_flags(f) & 0x10) != 0) continue;
                if (!Plain(IL2CPP.il2cpp_field_get_type(f), depth + 1)) return false;
            }
            return true;
        }

        // Runs one of the game's handlers as rider k (its input and singletons).
        static void Run(int k, string what, Action handler)
        {
            try
            {
                if (InputRouter.Active) InputRouter.RunAs(k, handler);
                else handler();
            }
            catch (Exception e)
            {
                // The game's own handler threw; in singleplayer that ends up in Unity's log. The other passes still run.
                if (errors++ < 10) Plugin.L.LogWarning($"ski friction {what} for player {k + 1} threw: {(e.InnerException ?? e).GetType().Name}: {(e.InnerException ?? e).Message}");
            }
        }

        // The game adds a spawned rider's skis to whatever list is in place: during a pass that's a rider's own. Those
        // join the game's list too, and the lists are split again.
        static void RestoreSkis(CustomContactFriction ccf, SkiList all)
        {
            if (all == null) return;
            for (int k = 0; k < Max; k++)
            {
                var own = skis[k];
                if (own == null || own.Count <= skiCounts[k]) continue;
                for (int i = skiCounts[k]; i < own.Count; i++) all.Add(own[i]);
                skisVersion = -1;
            }
            skisField.SetValue(ccf, all);
        }

        // ------------------------------------------------------------ carried values

        // Player 1's copy is what the object holds when the step starts. A value something else changed since the last
        // step (a reset) is changed in every rider's copy.
        static void StartValues(byte* obj)
        {
            if (ranges.Length == 0) return;
            for (int k = 0; k < Max; k++) if (values[k] == null) values[k] = new byte[valueBytes];
            if (lastLive != null)
            {
                int at = 0;
                foreach (var (offset, size) in ranges)
                {
                    bool same = true;
                    for (int j = 0; j < size && same; j++) same = obj[offset + j] == lastLive[at + j];
                    if (!same)
                        for (int k = 1; k < Max; k++)
                            if (hasValues[k]) for (int j = 0; j < size; j++) values[k][at + j] = obj[offset + j];
                    at += size;
                }
            }
            SaveValues(obj, 0);
        }

        static void LoadValues(byte* obj, int k)
        {
            if (ranges.Length == 0) return;
            if (!hasValues[k]) { Array.Copy(values[0], values[k], valueBytes); hasValues[k] = true; }
            int at = 0;
            foreach (var (offset, size) in ranges)
            {
                for (int j = 0; j < size; j++) obj[offset + j] = values[k][at + j];
                at += size;
            }
        }

        static void SaveValues(byte* obj, int k)
        {
            if (ranges.Length == 0) return;
            int at = 0;
            foreach (var (offset, size) in ranges)
            {
                for (int j = 0; j < size; j++) values[k][at + j] = obj[offset + j];
                at += size;
            }
            hasValues[k] = true;
        }

        static void EndValues(byte* obj)
        {
            if (ranges.Length == 0) return;
            lastLive ??= new byte[valueBytes];
            int at = 0;
            foreach (var (offset, size) in ranges)
            {
                for (int j = 0; j < size; j++) lastLive[at + j] = obj[offset + j];
                at += size;
            }
        }

        static void Fail(string what, Exception e)
        {
            broken = true;
            inPasses = false;
            Plugin.L.LogError($"{what}: {e}\nThe ski friction step goes back to the game's own (one rider) for the rest of this run.");
        }
    }
}
