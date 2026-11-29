using System.Text;
using System.Text.RegularExpressions;

namespace Confectory.Headless.Core;

// Like the existing Generation.Symbol, name generated types from the stable
// qualified declaration identity. The new namespace/profile is intentionally
// distinct from the existing ABI.
public static class NominalSource
{
    public static string TypeName(string id) => "Confectory.Headless.Nominal.E" +
        RoslynCompiler.Hash(Encoding.UTF8.GetBytes(CheckedId(id)))[..24];

    public static string FunctionTypeName(string id) => "Confectory.Headless.Functions.E" +
        RoslynCompiler.Hash(Encoding.UTF8.GetBytes(CheckedId(id)))[..24];

    private static string CheckedId(string id) { QualifiedId.Check(id); return id; }

    internal static bool Primitive(string type) => type is "bool" or "int" or "long" or "float" or "double" or "string";
    internal static string ClrType(string type, bool allowVoid = false) =>
        Primitive(type) || allowVoid && type == "void" ? type : "global::" + TypeName(type);

    internal static string Member(string name)
    {
        if (!Regex.IsMatch(name, @"^[A-Za-z_][A-Za-z0-9_]*$")) throw new ArgumentException("Invalid member name");
        return "@" + name;
    }

    internal static IEnumerable<string> References(NominalDeclaration declaration) =>
        declaration.Methods.SelectMany(method => method.Parameters.Select(p => p.Type).Append(method.ReturnType))
            .Where(type => !Primitive(type) && type != "void").Distinct(StringComparer.Ordinal);

    internal static void Validate(NominalDeclaration declaration)
    {
        QualifiedId.Check(declaration.Id);
        static void Unique(IEnumerable<string> names)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string name in names)
                if (!seen.Add(Member(name))) throw new ArgumentException("Duplicate nominal member");
        }
        switch (declaration.Kind)
        {
            case "information" when declaration.Members.Length == 0 && declaration.Methods.Length == 0:
                Unique(declaration.Fields.Select(field => field.Name));
                if (declaration.Fields.Any(field => !Primitive(field.Type)))
                    throw new ArgumentException("Only flat primitive information fields are supported");
                break;
            case "kind" when declaration.Fields.Length == 0 && declaration.Methods.Length == 0:
                Unique(declaration.Members.Select(member => member.Name));
                break;
            case "module" when declaration.Fields.Length == 0 && declaration.Members.Length == 0:
                Unique(declaration.Methods.Select(method => method.Name));
                foreach (var method in declaration.Methods)
                {
                    _ = ClrType(method.ReturnType, true);
                    Unique(method.Parameters.Select(p => p.Name));
                    foreach (var parameter in method.Parameters) _ = ClrType(parameter.Type);
                }
                break;
            default: throw new ArgumentException("Unsupported nominal declaration shape");
        }
    }

    internal static string Generate(NominalDeclaration declaration)
    {
        Validate(declaration);
        string name = TypeName(declaration.Id).Split('.').Last();
        var source = new StringBuilder("namespace Confectory.Headless.Nominal {\n");
        switch (declaration.Kind)
        {
            case "information":
                source.AppendLine($"public struct {name} {{");
                foreach (var field in declaration.Fields)
                    source.AppendLine($"public {ClrType(field.Type)} {Member(field.Name)};");
                break;
            case "kind":
                source.AppendLine($"public enum {name} : long {{");
                foreach (var member in declaration.Members)
                    source.AppendLine($"{Member(member.Name)} = {member.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)},");
                break;
            case "module":
                source.AppendLine($"public interface {name} {{");
                foreach (var method in declaration.Methods)
                    source.AppendLine($"{ClrType(method.ReturnType, true)} {Member(method.Name)}({string.Join(", ", method.Parameters.Select(p => ClrType(p.Type) + " " + Member(p.Name)))});");
                break;
        }
        return source.AppendLine("}}").ToString();
    }
}
