using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;
using MediatR;
using ERP_Government.Application.Common.Security;

namespace ERP_Government.Application.Assets.AssetGroups.Commands.ChangeDepreciationPolicy;

[Authorize(Policy = PermissionCodes.AssetGroupsUpdate)]
public record ChangeDepreciationPolicyCommand(
    int AssetGroupId,
    AssetDepreciationMethod DepreciationMethod,
    decimal? DepreciationRate,
    int? DefaultUsefulLifeYears,
    decimal? ResidualValuePercentage,
    bool IsDepreciable,
    DateOnly EffectiveDate,
    string Reason,
    byte[] RowVersion) : IRequest<Result<ChangeDepreciationPolicyResponse>>;

public record ChangeDepreciationPolicyResponse(
    int AssetGroupId,
    int AffectedAssetCount,
    AssetDepreciationMethod PreviousMethod,
    decimal? PreviousRate,
    int? PreviousUsefulLife,
    decimal? PreviousResidualPercentage);

public class ChangeDepreciationPolicyCommandHandler(
    IApplicationDbContext context) : IRequestHandler<ChangeDepreciationPolicyCommand, Result<ChangeDepreciationPolicyResponse>>
{
    public async Task<Result<ChangeDepreciationPolicyResponse>> Handle(ChangeDepreciationPolicyCommand request, CancellationToken ct)
    {
        var group = await context.AssetGroups.FindAsync([request.AssetGroupId], ct);
        if (group is null)
            return Result<ChangeDepreciationPolicyResponse>.Failure(
                ErrorCodes.Assets.AssetGroupNotFound, ErrorCategory.NotFound, "المجموعة غير موجودة");

        if (!group.IsActive)
            return Result<ChangeDepreciationPolicyResponse>.Failure(
                ErrorCodes.Assets.InactiveGroup, ErrorCategory.Validation, "المجموعة غير نشطة");

        var affectedAssetCount = await context.Assets.CountAsync(
            a => a.AssetGroupId == request.AssetGroupId, ct);

        var previousMethod = group.DepreciationMethod;
        var previousRate = group.DepreciationRate;
        var previousUsefulLife = group.DefaultUsefulLifeYears;
        var previousResidualPercentage = group.ResidualValuePercentage;

        group.DepreciationMethod = request.DepreciationMethod;
        group.DepreciationRate = request.DepreciationRate;
        group.DefaultUsefulLifeYears = request.DefaultUsefulLifeYears;
        group.ResidualValuePercentage = request.ResidualValuePercentage;
        group.IsDepreciable = request.IsDepreciable;
        group.LastModified = DateTimeOffset.UtcNow;

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result<ChangeDepreciationPolicyResponse>.Failure(
                ErrorCodes.Request.ConcurrencyConflict, ErrorCategory.Conflict, "تم تعديل المجموعة من مستخدم آخر");
        }

        return Result<ChangeDepreciationPolicyResponse>.Success(new ChangeDepreciationPolicyResponse(
            request.AssetGroupId, affectedAssetCount,
            previousMethod, previousRate, previousUsefulLife, previousResidualPercentage));
    }
}

public class ChangeDepreciationPolicyCommandValidator : AbstractValidator<ChangeDepreciationPolicyCommand>
{
    public ChangeDepreciationPolicyCommandValidator()
    {
        RuleFor(x => x.AssetGroupId)
            .GreaterThan(0).WithMessage("معرف المجموعة مطلوب");

        RuleFor(x => x.DepreciationMethod)
            .IsInEnum().WithMessage("طريقة الإهلاك مطلوبة");

        RuleFor(x => x.EffectiveDate)
            .NotEmpty().WithMessage("تاريخ السريان مطلوب");

        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("سبب التعديل مطلوب")
            .MaximumLength(500).WithMessage("سبب التعديل يجب أن لا يتجاوز 500 حرف");

        RuleFor(x => x.RowVersion)
            .NotEmpty().WithMessage("RowVersion مطلوب");

        RuleFor(x => x.DefaultUsefulLifeYears)
            .GreaterThan(0).When(x => x.DefaultUsefulLifeYears.HasValue)
            .WithMessage("العمر الإنتاجي يجب أن يكون أكبر من صفر");

        RuleFor(x => x.ResidualValuePercentage)
            .InclusiveBetween(0, 100).When(x => x.ResidualValuePercentage.HasValue)
            .WithMessage("نسبة القيمة المتبقية يجب أن تكون بين 0 و 100");
    }
}
