using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

namespace Holostudio.Avatar.Core.Tests
{
    // 03 §3.2.2–3.2.5: registry contents and kinds, facet one-to-one rule, outputs are plain data.
    public sealed class CapabilityRegistryTests
    {
        private static readonly (string Id, CapabilityKind Kind)[] Expected =
        {
            ("garment.baked_sets", CapabilityKind.Descriptive),
            ("face.blink_texture", CapabilityKind.Descriptive),
            ("pose.library", CapabilityKind.Descriptive),
            ("material.skin_tint", CapabilityKind.Behavioral),
            ("cloth.secondary_motion", CapabilityKind.Descriptive),
            ("measure.metric", CapabilityKind.Descriptive),
            ("body.edit", CapabilityKind.Reserved),
            ("face.edit", CapabilityKind.Reserved),
            ("face.expressions", CapabilityKind.Reserved),
            ("garment.modular", CapabilityKind.Reserved),
            ("hair.slot", CapabilityKind.Reserved),
            ("pose.manual", CapabilityKind.Reserved),
            ("interact.hand", CapabilityKind.Reserved),
        };

        [Test]
        public void Registry_contains_exactly_the_documented_capabilities_with_their_kinds()
        {
            var registered = Capabilities.Registered.ToDictionary(c => c.Id, c => c.Kind);

            CollectionAssert.AreEquivalent(Expected.Select(e => e.Id), registered.Keys);
            foreach (var (id, kind) in Expected)
                Assert.AreEqual(kind, registered[id], id);
        }

        [Test]
        public void Registry_exposes_no_public_enumeration()
        {
            var enumerable = typeof(Capabilities)
                .GetMembers(BindingFlags.Public | BindingFlags.Static)
                .Where(m => m is PropertyInfo p && typeof(System.Collections.IEnumerable).IsAssignableFrom(p.PropertyType)
                            || m is MethodInfo method && typeof(System.Collections.IEnumerable).IsAssignableFrom(method.ReturnType)
                            || m is FieldInfo f && typeof(System.Collections.IEnumerable).IsAssignableFrom(f.FieldType))
                .Select(m => m.Name)
                .ToList();

            CollectionAssert.IsEmpty(enumerable);
        }

        [Test]
        public void TryParse_resolves_known_and_rejects_unknown_identifiers()
        {
            Assert.IsTrue(Capabilities.TryParse("material.skin_tint", out var tint));
            Assert.AreEqual(Capabilities.MaterialSkinTint, tint);
            Assert.IsFalse(Capabilities.TryParse("material.skin_tint.v2", out _));
            Assert.IsFalse(Capabilities.TryParse(null, out _));
        }

        [Test]
        public void Reserved_capability_parses_but_is_not_declarable()
        {
            Assert.IsTrue(Capabilities.TryParse("body.edit", out var bodyEdit));
            Assert.IsFalse(bodyEdit.IsDeclarable);
        }

        [Test]
        public void Capability_set_rejects_reserved_and_unregistered_capabilities()
        {
            Assert.Throws<ArgumentException>(() => new CapabilitySet(new[] { Capabilities.BodyEdit }));
            Assert.Throws<ArgumentException>(() => new CapabilitySet(new[] { default(Capability) }));
        }

        [Test]
        public void Capability_set_answers_membership_only()
        {
            var set = new CapabilitySet(new[] { Capabilities.PoseLibrary });

            Assert.IsTrue(set.Has(Capabilities.PoseLibrary));
            Assert.IsFalse(set.Has(Capabilities.MaterialSkinTint));
            Assert.IsFalse(CapabilitySet.Empty.Has(Capabilities.PoseLibrary));
        }

        [Test]
        public void Every_facet_is_governed_by_exactly_one_behavioral_capability()
        {
            foreach (var facet in FacetTypes())
            {
                var governedBy = facet.GetCustomAttributes(typeof(GovernedByAttribute), false).Cast<GovernedByAttribute>().ToList();
                Assert.AreEqual(1, governedBy.Count, $"{facet.FullName} must carry exactly one [GovernedBy]");
                Assert.IsTrue(Capabilities.TryParse(governedBy[0].CapabilityId, out var capability),
                    $"{facet.FullName} is governed by unknown capability '{governedBy[0].CapabilityId}'");
                Assert.AreEqual(CapabilityKind.Behavioral, capability.Kind,
                    $"{facet.FullName} is governed by {capability.Kind} capability '{capability.Id}'");
            }
        }

        [Test]
        public void Every_behavioral_capability_has_exactly_one_facet()
        {
            var facetsByCapability = FacetTypes()
                .SelectMany(f => f.GetCustomAttributes(typeof(GovernedByAttribute), false).Cast<GovernedByAttribute>()
                    .Select(a => (a.CapabilityId, Facet: f)))
                .ToLookup(x => x.CapabilityId, x => x.Facet);

            foreach (var capability in Capabilities.Registered.Where(c => c.Kind == CapabilityKind.Behavioral))
                Assert.AreEqual(1, facetsByCapability[capability.Id].Count(), $"behavioral '{capability.Id}' needs exactly one facet");
        }

        [Test]
        public void Output_types_are_plain_value_data()
        {
            var outputTypes = HolostudioTypes()
                .Where(t => !t.IsInterface && typeof(IDerivedOutput).IsAssignableFrom(t))
                .Concat(new[] { typeof(AvatarDimensions), typeof(BodyCapsule) });

            foreach (var type in outputTypes)
            {
                var methods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .Where(m => !m.IsSpecialName && m.Name != nameof(ToString) && m.Name != nameof(Equals) && m.Name != nameof(GetHashCode))
                    .Select(m => m.Name)
                    .ToList();
                CollectionAssert.IsEmpty(methods, $"{type.Name} has methods; an output with behaviour is a facet in disguise");
                CollectionAssert.IsEmpty(type.GetEvents(), $"{type.Name} has events");

                var delegateMembers = type.GetProperties().Select(p => p.PropertyType)
                    .Concat(type.GetFields().Select(f => f.FieldType))
                    .Where(t => typeof(Delegate).IsAssignableFrom(t));
                CollectionAssert.IsEmpty(delegateMembers, $"{type.Name} carries callbacks");
            }
        }

        [Test]
        public void Governed_outputs_are_gated_by_non_behavioral_capabilities()
        {
            foreach (var type in HolostudioTypes().Where(t => !t.IsInterface && typeof(IDerivedOutput).IsAssignableFrom(t)))
            {
                var governedBy = type.GetCustomAttributes(typeof(GovernedByAttribute), false).Cast<GovernedByAttribute>().ToList();
                Assert.AreEqual(1, governedBy.Count, $"{type.Name} must carry exactly one [GovernedBy]");
                Assert.IsTrue(Capabilities.TryParse(governedBy[0].CapabilityId, out var capability));
                Assert.AreNotEqual(CapabilityKind.Behavioral, capability.Kind, $"{type.Name} is gated by a behavioral capability");
            }
        }

        private static IEnumerable<Type> FacetTypes() =>
            HolostudioTypes().Where(t => t.IsInterface && t != typeof(IAvatarFacet) && typeof(IAvatarFacet).IsAssignableFrom(t));

        private static IEnumerable<Type> HolostudioTypes() =>
            AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => a.GetName().Name.StartsWith("Holostudio.", StringComparison.Ordinal)
                            && !a.GetName().Name.EndsWith(".Tests", StringComparison.Ordinal))
                .SelectMany(a => a.GetTypes());
    }
}
