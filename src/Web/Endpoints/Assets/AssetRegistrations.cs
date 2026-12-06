using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Assets.Registrations.Commands.AddRegistrationLine;
using ERP_Government.Application.Assets.Registrations.Commands.CreateRegistration;
using ERP_Government.Application.Assets.Registrations.Commands.ExecuteRegistration;
using ERP_Government.Application.Assets.Registrations.Commands.UpdateRegistration;
using ERP_Government.Application.Assets.Registrations.Common;
using ERP_Government.Application.Assets.Registrations.Queries.GetRegistrationById;
using ERP_Government.Application.Assets.Registrations.Queries.GetRegistrations;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Web.Infrastructure;
using MediatR;

namespace ERP_Government.Web.Endpoints.Assets;

public class AssetRegistrations : IEndpointGroup
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/", HandleGetAll)
            .RequireAuthorization(PermissionCodes.AssetRegistrationsView)
            .Produces<PaginatedList<AssetRegistrationListResponse>>()
            .WithName("AssetRegistrations_GetAll");
        group.MapGet("/{assetOperationId:int}", HandleGetById)
            .RequireAuthorization(PermissionCodes.AssetRegistrationsView)
            .Produces<PagedRegistrationDetail>()
            .WithName("AssetRegistrations_GetById");
        group.MapPost("/", HandleCreate)
            .RequireAuthorization(PermissionCodes.AssetRegistrationsPrepare)
            .Produces<int>(StatusCodes.Status201Created)
            .WithName("AssetRegistrations_Create");
        group.MapPut("/{assetOperationId:int}", HandleUpdate)
            .RequireAuthorization(PermissionCodes.AssetRegistrationsPrepare)
            .Produces<Result>()
            .WithName("AssetRegistrations_Update");
        group.MapPost("/{assetOperationId:int}/lines", HandleAddLine)
            .RequireAuthorization(PermissionCodes.AssetRegistrationsPrepare)
            .Produces<int>(StatusCodes.Status201Created)
            .WithName("AssetRegistrations_AddLine");
        group.MapPost("/{assetOperationId:int}/submit", HandleSubmit)
            .RequireAuthorization(PermissionCodes.AssetRegistrationsSubmit)
            .Produces<Result>()
            .WithName("AssetRegistrations_Submit");
        group.MapPost("/{assetOperationId:int}/execute", HandleExecute)
            .RequireAuthorization(PermissionCodes.AssetRegistrationsExecute)
            .Produces<Result>()
            .WithName("AssetRegistrations_Execute");
        group.MapPost("/{assetOperationId:int}/approve", AssetOperationLifecycle.Approve)
            .RequireAuthorization(PermissionCodes.AssetRegistrationsApprove)
            .Produces<Result>()
            .WithName("AssetRegistrations_Approve");
        group.MapPost("/{assetOperationId:int}/return", AssetOperationLifecycle.Return)
            .RequireAuthorization(PermissionCodes.AssetRegistrationsReturnForCorrection)
            .Produces<Result>()
            .WithName("AssetRegistrations_Return");
        group.MapPost("/{assetOperationId:int}/cancel", AssetOperationLifecycle.Cancel)
            .RequireAuthorization(PermissionCodes.AssetRegistrationsCancel)
            .Produces<Result>()
            .WithName("AssetRegistrations_Cancel");
        group.MapPost("/{assetOperationId:int}/reverse", AssetOperationLifecycle.Reverse)
            .RequireAuthorization(PermissionCodes.AssetRegistrationsReverse)
            .Produces<ReverseOperationResponse>(StatusCodes.Status201Created)
            .WithName("AssetRegistrations_Reverse");
    }

    private static async Task<IResult> HandleGetAll(
        ISender sender,
        string? search = null,
        string? status = null,
        string? sourceType = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        int page = 1,
        int pageSize = 20)
    {
        var result = await sender.Send(new GetRegistrationsQuery(
            search, status, sourceType, fromDate, toDate, page, pageSize));
        return Results.Ok(result);
    }

    private static async Task<IResult> HandleGetById(
        ISender sender,
        int assetOperationId,
        int linePage = 1,
        int linePageSize = 50)
    {
        var result = await sender.Send(new GetRegistrationByIdQuery(assetOperationId, linePage, linePageSize));
        return result.Succeeded ? Results.Ok(result.Value) : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleCreate(ISender sender, CreateRegistrationRequest request)
    {
        var result = await sender.Send(request.ToCommand());
        return result.Succeeded
            ? Results.Created($"/api/AssetRegistrations/{result.Value}", result.Value)
            : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleUpdate(
        ISender sender, int assetOperationId, UpdateRegistrationRequest request)
    {
        if (assetOperationId != request.AssetOperationId)
            return Results.Problem(
                detail: "عدم تطابق المعرف.",
                statusCode: StatusCodes.Status400BadRequest,
                title: "Bad Request",
                type: "about:blank");

        var result = await sender.Send(request.ToCommand());
        return result.Succeeded ? Results.Ok() : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleAddLine(
        ISender sender,
        int assetOperationId,
        AddRegistrationLineRequest request)
    {
        var result = await sender.Send(request.ToCommand(assetOperationId));
        return result.Succeeded
            ? Results.Created($"/api/AssetRegistrations/{assetOperationId}/lines/{result.Value}", result.Value)
            : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleSubmit(
        ISender sender,
        int assetOperationId,
        SubmitOperationRequest request)
    {
        var result = await sender.Send(new SubmitOperationCommand(assetOperationId, request.RowVersion));
        return result.Succeeded ? Results.Ok() : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleExecute(ISender sender, int assetOperationId)
    {
        var result = await sender.Send(new ExecuteRegistrationCommand(assetOperationId));
        return result.Succeeded ? Results.Ok() : result.ToProblemDetails();
    }
}

public record CreateRegistrationRequest(
    DateOnly OperationDate,
    AssetRegistrationSource SourceType,
    AccountingMode AccountingMode,
    int? CounterAccountId,
    string? DocumentNumber,
    string? Notes)
{
    public CreateRegistrationCommand ToCommand() => new(
        OperationDate, SourceType, AccountingMode, CounterAccountId, DocumentNumber, Notes);
}

public record UpdateRegistrationRequest(
    int AssetOperationId,
    DateOnly OperationDate,
    AssetRegistrationSource? SourceType,
    AccountingMode? AccountingMode,
    int? CounterAccountId,
    string? DocumentNumber,
    string? Notes,
    byte[] RowVersion)
{
    public UpdateRegistrationCommand ToCommand() => new(
        AssetOperationId, OperationDate, SourceType, AccountingMode,
        CounterAccountId, DocumentNumber, Notes, RowVersion);
}

public record AddRegistrationLineRequest(
    int? AssetId,
    int? SourceAssetReceiptLineId,
    int? SourceCountLineId,
    int? AssetGroupId,
    AssetAcquisitionType AcquisitionType,
    DateOnly? AcquisitionDate,
    int? SourcePartyId,
    string? DocumentNumber,
    int CurrencyId,
    decimal? PurchaseCost,
    decimal AdditionalCosts,
    decimal? MeasurementAmount,
    decimal? ExchangeRate,
    DateOnly? ExchangeRateDate,
    decimal AccumulatedDepreciation,
    decimal AccumulatedImpairment,
    decimal? ResidualValueBaseAmount,
    DateOnly? AvailableForUseDate,
    string? Notes)
{
    public AddRegistrationLineCommand ToCommand(int assetOperationId) => new(
        assetOperationId,
        AssetId,
        SourceAssetReceiptLineId,
        SourceCountLineId,
        AssetGroupId,
        AcquisitionType,
        AcquisitionDate,
        SourcePartyId,
        DocumentNumber,
        CurrencyId,
        PurchaseCost,
        AdditionalCosts,
        MeasurementAmount,
        ExchangeRate,
        ExchangeRateDate,
        AccumulatedDepreciation,
        AccumulatedImpairment,
        ResidualValueBaseAmount,
        AvailableForUseDate,
        Notes);
}
