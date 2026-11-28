# 0001: Leave hidden properties out instead of nulling them

Status: accepted

## Context

When a tier may not see a property, the response still has to say something about it. There are two choices: write the property with null or its default value, or leave it out.

Writing a default looks harmless, but a hidden `bool` then reads as `false`, a hidden number as `0` and a hidden list as empty. A client can't tell "you may not see this" from a real value, and it will act on the wrong one. Null has the same problem for nullable properties, where null already means "no value".

## Decision

Hidden properties are removed from the System.Text.Json contract for that tier, so they don't appear in the JSON at all.

## Consequences

- Clients treat a missing property as "not on your tier". To show a lock or an upgrade hint, use the `TierFence-Withheld` response header or `TierPolicy.GetWithheldFeatures`.
- Client models must treat gated properties as optional.
- Removing a property from the contract also removes it for deserialization. For constructor-bound properties, as in positional records, deserialization throws. The per-tier options are therefore write-only: they refuse to deserialize fenced types, and requests are read with separate input types.
