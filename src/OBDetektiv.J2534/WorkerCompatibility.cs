using System.Text.Json;
using System.Diagnostics;
using System.Reflection;
using OBDetektiv.Core;
namespace OBDetektiv.J2534;

public sealed record WorkerStartup(string Architecture,string Mode,string State,long ElapsedMs,string Detail)
{
    public string Schema=>"autodiag.worker-startup.v1";
    public string Source=>"offline-worker-status";
    public int TimeoutSeconds=>WorkerCompatibility.StatusTimeoutSeconds;
    public bool Compatible=>State=="compatible";
    public string Summary=>$"{Mode} · {Architecture} · {ElapsedMs} ms · {Detail}";
    public string Limit=>"Nur lokaler Programmstatus. Keine Prüfung von Adapter, Treiber-ABI, Spannung oder Fahrzeug.";
}

public sealed class WorkerStatusException(WorkerStartup result):IOException(result.Summary)
{
    public WorkerStartup Result=>result;
}

public static class WorkerCompatibility
{
    // Status handshake checks compatibility, not authenticity or the actual vendor ABI.
    public static void Validate(string json, string expectedArchitecture, bool requireElm = false, bool requireEcuBinding = false, bool requireElmFaults=false, bool requireGatewayLab=false, bool requireElmLive=false, bool requireElmData=false, bool requireElmLiveExtended=false)
    {
        if (expectedArchitecture is not ("x86" or "x64" or "arm64"))
            throw new InvalidDataException("Unbekannte Worker-Architektur.");
        if (json.Length > 16384) throw new InvalidDataException("Worker-Status zu groß.");
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != root.EnumerateObject().Count())
                throw new InvalidDataException("Mehrdeutiger Worker-Status.");
            if (requireGatewayLab && (!root.TryGetProperty("gatewayLab",out var lab) || lab.GetString()!=GatewayRehearsal.Schema))
                throw new InvalidDataException("Worker ohne passende Gateway-Simulation.");
            if (requireElmFaults && (!root.TryGetProperty("elmMode03",out var faults) || faults.ValueKind!=JsonValueKind.True))
                throw new InvalidDataException("Worker ohne ELM-Fehlerspeicher. Aktuelles Windows-Paket vollständig entpacken.");
            if (requireElmLive && (!root.TryGetProperty("elmLive",out var live) || live.ValueKind!=JsonValueKind.True))
                throw new InvalidDataException("Worker ohne ELM-Live-Messwerte. Aktuelles Windows-Paket vollständig entpacken.");
            if (requireElmData && (!root.TryGetProperty("elmData",out var data) || data.ValueKind!=JsonValueKind.True))
                throw new InvalidDataException("Worker ohne ELM-Fahrzeugdaten. Aktuelles Windows-Paket vollständig entpacken.");
            if (requireElmLiveExtended && (!root.TryGetProperty("elmLiveExtended",out var ext) || ext.ValueKind!=JsonValueKind.True))
                throw new InvalidDataException("Worker ohne erweiterte Live-Werte. Aktuelles Windows-Paket vollständig entpacken.");
            if ((requireElm || requireElmFaults || requireElmLive || requireElmData || requireElmLiveExtended) && (!root.TryGetProperty("elm327",out var elm) || elm.ValueKind != JsonValueKind.True))
                throw new InvalidDataException("Dieser Worker unterstützt ELM327 noch nicht. Bitte das aktuelle Windows-Paket verwenden.");
            if (requireEcuBinding && (!root.TryGetProperty("pinnedEcu",out var pinned) || pinned.ValueKind != JsonValueKind.True))
                throw new InvalidDataException("Worker ohne DLL-Bindung für Fahrzeugabfragen. Aktuelles Windows-Paket verwenden.");
            if (requireEcuBinding && (!root.TryGetProperty("hardwareProbe",out var probe) || probe.ValueKind != JsonValueKind.True))
                throw new InvalidDataException("Worker ohne J2534-Adapterprobe. Aktuelles Windows-Paket verwenden.");
            if (root.GetProperty("version").GetString() != AppVersion.Value ||
                !string.Equals(root.GetProperty("architecture").GetString(), expectedArchitecture, StringComparison.OrdinalIgnoreCase) ||
                root.GetProperty("nativeMessageSize").GetInt32() != 4152 ||
                root.GetProperty("mode").GetString() != "read-only-development")
                throw new InvalidDataException("Worker-Version, Architektur, Nachrichtenlayout oder Betriebsmodus passt nicht. Worker neu veröffentlichen.");
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or OverflowException)
        {
            throw new InvalidDataException("Ungültiger Worker-Status.", ex);
        }
    }
    public static async Task CheckAsync(string path, string architecture,CancellationToken cancel=default, bool requireElm = false, bool requireEcuBinding = false, bool requireElmFaults=false, bool requireElmLive=false, bool requireElmData=false, bool requireElmLiveExtended=false)
    {
        var result=await InspectAsync(path,architecture,cancel,requireElm,requireEcuBinding,requireElmFaults,requireElmLive:requireElmLive,requireElmData:requireElmData,requireElmLiveExtended:requireElmLiveExtended);
        if(!result.Compatible)throw new WorkerStatusException(result);
    }

    public const int StatusTimeoutSeconds=10;

    // Both the optional offline test and the live precondition start a fresh status process.
    // Never use a successful offline check as permission or as a cached handshake.
    public static async Task<WorkerStartup> InspectAsync(string path,string architecture,CancellationToken cancel,
        bool requireElm=false,bool requireEcuBinding=false,bool requireElmFaults=false,bool requireGatewayLab=false,bool requireElmLive=false,bool requireElmData=false,bool requireElmLiveExtended=false)
    {
        cancel.ThrowIfCancellationRequested();
        var watch=Stopwatch.StartNew();
        WorkerStartup Report(string state,string detail)=>new(architecture,requireElm?"ELM327":"J2534",state,watch.ElapsedMilliseconds,detail);
        if(!File.Exists(path))return Report("missing","Worker fehlt. Vollständiges Windows-Paket entpacken.");
        try
        {
            // A framework-dependent CLI may be running under dotnet. Only its own entry assembly is allowed.
            string[] args=Path.GetFileNameWithoutExtension(path).Equals("dotnet",StringComparison.OrdinalIgnoreCase)
                && path==Environment.ProcessPath ? [Assembly.GetEntryAssembly()!.Location,"status"] : ["status"];
            var result=await ProbeWorker.RunAsync(path,args,TimeSpan.FromSeconds(StatusTimeoutSeconds),cancel);
            cancel.ThrowIfCancellationRequested();
            if(result.ExitCode!=0)return Report("exit-error",$"Statusprozess mit Exitcode {result.ExitCode}. Paket und Laufzeit prüfen.");
            Validate(result.Output,architecture,requireElm,requireEcuBinding,requireElmFaults,requireGatewayLab,requireElmLive,requireElmData,requireElmLiveExtended);
            return Report("compatible","Worker-Status passt. Keine Hardwarefreigabe.");
        }
        catch(WorkerTerminationException){throw;}
        catch(TimeoutException)
        {
            return Report("timeout",$"Zeitlimit von {StatusTimeoutSeconds} s bei der Statusabfrage. Keine Adapterprobe gestartet. Systemlast und Paket prüfen.");
        }
        catch(InvalidDataException ex){return Report("incompatible",ex.Message);}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return Report("start-error","Worker konnte nicht ausgeführt werden. Pfad, Berechtigungen und entpacktes Paket prüfen.");
        }
    }
}
