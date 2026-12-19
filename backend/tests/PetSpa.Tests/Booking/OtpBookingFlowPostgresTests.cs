using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Booking;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Availability;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Care;
using PetSpa.Core.Enums;
using PetSpa.Tests.Foundation;

namespace PetSpa.Tests.Booking;

// HTTP flow E39 -> E40/E41 -> E04 on PostgreSQL: the proof issued by the OTP flow is accepted by booking create,
// consumed exactly once, and rolled back with the booking when E04 fails. OTP codes are derived from the
// OTP_CHALLENGE outbox rows, never printed or stored.
public sealed class OtpBookingFlowPostgresTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2035-01-01T02:00:00Z");
    private static readonly JsonSerializerOptions WireJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private sealed record Scenario(int SlotId, DateOnly SlotDate, int ServiceId);

    [Fact]
    public async Task Flow_E39_E40_E04_NewBooking_Created_Then_Replay200_OneBooking_OneConsumedProof()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var scenario = await PrepareAsync(fixture);
        using var client = fixture.Host.CreateClient();
        const string phone = "0905550001";
        const string email = "flow-new@example.test";

        var bookingProof = await IssueProofAsync(fixture, client, "BOOKING", phone, email);
        var payload = NewPetPayload(scenario, phone, email, Guid.NewGuid()) with { BookingProof = bookingProof };

        using var created = await client.PostAsJsonAsync("/api/bookings", payload, WireJson);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        using var replay = await client.PostAsJsonAsync("/api/bookings", payload, WireJson);
        replay.StatusCode.Should().Be(HttpStatusCode.OK);

        await using var db = fixture.Database.CreateContext();
        (await db.DonDatLichSet.AsNoTracking().CountAsync()).Should().Be(1);
        var challenges = await db.OtpChallengeSet.AsNoTracking().ToListAsync();
        challenges.Should().ContainSingle().Which.SuDungAt.Should().NotBeNull();
    }

    [Fact]
    public async Task Flow_E39_ExistingPets_E41_E04_OldPet_Created()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var scenario = await PrepareAsync(fixture);
        const string phone = "0905550002";
        const string email = "flow-old@example.test";
        int customerId, petId, vaccinationId;
        await using (var db = fixture.Database.CreateContext())
        {
            var customer = new KhachHang { HoTen = "Khách cũ", SoDienThoai = phone, Email = email };
            var pet = new ThuCung { TenThuCung = "Cún cũ", LoaiPet = PetType.CHO, CanNang = 4m, KhachHang = customer };
            var vaccination = new HoSoTiemChung
            {
                LoaiVaccine = "Dại",
                NgayTiem = new DateOnly(2034, 6, 1),
                HieuLucDen = new DateOnly(2036, 6, 1),
                ObjectPath = "vaccines/flow-old.jpg",
                ThuCung = pet
            };
            db.AddRange(customer, pet, vaccination);
            await db.SaveChangesAsync();
            (customerId, petId, vaccinationId) = (customer.Id, pet.Id, vaccination.Id);
        }

        using var client = fixture.Host.CreateClient();
        var bookingProof = await IssueProofAsync(fixture, client, "BOOKING", phone, email);
        var petProof = await IssueProofAsync(fixture, client, "EXISTING_PETS", phone, email);

        // E41 lists the pet that E04 is then allowed to book.
        using var lookup = await client.PostAsJsonAsync("/api/verified-pets/lookup", new { petProof });
        lookup.StatusCode.Should().Be(HttpStatusCode.OK);
        (await lookup.Content.ReadFromJsonAsync<ApiResponse<List<PetDto>>>(WireJson))!.Data!
            .Should().ContainSingle(p => p.MaThuCung == petId);

        var payload = OldPetPayload(scenario, phone, email, Guid.NewGuid(), customerId, petId, vaccinationId)
            with { BookingProof = bookingProof, PetProof = petProof };
        using var created = await client.PostAsJsonAsync("/api/bookings", payload, WireJson);
        created.StatusCode.Should().Be(HttpStatusCode.Created);

        await using (var db = fixture.Database.CreateContext())
        {
            (await db.DonDatLichSet.AsNoTracking().CountAsync()).Should().Be(1);
            var challenges = await db.OtpChallengeSet.AsNoTracking().ToListAsync();
            challenges.Should().HaveCount(2).And.OnlyContain(c => c.SuDungAt != null);
        }

        // Both proofs are single-use: a new requestId with the same proofs is refused.
        var reused = payload with { RequestId = Guid.NewGuid() };
        using var again = await client.PostAsJsonAsync("/api/bookings", reused, WireJson);
        again.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await again.Content.ReadFromJsonAsync<ApiResponse<object>>(WireJson))!.ErrorCode.Should().Be("PROOF_SCOPE_INVALID");
        await using var after = fixture.Database.CreateContext();
        (await after.DonDatLichSet.AsNoTracking().CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Flow_E04_Fails_RollsBack_ProofStillUnused_NoBooking()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var scenario = await PrepareAsync(fixture);
        using var client = fixture.Host.CreateClient();
        const string phone = "0905550003";
        const string email = "flow-rollback@example.test";

        var bookingProof = await IssueProofAsync(fixture, client, "BOOKING", phone, email);

        // Proof resolves fine, then capacity is rejected inside the booking transaction.
        await using (var db = fixture.Database.CreateContext())
        {
            var slot = await db.KhungGioDatLichSet.SingleAsync(s => s.Id == scenario.SlotId);
            slot.TongSlot = 0;
            await db.SaveChangesAsync();
        }

        var payload = NewPetPayload(scenario, phone, email, Guid.NewGuid()) with { BookingProof = bookingProof };
        using var failed = await client.PostAsJsonAsync("/api/bookings", payload, WireJson);
        failed.IsSuccessStatusCode.Should().BeFalse();
        (await failed.Content.ReadFromJsonAsync<ApiResponse<object>>(WireJson))!.ErrorCode.Should().Be("CAPACITY_EXCEEDED");

        await using (var db = fixture.Database.CreateContext())
        {
            (await db.DonDatLichSet.AsNoTracking().CountAsync()).Should().Be(0);
            (await db.OtpChallengeSet.AsNoTracking().SingleAsync()).SuDungAt.Should().BeNull();

            var slot = await db.KhungGioDatLichSet.SingleAsync(s => s.Id == scenario.SlotId);
            slot.TongSlot = 50;
            await db.SaveChangesAsync();
        }

        // The untouched proof still works once the failure cause is gone.
        using var retry = await client.PostAsJsonAsync("/api/bookings", payload with { RequestId = Guid.NewGuid() }, WireJson);
        retry.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Flow_ProofForOtherEmailOrPhone_Rejected()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        var scenario = await PrepareAsync(fixture);
        using var client = fixture.Host.CreateClient();
        const string phone = "0905550004";
        const string email = "flow-owner@example.test";

        var bookingProof = await IssueProofAsync(fixture, client, "BOOKING", phone, email);

        foreach (var (otherPhone, otherEmail) in new[]
                 {
                     ("0905550099", email),
                     (phone, "flow-other@example.test")
                 })
        {
            var payload = NewPetPayload(scenario, otherPhone, otherEmail, Guid.NewGuid()) with { BookingProof = bookingProof };
            using var response = await client.PostAsJsonAsync("/api/bookings", payload, WireJson);
            response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await response.Content.ReadFromJsonAsync<ApiResponse<object>>(WireJson))!.ErrorCode.Should().Be("PROOF_SCOPE_INVALID");
        }

        await using var db = fixture.Database.CreateContext();
        (await db.DonDatLichSet.AsNoTracking().CountAsync()).Should().Be(0);
        (await db.OtpChallengeSet.AsNoTracking().SingleAsync()).SuDungAt.Should().BeNull();
    }

    // otpEmail On, slot open with room, bath service id.
    private static async Task<Scenario> PrepareAsync(FoundationFixture fixture)
    {
        await using var db = fixture.Database.CreateContext();
        await OtpTestSettings.SetAsync(db, OtpTestSettings.On);
        var slot = await db.KhungGioDatLichSet.OrderBy(x => x.Id).FirstAsync();
        slot.TongSlot = 50;
        slot.TranPhut = 5000;
        slot.MoNhanKhach = true;
        var service = await db.DichVuSet.SingleAsync(x => x.TenDichVu == "Tắm sấy vệ sinh");
        await db.SaveChangesAsync();
        return new Scenario(slot.Id, slot.Ngay, service.Id);
    }

    // E39 -> read the derived code from the outbox row -> E40; returns the opaque proof.
    private static async Task<string> IssueProofAsync(
        FoundationFixture fixture, HttpClient client, string scope, string phone, string email)
    {
        var challengeId = Guid.NewGuid();
        using var challenge = await client.PostAsJsonAsync("/api/otp/challenges", new
        {
            requestId = challengeId,
            mucDich = scope,
            soDienThoai = phone,
            email
        });
        challenge.StatusCode.Should().Be(HttpStatusCode.Accepted);

        string code;
        using (var services = fixture.Host.Services.CreateScope())
        {
            var db = services.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var row = await db.EmailOutboxSet.AsNoTracking()
                .SingleAsync(x => x.Loai == "OTP_CHALLENGE" && x.DedupeKey == $"OTP_CHALLENGE:{challengeId:N}");
            row.NguoiNhan.Should().Be(email);
            code = services.ServiceProvider.GetRequiredService<OtpCodeDeriver>().Derive(challengeId);
        }

        // Stay clear of the 60 s resend cooldown between the two issues for the same phone/email.
        fixture.Clock.UtcNow = fixture.Clock.UtcNow.AddSeconds(61);
        using var verify = await client.PostAsJsonAsync("/api/otp/verify", new { challengeId, maOtp = code });
        verify.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await verify.Content.ReadFromJsonAsync<ApiResponse<OtpProofDto>>(WireJson))!.Data!.Proof;
    }

    private static BookingCreate NewPetPayload(Scenario scenario, string phone, string email, Guid requestId) => new(
        RequestId: requestId,
        LienHe: new Contact("Khách Flow", phone, email),
        MaKhungGio: scenario.SlotId,
        NgayTra: scenario.SlotDate,
        ThuCung:
        [
            new PetSelection(
                CanNangKhaiBao: 4m,
                DichVu: [new ServiceSelection { MaDichVu = scenario.ServiceId, MaKhungGio = scenario.SlotId }],
                TenThuCung: "Cún mới",
                LoaiPet: "CHO")
        ]);

    private static BookingCreate OldPetPayload(
        Scenario scenario, string phone, string email, Guid requestId, int customerId, int petId, int vaccinationId) => new(
        RequestId: requestId,
        LienHe: new Contact("Khách cũ", phone, email),
        MaKhungGio: scenario.SlotId,
        NgayTra: scenario.SlotDate,
        ThuCung:
        [
            new PetSelection(
                CanNangKhaiBao: 4m,
                DichVu: [new ServiceSelection { MaDichVu = scenario.ServiceId, MaKhungGio = scenario.SlotId }],
                MaThuCung: petId,
                MaHoSoTiemChung: vaccinationId)
        ],
        MaKhachHang: customerId);
}
