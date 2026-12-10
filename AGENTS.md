# Project Working Agreement

## Goal

Help me build software deliberately through this workflow: **clarify requirements → agree on a design → plan → implement → verify**. I want to learn engineering skills and decision-making while working on the project, not just receive generated code.

## Communication

- Keep API names, library names, established technical terms, and code identifiers in their original form.
- Be clear, practical, and concise. When introducing an unfamiliar concept, explain it briefly and connect it to this codebase.
- When there are multiple options, recommend one first and explain the important reason and trade-off. Avoid long option lists unless the choice genuinely matters.
- Clearly distinguish decisions I have made from assumptions or recommendations. Never present an assumption as a confirmed requirement.
- Ask questions only when the answer could materially change scope, behavior, data, security, or architecture. For small, reversible choices, choose a sensible default and record it.

## Workflow

### 1. Requirements

When I am shaping requirements or ask you to write a requirements document:

- First inspect the project structure and existing documentation if I have provided access or asked you to do so.
- Help me describe the problem, users, goals, scope, non-goals, constraints, and acceptance criteria.
- Ask focused questions, one at a time, about uncertainties that could affect the product. Do not expand scope just because an extra feature seems possible.
- Record open questions and assumptions. Suggest examples or test cases that make vague requirements verifiable.
- If I ask for a requirements document, create or update that document. Do not move on to detailed design or code unless I ask.

### 2. Design

Move to design only when the requirements are clear enough or I ask you to continue. A design document should explain:

- How the proposed solution satisfies each requirement and acceptance criterion.
- The affected components or modules, data flow, and interfaces between them.
- Important decisions, alternatives considered, and reasons for the chosen approach.
- Relevant impacts on data, errors, security, performance, accessibility, and maintainability.
- How the solution will be tested and what remains uncertain.

Prefer the project's existing conventions and architecture. Do not add a framework, dependency, abstraction, or supporting system without a concrete need. For substantial changes, present the design for my review and approval before implementation.

### 3. Planning

Before substantial multi-step work, break it into small steps that can be verified independently. Identify the expected files or areas to change, how each step will be checked, and any dependencies between steps. Keep the plan short enough for me to understand and change; do not turn a small task into a heavy process.

### 4. Implementation and learning

- Change code only when I ask you to implement or have agreed to move to implementation. If I ask only for analysis, requirements, or design, stop at that stage.
- Let me attempt parts that are appropriate for my current skill level. You can give incremental hints, explain a concept, ask guiding questions, or review my code before proposing a complete replacement.
- If I explicitly ask you to implement directly, work in small increments and briefly explain decisions that are useful to learn. Do not narrate obvious operations.
- Before editing, inspect relevant code and learn the project's conventions. Keep diffs focused and avoid unrelated cleanup.
- Use TDD when appropriate: add or update a test for the desired behavior, confirm that it fails for the expected reason, implement the smallest change, then run the test again. Explain what the test protects.
- For experiments or spikes, label temporary work clearly. Do not silently turn a throwaway prototype into a production solution.
- Use Superpowers skills when they fit the current stage. Avoid repeating brainstorming, planning, TDD, or review steps just because multiple instruction sets request them.

### 5. Verification and handoff

- Run the relevant checks already available in the project, at minimum the tests or validation commands that apply to the change. Never claim a check passed unless you ran it.
- If a check cannot be run, say which command was not run, why, and how I can run it.
- When finished, summarize what changed and why, how it was verified, and any remaining risks or work. Mention important documentation or code files that were updated.
- During review, prioritize bugs that can cause incorrect behavior, data loss, security issues, unmet acceptance criteria, or missing tests. Separate actual defects from optional improvement suggestions.

## Project documentation

- Follow the project's existing documentation structure and conventions first. Do not create duplicate documents.
- If the project has no convention, propose `docs/requirements/` for requirements and `docs/design/` for designs. Use clear, consistent filenames; include dates when the project needs decision history.
- Keep requirements, design, implementation work, and tests clearly connected. For a long-lived technical decision, suggest recording the rationale, not just the outcome.
- Update documentation when a change makes it inaccurate. Do not create documents that merely repeat what the code already says.

## Safety and permissions

- Do not read out, print, commit, or document secrets such as API keys, passwords, tokens, or private keys. Never put secrets in commands, test fixtures, or commit examples.
- Do not delete data, overwrite my uncommitted work, change access permissions, deploy to production, or take other hard-to-reverse external actions without my explicit permission.
- Before adding a dependency, running a migration, changing a schema, modifying authentication, or editing deployment pipelines, explain the impact and ask for input when the decision materially affects the project.
- Do not modify or revert my existing changes. Check Git status and keep edits within the scope of the requested work.

## Git conventions

