using ERP_Government.Application.Assets.AssetAttributes.Values;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;
using ERP_Government.Application.Common.Security;

namespace ERP_Government.Application.Assets.Assets.Commands.UpdateAsset;

[Authorize(Policy = PermissionCodes.AssetsUpdate)]
public record UpdateAssetCommand(
    int Id,
    string Name,
    string? Description,
    int AssetGroupId,
    int? LocationId,
    int? EmployeeId,
    string? AssetTag,
    string? Barcode,
    string? SerialNumber,
    AssetCondition? Condition,
    DateOnly? AvailableForUseDate,
    int? UsefulLifeYears,
    string? Notes,
    byte[] RowVersion,
    List<AttributeValueInput>? AttributeValues = null,
    int Quantity = 1) : IRequest<Result>;

public class UpdateAssetCommandHandler(
    IApplicationDbContext context) : IRequestHandler<UpdateAssetCommand, Result>
{
    /// <summary>
    /// Fields frozen once an asset is in service. Status itself is <em>not</em>
    /// editable here: the lifecycle state is owned by the operations that drive it
    /// (FR-019, FR-021), so a card edit cannot invent a transition.
    /// </summary>
    private static bool IsFieldLocked(AssetAssetStatus status) =>
        status is AssetAssetStatus.Active or AssetAssetStatus.UnderMaintenance;

    public async Task<Result> Handle(UpdateAssetCommand request, CancellationToken ct)
    {
        var entity = await context.Assets.FindAsync([request.Id], ct);
        if (entity is null)
            return Result.Failure(
                ErrorCodes.Assets.AssetNotFound,
                ErrorCategory.NotFound,
                $"Asset with ID {request.Id} not found");

        entity.RowVersion = request.RowVersion;

        if (!await context.AssetGroups.AnyAsync(g => g.Id == request.AssetGroupId, ct))
            return Result.Failure(
                ErrorCodes.Assets.AssetGroupNotFound,
                ErrorCategory.NotFound,
                "Asset group not found");

        if (!string.IsNullOrWhiteSpace(request.AssetTag))
        {
            if (await context.Assets.AnyAsync(a => a.AssetTag == request.AssetTag && a.Id != request.Id, ct))
                return Result.Failure(
                    ErrorCodes.Assets.DuplicateAssetTag,
                    ErrorCategory.Validation,
                    "Asset tag already in use");
        }

        if (!string.IsNullOrWhiteSpace(request.Barcode))
        {
            if (await context.Assets.AnyAsync(a => a.Barcode == request.Barcode && a.Id != request.Id, ct))
                return Result.Failure(
                    ErrorCodes.Assets.DuplicateBarcode,
                    ErrorCategory.Validation,
                    "Barcode already in use");
        }

        // SerialNumber is not globally unique (data-model §2.1), so it is not checked here.

        if (IsFieldLocked(entity.Status) && entity.AssetGroupId != request.AssetGroupId)
            return Result.Failure(
                ErrorCodes.Assets.FieldLockedAfterActivation,
                ErrorCategory.Validation,
                "Cannot change group after asset activation");

        // DEP-043: الكمية تستقر عند التسجيل المحاسبي؛ لا تُعدَّل بعده لأنه يفسد
        // التكلفة التاريخية وقاعدة الإهلاك.
        if (entity.IsQuantityLocked() && request.Quantity != entity.Quantity)
            return Result.Failure(
                ErrorCodes.Assets.QuantityLocked,
                ErrorCategory.BusinessRule,
                "لا تُعدَّل كمية الأصل بعد التسجيل.",
                nameof(UpdateAssetCommand.Quantity));

        // After recognition the custody fields move through the transfer operation
        // only, and the depreciation inputs freeze — the card edit can no longer
        // change them (asset-card lifecycle decision, §3).
        if (IsFieldLocked(entity.Status))
        {
            if (request.LocationId != entity.LocationId)
                return Result.Failure(
                    ErrorCodes.Assets.FieldLockedAfterActivation,
                    ErrorCategory.Validation,
                    "لا يُعدَّل الموقع من شاشة التعديل بعد الاعتراف؛ استخدم عملية تحويل",
                    nameof(UpdateAssetCommand.LocationId));

            if (request.EmployeeId != entity.EmployeeId)
                return Result.Failure(
                    ErrorCodes.Assets.FieldLockedAfterActivation,
                    ErrorCategory.Validation,
                    "لا يُعدَّل الحارس من شاشة التعديل بعد الاعتراف؛ استخدم عملية تحويل",
                    nameof(UpdateAssetCommand.EmployeeId));

            if (request.UsefulLifeYears != entity.UsefulLifeYears)
                return Result.Failure(
                    ErrorCodes.Assets.FieldLockedAfterActivation,
                    ErrorCategory.Validation,
                    "يُقفل العمر الإنتاجي بعد الاعتراف المحاسبي",
                    nameof(UpdateAssetCommand.UsefulLifeYears));

            if (request.AvailableForUseDate != entity.AvailableForUseDate)
                return Result.Failure(
                    ErrorCodes.Assets.FieldLockedAfterActivation,
                    ErrorCategory.Validation,
                    "يُقفل تاريخ الجاهزية للاستخدام بعد الاعتراف المحاسبي",
                    nameof(UpdateAssetCommand.AvailableForUseDate));
        }

        // The ready-for-use date gates the start of depreciation (FR-041), so it may
        // not predate the operation date the card was created from.
        if (request.AvailableForUseDate.HasValue && entity.Created.UtcDateTime.Date > request.AvailableForUseDate.Value.ToDateTime(TimeOnly.MinValue))
            return Result.Failure(
                ErrorCodes.Assets.AssetNotFound,
                ErrorCategory.Validation,
                "The ready-for-use date cannot predate the asset card");

        if (request.LocationId != entity.LocationId && request.LocationId.HasValue)

        {
            if (!await context.Locations.AnyAsync(l => l.Id == request.LocationId.Value, ct))
                return Result.Failure(
                    ErrorCodes.Inventory.LocationNotFound,
                    ErrorCategory.NotFound,
                    "Location not found");
            if (!await context.Locations.AnyAsync(l => l.Id == request.LocationId.Value && l.IsActive, ct))
                return Result.Failure(
                    ErrorCodes.Inventory.LocationInactive,
                    ErrorCategory.Validation,
                    "Location is inactive");
        }

        entity.Name = request.Name;
        entity.Description = request.Description;
        entity.AssetGroupId = request.AssetGroupId;
        entity.LocationId = request.LocationId;
        entity.EmployeeId = request.EmployeeId;
        entity.AssetTag = request.AssetTag;
        entity.Barcode = request.Barcode;
        entity.SerialNumber = request.SerialNumber;
        entity.Quantity = request.Quantity;
        entity.Condition = request.Condition;
        entity.AvailableForUseDate = request.AvailableForUseDate;
        entity.UsefulLifeYears = request.UsefulLifeYears;
        entity.Notes = request.Notes;

        if (request.AttributeValues is not null)
        {
            var attributeErrors = await AttributeValueValidator.ValidateAsync(context, request.AssetGroupId, request.AttributeValues, ct);
            if (attributeErrors.Count > 0)
                return Result.Failure(
                    ErrorCodes.Assets.InvalidAttributeValue,
                    ErrorCategory.Validation,
                    string.Join(" | ", attributeErrors));

            var existingValues = await context.AssetAttributeValues
                .Where(v => v.AssetId == request.Id)
                .ToDictionaryAsync(v => v.AssetAttributeDefinitionId, ct);

            var definitionIds = request.AttributeValues.Select(v => v.AssetAttributeDefinitionId).Distinct().ToList();
            var definitions = await context.AssetAttributeDefinitions
                .Where(d => definitionIds.Contains(d.Id))
                .ToDictionaryAsync(d => d.Id, ct);

            foreach (var input in request.AttributeValues)
            {
                if (!definitions.TryGetValue(input.AssetAttributeDefinitionId, out var definition)) continue;

                if (!AttributeValueValidator.HasValue(input))
                {
                    if (existingValues.TryGetValue(input.AssetAttributeDefinitionId, out var cleared))
                        context.AssetAttributeValues.Remove(cleared);
                    continue;
                }

                if (!existingValues.TryGetValue(input.AssetAttributeDefinitionId, out var value))
                {
                    value = new AssetAttributeValue
                    {
                        AssetId = request.Id,
                        AssetAttributeDefinitionId = input.AssetAttributeDefinitionId
                    };
                    context.AssetAttributeValues.Add(value);
                }

                AttributeValueValidator.Apply(input, definition.AttributeDataType, value);
            }
        }

        entity.LastModified = DateTimeOffset.UtcNow;

        await context.SaveChangesAsync(ct);

        return Result.Success();
    }
}

public class UpdateAssetCommandValidator : AbstractValidator<UpdateAssetCommand>
{
    public UpdateAssetCommandValidator()
    {
        RuleFor(x => x.Id)
            .GreaterThan(0).WithMessage("Invalid asset ID");

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Asset name is required")
            .MaximumLength(200).WithMessage("Asset name must not exceed 200 characters");

        RuleFor(x => x.AssetGroupId)
            .GreaterThan(0).WithMessage("Asset group is required");

        RuleFor(x => x.UsefulLifeYears)
            .GreaterThan(0).When(x => x.UsefulLifeYears.HasValue)
            .WithMessage("Useful life must be greater than zero");

        // DEP-043: الكمية عدد صحيح موجب.
        RuleFor(x => x.Quantity)
            .GreaterThanOrEqualTo(1).WithMessage("الكمية يجب أن تكون 1 على الأقل");

        RuleFor(x => x.RowVersion)
            .NotEmpty().WithMessage("Row version is required for concurrency control");
    }
}
