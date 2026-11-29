using Confectory.Core;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

if(args.Length==1&&args[0]=="--inspect-stream")
{
    Console.WriteLine("CONFECTORY_INSPECT_STREAM_16");Console.Out.Flush();
    string? owner=null, projectionTransaction=null;
    OwnedGraphReadModel? projectionModel=null;
    ExactDocumentReadMemo? scalarParses=null;
    for(int count=0;count<128;count++)
    {
        var pending=Task.Run(()=>Console.ReadLine());
        if(!pending.Wait(TimeSpan.FromSeconds(30)))return 0;
        if(pending.Result is not string line)return 0;
        var request=JsonNode.Parse(line)!.AsObject();
        string? operation=request["operation"]?.ToString();
        bool metadata=operation=="describe"&&request["metadataOnly"]?.GetValue<bool>()==true;
        bool inventory=operation=="catalog"&&request["request"]?["action"]?.ToString()=="inventory";
        bool viewCatalog=operation=="catalog"&&request["request"]?["action"]?.ToString() is ("project-main-view" or "project-windows");
        bool relations=operation=="relationsMap";
        bool connectionProposal=operation is ("connectionSettings" or "connectionSettingsRepair")&&request["settingsProject"] is JsonValue;
        bool connectionSchema=operation=="connectionRepairSchema";
        if(connectionProposal||connectionSchema)
        {
            // This is a read-only proposal, bound to the same private settings
            // owner that will describe and inspect the committed pair.
            var proposal=connectionSchema?request["connectionRepair"]!.AsObject():request;
            string settings=Path.GetFullPath(proposal["settingsProject"]!.GetValue<string>()),folder=Path.GetDirectoryName(settings)!;
            string key=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(proposal["id"]!.GetValue<string>()))).ToLowerInvariant()[..16];
            if(connectionSchema&&!string.Equals(settings,Path.GetFullPath(request["project"]!.GetValue<string>()),OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))return 2;
            if(!Path.GetFileName(settings).Equals("project.cpack",StringComparison.OrdinalIgnoreCase)||!Path.GetFileName(folder).Equals(key,StringComparison.OrdinalIgnoreCase)||!string.Equals(Path.GetFileName(Path.GetDirectoryName(folder)),"ai-settings",StringComparison.OrdinalIgnoreCase))return 2;
        }
        // Only a single ordinary long-value candidate, and its three existing
        // read-only preparation guards, may use the project-bound CLR stream.
        // Dispatch still performs the full validation; no semantic result is cached.
        bool SingleLongData(JsonNode? changes)=>changes is JsonArray rows&&rows.Count==1&&rows[0] is JsonObject row&&row.Count==4&&row["type"]?.ToString()=="data"&&row["path"] is JsonArray pathRow&&pathRow.Count==1&&pathRow[0] is JsonValue field&&field.TryGetValue<string>(out _)&&row["valueJson"] is JsonValue value&&value.TryGetValue<string>(out _)&&JsonNode.DeepEquals(row["contract"],new JsonObject{["kind"]="general",["cardinality"]="single",["type"]="long"});
        bool SingleStringData(JsonNode? changes)=>changes is JsonArray rows&&rows.Count==1&&rows[0] is JsonObject row&&row.Count==4&&row["type"]?.ToString()=="data"&&row["path"] is JsonArray pathRow&&pathRow.Count==1&&pathRow[0] is JsonValue field&&field.TryGetValue<string>(out _)&&row["valueJson"] is JsonValue value&&value.TryGetValue<string>(out _)&&JsonNode.DeepEquals(row["contract"],new JsonObject{["kind"]="general",["cardinality"]="single",["type"]="string"});
        bool preparation=operation=="mixedOwnerCopyEdits"&&request["reuseLongPreparation"]?.GetValue<bool>()==true&&request["rawText"] is null&&SingleLongData(request["changes"])||
            operation is ("informationBodyGroupGuards" or "informationPropertyGroupGuards" or "informationTypeGuards" or "informationGuardBatch")&&request["action"]?.ToString()=="prepare"&&request["declaration"] is JsonObject declaration&&declaration["raw"] is null&&declaration["id"] is JsonValue id&&id.TryGetValue<string>(out var ownerId)&&request["units"]?[ownerId]?["kind"]?.ToString()=="object"&&SingleLongData(declaration["changes"]);
        bool stringPreparation=operation=="mixedOwnerCopyEdits"&&request["reuseLongPreparation"]?.GetValue<bool>()==true&&request["rawText"] is null&&SingleStringData(request["changes"])||
            operation is ("informationBodyGroupGuards" or "informationPropertyGroupGuards" or "informationTypeGuards" or "informationGuardBatch")&&request["action"]?.ToString()=="prepare"&&request["declaration"] is JsonObject stringDeclaration&&stringDeclaration["raw"] is null&&stringDeclaration["id"] is JsonValue stringId&&stringId.TryGetValue<string>(out var stringOwner)&&request["units"]?[stringOwner]?["kind"]?.ToString()=="object"&&SingleStringData(stringDeclaration["changes"]);
        // Exact existing root reference data preparation is read-only too. Unlike
        // the scalar repeat proof, this runs all current reference/candidate checks
        // on every invocation; only the CLR process is reused.
        bool SingleReferenceData(JsonNode? changes)=>changes is JsonArray refs&&refs.Count==1&&refs[0] is JsonObject row&&row.Count==4&&row["type"]?.ToString()=="data"&&row["path"] is JsonArray path&&path.Count==1&&path[0] is JsonValue field&&field.TryGetValue<string>(out _)&&row["valueJson"] is JsonValue value&&value.TryGetValue<string>(out _)&&row["contract"] is JsonObject contract&&contract.Count==3&&contract["kind"]?.ToString()=="reference"&&contract["cardinality"]?.ToString()=="single"&&contract["type"] is JsonValue type&&type.TryGetValue<string>(out var target)&&target.Contains("::",StringComparison.Ordinal);
        bool referencePreparation=operation=="mixedOwnerCopyEdits"&&request["reuseLongPreparation"]?.GetValue<bool>()==true&&request["rawText"] is null&&SingleReferenceData(request["changes"])||
         operation is ("informationBodyGroupGuards" or "informationPropertyGroupGuards" or "informationTypeGuards" or "informationGuardBatch")&&request["action"]?.ToString()=="prepare"&&request["declaration"] is JsonObject referenceDeclaration&&referenceDeclaration["raw"] is null&&referenceDeclaration["id"] is JsonValue referenceOwner&&referenceOwner.TryGetValue<string>(out var referenceId)&&request["units"]?[referenceId]?["kind"]?.ToString()=="object"&&SingleReferenceData(referenceDeclaration["changes"]);
        // Primitive schema proposals are read-only and revalidate their sources on every frame.
        bool primitiveSchema=operation=="informationDefinitions"&&request["rawText"] is null&&
            request["changes"] is JsonArray{Count:1} fields&&fields[0] is JsonObject fieldEdit&&
            fieldEdit["contract"] is JsonObject{Count:3} fieldContract&&fieldContract["kind"]?.ToString()=="general"&&
            fieldContract["cardinality"]?.ToString()=="single"&&fieldContract["type"]?.ToString() is ("string" or "bool" or "int" or "long" or "float" or "double")&&
            (fieldEdit["type"]?.ToString()=="typed-definition"&&fieldEdit["sources"] is null||
             fieldEdit["type"]?.ToString()=="schema-remove"&&fieldEdit["path"] is JsonArray{Count:1});
        // The final overlay is read-only and carries the original project
        // identity, not a candidate directory. Its full proof is regenerated.
        bool finalOverlay=operation=="validateLongDataOverlay"&&request.Count==6&&new[]{"originalProject","id","relative","baseline","after"}.All(key=>request[key] is JsonValue v&&v.TryGetValue<string>(out _));
        bool guardValue=operation=="informationBodyGroupGuards"&&request["action"]?.ToString() is ("headers" or "graphs");
        bool guardBatch=operation=="informationGuardBatch"&&request["action"]?.ToString() is ("selection" or "observations" or "final" or "prepare");
        bool guardProject=guardBatch&&request["action"]?.ToString()!="prepare"||operation is ("informationBodyGroupGuards" or "informationPropertyGroupGuards" or "informationTypeGuards")&&request["action"]?.ToString()=="validate";
        bool settingsData=operation=="setDataPath"&&request["_streamProject"] is JsonValue settingsScope&&settingsScope.TryGetValue<string>(out _)&&request["path"] is JsonArray singlePath&&singlePath.Count==1&&singlePath[0] is JsonValue fieldValue&&fieldValue.TryGetValue<string>(out _)&&request["value"] is JsonValue scalar&&scalar.TryGetValue<string>(out _)&&request["text"] is JsonValue sourceText&&sourceText.TryGetValue<string>(out _);
        if(settingsData){string full=Path.GetFullPath(request["_streamProject"]!.ToString()),folder=Path.GetDirectoryName(full)!;if(!Path.GetFileName(full).Equals("project.cpack",StringComparison.OrdinalIgnoreCase)||!string.Equals(Path.GetFileName(Path.GetDirectoryName(folder)),"ai-settings",StringComparison.OrdinalIgnoreCase)||!System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(folder),"^[0-9a-fA-F]{16}$"))return 2;}
        bool blueprintProposal=operation is "blueprintNodeFlow" or "blueprintEnumPreview" or "blueprintPrepareCall" or "blueprintPrepareFeature";
        bool blueprintValue=blueprintProposal||operation is "inspect" or "inspectManifest" or "blueprintSourceValidate" or "blueprintSourceValidateBatch" or "blueprintCellRegion" or "blueprintAsyncCandidates" or "blueprintPropertyObservations" or "blueprintRootExecutionCandidates"||operation=="blueprintCellRemovalHistory"&&request["action"]?.ToString()=="options";
        bool overrideProject=operation=="blueprintOverrideContracts"&&request["project"] is not null&&request["action"]?.ToString() is ("read" or "verify" or "readRootImports" or "verifyRootImports" or "validateRootImports" or "readReturnContract" or "verifyReturnContract" or "validateReturnContract" or "validateGroup" or "verifyGroup");
        bool blueprintProject=overrideProject||operation is "blueprintDescribeOwned" or "bodyUnits" or "blueprintFeatureBodies" or "blueprintCallableContracts" or "reviewSummary";
        if(operation is not ("inspectEffective" or "editorMenuDeclarations" or "preparePropertyModels")&&!metadata&&!inventory&&!viewCatalog&&!relations&&!blueprintValue&&!blueprintProject&&!guardValue&&!guardProject&&!preparation&&!referencePreparation&&!stringPreparation&&!finalOverlay&&!primitiveSchema&&!connectionProposal&&!connectionSchema&&!settingsData)return 2;
        bool payloadOnly=blueprintValue||guardValue||settingsData;
        if(payloadOnly&&request["project"] is not null||!payloadOnly&&request.ContainsKey("_streamProject"))return 2;
        if((payloadOnly?request["_streamProject"]:connectionProposal?request["settingsProject"]:finalOverlay?request["originalProject"]:request["project"]) is not JsonValue scope||!scope.TryGetValue<string>(out var path)||string.IsNullOrEmpty(path))return 2;
        var project=Path.GetFullPath(path);if(operation=="blueprintNodeFlow"&&(request["ownerRequest"]?["project"] is not JsonValue nested||!nested.TryGetValue<string>(out var nestedPath)||!string.Equals(project,Path.GetFullPath(nestedPath),OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal)))return 2;request.Remove("_streamProject");
        owner??=project;
        if(!string.Equals(owner,project,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))return 2;
        OwnedGraphReadModel? model=null;
        if(request.ContainsKey("_projectionTransaction")){
            if(operation!="blueprintDescribeOwned"||!Guid.TryParseExact(request["_projectionTransaction"]?.ToString(),"N",out _))return 2;
            string token=request["_projectionTransaction"]!.ToString();request.Remove("_projectionTransaction");
            if(projectionTransaction!=token){projectionTransaction=token;projectionModel=new OwnedGraphReadModel(project);}
            model=projectionModel;
        }else if(operation=="blueprintDescribeOwned"){projectionTransaction=null;projectionModel=null;}
        // The stream is already bound to one project. Each scalar request
        // still reads its own sources and compares the bytes before a hit.
        var parses=operation=="mixedOwnerCopyEdits"&&(preparation||stringPreparation)
            ?scalarParses??=new ExactDocumentReadMemo():null;
        Console.WriteLine(Dispatch(request.ToJsonString(),model,settingsData,parses));Console.Out.Flush();
    }
    return 0;
}
Console.Write(Dispatch(Console.In.ReadToEnd()));return 0;

