using OBDetektiv.Core;

internal static class OfflineImportBoundaryChecks
{
    internal static void Verify(string root, Action<bool, string> check)
    {
        ProbePeFixture.VerifyTables(Path.Combine(root, "export-metadata.bin"), check);

        void Invalid(Action load, string what)
        {
            try { load(); check(false, $"Accepted {what}"); }
            catch (InvalidDataException) { check(true, $"Refused {what}"); }
        }

        string path = Path.Combine(root, "independent-uds.json");
        var trace = new TraceDocument("autodiag.uds-trace.v1", "part", [new(4000, "7F 22 31")]);
        void Save(TraceDocument input) => File.WriteAllText(path, ReportJson.Serialize(input));
        Save(trace);
        check(OfflineUdsTrace.Load(path) is { Source: "offline-unverified", Outcome: "negative", Events.Count: 1 },
            "A trace at the time limit preserves the negative response");
        Save(trace with { Replies = [new(4001, "7F 22 31")] });
        check(OfflineUdsTrace.Load(path) is { Outcome: "deadline-exceeded", Final: null, Events.Count: 0 },
            "A later response cannot turn a timed-out trace into a diagnosis");
        Save(trace with { Schema = "other" });
        Invalid(() => OfflineUdsTrace.Load(path), "unknown trace schema");
        File.WriteAllText(path, "null");
        Invalid(() => OfflineUdsTrace.Load(path), "empty trace document");
        File.WriteAllBytes(path, new byte[600001]);
        Invalid(() => OfflineUdsTrace.Load(path), "trace exceeding the byte limit");
        foreach (var replies in new TimedReply[][]
        {
            [null!], [new(1, null!)], [new(-1, "00")], [new(2, "00"), new(1, "00")],
            [new(3, new string('0', 8193))], Enumerable.Repeat(new TimedReply(1, "00"), 65).ToArray()
        })
        {
            Save(trace with { Replies = replies });
            Invalid(() => OfflineUdsTrace.Load(path), "malformed offline reply list");
        }

        string inventory = Path.Combine(root, "inventory.json");
        File.WriteAllBytes(inventory, [0xC0, 0xAF]);
        Invalid(() => ModuleInventory.Load(inventory), "invalid UTF-8 in inventory");
        Invalid(() => ModuleInventory.Parse(null!), "absent inventory");
        Invalid(() => ModuleInventory.Parse(new string('ü', ModuleInventory.MaxBytes / 2 + 1)), "oversized UTF-8 inventory");
        Invalid(() => ModuleInventory.Parse("{"), "malformed inventory JSON");
        File.WriteAllText(inventory, ReportJson.Serialize(ModuleInventory.DemoCapture()), new System.Text.UTF8Encoding(true));
        check(ModuleInventory.Load(inventory).Source == "simulation", "An optional UTF-8 BOM preserves inventory provenance");

        var reference = ReferenceScans.Demo(false) with
        {
            Modules = [
                new("19", "not-tested", "reported-present"),
                new("09", "not-tested", "reported-absent"),
                new("01", "responded", "reported-absent", "DEMO-A", "0001", "uds"),
                new("17", "responded", "unknown", "DEMO-B", "0002", "unknown")
            ]
        };
        var battery = ReferenceScanPlan.Build(reference, "battery");
        check(battery.Items.Where(i => i.InFocus).Select(i => i.State).SequenceEqual(
                ["reported-present-unchecked", "reported-absent", "contradiction", "reference-response"]) &&
            battery.Focus[0].Contains(battery.Items[0].Reason) && battery.Focus[1].Contains(battery.Items[1].Reason) &&
            battery.Focus[2].Contains(battery.Items[2].Reason) && battery.Focus[3].Contains("lückenhaft"),
            "A battery plan distinguishes untested, absent, contradictory and incomplete records");
        var general = ReferenceScanPlan.Build(ReferenceScans.Demo(true), "general");
        check(general.Focus.Length == 10 && general.Focus.Any(x => x.Contains("unbeantwortet")) &&
            general.Focus.Any(x => x.Contains("abgelehnt")) && general.Focus.Any(x => x.Contains("unbekannt")),
            "The general plan separates a negative response from absent evidence");
        Invalid(() => ReferenceScanPlan.Build(reference, "future"), "unrecognized diagnostic topic");
        check(Demo.Modules.Count == 4 && Demo.Modules.Select(m => m.Address).Distinct().Count() == 4 &&
            Demo.Modules.All(m => m.Status == "Simuliert"), "Example modules retain the simulation label");
    }
}
