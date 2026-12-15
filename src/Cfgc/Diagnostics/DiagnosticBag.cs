namespace Gefvert.Cfgc.Diagnostics;

/// <summary>Collects diagnostics, optionally forwarding each one as it is reported.</summary>
internal sealed class DiagnosticBag(Action<Diagnostic>? onReport = null)
{
    private readonly List<Diagnostic> _items = [];

    public IReadOnlyList<Diagnostic> Items => _items;

    public bool HasErrors => _items.Any(x => x.Severity == DiagnosticSeverity.Error);

    public void Report(Diagnostic diagnostic)
    {
        _items.Add(diagnostic);
        onReport?.Invoke(diagnostic);
    }

    public void Warning(string code, string message, SourceLocation? location = null) =>
        Report(new Diagnostic(DiagnosticSeverity.Warning, code, message, location));

    public void Error(string code, string message, SourceLocation? location = null) =>
        Report(new Diagnostic(DiagnosticSeverity.Error, code, message, location));
}
