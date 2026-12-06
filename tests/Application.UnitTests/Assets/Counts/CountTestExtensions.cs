using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Inventory.Entities;
using ERP_Government.Domain.Organization.Entities;

namespace ERP_Government.Application.UnitTests.Assets.Counts;

/// <summary>
/// Seams shared by the count suites: reference rows a count scope or a count line
/// snapshot reads, and a seeded count header under an operation in any state.
/// </summary>
internal static class CountTestExtensions
{
    public static Location SeedLocation(this AssetOperationTestData data, string code, string name)
    {
        var location = new Location { Code = code, Name = name };
        data.Seed(location);
        return location;
    }

    public static OrganizationalUnit SeedDepartment(this AssetOperationTestData data, string code, string name)
    {
        var department = new OrganizationalUnit { Code = code, Name = name };
        data.Seed(department);
        return department;
    }

    public static Employee SeedEmployee(this AssetOperationTestData data, string number, int departmentId)
    {
        var employee = new Employee
        {
            EmployeeNumber = number,
            Name = "موظف العد",
            OrganizationalUnitId = departmentId
        };
        data.Seed(employee);
        return employee;
    }

    /// <summary>An asset bound to the custody dimensions a count line snapshots (FR-085).</summary>
    public static Asset SeedAsset(
        this AssetOperationTestData data,
        string code,
        int? locationId = null,
        int? employeeId = null,
        int? departmentId = null,
        AssetCondition? condition = null)
    {
        var asset = new Asset
        {
            Code = code,
            Name = $"أصل {code}",
            AssetGroup = data.Group,
            LocationId = locationId,
            EmployeeId = employeeId,
            DepartmentId = departmentId,
            Condition = condition
        };
        data.Seed(asset);
        return asset;
    }

    /// <summary>
    /// A count header under a freshly seeded operation of the given state — the same
    /// seam the lifecycle suite uses for the state matrix.
    /// </summary>
    public static (AssetOperation Operation, AssetCount Count) SeedCount(
        this AssetOperationTestData data,
        AssetOperationStatus status = AssetOperationStatus.Approved,
        AssetCountType countType = AssetCountType.Comprehensive,
        int? locationId = null,
        int? departmentId = null)
    {
        var operation = data.Operation(type: AssetOperationType.Count, status: status);

        var count = new AssetCount
        {
            AssetOperationId = operation.Id,
            CountType = countType,
            LocationId = locationId,
            DepartmentId = departmentId,
            ResolvedScopeLabel = "شامل — كل الأصول",
            SnapshotAt = DateTimeOffset.UtcNow,
            StartedAt = DateTimeOffset.UtcNow
        };

        data.Seed(count);
        return (operation, count);
    }
}