static string Dispatch(string message, OwnedGraphReadModel? model=null, bool settingsData=false,ExactDocumentReadMemo? scalarParses=null)
{
try
{
    var request=JsonNode.Parse(message)!.AsObject();
    string S(string name)=>request[name]!.GetValue<string>();
    JsonNode? reply;
    switch(S("operation"))
    {
        case "validatePresentationIcon":
            DeclarationAuthoring.PresentationIcon(S("icon"));
            reply=JsonValue.Create(true);break;
        case "editorMenuDeclarations":reply=EditorMenuDeclarations.Query(request);break;
        case "outputsDescribe": case "outputsValidate": case "outputsBuild": case "outputsLast":
            reply=BuildParticipationOperations.Execute(S("operation"),request);break;
        case "packSource": case "packManifest": case "packUsage":
            reply=PackOperations.Execute(S("operation"),request,FormatManifest);break;
        case "featureBlueprintNodes": case "featureBlueprintDescribe": case "featureBlueprintAssemble":reply=FeatureBlueprint.Execute(request);break;
        case "blueprintDescribeOwned":reply=BlueprintDocuments.DescribeOwned(request, allowCompoundPreview: true, model);break;
        case "blueprintEnumPreview":reply=BlueprintEnumContract.Preview(request["contract"]!.AsObject(),request["binding"]!.AsObject());break;
        case "blueprintConversion":reply=BlueprintConversion.Query(request);break;
        case "blueprintNodeFlow":reply=BlueprintNodeFlow.Prepare(request);break;
        case "blueprintCellRegion":reply=BlueprintCellRegion.Query(request, allowDesktopFrames: true);break;
        case "blueprintCellRemovalHistory":reply=BlueprintCellRemovalHistory.Query(request);break;
        case "slotAssignment":reply=SlotAssignment.Prepare(request);break;
        case "blueprintPrepareFeature":reply=BlueprintCreation.Prepare(request,Format);break;
        case "blueprintPrepareImplementation":reply=BlueprintCreation.PrepareForOwner(request,Format);break;
        case "blueprintCompletionEdit": {
            var node=request["node"]!.DeepClone().AsObject();BlueprintCompletionBranch.Edit(node,request["edges"]!.AsArray(),request["label"]?.GetValue<string>());reply=node;break;
        }
        case "blueprintAsyncCreationPreview":reply=BlueprintAsyncTransition.CreationPreview(request);break;
        case "blueprintNewRootGroup":reply=BlueprintAsyncTransition.CreationRootGroup(request);break;
        case "blueprintAsyncCandidates":reply=BlueprintAsyncTransition.Candidates(request);break;
        case "blueprintAsyncTransition":reply=BlueprintAsyncTransition.Prepare(request,Format);break;
        case "blueprintCompletionCode":reply=BlueprintAsyncTransition.CompletionCode(request);break;
        case "blueprintCompletionEditor":reply=BlueprintCompletionAdapter.Editor(request["node"]!.AsObject(),request["source"]!.GetValue<string>(),request["helpers"]?.GetValue<string>()??"");break;
        case "blueprintAsyncGuards":reply=BlueprintAsyncTransition.Validate(request);break;
        case "blueprintPropertyObservations":reply=BlueprintPropertyObservations.Query(request);break;
        case "blueprintPrivateReturnChoices":reply=BlueprintPrivateReturnRemap.Choices(request["graph"]!.AsObject(),request["path"]!.GetValue<string>());break;
        case "blueprintRootExecutionGuards":reply=BlueprintRootExecution.Guards(request);break;
        case "blueprintPublicCopyReturnGuards":reply=BlueprintPublicCopyReturns.Guards(request);break;
        case "blueprintRootExecutionCandidates":reply=BlueprintRootExecution.Candidates(request);break;
        case "blueprintRootExecution":reply=BlueprintRootExecution.Prepare(request,Format);break;
        case "blueprintRootContract":reply=BlueprintRootContract.Prepare(request,Format);break;
        case "blueprintRootGroup":reply=BlueprintRootGroup.Validate(request);break;
        case "blueprintOutputSnapshot":reply=BlueprintOutputSnapshot.Prepare(new Parser(S("functionText"),"<published-output-contract>").ParseElement(),request["expected"]?.GetValue<string>());break;
        case "blueprintCallWrapper":reply=BlueprintCallWrapper.Prepare(new Parser(S("functionText"),"<wrapper-contract>").ParseElement(),request["executionEnum"]!.AsObject(),request["expected"]?.GetValue<string>(),request["source"]?.GetValue<string>(),request["helpers"]?.GetValue<string>()??"",request["returnMapping"]?.GetValue<string>(),request["originalExecution"]?.GetValue<string>());break;
        case "blueprintCallAfter":reply=BlueprintCallAfter.Prepare(new Parser(S("functionText"),"<post-call-contract>").ParseElement(),request["expected"]?.GetValue<string>(),request["source"]?.GetValue<string>(),request["helpers"]?.GetValue<string>()??"");break;
        case "blueprintCallAbi":reply=BlueprintCallAbi.Prepare(request,Format);break;
        case "blueprintCallAbiUses":reply=BlueprintCallAbiUses.Prepare(request,Format);break;
        case "blueprintCallAbiGroup":reply=BlueprintCallAbiGroup.Prepare(request,Format);break;
        case "blueprintCopyAbiBinding":reply=BlueprintCopyAbi.Bind(request);break;
        case "blueprintRegisteredCopyAbiBinding":reply=BlueprintRegisteredCopyAbi.Query(request);break;
        case "functionPresentation":reply=FunctionPresentation.Prepare(request,Format,FormatManifest);break;
        case "functionPinPresentation":reply=FunctionPinPresentation.Query(request);break;
        case "functionSignature":reply=JsonValue.Create(FunctionArgumentNames.EditSignature(S("text"),request["signature"]!.AsObject(),Format));break;
        case "mixedOwnerCopyEdits":reply=MixedOwnerCopyEdits.Prepare(request,Format,FormatManifest,scalarParses);break;
        case "informationTypes":reply=InformationTypes.Query(request,FormatManifest);break;
        case "informationFunctionInputUses":reply=InformationFunctionInputUses.Read(request);break;
        case "informationFunctionDependencies":reply=InformationFunctionDependencies.Query(request);break;
        case "informationFunctionCopies":reply=InformationFunctionCopies.Query(request);break;
        case "informationReferenceType":
        case "informationReference":
        case "informationStruct":reply=InformationStructMetadata.Query(request);break;
        case "informationClr":reply=InformationStructMetadata.Query(request);break;
        case "informationFunctionBodies":reply=InformationFunctionBodies.Read(request);break;
        case "informationFunctionInputs":reply=InformationFunctionContracts.Inputs(request);break;
        case "informationFunctionOutputs":reply=InformationFunctionOutputs.Read(request);break;
        case "informationFunctionOutputGraphs":reply=InformationFunctionOutputs.Graphs(request);break;
        case "informationGuardBatch":reply=InformationGuardBatch.Execute(request,Format,FormatManifest);break;
        case "informationTypeGuards":reply=FunctionNativeTypes.Guards(request,FormatManifest);break;
        case "informationDefinitions":reply=InformationDefinitions.Prepare(request,Format,FormatManifest);break;
        case "informationPropertyGroupGuards":reply=InformationFunctionPropertyGuards.Execute(request);break;
        case "informationBodyGroupGuards":reply=InformationFunctionBodyGuards.Execute(request,Format,FormatManifest);break;
        case "ownedDefinitionOwnership":reply=OwnedInformationDefinitions.Ownership(request);break;
        case "informationFunctionRetirement":reply=InformationFunctionRetirement.Execute(request,Format,FormatManifest);break;
        case "rawOwnerEdits":reply=RawOwnerEdits.Prepare(request,Format,FormatManifest);break;
        case "mergeDeclarationText":reply=JsonValue.Create(DeclarationTextMerge.Merge(S("text"),S("typed"),S("raw"),Format));break;
        case "blueprintAliases":reply=BlueprintAliases.Prepare(request);break;
        case "blueprintInputAdaptation":reply=BlueprintInputAdaptation.Prepare(request);break;
        case "blueprintFeatureBodies":reply=BlueprintFeatureBodies.Query(request);break;
        case "blueprintPrepareCall":reply=BlueprintCall.Prepare(request,Format);break;
        case "blueprintPropertyCatalog":reply=BlueprintProperty.Query(request);break;
        case "blueprintPrepareProperty":reply=BlueprintProperty.Prepare(request,Format);break;
        case "blueprintCallableContracts":reply=BlueprintCallableContracts.Query(request);break;
        case "blueprintOverrideContracts":reply=BlueprintOverrideContracts.Query(request,Format);break;
        case "blueprintSourceValidate":reply=BlueprintDocuments.Validate(S("id"),S("kind"),S("text"));break;
        case "blueprintSourceValidateBatch":reply=BlueprintDocuments.ValidateBatch(request["documents"]!.AsArray());break;
        case "browserFolderMove":case "browserFolderValidate":reply=BrowserFolderLayout.Execute(request,Format,S("operation")=="browserFolderValidate");break;
        case "relationsMap":reply=RelationMapBatch.Query(request);break;
        case "bodyDeclarations":{
            var element=new Parser(S("text"),"<owned-body-locators>").ParseElement();if(element.Id!=S("id")||element.Kind!="implementation"||element.Bodies.Count>256)throw new ArgumentException("Owned implementation body declarations required");
            string root=Path.GetDirectoryName(Path.GetFullPath(S("project")))!;reply=new JsonObject{["incomplete"]=element.Bodies.Any(p=>p.Value.SourceKind!="csharp"),["bodies"]=new JsonArray(element.Bodies.Where(p=>p.Value.SourceKind=="csharp").OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>(JsonNode)new JsonObject{["target"]=p.Key,["id"]=element.Id+"/body:"+p.Key,["path"]=Path.GetRelativePath(root,PackPaths.Owned(root,p.Value.Path))}).ToArray())};break;
        }
        case "bodyUnits":reply=BodyUnitMetadata.Query(request);break;
        case "describe":
        {
            string project=Path.GetFullPath(S("project")),root=Path.GetDirectoryName(project)!;
            var manifest=new Parser(File.ReadAllText(project),project).ParseManifest();

            var units=new JsonArray();
            units.Add(new JsonObject{["id"]=manifest.Namespace+(manifest.Kind=="project"?"::ProjectManifest":"::PackManifest"),["kind"]=manifest.Kind,["path"]=Path.GetFileName(project)});
            void AddOwned(Manifest owner,string manifestPath,bool pin)
            {
                if(pin)units.Add(new JsonObject{["id"]=owner.Namespace+"::PackManifest",["kind"]="pack",["path"]=Path.GetRelativePath(root,manifestPath)});
                foreach(var (name,locator) in owner.Elements)
                {
                    string path=Owned(root,Path.GetRelativePath(root,Path.Combine(Path.GetDirectoryName(manifestPath)!,locator.Path)));if(request["metadataOnly"]?.GetValue<bool>()==true&&locator.Kind!="implementation"){units.Add(new JsonObject{["id"]=owner.Namespace+"::"+name,["kind"]=locator.Kind,["path"]=Path.GetRelativePath(root,path)});continue;}var element=new Parser(File.ReadAllText(path),path).ParseElement();
                    if(element.Id!=owner.Namespace+"::"+name||element.Kind!=locator.Kind)throw new ArgumentException("Manifest/declaration identity mismatch.");
                    units.Add(new JsonObject{["id"]=element.Id,["kind"]=element.Kind,["path"]=Path.GetRelativePath(root,path)});
                    foreach(var (target,body) in element.Bodies)
                    {
                        string bodyPath=Owned(root,Path.GetRelativePath(root,Path.Combine(Path.GetDirectoryName(manifestPath)!,body.Path)));
                        units.Add(new JsonObject{["id"]=element.Id+"/body:"+target,["kind"]=body.SourceKind=="blueprint"?"blueprint":"body",["path"]=Path.GetRelativePath(root,bodyPath)});
                        if(body.SourceKind=="blueprint")foreach(var node in BlueprintDocuments.NodeUnits(root,bodyPath,element.Id+"/body:"+target))units.Add(node!.DeepClone());
                    }
                }
            }
            AddOwned(manifest,project,false);
            string lockPath=Path.Combine(root,".pack-lock.json");
            if(File.Exists(lockPath))
            {
                var pins=JsonNode.Parse(File.ReadAllText(lockPath))!["pins"]!.AsObject();
                foreach(var (ns,pin) in pins.OrderBy(x=>x.Key,StringComparer.Ordinal))
                {
                    if(pin?["editable"]?.GetValue<bool>()!=true||!manifest.Registry.TryGetValue(ns,out var registration))continue;
                    string owned=Owned(root,registration.Path);if(Path.GetFullPath(Path.Combine(root,pin["path"]!.GetValue<string>()))!=owned)throw new ArgumentException("Editable pin registration mismatch.");
                    var pack=new Parser(File.ReadAllText(owned),owned).ParseManifest();if(pack.Kind!="pack"||pack.Namespace!=ns)throw new ArgumentException("Editable pin namespace mismatch.");AddOwned(pack,owned,true);
                }
            }
            reply=new JsonObject{["project"]=project,["namespace"]=manifest.Namespace,["kind"]=manifest.Kind,["supportsStandalone"]=manifest.SupportsStandalone,["units"]=units};break;
        }
        case "projectionBrowse": case "projectionDelta":reply=ProjectionDelivery.Execute(S("operation"),request);break;
        case "projectionAffected": case "projectionVersions": case "projectionQueue": case "projectionPublish": case "projectionQuery": case "projectionList": case "editorDescribe":reply=ProjectionArtifacts.Execute(S("operation"),request);break;
        case "algorithmProject":reply=AlgorithmProjectionOperations.Execute(request);break;
        case "connectionCatalog": case "connectionSettings": case "connectionSettingsRepair":
            reply=ConnectionDeclarations.Query(S("project"),S("operation")=="connectionCatalog"?null:S("id"),FormatManifest,path=>{var file=new FileInfo(path);if(!file.Exists||file.Length>1048576||file.LinkTarget is not null)throw new IOException("Connection declaration unavailable");return path;},S("operation")=="connectionSettingsRepair"?request:null,S("operation")=="connectionSettings"&&request["presentation"]?.GetValue<bool>()==true?S("settingsProject"):null);break;
        case "catalog":
            reply=SemanticCatalogService.Query(S("project"),request["request"]!.AsObject(),path=>{var file=new FileInfo(path);if(!file.Exists||file.Length>1048576||file.LinkTarget is not null)throw new IOException("Owned document unavailable");return path;});break;
        case "effective":
            reply=EffectiveMetadata.Query(S("project"),S("manifest"),S("id"),S("text"),FormatManifest,path=>{if(new FileInfo(path).Length>1048576)throw new IOException("Manifest budget");return File.ReadAllText(path);},request["drafts"]?.AsArray(),request["schemaView"]?.GetValue<bool>()==true,request["validateObjects"]?.GetValue<bool>()==true,request["observeSources"]?.GetValue<bool>()==true,request["definitionTypes"]?.GetValue<bool>()==true,request["nativeTypes"]?.GetValue<bool>()==true,request["nativeFunction"]?.GetValue<string>());break;
        case "preparePropertyModels":
        case "connectionRepairSchema":
        case "inspectEffective":
        {
            JsonObject? repair=null;
            if(S("operation")=="connectionRepairSchema")
            {
                var input=request["connectionRepair"]!.AsObject();
                if(S("id")!="Confectory.AISettings::Settings"||S("kind")!="object"||Path.GetFullPath(S("project"))!=Path.GetFullPath(input["settingsProject"]!.GetValue<string>()))throw new ArgumentException("Connection settings owner mismatch");
                repair=ConnectionDeclarations.Query(input["project"]!.GetValue<string>(),input["id"]!.GetValue<string>(),FormatManifest,path=>{var file=new FileInfo(path);if(!file.Exists||file.Length>1048576||file.LinkTarget is not null)throw new IOException("Connection declaration unavailable");return path;},input);
                if(repair["state"]?.ToString()!="unchanged"){reply=new JsonObject{["repair"]=repair};break;}
            }
            var inspection=InspectDeclaration(S("text"));
            if(inspection["id"]!.GetValue<string>()!=S("id")||inspection["kind"]!.GetValue<string>()!=S("kind"))throw new InvalidOperationException("Owned declaration identity changed; repair the source explicitly.");
            reply=new JsonObject{["inspection"]=inspection,["effective"]=EffectiveMetadata.Query(S("project"),S("manifest"),S("id"),S("text"),FormatManifest,path=>{if(new FileInfo(path).Length>1048576)throw new IOException("Manifest budget");return File.ReadAllText(path);},request["drafts"]?.AsArray(),request["schemaView"]?.GetValue<bool>()==true,request["validateObjects"]?.GetValue<bool>()==true,(request["observeSources"]?.GetValue<bool>()==true||request["schemaReuseProof"]?.GetValue<bool>()==true),request["definitionTypes"]?.GetValue<bool>()==true,request["nativeTypes"]?.GetValue<bool>()==true,request["nativeFunction"]?.GetValue<string>(),request["schemaReuseProof"]?.GetValue<bool>()==true,request["operation"]?.ToString()=="preparePropertyModels"?request["ids"]!.AsArray():null)};if(repair is not null)reply["repair"]=repair;
            if(S("operation")=="preparePropertyModels"){
                var prepared=reply["effective"]!.AsObject();if(prepared["rows"] is not JsonArray rows)throw new InvalidOperationException("Property model unavailable");
                foreach(var row in rows){row!["inspection"]=InspectDeclaration(row["sourceText"]!.GetValue<string>());if(row["inspection"]?["id"]?.ToString()!=row["id"]?.ToString())throw new InvalidOperationException("Property model identity changed");}
            }break;
        }
        case "implementationCopy":reply=ImplementationCopy.Query(request,Format);break;
        case "privateCopySeed":reply=PrivateImplementationCopy.Validate(request);break;
        case "referenceDefinition":
            reply=ReferenceDefinition.Query(S("project"),S("manifest"),S("sourceId"),S("text"),S("id"),path=>{var file=new FileInfo(path);if(!file.Exists||file.Length>1048576||file.LinkTarget is not null)throw new IOException("Definition unavailable");return File.ReadAllText(path,new System.Text.UTF8Encoding(false,true));});break;
        case "locate":
            reply=RelationLocators.Query(S("manifest"),Path.GetDirectoryName(Path.GetFullPath(S("project")))!,request["ids"]!.AsArray().Select(x=>x!.GetValue<string>()).ToArray(),path=>{var file=new FileInfo(path);if(!file.Exists||file.Length>1048576||file.LinkTarget is not null)throw new IOException("Manifest unavailable");return File.ReadAllText(path);});break;
        case "reviewSummary":reply=ReviewSummary(S("kind"),S("before"),S("after"),request["project"]?.GetValue<string>(),request["path"]?.GetValue<string>());break;
        case "isEntryOnlyHistory":
        {
            string before=S("before"),after=S("after");var owner=new Parser(before,"<old-entry-history>").ParseManifest();var next=new Parser(after,"<new-entry-history>").ParseManifest();
            bool match=owner.Kind=="project"&&next.Kind=="project"&&owner.Namespace==S("namespace")&&next.Namespace==owner.Namespace&&owner.Entry!=next.Entry&&next.Entry is not null;
            if(match){owner.Entry=next.Entry;match=DeclarationTextMerge.MergeManifest(before,FormatManifest(owner),FormatManifest)==after;}
            reply=JsonValue.Create(match);break;
        }
        case "installedPackOptions":reply=ProjectPackRegistration.Options(S("installation"),S("project"));break;
        case "addProjectPack":reply=JsonValue.Create(ProjectPackRegistration.Prepare(S("installation"),S("project"),S("manifest"),S("current"),S("id"),FormatManifest));break;
        case "setProjectEntry":
        {
            string original=S("manifest"),id=S("id");var manifest=new Parser(original,"<project-entry>").ParseManifest();
            var function=new Parser(S("feature"),"<project-entry-function>").ParseElement();
            if(manifest.Kind!="project"||!manifest.SupportsStandalone||!id.StartsWith(manifest.Namespace+"::",StringComparison.Ordinal)||
                !manifest.Elements.TryGetValue(id[(manifest.Namespace.Length+2)..],out var registration)||registration.Kind!="function"||
                function.Kind!="function"||function.Id!=id||function.Parent is not null||function.Signature?.Args.Count!=0||function.Signature.Return is not ("int" or "void"))
                throw new ArgumentException("Choose a confirmed directly owned () -> int or () -> void function.");
            string current=request["current"]?.GetValue<string>()??original;
            if(current!=original){
                // An earlier cancelled entry Review may leave exactly one entry
                // draft. Permit a different explicit choice, never unrelated changes.
                var staged=new Parser(current,"<staged-project-entry>").ParseManifest();
                manifest.Entry=staged.Entry;
                if(DeclarationTextMerge.MergeManifest(original,FormatManifest(manifest),FormatManifest)!=current)
                    throw new InvalidOperationException("Resolve the existing project registration draft before assigning an entry.");
            }
            manifest.Entry=id;reply=JsonValue.Create(DeclarationTextMerge.MergeManifest(original,FormatManifest(manifest),FormatManifest));break;
        }
        case "inspectManifest":reply=ManifestMetadata.Inspect(S("text"));break;
        case "inspect":reply=InspectDeclaration(S("text"));break;
        case "unregisterDeclarations":
        {
            var manifest=new Parser(S("text"),"<owned-registration>").ParseManifest();var entries=request["entries"]!.AsArray();if(entries.Count is <1 or >32)throw new ArgumentException("Bounded declaration group required");var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var row in entries){string id=row!["id"]!.GetValue<string>(),prefix=manifest.Namespace+"::";if(!id.StartsWith(prefix,StringComparison.Ordinal)||!seen.Add(id)||!manifest.Elements.TryGetValue(id[prefix.Length..],out var locator)||locator.Kind!=row["kind"]!.ToString()||locator.Path!=row["path"]!.ToString())throw new ArgumentException("Exact owned declaration registration required");manifest.Elements.Remove(id[prefix.Length..]);}string formatted=FormatManifest(manifest);string? prior=request["prior"]?.GetValue<string>();if(prior is not null&&FormatManifest(new Parser(prior,"<checkpoint-registration>").ParseManifest())==formatted)formatted=prior;reply=JsonValue.Create(formatted);break;
        }
        case "ownedFunctionObjectUse":reply=JsonValue.Create(OwnedFunctionObjectUse.Prepare(S("project"),S("manifest"),S("text"),S("objectId"),Format));break;
        case "registeredFunctionProvider":reply=JsonValue.Create(RegisteredFunctionProvider.Prepare(S("project"),S("manifest"),S("text"),S("function"),S("implementation"),Format));break;
        case "editDeclaration":reply=JsonValue.Create(EditDeclaration(S("text"),request["edit"]?.AsObject()??throw new ArgumentException("Declaration edit required")));break;
        case "setDataPath": case "setField": case "setData":
        {
            var element=new Parser(S("text"),"<draft>").ParseElement();if(settingsData&&(element.Id!="Confectory.AISettings::Settings"||element.Kind!="object"))throw new ArgumentException("Owned connection settings object required");if(S("operation")=="setDataPath")SchemaContracts.SetDataPath(element,JsonSerializer.SerializeToElement(request["path"]),JsonSerializer.SerializeToElement(request["value"]));else if(S("operation")=="setField")SchemaContracts.SetField(element,S("field"),JsonSerializer.SerializeToElement(request["value"]));else SchemaContracts.SetData(element,S("field"),JsonSerializer.SerializeToElement(request["value"]));string formatted=Format(element);new Parser(formatted,"<draft>").ParseElement();reply=JsonValue.Create(formatted);break;
        }
        case "setDescription":
        {
            var element=new Parser(S("text"),"<draft>").ParseElement();
            element.Description=request["value"]?.GetValue<string>()??throw new ArgumentException("Description string required.");element.DescriptionPresent=true;
            string formatted=Format(element);new Parser(formatted,"<draft>").ParseElement();reply=JsonValue.Create(formatted);break;
        }
        case "setValue":
        {
            var element=new Parser(S("text"),"<draft>").ParseElement();var value=JsonSerializer.SerializeToElement(request["value"]);
            if(value.ValueKind is not (JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False))throw new ArgumentException("Scalar metadata required.");
            element.Values[S("field")]=new(value,element.Id,new());string formatted=Format(element);new Parser(formatted,"<draft>").ParseElement();reply=JsonValue.Create(formatted);break;
        }
        case "create":reply=JsonValue.Create(CreateDeclaration(S("kind"),S("id")));break;
        case "register":reply=JsonValue.Create(RegisterDeclaration(S("text"),S("id"),S("kind"),S("path")));break;
        case "prepareFunctionDeclaration":
        {
            // Only propose text. The workspace performs collision and manifest checks before installing either draft.
            string id=S("id");
            string text=CreateDeclaration("function",id);
            string registered=RegisterDeclaration(S("manifest"),id,"function",S("path"));
            reply=new JsonObject{["text"]=text,["registered"]=registered};
            break;
        }
        case "prepareExistingSchemaObjectVariation":
        {
            // This proposal has no file or workspace write authority.
            string parent=S("parent"),parentText=S("parentText"),id=S("id"),manifestText=S("manifest");
            var inspected=InspectDeclaration(parentText);
            if(inspected["id"]!.ToString()!=parent||inspected["kind"]!.ToString()!="object")throw new ArgumentException("Parent identity changed");
            var p=new Parser(parentText,"<draft>").ParseElement();
            var manifest=new Parser(manifestText,"<draft>").ParseManifest();
            string prefix=manifest.Namespace+"::";
            if(manifest.Kind!="project"||!parent.StartsWith(prefix,StringComparison.Ordinal)||!id.StartsWith(prefix,StringComparison.Ordinal)||
               p.Parent is not null||p.Uses.Count!=1||p.Uses[0].Kind!="schema"||!p.Uses[0].Id.StartsWith(prefix,StringComparison.Ordinal)||
               p.Data.Values.Any(d=>d.Kind!="general")||Format(p)!=Format(new Element{Kind="object",Id=p.Id,Uses=p.Uses,Data=p.Data,Description=p.Description,DescriptionPresent=p.DescriptionPresent})||
               !manifest.Elements.TryGetValue(parent[prefix.Length..],out var pl)||pl.Kind!="object"||
               !manifest.Elements.TryGetValue(p.Uses[0].Id[prefix.Length..],out var sl)||sl.Kind!="schema"){
                reply=new JsonObject{["eligible"]=false};break;
            }
            string path="elements/"+id[prefix.Length..]+".celem";
            // Execute the same three proposal transformations in their original order.
            string empty=CreateDeclaration("object",id);
            string text=EditDeclaration(empty,new JsonObject{["action"]="parent",["value"]=parent});
            string registered=RegisterDeclaration(manifestText,id,"object",path);
            reply=new JsonObject{["eligible"]=true,["text"]=text,["registered"]=registered};break;
        }
        case "prepare":
        {
            string original=Path.GetFullPath(S("original")),candidate=Path.GetFullPath(S("candidate"));
            reply=JsonValue.Create(PrepareCandidateManifest(original,candidate,File.ReadAllText(candidate),request["additions"]!.AsArray()));break;
        }
        case "prepareExistingSchemaObjectRetirement":
        {
            string original=Path.GetFullPath(S("originalProject")),candidate=Path.GetFullPath(S("candidateProject"));
            // The candidate is a fresh host-owned copy. Preparation remains a
            // read-only proposal; only the host may write the returned manifest.
            for(FileSystemInfo? f=new FileInfo(candidate);f is not null;f=f is FileInfo file?file.Directory:((DirectoryInfo)f).Parent)
                if(f.LinkTarget is not null)throw new ArgumentException("Linked candidate manifest refused");
            if(new FileInfo(candidate).Length>1048576)throw new ArgumentException("Bounded candidate manifest required");
            byte[] raw=File.ReadAllBytes(candidate);
            if(raw.Length>1048576)throw new ArgumentException("Bounded candidate manifest required");
            string text=new UTF8Encoding(false,true).GetString(raw.AsSpan().StartsWith(new byte[]{239,187,191})?raw.AsSpan(3):raw.AsSpan());
            string prepared=PrepareCandidateManifest(original,candidate,text,new JsonArray());
            var proof=ExistingSchemaObjectRetirementValidation.Check(original,candidate,request["changes"]!.AsArray(),S("target"),Format,FormatManifest,raw,prepared,restore:request["restore"]?.GetValue<bool>()==true);
            reply=new JsonObject{["preparedManifest"]=prepared,["proof"]=proof};break;
        }
        case "run":
        {
            string project=S("project");var manifest=new Parser(File.ReadAllText(project),project).ParseManifest();if(manifest.Kind!="project"||!manifest.SupportsStandalone)throw new ArgumentException("Selected pack does not support standalone execution");var built=new Builder(project,S("target")).Build();var command=built["run"]!.AsArray().Select(x=>x!.GetValue<string>()).ToArray();
            var start=new System.Diagnostics.ProcessStartInfo(command[0]){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true};foreach(string part in command.Skip(1))start.ArgumentList.Add(part);
            using var process=System.Diagnostics.Process.Start(start)??throw new InvalidOperationException("Preview process did not start.");
            var output=process.StandardOutput.ReadToEndAsync();var errors=process.StandardError.ReadToEndAsync();
            if(!process.WaitForExit(15000)){process.Kill(true);process.WaitForExit();throw new TimeoutException("Preview stopped after 15 seconds.");}
            reply=new JsonObject{["exit"]=process.ExitCode,["stdout"]=output.GetAwaiter().GetResult(),["stderr"]=errors.GetAwaiter().GetResult()};break;
        }
        case "checkBlueprintNode":
        {
            reply = new Builder(S("project"), S("target")).CheckBlueprintNode(S("implementation"), S("bodyTarget"), S("node")); break;
        }
        case "retainConfirmedLink":
        {
            reply=new JsonObject{["retained"]=Builder.RetainConfirmedLink(S("original"),S("candidate"),S("target"))};break;
        }
        case "validateExistingSchemaObjectRetirement":reply=ExistingSchemaObjectRetirementValidation.Check(S("originalProject"),S("candidateProject"),request["changes"]!.AsArray(),S("target"),Format,FormatManifest,restore:request["restore"]?.GetValue<bool>()==true);break;
        case "validateExistingSchemaObjectCreation":reply=ExistingSchemaObjectCreationValidation.Check(S("originalProject"),S("candidateProject"),request["changes"]!.AsArray(),Format,FormatManifest);break;
        case "validatePrimitiveSchemaField":reply=PrimitiveSchemaFieldValidation.Check(S("project"),S("id"),S("relative"),S("baseline"),S("after"),S("target"),Format);break;
        case "validateLongDataOverlay":reply=LongDataOnlyValidation.Check(S("originalProject"),null,S("id"),S("relative"),S("baseline"),S("after"),Format);break;
        case "validateLongDataOnly":reply=LongDataOnlyValidation.Check(S("originalProject"),S("candidateProject"),S("id"),S("relative"),S("baseline"),S("after"),Format);break;
        case "validate":
        {
            string candidate=S("project");var manifest=new Parser(File.ReadAllText(candidate),candidate).ParseManifest();
            if(manifest.Kind=="pack"){foreach(var (name,unit) in manifest.Elements){string path=PackPaths.Owned(Path.GetDirectoryName(candidate)!,unit.Path);var element=new Parser(File.ReadAllText(path),path).ParseElement();if(element.Id!=manifest.Namespace+"::"+name||element.Kind!=unit.Kind)throw new ArgumentException("Pack unit identity mismatch");foreach(var body in element.Bodies.Values)File.ReadAllText(PackPaths.Owned(Path.GetDirectoryName(candidate)!,body.Path));}reply=new JsonObject{["state"]="valid",["level"]="owned-syntax-only",["linkValidated"]=false};break;}
            // Candidate validation is thrown away after Confirm. Reuse only exact
            // contract and imported native implementation keys within the same
            // original project, not declarations, review proofs or link outputs.
            string? artifactCache=null,implementationCache=null;
            try{
                string full=Path.GetFullPath(candidate),candidateRoot=Path.GetDirectoryName(full)!;
                var candidates=Directory.GetParent(candidateRoot);var state=candidates?.Parent;var owner=state?.Parent;
                if(Guid.TryParseExact(Path.GetFileName(candidateRoot),"N",out _)&&candidates?.Name=="candidates"&&state?.Name==".confectory"&&owner is not null){
                    string original=Path.Combine(owner.FullName,Path.GetFileName(full));
                    string? profile=Environment.GetEnvironmentVariable("CONFECTORY_HOME_STORAGE")??Environment.GetEnvironmentVariable("CONFECTORY_ENTRY_STORAGE");
                    string projectIdentity=OperatingSystem.IsWindows()?original.ToUpperInvariant():original;
                    string? cache=profile is not null&&Path.IsPathFullyQualified(profile)&&Directory.Exists(profile)?Path.Combine(profile,"validation-contracts-v1",JsonData.Digest(new[]{projectIdentity,manifest.Namespace})):null;
                    bool NoLinks(string path){for(FileSystemInfo? node=new FileInfo(path);node is not null;node=node is FileInfo f?f.Directory:((DirectoryInfo)node).Parent)if(node.LinkTarget is not null)return false;return true;}
                    if(cache is not null&&NoLinks(full)&&NoLinks(original)&&NoLinks(cache)&&File.Exists(original)&&new FileInfo(original).Length<=1048576&&new Parser(File.ReadAllText(original),original).ParseManifest().Namespace==manifest.Namespace){
                        artifactCache=cache;
                        string importedCache=Path.Combine(profile!,"validation-implementations-v1",JsonData.Digest(new[]{projectIdentity,manifest.Namespace}));
                        if(NoLinks(importedCache))implementationCache=importedCache;
                    }
                }
            }catch{ /* Nonstandard/changed candidate retains fresh validation. */ }
            var builder=new Builder(candidate,S("target"),artifactCache,implementationCache);builder.Validate();builder.Check(builder.Registry.Project.Namespace);builder.Build();
            reply=new JsonObject{["state"]="valid"};break;
        }
        default:throw new ArgumentException("Unknown authoring operation.");
    }
    return JsonSerializer.Serialize(new{ok=true,result=reply});
}
catch(Exception error)
{
    return JsonSerializer.Serialize(new{ok=false,code=error is BuildError build?build.Diagnostic.Code:"AUTHORING",message=error.Message,namespaceDiagnostic=NamespaceDiagnostic.From(error as BuildError)});
}
}
static string CreateDeclaration(string kind,string id)
{
    if(kind is not ("category" or "concept" or "function" or "module" or "object" or "schema" or "enum"))throw new ArgumentException("Unsupported authored kind.");
    string text=$"{kind} {id}"+(kind=="function"?" () -> int":"")+" { }\n";
    new Parser(text,"<new>").ParseElement();return text;
}

