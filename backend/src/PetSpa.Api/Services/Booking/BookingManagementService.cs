using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Care;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.DTOs.Notification;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Core.Interfaces.Notification;

namespace PetSpa.Api.Services.Booking;

public sealed class BookingManagementService(
    PetSpaDbContext db, SpaCapacityCalculator spaCalculator, HotelCapacityCalculator hotelCalculator, IEmailOutbox emailOutbox,
    IConfiguration configuration, TimeProvider clock)
{
    private const string ConfirmOperation = "BOOKING_CONFIRM";
    private const string CancelOperation = "BOOKING_CANCEL";
    private const string RescheduleOperation = "BOOKING_RESCHEDULE";
    private const string Permission = "BOOKING_APPROVE";
    private const string ReschedulePermission = "BOOKING_RESCHEDULE";
    private const string NoShowAttestation = "Khách không liên hệ";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<ApiResponse<InternalPageBooking>> ListAsync(
        BookingQuery query, int actorId, CancellationToken cancellationToken)
    {
        var state = BookingState.PENDING;
        if (query.TrangThai is not null &&
            (!Enum.TryParse(query.TrangThai, out state) || state.ToString() != query.TrangThai))
            return ApiResponse<InternalPageBooking>.Fail("Trạng thái lịch hẹn không hợp lệ.", "VALIDATION_FAILED");

        if (query.TuNgay is DateOnly from && query.DenNgay is DateOnly to &&
            (from > to || to.DayNumber - from.DayNumber >= 90))
            return ApiResponse<InternalPageBooking>.Fail("Khoảng ngày phải hợp lệ và không vượt quá 90 ngày.", "INVALID_DATE_RANGE");

        try
        {
            if (await GetRoleAsync(actorId, cancellationToken) is null)
                return Forbidden<InternalPageBooking>();

            var matches = db.DonDatLichSet.AsNoTracking().Where(booking => booking.TrangThai == state);
            if (query.TuNgay is DateOnly first)
                matches = matches.Where(booking => booking.KhungGio.Ngay >= first);
            if (query.DenNgay is DateOnly last)
                matches = matches.Where(booking => booking.KhungGio.Ngay <= last);

            var total = await matches.CountAsync(cancellationToken);
            var offset = (query.Trang - 1L) * query.KichThuocTrang;
            if (offset >= total)
                return ApiResponse<InternalPageBooking>.Ok(new InternalPageBooking([], query.Trang, query.KichThuocTrang, total));

            var page = await BookingProjection.IncludeForRead(matches)
                .Include(booking => booking.ChiTietDonDonDatLichItems).ThenInclude(pet => pet.ThuCung)
                .OrderByDescending(booking => booking.CreatedAt).ThenByDescending(booking => booking.Id)
                .Skip((int)offset).Take(query.KichThuocTrang).ToListAsync(cancellationToken);
            var bands = await db.HeSoCanNangSet.AsNoTracking().OrderBy(band => band.CanNangTu).ToListAsync(cancellationToken);
            var badgesByPhone = await CustomerRiskService.ResolveBadgesByPhonesAsync(
                db,
                page.SelectMany(booking => new[] { booking.SoDienThoaiSnapshot, booking.KhachHang?.SoDienThoai }),
                cancellationToken);
            var items = page.Select(booking => BookingProjection.ProjectInternalCurrent(
                booking,
                configuration,
                CustomerRiskService.PickBadge(booking.SoDienThoaiSnapshot, booking.KhachHang?.SoDienThoai, booking.KhachHang, badgesByPhone),
                bands)).ToList();
            return ApiResponse<InternalPageBooking>.Ok(new InternalPageBooking(items, query.Trang, query.KichThuocTrang, total));
        }
        catch (NpgsqlException exception) when (exception.IsTransient)
        {
            return TemporaryFailure<InternalPageBooking>();
        }
    }

    public async Task<ApiResponse<PageHotelStay>> ListHotelStaysAsync(
        HotelStayQuery query, int actorId, CancellationToken cancellationToken)
    {
        if (query.Nhom is not ("DANG_O" or "NHAN_HOM_NAY" or "TRA_HOM_NAY" or "QUA_HAN"))
            return ApiResponse<PageHotelStay>.Fail("Nhóm lưu trú không hợp lệ.", "VALIDATION_FAILED");

        try
        {
            // Unlike the booking routes, this list needs the explicit grant: ADMIN does not bypass it.
            if (!await db.NhanVienSet.AsNoTracking().AnyAsync(employee => employee.Id == actorId && employee.IsActive &&
                    employee.NhanVienQuyenNhanVienItems.Any(grant => grant.MaQuyen == Permission), cancellationToken))
                return Forbidden<PageHotelStay>();

            var today = CareOperation.HcmDate(clock.GetUtcNow());
            var stays = db.ChiTietDonSet.AsNoTracking().Where(pet => pet.LoaiPhongId != null).Select(pet => new
            {
                Pet = pet,
                ConO = pet.CheckInAt != null && pet.BanGiaoAt == null && pet.TraLaiAt == null,
                NgayTra = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(
                    pet.DonDatLich.KetThucDuKien.UtcDateTime, "Asia/Ho_Chi_Minh"))
            });
            stays = query.Nhom switch
            {
                "DANG_O" => stays.Where(stay => stay.ConO),
                "TRA_HOM_NAY" => stays.Where(stay => stay.ConO && stay.NgayTra == today),
                "QUA_HAN" => stays.Where(stay => stay.ConO && stay.NgayTra < today),
                // NHAN_HOM_NAY lists only pets that check-in would still accept today.
                _ => stays.Where(stay => stay.Pet.TrangThaiChamSoc == PetCareState.NOT_ARRIVED &&
                    stay.Pet.DonDatLich.KhungGio.Ngay == today &&
                    (stay.Pet.DonDatLich.TrangThai == BookingState.CONFIRMED ||
                     stay.Pet.DonDatLich.TrangThai == BookingState.IN_PROGRESS &&
                     stay.Pet.DonDatLich.ChiTietDonDonDatLichItems.Any(other => other.CheckInAt != null)) &&
                    stay.Pet.DonDatLich.HoaDonDonDatLichItems.All(invoice => invoice.TrangThai == InvoiceState.REVOKED))
            };

            var total = await stays.CountAsync(cancellationToken);
            var offset = (query.Trang - 1L) * query.KichThuocTrang;
            if (offset >= total)
                return ApiResponse<PageHotelStay>.Ok(new PageHotelStay([], query.Trang, query.KichThuocTrang, total));

            // Ascending return date already puts every overdue stay first.
            var items = await stays.OrderBy(stay => stay.NgayTra).ThenBy(stay => stay.Pet.Id)
                .Skip((int)offset).Take(query.KichThuocTrang)
                .Select(stay => new HotelStay(
                    stay.Pet.DonDatLichId, stay.Pet.Id, stay.Pet.TenPetSnapshot, stay.Pet.LoaiPhong!.TenPhong,
                    stay.Pet.DonDatLich.KhungGio.Ngay, stay.NgayTra, stay.Pet.CheckInAt,
                    stay.Pet.TrangThaiChamSoc.ToString(), stay.Pet.NhanVien!.TenNhanVien,
                    stay.ConO && stay.Pet.TrangThaiChamSoc == PetCareState.CANCELLED,
                    stay.ConO && stay.NgayTra < today,
                    stay.Pet.DonDatLich.TenNguoiDat,
                    stay.Pet.DonDatLich.SoDienThoaiSnapshot))
                .ToListAsync(cancellationToken);
            return ApiResponse<PageHotelStay>.Ok(new PageHotelStay(items, query.Trang, query.KichThuocTrang, total));
        }
        catch (NpgsqlException exception) when (exception.IsTransient)
        {
            return TemporaryFailure<PageHotelStay>();
        }
    }

    public async Task<ApiResponse<IReadOnlyList<RoomCalendarCell>>> GetRoomCalendarAsync(
        DateOnly from, DateOnly to, int actorId, CancellationToken cancellationToken)
    {
        // The calendar's first and last day cannot be converted to UTC or advanced by one day.
        if (from > to || to.DayNumber - from.DayNumber >= 90 || from == DateOnly.MinValue || to == DateOnly.MaxValue)
            return ApiResponse<IReadOnlyList<RoomCalendarCell>>.Fail("Khoảng ngày phải hợp lệ và không vượt quá 90 ngày.", "INVALID_DATE_RANGE");

        try
        {
            if (await GetRoleAsync(actorId, cancellationToken) is null)
                return Forbidden<IReadOnlyList<RoomCalendarCell>>();
            return ApiResponse<IReadOnlyList<RoomCalendarCell>>.Ok(
                await hotelCalculator.GetCalendarAsync(from, to, clock.GetUtcNow(), cancellationToken));
        }
        catch (NpgsqlException exception) when (exception.IsTransient)
        {
            return TemporaryFailure<IReadOnlyList<RoomCalendarCell>>();
        }
    }

    public async Task<ApiResponse<InternalBookingDetailResponse>> GetByIdAsync(
        int id, int actorId, CancellationToken cancellationToken)
    {
        if (id <= 0)
            return ApiResponse<InternalBookingDetailResponse>.Fail("Mã lịch hẹn không hợp lệ.", "VALIDATION_FAILED");

        try
        {
            if (await GetRoleAsync(actorId, cancellationToken) is null)
                return Forbidden<InternalBookingDetailResponse>();

            var booking = await BookingProjection.IncludeForRead(db.DonDatLichSet.AsNoTracking())
                .Include(b => b.ChiTietDonDonDatLichItems).ThenInclude(pet => pet.ThuCung)
                .SingleOrDefaultAsync(b => b.Id == id, cancellationToken);
            if (booking is null)
                return ApiResponse<InternalBookingDetailResponse>.Fail("Không tìm thấy lịch hẹn.", "NOT_FOUND");

            var bands = await db.HeSoCanNangSet.AsNoTracking().OrderBy(band => band.CanNangTu).ToListAsync(cancellationToken);
            var badgesByPhone = await CustomerRiskService.ResolveBadgesByPhonesAsync(
                db, [booking.SoDienThoaiSnapshot, booking.KhachHang?.SoDienThoai], cancellationToken);
            // LatestAsync checks the proof itself; these are the booking and pet states early-ready also requires.
            var proofs = new Dictionary<int, int>();
            if (booking.TrangThai == BookingState.IN_PROGRESS &&
                booking.HoaDonDonDatLichItems.All(invoice => invoice.TrangThai == InvoiceState.REVOKED))
                foreach (var pet in booking.ChiTietDonDonDatLichItems.Where(pet =>
                             pet.LoaiPhongId != null && pet.TrangThaiChamSoc == PetCareState.IN_PROGRESS))
                    if (await EarlyReadyEvidence.LatestAsync(db, pet.Id, cancellationToken) is { } proof)
                        proofs[pet.Id] = proof.MaNhatKy;

            var result = BookingProjection.ProjectInternalDetail(
                booking,
                configuration,
                proofs,
                CustomerRiskService.PickBadge(booking.SoDienThoaiSnapshot, booking.KhachHang?.SoDienThoai, booking.KhachHang, badgesByPhone),
                bands);
            return ApiResponse<InternalBookingDetailResponse>.Ok(result);
        }
        catch (NpgsqlException exception) when (exception.IsTransient)
        {
            return TemporaryFailure<InternalBookingDetailResponse>();
        }
    }

    public async Task<ApiResponse<BookingResponse>> ConfirmAsync(
        int id, BookingCommand request, int actorId, string traceId, CancellationToken cancellationToken)
    {
        var (result, _) = await ApplyAsync(id, actorId, traceId, request.RequestId,
            ConfirmOperation, null, null, cancellationToken);
        return result;
    }

    public async Task<ApiResponse<BookingResponse>> CancelAsync(
        int id, CancelBooking request, int actorId, string traceId, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<CancellationType>(request.LoaiHuy, out var type) || type.ToString() != request.LoaiHuy ||
            string.IsNullOrWhiteSpace(request.LyDo) || request.LyDo.Length > 1000)
            return ApiResponse<BookingResponse>.Fail("Loại hủy hoặc lý do hủy không hợp lệ.", "VALIDATION_FAILED");

        var (result, _) = await ApplyAsync(id, actorId, traceId, request.RequestId,
            CancelOperation, type, request.LyDo.Trim(), cancellationToken);
        return result;
    }

    private async Task<(ApiResponse<BookingResponse> Response, bool Committed)> ApplyAsync(
        int id, int actorId, string traceId, Guid requestId, string operation, CancellationType? cancellationType,
        string? reason, CancellationToken cancellationToken)
    {
        if (id <= 0 || requestId == Guid.Empty)
            return (ApiResponse<BookingResponse>.Fail("Mã lịch hẹn hoặc RequestId không hợp lệ.", "VALIDATION_FAILED"), false);

        try
        {
            if (await GetRoleAsync(actorId, cancellationToken) is null)
                return (Forbidden<BookingResponse>(), false);

            await using var transaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(cancellationToken)
                : null;
            // A request ID is unique for its actor and operation even when callers supply different bookings.
            var key = BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(
                Encoding.UTF8.GetBytes($"booking-management:{actorId}:{operation}:{requestId:N}")));
            if (db.Database.IsRelational())
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({key})", cancellationToken);
            var exists = await BookingRowLock.AcquireAsync(db, id, cancellationToken);

            var role = await GetRoleAsync(actorId, cancellationToken);
            if (role is null)
                return (Forbidden<BookingResponse>(), false);

            var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                new { id, cancellationType, reason }, JsonOptions)));
            var replay = await db.AuditLogSet.AsNoTracking().SingleOrDefaultAsync(
                audit => audit.ActorId == actorId && audit.HanhDong == operation && audit.RequestId == requestId,
                cancellationToken);
            if (replay is not null)
            {
                var response = replay.Fingerprint == fingerprint
                    ? ApiResponse<BookingResponse>.Ok(JsonSerializer.Deserialize<BookingResponse>(replay.KetQua!, JsonOptions)!)
                    : ApiResponse<BookingResponse>.Fail("RequestId đã được sử dụng với dữ liệu khác.", "IDEMPOTENCY_CONFLICT");
                return (response, false);
            }
            if (!exists)
                return (ApiResponse<BookingResponse>.Fail("Không tìm thấy lịch hẹn.", "NOT_FOUND"), false);

            var booking = await BookingProjection.IncludeDetails(db.DonDatLichSet)
                .Include(booking => booking.TienCocDonDatLich)
                .SingleAsync(booking => booking.Id == id, cancellationToken);
            var now = clock.GetUtcNow();
            var previousState = booking.TrangThai;

            if (cancellationType is CancellationType type)
            {
                var error = await ApplyCancellationAsync(booking, type, reason!, actorId, role.Value, now, cancellationToken);
                if (error is not null)
                    return (error, false);
            }
            else
            {
                if (booking.TrangThai != BookingState.PENDING)
                    return (InvalidTransition("Chỉ có thể duyệt lịch hẹn đang chờ duyệt."), false);
                if (booking.TienCocDonDatLich is { TrangThaiYeuCau: not DepositRequestState.DA_DAP_UNG })
                    return (InvalidTransition("Yêu cầu tiền cọc chưa được đáp ứng."), false);
                booking.TrangThai = BookingState.CONFIRMED;
                booking.DuyetBoiId = actorId;
                booking.DuyetAt = now;
            }

            if (!string.IsNullOrWhiteSpace(booking.EmailSnapshot))
                booking.EmailDelivery = "QUEUED";

            booking.UpdatedAt = now;
            var result = WithoutQr(BookingProjection.ProjectCurrent(booking, configuration));
            db.AuditLogSet.Add(new AuditLog
            {
                ActorId = actorId,
                ActorLoai = role.Value.ToString(),
                HanhDong = operation,
                LoaiDoiTuong = "DonDatLich",
                DoiTuongId = booking.Id,
                LyDo = reason,
                RequestId = requestId,
                Fingerprint = fingerprint,
                TraceId = traceId[..Math.Min(40, traceId.Length)],
                Truoc = JsonSerializer.Serialize(new { trangThai = previousState.ToString() }, JsonOptions),
                Sau = JsonSerializer.Serialize(new { trangThai = booking.TrangThai.ToString(),
                    loaiHuy = cancellationType?.ToString() }, JsonOptions),
                KetQua = JsonSerializer.Serialize(result, JsonOptions),
                CreatedAt = now
            });
            await db.SaveChangesAsync(cancellationToken);
            var emailType = cancellationType.HasValue ? "BOOKING_CANCELLED" : "BOOKING_CONFIRMED";
            await emailOutbox.EnqueueAsync(new EnqueueEmailRequest(emailType, booking.Id), cancellationToken);
            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);
            return (ApiResponse<BookingResponse>.Ok(result), true);
        }
        catch (NpgsqlException exception) when (exception.IsTransient)
        {
            return (TemporaryFailure<BookingResponse>(), false);
        }
        catch (DbUpdateException exception) when (exception.InnerException is NpgsqlException { IsTransient: true })
        {
            return (TemporaryFailure<BookingResponse>(), false);
        }
    }

    private async Task<ApiResponse<BookingResponse>?> ApplyCancellationAsync(
        DonDatLich booking, CancellationType type, string reason, int actorId, Role role, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var pets = booking.ChiTietDonDonDatLichItems;
        if (booking.TrangThai is not (BookingState.PENDING or BookingState.CONFIRMED) ||
            pets.Any(pet => pet.CheckInAt is not null || pet.CheckInBoiId is not null))
            return InvalidTransition("Chỉ có thể hủy lịch hẹn trước khi tiếp nhận thú cưng.");

        switch (type)
        {
            case CancellationType.STAFF_REJECTED when booking.TrangThai != BookingState.PENDING:
                return InvalidTransition("Chỉ có thể từ chối lịch hẹn đang chờ duyệt.");
            case CancellationType.NO_SHOW when now < booking.MocCuoiCa.AddMinutes(30):
                return InvalidTransition("Chỉ có thể đánh dấu vắng mặt sau khi ca kết thúc 30 phút.");
            case CancellationType.NO_SHOW when !reason.Equals(NoShowAttestation, StringComparison.OrdinalIgnoreCase) &&
                !(reason.Length > NoShowAttestation.Length + 1 &&
                    reason.StartsWith(NoShowAttestation + ":", StringComparison.OrdinalIgnoreCase)):
                return InvalidTransition("Lý do vắng mặt phải xác nhận “Khách không liên hệ”.");
            case CancellationType.STAFF_CANCELLED or CancellationType.CUSTOMER_CANCELLED
                when booking.BatDauDuKien - now < TimeSpan.FromHours(2) && role != Role.ADMIN:
                return ApiResponse<BookingResponse>.Fail("Chỉ quản trị viên được hủy trong vòng 2 giờ trước ca.", "FORBIDDEN");
        }

        if (booking.PhuPhiDonDatLichItems.Any(fee => fee.HuyAt is null))
            return InvalidTransition("Phải hủy các phụ phí còn hiệu lực trước khi hủy lịch hẹn.");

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

            // EF can reuse the intake slot loaded with the booking before the locks were acquired.
            if (allocations.ContainsKey(booking.KhungGioId))
                await db.Entry(booking.KhungGio).ReloadAsync(cancellationToken);

            if (slots.Count != allocations.Count || slots.Any(slot =>
                    slot.SlotDaDat < allocations[slot.Id].Seats || slot.PhutDaGiu < allocations[slot.Id].Minutes))
                return InvalidTransition("Không thể đối chiếu công suất đã giữ cho lịch hẹn.");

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

            var isRefundEligible = type == CancellationType.STAFF_REJECTED ||
                                   (type != CancellationType.NO_SHOW &&
                                    booking.BatDauDuKien - now >= TimeSpan.FromHours(2));
            if (isRefundEligible && received > 0)
            {
                var alreadyRefundedOrPending = deposit.HoanCocTienCocItems.Sum(x => x.SoTien);
                var refundable = received - alreadyRefundedOrPending;
                if (refundable > 0)
                {
                    var refund = new HoanCoc
                    {
                        RequestId = Guid.NewGuid(),
                        SoTien = refundable,
                        LyDo = string.IsNullOrWhiteSpace(reason) ? "Hoàn cọc do hủy lịch hẹn" : reason,
                        TrangThai = RefundState.CHO_HOAN,
                        TaoBoiId = actorId,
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

        booking.TrangThai = BookingState.CANCELLED;
        booking.LoaiHuy = type;
        booking.LyDoHuy = reason;
        booking.HuyBoiId = actorId;
        booking.HuyAt = now;
        return null;
    }

    public async Task<ApiResponse<BookingResponse>> RescheduleAsync(
        int id, Reschedule request, int actorId, string traceId, CancellationToken cancellationToken)
    {
        if (id <= 0 || request.RequestId == Guid.Empty || request.MaKhungGio <= 0 ||
            string.IsNullOrWhiteSpace(request.LyDo) || request.LyDo.Length > 1000)
            return ApiResponse<BookingResponse>.Fail("Dữ liệu dời lịch không hợp lệ.", "VALIDATION_FAILED");

        try
        {
            var role = await GetRoleAsync(actorId, ReschedulePermission, cancellationToken);
            if (role is null)
                return ApiResponse<BookingResponse>.Fail("Nhân viên không có quyền dời lịch hẹn.", "FORBIDDEN");

            await using var transaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(cancellationToken)
                : null;
            var key = BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(
                Encoding.UTF8.GetBytes($"booking-management:{actorId}:{RescheduleOperation}:{request.RequestId:N}")));
            if (db.Database.IsRelational())
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({key})", cancellationToken);
            var exists = await BookingRowLock.AcquireAsync(db, id, cancellationToken);

            var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                new { id, request.MaKhungGio, request.NgayTra, lyDo = request.LyDo.Trim() }, JsonOptions)));
            var replay = await db.AuditLogSet.AsNoTracking().SingleOrDefaultAsync(
                audit => audit.ActorId == actorId && audit.HanhDong == RescheduleOperation && audit.RequestId == request.RequestId,
                cancellationToken);
            if (replay is not null)
            {
                return replay.Fingerprint == fingerprint
                    ? ApiResponse<BookingResponse>.Ok(JsonSerializer.Deserialize<BookingResponse>(replay.KetQua!, JsonOptions)!)
                    : ApiResponse<BookingResponse>.Fail("RequestId đã được sử dụng với dữ liệu khác.", "IDEMPOTENCY_CONFLICT");
            }
            if (!exists)
                return ApiResponse<BookingResponse>.Fail("Không tìm thấy lịch hẹn.", "NOT_FOUND");

            var booking = await BookingProjection.IncludeDetails(db.DonDatLichSet)
                .SingleAsync(b => b.Id == id, cancellationToken);
            var now = clock.GetUtcNow();

            if (booking.TrangThai is not (BookingState.PENDING or BookingState.CONFIRMED))
                return InvalidTransition("Chỉ có thể dời lịch hẹn ở trạng thái chờ duyệt hoặc đã duyệt.");

            var pets = booking.ChiTietDonDonDatLichItems;
            if (pets.Any(pet => pet.CheckInAt is not null || pet.CheckInBoiId is not null))
                return InvalidTransition("Chỉ có thể dời lịch hẹn trước khi tiếp nhận thú cưng.");
            if (pets.Any(pet => pet.LoaiPhongId.HasValue))
                return InvalidTransition("Không hỗ trợ dời lịch hẹn có lưu trú.");
            if (pets.SelectMany(pet => pet.DichVuTrongDonChiTietDonItems)
                .Any(service => service.TrangThai != OrderServiceState.HUY && service.KhungGioId != booking.KhungGioId))
                return InvalidTransition("Không thể dời lịch hẹn có dịch vụ ở nhiều ca.");

            var newSlot = await db.KhungGioDatLichSet.Include(s => s.CaLamViec)
                .SingleOrDefaultAsync(s => s.Id == request.MaKhungGio, cancellationToken);
            if (newSlot is null || !newSlot.MoNhanKhach)
                return ApiResponse<BookingResponse>.Fail("Khung giờ mới không tồn tại hoặc đã đóng nhận khách.", "CAPACITY_EXCEEDED");

            // Holiday check for intake date
            if (await db.NgayNghiSet.AnyAsync(h => h.Ngay == newSlot.Ngay, cancellationToken))
                return ApiResponse<BookingResponse>.Fail("Ngày hẹn mới trùng ngày nghỉ không nhận khách.", "CAPACITY_EXCEEDED");

            // Calculate active spa seats and minutes
            var activeServices = pets.SelectMany(p => p.DichVuTrongDonChiTietDonItems)
                .Where(s => s.TrangThai != OrderServiceState.HUY).ToList();
            var spaSeats = pets.Count(p => p.DichVuTrongDonChiTietDonItems.Any(s => s.TrangThai != OrderServiceState.HUY));
            var spaMinutes = activeServices.Sum(s => s.ThoiLuongSnapshot);

            if (booking.KhungGioId != newSlot.Id)
            {
                var slotIds = new[] { booking.KhungGioId, newSlot.Id }.Distinct().OrderBy(x => x).ToArray();
                Dictionary<int, KhungGioDatLich> lockedSlots;
                if (db.Database.IsRelational())
                {
                    lockedSlots = await db.KhungGioDatLichSet.FromSqlInterpolated(
                            $"SELECT * FROM khung_gio_dat_lich WHERE id = ANY({slotIds}) ORDER BY id FOR UPDATE")
                        .ToDictionaryAsync(s => s.Id, cancellationToken);
                }
                else
                {
                    var slotIdList = slotIds.ToList();
                    lockedSlots = await db.KhungGioDatLichSet.Where(s => slotIdList.Contains(s.Id))
                        .ToDictionaryAsync(s => s.Id, cancellationToken);
                }

                if (lockedSlots.Count != slotIds.Length)
                    return ApiResponse<BookingResponse>.Fail("Không tìm thấy khung giờ.", "NOT_FOUND");

                var oldSlot = lockedSlots[booking.KhungGioId];
                var targetSlot = lockedSlots[newSlot.Id];

                // Both slots were tracked before the locks were acquired.
                foreach (var slot in lockedSlots.Values)
                    await db.Entry(slot).ReloadAsync(cancellationToken);

                var capacity = await spaCalculator.CheckAsync(
                    [new SpaSlotDemand(targetSlot, spaSeats, spaMinutes)], cancellationToken);
                if (capacity[targetSlot.Id].CapacityError is not null)
                    return ApiResponse<BookingResponse>.Fail("Không đủ công suất ca đã chọn.", "CAPACITY_EXCEEDED");

                oldSlot.SlotDaDat = Math.Max(0, oldSlot.SlotDaDat - spaSeats);
                oldSlot.PhutDaGiu = Math.Max(0, oldSlot.PhutDaGiu - spaMinutes);
                oldSlot.UpdatedAt = now;

                targetSlot.SlotDaDat += spaSeats;
                targetSlot.PhutDaGiu += spaMinutes;
                targetSlot.UpdatedAt = now;
            }

            var oldIntakeId = booking.KhungGioId;
            var oldStart = booking.BatDauDuKien;
            var oldEnd = booking.KetThucDuKien;

            booking.KhungGioId = newSlot.Id;
            booking.KhungGio = newSlot;

            var tz = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
            var startDateTime = newSlot.Ngay.ToDateTime(newSlot.CaLamViec.GioBatDau);
            booking.BatDauDuKien = new DateTimeOffset(startDateTime, tz.GetUtcOffset(startDateTime)).ToUniversalTime();

            var endDateTime = newSlot.Ngay.ToDateTime(newSlot.CaLamViec.GioKetThuc);
            booking.KetThucDuKien = new DateTimeOffset(endDateTime, tz.GetUtcOffset(endDateTime)).ToUniversalTime();

            booking.MocCuoiCa = booking.KetThucDuKien;

            foreach (var service in activeServices.Where(s => s.KhungGioId == oldIntakeId))
            {
                service.KhungGioId = newSlot.Id;
                service.KhungGio = newSlot;
            }

            if (!string.IsNullOrWhiteSpace(booking.EmailSnapshot))
                booking.EmailDelivery = "QUEUED";

            booking.UpdatedAt = now;

            var result = WithoutQr(BookingProjection.ProjectCurrent(booking, configuration));
            db.AuditLogSet.Add(new AuditLog
            {
                ActorId = actorId,
                ActorLoai = role.Value.ToString(),
                HanhDong = RescheduleOperation,
                LoaiDoiTuong = "DonDatLich",
                DoiTuongId = booking.Id,
                LyDo = request.LyDo.Trim(),
                RequestId = request.RequestId,
                Fingerprint = fingerprint,
                TraceId = traceId[..Math.Min(40, traceId.Length)],
                Truoc = JsonSerializer.Serialize(new { khungGioId = oldIntakeId, batDau = oldStart, ketThuc = oldEnd }, JsonOptions),
                Sau = JsonSerializer.Serialize(new { khungGioId = newSlot.Id, batDau = booking.BatDauDuKien, ketThuc = booking.KetThucDuKien }, JsonOptions),
                KetQua = JsonSerializer.Serialize(result, JsonOptions),
                CreatedAt = now
            });

            await db.SaveChangesAsync(cancellationToken);
            await emailOutbox.EnqueueAsync(new EnqueueEmailRequest("BOOKING_RESCHEDULED", booking.Id)
            {
                RequestId = request.RequestId,
                BatDauCu = oldStart,
                KetThucCu = oldEnd,
                BatDauMoi = booking.BatDauDuKien,
                KetThucMoi = booking.KetThucDuKien
            }, cancellationToken);
            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);
            return ApiResponse<BookingResponse>.Ok(result);
        }
        catch (NpgsqlException exception) when (exception.IsTransient)
        {
            return TemporaryFailure<BookingResponse>();
        }
        catch (DbUpdateException exception) when (exception.InnerException is NpgsqlException { IsTransient: true })
        {
            return TemporaryFailure<BookingResponse>();
        }
    }

    private Task<Role?> GetRoleAsync(int actorId, CancellationToken cancellationToken) =>
        GetRoleAsync(actorId, Permission, cancellationToken);

    private Task<Role?> GetRoleAsync(int actorId, string permission, CancellationToken cancellationToken) =>
        db.NhanVienSet.AsNoTracking().Where(employee => employee.Id == actorId && employee.IsActive &&
                (employee.VaiTro == Role.ADMIN || employee.NhanVienQuyenNhanVienItems.Any(p => p.MaQuyen == permission)))
            .Select(employee => (Role?)employee.VaiTro).SingleOrDefaultAsync(cancellationToken);

    private static BookingResponse WithoutQr(BookingResponse response) =>
        response.HoaDon is null ? response : response with { HoaDon = response.HoaDon with { Qr = null } };

    private static ApiResponse<BookingResponse> InvalidTransition(string message) =>
        ApiResponse<BookingResponse>.Fail(message, "INVALID_TRANSITION");

    private static ApiResponse<T> Forbidden<T>() =>
        ApiResponse<T>.Fail("Nhân viên không có quyền duyệt lịch hẹn.", "FORBIDDEN");

    private static ApiResponse<T> TemporaryFailure<T>() =>
        ApiResponse<T>.Fail("Chưa thể xử lý lịch hẹn. Vui lòng thử lại.", "TEMPORARY_FAILURE");
}
