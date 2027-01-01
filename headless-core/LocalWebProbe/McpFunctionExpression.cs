using Confectory.Headless.Legacy;
using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

// A single return over declared scalar or flat value inputs. Neither an eval service
// nor a source file writer. Retain the existing compiler and body target.
internal sealed record McpFunctionExpression(WorkerSourceProof Proof,FunctionSignature Signature)
{
    internal const string Kind="return-expression-v1";
    internal object Spec()=>new{kind=Kind,Proof.Function,Proof.ContractHash,Proof.ImplementationHash,
        inputs=Signature.Args,result=Signature.Return,maxCharacters=512,
        expression="C# int/bool inputs, decimal int or true/false, (), + - * < <= > >= == != ! && || ?: only. No calls or statements."};

    internal bool Accepts(string body)=>Accepts(Signature,body);
    internal static bool Accepts(FunctionSignature Signature,string body)
    {
        if(body.Length>520||body.Any(c=>c>127||char.IsControl(c)&&c is not ('\t' or '\n' or '\r'))||
            body.IndexOfAny(['#','/','\\','"','\''])>=0||
            SyntaxFactory.ParseStatement(body,consumeFullText:true) is not ReturnStatementSyntax {Expression:{} value} statement||
            statement.ContainsDiagnostics||statement.DescendantTrivia().Any(t=>!t.IsKind(SyntaxKind.WhitespaceTrivia)&&!t.IsKind(SyntaxKind.EndOfLineTrivia)))return false;
        int budget=64;
        string? TypeOf(ExpressionSyntax e,int depth)
        {
            if(--budget<0||depth>12)return null;
            string? Child(ExpressionSyntax n)=>TypeOf(n,depth+1);
            switch(e)
            {
                // No computed sizes, calls, nested arrays or type inference.
                // The expression budget also covers each initializer element.
                case ArrayCreationExpressionSyntax arrayValue when ValueArrayContract.Supports(Signature.Return)&&
                    arrayValue.Type.ElementType is PredefinedTypeSyntax element&&element.Keyword.Text==Signature.Return[..^2]&&
                    arrayValue.Type.RankSpecifiers is [var rank]&&rank.Sizes is [OmittedArraySizeExpressionSyntax]&&
                    arrayValue.Initializer is {} init&&init.IsKind(SyntaxKind.ArrayInitializerExpression)&&
                    init.Expressions.Count<=ValueArrayContract.Limit&&init.Expressions.All(item=>Child(item)==element.Keyword.Text):
                    return Signature.Return;
                case MemberAccessExpressionSyntax member when member.IsKind(SyntaxKind.SimpleMemberAccessExpression)&&
                    member.Name.Identifier.Text=="Length"&&Child(member.Expression) is {} sequence&&
                    (ValueArrayContract.Supports(sequence)||sequence=="string"&&member.Expression is ElementAccessExpressionSyntax):
                    return "int";
                case ElementAccessExpressionSyntax access when access.Expression is IdentifierNameSyntax array&&
                    Child(array) is {} declared&&ValueArrayContract.Supports(declared)&&
                    access.ArgumentList.Arguments is [var index]&&index.NameColon==null&&index.RefKindKeyword.RawKind==0&&
                    index.Expression is LiteralExpressionSyntax literal&&Child(literal)=="int"&&
                    literal.Token.Value is int position&&position>=0&&position<ValueArrayContract.Limit:
                    return declared[..^2];
                case IdentifierNameSyntax id:return Signature.Args.FirstOrDefault(a=>a.Name==id.Identifier.Text)?.Type;
                case LiteralExpressionSyntax n when n.Token.Value is int&&n.Token.Text.All(char.IsAsciiDigit):return "int";
                case LiteralExpressionSyntax b when b.IsKind(SyntaxKind.TrueLiteralExpression)||b.IsKind(SyntaxKind.FalseLiteralExpression):return "bool";
                case ParenthesizedExpressionSyntax p:return Child(p.Expression);
                case PrefixUnaryExpressionSyntax u:
                    return (u.OperatorToken.Text,Child(u.Operand)) switch{("!","bool")=>"bool",("-","int")=>"int",_=>null};
                case BinaryExpressionSyntax b:
                    var type=Child(b.Left);
                    if(type is null||ValueArrayContract.Supports(type)||type!=Child(b.Right))return null;
                    return b.OperatorToken.Text switch{
                        "+" or "-" or "*" when type=="int"=>"int",
                        "<" or "<=" or ">" or ">=" when type=="int"=>"bool",
                        "&&" or "||" when type=="bool"=>"bool",
                        "==" or "!="=>"bool",_=>null};
                case ConditionalExpressionSyntax c when Child(c.Condition)=="bool":
                    var branch=Child(c.WhenTrue);
                    return branch==Child(c.WhenFalse)?branch:null;
                default:return null;
            }
        }
        return TypeOf(value,0)==Signature.Return;
    }
    internal string Body(JsonElement request)
    {
        if(request.ValueKind!=JsonValueKind.Object||request.EnumerateObject().Count()!=5||
            !request.TryGetProperty("kind",out var kind)||kind.GetString()!=Kind||
            !request.TryGetProperty("function",out var fn)||fn.GetString()!=Proof.Function||
            !request.TryGetProperty("contractHash",out var contract)||contract.GetString()!=Proof.ContractHash||
            !request.TryGetProperty("implementationHash",out var impl)||impl.GetString()!=Proof.ImplementationHash||
            !request.TryGetProperty("expression",out var expr)||expr.GetString() is not {Length:>0 and <=512} text||
            text.Any(char.IsControl)||!Accepts("return "+text+";"))
            throw new InvalidOperationException("Expected one typed return expression for the exact inspected function");
        return "return "+text+";";
    }
}

internal sealed partial class TargetCollaborationProbe
{
    McpFunctionExpression? McpExpression(RevisionTarget t)
    {
        if(!McpAvailable||journal.IsUncertain||t.FieldId!="body:common"||
            publicProjection?.Expression(t) is not {} rule)return null;
        var role=McpRole();
        bool Visible(string id)=>role.Read.Contains(id)&&CatalogContains(id)&&semantic?.Retired(id)!=true;
        if(!Visible(rule.Proof.Function)||!McpTargetVisible(role,t)||!MayWrite(new Session("",role),t)||
            Basis(t).Length!=0||Affected(t).Length!=0||catalog.Document(t.ObjectId,Visible) is not {} doc||
            doc.Provider!=t.ObjectId||doc.Implementation!=t.ObjectId||doc.Function!=rule.Proof.Function||
            doc.Signature!=rule.Signature.Format()||doc.Variants is not [{Target:"common"}]||
            targetBodies?.Slots(t.ObjectId,journal).Any(slot=>journal.Contains(slot.Target))==true)return null;
        return rule;
    }
}
