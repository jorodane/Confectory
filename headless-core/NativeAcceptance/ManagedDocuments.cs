using System.IO.Compression;
using System.Text;
using System.Security.Cryptography;
using System.Xml.Linq;
using static Check;

sealed partial class Scenarios
{
    static byte[] OfficeArchive(IReadOnlyDictionary<string,string> files,byte[]? picture=null)
    {
        using var output=new MemoryStream();
        using(var zip=new ZipArchive(output,ZipArchiveMode.Create,true))
        {
            foreach(var (name,text) in files)
            {
                using var writer=new StreamWriter(zip.CreateEntry(name,CompressionLevel.Optimal).Open(),new UTF8Encoding(false));writer.Write(text);
            }
            if(picture!=null){using var binary=zip.CreateEntry("word/media/icon.png").Open();binary.Write(picture);}
        }
        return output.ToArray();
    }
    static Dictionary<string,byte[]> OfficeParts(byte[] bytes)
    {
        using var zip=new ZipArchive(new MemoryStream(bytes,false),ZipArchiveMode.Read);
        return zip.Entries.ToDictionary(e=>e.FullName,e=>{using var stream=e.Open();using var result=new MemoryStream();stream.CopyTo(result);return result.ToArray();},StringComparer.Ordinal);
    }
    static byte[] DocumentPdf(bool wide=false)
    {
        static string Stream(string value)=>"<< /Length "+Encoding.ASCII.GetByteCount(value)+" >>\nstream\n"+value+"\nendstream";
        var objects=new[]{
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 5 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 320 240] /Resources << /Font << /F1 7 0 R >> >> /Contents 4 0 R >>",
            Stream("1 0 0 rg 40 40 80 60 re f 0 0 0 rg BT /F1 18 Tf 40 160 Td (Native Page One) Tj ET"),
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 320 240] /Resources << /Font << /F1 7 0 R >> >> /Contents 6 0 R >>",
            Stream("0 1 0 rg 40 40 80 60 re f 0 0 0 rg BT /F1 18 Tf 40 160 Td (Native Page Two) Tj ET"),
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"};
        if(wide){
            objects[4]=objects[4].Replace("320 240","1180 830");
            objects[5]=Stream("0 0 1 rg 40 40 80 60 re f");
        }
        var text=new StringBuilder("%PDF-1.7\n");var offsets=new List<int>{0};
        foreach(var obj in objects){offsets.Add(text.Length);text.Append(offsets.Count-1).Append(" 0 obj\n").Append(obj).Append("\nendobj\n");}
        int xref=text.Length;text.Append($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
        foreach(int offset in offsets.Skip(1))text.Append(offset.ToString("D10",System.Globalization.CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");return Encoding.ASCII.GetBytes(text.ToString());
    }
    public async Task ManagedDocuments()
    {
        const string w="http://schemas.openxmlformats.org/wordprocessingml/2006/main",s="http://schemas.openxmlformats.org/spreadsheetml/2006/main",r="http://schemas.openxmlformats.org/package/2006/relationships",officeRel="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        string source=Path.Combine(tools.Root,"documents-source"),store=Path.Combine(tools.Root,"documents-store"),config=Path.Combine(tools.Root,"documents-catalog.json");
        await tools.Emit(source);var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        Write(tools.Root,Path.GetFileName(config),J(new{projects=new[]{new{id="docs",label="Documents",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval=digest}}}));
        string docx=Path.Combine(tools.Root,"sample.docx"),xlsx=Path.Combine(tools.Root,"sample.xlsx"),pdf=Path.Combine(tools.Root,"sample.pdf");
        var word=new Dictionary<string,string>{
            ["[Content_Types].xml"]="<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/></Types>",
            ["_rels/.rels"]=$"<Relationships xmlns=\"{r}\"><Relationship Id=\"rId1\" Type=\"{officeRel}/officeDocument\" Target=\"word/document.xml\"/></Relationships>",
            ["word/document.xml"]=$"<w:document xmlns:w=\"{w}\"><w:body><w:p><w:r><w:rPr><w:b/></w:rPr><w:t>Original paragraph</w:t></w:r></w:p><w:p><w:r><w:fldChar w:fldCharType=\"begin\"/><w:instrText>PAGE</w:instrText><w:fldChar w:fldCharType=\"end\"/></w:r></w:p><w:sectPr/></w:body></w:document>"};
        var sheet=new Dictionary<string,string>{
            ["[Content_Types].xml"]="<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/></Types>",
            ["_rels/.rels"]=$"<Relationships xmlns=\"{r}\"><Relationship Id=\"rId1\" Type=\"{officeRel}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>",
            ["xl/workbook.xml"]=$"<workbook xmlns=\"{s}\" xmlns:r=\"{officeRel}\"><sheets><sheet name=\"Data\" sheetId=\"1\" r:id=\"rId1\"/></sheets><calcPr calcId=\"1\"/></workbook>",
            ["xl/_rels/workbook.xml.rels"]=$"<Relationships xmlns=\"{r}\"><Relationship Id=\"rId1\" Type=\"{officeRel}/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>",
            ["xl/worksheets/sheet1.xml"]=$"<worksheet xmlns=\"{s}\"><dimension ref=\"A1:B1\"/><sheetData><row r=\"1\" spans=\"1:2\"><c r=\"A1\" t=\"n\"><v>10</v></c><c r=\"B1\"><f>A1+1</f><v>11</v></c></row></sheetData></worksheet>"};
        HostTools.WriteFixture(docx,OfficeArchive(word));HostTools.WriteFixture(xlsx,OfficeArchive(sheet));HostTools.WriteFixture(pdf,DocumentPdf());
        static string Hash(string file)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))).ToLowerInvariant();
        string newSheet="",newWord="",newPdf="",docHash=Hash(docx),xlsHash=Hash(xlsx),docId="",xlsId="",pdfId="";
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        const string model="editors.get('docs')",resources=model+".resources";
        string Item(string id)=>"document.querySelector("+J("[data-resource-id='"+id+"']")+")";
        async Task<Page> Open(HomeHost host)
        {
            var p=await browser.NewPage(host.Url);await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));await p.Wait("!"+E("catalog")+".hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=docs]')");await p.Wait(model+"?.ready===true");await p.Click(E("resource-toggle"));await p.Wait(resources+"!=null");return p;
        }
        async Task<string> Import(Page p,string path,int revision)
        {
            await p.ChooseFile("#resource-file",path);await p.Wait(model+".resourceDraft!=null");
            string id=(await p.Eval(model+".resourceDraft.id")).S();await p.Click(E("resource-import"));await p.Wait(resources+".revision==="+revision+"&&"+model+".resourceDraft===null");return id;
        }
        async Task Select(Page p,string id){await p.Click(Item(id));await p.Wait(model+".resourceRead?.item.id==="+J(id));}
        async Task Edit(Page p,string format)
        {await p.Click(E("resource-content-edit"));try{await p.Wait(model+".resourceContentDraft?.officeFormat==="+J(format)+"&&!"+model+".resourceContentDraft.loading&&document.querySelector('#resource-office-pane textarea')!==null");}catch(TimeoutException error){throw new InvalidOperationException("Office editor: "+(await p.Eval(model+".resourceContentDraft?.reason"))+" "+(await p.Eval(E("resource-status")+".textContent")),error);}}
        async Task Save(Page p,int revision)
        {
            await p.Click(E("resource-content-save"));
            try{await p.Wait(resources+".revision==="+revision+"&&"+model+".resourceContentDraft===null&&!"+model+".resourceSending",60);}
            catch(TimeoutException error){throw new InvalidOperationException("Document Save: "+(await p.Eval(E("resource-status")+".textContent")),error);}
        }
        async Task<byte[]> CurrentBytes(Page p)
        {
            string data=(await p.Eval(model+".resourceRead.data")).S();return Convert.FromBase64String(data.Replace('-','+').Replace('_','/'));
        }
        string ledger=Path.Combine(store,"resources.journal");
        await using(var host=await StartHome(config))
        {
            await using var p=await Open(host);
            docId=await Import(p,docx,1);xlsId=await Import(p,xlsx,2);pdfId=await Import(p,pdf,3);
            await Select(p,pdfId);
            string canvas="document.querySelector('[data-resource-pdf-canvas]')";
            await p.Wait(canvas+"!==null&&document.querySelector('[data-resource-pdf-pages]').textContent.includes('2')",60);
            That((await p.Eval(canvas+".getContext('2d').getImageData(0,0,"+canvas+".width,"+canvas+".height).data.some((v,i,a)=>i%4===0&&v>200&&a[i+1]<50&&a[i+2]<50)"))!.GetValue<bool>(),"Actual first PDF page pixels missing");
            await p.Click("document.querySelector('#resource-pdf-controls button[aria-label=\"다음 페이지\"]')");
            await p.Wait(canvas+"?.getAttribute('aria-label').includes('2페이지')",60);
            That((await p.Eval(canvas+".getContext('2d').getImageData(0,0,"+canvas+".width,"+canvas+".height).data.some((v,i,a)=>i%4===1&&v>200&&a[i-1]<50&&a[i+1]<50)"))!.GetValue<bool>(),"Actual second PDF page pixels missing");
            await Select(p,docId);await p.Wait(canvas+"===null&&"+E("resource-pdf-panel")+".hidden");
            That((await p.Eval(model+".resourceRead.officeFormat==='docx'"))!.GetValue<bool>(),"DOCX not admitted");
            await using var peer=await Open(host);await Select(peer,docId);await Edit(peer,"docx");
            await peer.Fill("document.querySelector('[data-resource-docx-paragraph=\"p:0\"]')","Stale paragraph");
            await Edit(p,"docx");That((await p.Eval("document.querySelector('[data-resource-docx-paragraph=\"p:1\"]').readOnly"))!.GetValue<bool>(),"Protected Word field editable");
            var before=ReadObservedBytes(ledger);
            await p.Fill("document.querySelector('[data-resource-docx-paragraph=\"p:0\"]')","수정 문단");
            That(before.AsSpan().SequenceEqual(ReadObservedBytes(ledger)),"Word typing committed bytes");
            await Save(p,4);var updated=OfficeParts(await CurrentBytes(p));
            string xml=Encoding.UTF8.GetString(updated["word/document.xml"]);
            That(xml.Contains("수정 문단")&&xml.Contains("w:b")&&xml.Contains("PAGE")&&updated["_rels/.rels"].AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(word["_rels/.rels"])),"Word value edit lost style/field/other part");
            before=ReadObservedBytes(ledger);await peer.Click(E("resource-content-save"));await peer.Wait(model+".resourceContentDraft?.changes['p:0']==='Stale paragraph'&&!"+model+".resourceSending");
            That(before.AsSpan().SequenceEqual(ReadObservedBytes(ledger)),"Stale Word draft overwrote confirmed content");
            await peer.Click(E("resource-content-cancel"));
            await p.Click(E("resource-content-undo"));await Save(p,5);
            That((await CurrentBytes(p)).AsSpan().SequenceEqual(File.ReadAllBytes(docx)),"Word Undo did not restore exact bytes");
            await Select(p,xlsId);await Edit(p,"xlsx");
            string a1="document.querySelector('[data-resource-xlsx-cell=\"c:0:A1\"]')",b1="document.querySelector('[data-resource-xlsx-cell=\"c:0:B1\"]')";
            That((await p.Eval(b1+".readOnly&&"+a1+".value==='10'"))!.GetValue<bool>(),"Spreadsheet formula guard or original value differs");
            await p.Fill(a1,"42");await Save(p,6);updated=OfficeParts(await CurrentBytes(p));
            var worksheet=XDocument.Parse(Encoding.UTF8.GetString(updated["xl/worksheets/sheet1.xml"]));XNamespace ns=s;
            That(worksheet.Descendants(ns+"c").Single(c=>(string?)c.Attribute("r")=="A1").Element(ns+"v")?.Value=="42"&&
                worksheet.Descendants(ns+"f").Single().Value=="A1+1"&&worksheet.Descendants(ns+"c").Single(c=>(string?)c.Attribute("r")=="B1").Element(ns+"v") is null&&
                Encoding.UTF8.GetString(updated["xl/workbook.xml"]).Contains("fullCalcOnLoad=\"1\""),"Spreadsheet value/formula/recalc contract differs");
            await p.Click(E("resource-content-undo"));await Save(p,7);That((await CurrentBytes(p)).AsSpan().SequenceEqual(File.ReadAllBytes(xlsx)),"Excel Undo did not restore exact bytes");
            await p.Click("document.querySelector('[data-resource-mark=\""+docId+"\"]')");
            await p.Click("document.querySelector('[data-resource-mark=\""+pdfId+"\"]')");
            await p.Click(E("resource-duplicate"));await p.Wait(model+".resourceLayoutDraft?.sources.length===3");
            await p.Click(E("resource-layout-confirm"));await p.Wait(resources+".revision===8&&!"+model+".resourceSending");
            newSheet=(await p.Eval(model+".resourceMarks[0]")).S();
            newWord=(await p.Eval(model+".resourceMarks[1]")).S();
            newPdf=(await p.Eval(model+".resourceMarks[2]")).S();
            await Select(p,newPdf);await p.Wait(canvas+"!==null&&"+E("resource-content-edit")+".disabled");
            await Select(p,newWord);await Edit(p,"docx");
            That((await p.Eval("document.querySelector('[data-resource-docx-paragraph=\"p:1\"]').readOnly"))!.GetValue<bool>(),"Copied Word field unlocked");
            await p.Fill("document.querySelector('[data-resource-docx-paragraph=\"p:0\"]')","별도 사본");await Save(p,9);
            await Select(p,newSheet);await Edit(p,"xlsx");That((await p.Eval(b1+".readOnly"))!.GetValue<bool>(),"Copied formula unlocked");
            await p.Fill(a1,"71");await Save(p,10);
            That(Frames(store).Count==0&&Hash(docx)==docHash&&Hash(xlsx)==xlsHash,"Document edit changed original or declaration journal");Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        await using(var restarted=await StartHome(config))
        {
            await using var p=await Open(restarted);await p.Wait(resources+".revision===10");
            await Select(p,newWord);That(Encoding.UTF8.GetString(OfficeParts(await CurrentBytes(p))["word/document.xml"]).Contains("별도 사본"),"Word copy missing");
            await Select(p,newSheet);That(Encoding.UTF8.GetString(OfficeParts(await CurrentBytes(p))["xl/worksheets/sheet1.xml"]).Contains(">71<"),"Sheet copy missing");
            await Select(p,docId);That((await CurrentBytes(p)).AsSpan().SequenceEqual(File.ReadAllBytes(docx)),"Word replay differs");await Select(p,xlsId);That((await CurrentBytes(p)).AsSpan().SequenceEqual(File.ReadAllBytes(xlsx)),"Excel replay differs");
            // Same display name in a different folder. The wide second page
            // uses a blue rectangle, so navigation can be checked by pixels.
            await p.Fill(E("resource-layout-name"),"Books");await p.Click(E("resource-new-folder"));await p.Click(E("resource-layout-confirm"));
            await p.Wait(resources+".revision===11&&!"+model+".resourceSending");
            string folder=(await p.Eval(resources+".folders[0].id")).S();
            await p.Fill(E("resource-folder"),folder);
            string wideFile=Path.Combine(tools.Root,"Books","sample.pdf"),broken=Path.Combine(tools.Root,"broken.pdf"),memo=Path.Combine(tools.Root,"memo.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(wideFile)!);
            HostTools.WriteFixture(wideFile,DocumentPdf(true));HostTools.WriteFixtureText(broken,"%PDF-1.7\ntruncated");HostTools.WriteFixtureText(memo,"before");
            string wide=await Import(p,wideFile,12),bad=await Import(p,broken,13),note=await Import(p,memo,14);
            var baseline=ReadObservedBytes(ledger);
            string Tab(string id)=>"document.querySelector("+J("[data-resource-tab='"+id+"']")+")";
            string Doc(string selector)=>"document.querySelector("+J("#resource-document "+selector)+")";
            string pageView=Doc(".is-pdf-preview"),paint=Doc("canvas"),zoom=Doc("select"),pages=Doc("[data-resource-pdf-pages]");
            string next=Doc("[aria-label='다음 페이지']"),prev=Doc("[aria-label='이전 페이지']");
            async Task Verify(string id,int number,string scale,int width,int color)
            {
                try{await p.Wait(Tab(id)+"?.getAttribute('aria-pressed')==='true'&&"+paint+"?.getAttribute('aria-label').includes('"+number+"페이지')&&"+pages+"?.textContent==='"+number+" / 2'&&"+zoom+"?.value==="+J(scale)+"&&"+pageView+"?.getAttribute('aria-busy')==='false'&&"+(width==0?paint+".width>0":paint+".width==="+width));}
                catch(TimeoutException error){throw new InvalidOperationException("PDF tab "+number+" / "+scale+": "+await p.Eval(E("resource-document")+".innerText.slice(0,250)"),error);}
                That((await p.Eval("(c=>{const k=c.width/"+(id==wide&&number==2?1180:320)+",rgb=c.getContext('2d').getImageData(Math.floor(60*k),c.height-Math.floor(60*k),1,1).data;return rgb["+color+"]>210&&rgb[("+color+"+1)%3]<45&&rgb[("+color+"+2)%3]<45})("+paint+")&&"+E("resource-doc-tools")+".hidden&&"+prev+".disabled==="+(number==1?"true":"false")+"&&"+next+".disabled==="+(number==2?"true":"false")))!.GetValue<bool>(),"Wrong PDF page, pixels, edit affordance or limits");
            }
            await p.Fill(E("resource-search"),"sample");
            await p.PointerDoubleClick(Item(wide));await Verify(wide,1,"fit",0,0);
            await p.PointerClick(next);await Verify(wide,2,"fit",0,2);
            await p.Fill(zoom,"2");await Verify(wide,2,"2",2360,2);
            await p.Eval("window.oldCanvas="+paint+";"+pageView+".scrollTo(185,217)");
            await p.Wait(pageView+".scrollLeft===185&&"+pageView+".scrollTop===217");
            That((await p.Eval(E("resource-document")+".contains(document.activeElement)"))!.GetValue<bool>(),"After last page focus escaped to "+(await p.Eval("document.activeElement.tagName")).S());
            await p.Escape();await p.Wait("document.activeElement==="+Item(wide)+"&&"+E("resource-search")+".value==='sample'&&"+model+".resourceFolder==="+J(folder)+"&&!oldCanvas.isConnected&&oldCanvas.width===0");
            await p.Click(E("resource-up"));await p.PointerDoubleClick(Item(pdfId));await Verify(pdfId,1,"fit",0,0);
            await p.Fill(zoom,"1");await Verify(pdfId,1,"1",320,0);
            await p.Fill(zoom,"1.5");await Verify(pdfId,1,"1.5",480,0);
            await p.PointerClick(next);await Verify(pdfId,2,"1.5",480,1);
            await p.PointerClick(prev);await Verify(pdfId,1,"1.5",480,0);
            That((await p.Eval(E("resource-document")+".contains(document.activeElement)"))!.GetValue<bool>(),"First page lost keyboard focus");
            await p.PointerClick(Tab(wide));await Verify(wide,2,"2",2360,2);
            await p.Wait(pageView+".scrollLeft===185&&"+pageView+".scrollTop===217");
            await p.PointerClick(Tab(pdfId));await Verify(pdfId,1,"1.5",480,0);
            await p.Wait(pageView+".scrollLeft===0&&"+pageView+".scrollTop===0");
            await p.PointerClick(Tab(wide));await Verify(wide,2,"2",2360,2);
            await p.PointerClick(E("resource-doc-back"));await p.Wait("document.activeElement==="+Item(pdfId)+"&&"+E("resource-search")+".value==='sample'&&!"+model+".resourceFolder");
            await p.PointerClick(Tab(wide));await Verify(wide,2,"2",2360,2);
            await p.PointerClick(E("resource-doc-parent"));await p.Wait("document.activeElement==="+Item(wide)+"&&!"+E("resource-search")+".value");
            await p.PointerDoubleClick(Item(bad));await p.Wait(Doc(".pdf-document [role=status]")+"?.textContent.includes('표시 범위 밖')&&!"+paint);
            await p.PointerClick(E("resource-doc-close"));await p.Wait("!"+Tab(bad)+"&&document.activeElement==="+Item(bad));
            await p.PointerDoubleClick(Item(note));await p.Wait(Doc("pre")+"?.textContent==='before'");await p.PointerClick(E("resource-doc-edit"));
            // Wait for the authenticated reread to mount the actual tab editor.
            await p.Wait("document.activeElement==="+E("resource-content-text")+"&&"+E("resource-document")+".contains(document.activeElement)&&document.activeElement.value==='before'");
            await p.Fill(E("resource-content-text"),"private draft");await p.Eval(E("resource-content-text")+".setSelectionRange(2,6)");
            await p.PointerClick(Tab(wide));await Verify(wide,2,"2",2360,2);
            await p.PointerClick(Tab(note));await p.Wait("document.activeElement==="+E("resource-content-text")+"&&document.activeElement.value==='private draft'&&document.activeElement.selectionStart===2&&document.activeElement.selectionEnd===6");
            await p.Escape();await p.Wait(Doc("pre")+"?.textContent==='before'");
            await p.PointerClick(Tab(wide));await Verify(wide,2,"2",2360,2);
            await p.PointerClick(E("resource-doc-parent"));await p.Wait(model+".resourceRead?.item.id==="+J(wide));
            That(baseline.AsSpan().SequenceEqual(ReadObservedBytes(ledger))&&File.ReadAllBytes(pdf).AsSpan().SequenceEqual(DocumentPdf())&&File.ReadAllBytes(wideFile).AsSpan().SequenceEqual(DocumentPdf(true)),"PDF navigation wrote content or journal");
            await p.Click(E("resource-remove"));await p.Click(E("resource-layout-confirm"));await p.Wait(resources+".revision===15&&!"+model+".resourceSending&&!"+Tab(wide)+"&&!!"+Tab(pdfId));
            baseline=ReadObservedBytes(ledger);
            await p.PointerClick(Tab(pdfId));await Verify(pdfId,1,"1.5",480,0);
            await p.Eval("(()=>{"+next+".click();"+Tab(note)+".click()})()");
            await p.Wait("!"+paint+"&&"+Doc("pre")+"?.textContent==='before'");
            await p.Eval("window.fetch=(()=>{const send=fetch;return async(path,o)=>{if(path!=='/home/resources/read')return send(path,o);window.fetch=send;delete o.headers.Authorization;const r=await send(path,o);window.deniedPDF=r.status;return r}})()");
            await p.PointerClick(Tab(pdfId));await p.Wait("[401,403].includes(window.deniedPDF)&&!"+Tab(pdfId)+"&&!"+paint+"&&!!"+Tab(note));
            That(baseline.AsSpan().SequenceEqual(ReadObservedBytes(ledger))&&Frames(store).Count==0,"Denied PDF access edited project");
            pass("PDF document tabs: same-name ID and parent, fit, 150% red/green 480px and 200% blue 2360px, independent page and scroll 185/217, Escape, disposed canvas, invalid PDF, text draft 2..6, deleted and denied reads, exact ledger");
        }
        // A second sample.docx lives in Books. The root document and all
        // archive entries outside word/document.xml must survive untouched.
        string twinPath=Path.Combine(tools.Root,"Books","sample.docx"),lockedPath=Path.Combine(tools.Root,"locked.docx"),
            badPath=Path.Combine(tools.Root,"bad.docx"),twin="",books="";
        const string pageField="<w:p><w:r><w:fldChar w:fldCharType=\"begin\"/><w:instrText>PAGE</w:instrText><w:fldChar w:fldCharType=\"end\"/></w:r></w:p>";
        var locked=new Dictionary<string,string>(word){["word/document.xml"]=$"<w:document xmlns:w=\"{w}\"><w:body>{pageField}<w:sectPr/></w:body></w:document>"};
        var rich=new Dictionary<string,string>(word);
        rich["[Content_Types].xml"]=word["[Content_Types].xml"].Replace("</Types>","<Default Extension=\"png\" ContentType=\"image/png\"/></Types>");
        rich["word/document.xml"]=word["word/document.xml"].Replace("Original paragraph","Books title").Replace("<w:sectPr/>",
            "<w:tbl><w:tr><w:tc><w:p><w:r><w:rPr><w:i/></w:rPr><w:t>Table cell</w:t></w:r></w:p></w:tc></w:tr></w:tbl>"+
            "<w:p><w:r><w:drawing/><w:t>Drawing</w:t></w:r></w:p><w:p><w:r><w:object/><w:t>Other</w:t></w:r></w:p><w:sectPr/>");
        byte[] photo=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGMQnHkXAAJGAYgWjYpbAAAAAElFTkSuQmCC");
        byte[] raw=OfficeArchive(rich,photo);
        HostTools.WriteFixture(twinPath,raw);HostTools.WriteFixture(lockedPath,OfficeArchive(locked));HostTools.WriteFixtureText(badPath,"broken");
        string Preview(int n)=>"document.querySelector('#resource-document [data-word-preview=\"p:"+n+"\"]')";
        string Paragraph(int n)=>"document.querySelector('#resource-document [data-resource-docx-paragraph=\"p:"+n+"\"]')";
        string Pinned(string id)=>"document.querySelector("+J("[data-resource-tab='"+id+"']")+")";
        async Task ReadTab(Page page,string id,string title)
        {
            await page.Wait(Pinned(id)+"?.getAttribute('aria-pressed')==='true'&&"+Preview(0)+"?.readOnly&&"+Preview(0)+".value==="+J(title)+"&&!"+Paragraph(0));
        }
        async Task BeginTab(Page page)
        {
            await page.PointerClick(E("resource-doc-edit"));
            await page.Wait(Paragraph(0)+"?.readOnly===false&&document.activeElement==="+Paragraph(0)+"&&"+Paragraph(1)+".readOnly");
        }
        await using(var host=await StartHome(config))
        {
            await using var p=await Open(host);
            books=(await p.Eval(resources+".folders[0].id")).S();await p.Fill(E("resource-folder"),books);
            twin=await Import(p,twinPath,16);string only=await Import(p,lockedPath,17),invalid=await Import(p,badPath,18);
            var before=ReadObservedBytes(ledger);
            await Select(p,invalid);await p.Wait(E("resource-doc-open")+".disabled&&"+E("resource-content-edit")+".disabled");
            await p.PointerDoubleClick(Item(only));await ReadTab(p,only,"");
            await p.Wait(E("resource-doc-edit")+".hidden&&!"+model+".resourceContentDraft");
            await p.Escape();await p.Wait("document.activeElement==="+Item(only));
            await p.Fill(E("resource-search"),"sample");
            await p.PointerDoubleClick(Item(twin));await ReadTab(p,twin,"Books title");await p.Escape();
            await p.Wait("document.activeElement==="+Item(twin)+"&&"+E("resource-search")+".value==='sample'");
            await p.Click(E("resource-up"));await p.PointerDoubleClick(Item(docId));await ReadTab(p,docId,"Original paragraph");
            await p.PointerClick(Pinned(twin));await ReadTab(p,twin,"Books title");
            await BeginTab(p);
            await p.Wait(Paragraph(2)+".value==='Table cell'&&!"+Paragraph(2)+".readOnly&&"+Paragraph(3)+".readOnly&&"+Paragraph(4)+".readOnly");
            That((await p.Eval(E("resource-doc-status")+".getBoundingClientRect().top>="+E("resource-content-cancel")+".getBoundingClientRect().bottom"))?.GetValue<bool>()==true,"Status overlaps DOCX editor");
            await p.PointerClick(Paragraph(2));await p.Fill(Paragraph(2),"private cell");await p.Eval(Paragraph(2)+".setSelectionRange(2,7)");
            await p.PointerClick(Pinned(docId));await ReadTab(p,docId,"Original paragraph");
            await p.Wait(E("resource-doc-edit")+".disabled");
            await p.PointerClick(Pinned(twin));await p.Wait(Paragraph(2)+"?.value==='private cell'&&document.activeElement==="+Paragraph(2)+"&&document.activeElement.selectionStart===2&&document.activeElement.selectionEnd===7");
            await p.Escape();await ReadTab(p,twin,"Books title");
            await p.Wait(Preview(2)+".value==='Table cell'&&!"+model+".resourceContentDraft");
            That(before.AsSpan().SequenceEqual(ReadObservedBytes(ledger)),"Reading, switching or cancelling DOCX modified ledger");
            await using var q=await Open(host);await q.Fill(E("resource-folder"),books);
            await q.PointerDoubleClick(Item(twin));await ReadTab(q,twin,"Books title");await BeginTab(q);
            await q.Fill(Paragraph(0),"outdated");
            await BeginTab(p);await p.Fill(Paragraph(0),"새 제목");await p.Fill(Paragraph(2),"새 셀");
            await Save(p,19);await ReadTab(p,twin,"새 제목");await p.Wait(Preview(2)+".value==='새 셀'");
            before=ReadObservedBytes(ledger);
            await q.Click(E("resource-content-save"));await q.Wait("!"+model+".resourceSending&&"+Paragraph(0)+"?.value==='outdated'&&"+model+".resourceContentDraft?.changes['p:0']==='outdated'&&"+E("resource-doc-status")+".textContent.includes('기준 유지')");
            await q.Click(E("resource-content-cancel"));await q.Wait(resources+".revision===19&&!"+Pinned(twin));
            That(before.AsSpan().SequenceEqual(ReadObservedBytes(ledger)),"Stale DOCX replaced current content");
            await p.PointerClick(E("resource-doc-parent"));await p.Wait(model+".resourceRead?.item.id==="+J(twin));
            var saved=OfficeParts(await CurrentBytes(p));var parts=OfficeParts(raw);
            string xml=Encoding.UTF8.GetString(saved["word/document.xml"]);
            That(saved.Count==parts.Count&&parts.All(pair=>pair.Key=="word/document.xml"||saved[pair.Key].AsSpan().SequenceEqual(pair.Value))&&
                xml.Contains("새 제목")&&xml.Contains("새 셀")&&xml.Contains("w:b")&&xml.Contains("w:i")&&xml.Contains("PAGE")&&xml.Contains("w:drawing")&&xml.Contains("w:object"),"DOCX field, binary or formatting changed");
            await p.PointerClick(Pinned(docId));await ReadTab(p,docId,"Original paragraph");
            await p.Eval("window.fetch=(()=>{const send=fetch;return async(path,o)=>{if(path!=='/home/resources/read')return send(path,o);window.fetch=send;delete o.headers.Authorization;const r=await send(path,o);window.deniedWord=r.status;return r}})()");
            await p.PointerClick(E("resource-doc-edit"));
            await p.Wait("[401,403].includes(window.deniedWord)&&!"+Pinned(docId)+"&&!"+model+".resourceContentDraft&&!"+Preview(0)+"&&!!"+Pinned(twin));
            That(before.AsSpan().SequenceEqual(ReadObservedBytes(ledger)),"Denied edit modified DOCX");
        }
        await using(var host=await StartHome(config))
        {
            await using var p=await Open(host);await p.Fill(E("resource-folder"),books);
            await p.PointerDoubleClick(Item(twin));await ReadTab(p,twin,"새 제목");
            var before=ReadObservedBytes(ledger);
            await p.PointerClick(E("resource-doc-undo"));await p.Wait("!!"+model+".resourceContentDraft?.undoOf");
            await p.PointerClick(E("resource-content-cancel"));await ReadTab(p,twin,"새 제목");
            That(before.AsSpan().SequenceEqual(ReadObservedBytes(ledger)),"Cancelled inverse wrote a journal entry");
            await p.PointerClick(E("resource-doc-undo"));await p.Wait("!!"+model+".resourceContentDraft?.undoOf");
            await Save(p,20);await ReadTab(p,twin,"Books title");await p.Wait(Preview(2)+".value==='Table cell'");
            await p.PointerClick(E("resource-doc-parent"));await p.Wait(model+".resourceRead?.item.id==="+J(twin));
            That((await CurrentBytes(p)).AsSpan().SequenceEqual(raw),"DOCX tab inverse lost archive bytes");
        }
        await using(var host=await StartHome(config))
        {
            await using var p=await Open(host);
            await Select(p,docId);That((await CurrentBytes(p)).AsSpan().SequenceEqual(File.ReadAllBytes(docx)),"Root namesake changed");
            await p.PointerClick(E("resource-doc-open"));await ReadTab(p,docId,"Original paragraph");await p.Escape();
            await p.Wait("document.activeElement==="+Item(docId));await p.Fill(E("resource-folder"),books);
            await Select(p,twin);That((await CurrentBytes(p)).AsSpan().SequenceEqual(raw),"DOCX inverse lost on restart");
            await p.PointerClick(E("resource-doc-open"));await ReadTab(p,twin,"Books title");await p.Escape();
            await p.Wait(model+".resourceRead?.item.id==="+J(twin));
            await p.Click(E("resource-remove"));await p.Click(E("resource-layout-confirm"));
            await p.Wait(resources+".revision===21&&!"+Pinned(twin)+"&&!!"+Pinned(docId));
            await p.PointerClick(Pinned(docId));await ReadTab(p,docId,"Original paragraph");
            That(Hash(docx)==docHash&&File.ReadAllBytes(twinPath).AsSpan().SequenceEqual(raw)&&Frames(store).Count==0,"DOCX tab touched source or declarations");
            pass("Home DOCX tabs: stable same-name IDs, malformed and protected-only, read vs edit, table selection 2..7, Escape, protected drawing/object/field, style and binary, stale peer, denied reread, r19 and exact r20 inverse across restarts, r21 removal");
        }
        async Task WorkbookTabs()
        {
            // Same display name as the root workbook, distinct ID, sheets and formatting.
            var multi=new Dictionary<string,string>(sheet);
            string[] names={"Data","판매","보호","병합","배열"};
            var entries=Enumerable.Range(1,names.Length);
            multi["xl/workbook.xml"]=$"<workbook xmlns=\"{s}\" xmlns:r=\"{officeRel}\"><sheets>"+
                string.Concat(entries.Select(i=>$"<sheet name=\"{names[i-1]}\" sheetId=\"{i}\" r:id=\"rId{i}\"/>"))+"</sheets><calcPr calcId=\"1\"/></workbook>";
            multi["xl/_rels/workbook.xml.rels"]=$"<Relationships xmlns=\"{r}\">"+
                string.Concat(entries.Select(i=>$"<Relationship Id=\"rId{i}\" Type=\"{officeRel}/worksheet\" Target=\"worksheets/sheet{i}.xml\"/>"))+
                $"<Relationship Id=\"styles\" Type=\"{officeRel}/styles\" Target=\"styles.xml\"/></Relationships>";
            multi["[Content_Types].xml"]=sheet["[Content_Types].xml"].Replace("</Types>",string.Concat(entries.Skip(1).Select(i=>
                $"<Override PartName=\"/xl/worksheets/sheet{i}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>"))+
                "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/></Types>");
            multi["xl/styles.xml"]=$"<styleSheet xmlns=\"{s}\"><cellXfs count=\"2\"><xf numFmtId=\"0\"/><xf numFmtId=\"2\" applyNumberFormat=\"1\"/></cellXfs></styleSheet>";
            foreach(int i in entries){
                string body=i<=2?string.Concat(Enumerable.Range(1,42).Select(n=>
                    $"<row r=\"{n}\"><c r=\"A{n}\" s=\"1\" t=\"n\"><v>{i*10000+n}</v></c>"+
                    (n==1?$"<c r=\"B1\"><f>A1+1</f><v>{i*10000+2}</v></c>":"")+
                    $"<c r=\"Q{n}\" t=\"n\"><v>100</v></c></row>")):
                    "<row r=\"1\"><c r=\"A1\"><v>9</v></c>"+(i==5?"<c r=\"B1\"><f t=\"array\" ref=\"B1:B2\">A1+1</f></c>":"")+"</row>";
                string guard=i==3?"<sheetProtection sheet=\"1\"/>":i==4?"<mergeCells count=\"1\"><mergeCell ref=\"A1:B1\"/></mergeCells>":"";
                multi[$"xl/worksheets/sheet{i}.xml"]=$"<worksheet xmlns=\"{s}\"><sheetData>{body}</sheetData>{guard}</worksheet>";
            }
            var startBytes=OfficeArchive(multi);
            string path=Path.Combine(tools.Root,"Books","sample.xlsx"),other="",malformed=Path.Combine(tools.Root,"bad.xlsx");
            HostTools.WriteFixture(path,startBytes);HostTools.WriteFixtureText(malformed,"broken");
            string Query(string css)=>"document.querySelector("+J("#resource-document "+css)+")";
            string Cell(int index,string address="A1")=>Query($"[data-resource-xlsx-cell='c:{index}:{address}']");
            string sheets=Query("[data-resource-xlsx-sheet]"),edit=E("resource-doc-edit"),pane=E("resource-office-pane"),
                reader=Query(".sheet-viewport"),save=E("resource-content-save"),draft=model+".resourceContentDraft";
            async Task Read(Page page,string id,int index,string expected){
                await page.Wait(Pinned(id)+"?.getAttribute('aria-pressed')==='true'&&"+reader+"&&"+sheets+"?.value==="+J(index.ToString())+
                    "&&"+Cell(index)+"?.readOnly&&"+Cell(index)+".value==="+J(expected));
            }
            async Task Change(Page page,int index){
                await page.Fill(sheets,index.ToString());await page.Wait("!!"+Cell(index));
            }
            async Task Start(Page page,int index){
                await page.PointerClick(edit);await page.Wait(Cell(index)+"?.readOnly===false&&"+draft+"?.officeFormat==='xlsx'");
            }
            async Task Mark(Page page,int i,string viewport,int x,int y){
                await page.Eval(Cell(i,"A6")+".focus({preventScroll:true});"+Cell(i,"A6")+".setSelectionRange(1,"+(3+i)+");"+
                    viewport+".scrollTo("+x+","+y+")");
                await CheckMark(page,i,viewport,x,y);
            }
            async Task CheckMark(Page page,int i,string viewport,int x,int y){
                await page.Wait("document.activeElement==="+Cell(i,"A6")+"&&document.activeElement.selectionStart===1&&document.activeElement.selectionEnd==="+(3+i)+
                    "&&"+viewport+".scrollTop==="+y+"&&"+viewport+".scrollLeft==="+x);
            }
            await using(var host=await StartHome(config)){
                await using var p=await Open(host);await p.Fill(E("resource-folder"),books);
                other=await Import(p,path,22);string bad=await Import(p,malformed,23);
                await Select(p,bad);await p.Wait(E("resource-doc-open")+".disabled&&"+E("resource-content-edit")+".disabled");
                var before=ReadObservedBytes(ledger);
                await p.Fill(E("resource-search"),"sample");await p.PointerDoubleClick(Item(other));await Read(p,other,0,"10001");
                await p.Wait(sheets+".options.length===5&&"+Cell(0,"B1")+".dataset.protected==='true'&&!"+draft);
                await Mark(p,0,reader,30,75);await Change(p,1);await Mark(p,1,reader,58,110);
                for(int i=2;i<5;i++){await Change(p,i);await p.Wait(edit+".hidden&&"+Cell(i)+".readOnly&&!"+draft);}
                await Change(p,0);await CheckMark(p,0,reader,30,75);await p.Escape();
                await p.Wait("document.activeElement==="+Item(other)+"&&"+E("resource-search")+".value==='sample'");
                await p.Click(E("resource-up"));await p.PointerDoubleClick(Item(xlsId));await Read(p,xlsId,0,"10");
                await p.PointerClick(Pinned(other));await Read(p,other,0,"10001");await CheckMark(p,0,reader,30,75);
                await Change(p,1);await CheckMark(p,1,reader,58,110);await Start(p,1);await CheckMark(p,1,pane,58,110);
                await p.Wait(Cell(1,"B1")+".readOnly&&"+Cell(1,"C1")+".readOnly&&"+save+".disabled");
                for(int i=2;i<5;i++){await Change(p,i);await p.Wait(Cell(i)+".readOnly&&"+save+".disabled");}
                await Change(p,0);await p.PointerClick(Cell(0));await p.Fill(Cell(0),"777");await Mark(p,0,pane,42,83);
                await Change(p,1);await p.Fill(Cell(1),"888");await Mark(p,1,pane,69,97);
                await p.PointerClick(Pinned(xlsId));await Read(p,xlsId,0,"10");await p.Wait(edit+".disabled");
                await p.PointerClick(Pinned(other));await CheckMark(p,1,pane,69,97);await p.Wait(Cell(1)+".value==='888'");
                await Change(p,0);await CheckMark(p,0,pane,42,83);await p.Wait(Cell(0)+".value==='777'");
                await p.Escape();await Read(p,other,0,"10001");await CheckMark(p,0,reader,42,83);
                await Change(p,1);await Read(p,other,1,"20001");
                That(before.AsSpan().SequenceEqual(ReadObservedBytes(ledger)),"Workbook browsing/cancel wrote to disk");
                await using var q=await Open(host);await q.Fill(E("resource-folder"),books);await q.PointerDoubleClick(Item(other));
                await Read(q,other,0,"10001");await Start(q,0);await q.Fill(Cell(0),"999");
                await Start(p,1);await p.Fill(Cell(1),"365");await Change(p,0);await p.Fill(Cell(0),"42");
                await Change(p,1);await Save(p,24);await Read(p,other,1,"365");await CheckMark(p,1,reader,69,97);
                await p.Wait(Cell(1,"B1")+".readOnly&&"+Cell(1,"B1")+".value==='=A1+1'");
                before=ReadObservedBytes(ledger);
                await q.Click(save);await q.Wait("!"+model+".resourceSending&&"+draft+"?.changes['c:0:A1']==='999'&&"+Cell(0)+"?.value==='999'&&"+E("resource-doc-status")+".textContent.includes('기준 유지')");
                await q.Click(E("resource-content-cancel"));await q.Wait(resources+".revision===24&&!"+Pinned(other));
                That(before.AsSpan().SequenceEqual(ReadObservedBytes(ledger)),"Workbook stale write accepted");
                await p.PointerClick(E("resource-doc-parent"));await p.Wait(model+".resourceRead?.item.id==="+J(other));
                var saved=OfficeParts(await CurrentBytes(p));var initial=OfficeParts(startBytes);
                That(saved.Count==initial.Count&&initial.All(pair=>pair.Key is "xl/workbook.xml" or "xl/worksheets/sheet1.xml" or "xl/worksheets/sheet2.xml"||
                    saved[pair.Key].AsSpan().SequenceEqual(pair.Value)),"Workbook styles or unrelated parts changed");
                XNamespace n=s;
                for(int i=1;i<=2;i++){
                    var xml=XDocument.Parse(Encoding.UTF8.GetString(saved[$"xl/worksheets/sheet{i}.xml"]));
                    var cells=xml.Descendants(n+"c").ToDictionary(c=>c.Attribute("r")!.Value);
                    That(cells["A1"].Element(n+"v")!.Value==(i==1?"42":"365")&&cells["A1"].Attribute("s")?.Value=="1"&&
                        cells["B1"].Element(n+"f")?.Value=="A1+1"&&cells["B1"].Element(n+"v")==null&&!cells.ContainsKey("C1"),"Unexpected spreadsheet serialization");
                }
                var calc=XDocument.Parse(Encoding.UTF8.GetString(saved["xl/workbook.xml"])).Descendants(n+"calcPr").Single();
                That(calc.Attribute("calcId")?.Value=="1"&&calc.Attribute("forceFullCalc")?.Value=="1"&&calc.Attribute("fullCalcOnLoad")?.Value=="1"&&calc.Attribute("calcMode")?.Value=="auto","Recalculation flags changed");
                await p.PointerClick(Pinned(xlsId));await Read(p,xlsId,0,"10");
                await p.Eval("window.fetch=(()=>{const send=fetch;return async(path,o)=>{if(path!=='/home/resources/read')return send(path,o);window.fetch=send;delete o.headers.Authorization;const r=await send(path,o);window.deniedBook=r.status;return r}})()");
                await p.PointerClick(edit);await p.Wait("[401,403].includes(window.deniedBook)&&!"+Pinned(xlsId)+"&&!"+draft+"&&!"+reader+"&&!!"+Pinned(other));
                That(before.AsSpan().SequenceEqual(ReadObservedBytes(ledger)),"Denied workbook edit wrote to disk");
            }
            await using(var host=await StartHome(config)){
                await using var p=await Open(host);await p.Fill(E("resource-folder"),books);
                await p.PointerDoubleClick(Item(other));await Read(p,other,0,"42");await Change(p,1);await Read(p,other,1,"365");
                var before=ReadObservedBytes(ledger);
                await p.PointerClick(E("resource-doc-undo"));await p.Wait(draft+"?.undoOf!=null");await p.Click(E("resource-content-cancel"));
                await Read(p,other,1,"365");That(before.AsSpan().SequenceEqual(ReadObservedBytes(ledger)),"Cancelled workbook restore wrote to disk");
                await p.PointerClick(E("resource-doc-undo"));await p.Wait(draft+"?.undoOf!=null");await Save(p,25);
                await p.PointerClick(E("resource-doc-parent"));await p.Wait(model+".resourceRead?.item.id==="+J(other));
                That((await CurrentBytes(p)).AsSpan().SequenceEqual(startBytes),"Workbook restore lost bytes");
            }
            await using(var host=await StartHome(config)){
                await using var p=await Open(host);await p.PointerDoubleClick(Item(xlsId));await Read(p,xlsId,0,"10");await p.Escape();
                await p.Wait("document.activeElement==="+Item(xlsId));await p.Fill(E("resource-folder"),books);await Select(p,other);
                That((await CurrentBytes(p)).AsSpan().SequenceEqual(startBytes),"Workbook replay lost bytes");
                await p.PointerClick(E("resource-doc-open"));await Read(p,other,0,"10001");await p.Escape();await p.Wait(model+".resourceRead?.item.id==="+J(other));
                await p.Click(E("resource-remove"));await p.Click(E("resource-layout-confirm"));
                await p.Wait(resources+".revision===26&&!"+Pinned(other)+"&&!!"+Pinned(xlsId));
                await p.PointerClick(Pinned(xlsId));await Read(p,xlsId,0,"10");
                That(Hash(xlsx)==xlsHash&&File.ReadAllBytes(path).AsSpan().SequenceEqual(startBytes)&&Frames(store).Count==0,"Workbook touched source or project journal");
            }
            pass("Home XLSX tabs: same names, malformed, 5 sheets, readonly/merge/array/formula/missing cell, two-axis scroll and selection, tab return, cancel, r24 multi-sheet values, preserved styles/formulas, stale and denied refusal, r25 exact inverse across restarts and r26 deletion");
        }
        await WorkbookTabs();
        Same(source+"-offline",original);
        pass("actual reused pinned PDF.js page canvas and disposal; native DOCX/XLSX value editors, independent PDF and Office copies with protected fields/formulas, stale draft refusal, exact byte inverse and source-offline replay");
    }
}
