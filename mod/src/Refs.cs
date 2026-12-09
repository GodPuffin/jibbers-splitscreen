// Reflection helpers over the Il2CppInterop assemblies: map IL2CPP objects to their interop types, list the game's
// own component types on a rider, and repoint object references from player 1's objects to player 2's.
using System;
using System.Collections.Generic;
using System.Reflection;
using Il2CppInterop.Common;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;

namespace JibbersSplitscreen
{
    internal static class Refs
    {
        internal static readonly Assembly GameAssembly = typeof(RagdollController).Assembly;
        static readonly Dictionary<string, Type> typeCache = new Dictionary<string, Type>();
        static readonly Dictionary<Type, List<PropertyInfo>> fieldCache = new Dictionary<Type, List<PropertyInfo>>();

        internal static string PathFrom(Transform root, Transform t)
        {
            var parts = new List<string>();
            for (var x = t; x != null && x.Pointer != root.Pointer; x = x.parent) parts.Add(x.name);
            parts.Reverse();
            return string.Join("/", parts);
        }

        // The interop type for an IL2CPP object's runtime class, or null if it isn't loaded.
        internal static Type InteropType(Il2CppObjectBase o)
        {
            var name = o.Cast<Il2CppSystem.Object>().GetIl2CppType().FullName;
            if (typeCache.TryGetValue(name, out var t)) return t;
            t = GameAssembly.GetType(name);
            if (t == null)
                foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    try { t = a.GetType(name); } catch { }
                    if (t != null && typeof(Il2CppObjectBase).IsAssignableFrom(t)) break;
                    t = null;
                }
            return typeCache[name] = t;
        }

        internal static bool IsGameType(Type t) =>
            t != null && (t.Assembly == GameAssembly || t.Assembly.GetName().Name == "Assembly-CSharp-firstpass");

        // A parameter that Il2CppInterop can't pass through a Harmony patch: a struct that holds references (the
        // interop type derives from Il2CppSystem.ValueType) and is 1, 2, 4 or 8 bytes. x64 passes such a struct in a
        // register, by value; the patch's native-to-managed trampoline takes that value for a pointer to the struct
        // and hands the method garbage. GearSpawner.edd(OutfitChangeEvent) crashed the game that way. Patching such
        // a method at all (prefix, postfix or both) is unsafe.
        internal static bool HasUnpatchableParameter(MethodBase m, out string why)
        {
            why = null;
            foreach (var p in m.GetParameters())
            {
                var t = p.ParameterType;
                if (!typeof(Il2CppSystem.ValueType).IsAssignableFrom(t)) continue;
                int size = ValueSize(t);
                if (size > 8 || size == 3 || size == 5 || size == 6 || size == 7) continue;
                why = $"{t.Name} ({(size > 0 ? size + " bytes" : "size unknown")})";
                return true;
            }
            return false;
        }

        static readonly Dictionary<Type, int> valueSizes = new Dictionary<Type, int>();

        static int ValueSize(Type t)
        {
            if (valueSizes.TryGetValue(t, out int size)) return size;
            size = -1;
            try
            {
                var klass = Il2CppClassPointerStore.GetNativeClassPointer(t);
                if (klass != IntPtr.Zero) { uint align = 0; size = IL2CPP.il2cpp_class_value_size(klass, ref align); }
            }
            catch { }
            return valueSizes[t] = size;
        }

        // Distinct game component types (and their game base classes) on a rider.
        internal static List<Type> GameTypesOn(Transform root)
        {
            var seen = new HashSet<Type>();
            var list = new List<Type>();
            foreach (var c in root.GetComponentsInChildren(Il2CppType.Of<Component>(), true))
                for (var t = InteropType(c); IsGameType(t); t = t.BaseType)
                    if (seen.Add(t)) list.Add(t);
            return list;
        }

        // Interop properties that stand for real IL2CPP fields (not C# properties with code behind them).
        // Whether an interop property is a generated accessor for a real IL2CPP field (not a computed property).
        internal static bool HasNativeField(PropertyInfo p)
        {
            if (p.GetMethod == null || p.SetMethod == null || p.GetIndexParameters().Length > 0) return false;
            try { return Il2CppInteropUtils.GetIl2CppFieldInfoPointerFieldForGeneratedFieldAccessor(p.GetMethod) != null; }
            catch { return false; }
        }

