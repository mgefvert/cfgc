using Gefvert.Cfgc.Diagnostics;

namespace Gefvert.Cfgc.Parsing;

/// <summary>Rules for key and environment names.</summary>
internal static class KeyRules
{
    /// <summary>
    /// Keys may not be empty and may not contain <c>:</c>, since that is the section separator
    /// in <c>IConfiguration</c> (a key <c>a:b</c> would silently become a section).
    /// </summary>
    public static void Validate(string key, SourceLocation? location)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new CfgcException(DiagnosticCodes.InvalidKey, "Keys may not be empty.", location);

        if (key.Contains(':'))
            throw new CfgcException(DiagnosticCodes.InvalidKey,
                $"Key '{key}' may not contain ':'. Use nested sections instead.", location);
    }

    /// <summary>Environment names: letters, digits, <c>_</c> and <c>-</c>.</summary>
    public static bool IsValidEnvironmentName(string name) =>
        name.Length > 0 && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
}
