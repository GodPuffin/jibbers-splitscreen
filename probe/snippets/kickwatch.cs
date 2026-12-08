// For "player 1's crash kicks player 2": watches every MuJoCo step (MjScene.FixedUpdate) for 10 minutes.
//  - Kicks: a rider's root body changing velocity by more than Kick m/s in one step. Logged with the other rider's
//    changes in the steps before and after, both riders' contacts (count, deepest), applied forces on their bodies, and
//    what else happened in that step and the 2 before (below).
//  - Changes: a rider reset (fek), welds turning on or off, mocap bodies moving, MuJoCo's clock going back, its options,
//    Unity's time scale and fixed step, and model parameters (actuator gains and biases, joint stiffness, dof damping,
//    geom friction, solref, contype/conaffinity, eq data, geom and body positions), each named by owner (P1, P2, other).
//    Changes to a rider's own parameters, and other bodies moving within 5 m of a rider, are also logged as they happen.
//  - Rider resets (RagdollController.fek), with the rider whose code runs (InputRouter.Current); "read" prints the counts.
// Mode "on" starts it (stopping an earlier run first), "read" prints the call table and stops, "off" stops.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Mujoco;
using SplitProbe;
using UnityEngine;

public static unsafe class Script
{
    const string Mode = "on";
    const double Kick = 2.5;
    const int Minutes = 10;

    sealed class St
    {
        public BepInEx.Logging.ManualLogSource Log;
        public Func<int> Current;
        public MethodInfo Get;
        public FieldInfo RootF, RagdollF;
        public IntPtr[] Rc = new IntPtr[2];
        public readonly Dictionary<(string, int, int), int> Calls = new Dictionary<(string, int, int), int>();
        public readonly HashSet<(string, int, int)> CrossLogged = new HashSet<(string, int, int)>();
        public IntPtr Model;
        public int[] BodyOwner = new int[0];
        public int[] RootDof = { -1, -1 };
        public double[] LastV = new double[6];
        public bool HaveV;
        public double LastTime;
        public float LastScale, LastFixed;
        public byte[] Opt;
        public readonly Dictionary<string, double[]> Snap = new Dictionary<string, double[]>();
        public byte[] Eq;
        public double[] Mocap;
        public readonly List<string>[] Ring = { new List<string>(), new List<string>(), new List<string>() };
        public int RingAt, Step, KickLines, LiveLines;
        public readonly Queue<double>[] Dv = { new Queue<double>(), new Queue<double>() };
        public readonly int[] LastKick = { -100, -100 };
        public readonly int[] Follow = { 0, 0 };
        public readonly List<string>[] FollowDv = { new List<string>(), new List<string>() };
        public readonly int[] FollowFrom = { 0, 0 };
        public float End;
        public Harmony Harmony;
        public int Patched, Failed;
    }
    static St s;

    static List<string> Now => s.Ring[s.RingAt];
    static string Who(int o) => o == 0 ? "P1" : o == 1 ? "P2" : "other";

    public static void Call(RagdollController __instance, MethodBase __originalMethod)
    {
        try
        {
            if (s == null || !(__instance is Il2CppObjectBase ob)) return;
            int owner = ob.Pointer == s.Rc[0] ? 0 : ob.Pointer == s.Rc[1] ? 1 : -1;
            if (owner < 0) return;
            int cur = s.Current();
            var key = (__originalMethod.Name, owner, cur);
            s.Calls[key] = s.Calls.TryGetValue(key, out int n) ? n + 1 : 1;
            if (__originalMethod.Name == "fek") Now.Add($"{Who(owner)} reset (fek) while running as {cur}");
            if (cur >= 0 && cur != owner)
            {
                Now.Add($"cross call {__originalMethod.Name} on {Who(owner)}'s controller as rider {cur}");
                if (s.CrossLogged.Add(key)) s.Log.LogWarning($"frame {Time.frameCount}: {__originalMethod.DeclaringType.Name}.{__originalMethod.Name} called on {Who(owner)}'s controller while rider {cur}'s code runs");
            }
        }
        catch { }
    }