static string EditDeclaration(string text,JsonObject edit)
{
    var element=new Parser(text,"<draft>").ParseElement();string id=element.Id,kind=element.Kind;
    if(kind is not ("category" or "concept" or "function" or "module" or "object" or "schema" or "enum" or "implementation"))throw new ArgumentException("Authored declaration required");
    DeclarationAuthoring.Apply(element,edit);
    bool reorder=edit["action"]!.GetValue<string>()=="field-order";
    string formatted=reorder?DeclarationTextMerge.ReorderFields(text,element.Fields.Keys):Format(element);
    var parsed=new Parser(formatted,"<draft>").ParseElement();
    if(parsed.Id!=id||parsed.Kind!=kind)throw new ArgumentException("Stable declaration ID and kind required");
    if(reorder&&!parsed.Fields.Keys.SequenceEqual(element.Fields.Keys))throw new InvalidOperationException("Explicit local field order required");
    return formatted;
}

static string RegisterDeclaration(string source,string id,string kind,string path)
{
    var manifest=new Parser(source,"<draft>").ParseManifest();
    if(!id.StartsWith(manifest.Namespace+"::",StringComparison.Ordinal))throw new ArgumentException("Creation belongs to selected project namespace.");
    string name=id[(manifest.Namespace.Length+2)..];manifest.Elements.Add(name,new(kind,path,new()));
    string text=DeclarationTextMerge.MergeManifest(source,FormatManifest(manifest),FormatManifest);new Parser(text,"<draft>").ParseManifest();return text;
}

