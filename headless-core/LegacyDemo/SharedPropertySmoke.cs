using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Legacy;

internal static class SharedPropertySmoke
{
    const string N="Shared.Property::", M="Confectory.ObjectModel::";
    static JsonObject Sig(string type,params Parameter[] args)=>FeatureBlueprint.SignatureDocument(new(args.ToList(),type));
    static JsonObject Bind(string key,string value)=>new(){[key]=value};
    static JsonObject Edge(string from,string to,string port="next")=>new(){["from"]=from,["to"]=to,["port"]=port};
    static JsonObject Graph(string entry,JsonArray nodes,JsonArray edges,JsonObject exits)=>new()
    {["schema"]=1,["profile"]=FeatureBlueprint.PropertySetProfile,["entry"]=entry,["nodes"]=nodes,["edges"]=edges,["exits"]=exits};
    static JsonObject Call(string id,string fn,JsonObject signature,JsonObject args,string control="next")=>new()
    {["id"]=id,["kind"]="call",["control"]=control,["intent"]="Call "+fn,["feature"]=N+fn,["signature"]=signature,["arguments"]=args};
    public static void Run(string root,string targetManifest,string objectManifest)
    {
        if(Directory.Exists(root)&&Directory.EnumerateFileSystemEntries(root).Any())throw new IOException("Fresh directory required");
        string app=Path.Combine(root,"app"),work=Path.Combine(root,"work");Directory.CreateDirectory(app);
        string manifest=Path.Combine(app,"project.cproj");
        void Write(string file,string text)=>File.WriteAllText(Path.Combine(app,file),text);
        string Q(string text)=>JsonSerializer.Serialize(text);
        string Decl(string name,string sig)=>$"function {N}{name} {sig} {{ provide {N}{name} with {N}{name}Body; }}";
        string Impl(string name,string sig,string body)=>$"implementation {N}{name}Body for {N}{name} {sig} {{ {body} }}";
        string Import(string id,string sig,string? alias=null)=>$"import {id} as {alias??FeatureBlueprint.ImportAlias(id)} {sig};";
        string entries=string.Join(" ",new[]{"Evaluate","Guard","Step","Session","Main"}.Select(n=>$"element {n} function \"{n}.celem\"; element {n}Body implementation \"{n}-body.celem\";"));
        Write("project.cproj","project Shared.Property version \"1\" { standalone true; entry Shared.Property::Main; registry Confectory.Build.DotNet "+Q(Path.GetFullPath(targetManifest))+"; dependency Confectory.Build.DotNet version \"0.1.0\"; registry Confectory.ObjectModel "+Q(Path.GetFullPath(objectManifest))+"; dependency Confectory.ObjectModel version \"0.1.0\"; target portable Confectory.Build.DotNet::Portable; "+entries+" element Vitals schema \"Vitals.celem\"; element Monster object \"Monster.celem\"; element Other object \"Other.celem\"; }");
        Write("Vitals.celem",$"schema {N}Vitals {{ field health single general int; }}");
        Write("Monster.celem",$"object {N}Monster {{ use schema {N}Vitals; data health = 999; }}");
        Write("Other.celem",$"object {N}Other {{ use schema {N}Vitals; }}");
        string sig="(object target,int replacement,bool enabled) -> int";
        string feature=Decl("Evaluate",sig);
        Write("Evaluate.celem",feature);Write("Evaluate-body.celem",Impl("Evaluate",sig,Import(N+"Guard","(bool) -> bool")+Import(N+"Step","(int) -> int")+Import(M+"Read","(object,string,string,string) -> object")+Import(M+"Set","(object,string,string,string,object) -> void")+"blueprint common \"graph.json\";"));
        Write("Guard.celem",Decl("Guard","(bool enabled) -> bool"));Write("Guard-body.celem",Impl("Guard","(bool enabled) -> bool","body common \"guard.csbody\";"));
        Write("guard.csbody","Console.WriteLine(\"guard \"+enabled);return enabled;");
        Write("Step.celem",Decl("Step","(int value) -> int"));Write("Step-body.celem",Impl("Step","(int value) -> int","body common \"step.csbody\";"));
        Write("step.csbody","Console.WriteLine(\"step \"+value);return value*2;");
        string sessionSig="(int initial,int replacement,bool enabled,bool wrongOwner) -> int";
        Write("Session.celem",Decl("Session",sessionSig));Write("Session-body.celem",Impl("Session",sessionSig,Import(N+"Evaluate","(object,int,bool) -> int","Evaluate")+Import(M+"Create","(string,string[],object[]) -> object","Create")+Import(M+"Read","(object,string,string,string) -> object","Read")+"body common \"session.csbody\";"));
        Write("Main.celem",Decl("Main","() -> int"));Write("Main-body.celem",Impl("Main","() -> int",Import(N+"Session","(int,int,bool,bool) -> int","Session")+"body common \"main.csbody\";"));
        Write("main.csbody","Console.WriteLine(\"result \"+calls.Session.Invoke(10,20,false,false));Console.WriteLine(\"result \"+calls.Session.Invoke(10,20,true,false));return 0;");
        var stats=new BuildStatistics();var registry=new Registry(manifest,new Documents("",stats,File.ReadAllBytes),stats);
        var descriptor=RuntimeObjectContracts.Describe(registry,N+"Monster");var other=RuntimeObjectContracts.Describe(registry,N+"Other");
        var field=descriptor["fields"]!.AsArray().Single()!;string id=field["id"]!.ToString(),hash=field["hash"]!.ToString();
        Write("session.csbody","if(!enabled)return calls.Evaluate.Invoke(null!,replacement,false); object state=calls.Create.Invoke(wrongOwner?"+Q(other.ToJsonString())+":"+Q(descriptor.ToJsonString())+",new[]{"+Q(id)+"},new object[]{initial}); int result=calls.Evaluate.Invoke(state,replacement,true);Console.WriteLine(\"stored \"+calls.Read.Invoke(state,"+Q(N+"Monster")+","+Q(id)+","+Q(hash)+"));return result;");
        JsonObject Property(string node,bool set)=>new()
        {["id"]=node,["kind"]=set?"property-set":"property",["control"]="next",["intent"]="Access health",["propertyOwner"]=N+"Monster",["field"]="health",["fieldContractHash"]=hash,
        ["signature"]=set?Sig("void",new("object","target"),new("int","value")):Sig("int",new Parameter("object","target")),
        ["arguments"]=set?new JsonObject{["target"]=Bind("input","instance"),["value"]=Bind("input","replacement")}:new JsonObject{["target"]=Bind("input","instance")}};
        var child=Graph("set",new JsonArray(Property("set",true),Property("read",false),Call("consume","Step",Sig("int",new Parameter("int","value")),new(){["value"]=Bind("node","read")})),new JsonArray(Edge("set","read"),Edge("read","consume"),Edge("consume","exit:done")),new(){["done"]=Bind("node","consume")});
        var graph=Graph("guard",new JsonArray(Call("guard","Guard",Sig("bool",new Parameter("bool","enabled")),new(){["enabled"]=Bind("input","enabled")},"branch"),
            new JsonObject{["id"]="box",["kind"]="graph",["control"]="next",["intent"]="Set then read",["signature"]=Sig("int",new("object","instance"),new("int","replacement")),["arguments"]=new JsonObject{["instance"]=Bind("input","target"),["replacement"]=Bind("input","replacement")},["graph"]=child}),
            new JsonArray(Edge("guard","box","true"),Edge("guard","exit:skip","false"),Edge("box","exit:done")),new(){["skip"]=new JsonObject{["constant"]=-1},["done"]=Bind("node","box")});
        graph["feature"]=N+"Evaluate";graph["contractHash"]=FeatureBlueprint.ContractHash(new Parser(feature,"<fixture>").ParseElement());Write("graph.json",graph.ToJsonString());
        using var ws=new LegacyWorkspace(manifest,work);
        SharedLegacyClosure Build(int? count=null)
        {
            var r=ws.CompileShared(N+"Session","portable");if(!r.Success)throw new Exception(r.Diagnostics);
            if(count is not null)Check(r.CompilerInvocations==count,"compiler count "+count);return r.Closure!;
        }
        void Run(SharedLegacyClosure closure,string args,int expected,string trace)
        {
            using var input=JsonDocument.Parse(args);var original=Console.Out;using var capture=new StringWriter();int value;
            try{Console.SetOut(capture);value=ws.RunShared(closure.Id,input.RootElement).Value.GetInt32();}
            finally{Console.SetOut(original);}
            Check(value==expected&&capture.ToString().Trim().Replace("\r\n","\n")==trace,"explicit property execution "+expected);
        }
        var first=Build(11);Run(first,"[10,20,false,false]",-1,"guard False");Run(first,"[10,20,true,false]",40,"guard True\nstep 20\nstored 20");
        Run(first,"[40,30,true,false]",60,"guard True\nstep 30\nstored 30");
        Check(Build(0).Id==first.Id,"warm property closure");
        var report=LegacyFinalBuild.Build(manifest,"portable",LegacyWorkspace.InspectSource(manifest).Revision);
        var oracle=Processes.Run(report["run"]!.AsArray().Select(x=>x!.ToString()).ToArray());
        Check(oracle.ExitCode==0&&oracle.Stdout.Trim().Replace("\r\n","\n")=="guard False\nresult -1\nguard True\nstep 20\nstored 20\nresult 40","final Build oracle agrees");
        using(var input=JsonDocument.Parse("[10,20,true,true]"))
        {try{ws.RunShared(first.Id,input.RootElement);throw new Exception("Wrong owner accepted");}catch(System.Reflection.TargetInvocationException e){Check(e.InnerException?.Message.Contains("target type") == true,"wrong owner refused by ObjectModel");}}
        try{ws.CompileShared(N+"Evaluate","portable");throw new Exception("Live object entry accepted");}catch(InvalidOperationException e){Check(e.Message.Contains("JSON entry boundary"),"opaque object rejected at entry");}
        var broken=graph.DeepClone().AsObject();broken["nodes"]![1]!["graph"]!["nodes"]![0]!["fieldContractHash"]=new string('0',64);Write("graph.json",broken.ToJsonString());
        try{Build();throw new Exception("Stale field accepted");}catch(BuildError e){Check(e.Diagnostic.Code=="BLUEPRINT_NOT_READY"&&e.Message.Contains("PROPERTY_FIELD_STALE"),"stale field rejected");}
        Run(first,"[10,20,true,false]",40,"guard True\nstep 20\nstored 20");
        var changed=graph.DeepClone().AsObject();changed["nodes"]![1]!["graph"]!["nodes"]![0]!["arguments"]!["value"]=new JsonObject{["constant"]=25};Write("graph.json",changed.ToJsonString());
        var second=Build(2);
        Check(first.Binaries.Where(b=>b.Role=="contract"||b.Role=="implementation"&&b.Owner!=N+"EvaluateBody").All(b=>second.Binaries.Contains(b)),"property graph edit preserves other implementation binaries");
        Run(second,"[10,20,true,false]",50,"guard True\nstep 25\nstored 25");
        Run(first,"[10,20,true,false]",40,"guard True\nstep 20\nstored 20");
        var cycle=changed.DeepClone().AsObject();cycle["nodes"]![1]!["graph"]!["edges"]![0]!["to"]="set";Write("graph.json",cycle.ToJsonString());
        try{Build();throw new Exception("Cyclic property graph accepted");}catch(BuildError e){Check(e.Diagnostic.Code=="BLUEPRINT_NOT_READY","malformed property graph rejected");}
        Run(second,"[10,20,true,false]",50,"guard True\nstep 25\nstored 25");
        Write("graph.json",changed.ToJsonString());
        ws.Dispose();using var reopened=new LegacyWorkspace(manifest,work);using var args=JsonDocument.Parse("[10,20,true,false]");
        Check(reopened.RunShared(second.Id,args.RootElement).Value.GetInt32()==50,"reopened property closure");
        Console.WriteLine("PASS property shared closure");
    }
    static void Check(bool value,string label){if(!value)throw new Exception(label);Console.WriteLine("PASS "+label);}
}
