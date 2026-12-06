using ERP_Government.Application.Assets.Counts.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Counts.Queries.GetCountLines;

/// <summary>One count line with the system snapshot, the observation, and both names.</summary>
public record CountLineResponse(
    int Id,
    int LineNumber,
    int? AssetId,
    string? AssetCode,
    string? AssetName,
    string? UnregisteredDescription,
    string? ObservedSerialNumber,
    int? SystemLocationId,
    string? SystemLocationName,
    int? PhysicalLocationId,
    string? PhysicalLocationName,
    int? SystemEmployeeId,
    string? SystemEmployeeName,
    int? PhysicalEmployeeId,
    string? PhysicalEmployeeName,
    int? SystemDepartmentId,
    string? SystemDepartmentName,
    int? PhysicalDepartmentId,
    string? PhysicalDepartmentName,
    AssetCondition? SystemCondition,
    AssetCondition? PhysicalCondition,
    AssetCountFoundState FoundState,
    bool? IsMatch,
    int? CountedById,
    DateTimeOffset? CountedAt,
    string? DiscrepancyNotes,
    /// <summary>The registration operation holding this line's claim, so a picker can warn before a second pick (FR-039c).</summary>
    int? AssetRegistrationOperationId,
    byte[] RowVersion);

/// <summary>
/// FR-116: one page of a count's lines. The page size is a display concern, never a
/// cap on the document (data-model §11.2, contracts §12).
/// </summary>
[Authorize(Policy = PermissionCodes.AssetCountsView)]
public record GetCountLinesQuery(
    int AssetOperationId,
    string? Search = null,
    AssetCountFoundState? FoundState = null,
    bool? IsMatch = null,
    int? PhysicalLocationId = null,
    int? AssetId = null,
    int Page = 1,
    int PageSize = 20) : IRequest<Result<PaginatedList<CountLineResponse>>>;

