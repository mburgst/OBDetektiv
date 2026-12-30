using OBDetektiv.Core;
using System.IO.Compression;

internal static class LocalDataChecks
{
    internal static void Run(Action<bool, string> check)
    {
        PreferenceJsonChecks.Run(check);
        var old = System.Text.Encoding.UTF8.GetBytes("{\"schema\":\"autodiag.ui.v1\",\"theme\":\"dark\",\"language\":\"de\",\"width\":1180,\"height\":790,\"showCruise\":true,\"showHardware\":true,\"showHistory\":true}");
        var p = UiPreferenceStore.Parse(old);
        check(!p.ExpertMode && p.AutoSaveHistory, "Older preference files load with simple view and auto-save on");
        var legacyText = System.Text.Encoding.UTF8.GetString(old);
        var quotedSize = legacyText.Replace("1180", "\"1180\"");
        check(UiPreferenceStore.Parse(System.Text.Encoding.UTF8.GetBytes(quotedSize)) == p,
            "UI preferences retain web JSON number handling");
        var dirPrefs = Path.Combine(Path.GetTempPath(), "obd-pref-" + Guid.NewGuid().ToString("N"));
        try
        {
            string pp = Path.Combine(dirPrefs, "ui.user.json");
            UiPreferenceStore.Save(pp, UiPreferences.Default with { ExpertMode = true, AutoSaveHistory = false });
            var back = UiPreferenceStore.Load(pp).Value;
            check(back.ExpertMode && !back.AutoSaveHistory, "Expert view and auto-save switch are remembered");
            using var saved = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(pp));
            check(!saved.RootElement.GetProperty("autoSaveHistory").GetBoolean() &&
                saved.RootElement.GetProperty("expertMode").GetBoolean(),
                "Saved UI preferences keep the original camel-case keys");
            File.WriteAllText(pp, legacyText.Replace("\"width\"", "\"Width\""));
            check(UiPreferenceStore.Load(pp).Status == "invalid-or-unreadable",
                "UI preference keys remain case-sensitive");
        }
        finally { if (Directory.Exists(dirPrefs)) Directory.Delete(dirPrefs, true); }

        var dir = Path.Combine(Path.GetTempPath(), "obd-local-" + Guid.NewGuid().ToString("N"));
        try
        {
            var vdir = Path.Combine(dir, "history", "vehicle-data");
            var bat = Path.Combine(dir, "history", "battery-history.json");
            var inv0 = LocalData.Inventory(vdir, bat);
            check(inv0.All(i => !i.Exists) && LocalData.Describe(inv0).Contains("leer"), "Empty local data reported as empty");
            var store = new VehicleHistoryStore(vdir);
            foreach (var s in VehicleHistoryLab.Series("stable")) store.Add(s with { Source = ElmVehicleData.Source });
            foreach (var r in BatteryHistory.Example()) BatteryHistory.Append(bat, r);
            File.WriteAllText(Path.Combine(vdir, "notes.txt"), "keep");
            string profile = Guid.NewGuid().ToString("N");
            var q5 = VehicleHistoryStore.ForProfile(vdir, profile);
            q5.Add(VehicleHistoryLab.Series("stable")[0] with { Source = ElmVehicleData.Source });
            Directory.CreateDirectory(Path.Combine(vdir, "other"));
            File.WriteAllText(Path.Combine(vdir, "other", "x.json"), "{}");
            bool bad = false; try { VehicleHistoryStore.ForProfile(vdir, "../x"); } catch (ArgumentException) { bad = true; }
            check(bad && q5.Count == 1 && store.Count == 4, "Profile readings kept apart; profile id checked");
            var inv = LocalData.Inventory(vdir, bat);
            check(inv[0].Entries == 5 && inv[1].Entries == 5 && inv.All(i => i.Bytes > 0), "Inventory counts readings and battery tests");
            string zip = Path.Combine(dir, "export.zip");
            int n = LocalData.Export(zip, vdir, bat);
            using (var z = ZipFile.OpenRead(zip))
                check(n == 6 && z.Entries.Count == 6 && z.Entries.Any(e => e.FullName == "battery-history.json") && z.Entries.Any(e => e.FullName.StartsWith("vehicle-data/" + profile + "/")) && z.Entries.All(e => !e.FullName.EndsWith(".txt") && !e.FullName.Contains("other")), "Export holds only the history files");
            bool refused = false; try { LocalData.Export(zip, vdir, bat); } catch (IOException) { refused = true; }
            check(refused, "Export never overwrites");
            check(LocalData.DeleteVehicleHistory(vdir) == 5 && File.Exists(Path.Combine(vdir, "notes.txt")) && File.Exists(Path.Combine(vdir, "other", "x.json")) && store.Count == 0 && q5.Count == 0, "Delete removes only the reading files");
            check(LocalData.DeleteBatteryHistory(bat) && !File.Exists(bat) && !LocalData.DeleteBatteryHistory(bat), "Battery history deleted once");
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
}
