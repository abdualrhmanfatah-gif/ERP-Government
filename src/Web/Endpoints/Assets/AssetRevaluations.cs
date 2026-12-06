using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Assets.Revaluations.Commands.AddRevaluationLine;
using ERP_Government.Application.Assets.Revaluations.Commands.CreateRevaluation;
using ERP_Government.Application.Assets.Revaluations.Commands.ExecuteRevaluation;
using ERP_Government.Application.Assets.Revaluations.Queries.GetRevaluation;
using ERP_Government.Application.Assets.Revaluations.Queries.GetRevaluations;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Web.Infrastructure;
using MediatR;

namespace ERP_Government.Web.Endpoints.Assets;

public class AssetRevaluations : IEndpointGroup
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/", HandleGetAll)
            .RequireAuthorization(PermissionCodes.AssetRevaluationsView)
            .Produces<PaginatedList<RevaluationListResponse>>()
            .WithName("AssetRevaluations_GetAll");
        group.MapGet("/{assetOperationId:int}", HandleGetById)
            .RequireAuthorization(PermissionCodes.AssetRevaluationsView)
            .Produces<PagedRevaluationDetail>()
            .WithName("AssetRevaluations_GetById");
        group.MapPost("/", HandleCreate)
            .RequireAuthorization(PermissionCodes.AssetRevaluationsPrepare)
            .Produces<int>(StatusCodes.Status201Created)
            .WithName("AssetRevaluations_Create");
        group.MapPost("/{assetOperationId:int}/lines", HandleAddLine)
            .RequireAuthorization(PermissionCodes.AssetRevaluationsPrepare)
            .Produces<int>(StatusCodes.Status201Created)
            .WithName("AssetRevaluations_AddLine");
        group.MapPost("/{assetOperationId:int}/submit", HandleSubmit)
            .RequireAuthorization(PermissionCodes.AssetRevaluationsSubmit)
            .Produces<Result>()
            .WithName("AssetRevaluations_Submit");
        group.MapPost("/{assetOperationId:int}/execute", HandleExecute)
            .RequireAuthorization(PermissionCodes.AssetRevaluationsExecute)
            .Produces<Result>()
            .WithName("AssetRevaluations_Execute");
        group.MapPost("/{assetOperationId:int}/approve", AssetOperationLifecycle.Approve)
            .RequireAuthorization(PermissionCodes.AssetRevaluationsApprove)
            .Produces<Result>()
            .WithName("AssetRevaluations_Approve");
        group.MapPost("/{assetOperationId:int}/return", AssetOperationLifecycle.Return)
            .RequireAuthorization(PermissionCodes.AssetRevaluationsReturnForCorrection)
            .Produces<Result>()
            .WithName("AssetRevaluations_Return");
        group.MapPost("/{assetOperationId:int}/cancel", AssetOperationLifecycle.Cancel)
            .RequireAuthorization(PermissionCodes.AssetRevaluationsCancel)
            .Produces<Result>()
            .WithName("AssetRevaluations_Cancel");
        group.MapPost("/{assetOperationId:int}/reverse", AssetOperationLifecycle.Reverse)
            .RequireAuthorization(PermissionCodes.AssetRevaluationsReverse)
            .Produces<ReverseOperationResponse>(StatusCodes.Status201Created)
            .WithName("AssetRevaluations_Reverse");
    }

    private static async Task<IResult> HandleGetAll(
        ISender sender,
        string? search = null,
        string? status = null,
        int? assetGroupId = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        int page = 1,
        int pageSize = 20)
    {
        var result = await sender.Send(new GetRevaluationsQuery(
            search, status, assetGroupId, fromDate, toDate, page, pageSize));
        return Results.Ok(result);
    }

    private static async Task<IResult> HandleGetById(
        ISender sender,
        int assetOperationId,
        int linePage = 1,
        int linePageSize = 50)
    {
        var result = await sender.Send(new GetRevaluationQuery(assetOperationId, linePage, linePageSize));
        return result.Succeeded ? Results.Ok(result.Value) : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleCreate(ISender sender, CreateRevaluationRequest request)
    {
        var result = await sender.Send(request.ToCommand());
        if (!result.Succeeded)
            return result.ToProblemDetails();

        var created = result.Value!;
        return Results.Created($"/api/AssetRevaluations/{created.AssetOperationId}", created.AssetOperationId);
    }

    private static async Task<IResult> HandleAddLine(
        ISender sender,
        int assetOperationId,
        AddRevaluationLineRequest request)
    {
        var result = await sender.Send(request.ToCommand(assetOperationId));
        return result.Succeeded
            ? Results.Created($"/api/AssetRevaluations/{assetOperationId}/lines/{result.Value}", result.Value)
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
        var result = await sender.Send(new ExecuteRevaluationCommand(assetOperationId));
        return result.Succeeded ? Results.Ok() : result.ToProblemDetails();
    }
}

public record CreateRevaluationRequest(
    int AssetGroupId,
    AssetRevaluationMeasurementBasis MeasurementBasis,
    AssetAccumulatedAmountsTreatment AccumulatedAmountsTreatment,
    string AppraiserName,
    string ReportNumber,
    DateOnly ReportDate,
    DateOnly? OperationDate = null)
{
    public CreateRevaluationCommand ToCommand() => new(
        AssetGroupId,
        MeasurementBasis,
        AccumulatedAmountsTreatment,
        AppraiserName,
        ReportNumber,
        ReportDate,
        OperationDate);
}

public record AddRevaluationLineRequest(
    int AssetId,
    decimal NewGrossAmount,
    decimal NewAccumulatedDepreciation,
    decimal NewAccumulatedImpairment,
    decimal NewBookValue,
    string? Notes = null)
{
    public AddRevaluationLineCommand ToCommand(int assetOperationId) => new(
        assetOperationId,
        AssetId,
        NewGrossAmount,
        NewAccumulatedDepreciation,
        NewAccumulatedImpairment,
        NewBookValue,
        Notes);
}
