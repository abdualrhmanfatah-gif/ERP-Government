using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Assets.Receipts.Commands.AddReceiptLine;
using ERP_Government.Application.Assets.Receipts.Commands.CreateReceipt;
using ERP_Government.Application.Assets.Receipts.Commands.ExecuteReceipt;
using ERP_Government.Application.Assets.Receipts.Commands.RecordInspection;
using ERP_Government.Application.Assets.Receipts.Common;
using ERP_Government.Application.Assets.Receipts.Queries.GetReceiptById;
using ERP_Government.Application.Assets.Receipts.Queries.GetReceiptProcessingStatus;
using ERP_Government.Application.Assets.Receipts.Queries.GetReceipts;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Web.Infrastructure;
using MediatR;

namespace ERP_Government.Web.Endpoints.Assets;

public class AssetReceipts : IEndpointGroup
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/", HandleGetAll)
            .RequireAuthorization(PermissionCodes.AssetReceiptsView)
            .Produces<PaginatedList<AssetReceiptListResponse>>()
            .WithName("AssetReceipts_GetAll");
        group.MapGet("/{assetOperationId:int}", HandleGetById)
            .RequireAuthorization(PermissionCodes.AssetReceiptsView)
            .Produces<PagedReceiptDetail>()
            .WithName("AssetReceipts_GetById");
        group.MapGet("/{assetOperationId:int}/processing-status", HandleProcessingStatus)
            .RequireAuthorization(PermissionCodes.AssetReceiptsView)
            .Produces<ReceiptProcessingStatusResponse>()
            .WithName("AssetReceipts_GetProcessingStatus");
        group.MapPost("/", HandleCreate)
            .RequireAuthorization(PermissionCodes.AssetReceiptsPrepare)
            .Produces<int>(StatusCodes.Status201Created)
            .WithName("AssetReceipts_Create");
        group.MapPost("/{assetOperationId:int}/lines", HandleAddLine)
            .RequireAuthorization(PermissionCodes.AssetReceiptsPrepare)
            .Produces<int>(StatusCodes.Status201Created)
            .WithName("AssetReceipts_AddLine");
        group.MapPost("/{assetOperationId:int}/lines/{lineId:int}/inspection", HandleRecordInspection)
            .RequireAuthorization(PermissionCodes.AssetReceiptsInspect)
            .Produces<Result>()
            .WithName("AssetReceipts_RecordInspection");
        group.MapPost("/{assetOperationId:int}/submit", HandleSubmit)
            .RequireAuthorization(PermissionCodes.AssetReceiptsSubmit)
            .Produces<Result>()
            .WithName("AssetReceipts_Submit");
        group.MapPost("/{assetOperationId:int}/execute", HandleExecute)
            .RequireAuthorization(PermissionCodes.AssetReceiptsExecute)
            .Produces<Result>()
            .WithName("AssetReceipts_Execute");
        group.MapPost("/{assetOperationId:int}/approve", AssetOperationLifecycle.Approve)
            .RequireAuthorization(PermissionCodes.AssetReceiptsApprove)
            .Produces<Result>()
            .WithName("AssetReceipts_Approve");
        group.MapPost("/{assetOperationId:int}/return", AssetOperationLifecycle.Return)
            .RequireAuthorization(PermissionCodes.AssetReceiptsReturnForCorrection)
            .Produces<Result>()
            .WithName("AssetReceipts_Return");
        group.MapPost("/{assetOperationId:int}/cancel", AssetOperationLifecycle.Cancel)
            .RequireAuthorization(PermissionCodes.AssetReceiptsCancel)
            .Produces<Result>()
            .WithName("AssetReceipts_Cancel");
        group.MapPost("/{assetOperationId:int}/reverse", AssetOperationLifecycle.Reverse)
            .RequireAuthorization(PermissionCodes.AssetReceiptsReverse)
            .Produces<ReverseOperationResponse>(StatusCodes.Status201Created)
            .WithName("AssetReceipts_Reverse");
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
        var result = await sender.Send(new GetReceiptsQuery(
            search, status, sourceType, fromDate, toDate, page, pageSize));
        return Results.Ok(result);
    }

    private static async Task<IResult> HandleGetById(
        ISender sender,
        int assetOperationId,
        int linePage = 1,
        int linePageSize = 50)
    {
        var result = await sender.Send(new GetReceiptByIdQuery(assetOperationId, linePage, linePageSize));
        return result.Succeeded ? Results.Ok(result.Value) : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleProcessingStatus(ISender sender, int assetOperationId)
    {
        var result = await sender.Send(new GetReceiptProcessingStatusQuery(assetOperationId));
        return result.Succeeded ? Results.Ok(result.Value) : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleCreate(ISender sender, CreateReceiptRequest request)
    {
        var result = await sender.Send(request.ToCommand());
        return result.Succeeded
            ? Results.Created($"/api/AssetReceipts/{result.Value}", result.Value)
            : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleAddLine(
        ISender sender,
        int assetOperationId,
        AddReceiptLineRequest request)
    {
        var result = await sender.Send(request.ToCommand(assetOperationId));
        return result.Succeeded
            ? Results.Created($"/api/AssetReceipts/{assetOperationId}/lines/{result.Value}", result.Value)
            : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleRecordInspection(
        ISender sender,
        int lineId,
        RecordInspectionRequest request)
    {
        var result = await sender.Send(request.ToCommand(lineId));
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

    private static async Task<IResult> HandleExecute(ISender sender, int assetOperationId, ExecuteReceiptRequest request)
    {
        var result = await sender.Send(new ExecuteReceiptCommand(assetOperationId, request.AssetGroupId));
        return result.Succeeded ? Results.Ok() : result.ToProblemDetails();
    }
}

public record CreateReceiptRequest(
    DateOnly OperationDate,
    string SourceType,
    int LocationId,
    int ReceivedByEmployeeId,
    int? SourcePurchaseOrderId,
    int? SourcePartyId,
    string? HandoverReference,
    string? Notes)
{
    public CreateReceiptCommand ToCommand() => new(
        OperationDate,
        ParseSourceType(SourceType),
        LocationId,
        ReceivedByEmployeeId,
        SourcePurchaseOrderId,
        SourcePartyId,
        HandoverReference,
        Notes);

    /// <summary>
    /// An unrecognised value maps to the inventory-issue default, which the
    /// validator then rejects; it never silently becomes a direct acquisition.
    /// </summary>
    internal static AssetReceiptSource ParseSourceType(string? value) =>
        Enum.TryParse<AssetReceiptSource>(value, ignoreCase: true, out var parsed)
            ? parsed
            : AssetReceiptSource.InventoryIssue;
}

public record AddReceiptLineRequest(
    int? SourceStockTransactionId,
    int? SourcePurchaseOrderDetailId,
    string Description,
    string? SerialNumber,
    string? Notes)
{
    public AddReceiptLineCommand ToCommand(int assetOperationId) => new(
        assetOperationId, SourceStockTransactionId, SourcePurchaseOrderDetailId, Description, SerialNumber, Notes);
}

public record RecordInspectionRequest(
    bool IsAccepted,
    string? Condition,
    string? RejectionReason,
    string? Notes)
{
    public RecordInspectionCommand ToCommand(int assetReceiptLineId) => new(
        assetReceiptLineId,
        IsAccepted,
        Enum.TryParse<AssetCondition>(Condition, ignoreCase: true, out var parsed) ? parsed : null,
        RejectionReason,
        Notes);
}

public record ExecuteReceiptRequest(int AssetGroupId);
