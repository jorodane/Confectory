using static Check;

sealed partial class Scenarios
{
    async Task CaptureMouse(Page p,string frame,Func<string,string> C,Func<string,string> inside,string phase,string key,Func<Page,int,Task> save)
    {
        const string dlg="[data-press-dialog][open]";
        string pad=C(dlg+" [tabindex]"),list=C(dlg+" select"),apply=C(dlg+" button");
        string secondary=C("[data-layout-properties='Sample.Screens::Secondary'] [data-layout-field='KeyCode']");
        async Task Open(string name){
            await p.Click(C("[data-press-capture='Sample.Screens::"+name+"']"));
            await p.Wait(inside("document.activeElement.matches('[data-press-dialog] [tabindex]')"));
        }
        async Task Pick(string button,int mods,string expected){
            var point=await p.Eval("(()=>{const f="+frame+",e="+pad+",a=f.getBoundingClientRect(),r=e.getBoundingClientRect();return {x:a.left+f.clientLeft+r.left+r.width/2,y:a.top+f.clientTop+r.top+r.height/2}})()");
            double x=point!["x"].D(),y=point["y"].D();
            await p.MouseContact(x,y,true,button,mods);await p.MouseContact(x,y,false,button,mods);
            await p.Wait(list+".value==="+J(expected));
        }
        await Open("Primary");
        await Pick("middle",0,"Mouse1");await Pick("middle",0,"Mouse1");
        await p.Wait(list+".options.length===1");
        await p.Click(C(dlg+" input[value=Alt]"));await p.Wait(C(dlg+" p")+".textContent==='Alt+휠 클릭'");
        await Pick("back",0,"Mouse3");await Pick("forward",0,"Mouse4");
        await p.Wait(list+".options.length===3&&"+list+".selectedOptions[0].textContent==='Mouse 5'");
        await p.Click(C(dlg+" button:last-child"));
        await p.Wait(key+".value==='Enter'&&"+inside("layoutDirty().length===0"));
        async Task Pair(){
            await p.Fill(phase,"released");await p.Wait(phase+".value==='released'");
            await Open("Primary");await Pick("left",8,"Shift+Mouse0");await p.Click(apply);
            await p.Wait(key+".value==='Shift+Mouse0'&&"+phase+".value==='released'");
            await Open("Secondary");await Pick("left",8,"Shift+Mouse0");
            await p.Wait(apply+".disabled&&"+C(dlg+" p")+".textContent.includes('이미')");
            await Pick("right",2,"Ctrl+Mouse2");await p.Wait("!"+apply+".disabled");await p.Click(apply);
            await p.Wait(secondary+".value==='Ctrl+Mouse2'&&"+inside("layoutDirty().length===2"));
        }
        await Pair();
        await p.Click(C("#layout-close"));await p.Click(C("#layout-open"));
        await p.Wait(inside("!layoutState.loading&&layoutDirty().length===2")+"&&"+key+".value==='Shift+Mouse0'&&"+secondary+".value==='Ctrl+Mouse2'");
        await save(p,1);
        await p.Click(C("#layout-undo"));
        await p.Wait(inside("!tableGroup&&layoutDirty().length===0")+"&&"+key+".value==='Enter'&&"+phase+".value==='pressed'&&"+secondary+".value==='Space'");
        await Pair();await save(p,3);
    }

    async Task PlayMouse(Page game,string session,Func<int,int,Task> state)
    {
        await game.Wait("runOutput.tapImage&&job.gameKeys.includes('Ctrl+Mouse2')");
        var bounds=await game.Eval("""
            (()=>{
              window.menus=[];
              for(const type of ['contextmenu','auxclick'])
                canvas.addEventListener(type,e=>menus.push([type,e.button,e.ctrlKey,e.defaultPrevented]));
              canvas.addEventListener('pointerdown',e=>window.contact=e.pointerId);
              const r=canvas.getBoundingClientRect(),scale=Math.min(r.width/canvas.width,r.height/canvas.height);
              return {x:r.left+r.width/2,y:r.top+r.height/2,s:scale};
            })()
            """);
        double x=bounds!["x"].D(),y=bounds["y"].D(),scale=bounds["s"].D(),left=x-90*scale,right=x+90*scale;
        async Task Move(double to){
            await browser.Send("Input.dispatchMouseEvent",new{type="mouseMoved",x=to,y,button="left",buttons=1,modifiers=8},session);
        }
        // A release chord on the right widget is bound to the LEFT action.
        // Lose focus, drag out and back, and explicitly lose capture.
        await game.MouseContact(right,y,true,"left",8);
        await game.Wait("canvas.hasPointerCapture(contact)");
        await game.Eval("$('quit').focus();canvas.focus()");
        await game.MouseContact(right,y,false,"left",8);
        await game.MouseContact(right,y,true,"left",8);await Move(x);await Move(right);await game.MouseContact(right,y,false,"left",8);
        await game.MouseContact(right,y,true,"left",8);
        await game.Eval("canvas.releasePointerCapture(contact)");
        await game.MouseContact(right,y,false,"left",8);
        await game.MouseContact(right,y,true,"left",8);
        That((await game.Eval("sent.length===0&&job.frame.inputSequence===0"))!.GetValue<bool>(),"Cancelled or premature release triggered an action");
        await game.MouseContact(right,y,false);await state(1,60);
        // A different chord on the same point retains the ordinary widget tap.
        await game.PointerClickAt(right,y);await state(2,240);
        await game.MouseContact(left,y,true,"right",2);await state(3,240);
        await game.MouseContact(left,y,false,"right",2);
        await game.MouseContact(left,y,true,"right");await game.MouseContact(left,y,false,"right");
        await game.Wait("menus.some(([t,b,ctrl,blocked])=>t==='contextmenu'&&b===2&&ctrl&&blocked)&&menus.some(([t,b,ctrl,blocked])=>t==='contextmenu'&&b===2&&!ctrl&&!blocked)");
        await game.TouchContact(left,y);await state(4,60);
        That((await game.Eval("sent.map(x=>x[0]).join('|')==='released:Shift+Mouse0|tap|Ctrl+Mouse2|tap'&&!runOutput.inputWarning"))!.GetValue<bool>(),"Mouse route and widget tap were not exclusive");
        File.WriteAllText(Path.Combine(tools.Evidence,"widget-mouse.json"),J(await game.Eval("({sent,painted,menus,ack:job.frame.inputAck,sequence:job.frame.inputSequence})")));
        pass("Confirmed Shift+left release and Ctrl+right down override opposite widgets once, drag/blur/lost capture cancel, only bound context menu suppressed");
    }
}
