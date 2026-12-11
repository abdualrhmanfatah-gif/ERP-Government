# AGENTS.md

## Stack

- **Backend:** .NET 10 (SDK pinned in `global.json`; Nullable, ImplicitUsings, `TreatWarningsAsErrors`)
- **Frontend:** React 19 + Vite 8 + TypeScript 5.9 + Tailwind 3 + shadcn/ui — Arabic-first RTL UI with light/dark mode (IBM Plex Sans Arabic)
- **Architecture:** Clean Architecture (Domain → Application → Infrastructure → Web) + .NET Aspire; solution file is `ERP-Government.slnx`
- **Data:** EF Core 10 / SQL Server, MediatR 14 + FluentValidation, AutoMapper
- **Testing:** NUnit 4, Moq, Shouldly, Reqnroll (BDD), Playwright (acceptance), Respawn (DB reset)

## Key Commands

```bash
dotnet build                        # build solution
dotnet run --project src\AppHost    # run app: SQL Server container + Web API + frontend
dotnet test                         # all tests (boots Aspire; requires Docker)
dotnet test tests\Application.UnitTests                          # one project
dotnet test --filter "FullyQualifiedName~OutboxRecoveryTests"    # one class/test

# Frontend (from src/Web/ClientApp)
npm run start            # vite dev server (prestart regenerates API client)
npm run lint             # eslint
npm run generate-tokens  # regenerate tokens.css.scss + tokens.tailwind.json from tokens.ts (see also design:check)

# Scaffold new use case (from src/Application)
dotnet new ca-usecase --name CreateThing --feature-name Things --usecase-type command --return-type int
dotnet new install Clean.Architecture.Solution.Template::10.8.0  # if template missing

# Reset EF database: drops DB, deletes migrations, recreates single InitialCreate (local dev only)
.\scripts\reset-ef-database.ps1 [-Force]
```

## API Client Codegen (two-step chain)

1. `src/Web/wwwroot/openapi/v1.json` is **gitignored and not rebuilt by normal builds**. After changing endpoints, regenerate it:
   `dotnet build src/Web/Web.csproj -p:OpenApiGenerateDocumentsOnBuild=true`
2. `npm run generate-api` (from `src/Web/ClientApp`) reads that file and regenerates `src/web-api-client.ts`. That file is generated and committed — never hand-edit it.

`npm start` / `npm run build` auto-run `generate-api` (prestart/prebuild), which fails on a fresh clone until step 1 has produced `v1.json`.

**Environment for step 1:** `dotnet-getdocument` boots the Web host, so it needs `ConnectionStrings__erp-government-db` and a reachable SQL Server (startup auto-migrates/seeds). `ASPNETCORE_ENVIRONMENT=Development` alone is not enough — `appsettings*.json` contains no connection string. The working value lives in AppHost User Secrets: `dotnet user-secrets list --project src/AppHost` → `ConnectionStrings:erp-government-db` (points at the Aspire SQL Server container on 127.0.0.1,1433). Set it for the process only, never in a config file:

```powershell
[System.Environment]::SetEnvironmentVariable('ConnectionStrings__erp-government-db', '<user-secrets value>', 'Process')
[System.Environment]::SetEnvironmentVariable('ASPNETCORE_ENVIRONMENT', 'Development', 'Process')
dotnet build src/Web/Web.csproj -p:OpenApiGenerateDocumentsOnBuild=true
```

PowerShell rejects `$env:ConnectionStrings__erp-government-db` (hyphens in the name) — use `SetEnvironmentVariable`. If the Aspire Web host is running, it locks `artifacts/bin/Web/debug/*.dll` and the build ends with MSB3021/MSB3027; add `-p:ArtifactsPath=<temp dir outside the workspace>` to build without stopping the dev server.

## Architecture

```
src/
  Domain/         → entities, value objects, events, enums, exceptions (only dependency: MediatR.Contracts)
  Application/    → CQRS Commands/Queries per module, validators, DTOs, interfaces, PermissionCodes
  Infrastructure/ → EF Core DbContext, services, PDF/Excel exporters, migrations (Data/Migrations/)
  Web/            → ASP.NET Core API + SPA host (ClientApp/), Endpoints/, Security/, Middleware/
  Shared/         → Constants (Services.cs), Workflow DTOs
  AppHost/        → Aspire entrypoint (default startup project)
  ServiceDefaults/→ Aspire service defaults
```

