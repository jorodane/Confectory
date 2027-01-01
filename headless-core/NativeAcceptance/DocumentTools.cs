using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    const string OpenDocumentTool="open_semantic_object_editor";
    static async Task VisitDocument(NativeMcpClient client,string scopeId,string id)
    {
        var result=await client.Tool(OpenDocumentTool,new{scopeId,projectId="shared",objectId=id});
        That(result.AsObject().Count==2&&result["opened"]!.GetValue<bool>()&&result["objectId"].S()==id,
            "Unexpected navigation response");
    }

    // Both the Finder and the helper reveal the normal document. Only the
    // owner chooses a compatible private editor and submits its invocation.
    static async Task OpenPrivateDocument(Page page,string id,string? viewId=null,
        bool pointer=false,bool revealed=false,string? mapping=null)
    {
        string Frame(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string Query(string css)=>Frame("document.querySelector("+J(css)+")");
        async Task Hit(string selector,string label){
            if(pointer)await FlowPointer(page,selector,label);
            else await page.Click(selector);
        }
        await ReviewPanel(page,false);
        if(!revealed){
            await page.Fill(Query("#catalog-search"),id.Split("::").Last());
            await Hit(Query("[data-browse-id='"+id+"']"),"Finder document");
        }
        var menu=Frame("windows.get("+J(id)+")?.menu");
        await page.Wait(menu+"?.isConnected");
        await Hit(menu,"document menu");
        await Hit(Query("[data-private-views='"+id+"']"),"private tools");
        string open=Query(viewId==null?"[data-private-open]":"[data-private-open='"+viewId+"']");
        if(mapping!=null)await page.Wait(open+"?.getAttribute('aria-description')?.includes("+J(mapping)+")");
        await Hit(open,"compatible editor");
        await page.Wait(Query("[data-helper-object='"+id+"']")+"!=null");
    }
}