        // Whether a static field can be given another value: not const, readonly, data-backed (RVA) or thread-static.
        // Writing RagdollSpawner.yrm (a float static) crashed the game in il2cpp_field_static_set_value; fields like
        // it never change at runtime, so nothing needs a per-player copy of them anyway.
        internal static bool IsWritableStatic(PropertyInfo p)
        {
            if (writable.TryGetValue(p, out bool ok)) return ok;
            ok = false;
            try
            {
                var f = p.GetMethod == null ? null : Il2CppInteropUtils.GetIl2CppFieldInfoPointerFieldForGeneratedFieldAccessor(p.GetMethod);
                var field = f == null ? IntPtr.Zero : (IntPtr)f.GetValue(null);
                if (field != IntPtr.Zero)
                {
                    int flags = IL2CPP.il2cpp_field_get_flags(field);
                    const int Static = 0x10, InitOnly = 0x20, Literal = 0x40, HasRva = 0x100;
                    uint offset = IL2CPP.il2cpp_field_get_offset(field);
                    ok = (flags & Static) != 0 && (flags & (InitOnly | Literal | HasRva)) == 0 && offset != uint.MaxValue;
                    if (!ok) Plugin.L.LogInfo($"{p.DeclaringType.Name}.{p.Name} stays shared: it can't change at runtime (field flags 0x{flags:X}, offset {(offset == uint.MaxValue ? "thread-static" : offset.ToString())})");
                }
            }
            catch (Exception e) { Plugin.L.LogDebug($"field flags of {p.DeclaringType.Name}.{p.Name}: {e.Message}"); }
            return writable[p] = ok;
        }

        static readonly Dictionary<PropertyInfo, bool> writable = new Dictionary<PropertyInfo, bool>();

        // ---- Raw access, for code that runs hundreds of times a frame (the per-rider switch around every callback of a
        // rider's parts). An Il2CppInterop static property makes a wrapper object and a GC handle on every read, and its
        // method calls box value-type results on the game's heap: at that rate the game's collector stopped the world
        // twice a second. These allocate nothing.

        // The IL2CPP field behind a generated static field property of a reference type, or zero.
        internal static IntPtr StaticRefField(PropertyInfo p)
        {
            if (p?.GetMethod == null || p.PropertyType.IsValueType || !typeof(Il2CppObjectBase).IsAssignableFrom(p.PropertyType)) return IntPtr.Zero;
            if (!IsWritableStatic(p)) return IntPtr.Zero;
            try
            {
                var f = Il2CppInteropUtils.GetIl2CppFieldInfoPointerFieldForGeneratedFieldAccessor(p.GetMethod);
                return f == null ? IntPtr.Zero : (IntPtr)f.GetValue(null);
            }
            catch { return IntPtr.Zero; }
        }

        // Where an instance field of a generated property sits in its object, or -1: for reading it raw every frame.
        internal static int InstanceOffset(PropertyInfo p)
        {
            if (p?.GetMethod == null || p.GetMethod.IsStatic) return -1;
            try
            {
                var f = Il2CppInteropUtils.GetIl2CppFieldInfoPointerFieldForGeneratedFieldAccessor(p.GetMethod);
                var field = f == null ? IntPtr.Zero : (IntPtr)f.GetValue(null);
                return field == IntPtr.Zero ? -1 : (int)IL2CPP.il2cpp_field_get_offset(field);
            }
            catch { return -1; }
        }

        internal static unsafe IntPtr ReadRef(Il2CppObjectBase o, int offset) => *(IntPtr*)((byte*)o.Pointer + offset);

        // Writes an object reference into an instance field through IL2CPP's write barrier, as Il2CppInterop's generated
        // setters do, but without a wrapper for the value. The caller keeps `value` alive some other way.
        internal static void WriteRef(Il2CppObjectBase o, int offset, IntPtr value)
        {
            var p = o.Pointer;
            IL2CPP.il2cpp_gc_wbarrier_set_field(p, p + offset, value);
        }

        internal static unsafe IntPtr ReadStatic(IntPtr field)
        {
            IntPtr v = IntPtr.Zero;
            IL2CPP.il2cpp_field_static_get_value(field, &v);
            return v;
        }

        // For a reference type the value passed is the object itself, as Il2CppInterop's generated setters pass it.
        internal static unsafe void WriteStatic(IntPtr field, IntPtr value) => IL2CPP.il2cpp_field_static_set_value(field, (void*)value);

        // The IL2CPP object behind a wrapper, or zero (none, or collected).
        internal static IntPtr PtrOf(object v)
        {
            if (v is Il2CppObjectBase b) { try { return b.Pointer; } catch { } }
            return IntPtr.Zero;
        }

        static int cachedPtrOffset = -2;

        // Whether an object is there: for a Unity object, whether its native side still exists. Unity clears an object's
        // m_CachedPtr when it's destroyed; reading that needs no call into the game (Unity's == is one, and boxes).
        internal static unsafe bool Alive(object v)
        {
            if (v == null) return false;
            if (!(v is UnityEngine.Object o)) return true;
            if (cachedPtrOffset == -2)
            {
                cachedPtrOffset = -1;
                try
                {
                    var f = IL2CPP.il2cpp_class_get_field_from_name(Il2CppClassPointerStore<UnityEngine.Object>.NativeClassPtr, "m_CachedPtr");
                    if (f != IntPtr.Zero) cachedPtrOffset = (int)IL2CPP.il2cpp_field_get_offset(f);
                }
                catch { }
                if (cachedPtrOffset <= 0) { cachedPtrOffset = -1; Plugin.L.LogInfo("can't find UnityEngine.Object.m_CachedPtr; checking objects the slow way"); }
            }
            if (cachedPtrOffset < 0) return Session.Alive(o);
            var p = PtrOf(o);
            return p != IntPtr.Zero && *(IntPtr*)((byte*)p + cachedPtrOffset) != IntPtr.Zero;
        }

