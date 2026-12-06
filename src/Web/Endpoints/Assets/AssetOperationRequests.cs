using ERP_Government.Application.Assets.Operations.Commands.ApproveOperation;
using ERP_Government.Application.Assets.Operations.Commands.CancelOperation;
using ERP_Government.Application.Assets.Operations.Commands.ReturnOperationForCorrection;
using ERP_Government.Application.Assets.Operations.Commands.ReverseOperation;
using ERP_Government.Application.Common.Models;
using ERP_Government.Web.Infrastructure;
using MediatR;

namespace ERP_Government.Web.Endpoints.Assets;

/// <summary>
/// Shared lifecycle request bodies. Every type group accepts the same shapes and forwards
/// them to the existing lifecycle commands; <c>rowVersion</c> is mandatory on every body.
/// </summary>
public record SubmitOperationRequest(byte[] RowVersion);

public record ApproveOperationRequest(byte[] RowVersion, string? Comments);

public record ReturnOperationRequest(byte[] RowVersion, string Reason);

public record CancelOperationRequest(byte[] RowVersion, string Reason);

public record ReverseOperationRequest(byte[] RowVersion, DateOnly EffectiveDate, string Reason);

public record ReverseOperationResponse(int AssetOperationId);

/// <summary>
/// The lifecycle transitions every type group shares. The routes stay on the type group
/// so the exact <c>{Type}.{Action}</c> policy applies; the command re-checks the loaded
/// operation's real type, so an id from another type cannot borrow this policy.
/// </summary>
public static class AssetOperationLifecycle
{
    public static async Task<IResult> Approve(
        ISender sender,
        int assetOperationId,
        ApproveOperationRequest request)
    {
        var result = await sender.Send(new ApproveOperationCommand(
            assetOperationId, request.RowVersion, request.Comments));
        return result.Succeeded ? Results.Ok() : result.ToProblemDetails();
    }

    public static async Task<IResult> Return(
        ISender sender,
        int assetOperationId,
        ReturnOperationRequest request)
    {
        var result = await sender.Send(new ReturnOperationForCorrectionCommand(
            assetOperationId, request.RowVersion, request.Reason));
        return result.Succeeded ? Results.Ok() : result.ToProblemDetails();
    }

    public static async Task<IResult> Cancel(
        ISender sender,
        int assetOperationId,
        CancelOperationRequest request)
    {
        var result = await sender.Send(new CancelOperationCommand(
            assetOperationId, request.RowVersion, request.Reason));
        return result.Succeeded ? Results.Ok() : result.ToProblemDetails();
    }

    public static async Task<IResult> Reverse(
        ISender sender,
        int assetOperationId,
        ReverseOperationRequest request)
    {
        var result = await sender.Send(new ReverseOperationCommand(
            assetOperationId, request.RowVersion, request.EffectiveDate, request.Reason));

        if (!result.Succeeded)
            return result.ToProblemDetails();

        var reversalId = result.Value;
        return Results.Created(
            $"/api/AssetOperations/{reversalId}",
            new ReverseOperationResponse(reversalId));
    }
}
