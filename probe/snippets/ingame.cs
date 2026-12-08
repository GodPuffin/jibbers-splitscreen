// In-map inspection: spawner, rider, camera, MuJoCo scene.
using System;
using System.Text;
using Il2CppInterop.Runtime;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        o.AppendLine("scene: " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name + " frame " + Time.frameCount);
        for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            o.AppendLine("  loaded scene: " + UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).name);

        foreach (var s in H.All<RagdollSpawner>()) { o.AppendLine("== RagdollSpawner " + H.Fmt(s)); H.Fields(o, s); }
        foreach (var s in H.AllAssets<PlayerSpawner>()) { o.AppendLine("== PlayerSpawner " + H.Fmt(s) + " activeInHierarchy=" + s.gameObject.activeInHierarchy); H.Fields(o, s); }
        foreach (var r in H.All<RagdollController>())
        {
            o.AppendLine("== RagdollController " + H.Fmt(r) + " pos=" + r.transform.position);
            var bodies = r.GetComponentsInChildren(Il2CppType.Of<Mujoco.MjBody>(), true);
            o.AppendLine("  MjBody children: " + bodies.Length);
            var comps = r.gameObject.GetComponents(Il2CppType.Of<Component>());
            foreach (var c in comps) o.AppendLine("  component on root: " + c.GetIl2CppType().FullName);
            var root = r.transform.root;
            o.AppendLine("  root: " + H.Path(root) + " childCount=" + root.childCount);
            for (int i = 0; i < root.childCount && i < 40; i++)
            {
                var ch = root.GetChild(i);
                o.AppendLine("    child " + ch.name + " active=" + ch.gameObject.activeSelf);
            }
            H.Fields(o, r);
        }
        foreach (var f in H.All<FollowCam>()) { o.AppendLine("== FollowCam " + H.Fmt(f)); H.Fields(o, f); }
        foreach (var c in H.All<Camera>())
            o.AppendLine("== Camera " + H.Fmt(c) + " enabled=" + c.enabled + " depth=" + c.depth + " rect=" + c.rect + " tex=" + H.Fmt(c.targetTexture) + " main=" + (Camera.main != null && Camera.main.Pointer == c.Pointer));

        var sc = Mujoco.MjScene.Instance;
        o.AppendLine("== MjScene " + H.Fmt(sc));
        H.Fields(o, sc);
        o.AppendLine("== MjScene methods");
        H.Methods(o, typeof(Mujoco.MjScene));
        o.AppendLine("== FollowCam methods");
        H.Methods(o, typeof(FollowCam));
    }
}
