using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PetSpa.Api.Services.Billing;
using PetSpa.Core.DTOs.Billing;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.DTOs.Care;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Enums;

namespace PetSpa.Api.Services.Booking;

public static class BookingProjection
{
    internal static IQueryable<DonDatLich> IncludeDetails(IQueryable<DonDatLich> bookings) =>
        bookings
            .Include(booking => booking.KhachHang)
            .Include(booking => booking.KhungGio)
            .Include(booking => booking.ChiTietDonDonDatLichItems).ThenInclude(pet => pet.NhanVien)
            .Include(booking => booking.ChiTietDonDonDatLichItems).ThenInclude(pet => pet.DichVuTrongDonChiTietDonItems)
                .ThenInclude(service => service.ThanhPhanDichVuTrongDonDichVuTrongDonItems)
            .Include(booking => booking.ChiTietDonDonDatLichItems).ThenInclude(pet => pet.NhatKyChamSocChiTietDonItems)
                .ThenInclude(log => log.NhanVien)
            .Include(booking => booking.HoaDonDonDatLichItems).ThenInclude(invoice => invoice.TaoBoi)
            .Include(booking => booking.HoaDonDonDatLichItems).ThenInclude(invoice => invoice.CtHoaDonHoaDonItems)
            .Include(booking => booking.TienCocDonDatLich).ThenInclude(deposit => deposit!.GiaoDichThuTienCocItems)
            .Include(booking => booking.TienCocDonDatLich).ThenInclude(deposit => deposit!.HoanCocTienCocItems)
            .Include(booking => booking.PhuPhiDonDatLichItems)
            .AsSplitQuery();

    // Read-only queries: a command that tracked these slots before locking them would reuse stale capacity counters.
    internal static IQueryable<DonDatLich> IncludeForRead(IQueryable<DonDatLich> bookings) =>
        IncludeDetails(bookings)
            .Include(booking => booking.CaTra).ThenInclude(slot => slot!.CaLamViec)
            .Include(booking => booking.ChiTietDonDonDatLichItems).ThenInclude(pet => pet.DichVuTrongDonChiTietDonItems)
                .ThenInclude(service => service.KhungGio).ThenInclude(slot => slot.CaLamViec);

    internal static BookingResponse ProjectCurrent(DonDatLich booking, IConfiguration configuration, bool includeInternalDetails = false)
    {
        var invoice = booking.HoaDonDonDatLichItems.OrderBy(invoice => invoice.TrangThai == InvoiceState.REVOKED)
            .ThenByDescending(invoice => invoice.Id).FirstOrDefault();
        return Project(booking, invoice is null ? null : InvoiceProjection.Project(invoice, configuration, includeInternalDetails: false), includeInternalDetails);
    }

    internal static InternalBookingListItem ProjectInternalCurrent(
        DonDatLich booking, IConfiguration configuration, CustomerRiskBadgeDto? riskBadge, List<HeSoCanNang> bands)
    {
        var current = ProjectCurrent(booking, configuration, includeInternalDetails: true);
        var entities = booking.ChiTietDonDonDatLichItems.ToDictionary(pet => pet.Id);
        var pets = current.ThuCung.Select(pet =>
        {
            var entity = entities[pet.MaChiTietDon];
            return new InternalBookingListPet
            {
                MaChiTietDon = pet.MaChiTietDon,
                MaThuCung = pet.MaThuCung,
                TenThuCung = pet.TenThuCung,
                TrangThai = pet.TrangThai,
                CanNangChot = pet.CanNangChot,
                SizeThucTe = pet.SizeThucTe,
                SizeChot = pet.SizeChot,
                TinhTrangLong = pet.TinhTrangLong,
                MaLoaiPhong = pet.MaLoaiPhong,
                TenNhanVienPhuTrach = pet.TenNhanVienPhuTrach,
                DichVu = pet.DichVu,
                NhatKy = pet.NhatKy,
                NhanSom = pet.NhanSom,
                BanGiaoAt = pet.BanGiaoAt,
                TraLaiAt = pet.TraLaiAt,
                ChamSocRieng = pet.ChamSocRieng,
                LoaiPet = entity.ThuCung?.LoaiPet.ToString(),
                SizeDuKien = BookedPetInfo.ExpectedSize(entity, bands)
            };
        }).ToArray();

        return new InternalBookingListItem(
            current.MaDon, current.TrackingCode, current.TrangThai, current.BatDauDuKien, current.KetThucDuKien,
            current.LienHe, current.TongTamTinh, pets, current.TienCoc, current.HoaDon, current.EmailDelivery,
            current.PhuPhi, riskBadge, booking.MocCuoiCa, current.MaKhungGioTra, current.TenCaTra);
    }

