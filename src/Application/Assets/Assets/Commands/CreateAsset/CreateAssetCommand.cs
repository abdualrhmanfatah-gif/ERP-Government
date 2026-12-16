using ERP_Government.Application.Assets.AssetAttributes.Values;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.FinancialSettings.Common.Services;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using FluentValidation;
using ERP_Government.Application.Common.Security;

namespace ERP_Government.Application.Assets.Assets.Commands.CreateAsset;

[Authorize(Policy = PermissionCodes.AssetsCreate)]
public record CreateAssetCommand(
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
    List<AttributeValueInput>? AttributeValues = null,
    int Quantity = 1) : IRequest<Result<int>>;

public class CreateAssetCommandHandler(
    IApplicationDbContext context,
    IDocumentSequenceService sequenceService) : IRequestHandler<CreateAssetCommand, Result<int>>
{
    public async Task<Result<int>> Handle(CreateAssetCommand request, CancellationToken ct)
    {
        string code;
        try
        {
            code = await sequenceService.GenerateNextNumberAsync("Asset", ct);
        }
        catch (Exception)
        {
            return Result<int>.Failure(
                ErrorCodes.Request.InternalError,
                ErrorCategory.Internal,
                "Failed to generate asset number");
        }

        if (!await context.AssetGroups.AnyAsync(g => g.Id == request.AssetGroupId, ct))
            return Result<int>.Failure(
                ErrorCodes.Assets.AssetGroupNotFound,
                ErrorCategory.NotFound,
                "Asset group not found");

        if (request.LocationId.HasValue)
        {
            if (!await context.Locations.AnyAsync(l => l.Id == request.LocationId.Value, ct))
                return Result<int>.Failure(
                    ErrorCodes.Inventory.LocationNotFound,
                    ErrorCategory.NotFound,
                    "Location not found");
            if (!await context.Locations.AnyAsync(l => l.Id == request.LocationId.Value && l.IsActive, ct))
                return Result<int>.Failure(
                    ErrorCodes.Inventory.LocationInactive,
                    ErrorCategory.Validation,
                    "Location is inactive");
        }

        if (!string.IsNullOrWhiteSpace(request.AssetTag))
        {
            if (await context.Assets.AnyAsync(a => a.AssetTag == request.AssetTag, ct))
                return Result<int>.Failure(
                    ErrorCodes.Assets.DuplicateAssetTag,
                    ErrorCategory.Validation,
                    "Asset tag already in use");
        }

        if (!string.IsNullOrWhiteSpace(request.Barcode))
        {
            if (await context.Assets.AnyAsync(a => a.Barcode == request.Barcode, ct))
                return Result<int>.Failure(
                    ErrorCodes.Assets.DuplicateBarcode,
                    ErrorCategory.Validation,
                    "Barcode already in use");
        }

        // SerialNumber is not globally unique (data-model §2.1), so it is not checked here.

        var attributeInputs = request.AttributeValues ?? [];
        var attributeErrors = await AttributeValueValidator.ValidateAsync(context, request.AssetGroupId, attributeInputs, ct);
        if (attributeErrors.Count > 0)
            return Result<int>.Failure(
                ErrorCodes.Assets.InvalidAttributeValue,
                ErrorCategory.Validation,
                string.Join(" | ", attributeErrors));

        var entity = new Asset
        {
            Code = code,
            Name = request.Name,
            Description = request.Description,
            AssetGroupId = request.AssetGroupId,
            LocationId = request.LocationId,
            EmployeeId = request.EmployeeId,
            AssetTag = request.AssetTag,
            Barcode = request.Barcode,
            SerialNumber = request.SerialNumber,
            Quantity = request.Quantity,
            Condition = request.Condition,
            AvailableForUseDate = request.AvailableForUseDate,
            UsefulLifeYears = request.UsefulLifeYears,
            Notes = request.Notes,
            Status = AssetAssetStatus.Draft,
            Created = DateTimeOffset.UtcNow,
            LastModified = DateTimeOffset.UtcNow
        };

        context.Assets.Add(entity);

        var definitionIds = attributeInputs.Select(v => v.AssetAttributeDefinitionId).Distinct().ToList();
        var definitions = await context.AssetAttributeDefinitions
            .Where(d => definitionIds.Contains(d.Id))
            .ToDictionaryAsync(d => d.Id, ct);

        foreach (var input in attributeInputs.Where(AttributeValueValidator.HasValue))
        {
            if (!definitions.TryGetValue(input.AssetAttributeDefinitionId, out var definition)) continue;

            var value = new AssetAttributeValue
            {
                Asset = entity,
                AssetAttributeDefinitionId = input.AssetAttributeDefinitionId
            };
            AttributeValueValidator.Apply(input, definition.AttributeDataType, value);
            context.AssetAttributeValues.Add(value);
        }

        await context.SaveChangesAsync(ct);

        return Result<int>.Success(entity.Id);
    }
}

public class CreateAssetCommandValidator : AbstractValidator<CreateAssetCommand>
{
    public CreateAssetCommandValidator()
    {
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
    }
}