    static void Init(MujocoLib.mjModel_* m)
    {
        s.Model = (IntPtr)m;
        s.BodyOwner = Enumerable.Repeat(-1, m->nbody).ToArray();
        for (int k = 0; k < 2; k++)
        {
            s.RootDof[k] = -1; s.Rc[k] = IntPtr.Zero;
            var r = s.Get.Invoke(null, new object[] { k });
            if (r == null) continue;
            var root = s.RootF.GetValue(r) as Transform;
            var rc = s.RagdollF.GetValue(r) as RagdollController;
            if (rc != null) s.Rc[k] = rc.Pointer;
            if (root == null) continue;
            foreach (var o in root.GetComponentsInChildren(Il2CppType.Of<MjBaseBody>(), true))
            {
                int id = o.Cast<MjBaseBody>().MujocoId;
                if (id > 0 && id < m->nbody) s.BodyOwner[id] = k;
            }
            foreach (var o in root.GetComponentsInChildren(Il2CppType.Of<MjBaseJoint>(), true))
            {
                var j = o.Cast<MjBaseJoint>();
                int id = j.MujocoId;
                if (id < 0 || id >= m->njnt || ((int*)m->jnt_type)[id] != 0) continue;
                s.RootDof[k] = j.DofAddress; break;
            }
        }
        s.HaveV = false;
        s.Snap.Clear(); s.Eq = null; s.Mocap = null; s.Opt = null;
        s.Log.LogInfo($"model: {m->nbody} bodies, {m->ngeom} geoms, {m->nu} actuators, {m->neq} constraints, {m->nmocap} mocap; root dofs P1 {s.RootDof[0]}, P2 {s.RootDof[1]}; " +
            $"timestep {m->opt.timestep}, solver {m->opt.solver}, iterations {m->opt.iterations}, tolerance {m->opt.tolerance}, enableflags 0x{m->opt.enableflags:X}, disableflags 0x{m->opt.disableflags:X}");
    }

    static int BodyOf(MujocoLib.mjModel_* m, string array, int i)
    {
        switch (array)
        {
            case "actuator_gainprm":
            case "actuator_biasprm":
            {
                int trn = ((int*)m->actuator_trntype)[i];
                int j = ((int*)m->actuator_trnid)[2 * i];
                return trn <= 1 && j >= 0 && j < m->njnt ? ((int*)m->jnt_bodyid)[j] : -1;
            }
            case "jnt_stiffness": return ((int*)m->jnt_bodyid)[i];
            case "dof_damping": return ((int*)m->dof_bodyid)[i];
            case "geom_friction": case "geom_solref": case "geom_pos": case "geom_contype": case "geom_conaffinity": return ((int*)m->geom_bodyid)[i];
            case "body_pos": return i;
            case "eq_data": case "eq_solref":
            {
                int t = ((int*)m->eq_type)[i], a = ((int*)m->eq_obj1id)[i];
                if (t == 2) return a >= 0 && a < m->njnt ? ((int*)m->jnt_bodyid)[a] : -1;
                return t <= 1 ? a : -1;
            }
        }
        return -1;
    }

    static int Owner(int body) => body >= 0 && body < s.BodyOwner.Length ? s.BodyOwner[body] : -1;

    static Vector3 RootAt(MujocoLib.mjData_* d, MujocoLib.mjModel_* m, int k)
    {
        // the root body's position from xpos of the body that owns the root dof
        int dof = s.RootDof[k];
        if (dof < 0) return new Vector3(float.NaN, 0, 0);
        int b = ((int*)m->dof_bodyid)[dof];
        var x = (double*)d->xpos;
        return new Vector3((float)x[3 * b], (float)x[3 * b + 1], (float)x[3 * b + 2]);
    }

