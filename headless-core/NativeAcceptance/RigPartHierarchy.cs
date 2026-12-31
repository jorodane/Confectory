using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    // Coordinates below are in projection pixels, not CSS or top-level viewport pixels.
    static async Task<(double X,double Y,double Scale)> RigPoint(Page p,string canvas,double x,double y)
    {
        var pt=await p.Eval("((c,u,v)=>{c.scrollIntoView({block:'center',inline:'nearest'});"+
            "const r=c.getBoundingClientRect(),f=c.ownerDocument.defaultView.frameElement,b=f?.getBoundingClientRect(),"+
            "x=r.left+u*r.width/c.width,y=r.top+v*r.height/c.height;return {x:x+(f?b.left+f.clientLeft:0),"+
            "y:y+(f?b.top+f.clientTop:0),scale:r.width/c.width,hit:c.ownerDocument.elementFromPoint(x,y)===c}})("+canvas+","+J(x)+","+J(y)+")");
        That(pt!["hit"]!.GetValue<bool>(),"Rig canvas is obscured "+pt);
        return (pt["x"].D(),pt["y"].D(),pt["scale"].D());
    }
    static async Task DragJoint(Page p,string canvas,double x,double y,double dx,double dy,bool snap=true,Func<Task>? cancel=null)
    {
        var (a,b,scale)=await RigPoint(p,canvas,x,y);
        int mods=snap?2:0;
        await p.MouseContact(a,b,true,modifiers:mods);
        await p.MoveHeld(a+dx*scale,b+dy*scale,mods);
        if(cancel!=null){await cancel();await p.Escape();}
        await p.MouseContact(a+dx*scale,b+dy*scale,false,modifiers:mods);
    }

    // Independent right-handed camera oracle using System.Numerics,
    // without reading any camera or picking state from the page.
    static (double X,double Y) RigPerspective(System.Numerics.Vector3[] points,int index)
    {
        var lo=points.Aggregate(System.Numerics.Vector3.Min);
        var hi=points.Aggregate(System.Numerics.Vector3.Max);
        var center=(lo+hi)*.5f;
        var extent=MathF.Max(.5f,MathF.Max((hi.X-lo.X)/1.5f,MathF.Max(hi.Y-lo.Y,hi.Z-lo.Z)));
        var fov=42*MathF.PI/180;
        var eye=center+System.Numerics.Vector3.Normalize(new(1,.65f,1.5f))*(extent*.8f/MathF.Tan(fov/2));
        var matrix=System.Numerics.Matrix4x4.CreateLookAt(eye,center,System.Numerics.Vector3.UnitY)*
            System.Numerics.Matrix4x4.CreatePerspectiveFieldOfView(fov,1.5f,.001f,100000);
        var clip=System.Numerics.Vector4.Transform(new System.Numerics.Vector4(points[index],1),matrix);
        return (240*(1+clip.X/clip.W),160*(1-clip.Y/clip.W));
    }

    // A focused leaf has the minimum 0.5-unit extent. Compute the world
    // endpoint independently of JS hit testing and perspective inversion.
    static async Task AxisDrag(Page p,string canvas,System.Numerics.Vector3 axis,float distance,
        bool quarterTurn=false,Func<Task>? cancel=null,bool snap=true)
    {
        var fov=42*MathF.PI/180;
        var direction=quarterTurn?new System.Numerics.Vector3(-1.5f,.65f,1):new System.Numerics.Vector3(1,.65f,1.5f);
        var eye=System.Numerics.Vector3.Normalize(direction)*(.4f/MathF.Tan(fov/2));
        var matrix=System.Numerics.Matrix4x4.CreateLookAt(eye,System.Numerics.Vector3.Zero,System.Numerics.Vector3.UnitY)*
            System.Numerics.Matrix4x4.CreatePerspectiveFieldOfView(fov,1.5f,.001f,100000);
        var clip=System.Numerics.Vector4.Transform(new System.Numerics.Vector4(axis*distance,1),matrix);
        double dx=240*clip.X/clip.W,dy=-160*clip.Y/clip.W,scale=Math.CopySign(42/Math.Sqrt(dx*dx+dy*dy),distance);
        await DragJoint(p,canvas,240+dx*scale,160+dy*scale,dx,dy,snap,cancel);
    }

    // Compare rendered hit centres (including the first and last diamonds)
    // with native times, independently of the CSS used to position them.
    static async Task CheckRigTime(Page p,string clock,double duration,double time,params (string Id,double T)[] keys)
    {
        var data=(await p.Eval("""
        (c=>{
          const nav=c.closest('.rig-navigator');
          return {duration:+c.max,time:+c.value,rows:[...nav.querySelectorAll('[data-track-joint]')].map(l=>{
            const r=l.getBoundingClientRect(),cursor=l.querySelector('.rig-cursor');
            function at(e){const q=e.getBoundingClientRect();return q.left+q.width/2-r.left}
            return {joint:l.dataset.trackJoint,width:r.width,cursor:cursor.hidden?-1:at(cursor),
              keys:Object.fromEntries([...l.querySelectorAll('[data-key-pose]')].map(k=>[k.dataset.keyPose,at(k)]))};
          })};
        })
        """+"("+clock+")"))!;
        var rows=data["rows"]!.AsArray();
        That(rows.Count>=2&&data["duration"].D()==duration&&Math.Abs(data["time"].D()-time)<.00001,"Clock mismatch "+data);
        foreach(var row in rows){
            var w=row!["width"].D();
            That(w>=175&&Math.Abs(row["cursor"].D()-time/duration*w)<.6&&row["keys"]!.AsObject().Count==keys.Length,"Cursor mismatch "+row);
            foreach(var (id,t) in keys)
                That(row["keys"]![id]!=null&&Math.Abs(row["keys"]![id].D()-t/duration*w)<.6,"Key position "+id+" "+row);
        }
        Console.WriteLine($"Track {time}/{duration}s, {rows.Count} rows, CSS px "+J(rows[0]));
    }

    public async Task VisualFinder()
    {
        string source=Path.Combine(tools.Root,"visual"),store=source+"-store",config=source+"-home.json";
        const string ns="Example.RigAsset::",rig=ns+"Rig",parts=ns+"Parts",render=ns+"Render",sprite=ns+"Atlas",other=ns+"Other";
        WriteMeshFixture(source);
        // Preexisting identical display names must never merge two joints.
        string sourceRig=Path.Combine(source,"Rig.celem");
        var labeled=File.ReadAllText(sourceRig);
        foreach(string id in new[]{"tower","boom"})
            labeled=labeled.Replace("\\\"id\\\":\\\""+id+"\\\",\\\"parent\\\":","\\\"id\\\":\\\""+id+"\\\",\\\"name\\\":\\\"Twin\\\",\\\"parent\\\":");
        File.WriteAllText(sourceRig,labeled);
        Append(source,"project.cproj","element Parts object \"Parts.celem\"; always Example.RigAsset::Parts;");
        Write(source,"Parts.celem","object "+parts+" extends Confectory.MeshAuthoring::PartDocument { value document = "+
            J(J(new{schemaVersion=1,rig="Crane",parts=Array.Empty<string>()}))+"; }");
        foreach(var (key,name) in new[]{("Atlas","Rig"),("Other","Second")}){
            Append(source,"project.cproj",$"element {key} object \"{key}.celem\"; always {ns}{key};");
            Write(source,key+".celem",File.ReadAllText(Path.Combine(tools.Repo,"examples","widget-screens","SpriteA.celem"))
                .Replace("Sample.Screens::SpriteA",ns+key).Replace("\"SpriteA\"",J(name)));
        }
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string collaborationOwnerHash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        string second=source+"-attach";
        WriteMeshFixture(second);
        // The second project uses a Render Action alias, with the same Rig and joint IDs.
        var renderPath=Path.Combine(second,"Render.celem");
        var definition=File.ReadAllText(renderPath).Replace("Idle","Rest");
        // Hide the tool only in this object. Its category still owns the clamp link.
        definition=definition.Replace("\\\"object\\\":{","\\\"object\\\":{\\\"removeLayers\\\":[\\\"tool\\\"],");
        That(definition.Contains("removeLayers"),"Missing dormant Render fixture");
        File.WriteAllText(renderPath,definition.Replace("motion\\\":\\\"Rest","motion\\\":\\\"Idle"));
        var untouched=Snapshot(second);var (otherApproval,_)=await tools.Inspect(second,second+"-store");
        File.WriteAllText(config,J(new{projects=new object[]{
            new{id="art",label="Art",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash},
            new{id="attachment",label="Attachment",root=second,store=second+"-store",projectFile=Path.Combine(second,"project.cproj"),approval=otherApproval}}}));
        string slot="art";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string expr)=>"document.querySelector('iframe[data-project="+slot+"]').contentWindow.eval("+J(expr)+")";
        string C(string css)=>E(Q(css));
        string Item(string id)=>C("[data-visual-source='"+id+"']");
        string Control(string key)=>E(Page.State(rig,"document")+".rigEditor.panel.querySelector('[data-part="+key+"]')");
        string Name(string id)=>C("[data-layout-properties='"+id+"'] [data-layout-field=Name]");
        await using var host=await StartHome(config);
        await host.ParticipantReply("owner art "+secret,true);
        await using var p=await browser.NewPage(host.Url);
        await p.Viewport(1440,1000);
        await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));
        await p.Click(Q("[data-open-project=art]"));await p.Wait("editors.get('art')?.ready");
        if((await p.Eval(C("#finder")+".hidden"))!.GetValue<bool>())await p.Click(C("#finder-toggle"));
        await p.Click(C("#finder-areas [data-area=visual]"));
        async Task Kind(string key)=>await p.Fill(C("#visual-kind"),key);
        async Task Back(string id){
            await p.Click(C("[data-visual-return='"+id+"']"));
            await p.Wait(Item(id)+"?.getAttribute('aria-current')==='true'&&"+E("document.activeElement.dataset.visualSource==="+J(id)));
        }
        Console.WriteLine("Home visual rows "+(await p.Eval(E("[...document.querySelectorAll('[data-visual-source]')].map(b=>[b.dataset.visualSource,b.textContent])")))!.ToJsonString());
        await p.Fill(C("#catalog-search"),"no-such-visual");
        await p.Wait("!"+C("[data-visual-source]"));
        await p.Fill(C("#catalog-search"),sprite);
        await p.Wait(Item(sprite)+"&&!"+Item(rig));
        await p.Fill(C("#catalog-search"),"Rig");
        await p.Wait(E("document.querySelectorAll('[data-visual-source]').length===2"));
        await p.Wait(Item(sprite)+"&&"+Item(rig)+"&&"+Item(sprite)+".querySelector('strong').textContent==="+Item(rig)+".querySelector('strong').textContent");
        That(!(await p.Eval(Item(rig)+".textContent.includes('읽기 전용')"))!.GetValue<bool>(),"Native writable Rig labelled read-only");
        await p.Capture(Path.Combine(tools.Evidence,"visual-finder.png"));
        await p.Click(C("[data-select-id='"+sprite+"']"));
        await Kind("Sprite");await p.Wait("!"+Item(rig)+"&&"+Item(sprite));
        await p.Click(Item(sprite));await p.Fill(Name(sprite),"Pending picture");
        await p.Wait("!"+C("#layout-save")+".disabled");
        await p.Capture(Path.Combine(tools.Evidence,"visual-sprite.png"));
        await Back(sprite);
        await p.Wait(C("#catalog-search")+".value==='Rig'&&"+C("[data-select-id='"+sprite+"']")+".checked");
        await p.Fill(C("#catalog-search"),"");
        await p.Click(Item(other));await p.Wait(Name(other)+"?.value==='Second'&&!"+Name(sprite));
        await p.Wait(C("#layout-save")+".disabled");await Back(other);
        await p.Click(Item(sprite));await p.Wait(Name(sprite)+"?.value==='Pending picture'");await Back(sprite);
        Console.WriteLine("Same display name, Sprite selection, separate Save scope and closed draft restored");
        await Kind("BoneVariant");await p.Wait("!"+C("[data-visual-source]")+"&&"+C("#visual-notice")+".textContent.includes('변형')");
        string Hit(string id)=>C("[data-visual-joint="+id+"]");
        string jointName=Control("rig-joint-name");
        await Kind("Bone");await p.Fill(C("#catalog-search"),"Twin");
        await p.Wait(Hit("tower")+"?.textContent.includes('Twin · tower')&&"+Hit("boom")+"?.textContent.includes('Twin · boom')");
        await p.Click(Hit("boom"));await p.Wait(Control("rig-joint")+"?.value==='boom'&&"+jointName+".value==='Twin'");
        await Back(rig);await p.Click(Hit("tower"));await p.Wait(Control("rig-joint")+"?.value==='tower'");
        await p.Wait(E("document.activeElement.dataset.part==='rig-joint'"));
        string Joint(string id)=>C("[data-tree-joint='"+id+"']");
        string Key(string id,string pose)=>C("[data-key-joint='"+id+"'][data-key-pose='"+pose+"']");
        await p.Wait(Joint("clamp")+".getAttribute('aria-level')==='4'");
        await p.Click(C("[data-fold-joint=tower]"));await p.Wait("!"+Joint("boom"));
        await p.Click(C("[data-fold-joint=tower]"));await p.Click(Joint("tower"));
        await p.Wait(Control("rig-joint")+".value==='tower'&&"+Joint("tower")+".getAttribute('aria-selected')==='true'");
        string originalRig=(await p.Eval(E(Page.State(rig,"document")+".input.value"))).S();
        string model=Page.State(rig,"document");
        string Mode=Control("rig-mode"),bindZ=Control("rig-bind-translation-2"),keyZ=Control("rig-translation-2");
        string Image(string plane)=>C("[data-authored-plane="+plane+"]")+".toDataURL()";
        async Task<string> Draft()=>(await p.Eval(E(model+".input.value"))).S();
        async Task SaveAt(int revision){
            await p.Wait(E(model+".dirty&&!"+model+".pending"));await p.Click(E(model+".save"));
            await p.Wait(E("!"+model+".dirty&&!"+model+".pending"));
            That(Frames(store).Count==revision,"Unexpected journal revision "+revision);
        }
        await p.Wait(Mode+".value==='bind'&&"+bindZ+".value==='0'&&!"+keyZ);
        await p.Fill(jointName,"clamp");
        await p.Wait(Control("rig-name-note")+".textContent.includes('같은 표시')");
        That(await Draft()==originalRig,"Rejected name caused a write");
        await p.Fill(jointName,"조종축 Ω");
        var changedLabel=Parse(originalRig);
        changedLabel["joints"]!.AsArray().Single(j=>j!["id"].S()=="tower")!["name"]="조종축 Ω";
        That(JsonNode.DeepEquals(changedLabel,Parse(await Draft()))&&Frames(store).Count==0,"Twin label targeted the wrong transform");
        await p.Wait(Joint("tower")+".textContent==='조종축 Ω · tower'&&"+Joint("boom")+".textContent==='Twin · boom'");
        await p.Click(Control("rig-free-toggle"));
        await p.Wait(C("[data-part=rig-free-pose]")+".textContent.includes('조종축 Ω')");
        await p.Click(Control("rig-free-toggle"));
        await Back(rig);await Kind("Motion");await p.Fill(C("#catalog-search"),"조종축");
        await p.Wait(Hit("tower")+"?.textContent.includes('초안')&&!"+Hit("boom"));
        await p.Capture(Path.Combine(tools.Evidence,"joint-search.png"));
        await p.Click(Hit("tower"));await p.Wait(Mode+".value==='key'&&"+Control("rig-joint")+".value==='tower'");
        await p.Click(E(model+".reset"));await p.Wait(E("!"+model+".dirty"));
        await p.Fill(C("#catalog-search"),"");await Kind("Bone");await p.Click(Item(rig));
        await p.Wait(Mode+".value==='bind'&&"+jointName+".value==='Twin'");
        That(await Draft()==originalRig&&Frames(store).Count==0,"Search or reset wrote a Rig");
        Console.WriteLine("Home Twin → boom and tower ID selection, duplicate refused, Unicode tower only in draft Finder, Motion and 3D. Reset with no journal.");
        // The Crane bind pose spans 1.4 units in Y. Tower + boom coincide in the side view.
        string Front=C("[data-authored-plane=front]"),SideCanvas=C("[data-authored-plane=side]");
        const double pixels=122/1.4,sy=82-.5*pixels,ty=82-.5*79.2,tx=120-.75*79.2,sx=120-.05*pixels;
        var pt=await RigPoint(p,Front,120+.25*79.2,ty);
        await p.PointerClickAt(pt.X,pt.Y);await p.Wait(Control("rig-joint")+".value==='boom'");
        pt=await RigPoint(p,SideCanvas,sx,sy);
        await p.PointerClickAt(pt.X,pt.Y);await p.Wait(Control("rig-joint")+".value==='tower'");
        string Lens(string plane,string op)=>C("[data-rig-camera="+plane+"] [data-part=rig-"+op+"]");
        async Task<string> Photo(string plane)=>(await p.Eval(Image(plane))).S();
        // The highlight ring is drawn at radius eight around the chosen joint.
        async Task<bool> Ring(int x,int y)=>(await p.Eval("(c=>{const a=c.getContext('2d').getImageData("+x+","+y+",1,1).data;return a[0]>235&&a[1]>215&&a[2]<190})("+Front+")"))!.GetValue<bool>();
        string free=Control("rig-free"),freeStatus=Control("rig-free-pose"),freeSource=Control("rig-free-source");
        string FreeImage()=>free+".toDataURL()";
        async Task<string> FreePhoto()=>(await p.Eval(FreeImage())).S();
        async Task Click3D((double X,double Y) point,string id)
        {
            var hit=await RigPoint(p,free,point.X,point.Y);
            await p.PointerClickAt(hit.X,hit.Y);
            await p.Wait(Joint(id)+".getAttribute('aria-selected')==='true'&&"+Control("rig-joint")+".value==="+J(id));
        }
        var bindPoints=new System.Numerics.Vector3[]{new(-1,-1,0),new(-1,.2f,0),new(0,.2f,0),new(1,.4f,.6f),new(-1.5f,.3f,-.5f)};
        var towerPoint=RigPerspective(bindPoints,1);var boomPoint=RigPerspective(bindPoints,2);
        var frontPrior=await Photo("front");var sidePrior=await Photo("side");
        await p.Click(Control("rig-free-toggle"));
        await p.Wait(freeStatus+".textContent.includes('기준 자세')");
        var initialView=await FreePhoto();
        await Click3D(boomPoint,"boom");await Click3D(towerPoint,"tower");
        That(await FreePhoto()==initialView,"Picking altered the camera");
        var center3D=await RigPoint(p,free,240,160);
        await p.MouseContact(center3D.X,center3D.Y,true,modifiers:1);
        await p.MoveHeld(center3D.X+120*center3D.Scale,center3D.Y,1);
        await p.MouseContact(center3D.X+120*center3D.Scale,center3D.Y,false,modifiers:1);
        var rotated=await FreePhoto();
        That(rotated!=initialView,"Orbit failed");
        await p.WheelAt(center3D.X,center3D.Y,-100);await p.Wait(FreeImage()+"!=="+J(rotated));
        var zoomed=await FreePhoto();
        await p.PanAt(center3D.X,center3D.Y,32,13,"middle");
        var panned=await FreePhoto();
        That(zoomed!=panned,"Middle pan failed");
        await p.PanAt(center3D.X,center3D.Y,-21,-10,"right");
        var looked=await FreePhoto();
        That(panned!=looked,"Right look failed");
        await p.MouseContact(center3D.X,center3D.Y,true,"right");
        await p.PhysicalKey(true,"w","KeyW",87);await p.PhysicalKey(true,"e","KeyE",69);
        await p.Wait(FreeImage()+"!=="+J(looked));
        await p.MouseContact(center3D.X,center3D.Y,false,"right");
        await p.PhysicalKey(false,"w","KeyW",87);await p.PhysicalKey(false,"e","KeyE",69);
        var stopped=await FreePhoto();
        await p.Eval("new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(()=>done(true))))");
        That(await FreePhoto()==stopped&&await Photo("front")==frontPrior&&await Photo("side")==sidePrior,"Flight did not stop or changed editing tools");
        await p.KeyPress("f","KeyF",70);
        That(await FreePhoto()!=stopped,"Focus ignored in free view");
        await p.Click(Control("rig-free-reset"));
        That(await FreePhoto()==initialView&&await Draft()==originalRig&&Frames(store).Count==0,"Camera affected rig");
        await p.Capture(Path.Combine(tools.Evidence,"free-bind.png"));
        await p.Click(Control("rig-free-toggle"));
        pt=await RigPoint(p,SideCanvas,sx,sy);
        Console.WriteLine($"3D bind tower ({towerPoint.X:F2}, {towerPoint.Y:F2}), boom ({boomPoint.X:F2}, {boomPoint.Y:F2}) independently picked despite side overlap; orbit, wheel, pan, look, W+E flight, release, focus and reset. Front/side and journal unchanged.");
        var beforeZoom=(await p.Eval(Image("side"))).S();
        await p.WheelAt(pt.X,pt.Y,-100);
        await p.Wait(Image("side")+"!=="+J(beforeZoom));
        await DragJoint(p,SideCanvas,sx,sy,.3*pixels*1.25,0,cancel:async ()=>{
            That((await p.Eval(bindZ+".value")).S()=="0.3"&&await Draft()==originalRig,"Live snapped movement leaked or zoom scale ignored");
            await p.Capture(Path.Combine(tools.Evidence,"joint-moving.png"));
        });
        That(await Draft()==originalRig&&(await p.Eval(bindZ+".value")).S()=="0","Escape wrote bind transform");
        pt=await RigPoint(p,SideCanvas,sx,sy);
        await p.MouseContact(pt.X,pt.Y,true);await p.MoveHeld(pt.X+18,pt.Y);
        That((await p.Eval(bindZ+".valueAsNumber")).D()>0,"No live change before focus loss");
        await p.Eval(bindZ+".focus()");await p.MouseContact(pt.X+18,pt.Y,false);
        That(await Draft()==originalRig&&(await p.Eval(bindZ+".value")).S()=="0","Focus loss wrote bind transform");
        await DragJoint(p,SideCanvas,sx,sy,.3*pixels*1.25,0);
        await p.Wait(bindZ+".value==='0.3'");
        await p.Click(Control("rig-transform-restore"));await p.Click(Lens("side","reset"));
        That(await Photo("side")==beforeZoom,"Reset did not restore the automatic camera");
        var hero=await Photo("front");
        pt=await RigPoint(p,Front,tx,ty);
        await p.WheelAt(pt.X,pt.Y,-100);
        await p.Wait(Image("front")+"!=="+J(hero));
        await p.PanAt(pt.X,pt.Y,95,0,"middle");
        await p.Click(Joint("clamp"));
        var offscreen=await Photo("front");var untouchedSide=await Photo("side");
        // Focus the canvas via a real pointer in the empty lower left.
        pt=await RigPoint(p,Front,9,148);await p.PointerClickAt(pt.X,pt.Y);
        await p.KeyPress("f","KeyF",70);
        var centered=await Photo("front");
        That(centered!=offscreen&&await Ring(114,76)&&await Photo("side")==untouchedSide&&await Draft()==originalRig,
            "F did not find the offscreen leaf independently");
        await p.Wait(Joint("clamp")+".getAttribute('aria-selected')==='true'");
        await p.KeyPress("f","KeyF",70);That(await Photo("front")==centered,"Repeated focus drift");
        await p.Capture(Path.Combine(tools.Evidence,"joint-focused.png"));
        // The 0.5-unit minimum extent of the 164 px viewport gives 244 px/unit.
        await DragJoint(p,Front,120,82,24.4,0);
        await p.Wait(Control("rig-bind-translation-0")+".value==='1.1'&&"+bindZ+".value==='0.6'");
        await p.Click(Control("rig-transform-restore"));
        That(await Photo("front")==centered&&await Draft()==originalRig,"Local restore lost focused view");
        await p.Click(Joint("boom"));await p.Click(Lens("front","focus"));
        // Boom and its child clamp span one unit X, 0.2 Y. The minimum
        // horizontal coordinate of the subtree is 21 px, not the midpoint.
        That(await Ring(15,96),"Selection did not include the subtree");
        var branchPhoto=await Photo("front");
        await p.Click(Lens("side","focus"));await p.Click(Lens("side","fit"));
        That(await Photo("front")==branchPhoto,"Side fit disturbed front camera");
        await p.Click(Lens("side","reset"));await p.Click(Lens("front","reset"));
        await p.Click(Joint("tower"));
        That(await Photo("front")==hero&&await Photo("side")==beforeZoom,"Independent resets lost original view");
        Console.WriteLine("Rig cameras: zoom + middle pan, F finds offscreen clamp (120,82), 24.4px Ctrl drag X 1 to 1.1, Z 0.6. Boom subtree left 21px. Independent fit/reset.");
        That(await Draft()==originalRig&&Frames(store).Count==0,"Gesture restored a different draft");
        // W/E/R are scoped to the focused projection. Check the Z ring and X size handle.
        await p.Eval(Front+".focus()");await p.KeyPress("e","KeyE",69);
        await DragJoint(p,Front,tx+21,ty,-21,-21);
        double qz=(await p.Eval(Control("rig-bind-rotation-2")+".valueAsNumber")).D();
        That(Math.Abs(qz-Math.Sqrt(.5))<1e-6,"Quarter turn around local Z "+qz);
        await p.Click(Control("rig-transform-restore"));
        await p.Eval(Front+".focus()");await p.KeyPress("r","KeyR",82);
        await DragJoint(p,Front,tx+24,ty,12,0);
        await p.Wait(Control("rig-bind-scale-0")+".value==='1.5'&&"+Control("rig-bind-scale-1")+".value==='1'");
        await p.Click(Control("rig-transform-restore"));
        await p.Eval(Front+".focus()");await p.KeyPress("w","KeyW",87);
        That(await Draft()==originalRig&&Frames(store).Count==0,"Tool or view navigation saved the Rig");
        Console.WriteLine("Front boom, overlapping side tower, 125% Ctrl Z=0.3 preview, Escape, drop, restore, local rotation 90 degrees and X scale 1.5. No writes.");
        var beforeSide=(await p.Eval(Image("side"))).S();
        await p.Fill(Control("rig-bind-scale-0"),"0");
        await p.Wait(Control("rig-bind-scale-0")+".getAttribute('aria-invalid')==='true'&&"+E("!"+model+".dirty&&"+model+".save.disabled"));
        That(await Draft()==originalRig&&Frames(store).Count==0,"Invalid scale reached the draft");
        await p.Eval(Control("rig-bind-scale-0")+".focus()");await p.Escape();
        await p.Wait(Control("rig-bind-scale-0")+".value==='1'");
        // Exercise the final host guard independently with a legacy invalid draft.
        var legacyScale=Parse(originalRig);
        legacyScale["joints"]![1]!["bind"]!["scale"]![0]=0;
        await p.Fill(E(model+".input"),legacyScale.ToJsonString());
        await p.Click(E(model+".save"));await p.Wait(E(model+".dirty&&!"+model+".pending"));
        That(Frames(store).Count==0,"Invalid bind scale saved");
        await p.Click(Control("rig-transform-restore"));
        await p.Wait(E("!"+model+".dirty"));
        That(await Draft()==originalRig,"Bind revert did not restore exact original");
        await DragJoint(p,Front,tx+24,ty,.2*79.2,0);
        await p.Wait(Control("rig-bind-translation-0")+".value==='0.2'");
        await p.Fill(bindZ,"1.75");await p.Fill(Control("rig-bind-scale-0"),"1.25");
        await p.Fill(Control("rig-bind-rotation-2"),"0.6");
        await p.Fill(Control("rig-bind-rotation-3"),"0.8");
        var bindDraft=Parse(await Draft());
        That(JsonNode.DeepEquals(bindDraft["actions"],Parse(originalRig)["actions"])&&
            bindDraft["joints"]![1]!["bind"]!["translation"]![2]!.GetValue<double>()==1.75&&
            (await p.Eval(Image("side"))).S()!=beforeSide&&(await p.Eval(Image("front"))).S()!=(await p.Eval(Image("side"))).S(),
            "Bind edit altered keys or authored geometry did not change");
        await p.Eval(bindZ+".scrollIntoView({block:'center'})");
        await p.Capture(Path.Combine(tools.Evidence,"bind-transform.png"));
        // Tower has rotation (0,0,.6,.8) and scale (1.25,1,1).
        // Boom and clamp are unrotated. World columns are not unit axes.
        await p.Click(Joint("clamp"));await p.Click(Control("rig-free-toggle"));
        await p.Click(Control("rig-free-reset"));await p.Click(Control("rig-free-focus"));
        string BindAxis(int i)=>Control("rig-bind-translation-"+i);
        var axisX=new System.Numerics.Vector3(.35f,1.2f,0);
        var axisY=new System.Numerics.Vector3(-.96f,.28f,0);
        string before3D=await Draft(),beforeAxis=await FreePhoto(),beforeFront=await Photo("front");
        await AxisDrag(p,free,axisX,.118f,cancel:async()=>{
            await p.Wait("Math.abs("+BindAxis(0)+".value-1.1)<1e-6");
            That(await Draft()==before3D&&await Photo("front")!=beforeFront&&await FreePhoto()!=beforeAxis,"3D drag skipped live preview or wrote early");
            await p.Capture(Path.Combine(tools.Evidence,"axis-preview.png"));
        });
        That(await Draft()==before3D&&await Photo("front")==beforeFront&&await FreePhoto()==beforeAxis,"Escape altered pose or camera");
        await p.KeyPress("e","KeyE",69);
        // Local XY ellipse from the projected parent columns, 30 to 60 degrees.
        await DragJoint(p,free,240-5.07,160-39.39,-13.76,7.81);
        await p.Wait("Math.abs("+Control("rig-bind-rotation-2")+".value-Math.sin(Math.PI/12))<1e-6");
        await p.Click(Control("rig-transform-restore"));
        await p.Click(C("[data-free-mode=scale]"));
        await DragJoint(p,free,240+11.1,160-40.51,5.55,-20.25);
        await p.Wait(Control("rig-bind-scale-0")+".value==='1.5'&&"+Control("rig-bind-scale-1")+".value==='1'");
        await p.Click(Control("rig-transform-restore"));
        await p.Click(C("[data-free-mode=translate]"));
        That(await Draft()==before3D,"Restoring clamp lost tower edits");
        await AxisDrag(p,free,axisX,.118f);
        await p.Wait("Math.abs("+BindAxis(0)+".value-1.1)<1e-6");
        await p.Click(Control("rig-free-focus"));
        await AxisDrag(p,free,axisY,-.082f);
        await p.Wait("Math.abs("+BindAxis(1)+".value-.1)<1e-6");
        await p.Click(Control("rig-free-focus"));
        var beforeOrbit=await Draft();
        center3D=await RigPoint(p,free,240,160);
        await p.MouseContact(center3D.X,center3D.Y,true,modifiers:1);
        await p.MoveHeld(center3D.X+120*center3D.Scale,center3D.Y,1);
        await p.MouseContact(center3D.X+120*center3D.Scale,center3D.Y,false,modifiers:1);
        That(await Draft()==beforeOrbit,"Quarter turn modified the draft");
        await AxisDrag(p,free,System.Numerics.Vector3.UnitZ,.184f,true);
        await p.Wait("Math.abs("+bindZ+".value-.8)<1e-6");
        var axesDraft=Parse(await Draft());
        var clampTransform=axesDraft["joints"]![3]!["bind"]!["translation"]!;
        That(Enumerable.Range(0,3).All(i=>Math.Abs(clampTransform[i].D()-new[]{1.1,.1,.8}[i])<1e-6)
            &&JsonNode.DeepEquals(bindDraft["actions"],axesDraft["actions"])&&Frames(store).Count==0,"3D local axes crossed scope");
        await p.Capture(Path.Combine(tools.Evidence,"axis-turned.png"));
        await p.Click(Control("rig-free-toggle"));await p.Click(Joint("tower"));
        bindDraft=axesDraft;
        Console.WriteLine("Free bind clamp under rotated tower scale X 1.25: Escape rollback, local rotation 30 degrees, X scale 1.5 and restore; Ctrl XYZ → [1.1,0.1,0.8] with 90 degree orbit, no journal.");

        await p.Fill(Mode,"key");await p.Wait(keyZ+".value==='0'&&!"+bindZ);
        await p.Fill(keyZ,"2.5");await p.Click(Control("rig-transform-restore"));
        That(JsonNode.DeepEquals(bindDraft,Parse(await Draft())),"Local key reset touched another draft");
        await DragJoint(p,Front,tx,ty,0,-.2*79.2);
        await p.Wait(Control("rig-translation-1")+".value==='1.4'");
        await p.Fill(keyZ,"2.5");
        await p.Fill(Mode,"bind");await p.Wait(bindZ+".value==='1.75'");
        string parent=Control("rig-parent");
        var draftBeforeMove=await Draft();
        await p.Wait(parent+".options.length===1&&"+parent+".disabled&&"+parent+".value==='base'");
        await p.Click(Joint("base"));await p.Wait(parent+".disabled&&"+parent+".value===''");
        await p.Click(Joint("boom"));
        await p.Wait("[..."+parent+".options].map(o=>o.value).join(',')==='base,tower,counterweight'");
        // An injected option must still pass the current model's candidate check.
        foreach(string invalid in new[]{"boom","clamp","missing",""}){
            await p.Eval("(()=>{const s="+parent+";s.add(new Option('invalid',"+J(invalid)+"));s.value="+J(invalid)+";s.dispatchEvent(new Event('change'));s.remove(s.length-1)})()");
            That(await Draft()==draftBeforeMove&&(await p.Eval(parent+".value")).S()=="tower","Rejected parent changed the draft");
        }
        await p.Fill(parent,"counterweight");
        await p.Wait(Joint("clamp")+".getAttribute('aria-level')==='5'");
        await p.Click(Control("rig-parent-restore"));
        That(await Draft()==draftBeforeMove&&Frames(store).Count==0,"Parent-only restore lost existing drafts");
        await p.Click(Joint("tower"));
        Console.WriteLine("Home Bone → bind translation, scale and quaternion isolated from keys; invalid scale refused; selected key restore kept bind edits.");
        await Kind("Mesh");await p.Wait(Item(parts)+"&&!"+Item(rig));
        await Back(rig);
        await p.Wait(C("#visual-kind")+".value==='Bone'");
        await Kind("Motion");await p.Click(Item(rig));
        await p.Wait(E("document.activeElement.dataset.part==='rig-action'")+"&&"+Control("rig-joint")+".value==='tower'&&"+Control("rig-translation-2")+".value==='2.5'");
        await p.Fill(Control("rig-action"),"Open");
        // Inspect the actual confirmed in-between pose with another private key still dirty.

        string Plane(int i)=>model+".rigEditor.views["+i+"]";
        string Side(string key)=>E(Plane(1)+"."+key);
        string inspect=E(Plane(1)+".view.querySelector('[data-part=motion-bone]')");
        await p.Click(Joint("boom"));
        await p.Click(Control("track-load"));
        await p.Wait(Key("clamp","Opened")+"&&"+E(Plane(0)+".value?.pose?.action==='Idle'"));
        async Task HitKey(string joint,string pose)
        {
            var q=await p.Eval("(e=>{e.scrollIntoView({block:'center',inline:'center'});const r=e.getBoundingClientRect(),"+
                "x=r.left+r.width/2,y=r.top+r.height/2,d=e.ownerDocument,f=d.defaultView.frameElement,b=f.getBoundingClientRect();"+
                "return {x:b.left+f.clientLeft+x,y:b.top+f.clientTop+y,hit:d.elementFromPoint(x,y)===e}})("+Key(joint,pose)+")");
            That(q!["hit"]!.GetValue<bool>(),"Motion key obscured "+pose+" "+q);
            await p.PointerClickAt(q["x"].D(),q["y"].D());
        }
        Task OpenTime(double seconds)=>CheckRigTime(p,Control("track-time"),2,seconds,("Closed",0),("Opened",1),("ClosedAgain",2));
        That((await p.Eval(C(".rig-cursor:not([hidden])")+"==null"))!.GetValue<bool>(),"Wrong Motion cursor");
        var beforeTrack=await Draft();
        await HitKey("clamp","Opened");
        await p.Wait(Control("rig-joint")+".value==='clamp'&&"+Control("rig-pose")+".value==='Opened'&&"+E(Plane(0)+".value?.pose?.time===1"));
        await OpenTime(1);
        string zoomTrack=Control("track-zoom"),ruler=Control("track-ruler"),secondsBox=Control("track-seconds");
        string scroller=ruler+".closest('[role=tree]')";
        async Task CheckPlanes(double t)
        {
            await p.Wait(E(model+".rigEditor.views.every(v=>!v.busy&&v.value?.pose?.time==="+J(t)+"&&v.value.action==='Open')"));
            That(JsonNode.DeepEquals(await p.Eval(E(Plane(0)+".value.pose")),await p.Eval(Side("value.pose"))),"Different native samples");
            await p.Wait(freeStatus+".textContent.includes('확정 · Open · '+"+J(t)+"+'초')");
            await OpenTime(t);
        }
        string editCurrent=Control("track-edit-key"),repeatMotion=Control("track-repeat"),transport=Control("track-play");
        await p.Wait("!"+editCurrent+".disabled&&"+Control("track-sample")+".textContent.includes('전체 자세 키 Opened')");
        // A different key can be open for editing while the cursor is at 1s.
        await p.Fill(Control("rig-pose"),"Closed");
        await p.Click(editCurrent);
        await p.Wait(E("document.activeElement.dataset.part==='rig-translation-0'")+"&&"+Control("rig-joint")+".value==='clamp'&&"+Control("rig-pose")+".value==='Opened'");
        That(await Draft()==beforeTrack,"Selecting the sampled key copied preview values");
        async Task<JsonNode> AtKeyNeighbor(double t)
        {
            await p.Fill(secondsBox,J(t));
            await p.Wait(E(model+".rigEditor.views.every(v=>!v.busy&&v.value?.pose?.time==="+J(t)+"&&v.value.action==='Open')"));
            await p.Wait(editCurrent+".disabled");
            return (await p.Eval(E(Plane(0)+".value.pose")))!;
        }
        var priorLeft=await AtKeyNeighbor(.75);var priorRight=await AtKeyNeighbor(1.25);
        await p.Fill(secondsBox,"1");await p.Wait("!"+editCurrent+".disabled");
        await p.Click(editCurrent);
        await p.Fill(keyZ,"3.125");
        var oneValue=Parse(beforeTrack);
        oneValue["actions"]!.AsArray().Single(a=>a!["id"].S()=="Open")!["keyPoses"]!.AsArray()
            .Single(k=>k!["id"].S()=="Opened")!["transforms"]!["clamp"]!["translation"]![2]=3.125;
        That(JsonNode.DeepEquals(oneValue,Parse(await Draft())),"Another key, joint or curve changed");
        That(JsonNode.DeepEquals(priorLeft,await AtKeyNeighbor(.75))&&JsonNode.DeepEquals(priorRight,await AtKeyNeighbor(1.25)),
            "Private edit leaked to the confirmed interpolation");
        await p.Fill(secondsBox,"1");await p.Wait("!"+editCurrent+".disabled");
        await p.Click(editCurrent);await p.Wait(keyZ+".value==='3.125'");
        await p.Click(Control("rig-transform-restore"));
        That(await Draft()==beforeTrack,"Selected transform restore did not preserve the other drafts");
        await p.Click(Control("rig-free-toggle"));await p.Fill(freeSource,"sample");
        await CheckPlanes(1);
        var initialTrack=(await p.Eval(ruler+".getBoundingClientRect().width")).D();
        var selectedFrame=await FreePhoto();
        foreach(int factor in new[]{2,8,1,4}){
            await p.Fill(zoomTrack,J(factor));await CheckPlanes(1);
            var scale=await p.Eval("""
              (r=>{
                const q=r.getBoundingClientRect(),v=r.closest('[role=tree]').getBoundingClientRect();
                return [q.width,q.left+q.width/2-v.left,v.width,[...r.children].map(t=>t.textContent)]})
              """+"("+ruler+")");
            Console.WriteLine("Ruler "+factor+"x "+scale!.ToJsonString());
            That(Math.Abs(scale[0].D()-initialTrack*factor)<.6&&scale[1].D()>132&&scale[1].D()<scale[2].D()&&
                scale[3]!.AsArray().First()!.S()=="0"&&scale[3]!.AsArray().Last()!.S()=="2"&&
                (await p.Eval(Key("clamp","Opened")+".getAttribute('aria-pressed')")).S()=="true"&&await FreePhoto()==selectedFrame,
                "Zoom lost cursor, ticks, pose or selection");
        }
        async Task<(double X,double Y,double T,double Width)> RulerPoint()
        {
            var data=await p.Eval("""
            (r=>{
              const t=r.closest('[role=tree]');t.scrollIntoView({block:'center',inline:'nearest'});
              const d=r.ownerDocument,f=d.defaultView.frameElement,b=f.getBoundingClientRect(),s=t.getBoundingClientRect(),q=r.getBoundingClientRect(),
                x=Math.round(b.left+f.clientLeft+s.left+132+(t.clientWidth-132)/2),y=Math.round(b.top+f.clientTop+q.top+q.height/2),
                u=x-b.left-f.clientLeft,v=y-b.top-f.clientTop;
              return [x,y,2*(u-q.left)/q.width,q.width,d.elementFromPoint(u,v)===r]})
            """+"("+ruler+")");
            That(data![4]!.GetValue<bool>(),"Ruler obscured "+data);
            return (data[0].D(),data[1].D(),data[2].D(),data[3].D());
        }
        var point=await RulerPoint();
        await p.Eval("new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(()=>done(true))))");
        var visibleTick=await p.Eval("""
          (r=>{
            const n=[...r.children].find(e=>e.textContent==='1'),q=n.getBoundingClientRect(),
              x=q.left+q.width/2,y=q.top+q.height/2,d=r.ownerDocument,t=r.closest('[role=tree]'),a=t.getBoundingClientRect();
            return [d.elementFromPoint(x,y)===r, x-a.left,y-a.top,t.scrollTop,t.scrollLeft,q.width,q.height];
          })
          """+"("+ruler+")");
        Console.WriteLine("Visible 1s tick [ruler hit,x,y,scrollY,scrollX,w,h] "+visibleTick!.ToJsonString());
        That(visibleTick[0]!.GetValue<bool>()&&visibleTick[5].D()>0&&visibleTick[6].D()>0,"Tick hidden");
        await p.Capture(Path.Combine(tools.Evidence,"motion-zoom.png"));
        var priorScroll=(await p.Eval(scroller+".scrollLeft")).D();
        await p.WheelAt(point.X,point.Y,0,65);await p.Wait(scroller+".scrollLeft>"+J(priorScroll+30));
        await CheckPlanes(1);point=await RulerPoint();
        await p.PointerClickAt(point.X,point.Y);
        async Task ScrubResult(double expected)
        {
            await p.Wait(E("!"+Plane(0)+".busy&&Math.abs("+Plane(0)+".value.pose.time-"+J(expected)+")<.004"));
            double current=(await p.Eval(E(Plane(0)+".value.pose.time"))).D();
            That(Math.Abs(current-expected)*point.Width/2<1.1,"Wrong second at pointer");
            await CheckPlanes(current);
            Console.WriteLine($"Scrolled ruler expected {expected:F6}, confirmed {current:F6}");
        }
        await ScrubResult(point.T);
        point=await RulerPoint();
        await p.MouseContact(point.X,point.Y,true);await p.MoveHeld(point.X-47,point.Y,0);
        await p.MouseContact(point.X-47,point.Y,false);
        await ScrubResult(point.T-94/point.Width);
        await p.Fill(secondsBox,"0.5");await CheckPlanes(.5);
        point=await RulerPoint();
        await p.MouseContact(point.X,point.Y,true);await p.MoveHeld(point.X+45,point.Y,0);
        await p.Wait(Control("track-sample")+".textContent.includes('놓으면')");
        await p.Escape();await p.MouseContact(point.X+45,point.Y,false);await CheckPlanes(.5);
        That(await Draft()==beforeTrack&&Frames(store).Count==0,"Scale or scrub changed the closed edits");
        await HitKey("boom","ClosedAgain");
        await p.Wait(E(Plane(0)+".value?.pose?.time===2&&"+Plane(0)+".value?.keyPose==='ClosedAgain'"));
        await CheckPlanes(2);
        await p.Wait(repeatMotion+".checked&&"+E(model+".rigEditor.views.every(v=>v.loop.checked)"));
        await p.Fill(secondsBox,"1.95");await CheckPlanes(1.95);
        await p.Click(transport);
        await p.Wait(E(Plane(0)+".playing&&"+Plane(0)+".value.pose.time<1.95"));
        await p.Click(transport);await p.Wait(E("!"+Plane(0)+".playing&&!"+Plane(0)+".busy"));
        var wrappedAt=(await p.Eval(E(Plane(0)+".value.pose.time"))).D();
        await CheckPlanes(wrappedAt);
        await p.Click(repeatMotion);await p.Fill(secondsBox,"1.95");await CheckPlanes(1.95);
        await p.Click(transport);
        await p.Wait(E("!"+Plane(0)+".playing&&"+Plane(0)+".value.pose.time===2"));
        await CheckPlanes(2);
        await p.Wait("!"+repeatMotion+".checked&&"+E(model+".rigEditor.views.every(v=>v.loop.checked&&v.value.keyPose==='ClosedAgain')"));
        await p.Eval(transport+".scrollIntoView({block:'center'})");
        await p.Capture(Path.Combine(tools.Evidence,"motion-repeat.png"));
        Console.WriteLine($"Home Open/Opened/clamp only Z edit restored. Repeat from 1.95s wrapped to {wrappedAt:F6}s, off stops at 2s. Independent planes retain defaults.");
        await p.Click(Control("track-play"));
        await p.Wait(E(Plane(0)+".playing&&"+Plane(0)+".value.pose.time>0&&"+Plane(0)+".value.pose.time<2"));
        await p.Click(Control("track-play"));
        await p.Wait(E("!"+Plane(0)+".busy&&!"+Plane(0)+".playing"));
        var paused=(await p.Eval(E(Plane(0)+".value.pose.time"))).D();
        await p.Eval("new Promise(done=>setTimeout(()=>done(true),360))");
        await CheckPlanes(paused);
        await p.Fill(zoomTrack,"1");await CheckPlanes(paused);
        await p.Fill(freeSource,"edit");await p.Click(Control("rig-free-toggle"));
        await HitKey("tower","Closed");
        await p.Wait(E(Plane(0)+".value.pose.time===0")+"&&"+Key("tower","Closed")+".getAttribute('aria-pressed')==='true'");
        await OpenTime(0);
        That(await Draft()==beforeTrack,"Playback or marker navigation wrote the draft");
        await p.Click(Key("boom","Opened"));
        await p.Wait(E(Plane(0)+".value?.pose?.time===1")+"&&"+Key("boom","Opened")+".getAttribute('aria-pressed')==='true'&&"+Control("rig-joint")+".value==='boom'");
        await p.Fill(Control("track-time"),"0.5");
        await p.Wait(E(Plane(0)+".value?.pose?.time===0.5&&!"+Plane(0)+".busy"));
        var frontPixels=(await p.Eval(E(Plane(0)+".canvas.toDataURL()"))).S();
        var frontPose=(await p.Eval(E(Plane(0)+".value.pose")))!.DeepClone();
        await OpenTime(.5);
        await p.Wait(Control("track-sample")+".textContent.includes('중간 자세')&&!"+C("[data-key-pose][aria-pressed=true]"));
        await p.Wait(editCurrent+".disabled");
        That((await p.Eval(E("JSON.parse("+model+".input.value).actions[1].keyPoses.length"))).I()==3,"Navigation created a key");
        await p.Fill(Control("track-plane"),"side");
        await p.Click(Key("boom","Opened"));
        await p.Wait(E(Plane(1)+".value?.pose?.time===1&&!"+Plane(1)+".busy"));
        await p.Fill(Control("track-time"),"0.5");
        await p.Wait(E(Plane(1)+".value?.pose?.time===0.5&&!"+Plane(1)+".busy"));
        That(JsonNode.DeepEquals(frontPose,await p.Eval(Side("value.pose")))&&frontPixels!=(await p.Eval(Side("canvas.toDataURL()"))).S(),
            "Different projection must use the same native pose");
        await OpenTime(.5);
        await p.Eval(Control("track-time")+".scrollIntoView({block:'center'})");
        string preview=Control("track-projection");
        await p.Wait(E("(()=>{const j="+Plane(1)+".value.projected.joints,b=j.find(x=>x.id==='boom'),t=j.find(x=>x.id==='tower');return b.x===t.x&&b.y===t.y})()"));
        string projection=(await p.Eval(preview+".toDataURL()")).S();
        await p.Wait("!"+preview+".hidden&&"+Control("track-sample")+".textContent.includes('0.3827')");
        await p.Click(Joint("tower"));await p.Wait(preview+".toDataURL()!=="+J(projection));
        await p.Click(Joint("boom"));await p.Wait(preview+".toDataURL()==="+J(projection));
        await p.Capture(Path.Combine(tools.Evidence,"joint-tracks.png"));
        Console.WriteLine("Home level 4 clamp, boom key 1s and non-loop end 2s; 0.5s same native pose in independent front and side projections, no inserted key.");
        await p.Fill(Control("rig-translation-2"),"3.25");
        await p.Fill(Control("rig-duration"),"2.75");
        var dirtyBefore=await Draft();
        await p.Fill(Control("rig-key-id"),"Unwanted");await p.Click(Control("rig-promote"));
        That(await Draft()==dirtyBefore&&Frames(store).Count==0,"Dirty pose was overwritten by promotion");
        await p.Wait(Key("boom","ClosedAgain")+".title.includes('2초')");
        await p.Click(Key("boom","Opened"));
        await p.Wait(E(Plane(1)+".value?.pose?.time===1&&!"+Plane(1)+".busy"));
        await p.Fill(Control("track-time"),"0.5");await p.Wait(E(Plane(1)+".value?.pose?.time===0.5&&!"+Plane(1)+".busy"));
        await p.Fill(zoomTrack,"4");await OpenTime(.5);
        string pending=(await p.Eval(E(model+".input.value"))).S();
        await p.Fill(E(Plane(0)+".action"),"Idle");
        await p.Wait(E(Plane(0)+".value?.pose?.action==='Idle'"));
        await p.Fill(Side("action"),"Idle");await p.Wait(E(Plane(1)+".value?.pose?.action==='Idle'"));
        await p.Fill(Side("action"),"Open");
        await p.Fill(Side("time"),"0.5");
        string ready=Plane(1)+".value?.pose?.action==='Open'&&"+Plane(1)+".value?.pose?.time===0.5&&!"+Plane(1)+".busy";
        await p.Wait(E(ready));
        string sample=(await p.Eval(E("JSON.stringify("+Plane(1)+".value.pose)"))).S();
        var boom=Parse(sample)["joints"]!.AsArray().Single(j=>j!["id"].S()=="boom")!;
        var z=boom["local"]!["rotation"]![2]!.GetValue<double>();
        That(z>0.3&&z<0.5,"Expected actual in-between boom rotation");
        string bitmap=(await p.Eval(Side("canvas.toDataURL()"))).S();
        await p.Wait("!"+inspect+".hidden");
        await p.Click(Lens("front","focus"));await p.Click(Lens("side","focus"));
        await p.Click(Control("rig-free-toggle"));
        await p.Wait(freeStatus+".textContent.includes('편집 초안')&&"+freeStatus+".textContent.includes('Opened')");
        var draft3D=await FreePhoto();
        await p.Fill(freeSource,"sample");
        await p.Wait(freeStatus+".textContent.includes('확정 · Open · 0.5초')");
        That(await FreePhoto()!=draft3D,"Confirmed 0.5s equals dirty key projection");
        await p.Click(Control("rig-free-reset"));
        var joints3D=Parse(sample)["joints"]!.AsArray();
        var native=joints3D.Select(j=>{
            var v=j!["worldPosition"]!;
            return new System.Numerics.Vector3((float)v[0].D(),(float)v[1].D(),(float)v[2].D());
        }).ToArray();
        int At3D(string id)=>Array.FindIndex(joints3D.ToArray(),j=>j!["id"].S()==id);
        var clampPoint=RigPerspective(native,At3D("clamp"));
        await Click3D(clampPoint,"clamp");await Click3D(RigPerspective(native,At3D("boom")),"boom");
        center3D=await RigPoint(p,free,240,160);
        await p.PanAt(center3D.X,center3D.Y,14,-11,"middle");
        await p.Wait(C("[data-free-mode=translate]")+".disabled");
        await p.KeyPress("r","KeyR",82);
        That(await Draft()==pending&&Frames(store).Count==0,"Confirmed middle frame can edit");

        var confirm3D=await FreePhoto();
        That(await Draft()==pending&&Frames(store).Count==0,"Confirmed perspective rewrote the draft");
        await p.Capture(Path.Combine(tools.Evidence,"free-sample.png"));
        Console.WriteLine($"3D Open 0.5s quaternion Z={z}; picked native clamp projection ({clampPoint.X:F2}, {clampPoint.Y:F2}) and boom; dirty Opened key distinct.");
        var sourceFront=await Photo("front");var sourceSide=await Photo("side");
        pt=await RigPoint(p,SideCanvas,120,82);
        await p.PanAt(pt.X,pt.Y,-19,8,"middle");
        var offsetSide=await Photo("side");
        That(sourceSide!=offsetSide&&sourceFront==await Photo("front")&&pending==await Draft()&&Frames(store).Count==0,"Pan crossed camera or draft scope");
        await p.Click(Control("track-inspect"));
        await p.Wait(E("document.activeElement.dataset.part==='rig-joint'")+"&&"+Control("rig-pose")+".value==='Closed'&&"+Control("rig-joint")+".value==='boom'");
        await p.Wait(freeSource+".value==='edit'&&"+freeStatus+".textContent.includes('Closed')");
        await p.Click(Control("rig-free-reset"));
        await p.Click(Lens("front","reset"));await p.Click(Lens("side","reset"));
        await p.Fill(Control("rig-action"),"Idle");
        await p.Fill(Control("rig-joint"),"tower");
        await p.Wait(Control("rig-translation-2")+".value==='2.5'");
        await p.Fill(Control("track-plane"),"front");
        await p.Fill(Side("action"),"Idle");
        await p.Wait(E(Plane(1)+".value?.pose?.action==='Idle'"));
        await p.Click(Control("motion-return"));
        await p.Wait(E(ready+"&&document.activeElement==="+Plane(1)+".time&&"+Plane(0)+".value?.pose?.action==='Idle'"));
        That((await p.Eval(Side("canvas.toDataURL()"))).S()==bitmap&&
            (await p.Eval(E("JSON.stringify("+Plane(1)+".value.pose)"))).S()==sample&&
            (await p.Eval(E(model+".input.value"))).S()==pending,"Side frame or draft changed on return");
        await p.Wait(Control("rig-joint")+".value==='boom'&&"+Control("rig-action")+".value==='Open'");
        That(await FreePhoto()==confirm3D&&(await p.Eval(freeSource+".value")).S()=="sample","3D source lost on return from key");
        That(await Photo("front")==sourceFront&&await Photo("side")==offsetSide,"Original cameras lost on return from key");
        await p.Wait(Control("track-plane")+".value==='side'&&"+Control("track-time")+".value==='0.5'&&"+Joint("boom")+".getAttribute('aria-selected')==='true'");
        await Back(rig);await p.Click(Item(rig));
        await p.Wait(Control("track-time")+".value==='0.5'&&"+E(model+".input.value==="+J(pending)));
        That(await Photo("front")==sourceFront&&await Photo("side")==offsetSide,"Finder navigation lost cameras");
        await p.Capture(Path.Combine(tools.Evidence,"motion-source-return.png"));
        await p.Wait(Control("rig-pose")+".value==='Opened'");
        await p.Wait(Control("rig-translation-2")+".value==='3.25'");
        await p.Click(E("[...windows.get("+J(rig)+").header.querySelectorAll('button')].find(b=>b.textContent==='닫기')"));
        await p.Wait(E("!windows.has("+J(rig)+")"));await p.Click(Item(rig));
        await p.Wait(Control("rig-joint")+".value==='boom'&&"+Control("rig-pose")+".value==='Opened'&&"+Control("track-time")+".value==='0.5'");
        await p.Wait(E(ready+"&&!"+Plane(1)+".playing&&"+Plane(0)+".value?.pose?.action==='Idle'&&!"+Plane(0)+".busy"));
        await p.Wait(zoomTrack+".value==='4'&&!"+repeatMotion+".checked");await OpenTime(.5);
        await p.Fill(zoomTrack,"1");
        That((await p.Eval(Side("canvas.toDataURL()"))).S()==bitmap&&
            (await p.Eval(E("JSON.stringify("+Plane(1)+".value.pose)"))).S()==sample,"Confirmed frame differed on window reopen");
        That(await FreePhoto()==confirm3D&&(await p.Eval(freeSource+".value")).S()=="sample","3D camera lost on window reopen");
        await OpenTime(.5);
        await p.Click(Control("rig-free-toggle"));
        Console.WriteLine("3D sample pixels identical after source, Finder and closed window return. No new keys or writes.");
        That(await Photo("front")==sourceFront&&await Photo("side")==offsetSide&&await Draft()==pending&&Frames(store).Count==0,"Reopened Motion lost camera or edits");
        await p.Fill(Mode,"bind");await p.Click(Lens("side","fit"));await p.Fill(Mode,"key");
        await p.Wait(E(ready+"&&!"+Plane(1)+".playing&&"+Plane(0)+".value?.pose?.action==='Idle'&&!"+Plane(0)+".busy"));
        That((await p.Eval(Side("canvas.toDataURL()"))).S()==bitmap&&
            (await p.Eval(E("JSON.stringify("+Plane(1)+".value.pose)"))).S()==sample,"Confirmed frame differed on window reopen");
        That(await Photo("front")==sourceFront&&await Photo("side")==offsetSide&&await Draft()==pending,"Bind camera leaked into key");
        await p.Click(Lens("front","reset"));await p.Click(Lens("side","reset"));
        Console.WriteLine("Confirmed 0.5s source return, Finder and window reopen restored both authored canvases byte-for-byte, same joint, pose and dirty Rig. Bind fit isolated.");
        await p.Fill(Control("rig-joint"),"tower");
        Console.WriteLine($"Home Motion side Open 0.5s → boom/Closed → side Open 0.5s. Native quaternion Z={z}, pose and canvas identical, front Idle independent, private edits intact");
        await p.Capture(Path.Combine(tools.Evidence,"visual-motion.png"));
        await Back(rig);
        await p.Click(Item(render));await p.Wait(E("document.activeElement.dataset.part==='picture-load'"));await Back(render);
        await Kind("Mesh");await p.Click(Item(parts));
        await p.Wait(E("document.activeElement.dataset.part==='parts-load'"));await Back(parts);
        await Kind("Motion");await p.Click(Item(rig));await p.Wait(Control("rig-action")+".value==='Open'");
        await p.Click(E("[...windows.get("+J(rig)+").header.querySelectorAll('button')].find(b=>b.textContent==='닫기')"));
        await p.Wait(E("!windows.has("+J(rig)+")"));
        await Kind("Bone");await p.Click(Item(rig));await p.Wait(Control("rig-action")+".value==='Open'");
        await p.Wait(Mode+".value==='bind'&&"+bindZ+".value==='1.75'");
        await p.Fill(Control("rig-action"),"Idle");
        await p.Wait(Control("rig-translation-2")+".value==='2.5'");await Back(rig);
        Console.WriteLine("Rig joint and Motion use one retained draft, Render timeline and Part open their own documents");
        await CheckReader();
        async Task CheckReader()
        {
            var invite=await host.ParticipantReply("invite art Reader viewer",true);
            await using var peer=await browser.NewPage(host.Url+"project/art/");
            await peer.Fill(Q("#token"),invite["invitation"].S());await peer.Click(Q("#join"));await peer.Wait("connected");
            await peer.Open(rig);
            await peer.Wait(Page.State(rig,"document")+".input.disabled&&!visualFinder.spriteOwner");
            That((await peer.Eval("!visualFinder.matches("+J(parts)+")&&!visualFinder.matches("+J(sprite)+")&&!"+Page.State(rig,"document")+".dirty"))!.GetValue<bool>(),"Restricted visual source");
            That(!(await peer.Eval("visualFinder.editable(catalogEntries.get("+J(rig)+"))"))!.GetValue<bool>(),"Reader labelled writable");
            That(await Api(peer,"/project/art/api/rig/mesh-choices")==403,"Guest mesh access");
            That(await Api(peer,"/project/art/api/rig/mesh-info",new{id=new string('1',32),hash=new string('0',64)})==403,"Guest OBJ inspection access");
            That(await Api(peer,"/project/art/api/rig/previous-parts")==403,"Guest Part history access");
            That((await peer.Eval("!"+Q("[data-part=parts-joint]")))!.GetValue<bool>()&&
                await Api(peer,"/project/art/api/rig/preview",new{id=rig,action="",time=0,plane="front",loop=false,
                    mesh=new{id="unavailable",hash=new string('0',64),joint="boom",rigVersion=1,partVersion=1}})==403,
                "Reader gained attachment inspection access");
            Console.WriteLine("Reader: no Part selector, catalog and joint preview both 403.");
            That((await peer.Eval("!"+Q("[data-part=track-mesh]")))!.GetValue<bool>()&&
                await Api(peer,"/project/art/api/rig/preview",new{id=rig,action="Open",time=.5,plane="front",loop=false,
                    motionMesh=new{layer="unauthorized",partVersion=0}})==403,"Viewer gained Motion mesh access");
            await p.Click(Item(rig));var parked=await Draft();var previousJoint=(await p.Eval(Control("rig-joint")+".value")).S();
            await p.Fill(Control("rig-joint"),"clamp");await p.Fill(jointName,"비공개 팔");
            That((await Draft()).Contains("비공개 팔"),"Missing private name");
            await peer.Wait("!"+Q("[data-part=rig-joint-name]")+"&&"+Q("[data-tree-joint=boom]")+".textContent==='Twin · boom'&&"+model+".input.value==="+J(originalRig));
            await p.Fill(jointName,"clamp");await p.Fill(Control("rig-joint"),previousJoint);
            That(await Draft()==parked,"Label restore lost an earlier draft");
            await Back(rig);
            await peer.Click(Q("[data-tree-joint=boom]"));
            await peer.Wait(Q("[data-part=rig-translation-2]")+".disabled&&!"+model+".dirty&&"+model+".input.value==="+J(originalRig));
            await peer.Click(Q("[data-part=motion-target]"));
            await peer.Wait(Q("[data-part=motion-target-status]")+".textContent.includes('읽기 전용')&&!"+Q("[data-part=motion-file]"));
            await peer.Click(Q("[data-part=motion-target-pick]"));
            await peer.Wait(Q("[data-part=rig-bind-translation-2]")+"?.disabled&&!"+model+".dirty");
            await peer.Click(Q("[data-part=motion-target-return]"));
            await peer.Wait(Q("[data-part=rig-joint]")+".value==='boom'&&!"+model+".dirty&&"+model+".input.value==="+J(originalRig));
            Console.WriteLine("Home read-only Motion owner inspected and returned. No import or writable joint control.");
            await peer.Fill(Q("[data-part=rig-mode]"),"bind");
            await peer.Wait(Q("[data-part=rig-bind-translation-2]")+".disabled&&!"+Q("[data-part=rig-promote]")+"&&!"+model+".dirty");
            await DragJoint(peer,Q("[data-authored-plane=front]"),120+.25*79.2,ty,19,0);
            await peer.Wait("!"+model+".dirty&&"+model+".input.value==="+J(originalRig));
            await peer.Click(Q("[data-part=rig-free-toggle]"));
            string reader3D=Q("[data-part=rig-free]");
            var readerHit=await RigPoint(peer,reader3D,towerPoint.X,towerPoint.Y);
            await peer.PointerClickAt(readerHit.X,readerHit.Y);
            await peer.Wait(Q("[data-part=rig-joint]")+".value==='tower'&&!"+model+".dirty");
            await peer.Click(Q("[data-part=rig-free-focus]"));await peer.Click(Q("[data-part=rig-free-toggle]"));
            await peer.Click(Q("[data-tree-joint=boom]"));
            await peer.Wait(model+".input.value==="+J(originalRig)+"&&!"+model+".dirty");
            await peer.Click(Q("[data-tree-joint=clamp]"));await peer.Click(Q("[data-part=rig-free-toggle]"));
            await peer.Click(Q("[data-part=rig-free-focus]"));
            await peer.Wait(Q("[data-free-mode=translate]")+".disabled");
            await AxisDrag(peer,reader3D,System.Numerics.Vector3.UnitX,.1f);
            await peer.Wait(model+".input.value==="+J(originalRig)+"&&!"+model+".dirty");
            await peer.Click(Q("[data-part=rig-free-toggle]"));await peer.Click(Q("[data-tree-joint=boom]"));

            string readerFront=Q("[data-authored-plane=front]");
            var readerPhoto=(await peer.Eval(readerFront+".toDataURL()")).S();
            await peer.Click(Q("[data-rig-camera=front] [data-part=rig-focus]"));
            That((await peer.Eval(readerFront+".toDataURL()")).S()!=readerPhoto,"Reader unable to frame selected branch");
            await DragJoint(peer,readerFront,21,102,19,0);
            await peer.Click(Q("[data-rig-camera=front] [data-part=rig-reset]"));
            That((await peer.Eval(readerFront+".toDataURL()")).S()==readerPhoto,"Reader camera reset failed");
            await peer.Wait(Q("[data-part=rig-parent]")+".disabled");
            await peer.Eval("(()=>{const s=document.querySelector('[data-part=rig-parent]');s.value='base';s.dispatchEvent(new Event('change'))})()");
            await peer.Wait(Q("[data-part=rig-parent]")+".value==='tower'&&!"+model+".dirty&&"+model+".input.value==="+J(originalRig));
            await peer.Click(Q("[data-part=track-load]"));
            await peer.Wait(Q("[data-key-joint=boom][data-key-pose=StillB]")+"!=null");
            await peer.Click(Q("[data-key-joint=boom][data-key-pose=StillB]"));
            await peer.Wait(model+".rigEditor.views[0].value?.keyPose==='StillB'&&!"+model+".dirty&&"+model+".save.disabled");
            await CheckRigTime(peer,Q("[data-part=track-time]"),1,1,("StillA",0),("StillB",1));
            await peer.Wait(Q("[data-part=track-edit-key]")+".disabled&&"+Q("[data-part=track-repeat]")+".checked");
            await p.Wait(Control("rig-action")+".value==='Idle'&&"+repeatMotion+".checked");
            await peer.Click(Q("[data-part=track-repeat]"));
            await peer.Wait("!"+Q("[data-part=track-repeat]")+".checked&&!"+model+".dirty&&"+model+".save.disabled");
            await p.Wait(repeatMotion+".checked");
            Console.WriteLine("Idle preview defaults independent from Open. Reader disabled exact-key edit; local repeat toggle left host Idle checked, no Save.");
            await peer.Fill(Q("[data-part=rig-mode]"),"bind");
            await peer.Wait("!"+Q("[data-part=rig-child]")+"&&"+model+".input.disabled");
            await peer.Wait("!"+Q("[data-part=rig-remove]"));
            That(await Api(peer,"/project/art/api/rig/joint-uses")==403,"Guest joint-use access");
        }
        await p.Wait("editors.get('art').info.revision===0");
        async Task Switch(string key){
            await p.Click(Q("#home-button"));await p.Wait("!document.querySelector('#catalog').hidden");
            slot=key;await p.Click(Q("[data-open-project="+slot+"]"));await p.Wait("editors.get('"+slot+"')?.ready");
            if((await p.Eval(C("#finder")+".hidden"))!.GetValue<bool>())await p.Click(C("#finder-toggle"));
        }
        await p.Click(Item(rig));await p.Click(Joint("boom"));await p.Fill(parent,"counterweight");
        var artMove=await Draft();
        await Back(rig);
        await Switch("attachment");
        await p.Click(C("#finder-areas [data-area=visual]"));await Kind("Mesh");
        await p.Wait(Item(rig)+"&&!"+Item(parts));
        await p.Click(Item(rig));
        await p.Wait(E("document.activeElement.dataset.part==='mesh-load'&&document.activeElement.closest('details').open"));
        await p.Wait(E("!"+Page.State(rig,"document")+".dirty&&!catalogEntries.has("+J(sprite)+")"));
        await p.Capture(Path.Combine(tools.Evidence,"visual-attachment.png"));
        await Back(rig);
        await Kind("Motion");await p.Click(Item(rig));
        await p.Click(Joint("boom"));await p.Wait(Control("rig-parent")+".value==='tower'&&!"+E(model+".dirty"));
        await p.Click(Joint("tower"));await p.Click(Control("track-load"));
        await p.Click(Key("tower","StillB"));
        await p.Wait(E(Plane(0)+".value?.action==='Rest'&&"+Plane(0)+".value?.pose?.action==='Idle'"));
        await p.Wait(E(Plane(0)+".value?.keyPose==='StillB'&&!"+model+".dirty")+"&&"+Control("rig-translation-2")+".value==='0'");
        await p.Fill(Control("rig-mode"),"bind");await p.Click(Joint("clamp"));await p.Click(Control("rig-remove"));
        await p.Wait(Control("rig-remove-status")+".textContent.includes('그림 · clamp')&&"+Control("rig-remove-apply")+".hidden");
        await p.Click(Control("rig-remove-cancel"));await p.Wait(E("!"+model+".dirty"));
        Console.WriteLine("Hidden tool category reference protected clamp after object-level removeLayers");
        await Switch("art");
        await p.Wait(C("#visual-kind")+".value==='Bone'");await p.Click(Item(rig));
        await p.Click(Joint("boom"));await p.Wait(parent+".value==='counterweight'");
        That(await Draft()==artMove,"Same joint in another project changed original parent draft");
        await p.Click(Control("rig-parent-restore"));await p.Click(Joint("tower"));
        Console.WriteLine("Home parent filter, stale/invalid choices, viewer refusal and private same-ID project return with parent-only restore");
        await p.Wait(Mode+".value==='bind'&&"+bindZ+".value==='1.75'");
        await p.Fill(Mode,"key");await p.Wait(keyZ+".value==='2.5'");
        await p.Wait("['art','attachment'].every(key=>editors.get(key).info.revision===0)");
        Same(source,original);Same(second,untouched);
        Console.WriteLine("Separate project with same qualified Rig opens its attachment controls. Both project revisions remain zero.");
        That((await p.Eval(E(model+".input.value"))).S()==pending&&Frames(store).Count==0,"Track navigation or switching project modified the Rig");
        await p.Click(E(model+".save"));await p.Wait(E("!"+model+".dirty&&!"+model+".pending"));
        That(Frames(store).Count==1,"Explicit Rig edits were not saved together");
        var committed=Parse((await p.Eval(E(model+".saved.value"))).S());
        That(committed["joints"]![1]!["bind"]!["translation"]![0].D()==.2&&
            committed["actions"]![0]!["keyPoses"]![0]!["transforms"]!["tower"]!["translation"]![1].D()==1.4,
            "Did not commit both direct movements");
        That(JsonNode.DeepEquals(clampTransform,committed["joints"]![3]!["bind"]!["translation"]),"Free axes not committed with other edits");
        await p.Click(Control("rig-undo"));await p.Wait(E(model+".dirty"));
        That((await p.Eval(E(model+".input.value"))).S()==originalRig&&Frames(store).Count==1,"Previous joint transforms missing or saved implicitly");
        await p.Click(E(model+".save"));await p.Wait(E("!"+model+".dirty&&!"+model+".pending"));
        That(Frames(store).Count==2&&host.Results==0,"Undo not committed exactly once or project ran");
        Same(source,original);Same(second,untouched);
        await Back(rig);await Kind("Motion");await p.Click(Item(rig));
        await p.Fill(Control("rig-action"),"Open");await p.Click(Joint("boom"));
        await p.Fill(Control("track-plane"),"side");await p.Click(Control("track-load"));
        await p.Click(Key("boom","Opened"));await p.Wait(E(Plane(1)+".value?.pose?.time===1&&!"+Plane(1)+".busy"));
        await p.Fill(Control("track-time"),"0.5");await p.Wait(E(ready));
        await p.Wait(Control("rig-key-view")+".value==='1'&&"+Control("track-sample")+".textContent.includes('중간 자세')");
        That(await Draft()==originalRig&&Frames(store).Count==2,"Inspecting an intermediate pose changed the Rig");
        await p.Fill(Control("rig-key-id"),"Half");await p.Click(Control("rig-promote"));
        await p.Wait(Control("rig-pose")+".value==='Half'&&"+Mode+".value==='key'&&"+E(model+".dirty"));
        var sampled=Parse(await Draft());var promoted=sampled["actions"]![1]!["keyPoses"]![1]!;
        That(promoted["id"].S()=="Half"&&JsonNode.DeepEquals(sampled["joints"],Parse(originalRig)["joints"])&&
          JsonNode.DeepEquals(promoted["transforms"]!["boom"],boom["local"]),"Did not promote the actual selected native pose");
        var observed=(await p.Eval(Image("side"))).S();
        await p.Fill(keyZ,"1.625");
        That((await p.Eval(Image("side"))).S()!=observed&&Frames(store).Count==2,"Draft did not project separately");
        await p.Click(Control("rig-transform-restore"));
        That(JsonNode.DeepEquals(sampled,Parse(await Draft())),"Promoted key restore lost the timing split or another joint");
        await p.Fill(keyZ,"1.625");await p.Fill(Mode,"bind");
        await p.Wait(bindZ+".value==='0'");await p.Fill(Mode,"key");
        await p.Wait(keyZ+".value==='1.625'&&"+Control("rig-pose")+".value==='Half'");
        await p.Click(Side("refresh"));await p.Wait(E(ready));
        That((await p.Eval(E("JSON.stringify("+Plane(1)+".value.pose)"))).S()==sample,"Before Save the preview must remain confirmed");
        await p.Eval(Control("rig-edit-target")+".scrollIntoView({block:'center'})");
        await p.Capture(Path.Combine(tools.Evidence,"promoted-edit.png"));
        await OpenTime(.5);
        await SaveAt(3);
        await p.Click(Side("refresh"));await p.Wait(E(ready+"&&"+Plane(1)+".value.keyPose==='Half'"));
        await p.Wait(Key("boom","Half")+".getAttribute('aria-pressed')==='true'");
        await CheckRigTime(p,Control("track-time"),2,.5,("Closed",0),("Half",.5),("Opened",1),("ClosedAgain",2));
        await p.Fill(zoomTrack,"4");
        await CheckRigTime(p,Control("track-time"),2,.5,("Closed",0),("Half",.5),("Opened",1),("ClosedAgain",2));
        await HitKey("tower","Half");
        await p.Wait(Key("tower","Half")+".getAttribute('aria-pressed')==='true'&&"+Key("boom","Half")+".getAttribute('aria-pressed')==='false'");
        await HitKey("boom","Half");
        await p.Wait(Key("boom","Half")+".getAttribute('aria-pressed')==='true'&&"+E(ready));
        await p.Capture(Path.Combine(tools.Evidence,"motion-lanes.png"));
        await p.Fill(zoomTrack,"1");
        That((await p.Eval(E(Plane(1)+".value.pose.joints.find(j=>j.id==='boom').local.translation[2]"))).D()==1.625,"Committed key not evaluated");
        await p.Click(Control("rig-undo"));await p.Wait(E(model+".dirty"));
        That(await Draft()==originalRig&&Frames(store).Count==3,"Undo must restore the previous Rig without autosave");
        await SaveAt(4);await p.Click(Side("refresh"));await p.Wait(E(ready+"&&"+Plane(1)+".value.keyPose==='Closed'"));
        await OpenTime(.5);
        That((await p.Eval(E("JSON.stringify("+Plane(1)+".value.pose)"))).S()==sample&&host.Results==0,"Undo changed motion or ran the project");
        // Same project, two writers. A closed motion draft still owns the Rig target.
        await p.Fill(Mode,"bind");await p.Click(Joint("boom"));
        string Child(string part)=>Control("rig-child"+part);
        await p.Click(Child(""));await p.Wait(Child("-name")+".value==='Bone'");
        foreach(var badName in new[]{"boom","bad name",""}){
            await p.Fill(Child("-name"),badName);await p.Click(Child("-add"));
            That(await Draft()==originalRig&&Frames(store).Count==4,"Invalid child changed the document");
        }
        await p.Click(Child("-cancel"));
        await p.Wait(E("document.activeElement.dataset.part==='rig-child'&&!"+model+".dirty"));
        var editInvite=await host.ParticipantReply("invite art Artist editor",true);
        await using var artist=await browser.NewPage(host.Url+"project/art/");
        await artist.Fill(Q("#token"),editInvite["invitation"].S());await artist.Click(Q("#join"));await artist.Wait("connected");
        await artist.Open(rig);await artist.Fill(Q("[data-part=rig-mode]"),"key");
        await artist.Fill(Q("[data-part=rig-translation-2]"),"6.375");
        string privateKey=(await artist.Eval(model+".input.value")).S();
        await artist.Close(rig);
        await p.Click(Child(""));await p.Fill(Child("-name"),"Sensor");await p.Click(Child("-add"));
        await p.Wait(Joint("Sensor")+".getAttribute('aria-selected')==='true'&&"+parent+".value==='boom'");
        var childDraft=await Draft();
        That(!childDraft.Contains("6.375")&&Frames(store).Count==4,"Draft crossed sessions");
        await p.Click(E(model+".save"));
        await artist.Wait("$('closed-drafts').textContent.includes('반박')");
        await artist.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
        await p.Wait(E("!"+model+".pending&&"+model+".dirty"));
        await artist.Open(rig);await artist.Wait(model+".dirty");
        That((await artist.Eval(model+".input.value")).S()==privateKey&&await Draft()==childDraft&&Frames(store).Count==4,
            "Closed key rebuttal failed to retain both private drafts");
        await artist.Click(model+".reset");await artist.Wait("!"+model+".dirty");
        await p.Click(E("[...windows.get("+J(rig)+").header.querySelectorAll('button')].find(b=>b.textContent==='닫기')"));
        await p.Wait(E("!windows.has("+J(rig)+")"));
        await Kind("Bone");await p.Click(Item(rig));await p.Click(Joint("Sensor"));
        That(await Draft()==childDraft&&Frames(store).Count==4,"New joint draft lost on close");
        await p.Fill(bindZ,"2");await p.Fill(Mode,"key");await p.Fill(Control("rig-action"),"Open");
        await p.Fill(Control("rig-pose"),"Opened");await p.Fill(keyZ,"3");
        var keys=Parse(await Draft());
        foreach(var clip in keys["actions"]!.AsArray())
        foreach(var key in clip!["keyPoses"]!.AsArray())
            That(key!["transforms"]!["Sensor"]!["translation"]![2].D()==(key["id"].S()=="Opened"?3:0),
                "One child edit changed another key");
        await p.Fill(Mode,"bind");await p.Wait(bindZ+".value==='2'");
        await SaveAt(5);
        var target=Frames(store)[4].Commit["Changes"]!.AsArray().Single()!["Target"]!;
        That(target["ObjectId"].S()==rig&&target["FieldId"].S()=="document","Unrelated save");
        await artist.Wait(model+".saved.value.includes('Sensor')&&!"+model+".dirty");
        await p.Fill(Control("track-plane"),"side");await p.Click(Control("track-load"));
        await p.Wait(Key("Sensor","Opened")+"!==null");
        await p.Click(Key("Sensor","Opened"));await p.Wait(keyZ+"?.value==='3'");
        await p.Fill(Control("track-time"),"0.5");await p.Wait(E(ready));
        await p.Wait(Control("track-sample")+".textContent.includes('Sensor')&&!"+preview+".hidden");
        var sensorPose=await p.Eval(Side("value.pose"));
        var sensorView=(await p.Eval(preview+".toDataURL()")).S();
        await p.Fill(Control("track-plane"),"front");
        await p.Fill(Control("track-time"),"0.5");
        await p.Wait(E(Plane(0)+".value?.pose?.time===0.5&&!"+Plane(0)+".busy"));
        That(JsonNode.DeepEquals(sensorPose,await p.Eval(E(Plane(0)+".value.pose")))&&
            sensorView!=(await p.Eval(preview+".toDataURL()")).S(),"Child sample or plane mismatch");
        await p.Eval(preview+".scrollIntoView({block:'center'})");
        await p.Capture(Path.Combine(tools.Evidence,"child-frame.png"));
        await p.Click(Control("rig-undo"));await p.Wait(E(model+".dirty"));
        That(await Draft()==originalRig&&Frames(store).Count==5,"Child undo split the document");
        await SaveAt(6);
        string Remove(string suffix)=>Control("rig-remove"+suffix);
        await p.Fill(Mode,"bind");await p.Click(Joint("base"));
        await p.Wait(Remove("")+".disabled");
        await p.Click(Joint("boom"));await p.Click(Remove(""));
        await p.Wait(Remove("-status")+".textContent.includes('그림')&&"+Remove("-apply")+".hidden");
        await p.Click(Remove("-cancel"));
        That(await Draft()==originalRig&&Frames(store).Count==6,"Referenced joint was deleted");
        That(await Api(artist,"/project/art/api/rig/joint-uses")==403,"Part reference scope leaked to a Rig-only author");
        foreach(var bone in new[]{"Twig","Tip"}){
            await p.Click(Child(""));await p.Fill(Child("-name"),bone);await p.Click(Child("-add"));
        }
        await p.Fill(bindZ,"1.375");var branch=await Draft();
        await SaveAt(7);await artist.Wait(model+".saved.value.includes('Tip')");
        await p.Click(Joint("Twig"));await p.Click(Remove(""));
        await p.Wait(Remove("-scope")+".textContent.includes('Twig, Tip')&&!"+Remove("-apply")+".hidden");
        await p.Eval(Remove("-scope")+".scrollIntoView({block:'center'})");
        await p.Capture(Path.Combine(tools.Evidence,"remove-scope.png"));
        await p.Click(Remove("-cancel"));
        await p.Wait(Joint("Twig")+".getAttribute('aria-selected')==='true'&&"+E("document.activeElement.dataset.part==='rig-remove'"));
        That(await Draft()==branch&&Frames(store).Count==7,"Cancelled removal changed the Rig");
        await artist.Fill(Q("[data-part=rig-mode]"),"key");await artist.Fill(Q("[data-part=rig-joint]"),"Tip");
        await artist.Fill(Q("[data-part=rig-translation-2]"),"6.875");
        string tipDraft=(await artist.Eval(model+".input.value")).S();await artist.Close(rig);
        await p.Click(Remove(""));await p.Wait("!"+Remove("-apply")+".hidden");await p.Click(Remove("-apply"));
        await p.Wait(Joint("boom")+".getAttribute('aria-selected')==='true'&&!"+Joint("Twig")+"&&!"+Joint("Tip"));
        var pruned=await Draft();
        That(JsonNode.DeepEquals(Parse(pruned),Parse(originalRig))&&Frames(store).Count==7,"Unexpected subtree change");
        await p.Click(E(model+".save"));
        await artist.Wait("$('closed-drafts').textContent.includes('반박')");
        await artist.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
        await p.Wait(E("!"+model+".pending&&"+model+".dirty"));await artist.Open(rig);await artist.Wait(model+".dirty");
        That((await artist.Eval(model+".input.value")).S()==tipDraft&&await Draft()==pruned&&Frames(store).Count==7,
            "Rebuttal lost a closed Tip draft or saved the removal");
        await artist.Click(model+".reset");await artist.Wait("!"+model+".dirty");
        await SaveAt(8);
        That(Frames(store)[7].Commit["Changes"]!.AsArray().Single()!["Target"]!["ObjectId"].S()==rig,"Removal crossed documents");
        await p.Click(Control("rig-undo"));await p.Wait(E(model+".dirty"));
        That(await Draft()==branch&&Frames(store).Count==8,"Undo did not restore the entire branch");
        await SaveAt(9);
        Console.WriteLine("Root and Render protected, read-only refusal, Twig/Tip cancellation, parent selection, closed Tip key rebuttal at r7, one Rig r8 and exact subtree inverse r9");

        await Back(rig);await Kind("Sprite");await p.Click(Item(sprite));
        await p.Wait(Name(sprite)+"?.value==='Pending picture'");
        Console.WriteLine("Child cancel, invalid/duplicate IDs and viewer refusal; closed peer key rebutted Sensor, both private drafts retained, one Rig target r5, exact inverse r6, Sprite draft intact");

        Same(source,original);Same(second,untouched);
        Console.WriteLine("Side Open 0.5s → Half key, sampled local pose restored, edited Z=1.625 confirmed only at r3, exact native sample restored at r4.");
        pass("Home visual Finder, bind and keyed transforms, scoped restoration, intermediate key promotion, two projections, private drafts, camera return, viewer permissions, Save and Undo");
    }

    public async Task RigPartHierarchy()
    {
        string source=Path.Combine(tools.Root,"hierarchy"),store=source+"-store",config=source+"-home.json";
        const string id="Example.RigAsset::Parts", editor="editors.get('assembly')";
        WriteMeshFixture(source);
        // The two identical imported labels address different world transforms.
        string sourceRig=Path.Combine(source,"Rig.celem");
        var labeled=File.ReadAllText(sourceRig);
        foreach(string tag in new[]{"tower","counterweight"})
            labeled=labeled.Replace("\\\"id\\\":\\\""+tag+"\\\",\\\"parent\\\":","\\\"id\\\":\\\""+tag+"\\\",\\\"name\\\":\\\"Twin\\\",\\\"parent\\\":");
        File.WriteAllText(sourceRig,labeled);
        string exports=source+"-exports";Directory.CreateDirectory(exports);
        Append(source,"project.cproj","target android Confectory.Build.DotNet::Portable;");
        Append(source,"MainBody.celem","body android \"mobile.csbody\";");
        Write(source,"mobile.csbody","""
            var index=System.Reflection.Assembly.GetEntryAssembly()!.GetManifestResourceStream("project-resources.json")!;
            using var manifest=System.Text.Json.JsonDocument.Parse(index);
            var opened=System.Text.Json.Nodes.JsonNode.Parse(calls.Resource.Invoke("","open","{}"))!;
            string owner=opened["owner"]!.ToString();
            try{
                foreach(var row in manifest.RootElement.GetProperty("resources").EnumerateArray()){
                    string payload=System.Text.Json.JsonSerializer.Serialize(new{id=row.GetProperty("id"),hash=row.GetProperty("hash"),kind="mesh"});
                    var token=System.Text.Json.Nodes.JsonNode.Parse(calls.Resource.Invoke(owner,"load",payload))!;
                    string handle=System.Text.Json.JsonSerializer.Serialize(new{handle=token["handle"]!.ToString()});
                    calls.Resource.Invoke(owner,"read",handle);calls.Resource.Invoke(owner,"release",handle);
                }
            }finally{calls.Resource.Invoke(owner,"close","{}");}
            return 0;
            """);
        Append(source,"project.cproj","element Parts object \"Parts.celem\"; always Example.RigAsset::Parts;");
        Write(source,"Parts.celem","object "+id+" extends Confectory.MeshAuthoring::PartDocument { value document = "+
            J(J(new{schemaVersion=1,rig="Crane",parts=Array.Empty<string>()}))+"; }");
        Append(source,"MainBody.celem","import Confectory.RenderAuthoring::Command as Render (string,string,string) -> string; import Confectory.MeshAuthoring::Assemble as Assemble (string,string,string) -> string; import Confectory.ProjectResources::Runtime as Resource (string,string,string) -> string;");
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
                var manifest=System.Text.Json.Nodes.JsonNode.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory,"project-resources.json")))!;
                var strip=System.Linq.Enumerable.Single(manifest["resources"]!.AsArray(),r=>r!["name"]!.ToString()=="frames-r18-front-4.png")!;
                string digest=strip["hash"]!.ToString();
                string sheet=R(instance,"load",new{id=strip["id"]!.ToString(),hash=digest,kind="image"})["handle"]!.ToString();
                byte[] rgba;
                try{
                    string png=R(instance,"read",new{handle=sheet})["data"]!.ToString();
                    var image=System.Text.Json.Nodes.JsonNode.Parse(calls.Render.Invoke("raster",png,System.Text.Json.JsonSerializer.Serialize(new{hash=digest})))!;
                    if(image["width"]!.GetValue<int>()!=1280||image["height"]!.GetValue<int>()!=220)throw new ArgumentException("Wrong strip dimensions");
                    rgba=Convert.FromBase64String(image["rgba"]!.ToString());
                    // The same approved Part strip at two densities. No new rasterizer or mesh transform.
                    foreach(double pixelsPerUnit in new[]{100d,50d}){
                        var measureArgs=System.Text.Json.JsonSerializer.Serialize(new{hash=digest,sprite=new[]{320,0,320,220,250,750},pixelsPerUnit});
                        var crop=System.Text.Json.Nodes.JsonNode.Parse(calls.Render.Invoke("raster",png,measureArgs))!;
                        var hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Convert.FromBase64String(crop["rgba"]!.ToString()))).ToLowerInvariant();
                        crop.AsObject().Remove("rgba");crop["hash"]=hash;
                        Console.WriteLine("MEASURE "+crop.ToJsonString());
                    }
                }finally{R(instance,"release",new{handle=sheet});}
                foreach(string clip in new[]{"Idle","Open"})
                    Console.WriteLine("CHILD "+calls.Evaluate.Invoke(Read("Example.RigAsset::Rig"),clip,0.5,false));
                int index=0;
                foreach(double time in new double[]{0,0.35,0.5,1}){
                    var frame=new byte[320*220*4];
                    for(int y=0;y<220;y++)Array.Copy(rgba,(y*1280+index*320)*4,frame,y*320*4,320*4);
                    Console.WriteLine("FRAME "+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(frame)).ToLowerInvariant());index++;
                    string pose=calls.Evaluate.Invoke(Read("Example.RigAsset::Rig"),"Open",time,false);
                    Console.WriteLine("PARTS "+calls.Assemble.Invoke(doc,pose,System.Text.Json.JsonSerializer.Serialize(files)));
                }
            }finally{R(instance,"close",new{});}
            return 0;
            """);
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="assembly",label="Assembly",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval=digest,runtimeExportRoot=exports}}}));
        string Inside(string expr)=>"document.querySelector('iframe[data-project=assembly]').contentWindow.eval("+J(expr)+")";
        string field=Page.State(id,"document"),ui=field+".rigEditor",value=ui+".parts.value";
        string C(string key)=>Inside(ui+".panel.querySelector('[data-part=parts-"+key+"]')");
        static string Button(string name)=>"document.querySelector('#"+name+"')";
        async Task<Page> Owner(HomeHost host,bool parts=true)
        {
            var p=await browser.NewPage(host.Url);
            await p.Fill(Button("home-token"),host.Token);await p.Click(Button("home-connect"));
            await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click("document.querySelector('[data-open-project=assembly]')");await p.Wait(editor+"?.ready");
            if(!parts)return p;
            const string renderId="Example.RigAsset::Render";
            await p.Eval(Inside("openObject("+J(renderId)+")"));
            await p.Wait(Inside(Page.State(renderId,"document")+"?.rigEditor"));
            await p.Click(Inside(Page.State(renderId,"document")+".rigEditor.panel.querySelector('[data-part=concept-parts]')"));
            await p.Wait(Inside(field+"?.rigEditor?.parts"));
            return p;
        }
        async Task<JsonNode> Sample(Page p,int ms)
        {
            string seconds=(ms/1000.0).ToString(System.Globalization.CultureInfo.InvariantCulture);
            if((await p.Eval(C("action")+".options.length")).I()==1){
                await p.Click(C("preview"));await p.Wait(C("action")+".options.length>1");
            }
            await p.Fill(C("action"),"Open");await p.Fill(C("time"),seconds);await p.Click(C("preview"));
            await p.Wait(Inside(value+"?.action==='Open'&&"+value+"?.pose.time==="+seconds));
            var result=(await p.Eval(Inside(value)))!;
            foreach(string plane in new[]{"front","side","top"})
                That(JsonNode.DeepEquals(result["pose"]!["time"],result["projections"]![plane]!["time"]),"Projection samples differ");
            return result["attachment"]!;
        }
        const string rig="Example.RigAsset::Rig";
        string rs=Page.State(rig,"document"),view=rs+".rigEditor.views[0]";
        string timeline=Inside(rs+".rigEditor.panel.querySelector('[data-part=track-time]')");
        Task RaisedTime(Page page)=>CheckRigTime(page,timeline,2,.35,("Closed",0),("Raised",.35),("Opened",1),("ClosedAgain",2));
        string Key(string key)=>Inside(rs+".rigEditor.panel.querySelector('[data-part=rig-"+key+"]')");
        async Task OpenRig(Page p)
        {
            await p.Eval(Inside("openObject("+J(rig)+")"));await p.Wait(Inside(rs+"?.rigEditor"));
        }
        async Task<JsonNode> Pose(Page p,string t)
        {
            if((await p.Eval(Inside(view+".action.options.length"))).I()==1)
            {
                await p.Click(Inside(view+".refresh"));await p.Wait(Inside(view+".action.options.length>1"));
            }
            await p.Fill(Inside(view+".action"),"Open");await p.Fill(Inside(view+".time"),t);
            await p.Wait(Inside(view+".value?.pose?.action==='Open'&&"+view+".value?.pose.time==="+t+"&&!"+view+".busy&&"+view+".value.rigVersion==="+rs+".saved.version"));
            return (await p.Eval(Inside(view+".value.pose")))!;
        }
        async Task SaveRig(Page p,int revision)
        {
            await p.Wait(Inside(rs+".dirty&&!"+rs+".pending"));await p.Click(Inside(rs+".save"));
            await p.Wait(Inside("!"+rs+".dirty&&!"+rs+".pending"));
            That(Frames(store).Count==revision,"Rig edit was not one revision");
        }
        static double[] Coordinates(JsonNode pose)=>pose["joints"]!.AsArray().SelectMany(j=>j!["worldMatrix"]!.AsArray()).Select(v=>v!.GetValue<double>()).ToArray();
        string moved="",expanded="",branchText="";
        JsonNode? branchFrame=null;
        JsonNode? childFrame=null;
        JsonNode? oldFrame=null,movedFrame=null;
        async Task OpenBones(Page page)
        {
            string Find(string selector)=>Inside("document.querySelector("+J(selector)+")");
            if((await page.Eval(Find("#finder")+".hidden"))!.GetValue<bool>())await page.Click(Find("#finder-toggle"));
            await page.Click(Find("#finder-areas [data-area=visual]"));
            await page.Fill(Find("#visual-kind"),"Bone");
            await page.Click(Find("[data-visual-source='"+rig+"']"));
            await page.Click(Find("[data-tree-joint=boom]"));
            await page.Wait(Key("mode")+".value==='bind'");
        }
        async Task<JsonNode> Middle(Page page,int revision)
        {
            await Sample(page,500);
            var sample=(await page.Eval(Inside(value)))!;
            That(sample["revision"].I()==revision&&sample["pose"]!["time"].D()==.5,"Stale middle frame");
            return sample;
        }
        static JsonNode JointAt(JsonNode frame,string name)=>frame["pose"]!["joints"]!.AsArray().Single(j=>j!["id"].S()==name)!;
        static bool SameFrame(JsonNode a,JsonNode b)=>new[]{"pose","projections","attachment","layers","actions","partSources","keyPose"}
            .All(k=>JsonNode.DeepEquals(a[k],b[k]));
        string promoted="",edited="";
        JsonNode? originalPose=null,editedAssembly=null;
        const string geometry="v 0 0 0\nv .55 0 0\nv 0 .25 0\nv 0 0 .42\nf 1 2 3\nf 1 3 4\nf 2 3 4\nf 1 4 2\n";
        var samples=new List<JsonNode>();
        string saved="",beforeSwap="",afterSwap="";
        async Task Source(Page page,string expected)
        {
            await page.Click(C("source"));
            await page.Wait(editor+".resourceRead?.item.id==="+J(expected)+"&&"+editor+".resourceOpen&&!!"+editor+".meshVisit");
            That(!(await page.Eval(editor+".resourceRead.editable"))!.GetValue<bool>(),"OBJ bytes writable");
            await page.Capture(Path.Combine(tools.Evidence,"mesh-source.png"));
            await page.Click(Button("resource-close"));await page.Wait(Inside("document.activeElement.dataset.part==='parts-source'"));
        }
        string Track(string name)=>Inside(rs+".rigEditor.panel.querySelector('[data-part=track-"+name+"]')");
        string pick=Track("mesh"),layer="",baseLayer="";
        async Task Choices(Page page)
        {
            await page.Click(Track("mesh-load"));
            await page.Wait(pick+".options.length===5&&!"+pick+".disabled");
            That((await page.Eval("((e)=>new Set([...e.options].map(o=>o.text)).size===5&&e.options[0].value===''&&"+
                "[...e.options].slice(1,4).every(o=>o.text.startsWith('base.obj'))&&e.options[4].value==='@all')("+pick+")"))!.GetValue<bool>(),
                "Expected the skeleton, three distinct confirmed layers and their combined preview");
        }
        async Task SkeletonOnly(Page page)
        {
            // The last confirmed sample stays cached. Inspect what the active lens draws.
            await page.Fill(pick,"");
            await page.Wait(Inside("!"+view+".busy")+"&&"+pick+".value===''&&"+
                Track("mesh-info")+".textContent===''&&"+Track("mesh-point")+".textContent===''");
        }
        async Task<JsonNode> Attached(Page page,string key,string seconds)
        {
            await page.Wait(Inside("!"+view+".busy&&"+view+".value?.motionMesh?.layer==="+J(key)+"&&"+view+".value.pose.time==="+seconds));
            return (await page.Eval(Inside(view+".value.motionAttachment.vertices")))!;
        }
        async Task<string> Surface(Page page,string control)=> (await page.Eval(control+".toDataURL()")).S();
        async Task Refuse(Page page,string key,int version)
        {
            var body=J(new{id=rig,action="Open",time=.5,plane="front",loop=false,motionMesh=new{layer=key,partVersion=version}});
            var code=await page.Eval(Inside("(async()=>{const res=await fetch(apiBase+'/api/rig/preview',{method:'POST',headers:{Authorization:'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},body:"+J(body)+"});return res.status})()"));
            That(code.I()==409,"Unapproved layer or stale version accepted "+code);
        }
        await using(var host=await StartHome(config))
        await using(var p=await Owner(host))
        {
            await p.Click(Button("resource-toggle"));await p.Wait(editor+".resources");
            async Task<string> Import(string name,string content,int revision)
            {
                string path=Path.Combine(tools.Root,name);File.WriteAllText(path,content);
                await p.ChooseFile("#resource-file",path);
                await p.Wait(editor+".resourceDraft!=null");string key=(await p.Eval(editor+".resourceDraft.id")).S();
                await p.Click(Button("resource-import"));
                await p.Wait(editor+".resources.revision==="+revision+"&&!"+editor+".resourceDraft&&!"+editor+".resourceSending");
                return key;
            }
            await p.Viewport(1440,1100);
            var first=await Import("base.obj",geometry,1);
            Directory.CreateDirectory(Path.Combine(tools.Root,"other"));
            var second=await Import(Path.Combine("other","base.obj"),geometry.Replace(".55",".95"),2);
            await p.Click(Button("resource-close"));
            await p.Click(C("load"));await p.Wait(C("mesh")+".options.length===3");
            That((await p.Eval("((e)=>e.options[1].text!==e.options[2].text&&[...e.options].slice(1).every(o=>o.text.startsWith('base.obj')))("+C("mesh")+")"))!.GetValue<bool>(),"Same-name mesh chooser");
            async Task Save(int revision)
            {
                await p.Wait(Inside(field+".dirty&&!"+field+".pending"));await p.Click(Inside(field+".save"));
                await p.Wait(Inside("!"+field+".dirty&&!"+field+".pending"));
                That(Frames(store).Count==revision&&host.Results==0,"Expected direct atomic Save only");
            }
            async Task<string> Add(string title,string owner,string joint)
            {
                await p.Fill(C("part"),"");await p.Fill(C("name"),title);await p.Fill(C("parent"),owner);
                await p.Fill(C("joint"),joint);await p.Fill(C("mesh"),first);await p.Click(C("add"));
                string key=(await p.Eval(C("part")+".value")).S();That(key.Length>0,"No part identity");return key;
            }
            string root=await Add("Frame","","base"),child=await Add("Tool",root,"clamp");
            await p.Fill(C("joint"),"boom");await p.Click(C("append"));
            await p.Fill(C("part"),root);await p.Click(C("remove"));
            That((await p.Eval(C("part")+".options.length")).I()==3&&(await p.Eval(C("parent")+".options.length")).I()==1,"Dropped child or allowed cycle");
            await p.Fill(C("part"),child);await p.Fill(C("parent"),"");await p.Click(C("update"));
            await p.Fill(C("parent"),root);await p.Click(C("update"));
            That(Frames(store).Count==0,"Part drafting wrote a revision");
            await Save(1);
            var prior=await Sample(p,1000);
            string doc=(await p.Eval(Inside(field+".saved.value"))).S();
            await p.Fill(C("layer"),prior["groups"]![1]!["layer"].S());await p.Fill(C("mesh"),second);
            await Source(p,first);
            That((await p.Eval(C("mesh")+".value")).S()==second,"Home replaced the staged candidate");
            await p.Click(C("inspect"));await p.Wait(C("geometry")+".textContent.includes('정점 4 · 삼각형 4')");
            await p.Eval(C("geometry")+".scrollIntoView({block:'start'})");await p.Capture(Path.Combine(tools.Evidence,"mesh-details.png"));
            await p.Click(C("revert"));
            That((await p.Eval(C("mesh")+".value")).S()==first&&(await p.Eval(Inside(field+".input.value"))).S()==doc&&Frames(store).Count==1,"Selection leaked through cancel");
            await p.Fill(C("mesh"),second);await p.Click(C("replace"));await p.Wait(Inside(field+".dirty"));
            await Source(p,second);
            Console.WriteLine("r1 Home exact same-name OBJ source, staged selection retained, inspect 4v/4f, cancel, draft roundtrip");
            That(JsonNode.DeepEquals(prior,await Sample(p,1000)),"Draft disclosed by preview");
            // Enter Motion through the real Home visual catalog with a parked Part draft.
            string Find(string css)=>Inside("document.querySelector("+J(css)+")");
            if((await p.Eval(Find("#finder")+".hidden"))!.GetValue<bool>())await p.Click(Find("#finder-toggle"));
            await p.Click(Find("#finder-areas [data-area=visual]"));await p.Fill(Find("#visual-kind"),"Motion");
            await p.Click(Find("[data-visual-source='"+rig+"']"));await p.Wait(Inside(rs+"?.rigEditor"));
            await p.Fill(Key("action"),"Open");await p.Fill(Key("joint"),"clamp");
            await Pose(p,"1");await Choices(p);
            layer=prior["groups"]![1]!["layer"].S();baseLayer=prior["groups"]![0]!["layer"].S();
            var oldVersion=(await p.Eval(Inside(field+".saved.version"))).I();
            await p.Fill(pick,layer);
            That(JsonNode.DeepEquals(await Attached(p,layer,"1"),Slice(prior,1))&&Frames(store).Count==1,"Motion showed an unsaved Part");
            await Refuse(p,"unknown",oldVersion);
            await p.Eval(Inside("focusPanel("+field+".row,true)"));
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            await Save(2);
            if(host.Trace is { } trace)
            {
                string log=System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains("execve(")&&!log.Contains("csc.dll")&&!log.Contains(source+"/")&&!log.Split('\n').Any(line=>line.Contains(".dll")&&line.Contains(tools.Root+"/")),"Save used source or compiler");
            }
            saved=(await p.Eval(Inside(field+".saved.value"))).S();
            await p.Wait(pick+".value===''&&"+pick+".disabled");
            await Refuse(p,layer,oldVersion);
            var before=Parse(doc);before["parts"]![1]!["layers"]![0]!["mesh"]=Parse(saved)["parts"]![1]!["layers"]![0]!["mesh"]!.DeepClone();
            That(JsonNode.DeepEquals(before,Parse(saved))&&Parse(saved)["parts"]![1]!["parent"].S()==root,"Replacement lost stable identity or changed another binding");
            foreach(int t in new[]{0,500,1000})samples.Add(await Sample(p,t));
            JsonNode Slice(JsonNode mesh,int group)=>new JsonArray(mesh["vertices"]!.AsArray().Skip(group*4).Take(4).Select(v=>v!.DeepClone()).ToArray());
            That(JsonNode.DeepEquals(Slice(samples[0],0),Slice(samples[2],0))&&!JsonNode.DeepEquals(Slice(samples[0],1),Slice(samples[2],1))&&
                JsonNode.DeepEquals(prior["groups"],samples[2]["groups"])&&JsonNode.DeepEquals(Slice(prior,0),Slice(samples[2],0))&&
                !JsonNode.DeepEquals(Slice(prior,1),Slice(samples[2],1))&&JsonNode.DeepEquals(Slice(prior,2),Slice(samples[2],2)),"Incorrect local or world binding");
            That((await p.Eval(Inside("new Set([..."+ui+".panel.querySelectorAll('canvas')].map(c=>c.toDataURL())).size"))).I()==3,"Expected three distinct raster outputs");
            string remove=J(new{id="assembly",revision=2,command=Guid.NewGuid().ToString("N"),operation="remove",resource=second});
            var denied=await p.Eval("(async()=>{const r=await fetch('/home/resources/layout',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(remove)+"});return r.status})()");
            That(denied.I()==409,"Referenced tool could be removed");
            // Simulate an invalid/stale recovered draft via the normal field.
            // No raw native file editor or special submit route is exposed.
            foreach(string issue in new[]{"cycle","joint","hash","layer"})
            {
                var invalid=Parse(saved);var parts=invalid["parts"]!;
                var layers=parts[1]!["layers"]!;
                switch(issue)
                {
                    case "cycle":parts[0]!["parent"]=child;break;
                    case "joint":layers[0]!["joint"]="Missing";break;
                    case "hash":layers[0]!["mesh"]!["hash"]=new string('0',64);break;
                    case "layer":layers[1]!["id"]=layers[0]!["id"].S();break;
                }
                string draft=invalid.ToJsonString();
                await p.Fill(Inside(field+".input"),draft);await p.Click(Inside(field+".save"));
                await p.Wait(Inside("!"+field+".pending&&"+field+".dirty"));
                That(Frames(store).Count==2&&(await p.Eval(Inside(field+".input.value"))).S()==draft,"Invalid "+issue+" persisted or draft lost");
                await p.Click(Inside(field+".reset"));await p.Wait(Inside("!"+field+".dirty"));
            }
            await Sample(p,1000);
            await p.Click(C("top"));await p.Wait(editor+".resourceDraft?.file.name.endsWith('-top-1000.png')");
            That((await p.Eval(editor+".resources.revision")).I()==2&&Frames(store).Count==2,"Unexpected auto-confirm");
            await p.Click(Button("resource-cancel"));await p.Click(Button("resource-close"));
            await OpenRig(p);
            string oldRig=(await p.Eval(Inside(rs+".saved.value"))).S();
            await Choices(p);await Pose(p,"0.5");
            await p.Click(Key("free-toggle"));await p.Fill(Key("free-source"),"sample");

            var plain=await Surface(p,Track("projection"));var wire=await Surface(p,Key("free"));
            await p.Fill(pick,baseLayer);
            That(JsonNode.DeepEquals(await Attached(p,baseLayer,"0.5"),Slice(samples[1],0)),"Wrong stationary layer");
            await p.Fill(pick,layer);
            That(JsonNode.DeepEquals(await Attached(p,layer,"0.5"),Slice(samples[1],1)),"Wrong moving layer");
            string meshPhoto=await Surface(p,Track("projection")),meshWire=await Surface(p,Key("free"));
            That(plain!=meshPhoto&&wire!=meshWire,"Missing confirmed Mesh pixels after framing the sampled joints");
            await p.Click(Key("free-fit"));
            That(meshWire==await Surface(p,Key("free")),"Selection did not frame the new Mesh");
            await p.Eval(pick+".scrollIntoView({block:'center'})");
            await p.Capture(Path.Combine(tools.Evidence,"motion-selection.png"));
            await p.Eval(Key("free")+".scrollIntoView({block:'center'})");
            await p.Capture(Path.Combine(tools.Evidence,"mesh-wire.png"));
            await p.Eval(Track("projection")+".scrollIntoView({block:'center'})");
            await p.Capture(Path.Combine(tools.Evidence,"motion-mesh.png"));
            await p.Click(Track("inspect"));
            await p.Wait(Key("free-source")+".value==='edit'");
            await p.Click(Inside(rs+".rigEditor.panel.querySelector('[data-part=motion-return]')"));
            await p.Wait(Inside("!"+view+".busy")+"&&"+Key("free-source")+".value==='sample'");
            That(meshPhoto==await Surface(p,Track("projection"))&&meshWire==await Surface(p,Key("free"))&&
                (await p.Eval(pick+".value")).S()==layer,"Layer, camera or time lost on return");
            await p.Click(Track("mesh-edit"));await p.Wait(C("motion-return")+"?.hidden===false&&"+C("layer")+".value==="+J(layer));
            await p.Fill(C("joint-search"),"Twin");
            await p.Wait(C("joint")+".options.length===3&&"+C("joint")+".value===''");
            await p.Fill(C("joint"),"tower");
            await p.Wait(C("geometry")+".textContent.includes('Twin · tower')&&"+C("geometry")+".querySelector('canvas')");
            await p.Click(C("revert"));await p.Wait(C("joint")+".value==='clamp'&&"+C("joint-search")+".value===''");
            await p.Click(C("motion-return"));await p.Wait(C("motion-return")+".hidden&&"+Inside("!"+view+".busy"));
            That(meshPhoto==await Surface(p,Track("projection"))&&meshWire==await Surface(p,Key("free"))&&
                 (await p.Eval(Inside(field+".input.value"))).S()==saved,"Cancel changed attachment, plane or free camera");
            Console.WriteLine("Open 0.5s → exact Part layer, Twin tower inspect → cancel and original confirmed projection/free camera");
            await p.Fill(Track("plane"),"side");
            await p.Click(Track("load"));await p.Wait(Inside(rs+".rigEditor.views[1].value!=null"));
            await p.Fill(timeline,"0.5");
            await p.Wait(Inside(rs+".rigEditor.views[1].value?.pose?.time===0.5&&!"+rs+".rigEditor.views[1].busy"));
            That(JsonNode.DeepEquals(await p.Eval(Inside(rs+".rigEditor.views[1].value.motionAttachment.vertices")),Slice(samples[1],1))&&
                meshPhoto!=await Surface(p,Track("projection")),"Side pose or projection mismatch");
            await p.Fill(Track("plane"),"front");
            await SkeletonOnly(p);
            That(meshWire!=await Surface(p,Key("free")),"Wire still drawn on deselect");
            var noWire=await Surface(p,Key("free"));
            await p.Fill(pick,layer);await Attached(p,layer,"0.5");
            That(meshWire==await Surface(p,Key("free")),"Re-select did not restore wire");
            await SkeletonOnly(p);
            That(noWire==await Surface(p,Key("free")),"Skeleton-only view not restored");
            That(plain==await Surface(p,Track("projection")),"Deselect did not restore skeleton");
            await p.Fill(Key("free-source"),"edit");await p.Click(Key("free-toggle"));
            await p.Fill(pick,layer);
            foreach(var (seconds,index) in new[]{("0",0),("0.5",1),("1",2)}){
                await p.Fill(timeline,seconds);
                That(JsonNode.DeepEquals(await Attached(p,layer,seconds),Slice(samples[index],1)),"Part and Motion differ at "+seconds);
            }
            That(Frames(store).Count==2&&!(await p.Eval(Inside(rs+".dirty||"+field+".dirty")))!.GetValue<bool>(),"Navigation changed documents");
            Console.WriteLine("Motion: same-name OBJ, rejected missing and stale layer, only confirmed Part replacement, 0/0.5/1s matched Part vertices; front, side, free wire and source return; skeleton restored.");
            await Pose(p,"1");await p.Fill(Key("key-id"),"Raised");await p.Click(Key("promote"));
            That(!(await p.Eval(Inside(rs+".dirty")))!.GetValue<bool>(),"Promoted an endpoint");
            var lhs=Coordinates(await Pose(p,"0.15"));var rhs=Coordinates(await Pose(p,"0.75"));
            originalPose=await Pose(p,"0.35");
            await p.Eval(Inside("(()=>{window.rigPosts=[];const original=window.fetch;window.fetch=(url,options)=>{if(options?.method==='POST'&&options.body)rigPosts.push({url,body:JSON.parse(options.body)});return original(url,options)}})()"));
            await p.Fill(Key("key-id"),"Closed");await p.Click(Key("promote"));
            That(!(await p.Eval(Inside(rs+".dirty")))!.GetValue<bool>(),"Duplicate key accepted");
            await p.Fill(Key("key-id"),"Raised");await p.Click(Key("promote"));
            await p.Wait(Inside(rs+".dirty"));promoted=(await p.Eval(Inside(rs+".input.value"))).S();
            That((await p.Eval(Inside("rigPosts.length===0")))!.GetValue<bool>()&&Frames(store).Count==2,"Promotion transmitted a draft");
            var motion=Parse(promoted)["actions"]![1]!;
            That(motion["keyPoses"]![1]!["id"].S()=="Raised"&&motion["deltas"]!.AsArray().Count==3&&
                motion["deltas"]![0]!["to"].S()=="Raised"&&motion["deltas"]![1]!["from"].S()=="Raised"&&
                motion["deltas"]![0]!["duration"]!.GetValue<double>()==.35,"Split or identity incorrect");
            foreach(var j in originalPose["joints"]!.AsArray())
                That(JsonNode.DeepEquals(j!["local"],motion["keyPoses"]![1]!["transforms"]![j["id"].S()]),"Non-local transform in promoted pose");
            long saveStart=host.Trace is null?0:new FileInfo(host.Trace).Length;
            await SaveRig(p,3);
            if(host.Trace is { } promotionTrace)
            {
                string log=System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(promotionTrace).AsSpan((int)saveStart));
                That(!log.Contains("execve(")&&!log.Contains("csc.dll")&&!log.Contains(source+"/")&&!log.Split('\n').Any(line=>line.Contains(".dll")&&line.Contains(tools.Root+"/")),"Promotion Save used source or compiler");
            }
            That((await p.Eval(Inside("rigPosts.some(r=>r.url.endsWith('/api/propose'))&&rigPosts.filter(r=>r.url.endsWith('/api/propose')).every(r=>Object.keys(r.body).every(k=>['id','field','version','basis'].includes(k)))")))!.GetValue<bool>(),"Draft leaked in proposal");
            foreach(var (time,expected) in new[]{("0.15",lhs),("0.35",Coordinates(originalPose)),("0.75",rhs)})
            {
                var actual=Coordinates(await Pose(p,time));
                That(actual.Length==expected.Length&&actual.Zip(expected).All(pair=>Math.Abs(pair.First-pair.Second)<.00002),"Motion changed during subdivision at "+time);
            }
            // Undo the entire insertion, including both delta fragments, then
            // reapply it. Reject a preview still bound to the previous version.
            await p.Click(Key("undo"));await p.Wait(Inside(rs+".dirty"));
            That((await p.Eval(Inside(rs+".input.value"))).S()==oldRig,"Did not recover the exact pre-split Rig");
            await SaveRig(p,4);
            await p.Fill(Key("key-id"),"Stale");await p.Click(Key("promote"));
            That(!(await p.Eval(Inside(rs+".dirty")))!.GetValue<bool>(),"Promoted a stale preview");
            await p.Click(Key("undo"));await p.Wait(Inside(rs+".dirty"));
            That((await p.Eval(Inside(rs+".input.value"))).S()==promoted,"Did not recover the exact split");
            await SaveRig(p,5);
            await p.Fill(Key("action"),"Open");
            await p.Fill(Key("joint"),"clamp");await p.Fill(Key("pose"),"Raised");
            // Derive the grab point from the engine's confirmed world pose independently of the editor.
            var points=originalPose["joints"]!.AsArray().Select(j=>j!["worldPosition"]!).ToArray();
            var clamp=originalPose["joints"]!.AsArray().Single(j=>j!["id"].S()=="clamp")!["worldPosition"]!;
            var xs=points.Select(v=>v[0].D());var ys=points.Select(v=>v[1].D());
            double scale=Math.Min(198/Math.Max(.5,xs.Max()-xs.Min()),122/Math.Max(.5,ys.Max()-ys.Min()));
            double x=120+scale*(clamp[0].D()-(xs.Min()+xs.Max())/2),y=82-scale*(clamp[1].D()-(ys.Min()+ys.Max())/2);
            string front=Inside(rs+".rigEditor.panel.querySelector('[data-authored-plane=front]')");
            await DragJoint(p,front,x,y,-12,10,false);
            await p.Wait(Inside(rs+".dirty"));
            var direct=await Pose(p,"0.35");
            await p.Wait(pick+".disabled");await Choices(p);await p.Fill(pick,layer);
            var meshBefore=await Attached(p,layer,"0.35");
            That(JsonNode.DeepEquals(meshBefore[0],clamp),"Unsaved Rig changed confirmed Mesh origin");
            That(Coordinates(direct).SequenceEqual(Coordinates(originalPose))&&Frames(store).Count==5,"Draft movement leaked to approved pose");
            // The native parent rotates around Z. Keep the prior XY move,
            // then edit the same key along its local Z in the perspective view.
            await p.Click(Key("free-toggle"));await p.Click(Key("free-focus"));
            var priorZ=(await p.Eval("Number("+Key("translation-2")+".value)")).D();
            await AxisDrag(p,Key("free"),System.Numerics.Vector3.UnitZ,.116f);
            var newZ=(await p.Eval("Number("+Key("translation-2")+".value)")).D();
            That(Math.Abs(newZ-Math.Round((priorZ+.116)*10)/10)<.00001,"Free key Z "+priorZ+" → "+newZ);
            That(Coordinates(await Pose(p,"0.35")).SequenceEqual(Coordinates(originalPose))&&Frames(store).Count==5,"Free key leaked before Save");
            await p.Capture(Path.Combine(tools.Evidence,"axis-key.png"));
            await p.Click(Key("free-toggle"));
            Console.WriteLine($"3D Raised key Z {priorZ} → {newZ}, native 0.35s unchanged at r5");


            edited=(await p.Eval(Inside(rs+".input.value"))).S();await SaveRig(p,6);
            var updated=await Pose(p,"0.35");
            await RaisedTime(p);
            await p.Wait(pick+".disabled");await Choices(p);await p.Fill(pick,layer);
            That(JsonNode.DeepEquals((await Attached(p,layer,"0.35"))[0],updated["joints"]!.AsArray().Single(j=>j!["id"].S()=="clamp")!["worldPosition"]),
                "Saved Raised key did not move attached mesh");
            var now=updated["joints"]!.AsArray().Single(j=>j!["id"].S()=="clamp")!["worldPosition"]!;
            That(Math.Abs((now[0].D()-clamp[0].D())*scale+12)<1.6&&Math.Abs((now[1].D()-clamp[1].D())*scale+10)<1.6&&host.Results==0,
                "Projected movement not preserved by native pose "+now+" before "+clamp);
            That(Math.Abs(now[2].D()-clamp[2].D()-newZ+priorZ)<.00002,"Committed native Z did not follow free movement");
            Console.WriteLine("Home Raised 0.35s clamp world movement in projection px "+J(new[]{(now[0].D()-clamp[0].D())*scale,(now[1].D()-clamp[1].D())*scale})+" confirmed r6 only");
            await p.Eval(Inside("openObject("+J(id)+")"));
            editedAssembly=await Sample(p,1000);
            That(Slice(editedAssembly,1).AsArray().Zip(Slice(samples[2],1).AsArray()).All(pair=>
                pair.First!.AsArray().Zip(pair.Second!.AsArray()).All(coord=>Math.Abs(coord.First.D()-coord.Second.D())<.00002)),
                "Motion did not return to the original endpoint after the inserted key");
        }
        Directory.Move(source,source+"-offline");
        await using(var host=await StartHome(config))
        await using(var p=await Owner(host))
        {
            await OpenRig(p);
            That((await p.Eval(Inside(rs+".saved.value"))).S()==edited,"Restart lost key edit");
            await p.Fill(Key("action"),"Open");
            await Pose(p,"0.35");await RaisedTime(p);
            That((await p.Eval(pick+".value")).S()=="","Personal Mesh selection persisted in project");
            await Choices(p);await p.Fill(pick,layer);
            var resumed=await Attached(p,layer,"0.35");
            That(JsonNode.DeepEquals(resumed[0],(await Pose(p,"0.35"))["joints"]!.AsArray().Single(j=>j!["id"].S()=="clamp")!["worldPosition"]),"Restart layer mismatch");
            await p.Eval(timeline+".scrollIntoView({block:'center'})");
            await p.Capture(Path.Combine(tools.Evidence,"motion-restart.png"));
            await p.Click(Key("undo"));await p.Wait(Inside(rs+".dirty"));
            That((await p.Eval(Inside(rs+".input.value"))).S()==promoted&&Frames(store).Count==6,"Undo did not restore exact prior draft");
            await SaveRig(p,7);
            That(Coordinates(await Pose(p,"0.35")).Zip(Coordinates(originalPose!)).All(pair=>Math.Abs(pair.First-pair.Second)<.00002),"Undo lost sampled pose");
            await p.Wait(pick+".disabled");await Choices(p);await p.Fill(pick,layer);
            var undone=await Attached(p,layer,"0.35");
            That(!JsonNode.DeepEquals(undone,resumed)&&JsonNode.DeepEquals(undone[0],originalPose!["joints"]!.AsArray().Single(j=>j!["id"].S()=="clamp")!["worldPosition"]),"Inverse lost Part attachment");
            Console.WriteLine("Raised 0.35s confirmed layer followed saved clamp, offline restart and direct inverse");
            await p.Click(Key("undo"));await p.Wait(Inside(rs+".dirty"));
            That((await p.Eval(Inside(rs+".input.value"))).S()==edited,"Inverse did not restore edited key");
            await SaveRig(p,8);
            await p.Eval(Inside("openObject("+J(id)+")"));await p.Wait(Inside(ui+"?.parts"));
            That((await p.Eval(Inside(field+".saved.value"))).S()==saved&&JsonNode.DeepEquals(editedAssembly,await Sample(p,1000)),"Offline replay changed assembly");
            await p.Click(C("obj"));await p.Wait(editor+".resourceDraft?.file.name.endsWith('.obj')");
            string output=(await p.Eval(editor+".resourceDraft.file.text()")).S();
            That(output.Contains("f 5 6 7\n")&&output.Contains("f 9 10 11\n"),"Wrong combined face offsets");
            await p.Click(Button("resource-cancel"));await p.Click(Button("resource-close"));
            oldFrame=await Middle(p,8);
            await OpenBones(p);
            string Parent()=>Key("parent");
            await p.Wait(Parent()+".value==='tower'");
            // A bad recovered draft must fail at the native boundary even without a selector.
            foreach(string invalid in new[]{"clamp","missing","boom",""}){
                var broken=Parse(edited);
                broken["joints"]!.AsArray().Single(j=>j!["id"].S()=="boom")!["parent"]=invalid==""?null:invalid;
                string text=broken.ToJsonString();
                await p.Fill(Inside(rs+".input"),text);await p.Click(Inside(rs+".save"));
                await p.Wait(Inside("!"+rs+".pending&&"+rs+".dirty"));
                That(Frames(store).Count==8&&(await p.Eval(Inside(rs+".input.value"))).S()==text,"Invalid parent committed or lost");
                await p.Click(Inside(rs+".reset"));await p.Wait(Inside("!"+rs+".dirty"));
            }
            await p.Fill(Key("bind-translation-2"),"0.25");
            await p.Fill(Parent(),"counterweight");
            var expectedRig=Parse(edited);
            var movedJoint=expectedRig["joints"]!.AsArray().Single(j=>j!["id"].S()=="boom")!;
            movedJoint["parent"]="counterweight";movedJoint["bind"]!["translation"]![2]=0.25;
            moved=(await p.Eval(Inside(rs+".input.value"))).S();
            That(JsonNode.DeepEquals(expectedRig,Parse(moved))&&SameFrame(oldFrame,await Middle(p,8))&&Frames(store).Count==8,
                "Reparent changed local poses, other data or the approved frame before Save");
            await p.Click(Inside("document.querySelector('[data-tree-joint=counterweight]')"));
            await p.Wait(Inside("![...document.querySelector('[data-part=rig-parent]').options].some(o=>['boom','clamp'].includes(o.value))"));
            await p.Click(Inside("document.querySelector('[data-tree-joint=boom]')"));
            await p.Eval(Parent()+".scrollIntoView({block:'center'})");
            await p.Capture(Path.Combine(tools.Evidence,"parent-draft.png"));
            await SaveRig(p,9);
            movedFrame=await Middle(p,9);
            foreach(var name in new[]{"base","tower","counterweight","boom","clamp"}){
                var a=JointAt(oldFrame,name);var z=JointAt(movedFrame,name);
                That(JsonNode.DeepEquals(a["local"],z["local"]),"Reparent rewrote local key "+name);
                var delta=Enumerable.Range(0,3).Select(i=>z["worldPosition"]![i].D()-a["worldPosition"]![i].D()).ToArray();
                double[] expectedOffset=name is "boom" or "clamp"?[-.5,.1,-.5]:[0,0,0];
                That(delta.Zip(expectedOffset).All(pair=>Math.Abs(pair.First-pair.Second)<.00002),"Wrong world position "+name);
                foreach(string plane in new[]{"front","side"}){
                    var point=movedFrame["projections"]![plane]!["joints"]!.AsArray().Single(j=>j!["id"].S()==name)!;
                    That(point["x"].D()==z["worldPosition"]![plane=="front"?0:2].D()&&point["y"].D()==z["worldPosition"]![1].D(),"Wrong projection "+plane);
                }
            }
            That(JsonNode.DeepEquals(oldFrame["attachment"]!["groups"],movedFrame["attachment"]!["groups"])&&
                !JsonNode.DeepEquals(oldFrame["attachment"]!["vertices"],movedFrame["attachment"]!["vertices"])&&
                (await p.Eval(Inside(field+".saved.value"))).S()==saved&&host.Results==0,"Part binding lost or not moved");
            Console.WriteLine("r8 → r9 boom parent tower → counterweight with bind Z=0.25; Open 0.5s local poses identical, boom and clamp world delta (-0.5,0.1,-0.5), front and side checked");
        }
        await using(var host=await StartHome(config))
        await using(var p=await Owner(host))
        {
            await OpenBones(p);
            await p.Wait(Key("parent")+".value==='counterweight'&&"+Key("bind-translation-2")+".value==='0.25'");
            That((await p.Eval(Inside(rs+".saved.value"))).S()==moved&&(await p.Eval(Inside(field+".saved.value"))).S()==saved&&
                SameFrame(movedFrame,await Middle(p,9)),"Restart lost parent, bind, motion or Part");
            await p.Click(Key("undo"));await p.Wait(Inside(rs+".dirty"));
            That((await p.Eval(Inside(rs+".input.value"))).S()==edited&&SameFrame(movedFrame,await Middle(p,9)),"Undo changed live frame early");
            await SaveRig(p,10);
            That(SameFrame(oldFrame,await Middle(p,10)),"Undo did not recover both planes and original mesh");
            await p.Click(Key("undo"));await p.Wait(Inside(rs+".dirty"));
            That((await p.Eval(Inside(rs+".input.value"))).S()==moved,"Inverse did not restore exact parent and bind");
            await SaveRig(p,11);
            That(SameFrame(movedFrame,await Middle(p,11)),"Inverse changed approved motion");
            Console.WriteLine("Home restarted offline at r9, explicit grouped inverse at r10 and original reparent at r11: exact projections and Part assembly");
            foreach(var joint in new[]{"Twig","Tip"}){
                await p.Click(Key("child"));await p.Fill(Key("child-name"),joint);await p.Click(Key("child-add"));
            }
            await p.Fill(Key("mode"),"key");await p.Fill(Key("translation-2"),"3.125");
            await p.Fill(Key("mode"),"bind");await SaveRig(p,12);
            branchText=(await p.Eval(Inside(rs+".saved.value"))).S();
            branchFrame=await Middle(p,12);
            await p.Click(C("load"));await p.Wait(C("joint")+".querySelector('[value=Tip]')!==null");
            await p.Fill(C("part"),Parse(saved)["parts"]![1]!["id"].S());
            await p.Fill(C("joint"),"Tip");await p.Click(C("append"));await p.Wait(Inside(field+".dirty"));
            var partDraft=(await p.Eval(Inside(field+".input.value"))).S();
            await p.Click(Inside("[...windows.get("+J(id)+").header.querySelectorAll('button')].find(b=>b.textContent==='닫기')"));
            await p.Wait(Inside("!windows.has("+J(id)+")"));
            await p.Fill(Key("joint"),"Twig");await p.Click(Key("remove"));
            await p.Wait(Key("remove-status")+".textContent.includes('Tip')&&"+Key("remove-apply")+".hidden");
            await p.Click(Key("remove-cancel"));
            await p.Eval(Inside("openObject("+J(id)+")"));await p.Wait(Inside(field+"?.dirty"));
            That((await p.Eval(Inside(field+".input.value"))).S()==partDraft&&Frames(store).Count==12,"Closed Part draft lost");
            await p.Click(Inside(field+".reset"));await p.Wait(Inside("!"+field+".dirty"));
            await p.Click(Key("remove"));await p.Wait("!"+Key("remove-apply")+".hidden");
            await p.Click(Key("remove-apply"));await p.Wait(Key("joint")+".value==='boom'");
            That((await p.Eval(Inside(rs+".input.value"))).S()==moved&&SameFrame(branchFrame,await Middle(p,12)),
                "Deleting Twig must preserve both motions exactly and keep the confirmed preview until Save");
            await SaveRig(p,13);
            That(SameFrame(movedFrame,await Middle(p,13))&&(await p.Eval(Inside(field+".saved.value"))).S()==saved,
                "Dangling joint values or changed assembly");
            Console.WriteLine("r12 closed private Tip attachment blocks Twig. r13 deletion removes only Twig/Tip from 2 motions / 6 keys, exact prior Rig, Part and all views.");
        }
        await using(var host=await StartHome(config))
        await using(var p=await Owner(host))
        {
            await OpenBones(p);
            That((await p.Eval(Inside(rs+".saved.value"))).S()==moved&&SameFrame(movedFrame,await Middle(p,13)),
                "Restart lost subtree deletion");
            await p.Click(Key("undo"));await p.Wait(Inside(rs+".dirty"));
            That((await p.Eval(Inside(rs+".input.value"))).S()==branchText&&SameFrame(movedFrame,await Middle(p,13)),
                "Restoring the subtree must be an exact private draft");
            await SaveRig(p,14);That(SameFrame(branchFrame,await Middle(p,14)),"Restored pose or assembly differs");
            // Keep a real r14 choice visible through confirmed subtree removal.
            await p.Click(C("load"));await p.Wait(C("joint")+".querySelector('[value=Tip]')");
            await p.Fill(C("part"),Parse(saved)["parts"]![1]!["id"].S());
            await p.Fill(C("joint"),"Tip");
            var picture=C("geometry")+".querySelector('canvas')";
            await p.Wait(picture+"&&"+C("geometry")+".textContent.includes('Tip')");
            await p.Click(Key("undo"));await p.Wait(Inside(rs+".dirty"));
            await SaveRig(p,15);
            await p.Wait("!"+picture);
            await p.Fill(C("joint"),"Tip");
            await p.Wait(C("geometry")+".textContent.includes('확정 목록')&&!"+picture);
            await p.Click(C("replace"));await p.Wait(C("geometry")+".textContent.includes('확정 목록')");
            That((await p.Eval(Inside(field+".input.value"))).S()==saved&&Frames(store).Count==15,"Deleted joint replaced a layer");
            await p.Click(C("revert"));
            Console.WriteLine("r14 Tip preview removed at r15. Stale Tip selection and Apply refused, no Part write.");
            That(SameFrame(movedFrame,await Middle(p,15)),"Subtree re-delete failed");
            Console.WriteLine("r13 offline restart, r14 complete inverse including non-default Tip key, r15 re-delete verified in all projections");
            // Child creation is one Rig draft. The paired Part and both Motion
            // tracks must continue to resolve against the confirmed Rig only.
            await p.Click(Inside("document.querySelector('[data-tree-joint=boom]')"));
            await p.Fill(Key("mode"),"bind");await p.Click(Key("child"));
            await p.Fill(Key("child-name"),"Sensor");await p.Click(Key("child-add"));
            await p.Wait(Key("joint")+".value==='Sensor'&&"+Key("parent")+".value==='boom'");
            await p.Fill(Key("joint"),"boom");
            await p.Fill(Key("joint-name"),"회전 팔 Ω");
            await p.Fill(Key("joint"),"Sensor");
            await p.Wait(Key("parent")+".selectedOptions[0].textContent.includes('회전 팔 Ω')");
            expanded=(await p.Eval(Inside(rs+".input.value"))).S();
            var initial=Parse(J(new{translation=new[]{0,1,0},rotation=new[]{0,0,0,1},scale=new[]{1,1,1}}));
            var expectedChild=Parse(moved);
            expectedChild["joints"]!.AsArray().Single(j=>j!["id"].S()=="boom")!["name"]="회전 팔 Ω";
            expectedChild["joints"]!.AsArray().Add(new JsonObject{["id"]="Sensor",["parent"]="boom",["bind"]=initial.DeepClone()});
            int keyCount=0;
            foreach(var clip in expectedChild["actions"]!.AsArray())
            foreach(var pose in clip!["keyPoses"]!.AsArray()){
                pose!["transforms"]!["Sensor"]=initial.DeepClone();keyCount++;
            }
            That(keyCount==6&&JsonNode.DeepEquals(expectedChild,Parse(expanded))&&Frames(store).Count==15,
                "Child must populate every existing key without changing any old joint, curve or key");
            // The r14 list also has two OBJ entries. Wait for the r15 joint
            // list before sampling, since installing that list stops previews.
            await p.Click(C("load"));await p.Wait(C("mesh")+".options.length===3&&!"+C("joint")+".querySelector('[value=Tip]')");
            await p.Wait(C("joint")+".querySelector('[value=boom]').textContent==='boom'");
            That(!(await p.Eval(C("joint")+".querySelector('[value=Sensor]')!==null"))!.GetValue<bool>()&&
                 SameFrame(movedFrame,await Middle(p,15)),"Part choices or confirmed preview contained the draft");
            await p.Eval(Key("child")+".scrollIntoView({block:'center'})");
            await p.Capture(Path.Combine(tools.Evidence,"child-draft.png"));
            await SaveRig(p,16);
            await p.Fill(C("part"),Parse(saved)["parts"]![1]!["id"].S());
            await p.Fill(C("joint"),"tower");
            await p.Wait(C("geometry")+".textContent.includes('확정 목록')");
            await p.Click(C("replace"));await p.Wait(C("geometry")+".textContent.includes('확정 목록')");
            That((await p.Eval(Inside(field+".input.value"))).S()==saved&&Frames(store).Count==16,"Stale Rig list changed Part");
            await p.Click(C("revert"));
            Console.WriteLine("r16 stale r15 joint selection refused before staging a Part edit.");
            childFrame=await Middle(p,16);
            var sensor=JointAt(childFrame,"Sensor");
            var matrix=JointAt(childFrame,"boom")["worldMatrix"]!;
            That(JsonNode.DeepEquals(sensor["local"],initial)&&sensor["parent"].S()=="boom"&&
                Enumerable.Range(0,3).All(i=>Math.Abs(sensor["worldPosition"]![i].D()-matrix[12+i].D()-matrix[4+i].D())<.00002),
                "Child did not follow parent's native world transform");
            var stripped=childFrame.DeepClone();
            foreach(var plane in new[]{"front","side","top","pose"}){
                var joints=(plane=="pose"?stripped["pose"]:stripped["projections"]![plane])!["joints"]!.AsArray();
                var extra=joints.Single(j=>j!["id"].S()=="Sensor")!;
                if(plane!="pose")That(extra["x"].D()==sensor["worldPosition"]![plane=="side"?2:0].D()&&
                    extra["y"].D()==sensor["worldPosition"]![plane=="top"?2:1].D(),"Incorrect child projection "+plane);
                joints.Remove(extra);
            }
            That(SameFrame(movedFrame,stripped)&&(await p.Eval(Inside(field+".saved.value"))).S()==saved,
                "Adding child modified old skeleton, layers, or assembled Parts");
            Console.WriteLine("r16 Sensor on boom in 2 motions / 6 keys. At 0.5s unchanged preexisting transforms, layers and Part geometry, new local +Y follows parent on all three planes");
        }
        await using(var host=await StartHome(config))
        await using(var p=await Owner(host))
        {
            await OpenBones(p);
            await p.Click(Inside("document.querySelector('[data-tree-joint=Sensor]')"));
            await p.Wait(Key("parent")+".value==='boom'");
            That((await p.Eval(Inside(rs+".saved.value"))).S()==expanded&&SameFrame(childFrame,await Middle(p,16)),
                "Offline host restart lost new joint or keys");
            await p.Click(Key("undo"));await p.Wait(Inside(rs+".dirty"));
            That((await p.Eval(Inside(rs+".input.value"))).S()==moved&&SameFrame(childFrame,await Middle(p,16)),"Undo leaked early");
            await SaveRig(p,17);
            That(SameFrame(movedFrame,await Middle(p,17)),"Child inverse changed previously saved hierarchy");
            await p.Click(Key("undo"));await p.Wait(Inside(rs+".dirty"));
            That((await p.Eval(Inside(rs+".input.value"))).S()==expanded,"Inverse changed child keys");
            await SaveRig(p,18);
            That(SameFrame(childFrame,await Middle(p,18)),"Child reapply not exact");
            await p.Click(C("load"));await p.Wait(C("joint")+".querySelector('[value=Sensor]')!==null");
            await p.Wait(C("joint")+".querySelector('[value=boom]').textContent==='회전 팔 Ω · boom'");
            Console.WriteLine("r15 Part selector only boom. r16 boom name + Sensor, offline restart, r17 inverse and r18 exact redo. Confirmed Part option still addresses boom.");
            await p.Fill(C("action"),"Idle");await p.Fill(C("time"),"0.5");await p.Click(C("preview"));
            await p.Wait(Inside(value+"?.action==='Idle'&&"+value+".pose.time===0.5"));
            var idle=(await p.Eval(Inside(value+".pose")))!;
            That(JsonNode.DeepEquals(JointAt(childFrame,"Sensor")["local"],
                idle["joints"]!.AsArray().Single(j=>j!["id"].S()=="Sensor")!["local"]),"Second motion uses wrong initial child");
            await p.Fill(C("action"),"Open");
            Console.WriteLine("r16 new host offline; r17 full undo, r18 reapply. Sensor available as confirmed Part joint; Idle and Open sampled at 0.5s");

            await p.Eval(Inside("openObject("+J(id)+")"));
            string series=ui+".parts.samples",screen=ui+".panel.querySelector('[data-motion]')";
            await p.Fill(C("times"),"0,0.35,0.35");await p.Click(C("sequence"));
            That((await p.Eval(Inside(series+"===null")))!.GetValue<bool>(),"Repeated time accepted");
            await p.Fill(C("times"),"0,0.35,0.5,1");await p.Click(C("sequence"));
            await p.Wait(Inside(series+"?.length===4"));
            var sequence=(await p.Eval(Inside(series)))!.AsArray();
            That(sequence.All(item=>item!["revision"].I()==18)&&sequence[1]!["keyPose"].S()=="Raised","Mixed sequence revisions or key lost");
            samples=sequence.Select(s=>s!["attachment"]!).ToList();
            string first=(await p.Eval(Inside(screen+".toDataURL()"))).S();
            await p.Click(C("play"));await p.Wait(C("frame")+".value==='3'&&"+C("play")+".textContent==='3D 재생'");
            string last=(await p.Eval(Inside(screen+".toDataURL()"))).S();
            await p.Fill(C("yaw"),"75");
            That(first!=last&&last!=(await p.Eval(Inside(screen+".toDataURL()"))).S(),"Missing mesh playback or camera rotation");
            await p.Click(C("sheet-front"));await p.Wait(editor+".resourceDraft?.file.name==='frames-r18-front-4.png'");
            var result=await p.Eval("(async()=>{const image=await createImageBitmap("+editor+".resourceDraft.file);const c=document.createElement('canvas');c.width=320;c.height=220;const g=c.getContext('2d');const seen=new Set();for(let i=0;i<4;i++){g.clearRect(0,0,320,220);g.drawImage(image,-320*i,0);const rgba=g.getImageData(0,0,320,220).data;if(!rgba.some(n=>n))return false;seen.add(await resourceDigest(rgba))}return image.width===1280&&image.height===220?[...seen]:[]})()");
            That(result!.AsArray().Count==4&&Frames(store).Count==18,"PNG strip missing distinct frames or staging saved source");
            await p.Click(Button("resource-import"));await p.Wait(editor+".resources.revision===3&&!"+editor+".resourceDraft&&!"+editor+".resourceSending");
            await p.Click(Button("resource-close"));await p.Click(Button("include-resources"));
            await p.Fill(Button("run-target"),OperatingSystem.IsWindows()?"windows":"linux");await p.Click(Button("run"));
            await p.Wait(editor+".jobs.some(j=>j.state==='awaiting-approval')",120);
            string jobId=(await p.Eval(editor+".jobs.find(j=>j.state==='awaiting-approval').id")).S();var review=await host.Review(jobId);
            That(review["revision"].I()==18&&review["resourceRevision"].I()==3,"Wrong approved revisions");
            await host.Command("approve "+jobId+" "+review["approval"].S());string job=editor+".jobs.find(j=>j.id==="+J(jobId)+")";
            await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
            That((await p.Eval(job+".state")).S()=="completed","Run failed "+(await p.Eval(job+".message")).S());
            var artifact=await host.Artifact(jobId);
            string stdout=Parse(File.ReadAllText(Path.Combine(artifact,"reconstruction-receipt.json")))["stdout"].S();
            var evaluated=stdout.Split('\n').Where(line=>line.StartsWith("CHILD ")).Select(line=>Parse(line[6..])).ToArray();
            That(evaluated.Length==2&&evaluated.All(pose=>!pose.ToJsonString().Contains("Twig")&&!pose.ToJsonString().Contains("Tip"))&&JsonNode.DeepEquals(evaluated[0],idle)&&JsonNode.DeepEquals(evaluated[1],childFrame["pose"]),
                "Approved child motion differs from confirmed Idle or Open at 0.5s");
            var frames=stdout.Split('\n').Where(line=>line.StartsWith("FRAME ")).Select(line=>line[6..].Trim());
            That(frames.SequenceEqual(result.AsArray().Select(node=>node.S())),"Approved runtime frame pixels differ from Chromium");
            var measures=stdout.Split('\n').Where(line=>line.StartsWith("MEASURE ")).Select(line=>Parse(line[8..])).ToArray();
            That(measures.Length==2&&measures[0]["pixelsPerUnit"].D()==100&&measures[1]["pixelsPerUnit"].D()==50,"Missing strip measurements");
            foreach(var m in measures){
                double density=m["pixelsPerUnit"].D();
                That(m["unitWidth"].D()==320/density&&m["unitHeight"].D()==220/density&&
                    Math.Abs(m["pivotUnitsX"].D()-80/density)<1e-12&&Math.Abs(m["pivotUnitsY"].D()-165/density)<1e-12&&
                    m["originX"].I()==80&&m["originY"].I()==55&&m["hash"].S()==result[1].S(),"Sprite geometry altered strip pixels or pivot");
                Console.WriteLine("Part strip "+m.ToJsonString());
            }
            var results=stdout
                .Split('\n').Where(line=>line.StartsWith("PARTS ")).Select(line=>Parse(line[6..])).ToArray();
            That(results.Length==4&&samples.Zip(results).All(pair=>JsonNode.DeepEquals(pair.First,pair.Second)),"Standalone and editor assembly differ");
        }
        // Export the same saved revision from a fresh Home, with the large
        // three-plane sequence and its compiler process already released.
        await using(var host=await StartHome(config))
        {
            string exportId;
            JsonNode scope;
            await using(var page=await Owner(host,false))
            {
                await page.Click(Button("include-resources"));
                await page.Fill(Button("run-target"),"android");
                await page.Click(Button("runtime-export"));
                await page.Wait(editor+".jobs.some(j=>j.kind==='export'&&j.state==='awaiting-approval')",120);
                exportId=(await page.Eval(editor+".jobs.find(j=>j.kind==='export').id")).S();
                scope=await host.Review(exportId);
                That(scope["revision"].I()==18&&scope["resourceRevision"].I()==3,"Wrong Android Part revision");
            }
            // Export remains owned by Home after the initiating page closes.
            await host.Command("approve "+exportId+" "+scope["approval"].S());
            for(int tick=0;tick<1800&&host.Results==0&&host.FailureReason(exportId)=="";tick++)await Task.Delay(100);
            That(host.Results==1,"Android Part export failed "+host.FailureReason(exportId));
            That((await host.Result(exportId))["revision"].I()==18,"Android result revision");
            await using var p=await Owner(host,false);
            string mobile=editor+".jobs.find(j=>j.id==="+J(exportId)+")";
            await p.Wait("['completed','failed'].includes("+mobile+"?.state)",180);
            That((await p.Eval(mobile+".state")).S()=="completed","Android Part export failed "+await p.Eval(mobile+".message"));
            Console.WriteLine("r18 approved Android export completed in background, verified result in reopened Home.");
            string data=Path.Combine(scope["exportPath"].S(),"ProjectData");
            var expected=Parse(saved)["parts"]!.AsArray().SelectMany(part=>part!["layers"]!.AsArray()).Select(layer=>layer!["mesh"]!["id"].S()).ToHashSet();
            var rows=Parse(File.ReadAllText(Path.Combine(data,"project-resources.json")))["resources"]!.AsArray();
            That(expected.Count==2&&rows.Count==2&&rows.All(row=>row!["kind"].S()=="mesh")&&
                expected.SetEquals(Directory.GetFiles(Path.Combine(data,"assets")).Select(path=>Path.GetFileName(path)))&&Frames(store).Count==18,
                "Android closure must deduplicate shared Part meshes and omit the unlinked sprite strip");
        }
        await using(var host=await StartHome(config))
        await using(var p=await Owner(host))
        {
            await OpenBones(p);
            await p.Click(C("load"));await p.Wait(C("joint")+".querySelector('[value=Sensor]')!==null");
            // A newly confirmed attachment must prevent a later Rig-only
            // inverse from removing the referenced joint.
            var originalPart=Parse(saved)["parts"]![1]!;
            await p.Fill(C("part"),originalPart["id"].S());
            await p.Fill(C("joint"),"Sensor");await p.Click(C("append"));
            await p.Wait(Inside(field+".dirty"));await p.Click(Inside(field+".save"));
            await p.Wait(Inside("!"+field+".pending&&!"+field+".dirty"));
            That(Frames(store).Count==19,"Part link not saved");
            await p.Fill(Key("mode"),"bind");await p.Fill(Key("joint"),"Sensor");await p.Click(Key("remove"));
            await p.Wait(Key("remove-status")+".textContent.includes('Part')&&"+Key("remove-apply")+".hidden");
            await p.Click(Key("remove-cancel"));await p.Wait(Inside("!"+rs+".dirty"));
            await p.Click(Key("undo"));await p.Wait(Inside(rs+".dirty"));
            await p.Click(Inside(rs+".save"));await p.Wait(Inside("!"+rs+".pending&&"+rs+".dirty"));
            That(Frames(store).Count==19&&(await p.Eval(Inside(rs+".saved.value"))).S()==expanded,
                "An inverse orphaned a Part layer");
            await p.Click(Inside(rs+".reset"));await p.Wait(Inside("!"+rs+".dirty"));
            var linked=await Middle(p,19);
            That(linked["attachment"]!["groups"]!.AsArray().Count==4&&
                JsonNode.DeepEquals(linked["pose"],childFrame["pose"]),"New layer did not use the confirmed skeleton");
            Console.WriteLine("r19 Sensor referenced by explicit Part layer. Native Save refused a stranded reference, still four groups.");

            await p.Eval(Inside("focusPanel("+field+".row,true)"));
            beforeSwap=(await p.Eval(Inside(field+".saved.value"))).S();
            var intended=Parse(beforeSwap);var rowsToSwap=intended["parts"]!.AsArray();
            var a=rowsToSwap[0]!["layers"]![0]!;var b=rowsToSwap[1]!["layers"]![0]!;
            var priorA=a["mesh"]!.DeepClone();a["mesh"]=b["mesh"]!.DeepClone();b["mesh"]=priorA;
            foreach(var row in rowsToSwap.Take(2))
            {
                var item=row!["layers"]![0]!;
                await p.Fill(C("part"),row["id"].S());await p.Fill(C("layer"),item["id"].S());
                var priorDraft=(await p.Eval(Inside(field+".input.value"))).S();
                await p.Fill(C("mesh"),item["mesh"]!["id"].S());
                await p.Wait(C("geometry")+".querySelector('canvas')");
                That((await p.Eval(Inside(field+".input.value"))).S()==priorDraft&&Frames(store).Count==19,"Selecting OBJ applied or saved the swap");
                await p.Click(C("replace"));
                await p.Wait(Inside("JSON.parse("+field+".input.value).parts.find(x=>x.id==="+J(row["id"].S())+").layers[0].mesh.id==="+J(item["mesh"]!["id"].S())));
            }
            afterSwap=(await p.Eval(Inside(field+".input.value"))).S();
            await p.Click(C("undo"));await p.Wait(Inside(ui+".panel.textContent.includes('먼저 저장하거나 취소')"));
            That(JsonNode.DeepEquals(Parse(afterSwap),intended)&&Frames(store).Count==19,"Swap changed other bindings");
            await p.Click(Inside(field+".save"));await p.Wait(Inside("!"+field+".pending&&!"+field+".dirty"));
            That(Frames(store).Count==20,"Expected both replacements in one revision");
        }
        string rerouted="";
        async Task SavePart(Page page,int revision)
        {
            await page.Wait(Inside(field+".dirty&&!"+field+".pending"));
            await page.Click(Inside(field+".save"));await page.Wait(Inside("!"+field+".dirty&&!"+field+".pending"));
            That(Frames(store).Count==revision,"Expected one direct Part revision");
        }
        async Task GoToJoint(Page page,string joint)
        {
            await page.Click(Track("mesh-edit"));
            await page.Wait(C("motion-return")+"?.hidden===false&&"+C("layer")+".value==="+J(layer)+"&&"+C("joint")+".value==="+J(joint));
        }
        async Task<JsonNode> BackToPose(Page page,int revision)
        {
            await page.Click(C("motion-return"));await page.Wait(C("motion-return")+".hidden");
            await page.Wait(Inside("!"+view+".busy&&"+view+".value?.revision==="+revision+"&&"+view+".value?.action==='Open'"));
            return await Attached(page,layer,"0.5");
        }
        await using(var host=await StartHome(config))
        await using(var p=await Owner(host))
        {
            That((await p.Eval(Inside(field+".saved.value"))).S()==afterSwap,"Offline swap replay");
            await p.Click(C("load"));await p.Wait(C("mesh")+".options.length===3");
            await OpenRig(p);var pose20=await Pose(p,"0.5");
            async Task<JsonNode> CurrentLayer()
            {
                await p.Click(Track("mesh-load"));await p.Wait(pick+".options.length===6&&"+pick+".options[5].value==='@all'&&!"+pick+".disabled");
                await p.Fill(pick,layer);return await Attached(p,layer,"0.5");
            }
            Console.WriteLine("r20 after reboot, editable clip "+(await p.Eval(Key("action")+".value")).S()+", confirmed Open 0.5s");
            var swapped=await CurrentLayer();
            await p.Wait("!"+Track("projection")+".hidden");
            string raster20=await Surface(p,Track("projection"));
            await p.Eval(Inside("focusPanel("+field+".row,true)"));
            await p.Click(C("undo"));await p.Wait(Inside(field+".dirty"));
            That((await p.Eval(Inside(field+".input.value"))).S()==beforeSwap&&Frames(store).Count==20&&
                JsonNode.DeepEquals(swapped,await Attached(p,layer,"0.5")),"Undo must remain local until Save");
            await p.Click(Inside(field+".save"));await p.Wait(Inside("!"+field+".pending&&!"+field+".dirty"));
            await p.Wait(pick+".disabled");
            var reverted=await CurrentLayer();
            await p.Wait("!"+Track("projection")+".hidden");
            That(raster20!=await Surface(p,Track("projection")),"Restored geometry did not change the confirmed Motion canvas");
            Console.WriteLine("Visible Motion projection changed at Open 0.5s without switching the editable clip");
            That(Frames(store).Count==21&&JsonNode.DeepEquals(pose20,await Pose(p,"0.5"))&&!JsonNode.DeepEquals(swapped,reverted)&&
                JsonNode.DeepEquals(swapped[0],reverted[0]),"Inverse should preserve pose and reverse the change in geometry");
            Console.WriteLine("Home offline r20 two bindings / r21 grouped inverse, same Open 0.5s pose, clamp vertex 1 "+swapped[1]+" -> "+reverted[1]);
            await p.Eval(Inside("focusPanel("+field+".row,true)"));
            await p.Click(C("import"));await p.Wait(editor+".resourceOpen&&"+editor+".resources");
            string bad=Path.Combine(tools.Root,"invalid.obj");File.WriteAllText(bad,"v 0 0 0\nf 1 2 3\n");
            await p.ChooseFile("#resource-file",bad);await p.Wait(editor+".resourceDraft!=null");
            string invalid=(await p.Eval(editor+".resourceDraft.id")).S();
            await p.Click(Button("resource-import"));await p.Wait("!"+editor+".resourceDraft&&!"+editor+".resourceSending");
            await p.Click(Button("resource-close"));await p.Wait(Inside("document.activeElement.dataset.part==='parts-import'"));
            await p.Click(C("load"));await p.Wait(C("mesh")+".options.length===4");
            await p.Fill(C("part"),Parse(beforeSwap)["parts"]![1]!["id"].S());await p.Fill(C("layer"),layer);
            await p.Fill(C("mesh"),invalid);
            await p.Wait(C("geometry")+".textContent.includes('확인 실패')&&!"+C("geometry")+".querySelector('canvas')");
            await p.Click(C("replace"));
            await p.Wait(C("geometry")+".textContent.includes('확인 실패')");
            That((await p.Eval(Inside(field+".input.value"))).S()==beforeSwap&&Frames(store).Count==21&&
                File.ReadAllText(Path.Combine(tools.Root,"base.obj"))==geometry&&
                File.ReadAllText(Path.Combine(tools.Root,"other","base.obj"))==geometry.Replace(".55",".95"),"Invalid geometry changed the binding or source");
            // Only a parked private draft uses the third, compatible OBJ.
            await p.Click(C("import"));await p.Wait(editor+".resourceOpen&&"+editor+".resources");
            string spare=Path.Combine(tools.Root,"spare.obj");File.WriteAllText(spare,geometry.Replace(".55",".74"));
            await p.ChooseFile("#resource-file",spare);await p.Wait(editor+".resourceDraft!=null");
            string candidate=(await p.Eval(editor+".resourceDraft.id")).S();
            await p.Click(Button("resource-import"));await p.Wait("!"+editor+".resourceDraft&&!"+editor+".resourceSending");
            await p.Click(Button("resource-close"));await p.Wait(Inside("document.activeElement.dataset.part==='parts-import'"));
            await p.Click(C("load"));await p.Wait(C("mesh")+".options.length===5");
            await p.Fill(C("mesh"),candidate);await p.Click(C("replace"));await p.Wait(Inside(field+".dirty"));
            var parked=(await p.Eval(Inside(field+".input.value"))).S();
            await p.Fill(C("mesh"),invalid);
            await p.Wait(C("geometry")+".textContent.includes('확인 실패')");
            await p.Click(C("replace"));await p.Wait(C("geometry")+".textContent.includes('확인 실패')");
            await p.Click(C("revert"));
            That((await p.Eval(C("mesh")+".value")).S()==candidate&&(await p.Eval(Inside(field+".input.value"))).S()==parked&&
                 (await p.Eval(Inside(field+".saved.value"))).S()==beforeSwap&&Frames(store).Count==21,"Invalid OBJ or cancel overwrote a private layer");
            Console.WriteLine("r21 invalid replacement rejected on a dirty Part. Cancel restored the applied spare.obj draft, confirmed OBJ untouched.");
            await p.Click(C("source"));await p.Wait(editor+".resourceRead?.item.id==="+J(candidate)+"&&"+editor+".resourceOpen");
            await p.Click(Button("resource-close"));await p.Wait(Inside("document.activeElement.dataset.part==='parts-source'"));
            await p.Click(Inside("[..."+field+".row.card.querySelectorAll('button')].find(x=>x.textContent==='닫기')"));
            await p.Wait(Inside("!windows.has("+J(id)+")"));
            await p.Click(Button("resource-toggle"));await p.Wait(editor+".resourceOpen&&"+editor+".resourceSelected==="+J(candidate));
            await p.Click(Button("resource-remove"));await p.Click(Button("resource-layout-confirm"));
            await p.Wait(editor+".resourceStatus.includes('Part 초안')");
            await p.Click(Button("resource-layout-cancel"));await p.Click(Button("resource-close"));
            string Locate(string css)=>Inside("document.querySelector("+J(css)+")");
            if((await p.Eval(Locate("#finder")+".hidden"))!.GetValue<bool>())await p.Click(Locate("#finder-toggle"));
            await p.Click(Locate("#finder-areas [data-area=visual]"));await p.Fill(Locate("#visual-kind"),"Mesh");
            await p.Click(Locate("[data-visual-source='"+id+"']"));await p.Wait(Inside(field+"?.dirty"));
            That((await p.Eval(Inside(field+".input.value"))).S()==parked&&parked.Contains(candidate)&&Frames(store).Count==21,
                "Home Mesh reopen lost pending source");
            Console.WriteLine("Incompatible OBJ rejected before draft. Closed Part draft blocked removal of spare.obj, Finder Mesh reopened exact draft at r21.");
            pass("Home same-name OBJ exact source and return, preview, invalid shape veto, two-layer inverse and offline Motion");
            await p.Click(Inside(field+".reset"));await p.Wait(Inside("!"+field+".dirty"));
            if((await p.Eval(Locate("#finder")+".hidden"))!.GetValue<bool>())await p.Click(Locate("#finder-toggle"));
            await p.Click(Locate("#finder-areas [data-area=visual]"));await p.Fill(Locate("#visual-kind"),"Motion");
            await p.Click(Locate("[data-visual-source='"+rig+"']"));await p.Wait(Inside(rs+"?.rigEditor"));
            await Pose(p,"0.5");await CurrentLayer();
            await GoToJoint(p,"clamp");
            await p.Fill(C("joint-search"),"absent");await p.Click(C("replace"));
            await p.Wait(C("geometry")+".textContent.includes('확인 실패')");
            That((await p.Eval(Inside(field+".input.value"))).S()==beforeSwap,"Empty search changed Part");
            await p.Fill(C("joint-search"),"tWiN");
            await p.Wait(C("joint")+".options.length===3&&"+C("joint")+".value===''");
            await p.Fill(C("joint"),"counterweight");
            await p.Wait(C("geometry")+".textContent.includes('Twin · counterweight')&&"+C("geometry")+".querySelector('canvas')");
            That((await p.Eval(Inside(field+".input.value"))).S()==beforeSwap&&Frames(store).Count==21,"Selection applied itself");
            await p.Eval(C("joint")+".scrollIntoView({block:'center'})");
            await p.Capture(Path.Combine(tools.Evidence,"mesh-search.png"));
            await p.Click(C("replace"));await p.Wait(Inside(field+".dirty"));
            var expectedLayer=Parse(beforeSwap);
            expectedLayer["parts"]![1]!["layers"]![0]!["joint"]="counterweight";
            rerouted=(await p.Eval(Inside(field+".input.value"))).S();
            var raster21=await Surface(p,Track("projection"));
            That(JsonNode.DeepEquals(Parse(rerouted),expectedLayer)&&Frames(store).Count==21&&
                 JsonNode.DeepEquals(reverted,await BackToPose(p,21)),"Private edit leaked or touched a sibling");
            await p.Click(Track("mesh-edit"));await p.Wait(C("note")+".textContent.includes('다른 연결 초안')");
            That((await p.Eval(Inside(field+".input.value"))).S()==rerouted,"Stale layer replaced a draft");
            await SavePart(p,22);
            await p.Eval(Inside("focusPanel("+rs+".row,true)"));await CurrentLayer();
            await GoToJoint(p,"counterweight");
            var changed=await BackToPose(p,22);
            var target=pose20["joints"]!.AsArray().Single(j=>j!["id"].S()=="counterweight")!["worldPosition"];
            That(JsonNode.DeepEquals(changed[0],target)&&!JsonNode.DeepEquals(changed[0],reverted[0])&&
                JsonNode.DeepEquals(pose20,await p.Eval(Inside(view+".value.pose")))&&
                raster21!=await Surface(p,Track("projection")),"Wrong joint or time after explicit Save");
            Console.WriteLine("Open 0.5s r21 draft still clamp "+reverted[0]+" → r22 confirmed Twin counterweight "+changed[0]+" with unchanged Rig and 3 sibling layers");
        }
        await using(var host=await StartHome(config))
        await using(var p=await Owner(host))
        {
            That((await p.Eval(Inside(field+".saved.value"))).S()==rerouted,"Restart failed to replay Part reattachment");
            await OpenRig(p);var pose=await Pose(p,"0.5");
            await p.Click(Track("mesh-load"));await p.Wait(pick+".options.length===6&&"+pick+".options[5].value==='@all'");
            await p.Fill(pick,layer);var mesh=await Attached(p,layer,"0.5");
            JsonNode? Origin(string joint)=>pose["joints"]!.AsArray().Single(j=>j!["id"].S()==joint)!["worldPosition"];
            That(JsonNode.DeepEquals(mesh[0],Origin("counterweight")),"Restart used a sibling");
            await GoToJoint(p,"counterweight");
            await p.Click(C("undo"));await p.Wait(Inside(field+".dirty"));
            That((await p.Eval(Inside(field+".input.value"))).S()==beforeSwap&&Frames(store).Count==22,"Grouped inverse changed another layer");
            await SavePart(p,23);
            var inverse=await BackToPose(p,23);
            That(JsonNode.DeepEquals(inverse[0],Origin("clamp"))&&JsonNode.DeepEquals(pose,await p.Eval(Inside(view+".value.pose")))&&
                 File.ReadAllText(Path.Combine(tools.Root,"base.obj"))==geometry&&File.ReadAllText(Path.Combine(tools.Root,"other","base.obj"))==geometry.Replace(".55",".95"),
                 "Wrong confirmed attachment after inverse or changed source");
            Console.WriteLine("Offline host replay r22 counterweight "+mesh[0]+" → grouped inverse r23 clamp "+inverse[0]+" Open 0.5s");
            pass("Motion ↔ exact Part attachment search, twins, cancel, draft isolation, confirmed vertices, restart and inverse");
        }
        Same(source+"-offline",original);
        pass("native sampled KeyPose promotion, Bezier subdivision, edit and retained inverse on restart, shared sprite strip and 3D playback");
        pass("Home child creation across all keys, offline replay and inverse, both approved Motion samples, new Part link protects child");
        pass("Home reparent, preserved local keys and Part bindings, rejected invalid hierarchy, offline restart, grouped undo and approved frame equality");
        pass("native hierarchical Parts and independent layers, exact appearance swap, three co-sampled planes and OBJ, source-offline replay and approved CLR assembly");
    }
}
