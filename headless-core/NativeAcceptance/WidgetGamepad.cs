using static Check;

sealed partial class Scenarios
{
    public Task WidgetGamepad()=>WidgetEdges(EdgeCase.Gamepad);

    async Task CaptureGamepad(Page p,Func<string,string> C,Func<string,string> inside,string phase,string key,Func<Page,int,Task> save)
    {
        const string primary="[data-layout-properties='Sample.Screens::Primary'] ",secondary="[data-layout-properties='Sample.Screens::Secondary'] ";
        const string dlg="[data-press-dialog][open] ";
        string apply=C(dlg+"button"),device=C(dlg+"[data-press-device]"),candidate=C(dlg+"[data-press-choice]");
        string cap(int n)=>C(dlg+"[data-pad-cap=GamepadButton"+n+"]");
        string raw(string name)=>inside("layoutValue('Sample.Screens::"+name+"','KeyCode')");
        async Task Pick(){
            await p.Fill(phase,"released");await p.Wait(phase+".value==='released'");
            await p.Click(C(primary+"[data-press-capture]"));
            await p.Eval(inside("""
                window.padFixture={index:0,id:'synthetic',mapping:'standard',connected:true,buttons:[{pressed:false,value:0}],axes:[1]};
                Object.defineProperty(navigator,'getGamepads',{configurable:true,value:()=>[padFixture]});true
                """));
            await p.Click(C(dlg+"[data-pad-monitor] summary"));
            await p.Wait(C(dlg+"[data-pad-monitor] div")+".textContent.includes('GamepadAxis0Positive')&&"+apply+".disabled");
            await p.Eval(inside("padFixture.buttons[0].pressed=true"));
            await p.Wait(C(dlg+"select")+".value==='GamepadButton0'&&"+C(dlg+"fieldset")+".hidden&&!"+apply+".disabled&&"+key+".value==='Enter'");
            await p.Click(apply);await p.Wait(raw("Primary")+"==='released:GamepadButton0'");
            await p.Click(C(primary+"[data-press-edit]"));
            await p.Wait(device+".value==='gamepad'&&"+cap(0)+".getAttribute('aria-pressed')==='true'");
            await p.Click(cap(4));await p.Escape();
            await p.Wait("!"+device+"&&"+key+".value==='GamepadButton0'");
            await p.Click(C(secondary+"[data-press-manual]"));await p.Fill(device,"gamepad");
            await p.Click(cap(0));await p.Wait(apply+".disabled&&"+candidate+".textContent.includes('이미')");
            for(int i=1;i<=16;i++){
                await p.Click(cap(i));await p.Wait(cap(i)+".getAttribute('aria-pressed')==='true'&&!"+apply+".disabled");
            }
            await p.Click(apply);
            await p.Wait(inside("layoutDirty().length===2&&PressInput.read(layoutValue('Sample.Screens::Secondary','KeyCode')).bindings[1]?.code==='GamepadButton16'"));
        }
        await p.Click(C(primary+"[data-press-edit]"));await p.Fill(device,"gamepad");await p.Click(cap(7));
        await p.Eval(inside("layoutSet('Sample.Screens::Primary','KeyCode','released:Enter')"));
        await p.Click(apply);await p.Wait(apply+".disabled&&"+candidate+".textContent.includes('기준')&&"+raw("Primary")+"==='released:Enter'");
        await p.Click(C(dlg+"[data-press-cancel]"));
        // layoutSet updates the canonical field immediately. Wait for the next
        // layout preview to replace the selector that still owns the old basis.
        await p.Wait("!"+device+"&&"+phase+".value==='released'");
        await p.Fill(phase,"pressed");
        await p.Wait(inside("!layoutDirty().length")+"&&"+phase+".value==='pressed'");
        await Pick();await p.Click(C("#layout-close"));await p.Click(C("#layout-open"));
        await p.Wait(inside("!layoutState.loading&&layoutDirty().length===2")+"&&"+key+".value==='GamepadButton0'");
        await save(p,1);await p.Click(C("#layout-undo"));
        await p.Wait(inside("!tableGroup&&!layoutDirty().length")+"&&"+raw("Primary")+"==='Enter'&&"+raw("Secondary")+"==='Space'");
        await Pick();await save(p,3);
        Console.WriteLine("PAD Home: candidate only, cancel, stale, duplicate, map 0..16, release B0 + press B16/Space, r1 pair r2 Undo r3 pair");
    }

