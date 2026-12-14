// Reads the built plugin and lists the game's obfuscated names compiled into it, which each game update renames, and
// checks that such a rename can't break the base game. tools\names.ps1 compiles and runs it; mod\build.ps1 runs the
// check after each build.
//
// A compiled-in name the game no longer has makes .NET throw when it compiles the method that uses it, before any of
// that method's code runs: an "only in splitscreen" check at its top doesn't help, nor a try in it. So a Harmony patch,
// a class's static setup or the plugin's Load must not name one, directly or through a call outside a try: a patch that
// throws skips the game's own method in every game, a class whose setup throws is unusable from then on, and a Load that
// throws leaves the mod half installed. Such names belong in helper methods called inside a try. The check finds those
// entry points and follows their calls (outside catch blocks) through the plugin's own methods, including the static
// setup of the classes they use. Delegates aren't followed: Plugin.Run and friends call them inside a try.
//
// A name counts as obfuscated when it is 2-5 lowercase letters (fek, bdvf, yrc), on a type of the game's own assembly
// (Assembly-CSharp) or on one of that type's members; Known lists real names that look like that.
//
// Usage: Names <plugin.dll> [--check]. With --check it prints only the problems and exits with 1 when there are any.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;

// A type or member as the plugin refers to it: its readable text and the obfuscated game names in it.
sealed class Ref
{
    public string Text;
    public bool Game;
    public List<string> Obf = new List<string>();
    public Ref(string text, bool game = false) { Text = text; Game = game; }
    public Ref With(Ref inner) { Game |= inner.Game; foreach (var o in inner.Obf) if (!Obf.Contains(o)) Obf.Add(o); return this; }
}

sealed class Types : ISignatureTypeProvider<Ref, object>
{
    public static MetadataReader Md;
    static readonly Regex Obfuscated = new Regex("^[a-z]{2,5}$");
    // Real names of the game's that look obfuscated; add here if the check reports one.
    static readonly HashSet<string> Known = new HashSet<string>();
    public static bool IsObfuscated(string name) => Obfuscated.IsMatch(name) && !Known.Contains(name);

    public static Ref TypeRef(TypeReferenceHandle h)
    {
        var t = Md.GetTypeReference(h);
        string name = Md.GetString(t.Name), ns = Md.GetString(t.Namespace);
        Ref outer = null;
        bool game = false;
        if (t.ResolutionScope.Kind == HandleKind.TypeReference) { outer = TypeRef((TypeReferenceHandle)t.ResolutionScope); game = outer.Game; }
        else if (t.ResolutionScope.Kind == HandleKind.AssemblyReference)
            game = Md.GetString(Md.GetAssemblyReference((AssemblyReferenceHandle)t.ResolutionScope).Name) == "Assembly-CSharp";
        var r = new Ref((outer != null ? outer.Text + "." : ns.Length > 0 ? ns + "." : "") + name, game);
        if (outer != null) r.With(outer);
        var plain = name.Split('`')[0];
        if (game && IsObfuscated(plain)) r.Obf.Add(r.Text);
        return r;
    }

    public Ref GetArrayType(Ref e, ArrayShape s) => new Ref(e.Text + "[,]").With(e);
    public Ref GetByReferenceType(Ref e) => new Ref("ref " + e.Text).With(e);
    public Ref GetFunctionPointerType(MethodSignature<Ref> s) => new Ref("fnptr");
    public Ref GetGenericInstantiation(Ref g, ImmutableArray<Ref> a)
    {
        var r = new Ref(g.Text + "<" + string.Join(", ", a.Select(x => x.Text)) + ">").With(g);
        foreach (var x in a) r.With(x);
        return r;
    }
    public Ref GetGenericMethodParameter(object c, int i) => new Ref("!!" + i);
    public Ref GetGenericTypeParameter(object c, int i) => new Ref("!" + i);
    public Ref GetModifiedType(Ref m, Ref u, bool r) => u;
    public Ref GetPinnedType(Ref e) => e;
    public Ref GetPointerType(Ref e) => new Ref(e.Text + "*").With(e);
    public Ref GetPrimitiveType(PrimitiveTypeCode t) => new Ref(t.ToString());
    public Ref GetSZArrayType(Ref e) => new Ref(e.Text + "[]").With(e);
    public Ref GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte k) => new Ref(Program.Name(h));
    public Ref GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte k) => TypeRef(h);
    public Ref GetTypeFromSpecification(MetadataReader r, object c, TypeSpecificationHandle h, byte k) => r.GetTypeSpecification(h).DecodeSignature(this, c);
}