    static void Diff(MujocoLib.mjModel_* m, MujocoLib.mjData_* d, string name, double* p, int n, int stride, Vector3[] roots)
    {
        if (p == null || n <= 0) return;
        if (!s.Snap.TryGetValue(name, out var old) || old.Length != n * stride)
        {
            old = new double[n * stride];
            for (int i = 0; i < old.Length; i++) old[i] = p[i];
            s.Snap[name] = old;
            return;
        }
        var byOwner = new int[3];
        string near = null;
        for (int i = 0; i < n; i++)
        {
            bool changed = false;
            for (int c = 0; c < stride; c++)
            {
                double v = p[i * stride + c];
                if (v != old[i * stride + c] && !(double.IsNaN(v) && double.IsNaN(old[i * stride + c]))) { changed = true; old[i * stride + c] = v; }
            }
            if (!changed) continue;
            int o = Owner(BodyOf(m, name, i));
            byOwner[o + 1]++;
            if (o >= 0 && s.LiveLines < 300) { s.LiveLines++; s.Log.LogInfo($"step {s.Step}: {name}[{i}] of {Who(o)} changed (while rider {s.Current()} runs at the step's end)"); }
            if (o < 0 && (name == "geom_pos" || name == "body_pos") && near == null)
            {
                Vector3 at = name == "geom_pos" ? WorldGeom(m, d, i) : WorldBody(d, i);
                for (int k = 0; k < 2; k++)
                    if (!float.IsNaN(roots[k].x) && (at - roots[k]).sqrMagnitude < 25) near = $"{name}[{i}] moved within {(at - roots[k]).magnitude:F1} m of {Who(k)}";
            }
        }
        if (byOwner[0] + byOwner[1] + byOwner[2] > 0)
            Now.Add($"{name}: {(byOwner[1] > 0 ? $"{byOwner[1]} of P1 " : "")}{(byOwner[2] > 0 ? $"{byOwner[2]} of P2 " : "")}{(byOwner[0] > 0 ? $"{byOwner[0]} other" : "")}".TrimEnd());
        if (near != null) { Now.Add(near); if (s.LiveLines < 300) { s.LiveLines++; s.Log.LogInfo($"step {s.Step}: {near}"); } }
    }

    static Vector3 WorldGeom(MujocoLib.mjModel_* m, MujocoLib.mjData_* d, int g)
    {
        var x = (double*)d->geom_xpos;
        return new Vector3((float)x[3 * g], (float)x[3 * g + 1], (float)x[3 * g + 2]);
    }
    static Vector3 WorldBody(MujocoLib.mjData_* d, int b)
    {
        var x = (double*)d->xpos;
        return new Vector3((float)x[3 * b], (float)x[3 * b + 1], (float)x[3 * b + 2]);
    }

    static void DiffInt(string name, int* p, int n)
    {
        if (p == null || n <= 0) return;
        if (!s.Snap.TryGetValue(name, out var old) || old.Length != n) { old = new double[n]; for (int i = 0; i < n; i++) old[i] = p[i]; s.Snap[name] = old; return; }
        int changed = 0;
        for (int i = 0; i < n; i++) if (old[i] != p[i]) { changed++; old[i] = p[i]; }
        if (changed > 0) Now.Add($"{name}: {changed} changed");
    }

    static (int n, double deepest) Contacts(MujocoLib.mjModel_* m, MujocoLib.mjData_* d, int k)
    {
        int stride = (sizeof(MujocoLib.mjContact_) + 7) & ~7;
        var con = (byte*)d->contact;
        var gb = (int*)m->geom_bodyid;
        int n = 0; double deepest = 0;
        if (con == null) return (0, 0);
        for (int i = 0; i < d->ncon; i++)
        {
            var c = (MujocoLib.mjContact_*)(con + (long)i * stride);
            bool mine = (c->geom1 >= 0 && c->geom1 < m->ngeom && Owner(gb[c->geom1]) == k) || (c->geom2 >= 0 && c->geom2 < m->ngeom && Owner(gb[c->geom2]) == k);
            if (!mine) continue;
            n++; if (c->dist < deepest) deepest = c->dist;
        }
        return (n, deepest);
    }

