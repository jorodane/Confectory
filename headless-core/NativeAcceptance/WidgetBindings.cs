using static Check;

sealed partial class Scenarios
{
    async Task<string> CaptureBindings(Page p,string frame,Func<string,string> C,Func<string,string> inside,string phase,string key,Func<Page,int,Task> save)
    {
        const string primary="[data-layout-properties='Sample.Screens::Primary'] ",secondary="[data-layout-properties='Sample.Screens::Secondary'] ";
        const string dlg="[data-press-dialog][open] ",row="[data-press-link]";
        string apply=C(dlg+"button"),pad=C(dlg+"[tabindex]"),list=C(dlg+"select");
        string primaryValue="layoutValue('Sample.Screens::Primary','KeyCode')";
        string count(string selector)=>inside("document.querySelectorAll("+J(selector+row)+").length");
        string link(string id)=>primary+"[data-press-link='"+id+"'] ";
        async Task Open(string selector){
            await p.Click(C(selector));
            await p.Wait(inside("document.activeElement.matches('[data-press-dialog] [tabindex]')"));
        }
        async Task AddKey(string selector,string letter,int mods){
            await Open(selector+"[data-press-add]");
            await p.KeyPress(letter,"Key"+letter,letter[0],mods);
            await p.Wait("!"+apply+".disabled");await p.Click(apply);
            await p.Wait(count(selector)+"===2");
        }
        await Open(primary+"[data-press-add]");
        await p.KeyPress("Enter","Enter",13);
        await p.Wait(apply+".disabled&&"+C(dlg+"p")+".textContent.includes('이미')");
        await p.KeyPress(" ","Space",32);
        await p.Wait(list+".value==='Space'&&"+apply+".disabled");
        await p.KeyPress("X","KeyX",88);await p.Wait("!"+apply+".disabled");
        await p.Click(C(dlg+"button:last-child"));
        await p.Wait(key+".value==='Enter'&&"+inside("layoutDirty().length===0"));
        async Task<string> Pair(){
            await p.Fill(phase,"released");await p.Wait(phase+".value==='released'");
            await AddKey(primary,"B",8);
            string id=(await p.Eval(C(primary+"[data-press-link]:not([data-press-link=primary])")+".dataset.pressLink")).S();
            That(id.Length==32,"Missing new binding identity");
            var select=C(link(id)+"select");
            await p.Fill(select,"Space");
            await p.Wait(select+".value==='Shift+KeyB'&&"+C("#layout-status")+".textContent.includes('이미')");
            await Open(link(id)+"[data-press-capture]");
            await p.KeyPress("A","KeyA",65,8);await p.Wait(list+".value==='Shift+KeyA'");
            await p.Click(apply);await p.Wait(select+".value==='Shift+KeyA'");
            await Open(primary+"[data-press-add]");
            var point=await p.Eval("(()=>{const f="+frame+",e="+pad+",a=f.getBoundingClientRect(),r=e.getBoundingClientRect();return {x:a.left+f.clientLeft+r.left+r.width/2,y:a.top+f.clientTop+r.top+r.height/2}})()");
            double x=point!["x"].D(),y=point["y"].D();
            await p.MouseContact(x,y,true,"left",2);await p.MouseContact(x,y,false,"left",2);
            await p.Wait(list+".value==='Ctrl+Mouse0'");await p.Click(apply);
            await p.Wait(count(primary)+"===3");
            await p.Click(C(link("primary")+"[data-press-remove]"));
            await p.Wait(count(primary)+"===2&&"+select+".value==='Shift+KeyA'");
            await AddKey(secondary,"C",0);
            await p.Wait(inside("layoutDirty().length===2"));
            return (await p.Eval(inside(primaryValue))).S();
        }
        string first=await Pair();
        await p.Click(C("#layout-close"));await p.Click(C("#layout-open"));
        await p.Wait(inside("!layoutState.loading&&layoutDirty().length===2&&"+primaryValue+"==="+J(first))+"&&"+count(primary)+"===2");
        await save(p,1);
        await p.Click(C("#layout-undo"));
        await p.Wait(inside("!tableGroup&&!layoutDirty().length&&"+primaryValue+"==='Enter'&&layoutValue('Sample.Screens::Secondary','KeyCode')==='Space'")+"&&"+phase+".value==='pressed'");
        // A keyboard and a mouse chord can be authored without the physical devices.
        string Device=C(dlg+"[data-press-device]"),cancel=C(dlg+"[data-press-cancel]");
        string Mouse(int i)=>C(dlg+"[data-mouse-cap=Mouse"+i+"]");
        string Cap(string code)=>C(dlg+"[data-key-cap="+code+"]");
        string Mod(string name)=>C(dlg+"input[value="+name+"]");
        string raw(string prefix)=>inside("layoutValue('Sample.Screens::"+prefix+"','KeyCode')");
        string code(string id)=>inside("PressInput.read("+primaryValue+").bindings.find(b=>b.id==="+J(id)+")?.code");
        async Task Map(string selector){
            await p.Click(C(selector));await p.Wait(Device+"?.isConnected&&!"+Device+".hidden&&"+inside("document.activeElement.matches('[data-press-device]')"));
        }
        string edit="[data-press-edit]",add="[data-press-manual]";
        await Map(link("primary")+edit);
        await p.Wait(Cap("Enter")+".getAttribute('aria-pressed')==='true'");
        await p.Fill(Device,"mouse");await p.Wait(apply+".disabled");
        for(int i=0;i<5;i++){
            await p.Click(Mouse(i));await p.Wait(Mouse(i)+".getAttribute('aria-pressed')==='true'");
        }
        await p.Click(Mod("Ctrl"));await p.Wait(C(dlg+"p")+".textContent==='Ctrl+Mouse 5'");
        await p.Escape();
        await p.Wait("!"+Device+"&&"+key+".value==='Enter'&&"+inside("layoutDirty().length===0&&document.activeElement.matches('[data-press-edit]')"));
        await Map(primary+add);
        await p.Click(Cap("Space"));await p.Wait(apply+".disabled&&"+C(dlg+"p")+".textContent.includes('이미')");
        await p.Click(Cap("Enter"));await p.Wait(apply+".disabled");
        await p.Click(Cap("KeyX"));await p.Wait("!"+apply+".disabled");
        // Simulate a later edit arriving after the modal captured its basis.
        await p.Eval(inside("layoutSet('Sample.Screens::Primary','KeyCode','released:Enter')"));
        await p.Click(apply);await p.Wait(apply+".disabled&&"+raw("Primary")+"==='released:Enter'&&"+C(dlg+"p")+".textContent.includes('기준')");
        await p.Click(cancel);await p.Wait(phase+".value==='released'");
        await p.Fill(phase,"pressed");await p.Wait(inside("!layoutDirty().length"));
        await p.Fill(phase,"released");await p.Wait(phase+".value==='released'");
        await Map(primary+add);
        await p.Click(Mod("Shift"));await p.Wait(apply+".disabled");
        await p.Fill(C(dlg+"[data-press-layout]"),"fr");await p.Click(Cap("KeyA"));
        await p.Wait(C(dlg+"p")+".textContent==='Shift+Q'&&"+raw("Primary")+"==='released:Enter'");
        await p.Click(apply);await p.Wait(count(primary)+"===2");
        string newId=(await p.Eval(C(primary+"[data-press-link]:not([data-press-link=primary])")+".dataset.pressLink")).S();
        That(newId.Length==32,"Missing manual binding ID");
        await Map(link(newId)+edit);await p.Wait(Mod("Shift")+".checked");
        await p.Click(Mod("Shift"));await p.Click(apply);
        await p.Wait(code(newId)+"==='KeyA'");
        await Map(link(newId)+edit);await p.Click(Mod("Shift"));
        await p.Fill(C(dlg+"[data-press-layout]"),"us");await p.Click(apply);
        await p.Wait(code(newId)+"==='Shift+KeyA'");
        await Map(link("primary")+edit);await p.Fill(Device,"mouse");
        await p.Click(Mod("Ctrl"));await p.Click(Mouse(0));await p.Click(apply);
        await p.Wait(code("primary")+"==='Ctrl+Mouse0'&&"+code(newId)+"==='Shift+KeyA'");
        await Map(link("primary")+edit);
        await p.Wait(Device+".value==='mouse'&&"+Mod("Ctrl")+".checked&&"+Mouse(0)+".getAttribute('aria-pressed')==='true'");
        await p.Fill(Device,"keyboard");await p.Wait(apply+".disabled");
        await p.Click(cancel);
        await Map(secondary+add);
        await p.Fill(Device,"mouse");await p.Click(Mouse(0));await p.Click(Mod("Ctrl"));
        await p.Wait(apply+".disabled&&"+C(dlg+"p")+".textContent.includes('이미')");
        await p.Fill(Device,"keyboard");await p.Click(Mod("Ctrl"));await p.Click(Cap("KeyC"));
        await p.Click(apply);await p.Wait(count(secondary)+"===2&&"+inside("layoutDirty().length===2"));
        await p.Wait(code("primary")+"==='Ctrl+Mouse0'&&"+code(newId)+"==='Shift+KeyA'");
        // Retire the legacy primary. The replacement must have a fresh ID and follow Shift+A.
        await p.Click(C(link("primary")+"[data-press-remove]"));await p.Wait(count(primary)+"===1");
        await Map(primary+add);await p.Fill(Device,"mouse");await p.Click(Mod("Ctrl"));await p.Click(Mouse(0));await p.Click(apply);
        await p.Wait(count(primary)+"===2&&"+code(newId)+"==='Shift+KeyA'&&"+inside("PressInput.read("+primaryValue+").bindings[1].code==='Ctrl+Mouse0'&&PressInput.read("+primaryValue+").bindings[1].id!=='primary'"));
        Console.WriteLine("MAP_PROOF 5 mouse buttons, Esc/focus, stale basis, duplicate, FR/US, modifier-only, device change, other action retained.");
        string confirmed=(await p.Eval(raw("Primary"))).S();await save(p,3);
        await p.Click(C(primary+"[data-press-remove]"));
        await p.Wait(count(primary)+"===1&&"+key+".value==='Ctrl+Mouse0'");
        await p.Click(C(primary+"[data-press-remove]"));await p.Wait(count(primary)+"===0");
        await save(p,4);
        await p.Click(C(primary+"[data-press-undo]"));
        await p.Wait(inside(primaryValue+"==="+J(confirmed))+"&&"+count(primary)+"===2");
        await save(p,5);
        return confirmed;
    }

