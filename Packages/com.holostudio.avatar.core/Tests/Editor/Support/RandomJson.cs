using System.Text;
using Holostudio.Avatar.Core.Serialization;

namespace Holostudio.Avatar.Core.Tests
{
    /// <summary>
    /// Seeded generator of valid JSON text with random whitespace, escapes, surrogate pairs and number spellings.
    /// Numbers stay within decimal range so the reference parser can compare them exactly.
    /// </summary>
    internal sealed class RandomJson
    {
        private const string Whitespaces = " \t\n\r";
        private static readonly string[] SimpleEscapes = { "\\\"", "\\\\", "\\/", "\\b", "\\f", "\\n", "\\r", "\\t" };
        private static readonly string[] NonAscii = { "é", "я", "中", "ß", "€" };

        private readonly System.Random _random;

        public RandomJson(int seed)
        {
            _random = new System.Random(seed);
        }

        public int Next(int minInclusive, int maxExclusive) => _random.Next(minInclusive, maxExclusive);

        public bool Chance(int percent) => _random.Next(100) < percent;

        public string Whitespace()
        {
            var count = _random.Next(0, 3);
            var builder = new StringBuilder(count);
            for (var i = 0; i < count; i++) builder.Append(Whitespaces[_random.Next(Whitespaces.Length)]);
            return builder.ToString();
        }

        public string Value(int depth = 0)
        {
            var kind = _random.Next(0, depth >= 4 ? 5 : 7);
            switch (kind)
            {
                case 0: return StringLiteral();
                case 1: return Number();
                case 2: return "true";
                case 3: return "false";
                case 4: return "null";
                case 5: return Object(depth + 1);
                default: return Array(depth + 1);
            }
        }

        public string StringLiteral(int minUnits = 0) => "\"" + StringBody(minUnits) + "\"";

        /// <summary>Raw text between the quotes. Guarantees at least <paramref name="minUnits"/> decoded units.</summary>
        public string StringBody(int minUnits = 0)
        {
            var count = _random.Next(minUnits, minUnits + 10);
            var builder = new StringBuilder();
            for (var i = 0; i < count; i++)
            {
                switch (_random.Next(0, 7))
                {
                    case 0:
                    case 1:
                        char c;
                        do c = (char)_random.Next(0x20, 0x7F); while (c == '"' || c == '\\');
                        builder.Append(c);
                        break;
                    case 2:
                        builder.Append(NonAscii[_random.Next(NonAscii.Length)]);
                        break;
                    case 3:
                        builder.Append("\U0001F600"); // literal surrogate pair
                        break;
                    case 4:
                        builder.Append(SimpleEscapes[_random.Next(SimpleEscapes.Length)]);
                        break;
                    case 5:
                        int unit;
                        do unit = _random.Next(0, 0xFFFF); while (unit >= 0xD800 && unit <= 0xDFFF);
                        builder.Append(Chance(50) ? $"\\u{unit:x4}" : $"\\u{unit:X4}");
                        break;
                    default:
                        builder.Append(Chance(50) ? "\\ud83d\\ude00" : "\\uD83D\\uDE00");
                        break;
                }
            }

            return builder.ToString();
        }

        public string Number()
        {
            var builder = new StringBuilder();
            if (Chance(30)) builder.Append('-');
            if (Chance(20))
            {
                builder.Append('0');
            }
            else
            {
                builder.Append((char)('1' + _random.Next(9)));
                AppendDigits(builder, _random.Next(0, 7));
            }

            if (Chance(40))
            {
                builder.Append('.');
                AppendDigits(builder, _random.Next(1, 7));
            }

            if (Chance(30))
            {
                builder.Append(Chance(50) ? 'e' : 'E');
                var sign = _random.Next(3);
                if (sign == 1) builder.Append('+');
                else if (sign == 2) builder.Append('-');
                builder.Append((char)('0' + _random.Next(10)));
            }

            return builder.ToString();
        }

        public string Object(int depth)
        {
            var builder = new StringBuilder("{").Append(Whitespace());
            var names = new System.Collections.Generic.HashSet<string>();
            var count = _random.Next(0, 5);
            var written = 0;
            for (var i = 0; i < count; i++)
            {
                var body = StringBody();
                if (!names.Add(Decode(body))) continue;
                if (written++ > 0) builder.Append(',').Append(Whitespace());
                builder.Append('"').Append(body).Append('"').Append(Whitespace()).Append(':').Append(Whitespace())
                    .Append(Value(depth)).Append(Whitespace());
            }

            return builder.Append('}').ToString();
        }

        public string Array(int depth)
        {
            var builder = new StringBuilder("[").Append(Whitespace());
            var count = _random.Next(0, 5);
            for (var i = 0; i < count; i++)
            {
                if (i > 0) builder.Append(',').Append(Whitespace());
                builder.Append(Value(depth)).Append(Whitespace());
            }

            return builder.Append(']').ToString();
        }

        public static string Decode(string rawBody)
        {
            var literal = "\"" + rawBody + "\"";
            JsonScanner.TryScan(literal, JsonLimits.Default, out var span, out _);
            return JsonScanner.DecodeString(literal, span);
        }

        private void AppendDigits(StringBuilder builder, int count)
        {
            for (var i = 0; i < count; i++) builder.Append((char)('0' + _random.Next(10)));
        }
    }
}