    static string Forces(MujocoLib.mjData_* d, MujocoLib.mjModel_* m, int k)
    {
        var xf = (double*)d->xfrc_applied; double fx = 0;
        for (int b = 0; b < m->nbody; b++)
            if (Owner(b) == k) for (int c = 0; c < 3; c++) fx += Math.Abs(xf[6 * b + c]);
        var qf = (double*)d->qfrc_applied; double fq = 0;
        var db = (int*)m->dof_bodyid;
        for (int i = 0; i < m->nv; i++) if (Owner(db[i]) == k) fq += Math.Abs(qf[i]);
        return fx == 0 && fq == 0 ? "no applied forces" : $"applied forces {fx:F0} N on bodies, {fq:F0} on dofs";
    }

    public static void Post()
    {
        try
        {
            if (s == null) return;
            if (Time.realtimeSinceStartup > s.End) { Stop("time's up"); return; }
            var scene = MjScene.Instance;
            if (scene == null) return;
            var m = scene.Model; var d = scene.Data;
            if (m == null || d == null) return;
            if ((IntPtr)m != s.Model) Init(m);
            s.Step++;

            // velocities
            var qvel = (double*)d->qvel;
            var dv = new double[2]; var speed = new double[2];
            for (int k = 0; k < 2; k++)
            {
                int a = s.RootDof[k];
                if (a < 0 || a + 3 > m->nv) { dv[k] = double.NaN; continue; }
                double vx = qvel[a], vy = qvel[a + 1], vz = qvel[a + 2];
                speed[k] = Math.Sqrt(vx * vx + vy * vy + vz * vz);
                if (s.HaveV)
                {
                    double ex = vx - s.LastV[3 * k], ey = vy - s.LastV[3 * k + 1], ez = vz - s.LastV[3 * k + 2];
                    dv[k] = Math.Sqrt(ex * ex + ey * ey + ez * ez);
                }
                s.LastV[3 * k] = vx; s.LastV[3 * k + 1] = vy; s.LastV[3 * k + 2] = vz;
            }
            bool had = s.HaveV;
            s.HaveV = true;

            // global changes
            if (d->time < s.LastTime - 1e-9) Now.Add($"clock went back {s.LastTime:F2} -> {d->time:F2}");
            s.LastTime = d->time;
            if (Time.timeScale != s.LastScale || Time.fixedDeltaTime != s.LastFixed)
            {
                if (s.Step > 1) { string t = $"time scale {s.LastScale} -> {Time.timeScale}, fixed step {s.LastFixed} -> {Time.fixedDeltaTime}"; Now.Add(t); if (s.LiveLines++ < 300) s.Log.LogInfo($"step {s.Step}: {t}"); }
                s.LastScale = Time.timeScale; s.LastFixed = Time.fixedDeltaTime;
            }
            int osz = sizeof(MujocoLib.mjOption_);
            var op = (byte*)&m->opt;
            if (s.Opt == null) { s.Opt = new byte[osz]; for (int i = 0; i < osz; i++) s.Opt[i] = op[i]; }
            else
            {
                bool ch = false;
                for (int i = 0; i < osz; i++) if (s.Opt[i] != op[i]) { ch = true; s.Opt[i] = op[i]; }
                if (ch) { string t = $"MuJoCo options changed: timestep {m->opt.timestep}, iterations {m->opt.iterations}, tolerance {m->opt.tolerance}, impratio {m->opt.impratio}, flags 0x{m->opt.disableflags:X}/0x{m->opt.enableflags:X}"; Now.Add(t); if (s.LiveLines++ < 300) s.Log.LogInfo($"step {s.Step}: {t}"); }
            }
            var eq = (byte*)d->eq_active;
            if (s.Eq == null || s.Eq.Length != m->neq) { s.Eq = new byte[m->neq]; for (int i = 0; i < m->neq; i++) s.Eq[i] = eq[i]; }
            else for (int i = 0; i < m->neq; i++) if (s.Eq[i] != eq[i]) { Now.Add($"eq {i} of {Who(Owner(BodyOf(m, "eq_data", i)))} {(eq[i] == 1 ? "on" : "off")}"); s.Eq[i] = eq[i]; }
            var mp = (double*)d->mocap_pos;
            if (s.Mocap == null || s.Mocap.Length != m->nmocap * 3) { s.Mocap = new double[m->nmocap * 3]; for (int i = 0; i < s.Mocap.Length; i++) s.Mocap[i] = mp[i]; }
            else for (int k = 0; k < m->nmocap; k++)
            {
                double dx = mp[3 * k] - s.Mocap[3 * k], dy = mp[3 * k + 1] - s.Mocap[3 * k + 1], dz = mp[3 * k + 2] - s.Mocap[3 * k + 2];
                double dd = dx * dx + dy * dy + dz * dz;
                if (dd > 0.25) Now.Add($"mocap {k} moved {Math.Sqrt(dd):F1} m");
                for (int i = 0; i < 3; i++) s.Mocap[3 * k + i] = mp[3 * k + i];
            }
            var roots = new[] { RootAt(d, m, 0), RootAt(d, m, 1) };
            Diff(m, d, "actuator_gainprm", (double*)m->actuator_gainprm, m->nu, 10, roots);
            Diff(m, d, "actuator_biasprm", (double*)m->actuator_biasprm, m->nu, 10, roots);
            Diff(m, d, "jnt_stiffness", (double*)m->jnt_stiffness, m->njnt, 1, roots);
            Diff(m, d, "dof_damping", (double*)m->dof_damping, m->nv, 1, roots);
            Diff(m, d, "geom_friction", (double*)m->geom_friction, m->ngeom, 3, roots);
            Diff(m, d, "geom_solref", (double*)m->geom_solref, m->ngeom, 2, roots);
            Diff(m, d, "geom_pos", (double*)m->geom_pos, m->ngeom, 3, roots);
            Diff(m, d, "body_pos", (double*)m->body_pos, m->nbody, 3, roots);
            Diff(m, d, "eq_data", (double*)m->eq_data, m->neq, 11, roots);
            Diff(m, d, "eq_solref", (double*)m->eq_solref, m->neq, 2, roots);
            DiffInt("geom_contype", (int*)m->geom_contype, m->ngeom);
            DiffInt("geom_conaffinity", (int*)m->geom_conaffinity, m->ngeom);

            // kicks
            for (int k = 0; k < 2; k++)
            {
                if (!had || double.IsNaN(dv[k])) continue;
                var q = s.Dv[k];
                q.Enqueue(dv[k]); while (q.Count > 6) q.Dequeue();
                if (s.Follow[k] > 0)
                {
                    s.FollowDv[k].Add($"{dv[1 - k]:F2}");
                    if (--s.Follow[k] == 0)
                    {
                        s.Log.LogInfo($"  after {Who(k)}'s kick at step {s.FollowFrom[k]}: {Who(1 - k)}'s velocity changes in the next 5 steps {string.Join(", ", s.FollowDv[k])} m/s");
                        s.FollowDv[k].Clear();
                    }
                }
                if (dv[k] < Kick) continue;
                bool merged = s.Step - s.LastKick[k] < 10;
                s.LastKick[k] = s.Step;
                if (merged || s.KickLines >= 200) continue;
                s.KickLines++;
                var c1 = Contacts(m, d, 0); var c2 = Contacts(m, d, 1);
                var sb = new StringBuilder();
                sb.Append($"step {s.Step} frame {Time.frameCount}: {Who(k)} kicked {dv[k]:F1} m/s (speed now {speed[k]:F1}); {Who(1 - k)} changed {string.Join(", ", s.Dv[1 - k].Select(x => x.ToString("F2")))} m/s over the last steps (speed {speed[1 - k]:F1}). ");
                sb.Append($"Contacts P1 {c1.n} (deepest {c1.deepest:F3}), P2 {c2.n} (deepest {c2.deepest:F3}); P1 {Forces(d, m, 0)}, P2 {Forces(d, m, 1)}; ncon {d->ncon}, nefc {d->nefc}, islands {d->nisland}.");
                for (int back = 0; back < 3; back++)
                {
                    var list = s.Ring[(s.RingAt + 3 - back) % 3];
                    if (list.Count > 0) sb.Append($" [{(back == 0 ? "this step" : back + " before")}: {string.Join("; ", list.Distinct().Take(12))}]");
                }
                s.Log.LogInfo(sb.ToString());
                s.Follow[k] = 5; s.FollowFrom[k] = s.Step; s.FollowDv[k].Clear();
            }
            s.RingAt = (s.RingAt + 1) % 3;
            Now.Clear();
        }
        catch (Exception e) { s?.Log.LogWarning("kickwatch: " + e); Stop("error"); }
    }

