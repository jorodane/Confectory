using System.Linq;
internal static class EffectiveMetadata
{
 public static System.Text.Json.Nodes.JsonObject Query(string project,string manifestText,string id,string text,Func<Confectory.Core.Manifest,string> format,Func<string,string> read,System.Text.Json.Nodes.JsonArray? drafts=null,bool schemaView=false,bool validateObjects=false,bool observeSources=false,bool definitionTypes=false,bool nativeTypes=false,string? nativeFunction=null,bool schemaReuseProof=false,System.Text.Json.Nodes.JsonArray? modelIds=null,Confectory.Core.Registry? installation=null,ExactMetadataReadPass? readPass=null,bool reuseCaptured=false,bool optionalOwnershipPaths=false)
 {
  string temporary=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"confectory-effective-"+Guid.NewGuid().ToString("N"));
  try
  {
   if(manifestText.Length>1048576||text.Length>1048576)throw new ArgumentException("Effective metadata budget exceeded.");
   string root=System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(project))!;
   var manifest=new Confectory.Core.Parser(manifestText,"<draft-manifest>").ParseManifest();
   if(!id.StartsWith(manifest.Namespace+"::",StringComparison.Ordinal))throw new ArgumentException("Selected draft must belong to the root owner namespace.");
   string local=id[(manifest.Namespace.Length+2)..];if(!manifest.Elements.TryGetValue(local,out var locator))throw new ArgumentException("Selected declaration has no owned locator.");
   string path=Confectory.Core.PackPaths.Owned(root,locator.Path);var selected=new Confectory.Core.Parser(text,path).ParseElement();
   if(selected.Id!=id||selected.Kind!=locator.Kind)throw new ArgumentException("Selected draft identity/kind mismatch.");
   // The complete proof includes every lexical path from this manifest.
   // A lower bound that already exceeds the publication budget makes the
   // optional model unavailable before constructing the registry.
   const int propertyProofBudget=128;
   if(modelIds is not null&&manifest.Elements.Count>propertyProofBudget){
    var localPaths=new System.Collections.Generic.HashSet<string>(OperatingSystem.IsWindows()?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal);
    foreach(var entry in manifest.Elements.Values)
     if(localPaths.Add(System.IO.Path.GetFullPath(System.IO.Path.Combine(root,entry.Path)))&&localPaths.Count>propertyProofBudget)
      throw new ArgumentException("Prepared ownership proof exceeds workspace budget");
   }
   long observationBytes=0;var observed=new System.Collections.Generic.Dictionary<string,string>(OperatingSystem.IsWindows()?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal);
   bool indexValidation=readPass?.IndexValidation==true&&schemaView&&validateObjects&&observeSources&&(schemaReuseProof||readPass.SchemaValidation)&&modelIds is null&&!definitionTypes&&!nativeTypes&&installation is null&&(drafts?.Count??0)==0;
   var exactCandidate=indexValidation&&reuseCaptured?readPass!.Candidate(project,manifestText,id,selected):null;
   if(exactCandidate is not null)foreach(var pair in exactCandidate.Observed){observed.Add(pair.Key,pair.Value);observationBytes+=System.Text.Encoding.UTF8.GetByteCount(pair.Value);}

