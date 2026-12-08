// Saves and restores MuJoCo joint state (qpos/qvel), keyed by the joint components, so it survives a scene rebuild:
// MuJoCo hands out new addresses, and without this every body snaps back to its initial pose.
//
// A joint is only read or written where the current model agrees with the component about where its state lives.
// Components that are not in the model (a rider that was just created, a disabled joint) keep MujocoId 0 and
// QposAddress -1, and writing through those would land on someone else's joint or outside the array.
using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Mujoco;
using UnityEngine;

namespace JibbersSplitscreen
{
    internal sealed unsafe class PhysicsState
    {
        // mjtJoint: free, ball, slide, hinge.
        static readonly int[] QposSize = { 7, 4, 1, 1 };
        static readonly int[] DofSize = { 6, 3, 1, 1 };

        MjBaseJoint[] joints = Array.Empty<MjBaseJoint>();
        Transform root;
        int[] types = Array.Empty<int>();
        bool[] has = Array.Empty<bool>();
        double[][] q = Array.Empty<double[]>(), v = Array.Empty<double[]>();

        public int Count => joints.Length;

        // Whether the last capture looks like a simulation and not an explosion: every value finite, no joint moving
        // faster than 10 km/s or 10,000 rad/s. MuJoCo wipes its whole state when it meets a bad value, so putting a
        // blown-up capture back makes it wipe again on the next step.
        public bool Sane { get; private set; } = true;
        const double MaxPosition = 1e6, MaxVelocity = 1e4;

        // The joints of one rider.
        public void Track(Transform root)
        {
            this.root = root;
            if (root == null) { Set(Array.Empty<MjBaseJoint>()); return; }
            var found = root.GetComponentsInChildren(Il2CppType.Of<MjBaseJoint>(), true);
            var list = new MjBaseJoint[found.Length];
            for (int i = 0; i < found.Length; i++) list[i] = found[i].Cast<MjBaseJoint>();
            Set(list);
        }

        // Every active joint in the scene, except those under `exclude`.
        public void TrackScene(Transform exclude)
        {
            root = null;
            var list = new List<MjBaseJoint>();
            foreach (var o in UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<MjBaseJoint>()))
            {
                var j = o.Cast<MjBaseJoint>();
                if (exclude != null && j.transform.IsChildOf(exclude)) continue;
                list.Add(j);
            }
            Set(list.ToArray());
        }

        void Set(MjBaseJoint[] list)
        {
            joints = list;
            types = new int[list.Length];
            has = new bool[list.Length];
            q = new double[list.Length][];
            v = new double[list.Length][];
        }

        static bool Scene(out MujocoLib.mjModel_* m, out MujocoLib.mjData_* d)
        {
            m = null; d = null;
            var scene = MjScene.Instance;
            if (scene == null) return false;
            m = scene.Model; d = scene.Data;
            return m != null && d != null;
        }

        // Where a joint's state lives in mjData right now; false if the joint is not part of the current model.
        static bool Locate(MujocoLib.mjModel_* m, MjBaseJoint j, out int type, out int qa, out int va)
        {
            type = -1; qa = va = -1;
            if (!Session.Alive(j)) return false;
            int id = j.MujocoId;
            if (id < 0 || id >= m->njnt) return false;
            type = ((int*)m->jnt_type)[id];
            if (type < 0 || type > 3) return false;
            qa = j.QposAddress; va = j.DofAddress;
            if (qa < 0 || qa != ((int*)m->jnt_qposadr)[id] || qa + QposSize[type] > m->nq) return false;
            if (va < 0 || va != ((int*)m->jnt_dofadr)[id] || va + DofSize[type] > m->nv) return false;
            return true;
        }

