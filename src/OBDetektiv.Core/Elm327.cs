using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace OBDetektiv.Core;

public sealed record ElmPort(string Port, string Binding)
{
    public const int Baud = 115200;
    public const string Gd101UsbKey = @"USB\VID_E327&PID_2534";
    public string Label => $"{Port}  ·  GD101  ·  115 200 Baud";

    internal static bool ValidName(string port) => port is { Length: >= 4 and <= 6 } && port.StartsWith("COM", StringComparison.Ordinal)
        && port[3] != '0' && port.AsSpan(3).IndexOfAnyExceptInRange('0', '9') < 0;
    public bool Valid() => ValidName(Port) && Binding is { Length: 64 } && Binding.All(Uri.IsHexDigit);

    public static ElmPort? FromWindows(string instance, string? service, string port, IReadOnlyList<string> mappedDevices)
    {
        if (!instance.StartsWith(Gd101UsbKey + "\\", StringComparison.OrdinalIgnoreCase) ||
            instance.Length <= Gd101UsbKey.Length + 1 ||
            !string.Equals(service, "usbser", StringComparison.OrdinalIgnoreCase) ||
            mappedDevices.Count != 1 || !mappedDevices[0].StartsWith(@"\Device\USBSER", StringComparison.OrdinalIgnoreCase))
            return null;
        // Keep the USB serial out of CLI output while binding the selection to this Windows mapping.
        string key = $"{instance}|{port}|{mappedDevices[0]}";
        var result = new ElmPort(port, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))));
        return result.Valid() ? result : null;
    }

    public static ElmPort RequireSelected(IEnumerable<ElmPort> available, ElmPort selected)
    {
        if (!selected.Valid() || available.SingleOrDefault(x => x.Port == selected.Port) != selected)
            throw new InvalidOperationException("GD101-Zuordnung geändert oder nicht eindeutig. Anschlüsse erneut suchen.");
        return selected;
    }
}

public sealed record ElmReading(string Source, string Port, string State, string? Identity, decimal? Voltage,
    DateTimeOffset? IdentityUtc, DateTimeOffset? VoltageUtc, bool Opened, bool Closed,
    string InitialHex, string IdentityHex, string VoltageHex)
{
    public const string Live = "experimental-elm327";
    public int Baud => ElmPort.Baud;
    public bool Stop => !Closed || State != "within-development-limits";
    public string Advice => Opened && !Closed ? "Stopp · Schließen fehlgeschlagen. Adapter manuell prüfen." : State switch
    {
        "within-development-limits" => "Einzelwert im Prüfbereich. Keine Freigabe für Fahrzeugabfragen.",
        "voltage-out-of-range" => "Stopp · außerhalb von 11,8–15,5 V. Versorgung prüfen.",
        "unexpected-input" => "Unklarer Portinhalt. Kein Befehl gesendet.",
        "identity-timeout" => "Keine Antwort auf ATI. Anschluss und Adaptermodus prüfen.",
        "identity-invalid" => "Keine eindeutige ELM327-Kennung. Keine Spannungsabfrage.",
        "voltage-timeout" => "Keine Antwort auf ATRV. Spannung unbekannt.",
        "voltage-unsupported" => "ATRV wurde nicht erkannt. Spannung unbekannt.",
        "voltage-invalid" => "Ungültige Spannungsantwort. Messung nicht verwertbar.",
        "port-unavailable" => "Port nicht verfügbar. Andere Diagnoseprogramme schließen und Zuordnung prüfen.",
        _ => "Kommunikation unterbrochen. Adapterzustand prüfen."
    };
}

// The link exposes exactly two adapter-local operations. No text or OBD passthrough.
public enum ElmRequest { Identify, ReadVoltage }
public interface IElmLink
{
    void Open();
    void Close();
    long Milliseconds { get; }
    void Wait();
    int ReadAvailableByte();
    void Send(ElmRequest request);
}

public static partial class Elm327
{
    public const int MaxBytes = 256;
    private const int TimeoutMs = 4000;

    [GeneratedRegex(@"\AELM327 [vV][0-9]{1,2}\.[0-9]{1,2}[a-zA-Z]?\z", RegexOptions.CultureInvariant)]
    private static partial Regex IdentityPattern();
    [GeneratedRegex(@"\A([0-9]{1,2}(?:\.[0-9]{1,3})?) *[vV]\z", RegexOptions.CultureInvariant)]
    private static partial Regex VoltagePattern();

