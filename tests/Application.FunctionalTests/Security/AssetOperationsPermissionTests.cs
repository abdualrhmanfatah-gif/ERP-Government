using ERP_Government.Application.Common.Security;
using ERP_Government.Infrastructure.Data;
using ERP_Government.Infrastructure.Data.Seeds;
using ERP_Government.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ERP_Government.Application.FunctionalTests.Security;

/// <summary>
/// DEP-036: the shared <c>AssetOperations.View</c> read permission is declared once, seeded
/// idempotently, granted through the existing role rules, and resolvable as a named policy
/// that requires an authenticated caller holding the permission.
/// </summary>
[TestFixture]
public class AssetOperationsPermissionTests : TestBase
{
    [Test]
    public void PermissionCode_IsDeclaredExactlyOnce()
    {
        PermissionCodes.AssetOperationsView.ShouldBe("AssetOperations.View");
        PermissionCodes.All.Count(code => code == "AssetOperations.View").ShouldBe(1);
    }

    [Test]
    public void SeedSource_ContainsThePermissionExactlyOnce()
    {
        var codes = RolePermissionSeedData.GetAllPermissionCodesStatic()
            .Select(permission => permission.Code)
            .ToList();

        codes.Count(code => code == PermissionCodes.AssetOperationsView).ShouldBe(1);
    }

    [Test]
    public async Task Seed_GrantsThePermissionThroughExistingRoleRules()
    {
        using var scope = FunctionalTestSetup.ScopeFactory.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var permission = await context.SecurityPermissions
            .SingleAsync(p => p.Code == PermissionCodes.AssetOperationsView);

        var roleCodes = await context.RolePermissions
            .Where(rolePermission => rolePermission.PermissionId == permission.Id)
            .Select(rolePermission => rolePermission.Role.Code)
            .ToListAsync();

        // ADMIN receives every code; AUDITOR/VIEWER receive every ".View"; ASST_MGR receives
        // the whole "AssetOperations." namespace. No new role or grant rule is introduced.
        roleCodes.ShouldContain("ADMIN");
        roleCodes.ShouldContain("AUDITOR");
        roleCodes.ShouldContain("VIEWER");
        roleCodes.ShouldContain("ASST_MGR");
    }

    [Test]
    public async Task Policy_RequiresAuthenticationAndThePermission()
    {
        var policyProvider = FunctionalTestSetup.WebApplicationFactory!.Services
            .GetRequiredService<IAuthorizationPolicyProvider>();

        var policy = await policyProvider.GetPolicyAsync(PermissionCodes.AssetOperationsView);

        policy.ShouldNotBeNull();
        policy.Requirements
            .Any(requirement => requirement is PermissionRequirement permissionRequirement
                && permissionRequirement.Permission == PermissionCodes.AssetOperationsView)
            .ShouldBeTrue();
        policy.Requirements
            .Any(requirement => requirement is DenyAnonymousAuthorizationRequirement)
            .ShouldBeTrue();
    }
}