        // Where the first tracked free joint (the rider's root body) is, in Unity coordinates; null if it isn't bound.
        public Vector3? RootPosition()
        {
            if (!Scene(out var m, out var d)) return null;
            var qpos = (double*)d->qpos;
            foreach (var j in joints)
            {
                if (!Locate(m, j, out int t, out int qa, out _) || t != 0) continue;
                return new Vector3((float)qpos[qa], (float)qpos[qa + 2], (float)qpos[qa + 1]);
            }
            return null;
        }

        // Where the first tracked free joint goes when MuJoCo resets its state: the model's qpos0, which is where the
        // rider was when the scene was last built (the origin for player 1, where they joined for the others).
        public Vector3? RootHome()
        {
            if (!Scene(out var m, out _)) return null;
            var qpos0 = (double*)m->qpos0;
            foreach (var j in joints)
            {
                if (!Locate(m, j, out int t, out int qa, out _) || t != 0) continue;
                return new Vector3((float)qpos0[qa], (float)qpos0[qa + 2], (float)qpos0[qa + 1]);
            }
            return null;
        }

        // MuJoCo's simulation time, which a reset of its state sets back to 0; -1 without a scene.
        public static double SimulationTime() => Scene(out _, out var d) ? d->time : -1;

        // Recomputes the first half of a step (mj_step1 without its checks): positions, contacts, constraints, mass
        // matrix, velocities and their sensors, for the state as it is now. A rider's reset runs in MjScene's
        // ctrlCallback, between mj_step1 and mj_step2, so mj_resetData leaves step2 with zeros where step1's results
        // were: step2 integrates every rider from that, and the body transforms are synced from zero positions (the
        // map origin) for that step. Returns false without a scene.
        public static bool RecomputeStepOne()
        {
            if (!Scene(out var m, out var d)) return false;
            MujocoLib.mj_fwdPosition(m, d);
            MujocoLib.mj_sensorPos(m, d);
            MujocoLib.mj_energyPos(m, d);
            MujocoLib.mj_fwdVelocity(m, d);
            MujocoLib.mj_sensorVel(m, d);
            MujocoLib.mj_energyVel(m, d);
            return true;
        }

        // Whether a qpos index (dof false) or a dof index (dof true) belongs to one of the tracked joints.
        // The name of the tracked joint's object at a qpos index (dof false) or dof index (dof true), or null.
        public string JointAt(int index, bool dof)
        {
            if (!Scene(out var m, out _)) return null;
            foreach (var j in joints)
            {
                if (!Locate(m, j, out int t, out int qa, out int va)) continue;
                int start = dof ? va : qa, size = dof ? DofSize[t] : QposSize[t];
                if (index >= start && index < start + size) return $"{j.name} ({(t == 0 ? "free" : t == 1 ? "ball" : t == 2 ? "slide" : "hinge")}, +{index - start})";
            }
            return null;
        }

        public bool Owns(int index, bool dof)
        {
            if (!Scene(out var m, out _)) return false;
            foreach (var j in joints)
            {
                if (!Locate(m, j, out int t, out int qa, out int va)) continue;
                int start = dof ? va : qa, size = dof ? DofSize[t] : QposSize[t];
                if (index >= start && index < start + size) return true;
            }
            return false;
        }

        // MuJoCo's warning counter i (mjtWarning, 0-7): how often it was raised since the counters were last cleared,
        // and the info of the last time (the qpos or dof index for the bad-state warnings).
        public static bool Warning(int i, out int number, out int lastinfo)
        {
            number = lastinfo = 0;
            if (i < 0 || i > 7 || !Scene(out _, out var d)) return false;
            var w = &d->warning0 + i;
            number = w->number; lastinfo = w->lastinfo;
            return true;
        }

        // How many of the tracked joints are in the current model.
        public int BoundCount()
        {
            if (!Scene(out var m, out _)) return 0;
            int n = 0;
            foreach (var j in joints) if (Locate(m, j, out _, out _, out _)) n++;
            return n;
        }

