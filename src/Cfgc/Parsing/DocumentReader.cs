using Gefvert.Cfgc.Diagnostics;
using Gefvert.Cfgc.Model;

namespace Gefvert.Cfgc.Parsing;

/// <summary>What kind of file is being read.</summary>
internal enum DocumentKind
{
    /// <summary>A <c>.def.*</c> file or an include file. May have <c>include</c>; may not be locked.</summary>
    Definition,

    /// <summary>A compiled <c>.config.*</c> file. May be locked; may not have <c>include</c>.</summary>
    Compiled,
}

/// <summary>Reads a YAML or JSON file into a <see cref="ConfigDocument"/>.</summary>
internal static class DocumentReader
{
    public static ConfigDocument ReadFile(string path, DocumentKind kind)
    {
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new CfgcException(DiagnosticCodes.FileNotFound, $"File not found: {path}", null, ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new CfgcException(DiagnosticCodes.IoError, $"Cannot read {path}: {ex.Message}", null, ex);
        }

        return Parse(text, path, ConfigFiles.FormatOf(path), kind);
    }

    public static ConfigDocument Parse(string text, string path, ConfigFormat format, DocumentKind kind)
    {
        var root = format == ConfigFormat.Json ? JsonTreeReader.Read(text, path) : YamlTreeReader.Read(text, path);
        var document = new ConfigDocument { SourcePath = path };

        if (root == null || root is ConfigValue { Value: "" })
            return document;

        if (root is not ConfigSection top)
            throw new CfgcException(DiagnosticCodes.InvalidStructure,
                "The top level must be a set of environments (default:, uat:, prod: ...).", root.Location);

        foreach (var (name, node) in top.Children)
        {
            if (name.Equals(ConfigDocument.IncludeKey, StringComparison.OrdinalIgnoreCase))
            {
                if (kind == DocumentKind.Compiled)
                    throw new CfgcException(DiagnosticCodes.InvalidStructure,
                        "A compiled file cannot have includes. Is this a definition file? Run 'cfgc update' to compile it.", node.Location);
                ReadIncludes(document, node);
            }
            else if (name.Equals(ConfigDocument.LockedKey, StringComparison.OrdinalIgnoreCase))
            {
                if (kind == DocumentKind.Definition)
                    throw new CfgcException(DiagnosticCodes.InvalidStructure,
                        $"'{ConfigDocument.LockedKey}' is reserved for locked configuration files.", node.Location);
                if (node is not ConfigValue { Value.Length: > 0 } locked || !KeyRules.IsValidEnvironmentName(locked.Value))
                    throw new CfgcException(DiagnosticCodes.InvalidStructure,
                        $"'{ConfigDocument.LockedKey}' must be an environment name.", node.Location);
                document.LockedEnvironment = locked.Value;
            }
            else
            {
                if (!KeyRules.IsValidEnvironmentName(name))
                    throw new CfgcException(DiagnosticCodes.InvalidEnvironmentName,
                        $"'{name}' is not a valid environment name. Use letters, digits, '_' and '-'.", node.Location);

                var section = node switch
                {
                    ConfigSection s => s,
                    ConfigValue { Value: "" } => new ConfigSection { Location = node.Location },
                    _ => throw new CfgcException(DiagnosticCodes.InvalidStructure,
                        $"Environment '{name}' must contain keys, not a {node.KindName}.", node.Location),
                };
                document.Environments.TryAdd(name, section);
            }
        }

        if (document.IsLocked)
        {
            var other = document.Environments.Keys.FirstOrDefault(x => !ConfigDocument.IsDefault(x));
            if (other != null)
                throw new CfgcException(DiagnosticCodes.InvalidStructure,
                    $"A locked file may only contain the 'default' environment, but it contains '{other}'.",
                    new SourceLocation(path));
        }

        return document;
    }

    private static void ReadIncludes(ConfigDocument document, ConfigNode node)
    {
        IEnumerable<ConfigNode> items = node switch
        {
            ConfigList list => list.Items,
            ConfigValue { Value: "" } => [],
            ConfigValue value => [value],
            _ => throw new CfgcException(DiagnosticCodes.InvalidStructure, "'include' must be a list of file names.", node.Location),
        };

        foreach (var item in items)
        {
            if (item is not ConfigValue { Value.Length: > 0 } value)
                throw new CfgcException(DiagnosticCodes.InvalidStructure, "'include' must be a list of file names.", item.Location);
            document.Includes.Add(new IncludeReference(value.Value, value.Location));
        }
    }
}
