// Signatures of the input helper bxo's static methods.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using SplitProbe;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        var t = typeof(RagdollController).Assembly.GetType("bxo");
        foreach (var m in t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            if (!m.IsSpecialName) o.AppendLine($"{m.ReturnType.Name} {m.Name}({string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name))})");
    }
}