- Domain modules (roughly mirrored in Application and `src/Web/Endpoints/`): Accounting, Assets, BackgroundJobs, Banking, Budgeting, Committees, FinancialSettings, Inventory, Organization, Parties, Payments, Procurement, Revenue, Security, Workflow.
- **Endpoints:** one `IEndpointGroup` class per group under `src/Web/Endpoints/<Module>/`, auto-discovered by `MapEndpoints` (assembly scan). Handlers `Sender.Send(...)` MediatR requests.
- **Authorization is permission-based:** codes are `{Module}.{Action}` constants in `src/Application/Common/Security/PermissionCodes.cs`; one policy is registered per code. Every endpoint must call `.RequireAuthorization(PermissionCodes.X)` — `AuthorizationStartupValidator` fails startup on uncovered endpoints.
- **Docker required** for `AppHost` and all integration/functional/acceptance tests: Aspire runs SQL Server as a container.

## Conventions

- `.editorconfig` enforced: 4-space C#, file-scoped namespaces, LF endings, `_camelCase` private fields, `s_` static fields.
- Central Package Management — versions live only in `Directory.Packages.props`; never add `Version=` to a csproj `<PackageReference>`.
- Check each project's `GlobalUsings.cs` before adding `using`s — common imports are already global.
- MediatR pipeline order: Logging (pre-processor) → UnhandledException → Authorization → Validation → Performance.
- **Design tokens:** `src/design-system/tokens.ts` is the hand-maintained single source of truth; `npm run generate-tokens` (ClientApp) regenerates `tokens.css.scss` (CSS variables) + `tokens.tailwind.json` (Tailwind theme) — never hand-edit those two. Components consume tokens via the generated Tailwind classes / CSS vars. `DESIGN.md` is the agent-facing design reference, linted by `design:check`. Status-badge semantics and component recipes: `docs/ui-patterns.md`.
- **Frontend data-fetching:** React Query hooks in `features/<module>/hooks/` calling the `@/shared/api` wrapper (`api.get/post/...`); DTO types (and some client classes) come from the generated `@/web-api-client`.

## Testing

- Unit: `tests/Domain.UnitTests`, `tests/Application.UnitTests`
- Integration: `tests/Infrastructure.IntegrationTests` (real SQL Server + Respawn)
- Functional: `tests/Application.FunctionalTests` (boots Aspire `TestAppHost` → SQL Server container; Respawn resets DB)
- Acceptance: `tests/Web.AcceptanceTests` (Reqnroll + Playwright against the full AppHost including the frontend)
- No separate test DB setup — `dotnet test` starts everything, but Docker must be running.

## Agent Workflow

1. **Orient:** this file → relevant `specs/<NNN>-*/` → `docs/decision-records/` → `docs/ui-patterns.md` — most design intent is already written down; search code only for what isn't.
2. **Investigate before editing** when the cause is unknown or the code path is unfamiliar. Don't guess at behavior.
3. **Plan the smallest change:** identify the narrowest responsible layer and the verification command before touching code. Multi-session-scale work → `wayfinder`.
4. **Implement** following Conventions; keep each edit surgical and reviewable.
5. **Verify** against Definition of Done, then stop. Scope creep goes into a new task, not this one.

## Karpathy Coding Guidelines

Behavioral guidelines to reduce common LLM coding mistakes.

**Tradeoff:** These guidelines bias toward caution over speed. For trivial tasks, use judgment.

### 1. Think Before Coding

**Don't assume. Don't hide confusion. Surface tradeoffs.**

Before implementing:
- State your assumptions explicitly. If uncertain, ask.
- If multiple interpretations exist, present them - don't pick silently.
- If a simpler approach exists, say so. Push back when warranted.
- If something is unclear, stop. Name what's confusing. Ask.

### 2. Simplicity First

**Minimum code that solves the problem. Nothing speculative.**