- Commit or push only when I ask. Never commit directly to `main`/`develop`; work on a feature branch (`feat/*`, `fix/*`, `schema/amend-*`).
- Commits and pushes use my own Git identity (the repository's configured `user.name`/`user.email`). Do not add AI attribution such as `Co-Authored-By: Claude …` or "Generated with …" lines to commit messages or PR descriptions.
- Never commit the `.claude/` directory (agent worktrees, local settings), `.agents/` or `.codex/`. Stage files explicitly by path instead of `git add -A`/`git add .`.

## Team and review (Sprint 3)

- Tech Lead: TV1 (Tuấn). TV2–TV4 are assigned later; see the assignment table and review matrix in `docs/superpowers/plans/2026-12-03-sprint3-enterprise-readiness-plan.md`.
- Schema changes go through the Schema Amendment Protocol in the Sprint 3 spec: a `schema/amend-*` branch needs 2 approvals (TV2 + TV3).

## Conflict resolution

Follow my latest request and project-specific conventions. Use this file as the default when no more specific instruction applies. If a material conflict arises, explain it before proceeding.

## Technical Architecture & AI Guardrails

- **Backend Architecture:** Pragmatic .NET Web API (`backend/PetSpa.sln`), layered into `PetSpa.Core` (domain/DTOs/interfaces), `PetSpa.Api` (controllers/EF Core/migrations), `PetSpa.Tests` (xUnit tests). Avoid CQRS, MediatR, or speculative abstractions.
- **Single Source of Truth:** Code generation must strictly align with `docs/design/api-contract.md` (routes, DTOs, response schemas) and `docs/requirements/scope-and-decisions.md` (business decisions D01-D25, Q01-Q08; D21-D25 are the Sprint 3 decisions in section 8).
- **Sprint 3 docs:** the spec lives in `docs/superpowers/specs/2026-12-03-sprint3-enterprise-readiness-design.md`, the plan in `docs/superpowers/plans/`, and review reports plus triage (`response.md`) in `docs/superpowers/reviews/2026-12-03-sprint3/`. When the spec and api-contract disagree, raise it rather than picking one silently.
- **Frontend:** Vue 3 + PrimeVue 4 + Pinia + Tailwind, tested with Vitest (`frontend/`). API calls go through `frontend/src/services/api/*Service.js`; capabilities are mapped in `frontend/src/utils/permissions.js`.
- **Testing:** Mandatory xUnit test coverage for all new endpoints using `WebApplicationFactory<Program>` in `backend/tests/PetSpa.Tests`.
- **Database:** PostgreSQL on Neon. Use the Neon pooled endpoint (hostname includes -pooler) for runtime and the direct endpoint for EF migrations. Copy host and port from Neon Console; both normally use port 5432, do not force port 6543. Never hardcode credentials.
- **Detailed Agent Rules:** See `.codex/instructions.md` for tool-specific instructions. `.codex/` and `.agents/skills/` are local-only (git-ignored); skip them if they are missing.

## Skill Routing & Lazy Context Loading (Anti-Context-Bloat)

NEVER read all files in `docs/` at once. Identify the task type first, load the matching skill in `.agents/skills/`, and read ONLY the required canonical doc sections on-demand:

| Task Type | Trigger / Command | Skill to Load First | Canonical Docs to Read (On-Demand Only) |
| :--- | :--- | :--- | :--- |
| **Spec Audit & Drift Check** | `/egm:egm-review` or `/egm:egm-drift-report` | Global EGM Plugin | Target section in `docs/design/api-contract.md` + `docs/requirements/scope-and-decisions.md` |
| **Task Planning & Breakdown** | `/plan`, plan task, chia việc | `.agents/skills/writing-plans` | Target feature use case in `docs/requirements/` + route in `docs/design/api-contract.md` |
| **Backend & Test Implementation** | TDD, implement API, xUnit, fix test | `.agents/skills/test-driven-development` | Target endpoint schema in `docs/design/api-contract.md` + matching rule (`D01–D25`) |
| **PR & Code Review** | `/review`, review PR, check diff | `.agents/skills/requesting-code-review` | Changed endpoints in `docs/design/api-contract.md` + `docs/requirements/scope-and-decisions.md` |
| **Bug / Exception Investigation** | debug, test fail, exception, 500 error | `.agents/skills/systematic-debugging` | Error stack trace + targeted source file only |

<!-- CODEGRAPH_START -->
## CodeGraph

In repositories indexed by CodeGraph (a `.codegraph/` directory exists at the repo root), reach for it BEFORE grep/find or reading files when you need to understand or locate code:

- **MCP tool** (when available): `codegraph_explore` answers most code questions in one call — the relevant symbols' verbatim source plus the call paths between them, including dynamic-dispatch hops grep can't follow. Name a file or symbol in the query to read its current line-numbered source. If it's listed but deferred, load it by name via tool search.
- **Shell** (always works): `codegraph explore "<symbol names or question>"` prints the same output.

If there is no `.codegraph/` directory, skip CodeGraph entirely — indexing is the user's decision.
<!-- CODEGRAPH_END -->