static class Program
{
    static MetadataReader md;
    static readonly Types types = new Types();

    internal static string Name(TypeDefinitionHandle h)
    {
        var t = md.GetTypeDefinition(h);
        var d = t.GetDeclaringType();
        return (d.IsNil ? "" : Name(d) + ".") + md.GetString(t.Name);
    }

    static string Name(MethodDefinitionHandle h)
    {
        var m = md.GetMethodDefinition(h);
        return Name(m.GetDeclaringType()) + "." + md.GetString(m.Name);
    }

    // What an IL token names; null for the plugin's own types and members, which keep their names.
    static Ref Describe(EntityHandle h)
    {
        switch (h.Kind)
        {
            case HandleKind.TypeReference: return Types.TypeRef((TypeReferenceHandle)h);
            case HandleKind.TypeSpecification: return md.GetTypeSpecification((TypeSpecificationHandle)h).DecodeSignature(types, null);
            case HandleKind.MemberReference:
                {
                    var m = md.GetMemberReference((MemberReferenceHandle)h);
                    var parent = m.Parent.Kind == HandleKind.TypeReference || m.Parent.Kind == HandleKind.TypeSpecification ? Describe((EntityHandle)m.Parent) : null;
                    if (parent == null) return null;
                    string name = md.GetString(m.Name);
                    var r = new Ref(parent.Text + "." + name, parent.Game).With(parent);
                    var plain = name.StartsWith("get_") || name.StartsWith("set_") ? name.Substring(4) : name;
                    if (parent.Game && Types.IsObfuscated(plain)) r.Obf.Add(parent.Text + "." + plain);
                    if (m.GetKind() == MemberReferenceKind.Method)
                    {
                        var sig = m.DecodeMethodSignature(types, null);
                        r.With(sig.ReturnType);
                        foreach (var p in sig.ParameterTypes) r.With(p);
                    }
                    else r.With(m.DecodeFieldSignature(types, null));
                    return r;
                }
            case HandleKind.MethodSpecification:
                {
                    var s = md.GetMethodSpecification((MethodSpecificationHandle)h);
                    var r = s.Method.Kind == HandleKind.MemberReference ? Describe(s.Method) : new Ref(Name((MethodDefinitionHandle)s.Method));
                    foreach (var a in s.DecodeSignature(types, null)) r?.With(a);
                    return r;
                }
            default: return null;
        }
    }

    sealed class Method
    {
        public string Name;
        public TypeDefinitionHandle Outer;
        public readonly SortedSet<string> Uses = new SortedSet<string>();
        public readonly List<(MethodDefinitionHandle callee, bool caught)> Calls = new List<(MethodDefinitionHandle, bool)>();
        public readonly List<string> Strings = new List<string>();
        public bool Patch, Setup, Load, Patches;
    }

    // The outermost class a type is nested in (a lambda's closure class is nested in the class it was written in).
    static TypeDefinitionHandle Outermost(TypeDefinitionHandle t)
    {
        for (var d = md.GetTypeDefinition(t).GetDeclaringType(); !d.IsNil; d = md.GetTypeDefinition(t).GetDeclaringType()) t = d;
        return t;
    }

    static int Main(string[] args)
    {
        if (args.Length < 1) { Console.Error.WriteLine("usage: Names <plugin.dll> [--check]"); return 2; }
        bool check = args.Contains("--check");
        var ops = new Dictionary<short, OpCode>();
        foreach (var f in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)) { var o = (OpCode)f.GetValue(null); ops[o.Value] = o; }

        using var pe = new PEReader(File.OpenRead(args[0]));
        md = pe.GetMetadataReader();
        Types.Md = md;

