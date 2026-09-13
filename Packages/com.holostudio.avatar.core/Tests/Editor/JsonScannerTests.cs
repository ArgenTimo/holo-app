using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Holostudio.Avatar.Core.Serialization;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Holostudio.Avatar.Core.Tests
{
    // 03 §3.3.1a: one example per conformance row, plus differential tests against a reference parser.
    public sealed class JsonScannerTests
    {
        private static JsonErrorCode ScanError(string text, JsonLimits limits = null)
        {
            var ok = JsonScanner.TryScan(text, limits ?? JsonLimits.Default, out _, out var error);
            return ok ? JsonErrorCode.None : error.Code;
        }

        [TestCase("{}")]
        [TestCase("[]")]
        [TestCase(" \t\r\n{ \"a\" : [ 1 , -0 , 1.5e+3 , 2E-2 , true , false , null ] } \n")]
        [TestCase("\"\"")]
        [TestCase("0")]
        [TestCase("-0.0e0")]
        [TestCase("\"\\\" \\\\ \\/ \\b \\f \\n \\r \\t \\u00e9 \\u00C9\"")]
        [TestCase("\"\\ud83d\\ude00\"")]
        [TestCase("\"\U0001F600\"")]
        public void Accepts_valid_json(string text)
        {
            Assert.AreEqual(JsonErrorCode.None, ScanError(text));
        }

        [TestCase("[1,]", JsonErrorCode.UnexpectedCharacter)]
        [TestCase("{\"a\":1,}", JsonErrorCode.UnexpectedCharacter)]
        [TestCase("// comment\n1", JsonErrorCode.UnexpectedCharacter)]
        [TestCase("/* comment */ 1", JsonErrorCode.UnexpectedCharacter)]
        [TestCase("[1] // trailing", JsonErrorCode.TrailingContent)]
        [TestCase("\uFEFF{}", JsonErrorCode.ByteOrderMark)]
        [TestCase("\"a\u0001b\"", JsonErrorCode.ControlCharacterInString)]
        [TestCase("\"tab\there\"", JsonErrorCode.ControlCharacterInString)]
        [TestCase("\"\\x41\"", JsonErrorCode.InvalidEscape)]
        [TestCase("\"\\u12G4\"", JsonErrorCode.InvalidEscape)]
        [TestCase("\"\\U0041\"", JsonErrorCode.InvalidEscape)]
        [TestCase("\"\\ud800\"", JsonErrorCode.InvalidSurrogate)]
        [TestCase("\"\\udc00\"", JsonErrorCode.InvalidSurrogate)]
        [TestCase("\"\\udc00\\ud800\"", JsonErrorCode.InvalidSurrogate)]
        [TestCase("\"\\ud800\\u0041\"", JsonErrorCode.InvalidSurrogate)]
        [TestCase("+1", JsonErrorCode.UnexpectedCharacter)]
        [TestCase("01", JsonErrorCode.InvalidNumber)]
        [TestCase("1.", JsonErrorCode.InvalidNumber)]
        [TestCase(".5", JsonErrorCode.UnexpectedCharacter)]
        [TestCase("1e", JsonErrorCode.InvalidNumber)]
        [TestCase("-", JsonErrorCode.InvalidNumber)]
        [TestCase("NaN", JsonErrorCode.UnexpectedCharacter)]
        [TestCase("Infinity", JsonErrorCode.UnexpectedCharacter)]
        [TestCase("0x10", JsonErrorCode.TrailingContent)]
        [TestCase("True", JsonErrorCode.UnexpectedCharacter)]
        [TestCase("nul", JsonErrorCode.InvalidLiteral)]
        [TestCase("'a'", JsonErrorCode.UnexpectedCharacter)]
        [TestCase("{a:1}", JsonErrorCode.UnexpectedCharacter)]
        [TestCase("{} {}", JsonErrorCode.TrailingContent)]
        [TestCase("", JsonErrorCode.UnexpectedEnd)]
        [TestCase("[1, 2", JsonErrorCode.UnexpectedEnd)]
        [TestCase("\"open", JsonErrorCode.UnexpectedEnd)]
        public void Rejects_invalid_json_without_repair(string text, JsonErrorCode expected)
        {
            Assert.AreEqual(expected, ScanError(text));
        }

        [Test]
        public void Rejects_literal_lone_surrogates_in_strings()
        {
            // Built at runtime: NUnit test-case arguments cannot carry a lone surrogate intact.
            Assert.AreEqual(JsonErrorCode.InvalidSurrogate, ScanError(new string(new[] { '"', (char)0xD800, '"' })));
            Assert.AreEqual(JsonErrorCode.InvalidSurrogate, ScanError(new string(new[] { '"', (char)0xDC00, '"' })));
            Assert.AreEqual(JsonErrorCode.InvalidSurrogate, ScanError(new string(new[] { '"', (char)0xDC00, (char)0xD800, '"' })));
        }

        [Test]
        public void Rejects_utf8_byte_order_mark_and_invalid_utf8_at_the_io_boundary()
        {
            Assert.IsFalse(JsonScanner.TryDecodeUtf8(new byte[] { 0xEF, 0xBB, 0xBF, (byte)'{', (byte)'}' }, out _, out var bom));
            Assert.AreEqual(JsonErrorCode.ByteOrderMark, bom.Code);

            Assert.IsFalse(JsonScanner.TryDecodeUtf8(new byte[] { (byte)'"', 0xC3, 0x28, (byte)'"' }, out _, out var invalid));
            Assert.AreEqual(JsonErrorCode.InvalidUtf8, invalid.Code);

            Assert.IsTrue(JsonScanner.TryDecodeUtf8(Encoding.UTF8.GetBytes("\"я\""), out var text, out _));
            Assert.AreEqual("\"я\"", text);
        }

        [Test]
        public void Depth_limit_is_thirty_two()
        {
            Assert.AreEqual(JsonErrorCode.None, ScanError(new string('[', 32) + new string(']', 32)));
            Assert.AreEqual(JsonErrorCode.DepthExceeded, ScanError(new string('[', 33) + new string(']', 33)));
            Assert.AreEqual(JsonErrorCode.DepthExceeded, ScanError(string.Concat(Enumerable.Repeat("{\"a\":", 33)) + "1" + new string('}', 33)));
        }

        [Test]
        public void Default_limits_match_the_specification()
        {
            Assert.AreEqual(32, JsonLimits.Default.MaxDepth);
            Assert.AreEqual(4 * 1024 * 1024, JsonLimits.Default.MaxDocumentLength);
            Assert.AreEqual(65536, JsonLimits.Default.MaxStringLength);
        }

        [Test]
        public void Document_size_limit_is_checked_before_scanning()
        {
            var limits = new JsonLimits(32, 8, 65536);
            Assert.AreEqual(JsonErrorCode.None, ScanError("[1,2,3] ", limits));
            Assert.AreEqual(JsonErrorCode.DocumentTooLarge, ScanError("[1,2,3,4]", limits));
        }

        [Test]
        public void String_limit_counts_decoded_utf16_units()
        {
            var limits = new JsonLimits(32, 1024, 4);
            Assert.AreEqual(JsonErrorCode.None, ScanError("\"abcd\"", limits));
            Assert.AreEqual(JsonErrorCode.None, ScanError("\"\\u0061\\u0062\\u0063\\u0064\"", limits));
            Assert.AreEqual(JsonErrorCode.None, ScanError("\"ab\\ud83d\\ude00\"", limits));
            Assert.AreEqual(JsonErrorCode.StringTooLong, ScanError("\"abcde\"", limits));
            Assert.AreEqual(JsonErrorCode.StringTooLong, ScanError("\"abc\\ud83d\\ude00\"", limits));
        }

        [Test]
        public void Duplicate_names_are_rejected_only_where_requested_and_only_at_that_level()
        {
            const string text = "{\"a\":{\"x\":1,\"x\":2},\"b\":1,\"\\u0062\":2}";
            Assert.IsTrue(JsonScanner.TryScan(text, JsonLimits.Default, out var root, out _));

            Assert.IsFalse(JsonScanner.TryReadObject(text, root, true, out _, out var error));
            Assert.AreEqual(JsonErrorCode.DuplicateKey, error.Code);

            Assert.IsTrue(JsonScanner.TryReadObject(text, root, false, out var members, out _));
            Assert.AreEqual(3, members.Count);
            Assert.AreEqual("\\u0062", members[2].RawName(text));
            Assert.AreEqual("b", members[2].Name);
        }

        [Test]
        public void Spans_are_exact_raw_slices()
        {
            const string text = "{ \"n\" : 1.10 , \"o\" : { \"b\" : 1e2 } }";
            JsonScanner.TryScan(text, JsonLimits.Default, out var root, out _);
            JsonScanner.TryReadObject(text, root, true, out var members, out _);

            Assert.AreEqual("1.10", members[0].Value.Slice(text));
            Assert.AreEqual("{ \"b\" : 1e2 }", members[1].Value.Slice(text));
        }

        [TestCase("q\"b\\s/", "\"q\\\"b\\\\s/\"")]
        [TestCase("\b\f\n\r\t", "\"\\b\\f\\n\\r\\t\"")]
        [TestCase("\u0001\u001f", "\"\\u0001\\u001f\"")]
        [TestCase("é中\U0001F600", "\"é中\U0001F600\"")]
        public void Writer_escapes_canonically(string value, string expected)
        {
            var builder = new StringBuilder();
            JsonWriter.AppendString(builder, value);
            Assert.AreEqual(expected, builder.ToString());
        }

        [Test]
        public void Scanner_agrees_with_reference_parser_on_generated_documents()
        {
            for (var seed = 0; seed < 400; seed++)
            {
                var text = new RandomJson(seed).Value();

                Assert.IsTrue(JsonScanner.TryScan(text, JsonLimits.Default, out var root, out var error),
                    $"seed {seed}: scanner rejected valid JSON ({error}): {text}");

                var ours = ToModel(text, root);
                var reference = FromNewtonsoft(ParseWithNewtonsoft(text));
                AssertSameModel(reference, ours, $"seed {seed} $");
            }
        }

        [Test]
        public void Written_strings_are_read_back_identically_by_both_parsers()
        {
            for (var seed = 0; seed < 200; seed++)
            {
                var decoded = RandomJson.Decode(new RandomJson(seed).StringBody());
                var builder = new StringBuilder();
                JsonWriter.AppendString(builder, decoded);
                var text = builder.ToString();

                Assert.IsTrue(JsonScanner.TryScan(text, JsonLimits.Default, out var span, out _), $"seed {seed}");
                Assert.AreEqual(decoded, JsonScanner.DecodeString(text, span), $"seed {seed}");
                Assert.AreEqual(decoded, (string)ParseWithNewtonsoft(text), $"seed {seed}");
            }
        }

        private static JToken ParseWithNewtonsoft(string text)
        {
            // Newtonsoft types are fully qualified: its JsonWriter would clash with ours.
            using (var reader = new Newtonsoft.Json.JsonTextReader(new StringReader(text))
                   {
                       DateParseHandling = Newtonsoft.Json.DateParseHandling.None,
                       FloatParseHandling = Newtonsoft.Json.FloatParseHandling.Decimal,
                   })
            {
                return JToken.ReadFrom(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            }
        }

        private static object ToModel(string text, JsonSpan span)
        {
            switch (span.Kind)
            {
                case JsonKind.Object:
                    JsonScanner.TryReadObject(text, span, false, out var members, out _);
                    return members.ToDictionary(m => m.Name, m => ToModel(text, m.Value));
                case JsonKind.Array:
                    return JsonScanner.ReadArray(text, span).Select(item => ToModel(text, item)).ToList();
                case JsonKind.String:
                    return JsonScanner.DecodeString(text, span);
                case JsonKind.Number:
                    return decimal.Parse(span.Slice(text), NumberStyles.Float, CultureInfo.InvariantCulture);
                case JsonKind.True:
                    return true;
                case JsonKind.False:
                    return false;
                default:
                    return null;
            }
        }

        private static object FromNewtonsoft(JToken token)
        {
            switch (token)
            {
                case JObject obj:
                    return obj.Properties().ToDictionary(p => p.Name, p => FromNewtonsoft(p.Value));
                case JArray array:
                    return array.Select(FromNewtonsoft).ToList();
                case JValue value when value.Type == JTokenType.String:
                    return (string)value.Value;
                case JValue value when value.Type == JTokenType.Integer || value.Type == JTokenType.Float:
                    return System.Convert.ToDecimal(value.Value, CultureInfo.InvariantCulture);
                case JValue value when value.Type == JTokenType.Boolean:
                    return (bool)value.Value;
                default:
                    return null;
            }
        }

        private static void AssertSameModel(object expected, object actual, string path)
        {
            switch (expected)
            {
                case Dictionary<string, object> expectedObject:
                    var actualObject = actual as Dictionary<string, object>;
                    Assert.IsNotNull(actualObject, $"{path}: expected object");
                    CollectionAssert.AreEquivalent(expectedObject.Keys, actualObject.Keys, $"{path}: member names");
                    foreach (var pair in expectedObject) AssertSameModel(pair.Value, actualObject[pair.Key], $"{path}.{pair.Key}");
                    break;
                case List<object> expectedArray:
                    var actualArray = actual as List<object>;
                    Assert.IsNotNull(actualArray, $"{path}: expected array");
                    Assert.AreEqual(expectedArray.Count, actualArray.Count, $"{path}: length");
                    for (var i = 0; i < expectedArray.Count; i++) AssertSameModel(expectedArray[i], actualArray[i], $"{path}[{i}]");
                    break;
                default:
                    Assert.AreEqual(expected, actual, path);
                    break;
            }
        }
    }
}
