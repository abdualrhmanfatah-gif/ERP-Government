# Feature Specification: Asset Operations API, Contracts, and User Interface

**Feature Branch**: `066-asset-operations-api-ui`

**Created**: 2026-12-04

**Status**: Draft

**Input**: User description: `specs/066-asset-operations-api-ui/feature-context-asset-operations-api-ui.md` — publish the HTTP contracts and Arabic-first browser workflows for the asset operations redesigned in spec 065.

## Clarifications

### Session 2026-12-04

- Q: When a physical count is reviewed before completion, must the reviewer be a different person from the counter who recorded the lines? → A: No. A user holding both permissions may record and review the same count; no count-specific separation-of-duties rule is added.
- Q: For a physical count of 100,000 or more assets, which line-entry methods must the first release support? → A: Auto-generate registered lines from the frozen scope, then mark found/not-found and add unregistered-found lines manually, plus spreadsheet import for bulk line updates.
- Q: Must the first release include printable or exportable operation documents, such as a print view or PDF/Excel download? → A: No. Print and PDF/Excel export are deferred; the on-screen and audited record is authoritative for this release.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Prepare, save, and submit an asset operation (Priority: P1)

An authorized preparer records an asset operation — receipt, registration, transfer, disposal, revaluation, impairment, depreciation run, or physical count — by creating a draft, adding and editing its lines, correcting validation errors, reopening the saved draft, and submitting it for review.

**Why this priority**: Every other workflow depends on a saved, complete operation document. Without a usable preparation journey the redesigned application use cases cannot be reached by any user.

**Independent Test**: Create a receipt draft with one line, omit the mandatory location, observe the field error, correct it, save, reopen the draft, and submit it. The document is saved without data loss, reopens with the same header, lines, and version, and reaches the submitted state with its submitted metadata recorded.

**Acceptance Scenarios**:

1. **Given** an authorized preparer on the operation list, **When** they create a draft of any of the eight operation types with its mandatory header fields and at least one valid line, **Then** the document is saved with a unique operation number and a draft status.
2. **Given** a draft containing an invalid line — for example a line with no source, two conflicting sources, or a quantity above the source's available quantity, **When** the preparer saves, **Then** the line is rejected, the error is bound to the exact field and shown in Arabic, and no partial document is saved.
3. **Given** a previously saved draft, **When** the preparer reopens it, **Then** the header, the lines, and the current version are restored exactly and no data is lost.
4. **Given** a complete draft, **When** the preparer submits it, **Then** the status becomes submitted, the submitter and submission time are recorded, and the document appears for review.
5. **Given** a draft with no lines for an operation type that requires lines, **When** the preparer submits, **Then** submission is rejected with an actionable Arabic message and the draft stays editable.
6. **Given** a user without prepare permission, **When** they attempt to create or edit an operation, **Then** the action is refused by the server and no document or line changes are persisted (Principle VII).
7. **Given** a draft changed in another session, **When** the preparer saves using a stale version, **Then** the save is rejected with a conflict message, the entered values are preserved, and the preparer can reload the latest version.

---

### User Story 2 - Review a submitted operation and decide (Priority: P1)

An authorized reviewer finds submitted operations from all operation types in one review queue, inspects the document, and either approves it or returns it for correction with a mandatory reason.

**Why this priority**: The redesigned lifecycle is approval-driven. Without a review and decision journey, approved work can never be executed.

**Independent Test**: Submit two operations in two different types, open the shared queue, approve one, and return the other with a reason. The first becomes approved with decision metadata, the second returns to draft with the reason retained in history, and a user who created the work cannot approve it.

**Acceptance Scenarios**:

