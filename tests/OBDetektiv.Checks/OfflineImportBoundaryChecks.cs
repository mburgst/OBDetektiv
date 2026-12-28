using OBDetektiv.Core;

internal static class OfflineImportBoundaryChecks
{
    internal static void Verify(string root, Action<bool, string> check)
    {
        OfflineSequenceChecks.Verify(check);
        OfflineArchiveChecks.Verify(root, check);
        OfflineMeasurementEdges.Verify(root, check);
        OfflineModuleEdges.Verify(root, check);
        OfflineRecordingEdges.Verify(root, check);
        OfflineSignalEdges.Verify(check);
        OfflineReportEdges.Verify(check);
        OfflineMotionEdges.Verify(check);
        OfflineOutputLimits.Verify(root, check);
        OfflineDriverPolicyChecks.Verify(root, check);
        GraLabRejectionChecks.Verify(check);
        ElmLabRejectionChecks.Verify(check);
        BackupConstraintChecks.Verify(root, check);
        StandLabRejectionChecks.Verify(check);
        OfflineContractChecks.Verify(root, check);
        OfflineSeriesChecks.Verify(check);
        OfflineBitmapChecks.Verify(check);
        OfflineReportChecks.Verify(root, check);
        OfflineRevisionChecks.Verify(check);
        OfflineTransportChecks.Verify(root, check);
        ProbePeFixture.VerifyTables(Path.Combine(root, "export-metadata.bin"), check);

        void Invalid(Action load, string what)
        {
            try { load(); check(false, $"Accepted {what}"); }
            catch (InvalidDataException) { check(true, $"Refused {what}"); }
        }

        void InvalidChoice(Action load, string what)
        {
            try { load(); check(false, $"Accepted {what}"); }
            catch (ArgumentException) { check(true, $"Refused {what}"); }
        }

        const UdsReadOperation part = UdsReadOperation.PartNumber;
        foreach (var (nrc, reason) in new (byte, string)[]
        {
            (0x11, "Service"), (0x12, "Subfunktion"), (0x21, "keine Wiederholung"),
            (0x22, "Bedingungen"), (0x31, "Bereichs"), (0x33, "Zugriff verweigert"), (0xEF, "0xEF")
        })
        {
            var negative = UdsRead.Offline(part, $"7F22{nrc:X2}");
            check(negative.Reply.Kind == UdsReplyKind.Negative && negative.Reply.NegativeCode == nrc &&
                negative.Reply.Detail.Contains(reason) && negative.Identity == null && negative.Faults == null,
                $"Negative reply {nrc:X2} preserves the reason without inventing evidence");
        }
        check(UdsRead.Classify(part, []).Kind == UdsReplyKind.Invalid &&
            UdsRead.Classify(part, new byte[4095]).Kind == UdsReplyKind.Unrelated &&
            UdsRead.Classify(part, new byte[4096]).Kind == UdsReplyKind.Invalid &&
            UdsRead.Classify(part, [0x7F, 0x22]).Kind == UdsReplyKind.Invalid &&
            UdsRead.Classify(part, [0x7F, 0x19, 0x31]).Kind == UdsReplyKind.Unrelated,
            "Incomplete, oversized and unrelated replies stay distinct");
        Invalid(() => UdsRead.Offline(part, new string('0', 16001)), "oversized offline response");
        InvalidChoice(() => UdsRead.Request((UdsReadOperation)99), "unknown UDS operation");
        InvalidChoice(() => UdsRead.ParseOperation("unknown"), "unknown UDS operation name");
        InvalidChoice(() => UdsRead.Demo((UdsReadOperation)99, "positive"), "unspecified UDS demonstration");
        InvalidChoice(() => UdsRead.Demo(UdsReadOperation.PartNumber, "unknown"), "unknown UDS scenario");
        InvalidChoice(() => ElmFaults.Command((ElmFaultStep)99), "unlisted ELM step");
        InvalidChoice(() => ObdFaults.ParseMode([], 0), "unlisted OBD fault mode");
        InvalidChoice(() => Gd101IdentityLab.Sample("unknown"), "unlisted identity address");
        InvalidChoice(() => Gd101IdentityLab.Sample("19", "unknown"), "unlisted identity scenario");
        InvalidChoice(() => ElmBatteryLab.Run("unknown"), "unknown battery example");
        Invalid(() => VisitSnapshot.OriginText((VisitOrigin)99), "undefined visit origin");
        Invalid(() => ObdFaults.HistorySource(ObdFaults.Parse([0x43, 0], "simulation", "7E8")),
            "a synthetic positive-empty list as experimental history");
        Invalid(() => FaultObservation.Index([new(DateTimeOffset.UnixEpoch, true, [new("unknown", true, [])])]),
            "unknown fault list marked as read");
        foreach (var id in new[] { "other", Guid.Empty.ToString("N"), new string('A', 32) })
            Invalid(() => ModuleHistory.ReviewForLocalProfile(id, []), "noncanonical local profile");

        foreach (var scenario in new[] { "no-route", "kwp", "wrong-id", "silent", "supply", "negative", "close" })
        {
            var observation = Gd101IdentityLab.Run("19", scenario);
            check(!observation.Complete && !observation.LiveAllowed && observation.Limit.Contains("Offline"),
                $"Incomplete identity example {scenario} never authorizes a live query");
        }

        var tp = Path.Combine(root, "independent-tp.json");
        File.WriteAllText(tp, ReportJson.Serialize(Gd101Tp20Lab.Sample("19")));
        var report = Gd101Tp20.Load(tp);
        check(report is { Complete: true, Source: "simulation", LiveAllowed: false,
            Schema: "autodiag.gd101-tp20-report.v1" } && report.Limit.Contains("Offline"),
            "A complete TP trace loaded from disk never confirms a vehicle identity");
        File.WriteAllText(tp, ReportJson.Serialize(new Tp20GatewayCapture(Tp20GatewayObservation.Schema,
            "manual-unverified", "lab", DateTimeOffset.UnixEpoch, "offline example", "7F1A78")));
        check(Tp20GatewayObservation.Load(tp) is { Source: "manual-unverified", State: "pending",
            LiveAllowed: false, Pairs.Length: 0 }, "A pending gateway observation from disk cannot identify a module");
        Invalid(() => Gd101Tp20.Load(tp), "gateway record as a complete TP dialogue");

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
