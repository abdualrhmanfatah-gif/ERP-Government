# DEP-038: Chart of Accounts Replaced With the Unified Government Model, Invariants Derived From Codes

**Date**: 2026-12-06
**Status**: Accepted
**Scope**: `src/Infrastructure/Data/Seeds/AccountSeedData.cs`, `src/Infrastructure/Data/Seeds/JournalEntrySeedData.cs`, `tests/Application.UnitTests/Accounting/AccountingChartSeedTests.cs`, `tests/Application.UnitTests/Payments/CreateAccrualEntryTests.cs`

## Context and decision

The operational chart (~130 hand-maintained accounts with explicit
`accountGroupId` / `NormalBalance` / `IsPostable` per row) was replaced by the
full unified government model chart for the fund (833 accounts, sections
12–18, 21–28, 31–36, 41–45). Appending was not possible: the two lists overlap
on many codes with different names and semantics (`122` project subtree,
`2316` intangible vs mineral-wealth depreciation, `1812`, `1821` children,
section 11 exists only in the old list), and duplicates throw in
`ValidateDefinitions`.

**Decisions**:

1. **Rows carry only `(Code, Name, ParentCode)`.** The dead third argument
   (`accountGroupId`, ignored by `UpsertAccountsAsync`) and the hand-declared
   `NormalBalance` / `IsPostable` are removed from `AccountDefinition` and
   `D(...)`.
2. **Invariants are derived, not declared:**
   - group = `Code[..3]`, parent = `Code` minus its last digit,
     `Level = Code.Length` (unchanged seeder mechanics);
   - `IsPostable` = the account is a leaf (no other account names it as
     parent); headers are never postable;
   - `NormalBalance` follows the section: `1`/`3` → Debit, `2`/`4` → Credit.
3. **Contract accounts absent from the model are preserved:** the whole
   section 11 (fixed assets; opening-balance lines
   `1121 1122 1141 1151 1158 1159 1161 1162`), bank accounts `18211`/`18212`,
   and the equity opening account `2822` (DEP-033/063 opening-assets import).
4. **`352216 مساعدات مرضية` is remapped to `36216`** under the new
   `3621 الإعانات النقدية`; its old parent `35221` no longer exists in the
   model (the old `3522` is now indirect taxes). Runtime documents reference
   accounts by `AccountId`, so only the seed code changes. The accrual unit
   test mock was aligned.
5. **One opening-balance remap:** `2316` → `2318` (intangible-asset
   depreciation moved to `2318`; in the model `2316` is mineral-wealth
   depreciation).
6. **Dotted placeholder rows are excluded** (`1718 3282 3283 3292 3293 3328
   3368 3378 3396–3398 3538 36524 3698` and the `مجموعة (2) حسابات différentes`
   comment row) — consistent with the seed's "not applicable ⇒ not seeded"
   policy; they can be added later by upsert once named.
7. **Base group list extended and renamed:** added sections `14 15 16 17`
   (Asset), `24` (Liability), `33 34 36` (Expense); renamed `2` → المطلوبات,
   `3` → المصروفات, `25/26/27` → «النقص في …», and cleaned template prefixes
   («مجموعة (n) …», «حـ/ 41ع …»).

## Consequences

- The seeder is an **upsert**: it never deletes. Existing local databases keep
  the orphaned old accounts (`281 2812`, old `122` names, …); run
  `scripts/reset-ef-database.ps1 -Force` locally for a clean chart. Tests boot
  fresh databases, so they are unaffected.
- Contra-revenue accounts (`4112 4113 4122 4167 …`) carry the **section**
  normal balance (Credit). If statements ever require debit-normal contra
  accounts, add per-code exceptions — deliberately not now.
- Group names for sections 14–17 / 25–27 keep the budget-template wording
  («الزيادة في …» / «النقص في …»); renaming later is a seed-only edit.

## Verification

- `AccountingChartSeedTests` guards: unique codes, one-digit-shorter parents,
  level = code length, leaf ⇒ postable / header ⇒ not, section normal balance,
  every `Code[..3]` resolves to a level-3 account, and every two-digit section
  has a base group definition.
- `JournalEntrySeedTests` still passes: all opening-balance codes exist and are
  postable in the new chart (833 accounts).
- `dotnet test tests/Application.UnitTests`: 918/919 pass; the single failure
  (`Assets.Counts.CountScopeTests`) predates this change and belongs to the
  in-flight asset-operations work (no reference to accounting seeds).
