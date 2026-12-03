using static Check;

sealed partial class Scenarios
{
    public async Task WideData()
    {
        string source=Path.Combine(tools.Root,"wide-data"),store=source+"-store";
        await tools.Emit(source);
        string one=Id("Anchorone"),two=Id("Anchortwo"),inherited=Id("Widechild");
        Append(source,"pair-schema.celem","field Exact64 single general long; field SingleValue single general float; field DoubleValue single general double;");
        foreach(string name in new[]{"anchorone.celem","anchortwo.celem"})
            Append(source,name,"data Exact64 = 9007199254740993; data SingleValue = 1.25; data DoubleValue = 2.5;");
        Append(source,"project.cproj","element Widebase object \"wide-base.celem\"; element Widechild object \"wide-child.celem\"; always Integrated.App::Widechild;");
        Write(source,"wide-base.celem",$"object {Id("Widebase")} {{ use schema {Id("PairSchema")}; data Count = 0; data Exact64 = 9007199254740993; data SingleValue = 1.25; data DoubleValue = 2.5; }}");
        Write(source,"wide-child.celem",$"object {inherited} extends {Id("Widebase")} {{ }}");
        Write(source,"start.csbody","""
            using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(System.AppContext.BaseDirectory,"public-linkage.json")));
            foreach(var e in catalog.RootElement.GetProperty("elements").EnumerateArray())
                if(e.GetProperty("id").GetString()=="Integrated.App::Anchorone")
                {
                    var data=e.GetProperty("typedData");
                    Console.WriteLine("exact64="+data.GetProperty("Exact64").GetProperty("scalar").GetInt64().ToString(System.Globalization.CultureInfo.InvariantCulture));
                    Console.WriteLine("finite="+(float.IsFinite(data.GetProperty("SingleValue").GetProperty("scalar").GetSingle())&&double.IsFinite(data.GetProperty("DoubleValue").GetProperty("scalar").GetDouble())));
                }
            return 0;
            """);
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        const string max="9223372036854775807",min="-9223372036854775808",floatValue="-3.4028235e38",doubleValue="1.2345678901234567e200";
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(one);
            await q.Open(two);await p.Open(inherited);await Monitor(p);await Monitor(q);
            await p.Confirm(one,"Exact64","9007199254740993");await p.Confirm(inherited,"Exact64","9007199254740993");
            That((await p.Eval(Page.State(inherited,"Exact64")+".input.disabled&&"+Page.State(one,"Exact64")+".input.type==='text'"))!.GetValue<bool>(),"Wide numeric projection or ownership differs");
            await p.Input(one,"Exact64",max);await q.Input(one,"Exact64",min);
            await Rebut(p,q,one,"Exact64",one,"Exact64",store);await Consent(p,q,one,"Exact64",one,"Exact64");
            await r.Confirm(one,"Exact64",max);
            That((await q.Eval(Page.State(one,"Exact64")+".input.value")).S()==min,"Exact64 peer draft loss");
            await q.Button(one,"Exact64");await q.Wait(Page.State(one,"Exact64")+".state.textContent.includes('stale_revision')");await q.Button(one,"Exact64","초안 취소");
            await p.Input(one,"Exact64",min);
            await RejectSubmit(p,one,"Exact64","9223372036854775808",store,"Invalid field value");
            await RejectSubmit(p,one,"Exact64",42,store,"Invalid field value");
            await p.Button(one,"Exact64","초안 취소");
            await p.Input(one,"SingleValue",floatValue);await RejectSubmit(p,one,"SingleValue","3.5e38",store,"Invalid field value");
            await q.Input(one,"DoubleValue",doubleValue);await RejectSubmit(q,one,"DoubleValue","1e309",store,"Invalid field value");
            await RejectSubmit(q,one,"DoubleValue","NaN",store,"Invalid field value");
            await p.Button(one,"SingleValue");await q.Button(one,"DoubleValue");
            await r.Confirm(one,"SingleValue",floatValue);await r.Confirm(one,"DoubleValue",doubleValue);
            await q.Save(two,"Exact64",min,min);
            await ProposeRefusal(r,one,"Exact64",2,403);
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        int revision=Frames(store).Count;That(revision==4,"Only four exact numeric value commits expected");
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"reader");await p.Open(one);await p.Open(two);
            await p.Confirm(one,"Exact64",max);await p.Confirm(two,"Exact64",min);
            await p.Confirm(one,"SingleValue",floatValue);await p.Confirm(one,"DoubleValue",doubleValue);
        }
        var receipt=await Build(store,revision,digest,"portable");
        try
        {
            string output=receipt["output"].S(),text=File.ReadAllText(Path.Combine(output,"anchorone.celem"));
            That(text.Contains("data Exact64 = "+max+";",StringComparison.Ordinal)&&text.Contains("data SingleValue = "+floatValue+";",StringComparison.Ordinal)&&
                text.Contains("data DoubleValue = "+doubleValue+";",StringComparison.Ordinal),"Native wide literals not exact");
            That(receipt["stdout"].S().Contains("exact64="+max,StringComparison.Ordinal)&&receipt["stdout"].S().Contains("finite=True",StringComparison.Ordinal),"Actual run lost exact numeric value");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("native long/float/double editor exact text transport, signed64 extrema and finite range, typed/stale/authority refusal, independent commits, restart and actual Build/Run");
    }
}
