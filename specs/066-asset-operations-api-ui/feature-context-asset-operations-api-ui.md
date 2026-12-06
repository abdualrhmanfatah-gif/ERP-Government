# Feature Context: Asset Operations API, HTTP Contracts, and UI

## Document Metadata

- **Generated**: 2026-12-04
- **Input Type**: existing_document + user request
- **Source**: User request to begin studying the new API requirements, HTTP contracts, and UI, based on `specs/065-asset-operations-redesign`
- **Status**: DISCOVERY_COMPLETE

---

## Original Request

> اريد البداء بدراسه متطلبات واجهات API الجديدة وعقود HTTP وواجهة المستخدم

## Problem Statement

The redesigned asset operation use cases and domain model exist, but the HTTP surface and UI for most operation workflows were deliberately deferred. The handoff says the legacy operation endpoints were removed and the current ClientApp still targets legacy routes; the user has now asked to begin the follow-on requirements study. No production error counts, usage frequency, or support-ticket data were found, so the frequency and operational impact need stakeholder confirmation.

**Evidence**: `specs/065-asset-operations-redesign/handoff.md` documents the missing replacement endpoint groups, processing-indicator presentations, absent browser coverage, and ClientApp compatibility gap. `src/Web/Endpoints/Assets/AssetReceipts.cs` is an existing endpoint example; current ClientApp hooks still call paths such as `/api/AssetCounts` and `/api/AssetTransfers`.
**Frequency**: Unknown; no usage or incident telemetry reviewed.
**Impact**: Users cannot complete the redesigned operation workflows through a coherent, supported HTTP/UI surface. Existing frontend calls can target routes no longer registered.

## Core Intent Analysis

### WHO (Target Users)

- Staff with permission to prepare asset operation documents.
- Reviewers who submit, approve, or return documents for correction.
- Authorized operators who monitor failed background posting and re-drive a failed stage.
- Read-only users who browse operation lists, details, and asset history.

These are capability-based actors inferred from the use-case permission contract; job titles and role assignments are not specified.

### WHAT (Desired Outcome)

Define a complete and reviewable set of HTTP contracts and user workflows for the redesigned asset operations, including the browser UI and acceptance scenarios, so the existing application use cases can be used without depending on deleted legacy routes.

### WHEN (Trigger Conditions)

Users prepare or inspect asset operations, submit them for review, approve or return them, execute approved work, inspect resulting history, or investigate and re-drive failed posting processing.

### WHY (Problem Being Solved)

The application layer now models operation-scoped workflows, while the web surface was explicitly left to a later specification. The frontend still contains legacy operation pages and hooks, leaving the boundary between the redesigned application use cases and user-facing workflows undefined.

## Non-Goals (Explicit Exclusions)

| Non-Goal | Rationale |
|----------|-----------|
| Reworking the asset domain model or financial business rules | These are the subject of spec 065 and its use-case contracts; this study should map them to consumers. |
| Introducing a new identity, role, or permission system | Existing authorization is permission-based; the follow-on surface should use the defined permissions unless a stakeholder identifies a specific gap. |
| Changing outbox retry, posting, or journal-entry behavior | The processing behavior is already defined in spec 065 and DEP-034; this study covers how users observe and invoke it. |
| Redesigning unrelated ERP modules or global navigation | Keep the study focused on asset operations and the existing asset register/reference screens needed to reach them. |

## Codebase Research

### Similar Patterns Found

#### Endpoint group discovery and authorization

- **Location**: `src/Web/Infrastructure/WebApplicationExtensions.cs:12-27`; `src/Web/Endpoints/Assets/Assets.cs:16-33`
- **What it does**: discovers `IEndpointGroup` classes and defaults each group to `/api/{ClassName}`. Existing asset endpoints apply named permissions per route and declare response types.
- **Relevance**: provides a concrete convention for documenting route names, authorization, and OpenAPI responses in the new HTTP contract.
- **Reusable**: endpoint discovery, permission policies, `Produces<T>()`, and `Result` to ProblemDetails conversion.

#### Receipt API as the current operation example

- **Location**: `src/Web/Endpoints/Assets/AssetReceipts.cs:16-66`
- **What it does**: exposes list, detail, processing-status, create, add-line, inspection, and execute operations with permission-specific authorization.
- **Relevance**: receipts are already operation-based and show the live HTTP layer's shape. They are also the likely precedent for shared lifecycle routes, but the exact cross-operation contract remains undecided.
- **Reusable**: query pagination, route grouping, command dispatch, and `ToProblemDetails()` handling.

#### Existing asset UI structure

- **Location**: `src/Web/ClientApp/src/features/assets/`; examples include `assets/pages/AssetsListPage.tsx`, `asset-counts/pages/CountsListPage.tsx`, `asset-transactions/transfers/pages/TransfersListPage.tsx`, and `asset-depreciation/pages/DepreciationDetailPage.tsx`.
- **What it does**: provides list/detail/create/edit pages, React Query hooks, status labels, and shared UI primitives across asset features.
- **Relevance**: shows existing navigation and interaction patterns, but operation pages and hooks still reflect legacy resources and must be reconciled against the redesigned use cases.
- **Reusable**: existing page components, React Query conventions, `StatusBadge`, form schemas, and Arabic-first RTL styling where they remain valid.

