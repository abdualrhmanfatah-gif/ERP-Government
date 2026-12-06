using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Assets.Transfers.Commands.CreateTransfer;
using ERP_Government.Application.Assets.Transfers.Commands.ExecuteTransfer;
using ERP_Government.Application.Assets.Transfers.Commands.UpdateTransfer;
using ERP_Government.Application.Assets.Transfers.Common;
using ERP_Government.Application.Assets.Transfers.Queries.GetTransfer;
using ERP_Government.Application.Assets.Transfers.Queries.GetTransfers;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Web.Infrastructure;
using MediatR;

namespace ERP_Government.Web.Endpoints.Assets;

public class AssetTransfers : IEndpointGroup
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/", HandleGetAll)
            .RequireAuthorization(PermissionCodes.AssetTransfersView)
            .Produces<PaginatedList<TransferListResponse>>()
            .WithName("AssetTransfers_GetAll");
        group.MapGet("/{assetOperationId:int}", HandleGetById)
            .RequireAuthorization(PermissionCodes.AssetTransfersView)
            .Produces<PagedTransferDetail>()
            .WithName("AssetTransfers_GetById");
        group.MapPost("/", HandleCreate)
            .RequireAuthorization(PermissionCodes.AssetTransfersPrepare)
            .Produces<int>(StatusCodes.Status201Created)
            .WithName("AssetTransfers_Create");
        group.MapPut("/{assetOperationId:int}", HandleUpdate)
            .RequireAuthorization(PermissionCodes.AssetTransfersPrepare)
            .Produces<UpdateTransferResult>()
            .WithName("AssetTransfers_Update");
        group.MapPost("/{assetOperationId:int}/submit", HandleSubmit)
            .RequireAuthorization(PermissionCodes.AssetTransfersSubmit)
            .Produces<Result>()
            .WithName("AssetTransfers_Submit");
        group.MapPost("/{assetOperationId:int}/execute", HandleExecute)
            .RequireAuthorization(PermissionCodes.AssetTransfersExecute)
            .Produces<Result>()
            .WithName("AssetTransfers_Execute");
        group.MapPost("/{assetOperationId:int}/approve", AssetOperationLifecycle.Approve)
            .RequireAuthorization(PermissionCodes.AssetTransfersApprove)
            .Produces<Result>()
            .WithName("AssetTransfers_Approve");
        group.MapPost("/{assetOperationId:int}/return", AssetOperationLifecycle.Return)
            .RequireAuthorization(PermissionCodes.AssetTransfersReturnForCorrection)
            .Produces<Result>()
            .WithName("AssetTransfers_Return");
        group.MapPost("/{assetOperationId:int}/cancel", AssetOperationLifecycle.Cancel)
            .RequireAuthorization(PermissionCodes.AssetTransfersCancel)
            .Produces<Result>()
            .WithName("AssetTransfers_Cancel");
        group.MapPost("/{assetOperationId:int}/reverse", AssetOperationLifecycle.Reverse)
            .RequireAuthorization(PermissionCodes.AssetTransfersReverse)
            .Produces<ReverseOperationResponse>(StatusCodes.Status201Created)
            .WithName("AssetTransfers_Reverse");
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
        var result = await sender.Send(new GetTransfersQuery(
            search, status, fromDate, toDate, page, pageSize));
        return Results.Ok(result);
    }

    private static async Task<IResult> HandleGetById(
        ISender sender,
        int assetOperationId,
        int linePage = 1,
        int linePageSize = 50)
    {
        var result = await sender.Send(new GetTransferQuery(assetOperationId, linePage, linePageSize));
        return result.Succeeded ? Results.Ok(result.Value) : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleCreate(ISender sender, CreateTransferRequest request)
    {
        var result = await sender.Send(request.ToCommand());
        if (!result.Succeeded)
            return result.ToProblemDetails();

        var created = result.Value!;
        return Results.Created($"/api/AssetTransfers/{created.AssetOperationId}", created.AssetOperationId);
    }

    private static async Task<IResult> HandleUpdate(
        ISender sender,
        int assetOperationId,
        UpdateTransferRequest request)
    {
        var result = await sender.Send(request.ToCommand(assetOperationId));
        return result.Succeeded ? Results.Ok(result.Value) : result.ToProblemDetails();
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
        var result = await sender.Send(new ExecuteTransferCommand(assetOperationId));
        return result.Succeeded ? Results.Ok() : result.ToProblemDetails();
    }
}

public record TransferDestinationRequest(bool IsSpecified, int? Value)
{
    public TransferTarget ToTarget() => new(IsSpecified, Value);
}

public record TransferLineRequest(
    int AssetId,
    TransferDestinationRequest ToLocation,
    TransferDestinationRequest ToEmployee,
    TransferDestinationRequest ToDepartment,
    string? Notes)
{
    public TransferLineInput ToInput() => new(
        AssetId,
        ToLocation.ToTarget(),
        ToEmployee.ToTarget(),
        ToDepartment.ToTarget(),
        Notes);
}

public record CreateTransferRequest(
    IReadOnlyList<TransferLineRequest> Lines,
    DateOnly? OperationDate = null,
    string? Reason = null,
    string? Notes = null)
{
    public CreateTransferCommand ToCommand() => new(
        Lines.Select(l => l.ToInput()).ToList(),
        OperationDate,
        Reason,
        Notes);
}

public record UpdateTransferRequest(
    IReadOnlyList<TransferLineRequest> Lines,
    byte[] RowVersion,
    DateOnly? OperationDate = null,
    string? Reason = null,
    string? Notes = null)
{
    public UpdateTransferCommand ToCommand(int assetOperationId) => new(
        assetOperationId,
        Lines.Select(l => l.ToInput()).ToList(),
        RowVersion,
        OperationDate,
        Reason,
        Notes);
}
