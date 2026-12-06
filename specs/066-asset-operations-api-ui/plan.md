# Implementation Plan: Asset Operations API, Contracts, and User Interface

**Branch**: `066-asset-operations-api-ui` | **Date**: 2026-12-04 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `/specs/066-asset-operations-api-ui/spec.md`

## Summary

Publish the missing HTTP surface for the eight asset-operation families redesigned in
`065-asset-operations-redesign`, then replace the legacy asset-operation frontend with
Arabic-first RTL list, detail, preparation, review-queue, and processing-monitor journeys.

The application layer already contains the eight operation lifecycles, their commands,
their per-type queries, and the derived outbox-based processing indicator. This feature
adds only the delivery and presentation layer plus the gaps those layers expose:

- nine endpoint groups (`AssetOperations` plus the eight type groups) built with the
  existing `IEndpointGroup` / named-policy pattern;
- two new shared read queries (`GetAssetOperationsQuery`, `GetReviewQueueQuery`), an
  approval-history query, a count list query, and a depreciation-run list query;
- server-filtered shared list and review queue so the shared read permission cannot
  bypass per-type access;
- count-line auto-generation on `StartCount` and a bounded, all-or-nothing spreadsheet
  import path;
- a failed-only, paged processing monitor ordered by oldest failed attempt;
- one shared `AssetOperations.View` read permission (DEP-036) for cross-type screens,
  while every type-specific route keeps its exact `{Type}.{Action}` policy;
- a regenerated OpenAPI document and generated TypeScript client, and the React screens,
  hooks, routes, navigation entries, and status mappings that consume them.

No domain entity, journal-posting rule, outbox retry policy, new document status, or new
processing table is introduced. The outbox remains the only processing record.

## Technical Context

**Language/Version**: C# 14 / .NET 10 (SDK pinned in `global.json`); TypeScript 5.9;
React 19; Vite 8.

**Primary Dependencies**: ASP.NET Core minimal APIs, MediatR 14, FluentValidation,
AutoMapper, EF Core 10 / SQL Server, .NET Aspire; ClosedXML 0.102.1 for count-line
spreadsheet parsing; React Query 5, React Router 7, Tailwind CSS 3, shadcn/ui primitives.

**Storage**: SQL Server through the existing `ApplicationDbContext`. No schema change is
planned: the 23-table operation model from DEP-034 is already present. The only data
change is the additive `AssetOperations.View` permission row plus role grants in the
idempotent seed.

**Testing**: NUnit 4 + Moq + Shouldly (unit), NUnit + Respawn (functional), Reqnroll +
Playwright against Chromium (browser acceptance). The repository has **no frontend unit
test runner**; frontend verification follows the AGENTS.md override and DEP-029 (lint,
build, token checks, and browser acceptance), and the governance discrepancy remains
recorded.

**Target Platform**: Linux/Docker-hosted ASP.NET Core service plus a browser SPA served by
the same host; browser acceptance targets Chromium (`PlaywrightSetup`).

**Project Type**: Web application — Clean Architecture backend plus RTL SPA frontend.

**Performance Goals**: Inherited from FR-039 and spec 065: 250,000-asset estate;
operation documents of 250,000 lines with no line-count cap; 100-row line pages; p95 asset
card with carrying value < 500 ms; p95 line page < 1 s; p95 asset history as of a date
< 2 s; full-estate depreciation run < 4 h; posting throughput ≥ 2,000 lines/min; entry
creation to posting confirmation < 30 s; re-drive to visible state < 60 s; 50 concurrent
users.

**Constraints**: `TreatWarningsAsErrors`; central package management; no hand-edited
generated files; all business rules remain server-side; every `/api` endpoint must carry a
named policy containing `PermissionRequirement` and `DenyAnonymousAuthorizationRequirement`
(enforced by `AuthorizationStartupValidator`); Docker required for Aspire and functional
tests; Arabic-first RTL and light/dark mode; design tokens only.

