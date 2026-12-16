---
description: World prose agent — interview the world's voice, brief an area, or draft/re-theme world prose for approval and apply it through the builder verbs
argument-hint: interview | brief <areaId> | re-theme <areaId> [override] | write <areaId> [what to write]
---

Run the **write-world-prose** skill ([`.claude/skills/write-world-prose/SKILL.md`](../skills/write-world-prose/SKILL.md)) with: $ARGUMENTS

Follow the skill definition exactly: its layering and personal-style lookup, the standard it checks against ([`docs/design/world-prose-standards.md`](../../docs/design/world-prose-standards.md)), its draft → per-item approval → apply flow through the committed driver, and its report. This command is a thin wrapper and deliberately does not restate them.
