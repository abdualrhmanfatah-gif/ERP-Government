using ERP_Government.Application.Assets.Assets.Queries.GetAssetById;
using ERP_Government.Application.Common.Errors;
using ERP_Government.Application.Common.Interfaces;
using ERP_Government.Domain.Common;
using ERP_Government.Application.UnitTests.Accounting;
using ERP_Government.Domain.Assets.Entities;
using ERP_Government.Domain.Assets.Enums;
using ERP_Government.Domain.Security.Entities;
using Moq;
using NUnit.Framework;
using Shouldly;

namespace ERP_Government.Application.UnitTests.Assets.Assets.Queries.GetAssetById;

[TestFixture]
public class GetAssetByIdQueryTests
{
    private GetAssetByIdQueryHandler _handler = null!;
    private Mock<IApplicationDbContext> _contextMock = null!;
    private Mock<IAssetValuationService> _valuationServiceMock = null!;

    [SetUp]
    public void SetUp()
    {
        _contextMock = new Mock<IApplicationDbContext>();
        _valuationServiceMock = new Mock<IAssetValuationService>();
        _valuationServiceMock
            .Setup(s => s.GetValueAsync(It.IsAny<int>(), It.IsAny<DateOnly?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AssetValuation(
                HasRecognizedSource: true,
                RegistrationSource: null,
                InitialRecognitionDate: null,
                BaseCurrencyId: null,
                GrossRegistrationAmount: 1500m,
                NetCostAddition: 0,
                NetRevaluation: 0,
                AccumulatedDepreciation: 0,
                AccumulatedImpairment: 0,
                CurrentValue: 1500m,
                LastDepreciationDate: null,
                IsFullyDepreciated: false,
                HasPendingPosting: false));
        _handler = new GetAssetByIdQueryHandler(_contextMock.Object, _valuationServiceMock.Object);
    }

    [Test]
    public async Task Handle_AssetExists_ReturnsDetailResponse()
    {
        var asset = new Asset
        {
            Id = 1, Code = "AST-000001", Name = "Printer HP", Description = "Laser printer",
            Status = AssetAssetStatus.Active, AssetGroupId = 1, DepreciationStartDate = new DateOnly(2025, 2, 1), IsActive = true, RowVersion = [1, 2, 3, 4, 5, 6, 7, 8],
            Created = DateTimeOffset.UtcNow, LastModified = DateTimeOffset.UtcNow,
            AssetGroup = new AssetGroup { Id = 1, Code = "GRP-001", Name = "Office Equipment" }
        };

        _contextMock.Setup(c => c.Assets).Returns(new List<Asset> { asset }.AsQueryable().BuildMockForAsync().Object);
        _contextMock.Setup(c => c.AssetAttributeValues).Returns(new List<AssetAttributeValue>().AsQueryable().BuildMockForAsync().Object);
        _contextMock.Setup(c => c.Users).Returns(new List<User>().AsQueryable().BuildMockForAsync().Object);

        var result = await _handler.Handle(new GetAssetByIdQuery(1), CancellationToken.None);

        result.Succeeded.ShouldBeTrue();
        result.Value.ShouldNotBeNull();
        result.Value!.Code.ShouldBe("AST-000001");
        result.Value.Name.ShouldBe("Printer HP");
        result.Value.Description.ShouldBe("Laser printer");
        result.Value.Status.ShouldBe("Active");
        result.Value.AssetGroupName.ShouldBe("Office Equipment");

        // The card stores no balance: every amount arrives through the derived
        // valuation snapshot (FR-005).
        result.Value.Valuation.ShouldNotBeNull();
        result.Value.Valuation!.GrossRegistrationAmount.ShouldBe(1500m);
        result.Value.Valuation.CurrentValue.ShouldBe(1500m);
        result.Value.Valuation.HasRecognizedSource.ShouldBeTrue();
    }

    [Test]
    public async Task Handle_AssetNotFound_ReturnsNotFoundFailure()
    {
        _contextMock.Setup(c => c.Assets).Returns(new List<Asset>().AsQueryable().BuildMockForAsync().Object);

        var result = await _handler.Handle(new GetAssetByIdQuery(999), CancellationToken.None);

        result.Succeeded.ShouldBeFalse();
        result.Code.ShouldBe(ErrorCodes.Assets.AssetNotFound);
    }
}
