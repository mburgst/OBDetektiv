namespace OBDetektiv.J2534;

public sealed record ProbeAssessment(string State,string Detail)
{
    public static ProbeAssessment Review(ProbeResult result)
    {
        if(result.Source!="hardware-probe")return new("invalid-source","Die Antwort stammt nicht aus der Adapterprobe.");
        return ReviewReportedValues(result.ApiVersion,result.SupplyVoltage,result.VoltageStatus);
    }

    internal static ProbeAssessment ReviewReportedValues(string? api,double? voltage,string? voltageStatus)
    {
        if(api?.Trim()!="04.04")
            return new("api-mismatch","Die Adapterantwort meldet keine J2534-API 04.04. Prüfung hier beenden.");
        if(voltageStatus!="ok"||voltage is null)
            return new("voltage-unavailable","Kein gültiger Spannungswert gemeldet. Prüfung hier beenden.");
        if(!double.IsFinite(voltage.Value)||voltage.Value is <11.8 or >15.5)
        {
            return new("voltage-out-of-range","Die gemeldete Spannung liegt außerhalb des Entwicklungsbereichs 11,8–15,5 V. Prüfung hier beenden.");
        }
        return new("within-development-limits","API und einzelner Spannungswert liegen im erwarteten Bereich. Weitere Schritte erfordern eine eigene Freigabe.");
    }
}
