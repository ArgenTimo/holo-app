# 0001 — Own strict JSON scanner in `avatar.core.serialization`

Date: 2026-09-13 · Status: accepted (owner approved)

## Context

The avatar reference must carry `parameters` and unknown members byte for byte
(`03` §3.3.1). The shared package must stay dependency-free for both projects.
The catalog manifest uses the same reader and arrives over the network.

## Decision

A small strict scanner that validates RFC 8259 JSON and returns raw text spans for
values, plus a writer. No object mapping. Conformance rules and limits are in
`03` §3.3.1a.

## Alternatives rejected

- **Newtonsoft.Json in the runtime assembly.** Does not expose raw value text, so
  byte-exact preservation needs workarounds (re-serialising `JToken`s changes
  number spelling and whitespace). Adds a runtime dependency to a shared package.
- **Unity `JsonUtility`.** Cannot represent unknown members at all.
- **System.Text.Json.** Not reliably available across Unity's scripting backends
  and profiles; also a dependency.

## Consequences

- We own a parser. Mitigated by strict rejection (no recovery), hard limits, a
  fixed-point property test, and differential tests against Newtonsoft in the
  test assembly only.
- Bad: any conformance bug is ours to find; the differential tests only cover
  valid input, so invalid-input handling rests on example tests.
