// Pure rule boundary recovered from the approved v666 prototype.
// No health values are generated here. The caller must supply verified
// worker-only participant/health state and authenticated completed turns.
// There is deliberately no HTTP endpoint or live Worker provider binding.
internal sealed class VerifiedWorkerContest
{
    internal const int TurnLimit=10;
    internal sealed record Participant(string Id,double Health,double Maximum);
    internal sealed record CompletedTurn(string ResponseId,string Actor,int Turn,string Text,IReadOnlyDictionary<string,double> Health);
    readonly Participant[] participants;
    readonly HashSet<string> responses=new(StringComparer.Ordinal);
    internal int TurnsUsed{get;private set;}
    internal string? TurnOwner{get;private set;}
    internal string? Winner{get;private set;}
    internal string? Reason{get;private set;}
    internal IReadOnlyList<string> Tied{get;private set;}=[];
    internal Participant[] Observed=>participants.ToArray();
    internal bool AwaitingDecision=>Tied.Count!=0;

    internal VerifiedWorkerContest(IEnumerable<Participant> actualWorkers)
    {
        participants=actualWorkers.ToArray();
        if(participants.Length is <2 or >64||
           participants.Select(p=>p.Id).Distinct(StringComparer.Ordinal).Count()!=participants.Length||
           participants.Any(p=>string.IsNullOrWhiteSpace(p.Id)||!double.IsFinite(p.Maximum)||p.Maximum<=0||
             !double.IsFinite(p.Health)||p.Health<0||p.Health>p.Maximum))
            throw new ArgumentException("Verified distinct worker health required");
        TurnOwner=participants.FirstOrDefault(p=>p.Health>0)?.Id;
        Evaluate();
    }

    // Returns false without changing anything on out-of-turn, duplicate,
    // invalid/missing or terminal response. Health is an external result,
    // not something the editor calculates from the user's text.
    internal bool Apply(CompletedTurn response)
    {
        if(Winner is not null||AwaitingDecision||TurnsUsed>=TurnLimit||response.Turn!=TurnsUsed||
           response.Actor!=TurnOwner||string.IsNullOrWhiteSpace(response.ResponseId)||response.ResponseId.Length>160||
           responses.Contains(response.ResponseId)||string.IsNullOrWhiteSpace(response.Text)||response.Text.Length>20000||
           response.Health is null||response.Health.Any(pair=>
                participants.SingleOrDefault(p=>p.Id==pair.Key) is not { } actor||
                !double.IsFinite(pair.Value)||pair.Value<0||pair.Value>actor.Maximum))return false;
        for(int i=0;i<participants.Length;i++)
            if(response.Health.TryGetValue(participants[i].Id,out var health))participants[i]=participants[i] with{Health=health};
        responses.Add(response.ResponseId);TurnsUsed++;
        int current=Array.FindIndex(participants,p=>p.Id==response.Actor);
        TurnOwner=Enumerable.Range(1,participants.Length).Select(offset=>participants[(current+offset)%participants.Length])
            .FirstOrDefault(p=>p.Health>0)?.Id;
        Evaluate();return true;
    }
    void Evaluate()
    {
        var alive=participants.Where(p=>p.Health>0).ToArray();
        if(alive.Length==1){Win(alive[0].Id,"survivor");return;}
        if(TurnsUsed>=TurnLimit||alive.Length==0)
        {
            var highest=participants.Max(p=>p.Health);
            var leaders=participants.Where(p=>p.Health==highest).Select(p=>p.Id).ToArray();
            if(leaders.Length==1){Win(leaders[0],"turns");return;}
            Tied=leaders;TurnOwner=null;Reason=alive.Length==0?"exhausted":"tie";
        }
    }
    void Win(string id,string reason){Winner=id;Reason=reason;TurnOwner=null;Tied=[];}
    // Tie resolution must come from a separately authorized human
    // coordinator. The reducer itself cannot establish that authority.
    internal bool ResolveTie(string actualHumanChoice)
    {
        if(Winner is not null||!Tied.Contains(actualHumanChoice,StringComparer.Ordinal))return false;
        Win(actualHumanChoice,"manual");return true;
    }
}