    static void Stop(string why)
    {
        if (s == null) return;
        try { s.Harmony.UnpatchSelf(); } catch { }
        s.Log.LogInfo($"stopped ({why}) after {s.Step} steps, {s.KickLines} kick lines");
        AppDomain.CurrentDomain.SetData("kickwatch.state", null);
        s = null;
    }

    public static void Run(StringBuilder o)
    {
        var old = AppDomain.CurrentDomain.GetData("kickwatch.state") as Func<string>;
        if (Mode == "read" || Mode == "off")
        {
            if (old == null) { o.AppendLine("not on"); return; }
            o.Append(old());
            return;
        }
        if (old != null) old();

        s = new St { Log = BepInEx.Logging.Logger.CreateLogSource("kickwatch"), End = Time.realtimeSinceStartup + Minutes * 60 };
        Type session = null, router = null;
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "JibbersSplitscreen") { session = a.GetType("JibbersSplitscreen.Session"); router = a.GetType("JibbersSplitscreen.InputRouter"); }
        const BindingFlags S = BindingFlags.NonPublic | BindingFlags.Static, I = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        s.Get = session.GetMethod("Get", S);
        var riderType = session.GetNestedType("Rider", BindingFlags.NonPublic);
        s.RootF = riderType.GetField("Root", I); s.RagdollF = riderType.GetField("Ragdoll", I);
        s.Current = (Func<int>)Delegate.CreateDelegate(typeof(Func<int>), router.GetProperty("Current", S).GetGetMethod(true));
        s.Harmony = new Harmony("probe.kickwatch");
        s.Harmony.Patch(AccessTools.Method(typeof(MjScene), "FixedUpdate"), postfix: new HarmonyMethod(typeof(Script), nameof(Post)));
        // Only the rider reset is hooked on the controller: patching all of RagdollController's methods crashed the game
        // (some share their code with methods the game calls without an object).
        var fek = typeof(RagdollController).GetMethod("fek", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        s.Harmony.Patch(fek, prefix: new HarmonyMethod(typeof(Script), nameof(Call)));
        var state = s;
        AppDomain.CurrentDomain.SetData("kickwatch.state", (Func<string>)(() =>
        {
            var sb = new StringBuilder();
            sb.AppendLine($"{state.Step} steps, {state.KickLines} kick lines; calls on a rider's controller by (method, owner, running rider):");
            foreach (var kv in state.Calls.OrderBy(x => x.Key.Item1).ThenBy(x => x.Key.Item2).ThenBy(x => x.Key.Item3))
                sb.AppendLine($"  {kv.Key.Item1} on {Who(kv.Key.Item2)} as {kv.Key.Item3}: {kv.Value}{(kv.Key.Item3 >= 0 && kv.Key.Item3 != kv.Key.Item2 ? "   <-- cross" : "")}");
            if (s == state) Stop("asked");
            return sb.ToString();
        }));
        o.AppendLine($"kickwatch on for {Minutes} min; see the BepInEx log (kickwatch)");
    }
}
