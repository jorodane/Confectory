using Confectory.Core;
using System.Text.Json.Nodes;

internal static partial class FunctionArgumentNames
{
 public static string EditSignature(string text,JsonObject signature,Func<Element,string> format)
 {
  var function=new Parser(text,"<standalone-function-signature>").ParseElement();
  if(function.Kind!="function")throw new ArgumentException("Function declaration required");
  var names=Read(function);
  DeclarationAuthoring.Apply(function,new JsonObject{["action"]="signature",["value"]=signature.DeepClone()});
  // The legacy signature request has no explicit label correspondence. Keep
  // every existing label valid, or refuse before touching shared drafts.
  Set(function,names);
  return format(function);
 }
}
