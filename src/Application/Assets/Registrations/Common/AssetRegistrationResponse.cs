using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;

namespace ERP_Government.Application.Assets.Registrations.Common;

public record AssetRegistrationListResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationType OperationType,
    AssetOperationStatus Status,
    DateOnly OperationDate,
    AssetRegistrationSource SourceType,
    AccountingMode AccountingMode,
    int? CounterAccountId,
    string? CounterAccountName,
    string? DocumentNumber,
    int LineCount,
    decimal TotalRecognizedCost,
    decimal TotalPurchaseCost,
    decimal TotalAdditionalCosts);

public record AssetRegistrationDetailResponse(
    int AssetOperationId,
    string OperationNumber,
    AssetOperationType OperationType,
    AssetOperationStatus Status,
    DateOnly OperationDate,
    AssetRegistrationSource SourceType,
    AccountingMode AccountingMode,
    int? CounterAccountId,
    string? CounterAccountName,
    string? DocumentNumber,
    string? Notes,
    int LineCount,
    decimal TotalRecognizedCost,
    IReadOnlyList<AssetRegistrationLineResponse> Lines,
    byte[] RowVersion,
    /// <summary>The derived posting indicator (FR-014b): Idle / Pending / NeedsIntervention / Complete.</summary>
    string? ProcessingState,
    DateTimeOffset? ApprovedAt,
    DateTimeOffset? ExecutedAt);

public record AssetRegistrationLineResponse(
    int Id,
    int LineNumber,
    int AssetId,
    string? AssetCode,
    int? SourceAssetReceiptLineId,
    int? SourceCountLineId,
    AssetAcquisitionType AcquisitionType,
    DateOnly? AcquisitionDate,
    int? SourcePartyId,
    string? DocumentNumber,
    int CurrencyId,
    string? CurrencyCode,
    decimal? PurchaseCost,
    decimal AdditionalCosts,
    decimal? MeasurementAmount,
    decimal? ExchangeRate,
    DateOnly? ExchangeRateDate,
    int BaseCurrencyId,
    decimal? RecognizedCost,
    decimal AccumulatedDepreciation,
    decimal AccumulatedImpairment,
    decimal? ResidualValueBaseAmount,
    DateOnly? AvailableForUseDate,
    string? Notes);

/// <summary>
/// The registration read projection: the header's document shape plus the lines that
/// carry the recognition. <c>RecognizedCost</c> is the only gross amount and stays null
/// until execution (FR-044, FR-047); carrying value is never stored or shown here
/// (FR-045).
/// </summary>
public static class AssetRegistrationResponseMapping
{
    public static AssetRegistrationListResponse ToListResponse(
        this AssetRegistration registration,
        string operationNumber,
        AssetOperationType operationType,
        AssetOperationStatus status,
        DateOnly operationDate,
        string? counterAccountName,
        IReadOnlyCollection<AssetRegistrationLine> lines) =>
        new(
            registration.AssetOperationId,
            operationNumber,
            operationType,
            status,
            operationDate,
            registration.SourceType,
            registration.AccountingMode,
            registration.CounterAccountId,
            counterAccountName,
            registration.DocumentNumber,
            lines.Count,
            lines.Sum(l => l.RecognizedCost ?? 0m),
            lines.Sum(l => l.PurchaseCost ?? 0m),
            lines.Sum(l => l.AdditionalCosts));

    public static AssetRegistrationLineResponse ToResponse(
        this AssetRegistrationLine line,
        string? assetCode,
        string? currencyCode) =>
        new(
            line.Id,
            line.LineNumber,
            line.AssetId,
            assetCode,
            line.SourceAssetReceiptLineId,
            line.SourceCountLineId,
            line.AcquisitionType,
            line.AcquisitionDate,
            line.SourcePartyId,
            line.DocumentNumber,
            line.CurrencyId,
            currencyCode,
            line.PurchaseCost,
            line.AdditionalCosts,
            line.MeasurementAmount,
            line.ExchangeRate,
            line.ExchangeRateDate,
            line.BaseCurrencyId,
            line.RecognizedCost,
            line.AccumulatedDepreciation,
            line.AccumulatedImpairment,
            line.ResidualValueBaseAmount,
            line.AvailableForUseDate,
            line.Notes);
}