- No features beyond what was asked.
- No abstractions for single-use code.
- No "flexibility" or "configurability" that wasn't requested.
- No error handling for impossible scenarios.
- If you write 200 lines and it could be 50, rewrite it.

Ask yourself: "Would a senior engineer say this is overcomplicated?" If yes, simplify.

### 3. Surgical Changes

**Touch only what you must. Clean up only your own mess.**

When editing existing code:
- Don't "improve" adjacent code, comments, or formatting.
- Don't refactor things that aren't broken.
- Match existing style, even if you'd do it differently.
- If you notice unrelated dead code, mention it - don't delete it.

When your changes create orphans:
- Remove imports/variables/functions that YOUR changes made unused.
- Don't remove pre-existing dead code unless asked.

The test: Every changed line should trace directly to the user's request.

### 4. Goal-Driven Execution

**Define success criteria. Loop until verified.**

Transform tasks into verifiable goals:
- "Add validation" → "Write tests for invalid inputs, then make them pass"
- "Fix the bug" → "Write a test that reproduces it, then make it pass"
- "Refactor X" → "Ensure tests pass before and after"

For multi-step tasks, state a brief plan:
```
1. [Step] → verify: [check]
2. [Step] → verify: [check]
3. [Step] → verify: [check]
```

Strong success criteria let you loop independently. Weak criteria ("make it work") require constant clarification.

**These guidelines are working if:** fewer unnecessary changes in diffs, fewer rewrites due to overcomplication, and clarifying questions come before implementation rather than after mistakes.

## Skill Selection

Skills are loaded on demand via the `skill` tool — they do not auto-apply. Select by task instead of improvising a workflow:

| Task | Skill |
|------|-------|
| Bug with unknown cause / regression | `investigate-first` |
| Risky edit in unfamiliar cross-cutting code | `code-investigate` |
| New feature slice, integration, overbuild-prone work | `lean-build` |
| Implement a spec or ticket list | `implement-spec` |
| Behavior-preserving refactor | `safe-refactor` |
| Narrow bug fix / small behavior change | `surgical-patch` |
| Schema / API / config transition with rollback | `migration` |
| Test-first development | `tdd` |
| Validation-only completion check | `verify-and-stop` |
| Review a diff vs standards and spec | `code-review` |
| Frontend UI building / design lookup | `frontend-design`, `ui-ux-pro-max` |
| UI / accessibility audit | `web-design-guidelines` |
| Compressed comms / lower token output | `caveman` |
| Delegate explore / tiny edit / review | `cavecrew` |
| Unsure which skill fits | `ask-matt` |

Workflow details live inside the skills — do not duplicate them in task code or plans.

## Change Scope & Git Safety

- Edit only what the task requires: no opportunistic refactors, renames, or formatting sweeps.
- Never commit, amend, or push unless explicitly asked. Before committing, inspect `git status` + `git diff` and stage only intended files.
- Check `git status` before starting work — never stash, checkout, or discard pre-existing user changes.
- Generated files are off-limits to hand edits: `src/web-api-client.ts`, `src/design-system/tokens.css.scss` + `tokens.tailwind.json` (edit `tokens.ts` instead), EF `*.Designer.cs` / `*ModelSnapshot.cs`. Regenerate instead.
- Warnings fail the build (`TreatWarningsAsErrors`): fix the cause. Never silence with `NoWarn` or `#pragma warning disable` to get a green build.
- Leave connection strings, keys, and secrets in `appsettings*.json` untouched unless the task is explicitly about them.

## Database Safety

- `reset-ef-database.ps1` and `dotnet ef database drop` **destroy the DB and all migrations** — local dev only, never against a shared or persistent database.
- Schema changes use the single-baseline flow: change the entity model, then re-baseline `InitialCreate` locally via the reset script. Don't hand-edit existing migration files.
- The app auto-migrates and seeds at startup (`ApplicationDbContextInitialiser`, seeds in `src/Infrastructure/Data/Seeds/`) — don't add competing seed scripts or ad-hoc SQL inserts.
- `dotnet ef` targets the local SQL Express connection string in `src/Web/appsettings.json`, **not** the Aspire container DB — they are different databases; don't assume parity.
- Tests reset state via Respawn and must not leak rows between runs; keep each test independently seeded.