    // E10b only. Shared BookingPet/OrderService stay free of these fields so public responses cannot leak them.
    internal static InternalBookingDetailResponse ProjectInternalDetail(
        DonDatLich booking, IConfiguration configuration, IReadOnlyDictionary<int, int> usableProofs,
        CustomerRiskBadgeDto? riskBadge, List<HeSoCanNang> bands)
    {
        var current = ProjectCurrent(booking, configuration, includeInternalDetails: true);
        var entities = booking.ChiTietDonDonDatLichItems.ToDictionary(pet => pet.Id);
        var pets = current.ThuCung.Select(pet =>
        {
            var entity = entities[pet.MaChiTietDon];
            var lines = entity.DichVuTrongDonChiTietDonItems.ToDictionary(line => line.Id);
            return new InternalBookingPet
            {
                MaChiTietDon = pet.MaChiTietDon,
                MaThuCung = pet.MaThuCung,
                TenThuCung = pet.TenThuCung,
                TrangThai = pet.TrangThai,
                CanNangChot = pet.CanNangChot,
                SizeThucTe = pet.SizeThucTe,
                SizeChot = pet.SizeChot,
                TinhTrangLong = pet.TinhTrangLong,
                MaLoaiPhong = pet.MaLoaiPhong,
                TenNhanVienPhuTrach = pet.TenNhanVienPhuTrach,
                NhatKy = pet.NhatKy,
                NhanSom = pet.NhanSom,
                BanGiaoAt = pet.BanGiaoAt,
                TraLaiAt = pet.TraLaiAt,
                SoDemChot = entity.SoDemChot,
                CheckInAt = entity.CheckInAt,
                LoaiPet = entity.ThuCung?.LoaiPet.ToString(),
                SizeDuKien = BookedPetInfo.ExpectedSize(entity, bands),
                GhiChuDiUng = entity.ThuCung?.GhiChuDiUng,
                GhiChuDiUngTheoDon = BookedPetInfo.BookingAllergy(entity),
                ChamSocRieng = InternalCare(entity, showMedicineNote: true),
                MaBangChungSanSang = usableProofs.TryGetValue(entity.Id, out var proofId) ? proofId : null,
                DichVu = pet.DichVu.Select(service => new InternalOrderService
                {
                    MaDichVuTrongDon = service.MaDichVuTrongDon,
                    MaDichVu = service.MaDichVu,
                    MaCombo = service.MaCombo,
                    MaKhungGio = service.MaKhungGio,
                    TenDichVu = service.TenDichVu,
                    TrangThai = service.TrangThai,
                    SizeChot = service.SizeChot,
                    GiaChot = service.GiaChot,
                    ThanhPhan = service.ThanhPhan,
                    LaPhatSinh = lines[service.MaDichVuTrongDon].LaPhatSinh,
                    Ngay = service.Ngay,
                    TenCa = service.TenCa
                }).ToList()
            };
        }).ToArray();

        return new InternalBookingDetailResponse(
            current.MaDon, current.TrackingCode, current.TrangThai, current.BatDauDuKien, current.KetThucDuKien,
            current.LienHe, current.TongTamTinh, pets, current.TienCoc, current.HoaDon, current.EmailDelivery,
            DepositAccounting.CanRecordLateReceipt(booking), current.PhuPhi, riskBadge, booking.MocCuoiCa,
            current.MaKhungGioTra, current.TenCaTra);
    }

