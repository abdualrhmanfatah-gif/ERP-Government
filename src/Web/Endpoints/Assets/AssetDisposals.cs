using ERP_Government.Application.Assets.Disposals.Commands.CreateDisposal;
using ERP_Government.Application.Assets.Disposals.Commands.ExecuteDisposal;
using ERP_Government.Application.Assets.Disposals.Common;
using ERP_Government.Application.Assets.Disposals.Queries.GetDisposal;
using ERP_Government.Application.Assets.Disposals.Queries.GetDisposals;
using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Web.Infrastructure;
using MediatR;

namespace ERP_Government.Web.Endpoints.Assets;

public class AssetDisposals : IEndpointGroup
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/", HandleGetAll)
            .RequireAuthorization(PermissionCodes.AssetDisposalsView)
            .Produces<PaginatedList<DisposalListResponse>>()
            .WithName("AssetDisposals_GetAll");
        group.MapGet("/{assetOperationId:int}", HandleGetById)
            .RequireAuthorization(PermissionCodes.AssetDisposalsView)
            .Produces<PagedDisposalDetail>()
            .WithName("AssetDisposals_GetById");
        group.MapPost("/", HandleCreate)
            .RequireAuthorization(PermissionCodes.AssetDisposalsPrepare)
            .Produces<int>(StatusCodes.Status201Created)
            .WithName("AssetDisposals_Create");
        group.MapPost("/{assetOperationId:int}/submit", HandleSubmit)
            .RequireAuthorization(PermissionCodes.AssetDisposalsSubmit)
            .Produces<Result>()
            .WithName("AssetDisposals_Submit");
        group.MapPost("/{assetOperationId:int}/execute", HandleExecute)
            .RequireAuthorization(PermissionCodes.AssetDisposalsExecute)
            .Produces<Result>()
            .WithName("AssetDisposals_Execute");
        group.MapPost("/{assetOperationId:int}/approve", AssetOperationLifecycle.Approve)
            .RequireAuthorization(PermissionCodes.AssetDisposalsApprove)
            .Produces<Result>()
            .WithName("AssetDisposals_Approve");
        group.MapPost("/{assetOperationId:int}/return", AssetOperationLifecycle.Return)
            .RequireAuthorization(PermissionCodes.AssetDisposalsReturnForCorrection)
            .Produces<Result>()
            .WithName("AssetDisposals_Return");
        group.MapPost("/{assetOperationId:int}/cancel", AssetOperationLifecycle.Cancel)
            .RequireAuthorization(PermissionCodes.AssetDisposalsCancel)
            .Produces<Result>()
            .WithName("AssetDisposals_Cancel");
        group.MapPost("/{assetOperationId:int}/reverse", AssetOperationLifecycle.Reverse)
            .RequireAuthorization(PermissionCodes.AssetDisposalsReverse)
            .Produces<ReverseOperationResponse>(StatusCodes.Status201Created)
            .WithName("AssetDisposals_Reverse");
    }

    private static async Task<IResult> HandleGetAll(
        ISender sender,
        string? search = null,
        string? status = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        int page = 1,
        int pageSize = 20)
    {
        var result = await sender.Send(new GetDisposalsQuery(
            search, status, fromDate, toDate, page, pageSize));
        return Results.Ok(result);
    }

    private static async Task<IResult> HandleGetById(
        ISender sender,
        int assetOperationId,
        int linePage = 1,
        int linePageSize = 50)
    {
        var result = await sender.Send(new GetDisposalQuery(assetOperationId, linePage, linePageSize));
        return result.Succeeded ? Results.Ok(result.Value) : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleCreate(ISender sender, CreateDisposalRequest request)
    {
        var result = await sender.Send(request.ToCommand());
        if (!result.Succeeded)
            return result.ToProblemDetails();

        var created = result.Value!;
        return Results.Created($"/api/AssetDisposals/{created.AssetOperationId}", created.AssetOperationId);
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
        var result = await sender.Send(new ExecuteDisposalCommand(assetOperationId));
        return result.Succeeded ? Results.Ok() : result.ToProblemDetails();
    }
}

public record DisposalLineRequest(
    int AssetId,
    AssetDisposalMethod DisposalMethod,
    decimal? SaleProceeds = null,
    int? SaleCurrencyId = null,
    decimal? ExchangeRateToBase = null,
    decimal DisposalCostBase = 0m,
    int? RecipientPartyId = null,
    string? ExclusionDocumentReference = null,
    string? Notes = null)
{
    public DisposalLineInput ToInput() => new(
        AssetId,
        DisposalMethod,
        SaleProceeds,
        SaleCurrencyId,
        ExchangeRateToBase,
        DisposalCostBase,
        RecipientPartyId,
        ExclusionDocumentReference,
        Notes);
}

public record CreateDisposalRequest(
    string DecisionReference,
    IReadOnlyList<DisposalLineRequest>? Lines,
    DateOnly? OperationDate = null,
    string? Reason = null,
    string? Notes = null)
{
    public CreateDisposalCommand ToCommand() => new(
        DecisionReference,
        Lines?.Select(l => l.ToInput()).ToList(),
        OperationDate,
        Reason,
        Notes);
}
