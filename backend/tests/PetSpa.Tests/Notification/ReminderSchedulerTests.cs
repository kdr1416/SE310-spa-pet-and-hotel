using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Notification;
using PetSpa.Core.DTOs.Notification;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Notification;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Core.Interfaces.Notification;

namespace PetSpa.Tests.Notification;

public sealed class ReminderSchedulerTests
{
    private sealed class MutableClock(DateTimeOffset utcNow) : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;
        public override DateTimeOffset GetUtcNow() => UtcNow;
    }

    private sealed class InMemoryOutbox(PetSpaDbContext db, TimeProvider clock) : IEmailOutbox
    {
        public async Task<bool> EnqueueAsync(EnqueueEmailRequest request, CancellationToken cancellationToken = default)
        {
            if (request.Loai != "REMINDER_24H" || request.DonDatLichId is not int id
                || request.NgayNhac is null || request.CaId is null)
                throw new ArgumentException("Invalid REMINDER_24H request.");

            var recipient = await db.DonDatLichSet.AsNoTracking()
                .Where(b => b.Id == id)
                .Select(b => b.EmailSnapshot)
                .SingleAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(recipient))
                return false;

            var dedupeKey = $"REMINDER_24H:{id}:{request.NgayNhac:yyyy-MM-dd}:{request.CaId}";
            if (await db.EmailOutboxSet.AnyAsync(x => x.DedupeKey == dedupeKey, cancellationToken))
                return false;

            var now = clock.GetUtcNow();
            db.EmailOutboxSet.Add(new EmailOutbox
            {
                Loai = "REMINDER_24H",
                DonDatLichId = id,
                NguoiNhan = recipient,
                DedupeKey = dedupeKey,
                TrangThai = EmailOutboxStatus.PENDING,
                GuiLucSomNhat = now,
                CreatedAt = now
            });
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
    }

    private sealed class EnvironmentStub(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "PetSpa.Tests";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Fact]
    public async Task EnqueueDueReminders_Enforces23To25HourWindow_Deduplicates_AndAllowsNewShiftOnReschedule()
    {
        var now = new DateTimeOffset(2035, 1, 1, 10, 0, 0, TimeSpan.Zero);
        var clock = new MutableClock(now);
        var dbName = $"ReminderTest_{Guid.NewGuid():N}";

        var services = new ServiceCollection()
            .AddDbContext<PetSpaDbContext>(o => o.UseInMemoryDatabase(dbName))
            .AddSingleton<TimeProvider>(clock)
            .AddScoped<IEmailOutbox, InMemoryOutbox>()
            .BuildServiceProvider();

        var tomorrow = DateOnly.FromDateTime(now.AddHours(24).Date);
        using (var seedScope = services.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            db.KhachHangSet.Add(new KhachHang { Id = 1, HoTen = "Guest", SoDienThoai = "0901234567", Email = "guest@test.vn" });
            db.CaLamViecSet.AddRange(
                new CaLamViec { Id = 1, TenCa = "Sáng", GioBatDau = new TimeOnly(8, 0), GioKetThuc = new TimeOnly(12, 0), SucChuaPet = 5, TranPhut = 240, IsActive = true },
                new CaLamViec { Id = 2, TenCa = "Chiều", GioBatDau = new TimeOnly(13, 0), GioKetThuc = new TimeOnly(17, 0), SucChuaPet = 5, TranPhut = 240, IsActive = true });
            db.KhungGioDatLichSet.AddRange(
                new KhungGioDatLich { Id = 1, CaLamViecId = 1, Ngay = tomorrow, MoNhanKhach = true, TongSlot = 5, TranPhut = 240 },
                new KhungGioDatLich { Id = 2, CaLamViecId = 2, Ngay = tomorrow, MoNhanKhach = true, TongSlot = 5, TranPhut = 240 });

            DonDatLich Booking(int id, BookingState state, int slotId, TimeSpan offset, string email = "guest@test.vn") =>
                new()
                {
                    Id = id, RequestId = Guid.NewGuid(), Fingerprint = $"fp-{id}", TrackingCode = $"TRK-{id}",
                    KhachHangId = 1, KhungGioId = slotId, TrangThai = state,
                    TenNguoiDat = "Guest", SoDienThoaiSnapshot = "0901234567", EmailSnapshot = email,
                    BatDauDuKien = now.Add(offset), KetThucDuKien = now.Add(offset).AddHours(2), MocCuoiCa = now.Add(offset).AddHours(4),
                    TongTamTinh = 100_000m, EmailDelivery = "SENT"
                };

            db.DonDatLichSet.AddRange(
                Booking(1, BookingState.CONFIRMED, 1, TimeSpan.FromHours(22)),            // excluded: <= 23h
                Booking(2, BookingState.CONFIRMED, 1, TimeSpan.FromHours(23)),            // excluded: boundary 23h (open)
                Booking(3, BookingState.CONFIRMED, 1, TimeSpan.FromHours(23).Add(TimeSpan.FromMinutes(1))), // included
                Booking(4, BookingState.CONFIRMED, 1, TimeSpan.FromHours(25)),            // included: boundary 25h (closed)
                Booking(5, BookingState.CONFIRMED, 1, TimeSpan.FromHours(26)),            // excluded: > 25h
                Booking(6, BookingState.PENDING, 1, TimeSpan.FromHours(24)),              // excluded: not CONFIRMED
                Booking(7, BookingState.CONFIRMED, 1, TimeSpan.FromHours(24), ""));       // excluded: empty email
            await db.SaveChangesAsync();
        }

        var config = new ConfigurationBuilder().Build();
        var scheduler = new ReminderScheduler(
            services.GetRequiredService<IServiceScopeFactory>(),
            config,
            clock,
            NullLogger<ReminderScheduler>.Instance);

        // First run: only #3 and #4 match
        var first = await scheduler.EnqueueDueRemindersAsync();
        first.Should().Be(2);

        // Second consecutive run: deduplicated -> 0 new rows
        var second = await scheduler.EnqueueDueRemindersAsync();
        second.Should().Be(0);

        using (var verifyScope = services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var rows = await db.EmailOutboxSet.OrderBy(x => x.DonDatLichId).ToListAsync();
            rows.Select(x => x.DonDatLichId).Should().Equal(3, 4);
            rows[0].DedupeKey.Should().Be($"REMINDER_24H:3:{tomorrow:yyyy-MM-dd}:1");
            rows[1].DedupeKey.Should().Be($"REMINDER_24H:4:{tomorrow:yyyy-MM-dd}:1");
            (await db.DonDatLichSet.SingleAsync(x => x.Id == 3)).EmailDelivery.Should().Be("QUEUED");
            (await db.DonDatLichSet.SingleAsync(x => x.Id == 1)).EmailDelivery.Should().Be("SENT");
        }

        // Reschedule #3 to shift #2 still inside (now+23h, now+25h] -> sends a new reminder for ca 2
        using (var reschedScope = services.CreateScope())
        {
            var db = reschedScope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var b3 = await db.DonDatLichSet.SingleAsync(x => x.Id == 3);
            b3.KhungGioId = 2;
            b3.BatDauDuKien = now.AddHours(24);
            await db.SaveChangesAsync();
        }

        var third = await scheduler.EnqueueDueRemindersAsync();
        third.Should().Be(1);

        using (var finalScope = services.CreateScope())
        {
            var db = finalScope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var b3Rows = await db.EmailOutboxSet.Where(x => x.DonDatLichId == 3).OrderBy(x => x.Id).ToListAsync();
            b3Rows.Should().HaveCount(2);
            b3Rows[1].DedupeKey.Should().Be($"REMINDER_24H:3:{tomorrow:yyyy-MM-dd}:2");
        }
    }

    [Fact]
    public async Task TestingEnvironment_DisablesBackgroundLoopUnlessEnabled()
    {
        var services = new ServiceCollection()
            .AddDbContext<PetSpaDbContext>(o => o.UseInMemoryDatabase($"ReminderDisabled_{Guid.NewGuid():N}"))
            .AddScoped<IEmailOutbox, InMemoryOutbox>()
            .BuildServiceProvider();

        var disabledConfig = new ConfigurationBuilder().Build();
        var scheduler = new ReminderScheduler(
            services.GetRequiredService<IServiceScopeFactory>(),
            disabledConfig,
            TimeProvider.System,
            NullLogger<ReminderScheduler>.Instance,
            new EnvironmentStub("Testing"));

        await scheduler.StartAsync(CancellationToken.None);
        await scheduler.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));
        scheduler.ExecuteTask.IsCompleted.Should().BeTrue();
        await scheduler.StopAsync(CancellationToken.None);
    }
}