**Scale/Scope**: 8 operation types × (list, detail, prepare/edit, lifecycle actions,
execute) plus one shared operation list, one shared review queue, one processing monitor,
count line entry/import, and asset history. Approximately 9 endpoint groups, 6 new
application queries/commands, 1 infrastructure parser, and 10–14 frontend route families.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Principle | Gate | Pre-design result |
|---|---|---|
| I — Layered architecture | Endpoints contain no rules; commands/queries own behavior; Application does not reference Web/Infrastructure | **PASS** — endpoints only map requests and call `ISender`; parser is an Application interface implemented in Infrastructure |
| II — Bounded contexts and event-carried integration | No direct GL writes; processing derived from the outbox; re-drive idempotent | **PASS** — no posting code changes; monitor and detail read the existing durable outbox |
| III — Server-side business-rule integrity | Lifecycle, count, source, currency, and period rules enforced server-side | **PASS** — all writes route to existing guarded use cases; endpoints never pre-validate business rules |
| IV — Financial integrity | Balanced entries; no duplicate effects; reversal semantics preserved | **PASS** — no ledger or posting-rule edit; execute routes call the existing type-specific commands; `HasLinesAsync` defect resolved by not exposing the generic execute command |
| V — Budget control | Asset operations do not create spending documents | **N/A** — no budget chain touched |
| VI — Data integrity | Optimistic concurrency round-tripped everywhere; no destructive migration | **PASS** — every mutating DTO carries `rowVersion`; no schema change beyond an additive seed permission |
| VII — Authorization and separation of duties | Every endpoint and use case declares a named permission; fail closed; server is sole authority | **PASS with DEP-036** — exact per-type policies on every type route; one shared `AssetOperations.View` policy for cross-type reads, with handler-level per-type checks and server-side row filtering. UI visibility is convenience only. |
| VIII — Approval workflow and audit immutability | Decisions record actor, time, reason, snapshot; history is insert-only | **PASS** — decision routes call existing handlers; history is read through the existing `ApprovalHistory` / `AuditTrail` records; no update/delete path |
| IX — API and frontend contract integrity | OpenAPI is the source of truth; stable operation identity; breaking changes need a decision record | **PASS with DEP-034/DEP-036** — regenerated contract and client; legacy surface removal already covered by DEP-034; shared read permission covered by DEP-036. New routes get explicit `.WithName(...)`. |
| X — UI and design-system consistency | Tokens only; Arabic-first RTL; shared primitives; permissions in navigation; light/dark | **PASS** — all screens use `StatusBadge`, `DataGrid`, `Page`, `FilterBar`, money formatting, and generated token classes; both themes verified |
| XI — Testing, verification, and evidence | Unit + functional + browser tests; TDD for new behavior | **PASS with registered governance gap** — backend behavior is test-driven with unit/functional tests and browser acceptance; no frontend unit runner exists, so frontend verification is lint/build/token checks plus Playwright, as recorded by DEP-029 and AGENTS.md |
| XII — Controlled architectural change | Decisions recorded before implementation | **PASS** — DEP-034 covers the operation model and legacy endpoint reduction; DEP-036 covers the shared read permission; no other boundary change |
| XIII — Error handling, diagnostics, recovery | Stable code/category/Arabic message/target; one ProblemDetails contract; no raw exception text; recovery paths | **PASS** — see the error-handling evidence below; monitor and detail surface code/message/trace/last attempt and never `ex.Message` |

### Error-handling evidence (Constitution XIII / `docs/error-handling.md`)