1. **Given** an authorized reviewer, **When** they open the review queue, **Then** submitted operations from every operation type appear with operation number, type, date, creator, submission time, and status, and can be filtered by type, status, date range, and organizational unit.
2. **Given** a submitted operation, **When** the reviewer approves it, **Then** the status becomes approved, the approver and decision time are recorded, and execution becomes available to an authorized executor.
3. **Given** a submitted operation, **When** the reviewer returns it with a reason, **Then** the status returns to draft, the return decision and reason are recorded in history, and the preparer can edit and resubmit.
4. **Given** a submitted operation, **When** the reviewer attempts to return it without a reason, **Then** the return is rejected with a field error and the operation stays submitted.
5. **Given** a reviewer who created or last modified the operation in the current review cycle, **When** they attempt to approve it, **Then** the approval is refused with a clear separation-of-duties message and the operation stays submitted.
6. **Given** two reviewers acting on the same submitted operation at the same time, **When** one approves and the other returns it, **Then** exactly one decision succeeds and the other receives a conflict while keeping the document context.
7. **Given** a user without review permission, **When** they open the queue or attempt a decision, **Then** the queue is not accessible and the decision is refused by the server.

---

### User Story 3 - Execute approved work and inspect the result (Priority: P2)

An authorized executor runs an approved operation, then follows its outcome: the operation stays approved while its required financial effects are pending, becomes completed only after every required effect is confirmed, and its asset history and journal links become visible.

**Why this priority**: Execution is where the redesigned business rules produce their financial and asset effects. Users must see the truth about what has and has not completed.

**Independent Test**: Approve a financially effective operation, execute it, observe the awaiting-posting indicator while the document remains approved, wait for confirmation, and verify the document becomes completed with the asset history and journal link visible. Re-execute and re-submit attempts must not duplicate the effect.

**Acceptance Scenarios**:

1. **Given** an approved non-financial operation, **When** the executor executes it, **Then** the operation becomes completed and its asset history reflects the effect.
2. **Given** an approved financially effective operation, **When** the executor executes it, **Then** the operation is accepted, its processing indicator shows awaiting posting, and its document status remains approved.
3. **Given** an executed operation whose required effects are all confirmed, **When** the user refreshes the detail, **Then** the document is completed, the completion time is shown, the asset history is updated, and every produced journal link is visible.
4. **Given** an executed operation with more than one required financial effect, **When** only some effects are confirmed, **Then** the operation is not shown as completed and the outstanding effects are visible.
5. **Given** a posting failure, **When** the executor inspects the operation, **Then** the failure is shown independently of the document status with a safe Arabic message, a stable error code, a trace identifier, and the actual last-attempt time (Principle XIII).
6. **Given** a completed operation, **When** an authorized user reverses it, **Then** a new linked reversal operation is created, the original remains visible, and reversing a reversal or reversing an already reversed operation is refused.
7. **Given** an approved operation whose posting has already started, **When** a user attempts to cancel it, **Then** cancellation is refused and the user is told that posting is in progress; a concurrent cancel and execute must have exactly one winner (Principle IV).

---

### User Story 4 - Investigate and re-drive a failed posting (Priority: P2)

An authorized processing operator opens a follow-up screen, finds operations whose posting stage has failed, understands the affected stage and effect, and re-drives only the failed stage without creating a duplicate ledger effect or repairing data directly.

**Why this priority**: The outbox guarantees durable processing, but an operator must be able to recover terminally failed work. Without this journey a failed operation is stuck forever.

**Independent Test**: Force a posting confirmation to fail, open the processing follow-up screen, verify the failed operation, stage, safe message, code, trace identifier, and last-attempt time, re-drive the stage, and verify the operation becomes unblocked without a second journal entry.

**Acceptance Scenarios**:

1. **Given** an authorized operator, **When** they open the processing follow-up screen, **Then** only operations with at least one failed processing stage are listed, ordered oldest failed attempt first, with filters for operation type, stage/effect, and date range.
2. **Given** a failed operation, **When** the operator opens its detail, **Then** the processing indicator shows the failed state, the affected stage and effect, a safe Arabic message, the stable error code, the trace identifier, and the actual last-attempt time.
3. **Given** a failed operation, **When** the operator chooses re-drive from the monitor or from the operation detail, **Then** only the failed stage is reset, the indicator shows the retry state, and the final outcome becomes visible without creating a second journal entry.
4. **Given** a processed request with a failed confirmation, **When** re-drive is requested, **Then** only the confirmation is re-driven and the successful request is not resent.
5. **Given** a target that is missing, ambiguous, or not failed, **When** re-drive is requested, **Then** the request is refused with a stable error and no processing record is reset.
6. **Given** a user without the processing re-drive permission, **When** they attempt re-drive, **Then** the action is refused by the server.
7. **Given** any failed processing presentation, **When** it renders, **Then** it never displays the raw exception text; the raw text remains only in developer diagnostics.

