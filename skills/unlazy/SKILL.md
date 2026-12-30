---
name: unlazy
description: Enforces completion discipline for substantial autonomous work by writing acceptance gates before execution, decomposing work with the Depth Tree, running approved checks, and re-verifying evidence before reporting. Use when an agent faces a long or multi-part task, work that has returned half-done, an exhaustive audit or build, parallel leaves or pipelines, or explicit triggers such as /unlazy, $unlazy, "tree N", "gates", and "do not stop until it is done".
---

# Unlazy

Make incomplete work visible and make completion testable. Prove outcomes against a ledger instead of relying on a confident done report.

## Write gates before real work

For solo work, create `GATES.md` before implementing. State one observable outcome per gate. Give every runnable gate an indented `CHECK:` and `EXPECT:`; use a manual gate only when no command can decide the outcome.

Treat `CHECK:` as code. Parse it without running anything and review every command and called script.

Approve only commands you wrote or understand, then run them explicitly.

Count a runnable gate as met only when its process exits zero, its `EXPECT:` matches combined output, and its automatic evidence carries the current versioned definition digest. Missing, pending, handwritten, legacy, malformed, or definition-mismatched runnable evidence is unmet until the current definition passes.

Do not silently remove an impossible gate. Add `ABANDON: <id> <non-empty reason>` and surface it as a required handoff. Abandonment is terminal but never successful completion.

## Pick the smallest fitting mode

- **Solo:** Use one `GATES.md` for a focused task that fits one working session. For several independently required outcomes, reread the current request before completion and give each outcome or acceptance-changing constraint a gate or explicit handoff; a PLAN table is not required.
- **Orchestrated:** For a build or deep review, write the contract and tree before fan-out. Give every leaf and branch its own gates file.
- **Parallel:** Reconcile normalized set equality between planning and command-time authority before marking `READY` and claiming, then use a dispatch launch wave. Release leases after parent verification.

## Build the Depth Tree

1. Reread the original request and current amendments. Inventory every independently omittable outcome or acceptance-changing constraint in `PLAN.md` before splitting or dispatching.
2. Split at natural task boundaries. Use the requested depth only while each leaf remains a coherent deliverable.
3. Give each leaf a narrow contract, exact file ownership, and its own ledger.
4. Give each branch integration gates for child verification, interface compatibility, end-to-end behavior, and regressions.
5. Dispatch only leaves whose declared dependencies are verified and whose ownership claim succeeded.
6. Re-run each returned leaf's runnable gates with reverification; do not mistake status for re-execution.

## Work each leaf in four passes

1. Implement the complete deliverable. Leave no placeholders or deferred remainder.
2. Re-read it as a domain expert and replace the cheap version of each part.
3. Hunt correctness, integration, portability, performance, and evidence defects. Fix what you find.
4. Apply low-cost polish, then repeat until a full improvement pass finds nothing.

Finish a leaf only after the pass is clean and every gate is met with evidence.

## Author gates that can fail honestly

- Use a decisive success-only token and require both zero exit and `EXPECT:`.
- Exercise a negative check against a known positive control before trusting absence.
- Measure figures independently; do not copy a supplied number into `EXPECT:` as its own proof.
- Prefer portable scripts (Node, Python). Do not assume `grep`, `tail`, or `tr` exists on stock Windows.
- Re-run with the same declared shell and required toolchain. Treat an environment mismatch as a failed verification, not as evidence.

## Audit the final report

Re-read the current request, reconcile it against the plan inventory when present, and re-measure every number and completion claim immediately before reporting. Do not compose a done report while any required gate is unmet, abandoned, deferred, or awaiting an owner decision.