| Required evidence | This feature |
|---|---|
| Affected failure paths | Create/edit/line mutations, submit/approve/return/cancel/reverse, execute, count start/record/review/complete, spreadsheet import, re-drive, shared list, review queue, detail, journal links, history, processing monitor |
| Classification and contracts | Existing `Result` / `ErrorCategory` mapping: Validation 400, unauthorized 401, forbidden 403, not found 404, conflict 409, business rule 400, internal 500; RFC 9457 `ProblemDetails` with `code`, `traceId`, and field `errors[]`; import adds row-level `errors[]` with canonical field paths |
| Presentation and recovery ownership | Frontend normalizes all failures through the shared `api` wrapper/error contract; field errors bind to full paths; forms preserve input; 401 routes to session recovery; 403 presents denial, not expiry; 409 preserves input and offers reload; list/detail distinguish not-found from empty and from query failure |
| Success compatibility | Existing success shapes (`Result`, `Result<T>`, `PaginatedList<T>`) are preserved; new responses are additive; no published field is renamed or removed |
| Verification evidence | Unit tests per new query/command, functional tests for authorization row filtering, count generation/import/completion, monitor paging/ordering, and re-drive; Playwright scenarios for access denial, validation, conflict, failed processing, and count review/completion |
| Known gaps | `ExecuteOperationCommand.HasLinesAsync` is receipt-only; the generic command is deliberately **not** published and remains documented debt. The re-drive endpoint depends on the existing outbox reset behavior; no new repair path is added. |

### Post-design re-check (Phase 0/1 complete)

*GATE: Re-checked after `research.md`, `data-model.md`, `contracts/operations-api.md`,
`contracts/ui.md`, and `quickstart.md` were written.*

| Principle | Post-design result | Evidence |
|---|---|---|
| I — Layered architecture | **PASS** | `contracts/operations-api.md` maps every route to an existing/new use case; no endpoint rule; parser is `ICountLineSpreadsheetParser` (Application) implemented in Infrastructure |
| II — Bounded contexts / event-carried integration | **PASS** | monitor and detail read the outbox through `IAssetOperationPostingMessage`; no new status table or direct GL write |
| III — Server-side rules | **PASS** | `contracts/ui.md` §10 and §5 keep previews and disabled states non-authoritative; all writes route to guarded use cases |
| IV — Financial integrity | **PASS** | each execute route calls its type command; generic execute not published; reversal stays a new linked operation |
| V — Budget control | **N/A** | no spending document |
| VI — Data integrity | **PASS** | every mutating DTO carries `rowVersion` (`data-model.md` §4); no schema change beyond the additive seed permission |
| VII — Authorization / separation of duties | **PASS with DEP-036** | `data-model.md` §3.4 and `contracts/ui.md` §2 keep server-side per-type filtering; exact policy on every type route; shared `AssetOperations.View` only on cross-type reads |
| VIII — Approval workflow / audit immutability | **PASS** | history is read-only through `GetOperationHistoryQuery`; no update/delete route |
| IX — API/frontend contract integrity | **PASS with DEP-034/DEP-036** | `contracts/operations-api.md` fixes routes, `.WithName(...)`, and generation chain; removed legacy surface is explicit |
| X — UI/design-system consistency | **PASS** | `contracts/ui.md` uses only `StatusBadge`, `DataGrid`, `Page`, token classes, Arabic labels, light/dark, RTL logical properties |
| XI — Testing/evidence | **PASS with recorded governance gap** | `contracts/ui.md` §8 maps the six acceptance journeys; backend tests enumerated in research D20; no frontend unit runner (research D15 / DEP-029) |
| XII — Controlled change | **PASS** | DEP-034 (surface/model) and DEP-036 (shared permission) recorded; no other boundary change |
| XIII — Error handling/recovery | **PASS** | `contracts/operations-api.md` §1.6 and `contracts/ui.md` §6 define one ProblemDetails contract, canonical field paths, trace ids, and recovery ownership |

No new violation was introduced by the design. The two tracked concerns (frontend test
runner gap; shared read permission) remain justified in Complexity Tracking and DEP-036.

## Project Structure

### Documentation (this feature)

```text
specs/066-asset-operations-api-ui/
├── plan.md                              # This file
├── research.md                          # Phase 0 decisions and alternatives
├── data-model.md                        # HTTP DTOs, filters, mapping, state model
├── quickstart.md                        # Build, regenerate, run, verify
├── contracts/
│   ├── operations-api.md                # Route, permission, payload, status contract
│   └── ui.md                            # Arabic screens, routes, actions, states
├── checklists/
│   └── requirements.md                  # Existing spec-quality checklist
└── tasks.md                             # Phase 2 output (/speckit.tasks, not this command)
```

