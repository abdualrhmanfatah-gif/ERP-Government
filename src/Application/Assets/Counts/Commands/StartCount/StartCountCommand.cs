using ERP_Government.Application.Assets.Counts.Common;
using ERP_Government.Application.Assets.Receipts.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Application.Assets.Counts.Commands.StartCount;

/// <summary>
/// FR-084, FR-085: opens a count document and freezes its scope and the time the
/// system data was pinned, in one step.
/// </summary>
/// <remarks>
/// The scope label and <c>SnapshotAt</c> are written here and never rewritten: there is
/// no scope-update use case, so a wrong scope means a new count document rather than a
/// silently moved boundary (FR-039e, SC-022).
/// </remarks>
[Authorize(Policy = PermissionCodes.AssetCountsPrepare)]
public record StartCountCommand(
    DateOnly OperationDate,
    AssetCountType CountType,
    int? LocationId = null,
    int? DepartmentId = null,
    string? Notes = null) : IRequest<Result<int>>;

public class StartCountCommandHandler(
    IApplicationDbContext context,
    IDocumentSequenceService sequenceService) : IRequestHandler<StartCountCommand, Result<int>>
{
    public async Task<Result<int>> Handle(StartCountCommand request, CancellationToken ct)
    {
        if (!CountScope.HasScope(request.CountType, request.LocationId, request.DepartmentId))
            return Result<int>.Failure(
                ErrorCodes.Assets.CountScopeRequired, ErrorCategory.Validation,
                "يجب تحديد نطاق الجرد: موقع أو إدارة أو كل الأصول",
                nameof(StartCountCommand.LocationId));

        string? locationName = null;
        if (request.LocationId is int locationId)
        {
            var location = await context.Locations
                .FirstOrDefaultAsync(l => l.Id == locationId, ct);

            if (location is null)
                return Result<int>.Failure(
                    ErrorCodes.Assets.CountSourceInvalid, ErrorCategory.NotFound,
                    "موقع نطاق الجرد غير موجود", nameof(StartCountCommand.LocationId));

            locationName = location.Name;
        }

        string? departmentName = null;
        if (request.DepartmentId is int departmentId)
        {
            var department = await context.OrganizationalUnits
                .FirstOrDefaultAsync(d => d.Id == departmentId, ct);

            if (department is null)
                return Result<int>.Failure(
                    ErrorCodes.Assets.CountSourceInvalid, ErrorCategory.NotFound,
                    "إدارة نطاق الجرد غير موجودة", nameof(StartCountCommand.DepartmentId));

            departmentName = department.Name;
        }

        var operationNumber = await sequenceService.GenerateNextNumberAsync(
            ReceiptSourceTypes.AssetOperationDocumentType, ct);

        var operation = new AssetOperation
        {
            OperationNumber = operationNumber,
            OperationType = AssetOperationType.Count,
            OperationDate = request.OperationDate,
            Status = AssetOperationStatus.Draft,
            Notes = request.Notes
        };

        // The header, the frozen scope, and every generated line belong to one
        // transaction: a count never exists half-opened (FR-084, FR-085).
        var ownsTransaction = context.Database.CurrentTransaction is null;
        var transaction = ownsTransaction
            ? await context.Database.BeginTransactionAsync(ct)
            : null;

        try
        {
            context.AssetOperations.Add(operation);
            await context.SaveChangesAsync(ct);

            var now = DateTimeOffset.UtcNow;
            var count = new AssetCount
            {
                AssetOperationId = operation.Id,
                CountType = request.CountType,
                LocationId = request.LocationId,
                DepartmentId = request.DepartmentId,
                ResolvedScopeLabel = CountScope.Label(request.CountType, locationName, departmentName),
                SnapshotAt = now,
                StartedAt = now
            };

            context.AssetCounts.Add(count);
            await context.SaveChangesAsync(ct);

            await GenerateLinesAsync(context, operation.Id, request, ct);

            if (transaction is not null)
                await transaction.CommitAsync(ct);

            return Result<int>.Success(operation.Id);
        }
        catch
        {
            if (transaction is not null)
                await transaction.RollbackAsync(CancellationToken.None);

            throw;
        }
        finally
        {
            if (transaction is not null)
                await transaction.DisposeAsync();
        }
    }

    private const int LineBatchSize = 5_000;

    /// <summary>
    /// FR-086: one unexamined line per active asset in the frozen scope, numbered in a
    /// stable asset-id order. Batches are flushed every 5,000 rows so a large estate never
    /// loads every line into a single insert, and no line cap is applied.
    /// </summary>
    private static async Task GenerateLinesAsync(
        IApplicationDbContext context,
        int assetOperationId,
        StartCountCommand request,
        CancellationToken ct)
    {
        var assets = context.Assets
            .AsNoTracking()
            .Where(a => a.IsActive);

        if (request.LocationId is int locationId)
            assets = assets.Where(a => a.LocationId == locationId);

        if (request.DepartmentId is int departmentId)
            assets = assets.Where(a => a.DepartmentId == departmentId);

        var projected = assets
            .OrderBy(a => a.Id)
            .Select(a => new
            {
                a.Id,
                a.LocationId,
                a.EmployeeId,
                a.DepartmentId,
                a.Condition
            });

        var batch = new List<AssetCountLine>(LineBatchSize);
        var lineNumber = 1;

        await foreach (var asset in projected.AsAsyncEnumerable().WithCancellation(ct))
        {
            batch.Add(new AssetCountLine
            {
                AssetOperationId = assetOperationId,
                LineNumber = lineNumber++,
                AssetId = asset.Id,
                SystemLocationId = asset.LocationId,
                SystemEmployeeId = asset.EmployeeId,
                SystemDepartmentId = asset.DepartmentId,
                SystemCondition = asset.Condition,
                FoundState = AssetCountFoundState.NotExamined,
                IsMatch = null
            });

            if (batch.Count < LineBatchSize)
                continue;

            context.AssetCountLines.AddRange(batch);
            await context.SaveChangesAsync(ct);
            batch.Clear();
        }

        if (batch.Count == 0)
            return;

        context.AssetCountLines.AddRange(batch);
        await context.SaveChangesAsync(ct);
    }
}

public class StartCountCommandValidator : AbstractValidator<StartCountCommand>
{
    public StartCountCommandValidator()
    {
        RuleFor(x => x.OperationDate)
            .NotEmpty().WithMessage("تاريخ الجرد مطلوب");

        RuleFor(x => x.CountType)
            .IsInEnum().WithMessage("نوع الجرد غير صالح");

        RuleFor(x => x.Notes)
            .MaximumLength(2000).WithMessage("الملاحظات لا تتجاوز 2000 حرف");
    }
}