        var methods = new Dictionary<MethodDefinitionHandle, Method>();
        var cctors = new Dictionary<TypeDefinitionHandle, MethodDefinitionHandle>();
        var harmonyArgs = new HashSet<string> { "__instance", "__result", "__state", "__args", "__originalMethod", "__exception", "__runOriginal" };

        foreach (var th in md.TypeDefinitions)
            foreach (var mh in md.GetTypeDefinition(th).GetMethods())
                if (md.GetString(md.GetMethodDefinition(mh).Name) == ".cctor") cctors[th] = mh;

        foreach (var th in md.TypeDefinitions)
        {
            foreach (var mh in md.GetTypeDefinition(th).GetMethods())
            {
                var def = md.GetMethodDefinition(mh);
                var m = new Method { Name = Name(mh), Outer = Outermost(th) };
                methods[mh] = m;
                string name = md.GetString(def.Name);
                m.Setup = name == ".cctor";
                m.Load = name == "Load" && md.GetString(md.GetTypeDefinition(th).Name) == "Plugin";
                foreach (var ph in def.GetParameters())
                {
                    var pn = md.GetString(md.GetParameter(ph).Name);
                    if (harmonyArgs.Contains(pn) || Regex.IsMatch(pn, @"^__\d+$")) m.Patch = true;
                }
                var sig = def.DecodeSignature(types, null);
                foreach (var t in sig.ParameterTypes.Append(sig.ReturnType)) foreach (var o in t.Obf) m.Uses.Add(o);
                if (def.RelativeVirtualAddress == 0) continue;

                var body = pe.GetMethodBody(def.RelativeVirtualAddress);
                if (!body.LocalSignature.IsNil)
                    foreach (var t in md.GetStandaloneSignature(body.LocalSignature).DecodeLocalSignature(types, null)) foreach (var o in t.Obf) m.Uses.Add(o);
                var tries = body.ExceptionRegions.Where(r => r.Kind == ExceptionRegionKind.Catch || r.Kind == ExceptionRegionKind.Filter)
                    .Select(r => (r.TryOffset, r.TryOffset + r.TryLength)).ToList();
                bool Caught(int at) => tries.Any(t => at >= t.Item1 && at < t.Item2);

                var il = body.GetILReader();
                while (il.RemainingBytes > 0)
                {
                    int at = il.Offset;
                    short v = il.ReadByte();
                    if (v == 0xFE) v = (short)(0xFE00 | il.ReadByte());
                    var op = ops[v];
                    switch (op.OperandType)
                    {
                        case OperandType.InlineNone: break;
                        case OperandType.ShortInlineBrTarget: case OperandType.ShortInlineI: case OperandType.ShortInlineVar: il.ReadByte(); break;
                        case OperandType.InlineVar: il.ReadInt16(); break;
                        case OperandType.InlineI8: case OperandType.InlineR: il.ReadInt64(); break;
                        case OperandType.ShortInlineR: case OperandType.InlineI: case OperandType.InlineBrTarget: case OperandType.InlineSig: il.ReadInt32(); break;
                        case OperandType.InlineSwitch: { int n = il.ReadInt32(); for (int i = 0; i < n; i++) il.ReadInt32(); break; }
                        case OperandType.InlineString: m.Strings.Add(md.GetUserString(MetadataTokens.UserStringHandle(il.ReadInt32()))); break;
                        default:
                            {
                                var h = MetadataTokens.EntityHandle(il.ReadInt32());
                                bool call = op == OpCodes.Call || op == OpCodes.Callvirt || op == OpCodes.Newobj;
                                // A call to one of the plugin's methods; using a member of another of the plugin's
                                // classes first runs that class's static setup.
                                MethodDefinitionHandle own = default;
                                if (h.Kind == HandleKind.MethodDefinition) own = (MethodDefinitionHandle)h;
                                else if (h.Kind == HandleKind.MethodSpecification && md.GetMethodSpecification((MethodSpecificationHandle)h).Method.Kind == HandleKind.MethodDefinition)
                                    own = (MethodDefinitionHandle)md.GetMethodSpecification((MethodSpecificationHandle)h).Method;
                                TypeDefinitionHandle owner = default;
                                if (!own.IsNil) owner = md.GetMethodDefinition(own).GetDeclaringType();
                                else if (h.Kind == HandleKind.FieldDefinition) owner = md.GetFieldDefinition((FieldDefinitionHandle)h).GetDeclaringType();
                                if (!own.IsNil && call && op != OpCodes.Ldftn) m.Calls.Add((own, Caught(at)));
                                if (!owner.IsNil && owner != th && cctors.TryGetValue(owner, out var setup)) m.Calls.Add((setup, Caught(at)));
                                var r = Describe(h);
                                if (r == null) break;
                                if (r.Text.StartsWith("HarmonyLib.HarmonyMethod.") || r.Text == "HarmonyLib.Harmony.Patch") m.Patches = true;
                                foreach (var o in r.Obf) m.Uses.Add(o);
                                break;
                            }
                    }
                }
            }
        }
        // Patch methods are named by string (nameof) where they're installed: in a method that makes a HarmonyMethod or
        // patches, or calls one that does (a helper such as Hooks.Postfix). A string there that names a static method of
        // the same class marks that method as a patch.
        var installers = methods.Values.Where(m => m.Patches || m.Calls.Any(c => methods[c.callee].Patches)).ToList();
        foreach (var (h, m) in methods)
        {
            var def = md.GetMethodDefinition(h);
            if ((def.Attributes & MethodAttributes.Static) == 0) continue;
            string name = md.GetString(def.Name);
            if (installers.Any(i => i.Outer == m.Outer && i.Strings.Contains(name))) m.Patch = true;
        }

