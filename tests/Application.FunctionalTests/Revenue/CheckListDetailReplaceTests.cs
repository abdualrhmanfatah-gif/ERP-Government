using ERP_Government.Application.Revenue.Commands.Checks.BounceCheck;
using ERP_Government.Application.Revenue.Commands.Checks.ReplaceCheck;
using ERP_Government.Application.Revenue.Commands.ReceiptVouchers.ApproveReceiptVoucher;
using ERP_Government.Application.Revenue.Commands.ReceiptVouchers.CreateReceiptVoucher;
using ERP_Government.Application.Revenue.Common.DTOs;
using ERP_Government.Application.Revenue.Queries.Checks.GetCheckById;
using ERP_Government.Application.Revenue.Queries.Checks.GetChecks;
using ERP_Government.Application.Revenue.Queries.ReceiptVouchers.GetReceiptVoucherById;
using ERP_Government.Domain.Revenue.Entities;
using ERP_Government.Domain.Revenue.Enums;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.FunctionalTests.Revenue;

[TestFixture]
public class CheckListDetailReplaceTests : TestBase
{
    private async Task<(int VoucherId, int CheckId)> CreateApprovedCheckVoucher(
        string checkNumber,
        decimal amount = 50000m)
    {
        var createResult = await TestApp.SendAsync(new CreateReceiptVoucherCommand
        {
            VoucherDate = DateOnly.FromDateTime(DateTime.Today),
            PartyId = 1,
            PaymentMethod = PaymentMethod.Check,
            ReceivedFrom = "Test Party",
            Lines =
            [
                new CreateReceiptVoucherLineDto
                {
                    RevenueAccountId = 1,
                    Amount = amount
                }
            ],
            Checks =
            [
                new CreateCheckDto
                {
                    BankName = "Al Rajhi Bank",
                    CheckNumber = checkNumber,
                    CheckDate = DateOnly.FromDateTime(DateTime.Today),
                    Amount = amount
                }
            ]
        });
        createResult.Succeeded.ShouldBeTrue();
        var voucherId = createResult.Value!.Id;

        var voucher = await TestApp.SendAsync(new GetReceiptVoucherByIdQuery { Id = voucherId });
        await TestApp.SendAsync(new ApproveReceiptVoucherCommand
        {
            Id = voucherId,
            Reason = "Approved for test",
            RowVersion = voucher.Value!.RowVersion
        });

        voucher = await TestApp.SendAsync(new GetReceiptVoucherByIdQuery { Id = voucherId });
        var checkId = voucher.Value!.Checks.First(c => c.CheckNumber == checkNumber).Id;
        return (voucherId, checkId);
    }

    private async Task<int> CreateBouncedCheck(string checkNumber)
    {
        var (_, checkId) = await CreateApprovedCheckVoucher(checkNumber);
        var check = (await TestApp.FindAsync<Check>(checkId))!;
        var bounce = await TestApp.SendAsync(new BounceCheckCommand
        {
            Id = checkId,
            BouncedAt = DateTimeOffset.UtcNow,
            Reason = "Insufficient funds",
            RowVersion = check.RowVersion
        });
        bounce.Succeeded.ShouldBeTrue();
        return checkId;
    }

    [Test]
    public async Task GetChecks_DateRangeAndStatusFilter_ShouldReturnMatchingChecks()
    {
        await TestApp.RunAsAdministratorAsync();

        var (_, checkId) = await CreateApprovedCheckVoucher("LST001", 45000m);
        var today = DateOnly.FromDateTime(DateTime.Today);

        var underCollection = await TestApp.SendAsync(new GetChecksQuery
        {
            From = today,
            To = today,
            Status = CheckStatus.UnderCollection
        });
        underCollection.Succeeded.ShouldBeTrue();
        underCollection.Value!.ShouldContain(c => c.Id == checkId);

        var cleared = await TestApp.SendAsync(new GetChecksQuery
        {
            From = today,
            To = today,
            Status = CheckStatus.Cleared
        });
        cleared.Succeeded.ShouldBeTrue();
        cleared.Value!.ShouldNotContain(c => c.Id == checkId);

        var outsideRange = await TestApp.SendAsync(new GetChecksQuery
        {
            From = today.AddDays(-10),
            To = today.AddDays(-1)
        });
        outsideRange.Succeeded.ShouldBeTrue();
        outsideRange.Value!.ShouldNotContain(c => c.Id == checkId);
    }

