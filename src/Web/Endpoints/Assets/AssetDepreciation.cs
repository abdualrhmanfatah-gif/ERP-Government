using ERP_Government.Application.Assets.Depreciation.Commands.PostDepreciation;
using ERP_Government.Application.Assets.Depreciation.Commands.PreviewDepreciation;
using ERP_Government.Application.Assets.Depreciation.Commands.RunDepreciation;
using ERP_Government.Application.Assets.Depreciation.Common;
using ERP_Government.Application.Assets.Depreciation.Queries.GetDepreciationLines;
using ERP_Government.Application.Assets.Depreciation.Queries.GetDepreciationRun;
using ERP_Government.Application.Assets.Depreciation.Queries.GetDepreciationRuns;
using ERP_Government.Application.Assets.Depreciation.Queries.GetDepreciationSchedule;
using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Web.Infrastructure;
using MediatR;

namespace ERP_Government.Web.Endpoints.Assets;

public class AssetDepreciation : IEndpointGroup
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/", HandleGetAll)
            .RequireAuthorization(PermissionCodes.AssetDepreciationView)
            .Produces<PaginatedList<DepreciationRunListResponse>>()
            .WithName("AssetDepreciation_GetAll");
        group.MapGet("/{assetOperationId:int}", HandleGetById)
            .RequireAuthorization(PermissionCodes.AssetDepreciationView)
            .Produces<DepreciationRunResponse>()
            .WithName("AssetDepreciation_GetById");
        group.MapGet("/{assetOperationId:int}/lines", HandleGetLines)
            .RequireAuthorization(PermissionCodes.AssetDepreciationView)
            .Produces<PaginatedList<DepreciationLineResponse>>()
            .WithName("AssetDepreciation_GetLines");
        group.MapGet("/schedules/asset/{assetId:int}", HandleGetSchedule)
            .RequireAuthorization(PermissionCodes.AssetDepreciationView)
            .Produces<DepreciationScheduleResponse>()
            .WithName("AssetDepreciation_GetSchedule");
        group.MapPost("/", HandleRun)
            .RequireAuthorization(PermissionCodes.AssetDepreciationRun)
            .Produces<RunDepreciationResult>()
            .WithName("AssetDepreciation_Run");
        group.MapPost("/preview", HandlePreview)
            .RequireAuthorization(PermissionCodes.AssetDepreciationRun)
            .Produces<PreviewDepreciationResult>()
            .WithName("AssetDepreciation_Preview");
        group.MapPost("/{assetOperationId:int}/submit", HandleSubmit)
            .RequireAuthorization(PermissionCodes.AssetDepreciationSubmit)
            .Produces<Result>()
            .WithName("AssetDepreciation_Submit");
        // Depreciation posts through PostDepreciationCommand; the .Execute policy is unused (D11).
        group.MapPost("/{assetOperationId:int}/execute", HandleExecute)
            .RequireAuthorization(PermissionCodes.AssetDepreciationPost)
            .Produces<Result>()
            .WithName("AssetDepreciation_Execute");
        group.MapPost("/{assetOperationId:int}/approve", AssetOperationLifecycle.Approve)
            .RequireAuthorization(PermissionCodes.AssetDepreciationApprove)
            .Produces<Result>()
            .WithName("AssetDepreciation_Approve");
        group.MapPost("/{assetOperationId:int}/return", AssetOperationLifecycle.Return)
            .RequireAuthorization(PermissionCodes.AssetDepreciationReturnForCorrection)
            .Produces<Result>()
            .WithName("AssetDepreciation_Return");
        group.MapPost("/{assetOperationId:int}/cancel", AssetOperationLifecycle.Cancel)
            .RequireAuthorization(PermissionCodes.AssetDepreciationCancel)
            .Produces<Result>()
            .WithName("AssetDepreciation_Cancel");
        group.MapPost("/{assetOperationId:int}/reverse", AssetOperationLifecycle.Reverse)
            .RequireAuthorization(PermissionCodes.AssetDepreciationReverse)
            .Produces<ReverseOperationResponse>(StatusCodes.Status201Created)
            .WithName("AssetDepreciation_Reverse");
    }

    private static async Task<IResult> HandleGetAll(
        ISender sender,
        string? search = null,
        string? status = null,
        int? fiscalPeriodId = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        int page = 1,
        int pageSize = 20)
    {
        AssetOperationStatus? parsedStatus =
            Enum.TryParse<AssetOperationStatus>(status, ignoreCase: true, out var value) ? value : null;

        var result = await sender.Send(new GetDepreciationRunsQuery(
            search, parsedStatus, fiscalPeriodId, fromDate, toDate, page, pageSize));
        return Results.Ok(result);
    }

    private static async Task<IResult> HandleGetById(ISender sender, int assetOperationId)
    {
        var result = await sender.Send(new GetDepreciationRunQuery(assetOperationId));
        return result.Succeeded ? Results.Ok(result.Value) : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleGetLines(
        ISender sender,
        int assetOperationId,
        int page = 1,
        int pageSize = 50)
    {
        var result = await sender.Send(new GetDepreciationLinesQuery(assetOperationId, page, pageSize));
        return result.Succeeded ? Results.Ok(result.Value) : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleGetSchedule(
        ISender sender,
        int assetId,
        DateOnly? asOfDate = null)
    {
        var result = await sender.Send(new GetDepreciationScheduleQuery(assetId, asOfDate));
        return result.Succeeded ? Results.Ok(result.Value) : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleRun(ISender sender, RunDepreciationRequest request)
    {
        var result = await sender.Send(request.ToCommand());
        return result.Succeeded ? Results.Ok(result.Value) : result.ToProblemDetails();
    }

    private static async Task<IResult> HandlePreview(ISender sender, PreviewDepreciationRequest request)
    {
        var result = await sender.Send(request.ToCommand());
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
        var result = await sender.Send(new PostDepreciationCommand(assetOperationId));
        return result.Succeeded ? Results.Ok() : result.ToProblemDetails();
    }
}

public record DepreciationUnitsRequest(int AssetId, decimal UnitsUsed, decimal RemainingUnitsBefore)
{
    public DepreciationUnitsInput ToInput() => new(AssetId, UnitsUsed, RemainingUnitsBefore);
}

public record RunDepreciationRequest(
    int? AssetOperationId,
    DateOnly PeriodFrom,
    DateOnly PeriodTo,
    MissedPeriodsPolicy? MissedPeriodsPolicy = null,
    int? AssetGroupId = null,
    IReadOnlyList<DepreciationUnitsRequest>? Units = null,
    int BatchSize = 1000)
{
    public RunDepreciationCommand ToCommand() => new(
        AssetOperationId,
        PeriodFrom,
        PeriodTo,
        MissedPeriodsPolicy,
        AssetGroupId,
        Units?.Select(u => u.ToInput()).ToList(),
        BatchSize);
}

public record PreviewDepreciationRequest(
    DateOnly PeriodFrom,
    DateOnly PeriodTo,
    MissedPeriodsPolicy? MissedPeriodsPolicy = null,
    int? AssetGroupId = null,
    IReadOnlyList<DepreciationUnitsRequest>? Units = null)
{
    public PreviewDepreciationCommand ToCommand() => new(
        PeriodFrom,
        PeriodTo,
        MissedPeriodsPolicy,
        AssetGroupId,
        Units?.Select(u => u.ToInput()).ToList());
}
