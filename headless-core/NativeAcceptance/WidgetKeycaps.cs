using static Check;

sealed partial class Scenarios
{
    async Task<string> CaptureKeycaps(Page p,Func<string,string> C,Func<string,string> inside,string phase,string key,Func<Page,int,Task> save)
    {
        const string primary="[data-layout-properties='Sample.Screens::Primary'] ",secondary="[data-layout-properties='Sample.Screens::Secondary'] ";
        const string dialog="[data-press-dialog][open] ";
        string apply=C(dialog+"button"),layout=C(dialog+"[data-press-layout]"),list=C(dialog+"select"),note=C(dialog+"p");
        string cap(string code)=>C(dialog+"[data-key-cap="+code+"]");
        string value="layoutValue('Sample.Screens::Primary','KeyCode')";
        async Task Open(string selector){
            await p.Click(C(selector));
            await p.Wait(inside("document.activeElement.matches('[data-press-dialog] [tabindex]')"));
            await p.Click(C(dialog+"summary"));
            await p.Wait(cap("KeyA")+"!=null");
        }
        async Task Language(string name){
            await p.Click("document.querySelector('#app-language')");
            await p.Click("document.querySelector('[data-language-option="+name+"]')");
            await p.Click("document.querySelector('#language-preferences button')");
            await p.Wait("document.documentElement.lang==="+J(name)+"&&"+inside("document.documentElement.lang==="+J(name)));
        }
        await Open(primary+"[data-press-capture]");
        await p.Wait(layout+".options.length===5&&"+cap("KeyA")+".textContent==='A'");
        await p.Fill(layout,"ko");await p.Wait(cap("KeyA")+".textContent.includes('ㅁ')&&"+cap("Lang1")+"!=null");
        await p.Fill(layout,"jp");await p.Wait(cap("IntlYen")+".textContent==='¥'&&"+cap("KanaMode")+"!=null");
        await p.Fill(layout,"de");await p.Wait(cap("KeyY")+".textContent==='Z'&&"+cap("KeyZ")+".textContent==='Y'&&"+cap("IntlBackslash")+"!=null");
        await p.Click(C(dialog+"> button:last-child"));
        await p.Wait(C("[data-press-dialog][open]")+"==null&&"+key+".value==='Enter'&&"+inside("!layoutDirty().length"));
        async Task Pair(){
            await p.Fill(phase,"released");await p.Wait(phase+".value==='released'");
            await Open(primary+"[data-press-capture]");
            await p.Click(cap("KeyA"));await p.Click(C(dialog+"input[value=Shift]"));
            await p.Wait(note+".textContent==='Shift+KeyA'");
            await p.Fill(layout,"fr");
            await p.Wait(note+".textContent==='Shift+Q'&&"+cap("KeyA")+".getAttribute('aria-pressed')==='true'&&"+cap("KeyQ")+".textContent==='A'");
            await p.Click(apply);
            await p.Wait(key+".value==='Shift+KeyA'&&"+key+".selectedOptions[0].textContent==='Shift+Q'");
            await Open(secondary+"[data-press-add]");
            await p.KeyPress("A","KeyA",65,8);
            await p.Wait(apply+".disabled&&"+note+".textContent.includes('이미')");
            await p.Fill(layout,"de");
            await p.KeyPress("z","KeyY",90);
            await p.Wait(list+".value==='KeyY'&&"+note+".textContent==='Z'&&!"+apply+".disabled");
            await p.Click(apply);
            await p.Wait(C(secondary+"[data-key-layout=de]")+"!=null&&"+inside("layoutDirty().length===2"));
        }
        await Pair();
        // Reopen a binding, change the layout alone and retain both its ID and the physical code.
        string other="JSON.parse(layoutValue('Sample.Screens::Secondary','KeyCode')).bindings[1]";
        var id=(await p.Eval(inside(other+".id"))).S();
        await Open(secondary+"[data-press-link='"+id+"'] [data-press-capture]");
        await p.Wait(layout+".value==='de'");
        await p.Fill(layout,"fr");await p.Wait(list+".value==='KeyY'&&"+note+".textContent==='Y'");
        await p.Click(apply);
        await p.Wait(inside(other+".code==='KeyY'&&"+other+".id==="+J(id)+"&&"+other+".layout==='fr'"));
        await save(p,1);
        await p.Click(C("#layout-undo"));
        await p.Wait(inside("!tableGroup&&!layoutDirty().length&&"+value+"==='Enter'&&layoutValue('Sample.Screens::Secondary','KeyCode')==='Space'")+"&&"+phase+".value==='pressed'");
        await Pair();await save(p,3);
        string confirmed=(await p.Eval(inside(value))).S();
        await p.Click(C("#layout-close"));await Language("de");await Language("ja");
        await p.Click(C("#layout-open"));
        await p.Wait(inside("!layoutState.loading&&!layoutDirty().length&&"+value+"==="+J(confirmed))+"&&"+key+".selectedOptions[0].textContent==='Shift+Q'&&"+C(secondary+"[data-key-layout=de]")+"!=null");
        await p.Click(C("#layout-close"));await Language("ko");await p.Click(C("#layout-open"));
        await p.Wait(inside("!layoutState.loading&&!layoutDirty().length")+"&&"+key+".value==='Shift+KeyA'");
        return confirmed;
    }

    async Task PlayKeycaps(Page game,Func<int,int,Task> state)
    {
        await game.Wait("job.gameKeys.length===3&&job.gameLayouts?.KeyY==='de'&&job.gameLayouts['released:Shift+KeyA']==='fr'&&$('run-keys').textContent.includes('Shift+Q')&&$('run-keys').textContent.includes('Z 누를 때')");
        // Same printed symbol on a different physical position must not fire.
        await game.KeyPress("Q","KeyQ",81,8);await game.KeyPress("z","KeyZ",90);
        That((await game.Eval("sent.length===0"))!.GetValue<bool>(),"Key labels routed as physical codes");
        await game.KeyPress("Q","KeyA",81,8);await state(1,60);
        await game.KeyPress("z","KeyY",90);await state(2,240);
        await game.KeyPress("A","KeyA",65,8);await state(3,60);
        await game.KeyPress("y","KeyY",89);await state(4,240);
        That((await game.Eval("sent.map(x=>x[0]).join(',')==='released:Shift+KeyA,KeyY,released:Shift+KeyA,KeyY'&&!runOutput.inputWarning"))!.GetValue<bool>(),"Wrong keycap routing");
        File.WriteAllText(Path.Combine(tools.Evidence,"widget-keycaps.json"),J(await game.Eval("({keys:job.gameKeys,layouts:job.gameLayouts,labels:$('run-keys').textContent,events,sent,painted,ack:job.frame.inputAck,sequence:job.frame.inputSequence})")));
    }
}
