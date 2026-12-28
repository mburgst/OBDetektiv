namespace OBDetektiv.Core;

public enum MeasurementControlTrigger { Historical, Inconsistent }

// Focus the existing acquisition on the weak evidence. The full set of required channels still applies.
public sealed record MeasurementControl(MeasurementControlTrigger Trigger, IReadOnlyList<string> ChannelIds,
    string Reason, string Instruction)
{
    internal static MeasurementControl? For(ManeuverCapturePlan plan, MeasurementObservation observation)
    {
        bool old = observation.Recency == MeasurementRecency.Historical;
        if (!old && observation.Reliability != MeasurementReliability.Inconsistent) return null;

        var trigger = old ? MeasurementControlTrigger.Historical : MeasurementControlTrigger.Inconsistent;
        string reason = old
            ? $"Der letzte vollständige Beleg ist {observation.AgeDays} Tage alt."
            : $"In den letzten {MeasurementObservation.WindowDays} Tagen gab es neben gültigen Werten auch Lücken.";

        if (observation.Source == CountercheckSource.Pressure)
            return new(trigger, ["map", "baro"], reason,
                $"Prüfe ein aktuelles Paar aus {plan.FirstLabel} und {plan.SecondLabel} ({plan.Unit}) " +
                "bei 0 km/h und 0 1/min. Beide Antwortzeiten müssen dokumentiert und identisch sein.");

        var focus = plan.Channels.Where(c => old || observation.IncompleteChannels.Contains(c.Id)).ToArray();
        string values = string.Join(", ", focus.Select(c => $"{c.Label} ({c.Unit})"));
        string instruction = old
            ? $"Prüfe diese Werte zusammen in einer separaten aktuellen Aufnahme · {values}."
            : $"Prüfe in einer separaten aktuellen Aufnahme besonders {values}. Werte alle benötigten Kanäle gemeinsam aus.";
        return new(trigger, focus.Select(c => c.Id).ToArray(), reason, instruction);
    }
}