        // Returns how many joints were saved.
        public int Capture()
        {
            if (!Scene(out var m, out var d)) return 0;
            var qpos = (double*)d->qpos; var qvel = (double*)d->qvel;
            int n = 0;
            bool sane = true;
            for (int i = 0; i < joints.Length; i++)
            {
                has[i] = false;
                if (!Locate(m, joints[i], out int t, out int qa, out int va)) continue;
                if (q[i] == null || q[i].Length != QposSize[t]) { q[i] = new double[QposSize[t]]; v[i] = new double[DofSize[t]]; }
                for (int k = 0; k < q[i].Length; k++)
                {
                    double x = q[i][k] = qpos[qa + k];
                    if (!(Math.Abs(x) < MaxPosition)) sane = false; // also NaN
                }
                for (int k = 0; k < v[i].Length; k++)
                {
                    double x = v[i][k] = qvel[va + k];
                    if (!(Math.Abs(x) < MaxVelocity)) sane = false;
                }
                types[i] = t;
                has[i] = true;
                n++;
            }
            Sane = sane;
            return n;
        }

        // Writes the last capture back at the joints' current addresses. Returns how many joints were restored.
        public int Restore()
        {
            if (!Scene(out var m, out var d)) return 0;
            var qpos = (double*)d->qpos; var qvel = (double*)d->qvel;
            int n = 0;
            for (int i = 0; i < joints.Length; i++)
            {
                if (!has[i] || !Locate(m, joints[i], out int t, out int qa, out int va) || t != types[i]) continue;
                for (int k = 0; k < q[i].Length; k++) qpos[qa + k] = q[i][k];
                for (int k = 0; k < v[i].Length; k++) qvel[va + k] = v[i][k];
                n++;
            }
            return n;
        }

        // ---------------------------------------------------------------- held across another rider's reset

        // A respawn runs mj_resetData, which wipes every rider: positions and velocities, but also the solver's warm
        // start, the applied forces (per dof, and per body: the ski friction step's requests) and the actuators'
        // controls and activations. Putting back only positions and velocities after the step left the other riders a
        // step at their qpos0 pose with those wiped; they got a kick on the next step. So the whole of a rider's state
        // is held right before another rider's reset and put back right after it, before the step goes on.
        // (index, value) pairs per mjData array; the model can't change between Hold and PutBack.
        readonly List<(int, double)> hq = new List<(int, double)>(), hv = new List<(int, double)>(), hw = new List<(int, double)>(),
            hf = new List<(int, double)>(), hx = new List<(int, double)>(), hc = new List<(int, double)>(), ha = new List<(int, double)>();
        int heldJoints;
        public bool Held { get; private set; }

        // Returns how many joints were held; nothing is held if the state looks blown up.
        public int Hold()
        {
            Held = false;
            heldJoints = 0;
            hq.Clear(); hv.Clear(); hw.Clear(); hf.Clear(); hx.Clear(); hc.Clear(); ha.Clear();
            if (!Scene(out var m, out var d)) return 0;
            var qpos = (double*)d->qpos; var qvel = (double*)d->qvel; var warm = (double*)d->qacc_warmstart;
            var qfrc = (double*)d->qfrc_applied; var xfrc = (double*)d->xfrc_applied; var ctrl = (double*)d->ctrl; var act = (double*)d->act;
            var bodies = new HashSet<int>();
            var ids = new HashSet<int>();
            bool sane = true;
            foreach (var j in joints)
            {
                if (!Locate(m, j, out int t, out int qa, out int va)) continue;
                for (int k = 0; k < QposSize[t]; k++)
                {
                    double x = qpos[qa + k];
                    if (!(Math.Abs(x) < MaxPosition)) sane = false;
                    hq.Add((qa + k, x));
                }
                for (int k = 0; k < DofSize[t]; k++)
                {
                    double x = qvel[va + k];
                    if (!(Math.Abs(x) < MaxVelocity)) sane = false;
                    hv.Add((va + k, x));
                    hw.Add((va + k, warm[va + k]));
                    hf.Add((va + k, qfrc[va + k]));
                }
                int id = j.MujocoId;
                ids.Add(id);
                int body = ((int*)m->jnt_bodyid)[id];
                if (body > 0 && body < m->nbody) bodies.Add(body);
                heldJoints++;
            }
            if (!sane || heldJoints == 0) { heldJoints = 0; return 0; }
            foreach (int b in bodies) for (int k = 0; k < 6; k++) hx.Add((b * 6 + k, xfrc[b * 6 + k]));
            var trntype = (int*)m->actuator_trntype; var trnid = (int*)m->actuator_trnid;
            var actadr = (int*)m->actuator_actadr; var actnum = (int*)m->actuator_actnum;
            for (int a = 0; a < m->nu; a++)
            {
                // Joint transmissions (mjTRN_JOINT, mjTRN_JOINTINPARENT) on one of this rider's joints.
                if (trntype[a] > 1 || !ids.Contains(trnid[2 * a])) continue;
                hc.Add((a, ctrl[a]));
                if (actadr[a] < 0) continue;
                for (int k = 0; k < actnum[a]; k++) if (actadr[a] + k < m->na) ha.Add((actadr[a] + k, act[actadr[a] + k]));
            }
            Held = true;
            return heldJoints;
        }

