using System.Text.RegularExpressions;

namespace OBDetektiv.Core;

// Hides vehicle identification numbers in text that leaves the tool (reports, vehicle file, workshop note).
// OBDetektiv never reads the VIN, but the owner may type one into a profile name, an archive title,
// a maintenance entry or notes. A VIN has 17 characters from A-Z and 0-9 without I, O and Q.
// Requiring at least one digit and one letter avoids hiding plain long numbers or words.
public static partial class VinMask
{
    public const string Placeholder = "[Fahrgestellnummer ausgeblendet]";

    [GeneratedRegex(@"(?<![A-Za-z0-9])(?=[A-HJ-NPR-Za-hj-npr-z0-9]*[0-9])(?=[A-HJ-NPR-Za-hj-npr-z0-9]*[A-HJ-NPR-Za-hj-npr-z])[A-HJ-NPR-Za-hj-npr-z0-9]{17}(?![A-Za-z0-9])")]
    private static partial Regex Vin();

    public static bool Contains(string text) => Vin().IsMatch(text);
    public static string Apply(string text) => string.IsNullOrEmpty(text) ? text : Vin().Replace(text, Placeholder);
}
