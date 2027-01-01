using System.Numerics;
using System.Text;
using System.Text.Json;

// Authoring only. Read the model tree from an in-memory FBX, never resolve
// filenames or inflate geometry, textures, animation curves or array payloads.
internal sealed class FbxSkeleton
{
    internal const int LocalBytes=64*1024*1024;
    internal const int McpBytes=4*1024*1024;
    internal const int McpChars=((McpBytes+2)/3)*4;
    // Node payloads (including compressed arrays) are skipped by offset.
    // Bound the work done on structural records separately from the file size.
    int remaining=131072;
    const string Invalid="FBX 이진 레코드의 크기와 형식을 확인하세요.";
    const string Hierarchy="관절 1~256개와 하나의 루트가 필요합니다. 부모 누락·중복과 순환을 확인하세요.";
    const string Transform="지원하지 않는 FBX 회전 순서, 피벗 또는 변환입니다.";
    static readonly UTF8Encoding Utf8=new(false,true);
    readonly BinaryReader reader;
    readonly int version;
    int Position=>(int)reader.BaseStream.Position;
    int Header=>version>=7500?25:13;
    sealed record Node(string Key,int Count,int Body,int End);
    sealed record Model(long Id,string Name,string Kind,Dictionary<string,double[]> Values)
    {
        public bool Bone=>Kind is "LimbNode" or "Root";
    }
    readonly Dictionary<long,Model> models=new();
    readonly Dictionary<long,long> parents=new();
    readonly List<long> order=[];
    static void Require(bool condition,string reason=Invalid)
    {
        if(!condition)throw new InvalidDataException(reason);
    }
    FbxSkeleton(BinaryReader input)
    {
        reader=input;
        Require(reader.ReadBytes(23).AsSpan().SequenceEqual("Kaydara FBX Binary  \0\x1a\0"u8),
            "FBX Binary 7.4 또는 7.5 파일을 선택하세요.");
        version=reader.ReadInt32();
        Require(version is 7400 or 7500,"FBX Binary 7.4와 7.5를 지원합니다.");
    }
    int Size()=>checked((int)(version>=7500?reader.ReadUInt64():reader.ReadUInt32()));
    string Text(int size,int end)
    {
        Require(size<=4096&&size<=end-Position);
        return Utf8.GetString(reader.ReadBytes(size));
    }
    // Child offsets are absolute. A leaf has no sentinel. A list of children
    // ends with a zero header, followed only at file level by the FBX footer.
    IEnumerable<Node> Children(Node? parent=null)
    {
        int end=parent?.End??(int)reader.BaseStream.Length;
        reader.BaseStream.Position=parent?.Body??27;
        if(Position==end&&parent!=null)yield break;
        while(true){
            Require(end-Position>=Header);
            int next=Size(),count=Size(),length=Size(),n=reader.ReadByte();
            if(next==0){
                Require(count==0&&length==0&&n==0&&(parent==null||Position==end));
                yield break;
            }
            Require(n>0&&next<=end&&next-Position>=n&&length<=next-Position-n&&count<=length);
            Require(--remaining>=0);
            var key=Text(n,next);
            yield return new(key,count,Position+length,next);
            reader.BaseStream.Position=next;
        }
    }
    char Tag(Node n){Require(Position<n.Body);return (char)reader.ReadByte();}
    string String(Node n){Require(Tag(n)=='S');return Text(checked((int)reader.ReadUInt32()),n.Body);}
    long Id(Node n){Require(Tag(n)=='L');return reader.ReadInt64();}
    double Number(Node n)
    {
        double value=Tag(n) switch{
            'D'=>reader.ReadDouble(),'F'=>reader.ReadSingle(),'I'=>reader.ReadInt32(),
            _=>throw new InvalidDataException(Transform)};
        Require(double.IsFinite(value)&&Math.Abs(value)<=100000,Transform);
        return value;
    }
    void ReadModel(Node n,long id)
    {
        Require(n.Count==3&&models.Count<4096);
        string name=String(n),kind=String(n);
        Require(Position==n.Body&&name.EndsWith("\0\x01Model",StringComparison.Ordinal));
        var model=new Model(id,name[..^7],kind,new());
        models.Add(id,model);
        if(!model.Bone&&kind!="Null")return;
        bool found=false;
        foreach(var child in Children(n)){
            Require(child.Key!="Properties60",Transform);
            if(child.Key!="Properties70")continue;
            Require(!found&&child.Count==0);found=true;
            foreach(var p in Children(child)){
                Require(p.Key=="P"&&p.Count>=4);
                string key=String(p);
                int width=key switch{
                    "RotationOrder" or "InheritType"=>1,
                    "Lcl Translation" or "Lcl Rotation" or "Lcl Scaling" or "PreRotation" or "PostRotation" or
                    "RotationPivot" or "RotationOffset" or "ScalingPivot" or "ScalingOffset"=>3,
                    _=>0};
                if(width==0)continue;
                Require(p.Count==4+width,Transform);
                for(int i=0;i<3;i++)String(p);
                var values=Enumerable.Range(0,width).Select(_=>Number(p)).ToArray();
                Require(Position==p.Body&&model.Values.TryAdd(key,values),Transform);
                if(key.EndsWith("Pivot")||key.EndsWith("Offset"))Require(values.All(v=>v==0),Transform);
            }
        }
    }
    static Quaternion Euler(double[] angles,double order)
    {
        // FBX orders are extrinsic. Apply each axis on the left, as in v923.
        string axes=order switch{0=>"XYZ",1=>"XZY",2=>"YZX",3=>"YXZ",4=>"ZXY",5=>"ZYX",_=>throw new InvalidDataException(Transform)};
        var q=Quaternion.Identity;
        foreach(char axis in axes){
            var unit=axis=='X'?Vector3.UnitX:axis=='Y'?Vector3.UnitY:Vector3.UnitZ;
            q=Quaternion.CreateFromAxisAngle(unit,(float)(angles[axis-'X']*Math.PI/180))*q;
        }
        return q;
    }
    static object Bind(Model m,bool scaledAncestor)
    {
        double[] V(string name)=>m.Values.GetValueOrDefault(name)??[0,0,0];
        double order=V("RotationOrder")[0];
        var scale=m.Values.GetValueOrDefault("Lcl Scaling")??[1,1,1];
        // Inheritance belongs to the child. RSrs (1) composes parent * local,
        // including small non-unit scales exported by Blender. Below any
        // scaled joint, reject modes requiring FBX-specific compensation.
        double inherit=V("InheritType")[0];
        Require(inherit is 0 or 1 or 2&&(!scaledAncestor||inherit==1),Transform);
        var q=Quaternion.Normalize(Euler(V("PreRotation"),order)*Euler(V("Lcl Rotation"),order)*
            Quaternion.Conjugate(Euler(V("PostRotation"),order)));
        return new{translation=V("Lcl Translation"),rotation=new[]{q.X,q.Y,q.Z,q.W},scale};
    }
    object Read(int jointLimit)
    {
        Node? objects=null,connections=null;
        foreach(var n in Children()){
            if(n.Key=="Objects"){Require(objects==null&&n.Count==0);objects=n;}
            if(n.Key=="Connections"){Require(connections==null&&n.Count==0);connections=n;}
        }
        Require(objects!=null&&connections!=null);
        var ids=new HashSet<long>();
        foreach(var n in Children(objects)){
            // NodeAttribute, Geometry and Deformer IDs can legitimately
            // appear alongside Models in OO links. Never alias a Model ID.
            long id=Id(n);
            Require(ids.Count<65536&&id!=0&&Position<=n.Body&&ids.Add(id),Hierarchy);
            if(n.Key=="Model")ReadModel(n,id);
        }
        foreach(var c in Children(connections)){
            if(c.Key!="C"||String(c)!="OO")continue;
            long child=Id(c),parent=Id(c);
            Require(c.Count==3&&Position==c.Body);
            Require(ids.Contains(child)&&(parent==0||ids.Contains(parent)),Hierarchy);
            // A skinned bone also has an OO edge to its Deformer/Cluster.
            // Only Model-to-Model and Model-to-scene edges describe parents.
            if(!models.ContainsKey(child)||parent!=0&&!models.ContainsKey(parent))continue;
            Require(parents.TryAdd(child,parent),Hierarchy);
            if(models[child].Bone)order.Add(child);
        }
        Require(order.Count<=jointLimit,$"이 프로젝트의 뼈대·메시 팩은 관절 {jointLimit}개까지 지원합니다.");
        Require(order.Count>=1&&parents.Count==models.Count,Hierarchy);
        var visited=new HashSet<long>();
        foreach(var id in models.Keys){
            var path=new HashSet<long>();
            for(long next=id;next!=0&&!visited.Contains(next);next=parents[next])Require(path.Add(next),Hierarchy);
            visited.UnionWith(path);
        }
        bool Bone(long id)=>models.GetValueOrDefault(id)?.Bone==true;
        var roots=order.Where(id=>!Bone(parents[id])).ToArray();
        Require(roots.Length==1,Hierarchy);
        // v923 copies bone-local transforms, not the outer Armature's scene transform.
        for(long outer=parents[roots[0]];outer!=0;outer=parents[outer]){
            var wrapper=models[outer];
            var scale=wrapper.Values.GetValueOrDefault("Lcl Scaling")??[1,1,1];
            Require(wrapper.Kind=="Null"&&scale[0]>0&&scale.Distinct().Count()==1,Transform);
            if(scale[0]!=1)Require(models[roots[0]].Values.GetValueOrDefault("InheritType")?[0]!=2,Transform);
        }
        var joints=new List<object>();
        var transforms=new Dictionary<string,object>();
        void Append(long source,string? parent,bool scaledAncestor){
            var model=models[source];
            var children=order.Where(id=>parents[id]==source).ToArray();
            string id=parent==null?"Root":"Joint"+joints.Count;
            var bind=Bind(model,scaledAncestor);
            joints.Add(new{id,name=model.Name,parent,bind});
            transforms.Add(id,bind);
            bool scaled=scaledAncestor||model.Values.TryGetValue("Lcl Scaling",out var scale)&&scale.Any(x=>x!=1);
            foreach(long child in children)Append(child,id,scaled);
        }
        Append(roots[0],null,false);
        Require(joints.Count==order.Count,Hierarchy);
        // Exercise the admitted pack's actual name, local and composed matrix
        // bounds on the rest pose. No Action or document is published here.
        var poses=new[]{"Start","End"}.Select(id=>new{id,transforms});
        var action=new{id="Bind",meaning="Bind",keyPoses=poses,deltas=new[]{new{from="Start",to="End",duration=1,easing=new[]{0,0,1,1}}}};
        var rig=JsonSerializer.Serialize(new{schemaVersion=1,id="Rig",joints,actions=new[]{action}});
        Require(rig.Length<=RigAssetCatalog.MaxRigDocument,"두 자세를 포함한 뼈대 문서가 팩 크기 한도를 넘습니다.");
        NativeRigAssetPolicy.Rig("evaluate",rig,"""{"action":"Bind","time":0,"loop":false}""");
        return new{version,joints};
    }
    internal static object Extract(byte[] bytes,int jointLimit)
    {
        Require(bytes.Length<=LocalBytes&&jointLimit is >0 and <=RigAssetCatalog.MaxJoints);
        using var reader=new BinaryReader(new MemoryStream(bytes,false));
        try{return new FbxSkeleton(reader).Read(jointLimit);}
        catch(Exception e)when(e is EndOfStreamException or OverflowException or DecoderFallbackException){
            throw new InvalidDataException(Invalid,e);
        }
        catch(ArgumentException e){throw new InvalidDataException("관절 이름과 이동·회전·크기의 뼈대 팩 제한을 확인하세요.",e);}
    }
}
