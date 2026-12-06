using ERP_Government.Application.Assets.Receipts.Common;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.FinancialSettings.Entities;
using ERP_Government.Domain.Inventory.Entities;
using ERP_Government.Domain.Organization.Entities;
using ERP_Government.Domain.Parties.Entities;
using ERP_Government.Domain.Parties.Enums;
using ERP_Government.Domain.Procurement.Entities;
using ERP_Government.Domain.Security.Entities;
using ERP_Government.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ERP_Government.Application.FunctionalTests.Assets;

/// <summary>
/// Arrange helpers for the asset functional tests.
/// </summary>
/// <remarks>
/// Respawn wipes every table before each test — roles, permissions, sequences and
/// master data included — so each fixture arranges exactly the rows it needs instead
/// of relying on the startup seeds. Permissions are granted through
/// <c>UserPermissions</c>, which <c>IdentityService.AuthorizeAsync</c> consults for
/// both declarative policies and the row-level per-type operation checks.
/// </remarks>
internal static class AssetTestFixtures
{
    /// <summary>Users this test run already created, keyed by login.</summary>
    private static readonly Dictionary<string, int> PreparedUsers = new();

    /// <summary>
    /// Drops the prepared-user memo. Call at the start of every fixture SetUp:
    /// Respawn wipes the Users table between tests, so identities cached for a
    /// previous test point at rows that no longer exist.
    /// </summary>
    internal static void ResetPreparedUsers() => PreparedUsers.Clear();

    internal static async Task<int> RunAsUserWithPermissionsAsync(string login, params string[] permissionCodes)
    {
        // Users.Login is unique: a second prepared phase for the same login must
        // reuse the row rather than create a duplicate.
        if (PreparedUsers.TryGetValue(login, out var preparedUserId))
        {
            using var reuseScope = FunctionalTestSetup.ScopeFactory.CreateScope();
            var reuseContext = reuseScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var changed = false;
            foreach (var code in permissionCodes.Distinct())
            {
                var permission = await reuseContext.SecurityPermissions
                    .FirstOrDefaultAsync(p => p.Code == code);

                if (permission is null)
                {
                    var separator = code.IndexOf('.');
                    permission = new SecurityPermission
                    {
                        Code = code,
                        Module = separator > 0 ? code[..separator] : code,
                        Action = separator > 0 ? code[(separator + 1)..] : string.Empty,
                        Name = code,
                        IsActive = true
                    };
                    reuseContext.SecurityPermissions.Add(permission);
                    changed = true;
                }

                if (!await reuseContext.UserPermissions.AnyAsync(
                        up => up.UserId == preparedUserId && up.PermissionId == permission.Id))
                {
                    reuseContext.UserPermissions.Add(new UserPermission
                    {
                        UserId = preparedUserId,
                        PermissionId = permission.Id,
                        IsGranted = true
                    });
                    changed = true;
                }
            }

            if (changed)
                await reuseContext.SaveChangesAsync();

            TestApp.RunAsExistingUser(preparedUserId, ["ASST_MGR"]);
            return preparedUserId;
        }

        var userId = await TestApp.RunAsUserAsync(login, "Testing1234!", ["ASST_MGR"]);
        PreparedUsers[login] = userId!.Value;

        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        foreach (var code in permissionCodes.Distinct())
        {
            var permission = await context.SecurityPermissions
                .FirstOrDefaultAsync(p => p.Code == code);

            if (permission is null)
            {
                var separator = code.IndexOf('.');
                permission = new SecurityPermission
                {
                    Code = code,
                    Module = separator > 0 ? code[..separator] : code,
                    Action = separator > 0 ? code[(separator + 1)..] : string.Empty,
                    Name = code,
                    IsActive = true
                };
                context.SecurityPermissions.Add(permission);
                await context.SaveChangesAsync();
            }

            var granted = await context.UserPermissions
                .AnyAsync(up => up.UserId == userId && up.PermissionId == permission.Id);

            if (!granted)
            {
                context.UserPermissions.Add(new UserPermission
                {
                    UserId = userId!.Value,
                    PermissionId = permission.Id,
                    IsGranted = true
                });
            }
        }

        await context.SaveChangesAsync();
        return userId!.Value;
    }

    /// <summary>
    /// Resets (or creates) the unified operation-number sequence so the first number
    /// issued in a test is exactly <c>ASOP-000001</c> (FR-011).
    /// </summary>
    internal static Task EnsureAssetOperationSequenceAsync() =>
        EnsureSequenceAsync("AssetOperation", "تسلسل عمليات الأصول");

    /// <summary>Ensures the asset-card sequence exists, since execution issues card codes.</summary>
    internal static Task EnsureAssetSequenceAsync() =>
        EnsureSequenceAsync("Asset", "تسلسل الأصول");

    internal static async Task<int> CreateLocationAsync(string code)
    {
        var location = new Location { Code = code, Name = $"موقع {code}", IsActive = true };
        await TestApp.AddAsync(location);
        return location.Id;
    }

    internal static async Task<int> CreateAssetGroupAsync(string code)
    {
        var group = new AssetGroup { Code = code, Name = $"مجموعة {code}", IsActive = true };
        await TestApp.AddAsync(group);
        return group.Id;
    }

    internal static async Task<int> CreateUnitAsync(string code)
    {
        var unit = new Unit { Code = code, Name = $"وحدة {code}", IsActive = true };
        await TestApp.AddAsync(unit);
        return unit.Id;
    }

