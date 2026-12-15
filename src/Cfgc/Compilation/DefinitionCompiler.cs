using Gefvert.Cfgc.Diagnostics;
using Gefvert.Cfgc.Model;
using Gefvert.Cfgc.Parsing;

namespace Gefvert.Cfgc.Compilation;

/// <summary>The result of compiling a definition file.</summary>
/// <param name="Document">The merged document, with all includes applied and no include directives left.</param>
/// <param name="Files">Every file that contributed, in the order they were applied (the definition file last).</param>
internal sealed record CompileResult(ConfigDocument Document, IReadOnlyList<string> Files);

/// <summary>
/// Compiles a <c>.def.*</c> file: resolves includes (recursively, in order, guarding against cycles)
/// and merges everything into a single document.
/// </summary>
internal sealed class DefinitionCompiler(DiagnosticBag diagnostics, Action<string>? verbose = null)
{
    private const string RootPrefix = "$";

    private readonly RootLocator _roots = new();

    public CompileResult Compile(string definitionPath)
    {
        var fullPath = Path.GetFullPath(definitionPath);
        var order = new List<(string Path, ConfigDocument Document)>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var stack = new List<string>();

        Visit(fullPath, null, order, visited, stack);

        var result = new ConfigDocument { SourcePath = fullPath };
        result.GetOrAddEnvironment(ConfigDocument.DefaultEnvironment);
        foreach (var (_, document) in order)
            Merger.MergeDocument(result, document, diagnostics);

        DocumentValidator.Validate(result, diagnostics);
        return new CompileResult(result, order.Select(x => x.Path).ToList());
    }

    private void Visit(string path, SourceLocation? includedFrom, List<(string, ConfigDocument)> order,
        HashSet<string> visited, List<string> stack)
    {
        var cycleStart = stack.FindIndex(x => string.Equals(x, path, StringComparison.OrdinalIgnoreCase));
        if (cycleStart >= 0)
        {
            var chain = stack.Skip(cycleStart).Append(path).Select(Path.GetFileName);
            throw new CfgcException(DiagnosticCodes.IncludeCycle, $"Circular include: {string.Join(" -> ", chain)}", includedFrom);
        }

        if (!visited.Add(path))
        {
            verbose?.Invoke($"  Skipping {path} (already included)");
            return;
        }

        if (includedFrom != null)
            verbose?.Invoke($"  Including {path}");

        var document = DocumentReader.ReadFile(path, DocumentKind.Definition);
        stack.Add(path);

        var directory = Path.GetDirectoryName(path)!;
        foreach (var include in document.Includes)
            Visit(ResolveInclude(directory, include), include.Location, order, visited, stack);

        stack.RemoveAt(stack.Count - 1);
        order.Add((path, document));
    }

    private string ResolveInclude(string directory, IncludeReference include)
    {
        var spec = include.Path.Trim();
        var baseDirectory = directory;

        if (spec == RootPrefix || spec.StartsWith(RootPrefix + "/", StringComparison.Ordinal) ||
            spec.StartsWith(RootPrefix + "\\", StringComparison.Ordinal))
        {
            baseDirectory = _roots.FindRoot(directory)
                ?? throw new CfgcException(DiagnosticCodes.RootNotFound,
                    $"Cannot resolve '{spec}': no {RootLocator.RootMarkerFile} file or solution file was found in any parent directory.",
                    include.Location);
            spec = spec[RootPrefix.Length..].TrimStart('/', '\\');
        }

        var resolved = PathResolver.Resolve(baseDirectory, spec)
            ?? throw new CfgcException(DiagnosticCodes.IncludeNotFound, $"Include file not found: {include.Path}", include.Location);

        if (resolved.CasingMismatch)
            diagnostics.Warning(DiagnosticCodes.IncludeCasing,
                $"Include '{include.Path}' does not match the casing on disk ('{Path.GetRelativePath(baseDirectory, resolved.FullPath)}'). " +
                "Fix the casing so other tools on case-sensitive file systems can find it.", include.Location);

        return resolved.FullPath;
    }
}
