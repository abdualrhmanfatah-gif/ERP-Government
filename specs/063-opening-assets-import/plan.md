# Implementation Plan: إدخال الأصول الافتتاحية (Opening Assets Import)

**Branch**: `063-opening-assets-import` | **Date**: 2026-09-20 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `/specs/063-opening-assets-import/spec.md`

## Summary

Manual + Excel import of opening asset balances: a dedicated `Opening` depreciation run carrying
zero-amount `OpeningBalance` schedule lines (historical accumulated fact), an aggregated balanced
`Opening` journal entry created through accounting commands and the transactional outbox, and a
valuation rule that adds the first posted line's opening balance to posted amounts. DEP-032 verified
complete (research D1) — no stored-field removal remains.

## Technical Context

**Language/Version**: C# / .NET 10 (SDK pinned in `global.json`; Nullable, ImplicitUsings, `TreatWarningsAsErrors`)

**Primary Dependencies**: MediatR 14 + FluentValidation, AutoMapper, EF Core 10, ClosedXML (already referenced, for import parsing)

**Storage**: SQL Server via EF Core 10 (Aspire container for app/tests; local SQL Express for `dotnet ef`); schema via single-baseline `InitialCreate` reset flow

**Testing**: NUnit 4 + Moq + Shouldly (unit), Respawn-backed functional tests on real SQL Server (Docker), Reqnroll + Playwright (acceptance), frontend runner tests

**Target Platform**: ASP.NET Core Web API + React 19 + Vite 8 SPA (Arabic-first RTL, light/dark)

**Project Type**: web application (backend Clean Architecture + frontend)

**Performance Goals**: set-based valuation aggregation (no per-row queries, DEP-032 rule); single-transaction batch import; journal lines aggregated by `(AccountId, CurrencyId)` to bound command fan-out on bulk files

**Constraints**: double-entry balance at posting; posting gates (open year, unlocked+active period, postable accounts, unique entry number); unique run/line indexes (extended per research D2); Restrict FKs; explicit decimal precision (`23,2` money, `23,6` depreciation, `18,6` rates)

**Scale/Scope**: rare operation (one opening balance per asset, lifetime); files up to hundreds of rows; single-tenant government ERP

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

Pre-Phase-0 evaluation (2026-09-20): PASS with one design question → resolved in research D3.

- **I. Layers**: new use case in `Application/Assets`, constants/event in `Domain/Assets`, parse service in `Infrastructure`, thin endpoints in `Web`. No inward-dependency risk. ✅
- **II. Event-carried integration**: cross-module GL effect travels via transactional outbox (`OpeningAssetsPosted` → `OutboxMessage` → processor → handler), never direct cross-module table writes (research D3). ✅
- **III. Server-side rules**: all FR-003/FR-004 validations in commands/validators; frontend preview is display-only. ✅
- **IV. Financial integrity**: balance gate at `Post` (base currency), posting gates unchanged, entry flagged `IsSystemGenerated` + `Ref` traceable, corrections by reversal (no posted mutation). ✅
- **VI. Data integrity**: migration via single-baseline reset (local only); Restrict FKs; `RowVersion` on new entity; explicit precisions; no hard deletes. ✅
- **VII. Authorization**: new `AssetDepreciation.Import` code + endpoint/handler authorization; startup validator covers it automatically. ✅
- **IX. Contracts**: new endpoints get operation identities + `RequireAuthorization`; OpenAPI + `web-api-client.ts` regenerated. ✅
- **X. UI**: Arabic RTL screen, design tokens only, `StatusBadge` for run/entry states, React Query hooks, money formatting. ✅
- **XI. TDD**: test-first mandatory; unit (valuation math) + functional (lifecycle, balance, gates, idempotency) + acceptance (import journey) + frontend tests. ✅
- **XII. Controlled change**: requires **DEP-033 accepted before implementation** (new settings entity, index changes, contract additions). No unregistered deviation. ✅ (gate tracked, not a violation)
- **XIII. Errors**: new stable codes + Arabic messages per `docs/error-handling.md`; failure paths (gate rejections, row errors, idempotent retry) get verification evidence. ✅

Post-Phase-1 re-check (2026-09-20): design artifacts introduce no new principle touches. Gate stands: PASS. Required before implementation: DEP-033 accepted; Constitution XI test tasks mandatory in `tasks.md`.

For changes touching failure paths, Constitution XIII and `docs/error-handling.md` apply: affected paths are journal post-gate rejections, import row validation, duplicate-opening rejection, and outbox retry/failure states; error codes/contracts, presentation ownership (Arabic inline row errors + form-level fallback), and recovery (fix-and-retry without duplication) are specified in contracts/quickstart; verification evidence required in tasks.

## Project Structure

### Documentation (this feature)

```text
specs/063-opening-assets-import/
├── plan.md              # This file (/speckit.plan command output)
├── research.md          # Phase 0 output (/speckit.plan command)
├── data-model.md        # Phase 1 output (/speckit.plan command)
├── quickstart.md        # Phase 1 output (/speckit.plan command)
├── contracts/           # Phase 1 output (/speckit.plan command)
│   └── api.md           # Opening-import HTTP contracts
└── tasks.md             # Phase 2 output (/speckit.tasks command - NOT created by /speckit.plan)
```

### Source Code (repository root)

Clean Architecture + .NET Aspire (per AGENTS.md). This feature touches:

```text
src/
├── Domain/Assets/
│   ├── Constants/DepreciationMethods.cs      # NEW: OpeningBalance constant
│   ├── Entities/AssetDepreciationRun.cs      # + RunKind
│   └── Enums/AssetDepreciationRunKind.cs     # NEW: Periodic/Opening
├── Domain/FinancialSettings/Entities/
│   └── AssetOpeningSettings.cs              # NEW: equity-account setting
├── Domain/Events/Assets/
│   └── OpeningAssetsPosted.cs               # NEW: outbox event
├── Application/Assets/Depreciation/Opening/ # NEW: import/post commands, validators
├── Application/Accounting/Integration/Assets/
│   └── OpeningAssetsPostedHandler.cs        # NEW: entry via accounting commands
├── Application/Common/Services/
│   └── AssetValuationService.cs             # MODIFY: first-line opening + sum
├── Application/Common/Security/
│   └── PermissionCodes.cs                   # + AssetDepreciation.Import
├── Infrastructure/Data/Configurations/      # RunKind, scoped line key, settings
├── Infrastructure/Services/
│   └── OpeningAssetsExcelReader.cs          # NEW: ClosedXML parse service
├── Web/Endpoints/Assets/
│   └── AssetDepreciationOpening.cs          # NEW: IEndpointGroup
└── Web/ClientApp/src/features/assets/       # NEW: import screen (RTL, React Query)

tests/
├── Application.UnitTests/                   # valuation math, validators
├── Application.FunctionalTests/Assets/      # lifecycle, balance, gates, idempotency
└── Web.AcceptanceTests/                     # import journey (Reqnroll + Playwright)
```

**Structure Decision**: existing Clean Architecture layout extended in place; no new projects. Excel parsing lives in Infrastructure behind an Application-owned abstraction (Constitution I).

## Complexity Tracking

No Constitution violations. Required governance gate (not a violation): **DEP-033 must be accepted
before implementation** (new settings entity, unique-index evolution, contract additions — Principle XII).