---

### User Story 5 - Conduct, review, and complete a physical count (Priority: P2)

A counter opens a physical count for an asset scope, records registered and unregistered-found lines — including very large counts — a reviewer reviews it, and the count is completed only after review. Completed counts are immutable and can feed later registrations.

**Why this priority**: Counts are the evidence base for recognition and reconciliation, and the redesigned contracts add a mandatory review-before-completion gate that users must be able to complete.

**Independent Test**: Start a count, record a registered line and an unregistered-found line, attempt completion before review, observe the rejection, review the count, complete it, and verify that later edits are refused and that a registration can cite the completed, reviewed count line.

**Acceptance Scenarios**:

1. **Given** an authorized counter, **When** they start a count for a scope, **Then** the scope label and snapshot time are frozen, the registered assets are generated as count lines, the count is available for marking and spreadsheet import, and duplicate counting of the same registered asset is refused.
2. **Given** an unregistered found item, **When** the counter records it without a description or physical location, **Then** the line is rejected with field errors and no invented system data is stored.
3. **Given** a count with 100,000 or more lines, **When** the user browses it, **Then** lines are delivered in pages with filtering and the count is not rejected or truncated because of its size.
4. **Given** an approved count that has not been reviewed, **When** the user attempts to complete it, **Then** completion is rejected with an actionable Arabic message and the count stays open.
5. **Given** a reviewed count, **When** the user completes it, **Then** the completion time is recorded and the count becomes completed.
6. **Given** a completed count, **When** any user attempts to edit its header or lines, **Then** the edit is refused and the stored count remains unchanged.
7. **Given** a count line representing an unregistered found item, **When** a registration cites it before the count is completed and reviewed, **Then** the link is refused; after completion and review the link is allowed, re-checked at execution, and produces at most one effective registration.
8. **Given** two counters editing the same count line, **When** both save, **Then** one succeeds and the other receives a conflict without losing the first counter's data.

---

### User Story 6 - Browse asset operations and asset history (Priority: P3)

A read-only asset user browses operation lists and details, follows an asset's complete history as of a chosen date, and sees carrying values and journal links without being able to change anything.

**Why this priority**: Visibility is the baseline value of the module, and it lets users verify that preparation, review, and execution produced the expected record. It is lower priority because it depends on the write journeys existing first.

**Independent Test**: Open the operation list, filter by type, status, and date, open a completed operation, and open an asset's history as of a past date. The results match the stored operations, include reversals, show the derived carrying value, and expose no mutating action.

**Acceptance Scenarios**:

1. **Given** an authorized read-only user, **When** they open an operation list, **Then** they can filter by operation number, type, status, date range, asset or asset group, organizational unit, creator, and reviewer, and the list is paged and sorted newest first by default.
2. **Given** a read-only user, **When** they open an operation detail, **Then** they see the header, the type-specific data, paged lines, document status, processing indicator, journal links, and only the actions their permissions allow.
3. **Given** an asset with registrations, transfers, adjustments, and reversals, **When** the user opens its history as of a date, **Then** every operation touching the asset is shown, including reversed originals and their reversals, without erasing history.
4. **Given** a missing operation, an empty result, and a failed query, **When** the user encounters each, **Then** the interface distinguishes not found, no data, and failure instead of showing one generic empty state.
5. **Given** a user without view permission, **When** they attempt to open the list or a detail, **Then** access is refused and no operation data is returned.

---

### Edge Cases

