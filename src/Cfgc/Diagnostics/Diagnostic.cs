namespace Gefvert.Cfgc.Diagnostics;

/// <summary>A position in a source file. Line and column are 1-based; 0 means unknown.</summary>
public readonly record struct SourceLocation(string File, int Line = 0, int Column = 0)
{
    /// <inheritdoc />
    public override string ToString() =>
        Line <= 0 ? File : Column <= 0 ? $"{File}({Line})" : $"{File}({Line},{Column})";
}

/// <summary>The severity of a <see cref="Diagnostic"/>.</summary>
public enum DiagnosticSeverity
{
    /// <summary>Something that is probably a mistake, but does not stop processing.</summary>
    Warning,

    /// <summary>An error; the operation fails.</summary>
    Error,
}

/// <summary>An error or warning, formatted the way MSBuild expects so IDEs and CI recognize it.</summary>
public sealed record Diagnostic(DiagnosticSeverity Severity, string Code, string Message, SourceLocation? Location = null)
{
    /// <summary>Formats the diagnostic as <c>file(line,col): error CODE: message</c>.</summary>
    public override string ToString()
    {
        var severity = Severity == DiagnosticSeverity.Error ? "error" : "warning";
        return Location is { } loc
            ? $"{loc}: {severity} {Code}: {Message}"
            : $"cfgc : {severity} {Code}: {Message}";
    }
}
