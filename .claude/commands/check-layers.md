---
description: Run the pre-merge reviews on the current branch's diff against master
argument-hint: [optional scope hint — file, folder, or note]
---

Invoke the **architecture-reviewer** subagent in **code mode** against the current branch's diff (`git diff origin/master...HEAD`), and the **bug-reviewer** subagent on the same diff, in parallel. When the branch changes no production C# (nothing under `Core/`, `Server/` or `Hedron.Web/`), run only the architecture-reviewer, in **light mode**.

Scope hint from the user (focus here if given; otherwise review the full diff): $ARGUMENTS

Each agent follows its own definition — its workflow, the [`docs/architecture/checklist.md`](../../docs/architecture/checklist.md) invariants, and its output format are authoritative. This command is a thin wrapper and deliberately does not restate them.
