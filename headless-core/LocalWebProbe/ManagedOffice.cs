using System.IO.Compression;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;

// A bounded verifier for the existing authored Office DOM/ZIP editor.
// We never extract paths, evaluate formulas, follow relationships or
// accept a generic replacement archive. Only known value-bearing parts
// can differ from the verified current copy.
internal static class ManagedOffice
{
    static readonly XNamespace W="http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    static readonly XNamespace S="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    static readonly XNamespace R="http://schemas.openxmlformats.org/package/2006/relationships";
    const int MaxEntry=2*1024*1024,MaxExpanded=8*1024*1024,MaxEntries=256;
    static bool SafeName(string name)=>name.Length is >0 and <=512&&!name.StartsWith('/')&&!name.Contains('\\')&&!name.Contains(':')&&
        !name.Any(char.IsControl)&&name.Split('/').All(part=>part is not ("." or ".." or ""))&&
        !name.Contains("vbaProject",StringComparison.OrdinalIgnoreCase)&&
        !name.Split('/').Any(part=>part.Equals("_xmlsignatures",StringComparison.OrdinalIgnoreCase)||part.Equals("embeddings",StringComparison.OrdinalIgnoreCase)||
            part.Equals("activeX",StringComparison.OrdinalIgnoreCase)||part.Equals("customUI",StringComparison.OrdinalIgnoreCase)||part.Equals("externalLinks",StringComparison.OrdinalIgnoreCase));
    static readonly uint[] CrcTable=Enumerable.Range(0,256).Select(n=>{uint c=(uint)n;for(int i=0;i<8;i++)c=(c&1)!=0?0xedb88320u^(c>>1):c>>1;return c;}).ToArray();
    static uint Crc(byte[] bytes){uint c=0xffffffff;foreach(byte b in bytes)c=CrcTable[(c^b)&255]^(c>>8);return ~c;}
    static bool Sheet(string path)=>System.Text.RegularExpressions.Regex.IsMatch(path,@"\Axl/worksheets/sheet[0-9]+\.xml\z");
    static XDocument Xml(byte[] bytes)
    {
        using var input=new MemoryStream(bytes,false);
        using var reader=XmlReader.Create(input,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=MaxEntry,MaxCharactersFromEntities=0});
        var doc=XDocument.Load(reader,LoadOptions.PreserveWhitespace);
        if(doc.Root is null)throw new InvalidDataException("Office XML root required");
        var pending=new Stack<(XNode Node,int Depth)>();pending.Push((doc,0));int count=0;
        while(pending.TryPop(out var item))
        {
            if(++count>50000||item.Depth>64)throw new InvalidDataException("Office XML structure budget");
            if(item.Node is XContainer container)foreach(var child in container.Nodes())pending.Push((child,item.Depth+1));
        }
        return doc;
    }
    sealed record Archive(Dictionary<string,byte[]> Files,Dictionary<string,XDocument> Xml);
    static Archive Read(byte[] bytes,string format)
    {
        if(bytes.Length is <22 or >ManagedResourceLedger.FileLimit||bytes[0]!=80||bytes[1]!=75||bytes[2]!=3||bytes[3]!=4)
            throw new InvalidDataException("Bounded Office archive required");
        using var stream=new MemoryStream(bytes,false);
        using var zip=new ZipArchive(stream,ZipArchiveMode.Read);
        if(zip.Entries.Count is <1 or >MaxEntries)throw new InvalidDataException("Office part budget");
        var files=new Dictionary<string,byte[]>(StringComparer.Ordinal);
        var xml=new Dictionary<string,XDocument>(StringComparer.Ordinal);
        long total=0;
        var insensitive=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var entry in zip.Entries)
        {
            string name=entry.FullName;
            if(!SafeName(name)||!insensitive.Add(name)||((entry.ExternalAttributes>>16)&0xf000)==0xa000||entry.Length is <0 or >MaxEntry||
                entry.CompressedLength<0||(total+=entry.Length)>MaxExpanded)
                throw new InvalidDataException("Unsupported Office part or decoded budget");
            using var data=entry.Open();byte[] content=new byte[(int)entry.Length];data.ReadExactly(content);
            if(data.ReadByte()!=-1||Crc(content)!=entry.Crc32)throw new InvalidDataException("Office part size or checksum differs");
            files.Add(name,content);
            if(name.EndsWith(".xml",StringComparison.OrdinalIgnoreCase)||name.EndsWith(".rels",StringComparison.OrdinalIgnoreCase))
            {
                var doc=Xml(content);xml.Add(name,doc);
                if(name.EndsWith(".rels",StringComparison.OrdinalIgnoreCase)&&
                    doc.Descendants(R+"Relationship").Any(rel=>string.Equals((string?)rel.Attribute("TargetMode"),"External",StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("External Office relationships are not editable");
            }
        }
        if(!xml.TryGetValue("[Content_Types].xml",out var types)||!xml.ContainsKey("_rels/.rels")||
            types.Descendants().Attributes("ContentType").Any(a=>a.Value.Contains("macroEnabled",StringComparison.OrdinalIgnoreCase)||a.Value.Contains("vba",StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Ordinary non-macro Office package required");
        if(format=="docx")
        {
            if(!xml.TryGetValue("word/document.xml",out var doc)||doc.Root?.Name!=W+"document"||doc.Root.Elements(W+"body").Count()!=1)
                throw new InvalidDataException("Native Word body required");
        }
        else if(format=="xlsx")
        {
            if(!xml.TryGetValue("xl/workbook.xml",out var book)||book.Root?.Name!=S+"workbook"||!xml.ContainsKey("xl/_rels/workbook.xml.rels")||
                !xml.Keys.Any(Sheet)||xml.Where(pair=>Sheet(pair.Key)).Any(pair=>pair.Value.Root?.Name!=S+"worksheet"))
                throw new InvalidDataException("Native Excel workbook required");
        }
        else throw new InvalidDataException("Unknown Office type");
        return new(files,xml);
    }
    internal static string? Format(string name,string type,byte[] bytes)
    {
        string extension=Path.GetExtension(name).ToLowerInvariant();
        string? format=extension switch{".docx"=>"docx",".xlsx"=>"xlsx",_=>null};
        if(format is null||type is not ("" or "application/octet-stream" or "application/zip")&&
            type!=(format=="docx"?"application/vnd.openxmlformats-officedocument.wordprocessingml.document":"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"))return null;
        try{_ = Read(bytes,format);return format;}
        catch(Exception e) when(e is IOException or InvalidDataException or XmlException or ArgumentException or InvalidOperationException or NotSupportedException){return null;}
    }
    static void RemoveNamespaces(XDocument doc)
    {
        foreach(var attr in doc.Descendants().Attributes().Where(a=>a.IsNamespaceDeclaration).ToArray())attr.Remove();
    }
    static bool Protected(XElement p)=>p.Ancestors(W+"sdt").Any()||p.Descendants().Any(e=>e.Name.Namespace==W&&e.Name.LocalName is
        "fldChar" or "instrText" or "delText" or "ins" or "del" or "sdt" or "drawing" or "object");
    static bool PlainWordAtom(XElement atom)=>atom.Parent?.Name==W+"r"&&
        (atom.Name==W+"t"&&!atom.HasElements&&atom.Attributes().All(a=>a.Name==XNamespace.Xml+"space")||
        (atom.Name==W+"tab"||atom.Name==W+"br"||atom.Name==W+"cr")&&!atom.HasAttributes&&!atom.Nodes().Any());
    static void NormalizeWord(XDocument doc)
    {
        RemoveNamespaces(doc);
        foreach(var p in doc.Descendants(W+"p").ToArray())
        {
            if(Protected(p))continue;
            foreach(var atom in p.Descendants().Where(PlainWordAtom).ToArray())atom.Remove();
            foreach(var run in p.Elements(W+"r").Where(r=>!r.HasAttributes&&!r.Nodes().Any()).ToArray())run.Remove();
        }
    }
    static bool WordPair(XDocument before,XDocument after)
    {
        NormalizeWord(before);NormalizeWord(after);
        return XNode.DeepEquals(before.Root,after.Root);
    }
    static Dictionary<string,XElement> Cells(XDocument doc)=>doc.Descendants(S+"c").ToDictionary(c=>(string?)c.Attribute("r")??throw new InvalidDataException("Excel cell identity required"),StringComparer.Ordinal);
    static bool Formula(XElement c)=>c.Elements(S+"f").Any();
    static bool ValidScalar(XElement cell)
    {
        string? type=(string?)cell.Attribute("t");
        var values=cell.Elements(S+"v").ToArray();var inline=cell.Elements(S+"is").ToArray();
        bool Simple(XElement node)=>!node.HasElements&&!node.HasAttributes;
        if(type=="n")return values is [var number]&&inline.Length==0&&Simple(number)&&
            double.TryParse(number.Value,NumberStyles.Float,CultureInfo.InvariantCulture,out var value)&&double.IsFinite(value);
        if(type=="b")return values is [var flag]&&inline.Length==0&&Simple(flag)&&flag.Value is "0" or "1";
        if(type=="inlineStr")return values.Length==0&&inline is [var text]&&!text.HasAttributes&&text.Elements().ToArray() is [var t]&&t.Name==S+"t"&&
            !t.HasElements&&t.Attributes().All(a=>a.Name==XNamespace.Xml+"space");
        return false;
    }
    static XElement StripValue(XElement cell)
    {
        var copy=new XElement(cell);copy.Attribute("t")?.Remove();copy.Elements().Where(e=>e.Name==S+"v"||e.Name==S+"is").Remove();return copy;
    }
    static bool SheetPair(XDocument before,XDocument after)
    {
        RemoveNamespaces(before);RemoveNamespaces(after);
        var old=Cells(before);var next=Cells(after);
        // First restoration is intentionally existing scalar cells only.
        // Structural cell/row insertions and protected/merged/array-formula
        // sheets remain read-only rather than risking document loss.
        if(!old.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(next.Keys))return false;
        var editedRows=new HashSet<XElement>();
        bool protectedSheet=before.Descendants(S+"sheetProtection").Any()||before.Descendants(S+"mergeCell").Any()||
            before.Descendants(S+"f").Any(f=>f.Attribute("ref") is not null);
        foreach(var (id,previous) in old)
        {
            var updated=next[id];if(XNode.DeepEquals(previous,updated))continue;
            if(Formula(previous))
            {
                var permitted=new XElement(previous);permitted.Elements(S+"v").Remove();
                if(!XNode.DeepEquals(permitted,updated))return false;
            }
            else
            {
                if(protectedSheet||Formula(updated)||!ValidScalar(updated)||!XNode.DeepEquals(StripValue(previous),StripValue(updated)))return false;
                if(updated.Parent is not { } row||row.Name!=S+"row")return false;
                editedRows.Add(row);
            }
            updated.ReplaceWith(new XElement(previous));
        }
        foreach(var row in editedRows)
        {
            if(row.Attribute("spans") is not null)continue;
            var prior=before.Descendants(S+"row").SingleOrDefault(r=>(string?)r.Attribute("r")== (string?)row.Attribute("r"));
            if(prior?.Attribute("spans") is { } spans)row.Add(new XAttribute(spans));
        }
        // The DOM writer can reorder attributes during serialization, so
        // compare their expanded names and values rather than order.
        SortAttributes(before);SortAttributes(after);
        return XNode.DeepEquals(before.Root,after.Root);
    }
    static void SortAttributes(XDocument doc)
    {
        foreach(var e in doc.Descendants())
        {
            var ordered=e.Attributes().OrderBy(a=>a.Name.ToString(),StringComparer.Ordinal).Select(a=>new XAttribute(a)).ToArray();
            e.ReplaceAttributes(ordered);
        }
    }
    static bool WorkbookPair(XDocument before,XDocument after)
    {
        RemoveNamespaces(before);RemoveNamespaces(after);
        var old=before.Root!.Elements(S+"calcPr").ToArray();var next=after.Root!.Elements(S+"calcPr").ToArray();
        if(old.Length>1||next is not [var calc])return false;
        var expected=old.Length==1?new XElement(old[0]):new XElement(S+"calcPr");
        expected.SetAttributeValue("fullCalcOnLoad","1");expected.SetAttributeValue("forceFullCalc","1");expected.SetAttributeValue("calcMode","auto");
        if(!XNode.DeepEquals(expected,calc))return false;
        if(old.Length==1)calc.ReplaceWith(new XElement(old[0]));else calc.Remove();
        return XNode.DeepEquals(before.Root,after.Root);
    }
    internal static bool CanReplace(byte[] before,byte[] after,string format)
    {
        try
        {
            var old=Read(before,format);var next=Read(after,format);
            if(!old.Files.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(next.Files.Keys))return false;
            bool changed=false;
            foreach(var (path,bytes) in old.Files)
            {
                if(bytes.AsSpan().SequenceEqual(next.Files[path]))continue;
                if(!old.Xml.TryGetValue(path,out var a)||!next.Xml.TryGetValue(path,out var b))return false;
                bool valid=format=="docx"?path=="word/document.xml"&&WordPair(a,b):
                    Sheet(path)?SheetPair(a,b):path=="xl/workbook.xml"&&WorkbookPair(a,b);
                if(!valid)return false;changed=true;
            }
            return changed;
        }
        catch(Exception e) when(e is IOException or InvalidDataException or XmlException or ArgumentException or InvalidOperationException or NotSupportedException){return false;}
    }
}