static string PrepareCandidateManifest(string original,string candidate,string candidateText,JsonArray additions)
{
    var manifest=new Parser(candidateText,candidate).ParseManifest();
    foreach(var ns in manifest.Registry.Keys.ToArray())
    {
        string originalRoot=Path.GetDirectoryName(original)!,resolved=Path.GetFullPath(Path.Combine(originalRoot,manifest.Registry[ns].Path));
        string prefix=originalRoot.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        if(resolved.StartsWith(prefix,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))resolved=Path.Combine(Path.GetDirectoryName(candidate)!,Path.GetRelativePath(originalRoot,resolved));
        manifest.Registry[ns]=manifest.Registry[ns] with{Path=resolved};
    }
    foreach(var item in additions)
    {
        string path=item!["path"]!.GetValue<string>(),kind=item["kind"]!.GetValue<string>(),id=item["id"]!.GetValue<string>();
        if(!id.StartsWith(manifest.Namespace+"::",StringComparison.Ordinal))throw new ArgumentException("Creation belongs to the selected project namespace.");
        string name=id[(manifest.Namespace.Length+2)..];manifest.Elements.Add(name,new(kind,path,new()));
    }
    return FormatManifest(manifest);
}

static JsonObject InspectDeclaration(string text)
{
    var element=new Parser(text,"<draft>").ParseElement();
    return new JsonObject{["id"]=element.Id,["kind"]=element.Kind,["parent"]=element.Parent,["function"]=element.Function,["descriptionDefined"]=element.DescriptionPresent,["relations"]=DeclaredRelations.Describe(element),["description"]=element.Description,["signature"]=JsonSerializer.SerializeToNode(element.Signature),["editor"]=AlgorithmProjectionOperations.Editor(element),["fields"]=JsonSerializer.SerializeToNode(element.Fields),["data"]=JsonSerializer.SerializeToNode(element.Data),["values"]=JsonSerializer.SerializeToNode(element.Values.ToDictionary(x=>x.Key,x=>x.Value.Value)),["enumValues"]=element.Kind=="enum"?EnumDefinition.Members(element):null};
}