    public static BookingResponse Project(DonDatLich booking, InvoiceResponseDto? invoice = null, bool includeInternalDetails = false)
    {
        var amounts = DepositAccounting.Calculate(booking);
        var deposit = booking.TienCocDonDatLich;
        var depositDto = deposit is null ? null : new DepositDto(deposit.Id, booking.Id,
            deposit.TrangThaiYeuCau.ToString(), deposit.CoSoTinhSnapshot, deposit.TyLe,
            deposit.SoTienYeuCau, deposit.HetHanAt, amounts.ThucNhan, amounts.KhauTru, amounts.GiuLai,
            amounts.DanhHoan, amounts.DaHoan, deposit.HoanCocTienCocItems.OrderBy(x => x.Id)
                .Select(x => new RefundDto(x.Id, deposit.Id, x.SoTien, x.LyDo, x.TrangThai.ToString(),
                    x.HoanAt, includeInternalDetails ? MaskReference(x.ThamChieu) : null)).ToArray());
        var pets = booking.ChiTietDonDonDatLichItems.OrderBy(pet => pet.Id).Select(pet => new BookingPet
        {
            MaChiTietDon = pet.Id,
            MaThuCung = pet.ThuCungId,
            TenThuCung = pet.TenPetSnapshot,
            TrangThai = pet.TrangThaiChamSoc.ToString(),
            CanNangChot = pet.CanNangChot,
            SizeThucTe = pet.SizeThucTe?.ToString(),
            SizeChot = pet.SizeChot?.ToString(),
            TinhTrangLong = ReadFurConditions(pet.TinhTrangLong),
            MaLoaiPhong = pet.LoaiPhongId,
            TenNhanVienPhuTrach = pet.NhanVien?.TenNhanVien,
            NhanSom = pet.NhanSom,
            BanGiaoAt = pet.BanGiaoAt,
            TraLaiAt = pet.TraLaiAt,
            ChamSocRieng = PublicCare(pet),
            NhatKy = pet.NhatKyChamSocChiTietDonItems
                .Where(log => !string.Equals(log.LoaiNhatKy, "CARE_EARLY_PROOF", StringComparison.OrdinalIgnoreCase))
                .OrderBy(log => log.GhiNhanAt).ThenBy(log => log.Id)
                .Select(log => new CareLog
                {
                    MaNhatKy = log.Id,
                    LoaiNhatKy = log.LoaiNhatKy,
                    GhiChu = log.LoaiNhatKy == "CARE_LOG" ? log.GhiChu : null,
                    CanNangTheoDoi = log.CanNangGhiNhan,
                    TenTacGia = log.NhanVien?.TenNhanVien ?? string.Empty,
                    GhiNhanAt = log.GhiNhanAt
                }).ToList(),
            DichVu = pet.DichVuTrongDonChiTietDonItems.OrderBy(service => service.Id).Select(service => new OrderService
            {
                MaDichVuTrongDon = service.Id,
                MaDichVu = service.DichVuId,
                MaCombo = service.ComboId,
                MaKhungGio = service.KhungGioId,
                TenDichVu = service.TenSnapshot,
                TrangThai = service.TrangThai.ToString(),
                SizeChot = service.SizeChot?.ToString(),
                GiaChot = service.GiaChot,
                Ngay = service.KhungGio?.Ngay,
                TenCa = service.KhungGio?.CaLamViec?.TenCa,
                ThanhPhan = service.ThanhPhanDichVuTrongDonDichVuTrongDonItems.OrderBy(part => part.Id)
                    .Select(part => new Component
                    {
                        MaThanhPhan = part.Id,
                        MaDichVu = part.DichVuId,
                        TenDichVu = part.TenSnapshot,
                        TrangThai = part.TrangThai.ToString(),
                        HoanTatAt = part.HoanTatAt
                    }).ToList()
            }).ToList()
        }).ToArray();

        var fees = booking.PhuPhiDonDatLichItems.OrderBy(fee => fee.Id)
            .Select(fee => new FeeDto(fee.Id, fee.DonDatLichId, fee.ChiTietDonId, fee.TenPhuPhi, fee.SoTien, fee.LyDo, fee.HuyAt))
            .ToArray();

        return new BookingResponse(booking.Id, booking.TrackingCode, booking.TrangThai.ToString(),
            booking.BatDauDuKien, booking.KetThucDuKien,
            new Contact(booking.TenNguoiDat, booking.SoDienThoaiSnapshot, booking.EmailSnapshot),
            booking.TongTamTinh, pets, depositDto, invoice, booking.EmailDelivery ?? "FAILED", fees,
            booking.CaTraId, booking.CaTra?.CaLamViec?.TenCa);
    }

    internal static PrivateCareInfo? PublicCare(ChiTietDon pet) =>
        ReadPrivateCare(pet) is { } care ? new PrivateCareInfo(care.Viec, pet.PhiChamSocMoiDem ?? 0) : null;

    internal static InternalPrivateCareInfo? InternalCare(ChiTietDon pet, bool showMedicineNote) =>
        ReadPrivateCare(pet) is { } care
            ? new InternalPrivateCareInfo(care.Viec, pet.PhiChamSocMoiDem ?? 0, showMedicineNote ? care.GhiChuThuoc : null)
            : null;

    private static PrivateCare? ReadPrivateCare(ChiTietDon pet) =>
        pet.ViecChamSoc is null ? null : JsonSerializer.Deserialize<PrivateCare>(pet.ViecChamSoc, JsonSerializerOptions.Web);

    private static string? MaskReference(string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference)) return null;
        if (reference.Length <= 4) return "***";
        var tail = reference[^4..];
        return tail.All(char.IsAsciiLetterOrDigit) ? "***" + tail : "***";
    }

    private static List<string>? ReadFurConditions(string? conditions)
    {
        if (string.IsNullOrWhiteSpace(conditions))
            return null;
        try
        {
            return JsonSerializer.Deserialize<List<string>>(conditions);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
