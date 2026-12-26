namespace OBDetektiv.Core;

[Flags]
internal enum FaultLists { None = 0, Confirmed = 1, Pending = 2, Permanent = 4, All = Confirmed | Pending | Permanent }

// Keep the full set of lists for comparisons, even when the UI shows just one mark.
internal sealed class FaultObservation
{
    private readonly Dictionary<string, FaultLists> _codes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FaultLists> _required;
    internal FaultLists Read { get; }
    internal IEnumerable<string> Codes => _codes.Keys;
    internal FaultLists ListsFor(string code) => _codes.GetValueOrDefault(code);
    internal bool Covers(FaultLists lists) => lists != FaultLists.None && (Read & lists) == lists;

    // A negative comparison needs coverage of every list that actually reported that code in this series.
    internal static FaultObservation[] Index(IEnumerable<FaultReading> readings)
    {
        var required = new Dictionary<string, FaultLists>(StringComparer.Ordinal);
        return readings.Select(r => new FaultObservation(r, required)).ToArray();
    }

    private FaultObservation(FaultReading reading, Dictionary<string, FaultLists> required)
    {
        _required = required;
        foreach (var set in reading.Sets.Where(s => s.Read))
        {
            var list = set.Kind switch
            {
                "confirmed" => FaultLists.Confirmed,
                "pending" => FaultLists.Pending,
                "permanent" => FaultLists.Permanent,
                _ => throw new InvalidDataException("Unbekannte Fehlercodeliste.")
            };
            Read |= list;
            foreach (var code in set.Codes)
            {
                _codes[code] = ListsFor(code) | list;
                required[code] = required.GetValueOrDefault(code) | list;
            }
        }
    }

    internal string? Mark(string code)
    {
        var lists = ListsFor(code);
        if ((lists & FaultLists.Permanent) != 0) return "permanent";
        if ((lists & FaultLists.Confirmed) != 0) return "confirmed";
        if ((lists & FaultLists.Pending) != 0) return "pending";
        return Covers(_required.GetValueOrDefault(code)) ? "" : null;
    }
}