    async Task PlayBindings(Page game,Func<int,int,Task> state)
    {
        await game.Wait("runOutput.tapImage&&job.gameKeys.length===4&&['released:Ctrl+Mouse0','Space','KeyC'].every(k=>job.gameKeys.includes(k))");
        var bounds=await game.Eval("(()=>{const r=canvas.getBoundingClientRect();return {x:r.left+r.width/2+90*Math.min(r.width/canvas.width,r.height/canvas.height),y:r.top+r.height/2}})()");
        double right=bounds!["x"].D(),y=bounds["y"].D();
        await game.KeyPress("Enter","Enter",13);await game.KeyPress("B","KeyB",66,8);
        await game.PhysicalKey(true,"A","KeyA",65,8);await game.PhysicalKey(true,"A","KeyA",65,8,true);
        That((await game.Eval("sent.length===0"))!.GetValue<bool>(),"Retired or premature input");
        await game.PhysicalKey(false,"A","KeyA",65,8);await state(1,60);
        await game.KeyPress("C","KeyC",67);await state(2,240);
        await game.MouseContact(right,y,true,"left",2);
        That((await game.Eval("sent.length===2"))!.GetValue<bool>(),"Premature mouse action");
        await game.MouseContact(right,y,false,"left",2);await state(3,60);
        await game.MouseContact(right,y,true,"left",0);await game.MouseContact(right,y,false,"left",0);await state(4,240);
        await game.KeyPress("A","KeyA",65,8);await state(5,60);
        await game.KeyPress(" ","Space",32);await state(6,240);
        That((await game.Eval("sent.map(x=>x[0]).join(',')==='released:Shift+KeyA,KeyC,released:Ctrl+Mouse0,tap,released:Shift+KeyA,Space'&&!runOutput.inputWarning"))!.GetValue<bool>(),"Duplicate or wrong action");
        File.WriteAllText(Path.Combine(tools.Evidence,"widget-bindings.json"),J(await game.Eval("({keys:job.gameKeys,sent,painted,ack:job.frame.inputAck,sequence:job.frame.inputSequence})")));
    }
}
