using System.Globalization;
using System.Text.RegularExpressions;

namespace OBDetektiv.Core;

// A proposed column per measured value. UnitAssumed: the header named no unit, so the standard
// unit was assumed and must be confirmed by the person before import.
public sealed record CsvSuggestedColumn(string Header, string Metric, string Label, string Unit, bool UnitAssumed);

public sealed record CsvSuggestion(string Separator, string? DecimalSeparator, string? TimeHeader, string? TimeFormat,
    IReadOnlyList<CsvSuggestedColumn> Columns, IReadOnlyList<string> Unmatched, IReadOnlyList<string> Notes)
{
    // Turns the proposal into a mapping. Relative seconds need a start time given by the person.
    public CsvMapping ToMapping(DateTimeOffset? start = null)
    {
        if (DecimalSeparator is null || TimeHeader is null || TimeFormat is null || Columns.Count == 0)
            throw new InvalidDataException("Automatische Zuordnung unvollständig: Zeitspalte, Dezimaltrennzeichen und mindestens eine Messgröße nötig.");
        var mapping = new CsvMapping("autodiag.csv-mapping.v1", Separator, DecimalSeparator, TimeHeader, TimeFormat,
            TimeFormat == "elapsed-seconds" ? start ?? throw new InvalidDataException("Für relative Sekunden eine Startzeit mit Offset angeben.") : null,
            Columns.Select(c => new CsvColumn(c.Header, c.Metric, c.Unit)).ToArray());
        ExternalMeasurements.Validate(mapping);
        return mapping;
    }
}

// Recognises the columns of measurement logs exported by other OBD apps and loggers from their
// header names (German and English, with or without unit). Only a proposal: nothing is imported
// until the person has seen and confirmed it. Unknown or ambiguous columns stay unmapped; relative
// pressures (boost) and GPS speed are never taken as OBD values.
public static class CsvAutoMapping
{
    private static readonly (string Metric, string[] Words)[] Names =
    [
        ("rpm", ["engine rpm", "motordrehzahl", "drehzahl", "engine speed", "rpm"]),
        ("speed", ["vehicle speed", "fahrzeuggeschwindigkeit", "geschwindigkeit", "speed (obd)", "obd speed", "speed"]),
        ("coolant", ["engine coolant temperature", "coolant temperature", "kühlmitteltemperatur", "kuehlmitteltemperatur", "kühlmittel", "kuehlmittel", "coolant", "motortemperatur", "wassertemperatur"]),
        ("iat", ["intake air temperature", "ansauglufttemperatur", "ansaugluft", "intake air temp", "intake temperature", "iat"]),
        ("map", ["intake manifold absolute pressure", "manifold absolute pressure", "intake manifold pressure", "saugrohrdruck", "saugrohr-absolutdruck", "map"]),
        ("maf", ["mass air flow", "air flow rate", "luftmassenstrom", "luftmasse", "luftmassenmesser", "maf"]),
        ("load", ["calculated engine load", "engine load", "motorlast", "berechnete last", "load"]),
        ("voltage", ["control module voltage", "steuergerätespannung", "steuergeraetespannung", "module voltage", "spannung", "voltage"]),
        ("stft1", ["short term fuel trim bank 1", "short term fuel trim b1", "stft b1", "stft1", "kurzzeit-gemischkorrektur bank 1", "kurzzeit gemischkorrektur bank 1"]),
        ("ltft1", ["long term fuel trim bank 1", "long term fuel trim b1", "ltft b1", "ltft1", "langzeit-gemischkorrektur bank 1", "langzeit gemischkorrektur bank 1"]),
        ("stft2", ["short term fuel trim bank 2", "short term fuel trim b2", "stft b2", "stft2", "kurzzeit-gemischkorrektur bank 2", "kurzzeit gemischkorrektur bank 2"]),
        ("ltft2", ["long term fuel trim bank 2", "long term fuel trim b2", "ltft b2", "ltft2", "langzeit-gemischkorrektur bank 2", "langzeit gemischkorrektur bank 2"]),
        ("rail", ["fuel rail pressure", "rail pressure", "raildruck", "kraftstoffraildruck"]),
        ("egr-cmd", ["commanded egr", "egr commanded", "agr sollwert", "agr-sollwert", "agr soll", "egr command"]),
        ("egr-error", ["egr error", "agr abweichung", "agr-abweichung"]),
        ("baro", ["barometric pressure", "luftdruck", "umgebungsdruck", "barometer", "baro"]),
        ("ambient", ["ambient air temperature", "ambient temperature", "außentemperatur", "aussentemperatur", "outside temperature", "ambient"]),
        ("oil", ["engine oil temperature", "oil temperature", "öltemperatur", "oeltemperatur", "motoröl", "motoroel", "oil temp"]),
        ("fuel-rate", ["engine fuel rate", "fuel rate", "fuel flow rate", "kraftstoffverbrauch", "kraftstoffdurchfluss"]),
    ];

