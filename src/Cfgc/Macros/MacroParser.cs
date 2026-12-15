namespace Gefvert.Cfgc.Macros;

/// <summary>
/// The delimiters of a macro. The escape sequence is the first character of <see cref="Start"/> followed by
/// <see cref="Start"/>: <c>$$(</c> for <c>$(</c>, <c>$${</c> for <c>${</c>.
/// </summary>
internal sealed record MacroSyntax(string Start, string End)
{
    public static readonly MacroSyntax Default = new("$(", ")");

    public string Escape { get; } = Start.Length > 0 ? Start[0] + Start : "";

    /// <summary>Escapes literal text so it is not read as a macro.</summary>
    public string EscapeLiteral(string text) =>
        text.Contains(Start, StringComparison.Ordinal) ? text.Replace(Start, Escape, StringComparison.Ordinal) : text;
}

/// <summary>A piece of text: either literal text or a macro.</summary>
/// <param name="IsMacro">True for a macro.</param>
/// <param name="Text">Literal text (unescaped), or the macro expression.</param>
/// <param name="Original">The original source text of the segment, including delimiters.</param>
internal readonly record struct MacroSegment(bool IsMacro, string Text, string Original);

/// <summary>Splits text into literal and macro segments.</summary>
internal static class MacroParser
{
    public static bool ContainsMacroSyntax(string text, MacroSyntax syntax) =>
        text.Contains(syntax.Start, StringComparison.Ordinal);

    public static List<MacroSegment> Parse(string text, MacroSyntax syntax)
    {
        var result = new List<MacroSegment>();
        if (!ContainsMacroSyntax(text, syntax))
        {
            if (text.Length > 0)
                result.Add(new MacroSegment(false, text, text));
            return result;
        }

        var literal = new System.Text.StringBuilder();
        var literalStart = 0;
        var i = 0;

        void FlushLiteral(int end)
        {
            if (literal.Length > 0)
                result.Add(new MacroSegment(false, literal.ToString(), text[literalStart..end]));
            literal.Clear();
        }

        while (i < text.Length)
        {
            if (syntax.Escape.Length > 0 && string.CompareOrdinal(text, i, syntax.Escape, 0, syntax.Escape.Length) == 0)
            {
                literal.Append(syntax.Start);
                i += syntax.Escape.Length;
                continue;
            }

            if (string.CompareOrdinal(text, i, syntax.Start, 0, syntax.Start.Length) == 0)
            {
                var exprStart = i + syntax.Start.Length;
                var end = text.IndexOf(syntax.End, exprStart, StringComparison.Ordinal);
                if (end < 0)
                {
                    // Unterminated: the rest is literal text.
                    literal.Append(text, i, text.Length - i);
                    i = text.Length;
                    break;
                }

                FlushLiteral(i);
                var original = text[i..(end + syntax.End.Length)];
                result.Add(new MacroSegment(true, text[exprStart..end], original));
                i = end + syntax.End.Length;
                literalStart = i;
                continue;
            }

            literal.Append(text[i]);
            i++;
        }

        FlushLiteral(text.Length);
        return result;
    }
}