#### Error and workflow contracts

- **Location**: `specs/065-asset-operations-redesign/contracts/use-cases.md:1-60` and sections 2-11; `docs/ui-patterns.md`
- **What it does**: specifies business result categories, stable error codes, permission names, concurrency/idempotency behavior, operation lifecycle, and processing-state semantics.
- **Relevance**: supplies requirements that the future HTTP and UI documents must preserve instead of redefining them.
- **Reusable**: error-code list, lifecycle preconditions, processing semantics, and shared UI patterns.

### Existing Infrastructure

- Application use cases exist for receipts, registrations, transfers, disposals, revaluations, impairments, depreciation, counts, journal links, shared lifecycle, reversal, processing status, and re-drive.
- Permissions are already defined in `src/Application/Common/Security/PermissionCodes.cs`; the handoff states 58 `Asset*` codes are available.
- ASP.NET endpoint groups are discovered automatically and checked by `AuthorizationStartupValidator`.
- The frontend uses React 19, React Query, the shared API wrapper, generated `web-api-client.ts`, shadcn/ui primitives, and Arabic-first RTL rules.
- The operation design keeps document status separate from posting status. The outbox is the processing source; safe error code/message, trace id, and last attempt time must reach the UI without exposing raw exception text.

### Code References

- `specs/065-asset-operations-redesign/handoff.md:1-49` - deferred route groups, processing-indicator views, acceptance coverage, and known frontend compatibility gap.
- `specs/065-asset-operations-redesign/contracts/use-cases.md:1-60` - API-facing result, authorization, idempotency, and posting constraints.
- `specs/065-asset-operations-redesign/contracts/use-cases.md:70-230` - operation lifecycle and operation-specific contracts.
- `src/Web/Endpoints/Assets/AssetReceipts.cs:16-66` - current operation endpoint pattern.
- `src/Web/Infrastructure/WebApplicationExtensions.cs:12-27` - endpoint discovery and default route prefix.
- `src/Application/Assets/Operations/Queries/GetProcessingStatus/GetProcessingStatusQuery.cs:37-60` - processing-status query and response projection.
- `src/Application/Assets/Operations/Commands/ReDriveOperationProcessing/ReDriveOperationProcessingCommand.cs:31-80` - authorized application use case for retrying a selected failed processing stage.
- `src/Web/ClientApp/src/shared/api/index.ts:20-61` - shared frontend API wrapper and error parsing.
- `src/Web/ClientApp/src/features/assets/asset-counts/hooks/useCounts.ts:10-17` - current legacy count API calls.
- `src/Web/ClientApp/src/features/assets/asset-transactions/transfers/hooks/useTransfers.ts:20-76` - current legacy transfer API calls.

## Use Scenarios

### Scenario 1: Prepare and submit an operation

**Actor**: Authorized asset preparer.
**Trigger**: A receipt, registration, transfer, disposal, valuation, impairment, depreciation run, or count must be recorded.
**Goal**: Create or edit a draft with its lines, then submit it for review.
**Expected Outcome**: The user sees validation errors in a useful form, can reopen the saved document, and sees its current lifecycle status.

### Scenario 2: Review and decide

**Actor**: Authorized reviewer.
**Trigger**: A submitted operation is awaiting a decision.
**Goal**: Inspect the document and approve it or return it with a reason.
**Expected Outcome**: The decision and reason are recorded; separation-of-duties and concurrency failures are explained without losing the current document context.

### Scenario 3: Execute approved work and inspect the result

**Actor**: Authorized executor or read-only asset user.
**Trigger**: An approved operation is ready for execution or a completed operation needs review.
**Goal**: Execute the operation and inspect its resulting asset history and, where applicable, produced journal links.
**Expected Outcome**: The UI distinguishes operation lifecycle status from background posting status and does not claim completion before required confirmations exist.

### Scenario 4: Investigate failed posting

**Actor**: Authorized processing operator.
**Trigger**: A required posting request or confirmation fails after retries.
**Goal**: Identify the affected operation and stage, understand a safe user-facing failure message, and re-drive only the failed stage when permitted.
**Expected Outcome**: The UI shows stage/effect, stable error code, safe Arabic message, trace id, and actual last-attempt time; retry does not duplicate the ledger effect.

### Scenario 5: Record and review a physical count

**Actor**: Counter and authorized reviewer.
**Trigger**: A physical inventory count is opened for an asset scope.
**Goal**: Record lines, review the count, complete it, and use valid unregistered-found lines in later registration.
**Expected Outcome**: Large counts are navigable, review-before-completion is enforced visibly, and completed counts cannot be edited.

## Gap Analysis