## Financial Integrity

- **Double-entry invariant:** journal entries must balance (`TotalDebit == TotalCredit`, ≥1 line). Create/modify journal entries only through accounting command handlers and domain methods — never insert `JournalEntryLine` rows directly.
- **Budget availability** is enforced via `IBudgetAvailabilityService` at payment-order submission and encumbrance creation — never bypass or weaken the check to make a flow pass.
- Account balances are computed live from `JournalEntryLines` (DEP-026 removed `AccountBalances`) — don't introduce denormalized balance tables.
- **Multi-currency:** convert through `ICurrencyConversionService` / `IExchangeRateResolver` to base currency (as `PostJournalEntryCommand` does) — never inline exchange-rate math.
- Finalized fiscal periods lock posting/reversal (`IsLockedForPosting`) — don't bypass period locking.
- Posting rules, `AccountBalances`, payment tables, suppliers, and liquidations were deliberately removed (DEP-021…030) — read the DEP before "fixing" references to them; don't reintroduce.
- New financial behavior requires tests in `tests/Application.FunctionalTests` (per-module folders exist).

## Frontend Quality

- Arabic-first RTL: all user-facing text in Arabic, `dir="rtl"`, and every status carries an Arabic text label — color is never the only cue.
- Use design tokens only — the Tailwind classes / CSS vars generated from `src/design-system/tokens.ts`. No hardcoded colors/spacing/typography in components. Change `tokens.ts`, then `npm run generate-tokens`; never patch the generated files.
- Typography uses the semantic roles in `docs/ui-patterns.md` § Typography (`text-headline-*` / `text-body-*` / `text-label-*`); never restate a role's weight/line-height. `npm run design:typography` (in `design:check`) fails on hard-coded values or role overrides.
- Lifecycle status display goes through `StatusBadge` semantic roles and aliases (`docs/ui-patterns.md`) — never generic `Badge` color variants for status.
- Both light and dark mode must render correctly.
- Reuse shadcn/ui primitives; follow the React Query hooks pattern for data (see Conventions).
- Dev-only visual reference: `/__gallery__` route (variants/states).

## UI/UX Design Standards – معايير تصميم واجهات المستخدم

**Scope:** applies to every UI the agent creates or modifies — forms, dialogs/modals, detail pages, tables/data lists, dashboards/stats, settings/admin pages, search/filter pages, toolbars/actions, and any future component. Not forms only.

**Default behavior change:** do not stack all elements vertically by default. Before writing components, decide: which elements are logically related, which can sit side-by-side, which need full width, how to use available horizontal space, and how the layout behaves across screen sizes. Apply this thinking during implementation; no long report required.

**Mandatory principles:**

A. Space utilization
- Vertical stacking is not the default for all elements.
- Use horizontal space when content allows (Grid/Flexbox deliberately).
- Group logically related elements; avoid unjustified large whitespace.
- Balance information density with readability.

B. Visual hierarchy
- Distinguish primary vs secondary elements; clear headings/groupings.
- Consistent sizing/spacing; avoid redundant frames/cards.
- Not all elements equal in size/importance.

C. Dialogs/modals
- Size (width/height) must fit content; avoid unjustified vertical bloat.
- Use sections/columns when appropriate; scroll inside content area when needed.
- Keep action buttons clear and reachable.

D. Responsiveness
- Use large screens efficiently; redistribute on tablets; stack on phones when needed.
- Prevent overlap, clipping, or unnecessary horizontal scroll.

E. Consistency
- Use the unified design system; reuse shared components; no conflicting per-screen styles; keep visual identity homogeneous.

**Pre-implementation checklist (apply, no long report):**
1. What elements exist?
2. Which are logically related?
3. Which can be placed side-by-side?
4. Which need full width?
5. How to use available space?
6. How does it render across screen sizes?
7. Is there a suitable shared component instead of building new?

**Self-review before declaring done (ask):**
- Was available space used efficiently?
- Were short/related elements stacked unnecessarily?
- Is there vertical scroll caused by poor layout?
- Are there exaggerated spacings/sizes?
- Is the layout consistent with the rest of the system?
- Is it responsive?
- Is it easier to use?