        // Why each method can throw on a renamed name before it catches anything (null: it can't).
        var why = new Dictionary<MethodDefinitionHandle, string>();
        string Why(MethodDefinitionHandle h, HashSet<MethodDefinitionHandle> seen)
        {
            if (why.TryGetValue(h, out var w)) return w;
            if (!seen.Add(h)) return null;
            var m = methods[h];
            string r = m.Uses.Count > 0 ? string.Join(", ", m.Uses) : null;
            if (r == null)
                foreach (var (callee, caught) in m.Calls)
                {
                    if (caught) continue;
                    var inner = Why(callee, seen);
                    if (inner != null) { r = methods[callee].Name + (inner.Contains(" -> ") || methods[callee].Uses.Count == 0 ? " -> " : ": ") + inner; break; }
                }
            why[h] = r;
            return r;
        }

        var problems = new List<string>();
        foreach (var (h, m) in methods.OrderBy(x => x.Value.Name))
        {
            if (!m.Patch && !m.Setup && !m.Load) continue;
            var w = Why(h, new HashSet<MethodDefinitionHandle>());
            if (w == null) continue;
            string kind = m.Patch ? "patch" : m.Setup ? "class setup" : "plugin load";
            problems.Add($"  {m.Name} ({kind}): {w}");
        }

        if (!check)
        {
            var byName = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
            foreach (var m in methods.Values)
                foreach (var u in m.Uses)
                {
                    if (!byName.TryGetValue(u, out var set)) byName[u] = set = new SortedSet<string>();
                    set.Add(m.Name);
                }
            Console.WriteLine($"Obfuscated game names compiled into {Path.GetFileName(args[0])} ({byName.Count}); a game update renames them:");
            foreach (var (n, users) in byName) Console.WriteLine($"  {n}: {string.Join(", ", users)}");
            Console.WriteLine();
        }
        if (!check)
        {
            var patches = methods.Values.Where(m => m.Patch).Select(m => m.Name).OrderBy(n => n).ToList();
            Console.WriteLine($"Checked {patches.Count} patches ({string.Join(", ", patches)}), {methods.Values.Count(m => m.Setup)} class setups and the plugin load.");
        }
        if (problems.Count == 0)
        {
            Console.WriteLine(check ? "game-update check: no patch, class setup or plugin load uses an obfuscated game name outside a try"
                : "No patch, class setup or plugin load uses one outside a try: a game update can't break the base game through them.");
            return 0;
        }
        Console.WriteLine("These use an obfuscated game name outside a try, so a game update that renames it breaks them in every game, splitscreen or not:");
        foreach (var p in problems) Console.WriteLine(p);
        Console.WriteLine("Move each name into a helper method that is called inside a try (see tools/Names.cs).");
        return check ? 1 : 0;
    }
}
