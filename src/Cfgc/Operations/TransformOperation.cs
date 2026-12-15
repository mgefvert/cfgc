using System.Text;
using Gefvert.Cfgc.Diagnostics;
using Gefvert.Cfgc.Macros;
using Gefvert.Cfgc.Parsing;

namespace Gefvert.Cfgc.Operations;

/// <summary>Options for <see cref="TransformOperation"/>.</summary>
internal sealed record TransformOptions(
    string ConfigPath,
    string FileSpec,
    string Directory,
    string? Environment = null,
    bool Recursive = false,
    string Start = "$(",
    string End = ")",
    string? AppName = null,
    bool FailOnMissing = false,
    Func<string, string?>? GetEnvironmentVariable = null);

/// <summary><c>cfgc transform</c>: replaces macros in arbitrary files with configuration values.</summary>
internal static class TransformOperation
{
    public static bool Run(TransformOptions options, OperationLog log)
    {
        if (string.IsNullOrEmpty(options.Start) || string.IsNullOrEmpty(options.End))
        {
            log.Diagnostics.Error(DiagnosticCodes.InvalidArguments, "--start and --end may not be empty.");
            return false;
        }

        return log.Try(options.ConfigPath, () => Transform(options, log)) && !log.Diagnostics.HasErrors;
    }

    private static void Transform(TransformOptions options, OperationLog log)
    {
        var configPath = Path.GetFullPath(options.ConfigPath);
        var document = DocumentReader.ReadFile(configPath, DocumentKind.Compiled);

        var unresolved = new List<UnresolvedReference>();
        var evaluator = new ConfigEvaluator(document, new EvaluatorOptions
        {
            AppName = options.AppName ?? ConfigFiles.AppNameOf(configPath),
            ApplyOverrides = true,
            GetEnvironmentVariable = options.GetEnvironmentVariable ?? Environment.GetEnvironmentVariable,
            OnUnresolved = unresolved.Add,
        }, options.Environment);

        log.Verbose($"Using {configPath}, environment '{evaluator.CurrentEnvironment}'");

        var syntax = new MacroSyntax(options.Start, options.End);
        var (directory, pattern) = SplitFileSpec(options.Directory, options.FileSpec);
        var files = FileOperations.FindFiles(directory, options.Recursive, f => Matches(Path.GetFileName(f), pattern))
            .Where(f => !string.Equals(Path.GetFullPath(f), configPath, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (files.Count == 0)
            log.Info($"No files match '{options.FileSpec}' in {directory}");

        var pending = new List<(string Path, string Text, Encoding Encoding)>();
        var missing = false;

        foreach (var file in files)
        {
            var (text, encoding) = FileOperations.ReadText(file);
            unresolved.Clear();
            var result = evaluator.ExpandText(text, syntax);

            foreach (var r in unresolved.DistinctBy(x => x.Expression))
            {
                var message = $"{syntax.Start}{r.Expression}{syntax.End} does not exist in the configuration.";
                if (options.FailOnMissing)
                {
                    missing = true;
                    log.Diagnostics.Error(DiagnosticCodes.UnresolvedReference, message, new SourceLocation(file));
                }
                else
                {
                    log.Verbose($"  {file}: {message} Left unchanged.");
                }
            }

            if (result != text)
                pending.Add((file, result, encoding));
            else
                log.Verbose($"  Unchanged {file}");
        }

        if (missing)
            return;

        foreach (var (path, text, encoding) in pending)
            if (FileOperations.WriteIfChanged(path, text, encoding))
                log.Info($"Transformed {path}");
    }

    private static (string Directory, string Pattern) SplitFileSpec(string directory, string fileSpec)
    {
        var dir = Path.GetDirectoryName(fileSpec);
        var pattern = Path.GetFileName(fileSpec);
        return (string.IsNullOrEmpty(dir) ? Path.GetFullPath(directory) : Path.GetFullPath(Path.Combine(directory, dir)), pattern);
    }

    /// <summary>Case-insensitive wildcard match supporting <c>*</c> and <c>?</c>.</summary>
    internal static bool Matches(string name, string pattern)
    {
        return Match(0, 0);

        bool Match(int n, int p)
        {
            while (p < pattern.Length)
            {
                var c = pattern[p];
                if (c == '*')
                {
                    for (var k = n; k <= name.Length; k++)
                        if (Match(k, p + 1))
                            return true;
                    return false;
                }

                if (n >= name.Length || (c != '?' && char.ToUpperInvariant(c) != char.ToUpperInvariant(name[n])))
                    return false;

                n++;
                p++;
            }

            return n == name.Length;
        }
    }
}
