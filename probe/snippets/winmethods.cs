// Methods of UIWindow, SimpleWindow and PhoneMenu (declared only), with parameter types, and PhoneMenu.qan's IL2CPP size.
using System;
using System.Linq;
using System.Reflection;
using System.Text;

public static class Script
{
    public static void Run(StringBuilder o)
    {
        foreach (var t in new[] { typeof(UIWindow), typeof(SimpleWindow), typeof(PhoneMenu) })
        {
            o.AppendLine(t.FullName + " : " + t.BaseType?.Name);
            foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (m.Name.StartsWith("get_") || m.Name.StartsWith("set_")) continue;
                o.AppendLine($"  {m.ReturnType.Name} {m.Name}({string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name))})");
            }
            foreach (var p in t.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
                o.AppendLine($"  prop {p.PropertyType.Name} {p.Name}");
        }
    }
}