If layout defects found, fix before declaring completion.

**Root-cause approach:** do not only patch CSS per screen. Inspect shared design system/components; improve shared components, create reusable layout patterns, unify form/dialog/page rules, remove duplication/conflicts when proven. Keep existing tech/libs; do not change business logic for design; do not force multi-column when unsuitable; do not make height reduction override usability; do not create a new design system before inspecting the existing one; do not edit many files without clear need/impact.

**Phases:** Analyze → Document (this section) → Fix foundation (shared components) → Verify (variety of interfaces) → Report (instructions added, components improved, issues handled, test results, remaining constraints).

**Success criterion:** sustained improvement in UI quality across future tasks, not a one-off pretty form.
## Verification & Definition of Done

A task is done when **all** of the following hold:

- `dotnet build` is clean (warnings are errors).
- Relevant tests pass: the owning test project or `--filter` for the touched class; new/changed behavior has tests (unit, plus functional for domain rules).
- Endpoint changes went through the API client codegen chain, so `web-api-client.ts` is regenerated and committed.
- Frontend changes pass `npm run lint`; token changes pass `design:check`.
- No leftover TODO/debug output, and `git status` shows no unrelated files.
- Spec work: tasks ticked off in `specs/<NNN>-*/tasks.md`; significant decisions recorded as `docs/decision-records/DEP-0NN` (next free number).

## Context Efficiency

- Lookup order: AGENTS.md → specs/DEPs/docs → targeted Grep/Glob → read only the needed file regions.
- Never read generated files end-to-end (`web-api-client.ts`, `tokens.*`, `ModelSnapshot`) — search them if needed.
- Use Read offset/limit and Grep `include` filters instead of dumping large files.
- Delegate broad multi-file exploration to subagents (`cavecrew` / explore) to preserve main context.
- Don't re-derive facts already documented here. If you discover a new durable rule, add it to AGENTS.md — that is this file's purpose.

## Gotchas

- **EF migrations:** run `dotnet ef` with `src/Web` as the working directory and `ASPNETCORE_ENVIRONMENT=Development`; EF creates the context from the Web host and loads its local User Secrets `erp-government-db` connection. This targets local SQL Server, **not** the Aspire container. Requires the global `dotnet-ef` tool. The reset script sets the environment for its commands.
- **OpenAPI codegen:** `OpenApiGenerateDocumentsOnBuild=true` boots the Web host and fails on `Connection string 'erp-government-db' not found` unless the AppHost User Secrets value is supplied as a process env var; it also needs the SQL Server container running. See § API Client Codegen for the exact commands — never write the value into `appsettings*.json`.
- **QuestPDF:** requires `QuestPdf:License` (Community/Professional/Enterprise); set in `src/Web/appsettings.Development.json`. If absent, PDF export is silently skipped — no startup error.
- **Vite proxy:** `/api`, `/openapi`, `/scalar` proxy to the Aspire-injected env vars `services__webapi__https__0` / `services__webapi__http__0`, fallback `http://localhost:5226`.
- Build output goes to root `artifacts/` (MSBuild `ArtifactsPath`), not per-project `bin/`.
- `ClosedXMLTest/` is a stray scratch console project — not in the solution; don't treat it as app code.
- **Asset functional-test identity:** `Users.Login` has a UNIQUE index — never call `TestApp.RunAsUserAsync` twice with the same login. Use `AssetTestFixtures.RunAsUserWithPermissionsAsync` (memoized per login, merges grants) and call `AssetTestFixtures.ResetPreparedUsers()` first in each fixture's `SetUp` (Respawn wipes `Users` every test). To switch identity to an already-created user use `TestApp.RunAsExistingUser(userId, roles)`.
- No CI workflows; verify `dotnet build` + `dotnet test` locally before committing.
- Feature work is spec-driven: `specs/<NNN>-<slug>/` (spec/plan/tasks/contracts). Decisions are recorded in `docs/decision-records/DEP-*.md`; schema documented in `docs/database-schema.md`.
