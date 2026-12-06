# Asset test map

This file indexes the current Spec 065 tests. The NUnit fixtures contain the
executable scenarios and assertions; this index does not define a second test
contract.

## Unit tests

| Area | Test location | Coverage |
| --- | --- | --- |
| Domain enums and key types | `tests/Domain.UnitTests/Assets/` and `tests/Application.UnitTests/Assets/AssetLineKeyTypeTests.cs` | Explicit enum values, mapping, and the `int` line-key contract |
| Asset groups and cards | `tests/Application.UnitTests/Assets/AssetGroups/`, `Assets/Assets/`, and `Attributes/` | Group/card validation, updates, queries, and attribute values |
| Receipts and registration | `tests/Application.UnitTests/Assets/Receipts/` and `Registrations/` | Receipt source rules, inspection, registration amounts, count-source guards, and recognition uniqueness |
| Operation lifecycle and recovery | `tests/Application.UnitTests/Assets/Operations/` | Transitions, approval separation, correction cycles, cancellation, reversal, posting-message resolution, and safe processing indicators |
| Transfers, disposals, and depreciation | `tests/Application.UnitTests/Assets/Transfers/`, `Disposals/`, and `Depreciation/` | Transfer shape, gain/loss, currency, depreciation methods, boundaries, posting, and snapshots |
| Revaluation and impairment | `tests/Application.UnitTests/Assets/Revaluations/` and `Impairments/` | Valuation identity, historical effects, impairment recovery, and recovery ceilings |
| Counts and journal links | `tests/Application.UnitTests/Assets/Counts/` and `JournalLinks/` | Count scope/review/freeze rules and journal-link/allocation constraints |

## SQL-backed functional tests

| Area | Test location |
| --- | --- |
| Asset cards and groups | `tests/Application.FunctionalTests/Assets/Assets/` and `AssetGroups/` |
| Receipts and registration | `tests/Application.FunctionalTests/Assets/Receipts/` and `Registrations/` |
| Operation lifecycle, recovery, and reversal | `tests/Application.FunctionalTests/Assets/Operations/` |
| Transfers, disposals, depreciation, and valuation | `tests/Application.FunctionalTests/Assets/Transfers/`, `Disposals/`, `Depreciation/`, and `Revaluations/` |
| Counts and journal allocations | `tests/Application.FunctionalTests/Assets/Counts/` and `JournalLinks/` |

These fixtures require the SQL Server-backed functional-test host. The
registration fixtures and selected depreciation, disposal, and valuation
scenarios are explicitly ignored in the current source; their ignore reasons
are recorded beside the tests. File presence or successful compilation does
not mean those scenarios have run.

## Browser acceptance tests

There is currently no asset-operation browser acceptance feature. The former
lifecycle feature used placeholder/pass-only assertions and depended on UI
surfaces outside Spec 065. Add browser scenarios when the corresponding
endpoint and UI contract is implemented; backend behavior remains covered by
the unit and functional tests above.
