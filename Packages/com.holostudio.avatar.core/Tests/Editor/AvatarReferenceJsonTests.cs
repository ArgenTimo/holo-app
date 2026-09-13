using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Holostudio.Avatar.Core.Serialization;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace Holostudio.Avatar.Core.Tests
{
    // 03 §3.3.1: avatar reference wire format v1 and its round-trip guarantee.
    public sealed class AvatarReferenceJsonTests
    {
        private const string SpecExample =
            "{\n  \"ref_version\": 1,\n  \"source\": \"baked\",\n  \"character_id\": \"hc_012\",\n" +
            "  \"outfit_id\": \"hc_012_casual\",\n  \"pose_id\": \"pose_stand_03\",\n  \"parameters\": null\n}";

        private static AvatarReference ParseValid(string json)
        {
            var result = AvatarReferenceJson.Parse(json);
            Assert.IsTrue(result.IsValid, $"{result.Error} {result.Detail}");
            return result.Value;
        }

        [Test]
        public void Specification_example_parses_and_writes_canonically()
        {
            var reference = ParseValid(SpecExample);

            Assert.AreEqual(1, reference.FormatVersion);
            Assert.IsFalse(reference.IsReadOnly);
            Assert.AreEqual("baked", reference.Source.Value);
            Assert.AreEqual("hc_012", reference.Character.Value);
            Assert.AreEqual("hc_012_casual", reference.Outfit.Value);
            Assert.AreEqual("pose_stand_03", reference.Pose.Value);
            Assert.AreEqual("null", reference.Parameters?.Text);
            Assert.AreEqual(
                "{\"ref_version\":1,\"source\":\"baked\",\"character_id\":\"hc_012\",\"outfit_id\":\"hc_012_casual\",\"pose_id\":\"pose_stand_03\",\"parameters\":null}",
                AvatarReferenceJson.Write(reference));
        }

        [Test]
        public void Absent_parameters_stay_absent()
        {
            var reference = ParseValid("{\"pose_id\":\"p\",\"outfit_id\":\"o\",\"character_id\":\"c\",\"source\":\"s\",\"ref_version\":1}");

            Assert.IsNull(reference.Parameters);
            Assert.AreEqual("{\"ref_version\":1,\"source\":\"s\",\"character_id\":\"c\",\"outfit_id\":\"o\",\"pose_id\":\"p\"}",
                AvatarReferenceJson.Write(reference));
        }

        [Test]
        public void Unknown_members_and_parameters_are_preserved_byte_for_byte()
        {
            const string parameters = "{ \"height\" : 1.10 , \"list\":[1e2 ,  -0.0E+1] }";
            const string extra = "[ \"a\" ,{\"z\":1,\"y\":2} ]";
            var json = "{\"ref_version\":1,\"x-later\":" + extra + ",\"source\":\"baked\",\"character_id\":\"c\"," +
                       "\"outfit_id\":\"o\",\"pose_id\":\"p\",\"parameters\":" + parameters + ",\"n\\u0061me\":  7.50  }";

            var written = AvatarReferenceJson.Write(ParseValid(json));

            StringAssert.EndsWith(",\"parameters\":" + parameters + ",\"x-later\":" + extra + ",\"n\\u0061me\":7.50}", written);
        }

        [Test]
        public void Known_member_spelled_with_escapes_is_recognised_and_canonicalised()
        {
            var reference = ParseValid("{\"ref_version\":1,\"source\":\"s\",\"character_id\":\"c\",\"outfit_id\":\"o\",\"pose\\u005fid\":\"p\\u0031\"}");

            Assert.AreEqual("p1", reference.Pose.Value);
            CollectionAssert.IsEmpty(reference.UnknownMembers);
        }

        [TestCase("{\"ref_version\":1,\"ref_version\":1,\"source\":\"s\",\"character_id\":\"c\",\"outfit_id\":\"o\",\"pose_id\":\"p\"}")]
        [TestCase("{\"ref_version\":1,\"source\":\"s\",\"character_id\":\"c\",\"outfit_id\":\"o\",\"pose_id\":\"a\",\"pose\\u005fid\":\"b\"}")]
        [TestCase("{\"ref_version\":1,\"source\":\"s\",\"character_id\":\"c\",\"outfit_id\":\"o\",\"pose_id\":\"p\",\"x\":1,\"x\":2}")]
        public void Duplicate_keys_are_rejected(string json)
        {
            Assert.AreEqual(AvatarReferenceError.DuplicateKey, AvatarReferenceJson.Parse(json).Error);
        }

        [Test]
        public void Duplicate_keys_inside_opaque_values_are_carried_untouched()
        {
            var json = "{\"ref_version\":1,\"source\":\"s\",\"character_id\":\"c\",\"outfit_id\":\"o\",\"pose_id\":\"p\",\"parameters\":{\"k\":1,\"k\":2}}";

            StringAssert.EndsWith("\"parameters\":{\"k\":1,\"k\":2}}", AvatarReferenceJson.Write(ParseValid(json)));
        }

        [Test]
        public void Newer_version_loads_read_only_and_is_preserved_on_write()
        {
            const string json = "{\"ref_version\":7,\"source\":\"s\",\"character_id\":\"c\",\"outfit_id\":\"o\",\"pose_id\":\"p\",\"future\":{\"a\":true}}";
            var reference = ParseValid(json);

            Assert.IsTrue(reference.IsReadOnly);
            Assert.IsFalse(reference.TryWithPose(new PoseId("other"), out var modified));
            Assert.IsNull(modified);
            Assert.AreEqual("{\"ref_version\":7,\"source\":\"s\",\"character_id\":\"c\",\"outfit_id\":\"o\",\"pose_id\":\"p\",\"future\":{\"a\":true}}",
                AvatarReferenceJson.Write(reference));
        }

        [Test]
        public void Modified_copy_keeps_unknown_members()
        {
            var reference = ParseValid("{\"ref_version\":1,\"source\":\"s\",\"character_id\":\"c\",\"outfit_id\":\"o\",\"pose_id\":\"p\",\"keep\":[1]}");

            Assert.IsTrue(reference.TryWithOutfit(new OutfitId("o2"), out var changed));
            Assert.AreEqual("{\"ref_version\":1,\"source\":\"s\",\"character_id\":\"c\",\"outfit_id\":\"o2\",\"pose_id\":\"p\",\"keep\":[1]}",
                AvatarReferenceJson.Write(changed));
        }

        [TestCase("{\"source\":\"s\",\"character_id\":\"c\",\"outfit_id\":\"o\",\"pose_id\":\"p\"}", AvatarReferenceError.MissingKey, "ref_version")]
        [TestCase("{\"ref_version\":1,\"character_id\":\"c\",\"outfit_id\":\"o\",\"pose_id\":\"p\"}", AvatarReferenceError.MissingKey, "source")]
        [TestCase("{\"ref_version\":1,\"source\":\"s\",\"outfit_id\":\"o\",\"pose_id\":\"p\"}", AvatarReferenceError.MissingKey, "character_id")]
        [TestCase("{\"ref_version\":1,\"source\":\"s\",\"character_id\":\"c\",\"pose_id\":\"p\"}", AvatarReferenceError.MissingKey, "outfit_id")]
        [TestCase("{\"ref_version\":1,\"source\":\"s\",\"character_id\":\"c\",\"outfit_id\":\"o\"}", AvatarReferenceError.MissingKey, "pose_id")]
        [TestCase("{\"ref_version\":\"1\",\"source\":\"s\",\"character_id\":\"c\",\"outfit_id\":\"o\",\"pose_id\":\"p\"}", AvatarReferenceError.WrongType, "ref_version")]
        [TestCase("{\"ref_version\":1,\"source\":1,\"character_id\":\"c\",\"outfit_id\":\"o\",\"pose_id\":\"p\"}", AvatarReferenceError.WrongType, "source")]
        [TestCase("{\"ref_version\":1,\"source\":\"s\",\"character_id\":null,\"outfit_id\":\"o\",\"pose_id\":\"p\"}", AvatarReferenceError.WrongType, "character_id")]
        [TestCase("{\"ref_version\":1,\"source\":\"s\",\"character_id\":\"\",\"outfit_id\":\"o\",\"pose_id\":\"p\"}", AvatarReferenceError.EmptyValue, "character_id")]
        [TestCase("{\"ref_version\":1,\"source\":\"s\",\"character_id\":\"c\",\"outfit_id\":\"\",\"pose_id\":\"p\"}", AvatarReferenceError.EmptyValue, "outfit_id")]
        [TestCase("{\"ref_version\":1,\"source\":\"s\",\"character_id\":\"c\",\"outfit_id\":\"o\",\"pose_id\":\"\"}", AvatarReferenceError.EmptyValue, "pose_id")]
        public void Invalid_reference_reports_error_and_key(string json, AvatarReferenceError error, string key)
        {
            var result = AvatarReferenceJson.Parse(json);

            Assert.AreEqual(error, result.Error);
            Assert.AreEqual(key, result.Detail);
            Assert.IsNull(result.Value);
        }

        [TestCase("0")]
        [TestCase("-1")]
        [TestCase("1.0")]
        [TestCase("1e0")]
        [TestCase("9999999999")]
        public void Version_must_be_a_positive_integer(string version)
        {
            var json = "{\"ref_version\":" + version + ",\"source\":\"s\",\"character_id\":\"c\",\"outfit_id\":\"o\",\"pose_id\":\"p\"}";

            Assert.AreEqual(AvatarReferenceError.BadVersion, AvatarReferenceJson.Parse(json).Error);
        }

        [TestCase(null, AvatarReferenceError.MalformedJson)]
        [TestCase("", AvatarReferenceError.MalformedJson)]
        [TestCase("[]", AvatarReferenceError.NotAnObject)]
        [TestCase("{\"ref_version\":1,}", AvatarReferenceError.MalformedJson)]
        public void Non_reference_input_is_invalid(string json, AvatarReferenceError error)
        {
            Assert.AreEqual(error, AvatarReferenceJson.Parse(json).Error);
        }

        [Test]
        public void Parse_never_throws_on_truncated_or_mutated_input()
        {
            var valid = AvatarReferenceJson.Write(ParseValid(SpecExample.Replace("null", "{\"a\":[1,\"\\u00e9\"]}")));
            var random = new Random(1234);

            for (var length = 0; length <= valid.Length; length++)
                Assert.DoesNotThrow(() => AvatarReferenceJson.Parse(valid.Substring(0, length)));

            for (var i = 0; i < 2000; i++)
            {
                var chars = valid.ToCharArray();
                chars[random.Next(chars.Length)] = (char)random.Next(0, 0x10000);
                var mutated = new string(chars);
                Assert.DoesNotThrow(() => AvatarReferenceJson.Parse(mutated), mutated);
            }
        }

        [Test]
        public void Write_refuses_opaque_text_that_is_not_one_json_value()
        {
            var reference = new AvatarReference(1, new AvatarSourceId("s"), new CharacterId("c"), new OutfitId("o"),
                new PoseId("p"), new OpaqueJson("{\"a\":1} {\"b\":2}"), null);

            Assert.Throws<ArgumentException>(() => AvatarReferenceJson.Write(reference));
        }

        [Test]
        public void Written_format_is_a_fixed_point_on_generated_references()
        {
            for (var seed = 0; seed < 500; seed++)
            {
                var generated = GeneratedReference.Create(seed);

                var r0 = AvatarReferenceJson.Parse(generated.Json);
                Assert.IsTrue(r0.IsValid, $"seed {seed}: {r0.Error} {r0.Detail}\n{generated.Json}");

                var f1 = AvatarReferenceJson.Write(r0.Value);
                var r1 = AvatarReferenceJson.Parse(f1);
                Assert.IsTrue(r1.IsValid, $"seed {seed}: first write is not readable: {r1.Error} {r1.Detail}\n{f1}");
                var f2 = AvatarReferenceJson.Write(r1.Value);
                Assert.AreEqual(f1, f2, $"seed {seed}: format is not a fixed point");

                Assert.AreEqual(generated.Parameters, r0.Value.Parameters?.Text, $"seed {seed}: parameters");
                CollectionAssert.AreEqual(generated.Unknown.Select(u => u.RawName), r0.Value.UnknownMembers.Select(u => u.RawName), $"seed {seed}: names");
                CollectionAssert.AreEqual(generated.Unknown.Select(u => u.RawValue), r0.Value.UnknownMembers.Select(u => u.Value.Text), $"seed {seed}: values");

                var reference = JObject.Parse(generated.Json);
                Assert.AreEqual((string)reference["character_id"], r0.Value.Character.Value, $"seed {seed}: decoding disagrees with reference parser");
                Assert.AreEqual((string)reference["pose_id"], r0.Value.Pose.Value, $"seed {seed}: decoding disagrees with reference parser");
            }
        }

        private sealed class GeneratedReference
        {
            private static readonly HashSet<string> Known = new HashSet<string>
            {
                "ref_version", "source", "character_id", "outfit_id", "pose_id", "parameters",
            };

            public string Json { get; private set; }
            public string Parameters { get; private set; }
            public List<(string RawName, string RawValue)> Unknown { get; } = new List<(string, string)>();

            public static GeneratedReference Create(int seed)
            {
                var random = new RandomJson(seed);
                var generated = new GeneratedReference();
                var members = new List<(string Name, string Value, bool IsUnknown)>
                {
                    ("ref_version", random.Next(1, 4).ToString(), false),
                    ("source", random.StringLiteral(), false),
                    ("character_id", random.StringLiteral(1), false),
                    ("outfit_id", random.StringLiteral(1), false),
                    ("pose_id", random.StringLiteral(1), false),
                };

                if (random.Chance(60))
                {
                    generated.Parameters = random.Value();
                    members.Add(("parameters", generated.Parameters, false));
                }

                var names = new HashSet<string>(Known);
                var unknownCount = random.Next(0, 4);
                for (var i = 0; i < unknownCount; i++)
                {
                    var rawName = random.StringBody();
                    if (!names.Add(RandomJson.Decode(rawName))) continue;
                    members.Add((rawName, random.Value(), true));
                }

                var shuffled = members.OrderBy(_ => random.Next(0, 1000)).ToList();
                var builder = new StringBuilder("{").Append(random.Whitespace());
                for (var i = 0; i < shuffled.Count; i++)
                {
                    if (i > 0) builder.Append(',').Append(random.Whitespace());
                    var member = shuffled[i];
                    builder.Append('"').Append(member.Name).Append('"').Append(random.Whitespace()).Append(':')
                        .Append(random.Whitespace()).Append(member.Value).Append(random.Whitespace());
                    if (member.IsUnknown) generated.Unknown.Add((member.Name, member.Value));
                }

                generated.Json = builder.Append('}').ToString();
                return generated;
            }
        }
    }
}