    // Words that make a header a different quantity than the OBD value it resembles.
    private static readonly string[] Excluded = ["gps", "boost", "ladedruck", "turbo", "relative", "relativ", "max", "min", "avg", "average", "durchschnitt", "mittel", "target", "desired", "fan", "lüfter", "ladeluft", "turbine", "soll", "sollwert", "spec", "l/100", "100km", "100 km", "mpg", "km/l", "trip"];

    private static readonly string[] TimeWords = ["time (s)", "zeit (s)", "elapsed", "seconds", "sekunden", "timestamp", "zeitstempel", "datum/zeit", "date time", "datetime", "time", "zeit"];

    private static readonly (string Token, string Unit)[] UnitTokens =
    [
        ("l/h", "l/h"), ("°c", "°C"), ("° c", "°C"), ("degc", "°C"), ("°f", "°F"), ("degf", "°F"), ("km/h", "km/h"), ("kmh", "km/h"), ("mph", "mph"),
        ("kpa", "kPa"), ("mbar", "mbar"), ("mpa", "MPa"), ("bar", "bar"), ("g/s", "g/s"), ("kg/h", "kg/h"), ("1/min", "1/min"), ("u/min", "1/min"), ("rpm", "rpm"),
        ("mv", "mV"), ("volt", "V"), ("(v)", "V"), ("[v]", "V"), ("%", "%"), ("psi", "psi"), ("v", "V"),
    ];

