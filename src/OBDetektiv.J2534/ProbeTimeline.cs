namespace OBDetektiv.J2534;

// Intervals are differences between recorded UTC events, including journal I/O.
// Never substitute process termination for the return of a native operation.
public sealed record ProbeInterval(string Stage,string State,decimal? ElapsedMs);

public sealed record ProbeTimeline(string Finding,ProbeInterval[] Phases,string Advice)
{
    internal static ProbeTimeline Read(JournalReview review)
    {
        ProbeTimeline Invalid()=>new("ambiguous",[],
            "Reihenfolge oder Zeitangaben unklar. Einzelereignisse prüfen. Keine Zeitspanne abgeleitet.");
        var events=review.Events;
        if(events.Count==0 || events[0] is not {Stage:"Process",State:"Enter"} ||
           events.Zip(events.Skip(1)).Any(pair=>pair.First.Utc>pair.Second.Utc))return Invalid();

        var phases=new List<ProbeInterval>();
        string[] allowed=["Open"];
        int i=1;
        while(i<events.Count && events[i].Stage!="Process")
        {
            var start=events[i++];
            if(start.State!="Enter" || !allowed.Contains(start.Stage))return Invalid();
            if(i==events.Count || events[i].Stage=="Process")
            {
                phases.Add(new(start.Stage,"unclosed",null));
                break;
            }
            var end=events[i++];
            if(end.Stage!=start.Stage || end.State is not ("Completed" or "Failed"))return Invalid();
            phases.Add(new(start.Stage,end.State,(end.Utc-start.Utc).Ticks/(decimal)TimeSpan.TicksPerMillisecond));
            allowed=(start.Stage,end.State) switch
            {
                ("Open","Completed")=>["Version"],
                ("Version","Completed")=>["Voltage","Close"],
                ("Version",_) or ("Voltage",_)=>["Close"],
                _=>[]
            };
        }
        if(i<events.Count && (i!=events.Count-1 || events[i].State=="Enter"))return Invalid();
        var last=phases.LastOrDefault();
        if(review.ProcessStatus=="Completed" && (last is not {Stage:"Close",State:"Completed"} ||
            phases.Any(p=>p.State=="Failed")))return Invalid();

        ProbeTimeline Result(string finding,string advice)=>new(finding,phases.ToArray(),advice);
        if(last is {State:"unclosed"})
        {
            var (finding,reason)=review.ProcessStatus switch
            {
                "TimedOut"=>("worker-timeout","Zeitlimit des Workers erreicht"),
                "Cancelled"=>("worker-cancelled","Worker abgebrochen"),
                _=>("missing-return","Protokoll unvollständig")
            };
            return Result(finding,$"{reason}. Für {last.Stage} fehlt der Abschluss. Kein belegter Treiberstatus. Adapterzustand vor weiteren Schritten prüfen.");
        }
        if(last is {Stage:"Open",State:"Failed"})
            return Result("open-failed","Öffnen als fehlgeschlagen protokolliert. Genauen J2534-Status in der ursprünglichen Fehlermeldung prüfen. Kein automatischer Neuversuch.");
        if(phases.FirstOrDefault(p=>p.State=="Failed") is {} failure)
            return Result("phase-failed",$"Fehler bei {failure.Stage} erfasst. Lokale Fehlermeldung und Abschluss von Close prüfen.");
        if(review.ProcessStatus!="Completed" || review.PartialTail)
            return Result("incomplete","Prozessabschluss und letzte vollständige Phase mit der lokalen Fehlermeldung abgleichen.");
        return Result("returned","Spannungswert und Status ausschließlich aus der zugehörigen Adapterantwort prüfen.");
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public string Summary=>string.Join("\n",Phases.Select(p=>
        $"{p.Stage} · {(p.State switch {"Completed"=>"Rückkehr","Failed"=>"Fehler",_=>"Abschluss fehlt"})}"+
        (p.ElapsedMs is {} ms?$" · {ms:0.####} ms":"")));
}