        // Writes the held state back. Returns how many joints it covered (0 if nothing was held).
        public int PutBack()
        {
            if (!Held) return 0;
            Held = false;
            if (!Scene(out var m, out var d)) return 0;
            Write((double*)d->qpos, m->nq, hq);
            Write((double*)d->qvel, m->nv, hv);
            Write((double*)d->qacc_warmstart, m->nv, hw);
            Write((double*)d->qfrc_applied, m->nv, hf);
            Write((double*)d->xfrc_applied, m->nbody * 6, hx);
            Write((double*)d->ctrl, m->nu, hc);
            Write((double*)d->act, m->na, ha);
            return heldJoints;
        }

        static void Write(double* array, long size, List<(int, double)> values)
        {
            if (array == null) return;
            foreach (var (i, x) in values) if (i >= 0 && i < size) array[i] = x;
        }

        // ---------------------------------------------------------------- welds and mocap bodies

        // mj_resetData also puts back the model's defaults for which equality constraints are on and where the mocap
        // bodies are. The game turns each rider's hand-to-forearm welds off while riding (on by default); a reset turned
        // them on again while the rider kept its own pose, and the hands snapped to the forearms ("bad qacc", the rider
        // blew up). The mocap bodies are the grab anchors (scene objects, not under a rider), which a reset moved
        // hundreds of metres.

        // The MuJoCo bodies of this rider: those of its joints and every body under its root.
        public HashSet<int> BodyIds()
        {
            var ids = new HashSet<int>();
            if (!Scene(out var m, out _)) return ids;
            foreach (var j in joints)
                if (Locate(m, j, out _, out _, out _)) ids.Add(((int*)m->jnt_bodyid)[j.MujocoId]);
            if (root != null && Session.Alive(root))
                foreach (var c in root.GetComponentsInChildren(Il2CppType.Of<MjBaseBody>(), true))
                {
                    int id = c.Cast<MjBaseBody>().MujocoId;
                    if (id > 0 && id < m->nbody) ids.Add(id);
                }
            ids.Remove(0);
            return ids;
        }

        public static byte[] CaptureWelds()
        {
            if (!Scene(out var m, out var d) || m->neq <= 0) return null;
            var saved = new byte[m->neq];
            var active = (byte*)d->eq_active;
            for (int i = 0; i < saved.Length; i++) saved[i] = active[i];
            return saved;
        }

