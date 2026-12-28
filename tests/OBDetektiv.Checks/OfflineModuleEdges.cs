using OBDetektiv.Core;

internal static class OfflineModuleEdges
{
    internal static void Verify(string root, Action<bool, string> check)
    {
        void Invalid(Action read, string reason)
        {
            try { read(); }
            catch (InvalidDataException) { check(true, reason); return; }
            check(false, "Unexpected acceptance: " + reason);
        }

        var sample = Gd101IdentityLab.Sample("19");
        Invalid(() => Gd101Identity.Parse("[]"), "An array cannot identify an ECU");
        foreach (var (body, state) in new[] { ("\r\n  ", "incomplete"), (">\n", "invalid-frame"),
            (sample.ResponseId + " 03 62 F1 87\r\n>", "invalid"),
            (sample.ResponseId + " 04 62 F1 87 41\r\n>", "observed") })
        {
            var steps = sample.Exchanges.ToArray();
            steps[12] = steps[12] with { Reply = body };
            var read = Gd101Identity.Review(sample with { Exchanges = steps });
            check(read.State == state, $"Synthetic identity prompt expected {state}, got {read.State}");
        }
        var channel = Gd101Tp20Lab.Sample("03");
        check(Tp20Observation.Inspect(channel with { Frames = [] }).State == "missing-setup",
            "A capture without frames does not imply a request or a response");
        var refusal = channel.Frames.ToArray();
        refusal[6] = refusal[6] with { Hex = "20 00 03 7F 1A" };
        refusal[7] = refusal[7] with { Hex = "11 11" };
        check(Tp20Observation.Inspect(channel with { Frames = refusal }) is { State: "negative", PartCandidate: null },
            "A complete negative reply cannot provide a part number");
        foreach (int i in new[] { 9, 10 })
        {
            var frames = channel.Frames.ToArray();
            frames[i] = frames[i] with { Hex = "A8 00" };
            check(Gd101Tp20.Review(channel with { Frames = frames }) is
                { State: "disconnect-failed", Complete: false, LiveAllowed: false },
                "Disconnect must be an exact single byte at either end");
        }

        var fault = GraModuleFaults.Demo();
        GraModuleResult Read(ReferenceModule module, string kind) => GraModuleFaults.Review(fault with {
            Reference = fault.Reference with { Modules = [module] }, Faults = [new("03", kind)] }).Modules[0];
        var negative = new ReferenceModule("03", "negative", "reported-present");
        foreach (string state in new[] { "negative", "unsupported" })
            check(Read(negative, state) is { Codes: null } result && result.Outcome == state,
                "Negative response cannot turn into a code list for " + state);
        foreach (string installation in new[] { "unknown", "reported-present" })
            Invalid(() => Read(new("03", "not-tested", installation), "timeout"),
                "No timeout can be assigned to an untested module");
        Invalid(() => Read(negative with { Reachability = "no-response" }, "reported-empty"),
            "A silent module cannot confirm an empty list");

        var first = ReferenceScans.Demo(false) with { Source = "manual-unverified", Modules =
            [new("03", "responded", "reported-present", "TEST", "0001", "unknown"),
             new("01", "responded", "reported-present", "FIXTURE", "0001")] };
        var second = first with { ToolVersion = "v2", CapturedAt = first.CapturedAt.AddHours(1),
            Modules = [new("03", "responded", "reported-present", "TEST", "0002", "uds")] };
        var history = ModuleHistory.Review([first, second]);
        check(history.Source == "offline-unverified" && history.Modules.Count(m => m.IdentityIncompleteCaptures > 0) == 2 &&
            ModuleHistory.Summary(history).Contains("Werkzeugversion geändert"),
            "Unknown and absent protocols both limit identity even across tool versions");
        check(ReferenceScanPlan.Build(second, "coolant").Items.Where(i => i.InFocus).Select(i => i.Address)
            .SequenceEqual(["19", "01", "08", "17"]), "Coolant reference focus stays separate from cruise");

        var inventory = ModuleInventory.DemoCapture();
        var present = ModuleInventory.Review(inventory with { Modules = [new("02", "reported-present", "unknown", "not-tested")] });
        check(present.Modules.Single(m => m.Address == "02").NextCheck.StartsWith("Teilenummer"), "Listed module still needs an identity");
        var engine = inventory.Modules[0];
        var review = ModuleInventory.Review(inventory with { Modules =
            [engine, new("03", "reported-present", "unknown", "negative")] });
        check(review.Modules.Any(m => m.IdentityLabel == "Identitätsantwort" && m.GatewayLabel == "Als verbaut gemeldet") &&
            review.Modules.Any(m => m.IdentityLabel == "Abgelehnt" && m.NextCheck.Contains("Unterstützung")),
            "An identified and a rejecting module keep distinct labels");
        Invalid(() => ModuleInventory.Review(inventory with { Modules = [engine with { PartReply = new string('A', 1025) }] }),
            "Too long identity input is rejected before decoding");

        var report = ObdFaults.ParseHex("43010562") with { Responder = "7E8" };
        foreach (var bad in new[] { report with { Responder = "7E9" }, report with { Raw = null! }, report with { Codes = null! } })
            Invalid(() => ObdFaults.HistorySource(bad), "History needs the original complete matching engine response");
        var description = LocalData.Describe([new("A", "a", 0, 0, false), new("B", "b", -1, 200, true),
            new("C", "c", 2, 1024, true)]);
        check(description.Contains("A: leer") && description.Contains("B: Datei beschädigt") &&
            description.Contains("C: 2 Einträge"), "Separate missing, damaged and readable local histories");
        var zip = Path.Combine(root, "bad-format.txt");
        try { LocalData.Export(zip, root, zip); check(false, "Non-ZIP destination accepted"); }
        catch (ArgumentException) { check(!File.Exists(zip), "Reject a misleading archive extension"); }
        // Validate names only, without opening files or accessing shares.
        Invalid(() => OfflineEvidenceFiles.JsonPath(@"\\localhost\fixture\review.json"), "Refuse a share path");
        Invalid(() => OfflineEvidenceFiles.JsonPath("//localhost/fixture/review.json"), "Refuse a share before path normalization");
        if (OperatingSystem.IsWindows())
        {
            Invalid(() => OfflineEvidenceFiles.JsonPath(@"\/localhost/fixture/review.json"),
                "Refuse a share with a mixed Windows prefix after normalization");
            Invalid(() => OfflineEvidenceFiles.JsonPath(@"/\localhost/fixture/review.json"),
                "Refuse a share with a mixed forward prefix after normalization");
        }
        Invalid(() => OfflineEvidenceFiles.JsonPath(Path.Combine(root, "data:review.json")), "Refuse a named data stream");
        var local = Path.Combine(root, "review.JSON");
        check(OfflineEvidenceFiles.JsonPath(local) == Path.GetFullPath(local), "Accept a local evidence file with its native root");
    }
}
