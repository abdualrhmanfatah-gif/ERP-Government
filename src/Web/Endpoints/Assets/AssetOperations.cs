using ERP_Government.Application.Assets.JournalLinks.Common;
using ERP_Government.Application.Assets.JournalLinks.Queries.GetOperationJournalLinks;
using ERP_Government.Application.Assets.Operations.Common;
using ERP_Government.Application.Assets.Operations.Commands.ReDriveOperationProcessing;
using ERP_Government.Application.Assets.Operations.Queries.GetAssetOperations;
using ERP_Government.Application.Assets.Operations.Queries.GetOperationById;
using ERP_Government.Application.Assets.Operations.Queries.GetOperationHistory;
using ERP_Government.Application.Assets.Operations.Queries.GetProcessingStatus;
using ERP_Government.Application.Assets.Operations.Queries.GetReviewQueue;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Web.Infrastructure;
using MediatR;

namespace ERP_Government.Web.Endpoints.Assets;

/// <summary>
/// The shared asset-operation surface: cross-type list, review queue, processing
/// monitor, generic detail, journal links, and approval history (contracts §5.1).
/// </summary>
public class AssetOperations : IEndpointGroup
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/", HandleGetAll)
            .RequireAuthorization(PermissionCodes.AssetOperationsView)
            .Produces<PaginatedList<AssetOperationListResponse>>()
            .WithName("AssetOperations_GetList");

        group.MapGet("/review-queue", HandleGetReviewQueue)
            .RequireAuthorization(PermissionCodes.AssetOperationsView)
            .Produces<PaginatedList<ReviewQueueItemResponse>>()
            .WithName("AssetOperations_GetReviewQueue");

        group.MapGet("/processing", HandleGetProcessing)
            .RequireAuthorization(PermissionCodes.AssetOperationsReDriveProcessing)
            .Produces<PaginatedList<ProcessingStatusItem>>()
            .WithName("AssetOperations_GetProcessing");

        group.MapGet("/{assetOperationId:int}", HandleGetById)
            .RequireAuthorization(PermissionCodes.AssetOperationsView)
            .Produces<OperationByIdResponse>()
            .WithName("AssetOperations_GetById");

        group.MapGet("/{assetOperationId:int}/journal-links", HandleGetJournalLinks)
            .RequireAuthorization(PermissionCodes.AssetOperationsView)
            .Produces<OperationJournalLinksResponse>()
            .WithName("AssetOperations_GetJournalLinks");

        group.MapGet("/{assetOperationId:int}/history", HandleGetHistory)
            .RequireAuthorization(PermissionCodes.AssetOperationsView)
            .Produces<IReadOnlyList<OperationHistoryItemResponse>>()
            .WithName("AssetOperations_GetHistory");

        group.MapPost("/{assetOperationId:int}/processing/redrive", HandleReDrive)
            .RequireAuthorization(PermissionCodes.AssetOperationsReDriveProcessing)
            .Produces<Result>()
            .WithName("AssetOperations_ReDriveProcessing");
    }

    private static async Task<IResult> HandleGetAll(
        ISender sender,
        string? search = null,
        AssetOperationType? type = null,
        AssetOperationStatus? status = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        int? assetId = null,
        int? assetGroupId = null,
        int? organizationalUnitId = null,
        int? createdById = null,
        int? approvedById = null,
        int page = 1,
        int pageSize = 20)
    {
        var result = await sender.Send(new GetAssetOperationsQuery(
            search, type, status, fromDate, toDate, assetId, assetGroupId,
            organizationalUnitId, createdById, approvedById, page, pageSize));
        return Results.Ok(result);
    }

    private static async Task<IResult> HandleGetReviewQueue(
        ISender sender,
        AssetOperationType? type = null,
        // Nullable enum defaults are surfaced by reflection as their underlying integer,
        // which breaks OpenAPI document generation. Default inside the handler instead.
        AssetOperationStatus? status = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        int? createdById = null,
        int? organizationalUnitId = null,
        int page = 1,
        int pageSize = 20)
    {
        var result = await sender.Send(new GetReviewQueueQuery(
            type,
            status ?? AssetOperationStatus.Submitted,
            fromDate,
            toDate,
            createdById,
            organizationalUnitId,
            page,
            pageSize));
        return Results.Ok(result);
    }

    private static async Task<IResult> HandleGetProcessing(
        ISender sender,
        bool failedOnly = true,
        AssetOperationType? type = null,
        AssetProcessingStage? stage = null,
        AssetProcessingEffect? effect = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        int page = 1,
        int pageSize = 20)
    {
        var result = await sender.Send(new GetProcessingStatusQuery(
            failedOnly, type, stage, effect, fromDate, toDate, page, pageSize));
        return Results.Ok(result);
    }

    private static async Task<IResult> HandleGetById(ISender sender, int assetOperationId)
    {
        var result = await sender.Send(new GetOperationByIdQuery(assetOperationId));
        return result.Succeeded ? Results.Ok(result.Value) : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleGetJournalLinks(ISender sender, int assetOperationId)
    {
        var result = await sender.Send(new GetOperationJournalLinksQuery(assetOperationId));
        return result.Succeeded ? Results.Ok(result.Value) : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleGetHistory(ISender sender, int assetOperationId)
    {
        var result = await sender.Send(new GetOperationHistoryQuery(assetOperationId));
        return result.Succeeded ? Results.Ok(result.Value) : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleReDrive(
        ISender sender,
        int assetOperationId,
        ReDriveProcessingRequest request)
    {
        var result = await sender.Send(new ReDriveOperationProcessingCommand(
            assetOperationId, request.Stage, request.Effect));
        return result.Succeeded ? Results.Ok() : result.ToProblemDetails();
    }
}

public record ReDriveProcessingRequest(AssetProcessingStage Stage, AssetProcessingEffect Effect);
