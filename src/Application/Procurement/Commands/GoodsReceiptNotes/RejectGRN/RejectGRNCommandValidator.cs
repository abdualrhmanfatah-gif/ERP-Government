namespace ERP_Government.Application.Procurement.Commands.GoodsReceiptNotes.RejectGRN;

public class RejectGRNCommandValidator : AbstractValidator<RejectGRNCommand>
{
    public RejectGRNCommandValidator()
    {
        RuleFor(x => x.Id)
            .GreaterThan(0).WithMessage("Invalid GRN ID.");
    }
}
