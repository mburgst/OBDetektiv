using OBDetektiv.Core;

internal static class DtcGuideChecks
{
    internal static void Run(Action<bool, string> check)
    {
        string[] Ids(string code) => DtcGuide.For(code).Checks.Select(c => c.Id).ToArray();
        check(Ids("P0128")[0] == "thermostat-stand" && Ids("P0117")[0] == "thermostat-stand", "Coolant codes lead to the thermostat test");
        check(Ids("P0299")[0] == "drive-full-load" && Ids("P0101")[0] == "drive-full-load" && Ids("P0401")[0] == "drive-full-load", "Boost, MAF and EGR codes lead to a full-load drive");
        check(Ids("P0171")[0] == "idle-extended" && Ids("P0087")[0] == "idle-extended" && Ids("P0300")[0] == "idle-extended", "Mixture, rail pressure and misfire codes lead to idle with extended values");
        check(Ids("P0562").SequenceEqual(["battery"]) && Ids("P0571").SequenceEqual(["cruise"]) && Ids("P0420").SequenceEqual(["vehicle-data"]), "Battery, cruise and catalyst codes");
        check(Ids("P1234").Length == 0 && Ids("U0100").Length == 0 && Ids("XYZ").Length == 0, "Manufacturer, network and invalid codes get no guessed check");
        check(DtcGuide.CheckText("P0128").Contains("Thermostat") && DtcGuide.CheckText("P1234") == "", "Check text only where a check fits");

        var combined = DtcGuide.ForCodes(["P0133", "P0420", "P0100", "P0300", "p0300 "]);
        check(combined[0].Check.Id == "vehicle-data" && combined[0].Codes.Count == 3 && combined.Any(c => c.Check.Id == "drive-full-load" && c.Codes.SequenceEqual(["P0100"])),
            "Several codes: shared check first, codes deduplicated");

        var picture = OverallPicture.Build(new(DateTimeOffset.Now, "", "", [new("Bestätigt (Mode 03)", true, ["P0299"], "")], false, null, null));
        check(picture.Items.Single(i => i.Topic == "P0299").NextStep.Contains("Volllastfahrt"), "Overall picture names the fitting check for a code");
    }
}
