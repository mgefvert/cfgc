namespace Gefvert.Cfgc.Diagnostics;

/// <summary>All diagnostic codes reported by cfgc.</summary>
internal static class DiagnosticCodes
{
    // Reading and structure
    public const string SyntaxError = "CFGC1001";
    public const string InvalidStructure = "CFGC1002";
    public const string DuplicateKey = "CFGC1003";
    public const string InvalidEnvironmentName = "CFGC1004";
    public const string SectionNamedLikeEnvironment = "CFGC1005";
    public const string InvalidKey = "CFGC1006";
    public const string FileNotFound = "CFGC1007";

    // Includes and merging
    public const string IncludeNotFound = "CFGC2001";
    public const string IncludeCycle = "CFGC2002";
    public const string IncludeCasing = "CFGC2003";
    public const string RootNotFound = "CFGC2004";
    public const string MergeKindConflict = "CFGC2005";

    // Evaluation
    public const string UnknownEnvironment = "CFGC3001";
    public const string CircularReference = "CFGC3002";
    public const string AmbiguousReference = "CFGC3003";
    public const string UnresolvedReference = "CFGC3004";
    public const string OverrideNameCollision = "CFGC3005";

    // Locking and tooling
    public const string LockedEnvironmentMismatch = "CFGC4001";
    public const string IoError = "CFGC4002";
    public const string InvalidArguments = "CFGC4003";
}
