using OBDetektiv.Core;

internal static class OfflineIdentityContractChecks
{
    internal static void Run(Action<bool, string> check)
    {
        static bool Rejects<T>(Action action) where T : Exception
        {
            try { action(); return false; }
            catch (T) { return true; }
        }

        string full = new('X', 80);
        check(UdsEvidence.ExactIdentity("X") == "X" && UdsEvidence.ExactIdentity(full) == full &&
            new string?[] { null, "", " X", "X ", " ", full + "X" }.All(s => UdsEvidence.ExactIdentity(s) == null),
            "Identitätsvergleich kürzt weder Leerzeichen noch überlange Felder");
        check(Gd101Identity.CompletePrompt("OK>") && !Gd101Identity.CompletePrompt("") &&
            !Gd101Identity.CompletePrompt("OK") && !Gd101Identity.CompletePrompt("OK>>") &&
            !Gd101Identity.CompletePrompt(">OK"), "Genau ein Abschlusszeichen am Ende der Transkriptantwort");
        check(Rejects<InvalidOperationException>(() => Gd101Identity.AdapterCommand((ElmRequest)99)) &&
            Rejects<ArgumentOutOfRangeException>(() => GraDirectRead.Label((UdsReadOperation)99)) &&
            Rejects<ArgumentOutOfRangeException>(() => GraDirectRead.Label(UdsReadOperation.SoftwareNumber)),
            "Transkript und GRA-Lesefolge lehnen nicht vorgesehene Schritte ab");
        check(GraRecording.Rejection(new(UdsReplyKind.Invalid, "", "")) == "invalid" &&
            GraRecording.Rejection(new((UdsReplyKind)99, "", "")) == "invalid",
            "Unbekannte Ablehnung wird als ungültig eingeordnet");

        var module = new ReferencePlanItem("03", "ABS", "reference-response", "", "", true);
        var gateway = module with { Address = "19", Module = "Gateway" };
        var identity = new ReferenceIdentity("reported-complete", "SIM", "01", "uds");
        check(!GraDirectRead.GatewayReady(gateway) && GraDirectRead.GatewayReady(gateway with { Identity = identity }) &&
            !GraDirectRead.GatewayReady(gateway with { Identity = identity, State = "unknown" }) &&
            GraDirectRead.UdsIdentity(module) == null && GraDirectRead.UdsIdentity(module with { Identity = identity }) == identity,
            "Eine gemeldete Antwort allein belegt weder Gateway-Identität noch Zielprotokoll");
        check(Rejects<InvalidDataException>(() => GraModuleFaults.Evaluate(module,
            new("03", "uds-1902ff", Replies: []), "simulation")), "Ohne Protokollbindung kein UDS-Fehlerbefund");

        var invalid = OfflineUdsTrace.Evaluate(UdsReadOperation.PartNumber, new ScriptedReadTransport([new(1, "ZZ")]));
        check(invalid.Outcome == "invalid" && OfflineUdsTrace.Negative(invalid) == null &&
            OfflineUdsTrace.IdentityText(invalid) == null && OfflineUdsTrace.ConfirmedFaults(invalid with { Outcome = "positive" }) == null,
            "Fehlender Abschluss bleibt auch bei widersprüchlicher Markierung ohne Befund");
        var negative = OfflineUdsTrace.Evaluate(UdsReadOperation.PartNumber, new ScriptedReadTransport([new(1, "7F2211")]));
        check(OfflineUdsTrace.Negative(negative)?.NegativeCode == 0x11 &&
            OfflineUdsTrace.IdentityText(negative) == null && OfflineUdsTrace.ConfirmedFaults(negative) == null,
            "Negative Antwort enthält weder eine Identität noch eine Fehlerliste");
        var part = OfflineUdsTrace.Evaluate(UdsReadOperation.PartNumber, new ScriptedReadTransport([new(1, "62F1874142")]));
        check(OfflineUdsTrace.IdentityText(part) == "AB" && OfflineUdsTrace.ConfirmedFaults(part) == null,
            "Positive Identitätsantwort ist kein leerer Fehlerspeicher");

        var bit = new SignalDefinition("synthetic", "Signal", "", new("01", "SIM", "01", "uds"),
            "62 11", 3, 0, 2, "little", false, 1, 0, 9, "simulation", "unverified");
        var big = bit with { ByteOrder = "big", Bit = 1, ResponsePrefixHex = "6211" };
        check(GraRecording.SameBit(bit, big) && !GraRecording.SameBit(bit, big with { Bit = 2 }) &&
            !GraRecording.SameBit(bit, big with { Offset = 1 }) && !GraRecording.SameBit(bit, big with { ResponsePrefixHex = "6212" }) &&
            Rejects<InvalidDataException>(() => GraRecording.SameBit(bit, big with { Bit = null })),
            "Überlappende Bitdefinitionen berücksichtigen Bytefolge, Offset, Bit, Präfix und fehlenden Bitindex");
    }
}
