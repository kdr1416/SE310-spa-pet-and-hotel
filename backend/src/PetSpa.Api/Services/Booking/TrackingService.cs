using System.Buffers.Binary;
using System.Data;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Storage;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.DTOs.Care;
using PetSpa.Core.DTOs.Notification;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Care;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Core.Interfaces.Notification;

namespace PetSpa.Api.Services.Booking;

public sealed class TrackingService(
    PetSpaDbContext db, IFileStorageService storage, IEmailOutbox emailOutbox,
    IConfiguration configuration, TimeProvider clock)
{
    private const int AttemptLimit = 5;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<(ApiResponse<TrackingResponse> Response, int? RetryAfterSeconds)> LookupAsync(
        TrackingPair pair, IPAddress? address, CancellationToken cancellationToken)
    {
        try
        {
            var (bookingId, retryAfter) = await VerifyPairAsync(pair, address, cancellationToken);
            if (retryAfter is not null)
                return (ApiResponse<TrackingResponse>.Fail("Tạm khóa tra cứu. Vui lòng thử lại sau.", "RATE_LIMITED"), retryAfter);
            if (bookingId is null)
                return (NotFound(), null);

            DonDatLich? booking;
            await using (var snapshot = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken)
                : null)
            {
                booking = await BookingProjection.IncludeForRead(db.DonDatLichSet.AsNoTracking())
                    .SingleOrDefaultAsync(booking => booking.Id == bookingId && booking.TrackingCode == pair.TrackingCode &&
                        booking.SoDienThoaiSnapshot == pair.SoDienThoai, cancellationToken);
                if (snapshot is not null)
                    await snapshot.CommitAsync(cancellationToken);
            }
            if (booking is null)
                return (NotFound(), null);

            var display = BookingProjection.ProjectCurrent(booking, configuration);
            var files = booking.ChiTietDonDonDatLichItems
                .SelectMany(pet => pet.NhatKyChamSocChiTietDonItems)
                .Where(log => log.ObjectPath is { } path && !string.IsNullOrWhiteSpace(path)
                    && !path.StartsWith("check-in/", StringComparison.Ordinal)
                    && !path.StartsWith("care-logs/", StringComparison.Ordinal))
                .ToDictionary(log => log.Id, log => log.ObjectPath!);
            var signedUrls = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var log in display.ThuCung.SelectMany(pet => pet.NhatKy))
            {
                if (!files.TryGetValue(log.MaNhatKy, out var path))
                    continue;
                if (!signedUrls.TryGetValue(path, out var url))
                {
                    url = (await storage.CreateReadUrlAsync(path, cancellationToken)).AbsoluteUri;
                    signedUrls.Add(path, url);
                }
                log.AnhUrl = url;
            }

            var now = clock.GetUtcNow();
            var actions = new List<string>();
            var canCancel = booking.TrangThai is (BookingState.PENDING or BookingState.CONFIRMED) &&
                            booking.BatDauDuKien - now >= TimeSpan.FromHours(2) &&
                            booking.PhuPhiDonDatLichItems.All(fee => fee.HuyAt is not null) &&
                            !booking.ChiTietDonDonDatLichItems.Any(pet => pet.CheckInAt.HasValue || pet.CheckInBoiId.HasValue);
            if (canCancel)
                actions.Add("CANCEL");

            var response = new TrackingResponse(display.MaDon, display.TrackingCode, display.TrangThai,
                display.BatDauDuKien, display.KetThucDuKien, display.TongTamTinh, display.ThuCung,
                display.HoaDon, display.TienCoc, actions, display.MaKhungGioTra, display.TenCaTra);
            return (ApiResponse<TrackingResponse>.Ok(response), null);
        }
        catch (NpgsqlException exception) when (exception.IsTransient)
        {
            return (TemporaryFailure(), null);
        }
        catch (DbUpdateException exception) when (exception.InnerException is NpgsqlException { IsTransient: true })
        {
            return (TemporaryFailure(), null);
        }
    }

    public async Task<(ApiResponse<BookingResponse> Response, int? RetryAfterSeconds)> CancelAsync(
        TrackingCancel request, IPAddress? address, string traceId, CancellationToken cancellationToken)
    {
        if (request.RequestId == Guid.Empty || string.IsNullOrWhiteSpace(request.LyDo) || request.LyDo.Length > 1000)
            return (ApiResponse<BookingResponse>.Fail("Dữ liệu hủy lịch không hợp lệ.", "VALIDATION_FAILED"), null);

        try
        {
            var (bookingId, retryAfter) = await VerifyPairAsync(
                new TrackingPair(request.SoDienThoai, request.TrackingCode), address, cancellationToken);
            if (retryAfter is not null)
                return (ApiResponse<BookingResponse>.Fail("Tạm khóa tra cứu. Vui lòng thử lại sau.", "RATE_LIMITED"), retryAfter);
            if (bookingId is null)
                return (ApiResponse<BookingResponse>.Fail("Không tìm thấy lịch hẹn với thông tin đã nhập.", "TRACKING_NOT_FOUND"), null);

            await using var transaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(cancellationToken)
                : null;
            var lockKey = BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(
                Encoding.UTF8.GetBytes($"tracking:cancel:{request.RequestId:N}")));
            if (db.Database.IsRelational())
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({lockKey})", cancellationToken);
            await BookingRowLock.AcquireAsync(db, bookingId.Value, cancellationToken);

            var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                new { bookingId = bookingId.Value, request.TrackingCode, request.SoDienThoai, lyDo = request.LyDo.Trim() }, JsonOptions)));
            var replay = await db.AuditLogSet.AsNoTracking().SingleOrDefaultAsync(
                audit => audit.HanhDong == "TRACKING_CANCEL" && audit.RequestId == request.RequestId, cancellationToken);
            if (replay is not null)
            {
                var response = replay.Fingerprint == fingerprint
                    ? ApiResponse<BookingResponse>.Ok(JsonSerializer.Deserialize<BookingResponse>(replay.KetQua!, JsonOptions)!)
                    : ApiResponse<BookingResponse>.Fail("RequestId đã được sử dụng với dữ liệu khác.", "IDEMPOTENCY_CONFLICT");
                return (response, null);
            }

            var booking = await BookingProjection.IncludeDetails(db.DonDatLichSet)
                .SingleOrDefaultAsync(b => b.Id == bookingId.Value, cancellationToken);
            if (booking is null)
                return (ApiResponse<BookingResponse>.Fail("Không tìm thấy lịch hẹn với thông tin đã nhập.", "TRACKING_NOT_FOUND"), null);

            var now = clock.GetUtcNow();
            if (booking.TrangThai is not (BookingState.PENDING or BookingState.CONFIRMED))
                return (ApiResponse<BookingResponse>.Fail("Chỉ có thể hủy lịch hẹn đang chờ duyệt hoặc đã xác nhận.", "INVALID_TRANSITION"), null);

            var pets = booking.ChiTietDonDonDatLichItems;
            if (pets.Any(p => p.CheckInAt.HasValue || p.CheckInBoiId.HasValue))
                return (ApiResponse<BookingResponse>.Fail("Chỉ có thể hủy lịch hẹn trước khi tiếp nhận thú cưng.", "INVALID_TRANSITION"), null);

            if (booking.BatDauDuKien - now < TimeSpan.FromHours(2))
                return (ApiResponse<BookingResponse>.Fail("Khách hàng chỉ có thể tự hủy lịch hẹn trước giờ hẹn ít nhất 2 giờ.", "INVALID_TRANSITION"), null);
            if (booking.PhuPhiDonDatLichItems.Any(fee => fee.HuyAt is null))
                return (ApiResponse<BookingResponse>.Fail("Lịch hẹn còn phụ phí hiệu lực. Vui lòng liên hệ PetSpa để được hỗ trợ.", "INVALID_TRANSITION"), null);

            var allocations = pets.SelectMany(pet => pet.DichVuTrongDonChiTietDonItems)
                .Where(service => service.TrangThai != OrderServiceState.HUY)
                .GroupBy(service => service.KhungGioId)
                .ToDictionary(group => group.Key, group =>
                    (Seats: group.Select(service => service.ChiTietDonId).Distinct().Count(),
                        Minutes: group.Sum(service => service.ThoiLuongSnapshot)));
            if (allocations.Count > 0)
            {
                List<KhungGioDatLich> slots;
                if (db.Database.IsRelational())
                {
                    var slotIds = allocations.Keys.ToArray();
                    slots = await db.KhungGioDatLichSet.FromSqlInterpolated(
                            $"SELECT * FROM khung_gio_dat_lich WHERE id = ANY({slotIds}) ORDER BY id FOR UPDATE")
                        .ToListAsync(cancellationToken);
                }
                else
                {
                    var slotIds = allocations.Keys.ToList();
                    slots = await db.KhungGioDatLichSet.Where(s => slotIds.Contains(s.Id)).ToListAsync(cancellationToken);
                }

                if (allocations.ContainsKey(booking.KhungGioId))
                    await db.Entry(booking.KhungGio).ReloadAsync(cancellationToken);

                if (slots.Count != allocations.Count || slots.Any(slot =>
                        slot.SlotDaDat < allocations[slot.Id].Seats || slot.PhutDaGiu < allocations[slot.Id].Minutes))
                    return (ApiResponse<BookingResponse>.Fail("Không thể đối chiếu công suất đã giữ cho lịch hẹn.", "INVALID_TRANSITION"), null);

                foreach (var slot in slots)
                {
                    var allocation = allocations[slot.Id];
                    slot.SlotDaDat -= allocation.Seats;
                    slot.PhutDaGiu -= allocation.Minutes;
                    slot.UpdatedAt = now;
                }
            }

            if (booking.TienCocDonDatLich is not null)
            {
                var deposit = booking.TienCocDonDatLich;
                var received = deposit.GiaoDichThuTienCocItems.Sum(x => x.SoTien);
                if (deposit.TrangThaiYeuCau == DepositRequestState.CHO_THU)
                {
                    deposit.TrangThaiYeuCau = DepositRequestState.HUY;
                    deposit.KetThucAt = now;
                    deposit.UpdatedAt = now;
                }

                if (received > 0)
                {
                    var alreadyRefunded = deposit.HoanCocTienCocItems.Sum(x => x.SoTien);
                    var refundable = received - alreadyRefunded;
                    if (refundable > 0)
                    {
                        var staffId = booking.DuyetBoiId ?? booking.TaoBoiId ??
                            await db.NhanVienSet.Where(nv => nv.VaiTro == Role.ADMIN && nv.IsActive).Select(nv => nv.Id).FirstOrDefaultAsync(cancellationToken);
                        var refund = new HoanCoc
                        {
                            RequestId = request.RequestId,
                            SoTien = refundable,
                            LyDo = request.LyDo.Trim(),
                            TrangThai = RefundState.CHO_HOAN,
                            TaoBoiId = staffId,
                            TienCocId = deposit.Id,
                            CreatedAt = now,
                            UpdatedAt = now
                        };
                        db.HoanCocSet.Add(refund);
                        if (!deposit.HoanCocTienCocItems.Contains(refund))
                            deposit.HoanCocTienCocItems.Add(refund);
                    }
                }
            }

            var previousState = booking.TrangThai;
            booking.TrangThai = BookingState.CANCELLED;
            booking.LoaiHuy = CancellationType.CUSTOMER_CANCELLED;
            booking.LyDoHuy = request.LyDo.Trim();
            booking.HuyAt = now;
            booking.UpdatedAt = now;
            if (!string.IsNullOrWhiteSpace(booking.EmailSnapshot))
                booking.EmailDelivery = "QUEUED";

            var result = BookingProjection.ProjectCurrent(booking, configuration);
            db.AuditLogSet.Add(new AuditLog
            {
                ActorId = null,
                ActorLoai = "CUSTOMER",
                HanhDong = "TRACKING_CANCEL",
                LoaiDoiTuong = "DonDatLich",
                DoiTuongId = booking.Id,
                LyDo = request.LyDo.Trim(),
                RequestId = request.RequestId,
                Fingerprint = fingerprint,
                TraceId = traceId[..Math.Min(40, traceId.Length)],
                Truoc = JsonSerializer.Serialize(new { trangThai = previousState.ToString() }, JsonOptions),
                Sau = JsonSerializer.Serialize(new { trangThai = booking.TrangThai.ToString(), loaiHuy = CancellationType.CUSTOMER_CANCELLED.ToString() }, JsonOptions),
                KetQua = JsonSerializer.Serialize(result, JsonOptions),
                CreatedAt = now
            });

            await db.SaveChangesAsync(cancellationToken);
            await emailOutbox.EnqueueAsync(new EnqueueEmailRequest("BOOKING_CANCELLED", booking.Id), cancellationToken);
            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);
            return (ApiResponse<BookingResponse>.Ok(result), null);
        }
        catch (NpgsqlException exception) when (exception.IsTransient)
        {
            return (ApiResponse<BookingResponse>.Fail("Chưa thể xử lý yêu cầu. Vui lòng thử lại.", "TEMPORARY_FAILURE"), null);
        }
        catch (DbUpdateException exception) when (exception.InnerException is NpgsqlException { IsTransient: true })
        {
            return (ApiResponse<BookingResponse>.Fail("Chưa thể xử lý yêu cầu. Vui lòng thử lại.", "TEMPORARY_FAILURE"), null);
        }
    }

    public async Task<ApiResponse<Acknowledged>> ResendAsync(
        TrackingResend request, CancellationToken cancellationToken)
    {
        try
        {
            var matches = db.DonDatLichSet.AsNoTracking().Where(booking =>
                booking.SoDienThoaiSnapshot == request.SoDienThoai &&
                booking.EmailSnapshot == request.Email &&
                booking.TrangThai != BookingState.COMPLETED &&
                booking.TrangThai != BookingState.CANCELLED);

            if (request.NgayHen is DateOnly appointmentDate)
            {
                matches = matches.Where(booking => booking.KhungGio.Ngay == appointmentDate);
            }

            var bookingIds = await matches.OrderBy(booking => booking.Id)
                .Select(booking => booking.Id)
                .ToListAsync(cancellationToken);

            if (bookingIds.Count > 0)
            {
                await using var tx = db.Database.IsRelational()
                    ? await db.Database.BeginTransactionAsync(cancellationToken)
                    : null;
                await emailOutbox.EnqueueAsync(
                    new EnqueueEmailRequest("TRACKING_RESEND") { DanhSachMaDon = bookingIds },
                    cancellationToken);
                if (tx is not null)
                    await tx.CommitAsync(cancellationToken);
            }
        }
        catch
        {
            // Ignore DB errors to preserve 202 response
        }

        return ApiResponse<Acknowledged>.Ok(
            new Acknowledged(true, "Nếu email tồn tại trong hệ thống, mã theo dõi sẽ được gửi lại."));
    }

    public async Task<(ApiResponse<ReviewDto> Response, int? RetryAfterSeconds)> SubmitReviewAsync(
        CreateTrackingReviewRequest request, IPAddress? address, string traceId, CancellationToken cancellationToken)
    {
        if (request.RequestId == Guid.Empty || request.SoSao is < 1 or > 5 ||
            (request.BinhLuan is not null && request.BinhLuan.Trim().Length > 2000))
        {
            return (ApiResponse<ReviewDto>.Fail("Dữ liệu đánh giá không hợp lệ.", "VALIDATION_FAILED"), null);
        }

        try
        {
            var (bookingId, retryAfter) = await VerifyPairAsync(
                new TrackingPair(request.SoDienThoai, request.TrackingCode), address, cancellationToken);
            if (retryAfter is not null)
                return (ApiResponse<ReviewDto>.Fail("Tạm khóa tra cứu. Vui lòng thử lại sau.", "RATE_LIMITED"), retryAfter);
            if (bookingId is null)
                return (ApiResponse<ReviewDto>.Fail("Không tìm thấy lịch hẹn với thông tin đã nhập.", "TRACKING_NOT_FOUND"), null);

            await using var transaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(cancellationToken)
                : null;
            await BookingRowLock.AcquireAsync(db, bookingId.Value, cancellationToken);

            var cleanComment = string.IsNullOrWhiteSpace(request.BinhLuan) ? null : request.BinhLuan.Trim();
            var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                bookingId = bookingId.Value,
                request.TrackingCode,
                request.SoDienThoai,
                request.SoSao,
                binhLuan = cleanComment,
                request.MaChiTietDon,
                request.MaDichVuTrongDon
            }, JsonOptions)));

            var replay = await db.AuditLogSet.AsNoTracking().SingleOrDefaultAsync(
                audit => audit.HanhDong == "TRACKING_REVIEW_CREATE" && audit.RequestId == request.RequestId,
                cancellationToken);
            if (replay is not null)
            {
                var replayResponse = replay.Fingerprint == fingerprint && replay.KetQua is not null
                    ? ApiResponse<ReviewDto>.Ok(JsonSerializer.Deserialize<ReviewDto>(replay.KetQua, JsonOptions)!, "Cảm ơn bạn đã gửi đánh giá.")
                    : ApiResponse<ReviewDto>.Fail("RequestId đã được sử dụng với dữ liệu khác.", "IDEMPOTENCY_CONFLICT");
                return (replayResponse, null);
            }

            var booking = await db.DonDatLichSet
                .Include(b => b.KhachHang)
                .Include(b => b.ChiTietDonDonDatLichItems)
                    .ThenInclude(p => p.DichVuTrongDonChiTietDonItems)
                .SingleOrDefaultAsync(b => b.Id == bookingId.Value, cancellationToken);
            if (booking is null)
                return (ApiResponse<ReviewDto>.Fail("Không tìm thấy lịch hẹn với thông tin đã nhập.", "TRACKING_NOT_FOUND"), null);

            if (booking.TrangThai != BookingState.COMPLETED)
            {
                return (ApiResponse<ReviewDto>.Fail(
                    "Chỉ có thể gửi đánh giá sau khi lịch hẹn đã hoàn tất.",
                    "INVALID_TRANSITION"), null);
            }

            var alreadyReviewed = await db.DanhGiaSet.AsNoTracking().AnyAsync(
                r => r.DonDatLichId == booking.Id && r.ChiTietDonId == request.MaChiTietDon,
                cancellationToken);
            if (alreadyReviewed)
            {
                return (ApiResponse<ReviewDto>.Fail(
                    "Đơn đặt lịch này đã được gửi đánh giá trước đó.",
                    "REVIEW_ALREADY_EXISTS"), null);
            }

            ChiTietDon? targetPet = null;
            if (request.MaChiTietDon.HasValue)
            {
                targetPet = booking.ChiTietDonDonDatLichItems.SingleOrDefault(p => p.Id == request.MaChiTietDon.Value);
                if (targetPet is null)
                    return (ApiResponse<ReviewDto>.Fail("Thú cưng không thuộc đơn đặt lịch này.", "VALIDATION_FAILED"), null);
            }

            if (request.MaDichVuTrongDon.HasValue)
            {
                var hasService = booking.ChiTietDonDonDatLichItems
                    .SelectMany(p => p.DichVuTrongDonChiTietDonItems)
                    .Any(s => s.Id == request.MaDichVuTrongDon.Value &&
                              (!request.MaChiTietDon.HasValue || s.ChiTietDonId == request.MaChiTietDon.Value));
                if (!hasService)
                    return (ApiResponse<ReviewDto>.Fail("Dịch vụ không thuộc đơn đặt lịch này.", "VALIDATION_FAILED"), null);
            }

            var now = clock.GetUtcNow();
            var review = new DanhGia
            {
                SoSao = request.SoSao,
                BinhLuan = cleanComment,
                DonDatLichId = booking.Id,
                KhachHangId = booking.KhachHangId,
                ChiTietDonId = request.MaChiTietDon,
                DichVuTrongDonId = request.MaDichVuTrongDon,
                CreatedAt = now,
                UpdatedAt = now
            };
            db.DanhGiaSet.Add(review);
            await db.SaveChangesAsync(cancellationToken);

            var dto = new ReviewDto(
                review.Id,
                booking.Id,
                booking.TrackingCode,
                booking.TenNguoiDat,
                targetPet?.TenPetSnapshot,
                review.SoSao,
                review.BinhLuan,
                review.CreatedAt);

            db.AuditLogSet.Add(new AuditLog
            {
                ActorId = null,
                ActorLoai = "CUSTOMER",
                HanhDong = "TRACKING_REVIEW_CREATE",
                LoaiDoiTuong = "DanhGia",
                DoiTuongId = review.Id,
                RequestId = request.RequestId,
                Fingerprint = fingerprint,
                TraceId = traceId[..Math.Min(40, traceId.Length)],
                Sau = JsonSerializer.Serialize(new { review.Id, review.DonDatLichId, review.SoSao }, JsonOptions),
                KetQua = JsonSerializer.Serialize(dto, JsonOptions),
                CreatedAt = now
            });

            await db.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);

            return (ApiResponse<ReviewDto>.Ok(dto, "Cảm ơn bạn đã gửi đánh giá."), null);
        }
        catch (NpgsqlException exception) when (exception.IsTransient)
        {
            return (ApiResponse<ReviewDto>.Fail("Chưa thể gửi đánh giá. Vui lòng thử lại.", "TEMPORARY_FAILURE"), null);
        }
        catch (DbUpdateException exception) when (exception.InnerException is NpgsqlException { IsTransient: true })
        {
            return (ApiResponse<ReviewDto>.Fail("Chưa thể gửi đánh giá. Vui lòng thử lại.", "TEMPORARY_FAILURE"), null);
        }
    }

    public async Task<(int StatusCode, ApiResponse<PageReview> Response)> ListAdminReviewsAsync(
        int actorId, int trang, int kichThuocTrang, int? soSao, CancellationToken cancellationToken)
    {
        var hasGrant = await db.NhanVienSet.AsNoTracking().AnyAsync(e =>
            e.Id == actorId && e.IsActive &&
            e.NhanVienQuyenNhanVienItems.Any(g => g.MaQuyen == "REVIEW_READ"), cancellationToken);
        if (!hasGrant)
        {
            return (403, ApiResponse<PageReview>.Fail(
                "Bạn không có quyền xem đánh giá khách hàng.",
                "FORBIDDEN"));
        }

        var page = Math.Max(1, trang);
        var pageSize = Math.Clamp(kichThuocTrang, 1, 100);

        var query = db.DanhGiaSet.AsNoTracking()
            .Include(r => r.DonDatLich)
            .Include(r => r.ChiTietDon)
            .AsQueryable();

        if (soSao is >= 1 and <= 5)
            query = query.Where(r => r.SoSao == soSao.Value);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(r => new ReviewDto(
                r.Id,
                r.DonDatLichId,
                r.DonDatLich.TrackingCode,
                r.DonDatLich.TenNguoiDat,
                r.ChiTietDon != null ? r.ChiTietDon.TenPetSnapshot : null,
                r.SoSao,
                r.BinhLuan,
                r.CreatedAt))
            .ToListAsync(cancellationToken);

        return (200, ApiResponse<PageReview>.Ok(new PageReview(items, page, pageSize, total)));
    }

    private async Task<(int? BookingId, int? RetryAfter)> VerifyPairAsync(
        TrackingPair pair, IPAddress? address, CancellationToken cancellationToken)
    {
        var configuredSecret = configuration["Tracking:SecretKey"];
        var secret = string.IsNullOrWhiteSpace(configuredSecret) ? configuration["Jwt:SecretKey"] : configuredSecret;
        if (string.IsNullOrWhiteSpace(secret))
            throw new InvalidOperationException("Tracking:SecretKey hoặc Jwt:SecretKey chưa được cấu hình.");

        var key = Encoding.UTF8.GetBytes(secret);
        var ip = address is { IsIPv4MappedToIPv6: true } ? address.MapToIPv4() : address;
        var ipHash = Hash(key, "ip", ip?.ToString() ?? "unknown");
        var phoneHash = Hash(key, "phone", pair.SoDienThoai);
        var pairLock = BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(
            Encoding.UTF8.GetBytes($"tracking:{ipHash}:{phoneHash}")));

        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        if (db.Database.IsRelational())
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({pairLock})", cancellationToken);
        var counter = await db.BaoVeTrackingSet.SingleOrDefaultAsync(
            entry => entry.KhoaIpHash == ipHash && entry.KhoaSdtHash == phoneHash, cancellationToken);
        var now = clock.GetUtcNow();
        if (counter?.KhoaDen is DateTimeOffset lockedUntil && lockedUntil > now)
            return (null, (int)Math.Ceiling((lockedUntil - now).TotalSeconds));

        var bookingId = await db.DonDatLichSet.AsNoTracking()
            .Where(booking => booking.TrackingCode == pair.TrackingCode && booking.SoDienThoaiSnapshot == pair.SoDienThoai)
            .Select(booking => (int?)booking.Id).SingleOrDefaultAsync(cancellationToken);

        if (counter is not null && (counter.KhoaDen.HasValue || now - counter.BatDauCuaSo >= Window))
        {
            counter.KhoaDen = null;
            counter.SoLanSai = 0;
            counter.BatDauCuaSo = now;
            counter.UpdatedAt = now;
        }
        if (bookingId is null)
        {
            if (counter is null)
            {
                counter = new BaoVeTracking
                {
                    KhoaIpHash = ipHash, KhoaSdtHash = phoneHash, BatDauCuaSo = now, CreatedAt = now
                };
                db.BaoVeTrackingSet.Add(counter);
            }
            if (counter.SoLanSai == 0)
                counter.BatDauCuaSo = now;
            counter.SoLanSai++;
            counter.UpdatedAt = now;
            if (counter.SoLanSai >= AttemptLimit)
                counter.KhoaDen = now + Window;
        }

        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);
        return (bookingId, counter?.KhoaDen is not null ? (int)Window.TotalSeconds : null);
    }

    private static string Hash(byte[] key, string label, string value) =>
        Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"petspa:tracking:v1:{label}:{value}")));

    public async Task<(int StatusCode, ApiResponse<Acknowledged> Response)> UnlockAsync(
        TrackingUnlockRequest request, int actorId, string traceId, CancellationToken cancellationToken)
    {
        var actor = await db.NhanVienSet.AsNoTracking()
            .SingleOrDefaultAsync(e => e.Id == actorId && e.IsActive &&
                e.NhanVienQuyenNhanVienItems.Any(g => g.MaQuyen == "TRACKING_UNLOCK"), cancellationToken);
        if (actor is null)
        {
            return (StatusCodes.Status403Forbidden, ApiResponse<Acknowledged>.Fail(
                "Bạn không có quyền mở khóa tra cứu tracking.", "FORBIDDEN", traceId: traceId));
        }

        if (!IPAddress.TryParse(request.Ip.Trim(), out var parsedIp))
        {
            return (StatusCodes.Status400BadRequest, ApiResponse<Acknowledged>.Fail(
                "Địa chỉ IP không hợp lệ.", "VALIDATION_FAILED",
                [new ApiErrorItem { Field = "ip", Message = "Địa chỉ IP không hợp lệ." }], traceId));
        }

        var configuredSecret = configuration["Tracking:SecretKey"];
        var secret = string.IsNullOrWhiteSpace(configuredSecret) ? configuration["Jwt:SecretKey"] : configuredSecret;
        if (string.IsNullOrWhiteSpace(secret))
            throw new InvalidOperationException("Tracking:SecretKey hoặc Jwt:SecretKey chưa được cấu hình.");

        var normalizedIp = parsedIp.IsIPv4MappedToIPv6 ? parsedIp.MapToIPv4() : parsedIp;
        var key = Encoding.UTF8.GetBytes(secret);
        var ipHash = Hash(key, "ip", normalizedIp.ToString());
        var phoneHash = Hash(key, "phone", request.SoDienThoai.Trim());
        var trimmedReason = request.LyDo.Trim();

        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            op = "TRACKING_UNLOCK",
            ipHash,
            phoneHash,
            lyDo = trimmedReason
        }, JsonOptions)));

        try
        {
            await using var transaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(cancellationToken)
                : null;

            if (db.Database.IsRelational())
            {
                var scopeLock = BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(
                    Encoding.UTF8.GetBytes($"tracking:{ipHash}:{phoneHash}")));
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({scopeLock})", cancellationToken);
            }

            var replay = await db.AuditLogSet.AsNoTracking()
                .SingleOrDefaultAsync(a => a.ActorId == actorId && a.HanhDong == "TRACKING_UNLOCK" && a.RequestId == request.RequestId, cancellationToken);
            if (replay is not null)
            {
                if (replay.Fingerprint == fingerprint && replay.KetQua is not null &&
                    JsonSerializer.Deserialize<Acknowledged>(replay.KetQua, JsonOptions) is { } cached)
                {
                    return (StatusCodes.Status200OK, ApiResponse<Acknowledged>.Ok(cached, "Yêu cầu đã được thực hiện."));
                }

                return (StatusCodes.Status409Conflict, ApiResponse<Acknowledged>.Fail(
                    "RequestId đã được sử dụng với dữ liệu khác.", "IDEMPOTENCY_CONFLICT", traceId: traceId));
            }

            var entry = await db.BaoVeTrackingSet
                .SingleOrDefaultAsync(x => x.KhoaIpHash == ipHash && x.KhoaSdtHash == phoneHash, cancellationToken);

            var now = clock.GetUtcNow();
            object? before = null;
            if (entry is not null)
            {
                before = new
                {
                    entry.Id,
                    entry.SoLanSai,
                    entry.KhoaDen,
                    entry.BatDauCuaSo,
                    entry.MoAt,
                    entry.MoBoiId
                };

                entry.SoLanSai = 0;
                entry.KhoaDen = null;
                entry.BatDauCuaSo = now;
                entry.MoAt = now;
                entry.MoBoiId = actorId;
                entry.UpdatedAt = now;
            }

            var ack = new Acknowledged(true, "Đã mở khóa phạm vi tra cứu tracking.");
            db.AuditLogSet.Add(new AuditLog
            {
                ActorId = actorId,
                ActorLoai = actor.VaiTro.ToString(),
                HanhDong = "TRACKING_UNLOCK",
                LoaiDoiTuong = "BaoVeTracking",
                DoiTuongId = entry?.Id,
                LyDo = trimmedReason,
                RequestId = request.RequestId,
                Fingerprint = fingerprint,
                TraceId = traceId[..Math.Min(40, traceId.Length)],
                Truoc = before is null ? null : JsonSerializer.Serialize(before, JsonOptions),
                Sau = JsonSerializer.Serialize(new { unlocked = true, existed = entry is not null }, JsonOptions),
                KetQua = JsonSerializer.Serialize(ack, JsonOptions),
                CreatedAt = now
            });

            await db.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
                await transaction.CommitAsync(CancellationToken.None);

            return (StatusCodes.Status200OK, ApiResponse<Acknowledged>.Ok(ack, ack.ThongBao));
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ix_audit_log_actor_id_hanh_dong_request_id" })
        {
            db.ChangeTracker.Clear();
            var replay = await db.AuditLogSet.AsNoTracking()
                .SingleOrDefaultAsync(a => a.ActorId == actorId && a.HanhDong == "TRACKING_UNLOCK" && a.RequestId == request.RequestId, cancellationToken);
            if (replay is not null && replay.Fingerprint == fingerprint && replay.KetQua is not null &&
                JsonSerializer.Deserialize<Acknowledged>(replay.KetQua, JsonOptions) is { } cached)
            {
                return (StatusCodes.Status200OK, ApiResponse<Acknowledged>.Ok(cached, "Yêu cầu đã được thực hiện."));
            }

            return (StatusCodes.Status409Conflict, ApiResponse<Acknowledged>.Fail(
                "RequestId đã được sử dụng với dữ liệu khác.", "IDEMPOTENCY_CONFLICT", traceId: traceId));
        }
        catch (Exception ex) when (ex is NpgsqlException { IsTransient: true } || ex.InnerException is NpgsqlException { IsTransient: true })
        {
            return (StatusCodes.Status503ServiceUnavailable, ApiResponse<Acknowledged>.Fail(
                "Hệ thống đang bận, vui lòng thử lại.", "TEMPORARY_FAILURE", traceId: traceId));
        }
    }

    private static ApiResponse<TrackingResponse> NotFound() =>
        ApiResponse<TrackingResponse>.Fail("Không tìm thấy lịch hẹn với thông tin đã nhập.", "TRACKING_NOT_FOUND");

    private static ApiResponse<TrackingResponse> TemporaryFailure() =>
        ApiResponse<TrackingResponse>.Fail("Chưa thể tra cứu lịch hẹn. Vui lòng thử lại.", "TEMPORARY_FAILURE");
}
