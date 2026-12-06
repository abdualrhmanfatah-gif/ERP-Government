using ERP_Government.Application.Assets.Impairments.Commands.AddImpairmentLine;
using ERP_Government.Application.Assets.Impairments.Commands.CreateImpairment;
using ERP_Government.Application.Assets.Impairments.Commands.ExecuteImpairment;
using ERP_Government.Application.Assets.Impairments.Queries.GetImpairment;
using ERP_Government.Application.Assets.Impairments.Queries.GetImpairments;
using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Web.Infrastructure;
using MediatR;

namespace ERP_Government.Web.Endpoints.Assets;

public class AssetImpairments : IEndpointGroup
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/", HandleGetAll)
            .RequireAuthorization(PermissionCodes.AssetImpairmentsView)
            .Produces<PaginatedList<ImpairmentListResponse>>()
            .WithName("AssetImpairments_GetAll");
        group.MapGet("/{assetOperationId:int}", HandleGetById)
            .RequireAuthorization(PermissionCodes.AssetImpairmentsView)
            .Produces<PagedImpairmentDetail>()
            .WithName("AssetImpairments_GetById");
        group.MapPost("/", HandleCreate)
            .RequireAuthorization(PermissionCodes.AssetImpairmentsPrepare)
            .Produces<int>(StatusCodes.Status201Created)
            .WithName("AssetImpairments_Create");
        group.MapPost("/{assetOperationId:int}/lines", HandleAddLine)
            .RequireAuthorization(PermissionCodes.AssetImpairmentsPrepare)
            .Produces<int>(StatusCodes.Status201Created)
            .WithName("AssetImpairments_AddLine");
        group.MapPost("/{assetOperationId:int}/submit", HandleSubmit)
            .RequireAuthorization(PermissionCodes.AssetImpairmentsSubmit)
            .Produces<Result>()
            .WithName("AssetImpairments_Submit");
        group.MapPost("/{assetOperationId:int}/execute", HandleExecute)
            .RequireAuthorization(PermissionCodes.AssetImpairmentsExecute)
            .Produces<Result>()
            .WithName("AssetImpairments_Execute");
        group.MapPost("/{assetOperationId:int}/approve", AssetOperationLifecycle.Approve)
            .RequireAuthorization(PermissionCodes.AssetImpairmentsApprove)
            .Produces<Result>()
            .WithName("AssetImpairments_Approve");
        group.MapPost("/{assetOperationId:int}/return", AssetOperationLifecycle.Return)
            .RequireAuthorization(PermissionCodes.AssetImpairmentsReturnForCorrection)
            .Produces<Result>()
            .WithName("AssetImpairments_Return");
        group.MapPost("/{assetOperationId:int}/cancel", AssetOperationLifecycle.Cancel)
            .RequireAuthorization(PermissionCodes.AssetImpairmentsCancel)
            .Produces<Result>()
            .WithName("AssetImpairments_Cancel");
        group.MapPost("/{assetOperationId:int}/reverse", AssetOperationLifecycle.Reverse)
            .RequireAuthorization(PermissionCodes.AssetImpairmentsReverse)
            .Produces<ReverseOperationResponse>(StatusCodes.Status201Created)
            .WithName("AssetImpairments_Reverse");
    }

    private static async Task<IResult> HandleGetAll(
        ISender sender,
        string? search = null,
        string? status = null,
        string? action = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        int page = 1,
        int pageSize = 20)
    {
        var result = await sender.Send(new GetImpairmentsQuery(
            search, status, action, fromDate, toDate, page, pageSize));
        return Results.Ok(result);
    }

    private static async Task<IResult> HandleGetById(
        ISender sender,
        int assetOperationId,
        int linePage = 1,
        int linePageSize = 50)
    {
        var result = await sender.Send(new GetImpairmentQuery(assetOperationId, linePage, linePageSize));
        return result.Succeeded ? Results.Ok(result.Value) : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleCreate(ISender sender, CreateImpairmentRequest request)
    {
        var result = await sender.Send(request.ToCommand());
        if (!result.Succeeded)
            return result.ToProblemDetails();

        var created = result.Value!;
        return Results.Created($"/api/AssetImpairments/{created.AssetOperationId}", created.AssetOperationId);
    }

    private static async Task<IResult> HandleAddLine(
        ISender sender,
        int assetOperationId,
        AddImpairmentLineRequest request)
    {
        var result = await sender.Send(request.ToCommand(assetOperationId));
        return result.Succeeded
            ? Results.Created($"/api/AssetImpairments/{assetOperationId}/lines/{result.Value}", result.Value)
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
        var result = await sender.Send(new ExecuteImpairmentCommand(assetOperationId));
        return result.Succeeded ? Results.Ok() : result.ToProblemDetails();
    }
}

public record CreateImpairmentRequest(
    AssetImpairmentAction ImpairmentAction,
    AssetImpairmentAssessmentBasis AssessmentBasis,
    string AssessorName,
    string ReportNumber,
    DateOnly ReportDate,
    DateOnly? OperationDate = null)
{
    public CreateImpairmentCommand ToCommand() => new(
        ImpairmentAction,
        AssessmentBasis,
        AssessorName,
        ReportNumber,
        ReportDate,
        OperationDate);
}

public record AddImpairmentLineRequest(
    int AssetId,
    decimal Amount,
    decimal RecoverableAmount,
    decimal? RecoveryCeiling,
    string Reason,
    string? Notes = null)
{
    public AddImpairmentLineCommand ToCommand(int assetOperationId) => new(
        assetOperationId,
        AssetId,
        Amount,
        RecoverableAmount,
        RecoveryCeiling,
        Reason,
        Notes);
}
