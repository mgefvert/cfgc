using Gefvert.Cfgc.Diagnostics;

namespace Gefvert.Cfgc.Operations;

/// <summary>Where operations report progress and diagnostics.</summary>
internal sealed class OperationLog(Action<string> info, Action<string>? verbose, Action<Diagnostic> diagnostic)
{
    public DiagnosticBag Diagnostics { get; } = new(diagnostic);

    public bool IsVerbose => verbose != null;

    public void Info(string message) => info(message);

    public void Verbose(string message) => verbose?.Invoke(message);

    /// <summary>Runs an action for one file, turning a <see cref="CfgcException"/> into a reported error.</summary>
    public bool Try(string file, Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (CfgcException ex)
        {
            var d = ex.Diagnostic;
            Diagnostics.Report(d.Location == null ? d with { Location = new SourceLocation(file) } : d);
            return false;
        }
    }
}
