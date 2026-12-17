using System.Buffers.Binary;
using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Api.Services;
using PetSpa.Api.Services.Booking;
using PetSpa.Api.Services.Identity;
using PetSpa.Api.Services.Storage;
using PetSpa.Core.DTOs.Availability;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Enums;
using PetSpa.Tests.Foundation;

namespace PetSpa.Tests.Booking;

public sealed class AntiSpamPostgresTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2035-01-01T02:00:00Z");
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(20);
    private static readonly JsonSerializerOptions WireJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    [Fact]
    public async Task PublicCreate_OverdueDepositCleanupFreesPendingSlot_BeforeCheckingLimit()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        const string phone = "0905551111";
        var scenario = await PrepareScenarioAsync(fixture, phone);

        int overdueBookingId;
        await using (var db = fixture.Database.CreateContext())
        {
            var room = new LoaiPhong { TenPhong = "Phòng Standard", GiaMoiDem = 200000m, SoLuongPhong = 3, IsActive = true };
            db.LoaiPhongSet.Add(room);
            await db.SaveChangesAsync();

            for (var i = 0; i < 2; i++)
            {
                var regular = await fixture.AddBookingAsync(db, spa: true, roomId: null, deposit: false);
                regular.KhachHang.SoDienThoai = phone;
                regular.SoDienThoaiSnapshot = phone;
                regular.TrangThai = BookingState.PENDING;
            }

            var overdue = await fixture.AddBookingAsync(db, spa: true, roomId: room.Id, deposit: true);
            overdue.KhachHang.SoDienThoai = phone;
            overdue.SoDienThoaiSnapshot = phone;
            overdue.TrangThai = BookingState.PENDING;
            overdue.TienCocDonDatLich!.TrangThaiYeuCau = DepositRequestState.CHO_THU;
            overdue.TienCocDonDatLich.HetHanAt = Now.AddMinutes(-5);
            await db.SaveChangesAsync();
            overdueBookingId = overdue.Id;

            var slotBefore = await db.KhungGioDatLichSet.SingleAsync(x => x.Id == scenario.SlotId);
            slotBefore.SlotDaDat.Should().Be(3);
            slotBefore.PhutDaGiu.Should().Be(180);
        }

        await using var host = BuildHost(fixture);
        using var client = host.CreateClient();
        using var res = await client.PostAsJsonAsync("/api/bookings", BuildPayload(scenario, phone), WireJson);
        res.StatusCode.Should().Be(HttpStatusCode.Created);

        await using (var verify = fixture.Database.CreateContext())
        {
            var expired = await verify.DonDatLichSet.SingleAsync(x => x.Id == overdueBookingId);
            expired.TrangThai.Should().Be(BookingState.CANCELLED);

            var pendingCount = await verify.DonDatLichSet.CountAsync(x =>
                x.TrangThai == BookingState.PENDING && (x.SoDienThoaiSnapshot == phone || x.KhachHang.SoDienThoai == phone));
            pendingCount.Should().Be(3);

            var slotAfter = await verify.KhungGioDatLichSet.SingleAsync(x => x.Id == scenario.SlotId);
            slotAfter.SlotDaDat.Should().Be(3);
            slotAfter.PhutDaGiu.Should().Be(180);
        }
    }

    [Fact]
    public async Task PublicCreate_SequentialReplayAndConflictAtThreePending_Return200And409()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        const string phone = "0905552222";
        var scenario = await PrepareScenarioAsync(fixture, phone);
        await using var host = BuildHost(fixture);
        using var client = host.CreateClient();

        var thirdId = Guid.NewGuid();
        BookingCreate thirdPayload = BuildPayload(scenario, phone, thirdId);
        int thirdMaDon = 0;
        string thirdTrackingCode = string.Empty;
        for (var i = 0; i < 3; i++)
        {
            var payload = i == 2 ? thirdPayload : BuildPayload(scenario, phone);
            using var res = await client.PostAsJsonAsync("/api/bookings", payload, WireJson);
            res.StatusCode.Should().Be(HttpStatusCode.Created);
            if (i == 2)
            {
                using var createdJson = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
                createdJson.RootElement.GetProperty("success").GetBoolean().Should().BeTrue();
                var data = createdJson.RootElement.GetProperty("data");
                thirdMaDon = data.GetProperty("maDon").GetInt32();
                thirdTrackingCode = data.GetProperty("trackingCode").GetString()!;
                thirdMaDon.Should().BeGreaterThan(0);
                thirdTrackingCode.Should().NotBeNullOrWhiteSpace();
            }
        }

        using var replay = await client.PostAsJsonAsync("/api/bookings", thirdPayload, WireJson);
        replay.StatusCode.Should().Be(HttpStatusCode.OK);
        using (var replayJson = JsonDocument.Parse(await replay.Content.ReadAsStringAsync()))
        {
            replayJson.RootElement.GetProperty("success").GetBoolean().Should().BeTrue();
            var replayData = replayJson.RootElement.GetProperty("data");
            replayData.GetProperty("maDon").GetInt32().Should().Be(thirdMaDon);
            replayData.GetProperty("trackingCode").GetString().Should().Be(thirdTrackingCode);
        }

        await using (var dbAfterReplay = fixture.Database.CreateContext())
        {
            (await dbAfterReplay.DonDatLichSet.CountAsync(x => x.RequestId == thirdId)).Should().Be(1);
            (await dbAfterReplay.DonDatLichSet.CountAsync(x => x.TrangThai == BookingState.PENDING && x.SoDienThoaiSnapshot == phone)).Should().Be(3);
        }

        var conflictPayload = thirdPayload with { LienHe = new Contact("Khách Khác Payload", phone, "conflict@example.test") };
        using var conflict = await client.PostAsJsonAsync("/api/bookings", conflictPayload, WireJson);
        conflict.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using var conflictJson = JsonDocument.Parse(await conflict.Content.ReadAsStringAsync());
        conflictJson.RootElement.GetProperty("errorCode").GetString().Should().Be("IDEMPOTENCY_CONFLICT");

        await using var dbAfterConflict = fixture.Database.CreateContext();
        (await dbAfterConflict.DonDatLichSet.CountAsync(x => x.RequestId == thirdId)).Should().Be(1);
        (await dbAfterConflict.DonDatLichSet.CountAsync(x => x.TrangThai == BookingState.PENDING && x.SoDienThoaiSnapshot == phone)).Should().Be(3);
    }

    [Fact]
    public Task PublicCreate_InterleavedRetryAfterFastPathNull_BeatsTooManyPending_Returns200Replay() =>
        RunInterleavedAtTwoPendingAsync(samePayload: true, HttpStatusCode.OK);

    [Fact]
    public Task PublicCreate_InterleavedConflictAfterFastPathNull_BeatsTooManyPending_Returns409Conflict() =>
        RunInterleavedAtTwoPendingAsync(samePayload: false, HttpStatusCode.Conflict);

    private static async Task RunInterleavedAtTwoPendingAsync(bool samePayload, HttpStatusCode expectedStatus)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        const string phone = "0905553333";
        var scenario = await PrepareScenarioAsync(fixture, phone);

        await using var hostNormal = BuildHost(fixture);
        using var clientA = hostNormal.CreateClient();
        for (var i = 0; i < 2; i++)
        {
            using var seed = await clientA.PostAsJsonAsync("/api/bookings", BuildPayload(scenario, phone), WireJson);
            seed.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        var gate = new AntiSpamGate(AntiSpamGateMode.PauseBeforeEarlyBlocked);
        await using var hostGated = BuildHost(fixture, gate: gate);
        using var clientB = hostGated.CreateClient();

        var sharedRequestId = Guid.NewGuid();
        var payloadA = BuildPayload(scenario, phone, sharedRequestId);
        var payloadB = samePayload
            ? payloadA
            : payloadA with { LienHe = new Contact("Khách Khác Payload", phone, "diff@example.test") };

        using var cts = new CancellationTokenSource(Deadline);
        var requestBTask = clientB.PostAsJsonAsync("/api/bookings", payloadB, WireJson, cts.Token);
        int bookingIdA = 0;
        string trackingCodeA = string.Empty;
        try
        {
            await AwaitArrivalAsync(requestBTask, gate.Arrived.Task, cts.Token);

            // While B is paused after fast-path null, A commits the 3rd PENDING booking
            using var resA = await clientA.PostAsJsonAsync("/api/bookings", payloadA, WireJson, cts.Token);
            resA.StatusCode.Should().Be(HttpStatusCode.Created);
            using var bodyA = JsonDocument.Parse(await resA.Content.ReadAsStringAsync());
            bodyA.RootElement.GetProperty("success").GetBoolean().Should().BeTrue();
            bookingIdA = bodyA.RootElement.GetProperty("data").GetProperty("maDon").GetInt32();
            trackingCodeA = bodyA.RootElement.GetProperty("data").GetProperty("trackingCode").GetString()!;
            bookingIdA.Should().BeGreaterThan(0);
            trackingCodeA.Should().NotBeNullOrWhiteSpace();
        }
        finally
        {
            gate.Disarm();
        }

        using var resB = await requestBTask;
        resB.StatusCode.Should().Be(expectedStatus);
        using var bodyB = JsonDocument.Parse(await resB.Content.ReadAsStringAsync());
        if (samePayload)
        {
            bodyB.RootElement.GetProperty("success").GetBoolean().Should().BeTrue();
            bodyB.RootElement.GetProperty("data").GetProperty("maDon").GetInt32().Should().Be(bookingIdA);
            bodyB.RootElement.GetProperty("data").GetProperty("trackingCode").GetString().Should().Be(trackingCodeA);
        }
        else
        {
            bodyB.RootElement.GetProperty("errorCode").GetString().Should().Be("IDEMPOTENCY_CONFLICT");
        }

        await using var db = fixture.Database.CreateContext();
        (await db.DonDatLichSet.CountAsync(x => x.RequestId == sharedRequestId)).Should().Be(1);
        (await db.DonDatLichSet.CountAsync(x => x.TrangThai == BookingState.PENDING && x.SoDienThoaiSnapshot == phone)).Should().Be(3);
        var slotAfter = await db.KhungGioDatLichSet.SingleAsync(x => x.Id == scenario.SlotId);
        slotAfter.SlotDaDat.Should().Be(3);
        slotAfter.PhutDaGiu.Should().Be(180);
    }

    [Fact]
    public async Task PublicCreate_AdminBlocksDuringUpload_WhileThirdPendingCreated_Returns403Not429()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        const string phone = "0905554444";
        var scenario = await PrepareScenarioAsync(fixture, phone);
        var storage = new PausingStorage { Pause = true };
        await using var host = BuildHost(fixture, storage: storage);
        using var publicClient = host.CreateClient();
        using var adminClient = await AdminClientAsync(fixture, host);

        for (var i = 0; i < 2; i++)
        {
            using var seed = await publicClient.PostAsJsonAsync("/api/bookings", BuildPayload(scenario, phone), WireJson);
            seed.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        using var cts = new CancellationTokenSource(Deadline);
        var uploadPayload = BuildPayload(scenario, phone, vaccinationKey: "vaccine");
        var requestTask = SendPhotoAsync(publicClient, uploadPayload, cts.Token);
        try
        {
            await AwaitArrivalAsync(requestTask, storage.UploadStarted.Task, cts.Token);

            // Create 3rd PENDING via E05 + Admin sets customer BLOCKED via E68
            using var third = await adminClient.PostAsJsonAsync("/api/internal/bookings", BuildPayload(scenario, phone), WireJson, cts.Token);
            third.StatusCode.Should().Be(HttpStatusCode.Created);

            using var block = await adminClient.PutAsJsonAsync($"/api/admin/customers/{scenario.CustomerId}/risk-flag", new
            {
                requestId = Guid.NewGuid(),
                muc = "BLOCKED",
                lyDo = "Block during upload at 2->3 pending"
            }, cts.Token);
            block.StatusCode.Should().Be(HttpStatusCode.OK);
        }
        finally
        {
            storage.Release.TrySetResult();
        }

        using var res = await requestTask;
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var json = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("errorCode").GetString().Should().Be("BOOKING_NOT_ALLOWED");
        json.RootElement.GetProperty("message").GetString().Should().Be("Vui lòng liên hệ quầy để đặt lịch.");
        storage.DeletedPaths.Should().Contain(PausingStorage.Path);

        await using var db = fixture.Database.CreateContext();
        (await db.DonDatLichSet.CountAsync(x => x.RequestId == uploadPayload.RequestId)).Should().Be(0);
        (await db.KhungGioDatLichSet.SingleAsync(x => x.Id == scenario.SlotId)).SlotDaDat.Should().Be(3);
    }

    [Fact]
    public async Task PublicCreate_PreSeededThreePending_AdminBlocksDuringUpload_Returns403Not429()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        const string phone = "0905555555";
        var scenario = await PrepareScenarioAsync(fixture, phone);
        var storage = new PausingStorage { Pause = true };
        await using var host = BuildHost(fixture, storage: storage);
        using var publicClient = host.CreateClient();
        using var adminClient = await AdminClientAsync(fixture, host);

        for (var i = 0; i < 3; i++)
        {
            using var seed = await publicClient.PostAsJsonAsync("/api/bookings", BuildPayload(scenario, phone), WireJson);
            seed.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        using var cts = new CancellationTokenSource(Deadline);
        var uploadPayload = BuildPayload(scenario, phone, vaccinationKey: "vaccine");
        var requestTask = SendPhotoAsync(publicClient, uploadPayload, cts.Token);
        var deadlineTask = Task.Delay(Deadline, cts.Token);
        var winner = await Task.WhenAny(requestTask, storage.UploadStarted.Task, deadlineTask);

        if (winner == requestTask)
        {
            storage.Release.TrySetResult();
            using var early = await requestTask;
            var body = await early.Content.ReadAsStringAsync();
            Assert.Fail($"E04 completed before UploadStarted. HTTP {(int)early.StatusCode}, response: {body}");
        }

        if (winner == deadlineTask)
        {
            storage.Release.TrySetResult();
            throw new TimeoutException("Test harness timed out waiting for UploadStarted.");
        }

        try
        {
            await storage.UploadStarted.Task;
            using var block = await adminClient.PutAsJsonAsync($"/api/admin/customers/{scenario.CustomerId}/risk-flag", new
            {
                requestId = Guid.NewGuid(),
                muc = "BLOCKED",
                lyDo = "Block during upload with pre-seeded 3 pending"
            }, cts.Token);
            block.StatusCode.Should().Be(HttpStatusCode.OK);
        }
        finally
        {
            storage.Release.TrySetResult();
        }

        using var res = await requestTask;
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var json = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("errorCode").GetString().Should().Be("BOOKING_NOT_ALLOWED");
        json.RootElement.GetProperty("message").GetString().Should().Be("Vui lòng liên hệ quầy để đặt lịch.");
        storage.DeletedPaths.Should().Contain(PausingStorage.Path);

        await using var db = fixture.Database.CreateContext();
        (await db.DonDatLichSet.CountAsync(x => x.RequestId == uploadPayload.RequestId)).Should().Be(0);
        var slot = await db.KhungGioDatLichSet.SingleAsync(x => x.Id == scenario.SlotId);
        slot.SlotDaDat.Should().Be(3);
        slot.PhutDaGiu.Should().Be(180);
    }

    [Fact]
    public async Task PublicCreate_PreSeededThreePending_HotelBooking_AdminBlocksDuringUpload_Returns403AndPreservesRoomCapacity()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        const string phone = "0905555599";
        var scenario = await PrepareScenarioAsync(fixture, phone);
        var checkInDate = scenario.SlotDate;
        var checkOutDate = scenario.SlotDate.AddDays(2);

        int roomId;
        await using (var dbSeed = fixture.Database.CreateContext())
        {
            var room = new LoaiPhong
            {
                TenPhong = "Phòng Hotel AntiSpam",
                GiaMoiDem = 250000m,
                SoLuongPhong = 2,
                IsActive = true
            };
            dbSeed.LoaiPhongSet.Add(room);
            await dbSeed.SaveChangesAsync();
            roomId = room.Id;
        }

        var storage = new PausingStorage { Pause = true };
        await using var host = BuildHost(fixture, storage: storage);
        using var publicClient = host.CreateClient();
        using var adminClient = await AdminClientAsync(fixture, host);

        // Seed exact 3 PENDING bookings for NONE customer (2 Spa + 1 Hotel on target room)
        for (var i = 0; i < 2; i++)
        {
            using var seedSpa = await publicClient.PostAsJsonAsync("/api/bookings", BuildPayload(scenario, phone), WireJson);
            seedSpa.StatusCode.Should().Be(HttpStatusCode.Created);
        }
        var seededHotelPayload = BuildHotelPayload(scenario, phone, roomId, checkOutDate);
        using (var seedHotel = await publicClient.PostAsJsonAsync("/api/bookings", seededHotelPayload, WireJson))
        {
            seedHotel.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        int slotDaDatBefore;
        int phutDaGiuBefore;
        int roomHoldsBefore;
        List<(DateOnly Ngay, int SuatConLai)> roomAvailabilityBefore;
        await using (var dbBefore = fixture.Database.CreateContext())
        {
            var slotBefore = await dbBefore.KhungGioDatLichSet.SingleAsync(x => x.Id == scenario.SlotId);
            slotDaDatBefore = slotBefore.SlotDaDat;
            phutDaGiuBefore = slotBefore.PhutDaGiu;
            roomHoldsBefore = await dbBefore.ChiTietDonSet.CountAsync(x => x.LoaiPhongId == roomId);
            var availBefore = await new HotelCapacityCalculator(dbBefore)
                .CheckRoomAvailabilityAsync(checkInDate, checkOutDate, [roomId], null, Now, default);
            roomAvailabilityBefore = availBefore.Select(x => (x.Ngay, x.SuatConLai)).ToList();
            roomAvailabilityBefore.Should().Equal([(checkInDate, 1), (checkInDate.AddDays(1), 1)]);
        }

        using var cts = new CancellationTokenSource(Deadline);
        var uploadHotelPayload = BuildHotelPayload(scenario, phone, roomId, checkOutDate, vaccinationKey: "vaccine");
        var requestTask = SendPhotoAsync(publicClient, uploadHotelPayload, cts.Token);
        var deadlineTask = Task.Delay(Deadline, cts.Token);
        var winner = await Task.WhenAny(requestTask, storage.UploadStarted.Task, deadlineTask);

        if (winner == requestTask)
        {
            storage.Release.TrySetResult();
            using var early = await requestTask;
            var body = await early.Content.ReadAsStringAsync();
            Assert.Fail($"E04 Hotel completed before UploadStarted. HTTP {(int)early.StatusCode}, response: {body}");
        }

        if (winner == deadlineTask)
        {
            storage.Release.TrySetResult();
            throw new TimeoutException("Test harness timed out waiting for UploadStarted on Hotel booking.");
        }

        try
        {
            await storage.UploadStarted.Task;
            using var block = await adminClient.PutAsJsonAsync($"/api/admin/customers/{scenario.CustomerId}/risk-flag", new
            {
                requestId = Guid.NewGuid(),
                muc = "BLOCKED",
                lyDo = "Block during upload on pre-seeded 3 pending Hotel booking"
            }, cts.Token);
            block.StatusCode.Should().Be(HttpStatusCode.OK);
        }
        finally
        {
            storage.Release.TrySetResult();
        }

        using var res = await requestTask;
        res.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var json = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("errorCode").GetString().Should().Be("BOOKING_NOT_ALLOWED");
        json.RootElement.GetProperty("message").GetString().Should().Be("Vui lòng liên hệ quầy để đặt lịch.");
        storage.DeletedPaths.Should().Contain(PausingStorage.Path);

        await using var dbAfter = fixture.Database.CreateContext();
        (await dbAfter.DonDatLichSet.CountAsync(x => x.RequestId == uploadHotelPayload.RequestId)).Should().Be(0);
        (await dbAfter.DonDatLichSet.CountAsync(x => x.TrangThai == BookingState.PENDING && x.SoDienThoaiSnapshot == phone)).Should().Be(3);
        var slotAfter = await dbAfter.KhungGioDatLichSet.SingleAsync(x => x.Id == scenario.SlotId);
        slotAfter.SlotDaDat.Should().Be(slotDaDatBefore);
        slotAfter.PhutDaGiu.Should().Be(phutDaGiuBefore);
        (await dbAfter.ChiTietDonSet.CountAsync(x => x.LoaiPhongId == roomId)).Should().Be(roomHoldsBefore);

        var availAfter = await new HotelCapacityCalculator(dbAfter)
            .CheckRoomAvailabilityAsync(checkInDate, checkOutDate, [roomId], null, Now, default);
        availAfter.Select(x => (x.Ngay, x.SuatConLai)).Should().Equal(roomAvailabilityBefore);
    }

    [Fact]
    public async Task PublicCreate_ConcurrentTwoDifferentRequestsAtTwoPending_AllowsOnlyThird_WithRealAdvisoryLockContention()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        const string phone = "0908887777";
        var scenario = await PrepareScenarioAsync(fixture, phone);
        var phoneLockKey = ComputePhoneLockKey(phone);

        await using (var seedHost = BuildHost(fixture))
        {
            using var seedClient = seedHost.CreateClient();
            for (var i = 0; i < 2; i++)
            {
                using var seed = await seedClient.PostAsJsonAsync("/api/bookings", BuildPayload(scenario, phone), WireJson);
                seed.StatusCode.Should().Be(HttpStatusCode.Created);
            }
        }

        var gate = new AntiSpamGate(AntiSpamGateMode.HoldPhoneAdvisoryLock, phoneLockKey);
        await using var host = BuildHost(fixture, gate: gate);
        using var client1 = host.CreateClient();
        using var client2 = host.CreateClient();
        using var cts = new CancellationTokenSource(Deadline);

        var holderTask = client1.PostAsJsonAsync("/api/bookings", BuildPayload(scenario, phone), WireJson, cts.Token);
        Task<HttpResponseMessage>? waiterTask = null;
        try
        {
            await AwaitArrivalAsync(holderTask, gate.HolderGranted.Task, cts.Token);
            var holderPid = gate.HolderPid;
            holderPid.Should().BeGreaterThan(0);

            waiterTask = client2.PostAsJsonAsync("/api/bookings", BuildPayload(scenario, phone), WireJson, cts.Token);
            await AwaitArrivalAsync(waiterTask, gate.WaiterSent.Task, cts.Token);
            var waiterPid = gate.WaiterPid;
            waiterPid.Should().BeGreaterThan(0);
            waiterPid.Should().NotBe(holderPid);

            // Real PostgreSQL pg_locks observer proving advisory lock contention between holderPid and waiterPid
            var observedContention = false;
            await using var observer = new NpgsqlConnection(fixture.Database.ConnectionString);
            await observer.OpenAsync(cts.Token);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.Elapsed < Deadline)
            {
                await using var cmd = new NpgsqlCommand(
                    """
                    SELECT EXISTS (
                        SELECT 1
                        FROM pg_locks h
                        JOIN pg_locks w
                          ON h.locktype = 'advisory'
                         AND w.locktype = 'advisory'
                         AND h.database = w.database
                         AND h.classid = w.classid
                         AND h.objid = w.objid
                         AND h.objsubid = w.objsubid
                        WHERE h.pid = @holder
                          AND h.granted
                          AND w.pid = @waiter
                          AND NOT w.granted
                    );
                    """, observer);
                cmd.Parameters.AddWithValue("holder", holderPid);
                cmd.Parameters.AddWithValue("waiter", waiterPid);
                if ((bool)(await cmd.ExecuteScalarAsync(cts.Token))!)
                {
                    observedContention = true;
                    break;
                }
                await Task.Delay(20, cts.Token);
            }
            observedContention.Should().BeTrue("pg_locks must observe real advisory lock contention between holderPid and waiterPid");
        }
        finally
        {
            gate.Disarm();
        }

        using var res1 = await holderTask;
        using var res2 = await waiterTask!;
        var statuses = new[] { res1.StatusCode, res2.StatusCode };
        statuses.Should().BeEquivalentTo([HttpStatusCode.Created, HttpStatusCode.TooManyRequests]);

        var rejected = res1.StatusCode == HttpStatusCode.TooManyRequests ? res1 : res2;
        using var rejJson = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync());
        rejJson.RootElement.GetProperty("errorCode").GetString().Should().Be("TOO_MANY_PENDING");

        await using var verify = fixture.Database.CreateContext();
        (await verify.DonDatLichSet.CountAsync(x => x.TrangThai == BookingState.PENDING && x.SoDienThoaiSnapshot == phone)).Should().Be(3);
        (await verify.KhungGioDatLichSet.SingleAsync(x => x.Id == scenario.SlotId)).SlotDaDat.Should().Be(3);
    }

    [Fact]
    public async Task InternalCreate_E05_ExemptFromThreePendingLimit()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        const string phone = "0905556666";
        var scenario = await PrepareScenarioAsync(fixture, phone);
        await using var host = BuildHost(fixture);
        using var publicClient = host.CreateClient();
        using var adminClient = await AdminClientAsync(fixture, host);

        for (var i = 0; i < 3; i++)
        {
            using var seed = await publicClient.PostAsJsonAsync("/api/bookings", BuildPayload(scenario, phone), WireJson);
            seed.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        using var internalRes = await adminClient.PostAsJsonAsync("/api/internal/bookings", BuildPayload(scenario, phone), WireJson);
        internalRes.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task RateLimiter_LoginRemainsActiveWhenPublicRateLimitingDisabled_AndPublicIpIsolationWorksWhenEnabled()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(Now);
        const string blockedPhone = "0905557777";
        var scenario = await PrepareScenarioAsync(fixture, blockedPhone, CustomerRiskLevel.BLOCKED);

        // Keep all 11 successful bookings within the seeded staff member's 240-minute shift.
        await using (var db = fixture.Database.CreateContext())
        {
            await db.DichVuSet.Where(service => service.Id == scenario.ServiceId)
                .ExecuteUpdateAsync(update => update.SetProperty(service => service.ThoiLuongPhut, 15));
        }

        // 1. RateLimiting:Enabled = false + Login:PermitLimit = 2 -> login still rate-limited, E04/E50 bypass, R1 BLOCKED still 403
        await using (var disabledHost = BuildHost(fixture, configOverrides: new Dictionary<string, string?>
        {
            ["RateLimiting:Enabled"] = "false",
            ["RateLimiting:Login:PermitLimit"] = "2",
            ["RateLimiting:Login:WindowSeconds"] = "60"
        }))
        {
            for (var i = 0; i < 2; i++)
            {
                var login = await SendWithIpAsync(disabledHost, "198.51.100.5", "/api/auth/login",
                    new { tenDangNhap = "nobody", matKhau = "wrong-pass" });
                login.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
            }

            var login3 = await SendWithIpAsync(disabledHost, "198.51.100.5", "/api/auth/login",
                new { tenDangNhap = "nobody", matKhau = "wrong-pass" });
            login3.Response.StatusCode.Should().Be(StatusCodes.Status429TooManyRequests);
            int.Parse(login3.Response.Headers["Retry-After"].ToString()).Should().BeGreaterThanOrEqualTo(1);
            using var loginJson = await JsonDocument.ParseAsync(login3.Response.Body);
            loginJson.RootElement.GetProperty("errorCode").GetString().Should().Be("RATE_LIMITED");
            loginJson.RootElement.GetProperty("message").GetString().Should().Be("Vui lòng thử đăng nhập lại sau.");

            for (var i = 0; i < 6; i++)
            {
                var resend = await SendWithIpAsync(disabledHost, "198.51.100.6", "/api/tracking/resend",
                    new TrackingResend { SoDienThoai = "0909998888", Email = "nobody@example.test" });
                resend.Response.StatusCode.Should().Be(StatusCodes.Status202Accepted);
            }

            var blocked = await SendWithIpAsync(disabledHost, "198.51.100.6", "/api/bookings", BuildPayload(scenario, blockedPhone));
            blocked.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        }

        // 2. RateLimiting:Enabled = true -> E04 (10/IP) & E50 (5/IP) return 429 RATE_LIMITED + Retry-After and isolate by IP
        await using (var enabledHost = BuildHost(fixture, configOverrides: new Dictionary<string, string?>
        {
            ["RateLimiting:Enabled"] = "true"
        }))
        {
            for (var i = 0; i < 10; i++)
            {
                var phone = $"09077000{i:D2}";
                var ok = await SendWithIpAsync(enabledHost, "198.51.100.10", "/api/bookings", BuildPayload(scenario, phone));
                ok.Response.StatusCode.Should().Be(StatusCodes.Status201Created);
            }

            var booking11 = await SendWithIpAsync(enabledHost, "198.51.100.10", "/api/bookings", BuildPayload(scenario, "0907700099"));
            booking11.Response.StatusCode.Should().Be(StatusCodes.Status429TooManyRequests);
            int.Parse(booking11.Response.Headers["Retry-After"].ToString()).Should().BeGreaterThanOrEqualTo(1);
            using var b11Json = await JsonDocument.ParseAsync(booking11.Response.Body);
            b11Json.RootElement.GetProperty("errorCode").GetString().Should().Be("RATE_LIMITED");

            var otherIpBooking = await SendWithIpAsync(enabledHost, "198.51.100.11", "/api/bookings", BuildPayload(scenario, "0907700098"));
            otherIpBooking.Response.StatusCode.Should().Be(StatusCodes.Status201Created);

            for (var i = 0; i < 5; i++)
            {
                var ok = await SendWithIpAsync(enabledHost, "198.51.100.20", "/api/tracking/resend",
                    new TrackingResend { SoDienThoai = "0909998888", Email = "nobody@example.test" });
                ok.Response.StatusCode.Should().Be(StatusCodes.Status202Accepted);
            }

            var resend6 = await SendWithIpAsync(enabledHost, "198.51.100.20", "/api/tracking/resend",
                new TrackingResend { SoDienThoai = "0909998888", Email = "nobody@example.test" });
            resend6.Response.StatusCode.Should().Be(StatusCodes.Status429TooManyRequests);
            int.Parse(resend6.Response.Headers["Retry-After"].ToString()).Should().BeGreaterThanOrEqualTo(1);
            using var r6Json = await JsonDocument.ParseAsync(resend6.Response.Body);
            r6Json.RootElement.GetProperty("errorCode").GetString().Should().Be("RATE_LIMITED");

            var otherIpResend = await SendWithIpAsync(enabledHost, "198.51.100.21", "/api/tracking/resend",
                new TrackingResend { SoDienThoai = "0909998888", Email = "nobody@example.test" });
            otherIpResend.Response.StatusCode.Should().Be(StatusCodes.Status202Accepted);
        }
    }

    private sealed record Scenario(int SlotId, DateOnly SlotDate, int ServiceId, int CustomerId);

    private static async Task<Scenario> PrepareScenarioAsync(
        FoundationFixture fixture, string phone, CustomerRiskLevel riskLevel = CustomerRiskLevel.NONE)
    {
        await using var db = fixture.Database.CreateContext();
        var slot = await db.KhungGioDatLichSet.OrderBy(x => x.Id).FirstAsync();
        slot.TongSlot = 50;
        slot.TranPhut = 5000;
        slot.MoNhanKhach = true;
        var service = await db.DichVuSet.SingleAsync(x => x.TenDichVu == "Tắm sấy vệ sinh");
        var customer = new KhachHang
        {
            HoTen = "Khách AntiSpam",
            SoDienThoai = phone,
            Email = "antispam@example.test",
            MucCanhBao = riskLevel,
            LyDoCanhBao = riskLevel == CustomerRiskLevel.NONE ? null : "Risk flag test"
        };
        db.KhachHangSet.Add(customer);
        await db.SaveChangesAsync();
        return new Scenario(slot.Id, slot.Ngay, service.Id, customer.Id);
    }

    private static BookingCreate BuildPayload(
        Scenario scenario, string phone, Guid? requestId = null, string? vaccinationKey = null) => new(
        RequestId: requestId ?? Guid.NewGuid(),
        LienHe: new Contact("Khách AntiSpam", phone, "antispam@example.test"),
        MaKhungGio: scenario.SlotId,
        NgayTra: scenario.SlotDate,
        ThuCung:
        [
            new PetSelection(
                CanNangKhaiBao: 4m,
                DichVu: [new ServiceSelection { MaDichVu = scenario.ServiceId, MaKhungGio = scenario.SlotId }],
                TenThuCung: "Cún",
                LoaiPet: "CHO",
                VaccinationFileKey: vaccinationKey)
        ]);

    private static BookingCreate BuildHotelPayload(
        Scenario scenario, string phone, int roomId, DateOnly checkOutDate, Guid? requestId = null, string? vaccinationKey = null) => new(
        RequestId: requestId ?? Guid.NewGuid(),
        LienHe: new Contact("Khách AntiSpam", phone, "antispam@example.test"),
        MaKhungGio: scenario.SlotId,
        NgayTra: checkOutDate,
        ThuCung:
        [
            new PetSelection(
                CanNangKhaiBao: 4m,
                DichVu: [],
                MaLoaiPhong: roomId,
                TenThuCung: "Cún Hotel",
                LoaiPet: "CHO",
                VaccinationFileKey: vaccinationKey)
        ]);

    private static WebApplicationFactory<Program> BuildHost(
        FoundationFixture fixture,
        AntiSpamGate? gate = null,
        IFileStorageService? storage = null,
        Dictionary<string, string?>? configOverrides = null) =>
        fixture.Host.WithWebHostBuilder(builder =>
        {
            if (configOverrides is not null)
                builder.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(configOverrides));

            builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton<IEmailSender>(new SilentEmail()));
                if (storage is not null)
                    services.Replace(ServiceDescriptor.Singleton<IFileStorageService>(storage));
                if (gate is not null)
                {
                    services.RemoveAll<DbContextOptions<PetSpaDbContext>>();
                    services.RemoveAll<PetSpaDbContext>();
                    services.AddDbContext<PetSpaDbContext>(o =>
                        o.UseNpgsql(fixture.Database.ConnectionString).AddInterceptors(gate));
                }
            });
        });

    private static async Task<HttpClient> AdminClientAsync(FoundationFixture fixture, WebApplicationFactory<Program> host)
    {
        await using var db = fixture.Database.CreateContext();
        var admin = await db.NhanVienSet.SingleAsync(x => x.TenDangNhap == "admin");
        using var scope = host.Services.CreateScope();
        var token = scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateToken(admin).Token;
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<HttpResponseMessage> SendPhotoAsync(HttpClient client, BookingCreate request, CancellationToken ct)
    {
        using var content = new MultipartFormDataContent();
        content.Add(new StringContent(JsonSerializer.Serialize(request, WireJson), Encoding.UTF8, "application/json"), "payload");
        var photo = new ByteArrayContent([0xff, 0xd8, 0xff, 0xe0, 0x00]);
        photo.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        content.Add(photo, "vaccine", "vaccine.jpg");
        return await client.PostAsync("/api/bookings", content, ct);
    }

    private static async Task<(HttpContext Context, HttpResponse Response)> SendWithIpAsync<T>(
        WebApplicationFactory<Program> factory, string ip, string path, T payload)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, WireJson);
        var ctx = await factory.Server.SendAsync(httpContext =>
        {
            httpContext.Connection.RemoteIpAddress = IPAddress.Parse(ip);
            httpContext.Request.Scheme = "https";
            httpContext.Request.Method = "POST";
            httpContext.Request.Path = path;
            httpContext.Request.ContentType = "application/json";
            httpContext.Request.Body = new MemoryStream(bytes);
        });
        return (ctx, ctx.Response);
    }

    private static async Task AwaitArrivalAsync(Task<HttpResponseMessage> request, Task arrival, CancellationToken ct)
    {
        var timeout = Task.Delay(Deadline, ct);
        var winner = await Task.WhenAny(request, arrival, timeout);
        if (winner == request)
        {
            using var response = await request;
            Assert.Fail($"Request completed before barrier arrival: HTTP {(int)response.StatusCode}; {await response.Content.ReadAsStringAsync()}");
        }
        if (winner == timeout)
            throw new TimeoutException("Test barrier did not arrive.");
        await arrival;
    }

    private static long ComputePhoneLockKey(string phone) =>
        BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes($"booking-phone-pending:{phone}")));

    private enum AntiSpamGateMode
    {
        PauseBeforeEarlyBlocked,
        HoldPhoneAdvisoryLock
    }

    private sealed class AntiSpamGate(AntiSpamGateMode mode, long targetLockKey = 0) : DbCommandInterceptor
    {
        private int _armed = 1;
        private int _sawFastPath;
        private int _holderTaken;
        private int _waiterSeen;
        public TaskCompletionSource Arrived { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource HolderGranted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource WaiterSent { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int HolderPid { get; private set; }
        public int WaiterPid { get; private set; }

        public void Disarm()
        {
            Volatile.Write(ref _armed, 0);
            Release.TrySetResult();
        }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (mode == AntiSpamGateMode.PauseBeforeEarlyBlocked && Volatile.Read(ref _armed) == 1)
            {
                var sql = command.CommandText;
                if (sql.Contains("FROM don_dat_lich", StringComparison.OrdinalIgnoreCase))
                {
                    Interlocked.Exchange(ref _sawFastPath, 1);
                }
                else if (Volatile.Read(ref _sawFastPath) == 1
                    && sql.Contains("FROM khach_hang", StringComparison.OrdinalIgnoreCase)
                    && Interlocked.CompareExchange(ref _armed, 0, 1) == 1)
                {
                    Arrived.TrySetResult();
                    await Release.Task.WaitAsync(Deadline, cancellationToken);
                }
            }
            return await base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (mode == AntiSpamGateMode.HoldPhoneAdvisoryLock
                && Volatile.Read(ref _armed) == 1
                && IsTargetPhoneLock(command)
                && Volatile.Read(ref _holderTaken) == 1
                && Interlocked.CompareExchange(ref _waiterSeen, 1, 0) == 0)
            {
                if (command.Connection is NpgsqlConnection npg)
                    WaiterPid = npg.ProcessID;
                WaiterSent.TrySetResult();
            }
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override async ValueTask<int> NonQueryExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            if (mode == AntiSpamGateMode.HoldPhoneAdvisoryLock
                && Volatile.Read(ref _armed) == 1
                && IsTargetPhoneLock(command)
                && Interlocked.CompareExchange(ref _holderTaken, 1, 0) == 0)
            {
                if (command.Connection is NpgsqlConnection npg)
                    HolderPid = npg.ProcessID;
                HolderGranted.TrySetResult();
                await Release.Task.WaitAsync(Deadline, cancellationToken);
            }
            return await base.NonQueryExecutedAsync(command, eventData, result, cancellationToken);
        }

        private bool IsTargetPhoneLock(DbCommand command)
        {
            if (!command.CommandText.Contains("pg_advisory_xact_lock", StringComparison.OrdinalIgnoreCase))
                return false;
            foreach (DbParameter p in command.Parameters)
            {
                if (p.Value is long val && val == targetLockKey)
                    return true;
            }
            return false;
        }
    }

    private sealed class PausingStorage : IFileStorageService
    {
        public const string Path = "antispam-contract-upload.jpg";
        public bool Pause { get; init; }
        public TaskCompletionSource UploadStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<string> DeletedPaths { get; } = [];

        public async Task<string> UploadPhotoAsync(byte[] content, CancellationToken cancellationToken = default)
        {
            UploadStarted.TrySetResult();
            if (Pause)
                await Release.Task.WaitAsync(Deadline, cancellationToken);
            return Path;
        }

        public Task DeleteAsync(string objectPath, CancellationToken cancellationToken = default)
        {
            DeletedPaths.Add(objectPath);
            return Task.CompletedTask;
        }

        public Task<Uri> CreateReadUrlAsync(string objectPath, CancellationToken cancellationToken = default) =>
            Task.FromResult(new Uri("https://example.test/antispam-photo"));
    }

    private sealed class SilentEmail : IEmailSender
    {
        public Task SendTrackingCodeAsync(string recipient, string trackingCode, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SendBookingConfirmedAsync(string recipient, string trackingCode, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SendTrackingResendAsync(string recipient, string trackingCode, CancellationToken ct) => Task.CompletedTask;
        public Task SendRefundConfirmedAsync(string recipient, string trackingCode, int refundId, decimal amount, DateTimeOffset refundedAt, CancellationToken ct) => Task.CompletedTask;
    }
}