public class GetCountLinesQueryHandler(
    IApplicationDbContext context) : IRequestHandler<GetCountLinesQuery, Result<PaginatedList<CountLineResponse>>>
{
    public async Task<Result<PaginatedList<CountLineResponse>>> Handle(
        GetCountLinesQuery request, CancellationToken ct)
    {
        var loaded = await CountGuard.LoadAsync(context, request.AssetOperationId, ct);
        if (loaded is null)
            return Result<PaginatedList<CountLineResponse>>.Failure(
                ErrorCodes.Assets.CountNotFound, ErrorCategory.NotFound,
                "وثيقة الجرد غير موجودة", nameof(GetCountLinesQuery.AssetOperationId));

        var page = Math.Max(request.Page, 1);
        var pageSize = Math.Clamp(request.PageSize, 1, 200);

        var query = context.AssetCountLines
            .Where(l => l.AssetOperationId == request.AssetOperationId);

        if (request.FoundState is { } foundState)
            query = query.Where(l => l.FoundState == foundState);

        if (request.IsMatch is { } isMatch)
            query = query.Where(l => l.IsMatch == isMatch);

        if (request.PhysicalLocationId is { } physicalLocationId)
            query = query.Where(l => l.PhysicalLocationId == physicalLocationId);

        if (request.AssetId is { } assetId)
            query = query.Where(l => l.AssetId == assetId);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim();
            query = query.Where(l =>
                (l.AssetId != null && context.Assets.Any(a =>
                    a.Id == l.AssetId && (a.Code.Contains(search) || a.Name.Contains(search))))
                || (l.UnregisteredDescription != null && l.UnregisteredDescription.Contains(search))
                || (l.ObservedSerialNumber != null && l.ObservedSerialNumber.Contains(search)));
        }

        var totalCount = await query.CountAsync(ct);

        var lines = await query
            .OrderBy(l => l.LineNumber)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        if (lines.Count == 0)
            return Success([], totalCount, page, pageSize);

        var assetIds = lines.Where(l => l.AssetId.HasValue).Select(l => l.AssetId!.Value).Distinct().ToList();
        var assets = await context.Assets
            .Where(a => assetIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, a => (Code: a.Code, Name: a.Name), ct);

        var locationIds = lines
            .SelectMany(l => new[] { l.SystemLocationId, l.PhysicalLocationId })
            .OfType<int>()
            .Distinct()
            .ToList();
        var locations = await context.Locations
            .Where(l => locationIds.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, l => l.Name, ct);

        var employeeIds = lines
            .SelectMany(l => new[] { l.SystemEmployeeId, l.PhysicalEmployeeId })
            .OfType<int>()
            .Distinct()
            .ToList();
        var employees = await context.Employees
            .Where(e => employeeIds.Contains(e.Id))
            .ToDictionaryAsync(e => e.Id, e => e.Name, ct);

        var departmentIds = lines
            .SelectMany(l => new[] { l.SystemDepartmentId, l.PhysicalDepartmentId })
            .OfType<int>()
            .Distinct()
            .ToList();
        var departments = await context.OrganizationalUnits
            .Where(d => departmentIds.Contains(d.Id))
            .ToDictionaryAsync(d => d.Id, d => d.Name, ct);

        var items = lines.Select(l => Map(l, assets, locations, employees, departments)).ToList();

        return Success(items, totalCount, page, pageSize);
    }

    private static Result<PaginatedList<CountLineResponse>> Success(
        IReadOnlyList<CountLineResponse> items, int totalCount, int page, int pageSize) =>
        Result<PaginatedList<CountLineResponse>>.Success(
            new PaginatedList<CountLineResponse>(items, totalCount, page, pageSize));

    private static CountLineResponse Map(
        AssetCountLine l,
        Dictionary<int, (string Code, string Name)> assets,
        Dictionary<int, string> locations,
        Dictionary<int, string> employees,
        Dictionary<int, string> departments)
    {
        string? assetCode = null;
        string? assetName = null;
        if (l.AssetId is int assetId && assets.TryGetValue(assetId, out var asset))
        {
            assetCode = asset.Code;
            assetName = asset.Name;
        }

        return new CountLineResponse(
            l.Id,
            l.LineNumber,
            l.AssetId,
            assetCode,
            assetName,
            l.UnregisteredDescription,
            l.ObservedSerialNumber,
            l.SystemLocationId,
            l.SystemLocationId is int systemLocationId ? locations.GetValueOrDefault(systemLocationId) : null,
            l.PhysicalLocationId,
            l.PhysicalLocationId is int physicalLocationId ? locations.GetValueOrDefault(physicalLocationId) : null,
            l.SystemEmployeeId,
            l.SystemEmployeeId is int systemEmployeeId ? employees.GetValueOrDefault(systemEmployeeId) : null,
            l.PhysicalEmployeeId,
            l.PhysicalEmployeeId is int physicalEmployeeId ? employees.GetValueOrDefault(physicalEmployeeId) : null,
            l.SystemDepartmentId,
            l.SystemDepartmentId is int systemDepartmentId ? departments.GetValueOrDefault(systemDepartmentId) : null,
            l.PhysicalDepartmentId,
            l.PhysicalDepartmentId is int physicalDepartmentId ? departments.GetValueOrDefault(physicalDepartmentId) : null,
            l.SystemCondition,
            l.PhysicalCondition,
            l.FoundState,
            l.IsMatch,
            l.CountedById,
            l.CountedAt,
            l.DiscrepancyNotes,
            l.AssetRegistrationOperationId,
            l.RowVersion);
    }
}

public class GetCountLinesQueryValidator : AbstractValidator<GetCountLinesQuery>
{
    public GetCountLinesQueryValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("رقم أمر الجرد مطلوب");

        RuleFor(x => x.Page)
            .GreaterThanOrEqualTo(1).WithMessage("رقم الصفحة لا يقل عن 1");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 200).WithMessage("حجم الصفحة بين 1 و 200");
    }
}
