using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    async Task CheckScrollInput(Page page,string job,string model)
    {
        const string canvas="document.querySelector('#run-surface')";
        var captures=new List<JsonNode?>();
        int w=320,h=180;
        async Task<(double X,double Y,double Scale)> Ready(){
            await page.Wait("runOutput?.tapSend!=null&&runOutput.scrollEnabled&&runOutput.tapImage?.width==="+w+
                "&&runOutput.tapImage.height==="+h+"&&!"+model+".sceneInputSending",60);
            var r=await page.Eval("(()=>{const c="+canvas+";c.scrollIntoView({block:'center'});const r=c.getBoundingClientRect();const scale=Math.min(r.width/c.width,r.height/c.height);return {x:r.left+(r.width-c.width*scale)/2+60*scale,y:r.top+(r.height-c.height*scale)/2,scale,action:getComputedStyle(c).touchAction}})()");
            That(r!["action"].S()=="none","RunSurface lost touch capture before gesture");
            return (r["x"].D(),r["y"].D(),r["scale"].D());
        }
        const string bg="22,33,45",panel="49,76,104",button="80,120,154",active="32,208,112";
        async Task Observe(int ack,int value,params (int Y,string Color)[] expected){
            string read="(()=>{const g="+canvas+".getContext('2d'),pixel=(x,y)=>g.getImageData(x,y,1,1).data.slice(0,3).join(',');"+
                "return {width:"+canvas+".width,ack:"+job+".frame.inputAck,count:Array.from({length:5},(_,i)=>pixel(i*6,0)).filter(c=>c==='32,208,112').length,"+
                "pixels:Object.fromEntries("+J(expected.Select(e=>e.Y).ToArray())+".map(y=>[y,pixel(60,y)]))}})()";
            string want=J(new{width=w,ack,count=value,pixels=expected.ToDictionary(e=>e.Y.ToString(),e=>e.Color)});
            try{await page.Wait("JSON.stringify("+read+")===JSON.stringify("+want+")");}
            finally{
                captures.Add(await page.Eval(read));
                File.WriteAllText(Path.Combine(tools.Evidence,"scroll-input.json"),J(await page.Eval("gestures")));
                File.WriteAllText(Path.Combine(tools.Evidence,"scroll-frames.json"),J(captures));
            }
        }
        async Task Press(int y,bool touch){
            var (x,top,scale)=await Ready();
            if(touch)await page.TouchContact(x,top+y*scale);else await page.PointerClickAt(x,top+y*scale);
        }
        await Ready();
        await page.Eval("(()=>{window.gestures=[];const c="+canvas+";for(const k of ['pointerdown','pointerup','pointercancel','wheel'])c.addEventListener(k,e=>gestures.push({kind:k,x:e.clientX,y:e.clientY,input:e.pointerType,delta:e.deltaY,action:getComputedStyle(c).touchAction}))})()");
        await Observe(0,0,(109,panel),(110,button),(139,button),(140,bg));
        // Start on a button. Swiping must not also activate it.
        var pos=await Ready();
        await page.TouchSwipe(pos.X,pos.Y+126*pos.Scale,pos.X,pos.Y+66*pos.Scale);
        await Observe(1,0,(49,panel),(50,button),(99,button),(100,panel),(110,button),(139,button),(140,bg));
        await Press(145,false);
        await Observe(2,0,(145,bg));
        await Press(115,true);
        await Observe(3,1,(115,active),(70,button));
        pos=await Ready();await page.WheelAt(pos.X,pos.Y+80*pos.Scale,300);
        await Observe(4,1,(39,bg),(40,active),(79,active),(80,panel),(115,panel));
        await Press(115,false);await Observe(5,1,(115,panel));
        await Press(60,false);await Observe(6,2,(60,active));
        await page.Click("document.querySelector('[data-run-developer]')");
        await page.Fill("document.querySelector('[data-run-resolution]')","custom");await page.Fill("document.querySelector('#run-width')","480");
        await page.Fill("document.querySelector('#run-height')","270");
        await page.Click("document.querySelector('#run-resize')");
        w=480;h=270;await Ready();
        // Scroll 140 clamps to 50, independently of the editor's private extent 500.
        await Observe(6,2,(59,panel),(60,button),(109,button),(110,panel),(120,active),(170,panel));
        await Press(80,true);await Observe(7,3,(80,active),(130,button));
        pos=await Ready();await page.WheelAt(pos.X,pos.Y+80*pos.Scale,-300);
        await Observe(8,3,(80,panel),(110,active),(170,button),(220,panel));
        await Press(195,false);await Observe(9,4,(195,active),(125,button));
    }
}
