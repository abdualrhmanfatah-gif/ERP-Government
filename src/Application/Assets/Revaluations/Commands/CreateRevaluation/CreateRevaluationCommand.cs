using ERP_Government.Application.Assets.Receipts.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;

namespace ERP_Government.Application.Assets.Revaluations.Commands.CreateRevaluation;

/// <summary>
/// FR-064, contracts §7: opens a revaluation over one group with its mandatory
/// report — appraiser, report number, and report date are required, and the
/// header stays editable until the operation is submitted.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetRevaluationsPrepare)]
public record CreateRevaluationCommand(
    int AssetGroupId,
    AssetRevaluationMeasurementBasis MeasurementBasis,
    AssetAccumulatedAmountsTreatment AccumulatedAmountsTreatment,
    string AppraiserName,
    string ReportNumber,
    DateOnly ReportDate,
    DateOnly? OperationDate = null) : IRequest<Result<CreateRevaluationResult>>;

/// <summary>The created header's operation identity and concurrency token.</summary>
public record CreateRevaluationResult(int AssetOperationId, byte[] RowVersion);

public class CreateRevaluationCommandHandler(
    IApplicationDbContext context,
    IDocumentSequenceService sequence) : IRequestHandler<CreateRevaluationCommand, Result<CreateRevaluationResult>>
{
    public async Task<Result<CreateRevaluationResult>> Handle(
        CreateRevaluationCommand request, CancellationToken ct)
    {
        if (!await context.AssetGroups.AnyAsync(g => g.Id == request.AssetGroupId, ct))
            return Result<CreateRevaluationResult>.Failure(
                ErrorCodes.Assets.AssetGroupNotFound, ErrorCategory.NotFound,
                "مجموعة الأصول غير موجودة.", nameof(CreateRevaluationCommand.AssetGroupId));

        if (string.IsNullOrWhiteSpace(request.AppraiserName)
            || string.IsNullOrWhiteSpace(request.ReportNumber)
            || request.ReportDate == default)
            return Result<CreateRevaluationResult>.Failure(
                ErrorCodes.Assets.RevaluationReportRequired, ErrorCategory.Validation,
                "اسم المثمن ورقم التقرير وتاريخه إلزاميان.",
                nameof(CreateRevaluationCommand.ReportNumber));

        var operationDate = request.OperationDate ?? DateOnly.FromDateTime(DateTime.UtcNow);

        var operation = new AssetOperation
        {
            OperationNumber = await sequence.GenerateNextNumberAsync(
                ReceiptSourceTypes.AssetOperationDocumentType, ct),
            OperationType = AssetOperationType.Revaluation,
            OperationDate = operationDate,
            Status = AssetOperationStatus.Draft,
            FiscalPeriodId = await context.FiscalPeriods
                .Where(p => p.StartDate <= operationDate && operationDate <= p.EndDate)
                .Select(p => (int?)p.Id)
                .FirstOrDefaultAsync(ct)
        };

        var header = new AssetRevaluation
        {
            AssetOperation = operation,
            AssetGroupId = request.AssetGroupId,
            MeasurementBasis = request.MeasurementBasis,
            AccumulatedAmountsTreatment = request.AccumulatedAmountsTreatment,
            AppraiserName = request.AppraiserName.Trim(),
            ReportNumber = request.ReportNumber.Trim(),
            ReportDate = request.ReportDate
        };

        context.AssetRevaluations.Add(header);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<CreateRevaluationResult>.Failure(
                ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict,
                "تعذّر حفظ عملية إعادة التقييم بسبب تعديل متزامن.");
        }

        return Result<CreateRevaluationResult>.Success(new CreateRevaluationResult(
            operation.Id, operation.RowVersion));
    }
}

public class CreateRevaluationCommandValidator : AbstractValidator<CreateRevaluationCommand>
{
    public CreateRevaluationCommandValidator()
    {
        RuleFor(x => x.AssetGroupId)
            .GreaterThan(0).WithMessage("يجب اختيار مجموعة الأصول.");
    }
}
