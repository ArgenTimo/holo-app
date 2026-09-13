using System;
using System.Collections.Generic;
using System.Text;

namespace Holostudio.Avatar.Core.Serialization
{
    public enum JsonKind
    {
        Object,
        Array,
        String,
        Number,
        True,
        False,
        Null,
    }

    public enum JsonErrorCode
    {
        None = 0,
        DocumentTooLarge,
        ByteOrderMark,
        InvalidUtf8,
        UnexpectedEnd,
        UnexpectedCharacter,
        InvalidLiteral,
        InvalidNumber,
        InvalidEscape,
        InvalidSurrogate,
        ControlCharacterInString,
        StringTooLong,
        DepthExceeded,
        TrailingContent,
        DuplicateKey,
    }

    /// <summary>Error code and the UTF-16 offset where it was detected. Carries no input text.</summary>
    public readonly struct JsonError
    {
        public JsonError(JsonErrorCode code, int position)
        {
            Code = code;
            Position = position;
        }

        public JsonErrorCode Code { get; }
        public int Position { get; }
        public override string ToString() => $"{Code} at {Position}";
    }

    /// <summary>A validated value inside the source text.</summary>
    public readonly struct JsonSpan
    {
        public JsonSpan(JsonKind kind, int start, int length)
        {
            Kind = kind;
            Start = start;
            Length = length;
        }

        public JsonKind Kind { get; }
        public int Start { get; }
        public int Length { get; }

        /// <summary>The raw text of the value, exactly as in the source.</summary>
        public string Slice(string text) => text.Substring(Start, Length);
    }

    /// <summary>An object member: decoded name, raw name location and value span.</summary>
    public readonly struct JsonMember
    {
        public JsonMember(string name, int rawNameStart, int rawNameLength, JsonSpan value)
        {
            Name = name;
            RawNameStart = rawNameStart;
            RawNameLength = rawNameLength;
            Value = value;
        }

        public string Name { get; }

        /// <summary>Offset of the first character after the opening quote.</summary>
        public int RawNameStart { get; }

        /// <summary>Length of the name between the quotes, escapes included.</summary>
        public int RawNameLength { get; }

        public JsonSpan Value { get; }

        public string RawName(string text) => text.Substring(RawNameStart, RawNameLength);
    }

    /// <summary>Hard limits for untrusted input (03 §3.3.1a).</summary>
    public sealed class JsonLimits
    {
        public static readonly JsonLimits Default = new JsonLimits(32, 4 * 1024 * 1024, 65536);

        public JsonLimits(int maxDepth, int maxDocumentLength, int maxStringLength)
        {
            if (maxDepth < 1) throw new ArgumentOutOfRangeException(nameof(maxDepth));
            if (maxDocumentLength < 1) throw new ArgumentOutOfRangeException(nameof(maxDocumentLength));
            if (maxStringLength < 1) throw new ArgumentOutOfRangeException(nameof(maxStringLength));
            MaxDepth = maxDepth;
            MaxDocumentLength = maxDocumentLength;
            MaxStringLength = maxStringLength;
        }

        /// <summary>Maximum nesting of arrays and objects combined.</summary>
        public int MaxDepth { get; }

        /// <summary>Maximum document length in UTF-16 code units.</summary>
        public int MaxDocumentLength { get; }

        /// <summary>Maximum decoded string length in UTF-16 code units.</summary>
        public int MaxStringLength { get; }
    }

    /// <summary>
    /// Strict RFC 8259 scanner that validates and exposes raw spans. It rejects instead of repairing and never maps to
    /// objects (decision 0001, 03 §3.3.1a).
    /// </summary>
    public static class JsonScanner
    {
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        /// <summary>Strictly decodes UTF-8 bytes. A byte order mark is an error.</summary>
        public static bool TryDecodeUtf8(byte[] bytes, out string text, out JsonError error)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            text = null;
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                error = new JsonError(JsonErrorCode.ByteOrderMark, 0);
                return false;
            }

