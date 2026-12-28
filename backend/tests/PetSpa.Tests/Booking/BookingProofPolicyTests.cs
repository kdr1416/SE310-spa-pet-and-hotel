using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Booking;
using PetSpa.Core.DTOs.Availability;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Enums;
using PetSpa.Tests.Infrastructure;

namespace PetSpa.Tests.Booking;

// BookingProofService policy (E04 proof requirements) under each otpEmail state. Proof rows are seeded directly.
public sealed class BookingProofPolicyTests
{
    private const string Phone = "0901234567";
    private const string Email = "master@petspa.vn";
    private const string PetProofToken = "pet-proof-token";
    private const string BookingProofToken = "booking-proof-token";

    private static string Digest(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static void Seed(PetSpaDbContext db, string settingsJson)
    {
        db.NhanVienSet.Add(new NhanVien { Id = 1, TenDangNhap = "admin", TenNhanVien = "Admin", VaiTro = Role.ADMIN, IsActive = true });
        db.KhachHangSet.Add(new KhachHang { Id = 1, HoTen = "A", SoDienThoai = Phone, Email = Email });
        db.ThuCungSet.Add(new ThuCung { Id = 1, KhachHangId = 1, TenThuCung = "Bông", LoaiPet = PetType.CHO, CanNang = 4.5m });
        var now = DateTimeOffset.UtcNow;
        db.OtpChallengeSet.AddRange(
            new OtpChallenge
            {
                RequestId = Guid.NewGuid(), MucDich = OtpScope.EXISTING_PETS, Email = Email, SoDienThoai = Phone, OtpDigest = "x",
                ProofDigest = Digest(PetProofToken), HetHanAt = now.AddMinutes(10), GuiLaiSau = now, KhachHangId = 1, CreatedAt = now, UpdatedAt = now
            },
            new OtpChallenge
            {
                RequestId = Guid.NewGuid(), MucDich = OtpScope.BOOKING, Email = Email, SoDienThoai = Phone, OtpDigest = "x",
                ProofDigest = Digest(BookingProofToken), HetHanAt = now.AddMinutes(10), GuiLaiSau = now, CreatedAt = now, UpdatedAt = now
            });
        db.SaveChanges();
        OtpTestSettings.SetAsync(db, settingsJson).GetAwaiter().GetResult();
    }

    private static BookingCreate Request(bool existingPet, string? bookingProof, string? petProof) => new(
        Guid.NewGuid(), new Contact("A", Phone, Email), 1, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2),
        [new PetSelection(4.5m, [new ServiceSelection { MaDichVu = 1, MaKhungGio = 1 }], MaThuCung: existingPet ? 1 : null)],
        BookingProof: bookingProof, PetProof: petProof);

    private static async Task<BookingProofScope?> ResolveAsync(string settingsJson, BookingCreate request, bool isInternal = false)
    {
        using var factory = AuthApplicationFactory.Create(db => Seed(db, settingsJson));
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<BookingProofService>()
            .ResolveAsync(request, lockChallenges: false, CancellationToken.None, isInternal);
    }

    [Fact]
    public async Task OtpOn_AcceptsProofs_AndRequiresBookingProof()
    {
        (await ResolveAsync(OtpTestSettings.On, Request(true, BookingProofToken, PetProofToken))).Should().NotBeNull();
        (await ResolveAsync(OtpTestSettings.On, Request(false, null, null))).Should().BeNull();
    }

    [Fact]
    public async Task OtpOff_PetProofIssuedBeforeOtpWasTurnedOff_IsRejected()
    {
        (await ResolveAsync(OtpTestSettings.Off, Request(true, null, PetProofToken))).Should().BeNull();
        (await ResolveAsync(OtpTestSettings.Off, Request(false, null, PetProofToken))).Should().BeNull();
    }

    [Fact]
    public async Task OtpOff_NewPetBooking_NeedsNoProof()
    {
        var scope = await ResolveAsync(OtpTestSettings.Off, Request(false, null, null));
        scope.Should().NotBeNull();
        scope!.CustomerId.Should().BeNull();
        scope.ChallengeIds.Should().BeEmpty();
    }

    [Fact]
    public async Task OtpOff_ExistingPetWithoutProof_StillRejected()
        => (await ResolveAsync(OtpTestSettings.Off, Request(true, null, null))).Should().BeNull();

    [Theory]
    [InlineData("{\"otpEmail\":\"yes\"}")]
    [InlineData("[]")]
    [InlineData("not json")]
    public async Task ConfigCorrupt_StillRejects(string settingsJson)
        => (await ResolveAsync(settingsJson, Request(false, null, null))).Should().BeNull();

    [Fact]
    public async Task OtpOff_CounterFlow_Unchanged()
    {
        var counter = Request(false, null, null) with { MaKhachHang = 1, ThuCung = [new PetSelection(4.5m, [new ServiceSelection { MaDichVu = 1, MaKhungGio = 1 }], MaThuCung: 1)] };
        var scope = await ResolveAsync(OtpTestSettings.Off, counter, isInternal: true);
        scope.Should().NotBeNull();
        scope!.CustomerId.Should().Be(1);
        scope.Pets.Should().ContainKey(1);
    }
}
