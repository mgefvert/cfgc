using System.Text.RegularExpressions;
using Gefvert.Cfgc.Diagnostics;
using Gefvert.Cfgc.Model;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace Gefvert.Cfgc.Parsing;

/// <summary>
/// Reads YAML into a <see cref="ConfigNode"/> tree using YamlDotNet's event parser. Values are never
/// type-converted: <c>no</c> stays the string <c>no</c>.
/// </summary>
internal static partial class YamlTreeReader
{
    private const string StrTag = "tag:yaml.org,2002:str";

    public static ConfigNode? Read(string text, string file)
    {
        try
        {
            var parser = new Parser(new StringReader(text));
            var anchors = new Dictionary<string, ConfigNode>(StringComparer.Ordinal);

            parser.Consume<StreamStart>();
            if (parser.TryConsume<StreamEnd>(out _))
                return null;

            parser.Consume<DocumentStart>();
            var root = ReadNode(parser, file, anchors);
            parser.Consume<DocumentEnd>();

            if (!parser.TryConsume<StreamEnd>(out _))
                throw new CfgcException(DiagnosticCodes.SyntaxError,
                    "A configuration file must contain a single YAML document.", Loc(file, parser.Current!.Start));

            return root;
        }
        catch (YamlException ex)
        {
            throw new CfgcException(DiagnosticCodes.SyntaxError, CleanMessage(ex), Loc(file, ex.Start), ex);
        }
        catch (InvalidOperationException ex)
        {
            // YamlDotNet reports some malformed input this way, without a position.
            throw new CfgcException(DiagnosticCodes.SyntaxError, "Invalid YAML: the file is malformed (check brackets and quotes).",
                new SourceLocation(file), ex);
        }
    }

    private static ConfigNode ReadNode(IParser parser, string file, Dictionary<string, ConfigNode> anchors)
    {
        var current = parser.Current ?? throw new CfgcException(DiagnosticCodes.SyntaxError, "Unexpected end of file.", new SourceLocation(file));
        ConfigNode node;

        switch (current)
        {
            case AnchorAlias alias:
                parser.MoveNext();
                if (!anchors.TryGetValue(alias.Value.Value, out var target))
                    throw new CfgcException(DiagnosticCodes.SyntaxError, $"Unknown alias '*{alias.Value}'.", Loc(file, alias.Start));
                return target.Clone();

            case Scalar scalar:
                parser.MoveNext();
                node = ReadScalar(scalar, file);
                break;

            case MappingStart mapping:
                parser.MoveNext();
                node = ReadMapping(parser, file, anchors, mapping);
                break;

            case SequenceStart sequence:
                parser.MoveNext();
                var list = new ConfigList { Location = Loc(file, sequence.Start) };
                while (!parser.TryConsume<SequenceEnd>(out _))
                    list.Items.Add(ReadNode(parser, file, anchors));
                node = list;
                break;

            default:
                throw new CfgcException(DiagnosticCodes.SyntaxError, $"Unexpected YAML element {current.GetType().Name}.", Loc(file, current.Start));
        }

        if (current is NodeEvent { Anchor.IsEmpty: false } nodeEvent)
            anchors[nodeEvent.Anchor.Value] = node;

        return node;
    }

    private static ConfigSection ReadMapping(IParser parser, string file, Dictionary<string, ConfigNode> anchors, MappingStart start)
    {
        var section = new ConfigSection { Location = Loc(file, start.Start) };

        while (!parser.TryConsume<MappingEnd>(out _))
        {
            if (parser.Current is not Scalar keyScalar)
                throw new CfgcException(DiagnosticCodes.InvalidKey, "Keys must be plain text.", Loc(file, parser.Current!.Start));

            parser.MoveNext();
            var keyLocation = Loc(file, keyScalar.Start);
            var key = keyScalar.Value;
            KeyRules.Validate(key, keyLocation);

            var value = ReadNode(parser, file, anchors);
            if (!section.Children.TryAdd(key, value))
                throw new CfgcException(DiagnosticCodes.DuplicateKey,
                    $"Duplicate key '{key}' (keys are case-insensitive).", keyLocation);
        }

        return section;
    }

    private static ConfigValue ReadScalar(Scalar scalar, string file)
    {
        var location = Loc(file, scalar.Start);
        var isString = scalar.Style != ScalarStyle.Plain || (!scalar.Tag.IsEmpty && scalar.Tag.Value == StrTag);

        if (!isString && IsNull(scalar.Value))
            return new ConfigValue("", quoted: false) { Location = location };

        return new ConfigValue(scalar.Value, quoted: isString) { Location = location };
    }

    private static bool IsNull(string value) => value is "" or "~" or "null" or "Null" or "NULL";

    private static SourceLocation Loc(string file, Mark mark) => new(file, (int)mark.Line, (int)mark.Column);

    private static string CleanMessage(YamlException ex)
    {
        // YamlDotNet prefixes messages with "(Line: 1, Col: 2, Idx: 3) - (Line: ...): ".
        var message = PositionPrefix().Replace(ex.Message, "");
        return string.IsNullOrWhiteSpace(message) ? "Invalid YAML." : message;
    }

    [GeneratedRegex(@"^\(Line: \d+, Col: \d+, Idx: \d+\) - \(Line: \d+, Col: \d+, Idx: \d+\):\s*")]
    private static partial Regex PositionPrefix();
}
