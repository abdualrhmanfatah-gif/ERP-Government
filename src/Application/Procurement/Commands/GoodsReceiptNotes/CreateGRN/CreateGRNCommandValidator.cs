namespace ERP_Government.Application.Procurement.Commands.GoodsReceiptNotes.CreateGRN;

public class CreateGRNCommandValidator : AbstractValidator<CreateGRNCommand>
{
    public CreateGRNCommandValidator()
    {
        RuleFor(x => x.GRNDate)
            .NotEmpty().WithMessage("GRN date is required.");

        RuleFor(x => x.PurchaseOrderId)
            .GreaterThan(0).WithMessage("Purchase order is required.");

        RuleFor(x => x.WarehouseId)
            .GreaterThan(0).WithMessage("Warehouse is required.");

        RuleFor(x => x.Details)
            .NotEmpty().WithMessage("At least one line item is required.");

        RuleForEach(x => x.Details).ChildRules(line =>
        {
            line.RuleFor(l => l.PurchaseOrderDetailId)
                .GreaterThan(0).WithMessage("Purchase order detail is required.");

            line.RuleFor(l => l.ItemId)
                .GreaterThan(0).WithMessage("Item is required.");

            line.RuleFor(l => l.UnitId)
                .GreaterThan(0).WithMessage("Unit is required.");

            line.RuleFor(l => l.ReceivedQuantity)
                .GreaterThan(0).WithMessage("Received quantity must be greater than zero.");
        });
    }
}