### Source Code (repository root)

```text
src/
├── Application/
│   └── Assets/
│       ├── Operations/
│       │   ├── Common/AssetOperationAuthorization.cs        # existing per-type check
│       │   ├── Queries/GetAssetOperations/                  # NEW shared list
│       │   ├── Queries/GetReviewQueue/                      # NEW shared queue
│       │   ├── Queries/GetOperationHistory/                 # NEW approval history
│       │   └── Queries/GetProcessingStatus/                 # EXTEND filters + paging
│       ├── Counts/
│       │   ├── Commands/StartCount/                         # EXTEND line generation
│       │   ├── Commands/ImportCountLines/                   # NEW import command
│       │   ├── Common/ICountLineSpreadsheetParser.cs        # NEW abstraction
│       │   └── Queries/GetCounts/                           # NEW count list
│       ├── Depreciation/Queries/GetDepreciationRuns/        # NEW run list
│       └── JournalLinks/Queries/GetOperationJournalLinks/   # FIX authorization
├── Domain/
│   └── (no change)
├── Infrastructure/
│   ├── Assets/Counts/ClosedXmlCountLineSpreadsheetParser.cs # NEW
│   ├── DependencyInjection.cs                               # register parser
│   └── Data/Seeds/RolePermissionSeedData.cs                 # add AssetOperations.View
├── Web/
│   ├── Endpoints/Assets/
│   │   ├── AssetOperations.cs                               # NEW shared group
│   │   ├── AssetReceipts.cs                                 # EXTEND lifecycle routes
│   │   ├── AssetRegistrations.cs                            # NEW
│   │   ├── AssetTransfers.cs                                # NEW
│   │   ├── AssetDisposals.cs                                # NEW
│   │   ├── AssetRevaluations.cs                             # NEW
│   │   ├── AssetImpairments.cs                              # NEW
│   │   ├── AssetDepreciation.cs                             # NEW
│   │   └── AssetCounts.cs                                   # NEW (incl. import)
│   └── ClientApp/src/
│       ├── features/assets/operations/                      # shared list/queue/monitor
│       ├── features/assets/asset-receipts/                  # NEW
│       ├── features/assets/asset-registrations/             # NEW
│       ├── features/assets/asset-transactions/transfers/    # REWRITE
│       ├── features/assets/asset-transactions/disposals/    # REWRITE
│       ├── features/assets/asset-transactions/revaluations/ # REWRITE
│       ├── features/assets/asset-transactions/impairments/  # REWRITE
│       ├── features/assets/asset-depreciation/              # REWRITE
│       ├── features/assets/asset-counts/                    # REWRITE + import UI
│       ├── features/assets/shared/status.ts                 # canonical mappings
│       ├── app/routes.tsx                                   # replace legacy routes
│       └── layouts/navigation.ts                            # permissioned entries
└── Web/ClientApp/src/web-api-client.ts                      # regenerated, committed

tests/
├── Application.UnitTests/Assets/                            # new query/command rules
├── Application.FunctionalTests/Assets/                      # auth filtering, counts, monitor
└── Web.AcceptanceTests/
    ├── Features/AssetOperations*.feature                    # six agreed journeys
    ├── StepDefinitions/...                                  # real assertions
    └── PageObjects/...                                      # Arabic RTL selectors
```

**Structure Decision**: Keep the existing Clean Architecture projects and the existing
module layout. Endpoints live in `src/Web/Endpoints/Assets/` and are auto-discovered by
`MapEndpoints`; Application artifacts follow the existing `Commands/<UseCase>` and
`Queries/<UseCase>` convention; the spreadsheet parser is the only new Infrastructure
implementation because file-format handling is an infrastructure concern behind an
Application-owned interface. Frontend code stays under the existing
`features/assets/` tree; no new top-level frontend architecture is introduced.

## Design Decisions Carried Into Phase 0/1

