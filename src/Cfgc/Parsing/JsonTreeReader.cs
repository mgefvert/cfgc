using System.Text;
using System.Text.Json;
using Gefvert.Cfgc.Diagnostics;
using Gefvert.Cfgc.Model;

namespace Gefvert.Cfgc.Parsing;

/// <summary>
/// Reads JSON into a <see cref="ConfigNode"/> tree. Comments and trailing commas are allowed.
/// Numbers keep their exact source text.
/// </summary>
internal static class JsonTreeReader
{
    private static readonly JsonReaderOptions Options = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static ConfigNode? Read(string text, string file)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var lines = new LineMap(bytes);
        var reader = new Utf8JsonReader(bytes, Options);

        try
        {
            if (!reader.Read())
                return null;

            var root = ReadNode(ref reader, file, lines);
            if (reader.Read())
                throw new CfgcException(DiagnosticCodes.SyntaxError, "Unexpected content after the end of the JSON document.",
                    lines.Locate(file, reader.TokenStartIndex));
            return root;
        }
        catch (JsonException ex)
        {
            var location = new SourceLocation(file, (int)(ex.LineNumber ?? -1) + 1, (int)(ex.BytePositionInLine ?? -1) + 1);
            throw new CfgcException(DiagnosticCodes.SyntaxError, CleanMessage(ex.Message), location, ex);
        }
    }

    private static ConfigNode ReadNode(ref Utf8JsonReader reader, string file, LineMap lines)
    {
        var location = lines.Locate(file, reader.TokenStartIndex);

        switch (reader.TokenType)
        {
            case JsonTokenType.StartObject:
                var section = new ConfigSection { Location = location };
                while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
                {
                    var keyLocation = lines.Locate(file, reader.TokenStartIndex);
                    var key = reader.GetString()!;
                    KeyRules.Validate(key, keyLocation);

                    reader.Read();
                    var value = ReadNode(ref reader, file, lines);
                    if (!section.Children.TryAdd(key, value))
                        throw new CfgcException(DiagnosticCodes.DuplicateKey,
                            $"Duplicate key '{key}' (keys are case-insensitive).", keyLocation);
                }
                return section;

            case JsonTokenType.StartArray:
                var list = new ConfigList { Location = location };
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                    list.Items.Add(ReadNode(ref reader, file, lines));
                return list;

            case JsonTokenType.String:
                return new ConfigValue(reader.GetString()!, quoted: true) { Location = location };

            case JsonTokenType.Number:
                return new ConfigValue(Encoding.UTF8.GetString(reader.ValueSpan), quoted: false) { Location = location };

            case JsonTokenType.True:
                return new ConfigValue("true", quoted: false) { Location = location };

            case JsonTokenType.False:
                return new ConfigValue("false", quoted: false) { Location = location };

            case JsonTokenType.Null:
                return new ConfigValue("", quoted: false) { Location = location };

            default:
                throw new CfgcException(DiagnosticCodes.SyntaxError, $"Unexpected JSON token {reader.TokenType}.", location);
        }
    }

    private static string CleanMessage(string message)
    {
        // System.Text.Json appends " LineNumber: 3 | BytePositionInLine: 4." which we report as a location instead.
        var i = message.IndexOf(" LineNumber:", StringComparison.Ordinal);
        return i > 0 ? message[..i].TrimEnd() : message;
    }

    /// <summary>Maps byte offsets to 1-based line/column positions.</summary>
    private sealed class LineMap
    {
        private readonly List<long> _lineStarts = [0];

        public LineMap(byte[] bytes)
        {
            for (var i = 0; i < bytes.Length; i++)
                if (bytes[i] == '\n')
                    _lineStarts.Add(i + 1);
        }

        public SourceLocation Locate(string file, long offset)
        {
            var index = _lineStarts.BinarySearch(offset);
            if (index < 0)
                index = ~index - 1;
            return new SourceLocation(file, index + 1, (int)(offset - _lineStarts[index]) + 1);
        }
    }
}
