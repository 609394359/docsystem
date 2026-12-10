using System.Text.RegularExpressions;

namespace DocSystem.Endpoints;

public static partial class Validation
{
    [GeneratedRegex("^[a-f0-9]{32}$")]
    public static partial Regex IdPattern();

    [GeneratedRegex("^[a-f0-9]{32}\\.(jpg|png|gif|webp)$")]
    public static partial Regex AssetNamePattern();

    [GeneratedRegex("^[a-zA-Z0-9_\\-\u4e00-\u9fa5]{2,32}$")]
    public static partial Regex UsernamePattern();

    public static bool IsId(string? value) => value is not null && IdPattern().IsMatch(value);
}