- A draft is submitted with zero lines when its operation type requires lines.
- A returned operation is edited and resubmitted; the earlier return reason and decision remain in history.
- Two reviewers approve and return the same operation concurrently.
- An approved operation is cancelled after a posting message exists; the cancel is refused and the operation remains recoverable only through re-drive or reversal.
- A cancel and an execute race on the same approved operation; exactly one must win and no ledger entry may exist for a cancelled operation.
- A posting request succeeds but the confirmation fails; the failure stays visible and only the confirmation can be re-driven.
- More than one processing message or no processing message matches the operation stage; the state is shown as an integrity problem, never as success.
- A re-drive is attempted on an operation that is not failed, or on an ambiguous stage.
- A reversal is attempted on a reversal, on an already reversed operation, or while a later blocking operation exists.
- A count is completed without review, or reviewed twice, or edited after completion.
- A count-sourced registration cites a count that is not completed, not reviewed, reversed, or cancelled.
- A registration or receipt line cites a source that became invalid, reversed, or exhausted between preparation and execution.
- A fiscal period is locked between approval and execution.
- A stale version is submitted on any mutating action.
- A user's permission is removed while a screen is open, or the session expires while a form is being edited.
- A very large operation is opened and a page of lines is requested while the document is still processing.
- A legacy operation address is opened or refreshed directly; it must not return page markup in place of an API response or silently target a deleted route.
- Currency amounts are compared or displayed across currencies; the conversion must be server-side and the user must see base-currency values.

## Requirements *(mandatory)*

### Functional Requirements

#### A. Published service contract and access control

- **FR-001**: The system MUST publish a stable, documented service contract for all eight redesigned operation families — receipt, registration, transfer, disposal, revaluation, impairment, depreciation, and count — so that no operation workflow depends on a removed legacy route.
- **FR-002**: The contract MUST expose every operation use case needed for prepare, line management, shared lifecycle, execution, reversal, cancellation, processing status, and processing re-drive.
- **FR-003**: Every published operation MUST require its named permission, and authorization MUST fail closed; frontend hiding or disabling is a convenience and the server remains the sole authority (Principle VII).
- **FR-004**: Every mutating request MUST round-trip the operation's optimistic-concurrency version, and a stale version MUST be rejected as a conflict rather than silently overwriting a newer change (Principle VI).
- **FR-005**: The contract MUST define success and failure shapes for every operation. Expected business failures MUST carry a stable code, a semantic category, a safe Arabic message, a field target where applicable, and a trace identifier. Raw exception text and infrastructure detail MUST NOT appear in any response (Principle XIII).
- **FR-006**: The contract MUST distinguish invalid input, missing authentication, denied permission, missing resource, state or concurrency conflict, rate limiting, unexpected fault, and known temporary unavailability (Principle XIII).
- **FR-007**: List queries MUST support paging, filtering, and a defined default sort; detail queries MUST page operation lines; neither the page size nor an input batch limit may cap the total number of lines an operation can hold (Principle III, VI).
- **FR-008**: The published contract MUST remain the single source of truth for the browser client; the generated client MUST be regenerated and the browser build MUST pass before the feature is considered delivered (Principle IX).
- **FR-009**: Removing, renaming, or reshaping a published endpoint or payload field MUST be treated as a breaking change and MUST require a decision record before implementation (Principle IX, XII).

#### B. Lifecycle, financial behavior, and domain rules

