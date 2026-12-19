using OBDetektiv.Core;

namespace OBDetektiv.Cli;
internal static class DossierCommands
{
    public static object Run(string[] args)
    {
        object Save(string path,DossierInput input)
        {
            DiagnosticDossier.SaveNew(path,input);
            return new {source=input.Source,path,privacy="private-review-before-sharing"};
        }
        if(args.Length<2||args[1]=="help")return new {commands=new[]{"demo","review FILE","diff BEFORE AFTER","cruise CSV GEARBOX NEW_FILE","preview-signals CASE CSV [GEARBOX]","update-signals CASE CSV NEW_FILE [GEARBOX]","telemetry TOPIC FILE CONTEXT NEW_FILE","attach-faults CASE FAULTS NEW_FILE","attach-events CASE PACKAGE NEW_FILE","attach-workflow CASE PACKAGE NEW_FILE","remove-workflow CASE NEW_FILE","remove-reference CASE NEW_FILE","definition-match CASE CATALOG","recheck BEFORE AFTER [BEFORE_CONDITIONS AFTER_CONDITIONS]","recheck-html BEFORE AFTER NEW_HTML [BEFORE_CONDITIONS AFTER_CONDITIONS]","archive-signals CASE EARLIER LABEL NEW_FILE","signal-archive CASE","merge-digital CASE DIGITAL NEW_FILE","note CASE REVISION STEP_ID DISPOSITION TEXT NEW_FILE","html CASE NEW_HTML [CATALOG]"},mode="offline-only"};
        switch(args[1])
        {
            case "demo" when args.Length==2:return DiagnosticDossier.Demo();
            case "diff" when args.Length==4:return DossierComparison.Compare(DiagnosticDossier.Load(args[2]),DiagnosticDossier.Load(args[3]));
            case "recheck" when args.Length is 4 or 6:return Recheck(args,4);
            case "recheck-html" when args.Length is 5 or 7:
                var recheck=Recheck(args,5);
                DiagnosticDossier.SaveNewText(args[4],CruiseRecheckPlan.Html(recheck));
                return new {source=recheck.Source,path=args[4],privacy="private-review-before-sharing"};
            case "review" when args.Length==3:return DiagnosticDossier.Review(DiagnosticDossier.Load(args[2]));
            case "cruise" when args.Length==5:
                return Save(args[4],DiagnosticDossier.NewCruise(ReadSignalMatrix(args[2]),args[3]));
            case "preview-signals" when args.Length is 4 or 5:
                return DossierSignalEdits.Preview(DiagnosticDossier.Load(args[2]),ReadSignalMatrix(args[3]),args.ElementAtOrDefault(4)).Review;
            case "update-signals" when args.Length is 5 or 6:
                var edit=DossierSignalEdits.Preview(DiagnosticDossier.Load(args[2]),ReadSignalMatrix(args[3]),args.ElementAtOrDefault(5));
                DiagnosticDossier.SaveNew(args[4],edit.Updated);
                return new {source=edit.Updated.Source,path=args[4],edit.Review,privacy="private-review-before-sharing"};
            case "telemetry" when args.Length==6:return Save(args[5],DiagnosticDossier.NewTelemetry(args[2],Telemetry.Load(args[3]),args[4]));
            case "attach-faults" when args.Length==5:return Save(args[4],DiagnosticDossier.Load(args[2]) with{Faults=FaultCases.Load(args[3])});
            case "attach-events" when args.Length==5:return Save(args[4],DiagnosticDossier.Load(args[2]) with{EventPackage=OfflineDiagnosticPackages.Load(args[3])});
            case "attach-workflow" when args.Length==5:return Save(args[4],DiagnosticDossier.Load(args[2]) with{Workflow=DeclarativeWorkflow.Load(args[3])});
            case "remove-workflow" when args.Length==4:return Save(args[3],DiagnosticDossier.Load(args[2]) with{Workflow=null});
            case "remove-reference" when args.Length==4:return Save(args[3],DiagnosticDossier.Load(args[2]) with{ReferenceSnapshot=null});
            case "definition-match" when args.Length==4:return DossierDefinitionMatching.Review(DiagnosticDossier.Load(args[2]),MeasurementDefinitions.Load(args[3]));
            case "archive-signals" when args.Length==6:return Save(args[5],SignalObservationArchive.Attach(DiagnosticDossier.Load(args[2]),DiagnosticDossier.Load(args[3]),args[4]));
            case "signal-archive" when args.Length==3:return DiagnosticDossier.Review(DiagnosticDossier.Load(args[2])).SignalArchive??throw new InvalidDataException("Kein Signalarchiv vorhanden.");
            case "merge-digital" when args.Length==5:return Save(args[4],DiagnosticDossier.MergeDigital(DiagnosticDossier.Load(args[2]),DigitalSignals.Load(args[3])));
            case "note" when args.Length==8:return Save(args[7],DiagnosticDossier.Annotate(DiagnosticDossier.Load(args[2]),args[3],args[4],args[5],args[6]));
            case "html" when args.Length is 4 or 5:
                var caseForHtml=DiagnosticDossier.Load(args[2]);
                var catalog=args.Length==5?MeasurementDefinitions.Load(args[4]):null;
                DiagnosticDossier.SaveNewText(args[3],MeasurementAcquisitionPlan.CaseHtml(caseForHtml,catalog));
                return new {source=caseForHtml.Source,path=args[3],privacy="private-review-before-sharing"};
            default:throw new ArgumentException("Ungültiger Aktenbefehl. dossier help zeigt die verfügbaren Befehle und Parameter.");
        }
    }

    private static CruiseRecheckReview Recheck(string[] args,int conditionsIndex)=>
        CruiseRecheckPlan.Review(DiagnosticDossier.Load(args[2]),DiagnosticDossier.Load(args[3]),
            args.ElementAtOrDefault(conditionsIndex),args.ElementAtOrDefault(conditionsIndex+1));

    private static string ReadSignalMatrix(string path)
    {
        using var stream=File.OpenRead(path);
        if(stream.Length>64000)throw new InvalidDataException("Signalmatrix zu groß.");
        using var reader=new StreamReader(stream);
        var buffer=new char[16001];
        int n=reader.ReadBlock(buffer,0,buffer.Length);
        if(n>16000)throw new InvalidDataException("Signalmatrix zu groß.");
        return new string(buffer,0,n);
    }
}
