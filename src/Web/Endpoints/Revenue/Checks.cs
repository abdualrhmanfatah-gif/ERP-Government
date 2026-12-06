using ERP_Government.Application.Common.Models;
using ERP_Government.Application.Common.Security;
using ERP_Government.Application.Revenue.Commands.Checks.BounceCheck;
using ERP_Government.Application.Revenue.Commands.Checks.ClearCheck;
using ERP_Government.Application.Revenue.Commands.Checks.ReplaceCheck;
using ERP_Government.Application.Revenue.Common.DTOs;
using ERP_Government.Application.Revenue.Queries.Checks.GetCheckById;
using ERP_Government.Application.Revenue.Queries.Checks.GetChecks;
using ERP_Government.Web.Infrastructure;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace ERP_Government.Web.Endpoints.Revenue;

public class Checks : IEndpointGroup
{
    public static string? RoutePrefix => "/api/Revenue/Checks";

    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet("/", HandleGetAll)
            .RequireAuthorization(PermissionCodes.ChecksView)
            .Produces<List<CheckDto>>();
        group.MapGet("/{id:int}", HandleGetById)
            .RequireAuthorization(PermissionCodes.ChecksView)
            .Produces<CheckDetailDto>()
            .Produces(StatusCodes.Status404NotFound);
        group.MapPost("/{id:int}/clear", HandleClear)
            .RequireAuthorization(PermissionCodes.ChecksClear)
            .Produces<Result>();
        group.MapPost("/{id:int}/bounce", HandleBounce)
            .RequireAuthorization(PermissionCodes.ChecksBounce)
            .Produces<Result>();
        group.MapPost("/{id:int}/replace", HandleReplace)
            .RequireAuthorization(PermissionCodes.ChecksReplace)
            .Produces<Result>();
    }

    private static async Task<IResult> HandleGetAll(
        ISender sender,
        [AsParameters] GetChecksQuery query)
    {
        var result = await sender.Send(query);
        return result.Succeeded ? Results.Ok(result.Value) : Results.BadRequest(result.Errors);
    }

    private static async Task<IResult> HandleGetById(ISender sender, int id)
    {
        var result = await sender.Send(new GetCheckByIdQuery { Id = id });
        return result.Succeeded ? Results.Ok(result.Value) : Results.NotFound(result.Errors);
    }

    private static async Task<IResult> HandleClear(
        ISender sender,
        int id,
        ClearCheckCommand command)
    {
        if (id != command.Id)
            return Results.BadRequest(Result.Failure(["Route ID does not match command ID."]));

        var result = await sender.Send(command);
        return result.Succeeded ? Results.Ok(result) : Results.BadRequest(result);
    }

    private static async Task<IResult> HandleBounce(
        ISender sender,
        int id,
        BounceCheckCommand command)
    {
        if (id != command.Id)
            return Results.BadRequest(Result.Failure(["Route ID does not match command ID."]));

        var result = await sender.Send(command);
        return result.Succeeded ? Results.Ok(result) : Results.BadRequest(result);
    }

    private static async Task<IResult> HandleReplace(
        ISender sender,
        int id,
        ReplaceCheckCommand command)
    {
        if (id != command.CheckId)
            return Results.BadRequest(Result.Failure(["Route ID does not match command ID."]));

        var result = await sender.Send(command);
        return result.Succeeded ? Results.Ok(result) : Results.BadRequest(result);
    }
}
