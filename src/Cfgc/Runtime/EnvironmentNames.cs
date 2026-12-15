namespace Gefvert.Cfgc.Runtime;

/// <summary>Naming of the process environment variables cfgc reads and writes.</summary>
internal static class EnvironmentNames
{
    /// <summary>Selects the current environment.</summary>
    public const string EnvironmentVariable = "CFGC_ENV";

    /// <summary>Prefix for value overrides.</summary>
    public const string OverridePrefix = "CFGC_";

    /// <summary><c>db:Server</c> → <c>CFGC_DB_SERVER</c>.</summary>
    public static string OverrideVariable(string key) => OverridePrefix + ExportVariable(key);

    /// <summary><c>AspNetCore:Environment</c> → <c>ASPNETCORE_ENVIRONMENT</c>.</summary>
    public static string ExportVariable(string key) => key.Replace(':', '_').ToUpperInvariant();

    public static bool IsReserved(string variable) =>
        string.Equals(variable, EnvironmentVariable, StringComparison.OrdinalIgnoreCase);
}
