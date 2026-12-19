using OBDetektiv.Core;
namespace OBDetektiv.Cli;
internal static class AgentCommands
{
    public static object Run(string[] args)
    {
        if(args.Length==1||args is [_,"help"])return new{schema="autodiag.agent.help.v1",commands=new[]{"agent cruise SIGNAL.csv [unknown|manual|automatic]","agent cruise-demo REPORT.json","agent telemetry coolant|battery RECORDING.json [CONTEXT]","history advise ENTRY_ID cruise|coolant|battery|faults [--db PATH]"},mode="offline-only",note="JSON nextStep is advice, never an executable command."};
        if(args.Length>=3&&args[1]=="cruise"&&args.Length<=4){if(new FileInfo(args[2]).Length>64000)throw new InvalidDataException("Signalmatrix zu groß.");return AdaptiveDiagnosis.Cruise(File.ReadAllText(args[2]),args.Length==4?args[3]:"unknown");}
        if(args.Length==3&&args[1]=="cruise-demo")return AdaptiveDiagnosis.CruiseDemo(ReportJson.Load(args[2]));
        if((args.Length is 4 or 5) && args[1]=="telemetry")return AdaptiveDiagnosis.TelemetryReview(args[2],Telemetry.Load(args[3]),args.Length==5?args[4]:"unknown");
        throw new ArgumentException("agent help zeigt die Syntax.");
    }
}
