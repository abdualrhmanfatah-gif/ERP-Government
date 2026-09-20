using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Application.Parties.Common;
using ERP_Government.Domain.Procurement.Enums;

namespace ERP_Government.Application.Procurement.Commands.GoodsReceiptNotes.RejectGRN;

public class RejectGRNCommandHandler(
    IApplicationDbContext context,
    IDocumentStatusLogger statusLogger,
    IUser user) : IRequestHandler<RejectGRNCommand, Result>
{
    public async Task<Result> Handle(RejectGRNCommand request, CancellationToken cancellationToken)
    {
        if (user.Id is not int userId)
            return Result.Failure(["User identity is required for this operation."]);

        var entity = await context.GoodsReceiptNotes.FindAsync(request.Id, cancellationToken);
        if (entity is null)
            return Result.Failure(["Goods receipt note not found."]);

        if (entity.Status != GRNStatus.Draft)
            return Result.Failure(["Only draft GRNs can be rejected."]);

        var previousStatus = entity.Status;
        entity.Status = GRNStatus.Rejected;
        entity.Notes = request.Notes;
        entity.LastModified = DateTimeOffset.UtcNow;

        await statusLogger.LogAsync(
            "goodsreceiptnotes",
            entity.Id,
            previousStatus.ToString(),
            GRNStatus.Rejected.ToString(),
            userId,
            request.Notes,
            cancellationToken);

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