        internal static List<PropertyInfo> FieldProperties(Type t, bool statics)
        {
            if (!statics && fieldCache.TryGetValue(t, out var cached)) return cached;
            var list = new List<PropertyInfo>();
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly | (statics ? BindingFlags.Static : BindingFlags.Instance);
            foreach (var p in t.GetProperties(flags))
            {
                if (p.GetMethod == null || p.SetMethod == null || p.GetIndexParameters().Length > 0) continue;
                if (!typeof(UnityEngine.Object).IsAssignableFrom(p.PropertyType)) continue;
                FieldInfo native = null;
                try { native = Il2CppInteropUtils.GetIl2CppFieldInfoPointerFieldForGeneratedFieldAccessor(p.GetMethod); } catch { }
                if (native != null && (!statics || IsWritableStatic(p))) list.Add(p);
            }
            if (!statics) fieldCache[t] = list;
            return list;
        }

        internal static Dictionary<string, Il2CppObjectBase> IndexOf(Transform root)
        {
            var d = new Dictionary<string, Il2CppObjectBase>();
            Index(root, null, d);
            return d;
        }

        // The object under another copy of the hierarchy that sits where `o` sits under `from` (same path, type, index).
        internal static Il2CppObjectBase Counterpart(Transform from, Dictionary<string, Il2CppObjectBase> toIndex, Il2CppObjectBase o)
        {
            var c = o.TryCast<Component>();
            var g = c == null ? o.TryCast<GameObject>() : null;
            string key = c != null ? Key(from, c) : g != null ? PathFrom(from, g.transform) + "|GameObject" : null;
            return key != null && toIndex.TryGetValue(key, out var r) ? r : null;
        }

        static string Key(Transform root, Component c)
        {
            var go = c.gameObject;
            var type = c.GetIl2CppType().FullName;
            int index = 0;
            foreach (var other in go.GetComponents(Il2CppType.Of<Component>()))
            {
                if (other.Pointer == c.Pointer) break;
                if (other.GetIl2CppType().FullName == type) index++;
            }
            return PathFrom(root, c.transform) + "|" + type + "|" + index;
        }

        static void Index(Transform root, Dictionary<IntPtr, string> byPointer, Dictionary<string, Il2CppObjectBase> byKey)
        {
            foreach (var c in root.GetComponentsInChildren(Il2CppType.Of<Component>(), true))
            {
                var key = Key(root, c);
                byPointer?.Add(c.Pointer, key);
                if (byKey != null) byKey[key] = c;
                var go = c.gameObject;
                var goKey = PathFrom(root, c.transform) + "|GameObject";
                if (byPointer != null && !byPointer.ContainsKey(go.Pointer)) byPointer.Add(go.Pointer, goKey);
                if (byKey != null) byKey[goKey] = go;
            }
        }

