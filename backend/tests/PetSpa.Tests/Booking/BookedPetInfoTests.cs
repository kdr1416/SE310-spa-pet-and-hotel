using System.Text.Json;
using PetSpa.Api.Services.Booking;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Enums;
using Xunit;

namespace PetSpa.Tests.Booking;

public sealed class BookedPetInfoTests
{
    private static readonly List<HeSoCanNang> Bands =
    [
        new() { Id = 1, MaSize = SizeBand.S, CanNangTu = 0m, CanNangDen = 5m },
        new() { Id = 2, MaSize = SizeBand.M, CanNangTu = 5m, CanNangDen = 15m },
        new() { Id = 3, MaSize = SizeBand.L, CanNangTu = 15m, CanNangDen = 25m }
    ];

    [Theory] // AC15
    [InlineData("""{"thuCung":[{"maChiTietDon":7,"sizeCamKet":"L"}]}""", 6, "L")]
    [InlineData("""{"ghiChu":"đơn cũ"}""", 6, "M")]
    [InlineData("{hỏng", 6, "M")]
    [InlineData("""{"thuCung":[{"maChiTietDon":8,"sizeCamKet":"L"}]}""", 6, "M")]
    [InlineData(null, 40, null)]
    [InlineData("""{"thuCung":[{"maChiTietDon":7,"sizeCamKet":"L"}]}""", 40, "L")]
    public void ExpectedSize_FollowsCheckinOrder(string? snapshot, int weight, string? expected) =>
        Assert.Equal(expected, BookedPetInfo.ExpectedSize(Pet(snapshot, weight), Bands));

    [Fact]
    public void ExpectedSize_IsNullAfterCheckin() =>
        Assert.Null(BookedPetInfo.ExpectedSize(Pet(null, 6, checkedIn: true), Bands));

    [Fact]
    public void ExpectedSize_FallsBackToPetSizeChotThenActiveServiceSizeChot()
    {
        Assert.Equal("L", BookedPetInfo.ExpectedSize(Pet(null, 6, sizeChot: SizeBand.L), Bands));

        var petWithServiceSizes = Pet(null, 6);
        petWithServiceSizes.DichVuTrongDonChiTietDonItems.Add(new DichVuTrongDon
        {
            Id = 1,
            TrangThai = OrderServiceState.HUY,
            SizeChot = SizeBand.S
        });
        petWithServiceSizes.DichVuTrongDonChiTietDonItems.Add(new DichVuTrongDon
        {
            Id = 2,
            TrangThai = OrderServiceState.CHO_THUC_HIEN,
            SizeChot = SizeBand.L
        });
        Assert.Equal("L", BookedPetInfo.ExpectedSize(petWithServiceSizes, Bands));
    }

    [Theory] // AC16
    [InlineData("sữa", "thịt gà", "thịt gà")]
    [InlineData("Sữa", " sữa ", null)]
    [InlineData(null, "thịt gà", "thịt gà")]
    [InlineData("sữa", "  ", null)]
    public void BookingAllergy_OnlyWhenItAddsInformation(string? profile, string note, string? expected) =>
        Assert.Equal(expected, BookedPetInfo.BookingAllergy(Pet(AllergySnapshot(note), 6, profileAllergy: profile)));

    private static string AllergySnapshot(string note) =>
        $$"""{"thuCung":[{"maChiTietDon":7,"ghiChuDiUng":{{JsonSerializer.Serialize(note)}}}]}""";

    private static ChiTietDon Pet(
        string? snapshot,
        decimal declaredWeight,
        SizeBand? sizeChot = null,
        bool checkedIn = false,
        string? profileAllergy = null) => new()
        {
            Id = 7,
            CanNangKhaiBao = declaredWeight,
            SizeChot = sizeChot,
            CheckInAt = checkedIn ? DateTimeOffset.UtcNow : null,
            DonDatLich = new DonDatLich { Id = 1, ChinhSachSnapshot = snapshot! },
            ThuCung = new ThuCung { Id = 1, LoaiPet = PetType.CHO, GhiChuDiUng = profileAllergy }
        };
}