    [Test]
    public async Task GetCheckById_ExistingCheck_ShouldReturnDetail()
    {
        await TestApp.RunAsAdministratorAsync();

        var (_, checkId) = await CreateApprovedCheckVoucher("DTL001", 32000m);

        var result = await TestApp.SendAsync(new GetCheckByIdQuery { Id = checkId });
        result.Succeeded.ShouldBeTrue();
        result.Value!.CheckId.ShouldBe(checkId);
        result.Value.CheckNumber.ShouldBe("DTL001");
        result.Value.Amount.ShouldBe(32000m);
        result.Value.Status.ShouldBe(CheckStatus.UnderCollection);
    }

    [Test]
    public async Task GetCheckById_MissingCheck_ShouldFail()
    {
        await TestApp.RunAsAdministratorAsync();

        var result = await TestApp.SendAsync(new GetCheckByIdQuery { Id = int.MaxValue });
        result.Succeeded.ShouldBeFalse();
        result.Errors.ShouldContain(e => e.Contains("not found"));
    }

    [Test]
    public async Task ReplaceCheck_BouncedWithCash_ShouldCreateReplacementVoucher()
    {
        await TestApp.RunAsAdministratorAsync();

        var checkId = await CreateBouncedCheck("RPL001");
        var check = (await TestApp.FindAsync<Check>(checkId))!;

        var result = await TestApp.SendAsync(new ReplaceCheckCommand
        {
            CheckId = checkId,
            PaymentMethod = PaymentMethod.Cash,
            VoucherDate = DateOnly.FromDateTime(DateTime.Today),
            RowVersion = check.RowVersion
        });
        result.Succeeded.ShouldBeTrue();

        check = (await TestApp.FindAsync<Check>(checkId))!;
        check.ReplacementVoucherId.ShouldNotBeNull();

        var replacement = await TestApp.SendAsync(new GetReceiptVoucherByIdQuery
        {
            Id = check.ReplacementVoucherId!.Value
        });
        replacement.Succeeded.ShouldBeTrue();
        replacement.Value!.PaymentMethod.ShouldBe(PaymentMethod.Cash);
        replacement.Value.TotalAmount.ShouldBe(50000m);
    }

    [Test]
    public async Task ReplaceCheck_BouncedWithCheck_ShouldCreateNewUnderCollectionCheck()
    {
        await TestApp.RunAsAdministratorAsync();

        var checkId = await CreateBouncedCheck("RPL002");
        var check = (await TestApp.FindAsync<Check>(checkId))!;

        var result = await TestApp.SendAsync(new ReplaceCheckCommand
        {
            CheckId = checkId,
            PaymentMethod = PaymentMethod.Check,
            VoucherDate = DateOnly.FromDateTime(DateTime.Today),
            CheckDetails = new CreateCheckDto
            {
                BankName = "Al Rajhi Bank",
                CheckNumber = "RPL002-NEW",
                CheckDate = DateOnly.FromDateTime(DateTime.Today),
                Amount = 50000m
            },
            RowVersion = check.RowVersion
        });
        result.Succeeded.ShouldBeTrue();

        var checks = await TestApp.SendAsync(new GetChecksQuery
        {
            From = DateOnly.FromDateTime(DateTime.Today),
            To = DateOnly.FromDateTime(DateTime.Today)
        });
        checks.Value!.ShouldContain(c => c.CheckNumber == "RPL002-NEW"
            && c.Status == CheckStatus.UnderCollection);
    }

    [Test]
    public async Task ReplaceCheck_AlreadyReplaced_ShouldReject()
    {
        await TestApp.RunAsAdministratorAsync();

        var checkId = await CreateBouncedCheck("RPL003");
        var check = (await TestApp.FindAsync<Check>(checkId))!;

        var first = await TestApp.SendAsync(new ReplaceCheckCommand
        {
            CheckId = checkId,
            PaymentMethod = PaymentMethod.Cash,
            VoucherDate = DateOnly.FromDateTime(DateTime.Today),
            RowVersion = check.RowVersion
        });
        first.Succeeded.ShouldBeTrue();

        check = (await TestApp.FindAsync<Check>(checkId))!;
        var second = await TestApp.SendAsync(new ReplaceCheckCommand
        {
            CheckId = checkId,
            PaymentMethod = PaymentMethod.Cash,
            VoucherDate = DateOnly.FromDateTime(DateTime.Today),
            RowVersion = check.RowVersion
        });
        second.Succeeded.ShouldBeFalse();
        second.Errors.ShouldContain(e => e.Contains("already been replaced"));
    }
}