static string Owned(string root,string relative)
{
    string full=Path.GetFullPath(Path.Combine(root,relative));
    if(Path.IsPathRooted(relative)||!full.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))throw new ArgumentException("Editable unit is outside project-owned root.");
    for(string? part=full;part is not null&&part.Length>=root.Length;part=Path.GetDirectoryName(part))
        if((File.Exists(part)||Directory.Exists(part))&&(File.GetAttributes(part)&FileAttributes.ReparsePoint)!=0)throw new ArgumentException("Editable units cannot traverse symlinks.");
    return full;
}
static string Quote(string text)=>JsonSerializer.Serialize(text);
static string Signature(FunctionSignature signature,bool named)=>signature.Format(named);
static string Format(Element element)
{
    var text=new StringBuilder(element.Kind+" "+element.Id);
    if(element.Kind=="implementation")text.Append(" for "+element.Function);
    if(element.Signature is not null)text.Append(" "+Signature(element.Signature,true));
    if(element.Parent is not null)text.Append(" extends "+element.Parent);
    text.AppendLine(" {");
    if(element.DescriptionPresent)text.AppendLine("description "+Quote(element.Description)+";");
    foreach(var value in element.Modules)text.AppendLine("module "+value.Id+";");
    foreach(var value in element.Includes)text.AppendLine("include "+value.Id+";");
    foreach(var (id,value) in element.Requires)text.AppendLine("require "+id+" "+Signature(value.Signature,false)+";");
    foreach(var (id,value) in element.Defaults)text.AppendLine("default "+id+" with "+value.Id+";");
    foreach(var (id,value) in element.Provides)text.AppendLine("provide "+id+" with "+value.Id+";");
    foreach(var value in element.Uses)text.AppendLine("use "+value.Kind+" "+value.Id+";");
    foreach(var value in element.Contains)text.AppendLine("contain "+value.Kind+" "+value.Id+";");
    text.Append(SchemaContracts.FormatDeclarations(element));
    foreach(var (name,value) in element.Values)text.AppendLine("value "+name+" = "+value.Value.GetRawText()+";");
    foreach(var (alias,value) in element.Imports)text.AppendLine("import "+value.Id+" as "+alias+" "+Signature(value.Signature,false)+(value.Scope is null?"":" in "+value.Scope)+";");
    foreach(var (target,value) in element.Bodies)text.AppendLine((value.SourceKind=="blueprint"?"blueprint":"body")+" "+target+" "+Quote(value.Path)+";");
    if(element.Tool is not null)text.AppendLine("tool "+Quote(element.Tool)+";");
    foreach(var (name,value) in element.Options)text.AppendLine("option "+name+" "+Quote(value)+";");
    return text.AppendLine("}").ToString();
}
static string FormatManifest(Manifest manifest)
{
    var text=new StringBuilder(manifest.Kind+" "+manifest.Namespace+" version "+Quote(manifest.Version)+" {\n");
    if(manifest.Description!="")text.AppendLine("description "+Quote(manifest.Description)+";");
    if(manifest.Standalone is not null)text.AppendLine("standalone "+(manifest.Standalone.Value?"true":"false")+";");
    if(manifest.Entry is not null)text.AppendLine("entry "+manifest.Entry+";");
    foreach(var (id,value) in manifest.Registry)text.AppendLine("registry "+id+" "+Quote(value.Path)+";");
    foreach(var (id,value) in manifest.Dependencies)text.AppendLine("dependency "+id+" version "+Quote(value.Version)+";");
    foreach(var (id,value) in manifest.Targets)text.AppendLine("target "+id+" "+value.Id+";");
    foreach(var value in manifest.Always)text.AppendLine("always "+value.Id+";");
    foreach(var (id,value) in manifest.Elements)text.AppendLine("element "+id+" "+value.Kind+" "+Quote(value.Path)+";");
    return text.AppendLine("}").ToString();
}

