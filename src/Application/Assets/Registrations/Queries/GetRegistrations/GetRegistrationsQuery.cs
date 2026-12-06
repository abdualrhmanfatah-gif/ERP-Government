using ERP_Government.Application.Assets.Registrations.Common;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Registrations.Queries.GetRegistrations;

/// <summary>
/// The registration list: header shape with totals over its lines, so a document can be
/// recognised without loading it (contracts §12 — paged, filtered, `{Type}.View`).
/// </summary>
[Authorize(Policy = PermissionCodes.AssetRegistrationsView)]
public record GetRegistrationsQuery(
    string? Search = null,
    string? Status = null,
    string? SourceType = null,
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    int Page = 1,
    int PageSize = 20) : IRequest<PaginatedList<AssetRegistrationListResponse>>;

public class GetRegistrationsQueryHandler(
    IApplicationDbContext context) : IRequestHandler<GetRegistrationsQuery, PaginatedList<AssetRegistrationListResponse>>
{
    public async Task<PaginatedList<AssetRegistrationListResponse>> Handle(
        GetRegistrationsQuery request,
        CancellationToken cancellationToken)
    {
        IQueryable<AssetRegistration> query = context.AssetRegistrations;

        if (!string.IsNullOrWhiteSpace(request.Status)
            && Enum.TryParse<AssetOperationStatus>(request.Status, ignoreCase: true, out var status))
        {
            query = query.Where(r =>
                context.AssetOperations.Any(o => o.Id == r.AssetOperationId && o.Status == status));
        }

        if (!string.IsNullOrWhiteSpace(request.SourceType)
            && Enum.TryParse<AssetRegistrationSource>(request.SourceType, ignoreCase: true, out var sourceType))
        {
            query = query.Where(r => r.SourceType == sourceType);
        }

        if (request.FromDate.HasValue)
            query = query.Where(r =>
                context.AssetOperations.Any(o => o.Id == r.AssetOperationId && o.OperationDate >= request.FromDate.Value));

        if (request.ToDate.HasValue)
            query = query.Where(r =>
                context.AssetOperations.Any(o => o.Id == r.AssetOperationId && o.OperationDate <= request.ToDate.Value));

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim().ToLower();
            query = query.Where(r =>
                (r.DocumentNumber != null && r.DocumentNumber.ToLower().Contains(search))
                || context.AssetOperations.Any(o =>
                    o.Id == r.AssetOperationId && o.OperationNumber.ToLower().Contains(search)));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var registrations = await query
            .OrderByDescending(r => r.AssetOperationId)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToListAsync(cancellationToken);

        if (registrations.Count == 0)
            return new PaginatedList<AssetRegistrationListResponse>(
                [], totalCount, request.Page, request.PageSize);

        // The header's key is the operation id, so one round trip brings back both
        // the document header and its lifecycle.
        var operationIds = registrations.Select(r => r.AssetOperationId).ToList();
        var operations = await context.AssetOperations
            .Where(o => operationIds.Contains(o.Id))
            .ToDictionaryAsync(o => o.Id, cancellationToken);

        var counterAccountIds = registrations
            .Where(r => r.CounterAccountId.HasValue)
            .Select(r => r.CounterAccountId!.Value)
            .Distinct()
            .ToList();
        var counterAccounts = counterAccountIds.Count == 0
            ? []
            : await context.Accounts
                .Where(a => counterAccountIds.Contains(a.Id))
                .ToDictionaryAsync(a => a.Id, a => a.Name, cancellationToken);

        var lines = await context.AssetRegistrationLines
            .Where(l => operationIds.Contains(l.AssetOperationId))
            .ToListAsync(cancellationToken);

        var linesByOperation = lines
            .GroupBy(l => l.AssetOperationId)
            .ToDictionary(g => g.Key, g => (IReadOnlyCollection<AssetRegistrationLine>)g.ToList());

        var items = registrations
            .Where(r => operations.ContainsKey(r.AssetOperationId))
            .Select(r =>
            {
                var operation = operations[r.AssetOperationId];
                return r.ToListResponse(
                    operation.OperationNumber,
                    operation.OperationType,
                    operation.Status,
                    operation.OperationDate,
                    r.CounterAccountId is int accountId
                        ? counterAccounts.GetValueOrDefault(accountId)
                        : null,
                    linesByOperation.TryGetValue(r.AssetOperationId, out var registrationLines)
                        ? registrationLines
                        : []);
            })
            .ToList();

        return new PaginatedList<AssetRegistrationListResponse>(
            items, totalCount, request.Page, request.PageSize);
    }
}