    // A reply must have exactly one final prompt, with at most its own command echoed.
    internal static string? Body(List<byte> bytes, string? echo)
    {
        if (bytes.Count >= MaxBytes || bytes.Any(b => b is not (10 or 13 or >= 32 and <= 126))) return null;
        string frame = Encoding.ASCII.GetString(bytes.ToArray()).Trim();
        if (frame.Length == 0 || frame.IndexOf('>') != frame.Length - 1) return null;
        var lines = frame[..^1].Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 2 && echo != null && lines[0].Equals(echo, StringComparison.OrdinalIgnoreCase))
            return lines[1];
        return lines.Length switch { 0 => "", 1 => lines[0], _ => null };
    }

    internal static bool Ready(List<byte> initial)=>initial.Count==0 || Body(initial,null) is "" or "ELM327 v1.3a";

    internal static string? ReadIdentity(List<byte> bytes)
    {
        var reported=Body(bytes,"ATI");
        return reported!=null && IdentityPattern().IsMatch(reported)?reported:null;
    }

    internal static (string State,decimal? Volts) ReadVoltage(List<byte> bytes)
    {
        string? reply=Body(bytes,"ATRV");
        if(reply=="?")return ("voltage-unsupported",null);
        var match=VoltagePattern().Match(reply??"");
        return match.Success ? ParseVoltage(match.Groups[1].Value) : ("voltage-invalid", null);
    }

    internal static (string State,decimal? Volts) ParseVoltage(string number)
    {
        if(!decimal.TryParse(number,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var value) ||
            value > 40m)return ("voltage-invalid",null);
        return (value is >=11.8m and <=15.5m?"within-development-limits":"voltage-out-of-range",value);
    }

    internal static bool Receive(IElmLink link, List<byte> bytes, bool initial = false, int limit = MaxBytes, int quietMs = 400)
    {
        long start = link.Milliseconds, last = start;
        bool prompt = false;
        while (link.Milliseconds - start < TimeoutMs && bytes.Count < limit)
        {
            int value = link.ReadAvailableByte();
            if (value >= 0)
            {
                bytes.Add(checked((byte)value));
                prompt |= value == '>';
                last = link.Milliseconds;
            }
            else if ((initial ? link.Milliseconds - start >= 1800 : prompt) && link.Milliseconds - last >= quietMs)
                return true;
            else link.Wait();
        }
        return false;
    }

    public static ElmReading Probe(IElmLink link, ElmPort selected)
    {
        if (!selected.Valid()) throw new ArgumentException("Ungültige COM-Zuordnung.");
        return Run(link, selected.Port, false);
    }

    internal static ElmReading Run(IElmLink link, string port, bool simulation, Action? afterVoltage=null)
    {
        List<byte> initial = [], id = [], volts = [];
        bool opened = false, closed = false;
        string? identity = null;
        decimal? voltage = null;
        DateTimeOffset? identityUtc = null, voltageUtc = null;
        string state;
        try
        {
            link.Open();
            opened = true;
            state = Read();
            if(state=="within-development-limits")afterVoltage?.Invoke();
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException or InvalidOperationException)
        {
            state = opened ? "communication-error" : "port-unavailable";
        }
        finally
        {
            if (opened)
            {
                try { link.Close(); closed = true; }
                catch (Exception ex) when (ex is IOException or TimeoutException or InvalidOperationException or UnauthorizedAccessException)
                { closed = false; }
            }
        }
        return new(simulation ? "simulation" : ElmReading.Live, port, state, identity, voltage, identityUtc, voltageUtc,
            opened, closed, Convert.ToHexString(initial.ToArray()), Convert.ToHexString(id.ToArray()), Convert.ToHexString(volts.ToArray()));

        string Read()
        {
            if (!Receive(link, initial, true) || !Ready(initial))
                return "unexpected-input";
            link.Send(ElmRequest.Identify);
            if (!Receive(link, id)) return id.Count == 0 ? "identity-timeout" : "identity-invalid";
            identity = ReadIdentity(id);
            if (identity == null) return "identity-invalid";
            if (!simulation) identityUtc = DateTimeOffset.UtcNow;

            link.Send(ElmRequest.ReadVoltage);
            if (!Receive(link, volts)) return volts.Count == 0 ? "voltage-timeout" : "voltage-invalid";
            var decoded=ReadVoltage(volts);
            voltage=decoded.Volts;
            if (!simulation && voltage!=null) voltageUtc = DateTimeOffset.UtcNow;
            return decoded.State;
        }
    }
}
