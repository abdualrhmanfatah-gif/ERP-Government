using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Common;

namespace ERP_Government.Application.Assets.Assets.Common;

public static class AssetMappingExtensions
{
    public static AssetResponse ToResponse(this Asset asset) => new(
        asset.Id,
        asset.Code,
        asset.Name,
        asset.AssetGroupId,
        asset.AssetGroup?.Name,
        // Emitted as a name rather than the raw enum because the API has no
        // JSON enum converter; the frontend contract is string-valued.
        asset.Status.ToString(),
        asset.Condition,
        asset.AvailableForUseDate,
        asset.Location?.Name,
        asset.Employee?.Name,
        asset.AssetTag,
        asset.Barcode,
        asset.SerialNumber,
        asset.Quantity,
        asset.IsActive,
        asset.DepartmentId,
        asset.Department?.Name,
        asset.RowVersion);

    public static AssetDetailResponse ToDetailResponse(
        this Asset asset,
        IReadOnlyList<AssetAttributeValue>? attributeValues = null,
        AssetValuation? valuation = null) => new(
        asset.Id,
        asset.Code,
        asset.Name,
        asset.Description,
        asset.AssetGroupId,
        asset.AssetGroup?.Name,
        asset.ItemId,
        asset.LocationId,
        asset.Location?.Name,
        asset.EmployeeId,
        asset.Employee?.Name,
        asset.AssetTag,
        asset.Barcode,
        asset.SerialNumber,
        asset.Quantity,
        asset.Status.ToString(),
        asset.Condition,
        asset.AvailableForUseDate,
        asset.DepreciationStartDate,
        asset.UsefulLifeYears,
        asset.Notes,
        asset.IsActive,
        asset.DepartmentId,
        asset.Department?.Name,
     valuation is null ? null : new AssetValuationResponse(
     valuation.HasRecognizedSource,
     valuation.InitialRecognitionDate,
     valuation.BaseCurrencyId,
     valuation.GrossRegistrationAmount,
            valuation.NetCostAddition,
            valuation.NetRevaluation,
            valuation.AccumulatedDepreciation,
            valuation.AccumulatedImpairment,
            valuation.CurrentValue,
            valuation.LastDepreciationDate,
            valuation.IsFullyDepreciated,
            valuation.HasPendingPosting),
        asset.RowVersion,
        asset.Created,
        asset.CreatedBy,
        asset.LastModified,
        asset.LastModifiedBy,
        attributeValues?.Select(v => new AssetAttributeValueResponse(
            v.AssetAttributeDefinitionId,
            v.AssetAttributeDefinition?.Code ?? string.Empty,
            v.AssetAttributeDefinition?.Name ?? string.Empty,
            v.AssetAttributeDefinition?.AttributeDataType ?? default,
            v.AssetAttributeDefinition?.IsActive ?? false,
            v.TextValue,
            v.IntegerValue,
            v.DecimalValue,
            v.DateValue,
            v.BooleanValue)).ToList() ?? []);
}
