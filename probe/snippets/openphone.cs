// Opens player 1's phone (pause) menu the way the game's pause does: PhoneMenu's PauseEvent handler (qao in build
// 27195833), with an empty PauseEvent. Lists the active buttons afterwards.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Runtime;
using SplitProbe;
using UnityEngine;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var t = typeof(PauseEvent);
        o.AppendLine($"PauseEvent value type {t.IsValueType}; fields: " + string.Join(", ", t.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly).Select(p => p.PropertyType.Name + " " + p.Name)));
        var phone = UnityEngine.Object.FindObjectsOfType(Il2CppType.Of<PhoneMenu>(), true).Select(x => x.Cast<PhoneMenu>()).FirstOrDefault();
        if (phone == null) { o.AppendLine("no PhoneMenu"); return; }
        var ev = Activator.CreateInstance(t);
        typeof(PhoneMenu).GetMethod("qao", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(phone, new[] { ev });
        o.AppendLine("raised the phone's pause handler");
    }
}
