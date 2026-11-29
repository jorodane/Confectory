import {createLocalChatDevelopment} from './local-chat-development.js';
import {createResourcePreviews} from './resource-previews.js';
import {createResourceBrowser} from './resource-browser.js';
import {createWorkerBadges} from './worker-badges.js';
import {browserIconMarkup,createStandaloneBrowserData,localIconImage} from './browser-data.js';
import {openGlyphPopover} from './glyph-popover.js';
import {createRunExports} from './run-exports.js';
import {createRunWindows} from './run-windows.js';
import {createBattleLog} from './battle-log.js';
import {createElementEditors} from './elements.js';
import {createRawOwnerSaves} from './element-raw-save.js';
import {createElementInstances} from './element-instances.js';
import {mountBrowserShell,updateBrowserTitlePath,mountBrowserCommitActions,updateBrowserCommitActions} from './browser-shell.js';
import {createPackManager} from './pack-manager.js';
import {createAppTitlebar} from './app-titlebar.js';
import {createMobileShell} from './mobile-shell.js';
import {createV508Views} from './v508-views.js';
import {createMcpBridge} from './mcp-bridge.js';
import {createHelperAgentsUI} from './helper-agents.js';
import {createBrowserProjection} from './browser-projection.js';
import {WebView,connectLocal} from './web-ui.js';
import {createActualWorkspace} from './workspace-host.js';
import {createInventoryUI} from './inventory.js';
import {createHomePreferences} from './home-preferences.js';
import {createBrowserReferenceHover,createReferenceGestures} from './references.js';
import {createDeclarationEditors} from './declarations.js';
import {createRelationsMap} from './relations.js';
import {createInstantTables} from './tables.js';
import {createSourceConflicts} from './conflicts.js';
import {createDraftHistory} from './history.js';
import {createBuildJobs} from './builds.js';
import {createNodeTasks} from './node-tasks.js';
import {createBlueprint} from './blueprint.js';
import {createPlacedTextFind} from './find.js';
import {createWorkspaceFinder} from './workspace-finder.js';
import {createFinderContent} from './finder-content.js';
import {createContextActions} from './context-actions.js';
const $=(s,root=document)=>root.querySelector(s), $$=(s,root=document)=>[...root.querySelectorAll(s)];
const esc=s=>String(s??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
// Native input owns its DOM target until the browser has delivered click/drop.
// Only the list surfaces below defer replacement; state and authority continue
// updating normally, and actions resolve the live project/qualified ID.
let pointerPresentation=null;
function releasePointerPresentation(gesture=pointerPresentation){
 if(!gesture||gesture.releasing)return;gesture.releasing=true;
 setTimeout(()=>{if(pointerPresentation===gesture)pointerPresentation=null;for(const [root,render] of gesture.renders)if(root.isConnected)render();},0);
}
document.addEventListener('pointerdown',e=>{
 if(!e.isPrimary)return;releasePointerPresentation();
 if(!e.target.closest('.browser-view,.window[data-key="packs"],#pack-manager-view'))return;
 pointerPresentation={target:e.target,pointer:e.pointerId,drag:false,releasing:false,renders:new Map()};
},true);
document.addEventListener('dragstart',e=>{if(pointerPresentation?.target&&e.target.contains(pointerPresentation.target))pointerPresentation.drag=true;},true);
for(const event of ['pointerup','pointercancel'])document.addEventListener(event,e=>{const gesture=pointerPresentation;if(gesture?.pointer===e.pointerId&&!gesture.drag)releasePointerPresentation(gesture);},true);
for(const event of ['dragend','drop'])document.addEventListener(event,()=>releasePointerPresentation(),true);
window.addEventListener('blur',()=>releasePointerPresentation());
function deferPointerPresentation(root,render){const gesture=pointerPresentation;if(!gesture||!root.contains(gesture.target))return false;gesture.renders.set(root,render);return true;}
let startupDecided=false,startupVisible=false;
const idleWaiters=new Set();
let runtimeStatusRead=null;
let restorePrimaryStatusPlan=null;
function beginRestorePrimaryStatus(state,bindings,layouts){
 const previous=restorePrimaryStatusPlan;previous?.finish(null);restorePrimaryStatusPlan=null;
 const schema=state.schema,id=schema?.id;
 const owners=bindings.filter(b=>b.mode==='properties').map(b=>b.id);
 if(schema?.kind!=='object'||state.draft?.id!==id||!owners.some(owner=>!(state.preparedPropertyModels||[]).some(row=>row.id===owner))||!layouts.some(row=>row.key==='schema'&&!row.hidden&&row.meta?.id===id))return null;
 let resolve;const promise=new Promise(done=>{resolve=done;});
 const plan={id,scope:state.projectId,generation:view.generation,activation:view.scope?.projectActivation,schema:JSON.stringify(schema),promise,claimed:false,finish:proof=>{resolve(proof);if(restorePrimaryStatusPlan===plan)restorePrimaryStatusPlan=null;}};
 restorePrimaryStatusPlan=plan;return plan;
}
function claimRestorePrimaryStatus(w,schema){
 const plan=restorePrimaryStatusPlan;
 const live=()=>plan&&current.projectId===plan.scope&&view.generation===plan.generation&&view.scope?.projectActivation===plan.activation&&windows.get('schema')===w&&w.elementSchema?.id===plan.id&&!w.el.hidden&&JSON.stringify(current.schema)===plan.schema;
 if(!plan||plan.claimed||w.key!=='schema'||schema.id!==plan.id||JSON.stringify(schema)!==plan.schema||!live())return null;
 plan.claimed=true;
 return async()=>{const status=await plan.promise;if(restorePrimaryStatusPlan===plan)restorePrimaryStatusPlan=null;return live()&&typeof plan.version==='string'&&JSON.stringify(current.draftVersion)===plan.version&&JSON.stringify((current.preparedPropertyModels||[]).find(row=>row.id===plan.id))===plan.schema?status:null;};
}

function backgroundRuntimeRead(action){if(runtimeStatusRead)return runtimeStatusRead.then(()=>backgroundRuntimeRead(action));if(busy)return Promise.resolve(false);const pending=Promise.resolve().then(()=>busy?false:action()).finally(()=>{if(runtimeStatusRead===pending)runtimeStatusRead=null;});runtimeStatusRead=pending;return pending;}
function whenIdle(){return busy?new Promise(resolve=>idleWaiters.add(resolve)):Promise.resolve();}
// work() deliberately declines a second concurrent action. A queued read must
// wait for admission rather than cache an undefined result as a failed status.
let projectMenuRead=null,projectRestoreMenu=null,placedFinderRead=null;
function canFindPlacedDuringRead(){
 return !!(page==='work'&&busy&&placedFinderRead?.activation&&placedFinderRead.project===current?.projectId&&placedFinderRead.generation===view.generation&&
  placedFinderRead.activation===view.scope?.projectActivation&&!actualWorkspace.loading&&!actualWorkspace.officeFinder()&&!$('.modal[aria-modal="true"]'));
}
function canOpenProjectMenuDuringRead(){
 const permit=actualWorkspace.loading?projectRestoreMenu:projectMenuRead;
 return !!(busy&&permit&&permit.project===current?.projectId&&permit.generation===view.generation&&permit.activation===view.scope?.projectActivation&&
  (actualWorkspace.loading||!inventoryRequest&&!windows.get('browser')?.browserFilterRequest));
}
async function readElementStatus(fn,reuseRevision,detachedAlive=null){const scope=current.projectId;for(let attempt=0;attempt<6;attempt++){await whenIdle();if(current.projectId!==scope)throw Error('변경 상태를 읽을 프로젝트가 바뀌었습니다. 입력은 유지됩니다.');let started=false,failure,result;const accepted=reuseRevision?.()===true;await work(async()=>{started=true;try{result=await fn();}catch(error){failure=error;}},'',{flushWorkspace:false,progress:'객체 변경 상태를 확인하는 중…',independentBodyAlive:detachedAlive,useCurrentRevision:accepted,allowProjectMenu:accepted});if(started){if(failure)throw failure;return result;}}throw Error('변경 상태 조회를 시작하지 못했어요. 창을 다시 열어 확인해 주세요. 입력은 유지됩니다.');}

let independentBodyInput=null;
function allowIndependentBodyInput(alive){
 if(draft?.kind==='body'&&current.draft?.id===draft.id&&current.draft?.revision===draft.revision&&alive())independentBodyInput={projectId:current.projectId,id:draft.id,revision:draft.revision,alive};
}
let draft=null,dirty=false,busy=false,current=null,recovering=null,participantSnapshot="",yogiSelectionCleanup=null,panelInspection=null,yogiRestoration=0;
let draftYogiDrag=null,draftYogi=null;
const conversations=new Map(),helperTalkInputs=new Map(),helperTalkGenerations=new Map(),yogiText=new Map();
const contextActionsUI=createContextActions({contextMenu,modal,work,toast,get current(){return current},get view(){return view},get busy(){return busy},target:()=>targetChoices.get(current.projectId)||current.runTarget});
const projectInformationInputs=new Map(),helperProfileInputs=new Map(),helperGlobalInputs=new Map();
const declarationInputs=new Map(),conflictInputs=new Map(),blueprintInputs=new Map();
const retained=new Map(),schemaInputs=new Map(),helperMemoryInputs=new Map(),directions=new Map(),targetChoices=new Map(),reviewSelections=new Map(),viewInputs=new Map();
function brand(){return v508.brand();}

const homePreferences=createHomePreferences({$,canSave:()=>!!current&&!busy,save:preferences=>saveHomePreferences({preferences})});
globalThis.confectoryFlushHomePreferences=()=>homePreferences.flush();
async function saveHomePreferences(input){for(let attempt=0;attempt<3;attempt++){await view.update();try{return await view.call('saveHomePreferences',input);}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}}
const browserProjection=createBrowserProjection({get current(){return current},get activation(){return view.scope?.projectActivation}});
const workerBadges=createWorkerBadges({current:()=>current,projection:browserProjection,windows:()=>windows,helpers:()=>helpers,esc,avatar,open:h=>showParticipant(h)});
const inventoryUI=createInventoryUI({$, $$, esc,projection:browserProjection,path:w=>updateBrowserTitlePath(w,{contextMenu}),open:row=>openBrowserDefinition(row),enter:(w,id)=>enterBrowserParent(w,id),home:()=>homePreferences.value,homeChanged:()=>homePreferences.changed(),get current(){return current},load:()=>loadLocalInventory(),render:key=>renderObjects(key),workingCopy:w=>showWorkingCopy(w),persist:()=>actualWorkspace.schedule()});
async function readBrowserRelations(refreshPrepared=false,includeInventory=false){const scope=current.projectId,generation=view.generation,id=current.draft?.id,primary=windows.get('schema'),activation=view.scope?.projectActivation,alive=()=>current.projectId===scope&&view.generation===generation&&view.scope?.projectActivation===activation;
 // Working-copy filtering can omit the schema projection without changing the
 // selected owner. An explicit map reload must refresh that still-bound window.
 const retainedSchema=()=>refreshPrepared&&primary&&windows.get('schema')===primary&&!primary.el.hidden&&primary.elementScope===scope&&primary.elementSchema?.id===id;
 const mode=current.schema?.id===id||retainedSchema()?'schema':current.declaration?.id===id?'inspectDeclaration':null;try{await readCurrentView(includeInventory?'localInventory':'relationsMap',{...(includeInventory?{relations:true}:{}),prepareProperties:!(current.preparedPropertyModels||[]).length},alive);
 const w=windows.get('schema'),prepared=w?.preparedModel;if(prepared&&prepared.project===scope&&alive()){
  const fresh=(current.preparedPropertyModels||[]).find(row=>row.id===prepared.schema.id);
  if(fresh)elementEditors.show(fresh);
  else if(refreshPrepared){
   const owner=prepared.schema.id,live=()=>alive()&&windows.get('schema')===w&&w.preparedModel===prepared;
   if(current.draft?.id!==owner)await readCurrentView('select',{id:owner},live);
   await readCurrentView('schema',{id:owner},live);if(live()&&current.schema?.id===owner)elementEditors.show(current.schema);
  }
 }
 }finally{if(mode&&alive()&&current.draft?.id===id&&(mode!=='schema'||current.schema?.id!==id)&&(!primary||windows.get('schema')===primary))await readCurrentView(mode,{id},()=>alive()&&current.draft?.id===id&&(!primary||windows.get('schema')===primary));}}
let inventoryRequest=null;
function loadLocalInventory(relations=false){const scope=current?.projectId;if(inventoryRequest?.scope===scope){inventoryRequest.relations||=relations;return;}const request={scope,relations};inventoryRequest=request;controls();const load=()=>{if(inventoryRequest!==request)return;if(current?.projectId!==scope){inventoryRequest=null;controls();return;}if(busy){setTimeout(load,50);return;}browserProjection.retry();work(async()=>{await view.call('localInventory',{});if(scope&&request.relations&&current?.projectId===scope)await readBrowserRelations();},'실제 로컬 registry 목록').finally(()=>{if(inventoryRequest===request)inventoryRequest=null;controls();if(scope&&current?.projectId===scope)ensureBrowserInventory();});};setTimeout(load,0);}
function declarationValuesOnly(sections){return Object.fromEntries(Object.entries(sections||{}).map(([name,value])=>[name,name.startsWith('object-implementation:')?{value:typeof value?.value==='string'?value.value:'',mode:value?.mode==='reference'?'reference':'blank',reference:typeof value?.reference==='string'?value.reference:'',catalog:value?.catalog==='registered'?'registered':'owned',query:typeof value?.query==='string'?value.query.slice(0,256):'',page:Number.isInteger(value?.page)&&value.page>=0&&value.page<=1000000?value.page:0}:name==='module-new'||name.startsWith('module-function:')||name.startsWith('object-provider:')?{value:value?.value}:value]));}
const packManager=createPackManager({esc,defer:deferPointerPresentation,canvas:()=>$('#workspace'),project:()=>actualWorkspace.project,catalog:()=>current.inventory,load:()=>loadLocalInventory(),connect:()=>connectInstalledPack(),persist:()=>actualWorkspace.schedule(),toast});
let projectOpenPerformance=null;
const actualWorkspace=createActualWorkspace({createWorkspaceObject:kind=>{const declaration={Concept:'object',Info:'schema',Enum:'enum',Feature:'function',Module:'module'}[kind];if(declaration)declarationDialog(declaration);else toast('종류 생성은 아직 지원하지 않아요.');},createWorkspaceVariation:row=>variationDialog(row),openObjectTable:at=>tablesUI.custom(null,at),showPackManager:active=>{packManager.show(active);if(active&&!current.inventory)loadLocalInventory();},
 $, $$, esc, toast, modal, contextMenu, unsupported,controls,resourceCreateMenu:(w,event,parent)=>resourceBrowser.createMenu(w,event,parent),
 officeParticipants:()=>visibleParticipantHelpers(),observeOffice:()=>loadLocalInventory(true),projection:browserProjection,openBrowser:openHierarchyBrowser,openDeclaration:id=>{const row=browserProjection.rows().find(row=>row.id===id);return row?openBrowserDefinition(row):act('select',{id});},
 get current(){return current},get page(){return page},get isBusy(){return busy},preparedPrimaryId:()=>{const prepared=windows.get('schema')?.preparedModel;return prepared?.selectionActive&&prepared.project===current.projectId&&prepared.generation===view.generation?prepared.schema.id:null;},captureYogi:()=>captureYogiPresentation(),clearYogi:()=>clearYogiPresentation(),restoreYogi:row=>restoreYogiPresentation(row),capturePanels:()=>captureParticipantPanels(),restorePanels:panels=>restoreParticipantPanels(panels),clearPanels:()=>$$('.participant-expanded-card').forEach(card=>card.remove()),
 select:id=>act('select',{id}),objectContext:(id,event,w)=>{if(w?.elementBrowser?.context){w.elementBrowser.context(event,id);return;}const unit=browserProjection.rows().find(unit=>unit.id===id)||current.units.find(unit=>unit.id===id);if(unit?.owned===false)openBrowserDefinition(unit);else if(unit)objectActions(event,unit);},
 browser:(group,key='browser')=>{const w=browser(key);if(w.meta.group!==group){w.meta.group=group;w.browserFilterRestored=false;browser(key);}return w},
 placeBrowserElements,blueprint:meta=>meta.blueprintV508?declarationEditors.restoreAuthor(meta):blueprintUI.restore(meta),blueprintCode:meta=>blueprintUI.restoreCode(meta),nodeTasks:meta=>nodeTasksUI.restore(meta),builds:meta=>buildsUI.restore(meta),history:meta=>historyUI.restore(meta),conflict:meta=>conflictsUI.restore(meta),definition:meta=>showReferenceDefinition(null,meta),map:meta=>relationsUI.open(meta,false),table:(definition,meta)=>tablesUI.open(definition,meta,false),discovery:meta=>tablesUI.discovery(null,meta,false),custom:meta=>tablesUI.custom(meta,false),schema:()=>showSchema(),review:()=>showReview(),declaration:()=>restoreDeclarationWindow(),editor:()=>editor(),targets:()=>showTargets(),run:(key,meta)=>runWindowsUI.restore(key,meta),beforeCloseWindow:(w,close)=>resourceBrowser.beforeClose(w)||resourcePreviews.beforeClose(w)||runWindowsUI.beforeClose(w,close),resourcePreview:meta=>resourcePreviews.restore(meta),runExport:meta=>runExportsUI.restore(meta),renderObjects,
 battleLog:(key,meta)=>battleLogUI.restore(key,meta),worker:id=>restoreWorkerPanel(id),connections:()=>showConnections(),packs:()=>packWindow(),duplicateBrowser:w=>duplicateBrowser(w),render:()=>{editor();renderObjects();renderEditorViews();},renderViews:()=>renderEditorViews(),
 beginRestorePrimaryStatus,restoreBindings:restoreWorkspaceBindings,takeProjectOpenPerformance:state=>{const intent=projectOpenPerformance;projectOpenPerformance=null;return view.performanceEnabled&&intent?.listing===state.listingId?intent.start:null;},performanceStart:()=>view.performanceEnabled?performance.now():null,performanceMark:(stage,start)=>{if(start!==null&&view.performanceEnabled)view.performanceMark(stage,'restore',start);},setWorkspaceStatus:text=>{const status=$('#workspace-save-state');if(status&&status.textContent!==text)status.textContent=text;},
 captureInputs:cached=>({blueprint:[...blueprintInputs].filter(([key])=>key.startsWith(current.projectId+'|')).map(([key,{basis,...value}])=>[key,value]),source:current?.projectId?{dirty,draft:dirty?draft:null,text:$('#source')?.value??cached?.body.querySelector('#source')?.value??retained.get(current.projectId)?.text??''}:null,conflicts:[...conflictInputs].filter(([key])=>key.startsWith(current.projectId+'|')),schema:[...schemaInputs].filter(([key])=>key.startsWith(current.projectId+'|')),declarations:[...declarationInputs].filter(([key])=>key.startsWith(current.projectId+'|')).map(([key,sections])=>[key,declarationValuesOnly(sections)]),views:[...viewInputs].filter(([key])=>key.startsWith(current.projectId+'|')),talk:[...helperTalkInputs].filter(([key])=>key.startsWith(current.projectId+'|')),memory:[...helperMemoryInputs].filter(([key])=>key.startsWith(current.projectId+'|')),chatBasis:current.chatDraftBasis,chat:conversations.get(current.projectId)??current.chatDraft??'',direction:directions.get(current.projectId)??'',yogiText:yogiText.get(current.projectId)??null,target:targetChoices.get(current.projectId)??null}),
 restoreInputs:inputs=>{for(const [key,value] of inputs.blueprint||[])if(key.startsWith(current.projectId+'|'))blueprintInputs.set(key,{...value,basis:null});if((current.targets||[]).includes(inputs.target))targetChoices.set(current.projectId,inputs.target);for(const [key,value] of inputs.talk||[])helperTalkInputs.set(key,value);for(const [key,value] of inputs.memory||[])helperMemoryInputs.set(key,value);const chatBasis=current.chatDraftBasis,restoreChat=inputs.chatBasis===chatBasis||(!inputs.chatBasis&&chatBasis?.endsWith(':missing'));conversations.set(current.projectId,(restoreChat?inputs.chat:undefined)??current.chatDraft??'');directions.set(current.projectId,inputs.direction??'');if(inputs.yogiText!==null&&inputs.yogiText!==undefined)yogiText.set(current.projectId,inputs.yogiText);for(const [key,value] of inputs.conflicts||[])if(key.startsWith(current.projectId+'|'))conflictInputs.set(key,value);for(const [key,value] of inputs.schema||[])schemaInputs.set(key,value.copySavedBasis?{...value,restoredCopyReceipt:true}:value);for(const [key,value] of inputs.declarations||[])if(key.startsWith(current.projectId+'|'))declarationInputs.set(key,declarationValuesOnly(value));for(const [key,value] of inputs.views||[])viewInputs.set(key,value);if(inputs.source?.dirty){draft=inputs.source.draft;dirty=true;retained.set(current.projectId,inputs.source);}},
 save:async(presentation,scope)=>{try{
  // A rejected transport revision executed no checkpoint. Preserve the same private snapshot and owner.
  for(let attempt=0;;attempt++){if(current?.projectId!==scope)throw Error('작업 공간 소유 프로젝트가 바뀌었습니다.');if(attempt)await view.update();if(current?.projectId!==scope)throw Error('작업 공간 소유 프로젝트가 바뀌었습니다.');try{await view.call('savePresentation',{presentation},{completion:true});break;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}
 }catch(error){$('#workspace-save-state')?.replaceChildren(document.createTextNode('배치 저장 실패'));throw error;}},
});
const workspaceRuntime=actualWorkspace.runtime,windows=workspaceRuntime.state.windows;
const {openWindow,placeWindow,clampWindow,setupWindowDrag,snapWindow,closeWindow,saveLayouts}=workspaceRuntime;
const resourcePreviews=createResourcePreviews({modal,flush:()=>actualWorkspace.flush(),accept:reply=>resourceBrowser.acceptContent(reply),work:async(...args)=>{await whenIdle();while(busy)await whenIdle();return work(...args);},get current(){return current},get view(){return view},windows,openWindow,close:w=>closeWindow(w.key),persist:()=>actualWorkspace.schedule()});
const resourceBrowser=createResourceBrowser({modal,flush:()=>actualWorkspace.flush(),close:w=>closeWindow(w.key),metadata:(items,revision)=>resourcePreviews.metadata(items,revision),open:(row,owns)=>resourcePreviews.open(row,owns),esc,get current(){return current},get view(){return view},get busy(){return busy},get restoring(){return actualWorkspace.loading},windows,projectBrowser:key=>workspaceRuntime.isProjectBrowserKey(key),trackDrag:(...args)=>workspaceRuntime.trackWorkspaceDrag(...args),scale:()=>actualWorkspace.project?.workspaceView.scale||1,persist:()=>actualWorkspace.schedule(),contextMenu,toast,openParent:openResourceParent,switchGroup:switchBrowserGroup,idle:whenIdle,work:async(...args)=>{await whenIdle();while(busy)await whenIdle();return work(...args);}});
const browserReferences=createBrowserReferenceHover({get projectId(){return current?.projectId},projection:browserProjection});
const elementEditorAPI={performanceStart:()=>view.performanceEnabled?performance.now():null,performanceMark:(stage,operation,start)=>{if(start!==null&&view.performanceEnabled)view.performanceMark(stage,operation,start);},directSaveAllowed:directPropertySaveAllowed,directSave:directPropertySave,recipeQuantityEditor,editInformationBodies:(...args)=>declarationEditors.editInformationBodies(...args),moduleAuthor:(...args)=>declarationEditors.moduleAuthor(...args),raw:{selectionSource:(...args)=>rawOwnerSaves.selectionSource(...args),pending:id=>rawOwnerSaves.pending(id),has:id=>rawOwnerSaves.has(id),save:(...args)=>rawOwnerSaves.save(...args),discard:(...args)=>rawOwnerSaves.discard(...args)},ownerAuthorInputs:blueprintInputs,persistOwnerInputs:()=>actualWorkspace.flushInputs(),recoverOwnerEditsInWork:(...args)=>declarationEditors.recoverOwnerEditsInWork(...args),saveOwnerEditsInWork:(...args)=>declarationEditors.saveOwnerEditsInWork(...args),hasOwnerAttempt:(...args)=>declarationEditors.hasOwnerAttempt(...args),discardOwnerAttemptInWork:(...args)=>declarationEditors.discardOwnerAttemptInWork(...args),$, $$,esc,modal,inputs:schemaInputs,projection:browserProjection,classificationPending:(ids,except)=>blueprintPending(ids,true,except),otherPending:(ids,except)=>blueprintPending(ids,false,except),openSlotInWork:(...args)=>declarationEditors.openSlotInWork(...args),openCopyInWork:(...args)=>declarationEditors.openCopyInWork(...args),copyDrafts:(...args)=>declarationEditors.copyDrafts(...args),copyDiscardSnapshot:(...args)=>declarationEditors.copyDiscardSnapshot(...args),validateCopyDiscard:(...args)=>declarationEditors.validateCopyDiscard(...args),discardCopies:(...args)=>declarationEditors.discardCopies(...args),discardCopiesInWork:(...args)=>declarationEditors.discardCopiesInWork(...args),saveCopiesInWork:(...args)=>declarationEditors.saveCopiesInWork(...args),recoverCopiesInWork:(...args)=>declarationEditors.recoverCopiesInWork(...args),hasCopyAttempt:(...args)=>declarationEditors.hasCopyAttempt(...args),get current(){return current},get view(){return view},get busy(){return busy},get dirty(){return dirty},windows,openWindow,setupWindowDrag,work,whenIdle,readStatus:readElementStatus,claimRestorePrimaryStatus,toast,persist:()=>actualWorkspace.schedule(),valueJson:schemaValueJson,valueText:schemaValueText,reference:openDefinitionTarget,open:id=>openElementInstance(id),readElements:readBrowserElements,editElement:editBrowserCell,browserSaved:id=>{browserData.saved(id);for(const w of windows.values())if(w.elementScope===current.projectId)w.elementBrowser?.saved?.();},captureBrowserDiscard,finishBrowserDiscard,classify:(moves,alive)=>moveBrowserFolders(moves,alive,moves[0].id),refreshClassification:removalRefresh,rename:renameBrowserElement,remove:requestBrowserRemoval,removeOwnFunction,removeOwnImplementation,removeModuleImplementation,undoOwnFunction,archiveAction:informationArchiveAction,move:(input,alive)=>input.moves?moveBrowserElements(input.moves,alive):moveBrowserElement(input,alive),dragSelection:()=>workspaceRuntime.state.workspaceDragPayload,startDrag:(e,rows,alive)=>{if(alive()){workspaceRuntime.startObjectEditorDrag(e,rows[0],rows,current.projectId);workspaceRuntime.state.workspaceDragPayload.sourceProofs=rows.map(value=>{const row=browserProjection.rows().find(row=>row.id===value.id);return {id:value.id,revision:row?.revision,hash:row?.textHash};});}},endDrag:()=>workspaceRuntime.endWorkspaceDrag(),detail:openElementDetail,createVariation:createBrowserVariation,contextMenu,review:id=>{let target=targetChoices.get(current.projectId)||current.runTarget;if(!(current.targets||[]).includes(target)){if(current.targets?.length===1)targetChoices.set(current.projectId,current.targets[0]);else{showTargets();throw Error('프로젝트가 선언한 검증 대상을 선택해 주세요.');}}return reviewSelected(id);},trackDrag:(...args)=>workspaceRuntime.trackWorkspaceDrag(...args)};
// The prepared primary window has local inputs but no implicit write
// selection. Every existing editor action first acquires the actual owner
// and checks the complete displayed revision/shape, then uses normal Save.
async function bindPreparedPrimary(){
 const w=windows.get('schema'),prepared=w?.preparedModel;if(!prepared)return;
 const alive=()=>current.projectId===prepared.project&&view.generation===prepared.generation&&view.scope?.projectActivation===prepared.activation&&windows.get('schema')===w&&w.elementSchema?.id===prepared.schema.id;
 if(!alive())throw Error('편집할 프로젝트나 객체가 바뀌었습니다. 입력은 유지됩니다.');
 if(dirty&&current.draft?.id!==prepared.schema.id)throw Error('다른 소스의 미적용 입력을 먼저 처리해 주세요. 입력은 유지됩니다.');
 if(current.draft?.id!==prepared.schema.id)await readCurrentView('select',{id:prepared.schema.id},alive);
 await readCurrentView('schema',{id:prepared.schema.id},alive);
 if(!alive()||JSON.stringify(current.schema)!==JSON.stringify(prepared.schema)){
  const error='객체 또는 참조 스키마가 변경됐습니다. 다시 읽어 주세요. 입력은 유지됩니다.';const target=w.body.querySelector('[data-element-error]');if(target)target.textContent=error;throw Error(error);
 }
 w.preparedModel=null;
}
const primaryElementEditorAPI=Object.create(elementEditorAPI);
primaryElementEditorAPI.work=(action,...args)=>work(async()=>{await bindPreparedPrimary();return action();},...args);
const elementEditors=createElementEditors(primaryElementEditorAPI);
const browserData=createStandaloneBrowserData(Object.assign(Object.create(elementEditorAPI),{render:key=>renderObjects(key),open:row=>row&&openBrowserDefinition(row)}));
// Local instances reserve presentation slots only. Actual host ownership
// is established by the ordinary openEditorView admission before an edit.
const preparedDetached=new Map(),preparedDetachedTransitions=new Map(),retainedPreparedDetached=new Map();
const invalidatedPreparedAttempts=new Set();let invalidatedPreparedFlight=false;
function retainPreparedDetachedScope(){
 const project=current?.projectId;if(!project)return;
 const rows=[...preparedDetached.values()].filter(value=>value.project===project&&!value.binding).map(value=>structuredClone(value.row));
 retainedPreparedDetached.delete(project);if(rows.length)retainedPreparedDetached.set(project,rows);
 while(retainedPreparedDetached.size>4)retainedPreparedDetached.delete(retainedPreparedDetached.keys().next().value);
}
function restorePreparedDetachedScope(state){
 if(!state.projectId)return;const cached=retainedPreparedDetached.get(state.projectId);retainedPreparedDetached.delete(state.projectId);if(!cached)return;
 for(const row of cached){
  const schema=(state.preparedPropertyModels||[]).find(value=>value.id===row.id),draft=state.preparedPropertyDrafts?.[row.id];
  if(!schema||!draft||JSON.stringify(schema)!==JSON.stringify(row.schema)||draft.sourceIdentity!==row.draft.sourceIdentity||draft.revision!==row.draft.revision||draft.text!==row.draft.text||(state.editorViews||[]).some(value=>value.view===row.view))continue;
  const local={...row,authorBinding:'local:'+crypto.randomUUID()};preparedDetached.set(row.view,{project:state.projectId,generation:view.generation,activation:view.scope?.projectActivation,row:local,binding:false});
 }
}
function mergePreparedDetached(state){
 const rows=[...(state.editorViews||[])];
 for(const [token,transition] of preparedDetachedTransitions)if(!rows.some(row=>row.authorBinding===transition.actual.authorBinding))preparedDetachedTransitions.delete(token);
 for(const [slot,pending] of preparedDetached){
  if(pending.project!==state.projectId){preparedDetached.delete(slot);continue;}
  const actual=rows.find(row=>row.view===slot);
  if(actual){if(pending.binding&&actual.id===pending.row.id&&actual.mode==='properties')preparedDetachedTransitions.set(pending.row.authorBinding,{actual,verified:false});else queueMicrotask(()=>toast('독립 창 슬롯이 다른 실제 연결로 바뀌었습니다. 이전 입력은 유지됩니다.'));preparedDetached.delete(slot);continue;}
  rows.push(pending.row);
 }
 return preparedDetached.size?{...state,editorViews:rows}:state;
}
async function bindPreparedDetached(row){
 const existing=preparedDetachedTransitions.get(row.authorBinding);
 if(existing?.verified){const actual=current.editorViews.find(value=>value.view===row.view&&value.id===row.id&&value.authorBinding===existing.actual.authorBinding);if(actual)return actual;}
 const pending=preparedDetached.get(row.view),scope=current.projectId;
 const alive=()=>current.projectId===scope&&view.generation===pending?.generation&&view.scope?.projectActivation===pending?.activation&&preparedDetached.get(row.view)===pending;
 if(!pending||pending.row.authorBinding!==row.authorBinding||!alive())throw Error('독립 창의 준비된 대상이 바뀌었습니다. 입력은 유지됩니다.');
 pending.binding=true;
 try{
  if((view.state.editorViews||[]).some(value=>value.view===row.view))throw Error('독립 창 슬롯이 바뀌었습니다. 입력은 유지됩니다.');
  await editorCursorCall('openEditorView',{view:row.view,id:row.id,viewMode:'properties',preparedRevision:row.draft.revision,preparedHash:row.schema.textHash,preparedSourceIdentity:row.draft.sourceIdentity},alive);
  const actual=current.editorViews.find(value=>value.view===row.view&&value.id===row.id&&!value.localPrepared);
  if(!actual||actual.schema?.id!==row.id||JSON.stringify(actual.schema)!==JSON.stringify(row.schema)||actual.draft?.sourceIdentity!==row.draft?.sourceIdentity||actual.draft?.revision!==row.draft?.revision||actual.draft?.text!==row.draft?.text||actual.draft?.dirty!==false){
   throw Error('객체 또는 참조 스키마가 변경됐습니다. 다시 읽어 주세요. 입력은 유지됩니다.');
  }
  preparedDetachedTransitions.set(row.authorBinding,{actual,verified:true});return actual;
 }catch(error){const w=windows.get('editor-'+row.view),message='객체 또는 참조 스키마가 변경됐거나 독립 창 연결을 확인하지 못했습니다. 입력은 유지됩니다.';if(w?.elementSchema?.id===row.id){w.preparedBindingError=message;const target=w.body.querySelector('[data-element-error]');if(target)target.textContent=message;}throw Error(message);}
 finally{pending.binding=false;}
}
const elementInstances=createElementInstances({base:elementEditorAPI,bindPrepared:bindPreparedDetached,get current(){return current},get view(){return view},open:id=>openElementInstance(id),review:async(id,alive)=>{if(dirty)throw Error('원래 소스의 미적용 입력을 먼저 처리해 주세요.');alive();if(current.draft?.id!==id)for(let attempt=0;attempt<3;attempt++){await view.update();alive();if(dirty)throw Error('원래 소스의 미적용 입력을 먼저 처리해 주세요.');try{await view.call('select',{id});break;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}alive();await elementEditorAPI.review(id);}});
const rawOwnerSaves=createRawOwnerSaves({inputs:schemaInputs,views:viewInputs,journals:blueprintInputs,get current(){return current;},get view(){return view;},ownerSchema:owner=>{const w=windows.get('schema');return w?.elementScope===current.projectId&&w.elementSchema?.id===owner?w.elementSchema:null;},copyPending:owner=>declarationEditors.copyDrafts(owner).length>0||declarationEditors.hasCopyAttempt(owner),saveCopies:(owner,alive,mixed)=>declarationEditors.saveCopiesInWork(owner,alive,true,mixed),valueJson:schemaValueJson,persist:()=>actualWorkspace.schedule(),flush:()=>actualWorkspace.flushInputs(),
 primarySource:()=>({dirty,basis:draft,text:$('#source')?.value??retained.get(current.projectId)?.text??''}),
 assertOtherPlans:owner=>{const scope=current.projectId,own=scope+'|v536-raw-owner-attempt|'+owner,related=k=>k.startsWith(scope+'|')&&(k===scope+'|'+owner||k.startsWith(scope+'|'+owner+'|')||k.startsWith(scope+'|'+owner+'/')||k.endsWith('|'+owner));if([declarationInputs,conflictInputs,blueprintInputs].some(map=>[...map.keys()].some(k=>k!==own&&related(k)))||declarationEditors.copyDrafts(owner).length||declarationEditors.hasCopyAttempt(owner)||declarationEditors.hasOwnerAttempt(owner))throw Error('같은 요소의 다른 작업을 먼저 확인해 주세요. 모든 창 입력은 유지됩니다.');},
 readSchema:async(owner,slot,alive)=>{if(slot){const row=current.editorViews.find(r=>r.view===slot&&r.id===owner&&r.mode==='properties');if(!row)throw Error('속성 창의 대상이 바뀌었습니다.');await editorCursorCall('openEditorView',{view:slot,id:owner,viewMode:'properties'},()=>alive()&&current.editorViews.some(r=>r.view===slot&&r.id===owner&&r.mode==='properties'));return current.editorViews.find(r=>r.view===slot&&r.id===owner)?.schema;}if(current.draft?.id!==owner)throw Error('기본 속성 창의 대상이 바뀌었습니다.');await readCurrentView('schema',{id:owner},alive);return current.schema;},
 refreshRaw:async(raw,alive)=>{const owner=raw.basis.id;if(raw.surface==='primary'){if(current.draft?.id!==owner)throw Error('기본 소스의 대상이 바뀌었습니다.');await readCurrentView('schema',{id:owner},()=>alive()&&current.draft?.id===owner);return current.draft;}const slot=raw.surface.slice(5);if(!current.editorViews.some(r=>r.view===slot&&r.id===owner&&r.mode==='source'))throw Error('소스 창의 대상이 바뀌었습니다.');await editorCursorCall('openEditorView',{view:slot,id:owner,viewMode:'source'},()=>alive()&&current.editorViews.some(r=>r.view===slot&&r.id===owner&&r.mode==='source'));return current.editorViews.find(r=>r.view===slot&&r.id===owner)?.draft;},
 acceptRaw:(raw,source)=>{if(raw.surface==='primary'){dirty=false;draft=source;retained.delete(current.projectId);if($('#source'))$('#source').value=source.text;}else viewInputs.delete(raw.key);},changed:()=>{editor();renderEditorViews();if(current.schema&&windows.get('schema')?.elementSchema?.id===current.schema.id){windows.get('schema').elementStamp=null;elementEditors.show(current.schema);}controls();}
});
const declarationEditors=createDeclarationEditors({raw:rawOwnerSaves,$, $$, esc,contextMenu,find:()=>placedFind.open(blueprintFindContext()),mobileDocument:w=>{if(!actualWorkspace.loading&&!w.documentDocked)actualWorkspace.windowDocuments.open(w);},inputs:declarationInputs,authorInputs:blueprintInputs,ownerInputs:schemaInputs,persistCopyInputs:()=>actualWorkspace.flushInputs(),copyChanged:(owner,surface='')=>{if(surface){const row=current.editorViews?.find(row=>row.view===surface&&row.id===owner&&row.mode==='properties');if(row){const card=windows.get('editor-'+surface);if(card?.elementSchema?.id===owner)card.elementStamp=null;elementInstances.show(row);}controls();return;}const w=windows.get('schema');if(w?.elementSchema?.id===owner){w.elementStamp=null;elementEditors.show(w.elementSchema);}controls();},otherPending:(ids,except)=>blueprintPending(ids,false,except),modal,setupWindowDrag,whenIdle,reference:openDefinitionTarget,openGraph:(feature,id)=>blueprintUI.open(feature,id),hasPending:()=>[...declarationInputs.keys(),...schemaInputs.keys(),...blueprintInputs.keys(),...viewInputs.keys()].some(key=>key.startsWith(current.projectId+'|')),get current(){return current},get view(){return view},get dirty(){return dirty},windows,openWindow,work,controls,toast,focus:w=>focusWindow(w),persist:()=>actualWorkspace.schedule(),reviewAuthor:async ids=>{const scope=current.projectId;let target=targetChoices.get(scope)||current.runTarget;if(!(current.targets||[]).includes(target)){if(current.targets?.length===1){target=current.targets[0];targetChoices.set(scope,target);}else{showTargets();throw Error('프로젝트가 선언한 검증 대상을 선택해 주세요.');}}for(let attempt=0;attempt<3;attempt++){await view.update();if(current.projectId!==scope)throw Error('검토할 프로젝트가 바뀌었습니다.');try{await view.call('reviewGroup',{ids,target});showReview();break;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}},reviewPrepared:id=>{let target=targetChoices.get(current.projectId)||current.runTarget;if(!(current.targets||[]).includes(target)){if(current.targets?.length===1)targetChoices.set(current.projectId,current.targets[0]);else{showTargets();throw Error('프로젝트가 선언한 검증 대상을 선택해 주세요.');}}return reviewSelected(id);},review:id=>work(()=>reviewSelected(id),'변경 검토가 준비되었습니다. 최종 소스는 유지됩니다.'),keep:id=>keepEditor('declaration',id),release:w=>{w.el.remove();windows.delete(w.key);workspaceRuntime.unregisterWorkspaceNode(w.key);saveLayouts();renderRetainedEditors();}});
const relationsUI=createRelationsMap({$, $$,esc,reference:openDefinitionTarget,readRelations:()=>readBrowserRelations(true),get current(){return current},get view(){return view},get busy(){return busy},get restoring(){return actualWorkspace.loading},windows,openWindow,work,controls,reveal:key=>actualWorkspace.reveal(key),focus:w=>focusWindow(w),persist:()=>actualWorkspace.schedule(),select:(id,raw)=>{if(!raw)return act('select',{id});return work(async()=>{if(dirty&&draft?.id!==id)throw Error('미적용 소스 입력을 먼저 Apply하세요.');await view.call('select',{id});editor();focusWindow(windows.get('source'));},'현재 고급 소스');}});
const referenceGestures=createReferenceGestures({get projectId(){return current?.projectId},get busy(){return busy},toast,open:(source,id)=>openDefinitionTarget(source,id)});
const tablesUI=createInstantTables({$, $$,esc,references:referenceGestures,renderBrowser:key=>renderObjects(key),get current(){return current},get view(){return view},get busy(){return busy},get restoring(){return actualWorkspace.loading},windows,openWindow,work,controls,toast,reveal:key=>actualWorkspace.reveal(key),focus:focusWindow,persist:()=>actualWorkspace.schedule(),select:id=>act('select',{id}),review:ids=>work(async()=>{if(!ids.length)throw Error('검토할 Table 초안 변경이 없습니다.');if(dirty)throw Error('미적용 소스 입력을 먼저 적용하세요.');if(ids.some(id=>conflictInputs.has(current.projectId+'|'+id)))throw Error('미적용 합치기 입력을 먼저 처리하세요.');await view.call('reviewGroup',{ids,target:targetChoices.get(current.projectId)||current.runTarget});showReview();},'Table 변경 검토'),remove:w=>{workspaceRuntime.unregisterWorkspaceNode(w.key);w.el.remove();windows.delete(w.key);actualWorkspace.schedule();}});

function blueprintFindContext(){
 const author=windows.get('blueprint')?.authorFindContext,context=author?author():blueprintUI.findContext(),workspace=workspaceRuntime.state.activeWorkspaceId;if(!context)return null;
 const valid=context.isCurrent;context.key+='|'+workspace;context.isCurrent=()=>page==='work'&&workspaceRuntime.state.activeWorkspaceId===workspace&&valid();return context;
}

const placedFind=createPlacedTextFind({context:host=>{
 const area=$('#workspace'),scope=current?.projectId,workspace=workspaceRuntime.state.activeWorkspaceId;
 if(page!=='work'||!scope||!area||actualWorkspace.loading||$('.modal[aria-modal="true"]'))return null;
 if(actualWorkspace.noteDocuments.active)return actualWorkspace.noteDocuments.findContext();
 if(actualWorkspace.windowDocuments.active&&host?.dataset.key!=='blueprint')return null;
 if(host?.isConnected&&host.dataset.key==='blueprint'&&!host.hidden){const context=blueprintFindContext();if(context)return context;}
 return {key:scope+'|workspace|'+workspace,host:area,title:'Workspace에서 찾기',isCurrent:()=>page==='work'&&!actualWorkspace.noteDocuments.active&&!actualWorkspace.windowDocuments.active&&current.projectId===scope&&workspaceRuntime.state.activeWorkspaceId===workspace&&$('#workspace')===area,
  items:()=>[...workspaceRuntime.state.workspaceNodes.values()].filter(node=>node.placed).map(node=>({id:node.key,element:node.el,node})),
  focus:item=>{workspaceRuntime.focusWorkspaceNode(item.node);workspaceRuntime.workspaceCenterOn(item.node.x+item.node.width/2,item.node.y+(item.node.kind==='window'&&item.node.folded?45:item.node.height)/2);}
 };
}});

async function readFinderContent(ids,alive){
 await whenIdle();if(!alive())return;let result,failure;
 await work(async()=>{try{for(let attempt=0;attempt<3;attempt++){await view.update();if(!alive())return false;try{result=await view.call('finderContent',{ids});break;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}}catch(error){failure=error;}return false;},null,{flushWorkspace:false});
 if(failure)throw failure;if(alive()&&!result)throw Error('finder-content-unavailable');return result;
}
const finderContent=createFinderContent({
 context:()=>page==='work'&&current.projectId?{key:current.projectId+'|'+view.generation+'|'+workspaceRuntime.state.activeWorkspaceId,projectId:current.projectId,namespace:current.namespace,basis:JSON.stringify([browserProjection.workspaceRows().map(row=>[row.id,row.kind,row.revision,row.textHash,row.valid]),current.units?.map(row=>[row.id,row.revision,row.dirty]),current.retirements,current.draftVersion])}:null,
 objects:()=>browserProjection.workspaceRows(),ready:()=>!busy&&!actualWorkspace.loading&&!inventoryLoadScheduled&&!inventoryRequest&&!browserProjection.needsRead(),read:readFinderContent,changed:()=>workspaceFinder.update()
});
const workspaceFinder=createWorkspaceFinder({
 office:()=>actualWorkspace.officeFinder(),
 context:()=>{const host=$('#workspace'),anchor=$('#worker-finder-bubble');return page==='work'&&current.projectId&&host&&anchor&&!actualWorkspace.loading?{host,anchor,key:current.projectId+'|'+view.generation+'|'+workspaceRuntime.state.activeWorkspaceId}:null;},
 ready:()=>!busy&&!actualWorkspace.loading&&!inventoryLoadScheduled&&!inventoryRequest&&!$('.modal[aria-modal="true"]'),localReady:canFindPlacedDuringRead,beforeOpen:()=>placedFind.close(),
 loadState:()=>inventoryLoadScheduled?'loading':browserProjection.error?'failed':null,load:()=>{if(browserProjection.error)browserProjection.retry();ensureBrowserInventory();},
 nodes:()=>workspaceRuntime.state.workspaceNodes.values(),windows:()=>windows.values(),objects:()=>browserProjection.workspaceRows(),text:element=>placedFind.text(element),decorationName:item=>workspaceRuntime.decorationName(item),
 namespace:()=>current.namespace,contentEnsure:wanted=>finderContent.ensure(wanted),contentRows:()=>finderContent.rows,contentStatus:()=>finderContent.status,contentRefresh:()=>finderContent.refresh(),contentClose:()=>finderContent.close(),
 openBody:(owner,body)=>{
  if(busy)return;
  const ownsBody=()=>browserProjection.workspaceRows().some(row=>row.id===owner&&row.owned!==false);
  const pendingMessage='미적용 소스 입력을 먼저 Apply하세요. 입력은 유지됩니다.';
  if(dirty){
   // Reopen the retained editor without selecting a source or rebinding its input.
   if(draft?.kind==='body'&&draft.id===body.id&&ownsBody()&&actualWorkspace.reveal('source'))return;
   toast(pendingMessage);return;
  }
  const scope=current.projectId,generation=view.generation;
  return work(async()=>{
   if(dirty)throw Error(pendingMessage);
   if(!ownsBody())throw Error('본문의 소유 대상이 바뀌었습니다.');
   const opened=await view.call('finderBody',{id:owner,target:body.target,ownerRevision:body.ownerRevision,ownerHash:body.ownerHash,revision:body.revision,textHash:body.textHash});
   if(current.projectId!==scope||view.generation!==generation||opened?.id!==body.id||current.draft?.id!==body.id)throw Error('본문을 열 작업 공간이 바뀌었습니다.');
   editor();focusWindow(windows.get('source'));
  },'선택한 소유 C# 본문');
 },
 openObject:id=>{if(browserProjection.workspaceRows().some(row=>row.id===id))actualWorkspaceOpenDeclaration(id);},
 focusPlacedNode:key=>{const node=workspaceRuntime.state.workspaceNodes.get(key);if(!node?.placed||!node.el.isConnected||node.el.hidden)return;workspaceRuntime.focusWorkspaceNode(node);workspaceRuntime.workspaceCenterOn(node.x+node.width/2,node.y+node.height/2);},
 focusNode:key=>{const node=workspaceRuntime.state.workspaceNodes.get(key)||windows.get(key);if(!node?.el.isConnected||node.el.hidden)return;if(windows.get(key)===node){actualWorkspace.reveal(key);if(!node.documentDocked)workspaceRuntime.focusWorkspaceWindow(node);}else{actualWorkspace.activateBackground();workspaceRuntime.focusWorkspaceNode(node);workspaceRuntime.workspaceCenterOn(node.x+node.width/2,node.y+node.height/2);}}
});
function actualWorkspaceOpenDeclaration(id){const row=browserProjection.rows().find(row=>row.id===id);if(row)return openBrowserDefinition(row);}

function openDefinitionTarget(source,id){
 if(id.split('::')[0]===current.namespace)return act('select',{id});
 return readReferenceDefinition({sourceId:source.id,id,revision:source.revision,hash:source.textHash});
}
function readReferenceDefinition(request){
 const scope=current.projectId;return work(async()=>{if(current.projectId!==scope)throw Error('참조의 프로젝트가 바뀌었습니다.');await view.call('readReferenceDefinition',request);if(current.projectId!==scope)throw Error('참조의 프로젝트가 바뀌었습니다.');const w=showReferenceDefinition(view.state.referenceDefinition,{referenceRequest:request});focusWindow(w);actualWorkspace.schedule();},'참조 정의 확인');
}
function showReferenceDefinition(data=null,meta={}){
 const w=openWindow('definition','참조 정의 · 읽기 전용',740,420,{refresh:true});Object.assign(w.meta,meta);const request=w.meta.referenceRequest;
 if(!request){w.body.innerHTML='<div class="window-content"><p>개념 맵이나 선언 정보에서 참조 정의를 선택하세요.</p></div>';return w;}
 if(data?.id!==request.id||data?.sourceId!==request.sourceId)data=null;
 w.title=request.id.split('::').at(-1)+' · 참조 정의';$('.caption strong',w.el).textContent=w.title;w.el.setAttribute('aria-label',w.title);
 w.body.innerHTML=`<div class="window-content reference-definition"><h2 data-reference-id>${esc(request.id)}</h2><p>마지막으로 읽은 등록 팩의 확정 정의 · 읽기 전용</p><p class="small">참조한 선언 · ${esc(request.sourceId)}</p><p data-reference-state>${data?.status==='available'?esc(data.kind+' · '+data.namespace+' · version '+data.version):data?'정의를 읽을 수 없습니다 · '+esc(data.code):'프로세스 복원 후 내용은 다시 읽어야 합니다. 참조가 바뀌었으면 맵이나 선언 정보를 새로 읽고 다시 여세요.'}</p>${data?.status==='available'?'<textarea data-reference-text aria-label="읽기 전용 참조 소스" readonly spellcheck="false" rows="13"></textarea><p class="small">내용 SHA-256 · <code data-reference-hash></code></p>':''}<div class="actions"><button data-operation data-reference-reload>이 참조 다시 읽기</button><button data-operation data-reference-source>참조한 선언 열기</button></div></div>`;
 if(data?.status==='available'){$('[data-reference-text]',w.body).value=data.text;$('[data-reference-hash]',w.body).textContent=data.textHash;}
 $('[data-reference-reload]',w.body).onclick=()=>readReferenceDefinition(request);$('[data-reference-source]',w.body).onclick=()=>act('select',{id:request.sourceId});controls();return w;
}

function openRunFeature(id,ownsFailure){
 if(!ownsFailure())return;
 if(windows.has('review')){toast('변경 검토를 닫은 뒤 이 기능을 열어 주세요.');return;}
 return openDeclaration(id,()=>ownsFailure()&&!windows.has('review'));
}
const runWindowsUI=createRunWindows({$,esc,windows,get current(){return current},get generation(){return view.generation},get view(){return view},get busy(){return busy},get restoring(){return actualWorkspace.loading},whenIdle,work,backgroundRead:backgroundRuntimeRead,openWindow,openRunFeature,reveal:key=>actualWorkspace.reveal(key),fit:w=>workspaceRuntime.clampWindow(w),focus:w=>actualWorkspace.windowDocuments.open(w),persist:()=>actualWorkspace.schedule(),target:()=>targetChoices.get(current.projectId)||current.runTarget,toast,export:(event,w)=>runExportsUI.menu(event,w)});
const runExportsUI=createRunExports({$,esc,windows,get current(){return current},get generation(){return view.generation},get view(){return view},get busy(){return busy},get restoring(){return actualWorkspace.loading},whenIdle,work,backgroundRead:backgroundRuntimeRead,openWindow,reveal:key=>actualWorkspace.reveal(key),focus:focusWindow,persist:()=>actualWorkspace.schedule(),toast,contextMenu});
const battleLogUI=createBattleLog({$, $$,esc,windows,get current(){return current},get generation(){return view.generation},get view(){return view},get busy(){return busy},whenIdle,work,openWindow,reveal:key=>actualWorkspace.reveal(key),focus:w=>actualWorkspace.windowDocuments.open(w),persist:()=>actualWorkspace.schedule(),openRelated:id=>openDeclaration(id)});
const buildsUI=createBuildJobs({$, $$,esc,backgroundRead:backgroundRuntimeRead,get current(){return current},get view(){return view},get busy(){return busy},get restoring(){return actualWorkspace.loading},windows,openWindow,work,controls,toast,reveal:key=>actualWorkspace.reveal(key),focus:focusWindow,persist:()=>actualWorkspace.schedule(),target:()=>targetChoices.get(current.projectId)||current.runTarget});
const nodeTasksUI=createNodeTasks({$, $$,esc,get current(){return current},get view(){return view},windows,openWindow,work,controls,reveal:key=>actualWorkspace.reveal(key),focus:focusWindow,persist:()=>actualWorkspace.schedule(),worker:id=>{const row=current.workers?.find(worker=>worker.id===id);if(row){showWorker(row,true);const w=windows.get("worker");if(w)focusWindow(w);actualWorkspace.schedule();}},pending:id=>{
 if(dirty&&draft?.id===id)return true;const scope=current.projectId;for(const map of [schemaInputs,declarationInputs,viewInputs,conflictInputs,blueprintInputs])for(const key of map.keys())if(key.startsWith(scope+'|')&&(key===scope+'|'+id||key.startsWith(scope+'|'+id+'|')||key.endsWith('|'+id)))return true;return false;
}});
function rawOwnerSavesSource(){return {surface:'primary',basis:structuredClone(draft),text:$('#source')?.value??retained.get(current.projectId)?.text??''};}
function blueprintPending(ids,includeOwn=true,except=null){if(dirty&&ids.includes(draft?.id)&&!(except?.raw?.surface==='primary'&&JSON.stringify(rawOwnerSavesSource())===JSON.stringify(except.raw)))return true;const scope=current.projectId;for(const map of [schemaInputs,declarationInputs,viewInputs,conflictInputs,...(includeOwn?[blueprintInputs]:[])])for(const key of map.keys())if(!(map===schemaInputs&&except?.map===map&&except.cells?.some(([captured,value])=>key===captured&&map.get(key)===value))&&!(map===viewInputs&&except?.raw?.key===key&&JSON.stringify(map.get(key))===JSON.stringify(except.raw.record))&&key.startsWith(scope+'|')&&ids.some(id=>key===scope+'|'+id||key.startsWith(scope+'|'+id+'|')||key.startsWith(scope+'|'+id+'/graph:')||key.endsWith('|'+id)))return true;return false;}
let releaseV508Ready;const v508Ready=new Promise(resolve=>releaseV508Ready=resolve);
const v508=createV508Views({$, $$,esc,ready:v508Ready,toast,enterHome:()=>{startupVisible=false;drawHome();},createProject:async(input,active=()=>true)=>{
  const request={name:input.name.trim(),description:input.description,parent:input.parent,proposalId:input.proposalId,helpers:[...input.helpers]};
  const binding=JSON.stringify([request.name,request.parent,request.proposalId]);
  if(input.created&&input.created.binding!==binding)delete input.created;
  if(!active())return false;
  const agents=current.helperAgents?.agents??[];
  const localOnly=!request.proposalId&&!request.helpers.length&&(input.withoutAI||!agents.length);
  if(!localOnly){
    const owners=new Set(request.helpers.length?request.helpers.map(id=>{
      const helper=helpers.find(row=>row.id===id);
      if(!helper?.agentId)throw Error('등록한 Agent의 Helper를 선택해 주세요.');
      return helper.agentId;
    }):[agents[0]?.id]);
    if(owners.has(undefined))throw Error('등록한 Agent가 필요합니다.');
    for(const agent of owners){
      if(agent!=='Confectory.Agent.Codex::Connection')continue;
      const use=await view.call('chatUse',{action:'agent-status',agent});
      if(use.state!=='granted')throw Error(use.state==='consent-required'?'Codex 설정에서 대화 사용에 동의하고 연결을 완료해 주세요. [chat-use-agent-consent-required]':chatUseFailure(use));
    }
  }
  if(!active())return false;
  if(!input.created){
    const reply=await globalThis.confectoryWebUI.createProject(request.name,request.description,request.parent,request.proposalId);
    if(!reply.ok)throw Error(reply.error?.code||'create_failed');
    if(reply.cancelled)return false;
    const projectId=reply.result?.projectId;
    if(!projectId)throw Error('creation_receipt_missing');
    input.created={projectId,binding};
    await recover();
  }
  if(current.projectId!==input.created.projectId)throw Error('프로젝트는 이미 생성됐어요. 해당 프로젝트를 열어 도우미 배치를 확인해 주세요.');
  if(!active())return false;
  if(localOnly)return true;
  let ids=[...request.helpers];
  if(!ids.length){
    const agent=current.helperAgents?.agents?.[0]?.id;
    if(!agent)throw Error('등록한 Agent가 필요합니다.');
    input.helperCreationId??=crypto.randomUUID().replaceAll('-','');
    const result=await view.call('helperGlobal',{action:'create',creationId:input.helperCreationId,name:'Main Helper',personality:'Collaborative project development assistant',speciality:'Confectory pack development',agent});
    ids=[result.helper];
  }
  if(!active())return false;
  await placeProjectHelpers(ids,false);
  return true;
},placeHelpers:placeProjectHelpers,get current(){return current},get helpers(){return helpers},get participantHelpers(){return visibleParticipantHelpers()},get retainedProjectHelpers(){return (current.retainedHelpers||[]).filter(h=>h.membership?.kind==='project'&&h.membership.projectId===current.projectId).map(h=>({id:h.helper,name:h.name||h.helper,initial:(h.name||h.helper).charAt(0),membership:'project',projectId:current.projectId,presentation:h.presentation,description:h.presentation?.value?.description||'',shortDescription:h.presentation?.value?.shortDescription||'',retained:true}));},get page(){return page},get preferences(){return db},avatar,participantSection,participantSectionStart,connectionTitle:a=>connectionTitle(a),openAgent:options=>openConnectionSettings(undefined,options),startupActive:()=>view.active,action:connectionAction,invoke:(action,args)=>view.call('helperGlobal',{action,...args}),readRetainedHelper:helper=>view.call('helperGlobal',{action:'archive-details',helper}),archiveHelper:async(helper,token)=>{await helperAgentsUI.flushDrafts();await actualWorkspace.flushInputs();let result;try{result=await view.call('helperGlobal',{action:'archive',helper,token});}catch(error){if(!['scope_changed','view_closed'].includes(error.message))throw error;await recover();result=await view.call('helperGlobal',{action:'archive-status',helper,token});}if(result?.retained!==true)throw Error('Helper 삭제 결과를 확인하지 못했어요. 다시 열어 상태를 확인해 주세요.');},helperRetired:id=>{for(const card of $$('.participant-expanded-card'))if(card.dataset.helperId===id)card.remove();actualWorkspace.schedule();},revokeChatUse:async h=>{const result=await view.call('chatUse',{action:'revoke-helper',helper:h.id});if(result.state!=='revoked')throw Error(chatUseFailure(result));},saveHelper:async(h,input)=>{const draft=helperDisplayDraft(h);for(const field of ['name','shortDescription','description'])draft.value[field]=input[field];draft.dirty=true;await saveHelperDisplay(h);}});
const helperAgentsUI=createHelperAgentsUI({$, $$,esc,get current(){return current},get view(){return view},get busy(){return busy},whenIdle,connectionTitle:connection=>connectionTitle(connection),modal,action:connectionAction,useConsent:useChatConsent,settings:()=>openConnectionSettings(),openHelper:id=>showHelpers(helpers.find(h=>h.id===id)),list:()=>{showHelpers();const settings=$('.helper-local-settings');if(settings)settings.open=true;},draft:helperGlobalDraft,save:h=>saveHelperDisplay(h,true),avatar,toast,saveDraft:saveHelperGlobalDraft});
const mcpUI=createMcpBridge({$,esc,get current(){return current},get view(){return view},windows,work:connectionAction,controls,reviewCreation:proposal=>createProject(proposal)});
const blueprintUI=createBlueprint({$, $$,esc,find:()=>placedFind.open(blueprintFindContext()),inputs:blueprintInputs,get current(){return current},get view(){return view},windows,openWindow,work,controls,toast,reveal:key=>actualWorkspace.reveal(key),focus:focusWindow,persist:()=>actualWorkspace.schedule(),close:w=>closeWindow(w.key),reference:openDefinitionTarget,task:id=>nodeTasksUI.open(0,id),pending:ids=>blueprintPending(ids),otherPending:ids=>blueprintPending(ids,false),review:ids=>work(async()=>{if(!ids.length)throw Error('검토할 기능 초안 변경이 없습니다.');if(blueprintPending(ids))throw Error('미적용 입력을 먼저 처리하세요. 입력은 유지됩니다.');await view.call('reviewGroup',{ids,target:targetChoices.get(current.projectId)||current.runTarget});showReview();},'기능 초안 compiler 검토')});
const historyUI=createDraftHistory({$, $$,esc,get current(){return current},get view(){return view},windows,openWindow,work,controls,toast,reveal:key=>actualWorkspace.reveal(key),focus:focusWindow,persist:()=>actualWorkspace.schedule(),pending:ids=>{
 if(dirty&&ids.includes(draft?.id))return true;
 const scope=current.projectId;for(const map of [schemaInputs,declarationInputs,viewInputs,conflictInputs,blueprintInputs])for(const key of map.keys())if(key.startsWith(scope+'|')&&ids.some(id=>key===scope+'|'+id||key.startsWith(scope+'|'+id+'|')||key.endsWith('|'+id)))return true;
 for(const w of windows.values())if(w.key.startsWith('table:')&&w.meta.tableScope===scope&&(Object.keys(w.meta.tableInputs||{}).length||w.meta.tableFill)&&ids.some(id=>w.meta.tableDefinition?.ids?.includes(id)))return true;return false;
}});
const conflictsUI=createSourceConflicts({$, $$,esc,inputs:conflictInputs,get current(){return current},get view(){return view},windows,openWindow,work,controls,toast,reveal:key=>actualWorkspace.reveal(key),focus:focusWindow,persist:()=>actualWorkspace.schedule(),sourceInput:()=>({dirty,id:draft?.id,revision:draft?.revision,text:$('#source')?.value??''}),acceptSource:(id,before,origin)=>{if(current.draft?.id!==id)return;const text=$('#source')?.value??'';if(dirty&&(!before.dirty||!origin||before.id!==id||before.revision!==origin.revision||before.text!==origin.text||draft?.id!==id||draft?.revision!==before.revision||text!==before.text))return;dirty=false;draft=view.state.draft;retained.delete(current.projectId);if($('#source'))$('#source').value=draft.text;editor();},review:id=>work(async()=>{if(dirty)throw Error('미적용 소스 입력을 먼저 처리하세요.');await reviewSelected(id);},'변경 검토가 준비되었습니다. 최종 소스는 유지됩니다.')});

async function inspectDeclaration(id){
 const scope=current.projectId,generation=view.generation;
 for(let attempt=0;attempt<4;attempt++){if(current.projectId!==scope||view.generation!==generation||current.draft?.id!==id)throw Error('scope_changed');await view.update();try{return await view.call('inspectDeclaration',{id});}catch(error){if(error.message!=='stale_revision'||attempt===3)throw error;}}
}
function restoreDeclarationWindow(requestedId=current.draft?.id){
 if(current.declaration?.id===requestedId&&current.draft?.id===requestedId)return declarationEditors.show();
 const w=openWindow('declaration','선언 정보 복원',640,510),scope=current.projectId,id=requestedId,generation=view.generation;w.meta.id=id;
 if(id!==current.draft?.id||['body','blueprint','blueprint-node','project','pack'].includes(current.draft?.kind)){w.meta.loading=false;w.body.innerHTML='<div class="window-content"><p>저장한 선언 대상과 현재 선택이 다릅니다. 미적용 입력은 유지됩니다.</p><button data-operation data-reopen-declaration>저장한 선언 대상 열기</button></div>';$('[data-reopen-declaration]',w.body).onclick=()=>{if(current.projectId===scope&&view.generation===generation&&id)openDeclaration(id);};return w;}
 if(w.meta.loading)return w;w.meta.loading=true;w.body.innerHTML='<div class="window-content"><p>현재 선언 정보를 다시 읽습니다. 미적용 입력은 유지됩니다.</p><button data-operation data-reload-declaration>다시 읽기</button></div>';
 const load=()=>{if(current.projectId!==scope||view.generation!==generation||current.draft?.id!==id){w.meta.loading=false;return;}if(busy||actualWorkspace.loading){setTimeout(load,100);return;}w.meta.loading=false;work(async()=>{await inspectDeclaration(id);declarationEditors.show();},'선언 정보 복원됨',{flushWorkspace:false});};$('[data-reload-declaration]',w.body).onclick=load;setTimeout(load,0);return w;
}
function openDeclaration(id=current.draft?.id,stillAvailable=null){
 const scope=current.projectId,generation=view.generation;
 const alive=()=>current.projectId===scope&&view.generation===generation&&!dirty&&(!stillAvailable||stillAvailable());
 return work(async()=>{if(!id)throw Error('선언을 먼저 선택하세요.');if(dirty)throw Error('소스 미적용 입력을 먼저 Apply하세요.');
  if(!alive())throw Error('scope_changed');if(current.draft?.id!==id)await readCurrentView('select',{id},alive);
  if(!alive())return false;await inspectDeclaration(id);if(!alive())return false;declarationEditors.open();
 },'실제 선언 내용',stillAvailable?{flushWorkspace:false}:{});
}
function clampWindows(){$$('.participant-expanded-card').forEach(clampHelperChat);workspaceRuntime.clampWindows();const menu=$('.nav-menu'),space=$('#workspace');if(menu&&space)menu.style.maxHeight=Math.max(100,space.clientHeight-100)+'px';}
function focusWindow(w){if(!actualWorkspace.loading){if(w.documentDocked)actualWorkspace.windowDocuments.activate(w.key);else if(w.placed!==false){actualWorkspace.noteDocuments.deactivate();actualWorkspace.windowDocuments.deactivate();}}if(!w.overlay&&!w.documentDocked){w.el.hidden=false;workspaceRuntime.registerWorkspaceNode(w);}workspaceRuntime.focusWindow(w);workspaceRuntime.ensureWindowVisible(w);queueMicrotask(()=>{if(current?.projectId&&page==='work')ensureBrowserInventory();});}
function draftBadge(w,unit){const mark=w&&$('[data-dirty]',w.body);if(!mark||w.meta.id!==unit?.id)return;mark.textContent=unit.dirty?'최종 반영 전 초안':'작업 사본';mark.classList.toggle('amber',!!unit.dirty);mark.classList.toggle('green',!unit.dirty);}
function toast(text){if(/^(Home 보기|워크스페이스.*저장|배치 저장)/.test(text)){console.debug('[Confectory]',text);return;}const t=$('#toast');if($('#status'))$('#status').textContent=text;else t.textContent=text;t.classList.add('show');clearTimeout(toastTimer);toastTimer=setTimeout(()=>t.classList.remove('show'),3300);}
function projectIconMarkup(icon,fallback=''){
 return localIconImage(icon)?'<img src="'+esc(icon)+'" alt="">':esc(typeof icon==='string'&&icon.length>0&&icon.length<=64?icon:fallback);
}
function projectTitleIcon(){
 const icon=current.cards.find(card=>card.id===current.listingId)?.icon,markup=projectIconMarkup(icon);
 return markup?'<span class="project-title-icon" aria-hidden="true">'+markup+'</span> ':'';
}
function drawWork(){closeParticipantHover();retireProjectWindow();retireDraftYogi();workspaceFinder.close();yogiSelectionCleanup?.();for(const w of windows.values())if(w.overlay)w.el.remove();$$('.participant-expanded-card').forEach(c=>c.remove());if(!v508.retainProjectSurface()){v508.dismissModal();$('#overlays').replaceChildren();}windows.clear();draft=null;dirty=false;syncParticipants();page='work';$('#app').innerHTML=`<div class="work"><header class="topbar"><div class="row">${brand()}<span class="muted">/</span><button class="project-title" id="title">${projectTitleIcon()}<span data-project-title-label>${esc(current.title)} ▾</span></button></div><div class="right"></div></header><div class="work-body">${participantSidebarMarkup()}<main class="workspace" id="workspace"><span id="workspace-label" hidden></span><output id="workspace-save-state" hidden></output><button id="build-target" hidden></button><button id="nav" hidden></button><div class="workspace-tabs" id="workspace-tabs" role="tablist" aria-label="창 탭 영역"><button type="button" class="workspace-home-tab" id="workspace-home-tab" role="tab" aria-selected="true" aria-controls="workspace">Workspace</button></div><div class="bubble-dock" id="dock"><button class="bubble" id="yogi" aria-label="YogiBox" title="YogiBox · Ctrl+Y"><span aria-hidden="true">📦</span><span class="dock-label">YogiBox</span></button><button class="bubble" id="augment" aria-label="증강" title="증강"><svg class="augment-arrows" viewBox="0 0 32 32" aria-hidden="true"><path d="M2 22l4-5 4 5H8v7H4v-7Z M12 9l4-6 4 6h-2v20h-4V9Z M22 16l4-6 4 6h-2v13h-4V16Z"/></svg><span class="dock-label">증강</span></button><button class="bubble" id="conflict-log" aria-label="전투 로그" title="저장된 작업·충돌 기록"><span aria-hidden="true">⚔</span><span class="badge-count" id="conflict-log-count" hidden></span><span class="dock-label">전투 로그</span></button><button class="bubble" id="worker-finder-bubble" aria-label="검색" title="검색 · 창과 요소" aria-expanded="false" aria-controls="workspace-find-panel"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" aria-hidden="true"><circle cx="10.5" cy="10.5" r="6.5"/><path d="m15.5 15.5 5 5"/></svg><span class="dock-label">검색</span></button><button class="bubble" id="issues" aria-label="신문고"><span>📫</span><span class="badge-count" id="issue-count" hidden></span><span class="dock-label">신문고</span></button>${current.kind==='pack'?'<button class="bubble" id="export-pack" aria-label="팩 내보내기">⇧<span class="dock-label">내보내기</span></button>':'<button class="bubble" id="run" aria-label="프로젝트 실행">▶<span class="dock-label">프로젝트 실행</span></button><button type="button" class="bubble nav" id="project-menu" aria-label="프로젝트 메뉴" aria-haspopup="true">≡<span class="dock-label">프로젝트 메뉴</span></button>'}</div></main></div><section class="chatbar"><div class="chat-tabs"><button id="chat" class="selected">${current.kind==='pack'?'팩 채팅':'프로젝트 채팅'}</button><button id="logs-tab">Logs</button><small>나 · ${esc(helpers.find(h=>h.id===current.helperProfile?.helper)?.name||'Helper 미지정')} </small><button id="collapse-chat" class="collapse-chat" aria-label="채팅 접기">⌄</button></div><div class="chat-inner" id="chat-inner"></div></section></div>`;
const mainColumn=document.createElement('div');mainColumn.className='work-main-column';$('.work-body').append(mainColumn);mainColumn.append($('#workspace'),$('.chatbar'));$('.chatbar').insertAdjacentHTML('beforeend','<pre id="execution-logs" class="consumer-logs" hidden></pre>');
bindParticipantSidebar();
const openActiveProjectMenu=e=>{
 const anchor=e.currentTarget,early=canOpenProjectMenuDuringRead();
 const scope=current.projectId,generation=view.generation,activation=view.scope?.projectActivation;
 const alive=()=>scope===current?.projectId&&generation===view.generation&&activation===view.scope?.projectActivation;
 const menu=projectMenu({id:current.listingId,title:current.title},e,anchor,early?local=>alive()&&(local&&canOpenProjectMenuDuringRead()||!actualWorkspace.loading&&!busy&&!inventoryLoadScheduled&&!inventoryRequest&&!windows.get('browser')?.browserFilterRequest):null);
 if(early){void (async()=>{await whenIdle();await actualWorkspace.whenReady();if(alive()&&menu.isConnected)await loadProjectWindowMenu(menu,anchor);})();}else loadProjectWindowMenu(menu,anchor);
};
$('#title').onclick=openActiveProjectMenu;
$('#augment').onclick=()=>work(async()=>{await readCurrentView('augmentShow',{});showAugment();},'증강 상태');$('#chat').onclick=showChat;$('#logs-tab').onclick=()=>{retirePublicChat();$('#chat-inner').hidden=true;$('#execution-logs').hidden=false;$('#chat').classList.remove('selected');$('#logs-tab').classList.add('selected');};$('#yogi').onclick=()=>openLocalYogi();$('#worker-finder-bubble').onclick=()=>workspaceFinder.open();$('#nav').onclick=toggleNav;$('#build-target').onclick=showTargets;const projectRun=$('#run'),projectMenuButton=$('#project-menu');
if(projectRun)projectRun.onclick=()=>showRun({launch:!document.body.classList.contains('is-mobile-editor')});
if(projectMenuButton)projectMenuButton.onclick=openActiveProjectMenu;$('#conflict-log').onclick=()=>battleLogUI.open();$('#issues').onclick=()=>unsupported('신문고','신문고 수신·전송 계약은 연결되지 않았습니다.');setupChatResize();actualWorkspace.attach(current);showChat();if(current.kind==='project')void showProjectMainView($('#workspace'));}

function controls(){const entryLabel=$('[data-current-project-entry]'),entryChoice=$('[data-project-entry-choice]'),entryReview=$('[data-project-entry-review]');if(entryLabel&&entryChoice&&entryReview&&entryLabel.dataset.entry!==(current?.projectEntry||'')){entryLabel.dataset.entry=current?.projectEntry||'';entryLabel.textContent=current?.projectEntry||'지정 없음';entryChoice.value=current?.projectEntry||'';entryReview.dataset.supported='false';}actualWorkspace.updateOffice();workspaceFinder.update();resourceBrowser.update();resourcePreviews.update();if(!busy){for(const resolve of idleWaiters)resolve();idleWaiters.clear();}for(const tab of $$('[data-window-tab]'))tab.disabled=actualWorkspace.loading;for(const b of $$('[data-profile-save]')){const id=b.closest('[data-helper-settings]')?.dataset.helperSettingsId;b.dataset.supported=String(!!current?.helpers?.find(h=>h.id===id)?.presentation?.revision);}const blocked=busy||actualWorkspace.loading||inventoryLoadScheduled||Boolean(inventoryRequest)||Boolean(windows.get('browser')?.browserFilterRequest);for(const button of $$('[data-helper-stop]')){const owner=button.closest('[data-helper-id]');button.dataset.supported=String(owner?.dataset.projectId===current?.projectId&&owner?.dataset.helperId===current?.aiHelperId&&current?.aiState==='running');}for(const b of $$('[data-tab],[data-mobile-files],[data-mobile-more],.app-settings-button,[data-new],[data-add],#browser-actions,#object-search,.folder-tree-name,.helper-window-settings,.helper-window-pin,.yogi-type,.sd-character,.sd-edit,[data-operation],[data-review-id],[data-id],[data-worker-status],[data-agent],[data-helper],[data-enter],[data-manage],[data-favorite],[data-add-helper-agent],#schema,#apply,#save,#review,#add-agent,#add-helper,#new-project,#open-project,#title,#nav,#project-menu,#yogi,#augment,#build-target,#conflict-log,#issues,#worker-finder-bubble,#open-local,#objects-refresh,#reconnect,#object-kind'))b.disabled=blocked||b.dataset.supported==='false';if(canOpenProjectMenuDuringRead())for(const b of $$('[id="project-menu"],[id="title"]'))b.disabled=b.dataset.supported==='false';const placedFinderButton=$('#worker-finder-bubble');if(placedFinderButton&&placedFinderButton.dataset.supported!=='false'&&canFindPlacedDuringRead())placedFinderButton.disabled=false;$('.context-menu')?._updateAdmission?.();const localSourceAllowed=busy&&independentBodyInput&&independentBodyInput.alive()&&current?.projectId===independentBodyInput.projectId&&draft?.id===independentBodyInput.id&&draft?.revision===independentBodyInput.revision&&current.draft?.id===draft.id&&current.draft?.revision===draft.revision&&!actualWorkspace.loading&&!inventoryLoadScheduled&&!inventoryRequest&&!windows.get('browser')?.browserFilterRequest;$('#source')?.toggleAttribute('disabled',blocked&&!localSourceAllowed);for(const input of $$('[data-schema-field]'))input.disabled=blocked||input.dataset.supported==='false';if($('#run')){$('#run').disabled=blocked||!current?.canRun;}if($('#open-local'))$('#open-local').disabled=blocked||!globalThis.confectoryWebUI?.pickFile;if($('#create-project'))$('#create-project').disabled=blocked||!globalThis.confectoryWebUI?.createProject;previewControls();if($('#confirm'))$('#confirm').disabled=blocked||$('#confirm').dataset.supported==='false'||current.review?.status!=='ready'||current.review?.token!==$('#confirm').dataset.token;for(const row of $$('[data-object]'))row.setAttribute('aria-disabled',String(blocked));$('.yogi-package')?.setAttribute('aria-disabled',String(blocked));if($('#yogi-seal'))$('#yogi-seal').disabled=blocked||(current.yogi?.pending||[]).length>0||(current.yogi?.interrupted||[]).length>0||!(current.yogi?.items?.length||String(yogiText.get(current.projectId)??current.yogi?.text??'').trim());$('.brand')?.toggleAttribute('disabled',blocked);updateHelperPresentations();elementEditors.controls(busy);elementInstances.controls(busy);for(const w of windows.values())if(w.browserCommitStatus!==undefined)updateBrowserCommitActions(w,w.browserCommitStatus,busy||w.browserCommitPending||w.browserActionQueued);renderRun();const confirmation=$('#confirm');if(confirmation&&(current?.review?.status!=='ready'||confirmation.dataset.token!==current?.review?.token||current?.review?.units?.some(unit=>conflictInputs.has(current.projectId+'|'+unit.id))))confirmation.disabled=true;
 const workerReview=windows.get('worker-review'),adopt=workerReview?.body.querySelector('#worker-adopt');
 if(adopt&&!workerReviewIsCurrent(workerReview.reviewBinding))adopt.disabled=true;
}
function toggleNav(){const old=$('.nav-menu');if(old){old.remove();$('#nav').setAttribute('aria-expanded','false');return;}$('#nav').setAttribute('aria-expanded','true');const menu=document.createElement('nav');menu.className='nav-menu';menu.setAttribute('aria-label','프로젝트 작업 공간');const openGroup=group=>{const w=browser();focusWindow(w);switchBrowserGroup(w,group);};const items=[['개념',()=>openGroup('concept')],['기능',()=>openGroup('feature')],['모듈',()=>openGroup('module')],['개념 맵',()=>{$('.nav-menu')?.remove();$('#nav').setAttribute('aria-expanded','false');relationsUI.open();}],['스키마',()=>work(async()=>{if(!current.draft?.id)throw Error('실제 의미 객체를 먼저 선택하세요.');await view.call('schema',{id:current.draft.id});showSchema();},'실제 선택 객체 스키마')],['즉석 테이블',()=>{$('.nav-menu')?.remove();$('#nav').setAttribute('aria-expanded','false');tablesUI.custom();}],['증강',()=>$('#augment').click()],['기능 Blueprint',()=>{$('.nav-menu')?.remove();$('#nav').setAttribute('aria-expanded','false');blueprintUI.open();}],['배치된 노드 찾기 · Ctrl+F',()=>{$('.nav-menu')?.remove();$('#nav').setAttribute('aria-expanded','false');placedFind.open();}],['Blueprint 노드 Task',()=>{$('.nav-menu')?.remove();$('#nav').setAttribute('aria-expanded','false');nodeTasksUI.open();}],['빌드 작업',()=>{$('.nav-menu')?.remove();$('#nav').setAttribute('aria-expanded','false');buildsUI.open();}],['의미 편집 이력',()=>{$('.nav-menu')?.remove();$('#nav').setAttribute('aria-expanded','false');historyUI.open();}],['소스 충돌 비교',()=>{$('.nav-menu')?.remove();$('#nav').setAttribute('aria-expanded','false');conflictsUI.open();}],['변경 검토',()=>work(async()=>{if(!current.draft?.id)throw Error('검토할 실제 객체를 먼저 선택하세요.');if([...schemaInputs.keys(),...blueprintInputs.keys()].some(key=>key.startsWith(current.projectId+'|')))throw Error('미적용 필드 입력을 먼저 적용하세요.');await apply();return reviewSelected(current.draft.id);},'변경 검토가 준비되었습니다. 최종 소스는 유지됩니다.')],['팩 관리',()=>showPackInventory()],['YogiBox · Ctrl+Y',()=>$('#yogi').click()]];items.forEach(([name,fn])=>{const b=button(name,fn);b.dataset.operation='navigation';menu.append(b);});const objects=(current.units||[]).filter(u=>u.kind==='object');if(objects.length){menu.insertAdjacentHTML('beforeend','<div class="divider"></div>');objects.forEach(o=>menu.append(button(o.id.split('::').at(-1),()=>act('select',{id:o.id}),'user-nav')));}$('#dock').append(menu);clampWindows();controls();}
addEventListener('keydown',e=>{
 if(e.ctrlKey&&e.key.toLowerCase()==='y'&&current?.projectId){
  if(e.isComposing||e.keyCode===229)return;
  e.preventDefault();
  if(e.repeat)return;
  const button=$('#yogi');
  if(button&&!button.disabled)openLocalYogi(true);
 }
});

function enterBrowserParent(w,id){const row=browserProjection.rows().find(row=>row.id===id);if(!row){toast('선언 관계를 다시 읽으세요. 현재 위치와 입력은 유지됩니다.');return;}if(row.group!==w.meta.group){w.meta.browserLocations??={};w.meta.browserLocations[w.meta.group]=browserLocation(w);const saved=w.meta.browserLocations[row.group]||{};w.meta.query=saved.query||'';w.meta.queryInput=saved.queryInput??saved.query??'';}Object.assign(w.meta,{group:row.group,catalogue:true,parent:id,namespace:row.namespace,kind:null});browser(w.key,true);actualWorkspace.schedule();}
function openResourceParent(item,parent){const parentId=parent?.id||null,key=workspaceRuntime.browserInstanceKey('tree','resource',parentId),size=workspaceRuntime.browserInitialSize(key),spot=workspaceRuntime.workspaceFindSpot(null,size.width,size.height),w=openWindow(key,(parent?.name||'자료')+' 브라우저',size.width,size.height,{meta:{group:'resource',resourceFolder:parentId,parent:parentId,density:40,query:'',queryInput:'',sort:'original'}});if(!w)throw Error('resource_parent_window');Object.assign(w,{x:spot.x,y:spot.y,placed:true});placeWindow(w);browser(key,true);resourceBrowser.navigate(w,parentId,item.id);workspaceRuntime.focusWorkspaceWindow(w);actualWorkspace.schedule();return w;}
function openHierarchyBrowser(group,at,restoring,key='browser',parent=null,spot){const w=browser(key);Object.assign(w.meta,{group,catalogue:true,parent,namespace:parent?.split('::')[0]||current.namespace,kind:null,query:'',queryInput:''});browser(key,true);if(spot){Object.assign(w,{x:spot.x,y:spot.y,placed:true});placeWindow(w);}actualWorkspace.schedule();return w;}
function openBrowserDefinition(row){if(row.owned!==false&&['object','schema'].includes(row.kind)&&row.valid!==false&&(current.editorViews?.some(value=>value.id===row.id&&value.mode==='properties')||actualWorkspace.windowDocuments.active||document.body.classList.contains('is-mobile-editor')))return openElementInstance(row.id);if(row.owned!==false){if(row.valid===false)return work(async()=>{if(dirty&&draft?.id!==row.id)throw Error('미적용 소스 입력을 먼저 Apply하세요.');await view.call('select',{id:row.id});editor();const w=windows.get('source');w.el.hidden=false;focusWindow(w);},'현재 선언 소스');return act('select',{id:row.id});}const source=browserProjection.source(row.id);if(source)return openDefinitionTarget(source,row.id);modal('등록 팩 선언',`<h3>${esc(row.id)}</h3><p>${esc(row.kind)} · 읽기 전용 목록</p><p>이 소유 작업 사본에 직접 선언한 참조가 없습니다. 정의 조회 권한을 확대하지 않습니다.</p>`);}
function decorateBrowserRows(w,root,items){const scope=current.projectId,generation=view.generation;const alive=()=>current.projectId===scope&&view.generation===generation&&windows.get(w.key)===w&&root.isConnected&&!w.el.hidden;for(const el of $$('[data-object]',root)){const row=browserProjection.row(el.dataset.object)||items.find(row=>row.id===el.dataset.object);if(!row)continue;
 el.querySelectorAll('[data-browser-enter]').forEach(button=>button.remove());
 const live=()=>alive()?(browserProjection.rows().find(value=>value.id===row.id)||current.units.find(value=>value.id===row.id)):null;
 const category=row.kind==='category';
 if(category||browserProjection.browserChildren(row.id).length){
  const button=document.createElement('button');button.type='button';button.className=w.meta.density<=0||w.meta.density>=100?'list-expand':'concept-expand';button.dataset.browserEnter=row.id;button.textContent='▸';
  const label=browserObjectName(row.id);
  const action=category?'카테고리 '+label+' 열기':label+' 바리에이션으로 이동';
  button.setAttribute('aria-label',action);button.title=action;
  button.onclick=e=>{e.stopPropagation();const latest=live();if(latest&&latest.kind===row.kind)enterBrowserParent(w,row.id);};
  const identity=el.querySelector('.browser-data-identity')||el;identity.querySelector('.obj-icon')?.after(button);
 }
 const name=el.querySelector('[data-inline-name]');if(name)name.onclick=e=>{e.stopPropagation();const latest=live();if(latest)openBrowserDefinition(latest);};
 el.draggable=row.owned!==false;el.ondragstart=e=>{const latest=live();if(e.target.closest('input,button')||!latest||latest.kind!==row.kind||latest.owned===false){e.preventDefault();return;}workspaceRuntime.startObjectEditorDrag(e,{id:latest.id,name:browserObjectName(latest.id)},[{id:latest.id,name:browserObjectName(latest.id)}],scope);workspaceRuntime.state.workspaceDragPayload.sourceProofs=[{id:latest.id,revision:latest.revision,hash:latest.textHash}];};el.ondragend=()=>workspaceRuntime.endWorkspaceDrag();
}browserReferences.bind(root,items);}

function observeBrowserReady(w,stage,started,query=null){
 const scope=current.projectId,generation=view.generation;
 const frame=()=>{if(!view.performanceEnabled||current.projectId!==scope||view.generation!==generation||windows.get(w.key)!==w||!w.el.isConnected||w.el.hidden||performance.now()-started>30000)return;
  const field=w.body.querySelector('[data-browser-control="object-query"]'),button=w.body.querySelector('[data-browser-control="object-search"]');
  if(field?.getClientRects().length&&!field.disabled&&!field.readOnly&&!field.closest('[inert]')&&button&&!button.disabled&&(query===null||(w.meta.query===query&&field.value===query&&w.performanceRenderedQuery===query&&w.performanceRenderedGeneration===generation&&w.browserListSearch===(w.meta.catalogue?null:w.browserSearch)&&!!w.body.querySelector('[data-object]')))){view.performanceMark(stage,'restore',started);return;}requestAnimationFrame(frame);
 };requestAnimationFrame(frame);
}
function browser(key='browser',refresh=false){const w=openWindow(key,'프로젝트 브라우저',workspaceRuntime.isProjectBrowserKey(key)?678:502,workspaceRuntime.isProjectBrowserKey(key)?458:348,{x:key==='browser'?28:58,y:key==='browser'?85:115,meta:{group:'concept',density:50,query:'',sort:'original'}});mountBrowserCommitActions(w,{action:browserCommitAction});w.meta.group??='concept';w.meta.density??=50;w.browserFilterRestored??=true;restoreBrowserFilter(w);
for(const button of w.el.querySelectorAll("[data-browser-save],[data-browser-discard],[data-browser-confirm]"))button.hidden=w.meta.group==='resource';
if(w.meta.group==='resource'){if(w.resourceScope===current.projectId&&w.resourceGeneration===view.generation&&w.resourceLifetime&&w.body.querySelector('[data-resource-files]')){resourceBrowser.render(w);return w;}return resourceBrowser.mount(w);}
resourceBrowser.retire(w);
  const retained=w.body.querySelector('[data-browser-control="object-query"]');
  if(!refresh&&w.browserScope===current?.projectId&&retained&&(!workspaceRuntime.isProjectBrowserKey(key)||w.body.querySelector('[data-tab].selected')?.dataset.tab===w.meta.group)&&retained.value===(w.meta.queryInput??w.meta.query??'')&&Number(w.body.querySelector('[data-density].selected')?.dataset.density)===w.meta.density){renderObjects(key);ensureBrowserInventory();controls();return w;}
  w.browserSearch=null;w.browserScope=current?.projectId;mountBrowserShell(w,{esc,groups:{concept:'개념',info:'정보',feature:'기능',module:'모듈',resource:'자료'},projectBrowser:workspaceRuntime.isProjectBrowserKey(key),trackDrag:(...args)=>workspaceRuntime.trackWorkspaceDrag(...args),scale:()=>actualWorkspace.project?.workspaceView.scale||1,density:()=>{renderObjects(key);actualWorkspace.schedule();},persist:()=>actualWorkspace.schedule()});
for(const node of $$('[id]',w.body)){node.dataset.browserControl=node.id;if(key!=='browser')node.id=key+'-'+node.id;}
const find=id=>$('[data-browser-control="'+id+'"]',w.body),field=find('object-query');
const filter=async()=>{
 const query=field.value,diagnosticStart=view.performanceEnabled?performance.now():null;if(!w.meta.catalogue&&dirty){toast('Apply local input before changing selection');return;}
 w.browserCommitStamp=null;
 if(w.meta.catalogue){w.meta.query=query;renderObjects(key);actualWorkspace.schedule();if(diagnosticStart!==null)observeBrowserReady(w,'browser-search-ready',diagnosticStart,query);return;}
 const scope=current.projectId,generation=view.generation,activation=view.scope?.projectActivation,group=w.meta.group,search={scope,generation,activation,confirmed:false,failed:false};
 w.browserSearch=search;
 const ownsSearch=()=>w.browserSearch===search&&current.projectId===scope&&view.generation===generation&&
  windows.get(key)===w&&field.isConnected&&view.scope?.projectActivation===activation&&w.meta.group===group&&!w.meta.catalogue;
 // A complete owned search is a read-only observation, not a cursor or
 // editor mutation. The view generation, relation proof and exact draft
 // version must still match when the response is consumed.
 const finish=()=>{w.meta.query=query;w.browserFilterRestored=true;w.browserFilterError=false;
  search.confirmed=true;renderObjects(key);actualWorkspace.schedule();if(diagnosticStart!==null)observeBrowserReady(w,'browser-search-ready',diagnosticStart,query);};
 while(busy)await whenIdle();
 if(ownsSearch()&&!w.el.hidden&&!dirty){
  const projection=browserProjection.snapshot(),version=projection.relationVersion;
  if(group==='concept'&&query&&projection.complete&&version&&!browserProjection.needsRead()&&current.inventory?.status==='available'){
   try{
    const answer=await observeProjectWindow('verifiedConceptSearch',{query,version},ownsSearch);
    if(!ownsSearch()||w.el.hidden)return;
    if(answer.status==='stale'){browserProjection.invalidate(version);search.failed=true;renderObjects();toast('프로젝트 원본이 변경되었습니다. 프로젝트를 다시 열어 검색하세요.');return;}
    if(answer.status==='ready'&&answer.version===version&&Array.isArray(answer.units)&&!dirty&&!busy&&browserProjection.snapshot().relationVersion===version&&JSON.stringify(answer.draftVersion)===JSON.stringify(current.draftVersion)){
     const wasInvalid=browserProjection.invalid();browserProjection.verified(version);
     search.verifiedUnits=answer.units;search.verifiedVersion=version;search.verifiedDraft=JSON.stringify(answer.draftVersion);
     search.verifiedScope=scope;search.verifiedGeneration=generation;search.verifiedActivation=activation;finish();if(wasInvalid)renderObjects();return;
    }
   }catch(error){if(!ownsSearch())return;if(error.message!=='endpoint_denied'){search.failed=true;renderObjects(key);toast('검증된 검색에 실패했습니다. 검색을 다시 적용하세요.');return;}}
  }
 }
 while(busy)await whenIdle();
 if(ownsSearch()&&!w.el.hidden)await work(async()=>{
  if(!ownsSearch()||w.el.hidden||dirty)return false;
  await readBrowserObjects(w,{kind:{concept:'object',info:'schema',feature:'function',module:'module'}[group],query});
  if(!ownsSearch()||w.el.hidden)return false;
  finish();
 },'Ready');
 if(ownsSearch()&&!search.confirmed){search.failed=true;renderObjects(key);}
};
let composing=false;
field.addEventListener('compositionstart',()=>{composing=true;});
field.addEventListener('compositionend',()=>{composing=false;});
field.onkeydown=e=>{
 if(e.key!=='Enter'||e.defaultPrevented||composing||e.isComposing||e.keyCode===229)return;
 e.preventDefault();if(!e.repeat)void filter();
};
field.oninput=()=>{w.meta.queryInput=field.value;actualWorkspace.schedule();};
find('object-search').onclick=filter;
$$('[data-tab]',w.body).forEach(b=>{b.onclick=()=>switchBrowserGroup(w,b.dataset.tab);b.ondragstart=e=>{e.stopPropagation();const key=workspaceRuntime.browserInstanceKey('tab',b.dataset.tab),size=workspaceRuntime.browserInitialSize(key);workspaceRuntime.startWorkspaceDrag(e,{kind:'tab',key,group:b.dataset.tab,title:({concept:'개념',info:'정보',feature:'기능',module:'모듈',resource:'자료'}[b.dataset.tab])+' 브라우저',...size});};b.ondragend=workspaceRuntime.endWorkspaceDrag;});$('[data-new]',w.body).onclick=e=>contextMenu(e.clientX,e.clientY,[['카테고리 생성',()=>declarationDialog('category')],['개념 생성',()=>declarationDialog('object')],['스키마 생성',()=>declarationDialog('schema')],['개념 선언 생성',()=>declarationDialog('concept')],['기능 생성',()=>declarationDialog('function')],['모듈 생성',()=>declarationDialog('module')]]);find('browser-actions').onclick=e=>browserActionMenu(e,w);setupBrowserFolderDrop(w);renderObjects(key);ensureBrowserInventory();controls();return w;}
function setupBrowserFolderDrop(w){
 const root=w.el,scope=current.projectId,alive=()=>current.projectId===scope&&windows.get(w.key)===w,clear=()=>root.querySelectorAll('.browser-move-target').forEach(el=>el.classList.remove('browser-move-target'));
 const candidate=e=>{const payload=workspaceRuntime.state.workspaceDragPayload;if(!alive()||e.target.closest('.browser-view')!==root||payload?.kind!=='object'||payload.owner!==scope||!e.dataTransfer?.types.includes('application/x-semantic-object'))return null;const hit=e.target.closest('[data-object],[data-tree-id]'),id=hit?.dataset.object||hit?.dataset.treeId,target=browserProjection.rows().find(row=>row.id===id),namespace=e.target.closest('[data-namespace]')?.dataset.namespace,proofs=payload.sourceProofs||[];let folder;if(target?.kind==='category')folder=target;else if(namespace!==undefined||!hit&&e.target.closest('.browser-items')&&(w.meta.parent?browserProjection.rows().find(row=>row.id===w.meta.parent)?.kind==='category':true)){folder=w.meta.parent?browserProjection.rows().find(row=>row.id===w.meta.parent):null;if(namespace!==undefined)folder=null;}else return null;if(!proofs.length||proofs.length>32||proofs.length!==payload.ids?.length||new Set(proofs.map(row=>row.id)).size!==proofs.length)return null;const valid=(namespace===undefined||!namespace||namespace===current.namespace)&&proofs.every(proof=>{const row=browserProjection.rows().find(row=>row.id===proof.id);return row?.owned!==false&&row?.namespace===current.namespace&&row.group===w.meta.group&&(!folder||folder.owned!==false&&folder.namespace===current.namespace&&folder.group===row.group)&&row.id!==folder?.id&&Number.isInteger(proof.revision)&&typeof proof.hash==='string';});return {valid,proofs,folder,el:hit||e.target.closest('.browser-items,.folder-tree-name')};};
 root.ondragover=e=>{const move=candidate(e);if(!move)return;e.preventDefault();e.stopPropagation();clear();e.dataTransfer.dropEffect=move.valid?'move':'none';if(move.valid)move.el?.classList.add('browser-move-target');};
 root.ondragleave=e=>{if(!root.contains(e.relatedTarget))clear();};root.ondrop=async e=>{const move=candidate(e);if(!move)return;e.preventDefault();e.stopPropagation();clear();workspaceRuntime.endWorkspaceDrag();if(!move.valid){toast('현재 탭의 소유 카테고리로 이동해 주세요. 기존 내용은 유지됩니다.');return;}const moves=move.proofs.map(proof=>({...proof,folder:move.folder?.id||null,folderRevision:move.folder?.revision??null,folderHash:move.folder?.textHash??null}));await moveBrowserFolders(moves,alive);};
}
async function moveBrowserFolders(moves,alive,editor=null){
 const scope=current.projectId,ids=moves.map(row=>row.id);await whenIdle();while(busy)await whenIdle();return work(async()=>{const guard=()=>{if(!alive()||current.projectId!==scope)throw Error('분류할 프로젝트나 창이 바뀌었습니다. 입력은 유지됩니다.');if(blueprintPending(ids))throw Error('이동할 항목의 입력을 먼저 저장하거나 취소해 주세요. 다른 입력은 유지됩니다.');};await assertBrowserDataApplied(ids);for(let attempt=0;attempt<3;attempt++){await view.update();guard();try{const result=await view.call('moveBrowserFolders',{moves});if(result.moved===false){toast('이미 같은 분류 위치예요.');return false;}break;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}if(editor)for(let attempt=0;attempt<3;attempt++){await view.update();if(!alive()||current.projectId!==scope||current.draft?.id!==editor)throw Error('분류는 적용됐지만 편집 대상이 바뀌었어요. 해당 요소를 다시 열어 확인해 주세요.');try{await view.call('schema',{id:editor});break;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}await removalRefresh();},'분류 위치를 변경했어요. 상속·참조·네임스페이스는 유지됩니다.');
}
function restoreBrowserFilter(w=windows.get('browser')){
 if(!w||w.meta.group==='resource'||w.key!=='browser'||w.meta.catalogue||w.browserFilterRestored||w.browserFilterRequest||w.browserFilterError||page!=='work'||dirty)return;
 const scope=current.projectId,generation=view.generation,activation=view.scope?.projectActivation,request={};w.browserFilterRequest=request;controls();
 const live=()=>w.browserFilterRequest===request&&current?.projectId===scope&&view.generation===generation&&view.scope?.projectActivation===activation&&page==='work'&&windows.get(w.key)===w&&!w.meta.catalogue&&!w.browserFilterRestored;
 const load=async()=>{while(live()&&(busy||actualWorkspace.loading)){await whenIdle();await actualWorkspace.whenReady();}if(w.browserFilterRequest!==request)return;if(!live()){w.browserFilterRequest=null;controls();restoreBrowserFilter();return;}if(dirty){w.browserFilterRequest=null;controls();renderObjects(w.key);return;}
  work(async()=>{if(dirty)return false;try{await readBrowserObjects(w,{kind:{concept:'object',info:'schema',feature:'function',module:'module'}[w.meta.group],query:w.meta.query||''});if(current?.projectId===scope&&windows.get(w.key)===w){w.browserFilterRestored=true;w.browserFilterError=false;}}catch(error){w.browserFilterError=true;throw error;}},null).finally(()=>{if(w.browserFilterRequest===request)w.browserFilterRequest=null;controls();renderObjects(w.key);});
 };setTimeout(load,0);
}
function showWorkingCopy(w){
 if(busy)return;if(dirty){toast('Apply local input before changing selection');return;}
 const scope=current.projectId;return work(async()=>{await readBrowserObjects(w,{kind:{concept:'object',info:'schema',feature:'function',module:'module'}[w.meta.group],query:w.meta.query||''});if(current.projectId===scope&&windows.get(w.key)===w){w.meta.catalogue=false;w.meta.namespace=null;w.meta.parent=null;w.browserFilterRestored=true;w.browserFilterError=false;actualWorkspace.schedule();}},'Ready');
}
function browserLocation(w){return Object.fromEntries(['catalogue','namespace','parent','kind','query','queryInput'].filter(key=>w.meta[key]!==undefined).map(key=>[key,structuredClone(w.meta[key])]));}
function switchBrowserGroup(w,group){
 if(!['concept','info','feature','module','resource'].includes(group)||w.meta.group===group||busy)return;
 if(group!=='resource'&&!w.meta.catalogue&&dirty){toast('Apply local input before changing selection');return;}
 // First visits start at the group's root. Returning visits restore its saved location.
 const saved=w.meta.browserLocations?.[group],location=saved&&typeof saved==='object'&&!Array.isArray(saved)?structuredClone(saved):{catalogue:!!w.meta.catalogue,namespace:null,parent:null,kind:null,query:'',queryInput:''};
 const commit=()=>{w.browserFilterRestored=true;w.browserFilterError=false;const locations=Object.fromEntries(['concept','info','feature','module','resource'].filter(key=>w.meta.browserLocations?.[key]).map(key=>[key,w.meta.browserLocations[key]]));locations[w.meta.group]=browserLocation(w);w.meta.browserLocations=locations;w.meta.group=group;for(const key of ['catalogue','namespace','parent','kind','query','queryInput'])w.meta[key]=location[key]??(key==='query'||key==='queryInput'?'':null);browser(w.key,true);actualWorkspace.schedule();};
 if(group!=='resource'&&!location.catalogue&&dirty){toast('Apply local input before changing selection');return;}
 if(group==='resource'||location.catalogue){commit();return;}
 const scope=current.projectId;return work(async()=>{await readBrowserObjects(w,{kind:{concept:'object',info:'schema',feature:'function',module:'module'}[group],query:location.query||''});if(current.projectId===scope&&windows.get(w.key)===w)commit();},'Ready');
}
function duplicateBrowser(source){const key=source.meta.group==='resource'&&source.key.startsWith('browser-tree:resource:')?workspaceRuntime.browserInstanceKey('tree','resource',resourceBrowser.root(source)):'browser:'+source.meta.group+':'+crypto.randomUUID(),w=browser(key);Object.assign(w.meta,structuredClone(source.meta),{catalogue:true});w.treeLastLocation=null;delete w.meta.mainWorkspace;browser(key);if(current.inventory?.status!=='available')work(()=>view.call('localInventory',{}),'실제 로컬 registry 목록');actualWorkspace.schedule();return w;}
let inventoryLoadScheduled=false;
function ensureBrowserInventory(){
 const projectionDemand=()=>!!$('#workspace.is-voxel-office')||!!$('#workspace-find-panel:not([hidden])')||[...windows.values()].some(w=>!w.el.hidden&&!w.folded&&w.el.isConnected&&((w.key==='browser'||w.key.startsWith('browser:')||w.key.startsWith('browser-tree:'))&&w.meta.group!=='resource'||!!w.elementSchema));
 const packDemand=()=>[...windows.values()].some(w=>w.key==='packs'&&!w.el.hidden&&!w.folded&&w.el.isConnected);
 const hasBrowser=projectionDemand();
 if(inventoryLoadScheduled||inventoryRequest||page!=='work'||(!hasBrowser&&!packDemand())||current.inventory&&(!hasBrowser||!browserProjection.needsRead()))return;
 inventoryLoadScheduled=true;controls();const scope=current.projectId,generation=view.generation,activation=view.scope?.projectActivation;
 const live=()=>current?.projectId===scope&&view.generation===generation&&view.scope?.projectActivation===activation&&page==='work';
 const load=async()=>{while(live()&&(busy||actualWorkspace.loading)){await whenIdle();await actualWorkspace.whenReady();}if(!live()){inventoryLoadScheduled=false;controls();ensureBrowserInventory();return;}if((!projectionDemand()&&!packDemand())||current.inventory&&(!projectionDemand()||!browserProjection.needsRead())){inventoryLoadScheduled=false;controls();return;}const accepted=!!current.inventory&&projectionDemand()&&browserProjection.needsRead()&&view.canReusePostConfirmState('relationsMap');work(async()=>{try{if(!current.inventory&&projectionDemand()&&browserProjection.needsRead()){await readBrowserRelations(false,true);if(current.projectId===scope)relationsUI.acceptRestoredProjection();}else{if(!current.inventory){const visible=[...windows.values()].filter(w=>w.el.isConnected&&!w.el.hidden&&!w.folded),validated=current.validatedRelationsVersion;
 // Only the warm single-property restore with a still-validated relation map
 // needs this short inventory-only completion. Cold/multi-window reads retain
 // their original scheduling, and the host still admits the exact revision.
 const shortRestore=view.inventoryCompletion===true&&typeof validated==='string'&&browserProjection.snapshot().relationVersion===validated&&visible.length===1&&!!visible[0].elementSchema;
 await readCurrentView('localInventory',{},live,shortRestore?{completion:true}:{});}if(projectionDemand()&&browserProjection.needsRead())await readBrowserRelations();}}catch(error){browserProjection.failed();throw error;}},null,{useCurrentRevision:accepted,allowProjectMenu:accepted,allowPlacedFinder:true}).finally(()=>{inventoryLoadScheduled=false;controls();renderObjects();});};setTimeout(load,0);
}

function packWindow(){const w=openWindow('packs','팩 관리',480,360);renderPacks(w);return w;}
function renderPacks(w=windows.get('packs')){
 if(!w)return;const scope=current.projectId,generation=view.generation,inventory=current.inventory;
 const declarations=(inventory?.declarations||[]).filter(row=>row.owned&&row.kind==='view'&&row.namespace===current.namespace);
 const stamp=JSON.stringify([scope,generation,inventory?.status,inventory?.packs,declarations.map(row=>row.id)]);
 if(w.packListStamp===stamp&&w.body.firstElementChild===w.packListNode)return;
 const alive=()=>current.projectId===scope&&view.generation===generation&&windows.get('packs')===w&&w.el.isConnected;
 if(deferPointerPresentation(w.body,()=>{if(alive())renderPacks(w);}))return;
 const detailsOpen=w.body.querySelector('details')?.open===true;
 w.packListStamp=stamp;
 if(inventory?.status!=='available'){w.body.innerHTML='<div class="window-content">'+(inventory?'실제 로컬 팩 목록을 읽지 못했습니다.':'실제 로컬 팩 목록을 불러오는 중입니다.')+'</div>';w.packListNode=w.body.firstElementChild;return;}
 const owner=inventory.packs.find(p=>p.owned),deps=owner?.dependencies||{};
 w.body.innerHTML=`<div class="window-content"><h2>프로젝트의 팩</h2><p class="small">의미 객체 브라우저의 탭과 별도로 관리합니다.</p>${inventory.packs.map(p=>`<div class="pack-row" data-pack="${esc(p.namespace)}"><input type="checkbox" aria-label="${esc(p.namespace)} 의존성 선언" ${p.owned||deps[p.namespace]?'checked':''} disabled><strong title="${esc(p.namespace)}">${esc(p.namespace)}</strong><span class="tag">${esc(p.version)}</span><small>${p.owned?'현재 소유 namespace':deps[p.namespace]?'직접 의존성':'등록 팩'}</small></div>`).join('')}<div class="editor-note">실제 registry와 직접 의존성 선언입니다. 빌드 포함 여부·설치·구매·추가·제외·업데이트 정책은 연결되지 않았습니다.</div></div>`;
 w.packListNode=w.body.firstElementChild;
 if(!declarations.length)return;
 const section=document.createElement('details'),summary=document.createElement('summary');section.open=detailsOpen;
 summary.textContent='프로젝트 창 선언';section.append(summary);
 const hint=document.createElement('p');hint.className='small';
 hint.textContent='창을 선택하고 메뉴 표시를 설정한 뒤 Review와 Confirm을 완료하세요.';
 section.append(hint);
 for(const {id} of declarations)section.append(button(id,async()=>{
  if(!alive()||w.el.hidden||w.packOpenIntent)return;
  const intent={id};w.packOpenIntent=intent;try{
   while(busy){await whenIdle();if(!alive()||w.el.hidden||w.packOpenIntent!==intent)return;}
   if(!alive()||w.el.hidden||!current.inventory?.declarations?.some(row=>row.id===id&&row.kind==='view'&&row.owned===true&&row.namespace===current.namespace))return;
   await openBrowserDefinition({id,kind:'view',owned:true,valid:false});
  }finally{if(w.packOpenIntent===intent)w.packOpenIntent=null;}
 }));
 w.body.querySelector('.window-content').append(section);
}
async function connectInstalledPack(){const scope=current.projectId;await whenIdle();if(current.projectId!==scope)return;return work(async()=>{const result=await view.call('installedPackOptions',{}),options=result.options;if(current.projectId!==scope||!Array.isArray(options))throw Error('설치 팩을 읽지 못했습니다.');modal('설치된 팩 연결',`<p>로컬 설치에 등록된 팩만 연결합니다. 의존 팩은 함께 검토하며 기존 등록을 덮지 않습니다.</p><select aria-label="연결할 설치 팩" data-installed-pack-choice>${options.map(row=>'<option value="'+esc(row.id)+'">'+esc(row.id+' · '+row.version)+'</option>').join('')}</select><div class="actions"><button type="button" class="primary" data-installed-pack-review>연결 검토</button></div>`,(r,close)=>{$('[data-installed-pack-review]',r).onclick=()=>{const id=$('[data-installed-pack-choice]',r).value;return work(async()=>{if(current.projectId!==scope||!id)throw Error('프로젝트 또는 팩 선택이 바뀌었습니다.');let target=targetChoices.get(scope)||current.runTarget;if(!(current.targets||[]).includes(target))target=current.targets?.[0];await view.update();await view.call('addProjectPack',{id});await view.update();await view.call('reviewGroup',{ids:[current.namespace+'::ProjectManifest'],target});close();actualWorkspace.activateBackground(null);showReview();},'팩 등록 검토 · 확정 전에는 연결되지 않습니다.');};});},'설치 팩 선택');}
function showPackInventory(){return work(async()=>{await view.call('localInventory',{});if(current.inventory?.status!=='available')throw Error('실제 로컬 팩 목록을 읽지 못했습니다.');packWindow();},'실제 로컬 팩 목록');}
function declarationDialog(kind,parent=null){if(kind==='function'&&!parent)return declarationEditors.createFeature();const scope=current.projectId,namespace=current.namespace,label={object:'개념',schema:'스키마',category:'카테고리',concept:'개념 선언',function:'기능',module:'모듈',enum:'종류'}[kind];if(!label)throw Error('지원되는 선언 종류를 선택하세요.');modal(parent?'바리에이션 만들기':'새 '+label+' 만들기',`<form>${parent?'<p data-variation-parent>부모 · '+esc(parent.id)+'</p><p class="small">새 객체는 이 부모를 상속합니다. 다르게 사용할 값만 새 객체에서 재정의합니다.</p>':''}<div class="field"><label>이름</label><input id="new-declaration-name" maxlength="64" required></div><div class="actions"><button class="primary" id="new-declaration" type="submit">만들기</button></div><p class="small">최종 반영은 선언과 프로젝트 등록 변경을 함께 검토합니다.</p></form>`,(r,close)=>{$('form',r).onsubmit=e=>{e.preventDefault();const name=$('#new-declaration-name',r).value.trim();work(async()=>{if(!/^[A-Za-z_][A-Za-z0-9_]*$/.test(name))throw Error('영문·숫자·밑줄로 선언 이름을 입력하세요.');if(current.projectId!==scope||current.namespace!==namespace)throw Error('선언을 추가할 프로젝트가 바뀌었습니다. 입력은 유지됩니다.');await view.call(parent?'createVariation':'createDeclaration',parent?{id:namespace+'::'+name,parent:parent.id,revision:parent.revision,hash:parent.textHash}:{id:namespace+'::'+name,kind});if(['object','schema'].includes(kind)){await view.call('schema',{id:current.draft.id});close();showSchema();}else{close();const activeBrowser=windows.get('browser');if(activeBrowser&&['function','module'].includes(kind)){activeBrowser.meta.group=kind==='function'?'feature':'module';activeBrowser.meta.catalogue=false;browser('browser');}editor();const source=windows.get('source');if(source){source.el.hidden=false;focusWindow(source);actualWorkspace.schedule();}await inspectDeclaration(current.draft.id);declarationEditors.open();}},'선언 공유 초안 생성 · 최종 반영 없음');};});}
async function readSourceUnits(input={}){
 const scope=current.projectId,generation=view.generation;
 for(let attempt=0;attempt<4;attempt++){
  if(current.projectId!==scope||view.generation!==generation)throw Error('scope_changed');
  await view.update();
  try{return await view.call('sourceUnits',input);}catch(error){if(error.message!=='stale_revision'||attempt===3)throw error;}
 }
}
function browserRetirement(){return (current.retirements||[]).find(row=>['pending','restoring'].includes(row.state));}
const browserObjectName=id=>browserProjection.row(id)?.title||id.split('::').at(-1);
function browserActionMenu(e,w){
 const items=[['기본 순서','original'],['이름 오름차순','name'],['이름 내림차순','name-desc'],['최근 생성순','newest']].map(([name,sort])=>[(w.meta.sort===sort?'✓ ':'')+name,()=>{if(sort==='newest'){toast('이 목록에는 생성 시각 정보가 없어 최근 생성순을 사용할 수 없어요.');return;}w.meta.sort=sort;renderObjects(w.key);actualWorkspace.schedule();}]);
 const scope=current.projectId,archives=(current.retirements||[]).filter(row=>['pending','confirmed'].includes(row.state));
 if(archives.length)items.push(['삭제 항목 복구',()=>contextMenu(e.clientX,e.clientY,archives.map(row=>[row.label||row.ids.map(browserObjectName).join(' · '),()=>recoverBrowserRemoval(row,()=>current.projectId===scope&&windows.get(w.key)===w)]))]);
 contextMenu(e.clientX,e.clientY,items);
}
function browserCommitScope(w,items){if(current.folderMove)return [{id:current.folderMove.id,revision:current.folderMove.revision,dirty:true}];const removal=browserRetirement();return removal?[{id:removal.manifest,revision:removal.manifestRevision,dirty:removal.manifestDirty}]:items.filter(row=>row.owned!==false&&row.id.startsWith(current.namespace+'::')&&['object','schema','category','concept','function','module','implementation','enum'].includes(row.kind));}
async function removalRefresh(owner=null){const scope=current.projectId,w=windows.get('schema'),id=w?.elementScope===scope?w.elementSchema?.id:null;await readBrowserRelations();if(id&&current.projectId===scope&&current.draft?.id===id&&windows.get('schema')===w&&!(current.retirements||[]).some(row=>row.ids.includes(id)&&['pending','confirmed'].includes(row.state))){await readCurrentView('schema',{id},()=>current.projectId===scope&&windows.get('schema')===w&&current.draft?.id===id);if(current.schema?.id===id)elementEditors.show(current.schema);}for(const w of windows.values())if(w.browserScope===current.projectId){w.browserCommitStamp=null;renderObjects(w.key);}if(owner)for(const row of [...(current.editorViews||[])]){const card=windows.get('editor-'+row.view);if(row.mode!=='properties'||row.id!==owner||card?.elementScope!==scope||card.elementSchema?.id!==owner)continue;for(let attempt=0;attempt<3;attempt++){if(current.projectId!==scope||!current.editorViews?.some(now=>now.view===row.view&&now.id===owner&&now.authorBinding===row.authorBinding))break;try{await view.call('openEditorView',{view:row.view,id:owner,viewMode:'properties'});const fresh=current.editorViews.find(now=>now.view===row.view&&now.authorBinding===row.authorBinding);if(fresh)elementInstances.show(fresh);break;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}}elementEditors.refreshProjection();elementInstances.refreshProjection();actualWorkspace.schedule();}
async function informationArchiveRpc(endpoint,input,scope,alive,surface=null){for(let attempt=0;attempt<3;attempt++){if(current.projectId!==scope||!alive())throw Error('scope_changed');await view.update();try{return await view.call(endpoint,{...input,...(surface||{})});}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}}
async function informationArchiveAction(receipt,action,alive=()=>true,surface=null){
 const scope=current.projectId,key=scope+'|archive-outcome|'+receipt.token+':'+action,prior=blueprintInputs.get(key),input={action,token:receipt.token};
 const query=()=>informationArchiveRpc('browserArchiveOutcome',input,scope,alive,surface);
 const clear=record=>{if(blueprintInputs.get(key)===record){blueprintInputs.delete(key);actualWorkspace.schedule();}};
 for(const [otherKey,record] of blueprintInputs)if(otherKey!==key&&otherKey.startsWith(scope+'|archive-outcome|')&&record.kind==='information-retirement'&&record.token===receipt.token){const checked=await informationArchiveRpc('browserArchiveOutcome',{action:record.action,token:record.token},scope,alive,surface);if(!checked.settled&&!checked.unapplied)throw Error('이전 삭제·복구 결과를 먼저 확인해 주세요. 입력은 유지됩니다. [archive-outcome]');if(blueprintInputs.get(otherKey)===record){blueprintInputs.delete(otherKey);actualWorkspace.schedule();}}
 if(prior){const outcome=await query();if(outcome.settled){clear(prior);return outcome;}if(!outcome.unapplied)throw Error('이전 삭제·복구 결과와 현재 입력이 달라요. 입력을 보관하고 현재 항목을 확인해 주세요. [archive-outcome]');clear(prior);}
 const record={kind:'information-retirement',token:receipt.token,action,owner:receipt.owner,ids:receipt.ids};blueprintInputs.set(key,record);await actualWorkspace.flushInputs();
 try{const result=await informationArchiveRpc('browserRetirement',input,scope,alive,surface);if(!result.checkpointSaved)throw Error('archive-checkpoint-unconfirmed');clear(record);return result;}
 catch(error){if(current.projectId===scope&&alive()){try{const outcome=await query();if(outcome.settled){clear(record);return outcome;}if(outcome.unapplied){clear(record);throw Error('삭제·복구가 적용되지 않았어요. 입력은 유지되며 다시 선택해 시도할 수 있어요. [archive-unapplied]');}}catch(check){if(check.message?.includes('[archive-unapplied]'))throw check;}}
  throw Error('삭제·복구 결과를 확인하지 못했어요. 재전송 전에 결과를 확인하며 입력은 보관해요. [archive-outcome]');}
}
async function removeOwnFunction(w,schema,method){
 const scope=current.projectId;if(w.elementScope!==scope||windows.get(w.key)!==w)return;const surface=informationArchiveSurface(w,schema),alive=()=>current.projectId===scope&&windows.get(w.key)===w&&w.elementScope===scope&&w.elementSchema?.id===schema.id&&(!surface||current.editorViews?.some(row=>row.view===surface.view&&row.id===schema.id&&row.authorBinding===surface.viewBinding));
 if(!alive()||method.writable===false)return;
 return requestBrowserRemoval([method.id],alive,{owner:schema.id,hash:schema.textHash,functionHash:method.hash,label:method.name,window:w,function:method.id,surface});
}
function informationArchiveSurface(w,schema){if(!w.meta.view)return null;const row=current.editorViews?.find(row=>row.view===w.meta.view&&row.id===schema.id&&row.mode==='properties');if(!row?.authorBinding)throw Error('정보 편집창의 연결이 바뀌었어요. 입력은 유지됩니다.');return {view:row.view,id:schema.id,viewBinding:row.authorBinding};}
async function removeOwnImplementation(w,schema,method){const scope=current.projectId,surface=informationArchiveSurface(w,schema),alive=()=>current.projectId===scope&&windows.get(w.key)===w&&w.elementScope===scope&&w.elementSchema?.id===schema.id&&(!surface||current.editorViews?.some(row=>row.view===surface.view&&row.id===schema.id&&row.authorBinding===surface.viewBinding));if(!alive()||method.writable===false)return;return requestBrowserRemoval([method.id],alive,{owner:schema.id,hash:schema.textHash,functionHash:method.hash,label:method.name,window:w,function:method.id,mode:'implementation-only-v1',surface});}
async function removeModuleImplementation(w,schema,requirement){const scope=current.projectId,surface=informationArchiveSurface(w,schema),alive=()=>current.projectId===scope&&windows.get(w.key)===w&&w.elementScope===scope&&w.elementSchema?.id===schema.id&&(!surface||current.editorViews?.some(row=>row.view===surface.view&&row.id===schema.id&&row.authorBinding===surface.viewBinding));if(!alive()||schema.kind!=='schema')return;const functionId=requirement.function,provider=schema.providers?.find(row=>row.function===functionId&&row.origin===schema.id);if(!provider||!schema.requirements?.some(row=>row.function===functionId)&&!schema.ownFunctions?.some(row=>row.id===functionId&&row.origin===schema.id&&row.writable))return;return requestBrowserRemoval([functionId],alive,{owner:schema.id,hash:schema.textHash,implementation:provider.implementation,label:browserProjection.rows().find(row=>row.id===functionId)?.name||functionId.split('::').at(-1),window:w,function:functionId,mode:'information-binding-v1',surface});}
function undoOwnFunction(w,schema,redo){
 const scope=current.projectId,alive=()=>current.projectId===scope&&windows.get(w.key)===w&&w.elementScope===scope&&w.elementSchema?.id===schema.id;
 if(!alive())return false;
 if(redo){const record=w.meta.functionRemovalRedo,method=schema.ownFunctions?.find(row=>row.id===record?.function)||(['information-binding-v1','information-copy-v1'].includes(record?.mode)?schema.requirements?.find(row=>row.function===record?.function):null);if(record?.scope!==scope||record.owner!==schema.id||!method)return false;if(['information-binding-v1','information-copy-v1'].includes(record.mode)&&schema.requirements?.some(row=>row.function===record.function))removeModuleImplementation(w,schema,{function:record.function});else if(['implementation-only-v1','information-copy-v1'].includes(record.mode))removeOwnImplementation(w,schema,method);else removeOwnFunction(w,schema,method);return true;}
 const receipt=(current.retirements||[]).find(row=>row.owner===schema.id&&row.token===w.meta.functionRemovalUndo&&row.state==='pending');if(!receipt)return false;
 recoverBrowserRemoval(receipt,alive,informationArchiveSurface(w,schema));return true;
}
async function requestBrowserRemoval(ids,alive=()=>true,information=null){
 const scope=current.projectId,selection=[...new Set(ids)];let plan;await whenIdle();while(busy)await whenIdle();if(!alive()||current.projectId!==scope)return;
 const guard=()=>{if(!alive()||current.projectId!==scope||page!=='work')throw Error('삭제할 프로젝트나 창이 바뀌었습니다.');if(blueprintPending(information?[information.owner,...selection,...(plan?.ids||[])]:selection))throw Error('삭제할 항목의 입력을 먼저 저장하거나 취소해 주세요. 입력은 유지됩니다.');};
 const rpc=async(endpoint,input)=>{for(let attempt=0;attempt<3;attempt++){await view.update();guard();try{return await view.call(endpoint,{...input,...(information?.surface||{})});}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}};
 await work(async()=>{guard();if(information||selection.some(id=>browserProjection.rows().find(row=>row.id===id)?.kind==='enum')){let reconciled=false;for(const [key,record] of blueprintInputs)if(key.startsWith(scope+'|archive-outcome|')&&record.kind==='information-retirement'&&(information?record.owner===information.owner:record.ids?.some(id=>selection.includes(id)))){const checked=await informationArchiveRpc('browserArchiveOutcome',{action:record.action,token:record.token},scope,alive,information?.surface);if(!checked.settled&&!checked.unapplied)throw Error('이전 삭제·복구 결과를 먼저 확인해 주세요. 입력은 유지됩니다. [archive-outcome]');if(blueprintInputs.get(key)===record){blueprintInputs.delete(key);actualWorkspace.schedule();}reconciled||=checked.settled;}if(reconciled){await removalRefresh();toast('이전 삭제·복구 결과를 확인했어요. 현재 항목에서 다시 선택해 주세요.');return;}}if(!selection.length||selection.length>32||(!information&&selection.some(id=>!browserProjection.rows().some(row=>row.id===id&&row.owned!==false))))throw Error('이 프로젝트의 삭제할 항목을 다시 선택해 주세요.');await assertBrowserDataApplied(information?[information.owner,...selection]:selection);plan=await rpc('planBrowserRemoval',{ids:selection,...(information?{information:{owner:information.owner,hash:information.hash,...(information.mode==='information-binding-v1'?{implementation:information.implementation}:{functionHash:information.functionHash}),...(information.mode?{mode:information.mode}:{})}}:{})});},'',{flushWorkspace:false});
 if(!plan||!alive()||current.projectId!==scope)return;
 const names=information?.label||selection.map(browserObjectName).join(' · '),implementationOnly=['implementation-only-v1','information-binding-v1'].includes(information?.mode);
 if(plan.state==='unavailable'&&plan.code==='REMOVAL_GRAPH_BUDGET'){modal('의미 객체 삭제',`<p>${esc(names)}을(를) 삭제할 수 없어요.</p><p class="small">현재 프로젝트의 선언 수(${esc(plan.count)})가 삭제 검증의 지원 범위(${esc(plan.limit)})를 초과해 참조를 안전하게 확인할 수 없습니다. 원본과 작업 사본은 변경하지 않았어요.</p>`);return;}
 if(plan.state!=='blocked'&&plan.state!=='planned'){modal('의미 객체 삭제','<p>삭제 계획을 확인할 수 없습니다. 원본과 작업 사본은 변경하지 않았어요.</p>');return;}
 if(plan.state==='blocked'){modal('의미 객체 삭제',`<p>${esc(names)}을 참조하는 항목이 있어 삭제할 수 없어요.</p><p class="small">${esc([...new Set(plan.references.map(row=>browserObjectName(row.source)))].join(' · '))}</p><p class="small">참조와 하위 객체는 변경하지 않았어요.</p>`);return;}
 let attempted=false;
 modal(implementationOnly?'구현 삭제':'의미 객체 삭제',`<p>${esc(names)}${implementationOnly?'의 구현을 삭제할까요?':'을 작업 사본에서 삭제할까요?'}</p>${implementationOnly?`<p class="small">${plan.mode==='information-binding-v1'?'이름과 입출력은 유지해요. 이 정보의 연결만 해제하고 구현 원문은 보관해요.':'이름과 입출력 정의는 유지됩니다. 원본과 편집 초안은 복구할 수 있게 보관해요.'}</p><p class="small">최종 반영은 변경 검토에서 별도로 확정해요.</p>`:'<p class="small">원본 파일과 편집 초안은 복구할 수 있게 보관해요. 최종 반영은 변경 검토에서 별도로 확정해요.</p>'}<div class="actions">${implementationOnly?'<button type="button" class="secondary" data-implementation-cancel>취소</button>':''}<button class="danger secondary" id="delete-object" ${implementationOnly?'data-implementation-confirm':''} data-operation>${implementationOnly?'구현 삭제':'삭제'}</button></div>`,(root,close)=>{$('[data-implementation-cancel]',root)?.addEventListener('click',close);$('#delete-object',root).onclick=()=>{if(attempted||busy)return;return work(async()=>{guard();if(!root.isConnected)throw Error('삭제 창이 닫혔습니다.');attempted=true;$('#delete-object',root).dataset.supported='false';try{const result=information||plan.mode==='enum-definition-v1'?await informationArchiveAction({...plan,...(information?{owner:information.owner}:{})},'apply',alive,information?.surface):await rpc('browserRetirement',{action:'apply',token:plan.token});if(information&&alive()){information.window.meta.functionRemovalUndo=plan.token;delete information.window.meta.functionRemovalRedo;}close();if(!result.checkpointSaved)try{await view.call('saveDraft',{});}catch(error){await removalRefresh();throw Error('삭제 변경은 작업 사본에 적용됐지만 보관 저장을 확인하지 못했어요. 임시 저장을 눌러 다시 확인해 주세요.');}await removalRefresh(information?.owner);}catch(error){if((information||plan.mode==='enum-definition-v1')&&error.message?.includes('[archive-unapplied]')&&root.isConnected){attempted=false;$('#delete-object',root).dataset.supported='true';}throw error;}},'삭제 변경을 보관했어요. 최종 반영 전에는 변경 취소로 되돌릴 수 있어요.');};});
}
async function recoverBrowserRemoval(receipt,alive,surface=null){
 const scope=current.projectId;await whenIdle();while(busy)await whenIdle();if(!alive()||current.projectId!==scope)return;return work(async()=>{const guard=()=>{if(!alive()||current.projectId!==scope||!(current.retirements||[]).some(row=>row.token===receipt.token&&row.state===receipt.state))throw Error('복구할 항목이 바뀌었습니다. 다시 선택해 주세요.');const deferred=receipt.mode==='enum-definition-v1'?[...schemaInputs].filter(([key,value])=>value.kind==='enum-values'&&key.startsWith(scope+'|')&&receipt.ids.some(id=>key.startsWith(scope+'|'+id+'|'))):[];if(blueprintPending([receipt.manifest,...(receipt.owner?[receipt.owner]:[]),...receipt.ids,...(receipt.function?[receipt.function]:[])],true,{map:schemaInputs,cells:deferred}))throw Error('관련 항목의 입력을 먼저 처리해 주세요. 입력은 유지됩니다.');};for(let attempt=0;attempt<3;attempt++){await view.update();guard();try{if(receipt.owner||receipt.mode==='enum-definition-v1')await informationArchiveAction(receipt,'recover',alive,surface);else await view.call('browserRetirement',{action:'recover',token:receipt.token});break;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}
 if(!receipt.owner&&receipt.mode!=='enum-definition-v1')try{await view.call('saveDraft',{});}catch(error){await removalRefresh();throw Error('복구 변경은 적용됐지만 보관 저장을 확인하지 못했어요. 임시 저장을 눌러 다시 확인해 주세요.');}if(receipt.owner)for(const w of windows.values())if(w.elementScope===scope&&w.elementSchema?.id===receipt.owner){delete w.meta.functionRemovalUndo;w.meta.functionRemovalRedo={scope,owner:receipt.owner,function:receipt.function,mode:receipt.mode};}await removalRefresh(receipt.owner);
 },'삭제 항목을 복구했어요. 최종 소스 반영은 변경 검토에서 확인해 주세요.');
}
function refreshBrowserCommitStatus(w,items){
 const rows=browserCommitScope(w,items),scope=current.projectId,ids=rows.map(row=>row.id);if(!ids.length||ids.length>64){w.browserCommitStamp=null;w.browserCommitStatus=null;updateBrowserCommitActions(w,null);return;}
 const stamp=JSON.stringify([scope,w.meta.group,w.meta.namespace,w.meta.parent,w.meta.query,rows.map(row=>[row.id,row.revision,row.dirty]),browserRetirement(),current.folderMove,current.draft?.id,current.draft?.revision]);if(w.browserCommitStamp===stamp||w.browserCommitPending)return;
 w.browserCommitPending=true;w.browserCommitStamp=stamp;updateBrowserCommitActions(w,null);
 const ownerAlive=()=>current.projectId===scope&&windows.get(w.key)===w&&w.el.isConnected,alive=()=>ownerAlive()&&w.browserCommitStamp===stamp;
 (async()=>{try{for(let attempt=0;attempt<3;attempt++){await whenIdle();if(!alive())return;await view.update();try{const status=await view.call('browserDrafts',{action:'status',ids});if(alive()){w.browserCommitStatus={...status,scope,retirement:browserRetirement(),folderMove:current.folderMove};updateBrowserCommitActions(w,status);}return;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}}catch{if(alive()){w.browserCommitStatus={state:'error'};updateBrowserCommitActions(w,w.browserCommitStatus);toast('변경 상태를 확인하지 못했어요. 검색을 눌러 다시 확인해 주세요. [browser-draft-status]');}}finally{w.browserCommitPending=false;if(ownerAlive())updateBrowserCommitActions(w,w.browserCommitStatus,busy);if(ownerAlive()&&w.browserCommitStamp!==stamp)renderObjects(w.key);}})();
}
async function browserCommitAction(w,action){if(w.browserActionQueued)return;w.browserActionQueued=true;const status=w.browserCommitStatus,owner=current.projectId,dataDiscard=action==='discard'?Object.entries(w.meta.browserData?.dataInputs||{}).filter(([,record])=>status?.ids?.includes(record.id)).map(([key,record])=>({key,record,stamp:JSON.stringify(record)})):[];controls();try{await whenIdle();while(busy)await whenIdle();return await work(async()=>{
 const scope=current.projectId;if(scope!==owner)throw Error('저장할 프로젝트가 바뀌었습니다. 입력은 유지됩니다.');if(!status||status.scope!==scope||windows.get(w.key)!==w)throw Error('변경 상태를 다시 확인해 주세요.');
 const removal=status.retirement,folderMove=status.folderMove;if(folderMove&&JSON.stringify(folderMove)!==JSON.stringify(current.folderMove))throw Error('분류 변경 상태가 바뀌었습니다. 다시 확인해 주세요.');if(removal&&JSON.stringify(removal)!==JSON.stringify(browserRetirement()))throw Error('삭제·복구 변경 상태를 다시 확인해 주세요.');if(folderMove?blueprintPending(folderMove.movingIds):removal?blueprintPending([removal.manifest,...(removal.owner?[removal.owner]:[]),...removal.ids]):dirty||[...schemaInputs.keys(),...blueprintInputs.keys(),...viewInputs.keys(),...conflictInputs.keys()].some(key=>key.startsWith(scope+'|')))throw Error('편집창의 미적용 입력을 먼저 적용해 주세요. 입력은 유지됩니다.');
 if(action==='confirm'){const ids=removal||folderMove?status.ids:status.reviewIds;if(!status.dirty||!ids.length)return;await assertBrowserDataApplied(ids);await view.update();let target=targetChoices.get(scope)||current.runTarget;if(!(current.targets||[]).includes(target)){if(current.targets?.length===1)target=current.targets[0];else{showTargets();throw Error('프로젝트가 선언한 검증 대상을 선택한 뒤 다시 확정해 주세요.');}}await view.call('reviewGroup',{ids,target});showReview();return;}
 if(action==='discard'&&[...(w.browserDataJobs?.values()||[])].some(job=>status.ids.includes(job.record.id)))throw Error('값을 적용하는 중이에요. 완료한 뒤 다시 취소해 주세요. 입력은 유지됩니다.');
 const payload={action,ids:status.ids,revisions:status.rows.map(row=>row.revision),hashes:status.rows.map(row=>row.hash),checkpointHash:status.checkpointHash,ownerHash:status.ownerHash};
 // Only transport admission rejection guarantees non-execution. Keep the displayed CAS proof unchanged.
 if(action==='discard'&&(removal?.owner||removal?.mode==='enum-definition-v1'))await informationArchiveAction(removal,removal.state==='pending'?'recover':'cancel',()=>current.projectId===scope&&windows.get(w.key)===w);else for(let attempt=0;attempt<3;attempt++){if(current.projectId!==scope||windows.get(w.key)!==w)throw Error('scope_changed');await view.update();try{await view.call('browserDrafts',payload);break;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}
 for(const row of dataDiscard)if(w.meta.browserData?.dataInputs?.[row.key]===row.record&&JSON.stringify(row.record)===row.stamp)delete w.meta.browserData.dataInputs[row.key];
 if(removal||folderMove)await removalRefresh();else{await readBrowserRelations();w.browserCommitStamp=null;browserData.saved();renderObjects(w.key);}
},action==='save'?'작업 사본을 저장했습니다. 최종 소스는 바뀌지 않았습니다.':action==='discard'?(w.browserCommitStatus?.retirement?'삭제·복구 변경을 취소했어요. 다른 입력은 유지됩니다.':'적용된 변경을 마지막 저장본으로 되돌렸습니다.'):'');}finally{w.browserActionQueued=false;controls();}}

function copyAwareReviewPending(ids,scope){
 const involved=new Set(ids);for(const [key,value] of blueprintInputs){if(!key.startsWith(scope+'|'))continue;let copy=null;
  if(value?.kind==='copy-selection'&&key===scope+'|v508-copy|'+value.copy?.owner+'|'+value.copy?.function)copy=value.copy;
  else if(key.startsWith(scope+'|v508-author|'))for(const [choiceKey,choice] of blueprintInputs)if(choice?.kind==='copy-selection'&&choiceKey===scope+'|v508-copy|'+choice.copy?.owner+'|'+choice.copy?.function&&key.startsWith(scope+'|v508-author|'+choice.copy.function+'|slot:'+choice.copy.owner+':'+choice.copy.implementation+'|')){copy=choice.copy;break;}
  if(!copy||[copy.owner,copy.function,copy.implementation].some(id=>involved.has(id)))return true;
 }return false;
}
function captureBrowserDiscard(schema){const owner=current.projectId,rows=[];for(const w of windows.values())if(w.elementScope===owner)for(const meta of new Set([w.meta?.variations,...Object.values(w.meta?.elementBrowsers||{})])){const record=meta?.renameInput;if(record?.id===schema.id&&record.applied&&!record.open&&record.text===record.ackName&&record.hash===schema.textHash&&record.revision===schema.revision)rows.push({meta,record,stamp:JSON.stringify(record)});}return {owner,rows};}
function finishBrowserDiscard(snapshot){if(!snapshot||current.projectId!==snapshot.owner)return;for(const row of snapshot.rows)if(row.meta.renameInput===row.record&&JSON.stringify(row.record)===row.stamp)delete row.meta.renameInput;actualWorkspace.schedule();}
async function assertBrowserDataApplied(ids){
 const scope=current.projectId,chosen=new Set(ids),pending=[];
 for(const w of windows.values()){if(w.elementScope!==scope&&w.browserDataView?.scope!==scope)continue;for(const meta of new Set([w.meta?.browserData,w.meta?.variations,...Object.values(w.meta?.elementBrowsers||{})]))for(const [key,record] of Object.entries(meta?.dataInputs||{}))if(chosen.has(record.id))pending.push({record,get:()=>meta.dataInputs[key],stamp:JSON.stringify(record)});for(const job of [...(w.elementDataJobs?.values()||[]),...(w.browserDataJobs?.values()||[])])if(chosen.has(job.record.id))throw Error('값을 적용하는 중입니다. 완료한 뒤 다시 검토해 주십시오.');}
 for(const w of windows.values())if(w.elementScope===scope)for(const meta of new Set([w.meta?.variations,...Object.values(w.meta?.elementBrowsers||{})])){const name=meta?.renameInput;if(name&&chosen.has(name.id))pending.push({record:{id:name.id,column:'value:"editorName"',raw:name.text,inputKind:'text',type:'string',kind:'metadata'},get:()=>meta.renameInput,stamp:JSON.stringify(name)});}
 if(!pending.length)return;const objects=[...new Set(pending.map(row=>row.record.id))];let result;
 for(let attempt=0;attempt<3;attempt++){await view.update();if(current.projectId!==scope)throw Error('검토할 프로젝트가 바뀌었습니다.');try{result=await view.call('browserElements',{ids:objects});break;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}
 if(current.projectId!==scope||result?.projectId!==scope)throw Error('검토할 프로젝트가 바뀌었습니다.');
 for(const {record,get,stamp} of pending){if(JSON.stringify(get())!==stamp)throw Error('검토 중 새 입력이 생겼습니다. 입력을 적용한 뒤 다시 검토해 주십시오.');const row=result.rows.find(row=>row.id===record.id&&row.status==='available'),field=row?.fields.find(field=>field.column===record.column);let value;try{value=schemaValueJson({value:record.raw,type:record.inputKind==='boolean'?'checkbox':'text',checked:record.raw==='true'},{inputKind:record.inputKind,type:record.type,kind:record.kind,cardinality:'single'});}catch{}if(!field?.writable||value!==field.valueJson)throw Error('보관된 Data 입력을 Enter로 적용하거나 Esc로 취소한 뒤 다시 검토해 주십시오. 입력은 유지됩니다.');}
}
function directPropertySaveAllowed(){
 return !!current?.projectId&&current.kind==='project'&&current.namespace!=='Confectory.AISettings'&&
  !['running','dispatching'].includes(current.aiState)&&!current.workers?.length&&!current.aiPreview&&
  !localChatDevelopment.hosting()&&!current.relayChat;
}
async function directPropertySave(id,proof,alive){
 if(!Array.isArray(proof)||!proof.length||!directPropertySaveAllowed())return false;
 const ids=proof.map(row=>row.id),scope=current.projectId,target=targetChoices.get(scope)||current.runTarget;
 if(!ids.includes(id)||new Set(ids).size!==ids.length||!(current.targets||[]).includes(target))return false;
 const guard=()=>alive()&&current.projectId===scope&&directPropertySaveAllowed()&&!dirty&&!blueprintPending(ids,true);
 if(!guard())return false;
 if(current.draft?.id!==id)for(let attempt=0;attempt<3;attempt++){
  await view.update();if(!guard())return false;
  try{await view.call('select',{id});break;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}
 }
 await assertBrowserDataApplied(ids);
 if(proof.length===2&&proof[0].combined===true){
  let result;
  for(let attempt=0;attempt<3;attempt++){
   if(attempt)await view.update();if(!guard()||current.draft?.id!==id||(targetChoices.get(scope)||current.runTarget)!==target)return false;
   try{result=await view.call('directPropertyConfirm',{proof,target});break;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}
  }
  if(!result?.sourceConfirmed){showReview();throw Error('최종 소스에 저장하지 못했습니다. 초안은 유지됩니다.');}
  reviewSelections.delete(scope);closeWindow('review');await declarationEditors.afterAuthorConfirm?.(ids,scope);
  const properties=windows.get('schema');
  if(properties&&!properties.el.hidden&&properties.meta.id===current.draft?.id)showSchema();
  toast('저장했습니다.');return true;
 }
 for(let attempt=0;attempt<3;attempt++){
  await view.update();if(!guard()||current.draft?.id!==id||(targetChoices.get(scope)||current.runTarget)!==target)return false;
  try{await view.call('reviewGroup',{ids,target});break;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}
 }
 const review=current.review;
 const hash=async text=>Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',new TextEncoder().encode(text))),b=>b.toString(16).padStart(2,'0')).join('');
 if(review?.status!=='ready'||review.units?.length!==proof.length){showReview();throw Error('저장 검증에 실패했습니다. 초안은 유지됩니다.');}
 for(let i=0;i<proof.length;i++){
  const row=review.units[i],expected=proof[i];
  if(row.id!==expected.id||String(row.revision)!==String(expected.revision)||
     await hash(row.after)!==expected.hash||await hash(row.before)!==expected.beforeHash){
   showReview();throw Error('저장할 변경이 바뀌었습니다. 초안은 유지됩니다.');
  }
 }
 let result;
 for(let attempt=0;attempt<3;attempt++){
  await view.update();
  if(!guard()||current.review?.token!==review.token||current.review?.status!=='ready')throw Error('저장 검토가 바뀌었습니다. 초안은 유지됩니다.');
  try{result=await view.call('confirmGroup',{token:review.token,ids});break;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}
 }
 if(!result?.sourceConfirmed){showReview();throw Error('최종 소스에 저장하지 못했습니다. 초안은 유지됩니다.');}
 reviewSelections.delete(scope);closeWindow('review');
 await declarationEditors.afterAuthorConfirm?.(ids,scope);
 const properties=windows.get('schema');
 if(properties&&!properties.el.hidden&&properties.meta.id===current.draft?.id){await view.call('schema',{id:current.draft.id});showSchema();}
 toast('저장했습니다.');return true;
}
async function reviewSelected(id){
 const scope=current.projectId;
 if(conflictInputs.has(scope+'|'+id))throw Error('미적용 합치기 입력을 먼저 처리하세요.');
 let target=targetChoices.get(scope)||current.runTarget;
 if(current.targets?.length&&!current.targets.includes(target)){
  if(current.targets.length!==1){showTargets();return false;}
  target=current.targets[0];targetChoices.set(scope,target);
 }
 const targetCurrent=()=> (targetChoices.get(scope)||current.runTarget)===target&&
  (!current.targets?.length||current.targets.includes(target));
 const ids=current.draft?.id===id?current.draft.creationReviewIds||[]:[];
 if(!ids.length){const basis=current.draft;if(basis?.id!==id)throw Error('검토할 요소를 다시 선택해 주세요. 입력은 유지됩니다.');const proof=JSON.stringify([basis.id,basis.revision,basis.text]);
  for(let attempt=0;attempt<3;attempt++){await assertBrowserDataApplied([id]);await view.update();if(current.projectId!==scope||JSON.stringify([current.draft?.id,current.draft?.revision,current.draft?.text])!==proof||conflictInputs.has(scope+'|'+id)||!targetCurrent())throw Error('검토할 내용이 바뀌었습니다. 입력은 유지됩니다. 다시 검토해 주세요.');try{await view.call('reviewDraft',{id,target});showReview();return;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}
 }
 const atomic=current.draft?.reviewGroupKind==='atomic',folder=current.draft?.reviewGroupKind==='folder',hierarchy=folder||current.draft?.reviewGroupKind==='hierarchy',pending=()=>hierarchy?blueprintPending(folder?current.folderMove?.movingIds||ids:ids):blueprintPending(ids,false)||copyAwareReviewPending(ids,scope);
 modal(atomic?'관련 변경 검토':folder?'분류 위치 변경 검토':hierarchy?'부모 이동 변경 검토':'새 선언과 등록 변경 검토',`<p>${atomic?'속성 정의·값·구현 등 아래 변경을 함께 검토합니다. 최종 반영은 다음 화면에서 확정합니다.':folder?'분류 위치와 관련 카테고리를 함께 검토합니다. 상속과 네임스페이스는 유지하며 별도 Confirm으로 최종 반영합니다.':hierarchy?'함께 이동하는 개념을 모두 검토한 뒤 별도 Confirm으로 최종 반영합니다.':'프로젝트 등록부에는 아래 새 선언들이 함께 등록됩니다. 모두 검토한 뒤 별도 Confirm으로 최종 반영합니다.'}</p>${ids.map(id=>`<p data-creation-review-id="${esc(id)}">${esc(id)}</p>`).join('')}${hierarchy||atomic?'':'<p>등록부의 다른 변경도 다음 화면에서 확인해 주십시오.</p>'}<button class="primary" id="review-creation" data-operation>${atomic?'이 변경들을 Review':folder?'이 분류 변경들을 Review':hierarchy?'이 이동 변경들을 Review':'이 생성 변경들을 Review'}</button>`,(r,close)=>{$('#review-creation',r).onclick=()=>work(async()=>{if(current.projectId!==scope||current.draft?.id!==id||JSON.stringify(current.draft.creationReviewIds)!==JSON.stringify(ids))throw Error('생성 변경이 바뀌었습니다. 다시 검토해 주십시오.');if(dirty||pending())throw Error('미적용 입력을 먼저 적용하세요. 입력은 유지됩니다.');for(let attempt=0;attempt<3;attempt++){await view.update();if(current.projectId!==scope||current.draft?.id!==id||JSON.stringify(current.draft.creationReviewIds)!==JSON.stringify(ids)||dirty||pending())throw Error('검토할 생성 변경이나 입력이 바뀌었습니다. 다시 검토해 주십시오.');try{await assertBrowserDataApplied(ids);await view.update();if(current.projectId!==scope||current.draft?.id!==id||JSON.stringify(current.draft.creationReviewIds)!==JSON.stringify(ids)||!targetCurrent())throw Error('검토 대상이 바뀌었습니다. 다시 검토해 주세요.');await view.call('reviewGroup',{ids,target});break;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}close();showReview();},'변경 검토가 준비되었습니다. 최종 소스는 유지됩니다.');});
 controls();toast(atomic?'관련 변경을 함께 검토하세요. 아직 최종 반영 전입니다.':folder?'분류 위치 변경을 함께 검토하세요. 아직 최종 반영 전입니다.':hierarchy?'부모 이동 변경을 함께 선택해 검토하세요. 아직 최종 반영 전입니다.':'새 선언과 등록 변경을 함께 선택해 Review하세요. 아직 검토·최종 반영 전입니다.');return false;
}
function reviewGroup(){return work(async()=>{if(dirty||[...schemaInputs.keys(),...blueprintInputs.keys()].some(key=>key.startsWith(current.projectId+'|'))||[...viewInputs.keys()].some(key=>key.startsWith(current.projectId+'|')))throw Error('미적용 입력을 먼저 적용하세요.');const ids=[...(reviewSelections.get(current.projectId)||[])];if(ids.some(id=>conflictInputs.has(current.projectId+'|'+id)))throw Error('미적용 합치기 입력을 먼저 처리하세요.');if(!ids.length)throw Error('검토할 실제 선언·등록 변경을 선택하세요.');await assertBrowserDataApplied(ids);await view.update();await view.call('reviewGroup',{ids,target:targetChoices.get(current.projectId)||current.runTarget});showReview();},'선택한 변경 검토 · 아직 최종 반영 없음');}
async function readBrowserElements(ids,alive){
 let result,failure;await whenIdle();await work(async()=>{try{for(let attempt=0;attempt<3;attempt++){await view.update();if(!alive())throw Error('element-create-target-changed');try{result=await view.call('browserElements',{ids});break;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}if(!alive()||result.projectId!==current.projectId)throw Error('element-create-target-changed');}catch(error){failure=error;}},'',{flushWorkspace:false});if(failure)throw failure;if(!result)throw Error('element-values-unavailable');return result;
}
async function editBrowserCell(input,alive){
 let result,failure;await whenIdle();await work(async()=>{try{for(let attempt=0;attempt<3;attempt++){await view.update();if(!alive())throw Error('element-cell-target-changed');try{result=await view.call('editBrowserElement',input);break;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}}catch(error){failure=error;}if(result?.accepted&&alive()){for(const w of windows.values())if(w.browserScope===current.projectId)w.browserCommitStamp=null;try{await readBrowserRelations();}catch{toast('값은 적용됐지만 목록 갱신을 확인하지 못했어요. 검색을 눌러 다시 확인해 주세요. [browser-cell-refresh]');}}},'',{flushWorkspace:false});if(failure)throw failure;if(!result)throw Error('element-value-unavailable');return result;
}
async function renameBrowserElement(input,alive){
 const owner=current.projectId,previous=current.draft?.id;let result,failure,renamed=false;await whenIdle();while(busy)await whenIdle();await work(async()=>{const live=()=>alive()&&current.projectId===owner,guard=()=>{if(!live()||dirty)throw Error('element-rename-stale');};const rpc=async(endpoint,payload)=>{for(let attempt=0;attempt<3;attempt++){await view.update();guard();try{return await view.call(endpoint,payload);}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}};try{guard();const row=browserProjection.rows().find(row=>row.id===input.id&&row.kind==='object'&&row.owned!==false);if(!row||row.revision!==input.revision||row.textHash!==input.hash)throw Error('element-rename-stale');await rpc('select',{id:input.id});await rpc('editDeclaration',{id:input.id,revision:input.revision,hash:input.hash,edit:{action:'properties',values:{displayName:input.name}}});renamed=true;const read=await rpc('browserElements',{ids:[input.id]});result={proof:read.rows.find(row=>row.id===input.id)};await rpc('relationsMap',{});}catch(error){failure=error;}finally{if(current.projectId===owner&&previous){try{await rpc('select',{id:previous});if(windows.get('schema')?.meta.id===previous)await rpc('schema',{id:previous});}catch(error){if(!renamed)failure??=error;}}}},'',{flushWorkspace:false});if(failure&&!renamed)throw failure;if(!result?.proof)throw Error('element-rename-unavailable');return result;
}
async function moveBrowserElements(moves,alive){
 const owner=current.projectId,previous=current.draft?.id,ids=moves.map(row=>row.id);let failure,moved=false;await whenIdle();while(busy)await whenIdle();
 await work(async()=>{const guard=()=>{if(!alive()||current.projectId!==owner||dirty)throw Error('element-move-stale');if(blueprintPending(ids))throw Error('이 개념의 입력을 먼저 저장하거나 취소해 주세요. 입력은 유지됩니다.');};const rpc=async(endpoint,payload)=>{for(let attempt=0;attempt<3;attempt++){await view.update();guard();try{return await view.call(endpoint,payload);}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}};
  try{guard();const rows=browserProjection.rows();if(ids.length<2||ids.length>32||new Set(ids).size!==ids.length||moves.some(move=>!rows.some(row=>row.id===move.id&&row.kind==='object'&&row.owned!==false&&row.revision===move.revision&&row.textHash===move.hash)||move.parent!==null&&!rows.some(row=>row.id===move.parent&&row.kind==='object'&&row.owned!==false)))throw Error('element-move-stale');await assertBrowserDataApplied(ids);await rpc('moveBrowserObjects',{moves});moved=true;await rpc('relationsMap',{});
  }catch(error){failure=error;}finally{if(current.projectId===owner&&previous&&windows.get('schema')?.meta.id===previous){try{await rpc('schema',{id:previous});}catch(error){if(!moved)failure??=error;}}}
 },'',{flushWorkspace:false});if(failure&&!moved)throw failure;if(moved)actualWorkspace.schedule();return {moved,refreshFailed:Boolean(failure)};
}
async function moveBrowserElement(input,alive){
 const owner=current.projectId,previous=current.draft?.id;let failure,moved=false;await whenIdle();while(busy)await whenIdle();
 await work(async()=>{const guard=()=>{if(!alive()||current.projectId!==owner||dirty)throw Error('element-move-stale');if(blueprintPending([input.id]))throw Error('이 개념의 입력을 먼저 저장하거나 취소해 주세요. 입력은 유지됩니다.');};
  const rpc=async(endpoint,payload)=>{for(let attempt=0;attempt<3;attempt++){await view.update();guard();try{return await view.call(endpoint,payload);}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}};
  try{guard();const rows=browserProjection.rows(),source=rows.find(row=>row.id===input.id&&row.kind==='object'&&row.owned!==false),target=rows.find(row=>row.id===input.parent&&row.kind==='object'&&row.owned!==false);if(!source||source.revision!==input.revision||source.textHash!==input.hash||input.parent!==null&&!target)throw Error('element-move-stale');const seen=new Set([input.id]);let at=target;while(at){if(seen.has(at.id))throw Error('자신이나 하위 개념으로 이동할 수 없어요.');seen.add(at.id);at=rows.find(row=>row.id===at.parent);}if(source.parent===input.parent)return;
   await rpc('select',{id:input.id});await rpc('editObjectStructure',{id:input.id,revision:input.revision,hash:input.hash,edit:{parent:input.parent}});moved=true;await rpc('relationsMap',{});
  }catch(error){failure=error;}finally{if(current.projectId===owner&&previous){try{await rpc('select',{id:previous});if(windows.get('schema')?.meta.id===previous)await rpc('schema',{id:previous});}catch(error){if(!moved)failure??=error;}}}
 },'',{flushWorkspace:false});if(failure&&!moved)throw failure;if(moved)actualWorkspace.schedule();return {moved,refreshFailed:Boolean(failure)};
}
async function openElementDetail(id,path=[],alive=()=>true){
 const owner=current.projectId;await whenIdle();while(busy)await whenIdle();if(!alive()||current.projectId!==owner)return;const w=await openElementInstance(id,{forceWindow:true});if(!w||!alive()||current.projectId!==owner||w.elementSchema?.id!==id)return;
 if(!Array.isArray(path)||path.length>64||path.some(part=>typeof part!=='string'&&!Number.isInteger(part)))throw Error('속성 위치가 바뀌었습니다. 입력은 유지됩니다.');
 if(path.length){const root=[path[0]],token=JSON.stringify(root);if(!w.elementSchema.rows.some(row=>JSON.stringify(row.path)===token))throw Error('속성을 다시 확인해 주세요. 입력은 유지됩니다.');
  const tokens=path.map((_,index)=>JSON.stringify(path.slice(0,index+1)));w.meta.propertyExpanded=[...new Set([...(w.meta.propertyExpanded||[]),...tokens])];for(const key of ['propertyCollapsedInfo','propertyCollapsedValues'])w.meta[key]=(w.meta[key]||[]).filter(value=>!tokens.includes(value));
  const row=current.editorViews.find(row=>'editor-'+row.view===w.key&&row.id===id&&row.mode==='properties');if(!row)return;w.elementStamp=null;elementInstances.show(row);const target=[...w.el.querySelectorAll('[data-property-path]')].find(el=>el.dataset.propertyPath===JSON.stringify(path))||[...w.el.querySelectorAll('[data-property-path]')].find(el=>el.dataset.propertyPath===token);target?.scrollIntoView({block:'nearest',inline:'nearest'});
 }actualWorkspace.schedule();return w;
}
async function createBrowserVariation(input,alive){
 const owner=current.projectId,previous=current.draft?.id;let result,failure,created=false;
 await whenIdle();await work(async()=>{try{
  const live=()=>alive()&&current.projectId===owner,guard=()=>{if(!live())throw Error('element-create-target-changed');if(dirty)throw Error('element-parent-input-pending');};guard();
  const parent=browserProjection.rows().find(row=>row.id===input.parent&&row.kind==='object'&&row.owned!==false&&row.valid!==false);if(!parent||!input.id.startsWith(current.namespace+'::'))throw Error('element-create-owner');
  if([...schemaInputs.keys()].some(key=>key.startsWith(owner+'|'+input.parent+'|'))||[...viewInputs].some(([key,value])=>key.startsWith(owner+'|')&&key.endsWith('|'+input.parent)&&value.dirty))throw Error('element-parent-input-pending');
  const read=async(endpoint,payload)=>{for(let attempt=0;attempt<3;attempt++){await view.update();guard();try{return await view.call(endpoint,payload);}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}};
  await read('select',{id:input.parent});guard();await read('createVariation',input);created=true;result={created:true,id:input.id};
  if(current.draft?.id!==input.id)throw Error('element-create-target-changed');await read('relationsMap',{});
  if(previous){await read('select',{id:previous});if(current.schema?.id===previous||windows.get('schema')?.meta.id===previous)await read('schema',{id:previous});}
 }catch(error){if(created)result={created:true,id:input.id,refreshFailed:true};else failure=error;}},'',{flushWorkspace:false});
 if(failure)throw failure;if(!result)throw Error('element-create-unavailable');return result;
}
function variationDialog(unit){return work(async()=>{if(dirty||[...schemaInputs.keys()].some(key=>key.startsWith(current.projectId+'|'+unit.id+'|')))throw Error('부모의 미적용 입력을 먼저 적용하거나 취소하세요.');if(unit.kind!=='object'||unit.id.split('::')[0]!==current.namespace)throw Error('현재 소유 객체를 부모로 선택하세요.');await view.call('select',{id:unit.id});await view.call('schema',{id:unit.id});declarationDialog('object',structuredClone(view.state.schema));},'바리에이션 부모 확인');}
const contextPropertyIntents=new Set();
async function openContextProperty(id,owner,generation,activation){
 const key=JSON.stringify([owner,generation,activation,id]),alive=()=>current.projectId===owner&&view.generation===generation&&view.scope?.projectActivation===activation;
 if(contextPropertyIntents.has(key))return;contextPropertyIntents.add(key);
 try{while(busy){await whenIdle();if(!alive())return;}if(!alive())return toast('프로젝트가 바뀌었습니다. 현재 요소에서 다시 열어 주세요.');return await openElementInstance(id,{forceWindow:true});}finally{contextPropertyIntents.delete(key);}
}
function objectActions(e,unit){const menuOwner=current.projectId,menuGeneration=view.generation,menuActivation=view.scope?.projectActivation;const functions=unit.kind==='object'?['바리에이션 생성','미리보기','전투 테스트','컨셉 아트 생성','밸런스 검토']:unit.kind==='function'?['기능 Blueprint','계약 검토']:unit.kind==='module'?['모듈 검토']:[];const items=[...functions.map(name=>name==='기능 Blueprint'?[name,()=>blueprintUI.open(unit.id)]:name==='바리에이션 생성'?[name,()=>variationDialog(unit)]:['계약 검토','모듈 검토'].includes(name)?[name,()=>openDeclaration(unit.id)]:['예시 · '+name+' · 미지원',()=>unsupported(name,'메뉴 확장 예시이며 실행 기능은 등록되지 않았습니다.')]),...(['object','schema'].includes(unit.kind)&&unit.owned!==false?[['새 창으로 열기',()=>openContextProperty(unit.id,menuOwner,menuGeneration,menuActivation)]]:[]),['상세 편집',()=>['object','schema'].includes(unit.kind)?act('select',{id:unit.id}):openDeclaration(unit.id)],['스키마 열기',()=>work(async()=>{const alive=()=>current.projectId===menuOwner&&view.generation===menuGeneration&&view.scope?.projectActivation===menuActivation;if(dirty&&draft?.id!==unit.id)throw Error('소스 입력을 먼저 적용하거나 취소해 주세요. 입력은 유지됩니다.');const options={alreadyUpdated:current.draft?.id!==unit.id&&!visiblePropertyPreparationPossible()};await readCurrentView('select',{id:unit.id},alive,options);await readCurrentView('schema',{id:unit.id},()=>alive()&&current.draft?.id===unit.id,options);showSchema();const shown=windows.get('schema');if(shown)focusWindow(shown);},'실제 객체 스키마')],['EY로 담기',()=>work(async()=>{await view.call('yogi',{action:'exactly',id:unit.id});showYogi();},'의미 객체 담김')],['표시 이름·부모·설명 편집 · F2',()=>openDeclaration(unit.id)],['삭제',()=>requestBrowserRemoval([unit.id],()=>current.projectId===menuOwner)]];if(unit.kind==='object')contextActionsUI.open(e,unit,items);else contextMenu(e.clientX,e.clientY,items);}
let partialPropertyFlight=null;
// A successful inventory validates the identity of each owned object against
// its declaration file. More than 128 distinct confirmed objects therefore
// already exceed the complete ownership-path proof accepted by preparation.
// Do not compete with user commands for an optional model that cannot publish.
// Unknown inventory, explicit view opening, and restore use their ordinary checks.
function visiblePropertyPreparationPossible(){
 const inventory=current?.inventory;if(inventory?.status!=='available')return true;
 let owned=0;for(const row of inventory.declarations||[])if(row.owned===true&&row.kind==='object'&&++owned>128)return false;
 return true;
}
function prepareVisiblePropertyModels(w,items){
 if(!current?.projectId||!view.active||actualWorkspace.loading||w.el.hidden||w.folded||w.meta.group!=='concept'||browserProjection.loading||!visiblePropertyPreparationPossible())return;
 const projection=browserProjection.snapshot(),total=projection.rows.filter(row=>row.owned&&row.kind==='object').length;if(total<=32&&!(current.preparedPropertyModels||[]).length)return;
 const ids=items.filter(row=>row.owned===true&&row.kind==='object'&&row.valid!==false).slice(0,12).map(row=>row.id).filter(id=>!(current.preparedPropertyModels||[]).some(row=>row.id===id));
 if(!ids.length)return;
 const token=JSON.stringify([current.projectId,view.generation,projection.version,ids]);if(w.partialPropertyToken===token||partialPropertyFlight)return;
 const requested={token,scope:current.projectId,generation:view.generation,activation:view.scope?.projectActivation};w.partialPropertyToken=token;partialPropertyFlight=requested;
 const live=()=>partialPropertyFlight===requested&&current.projectId===requested.scope&&view.generation===requested.generation&&view.scope?.projectActivation===requested.activation&&windows.get(w.key)===w&&w.partialPropertyToken===token&&!w.el.hidden&&visiblePropertyPreparationPossible();
 const load=async()=>{if(!live()){if(partialPropertyFlight===requested)partialPropertyFlight=null;return;}if(busy||actualWorkspace.loading){setTimeout(load,50);return;}
  try{for(let attempt=0;attempt<3&&live();attempt++){while(busy&&live())await whenIdle();if(!live())break;try{await readCurrentView('preparePropertyModels',{ids},live);break;}catch(error){if(error.message!=='busy'||attempt===2)throw error;}}}catch{/* Foreground or unsupported model retains ordinary opening. */}finally{if(partialPropertyFlight===requested){partialPropertyFlight=null;if(current.projectId===requested.scope&&windows.get(w.key)===w)queueMicrotask(()=>renderObjects(w.key));}}
 };setTimeout(load,0);
}
function renderObjects(key){if(!key){for(const w of windows.values())if(w.key==='browser'||w.key.startsWith('browser:')||w.key.startsWith('browser-tree:'))renderObjects(w.key);return;}const w=windows.get(key);if(w?.meta.group==='resource'){if(w.resourceGeneration!==view.generation||!w.resourceLifetime)resourceBrowser.mount(w);else resourceBrowser.render(w);return;}const root=w&&$('[data-browser-control=objects]',w.body);if(!root||!w||!current)return;
const scope=current.projectId,generation=view.generation,group=w.meta.group;let search=w.meta.catalogue?null:w.browserSearch;
if(w.browserScope===scope&&deferPointerPresentation(w.body,()=>{if(current.projectId===scope&&view.generation===generation&&windows.get(w.key)===w)renderObjects(w.key);}))return;
// A retained browser's query text is presentation state, but its previous
// search result belongs to the old mounted activation. Allow the existing
// filter restoration to publish the new owned working-copy result.
if(search&&(search.scope!==scope||search.generation!==generation||search.activation!==view.scope?.projectActivation)){
 w.browserSearch=null;search=null;
 if(w.key==='browser'&&w.browserScope===scope){w.browserFilterRestored=false;w.browserFilterError=false;restoreBrowserFilter(w);}
}
// The transport can deliver units before work() finishes. Do not make an
// earlier result current while the last submitted query is unresolved.
if(search?.verifiedUnits&&(search.verifiedScope!==scope||search.verifiedGeneration!==generation||search.verifiedActivation!==view.scope?.projectActivation||search.verifiedVersion!==browserProjection.snapshot().relationVersion||search.verifiedDraft!==JSON.stringify(current.draftVersion))){search.verifiedUnits=null;search.confirmed=false;search.failed=true;}
// Tree data belongs to the accepted project snapshot, not to the independent
// working-copy search result. A pending or invalid query must never block a
// fresh tree on reentry, particularly while dirty property inputs survive.
inventoryUI.tree(w);
if(browserProjection.invalid()){
 if(!root.querySelector('[data-browser-source-invalid]'))root.innerHTML='<div class="empty" data-browser-source-invalid>원본이 변경되었습니다. 검색을 다시 적용하세요.</div>';
 updateBrowserCommitActions(w,null);return;
}
if(search&&!search.confirmed){
 if(search.failed){root.innerHTML='<div class="empty">그룹과 검색을 다시 적용하세요. 입력은 유지됩니다.</div>';updateBrowserCommitActions(w,null);}
 return;
}
const selected=reviewSelections.get(scope)||new Set(),items=inventoryUI.items(w)||[...current.units],mode=w.meta.density<=0?'Compact':w.meta.density>=100?'Data':'Preview';if(w.meta.sort?.startsWith('name'))items.sort((a,b)=>a.id.localeCompare(b.id)*(w.meta.sort==='name-desc'?-1:1));$('[data-browser-control=density-label]',w.body).textContent=mode;$('[data-total]',w.body).textContent=items.length+' 객체 · '+mode;if(w.key==='browser'&&!w.meta.catalogue&&!w.browserFilterRestored){root.innerHTML='<div class="empty">'+(dirty?'미적용 소스 입력을 먼저 적용하세요. 그룹·검색 입력은 유지됩니다.':w.browserFilterError?'그룹과 검색을 다시 적용하세요. 입력은 유지됩니다.':'그룹과 검색을 복원하는 중입니다.')+'</div>';return;}refreshBrowserCommitStatus(w,items);const iconSize=24+Math.max(0,Math.min(98,w.meta.density-1))*24/98;root.style.setProperty('--browser-icon-size',iconSize+'px');root.style.setProperty('--browser-tile-size',(iconSize+56)+'px');if(!items.length&&mode!=='Data'){root.innerHTML='<div class="empty">'+(w.meta.catalogue&&current.inventory?.status!=='available'?'실제 registry 목록을 먼저 불러오세요.':'검색 결과가 없습니다.')+'</div>';return;}
prepareVisiblePropertyModels(w,items);
const focusedObject=document.activeElement,focusId=mode!=='Data'&&root.contains(focusedObject)&&focusedObject.matches('[data-object]')?focusedObject.dataset.object:null;
// Read-only status updates must not replace a live browser row under a
// pointer press or native drag. Rebuild when the actual projection changes.
// A changed draft revision alone is not a changed visible card. The live
// handlers resolve ownership/revision/hash from the current projection when
// invoked. Retain the DOM only if identity, order, kind, rights, icon, name
// and expansion affordance remain exactly the same.
const listStamp=mode==='Data'?null:JSON.stringify([scope,generation,view.scope?.projectActivation,group,mode,w.meta.density,
 items.map(row=>[row.id,row.kind,row.owned===false,browserIconMarkup(row,esc),browserObjectName(row.id),browserProjection.browserChildren(row.id).length])]);
if(listStamp!==null&&w.browserListStamp===listStamp&&w.browserListSearch===search&&
   w.browserListNode===root.firstElementChild&&root.firstElementChild){
 for(const el of $$('[data-object]',root))el.classList.toggle('selected',current.draft?.id===el.dataset.object);
 const relationVersion=browserProjection.snapshot().relationVersion;if(w.browserListRelationVersion!==relationVersion){w.browserListRelationVersion=relationVersion;browserReferences.refresh();}
 if(view.performanceEnabled){w.performanceRenderedQuery=w.meta.query;w.performanceRenderedGeneration=generation;}
 controls();return;
}
if(mode==='Data')browserData.render(w,root,items);else root.innerHTML=`<div class="${mode==='Compact'?'compact-list':'object-grid'}">${items.map(u=>`<div class="${mode==='Compact'?'object-row':'object-card concept-tile concept-file'}" data-object="${esc(u.id)}" data-id="${esc(u.id)}" tabindex="0"><span class="obj-icon">${browserIconMarkup(u,esc)}</span><${mode==='Compact'?'strong':'div class="name"'}>${esc(browserObjectName(u.id))}</${mode==='Compact'?'strong':'div'}><small>${esc(u.kind)}</small>${mode==='Compact'?'':'<div class="object-ref"></div>'}</div>`).join('')}</div>`;
w.browserListStamp=listStamp;w.browserListSearch=search;w.browserListNode=root.firstElementChild;w.browserListRelationVersion=browserProjection.snapshot().relationVersion;if(view.performanceEnabled){w.performanceRenderedQuery=w.meta.query;w.performanceRenderedGeneration=generation;}
const itemById=new Map(items.map(row=>[row.id,row]));
for(const el of $$('[data-object]',root)){
 const u=itemById.get(el.dataset.object);
 const open=async()=>{
  if(!activeResults()||w.browserOpenIntent?.id===u.id)return;
  const intent={id:u.id};w.browserOpenIntent=intent;
  try{
   while(busy){await whenIdle();if(!activeResults()||w.browserOpenIntent!==intent)return;}
   if(!activeResults()||w.browserOpenIntent!==intent||!root.querySelector('[data-object="'+CSS.escape(u.id)+'"]'))return;
   const latest=browserProjection.rows().find(row=>row.id===u.id)||current.units.find(row=>row.id===u.id);
   if(latest)await openBrowserDefinition(latest);
  }finally{if(w.browserOpenIntent===intent)w.browserOpenIntent=null;}
 };
 el.classList.toggle('selected',current.draft?.id===u.id);
 const handle=mode==='Data'?el.firstElementChild:el;if(!handle.dataset.referenceDrag)referenceGestures.source(handle,u.id);
 const activeResults=()=>current.projectId===scope&&view.generation===generation&&windows.get(w.key)===w&&
  root.isConnected&&!w.el.hidden&&w.browserScope===scope&&w.meta.group===group&&(w.meta.catalogue?null:w.browserSearch)===search;
 el.onkeydown=async e=>{
  if(e.defaultPrevented||e.isComposing||e.keyCode===229||e.target.closest('input,button,textarea,select')||!activeResults())return;
  if(e.key==='Enter'){
   e.preventDefault();if(e.repeat)return;
   // A confirmed row can be visible while the workspace flushes. After a
   // repaint, use its exact qualified ID only if the same row still has focus.
   while(busy)await whenIdle();
   const focused=document.activeElement;
   if(activeResults()&&root.contains(focused)&&focused.dataset.object===u.id)open();
  }else if(u.owned!==false&&e.key==='F2'){e.preventDefault();openDeclaration(u.id);}
  else if(u.owned!==false&&e.key==='Delete'){e.preventDefault();requestBrowserRemoval([u.id],activeResults);}
 };
 if(u.owned===false){
  el.dataset.readonly='true';
  el.onclick=el.ondblclick=e=>{if(!e.target.closest('button,input')&&activeResults())open();};
  el.oncontextmenu=e=>{e.preventDefault();if(activeResults())open();};
 }else{
  el.onclick=e=>{if(!e.target.closest('input,button')&&activeResults())open();};
  el.ondblclick=e=>{if(!e.target.closest('input,button,textarea,select')&&activeResults())open();};
  el.oncontextmenu=e=>{if(e.target.closest('input,button,textarea,select'))return;e.preventDefault();const latest=browserProjection.rows().find(row=>row.id===u.id)||current.units.find(row=>row.id===u.id);if(activeResults()&&latest&&latest.kind===u.kind&&latest.owned!==false)objectActions(e,latest);};
 }
}

decorateBrowserRows(w,root,items);controls();
// A completed read may repaint these cards between focus and Enter. Restore
// only the same visible card; never steal focus from an input or another view.
if(focusId&&document.activeElement===document.body&&current.projectId===scope&&w.browserScope===scope&&windows.get(w.key)===w&&root.isConnected)root.querySelector('[data-object=\"'+CSS.escape(focusId)+'\"]')?.focus({preventScroll:true});
}
function renderProjectWindowSetting(w){
 const panel=$('[data-project-window-setting]',w.body),source=$('#source',w.body);
 const id=draft?.kind==='view'&&draft.id===current.draft?.id?draft.id:null;
 panel.hidden=!id;
 if(panel.settingId===id)return;
 panel.settingId=id;
 panel.replaceChildren();
 if(!id)return;
 let dismissSetting;
 function addSetting(main){
  const field=document.createElement('div');
  const open=button(main?'프로젝트 시작 화면 설정':'메뉴 표시 설정',()=>work(async()=>{
   dismissSetting?.();
   const scope=projectWindowScope(open);
   const alive=()=>scope.alive()&&windows.get('source')===w&&!w.el.hidden&&
    draft?.id===id&&current.draft?.id===id;
   if(!alive())return false;
   const basis={id,text:source.value,revision:draft.revision,...(main?{placement:'main'}:{})};
   const result=await observeProjectWindow('readProjectWindowSetting',basis,alive);
   if(!result||!alive()||source.value!==basis.text||draft.revision!==basis.revision)return false;
   const choices=new Map([['',main?'기본 화면':'표시 안 함'],['element-view-card','읽기 전용 카드'],['element-view-table','읽기 전용 표']]);
   if(!main&&result.choices){
    choices.set('element-view-recipe','읽기 전용 레시피');
    for(const value of choices.keys())if(!result.choices.includes(value))choices.delete(value);
   }
   if(!choices.has(result.renderer))throw Error('이 View는 프로젝트 창 메뉴 표시를 지원하지 않아요.');
   const label=document.createElement('label'),select=document.createElement('select');
   label.textContent=main?'프로젝트 시작 화면 ':'≡ 메뉴에 표시 ';
   for(const [mode,name] of choices)select.add(new Option(name,mode));
   select.value=result.renderer;
   label.append(select);
   const notice=document.createElement('p');
   if(result.conflict){
    notice.textContent=result.conflict+'의 시작 화면 지정을 먼저 해제하고 확정하세요.';
    for(const option of select.options)if(option.value)option.disabled=true;
   }
   const dismiss=()=>{label.remove();applySetting.remove();notice.remove();open.hidden=false;dismissSetting=null;};
   const applySetting=button('초안에 적용',()=>{
    const renderer=select.value;
    return work(async()=>{
     if(!alive()||!select.isConnected)return false;
     if(source.value!==basis.text||draft.revision!==basis.revision){
      dismiss();
      throw Error('소스 입력이 바뀌었어요. 메뉴 표시 설정을 다시 열어 주세요.');
     }
     await view.call('setProjectWindowSetting',{...basis,renderer});
     if(!alive())return false;
     if(dirty&&source.value!==basis.text)return false;
     dirty=false;draft=current.draft;source.value=draft.text;
     dismiss();
     editor();open.focus();
    },'View 설정을 초안에 적용했어요. Review와 Confirm 뒤 반영됩니다.');
   });
   applySetting.dataset.operation='project-window-setting';
   dismissSetting=dismiss;
   open.hidden=true;
   field.append(label,applySetting);
   if(result.conflict)field.append(notice);
   select.focus();
  },null,{failureMessage:'이 View의 설정을 읽을 수 없어요. 등록과 기존 창 형식을 확인해 주세요.'}));
  open.dataset.operation='project-window-setting';
  field.append(open);panel.append(field);
 }
 addSetting(false);
 addSetting(true);
}
function editor(){if(!actualWorkspace.shouldRender('source'))return;let w=windows.get('source');if(!w){w=openWindow('source','고급 소스 작업 사본',520,450,{x:740,y:115});w.el.hidden=true;workspaceRuntime.unregisterWorkspaceNode(w.key);saveLayouts();}if(!$('#source')){w.body.innerHTML='<div class="window-content"><h2 id="selection"></h2><p id="source-notice" class="small"></p><div class="actions" data-project-window-setting hidden></div><textarea id="source" class="consumer-source" aria-label="Source draft"></textarea><div class="actions"><button data-operation id="schema">스키마</button><button data-operation id="apply">Apply to shared draft</button><button data-operation id="source-conflict">충돌 비교</button><button data-operation id="save">Save</button><button data-operation id="review">Review</button></div><div class="editor-note">Save는 작업 사본 저장입니다. 최종 소스 반영은 별도 Review / Confirm이 필요합니다.</div></div>';if(dirty){const pending=retained.get(current.projectId);if(pending?.dirty)$('#source').value=pending.text;}$('#source').oninput=()=>{dirty=true;actualWorkspace.schedule();};$('#schema').onclick=()=>work(async()=>{await apply();await view.call('schema',{id:draft.id});showSchema();},'Schema loaded for selected object');$('#apply').onclick=()=>work(apply,'Shared draft updated');$('#source-conflict').onclick=()=>conflictsUI.open(current.draft?.id);$('#save').onclick=()=>work(async()=>{if(draft&&['object','schema'].includes(draft.kind)&&(dirty||rawOwnerSaves.has(draft.id))){const owner=draft.id,scope=current.projectId;await rawOwnerSaves.save(owner,{rawSurface:'primary'},()=>current.projectId===scope&&draft?.id===owner);if(rawOwnerSaves.pending(owner))throw Error('저장 후 새 소스 입력이 남아 있어요. 입력은 유지됩니다.');}else{await apply();await view.call('saveDraft',{});}},'Draft saved; final sources unchanged');$('#review').onclick=()=>work(async()=>{await apply();return reviewSelected(draft.id);},'변경 검토가 준비되었습니다. 최종 소스는 유지됩니다.');}if(current.draft&&(!draft||!dirty)){draft=current.draft;$('#source').value=draft.text;$('#selection').textContent=draft.id;w.meta.id=draft.id;}if(draft){w.meta.id=draft.id;$('#selection').textContent=draft.id;}$('#source-notice').textContent=dirty&&draft?.id!==current.draft?.id?'다른 뷰에서 선택이 바뀌었습니다. 입력을 유지했습니다. 이 객체를 브라우저에서 다시 선택한 뒤 적용하세요.':'';renderProjectWindowSetting(w);controls();}
function keepInput(){if(current?.projectId&&$('#source'))retained.set(current.projectId,{draft,dirty,text:$('#source').value});}
function showStartupReady(){if(!$('.welcome[data-startup-ready]'))v508.start();v508.startupStateChanged();}
function v508PackContents(){const t=document.createElement('template');t.innerHTML=inventoryUI.home();return t.content.querySelector('#home-packs')?.innerHTML||t.innerHTML;}
function drawHome(){retireProjectWindow();retireDraftYogi();workspaceFinder.close();yogiSelectionCleanup?.();for(const w of windows.values())if(w.overlay)w.el.remove();$$('.participant-expanded-card').forEach(c=>c.remove());if(!v508.retainProjectSurface()){v508.dismissModal();$('#overlays').replaceChildren();}windows.clear();workspaceRuntime.state.workspaceNodes.clear();workspaceRuntime.state.selectedWorkspaceNodeKeys.clear();closeParticipantHover();syncParticipants();page='home';$('#app').innerHTML=`<header class="topbar">${brand()}<div class="right"></div></header><div class="home-grid">${participantSidebarMarkup()}<main class="home-main"><div class="home-heading"><div class="home-tabs" role="tablist" aria-label="작업실 보기"><button type="button" id="home-tab-projects" role="tab" aria-controls="home-projects" aria-selected="true">프로젝트</button><button type="button" id="home-tab-packs" role="tab" aria-controls="home-packs" aria-selected="false" tabindex="-1">팩</button></div><div class="row spread home-section-title"><h1 id="home-title">프로젝트</h1><div class="home-project-controls"><input id="home-project-search" type="search" aria-label="프로젝트 검색" placeholder="프로젝트 검색" autocomplete="off"><div class="home-project-actions">${current.developmentLocalChat?'<button type="button" class="secondary" id="home-local-chat">로컬 초대 참가</button>':''}${current.lanChat?'<button type="button" class="secondary" id="home-lan-chat">LAN 초대 참가</button>':''}${current.relayChat==='guest'?'<button type="button" class="secondary" id="home-relay-chat">인터넷 초대 참가 (시험)</button>':''}<button type="button" class="secondary" id="open-project" title="기존 프로젝트 열기">열기</button></div></div></div></div><div class="project-grid home-tab-panel" id="home-projects" role="tabpanel" aria-labelledby="home-tab-projects"></div><section class="home-tab-panel" id="home-packs" role="tabpanel" aria-labelledby="home-tab-packs" hidden>${v508PackContents()}</section></main></div>`;bindParticipantSidebar();$('#open-project').onclick=openProjectPicker;if($('#home-local-chat'))$('#home-local-chat').onclick=()=>localChatDevelopment.open('join');if($('#home-lan-chat'))$('#home-lan-chat').onclick=()=>localChatDevelopment.open('lan-join');if($('#home-relay-chat'))$('#home-relay-chat').onclick=()=>localChatDevelopment.open('relay-join');inventoryUI.bindHome();$('#home-project-search').value=homePreferences.value.projectQuery;$('#home-project-search').oninput=e=>{homePreferences.value.projectQuery=e.target.value;homePreferences.changed();renderHomeProjects();};renderHomeProjects();homePreferences.render();refreshHomeSummaries();mcpUI.update();}
let homeCardsSnapshot='',homeCardsIdentity='',homeSummaryTimer=null,homeSummaryRead=null,homeSummaryDeferred=false;
function refreshHomeSummaries(delay=100){
 clearTimeout(homeSummaryTimer);if(!current.cards.length)return;
 homeSummaryTimer=setTimeout(()=>{
  if(page!=='home'||!$('#home-projects')||!current.cards.length)return;
  // An open connection dialog owns the next foreground choice. Defer only
  // the not-yet-started summary; existing reads keep their revision ordering.
  if($('[data-connection-dialog]')){homeSummaryDeferred=true;refreshHomeSummaries();return;}
  if(homeSummaryDeferred){homeSummaryDeferred=false;refreshHomeSummaries(250);return;}
  if(busy||homeSummaryRead){refreshHomeSummaries();return;}
  // This metadata read must not disable a project button in the middle of a click.
  homeSummaryRead=(async()=>{for(let attempt=0;;attempt++){await view.update();try{await view.call('homeSummaries',{});return;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}})().catch(error=>toast(error.message)).finally(()=>{homeSummaryRead=null;controls();});
 },delay);
}

function homeEditSummary(p){const s=p.summary,status=s?.lastEditStatus||'pending',event=s?.lastEdit;if(status==='available'&&event){const date=new Date(event.at),kind=event.kind==='confirm'?'원본 Confirm':'초안 Save';return `<time data-stat="lastEdit" data-status="available" datetime="${esc(event.at)}" title="${esc(kind+' 성공 · '+event.at+' · 기록 이후의 저장된 소스 편집')}">${esc(date.toLocaleString())}</time>`;}return `<span data-stat="lastEdit" data-status="${esc(status)}" title="${status==='none'?'편집 기록이 없습니다. 기록 도입 전 편집이나 미저장 입력의 시각은 추측하지 않습니다.':'편집 기록을 읽을 수 없습니다.'}">${status==='none'?'기록 없음':'—'}</span>`;}
function homePackSummary(p){const s=p.summary,status=s?.packsStatus||'pending',targets=s?.packTargets||[],detail=targets.map(t=>t.target+': '+t.count+' ('+t.included.join(', ')+')').join(' / ');return `<span data-stat="packs" data-status="${esc(status)}" title="${esc(detail?'확정 entry의 타깃별 빌드 도달 팩입니다. ProjectPack도 도달하면 포함합니다. '+detail:status==='unsupported'?'entry와 타깃이 있는 ProjectPack에서 집계합니다.':'확정 빌드 포함 집합을 조회할 수 없습니다.')}">${status==='available'?esc(s.packs):status==='target-dependent'?'타깃별':'—'}</span>`;}
function homeProjectIdentity(cards){return JSON.stringify(cards.map(({summary,...card})=>card));}
function homeProjectStats(p){return `<div><small>마지막 편집</small>${homeEditSummary(p)}</div><div><small>팩</small>${homePackSummary(p)}</div><div><small>객체</small><span data-stat="objects" data-status="${p.summary?.status||'pending'}" title="${p.summary?.status==='unavailable'?'프로젝트의 확정 manifest를 읽지 못해 객체 수를 표시할 수 없습니다.':'확정 ProjectPack manifest의 object 선언 수입니다. 의존 팩·schema·미확정 초안은 제외합니다.'}">${p.summary?.status==='available'?esc(p.summary.objects):'—'}</span></div>`;}
function recentHomeProjects(){
 const editedAt=card=>card.summary?.lastEditStatus==='available'?card.summary.lastEdit?.at||'':'';
 return current.cards.filter(card=>!card.favorite).sort((left,right)=>{
  const a=editedAt(left),b=editedAt(right);
  return a===b?0:b>a?1:-1;
 });
}
function updateHomeProjectStats(){
 const root=$('#home-projects');if(!root)return;homeCardsSnapshot=JSON.stringify(current.cards);
 for(const card of current.cards){const stats=$('[data-project="'+CSS.escape(card.id)+'"] .project-card-stats',root);if(stats)stats.innerHTML=homeProjectStats(card);}
 const regular=$('[data-home-regular]',root),focus=document.activeElement;
 if(regular){
  const rows=new Map(Array.from(regular.querySelectorAll(':scope > [data-project]'),row=>[row.dataset.project,row]));
  let before=null;
  for(const card of recentHomeProjects().reverse()){
   const row=rows.get(card.id);if(!row)continue;
   if(row.nextElementSibling!==before)regular.insertBefore(row,before);
   before=row;
  }
  if(focus?.isConnected&&regular.contains(focus)&&document.activeElement===document.body)focus.focus({preventScroll:true});
 }
 controls();
}
function renderHomeProjects(){
 const root=$('#home-projects');if(!root)return;homeCardsSnapshot=JSON.stringify(current.cards);homeCardsIdentity=homeProjectIdentity(current.cards);
 const query=homePreferences.value.projectQuery.trim().toLocaleLowerCase();
 const matchesQuery=card=>(card.title+' '+(card.description||'')).toLocaleLowerCase().includes(query);
 const order=db.favoriteProjectIds||[];
 const hostOrder=current.homeFavoriteOrderSupported===true;
 const rank=card=>hostOrder?(card.homeFavoriteRank??1000):(order.includes(card.id)?order.indexOf(card.id):1000);
 const orderedFavorites=current.cards.filter(card=>card.favorite).sort((a,b)=>rank(a)-rank(b));
 const favorites=orderedFavorites.filter(matchesQuery),regular=recentHomeProjects().filter(matchesQuery);
 const card=p=>`<article class="project-card${p.favorite?' is-favorite':''}" data-project="${esc(p.id)}" ${p.favorite?'draggable="true"':''}><button type="button" class="project-favorite" data-favorite="${esc(p.id)}" aria-pressed="${p.favorite===true}" aria-label="${esc(p.title)} 즐겨찾기" title="즐겨찾기">${p.favorite?'★':'☆'}</button><button type="button" data-enter="${esc(p.id)}" class="project-card-main"><span class="project-icon" aria-hidden="true">${projectIconMarkup(p.icon,'◈')}</span><span class="project-card-copy"><h2>${esc(p.title)}</h2><p>${esc(p.description||'새로운 제작을 시작할 프로젝트')}</p></span></button><button type="button" class="card-menu" data-manage="${esc(p.id)}" aria-label="${esc(p.title)} 관리">···</button><div class="project-card-stats">${homeProjectStats(p)}</div></article>`;
 const create='<button type="button" class="project-card project-create-tile" id="new-project"><span class="project-icon" aria-hidden="true">＋</span>새 프로젝트</button>';
 const createWithFavorites=favorites.length>0&&!db.favoriteProjectsCollapsed;
 const createWithRegular=!createWithFavorites&&regular.length>0;
 const favoriteSection=favorites.length||!query?
  `<section class="project-section" aria-label="즐겨찾기"><h2><button type="button" class="favorite-section-toggle" aria-expanded="${!db.favoriteProjectsCollapsed}" aria-controls="favorite-project-content"><span class="favorite-section-chevron" aria-hidden="true">${db.favoriteProjectsCollapsed?'▸':'▾'}</span>즐겨찾기 <small>${favorites.length}</small></button></h2><div class="project-section-content project-tile-grid" id="favorite-project-content" ${db.favoriteProjectsCollapsed?'hidden':''}>${createWithFavorites?create:''}${favorites.map(card).join('')||'<p class="project-empty">☆ 프로젝트 왼쪽의 별을 눌러 추가하세요.</p>'}</div></section>`:'';
 const regularSection=regular.length?
  `<section class="project-section project-tile-grid" aria-label="일반 프로젝트" data-home-regular><h2>프로젝트 <small>${regular.length}</small></h2>${createWithRegular?create:''}${regular.map(card).join('')}</section>`:'';
 root.innerHTML=(createWithFavorites||createWithRegular?'':`<div class="project-section project-tile-grid">${create}</div>`)+
  favoriteSection+regularSection+(!favorites.length&&!regular.length&&query?'<p class="project-empty">검색 결과가 없어요.</p>':'');
 $('#new-project',root).onclick=createProject;
 $('.favorite-section-toggle',root)?.addEventListener('click',()=>{db.favoriteProjectsCollapsed=!db.favoriteProjectsCollapsed;persist();renderHomeProjects();$('.favorite-section-toggle',root)?.focus();});
 let dragging=null,dragged=false;
 for(const el of $$('[data-project]',root)){
  el.ondragstart=e=>{if(!el.classList.contains('is-favorite')){e.preventDefault();return;}dragging=el.dataset.project;dragged=true;e.dataTransfer.effectAllowed='move';e.dataTransfer.setData('text/plain',dragging);el.classList.add('is-dragging');};
  el.ondragover=e=>{if(!dragging||!el.classList.contains('is-favorite'))return;e.preventDefault();el.classList.add('drop-before');};
  el.ondragleave=()=>el.classList.remove('drop-before');
  el.ondrop=e=>{
   e.preventDefault();
   const target=el.dataset.project;
   if(!dragging||dragging===target||!el.classList.contains('is-favorite'))return;
   // Search changes which cards are visible, not which favorites have an order.
   const basis=orderedFavorites.map(card=>card.id);
   if(hostOrder){
    const source=dragging;
    work(()=>view.call('moveHomeFavorite',{source,target,basis}),'',{failureMessage:'즐겨찾기 순서를 저장하지 못했습니다.'});
    return;
   }
   const ids=basis.filter(id=>id!==dragging);
   ids.splice(ids.indexOf(target),0,dragging);
   db.favoriteProjectIds=ids;persist();renderHomeProjects();
  };
  el.ondragend=()=>{dragging=null;el.classList.remove('is-dragging');$$('.drop-before',root).forEach(x=>x.classList.remove('drop-before'));setTimeout(()=>dragged=false,0);};
 }
 $$('[data-enter]',root).forEach(b=>b.onclick=()=>{if(!dragged)act('openProject',{id:b.dataset.enter});});$$('[data-manage]',root).forEach(button=>{
  const open=event=>{
   if(busy||dragged||page!=='home'||current.projectId)return;
   projectMenu(current.cards.find(card=>card.id===button.dataset.manage),event,button);
  };
  button.onclick=open;
  button.closest('[data-project]').oncontextmenu=event=>{event.preventDefault();open(event);};
 });$$('[data-favorite]',root).forEach(b=>b.onclick=()=>act('favoriteProject',{id:b.dataset.favorite,favorite:b.getAttribute('aria-pressed')!=='true'}));controls();
}
const publicChat = {activation:'', container:null, flight:null, viewer:null, lastCheck:0, signature:''};
const localChatDevelopment=createLocalChatDevelopment({modal,makeView:()=>new WebView(connectLocal()),
 scope:()=>view.generation+'|'+(view.scope?.projectActivation||''),hostTarget:()=>$('#chat-inner:not([hidden]) #chat-form'),
 refreshHost:()=>syncPublicChat(true),sealedYogi:()=>current.yogi?.sealed===true,rgbCanvas});
const view=new WebView(connectLocal(),state=>{const changed=current?.projectId!==state.projectId;if(changed){retireProjectWindow();relationsUI.clearReferenceHover();$('[data-connection-dialog]')?._retireConnectionDialog?.();keepInput();resourceBrowser.retireAll();resourcePreviews.retireAll();actualWorkspace.detach();retainPreparedDetachedScope();preparedDetached.clear();preparedDetachedTransitions.clear();invalidatedPreparedAttempts.clear();partialPropertyFlight=null;restorePreparedDetachedScope(state);}current=mergePreparedDetached(state);if(ownedProjectWindow&&!ownedProjectWindow.alive())retireProjectWindow();localChatDevelopment.update();workerBadges.refresh();if(state.relationsMap)browserProjection.snapshot();releaseV508Ready?.();homePreferences.hydrate(state.homePreferences);updateHelperCharacterPresentation();buildsUI.update();mcpUI.update();$('[data-connection-dialog]')?._renderConnectionOutcome?.();if(!startupDecided){startupDecided=true;let started=false;try{started=localStorage.getItem('confectory-started-v508')==='true';}catch{}startupVisible=!state.projectId;}if(startupVisible&&!state.projectId){showStartupReady();controls();return;}const participantKey=JSON.stringify([state.projectId,state.projectHelperIds,state.mainHelperId,state.helpers,state.connections,state.helperAgents?.agents?.map(a=>[a.id,a.model,a.state]),state.helperAgents?.assignments]);if(!changed&&$('.home-side')&&participantKey!==participantSnapshot){syncParticipants();const template=document.createElement('template');template.innerHTML=participantSidebarMarkup();$('.home-side').replaceWith(template.content.firstElementChild);bindParticipantSidebar();}participantSnapshot=participantKey;if(!state.projectId){if(changed||!$('.home-grid'))drawHome();else if(homeCardsSnapshot!==JSON.stringify(state.cards)){if(homeCardsIdentity===homeProjectIdentity(state.cards))updateHomeProjectStats();else renderHomeProjects();}inventoryUI.renderHome();updateConnectionPresentations();controls();return;}if(changed)drawWork();$('[data-project-title-label]').textContent=state.title+' ▾';$('#workspace-label').textContent=state.title.toUpperCase()+' / WORKSPACE';renderObjects();renderPacks();packManager.render();ensureBrowserInventory();editor();if(windows.get('schema')?.elementSchema&&state.schema?.id===state.draft?.id&&windows.get('schema')?.meta.id===state.schema.id)elementEditors.show(state.schema);relationsUI.update();tablesUI.update();conflictsUI.update();draftBadge(windows.get('schema'),state.draft);renderEditorViews();refreshInvalidatedPrepared();if(windows.has('declaration')&&state.declaration)declarationEditors.show();updateHelperPresentations();updateConnectionPresentations();renderRetainedEditors();renderProjectLogs(state.logs);renderRun();if(windows.has('yogi')&&windows.get('yogi').meta.snapshot!==JSON.stringify([state.yogi,state.yogiError]))showYogi();if($('#chat-output'))$('#chat-output').textContent=state.aiOutput||'';if($('#chat-helper'))$('#chat-helper').textContent=state.aiHelperId||state.helperProfile?.helper||'';$('#helper-summary').textContent=state.helperProfile?state.helperProfile.helper+' · '+state.helperProfile.speciality:'Helper를 명시적으로 선택하세요.';if(windows.has('augment')&&windows.get('augment').meta.snapshot!==JSON.stringify(state.augment))showAugment(true);if(windows.has('worker')){const panel=windows.get('worker'),row=state.workers.find(item=>item.id===panel.meta.workerId);if(row&&panel.meta.snapshot!==JSON.stringify([row,state.aiOwnerAvailable,state.planningOwnerAvailable,state.connection,state.augment?.canCustom]))showWorker(row,true);}$('#agent-summary').textContent='⌘ AGENT · '+(state.connection?'설정 선택됨 · '+state.aiState:'미연결');$('#worker-summary').replaceChildren(...(state.workers||[]).map(worker=>{const b=document.createElement('button');b.dataset.operation='worker';const tone=['running','dispatching','awaiting-verification'].includes(worker.status)?'working':['error','interrupted','cancelled'].includes(worker.status)?'problem':'waiting';b.className='consumer-worker';b.innerHTML=`<span class="helper-worker-dot ${tone}" tabindex="0" aria-label="${esc(worker.id)} · ${esc(worker.status)}"><span class="worker-status-tooltip"><strong>${esc(worker.status)}</strong><p>${esc(worker.ownerHelper||'')} · ${esc(worker.goal||'')}</p><small>${esc(worker.progress||worker.blocker||'')}</small></span></span><small>${esc(worker.id)}</small>`;b.onclick=()=>work(async()=>{await view.call('selectWorker',{task:worker.id});showWorker(worker);},'Worker 상태');return b;}));if(changed){const input=retained.get(state.projectId);if(input?.dirty){draft=input.draft;dirty=true;const source=windows.get('source');if(source){source.el.hidden=false;workspaceRuntime.registerWorkspaceNode(source);$('#source').value=input.text;$('#selection').textContent=draft.id;editor();}}}});
// Reopen read-only view ownership through the existing idempotent contract.
// Only an unexecuted transport revision rejection is retried; source CAS is untouched.
async function restoreWorkspaceBindings(bindings,id,primaryPlan=null){
 if(busy)throw Error('view_busy');const restoreStarted=view.performanceEnabled?performance.now():0;
 // The active project descriptor is available while its independent views
 // reconnect. Only the read-only local settings entry may use it meanwhile.
 projectRestoreMenu=current.projectId&&view.scope?.projectActivation
  ?{project:current.projectId,generation:view.generation,activation:view.scope.projectActivation}:null;
 busy=true;controls();
 // A resolved retained command already delivered its current revision and state.
 // Reuse that transport cursor only within this serialized restore; stale admission
 // still rereads and retries, and a changed owner/generation retires the sequence.
 const scope=current.projectId,generation=view.generation,activation=view.scope?.projectActivation;let fresh=false;const unavailable=[];
 const live=()=>current.projectId===scope&&view.generation===generation&&view.scope?.projectActivation===activation;
 const read=async(endpoint,input)=>{for(let attempt=0;attempt<3;attempt++){if(!fresh||attempt)await view.update();if(!live())throw Error('scope_changed');try{const result=await view.call(endpoint,input,['preparePropertyModels','openEditorView'].includes(endpoint)?{completion:true}:{});if(!live())throw Error('scope_changed');fresh=true;return result;}catch(error){fresh=false;if(error.message!=='stale_revision'||attempt===2)throw error;}}};
 try{if(id&&current.draft?.id!==id){await read('select',{id});if(['object','schema'].includes(current.draft?.kind))await read('schema',{id});else if(!['body','blueprint','blueprint-node','project','pack'].includes(current.draft?.kind))await read('inspectDeclaration',{id});}const initialStatuses=new Map();let preparedStatuses={};const owners=[...new Set(bindings.filter(binding=>binding.mode==='properties').map(binding=>binding.id))];if(owners.length&&owners.some(owner=>!(current.preparedPropertyModels||[]).some(row=>row.id===owner))){try{const ids=primaryPlan?[...new Set([...owners,primaryPlan.id])]:owners;preparedStatuses=await read('preparePropertyModels',{ids,restoreStatuses:true});if(primaryPlan){const proofs=ids.map(owner=>preparedStatuses?.[owner]);const hashes=new Set(proofs.map(proof=>proof?.checkpointHash));const primaryModel=(current.preparedPropertyModels||[]).find(row=>row.id===primaryPlan.id);primaryPlan.version=current.draftVersion?.available===true?JSON.stringify(current.draftVersion):null;primaryPlan.finish(typeof primaryPlan.version==='string'&&hashes.size===1&&typeof [...hashes][0]==='string'&&JSON.stringify(primaryModel)===primaryPlan.schema?preparedStatuses[primaryPlan.id]:null);}}catch{/* Older or dirty project uses ordinary verified restore. */}}
 for(const binding of bindings){const started=view.performanceEnabled?performance.now():0;if(binding.mode==='properties'&&createPreparedDetached(binding.id,{requestedSlot:binding.view,restoring:true})){const row=current.editorViews.find(value=>value.view===binding.view&&value.id===binding.id);const status=preparedStatuses?.[binding.id];if(row&&status)initialStatuses.set(binding.view,{binding:row.authorBinding,status});if(view.performanceEnabled)view.performanceMark('restore-view','restore',started);continue;}const opened=await read('openEditorView',{view:binding.view,id:binding.id,viewMode:binding.mode,restoreSaved:true});if(opened?.accepted===false&&opened.restoreMissingOwner===binding.id){unavailable.push(binding);if(view.performanceEnabled)view.performanceMark('restore-view','restore',started);continue;}if(view.performanceEnabled)view.performanceMark('restore-view','restore',started);if(opened?.initialBrowserDrafts)initialStatuses.set(binding.view,opened.initialBrowserDrafts);}renderEditorViews();const checkpointHashes=new Set([...initialStatuses.values()].map(proof=>proof.status?.checkpointHash)),consistentStatus=initialStatuses.size===bindings.filter(binding=>binding.mode==='properties').length&&checkpointHashes.size===1&&typeof [...checkpointHashes][0]==='string';for(const binding of bindings){const proof=initialStatuses.get(binding.view),status=proof?.status,row=current.editorViews.find(value=>value.view===binding.view&&value.id===binding.id&&value.mode===binding.mode),w=windows.get('editor-'+binding.view);if(consistentStatus&&w&&row&&proof?.binding===row.authorBinding&&status?.state==='ready'&&status.ids?.length===1&&status.ids[0]===binding.id&&status.rows?.length===1&&!status.dirty&&!status.unsaved&&!status.canRecover)w.initialDetachedStatus=status;}for(const binding of bindings)if(!unavailable.includes(binding)&&!current.editorViews.some(row=>row.view===binding.view&&row.id===binding.id&&row.mode===binding.mode))throw Error('view_recovery_failed');return {unavailable};}
 finally{primaryPlan?.finish(null);projectRestoreMenu=null;busy=false;controls();if(view.performanceEnabled)view.performanceMark('restore-total','restore',restoreStarted);}
}
function recover(){if(!recovering)recovering=(async()=>{
 const wasBusy=busy;busy=true;controls();
 try{retirePublicChat();retireDraftYogi();keepInput();await view.dispose();for(let attempt=0;;attempt++){try{await view.mount();break;}catch(error){if(error.message!=='busy'||attempt===99)throw error;await new Promise(resolve=>setTimeout(resolve,50));}}
  if($('.modal[data-helper-settings]')){const expanded=$('.helper-local-settings')?.open;showHelpers();if(expanded)$('.helper-local-settings').open=true;}
 }finally{busy=wasBusy;controls();}
})().finally(()=>recovering=null);return recovering;}

async function readBrowserObjects(w,input){const owner=current.projectId,generation=view.generation;return readCurrentView('objects',input,()=>current.projectId===owner&&view.generation===generation&&windows.get(w.key)===w&&!dirty);}
async function readCurrentView(endpoint,input={},alive=()=>true,options={}){
 // Only projections/private cursor navigation may retry transport admission. Never retry source mutations.
 if(!["localInventory","relationsMap","preparePropertyModels","schema","inspectDeclaration","augmentShow","objects","select"].includes(endpoint))throw Error("projection_read_required");
 // The caller may already have refreshed its cursor in the same foreground work.
 // A transport stale_revision guarantees no execution.
 for(let attempt=0;;attempt++){if(!alive())throw Error('scope_changed');if(attempt!==0||(!options.alreadyUpdated&&!view.canReusePostConfirmState?.(endpoint,input)))await view.update();if(!alive())throw Error('scope_changed');try{return await view.call(endpoint,input,options);}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}
}
const operationFailures={project_chat_failed:'프로젝트 대화를 준비하거나 전송하지 못했어요. 입력과 프로젝트는 유지됩니다.',authoring_host_missing:'연결 설정 도구가 없습니다. 현재 배포의 element-authoring 실행 파일과 .NET 10 준비 상태를 확인한 뒤 다시 시도하세요.',authoring_runtime_unavailable:'연결 설정 도구를 시작할 수 없습니다. .NET 10 실행 경로와 이 앱의 실행 권한을 확인한 뒤 다시 시도하세요.',connection_access_denied:'연결 설정 또는 선언을 읽을 권한이 없습니다. 현재 앱의 설정 폴더 접근 권한을 확인하세요.',connection_settings_incomplete:'기존 연결 설정 파일이 일부만 남아 있습니다. 파일을 지우거나 덮어쓰지 않았습니다. 설정 사본에서 project.cpack과 Settings.celem을 함께 복구한 뒤 다시 시도하세요.',connection_declarations_unavailable:'설치된 Agent 팩의 선언·스키마를 읽지 못했습니다. 설치 팩의 경로와 선언을 확인한 뒤 다시 시도하세요.',connection_settings_invalid:'설정 사본의 선언·스키마를 읽지 못했습니다. 설치 팩의 경로와 Settings 선언을 확인한 뒤 다시 시도하세요.'};
function failureMessage(error,options={}){if(error.message!=='consumer_error')return error.message;if(current.sourceError==='checkpoint_changed')return '다른 창에서 저장한 초안이 있어요. 현재 입력은 유지됩니다. 입력을 따로 보관한 뒤 프로젝트를 다시 열어 저장된 초안을 확인하세요.';const diagnostic=current.operationError;if(diagnostic&&operationFailures[diagnostic.code])return operationFailures[diagnostic.code]+' ['+diagnostic.code+' / '+diagnostic.stage+(diagnostic.code==='project_chat_failed'?' / '+diagnostic.cause:'')+']';return options.failureMessage||({activation_manifest_changed:'프로젝트 등록 원본이 변경됐습니다. 기존 작업 사본과 입력은 유지됩니다. 원본을 확인한 뒤 프로젝트를 완전히 닫고 다시 열어 주세요.',activation_source_unreadable:'프로젝트 원본을 읽을 권한이 없습니다. 기존 작업 사본과 입력은 유지됩니다.',activation_source_missing:'프로젝트 원본 파일이 없습니다. 기존 작업 사본과 입력은 유지됩니다.',activation_source_identity_changed:'프로젝트 원본의 선언 ID 또는 종류가 변경됐습니다. 기존 작업 사본과 입력은 유지됩니다.',activation_source_changed:'프로젝트 원본이 확인 중에 변경됐습니다. 입력을 유지했습니다. 다시 열어 주세요.',no_source_changes:'검토할 소스 변경이 없습니다. 미적용 입력이 있다면 먼저 적용하세요.',creation_registration_required:'새 선언은 프로젝트 등록 변경과 함께 검토해야 합니다. 다시 Confirm…을 눌러 생성 변경을 선택하세요.',confirm_host_required:'최종 Confirm에는 컴파일 가능한 데스크톱 호스트가 필요합니다. 작업 사본은 유지됩니다.',source_operation_failed:'소스 작업을 완료하지 못했습니다. 작업 사본과 입력은 유지됩니다. 선택과 변경 검토를 다시 확인하세요.'})[current.sourceError]||'작업을 완료하지 못했습니다. 입력은 유지됩니다.';}
async function work(action,message,options={}){if(busy)return;const workStarted=view.performanceEnabled?performance.now():0;busy=true;if(options.allowProjectMenu)projectMenuRead={project:current.projectId,generation:view.generation,activation:view.scope?.projectActivation};if(options.allowPlacedFinder)placedFinderRead={project:current.projectId,generation:view.generation,activation:view.scope?.projectActivation};if(options.independentBodyAlive)allowIndependentBodyInput(options.independentBodyAlive);const progressNode=options.progress?$('#status'):null,previousStatus=progressNode?.textContent;if(progressNode)progressNode.textContent=options.progress;controls();try{if(runtimeStatusRead)await runtimeStatusRead.catch(()=>{});if(homeSummaryRead)await homeSummaryRead;if(options.useCurrentRevision!==true)await view.update();await homePreferences.flush();if(options.flushWorkspace!==false)await actualWorkspace.flushInputs();const result=await action();if(options.flushWorkspace!==false)await actualWorkspace.flushInputs();if(result!==false&&message)toast(message);return result;}catch(e){if(['scope_changed','view_closed'].includes(e.message)){await recover();toast('Ready');}else toast(failureMessage(e,options));return false;}finally{if(progressNode?.isConnected&&progressNode.textContent===options.progress)progressNode.textContent=previousStatus;independentBodyInput=null;projectMenuRead=null;placedFinderRead=null;busy=false;controls();if(view.performanceEnabled)view.performanceMark('foreground','foreground',workStarted);if(options.flushWorkspace!==false){renderObjects();restoreBrowserFilter();}}}
// Presentation of a prepared primary schema does not change selection or
// acquire write authority. All edits still use the bound primary owner and
// normal revision/hash admission; unresolved or changed projections fall back.
function presentPreparedPrimary(id){
 if(windows.has('schema')||busy||actualWorkspace.loading||!current.projectId||!view.active||!current.preparedPrimaryReady||dirty&&draft?.id!==id)return null;
 const schema=current.schema,source=current.draft;
 if(!schema||source?.id!==id||schema.id!==id||schema.revision!==source.revision||!['object','schema'].includes(schema.kind)||schema.validation?.status!=='valid')return null;
 const owner=browserProjection.rows().find(row=>row.id===id&&row.owned===true&&row.kind===schema.kind&&row.valid!==false);
 if(!owner||owner.revision!==schema.revision||owner.textHash!==schema.textHash||(current.retirements||[]).some(row=>['pending','confirmed'].includes(row.state)&&row.ids.includes(id)))return null;
 const started=view.performanceEnabled?performance.now():null;
 const opened=elementEditors.show(schema);if(!opened)return null;opened.preparedModel=null;focusWindow(opened);actualWorkspace.schedule();
 if(started!==null)requestAnimationFrame(()=>{if(current.schema?.id===id&&opened.el.isConnected&&[...opened.el.querySelectorAll('[data-property-value]')].some(field=>!field.disabled&&!field.readOnly&&!field.closest('[inert]')&&field.getClientRects().length))view.performanceMark('window-ready','openEditorView',started);});
 return opened;
}
function presentProjectModel(id){
 if(busy||actualWorkspace.loading||!current.projectId||!view.active||dirty)return null;
 const schema=(current.preparedPropertyModels||[]).find(row=>row.id===id&&row.kind==='object'&&row.validation?.status==='valid');
 const owner=browserProjection.rows().find(row=>row.id===id&&row.owned===true&&row.kind==='object'&&row.valid!==false);
 if(!schema||!owner||owner.revision!==schema.revision||owner.textHash!==schema.textHash||(current.retirements||[]).some(row=>['pending','confirmed'].includes(row.state)&&row.ids.includes(id)))return null;
 const started=view.performanceEnabled?performance.now():null,opened=elementEditors.show(schema);if(!opened)return null;
 opened.preparedModel={project:current.projectId,generation:view.generation,activation:view.scope?.projectActivation,selectionActive:true,schema:structuredClone(schema)};focusWindow(opened);actualWorkspace.schedule();
 if(started!==null)requestAnimationFrame(()=>{if(opened.el.isConnected&&opened.elementSchema?.id===id&&[...opened.el.querySelectorAll('[data-property-value]')].some(field=>!field.disabled&&!field.readOnly&&!field.closest('[inert]')&&field.getClientRects().length))view.performanceMark('window-ready','openEditorView',started);});
 return opened;
}
function act(endpoint,input,recipeAccess=null){
 const recipeAlive=recipeAccess?.alive;
 if(endpoint==='select'&&!recipeAccess&&(presentPreparedPrimary(input.id)||presentProjectModel(input.id)))return Promise.resolve(true);
 if(dirty&&['select','objects','page'].includes(endpoint)&&!(endpoint==='select'&&input.id===draft?.id)){
  toast('Apply local input before changing selection');return;
 }
 const scope=current.projectId,generation=view.generation;
 const timing=endpoint==='openProject'&&!busy&&view.performanceEnabled?{listing:input.id,start:performance.now()}:null;
 if(timing)projectOpenPerformance=timing;
 return work(async()=>{
  if(endpoint==='openProject'||endpoint==='page')await resourcePreviews.flushDrafts();
  if(endpoint==='select'){
   for(let attempt=0;attempt<3;attempt++){
    await view.update();
    if(current.projectId!==scope||view.generation!==generation||dirty&&draft?.id!==input.id||
       recipeAlive&&!recipeAlive())throw Error('선택할 작업 공간이 바뀌었습니다. 입력은 유지됩니다.');
    try{await view.call(endpoint,input);const local=windows.get('schema')?.preparedModel;if(local)local.selectionActive=false;break;}
    catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}
   }
  }else await view.call(endpoint,input);
  if(endpoint==='select'&&!dirty&&['category','concept','function','module','object','schema','implementation'].includes(view.state.draft?.kind)){
   if(['object','schema'].includes(view.state.draft.kind)){
    if(recipeAlive&&!recipeAlive())return false;
    await view.call('schema',{id:input.id});
    if(recipeAlive&&!recipeAlive())return false;
    const opened=elementEditors.show(view.state.schema,recipeAccess?{view:input.recipeView,recipe:recipeAccess.recipe,activation:view.scope?.projectActivation,generation}:null);if(opened){opened.preparedModel=null;focusWindow(opened);}
    return !!opened;
   }
   await inspectDeclaration(input.id);declarationEditors.open();
  }
 },'Ready',recipeAlive?{flushWorkspace:false,failureMessage:'현재 프로젝트에서 이 창을 열 수 없어요.'}:{}).finally(()=>{if(timing&&projectOpenPerformance===timing)projectOpenPerformance=null;});
}
async function apply(){if(!draft||!dirty)return;if(view.state.draft?.id!==draft.id)throw Error('브라우저에서 편집 중인 객체를 다시 선택하세요. 입력은 유지되었습니다.');await view.call('editDraft',{id:draft.id,text:$('#source').value,revision:draft.revision});dirty=false;draft=view.state.draft;$('#source').value=draft.text;await view.update();}
function bindCommon(){const objects=$('#objects-refresh');if(objects)objects.onclick=()=>{browser();act('objects',{});};const reconnect=$('#reconnect');if(reconnect)reconnect.onclick=()=>{if(dirty){toast('Apply local input before reconnecting');return;}return work(async()=>{await view.dispose();await view.mount();},'Reconnected; shared draft retained');};}
setInterval(()=>syncPublicChat(),1500);
let updating=false;setInterval(async()=>{if(updating||!view.active||logicReturning)return;updating=true;try{await view.poll();offerLogicReturn();}catch(e){if(e.message==='scope_changed')await recover();else toast(failureMessage(e));}finally{updating=false;}},100);
addEventListener('resize',clampWindows);addEventListener('keydown',e=>{workspaceRuntime.state.shiftHeld=e.shiftKey;if(!e.defaultPrevented&&e.key==='Delete'&&page==='work'&&!e.target.closest('.feature-author-document')&&!actualWorkspace.noteDocuments.active&&!actualWorkspace.windowDocuments.active&&!e.target.closest('input,textarea,select,[contenteditable=true]')&&!$('.modal')){const nodes=workspaceRuntime.selectedWorkspaceNodes();if(nodes.length){e.preventDefault();workspaceRuntime.deleteWorkspaceNodes(nodes);}}});addEventListener('keyup',e=>{workspaceRuntime.state.shiftHeld=e.shiftKey;});

// Production presentation with v508 startup/creation layout. Prototype databases and mock actions are not used.
let page='home',toastTimer,helpers=[],db={};
function createProject(proposal=null){return v508.createProject(proposal?.id?proposal:null);}

function persist(){try{localStorage.setItem('confectory-participant-layout',JSON.stringify(db));}catch{}}
function syncParticipants(){try{db=JSON.parse(localStorage.getItem('confectory-participant-layout')||'{}');}catch{db={};}db.extraAgents=[];helpers=(current.helpers||[]).map(h=>({id:h.id,...h,agentId:current.helperAgents?.assignments?.[h.id]||'',name:h.presentation?.value?.name||h.id,initial:(h.presentation?.value?.name||h.id).charAt(0),shortDescription:h.presentation?.value?.shortDescription||h.speciality,description:h.presentation?.revision==='missing'?h.personality:(h.presentation?.value?.description??h.personality),role:h.presentation?.value?.shortDescription||h.speciality,status:''}));}
// Keep placement candidates separate from the current project's participant projection.
function visibleParticipantHelpers(){const agents=new Set((current.helperAgents?.agents||[]).map(a=>a.id));return helpers.filter(h=>agents.has(h.agentId)&&(!current.projectId||(current.projectHelperIds||[]).includes(h.id)));}
function isVisibleParticipantHelper(id){return visibleParticipantHelpers().some(h=>h.id===id);}
function participantHeadingIcon(key){const paths={agent:'<rect x="3" y="4" width="18" height="16" rx="3"/><path d="m7 9 3 3-3 3m6 0h4"/>',helper:'<path d="m12 3 2.6 5.4 5.9.9-4.3 4.2 1 5.9-5.2-2.8-5.2 2.8 1-5.9-4.3-4.2 5.9-.9Z"/>',coworker:'<circle cx="9" cy="8" r="3"/><path d="M3 20v-2a6 6 0 0 1 12 0v2m1-15a3 3 0 0 1 0 6m2 3a5 5 0 0 1 3 4v2"/>'};return '<svg class="participant-category-icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">'+paths[key]+'</svg>'}
function participantHasNews(){return false;}
function avatar(h){return '<span class="avatar">'+esc(h.initial)+'</span>';}
function helperTurn(helper){
 const owned=current.aiHelperId===helper,preview=current.aiPreview?.helperContext?.helper===helper;
 const workers=(current.workers||[]).filter(row=>row.ownerHelper===helper),active=workers.filter(row=>['running','dispatching'].includes(row.status)).length;
 const states={idle:'대기',prepared:'전송 전 검토',running:'AI 작업 중',completed:'응답 완료',error:'요청 실패',cancelled:'요청 취소됨',stopped:'요청 중지됨','needs-review':'작업 검토 필요'};
 let status=preview?'전송 전 검토':owned?(states[current.aiState]||current.aiState):(!current.projectId?helperAgentsUI.status(helper):current.helperProfile?.helper!==helper?'프로젝트 Helper를 선택하세요.':current.connection?'대화 준비':'AI 연결 팩을 선택하세요.');
 if(owned&&current.aiErrorCode)status+=' · '+({'provider-verification-stale':'연결 정보 변경 · 연결 창에서 다시 사전 확인하세요.','provider-protocol-unsupported':'설치 프로토콜 미지원 · 지원 버전의 공식 CLI를 선택하세요.','provider-model-unsupported':'선택한 모델 미지원 · 공식 목록의 모델을 선택하세요.','provider-tool-policy-unsupported':'도구 범위 확인 실패 · 연결 창의 시작 정책을 확인하세요.'}[current.aiErrorCode]||current.aiErrorCode);
 if(active)status+=' · 실행 중인 Worker '+active+'개';
 return {status,output:owned?current.aiOutput||'':'',state:preview?'prepared':owned?current.aiState:'idle',owner:owned?helper:''};
}
function helperReply(h){const turn=helperTurn(h.id);return turn.output?'<p><strong>'+esc(h.name)+'</strong> · '+esc(turn.output)+'</p>':'<p class="muted">아직 받은 응답이 없습니다.</p>';}
function openHelperWorker(card,helper,task){
 const scope=card.dataset.projectId,row=(current.workers||[]).find(worker=>worker.id===task&&worker.ownerHelper===helper);
 if(!row||scope!==current.projectId)return;
 if(!card.classList.contains('is-pinned'))card.remove();
 return work(async()=>{if(current.projectId!==scope)throw Error('Worker의 원래 프로젝트 범위가 바뀌었습니다.');await view.call('selectWorker',{task:row.id});showWorker(row);},'Worker 상태');
}
function connectionStatus(connection){const registered=current.helperAgents?.agents?.find(row=>row.id===connection.id);if(registered?.readiness)return registered.readiness.message;if(registered)return ({ready:'연결 준비됨 · 계정 정보 확인됨',configured:'설정 등록됨 · 인증 미확인',running:'전역 요청 실행 중',responded:'최근 응답 수신',offline:'연결 해제됨'})[registered.state]||'설정 등록됨';if(!current.connection||current.connection!==connection.id){if(current.helperAgents?.savedSettings?.[connection.id])return '저장 설정 있음 · Agent 등록 필요';}if(connection.id==='Confectory.Agent.Codex::Connection'&&current.mcpBridge?.state==='ready')return current.mcpBridge.scope?'엔진 연결 준비됨 · '+(current.mcpBridge.scope.readOnly?'프로젝트 읽기 전용':'프로젝트 초안 편집'):'엔진 연결 준비됨 · 프로젝트 접근 없음';return current.connection===connection.id?(connection.runtimeSupported?'이 프로젝트에 설정 선택됨':'설정 선택됨 · 실행 미지원'):connection.runtimeSupported?'미등록 · 제공자 설정 가능':'이 호스트에서 실행 미지원';}
function updateConnectionPresentations(){
 for(const button of $$('.agent-home[data-agent]')){const connection=(current.connections||[]).find(row=>row.id===button.dataset.agent);if(!connection)continue;const status=connectionStatus(connection);const label=$('small',button);if(label)label.textContent=status;const dot=$('.connection-dot',button),registered=helperAgentsUI.agents().find(row=>row.id===connection.id);if(dot){dot.setAttribute('aria-label',status);dot.className='connection-dot '+(registered?(['ready','running','responded'].includes(registered.state)?registered.state:registered.state==='offline'?'offline':'configured'):'offline');}}
 for(const row of $$('[data-connection-row]')){const connection=(current.connections||[]).find(item=>item.id===row.dataset.connectionRow);if(connection)$('[data-connection-status]',row).textContent=connectionStatus(connection);}
}
async function placeProjectHelpers(ids,allowCommon=false){
 const project=current.projectId;if(!project)throw Error('열린 프로젝트가 필요합니다.');
 for(const id of ids){const helper=helpers.find(h=>h.id===id);if(helper?.agentId==='Confectory.Agent.Codex::Connection')await helperAgentsUI.ensureReady({id});}
 if(current.projectId!==project)throw Error('프로젝트가 바뀌었어요. 배치를 다시 확인해 주세요.');
 const plan=await view.call('projectHelpers',{action:'plan',helpers:ids,allowCommon});
 try{await view.call('projectHelpers',{action:'apply',token:plan.token});}catch(error){if(!['scope_changed','view_closed'].includes(error.message))throw error;await recover();}
 const result=current.helperPlacement;if(current.projectId!==project||result?.token!==plan.token||result.project!==project||JSON.stringify(result.helpers)!==JSON.stringify(ids))throw Error('도우미 배치를 완료하지 못했어요. 계정과 배치 범위를 확인해 주세요.');
 return true;
}
function chatUseFailure(result){return '대화 사용 범위를 확인하지 못했어요. 연결과 Helper 설정을 확인하세요. ['+(/^[a-z][a-z0-9-]{0,79}$/.test(result?.code||'')?result.code:'chat-use-check-required')+']';}
async function useChatConsent(preview,kind,helper,onAllowed,onCancel){
 const consent=preview.useConsent;if(consent?.state==='granted')return true;
 if(consent?.state==='agent-consent-required')throw Error('Codex 설정에서 대화 사용에 동의하고 연결을 완료해 주세요. 입력은 보관됩니다. [chat-use-agent-consent-required]');
 if(kind==='project'&&consent?.state==='consent-required')throw Error('프로젝트의 Helper 배치에서 사용할 범위를 확인해 주세요. 입력은 보관됩니다. [chat-use-placement-required]');
 throw Error(chatUseFailure(consent));
}

async function prepareHelperMessage(helper,scope,text,generation=helperTalkGenerations.get(scope+'|'+helper)||0){
 if(current.projectId!==scope||!current.projectHelperIds?.includes(helper))throw Error('프로젝트에 배정된 Helper가 필요합니다. 입력은 유지됩니다.');
 await view.call('selectHelperConversation',{helper});
 if(helperAgentsUI.assigned(helper))await view.call('bindHelperAgent',{helper});
 if(!current.connection)throw Error('이 Helper의 Agent 설정을 확인하세요.');
 await helperAgentsUI.ensureReady({id:helper});if(current.projectId!==scope||!current.projectHelperIds?.includes(helper))throw Error('프로젝트 대화 범위가 바뀌었습니다. 입력은 유지됩니다.');
 await view.call('chatDraft',{value:text});await view.call('prepareAI',{kind:'chat',message:text});
 if(current.aiPreview?.connection!=='Confectory.Agent.Codex::Connection'){showPreview();return true;}
 const preview=current.aiPreview;
 if(!await useChatConsent(preview,'project',helper,()=>prepareHelperMessage(helper,scope,text,generation),async()=>{if(current.projectId===scope&&current.aiPreview?.token===preview.token)await view.call('cancelPreview',{});}))return false;
 await view.call('startAI',{token:preview.token});const key=scope+'|'+helper;
 if((helperTalkGenerations.get(key)||0)===generation){
  helperTalkInputs.set(key,'');for(const card of $$('.participant-expanded-card[data-helper-id="'+CSS.escape(helper)+'"]'))if(card.dataset.projectId===scope)for(const input of $$('#global-chat textarea,.sd-compose textarea',card))if(input.value===text)input.value='';
  if(current.projectId===scope&&$('#chat-input')?.value===text){$('#chat-input').value='';conversations.set(scope,'');}
  actualWorkspace.schedule();
 }return true;
}
function homeHelper(h){return v508.homeHelper(h);}

function agentHomeTiles(){return v508.agents();}
function helperAgentGroups(){return v508.groups();}
function coworkerTiles(){return '<p class="small">공동 작업자 연결은 지원되지 않습니다.</p>';}
function modal(title,html,onMount,options){return v508.modal(title,html,onMount,options);}
function unsupported(title,message){modal(title,`<p class="editor-note">${esc(message)}</p>`);}
async function openProjectPicker(){if(!globalThis.confectoryWebUI?.pickFile){unsupported('기존 프로젝트 열기','현재 호스트는 로컬 프로젝트 선택을 지원하지 않습니다.');return;}return work(async()=>{await resourcePreviews.flushDrafts();const reply=await globalThis.confectoryWebUI.pickFile();if(!reply.ok)throw Error(reply.error?.code||'open_failed');if(!reply.cancelled)await recover();},'프로젝트 선택 처리됨');}
function button(label,fn,cls=''){const b=document.createElement('button');b.className=cls;b.textContent=label;b.onclick=fn;return b;}
function contextMenu(x,y,items,{escapeAnchor,canAct}={}){
 const old=$('.context-menu');if(old?._close)old._close();else old?.remove();
 const m=document.createElement('div'),events=new AbortController(),listeners={signal:events.signal};
 m.className='context-menu';
 const previous=escapeAnchor??document.activeElement;
 const close=()=>{m.remove();events.abort();};
 const dismiss=()=>{close();if(previous?.isConnected)previous.focus({preventScroll:true});};
 m._close=close;
 const menuButton=([name,fn,local])=>{const item=button(name,()=>{if(canAct&&!canAct(local))return;close();fn();});if(local)item.dataset.independentMenuAction='';return item;};
 if(canAct){m._canAct=canAct;m._updateAdmission=()=>{for(const item of m.querySelectorAll('button:not([data-mobile-popup-close])'))item.disabled=!canAct(item.hasAttribute('data-independent-menu-action'));};}
 items.forEach(item=>m.append(menuButton(item)));
 // Keep the already visible built-in targets alive while asynchronous discovery finishes.
 m._replaceTail=(start,tail)=>{if(!m.isConnected)return;const mobile=m.querySelector("[data-mobile-popup-close]");for(const child of [...m.children].slice(start))if(child!==mobile)child.remove();for(const item of tail)m.insertBefore(menuButton(item),mobile);m.style.maxHeight=Math.max(32,innerHeight-m.getBoundingClientRect().top-8)+"px";m.style.overflowY="auto";};
 if(document.body.classList.contains('is-mobile-editor')){
  const done=button('닫기',dismiss);
  done.className='mobile-popup-close';done.dataset.mobilePopupClose='';done.setAttribute('aria-label','메뉴 닫기');m.append(done);
 }
 document.body.append(m);
 m._updateAdmission?.();
 m.style.left=Math.max(8,Math.min(x,innerWidth-m.offsetWidth-8))+'px';
 m.style.top=Math.max(8,Math.min(y,innerHeight-m.offsetHeight-8))+'px';
 const keydown=e=>{
  if(e.key!=='Escape'||e.isComposing)return;
  if(escapeAnchor){
   // Earlier Escape handlers and browser top-layer popups keep their priority.
   if(e.defaultPrevented||e.keyCode===229||e.repeat||!m.isConnected||!escapeAnchor.isConnected||
      $('#app').inert||e.target.closest?.('[role="dialog"]')||$(':modal,:popover-open'))return;
   e.stopImmediatePropagation();
  }
  e.preventDefault();
  dismiss();
 };
 if(escapeAnchor){
  document.addEventListener('keydown',keydown,listeners);
  m.querySelector('button')?.focus({preventScroll:true});
 }
 setTimeout(()=>{
  if(!m.isConnected)return;
  document.addEventListener('pointerdown',e=>{if(!m.contains(e.target))close();},{capture:true,...listeners});
  if(!escapeAnchor)document.addEventListener('keydown',keydown,listeners);
 },0);
 return m;
}
async function showProjectInformation(id,{focusTitle=false}={}){
 const scope=current.projectId;
 if(focusTitle&&scope)return false;
 const info=await view.call('projectInformation',{id});
 if(current.projectId!==scope)return false;
 const input=projectInformationInputs.get(id)||{title:info.title,description:info.description,revision:info.revision};projectInformationInputs.set(id,input);
 modal('프로젝트 정보',`<section data-project-information="${esc(id)}"><p>${esc(info.namespace||'manifest 조회 불가')} · <span data-project-kind>${esc(info.kind||'유형 확인 불가')}</span>${info.standalone?' · 독립 실행 가능':''}</p><p class="small">확인된 파일 기준 · 조회는 프로젝트를 열거나 실행하지 않습니다.</p><h3>요구 팩</h3><ul data-project-requirements>${(info.requirements||[]).map(p=>`<li>${esc(p.namespace)} · ${esc(p.version)}</li>`).join('')||'<li>확인된 요구 팩 없음 또는 조회 불가</li>'}</ul><h3>타깃별 포함 팩</h3>${(info.targets||[]).map(t=>`<details><summary>${esc(t.target)} · ${t.count}개</summary><p>${(t.included||[]).map(esc).join(', ')}</p></details>`).join('')||'<p>도달성 조회 미지원 또는 조회 불가</p>'}<p data-information-helper>선택 Helper: ${esc(info.selectedHelper?.id||'미지정')} ${esc(info.selectedHelper?.membership||'')} · 공통 기억 ${info.selectedHelper?.allowCommon?'허용':'제외'}</p><form data-project-information-form><label>목록 표시 제목<input data-information-title maxlength="80" required value="${esc(input.title)}"></label><label>목록 표시 설명<textarea data-information-description maxlength="2048">${esc(input.description)}</textarea></label><p class="small">표시 정보만 저장합니다. namespace·요구 팩·소스와 Helper 선택은 바뀌지 않습니다. 닫으면 미적용 입력을 보관합니다.</p><div class="actions"><button class="primary" type="submit" data-operation>표시 정보 저장</button><button type="button" data-information-cancel>닫기 · 입력 보관</button><button type="button" data-information-discard>입력 버리기</button></div></form></section>`,(r,close)=>{
  const title=$('[data-information-title]',r),description=$('[data-information-description]',r);title.oninput=()=>input.title=title.value;description.oninput=()=>input.description=description.value;
  $('[data-information-cancel]',r).onclick=close;$('[data-information-discard]',r).onclick=()=>{projectInformationInputs.delete(id);close();};
  $('form',r).onsubmit=e=>{e.preventDefault();work(async()=>{if(current.projectId!==scope)throw Error('프로젝트 범위가 바뀌었습니다. 입력은 유지됩니다.');await view.call('saveProjectInformation',{id,...input});projectInformationInputs.delete(id);close();},'프로젝트 목록 표시 정보 저장됨',{failureMessage:'프로젝트 정보를 저장하지 못했습니다. 입력은 유지됩니다. 목록 저장본과 범위를 다시 확인하세요.'});};
 });
 if(focusTitle){
  const title=$('#overlays [data-information-title]');
  title?.focus({preventScroll:true});
  title?.select();
 }
}
function showProjectSettings(id,trigger){
 if(!current.projectId||current.listingId!==id)return;
 trigger?.focus({preventScroll:true});
 modal('프로젝트 설정',`<section data-project-settings><dl><dt>네임스페이스</dt><dd data-project-settings-namespace>${esc(current.namespace||'확인할 수 없음')}</dd></dl><p>실행에는 이 프로젝트의 확정된 ProjectPack을 사용합니다.</p><p class="small">읽기 전용</p></section>`);
}
function openHelperSettings(h){return work(async()=>{await view.call('helperProfiles',{});showHelpers(helpers.find(row=>row.id===h.id));},'Helper 표시 프로필 조회됨');}
function helperDisplayDraft(h){
 if(!helperProfileInputs.has(h.id)||(!helperProfileInputs.get(h.id).dirty&&helperProfileInputs.get(h.id).revision!==h.presentation?.revision)){const saved=h.presentation?.value;helperProfileInputs.set(h.id,{revision:h.presentation?.revision,value:{version:1,helper:h.id,name:saved?.name||h.name||h.id,shortDescription:saved?.shortDescription||h.shortDescription||h.speciality||'',description:h.description??h.personality??'',globalDraft:saved?.globalDraft||''}});}return helperProfileInputs.get(h.id);
}
function helperGlobalDraft(h){
 h=helpers.find(row=>row.id===h.id)||h;
 if(!helperGlobalInputs.has(h.id)||(!helperGlobalInputs.get(h.id).dirty&&helperGlobalInputs.get(h.id).revision!==h.presentation?.revision))helperGlobalInputs.set(h.id,{revision:h.presentation?.revision,draftRevision:h.presentation?.draftRevision,value:structuredClone(h.presentation?.value||{version:1,helper:h.id,name:"",shortDescription:"",description:"",globalDraft:""})});return helperGlobalInputs.get(h.id);
}
async function saveHelperDisplay(h,global=false){
 const draft=global?helperGlobalDraft(h):helperDisplayDraft(h);if(!draft.revision)throw Error('프로필 저장본을 읽을 수 없습니다. 입력은 유지됩니다.');
 await view.call('saveHelperPresentation',{helper:h.id,revision:draft.revision,value:draft.value});(global?helperGlobalInputs:helperProfileInputs).delete(h.id);
}
async function saveHelperGlobalDraft(h){
 const draft=helperGlobalDraft(h),text=draft.value.globalDraft;if(!draft.draftRevision)throw Error('helper_draft_unavailable');
 let result;for(let attempt=0;;attempt++){try{result=await view.call('helperGlobal',{action:'draft',helper:h.id,text,revision:draft.draftRevision});break;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;await view.update();}}
 if(result.conflict){const error=Error('helper_draft_changed');error.saved=result;throw error;}draft.revision=result.revision;draft.draftRevision=result.draftRevision;if(draft.value.globalDraft===text){draft.dirty=false;draft.value=result.value;}return result;
}
function renderGlobalHelperDraft(root,h){helperAgentsUI.renderGlobal(root,h);}
async function editHomeProjectIcon(card,anchor){
 const generation=view.generation,alive=()=>page==='home'&&!current.projectId&&view.generation===generation&&
  anchor?.isConnected&&anchor.getClientRects().length>0&&current.cards.some(item=>item.id===card.id);
 if(!alive())return;
 const info=await view.call('projectInformation',{id:card.id});
 if(!alive())return;
 openGlyphPopover({api:{$,$$,esc},w:{},anchor,title:info.title,value:card.icon||'◈',allowImage:true,alive,onApply:icon=>{
  work(async()=>{
   if(!alive())throw Error('프로젝트 목록이 바뀌었습니다.');
   await view.call('saveProjectInformation',{id:card.id,revision:info.revision,icon});
  },'프로젝트 아이콘 저장됨',{failureMessage:'프로젝트 아이콘을 저장하지 못했습니다. 현재 목록을 다시 확인하세요.'});
 }});
}
function projectMenu(p,event,escapeAnchor,canAct){if(!p)return;const rect=$('#title')?.getBoundingClientRect();return contextMenu(event?.clientX??rect?.left??240,event?.clientY??rect?.bottom??100,[['프로젝트 정보',()=>work(()=>showProjectInformation(p.id),'프로젝트 정보 조회됨')],...(current.projectId?[...((current.developmentLocalChat)?[['로컬 채팅 초대',()=>localChatDevelopment.open('issue')],['로컬 초대 참가',()=>localChatDevelopment.open('join')]]:[]),...(current.lanChat?[['LAN 초대 참가',()=>localChatDevelopment.open('lan-join')]]:[]),...(current.relayChat==='guest'?[['인터넷 초대 참가 (시험)',()=>localChatDevelopment.open('relay-join')]]:[]),['프로젝트 설정',()=>showProjectSettings(p.id,escapeAnchor),true],...(current.kind==='project'&&current.canRun?[['실행 설정',()=>showTargets({includeEntry:true})]]:[]),['프로젝트 도구',()=>toggleNav()],['프로젝트 브라우저',()=>{const started=view.performanceEnabled?performance.now():null,w=browser();if(started!==null)observeBrowserReady(w,'browser-open-ready',started);}],['팩 관리',()=>showPackInventory()],...(current.canRun&&!document.body.classList.contains('is-mobile-editor')?[['실행 화면 열기',()=>showRun()]]:[])]:[['이름 변경',()=>work(()=>showProjectInformation(p.id,{focusTitle:true}))],...(escapeAnchor&&current.homeProjectIconSupported?[['아이콘 변경',()=>work(()=>editHomeProjectIcon(p,escapeAnchor))]]:[])]), ...(current.projectId?[['폴더 열기',()=>unsupported('폴더 열기','현재 호스트는 폴더 표시를 지원하지 않습니다.')],['프로젝트 나가기',()=>work(()=>leaveActiveProject(),'프로젝트 숨김 · 작업 유지')],['프로젝트 완전 종료',()=>closeActiveProject()]]:[['목록에서 삭제',()=>modal('프로젝트를 목록에서 삭제할까요?',`<p>${esc(p.title)}을 목록에서 제거합니다. 프로젝트 파일과 진행 중인 작업은 유지됩니다.</p><div class="actions"><button id="remove-project" class="danger secondary">목록에서 삭제</button></div>`,(r,close)=>{$('#remove-project',r).onclick=()=>work(async()=>{await view.call('removeListing',{id:p.id});close();},'목록에서 제거됨');})]])],{escapeAnchor,canAct});}

let ownedProjectWindow=null,projectWindowFlight=null,projectWindowMenu=null;
function retireProjectWindow(){
 projectWindowMenu?._close();projectWindowMenu=null;
 projectWindowFlight?.abort();projectWindowFlight=null;
 ownedProjectWindow?.close();ownedProjectWindow=null;
}
function projectWindowScope(anchor){
 const project=current?.projectId,activation=view.scope?.projectActivation,generation=view.generation;
 return {activation,alive:()=>!!project&&!!activation&&anchor.isConnected&&page==='work'&&
  current.projectId===project&&view.generation===generation&&view.scope?.projectActivation===activation};
}
async function observeProjectWindow(endpoint,input,alive,signal){
 for(let attempt=0;alive()&&!signal?.aborted;attempt++){
  try{return await view.observe(endpoint,input,signal);}
  catch(error){
   if(error.message!=='busy'||attempt===3)throw error;
   await new Promise(resolve=>setTimeout(resolve,35));
  }
 }
 return null;
}
async function loadProjectWindowMenu(menu,anchor){
 const {activation,alive}=projectWindowScope(anchor);
 if(!menu||!alive())return;
 projectWindowMenu=menu;
 const opened=ownedProjectWindow;
 try{
  const result=await observeProjectWindow('listProjectWindows',{},()=>alive()&&menu.isConnected);
  if(!alive()||projectWindowMenu!==menu||!menu.isConnected||result?.status!=='available'||
     result.projectActivation!==activation)return;
  if(opened&&ownedProjectWindow===opened&&!result.windows.some(row=>row.id===opened.id))opened.close();
  if(!result.windows.length)return;
  const close=menu.querySelector('[data-mobile-popup-close]');
  for(const {id,title} of result.windows){
   const item=button(title,()=>{if(menu._canAct&&!menu._canAct())return;menu._close();void openProjectOwnedWindow(id,anchor);});
   item.dataset.projectOwnedWindow=id;menu.insertBefore(item,close);menu._updateAdmission?.();
  }
  menu.style.maxHeight=Math.max(1,innerHeight-16)+'px';
  menu.style.overflowY='auto';
  menu.style.top=Math.max(8,Math.min(parseFloat(menu.style.top),innerHeight-menu.offsetHeight-8))+'px';
 }catch{/* The existing project menu remains available. */}
}
function projectViewContent(row,card){
 const value=card?document.createElement('dl'):document.createElement('table');
 value.dataset.projectWindowRenderer=card?'card':'table';
 value.setAttribute('aria-label',row.title);
 value.style.overflowWrap='anywhere';
 if(card){
  const label=document.createElement('dt'),text=document.createElement('dd');
  label.textContent=row.field;text.textContent=row.value;value.append(label,text);
 }else{
  const label=value.createTHead().insertRow().appendChild(document.createElement('th'));
  label.scope='col';label.textContent=row.field;
  value.createTBody().insertRow().insertCell().textContent=row.value;
 }
 return value;
}
async function showProjectMainView(workspace){
 const {activation,alive}=projectWindowScope(workspace);
 try{
  const result=await observeProjectWindow('readProjectMainView',{},alive);
  if(!alive()||result?.status!=='available'||result.projectActivation!==activation)return;
  const row=result.window;
  if(!['element-view-card','element-view-table'].includes(row?.renderer))return;
  const surface=document.createElement('section'),title=document.createElement('h2');
  surface.dataset.projectMainView=row.id;
  title.textContent=row.title;
  surface.append(title,projectViewContent(row,row.renderer==='element-view-card'));
  workspace.prepend(surface);
 }catch{/* Keep the standard workspace if the confirmed declaration is unavailable. */}
}
function recipeViewContent(recipe){
 const content=document.createElement('div');
 content.dataset.projectWindowRenderer='recipe';
 function group(title,rows){
  const section=document.createElement('section'),heading=document.createElement('h3'),list=document.createElement('ul');
  heading.textContent=title;
  for(const row of rows){
   const item=document.createElement('li');
   item.textContent=row.id+' × '+row.count;
   list.append(item);
  }
  section.append(heading,list);
  content.append(section);
 }
 group('재료',recipe.ingredients);
 group('결과',[recipe.output]);
 return content;
}
function recipeQuantityEditor(w,schema,session){
 const id=schema.id,scope=w.elementScope,{activation,generation}=session;
 const alive=()=>current.projectId===scope&&view.generation===generation&&view.scope?.projectActivation===activation&&current.draft?.id===id&&
  windows.get('schema')===w&&w.recipeSession===session&&!w.el.hidden;
 const valid=count=>Number.isInteger(count)&&count>=1&&count<=100;
 let ingredients;
 try{ingredients=JSON.parse(schema.values?.ingredients);}catch{return;}
 const output=schema.values?.output,outputCount=schema.values?.outputCount;
 if(schema.values?.concept!=='recipe'||!ingredients||Array.isArray(ingredients)||typeof ingredients!=='object'||
    typeof output!=='string'||!valid(outputCount))return;
 const rows=Object.entries(ingredients);
 const sameReferences=recipe=>recipe?.output?.id===output&&recipe.ingredients.length===rows.length&&
  recipe.ingredients.every(row=>Object.hasOwn(ingredients,row.id));
 if(!sameReferences(session.recipe)||!rows.every(([,count])=>valid(count)))return;
 const section=document.createElement('section');
 section.dataset.recipeQuantities='';
 function group(title,field,values){
  const form=document.createElement('form'),heading=document.createElement('h3');
  heading.textContent=title;
  form.append(heading);
  const baseline=JSON.stringify(values);
  const previous=session.pending.get(field);
  const inputs=values.map(([resource,count],index)=>{
   const label=document.createElement('label'),input=document.createElement('input');
   input.type='number';
   input.dataset.operation='';
   input.disabled=busy;
   input.min='1';
   input.max='100';
   input.step='1';
   input.required=true;
   input.value=previous?.baseline===baseline?previous.values[index]:count;
   label.textContent=resource+' 수량 ';
   label.append(input);
   form.append(label,document.createElement('br'));
   return input;
  });
  form.oninput=()=>{
   if(inputs.every((input,index)=>input.valueAsNumber===values[index][1]))session.pending.delete(field);
   else session.pending.set(field,{baseline,values:inputs.map(input=>input.value)});
   elementEditors.controls(busy);
  };
  const apply=button(title+' 수량을 초안에 적용');
  apply.type='submit';
  apply.dataset.operation='';
  form.append(apply);
  form.onsubmit=async event=>{
   event.preventDefault();
   const counts=inputs.map(input=>input.valueAsNumber);
   if(!counts.every(valid)||counts.every((count,index)=>count===values[index][1]))return;
   while(busy)await whenIdle();
   if(!alive())return;
   work(async()=>{
    const registered=await observeProjectWindow('readProjectWindow',{id:session.view},alive);
    const recipe=registered?.window?.recipe;
    if(!alive()||dirty||registered?.status!=='available'||registered.projectActivation!==activation||
       registered.window.editId!==id||!sameReferences(recipe))
     throw Error('현재 프로젝트에서 이 레시피 편집기를 다시 열어 주세요.');
    const value=field==='ingredients'?JSON.stringify(Object.fromEntries(values.map(([resource],index)=>[resource,counts[index]]))):counts[0];
    await view.call('editMetadata',{id,field,valueJson:JSON.stringify(value),revision:schema.revision,hash:schema.textHash});
    session.pending.delete(field);
    await readCurrentView('schema',{id},alive);
    if(alive())elementEditors.show(current.schema);
   },title+' 수량을 초안에 적용했습니다.');
  };
  section.append(form);
 }
 group('재료','ingredients',rows);
 group('결과','outputCount',[[output,outputCount]]);
 w.body.querySelector('.window-content').prepend(section);
}
async function openProjectOwnedWindow(id,anchor){
 const {activation,alive}=projectWindowScope(anchor);
 if(!alive())return;
 retireProjectWindow();
 const request=new AbortController();
 projectWindowFlight=request;
 try{
  const result=await observeProjectWindow('readProjectWindow',{id},alive,request.signal);
  if(!alive()||projectWindowFlight!==request)return;
  const row=result.window;
  if(result.status!=='available'||result.projectActivation!==activation||row?.id!==id||
     !['element-view-card','element-view-table','element-view-recipe'].includes(row.renderer))throw Error('project_window_unavailable');
  const card=row.renderer==='element-view-card';
  modal(row.title,'<div class="window-content" data-project-owned-window-body><p class="small">읽기 전용</p></div>',(root,close)=>{
   const body=root.querySelector('[data-project-owned-window-body]');
   const value=row.renderer==='element-view-recipe'?recipeViewContent(row.recipe):projectViewContent(row,card);
   body.append(value);
   const opened={id,close,alive};
   ownedProjectWindow=opened;
   root._ownedCleanup=()=>{if(ownedProjectWindow===opened)ownedProjectWindow=null;};
   if(row.renderer==='element-view-recipe'&&row.editId){
    const edit=button('레시피 편집기 열기',async()=>{
     const canNavigate=()=>alive()&&ownedProjectWindow===opened&&edit.isConnected;
     if(!canNavigate())return;
     if(await act('select',{id:row.editId,recipeView:id},{alive:canNavigate,recipe:row.recipe})===true&&canNavigate())close();
    });
    edit.dataset.openRecipeEditor='';
    body.append(edit);
   }
  },{presentation:'floating'});
 }catch{
  if(alive()&&projectWindowFlight===request)toast('현재 프로젝트에서 이 창을 열 수 없어요.');
 }finally{if(projectWindowFlight===request)projectWindowFlight=null;}
}

async function flushProjectChatDraft(){
 const scope=current.projectId,generation=view.generation;
 if(!scope)return;
 const owns=()=>current.projectId===scope&&view.generation===generation;
 const chat=$('#chat-input');
 if(chat){
  const value=chat.value,baseline=current.chatDraft;
  if(value===baseline)return;
  // Browser status reads can advance the transport revision before the draft write is admitted.
  for(let attempt=0;attempt<3;attempt++){
   await view.update();
   if(!owns()||$('#chat-input')!==chat||chat.value!==value)throw Error('프로젝트 대화 입력이 바뀌었습니다. 입력을 확인한 뒤 다시 시도해 주세요.');
   if(current.chatDraft!==baseline)throw Error('저장된 프로젝트 대화 초안이 바뀌었습니다. 현재 입력은 유지됩니다.');
   try{await view.call('chatDraft',{value});}
   catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;continue;}
   if(!owns()||$('#chat-input')!==chat||chat.value!==value)throw Error('프로젝트 대화 입력이 바뀌었습니다. 입력을 확인한 뒤 다시 시도해 주세요.');
   return;
  }
 }
}
let lastLogicReturnRequest=0,logicReturning=false;
function logicReturnBlocker(){
 const state=view.state;
 if(!state?.startupLogic)return '논리 코드를 연 원래 프로젝트에서만 GTK로 돌아갈 수 있습니다.';
 if(busy||actualWorkspace.loading)return '진행 중인 편집 또는 저장이 끝난 뒤 다시 요청하세요.';
 const review=windows.get('review');
 if(review&&!review.el.hidden)return '열린 검토를 확정하거나 취소한 뒤 다시 요청하세요.';
 const prefix=state.projectId+'|';
 if(dirty||[schemaInputs,declarationInputs,viewInputs,conflictInputs,blueprintInputs].some(map=>[...map.keys()].some(key=>key.startsWith(prefix))))
  return '미적용 입력을 저장하거나 취소한 뒤 다시 요청하세요.';
 if(runWindowsUI.active||state.hasActiveBuilds||state.aiState==='running'||
    state.workers?.some(row=>['running','dispatching'].includes(row.status))||['building','running'].includes(state.executionState))
  return '실행 또는 작업이 끝난 뒤 다시 요청하세요.';
 return '';
}
function offerLogicReturn(){
 const request=view.state?.logicReturnRequest;
 if(!request||request===lastLogicReturnRequest||logicReturning)return;
 lastLogicReturnRequest=request;
 if($('[data-logic-return-confirm]'))return;
 const blocked=logicReturnBlocker();
 if(blocked||$('#overlays .modal,.participant-expanded-card.modal')){
  toast(blocked||'열린 대화 상자를 마친 뒤 다시 요청하세요.');return;
 }
 const generation=view.generation,scope=view.scope.projectActivation;
 const owns=()=>view.generation===generation&&view.scope.projectActivation===scope&&view.state?.logicReturnRequest===request&&!!view.state?.startupLogic;
 modal('GTK 작업공간으로 돌아가기',`<p>${esc(current.title)} · 편집 상태와 미전송 채팅을 유지합니다.</p><p role="status" data-logic-return-status></p><div class="actions"><button data-logic-return-cancel>계속 편집</button><button class="primary" data-logic-return-confirm>GTK로 돌아가기</button></div>`,(root,close)=>{
  const confirm=$('[data-logic-return-confirm]',root),cancel=$('[data-logic-return-cancel]',root),dismiss=$('[data-close]',root),status=$('[data-logic-return-status]',root);
  const keyboard=root.onkeydown;
  root.onkeydown=event=>{if(event.key==='Escape'&&confirm.disabled){event.stopPropagation();return;}keyboard(event);};
  cancel.onclick=close;
  confirm.onclick=async()=>{
   const blocked=logicReturnBlocker();
   if(blocked||!owns()){status.textContent=blocked||'복귀 요청이 바뀌었습니다. 세션 창에서 다시 요청하세요.';return;}
   confirm.disabled=cancel.disabled=dismiss.disabled=true;status.textContent='편집 상태를 보존하는 중…';
   const accepted=await work(async()=>{
    if(!owns())throw Error('복귀 요청이 바뀌었습니다.');
    await resourcePreviews.flushDrafts();
    await actualWorkspace.flush();
    await flushProjectChatDraft();
    if(!owns())throw Error('복귀 요청이 바뀌었습니다.');
    const result=await view.transient('returnToGtk',{request});
    if(!result?.accepted)throw Error('현재 프로젝트에서 복귀할 수 없습니다.');
    logicReturning=true;status.textContent='원래 GTK 작업공간을 여는 중…';
    return true;
   },'',{flushWorkspace:false});
   if(!accepted){status.textContent='아직 복귀하지 못했습니다. 편집을 계속하거나 다시 시도하세요.';confirm.disabled=cancel.disabled=dismiss.disabled=false;}
  };
  cancel.focus();
 });
}
async function leaveActiveProject(){
 const scope=current.projectId,generation=view.generation;if(!scope)return;
 const owns=()=>current.projectId===scope&&view.generation===generation;
 await resourcePreviews.flushDrafts();
 if(!owns())throw Error('숨길 프로젝트 범위가 바뀌었습니다.');
 await flushProjectChatDraft();
 await actualWorkspace.flush();
 // A rejected transport revision executed no navigation. Never retry source or AI commands.
 for(let attempt=0;attempt<3;attempt++){
  await view.update();if(!owns())throw Error('숨길 프로젝트 범위가 바뀌었습니다.');
  try{await view.call('leaveProject',{});await recover();return;}
  catch(error){if(error.message==='stale_revision'&&attempt<2)continue;if(['scope_changed','view_closed'].includes(error.message)){await recover();if(!current.projectId)return;}throw error;}
 }
}
function editConnectionSettings(id){return openConnectionSettings(id);}

const connectionInputs=new Map();
const connectionTitle=connection=>connection?.title||(current?.connections||[]).find(row=>row.id===connection?.id||row.id===connection?.connection)?.title||connection?.id||'AI 연결';
function schemaValueText(row){if(['reference','function'].includes(row.inputKind))return row.reference||'';if(row.state==='unset'||row.valueJson==='null')return '';if(typeof row.valueJson==='string')return row.inputKind==='text'?String(JSON.parse(row.valueJson)??''):row.valueJson;return String(row.value??'');}
function schemaValueInput(row,text){const input=document.createElement(['list','group'].includes(row.inputKind)?'textarea':'input');if(input.tagName==='TEXTAREA'){input.rows=3;input.spellcheck=false;}else input.type=row.inputKind==='boolean'?'checkbox':'text';if(row.inputKind==='number')input.inputMode='decimal';input.value=text??schemaValueText(row);if(input.type==='checkbox')input.checked=input.value==='true';input.setAttribute('aria-label',row.name);return input;}
function schemaValue(input,row){if(row.inputKind==='number'&&(input.value.trim()===''||!Number.isFinite(Number(input.value))))throw Error('유효한 숫자를 입력하세요. 입력은 유지됩니다.');return input.type==='checkbox'?input.checked:row.inputKind==='number'?Number(input.value):['reference','function'].includes(row.inputKind)?{$ref:input.value}:input.value;}
function schemaValueJson(input,row){if(['list','group'].includes(row.inputKind)){const raw=input.value.trim();let parsed;try{parsed=JSON.parse(raw);}catch{throw Error('유효한 JSON 배열 또는 객체를 입력하세요. 입력은 유지됩니다.');}if(row.inputKind==='list'?!Array.isArray(parsed):parsed===null||Array.isArray(parsed)||typeof parsed!=='object')throw Error(row.inputKind==='list'?'JSON 배열이 필요합니다.':'JSON 객체가 필요합니다.');return raw;}if(input.type==='checkbox')return JSON.stringify(input.checked);if(row.inputKind==='number'){const raw=input.value.trim();if(!/^-?(?:0|[1-9]\d*)(?:\.\d+)?(?:[eE][+-]?\d+)?$/.test(raw))throw Error('유효한 JSON 숫자를 입력하세요. 입력은 유지됩니다.');return raw;}return JSON.stringify(['reference','function'].includes(row.inputKind)?{$ref:input.value}:input.value);}

function connectionAction(action,message,options={}){return work(action,message,{...options,flushWorkspace:false});}
function renderInstallationGuide(root,guide,rediscover,presentation={}){
 if(!guide)return;const box=$('[data-install-guide]',root);if(!box)return;
 box.innerHTML='<summary>'+esc(guide.title)+'</summary><p>이 컴퓨터에서 Confectory가 사용할 AI를 준비하는 안내예요. 기존 설치와 계정 정보는 그대로 유지하세요.</p><details data-manual-steps><summary>직접 준비하는 방법</summary><ol>'+guide.steps.map(step=>'<li>'+esc(step)+'</li>').join('')+'</ol></details><p><a data-install-download target="_blank" rel="noopener noreferrer">이 컴퓨터용 공식 준비 파일 받기</a> · <a href="'+esc(guide.documentation)+'" target="_blank" rel="noopener noreferrer">공식 준비 방법 보기</a></p><button data-operation data-guide-rescan>준비 후 다시 찾기</button><details data-installation-details '+(presentation.detailsOpen?'open':'')+'><summary>다른 컴퓨터용 파일과 자세한 안내</summary><p>현재 지원 확인 버전: <span data-supported-version>'+esc(guide.supportedVersions.join(', '))+'</span> (사전 배포 버전)</p><label>대상 컴퓨터 <select data-install-target>'+guide.targets.map(target=>'<option value="'+esc(target.id)+'">'+esc(target.label)+'</option>').join('')+'</select></label><p data-install-asset></p><p>새 준비 파일을 놓으면 자동으로 찾는 폴더: <code data-install-directory></code>. 기존 폴더가 아닌 새 빈 폴더를 사용하세요. 받은 파일의 새 사본 이름은 Windows에서 codex.exe, 다른 컴퓨터에서는 codex로 지정할 수 있어요.</p><p>설치 폴더를 로그인 정보 위치로 지정하지 마세요. 기존 CODEX_HOME 또는 사용자 .codex는 별도로 선택하고 그대로 유지하세요.</p><p>확인된 npm 패키지: <a href="'+esc(guide.packageSource)+'" target="_blank" rel="noopener noreferrer">'+esc(guide.package)+'</a>. 이 방법에는 Node.js와 npm이 필요하며 기존 전역 설치나 관리 폴더를 업데이트하지 마세요.</p><p>'+guide.knownVersions.map(row=>esc(row.version)+': '+esc(row.reason)).join('<br>')+'</p></details>';
 const target=$('[data-install-target]',box);target.value=guide.targets.some(row=>row.id===presentation.target)?presentation.target:guide.defaultTarget;const refresh=()=>{const selected=guide.targets.find(row=>row.id===target.value),link=$('[data-install-download]',box);if(selected){link.href=selected.url;link.textContent=selected.id===guide.defaultTarget?'이 컴퓨터용 공식 준비 파일 받기':selected.label+' 공식 준비 파일 받기';$('[data-install-asset]',box).textContent=selected.asset;$('[data-install-directory]',box).textContent=selected.directory;}else{link.href=guide.documentation;link.textContent='공식 준비 방법 보기';}};target.onchange=refresh;refresh();$('[data-guide-rescan]',box).onclick=rediscover;
}
// A stored configuration is not evidence that this person has connected an account.
// Keep automatic readiness, preparation and explicitly attempted login failures distinct.
function codexLoginPresentation(savedFlow,agent,readinessAttempted=false){
 const knownAccount=/^[a-f0-9]{64}$/.test(agent?.accountIdentity?.fingerprint||''),status=agent?.readiness;
 const registeredFlow=!!status&&['idle','cancelled','ready'].includes(savedFlow.state);
 let flow={...savedFlow};
 if(registeredFlow){
  if(!knownAccount)flow={state:'idle',message:'로그인해 사용할 계정을 확인하고 연결해 주세요.'};
  else flow={state:['ready','offline'].includes(status.state)?'ready':status.state==='checking'?'checking':'connection-blocked',message:status.message,model:agent.model,accountIdentity:agent.accountIdentity,code:status.code,retryable:!['unverified','account-mismatch'].includes(status.state),canLogin:['auth-required','account-mismatch','unverified'].includes(status.state),failureAction:'connection',readinessAttempted,diagnostics:['ready','offline','checking'].includes(status.state)?null:{code:status.code}};
 }
 if(flow.state==='failed'&&(!flow.failureAction||flow.failureAction==='setup')){
  flow.state='preparation-blocked';flow.message=(flow.loginAttempted===false?'로그인은 아직 시작하지 않았어요. ':'연결 준비를 확인해 주세요. ')+(flow.message||'Codex 연결 준비를 확인해 주세요.');
 }else if(flow.state==='failed'&&flow.failureAction==='connection'&&flow.loginCompleted){
  flow.message='로그인 절차는 끝났어요. '+(flow.message||'연결 준비를 확인해 주세요.');
 }
 return {flow,knownAccount,registeredFlow};
}
let connectionDialogCleanup=Promise.resolve();
function openConnectionSettings(preferred,{intro=null}={}){if($('[data-connection-dialog]'))return;
 modal('Agent 추가','<form class="agent-connect-form"><div data-connection-picker class="agent-provider-list" role="group" aria-label="Agent 선택"></div><div class="agent-connection-fields" data-connection-form></div></form><div data-connection-error role="status" hidden></div><div class="actions"><button data-connection-cancel>닫기</button></div>',(root,close)=>{
 root.dataset.connectionDialog='true';root.querySelector('form').onsubmit=e=>e.preventDefault();root.classList.add('agent-connect-modal');$('[data-connection-picker]',root).classList.add('agent-provider-list');let selected=null,flowStamp=null,browserRecord=null,closed=false,closing=false,needsCleanup=false,actionInFlight=Promise.resolve(),lastFailure=null,codexReadinessAttempted=false,introFinishPending=false,introNavigationCancelled=false,retirement=Promise.resolve(false);const project=current.projectId,generation=view.generation;
 const selectedSetup=()=>{const setup=current.connectionSetup;return root.isConnected&&selected&&setup?.connection===selected.id?setup:null;};
 const alive=()=>!closed&&!closing&&root.isConnected&&view.active&&view.generation===generation&&current.projectId===project;
 const showFailure=()=>{if(!alive()||!current.operationError)return;const box=$('[data-connection-error]',root),error=current.operationError;const codex=selected?.id==='Confectory.Agent.Codex::Connection';box.hidden=false;box.dataset.code=error.code;const detail=error.code==='connection_settings_invalid'&&error.mode==='new'?'설치된 Agent 팩에서 첫 설정 화면을 만들지 못했습니다. 사전 Agent 등록이나 이전 연결 설정은 필요하지 않습니다. 팩 선언과 스키마를 확인한 뒤 다시 시도하세요.':operationFailures[error.code]||'연결 설정을 열 수 없습니다. 입력은 유지됩니다.';
 box.textContent=(codex?'Codex 연결 화면을 열지 못했어요. ':'')+detail+' ['+error.code+' / '+error.stage+(error.cause?' / '+error.cause:'')+']'+(error.namespaceDiagnostic?' 누락된 네임스페이스: '+error.namespaceDiagnostic.missingNamespace+(error.namespaceDiagnostic.ownerNamespace?' · 참조 팩: '+error.namespaceDiagnostic.ownerNamespace:'')+(error.namespaceDiagnostic.reference?' · 참조: '+error.namespaceDiagnostic.reference:''):'');const retry=document.createElement('button');retry.textContent=codex?'연결 화면 다시 열기':'설정 다시 읽기';retry.onclick=()=>{if(lastFailure?.connection===selected?.id)run(lastFailure.action,lastFailure.message);};box.append(retry);};
 const run=(action,message,options={})=>{if(!alive())return Promise.resolve(false);const cleanup=connectionDialogCleanup,result=connectionAction(async()=>{await cleanup;if(!alive())return false;$('[data-connection-error]',root).hidden=true;return action();},message,options);actionInFlight=Promise.resolve(result);actionInFlight.then(result=>{if(result===false){lastFailure={action,message,connection:selected?.id};showFailure();}});return actionInFlight;};
 const applyInputs=async()=>{if(!selected)return;const schema=current.connectionSetup?.schema;if(current.connectionSetup?.connection!==selected.id||!schema)throw Error('연결 설정 대상이 바뀌었습니다.');for(const row of schema.rows){const key=selected.id+'|'+JSON.stringify(row.path),pending=connectionInputs.get(key);if(!pending)continue;const input=schemaValueInput(row,pending.text);await view.call('editConnectionSetup',{connection:selected.id,path:row.path,value:schemaValue(input,row),revision:current.connectionSetup.schema.revision});connectionInputs.delete(key);}};
 const rediscover=()=>run(async()=>{await view.call('discoverConnection',{connection:selected.id});render();},'기존 AI를 다시 찾았어요. 입력과 설정은 유지돼요.');
 const jobCall=async(endpoint,payload)=>{for(let attempt=0;attempt<3;attempt++){await view.update();try{return await view.call(endpoint,payload);}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}};
 const planJob=async(login)=>{await applyInputs();await view.call('saveConnectionSetup',{connection:selected.id});await jobCall(login?'prepareLogin':'prepareInstallation',{connection:selected.id});render();};
 const prepare=async(catalogue)=>{await applyInputs();await view.call('saveConnectionSetup',{connection:selected.id});const setup=current.connectionSetup,field=name=>setup.schema.rows.find(row=>row.name===name)?.value,local=setup.installationGuide&&field('connectionMethod')==='local-cli';if(local&&(!field('executable')||field('executable')==='codex'))await jobCall('prepareInstallation',{connection:selected.id});else if(local&&!field('managedHome'))await jobCall('prepareLogin',{connection:selected.id});else await view.call(catalogue?'prepareConnectionCatalogue':'attemptConnectionSetup',{connection:selected.id});render();};
 const renderOutcome=()=>{
  const setup=selectedSetup(),result=$('[data-connection-result]',root);if(!result||!setup)return;const outcome=setup.outcome;if(!outcome){result.replaceChildren();delete result.dataset.snapshot;delete result.dataset.connectionOutcome;return;}const stamp=JSON.stringify(outcome);if(result.dataset.snapshot===stamp)return;result.dataset.snapshot=stamp;result.dataset.connectionOutcome=outcome.state;result.dataset.connectionCode=outcome.code||'';
  const guide=setup.installationGuide,friendly=guide&&(guide.states[outcome.code]||guide.states[outcome.state]||guide.states.default);result.innerHTML=(friendly?'<p><strong>'+esc(friendly.summary)+'</strong></p><p>'+esc(friendly.next)+'</p><details data-connection-diagnostics><summary>자세한 확인 결과</summary>':'')+'<p><strong>'+esc(outcome.message)+'</strong></p>'+(outcome.reason?'<p>'+esc(outcome.reason)+'</p>':'')+(outcome.detail?'<p>확인되지 않은 제한: '+esc(outcome.detail)+'</p>':'')+(outcome.version?'<p>확인한 버전: '+esc(outcome.version)+'</p>':'')+(outcome.diagnostics?.checks||[]).map(check=>'<p>'+esc(check.label)+': '+esc(check.status)+'</p>').join('')+'<p class="small">계정 인증: '+(outcome.accountMetadataVerified?'기존 로그인 메타데이터 확인 · 서비스 인증 미확인':outcome.authenticated?'공식 계정 조회 확인':'미확인')+' · 모델 요청: 수행하지 않음</p>'+(friendly?'</details>':'');if(guide&&['provider-version-unverified','provider-protocol-unsupported','preflight_start_failed'].includes(outcome.code))$('[data-install-guide]',root).open=true;
  if(outcome.preflightRequirements?.length&&outcome.state!=='verified'&&outcome.state!=='checking'){
   result.insertAdjacentHTML('beforeend','<h4>'+(guide?'준비 확인에 동의해주세요':'사전 확인 동의 · 실제 요청 승인은 별도')+'</h4>'+(guide?'<p>'+esc(guide.consentNote)+'</p>':'')+outcome.preflightRequirements.map(row=>'<label class="check"><input type="checkbox" data-check-consent="'+esc(row.id)+'"> '+esc(guide?.consentLabels[row.id]||row.label)+'</label>').join('')+'<button data-operation data-connection-check-start>'+(guide?'준비 확인 시작':'사전 확인 시작')+'</button>');
   $('[data-connection-check-start]',root).onclick=()=>run(async()=>{if(connectionInputs.size&&[...connectionInputs.keys()].some(key=>key.startsWith(selected.id+'|')))throw Error('준비 정보가 바뀌었어요. 준비 확인을 다시 눌러주세요.');const approvals=Object.fromEntries($$('[data-check-consent]',root).map(input=>[input.dataset.checkConsent,input.checked]));if(Object.values(approvals).some(value=>!value))throw Error('아래 항목에 동의한 뒤 준비 확인 시작을 눌러주세요.');await view.call('startConnectionCheck',{connection:selected.id,token:outcome.token,approvals});renderOutcome();},'사전 확인 시작 · 문맥 전송·모델 요청 없음');
  }
  if(outcome.models){result.insertAdjacentHTML('beforeend','<div class="field"><label>공식 조회 모델</label><select data-catalogue-model aria-label="공식 조회 모델"><option value="">모델을 선택하세요.</option>'+outcome.models.map(row=>'<option value="'+esc(row.model)+'">'+esc(row.title||row.model)+'</option>').join('')+'</select></div><button data-operation data-catalogue-select>이 모델로 계속</button>');const saved=setup.schema.rows.find(row=>row.name==='model')?.value;if(outcome.models.some(row=>row.model===saved))$('[data-catalogue-model]',root).value=saved;$('[data-catalogue-select]',root).onclick=()=>run(async()=>{const model=$('[data-catalogue-model]',root).value;if(!model)throw Error('공식 목록에서 모델을 선택하세요.');await applyInputs();await view.call('selectConnectionModel',{connection:selected.id,model});await view.call('saveConnectionSetup',{connection:selected.id});if(guide)await view.call('attemptConnectionSetup',{connection:selected.id});render();},'공식 모델 설정 저장됨 · 실행 검증과 요청 승인은 별도');}
  if(['checking','verified'].includes(outcome.state)){result.insertAdjacentHTML('beforeend','<button data-operation data-connection-check-cancel>준비 확인 취소</button>');$('[data-connection-check-cancel]',root).onclick=()=>run(async()=>{await view.call('cancelConnectionCheck',{connection:selected.id});renderOutcome();},'사전 확인 취소됨 · 요청 승인을 다시 준비하세요.');}
  controls();
 };

 const maybeFinishIntro=()=>{
  const id=selected?.id;if(current.codexOnboarding?.useConsent?.state!=='granted')return;if(introNavigationCancelled||introFinishPending||!intro?.active()||!alive()||!v508.startupUsable(id))return;
  introFinishPending=true;queueMicrotask(async()=>{
   if(introNavigationCancelled||!intro.active()||!alive()||selected?.id!==id||!v508.startupUsable(id)){introFinishPending=false;return;}
   try{if(await closeConnection(true)){if(!introNavigationCancelled&&intro.active()&&view.active&&view.generation===generation&&current.projectId===project)await intro.complete(id);else intro.cancel();}}
   catch(error){intro.cancel();toast(failureMessage(error));}
  });
 };
 const flowAction=(action,args={})=>{
  // Cancel can race a ready reply already produced by the server. The user's
  // navigation intent wins even when the completed registration is retained.
  if(action==='cancel')introNavigationCancelled=true;
  else if(['begin','retry','new-login','change-account','approve'].includes(action))introNavigationCancelled=false;
  return run(async()=>{await jobCall('codexOnboarding',{action,...args});render();},'');
 };
 const renderCodex=(body)=>{
  const agent=current.helperAgents?.agents?.find(a=>a.id===selected.id),{flow,knownAccount,registeredFlow}=codexLoginPresentation(current.codexOnboarding||{state:'idle'},agent,codexReadinessAttempted),stamp=JSON.stringify([flow,agent,current.codexOnboarding?.useConsent]);if(flowStamp===stamp&&body.querySelector('[data-codex-onboarding]'))return;flowStamp=stamp;
  const useConsent=current.codexOnboarding?.useConsent;const identity=flow.accountIdentity||agent?.accountIdentity,accountName=identity?.email||'이메일 정보가 없는 계정',pending=['probing','installing','inspecting','waiting-login','checking','cancelling','switching-login'].includes(flow.state);
  body.innerHTML='<section data-codex-onboarding data-step="'+esc(flow.state)+'"><h3>Codex</h3><div data-cli-stage></div></section>';
  const area=$('[data-cli-stage]',body);const text=document.createElement('p');text.setAttribute('role','status');text.textContent=flow.state==='ready'&&useConsent?.state==='consent-required'?'연결 확인을 마쳤어요. 동의하면 Agent 등록을 완료합니다.':flow.message||'Codex로 로그인하면 Confectory 안에서 Helper와 대화할 수 있어요.';area.append(text);
  const button=(label,action,primary=true,attr='')=>{const b=document.createElement('button');b.type='button';b.dataset.operation='cli';if(primary)b.className='primary';if(attr)b.setAttribute(attr,'');b.textContent=label;b.onclick=action;area.append(b);return b;};
  const begin=()=>flowAction('begin',{approved:true});
  const reconnect=()=>{codexReadinessAttempted=true;return run(async()=>{await view.call('helperGlobal',{action:'retry-readiness',agent:selected.id,approved:true});render();},'');};
  if(['idle','cancelled'].includes(flow.state)){
   area.insertAdjacentHTML('beforeend','<p class="small">Codex를 실행해 계정·모델과 연결 준비를 확인합니다. 대화 내용은 전송하지 않아요.</p>');
   if(agent)area.insertAdjacentHTML('beforeend','<p>'+esc(knownAccount&&agent.state==='offline'?'연결 해제됨 · Helper와 설정은 보관됩니다.':knownAccount?'저장된 연결 설정이 있습니다.':'연결 설정은 보관되어 있어요. 로그인으로 계정을 확인하세요.')+'</p>'+(knownAccount?'<p>'+esc(accountName)+'</p>':''));
   button(knownAccount&&agent?.state==='offline'?'다시 연결':'로그인',begin,true,'data-cli-login');
  }else if(flow.state==='consent'){
   area.insertAdjacentHTML('beforeend','<p class="small">'+(flow.kind==='install'?'공식 OpenAI 배포 파일 다운로드, 별도 공간 저장과 실행 확인에 동의합니다.':flow.loginMethod==='device'?'기기 코드 방식으로 전환합니다. 계정에서 이 방식이 허용되어 있어야 할 수 있습니다. 새 로그인 공간을 사용합니다.':'기본 브라우저에서 공식 Codex 로그인으로 진행합니다. 새 로그인 공간을 사용하고 완료 후 연결을 확인합니다.')+'</p>');
   button(flow.kind==='install'?'동의하고 설치':'동의하고 로그인',()=>flowAction('approve',{token:flow.token}),true,'data-cli-consent');
  }else if(flow.state==='waiting-login'){
   const device=flow.loginMethod==='device',handle=flow.openHandle;
   const alternate=()=>flowAction(device?'browser-login':'device-login',{token:handle});
   if(flow.verificationUrl&&handle){
    if(browserRecord?.handle!==handle)browserRecord={handle,state:'idle'};
    const open=async()=>{if(browserRecord?.handle!==handle||browserRecord.state==='opening'||!alive())return;browserRecord.state='opening';try{const reply=globalThis.confectoryWebUI?.openCodexLogin?await globalThis.confectoryWebUI.openCodexLogin(handle):{ok:Boolean(window.open(flow.verificationUrl,'_blank','noopener'))};if(browserRecord?.handle===handle)browserRecord.state=reply?.ok===true?'opened':'failed';}catch{if(browserRecord?.handle===handle)browserRecord.state='failed';}if(alive()&&current.codexOnboarding?.openHandle===handle){flowStamp=null;render();}};
    const link=document.createElement('a');link.href=flow.verificationUrl;link.target='_blank';link.rel='noopener noreferrer';link.textContent=device?'공식 로그인 페이지 열기':browserRecord.state==='opened'?'브라우저 다시 열기':'브라우저 열기';link.setAttribute('data-cli-official-login','');if(globalThis.confectoryWebUI?.openCodexLogin)link.onclick=e=>{e.preventDefault();void open();};area.append(link);
    if(device){const code=document.createElement('p');code.textContent=flow.userCode||'';code.setAttribute('data-cli-code','');area.append(code);}
    else{
     if(browserRecord.state==='failed'){const error=document.createElement('p');error.setAttribute('data-cli-browser-error','');error.setAttribute('role','status');error.textContent='브라우저를 열지 못했어요. 위 링크로 다시 열거나 기기 코드 방식으로 전환할 수 있어요.';area.append(error);}
     const help=document.createElement('details');help.setAttribute('data-cli-login-alternative','');help.innerHTML='<summary>브라우저 로그인이 어려운가요?</summary><p>기기 코드 방식으로 전환할 수 있어요. 진행 중인 브라우저 로그인은 취소됩니다.</p>';const choice=document.createElement('button');choice.type='button';choice.textContent='기기 코드로 로그인';choice.setAttribute('data-cli-device-login','');choice.onclick=alternate;help.append(choice);area.append(help);
     if(browserRecord.state==='idle'&&typeof globalThis.confectoryWebUI?.openCodexLogin==='function')queueMicrotask(()=>{if(alive()&&current.codexOnboarding?.openHandle===handle)void open();});
    }
    if(device)button('브라우저 로그인으로 전환',alternate,false,'data-cli-browser-login');
   }
  }else if(flow.state==='account-choice'){
   for(const [index,account] of (flow.accounts||[]).entries()){const label=account.identity.email||'계정 '+(index+1)+' · 이메일 정보 없음';button(label+(account.identity.planType?' · '+account.identity.planType:''),()=>flowAction('choose-account',{token:flow.token,account:account.id}),true,'data-cli-account');}
   button(knownAccount?'계정 변경':'로그인',()=>flowAction('new-login'),false,'data-cli-new-login');
  }else if(flow.state==='model-choice'){
   button('연결 준비 계속',()=>flowAction('retry',{approved:true}),true,'data-cli-retry');
  }else if(flow.state==='ready'){
   area.insertAdjacentHTML('beforeend','<p data-cli-account-name>'+esc(accountName)+'</p><p>'+esc(flow.model||'')+'</p><p class="small">계정 정보와 연결 준비 확인됨 · 실제 응답은 대화 요청 시 확인합니다.</p>');
   if(agent?.state==='offline'){area.insertAdjacentHTML('beforeend','<p>연결 해제됨 · Helper와 설정은 보관됩니다.</p>');button('다시 연결',begin,true,'data-cli-login');}
   else{
    if(useConsent?.state==='granted'){
     button('완료',()=>root._retireConnectionDialog(),true,'data-cli-done');
     button('대화 사용 해제',()=>run(async()=>{await jobCall('chatUse',{action:'revoke-agent',agent:selected.id});render();},'대화 사용을 해제했습니다. 이미 보낸 내용은 회수되지 않습니다.'),false,'data-agent-use-revoke');
    }else if(useConsent?.state==='consent-required'){
     area.insertAdjacentHTML('beforeend','<div data-agent-use-consent><p>이 Agent의 전역 Helper 대화·설정·이전 대화와 선택한 기억을 OpenAI로 보내요. 프로젝트는 배치할 때 선택한 문맥과 초안 도구만 추가하며, 최종 반영·실행·다른 프로젝트 접근은 허용하지 않아요.</p><p>선택한 Codex 실행 파일과 로그인 계정·설정·작업 저장소·임시 파일을 사용해요. 모델 호출과 재시도에 사용량·요금이 발생할 수 있으며 금액 상한은 보장되지 않아요.</p><p class="small">같은 범위의 대화에 계속 적용되며, Agent 설정에서 해제할 수 있어요.</p></div>');
     button('동의하고 연결 완료',()=>run(async()=>{await jobCall('chatUse',{action:'agent-accept',agent:selected.id,challenge:useConsent.challenge});render();},''),true,'data-agent-use-accept');
    }else area.insertAdjacentHTML('beforeend','<p role="status">대화 사용 범위를 확인하지 못했어요. 연결 상태를 다시 확인해 주세요.</p>');
    button('계정 변경',()=>flowAction('new-login'),false,'data-cli-change-account');if(agent)button('연결 해제',()=>run(async()=>{await view.call('helperGlobal',{action:'connection-state',agent:selected.id,offline:true});render();},''),false,'data-cli-offline');}
  }else if(['failed','preparation-blocked','connection-blocked'].includes(flow.state)){
   if(flow.installation?.state==='prepared')area.insertAdjacentHTML('beforeend','<p class="small" data-cli-installation-result>설치·버전 확인 완료 · 연결 준비 확인 실패</p>');
   if(flow.diagnostics){const details=document.createElement('details');details.setAttribute('data-cli-diagnostics','');const summary=document.createElement('summary');summary.textContent='오류 정보 · 문의할 때 이 내용만 전달하세요';const pre=document.createElement('pre');pre.className='consumer-output';pre.textContent=JSON.stringify(flow.diagnostics,null,2);details.append(summary,pre);area.append(details);}
   if(flow.retryable!==false){
    if(flow.state==='preparation-blocked'&&!knownAccount)button('로그인',flow.canLogin?()=>flowAction('new-login'):begin,true,'data-cli-login');
    else{const label=flow.failureAction==='login'?'로그인 다시 시도':flow.failureAction==='install'?'설치 다시 시도':flow.failureAction==='connection'?(registeredFlow&&!flow.readinessAttempted?'연결 확인':'연결 다시 확인'):'연결 준비 다시 확인';button(label,registeredFlow?reconnect:()=>flowAction('retry',{approved:true}),true,'data-cli-retry');}
   }if(flow.canSwitchLogin)button(flow.loginMethod==='device'?'브라우저 로그인으로 전환':'기기 코드로 로그인',()=>flowAction(flow.loginMethod==='device'?'browser-login':'device-login',{token:flow.switchHandle}),false,flow.loginMethod==='device'?'data-cli-browser-login':'data-cli-device-login');else if(flow.canLogin&&knownAccount)button('계정 변경',registeredFlow?()=>flowAction('change-account',{approved:true}):()=>flowAction('new-login'),false,'data-cli-new-login');
  }
  if(pending){if(Number.isFinite(flow.percent)){const progress=document.createElement('progress');progress.max=100;progress.value=flow.percent;area.append(progress);}button('취소',registeredFlow?()=>run(async()=>{await view.call('helperGlobal',{action:'cancel-readiness',agent:selected.id});render();},''):()=>flowAction('cancel'),false,'data-cli-stop');}
  controls();maybeFinishIntro();
 };
 let renderedRevision=null;
 const renderPreparation=()=>{
  const area=$('[data-connection-jobs]',root),setup=selectedSetup();if(!area||!setup)return;
  for(const [name,login] of [['preparation',false],['login',true]]){
   let box=$('[data-job="'+name+'"]',area);const status=setup[name];if(!status){box?.remove();continue;}
   if(!box){box=document.createElement('section');box.dataset.job=name;box.setAttribute('role','status');area.append(box);}const stamp=JSON.stringify(status);if(box.dataset.snapshot===stamp)continue;if(!login&&status.state==='preparing'&&box.dataset.jobState==='preparing'&&box.dataset.jobPhase===(status.phase||'')){box.dataset.snapshot=stamp;const progress=$('progress',box);if(progress&&Number.isFinite(status.percent))progress.value=status.percent;$('[data-job-message]',box).textContent=status.message||'준비 중이에요.';const bytes=$('[data-job-bytes]',box);if(bytes)bytes.textContent=status.receivedBytes?Math.round(status.receivedBytes/1024)+' KB 받음':'잠시 기다려주세요.';continue;}box.dataset.snapshot=stamp;box.dataset.jobState=status.state||'blocked';box.dataset.jobCode=status.code||'';box.dataset.jobPhase=status.phase||'';
   box.innerHTML='<h4>'+(login?'계정 로그인':'AI 준비')+'</h4><p data-job-message>'+esc(status.message||'준비를 확인할 수 없어요.')+'</p>';
   const active=login?['starting','waiting-user','cancelling'].includes(status.state):['preparing','cancelling'].includes(status.state);
   if(status.requirements&&status.state==='approval-required'){
    box.insertAdjacentHTML('beforeend',status.requirements.map(row=>'<label class="check"><input type="checkbox" data-job-consent="'+esc(row.id)+'"> '+esc(row.label)+'</label>').join('')+'<button class="primary" data-operation data-job-start>'+(login?'동의하고 로그인 준비':'동의하고 준비 시작')+'</button>');
    $('[data-job-start]',box).onclick=()=>run(async()=>{if([...connectionInputs.keys()].some(key=>key.startsWith(selected.id+'|')))throw Error('입력한 정보가 바뀌었어요. 준비하기를 다시 눌러주세요.');const approvals=Object.fromEntries($$('[data-job-consent]',box).map(input=>[input.dataset.jobConsent,input.checked]));if(Object.values(approvals).some(value=>!value))throw Error('항목에 동의한 뒤 계속해주세요.');await jobCall(login?'startLogin':'startInstallation',{connection:selected.id,token:status.token,approvals});renderPreparation();},login?'공식 로그인 준비 중':'새 AI 준비 중');
   }
   if(!login&&active){box.insertAdjacentHTML('beforeend','<progress max="100" '+(Number.isFinite(status.percent)?'value="'+status.percent+'"':'')+' aria-label="AI 준비 진행"></progress><p class="small" data-job-bytes>'+(status.receivedBytes?Math.round(status.receivedBytes/1024)+' KB 받음':'잠시 기다려주세요.')+'</p>');}
   if(login&&status.state==='waiting-user'&&status.verificationUrl==='https://auth.openai.com/codex/device')box.insertAdjacentHTML('beforeend','<p><a data-login-page href="https://auth.openai.com/codex/device" target="_blank" rel="noopener noreferrer">공식 로그인 페이지 열기</a></p><p>입력할 코드: <strong data-login-code>'+esc(status.userCode)+'</strong></p><p class="small">이 코드는 이 로그인에만 사용해요. 로그인 페이지에서 완료하면 이 창이 갱신돼요.</p>');
   if(active||status.state==='approval-required'){box.insertAdjacentHTML('beforeend','<button data-operation data-job-cancel '+(status.state==='cancelling'?'disabled data-supported="false"':'')+'>취소</button>');$('[data-job-cancel]',box).onclick=()=>run(async()=>{await jobCall(login?'cancelLogin':'cancelInstallation',{connection:selected.id});renderPreparation();},'준비 취소 요청됨');}
   if(['failed','cancelled'].includes(status.state)&&status.retryable!==false){box.insertAdjacentHTML('beforeend','<button data-operation data-job-retry>다시 준비하기</button>');$('[data-job-retry]',box).onclick=()=>run(()=>planJob(login),'새 준비 동의를 확인해요.');}
   if(['prepared','login-complete'].includes(status.state)){box.insertAdjacentHTML('beforeend','<button class="primary" data-operation data-job-continue>'+(login?'사용할 모델 확인하기':setup.schema.rows.find(row=>row.name==='managedHome')?.value?'준비 상태 확인하기':'계정으로 로그인')+'</button>');$('[data-job-continue]',box).onclick=()=>run(()=>prepare(!setup.schema.rows.find(row=>row.name==='model')?.value),'다음 준비에 필요한 동의를 확인해요.');}
   const details={version:status.version,source:status.source,sha256:status.sha256,directory:status.directory,code:status.code,cleanupPending:status.cleanupPending};box.insertAdjacentHTML('beforeend','<details data-job-details><summary>자세한 정보</summary><pre class="consumer-output">'+esc(JSON.stringify(details,null,2))+'</pre></details>');
  }controls();
 };
 root._renderConnectionOutcome=()=>{const setup=selectedSetup();if(!setup)return;maybeFinishIntro();if(selected.id==='Confectory.Agent.Codex::Connection'){render();return;}if(renderedRevision!==setup.schema?.revision&&['prepared','login-complete'].includes(setup.preparation?.state||setup.login?.state))render();else{renderOutcome();renderPreparation();}};
 const render=()=>{
  if(!alive())return;
  const setup=selectedSetup(),body=$('[data-connection-form]',root);if(!setup){body.replaceChildren();return;}
  root.dataset.connectionMode=setup.mode||'existing';if(selected.id==='Confectory.Agent.Codex::Connection'){renderCodex(body);return;}renderedRevision=setup.schema?.revision;const guide=setup.installationGuide,advancedOpen=$('[data-connection-advanced]',root)?.open===true,guideOpen=$('[data-install-guide]',root)?.open===true,guidePresentation={detailsOpen:$('[data-installation-details]',root)?.open===true,target:$('[data-install-target]',root)?.value};const schema=setup.schema,methods=(selected.methods||[]).filter(item=>selected.id!=='Confectory.Agent.Codex::Connection'||item.id==='local-cli'),method=methods.find(item=>item.id===schema.rows.find(row=>row.name===selected.methodField)?.value)||(selected.id==='Confectory.Agent.Codex::Connection'?methods[0]:null);
  body.innerHTML='<h3>'+esc(connectionTitle(selected))+'</h3>'+(guide?'<section data-codex-provider>':'')+'<div data-connection-discovery></div><div data-connection-jobs></div>'+(guide?'<details data-install-guide '+(guideOpen?'open':'')+'></details><details data-connection-advanced '+(advancedOpen?'open':'')+'><summary>고급 설정 · 수동 지정과 자세한 정보</summary>':'')+'<div data-connection-method-picker class="actions"></div><div data-connection-method-help></div><div data-connection-settings-fields></div><div class="actions"><button data-operation data-connection-save>설정 저장</button><button class="primary" data-operation data-connection-attempt>연결 시도 · 조건 확인</button></div>'+(guide?'</details>':'')+'<button type="button" class="primary" data-operation data-agent-register>저장하고 Agent 등록</button><p class="small" data-agent-registration-state></p><button type="button" data-operation data-agent-offline hidden></button><div data-connection-result role="status"></div>'+(guide?'</section>':'');
  for(const candidate of methods){const button=document.createElement('button');button.type='button';button.dataset.operation='connection-method';button.dataset.methodChoice=candidate.id;button.textContent=candidate.title;button.setAttribute('aria-pressed',String(method?.id===candidate.id));button.onclick=()=>run(async()=>{await applyInputs();const row=current.connectionSetup.schema.rows.find(row=>row.name===selected.methodField);await view.call('editConnectionSetup',{connection:selected.id,path:row.path,value:candidate.id,revision:current.connectionSetup.schema.revision});await view.call('saveConnectionSetup',{connection:selected.id});render();},'연결 방식 설정 저장됨 · 계정 접근 없음');$('[data-connection-method-picker]',root).append(button);}
  const help=$('[data-connection-method-help]',root);if(method)help.innerHTML='<p>'+esc(method.status)+'</p><ol>'+(method.steps||[]).map(step=>'<li>'+esc(step)+'</li>').join('')+'</ol>';
  const discovery=$('[data-connection-discovery]',root);if(method?.discoverInstallation){discovery.innerHTML='<div class="actions"><button data-operation data-discover-connection>기존 AI 찾기</button><button class="primary" data-operation data-basic-check>준비 확인</button><button data-operation data-install-prepare>준비하기</button><button data-operation data-login-prepare>계정으로 로그인</button>'+(method.discoverModels?'<button data-operation data-discover-models>사용할 수 있는 모델 찾기</button>':'')+'</div><p class="small">기존 AI를 찾는 동안 프로그램을 실행하거나 로그인 정보를 읽지 않아요.</p><div data-installation-candidates></div><div data-home-candidates></div>';const found=setup.discovery;if(found){for(const [name,kind,target] of [['executables','executable','[data-installation-candidates]'],['homes','home','[data-home-candidates]']]){const list=$(target,root);list.insertAdjacentHTML('beforeend','<h4>'+(kind==='home'?'사용할 계정 정보':'사용할 AI')+'</h4>');for(const [index,item] of (found[name]||[]).entries()){const row=document.createElement('div');row.className='field';row.innerHTML='<p>'+esc(kind==='home'?(item.source==='CODEX_HOME'?'따로 지정된 계정 정보':item.source==='Confectory prepared account'?'새로 준비한 계정 정보':'이 컴퓨터의 기본 계정 정보'):item.label||'이 컴퓨터에 준비된 AI')+' · '+(index+1)+'</p><p class="small">'+(item.selectable?'선택한 뒤 준비 상태를 확인할 수 있어요.':'지금 바로 사용할 수 있는 준비 파일이 아니에요. 자세한 정보나 준비 안내를 확인하세요.')+'</p><button data-operation data-candidate-choice="'+esc(item.id)+'" data-candidate-kind="'+kind+'" data-supported="'+String(item.selectable===true)+'">'+(kind==='home'?'이 계정 정보 사용':'이 AI 사용')+'</button><details data-candidate-details><summary>위치와 자세한 정보</summary><code>'+esc(item.path)+'</code><p>'+esc(item.source)+' · '+esc(item.reason||'로그인 상태 미확인')+'</p></details>';$('button',row).onclick=()=>run(async()=>{await applyInputs();await view.call('selectConnectionCandidate',{connection:selected.id,kind,candidate:item.id});await view.call('saveConnectionSetup',{connection:selected.id});render();},'선택한 준비 정보가 저장됐어요.');list.append(row);}if(!(found[name]||[]).length)list.insertAdjacentHTML('beforeend','<p>'+(kind==='home'?'저장된 계정 정보 위치를 찾지 못했어요. 준비 안내나 고급 설정을 확인하세요.':'찾은 AI가 없어요. 기존 설치가 다른 곳에 있다면 고급 설정에서 지정할 수 있고, 새 준비가 필요하면 아래 안내를 확인하세요.')+'</p>');}if(found.notices?.length)discovery.insertAdjacentHTML('beforeend','<details><summary>찾기 과정의 자세한 정보</summary>'+found.notices.map(notice=>'<p>'+esc(notice)+'</p>').join('')+'</details>');}
   $('[data-install-prepare]',root).onclick=()=>run(()=>planJob(false),'새 AI 준비에 필요한 동의를 확인해요.');const loginButton=$('[data-login-prepare]',root);loginButton.hidden=!schema.rows.find(row=>row.name==='executable')?.value||schema.rows.find(row=>row.name==='executable')?.value==='codex';loginButton.onclick=()=>run(()=>planJob(true),'로그인에 필요한 동의를 확인해요.');$('[data-discover-connection]',root).onclick=rediscover;$('[data-basic-check]',root).onclick=()=>run(()=>prepare(!schema.rows.find(row=>row.name==='model')?.value),'준비 확인을 위한 동의를 안내해요.');const catalogue=$('[data-discover-models]',root);if(catalogue)catalogue.onclick=()=>run(()=>prepare(true),'사용 가능한 모델 확인을 위한 동의를 안내해요.');}
  renderInstallationGuide(root,guide,rediscover,guidePresentation);if(guide&&method?.discoverInstallation&&setup.discovery&&!setup.discovery.executables.some(item=>item.selectable))$('[data-install-guide]',root).open=true;
  for(const row of schema.rows){if(row.name===selected.methodField||method&&!(method.fields||[]).includes(row.name))continue;const field=document.createElement('div');field.className='field data-value-field';const label=document.createElement('label');label.textContent=({credentialReference:'계정 참조',endpoint:'연결 주소',maxRounds:'최대 대화 횟수',model:'모델',executable:'실행 파일',managedHome:'계정 정보 위치',timeoutSeconds:'응답 대기 시간 (초)'})[row.name]||row.name;const key=selected.id+'|'+JSON.stringify(row.path),input=schemaValueInput(row,connectionInputs.get(key)?.text);input.dataset.schemaField=row.name;input.dataset.connectionField=row.name;input.dataset.supported=String(row.writable&&['text','number','boolean','reference','function'].includes(row.inputKind));input.disabled=input.dataset.supported==='false';input.oninput=()=>{if(input.type==='checkbox')input.value=String(input.checked);connectionInputs.set(key,{text:input.value});};input.id='agent-setting-'+row.name;label.htmlFor=input.id;field.append(label,input);$('[data-connection-settings-fields]',root).append(field);}
  $('[data-connection-save]',root).onclick=()=>run(async()=>{await applyInputs();await view.call('saveConnectionSetup',{connection:selected.id});await view.call('helperGlobal',{action:'snapshot'});render();},'연결 설정 초안 저장됨 · 계정 인증 없음');
  $('[data-agent-register]',root).onclick=()=>run(async()=>{await applyInputs();await view.call('saveConnectionSetup',{connection:selected.id});await view.call('helperGlobal',{action:'register',connection:selected.id});render();},'Agent 설정 등록됨 · 인증과 전송은 별도');
  $('[data-connection-attempt]',root).onclick=()=>run(()=>prepare(false),'준비 확인을 위한 동의를 안내해요.');
  const agent=current.helperAgents?.agents?.find(a=>a.id===selected.id),offline=$('[data-agent-offline]',root);$('[data-agent-registration-state]',root).textContent=agent?(agent.state==='offline'?'연결 해제됨 · Helper와 설정은 보관됩니다.':'Agent 등록됨 · '+(agent.state==='responded'?'최근 응답 수신':'인증 미확인')):'';offline.hidden=!agent;offline.textContent=agent?.state==='offline'?'다시 사용':'연결 해제';offline.onclick=()=>run(async()=>{await view.call('helperGlobal',{action:'connection-state',agent:selected.id,offline:agent.state!=='offline'});render();},'Agent 상태를 변경했습니다.');

  renderOutcome();renderPreparation();
  controls();
 };
 const choose=connection=>{
  if(!alive()||busy)return;lastFailure=null;codexReadinessAttempted=false;selected=connection;flowStamp=null;$('[data-connection-error]',root).hidden=true;for(const button of $$('[data-connection-choice]',root))button.setAttribute('aria-pressed',String(button.dataset.connectionChoice===connection.id));
  // Provider setup is independent of the optional external ChatGPT connector.

  return run(async()=>{needsCleanup=true;if(current.connectionSetup?.outcome?.state==='checking')await view.call('cancelConnectionCheck',{connection:current.connectionSetup.connection});// The host still admits every invocation against its exact revision. A stale
   // admission is the only safe retry, after a fresh scope/revision read.
   for(let attempt=0;;attempt++){try{await view.call('connectionSetup',{connection:connection.id},{completion:true});break;}catch(error){if(error.message!=='stale_revision'||attempt===1)throw error;await view.update();if(!alive())return false;}}if(!alive())return;const method=connection.methods?.find(row=>row.id===current.connectionSetup?.schema.rows.find(field=>field.name===connection.methodField)?.value);if(connection.id!=='Confectory.Agent.Codex::Connection'&&method?.discoverInstallation)await view.call('discoverConnection',{connection:connection.id});render();},'연결 설정을 이 창에서 열었습니다.',{useCurrentRevision:current.connectionSetup?.outcome?.state!=='checking'});
 };
 const renderChoices=()=>{if(!alive())return;const picker=$('[data-connection-picker]',root);picker.replaceChildren();for(const connection of current.connections||[]){const button=document.createElement('button');button.type='button';button.dataset.operation='connection-choice';button.dataset.connectionChoice=connection.id;button.className='agent-provider';button.setAttribute('aria-label',connectionTitle(connection));button.innerHTML='<span aria-hidden="true">'+(connection.id==='Confectory.Agent.Codex::Connection'?'&gt;_':'◉')+'</span><strong>'+esc(connectionTitle(connection))+'</strong>';button.setAttribute('aria-pressed',String(selected?.id===connection.id));button.onclick=()=>choose(connection);picker.append(button);}controls();};
 const loadChoices=()=>run(async()=>{await view.call('connectionCatalog',{});renderChoices();},'AI 목록을 다시 읽었습니다.');

 const closeConnection=(forIntro=false)=>{
  // User dismissal/navigation wins even while successful-form cleanup is pending.
  if(forIntro!==true)intro?.cancel();
  if(closed)return Promise.resolve(true);if(closing)return retirement;
  if(!needsCleanup){closed=true;close();return Promise.resolve(true);}
  // A provider form can own consent/jobs. Its removal is a revocation barrier:
  // when the dialog disappears, old consent tokens have already been invalidated.
  closing=true;const prior=connectionDialogCleanup,pending=actionInFlight;
  retirement=connectionDialogCleanup=(async()=>{let ownsBusy=false;try{
   await prior;await pending;
   if(view.active){if(!busy){busy=true;ownsBusy=true;controls();}await jobCall('cancelConnectionSetup',{});}
   closed=true;if(root.isConnected)close();
  }catch(error){if(!view.active){closed=true;if(root.isConnected)close();}else{closing=false;toast(failureMessage(error));}}
  finally{if(ownsBusy){busy=false;controls();}}return closed&&!root.isConnected;})();return retirement;
 };root._retireConnectionDialog=closeConnection;$('[data-close]',root).onclick=$('[data-connection-cancel]',root).onclick=closeConnection;$('.modal-shade').onclick=e=>{if(e.target===e.currentTarget)closeConnection();};const keyHandler=root.onkeydown;root.onkeydown=e=>{if(e.key==='Escape'){e.preventDefault();closeConnection();}else keyHandler(e);};
 renderChoices();if(!(current.connections||[]).length)loadChoices();
 if(preferred){const selectPreferred=()=>{if(!alive())return;const connection=(current.connections||[]).find(row=>row.id===preferred);if(connection)choose(connection);};actionInFlight.then(()=>setTimeout(selectPreferred,0));}

 });
}

// The Helper icon and its interactive profile form a single hover surface.
function closeParticipantHover(card=$('.coworker-hover-card')){
 if(!card)return;
 clearTimeout(card._hoverCloseTimer);
 card.remove();
}
function leaveParticipantHover(card,event){
 if(!card)return;
 clearTimeout(card._hoverCloseTimer);
 const next=event.relatedTarget,anchor=card._hoverAnchor;
 if(next instanceof Node&&(anchor?.contains(next)||card.contains(next)))return;
 if(!anchor?.dataset.helper){closeParticipantHover(card);return;}
 // Allow crossing the small gap between the sidebar and profile.
 card._hoverCloseTimer=setTimeout(()=>closeParticipantHover(card),250);
}
document.documentElement.addEventListener('mouseleave',()=>closeParticipantHover());
window.addEventListener('blur',()=>closeParticipantHover());
document.addEventListener('visibilitychange',()=>{if(document.hidden)closeParticipantHover();});
function participantHover(b){if(document.querySelector('.participant-expanded-card:not(.is-pinned)'))return;const previous=$('.coworker-hover-card');
 if(previous?._hoverAnchor===b){clearTimeout(previous._hoverCloseTimer);return;}
 closeParticipantHover(previous);let name,description,status;if(b.dataset.helper){const h=helpers.find(h=>h.id===b.dataset.helper);if(!h)return;name=h.name;description=h.description;status=h.status}else{const a=(current.connections||[]).find(a=>a.id===b.dataset.agent);name=connectionTitle(a);description='AGENT · '+(a?connectionStatus(a):'설정 선택되지 않음');status='남은 사용량'}const card=document.createElement('aside');card.className='coworker-hover-card';card.setAttribute('role','tooltip');card.innerHTML=`<div class="coworker-hover-head">${(b.querySelector('.helper-agent-portrait')||b.querySelector('.avatar')).outerHTML}<div><strong>${esc(name)}</strong><small>${esc(description||'HELPER')}</small></div></div><p>${esc(status||'함께할 작업을 기다리고 있어요.')}</p>`;if(b.dataset.helper){card.classList.add('helper-profile-card');card.innerHTML=helperProfileMarkup(helpers.find(h=>h.id===b.dataset.helper))}if(!b.dataset.helper){const agentId=b.dataset.agent||'main';const owned=visibleParticipantHelpers().filter(h=>h.agentId===agentId).sort((a,b)=>Number(!!db.helperFavorites?.[b.id])-Number(!!db.helperFavorites?.[a.id]));card.classList.add('agent-hover-card');const remaining=db.extraAgents.find(a=>a.id===agentId)?.remainingUsagePercent??(agentId==='main'?db.agentRemainingUsagePercent:null);const known=typeof remaining==='number'&&Number.isFinite(remaining);const percent=known?Math.max(0,Math.min(100,remaining)):0;card.querySelector(':scope > p').outerHTML=`<div class="agent-remaining-usage"><span>남은 사용량</span><div class="agent-usage-row"><div class="agent-usage-track" role="progressbar" aria-label="남은 사용량" aria-valuemin="0" aria-valuemax="100" ${known?'aria-valuenow="'+percent+'"':'aria-valuetext="정보 없음"'}><span style="width:${percent}%"></span></div><span class="agent-usage-percent">${known?Math.round(percent)+'%':'—%'}</span></div></div>`;card.insertAdjacentHTML('beforeend',`<section class="agent-helper-list"><h4>HELPER (${owned.length})</h4><div>${owned.map(h=>`<div class="agent-helper-item" data-owned-helper="${h.id}">${avatar(h)}<span><strong>${esc(h.name)}</strong><small${h.shortDescription?'':' data-helper-character-visual'}>${esc(h.shortDescription||h.description)}</small></span></div>`).join('')||'<p class="small">생성한 Helper가 없어요.</p>'}</div></section>`)}card._hoverAnchor=b;
 if(b.dataset.helper){
  card.onmouseenter=card.onfocusin=()=>clearTimeout(card._hoverCloseTimer);
  card.onmouseleave=event=>leaveParticipantHover(card,event);
  card.onfocusout=event=>{if(!card.matches(':hover')&&!card._hoverAnchor?.matches(':hover'))leaveParticipantHover(card,event);};
  card.dataset.workers=JSON.stringify(helperProfileWorkers(b.dataset.helper));
 }
 document.body.append(card);const rect=b.getBoundingClientRect(),side=document.querySelector('.home-side').getBoundingClientRect(),size=card.getBoundingClientRect();card.style.left=Math.max(8,Math.min(side.right+12,innerWidth-size.width-8))+'px';card.style.top=Math.max(b.dataset.helper?225:8,Math.min(rect.top,innerHeight-size.height-8))+'px'}
function workerTone(status){return ['running','dispatching'].includes(status)?'working':status==='awaiting-verification'?'review':status==='completed'?'done':['error','interrupted','cancelled'].includes(status)?'error':'waiting';}
function helperProfileWorkers(helper){
 const project=current?.projectId;
 if(!project||!isVisibleParticipantHelper(helper))return [];
 // The open owner already publishes its full roster with task IDs and controls.
 const owned=(current.workers||[]).filter(worker=>worker.ownerHelper===helper);
 if(owned.length)return owned;
 return (current.assignmentWorkers||[]).filter(row=>row.projectId===project&&row.ownerHelper===helper)
  .map(({id,status,assignedNode})=>({id,status,assignedNode,observationOnly:true}));
}
function helperWorkerDot(worker){
 const tone=workerTone(worker.status),color=tone==='error'?'problem':tone==='working'||tone==='review'?'working':'waiting';
 const progress=worker.progress||worker.blocker;
 const description=worker.goal||progress?`<tr><td>${esc(worker.goal||'')}</td><td>${esc(progress||'')}</td></tr>`:'';
 const location=worker.assignedNode?`<tr><td>작업 위치</td><td class="worker-assigned-node">${esc(worker.assignedNode)}</td></tr>`:'';
 const tag=worker.observationOnly?'span':'button',focus=worker.observationOnly?'tabindex="0"':'type="button"';
 return `<${tag} ${focus} class="helper-worker-dot ${color}" data-worker="${esc(worker.id)}" aria-label="Worker ${esc(worker.id)}, ${esc(worker.status)}"><span class="worker-status-tooltip" role="tooltip"><strong>${esc(worker.status)}</strong>${description||location?`<table class="worker-element-table"><tbody>${description}${location}</tbody></table>`:''}</span></${tag}>`;
}
function helperProfileMarkup(h,workers=helperProfileWorkers(h.id)){return `<div class="helper-profile-bust" data-helper-character-visual role="img" aria-label="${esc(h.name)} · 프로필 이미지 없음">${esc(h.initial)}</div><div class="helper-profile-identity"><strong>${esc(h.name)}</strong><span${h.role?'':' data-helper-character-visual'}> - ${esc(h.role||h.description)}</span></div><p class="helper-profile-status" data-helper-character-visual${h.description===''?' hidden':''}>${esc(h.description??'함께할 작업을 기다리고 있어요.')}</p><div class="helper-profile-workers" aria-label="소유한 Worker">${workers.map(helperWorkerDot).join('')}</div>`;}
function clampHelperChat(card){if(card.classList.contains('helper-sd-companion'))return;const r=card.getBoundingClientRect();card.style.left=Math.max(12,Math.min(r.left,innerWidth-r.width-12))+'px';card.style.top=Math.max(12,Math.min(r.top,innerHeight-r.height-12))+'px';}
function showParticipant(h,retained=false){if(!h||(!retained&&!isVisibleParticipantHelper(h.id)))return;const pinned=$$('.helper-sd-companion').find(c=>c.dataset.helperId===h.id);if(pinned){pinned.style.zIndex=++workspaceRuntime.state.z+120;return;}$('.participant-expanded-card:not(.is-pinned)')?.remove();closeParticipantHover();const source=$('.home-side [data-helper="'+CSS.escape(h.id)+'"]'),card=document.createElement('aside');card.className='helper-profile-card participant-expanded-card modal';card.setAttribute('role','dialog');card.setAttribute('aria-label',h.name+' 프로필과 대화');card.innerHTML=helperProfileMarkup(h)+'<button data-close aria-label="닫기">×</button><div class="expanded-card-body"><div id="global-chat"></div></div>';card._sourceButton=source;card.dataset.helperId=h.id;card.dataset.projectId=current.projectId||'';document.body.append(card);const side=$('.home-side').getBoundingClientRect();card.style.left=Math.min(innerWidth-card.offsetWidth-12,side.right+12)+'px';card.style.top='260px';$('[data-close]',card).onclick=()=>{card.remove();actualWorkspace.schedule();};const identity=$('.helper-profile-identity',card);if(current.projectId){const main=document.createElement('button');main.className='helper-main-control';main.textContent=current.mainHelperId===h.id?'main':'main 위임';main.disabled=current.mainHelperId===h.id;main.dataset.supported=String(!main.disabled);main.dataset.operation='helper-main';main.onclick=()=>modal('메인 도우미 변경 확인',`<p>현재 프로젝트 Helper를 ${esc(current.mainHelperId||'미지정')}에서 ${esc(h.name)}(으)로 변경할까요?</p><p>배치한 도우미에 이 프로젝트의 문맥·선택 기억과 초안 조회·편집을 허용합니다. 최종 반영·실행·다른 프로젝트 접근은 제외합니다.</p><div class="actions"><button data-cancel>취소</button><button class="primary" data-confirm>확인</button></div>`,(r,close)=>{$('[data-cancel]',r).onclick=close;$('[data-confirm]',r).onclick=()=>work(async()=>{await placeProjectHelpers([h.id,...(current.projectHelperIds||[]).filter(id=>id!==h.id)],current.allowCommon);await recover();close();card.remove();showParticipant(h);},'Helper 범위 선택됨');});identity.querySelector('span').after(main);}const settings=document.createElement('button');settings.id='participant-manage';settings.className='helper-window-settings';settings.setAttribute('aria-label','도우미 설정');settings.textContent='⋯';settings.onclick=()=>{card.remove();openHelperSettings(h);};identity.append(settings);const controls=document.createElement('span');controls.className='helper-window-controls';controls.innerHTML='<button type="button" class="helper-window-pin" aria-label="고정" aria-pressed="false"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="m9 3 6 0-1 6 4 4v2H6v-2l4-4-1-6ZM12 15v6"/></svg></button>';identity.append(controls);$('button',controls).onclick=()=>{pinHelperPresentation(card,h);actualWorkspace.schedule();};identity.onpointerdown=e=>{if(!card.classList.contains('is-pinned')||e.target.closest('button')||e.button!==0)return;const r=card.getBoundingClientRect(),x=e.clientX,y=e.clientY;identity.setPointerCapture(e.pointerId);identity.onpointermove=m=>{card.style.left=Math.max(8,Math.min(innerWidth-card.offsetWidth-8,r.left+m.clientX-x))+'px';card.style.top=Math.max(12,Math.min(innerHeight-card.offsetHeight-12,r.top+m.clientY-y))+'px';};identity.onpointerup=()=>{identity.onpointermove=null;actualWorkspace.schedule();};};$$('button[data-worker]',card).forEach(b=>b.onclick=()=>openHelperWorker(card,h.id,b.dataset.worker));const conversation=$('#global-chat',card);if(current.projectId)renderHelperConversation(conversation,h);else renderGlobalHelperDraft(conversation,h);const rect=source?.getBoundingClientRect();card.style.top=Math.max(12,Math.min(rect?.top||260,innerHeight-card.offsetHeight-12))+'px';clampHelperChat(card);updateHelperPresentations();actualWorkspace.schedule();}
function captureParticipantPanels(){return $$('.participant-expanded-card').filter(card=>card.dataset.projectId===current.projectId).map(card=>({helper:card.dataset.helperId,pinned:card.classList.contains('is-pinned'),left:card.style.left,top:card.style.top,composing:!!$('.sd-compose',card)&&!$('.sd-compose',card).hidden}));}
function restoreParticipantPanels(panels){for(const row of panels||[]){const h=helpers.find(h=>h.id===row.helper);if(!h){toast('저장된 Helper의 현재 소속을 확인할 수 없습니다. 자동 모집·선택하지 않습니다.');continue;}showParticipant(h,true);const card=$$('.participant-expanded-card').find(card=>card.dataset.helperId===row.helper);if(!card)continue;if(row.pinned&&!card.classList.contains('is-pinned'))pinHelperPresentation(card,h);for(const key of ['left','top'])if(/^[-+]?[0-9.]+px$/.test(row[key]||''))card.style[key]=row[key];if(row.composing&&$('.sd-compose',card)){const form=$('.sd-compose',card);form.hidden=false;$('.helper-sd-panel',card)?.classList.add('is-composing');}clampHelperChat(card);card.dataset.restored='true';}}
function projectChatKeys(input,form,isComposing){input.addEventListener('keydown',e=>{if(e.key!=='Enter'||e.shiftKey||e.isComposing||e.keyCode===229||isComposing())return;e.preventDefault();if(!e.repeat&&!busy&&!input.disabled)form.requestSubmit();});}
function renderHelperConversation(root,h){root.dataset.conversationMode='project';const scope=current.projectId,selected=current.projectHelperIds?.includes(h.id),supported=!!scope&&selected,talkKey=scope+'|'+h.id;root.innerHTML=`<div class="window-content"><div class="row">${avatar(h)}<div><h2 style="margin:0">${esc(h.name)}</h2><small>${scope?'현재 프로젝트 대화':'전역 대화 · 연결 미지원'}</small></div></div><p class="small" style="margin-top:20px">${esc(h.description)}</p><div class="messages" style="max-height:180px;margin:16px 0">${helperReply(h)}</div><form class="helper-chat-compose"><div class="yogi-attachments"></div><textarea rows="1" placeholder="Helper에게 이야기하기…" aria-label="Helper 대화 입력" ${supported?'':'disabled'}>${esc(helperTalkInputs.get(talkKey)??'')}</textarea><button class="primary" type="submit" data-helper-send ${supported?'':'disabled'}>보내기</button></form></div>`;$('.window-content>.row',root)?.remove();$('.window-content>p.small',root)?.remove();const talk=$('textarea',root);talk.oninput=()=>{helperTalkInputs.set(talkKey,talk.value);helperTalkGenerations.set(talkKey,(helperTalkGenerations.get(talkKey)||0)+1);actualWorkspace.schedule();};talk.onblur=e=>{if(e.relatedTarget?.closest('#conflict-log,#run,#title,#worker-finder-bubble,.run-window button,[data-window-tab],.workspace-tab-close')){actualWorkspace.schedule();return;}if(root.closest('.participant-expanded-card')?._dismissing||e.relatedTarget?.closest('.brand,.helper-window-controls,.helper-window-settings,[data-close],.sd-character')){actualWorkspace.schedule();return;}if(supported&&!busy&&current.projectId===scope&&current.helperProfile?.helper===h.id&&!$('form',root).contains(e.relatedTarget))work(()=>view.call('chatDraft',{value:talk.value}),'채팅 초안이 유지됨 · 전송 없음');};let composing=false;talk.addEventListener('compositionstart',()=>{composing=true;});talk.addEventListener('compositionend',()=>{composing=false;});projectChatKeys(talk,$('form',root),()=>composing);$('form',root).onsubmit=e=>{e.preventDefault();if(composing||e.isComposing)return;if(current.aiState==='running'&&current.aiHelperId===h.id){work(()=>view.call('stopAI',{helper:h.id}), '');return;}const text=$('textarea',root).value;work(()=>prepareHelperMessage(h.id,scope,text),'');};}

function pinHelperPresentation(card,h){if(!current.projectId||$('#global-chat',card)?.dataset.conversationMode==='global'){card.classList.toggle('is-pinned');$('.helper-window-pin',card)?.setAttribute('aria-pressed',String(card.classList.contains('is-pinned')));return;}if(card.classList.contains('helper-sd-companion')){card.classList.remove('helper-sd-companion','is-pinned');$('.helper-sd-panel',card)?.remove();return;}const bust=$('.helper-profile-bust',card),portrait=(bust.offsetWidth?bust:card).getBoundingClientRect();card.classList.add('is-pinned','helper-sd-companion');Object.assign(card.style,{left:Math.max(8,Math.min(innerWidth-158,portrait.left+(portrait.width-150)/2))+'px',top:Math.max(8,Math.min(innerHeight-239,portrait.bottom-175))+'px'});const panel=document.createElement('section');panel.className='helper-sd-panel';panel.innerHTML=`<div class="sd-bubbles"><div class="sd-question" hidden><div class="sd-question-actions"><button type="button" class="sd-question-edit" aria-label="대화 편집"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="m15 5 4 4M4 20l4-1 12-12a2.8 2.8 0 0 0-4-4L4 15v5Z"/></svg></button><button type="button" class="sd-question-delete" aria-label="대화 삭제"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 7h16M9 7V4h6v3M6 7l1 13h10l1-13M10 10v7M14 10v7"/></svg></button></div><p class="sd-question-text"></p></div><div class="sd-answer"><button type="button" class="sd-prev" aria-label="이전 대화">‹</button><p></p><button type="button" class="sd-next" aria-label="다음 대화">›</button></div></div><button type="button" class="sd-character" aria-label="${esc(h.name)} 대화 입력 열기"><span class="sd-portrait-empty" data-helper-character-visual aria-label="고정 이미지 없음">${esc(h.initial)}</span><span class="sd-plain-name">${esc(h.name)}</span></button><div class="sd-info"><div class="sd-title"><button type="button" class="sd-edit" aria-label="대화 입력 열기">✎</button><strong>${esc(h.name)}</strong><button type="button" class="sd-close" aria-label="닫기">×</button></div><div class="sd-workers">${card.querySelector('.helper-profile-workers')?.innerHTML||''}</div></div><form class="sd-compose" hidden><textarea rows="1" aria-label="Helper 대화 입력" placeholder="이야기하기…"></textarea><button class="primary" type="submit" aria-label="보내기">↵</button><button class="sd-compose-close" type="button" aria-label="입력창 닫기">×</button></form>`;card.append(panel);const scope=current.projectId,key=scope+'|'+h.id,supported=!!scope&&current.helperProfile?.helper===h.id;$('.sd-question',panel).hidden=true;$('.sd-answer p',panel).textContent=helperTurn(h.id).output||helperTurn(h.id).status;$('.sd-prev',panel).disabled=$('.sd-next',panel).disabled=true;$('.sd-question-edit',panel).disabled=$('.sd-question-delete',panel).disabled=true;const form=$('form',panel),input=$('textarea',form);input.value=helperTalkInputs.get(key)??'';input.disabled=!supported;$('button[type=submit]',form).disabled=!supported;input.oninput=()=>{helperTalkInputs.set(key,input.value);helperTalkGenerations.set(key,(helperTalkGenerations.get(key)||0)+1);actualWorkspace.schedule();};let hovering=false;const bubbles=$('.sd-bubbles',panel),visibility=()=>bubbles.classList.toggle('is-hidden',!hovering&&form.hidden);panel.onpointerenter=()=>{hovering=true;visibility();};panel.onpointerleave=()=>{hovering=false;visibility();};visibility();const toggle=()=>{form.hidden=!form.hidden;panel.classList.toggle('is-composing',!form.hidden);visibility();if(!form.hidden)input.focus();actualWorkspace.schedule();};$('.sd-character',panel).onclick=$('.sd-edit',panel).onclick=toggle;$('.sd-compose-close',panel).onclick=()=>{form.hidden=true;panel.classList.remove('is-composing');visibility();actualWorkspace.schedule();};$('button[type=submit]',form).dataset.helperSend='compact';let composing=false;input.addEventListener('compositionstart',()=>{composing=true;});input.addEventListener('compositionend',()=>{composing=false;});projectChatKeys(input,form,()=>composing);form.onsubmit=e=>{e.preventDefault();if(composing||e.isComposing)return;work(async()=>{if(current.projectId!==scope)throw Error('대화의 프로젝트가 바뀌었습니다.');if(current.aiState==='running'&&current.aiHelperId===h.id)await view.call('stopAI',{helper:h.id});else await prepareHelperMessage(h.id,scope,input.value);},'');};$('.sd-close',panel).onclick=()=>{card.remove();actualWorkspace.schedule();};const title=$('.sd-title',panel);title.onpointerdown=e=>{if(e.target.closest('button')||e.button!==0)return;const r=card.getBoundingClientRect(),x=e.clientX,y=e.clientY;title.setPointerCapture(e.pointerId);title.onpointermove=m=>{card.style.left=Math.max(8,Math.min(innerWidth-card.offsetWidth-8,r.left+m.clientX-x))+'px';card.style.top=Math.max(8,Math.min(innerHeight-card.offsetHeight-8,r.top+m.clientY-y))+'px';};title.onpointerup=()=>{title.onpointermove=null;actualWorkspace.schedule();};};$$('button[data-worker]',panel).forEach(b=>b.onclick=()=>openHelperWorker(card,h.id,b.dataset.worker));}

document.addEventListener('keydown',e=>{if(e.key!=='Escape'||e.isComposing||e.repeat)return;const card=e.target.closest?.('.helper-sd-companion');if(!card)return;e.preventDefault();e.stopImmediatePropagation();const form=$('.sd-compose',card);if(form&&!form.hidden){form.hidden=true;$('.helper-sd-panel',card)?.classList.remove('is-composing');$('.sd-character',card)?.focus();}else{card.remove();$('.home-side')?.focus();}actualWorkspace.schedule();},true);
document.addEventListener('pointerdown',e=>{const card=$('.participant-expanded-card:not(.is-pinned)');if(card&&!card.hidden&&!card.contains(e.target)&&!card._sourceButton?.contains(e.target)){card._dismissing=true;card.remove();}});

function updateHelperPresentations(){
 const hover=$('.coworker-hover-card.helper-profile-card');
 if(hover){
  const id=hover._hoverAnchor?.dataset.helper,h=helpers.find(h=>h.id===id);
  if(!hover._hoverAnchor?.isConnected||!h||!isVisibleParticipantHelper(id))closeParticipantHover(hover);
  else {
   const rows=helperProfileWorkers(id),stamp=JSON.stringify(rows);
   if(hover.dataset.workers!==stamp){
    const template=document.createElement('template');
    template.innerHTML=helperProfileMarkup(h,rows);
    $('.helper-profile-workers',hover)?.replaceWith($('.helper-profile-workers',template.content));
    hover.dataset.workers=stamp;
   }
  }
 }
 for(const card of $$('.participant-expanded-card[data-helper-id]')){if(card.dataset.projectId!==(current.projectId||'')){card.remove();continue;}const placed=isVisibleParticipantHelper(card.dataset.helperId);card.toggleAttribute('data-project-helper-unplaced',!placed);card.inert=!placed;card.hidden=!placed||(!!current.aiPreview&&windows.has('ai-preview'))||!!$('[data-global-approval],[data-chat-use-consent]');helperAgentsUI.update($('#global-chat',card));const id=card.dataset.helperId,h=helpers.find(h=>h.id===id);if(!h)continue;const rows=helperProfileWorkers(id),stamp=JSON.stringify(rows);if(card.dataset.workers!==stamp){const template=document.createElement('template');template.innerHTML=helperProfileMarkup(h,rows);$('.helper-profile-workers',card)?.replaceWith($('.helper-profile-workers',template.content));if($('.sd-workers',card))$('.sd-workers',card).innerHTML=$('.helper-profile-workers',card).innerHTML;card.dataset.workers=stamp;$$('button[data-worker]',card).forEach(b=>b.onclick=()=>openHelperWorker(card,id,b.dataset.worker));}const supported=!!current.projectId&&current.projectHelperIds?.includes(id);for(const form of $$('form:not([data-global-draft])',card)){const input=$('textarea',form),send=$('button[type=submit]',form);if(input)input.disabled=!supported;if(send){send.disabled=!supported||busy;if(send.hasAttribute('data-helper-send')){if(!send.dataset.width)send.dataset.width=String(send.getBoundingClientRect().width);send.style.width=send.dataset.width+'px';const running=current.aiHelperId===id&&current.aiState==='running';send.textContent=send.dataset.helperSend==='compact'?(running?'■':'↵'):(running?'중지':'보내기');send.setAttribute('aria-label',running?'응답 중지':'보내기');}}}const name=$('.helper-profile-identity>strong',card),role=$('.helper-profile-identity>span:not(.helper-window-controls)',card),description=$('.helper-profile-status',card);if(name)name.textContent=h.name;const plainName=$('.sd-plain-name',card);if(plainName)plainName.textContent=h.name;if(role){role.textContent=' - '+(h.role||'');role.toggleAttribute('data-helper-character-visual',!h.role);}if(description){description.hidden=h.description==='';description.textContent=h.description??'';}const turn=helperTurn(id);const answer=$('.sd-answer p',card);if(answer)answer.textContent=turn.output||turn.status;const messages=$('.messages',card);if(messages&&$('#global-chat',card)?.dataset.conversationMode!=='global'&&messages.dataset.output!==turn.output){messages.innerHTML=helperReply(h);messages.dataset.output=turn.output;}}}

function bindParticipantSidebar(){const side=$('.home-side');
 const hover=$('.coworker-hover-card');
 if(hover&&!side.contains(hover._hoverAnchor)){
  const id=hover._hoverAnchor?.dataset.helper;
  const anchor=id&&side.querySelector('[data-helper="'+CSS.escape(id)+'"]');
  const helper=helpers.find(h=>h.id===id);
  if(anchor&&helper&&hover.matches(':hover')){
   hover._hoverAnchor=anchor;
   clearTimeout(hover._hoverCloseTimer);
   hover.innerHTML=helperProfileMarkup(helper);
   hover.dataset.workers=JSON.stringify(helperProfileWorkers(id));
  }else closeParticipantHover(hover);
 }$('.brand').onclick=()=>{if(current.projectId)work(()=>leaveActiveProject(),'프로젝트 숨김 · 작업 유지');};$$('.section-chevron',side).forEach(el=>el.remove());for(const kind of ['agent','helper']){const add=$('#add-'+kind),heading=$('[data-participant-toggle="'+kind+'"]');if(add&&heading){add.className='participant-heading-add';add.innerHTML='<span>+추가</span>';heading.after(add);}}
const settings=document.createElement('button');settings.className='app-settings-button';settings.setAttribute('aria-label','설정 열기');settings.innerHTML='<svg viewBox="0 0 24 24" aria-hidden="true"><path d="m9 3-.6 2.1-1.8 1L4.5 5.6 2 9.9l1.5 1.6v2L2 15.1l2.5 4.3 2.1-.5 1.8 1L9 22h6l.6-2.1 1.8-1 2.1.5 2.5-4.3-1.5-1.6v-2L22 9.9l-2.5-4.3-2.1.5-1.8-1L15 3Z"/><circle cx="12" cy="12.5" r="3.5"/></svg><span>설정</span>';settings.onclick=openAppSettings;if(!$('.app-settings-button'))$('.topbar .right').append(settings);
for(const b of $$('[data-participant-toggle]')){const key=b.dataset.participantToggle,section=b.closest('.participant-section');const apply=()=>{const closed=key==='coworker'?(db.coworkerDockCollapsed??true):!!db.participantCollapsed?.[key];section.classList.toggle('section-collapsed',closed);section.querySelector('.participant-grid').hidden=closed;b.setAttribute('aria-expanded',String(!closed));if(key==='coworker')$('.coworker-sidebar-shade').hidden=closed;};b.onclick=()=>{db.participantCollapsed??={};if(key==='coworker')db.coworkerDockCollapsed=!(db.coworkerDockCollapsed??true);else db.participantCollapsed[key]=!db.participantCollapsed[key];apply();persist();};apply();}
for(const group of $$('.helper-agent-group',side)){const heading=$('.helper-agent-group-heading',group),grid=$('.helper-agent-grid',group),key=group.dataset.helperAgent,toggle=document.createElement('button');toggle.type='button';toggle.className='helper-group-toggle';toggle.setAttribute('aria-label',$('h4',heading).textContent+' 목록 접기/펼치기');toggle.append($('.helper-group-agent-icon',heading),$('h4',heading));heading.prepend(toggle);const apply=()=>{const closed=!!db.helperGroupCollapsed?.[key];grid.hidden=closed;toggle.setAttribute('aria-expanded',String(!closed));group.classList.toggle('is-group-collapsed',closed);};toggle.onclick=()=>{db.helperGroupCollapsed??={};db.helperGroupCollapsed[key]=!db.helperGroupCollapsed[key];apply();persist();};apply();}
for(const star of $$('[data-favorite-helper]',side)){const toggle=e=>{e.preventDefault();e.stopPropagation();db.helperFavorites??={};const key=star.dataset.favoriteHelper;db.helperFavorites[key]=!db.helperFavorites[key];star.classList.toggle('is-favorite',!!db.helperFavorites[key]);star.setAttribute('aria-pressed',String(!!db.helperFavorites[key]));persist();};star.onclick=toggle;star.onkeydown=e=>{if(e.key==='Enter'||e.key===' ')toggle(e);};}
const toggle=$('#home-side-toggle'),apply=()=>{side.parentElement.classList.toggle('is-collapsed',!!db.homeSidebarCollapsed);side.classList.toggle('is-collapsed',!!db.homeSidebarCollapsed);toggle.setAttribute('aria-expanded',String(!db.homeSidebarCollapsed));toggle.textContent=db.homeSidebarCollapsed?'›':'‹';};toggle.onclick=()=>{db.homeSidebarCollapsed=!db.homeSidebarCollapsed;apply();persist();clampWindows();};apply();setupParticipantResize();$('#add-agent').onclick=()=>openConnectionSettings();$('#add-helper').onclick=()=>current.projectId?v508.projectHelpers():v508.helper();$$('[data-add-helper-agent]').forEach(b=>b.onclick=()=>current.projectId?v508.projectHelpers():v508.helper(b.dataset.addHelperAgent));$$('[data-helper]',side).forEach(b=>{b.onclick=()=>showParticipant(helpers.find(h=>h.id===b.dataset.helper));b.ondblclick=()=>{if(!$$('.helper-sd-companion').some(c=>c.dataset.helperId===b.dataset.helper))$('.participant-expanded-card .helper-window-pin')?.click();};});$$('[data-agent]',side).forEach(b=>b.onclick=()=>openConnectionSettings(b.dataset.agent));for(const b of $$('[data-helper],[data-agent]',side)){const active=()=>{const card=$('.coworker-hover-card');return card?._hoverAnchor===b?card:null;};
 b.onmouseenter=b.onfocus=()=>participantHover(b);
 b.onmouseleave=e=>leaveParticipantHover(active(),e);
 b.onblur=e=>{const card=active();if(card&&!b.matches(':hover')&&!card.matches(':hover'))leaveParticipantHover(card,e);};
 b.addEventListener('click',()=>closeParticipantHover());}$('#add-friend').onclick=()=>unsupported('친구 추가','공동 작업자 연결·친구 요청은 지원되지 않습니다.');$('.coworker-drawer-close').onclick=()=>{if(!db.coworkerDockCollapsed)$('[data-participant-toggle="coworker"]').click();};$('.coworker-sidebar-shade').onclick=$('.coworker-drawer-close').onclick;
side.insertAdjacentHTML('beforeend','<span id="agent-summary" hidden></span><span id="helper-summary" hidden></span><span id="worker-summary" hidden></span>');controls();}

async function userProfileCall(action,input={}){for(let attempt=0;attempt<3;attempt++){await whenIdle();await view.update();try{return await view.call('userProfile',{action,...input});}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}}
const appTitlebar=createAppTitlebar({$,esc,modal,toast,loadProfile:()=>userProfileCall('load'),saveProfile:value=>userProfileCall('save',value)});
const mobileShell=createMobileShell({page:()=>page,blocked:()=>busy||actualWorkspace.loading,files:()=>actualWorkspace.windowDocuments.open(browser('browser:project:mobile')),menu:(event,items)=>contextMenu(event.clientX,event.clientY,items),help:()=>modal('모바일 조작 안내','<div class="prototype-info"><p>작업자·목록·채팅에서 현재 프로젝트의 작업을 이어갈 수 있어요.</p><ul><li>작업자·채팅 버튼으로 패널을 열거나 닫습니다.</li><li>목록에서 프로젝트 브라우저를 열 수 있어요. 문서 탭과 목록은 옆으로, 본문은 위아래로 스크롤합니다.</li><li>창의 닫기 또는 취소로 돌아갑니다. 저장·확정은 각 편집기의 기존 동작을 따릅니다.</li></ul></div>'),actions:()=>{const scope=current?.projectId,invoke=fn=>async()=>{await whenIdle();if(current?.projectId===scope&&!actualWorkspace.loading)fn();},click=selector=>invoke(()=>$(selector)?.click());return [...(page==='work'?[['프로젝트 메뉴',click('#title')],['팩 관리',invoke(()=>showPackInventory())],['전투 로그',invoke(()=>battleLogUI.open())],['신문고',click('#issues')],['프로젝트 실행',click('#run')],['YogiBox',click('#yogi')],['증강',click('#augment')]]:[]),['내 정보',click('.app-my-info-button')],['설정',invoke(openAppSettings)]];}});


function participantSectionStart(key,label){return `<section class="participant-section"><button class="participant-section-toggle" data-participant-toggle="${key}" aria-label="${esc(label)}" title="${esc(label)}" aria-expanded="true" aria-controls="participant-${key}"><span class="participant-heading-label">${participantHeadingIcon(key)}<span class="participant-category-name">${label.split("(")[0].trim()}</span><span class="participant-category-count">${label.slice(label.indexOf("("))}</span>${participantHasNews(key)?'<span class="news-orb" role="img" aria-label="새 소식"></span>':''}</span><svg class="section-chevron" viewBox="0 0 16 16" aria-hidden="true"><path d="m4 6 4 4 4-4" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"/></svg></button>`}

function participantSection(key,label,content){return participantSectionStart(key,label)+`<div class="participant-grid" id="participant-${key}">${content}</div></section>`}

function participantSidebarMarkup(){return v508.sidebar();}

function setupParticipantResize(){const side=document.querySelector('.home-side'),layout=side.parentElement;const min=100,max=360;const handle=document.createElement('div');handle.className='participant-resizer';handle.tabIndex=0;handle.setAttribute('role','separator');handle.setAttribute('aria-label','사이드바 너비 조절, 클릭하여 최소화 또는 복원');handle.setAttribute('aria-orientation','vertical');handle.setAttribute('aria-valuemin',min);handle.setAttribute('aria-valuemax',max);side.append(handle);const observer=new ResizeObserver(()=>{if(!side.isConnected){observer.disconnect();return}const actual=side.getBoundingClientRect().width;side.classList.toggle('is-wide-sidebar',actual>=120);side.style.setProperty('--participant-columns',actual>=270?3:actual>=180?2:1)});observer.observe(side);const apply=value=>{const width=Math.max(min,Math.min(max,value));db.participantSidebarWidth=width;side.classList.toggle('is-wide-sidebar',width>=120);layout.style.setProperty('--participant-width',width+'px');side.style.setProperty('--participant-columns',width>=270?3:width>=180?2:1);handle.setAttribute('aria-valuenow',width);};if(!db.compactSidebarV2){if(!db.participantSidebarWidth||db.participantSidebarWidth===144)db.participantSidebarWidth=min;db.compactSidebarV2=true}if(!db.sidebarMin80){if(db.participantSidebarWidth===120)db.participantSidebarWidth=80;db.sidebarMin80=true}if(!db.sidebarMin90){if(db.participantSidebarWidth===80)db.participantSidebarWidth=90;db.sidebarMin90=true}if(!db.sidebarDefault180){db.participantSidebarWidth=180;db.sidebarDefault180=true}apply(db.participantSidebarWidth??180);handle.onpointerdown=e=>{if(e.button!==0)return;e.preventDefault();handle.setPointerCapture(e.pointerId);const x=e.clientX,width=db.participantSidebarWidth??min;let moved=false;handle.onpointermove=ev=>{if(!moved&&Math.abs(ev.clientX-x)<4)return;if(!moved&&db.homeSidebarCollapsed)$('#home-side-toggle').click();moved=true;apply(width+ev.clientX-x)};const end=ev=>{if(ev.type==='pointerup'&&!moved)$('#home-side-toggle').click();handle.onpointermove=null;handle.onpointerup=null;handle.onpointercancel=null;persist();if(page==='work')clampWindows()};handle.onpointerup=end;handle.onpointercancel=end};handle.onkeydown=e=>{if(e.key==='Enter'||e.key===' '){e.preventDefault();$('#home-side-toggle').click();return}if(!['ArrowLeft','ArrowRight','Home','End'].includes(e.key))return;e.preventDefault();apply(e.key==='Home'?min:e.key==='End'?max:db.participantSidebarWidth+(e.key==='ArrowRight'?10:-10));persist();if(page==='work')clampWindows()};}

function showExternalConnector(){modal('외부 ChatGPT 연결','<section data-external-connector><div data-mcp-panel></div></section>',root=>mcpUI.mount($('[data-mcp-panel]',root)));}
let savingHelperCharacters=false;
function updateHelperCharacterPresentation(){
 const show=current?.homePreferences?.showHelperCharacters;
 document.documentElement.toggleAttribute('data-hide-helper-characters',show===false);
 const checkbox=$('#settings-helper-characters');
 if(!checkbox)return;
 if(!savingHelperCharacters)checkbox.checked=show!==false;
 checkbox.disabled=show==null||savingHelperCharacters;
}
function openAppSettings(){
 modal('설정',`<div class="app-settings-content"><button type="button" data-external-chatgpt>외부 ChatGPT 연결</button><h3>화면</h3>
 <div class="field"><label for="settings-sidebar-width">사이드바 너비</label><div class="row"><input id="settings-sidebar-width" type="range" min="100" max="360" step="1" value="${db.participantSidebarWidth??144}"><output id="settings-sidebar-value">${db.participantSidebarWidth??144}px</output></div><small>너비에 따라 1~3열로 표시됩니다.</small></div>
 <div class="field"><label><input type="checkbox" id="settings-helper-characters" aria-describedby="settings-helper-characters-help"> 도우미 캐릭터 표현 표시</label><small id="settings-helper-characters-help">도우미 프로필, 고정 카드, 3D 작업실에서 캐릭터 표현을 표시합니다.</small><small role="status" data-helper-character-status hidden></small></div></div>`,root=>{
  root.querySelector('[data-external-chatgpt]').onclick=()=>{root.querySelector('[data-close]').click();showExternalConnector();};
  root.querySelector('#settings-sidebar-width').oninput=e=>{const width=Number(e.target.value);db.participantSidebarWidth=width;const side=document.querySelector('.home-side');side.parentElement.style.setProperty('--participant-width',width+'px');side.style.setProperty('--participant-columns',width>=270?3:width>=180?2:1);side.querySelector('.participant-resizer').setAttribute('aria-valuenow',width);root.querySelector('output').textContent=width+'px';persist();if(page==='work')clampWindows();};
  const checkbox=$('#settings-helper-characters',root),status=$('[data-helper-character-status]',root);
  updateHelperCharacterPresentation();
  if(current?.homePreferences?.showHelperCharacters==null){
   status.hidden=false;
   status.textContent='캐릭터 표시 설정을 읽지 못했습니다.';
  }
  checkbox.onchange=async()=>{
   if(savingHelperCharacters)return;
   const showHelperCharacters=checkbox.checked;
   savingHelperCharacters=true;
   updateHelperCharacterPresentation();
   status.hidden=false;
   status.textContent='저장 중…';
   try{await saveHomePreferences({showHelperCharacters});status.hidden=true;}
   catch{status.textContent='캐릭터 표시 설정을 저장하지 못했습니다.';}
   finally{savingHelperCharacters=false;updateHelperCharacterPresentation();}
  };
 });
}

function setupChatResize(){const bar=document.querySelector('.chatbar');bar.querySelector('.chat-tabs small')?.remove();bar.querySelector('#collapse-chat')?.remove();const handle=document.createElement('div');handle.className='chatbar-resizer';handle.tabIndex=0;handle.setAttribute('role','separator');handle.setAttribute('aria-label','채팅바 높이 조절');handle.setAttribute('aria-orientation','horizontal');bar.prepend(handle);const apply=value=>{const max=Math.max(44,Math.floor(Math.min(bar.parentElement.clientHeight*.7,bar.parentElement.clientHeight-280)));const height=Math.max(44,Math.min(max,value));bar.style.height=height+'px';bar.classList.toggle('is-minimized',height<=48);handle.setAttribute('aria-valuemin','44');handle.setAttribute('aria-valuemax',String(max));handle.setAttribute('aria-valuenow',String(height));return height};let height=apply(db.chatbarHeight||180);let restoreHeight=db.chatbarRestoreHeight||180;handle.onpointerdown=e=>{if(e.button!==0)return;e.preventDefault();const y=e.clientY,initial=bar.getBoundingClientRect().height,wasMinimized=bar.classList.contains('is-minimized');let dragged=false;handle.setPointerCapture(e.pointerId);handle.onpointermove=ev=>{if(!dragged&&Math.abs(ev.clientY-y)<4)return;dragged=true;height=apply(initial+y-ev.clientY);clampWindows()};const finish=event=>{if(!dragged&&event.type!=='pointercancel'){if(wasMinimized)height=apply(restoreHeight);else{restoreHeight=height;height=apply(44)}clampWindows()}if(height>48)restoreHeight=height;db.chatbarRestoreHeight=restoreHeight;handle.onpointermove=null;handle.onpointerup=null;handle.onpointercancel=null;db.chatbarHeight=height;persist()};handle.onpointerup=finish;handle.onpointercancel=finish};handle.onkeydown=e=>{if(!['ArrowUp','ArrowDown','Home','End'].includes(e.key))return;e.preventDefault();height=apply(e.key==='Home'?44:e.key==='End'?innerHeight:e.key==='ArrowUp'?height+10:height-10);db.chatbarHeight=height;persist();clampWindows()}}

// Pagehide can retire the owner while its first read is pending.
v508.start();
busy=true;try{await view.mount();if(view.active){controls();await view.call(current.projectId?'helperList':'globalHelpers',{});}}catch(error){if(error.message!=='view_closed'||view.active)throw error;}finally{busy=false;controls();}if(view.active&&$('#status'))$('#status').textContent='Ready';

const startupLogic=current?.startupLogic,startupScope=current?.projectId;
if(startupLogic){
 while(view.active&&current.projectId===startupScope&&(busy||actualWorkspace.loading))await new Promise(resolve=>setTimeout(resolve,50));
 const generation=view.generation,alive=()=>view.active&&!dirty&&view.generation===generation&&current.projectId===startupScope&&current.startupLogic===startupLogic;
 const openEntry=()=>work(async()=>{
  if(!alive())return false;
  if(current.draft?.id!==startupLogic)await readCurrentView('select',{id:startupLogic},alive);
  await inspectDeclaration(startupLogic);
  if(!alive()||current.declaration?.id!==startupLogic||current.declaration.kind!=='function')throw Error('현재 프로젝트의 진입 기능을 열 수 없습니다.');
  try{await declarationEditors.openAuthorInWork(current.declaration);}
  catch(error){
   const panel=windows.get('blueprint');
   if(error.message==='consumer_error'&&alive()&&panel?.meta.id===startupLogic){
    const status=$('.bp-status',panel.body);
    if(status)status.textContent='진입 기능 원본을 읽지 못했습니다. 검토할 프로젝트 초안이 있으면 먼저 확인하세요.';
    const retry=document.createElement('button');
    retry.dataset.operation='read-startup-logic';
    retry.textContent='진입 기능 다시 읽기';
    retry.onclick=openEntry;
    panel.body.prepend(retry);
   }
   throw error;
  }
 },'',{flushWorkspace:false});
 if(alive())await openEntry();
}

function showReview(){
 const scope=current.projectId,review=view.state.review;if(!review){toast('검토할 변경이 없습니다.');return;}const w=openWindow('review','변경 검토 · '+(review.units?.[0]?.id?.split('::').at(-1)||''),495,390),ids=review.units.map(u=>u.id),additional=review.units.some(u=>u.semantic?.additionalChanges!==false),selected=new Set(ids);
 // Keep Review in the original floating foreground layer, above object Views.
 // Convert its current screen position before leaving the scaled workspace layer.
 if(w.placed){const box=w.el.getBoundingClientRect(),space=$('#workspace').getBoundingClientRect();w.x=box.left-space.left;w.y=box.top-space.top;w.placed=false;w.floatingTabId=null;workspaceRuntime.clampWindow(w);focusWindow(w);saveLayouts();}
 const reviewTitle='변경 검토 · '+review.units[0].id.split('::').at(-1);w.title=reviewTitle;$('.caption strong',w.el).textContent=reviewTitle;w.el.setAttribute('aria-label',reviewTitle);
 const reviewRequired=new Set(review.requiredIds||[]),creationNamespaces=new Set(review.units.filter(u=>u.newDeclaration).map(u=>u.id.split('::')[0])),dependent=review.units.filter(u=>reviewRequired.has(u.id)||u.newDeclaration||creationNamespaces.has(u.id.split('::')[0])&&['project','pack'].includes(u.kind)).map(u=>u.id);
 const groups=[...(dependent.length?[{ids:dependent,label:'관련 원본과 등록 · 함께 선택하는 필수 묶음'}]:[]),...review.units.filter(u=>!dependent.includes(u.id)).map(u=>({ids:[u.id],label:u.id.split('::').at(-1)+' · 전체 변경'}))];
 const value=(v,defined,json)=>defined===false?'직접 설정 없음':v===null||v===undefined?'null':typeof v==='string'?(v===''?'빈 내용':v):json??JSON.stringify(v,null,2);
 const checkbox=(g,index)=>`<input type="checkbox" data-review-group="${index}" data-operation checked aria-label="${esc(g.label)}">`;
 const compact=g=>g.ids.length===1&&!dependent.includes(g.ids[0])&&review.units.find(u=>u.id===g.ids[0]).semantic?.changes?.length===1;
 let advancedOpen=false,acknowledged=false;
 w.body.innerHTML=`<div class="window-content"><span class="tag amber">아직 확정하지 않은 변경</span><h2 style="margin-top:15px">${esc(ids.map(id=>id.split('::').at(-1)).join(' · '))}</h2><p class="small">확정할 변경을 선택하십시오. 같은 객체의 변경은 함께 선택됩니다. 최종 소스는 Confirm에서만 반영됩니다.</p>${groups.map((g,index)=>` ${compact(g)?'':`<label class="change-row">${checkbox(g,index)}<strong>${esc(g.label)}</strong></label>`}${g.ids.map(id=>{const u=review.units.find(u=>u.id===id);return `<section data-semantic-review data-review-unit="${esc(id)}">${u.openingViewOrigin?`<p class="small" data-opening-view-origin>작업자 제안 · ${esc(u.openingViewOrigin.worker)} · 작업 ${esc(u.openingViewOrigin.task)}</p>`: ''}${(u.semantic?.changes||[]).map(c=>`<div class="semantic-change" role="group" aria-label="${esc(c.label)}" data-semantic-change>${compact(g)?checkbox(g,index):''}<strong>${esc(c.label)}</strong><del class="semantic-value" role="group" aria-label="변경 전" data-semantic-before>${esc(value(c.before,c.beforeDefined,c.beforeJson))}</del><span aria-hidden="true">→</span><span class="semantic-value" role="group" aria-label="변경 후" data-semantic-after>${esc(value(c.after,c.afterDefined,c.afterJson))}</span></div>`).join('')}${u.semantic?.additionalChanges!==false?'<p class="small" data-additional-changes>위 항목 외에 추가 변경이 있습니다. 고급 검토에서 전체 변경을 확인해야 합니다.</p>':''}</section>`;}).join('')}`).join('')}<p class="small" data-review-selection-status></p><button type="button" class="secondary" data-review-advanced aria-expanded="false">고급 검토 · 소스 변경 보기</button><div data-review-source hidden></div><div class="actions"><button class="secondary" data-reject>취소</button><button class="secondary" data-operation data-rereview>선택한 변경 다시 검토</button><button class="primary" id="confirm" data-operation data-token="${esc(review.token)}">검토한 변경 Confirm</button></div></div>`;
 for(const unit of review.units){
  const quantities=unit.semantic?.recipeQuantities;
  if(!quantities?.length)continue;
  const summary=document.createElement('section');
  summary.dataset.reviewRecipe=unit.id;
  const heading=document.createElement('h3'),list=document.createElement('ul');
  heading.textContent='레시피 수량 · '+unit.id.split('::').at(-1);
  for(const row of quantities){
   const line=document.createElement('li');
   line.textContent=(row.role==='ingredient'?'재료':'결과')+' · '+row.id+' · '+row.before+' → '+row.after;
   list.append(line);
  }
  summary.append(heading,list);
  w.body.querySelector('.window-content').prepend(summary);
 }
 if(review.status==='conflict'){const tools=document.createElement('div');tools.className='actions';const note=document.createElement('p');note.dataset.reviewConflictNotice='';note.textContent='원본 파일이 바뀌었습니다. 실제 내용을 비교하고 새 Review를 만들어 주십시오.';tools.append(note);for(const unit of review.units){const button=document.createElement('button');button.dataset.operation='source-conflict';button.dataset.reviewConflict=unit.id;button.textContent=unit.id.split('::').at(-1)+' · 실제 파일 비교';button.onclick=async()=>{
 const compared=await conflictsUI.open(unit.id);
 if(compared===true&&windows.get('review')===w)closeWindow('review');
};tools.append(button);}w.body.querySelector('.window-content').prepend(tools);}
 const selection=()=>ids.filter(id=>selected.has(id)),unchanged=()=>selection().length===ids.length;
 const updateSelection=()=>{const same=unchanged(),empty=!selected.size;$('#confirm',w.body).dataset.supported=String(review.status==='ready'&&same&&!empty&&(!additional||acknowledged));$('[data-rereview]',w.body).dataset.supported=String(!same&&!empty);$('[data-review-selection-status]',w.body).textContent=empty?'선택한 변경이 없습니다. 취소하거나 다시 선택하십시오.':!same?'선택이 바뀌었습니다. 선택한 변경을 다시 검토한 뒤 확정하십시오.':'';for(const row of $$('[data-review-unit]',w.body))row.style.opacity=selected.has(row.dataset.reviewUnit)?'':'0.5';controls();};
 for(const check of $$('[data-review-group]',w.body))check.onchange=()=>{for(const id of groups[Number(check.dataset.reviewGroup)].ids){if(check.checked)selected.add(id);else selected.delete(id);}acknowledged=false;const ack=$('[data-advanced-reviewed]',w.body);if(ack)ack.checked=false;updateSelection();};
 $('[data-rereview]',w.body).onclick=()=>work(async()=>{const chosen=selection();if(!chosen.length)throw Error('선택한 변경이 없습니다.');await view.call('reviewGroup',{ids:chosen,target:review.target||current.runTarget});showReview();},'선택한 변경을 다시 검토했습니다. 아직 확정하지 않았습니다.');
 $('[data-review-advanced]',w.body).onclick=()=>{const target=$('[data-review-source]',w.body);advancedOpen=!advancedOpen;if(advancedOpen&&!target.childElementCount){target.innerHTML=review.units.map(u=>`<details open><summary>${esc(u.id)} · 소스 변경</summary><h3>변경 전 소스</h3><pre class="consumer-output" data-source-before>${esc(u.before)}</pre><h3>변경 후 소스</h3><pre class="consumer-output" data-source-after>${esc(u.after)}</pre></details>`).join('')+(additional?'<label><input type="checkbox" data-advanced-reviewed> 추가 변경을 포함한 전체 내용을 확인했습니다.</label>':'');$('[data-advanced-reviewed]',target)?.addEventListener('change',e=>{acknowledged=e.target.checked;updateSelection();});}target.hidden=!advancedOpen;const button=$('[data-review-advanced]',w.body);button.setAttribute('aria-expanded',String(advancedOpen));button.textContent=advancedOpen?'고급 검토 접기':'고급 검토 · 소스 변경 보기';};
 $('[data-reject]',w.body).onclick=()=>closeWindow('review');$('#confirm',w.body).onclick=()=>work(async()=>{if(!unchanged()||!selected.size)throw Error('선택한 변경을 다시 검토해 주십시오.');if(ids.some(id=>conflictInputs.has(current.projectId+'|'+id)))throw Error('미적용 합치기 입력을 먼저 처리하세요.');if(additional&&!acknowledged)throw Error('추가 변경을 고급 검토에서 확인해 주십시오.');await assertBrowserDataApplied(ids);let result;const payload={token:review.token,ids};for(let attempt=0;attempt<3;attempt++){await view.update();if(current.projectId!==scope||windows.get('review')!==w||current.review?.status!=='ready'||current.review?.token!==review.token||!unchanged()||!selected.size||additional&&!acknowledged||ids.some(id=>conflictInputs.has(scope+'|'+id)))throw Error('검토한 범위가 바뀌었습니다. 다시 검토해 주십시오.');try{result=await view.call('confirmGroup',payload);break;}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}if(!result.sourceConfirmed){showReview();throw Error('최종 소스에 반영되지 않았습니다. 컴파일 검증·충돌 상태를 확인하고 초안을 수정한 뒤 다시 Review해 주십시오.');}reviewSelections.delete(current.projectId);closeWindow('review');await declarationEditors.afterAuthorConfirm?.(ids,scope);const properties=windows.get('schema');if(properties&&!properties.el.hidden&&properties.meta.id===current.draft?.id){await view.call('schema',{id:current.draft.id});showSchema();}},'검토한 변경을 최종 소스에 반영했습니다.');updateSelection();
}

// Successful Apply retires the rendered handlers as well as the pending input revision/hash.
function showSchema(schema=view.state.schema,detached=null,refresh=false){
if(!schema){toast('Schema unavailable');return;}
 if(['object','schema'].includes(schema.kind))return detached?elementInstances.show({...detached,schema}):elementEditors.show(schema);elementEditors.reset(windows.get(detached?'editor-'+detached.view:'schema'));
 const scope=current.projectId,revision=schema.revision,w=openWindow(detached?'editor-'+detached.view:'schema','스키마 · '+schema.id,schema.kind==='schema'?660:405,schema.kind==='schema'?390:475,{refresh});if(w.meta.schemaKind!==schema.kind){w.width=schema.kind==='schema'?660:405;w.height=schema.kind==='schema'?390:475;w.meta.schemaKind=schema.kind;clampWindow(w);}w.title=(schema.kind==='schema'?'스키마 · ':'')+schema.id.split('::').at(-1)+(schema.kind==='schema'?'':' · 데이터');$('.caption strong',w.el).textContent=w.title;w.el.setAttribute('aria-label',w.title);w.meta.id=schema.id;if(detached)w.meta.view=detached.view;
 const schemaStamp=JSON.stringify([scope,schema,detached?.view??null]);if(w.schemaRendered===schemaStamp&&$('[data-schema-id]',w.body)?.textContent===schema.id){controls();return w;}
 w.body.innerHTML=`<div class="window-content"><span data-schema-id hidden>${esc(schema.id)}</span>${schema.validation?.status==='invalid'?`<p class="small" data-schema-validation>초안 데이터 형식 오류 · ${esc(schema.validation.code||'SCHEMA_INVALID')}</p>`:''}${schema.kind==='schema'?`<div class="row spread"><div><h2>${esc(schema.id.split('::').at(-1))}${schema.kind==='schema'?' Schema':''}</h2><small>객체 데이터와 View 정의는 별도로 유지</small></div><button class="secondary" data-add>＋ 필드</button></div>`:`<div class="object-header"><span class="obj-icon">◇</span><div><h2>${esc(schema.id.split('::').at(-1))}${schema.kind==='schema'?' Schema':''}</h2><span class="tag">${esc(schema.kind)}</span> <span class="tag ${((detached?.draft||current.draft)?.dirty)?'amber':'green'}" data-dirty>${((detached?.draft||current.draft)?.dirty)?'최종 반영 전 초안':'작업 사본'}</span></div></div>`}${schema.kind==='schema'?'':`<div class="field"><label>이름</label><input value="${esc(schema.id.split('::').at(-1))}" readonly title="선언 ID 이름 변경은 미지원입니다."></div><div class="field" style="margin-top:14px"><label>설명</label><textarea rows="2" data-description aria-label="설명">${esc(schema.description||'')}</textarea></div>`}<div data-schema-fields ${schema.kind==='schema'?'style="overflow:auto;margin-top:20px"':''}></div><div class="editor-note">소유 · ProjectPack<br>ID · ${esc(schema.id)}<br>Save는 작업 사본 저장, Confirm은 검토 후 최종 소스 반영입니다. 설명은 Save 또는 Confirm…을 누르면 공유 초안에 적용됩니다. 이름은 선언 ID입니다.</div><div class="actions">${schema.kind==='schema'?'':'<button class="secondary" data-object-schema>스키마</button>'}<button data-operation data-schema-refresh>현재 값 다시 읽기</button><button class="secondary" data-operation id="semantic-save">Save</button><button class="primary" data-operation id="semantic-review">Confirm…</button></div></div>`;
 $('[data-object-schema]',w.body)?.addEventListener('click',()=>{const origin=schema.rows.find(r=>r.schemaOrigin&&r.schemaOrigin!==schema.id)?.schemaOrigin;if(origin)act('select',{id:origin});else unsupported('스키마','이 객체에서 참조한 스키마 선언이 없습니다.');});
 $('[data-schema-refresh]',w.body).onclick=()=>work(async()=>{if(current.projectId!==scope)throw Error('Schema selection changed');if(detached){await view.call('openEditorView',{view:detached.view,id:schema.id,viewMode:'properties'});w.meta.schemaStamp=null;renderEditorViews();}else{await view.call('schema',{id:schema.id});showSchema();}},'현재 값을 다시 읽었습니다. 미적용 입력은 유지됩니다.');
 w.schemaEdit=async edit=>{if(dirty)throw Error('미적용 소스 입력을 먼저 적용하세요.');if(current.projectId!==scope||(!detached&&view.state.draft?.id!==schema.id))throw Error('Schema selection changed');const prefix=scope+'|'+schema.id+'|'+(detached?'view:'+detached.view+'|':'primary|');if([...schemaInputs.keys()].some(key=>key.startsWith(prefix)))throw Error('이 창의 미적용 입력을 먼저 적용하거나 취소하세요.');if(!schema.textHash)throw Error('현재 원본을 다시 읽으세요.');await view.call(detached?'editViewDeclaration':'editDeclaration',{...(detached?{view:detached.view}:{}),id:schema.id,edit,revision,hash:schema.textHash});if(detached){w.meta.schemaStamp=null;renderEditorViews();}else{await view.call('schema',{id:schema.id});showSchema();}};
 const descriptionKey=scope+'|'+schema.id+'|'+(detached?'view:'+detached.view+'|':'primary|')+'description',descriptionInput=$('[data-description]',w.body),descriptionPending=schemaInputs.get(descriptionKey);
 if(descriptionInput){let descriptionRevision=descriptionPending?.revision??revision,descriptionHash=descriptionPending?(descriptionPending.hash??null):schema.textHash;descriptionInput.value=descriptionPending?.text??schema.description??'';descriptionInput.oninput=()=>{if(descriptionInput.value===(schema.description??''))schemaInputs.delete(descriptionKey);else schemaInputs.set(descriptionKey,{text:descriptionInput.value,revision:descriptionRevision,hash:descriptionHash});};const reset=document.createElement('button');reset.textContent='↺';reset.setAttribute('aria-label','설명을 현재 값으로 되돌리기');reset.dataset.operation='reset-description';reset.onclick=()=>{schemaInputs.delete(descriptionKey);descriptionRevision=revision;descriptionHash=schema.textHash;descriptionInput.value=schema.description??'';};descriptionInput.after(reset);}
 if(descriptionInput){const remove=document.createElement('button');remove.textContent='로컬 설명 제거';remove.dataset.operation='unset-description';remove.dataset.overrideDescription='';remove.dataset.supported=String(schema.descriptionDefined===true);remove.onclick=()=>work(()=>w.schemaEdit({action:'unset-description'}),'설명 재정의를 제거했습니다.');descriptionInput.after(remove);}
 const stageDescription=async()=>{const pending=schemaInputs.get(descriptionKey);if(!pending)return;if(!pending.hash)throw Error('보존한 설명 입력의 원본을 다시 확인하세요. 입력은 유지됩니다.');if(dirty)throw Error('미적용 소스 입력을 먼저 적용하세요. 설명 입력은 유지됩니다.');if(current.projectId!==scope||(!detached&&view.state.draft?.id!==schema.id))throw Error('Schema selection changed');await view.call(detached?'editViewDescription':'editDescription',{...(detached?{view:detached.view}:{}),id:schema.id,value:pending.text,revision:pending.revision,hash:pending.hash});schemaInputs.delete(descriptionKey);w.schemaRendered=null;};
 const pendingFields=()=>[...schemaInputs.keys()].some(key=>key.startsWith(current.projectId+'|'+schema.id+'|')&&!key.endsWith('|description'));
 $('#semantic-save',w.body).onclick=()=>work(async()=>{if(pendingFields())throw Error('필드 입력을 먼저 적용하세요. 입력은 유지됩니다.');await stageDescription();await view.call(detached?'saveEditorView':'saveDraft',detached?{view:detached.view,id:schema.id}:{});if(!detached){await view.call('schema',{id:schema.id});showSchema();}else{w.meta.schemaStamp=null;renderEditorViews();}},'Draft saved; final sources unchanged');$('#semantic-review',w.body).hidden=!!detached;$('#semantic-review',w.body).onclick=()=>work(async()=>{if(dirty||pendingFields())throw Error('미적용 입력을 먼저 적용하세요. 입력은 유지됩니다.');await stageDescription();if([...schemaInputs.keys()].some(key=>key.startsWith(scope+'|'+schema.id+'|')))throw Error('다른 편집창의 미적용 입력을 먼저 처리하세요. 입력은 유지됩니다.');return reviewSelected(schema.id);},'변경 검토가 준비되었습니다. 최종 소스는 유지됩니다.');

 const container=$('[data-schema-fields]',w.body);
 const origins=[...new Set(schema.rows.map(row=>row.schemaOrigin).filter(id=>typeof id==='string'&&id!==schema.id))];if(origins.length){const links=document.createElement('div');links.className='actions';for(const id of origins){const button=document.createElement('button');button.dataset.operation='schema-origin';button.dataset.schemaOrigin=id;button.textContent='필드 정의 스키마 열기 · '+id;button.onclick=()=>openDefinitionTarget(schema,id);links.append(button);}container.append(links);}
 const metadata=Array.isArray(schema.metadata)?schema.metadata:Object.entries(schema.values||{}).filter(([,value])=>value!==null&&['string','number','boolean'].includes(typeof value)).map(([name,value])=>({metadata:true,name,type:typeof value,inputKind:typeof value==='string'?'text':typeof value==='boolean'?'boolean':'number',path:[name],value,writable:true}));
 if(schema.kind==='schema')renderDefinitions(schema,detached,w);
 for(const row of [...(schema.kind==='schema'?[]:schema.rows),...metadata]){
  const key=scope+'|'+schema.id+'|'+(detached?'view:'+detached.view+'|':'primary|')+(row.metadata?'metadata:':'')+JSON.stringify(row.path),pending=schemaInputs.get(key);let baseRevision=pending?.revision??revision,baseHash=pending?(pending.hash??null):schema.textHash;const field=document.createElement('div');field.className='field data-value-field';
  const label=document.createElement('label');label.textContent=row.path.map(part=>typeof part==='number'?'['+part+']':part).join(' / ');field.append(label);field.style.marginTop='14px';field.style.marginLeft=Math.min(48,(row.path.length-1)*12)+'px';
  const simple=['text','number','boolean','reference','function','list','group'].includes(row.inputKind)&&row.writable;field.dataset.fieldPath=JSON.stringify(row.path);field.dataset.fieldMetadata=String(row.metadata===true);
  const baseline=schemaValueText(row),input=schemaValueInput(row,pending?.text??baseline);
  input.dataset.schemaField=row.name;input.dataset.schemaPath=JSON.stringify(row.path);input.dataset.metadata=String(row.metadata===true);input.dataset.supported=String(simple);input.value=pending?.text??baseline;if(input.type==='checkbox')input.checked=input.value==='true';input.disabled=!simple;input.setAttribute('aria-label',row.name);field.append(input);
  const origin=document.createElement('small');origin.dataset.fieldOrigin='';origin.textContent=[row.type,row.metadata?'메타데이터':null,row.origin,row.localOverride?'직접 설정':row.origin?'상속':null,pending&&(pending.revision!==revision||pending.hash!==schema.textHash)?'표시 후 원본 변경 · 입력 보존':null].filter(Boolean).join(' · ');field.append(origin);
  input.oninput=()=>{if(input.type==='checkbox')input.value=String(input.checked);if(input.value===baseline)schemaInputs.delete(key);else schemaInputs.set(key,{text:input.value,revision:baseRevision,hash:baseHash});};
  if(['reference','function'].includes(row.inputKind)){if(simple)referenceGestures.target(input);const link=referenceGestures.link(schema,row.reference,'fieldReference');if(link)field.append(link);}
  if(simple){
   const applyButton=document.createElement('button');applyButton.textContent=!row.localOverride&&row.origin&&['list','group'].includes(row.inputKind)?'현재 값 재정의':'✓';applyButton.setAttribute('aria-label','Apply field');applyButton.dataset.operation='field';
   applyButton.onclick=()=>work(async()=>{if(dirty)throw Error('Apply source input before editing fields');if(current.projectId!==scope||(!detached&&view.state.draft?.id!==schema.id))throw Error('Schema selection changed');const pending=schemaInputs.get(key),hash=pending?pending.hash:baseHash;if(!hash)throw Error('보존한 필드 입력의 원본을 다시 확인하세요. 입력은 유지됩니다.');const valueJson=schemaValueJson(input,row),expected=pending?.revision??revision;await view.call(detached?(row.metadata?'editViewMetadata':'editViewField'):row.metadata?'editMetadata':'editField',{...(detached?{view:detached.view}:{}),id:schema.id,path:row.path,field:row.name,valueJson,revision:expected,hash});schemaInputs.delete(key);w.schemaRendered=null;if(!detached){await view.call('schema',{id:schema.id});showSchema();}else{w.meta.schemaStamp=null;renderEditorViews();}},'Shared field draft updated');field.append(applyButton);
   const reset=document.createElement('button');reset.textContent='↺';reset.setAttribute('aria-label','현재 값으로 되돌리기');reset.dataset.operation='reset-field';reset.onclick=()=>{schemaInputs.delete(key);baseRevision=revision;baseHash=schema.textHash;input.value=baseline;if(input.type==='checkbox')input.checked=baseline==='true';};field.append(reset);
  }else{const note=document.createElement('small');note.textContent=detached&&row.metadata?'메타데이터는 기본 속성창에서 편집합니다.':['list','group'].includes(row.inputKind)?'상속된 부모 값을 먼저 명시적으로 재정의하세요.':'현재 경로는 읽기 전용입니다.';field.append(note);}
  const remove=document.createElement('button');remove.textContent='로컬 값 제거';remove.dataset.operation='unset-field';remove.dataset.overrideRemove=JSON.stringify(row.path);remove.dataset.supported=String(row.localOverride===true&&row.writable===true);remove.onclick=()=>work(()=>w.schemaEdit(row.metadata?{action:'unset-value',field:row.name}:{action:'unset-data',path:row.path}),'값 재정의를 제거했습니다.');field.append(remove);
  if(row.inputKind==='list'&&row.localOverride&&row.writable&&row.state!=='invalid'){let items;try{items=JSON.parse(row.valueJson);}catch{}if(Array.isArray(items)&&items.length>1){const actions=document.createElement('div');actions.className='actions';const index=document.createElement('select');index.dataset.operation='array-index';index.dataset.arrayIndex=JSON.stringify(row.path);index.setAttribute('aria-label',row.name+' 이동할 항목');for(let n=0;n<items.length;n++){const option=document.createElement('option');option.value=String(n);option.textContent=String(n);index.append(option);}actions.append(index);for(const [offset,label] of [[-1,'위로'],[1,'아래로']]){const move=document.createElement('button');move.dataset.operation='array-move';move.dataset.arrayMove=String(offset);move.textContent=label;move.onclick=()=>work(async()=>{const from=Number(index.value),to=from+offset;if(to<0||to>=items.length)throw Error('이동할 배열 위치를 확인하세요.');await w.schemaEdit({action:'move-data',path:row.path,from,to});},'배열 항목을 이동했습니다.');actions.append(move);}field.append(actions);}}
  container.append(field);
 }
 if(detached){const release=document.createElement('button');release.textContent='창 해제';release.dataset.operation='release-view';release.onclick=()=>work(async()=>{if([...schemaInputs.keys()].some(key=>key.startsWith(scope+'|'+schema.id+'|view:'+detached.view+'|')))throw Error('미적용 입력을 먼저 적용하세요.');await view.call('closeEditorView',{view:detached.view,id:schema.id});w.el.remove();windows.delete(w.key);renderRetainedEditors();},'독립 뷰 해제 · 공유 초안 유지');w.body.append(release);}
 w.schemaRendered=schemaStamp;controls();
}

function showHelpers(editing=null){return v508.helper(editing?.agentId,editing);}

function connectionMethodArea(connection,row){
 const methods=connection.methods||[];if(!methods.length)return;
 row.querySelector('[data-connection-methods]')?.remove();const area=document.createElement('section');area.dataset.connectionMethods=connection.id;
 const selected=current.connectionSelection?.connection===connection.id?current.connectionSelection.method:current.connection===connection.id?current.connectionMethod:null;
 area.innerHTML='<h3>연결 방식</h3><p class="small">방식 선택은 설정 초안만 저장합니다. 계정 확인과 실제 전송은 별도 검토합니다.</p>';
 for(const method of methods){const item=document.createElement('article');item.className='field';item.dataset.connectionMethod=method.id;item.innerHTML='<strong>'+esc(method.title)+'</strong><p>'+esc(method.summary)+'</p><p class="small" data-method-status>'+esc(method.status)+'</p>';
 const choose=document.createElement('button');choose.type='button';choose.dataset.operation='connection-method';choose.dataset.methodChoice=method.id;choose.textContent=selected===method.id?'이 방식 선택됨':'이 방식 선택';choose.setAttribute('aria-pressed',String(selected===method.id));choose.dataset.supported=String(current.aiState!=='running');choose.onclick=()=>work(async()=>{await view.call('chooseConnectionMethod',{connection:connection.id,method:method.id});connectionMethodArea(connection,row);},'연결 방식 설정 초안 저장됨 · 호출 없음');item.append(choose);
 const detail=document.createElement('div');detail.dataset.methodDetails=method.id;detail.hidden=selected!==method.id;detail.innerHTML='<p>설정 항목: '+esc((method.fields||[]).join(', '))+'</p><ol>'+(method.steps||[]).map(step=>'<li>'+esc(step)+'</li>').join('')+'</ol>';
 const settings=document.createElement('button');settings.type='button';settings.dataset.operation='connection-settings';settings.dataset.methodSettings=method.id;settings.textContent='이 방식의 설정 편집';settings.onclick=()=>editConnectionSettings(connection.id);
 const bind=document.createElement('button');bind.type='button';bind.dataset.operation='connection';bind.dataset.methodBind=method.id;bind.textContent='저장한 설정으로 연결 선택';bind.dataset.supported=String(current.aiState!=='running');bind.onclick=()=>work(()=>view.call('bindConnection',{connection:connection.id}),'연결 설정 선택됨 · 계정 인증과 실제 호출은 별도 검토');detail.append(settings,bind);
 if(/^https:\/\//.test(method.documentation||'')){const link=document.createElement('a');link.href=method.documentation;link.target='_blank';link.rel='noopener noreferrer';link.textContent='공식 연결 안내';detail.append(link);}
 item.append(detail);area.append(item);
 }
 row.append(area);controls();
}

function showConnections(preferred=null){
 const w=openWindow('connections','AI 연결 팩 · 선택과 설정',500,400);
 w.body.innerHTML='<div class="window-content"><p>설정 선택과 실제 호출 승인은 별개입니다. 메시지는 기존 전송 전 검토에서 별도로 승인합니다.</p><div id="connection-list"></div></div>';
 for(const connection of current.connections||[]){
  const row=document.createElement('div');row.className='field';row.dataset.connectionRow=connection.id;
  const status=document.createElement('p');status.className='small';status.dataset.connectionStatus='';status.textContent=connectionStatus(connection);row.append(status);
  if(!connection.runtimeSupported){const reason=document.createElement('p');reason.className='small';reason.textContent=connection.capabilities?.unsupportedReason||'현재 호스트의 실행 지원이 확인되지 않았습니다.';row.append(reason);}
  const select=document.createElement('button');select.dataset.operation='connection';select.textContent=connectionTitle(connection);select.onclick=()=>connection.id==='Confectory.Agent.Codex::Connection'?openConnectionSettings(connection.id):(connection.methods||[]).length?connectionMethodArea(connection,row):work(()=>view.call('bindConnection',{connection:connection.id}),'연결 팩이 로컬에 선택됨 · 전송 없음');
  const settings=document.createElement('button');settings.dataset.operation='connection-settings';settings.dataset.connectionSettings=connection.id;settings.textContent='설정 편집';settings.title='현재 프로젝트를 숨기고 기존 팩 설정 편집을 엽니다. 작업은 원래 프로젝트에 유지됩니다.';settings.onclick=()=>editConnectionSettings(connection.id);
  row.append(select);if(connection.id!=='Confectory.Agent.Codex::Connection')row.append(settings);$('#connection-list',w.body).append(row);if(connection.id!=='Confectory.Agent.Codex::Connection'&&(connection.methods||[]).length&&(preferred===connection.id||current.connectionSelection?.connection===connection.id||current.connection===connection.id))connectionMethodArea(connection,row);
 }
 controls();
}

function closeActiveProject(){
 const scope=current.projectId;if(!scope)return;
 const active=runWindowsUI.active||current.aiState==='running'||(current.workers||[]).some(row=>['running','dispatching'].includes(row.status))||['building','running'].includes(current.executionState);
 const close=()=>work(async()=>{if(current.projectId!==scope)throw Error('종료 대상 프로젝트가 바뀌었습니다.');await resourcePreviews.flushDrafts();await actualWorkspace.flush();await flushProjectChatDraft();await view.call('closeProject',{confirmed:true});},'프로젝트 완전 종료 · 초안 유지');
 if(!active){close();return;}
 modal('작업 중인 프로젝트 종료',`<p>이 프로젝트의 실행 중인 AI·Worker 또는 프로젝트 실행을 종료하고 완전히 닫을까요?</p><p>계속 작업을 선택하면 현재 작업이 유지됩니다.</p><div class="actions"><button data-keep-project>계속 작업</button><button class="danger" data-confirm-project-close>작업 종료 후 닫기</button></div>`,(root,dismiss)=>{$('[data-keep-project]',root).onclick=dismiss;$('[data-confirm-project-close]',root).onclick=()=>{dismiss();close();};});
}

function showPublicChatInvites(container, permitted){
 for(const [mode, enabled, label] of [
  ['lan',current.lanChat,'LAN 채팅 초대'],
  ['relay',current.relayChat==='host','인터넷 채팅 초대 (시험)']
 ]){
  const existing=container.querySelector(`[data-${mode}-chat-invite]`);
  if(!permitted||!enabled){existing?.remove();continue;}
  if(existing)continue;
  const button=document.createElement('button');
  button.type='button';
  button.className='tag amber';
  button.setAttribute(`data-${mode}-chat-invite`,'');
  button.textContent=label;
  button.onclick=()=>localChatDevelopment.open(`${mode}-issue`);
  container.prepend(button);
 }
}
function clearPublicChatRows(){
 publicChat.container?.querySelector('[data-public-chat-rows]')?.remove();
 publicChat.signature='';
}
function retirePublicChat(){
 publicChat.flight?.abort();publicChat.flight=null;
 publicChat.viewer?.close();
 if(publicChat.container)showPublicChatInvites(publicChat.container,false);
 clearPublicChatRows();
 publicChat.container=null;publicChat.activation='';publicChat.lastCheck=0;
}
function publicChatActive(container,activation,generation){
 return view.active&&view.generation===generation&&view.scope?.projectActivation===activation&&
  container.isConnected&&!$('#chat-inner')?.hidden;
}
function syncPublicChat(force=false){
 localChatDevelopment.update();
 const container=$('#messages'),activation=view.scope?.projectActivation||'',generation=view.generation;
 if(publicChat.container!==container||publicChat.activation!==activation){
  retirePublicChat();publicChat.container=container;publicChat.activation=activation;
 }
 if(!container||!activation||$('#chat-inner')?.hidden||publicChat.flight||
    (!force&&performance.now()-publicChat.lastCheck<1500))return;
 const flight=new AbortController();publicChat.flight=flight;publicChat.lastCheck=performance.now();
 const active=()=>publicChat.flight===flight&&publicChatActive(container,activation,generation);
 view.observe('readPublicChatHistory',{},flight.signal).then(result=>{
  if(!active())return;
  if(result.status!=='available'||result.projectActivation!==activation){
   publicChat.viewer?.close();showPublicChatInvites(container,false);clearPublicChatRows();return;
  }
  showPublicChatInvites(container,true);
  if(publicChat.viewer&&!result.messages.some(row=>
     row.id===publicChat.viewer.messageId&&row.attachmentId===publicChat.viewer.attachmentId))
   publicChat.viewer.close();
  const signature=JSON.stringify(result.messages);
  if(signature===publicChat.signature)return;
  clearPublicChatRows();publicChat.signature=signature;
  if(!result.messages.length)return;
  const group=document.createElement('div');group.dataset.publicChatRows='';group.setAttribute('aria-label','저장된 공용 채팅');
  for(const message of result.messages){
   const row=document.createElement('div');row.className='message';
   const sender=document.createElement('strong');sender.textContent='공용 · '+message.sender;
   const text=document.createElement('span');text.textContent=message.text;
   row.append(sender,text);
   if(message.attachmentId){
    const button=document.createElement('button');button.type='button';button.className='tag amber';button.textContent='YogiBox 보기';
    button.onclick=()=>openPublicChatYogi(container,activation,generation,message);
    row.append(button);
   }
   group.append(row);
  }
  container.prepend(group);
 }).catch(error=>{
  if(active()&&error.message!=='busy'){publicChat.viewer?.close();clearPublicChatRows();}
 }).finally(()=>{if(publicChat.flight===flight)publicChat.flight=null;});
}
function openPublicChatYogi(container,activation,generation,message){
 if(!publicChatActive(container,activation,generation))return;
 publicChat.viewer?.close();
 const mountViewer=(root,close)=>{
  const token={close,abort:new AbortController(),messageId:message.id,attachmentId:message.attachmentId};publicChat.viewer=token;
  root._ownedCleanup=()=>{token.abort.abort();if(publicChat.viewer===token)publicChat.viewer=null;};
  const body=$('[data-public-yogi]',root),active=()=>publicChat.viewer===token&&root.isConnected&&publicChatActive(container,activation,generation);
  const pair={messageId:message.id,attachmentId:message.attachmentId};
  const read=async endpoint=>{
   let result;
   for(let attempt=0;active();attempt++){
    try{result=await view.observe(endpoint,pair,token.abort.signal);break;}
    catch(error){
     if(error.message!=='busy'||attempt===3)throw error;
     await new Promise(resolve=>setTimeout(resolve,35));
    }
   }
   if(!active())return null;
   if(result.status!=='available'||result.projectActivation!==activation||
      result.messageId!==pair.messageId||result.attachmentId!==pair.attachmentId)throw Error('public_chat_unavailable');
   return result;
  };
  const deny=()=>{if(active()){close();toast('현재 프로젝트에서 이 YogiBox를 열 수 없어요.');}};
  body.textContent='YogiBox 읽는 중…';
  read('readPublicChatAttachment').then(result=>{
   if(!result)return;
   const description=document.createElement('p');description.textContent=result.description;description.style.whiteSpace='pre-wrap';
   body.replaceChildren(description);
   for(const item of result.items){
    const row=document.createElement('p');
    if(item.kind==='image'){
     const preview=document.createElement('button');preview.type='button';preview.textContent='이미지 보기';
     preview.onclick=async()=>{
      preview.disabled=true;
      try{
       const image=await read(item.image===0?'readPublicChatFirstImage':'readPublicChatSecondImage');
       if(!image)return;
       if(image.item!==item.item)throw Error('public_chat_image_changed');
       preview.replaceWith(rgbCanvas(image.capture));
      }catch{deny();}
     };
     row.append(preview);
    }else if(item.availability==='available'){
     const reference=document.createElement('button');reference.type='button';reference.textContent=item.id;
     reference.onclick=async()=>{
      if(busy)return;
      try{
       const latest=await read('readPublicChatAttachment');
       if(!latest)return;
       const match=latest.items.find(row=>row.item===item.item&&row.id===item.id&&row.availability==='available');
       if(!match){toast('현재 프로젝트에서 이 EY 참조를 열 수 없어요.');reference.disabled=true;return;}
       close();await act('select',{id:match.id});
      }catch{deny();}
     };
     row.append(reference);
    }else row.textContent='현재 열 수 없는 EY';
    body.append(row);
   }
  }).catch(deny);
 };
 const content='<div class="window-content" data-public-yogi aria-live="polite"></div>';
 if(localChatDevelopment.hosting()){
  const root=document.createElement('section');
  root.className='yogi-readonly-items';
  root.setAttribute('aria-label','YogiBox 보기');
  root.innerHTML=content+'<button type="button">YogiBox 보기 닫기</button>';
  const close=()=>{root._ownedCleanup?.();root.remove();};
  root.lastElementChild.onclick=close;container.prepend(root);mountViewer(root,close);
 }else modal('YogiBox 보기',content,mountViewer);
}

function renderProjectLogs(logs){
 $('#execution-logs').textContent=(logs||[]).join('\n');
}
function showChat(){const scope=current.projectId,body=$('#chat-inner');body.hidden=false;$('#execution-logs').hidden=true;$('#chat').classList.add('selected');$('#logs-tab').classList.remove('selected');if($('#chat-input')){syncPublicChat(true);return;}body.innerHTML=`<div class="messages" id="messages"><div class="message"><strong id="chat-helper">${esc(current.aiHelperId||current.helperProfile?.helper||'')}</strong><span id="chat-output">${esc(current.aiOutput||'')}</span></div></div><form class="chat-compose" id="chat-form"><div class="yogi-attachments" data-local-yogi-preview></div><textarea id="chat-input" maxlength="4096" aria-label="프로젝트 채팅 입력" placeholder="함께 만들 내용을 남겨보세요…">${esc(conversations.get(scope)??current.chatDraft??'')}</textarea><button class="primary" data-operation id="chat-prepare" type="submit" aria-label="메시지 보내기">보내기</button></form>`;
$('#chat-input').oninput=()=>{conversations.set(scope,$('#chat-input').value);const key=scope+'|'+current.helperProfile?.helper;helperTalkGenerations.set(key,(helperTalkGenerations.get(key)||0)+1);};
$('#chat-input').onblur=e=>{if(e.relatedTarget?.closest('#conflict-log,#run,#title,#worker-finder-bubble,.run-window button,[data-window-tab],.workspace-tab-close')){actualWorkspace.schedule();return;}if($('#chat-form').contains(e.relatedTarget)||e.relatedTarget?.closest('.brand')||current.projectId!==scope||busy)return;const value=$('#chat-input')?.value;if(value!==undefined&&value!==current.chatDraft)work(()=>view.call('chatDraft',{value}),'프로젝트 대화 초안 저장됨 · 전송 없음');};
const input=$('#chat-input'),form=$('#chat-form');
 input.addEventListener('dragover',e=>{
  if(e.dataTransfer?.types.includes('application/x-yogibox')&&draftYogiDrag?.input===input&&draftYogiAlive(draftYogiDrag)){
   e.preventDefault();e.dataTransfer.dropEffect='copy';
  }
 });
 input.addEventListener('drop',e=>{
  if(!e.dataTransfer?.types.includes('application/x-yogibox'))return;
  e.preventDefault();
  const drag=draftYogiDrag;
  if(drag?.input!==input||!draftYogiAlive(drag)||e.dataTransfer.getData('application/x-yogibox')!==drag.project)return;
  drag.dropped=true;
  void attachDraftYogi(drag);
 });
 let composing=false;
 input.addEventListener('compositionstart',()=>{composing=true;});
 input.addEventListener('compositionend',()=>{composing=false;});
 projectChatKeys(input,form,()=>composing);
 form.onsubmit=e=>{e.preventDefault();if(composing||e.isComposing||draftYogi?.sending)return;const value=input.value;work(()=>prepareHelperMessage(current.helperProfile?.helper,scope,value),'');};controls();syncPublicChat(true);}

// Present the existing per-request Codex policy without changing its grant or checks.
function projectChatReview(preview,projectTitle,helperName){
 if(preview.kind!=='chat'||preview.connection!=='Confectory.Agent.Codex::Connection'||(preview.pins?.connectionMethod??'local-cli')!=='local-cli')return null;
 const context=preview.helperContext||{},profile=context.profile||{},memory=context.memory||[],common=memory.filter(row=>row.scope==='common').length;
 const verified=preview.canStart===true&&preview.pins?.protocolVerified===true&&preview.diagnostics?.accountVerified===true;
 const status=verified?'설치·계정 정보 확인됨 · 보내기 직전에 다시 확인하며, 바뀌면 중단해요.':'연결 준비 확인이 필요해요. Codex에서 상태를 확인한 뒤 다시 보내세요.';
 const labels={contentApproved:'프로젝트·Helper 문맥과 도구 결과 전송',usageApproved:'모델 사용량·요금 발생에 동의',processApproved:'연결한 Codex 실행',managedCredentialApproved:'연결한 계정 사용',managedConfigurationApproved:'선택한 Codex 설정 읽기',managedStorageApproved:'Codex 작업 데이터·임시 파일 저장'};
 const limits=preview.limits||{},number=(value,unit)=>Number.isInteger(value)&&value>0?esc(value)+unit:null;
 const bounds=[number(limits.turnTimeoutSeconds,'초 대기'),number(limits.maxDynamicToolCalls,'회 도구 호출'),number(limits.maxInputCharacters,'자 입력'),number(limits.maxDisplayedOutputBytes,'바이트 응답 표시')].filter(Boolean);
 const extra=(preview.requirements||[]).some(row=>!Object.hasOwn(labels,row.id));
 return {labels,html:`<p><strong>Codex · ${esc(preview.pins?.model||'선택한 모델')}</strong> · 받는 서비스: OpenAI</p><pre class="consumer-output">${esc(preview.message)}</pre><p>${esc(projectTitle||'현재 프로젝트')}의 Helper 설정·선택된 기억 ${memory.length}개(공통 ${common}개)와 도구 결과를 보내요. 이 프로젝트의 내용을 읽고 초안을 수정할 수 있어요. 다른 프로젝트 접근·최종 반영·프로젝트 실행은 허용하지 않아요.</p><p>한 번 보내도 여러 모델 호출·재시도가 생길 수 있어요. 사용량에 따라 요금이 발생하며, 금액 상한은 보장되지 않아요.</p><p data-chat-readiness>${status}</p><details><summary>보낼 Helper 설정·기억 보기</summary><p>Helper: ${esc(helperName||'선택한 Helper')}</p><p>역할: ${esc(profile.speciality||'')}</p><p>성격: ${esc(profile.personality||'')}</p>${memory.map(row=>`<p>${row.scope==='common'?'공통 기억':'프로젝트 기억'}</p><pre class="consumer-output">${esc(row.text)}</pre>`).join('')||'<p>전송할 기억이 없어요.</p>'}</details><details><summary>요청 제한 보기</summary><p>${bounds.length?'최대 '+bounds.join(' · '):'요청 제한은 연결 설정에 따릅니다.'}</p><p>시간·도구 제한은 요금 상한을 보장하지 않아요.</p></details>${extra?'<p>추가 권한이 있어요. 아래 설명을 확인한 뒤 각각 선택하세요.</p>':''}`};
}
function showPreview(){
 const preview=current.aiPreview;if(!preview)return;const w=openWindow('ai-preview','AI 전송 전 검토',640,500),token=preview.token;if($('.augment-overlay')){$('#workspace').append(w.el);workspaceRuntime.focusWindow(w);}
 const chatReview=projectChatReview(preview,current.title,helpers.find(row=>row.id===preview.helperContext?.helper)?.name);
 w.body.innerHTML=`<div class="window-content">${chatReview?.html??`<p>${esc(preview.connection)} · ${esc(preview.kind)} · ${esc(preview.target||'')}</p><pre class="consumer-output">${esc(preview.message)}</pre><p>${esc(preview.rights)}</p>${preview.nodeAssignment?'<details open data-node-approval><summary>이번 전송의 노드 정의와 범위</summary><pre class="consumer-output">'+esc(JSON.stringify(preview.nodeAssignment,null,2))+'</pre><p>도구는 이 노드만 읽고 수정합니다. Helper 기억은 이번 노드 요청에 보내지 않습니다.</p></details>':'<details><summary>이번 전송의 Helper 범위와 기억</summary><pre class="consumer-output">'+esc(JSON.stringify(preview.helperContext,null,2))+'</pre></details>'}<details><summary>모델·호출 제한</summary><pre class="consumer-output">${esc(JSON.stringify({pins:preview.pins,limits:preview.limits},null,2))}</pre></details>${preview.diagnostics?.checks?.length?'<details open data-connection-diagnostics><summary>연결 진단</summary>'+preview.diagnostics.checks.map(check=>'<p>'+esc(check.label)+': '+esc(check.status)+'</p>').join('')+'</details>':''}<p>${esc((preview.disclosures||[]).join(' '))}</p>`}<div id="permission-choices"></div><p>${preview.canStart?'':esc(preview.blockedReason||'이 대상에서 실행 지원이 확인되지 않았습니다.')}</p><button data-operation id="ai-start" data-token="${esc(token)}" data-supported="false">승인한 내용으로 시작</button><button data-operation id="cancel-preview">검토 취소</button></div>`;
 for(const requirement of preview.requirements||[]){const label=document.createElement('label'),input=document.createElement('input');input.type='checkbox';input.dataset.permission=requirement.id;input.dataset.operation='permission-choice';input.checked=preview.approvals?.[requirement.id]===true;input.onchange=()=>work(async()=>{await view.call('permission',{token,id:requirement.id,approved:input.checked});previewControls();},'이번 전송 권한 선택됨 · 아직 전송 없음');label.append(input,document.createTextNode(chatReview?.labels[requirement.id]||(chatReview?'추가 권한: ':'')+(requirement.label||requirement.id)));$('#permission-choices').append(label);}
 $('#ai-start').onclick=()=>work(async()=>{if(current.aiPreview?.token!==token)throw Error('전송 검토가 변경되었습니다. 다시 검토하세요.');await view.call('startAI',{token});closeWindow('ai-preview');},preview.kind==='adoption-record'?'로컬 채택 기록 확인됨 · 전송 없음':'승인된 AI 요청 시작됨 · 최종 소스 반영은 별도 검토');$('#cancel-preview').onclick=()=>work(async()=>{await view.call('cancelPreview',{});closeWindow('ai-preview');},'검토 취소됨 · 전송 없음');previewControls();controls();updateHelperPresentations();
}
function previewControls(){const button=$('#ai-start'),preview=current?.aiPreview;if(!button)return;button.dataset.supported=String(button.dataset.token===preview?.token&&preview?.canStart===true&&(preview.requirements||[]).every(r=>preview.approvals?.[r.id]===true));button.disabled=busy||button.dataset.supported==='false';}
function showAugment(refresh=false){const space=$('#workspace');if(!space)return;let w=windows.get('augment');if(!w){const el=document.createElement('section');el.className='augment-overlay';el.setAttribute('role','dialog');el.setAttribute('aria-label','증강 선택');space.append(el);w={key:'augment',el,body:el,meta:{},overlay:true};windows.set('augment',w);}w.meta.snapshot=JSON.stringify(current.augment);const batch=current.augment,cards=batch?.cards||[],custom=batch?.customCards||[],scope=current.projectId;w.body.innerHTML=`<div class="augment-panel"><header class="augment-heading"><h2>${esc(batch?.reason||'어떤 방향으로 프로젝트를 확장할까요?')}</h2></header><div class="augment-grid">${cards.length?cards.map((card,i)=>`<article class="augment-card" data-grade="${esc(card.rarity)}" style="--card-order:${i}"><small class="augment-grade">${esc(card.rarity||'')}</small><h3>${esc(card.title||card.coreIdea||card.idea||card.id)}</h3><p>${esc(card.summary||'')}</p><div class="tags">${(card.tags||[]).map(t=>`<span class="tag">${esc(t)}</span>`).join('')}</div><small>${esc(card.effort||'')} ${esc(card.risk||'')}</small><button class="primary" data-operation data-card="${esc(card.id)}" data-supported="${card.eligibility==='current'&&batch?.canCustom===true}">이 방향 선택</button></article>`).join(''):'<p class="augment-empty">아직 생성된 증강이 없어요.</p>'}</div>${batch?.localBlocked?`<p class="editor-note" data-local-proposal-blocked>${esc(batch.localBlocked)}</p>`:''}<section data-custom-proposals><h3>내가 쓴 제안 · ${batch?.customCount||0}</h3>${(batch?.customCount||0)>32?`<div class="actions"><button data-operation data-custom-page="${(batch?.customPage||0)-1}" data-supported="${(batch?.customPage||0)>0}">더 최근 제안</button><small>${(batch?.customPage||0)+1} / ${Math.max(1,Math.ceil((batch?.customCount||0)/32))} 페이지 · 최신 묶음부터</small><button data-operation data-custom-page="${(batch?.customPage||0)+1}" data-supported="${((batch?.customPage||0)+1)*32<(batch?.customCount||0)}">이전 제안</button></div>`:''}${custom.map(card=>`<article class="augment-card"><h4>${esc(card.summary)}</h4><small>범위: ${(card.targets||[]).map(esc).join(', ')} · ${esc(card.eligibility)}</small><div class="actions"><button data-operation data-card="${esc(card.id)}" data-supported="${card.eligibility==='current'&&batch?.canCustom===true}">작업으로 선택</button><button data-operation data-custom-discard="${esc(card.id)}">보관하기</button></div></article>`).join('')}</section><footer class="augment-footer"><button class="secondary augment-reroll" data-operation id="reroll">↻ 리롤</button><div class="augment-footer-actions"><button data-close>취소</button><button data-defer>보류하기</button><button data-operation data-custom-propose data-supported="${batch?.canCustom===true}">내 제안</button><button data-operation data-propose>Helper에 제안 요청</button><button data-operation data-skip-proposals data-supported="${!!batch?.batch&&batch?.canCustom===true&&batch?.state!=='running'}">현재 생성 제안 비우기</button></div></footer></div>`;
const prepare=()=>work(async()=>{if(current.projectId!==scope)throw Error('프로젝트 범위가 바뀌었습니다.');await view.call('prepareAI',{kind:'proposals',target:current.draft?.id,message:directions.get(scope)||''});showPreview();},'증강 방향 검토 준비됨 · 호출 없음');$('#reroll').onclick=()=>modal('증강 리롤 검토',`<p>새 실제 제안 생성은 기존 전송 전 검토와 별도 승인이 필요합니다. 횟수 제한이나 자동 다음 제안은 설정하지 않습니다.</p><button data-review-proposals class="primary">새 제안 요청 검토</button>`,(r,close)=>{$('[data-review-proposals]',r).onclick=()=>{close();prepare();};});$('[data-defer]',w.body).onclick=()=>closeWindow('augment');const dismiss=$('[data-close]',w.body);dismiss.textContent='닫기 · 제안 유지';dismiss.title='현재 제안과 작업을 보존하고 창을 닫습니다.';dismiss.onclick=()=>closeWindow('augment');$('[data-propose]',w.body).onclick=()=>modal('증강 제안하기',`<form class="stack"><label for="augment-direction">어떤 변화를 제안하고 싶나요?</label><textarea id="augment-direction" rows="4" maxlength="2048" required>${esc(directions.get(scope)||'')}</textarea><button class="primary" type="submit">제안하기</button></form>`,(r,close)=>{$('#augment-direction',r).oninput=e=>{directions.set(scope,e.target.value);actualWorkspace.schedule();};$('form',r).onsubmit=e=>{e.preventDefault();directions.set(scope,$('#augment-direction',r).value);close();prepare();};});$('[data-custom-propose]',w.body).onclick=()=>modal('내 증강 제안',`<form class="stack"><p>범위: ${esc(batch?.targets?.[0]||current.draft?.id||'선언을 선택하세요.')}</p><label>제안 내용<textarea data-custom-text rows="4" maxlength="2048" required></textarea></label><p>이 컴퓨터의 제안 이력에 저장합니다. 작업으로 선택하면 준비 상태의 Worker가 생깁니다.</p><button data-operation class="primary" type="submit">제안 저장</button></form>`,(r,close)=>{$('form',r).onsubmit=e=>{e.preventDefault();const text=$('[data-custom-text]',r).value,commandID=crypto.randomUUID(),target=batch?.targets?.[0]||current.draft?.id;work(async()=>{if(current.projectId!==scope)throw Error('프로젝트 범위가 바뀌었습니다.');await view.call('customProposal',{target,commandID,text});close();showAugment();},'내 제안 저장됨 · 전송 없음');};});
 $('[data-skip-proposals]',w.body).onclick=()=>modal('현재 생성 제안 비우기',`<p>보고 있는 생성 제안 묶음을 비우고 이력을 보존합니다. 선택한 작업과 직접 쓴 제안은 유지됩니다.</p><button data-operation data-confirm-skip>현재 묶음 비우기</button>`,(r,close)=>{$('[data-confirm-skip]',r).onclick=()=>work(async()=>{if(current.projectId!==scope)throw Error('프로젝트 범위가 바뀌었습니다.');await view.call('skipProposals',{commandID:crypto.randomUUID(),batch:batch.batch,text:'Explicitly cleared current generated proposals'});close();showAugment();},'현재 제안 묶음 비움 · 이력 유지');});
 for(const button of $$('[data-custom-page]',w.body))button.onclick=()=>work(async()=>{if(current.projectId!==scope)throw Error('프로젝트 범위가 바뀌었습니다.');await view.call('customProposalPage',{page:Number(button.dataset.customPage)});showAugment();},'보존된 내 제안 목록 · 전송 없음');
 for(const button of $$('[data-custom-discard]',w.body))button.onclick=()=>work(async()=>{if(current.projectId!==scope)throw Error('프로젝트 범위가 바뀌었습니다.');await view.call('discardCustom',{commandID:crypto.randomUUID(),card:button.dataset.customDiscard});showAugment();},'내 제안 보관됨 · 선택한 작업 유지');
 $$('[data-card]',w.body).forEach(b=>b.onclick=()=>work(async()=>{await view.call('selectCard',{card:b.dataset.card});showAugment();},'Worker 작업 선택됨'));w.el.onkeydown=e=>{if(e.key==='Escape'){e.stopPropagation();closeWindow('augment');}};controls();}
const workerEvidence=new Map(),workerSourceSelections=new Map();
function restoreWorkerPanel(id){const w=openWindow('worker','Worker 기록 조회',580,480,{refresh:true,meta:{workerId:id}});w.body.innerHTML='<div class="window-content">실제 프로젝트 Worker 기록을 조회하고 있습니다. 승인과 실행은 재생하지 않습니다.</div>';if(!panelInspection){const scope=current.projectId;panelInspection=(async()=>{while(busy||actualWorkspace.loading)await new Promise(resolve=>setTimeout(resolve,50));if(current.projectId!==scope)return;await work(()=>view.call('inspectPanels',{}),'실제 Worker 기록 조회 · 실행 없음');if(current.projectId!==scope)return;const worker=(current.workers||[]).find(row=>row.id===id);if(worker){showWorker(worker,true);}else{w.body.innerHTML='<div class="window-content">이 실제 Worker ID의 현재 기록을 확인할 수 없습니다. 자동 생성·실행하지 않습니다.</div>';}})().finally(()=>panelInspection=null);}return w;}
function showWorker(worker,refresh=false){
 const scope=current.projectId,key=scope+'|'+worker.id,w=openWindow('worker','Worker 상태 · '+worker.id,580,480,{refresh});w.meta.workerId=worker.id;w.meta.snapshot=JSON.stringify([worker,current.aiOwnerAvailable,current.planningOwnerAvailable,current.connection,current.augment?.canCustom]);const checked=workerSourceSelections.get(key)||new Set();
 w.body.innerHTML=`<div class="window-content"><h2>${esc(worker.id)}</h2><p>${esc(worker.ownerHelper||'')} · ● ${esc(worker.status)}${worker.assignedNode?' · '+esc(worker.assignedNode):''} · 채택 기록 ${esc(worker.adoptionState||'none')}</p><pre class="consumer-output">${esc(JSON.stringify({kind:worker.taskKind,assignedNode:worker.assignedNode,goal:worker.goal,stage:worker.stage,completion:worker.completion,progress:worker.progress,blocker:worker.blocker},null,2))}</pre><div class="actions"><button data-operation id="worker-prepare">작업 전 검토</button><button data-operation id="worker-cancel-ready" data-supported="${worker.status==='ready'&&current.planningOwnerAvailable&&current.augment?.canCustom===true}">준비 작업 취소</button><button data-operation id="worker-stop" data-supported="${current.aiOwnerAvailable&&['running','dispatching'].includes(worker.status)}">작업 중지</button><button data-operation id="worker-recover">새 복구 작업 검토</button><button data-operation id="worker-adoption-record">채택 기록 검토</button></div><h3>이 Worker의 기록된 미반영 변경</h3><div id="worker-source-list"></div><button data-operation id="worker-review">선택한 변경 Review</button><p>초안과 진행 상태는 유지됩니다. Source Confirm과 작업 채택·완료 기록은 구분합니다. Worker 개별 채팅은 제공하지 않습니다.</p></div>`;
 for(const id of [...(worker.changedIds||[]),...(worker.supportingDraftIds||[]).filter(id=>!(worker.changedIds||[]).includes(id))]){const label=document.createElement('label'),input=document.createElement('input');input.type='checkbox';input.dataset.workerSource=id;input.checked=checked.has(id);input.onchange=()=>{const selected=workerSourceSelections.get(key)||new Set();input.checked?selected.add(id):selected.delete(id);workerSourceSelections.set(key,selected);};label.append(input,document.createTextNode(id+((worker.supportingDraftIds||[]).includes(id)?' · 함께 검토할 사용자 변경':'')));$('#worker-source-list').append(label);}
 const run=async(endpoint)=>{if(current.projectId!==scope)throw Error('Worker project changed');await view.call(endpoint,{task:worker.id});};
 $('#worker-cancel-ready').onclick=()=>work(async()=>{if(current.projectId!==scope)throw Error('Worker project changed');await view.call('cancelReadyWorker',{task:worker.id,commandID:crypto.randomUUID(),reason:'Explicitly cancelled before execution'});},'준비 작업 취소됨 · 실행/원본 변경 없음');
 $('#worker-prepare').onclick=()=>work(async()=>{await run('prepareWorker');showPreview();},'Worker 전송 전 검토');$('#worker-stop').onclick=()=>work(async()=>{
  await run('stopWorker');
  const status=current.projectId===scope?current.workers?.find(row=>row.id===worker.id)?.status:null;
  if(status==='cancelled')toast('Worker 중지 확인됨 · 초안 유지');
  else if(['running','dispatching'].includes(status))toast('Worker 중지 요청됨 · 소유자 확인 대기');
  else toast('Worker의 현재 상태를 확인해 주세요 · 초안 유지');
 },'');
 $('#worker-recover').textContent=worker.assignedNode?'현재 노드로 새 Task 검토':'새 복구 작업 검토';$('#worker-recover').onclick=()=>worker.assignedNode?nodeTasksUI.open(0,worker.assignedNode):work(async()=>{await run('recoverWorker');showPreview();},'별도 복구 작업 검토 · 자동 재실행 없음');$('#worker-adoption-record').onclick=()=>work(async()=>{await run('inspectAdoption');showPreview();},'로컬 채택 기록 검토 · 전송 없음');
 $('#worker-review').onclick=()=>work(async()=>{if(dirty||[...schemaInputs.keys(),...blueprintInputs.keys()].some(key=>key.startsWith(scope+'|')))throw Error('미적용 입력을 먼저 적용하세요. 입력은 유지됩니다.');const ids=$$('[data-worker-source]:checked').map(input=>input.dataset.workerSource);if(!ids.length)throw Error('검토할 실제 변경을 선택하세요');await view.call('reviewWorker',{task:worker.id,ids,target:targetChoices.get(current.projectId)||current.runTarget});showWorkerReview(worker);},'Worker 변경 검토 · 아직 최종 반영 없음');if(!current.aiOwnerAvailable){const local=current.planningOwnerAvailable;w.body.insertAdjacentHTML('afterbegin',local?'<p class="editor-note">로컬 제안으로 준비한 작업입니다. 연결한 AI로 작업 전 검토를 열면 모델과 내용을 확인한 뒤 별도로 전송을 승인할 수 있습니다.</p>':'<p class="editor-note">저널의 실제 상태입니다. 실행 소유자가 복원되지 않아 승인·실행·채택 동작은 사용할 수 없습니다. 자동 재실행하지 않습니다.</p>');for(const b of $$('#worker-prepare,#worker-stop,#worker-recover,#worker-adoption-record,#worker-review',w.body)){b.dataset.supported='false';b.disabled=true;}if(local&&worker.status==='ready'&&current.augment?.canCustom===true)$('#worker-cancel-ready',w.body).dataset.supported='true';if(local&&current.connection&&worker.status==='ready'){$('#worker-prepare',w.body).dataset.supported='true';$('#worker-prepare',w.body).textContent='연결한 AI로 작업 전 검토';}}if(worker.assignedNode&&current.planningOwnerAvailable){$('#worker-recover',w.body).dataset.supported='true';}controls();
}
function workerReviewIsCurrent(binding){
 return !!binding&&current?.projectId===binding.scope&&current.selectedWorkerId===binding.task&&
  current.review?.status==='ready'&&current.review.token===binding.token;
}
function showWorkerReview(worker){
 const review=current.review;if(!review)return;const scope=current.projectId,key=scope+'|'+worker.id,token=review.token,ids=review.units.map(unit=>unit.id),w=openWindow('worker-review','Worker 변경 채택 검토',680,510);
 const binding={scope,task:worker.id,token};
 w.reviewBinding=binding;
 w.body.innerHTML=`<div class="window-content"><h2>${esc(worker.goal||worker.id)}</h2><p>${esc(review.status)} · ${ids.length}개 소스 · 채택은 기존 컴파일 검증과 기록 계약을 따릅니다.</p>${worker.assignedNode?'<p>Worker 범위: '+esc(worker.assignedNode)+'. 함께 선택한 graph·계약 변경은 사용자가 별도로 검토하며 이 Worker의 작성으로 기록하지 않습니다.</p>':''}${review.units.map(unit=>`<details><summary>${esc(unit.id)} · 고급 변경 보기</summary><label>Before</label><pre class="consumer-output">${esc(unit.before)}</pre><label>After</label><pre class="consumer-output">${esc(unit.after)}</pre></details>`).join('')}<label>실제로 확인한 작업 결과와 남은 실행 검증</label><textarea id="worker-goal-evidence" maxlength="4096">${esc(workerEvidence.get(key)||'')}</textarea><button data-operation id="worker-adopt" data-supported="${review.status==='ready'}">검토한 변경 Confirm 및 작업 채택 기록</button><p>Source Confirm만으로 목표 달성이나 실행 검증이 만들어지지 않습니다. 확인한 근거를 명시하세요.</p></div>`;
 $('#worker-goal-evidence').oninput=()=>workerEvidence.set(key,$('#worker-goal-evidence').value);$('#worker-adopt').onclick=()=>work(async()=>{if(!workerReviewIsCurrent(binding)||dirty||[...schemaInputs.keys(),...blueprintInputs.keys()].some(key=>key.startsWith(scope+'|')))throw Error('선택·검토·입력이 바뀌었습니다. 입력을 적용하고 다시 검토하세요.');await view.call('adoptWorker',{task:worker.id,token,ids,goalEvidence:$('#worker-goal-evidence').value});workerEvidence.delete(key);closeWindow('worker-review');},'검토한 소스 채택 및 기존 완료 기록 검증됨 · 실행 제한은 명시한 근거대로 유지');controls();
}


// Only a live drag from the sealed package in this view can create a local draft preview.
function sealedYogiKey(box){
 if(!box?.sealed||!box.items.length)return '';
 return JSON.stringify([box.text,box.items.map(item=>[item.item,item.kind,item.capture?.hash??item.contentHash])]);
}
function draftYogiAlive(owner){
 return view.active&&current.projectId===owner.project&&view.generation===owner.generation&&
  view.scope?.projectActivation===owner.activation&&owner.input.isConnected&&!$('#chat-inner')?.hidden;
}
function retireDraftYogi(){
 draftYogiDrag=null;
 clearDraftYogi();
}
function clearDraftYogi(){
 const previous=draftYogi;draftYogi=null;
 previous?.abort.abort();previous?.close?.();
 $('[data-local-yogi-preview]')?.replaceChildren();
}
function startDraftYogiDrag(box){
 const input=$('#chat-input'),key=sealedYogiKey(box),activation=view.scope?.projectActivation;
 draftYogiDrag=input&&!$('#chat-inner')?.hidden&&activation&&key
  ? {input,key,activation,project:current.projectId,generation:view.generation,dropped:false}:null;
 return !!draftYogiDrag;
}
async function attachDraftYogi(drag){
 if(draftYogi?.sending||sealedYogiKey(current.yogi)!==drag.key)return;
 clearDraftYogi();
 const owner={...drag,abort:new AbortController()};draftYogi=owner;
 const alive=()=>draftYogi===owner&&draftYogiAlive(owner);
 const read=async input=>{
  for(let attempt=0;alive();attempt++){
   try{return await view.observe('readLocalYogiPreview',input,owner.abort.signal);}
   catch(error){if(error.message!=='busy'||attempt===3)throw error;await new Promise(resolve=>setTimeout(resolve,35));}
  }
 };
 try{
  const {package:packagePreview,fingerprint,creator}=await read({});
  if(!alive()||sealedYogiKey(packagePreview)!==owner.key)throw Error('sealed_yogi_changed');
  for(const item of packagePreview.items){
   if(item.kind!=='image')continue;
   const capture=await read({item:item.item});
   if(!alive()||capture?.hash!==item.capture.hash||capture.width!==item.capture.width||capture.height!==item.capture.height)
    throw Error('sealed_yogi_image_changed');
   item.capture=capture;
  }
  if(!alive()||sealedYogiKey(current.yogi)!==owner.key)throw Error('sealed_yogi_changed');
  const tray=$('[data-local-yogi-preview]'),chip=document.createElement('div');
  chip.className='yogi-attachment';
  const button=document.createElement('button'),remove=document.createElement('button');
  button.type=remove.type='button';button.textContent='YogiBox 로컬 미리보기';remove.textContent='×';
  remove.setAttribute('aria-label','YogiBox 첨부 제거');
  button.onclick=()=>{
   if(!alive())return;
   modal('YogiBox 로컬 미리보기','<div class="window-content yogi-readonly-items" data-draft-yogi-items></div>',(root,close)=>{
    owner.close=close;
    root._ownedCleanup=()=>{if(owner.close===close)owner.close=null;};
    const list=$('[data-draft-yogi-items]',root),description=document.createElement('p');
    description.textContent=packagePreview.text;list.append(description);
    for(const item of packagePreview.items){
     const row=document.createElement('p');
     row.textContent=item.kind==='image'?'LaY · '+item.capture.width+' × '+item.capture.height:'EY · '+item.id;
     if(item.kind==='image')row.append(rgbCanvas(item.capture));
     list.append(row);
    }
   });
  };
  remove.onclick=()=>{clearDraftYogi();owner.input.focus({preventScroll:true});};
  chip.append(button,remove);
  if(creator){
   const send=document.createElement('button');
   send.type='button';send.className='primary';send.textContent='공용으로 보내기';
   send.onclick=()=>work(async()=>{
    if(!alive()||owner.sending)return false;
    const text=owner.input.value;
    if(!text.trim()||text.length>2048||text.includes('\0')){
     toast('공용 메시지는 1자 이상, 2048자 이하로 입력해 주세요.');return false;
    }
    if(owner.submission?.text!==text)
     owner.submission={id:crypto.randomUUID().replaceAll('-',''),fingerprint,text};
    owner.sending=send.disabled=remove.disabled=true;
    try{
     let reply;
     for(let attempt=0;alive();attempt++){
      try{reply=await view.transient('sendLocalYogiPreview',owner.submission,owner.abort.signal);break;}
      catch(error){
       if(error.message!=='busy'||attempt===3)throw error;
       await new Promise(resolve=>setTimeout(resolve,35));
      }
     }
     if(!alive())return false;
     if(reply?.status!=='committed')throw Error('public_yogi_not_committed');
     clearDraftYogi();
     if(owner.input.value===text){
      owner.input.value='';conversations.set(owner.project,'');actualWorkspace.schedule();
      try{await flushProjectChatDraft();}catch{
       toast('공용 메시지는 저장됐습니다. 로컬 초안 정리를 확인하지 못했어요.');
       syncPublicChat(true);return false;
      }
     }
     syncPublicChat(true);
    }catch{
     if(alive())toast('공용 전송을 확인하지 못했어요. 본문과 첨부는 유지됩니다.');
     return false;
    }finally{owner.sending=send.disabled=remove.disabled=false;}
   },'공용 메시지와 YogiBox를 저장했습니다.',{flushWorkspace:false});
   chip.append(send);
  }
  tray.replaceChildren(chip);
 }catch{
  if(draftYogi===owner){const show=alive();clearDraftYogi();if(show)toast('봉인된 YogiBox 미리보기를 읽지 못했어요.');}
 }
}
function yogiOpenIcon(){return '<svg viewBox="0 0 32 32" aria-hidden="true"><path d="m5 13 11 5 11-5v12l-11 5-11-5Z" fill="#bb874e"/><path d="m5 13-4-6 11-5 4 6 4-6 11 5-4 6-11 5Z" fill="#e8ba7c"/><path d="m5 13 11-5 11 5-11 5Z" fill="#68462c"/><path d="M16 18v12" stroke="#edc88e"/></svg>'}
function openLocalYogi(captureRequested=false){
 const scope=current.projectId;
 return work(async()=>{
  await view.call('yogi',{action:'show'});
  if(current.projectId!==scope)return false;
  const box=current.yogi;
  if(captureRequested)startYogiSelection();
  else if(box?.sealed||box?.items?.length||box?.pending?.length||box?.interrupted?.length||box?.text)showYogi();
  else startYogiSelection();
 },'로컬 Yogi 선택 · Esc 취소');
}
function startYogiSelection(){if(yogiSelectionCleanup){yogiSelectionCleanup();return;}const scope=current.projectId,cursor=document.createElement('div'),outline=document.createElement('div');cursor.className='yogi-cursor';cursor.textContent='📦';outline.className='yogi-selection';document.body.append(cursor,outline);document.body.classList.add('yogi-capturing');let down=null;const eligible=e=>!e.target.closest('.yogi-clipboard,.yogi-cursor,.yogi-selection,#yogi');const candidate=e=>{const node=e.target.closest('[data-object],.window');if(!node)return null;const panel=node.matches('.window')?windows.get(node.dataset.key):null;return {node,panel,id:panel?.meta.id||node.dataset.object};};const draw=r=>Object.assign(outline.style,{display:'block',left:r.left+'px',top:r.top+'px',width:r.width+'px',height:r.height+'px'});const rect=(x,y)=>({left:Math.min(down.x,x),top:Math.min(down.y,y),width:Math.abs(x-down.x),height:Math.abs(y-down.y)});const move=e=>{cursor.style.left=e.clientX+14+'px';cursor.style.top=e.clientY+14+'px';if(down)draw(rect(e.clientX,e.clientY));else{const item=candidate(e);if(item?.id)draw(item.node.getBoundingClientRect());else outline.style.display='none';}};const press=e=>{if(e.button!==0||!eligible(e))return;e.preventDefault();e.stopImmediatePropagation();down={x:e.clientX,y:e.clientY,pointerId:e.pointerId,item:candidate(e)};};const release=e=>{if(!down||down.pointerId!==e.pointerId)return;e.preventDefault();e.stopImmediatePropagation();const area=rect(e.clientX,e.clientY),item=down.item;cleanup();work(async()=>{if(current.projectId!==scope)throw Error('프로젝트 범위가 바뀌었습니다.');if(!item?.id)throw Error('실제 의미 객체나 소유한 편집창을 선택하세요.');if(Math.hypot(area.width,area.height)>5){if(!item.panel)throw Error('영역 이미지는 소유한 편집창에서 선택하세요.');await captureYogiRegion(item.panel,area);}else{if(current.draft?.id!==item.id){if(dirty)throw Error('미적용 소스 입력을 먼저 적용하세요.');await view.call('select',{id:item.id});}await view.call('yogi',{action:'exactly',id:item.id});}showYogi();},'선택 영역이 로컬 Yogi에 담김 · 전송 없음');};const key=e=>{if(e.key==='Escape'){e.preventDefault();e.stopImmediatePropagation();cleanup();}};const cancel=e=>{e.preventDefault();cleanup();};function cleanup(){for(const [event,fn] of [['pointermove',move],['pointerdown',press],['pointerup',release],['keydown',key],['contextmenu',cancel]])document.removeEventListener(event,fn,true);cursor.remove();outline.remove();document.body.classList.remove('yogi-capturing');yogiSelectionCleanup=null;
 // The browser can still dispatch a click from the selection press after cleanup, including after Escape.
 if(down){
  const pointerId=down.pointerId,controller=new AbortController(),options={capture:true,signal:controller.signal};
  const clear=()=>controller.abort();
  document.addEventListener('click',event=>{
   if(event.detail===0||event.button!==0||event.pointerId>=0&&event.pointerId!==pointerId)return;
   event.preventDefault();event.stopImmediatePropagation();clear();
  },options);
  document.addEventListener('pointerdown',clear,options);
  document.addEventListener('pointercancel',event=>{if(event.pointerId===pointerId)clear();},options);
  addEventListener('blur',clear,{signal:controller.signal});
 }
}yogiSelectionCleanup=cleanup;for(const [event,fn] of [['pointermove',move],['pointerdown',press],['pointerup',release],['keydown',key],['contextmenu',cancel]])document.addEventListener(event,fn,true);}
async function captureYogiRegion(selected,area=null){const scope=current.projectId,id=selected.meta.id,slot=selected.meta.view||'';if(!id||selected.el.hidden)throw Error('현재 프로젝트의 보이는 편집창을 선택하세요.');const bounds=selected.el.getBoundingClientRect(),left=area?Math.max(bounds.left,area.left):bounds.left,top=area?Math.max(bounds.top,area.top):bounds.top,width=Math.min(512,Math.floor(area?Math.min(bounds.right,area.left+area.width)-left:selected.el.clientWidth)),height=Math.min(512,Math.floor(area?Math.min(bounds.bottom,area.top+area.height)-top:selected.el.clientHeight));if(width<1||height<1)throw Error('소유한 편집창 내부 영역을 선택하세요.');await import('./assets/html2canvas.min.js');const options={scale:1,backgroundColor:'#232323',logging:false,allowTaint:false,useCORS:false};
 // Render the crop directly so a fractional window origin at workspace zoom does not resample its pixels.
 if(area)Object.assign(options,{x:left-bounds.left,y:top-bounds.top,width,height});
 const canvas=await globalThis.html2canvas(selected.el,options);
 const rgba=canvas.getContext('2d').getImageData(0,0,width,height).data,pixels=new Uint8Array(width*height*3);for(let n=0;n<width*height;n++){pixels[n*3]=rgba[n*4];pixels[n*3+1]=rgba[n*4+1];pixels[n*3+2]=rgba[n*4+2];}const hash=[...new Uint8Array(await crypto.subtle.digest('SHA-256',pixels))].map(v=>v.toString(16).padStart(2,'0')).join('');let binary='';for(let n=0;n<pixels.length;n+=8192)binary+=String.fromCharCode(...pixels.subarray(n,n+8192));if(current.projectId!==scope)throw Error('프로젝트 범위가 바뀌었습니다.');await view.call('yogi',{action:'capture',id,view:slot,image:{encoding:'rgb24-base64',width,height,hash,pixels:btoa(binary)}});}

function captureYogiPresentation(){const w=windows.get('yogi');if(!w)return {open:false};const rect=w.el.getBoundingClientRect();return {open:true,x:rect.left,y:rect.top,type:$('.yogi-type[aria-expanded="true"]',w.body)?.dataset.type??w.meta.type??null};}
function clearYogiPresentation(){yogiRestoration++;const w=windows.get('yogi');if(w){w.el.remove();windows.delete('yogi');}$('#yogi')?.classList.remove('is-yogi-open');}
function placeYogi(w,row){if(typeof row?.x!=='number'||typeof row?.y!=='number'||!Number.isFinite(row.x)||!Number.isFinite(row.y))return;Object.assign(w.el.style,{transform:'none',bottom:'auto',right:'auto',left:Math.max(8,Math.min(innerWidth-w.el.offsetWidth-8,row.x))+'px',top:Math.max(8,Math.min(innerHeight-w.el.offsetHeight-8,row.y))+'px'});}
function restoreYogiPresentation(row){if(row?.open!==true)return;const scope=current.projectId,workspace=workspaceRuntime.state.activeWorkspaceId,generation=++yogiRestoration;(async()=>{
 while((busy||actualWorkspace.loading)&&generation===yogiRestoration)await new Promise(resolve=>setTimeout(resolve,50));if(generation!==yogiRestoration||current.projectId!==scope||workspaceRuntime.state.activeWorkspaceId!==workspace)return;
 busy=true;controls();try{for(let attempt=0;attempt<8;attempt++){await view.update();try{await view.call('yogi',{action:'show'});break;}catch(error){if(!['stale_revision','busy'].includes(error.message)||attempt===7)throw error;await new Promise(resolve=>setTimeout(resolve,50));if(generation!==yogiRestoration||current.projectId!==scope)throw Error('scope_changed');}}
 if(generation!==yogiRestoration||current.projectId!==scope||workspaceRuntime.state.activeWorkspaceId!==workspace)return;showYogi();const w=windows.get('yogi');if(w){placeYogi(w,row);if(['ey','lay'].includes(row.type))$('[data-type="'+row.type+'"]',w.body)?.click();actualWorkspace.schedule();}
 }catch(error){if(generation===yogiRestoration&&current.projectId===scope&&current.yogiError){showYogi();const w=windows.get('yogi');if(w)placeYogi(w,row);}toast('Yogi 복원 조회 실패 · '+error.message+' · 기존 저장 자료와 입력은 유지됩니다.');}finally{busy=false;controls();}
})();}


async function openYogiReference(w,scope,item){
 const generation=view.generation,alive=()=>current.projectId===scope&&view.generation===generation&&windows.get('yogi')===w&&w.el.isConnected;
 if(!alive())return;
 const id=await work(async()=>{
  if(!alive())return false;
  await view.call('yogi',{action:'show'});
  if(!alive()||current.yogi?.sealed)return false;
  const reference=current.yogi?.items.find(row=>row.item===item.item&&row.id===item.id&&row.kind==='semantic');
  if(!reference||!['current','stale'].includes(reference.availability)){
   toast('현재 프로젝트에서 이 EY 참조를 열 수 없어요.');return false;
  }
  return reference.id;
 },'',{flushWorkspace:false});
 if(id&&alive())return act('select',{id});
}

function showYogi(){const box=current.yogi;if(!box&&!current.yogiError)return;const scope=current.projectId,openedType=$('.yogi-type[aria-expanded="true"]')?.dataset.type,existingPosition=windows.has('yogi')?captureYogiPresentation():null;let w=windows.get('yogi');if(!w){const el=document.createElement('section');el.className='yogi-clipboard';el.setAttribute('role','dialog');el.setAttribute('aria-label','YogiBox');document.body.append(el);w={key:'yogi',el,body:el,meta:{},overlay:true};windows.set('yogi',w);}w.meta.snapshot=JSON.stringify([current.yogi,current.yogiError]);$('#yogi')?.classList.add('is-yogi-open');if(!box){w.body.innerHTML='<div class="yogi-clipboard-body"><strong>Yogi 저장 자료를 열지 못했습니다.</strong><p>프로젝트·소유자·자료 형식 또는 저장 상태를 확인하세요. 기존 파일을 덮어쓰거나 빈 패키지로 대체하지 않았습니다.</p><button data-close>닫기</button></div>';$('[data-close]',w.body).onclick=()=>closeWindow('yogi');actualWorkspace.schedule();return;}const previousPosition=existingPosition;if(box.sealed){w.el.classList.add('is-package');w.body.innerHTML=`<div class="yogi-package" draggable="true" tabindex="0" aria-label="전달할 YogiBox"><span>📦</span><small>YogiBox</small><button type="button" class="yogi-package-close" data-close aria-label="YogiBox 닫기">×</button><div class="yogi-package-counts"><span title="Exactly Yogi">👆 ${box.items.filter(i=>i.kind!=='image').length}</span><span title="Look at Yogi">🖼️ ${box.items.filter(i=>i.kind==='image').length}</span></div></div>`;const pack=$('.yogi-package',w.body);pack.setAttribute('role','button');pack.setAttribute('aria-disabled',String(busy));$('[data-close]',w.body).onclick=e=>{e.stopPropagation();closeWindow('yogi');};const openPackage=e=>{
 if(e.target.closest('[data-close]'))return;
 work(async()=>{await view.call('yogi',{action:'seal',sealed:false});showYogi();},'Yogi 봉인 해제 · 전송 없음');
};
pack.ondblclick=openPackage;
// Preserve non-pointer activation, including the keyboard and assistive technology.
pack.onclick=e=>{if(e.detail===0)openPackage(e);};
pack.onkeydown=e=>{if(e.target===pack&&(e.key==='Enter'||e.key===' ')){e.preventDefault();pack.click();}};pack.ondragstart=e=>{e.dataTransfer.setData('application/x-yogibox',scope);const publicDrag=localChatDevelopment.startYogiDrag(),draftDrag=startDraftYogiDrag(box);
 e.dataTransfer.effectAllowed=publicDrag||draftDrag?'copyMove':'move';};pack.ondragend=e=>{const draftDropped=draftYogiDrag?.dropped;draftYogiDrag=null;
 if(localChatDevelopment.endYogiDrag()||draftDropped)return;if(e.clientX||e.clientY)Object.assign(w.el.style,{transform:'none',bottom:'auto',left:Math.max(8,Math.min(innerWidth-w.el.offsetWidth-8,e.clientX))+'px',top:Math.max(8,Math.min(innerHeight-w.el.offsetHeight-8,e.clientY))+'px'});actualWorkspace.schedule();toast('YogiBox 위치를 옮겼습니다.');};placeYogi(w,previousPosition);actualWorkspace.schedule();return;}w.el.classList.remove('is-package');w.body.innerHTML=`<header class="yogi-clipboard-head"><strong><span class="yogi-title-icon">${yogiOpenIcon()}</span> YogiBox</strong><div class="yogi-types">${[['ey','👆','Exactly Yogi'],['lay','🖼️','Look at Yogi']].map(([key,icon,label])=>`<button class="yogi-type" data-type="${key}" aria-expanded="false" aria-label="${label}"><span class="yogi-type-circle">${icon}<b>${box.items.filter(i=>key==='lay'?i.kind==='image':i.kind!=='image').length}</b></span><span>${label}</span></button>`).join('')}</div><button data-close aria-label="닫기">×</button></header><div class="yogi-clipboard-body"><p class="yogi-storage-state">${box.storage?.dirty?'아직 저장되지 않은 로컬 내용 · 저장 실패 시 내용 유지':'프로젝트 소유 로컬 패키지 · 전송 없음'}</p><div id="yogi-items" class="yogi-content-list" hidden></div><div class="yogi-content-list" data-yogi-actions hidden><button data-operation id="yogi-exactly">현재 객체 담기</button><select id="yogi-capture-window" aria-label="캡처할 편집창"></select><button data-operation id="yogi-capture">선택 편집창 영역 담기</button></div><div class="field"><label for="yogi-text">설명</label><textarea id="yogi-text" rows="3" maxlength="4096" placeholder="함께 볼 맥락을 적어주세요…">${esc(yogiText.get(scope)??box.text)}</textarea></div><div class="yogi-clipboard-actions"><button class="secondary" data-operation id="yogi-discard">삭제</button><button class="primary" data-operation id="yogi-seal" data-supported="${box.sealed||box.items.length>0}">${box.sealed?'봉인 해제':'확정'}</button></div><button data-operation id="yogi-save">설명 적용</button><button data-operation id="yogi-persist">패키지 저장</button></div>`;$('[data-close]',w.body).onclick=()=>closeWindow('yogi');$$('[data-type]',w.body).forEach(b=>b.onclick=()=>{const opened=b.getAttribute('aria-expanded')!=='true';$$('[data-type]',w.body).forEach(x=>x.setAttribute('aria-expanded',String(x===b&&opened)));$('#yogi-items',w.body).hidden=!opened;$('[data-yogi-actions]',w.body).hidden=!opened;$('#yogi-exactly').hidden=b.dataset.type!=='ey';$('#yogi-capture-window').hidden=$('#yogi-capture').hidden=b.dataset.type!=='lay';w.meta.type=opened?b.dataset.type:null;$$('#yogi-items p',w.body).forEach(r=>r.hidden=b.dataset.type==='lay'?r.dataset.kind!=='image'&&r.dataset.kind!=='interrupted':r.dataset.kind==='image'||r.dataset.kind==='interrupted');actualWorkspace.schedule();});$('#yogi-text').oninput=()=>{yogiText.set(scope,$('#yogi-text').value);actualWorkspace.schedule();controls();};w.el.onpointerdown=e=>{w.preserveText=!!e.target.closest('button,.yogi-clipboard-head');setTimeout(()=>w.preserveText=false,0);};$('#yogi-text').onblur=e=>{if(w.preserveText||e.relatedTarget?.closest('.brand,.workspace-tab,.yogi-clipboard button,[data-workspace-open]')){actualWorkspace.schedule();return;}if(yogiText.has(scope)&&!busy)$('#yogi-save').click();};for(const item of box.items){const row=document.createElement('p');row.dataset.kind=item.kind;row.textContent=item.kind==='image'?'선택 영역 이미지 · '+item.capture.width+' × '+item.capture.height:item.id+' · '+item.elementKind+' · revision '+item.revision+' · '+({current:'현재 작업사본과 같음',stale:'변경됨',deleted:'삭제됨'}[item.availability]||'현재 상태 확인 불가');row.dataset.availability=item.availability||'';
 if(item.kind==='semantic'&&['current','stale'].includes(item.availability)){
  const link=document.createElement('button');link.type='button';link.dataset.operation='open-yogi-reference';link.textContent=item.id;
  link.onclick=()=>openYogiReference(w,scope,item);
  const details=row.textContent.slice(item.id.length);row.replaceChildren(link,details);
 }
 if(item.kind==='image'){const preview=document.createElement('button');preview.dataset.operation='image-preview';preview.textContent='이미지 보기';preview.onclick=()=>work(async()=>{const capture=await view.call('yogiImage',{item:item.item});const canvas=rgbCanvas(capture);canvas.dataset.yogiImage=item.item;row.append(canvas);preview.remove();},'로컬 이미지 표시 · 전송 없음');row.append(preview);}const b=document.createElement('button');b.type='button';b.dataset.operation='remove-yogi';b.textContent='×';b.setAttribute('aria-label','제거');b.title='제거';b.onclick=()=>work(async()=>{await view.call('yogi',{action:'remove',item:item.item});showYogi();},'Yogi 항목 제거됨');row.append(b);$('#yogi-items').append(row);}for(const item of box.interrupted||[]){const row=document.createElement('p');row.dataset.kind='interrupted';row.dataset.item=item.item;row.textContent='캡처 중단됨 · '+item.width+' × '+item.height+' · 재촬영하지 않았습니다.';const remove=document.createElement('button');remove.type='button';remove.dataset.operation='remove-yogi';remove.textContent='×';remove.setAttribute('aria-label','제거');remove.title='제거';remove.onclick=()=>work(async()=>{await view.call('yogi',{action:'remove',item:item.item});showYogi();},'중단된 캡처 기록 제거');row.append(remove);$('#yogi-items',w.body).append(row);}$('#yogi-persist').onclick=()=>work(()=>view.call('yogi',{action:'save'}),'로컬 패키지 저장됨 · 설명 미적용 입력 유지 · 전송 없음');const choices=$('#yogi-capture-window');for(const candidate of windows.values()){if(!candidate.meta.id||candidate.el.hidden)continue;const option=document.createElement('option');option.value=candidate.key;option.textContent=candidate.title;choices.append(option);}$('#yogi-capture').dataset.supported=String(choices.options.length>0);$('#yogi-capture').onclick=()=>work(async()=>{const selected=windows.get(choices.value);if(!selected||selected.el.hidden||current.projectId!==scope)throw Error('현재 프로젝트의 보이는 편집창을 선택하세요.');await captureYogiRegion(selected);showYogi();},'선택한 편집창 영역이 로컬 Yogi에 담김 · 전송 없음');$('#yogi-exactly').onclick=()=>work(async()=>{await view.call('yogi',{action:'exactly',id:current.draft.id});showYogi();},'의미 객체 담김');$('#yogi-save').onclick=()=>work(async()=>{await view.call('yogi',{action:'text',text:$('#yogi-text').value});yogiText.delete(scope);showYogi();},'Yogi 내용 적용됨');$('#yogi-seal').onclick=()=>work(async()=>{if(yogiText.has(scope)){await view.call('yogi',{action:'text',text:$('#yogi-text').value});yogiText.delete(scope);}await view.call('yogi',{action:'seal',sealed:!box.sealed});showYogi();},'Yogi 봉인 상태 변경됨');$('#yogi-discard').onclick=()=>work(async()=>{await view.call('yogi',{action:'discard'});yogiText.delete(scope);closeWindow('yogi');},'Yogi 패키지 비워짐');if(openedType)$('[data-type="'+openedType+'"]',w.body).click();const head=$('.yogi-clipboard-head',w.body);head.onpointerdown=e=>{if(e.button!==0||e.target.closest('button'))return;const r=w.el.getBoundingClientRect(),x=e.clientX,y=e.clientY;head.setPointerCapture(e.pointerId);head.onpointermove=m=>{Object.assign(w.el.style,{transform:'none',bottom:'auto',left:Math.max(8,Math.min(innerWidth-w.el.offsetWidth-8,r.left+m.clientX-x))+'px',top:Math.max(8,Math.min(innerHeight-w.el.offsetHeight-8,r.top+m.clientY-y))+'px'});};head.onpointerup=()=>{head.onpointermove=null;actualWorkspace.schedule();};};placeYogi(w,previousPosition);actualWorkspace.schedule();controls();}

async function editorCursorCall(endpoint,input,alive,{alreadyUpdated=false,completion=false}={}){
 if(!['openEditorView','closeEditorView'].includes(endpoint))throw Error('편집창 연결 작업만 다시 확인할 수 있어요.');
 for(let attempt=0;;attempt++){if(attempt||!alreadyUpdated)await view.update();if(!alive())throw Error('편집창의 프로젝트나 입력이 바뀌었습니다. 입력은 유지됩니다.');try{return await view.call(endpoint,input,{completion});}catch(error){if(error.message!=='stale_revision'||attempt===2)throw error;}}
}
function elementViewHasInput(row,w){const owner=current.projectId;return blueprintInputs.has(owner+'|v536-view-owner-attempt|'+row.view+'|'+row.id)||[...schemaInputs.keys()].some(key=>key.startsWith(owner+'|'+row.id+'|view:'+row.view+'|'))||viewInputs.has(owner+'|'+row.view+'|'+row.id)||[w?.meta?.variations,...Object.values(w?.meta?.elementBrowsers||{})].some(meta=>meta&&(meta.createDraft||meta.renameInput||Object.keys(meta.dataInputs||{}).length));}
function canReclaimClosedElementSlot(candidate,w,protectedIds=[]){
 const panel='editor-'+candidate.view;
 return !protectedIds.includes(candidate.id)&&windows.get(panel)===w&&w?.el.hidden&&!w.documentDocked&&
  !(actualWorkspace.project?.windowDocuments||[]).some(row=>row.key===panel)&&
  current.editorViews.some(row=>row.view===candidate.view&&row.id===candidate.id&&row.mode==='properties'&&row.draft&&!row.draft.dirty)&&
  !elementViewHasInput(candidate,w);
}
async function reclaimClosedElementSlot(alive,protectedIds=[]){
 for(const candidate of current.editorViews||[]){
  const panel='editor-'+candidate.view,owner=current.projectId,w=windows.get(panel);
  const safe=()=>alive()&&current.projectId===owner&&canReclaimClosedElementSlot(candidate,w,protectedIds);
  if(!safe())continue;await view.update();if(!safe())continue;
  if(candidate.localPrepared){const pending=preparedDetached.get(candidate.view);if(pending?.row.authorBinding!==candidate.authorBinding||pending.binding)continue;preparedDetached.delete(candidate.view);current=mergePreparedDetached(view.state);}
  else await editorCursorCall('closeEditorView',{view:candidate.view,id:candidate.id},safe);if(!alive())throw Error('프로젝트가 바뀌었습니다.');
  elementInstances.retire(candidate,w);w.el.remove();windows.delete(panel);workspaceRuntime.unregisterWorkspaceNode(panel);workspaceRuntime.links.remove([panel]);
  for(const record of [actualWorkspace.project,...(actualWorkspace.project?.workspaces||[])])if(record)record.layout=(record.layout||[]).filter(row=>row.key!==panel);
  actualWorkspace.schedule();return candidate.view;
 }return null;
}
function preparedDetachedFresh(row){if(!row?.localPrepared)return true;const schema=(current.preparedPropertyModels||[]).find(value=>value.id===row.id),draft=current.preparedPropertyDrafts?.[row.id];return !!schema&&!!draft&&JSON.stringify(schema)===JSON.stringify(row.schema)&&draft.sourceIdentity===row.draft.sourceIdentity&&draft.revision===row.draft.revision&&draft.text===row.draft.text;}
// A previously checked model can be explicitly invalidated by a dependency
// change. Refresh only visible local presentations, through the real owned view
// admission; pending values remain in the existing owner/slot input map.
function refreshInvalidatedPrepared(){
 if(invalidatedPreparedFlight||!current?.projectId)return;
 const scope=current.projectId,generation=view.generation,activation=view.scope?.projectActivation;
 const alive=()=>current?.projectId===scope&&view.generation===generation&&view.scope?.projectActivation===activation;
 const candidates=()=>current.editorViews.filter(row=>row.localPrepared&&current.invalidatedPropertyModels?.includes(row.id)&&!preparedDetachedFresh(row)&&!invalidatedPreparedAttempts.has(row.authorBinding)&&windows.get('editor-'+row.view)?.el.isConnected&&!windows.get('editor-'+row.view).el.hidden);
 if(!candidates().length)return;invalidatedPreparedFlight=true;
 queueMicrotask(async()=>{try{while(alive()&&(busy||actualWorkspace.loading)){await whenIdle();await actualWorkspace.whenReady();}if(!alive())return;
  const rows=candidates();if(!rows.length)return;
  await work(async()=>{for(const row of rows){if(!alive()||!current.editorViews.some(value=>value.authorBinding===row.authorBinding))continue;invalidatedPreparedAttempts.add(row.authorBinding);await refreshPreparedDetached(row,alive);}},'',{flushWorkspace:false,useCurrentRevision:true});
 }finally{invalidatedPreparedFlight=false;if(alive())refreshInvalidatedPrepared();}});
}
async function refreshPreparedDetached(row,alive){
 const pending=preparedDetached.get(row.view);if(!pending||pending.row.authorBinding!==row.authorBinding||pending.binding)throw Error('독립 창의 대상이 바뀌었습니다. 입력은 유지됩니다.');
 pending.binding=true;try{
  await editorCursorCall('openEditorView',{view:row.view,id:row.id,viewMode:'properties'},()=>alive()&&preparedDetached.get(row.view)===pending);
  const actual=current.editorViews.find(value=>value.view===row.view&&value.id===row.id&&!value.localPrepared);if(!actual?.schema)throw Error('현재 객체를 다시 읽지 못했습니다. 입력은 유지됩니다.');return actual;
 }finally{pending.binding=false;}
}
function createPreparedDetached(id,{requestedSlot=null,restoring=false,foreground=false}={}){
 if(!restoring&&(busy&&!foreground||actualWorkspace.loading)||!view.active)return null;
 const schema=(current.preparedPropertyModels||[]).find(value=>value.id===id&&value.kind==='object'&&value.validation?.status==='valid'),draft=current.preparedPropertyDrafts?.[id],owner=browserProjection.rows().find(value=>value.id===id&&value.owned===true&&value.kind==='object'&&value.valid!==false);
 const slot=requestedSlot?(['1','2','3'].includes(requestedSlot)&&!current.editorViews.some(row=>row.view===requestedSlot)?requestedSlot:null):['1','2','3'].find(value=>!current.editorViews.some(row=>row.view===value));
 if(!slot||!schema||!draft||draft.id!==id||draft.revision!==schema.revision||!restoring&&(!owner||owner.revision!==schema.revision||owner.textHash!==schema.textHash)||(current.retirements||[]).some(row=>['pending','confirmed'].includes(row.state)&&row.ids.includes(id)))return null;
 const row={view:slot,id,mode:'properties',authorBinding:'local:'+crypto.randomUUID(),localPrepared:true,draft:structuredClone(draft),schema:structuredClone(schema)};
 preparedDetached.set(slot,{project:current.projectId,generation:view.generation,activation:view.scope?.projectActivation,row,binding:false});current=mergePreparedDetached(view.state);return row;
}
function presentBoundElement(row,background,forceWindow,initialStatus=null){actualWorkspace.reveal('editor-'+row.view);const w=elementInstances.show(row);if(!w)return;if(initialStatus?.binding===row.authorBinding)w.initialDetachedStatus=initialStatus.status;elementInstances.reopen(row,w);if(forceWindow){const canvas=$('#workspace'),box=canvas.getBoundingClientRect();if(w.documentDocked)actualWorkspace.windowDocuments.close(w.key);w.el.hidden=false;w.placed=false;w.x=Math.max(8,box.width/2-w.width/2);w.y=90;w.floatingTabId=background;actualWorkspace.activateBackground(background);workspaceRuntime.registerWorkspaceNode(w);clampWindow(w);focusWindow(w);}else if(document.body.classList.contains('is-mobile-editor')||background?.startsWith('window:')||background?.startsWith('note:'))actualWorkspace.windowDocuments.open(w);else{w.el.hidden=false;focusWindow(w);}actualWorkspace.schedule();return w;}
function openElementInstance(id,{forceWindow=false,protectedIds=[]}={}){const windowStarted=view.performanceEnabled?performance.now():null;const owner=current.projectId,background=actualWorkspace.project?.activeWorkspacePanel==='pack-manager'?'pack-manager':actualWorkspace.project?.activeWindowDocument?'window:'+actualWorkspace.project.activeWindowDocument:actualWorkspace.project?.activeNoteDocument?'note:'+actualWorkspace.project.activeNoteDocument:null;const row=current.editorViews.find(value=>value.id===id&&value.mode==='properties'&&(!forceWindow||windows.get('editor-'+value.view)?.el.hidden&&!windows.get('editor-'+value.view)?.documentDocked&&!elementViewHasInput(value,windows.get('editor-'+value.view))));const existing=row&&windows.get('editor-'+row.view);const reopening=existing?.el.hidden===true;const localReady=!busy&&!actualWorkspace.loading&&row?.schema&&preparedDetachedFresh(row)&&existing?.elementScope===owner&&existing.elementSchema?.id===id&&existing.el.isConnected&&!existing.elementInactive&&existing.elementStamp===JSON.stringify([owner,row.schema,browserProjection.snapshot().version,existing.recipeSession?.view])&&!existing.elementStatusPending&&!existing.elementStatusError&&!existing.preparedBindingError&&browserProjection.rows().some(value=>value.id===id&&value.owned!==false&&['object','schema'].includes(value.kind))&&!(current.retirements||[]).some(value=>['pending','confirmed'].includes(value.state)&&value.ids.includes(id));const generation=view.generation,activation=view.scope?.projectActivation;const prepared=!row?createPreparedDetached(id):null;const result=localReady?Promise.resolve(presentBoundElement(row,background,forceWindow)):prepared?Promise.resolve(presentBoundElement(prepared,background,forceWindow)):work(async()=>{const alive=()=>view.active&&current.projectId===owner&&view.generation===generation&&view.scope?.projectActivation===activation;if(!alive())throw Error('프로젝트가 바뀌었습니다.');const owned=browserProjection.rows().find(value=>value.id===id&&value.owned!==false&&['object','schema'].includes(value.kind));if(!owned)throw Error('현재 프로젝트가 소유한 개념만 이 창으로 열 수 있어요.');let initialStatus=null;let row=current.editorViews.find(value=>value.id===id&&value.mode==='properties'&&(!forceWindow||windows.get('editor-'+value.view)?.el.hidden&&!windows.get('editor-'+value.view)?.documentDocked&&!elementViewHasInput(value,windows.get('editor-'+value.view))));if(!row){let slot=['1','2','3'].find(value=>!current.editorViews.some(row=>row.view===value));const freeSlot=Boolean(slot);
 // The required status refresh may have delivered the verified model while
 // this click awaited admission. Reuse it through the normal local view path;
 // do not wait for preparation or relax the host's later write binding.
 if(freeSlot&&alive()){const fresh=createPreparedDetached(id,{requestedSlot:slot,foreground:true});if(fresh)return presentBoundElement(fresh,background,forceWindow);}
 if(!slot)slot=await reclaimClosedElementSlot(alive,protectedIds);if(!slot)throw Error('현재 독립 편집창은 세 개까지 열 수 있어요. 기존 창과 입력은 유지됩니다.');// Opening a detached property view does not write the primary body draft.
 allowIndependentBodyInput(alive);controls();
 // work() already updated and flushed the current revision. A stale admission still updates and retries; slot reclamation retains the ordinary read.
 const opened=await editorCursorCall('openEditorView',{view:slot,id,viewMode:'properties'},alive,{alreadyUpdated:freeSlot,completion:freeSlot});initialStatus=opened?.initialBrowserDrafts;
 if(!alive())throw Error('프로젝트가 바뀌었습니다.');row=current.editorViews.find(value=>value.view===slot&&value.id===id&&value.mode==='properties');}if(row?.localPrepared&&!preparedDetachedFresh(row))row=await refreshPreparedDetached(row,alive);if(!row?.schema)throw Error('요소 정보를 읽지 못했어요. 기존 입력은 유지됩니다.');const refreshed=windows.get('editor-'+row.view);if(refreshed&&!row.localPrepared)refreshed.preparedBindingError=null;return presentBoundElement(row,background,forceWindow,initialStatus);},'',{progress:'객체 창을 여는 중…'});if(windowStarted===null)return result;return result.then(w=>{if(windowStarted!==null&&w&&view.performanceEnabled){const until=performance.now()+5000;const ready=()=>{if(current.projectId!==owner||!view.performanceEnabled||!w.el.isConnected)return;const editable=!w.el.hidden&&[...w.el.querySelectorAll('[data-property-value]')].some(field=>!field.disabled&&!field.readOnly&&!field.closest('[inert]')&&field.getClientRects().length);if(editable){view.performanceMark('window-ready',reopening?'reopenEditorView':'openEditorView',windowStarted);return;}if(performance.now()<until)requestAnimationFrame(ready);};requestAnimationFrame(ready);}return w;});}
async function placeBrowserElements(ids,spot,target){
 const scope=current.projectId;try{if(!Array.isArray(ids)||!ids.length||new Set(ids).size!==ids.length||ids.length>3||!['x','y'].every(key=>Number.isFinite(spot?.[key])))throw Error('배치할 개념과 위치를 확인해 주세요.');await whenIdle();
  if(current.projectId!==scope)throw Error('프로젝트가 바뀌었습니다.');
  const owned=browserProjection.rows(),missing=ids.filter(id=>!current.editorViews.some(row=>row.id===id&&row.mode==='properties'));
  const reclaimable=current.editorViews.filter(row=>canReclaimClosedElementSlot(row,windows.get('editor-'+row.view),ids)).length;
  if(ids.some(id=>!owned.some(row=>row.id===id&&row.kind==='object'&&row.owned===true))||missing.length>3-current.editorViews.length+reclaimable)throw Error('배치할 개념의 소유권과 독립 창 수를 확인해 주세요. 기존 입력은 유지됩니다.');if(target&&!workspaceRuntime.workspaceRecord(target))throw Error('대상 Workspace가 바뀌었습니다.');actualWorkspace.activateBackground(null);const placed=[];let offset=0;for(const id of ids){while(busy)await whenIdle();if(current.projectId!==scope)throw Error('프로젝트가 바뀌었습니다.');const w=await openElementInstance(id,{protectedIds:ids});if(current.projectId!==scope||!w)throw Error('개념 창을 열지 못했어요. 기존 입력은 유지됩니다.');if(w.documentDocked)actualWorkspace.windowDocuments.close(w.key);w.el.hidden=false;w.placed=true;w.floatingTabId=null;w.x=spot.x+offset;w.y=spot.y;offset+=w.width+22;workspaceRuntime.registerWorkspaceNode(w);clampWindow(w);placed.push(w);}if(target)workspaceRuntime.moveWindowsToWorkspace(placed,target);else saveLayouts();}catch(error){toast(error.message);}
}
function keepEditor(mode,id=current.draft?.id){const scope=current.projectId;return work(async()=>{if(current.projectId!==scope)throw Error('편집창을 열 프로젝트가 바뀌었습니다. 입력은 유지됩니다.');const slot=['1','2','3'].find(value=>!(current.editorViews||[]).some(row=>row.view===value));if(!slot)throw Error('유지할 수 있는 독립 편집창은 기존 계약의 3개입니다. 먼저 창을 해제하세요.');await editorCursorCall('openEditorView',{view:slot,id,viewMode:mode},()=>current.projectId===scope&&!current.editorViews?.some(row=>row.view===slot&&(row.id!==id||row.mode!==mode)));renderEditorViews();const panel=windows.get('editor-'+slot);if(panel){panel.el.hidden=false;focusWindow(panel);}},'같은 공유 초안의 독립 편집창');}
function renderRetainedEditors(){const container=$('#retained-editors');if(!container)return;container.replaceChildren(...(current.editorViews||[]).map(row=>{const b=document.createElement('button');b.textContent=row.id.split('::').at(-1)+' · '+(row.mode==='source'?'고급 소스':'속성');b.onclick=()=>{actualWorkspace.reveal('editor-'+row.view);};return b;}));}
function renderEditorViews(){for(const row of current.editorViews||[]){const key=current.projectId+'|'+row.view+'|'+row.id,panelKey='editor-'+row.view;if(!actualWorkspace.shouldRender(panelKey))continue;let w=windows.get(panelKey);if(row.mode==='declaration'){if(row.declaration)declarationEditors.show(row.declaration,row);continue;}if(row.mode==='properties'){draftBadge(w,row.draft);const stamp=JSON.stringify([row.schema,browserProjection.snapshot().version]);if(row.schema?.kind==='object'||!w||w.meta.schemaStamp!==stamp){if(row.schema){showSchema(row.schema,row,true);w=windows.get(panelKey);w.meta.schemaStamp=stamp;}}if(w)w.meta.mode=row.mode;continue;}if(!w){w=openWindow(panelKey,'고급 소스 · '+row.id,520,450);w.meta.id=row.id;w.meta.view=row.view;w.body.innerHTML='<div class="window-content"><h2 data-editor-id></h2><textarea data-editor-source class="consumer-source" aria-label="독립 소스 초안"></textarea><p data-editor-notice></p><div class="actions"><button data-operation data-editor-apply>Apply</button><button data-operation data-editor-save>Save · 작업 사본</button><button data-operation data-editor-reset>현재 초안으로 되돌리기</button><button data-operation data-editor-release>창 해제</button></div><p>최종 소스 반영은 기본 창에서 별도 Review / Confirm합니다.</p></div>';const input=$('[data-editor-source]',w.body),owner=current.projectId;
const sameSurface=()=>current.projectId===owner&&windows.get(panelKey)===w&&w.el.isConnected&&w.meta.id===row.id;const alive=()=>sameSurface()&&current.editorViews.some(value=>value.view===row.view&&value.id===row.id&&value.mode===row.mode);
const requireOwner=()=>{if(!alive())throw Error('편집창의 프로젝트나 대상이 바뀌었습니다. 입력은 유지됩니다.');};
input.oninput=()=>{if(!alive())return;const cached=viewInputs.get(key);viewInputs.set(key,{text:input.value,revision:cached?.revision??w.meta.revision,basis:cached?.basis??structuredClone(current.editorViews.find(value=>value.view===row.view&&value.id===row.id)?.draft)});actualWorkspace.schedule();};
const applyBound=async()=>{requireOwner();const cached=viewInputs.get(key);if(!cached)return;const captured=JSON.stringify(cached);await view.update();requireOwner();await view.call('editEditorView',{view:row.view,id:row.id,text:cached.text,revision:cached.revision});requireOwner();const pending=viewInputs.get(key),ack=current.editorViews.find(value=>value.view===row.view&&value.id===row.id)?.draft;if(JSON.stringify(pending)===captured)viewInputs.delete(key);else if(pending?.revision===cached.revision&&ack?.text===cached.text)viewInputs.set(key,{...pending,revision:ack.revision});renderEditorViews();};$('[data-editor-reset]',w.body).onclick=()=>{const captured=JSON.stringify(viewInputs.get(key));return work(async()=>{requireOwner();await rawOwnerSaves.discard(row.id,alive);requireOwner();if(JSON.stringify(viewInputs.get(key))!==captured)throw Error('취소 중 새 소스 입력이 생겼어요. 원문과 다른 창 입력은 유지됩니다.');viewInputs.delete(key);renderEditorViews();},'');};$('[data-editor-apply]',w.body).onclick=()=>work(applyBound,'Shared draft updated');$('[data-editor-save]',w.body).onclick=()=>work(async()=>{requireOwner();if(['object','schema'].includes(row.draft?.kind)&&(viewInputs.has(key)||rawOwnerSaves.has(row.id))){await rawOwnerSaves.save(row.id,{rawSurface:'view:'+row.view},alive);if(rawOwnerSaves.pending(row.id))throw Error('저장 후 새 소스 입력이 남아 있어요. 입력은 유지됩니다.');}else{await applyBound();requireOwner();await view.call('saveEditorView',{view:row.view,id:row.id});}},'Draft saved; final sources unchanged');$('[data-editor-release]',w.body).onclick=()=>work(async()=>{requireOwner();if(viewInputs.has(key))throw Error('미적용 입력을 먼저 적용하세요. 창 숨김은 입력을 유지합니다.');await view.call('closeEditorView',{view:row.view,id:row.id});if(!sameSurface())throw Error('편집창의 프로젝트가 바뀌었습니다. 입력은 유지됩니다.');w.el.remove();windows.delete(panelKey);workspaceRuntime.unregisterWorkspaceNode(panelKey);saveLayouts();renderRetainedEditors();},'독립 뷰 해제 · 공유 초안 유지');}
w.meta.mode=row.mode;w.meta.revision=row.draft.revision;const input=$('[data-editor-source]',w.body),pending=viewInputs.get(key);const text=pending?.text??row.draft.text;if(input.value!==text)input.value=text;$('[data-editor-id]',w.body).textContent=row.id;$('[data-editor-notice]',w.body).textContent=row.error||((pending&&pending.revision!==row.draft.revision)?'공유 초안이 바뀌었습니다. 입력을 유지하며 자동 병합하지 않습니다.':'');}controls();}

function showRun(options){return runWindowsUI.open(options);}
function renderRun(){runWindowsUI.update();runExportsUI.update();}
function showTargets({includeEntry=false}={}){const scope=current.projectId,w=openWindow('targets',includeEntry?'프로젝트 실행 설정':'선언된 빌드·실행 대상',450,includeEntry?420:280);w.body.innerHTML='<div class="window-content"><p>프로젝트가 선언한 대상입니다. Run은 기존 빌드 후 실행 계약을 사용하고 Review는 선택 대상을 검증합니다. APK·기기 실행을 의미하지 않습니다. 빌드 작업에서 실행과 별도로 컴파일하고 기록된 산출물을 확인할 수 있습니다.</p><select data-target-choice aria-label="프로젝트 빌드·실행 대상"></select></div>';const select=$('[data-target-choice]',w.body);select.dataset.operation='target-choice';for(const target of current.targets||[]){const option=document.createElement('option');option.value=target;option.textContent=target;select.append(option);}select.value=targetChoices.get(scope)||current.runTarget;select.onchange=()=>{targetChoices.set(scope,select.value);actualWorkspace.schedule();renderRun();toast('대상 선택됨 · '+select.value+' · 아직 빌드·실행 없음');};
 if(includeEntry&&current.kind==='project'&&current.canRun){
  const box=document.createElement('section');box.className='window-content';box.innerHTML='<p><strong>프로젝트 실행 진입점</strong></p><p class="small">확정된 직접 소유 기능만 지정할 수 있습니다. 인수 없는 int 또는 void 기능을 선택하고 변경을 검토하세요.</p><p data-current-project-entry></p><select data-project-entry-choice aria-label="프로젝트 실행 진입점"></select><button type="button" data-project-entry-review>진입점 변경 검토</button>';
  w.body.append(box);const entry=$('[data-project-entry-choice]',box),submit=$('[data-project-entry-review]',box),label=$('[data-current-project-entry]',box);label.textContent=current.projectEntry||'지정 없음';label.dataset.entry=current.projectEntry||'';submit.dataset.operation='project-entry-review';
  const update=()=>{const available=!!entry.value&&entry.value!==current.projectEntry;submit.dataset.supported=String(available);submit.disabled=busy||!available;};entry.onchange=update;
  const populate=()=>{if(current.projectId!==scope||!entry.isConnected)return;const chosen=entry.value||current.projectEntry;const rows=[...(current.inventory?.declarations||[]),...browserProjection.rows()];const dirty=new Set((current.units||[]).filter(row=>row.dirty).map(row=>row.id));
   entry.replaceChildren();const candidates=rows.filter(row=>row.kind==='function'&&row.owned===true&&row.dirty!==true&&!dirty.has(row.id)&&row.id.startsWith(current.namespace+'::'));
   for(const id of new Set([current.projectEntry,...candidates.map(row=>row.id)].filter(Boolean))){const option=document.createElement('option');option.value=id;option.textContent=id.split('::').at(-1);entry.append(option);}
   entry.value=chosen||'';update();
  };populate();
  // The ordinary target picker stays cheap. Only explicit execution settings
  // needs the local declaration inventory if it is not available yet.
  if(current.inventory?.status!=='available')void whenIdle().then(()=>{if(current.projectId===scope&&entry.isConnected)return work(async()=>{await view.call('localInventory',{});populate();},'실행 가능한 소유 기능 목록');});
  submit.onclick=()=>{const id=entry.value,target=select.value;return work(async()=>{if(current.projectId!==scope||!id||id===current.projectEntry)throw Error('프로젝트 실행 진입점이 바뀌었습니다.');await view.update();await view.call('setProjectEntry',{id});await view.update();await view.call('reviewGroup',{ids:[current.namespace+'::ProjectManifest'],target});showReview();},'진입점 변경 검토 · 확정 전에는 기존 진입점을 실행합니다.');};
 }
 controls();}
function rgbCanvas(capture){const raw=atob(capture.pixels);if(raw.length!==capture.width*capture.height*3)throw Error('캡처 크기 불일치');const canvas=document.createElement('canvas');canvas.width=capture.width;canvas.height=capture.height;canvas.style.maxWidth='100%';const context=canvas.getContext('2d'),image=context.createImageData(canvas.width,canvas.height);for(let n=0;n<raw.length/3;n++){for(let c=0;c<3;c++)image.data[n*4+c]=raw.charCodeAt(n*3+c);image.data[n*4+3]=255;}context.putImageData(image,0,0);return canvas;}

function renderDefinitions(schema,detached,w){const scope=current.projectId,container=$('[data-schema-fields]',w.body);container.insertAdjacentHTML('beforeend','<div class="schema-row small"><span>필드 이름</span><span>타입</span><span>값 개수</span><span>구조</span><span></span></div>');const order=schema.localFieldOrder||[],definitions=schema.rows.filter(row=>row.path.length===1).sort((a,b)=>{const x=order.indexOf(a.name),y=order.indexOf(b.name);return x>=0&&y>=0?x-y:x>=0?-1:y>=0?1:a.name.localeCompare(b.name);});for(const row of [...definitions,{name:'새 필드',newField:true,path:[],cardinality:'single',kind:'general',type:'string'}]){
 const key=scope+'|'+schema.id+'|'+(detached?'view:'+detached.view:'primary')+'|definition:'+row.name,pending=schemaInputs.get(key),baseline={cardinality:row.cardinality,kind:row.kind,type:row.type};let revision=pending?.revision??schema.revision,hash=pending?(pending.hash??null):schema.textHash;const group=document.createElement('div');group.className='schema-row';group.dataset.definitionRow=row.newField?'new':row.name;if(row.newField){group.hidden=true;$('[data-add]',w.body).onclick=()=>{group.hidden=false;$('[data-definition="name"]',group).focus();};}const legend=document.createElement('input');legend.value=row.name;legend.readOnly=true;legend.setAttribute('aria-label','필드 이름');if(!row.newField)group.append(legend);const fields={};for(const [name,options] of Object.entries({...(row.newField?{name:null}:{}),type:null,cardinality:['single','multiple'],kind:['general','compound','reference','function']})){const label=document.createElement('span');const input=document.createElement(options?'select':'input');if(options)for(const value of options){const option=document.createElement('option');option.value=value;option.textContent=({single:'단일',multiple:'다중',general:'일반',compound:'복합',reference:'참조',function:'기능'})[value]||value;input.append(option);}input.value=pending?.value?.[name]??baseline[name]??'';input.setAttribute('aria-label',{cardinality:'값 개수',kind:'필드 구조',type:'필드 타입 · 실제 ID',name:'필드 이름'}[name]);input.dataset.definition=name;input.dataset.operation='definition-input';label.append(input);group.append(label);fields[name]=input;input.oninput=()=>schemaInputs.set(key,{value:Object.fromEntries(Object.entries(fields).map(([name,input])=>[name,input.value])),revision,hash});}
 const apply=document.createElement('button');apply.textContent='✓';apply.setAttribute('aria-label','필드 정의 적용');apply.dataset.operation='definition-apply';apply.onclick=()=>work(async()=>{if(current.projectId!==scope||(!detached&&current.draft?.id!==schema.id))throw Error('스키마 대상이 바뀌었습니다. 입력은 유지됩니다.');const captured=schemaInputs.get(key);if(!(captured?captured.hash:hash))throw Error('보존한 정의 입력의 원본을 다시 확인하세요.');const value=Object.fromEntries(Object.entries(fields).map(([name,input])=>[name,input.value]));await view.call(detached?'editViewDefinition':'editDefinition',{...(detached?{view:detached.view}:{}),id:schema.id,field:row.newField?fields.name.value:row.name,value:{cardinality:value.cardinality,kind:value.kind,type:value.type},revision:schemaInputs.get(key)?.revision??schema.revision,hash:schemaInputs.get(key)?.hash??hash});schemaInputs.delete(key);w.schemaRendered=null;if(detached){w.meta.schemaStamp=null;renderEditorViews();}else{await view.call('schema',{id:schema.id});showSchema();}},'필드 정의가 공유 초안에 적용됨 · 별도 Review / Confirm 필요');const actions=document.createElement('span');actions.className='schema-row-actions';actions.append(apply);group.append(actions);const reset=document.createElement('button');reset.textContent='↺';reset.setAttribute('aria-label','현재 정의로 되돌리기');reset.dataset.operation='definition-reset';reset.onclick=()=>{schemaInputs.delete(key);revision=schema.revision;hash=schema.textHash;for(const [name,input] of Object.entries(fields))input.value=baseline[name];};actions.append(reset);const remove=document.createElement('button');remove.textContent='×';remove.dataset.operation='definition-remove';remove.dataset.definitionRemove=row.name;remove.dataset.supported=String(!row.newField&&row.schemaOrigin===schema.id);remove.setAttribute('aria-label','로컬 필드 제거');remove.onclick=()=>work(()=>w.schemaEdit({action:'remove-field',field:row.name}),'로컬 필드 정의를 제거했습니다.');actions.append(remove);if(!row.newField&&order.includes(row.name))for(const [offset,label] of [[-1,'↑'],[1,'↓']]){const move=document.createElement('button');move.textContent=label;move.dataset.operation='definition-order';move.dataset.definitionMove=row.name;move.dataset.direction=String(offset);move.onclick=()=>work(async()=>{const next=[...order],from=next.indexOf(row.name),to=from+offset;if(to<0||to>=next.length)throw Error('이동할 정의 위치를 확인하세요.');[next[from],next[to]]=[next[to],next[from]];await w.schemaEdit({action:'field-order',order:next});},'로컬 필드 순서를 바꿨습니다.');actions.append(move);}container.append(group);
}const note=document.createElement('p');note.className='small';note.textContent='필드 추가·변경·로컬 제거와 순서는 공유 초안입니다. 상속 정의는 원본 스키마에서 확인하세요.';container.append(note);}

globalThis.confectoryFlushPresentation=async()=>{while(busy||actualWorkspace.loading)await new Promise(resolve=>setTimeout(resolve,50));await appTitlebar.flush();await helperAgentsUI.flushDrafts();await resourcePreviews.flushDrafts();await actualWorkspace.flush();await flushProjectChatDraft();};
