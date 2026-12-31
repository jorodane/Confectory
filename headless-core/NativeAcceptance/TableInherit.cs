using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task TableInherit()
    {
        string source=Path.Combine(tools.Root,"table-inherit"),store=source+"-store",config=source+".json";
        await tools.Emit(source);
        string root=Id("External"),mid=Id("Middle"),leaf=Id("Override"),peer=Id("Parallel"),lib="Integrated.Lib::External";
        Append(source,"project.cproj",$"""
            element External object "root.celem";
            element Middle object "middle.celem";
            element Override object "leaf.celem";
            element Parallel object "parallel.celem";
            always {root}; always {mid}; always {leaf}; always {peer};
            """);
        Append(source,"base-schema.celem","field Flag single general bool; field Title single general string; field Absent single general string;");
        Write(source,"root.celem",$"object {root} {{ use schema {Id("BaseSchema")}; data Count = 7; data Flag = true; data Title = \"parent\"; }}");
        Write(source,"middle.celem",$"object {mid} extends {root} {{ data Flag = false; }}");
        Write(source,"leaf.celem",$"object {leaf} extends {mid} {{ data Count = 0; data Flag = true; data Title = \"\"; }}");
        Write(source,"parallel.celem",$"object {peer} extends {lib} {{ data Count = 1; }}");
        Write(source,"start.csbody","""
            using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(System.AppContext.BaseDirectory,"public-linkage.json")));
            foreach(var e in catalog.RootElement.GetProperty("elements").EnumerateArray())
            {
                var row=e.GetProperty("id").GetString();
                if(row is not ("Integrated.App::Override" or "Integrated.App::External" or "Integrated.App::Parallel"))continue;
                var d=e.GetProperty("typedData");var count=d.GetProperty("Count");
                Console.WriteLine(row+"="+count.GetProperty("scalar").GetInt32()+":"+count.GetProperty("origin").GetString());
                if(row=="Integrated.App::Override")Console.WriteLine("flag="+d.GetProperty("Flag").GetProperty("scalar").GetBoolean()+";title="+d.GetProperty("Title").GetProperty("scalar").GetString()!.Length+";unset="+!d.TryGetProperty("Absent",out _));
            }
            return 0;
            """);
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="shared",label="Functions",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash}}}));
        string In(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string css)=>In(Q(css));
        const string model="editors.get('shared')";
        string Cell(string owner,string field,string suffix)=>"[data-sheet] [data-table-row='"+owner+"'] [data-table-field='"+DataTarget(field)+"'] "+suffix;
        string El(string name,string suffix)=>E(Cell(leaf,name,suffix));
        string Info(string name)=>El(name,"details div");
        string Release(string name)=>El(name,"[data-table-release]");
        string Action(string name,string op)=>El(name,"[data-table-action="+op+"]");
        string Document(string id,string name)=>"documents.get("+J(id)+")?.fields.get("+J(DataTarget(name))+")";
        string State(string name)=>Document(leaf,name);
        async Task Table(Page p,bool home)
        {
            string Find(string css)=>home?E(css):Q(css);
            if((await p.Eval(Find("#finder")+".hidden"))!.GetValue<bool>())await p.Click(Find("#finder-toggle"));
            foreach(string id in new[]{leaf,peer}){
                await p.Fill(Find("#catalog-search"),id.Split("::")[1]);
                await p.Click(Find("[data-select-id='"+id+"']"));
            }
            await p.Click(Find("#sheet-new"));await p.Wait(Find(Cell(leaf,"Count","summary")));
        }
        async Task<Page> Open(HomeHost host)
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var p=await browser.NewPage(host.Url);await p.Viewport(2048,1080);
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click(Q("[data-open-project=shared]"));await p.Wait(model+"?.ready===true");
            await Table(p,true);return p;
        }
        async Task<Page> Join(HomeHost host,string role)
        {
            var invite=await host.ParticipantReply("invite shared User"+role+" "+role,true);
            var page=await browser.NewPage(host.Url+"project/shared/");
            await page.Fill(Q("#token"),invite["invitation"].S());await page.Click(Q("#join"));await page.Wait("connected");
            return page;
        }
        async Task CheckValue(Page p,string name,bool local,string? text)
        {
            var field=State(name);
            await p.Wait(In("!"+field+".dirty&&!"+field+".pending&&"+field+".saved.value.local==="+J(local)+"&&"+field+".saved.value.text==="+J(text)));
        }
        async Task Commit(Page p,string name,int revision,bool local,string text)
        {
            await p.Click(Action(name,local?"dataUndo":"save"));await CheckValue(p,name,local,text);
            await p.Wait(model+".info.revision==="+revision);
            var changes=Frames(store)[^1].Commit["Changes"]!.AsArray();
            That(Frames(store).Count==revision&&changes.Count==1&&changes.ToJsonString().Contains(DataTarget(name)),"Unexpected write "+changes);
            Console.WriteLine($"Confirmed r{revision} {leaf} {name} direct={local} text={text}");
        }
        async Task Run(HomeHost host,Page p,int revision,int expected)
        {
            await p.Click(Q("#build"));
            string pending=model+".jobs.find(j=>j.state==='awaiting-approval')";
            await p.Wait(pending,120);var jobId=(await p.Eval(pending+".id")).S();var review=await host.Review(jobId);
            That(review["revision"].I()==revision,"Build received wrong revision");
            await host.Command("approve "+jobId+" "+review["approval"].S());
            string job=model+".jobs.find(j=>j.id==="+J(jobId)+")";
            await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
            That((await p.Eval(job+".state")).S()=="completed","Build failed "+host.FailureReason(jobId));
            var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(jobId),"reconstruction-receipt.json")));
            string output=receipt["report"]!["output"].S();
            var proof=await tools.Command(tools.Dotnet,[Path.Combine(output,"Confectory.App.dll")],30,useTemp:true);
            That(proof.Code==0&&proof.Out.Contains(leaf+"="+expected+":"+(expected==0?leaf:root))&&proof.Out.Contains(root+"=7:"+root)&&
                proof.Out.Contains(peer+"=1:"+peer)&&proof.Out.Contains("flag=True;title=0;unset=True"),"Wrong effective values "+proof.Out+proof.Err);
            Console.WriteLine("Approved r"+revision+" "+proof.Out.Trim());
            Same(source,original);That(Frames(store).Count==revision,"Build wrote a revision");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            foreach(string name in new[]{"Count","Flag","Title","Absent"}){
                await p.Click(El(name,"summary"));await p.Wait(Info(name)+".textContent.length>0");
                Console.WriteLine(name+" "+await p.Eval(Info(name)+".textContent"));
            }
            await p.Wait(El("Count","summary")+".textContent.includes('2단계')&&"+Info("Count")+".textContent.includes("+J(root)+")&&"+Info("Count")+".textContent.includes("+J(mid)+")");
            await p.Wait(El("Flag","summary")+".textContent.includes('1단계')&&"+Info("Flag")+".textContent.includes('상속값 · false')");
            await p.Wait(El("Absent","summary")+".textContent.includes('미설정')&&"+Release("Absent")+".disabled");
            await CheckValue(p,"Count",true,"0");await CheckValue(p,"Title",true,J(""));await CheckValue(p,"Absent",false,null);
            await p.Click(E(Cell(peer,"Count","summary")));await p.Wait(E(Cell(peer,"Count","details div"))+".textContent.includes("+J(lib)+")");
            Console.WriteLine("Parallel "+await p.Eval(E(Cell(peer,"Count","details div"))+".textContent"));
            await p.Click(Release("Flag"));await p.Wait(In(State("Flag")+".dirty&&"+State("Flag")+".input.value==='false'"));
            await p.Click(Action("Flag","reset"));await CheckValue(p,"Flag",true,"true");
            await p.Click(Release("Title"));await p.Wait(In(State("Title")+".dirty"));await p.Click(Action("Title","reset"));await CheckValue(p,"Title",true,J(""));
            await using var viewer=await Join(host,"viewer");await Table(viewer,false);
            await viewer.Click(Q(Cell(leaf,"Count","summary")));await viewer.Wait(Q(Cell(leaf,"Count","details div"))+".textContent.includes("+J(root)+")&&"+Q(Cell(leaf,"Count","[data-table-release]"))+".disabled");
            That((await ApiResult(viewer,"/project/shared/api/propose",new{id=leaf,field=DataTarget("Count"),version=1}))[0].I()==403,"Viewer write");
            That(Frames(store).Count==0,"Viewing or cancel wrote");
            await using var author=await Join(host,"editor");await author.Open(leaf);
            await DataSave(author,leaf,"Title",true,J("peer"));await CheckValue(p,"Title",true,J("peer"));
            await p.Wait(Release("Title")+".disabled&&"+Info("Title")+".textContent.includes('기준 변경')");
            await p.Click(El("Title","summary"));await p.Wait("!"+El("Title","details")+".open");
            await p.Click(El("Title","summary"));await p.Wait("!"+Release("Title")+".disabled");
            await Commit(p,"Title",2,true,J(""));
            Console.WriteLine("PASS named origins, exact path, false, zero, empty and absent, reader 403, cancel, peer change and stale comparison");
            var sibling=E(Cell(peer,"Count","textarea"));
            await p.Fill(sibling,"42");await p.Wait(In(Document(peer,"Count")+".dirty"));
            await p.Click(Release("Count"));await p.Wait(In(State("Count")+".dirty&&"+State("Count")+".input.value==='7'"));
            await viewer.Wait("JSON.stringify("+State("Count")+".saved.value)===JSON.stringify("+J(Datum(true,"0"))+")");That(Frames(store).Count==2,"Release auto-saved");
            await Commit(p,"Count",3,false,"7");await viewer.Wait("JSON.stringify("+State("Count")+".saved.value)===JSON.stringify("+J(Datum(false,"7"))+")");
            await p.Wait(sibling+".value==='42'&&"+In(Document(peer,"Count")+".dirty"));
            await p.Click(E(Cell(peer,"Count","[data-table-action=reset]")));
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await CheckValue(p,"Count",false,"7");await Run(host,p,3,7);
            await Commit(p,"Count",4,true,"0");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await CheckValue(p,"Count",true,"0");await Run(host,p,4,0);
        }
        pass("Home independent sheet exact ancestry and release, cancellation, permissions, stale, isolated draft, value-group Undo and approved replay after host restarts");
    }
}
