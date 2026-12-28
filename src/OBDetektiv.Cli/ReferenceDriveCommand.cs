using OBDetektiv.Core;

namespace OBDetektiv.Cli;

internal static class ReferenceDriveCommand
{
    internal const string Usage = "reference-drive mark PROFILE|- INPUT.json CONDITIONS REASON NEW.json | compare PROFILE|- REFERENCE.json LATER.json";

    internal static object Run(string[] args)
    {
        if (args is [_, "mark", var profile, var input, var conditions, var reason, var path])
        {
            var reference = ReferenceDrive.Create(Telemetry.Load(input), profile, conditions, reason);
            reference.SaveNew(path);
            return new { reference.Schema, reference.Recording.Source, saved = true };
        }
        if (args is [_, "compare", var selected, var file, var after])
            return ReferenceDrive.Load(file).Compare(Telemetry.Load(after), selected);
        throw new ArgumentException(Usage);
    }
}