- **FR-010**: The system MUST enforce one lifecycle for every operation: draft to submitted to approved to completed, with submitted-to-draft return, terminal cancellation, and reversal. Invalid transitions MUST be rejected server-side (Principle III).
- **FR-011**: Submission MUST require the operation to be a draft with its required lines. Approval MUST require a submitted operation and MUST refuse a creator or current-cycle modifier under separation of duties. Return MUST require a mandatory reason. Cancellation MUST require a reason and MUST be allowed only from draft or submitted, or from approved when no posting has started and no execution has occurred. Reversal MUST require a completed, not already reversed original (Principle III, VII, VIII).
- **FR-012**: All domain rules, source validity, quantity limits, allocation limits, currency conversion, period locking, and separation-of-duties checks MUST be enforced server-side; the interface may preview them but MUST NOT be their enforcement (Principle III).
- **FR-013**: Execution of a financially effective operation MUST keep the document approved until every required financial effect is confirmed. The interface MUST NOT claim completion before that point, and a partially confirmed multi-effect operation MUST NOT appear completed (Principle IV, appearing as Principle III/XIII behavior to users).
- **FR-014**: A cancelled operation MUST never produce a ledger effect. A concurrent cancellation and execution MUST resolve to exactly one outcome, and the losing side MUST receive an explicit conflict rather than a silent success (Principle IV).
- **FR-015**: Reversal MUST create a new linked operation and MUST preserve the original operation and its history. A reversal MUST NOT itself be reversible, and an operation MUST NOT be reversed twice. Reversing an allocated operation MUST affect only that operation's share of a shared entry (Principle IV, VIII).
- **FR-016**: A physical count MUST follow start, record lines, review, complete. Starting a count MUST generate the registered lines from the frozen scope. Users MUST be able to mark each generated line as found or not found, add unregistered-found lines manually, and bulk-update lines through spreadsheet import. Review MUST record reviewer and time without changing the document status to a new state. A user holding both the count-record and count-review permissions MAY review the same count they recorded; no count-specific separation-of-duties rule is added. Completion MUST require review and accounted-for lines. A completed count and all its lines MUST be immutable (Principle III, VIII).
- **FR-017**: A registration that cites a count line MUST require the count to be completed and reviewed at link time and again at execution, and one unregistered-found count line MUST produce at most one effective registration (Principle III, VI).
- **FR-018**: Currency conversion, period-open checks, and source-validity checks MUST be performed on the server at transaction time, and the user MUST see the resulting base-currency amounts with a clearly identified currency (Principle III, IV).
- **FR-019**: Repeated or competing requests — submit, approve, return, execute, cancel, reverse, and re-drive — MUST NOT duplicate a financial effect or a decision history record (Principle II, IV).
- **FR-020**: Every lifecycle decision and every reversal or cancellation MUST record the actor, the decision, the time, the reason where required, and an evaluation snapshot where a rule was applied (Principle VIII).

#### C. Processing visibility and recovery

- **FR-021**: The system MUST show processing status independently of document status in three user-visible modes: awaiting posting, retrying, and failed — needs intervention. The processing state MUST be derived from the existing durable processing record, not from a new operation status or a new tracking table (Principle II, XIII).
- **FR-022**: Every failed processing presentation MUST show the affected stage and effect, the stable error code, the safe Arabic message, the trace identifier, and the actual last-attempt time. The last-attempt time MUST be the recorded attempt time, not a scheduled or lease-derived substitute (Principle XIII).
- **FR-023**: The processing follow-up screen MUST list operations with a failed processing stage, ordered oldest failed attempt first, and MUST allow filtering by operation type, stage or effect, and date range. Re-drive MUST be offered from both the monitor and the operation detail to users holding the re-drive permission (Principle VII).
- **FR-024**: Re-drive MUST resolve the stage and effect on the server from the operation identity, MUST reject a missing, ambiguous, or non-failed target, and MUST reset only the failed stage. A processed request with a failed confirmation MUST re-drive only the confirmation and MUST NOT create a second journal entry (Principle II, IV, XIII).
- **FR-025**: After a re-drive, the operation's visible processing state MUST update without requiring direct data repair, and the interface MUST show the retry outcome rather than leaving the previous state on screen (Principle XIII).
- **FR-026**: No user-facing presentation — list, detail, monitor, notification, or error — may display raw exception text, SQL, stack traces, or infrastructure detail; those remain in developer diagnostics accessible through the trace identifier (Principle XIII).

#### D. Arabic-first user interface