1. **Shared read permission.** Add `AssetOperations.View` (DEP-036) for the cross-type
   operation list, review queue, generic detail, journal links, and history. Every
   type-specific route keeps its exact `{Type}.{View}` policy. Shared queries filter rows
   server-side using `IIdentityService.AuthorizeAsync(userId, code)` per type and fail
   closed.
2. **Lifecycle routes are per type.** Each type group maps
   `submit / approve / return / cancel / reverse / execute` so the route declares the exact
   `{Type}.{Action}` policy; handlers re-check the loaded operation's real type.
3. **Execute routes call the type-specific command.** `AssetReceipts` → `ExecuteReceipt`,
   `AssetRegistrations` → `ExecuteRegistration`, `AssetTransfers` → `ExecuteTransfer`,
   `AssetDisposals` → `ExecuteDisposal`, `AssetRevaluations` → `ExecuteRevaluation`,
   `AssetImpairments` → `ExecuteImpairment`, `AssetDepreciation` → `PostDepreciation`
   (`AssetDepreciation.Post`), `AssetCounts` → `CompleteCount`.
4. **Count start generates lines.** `StartCountCommand` inserts the registered lines from
   the frozen scope in chunked batches inside one transaction, using
   `AssetCountFoundState.NotExamined`. No line cap.
5. **Count import is bounded and atomic.** Web accepts `IFormFile` (≤ 5 MB, ≤ 1,000 rows),
   buffers to bytes, and calls an Application command that validates every row and saves no
   partial batch. The parser lives in Infrastructure (ClosedXML).
6. **Monitor is failed-only by default.** Extend `GetProcessingStatusQuery` with
   `failedOnly = true`, type, stage/effect, date filters, paging, and oldest-failed-first
   ordering. Keep deriving from `IAssetOperationPostingMessage`; optimize the per-operation
   resolution only if measurement shows it over budget.
7. **No new document status or tracking table.** Processing remains derived; count review
   remains a use case, not a status.
8. **Legacy route removal.** DEP-034 already authorizes the endpoint surface reduction;
   this feature removes the legacy frontend routes and regenerates the client. Direct
   navigation to a removed route must produce the SPA fallback or a real API 404, never
   stale page markup pretending to be data.

## Complexity Tracking

| Concern | Why needed | Simpler alternative rejected because |
|---|---|---|
| Frontend automated tests are absent (Principle XI) | The repository has no frontend test runner; adding one is a platform decision outside this feature's scope | Adding a runner would change the frontend toolchain, CI expectations, and the governance record; DEP-029 and AGENTS.md already define the override. Verification uses lint, build, token checks, and Playwright acceptance, and the gap remains recorded. |
| Shared `AssetOperations.View` permission (security-model change) | Cross-type screens need one stable read permission; per-type policies alone cannot authorize a mixed list or queue | A composite any-of policy would require modifying `AuthorizationStartupValidator` and policy infrastructure; filtering by the caller's per-type rights with a shared read permission is additive and fail-closed. Recorded in DEP-036. |
| Per-type lifecycle routes duplicated across eight groups | `AuthorizationStartupValidator` requires a named policy per endpoint, and the exact policy depends on the type | A single generic route with `AssetOperations.View` would let a caller reach another type's lifecycle route and rely only on the handler; exact route policies keep both layers decisive. |
| Count import parser in Infrastructure | Spreadsheet parsing needs ClosedXML/file I/O, which Application must not reference | Putting parser logic in Application would break Principle I; a parser in Web would put format rules in the delivery adapter. |
| Processing monitor resolves each operation through the outbox | The indicator must be derived from the existing durable record, not a denormalized status | A materialized status table would violate Principle II and duplicate outbox truth; measurement will decide whether batch resolution is needed. |
| `ExecuteOperationCommand.HasLinesAsync` receipt-only defect | The generic execute command is not safe for all types | Publishing it would silently skip line checks for non-receipt types; each execute route uses its type-specific command instead, and the defect is tracked as follow-up debt. |
