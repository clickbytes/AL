using System.Globalization;
using System.Text;

namespace AL.Commands;

public enum AlcIntent { Read, Write, Invoke }

public sealed record AlcPlan(Capability Capability, object? Value, AlcIntent Intent);

public sealed class AlcParseException(string message) : FormatException(message);

public static class AlcParser
{
    public const int MaximumLength = 256;

    // True when Parse can read the whole text as one capability identifier.
    public static bool IsIdentifier(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > MaximumLength) return false;
        try { return new Lexer(text).Identifier() == text; }
        catch (AlcParseException) { return false; }
    }

    public static AlcPlan Parse(string text, CapabilityRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(registry);
        if (text.Length > MaximumLength)
            throw new AlcParseException("Command is too long.");

        var lexer = new Lexer(text);
        var id = lexer.Identifier();
        var capability = registry.Find(id) ?? throw new AlcParseException("Unknown capability.");
        if (lexer.AtEnd)
            return new AlcPlan(capability, null, capability.Kind == CapabilityKind.Action ? AlcIntent.Invoke : AlcIntent.Read);

        lexer.Assignment();
        if (capability.Kind == CapabilityKind.Action || capability.IsReadOnly)
            throw new AlcParseException("Capability cannot be assigned.");

        object value = capability.Kind switch
        {
            CapabilityKind.Integer => Integer(capability, lexer.Integer()),
            CapabilityKind.Choice => Choice(capability, lexer.Quoted()),
            _ => throw new AlcParseException("Unsupported capability type.")
        };
        if (!lexer.AtEnd)
            throw new AlcParseException("Expected the end of the command.");
        return new AlcPlan(capability, value, AlcIntent.Write);
    }

    private static int Integer(Capability capability, int value)
    {
        if (value < capability.Minimum || value > capability.Maximum)
            throw new AlcParseException("Integer value is outside the permitted range.");
        return value;
    }

    private static string Choice(Capability capability, string value) =>
        capability.Choices?.FirstOrDefault(choice => string.Equals(choice, value, StringComparison.Ordinal))
        ?? throw new AlcParseException("Unknown choice.");

    private sealed class Lexer(string text)
    {
        private int position;

        public bool AtEnd
        {
            get
            {
                SkipSpace();
                return position == text.Length;
            }
        }

        public string Identifier()
        {
            SkipSpace();
            var start = position;
            IdentifierPart();
            while (Take('.'))
                IdentifierPart();
            return text[start..position];
        }

        private void IdentifierPart()
        {
            if (position == text.Length || !char.IsAsciiLetter(text[position]))
                throw new AlcParseException("Expected a capability identifier.");
            position++;
            while (position < text.Length && (char.IsAsciiLetterOrDigit(text[position]) || text[position] is '-' or '_'))
                position++;
        }

        public void Assignment()
        {
            if (!Take('='))
                throw new AlcParseException("Expected '=' or the end of the command.");
            SkipSpace();
        }

        public int Integer()
        {
            var start = position;
            Take('-');
            while (position < text.Length && char.IsAsciiDigit(text[position]))
                position++;
            if (!int.TryParse(text.AsSpan(start, position - start), NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out var value))
                throw new AlcParseException("Expected a 32-bit integer.");
            return value;
        }

        public string Quoted()
        {
            if (!Take('"'))
                throw new AlcParseException("Expected a quoted choice.");
            var value = new StringBuilder();
            while (position < text.Length)
            {
                var character = text[position++];
                if (character == '"')
                    return value.ToString();
                if (character == '\\')
                {
                    if (position == text.Length || text[position] is not ('"' or '\\'))
                        throw new AlcParseException("Invalid escape in quoted choice.");
                    character = text[position++];
                }
                if (char.IsControl(character) || character is '\u2028' or '\u2029')
                    throw new AlcParseException("Control character in quoted choice.");
                value.Append(character);
            }
            throw new AlcParseException("Unterminated quoted choice.");
        }

        private bool Take(char character)
        {
            if (position == text.Length || text[position] != character)
                return false;
            position++;
            return true;
        }

        private void SkipSpace()
        {
            while (position < text.Length && text[position] is ' ' or '\t')
                position++;
        }
    }
}