- **FR-027**: Every new screen and component MUST be Arabic-first and right-to-left, MUST render correctly in both light and dark mode, and MUST use only the central design tokens and shared UI primitives (Principle X).
- **FR-028**: Every lifecycle and processing status MUST carry an Arabic text label; color alone MUST NOT convey status. Document status and processing status MUST be visually and semantically distinct (Principle X).
- **FR-029**: The interface MUST provide list, detail, and preparation screens for all eight operation types, shared lifecycle action controls, line paging, filters, and explicit loading, empty, not-found, and failure states (Principle X, XIII).
- **FR-030**: Reviewers MUST have one shared review queue across operation types, with filters for type, status, date range, creator, and organizational unit, and a visible count of items awaiting decision (Principle VII).
- **FR-031**: Action availability MUST follow both permission and lifecycle state. An unavailable action MUST be disabled with an explanation, and a permission decision MUST never be inferred from a hidden button on the server side (Principle VII, X).
- **FR-032**: Validation and failure presentation MUST preserve user input, bind field errors to their full target path, provide a visible form-level fallback, and distinguish a failed query from empty data and from a missing resource (Principle XIII).
- **FR-033**: Session expiry and rendering failure MUST have explicit recovery paths, and permission denial MUST be presented as denial rather than as session expiry (Principle XIII).
- **FR-034**: Navigation entries for operation screens MUST carry their required permission and MUST point to the new routes only. Removed legacy operation routes MUST NOT remain linked, and direct navigation or refresh MUST reach a working screen or API response (Principle IX, X).
- **FR-035**: Large operation grids MUST use server-side paging and filtering; the browser MUST NOT load or truncate the full line set to simulate paging (Principle III, VI).

#### E. Compatibility, acceptance, and measurable behavior

- **FR-036**: Browser acceptance scenarios MUST cover login and access, create and edit a draft, submit and review, execute and inspect history, failed-posting re-drive, and count review and completion. Every scenario MUST assert a visible outcome and MUST NOT rely on placeholder assertions (Principle XI).
- **FR-037**: The existing asset register, asset group, and asset attribute journeys MUST continue to work; only the legacy operation surface is replaced (Principle IX, X).
- **FR-038**: The frontend MUST compile against the regenerated contract, and the application MUST start and serve the new routes without the removed operation endpoints being called (Principle IX, XIII).
- **FR-039**: The measurable performance and volume targets inherited from the operation redesign MUST be preserved in the delivered interface: at least 250,000 assets in the estate, operation documents of at least 250,000 lines without a line-count cap, 100-row line pages, a p95 asset card with carrying value under 500 ms, a p95 line page under 1 second, a p95 asset history as of a date under 2 seconds, a full-estate depreciation run under 4 hours, processing throughput of at least 2,000 lines per minute, entry creation to posting confirmation under 30 seconds, and re-drive to visible state under 60 seconds (Principle III, XI).
- **FR-040**: The delivered surface MUST support at least 50 concurrent users without degradation of the primary journeys (Principle XI).

### Key Entities

- **Asset Operation**: The single shared header for every operation type. It carries the operation number, type, lifecycle status, operation date, reason and notes, creator and last modifier, submitter and submission time, approver and approval time, executor and execution time, version, and the link to a reversal original when applicable.
- **Operation Type Document and Lines**: The type-specific header and line set for receipt, registration, transfer, disposal, revaluation, impairment, depreciation run, and count. Lines carry the type-specific source, asset, quantity, amount, currency, and status evidence required by the operation contracts.
- **Asset**: The asset register card with its group, custody assignments, condition, status, attribute values, and derived carrying value. Carrying value is a read-time projection, never a stored balance.
- **Journal Link**: The link between an operation and a produced or reversed journal entry, including the allocation share where an existing entry line is allocated to a registration line.
- **Processing Record**: The durable record of a posting request or confirmation, including its stage and effect, status, attempt count, actual last-attempt time, safe error code and message, trace identifier, and retry schedule.
- **Approval and Audit History**: The immutable decision record for submit, approve, return, cancel, and reverse, including actor, decision, time, reason, and rule-evaluation snapshot.
- **Review Queue Item**: A submitted operation awaiting a reviewer decision, presented with its type, number, date, creator, submission time, and status.
- **Count Line**: A counted asset or unregistered found item, with its counted state, description and location where no asset exists, and the review and completion evidence of its parent count.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A preparer can create, save, reopen, and submit each of the eight operation types in under 5 minutes excluding line-data entry, with zero lost drafts caused by validation, conflict, or navigation.
- **SC-002**: 100% of operation workflows complete without calling a removed legacy route, and no operation request receives page markup in place of service data.
- **SC-003**: A reviewer can locate a submitted operation in the shared queue in under 30 seconds using at least type, status, and date filters.
- **SC-004**: 100% of approve, return, execute, cancel, and reverse decisions record actor, time, and reason where required, and the decision is visible in history.
- **SC-005**: No financially effective operation is shown as completed before every required posting is confirmed; the count of operations completed without confirmation is zero.
- **SC-006**: At least 95% of re-drive attempts make the operation's processing state visible within 60 seconds, and re-drive produces zero duplicate ledger effects.
- **SC-007**: 100% of failed processing presentations show a safe Arabic message, a stable error code, a trace identifier, and the actual last-attempt time; the number of raw exception texts exposed to users is zero.
- **SC-008**: Counts of 100,000 or more lines remain navigable with paging, no operation is rejected because of its line count, and the p95 time to load a page of lines is under 1 second.
- **SC-009**: Completed counts reject 100% of subsequent edits, and 100% of count-sourced registrations verify completion and review at both link time and execution.
- **SC-010**: 100% of mutating actions submitted with stale data return a conflict and preserve the user's input; silent overwrites are zero.
- **SC-011**: 100% of unauthorized actions are blocked server-side, and every hidden or disabled action matches the server's permission decision.
- **SC-012**: Every new screen passes Arabic RTL and dark-mode review, and every status shown carries an Arabic text label.
- **SC-013**: The browser acceptance suite covers the agreed flows and passes on a clean build with no placeholder assertions.
- **SC-014**: The existing asset register, group, and attribute journeys pass their regression checks unchanged.
- **SC-015**: At least 50 concurrent users can complete the primary prepare, review, execute, and monitor journeys without degradation.

