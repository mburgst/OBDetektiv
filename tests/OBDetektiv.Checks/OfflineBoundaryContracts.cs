using Microsoft.Data.Sqlite;
using OBDetektiv.Core;
using OBDetektiv.History;
using OBDetektiv.J2534;

internal static class OfflineBoundaryContracts
{
    internal static void Run(Action<bool, string> check)
    {
        static bool Throws<T>(Action action) where T : Exception
        {
            try { action(); return false; }
            catch (T) { return true; }
        }

        check(Gd101Identity.CompleteTranscript("observed", "ok", 15, 15) == ("observed", "ok") &&
            Gd101Identity.CompleteTranscript("observed", "ok", 14, 15) == ("extra", "Mehrdeutiger Abschluss.") &&
            Gd101Identity.CompleteTranscript("invalid-frame", "stop", 14, 15) == ("invalid-frame", "stop"),
            "Only completed identity reads require an exact transcript match");

        // The entire note is long enough for a VIN, but the only candidate starts near its end.
        string prefix = new string('-', 19) + " ";
        foreach (var tail in new[] { "A1", "1a", "AB12", new string('A', 15) + "7" })
        {
            string note = prefix + tail;
            check(!VinMask.Contains(note) && VinMask.Apply(note) == note,
                "A short trailing identifier is preserved in a long note");
        }
        string full = prefix + new string('A', 16) + "7";
        check(VinMask.Contains(full) && VinMask.Apply(full) == prefix + VinMask.Placeholder,
            "A complete synthetic trailing identifier is masked after the same prefix");

        var emptyHistory = new VisitReportInput(default, "synthetic", "", null, false, null, null,
            History: new([], [], [], []));
        check(OverallPicture.Build(emptyHistory).Headline == "Keine Auffälligkeit in dem, was gelesen und gemessen wurde." &&
            OverallPicture.Build(emptyHistory with { Faults = [new("pending", false, [], "")] }).Headline.StartsWith("Fehlerspeicher unvollständig"),
            "History without findings keeps unread fault memory distinct from a missing list");
        var unavailable = new LiveFinding("synthetic", FindingLevel.NotAssessable, "unknown", "", "");
        var incomplete = emptyHistory with { History = new([], [unavailable], [], []) };
        check(OverallPicture.Build(incomplete).Headline == "Für eine Bewertung fehlen vergleichbare Daten.",
            "A history with only unassessable findings cannot report a clean result");

        check(HistoryBackup.SamePath("backup.db", "BACKUP.db", windows: true) &&
            !HistoryBackup.SamePath("backup.db", "BACKUP.db", windows: false) &&
            HistoryBackup.SamePath("backup.db", "backup.db", windows: false),
            "Backup rejects the same target under the platform's case rules");
        HistoryBackup.RequireSingleFile("DELETE");
        check(Throws<IOException>(() => HistoryBackup.RequireSingleFile("wal")) &&
            Throws<IOException>(() => HistoryBackup.RequireSingleFile(null)),
            "No single-file backup receipt without confirmed DELETE journal mode");

        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT type,name,tbl_name,sql FROM sqlite_master WHERE type='index'";
        using (var create = db.CreateCommand())
        {
            create.CommandText = "CREATE TABLE sample(id TEXT UNIQUE)";
            create.ExecuteNonQuery();
        }
        using var row = cmd.ExecuteReader();
        check(row.Read() && row.IsDBNull(3) &&
            HistorySchema.DefinitionRow(row) == $"index\n{row.GetString(1)}\nsample\n",
            "SQLite automatic index has no explicit SQL definition");

        check(!OfflineEvidenceFiles.HasNonDriveColon(@"C:\offline\test.json", windows: true) &&
            OfflineEvidenceFiles.HasNonDriveColon(@"C:\offline\test:stream.json", windows: true) &&
            OfflineEvidenceFiles.HasNonDriveColon("/a:b.json", windows: false) &&
            !OfflineEvidenceFiles.HasNonDriveColon("/a.json", windows: false),
            "Only a normalized Windows drive prefix may contain a colon");
        var relative = new Driver("fixture", "fixture", "demo", "x86", "04.04", "relative.dll", true, "x86");
        check(Throws<InvalidOperationException>(() => StandardObd.RequireCompatible(relative, "x86", 4152)),
            "A declared file and matching architecture cannot authorize a relative driver path");

        check(Throws<InvalidOperationException>(() => ProbeWorker.RequireStarted(null)) &&
            Throws<IOException>(() => ProbeWorker.ConfirmExit(false)),
            "Unavailable child and unconfirmed exit both stop the operation");
        check(Throws<InvalidOperationException>(() => VirtualProbeLab.WithHandle(0, 12600)),
            "Simulated adapter cannot report voltage through an unrelated handle");
        var candidate = new DriverInspectionResult("simulation", "fixture", "04.04", "x86", "x86",
            true, null, true, true, "") { ProbeExports = new("read", [
                new("PassThruOpen", true, "named"), new("PassThruClose", true, "named"),
                new("PassThruReadVersion", true, "named"), new("PassThruIoctl", false, "missing")]) };
        check(candidate.ProbeCandidate && DriverInspection.SandboxNext(candidate).Contains("separat prüfen"),
            "A candidate without matching loader evidence never suggests confirmation");

        var section = new ManeuverSection(DrivingMotion.Idle, OperatingState.LowLoad, EngineTemperatureState.Warm,
            1, 3, default, default, 0, 0, 800, 12, 90);
        check(ManeuverSample.WarmIdle(section) &&
            !ManeuverSample.WarmIdle(section with { Motion = DrivingMotion.Steady }) &&
            !ManeuverSample.WarmIdle(section with { Temperature = EngineTemperatureState.Cold }),
            "Only warm idle is a valid fuel baseline");
        var low = new ManeuverValue(100, 3, 3, 0, []) { Median = 100 };
        var high = low with { Mean = 140, Median = 140 };
        var pressure = new ManeuverMetric("map", "MAP", "kPa", low, high);
        var air = new ManeuverMetric("maf", "MAF", "g/s", null, null);
        var assessed = pressure with { Assessment = ManeuverDiagnostics.Evaluate(pressure, section) };
        check(assessed.Assessment?.Level == FindingLevel.Abnormal &&
            ReferenceEquals(ManeuverDiagnostics.WithAirContext(pressure, air), pressure) &&
            ReferenceEquals(ManeuverDiagnostics.WithAirContext(assessed, air), assessed),
            "A missing assessment adds no corroboration to a pressure change");
        check((pressure with { Before = null }).Difference == null && (pressure with { After = null }).Difference == null &&
            (pressure with { Before = low with { Mean = -double.MaxValue }, After = high with { Mean = double.MaxValue } }).Difference == null,
            "Incomplete and overflowing maneuver comparisons have no numeric difference");

        CheckReplyLimits(check);
        CheckVinAlphabet(check);

        // Test the generated matchers through the same framing as a recorded reply.
        static List<byte> Reply(string text) => [.. System.Text.Encoding.ASCII.GetBytes(text + ">")];
        foreach (string version in new[] { "ELM327 v0.0", "ELM327 v0.00a", "ELM327 V10.99Z", "ELM327 v2.12a" })
        {
            check(Elm327.ReadIdentity(Reply("ATI\r" + version)) == version &&
                Elm327.ReadIdentity(Reply("X" + version)) is null &&
                Elm327.ReadIdentity(Reply(version + "00a")) is null,
                "Only the complete identity line matches after the optional echo");
        }
        foreach (string invalid in new[] { "V", "1.", "1.V", ".5V", "000V", "0.0000V", "V12V", "12Vx" })
            check(Elm327.ReadVoltage(Reply(invalid)) == ("voltage-invalid", null),
                "Malformed voltage is never interpreted as a reading");
        check(Elm327.ReadVoltage(Reply("ATRV\r0v")) == ("voltage-out-of-range", 0m) &&
            Elm327.ReadVoltage(Reply("11.800  V")) == ("within-development-limits", 11.8m),
            "A reported zero differs from missing data and fractional precision is preserved");

        foreach (var reply in new[] { "ELM327 v12x4", "ELM327 V12.?", "ELM327 v1.", "ELM327 V.23" })
            check(Elm327.ReadIdentity([.. System.Text.Encoding.ASCII.GetBytes(reply + ">")]) == null,
                "Invalid identity has no usable version: " + reply);
        foreach (var value in new[] { "A1-" + new string('A', 17), "1A-" + new string('1', 17), new string('A', 128) })
            check(!VinMask.Contains(value) && VinMask.Apply(value) == value, "Separated fragments never form a VIN");

        // A single digit or letter may occur at either end or anywhere in between.
        for (int position = 0; position < 17; position++)
        {
            string oneDigit = new string('a', 16).Insert(position, "7");
            string oneLetter = new string('7', 16).Insert(position, "Z");
            string note = $"({oneDigit}) / [{oneLetter}]";
            check(VinMask.Contains(note) && VinMask.Apply(note) == $"({VinMask.Placeholder}) / [{VinMask.Placeholder}]",
                $"Both identifiers are masked with the distinguishing character at position {position + 1}");
        }
        foreach (char excluded in "IOQioq")
        {
            string token = new string('A', 8) + excluded + new string('7', 8);
            check(!VinMask.Contains(token) && VinMask.Apply(token) == token,
                "Excluded VIN characters cannot join two fragments");
        }

        var report = new ManeuverRecurrence(true, default, null, [], 0, 0, 0, 0, []);
        var finding = new RecurringManeuverFinding(section, "map", "MAP", "kPa", true, [], 0, 0, 0, 0, 0, "", []);
        check(HistoryStore.ControlTarget("fixture", report) == null &&
            HistoryStore.ControlTarget("fixture", report with { Findings = [finding] }) == null,
            "No control measurements can be assigned without a measurement target");
    }

