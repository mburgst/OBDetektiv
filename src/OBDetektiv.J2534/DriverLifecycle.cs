namespace OBDetektiv.J2534;

// A successful acquisition is the only condition under which its release is attempted.
// A cleanup failure never erases the original diagnostic failure.
internal static class DriverLifecycle
{
    internal static T Resource<T>(Func<uint> acquire, Action<uint> release, Func<uint,T> body)
    {
        uint handle = acquire();
        Exception? primary = null;
        try { return body(handle); }
        catch (Exception ex) { primary = ex; throw; }
        finally
        {
            try { release(handle); }
            catch (Exception cleanup) when (primary is not null)
            { throw new AggregateException("Diagnose und Ressourcenfreigabe fehlgeschlagen.", primary, cleanup); }
        }
    }

    internal static T Run<T>(Func<uint> open, Action<uint> close, Action<uint> voltage,
        Func<uint,uint> connect, Action<uint> disconnect, Action<uint> filter, Func<uint,T> exchange)
    {
        T UseChannel(uint channel)
        {
            filter(channel);
            return exchange(channel);
        }
        return WithChannel(open, close, voltage, connect, disconnect, UseChannel);
    }

    internal static T WithChannel<T>(Func<uint> open, Action<uint> close, Action<uint> voltage,
        Func<uint,uint> connect, Action<uint> disconnect, Func<uint,T> useChannel)
        => Resource(open, close, device =>
        {
            voltage(device);
            return Resource(() => connect(device), disconnect, useChannel);
        });
}

public sealed record LifecycleCase(string Id, IReadOnlyList<string> ExpectedStages, bool ExpectedSuccess, int ExpectedErrors);
public sealed record LifecycleResult(string Source, string Scenario, IReadOnlyList<string> Stages, bool Success, int Errors, bool MatchesExpectation);
public static class VirtualLifecycleLab
{
    public static IReadOnlyList<LifecycleCase> Cases {get;} = Array.AsReadOnly<LifecycleCase>([
        new("success",["open","voltage","connect","filter","exchange","disconnect","close"],true,0),
        new("open",["open"],false,1),
        new("voltage",["open","voltage","close"],false,1),
        new("connect",["open","voltage","connect","close"],false,1),
        new("filter",["open","voltage","connect","filter","disconnect","close"],false,1),
        new("exchange",["open","voltage","connect","filter","exchange","disconnect","close"],false,1),
        new("disconnect",["open","voltage","connect","filter","exchange","disconnect","close"],false,1),
        new("close",["open","voltage","connect","filter","exchange","disconnect","close"],false,1),
        new("exchange+disconnect+close",["open","voltage","connect","filter","exchange","disconnect","close"],false,3),
        new("filter+disconnect",["open","voltage","connect","filter","disconnect","close"],false,2),
        new("connect+close",["open","voltage","connect","close"],false,2)
    ]);
    public static LifecycleResult Run(string id)
    {
        var c=Cases.SingleOrDefault(x=>x.Id==id)??throw new ArgumentException("Unbekanntes Lifecycle-Szenario.");
        return Rehearse(c);
    }

    internal static LifecycleResult Rehearse(LifecycleCase c)
    {
        string id=c.Id;
        var stages=new List<string>();var fail=id.Split('+');int errors=0;
        void Step(string name){stages.Add(name);if(fail.Contains(name))throw new IOException(name);}
        try{_ = DriverLifecycle.Run(()=>{Step("open");return 0u;},_=>Step("close"),_=>Step("voltage"),_=>{Step("connect");return 0u;},_=>Step("disconnect"),_=>Step("filter"),_=>{Step("exchange");return true;});}
        catch(AggregateException ex){errors=ex.Flatten().InnerExceptions.Count;}
        catch(IOException){errors=1;}
        return new("simulation",id,stages,errors==0,errors,stages.SequenceEqual(c.ExpectedStages)&&errors==c.ExpectedErrors&&(errors==0)==c.ExpectedSuccess);
    }
    public static IReadOnlyList<LifecycleResult> Suite()=>Cases.Select(c=>Run(c.Id)).ToArray();
}