            try
            {
                text = StrictUtf8.GetString(bytes);
                error = default;
                return true;
            }
            catch (DecoderFallbackException e)
            {
                error = new JsonError(JsonErrorCode.InvalidUtf8, Math.Max(0, e.Index));
                return false;
            }
        }

        /// <summary>Validates <paramref name="text"/> as exactly one JSON value within <paramref name="limits"/>.</summary>
        public static bool TryScan(string text, JsonLimits limits, out JsonSpan root, out JsonError error)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            if (limits == null) throw new ArgumentNullException(nameof(limits));
            root = default;

            if (text.Length > limits.MaxDocumentLength)
            {
                error = new JsonError(JsonErrorCode.DocumentTooLarge, 0);
                return false;
            }

            if (text.Length > 0 && text[0] == '﻿')
            {
                error = new JsonError(JsonErrorCode.ByteOrderMark, 0);
                return false;
            }

            var parser = new Parser(text, 0, limits);
            parser.SkipWhitespace();
            if (!parser.Value(0, out root))
            {
                error = parser.Error;
                return false;
            }

            parser.SkipWhitespace();
            if (parser.Position != text.Length)
            {
                error = new JsonError(JsonErrorCode.TrailingContent, parser.Position);
                return false;
            }

            error = default;
            return true;
        }

        /// <summary>
        /// Reads the members of an object span obtained from <see cref="TryScan"/>. With
        /// <paramref name="rejectDuplicateNames"/>, two members with the same decoded name are an error.
        /// Nested values are not inspected for duplicates.
        /// </summary>
        public static bool TryReadObject(string text, JsonSpan objectSpan, bool rejectDuplicateNames,
            out IReadOnlyList<JsonMember> members, out JsonError error)
        {
            RequireKind(text, objectSpan, JsonKind.Object);
            var list = new List<JsonMember>();
            var parser = new Parser(text, objectSpan.Start, Parser.Unlimited);
            if (!parser.Object(0, list, rejectDuplicateNames, out _))
            {
                members = null;
                error = parser.Error;
                return false;
            }

            members = list;
            error = default;
            return true;
        }

        /// <summary>Reads the items of an array span obtained from <see cref="TryScan"/>.</summary>
        public static IReadOnlyList<JsonSpan> ReadArray(string text, JsonSpan arraySpan)
        {
            RequireKind(text, arraySpan, JsonKind.Array);
            var items = new List<JsonSpan>();
            var parser = new Parser(text, arraySpan.Start, Parser.Unlimited);
            if (!parser.Array(0, items, out _))
                throw new ArgumentException($"span is not a valid array: {parser.Error}", nameof(arraySpan));
            return items;
        }

        /// <summary>Decodes a string span obtained from <see cref="TryScan"/>.</summary>
        public static string DecodeString(string text, JsonSpan stringSpan)
        {
            RequireKind(text, stringSpan, JsonKind.String);
            var parser = new Parser(text, stringSpan.Start, Parser.Unlimited);
            if (!parser.String(true, out var value))
                throw new ArgumentException($"span is not a valid string: {parser.Error}", nameof(stringSpan));
            return value;
        }

        private static void RequireKind(string text, JsonSpan span, JsonKind kind)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            if (span.Kind != kind) throw new ArgumentException($"expected {kind}, got {span.Kind}", nameof(span));
            if (span.Start < 0 || span.Length < 1 || span.Start + span.Length > text.Length)
                throw new ArgumentException("span lies outside the text", nameof(span));
        }

        private sealed class Parser
        {
            public static readonly JsonLimits Unlimited = new JsonLimits(int.MaxValue, int.MaxValue, int.MaxValue);

            private readonly string _text;
            private readonly JsonLimits _limits;

            public Parser(string text, int position, JsonLimits limits)
            {
                _text = text;
                Position = position;
                _limits = limits;
            }

            public int Position { get; private set; }
            public JsonError Error { get; private set; }

            private bool Fail(JsonErrorCode code, int position)
            {
                Error = new JsonError(code, position);
                return false;
            }

            public void SkipWhitespace()
            {
                while (Position < _text.Length)
                {
                    var c = _text[Position];
                    if (c != ' ' && c != '\t' && c != '\n' && c != '\r') return;
                    Position++;
                }
            }

            public bool Value(int depth, out JsonSpan span)
            {
                span = default;
                if (Position >= _text.Length) return Fail(JsonErrorCode.UnexpectedEnd, Position);

                var start = Position;
                var c = _text[Position];
                switch (c)
                {
                    case '{':
                        return Object(depth, null, false, out span);
                    case '[':
                        return Array(depth, null, out span);
                    case '"':
                        if (!String(false, out _)) return false;
                        span = new JsonSpan(JsonKind.String, start, Position - start);
                        return true;
                    case 't':
                        return Literal("true", JsonKind.True, out span);
                    case 'f':
                        return Literal("false", JsonKind.False, out span);
                    case 'n':
                        return Literal("null", JsonKind.Null, out span);
                    default:
                        if (c == '-' || (c >= '0' && c <= '9')) return Number(out span);
                        return Fail(JsonErrorCode.UnexpectedCharacter, Position);
                }
            }

            public bool Object(int depth, List<JsonMember> members, bool rejectDuplicates, out JsonSpan span)
            {
                span = default;
                var start = Position;
                if (depth + 1 > _limits.MaxDepth) return Fail(JsonErrorCode.DepthExceeded, Position);

                Position++; // '{'
                SkipWhitespace();
                if (Position < _text.Length && _text[Position] == '}')
                {
                    Position++;
                    span = new JsonSpan(JsonKind.Object, start, Position - start);
                    return true;
                }

                var seen = rejectDuplicates ? new HashSet<string>(StringComparer.Ordinal) : null;
                var decodeNames = members != null || rejectDuplicates;
                while (true)
                {
                    SkipWhitespace();
                    if (Position >= _text.Length) return Fail(JsonErrorCode.UnexpectedEnd, Position);
                    if (_text[Position] != '"') return Fail(JsonErrorCode.UnexpectedCharacter, Position);

                    var nameQuote = Position;
                    if (!String(decodeNames, out var name)) return false;
                    var rawNameLength = Position - 1 - (nameQuote + 1);
                    if (seen != null && !seen.Add(name)) return Fail(JsonErrorCode.DuplicateKey, nameQuote);

                    SkipWhitespace();
                    if (Position >= _text.Length) return Fail(JsonErrorCode.UnexpectedEnd, Position);
                    if (_text[Position] != ':') return Fail(JsonErrorCode.UnexpectedCharacter, Position);
                    Position++;
                    SkipWhitespace();

                    if (!Value(depth + 1, out var value)) return false;
                    members?.Add(new JsonMember(name, nameQuote + 1, rawNameLength, value));

                    SkipWhitespace();
                    if (Position >= _text.Length) return Fail(JsonErrorCode.UnexpectedEnd, Position);
                    var c = _text[Position];
                    Position++;
                    if (c == ',') continue;
                    if (c == '}')
                    {
                        span = new JsonSpan(JsonKind.Object, start, Position - start);
                        return true;
                    }

                    return Fail(JsonErrorCode.UnexpectedCharacter, Position - 1);
                }
            }

            public bool Array(int depth, List<JsonSpan> items, out JsonSpan span)
            {
                span = default;
                var start = Position;
                if (depth + 1 > _limits.MaxDepth) return Fail(JsonErrorCode.DepthExceeded, Position);

                Position++; // '['
                SkipWhitespace();
                if (Position < _text.Length && _text[Position] == ']')
                {
                    Position++;
                    span = new JsonSpan(JsonKind.Array, start, Position - start);
                    return true;
                }

                while (true)
                {
                    SkipWhitespace();
                    if (!Value(depth + 1, out var item)) return false;
                    items?.Add(item);

                    SkipWhitespace();
                    if (Position >= _text.Length) return Fail(JsonErrorCode.UnexpectedEnd, Position);
                    var c = _text[Position];
                    Position++;
                    if (c == ',') continue;
                    if (c == ']')
                    {
                        span = new JsonSpan(JsonKind.Array, start, Position - start);
                        return true;
                    }

                    return Fail(JsonErrorCode.UnexpectedCharacter, Position - 1);
                }
            }

            public bool String(bool decode, out string value)
            {
                value = null;
                var quote = Position;
                Position++; // opening quote
                var builder = decode ? new StringBuilder() : null;
                var units = 0;

                while (true)
                {
                    if (Position >= _text.Length) return Fail(JsonErrorCode.UnexpectedEnd, Position);
                    var c = _text[Position];

                    if (c == '"')
                    {
                        Position++;
                        value = builder?.ToString();
                        return true;
                    }

                    if (c < 0x20) return Fail(JsonErrorCode.ControlCharacterInString, Position);

                    if (c == '\\')
                    {
                        if (Position + 1 >= _text.Length) return Fail(JsonErrorCode.UnexpectedEnd, Position + 1);
                        var escape = _text[Position + 1];
                        char decoded;
                        switch (escape)
                        {
                            case '"': decoded = '"'; break;
                            case '\\': decoded = '\\'; break;
                            case '/': decoded = '/'; break;
                            case 'b': decoded = '\b'; break;
                            case 'f': decoded = '\f'; break;
                            case 'n': decoded = '\n'; break;
                            case 'r': decoded = '\r'; break;
                            case 't': decoded = '\t'; break;
                            case 'u':
                                if (!ReadHex4(Position + 2, out var codeUnit))
                                    return Fail(Position + 6 > _text.Length ? JsonErrorCode.UnexpectedEnd : JsonErrorCode.InvalidEscape, Position);

                                if (char.IsLowSurrogate((char)codeUnit)) return Fail(JsonErrorCode.InvalidSurrogate, Position);
                                if (char.IsHighSurrogate((char)codeUnit))
                                {
                                    var next = Position + 6;
                                    if (next + 1 < _text.Length && _text[next] == '\\' && _text[next + 1] == 'u'
                                        && ReadHex4(next + 2, out var low) && char.IsLowSurrogate((char)low))
                                    {
                                        builder?.Append((char)codeUnit).Append((char)low);
                                        units += 2;
                                        Position = next + 6;
                                        if (units > _limits.MaxStringLength) return Fail(JsonErrorCode.StringTooLong, quote);
                                        continue;
                                    }

                                    return Fail(JsonErrorCode.InvalidSurrogate, Position);
                                }

                                builder?.Append((char)codeUnit);
                                units++;
                                Position += 6;
                                if (units > _limits.MaxStringLength) return Fail(JsonErrorCode.StringTooLong, quote);
                                continue;
                            default:
                                return Fail(JsonErrorCode.InvalidEscape, Position);
                        }

                        builder?.Append(decoded);
                        units++;
                        Position += 2;
                    }
                    else if (char.IsHighSurrogate(c))
                    {
                        if (Position + 1 >= _text.Length || !char.IsLowSurrogate(_text[Position + 1]))
                            return Fail(JsonErrorCode.InvalidSurrogate, Position);
                        builder?.Append(c).Append(_text[Position + 1]);
                        units += 2;
                        Position += 2;
                    }
                    else if (char.IsLowSurrogate(c))
                    {
                        return Fail(JsonErrorCode.InvalidSurrogate, Position);
                    }
                    else
                    {
                        builder?.Append(c);
                        units++;
                        Position++;
                    }

                    if (units > _limits.MaxStringLength) return Fail(JsonErrorCode.StringTooLong, quote);
                }
            }

            private bool ReadHex4(int start, out int value)
            {
                value = 0;
                if (start + 4 > _text.Length) return false;
                for (var i = start; i < start + 4; i++)
                {
                    var c = _text[i];
                    int digit;
                    if (c >= '0' && c <= '9') digit = c - '0';
                    else if (c >= 'a' && c <= 'f') digit = c - 'a' + 10;
                    else if (c >= 'A' && c <= 'F') digit = c - 'A' + 10;
                    else return false;
                    value = (value << 4) | digit;
                }

                return true;
            }

            private bool Number(out JsonSpan span)
            {
                span = default;
                var start = Position;
                var length = _text.Length;

                if (_text[Position] == '-') Position++;
                if (Position >= length) return Fail(JsonErrorCode.InvalidNumber, start);

                if (_text[Position] == '0')
                {
                    Position++;
                    if (Position < length && IsDigit(_text[Position])) return Fail(JsonErrorCode.InvalidNumber, start);
                }
                else if (IsDigit(_text[Position]))
                {
                    while (Position < length && IsDigit(_text[Position])) Position++;
                }
                else
                {
                    return Fail(JsonErrorCode.InvalidNumber, start);
                }

                if (Position < length && _text[Position] == '.')
                {
                    Position++;
                    if (Position >= length || !IsDigit(_text[Position])) return Fail(JsonErrorCode.InvalidNumber, start);
                    while (Position < length && IsDigit(_text[Position])) Position++;
                }

                if (Position < length && (_text[Position] == 'e' || _text[Position] == 'E'))
                {
                    Position++;
                    if (Position < length && (_text[Position] == '+' || _text[Position] == '-')) Position++;
                    if (Position >= length || !IsDigit(_text[Position])) return Fail(JsonErrorCode.InvalidNumber, start);
                    while (Position < length && IsDigit(_text[Position])) Position++;
                }

                span = new JsonSpan(JsonKind.Number, start, Position - start);
                return true;
            }

            private bool Literal(string literal, JsonKind kind, out JsonSpan span)
            {
                span = default;
                if (string.CompareOrdinal(_text, Position, literal, 0, literal.Length) != 0
                    || Position + literal.Length > _text.Length)
                    return Fail(JsonErrorCode.InvalidLiteral, Position);

                span = new JsonSpan(kind, Position, literal.Length);
                Position += literal.Length;
                return true;
            }

            private static bool IsDigit(char c) => c >= '0' && c <= '9';
        }
    }
}
