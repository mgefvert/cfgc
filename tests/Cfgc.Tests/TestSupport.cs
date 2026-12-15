using Gefvert.Cfgc.Diagnostics;
using Gefvert.Cfgc.Macros;
using Gefvert.Cfgc.Model;
using Gefvert.Cfgc.Operations;
using Gefvert.Cfgc.Parsing;

namespace Gefvert.Cfgc.Tests;

/// <summary>A temporary directory with helpers to create files. Deleted on dispose.</summary>
internal sealed class TempDir : IDisposable
{
    public TempDir()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cfgc-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string File(string relativePath, string content)
    {
        var full = Combine(relativePath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        System.IO.File.WriteAllText(full, content.ReplaceLineEndings("\n"));
        return full;
    }

    public string Read(string relativePath) => System.IO.File.ReadAllText(Combine(relativePath));

    public bool Exists(string relativePath) => System.IO.File.Exists(Combine(relativePath));

    public string Combine(string relativePath) =>
        System.IO.Path.GetFullPath(System.IO.Path.Combine(Path, relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar)));

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}

/// <summary>A log that records everything, for assertions.</summary>
internal sealed class TestLog
{
    public TestLog()
    {
        Log = new OperationLog(Messages.Add, Messages.Add, _ => { });
    }

    public List<string> Messages { get; } = [];

    public OperationLog Log { get; }

    public IEnumerable<Diagnostic> Errors => Log.Diagnostics.Items.Where(x => x.Severity == DiagnosticSeverity.Error);

    public IEnumerable<Diagnostic> Warnings => Log.Diagnostics.Items.Where(x => x.Severity == DiagnosticSeverity.Warning);
}

internal static class Yaml
{
    /// <summary>Parses compiled YAML text.</summary>
    public static ConfigDocument Compiled(string yaml) =>
        DocumentReader.Parse(yaml.ReplaceLineEndings("\n"), "test.config.yaml", ConfigFormat.Yaml, DocumentKind.Compiled);

    /// <summary>Creates an evaluator over compiled YAML, with a fake environment.</summary>
    public static ConfigEvaluator Evaluator(string yaml, string? environment = null,
        Dictionary<string, string>? variables = null, string? appName = "MyApp", Action<UnresolvedReference>? onUnresolved = null)
    {
        variables ??= [];
        return new ConfigEvaluator(Compiled(yaml), new EvaluatorOptions
        {
            AppName = appName,
            GetEnvironmentVariable = name => variables.GetValueOrDefault(name),
            OnUnresolved = onUnresolved,
        }, environment ?? "default");
    }

    public static Func<string, string?> Variables(params (string Name, string Value)[] variables)
    {
        var map = variables.ToDictionary(x => x.Name, x => x.Value);
        return name => map.GetValueOrDefault(name);
    }
}
