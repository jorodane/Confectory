using System.Text.Json.Nodes;

internal sealed partial class LocalMcpBridge
{
    // Only the editor owner answers these challenges. The external client
    // reports a closed set of diagnostic codes, never a path, token or account.
    sealed class CodexPanel(string model,string installation)
    {
        public string Model=>model;
        public string Installation=>installation;
        public string Phase="paired";
        public string? Decision,Step;
        public bool? Choice;
        public DateTimeOffset? VerifiedUntil;
        public bool Ready=>VerifiedUntil>DateTimeOffset.UtcNow;
        public object View()=>new{Model,Installation,Phase,VerifiedUntil,decision=Choice==null?Decision:null,Step};

        public bool Choose(ChannelRequest r,HelperChannel h)
        {
            if(h.Client==null||h.Binding!=r.Binding||r.Previous!=h.Turn||Decision==null||
                r.Decision!=Decision||Choice!=null||r.Step!=Step||Step=="finish"&&r.Operation!="allow")return false;
            Choice=r.Operation=="allow";h.Pulse();return true;
        }
        public object Report(HelperChannel h,JsonObject args)
        {
            Shape(args,"scopeId","projectId","operation","result");
            var result=Text(args,"result",32);
            if(result=="verified"&&Phase=="checking")
            {
                VerifiedUntil=DateTimeOffset.UtcNow.AddMinutes(10);
                Phase="ready";
            }
            else if(Phase=="checking"&&result is "login" or "unsupported" or "blocked" or "auth-mode"
                ||result=="provider-error"&&Phase is "running" or "checking")
            {
                Phase=result;VerifiedUntil=null;
            }
            else throw new McpRefusal("operation_refused");
            h.Pulse();return new{accepted=true};
        }
        public void Ask(HelperChannel h,string step,string decision,string? turn)
        {
            if(Decision!=null)
            {
                if(Decision!=decision||Step!=step||turn!=h.Turn&&step!="check")throw new McpRefusal("operation_refused");
                return;
            }
            bool active=h.Received&&h.Reply==null&&h.Turn==turn;
            bool eligible=step switch{
                "check"=>Installation=="found"&&Phase is "paired" or "ready" or "requested"&&turn==null,
                "send"=>active&&!h.Recovery&&Ready&&Phase is "requested" or "ready",
                "finish"=>active&&(h.Recovery&&Phase=="ready"||Phase=="running"&&h.Tasks.Count>0),
                _=>false
            };
            if(!eligible)throw new McpRefusal("operation_refused");
            Decision=decision;Step=step;h.Pulse();
        }
        public object? Consume(HelperChannel h,string decision)
        {
            if(Decision!=decision)throw new McpRefusal("scope_changed");
            if(Choice is not bool allow)return null;
            if(Step=="send"&&!Ready)allow=false;
            Phase=!allow?"cancelled":Step switch{"check"=>"checking","send"=>"running",_=>"finishing"};
            Decision=null;Choice=null;Step=null;h.Pulse();
            return new{kind="decision",decision,allow};
        }
    }
    static CodexPanel DescribeClient(HelperChannel h,JsonObject args)
    {
        Shape(args,"scopeId","projectId","operation","model","installation","helper");
        var model=Text(args,"model",96);
        var installation=Text(args,"installation",16);
        if(Text(args,"helper",64)!=h.Actor||installation is not ("found" or "missing" or "no-home")||
            !model.All(c=>char.IsAsciiLetterOrDigit(c)||c is '.' or '-' or '_'))
            throw new McpRefusal("operation_refused");
        return new(model,installation);
    }
    void NotifyCommit(Scope s,HelperChannel h,string task)
    {
        if(s.Proposals[task].Confirmed is not {} commit)return;
        _=commit.Task.ContinueWith(_=>{
            lock(gate)if(scope==s&&h.Tasks.Contains(task))h.Pulse();
        },TaskScheduler.Default);
    }
}
