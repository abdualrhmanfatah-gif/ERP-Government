using ERP_Government.Application.Assets.Counts.Commands.CompleteCount;
using ERP_Government.Application.Assets.Counts.Commands.DeleteCountLine;
using ERP_Government.Application.Assets.Counts.Commands.ImportCountLines;
using ERP_Government.Application.Assets.Counts.Commands.RecordCountLine;
using ERP_Government.Application.Assets.Counts.Commands.ReviewCount;
using ERP_Government.Application.Assets.Counts.Commands.StartCount;
using ERP_Government.Application.Assets.Counts.Commands.UpdateCountLine;
using ERP_Government.Application.Assets.Counts.Common;
using ERP_Government.Application.Assets.Counts.Queries.GetCountById;
using ERP_Government.Application.Assets.Counts.Queries.GetCountLines;
using ERP_Government.Application.Assets.Counts.Queries.GetCounts;
using ERP_Government.Application.Assets.Operations.Commands.SubmitOperation;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Web.Infrastructure;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace ERP_Government.Web.Endpoints.Assets;

public class AssetCounts : IEndpointGroup
{
    private const long MaxImportBytes = 5 * 1024 * 1024;

    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/", HandleGetAll)
            .RequireAuthorization(PermissionCodes.AssetCountsView)
            .Produces<PaginatedList<CountListResponse>>()
            .WithName("AssetCounts_GetAll");
        group.MapGet("/lines/import-template", HandleImportTemplate)
            .RequireAuthorization(PermissionCodes.AssetCountsPrepare)
            .Produces(StatusCodes.Status200OK,
                contentType: "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")
            .WithName("AssetCounts_GetImportTemplate");
        group.MapGet("/{assetOperationId:int}", HandleGetById)
            .RequireAuthorization(PermissionCodes.AssetCountsView)
            .Produces<CountDetailResponse>()
            .WithName("AssetCounts_GetById");
        group.MapGet("/{assetOperationId:int}/lines", HandleGetLines)
            .RequireAuthorization(PermissionCodes.AssetCountsView)
            .Produces<PaginatedList<CountLineResponse>>()
            .WithName("AssetCounts_GetLines");
        group.MapPost("/", HandleCreate)
            .RequireAuthorization(PermissionCodes.AssetCountsPrepare)
            .Produces<int>(StatusCodes.Status201Created)
            .WithName("AssetCounts_Create");
        group.MapPost("/{assetOperationId:int}/lines", HandleRecordLine)
            .RequireAuthorization(PermissionCodes.AssetCountsPrepare)
            .Produces<int>(StatusCodes.Status201Created)
            .WithName("AssetCounts_RecordLine");
        group.MapPost("/{assetOperationId:int}/lines/import", HandleImportLines)
            .RequireAuthorization(PermissionCodes.AssetCountsPrepare)
            .DisableAntiforgery()
            .Produces<CountImportResult>()
            .WithName("AssetCounts_ImportLines");
        group.MapPut("/{assetOperationId:int}/lines/{lineId:int}", HandleUpdateLine)
            .RequireAuthorization(PermissionCodes.AssetCountsPrepare)
            .Produces(StatusCodes.Status200OK)
            .WithName("AssetCounts_UpdateLine");
        group.MapDelete("/{assetOperationId:int}/lines/{lineId:int}", HandleDeleteLine)
            .RequireAuthorization(PermissionCodes.AssetCountsPrepare)
            .Produces(StatusCodes.Status204NoContent)
            .WithName("AssetCounts_DeleteLine");
        group.MapPost("/{assetOperationId:int}/submit", HandleSubmit)
            .RequireAuthorization(PermissionCodes.AssetCountsSubmit)
            .Produces<Result>()
            .WithName("AssetCounts_Submit");
        group.MapPost("/{assetOperationId:int}/review", HandleReview)
            .RequireAuthorization(PermissionCodes.AssetCountsReview)
            .Produces<Result>()
            .WithName("AssetCounts_Review");
        group.MapPost("/{assetOperationId:int}/execute", HandleExecute)
            .RequireAuthorization(PermissionCodes.AssetCountsExecute)
            .Produces<Result>()
            .WithName("AssetCounts_Execute");
        group.MapPost("/{assetOperationId:int}/approve", AssetOperationLifecycle.Approve)
            .RequireAuthorization(PermissionCodes.AssetCountsApprove)
            .Produces<Result>()
            .WithName("AssetCounts_Approve");
        group.MapPost("/{assetOperationId:int}/return", AssetOperationLifecycle.Return)
            .RequireAuthorization(PermissionCodes.AssetCountsReturnForCorrection)
            .Produces<Result>()
            .WithName("AssetCounts_Return");
        group.MapPost("/{assetOperationId:int}/cancel", AssetOperationLifecycle.Cancel)
            .RequireAuthorization(PermissionCodes.AssetCountsCancel)
            .Produces<Result>()
            .WithName("AssetCounts_Cancel");
        group.MapPost("/{assetOperationId:int}/reverse", AssetOperationLifecycle.Reverse)
            .RequireAuthorization(PermissionCodes.AssetCountsReverse)
            .Produces<ReverseOperationResponse>(StatusCodes.Status201Created)
            .WithName("AssetCounts_Reverse");
    }

    private static async Task<IResult> HandleGetAll(
        ISender sender,
        string? search = null,
        AssetOperationStatus? status = null,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        int page = 1,
        int pageSize = 20)
    {
        var result = await sender.Send(new GetCountsQuery(
            search, status, fromDate, toDate, page, pageSize));
        return Results.Ok(result);
    }

    private static async Task<IResult> HandleGetById(ISender sender, int assetOperationId)
    {
        var result = await sender.Send(new GetCountByIdQuery(assetOperationId));
        return result.Succeeded ? Results.Ok(result.Value) : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleGetLines(
        ISender sender,
        int assetOperationId,
        string? search = null,
        AssetCountFoundState? foundState = null,
        bool? isMatch = null,
        int? physicalLocationId = null,
        int? assetId = null,
        int page = 1,
        int pageSize = 20)
    {
        var result = await sender.Send(new GetCountLinesQuery(
            assetOperationId, search, foundState, isMatch, physicalLocationId, assetId, page, pageSize));
        return result.Succeeded ? Results.Ok(result.Value) : result.ToProblemDetails();
    }

    private static IResult HandleImportTemplate(ICountLineSpreadsheetTemplate template)
    {
        var bytes = template.Create();
        return Results.File(
            bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            "count-lines-template.xlsx");
    }

    private static async Task<IResult> HandleCreate(ISender sender, StartCountRequest request)
    {
        var result = await sender.Send(request.ToCommand());
        return result.Succeeded
            ? Results.Created($"/api/AssetCounts/{result.Value}", result.Value)
            : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleRecordLine(
        ISender sender,
        int assetOperationId,
        RecordCountLineRequest request)
    {
        var result = await sender.Send(request.ToCommand(assetOperationId));
        return result.Succeeded
            ? Results.Created($"/api/AssetCounts/{assetOperationId}/lines", null)
            : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleUpdateLine(
        ISender sender,
        int assetOperationId,
        int lineId,
        UpdateCountLineRequest request)
    {
        var result = await sender.Send(request.ToCommand(assetOperationId, lineId));
        return result.Succeeded ? Results.Ok() : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleDeleteLine(
        ISender sender,
        int assetOperationId,
        int lineId,
        [FromQuery] byte[] rowVersion)
    {
        var result = await sender.Send(new DeleteCountLineCommand(
            assetOperationId, lineId, rowVersion));
        return result.Succeeded ? Results.NoContent() : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleImportLines(
        ISender sender,
        int assetOperationId,
        [FromForm] IFormFile? file)
    {
        if (file is null || file.Length == 0)
            return ImportFailure(
                ErrorCodes.Assets.CountImportFileRequired, "ملف الاستيراد مطلوب");

        if (file.Length > MaxImportBytes)
            return ImportFailure(
                ErrorCodes.Assets.CountImportFileTooLarge,
                "حجم ملف الاستيراد يتجاوز الحد الأقصى (5 ميغابايت)");

        if (!string.Equals(
                Path.GetExtension(file.FileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
            return ImportFailure(
                ErrorCodes.Assets.CountImportTemplateInvalid,
                "صيغة ملف الاستيراد يجب أن تكون xlsx");

        await using var stream = file.OpenReadStream();
        var result = await sender.Send(new ImportCountLinesCommand(assetOperationId, stream));
        return result.Succeeded ? Results.Ok(result.Value) : result.ToProblemDetails();
    }

    private static IResult ImportFailure(string code, string message) =>
        Result<CountImportResult>.Failure(
            code, ErrorCategory.Validation, message).ToProblemDetails();

    private static async Task<IResult> HandleSubmit(
        ISender sender,
        int assetOperationId,
        SubmitOperationRequest request)
    {
        var result = await sender.Send(new SubmitOperationCommand(assetOperationId, request.RowVersion));
        return result.Succeeded ? Results.Ok() : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleReview(
        ISender sender,
        int assetOperationId,
        ReviewCountRequest request)
    {
        var result = await sender.Send(new ReviewCountCommand(
            assetOperationId, request.RowVersion));
        return result.Succeeded ? Results.Ok() : result.ToProblemDetails();
    }

    private static async Task<IResult> HandleExecute(
        ISender sender,
        int assetOperationId,
        CompleteCountRequest request)
    {
        var result = await sender.Send(new CompleteCountCommand(
            assetOperationId, request.RowVersion));
        return result.Succeeded ? Results.Ok() : result.ToProblemDetails();
    }
}

public record StartCountRequest(
    DateOnly OperationDate,
    AssetCountType CountType,
    int? LocationId = null,
    int? DepartmentId = null,
    string? Notes = null)
{
    public StartCountCommand ToCommand() => new(
        OperationDate, CountType, LocationId, DepartmentId, Notes);
}

public record RecordCountLineRequest(
    int? AssetId,
    string? UnregisteredDescription,
    string? ObservedSerialNumber,
    int? PhysicalLocationId,
    int? PhysicalEmployeeId,
    int? PhysicalDepartmentId,
    AssetCondition? PhysicalCondition,
    AssetCountFoundState FoundState,
    string? DiscrepancyNotes)
{
    public RecordCountLineCommand ToCommand(int assetOperationId) => new(
        assetOperationId,
        AssetId,
        UnregisteredDescription,
        ObservedSerialNumber,
        PhysicalLocationId,
        PhysicalEmployeeId,
        PhysicalDepartmentId,
        PhysicalCondition,
        FoundState,
        DiscrepancyNotes);
}

public record UpdateCountLineRequest(
    byte[] RowVersion,
    string? UnregisteredDescription,
    string? ObservedSerialNumber,
    int? PhysicalLocationId,
    int? PhysicalEmployeeId,
    int? PhysicalDepartmentId,
    AssetCondition? PhysicalCondition,
    AssetCountFoundState FoundState,
    string? DiscrepancyNotes)
{
    public UpdateCountLineCommand ToCommand(int assetOperationId, int lineId) => new(
        assetOperationId,
        lineId,
        RowVersion,
        UnregisteredDescription,
        ObservedSerialNumber,
        PhysicalLocationId,
        PhysicalEmployeeId,
        PhysicalDepartmentId,
        PhysicalCondition,
        FoundState,
        DiscrepancyNotes);
}

public record ReviewCountRequest(byte[] RowVersion);

public record CompleteCountRequest(byte[] RowVersion);
