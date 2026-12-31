using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    static async Task ClickOfficeControl(Page p,string element,string selector)
    {
        await p.Wait(element+"?.getBoundingClientRect().width>0");
        var pos=await p.Eval("(e=>{e.scrollIntoView({block:'nearest',inline:'nearest'});const f=e.ownerDocument.defaultView.frameElement,o=f.getBoundingClientRect(),r=e.getBoundingClientRect(),x=r.x+r.width/2,y=r.y+r.height/2,X=o.left+f.clientLeft+x,Y=o.top+f.clientTop+y;return {x:X,y:Y,hit:document.elementFromPoint(X,Y)===f&&e.contains(e.ownerDocument.elementFromPoint(x,y)),top:e.ownerDocument.elementFromPoint(x,y)?.outerHTML.slice(0,100)}})("+element+")");
        That(pos!["hit"]!.GetValue<bool>(),"Obscured Home target "+selector+" "+pos);
        await p.PointerClickAt(pos["x"].D(),pos["y"].D());
    }

    public async Task WorkspaceWardrobe()
    {
        var prepared=await tools.Probe("--prepare-workspace3d");
        That(prepared["prepared"]!.GetValue<bool>()&&prepared["resources"].I()==16,"Private wardrobe renderer not prepared");
        string source=Path.Combine(tools.Root,"workspace-wardrobe");
        await tools.Emit(source);
        var original=Snapshot(source);
        await WorkspaceWardrobeHome(source,Id("Anchorone"));
        Same(source,original);
    }

    async Task WorkspaceWardrobeHome(string source,string target)
    {
        string store=source+"-wardrobe-store",config=source+"-wardrobe.json",profile=source+"-wardrobe-profile";
        var (approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="studio",label="Studio",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash,localSupervision=true}}}));
        const string frame="document.querySelector('iframe[data-project=studio]')",editor="editors.get('studio')",state=editor+".helperState",
            wardrobe="#office-wardrobe",member="[data-wardrobe-member=chief]",hat="[data-wardrobe-slot=hat]",save="[data-wardrobe-save]",
            cancel="[data-wardrobe-cancel]",reset="[data-wardrobe-reset]",modal="dialog.office-wardrobe[open]",cap="basic:hat:cap",glasses="basic:hat:glasses";
        string Home(string css)=>"document.querySelector("+J(css)+")";
        string E(string expr)=>frame+".contentWindow.eval("+J(expr)+")";
        string Q(string css)=>E(Home(css));
        int port=0;
        string prior="",parts="",first="",second="",imported="",twinSaved="",fresh="";
        const string make="[data-make-part=hat]",create="[data-part-save]",partName="[data-part-name]",partStatus="[data-part-status]",
            stock="localStorage.getItem(window.partsKey)",catalog="JSON.parse("+stock+").assets";
        for(int cycle=0;cycle<3;cycle++){
            await using var host=cycle==0?await StartHome(config):await StartHome(config,port);
            port=host.Port;
            await host.ParticipantReply("owner studio "+secret,true);
            await using var persistent=await Browser.Launch(tools,persistentProfile:profile);
            await using var p=await persistent.NewPersistentPage(host.Url);
            Task Click(string css)=>ClickOfficeControl(p,Q(css),css);
            const string search="[data-part-search]",result="[data-part-choice]",dismiss="[data-picker-cancel]";
            const string undo="[data-wardrobe-undo]",redo="[data-wardrobe-redo]",twin="[data-wardrobe-member=twin]",
                outfit="[data-wardrobe-slot=outfit]",hoodie="basic:outfit:hoodie",pose=".office-wardrobe [data-voxel-pose]",
                front=".office-wardrobe [data-voxel-turn='0']",back=".office-wardrobe [data-voxel-turn]:not([data-voxel-turn='0'])";
            const string model=".office-wardrobe [data-voxel-model]",skin=".office-wardrobe [data-voxel-body-color=skin]",eyes=".office-wardrobe [data-voxel-body-color=eyes]";
            string bodyDefaults=Q(model)+".value==='classic'&&"+Q(skin)+".value==='#edc7b4'&&"+Q(eyes)+".value==='#70b8ca'";
            string bodyEdited=Q(model)+".value==='slim'&&"+Q(skin)+".value==='#ab6237'&&"+Q(eyes)+".value==='#23b476'";
            string oldBody(string path)=>"((b)=>b?.arm===6&&b.skin==='edc7b4'&&b.eyes==='70b8ca')(renderedBody."+path+")";
            string newBody(string path)=>"((b)=>b?.arm===5&&b.skin==='ab6237'&&b.eyes==='23b476')(renderedBody."+path+")";
            string clean=Q(undo)+"?.disabled&&"+Q(redo)+"?.disabled&&"+Q(save)+"?.disabled";
            string Choice(string id)=>"[data-part-choice='"+id+"']";
            string Focus(string css)=>E("document.activeElement==="+Home(css));
            async Task Fit(string slot,string id){
                await Click(slot);await Click(Choice(id));
                await p.Wait(Q(search)+"===null&&"+Focus(slot)+"&&"+Q(slot)+".value==="+J(id));
            }
            async Task Navigate(string key,int vk,string id){
                await p.KeyPress(key,key,vk);await p.Wait(Focus(Choice(id)));
            }
            async Task Open(){
                await Click(wardrobe);await Click(member);
                await p.Wait(Q(hat)+"&&!"+Q(hat)+".disabled&&"+clean);
            }
            try{
                await p.Viewport(1600,1050);
                await p.Fill(Home("#home-token"),host.Token);await p.Click(Home("#home-connect"));
                await p.PointerClick(Home("[data-open-project=studio]"));await p.Wait(editor+"?.ready");
                if(!(await p.Eval(Q("#office-host")+".hidden"))!.GetValue<bool>())await Click("#office-panels");
                string field=Page.State(target,"Count");
                await p.Eval(E(Page.OpenAction(target)));await p.Wait(E(field+"?.input"));
                await p.Fill(E(field+".input"),"716");await p.Wait(E(field+".dirty"));
                await Click("#office-open");await p.Wait(Q("#office-host")+".dataset.officeStatus==='ready'",45);
                await p.Wait(Q(wardrobe)+".disabled");
                // Observe the actual Three.js render pass. The modal and the office use
                // distinct canvases. Read the emitted head triangles and native pick IDs.
                await p.Eval(E("""
                    (async()=>{
                      const THREE=await import('/renderer/workspace3d/assets/three.module-0.160.1.js');
                      const original=THREE.Scene.prototype.onBeforeRender;
                      window.displayed={};window.renderedBody={office:{},preview:{}};
                      THREE.Scene.prototype.onBeforeRender=function(renderer,...args){
                        original.call(this,renderer,...args);
                        const viewport=renderer.domElement.closest('.office-scene')?'office':renderer.domElement.closest('.wardrobe-preview')?'preview':null;
                        if(!viewport)return;
                        const rows={},bodies={};
                        this.traverseVisible(node=>{
                          if(!node.isMesh)return;
                          if(viewport==='preview'&&node.userData.voxelBone==='torso')
                            window.fittingTorso=node.geometry.userData.voxelFaces.map(face=>face.assetId);
                          if(viewport==='preview'&&node.userData.voxelBone==='rightShin'){
                            window.fittingKnee=node.parent.rotation.x;
                            window.fittingAngle=node.parent.parent.parent.parent.rotation.y;
                          }
                          const pick=node.userData.pick;
                          if(viewport==='office'&&!['helper','worker'].includes(pick?.kind))return;
                          const id=pick?.id||'preview';
                          rows[id]??=['legacy'];
                          const bone=node.userData.voxelBone;
                          if(!bone)return;
                          const body=bodies[id]??={};
                          if(bone==='leftArm')body.arm=Math.round(node.parent.position.x/ConfectoryVoxelModel.unit);
                          if(bone==='head'){
                            // Convert actual exposed vertex colors from linear RGB
                            // back to sRGB on the nose and pupil of the base mesh.
                            const g=node.geometry;
                            const sample=(x,y,z)=>{
                              const key=ConfectoryVoxelModel.encode('head',x,y,z);
                              const i=g.userData.voxelFaces.findIndex(f=>!f.assetId&&f.value[0]===key);
                              return i<0?null:new THREE.Color().fromBufferAttribute(g.attributes.color,g.index.getX(3*i)).getHexString();
                            };
                            const hatFace=g.userData.voxelFaces.findIndex(f=>f.assetId?.startsWith('personal:'));
                            if(hatFace>=0)body.hatColor=new THREE.Color().fromBufferAttribute(g.attributes.color,g.index.getX(3*hatFace)).getHexString();
                            body.skin=sample(-1,2,4);body.eyes=sample(-2,3,3);
                          }
                          if(node.userData.voxelBone==='head')rows[id]=[...new Set(node.geometry.userData.voxelFaces.map(face=>face.assetId).filter(Boolean))];
                        });
                        displayed[viewport]=rows;renderedBody[viewport]=bodies;
                      };
                    })()
                    """));
                await p.Click(Home("#helper-toggle"));await p.Click(Home("#helper-start"));
                await p.Wait(state+"?.state==='ready'",150);
                if(cycle==0){
                    await p.Eval(Home("#helper-operations")+".open=true");
                    await p.Fill(Home("#helper-action"),"recruit");
                    await p.Fill(Home("#helper-team"),"twin");
                    await p.Fill(Home("#helper-text"),"calm");await p.Fill(Home("#helper-extra"),"local only");await p.Click(Home("#helper-send"));
                    await p.Wait(E("officeSource().helpers.length===2"),45);
                }
                await p.Click(Home("#helper-panel-close"));
                await p.Wait("!"+Q(wardrobe)+".disabled");
                int seq=(await p.Eval(state+".sequence")).I();
                const string raw="localStorage.getItem(window.appearanceKey)";
                await p.Eval(E("window.partsKey='confectory-office-parts-v1:'+JSON.stringify([layoutKey,officeState.identity]);window.appearanceKey='confectory-office-wardrobe-v1:'+JSON.stringify([layoutKey,officeState.identity,'chief']);window.twinKey='confectory-office-wardrobe-v1:'+JSON.stringify([layoutKey,officeState.identity,'twin'])"));
                const string twinRaw="localStorage.getItem(twinKey)";
                string Edit(string id)=>"[data-voxel-edit=hat][data-part-id='"+id+"']";
                string unchangedFits()=>raw+"==="+J(prior)+"&&"+twinRaw+"==="+J(twinSaved);
                string updatedFits()=>unchangedFits()+"&&['chief','twin'].every(id=>displayed.office[id]?.includes("+J(imported)+")&&renderedBody.office[id]?.hatColor==='56a1d9')";
                if(cycle==0){
                    // Give actual members matching display names without changing either identity.
                    await p.Eval("(()=>{const o=JSON.parse("+editor+".officeObservationKey)[0];for(const h of o.helpers)h.name='Twin';"+frame+".contentWindow.postMessage({kind:'home-workspace-observation',id:'studio',observation:o},location.origin)})()");
                    await p.Wait(E("officeSource().helpers.every(h=>h.name==='Twin')&&displayed.office?.chief?.includes('legacy')&&displayed.office.twin?.includes('legacy')"));
                    await Click(wardrobe);
                    await p.Wait(E("JSON.stringify([...document.querySelectorAll('[data-wardrobe-member]')].map(x=>x.textContent))==='[\"Twin (1)\",\"Twin (2)\"]'"));
                    await Click(member);await Click(hat);await Click(search);
                    await p.Fill(Q(search),"후드티"); // exists on the outfit slot only
                    await p.Wait(Q(result)+"===null&&"+Q(".voxel-part-picker-list")+".textContent.includes('검색 결과가 없습니다')");
                    await p.Enter();await p.Wait(Focus(search)+"&&"+Q(save)+".disabled");
                    await p.Fill(Q(search),"");
                    await p.Eval(E("""
                        (()=>{
                          const input=document.activeElement;window.imeTrace=[];
                          for(const type of ['compositionstart','compositionend','keydown'])
                            input.addEventListener(type,e=>imeTrace.push(type+(e.key?':'+e.key:'')));
                        })()
                        """));
                    await p.ComposeText("캡");
                    await p.Wait(E("imeTrace.includes('compositionstart')&&document.activeElement.value==='캡'"));
                    await p.KeyPress("Enter","Enter",13);
                    await p.Wait(Focus(search)+"&&"+Q(save)+".disabled&&"+E("imeTrace.indexOf('keydown:Enter')>imeTrace.indexOf('compositionstart')&&!imeTrace.includes('compositionend')"));
                    await p.CommitText("캡 모자");
                    await p.Wait(E("imeTrace.includes('compositionend')&&document.activeElement.value==='캡 모자'"));
                    Console.WriteLine("Chromium composition via CDP: "+(await p.Eval(E("JSON.stringify(imeTrace)"))).S());
                    await p.Wait(Q(Choice(cap))+"&&"+E("document.querySelectorAll('[data-part-choice]').length===1"));
                    // Synthetic composition boundaries around browser key events.
                    await p.Eval(E("document.activeElement.dispatchEvent(new CompositionEvent('compositionstart',{bubbles:true}))"));
                    await p.Enter();await p.Eval(E("document.activeElement.closest('dialog').dispatchEvent(new Event('cancel',{cancelable:true}))"));
                    await p.Eval(E("document.activeElement.dispatchEvent(new KeyboardEvent('keydown',{key:'Escape',isComposing:true,bubbles:true}))"));
                    await p.Wait(Focus(search)+"&&"+Q(save)+".disabled&&"+E(raw+"===null"));
                    await p.Eval(E("document.activeElement.dispatchEvent(new CompositionEvent('compositionend',{bubbles:true,data:'캡 모자'}))"));
                    await p.Enter();await p.Wait(Focus(search)+"&&"+Q(save)+".disabled");
                    await Navigate("Tab",9,cap);
                    await p.Wait(E("displayed.preview?.preview.includes('legacy')&&displayed.office.chief.includes('legacy')"));
                    await p.Escape();await p.Wait(Focus(hat)+"&&"+Q(search)+"===null&&"+Q(save)+".disabled");
                    await p.Enter();await p.Wait(Q(search)+"&&"+Focus("[data-part-choice][aria-pressed=true]"));
                    await Click(search);await p.Fill(Q(search),"  캡  ");await Navigate("Tab",9,cap);await p.Enter();
                    await p.Wait(Focus(hat)+"&&"+Q(search)+"===null");
                    Console.WriteLine("Picker scope, empty results, composition Enter/Escape, search Enter, Tab, Escape and focus OK");
                    await p.Wait(E("displayed.preview?.preview.includes('basic:hat:cap')&&displayed.office.chief.includes('legacy')&&"+raw+"===null"));
                    await p.Capture(Path.Combine(tools.Evidence,"wardrobe-preview.png"));
                    // Two slots, temporary views, keyboard undo and a new branch.
                    await Fit(outfit,hoodie);await Click(back);await p.Fill(Q(pose),"sit");
                    await p.Wait(E("fittingAngle===Math.PI&&fittingKnee===1.1&&fittingTorso.includes('basic:outfit:hoodie')"));
                    await p.Capture(Path.Combine(tools.Evidence,"wardrobe-history.png"));
                    await Click(undo);await p.Wait(Q(outfit)+".value!=="+J(hoodie)+"&&"+Q(hat)+".value==="+J(cap)+"&&"+E("fittingAngle===Math.PI&&fittingKnee===1.1&&!fittingTorso.includes('basic:outfit:hoodie')"));
                    await Click(front);await p.Fill(Q(pose),"idle");
                    await p.Wait(E("fittingAngle===0&&fittingKnee===0")+"&&!"+Q(redo)+".disabled");
                    await p.KeyPress("z","KeyZ",90,2);
                    await p.Wait(Q(undo)+".disabled&&"+Q(save)+".disabled&&"+E("displayed.preview.preview.includes('legacy')"));
                    await p.KeyPress("Z","KeyZ",90,10);
                    await p.Wait(Q(hat)+".value==="+J(cap)+"&&"+E("displayed.preview.preview.includes('basic:hat:cap')"));
                    await Click(redo);await p.Wait(Q(redo)+".disabled&&"+Q(outfit)+".value==="+J(hoodie));
                    await Click(undo);
                    await Fit(hat,cap); // reselecting the exact fitting is not a change
                    await p.Wait("!"+Q(redo)+".disabled");
                    await Fit(hat,"");await p.Wait(Q(redo)+".disabled&&"+E("!displayed.preview.preview.includes('basic:hat:cap')"));
                    await Click(undo);await p.Wait(Q(hat)+".value==="+J(cap));
                    await Fit(outfit,hoodie);await p.Wait(Q(redo)+".disabled&&"+E(raw+"===null&&displayed.office.chief.includes('legacy')"));
                    Console.WriteLine("Fitting history: mixed slots, preview pose and direction, Ctrl+Z/Shift+Z, unequip, branch, cancel");
                    await p.Escape();await p.Wait(Q(modal)+"===null&&"+Focus(wardrobe));
                    await Click(wardrobe);await Click(twin);await p.Wait(clean+"&&"+E("displayed.preview.preview.includes('legacy')"));
                    await Fit(hat,glasses);await Click(undo);await p.Wait("!"+Q(redo)+".disabled&&"+Q(save)+".disabled");
                    await Click(cancel);
                    await Open();await p.Wait(clean+"&&"+Q(hat)+".value!=="+J(cap));
                    await Fit(hat,glasses);await Click(cancel);
                    await p.Wait(E(raw+"===null&&displayed.office.chief.includes('legacy')"));
                    await Open();await Fit(hat,cap);await Fit(outfit,hoodie);
                    await Click(undo);await Click(redo);await p.Wait(Q(outfit)+".value==="+J(hoodie)+"&&"+Q(redo)+".disabled");
                    await Click(save);await p.Wait(E("displayed.office.chief?.includes('basic:hat:cap')&&displayed.office.twin?.includes('legacy')"));
                    Console.WriteLine("Saved equipment on observed scene: "+(await p.Eval(E("JSON.stringify(displayed.office)"))).S());
                    prior=(await p.Eval(E(raw))).S();
                    That(prior.Contains("basic:outfit:hoodie")&&!prior.Contains("voxels"),"Appearance was not reference-only");
                    await Click("#office-panels");await Click("#office-open");await Open();await p.Wait(Q(hat)+".value==="+J(cap));
                    await Click(reset);await p.Wait(E("displayed.preview.preview.includes('legacy')&&displayed.office.chief.includes('basic:hat:cap')"));
                    await Click(undo);await p.Wait(Q(save)+".disabled&&"+Q(hat)+".value==="+J(cap)+"&&"+Q(outfit)+".value==="+J(hoodie));
                    await Click(redo);await p.Wait(E("displayed.preview.preview.includes('legacy')&&"+raw+"==="+J(prior)));
                    await Click(cancel);
                    await Open();await Fit(hat,glasses);await Click(make);
                    await p.Wait(Q("[data-part-bone]")+".value==='head'&&"+Q("[data-part-bone]")+".options.length===1");
                    await Click("[data-part-empty]");await p.Wait(Q(create)+".disabled");
                    await Click("[data-part-undo]");await p.Wait("!"+Q(create)+".disabled");
                    await p.Escape();await p.Wait(Q(partName)+"===null&&"+Q(hat)+".value==="+J(glasses)+"&&"+E(stock+"===null&&"+raw+"==="+J(prior)));
                    await Fit(hat,"");await Click(hat);await Click("[data-voxel-new]");
                    await p.Fill(Q(partName),"Twin cap");
                    await p.Fill(Q("[data-part-coordinate=y]"),"13");
                    await Click("[data-part-place]");
                    await Click("[data-part-undo]");await Click("[data-part-redo]");
                    await p.Fill(Q("[data-part-pose]"),"walk");
                    await p.Capture(Path.Combine(tools.Evidence,"wardrobe-create.png"));
                    // A stale library must not be replaced by the editor's snapshot.
                    await p.Eval(E("localStorage.setItem(partsKey,'[]')"));
                    await Click(create);await p.Wait(Q(partStatus)+".textContent.includes('다른 창')&&"+E(stock+"==='[]'"));
                    await p.Eval(E("localStorage.removeItem(partsKey)"));
                    await Click(create);await p.Wait(Q(partName)+"===null&&"+E(catalog+".length===1&&"+raw+"==="+J(prior)));
                    first=(await p.Eval(E(catalog+"[0].id"))).S();
                    await p.Wait(E(catalog+"[0].name==='Twin cap'&&"+catalog+"[0].voxels.some(([k])=>ConfectoryVoxelModel.decode(k).y===13)"));
                    await Click(undo);await p.Wait(Q(hat)+".value==="+J(glasses)+"&&"+E(catalog+"[0].id==="+J(first)));
                    await Click(redo);await p.Wait(Q(hat)+".value===''&&"+E(catalog+".length===1"));
                    var snapshot=(await p.Eval(E("JSON.stringify("+catalog+"[0])"))).S();
                    await Fit(hat,first);await Click(make);await p.Fill(Q(partName),"Twin cap");
                    await p.Fill(Q("[data-part-color]"),"#ff7711");await Click("[data-part-fill]");await Click(create);
                    await p.Wait(Q(partName)+"===null&&"+Q(hat)+".value==="+J(first)+"&&"+E(catalog+".length===2&&"+raw+"==="+J(prior)));
                    That((await p.Eval(E("JSON.stringify("+catalog+"[0])==="+J(snapshot)+"&&"+catalog+"[1].voxels.every(([k,c],i)=>c===0xff7711&&k==="+catalog+"[0].voxels[i][0])&&"+catalog+"[0].voxels.length==="+catalog+"[1].voxels.length")))!.GetValue<bool>(),"New part did not preserve the original and its joint coordinates");
                    second=(await p.Eval(E(catalog+"[1].id"))).S();
                    parts=(await p.Eval(E(stock))).S();
                    That(first!=second&&first.StartsWith("personal:")&&second.StartsWith("personal:"),"Personal part identity collision");
                    await Click(cancel);
                    await Open();
                    await Click(hat);await Click(search);await p.Fill(Q(search)," tWiN ");
                    await p.Wait(E("(()=>{const items=document.querySelectorAll('[data-part-choice]');return items.length===2&&items[0].textContent!==items[1].textContent})()"));
                    await Navigate("Tab",9,first);await Navigate("ArrowDown",40,second);
                    await Navigate("ArrowDown",40,first);await Navigate("ArrowUp",38,second);
                    await Navigate("Home",36,first);await Navigate("End",35,second);
                    await p.Wait(Q(save)+".disabled&&"+E("displayed.preview.preview.includes('basic:hat:cap')&&displayed.office.chief.includes('basic:hat:cap')&&"+raw+"==="+J(prior)));
                    await p.Capture(Path.Combine(tools.Evidence,"wardrobe-search.png"));
                    await p.Enter();await p.Wait(Focus(hat)+"&&"+Q(hat)+".value==="+J(second));
                    await p.Wait(E("displayed.preview.preview.includes("+J(second)+")&&displayed.office.chief.includes('basic:hat:cap')"));
                    await Click(hat);await p.Wait(Focus(Choice(second)));
                    await Click(search);await p.Fill(Q(search),"Twin cap");
                    await p.KeyPress("Tab","Tab",9,8);await p.Wait(Focus(dismiss));
                    await p.KeyPress("Tab","Tab",9);await p.Wait(Focus(search));
                    await Click(dismiss);await p.Wait(Focus(hat)+"&&"+Q(hat)+".value==="+J(second));
                    // Withdraw the focused result in this disposable profile before activation.
                    await Click(hat);await Click(search);await p.Fill(Q(search),"Twin cap");await Navigate("Tab",9,first);
                    await p.Eval(E("localStorage.setItem(partsKey,JSON.stringify({version:1,assets:["+catalog+"[1]]}))"));
                    await p.Enter();await p.Wait(Focus(hat)+"&&"+Q(modal+" [role=status]")+".textContent.includes('라이브러리')&&"+Q(hat)+".value==="+J(second));
                    await p.Wait(E("displayed.preview.preview.includes("+J(second)+")&&"+raw+"==="+J(prior)+"&&"+catalog+".length===1"));
                    await p.Eval(E("localStorage.setItem(partsKey,"+J(parts)+")"));
                    Console.WriteLine("Duplicate names, arrows, wrap, Home/End, modal Tab loop, cancel and withdrawn ID rejection OK");
                    await Fit(hat,first);
                    await p.Wait(E("displayed.preview.preview.includes("+J(first)+")&&!displayed.preview.preview.includes("+J(second)+")&&"+raw+"==="+J(prior)));
                    // The ID in redo disappeared. A rejected step must not consume
                    // history, fall back to a namesake, or replace the live draft.
                    await Click(undo);await p.Wait(Q(hat)+".value==="+J(second));
                    await p.Eval(E("localStorage.setItem(partsKey,JSON.stringify({version:1,assets:["+catalog+"[1]]}))"));
                    await Click(redo);
                    await p.Wait(Q(modal+" [role=status]")+".textContent.includes('라이브러리')&&!"+Q(redo)+".disabled&&"+Q(hat)+".value==="+J(second)+"&&"+E("displayed.preview.preview.includes("+J(second)+")&&"+raw+"==="+J(prior)));
                    await p.Eval(E("localStorage.setItem(partsKey,"+J(parts)+")"));
                    await Click(redo);await p.Wait(Q(hat)+".value==="+J(first)+"&&"+E("displayed.preview.preview.includes("+J(first)+")&&"+stock+"==="+J(parts)));
                    Console.WriteLine("Fitting history: unavailable part refused without consuming redo; original ID restored");
                    await Click(save);await p.Wait(E("displayed.office.chief.includes("+J(first)+")&&displayed.office.twin.includes('legacy')"));
                    prior=(await p.Eval(E(raw))).S();
                    That(prior.Contains(first)&&!prior.Contains("voxels")&&prior.Contains("basic:outfit:hoodie"),"Mixed gear is not reference-only");
                    // Start from the ID-only record. Test changing just the body
                    // without replacing any equipped assets or the library.
                    await Open();await p.Wait(bodyDefaults+"&&"+E(oldBody("office.chief")+"&&"+oldBody("preview.preview")));
                    var previousEquipment=(await p.Eval(E("JSON.stringify(JSON.parse("+raw+").equipment)"))).S();
                    await p.Fill(Q(model),"slim");await p.Fill(Q(skin),"#ab6237");await p.Fill(Q(eyes),"#23b476");
                    await p.Wait(bodyEdited+"&&"+E(newBody("preview.preview")+"&&"+oldBody("office.chief")+"&&"+raw+"==="+J(prior)));
                    await Click(undo);await p.Wait(Q(eyes)+".value==='#70b8ca'&&"+Q(skin)+".value==='#ab6237'");
                    await Click(undo);await p.Wait(Q(skin)+".value==='#edc7b4'&&"+Q(model)+".value==='slim'");
                    await Click(undo);await p.Wait(bodyDefaults+"&&"+Q(save)+".disabled&&"+E(oldBody("preview.preview")));
                    await Click(redo);await Click(redo);await Click(redo);await p.Wait(bodyEdited+"&&"+E(newBody("preview.preview")));
                    await Fit(hat,second);await p.Wait(bodyEdited+"&&"+E(newBody("preview.preview")+"&&displayed.preview.preview.includes("+J(second)+")"));
                    await Click(undo);await p.Wait(bodyEdited+"&&"+Q(hat)+".value==="+J(first));
                    await Click(cancel);await p.Wait(E(raw+"==="+J(prior)+"&&"+stock+"==="+J(parts)+"&&"+oldBody("office.chief")));
                    await Open();await p.Wait(bodyDefaults);
                    await p.Fill(Q(model),"slim");await p.Fill(Q(skin),"#ab6237");await p.Fill(Q(eyes),"#23b476");
                    await p.Wait(E(newBody("preview.preview")+"&&displayed.preview.preview.includes("+J(first)+")&&fittingTorso.includes('basic:outfit:hoodie')"));
                    await p.Capture(Path.Combine(tools.Evidence,"wardrobe-body.png"));
                    await Click(save);
                    await p.Wait(E(newBody("office.chief")+"&&displayed.office.chief.includes("+J(first)+")&&displayed.office.twin.includes('legacy')&&"+stock+"==="+J(parts)));
                    await p.Wait(E("JSON.stringify(JSON.parse("+raw+").equipment)==="+J(previousEquipment)));
                    prior=(await p.Eval(E(raw))).S();
                    That(prior.Contains("#ab6237")&&prior.Contains("#23b476")&&prior.Contains("slim")&&!prior.Contains("voxels"),"Body settings were not saved with existing IDs");
                    Console.WriteLine("Saved body-only change on observed scene: "+(await p.Eval(E("JSON.stringify(renderedBody.office)"))).S());
                    await Click(wardrobe);await Click(twin);await p.Wait(clean+"&&"+bodyDefaults+"&&"+E("displayed.preview.preview.includes('legacy')"));
                    await Click(cancel);
                    // Download the actual item from Home, then select that very file in
                    // Chromium. Only the operating system chooser is substituted.
                    await Open();
                    const string exportHat="[data-export-part=hat]",pickItem="[data-voxel-import]",fileInput=".office-wardrobe [data-voxel-file]";
                    var downloads=Directory.CreateDirectory(Path.Combine(tools.Evidence,"part-files")).FullName;
                    async Task<string> Download(string selector){
                        // CDP allow overwrites same-name downloads, so preserve both immutable receipts.
                        var folder=Directory.CreateDirectory(Path.Combine(downloads,selector==exportHat?"personal":"editor")).FullName;
                        await persistent.Send("Browser.setDownloadBehavior",new{behavior="allow",downloadPath=folder});
                        await Click(selector);
                        for(int attempt=0;attempt<150;attempt++){
                            var file=Directory.GetFiles(folder,"*.json").SingleOrDefault();
                            if(file!=null)return file;
                            await Task.Delay(100);
                        }
                        throw new IOException("No voxel item download from "+selector);
                    }
                    Task Choose(string file)=>p.ChooseFileInFrame(Q(fileInput),file,()=>Click(pickItem));
                    string originalFile=await Download(exportHat);
                    var exported=JsonNode.Parse(File.ReadAllText(originalFile))!;
                    var oldItems=JsonNode.Parse(parts)!["assets"]!.AsArray();
                    That(Path.GetFileName(originalFile)=="Twin cap.confectory-voxel.json"&&
                        exported.AsObject().Count==4&&exported["kind"].S()=="item"&&exported["format"].S()=="confectory-voxels"&&exported["version"].I()==1&&
                        JsonNode.DeepEquals(exported["item"],oldItems[0]),"Download must include exactly one unchanged personal item");
                    Console.WriteLine("Downloaded v923 item: "+new FileInfo(originalFile).Length+" bytes; ID, slot and all joint-local cells equal");
                    string stable=E(stock+"==="+J(parts)+"&&"+raw+"==="+J(prior));
                    string message=Q(modal+" [role=status]")+".textContent";
                    await p.Eval(E(Home(fileInput)+".dispatchEvent(new Event('cancel',{bubbles:true}))"));
                    await p.Wait(clean+"&&"+stable+"&&"+Q(hat)+".value==="+J(first));
                    var invalid=Path.Combine(downloads,"invalid.txt");
                    File.WriteAllText(invalid,"not JSON");
                    await Choose(invalid);await p.Wait(message+".includes('올바른')&&"+Q(partName)+"===null&&"+stable);
                    File.WriteAllBytes(invalid,new byte[1500001]);
                    await Choose(invalid);await p.Wait(message+".includes('1.5MB')&&"+stable);
                    var wrong=exported.DeepClone();
                    wrong["item"]!["slot"]="shoes";
                    File.WriteAllText(invalid,wrong.ToJsonString());
                    await Choose(invalid);await p.Wait(message+".includes('올바른')&&"+Q(partName)+"===null&&"+stable);
                    await Choose(originalFile);
                    await p.Wait(Q(partName)+"?.value==='Twin cap'&&"+stable);
                    await p.Capture(Path.Combine(tools.Evidence,"wardrobe-import.png"));
                    var again=JsonNode.Parse(File.ReadAllText(await Download("[data-part-export]")))!;
                    That(JsonNode.DeepEquals(exported,JsonNode.Parse(File.ReadAllText(originalFile))),"Original file changed");
                    var exportedId=again["item"]!["id"].S();
                    That(exportedId!=first&&exportedId!=second&&exportedId.StartsWith("personal:"),"Import reused an existing ID");
                    again["item"]!["id"]=first;
                    That(JsonNode.DeepEquals(again,exported),"Part editor changed the local coordinates or colors");
                    await Click("[data-part-cancel]");await p.Wait(Q(partName)+"===null&&"+stable+"&&"+clean);
                    await Choose(originalFile);await p.Wait(Q(partName)+"?.value==='Twin cap'&&"+stable);
                    await Click(create);await p.Wait(Q(partName)+"===null&&"+E(catalog+".length===3&&"+raw+"==="+J(prior)));
                    parts=(await p.Eval(E(stock))).S();
                    var afterItems=JsonNode.Parse(parts)!["assets"]!.AsArray();
                    imported=afterItems[2]!["id"].S();
                    That(imported!=exportedId&&imported!=first&&imported!=second&&imported.StartsWith("personal:")&&
                        JsonNode.DeepEquals(oldItems[0],afterItems[0])&&JsonNode.DeepEquals(oldItems[1],afterItems[1]),"Import overwrote a personal part");
                    var copy=afterItems[2]!.DeepClone();copy["id"]=first;
                    That(JsonNode.DeepEquals(copy,oldItems[0]),"Imported asset contents changed");
                    await p.Wait(Q(hat)+".value==="+J(imported)+"&&"+bodyEdited+"&&"+
                        E("displayed.preview.preview.includes("+J(imported)+")&&displayed.office.chief.includes("+J(first)+")&&"+raw+"==="+J(prior)));
                    await Click(undo);await p.Wait(Q(hat)+".value==="+J(first)+"&&"+Q(save)+".disabled&&"+E(stock+"==="+J(parts)));
                    await Click(redo);await p.Wait(Q(hat)+".value==="+J(imported));
                    await p.Capture(Path.Combine(tools.Evidence,"wardrobe-fitted.png"));
                    await Click(save);await p.Wait(E("displayed.office.chief.includes("+J(imported)+")&&displayed.office.twin.includes('legacy')"));
                    await p.Wait(E(raw+"==="+J(prior.Replace(first,imported))+"&&"+stock+"==="+J(parts)));
                    prior=prior.Replace(first,imported);
                    Console.WriteLine("Invalid JSON, over-limit, wrong slot and cancel preserved storage; imported same name and ID as new part, undo/redo and explicit fit OK");
                    // Both observed Helpers wear one local part. Their saved
                    // outfit records must never be rewritten by a library edit.
                    await Click(wardrobe);await Click(twin);await Fit(hat,imported);await Click(save);
                    await p.Wait(E("displayed.office.twin.includes("+J(imported)+")&&renderedBody.office.twin?.hatColor&&renderedBody.office.chief.hatColor===renderedBody.office.twin.hatColor"));
                    twinSaved=(await p.Eval(E(twinRaw))).S();
                    var previousColor=(await p.Eval(E("renderedBody.office.chief.hatColor"))).S();
                    That(previousColor!="56a1d9","Fixture already uses edited color");
                    string beforeEdit=stock+"==="+J(parts)+"&&"+unchangedFits()+"&&renderedBody.office.chief.hatColor==="+J(previousColor)+"&&renderedBody.office.twin.hatColor==="+J(previousColor);
                    async Task EditOriginal(){
                        await Click(hat);
                        await p.Wait(Q(Edit(cap))+"===null&&"+Q(Edit(imported))+"!==null");
                        await Click(Edit(imported));
                        await p.Wait(Q(partName)+"?.value==='Twin cap'&&"+Q(create)+".textContent.includes('원본 저장')");
                    }
                    async Task Recolor(){
                        await p.Fill(Q(partName),"Shared hat");
                        await p.Fill(Q("[data-part-color]"),"#56a1d9");await Click("[data-part-fill]");
                    }
                    await Open();await Fit(hat,second);
                    await EditOriginal();await Recolor();
                    await p.Wait(E(beforeEdit));await Click("[data-part-cancel]");
                    await p.Wait(Focus(hat)+"&&"+Q(hat)+".value==="+J(second)+"&&"+E(beforeEdit));
                    await EditOriginal();await Recolor();
                    // A stale wearer, even on a different Helper, refuses the
                    // whole edit. Simulate a concurrent browser in this profile.
                    await p.Eval(E("localStorage.setItem(twinKey,"+J(twinSaved.Replace(imported,first))+")"));
                    await Click(create);await p.Wait(Q(partStatus)+".textContent.includes('착용 연결')&&"+E(stock+"==="+J(parts)+"&&"+raw+"==="+J(prior)+"&&"+twinRaw+"==="+J(twinSaved.Replace(imported,first))));
                    await p.Eval(E("localStorage.setItem(twinKey,"+J(twinSaved)+");localStorage.setItem(partsKey,"+J(parts+" ")+")"));
                    await Click(create);await p.Wait(Q(partStatus)+".textContent.includes('다른 창')&&"+E(stock+"==="+J(parts+" ")+"&&"+unchangedFits()));
                    await p.Eval(E("localStorage.setItem(partsKey,"+J(parts)+")"));await Click("[data-part-cancel]");
                    await p.Wait(E(beforeEdit));
                    await EditOriginal();await Recolor();
                    await p.Capture(Path.Combine(tools.Evidence,"wardrobe-original.png"));
                    await p.Wait(E(beforeEdit));await Click(create);
                    await p.Wait(Q(partName)+"===null&&"+Q(hat)+".value==="+J(second)+"&&"+E(updatedFits()+"&&displayed.preview.preview.includes("+J(second)+")"));
                    var committed=(await p.Eval(E(stock))).S();
                    var editedItems=JsonNode.Parse(committed)!["assets"]!.AsArray();
                    That(editedItems.Count==3&&JsonNode.DeepEquals(editedItems[0],afterItems[0])&&JsonNode.DeepEquals(editedItems[1],afterItems[1]),"Original edit changed sibling items");
                    var expected=afterItems[2]!.DeepClone();
                    expected["name"]="Shared hat";
                    foreach(var voxel in expected["voxels"]!.AsArray())voxel![1]=0x56a1d9;
                    That(JsonNode.DeepEquals(editedItems[2],expected),"Original ID, slot, joints, coordinates, colors or name differ");
                    parts=committed;
                    await Click(undo);
                    await p.Wait(Q(hat)+".value==="+J(imported)+"&&"+Q(hat)+".title.includes('Shared hat')&&"+Q(save)+".disabled&&"+E(updatedFits()+"&&renderedBody.preview.preview.hatColor==='56a1d9'"));
                    await Click(redo);await p.Wait(Q(hat)+".value==="+J(second)+"&&"+E(updatedFits()));
                    await Click(cancel);await p.Wait(E(updatedFits()+"&&"+stock+"==="+J(parts)));
                    await p.Capture(Path.Combine(tools.Evidence,"wardrobe-wearers.png"));
                    Console.WriteLine("Same-ID personal edit: "+previousColor+" -> 56a1d9 on both active Helpers; draft, undo/redo, cancellation, stale wearer and library rejection, other items and both outfit records OK");
                    Console.WriteLine("Saved personal parts: "+(await p.Eval(E("JSON.stringify("+catalog+".map(a=>[a.id,a.slot,a.name,a.voxels.length]))"))).S());
                    await Open();await Fit(hat,glasses);await Click(make);
                    await p.Eval("(()=>{const o=JSON.parse("+editor+".officeObservationKey)[0];o.helpers=o.helpers.filter(h=>h.id!=='chief');"+frame+".contentWindow.postMessage({kind:'home-workspace-observation',id:'studio',observation:o},location.origin)})()");
                    await p.Wait(Q(modal)+"===null&&"+Q(partName)+"===null&&"+E("!displayed.office.chief&&"+stock+"==="+J(parts)+"&&"+raw+"==="+J(prior)));
                    await Click(wardrobe);await Click(twin);await p.Wait(clean+"&&"+E("displayed.preview.preview.includes("+J(imported)+")"));await Click(cancel);
                }else if(cycle==1){
                    await p.Wait(E(raw+"==="+J(prior)+"&&"+stock+"==="+J(parts)+"&&displayed.office?.chief?.includes("+J(imported)+")"));
                    await p.Wait(E(updatedFits()));
                    Console.WriteLine("Restored both original-edit colors and outfit IDs after restart");
                    await Click(wardrobe);await Click(twin);await Click(reset);await Click(save);
                    await p.Wait(E(twinRaw+"===null&&displayed.office.twin?.includes('legacy')&&displayed.office.chief?.includes("+J(imported)+")"));
                    Console.WriteLine("Restored equipment on observed scene: "+(await p.Eval(E("JSON.stringify(displayed.office)"))).S());
                    await Open();await p.Wait(Q(hat)+".value==="+J(imported)+"&&"+Q("[data-wardrobe-slot=outfit]")+".value==='basic:outfit:hoodie'");
                    await p.Wait(bodyEdited+"&&"+E(newBody("preview.preview")+"&&"+newBody("office.chief")+"&&displayed.office.twin.includes('legacy')"));
                    Console.WriteLine("Restored body on observed scene: "+(await p.Eval(E("JSON.stringify(renderedBody.office)"))).S());
                    await Click(reset);await p.Wait(bodyDefaults+"&&"+E("displayed.preview.preview.includes('legacy')"));
                    await Click(undo);await p.Wait(bodyEdited+"&&"+Q(save)+".disabled&&"+E(newBody("preview.preview")));
                    await p.Capture(Path.Combine(tools.Evidence,"wardrobe-restored.png"));
                    // Simulate a stale tab and a removed part in the disposable browser.
                    await Fit(hat,glasses);
                    var missing=prior.Replace(imported,"basic:hat:withdrawn");
                    await p.Eval(E("localStorage.setItem(appearanceKey,"+J(missing)+")"));
                    await Click(save);await p.Wait(Q(modal+" [role=status]")+".textContent.includes('다른 창')&&"+E(raw+"==="+J(missing)));
                    await Click(cancel);await Click("#office-panels");await Click("#office-open");
                    await p.Wait(E("displayed.office.chief?.includes('legacy')"));
                    await Open();await p.Wait(Q(modal+" [role=status]")+".textContent.includes('찾을 수 없어')");
                    await p.Wait(Q(model)+".disabled&&"+Q(skin)+".disabled&&"+Q(eyes)+".disabled");
                    await p.Eval("((f)=>{f.value='#aaccff';f.dispatchEvent(new f.ownerDocument.defaultView.Event('change'));return true})("+Q(skin)+")");
                    await p.Wait(bodyDefaults+"&&"+Q(save)+".disabled&&"+Q(undo)+".disabled&&"+E(raw+"==="+J(missing)));
                    await Click(cancel);await p.Wait(E(raw+"==="+J(missing)));
                    await Open();await Click(reset);await p.Wait("!"+Q(model)+".disabled");await Click(undo);
                    await p.Wait(Q(model)+".disabled&&"+Q(skin)+".disabled&&"+Q(eyes)+".disabled");
                    Console.WriteLine("Body edits rejected on missing part, including after undo of an explicit reset");
                    await p.Wait(Q(save)+".disabled&&"+Q(modal+" [role=status]")+".textContent.includes('찾을 수 없어')&&"+E(raw+"==="+J(missing)));
                    await Click(redo);await Click(save);await p.Wait(E(raw+"===null&&displayed.office.chief?.includes('legacy')"));
                    await Open();await Fit(hat,second);await Click(save);
                    await p.Wait(E("displayed.office.chief.includes("+J(second)+")&&"+stock+"==="+J(parts)));
                    Console.WriteLine("Re-equipped from private library: "+(await p.Eval(E("JSON.stringify(displayed.office)"))).S());
                    async Task<string> Export(string folderName){
                        var dir=Directory.CreateDirectory(Path.Combine(tools.Evidence,"character-files",folderName)).FullName;
                        await persistent.Send("Browser.setDownloadBehavior",new{behavior="allow",downloadPath=dir});
                        await Click("[data-character-export]");
                        for(int attempt=0;attempt<150;attempt++){
                            var file=Directory.GetFiles(dir,"*.json").SingleOrDefault();
                            if(file!=null)return file;
                            await Task.Delay(100);
                        }
                        throw new IOException("No character export");
                    }
                    Task Load(string path)=>p.ChooseFileInFrame(Q(".office-wardrobe [data-character-file]"),path,()=>Click("[data-character-import]"));
                    await Open();
                    string originalFile=await Export("local");
                    var doc=JsonNode.Parse(File.ReadAllText(originalFile))!;
                    var c=doc["character"]!;
                    var worn=c["assets"]!.AsArray();
                    That(doc["kind"].S()=="character"&&c["equipment"]!["hat"].S()==second&&
                        JsonNode.DeepEquals(worn,doc["library"]!["assets"])&&!File.ReadAllText(originalFile).Contains(imported),"Outfit leaked unrelated parts");
                    await Click(cancel);
                    var helperRaw=(await p.Eval(E(raw))).S();
                    string intact=E(stock+"==="+J(parts)+"&&"+raw+"==="+J(helperRaw)+"&&"+twinRaw+"===null&&displayed.office.twin.includes('legacy')");
                    await Click(wardrobe);await Click(twin);
                    await Load(originalFile);await p.Wait(Q(hat)+".value==="+J(second)+"&&"+intact);
                    await Click(undo);await p.Wait(Q(save)+".disabled&&"+intact);
                    await Click(redo);await p.Wait(Q(hat)+".value==="+J(second));
                    var bad=doc.DeepClone();
                    bad["character"]!["equipment"]!["hat"]="missing";
                    var broken=Path.Combine(tools.Evidence,"missing-character.json");
                    File.WriteAllText(broken,bad.ToJsonString());await Load(broken);
                    await p.Wait(Q(modal+" [role=status]")+".textContent.includes('형식')&&"+Q(hat)+".value==="+J(second)+"&&"+intact);
                    c["model"]="slim";c["preset"]="forest";
                    c["colors"]!["skin"]="#ab6237";c["colors"]!["eyes"]="#23b476";c["colors"]!["dark"]="#338811";
                    var accessory=worn.Single(a=>a!["slot"].S()=="hat")!;
                    foreach(var pair in accessory["voxels"]!.AsArray())pair![1]=0x56a1d9;
                    doc["library"]!["assets"]=worn.DeepClone();
                    var external=Path.Combine(tools.Evidence,"character-files","foreign.json");
                    File.WriteAllText(external,doc.ToJsonString());
                    await Load(external);
                    string fitted=bodyEdited+"&&"+E(newBody("preview.preview")+"&&renderedBody.preview.preview.hatColor==='56a1d9'");
                    await p.Wait(fitted+"&&"+intact);
                    await Click(cancel);await p.Wait(intact);
                    await Click(wardrobe);await Click(twin);await Load(external);
                    await p.Wait(fitted+"&&"+intact);
                    await Click(undo);await p.Wait(Q(save)+".disabled&&"+bodyDefaults);
                    await Click(redo);await p.Wait(fitted);
                    fresh=(await p.Eval(Q(hat)+".value")).S();
                    That(fresh.StartsWith("personal:")&&!parts.Contains(fresh),"Different origin reused a local ID");
                    await p.Capture(Path.Combine(tools.Evidence,"wardrobe-character.png"));
                    await p.Eval(E("window.beforeWrite=Storage.prototype.setItem;Storage.prototype.setItem=function(k,v){if(k===partsKey)throw Error('test quota');return beforeWrite.call(this,k,v)};true"));
                    await Click(save);await p.Wait(Q(modal+" [role=status]")+".textContent.includes('저장하지 못')&&"+intact+"&&"+fitted);
                    await p.Eval(E("Storage.prototype.setItem=beforeWrite;true"));
                    await Click(save);
                    await p.Wait(E(raw+"==="+J(helperRaw)+"&&displayed.office.chief.includes("+J(second)+")&&displayed.office.twin.includes("+J(fresh)+")&&"+newBody("office.twin")+"&&renderedBody.office.twin.hatColor==='56a1d9'"));
                    var previous=JsonNode.Parse(parts)!["assets"]!.AsArray();
                    parts=(await p.Eval(E(stock))).S();
                    var after=JsonNode.Parse(parts)!["assets"]!.AsArray();
                    That(after.Count==previous.Count+1&&previous.Select((a,i)=>JsonNode.DeepEquals(a,after[i])).All(x=>x),"Changed original or unselected parts");
                    prior=helperRaw;
                    await Click(wardrobe);await Click(twin);await p.Wait(fitted+"&&"+clean);
                    var again=JsonNode.Parse(File.ReadAllText(await Export("roundtrip")))!;
                    c["equipment"]!["hat"]=fresh;accessory["id"]=fresh;
                    That(JsonNode.DeepEquals(c,again["character"]),"Model, palette, equipment, joints or voxels changed");
                    await Click(cancel);
                    Console.WriteLine("Character download, preview undo/redo, missing part, cancel, quota rollback and foreign-ID remap PASS");
                }else{
                    await p.Wait(E(raw+"==="+J(prior)+"&&"+stock+"==="+J(parts)+"&&displayed.office.chief?.includes("+J(second)+")&&displayed.office.twin?.includes("+J(fresh)+")&&"+newBody("office.twin")+"&&renderedBody.office.twin.hatColor==='56a1d9'"));
                    await Click(wardrobe);await Click(twin);await p.Wait(clean+"&&"+bodyEdited+"&&"+Q(hat)+".value==="+J(fresh));
                    await Click(reset);await Click(undo);await p.Wait(bodyEdited+"&&"+Q(save)+".disabled");
                    await Click(cancel);
                    Console.WriteLine("Character and separate original restored after restart PASS");
                }
                Console.WriteLine("Wardrobe Home cycle "+cycle+": "+(await p.Eval(E("JSON.stringify(displayed.office)"))).S());
                That((await p.Eval(state+".sequence")).I()==seq&&Frames(store).Count==0&&host.Results==0&&
                    (await p.Eval(E(field+".dirty&&"+field+".input.value==='716'")))!.GetValue<bool>(),"Wardrobe changed project, draft or helper sequence");
            }catch{
                await p.Capture(Path.Combine(tools.Evidence,"wardrobe-failure.png"));throw;
            }
        }
        pass("Home private Helper wardrobe: character import/export, existing private part edit with two wearers, private voxel file round trip and rejection, model and skin/eye geometry, body-only save, isolated fitting undo/redo, pose, slot search, focus, keyboard, IME events, stale IDs, voxel authoring, library isolation, duplicate names, re-equip, preview isolation, cancel, save, observation loss, restart, stale data, missing part and reset");
    }

    async Task WorkspaceWorkerHome(string source,string target)
    {
        string store=source+"-worker-store",config=source+"-worker.json";
        var (approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="studio",label="Studio",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash,localSupervision=true}}}));
        await using var host=await StartHome(config);
        await host.ParticipantReply("owner studio "+secret,true);
        await using var p=await browser.NewPage(host.Url);
        await p.Viewport(1600,1050);
        string Home(string css)=>"document.querySelector("+J(css)+")";
        const string editor="editors.get('studio')",state=editor+".helperState";
        const string frame="document.querySelector('iframe[data-project=studio]')";
        string E(string expr)=>frame+".contentWindow.eval("+J(expr)+")";
        string Q(string css)=>E(Home(css));
        Task Click(string css)=>ClickOfficeControl(p,Q(css),css);
        await p.Fill(Home("#home-token"),host.Token);
        await p.Click(Home("#home-connect"));
        await p.PointerClick(Home("[data-open-project=studio]"));await p.Wait(editor+"?.ready");
        string field=Page.State(target,"Count");
        await p.Eval(E(Page.OpenAction(target)));await p.Wait(E(field+"?.input"));
        await p.Fill(E(field+".input"),"745");await p.Wait(E(field+".dirty"));
        var open=(await p.Eval(E("JSON.stringify([...documents.keys()])"))).S();
        await p.Click(Home("#helper-toggle"));await p.Click(Home("#helper-start"));
        await p.Wait(state+"?.state==='ready'",150);
        // Arrange actual native local workers only in this disposable fixture.
        async Task Command(string action,string task="",string id="")
        {
            if(!(await p.Eval(editor+".helperOpen"))!.GetValue<bool>())await p.Click(Home("#helper-toggle"));
            await p.Wait(state+".pending===null");int next=(await p.Eval(state+".sequence")).I()+1;
            await SupervisionFixture(p,new{action,task,actor="chief",team=action=="recruit"?"twin":"chief",text="private goal "+task,extra="local only",epoch=1,target=id,field=id==""?"":"Count"});
            if(action=="close")await p.Wait(state+".state==='closed'",60);
            else {
                await p.Wait(state+".sequence==="+next+"&&"+state+".pending===null",45);
                That((await p.Eval(state+".runtime.accepted"))!.GetValue<bool>(),"Fixture setup "+action+" failed: "+(await p.Eval(state+".runtime.reason")).S());
            }
        }
        string Worker(string task)=>state+".runtime.tasks.find(t=>t.task==="+J(task)+").worker";
        await Command("recruit");
        await Command("assign-proposal","first",target);await Command("start","first");
        await Command("assign-proposal","second",Id("Anchortwo"));await Command("start","second");
        await Command("assign","unknown");await Command("start","unknown");
        await p.Click(Home("#helper-panel-close"));
        string first=(await p.Eval(Worker("first"))).S(),second=(await p.Eval(Worker("second"))).S(),unknown=(await p.Eval(Worker("unknown"))).S();
        That(first!=second&&first.Length==32&&second.Length==32,"Missing real worker identity");
        int seq=(await p.Eval(state+".sequence")).I();
        var labels=await p.Eval(E("Object.fromEntries(officeSource().helpers.flatMap(h=>h.workers.map(w=>[w.id,w.label])))"));
        string Label(string worker)=>labels![worker].S();
        if((await p.Eval(Q("#finder")+".hidden"))!.GetValue<bool>())await p.Click(Q("#finder-toggle"));
        await Click("#office-open");await p.Wait(Q("#office-host")+".dataset.officeStatus==='ready'",45);
        const string menu="dialog.find-placement[open]",result=menu+" .office-team>button",follow="[data-office-radial=follow]";
        const string active="document.querySelector('.voxel-office').classList.contains('is-following')";
        const string camera="JSON.stringify(officeState.view.camera())";
        async Task Search(string term)
        {
            await Click("#find-placement");await p.Wait(Q(menu+" select")+".value==='workers'");
            await p.Fill(Q(menu+" input"),term);
        }
        async Task Tracked(string worker)
        {
            var currentLabel=E("officeSource().helpers.flatMap(h=>h.workers).find(w=>w.id==="+J(worker)+")?.label");
            await p.Wait(E(active)+"&&"+Q(".office-radial-name")+"?.textContent.includes("+currentLabel+")");
            await p.Wait(Q(follow)+"?.getAttribute('aria-pressed')==='true'&&"+Q(follow)+".getAnimations().every(a=>a.playState==='finished')");
            // Actor labels have the full native ID. Their projected x must track
            // the centre of the viewport, independently of room or activity.
            await p.Wait(E("(()=>{const label=document.querySelector('[data-native-task=\\\""+worker+"\\\"]'),canvas=document.querySelector('.office-scene>canvas');return label?.classList.contains('is-radial-selected')&&Math.abs(parseFloat(label.style.left)-canvas.clientWidth/2)<1})()"));
        }
        await Search(Label(unknown));
        await p.Wait(Q(result)+"?.disabled&&"+Q(result)+".textContent.includes('위치 미확인')");
        await p.Enter();await p.Wait(Q(menu)+"!==null&&"+E("!"+active));
        await p.Fill(Q(menu+" input"),"private goal");await p.Wait(Q(result)+"===null");
        await p.Escape();
        await Search("Anchorone");await p.Wait(Q(result)+"?.textContent.includes("+J(Label(first))+")");
        That((await p.Eval(E("document.querySelectorAll("+J(result)+").length===1&&!document.querySelector('dialog[open]').textContent.includes('745')")))!.GetValue<bool>(),"Exposed draft or unrelated workers");
        await Click(result);await Tracked(first);
        await p.Capture(Path.Combine(tools.Evidence,"office-tracked.png"));
        await Click(follow);await p.Wait(E("!"+active));
        var stationary=(await p.Eval(E(camera))).S();
        await Search("Anchortwo");await p.Enter();await Tracked(second);
        var followed=(await p.Eval(E(camera))).S();
        await p.KeyPress("ArrowRight","ArrowRight",39);await p.Wait(E("!"+active));
        var moved=(await p.Eval(E(camera))).S();
        Console.WriteLine("Follow released at "+stationary+"; second worker followed by manual pan "+moved);
        That(moved!=followed,"Manual camera did not move");
        // Collision at the display boundary only. Keep the exact authorized
        // IDs, worker status, targets and coordinates from the live session.
        await p.Eval("(()=>{const o=JSON.parse("+editor+".officeObservationKey)[0];for(const h of o.helpers)h.name='Twin';"+frame+".contentWindow.postMessage({kind:'home-workspace-observation',id:'studio',observation:o},location.origin)})()");
        await p.Wait(E("officeSource().helpers.filter(h=>h.name==='Twin').length===2"));
        await Search("Twin");
        await p.Wait(E("document.querySelectorAll('.office-team').length===2&&document.querySelector('.office-team').textContent.includes('Twin (1)')"));
        await p.Capture(Path.Combine(tools.Evidence,"office-workers.png"));
        foreach(int i in new[]{1,2}){
            if(i==2)await Search("Twin");
            string expected=(await p.Eval(E("officeSource().helpers["+(i-1)+"].id"))).S();
            await Click(".office-team:nth-of-type("+i+") summary button");
            await p.Wait(E(active+"&&[...document.querySelectorAll('.office-label.is-radial-selected')].some(e=>e.dataset.officeId==="+J(expected)+")"));
        }
        const string chat="[data-office-radial=chat]";
        await p.Wait(Q(chat)+"?.getAnimations().every(a=>a.playState==='finished')");
        await p.Capture(Path.Combine(tools.Evidence,"office-chat-entry.png"));
        await Click(chat);
        await p.Wait(editor+".helperOpen&&"+editor+".helperSelected==="+E("officeSource().helpers[1].id")+"&&"+state+".pending===null&&!"+editor+".helperSending");
        That((await p.Eval(state+".sequence")).I()<=seq+1,"Navigation issued work or sent a message");
        await p.Fill(Home("#helper-chat-input"),"local draft from the studio");
        await p.Capture(Path.Combine(tools.Evidence,"office-chat.png"));
        await p.PointerClick(Home("#helper-panel-close"));
        await p.PointerClick(Home("[data-helper-id="+(await p.Eval(E("officeSource().helpers[1].id"))).S()+"]"));
        await p.Wait(Home("#helper-chat-input")+".value==='local draft from the studio'");
        await p.PointerClick(Home("[data-helper-id="+(await p.Eval(E("officeSource().helpers[1].id"))).S()+"]"));
        await p.Wait("!"+editor+".helperOpen");
        seq=(await p.Eval(state+".sequence")).I();
        // A suspended office retains the selected actor. Only explicit stop,
        // camera movement or loss of that actor cancels following.
        await Click("#office-panels");await p.Wait(Q("#office-host")+".hidden");
        await Click("#office-open");await p.Wait("!"+Q("#office-host")+".hidden&&"+E(active));
        await Search(Label(second));await Click(result);await Tracked(second);
        That((await p.Eval(state+".sequence")).I()==seq,"Following sent a command");
        // Display numbers are reused after removal. Search the actual target
        // so the unrelated unlocated Worker taking number two cannot match.
        await Search("Anchortwo");await p.Wait(Q(result)+"?.textContent.includes("+J(Label(second))+")");
        await p.Eval("window.priorHit="+Q(result));
        await Command("cancel","second");
        await p.Wait(E("!"+active+"&&!document.querySelector('[data-native-task=\\\""+second+"\\\"]')")+"&&"+Q(result)+"===null");
        await p.Click(Home("#helper-panel-close"));
        var before=(await p.Eval(E(camera))).S();
        await p.Eval("priorHit.click()");await p.Wait(E("!"+active));
        That((await p.Eval(E(camera))).S()==before,"Retired worker result moved camera");
        // The surviving worker can also be renumbered by the new observation.
        // Find its original assignment and check the live label and native ID.
        await p.Escape();await Search("Anchorone");await Click(result);await Tracked(first);
        await Command("close");
        await p.Wait(E("!"+active+"&&!document.querySelector('.office-worker-label')"));
        await p.Click(Home("#helper-panel-close"));await Search("");
        await p.Wait(Q(menu)+".textContent.includes('관측 중인 작업자가 없습니다.')");await p.Escape();
        await Click("#office-panels");
        That((await p.Eval(E(field+".dirty&&"+field+".input.value==='745'&&JSON.stringify([...documents.keys()])==="+J(open))))!.GetValue<bool>()&&
            Frames(store).Count==0&&host.Results==0,"Worker navigation opened documents, emitted edits, ran the project or lost the draft");
        pass("Home 3D native Worker location, ambiguous names, exact follow, manual and explicit stop, revoked result, observation close and panel return without project writes");
    }


    async Task WorkspaceMapHome(string source,string category,string one)
    {
        string store=source+"-map-store",config=source+"-map.json";
        var (approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="studio",label="Studio",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval}}}));
        await using var host=await StartHome(config);
        await using var p=await browser.NewPage(host.Url);
        await p.Viewport(1600,1050);
        await p.Fill("document.querySelector('#home-token')",host.Token);
        await p.Click("document.querySelector('#home-connect')");
        await p.PointerClick("document.querySelector('[data-open-project=studio]')");
        await p.Wait("editors.get('studio')?.ready");
        const string frame="document.querySelector('iframe[data-project=studio]')";
        string E(string expr)=>frame+".contentWindow.eval("+J(expr)+")";
        string Q(string css)=>E("document.querySelector("+J(css)+")");
        string Room(string id)=>"[data-office-map-list='"+id+"']";
        Task Click(string css)=>ClickOfficeControl(p,Q(css),css);
        async Task CheckLocation(string id)
        {
            await p.Wait(Q(Room(id))+".getAttribute('aria-current')==='location'&&"+Q("[data-office-map-room='"+id+"']")+".dataset.current==='true'&&"+
                Q("#office-room")+".textContent==="+Q(Room(id))+".textContent.trim()&&"+E("document.querySelectorAll('[data-office-map-list][data-current=true]').length===1"));
            That((await p.Eval(E("(()=>{const c=officeState.view.camera(),pin=document.querySelector('[data-office-camera]').transform.baseVal.getItem(0).matrix;return Math.abs(pin.e-(c.x-c.z)*Math.SQRT1_2)<.001&&Math.abs(pin.f-(c.x+c.z)*Math.SQRT1_2*.56)<.001})()")))!.GetValue<bool>(),"Wrong camera projection");
        }
        string field=Page.State(one,"Count");
        await p.Eval(E(Page.OpenAction(one)));await p.Wait(E(field+"?.input"));
        await p.Fill(E(field+".input"),"71");await p.Wait(E(field+".dirty"));
        string kept=(await p.Eval(E("JSON.stringify([...documents.keys()])"))).S();
        if((await p.Eval(Q("#finder")+".hidden"))!.GetValue<bool>())await p.Click(Q("#finder-toggle"));
        await Click("#office-open");
        await p.Wait(Q("#office-host")+".dataset.officeStatus==='ready'",45);
        const string map="#office-map",toggle="#office-map-toggle",scene=".office-scene>canvas";
        var camera=E("JSON.stringify(officeState.view.camera())");
        const string menu="dialog.find-placement[open]",hit=menu+">div>button",back="#desk-find-hit button:first-of-type";
        var prior=(await p.Eval(camera)).S();
        string left=Id("Officeleft"),right=Id("Officeright");
        async Task Elements(string term)
        {
            await Click("#find-placement");await p.Fill(Q(menu+" select"),"name");
            await p.Fill(Q(menu+" input"),term);
        }
        async Task Returned()
        {
            await Click(back);
            await p.Wait(camera+"==="+J(prior)+"&&"+Q("#desk-find-hit")+"===null&&"+Q("#office-work-target")+".value===''");
        }
        async Task Station(string id,string room)
        {
            await CheckLocation(room);
            await p.Wait(Q("#office-work-target")+".value==="+J(id)+"&&"+Q(".office-inspector header strong")+"?.textContent==='Twin panel'&&"+Q("[data-inspect-open]")+"!==null");
            await p.Wait(E(field+".dirty&&"+field+".input.value==='71'&&JSON.stringify([...documents.keys()])==="+J(kept)));
        }
        await Elements("tWiN");
        Console.WriteLine("Element placements: "+(await p.Eval(Q(menu+">div")+".textContent")).S());
        await p.Wait(E("document.querySelectorAll("+J(hit)+").length===2&&[...document.querySelectorAll("+J(hit)+")].every(b=>b.textContent.includes('보관함'))"));
        await p.Capture(Path.Combine(tools.Evidence,"office-elements.png"));
        bool leftFirst=(await p.Eval(Q(hit)+".textContent.includes('Officezone')"))!.GetValue<bool>();
        await Click(hit+":nth-of-type("+(leftFirst?1:2)+")");await Station(left,category);
        await p.Capture(Path.Combine(tools.Evidence,"office-station.png"));await Returned();
        await Click("#find-placement");await p.Fill(Q(menu+" input"),"Twin panel");
        await Click(menu+" .office-related button:nth-of-type("+(leftFirst?2:1)+")");await Station(right,"__concept");await Returned();
        await Elements("");
        await p.Wait(E("document.querySelector("+J(hit)+")?.textContent.includes(kindName('category'))"));
        await p.Fill(Q(menu+" input"),"view");
        await p.Wait(E("document.querySelectorAll("+J(hit)+").length>=2&&document.querySelector("+J(menu)+").textContent.includes('Twin panel')"));
        await p.Fill(Q(menu+" input"),"Officezone");await p.Enter();await CheckLocation(category);await Returned();
        await Click("#find-placement");await p.Fill(Q(menu+" input"),"a");
        await p.Wait(E("document.querySelectorAll('.office-related button').length===4"));
        await Click(menu+" .office-related button:last-child");await p.Wait(Q(menu+" select")+".value==='name'&&"+Q(menu+" input")+".value==='a'");
        await p.Escape();
        await Elements("External");await p.Wait(Q(hit)+"===null");await p.Escape();
        // Exercise withdrawal at the actual catalog-delta boundary, including
        // a previously rendered hit whose room disappears just before click.
        await Elements("Twin panel");
        await p.Eval(E("window.priorOfficeRow=catalogEntries.get("+J(left)+");window.oldOfficeHit=officeState.view.elements().find(o=>o.id==="+J(left)+");addCatalogObject("+J(left)+",{...priorOfficeRow,folder:null});document.querySelector("+J(hit+":nth-of-type("+(leftFirst?1:2)+")")+").click()"));
        await p.Wait(Q(menu)+"===null&&"+camera+"==="+J(prior));
        await Elements("Twin panel");
        await p.Eval(E("addCatalogObject("+J(left)+",{...priorOfficeRow,folder:'Missing'})"));
        await p.Wait(E("document.querySelectorAll("+J(hit)+").length===1&&!document.querySelector("+J(menu)+").textContent.includes('Officeleft')&&!officeState.view.navigate('object',priorOfficeRow.id,oldOfficeHit)"));
        await p.Eval(E("addCatalogObject(priorOfficeRow.id,{...priorOfficeRow,ownership:'read-only'})"));
        await p.Wait(E("!officeState.view.navigate('object',priorOfficeRow.id)&&!document.querySelector("+J(menu)+").textContent.includes('Officeleft')"));
        await p.Eval(E("removeCatalogObject(priorOfficeRow.id)"));
        await p.Wait(E("!officeState.view.navigate('object',priorOfficeRow.id)&&!officeState.view.navigate('object','Integrated.Lib::External')"));
        await p.Eval(E("addCatalogObject(priorOfficeRow.id,priorOfficeRow);delete window.oldOfficeHit;delete window.priorOfficeRow"));
        await p.Wait(E("document.querySelectorAll("+J(hit)+").length===2"));await p.Escape();
        That((await p.Eval(camera)).S()==prior,"Rejected location changed camera");
        Console.WriteLine("Element origin restored after both stations and category, stale and forbidden placements blocked: "+prior);
        pass("Home 3D elements: twin views in different rooms, worker shortcuts, exact camera return and withdrawn placements");
        await Click(map);await Click(Room(category));await CheckLocation(category);
        // The native radial buttons expand from a translated hit box.
        await p.Wait(Q("[data-office-radial=connected]")+".getAnimations().every(a=>a.playState==='finished')");
        await Click("[data-office-radial=connected]");
        await p.Capture(Path.Combine(tools.Evidence,"office-connected.png"));
        Console.WriteLine("Connected rooms: "+(await p.Eval(E("JSON.stringify([...document.querySelectorAll('[data-office-connected-room]')].map(b=>b.dataset.officeConnectedRoom))"))).S());
        await Click("[data-office-connected-room='__concept']");await CheckLocation("__concept");
        await p.Wait(Q("[data-office-radial=connected]")+".getAnimations().every(a=>a.playState==='finished')");
        await p.Capture(Path.Combine(tools.Evidence,"office-parent.png"));
        await Click("[data-office-connected-room='"+category+"']");await CheckLocation(category);
        await Click(map);
        string before=(await p.Eval(camera)).S();
        string box=Q(".office-map-full")+".getAttribute('viewBox')";
        string full=(await p.Eval(box)).S();
        await Click("[data-office-map-zoom=in]");await p.Wait(box+"!=="+J(full));
        await Click("[data-office-map-reset]");await p.Wait(box+"==="+J(full));
        await p.Escape();await p.Wait(E("document.activeElement.id==='office-map'"));
        That((await p.Eval(camera)).S()==before,"Full map browsing moved camera");
        Console.WriteLine("Map close focus restored without moving camera");
        await Click(map);await Click(Room("__cafe"));await CheckLocation("__cafe");
        await p.Eval(Q(scene)+".focus()");
        await p.KeyPress("ArrowRight","ArrowRight",39);
        await CheckLocation("__cafe");
        Console.WriteLine("Camera leaving cafe from "+(await p.Eval(camera)).S());
        for(int i=0;i<30&&(await p.Eval(Q(Room("__cafe"))+".dataset.current")).S()=="true";i++)await p.KeyPress("ArrowRight","ArrowRight",39);
        await p.Wait(E("!document.querySelector('[data-office-map-list][data-current=true]')&&document.querySelector('#office-room').textContent==='—'"));
        await p.KeyPress("ArrowLeft","ArrowLeft",37);await CheckLocation("__cafe");
        await Click("#find-placement");
        await p.Wait(E("document.querySelectorAll('dialog[open] [data-find-zone]').length===5"));
        await Click("[data-find-zone=__info]");await CheckLocation("__info");
        await Click("#find-placement");await p.Fill(Q("dialog[open].find-placement select"),"text");
        await p.Fill(Q("dialog[open].find-placement input"),"officeZoNe");
        await p.Wait(Q("dialog[open].find-placement>div button small")+"?.textContent==='방 이름'");
        await Click("dialog[open].find-placement>div button");await CheckLocation(category);
        Console.WriteLine("Workspace finder: five zones, info shortcut and mixed case room jump");
        await p.Capture(Path.Combine(tools.Evidence,"office-room.png"));
        var point=await p.Eval("(e=>{const f=e.ownerDocument.defaultView.frameElement,o=f.getBoundingClientRect(),r=e.getBoundingClientRect();return [o.left+f.clientLeft+r.left+r.width/2,o.top+f.clientTop+r.top+r.height/2]})("+Q(scene)+")");
        string pointer=Q("[data-office-pointer]");
        await p.HoverAt(point![0].D(),point[1].D());
        await p.Wait(E("(()=>{const pin=document.querySelector('[data-office-camera]').transform.baseVal.getItem(0).matrix,marker=document.querySelector('[data-office-pointer]');if(marker.getAttribute('visibility')!=='visible')return false;const m=marker.transform.baseVal.getItem(0).matrix;return Math.hypot(pin.e-m.e,pin.f-m.f)<.05})()"));
        await p.HoverAt(point[0].D()+95,point[1].D()+60);
        await p.Wait(pointer+".getAttribute('visibility')==='visible'");
        string marker=pointer+".getAttribute('transform')";
        string old=(await p.Eval(marker)).S();
        await p.HoverAt(point[0].D()+125,point[1].D()+72);await p.Wait(marker+"!=="+J(old));
        string moved=(await p.Eval(marker)).S();
        await p.WheelAt(point[0].D()+125,point[1].D()+72,-150);await p.Wait(marker+"!=="+J(moved));
        await CheckLocation(category);
        Console.WriteLine("Home map: category/parent/child, full zoom/reset/Esc, cafe boundary exit and return; pointer "+old+" -> "+moved+" -> "+(await p.Eval(marker)).S());
        await p.Capture(Path.Combine(tools.Evidence,"office-pointer.png"));
        before=(await p.Eval(camera)).S();
        await Click(toggle);await p.Wait(pointer+".getAttribute('visibility')==='hidden'&&"+Q(".office-map-preview")+".getBoundingClientRect().width===0");
        await Click(map);await CheckLocation(category);await p.Capture(Path.Combine(tools.Evidence,"office-full.png"));await Click("[data-office-map-close]");
        await Click("#office-panels");await Click("#office-open");await CheckLocation(category);
        That((await p.Eval(camera)).S()==before&&(await p.Eval(Q(toggle)+".getAttribute('aria-expanded')")).S()=="false","Panel return lost location or collapse");
        // Enter with an unrelated Finder filter and a folded sidebar. The
        // storage action must select the native classification, not this filter.
        const string ret="#office-folder-return",path="#browse-path",radial="[data-office-radial=open]";
        string child=Id("Officechild"),foreign="Integrated.Lib::Officezone";
        await p.Wait(E("catalogEntries.has("+J(foreign)+")&&!officeSource().objects.some(o=>o.id==="+J(foreign)+")"));
        await p.Fill(Q("#catalog-kind"),"schema");await p.Fill(Q("#catalog-search"),"PairSchema");
        await Click("#finder-toggle");await p.Wait(Q("#finder")+".hidden");
        await Elements("Officezone");await p.Enter();await CheckLocation(category);
        await p.Wait(Q("#finder")+".hidden&&"+Q(ret)+".hidden");
        var origin=(await p.Eval(camera)).S();
        // Project the actual first storage box in the centered, unmodified
        // fixture room using office-world.storage and Office.updateCamera.
        async Task PickStorage()
        {
            // Dismiss the search return strip and room radial, which can
            // cover the projected shelf. Esc must leave the camera intact.
            if((await p.Eval(Q("#desk-find-hit")+"!==null"))!.GetValue<bool>())await p.Escape();
            if((await p.Eval("!"+Q(".office-radial-menu")+".hidden"))!.GetValue<bool>())await p.Escape();
            await p.Wait(Q(".office-radial-menu")+".hidden&&"+camera+"==="+J(origin),6);
            var xy=await p.Eval(E("""
                (()=>{const e=document.querySelector('.office-scene>canvas'),r=e.getBoundingClientRect(),f=frameElement,o=f.getBoundingClientRect();
                const k=r.height*officeState.view.camera().scale/32,x=-3.2,z=-3.8,y=.4;
                const px=r.left+r.width/2+(x-z)*k/Math.sqrt(2),py=r.top+r.height/2+(x+z-2*y)*k/Math.sqrt(6);
                if(document.elementFromPoint(px,py)!==e)throw Error('Storage pointer covered');
                return [o.left+f.clientLeft+px,o.top+f.clientTop+py]})()
                """));
            await p.PointerClickAt(xy![0].D(),xy[1].D());
            await p.Capture(Path.Combine(tools.Evidence,"storage-pointer.png"));
            await p.Wait(Q(radial)+"?.textContent.includes('보관함')&&"+Q(radial)+".getAnimations().every(a=>a.playState==='finished')",8);
            await p.Capture(Path.Combine(tools.Evidence,"storage-pick.png"));
            That((await p.Eval(Q("#finder")+".hidden"))!.GetValue<bool>(),"Selecting storage opened Finder");
        }
        string Browse(string id)=>"[data-browse-id='"+id+"']";
        async Task AtFolder(string id)
        {
            await p.Wait(E("!$('finder').hidden&&!$('office-folder-return').hidden&&browserRoot==="+J(id)+"&&document.activeElement===$('browse-path')&&$('browse-path').textContent.includes('Integrated.App')"));
        }
        async Task BackToOffice()
        {
            await Click(ret);await CheckLocation(category);
            await p.Wait(E("$('finder').hidden&&$('office-folder-return').hidden&&$('catalog-search').value==='PairSchema'&&$('catalog-kind').value==='schema'&&document.activeElement===document.querySelector('.office-scene>canvas')"));
            That((await p.Eval(camera)).S()==origin,"Storage return changed camera");
        }
        await PickStorage();await Click(radial);await AtFolder(category);
        Console.WriteLine("Storage path "+(await p.Eval(Q(path)+".textContent")).S()+" from "+origin);
        await p.Wait(Q(Browse(one))+"!==null&&"+Q(Browse(left))+"!==null&&"+Q(Browse(right))+"===null&&"+Q(Browse("Integrated.Lib::External"))+"===null");
        await p.Capture(Path.Combine(tools.Evidence,"storage-finder.png"));
        await p.Fill(Q("#catalog-search"),"Twin");await p.Wait(Q(Browse(left))+"!==null&&"+Q(Browse(right))+"===null&&"+Q(Browse(one))+"===null");
        await p.Fill(Q("#catalog-search"),"");
        await Click("[data-browse-into='"+child+"']");await AtFolder(child);
        await p.Wait(Q(Browse(Id("Storageitem")))+"!==null&&"+Q(Browse(one))+"===null");
        await Click("#browse-up");await AtFolder(category);await BackToOffice();
        // Revoke immediately before the actual open action, then while
        // browsing. Inject only catalog deltas, not a forged room or camera.
        await PickStorage();
        await p.Eval(E("window.storageRow=catalogEntries.get("+J(category)+");addCatalogObject(storageRow.id,{...storageRow,ownership:'read-only'});document.querySelector("+J(radial)+").click()"));
        await p.Wait(E("$('finder').hidden&&$('office-status').textContent.includes('접근할 수 없습니다')"));
        await p.Eval(E("addCatalogObject(storageRow.id,storageRow)"));
        await Elements("Officezone");await p.Enter();await CheckLocation(category);
        await PickStorage();await Click(radial);await AtFolder(category);
        await p.Eval(E("addCatalogObject(storageRow.id,{...storageRow,ownership:'read-only'})"));
        await p.Wait(E("!$('browse-list').children.length&&$('browse-path').textContent.includes('접근할 수 없습니다')&&browserRoot===storageRow.id"));
        await p.Eval(E("removeCatalogObject(storageRow.id)"));
        await p.Wait(E("!$('browse-list').children.length&&$('browse-path').textContent.includes('접근할 수 없습니다')&&browserRoot===storageRow.id&&!$('office-folder-return').hidden"));
        await p.Capture(Path.Combine(tools.Evidence,"storage-unavailable.png"));
        await p.Eval(E("addCatalogObject(storageRow.id,storageRow);delete window.storageRow"));await p.Wait(Q(Browse(one))+"!==null");
        await BackToOffice();
        await Click("#finder-toggle");await p.Fill(Q("#catalog-kind"),"");await p.Fill(Q("#catalog-search"),"");
        pass("Home 3D storage click and explicit Finder visit, same-name pack exclusion, drill/up, stale and withdrawn folder protection, filters and camera return");
        await Click(toggle);await Click("#office-panels");
        That((await p.Eval(E(field+".dirty&&"+field+".input.value==='71'&&JSON.stringify([...documents.keys()])==="+J(kept))))!.GetValue<bool>()&&
            Frames(store).Count==0&&host.Results==0,"Viewing rooms changed documents, saved, ran, or dropped draft");
        pass("Home Workspace3D current room and camera, connected rooms, full map and minimap pointer, panel roundtrip with private draft and no journal writes");
    }


    async Task WorkspaceFurnitureHome(string source,string one)
    {
        var store=source+"-furniture-store";var config=source+"-furniture.json";var profile=source+"-furniture-browser";
        var (approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="studio",label="Studio",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval}}}));
        const string frame="document.querySelector('iframe[data-project=studio]')";
        string E(string expr)=>frame+".contentWindow.eval("+J(expr)+")";
        string Q(string css)=>E("document.querySelector("+J(css)+")");
        const string arrange="#office-arrange-bubble",create="[data-office-furniture-create]",custom="[data-office-build-category=custom]",
            card="[data-custom-furniture-card]",armed="[data-office-build-kind][aria-pressed=true]",save="[data-office-build-confirm]",
            cancel="[data-office-build-cancel]",apply="[data-builder-save]",name="[data-builder-name]",face="[data-builder-face='x+']",
            undo="[data-office-undo]",redo="[data-office-redo]",hint="[data-office-build-hint]",edit=card+" [data-office-furniture-edit]";
        const string props="officeLayout().geometry.props",designs="officeLayout().geometry.furnitureDesigns";
        string snapshot=E("JSON.stringify(["+props+","+designs+"])");
        async Task Open(Page p,HomeHost host)
        {
            await p.Viewport(1680,1080);
            await p.Fill("document.querySelector('#home-token')",host.Token);
            await p.Click("document.querySelector('#home-connect')");
            await p.PointerClick("document.querySelector('[data-open-project=studio]')");
            await p.Wait("editors.get('studio')?.ready");
            if((await p.Eval(Q("#office-host")+".hidden"))!.GetValue<bool>())await ClickOfficeControl(p,Q("#office-open"),"Open office");
            await p.Wait(Q("#office-host")+".dataset.officeStatus==='ready'",45);
        }
        int port;string confirmed,id;
        await using(var host=await StartHome(config))
        await using(var persistent=await Browser.Launch(tools,persistentProfile:profile))
        await using(var p=await persistent.NewPersistentPage(host.Url))
        {
            port=host.Port;
            Task Click(string css)=>ClickOfficeControl(p,Q(css),css);
            try{
                await Open(p,host);
                await Click("#office-panels");
                string field=Page.State(one,"Count");
                await p.Eval(E(Page.OpenAction(one)));await p.Wait(E(field+"?.input"));
                await p.Fill(E(field+".input"),"73");await p.Wait(E(field+".dirty"));
                await Click("#office-open");await p.Wait(Q("#office-host")+".dataset.officeStatus==='ready'");
                await Click("#office-map");await Click("[data-office-map-list='__lobby']");
                await Click("#office-zoom");await p.Fill(Q(".office-zoom-menu input[type=number]"),"90");await Click("#office-zoom");
                await Click(arrange);
                var center=await p.Eval("(e=>{const f=e.ownerDocument.defaultView.frameElement,o=f.getBoundingClientRect(),r=e.getBoundingClientRect();return {x:o.left+f.clientLeft+r.x+r.width/2,y:o.top+f.clientTop+r.y+r.height/2}})("+Q(".office-room-label[data-office-id='__lobby']")+")");
                double x=center!["x"].D(),y=center["y"].D();
                async Task<(double,double)> Drop()
                {
                    await p.Wait(Q(armed)+"!==null");
                    foreach(var (dx,dy) in new[]{(-70,35),(70,35),(-110,30),(110,30),(0,85),(-60,-40),(60,-40),(-120,0),(120,0)}){
                        await p.PointerClickAt(x+dx,y+dy);
                        if((await p.Eval(Q(armed)+"===null"))!.GetValue<bool>())return (x+dx,y+dy);
                    }
                    throw new InvalidOperationException("No valid catalog placement "+(await p.Eval(Q(hint)+".textContent")).S());
                }
                await Click("[data-office-build-category=plants]");await Click("[data-office-build-kind=plant]");
                var (px,py)=await Drop();await Click(save);
                await p.Wait(E(props+".length===1&&"+props+"[0].roomId==='__lobby'"));
                string plant=(await p.Eval(E("JSON.stringify("+props+"[0])"))).S();
                var baseline=(await p.Eval(snapshot)).S();
                Console.WriteLine("Home furniture: registered plant "+plant);
                await Click(arrange);await Click(create);await Click(face);await Click("[data-builder-cancel]");
                await p.Wait(Q(name)+"===null&&"+Q(card)+"===null&&"+Q(undo)+".disabled");
                async Task Make()
                {
                    await Click(create);await p.Fill(Q(name),"북쪽 <B>");
                    await Click(face);await p.Wait(Q("[data-builder-count]")+".textContent.includes('/ 2 ')");
                    await Click("[data-builder-undo]");await p.Wait(Q("[data-builder-count]")+".textContent.includes('/ 1 ')");
                    await Click("[data-builder-redo]");await p.Wait(Q("[data-builder-count]")+".textContent.includes('/ 2 ')");
                    await p.Capture(Path.Combine(tools.Evidence,"furniture-builder.png"));
                    await Click(apply);await p.Wait(Q(name)+"===null&&"+Q(custom)+".getAttribute('aria-pressed')==='true'&&"+Q(armed)+"?.textContent==='북쪽 <B>'");
                }
                await Make();await Click("#office-panels");await p.Wait(snapshot+"==="+J(baseline));
                await Click("#office-open");await Click(cancel);await p.Wait(Q(card)+"===null&&"+snapshot+"==="+J(baseline));
                await Click(arrange);await Make();
                id=(await p.Eval(Q(edit)+".dataset.officeFurnitureEdit")).S();
                await p.PointerClickAt(px,py);
                await p.Wait(Q(armed)+"!==null&&"+Q(hint)+".textContent.includes('겹칩니다')");
                await p.Capture(Path.Combine(tools.Evidence,"furniture-collision.png"));
                await Drop();
                await Click(undo);await p.Wait(Q(redo)+".disabled===false&&"+Q(card)+"!==null");
                await Click(undo);await p.Wait(Q(card)+"===null&&"+Q(undo)+".disabled");
                await Click(redo);await Click(redo);await p.Wait(Q(edit)+".dataset.officeFurnitureEdit==="+J(id));
                That((await p.Eval(snapshot)).S()==baseline,"Draft furniture entered private checkpoint");
                await Click(save);
                string exact="JSON.stringify("+props+"[0])==="+J(plant)+"&&"+props+".length===2&&"+props+"[1].roomId==='__lobby'&&"+props+"[1].kind==="+J("custom:"+id)+"&&"+designs+".length===1&&"+designs+"[0].id==="+J(id)+"&&"+designs+"[0].voxels.length===2";
                await p.Wait(E(exact));
                confirmed=(await p.Eval(snapshot)).S();
                Console.WriteLine("Home furniture: confirmed "+confirmed);
                await Click(arrange);await Click(custom);await Click(edit);await p.Wait(Q(name)+".value==='북쪽 <B>'");
                await p.Fill(Q(name),"같은 가구");await Click(face);await Click(apply);
                await p.Wait(Q(armed)+"?.textContent==='같은 가구'");
                await Click(undo);await p.Wait(Q(card+" strong")+".textContent==='북쪽 <B>'");
                await Click(save);await p.Wait(snapshot+"==="+J(confirmed));
                // The room map centers the orthographic camera on the room.
                // Exercise the actual scene raycast at a known room-local cell.
                async Task At(double localX,double localZ,double height=0)
                {
                    var point=await p.Eval(E("(([x,z,h])=>{const c=document.querySelector('.office-scene>canvas'),r=c.getBoundingClientRect(),f=window.frameElement,o=f.getBoundingClientRect(),s=officeState.view.camera().scale*r.height/32;const a=r.left+r.width/2+(x-z)*Math.SQRT1_2*s,b=r.top+r.height/2+(x+z-2*h)/Math.sqrt(6)*s;return [a+o.left+f.clientLeft,b+o.top+f.clientTop,document.elementFromPoint(a,b)===c]})("+J(new[]{localX,localZ,height})+")"));
                    That(point![2]!.GetValue<bool>(),"Furniture point is obscured: "+point);
                    await p.PointerClickAt(point[0].D(),point[1].D());
                }
                async Task Room(string key)
                {
                    await Click("#office-map");await Click("[data-office-map-list='"+key+"']");
                    await p.Wait(Q(".office-map-dialog")+".hidden");
                }
                const string place=card+" [data-office-build-kind]",caption=card+" strong",builderUndo="[data-builder-undo]",builderRedo="[data-builder-redo]";
                const string toolSelect="[data-builder-tool=select]",toolRotate="[data-builder-tool=rotate]",all="[data-builder-select-all]",turn="[data-builder-rotate=y]";
                async Task Extend(int count)
                {
                    await Click(".office-furniture-block-list button:first-child");
                    await Click(".office-furniture-block-list button:nth-child(2)");
                    await p.Wait(Q("[data-builder-count]")+".textContent.startsWith('1 ')");
                    for(int n=2;n<count;n++)await Click(face);
                    await p.Wait(Q("[data-builder-count]")+".textContent.includes('/ "+count+" ')");
                }
                string title="공유 원형";
                await Click(arrange);await Click(custom);await Click(place);
                await p.KeyPress("q","KeyQ",81);
                await p.Wait(Q(hint)+".textContent.includes('90°')");
                await At(-.5,4);
                await p.Wait(Q(armed)+"===null");
                await Room("__cafe");await Click(place);
                await p.KeyPress("q","KeyQ",81);await p.KeyPress("q","KeyQ",81);
                await p.Wait(Q(hint)+".textContent.includes('180°')");
                await At(-.5,1.5);
                await p.Wait(Q(armed)+"===null");await Click(save);
                await p.Wait(E(props+".length===4"));
                var instances=(await p.Eval(E("JSON.stringify("+props+")"))).S();
                Console.WriteLine("Three copies before edit "+instances);
                await p.Wait(E("((a)=>a.slice(1).every(v=>v.kind==="+J("custom:"+id)+")&&new Set(a.map(v=>v.id)).size===4&&a[1].rotation===0&&a[2].rotation===Math.PI/2&&a[2].x===-.5&&a[2].z===4&&a[2].roomId==='__lobby'&&a[3].roomId==='__cafe'&&a[3].rotation===Math.PI)("+props+")"));
                var prior=(await p.Eval(snapshot)).S();
                await Click(arrange);await Click(custom);await Click(edit);
                await Extend(14);await p.Fill(Q(name),"겹친 변경");await Click(apply);
                await p.Wait(Q("[data-builder-status]")+".textContent.includes('(-0.5, 4)')&&"+Q("[data-builder-status]")+".textContent.includes('겹칩니다')");
                Console.WriteLine("Single blocked instance "+(await p.Eval(Q("[data-builder-status]")+".textContent")).S());
                await p.Capture(Path.Combine(tools.Evidence,"shared-refusal.png"));
                await Click("[data-builder-cancel]");
                await p.Wait(Q(undo)+".disabled&&"+Q(caption)+".textContent==='북쪽 <B>'");
                await Click(save);
                That((await p.Eval(snapshot)).S()==prior,"Partial commit after one instance conflicted");
                await Click(arrange);await Click(custom);await Click(edit);
                await Extend(8);
                await Click(toolSelect);await Click(all);await Click(toolRotate);
                // 8x1x1 has a mixed parity center. Recomputing the pivot after
                // each turn would translate the line, even after a full turn.
                await Click(turn);await Click(turn);await Click(builderUndo);await Click(builderRedo);
                await Click(turn);await Click(turn);
                await Click("[data-builder-tool=move]");await Click("[data-builder-move='x+']");
                await Click(toolRotate);await Click(turn);
                await p.Fill(Q(name),title);await Click(apply);
                await p.Wait(Q(caption)+".textContent==="+J(title));
                await Click(undo);await p.Wait(Q(undo)+".disabled&&"+Q(caption)+".textContent==='북쪽 <B>'");
                await Click(edit);await p.Wait(Q("[data-builder-count]")+".textContent.includes('/ 2 ')");await Click("[data-builder-cancel]");
                await Click(redo);await p.Wait(Q(redo)+".disabled&&"+Q(caption)+".textContent==="+J(title));
                That((await p.Eval(snapshot)).S()==prior,"Undo/redo leaked unfinished design");
                await Click(save);
                string pivotCheck=E("((d)=>d.id==="+J(id)+"&&d.name==="+J(title)+"&&d.voxels.length===8&&d.voxels.every(([x,y,z],i)=>x===5&&y===0&&z===4-i))("+designs+"[0])");
                Console.WriteLine("Shared design after turns "+(await p.Eval(snapshot)).S());
                await p.Wait(pivotCheck+"&&"+E("JSON.stringify("+props+")==="+J(instances)));
                confirmed=(await p.Eval(snapshot)).S();
                await Click(arrange);
                await At(-.5,1.5,.035);
                const string radial="[data-office-radial=edit-furniture]";
                await p.Wait(Q(radial)+"?.getAnimations().every(a=>a.playState==='finished')");
                await p.Capture(Path.Combine(tools.Evidence,"shared-radial.png"));
                await p.Wait(Q("[data-office-radial-name]")+".textContent==="+J(title));
                await Click(radial);await p.Wait(Q(name)+"?.value==="+J(title));
                await Click("[data-builder-cancel]");
                await Room("__lobby");
                foreach(var item in Parse(instances).AsArray().Skip(1).Take(2)){
                    await At(item!["x"].D(),item["z"].D(),.035);
                    await p.Wait(Q(radial)+"!==null&&"+Q("[data-office-radial-name]")+".textContent==="+J(title));
                    await p.Escape();
                }
                await Click("[data-office-build-category=utility]");
                const string preset="[data-office-furniture-edit='builtin:lamp']",lamp="[data-office-build-kind=lamp] strong";
                await Click(preset);await p.Wait(Q(name)+"?.value==='조명'");
                await p.Fill(Q(name),"개인 조명");await Click(apply);
                await p.Wait(Q(lamp)+".textContent==='개인 조명'");await Click(undo);
                await p.Wait(Q(lamp)+".textContent==='조명'");await Click(redo);
                await p.Wait(Q(lamp)+".textContent==='개인 조명'");
                await Click(save);
                await p.Wait(E("officeLayout().geometry.furnitureOverrides.lamp.id==='builtin-lamp'&&Object.values(officeLayout().geometry.furnitureOverrides.lamp.origin).every(v=>v===0)"));
                That((await p.Eval(snapshot)).S()==confirmed,"Private preset changed user placements");
                pass("Home three shared furniture placements, rotated conflict isolation, voxel pivot and grouped Undo/Redo, radial reopening, private lamp override");
                await Click("#office-panels");
                That((await p.Eval(E(field+".dirty&&"+field+".input.value==='73'")))!.GetValue<bool>()&&Frames(store).Count==0&&host.Results==0,"Private furniture touched project state");
            }catch{
                await p.Capture(Path.Combine(tools.Evidence,"furniture-failure.png"));throw;
            }
        }
        await using(var host=await StartHome(config,port))
        await using(var persistent=await Browser.Launch(tools,persistentProfile:profile))
        await using(var p=await persistent.NewPersistentPage(host.Url))
        {
            await Open(p,host);await p.Wait(snapshot+"==="+J(confirmed));
            await ClickOfficeControl(p,Q(arrange),arrange);await ClickOfficeControl(p,Q(custom),custom);
            await p.Wait(Q(edit)+".dataset.officeFurnitureEdit==="+J(id)+"&&"+Q(card+" strong")+".textContent==='공유 원형'&&"+Q("[data-office-build-kind=lamp] strong")+".textContent==='개인 조명'&&"+Q(card+" strong b")+"===null");
            await p.Capture(Path.Combine(tools.Evidence,"furniture-restored.png"));
            await ClickOfficeControl(p,Q(edit),edit);await p.Wait(Q("[data-builder-count]")+".textContent.includes('/ 8 ')");
            await ClickOfficeControl(p,Q("[data-builder-cancel]"),"builder cancel");await ClickOfficeControl(p,Q(cancel),cancel);
            That((await p.Eval(snapshot)).S()==confirmed&&Frames(store).Count==0&&host.Results==0,"Private restart changed placement or project");
        }
        pass("Home 3D private voxel catalog, placement collision, original and draft protection, two Undo levels, explicit confirm and host + browser restart");
    }


    async Task WorkspaceCurvedHome(string source,string one)
    {
        var store=source+"-curved-store";var config=source+"-curved.json";var profile=source+"-curved-browser";
        var (approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="studio",label="Studio",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval}}}));
        const string frame="document.querySelector('iframe[data-project=studio]')";
        string E(string expr)=>frame+".contentWindow.eval("+J(expr)+")";
        string Q(string css)=>E("document.querySelector("+J(css)+")");
        const string arrange="#office-arrange-bubble",wall="[data-office-build-category=wall]",
            save="[data-office-build-confirm]",cancel="[data-office-build-cancel]",apply="[data-builder-save]",name="[data-builder-name]",
            undo="[data-office-undo]",redo="[data-office-redo]",status="[data-builder-status]";
        const string props="officeLayout().geometry.props";
        string snapshot=E("JSON.stringify(["+props+",officeLayout().geometry.furnitureOverrides])");
        async Task Open(Page p,HomeHost host)
        {
            await p.Viewport(1680,1080);
            await p.Fill("document.querySelector('#home-token')",host.Token);
            await p.Click("document.querySelector('#home-connect')");
            await p.PointerClick("document.querySelector('[data-open-project=studio]')");
            await p.Wait("editors.get('studio')?.ready");
            if((await p.Eval(Q("#office-host")+".hidden"))!.GetValue<bool>())await ClickOfficeControl(p,Q("#office-open"),"Open office");
            await p.Wait(Q("#office-host")+".dataset.officeStatus==='ready'",45);
        }
        int port;string confirmed;
        await using(var host=await StartHome(config))
        await using(var persistent=await Browser.Launch(tools,persistentProfile:profile))
        await using(var p=await persistent.NewPersistentPage(host.Url))
        {
            port=host.Port;
            Task Click(string css)=>ClickOfficeControl(p,Q(css),css);
            try{
                await Open(p,host);
                await Click("#office-panels");
                string field=Page.State(one,"Count");
                await p.Eval(E(Page.OpenAction(one)));await p.Wait(E(field+"?.input"));
                await p.Fill(E(field+".input"),"73");await p.Wait(E(field+".dirty"));
                await Click("#office-open");await p.Wait(Q("#office-host")+".dataset.officeStatus==='ready'");
                await Click("#office-map");await Click("[data-office-map-list='__lobby']");
                await Click("#office-zoom");await p.Fill(Q(".office-zoom-menu input[type=number]"),"90");await Click("#office-zoom");
                await Click(arrange);

                // The room map centers the orthographic camera on the room.
                // Exercise the actual scene raycast at a known room-local cell.
                async Task At(double localX,double localZ,double height=0)
                {
                    var point=await p.Eval(E("(([x,z,h])=>{const c=document.querySelector('.office-scene>canvas'),r=c.getBoundingClientRect(),f=window.frameElement,o=f.getBoundingClientRect(),s=officeState.view.camera().scale*r.height/32;const a=r.left+r.width/2+(x-z)*Math.SQRT1_2*s,b=r.top+r.height/2+(x+z-2*h)/Math.sqrt(6)*s;return [a+o.left+f.clientLeft,b+o.top+f.clientTop,document.elementFromPoint(a,b)===c]})("+J(new[]{localX,localZ,height})+")"));
                    That(point![2]!.GetValue<bool>(),"Furniture point is obscured: "+point);
                    await p.PointerClickAt(point[0].D(),point[1].D());
                }

                const string clock="[data-office-furniture-edit='builtin:wallClock']",water="[data-office-furniture-edit='builtin:fountain']",
                    lounge="[data-office-build-category=lounge]",armed="[data-office-build-kind][aria-pressed=true]",count="[data-builder-count]",
                    overrides="officeLayout().geometry.furnitureOverrides",hint="[data-office-build-hint]";
                async Task Extend(string tab,string button,string title,int cells)
                {
                    await Click(tab);await Click(button);
                    string Has(int size)=>Q(count)+"?.textContent.includes("+J("/ "+size+" ")+")";
                    await p.Wait(Has(cells));
                    await Click("[data-builder-face='x-']");await p.Wait(Has(cells+1));
                    await Click("[data-builder-undo]");await p.Wait(Has(cells));
                    await Click("[data-builder-redo]");await p.Wait(Has(cells+1));
                    await p.Fill(Q(name),title);await Click(apply);
                    await p.Wait(Q(armed)+"?.textContent==="+J(title)+"||"+Q(status)+"?.textContent.length>0");
                    That((await p.Eval(Q(armed)+"?.textContent??''")).S()==title,"Could not apply "+title+" "+(await p.Eval(Q(status)+"?.textContent??''")).S());
                }
                await Click(wall);await Click(clock);
                await p.Wait(Q(count)+"?.textContent.includes('/ 388 ')");
                await Click("[data-builder-face='x-']");await Click("[data-builder-cancel]");
                await p.Wait(Q(undo)+".disabled");
                await Extend(wall,clock,"Clock A",388);
                await p.Escape();await Click(cancel);
                await p.Wait(E("!"+overrides+"?.wallClock"));
                await Click(arrange);await Extend(wall,clock,"Clock B",388);
                await At(-12,4,.75);await p.Wait(Q(armed)+"===null");
                await p.Escape();
                await Click("[data-office-build-kind=wallClock]");await At(-12,4,.75);
                await p.Wait(Q(armed)+"!==null&&"+Q(hint)+".textContent.includes('겹칩니다')");
                Console.WriteLine("Clock rejected overlap: "+(await p.Eval(Q(hint)+".textContent")).S());
                await p.Escape();await Click(save);
                await p.Wait(E(props+".length===1&&"+props+"[0].wallFace==='x-'&&"+props+"[0].roomId==='__lobby'&&"+overrides+".wallClock.voxels.length===389"));
                var first=(await p.Eval(snapshot)).S();
                var mounted=(await p.Eval(E("JSON.stringify("+props+"[0])"))).S();
                await Click(arrange);await Extend(lounge,water,"Fountain B",25796);
                await At(0,-1.5);
                await p.Wait(Q(armed)+"!==null&&"+Q(hint)+".textContent.includes('겹칩니다')");
                Console.WriteLine("Fountain rejected overlap: "+(await p.Eval(Q(hint)+".textContent")).S());
                await p.Capture(Path.Combine(tools.Evidence,"curved-refusal.png"));
                await At(-.5,4);await p.Wait(Q(armed)+"===null");await p.Escape();
                await Click(undo);await Click(undo);
                const string label="[data-office-build-kind=fountain] strong";
                await p.Wait(Q(undo)+".disabled&&"+Q(label)+".textContent==='분수대'");
                await Click(redo);await Click(redo);
                await p.Wait(Q(redo)+".disabled&&"+Q(label)+".textContent==='Fountain B'");
                That((await p.Eval(snapshot)).S()==first,"Pending fountain changed checkpoint");
                await Click(save);
                await p.Wait(E("JSON.stringify("+props+"[0])==="+J(mounted)+"&&"+props+".length===2&&"+props+"[1].kind==='fountain'&&"+props+"[1].roomId==='__lobby'&&"+props+"[1].id!=="+props+"[0].id&&"+overrides+".fountain.id==='builtin-fountain'&&"+overrides+".fountain.voxelRuns.reduce((n,r)=>n+Math.abs(r[5]),0)===25797"));
                confirmed=(await p.Eval(snapshot)).S();
                Console.WriteLine("Clock and fountain confirmed "+(await p.Eval(E("JSON.stringify("+props+")"))).S()+" checkpoint chars "+confirmed.Length);
                await Click("#office-panels");
                That((await p.Eval(E(field+".dirty&&"+field+".input.value==='73'")))!.GetValue<bool>()&&Frames(store).Count==0&&host.Results==0,"Preset edit touched project state");
            }catch{
                await p.Capture(Path.Combine(tools.Evidence,"curved-failure.png"));throw;
            }
        }
        await using(var host=await StartHome(config,port))
        await using(var persistent=await Browser.Launch(tools,persistentProfile:profile))
        await using(var p=await persistent.NewPersistentPage(host.Url))
        {
            Task Click(string css)=>ClickOfficeControl(p,Q(css),css);
            await Open(p,host);await p.Wait(snapshot+"==="+J(confirmed));
            await Click(arrange);
            foreach(var (tab,kind,title,cells) in new[]{("wall","wallClock","Clock B",389),("lounge","fountain","Fountain B",25797)}){
                await Click("[data-office-build-category="+tab+"]");
                await Click("[data-office-furniture-edit='builtin:"+kind+"']");
                await p.Wait(Q(name)+"?.value==="+J(title)+"&&"+Q("[data-builder-count]")+".textContent.includes("+J("/ "+cells+" ")+")");
                await p.Capture(Path.Combine(tools.Evidence,kind+"-restored.png"));
                await Click("[data-builder-cancel]");
            }
            await Click(cancel);
            That((await p.Eval(snapshot)).S()==confirmed&&Frames(store).Count==0&&host.Results==0,"Restart changed placements");
        }
        pass("Home clock and fountain: v923 bounds, voxel edit, pending preview, wall and lobby overlap, undo/redo, cancellation, save and cold restore");
    }


    async Task WorkspaceGreenHome(string source,string one)
    {
        var store=source+"-green-store";var config=source+"-green.json";var profile=source+"-green-browser";
        var (approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="studio",label="Studio",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval}}}));
        const string frame="document.querySelector('iframe[data-project=studio]')";
        string E(string expr)=>frame+".contentWindow.eval("+J(expr)+")";
        string Q(string css)=>E("document.querySelector("+J(css)+")");
        const string arrange="#office-arrange-bubble",
            save="[data-office-build-confirm]",cancel="[data-office-build-cancel]",apply="[data-builder-save]",name="[data-builder-name]",
            undo="[data-office-undo]",redo="[data-office-redo]",status="[data-builder-status]";
        const string props="officeLayout().geometry.props";
        string snapshot=E("JSON.stringify(["+props+",officeLayout().geometry.furnitureOverrides??{}])");
        async Task Open(Page p,HomeHost host)
        {
            await p.Viewport(1680,1080);
            await p.Fill("document.querySelector('#home-token')",host.Token);
            await p.Click("document.querySelector('#home-connect')");
            await p.PointerClick("document.querySelector('[data-open-project=studio]')");
            await p.Wait("editors.get('studio')?.ready");
            if((await p.Eval(Q("#office-host")+".hidden"))!.GetValue<bool>())await ClickOfficeControl(p,Q("#office-open"),"Open office");
            await p.Wait(Q("#office-host")+".dataset.officeStatus==='ready'",45);
        }
        int port;string confirmed;
        await using(var host=await StartHome(config))
        await using(var persistent=await Browser.Launch(tools,persistentProfile:profile))
        await using(var p=await persistent.NewPersistentPage(host.Url))
        {
            port=host.Port;
            Task Click(string css)=>ClickOfficeControl(p,Q(css),css);
            try{
                await Open(p,host);
                await Click("#office-panels");
                string field=Page.State(one,"Count");
                await p.Eval(E(Page.OpenAction(one)));await p.Wait(E(field+"?.input"));
                await p.Fill(E(field+".input"),"73");await p.Wait(E(field+".dirty"));
                await Click("#office-open");await p.Wait(Q("#office-host")+".dataset.officeStatus==='ready'");
                await Click("#office-map");await Click("[data-office-map-list='__lobby']");
                await Click("#office-zoom");await p.Fill(Q(".office-zoom-menu input[type=number]"),"90");await Click("#office-zoom");
                await Click(arrange);

                // The room map centers the orthographic camera on the room.
                // Exercise the actual scene raycast at a known room-local cell.
                async Task At(double localX,double localZ,double height=0)
                {
                    var point=await p.Eval(E("(([x,z,h])=>{const c=document.querySelector('.office-scene>canvas'),r=c.getBoundingClientRect(),f=window.frameElement,o=f.getBoundingClientRect(),s=officeState.view.camera().scale*r.height/32;const a=r.left+r.width/2+(x-z)*Math.SQRT1_2*s,b=r.top+r.height/2+(x+z-2*h)/Math.sqrt(6)*s;return [a+o.left+f.clientLeft,b+o.top+f.clientTop,document.elementFromPoint(a,b)===c]})("+J(new[]{localX,localZ,height})+")"));
                    That(point![2]!.GetValue<bool>(),"Furniture point is obscured: "+point);
                    await p.PointerClickAt(point[0].D(),point[1].D());
                }

                const string plant="[data-office-furniture-edit='builtin:plant']",planter="[data-office-furniture-edit='builtin:planter']",
                    table="[data-office-furniture-edit='builtin:cafeTable']",plants="[data-office-build-category=plants]",
                    lounge="[data-office-build-category=lounge]",armed="[data-office-build-kind][aria-pressed=true]",count="[data-builder-count]",
                    overrides="officeLayout().geometry.furnitureOverrides",hint="[data-office-build-hint]";
                async Task Extend(string tab,string button,string title,int cells)
                {
                    await Click(tab);await Click(button);
                    string Has(int size)=>Q(count)+"?.textContent.includes("+J("/ "+size+" ")+")";
                    await p.Wait(Has(cells));
                    await Click("[data-builder-face='x-']");await p.Wait(Has(cells+1));
                    await Click("[data-builder-undo]");await p.Wait(Has(cells));
                    await Click("[data-builder-redo]");await p.Wait(Has(cells+1));
                    await p.Fill(Q(name),title);await Click(apply);
                    await p.Wait(Q(armed)+"?.textContent==="+J(title)+"||"+Q(status)+"?.textContent.length>0");
                    That((await p.Eval(Q(armed)+"?.textContent??''")).S()==title,"Could not apply "+title+" "+(await p.Eval(Q(status)+"?.textContent??''")).S());
                }
                await Click(plants);await Click("[data-office-build-kind=plant]");
                await p.KeyPress("q","KeyQ",81);await At(-.5,4);await p.Wait(Q(armed)+"===null");
                await p.Escape();await Click(save);
                await p.Wait(E(props+".length===1&&"+props+"[0].roomId==='__lobby'&&"+props+"[0].kind==='plant'&&Math.abs(Math.sin("+props+"[0].rotation))>.99"));
                var first=(await p.Eval(snapshot)).S();
                var raw=E("JSON.stringify(["+props+",officeLayout().geometry.furnitureOverrides])");
                Console.WriteLine("Before cancel "+(await p.Eval(raw)).S());
                var mounted=(await p.Eval(E("JSON.stringify("+props+")"))).S();
                await Click(arrange);await Click(plants);await Click(planter);
                await p.Wait(Q(count)+"?.textContent.includes('/ 12444 ')");
                await Click("[data-builder-face='x-']");await Click("[data-builder-cancel]");
                await p.Wait(Q(undo)+".disabled");
                await Extend(plants,plant,"Pot A",964);await p.Escape();await Click(cancel);
                Console.WriteLine("After cancel "+(await p.Eval(raw)).S());
                That((await p.Eval(snapshot)).S()==first,"Cancelled private draft escaped");
                await Click(arrange);await Extend(plants,plant,"Pot B",964);await p.Escape();
                await Extend(plants,planter,"Garden B",12444);await p.Escape();
                await Extend(lounge,table,"Table B",1396);
                await At(0,-1.5);
                await p.Wait(Q(armed)+"!==null&&"+Q(hint)+".textContent.includes('겹칩니다')");
                Console.WriteLine("Table rejected placement: "+(await p.Eval(Q(hint)+".textContent")).S());
                await p.Escape();
                const string label="[data-office-build-kind=cafeTable] strong";
                await Click(undo);await p.Wait(Q(label)+".textContent==='카페 테이블'");
                await Click(redo);await p.Wait(Q(redo)+".disabled&&"+Q(label)+".textContent==='Table B'");
                That((await p.Eval(snapshot)).S()==first,"Private preview changed checkpoint");
                await Click(save);
                await p.Wait(E("JSON.stringify("+props+")==="+J(mounted)+"&&"+overrides+".plant.voxels.length===965&&"+overrides+".planter.voxelRuns.reduce((n,r)=>n+Math.abs(r[5]),0)===12445&&"+overrides+".cafeTable.voxels.length===1397"));
                confirmed=(await p.Eval(snapshot)).S();
                Console.WriteLine("Green presets saved "+mounted+" checkpoint chars "+confirmed.Length);
                await Click(arrange);
                await At(-10,3.35,1.2);
                const string radial="[data-office-radial=edit-furniture]";
                await p.Wait(Q(radial)+"?.getAnimations().every(a=>a.playState==='finished')");
                await p.Capture(Path.Combine(tools.Evidence,"garden-radial.png"));
                await Click(radial);await p.Wait(Q(name)+"?.value==='Garden B'");
                await Click("[data-builder-cancel]");
                await Click(lounge);await Click(table);
                for(int i=0;i<3;i++)await Click("[data-builder-face='z-']");
                await p.Fill(Q(name),"Rejected");await Click(apply);
                await p.Wait(Q(status)+"?.textContent.includes('겹칩니다')");
                Console.WriteLine("Table rejected prototype: "+(await p.Eval(Q(status)+".textContent")).S());
                await p.Capture(Path.Combine(tools.Evidence,"green-refusal.png"));
                await Click("[data-builder-cancel]");
                await p.Wait(Q(undo)+".disabled&&"+Q(label)+".textContent==='Table B'");
                await Click(save);
                That((await p.Eval(snapshot)).S()==confirmed,"Rejected prototype changed placement or design");
                await Click("#office-panels");
                That((await p.Eval(E(field+".dirty&&"+field+".input.value==='73'")))!.GetValue<bool>()&&Frames(store).Count==0&&host.Results==0,"Preset edit touched project state");
            }catch{
                await p.Capture(Path.Combine(tools.Evidence,"green-failure.png"));throw;
            }
        }
        await using(var host=await StartHome(config,port))
        await using(var persistent=await Browser.Launch(tools,persistentProfile:profile))
        await using(var p=await persistent.NewPersistentPage(host.Url))
        {
            Task Click(string css)=>ClickOfficeControl(p,Q(css),css);
            await Open(p,host);await p.Wait(snapshot+"==="+J(confirmed));
            await Click(arrange);
            foreach(var (tab,kind,title,cells) in new[]{("plants","plant","Pot B",965),("plants","planter","Garden B",12445),("lounge","cafeTable","Table B",1397)}){
                await Click("[data-office-build-category="+tab+"]");
                await Click("[data-office-furniture-edit='builtin:"+kind+"']");
                await p.Wait(Q(name)+"?.value==="+J(title)+"&&"+Q("[data-builder-count]")+".textContent.includes("+J("/ "+cells+" ")+")");
                await p.Capture(Path.Combine(tools.Evidence,kind+"-restored.png"));
                await Click("[data-builder-cancel]");
            }
            await Click(cancel);
            That((await p.Eval(snapshot)).S()==confirmed&&Frames(store).Count==0&&host.Results==0,"Restart changed placements");
        }
        pass("Home plant, long planter and cafe table: private voxel edits, cancelled previews, retained rotated placement, placement and prototype collision, undo/redo and cold restore");
    }


    async Task WorkspaceSeatHome(string source,string one)
    {
        var store=source+"-seats-store";var config=source+"-seats.json";var profile=source+"-seats-browser";
        var (approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="studio",label="Studio",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval}}}));
        const string frame="document.querySelector('iframe[data-project=studio]')";
        string E(string expr)=>frame+".contentWindow.eval("+J(expr)+")";
        string Q(string css)=>E("document.querySelector("+J(css)+")");
        const string arrange="#office-arrange-bubble",
            save="[data-office-build-confirm]",cancel="[data-office-build-cancel]",apply="[data-builder-save]",name="[data-builder-name]",
            undo="[data-office-undo]",redo="[data-office-redo]",status="[data-builder-status]";
        const string props="officeLayout().geometry.props";
        string snapshot=E("JSON.stringify(["+props+",officeLayout().geometry.furnitureOverrides??{}])");
        async Task Open(Page p,HomeHost host)
        {
            await p.Viewport(1680,1080);
            await p.Fill("document.querySelector('#home-token')",host.Token);
            await p.Click("document.querySelector('#home-connect')");
            await p.PointerClick("document.querySelector('[data-open-project=studio]')");
            await p.Wait("editors.get('studio')?.ready");
            if((await p.Eval(Q("#office-host")+".hidden"))!.GetValue<bool>())await ClickOfficeControl(p,Q("#office-open"),"Open office");
            await p.Wait(Q("#office-host")+".dataset.officeStatus==='ready'",45);
        }
        // The room map centers the orthographic camera on the room.
        // Exercise the actual scene raycast at a known room-local cell.
        async Task PickAt(Page p,double localX,double localZ,double height=0)
        {
            var point=await p.Eval(E("(([x,z,h])=>{const c=document.querySelector('.office-scene>canvas'),r=c.getBoundingClientRect(),f=window.frameElement,o=f.getBoundingClientRect(),s=officeState.view.camera().scale*r.height/32;const a=r.left+r.width/2+(x-z)*Math.SQRT1_2*s,b=r.top+r.height/2+(x+z-2*h)/Math.sqrt(6)*s;return [a+o.left+f.clientLeft,b+o.top+f.clientTop,document.elementFromPoint(a,b)===c]})("+J(new[]{localX,localZ,height})+")"));
            That(point![2]!.GetValue<bool>(),"Furniture point is obscured: "+point);
            await p.PointerClickAt(point[0].D(),point[1].D());
        }

        const string use="[data-office-radial=use-furniture]",panel=".office-furniture-use";
        async Task Radial(Page page,string css){
            await page.Wait(Q(css)+"?.getAnimations().every(a=>a.playState==='finished')");
            await ClickOfficeControl(page,Q(css),css);
        }
        async Task Inspect(Page page,string id,string kind,string direction,string[] coordinates,bool editing=false)
        {
            var stored=E("JSON.stringify(officeLayout().geometry)");
            var before=(await page.Eval(stored)).S();
            await Radial(page,use);
            await page.Wait("!"+Q(panel)+".hidden");
            var rows=await page.Eval("Array.from("+Q(panel)+".querySelectorAll('[data-seat-id]'),r=>[r.dataset.seatId,r.dataset.anchorId,r.innerText])");
            Console.WriteLine("Home seat information "+rows!.ToJsonString());
            That(rows.AsArray().Count==coordinates.Length,"Wrong seat count");
            for(int n=0;n<coordinates.Length;n++){
                var row=rows[n]!;
                string key=kind=="chair"?id:id+(n==0?":-0.58":":0.58");
                That(row[0]!.S()==key&&row[1]!.S()==kind+"-seat-"+n&&row[2]!.S().Contains("연결 확인 · 방향 "+direction+"°")&&
                    row[2]!.S().Contains(coordinates[n]),"Seat ID or pose mismatch: "+row);
            }
            That((await page.Eval(Q(panel)+".innerText")).S().Contains("배치 미리보기")==editing,"Wrong layout scope");
            That((await page.Eval(Q(panel)+".querySelectorAll('button,select,input').length")).I()==1,"Unexpected seat control");
            That((await page.Eval(stored)).S()==before,"Seat inspection persisted an edit");
        }
        const string builtin="built:__lobby:bench:-5:-1.5";
        string[] originalBench=["X -5 · Y 0.565 · Z -0.92","X -5 · Y 0.565 · Z -2.08"];
        int port;string confirmed,seats;
        const string selector="[data-builder-seat]",issues="[data-seat-issues]";
        async Task Preview(Page page,string key,string x)
        {
            var label=Q(".office-fixed-seat output")+".textContent";
            await page.Wait(Q(selector)+"?.value==="+J(key)+"&&"+label+".includes("+J("X "+x+" · Y 0.565 · Z 0")+")&&"+label+".includes('0°')");
            That(await page.OfficeSeatGeometry(frame,key)==seats,"Preview changed seats for "+key);
            Console.WriteLine("Verified seat overlay "+key+" X "+x+" Y 0.565 Z 0, local +Z");
        }
        await using(var host=await StartHome(config))
        await using(var persistent=await Browser.Launch(tools,persistentProfile:profile))
        await using(var p=await persistent.NewPersistentPage(host.Url))
        {
            port=host.Port;
            Task Click(string css)=>ClickOfficeControl(p,Q(css),css);
            try{
                await Open(p,host);
                await Click("#office-panels");
                string field=Page.State(one,"Count");
                await p.Eval(E(Page.OpenAction(one)));await p.Wait(E(field+"?.input"));
                await p.Fill(E(field+".input"),"73");await p.Wait(E(field+".dirty"));
                await Click("#office-open");await p.Wait(Q("#office-host")+".dataset.officeStatus==='ready'");
                await Click("#office-map");await Click("[data-office-map-list='__lobby']");
                await Click("#office-zoom");await p.Fill(Q(".office-zoom-menu input[type=number]"),"90");await Click("#office-zoom");
                await Click(arrange);

                Task At(double x,double z,double y=0)=>PickAt(p,x,z,y);

                const string bench="[data-office-furniture-edit='builtin:bench']",chair="[data-office-furniture-edit='builtin:chair']",
                    lounge="[data-office-build-category=lounge]",armed="[data-office-build-kind][aria-pressed=true]",count="[data-builder-count]",
                    overrides="officeLayout().geometry.furnitureOverrides",back="[data-builder-cancel]";
                async Task Extend(string tab,string button,string title,int cells)
                {
                    await Click(tab);await Click(button);
                    string Has(int size)=>Q(count)+"?.textContent.includes("+J("/ "+size+" ")+")";
                    await p.Wait(Has(cells));
                    await Click("[data-builder-face='x-']");await p.Wait(Has(cells+1));
                    await Click("[data-builder-undo]");await p.Wait(Has(cells));
                    await Click("[data-builder-redo]");await p.Wait(Has(cells+1));
                    await p.Fill(Q(name),title);await Click(apply);
                    await p.Wait(Q(armed)+"?.textContent==="+J(title)+"||"+Q(status)+"?.textContent.length>0");
                    That((await p.Eval(Q(armed)+"?.textContent??''")).S()==title,"Could not apply "+title+" "+(await p.Eval(Q(status)+"?.textContent??''")).S());
                }
                await Click(lounge);await Click("[data-office-build-kind=bench]");
                await p.KeyPress("q","KeyQ",81);await At(-.5,4);await p.Wait(Q(armed)+"===null");
                const string resize="[data-office-radial=rearrange]";
                await p.Wait(Q(resize)+"?.getAnimations().every(a=>a.playState==='finished')");
                await Click(resize);await p.Wait("!"+Q(".office-action-handle")+".hidden");
                await p.Eval(Q("[data-office-size='1']")+".focus()");await p.KeyPress(" ","Space",32);
                await Click("[data-office-handle-confirm]");await p.Escape();
                await Click("[data-office-build-kind=chair]");
                await p.KeyPress("q","KeyQ",81);await p.KeyPress("q","KeyQ",81);
                await At(-4.5,4);await p.Wait(Q(armed)+"===null");await p.Escape();await Click(save);
                await p.Wait(E(props+".length===2&&"+props+"[0].roomId==='__lobby'&&"+props+"[0].kind==='bench'&&"+props+"[0].scale===1.25&&Math.abs(Math.sin("+props+"[0].rotation))>.99&&"+props+"[1].kind==='chair'"));
                var first=(await p.Eval(snapshot)).S();
                var mounted=(await p.Eval(E("JSON.stringify("+props+")"))).S();
                seats=await p.OfficeSeatGeometry(frame);
                Console.WriteLine("Seat baseline "+mounted+" "+seats);
                async Task SameSeats(string step){
                    That(await p.OfficeSeatGeometry(frame)==seats,"Seat reference changed during "+step);
                }
                var propsNow=JsonNode.Parse(mounted)!;
                string benchId=propsNow[0]!["id"]!.S(),chairId=propsNow[1]!["id"]!.S();
                string[] scaled=["X -0.5 · Y 0.70625 · Z 4.725","X -0.5 · Y 0.70625 · Z 3.275"];
                await At(-.5,4,.7);
                await Inspect(p,benchId,"bench","90",scaled);
                await p.Capture(Path.Combine(tools.Evidence,"seat-info.png"));
                await p.Escape();await p.Wait(Q(panel)+".hidden&&"+Q(panel)+".childElementCount===0&&"+Q(use)+"!==null");
                await p.Escape();await At(-5,-1.5,.5);
                await Inspect(p,builtin,"bench","90",originalBench);
                await Click("[data-furniture-use-close]");await p.Wait(Q(panel)+".hidden&&"+Q(use)+".matches(':focus')");
                await p.Escape();await SameSeats("read-only lookup");
                await Click(arrange);await p.Wait(Q(undo)+".disabled");
                await At(-4.5,4,.565);
                await Inspect(p,chairId,"chair","180",["X -4.5 · Y 0.565 · Z 4"],true);
                await p.Escape();await p.Wait(Q(undo)+".disabled");
                await Radial(p,resize);
                await p.Wait("!"+Q(".office-action-handle")+".hidden");
                await p.Eval(Q("[data-office-turn='1']")+".focus()");await p.KeyPress(" ","Space",32);
                await Click("[data-office-handle-confirm]");
                await Inspect(p,chairId,"chair","270",["X -4.5 · Y 0.565 · Z 4"],true);
                await p.Escape();await Radial(p,"[data-office-radial=delete]");
                await p.Wait(Q(panel)+".hidden&&"+Q(panel)+".childElementCount===0&&"+Q(use)+"===null");
                await Click(undo);await At(-4.5,4,.565);
                await Inspect(p,chairId,"chair","270",["X -4.5 · Y 0.565 · Z 4"],true);
                await p.Escape();await Click(undo);await p.Wait(Q(undo)+".disabled");
                await SameSeats("undo chair deletion and rotation");

                await Click(".office-room-label[data-office-id='__lobby']");
                await Radial(p,resize);await p.Wait("!"+Q(".office-action-handle")+".hidden");
                await p.Eval(Q("[data-office-axis='x+']")+".focus()");await p.KeyPress(" ","Space",32);
                await Click("[data-office-handle-confirm]");await p.Wait(Q(resize)+"!==null");
                await p.Escape();await At(-4,-1.5,.5);
                await Inspect(p,builtin,"bench","90",["X -4 · Y 0.565 · Z -0.92","X -4 · Y 0.565 · Z -2.08"],true);
                await p.Capture(Path.Combine(tools.Evidence,"seat-room.png"));
                await Click(undo);await p.Wait(Q(panel)+".hidden&&"+Q(panel)+".childElementCount===0&&"+Q(undo)+".disabled");
                await SameSeats("moving room and restoring");
                await Click(cancel);
                That((await p.Eval(snapshot)).S()==first,"Temporary seat changes persisted");
                await Click(arrange);await Click(lounge);await Click(bench);
                await Preview(p,"bench-seat-0","-0.58");
                await p.Capture(Path.Combine(tools.Evidence,"seat-left.png"));
                await p.Eval(Q(selector)+".focus()");await p.KeyPress("ArrowDown","ArrowDown",40);
                await Preview(p,"bench-seat-1","0.58");
                await p.Capture(Path.Combine(tools.Evidence,"seat-right.png"));
                await p.Wait(Q("[data-builder-undo]")+".disabled&&"+Q(undo)+".disabled&&"+Q(issues)+".textContent===''");
                That((await p.Eval(snapshot)).S()==first,"Seat selection changed checkpoint");
                await Click("[data-builder-tool=select]");await Click("[data-builder-select-all]");
                await Click("[data-builder-tool=move]");await Click("[data-builder-move='y+']");
                await p.Wait(Q(issues)+".textContent.includes('막힙니다')");
                await Click("[data-builder-undo]");await p.Wait(Q(issues)+".textContent===''");
                await Click("[data-builder-move='y-']");
                await p.Wait(Q(issues)+".textContent.split('앉을 면').length===3");
                await Preview(p,"bench-seat-1","0.58");
                await Click("[data-builder-undo]");await p.Wait(Q(issues)+".textContent===''");
                await Click("[data-builder-redo]");await p.Wait(Q(issues)+".textContent.split('앉을 면').length===3");
                await Click(apply);await p.Wait(Q(status)+"?.textContent.includes('좌석')");
                Console.WriteLine("Missing seat refused "+(await p.Eval(Q(status)+".textContent")).S());
                await p.Capture(Path.Combine(tools.Evidence,"seat-refusal.png"));
                await Click(back);await p.Wait(Q(undo)+".disabled");
                await SameSeats("invalid surface");
                await Extend(lounge,bench,"Bench A",1596);await p.Escape();
                await SameSeats("pending bench");await Click(cancel);await SameSeats("cancel");
                That((await p.Eval(snapshot)).S()==first,"Cancelled seating changed checkpoint");
                await Click(arrange);await Extend(lounge,bench,"Bench B",1596);await p.Escape();
                await Extend(lounge,chair,"Chair B",614);await p.Escape();
                await SameSeats("both overrides");
                await Click(undo);await Click(undo);await p.Wait(Q(undo)+".disabled");
                await SameSeats("undo");
                await Click(redo);await Click(redo);await p.Wait(Q(redo)+".disabled");
                await SameSeats("redo");
                That((await p.Eval(snapshot)).S()==first,"Pending seats changed checkpoint");
                await Click(save);
                await p.Wait(E("JSON.stringify("+props+")==="+J(mounted)+"&&"+overrides+".bench.voxels.length===1597&&"+overrides+".chair.voxels.length===615"));
                confirmed=(await p.Eval(snapshot)).S();await SameSeats("save");
                await Click(arrange);await At(-5,-1.5,.5);
                const string radial="[data-office-radial=edit-furniture]";
                await p.Wait(Q(radial)+"?.getAnimations().every(a=>a.playState==='finished')");
                await Click(radial);await p.Wait(Q(name)+"?.value==='Bench B'");
                await Preview(p,"bench-seat-0","-0.58");await Click(back);
                await Click(lounge);await Click(chair);
                await Preview(p,"chair-seat-0","0");
                await p.Capture(Path.Combine(tools.Evidence,"seat-chair.png"));
                for(int n=0;n<3;n++)await Click("[data-builder-face='z-']");
                await Click(apply);await p.Wait(Q(status)+"?.textContent.includes('겹칩니다')");
                Console.WriteLine("Seat footprint refused "+(await p.Eval(Q(status)+".textContent")).S());
                await p.Capture(Path.Combine(tools.Evidence,"seat-conflict.png"));await Click(back);
                await p.Wait(Q(undo)+".disabled");await Click(save);
                await SameSeats("blocked resize");
                That((await p.Eval(snapshot)).S()==confirmed,"Rejected seating changed checkpoint");
                await Click("#office-panels");
                That((await p.Eval(E(field+".dirty&&"+field+".input.value==='73'")))!.GetValue<bool>()&&Frames(store).Count==0&&host.Results==0,"Preset edit touched project state");
            }catch{
                await p.Capture(Path.Combine(tools.Evidence,"seat-failure.png"));throw;
            }
        }
        await using(var host=await StartHome(config,port))
        await using(var persistent=await Browser.Launch(tools,persistentProfile:profile))
        await using(var p=await persistent.NewPersistentPage(host.Url))
        {
            Task Click(string css)=>ClickOfficeControl(p,Q(css),css);
            await Open(p,host);await p.Wait(snapshot+"==="+J(confirmed));
            var restored=await p.OfficeSeatGeometry(frame);
            That(restored==seats,"Seat links changed after cold restart");
            Console.WriteLine("Restored seat geometry "+restored);
            await PickAt(p,-5,-1.5,.5);await Inspect(p,builtin,"bench","90",originalBench);
            await p.Wait(Q(panel)+" .querySelector('p').textContent.includes('Bench B')");
            await p.Capture(Path.Combine(tools.Evidence,"seat-info-restored.png"));
            await p.Escape();await p.Escape();
            await Click(arrange);
            foreach(var (tab,kind,title,cells) in new[]{("lounge","bench","Bench B",1597),("lounge","chair","Chair B",615)}){
                await Click("[data-office-build-category="+tab+"]");
                await Click("[data-office-furniture-edit='builtin:"+kind+"']");
                await p.Wait(Q(name)+"?.value==="+J(title)+"&&"+Q("[data-builder-count]")+".textContent.includes("+J("/ "+cells+" ")+")");
                await Preview(p,kind+"-seat-0",kind=="bench"?"-0.58":"0");
                await p.Capture(Path.Combine(tools.Evidence,kind+"-restored.png"));
                await Click("[data-builder-cancel]");
            }
            await Click(cancel);
            That((await p.Eval(snapshot)).S()==confirmed&&Frames(store).Count==0&&host.Results==0,"Restart changed placements");
        }
        pass("Home bench and chair: inspect placed seats by ID, rotation, room move, deletion and restore, 19 seat poses, overlay, conflict, cancel, undo/redo, save and restart");
    }


    async Task WorkspaceWallHome(string source,string one)
    {
        var store=source+"-wall-store";var config=source+"-wall.json";var profile=source+"-wall-browser";
        var (approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="studio",label="Studio",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval}}}));
        const string frame="document.querySelector('iframe[data-project=studio]')";
        string E(string expr)=>frame+".contentWindow.eval("+J(expr)+")";
        string Q(string css)=>E("document.querySelector("+J(css)+")");
        const string arrange="#office-arrange-bubble",wall="[data-office-build-category=wall]",sign="[data-office-build-kind=wallSign]",
            save="[data-office-build-confirm]",cancel="[data-office-build-cancel]",apply="[data-builder-save]",name="[data-builder-name]",
            undo="[data-office-undo]",redo="[data-office-redo]",radialName="[data-office-radial-name]",status="[data-builder-status]";
        const string props="officeLayout().geometry.props",design="officeLayout().geometry.furnitureOverrides?.wallSign";
        string snapshot=E("JSON.stringify(["+props+",officeLayout().geometry.furnitureOverrides])");
        async Task Open(Page p,HomeHost host)
        {
            await p.Viewport(1680,1080);
            await p.Fill("document.querySelector('#home-token')",host.Token);
            await p.Click("document.querySelector('#home-connect')");
            await p.PointerClick("document.querySelector('[data-open-project=studio]')");
            await p.Wait("editors.get('studio')?.ready");
            if((await p.Eval(Q("#office-host")+".hidden"))!.GetValue<bool>())await ClickOfficeControl(p,Q("#office-open"),"Open office");
            await p.Wait(Q("#office-host")+".dataset.officeStatus==='ready'",45);
        }
        int port;string confirmed;
        await using(var host=await StartHome(config))
        await using(var persistent=await Browser.Launch(tools,persistentProfile:profile))
        await using(var p=await persistent.NewPersistentPage(host.Url))
        {
            port=host.Port;
            Task Click(string css)=>ClickOfficeControl(p,Q(css),css);
            try{
                await Open(p,host);
                await Click("#office-panels");
                string field=Page.State(one,"Count");
                await p.Eval(E(Page.OpenAction(one)));await p.Wait(E(field+"?.input"));
                await p.Fill(E(field+".input"),"73");await p.Wait(E(field+".dirty"));
                await Click("#office-open");await p.Wait(Q("#office-host")+".dataset.officeStatus==='ready'");
                await Click("#office-map");await Click("[data-office-map-list='__lobby']");
                await Click("#office-zoom");await p.Fill(Q(".office-zoom-menu input[type=number]"),"90");await Click("#office-zoom");
                await Click(arrange);

                // The room map centers the orthographic camera on the room.
                // Exercise the actual scene raycast at a known room-local cell.
                async Task At(double localX,double localZ,double height=0)
                {
                    var point=await p.Eval(E("(([x,z,h])=>{const c=document.querySelector('.office-scene>canvas'),r=c.getBoundingClientRect(),f=window.frameElement,o=f.getBoundingClientRect(),s=officeState.view.camera().scale*r.height/32;const a=r.left+r.width/2+(x-z)*Math.SQRT1_2*s,b=r.top+r.height/2+(x+z-2*h)/Math.sqrt(6)*s;return [a+o.left+f.clientLeft,b+o.top+f.clientTop,document.elementFromPoint(a,b)===c]})("+J(new[]{localX,localZ,height})+")"));
                    That(point![2]!.GetValue<bool>(),"Furniture point is obscured: "+point);
                    await p.PointerClickAt(point[0].D(),point[1].D());
                }

                async Task Action(string action)
                {
                    string css="[data-office-radial="+action+"]";
                    await p.Wait(Q(css)+"?.getAnimations().every(a=>a.playState==='finished')&&getComputedStyle("+Q(css)+").opacity==='1'");
                    await Click(css);
                }
                async Task Label(string text)
                {
                    await Action("text");await p.Fill(Q("#office-sign-text"),text);
                    await Click(".office-sign-editor button[type=submit]");
                    await p.Wait(Q(radialName)+"?.textContent==="+J(text));
                }
                async Task Pick(double x,double z,double y,string text)
                {
                    await At(x,z,y);
                    await p.Wait(Q(radialName)+"?.textContent==="+J(text));
                }
                await Click(wall);await Click(sign);await At(-12,4,.75);
                await Label("West <A>");
                await Action("duplicate");
                await p.Wait("!"+Q(".office-action-handle")+".hidden");
                await p.KeyPress("Enter","Enter",13);
                await p.Wait(Q(radialName)+"?.textContent==='West <A>'");
                await Label("West B");
                await Action("color");await Click("[data-office-appearance-value='#8cb8a3']");await p.Escape();
                await Action("rearrange");
                // Use the existing keyboard-accessible gizmo, one step along the same wall.
                await p.Eval(Q("[data-office-axis='z+']")+".focus()");
                await p.KeyPress(" ","Space",32);
                await Click("[data-office-handle-confirm]");
                await p.Wait(Q(radialName)+"?.textContent==='West B'");
                await p.Escape();await Click(sign);await At(11,-10.5,.75);
                await Label("North");await Click(save);
                var original=(await p.Eval(snapshot)).S();
                Console.WriteLine("Wall mounts before edit "+original);
                await p.Wait(E("(([a,b,c])=>a.wallFace==='x-'&&a.z===4&&a.text==='West <A>'&&b.z===7&&b.color==='#8cb8a3'&&!a.color&&b.text==='West B'&&a.id!==b.id&&a.rotation===Math.PI/2&&b.rotation===a.rotation&&b.wallFace===a.wallFace&&c.wallFace==='z-'&&c.x===11&&c.rotation===0&&c.text==='North')("+props+")"));
                var positions=(await p.Eval(E("JSON.stringify("+props+")"))).S();
                await Click(arrange);await Click(wall);
                await Pick(-11.84,4,.75,"West <A>");await Action("text");await p.Fill(Q("#office-sign-text"),"discard");
                await Click("[data-office-sign-cancel]");await Action("edit-furniture");
                await p.Wait(Q(name)+"?.value==='벽 표지판'");
                await p.Fill(Q(name),"discard");await Click("[data-builder-cancel]");
                const string preset="[data-office-furniture-edit='builtin:wallSign']",move="[data-builder-move='x+']",title="벽 원형";
                await Click(preset);await Click("[data-builder-tool=select]");await Click("[data-builder-select-all]");
                await Click("[data-builder-tool=move]");await Click(move);await Click(move);
                await p.Fill(Q(name),title);await Click(apply);
                await p.Wait(Q(status)+"?.textContent.includes('(11,')&&"+Q(status)+".textContent.includes('모서리')");
                Console.WriteLine("Wall refused "+(await p.Eval(Q(status)+".textContent")).S());
                await p.Capture(Path.Combine(tools.Evidence,"wall-refusal.png"));
                await Click("[data-builder-cancel]");await p.Wait(Q(undo)+".disabled");await Click(save);
                That((await p.Eval(snapshot)).S()==original,"Partial change after invalid wall");
                await Click(arrange);await Click(wall);await Click(preset);
                await Click("[data-builder-tool=select]");await Click("[data-builder-select-all]");
                await Click("[data-builder-tool=move]");await Click(move);await p.Fill(Q(name),title);await Click(apply);
                await p.Wait(Q(sign+" strong")+".textContent==="+J(title));
                await Click(undo);await p.Wait(Q(undo)+".disabled&&"+Q(sign+" strong")+".textContent==='벽 표지판'");
                await Click(redo);await p.Wait(Q(redo)+".disabled&&"+Q(sign+" strong")+".textContent==="+J(title));
                That((await p.Eval(snapshot)).S()==original,"Pending wall edit escaped");
                await Click(save);
                await p.Wait(E(design+"?.id==='builtin-wallSign'&&"+design+".name==="+J(title)+"&&Math.max(..."+design+".voxels.map(v=>v[0]))===11&&JSON.stringify("+props+")==="+J(positions)));
                confirmed=(await p.Eval(snapshot)).S();
                await Click(arrange);
                await Pick(-11.84,7,.75,"West B");await p.Escape();
                await Pick(11,-10.34,.75,"North");await Action("text");
                await p.Wait(Q("#office-sign-text")+".value==='North'");
                await p.Capture(Path.Combine(tools.Evidence,"wall-text.png"));
                await Click("[data-office-sign-cancel]");await Click(cancel);

                // The original and duplicate share a design, never a label.
                const string utility="[data-office-build-category=utility]",floor="[data-office-build-kind=floorSign]",
                    post="[data-office-build-kind=signpost]",floorEdit="[data-office-furniture-edit='builtin:floorSign']",
                    postEdit="[data-office-furniture-edit='builtin:signpost']",extendFoot="[data-builder-face='x-']";
                async Task Place(string css,double x,double z,int turns,string text)
                {
                    await Click(css);
                    for(int n=0;n<turns;n++)await p.KeyPress("q","KeyQ",81);
                    await At(x,z);await Label(text);await p.Escape();
                }
                await Click(arrange);await Click(utility);
                await Place(floor,-4.5,3,1,"Turn A");
                await Pick(-4.5,3,1.3,"Turn A");await Action("duplicate");
                await p.Wait("!"+Q(".office-action-handle")+".hidden");
                await p.KeyPress("Enter","Enter",13);
                await p.Wait(Q(radialName)+"?.textContent==='Turn A'");
                await Label("Turn B");await p.Escape();
                await Place(post,-5.5,-5,0,"Front");
                await Place(post,5.5,-5,2,"Back");
                await Click(save);
                var beforeSigns=(await p.Eval(snapshot)).S();
                var placed=(await p.Eval(E("JSON.stringify("+props+")"))).S();
                Console.WriteLine("Ground sign placements "+placed);
                await p.Wait(E("(([a,b,c,d])=>a.kind==='floorSign'&&b.kind===a.kind&&a.x===-4.5&&b.x===-3.5&&a.z===3&&b.z===3&&a.id!==b.id&&a.rotation===Math.PI/2&&b.rotation===a.rotation&&a.text==='Turn A'&&b.text==='Turn B'&&c.kind==='signpost'&&d.kind===c.kind&&c.rotation===0&&d.rotation===Math.PI&&c.text==='Front'&&d.text==='Back')("+props+".slice(3))"));
                await Click(arrange);await Click(utility);await Click(floorEdit);
                await Click("[data-builder-face='z-']");await Click(apply);
                await p.Wait(Q(status)+"?.textContent.includes('겹칩니다')");
                Console.WriteLine("Ground sign refused "+(await p.Eval(Q(status)+".textContent")).S());
                await p.Capture(Path.Combine(tools.Evidence,"sign-refusal.png"));
                await Click("[data-builder-cancel]");await p.Wait(Q(undo)+".disabled");
                await Click(save);
                That((await p.Eval(snapshot)).S()==beforeSigns,"Invalid pedestal changed placement or design");

                async Task Foot(string css,string caption,string next)
                {
                    await Click(utility);await Click(css);
                    await Click(extendFoot);await Click("[data-builder-undo]");await Click("[data-builder-redo]");
                    await p.Fill(Q(name),next);await Click(apply);
                    await p.Wait(Q(caption+" strong")+".textContent==="+J(next));
                    await p.Escape();
                }
                await Click(arrange);await Foot(floorEdit,floor,"Turn base");await Click(cancel);
                That((await p.Eval(snapshot)).S()==beforeSigns,"Cancelled floor change escaped");
                await Click(arrange);await Foot(floorEdit,floor,"Turn base");
                await Foot(postEdit,post,"Gate base");
                await Click(undo);await p.Wait(Q(post+" strong")+".textContent==='간판'&&"+Q(floor+" strong")+".textContent==='Turn base'");
                await Click(undo);await p.Wait(Q(undo)+".disabled&&"+Q(floor+" strong")+".textContent==='바닥 표지판'");
                await Click(redo);await Click(redo);await p.Wait(Q(redo)+".disabled&&"+Q(post+" strong")+".textContent==='Gate base'");
                That((await p.Eval(snapshot)).S()==beforeSigns,"Unconfirmed sign prototype escaped");
                await Click(save);
                const string overrides="officeLayout().geometry.furnitureOverrides";
                await p.Wait(E("((o)=>['floorSign','signpost'].every(k=>o[k]?.id==='builtin-'+k&&Object.values(o[k].origin).every(n=>n===0)&&o[k].voxels.at(-1).every((v,i)=>v===o[k].voxels[0][i]-(i===0?1:0))))("+overrides+")&&JSON.stringify("+props+")==="+J(placed)));
                confirmed=(await p.Eval(snapshot)).S();
                await Click(arrange);
                await Pick(-5.5,-5,2.07,"Front");await p.Escape();
                await Pick(5.5,-5,2.07,"Back");await Action("text");
                await p.Wait(Q("#office-sign-text")+".value==='Back'");
                await p.Fill(Q("#office-sign-text"),"Discard");await Click("[data-office-sign-cancel]");
                await p.Escape();await Pick(-3.5,3,1.3,"Turn B");await p.Escape();
                await Click(cancel);await Click("#office-panels");
                That((await p.Eval(E(field+".dirty&&"+field+".input.value==='73'")))!.GetValue<bool>()&&Frames(store).Count==0&&host.Results==0,"Wall edit touched project state");
            }catch{
                await p.Capture(Path.Combine(tools.Evidence,"wall-failure.png"));throw;
            }
        }
        await using(var host=await StartHome(config,port))
        await using(var persistent=await Browser.Launch(tools,persistentProfile:profile))
        await using(var p=await persistent.NewPersistentPage(host.Url))
        {
            await Open(p,host);await p.Wait(snapshot+"==="+J(confirmed));
            await ClickOfficeControl(p,Q(arrange),arrange);await ClickOfficeControl(p,Q(wall),wall);
            await p.Wait(Q(sign+" strong")+".textContent==='벽 원형'");
            await p.Capture(Path.Combine(tools.Evidence,"wall-restored.png"));
            await ClickOfficeControl(p,Q("[data-office-build-category=utility]"),"Utility");
            await p.Wait(Q("[data-office-build-kind=signpost] strong")+".textContent==='Gate base'&&"+Q("[data-office-build-kind=floorSign] strong")+".textContent==='Turn base'");
            await p.Capture(Path.Combine(tools.Evidence,"sign-restored.png"));
            await ClickOfficeControl(p,Q(cancel),cancel);
            That((await p.Eval(snapshot)).S()==confirmed&&Frames(store).Count==0&&host.Results==0,"Private wall restart changed geometry or project");
        }
        pass("Home freestanding signs, opposite faces, rotated duplicates, pedestal collision, cancel, undo/redo, explicit save and restart");
        pass("Home wall sign: two faces, independent text, duplicate and reposition, single corner refusal, private grouped Undo/Redo and restart");
    }

    async Task EmitStudio(string source,string category,string one,string two)
    {
        await tools.Emit(source);
        Append(source,"project.cproj","element Officezone category \"office-zone.celem\"; always Integrated.App::Officezone;");
        Write(source,"office-zone.celem",$"category {category} {{ description \"Office projection\"; value editorBrowserGroup = \"concept\"; }}");
        Append(source,"anchorone.celem",$"value editorFolder = {J(category)};");
        Append(source,"lib/pack.cpack","element Officezone category \"zone.celem\";");
        Write(source,"lib/zone.celem","category Integrated.Lib::Officezone { value editorBrowserGroup = \"concept\"; }");
        Append(source,"lib/object.celem","value editorFolder = \"Integrated.Lib::Officezone\";");
        Append(source,"project.cproj","""
            element Officechild category "office-child.celem"; always Integrated.App::Officechild;
            element Storageitem object "office-item.celem"; always Integrated.App::Storageitem;
            """);
        Write(source,"office-child.celem",$"category Integrated.App::Officechild {{ value editorBrowserGroup = \"concept\"; value editorFolder = {J(category)}; }}");
        Write(source,"office-item.celem","object Integrated.App::Storageitem { use schema Integrated.App::PairSchema; data Count = 4; value editorFolder = \"Integrated.App::Officechild\"; }");
        foreach(var folder in new[]{"base-ui","runtime-base"})
        foreach(string file in Directory.GetFiles(Path.Combine(tools.Repo,"packs",folder)).Where(file=>Path.GetExtension(file) is ".cpack" or ".celem" or ".csbody"))
        {
            string dst=Path.Combine(source,folder,Path.GetFileName(file));Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            HostTools.WriteFixture(dst,File.ReadAllBytes(file));
        }
        Append(source,"project.cproj","""
            registry Confectory.BaseUI "base-ui/pack.cpack"; dependency Confectory.BaseUI version "0.1.0";
            registry Confectory.RuntimeBase "runtime-base/pack.cpack"; dependency Confectory.RuntimeBase version "0.1.0";
            element Officeleft view "left.celem"; always Integrated.App::Officeleft;
            element Officeright view "right.celem"; always Integrated.App::Officeright;
            """);
        Write(source,"left.celem",$"view Integrated.App::Officeleft {{ use object {one}; value editorName = \"Twin panel\"; value editorWindow = \"element-view-card\"; value editorFolder = {J(category)}; }}");
        Write(source,"right.celem",$"view Integrated.App::Officeright {{ use object {two}; value editorName = \"Twin panel\"; value editorWindow = \"element-view-card\"; }}");
    }

    public async Task WorkspaceWorkers()
    {
        await tools.Probe("--prepare-workspace3d");
        string source=Path.Combine(tools.Root,"workspace-workers"),one=Id("Anchorone");
        await EmitStudio(source,Id("Officezone"),one,Id("Anchortwo"));
        var original=Snapshot(source);
        await WorkspaceWorkerHome(source,one);Same(source,original);
    }

    public async Task Workspace3D()
    {
        // Explicit repository-owned native Bundle compilation is outside
        // project admission, the renderer's data reads and ordinary Save.
        var prepared=await tools.Probe("--prepare-workspace3d");
        That(prepared["prepared"]!.GetValue<bool>()&&prepared["resources"].I()==16,"Fixed native renderer bundle not prepared");
        string bundle=prepared["output"].S();
        var verified=await tools.Probe("--verify-workspace3d-bundle",bundle);
        That(verified["valid"]!.GetValue<bool>()&&verified["fingerprint"].S()==prepared["fingerprint"].S(),"Prepared bundle identity differs");
        var reused=await tools.Probe("--prepare-workspace3d");
        That(reused["reused"]!.GetValue<bool>()&&reused["output"].S()==bundle,"Renderer not reused");
        var altered=Parse(File.ReadAllText(bundle)).AsObject();altered.Remove("workspace-3d/office.js");
        string tampered=Path.Combine(tools.Root,"incomplete-renderer.json");File.WriteAllText(tampered,altered.ToJsonString());
        await tools.Refuse("--verify-workspace3d-bundle",tampered);
        altered=Parse(File.ReadAllText(bundle)).AsObject();altered["workspace-3d/office.js"]!["base64"]="YQ==";File.WriteAllText(tampered,altered.ToJsonString());
        await tools.Refuse("--verify-workspace3d-bundle",tampered);

        string source=Path.Combine(tools.Root,"workspace-3d"),store=source+"-store",category=Id("Officezone"),one=Id("Anchorone"),two=Id("Anchortwo");
        await EmitStudio(source,category,one,two);
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        await WorkspaceSeatHome(source,one);Same(source,original);
        await WorkspaceGreenHome(source,one);Same(source,original);
        await WorkspaceCurvedHome(source,one);Same(source,original);
        await WorkspaceWallHome(source,one);Same(source,original);
        await WorkspaceFurnitureHome(source,one);Same(source,original);
        await WorkspaceMapHome(source,category,one);Same(source,original);
        string profile=source+"-browser",committedLayout="";int port;
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Room(string id)=>"document.querySelector("+J("[data-office-map-list='"+id+"']")+")";
        string Canvas="document.querySelector('#office-host .office-scene>canvas')";
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            port=server.Port;await using var persistent=await Browser.Launch(tools,persistentProfile:profile);
            await using var p=await persistent.NewPersistentPage(server.Url);await p.Login(server.Token("writerA"));await using var q=await Login(server,"writerB");await using var limited=await Login(server,"limited");
            await p.Viewport(1600,1000);await p.Open(one);await q.Open(two);await p.Input(one,"Count","19");await Monitor(p);
            That((await p.Eval("!"+E("office-open")+".hidden&&"+E("office-host")+".hidden"))!.GetValue<bool>(),"Prepared view not offered as optional");
            That((await limited.Eval(E("office-open")+".hidden"))!.GetValue<bool>(),"Scoped reader offered full office projection");
            await p.Click(E("office-open"));
            await p.Wait(E("office-host")+".dataset.officeStatus==='ready'&&"+Canvas+"?.width>0",45);
            That((await p.Eval("officeSource().objects.some(o=>o.id==="+J(one)+"&&o.parent==="+J(category)+")&&officeSource().objects.every(o=>o.owned&&o.id.startsWith('Integrated.App::'))&&officeSource().helpers.length===0"))!.GetValue<bool>(),"Office projection substituted external/demo data");
            var manifest=Parse(File.ReadAllText(Path.Combine(tools.Repo,"packs","workspace-3d","ui","manifest.json")));
            string expectedHash=manifest["office.js"]!["sha256"].S();
            That((await p.Eval("(async()=>{const b=await (await fetch('/renderer/workspace3d/office.js')).arrayBuffer();return [...new Uint8Array(await crypto.subtle.digest('SHA-256',b))].map(v=>v.toString(16).padStart(2,'0')).join('')})()")).S()==expectedHash,"HTTP renderer bytes differ from native pack");
            That((await p.Eval("(async()=> (await fetch('/renderer/workspace3d/not-a-resource.js')).status)()")).I()==404,"Unknown renderer resource accepted");
            await p.Click(E("office-map"));await p.Wait("!document.querySelector('.office-map-dialog').hidden&&"+Room(category)+"!==null");
            await p.Click(Room(category));await p.Wait("document.querySelector('.office-map-dialog').hidden");
            var beforeCamera=(await p.Eval("JSON.stringify(officeState.view.camera())")).S();
            await p.Eval(Canvas+".focus()");
            await p.KeyPress("ArrowRight","ArrowRight",39);
            await p.Wait("JSON.stringify(officeState.view.camera())!=="+J(beforeCamera));
            That((await p.Eval("recorded.length===0&&"+Page.State(one,"Count")+".dirty&&"+Page.State(one,"Count")+".input.value==='19'"))!.GetValue<bool>(),"3D controls wrote to the project or lost draft");
            // An independent confirmed update arrives while the 3D display
            // is active; the ordinary document draft remains private.
            await q.Save(two,"Count","8",8);
            var moved=(await p.Eval("JSON.stringify(officeState.view.camera())")).S();
            await p.Click(E("office-panels"));await p.Wait(E("office-host")+".hidden&&"+E("workspace-surface")+".hidden===false");
            That((await p.Eval(Page.State(one,"Count")+".input.value==='19'&&document.querySelector('#office-host .voxel-office').hidden"))!.GetValue<bool>(),"Panel restoration lost draft or failed to pause renderer");
            await p.Click(E("office-open"));await p.Wait(E("office-host")+".dataset.officeStatus==='ready'",45);
            That((await p.Eval("JSON.stringify(officeState.view.camera())==="+J(moved)))!.GetValue<bool>(),"Camera not restored in same local workspace");
            string selector(string css)=>"document.querySelector("+J(css)+")";
            string catalog=selector(".office-build-catalog"),plant=selector("[data-office-build-kind=plant]"),undo=selector("[data-office-undo]"),redo=selector("[data-office-redo]");
            string propCount="officeLayout().geometry.props.length";
            await p.Wait(propCount+"===0");
            async Task Place()
            {
                await p.Click(E("office-map"));await p.Wait("!document.querySelector('.office-map-dialog').hidden");
                await p.Click(Room("__lobby"));await p.Wait("document.querySelector('.office-map-dialog').hidden");
                await p.Click(E("office-zoom"));var zoom=selector(".office-zoom-menu input[type=number]");
                await p.Fill(zoom,"90");await p.Click(E("office-zoom"));
                await p.Click(plant);await p.Wait(plant+".getAttribute('aria-pressed')==='true'");
                var label=selector(".office-room-label[data-office-id='__lobby']");
                await p.Eval(Canvas+".scrollIntoView({block:'center'})");await p.Wait(label+"?.getBoundingClientRect().width>0");
                var center=await p.Eval("(()=>{const r="+label+".getBoundingClientRect();return {x:r.x+r.width/2,y:r.y+r.height/2}})()");
                foreach(var (dx,dy) in new[]{(-70,35),(70,35),(-110,30),(110,30),(0,85),(-60,-40),(60,-40),(-120,0),(120,0)})
                {
                    await p.PointerClickAt(center!["x"].D()+dx,center["y"].D()+dy);
                    if((await p.Eval(plant+".getAttribute('aria-pressed')!=='true'"))!.GetValue<bool>())break;
                }
                try{await p.Wait(plant+".getAttribute('aria-pressed')!=='true'&&!"+undo+".disabled",5);}
                catch(Exception error){await p.Capture(Path.Combine(tools.Root,"arrangement-placement-failure.png"));throw new InvalidOperationException("Placement observation "+(await p.Eval("JSON.stringify({center:"+center!.ToJsonString()+",camera:officeState.view.camera(),label:"+label+".getBoundingClientRect().toJSON(),canvas:"+Canvas+".getBoundingClientRect().toJSON(),hint:document.querySelector('[data-office-build-hint]').textContent,status:document.querySelector('#office-status').textContent})")).S(),error);}
            }
            await p.Click(E("office-arrange-bubble"));await p.Wait("!"+catalog+".hidden&&"+undo+".disabled");
            await Place();
            That((await p.Eval(propCount+"===0"))!.GetValue<bool>(),"Provisional geometry persisted");
            await p.Click(undo);await p.Wait("!"+redo+".disabled");await p.Click(redo);await p.Wait(redo+".disabled");
            await p.Click(E("office-panels"));await p.Wait(E("office-host")+".hidden");
            That((await p.Eval(propCount+"===0"))!.GetValue<bool>(),"Paused private arrangement entered checkpoint");
            await p.Click(E("office-open"));await p.Wait("!"+catalog+".hidden");
            await p.Click(selector("[data-office-build-cancel]"));await p.Wait(catalog+".hidden");
            That((await p.Eval(propCount+"===0"))!.GetValue<bool>(),"Cancel persisted furniture");
            await p.Click(E("office-arrange-bubble"));await Place();
            await p.Eval("window.originalOfficeStorage=Storage.prototype.setItem;Storage.prototype.setItem=function(key,value){if(key.endsWith(':workspace3d-geometry-v1'))throw new DOMException('fixture quota','QuotaExceededError');return originalOfficeStorage.call(this,key,value)}");
            await p.Click(selector("[data-office-build-confirm]"));await p.Wait(catalog+".hidden&&!"+E("office-retry-private")+".hidden");
            That((await p.Eval(propCount+"===0"))!.GetValue<bool>(),"Failed private checkpoint replaced prior value");
            await p.Eval("Storage.prototype.setItem=originalOfficeStorage");await p.Click(E("office-retry-private"));await p.Wait(propCount+"===1");

            string committed=(await p.Eval("JSON.stringify(officeLayout().geometry.props)")).S();committedLayout=committed;
            await p.Click(E("office-map-toggle"));
            await p.Wait(E("office-map-toggle")+".getAttribute('aria-expanded')==='false'");
            // Same browser profile and same role: a second tab can read
            // confirmed geometry but must not compete as arrangement owner.
            await using(var twin=await persistent.NewPersistentPage(server.Url))
            {
                await twin.Login(server.Token("writerA"));await twin.Click(E("office-open"));await twin.Wait(E("office-host")+".dataset.officeStatus==='ready'",45);
                That((await twin.Eval(E("office-arrange-bubble")+".disabled&&JSON.stringify(officeLayout().geometry.props)==="+J(committed)))!.GetValue<bool>(),"Competing tab obtained private arrangement authority");
            }
            // A distinct browser has its own independent private state.
            await q.Click(E("office-open"));await q.Wait(E("office-host")+".dataset.officeStatus==='ready'",45);
            That((await q.Eval(propCount+"===0"))!.GetValue<bool>(),"Private arrangement leaked to independent browser");
            await q.Click(E("office-panels"));
            await p.Click(E("office-arrange-bubble"));await Place();
            await p.Eval("window.retiredPrivateConfirm=document.querySelector('[data-office-build-confirm]').onclick");
            await p.Click(E("office-panels"));await p.Wait(E("office-host")+".hidden");
            await p.Eval("retiredPrivateConfirm()");await p.Click(E("office-open"));await p.Wait("!"+catalog+".hidden");
            That((await p.Eval("JSON.stringify(officeLayout().geometry.props)==="+J(committed)))!.GetValue<bool>(),"Hidden callback confirmed private draft");
            await p.Click(E("office-panels"));
            That((await p.Eval(Page.State(one,"Count")+".dirty&&"+Page.State(one,"Count")+".input.value==='19'"))!.GetValue<bool>(),"Private geometry staging affected project draft");
            await p.Save(one,"Count","19",19);await q.Open(one);await q.Confirm(one,"Count",19);
            // Reconnect recreates the renderer in this same tab. Confirmed
            // geometry survives; a provisional second prop never persists.
            await p.Click(E("disconnect"));await p.Wait(E("workspace")+".hidden");
            await p.Login(server.Token("writerA"));await p.Open(one);await p.Input(one,"Count","20");
            await p.Click(E("office-open"));await p.Wait(E("office-host")+".dataset.officeStatus==='ready'",45);
            That((await p.Eval("JSON.stringify(officeLayout().geometry.props)==="+J(committed)+"&&"+catalog+".hidden"))!.GetValue<bool>(),"Private checkpoint not restored on new renderer");
            await p.Click(E("office-panels"));await p.Wait(E("office-host")+".hidden");
            await p.Eval("officeState.view.dispose();officeState.view=null");
            // Synthetic lack of WebGL exercises the real module's fallback,
            // not a simulated successful renderer.
            await p.Eval("window.savedCanvasContext=HTMLCanvasElement.prototype.getContext;HTMLCanvasElement.prototype.getContext=function(kind,...args){if(String(kind).startsWith('webgl')||kind==='experimental-webgl')return null;return savedCanvasContext.call(this,kind,...args)}");
            await p.Click(E("office-open"));await p.Wait(E("office-host")+".dataset.officeStatus==='unavailable'&&"+E("workspace-surface")+".hidden===false",45);
            await p.Eval("HTMLCanvasElement.prototype.getContext=savedCanvasContext");
            That((await p.Eval(Page.State(one,"Count")+".dirty&&"+Page.State(one,"Count")+".input.value==='20'&&document.querySelector('#office-host .voxel-office')===null"))!.GetValue<bool>(),"WebGL failure lost draft or retained a broken view");
            await p.Input(one,"Count","19");
            That(Frames(store).Count==2,"Presentation created a confirmed journal entry");
            Same(source,original);
        }
        // Actual persistent browser and server process both restarted.
        // No sessionStorage survives this new tab.
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true,port:port))
        await using(var persistent=await Browser.Launch(tools,persistentProfile:profile))
        await using(var p=await persistent.NewPersistentPage(server.Url))
        {
            await p.Login(server.Token("writerA"));await p.Click(E("office-open"));await p.Wait(E("office-host")+".dataset.officeStatus==='ready'",45);
            That((await p.Eval(E("office-map-toggle")+".getAttribute('aria-expanded')==='false'"))!.GetValue<bool>(),"Lost private minimap preference on cold restart");
            That((await p.Eval("!"+E("office-arrange-bubble")+".disabled&&JSON.stringify(officeLayout().geometry.props)==="+J(committedLayout)))!.GetValue<bool>(),"Cold browser private arrangement not restored");
            That(Frames(store).Count==2,"Private geometry restart changed project");Same(source,original);
        }
        pass("compiled original Workspace3D native Bundle, exact renderer resources and tamper refusal, actual WebGL room/map and local camera, scope filtering and no fake actors, native private placement, local Undo/Redo, cancel, checkpoint failure/retry, hidden callback fencing, competing tab read-only and actual browser/server cold restore, separate browser state, panel/draft isolation, real fallback and ordinary Save");
    }
}
