using ERP_Government.Application.Assets.CostAdditions.Commands.CreateCostAddition;
using ERP_Government.Application.Assets.CostAdditions.Commands.ExecuteCostAddition;
using ERP_Government.Application.Assets.CostAdditions.Commands.UpdateCostAddition;
using ERP_Government.Application.Assets.CostAdditions.Queries.GetCostAddition;
using ERP_Government.Application.Assets.CostAdditions.Queries.GetCostAdditions;
using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Web.Infrastructure;
using MediatR;

namespace ERP_Government.Web.Endpoints.Assets;

/// <summary>
/// DEP-043: cost-addition documents — one asset per document, no line table, the
/// same submit/approve/execute/reverse lifecycle as every other asset operation.
/// </summary>
public class AssetCostAdditions : IEndpointGroup
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/", HandleGetAll)
            .RequireAuthorization(PermissionCodes.AssetCostAdditionsView)
            .Produces<PaginatedList<CostAdditionListResponse>>()
            .WithName("AssetCostAdditions_GetAll");
        group.MapGet("/{assetOperationId:int}", HandleGetById)
            .RequireAuthorization(PermissionCodes.AssetCostAdditionsView)
            .Produces<CostAdditionDetailResponse>()
            .WithName("AssetCostAdditions_GetById");
        group.MapPost("/", HandleCreate)
            .RequireAuthorization(PermissionCodes.AssetCostAdditionsPrepare)
            .Produces<int>(StatusCodes.Status201Created)
            .WithName("AssetCostAdditions_Create");
        group.MapPut("/{assetOperationId:int}", HandleUpdate)
            .RequireAuthorization(PermissionCodes.AssetCostAdditionsPrepare)
            .Produces<Result>()
            .WithName("AssetCostAdditions_Update");
        group.MapPost("/{assetOperationId:int}/submit", HandleSubmit)
            .RequireAuthorization(PermissionCodes.AssetCostAdditionsSubmit)
            .Produces<Result>()
            .WithName("AssetCostAdditions_Submit");
        group.MapPost("/{assetOperationId:int}/execute", HandleExecute)
            .RequireAuthorization(PermissionCodes.AssetCostAdditionsExecute)
            .Produces<Result>()
            .WithName("AssetCostAdditions_Execute");
        group.MapPost("/{assetOperationId:int}/approve", AssetOperationLifecycle.Approve)
            .RequireAuthorization(PermissionCodes.AssetCostAdditionsApprove)
            .Produces<Result>()
            .WithName("AssetCostAdditions_Approve");
        group.MapPost("/{assetOperationId:int}/return", AssetOperationLifecycle.Return)
            .RequireAuthorization(PermissionCodes.AssetCostAdditionsReturnForCorrection)
            .Produces<Result>()
            .WithName("AssetCostAdditions_Return");
        group.MapPost("/{assetOperationId:int}/cancel", AssetOperationLifecycle.Cancel)
            .RequireAuthorization(PermissionCodes.AssetCostAdditionsCancel)
            .Produces<Result>()
            .WithName("AssetCostAdditions_Cancel");
        group.MapPost("/{assetOperationId:int}/reverse", AssetOperationLifecycle.Reverse)
            .RequireAuthorization(PermissionCodes.AssetCostAdditionsReverse)
            .Produces<ReverseOperationResponse>(StatusCodes.Status201Created)
            .WithName("AssetCostAdditions_Reverse");
    }

    private static async Task<IResult> HandleGetAll(
        ISender sender,
        string? search = null,
        string? status = null,
        int? assetId = null,
        int? currencyId = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        int page = 1,
        int pageSize = 20)
    {
        var result = await sender.Send(new GetCostAdditionsQuery(
            search, status, assetId, currencyId, fromDate, toDate, page, pageSize));
        return Results.Ok(result);
    }

    private static async Task<IResult> HandleGetById(ISender sender, int assetOperationId)
    {
        var result = await sender.Send(new GetCostAdditionQuery(assetOperationId));
        return result.Succeeded ? Results.Ok(result.Value) : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleCreate(ISender sender, CreateCostAdditionRequest request)
    {
        var result = await sender.Send(request.ToCommand());
        if (!result.Succeeded)
            return result.ToProblemDetails();

        var created = result.Value!;
        return Results.Created(
            $"/api/AssetCostAdditions/{created.AssetOperationId}", created.AssetOperationId);
    }

    private static async Task<IResult> HandleUpdate(
        ISender sender,
        int assetOperationId,
        UpdateCostAdditionRequest request)
    {
        var result = await sender.Send(request.ToCommand(assetOperationId));
        return result.Succeeded ? Results.Ok() : result.ToProblemDetails();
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
        var result = await sender.Send(new ExecuteCostAdditionCommand(assetOperationId));
        return result.Succeeded ? Results.Ok() : result.ToProblemDetails();
    }
}

public record CreateCostAdditionRequest(
    int AssetId,
    decimal Amount,
    int CurrencyId,
    int CounterAccountId,
    string? DocumentNumber = null,
    DateOnly? DocumentDate = null,
    string? Notes = null,
    DateOnly? OperationDate = null)
{
    public CreateCostAdditionCommand ToCommand() => new(
        AssetId, Amount, CurrencyId, CounterAccountId,
        DocumentNumber, DocumentDate, Notes, OperationDate);
}

public record UpdateCostAdditionRequest(
    int AssetId,
    decimal Amount,
    int CurrencyId,
    int CounterAccountId,
    DateOnly OperationDate,
    string? DocumentNumber,
    DateOnly? DocumentDate,
    string? Notes,
    byte[] RowVersion)
{
    public UpdateCostAdditionCommand ToCommand(int assetOperationId) => new(
        assetOperationId, AssetId, Amount, CurrencyId, CounterAccountId,
        OperationDate, DocumentNumber, DocumentDate, Notes, RowVersion);
}
