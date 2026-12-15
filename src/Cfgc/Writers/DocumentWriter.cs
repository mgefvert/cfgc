using System.Text;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using Gefvert.Cfgc.Model;
using Gefvert.Cfgc.Parsing;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace Gefvert.Cfgc.Writers;

/// <summary>
/// Writes a <see cref="ConfigDocument"/> as YAML or JSON. Output is deterministic and always uses <c>\n</c>
/// line endings, so an unchanged configuration produces a byte-identical file.
/// </summary>
internal static partial class DocumentWriter
{
    public static string Write(ConfigDocument document, ConfigFormat format, string? headerComment = null) =>
        format == ConfigFormat.Json ? WriteJson(document) : WriteYaml(document, headerComment);

    // ---------------------------------------------------------------- YAML

    public static string WriteYaml(ConfigDocument document, string? headerComment = null)
    {
        var writer = new StringWriter { NewLine = "\n" };

        if (!string.IsNullOrEmpty(headerComment))
            foreach (var line in headerComment.Split('\n'))
                writer.Write($"# {line.TrimEnd()}\n");

        var settings = new EmitterSettings()
            .WithBestIndent(2)
            .WithBestWidth(int.MaxValue)
            .WithNewLine("\n")
            .WithIndentedSequences();

        var emitter = new Emitter(writer, settings);
        emitter.Emit(new StreamStart());
        emitter.Emit(new DocumentStart(null, null, true));
        emitter.Emit(new MappingStart(AnchorName.Empty, TagName.Empty, true, MappingStyle.Block));

        if (document.LockedEnvironment is { } locked)
        {
            EmitKey(emitter, ConfigDocument.LockedKey);
            EmitValue(emitter, new ConfigValue(locked, false));
        }

        foreach (var name in document.OrderedEnvironmentNames())
        {
            EmitKey(emitter, name);
            EmitNode(emitter, document.Environments.TryGetValue(name, out var s) ? s : new ConfigSection());
        }

        emitter.Emit(new MappingEnd());
        emitter.Emit(new DocumentEnd(true));
        emitter.Emit(new StreamEnd());

        return writer.ToString();
    }

    private static void EmitNode(IEmitter emitter, ConfigNode node)
    {
        switch (node)
        {
            case ConfigValue value:
                EmitValue(emitter, value);
                break;

            case ConfigSection section:
                emitter.Emit(new MappingStart(AnchorName.Empty, TagName.Empty, true, MappingStyle.Block));
                foreach (var (key, child) in section.Children)
                {
                    EmitKey(emitter, key);
                    EmitNode(emitter, child);
                }
                emitter.Emit(new MappingEnd());
                break;

            case ConfigList list:
                emitter.Emit(new SequenceStart(AnchorName.Empty, TagName.Empty, true, SequenceStyle.Block));
                foreach (var item in list.Items)
                    EmitNode(emitter, item);
                emitter.Emit(new SequenceEnd());
                break;
        }
    }

    private static void EmitKey(IEmitter emitter, string key) =>
        emitter.Emit(new Scalar(AnchorName.Empty, TagName.Empty, key,
            LooksLikeNonString(key) ? ScalarStyle.DoubleQuoted : ScalarStyle.Any, true, true));

    private static void EmitValue(IEmitter emitter, ConfigValue value)
    {
        ScalarStyle style;
        if (value.Value.Length == 0)
            style = ScalarStyle.DoubleQuoted;
        else if (value.Value.Contains('\n'))
            style = ScalarStyle.Literal;
        else if (value.Quoted && LooksLikeNonString(value.Value))
            style = ScalarStyle.DoubleQuoted;
        else
            style = ScalarStyle.Any;

        emitter.Emit(new Scalar(AnchorName.Empty, TagName.Empty, value.Value, style, true, true));
    }

    /// <summary>
    /// True for text that YAML tools would read as something other than a string (null, booleans, numbers,
    /// dates). Such values are quoted when they were quoted in the source, so they round-trip as strings.
    /// </summary>
    internal static bool LooksLikeNonString(string value) => YamlSpecialScalar().IsMatch(value);

    [GeneratedRegex(
        @"^(?:~|null|true|false|yes|no|on|off|y|n" +
        @"|[-+]?(?:\d[\d_]*)?\.?\d[\d_]*(?:[eE][-+]?\d+)?" +
        @"|[-+]?\d[\d_]*\.|0x[0-9a-fA-F_]+|0o[0-7_]+|0b[01_]+" +
        @"|[-+]?\.(?:inf|Inf|INF)|\.(?:nan|NaN|NAN)" +
        @"|\d{4}-\d{1,2}-\d{1,2}(?:[Tt ].*)?)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex YamlSpecialScalar();

    // ---------------------------------------------------------------- JSON

    public static string WriteJson(ConfigDocument document)
    {
        var sb = new StringBuilder();
        sb.Append('{');
        var first = true;

        if (document.LockedEnvironment is { } locked)
        {
            WriteJsonProperty(sb, ConfigDocument.LockedKey, 1, ref first);
            WriteJsonString(sb, locked);
        }

        foreach (var name in document.OrderedEnvironmentNames())
        {
            WriteJsonProperty(sb, name, 1, ref first);
            WriteJsonNode(sb, document.Environments.TryGetValue(name, out var s) ? s : new ConfigSection(), 1);
        }

        sb.Append(first ? "}" : "\n}").Append('\n');
        return sb.ToString();
    }

    private static void WriteJsonNode(StringBuilder sb, ConfigNode node, int depth)
    {
        switch (node)
        {
            case ConfigValue value:
                if (!value.Quoted && IsJsonLiteral(value.Value))
                    sb.Append(value.Value);
                else
                    WriteJsonString(sb, value.Value);
                break;

            case ConfigSection section:
                sb.Append('{');
                var first = true;
                foreach (var (key, child) in section.Children)
                {
                    WriteJsonProperty(sb, key, depth + 1, ref first);
                    WriteJsonNode(sb, child, depth + 1);
                }
                if (!first)
                    sb.Append('\n').Append(' ', depth * 2);
                sb.Append('}');
                break;

            case ConfigList list:
                sb.Append('[');
                for (var i = 0; i < list.Items.Count; i++)
                {
                    sb.Append(i == 0 ? "\n" : ",\n").Append(' ', (depth + 1) * 2);
                    WriteJsonNode(sb, list.Items[i], depth + 1);
                }
                if (list.Items.Count > 0)
                    sb.Append('\n').Append(' ', depth * 2);
                sb.Append(']');
                break;
        }
    }

    private static void WriteJsonProperty(StringBuilder sb, string name, int depth, ref bool first)
    {
        sb.Append(first ? "\n" : ",\n").Append(' ', depth * 2);
        first = false;
        WriteJsonString(sb, name);
        sb.Append(": ");
    }

    private static void WriteJsonString(StringBuilder sb, string value) =>
        sb.Append('"').Append(JavaScriptEncoder.UnsafeRelaxedJsonEscaping.Encode(value)).Append('"');

    private static bool IsJsonLiteral(string value) => value is "true" or "false" || JsonNumber().IsMatch(value);

    [GeneratedRegex(@"^-?(?:0|[1-9]\d*)(?:\.\d+)?(?:[eE][-+]?\d+)?$", RegexOptions.CultureInvariant)]
    private static partial Regex JsonNumber();
}
