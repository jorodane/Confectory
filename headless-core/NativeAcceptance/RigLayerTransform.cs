using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public Task RigObjView()=>RigLayerTransformCore(false,sourceView:true);
    public Task RigLayerTransform()=>RigLayerTransformCore(false);
    public Task RigPartRecovery()=>RigLayerTransformCore(true);

    public Task RigMeshRevision()=>RigLayerTransformCore(false,true);

    async Task RigLayerTransformCore(bool recover,bool revisionVisit=false,bool sourceView=false)
    {
        const string id="Example.RigAsset::Parts",rig="Example.RigAsset::Rig",editor="editors.get('assembly')";
        string source=Path.Combine(tools.Root,"layer"),store=source+"-store",config=source+"-home.json";
        WriteMeshFixture(source);
        string? prior=Environment.GetEnvironmentVariable("CONFECTORY_TEST_PRIOR_MESH");
        if(prior!=null)
            foreach(string file in new[]{"Plan.csbody","Assemble.csbody"})
                File.Copy(Path.Combine(prior,file),Path.Combine(source,"packs","mesh-authoring",file),true);
        // The animated parent rotates while scaling the child non-uniformly.
        var rigPath=Path.Combine(source,"Rig.celem");
        string rigText=File.ReadAllText(rigPath);
        var model=Parse(Parse(rigText.Split("document = ")[1].Split(';')[0]).S());
        if(recover)
            foreach(var j in model["joints"]!.AsArray()){
                if(j!["id"].S() is "boom" or "clamp")j["name"]="같은 관절";
                if(j["id"].S()=="boom"){
                    j["bind"]!["rotation"]=new JsonArray(0,0,Math.Sqrt(.5),Math.Sqrt(.5));
                    j["bind"]!["scale"]=new JsonArray(2,.5,1.25);
                }
            }
        foreach(var clip in model["actions"]!.AsArray())
            foreach(var pose in clip!["keyPoses"]!.AsArray())
                pose!["transforms"]!["boom"]!["scale"]=new JsonArray(2,.5,1.25);
        File.WriteAllText(rigPath,rigText.Split("document = ")[0]+"document = "+J(model.ToJsonString())+"; }");
        Append(source,"project.cproj","element Parts object \"Parts.celem\"; always Example.RigAsset::Parts;");
        Write(source,"Parts.celem","object "+id+" extends Confectory.MeshAuthoring::PartDocument { value document = "+
            J(J(new{schemaVersion=1,rig="Crane",parts=Array.Empty<string>()}))+"; }");
        Append(source,"MainBody.celem","import Confectory.MeshAuthoring::Assemble as Assemble (string,string,string) -> string; import Confectory.ProjectResources::Runtime as Resource (string,string,string) -> string;");
        Write(source,"MainBody.csbody","""
            using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(AppContext.BaseDirectory,"public-linkage.json")));
            string Read(string id)=>System.Linq.Enumerable.Single(catalog.RootElement.GetProperty("elements").EnumerateArray(),e=>e.GetProperty("id").GetString()==id).GetProperty("metadataValues").GetProperty("document").GetProperty("value").GetString()!;
            string doc=Read("Example.RigAsset::Parts");
            var files=new System.Collections.Generic.Dictionary<string,string>();
            System.Text.Json.Nodes.JsonNode R(string owner,string action,object payload)=>System.Text.Json.Nodes.JsonNode.Parse(calls.Resource.Invoke(owner,action,System.Text.Json.JsonSerializer.Serialize(payload)))!;
            string instance=R("","open",new{})["owner"]!.ToString();
            try{
                foreach(var part in System.Text.Json.Nodes.JsonNode.Parse(doc)!["parts"]!.AsArray())
                foreach(var layer in part!["layers"]!.AsArray()){
                    var row=layer!["mesh"]!;
                    string id=row["id"]!.ToString();
                    if(files.ContainsKey(id))continue;
                    string handle=R(instance,"load",new{id,hash=row["hash"]!.ToString(),kind="mesh"})["handle"]!.ToString();
                    try{files.Add(id,System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(R(instance,"read",new{handle})["data"]!.ToString())));}
                    finally{R(instance,"release",new{handle});}
                }
                foreach(double time in new double[]{0,.5,1}){
                    string pose=calls.Evaluate.Invoke(Read("Example.RigAsset::Rig"),"Open",time,false);
                    Console.WriteLine("LAYER "+calls.Assemble.Invoke(doc,pose,System.Text.Json.JsonSerializer.Serialize(files)));
                }
            }finally{R(instance,"close",new{});}
            return 0;
            """);
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="assembly",label="Assembly",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval=digest}}}));
        string fileName=Path.Combine(tools.Root,"shared.obj");
        byte[] originalBytes=System.Text.Encoding.UTF8.GetBytes("\uFEFFv 0 0 0\nv .5 0 0\nv 0 .5 0\nv 0 0 .5\nf 1 2 3\nf 1 3 4\nf 2 3 4\nf 1 4 2\n");
        File.WriteAllBytes(fileName,originalBytes);
        const string summary="정점 4 · 삼각형 4 · OBJ 내장 뼈대 정보 없음";
        int options=recover?4:3;
        string quad="",unsupported="";
        string Inside(string expr)=>"document.querySelector('iframe[data-project=assembly]').contentWindow.eval("+J(expr)+")";
        string field=Page.State(id,"document"),bone=Page.State(rig,"document");
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string F(string css)=>Inside(Q(css));
        string C(string key)=>F("[data-part=parts-"+key+"]");
        string K(string key)=>F("[data-part="+key+"]");
        async Task Inspect(Page page,string button,string panel,string path,string values){
            await page.Click(button);
            await page.Wait(panel+".textContent&&!"+panel+".textContent.includes('확인 중')");
            string text=(await page.Eval(panel+".textContent")).S();
            That(text.Contains("확정 뼈대 · Crane")&&text.Contains(path)&&text.Contains(values)&&
                 (await page.Eval(panel+".querySelectorAll('canvas').length===2"))!.GetValue<bool>(),"Unexpected bind inspector "+text);
            Console.WriteLine(text);
        }
        const string boom="base › tower › 같은 관절 · boom",clamp=boom+" › 같은 관절 · clamp";
        int? port=null;
        string poseDraft="";
        async Task<Page> Home(HomeHost host)
        {
            port??=host.Port;
            var page=recover?await browser.NewPersistentPage(host.Url):await browser.NewPage(host.Url);
            await page.Fill(Q("#home-token"),host.Token);await page.Click(Q("#home-connect"));
            await page.Wait("!"+Q("#catalog")+".hidden");
            await page.Click(Q("[data-open-project=assembly]"));
            try{await page.Wait(editor+"?.ready");}
            catch(TimeoutException){Console.WriteLine("Home open "+await page.Eval(Q("#status")+".textContent"));throw;}
            return page;
        }
        async Task Open(Page page,string kind,string key)
        {
            if((await page.Eval(F("#finder")+".hidden"))!.GetValue<bool>())await page.Click(F("#finder-toggle"));
            await page.Click(F("#finder-areas [data-area=visual]"));await page.Fill(F("#visual-kind"),kind);
            await page.Click(F("[data-visual-source='"+key+"']"));
            if(key==id){
                await page.Wait(Inside(field+"?.rigEditor?.parts"));await page.Click(C("load"));
                await page.Wait(C("mesh")+".options.length==="+options);
            }else await page.Wait(Inside(bone+"?.rigEditor"));
        }
        // Hold the real notification until the HTTP save response and
        // the user's inspection have both arrived. Do not alter its payload.
        async Task HoldNextPartCommit(Page page){
            await page.Eval(Inside("""
                ((target)=>{
                  const send=window.fetch;
                  window.fetch=async(url,options)=>{
                    const response=await send(url,options);
                    if(url.startsWith(apiBase+'/api/events?')){
                      const packet=await response.clone().json();
                      const index=packet.events.findIndex(e=>e.kind==='committed'&&e.field==='document'&&e.id==='Example.RigAsset::Parts'&&e.version===target);
                      if(index>=0){
                        window.fetch=send;
                        window.partNotice=packet.eventCursors[index];
                        await new Promise(resolve=>window.deliverPartNotice=resolve);
                      }
                    }
                    return response;
                  };
                })
                """+"("+field+".saved.version+1)"));
        }
        async Task Save(Page page,int rev){
            async Task Report(string stage){
                const string inspect="""
                    (f=>({base:f.base,saved:f.saved.version,dirty:f.dirty,state:f.state.textContent,
                      pending:!!f.pending,sent:f.pending?.sent,assigned:!!f.pending?.id,connected,
                      checkpoints:privateSave?.entries.size,api:performance.getEntriesByType('resource')
                        .filter(x=>['propose','submit'].includes(x.name.split('/').at(-1))).slice(-2)
                        .map(x=>[x.name.split('/').at(-1),x.responseStatus])}))
                    """;
                var status=await page.Eval(Inside(inspect+"("+field+")"));
                Console.WriteLine($"Part r{rev} {stage} journal {Frames(store).Count} {status!.ToJsonString()}");
            }
            await page.Wait(Inside(field+".dirty&&!"+field+".pending"));
            await Report("before");
            await page.Click(Inside(field+".save"));
            try{await page.Wait(Inside("!"+field+".dirty&&!"+field+".pending"));}
            catch(TimeoutException){await Report("timeout");throw;}
            await Report("ack");
            That(Frames(store).Count==rev,"Unexpected Part revision");
        }
        async Task<JsonNode> Sample(Page page,string time,int rev){
            await page.Fill(C("action"),"Open");await page.Fill(C("time"),time);await page.Click(C("preview"));
            string v=field+".rigEditor.parts.value";
            await page.Wait(Inside(v+"?.revision==="+rev+"&&"+v+".pose.time==="+time+"&&"+v+".action==='Open'"));
            return (await page.Eval(Inside(v)))!;
        }
        string canvas=C("geometry")+".querySelector('canvas')";
        async Task<string> Inspection(Page page){
            await page.Wait(canvas,10);
            return (await page.Eval(canvas+".toDataURL()")).S();
        }
        async Task<string> Adjust(Page page,string axis,string value,string document,int rev){
            await page.Fill(C(axis),value);
            var image=await Inspection(page);
            That((await page.Eval(Inside("!"+field+".dirty&&"+field+".input.value==="+J(document)+"&&"+field+".saved.value==="+J(document))))!.GetValue<bool>()
                &&Frames(store).Count==rev,"Inspection changed draft or journal");
            return image;
        }
        async Task Set(Page page, string prefix){
            foreach(var (name,n) in new[]{("position-x","7.25"),("position-y","-.5"),("position-z","6.75"),
                ("rotation-x","90"),("rotation-y","90"),("rotation-z","90"),("scale-x","2"),("scale-y","3"),("scale-z",".5")})
                await page.Fill(K(prefix+"-"+name),n);
        }
        var expected=Parse(J(new{position=new{x=7.25,y=-.5,z=6.75},rotation=new{x=90,y=90,z=90},scale=new{x=2,y=3,z=.5}}));
        string initial="",applied="",first="",key="";
        var samples=new List<JsonNode>();
        JsonNode Original(JsonNode a)=>new JsonArray(a["attachment"]!["vertices"]!.AsArray().Skip(4).Select(v=>v!.DeepClone()).ToArray());
        JsonNode Layer(JsonNode a)=>new JsonArray(a["attachment"]!["vertices"]!.AsArray().Take(4).Select(v=>v!.DeepClone()).ToArray());
        void CheckPose(JsonNode sample,JsonNode baseline)
        {
            That(JsonNode.DeepEquals(sample["pose"],baseline["pose"])&&JsonNode.DeepEquals(Original(sample),Original(baseline))&&
                JsonNode.DeepEquals(sample["attachment"]!["groups"],baseline["attachment"]!["groups"]),"Rig or sibling moved");
            var m=sample["pose"]!["joints"]!.AsArray().Single(j=>j!["id"].S()=="clamp")!["worldMatrix"]!.AsArray();
            // Independent XYZ quarter turns: scaled (x,y,z) maps to (z,-y,x).
            double[][] local=[[7.25,-.5,6.75],[7.25,-.5,7.75],[7.25,-2,6.75],[7.5,-.5,6.75]];
            var points=Layer(sample);double max=0;
            for(int i=0;i<4;i++)for(int axis=0;axis<3;axis++){
                double n=m[12+axis].D();
                for(int k=0;k<3;k++)n+=m[4*k+axis].D()*local[i][k];
                max=Math.Max(max,Math.Abs(points[i]![axis].D()-n));
            }
            That(max<1e-6,"Local transform composed in wrong order");
            Console.WriteLine("Layer "+sample["pose"]!["time"]+" s world vertices "+points.ToJsonString()+" max error "+max+" unchanged sibling + pose");
        }
        JsonNode[] before=new JsonNode[3];string[] times=["0","0.5","1"];
        await using(var host=await StartHome(config))
        await using(var page=await Home(host))
        {
            await page.Click(Q("#resource-toggle"));await page.Wait(editor+".resources");
            await page.ChooseFile("#resource-file",fileName);await page.Wait(editor+".resourceDraft!=null");
            string asset=(await page.Eval(editor+".resourceDraft.id")).S();
            await page.Click(Q("#resource-import"));await page.Wait(editor+".resources.revision===1&&!"+editor+".resourceDraft");
            // Two different shapes with the same file name in every Home session.
            {
                async Task<string> Import(string folder,string extra,int revision){
                    var path=Path.Combine(tools.Root,folder,"shared.obj");
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    File.WriteAllText(path,sourceView?
                        "v 8000 -4000 7000\nv 8008 -4000 7000\nv 8000 -3998 7000\nv 8000 -4000 7004\nf 1 2 3\nf 1 3 4\nf 2 3 4\nf 1 4 2\n":
                        "v 0 0 0\nv 1 0 0\nv 1 1 0\nv 0 1 0\nf 1 2 3\nf 1 3 4\n"+extra);
                    await page.ChooseFile("#resource-file",path);await page.Wait(editor+".resourceDraft!=null");
                    string next=(await page.Eval(editor+".resourceDraft.id")).S();
                    await page.Click(Q("#resource-import"));await page.Wait(editor+".resources.revision==="+revision+"&&!"+editor+".resourceDraft");
                    return next;
                }
                quad=sourceView?await Import("far","",2):await Import("quad","",2);
                if(recover)unsupported=await Import("invalid","mtllib missing.mtl\n",3);
            }
            await page.Click(Q("#resource-close"));await Open(page,"Mesh",id);
            string raw=C("source-info");
            async Task<string> SourceImage(string expectedInfo){
                await page.Wait(raw+"?.textContent.includes("+J(expectedInfo)+")",6);
                string canvases=raw+".querySelectorAll('canvas')";
                That((await page.Eval(canvases+".length===2&&!"+canvas+"&&!"+C("joint")+".value&&"+
                     raw+".textContent.includes("+C("mesh")+".selectedOptions[0].textContent)"))!.GetValue<bool>(),"Wrong or attached source preview");
                return (await page.Eval(canvases+"[1].toDataURL()")).S();
            }
            if(sourceView){await InspectUnbound();return;}
            async Task InspectUnbound(){
                await page.Viewport(1520,960);
                await page.Fill(C("name"),"Private");await page.Fill(C("mesh"),asset);await page.Fill(C("joint"),"clamp");
                await page.Click(C("add"));await page.Wait(Inside(field+".dirty"));
                var draft=(await page.Eval(Inside(field+".input.value"))).S();
                var saved=(await page.Eval(Inside(field+".saved.value"))).S();
                async Task CheckDraft(){
                    That((await page.Eval(Inside(field+".dirty&&!"+field+".pending&&"+field+".input.value==="+J(draft)+"&&"+field+".saved.value==="+J(saved))))!.GetValue<bool>()&&
                         (!File.Exists(Path.Combine(store,"confirmed.journal"))||Frames(store).Count==0),"Camera changed Part or journal");
                }
                await page.Fill(C("joint"),"");await page.Fill(C("mesh"),quad);
                await page.Wait(raw+".textContent.includes("+C("mesh")+".selectedOptions[0].textContent)&&"+raw+".querySelectorAll('canvas').length===2");
                string front=raw+".querySelector('[data-plane=front]')",side=raw+".querySelector('[data-plane=side]')";
                async Task<string> Pixels(string el)=>(await page.Eval(el+".toDataURL()")).S();
                async Task<double> Bounds(string el,int? expectedHeight=null,double ratio=1,int dx=0,int dy=0){
                    var info=(await page.Eval("""
                        (c=>{
                          const {width:w,height:h}=c,p=c.getContext('2d').getImageData(0,0,w,h).data,r=c.getBoundingClientRect();
                          let l=w,t=h,b=-1,a=-1;
                          for(let y=0;y<h;y++)for(let x=0;x<w;x++)if(p[4*(y*w+x)+3]){
                            l=Math.min(x,l);a=Math.max(a,x);t=Math.min(t,y);b=Math.max(b,y);
                          }
                          return {l,t,a,b,width:r.width,height:r.height};
                        })
                        """+"("+el+")"))!;
                    double l=info["l"].D(),a=info["a"].D(),top=info["t"].D(),b=info["b"].D(),w=info["width"].D();
                    That(w>0&&Math.Abs(w*220/320-info["height"].D())<.1&&a>l&&b>top&&l>0&&a<319&&top>0&&b<219&&
                        Math.Abs(a+l-319-2*dx)<4&&Math.Abs(b+top-219-2*dy)<4,"Not framed "+info);
                    if(expectedHeight.HasValue){
                        That(Math.Abs(b-top+1-expectedHeight.Value*ratio)<3,"Wrong projected height "+info);
                        if(ratio==1)That(Math.Abs(a-l+1-278)<3,"Wrong projected width "+info);
                        else{
                            // Front silhouette is a right triangle. At the lowest visible row
                            // the hypotenuse recedes four columns per pixel above the base.
                            double left=160+dx-139*ratio,bottom=110+dy+34.75*ratio;
                            double right=160+dx+139*ratio-4*(bottom-(b+.5));
                            That(Math.Abs(l+.5-left)<1.01&&Math.Abs(b+.5-bottom)<1.01&&Math.Abs(a+.5-right)<1.01&&
                                Math.Abs(top+.5-(110+dy-34.75*ratio))<1.01,"Wrong projected triangle "+info);
                        }
                    }
                    if(ratio==1&&dx==0&&dy==0)That(l>=19&&a<=300&&top>=19&&b<=200,"Default margin changed");
                    Console.WriteLine("OBJ bounds "+info.ToJsonString());return w;
                }
                // Compare the visible SVG endpoints with the projected positive basis for
                // a known drag in 320 x 220 bitmap coordinates, independent of the model origin.
                async Task Compass(string el,int dx=0,int dy=0){
                    var observed=await page.Eval("""
                        ((canvas,dx,dy)=>{
                          const svg=canvas.parentElement.querySelector('svg[role=img]');
                          if(!svg)return 'missing';
                          const box=svg.getBoundingClientRect(),r=canvas.getBoundingClientRect();
                          if(!svg.ariaLabel||box.width<60||box.left<r.left||box.bottom>r.bottom||
                             box.left-r.left>9||r.bottom-box.bottom>9||getComputedStyle(svg).pointerEvents!=='none')return 'overlay';
                          const a=2*Math.PI*dx/320,b=Math.PI*dy/220,s=Math.sin(a),c=Math.cos(a),u=Math.sin(b),v=Math.cos(b);
                          const side=canvas.dataset.plane==='side';
                          const target={Y:[0,-v,u],[side?'Z':'X']:[c,-u*s,-v*s],[side?'X':'Z']:[s,u*c,v*c]};
                          const result={};let depth=-Infinity;
                          for(const g of svg.querySelectorAll('g[data-axis]')){
                            const label=g.dataset.axis,line=g.querySelector('line'),circle=g.querySelector('circle'),text=g.querySelector('text');
                            const [x,y,z]=target[label],ex=circle.cx.baseVal.value,ey=circle.cy.baseVal.value;
                            if(text.textContent!==label||!text.getBBox().width||line.x1.baseVal.value!==42||line.y1.baseVal.value!==42||
                               line.x2.baseVal.value!==ex||line.y2.baseVal.value!==ey||
                               +text.getAttribute('x')!==+circle.getAttribute('cx')||+text.getAttribute('y')!==+circle.getAttribute('cy')||
                               Math.abs(ex-42-27*x)>.8||Math.abs(ey-42-27*y)>.8||Math.abs(+g.dataset.depth-z)>.03||
                               +getComputedStyle(g).opacity!==(z<0?.55:1)||+g.dataset.depth<depth)return 'axis '+label+' '+g.outerHTML;
                            depth=+g.dataset.depth;result[label]=[ex,ey,depth];
                          }
                          return Object.keys(result).length===3?result:'count';
                        })
                        """+"("+el+","+dx+","+dy+")");
                    That(observed is JsonObject,$"Wrong OBJ compass at {dx},{dy}: {observed}");
                    if(dx!=0||dy!=0)Console.WriteLine($"OBJ axes {(el==front?"front":"side")} {dx},{dy} "+observed!.ToJsonString());
                }
                async Task DefaultAxes(){await Compass(front);await Compass(side);}
                var f0=await Pixels(front);var s0=await Pixels(side);
                await DefaultAxes();
                var width=await Bounds(front,70);await Bounds(side,139);
                await page.Wait(C("source-front-fit")+"&&"+C("source-side-reset"),4);
                async Task TouchCamera(){
                    await page.TouchMode(true);
                    try{
                        var pt=await RigPoint(page,front,160,110);
                        (int,double,double) Finger(int id,int x,int y)=>(id,pt.X+x*pt.Scale,pt.Y+y*pt.Scale);
                        Task Pair(string type,int gap,int x=0,int y=0)=>page.TouchPoints(type,Finger(1,x-gap,y),Finger(2,x+gap,y));
                        async Task Flush()=>_ = await page.Eval(Inside("new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(()=>done(true))))"));
                        async Task<string> Desk()=>(await page.Eval(Inside("JSON.stringify([deskCamera.origin(),deskCamera.scroll(),"+field+".row.body.scrollTop])"))).S();
                        await Flush();
                        var desk=await Desk();
                        await page.Eval("""
                            (c=>{
                              const w=c.ownerDocument.defaultView;w.objEvents=[];
                              for(const kind of ['pointerdown','pointermove','pointerup','pointercancel','lostpointercapture'])
                                c.addEventListener(kind,e=>{if(e.pointerType==='touch'&&e.isTrusted)w.objEvents.push([kind,e.pointerId,e.clientX,e.clientY])});
                            })
                            """+"("+front+")");
                        await Pair("touchStart",60);
                        await Pair("touchMove",30,22,-12);await Flush();
                        await page.TouchPoints("touchEnd");await Flush();
                        Console.WriteLine("Browser two-contact sequence "+await page.Eval(Inside("JSON.stringify(window.objEvents)")));
                        // Verify the two browser contacts before testing the rasterized bounds.
                        async Task<double> DeliveredRatio(double expected){
                            var ratio=(await page.Eval(Inside("""
                                (()=>{
                                  const events=window.objEvents.slice(window.objEvents.findLastIndex(e=>e[0]==='pointerdown')-1);
                                  const start=events.slice(0,2), last=start.map(p=>events.findLast(e=>e[0]==='pointermove'&&e[1]===p[1]));
                                  const span=([a,b])=>Math.hypot(a[2]-b[2],a[3]-b[3]);
                                  return span(last)/span(start);
                                })()
                                """))).D();
                            That(Math.Abs(ratio-expected)<.001,"Unexpected browser pinch "+ratio);
                            Console.WriteLine("Delivered pinch ratio "+ratio);
                            return ratio;
                        }
                        var shrink=await DeliveredRatio(.5);
                        await Bounds(front,70,shrink,22,-12);await DefaultAxes();
                        That(s0==await Pixels(side)&&desk==await Desk(),"Pinch moved side or desk");
                        await Pair("touchStart",32);
                        await Pair("touchMove",48);await Flush();
                        var zoomed=await Pixels(front);
                        var grow=await DeliveredRatio(1.5);
                        await Bounds(front,70,shrink*grow,(int)Math.Round(22*grow),(int)Math.Round(-12*grow));
                        await page.TouchPoints("touchCancel");await Flush();
                        That(zoomed==await Pixels(front)&&s0==await Pixels(side),"Pointer cancellation lost the last touch view");
                        var events=(await page.Eval(Inside("JSON.stringify(window.objEvents)"))).S();
                        Console.WriteLine("Browser after cancel "+events);
                        That(events.Split("pointerup").Length==3&&events.Split("pointercancel").Length==3,"Expected two touch releases and two cancels");
                        await DefaultAxes();await page.KeyPress("f","KeyF",70);
                        That(f0==await Pixels(front),"F blocked after touch cancellation");
                        // A short panel can clip the lower-left corner with the canvas centred.
                        // Bring the Z marker into view and target its actual centre in the iframe.
                        var marker=await page.Eval("""
                            (c=>{
                              const doc=c.ownerDocument,f=doc.defaultView.frameElement,b=f.getBoundingClientRect();
                              const dot=c.parentElement.querySelector('[data-axis=Z] circle');
                              function hit(){
                                const r=dot.getBoundingClientRect(),x=r.left+r.width/2,y=r.top+r.height/2;
                                const target=doc.elementFromPoint(x,y);
                                return {x:x+b.left+f.clientLeft,y:y+b.top+f.clientTop,canvas:target===c,tag:target?.tagName};
                              }
                              const before=hit();dot.scrollIntoView({block:'center',inline:'nearest'});
                              return {before,after:hit()};
                            })
                            """+"("+front+")");
                        Console.WriteLine("OBJ marker hit "+marker!.ToJsonString());
                        var hit=marker["after"]!;
                        That(hit["canvas"]!.GetValue<bool>(),"Axis intercepted touch "+marker);
                        pt=(hit["x"].D(),hit["y"].D(),pt.Scale);
                        await Flush();desk=await Desk();
                        await page.TouchPoints("touchStart",Finger(1,0,0));
                        await page.TouchPoints("touchMove",Finger(1,29,18));await Flush();
                        await page.TouchPoints("touchEnd");await Flush();
                        var rotated=await Pixels(front);await Compass(front,29,18);await Compass(side);
                        That(rotated!=f0&&s0==await Pixels(side)&&desk==await Desk(),"Single touch failed to orbit independently");
                        await page.Click(C("source-front-reset"));That(f0==await Pixels(front),"Touch reset drift");
                        pt=await RigPoint(page,side,160,110);
                        await Pair("touchStart",50);
                        await Pair("touchMove",50,-10,20);await Flush();
                        await page.TouchPoints("touchEnd");await Flush();
                        await Bounds(side,139,1,-10,20);await DefaultAxes();
                        That(f0==await Pixels(front),"Side pan affected front");
                        await page.Click(C("source-side-fit"));That(s0==await Pixels(side),"Side fit failed");
                        pt=await RigPoint(page,side,160,110);
                        await Pair("touchStart",48);await Pair("touchMove",32);await Flush();
                        That(s0!=await Pixels(side),"No pinch at attachment handoff");
                        await page.Fill(C("joint"),"boom");var attached=await Inspection(page);
                        await page.TouchPoints("touchCancel");await Flush();
                        That(attached==await Inspection(page)&&(await page.Eval("!"+raw+".textContent"))!.GetValue<bool>(),"Detached touch interfered with attachment");
                        await page.Fill(C("joint"),"");await SourceImage(summary);
                        That(f0==await Pixels(front)&&s0==await Pixels(side),"Touch leaked on reopen");
                        await DefaultAxes();await CheckDraft();
                        Console.WriteLine("OBJ touch: pinch, translate, release, cancel, F, one-finger orbit, side-only pan, live handoff, unchanged desk and draft.");
                    }finally{await page.TouchMode(false);}
                }
                async Task MouseShortcuts(){
                    var pt=await RigPoint(page,front,160,110);
                    Task Mouse(string type,string button,int buttons,double x=0,double y=0,int alt=0)=>
                        page.MouseButtons("mouse"+type,pt.X+x,pt.Y+y,button,buttons,alt);
                    Task StartZoom()=>Mouse("Pressed","right",2,alt:1);
                    Task Zoom(int dy)=>Mouse("Moved","right",2,14,dy,1);
                    Task EndZoom(int dy)=>Mouse("Released","right",0,14,dy,1);
                    await page.Eval("""
                        (c=>{
                          const w=c.ownerDocument.defaultView;
                          w.sourceMenus=[];
                          c.addEventListener('contextmenu',e=>{if(e.isTrusted)w.sourceMenus.push(e.defaultPrevented)});
                          c.addEventListener('pointerdown',e=>w.sourcePointer=e.pointerId);
                        })
                        """+"("+front+")");
                    await StartZoom();await Zoom(60);await EndZoom(60);
                    await Bounds(front,70,Math.Exp(-.6));
                    var smaller=await Pixels(front);
                    That(smaller!=f0&&s0==await Pixels(side),"Alt-right zoom leaked");
                    await DefaultAxes();
                    await StartZoom();await Zoom(-60);await EndZoom(-60);
                    That(f0==await Pixels(front),"Reverse dolly lost source framing");
                    await StartZoom();await Zoom(40);
                    That(f0!=await Pixels(front),"No dolly before Escape");
                    await page.Escape();await Zoom(52);await EndZoom(52);
                    That(f0==await Pixels(front),"Escape did not abort dolly");
                    await StartZoom();await Zoom(60);
                    That(smaller==await Pixels(front),"Dolly changed before capture loss");
                    await page.Eval(front+".releasePointerCapture("+Inside("window.sourcePointer")+")");
                    await Zoom(68);await EndZoom(68);
                    That(f0==await Pixels(front),"Lost capture left a dolly");
                    await StartZoom();await Zoom(60);
                    That(smaller==await Pixels(front),"Dolly changed before pointercancel");
                    // CDP exposes mouse capture but no direct mouse-cancel command.
                    await page.Eval(Inside("("+Q("[data-part=parts-source-info] [data-plane=front]")+
                        ").dispatchEvent(new PointerEvent('pointercancel',{pointerId:window.sourcePointer,pointerType:'mouse',bubbles:true}))"));
                    await EndZoom(60);
                    That(f0==await Pixels(front),"Cancelled dolly changed the view");
                    await Mouse("Pressed","left",1);
                    await Mouse("Pressed","right",3);
                    await Mouse("Moved","right",3,10*pt.Scale,-12*pt.Scale);
                    await Mouse("Released","right",1,10*pt.Scale,-12*pt.Scale);
                    await Mouse("Moved","left",1,26,4);
                    await Mouse("Released","left",0,26,4);
                    await Bounds(front,70,1,10,-12);
                    await DefaultAxes();
                    That(s0==await Pixels(side),"Chord moved other view");
                    await page.KeyPress("f","KeyF",70);
                    That(f0==await Pixels(front),"F blocked after chord");
                    await Mouse("Pressed","right",2);await Mouse("Released","right",0);
                    string menus=(await page.Eval(Inside("JSON.stringify(window.sourceMenus)"))).S();
                    Console.WriteLine("OBJ context prevention, Alt-right x5, chord, plain "+menus);
                    That(menus=="[true,true,true,true,true,true,false]","Unexpected native context routing "+menus);
                    That(f0==await Pixels(front),"Ordinary context click moved the view");
                    await page.Escape();
                    // Move beyond each clamp, then reverse in the same drag. The
                    // first pixel back should count even outside the small canvas.
                    await StartZoom();await Zoom(200);await Bounds(front,70,.25);
                    await Zoom(140);await EndZoom(140);
                    await Bounds(front,70,.25*Math.Exp(.6));
                    await page.KeyPress("f","KeyF",70);
                    await StartZoom();await Zoom(-300);
                    await Zoom(38);await EndZoom(38);
                    await Bounds(front,70,16*Math.Exp(-3.38));
                    await page.KeyPress("f","KeyF",70);
                    That(f0==await Pixels(front)&&s0==await Pixels(side),"Zoom limits changed framing");
                    Console.WriteLine("OBJ zoom limits: 0.25 and 16 with reversal before release");
                    pt=await RigPoint(page,side,160,110);
                    await StartZoom();await Zoom(60);await EndZoom(60);
                    That(s0!=await Pixels(side)&&f0==await Pixels(front),"Side dolly did not isolate");
                    await DefaultAxes();await page.KeyPress("f","KeyF",70);
                    That(s0==await Pixels(side),"F after side dolly");
                    await CheckDraft();
                    Console.WriteLine("OBJ shortcuts: exp(-0.6) and reverse, Escape, capture loss, synthetic mouse cancel, chord pan, F and separate side.");
                }
                await MouseShortcuts();
                await TouchCamera();
                var center=await RigPoint(page,front,160,110);
                await page.MouseContact(center.X,center.Y,true,modifiers:1);
                await page.MoveHeld(center.X+24*center.Scale,center.Y+15*center.Scale,1);
                await page.MouseContact(center.X+24*center.Scale,center.Y+15*center.Scale,false,modifiers:1);
                await page.Click(C("source-front-fit"));
                var turned=await Pixels(front);
                That(turned!=f0&&s0==await Pixels(side),"Orbit lost at fit or affected side");
                await Bounds(front);await Compass(front,24,15);await Compass(side);
                await page.KeyPress("f","KeyF",70);
                That(await Pixels(front)==turned,"F fit drift");
                center=await RigPoint(page,side,160,110);
                await page.PanAt(center.X,center.Y,51*center.Scale,14*center.Scale,"middle");
                That(s0!=await Pixels(side)&&turned==await Pixels(front),"Pan did not isolate side");
                await Compass(side);await Compass(front,24,15);
                await page.MouseContact(center.X,center.Y,true,modifiers:1);
                await page.MoveHeld(center.X-36*center.Scale,center.Y-25*center.Scale,1);
                await page.MouseContact(center.X-36*center.Scale,center.Y-25*center.Scale,false,modifiers:1);
                await Compass(side,-36,-25);await Compass(front,24,15);
                await page.Click(C("source-side-reset"));
                That(s0==await Pixels(side)&&turned==await Pixels(front),"Side reset leaked");
                center=await RigPoint(page,front,160,110);
                await page.WheelAt(center.X,center.Y,-120);
                await page.Wait(front+".toDataURL()!=="+J(turned),4);await Compass(front,24,15);await Compass(side);
                await page.Click(C("source-front-fit"));
                That(turned==await Pixels(front)&&s0==await Pixels(side),"Fit failed to retain orbit after zoom");
                if((await page.Eval(Inside(field+".row.width.offsetParent!==null&&!documentTab")))!.GetValue<bool>())
                    await page.Click(Inside(field+".row.width"));
                await page.Viewport(1250,860);
                await page.Eval(Inside("new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(()=>done(true))))"));
                var resized=await Bounds(front);await Bounds(side,139);await Compass(front,24,15);await Compass(side);
                That(Math.Abs(width-resized)>1&&turned==await Pixels(front)&&s0==await Pixels(side),"Resize did not preserve independent views");
                center=await RigPoint(page,front,160,110);
                await page.PanAt(center.X,center.Y,-32*center.Scale,10*center.Scale,"middle");
                That(turned!=await Pixels(front),"Resized front did not pan");
                await page.KeyPress("f","KeyF",70);
                That(turned==await Pixels(front)&&s0==await Pixels(side),"F lost orientation after resize");
                await page.MouseContact(center.X,center.Y,true,modifiers:1);
                await page.MoveHeld(center.X+48*center.Scale,center.Y,1);
                That(turned!=await Pixels(front),"Orbit did not start");await Compass(front,72,15);
                await page.Escape();await page.MouseContact(center.X+48*center.Scale,center.Y,false,modifiers:1);
                That(turned==await Pixels(front),"Escape did not restore orbit");await Compass(front,24,15);
                await page.Click(C("source-front-reset"));
                That(f0==await Pixels(front)&&s0==await Pixels(side),"Reset did not recover default projection");await DefaultAxes();
                await page.PanAt(center.X,center.Y,-15*center.Scale,8*center.Scale,"middle");
                That(f0!=await Pixels(front),"No pending camera offset at handoff");
                await CheckDraft();
                await page.Fill(C("joint"),"boom");var paired=await Inspection(page);
                That((await page.Eval("!"+raw+".textContent&&!"+raw+".querySelector('svg')&&!"+C("source-front-fit")) )!.GetValue<bool>(),"Source controls leaked");
                await page.Fill(C("joint"),"");await SourceImage(summary);
                That(f0==await Pixels(front)&&s0==await Pixels(side),"Source reopen drift");await DefaultAxes();
                await page.Fill(C("joint"),"boom");That(paired==await Inspection(page),"Attachment changed with camera");
                await page.Click(C("revert"));await CheckDraft();
                That((await page.Eval(C("mesh")+".value==="+J(asset)+"&&"+C("joint")+".value==='clamp'"))!.GetValue<bool>(),"Draft binding lost");
                Console.WriteLine($"OBJ viewport {width} to {resized} CSS px. Same bitmap after F, fit, Escape, reset and reopen. Original dirty binding and journal intact.");
                pass("Home unbound OBJ independent framing and reset, off-origin geometry, transition and private Part");
            }
            if(recover){
                var empty=(await page.Eval(Inside(field+".saved.value"))).S();
                await page.Fill(C("mesh"),asset);var tetraSide=await SourceImage(summary);
                await page.Fill(C("mesh"),quad);
                That(tetraSide!=await SourceImage("정점 4 · 삼각형 2"),"Same-name OBJ side views conflated");
                await page.Fill(C("mesh"),unsupported);
                await page.Wait(raw+".textContent.includes('확인 실패')&&!"+raw+".querySelector('canvas')");
                var wrong=J(new{id=asset,hash=new string('0',64)});
                That((await page.Eval(Inside("fetch(apiBase+'/api/rig/mesh-info',{method:'POST',headers:{Authorization:'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},body:"+J(wrong)+"}).then(r=>r.status)")))!.GetValue<int>()==409,"Stale managed OBJ hash accepted");
                await page.Eval(Inside("""
                    (()=>{
                      const send=window.fetch;
                      window.fetch=async(url,options)=>{
                        const response=await send(url,options);
                        if(url===apiBase+'/api/rig/mesh-info'){
                          window.fetch=send;
                          await new Promise(resolve=>window.resumeSource=resolve);
                        }
                        return response;
                      };
                    })()
                    """));
                await page.Fill(C("mesh"),quad);await page.Wait(Inside("!!window.resumeSource"));
                await page.Click(C("revert"));
                await page.Fill(C("mesh"),asset);await SourceImage(summary);
                await page.Eval(Inside("window.resumeSource()"));
                That(tetraSide==await SourceImage(summary),"Late source replaced newer selection");
                await page.Click(C("inspect"));
                That(tetraSide==await SourceImage(summary),"Manual source inspection changed geometry");
                await page.Click(C("revert"));
                That((await page.Eval("!"+raw+".textContent&&!"+C("mesh")+".value&&"+C("part")+".options.length===1&&"+
                     Inside("!"+field+".dirty&&"+field+".input.value==="+J(empty)+"&&"+field+".saved.value==="+J(empty))))!.GetValue<bool>()&&
                     (!File.Exists(Path.Combine(store,"confirmed.journal"))||Frames(store).Count==0),"Inspection created a Part or wrote a revision");
                Console.WriteLine("OBJ only r0: twin shared.obj, 4v/4f vs 4v/2f distinct side pixels, unsupported rejected, wrong hash 409, manual match, cancel, zero Parts and commits.");
            }
            for(int i=0;i<2;i++){
                await page.Fill(C("part"),"");await page.Fill(C("name"),"Twin");await page.Fill(C("joint"),"clamp");
                await page.Fill(C("mesh"),asset);await page.Click(C("add"));
                if(recover&&i==0){
                    var draft=(await page.Eval(Inside(field+".input.value"))).S();
                    await page.Fill(C("joint"),"");await page.Fill(C("mesh"),quad);await SourceImage("삼각형 2");
                    await page.Click(C("revert"));
                    That((await page.Eval("!"+raw+".textContent&&"+C("mesh")+".value==="+J(asset)+"&&"+C("joint")+".value==='clamp'&&"+
                         Inside(field+".dirty&&"+field+".input.value==="+J(draft))))!.GetValue<bool>(),"Raw inspection overwrote private Part");
                    Console.WriteLine("OBJ only: cancel preserved dirty first Part byte-for-byte and restored clamp + tetra.");
                }
            }
            if(revisionVisit)await HoldNextPartCommit(page);
            await Save(page,1);initial=(await page.Eval(Inside(field+".saved.value"))).S();
            var change=Parse(initial);
            first=change["parts"]![0]!["id"].S();
            var layer=change["parts"]![0]!["layers"]![0]!;
            key=layer["id"].S();layer["transform"]=expected;
            await page.Fill(C("part"),first);
            if(revisionVisit){
                await page.Wait(Inside("!!window.deliverPartNotice"));
                await page.Click(C("load"));await page.Wait(C("note")+".textContent.includes('레이어에')");
                await page.Fill(C("part"),first);
                await Inspect(page,C("bind"),C("bind-info"),"base › tower › boom › clamp","이동 XYZ (1, 0.2, 0.6)");
                var shown=(await page.Eval(C("bind-info")+".textContent")).S();
                await page.Eval(Inside("window.deliverPartNotice()"));
                await page.Wait(Inside(field+".row.lastEventCursor>=window.partNotice"));
                bool open=(await page.Eval("!"+C("bind-info")+".hidden&&"+C("bind-info")+".textContent==="+J(shown)))!.GetValue<bool>();
                Console.WriteLine($"Same-version Part notice after fresh bind inspection at r1: open={open}");
                That(open,"Same-version notification dismissed the current inspection");
                await page.Click(C("bind"));await page.Wait(C("bind-info")+".hidden");
            }
            if(recover){
                await page.Click(C("load"));await page.Wait(C("note")+".textContent.includes('레이어에')");
                await page.Fill(C("part"),first);
                await Inspect(page,C("bind"),C("bind-info"),clamp,"이동 XYZ (1, 0.2, 0.6)");
                await page.Eval(C("bind-info")+".scrollIntoView({block:'center'})");
                await page.Capture(Path.Combine(tools.Evidence,"rig-bind.png"));
                await page.Eval(C("bind")+".focus()");await page.KeyPress("Escape","Escape",27);
                await page.Wait(C("bind-info")+".hidden");
                await page.Fill(C("joint-search"),"같은");
                await page.Wait(C("joint")+".options.length===3");
                That((await page.Eval("!"+canvas))!.GetValue<bool>(),"Search alone produced a preview");
                await page.Fill(C("joint"),"boom");
                var boomImage=await Inspection(page);
                That((await page.Eval(C("geometry")+".textContent.includes('같은 관절 · boom')"))!.GetValue<bool>(),"Wrong joint preview label");
                await page.Fill(C("joint"),"clamp");
                That(boomImage!=await Inspection(page)&&(await page.Eval(C("geometry")+".textContent.includes('같은 관절 · clamp')"))!.GetValue<bool>(),"Indistinguishable joint previews");
                await page.Fill(C("joint"),"boom");
                That(boomImage==await Inspection(page),"Repeat selection changed the preview");
                await page.Click(C("inspect"));
                That(boomImage==await Inspection(page),"Automatic joint preview and manual inspection differ");
                Console.WriteLine("Twin joint labels: boom and clamp show distinct automatic images, repeat and manual pixels match.");
                // Clear both selections, then make the same pair in either order.
                string sideView=C("geometry")+".querySelector('canvas[data-plane=side]').toDataURL()";
                await page.Fill(C("mesh"),"");await page.Fill(C("joint"),"");
                await page.Fill(C("joint"),"boom");
                That((await page.Eval("!"+canvas))!.GetValue<bool>(),"Joint without OBJ painted a layer");
                var quadFront=await Adjust(page,"mesh",quad,initial,1);
                var quadSide=(await page.Eval(sideView)).S();
                That(quadFront!=boomImage&&(await page.Eval(C("geometry")+".textContent.includes('삼각형 2')"))!.GetValue<bool>(),"Wrong same-name OBJ");
                await page.Fill(C("joint"),"");await page.Fill(C("mesh"),"");await page.Fill(C("mesh"),quad);
                await SourceImage("정점 4 · 삼각형 2");
                That((await page.Eval("!"+canvas))!.GetValue<bool>(),"OBJ without joint painted a layer");
                That(quadFront==await Adjust(page,"joint","boom",initial,1)&&quadSide==(await page.Eval(sideView)).S(),"Pick order changed the two views");
                That((await page.Eval("!"+raw+".textContent"))!.GetValue<bool>(),"Source view survived attachment selection");
                await page.Fill(C("mesh"),unsupported);
                await page.Wait(C("geometry")+".textContent.includes('확인 실패')&&!"+canvas);
                await page.Click(C("replace"));await page.Wait(C("geometry")+".textContent.includes('확인 실패')&&!"+canvas);
                That(boomImage==await Adjust(page,"mesh",asset,initial,1),"Failed OBJ affected valid binding or recovery");
                await page.Fill(C("mesh"),quad);await page.Click(C("revert"));
                That((await page.Eval(C("mesh")+".value==="+J(asset)+"&&"+C("joint")+".value==='clamp'&&!"+canvas))!.GetValue<bool>(),"OBJ cancel lost original");
                That(boomImage==await Adjust(page,"joint","boom",initial,1),"Cancel lost pose");
                Console.WriteLine("Both orders: identical front and side for boom + quad. Same-name tetra differs. Incomplete, unsupported, Apply refusal, recovery and cancel left r1 intact.");
                await Inspect(page,C("bind"),C("bind-info"),boom,"크기 XYZ (2, 0.5, 1.25)");
                await page.Fill(C("joint-search"),"없음");
                await page.Wait(C("bind-info")+".hidden&&!"+canvas+"&&"+C("joint")+".value===''");
                await page.Click(C("bind"));await page.Wait(C("bind-info")+".textContent.includes('선택하세요')");
                await page.Click(C("revert"));
                await page.Wait(C("joint")+".value==='clamp'&&"+C("bind-info")+".hidden");
                That(Frames(store).Count==1&&(await page.Eval(Inside("!"+field+".dirty&&!windows.has("+J(rig)+")")))!.GetValue<bool>(),"Inspection mutated Part or opened Rig");
            }
            for(int n=0;n<3;n++)before[n]=await Sample(page,times[n],1);
            async Task Reject(JsonNode doc){
                await page.Fill(Inside(field+".input"),doc.ToJsonString());await page.Click(Inside(field+".save"));
                await page.Wait(Inside("!"+field+".pending&&"+field+".dirty"));
                That(Frames(store).Count==1&&(await page.Eval(Inside(field+".saved.value"))).S()==initial,"Unsafe save");
                await page.Click(Inside(field+".reset"));await page.Wait(Inside("!"+field+".dirty"));
            }
            if(prior!=null){
                That((await page.Eval(C("transform")+".hidden"))!.GetValue<bool>(),"Old provider offered transform");
                await Reject(change);pass("Pre-transform Mesh pack reads identity and rejects unsupported offsets");return;
            }
            var invalid=change.DeepClone();invalid["parts"]![0]!["layers"]![0]!["transform"]!["scale"]!["z"]=0;await Reject(invalid);
            await page.Fill(C("part"),first);await page.Fill(C("scale-x"),"0");await page.Click(C("replace"));
            await page.Wait(C("geometry")+".textContent.includes('확인 실패')");
            if(!recover&&!revisionVisit){
                await page.Click(C("revert"));await page.Click(C("inspect"));
                var unchanged=await Inspection(page);
                var moved=await Adjust(page,"position-x","1.75",initial,1);
                string sidePixels=C("geometry")+".querySelector('canvas[data-plane=side]').toDataURL()";
                var previousSide=(await page.Eval(sidePixels)).S();
                await Adjust(page,"position-z","2",initial,1);
                That(previousSide!=(await page.Eval(sidePixels)).S(),"Depth did not change side projection");
                That(moved==await Adjust(page,"position-z","0",initial,1),"Returning Z to zero changed front projection");
                var turned=await Adjust(page,"rotation-z","37",initial,1);
                var scaled=await Adjust(page,"scale-y","2.5",initial,1);
                That(new[]{unchanged,moved,turned,scaled}.Distinct().Count()==4,"TRS did not change visible layer pixels");
                await page.Click(C("inspect"));
                That(scaled==await Inspection(page),"Automatic and manual inspection disagree");
                await page.Fill(C("scale-y"),"");
                await page.Wait(C("scale-y")+".getAttribute('aria-invalid')==='true'&&!"+canvas);
                await page.Fill(C("scale-y"),"-1");
                await page.Click(C("replace"));await page.Wait(C("geometry")+".textContent.includes('확인 실패')");
                That(scaled==await Adjust(page,"scale-y","2.5",initial,1),"Correction lost valid values");
                await page.Click(C("identity"));
                That(unchanged==await Inspection(page),"Reset did not preview identity");
                // Hold only the first actual preview response across cancellation.
                await page.Eval(Inside("""
                    (()=>{
                      const send=window.fetch;
                      window.fetch=async(url,options)=>{
                        const response=await send(url,options);
                        if(url===apiBase+'/api/rig/preview'){
                          window.fetch=send;
                          await new Promise(resolve=>window.resumeLayer=resolve);
                        }
                        return response;
                      };
                    })()
                    """));
                await page.Fill(C("position-y"),"4");await page.Wait(Inside("!!window.resumeLayer"));
                await page.Click(C("revert"));
                That((await page.Eval("!"+canvas+"&&"+C("position-y")+".value==='0'"))!.GetValue<bool>(),"Cancel failed");
                await page.Eval(Inside("window.resumeLayer()"));
                That(moved==await Adjust(page,"position-x","1.75",initial,1),"Late response overwrote newer inspection");
                Console.WriteLine("Auto layer TRS: four distinct bitmaps, manual match, invalid/correction, identity, cancel and delayed response, r1 unchanged.");
            }
            await Set(page,"parts");await page.Click(C("inspect"));await page.Wait(C("geometry")+".querySelector('canvas')");
            That((await page.Eval(C("geometry")+".textContent.includes("+J(summary)+")"))!.GetValue<bool>(),"Part source statistics");
            await page.Eval(C("transform")+".scrollIntoView({block:'center'})");await page.Capture(Path.Combine(tools.Evidence,"transform.png"));
            await page.Click(C("revert"));
            That((await page.Eval(C("scale-y")+".value")).S()=="1"&&(await page.Eval(Inside(field+".input.value"))).S()==initial,"Cancel changed layer");
            await Set(page,"parts");await page.Click(C("replace"));await page.Wait(Inside(field+".dirty"));
            applied=(await page.Eval(Inside(field+".input.value"))).S();
            That(JsonNode.DeepEquals(change,Parse(applied))&&JsonNode.DeepEquals(before[1]["attachment"],(await Sample(page,"0.5",1))["attachment"]),"Draft leak");
            await Save(page,2);
            for(int n=0;n<3;n++){var result=await Sample(page,times[n],2);CheckPose(result,before[n]);samples.Add(result);}
            await Open(page,"Motion",rig);
            await page.Fill(K("rig-action"),"Open");
            string view=bone+".rigEditor.views[0]";
            await page.Click(Inside(view+".refresh"));await page.Wait(Inside("!"+view+".busy&&"+view+".value"));
            await page.Fill(Inside(view+".action"),"Open");await page.Fill(Inside(view+".time"),"0.5");
            await page.Wait(Inside("!"+view+".busy&&"+view+".value?.pose.time===0.5"));
            await page.Click(K("track-mesh-load"));
            // Both layer identities and the composite share this target.
            var originalLayer=change["parts"]![1]!["layers"]![0]!["id"].S();
            await page.Wait("(()=>{const ids=[..."+K("track-mesh")+".options].map(o=>o.value);return "+
                J(new[]{"",originalLayer,key,"@all"})+".every(id=>ids.includes(id))})()");
            await page.Click(K("rig-free-toggle"));await page.Fill(K("rig-free-source"),"sample");
            string Photo(string name)=>K(name)+".toDataURL()";
            async Task Show(int plane,string layerId,JsonNode vertices){
                var v=bone+".rigEditor.views["+plane+"]";
                if((await page.Eval(K("track-mesh")+".value")).S()!=layerId)await page.Fill(K("track-mesh"),layerId);
                await page.Wait(Inside("!"+v+".busy&&"+v+".value?.motionMesh?.layer==="+J(layerId)+"&&"+v+".value.pose.time===0.5"));
                That(JsonNode.DeepEquals(vertices,await page.Eval(Inside(v+".value.motionAttachment.vertices"))),"Motion geometry differs from assembly");
            }
            await Show(0,originalLayer,Original(samples[1]));
            That((await page.Eval(K("track-mesh-info")+".textContent")).S()==summary,"Wrong layer statistics");
            var front=(await page.Eval(Photo("track-projection"))).S();var wire=(await page.Eval(Photo("rig-free"))).S();
            await Show(0,key,Layer(samples[1]));
            var projected=(await page.Eval(Photo("track-projection"))).S();
            That(front!=projected&&wire!=(await page.Eval(Photo("rig-free"))).S(),"Missing front/free layer change");
            // Keep the Rig key in the user's editor separate from the
            // sampled Open pose. The two cameras must never share a lens.
            string state=bone+".rigEditor",lenses=state+".cameras.track",camera=state+".free.camera";
            async Task<string> Data(string expr)=>(await page.Eval(Inside("JSON.stringify("+expr+")"))).S();
            async Task<string> Bitmap(string name)=>(await page.Eval(Photo(name))).S();
            async Task Joint(string joint){
                await page.Fill(K("rig-joint"),joint);
                await page.Wait(Inside(state+".selection.joint==="+J(joint)));
            }
            async Task CheckLens(string plane,string scope,bool free=false){
                var data=await page.Eval(Inside(free?camera:lenses+"."+plane+".fit"));
                var points=samples[1]["pose"]!["joints"]!.AsArray().Where(j=>scope switch{
                    "all"=>true,"boom"=>j!["id"].S() is "boom" or "clamp",_=>j!["id"].S()==scope
                }).Select(j=>j!["worldPosition"]!.AsArray().Select(x=>x.D()).ToArray()).ToList();
                if(scope!="counterweight")points.AddRange(Layer(samples[1]).AsArray().Select(j=>j!.AsArray().Select(x=>x.D()).ToArray()));
                double Mid(int axis)=>(points.Min(p=>p[axis])+points.Max(p=>p[axis]))/2;
                if(free){
                    for(int i=0;i<3;i++)That(Math.Abs(data!["target"]![i].D()-Mid(i))<1e-7,"Wrong 3D target "+data);
                    double yaw=data!["yaw"].D(),pitch=data["pitch"].D(),s=Math.Sin(yaw),c=Math.Cos(yaw),u=Math.Sin(pitch),v=Math.Cos(pitch);
                    foreach(var pt in points){
                        double x=pt[0]-Mid(0),y=pt[1]-Mid(1),z=pt[2]-Mid(2),depth=data["distance"].D()-(s*v*x+u*y+c*v*z);
                        double h=depth*Math.Tan(21*Math.PI/180);
                        That(depth>=data["near"].D()&&Math.Abs(c*x-s*z)<1.5*h&&Math.Abs(-s*u*x+v*y-c*u*z)<h,"Cropped perspective");
                    }
                }else{
                    int axis=plane=="front"?0:2;
                    double k=data!["scale"].D(),left=data["left"].D(),top=data["top"].D();
                    That(Math.Abs(left+Mid(axis)*k-112)<1e-7&&Math.Abs(top-Mid(1)*k-74)<1e-7,"Wrong "+plane+" center "+data);
                    foreach(var pt in points)That(Math.Abs(left+pt[axis]*k-112)<=91.00001&&Math.Abs(top-pt[1]*k-74)<=53.00001,"Clipped "+plane);
                }
                Console.WriteLine($"Lens {(free?"free":plane)} {scope}: {points.Count} points {data!.ToJsonString()}");
            }
            await Joint("boom");
            string cameraBefore=await Data(camera);
            var autoFront=await Bitmap("track-projection");
            await page.Click(K("track-fit"));await CheckLens("front","all");
            That(autoFront==await Bitmap("track-projection"),"Whole frame and automatic lens disagree");
            await page.KeyPress("f","KeyF",70);await CheckLens("front","boom");
            var frontLens=await Data(lenses+".front");
            var branchFront=await Bitmap("track-projection");
            That(branchFront!=autoFront&&cameraBefore==await Data(camera),"Branch ignored or changed perspective");
            await Joint("counterweight");await page.Click(K("track-focus"));await CheckLens("front","counterweight");
            await page.Click(K("rig-free-focus"));await CheckLens("","counterweight",true);
            await Joint("boom");await page.Click(K("track-focus"));
            That(frontLens==await Data(lenses+".front")&&branchFront==await Bitmap("track-projection"),"Repeated focus drift");
            await page.Click(K("rig-free-reset"));await CheckLens("","all",true);
            var initialFree=await Data(camera);var center=await RigPoint(page,K("rig-free"),240,160);
            await page.MouseContact(center.X,center.Y,true,modifiers:1);
            await page.MoveHeld(center.X+83*center.Scale,center.Y+27*center.Scale,1);
            await page.MouseContact(center.X+83*center.Scale,center.Y+27*center.Scale,false,modifiers:1);
            var orbit=await Data(camera+".yaw");
            That(orbit!=Parse(initialFree)["yaw"]!.ToJsonString(),"Orbit did not change");
            await page.KeyPress("f","KeyF",70);await CheckLens("","boom",true);
            await page.Click(K("rig-free-fit"));await CheckLens("","all",true);
            That(orbit==await Data(camera+".yaw")&&branchFront==await Bitmap("track-projection"),"Fit changed orbit or front");
            await page.Click(K("rig-free-reset"));
            That(initialFree==await Data(camera),"3D reset did not restore defaults");
            await page.Click(K("rig-free-focus"));
            var focusedFree=await Data(camera);
            await page.Eval(K("rig-free")+".scrollIntoView({block:'center'})");await page.Capture(Path.Combine(tools.Evidence,"layer-free.png"));
            await page.Fill(K("track-plane"),"side");await page.Click(K("track-load"));
            await page.Wait(Inside(bone+".rigEditor.views[1].value!=null"));
            await page.Fill(K("track-time"),"0.5");
            await page.Wait(Inside(bone+".rigEditor.views.every(v=>v.value?.pose?.time===0.5&&!v.busy)"));
            await Show(1,key,Layer(samples[1]));
            That(projected!=(await page.Eval(Photo("track-projection"))).S(),"Side view unchanged");
            await page.Click(K("track-fit"));await CheckLens("side","all");
            var autoSide=await Bitmap("track-projection");
            await page.Click(K("track-focus"));await CheckLens("side","boom");
            var branchSide=await Bitmap("track-projection");
            That(autoSide!=branchSide&&frontLens==await Data(lenses+".front")&&focusedFree==await Data(camera),"Side lens leaked");
            await page.Fill(K("track-plane"),"front");
            That(branchFront==await Bitmap("track-projection"),"Wrong front on return");
            await page.Click(K("track-reset"));
            That(autoFront==await Bitmap("track-projection"),"Reset failed");
            await page.Fill(K("track-plane"),"side");
            That(branchSide==await Bitmap("track-projection"),"Side changed after front reset");
            var origin=await Data(state+".selection");
            await page.Click(K("track-inspect"));await page.Wait(K("motion-return")+".isConnected");
            await page.Click(K("track-reset"));await page.Click(K("rig-free-reset"));
            await page.Click(K("motion-return"));
            await page.Wait(Inside("!"+state+".views[1].busy&&"+state+".views[1].value?.pose.time===.5"));
            That(origin==await Data(state+".selection")&&branchSide==await Bitmap("track-projection")&&focusedFree==await Data(camera),"Source return lost view or selected key");
            await page.Eval(K("track-projection")+".scrollIntoView({block:'center'})");await page.Capture(Path.Combine(tools.Evidence,"branch-side.png"));
            // A Part visit has its own return route. Check real endpoint
            // samples and view state, not just the number in the time input.
            await page.Fill(K("rig-mode"),"key");await Joint("boom");
            await page.Fill(K("rig-translation-2"),"3.25");await page.Wait(Inside(bone+".dirty"));
            string docs="["+field+".input.value,"+field+".saved.value,"+bone+".input.value,"+bone+".saved.value]";
            string visitDraft=await Data(docs);
            if(revisionVisit){
                string side=state+".views[1]";
                await page.Fill(K("track-time"),"2");
                await page.Wait(Inside(state+".views.every(x=>!x.busy&&x.value?.pose.time===2&&x.value.keyPose==='ClosedAgain')"));
                await page.Click(K("track-focus"));await page.Click(K("rig-free-focus"));
                var fit=await Data(lenses+".side.fit");
                var freeCamera=await Data(camera);
                var oldPose=await Data(side+".value.pose");
                var oldImage=await Bitmap("track-projection");
                var oldMesh=await Data(side+".value.motionAttachment.vertices");
                string rigSnapshot="["+bone+".input.value,"+bone+".saved.value,"+state+".selection]";
                var local=await Data(rigSnapshot);
                await page.Click(K("track-mesh-edit"));await page.Wait(C("motion-return")+".hidden===false");
                That((await page.Eval(C("part")+".value==="+J(first)+"&&"+C("layer")+".value==="+J(key)))!.GetValue<bool>(),"Wrong twin selected");

                // Keep the independent Rig draft. Exercise the normal rebuttal
                // before allowing the other editor to commit the same layer.
                // Mesh is owner-only. Use the same disposable local Home in
                // two isolated browser contexts, never grant it to a guest.
                await using var artist=await Home(host);
                await Open(artist,"Mesh",id);
                That((await artist.Eval(Inside("session"))).S()!=(await page.Eval(Inside("session"))).S(),"Expected separate sessions");
                await artist.Fill(C("part"),first);await artist.Wait(C("layer")+".value==="+J(key));
                var clampPicture=await Adjust(page,"position-x","-3.5",applied,2);
                var pendingPicture=await Adjust(page,"joint","boom",applied,2);
                That(pendingPicture!=clampPicture&&(await page.Eval(C("position-x")+".value")).S()=="-3.5","Selecting boom lost the offset");
                await page.Click(C("inspect"));
                That(pendingPicture==await Inspection(page),"Transformed joint preview mismatch");
                var localQuad=await Adjust(page,"mesh",quad,applied,2);
                That(localQuad!=pendingPicture&&(await page.Eval(C("position-x")+".value")).S()=="-3.5","Changing OBJ lost transform or picture");
                await page.Click(C("inspect"));
                That(JsonNode.DeepEquals(samples[1]["attachment"],(await Sample(artist,"0.5",2))["attachment"])&&
                     (await artist.Eval(C("mesh")+".value")).S()==asset&&localQuad==await Inspection(page)&&local==await Data(rigSnapshot),
                     "Private OBJ inspection crossed sessions or changed the Rig draft");
                await page.Click(C("revert"));
                That((await page.Eval("!"+canvas+"&&"+C("joint")+".value==='clamp'&&"+C("position-x")+".value==='7.25'"))!.GetValue<bool>(),"Joint cancel changed layer");
                Console.WriteLine("Separate Home session sees r2 clamp + tetra while local boom + quad with X=-3.5 and Rig draft remain private. Cancel restores clamp X=7.25.");
                await artist.Fill(C("position-z"),"6.25");await artist.Click(C("replace"));await artist.Wait(Inside(field+".dirty"));
                var incoming=(await artist.Eval(Inside(field+".input.value"))).S();
                await page.Click(C("identity"));await page.Click(C("replace"));await page.Wait(Inside(field+".dirty"));
                await artist.Click(Inside(field+".save"));
                await page.Wait(Inside(field+".incoming?.needsDecision"));
                await page.Click(Inside(field+".deny"));
                await artist.Wait(Inside("!"+field+".pending&&"+field+".dirty"));await page.Wait(Inside("!"+field+".incoming"));
                That((await artist.Eval(Inside(field+".input.value"))).S()==incoming&&
                    (await page.Eval(Inside(field+".input.value"))).S()==initial&&
                    visitDraft!=await Data(docs)&&local==await Data(rigSnapshot)&&Frames(store).Count==2,"Rebuttal changed drafts or revision");
                Console.WriteLine("Twin layer conflict rejected at r2. Both Part drafts and independent Rig draft retained.");
                await page.Click(Inside(field+".reset"));await page.Wait(Inside("!"+field+".dirty"));
                await page.Fill(Inside(side+".time"),"0.5");await page.Wait(Inside("!"+side+".busy&&"+side+".value.pose.time===0.5"));
                await Joint("counterweight");await page.Click(K("track-reset"));await page.Click(K("rig-free-reset"));
                await Inspect(page,C("bind"),C("bind-info"),"base › tower › boom › clamp","이동 XYZ (1, 0.2, 0.6)");
                await artist.Click(Inside(field+".save"));await artist.Wait(Inside("!"+field+".pending&&!"+field+".dirty"));
                await page.Wait(Inside(field+".saved.value==="+J(incoming)));
                That(Frames(store).Count==3,"Unexpected revision after peer save");
                That((await page.Eval(C("bind-info")+".hidden"))!.GetValue<bool>(),"Old inspection survived a new Part revision");
                var changed=await Sample(page,"2",3);
                That(!JsonNode.DeepEquals(Layer(changed),Parse(oldMesh)),"Expected new geometry");
                await page.Click(C("motion-return"));await page.Wait(C("motion-return")+".hidden");
                await page.Wait(Inside("!"+side+".busy&&!"+side+".queued"));
                bool fresh=JsonNode.DeepEquals(Layer(changed),await page.Eval(Inside(side+".value.motionAttachment.vertices")))&&
                    (await page.Eval(Inside(side+".value.motionMesh.layer==="+J(key)+"&&"+side+".value.motionMesh.partVersion==="+field+".saved.version&&"+side+".value.revision===3")))!.GetValue<bool>();
                bool sameKey=oldPose==await Data(side+".value.pose")&&(await page.Eval(Inside(side+".value.keyPose==='ClosedAgain'")))!.GetValue<bool>();
                bool sameSelection=local==await Data(rigSnapshot)&&(await page.Eval(K("track-mesh")+".value==="+J(key)+"&&"+K("track-plane")+".value==='side'"))!.GetValue<bool>();
                bool sameFit=fit==await Data(lenses+".side?.fit??null")&&
                    (await page.Eval(Inside(lenses+".side.key===JSON.stringify(["+side+".value.rigVersion,"+J(key)+","+field+".saved.version])")))!.GetValue<bool>();
                bool sameFree=freeCamera==await Data(camera);
                bool repainted=oldImage!=await Bitmap("track-projection");
                Console.WriteLine($"Mesh peer r2 -> r3 fresh={fresh} pose={sameKey} draft+selection={sameSelection} lens={sameFit} free={sameFree} repainted={repainted} before={fit} after={await Data(lenses+".side?.fit??null")}");
                That(fresh&&sameKey&&sameSelection&&sameFit&&sameFree&&repainted,"Peer return changed geometry, endpoint, camera, selection or draft");
                That(Frames(store).Count==3&&File.ReadAllBytes(fileName).SequenceEqual(originalBytes),"Visit wrote project or OBJ");
                Same(source,original);
                // Same label, OBJ and joint, but a different Part and layer.
                await page.Click(K("track-mesh-edit"));await page.Wait(C("motion-return")+".hidden===false");
                await page.Wait(C("part")+".value==="+J(first)+"&&"+C("layer")+".value==="+J(key));
                await Joint("counterweight");
                var held=await Data(rigSnapshot);
                await artist.Fill(C("part"),first);await artist.Wait(C("layer")+".value==="+J(key));
                await artist.Click(C("remove"));await artist.Wait(Inside(field+".dirty"));
                var removed=(await artist.Eval(Inside(field+".input.value"))).S();
                var remaining=Parse(removed)["parts"]!.AsArray();
                That(remaining.Count==1&&JsonNode.DeepEquals(remaining[0],Parse(initial)["parts"]![1])&&
                    remaining[0]!["name"].S()=="Twin"&&remaining[0]!["id"].S()!=first,"Wrong Twin removed");
                await Save(artist,4);
                await page.Wait(Inside(field+".saved.value==="+J(removed)));
                await page.Click(C("motion-return"));
                await page.Wait(C("note")+".textContent.includes('원래 동작 또는 레이어가 변경')");
                That((await page.Eval("!"+C("motion-return")+".hidden&&!"+C("motion-return")+".disabled&&"+
                     C("part")+".value===''&&"+C("layer")+".value===''&&"+K("track-mesh")+".value===''&&"+K("track-mesh")+".disabled"))!.GetValue<bool>()&&
                     held==await Data(rigSnapshot)&&Frames(store).Count==4,"Jumped to the surviving Twin or changed the draft");
                That(File.ReadAllBytes(fileName).SequenceEqual(originalBytes),"Removal changed OBJ");
                Same(source,original);
                Console.WriteLine("r4 original Part removed by peer. Twin intact. Return refused, empty Part/layer/picker, held selection and Rig draft, no extra journal.");
                pass("Home peer Part save and removal during visit, exact new layer at final pose, same-name protection, conflict veto, isolated Rig draft");
                return;
            }
            bool returns=true;
            foreach(var (i,repeat,away,look) in new[]{(1,true,false,false),(0,false,true,false),(1,true,true,false),(0,true,true,true)}){
                string dir=i==0?"front":"side",v=state+".views["+i+"]",other=state+".views["+(1-i)+"]";
                await page.Fill(K("track-plane"),dir);
                await page.Wait(Inside(state+".views.every(x=>!x.busy)"));
                foreach(var toggle in new[]{K("track-repeat"),Inside(v+".loop")})
                    if((await page.Eval(toggle+".checked"))!.GetValue<bool>()!=repeat)await page.Click(toggle);
                await page.Wait(Inside("!"+v+".busy"));
                await page.Fill(K("track-time"),"2");
                await page.Wait(Inside(state+".views.every(x=>!x.busy&&x.value?.pose?.time===2&&x.value.keyPose==='ClosedAgain'&&x.value.motionMesh?.layer==="+J(key)+")"));
                await page.Click(K("track-focus"));await page.Click(K("rig-free-focus"));
                var selection=await Data(state+".selection");
                var lens=await Data(lenses+"."+dir);var orbitView=await Data(camera);
                var frame=await Data("["+v+".value.pose,"+v+".value.motionAttachment]");
                var comparison=await Data("["+other+".serial,"+other+".value.pose]");
                var image=await Bitmap("track-projection");var freeImage=await Bitmap("rig-free");
                await page.Click(K("track-mesh-edit"));await page.Wait(C("motion-return")+".hidden===false");
                That((await page.Eval(C("part")+".value==="+J(first)+"&&"+C("layer")+".value==="+J(key)+"&&"+C("joint")+".value==='clamp'"))!.GetValue<bool>(),"Wrong twin layer");
                if(away){
                    await page.Fill(Inside(v+".time"),"0.5");
                    await page.Wait(Inside("!"+v+".busy&&"+v+".value.pose.time===0.5"));
                }
                if(look){
                    await page.Click(F("[data-tree-joint=counterweight]"));
                    await page.Click(K("track-reset"));await page.Click(K("rig-free-reset"));
                    That(selection!=await Data(state+".selection")&&lens!=await Data(lenses+"."+dir+"??null")&&orbitView!=await Data(camera),"Visit did not change view");
                }
                await page.Click(C("motion-return"));await page.Wait(C("motion-return")+".hidden");
                await page.Wait(Inside("!"+v+".busy&&!"+v+".queued"));
                var result=await Data("["+v+".time.value,"+v+".value.pose.time,"+v+".value.keyPose,"+v+".loop.checked]");
                bool sameFrame=frame==await Data("["+v+".value.pose,"+v+".value.motionAttachment]");
                bool sameSelection=selection==await Data(state+".selection");
                bool sameLens=lens==await Data(lenses+"."+dir+"??null"),sameOrbit=orbitView==await Data(camera);
                bool pixels=image==await Bitmap("track-projection")&&freeImage==await Bitmap("rig-free");
                Console.WriteLine($"Mesh return {dir} repeat={repeat} seek={away} look={look} {result} pose+mesh={sameFrame} selection={sameSelection} lens={sameLens} free={sameOrbit} pixels={pixels}");
                That(Frames(store).Count==2&&visitDraft==await Data(docs)&&comparison==await Data("["+other+".serial,"+other+".value.pose]"),"Visit changed journal, documents or comparison");
                That((await page.Eval(K("track-mesh")+".value==="+J(key)+"&&"+K("track-plane")+".value==="+J(dir)+"&&"+K("track-repeat")+".checked==="+J(repeat)+"&&"+Inside(v+".loop.checked==="+J(repeat))))!.GetValue<bool>(),"Wrong layer, direction or repeat");
                returns &= sameFrame&&sameSelection&&sameLens&&sameOrbit&&pixels&&
                    (await page.Eval(K("track-time")+".valueAsNumber===2&&"+Inside(v+".time.valueAsNumber===2&&"+v+".value.keyPose==='ClosedAgain'")))!.GetValue<bool>();
            }
            That(returns,"Part return lost endpoint, selection or camera");
            await page.Fill(K("track-plane"),"side");await page.Fill(K("track-time"),"0.5");
            await page.Wait(Inside(state+".views.every(x=>!x.busy&&x.value?.pose.time===0.5)"));
            await page.Click(K("track-focus"));await page.Click(K("rig-free-focus"));
            await page.Click(K("track-mesh-edit"));await page.Wait(C("motion-return")+".hidden===false");
            await page.Click(C("identity"));await page.Click(C("replace"));await page.Wait(Inside(field+".dirty"));
            That((await page.Eval(Inside(field+".input.value"))).S()==initial,"Reset lost references");
            await page.Click(C("motion-return"));await page.Wait(C("motion-return")+".hidden");
            That(Frames(store).Count==2,"Private identity reset persisted");
            await page.Wait(Inside("!"+state+".views[1].busy&&"+state+".views[1].value?.pose.time===.5"));
            That(branchSide==await Bitmap("track-projection")&&focusedFree==await Data(camera),"Part return lost committed view");
            await page.Fill(K("rig-mode"),"key");await Joint("boom");
            await page.Fill(K("rig-translation-2"),"3.25");
            await page.Wait(Inside(bone+".dirty"));
            var pending=await Data("["+field+".input.value,"+bone+".input.value,"+state+".selection]");
            await page.Click(K("track-fit"));await page.Click(K("track-focus"));await CheckLens("side","boom");
            await page.Click(K("rig-free-focus"));await CheckLens("","boom",true);
            That(pending==await Data("["+field+".input.value,"+bone+".input.value,"+state+".selection]")&&Frames(store).Count==2,"Pose or attachment draft changed");
            await page.Wait(Inside(view+".mesh&&!"+view+".busy"));
            await page.Click(Inside(view+".view.querySelector('details summary')"));
            await page.Click(K("mesh-load"));await page.Wait(K("mesh-asset")+".options.length==="+options);
            await page.Fill(K("mesh-asset"),asset);await page.Fill(K("mesh-joint"),"clamp");
            if(recover){
                await page.Fill(K("mesh-joint"),"boom");
                await Inspect(page,K("mesh-bind"),K("mesh-bind-info"),boom,"이동 XYZ (1, 0, 0)");
                await page.Fill(K("mesh-joint"),"clamp");
                await page.Wait(K("mesh-bind-info")+".hidden");
                That((await page.Eval(Inside("(()=>{const joints=JSON.parse("+bone+".saved.value).joints;const invalid=edit=>{const copy=structuredClone(joints);edit(copy);try{rigMatrices(copy,null,null,null);return false}catch{return true}};return invalid(a=>a[1].parent='clamp')&&invalid(a=>a[1].parent='missing')&&invalid(a=>a[1].id=a[0].id)})()")))!.GetValue<bool>(),"Bind hierarchy guard");
                Console.WriteLine("Bind matrix rejected detached fixture copies with cycle / missing parent / duplicate ID");
            }
            await Set(page,"mesh");await page.Click(Inside(view+".refresh"));
            await page.Wait(Inside(view+".value?.attachment&&!"+view+".busy"));
            That(JsonNode.DeepEquals(await page.Eval(Inside(view+".value.attachment.vertices")),Layer(samples[1])),"Transient mesh offset differs");
            That((await page.Eval(K("mesh-info")+".textContent")).S()==summary,"OBJ source counts");
            await page.Click(K("mesh-fit"));
            var meshImage=await Data(view+".canvas.toDataURL()");
            await page.KeyPress("f","KeyF",70);
            That(meshImage!=await Data(view+".canvas.toDataURL()"),"Standalone OBJ ignored focus");
            await page.Click(K("mesh-reset"));
            That(meshImage==await Data(view+".canvas.toDataURL()")&&pending==await Data("["+field+".input.value,"+bone+".input.value,"+state+".selection]"),"Standalone camera changed document");
            var stale=Inside("(async()=>{const v="+view+";try{await call('/api/rig/preview',{id:"+J(rig)+",time:.5,action:'Open',plane:'front',loop:false,mesh:{...v.mesh.request(),partVersion:-1}});return false}catch(e){return e.message.includes('OBJ')}})()");
            That((await page.Eval(stale))!.GetValue<bool>(),"Stale transformed layer preview allowed");
            await page.Click(K("mesh-identity"));await page.Click(Inside(view+".refresh"));
            await page.Wait(Inside(view+".value?.attachment&&!"+view+".busy"));
            That(JsonNode.DeepEquals(await page.Eval(Inside(view+".value.attachment.vertices")),Original(samples[1]))&&
                (await page.Eval(Inside(field+".saved.value"))).S()==applied&&Frames(store).Count==2,"Transient reset touched saved Part");
            That(pending==await Data("["+field+".input.value,"+bone+".input.value,"+state+".selection]"),"Mesh reset altered drafts");
            Console.WriteLine("Independent transient Mesh TRS and reset matched corresponding two layers. Stale version refused.");
            if(recover){
                await page.Fill(K("mesh-asset"),quad);
                That((await page.Eval(K("mesh-info")+".textContent")).S()=="","Old counts survived source change");
                await page.Click(Inside(view+".refresh"));
                await page.Wait(Inside(view+".value?.attachment&&!"+view+".busy"));
                var stats=(await page.Eval(K("mesh-info")+".textContent")).S();
                That(stats=="정점 4 · 삼각형 2 · OBJ 내장 뼈대 정보 없음","Wrong second source counts "+stats);
                await page.Eval(K("mesh-info")+".scrollIntoView({block:'center'})");
                await page.Capture(Path.Combine(tools.Evidence,"model-info.png"));
                await page.Fill(K("mesh-asset"),unsupported);await page.Click(Inside(view+".refresh"));
                await page.Wait(Inside(view+".label.textContent.includes('OBJ')&&!"+view+".busy"));
                That((await page.Eval(K("mesh-info")+".textContent")).S()==""&&pending==await Data("["+field+".input.value,"+bone+".input.value,"+state+".selection]"),"Invalid source left counts or changed drafts");
                Console.WriteLine("OBJ receipts "+summary+" / "+stats+" / unsupported empty");
                poseDraft=(await page.Eval(Inside(bone+".input.value"))).S();
                await page.Wait(Inside("privateSave?.Safe()&&privateSave.entries.size===2"));
                await page.Click(Q("#project-checkpoint-close"));await page.Wait("!editors.has('assembly')");
                That(Frames(store).Count==2,"Checkpoint saved a draft");
            }
        }
        Directory.Move(source,source+"-offline");
        // Same browser profile, project and origin across real host processes.
        // In contrast the approved Run case below reconnects with an empty profile.
        if(recover){
            string rigDoc=bone.Replace("windows.get","documents.get"),meshDoc=field.Replace("windows.get","documents.get");
            string samePose=rigDoc+"?.dirty&&"+rigDoc+".input.value==="+J(poseDraft);
            await using var host=await StartHome(config,port);
            await using var p=await Home(host);
            await p.Wait(Inside("privateSave?.key&&!restoringDrafts"));
            await p.Wait(Inside("privateSave.entries.size===2&&dirtyObjects.size===2"));
            await p.Wait(Inside(samePose+"&&"+meshDoc+"?.dirty&&"+meshDoc+".input.value==="+J(initial)));
            await Open(p,"Mesh",id);
            await p.Click(C("undo"));
            await p.Wait(C("note")+".textContent.includes('진행 중인 초안')");
            That((await p.Eval(Inside(samePose+"&&"+field+".input.value==="+J(initial)+"&&privateSave.entries.size===2")))!.GetValue<bool>()&&Frames(store).Count==2,"Dirty undo overwrote checkpoint");
            Console.WriteLine("Both restored, dirty Part Undo protected. Explicit Part save next.");
            await Save(p,3);
            That(JsonNode.DeepEquals(before[1]["attachment"],(await Sample(p,"0.5",3))["attachment"]),"Restored Part geometry differs");
            await p.Wait(Inside(samePose+"&&privateSave.entries.size===1"));
            await p.Click(C("undo"));await p.Wait(Inside(field+".dirty"));
            That((await p.Eval(Inside(field+".input.value"))).S()==applied&&Frames(store).Count==3,"Wrong Part inverse");
            await HoldNextPartCommit(p);
            await Save(p,4);
            await p.Wait(Inside("!!window.deliverPartNotice"));
            That(JsonNode.DeepEquals(samples[1]["attachment"],(await Sample(p,"0.5",4))["attachment"]),"Inverse geometry differs");
            await p.Wait(Inside(samePose+"&&privateSave.entries.size===1"));
            await p.Fill(C("part"),first);await p.Click(C("bind"));
            await p.Wait(C("bind-info")+".textContent.includes('최신 목록')");
            await p.Eval(Inside("""
                (f=>{
                  const box=document.querySelector('[data-part=parts-bind-info]'),clear=box.replaceChildren;
                  window.partEvents=[];
                  box.replaceChildren=function(...args){
                    window.partEvents.push(['clear',f.saved.version,new Error().stack.split('\n').slice(1,8).map(s=>s.split(' (')[0].split('http')[0])]);
                    return clear.apply(this,args);
                  };
                  const bind=f.rigEditor.parts.bind,invalidate=bind.invalidate;
                  bind.invalidate=(id,v)=>{window.partEvents.push([id,v,f.saved.version]);return invalidate(id,v)};
                  window.deliverPartNotice();
                })
                """+"("+field+")"));
            await p.Wait(Inside(field+".row.lastEventCursor>=window.partNotice"));
            var kept=(await p.Eval("!"+C("bind-info")+".hidden&&"+C("bind-info")+".textContent.includes('최신 목록')"))!.GetValue<bool>();
            Console.WriteLine($"Late r4 notice after stale-list warning: retained={kept}");
            Console.WriteLine("Part notification trace "+(await p.Eval(Inside("window.partEvents")))!.ToJsonString());
            That(kept,"Same-version notification dismissed the refresh warning");
            await p.Click(C("load"));await p.Wait(C("note")+".textContent.includes('레이어에')");
            await p.Fill(C("part"),first);
            await Inspect(p,C("bind"),C("bind-info"),clamp,"이동 XYZ (1, 0.2, 0.6)");
            That(Frames(store).Count==4,"Bind revision refresh wrote project");
            await Open(p,"Motion",rig);
            That((await p.Eval(Inside(samePose+"&&"+field+".saved.value==="+J(applied))))!.GetValue<bool>(),"Pose or Part lost after Undo Save");
            Same(source+"-offline",original);
            That(File.ReadAllBytes(fileName).SequenceEqual(originalBytes),"OBJ changed");
            pass("Home host restart with both Part and Rig checkpoints, dirty guard, explicit save and inverse, unchanged pose");
            return;
        }
        await using(var host=await StartHome(config))
        {
            string job;JsonNode approval;
            await using(var page=await Home(host)){
                await Open(page,"Mesh",id);await page.Fill(C("part"),first);
                That((await page.Eval(Inside(field+".saved.value"))).S()==applied&&(await page.Eval(C("scale-y")+".value")).S()=="3","Lost transform on reboot");
                CheckPose(await Sample(page,"0.5",2),before[1]);
                var originalJoint=await Adjust(page,"position-x","-9",applied,2);
                var alternateJoint=await Adjust(page,"joint","boom",applied,2);
                That(originalJoint!=alternateJoint,"Preview did not switch from clamp to boom");
                That(alternateJoint!=await Adjust(page,"mesh",quad,applied,2),"Preview did not switch OBJ");
                Console.WriteLine("Reopened r2: unsaved boom + quad with X=-9 visible only in layer inspection before Run.");
                await page.Click(Q("#include-resources"));await page.Click(Q("#run"));
                await page.Wait(editor+".jobs.some(j=>j.state==='awaiting-approval'||j.state==='failed')",120);
                if(!(await page.Eval(editor+".jobs.some(j=>j.state==='awaiting-approval')"))!.GetValue<bool>())
                    throw new InvalidOperationException("Preapproval failure "+await page.Eval(editor+".jobs.map(j=>j.message)"));
                job=(await page.Eval(editor+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
                approval=await host.Review(job);
                That(approval["revision"].I()==2&&approval["resourceRevision"].I()==2,"Wrong approval scope");
            }
            await host.Command("approve "+job+" "+approval["approval"].S());
            for(int i=0;i<1800&&host.Results==0&&host.FailureReason(job)=="";i++)await Task.Delay(100);
            That(host.Results==1,"Run failed "+host.FailureReason(job));
            string artifact=await host.Artifact(job);
            var output=Parse(File.ReadAllText(Path.Combine(artifact,"reconstruction-receipt.json")))["stdout"].S();
            var results=output.Split('\n').Where(line=>line.StartsWith("LAYER ")).Select(line=>Parse(line[6..])).ToArray();
            That(results.Length==3&&results.Zip(samples).All(pair=>JsonNode.DeepEquals(pair.First,pair.Second["attachment"])),"Runtime and editor differ");
            Console.WriteLine("r2 approved standalone Run exact 3 samples. Front/side and free camera use transformed 0.5 s layer.");
            await using var p=await Home(host);
            await Open(p,"Mesh",id);await p.Click(C("undo"));await p.Wait(Inside(field+".dirty"));
            That((await p.Eval(Inside(field+".input.value"))).S()==initial&&Frames(store).Count==2,"Inverse not exact");
            await Save(p,3);That(JsonNode.DeepEquals(before[1]["attachment"],(await Sample(p,"0.5",3))["attachment"]),"Undo geometry mismatch");
        }
        Same(source+"-offline",original);
        That(File.ReadAllBytes(fileName).SequenceEqual(originalBytes)&&Frames(store).Count==3,"Source bytes or journal changed");
        pass("Home branch focus, return, reset, rigid layer TRS, shared BOM OBJ, cancel, exact world matrices, private reset, offline replay, approved Run and Undo");
    }
}
