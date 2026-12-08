// What PhoneMenu.qan (the phone's Back To Menu click, build 27195833) calls, one level down for calls into game types.
using System;
using System.Linq;
using System.Reflection;
using System.Text;
using Il2CppInterop.Common.XrefScans;
using Il2CppInterop.Runtime.XrefScans;

public static class Script
{
    static string Name(MethodBase c) => c.DeclaringType?.FullName + "." + c.Name + "(" + string.Join(",", c.GetParameters().Select(p => p.ParameterType.Name)) + ")";

    static void Calls(StringBuilder o, MethodBase m, int depth)
    {
        try
        {
            foreach (var x in XrefScanner.XrefScan(m))
            {
                if (x.Type != XrefType.Method) continue;
                var c = x.TryResolve();
                if (c == null) continue;
                o.AppendLine(new string(' ', 3 + depth * 3) + Name(c));
                if (depth == 0 && c.DeclaringType != null && c.DeclaringType.Assembly == typeof(PhoneMenu).Assembly) Calls(o, c, 1);
            }
        }
        catch (Exception e) { o.AppendLine("   error " + e.Message); }
    }

    public static void Run(StringBuilder o)
    {
        var m = typeof(PhoneMenu).GetMethod("qan", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        o.AppendLine("calls from PhoneMenu.qan:");
        Calls(o, m, 0);
    }
}
