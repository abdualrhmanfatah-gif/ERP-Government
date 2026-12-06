using ERP_Government.Application.Assets.Receipts.Common;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;

namespace ERP_Government.Application.Assets.Impairments.Commands.CreateImpairment;

/// <summary>
/// FR-070, contracts §8: opens an impairment — recognising a loss or recovering a
/// previous one — with its mandatory assessment details (assessor, report number,
/// report date). No asset group is carried: the assets come from the lines and
/// each keeps its own group's accounts. The header stays editable until submit.
/// </summary>
[Authorize(Policy = PermissionCodes.AssetImpairmentsPrepare)]
public record CreateImpairmentCommand(
    AssetImpairmentAction ImpairmentAction,
    AssetImpairmentAssessmentBasis AssessmentBasis,
    string AssessorName,
    string ReportNumber,
    DateOnly ReportDate,
    DateOnly? OperationDate = null) : IRequest<Result<CreateImpairmentResult>>;

/// <summary>The created header's operation identity and concurrency token.</summary>
public record CreateImpairmentResult(int AssetOperationId, byte[] RowVersion);

public class CreateImpairmentCommandHandler(
    IApplicationDbContext context,
    IDocumentSequenceService sequence) : IRequestHandler<CreateImpairmentCommand, Result<CreateImpairmentResult>>
{
    public async Task<Result<CreateImpairmentResult>> Handle(
        CreateImpairmentCommand request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.AssessorName)
            || string.IsNullOrWhiteSpace(request.ReportNumber)
            || request.ReportDate == default)
            return Result<CreateImpairmentResult>.Failure(
                ErrorCodes.Request.ValidationFailed, ErrorCategory.Validation,
                "اسم المقيّم ورقم التقرير وتاريخه إلزاميان.",
                nameof(CreateImpairmentCommand.ReportNumber));

        var operationDate = request.OperationDate ?? DateOnly.FromDateTime(DateTime.UtcNow);

        var operation = new AssetOperation
        {
            OperationNumber = await sequence.GenerateNextNumberAsync(
                ReceiptSourceTypes.AssetOperationDocumentType, ct),
            OperationType = AssetOperationType.Impairment,
            OperationDate = operationDate,
            Status = AssetOperationStatus.Draft,
            FiscalPeriodId = await context.FiscalPeriods
                .Where(p => p.StartDate <= operationDate && operationDate <= p.EndDate)
                .Select(p => (int?)p.Id)
                .FirstOrDefaultAsync(ct)
        };

        var header = new AssetImpairment
        {
            AssetOperation = operation,
            ImpairmentAction = request.ImpairmentAction,
            AssessmentBasis = request.AssessmentBasis,
            AssessorName = request.AssessorName.Trim(),
            ReportNumber = request.ReportNumber.Trim(),
            ReportDate = request.ReportDate
        };

        context.AssetImpairments.Add(header);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<CreateImpairmentResult>.Failure(
                ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict,
                "تعذّر حفظ عملية الاهتان بسبب تعديل متزامن.");
        }

        return Result<CreateImpairmentResult>.Success(new CreateImpairmentResult(
            operation.Id, operation.RowVersion));
    }
}

public class CreateImpairmentCommandValidator : AbstractValidator<CreateImpairmentCommand>
{
    public CreateImpairmentCommandValidator()
    {
        RuleFor(x => x.AssessorName)
            .NotEmpty().WithMessage("اسم المقيّم إلزامي.");

        RuleFor(x => x.ReportNumber)
            .NotEmpty().WithMessage("رقم التقرير إلزامي.");
    }
}
