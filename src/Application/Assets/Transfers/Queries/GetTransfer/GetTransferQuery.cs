using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Transfers.Queries.GetTransfer;

/// <summary>
/// One transfer document with its operation header and its before/after custody
/// dimensions, paged (FR-116). The reason and the notes come from the operation
/// — the transfer header itself carries none (FR-051) — and there is no amount
/// anywhere in the response (FR-055).
/// </summary>
[Authorize(Policy = PermissionCodes.AssetTransfersView)]
public record GetTransferQuery(
    int AssetOperationId,
    int LinePage = 1,
    int LinePageSize = 50) : IRequest<Result<PagedTransferDetail>>;

public record PagedTransferDetail(
    TransferDetailResponse Transfer,
    IReadOnlyList<TransferLineResponse> Lines,
    int TotalLineCount,
    int LinePage,
    int LinePageSize);

public record TransferDetailResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationStatus Status,
    DateOnly OperationDate,
    string? Reason,
    string? Notes,
    int LineCount,
    byte[] RowVersion);

public record TransferLineResponse(
    int LineNumber,
    int AssetId,
    string AssetCode,
    int? FromLocationId,
    string? FromLocationName,
    int? ToLocationId,
    string? ToLocationName,
    int? FromEmployeeId,
    string? FromEmployeeName,
    int? ToEmployeeId,
    string? ToEmployeeName,
    int? FromDepartmentId,
    string? FromDepartmentName,
    int? ToDepartmentId,
    string? ToDepartmentName,
    DateTimeOffset? OccurredAt,
    string? Notes);

public class GetTransferQueryHandler(
    IApplicationDbContext context) : IRequestHandler<GetTransferQuery, Result<PagedTransferDetail>>
{
    public async Task<Result<PagedTransferDetail>> Handle(
        GetTransferQuery request, CancellationToken cancellationToken)
    {
        var header = await context.AssetTransfers
            .FirstOrDefaultAsync(h => h.AssetOperationId == request.AssetOperationId, cancellationToken);

        if (header is null)
            return Result<PagedTransferDetail>.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "لا توجد عمليات نقل بالرقم المطلوب.");

        var operation = await context.AssetOperations
            .FirstOrDefaultAsync(o => o.Id == header.AssetOperationId, cancellationToken);

        if (operation is null)
            return Result<PagedTransferDetail>.Failure(
                ErrorCodes.Assets.OperationNotSubmittable, ErrorCategory.NotFound,
                "عملية النقل غير موجودة.");

        var lineQuery = context.AssetTransferLines
            .Where(l => l.AssetOperationId == header.AssetOperationId)
            .OrderBy(l => l.LineNumber);

        var totalLineCount = await lineQuery.CountAsync(cancellationToken);

        var lines = await lineQuery
            .Skip((request.LinePage - 1) * request.LinePageSize)
            .Take(request.LinePageSize)
            .ToListAsync(cancellationToken);

        var assetIds = lines.Select(l => l.AssetId).Distinct().ToList();
        var fromLocationIds = lines.Select(l => l.FromLocationId).OfType<int>().Distinct().ToList();
        var toLocationIds = lines.Select(l => l.ToLocationId).OfType<int>().Distinct().ToList();
        var fromEmployeeIds = lines.Select(l => l.FromEmployeeId).OfType<int>().Distinct().ToList();
        var toEmployeeIds = lines.Select(l => l.ToEmployeeId).OfType<int>().Distinct().ToList();
        var fromDepartmentIds = lines.Select(l => l.FromDepartmentId).OfType<int>().Distinct().ToList();
        var toDepartmentIds = lines.Select(l => l.ToDepartmentId).OfType<int>().Distinct().ToList();

        var assetCodes = await context.Assets
            .Where(a => assetIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, a => a.Code, cancellationToken);
        var fromLocations = await context.Locations
            .Where(x => fromLocationIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var toLocations = await context.Locations
            .Where(x => toLocationIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var fromEmployees = await context.Employees
            .Where(x => fromEmployeeIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var toEmployees = await context.Employees
            .Where(x => toEmployeeIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var fromDepartments = await context.OrganizationalUnits
            .Where(x => fromDepartmentIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var toDepartments = await context.OrganizationalUnits
            .Where(x => toDepartmentIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);

        var lineResponses = lines
            .Select(l => new TransferLineResponse(
                l.LineNumber,
                l.AssetId,
                assetCodes.GetValueOrDefault(l.AssetId, string.Empty),
                l.FromLocationId,
                Name(fromLocations, l.FromLocationId),
                l.ToLocationId,
                Name(toLocations, l.ToLocationId),
                l.FromEmployeeId,
                Name(fromEmployees, l.FromEmployeeId),
                l.ToEmployeeId,
                Name(toEmployees, l.ToEmployeeId),
                l.FromDepartmentId,
                Name(fromDepartments, l.FromDepartmentId),
                l.ToDepartmentId,
                Name(toDepartments, l.ToDepartmentId),
                l.OccurredAt,
                l.Notes))
            .ToList();

        var detail = new TransferDetailResponse(
            header.AssetOperationId,
            operation.OperationNumber,
            operation.Status,
            operation.OperationDate,
            operation.Reason,
            operation.Notes,
            totalLineCount,
            operation.RowVersion);

        return Result<PagedTransferDetail>.Success(
            new PagedTransferDetail(detail, lineResponses, totalLineCount,
                request.LinePage, request.LinePageSize));
    }

    private static string? Name(IReadOnlyDictionary<int, string> names, int? id) =>
        id is { } key && names.TryGetValue(key, out var name) ? name : null;
}
