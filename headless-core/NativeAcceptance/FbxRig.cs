using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public Task FbxRig()=>RootRig(true,true,fbx:true);

    // Hand-built FBX Binary records. Children precede parents and share a
    // display name. Two IDs differ only below the precision of a JS number.
    static byte[] FbxBytes(int version=7400,string issue="",int count=3,int vertices=0)
    {
        using var stream=new MemoryStream();
        using var w=new BinaryWriter(stream);
        bool wide=version==7500;
        w.Write("Kaydara FBX Binary  \0\x1a\0"u8);w.Write(version);
        void Size(long n){if(wide)w.Write(n);else w.Write((int)n);}
        void End()=>w.Write(new byte[wide?25:13]);
        void Node(string name,object[] values,Action? children=null){
            long start=stream.Position;
            Size(0);Size(values.Length);Size(0);
            w.Write((byte)name.Length);w.Write(Encoding.ASCII.GetBytes(name));
            long props=stream.Position;
            foreach(var value in values)switch(value){
                case byte[] data:
                    w.Write((byte)'d');w.Write(data.Length/8);w.Write(0);w.Write(data.Length);w.Write(data);break;
                case long id:w.Write((byte)'L');w.Write(id);break;
                case double number:w.Write((byte)'D');w.Write(number);break;
                case int number:w.Write((byte)'I');w.Write(number);break;
                case string s:w.Write((byte)'S');w.Write(Encoding.UTF8.GetByteCount(s));w.Write(Encoding.UTF8.GetBytes(s));break;
                default:throw new InvalidOperationException();
            }
            long length=stream.Position-props;
            if(children!=null){children();End();}
            long end=stream.Position;
            stream.Position=start;Size(end);Size(values.Length);Size(length);stream.Position=end;
        }
        const long root=9007199254740992L,mid=root+1,tip=root+8;
        void Property(string key,double x,double y,double z)=>Node("P",[key,key,"","A",x,y,z]);
        void Bone(long id,string name,Action fields)=>Node("Model",[id,name+"\0\x01Model","LimbNode"],()=>Node("Properties70",[],fields));
        Node("FBXHeaderExtension",[],()=>Node("FBXVersion",[version]));
        Node("Objects",[],()=>{
            Node("Deformer",[11L,"Twin\0\x01SubDeformer","Cluster"]);
            if(vertices>0)Node("Geometry",[40L,"Surface\0\x01Geometry","Mesh"],()=>Node("Vertices",[new byte[vertices*24]]));
            for(int i=3;i<count;i++)Bone(100L+i,"Segment"+i,()=>Property("Lcl Translation",.025,i%4,0));
            Bone(tip,"Twin",()=>{
                Property("Lcl Translation",1,0,0);
                Property("Lcl Scaling",issue=="scale"?0:1.5,1,1);
                Property("Lcl Rotation",0,0,issue=="nan"?double.NaN:25);
                Property("PreRotation",0,0,15);Property("PostRotation",0,0,10);
                if(issue=="pivot")Property("RotationPivot",1,0,0);
                if(issue=="order")Node("P",["RotationOrder","enum","","",6]);
            });
            Bone(mid,"Twin",()=>Property("Lcl Translation",0,2,0));
            Bone(root,"기준",()=>{if(issue=="compensation")Property("Lcl Scaling",1,2,1);});
            if(issue=="duplicate")Bone(mid,"Other",()=>{});
        });
        Node("Connections",[],()=>{
            // A skin connection coexists with the actual model parent.
            Node("C",["OO",tip,11L]);
            Node("C",["OO",root,0L]);
            if(issue!="absent")Node("C",["OO",mid,issue=="cycle"?tip:issue=="roots"?0L:issue=="missing"?42L:root]);
            Node("C",["OO",tip,mid]);
            for(int i=3;i<count;i++)Node("C",["OO",100L+i,i%8==3?root:99L+i]);
            if(issue=="orphan")Node("C",["OO",777L,root]);
            if(issue=="parents")Node("C",["OO",tip,root]);
        });
        End();
        var bytes=stream.ToArray();
        if(issue=="offset")bytes[30]=127;
        return issue=="truncated"?bytes[..^1]:bytes;
    }

    async Task CheckFbxMcp(HomeHost host,string instances)
    {
        var adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
        await using var c=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:McpEnvironment()));
        await c.Initialize();
        string instanceId=(await c.Tool("confectory_instances",new{}))["instances"]![0]!["instanceId"].S();
        await c.Tool("confectory_connect",new{instanceId});
        await using var page=await browser.NewPage(host.Url);
        string Q(string css)=>"document.querySelector("+J(css)+")";
        const string model="editors.get('assembly')";
        await page.Fill(Q("#home-token"),host.Token);await page.Click(Q("#home-connect"));
        await page.Wait("!"+Q("#catalog")+".hidden");await page.Click(Q("[data-open-project=assembly]"));
        await page.Wait(model+"?.ready");
        await page.Click(Q("#mcp-toggle"));await page.Wait(model+".mcpState!=null");
        await page.Click(Q("#mcp-grant"));await page.Wait(model+".mcpState.active&&"+model+".mcpState.readOnly");
        string scopeId=(await c.Tool("confectory_status",new{}))["scope"]!["id"].S();
        object Query(int version,string issue="")=>new{scopeId,projectId="assembly",motion=true,fbxBase64=Convert.ToBase64String(FbxBytes(version,issue))};
        await c.Tool("workspace_list",new{scopeId,projectId="assembly",motion=true,resource="owner.fbx"},error:true);
        foreach(int version in new[]{7400,7500}){
            var result=await c.Tool("workspace_list",Query(version));
            That(result["version"].I()==version,"Wrong FBX header");CheckFbxJoints(result["joints"]!);
            foreach(string reason in new[]{"roots","missing","absent","orphan","cycle","duplicate","parents","offset","truncated","scale","pivot","nan","order"})
                await c.Tool("workspace_list",Query(version,reason),error:true);
        }
        object Model(byte[] bytes)=>new{scopeId,projectId="assembly",motion=true,fbxBase64=Convert.ToBase64String(bytes)};
        await c.Tool("workspace_list",Query(7400,"compensation"),error:true);
        var large=await c.Tool("workspace_list",Model(FbxBytes(count:256,vertices:50000)));
        CheckFbxJoints(large["joints"]!,256);
        await c.Tool("workspace_list",Model(FbxBytes(count:257)),error:true);
        await c.Tool("workspace_list",Model(FbxBytes(vertices:175000)),error:true);
        foreach(string file in CharacterModels()){
            var nodes=(await c.Tool("workspace_list",Model(File.ReadAllBytes(file))))["joints"]!.AsArray();
            That(nodes.Count==100&&nodes[0]!["name"].S()=="Pelvis"&&nodes.Single(x=>x!["name"].S()=="Spine0")!["parent"].S()=="Root","Shared character hierarchy");
            Console.WriteLine($"FBX MCP {Path.GetFileName(file)} {nodes.Count} joints");
        }
        Console.WriteLine("FBX MCP 256 accepted, 257 and oversized transport refused");
        await page.Click(Q("#mcp-revoke"));await page.Wait("!"+model+".mcpState.active");
        await c.Tool("workspace_list",Query(7400),error:true);
        Console.WriteLine("FBX stdio MCP 7400/7500 exact joints, 26 invalid trees/records/transforms, owner file lookup and revoked access refused");
    }

    static IEnumerable<string> CharacterModels()
    {
        if(Environment.GetEnvironmentVariable("CONFECTORY_TEST_CHARACTER") is {} folder)
            foreach(var file in new[]{"character.fbx","multi.fbx"})yield return Path.Combine(folder,file);
    }

    static void CheckFbxJoints(JsonNode joints,int count=3)
    {
        var tip=joints[2]!;
        That(joints.AsArray().Count==count&&joints[0]!["name"].S()=="기준"&&joints[0]!["parent"]==null&&
            joints[1]!["name"].S()=="Twin"&&joints[1]!["parent"].S()=="Root"&&tip["name"].S()=="Twin"&&
            tip["parent"].S()=="Joint1"&&tip["id"].S()=="Joint2"&&joints[1]!["bind"]!["translation"]![1].D()==2&&
            tip["bind"]!["translation"]![0].D()==1&&tip["bind"]!["scale"]![0].D()==1.5&&
            Math.Abs(tip["bind"]!["rotation"]![2].D()-Math.Sin(Math.PI/12))<1e-6,"FBX hierarchy or bind");
    }
    async Task SelectFbx(Page page,Func<string,string> R,Func<string,string> F,string model,string invalid)
    {
        string option=F("[data-source-id='"+model+"']"),apply=F("[data-source-apply]");
        await page.Click(R("model"));await page.Wait(option+"!=null");
        await page.Click(F("[data-source-id='"+invalid+"']"));
        await page.Wait(F("dialog[aria-label='원본 모델 · 내장 뼈대'] [role=status]")+".textContent.includes('루트')");
        That((await page.Eval(apply+".disabled&&"+R("joint")+".options.length===1"))!.GetValue<bool>(),"Invalid tree changed draft");
        await page.Click(option);await page.Wait("!"+apply+".disabled");
        await page.Click(F("[data-source-cancel]"));
        That((await page.Eval(R("joint")+".options.length===1&&!"+R("model")+".disabled"))!.GetValue<bool>(),"Cancelled import changed draft");
        await page.Click(R("model"));await page.Wait(option+"!=null");
        await page.Click(option);await page.Wait("!"+apply+".disabled");
        await page.Click(F("dialog[aria-label='원본 모델 · 내장 뼈대'] summary"));
        var planes=F("dialog[aria-label='원본 모델 · 내장 뼈대'] .rig-planes");
        await page.Eval(planes+".scrollIntoView({block:'center'})");
        That((await page.Eval("Array.from("+planes+".querySelectorAll('canvas')).filter(c=>{const p=c.getContext('2d').getImageData(0,0,c.width,c.height).data;return p.some((v,i)=>i%4===0&&v===122&&p[i+1]===207&&p[i+2]===213)}).length===2"))!.GetValue<bool>(),"Missing joint projections");
        await page.Capture(Path.Combine(tools.Evidence,"fbx-preview.png"));
        await page.Click(F("[data-source-cancel]"));
        async Task Preview(string file,int count){
            await page.ChooseFileInFrame(R("glb"),file,()=>page.Click(R("glb")));
            await page.Wait(R("glb-info")+".textContent.includes('미리보기')||"+R("glb-info")+".textContent.startsWith('가져올 수 없습니다.')");
            var message=(await page.Eval(R("glb-info")+".textContent")).S();
            That(message.Contains(count+"개 관절")&&(await page.Eval(R("glb-source")+".disabled"))!.GetValue<bool>(),message);
            Console.WriteLine("FBX local "+message);
        }
        foreach(string file in CharacterModels()){
            await Preview(file,100);
            await page.Eval(R("glb-apply")+".closest('.glb-preview').querySelector('canvas').scrollIntoView({block:'center'})");
            await page.Capture(Path.Combine(tools.Evidence,"fbx-"+Path.GetFileNameWithoutExtension(file)+".png"));
            await page.Click(R("glb-cancel"));
            That((await page.Eval(R("joint")+".options.length===1"))!.GetValue<bool>(),"Cancelled local file changed draft");
        }
        string large=Path.Combine(tools.Root,"large.fbx");
        File.WriteAllBytes(large,FbxBytes(count:112,vertices:50000));
        await Preview(large,112);
        await page.Click(R("glb-apply"));await page.Wait(R("joint")+".options.length===112&&"+R("model")+".disabled");
        await page.Fill(R("joint"),"Joint2");
        That((await page.Eval(R("parent")+".value==='Joint1'&&Math.abs("+R("rotation-2")+".valueAsNumber-30)<.001"))!.GetValue<bool>(),"Wrong local pose");
        Console.WriteLine("FBX managed picker, cycle rejection, cancel, front/side preview and local parent rotation");
    }
}
