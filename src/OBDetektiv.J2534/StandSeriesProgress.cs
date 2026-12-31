using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using OBDetektiv.Core;

namespace OBDetektiv.J2534;

public sealed partial record StandSeries
{
    // Keep original observations in memory, never file paths, derived diagnoses or live permissions.
    private StandSession[] Inputs { get; init; } = [];

    [JsonIgnore]
    public string? GuideBasis
    {
        get
        {
            if (Inputs.Length == 0 || Pair?.B == null || Guide == null) return null;
            var revisions = Starts.Select(s => s.Revision).Order(StringComparer.Ordinal);
            string key = $"autodiag.stand-guide.v1/{Pair.A.Revision}/{Pair.B.Revision}/{string.Join('/', revisions)}";
            return Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(key)));
        }
    }

    public string AnswerLog() => string.Join(',', Guide?.Answers.Select(a =>
        $"{(a.Prioritized ? "*" : "")}{a.Step.Id}={a.Value}") ?? []);

    public StandSeries ReplayAnswers(string answers) => ReplayAnswers(answers, stored: false);

    private StandSeries ReplayAnswers(string answers, bool stored)
    {
        if (answers.Length > 256) throw new InvalidDataException("Zu viele Antworten für eine Gegenprobe.");
        var series = this;
        foreach (var answer in answers.Split(','))
        {
            if (answer.Split('=') is not [var step, var value])
                throw new InvalidDataException("Antwort als Schritt=yes, Schritt=no oder Schritt=unknown angeben.");
            if (!stored || !step.StartsWith('*'))
            {
                series = series.Answer(step, value);
                continue;
            }
            // Reproduce only the tie-break at this step. Earlier guides can since have changed.
            string id = step[1..];
            string cause = id.StartsWith("repeat-", StringComparison.Ordinal) ? id[7..] : id;
            var guide = series.Guide!;
            var selected = GraGuide.Build(series.Pair?.Signals, guide.Answers, preferred: cause).Next;
            if (selected == null || selected.Id != id || guide.Next?.Id == id ||
                value is not ("yes" or "no" or "unknown") ||
                series.Pair?.Signals != null && guide.Answers.FirstOrDefault()?.Value != "yes")
                throw new InvalidDataException("Ungültige vorgezogene Prüffrage.");
            series = series.RecordAnswer(selected, value, prioritized: true);
        }
        return series;
    }

    public byte[] GuideSnapshot()
    {
        if (GuideBasis == null) throw new InvalidDataException("Keine profilgebundene Gegenprobe.");
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartArray();
            foreach (var input in Inputs)
            {
                var bytes = StandSessions.Encode(input);
                if (bytes.Length > StandSessions.MaxBytes) throw new InvalidDataException("Standprotokoll zu groß.");
                json.WriteRawValue(bytes);
            }
            json.WriteEndArray();
        }
        return buffer.ToArray();
    }

    public static StandSeries ResumeGuide(string profileId, string basis, byte[] snapshot, string answers)
    {
        if (snapshot.Length is 0 or > 50 * 1024 * 1024) throw new InvalidDataException("Ungültige Größe des Prüfverlaufs.");
        try
        {
            using var json = JsonDocument.Parse(snapshot, new() { MaxDepth = 16 });
            var array = json.RootElement;
            if (array.ValueKind != JsonValueKind.Array) throw new InvalidDataException("Standprotokolle fehlen.");
            CheckCount(array.GetArrayLength());
            var series = Review(array.EnumerateArray().Select(e => StandSessions.Parse(Encoding.UTF8.GetBytes(e.GetRawText()))).ToArray());
            if (series.VehicleProfileId != profileId || series.GuideBasis == null || series.GuideBasis != basis)
                throw new InvalidDataException("Fahrzeugprofil oder Prüfgrundlage stimmt nicht mit dem Verlauf überein.");
            return answers.Length == 0 ? series : series.ReplayAnswers(answers, stored: true);
        }
        catch (JsonException ex) { throw new InvalidDataException("Ungültige gespeicherte Standprotokolle.", ex); }
    }
}
