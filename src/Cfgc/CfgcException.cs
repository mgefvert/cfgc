using Gefvert.Cfgc.Diagnostics;

namespace Gefvert.Cfgc;

/// <summary>Thrown when configuration cannot be loaded, compiled or evaluated.</summary>
public sealed class CfgcException : Exception
{
    /// <summary>Creates an exception from a diagnostic.</summary>
    public CfgcException(Diagnostic diagnostic, Exception? inner = null)
        : base(diagnostic.ToString(), inner)
    {
        Diagnostic = diagnostic;
    }

    internal CfgcException(string code, string message, SourceLocation? location = null, Exception? inner = null)
        : this(new Diagnostic(DiagnosticSeverity.Error, code, message, location), inner)
    {
    }

    /// <summary>The error that caused the exception.</summary>
    public Diagnostic Diagnostic { get; }
}
