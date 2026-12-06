using ERP_Government.Application.Assets.Counts.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Counts.Queries.GetCountById;

/// <summary>The count header with its scope resolved to the names it was frozen with.</summary>
public record CountDetailResponse(
    int AssetOperationId,
    string OperationNumber,
    DateOnly OperationDate,
    AssetOperationStatus Status,
    AssetCountType CountType,
    string ResolvedScopeLabel,
    int? LocationId,
    string? LocationName,
    int? DepartmentId,
    string? DepartmentName,
    DateTimeOffset SnapshotAt,
    DateTimeOffset? StartedAt,
    int? ReviewedById,
    string? ReviewedByName,
    DateTimeOffset? ReviewedAt,
    DateTimeOffset? CompletedAt,
    int TotalLines,
    int FoundCount,
    int NotFoundCount,
    int UnverifiableCount,
    int NotExaminedCount,
    byte[] RowVersion);

/// <summary>FR-084: reads the frozen scope, the pinning times, and the line tallies.</summary>
[Authorize(Policy = PermissionCodes.AssetCountsView)]
public record GetCountByIdQuery(int AssetOperationId) : IRequest<Result<CountDetailResponse>>;

public class GetCountByIdQueryHandler(
    IApplicationDbContext context) : IRequestHandler<GetCountByIdQuery, Result<CountDetailResponse>>
{
    public async Task<Result<CountDetailResponse>> Handle(
        GetCountByIdQuery request, CancellationToken ct)
    {
        var loaded = await CountGuard.LoadAsync(context, request.AssetOperationId, ct);
        if (loaded is null)
            return Result<CountDetailResponse>.Failure(
                ErrorCodes.Assets.CountNotFound, ErrorCategory.NotFound,
                "وثيقة الجرد غير موجودة", nameof(GetCountByIdQuery.AssetOperationId));

        var count = loaded.Count;
        var operation = loaded.Operation;

        var locationName = count.LocationId is int locationId
            ? await context.Locations
                .Where(l => l.Id == locationId)
                .Select(l => l.Name)
                .FirstOrDefaultAsync(ct)
            : null;

        var departmentName = count.DepartmentId is int departmentId
            ? await context.OrganizationalUnits
                .Where(d => d.Id == departmentId)
                .Select(d => d.Name)
                .FirstOrDefaultAsync(ct)
            : null;

        var reviewerName = count.ReviewedById is int reviewerId
            ? await context.Users
                .Where(u => u.Id == reviewerId)
                .Select(u => u.Login)
                .FirstOrDefaultAsync(ct)
            : null;

        var tallies = await context.AssetCountLines
            .Where(l => l.AssetOperationId == request.AssetOperationId)
            .GroupBy(l => l.FoundState)
            .Select(g => new { State = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.State, g => g.Count, ct);

        int Tally(AssetCountFoundState state) => tallies.GetValueOrDefault(state, 0);

        return Result<CountDetailResponse>.Success(new CountDetailResponse(
            operation.Id,
            operation.OperationNumber,
            operation.OperationDate,
            operation.Status,
            count.CountType,
            count.ResolvedScopeLabel,
            count.LocationId,
            locationName,
            count.DepartmentId,
            departmentName,
            count.SnapshotAt,
            count.StartedAt,
            count.ReviewedById,
            reviewerName,
            count.ReviewedAt,
            count.CompletedAt,
            tallies.Values.Sum(),
            Tally(AssetCountFoundState.Found),
            Tally(AssetCountFoundState.NotFound),
            Tally(AssetCountFoundState.Unverifiable),
            Tally(AssetCountFoundState.NotExamined),
            operation.RowVersion));
    }
}

public class GetCountByIdQueryValidator : AbstractValidator<GetCountByIdQuery>
{
    public GetCountByIdQueryValidator()
    {
        RuleFor(x => x.AssetOperationId)
            .GreaterThan(0).WithMessage("رقم أمر الجرد مطلوب");
    }
}
