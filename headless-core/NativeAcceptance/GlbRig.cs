using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    // Rigged Simple © 2017 Cesium, CC BY 4.0 https://creativecommons.org/licenses/by/4.0/
    // https://github.com/KhronosGroup/glTF-Sample-Assets/tree/main/Models/RiggedSimple
    // Original reference file is supplied separately, never downloaded by Home.
    static void RiggedSimplePose(JsonNode sample,string file,int step){
        var binary=File.ReadAllBytes(file);
        int bin=28+BitConverter.ToInt32(binary,12);
        double Read(int offset)=>BitConverter.ToSingle(binary,bin+offset);
        // Independent check using the rest cylinder in Y-up space and a
        // 60-degree bend about world Z. Offsets refer to this exact SHA only.
        double angle=step*Math.PI/6,c=Math.Cos(angle),s=Math.Sin(angle);
        double px=.02797747030854225-1.3597299641787686e-7,py=4.187077045440674-4.1803297996521;
        int mixed=0;
        That(sample["vertices"]!.AsArray().Count==160&&sample["triangles"]!.AsArray().Count==188&&
             sample["clips"].I()==1&&sample["materialCount"].I()==1&&sample["groups"]![0]!["material"].I()==0,"Source shape");
        for(int v=0;v<160;v++){
            double w=0;
            for(int k=0;k<4;k++)if(BitConverter.ToUInt16(binary,bin+8528+8*v+2*k)==1)w+=Read(928+16*v+4*k);
            if(w>0&&w<1)mixed++;
            double a=1-w+w*c,b=w*s;
            var pos=sample["vertices"]![v]!;var normal=sample["normals"]![v]!;
            int offset=6608+v*12;
            double x=Read(offset)-px,y=Read(offset+8)-py,z=-Read(offset+4);
            double dx=px+a*x-b*y,dy=py+b*x+a*y;
            That(Math.Abs(pos[0].D()-dx)<1e-4&&Math.Abs(pos[1].D()-dy)<1e-4&&Math.Abs(pos[2].D()-z)<1e-4,
                "Reference world position "+v+" "+pos+" expected "+dx+","+dy+","+z);
            offset=4688+v*12;
            x=Read(offset);y=Read(offset+8);z=-Read(offset+4);
            double nx=(a*x-b*y)/(a*a+b*b),ny=(b*x+a*y)/(a*a+b*b),len=Math.Sqrt(nx*nx+ny*ny+z*z);
            That(Math.Abs(normal[0].D()-nx/len)<1e-4&&Math.Abs(normal[1].D()-ny/len)<1e-4&&Math.Abs(normal[2].D()-z/len)<1e-4,"Reference normal "+v);
        }
        That(mixed==32,"Mixed weights");
        Console.WriteLine($"Skin Rigged Simple step {step} 160 positions and normals, 32 mixed, tip {sample["vertices"]![70]!.ToJsonString()} mixed {sample["vertices"]![4]!.ToJsonString()}");
    }
    public Task GlbSkin()=>RootRig(true,true,true,true);
    public Task GlbRig()=>RootRig(true,true,true);

    // A GLB 2 triangle, one skinned mesh, an unrelated leaf and a wrapper.
    // The bones are intentionally neither alphabetical nor in tree order.
    static byte[] GlbBytes(string kind)
    {
        var data=Parse("""
            {
              "asset":{"version":"2.0"},"scene":0,"scenes":[{"nodes":[0,4,6]}],
              "nodes":[
                {"skin":0,"mesh":0},
                {"name":"Twin","translation":[0,2,0],"scale":[1,1,0.5],"children":[2,5]},
                {"name":"Twin","translation":[1,0,0],"rotation":[0,0,-0.6,-0.8],"scale":[1.5,1,1]},
                {"name":"기준","matrix":[1,0,0,0,0,0,2,0,0,-1,0,0,0,1,1,1],"children":[1]},
                {"name":"Armature","children":[3]},
                {"name":"Twin","translation":[77,0,0]},
                {"translation":[3,0,1],"children":[7]},
                {"translation":[0,2,0],"rotation":[0,0,0.7071067811865475,0.7071067811865475],"scale":[2,1,1],"mesh":1}
              ],
              "skins":[{"joints":[2,3,1],"skeleton":3}],
              "meshes":[{"primitives":[{"attributes":{"POSITION":0,"JOINTS_0":1,"WEIGHTS_0":2},"indices":3}]},
                        {"primitives":[{"mode":4,"attributes":{"POSITION":0}}]}],
              "buffers":[{"byteLength":120}],
              "bufferViews":[{"buffer":0,"byteOffset":4,"byteStride":16,"byteLength":48,"target":34962},
                             {"buffer":0,"byteOffset":52,"byteLength":12},{"buffer":0,"byteOffset":64,"byteLength":48},
                             {"buffer":0,"byteOffset":112,"byteLength":8,"target":34963}],
              "accessors":[
                {"bufferView":0,"byteOffset":4,"componentType":5126,"count":3,"type":"VEC3","min":[1,1,5],"max":[2,2,6]},
                {"bufferView":1,"componentType":5121,"count":3,"type":"VEC4"},
                {"bufferView":2,"componentType":5126,"count":3,"type":"VEC4"},
                {"bufferView":3,"byteOffset":2,"componentType":5123,"count":3,"type":"SCALAR"}
              ]
            }
            """);
        var nodes=data["nodes"]!;var skins=data["skins"]!.AsArray();
        switch(kind){
            case "offset":data["accessors"]![0]!["byteOffset"]=8;break;
            case "align":data["accessors"]![3]!["byteOffset"]=1;break;
            case "outside":data["bufferViews"]![3]!["byteOffset"]=116;break;
            case "stride":data["bufferViews"]![0]!["byteStride"]=8;break;
            case "position":data["accessors"]![0]!["min"]![2]=6;break;
            case "mesh":nodes[7]!["mesh"]=2;break;
            case "node":nodes[7]!["rotation"]![2]=0;break;
            case "incomplete":data["accessors"]![3]!["count"]=2;break;
            case "lines":data["meshes"]![1]!["primitives"]![0]!["mode"]=1;break;
            case "multi":skins.Add(skins[0]!.DeepClone());break;
            case "external":data["buffers"]![0]!["uri"]="outside.bin";break;
            case "missing":skins[0]!["joints"]![1]=99;break;
            case "duplicate":skins[0]!["joints"]![1]=1;break;
            case "roots":nodes[1]!["children"]=new JsonArray(5);break;
            case "cycle":nodes[2]!["children"]=new JsonArray(4);break;
            case "parent":nodes[4]!["translation"]=new JsonArray(0,1,0);break;
            case "shear":nodes[3]!["matrix"]![4]=1;break;
            case "rotation":nodes[2]!["rotation"]![3]=0;break;
            case "range":nodes[1]!["scale"]![1]=101;break;
            case "limit":skins[0]!["joints"]=Parse(J(Enumerable.Range(0,33).ToArray()));break;
            case "accessor":skins[0]!["inverseBindMatrices"]=1;break;
            case "world":nodes[1]!["scale"]![0]=100;nodes[2]!["translation"]![0]=10000;nodes[3]!["matrix"]![0]=100;break;
        }
        bool skin=kind.StartsWith("skin",StringComparison.Ordinal);
        bool rich=kind.StartsWith("skin-rich",StringComparison.Ordinal);
        int binSize=rich?360:skin?312:120;
        if(skin){
            data["scenes"]![0]!["nodes"]=new JsonArray(0,4);
            nodes.AsArray().RemoveAt(7);nodes.AsArray().RemoveAt(6);
            nodes[2]!.AsObject().Remove("rotation");nodes[2]!.AsObject().Remove("scale");
            data["meshes"]!.AsArray().RemoveAt(1);
            data["buffers"]![0]!["byteLength"]=binSize;
            data["bufferViews"]!.AsArray().Add(Parse("""{"buffer":0,"byteOffset":120,"byteLength":192}"""));
            data["accessors"]!.AsArray().Add(Parse("""{"bufferView":4,"componentType":5126,"type":"MAT4","count":3}"""));
            skins[0]!["inverseBindMatrices"]=4;
            if(rich){
                var views=data["bufferViews"]!.AsArray();var access=data["accessors"]!.AsArray();
                views.Add(Parse("""{"buffer":0,"byteOffset":312,"byteLength":36}"""));
                views.Add(Parse("""{"buffer":0,"byteOffset":348,"byteLength":12}"""));
                access.Add(Parse("""{"bufferView":5,"componentType":5126,"type":"VEC3","count":3}"""));
                access.Add(Parse("""{"bufferView":6,"componentType":5123,"normalized":true,"type":"VEC2","count":3}"""));
                var primitives=data["meshes"]![0]!["primitives"]!.AsArray();
                primitives[0]!["attributes"]!["NORMAL"]=5;
                primitives[0]!["attributes"]!["TEXCOORD_0"]=6;
                primitives.Add(primitives[0]!.DeepClone());
                primitives[1]!.AsObject().Remove("indices");
                if(kind=="skin-rich-uv")access[6]!["normalized"]=false;
                if(kind=="skin-rich-last")primitives[1]!["mode"]=5;
            }
            if(kind=="skin-more")data["meshes"]![0]!["primitives"]![0]!["attributes"]!["WEIGHTS_1"]=2;
            if(kind=="skin-basis")nodes[2]!["translation"]![0]=2;
        }
        using var stream=new MemoryStream();
        using var writer=new BinaryWriter(stream);
        var text=data.ToJsonString();
        if(kind=="keys")text=text.Replace("\"joints\":","\"joi\\u006ets\":[],\"joints\":",StringComparison.Ordinal);
        byte[] bytes=Encoding.UTF8.GetBytes(text);
        int length=(bytes.Length+3)&~3;
        writer.Write(0x46546c67);writer.Write(2);writer.Write(20+length+8+binSize);
        writer.Write(length);writer.Write(0x4e4f534a);writer.Write(bytes);
        for(int i=bytes.Length;i<length;i++)writer.Write((byte)32);
        writer.Write(binSize);writer.Write(0x004e4942);
        writer.Write(777);
        foreach(float n in new float[]{-99,1,1,5,-99,2,1,5,-99,1,2,kind=="nan"?float.NaN:6})writer.Write(n);
        writer.Write(skin?new byte[]{0,(byte)(kind=="skin-joint"?3:kind=="skin-repeat"?0:2),0,0, 0,0,0,0, 1,0,0,0}:new byte[12]);
        for(int i=0;i<3;i++)foreach(float n in skin&&i==0?
            new float[]{kind=="skin-nan"?float.NaN:kind=="skin-weight"?.5f:.25f,.75f,0,0}:new float[]{1,0,0,0})writer.Write(n);
        writer.Write((ushort)777);writer.Write((ushort)(kind=="bad-index"?3:2));writer.Write((ushort)0);writer.Write((ushort)1);
        // Palette [Joint2, Root, Joint1]. Inverse world binds include
        // rotation, nonuniform scale and the hierarchy translations.
        if(skin)for(int i=0;i<3;i++)foreach(float n in new float[]{
            kind=="skin-singular"?0:1,0,0,0, 0,0,-1,0, 0,.5f,0,0,
            i==0?-1:0,i==1?-.5f:-2.5f,1,kind=="skin-inverse"?0:1})writer.Write(n);
        if(rich){
            for(int i=0;i<3;i++){writer.Write(0f);writer.Write(0f);writer.Write(kind=="skin-rich-normal"?0f:1f);}
            foreach(int uv in new[]{0,65535,32768,0,65535,65535})writer.Write((ushort)uv);
        }
        return kind=="truncated"?stream.ToArray()[..^1]:stream.ToArray();
    }

    async Task<string> SelectGlb(Page page,Func<string,string> R,string path,string store)
    {
        async Task Choose(string file){
            await page.ChooseFileInFrame(R("glb"),file,()=>page.Click(R("glb")));
            await page.Wait(R("glb-info")+".textContent.includes('미리보기')||"+R("glb-info")+".textContent.startsWith('가져올 수 없습니다.')");
        }
        await Choose(path);
        await page.Wait(R("glb-apply")+"&&"+R("joint")+".options.length===1");
        await page.Eval("window.previousGlb="+R("glb-apply")+";true");
        await page.Click(R("glb-cancel"));await page.Wait("!"+R("glb-apply"));
        await page.Eval("window.previousGlb.click();delete window.previousGlb");
        That((await page.Eval(R("joint")+".options.length===1&&!"+R("glb")+".disabled"))!.GetValue<bool>(),"Cancelled GLB callback reused");
        foreach(var error in new[]{"multi","external","missing","duplicate","roots","cycle","parent","shear","rotation","range","limit","accessor","world","keys","truncated",
            "offset","align","outside","stride","position","mesh","node","incomplete","nan","bad-index"}){
            string invalid=Path.Combine(tools.Root,error+".glb");
            File.WriteAllBytes(invalid,GlbBytes(error));
            await Choose(invalid);
            That((await page.Eval("!"+R("glb-apply")+"&&"+R("joint")+".options.length===1&&"+R("label")+".value==='Root'&&"+R("save")+".disabled"))!.GetValue<bool>(),"Invalid GLB accepted "+error);
        }
        string unsupported=Path.Combine(tools.Root,"lines.glb");File.WriteAllBytes(unsupported,GlbBytes("lines"));
        await Choose(unsupported);
        That((await page.Eval("!"+R("glb-obj")+"&&"+R("glb-apply")+".closest('.glb-preview').textContent.includes('TRIANGLES')"))!.GetValue<bool>(),"Partial preview of mixed primitives");
        await Choose(path);
        var obj=await VerifyGlbMesh(page,R,path,store);
        await page.Click(R("glb-apply"));
        await page.Wait(R("joint")+".options.length===3&&"+R("glb")+".disabled");
        That((await page.Eval(R("label")+".value==='기준'&&"+R("name")+".value==='Rig'&&Math.abs("+R("rotation-0")+".valueAsNumber-90)<1e-8&&"+R("scale-1")+".valueAsNumber===2"))!.GetValue<bool>(),"Root basis changed");
        await page.Fill(R("joint"),"Joint2");
        That((await page.Eval(R("parent")+".value==='Joint1'&&"+R("label")+".value==='Twin'&&"+R("translation-0")+".valueAsNumber===1&&"+R("scale-0")+".valueAsNumber===1.5"))!.GetValue<bool>()&&Frames(store).Count==0,"Wrong bone or early commit");
        var image=R("joint")+".closest('dialog').querySelector('fieldset > div:not(.glb-preview) canvas').toDataURL()";
        string combined=(await page.Eval(image)).S();
        await page.Click(R("glb-overlay"));That((await page.Eval(image)).S()!=combined,"Static overlay toggle");
        await page.Click(R("glb-overlay"));That((await page.Eval(image)).S()==combined,"Lost static overlay");
        Console.WriteLine("GLB local preview/cancel and 25 invalid files, mixed topology warning, three exact joints out of eight nodes, overlay toggle, r0");
        return obj;
    }

    static async Task<string> VerifyGlbMesh(Page page,Func<string,string> R,string path,string store)
    {
        const string editor="editors.get('assembly')";
        string Q(string key)=>"document.getElementById('resource-"+key+"')";
        var result=await page.Eval("""
            (apply=>{
              const box=apply.closest('.glb-preview');
              const pixels=Array.from(box.querySelectorAll('canvas'),(canvas,i)=>{
                // The six scene vertices and three joint positions have combined
                // bounds x=[0,2], y=[1,6], z=[1,7]. Sample triangle two and Joint2.
                const ctx=canvas.getContext('2d');
                const line=Math.min(258/(i?6:2),113/5);
                const rgb=(v,y)=>Array.from(ctx.getImageData(Math.round(150+(v-(i?4:1))*line),Math.round(77.5-(y-3.5)*line),1,1).data).slice(0,3);
                return [rgb(i?6.2:1.7,4.5),rgb(i?5:1,1)];
              });
              return {pixels,static:box.innerText.includes('정지 형상')};
            })(
            """+R("glb-apply")+")");
        That(result!["static"]!.GetValue<bool>()&&result["pixels"]!.AsArray().Count==2&&
             result["pixels"]!.AsArray().All(p=>p![0]![0].I()>60&&p[0]![2].I()>p[0]![0].I()&&
                JsonNode.DeepEquals(p[1],Parse("[122,207,213]"))),"Shared overlay projection "+result);
        Console.WriteLine("GLB front/side projected triangle and Joint2 center pixel samples "+result["pixels"]!.ToJsonString());
        async Task<string> Confirm(int revision)
        {
            string id=(await page.Eval(editor+".resourceDraft.id")).S();
            await page.Click(Q("import"));await page.Wait(editor+".resources.revision==="+revision+"&&!"+editor+".resourceDraft");
            await page.Click(Q("close"));return id;
        }
        await page.Click(R("glb-source"));await page.Wait(editor+".resourceDraft?.file.name==='twins.glb'");
        await page.Click(Q("cancel"));await page.Click(Q("close"));
        That((await page.Eval(editor+".resources.revision")).I()==2&&Frames(store).Count==0,"Cancelled file saved");
        await page.Click(R("glb-source"));await page.Wait(editor+".resourceDraft?.file.name==='twins.glb'");
        string raw=await Confirm(3);
        That((await page.Eval(editor+".resources.items.find(r=>r.id==="+J(raw)+").hash")).S()==
            Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))),"Source GLB bytes");
        await page.Click(R("glb-obj"));await page.Wait(editor+".resourceDraft?.file.name==='twins-static-scene.obj'");
        string scene=(await page.Eval(editor+".resourceDraft.file.text()")).S();
        var lines=scene.Split('\n',StringSplitOptions.RemoveEmptyEntries);
        That(lines.Length==8&&lines[6]=="f 3 1 2"&&lines[7]=="f 4 5 6","Interleaved indices");
        var expected=Parse("[[1,1,5],[2,1,5],[1,2,6],[2,4,6],[2,6,6],[1,4,7]]");
        for(int i=0;i<6;i++)for(int k=0;k<3;k++)
            That(Math.Abs(double.Parse(lines[i].Split(' ')[k+1],System.Globalization.CultureInfo.InvariantCulture)-expected[i]![k].D())<1e-8,"GLB hierarchy transformed position");
        await page.Click(Q("cancel"));await page.Click(Q("close"));
        await page.Fill(R("glb-origin"),"Joint2");await page.Click(R("glb-obj"));
        await page.Wait(editor+".resourceDraft?.file.name==='twins-static-Joint2.obj'");
        That((await page.Eval(editor+".resourceDraft.file.text()")).S()!=scene&&
            (await page.Eval(editor+".resources.revision")).I()==3&&Frames(store).Count==0,"Local OBJ draft");
        string obj=await Confirm(4);
        Console.WriteLine("GLB original SHA256 preserved, explicit local OBJ, view/index offsets and vertex stride verified, no project save");
        return obj;
    }

    static void CheckGlb(string text)
    {
        var rig=Parse(text);var joints=rig["joints"]!.AsArray();
        var keys=rig["actions"]![0]!["keyPoses"]!;
        That(joints.Count==3&&joints[0]!["id"].S()=="Root"&&joints[0]!["name"].S()=="기준"&&
            joints[1]!["name"].S()=="Twin"&&joints[2]!["name"].S()=="Twin"&&joints[1]!["parent"].S()=="Root"&&
            joints[2]!["parent"].S()=="Joint1"&&joints[2]!["id"].S()=="Joint2","GLB parent or ID");
        foreach(var j in joints)That(JsonNode.DeepEquals(j!["bind"],keys[0]!["transforms"]![j["id"].S()]),"Start pose changed");
        That(JsonNode.DeepEquals(joints[2]!["bind"]!["rotation"],Parse("[0,0,-0.6,-0.8]"))&&
            JsonNode.DeepEquals(keys[1]!["transforms"]!["Joint2"]!["rotation"],joints[2]!["bind"]!["rotation"])&&
            keys[1]!["transforms"]!["Joint2"]!["translation"]![0].D()==5,"Authored GLB quaternion changed");
        Console.WriteLine("GLB signed quaternion preserved in bind and both keys, changed only end Joint2 X");
    }
}