| # | Category | Gap Description | Impact |
|---|----------|-----------------|--------|
| 1 | Scope | The handoff names eight replacement endpoint groups, but does not give a delivery order or define whether all operation types must ship together. | API and UI scope may be too broad for one deliverable or leave a workflow incomplete. |
| 2 | User | The domain is permission-based, but the intended people, responsibility boundaries, and review queues are not defined as user journeys. | Navigation, queue ownership, and accessible actions may not match daily work. |
| 3 | Behavior | List/search/filter/sort requirements and line pagination are only partly described in use-case contracts. | Different pages may expose inconsistent or insufficient query behavior. |
| 4 | Behavior | The handoff requires three processing-indicator presentations but does not define monitor filters, default ordering, or which operations appear there. | Operators may not be able to find or prioritize blocked work. |
| 5 | Integration | Current ClientApp features still call legacy routes while the API groups were removed; the handoff says the client does not compile against the regenerated client. | Existing screens may fail at build time or receive SPA HTML instead of API JSON. |
| 6 | Acceptance | The handoff says the old asset browser feature was removed and no active acceptance feature remains. | User-visible workflows lack an agreed browser-level completion criterion. |

## Questions Requiring Resolution

### Q1: Delivery boundary

- **Category**: Scope
- **Owner**: User/Stakeholder
- **Blocking**: Yes
- **Gap**: Whether all operation families must be delivered in one increment.
- **Question**: Should the first delivery cover every operation family in the handoff, or should it be phased? If phased, which workflow is the first release priority?
- **Options**:
  - A) All operation families together: receipts, registrations, lifecycle, transfers, disposals, revaluation/impairment, depreciation, counts, journal links, and processing follow-up.
  - B) Phase delivery: choose the first workflow and carry the rest in later increments.
- **Why It Matters**: This determines the first contract set, navigation footprint, and acceptance scenarios.
- **Resolution**: _pending_

### Q2: User responsibility and queue ownership

- **Category**: User
- **Owner**: User/Stakeholder
- **Blocking**: Yes
- **Gap**: Use-case permissions exist, but the business actors and work-queue ownership are not stated.
- **Question**: Which staff responsibilities should the UI support, and should submitted items appear in one shared review queue or separate queues by operation type/unit?
- **Options**:
  - A) One shared queue for authorized reviewers.
  - B) Separate queues by operation type.
  - C) Separate queues by organizational unit.
- **Why It Matters**: Queue ownership affects the core review journey, default filters, and permissions presented on each page.
- **Resolution**: _pending_

### Q3: Processing monitor audience and actions

- **Category**: Behavior
- **Owner**: User/Stakeholder
- **Blocking**: Yes
- **Gap**: Processing status and manual re-drive are specified, but how operators locate and act on failed items is not.
- **Question**: Should the processing follow-up screen list all pending/failed operations, or only failed items requiring intervention? Should re-drive be available from both the operation detail and the monitor?
- **Options**:
  - A) Failed items only; re-drive from monitor and operation detail.
  - B) Pending and failed items; re-drive from monitor and operation detail.
  - C) Failed items only; re-drive from operation detail only.
- **Why It Matters**: Determines alerting, screen filters, action placement, and the expected operator workflow.
- **Resolution**: _pending_

### Q4: Operation-list discovery

- **Category**: Behavior
- **Owner**: User/Stakeholder
- **Blocking**: Non-blocking
- **Gap**: The contracts define paged list queries for some use cases but do not settle the user-facing filters and sort priorities consistently.
- **Question**: Which list filters are required at launch: operation number, status, date range, asset/group, source, organizational unit, creator, or reviewer?
- **Why It Matters**: Filters affect query contracts and determine whether users can find work across large operation histories.
- **Resolution**: _pending_

### Q5: Browser acceptance scope

- **Category**: Acceptance
- **Owner**: Design/Engineering
- **Blocking**: Non-blocking
- **Gap**: The handoff requests browser scenarios but does not define the minimum first-release flows.
- **Question**: Which visible workflows must be covered in the first browser acceptance pass: login/access, create/edit draft, submit/review, execute/history, and failed-posting re-drive?
- **Why It Matters**: Defines a verifiable user-facing completion bar and protects the rebuilt API/UI from regressions.
- **Resolution**: _pending_

## Parking Lot (Deferred Ideas)

| Idea | Source | Priority for Future |
|------|--------|---------------------|
| Role-specific dashboards independent from the current permission model | Not required by the supplied contracts | Low |
| Cross-module approval inbox spanning non-asset workflows | Outside the asset operation handoff | Medium |
| Advanced analytics over asset operation throughput and failure rates | No metrics requirements supplied | Low |

## Goals (Pending Resolution)

1. Publish an HTTP contract that exposes the existing asset operation use cases with stable authorization, status, error, concurrency, and pagination behavior.
2. Reconcile and rebuild asset operation screens and API hooks against that contract.
3. Provide operation lifecycle and processing visibility, including safe failure details and guarded re-drive.
4. Define Arabic-first RTL acceptance scenarios for the agreed release scope.

## Next Steps

After the blocking questions are resolved:

1. Update the scope and user journeys in this context document.
2. Draft the follow-on specification's requirements and HTTP contract from `contracts/use-cases.md` and the selected flows.
3. Map existing asset pages to keep, replace, or remove, and document page-level states and permissions.
4. Define acceptance scenarios and regenerate the OpenAPI document and frontend client as part of implementation planning.