    async Task PlayGamepad(Page game,Func<int,int,Task> state)
    {
        const string release="released:GamepadButton0";
        await game.Wait("job.gameKeys.length===3&&job.gameKeys.includes('GamepadButton16')&&job.gameKeys.includes('Space')");
        await game.Eval("""
            window.padFrames=[];
            socket.addEventListener('message',e=>{const f=JSON.parse(e.data).frame;padFrames.push([performance.now(),f.frame,f.mode,f.inputAck])});
            window.pad={id:'fixture',index:2,connected:true,mapping:'standard',buttons:Array.from({length:17},()=>({pressed:false,value:0})),axes:[1]};
            window.pads=[null,null,pad];window.polls=0;
            Object.defineProperty(navigator,'getGamepads',{configurable:true,value:()=>{polls++;return pads}});
            window.b0=pad.buttons[0];window.b16=pad.buttons[16];
            window.held=key=>Array.from(document.querySelectorAll('#run-keys [data-held]')).some(el=>el.dataset.route===key);
            window.sampled=async()=>{const start=polls;while(polls<start+2)await new Promise(requestAnimationFrame)};
            true
            """);
        async Task Sample(string action){
            await game.Eval(action+";window.baseline=polls;true");
            await game.Wait("polls>=baseline+2",6);
        }
        async Task Check(string condition,string reason)=>That((await game.Eval(condition))!.GetValue<bool>(),reason);
        await Sample("b0.value=0");
        await Sample("b0.value=.65");await Sample("b0.value=.45");
        await Check("held('"+release+"')&&sent.length===0","Missed hold or premature release");
        await Sample("b0.value=.44");await state(1,60);
        await Sample("b16.pressed=true");await state(2,240);
        await Sample("b16.value=1");await Sample("b16.value=.6;b16.pressed=false");
        await Check("held('GamepadButton16')&&sent.length===2","Repeat while held");
        await Sample("b16.value=0;b0.pressed=true");
        await Sample("pad.connected=false");
        await Check("!document.querySelector('[data-held]')&&sent.length===2","Disconnect emitted release");
        await Sample("pad.connected=true");await Sample("b0.pressed=false");
        await Sample("pad.mapping='';b16.pressed=true");await Sample("pad.mapping='standard';b16.pressed=false");
        await Sample("pads.push({...pad,index:3});b16.pressed=true");await Sample("pads.pop();b16.pressed=false");
        await Sample("b0.pressed=true");
        await game.Eval("$('quit').focus()");await game.Wait("!document.querySelector('[data-held]')");
        await Sample("b0.pressed=false;canvas.focus()");
        await Check("sent.length===2","Ambiguous pad, blur or orphan edge emitted an input");
        // Change the browser device snapshot once per sample without waiting for any ACK.
        await game.Eval("""
            (async()=>{
              for(let i=0;i<6;i++){
                b0.pressed=b16.pressed=true;await sampled();
                b0.pressed=b16.pressed=false;await sampled();
              }
            })()
            """);
        try{await state(14,60);}
        finally{Console.WriteLine("PAD session frames "+J(await game.Eval("padFrames.slice(-70)")));}
        await game.KeyPress(" ","Space",32);await state(15,240);
        await Check("sent.map(x=>x[0]).join(',')==='released:GamepadButton0,GamepadButton16,'+'GamepadButton16,released:GamepadButton0,'.repeat(6)+'Space'&&!runOutput.inputWarning","Pad order or keyboard alias changed");
        Console.WriteLine("PAD Play: .65/.45/.44, pressed, no repeats, detach/reconnect, blur, unsupported/multiple ignored, burst 12, Space, ACK 15 counter 85");
        File.WriteAllText(Path.Combine(tools.Evidence,"widget-gamepad.json"),J(await game.Eval("({keys:job.gameKeys,sent,painted,ack:job.frame.inputAck,sequence:job.frame.inputSequence})")));
    }
}
