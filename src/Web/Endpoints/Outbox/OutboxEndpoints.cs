using System.Globalization;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Common.Security;
using ERP_Government.Domain.Common;
using ERP_Government.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ERP_Government.Web.Endpoint.Outbox;

public class OutboxEndpoints : IEndpointGroup
{
    /// <summary>
    /// Deliberately generic. <c>OutboxMessage.ErrorMessage</c> holds the raw
    /// <c>ex.Message</c>, which for a <c>DbUpdateException</c> or a SQL timeout
    /// embeds table, column, constraint, and connection detail. That text is
    /// logged with the message id by <c>OutboxProcessorService</c> and stays
    /// reachable by <c>TraceId</c>, but it is never returned here (FR-014i).
    /// </summary>
    private const string SafeFailureMessage = "تعذّر ترحيل الرسالة بعد استنفاد المحاولات. راجع سجل النظام باستخدام رمز التتبع.";

    public static string? RoutePrefix => "/api/outbox";

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder.MapGet("/status", GetOutboxStatus)
            .Produces<OutboxStatusResponse>()
            .RequireAuthorization(PermissionCodes.BackgroundJobsView);

        groupBuilder.MapPost("/{id:int}/reset", ResetOutboxMessage)
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .RequireAuthorization(PermissionCodes.BackgroundJobsManage);
    }

    private static async Task<IResult> GetOutboxStatus(IApplicationDbContext context, CancellationToken cancellationToken)
    {
        var pendingCount = await context.OutboxMessages
            .CountAsync(m => m.Status == OutboxMessageStatus.Pending, cancellationToken);

        var processingCount = await context.OutboxMessages
            .CountAsync(m => m.Status == OutboxMessageStatus.Processing, cancellationToken);

        var failedCount = await context.OutboxMessages
            .CountAsync(m => m.Status == OutboxMessageStatus.Failed, cancellationToken);

        var oldestPending = await context.OutboxMessages
            .Where(m => m.Status == OutboxMessageStatus.Pending)
            .OrderBy(m => m.CreatedAt)
            .Select(m => m.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        var failedMessages = await context.OutboxMessages
            .Where(m => m.Status == OutboxMessageStatus.Failed)
            .OrderByDescending(m => m.CreatedAt)
            .Select(m => new FailedOutboxMessageDto
            {
                Id = m.Id,
                TypeName = m.TypeName,
                AggregateId = m.AggregateId,
                RetryCount = m.RetryCount,
                ErrorCode = ErrorCodes.Common.OutboxDeliveryFailed,
                Message = SafeFailureMessage,
                TraceId = m.Id.ToString(CultureInfo.InvariantCulture),
                LastAttemptAt = m.LastAttemptAt,
                CreatedAt = m.CreatedAt
            })
            .ToListAsync(cancellationToken);

        var stalledMessages = await context.OutboxMessages
            .Where(m => m.Status == OutboxMessageStatus.Processing
                     && m.LeaseExpiry != null
                     && m.LeaseExpiry < DateTimeOffset.UtcNow)
            .OrderBy(m => m.CreatedAt)
            .Select(m => new StalledOutboxMessageDto
            {
                Id = m.Id,
                TypeName = m.TypeName,
                AggregateId = m.AggregateId,
                LeaseExpiry = m.LeaseExpiry!.Value,
                CreatedAt = m.CreatedAt
            })
            .ToListAsync(cancellationToken);

        var response = new OutboxStatusResponse
        {
            PendingCount = pendingCount,
            ProcessingCount = processingCount,
            FailedCount = failedCount,
            OldestPendingAge = oldestPending == default
                ? null
                : DateTimeOffset.UtcNow - oldestPending,
            FailedMessages = failedMessages,
            StalledMessages = stalledMessages
        };

        return Results.Ok(response);
    }

    private static async Task<IResult> ResetOutboxMessage(int id, IApplicationDbContext context, CancellationToken cancellationToken)
    {
        var message = await context.OutboxMessages
            .FirstOrDefaultAsync(m => m.Id == id, cancellationToken);

        if (message is null)
            return Results.Json(new ProblemDetails
            {
                Status = 404,
                Title = "المورد غير موجود",
                Detail = "Outbox message not found"
            }, statusCode: 404);

        if (message.Status != OutboxMessageStatus.Failed)
            return Results.BadRequest("Only Failed messages can be reset");

        message.Status = OutboxMessageStatus.Pending;
        message.RetryCount = 0;
        message.ErrorMessage = null;
        message.NextRetryAt = null;
        message.LeaseExpiry = null;

        await context.SaveChangesAsync(cancellationToken);

        return Results.NoContent();
    }
}

public class OutboxStatusResponse
{
    public int PendingCount { get; set; }
    public int ProcessingCount { get; set; }
    public int FailedCount { get; set; }
    public TimeSpan? OldestPendingAge { get; set; }
    public List<FailedOutboxMessageDto> FailedMessages { get; set; } = [];
    public List<StalledOutboxMessageDto> StalledMessages { get; set; } = [];
}

public class FailedOutboxMessageDto
{
    public int Id { get; set; }
    public string TypeName { get; set; } = string.Empty;
    public string? AggregateId { get; set; }
    public int RetryCount { get; set; }

    /// <summary>Stable code for the failure. Never the raw exception text.</summary>
    public string ErrorCode { get; set; } = string.Empty;

    /// <summary>Safe Arabic message for the operator. Never the raw exception text.</summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>
    /// The outbox message id, logged alongside the raw exception by
    /// <c>OutboxProcessorService</c>. Quote this to a developer and the
    /// exception can be found; the raw text itself is never returned (FR-014i).
    /// </summary>
    public string TraceId { get; set; } = string.Empty;

    /// <summary>When the last attempt was claimed; null before the first attempt.</summary>
    public DateTimeOffset? LastAttemptAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public class StalledOutboxMessageDto
{
    public int Id { get; set; }
    public string TypeName { get; set; } = string.Empty;
    public string? AggregateId { get; set; }
    public DateTimeOffset LeaseExpiry { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