    public static CsvSuggestion Suggest(string csv)
    {
        if (csv is null) throw new InvalidDataException("CSV fehlt.");
        string firstLine = new StringReader(csv).ReadLine()?.TrimStart('\uFEFF') ?? throw new InvalidDataException("CSV leer.");
        string separator = new[] { ";", "\t", "," }.OrderByDescending(c => firstLine.Count(ch => ch == c[0])).First();
        var preview = ExternalMeasurements.Preview(csv, separator, 10);
        var notes = new List<string>();
        var rows = preview.Rows;

        // Time column: by name first, else the first column whose values are ISO times or rising numbers.
        int timeIndex = -1;
        foreach (var word in TimeWords)
        {
            timeIndex = preview.Headers.ToList().FindIndex(h => Normal(h).Contains(word, StringComparison.Ordinal));
            if (timeIndex >= 0) break;
        }
        string? timeFormat = null;
        if (timeIndex >= 0 && rows.Count > 0)
        {
            var cells = rows.Select(r => r[timeIndex].Trim()).ToArray();
            if (cells.All(IsIsoWithOffset)) timeFormat = "iso-offset";
            else if (cells.All(c => double.TryParse(c.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out _))) timeFormat = "elapsed-seconds";
            else notes.Add($"Zeitspalte „{preview.Headers[timeIndex]}“ hat weder Sekunden noch ISO-Zeitstempel mit Zeitzone. Bitte selbst wählen.");
        }
        else notes.Add("Keine Zeitspalte erkannt. Bitte selbst wählen.");
        if (timeFormat == "elapsed-seconds") notes.Add("Zeit in Sekunden ab Aufnahmebeginn: Startzeit mit Zeitzone selbst eintragen.");

        // Elapsed seconds share the numeric parser with readings. ISO timestamps do not.
        string? decimalSeparator = null;
        var numberCells = rows.SelectMany(r => r.Where((c, i) => i != timeIndex || timeFormat == "elapsed-seconds")).Select(c => c.Trim()).Where(c => c.Length > 0).ToArray();
        bool commaNumbers = numberCells.Any(c => Regex.IsMatch(c, @"^-?\d+,\d+$"));
        bool pointNumbers = numberCells.Any(c => Regex.IsMatch(c, @"^-?\d+\.\d+$"));
        if (commaNumbers && !pointNumbers && separator != ",") decimalSeparator = ",";
        else if (pointNumbers && !commaNumbers) decimalSeparator = ".";
        else if (!commaNumbers && !pointNumbers) decimalSeparator = separator == "," ? "." : ",";
        else notes.Add("Dezimaltrennzeichen nicht eindeutig. Bitte selbst wählen.");

        var columns = new List<CsvSuggestedColumn>();
        var unmatched = new List<string>();
        var used = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < preview.Headers.Count; i++)
        {
            if (i == timeIndex) continue;
            string header = preview.Headers[i];
            string n = Normal(header);
            string bare = Bare(n);
            // A set value ("Soll") is excluded, except the commanded EGR value, which is an OBD value of its own.
            bool egr = WordMatch(bare, "agr") || WordMatch(bare, "egr");
            string? metric = Excluded.Any(x => WordMatch(bare, x) && !(egr && x is "soll" or "sollwert")) ? null : Match(bare);
            if (metric is null || !used.Add(metric)) { unmatched.Add(header); continue; }
            var pid = ObdMode01.Find(metric)!;
            string? unit = UnitOf(n, metric);
            // Manifold pressure in bar/mbar: the import names these explicitly as absolute values.
            if (metric == "map" && unit is "bar" or "mbar") unit += "-absolute";
            var allowed = ExternalMeasurements.Units(metric);
            if (unit is not null && !allowed.Contains(unit))
            {
                notes.Add($"„{header}“: Einheit {unit} wird nicht umgerechnet, Spalte bleibt frei.");
                used.Remove(metric); unmatched.Add(header); continue;
            }
            columns.Add(new(header, metric, pid.Label, unit ?? pid.Unit, unit is null));
        }
        if (columns.Any(c => c.UnitAssumed))
            notes.Add("Bei " + string.Join(", ", columns.Where(c => c.UnitAssumed).Select(c => c.Label)) + " steht keine Einheit in der Überschrift. Angenommen wurde die übliche Einheit; bitte prüfen.");
        if (columns.Any(c => c.Metric == "map"))
            notes.Add("Saugrohrdruck nur übernehmen, wenn die Spalte den Absolutdruck enthält, nicht den relativen Ladedruck.");
        return new(separator, decimalSeparator, timeIndex >= 0 ? preview.Headers[timeIndex] : null, timeFormat, columns, unmatched, notes);
    }

    private static string Normal(string header) => Regex.Replace(header.Trim().ToLowerInvariant(), @"\s+", " ");

    // Header without bracketed unit and without trailing unit words such as "1/min".
    private static string Bare(string n) =>
        Regex.Replace(Regex.Replace(n, @"[\(\[].*?[\)\]]", " "), @"\s(1/min|u/min|km/h|kpa|°c|°f|g/s|kg/h|mbar|bar|psi|mph|%|v)$", " ").Trim();

    private static string? Match(string bare)
    {
        // Longest matching name wins, so "engine speed" beats "speed" and "bank 2" beats a shorter name.
        return Names.SelectMany(x => x.Words.Select(w => (x.Metric, Word: w)))
            .Where(x => WordMatch(bare, x.Word))
            .OrderByDescending(x => x.Word.Length).Select(x => x.Metric).FirstOrDefault();
    }

    private static bool WordMatch(string text, string word) =>
        word.Length <= 6 ? Regex.IsMatch(text, $@"(^|[^a-z0-9]){Regex.Escape(word)}($|[^a-z0-9])") : text.Contains(word, StringComparison.Ordinal);

    private static string? UnitOf(string n, string metric)
    {
        // Prefer a unit in brackets, else a trailing unit word.
        var bracket = Regex.Match(n, @"[\(\[]([^\)\]]+)[\)\]]");
        string scope = bracket.Success ? bracket.Groups[1].Value.Trim() : n;
        if (bracket.Success && scope == "v") return "V";
        foreach (var (token, unit) in UnitTokens)
        {
            if (token == "rpm" && metric == "rpm" && !bracket.Success) continue; // "Engine RPM" names the value, not a unit
            if (token.StartsWith('(') || token.StartsWith('[')) { if (n.Contains(token, StringComparison.Ordinal)) return unit; continue; }
            if (bracket.Success ? scope == token || scope.Contains(token, StringComparison.Ordinal) && token.Length > 2 : n.EndsWith(" " + token, StringComparison.Ordinal))
                return metric == "rpm" && unit == "1/min" ? "1/min" : unit;
        }
        return null;
    }

    private static bool IsIsoWithOffset(string text)
    {
        try { ExternalMeasurements.ExplicitStart(text); return true; }
        catch (InvalidDataException) { return false; }
    }
}
