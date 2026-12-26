namespace OBDetektiv.Core;

public sealed record EventExposure(int EligibleFrames,int KnownFrames,int UnknownFrames,int MatchingFrames,
    int EventCount,int OmittedEvents,int LargeGaps,double EligibleSpanSeconds,double LongestKnownSpanSeconds,int LargestKnownRunFrames,
    bool SufficientOpportunity,double? MatchingSamplePercent);
public sealed record RepairRuleComparison(string RuleId,string Title,EventExposure Before,EventExposure After,string Finding)
{
    public ConditionCoverage[] Conditions { get; init; } = [];
    public string Interpretation => Finding switch
    {
        "not-observed-later" when Conditions.Any(c => c.Conditions.Length > 0) => "Unter diesen Bedingungen nicht erneut beobachtet. Kein Reparaturnachweis.",
        "not-observed-later" => "In der Folgeaufnahme nicht beobachtet. Lastvergleich offen.",
        "insufficient-conditions" => "Vergleichbare Last fehlt oder ist unklar. Nachprüfung offen.",
        _ => Finding
    };
}
public sealed record RepairEventComparison(string Schema,string Source,string VehicleLabel,string PackageSha256,string BeforeSha256,string AfterSha256,
    DateTimeOffset BeforeStart,DateTimeOffset AfterStart,IReadOnlyList<RepairRuleComparison> Rules,IReadOnlyList<string> Limits);

/// <summary>Descriptive comparison using identical rules; never a repair verdict or inferred time coverage.</summary>
public static class RepairComparison
{
    public static RepairEventComparison Compare(OfflineDiagnosticPackage package,TelemetryRecording before,TelemetryRecording after)
    {
        MeasurementWorkbench.ValidateRecording(before);MeasurementWorkbench.ValidateRecording(after);
        if(before.Source!=after.Source||before.Vehicle!=after.Vehicle||before.Frames[^1].CapturedAt>=after.Frames[0].CapturedAt)
            throw new InvalidDataException("Gleiche Datenquelle, gleiche Fahrzeugbezeichnung und zeitlich getrennte Aufnahmen in richtiger Reihenfolge erforderlich.");
        var a=OfflineDiagnosticPackages.Review(package,before);var b=OfflineDiagnosticPackages.Review(package,after);
        var rows=new List<RepairRuleComparison>();
        for(int i=0;i<a.Rules.Count;i++)
        {
            var rule=a.Rules[i];var x=Exposure(before,rule);var y=Exposure(after,b.Rules[i]);
            // Insufficient opportunity takes precedence over a seemingly improved count.
            string finding=!x.SufficientOpportunity||!y.SufficientOpportunity?"insufficient-observation":
                x.UnknownFrames>0||y.UnknownFrames>0||x.LargeGaps>0||y.LargeGaps>0?"incomplete-data":
                x.EventCount>0&&y.EventCount==0?"not-observed-later":
                x.EventCount==0&&y.EventCount>0?"observed-later":
                x.EventCount>0&&y.EventCount>0?"observed-in-both":"not-observed-in-either";
            var conditions = OperatingConditions.ForEvents(before, after, rule, a.Events);
            if (finding == "not-observed-later" && conditions.Any(c => c.State != "covered"))
                finding = "insufficient-conditions";
            rows.Add(new(rule.RuleId, rule.Title, x, y, finding) { Conditions = conditions });
        }
        return new("autodiag.repair-event-comparison.v1",a.Source,before.Vehicle,a.PackageSha256,a.RecordingSha256,b.RecordingSha256,
            before.Frames[0].CapturedAt,after.Frames[0].CapturedAt,rows.AsReadOnly(),
            ["Nur beobachtete Stichproben, keine kontinuierliche Abdeckung. Prozentwerte beziehen sich auf bekannte Rahmen, nicht Zeitanteile.",
             "Fahrzeugbezeichnung und Datenquelle sind keine bestätigte Fahrzeugidentität. Last, Umgebung, Messrate und Betriebsbedingungen separat prüfen.",
             "Ausbleibende Ereignisse oder kleinere Anzahlen sind kein Reparaturnachweis. Gleiche Suchregeln sind keine OEM-Grenzwerte."]);
    }
    private static EventExposure Exposure(TelemetryRecording recording,EventRuleReview summary)
    {
        var r=summary.Definition;var frames=recording.Frames;
        int firstEligible=-1,first=-1,last=-1,maxFrames=0,gaps=0;double maxSpan=0;bool opportunity=false;
        void Finish()
        {
            if(first<0)return;
            int count=last-first+1;double span=(frames[last].CapturedAt-frames[first].CapturedAt).TotalSeconds;
            maxFrames=Math.Max(maxFrames,count);maxSpan=Math.Max(maxSpan,span);
            opportunity|=count>=r.MinimumFrames&&span>=r.MinimumSpanSeconds;first=last=-1;
        }
        for(int i=0;i<frames.Count;i++)
        {
            var f=frames[i];if((f.CapturedAt-frames[0].CapturedAt).TotalSeconds<r.EarliestSeconds)continue;
            if(firstEligible<0)firstEligible=i;
            else if((f.CapturedAt-frames[i-1].CapturedAt).TotalSeconds>r.MaximumGapSeconds)gaps++;
            if(r.Conditions.Any(c=>!f.Values.Any(v=>v.Id==c.Metric&&v.Value is not null))){Finish();continue;}
            if(last>=0&&(f.CapturedAt-frames[last].CapturedAt).TotalSeconds>r.MaximumGapSeconds)Finish();
            if(first<0)first=i;last=i;
        }
        Finish();int known=summary.EligibleFrames-summary.UnknownFrames;
        return new(summary.EligibleFrames,known,summary.UnknownFrames,summary.MatchingFrames,summary.EventCount,summary.OmittedEvents,gaps,
            firstEligible<0?0:(frames[^1].CapturedAt-frames[firstEligible].CapturedAt).TotalSeconds,maxSpan,maxFrames,opportunity,
            known==0?null:100.0*summary.MatchingFrames/known);
    }
    public static string Summary(RepairEventComparison report)
    {
        var lines=new List<string>{$"{report.Source} · {report.VehicleLabel}",$"{report.BeforeStart:O} → {report.AfterStart:O}","Regelpaket SHA-256: "+report.PackageSha256};
        string Describe(EventExposure x)=>$"{x.EventCount} Ereignisse; {x.MatchingFrames}/{x.KnownFrames} bekannte Rahmen passend; {x.UnknownFrames} unbekannt; {x.LargeGaps} große Zeitlücken; längster bekannter Abschnitt {x.LongestKnownSpanSeconds:F1} s";
        foreach (var r in report.Rules)
        {
            lines.Add($"{r.Title} · {r.Interpretation}\n  Vorher: {Describe(r.Before)}\n  Nachher: {Describe(r.After)}");
            lines.AddRange(r.Conditions.Select(c => c.Summary));
        }
        lines.AddRange(report.Limits);return string.Join("\n",lines);
    }
}