static JsonObject ReviewSummary(string kind,string before,string after,string? project,string? path)
{
 var changes=new JsonArray();JsonNode? recipeQuantities=null;bool additional=false;
 void Add(string label,JsonNode? oldValue,JsonNode? newValue,bool beforeDefined=true,bool afterDefined=true)=>changes.Add(new JsonObject{["label"]=label,["before"]=oldValue,["after"]=newValue,["beforeDefined"]=beforeDefined,["afterDefined"]=afterDefined});
 string Comments(string text)=>string.Join("\n",System.Text.RegularExpressions.Regex.Matches(text,@"""(?:[^""\\]|\\.)*""|(?<comment>//[^\n]*)").Cast<System.Text.RegularExpressions.Match>().Where(m=>m.Groups["comment"].Success).Select(m=>m.Value));
 JsonNode? Datum(SchemaDatum value)=>value.Kind=="reference"?new JsonObject{["참조 대상"]=value.Reference}:value.Items is not null?new JsonArray(value.Items.Select(Datum).ToArray()):value.Members is not null?new JsonObject(value.Members.Select(x=>new KeyValuePair<string,JsonNode?>(x.Key,Datum(x.Value)))):value.Scalar is not null?JsonNode.Parse(value.Scalar.Value.GetRawText()):null;
 try{
  if(kind is "project" or "pack"){
   var old=new Parser(before,"<review>").ParseManifest();var next=new Parser(after,"<review>").ParseManifest();
   foreach(var pair in next.Registry.ToArray())if(!old.Registry.ContainsKey(pair.Key)){Add("팩 등록",null,JsonValue.Create(pair.Key),false,true);next.Registry.Remove(pair.Key);}
   foreach(var pair in next.Dependencies.ToArray())if(!old.Dependencies.ContainsKey(pair.Key)){Add("프로젝트 의존 팩",null,JsonValue.Create(pair.Key+" · "+pair.Value.Version),false,true);next.Dependencies.Remove(pair.Key);}
   if(old.Entry!=next.Entry){Add("프로젝트 실행 진입점",JsonValue.Create(old.Entry),JsonValue.Create(next.Entry),old.Entry is not null,next.Entry is not null);next.Entry=old.Entry;}
   foreach(var item in next.Elements)if(!old.Elements.ContainsKey(item.Key))Add("프로젝트에 등록",null,JsonValue.Create(item.Key+" · "+item.Value.Kind),false,true);
   foreach(var item in old.Elements)if(!next.Elements.ContainsKey(item.Key))Add("프로젝트 등록 해제",JsonValue.Create(item.Key+" · "+item.Value.Kind),null,true,false);
   foreach(var item in next.Elements)if(old.Elements.TryGetValue(item.Key,out var prior)&&(prior.Path!=item.Value.Path||prior.Kind!=item.Value.Kind))additional=true;
   additional|=!old.Elements.Keys.Where(k=>next.Elements.ContainsKey(k)).SequenceEqual(next.Elements.Keys.Where(k=>old.Elements.ContainsKey(k)));next.Elements=old.Elements;additional|=FormatManifest(next)!=FormatManifest(old)||Comments(before)!=Comments(after);
  }else if(kind is "body" or "blueprint" or "blueprint-node")additional=true;
  else{
   bool created=before.Length==0;var next=new Parser(after,"<review>").ParseElement();var old=created?new Element{Kind=next.Kind,Id=next.Id}:new Parser(before,"<review>").ParseElement();
   if(!created&&kind=="object"&&project is not null&&path is not null&&
      old.Values.GetValueOrDefault("concept")?.Value is { ValueKind: JsonValueKind.String } concept&&concept.GetString()=="recipe")
   {
    try{
     string root=Path.GetDirectoryName(Path.GetFullPath(project))!;
     recipeQuantities=ProjectWindowCatalog.Query(project,null,file=>Owned(root,Path.GetRelativePath(root,file)),
      recipeReview:(old,next,Owned(root,path)))["recipeQuantities"]?.DeepClone();
    }catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException or JsonException or BuildError){
     // An unavailable recipe projection leaves ordinary Review intact.
    }
   }
   if(created)Add(kind=="object"?"개념 생성":kind=="schema"?"스키마 생성":kind=="enum"?"종류 생성":"선언 생성",null,JsonValue.Create(next.Id.Split("::").Last()),false,true);
   // Explain declaration contracts without hiding changes to bodies, tools, identity or comments.
   void Contract(string label,JsonNode? prior,JsonNode? current){if(!JsonNode.DeepEquals(prior,current))Add(label,prior,current,prior is not null,current is not null);}
   JsonNode? Sig(FunctionSignature? signature)=>signature is null?null:JsonValue.Create(Signature(signature,true));
   JsonArray Refs(IEnumerable<ElementReference> refs)=>new(refs.Select(r=>(JsonNode)new JsonObject{["대상"]=r.Id,["종류"]=r.Kind}).ToArray());
   JsonArray Bindings(Dictionary<string,ElementReference> refs)=>new(refs.Select(r=>(JsonNode)new JsonObject{["기능"]=r.Key,["구현"]=r.Value.Id}).ToArray());
   JsonArray Requirements(Dictionary<string,RequiredFunction> refs)=>new(refs.Select(r=>(JsonNode)new JsonObject{["기능"]=r.Key,["계약"]=Sig(r.Value.Signature)}).ToArray());
   JsonArray Imports(Dictionary<string,Import> refs)=>new(refs.Select(r=>(JsonNode)new JsonObject{["별칭"]=r.Key,["기능"]=r.Value.Id,["계약"]=Sig(r.Value.Signature),["범위"]=r.Value.Scope}).ToArray());
   Contract("기능 계약",Sig(old.Signature),Sig(next.Signature));Contract("부모",JsonValue.Create(old.Parent),JsonValue.Create(next.Parent));
   Contract("모듈",Refs(old.Modules),Refs(next.Modules));Contract("포함",Refs(old.Includes),Refs(next.Includes));Contract("필요 기능",Requirements(old.Requires),Requirements(next.Requires));
   Contract("기본 구현",Bindings(old.Defaults),Bindings(next.Defaults));Contract("제공 구현",Bindings(old.Provides),Bindings(next.Provides));Contract("사용 관계",Refs(old.Uses),Refs(next.Uses));Contract("소속 관계",Refs(old.Contains),Refs(next.Contains));Contract("외부 기능",Imports(old.Imports),Imports(next.Imports));
   next.Signature=old.Signature;next.Parent=old.Parent;next.Modules=old.Modules;next.Includes=old.Includes;next.Requires=old.Requires;next.Defaults=old.Defaults;next.Provides=old.Provides;next.Uses=old.Uses;next.Contains=old.Contains;next.Imports=old.Imports;
   if(old.Description!=next.Description||old.DescriptionPresent!=next.DescriptionPresent)Add("설명",old.DescriptionPresent?JsonValue.Create(old.Description):null,next.DescriptionPresent?JsonValue.Create(next.Description):null,old.DescriptionPresent,next.DescriptionPresent);
   JsonNode? FolderLabel(JsonNode? value){if(value is null)return null;string location=value.GetValue<string>();return JsonValue.Create(location.Length==0?"Root":location.Split("::")[^1]);}
   if(kind=="enum"){
    var priorMembers=EnumDefinition.Members(old);var nextMembers=EnumDefinition.Members(next);
    JsonArray MemberLabels(JsonArray rows)=>new(rows.Select(row=>(JsonNode)new JsonObject{["이름"]=row!["name"]!.DeepClone(),["항목 값 ID"]=row["id"]!.DeepClone(),["아이콘"]=row["icon"]?.ToString() is string icon&&icon.Length>0?(RasterIcon.IsImage(icon)?"로컬 이미지":icon):"기본 아이콘"}).ToArray());
    if(!JsonNode.DeepEquals(priorMembers,nextMembers))Add("종류 항목",MemberLabels(priorMembers),MemberLabels(nextMembers));
   }
   JsonNode? OpeningViewLabel(JsonNode? value)=>value?.ToString() switch{
    null=>JsonValue.Create("기본 화면"),
    "element-view-card"=>JsonValue.Create("읽기 전용 카드"),
    "element-view-table"=>JsonValue.Create("읽기 전용 표"),
    _=>value
   };
   foreach(string name in old.Values.Keys.Union(next.Values.Keys)){if(kind=="enum"&&name is (EnumDefinition.ProfileKey or EnumDefinition.MembersKey))continue;var a=old.Values.TryGetValue(name,out var av)?JsonNode.Parse(av.Value.GetRawText()):null;var b=next.Values.TryGetValue(name,out var bv)?JsonNode.Parse(bv.Value.GetRawText()):null;if(a is not null&&b is not null&&JsonNode.DeepEquals(a,b)&&a.ToJsonString()!=b.ToJsonString())additional=true;if(kind=="view"&&name=="editorMain"){if(!JsonNode.DeepEquals(a,b))Add("프로젝트 시작 화면",OpeningViewLabel(a),OpeningViewLabel(b));continue;}if(old.Values.ContainsKey(name)!=next.Values.ContainsKey(name)||!JsonNode.DeepEquals(a,b))Add(name=="editorFolder"?"분류 위치":name=="editorName"?"표시 이름":"값 · "+name,name=="editorFolder"?FolderLabel(a):a,name=="editorFolder"?FolderLabel(b):b,old.Values.ContainsKey(name),next.Values.ContainsKey(name));}
   foreach(string name in old.Data.Keys.Union(next.Data.Keys)){var a=old.Data.TryGetValue(name,out var av)?Datum(av):null;var b=next.Data.TryGetValue(name,out var bv)?Datum(bv):null;if(a is not null&&b is not null&&JsonNode.DeepEquals(a,b)&&a.ToJsonString()!=b.ToJsonString())additional=true;if(old.Data.ContainsKey(name)!=next.Data.ContainsKey(name)||!JsonNode.DeepEquals(a,b))Add("필드 값 · "+name,a,b,old.Data.ContainsKey(name),next.Data.ContainsKey(name));}
   foreach(string name in old.Fields.Keys.Union(next.Fields.Keys)){JsonNode? Field(SchemaField? f)=>f is null?null:JsonValue.Create(f.Type+" · "+f.Kind+" · "+f.Cardinality);var a=Field(old.Fields.GetValueOrDefault(name));var b=Field(next.Fields.GetValueOrDefault(name));if(!JsonNode.DeepEquals(a,b))Add("필드 정의 · "+name,a,b,old.Fields.ContainsKey(name),next.Fields.ContainsKey(name));}
   additional|=!old.Values.Keys.Where(k=>next.Values.ContainsKey(k)).SequenceEqual(next.Values.Keys.Where(k=>old.Values.ContainsKey(k)))||!old.Data.Keys.Where(k=>next.Data.ContainsKey(k)).SequenceEqual(next.Data.Keys.Where(k=>old.Data.ContainsKey(k)))||!old.Fields.Keys.Where(k=>next.Fields.ContainsKey(k)).SequenceEqual(next.Fields.Keys.Where(k=>old.Fields.ContainsKey(k)));next.Description=old.Description;next.DescriptionPresent=old.DescriptionPresent;next.Values=old.Values;next.Data=old.Data;next.Fields=old.Fields;
   additional|=Format(next)!=Format(old)||Comments(before)!=Comments(after);
  }
 }catch{additional=true;}
 if(changes.Count==0&&before!=after)additional=true;
 var summary=new JsonObject{["changes"]=changes,["additionalChanges"]=additional};
 if(recipeQuantities is not null)summary["recipeQuantities"]=recipeQuantities;
 return summary;
}