        // Repoints references held by game components under root2 and cam2 that still point into player 1's rider
        // (root1) or camera (cam1), to the matching object of player 2. Returns how many references changed.
        internal static int Remap(Transform root1, Transform root2, Transform cam1, Transform cam2)
        {
            var riderFrom = new Dictionary<IntPtr, string>(); var riderTo = new Dictionary<string, Il2CppObjectBase>();
            var camFrom = new Dictionary<IntPtr, string>(); var camTo = new Dictionary<string, Il2CppObjectBase>();
            Index(root1, riderFrom, null); Index(root2, null, riderTo);
            Index(cam1, camFrom, null); Index(cam2, null, camTo);

            int changed = 0;
            foreach (var holderRoot in new[] { root2, cam2 })
                foreach (var c in holderRoot.GetComponentsInChildren(Il2CppType.Of<Component>(), true))
                {
                    var type = InteropType(c);
                    if (!IsGameType(type)) continue;
                    var holder = (Il2CppObjectBase)Activator.CreateInstance(type, c.Pointer);
                    for (var t = type; IsGameType(t); t = t.BaseType)
                        foreach (var p in FieldProperties(t, false))
                        {
                            Il2CppObjectBase value;
                            try { value = p.GetValue(holder) as Il2CppObjectBase; } catch { continue; }
                            if (value == null || value.Pointer == IntPtr.Zero) continue;
                            Il2CppObjectBase replacement = null;
                            if (riderFrom.TryGetValue(value.Pointer, out var key)) riderTo.TryGetValue(key, out replacement);
                            else if (camFrom.TryGetValue(value.Pointer, out key)) camTo.TryGetValue(key, out replacement);
                            if (replacement == null) continue;
                            try
                            {
                                p.SetValue(holder, Activator.CreateInstance(p.PropertyType, replacement.Pointer));
                                changed++;
                                Plugin.L.LogDebug($"remapped {type.Name}.{p.Name} on '{PathFrom(holderRoot, c.transform)}' -> {key}");
                            }
                            catch (Exception e) { Plugin.L.LogWarning($"couldn't remap {type.Name}.{p.Name}: {e.Message}"); }
                        }
                }
            return changed;
        }
    }

    // The game's service registry: a static Dictionary<Type, MonoBehaviour> that systems register themselves in and
    // look each other up by type (pp.basq, read through pp.ibi<T>(), in build 27195833). The rider (RagdollController)
    // and the follow camera (FollowCam) register there too, so player 2's replaced player 1's for everything that asks
    // for "the" rider or camera, and after player 2 left the entries pointed at destroyed objects: the scene's
    // DynamicLight threw every frame, and the next player 2's spawner got a dead camera in Start and never set up.
    // Found by its type, not its obfuscated name.
    internal static class GameRegistry
    {
        static bool searched;
        static PropertyInfo prop;

        internal static Il2CppSystem.Collections.Generic.Dictionary<Il2CppSystem.Type, MonoBehaviour> Get()
        {
            if (!searched)
            {
                searched = true;
                var wanted = typeof(Il2CppSystem.Collections.Generic.Dictionary<Il2CppSystem.Type, MonoBehaviour>);
                Type[] types;
                try { types = Refs.GameAssembly.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = Array.FindAll(e.Types, t => t != null); }
                var found = new List<PropertyInfo>();
                foreach (var t in types)
                {
                    if (t.IsGenericTypeDefinition) continue;
                    foreach (var p in t.GetProperties(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        if (p.PropertyType == wanted && Refs.HasNativeField(p)) found.Add(p);
                }
                if (found.Count == 1) prop = found[0];
                Plugin.L.LogInfo(found.Count == 1 ? $"the game's service registry: {prop.DeclaringType.Name}.{prop.Name}"
                    : $"found {found.Count} candidates for the game's service registry; not routing it per player");
            }
            return Get(out _);
        }

        static IntPtr field;
        static IntPtr wrappedPtr;
        static Il2CppSystem.Collections.Generic.Dictionary<Il2CppSystem.Type, MonoBehaviour> wrapped;

        // The registry and its address: a new wrapper only when the game replaced the dictionary.
        internal static Il2CppSystem.Collections.Generic.Dictionary<Il2CppSystem.Type, MonoBehaviour> Get(out IntPtr ptr)
        {
            ptr = IntPtr.Zero;
            if (!searched) Get();
            if (prop == null) return null;
            try
            {
                if (field == IntPtr.Zero) field = Refs.StaticRefField(prop);
                if (field == IntPtr.Zero)
                {
                    var d = prop.GetValue(null) as Il2CppSystem.Collections.Generic.Dictionary<Il2CppSystem.Type, MonoBehaviour>;
                    ptr = Refs.PtrOf(d);
                    return d;
                }
                ptr = Refs.ReadStatic(field);
                if (ptr == IntPtr.Zero) return null;
                if (ptr != wrappedPtr || wrapped == null)
                {
                    wrapped = prop.GetValue(null) as Il2CppSystem.Collections.Generic.Dictionary<Il2CppSystem.Type, MonoBehaviour>;
                    wrappedPtr = Refs.PtrOf(wrapped);
                    ptr = wrappedPtr;
                }
                return wrapped;
            }
            catch { return null; }
        }

        static int versionOffset = -2;

        // A count the dictionary moves on with every change (add, overwrite, remove), read from its memory; -1 if this
        // build's dictionary has no such count, or it doesn't move on with each of those (checked once on a test copy).
        internal static unsafe int Version(IntPtr dict)
        {
            if (dict == IntPtr.Zero) return -1;
            if (versionOffset == -2) versionOffset = FindVersion(dict);
            return versionOffset < 0 ? -1 : *(int*)((byte*)dict + versionOffset);
        }

        static unsafe int FindVersion(IntPtr dict)
        {
            try
            {
                var klass = IL2CPP.il2cpp_object_get_class(dict);
                var f = IL2CPP.il2cpp_class_get_field_from_name(klass, "version");
                if (f == IntPtr.Zero) f = IL2CPP.il2cpp_class_get_field_from_name(klass, "_version");
                if (f == IntPtr.Zero) { Plugin.L.LogInfo("the service registry has no version count; reading it at every switch"); return -1; }
                int offset = (int)IL2CPP.il2cpp_field_get_offset(f);
                var test = new Il2CppSystem.Collections.Generic.Dictionary<Il2CppSystem.Type, MonoBehaviour>();
                byte* t = (byte*)test.Pointer;
                var key = Il2CppType.Of<Manager>();
                int v0 = *(int*)(t + offset);
                test[key] = null;
                int v1 = *(int*)(t + offset);
                test[key] = null;
                int v2 = *(int*)(t + offset);
                test.Remove(key);
                int v3 = *(int*)(t + offset);
                bool ok = v1 != v0 && v2 != v1 && v3 != v2;
                Plugin.L.LogInfo(ok ? $"the service registry's version count is at 0x{offset:X}" : $"the service registry's version count doesn't move on with every change ({v0} {v1} {v2} {v3}); reading it at every switch");
                return ok ? offset : -1;
            }
            catch (Exception e) { Plugin.L.LogInfo($"couldn't check the service registry's version count ({e.Message}); reading it at every switch"); return -1; }
        }

        // One call into the game (ContainsKey and the indexer were two).
        internal static MonoBehaviour Read(Il2CppSystem.Collections.Generic.Dictionary<Il2CppSystem.Type, MonoBehaviour> d, Il2CppSystem.Type key)
            => d != null && d.TryGetValue(key, out var v) ? v : null;

        internal static List<(Il2CppSystem.Type key, MonoBehaviour value)> Entries()
        {
            var list = new List<(Il2CppSystem.Type, MonoBehaviour)>();
            var d = Get();
            if (d == null) return list;
            foreach (var kv in d) list.Add((kv.Key, kv.Value));
            return list;
        }

        internal static MonoBehaviour Read(Il2CppSystem.Type key) => Read(Get(), key);

        // Sets an entry, or removes it for null or a destroyed object.
        internal static void Write(Il2CppSystem.Type key, object value)
        {
            var d = Get();
            if (d == null) return;
            if (value is MonoBehaviour mb && Session.Alive(mb)) d[key] = mb;
            else if (d.ContainsKey(key)) d.Remove(key);
        }

        // The same, knowing whether the entry is there now: one call into the game, which boxes nothing for a set.
        internal static void Write(Il2CppSystem.Collections.Generic.Dictionary<Il2CppSystem.Type, MonoBehaviour> d, Il2CppSystem.Type key, object value, bool present)
        {
            if (value is MonoBehaviour mb && Refs.Alive(mb)) d[key] = mb;
            else if (present) d.Remove(key);
        }
    }

    // Per-player copies of the game's global state. The game assumes one rider, so each rider gets its own value of:
    //  - static object fields of the rider's component types: singletons such as kb's or Grabber's instance. Before a
    //    new rider exists, the statics that point at a rider are cleared, so the new rider's parts register themselves
    //    as they wake up (and subscribe to what a singleton subscribes to); then player 1's values go back;
    //  - entries of the game's service registry that a joined rider or its camera claim (they overwrite player 1's);
    //  - slots the session adds by hand: the cloth simulation, the drone, the chosen spawn point.
    // InputRouter switches sets whenever a rider's code runs. Int32 statics that a rider's creation moved on (the part
    // id counter) go back when that rider leaves, if no later rider moved them further.
    internal sealed class RiderStatics
    {
        internal const int Max = 4;

        sealed class Slot
        {
            internal string Name;
            internal PropertyInfo Prop;           // a static field, or
            internal Il2CppSystem.Type Key;       // a registry entry
            internal object Get() => Prop != null ? Prop.GetValue(null) : GameRegistry.Read(Key);
            internal void Set(object v) { if (Prop != null) Prop.SetValue(null, v); else GameRegistry.Write(Key, v); }
            // For a static of a reference type: its IL2CPP field, read and written raw at each switch.
            bool fieldKnown;
            IntPtr field;
            internal IntPtr Field
            {
                get
                {
                    if (!fieldKnown) { fieldKnown = true; field = Prop != null ? Refs.StaticRefField(Prop) : IntPtr.Zero; }
                    return field;
                }
            }
            // For a registry entry: the object it held when the last switch ended.
            internal IntPtr Current;
        }

        readonly List<PropertyInfo> all = new List<PropertyInfo>();
        readonly List<PropertyInfo> ints = new List<PropertyInfo>();
        object[] before;
        int[] intsBefore;
        readonly List<Slot> slots = new List<Slot>();
        readonly List<object>[] values = { new List<object>(), new List<object>(), new List<object>(), new List<object>() };
        int applied;
        // The registry (address and version count) as the last switch left it, and whether a switch saw it changed
        // since (Adopt then looks at it).
        IntPtr seenRegistry;
        int seenVersion = -1;
        IntPtr adoptRegistry;
        int adoptVersion = -1;
        bool adoptPending = true;
        // Which rider each object belongs to, by address; emptied each frame and whenever riders or their extras change.
        readonly Dictionary<IntPtr, int> ownerCache = new Dictionary<IntPtr, int>();
        readonly Transform[] roots = new Transform[Max];
        // Each rider's objects outside its rider: its camera, its cloth simulation, its spawn markers.
        readonly List<Transform>[] extras = { new List<Transform>(), new List<Transform>(), new List<Transform>(), new List<Transform>() };
        List<(Il2CppSystem.Type key, MonoBehaviour value)> registryBefore;
        readonly List<(PropertyInfo p, int before, int after)>[] counters =
            { new List<(PropertyInfo, int, int)>(), new List<(PropertyInfo, int, int)>(), new List<(PropertyInfo, int, int)>(), new List<(PropertyInfo, int, int)>() };

        internal int Applied => applied;

        static Transform Owner(object v) =>
            v is Component c && Session.Alive(c) ? c.transform : v is GameObject g && Session.Alive(g) ? g.transform : null;

        static bool Under(object v, Transform root)
        {
            var t = Owner(v);
            return t != null && root != null && Session.Alive(root) && t.IsChildOf(root);
        }

        bool Of(object v, int rider) => roots[rider] != null && (Under(v, roots[rider]) || extras[rider].Exists(e => Under(v, e)));

        // Which rider an object belongs to (its rider or one of its extra objects), or -1.
        internal int OwnerOf(object v)
        {
            var p = Refs.PtrOf(v);
            if (p != IntPtr.Zero && ownerCache.TryGetValue(p, out int cached)) return cached;
            int found = -1;
            for (int k = 0; k < Max; k++) if (Of(v, k)) { found = k; break; }
            if (p != IntPtr.Zero) ownerCache[p] = found;
            return found;
        }

        internal void AddExtra(int rider, Transform t)
        {
            if (t != null && !extras[rider].Exists(e => e.Pointer == t.Pointer)) extras[rider].Add(t);
            ownerCache.Clear();
        }

        static IntPtr Ptr(object v) => (v as Il2CppObjectBase)?.Pointer ?? IntPtr.Zero;

        // At the start of a splitscreen session, with player 1's rider in place.
        internal static RiderStatics Begin(List<Type> types, Transform root0, params Type[] extraTypes)
        {
            var s = new RiderStatics();
            s.roots[0] = root0;
            var list = new List<Type>(types);
            foreach (var extra in extraTypes) if (!list.Contains(extra)) list.Add(extra);
            foreach (var t in list)
            {
                s.all.AddRange(Refs.FieldProperties(t, true));
                foreach (var p in t.GetProperties(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (p.PropertyType == typeof(int) && Refs.HasNativeField(p) && Refs.IsWritableStatic(p)) s.ints.Add(p);
            }
            // Player 1's registry entries stay: a new rider's parts that look up the camera as they start get player
            // 1's, which Session then points at the new rider's (as for any other reference into player 1's objects).
            try { s.registryBefore = GameRegistry.Entries(); }
            catch (Exception e) { Plugin.L.LogWarning("couldn't read the game's service registry: " + e.Message); }
            return s;
        }

        // A slot the session fills by hand (the cloth simulation, the drone, the chosen spawn point). Other riders keep
        // what they had; a new slot starts with the current value for player 1 and `fill` for the others.
        internal void SetSlot(PropertyInfo p, int rider, object value, object fill = null)
        {
            int i = slots.FindIndex(s => s.Prop == p);
            if (i < 0)
            {
                object current = null;
                try { current = p.GetValue(null); } catch { }
                slots.Add(new Slot { Name = Name(p), Prop = p });
                for (int k = 0; k < Max; k++) values[k].Add(k == applied ? current : fill);
                i = slots.Count - 1;
                Plugin.L.LogInfo($"{Name(p)} is per player now");
            }
            values[rider][i] = value;
            if (rider == applied) try { p.SetValue(null, value); } catch (Exception e) { Plugin.L.LogWarning($"couldn't set {Name(p)}: {e.Message}"); }
        }

        internal object GetSlot(PropertyInfo p, int rider)
        {
            int i = slots.FindIndex(s => s.Prop == p);
            if (i < 0) return null;
            if (rider == applied) try { return p.GetValue(null); } catch { return null; }
            return values[rider][i];
        }

        // Call before creating a rider.
        internal void PrepareJoin()
        {
            Apply(0);
            before = new object[all.Count];
            for (int i = 0; i < all.Count; i++)
            {
                try { before[i] = all[i].GetValue(null); } catch { continue; }
                if (OwnerOf(before[i]) < 0) continue;
                try { all[i].SetValue(null, null); } catch (Exception e) { Plugin.L.LogWarning($"couldn't clear {Name(all[i])}: {e.Message}"); }
            }
            intsBefore = new int[ints.Count];
            for (int i = 0; i < ints.Count; i++) try { intsBefore[i] = (int)ints[i].GetValue(null); } catch { }
        }

        // Call right after creating rider k: records its values and puts player 1's back.
        internal void FinishJoin(int k, Transform rootK)
        {
            roots[k] = rootK;
            extras[k].Clear();
            ownerCache.Clear();
            var root0 = roots[0];
            Dictionary<string, Il2CppObjectBase> indexK = null;
            var names = new List<string>();
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i];
                object v0 = before[i], vk = null;
                try { vk = p.GetValue(null); } catch { }
                if (!Of(vk, k))
                {
                    // The new rider's parts didn't claim it; use its counterpart of player 1's value, if there is one.
                    vk = null;
                    if (Of(v0, 0))
                    {
                        indexK ??= Refs.IndexOf(rootK);
                        var twin = Refs.Counterpart(root0, indexK, (Il2CppObjectBase)v0);
                        if (twin != null) vk = Activator.CreateInstance(p.PropertyType, twin.Pointer);
                    }
                }
                try { p.SetValue(null, v0); } catch (Exception e) { Plugin.L.LogWarning($"couldn't restore {Name(p)}: {e.Message}"); }
                int si = slots.FindIndex(s => s.Prop == p);
                if (si >= 0) { values[k][si] = vk; continue; }
                if (vk == null || Ptr(vk) == Ptr(v0)) continue;
                slots.Add(new Slot { Name = Name(p), Prop = p });
                for (int j = 0; j < Max; j++)
                {
                    object vj = null;
                    if (j == 0) vj = v0;
                    else if (j == k) vj = vk;
                    else if (roots[j] != null && Of(v0, 0))
                    {
                        var twin = Refs.Counterpart(root0, Refs.IndexOf(roots[j]), (Il2CppObjectBase)v0);
                        if (twin != null) vj = Activator.CreateInstance(p.PropertyType, twin.Pointer);
                    }
                    values[j].Add(vj);
                }
                names.Add(Name(p));
            }
            applied = 0;
            if (names.Count > 0) Plugin.L.LogInfo($"per-player singletons: {string.Join(", ", names)}");

            counters[k].Clear();
            var moved = new List<string>();
            for (int i = 0; i < ints.Count; i++)
            {
                int now; try { now = (int)ints[i].GetValue(null); } catch { continue; }
                if (now == intsBefore[i]) continue;
                counters[k].Add((ints[i], intsBefore[i], now));
                moved.Add($"{Name(ints[i])} {intsBefore[i]}->{now}");
            }
            if (moved.Count > 0) Plugin.L.LogInfo($"player {k + 1}'s parts moved these counters on: {string.Join(", ", moved)}");
            Adopt();
        }

        // Takes registry entries that a joined rider or its camera claimed as that rider's, and puts player 1's back.
        // Call each frame (parts register in Awake, Start or later).
        internal void Adopt()
        {
            ownerCache.Clear();
            if (applied != 0) return;
            // Nothing to look at unless the registry changed since this last looked, or since a switch last left it
            // (switches flag what they see changed).
            GameRegistry.Get(out var regPtr);
            int ver = GameRegistry.Version(regPtr);
            if (ver >= 0 && !adoptPending && ((regPtr == adoptRegistry && ver == adoptVersion) || (regPtr == seenRegistry && ver == seenVersion))) return;
            adoptPending = false;
            try { AdoptNow(); }
            finally { adoptRegistry = regPtr; adoptVersion = GameRegistry.Version(regPtr); }
        }

        void AdoptNow()
        {
            List<(Il2CppSystem.Type key, MonoBehaviour value, int rider)> claimed = null;
            try
            {
                foreach (var e in GameRegistry.Entries())
                {
                    int o = OwnerOf(e.value);
                    if (o >= 1) (claimed ??= new List<(Il2CppSystem.Type, MonoBehaviour, int)>()).Add((e.key, e.value, o));
                }
            }
            catch (Exception e) { Plugin.L.LogWarning("couldn't read the game's service registry: " + e.Message); return; }
            if (claimed == null) return;
            foreach (var (key, value, rider) in claimed)
            {
                int i = slots.FindIndex(s => s.Key != null && s.Key.Pointer == key.Pointer);
                if (i < 0)
                {
                    object mine = null;
                    if (registryBefore != null)
                        foreach (var b in registryBefore) if (b.key.Pointer == key.Pointer && Session.Alive(b.value)) mine = b.value;
                    slots.Add(new Slot { Name = "registry[" + key.Name + "]", Key = key });
                    for (int j = 0; j < Max; j++) values[j].Add(j == 0 ? mine : null);
                    i = slots.Count - 1;
                    Plugin.L.LogInfo($"player {rider + 1}'s {value.GetIl2CppType().Name} took the game's registry entry for {key.Name}; it's per player now");
                }
                values[rider][i] = value;
                try { slots[i].Set(values[0][i]); } catch (Exception e) { Plugin.L.LogWarning($"couldn't put back {slots[i].Name}: {e.Message}"); }
            }
        }

        // Makes the statics hold the given rider's values (0 = player 1, the game's normal state). This runs twice for
        // every callback of a joined rider's parts (hundreds a frame), so it allocates nothing when nothing changed:
        // statics are read and written raw, and registry entries are only read when the registry's version count says
        // something changed it since the last switch.
        internal void Apply(int rider)
        {
            if (rider == applied || slots.Count == 0) return;
            Il2CppSystem.Collections.Generic.Dictionary<Il2CppSystem.Type, MonoBehaviour> reg = null;
            IntPtr regPtr = IntPtr.Zero;
            bool regChanged = true;
            for (int i = 0; i < slots.Count; i++)
            {
                var s = slots[i];
                try
                {
                    if (s.Prop != null && s.Field != IntPtr.Zero)
                    {
                        // Keep what the outgoing rider's code changed (a part unregistering itself, say).
                        IntPtr now = Refs.ReadStatic(s.Field);
                        if (now != Refs.PtrOf(values[applied][i])) values[applied][i] = now == IntPtr.Zero ? null : s.Prop.GetValue(null);
                        IntPtr want = Refs.PtrOf(values[rider][i]);
                        if (want != now) Refs.WriteStatic(s.Field, want);
                    }
                    else if (s.Key != null)
                    {
                        if (reg == null)
                        {
                            reg = GameRegistry.Get(out regPtr);
                            if (reg == null) continue;
                            int ver = GameRegistry.Version(regPtr);
                            regChanged = ver < 0 || regPtr != seenRegistry || ver != seenVersion;
                            if (regChanged) adoptPending = true;
                        }
                        IntPtr now;
                        if (regChanged)
                        {
                            // Only the outgoing rider's own objects are kept, as a registration from another rider's parts
                            // is Adopt's.
                            var v = GameRegistry.Read(reg, s.Key);
                            int o = v == null ? applied : OwnerOf(v);
                            if (o == applied || (applied == 0 && o < 0)) values[applied][i] = v;
                            now = Refs.PtrOf(v);
                        }
                        else now = s.Current;
                        var wantValue = values[rider][i];
                        IntPtr want = Refs.Alive(wantValue) ? Refs.PtrOf(wantValue) : IntPtr.Zero;
                        if (want != now) GameRegistry.Write(reg, s.Key, wantValue, now != IntPtr.Zero);
                        s.Current = want;
                    }
                    else
                    {
                        values[applied][i] = s.Get();
                        s.Set(values[rider][i]);
                    }
                }
                catch { }
            }
            if (reg != null) { seenRegistry = regPtr; seenVersion = GameRegistry.Version(regPtr); }
            applied = rider;
        }

        // Call after rider k is gone: player 1's registry entries back in place of dead ones, and the counters its
        // creation moved back to where they were, if nothing moved them since (so the next rider gets the same ids).
        internal void RemoveRider(int k)
        {
            Apply(0);
            ownerCache.Clear();
            for (int i = 0; i < slots.Count; i++) values[k][i] = slots[i].Prop != null && slots[i].Prop.PropertyType.IsValueType ? values[0][i] : null;
            roots[k] = null;
            extras[k].Clear();
            int fixedEntries = 0;
            try
            {
                foreach (var (key, value) in GameRegistry.Entries())
                {
                    if (Session.Alive(value)) continue;
                    MonoBehaviour mine = null;
                    if (registryBefore != null)
                        foreach (var b in registryBefore) if (b.key.Pointer == key.Pointer && Session.Alive(b.value)) mine = b.value;
                    GameRegistry.Write(key, mine);
                    fixedEntries++;
                }
            }
            catch (Exception e) { Plugin.L.LogWarning("couldn't check the game's service registry: " + e.Message); }
            if (fixedEntries > 0) Plugin.L.LogInfo($"put player 1's objects back in {fixedEntries} registry entries that held destroyed ones");
            var reset = new List<string>();
            foreach (var (p, v0, v1) in counters[k])
            {
                try
                {
                    if ((int)p.GetValue(null) != v1) continue;
                    p.SetValue(null, v0);
                    reset.Add($"{Name(p)} {v1}->{v0}");
                }
                catch { }
            }
            counters[k].Clear();
            if (reset.Count > 0) Plugin.L.LogInfo($"counters back: {string.Join(", ", reset)}");
        }

        // At the end of the session: player 1's values everywhere.
        internal void End()
        {
            for (int k = Max - 1; k >= 1; k--) if (roots[k] != null) RemoveRider(k);
            Apply(0);
        }

        static string Name(PropertyInfo p) => p.DeclaringType.Name + "." + p.Name;
    }
}
