using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PetSpa.Api.Data;
using PetSpa.Core.DTOs.Care;
using PetSpa.Core.Enums;

namespace PetSpa.Api.Services.Care;

public sealed record EarlyReadyEvidence(
    int MaNhatKy, int MaNhanVienPhuTrach, int? MaNgoaiLeAnh, int[] MaDichVuConCho)
{
    public const string LogType = "CARE_EARLY_PROOF";

    // The caller performing a transition holds the booking lock. Use IDs only within
    // their own table. A newer, broken proof must never revive a previous one.
    public static async Task<EarlyReadyEvidence?> LatestAsync(PetSpaDbContext db, int petId, CancellationToken ct)
    {
        var log = await db.NhatKyChamSocSet.AsNoTracking()
            .Where(x => x.ChiTietDonId == petId && x.LoaiNhatKy == LogType)
            .OrderByDescending(x => x.GhiNhanAt).ThenByDescending(x => x.Id)
            .Select(x => new { x.Id, x.NhanVienId, Assigned = x.ChiTietDon.NhanVienId, x.ObjectPath })
            .FirstOrDefaultAsync(ct);
        if (log is null || log.Assigned != log.NhanVienId) return null;

        var audits = await db.AuditLogSet.AsNoTracking()
            .Where(x => x.LoaiDoiTuong == "ChiTietDon" && x.DoiTuongId == petId &&
                x.HanhDong == "CARE_LOG_CREATE" && x.ActorId == log.NhanVienId && x.ActorLoai == "STAFF")
            .OrderByDescending(x => x.Id)
            .Select(x => new { x.Id, x.KetQua, x.Sau }).ToListAsync(ct);
        foreach (var audit in audits)
        {
            if (audit.KetQua is null) continue;
            var result = JsonSerializer.Deserialize<CareLog>(audit.KetQua, CareOperation.JsonOptions);
            if (result?.LoaiNhatKy != LogType) continue;
            if (result.MaNhatKy != log.Id || audit.Sau is null) return null;
            var proof = JsonSerializer.Deserialize<EarlyReadyEvidence>(audit.Sau, CareOperation.JsonOptions);
            if (proof?.MaNhatKy != log.Id || proof.MaNhanVienPhuTrach != log.NhanVienId ||
                proof.MaDichVuConCho is null) return null;

            if (proof.MaNgoaiLeAnh is int exceptionId)
            {
                if (!await db.AuditLogSet.AnyAsync(x => x.Id == exceptionId && x.Id < audit.Id &&
                    x.HanhDong == "PHOTO_EXCEPTION_APPROVE" && x.ActorLoai == "ADMIN" &&
                    x.LoaiDoiTuong == "ChiTietDon" && x.DoiTuongId == petId, ct)) return null;
            }
            else if (string.IsNullOrWhiteSpace(log.ObjectPath)) return null;

            var lines = db.DichVuTrongDonSet.Where(x => x.ChiTietDonId == petId);
            var changed = await db.AuditLogSet.AnyAsync(x => x.Id > audit.Id &&
                ((x.LoaiDoiTuong == "ChiTietDon" && x.DoiTuongId == petId &&
                  (x.HanhDong == "CARE_REASSIGN" || x.HanhDong == "EXTRA_SERVICE_ACTION" ||
                   x.HanhDong == "COMBO_COMPONENT_COMPLETE")) ||
                 (x.LoaiDoiTuong == "DichVuTrongDon" && x.HanhDong == "EXTRA_SERVICE_CREATE" &&
                  lines.Any(line => line.Id == x.DoiTuongId))), ct);
            if (changed) return null;
            var pending = await lines.Where(x => x.TrangThai == OrderServiceState.CHO_THUC_HIEN)
                .OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync(ct);
            return pending.SequenceEqual(proof.MaDichVuConCho) ? proof : null;
        }
        return null;
    }
}
