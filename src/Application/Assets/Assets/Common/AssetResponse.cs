using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Assets.Common;

/// <summary>
/// Asset card projections. Deliberately carry <em>no</em> stored financial field:
/// the card owns no balance, so every amount comes from the derived valuation
/// snapshot (FR-005, FR-016).
/// </summary>
public record AssetResponse(
    int Id,
    string Code,
    string Name,
    int AssetGroupId,
    string? AssetGroupName,
    string Status,
    AssetCondition? Condition,
    DateOnly? AvailableForUseDate,
    string? LocationName,
    string? EmployeeName,
    string? AssetTag,
    string? Barcode,
    string? SerialNumber,
    int Quantity,
    bool IsActive,
    int? CurrentDepartmentId,
    string? CurrentDepartment,
    byte[] RowVersion);

public record AssetDetailResponse(
    int Id,
    string Code,
    string Name,
    string? Description,
    int AssetGroupId,
    string? AssetGroupName,
    int? ItemId,
    int? LocationId,
    string? LocationName,
    int? EmployeeId,
    string? EmployeeName,
    string? AssetTag,
    string? Barcode,
    string? SerialNumber,
    int Quantity,
    string Status,
    AssetCondition? Condition,
    DateOnly? AvailableForUseDate,
    DateOnly? DepreciationStartDate,
    int? UsefulLifeYears,
    string? Notes,
    bool IsActive,
    int? CurrentDepartmentId,
    string? CurrentDepartment,
    AssetValuationResponse? Valuation,
    byte[] RowVersion,
    DateTimeOffset Created,
    string? CreatedBy,
    DateTimeOffset LastModified,
    string? LastModifiedBy,
    List<AssetAttributeValueResponse> AttributeValues);

/// <summary>
/// Mirrors <c>Domain.Common.AssetValuation</c> so the API contract stays
/// independent of the domain record. Never persisted (FR-005).
/// </summary>
public record AssetValuationResponse(
    bool HasRecognizedSource,
    DateOnly? InitialRecognitionDate,
    int? BaseCurrencyId,
    decimal GrossRegistrationAmount,
    decimal NetCostAddition,
    decimal NetRevaluation,
    decimal AccumulatedDepreciation,
    decimal AccumulatedImpairment,
    decimal CurrentValue,
    DateOnly? LastDepreciationDate,
    bool IsFullyDepreciated,
    bool HasPendingPosting);

public record AssetAttributeValueResponse(
    int AssetAttributeDefinitionId,
    string Code,
    string Name,
    AssetAttributeDataType DataType,
    bool IsActive,
    string? TextValue,
    int? IntegerValue,
    decimal? DecimalValue,
    DateOnly? DateValue,
    bool? BooleanValue);