## Assumptions

- All eight operation families are delivered in one increment, because the goal is a complete and reviewable contract and the redesign's use cases already exist. A phased delivery would leave part of the workflow unreachable.
- A single shared review queue serves authorized reviewers, with filters by operation type and organizational unit. Separate queues per type or unit are deferred until a stakeholder confirms a different operating model.
- The processing follow-up screen lists failed items only, ordered by oldest failed attempt, and re-drive is available from both the monitor and the operation detail. Pending-only monitoring is out of scope for this release.
- The launch list filters are operation number, type, status, date range, asset or asset group, organizational unit, creator, and reviewer. Additional filters are additive and do not change the contract's required behavior.
- Browser acceptance covers login and access, create and edit a draft, submit and review, execute and history, failed-posting re-drive, and count review and completion. Broader cross-module journeys remain outside the asset operations acceptance scope.
- The existing permission system is reused. No new roles, role-assignment UI, or permission model is introduced; any gap found during implementation is raised rather than invented.
- The existing asset register, asset group, and asset attribute screens are kept and remain reachable. Only the legacy operation screens, hooks, and routes are replaced.
- Arabic is the sole user-facing language, and the interface is right-to-left with light and dark modes.
- The redesigned operation tables already carry optimistic-concurrency versions, and the outbox already owns processing state; this feature adds no document status and no processing table.
- Local legacy data is disposable under the redesign decision; this feature performs no data migration and assumes the re-baselined database.
- The published contract is regenerated through the repository's documented contract-generation flow, and the generated browser client is committed with the feature.
- The service-level targets in FR-039 are inherited from the operation redesign and are measured during implementation, not re-chosen here.
- Spreadsheet import for count lines uses a documented template, reports row-level field errors, and saves no partial batch; import request size is bounded, while total count size remains uncapped.

## Out of Scope

- Reworking the asset domain model, financial posting rules, outbox retry/backoff behavior, or journal-entry correctness. Those are owned by spec 065 and its contracts.
- Introducing a new identity, role, or permission system, or building role-specific dashboards.
- Redesigning unrelated ERP modules, global navigation, or cross-module approval inboxes.
- Advanced analytics over operation throughput, failure rates, or user productivity.
- Data migration from the legacy asset operation tables; the redesign intentionally re-baselines instead.
- Mobile-native applications or offline operation entry.
- Printing or PDF/Excel export of operation documents; the on-screen and audited record is authoritative for this release.