   System.Collections.Generic.HashSet<string>? rowPaths=null;
   var initialCheckedPaths=indexValidation?new System.Collections.Generic.HashSet<string>(observed.Comparer):null;
   void NoLinks(string path,System.Collections.Generic.HashSet<string>? checkedPaths=null){if(observeSources)for(System.IO.FileSystemInfo? entry=new System.IO.FileInfo(path);entry is not null;entry=entry is System.IO.FileInfo file?file.Directory:((System.IO.DirectoryInfo)entry).Parent){if(checkedPaths is not null&&!checkedPaths.Add(entry.FullName))break;if(entry.LinkTarget is not null)throw new System.ArgumentException("Slot context cannot traverse links");}}
   string Observe(string path){
    path=System.IO.Path.GetFullPath(path);rowPaths?.Add(path);NoLinks(path,initialCheckedPaths);
    string value=readPass is null?read(path):readPass.Read(path,read,reuseCaptured);if(observeSources){if(observed.TryGetValue(path,out string? previous)&&previous!=value)throw new System.InvalidOperationException("Slot context changed during reading");if(!observed.ContainsKey(path)){observationBytes+=System.Text.Encoding.UTF8.GetByteCount(value);if(observed.Count>=2048||observationBytes>16777216)throw new System.ArgumentException("Slot context observation budget");}observed[path]=value;}return value;
   }
   foreach(var ns in manifest.Registry.Keys.ToArray())
   {
    var registration=manifest.Registry[ns];string registered=System.IO.Path.GetFullPath(System.IO.Path.Combine(root,registration.Path));Observe(registered);
    manifest.Registry[ns]=registration with{Path=registered};
   }
   string sourceKind=manifest.Kind;manifest.Kind="project";
   string candidate=System.IO.Path.Combine(temporary,"project.cpack");if(installation is null){System.IO.Directory.CreateDirectory(temporary);System.IO.File.WriteAllText(candidate,format(manifest));}
   // Each projection has its own effective registry and bounded byte reader;
   // only an exact before/after transaction may reuse registration metadata.
   // No persistent document, project or permission result survives the request.
   long bytesRead=0;int filesRead=0;
   byte[] Read(string path){byte[] bytes=System.Text.Encoding.UTF8.GetBytes(path==candidate?read(path):Observe(path));bytesRead+=bytes.Length;if(bytes.Length>1048576||bytesRead>16777216||++filesRead>2048)throw new ArgumentException("Effective metadata read budget");return bytes;}
   var statistics=new Confectory.Core.BuildStatistics();var documents=new Confectory.Core.Documents("",statistics,Read,readPass?.Parsed);
   var exactRegistry=exactCandidate?.Registration.ExactReadCandidate(candidate,documents,statistics);
   if(exactRegistry is not null)readPass!.RegistrationReused=true;
   var registry=installation is null?(exactRegistry??new Confectory.Core.Registry(candidate,documents,statistics)):installation.ProjectOverlay(project,manifest);
   registry.Paths[manifest.Namespace]=System.IO.Path.GetFullPath(project);
   // Public per-query declaration cache overlays only this explicitly owned draft.
   if(exactCandidate is not null)foreach(var pair in exactCandidate.Elements)if(pair.Key!=id)registry.Elements.Add(pair.Key,pair.Value);
   registry.Elements[id]=selected;var overlayIds=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal){id};int budget=text.Length;
   foreach(var item in drafts??new System.Text.Json.Nodes.JsonArray()){
    string ownedId=item!["id"]!.GetValue<string>(),source=item["text"]!.GetValue<string>();budget+=source.Length;
    if(budget>1048576||overlayIds.Count>=256||!ownedId.StartsWith(manifest.Namespace+"::",StringComparison.Ordinal)||!overlayIds.Add(ownedId))throw new ArgumentException("Owned draft overlay budget/identity mismatch.");
    if(!manifest.Elements.TryGetValue(ownedId[(manifest.Namespace.Length+2)..],out var ownedLocator))throw new ArgumentException("Draft overlay locator missing.");
    var owned=new Confectory.Core.Parser(source,Confectory.Core.PackPaths.Owned(root,ownedLocator.Path)).ParseElement();if(owned.Id!=ownedId||owned.Kind!=ownedLocator.Kind)throw new ArgumentException("Draft overlay identity/kind mismatch.");registry.Elements[ownedId]=owned;
   }
   var planner=new Confectory.Core.Planner(registry,"metadata");
   // A signature edit must preserve contracts of unselected owned modules too.
   // Module validates requirements/defaults without selecting providers or executing bodies.
   var dependents=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);int validated=0;
   if(validateObjects)foreach(var declaration in manifest.Elements){
    string owned=manifest.Namespace+"::"+declaration.Key;
    if(declaration.Value.Kind is not ("object" or "schema" or "module" or "implementation")||exactCandidate is not null&&!exactCandidate.Dependents.Contains(owned))continue;
    if(indexValidation&&!reuseCaptured)registry.TrackValidationReads(dependency=>{if(dependency==id)dependents.Add(owned);});
    try{
     if(declaration.Value.Kind is "object" or "schema"){Confectory.Core.SchemaContracts.Validate(registry,owned);if(declaration.Value.Kind=="schema")InformationDefaults.Stored(registry,owned);}
     else if(declaration.Value.Kind=="module"){
      // Each tracked root gets a fresh planner so cached module/structural
      // results cannot hide any dependency from the inverse index.
      (indexValidation&&!reuseCaptured?new Confectory.Core.Planner(registry,"metadata"):planner).Module(owned);
     }else{var implementation=registry.Get(owned,"implementation");if(implementation.Function is not null)registry.Implementation(implementation.Function,owned,owned,implementation.Loc);}
     validated++;
    }finally{if(indexValidation&&!reuseCaptured)registry.TrackValidationReads(null);}
   }
   if(exactCandidate is not null)readPass!.Revalidated=validated;

   System.Text.Json.Nodes.JsonArray Observations(){
    var observations=new System.Text.Json.Nodes.JsonArray();bool defer=indexValidation&&!reuseCaptured;
    if(defer)readPass!.Defer(observed);
    var checkedPaths=reuseCaptured||indexValidation?new System.Collections.Generic.HashSet<string>(observed.Comparer):null;
    foreach(var input in observed.OrderBy(p=>p.Key,StringComparer.Ordinal)){
     if(!defer){
      if(reuseCaptured||indexValidation)NoLinks(input.Key,checkedPaths);
      string actual=read(input.Key);if(actual!=input.Value)throw new System.InvalidOperationException("Slot context changed after validation");
      if(reuseCaptured)readPass?.Checked(input.Key,actual);
     }
     observations.Add(new System.Text.Json.Nodes.JsonObject{["path"]=input.Key,["hash"]=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(input.Value))).ToLowerInvariant()});
    }
    return observations;
   }
   System.Text.Json.Nodes.JsonNode OwnershipPaths(){
    // Registry.Register checks ownership even for declarations not loaded by
    // this projection. A reuse proof must cover those lexical paths as well.
    var paths=new System.Collections.Generic.HashSet<string>(OperatingSystem.IsWindows()?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal);
    foreach(var pack in registry.Packs){
     string packPath=registry.Paths[pack.Key],packRoot=System.IO.Path.GetDirectoryName(packPath)!;
     paths.Add(packPath);
     foreach(var registeredLocator in pack.Value.Elements.Values){
      string full=System.IO.Path.GetFullPath(System.IO.Path.Combine(packRoot,registeredLocator.Path)),relative=System.IO.Path.GetRelativePath(packRoot,full);
      if(System.IO.Path.IsPathRooted(relative)||relative==".."||relative.StartsWith(".."+System.IO.Path.DirectorySeparatorChar,StringComparison.Ordinal))throw new ArgumentException("Schema proof requires lexical ownership");
      paths.Add(full);if(paths.Count>2048)throw new ArgumentException("Schema ownership proof budget");
     }
    }
    var checkedPaths=new System.Collections.Generic.HashSet<string>(paths.Comparer);
    foreach(string full in paths)for(System.IO.FileSystemInfo? node=new System.IO.FileInfo(full);node is not null;node=node is System.IO.FileInfo file?file.Directory:((System.IO.DirectoryInfo)node).Parent){if(!checkedPaths.Add(node.FullName))break;if(node.LinkTarget is not null)throw new ArgumentException("Schema proof cannot traverse links");}
    return System.Text.Json.JsonSerializer.SerializeToNode(paths.OrderBy(x=>x,StringComparer.Ordinal))!;
   }
   System.Text.Json.Nodes.JsonObject Project(string id,string text,Confectory.Core.Element selected){
   var effective=registry.Effective(id);var descriptionSource=selected;while(!descriptionSource.DescriptionPresent&&descriptionSource.Parent is not null)descriptionSource=registry.Get(descriptionSource.Parent,descriptionSource.Kind,descriptionSource.Id,descriptionSource.Loc);
var module=effective.Kind=="module"?planner.Module(id):planner.ModulesFor(id);
   // Keep declaration provenance separate from the applied module card that can show it.
   var appliedModuleIds=schemaView&&effective.Kind=="object"
       ?effective.Modules.Select(reference=>reference.Id).Distinct(StringComparer.Ordinal).ToArray()
       :[];
   var values=new System.Text.Json.Nodes.JsonArray();foreach(var pair in effective.Values.OrderBy(p=>p.Key,StringComparer.Ordinal))values.Add(new System.Text.Json.Nodes.JsonObject{["field"]=pair.Key,["value"]=System.Text.Json.JsonSerializer.SerializeToNode(pair.Value.Value),["origin"]=pair.Value.Origin});
   var requirements=new System.Text.Json.Nodes.JsonArray();foreach(var pair in module.Required.OrderBy(p=>p.Key,StringComparer.Ordinal))
   {
    var defaults=new System.Text.Json.Nodes.JsonArray();if(module.Defaults.TryGetValue(pair.Key,out var choices))foreach(var choice in choices.OrderBy(p=>p.Key,StringComparer.Ordinal))defaults.Add(new System.Text.Json.Nodes.JsonObject{["implementation"]=choice.Key,["origin"]=choice.Value.Origin});
    // Module requirements constrain positional types/modes; the function owns pin names.
    // Read its public declaration only. Never infer names from a selected provider body.
    var requiredFunction=registry.Get(pair.Key,"function",pair.Value.Origin,pair.Value.Loc);var requiredSignature=requiredFunction.Signature??throw new System.ArgumentException("Required function must declare its named signature");if(!pair.Value.Signature.Matches(requiredSignature))throw new System.ArgumentException("Required module and function signatures differ");
    var requirement=new System.Text.Json.Nodes.JsonObject{["function"]=pair.Key,["signature"]=System.Text.Json.JsonSerializer.SerializeToNode(requiredSignature),["moduleSignature"]=System.Text.Json.JsonSerializer.SerializeToNode(pair.Value.Signature),["origin"]=pair.Value.Origin,["defaults"]=defaults};
    if(appliedModuleIds.Length>0&&!appliedModuleIds.Contains(pair.Value.Origin,StringComparer.Ordinal))
    {
     var owners=appliedModuleIds.Where(applied=>planner.Module(applied).Required.TryGetValue(pair.Key,out var inherited)
         &&inherited.Origin==pair.Value.Origin).Take(2).ToArray();
     if(owners.Length==1) requirement["appliedModule"]=owners[0];
    }
    requirements.Add(requirement);
   }
   var providers=new System.Text.Json.Nodes.JsonArray();foreach(var pair in effective.Provides.OrderBy(p=>p.Key,StringComparer.Ordinal)){
    var provider=new System.Text.Json.Nodes.JsonObject{["function"]=pair.Key,["implementation"]=pair.Value.Id,["origin"]=pair.Value.Origin};
    try{var body=registry.Implementation(pair.Key,pair.Value.Id,pair.Value.Origin??id,pair.Value.Loc);provider["contract"]=new System.Text.Json.Nodes.JsonObject{["status"]="valid",["signature"]=System.Text.Json.JsonSerializer.SerializeToNode(body.Signature),["targets"]=System.Text.Json.JsonSerializer.SerializeToNode(body.Bodies.Keys.Order(StringComparer.Ordinal).ToArray()),["parent"]=registry.Get(pair.Value.Id,"implementation",pair.Value.Origin??id,pair.Value.Loc).Parent,["bodyOrigins"]=new System.Text.Json.Nodes.JsonObject(body.Bodies.Select(b=>System.Collections.Generic.KeyValuePair.Create<string,System.Text.Json.Nodes.JsonNode?>(b.Key,System.Text.Json.Nodes.JsonValue.Create(b.Value.Origin))))};}
    catch(Confectory.Core.BuildError error){provider["contract"]=new System.Text.Json.Nodes.JsonObject{["status"]="invalid",["code"]=error.Diagnostic.Code,["message"]=error.Diagnostic.Message};}
    providers.Add(provider);
   }
   var modules=new System.Text.Json.Nodes.JsonArray();foreach(var reference in effective.Modules)modules.Add(new System.Text.Json.Nodes.JsonObject{["id"]=reference.Id,["origin"]=reference.Origin});
   var ownFunctions=new System.Text.Json.Nodes.JsonArray();if(effective.Kind=="schema")foreach(var member in effective.Contains.Where(reference=>reference.Kind=="function")){
    var method=registry.Get(member.Id,"function",member.Origin??id,member.Loc);string source=drafts?.FirstOrDefault(row=>row?["id"]?.ToString()==method.Id)?["text"]?.GetValue<string>()??Observe(method.Loc.File);string name=method.Values.TryGetValue("editorName",out var display)&&display.Value.ValueKind==System.Text.Json.JsonValueKind.String?display.Value.GetString()!:method.Id.Split("::")[^1];
    ownFunctions.Add(new System.Text.Json.Nodes.JsonObject{["id"]=method.Id,["origin"]=member.Origin??id,["name"]=name,["icon"]=method.Values.TryGetValue("editorIcon",out var methodIcon)&&methodIcon.Value.ValueKind==System.Text.Json.JsonValueKind.String&&(methodIcon.Value.GetString()!.Length<=64||RasterIcon.IsImage(methodIcon.Value.GetString()!))?methodIcon.Value.GetString():null,["description"]=method.Description,["returnName"]=FunctionReturnName.Read(method),["argumentNames"]=FunctionArgumentNames.Read(method),["signature"]=System.Text.Json.JsonSerializer.SerializeToNode(method.Signature),["nativeTypeNames"]=method.Signature is null?new System.Text.Json.Nodes.JsonObject():FunctionNativeTypes.Labels(registry,method.Signature,method.Id),["hash"]=Confectory.Core.JsonData.HashBytes(System.Text.Encoding.UTF8.GetBytes(source)),["parent"]=method.Parent,["writable"]=member.Origin==id&&method.Parent is null&&method.Id.StartsWith(id+"_Function_",StringComparison.Ordinal)&&manifest.Elements.TryGetValue(method.Id[(manifest.Namespace.Length+2)..],out var methodLocator)&&methodLocator.Kind=="function"&&methodLocator.Path=="elements/"+method.Id[(manifest.Namespace.Length+2)..]+".celem"});
   }
   var schemaFields=effective.Kind=="object"?Confectory.Core.SchemaContracts.Fields(registry,id):effective.Fields;
   var functionContracts=new System.Text.Json.Nodes.JsonObject();foreach(var pair in schemaFields.Where(p=>p.Value.Kind=="function")){var fn=registry.Get(pair.Value.Type,"function",pair.Value.Origin,pair.Value.Loc);functionContracts[pair.Key]=new System.Text.Json.Nodes.JsonObject{["id"]=fn.Id,["signature"]=System.Text.Json.JsonSerializer.SerializeToNode(fn.Signature)};}
   // The declaration that attaches a schema is distinct from the schema definition and a local value override.
   var fieldSources=new System.Text.Json.Nodes.JsonObject();
   if(effective.Kind=="object")foreach(var use in effective.Uses.Where(x=>x.Kind=="schema"))foreach(var field in registry.Effective(use.Id).Fields)fieldSources[field.Key]=use.Origin??id;
   else foreach(var field in schemaFields)fieldSources[field.Key]=field.Value.Origin;
   string DefinitionSource(string schemaId)=>schemaId==id?text:drafts?.FirstOrDefault(row=>row?["id"]?.ToString()==schemaId)?["text"]?.GetValue<string>()??Observe(registry.Get(schemaId,"schema").Loc.File);
   var schemaModel=schemaView?SchemaModel(registry,effective,schemaFields,DefinitionSource):null;
   if(schemaModel?["validation"]?["status"]?.ToString()=="valid" && selected.Kind=="object"
      && selected.Parent is string parentId && parentId.StartsWith(manifest.Namespace+"::",StringComparison.Ordinal))
   {
    var inherited = InheritedScalarValues(registry, selected, parentId, schemaFields, manifest.Namespace);
    if(inherited.Count>0) schemaModel["inheritedScalarValues"]=inherited;
   }
   if(schemaModel is not null)schemaModel["ownedDefinitions"]=OwnedInformationDefinitions.Project(registry,selected,schemaFields,sourceId=>sourceId==id?text:drafts?.FirstOrDefault(row=>row?["id"]?.ToString()==sourceId)?["text"]?.GetValue<string>()??Observe(registry.Get(sourceId).Loc.File));
   if(schemaModel is not null)schemaModel["ownedArchives"]=OwnedInformationDefinitions.Archives(registry,selected,schemaFields,sourceId=>sourceId==id?text:drafts?.FirstOrDefault(row=>row?["id"]?.ToString()==sourceId)?["text"]?.GetValue<string>()??Observe(registry.Get(sourceId).Loc.File));
   // The diagnostic is a count of actual read-document entries which
   // coincide with declared body paths, not a count of body declarations.
   // Resolve/check each body locator once against its actual owner; the
   // old nested scan repeated that same ownership check for every read
   // file. Retain ordinal path comparison and duplicate read multiplicity.
   int bodyReads=0;
   if(registry.Statistics.ReadDocuments.Count!=0){
    var bodyPaths=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
    foreach(var element in registry.Elements.Values)
     foreach(var body in element.Bodies.Values)
      bodyPaths.Add(Confectory.Core.PackPaths.Owned(System.IO.Path.GetDirectoryName(element.Loc.File)!,body.Path));
    bodyReads=registry.Statistics.ReadDocuments.Count(bodyPaths.Contains);
   }
   var result=new System.Text.Json.Nodes.JsonObject{["scope"]="effective-metadata",["status"]="available",["id"]=id,["description"]=effective.Description,["descriptionOrigin"]=descriptionSource.DescriptionPresent?descriptionSource.Id:null,["sourceKind"]=sourceKind,["fields"]=System.Text.Json.JsonSerializer.SerializeToNode(schemaFields),["fieldSources"]=fieldSources,["functionContracts"]=functionContracts,["schemaModel"]=schemaModel,["data"]=System.Text.Json.JsonSerializer.SerializeToNode(effective.Data),["values"]=values,["modules"]=modules,["requirements"]=requirements,["providers"]=providers,["providerSelection"]="not-performed",["declarationsLoaded"]=System.Text.Json.JsonSerializer.SerializeToNode(registry.Elements.Keys.Order(StringComparer.Ordinal).ToArray()),["registeredManifests"]=registry.Packs.Count,["bodyReads"]=bodyReads,["draftOverlayIDs"]=System.Text.Json.JsonSerializer.SerializeToNode(overlayIds.Order(StringComparer.Ordinal).ToArray()),["dependencySource"]="root-owned-drafts-and-confirmed-registered-files"};
   result["ownFunctions"]=ownFunctions;
   if(definitionTypes)result["definitionTypes"]=FieldTypes.Project(registry,id,sourceId=>sourceId==id?text:drafts?.FirstOrDefault(row=>row?["id"]?.ToString()==sourceId)?["text"]?.GetValue<string>()??Observe(registry.Get(sourceId).Loc.File));
   if(nativeTypes)result["nativeTypes"]=FunctionNativeTypes.Project(registry,id,sourceId=>sourceId==id?text:drafts?.FirstOrDefault(row=>row?["id"]?.ToString()==sourceId)?["text"]?.GetValue<string>()??Observe(registry.Get(sourceId).Loc.File),Observe);
   if(nativeTypes&&nativeFunction is not null)result["nativeFunctionEdit"]=FunctionNativeEdits.Project(registry,id,nativeFunction,Observe);
   if(modelIds is null&&observeSources)result["observations"]=Observations();
   if(modelIds is null&&schemaReuseProof)result["ownershipPaths"]=OwnershipPaths();
   else if(modelIds is null&&optionalOwnershipPaths){
    try{result["ownershipPaths"]=OwnershipPaths();}
    catch(Exception error) when(error is ArgumentException or System.IO.IOException or UnauthorizedAccessException){/* Keep the ordinary projection. */}
   }
   return result;
   }
   if(modelIds is null){var projection=Project(id,text,selected);registry.ValidateExactRegistration();
    if(indexValidation&&!reuseCaptured&&projection["schemaModel"]?["validation"]?["status"]?.ToString()=="valid")readPass!.Remember(project,manifestText,id,selected,registry,observed,dependents,validated);
    return projection;}
   if(modelIds.Count is <1 or >32||drafts?.Count>0||!schemaView||!schemaReuseProof||!observeSources||validateObjects||definitionTypes||nativeTypes)throw new ArgumentException("Bounded clean property model required");
   // The workspace only accepts a prepared model with the complete bounded
   // ownership proof (128 paths). Construct that exact canonical proof before
   // the optional per-owner projections, after Registry has validated the scope.
   // An oversized proof never produces a model; ordinary opening still uses
   // the existing full schema path, and no authorization result is cached.
   if(registry.Packs.Values.Sum(pack=>(long)pack.Elements.Count+1)>propertyProofBudget&&OwnershipPaths().AsArray().Count>propertyProofBudget)throw new ArgumentException("Prepared ownership proof exceeds workspace budget");
   var output=new System.Text.Json.Nodes.JsonArray();var ids=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);

   var commonPaths=observed.Keys.ToArray();
   foreach(var value in modelIds){
    rowPaths=new(commonPaths,observed.Comparer);
    registry.BeginReadProjection(dependency=>{var parts=dependency.Split("::",StringSplitOptions.None);var full=Confectory.Core.PackPaths.Owned(System.IO.Path.GetDirectoryName(registry.Paths[parts[0]])!,registry.Packs[parts[0]].Elements[parts[1]].Path);rowPaths.Add(full);if(!observed.ContainsKey(full))Observe(full);});
    planner=new Confectory.Core.Planner(registry,"metadata");
    string owner=value!.GetValue<string>();
    if(!ids.Add(owner)||!owner.StartsWith(manifest.Namespace+"::",StringComparison.Ordinal)||!manifest.Elements.TryGetValue(owner[(manifest.Namespace.Length+2)..],out var record)||record.Kind is not ("object" or "schema"))throw new ArgumentException("Unique directly owned property model required");
    string source=Observe(Confectory.Core.PackPaths.Owned(root,record.Path));
    var owned=registry.Get(owner,record.Kind);if(owner==id&&source!=text)throw new InvalidOperationException("Source changed");
    var row=Project(owner,source,owned);row["sourceText"]=source;row["dependencyPaths"]=System.Text.Json.JsonSerializer.SerializeToNode(rowPaths);output.Add(row);
    if(output.ToJsonString().Length>524288)throw new ArgumentException("Property model output budget");
   }
   return new System.Text.Json.Nodes.JsonObject{["rows"]=output,["observations"]=Observations(),["ownershipPaths"]=OwnershipPaths()};

  }
  catch(Confectory.Core.BuildError error){return new System.Text.Json.Nodes.JsonObject{["scope"]="effective-metadata",["status"]="unavailable",["id"]=id,["code"]=error.Diagnostic.Code,["message"]=error.Diagnostic.Message,["namespaceDiagnostic"]=NamespaceDiagnostic.From(error)};}
  catch(Exception error){return new System.Text.Json.Nodes.JsonObject{["scope"]="effective-metadata",["status"]="unavailable",["id"]=id,["code"]="METADATA_UNAVAILABLE",["message"]=error.Message};}
  finally{if(System.IO.Directory.Exists(temporary))System.IO.Directory.Delete(temporary,true);}
 }
 // Read the same effective parent data that becomes visible after removing a local override.
 static System.Text.Json.Nodes.JsonObject InheritedScalarValues(Confectory.Core.Registry registry,Confectory.Core.Element selected,
  string parentId,System.Collections.Generic.Dictionary<string,Confectory.Core.SchemaField> fields,string ownerNamespace)
 {
  var values=new System.Text.Json.Nodes.JsonObject();
  if(selected.Data.Count==0) return values;
  var parent=registry.Effective(parentId);
  var parentFields=Confectory.Core.SchemaContracts.Fields(registry,parentId);
  try { Confectory.Core.SchemaContracts.Validate(registry,parentId); }
  catch(Confectory.Core.BuildError) { return values; }
  foreach(var name in selected.Data.Keys)
  {
   if(fields.TryGetValue(name,out var local) && local.Kind=="general" && local.Cardinality=="single"
      && parentFields.TryGetValue(name,out var inherited) && inherited.Origin==local.Origin
      && parent.Data.TryGetValue(name,out var datum) && datum.Kind=="general"
      && datum.Origin.StartsWith(ownerNamespace+"::",StringComparison.Ordinal)
      && datum.Scalar is System.Text.Json.JsonElement scalar)
    values[name]=scalar.GetRawText();
  }
  return values;
 }

 static System.Text.Json.Nodes.JsonObject SchemaModel(Confectory.Core.Registry registry,Confectory.Core.Element element,System.Collections.Generic.Dictionary<string,Confectory.Core.SchemaField> fields,Func<string,string> definitionSource)
 {
  var schemas=new System.Text.Json.Nodes.JsonObject();var functions=new System.Text.Json.Nodes.JsonObject();var implementations=new System.Text.Json.Nodes.JsonObject();var enums=new System.Text.Json.Nodes.JsonObject();
  var sourceHashes=new System.Collections.Generic.Dictionary<string,string>(StringComparer.Ordinal);
  System.Text.Json.Nodes.JsonNode Fields(System.Collections.Generic.Dictionary<string,Confectory.Core.SchemaField> items){var result=new System.Text.Json.Nodes.JsonObject();foreach(var pair in items){var field=pair.Value;var definition=registry.Effective(field.Origin);string label=pair.Key;if(definition.Values.TryGetValue("editorFieldName_"+pair.Key,out var display)&&display.Value.ValueKind==System.Text.Json.JsonValueKind.String)label=display.Value.GetString()!;if(!sourceHashes.TryGetValue(field.Origin,out string? hash)){hash=Confectory.Core.JsonData.HashBytes(System.Text.Encoding.UTF8.GetBytes(definitionSource(field.Origin)));sourceHashes[field.Origin]=hash;}result[pair.Key]=new System.Text.Json.Nodes.JsonObject{["cardinality"]=field.Cardinality,["kind"]=field.Kind,["type"]=field.Type,["origin"]=field.Origin,["displayName"]=label,["schemaHash"]=hash};if(definition.Values.TryGetValue("editorFieldIcon_"+pair.Key,out var icon)&&icon.Value.ValueKind==System.Text.Json.JsonValueKind.String&&(icon.Value.GetString()!.Length<=64||RasterIcon.IsImage(icon.Value.GetString()!)))result[pair.Key]!["icon"]=icon.Value.GetString();}return result;}
  void Contracts(System.Collections.Generic.Dictionary<string,Confectory.Core.SchemaField> items)
  {
   foreach(var field in items.Values){
    if(field.Kind=="function"){var fn=registry.Get(field.Type,"function",field.Origin,field.Loc);functions[fn.Id]=System.Text.Json.JsonSerializer.SerializeToNode(fn.Signature,Confectory.Core.JsonData.Options);}
    else if(field.Kind=="enum"){var choice=registry.Get(field.Type,"enum",field.Origin,field.Loc);enums[field.Type]=Confectory.Core.EnumDefinition.Members(choice);}
    else if(field.Kind=="compound"){
     if(schemas.ContainsKey(field.Type))continue;
     new Confectory.Core.Planner(registry,"metadata").Structural(field.Type);var schema=registry.Effective(registry.Get(field.Type,"schema",field.Origin,field.Loc).Id);
     schemas[field.Type]=new System.Text.Json.Nodes.JsonObject{["fields"]=Fields(schema.Fields)};Contracts(schema.Fields);
    }
   }
  }
  void Associations(System.Collections.Generic.Dictionary<string,Confectory.Core.SchemaField> items,System.Collections.Generic.Dictionary<string,Confectory.Core.SchemaDatum> data)
  {
   foreach(var pair in items){if(!data.TryGetValue(pair.Key,out var datum))continue;var field=pair.Value;
    foreach(var value in field.Cardinality=="multiple"?(datum.Items??[]):new System.Collections.Generic.List<Confectory.Core.SchemaDatum>{datum}){
     if(field.Kind=="compound"&&value.Members is not null)Associations(registry.Effective(field.Type).Fields,value.Members);
     if(field.Kind!="function"||value.Reference is null)continue;
     string key=System.Text.Json.JsonSerializer.Serialize(new[]{field.Type,value.Reference,value.Origin});
     try{var body=registry.Implementation(field.Type,value.Reference,value.Origin,value.Loc);implementations[key]=new System.Text.Json.Nodes.JsonObject{["status"]="valid",["id"]=body.Id,["function"]=body.Function,["targets"]=System.Text.Json.JsonSerializer.SerializeToNode(body.Bodies.Keys.Order(StringComparer.Ordinal).ToArray())};}
     catch(Confectory.Core.BuildError error){implementations[key]=new System.Text.Json.Nodes.JsonObject{["status"]="invalid",["code"]=error.Diagnostic.Code,["message"]=error.Message};}
    }
   }
  }
  var projectedData=element.Data;System.Text.Json.Nodes.JsonObject? information=null;if(element.Kind=="schema"){var defaults=InformationDefaults.Resolve(registry,element.Id);projectedData=defaults.Values;information=new(){["complete"]=defaults.Complete,["sources"]=System.Text.Json.JsonSerializer.SerializeToNode(defaults.Sources.Order(StringComparer.Ordinal).ToArray())};}Contracts(fields);Associations(fields,projectedData);
  System.Text.Json.Nodes.JsonObject validation;
  try{Confectory.Core.SchemaContracts.Validate(registry,element.Id);validation=new System.Text.Json.Nodes.JsonObject{["status"]="valid"};}
  catch(Confectory.Core.BuildError error){validation=new System.Text.Json.Nodes.JsonObject{["status"]="invalid",["code"]=error.Diagnostic.Code,["message"]=error.Message};}
  return new System.Text.Json.Nodes.JsonObject{["id"]=element.Id,["kind"]=element.Kind,["information"]=information,["validation"]=validation,["fields"]=Fields(fields),["data"]=System.Text.Json.JsonSerializer.SerializeToNode(projectedData,Confectory.Core.JsonData.Options),["enums"]=enums,["schemas"]=schemas,["functions"]=functions,["implementations"]=implementations,["targets"]=System.Text.Json.JsonSerializer.SerializeToNode(registry.Project.Targets.Keys.Order(StringComparer.Ordinal).ToArray()),["executionAuthorized"]=false};
 }

}