        // Puts back the saved on/off state of the equality constraints whose bodies are all in `bodies` (inside true),
        // or none of them (inside false); the world body doesn't count. Returns how many changed.
        public static int RestoreWelds(byte[] saved, HashSet<int> bodies, bool inside)
        {
            if (saved == null || !Scene(out var m, out var d) || saved.Length != m->neq) return 0;
            var active = (byte*)d->eq_active;
            var type = (int*)m->eq_type; var objtype = (int*)m->eq_objtype;
            var o1 = (int*)m->eq_obj1id; var o2 = (int*)m->eq_obj2id;
            var jbody = (int*)m->jnt_bodyid; var sbody = (int*)m->site_bodyid;
            int changed = 0;
            for (int i = 0; i < saved.Length; i++)
            {
                if (active[i] == saved[i]) continue;
                int b1, b2;
                // mjEQ_CONNECT 0 and WELD 1 name bodies (mjOBJ_BODY 1) or sites (mjOBJ_SITE 6); mjEQ_JOINT 2 names joints.
                if (type[i] == 2) { b1 = jbody[o1[i]]; b2 = o2[i] >= 0 ? jbody[o2[i]] : 0; }
                else if (type[i] <= 1 && objtype[i] == 1) { b1 = o1[i]; b2 = o2[i]; }
                else if (type[i] <= 1 && objtype[i] == 6) { b1 = sbody[o1[i]]; b2 = sbody[o2[i]]; }
                else continue;
                bool in1 = b1 == 0 || bodies.Contains(b1), in2 = b2 == 0 || bodies.Contains(b2);
                bool any = b1 != 0 && bodies.Contains(b1) || b2 != 0 && bodies.Contains(b2);
                if (inside ? !(in1 && in2 && any) : any) continue;
                active[i] = saved[i];
                changed++;
            }
            return changed;
        }

        public static double[] CaptureMocap()
        {
            if (!Scene(out var m, out var d) || m->nmocap <= 0) return null;
            int n = m->nmocap;
            var saved = new double[n * 7];
            var pos = (double*)d->mocap_pos; var quat = (double*)d->mocap_quat;
            for (int i = 0; i < n * 3; i++) saved[i] = pos[i];
            for (int i = 0; i < n * 4; i++) saved[n * 3 + i] = quat[i];
            return saved;
        }

        // Where a saved mocap body was, in Unity coordinates.
        public static Vector3 MocapAt(double[] saved, int k) => new Vector3((float)saved[3 * k], (float)saved[3 * k + 2], (float)saved[3 * k + 1]);

        // Puts back the saved mocap bodies, except those `skip` says to leave. Returns how many it moved more than 1 cm.
        public static int RestoreMocap(double[] saved, Func<int, bool> skip)
        {
            if (saved == null || !Scene(out var m, out var d) || saved.Length != m->nmocap * 7) return 0;
            int n = m->nmocap, moved = 0;
            var pos = (double*)d->mocap_pos; var quat = (double*)d->mocap_quat;
            for (int k = 0; k < n; k++)
            {
                if (skip(k)) continue;
                double dx = pos[3 * k] - saved[3 * k], dy = pos[3 * k + 1] - saved[3 * k + 1], dz = pos[3 * k + 2] - saved[3 * k + 2];
                if (dx * dx + dy * dy + dz * dz > 1e-4) moved++;
                for (int i = 0; i < 3; i++) pos[3 * k + i] = saved[3 * k + i];
                for (int i = 0; i < 4; i++) quat[4 * k + i] = saved[n * 3 + 4 * k + i];
            }
            return moved;
        }

        // Moves the tracked bodies by a Unity-space offset: every free joint (body, skis, poles) shifts, the rest is relative.
        public void Shift(Vector3 offset)
        {
            if (!Scene(out var m, out var d)) return;
            var qpos = (double*)d->qpos;
            foreach (var j in joints)
            {
                if (!Locate(m, j, out int t, out int qa, out _) || t != 0) continue;
                // Unity (x, y, z) is MuJoCo (x, z, y).
                qpos[qa] += offset.x; qpos[qa + 1] += offset.z; qpos[qa + 2] += offset.y;
            }
        }
    }
}
