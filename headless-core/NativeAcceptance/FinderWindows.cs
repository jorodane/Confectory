using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task FinderWindows()
    {
        string source=Path.Combine(tools.Root,"finder-windows"),other=source+"-other",store=source+"-store",second=other+"-store",config=source+"-home.json";
        string folder=Id("Books"),one=Id("External"),two=Id("Extra"),lib="Integrated.Lib::Books",peer="Integrated.Lib::External";
        string shelf=Id("Shelf"),inner=Id("Inner"),leaf=Id("Page");
        string basis=Id("Seed"),branch=Id("Sprout"),bud=Id("Bud"),twin="Integrated.Lib::Sprout";
        foreach(string root in new[]{source,other})
        {
            await tools.Emit(root);
            Append(root,"project.cproj","""
                element Books category "books.celem";
                element Shelf category "shelf.celem";
                element Inner category "inner.celem";
                element Page object "page.celem";
                element Seed concept "seed.celem";
                element Sprout concept "sprout.celem";
                element Bud concept "bud.celem";
                always Integrated.App::Seed;
                always Integrated.App::Sprout;
                always Integrated.App::Bud;
                always Integrated.App::Shelf;
                always Integrated.App::Inner;
                always Integrated.App::Page;
                element External object "local.celem";
                element Extra object "extra.celem";
                element Numbers schema "numbers.celem";
                element Item10 object "ten.celem";
                element Item2 object "two.celem";
                always Integrated.App::Item10;
                always Integrated.App::Item2;
                always Integrated.App::Books;
                always Integrated.App::External;
                always Integrated.App::Extra;
                """);
            Write(root,"books.celem","category Integrated.App::Books { value editorBrowserGroup = \"concept\"; }");
            Write(root,"shelf.celem",$"category {shelf} {{ value editorFolder = {J(folder)}; }}");
            Write(root,"inner.celem",$"category {inner} {{ value editorFolder = {J(shelf)}; }}");
            Write(root,"page.celem",$"object {leaf} {{ use schema {Id("Numbers")}; data Score = 4; value editorFolder = {J(inner)}; }}");
            Write(root,"seed.celem",$"concept {basis} {{ description {J("Root")}; value editorFolder = {J(folder)}; }}");
            Write(root,"sprout.celem",$"concept {branch} extends {basis} {{ description {J("Local")}; value editorFolder = {J(inner)}; }}");
            Write(root,"bud.celem",$"concept {bud} extends {branch} {{ description {J("Leaf")}; value editorFolder = {J(shelf)}; }}");
            Append(root,"lib/pack.cpack","element Sprout concept "+J("sprout.celem")+";");
            Write(root,"lib/sprout.celem",$"concept {twin} {{ description {J("Peer")}; value editorFolder = {J(lib)}; }}");
            Write(root,"numbers.celem","schema Integrated.App::Numbers { field Score single general int; }");
            Write(root,"local.celem",$"object {one} {{ use schema {Id("Numbers")}; data Score = {(root==source?1:91)}; value editorFolder = {J(folder)}; }}");
            Write(root,"extra.celem",$"object {two} {{ use schema {Id("Numbers")}; data Score = 2; value editorFolder = {J(folder)}; }}");
            foreach(var (file,n) in new[]{("ten",10),("two",2)})
                Write(root,file+".celem",$"object {Id("Item"+n)} {{ use schema {Id("Numbers")}; data Score = {n}; value editorFolder = {J(folder)}; }}");
            Append(root,"lib/pack.cpack","element Books category \"books.celem\";");
            Write(root,"lib/books.celem","category Integrated.Lib::Books { value editorBrowserGroup = \"concept\"; }");
            Append(root,"lib/object.celem",$"value editorFolder = {J(lib)};");
        }
        var original=Snapshot(source);var originalB=Snapshot(other);
        var (approval,_)=await tools.Inspect(source,store);var (approvalB,_)=await tools.Inspect(other,second);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{
            new{id="shared",label="Finder A",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash},
            new{id="other",label="Finder B",root=other,store=second,projectFile=Path.Combine(other,"project.cproj"),approval=approvalB,collaborationOwnerHash=hash}
        }}));
        string project="shared";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string In(string js)=>Q("iframe[data-project="+project+"]")+".contentWindow.eval("+J(js)+")";
        string E(string css)=>In(Q(css));
        // Floating windows and the canvas have separate DOM parents. Use
        // the editor's persisted order when visiting the same three browsers.
        string Panel(int i)=>"orderedPanels().filter(w=>w.finder)["+i+"]?.card";
        string Part(int i,string css)=>In(Panel(i)+"?.querySelector("+J(css)+")");
        string Node(int i,string id)=>Part(i,"[data-finder-node='"+id+"']");
        string Back(string id)=>E("[data-id='"+id+"'] [data-finder-back]");
        string Focus(string expr)=>In("document.activeElement")+"==="+expr;
        string Tree(int i)=>Part(i,"[data-finder-hierarchy]");
        string Split(int i)=>Part(i,".finder-divider");
        string TreeWidth(int i)=>Part(i,".finder-tree")+".offsetWidth";
        string Route(int i,string id)=>Part(i,"[data-finder-folder='"+id+"']");
        string Fold(int i,string id)=>Part(i,"[data-finder-fold='"+id+"']");
        string Here(int i,string id)=>Route(i,id)+"?.getAttribute('aria-current')==='location'";
        string Search(int i)=>Part(i,"input[type=search]");
        string Area(int i)=>Part(i,".finder-groups [aria-pressed=true]");
        string Group(int i,string name)=>Part(i,".finder-groups [data-area='"+name+"']");
        string Kind(int i)=>Part(i,"[data-finder-kind]");
        string Sort(int i)=>Part(i,"[data-finder-sort]");
        string Rows(int i)=>In("[..."+Panel(i)+".querySelectorAll('[data-finder-open]')].map(b=>b.dataset.finderOpen).join(',')");
        string Filters(int i,string a,string k,string s)=>Area(i)+"?.dataset.area==="+J(a)+"&&"+Kind(i)+"?.value==="+J(k)+"&&"+Sort(i)+"?.value==="+J(s);
        string Label(int i,string id)=>Part(i,"[data-finder-open='"+id+"']");
        string Mark(int i,string id)=>Part(i,"[data-finder-select='"+id+"']");
        string Cell(string id)=>E("[data-sheet] [data-table-row='"+id+"'] [data-table-field=Score] input");
        string Field(string id)=>Page.State(id,"Score");
        string Close(string panel)=>In("[..."+panel+".header.querySelectorAll('button')].find(b=>b.textContent==='닫기')");
        async Task Open(Page p)
        {
            await p.Click(Q("#project-list [data-open-project="+project+"]"));
            await p.Wait("selected==="+J(project)+"&&editors.get("+J(project)+")?.ready===true");
            if((await p.Eval(E("#finder")+".hidden"))!.GetValue<bool>())await p.Click(E("#finder-toggle"));
        }
        async Task Start(HomeHost host,Page p)
        {
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));
            await p.Wait("!"+Q("#catalog")+".hidden");await Open(p);
        }
        async Task ClickInProject(Page p,string target,bool twice=false,bool context=false)
        {
            await p.Wait("Boolean("+target+")");
            var point=await p.Eval("(el=>{el.scrollIntoView({block:'nearest',inline:'nearest'});const doc=el.ownerDocument,f=doc.defaultView.frameElement,"+
                "r=el.getBoundingClientRect(),o=f.getBoundingClientRect(),x=r.x+r.width/2,y=r.y+r.height/2,X=x+o.left+f.clientLeft,Y=y+o.top+f.clientTop;"+
                "return {x:X,y:Y,hit:el.contains(doc.elementFromPoint(x,y))&&document.elementFromPoint(X,Y)===f}})("+target+")");
            That(point!["hit"]!.GetValue<bool>(),"Finder control obscured "+target+" "+point);
            if(context)await p.PointerContextAt(point["x"].D(),point["y"].D());
            else if(twice)await p.PointerDoubleClickAt(point["x"].D(),point["y"].D());
            else await p.PointerClickAt(point["x"].D(),point["y"].D());
        }
        async Task Browse(Page p,int index,string category,string search,string id)
        {
            await ClickInProject(p,E("#finder-new"));
            await p.Wait(In("document.activeElement==="+Panel(index)+".querySelector('input[type=search]')"));
            await p.Wait(Filters(index,"concept","","original")+"&&"+Tree(index)+".getAttribute('aria-pressed')==='true'&&"+Route(index,folder));
            if(project=="shared"){
                if(index==1)await ClickInProject(p,Group(index,""));
                await p.Wait(Here(index,"")+"&&"+Route(index,folder)+".title.includes('Integrated.App')&&"+Route(index,lib)+".title.includes('Integrated.Lib')&&"+Route(index,inner)+"&&!"+Route(index,leaf));
            }
            if(project=="shared"){
                if(index==0){
                    await p.Wait(TreeWidth(index)+"===160");
                    await p.ProjectDragOffset(Split(index),32,0,true,false,()=>p.Wait(TreeWidth(index)+"===192"));
                    await p.Wait(TreeWidth(index)+"===160");
                    await p.ProjectDragOffset(Split(index),32,0,false,false,()=>p.Wait(TreeWidth(index)+"===192"));
                    await ClickInProject(p,Split(index));await p.Wait(TreeWidth(index)+"===0");
                    await p.KeyPress("Enter","Enter",13);await p.Wait(TreeWidth(index)+"===192");
                    await p.KeyPress("ArrowLeft","ArrowLeft",37);await p.Wait(TreeWidth(index)+"===176");
                    await p.Click(Group(index,"info"));
                    await p.Wait("!"+Route(index,folder)+"&&!"+Route(index,lib));await p.Fill(Kind(index),"schema");await p.Fill(Search(index),"Numbers");
                    await p.Wait(Filters(index,"info","schema","original")+"&&"+Label(index,Id("Numbers"))+"&&!"+Label(index,folder));
                    await p.Click(Group(index,"concept"));
                    await p.Wait(Search(index)+".value===''&&!"+Label(index,Id("Numbers")));
                }
                if(index==1){
                    await p.Fill(Search(index),"Numbers");
                    await p.Wait(Label(index,Id("Numbers"))+"&&"+Mark(0,one)+".checked");
                    await p.Fill(Kind(index),"object");
                    await p.Wait(Filters(index,"","object","original")+"&&"+Rows(index)+"===''&&"+Mark(0,one)+".checked");
                    await p.Fill(Kind(index),"schema");
                    await p.Wait(Label(index,Id("Numbers"))+"&&"+Search(index)+".value==='Numbers'");
                }
                await p.Fill(Kind(index),"object");await p.Fill(Sort(index),"name");
            }
            await p.Fill(Search(index),"Books");
            await p.Wait(Label(index,folder)+"?.textContent.includes('Integrated.App')&&"+Label(index,lib)+"?.textContent.includes('Integrated.Lib')");
            await ClickInProject(p,Label(index,category));
            if(project=="shared"&&index==0){
                await p.Fill(Search(index),"missing");
                await p.Wait(Rows(index)+"===''&&"+Here(index,folder)+"&&"+Route(index,inner));
                await ClickInProject(p,Route(index,inner));
                await p.Wait(Here(index,inner)+"&&"+Search(index)+".value===''&&"+Label(index,leaf)+"&&"+Filters(index,"concept","object","name"));
                await ClickInProject(p,Part(index,"[data-finder-up]"));
                await p.Wait(Here(index,shelf)+"&&"+Label(index,inner)+"&&!"+Label(index,leaf));
                await ClickInProject(p,Route(index,""));
                await p.Wait(Here(index,"")+"&&"+Label(index,folder)+"&&"+Label(index,lib));
                await ClickInProject(p,Route(index,lib));
                await p.Wait(Here(index,lib)+"&&"+Label(index,peer)+"&&!"+Label(index,one));
                await ClickInProject(p,Route(index,folder));
                await p.Fill(Search(index),"Item");
                await p.Wait(Rows(index)+"==="+J(Id("Item2")+","+Id("Item10")));
                await p.Fill(Sort(index),"name-desc");
                await p.Wait(Rows(index)+"==="+J(Id("Item10")+","+Id("Item2")));
                await p.Fill(Search(index),"Ex");
                await p.Click(Group(index,"info"));
                await p.Wait(Filters(index,"info","schema","name-desc")+"&&"+Search(index)+".value==='Numbers'&&"+Label(index,Id("Numbers")));
                await p.Click(Group(index,"module"));await p.Fill(Kind(index),"schema");
                await p.Wait(Filters(index,"module","schema","name-desc")+"&&"+Label(index,Id("Numbers")));
                await p.Click(Group(index,"concept"));
                await p.Wait(Filters(index,"concept","object","name-desc")+"&&"+Search(index)+".value==='Ex'&&"+Label(index,one)+"&&!"+Label(index,peer));
            }
            await p.Fill(Search(index),search);await ClickInProject(p,Mark(index,id));
            await p.Wait(Mark(index,id)+".checked&&!"+Mark(index,id==one?peer:one));
        }
        await using(var host=await StartHome(config))
        {
            await host.ParticipantReply("owner shared "+secret,true);await host.ParticipantReply("owner other "+secret,true);
            await using var p=await browser.NewPage(host.Url);await p.Viewport(2048,1080);await Start(host,p);
            // Project tabs and window browsers must agree on scope and owner.
            string Main(string id)=>E("#browse-list [data-browse-id='"+id+"']");
            async Task AreaClick(string group)=>await ClickInProject(p,E("#finder-areas [data-area='"+group+"']"));
            await AreaClick("concept");
            await p.Fill(E("#catalog-search"),"Books");
            await p.Wait(Main(folder)+"&&"+Main(lib)+"&&!"+Main(leaf));
            await ClickInProject(p,Main(folder));
            await p.Wait(Main(shelf)+"&&"+Main(basis)+"&&!"+Main(branch)+"&&!"+Main(peer));
            await p.Fill(E("#catalog-search"),"Sprout");
            await p.Wait(Main(branch)+"&&!"+Main(twin));
            await AreaClick("module");await p.Wait(Main(Id("Numbers"))+"&&!"+Main(branch));
            await AreaClick("feature");await p.Wait(Main(Id("FirstBody"))+"&&!"+Main(Id("Numbers")));
            await AreaClick("concept");
            await p.Wait(Main(branch)+"&&!"+Main(twin)+"&&"+E("#catalog-search")+".value==='Sprout'");
            await ClickInProject(p,E("#browse-up"));
            await p.Wait(Main(folder)+"&&!"+Main(branch)+"&&!"+Main(peer));
            await ClickInProject(p,Main(lib));
            await p.Wait(Main(peer)+"?.textContent.includes('읽기 전용')&&!"+Main(one));
            await AreaClick("");await p.Wait(In("documents.size===0"));
            Console.WriteLine("BROWSER group return, direct folders, reachable variations and read-only pack names");
            await p.Fill(E("#catalog-search"),"Anchorone");
            await Browse(p,0,folder,"Ex",one);
            await ClickInProject(p,Fold(0,shelf));
            await p.Wait(Fold(0,shelf)+".getAttribute('aria-expanded')==='false'&&!"+Route(0,inner)+"&&"+Mark(0,one)+".checked&&"+Search(0)+".value==='Ex'");
            await ClickInProject(p,Tree(0));await p.Wait(TreeWidth(0)+"===0&&"+Mark(0,one)+".checked");
            await ClickInProject(p,Tree(0));await p.Wait(TreeWidth(0)+"===176&&!"+Route(0,inner));
            await Browse(p,1,lib,"ternal",peer);
            await ClickInProject(p,Fold(1,""));
            await p.Wait("!"+Route(1,lib)+"&&"+Mark(1,peer)+".checked&&"+Search(1)+".value==='ternal'&&"+Here(0,folder));
            await ClickInProject(p,Fold(1,""));
            await ClickInProject(p,Fold(1,folder));
            string branches=Here(0,folder)+"&&"+Here(1,lib)+"&&"+Route(0,shelf)+"&&!"+Route(0,inner)+"&&!"+Route(1,shelf)+"&&"+TreeWidth(0)+"===176&&"+TreeWidth(1)+"===160";
            await p.Wait(branches);
            await ClickInProject(p,Search(0));await p.Wait(In("activePanel==="+Panel(0)+".dataset.id"));
            await ClickInProject(p,Search(1));await p.Wait(In("activePanel==="+Panel(1)+".dataset.id"));
            await p.Wait(Search(0)+".value==='Ex'&&"+Mark(0,one)+".checked&&"+E("#catalog-search")+".value==='Anchorone'");
            string pair=Filters(0,"concept","object","name-desc")+"&&"+Filters(1,"","object","name");
            await p.Wait(pair+"&&"+Rows(0)+"==="+J(two+","+one));
            await p.Fill(Sort(0),"name");
            await p.Wait(Rows(0)+"==="+J(one+","+two)+"&&"+Mark(0,one)+".checked&&"+Mark(1,peer)+".checked");
            await p.Fill(Sort(0),"name-desc");
            // Browser-only layouts must survive before any document has been opened.
            await ClickInProject(p,E("#finder-new"));
            await ClickInProject(p,Group(2,""));
            string body=Part(2,".panel-body");
            await p.Eval(body+".scrollTop=85");
            await p.Wait(body+".scrollTop===85&&"+Part(0,".panel-body")+".scrollTop===0");
            await p.Wait(In("JSON.parse(sessionStorage.getItem(layoutKey)).panels.some(e=>e.finder&&e.scroll===85)&&documents.size===0"));
            string diagnostic=In("JSON.stringify([...windows.values()].filter(w=>w.finder).map(w=>({id:w.id,scroll:w.body.scrollTop,max:w.body.scrollHeight-w.body.clientHeight,visible:!w.card.hidden,layout:finderLayout(w)})))");
            for(int passIndex=0;passIndex<3;passIndex++){
                var before=await p.Eval(diagnostic);
                try{
                    await p.Navigate(host.Url);await Start(host,p);
                    await p.Wait(body+"?.scrollTop===85&&"+Search(0)+"?.value==='Ex'&&"+Search(1)+"?.value==='ternal'&&"+Mark(0,one)+"?.checked&&"+Mark(1,peer)+"?.checked");
                    await p.Wait(pair+"&&"+Rows(0)+"==="+J(two+","+one));
                    await p.Wait(branches);
                }catch(TimeoutException error){
                    throw new InvalidOperationException("Reload "+passIndex+" before "+before+" after "+await p.Eval(diagnostic),error);
                }
            }
            await p.Click(Close("windows.get("+Panel(2)+".dataset.id)"));
            await ClickInProject(p,Label(1,peer));await p.Wait(In("windows.has("+J(peer)+")&&!catalogEntries.get("+J(peer)+").canWrite"));
            await p.Click(Close("windows.get("+J(peer)+")"));
            await ClickInProject(p,Label(0,one));await p.Wait(In(Field(one)+"?.saved.value===1"));
            await p.Fill(In(Field(one)+".input"),"71");await p.Wait(In(Field(one)+".dirty"));
            await p.Click(Close("windows.get("+J(one)+")"));
            // The folder is selected by context, not by the current query or checked object.
            string menuOpen=E("#window-popup [data-finder-child=open]"),place=E("#window-popup [data-finder-child=place]");
            string child="windows.get("+Panel(2)+".dataset.id)";
            string ParentKept()=>Search(0)+".value==='Ex'&&"+Mark(0,one)+".checked&&"+Search(1)+".value==='ternal'&&"+Mark(1,peer)+".checked";
            await ClickInProject(p,Search(0));
            await ClickInProject(p,Route(0,lib),context:true);
            await p.Wait(Focus(menuOpen));
            // A deferred scroll signal after right-click must not dismiss a visible anchor.
            await p.Eval(In("$('workspace-surface').dispatchEvent(new Event('scroll'))"));
            await p.Wait(Focus(menuOpen));await p.Escape();
            await p.Wait("!"+menuOpen+"&&"+Focus(Route(0,lib))+"&&!"+Search(2)+"&&"+ParentKept());
            await ClickInProject(p,Route(0,lib),context:true);
            await ClickInProject(p,menuOpen);
            await p.Wait(Focus(Search(2))+"&&"+Label(2,peer)+"&&!"+Label(2,one)+"&&"+ParentKept());
            await ClickInProject(p,Tree(2));await p.Wait(Here(2,lib)+"&&!"+Route(2,folder)+"&&"+Part(2,"[data-finder-up]")+".disabled");
            await p.Click(Close(child));
            await ClickInProject(p,Route(0,folder),context:true);
            await ClickInProject(p,place);
            await p.Wait(Focus(Search(2))+"&&"+Label(2,one)+"&&!"+Label(2,peer)+"&&"+ParentKept());
            await p.Wait(In("deskCanvas.selection().includes(deskCanvas.panelKey("+child+"))&&activePanel==="+child+".id"));
            That((await p.Eval(In("((a,b)=>{const r=a.getBoundingClientRect(),s=b.getBoundingClientRect();"+
                "return Math.min(r.right,s.right)>Math.max(r.left,s.left)&&Math.min(r.bottom,s.bottom)>Math.max(r.top,s.top)&&"+
                "+getComputedStyle(b).zIndex>+getComputedStyle(a).zIndex})("+Panel(0)+","+Panel(2)+")")))!.GetValue<bool>(),"Placed Finder not above overlapping origin");
            await ClickInProject(p,Tree(2));
            await p.Wait(Here(2,folder)+"&&"+Route(2,inner)+"&&!"+Route(2,lib)+"&&!"+Route(0,inner));
            await ClickInProject(p,Label(2,shelf));await p.Wait(Here(2,shelf));
            await ClickInProject(p,Label(2,inner));await p.Wait(Label(2,leaf)+"&&"+ParentKept());
            await ClickInProject(p,Part(2,"[data-finder-root]"));
            await p.Wait(Here(2,folder)+"&&"+Part(2,"[data-finder-root]")+".disabled");
            await p.Fill(Search(2),"External");await ClickInProject(p,Mark(2,one));
            var placement=await p.Eval(In("JSON.stringify("+child+".geometry)"));
            await p.Click(Close(child));await ClickInProject(p,E("#finder-reopen"));
            await p.Wait(Here(2,folder)+"&&"+Search(2)+".value==='External'&&"+Mark(2,one)+".checked&&"+ParentKept());
            That((await p.Eval(In("JSON.stringify("+child+".geometry)")))!.S()==placement!.S(),"Child changed location on reopen");
            await ClickInProject(p,Label(2,one));
            await p.Wait(In(Field(one)+"?.input.value==='71'&&"+Field(one)+".dirty"));
            await p.Click(Close("windows.get("+J(one)+")"));await p.Click(Close(child));
            That(Frames(store).Count==0,"Opening the rooted Finder committed a change");
            Console.WriteLine("PASS Finder children: pointer menu, Escape returns to exact folder, duplicate names, frontmost overlap, subtree root, independent filters, reopen geometry, same closed draft, no write");
            await p.Click(Close("windows.get("+Panel(1)+".dataset.id)"));
            await ClickInProject(p,E("#finder-reopen"));
            await p.Wait(Search(1)+"?.value==='ternal'&&"+Mark(1,peer)+"?.checked");
            await p.Wait(pair+"&&"+branches);
            await ClickInProject(p,Fold(1,folder));
            await p.Wait(Route(1,inner)+"&&!"+Route(0,inner)+"&&"+Mark(1,peer)+".checked");
            await ClickInProject(p,Route(1,inner));
            await p.Wait(Label(1,leaf)+"&&"+Mark(0,one)+".checked&&"+In("documents.get("+J(one)+").fields.get('Score').dirty"));
            // Real admitted graph: Sprout belongs to Inner but extends Seed in Books.
            // The sibling pack owns a second Sprout. Neither name is a route key.
            await p.Fill(Kind(1),"concept");
            await p.Wait(Here(1,inner)+"&&!"+Label(1,branch)+"&&!"+Label(1,twin)+"&&"+Node(1,branch)+".title.includes('Integrated.App')&&"+Node(1,twin)+".title.includes('Integrated.Lib')");
            await ClickInProject(p,Fold(1,basis));
            await p.Wait("!"+Node(1,branch)+"&&!"+Node(1,bud)+"&&"+Node(1,twin)+"&&"+Node(0,branch));
            await ClickInProject(p,Fold(1,basis));
            await ClickInProject(p,Route(1,folder));await p.Fill(Search(1),"Bud");
            await p.Wait(Label(1,bud)+"&&!"+Label(1,branch)+"&&"+Mark(0,one)+".checked");
            await ClickInProject(p,Node(1,branch));
            await p.Wait(Focus(Label(1,branch))+"&&"+Mark(1,branch)+".checked&&"+Search(1)+".value===''&&!"+Label(1,twin)+"&&"+In("!documents.has("+J(branch)+")"));
            await p.Click(Part(1,"[data-finder-up]"));await p.Wait(Here(1,folder)+"&&"+Label(1,basis));
            await p.Fill(Search(1),"Sprout");
            await p.Wait(Label(1,branch)+"&&!"+Label(1,twin));
            await ClickInProject(p,Node(1,twin),true);
            await p.Wait(Back(twin)+"&&"+In("!catalogEntries.get("+J(twin)+").canWrite&&!windows.has("+J(branch)+")"));
            await p.Click(Back(twin));await p.Wait(Focus(Node(1,twin))+"&&"+Here(1,folder)+"&&"+Search(1)+".value==='Sprout'");
            await p.Click(Close("windows.get("+J(twin)+")"));
            await p.Click(Label(1,branch));
            string description=Page.State(branch,"$description");
            await p.Wait(Back(branch)+"&&"+In(description+"?.input.value==='Local'"));
            await p.Fill(In(description+".input"),"Edited without saving");
            await p.Wait(In(description+".dirty"));
            await p.Click(Back(branch));
            await p.Wait(Focus(Label(1,branch))+"&&"+Search(1)+".value==='Sprout'&&"+Mark(0,one)+".checked&&"+Search(0)+".value==='Ex'");
            await p.Click(Close("windows.get("+J(branch)+")"));
            await p.Click(Group(1,"info"));await p.Fill(Kind(1),"schema");await p.Fill(Search(1),"Numbers");
            await p.Wait(Node(1,Id("Numbers"))+"&&!"+Node(1,twin));
            await p.Click(Node(1,Id("Numbers")));await p.Wait(Focus(Label(1,Id("Numbers"))));
            await p.Click(Label(1,Id("Numbers")));await p.Wait(Back(Id("Numbers")));
            await p.Click(Back(Id("Numbers")));await p.Wait(Focus(Label(1,Id("Numbers"))));
            await p.Click(Close("windows.get("+J(Id("Numbers"))+")"));
            await p.Click(Group(1,""));await p.Wait(Search(1)+".value==='Sprout'&&"+Label(1,branch));
            await p.Click(Label(1,branch));await p.Wait(In(description+".input.value==='Edited without saving'&&"+description+".dirty"));
            await p.Click(Back(branch));await p.Click(Close("windows.get("+J(branch)+")"));
            await p.Fill(Kind(1),"object");
            // Invalid cycles cannot be committed. Exercise the projection separately
            // without injecting invalid entries into the live project or its catalog.
            That((await p.Eval(In("""
                (()=>{
                  const entries=new Map([['A','B'],['B','A'],['C','A'],['X','missing'],['Hidden',null],['Ok',null]]
                    .map(([id,parent])=>[id,{id,parent,kind:'concept',inherited:id!=='Ok'}]));
                  const tree=finderBranches(new Set(entries.keys()),'concept',entries);
                  return tree.parents.size===1&&tree.parents.get('Ok')==='';
                })()
                """)))!.GetValue<bool>(),"Unproven concept path became a root");
            That(Frames(store).Count==0,"Tree selection, inspection or local edit saved");
            Console.WriteLine("PASS Finder branches: cross-classification search, focused variation and double-click to read-only twin, schema round trip, closed concept draft, isolated projection cycle and missing parent");
            await p.Click(Part(1,"[data-finder-root]"));await p.Fill(Search(1),"Books");await p.Click(Label(1,folder));
            await p.Fill(Search(1),"External");await p.Click(Label(1,one));
            await p.Wait(In(Field(one)+"?.input.value==='71'"));
            await p.Click(Mark(0,two));await p.Click(Part(0,"[data-finder-table]"));
            await p.Wait(Cell(one)+"?.value==='71'&&"+Cell(two)+"?.value==='2'");
            await p.Fill(Cell(two),"72");await p.Fill(Cell(one),"73");await p.Wait(In(Field(one)+".input.value==='73'"));
            await p.Click(Q("#home-button"));project="other";await Open(p);
            await p.Wait("!"+E("[data-finder-window]"));
            await Browse(p,0,folder,"External",one);await p.Click(Label(0,one));
            await p.Wait(In(Field(one)+"?.input.value==='91'"));await p.Fill(In(Field(one)+".input"),"93");
            await p.Wait(In(Field(one)+".dirty"));
            await p.Click(Q("#project-tabs [data-editor=shared]"));project="shared";
            await p.Wait(Cell(one)+".value==='73'&&"+Mark(0,two)+".checked&&"+Search(1)+".value==='External'");
            var invite=await host.ParticipantReply("invite shared Reader viewer",true);
            await using var q=await browser.NewPage(host.Url+"project/shared/");
            await q.Fill(Q("#token"),invite["invitation"].S());await q.Click(Q("#join"));await q.Wait("connected");
            await q.Open(one);await q.Wait(Field(one)+".input.disabled&&"+Field(one)+".input.value==='1'");
            That(Frames(store).Count==0&&Frames(second).Count==0,"Finder navigation submitted a declaration");
            await p.Click(E("[data-sheet-all]"));await p.Click(E("[data-sheet-save]"));
            await p.Wait(In("!tableGroup&&"+Field(one)+".saved.value===73"));await q.Wait(Field(one)+".input.value==='73'");
            That(Frames(store).Count==1,"Finder table save split");
            await p.Click(E("[data-sheet-group-undo]"));await p.Wait(Cell(one)+".value==='1'&&"+Cell(two)+".value==='2'");
            await q.Wait(Field(one)+".input.value==='1'");
            await p.Wait(In("documents.get("+J(branch)+").fields.get('$description').dirty&&documents.get("+J(branch)+").fields.get('$description').saved.value==='Local'"));
            await p.Click(Q("#project-tabs [data-editor=other]"));project="other";
            await p.Wait(In(Field(one)+".input.value==='93'&&"+Field(one)+".dirty"));
            await p.Click(Q("#project-tabs [data-editor=shared]"));project="shared";
            await p.Fill(E("#catalog-search"),"Books");
            await p.Click(E("[data-context-for='"+folder+"']"));
            await p.Click(E("#context-menu [data-finder-child=open]"));
            await p.Wait(Label(2,one)+"&&!"+Label(2,peer));
            await p.Click(Tree(2));await p.Click(Route(2,inner));
            await p.Fill(Search(2),"Page");await p.Wait(Label(2,leaf)+"&&"+Here(2,inner));
            var savedWindows=await p.Eval(diagnostic);
            await p.Navigate(host.Url);await Start(host,p);
            try{
                await p.Wait(Search(0)+"?.value==='Ex'&&"+Mark(0,one)+"?.checked&&"+Mark(0,two)+"?.checked&&"+Search(1)+"?.value==='External'&&!"+Mark(1,one)+"?.checked&&"+Cell(one)+"?.value==='1'");
            }catch(TimeoutException error){
                throw new InvalidOperationException("After grouped Undo "+savedWindows+" restored "+await p.Eval(diagnostic)+" cell "+await p.Eval(Cell(one)+"?.value"),error);
            }
            await p.Wait(pair+"&&"+Rows(0)+"==="+J(two+","+one));
            await p.Click(Group(0,"info"));
            await p.Wait(Filters(0,"info","schema","name-desc")+"&&"+Search(0)+".value==='Numbers'&&"+Label(0,Id("Numbers"))+"&&"+Label(1,one));
            await p.Click(Group(0,"concept"));
            await p.Wait(pair+"&&!"+Mark(0,one)+".checked&&"+Search(0)+".value==='Ex'");
            await p.Click(Mark(0,one));
            await p.Wait(Label(2,leaf)+"&&"+Here(2,inner)+"&&"+Search(2)+".value==='Page'&&!"+Route(2,lib)+"&&!"+Area(2));
            await p.Click(Part(2,"[data-finder-root]"));
            await p.Wait(Label(2,one)+"&&"+Here(2,folder)+"&&!"+Label(2,peer));
            Console.WriteLine("PASS Home sidebar child retained exact root, inner location and query on reload");
            await p.Eval(In("call('/api/disconnect',{})"));
            await p.Wait(Search(2)+".disabled&&!"+Label(2,one)+"&&"+Part(2,"[data-finder-root]")+".disabled");
            await p.Wait(Tree(0)+".disabled&&!"+Route(0,folder)+"&&!"+Route(1,folder));
            await p.Wait(Area(0)+".disabled&&"+Kind(0)+".disabled&&"+Sort(1)+".disabled");
            await p.Wait(In("!connected")+"&&"+Search(0)+".disabled&&"+Search(1)+".disabled&&!"+Mark(0,one)+"&&!"+Label(1,one));
            That(Frames(store).Count==2&&Frames(second).Count==0,"Exploration changed another project or lost grouped Undo");
        }
        // Fresh hosts retain only confirmed data. The two sources and the
        // destination must all be simultaneously hit-testable in the project.
        string into=E("[data-sheet] [role=status]");
        string count=E("[data-sheet] [data-table-row='"+peer+"'] [data-table-field=Count] input");
        string Members(params string[] ids)=>In("[...document.querySelectorAll('[data-sheet] [data-sheet-object]')].map(el=>el.dataset.sheetObject).join(',')==="+J(string.Join(",",ids)));
        async Task OpenPair(HomeHost host,Page p)
        {
            await p.Viewport(2600,1120);await Start(host,p);
            foreach(var (i,id) in new[]{(0,folder),(1,lib)}){
                await p.Click(E("#finder-new"));
                await p.Fill(Search(i),"Books");await p.Click(Label(i,id));
            }
            await p.Click(E("#sheet-new"));await p.Wait(into+"&&"+Members());
            await p.Click(Mark(0,one));await p.Click(Mark(0,two));await p.Click(Mark(1,peer));
        }
        await using(var host=await StartHome(config))
        {
            await host.ParticipantReply("owner shared "+secret,true);await host.ParticipantReply("owner other "+secret,true);
            await using var p=await browser.NewPage(host.Url);
            await OpenPair(host,p);
            await p.Click(Label(0,one));await p.Fill(In(Field(one)+".input"),"81");await p.Wait(In(Field(one)+".dirty"));
            await p.Click(Close("windows.get("+J(one)+")"));
            await p.Fill(E("#catalog-search"),"Item2");await p.Click(E("[data-select-id='"+Id("Item2")+"']"));
            await p.Fill(E("#catalog-search"),"Extra");await p.Click(E("[data-select-id='"+two+"']"));
            await p.ProjectPointer(Label(0,two),into,cancel:true);
            await p.Wait(Members()+"&&"+Mark(0,one)+".checked&&"+Mark(0,two)+".checked&&"+Mark(1,peer)+".checked");
            await p.ProjectPointer(Label(0,two),Search(1));
            await p.Wait(Members()+"&&"+In("windows.size===3&&!windows.has("+J(two)+")"));
            await p.Click(Mark(0,basis));await p.ProjectPointer(Label(0,two),into);
            await p.Wait(into+".textContent.includes('객체만')&&"+Members());await p.Click(Mark(0,basis));
            Console.WriteLine("PASS Finder drop cancellation, off-table and mixed selection refused");
            await p.Click(Q("#home-button"));project="other";await Open(p);
            await p.Click(E("#sheet-new"));await p.Wait(into+"&&"+Members());
            await p.Click(Q("#project-tabs [data-editor=shared]"));project="shared";await p.Wait(In("homeActive"));
            await p.ProjectPointer(Label(0,two),into,beforeRelease:async()=>{
                await p.Click(Q("#project-tabs [data-editor=other]"));
                await p.Wait(In("!homeActive"));
            });
            project="other";await p.Wait(In("homeActive")+"&&"+Members());
            await p.Click(Q("#project-tabs [data-editor=shared]"));project="shared";
            await p.Wait(In("homeActive")+"&&"+Members());
            await p.ProjectPointer(Label(0,two),into);
            await p.Wait(Members(two,one)+"&&"+Cell(one)+"?.value==='81'&&"+Cell(two)+"?.value==='2'");
            await p.ProjectPointer(Label(1,peer),into);
            await p.Wait(Members(two,one,peer)+"&&"+count+"?.value==='9'&&"+count+".disabled");
            await p.ProjectPointer(Label(0,two),into);
            await p.Wait(into+".textContent.includes('이미')&&"+Members(two,one,peer));
            await p.Click(E("[data-sheet-undo]"));await p.Wait(Members(two,one)+"&&"+Cell(one)+".value==='81'");
            await p.ProjectPointer(Label(1,peer),into);await p.Wait(Members(two,one,peer)+"&&"+count+".disabled");
            await p.Fill(Cell(one),"83");await p.Fill(Cell(two),"82");
            await p.Click(Label(0,one));await p.Wait(In(Field(one)+".dirty&&"+Field(one)+".input.value==='83'"));
            await p.Click(Close("windows.get("+J(one)+")"));
            That(Frames(store).Count==2&&Frames(second).Count==0,"A drop wrote to a project");
            await p.Click(E("[data-sheet-all]"));await p.Click(E("[data-sheet-save]"));
            await p.Wait(into+".textContent.includes('선택한 모든 객체')");
            That(Frames(store).Count==2,"Incompatible group partially saved");
            await p.Click(E("[data-sheet-all]"));
            await p.Fill(E("[data-sheet] input[type=search]"),"Integrated.App");
            await p.Click(E("[data-sheet-all]"));await p.Click(E("[data-sheet-save]"));
            await p.Wait(In("!tableGroup&&documents.get("+J(one)+").fields.get('Score').saved.value===83&&documents.get("+J(two)+").fields.get('Score').saved.value===82"));
            That(Frames(store).Count==3,"Dropped rows did not save together");
            await p.Click(E("[data-sheet-group-undo]"));
            await p.Wait(In("!tableGroup")+"&&"+Cell(one)+".value==='1'&&"+Cell(two)+".value==='2'&&"+count+".value==='9'");
            That(Frames(store).Count==4&&Frames(second).Count==0,"Drop group undo crossed projects");
            Console.WriteLine("PASS Finder drop: source-only selection, two same-name objects, duplicate, local row undo, read-only group refusal, private draft, one save/undo and project switch mid-drag");
        }
        await using(var host=await StartHome(config))
        {
            await host.ParticipantReply("owner shared "+secret,true);
            await using var p=await browser.NewPage(host.Url);await OpenPair(host,p);
            await p.ProjectPointer(Label(1,peer),into);await p.Wait(count+"?.value==='9'");
            await p.ProjectPointer(Label(0,one),into);
            await p.Wait(Members(peer,one,two)+"&&"+Cell(one)+"?.value==='1'&&"+Cell(two)+"?.value==='2'&&"+count+".disabled");
            That(Frames(store).Count==4&&Frames(second).Count==0,"Reloading a comparison wrote a project");
            Console.WriteLine("PASS Finder drop: reverse order and confirmed values after host restart");
        }
        await using(var host=await StartHome(config))
        {
            await host.ParticipantReply("owner shared "+secret,true);await host.ParticipantReply("owner other "+secret,true);
            await using var p=await browser.NewPage(host.Url);await OpenPair(host,p);
            string Toggle()=>E("[data-sheet-lookup]");
            string Query()=>E("[data-sheet-query]");
            string Result(string id)=>E("[data-sheet-candidate='"+id+"']");
            string Filter()=>E("[data-sheet] input[type=search]");
            string Total()=>In("document.querySelectorAll('[data-sheet-candidate]').length");
            var initial=(await p.Eval(In("catalogEntries.size"))).D();
            await p.Fill(Filter(),"no match");await ClickInProject(p,Toggle());
            await p.Wait(In("document.activeElement.matches('[data-sheet-query]')")+"&&"+Total()+"===0");
            await p.Fill(Query(),"Numbers");await p.Wait(Total()+"===0");
            await p.Fill(Query()," ExTERnal ");await p.Wait(Total()+"===2&&"+Result(one)+".textContent.includes('Integrated.App')&&"+Result(peer)+".textContent.includes('읽기 전용')");
            await p.KeyPress("Tab","Tab",9);await p.Wait(In("document.activeElement.matches('[data-sheet-candidate]')")+"&&"+Members());
            await p.Escape();await p.Wait(In("document.activeElement.matches('[data-sheet-lookup]')")+"&&"+Members()+"&&"+Filter()+".value==='no match'");
            await p.Click(Label(0,one));await p.Fill(In(Field(one)+".input"),"84");await p.Wait(In(Field(one)+".dirty"));
            await p.Click(Close("windows.get("+J(one)+")"));
            await p.Click(Toggle());await p.Fill(Query(),"External");
            await ClickInProject(p,Result(one));
            await p.Wait(Members(one)+"&&"+Cell(one)+"?.value==='84'&&"+Filter()+".value===''");
            await p.Click(Toggle());await p.Fill(Query(),"External");await p.Wait(Total()+"===1&&!"+Result(one));
            await ClickInProject(p,Result(peer));
            await p.Wait(Members(one,peer)+"&&"+count+"?.value==='9'&&"+count+".disabled");
            await p.Click(Toggle());await p.Fill(Query(),"External");await p.KeyPress("Enter","Enter",13);
            await p.Wait(Members(one,peer)+"&&"+Total()+"===0");
            await p.Fill(Query(),"Extra");await p.KeyPress("Enter","Enter",13);
            await p.Wait(Members(one,peer,two)+"&&"+Cell(two)+"?.value==='2'");
            await p.Click(E("[data-sheet-undo]"));await p.Wait(Members(one,peer)+"&&"+Cell(one)+".value==='84'");
            await p.Click(Toggle());await p.Fill(Query(),"Extra");await p.KeyPress("Enter","Enter",13);
            await p.Wait(Members(one,peer,two));
            await p.Fill(Cell(one),"85");await p.Fill(Cell(two),"86");
            await p.Click(Label(0,one));await p.Wait(In(Field(one)+".dirty&&"+Field(one)+".input.value==='85'"));
            await p.Click(Close("windows.get("+J(one)+")"));
            await p.Click(Toggle());await p.Fill(Query(),"Item");
            await p.Click(Q("#home-button"));project="other";await Open(p);
            await p.Click(E("#sheet-new"));await p.Click(Toggle());await p.Fill(Query(),"External");
            await ClickInProject(p,Result(one));
            await p.Wait(Cell(one)+"?.value==='91'");
            await p.Click(Q("#project-tabs [data-editor=shared]"));project="shared";
            await p.Wait(In("homeActive")+"&&"+Members(one,peer,two)+"&&"+Cell(one)+".value==='85'&&"+Total()+"===0");
            That((await p.Eval(In("catalogEntries.size"))).D()==initial&&Frames(store).Count==4&&Frames(second).Count==0,"Search created or saved an object");
            Console.WriteLine("PASS Sheet lookup: keyboard, Escape, exact same-name IDs, duplicate exclusion, row undo, read-only comparison, protected draft and project isolation");
            await p.Fill(Filter(),"Integrated.App");await p.Click(E("[data-sheet-all]"));await p.Click(E("[data-sheet-save]"));
            await p.Wait(In("!tableGroup&&documents.get("+J(one)+").fields.get('Score').saved.value===85&&documents.get("+J(two)+").fields.get('Score').saved.value===86"));
            That(Frames(store).Count==5,"Sheet lookup rows did not save together");
            await p.Click(E("[data-sheet-group-undo]"));
            await p.Wait(In("!tableGroup")+"&&"+Cell(one)+".value==='1'&&"+Cell(two)+".value==='2'&&"+count+".value==='9'");
            await p.Navigate(host.Url);await Start(host,p);
            await p.Wait(Members(one,peer,two)+"&&"+Cell(one)+"?.value==='1'&&"+Cell(two)+"?.value==='2'&&"+count+"?.disabled&&"+Filter()+".value==='Integrated.App'");
            await p.Click(Toggle());await p.Fill(Query(),"Item");await p.Wait(Total()+"===2");
            await p.Eval(In("call('/api/disconnect',{})"));
            await p.Wait(In("!connected")+"&&"+Total()+"===0&&"+Toggle()+".disabled");
            That(Frames(store).Count==6&&Frames(second).Count==0,"Sheet lookup undo/reload crossed projects");
            Console.WriteLine("PASS Sheet lookup: one explicit group save and undo, reload, search closed on session loss");
        }
        Same(source,original);Same(other,originalB);
        pass("Home Finder windows: optional folder tree, exact owner paths, branch/root folding, actual pointer resize/Esc and keyboard restore, independent history on reopen and protected closed draft, per-area folder/query/kind, schema in info and module, kind excludes then restores a schema, category visibility, numeric names both ways and selected IDs across sort, same-name folders and objects, per-window search/selection/focus, 85px scroll on browser-only reload, close and reopen, same draft in both finders and sheet, project and viewer isolation, one Save/Undo, reload and server session loss");
    }
}