    internal static async Task<int> CreateWarehouseAsync(string code)
    {
        var warehouse = new Warehouse { Code = code, Name = $"مستودع {code}", IsActive = true };
        await TestApp.AddAsync(warehouse);
        return warehouse.Id;
    }

    internal static async Task<int> CreateItemAsync(string code, int unitId, bool isStockManaged)
    {
        var item = new Item
        {
            Code = code,
            Name = $"صنف {code}",
            UnitId = unitId,
            ItemType = "Goods",
            IsActive = true,
            IsStockManaged = isStockManaged
        };
        await TestApp.AddAsync(item);
        return item.Id;
    }

    internal static async Task<int> CreateReceiverAsync(string employeeNumber)
    {
        var organizationalUnit = new OrganizationalUnit
        {
            Code = employeeNumber,
            Name = $"وحدة {employeeNumber}",
            IsActive = true
        };
        await TestApp.AddAsync(organizationalUnit);

        var employee = new Employee
        {
            EmployeeNumber = employeeNumber,
            Name = "موظف استلام الاختبار",
            OrganizationalUnitId = organizationalUnit.Id,
            JobTitle = "أمين مستودع",
            HireDate = new DateOnly(2020, 1, 1),
            IsActive = true
        };
        await TestApp.AddAsync(employee);
        return employee.Id;
    }

    /// <summary>A stock movement raised for an asset receipt (FR-027).</summary>
    internal static async Task<int> CreateAssetDirectedStockTransactionAsync(
        int itemId, int unitId, int warehouseId, int locationId, decimal quantity)
    {
        var transaction = new StockTransaction
        {
            TransactionNumber = $"STX-ASR-{itemId}-{DateTime.UtcNow.Ticks}",
            TransactionType = "Issue",
            TransactionDate = DateTime.UtcNow,
            ReferenceType = ReceiptSourceTypes.AssetDirectedReferenceType,
            ReferenceNumber = "استلام أصول",
            WarehouseId = warehouseId,
            LocationId = locationId,
            ItemId = itemId,
            UnitId = unitId,
            Quantity = quantity
        };
        await TestApp.AddAsync(transaction);
        return transaction.Id;
    }

    /// <summary>The full purchase chain a direct-acquisition receipt line cites (FR-028).</summary>
    internal static async Task<(int PurchaseOrderId, int PurchaseOrderDetailId)> CreatePurchaseOrderAsync(
        int itemId, int unitId, decimal quantity)
    {
        var stamp = DateTime.UtcNow.Ticks;

        var supplier = new Party
        {
            PartyCode = $"SUP-AST-{stamp}",
            PartyType = PartyType.Supplier,
            NameAr = "مورّد اختبار الأصول",
            IsActive = true
        };
        await TestApp.AddAsync(supplier);

        var request = new PurchaseRequest
        {
            RequestNumber = $"PRQ-AST-{stamp}",
            RequestDate = DateTime.UtcNow,
            RequesterName = "منشئ اختبار الأصول"
        };
        await TestApp.AddAsync(request);

        var requestDetail = new PurchaseRequestDetail
        {
            PurchaseRequestId = request.Id,
            ItemId = itemId,
            UnitId = unitId,
            RequestedQuantity = quantity
        };
        await TestApp.AddAsync(requestDetail);

        var order = new PurchaseOrder
        {
            PONumber = $"PO-AST-{stamp}",
            PODate = DateTime.UtcNow,
            SupplierPartyId = supplier.Id
        };
        await TestApp.AddAsync(order);

        var orderDetail = new PurchaseOrderDetail
        {
            PurchaseOrderId = order.Id,
            PurchaseRequestDetailId = requestDetail.Id,
            ItemId = itemId,
            UnitId = unitId,
            OrderedQuantity = quantity,
            ReceivedQuantity = 0m,
            RemainingQuantity = quantity,
            UnitPrice = 100m
        };
        await TestApp.AddAsync(orderDetail);

        return (order.Id, orderDetail.Id);
    }

    /// <summary>An open fiscal year with one unlocked period, for ledger fixtures.</summary>
    internal static async Task<(int FiscalYearId, int PeriodId)> CreateOpenPeriodAsync()
    {
        var year = new FiscalYear
        {
            Name = "سنة اختبار الأصول",
            YearNumber = 2025,
            StartDate = new DateOnly(2025, 1, 1),
            EndDate = new DateOnly(2025, 12, 31),
            IsActive = true
        };
        await TestApp.AddAsync(year);

        var period = new FiscalPeriod
        {
            FiscalYearId = year.Id,
            PeriodNumber = 1,
            Name = "يناير 2025",
            StartDate = new DateOnly(2025, 1, 1),
            EndDate = new DateOnly(2025, 1, 31),
            IsActive = true
        };
        await TestApp.AddAsync(period);

        return (year.Id, period.Id);
    }

    private static async Task EnsureSequenceAsync(string documentType, string name)
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var sequence = await context.DocumentSequences
            .FirstOrDefaultAsync(s => s.DocumentType == documentType);

        if (sequence is null)
        {
            context.DocumentSequences.Add(new DocumentSequence
            {
                Name = name,
                DocumentType = documentType,
                CurrentNumber = 0,
                IsActive = true
            });
        }
        else
        {
            sequence.CurrentNumber = 0;
        }

        await context.SaveChangesAsync();
    }
}