    private static void CheckReplyLimits(Action<bool, string> check)
    {
        static List<byte> Frame(string body) => [.. System.Text.Encoding.ASCII.GetBytes(body + ">")];

        // Exercise both field widths around the anchored version separator.
        foreach (string major in new[] { "", "0", "09", "100" })
        foreach (string minor in new[] { "", "1", "99", "123" })
        {
            string identity = $"ELM327 V{major}.{minor}z";
            bool valid = major.Length is 1 or 2 && minor.Length is 1 or 2;
            check(Elm327.ReadIdentity(Frame("ati\r\n" + identity)) == (valid ? identity : null),
                $"ELM version widths {major.Length}/{minor.Length} with echo and suffix");
        }

        // Include the prompt in the byte budget. Padding cannot rescue an oversized frame.
        const string id = "ELM327 v1.0";
        string padded = id.PadRight(Elm327.MaxBytes - 2);
        check(Elm327.ReadIdentity(Frame(padded)) == id && Elm327.ReadIdentity(Frame(padded + " ")) is null,
            "Identity framing is bounded before trimming");
        string volts = "ATRV\r12.345".PadRight(Elm327.MaxBytes - 3);
        check(Elm327.ReadVoltage(Frame(volts + "v")) == ("within-development-limits", 12.345m) &&
            Elm327.ReadVoltage(Frame(volts + " v")) == ("voltage-invalid", null),
            "Voltage framing counts the echo, spaces, unit and final prompt");
        check(Elm327.ReadVoltage(Frame("40.000V")) == ("voltage-out-of-range", 40m) &&
            Elm327.ReadVoltage(Frame("40.001V")) == ("voltage-invalid", null),
            "A stop reading at the input ceiling remains distinct from an invalid value");
        foreach (string malformed in new[] { "12.V", "12..3V", "12.3456V", "12.345 Vx", "12 V\r?" })
            check(Elm327.ReadVoltage(Frame(malformed)) == ("voltage-invalid", null),
                "A malformed suffix cannot fall back to a shorter voltage");
    }

    private static void CheckVinAlphabet(Action<bool, string> check)
    {
        // Keep both a letter and a digit even when the first or last character changes.
        string sample = new string('A', 8) + new string('7', 9);
        const string allowed = "0123456789ABCDEFGHJKLMNPRSTUVWXYZ";
        for (int position = 0; position < sample.Length; position++)
        {
            int? mismatch = null;
            for (char c = ' '; c <= '~'; c++)
            {
                string token = sample[..position] + c + sample[(position + 1)..];
                bool valid = allowed.Contains(char.ToUpperInvariant(c));
                string input = $"[{token}]";
                string masked = VinMask.Apply(input);
                if (VinMask.Contains(input) != valid || masked != (valid ? $"[{VinMask.Placeholder}]" : input))
                {
                    mismatch = c;
                    break;
                }
            }
            check(mismatch is null, $"VIN alphabet at position {position + 1}" +
                (mismatch is null ? "" : $" failed for ASCII {mismatch}"));
        }
    }
}
