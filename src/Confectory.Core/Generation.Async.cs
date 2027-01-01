using System.Text;

namespace Confectory.Core;

public static partial class Generation
{
    public static string ImportInterface(Element function) => BlueprintAsync.Has(function) ? BlueprintAsync.Interface(function.Id) : Interface(function.Id);
    private static string RejectSynchronousEntry(Element function) => function.Signature!.Return + " " + Interface(function.Id) + ".Invoke(" + Parameters(function.Signature) + ") => throw new global::System.InvalidOperationException(\"Async function: explicitly convert the caller and await InvokeAsync.\");";
    private static string AsyncImplementationSource(Element e, Element feature, string body, string path, string members, IReadOnlySet<string>? asyncImports)
    {
        bool cooperative=BlueprintAsync.Cooperative(feature);
        var sig=feature.Signature!;
        string parameters=BlueprintAsync.InputParameters(sig);
        string compatibility=cooperative?"public global::System.Threading.Tasks.Task<"+BlueprintAsync.Result(feature)+"> InvokeAsync("+parameters+") => InvokeAsync("+BlueprintAsync.WithArgument("global::System.Threading.CancellationToken.None",BlueprintAsync.InputArguments(sig))+");":"";
        if(cooperative)parameters=BlueprintAsync.WithToken(parameters);
        string imports = string.Join("\n", e.Imports.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => "        " + (asyncImports?.Contains(p.Value.Id) == true ? BlueprintAsync.Interface(p.Value.Id) : Interface(p.Value.Id)) + " " + p.Key + " { get; }"));
        string quoted = System.Text.Json.JsonSerializer.Serialize(path, JsonData.Options);
        return $$"""
            // Generated explicit async implementation boundary for {{e.Id}}; {{Abi}}
            using System;
            namespace Confectory.Implementations.{{Symbol(PackPaths.Namespace(e.Id))}}
            {
                public sealed class {{Symbol(e.Id)}} : {{(cooperative?BlueprintAsync.CancelInterface(feature.Id):BlueprintAsync.Interface(feature.Id))}}
                {
                    public interface IImports
                    {
            {{imports}}
                    }
                    private readonly IImports calls;
                    public {{Symbol(e.Id)}}(IImports calls) { this.calls = calls; }
                    {{RejectSynchronousEntry(feature)}}
                    {{compatibility}}
                    #pragma warning disable CS1998
                    public async global::System.Threading.Tasks.Task<{{BlueprintAsync.Result(feature)}}> InvokeAsync({{parameters}})
                    {
            #line 1 {{quoted}}
            {{body}}
            #line default
                    }
                    #pragma warning restore CS1998
            {{members}}
                }
            }
            """ + "\n";
    }
    private static void AsyncBinding(StringBuilder lines, Element function, string name, string implementation, Element original, bool scoped)
    {
        bool cooperative=BlueprintAsync.Cooperative(function);
        string contract=cooperative?BlueprintAsync.CancelInterface(function.Id):BlueprintAsync.Interface(function.Id);
        lines.AppendLine("internal sealed class " + name + " : " + contract); lines.AppendLine("{");
        if(scoped) RunConstructor(lines, name);
        string parameter = scoped ? "this.__cfRun" : "";
        lines.AppendLine("    " + RejectSynchronousEntry(function));
        if(original.Id!=function.Id){
            // Only the linker adapts the nominal result container. Preserve
            // the exact frame token and let cancellation/faults propagate.
            var sig=function.Signature!;
            string variable="__completed";
            while(sig.Args.Any(a=>a.Name==variable))variable+="_";
            var members=sig.Args.Where(a=>a.IsOut).Select(a=>a.Name).ToList();
            if(sig.Return!="void")members.Add(BlueprintAsync.ReturnName(sig));
            var values=string.Join(", ",members.Select(field=>field+" = "+variable+"."+field));
            string method="public "+ "global::System.Threading.Tasks.Task<"+BlueprintAsync.Result(function)+"> InvokeAsync(";
            string parameters=BlueprintAsync.InputParameters(sig),args=BlueprintAsync.InputArguments(sig);
            if(cooperative){
                lines.AppendLine(method+parameters+") => InvokeAsync("+BlueprintAsync.WithArgument("global::System.Threading.CancellationToken.None",args)+");");
                parameters=BlueprintAsync.WithToken(parameters);
                args=BlueprintAsync.WithArgument(BlueprintAsync.Token,args);
            }
            var target=cooperative?BlueprintAsync.CancelInterface(original.Id):BlueprintAsync.Interface(original.Id);
            lines.AppendLine("public async global::System.Threading.Tasks.Task<"+BlueprintAsync.Result(function)+"> InvokeAsync("+parameters+") {");
            lines.AppendLine("var "+variable+" = await (("+target+")new "+implementation+"(new "+name+"Imports("+parameter+"))).InvokeAsync("+args+").ConfigureAwait(false);");
            lines.AppendLine("return new "+BlueprintAsync.Result(function)+" { "+values+" }; } }");
            return;
        }
        lines.AppendLine("    public global::System.Threading.Tasks.Task<" + BlueprintAsync.Result(function) + "> InvokeAsync(" + BlueprintAsync.InputParameters(function.Signature!) + ") => ((" + BlueprintAsync.Interface(function.Id) + ")new " + implementation + "(new " + name + "Imports(" + parameter + "))).InvokeAsync(" + BlueprintAsync.InputArguments(function.Signature!) + ");");
        if(cooperative)lines.AppendLine("    public global::System.Threading.Tasks.Task<"+BlueprintAsync.Result(function)+"> InvokeAsync("+BlueprintAsync.WithToken(BlueprintAsync.InputParameters(function.Signature!))+") => (("+contract+")new "+implementation+"(new "+name+"Imports("+parameter+"))).InvokeAsync("+BlueprintAsync.WithArgument(BlueprintAsync.Token,BlueprintAsync.InputArguments(function.Signature!))+");");
        lines.AppendLine("}");
    }
}
