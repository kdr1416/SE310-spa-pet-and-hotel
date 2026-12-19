using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Billing;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Enums;
using PetSpa.Api.Services.Booking;

namespace PetSpa.Api.Services.Billing;

public sealed record CatalogMutationResult<T>(
    int StatusCode,
    T? Data = default,
    string Message = "",
    string? ErrorCode = null,
    List<ApiErrorItem>? Errors = null);

public interface ICatalogService
{
    Task<CatalogDto> GetActiveCatalogAsync(CancellationToken cancellationToken = default);

    Task<CatalogMutationResult<CatalogDto>> GetAdminCatalogAsync(int actorId, CancellationToken cancellationToken = default);

    Task<CatalogMutationResult<CatalogServiceItemDto>> CreateServiceAsync(
        int actorId, ServiceWriteRequest request, string traceId, CancellationToken cancellationToken = default);

    Task<CatalogMutationResult<CatalogServiceItemDto>> UpdateServiceAsync(
        int actorId, int serviceId, ServicePatchRequest request, string traceId, CancellationToken cancellationToken = default);

    Task<CatalogMutationResult<CatalogComboDto>> CreateComboAsync(
        int actorId, ComboWriteRequest request, string traceId, CancellationToken cancellationToken = default);

    Task<CatalogMutationResult<CatalogComboDto>> UpdateComboAsync(
        int actorId, int comboId, ComboPatchRequest request, string traceId, CancellationToken cancellationToken = default);

    Task<CatalogMutationResult<IReadOnlyList<CatalogSizeBandDto>>> UpdateWeightCoefficientsAsync(
        int actorId, SizeWriteRequest request, string traceId, CancellationToken cancellationToken = default);
}

public sealed class CatalogService(PetSpaDbContext context, TimeProvider? clock = null) : ICatalogService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public Task<CatalogDto> GetActiveCatalogAsync(CancellationToken cancellationToken = default) =>
        LoadCatalogAsync(includeInactive: false, cancellationToken);

    // E30r (S3-C4a): admin view includes inactive services/combos/rooms; legacy combos keep inactive components.
    public async Task<CatalogMutationResult<CatalogDto>> GetAdminCatalogAsync(int actorId, CancellationToken cancellationToken = default)
    {
        try
        {
            if (await FindActorAsync(actorId, cancellationToken) is null)
                return Forbidden<CatalogDto>();

            var catalog = await LoadCatalogAsync(includeInactive: true, cancellationToken);
            return new CatalogMutationResult<CatalogDto>(200, catalog, "Lấy catalog quản trị thành công.");
        }
        catch (Exception error) when (IsTransient(error))
        {
            return TemporaryFailure<CatalogDto>();
        }
    }

    private async Task<CatalogDto> LoadCatalogAsync(bool includeInactive, CancellationToken cancellationToken)
    {
        var sizes = await context.HeSoCanNangSet.AsNoTracking().OrderBy(size => size.CanNangTu)
            .Select(size => new CatalogSizeBandDto
            {
                MaSize = size.MaSize.ToString(), TuKg = size.CanNangTu, DenKg = size.CanNangDen
            }).ToListAsync(cancellationToken);

        var services = await context.DichVuSet.AsNoTracking().Where(service => includeInactive || service.IsActive).OrderBy(service => service.Id)
            .Include(service => service.BangGiaSizeDichVuItems).ThenInclude(price => price.KhoangSize)
            .ToListAsync(cancellationToken);

        var combos = await context.ComboSet.AsNoTracking().Where(combo => includeInactive || combo.IsActive).OrderBy(combo => combo.Id)
            .Include(combo => combo.BangGiaSizeComboItems).ThenInclude(price => price.KhoangSize)
            .Include(combo => combo.ChiTietComboComboItems).ThenInclude(item => item.DichVu)
                .ThenInclude(service => service.BangGiaSizeDichVuItems).ThenInclude(price => price.KhoangSize)
            .AsSplitQuery().ToListAsync(cancellationToken);

        var rooms = await context.LoaiPhongSet.AsNoTracking().Where(room => includeInactive || room.IsActive).OrderBy(room => room.Id)
            .Select(room => new CatalogRoomTypeDto
            {
                MaLoaiPhong = room.Id, TenPhong = room.TenPhong, GiaMoiDem = room.GiaMoiDem,
                SoLuongPhong = room.SoLuongPhong, DangHoatDong = room.IsActive
            }).ToListAsync(cancellationToken);

        var depositMode = await HotelDepositSetting.ReadAsync(context, cancellationToken);

        return new CatalogDto
        {
            DichVu = services.Select(MapService).ToList(),
            Combo = combos.Select(MapCombo).ToList(),
            LoaiPhong = rooms,
            KhoangSize = sizes,
            ChinhSachCoc = new CatalogDepositPolicyDto
            {
                YeuCauCocHotel = depositMode == HotelDepositMode.Invalid ? null : depositMode == HotelDepositMode.Required,
                TyLe = HotelDepositSetting.Rate
            }
        };
    }

    public Task<CatalogMutationResult<CatalogServiceItemDto>> CreateServiceAsync(
        int actorId, ServiceWriteRequest request, string traceId, CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            tenDichVu = request.TenDichVu.Trim(),
            loaiDichVu = request.LoaiDichVu.Trim(),
            request.ThoiLuongPhut,
            request.YeuCauTiemChung,
            bangGia = CanonicalPrices(request.BangGia),
            moTa = request.MoTa?.Trim(),
            request.DangHoatDong
        };

        return ExecuteMutationAsync<CatalogServiceItemDto>(actorId, request.RequestId, "SERVICE_CREATE", "DichVu", payload, traceId,
            async now =>
            {
                var sizeMap = await LoadSizeMapAsync(cancellationToken);
                if (sizeMap.Count != 4)
                    return (TemporaryFailure<CatalogServiceItemDto>(), null, null);

                var service = new DichVu
                {
                    TenDichVu = payload.tenDichVu,
                    LoaiDichVu = payload.loaiDichVu,
                    ThoiLuongPhut = request.ThoiLuongPhut,
                    YeuCauTiemChung = request.YeuCauTiemChung,
                    MoTa = payload.moTa,
                    IsActive = request.DangHoatDong,
                    CreatedAt = now,
                    UpdatedAt = now
                };

                foreach (var price in request.BangGia)
                {
                    var band = Enum.Parse<SizeBand>(price.MaSize);
                    service.BangGiaSizeDichVuItems.Add(new BangGiaSize
                    {
                        DonGia = price.DonGia,
                        SizeId = sizeMap[band].Id,
                        KhoangSize = sizeMap[band],
                        CreatedAt = now,
                        UpdatedAt = now
                    });
                }

                context.DichVuSet.Add(service);
                await context.SaveChangesAsync(cancellationToken);
                return (new CatalogMutationResult<CatalogServiceItemDto>(
                    201, MapService(service), "Tạo dịch vụ thành công."), service.Id, null);
            }, cancellationToken);
    }

    public Task<CatalogMutationResult<CatalogServiceItemDto>> UpdateServiceAsync(
        int actorId, int serviceId, ServicePatchRequest request, string traceId, CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            serviceId,
            tenDichVu = request.TenDichVu?.Trim(),
            request.ThoiLuongPhut,
            request.YeuCauTiemChung,
            bangGia = request.BangGia is null ? null : CanonicalPrices(request.BangGia),
            moTa = request.MoTa?.Trim(),
            request.DangHoatDong
        };

        return ExecuteMutationAsync<CatalogServiceItemDto>(actorId, request.RequestId, "SERVICE_PATCH", "DichVu", payload, traceId,
            async now =>
            {
                var service = await context.DichVuSet
                    .Include(x => x.BangGiaSizeDichVuItems).ThenInclude(p => p.KhoangSize)
                    .SingleOrDefaultAsync(x => x.Id == serviceId, cancellationToken);
                if (service is null)
                    return (Missing<CatalogServiceItemDto>("Không tìm thấy dịch vụ."), null, null);

                if (request.DangHoatDong == false && await context.ChiTietComboSet
                    .AnyAsync(item => item.DichVuId == serviceId && item.Combo.IsActive, cancellationToken))
                    return (new CatalogMutationResult<CatalogServiceItemDto>(409,
                        Message: "Hãy sửa hoặc tắt combo đang sử dụng dịch vụ trước.", ErrorCode: "INVALID_TRANSITION"), null, null);

                var before = MapService(service);
                if (payload.tenDichVu is not null) service.TenDichVu = payload.tenDichVu;
                if (request.ThoiLuongPhut is { } duration) service.ThoiLuongPhut = duration;
                if (request.YeuCauTiemChung is { } vaccine) service.YeuCauTiemChung = vaccine;
                if (payload.moTa is not null) service.MoTa = payload.moTa;
                if (request.DangHoatDong is { } active) service.IsActive = active;
                service.UpdatedAt = now;

                if (request.BangGia is not null)
                {
                    var sizeMap = await LoadSizeMapAsync(cancellationToken);
                    if (sizeMap.Count != 4)
                        return (TemporaryFailure<CatalogServiceItemDto>(), null, null);
                    ApplyPrices(service.BangGiaSizeDichVuItems, request.BangGia, sizeMap, now);
                }

                await context.SaveChangesAsync(cancellationToken);
                return (new CatalogMutationResult<CatalogServiceItemDto>(
                    200, MapService(service), "Cập nhật dịch vụ thành công."), service.Id, before);
            }, cancellationToken);
    }

    public Task<CatalogMutationResult<CatalogComboDto>> CreateComboAsync(
        int actorId, ComboWriteRequest request, string traceId, CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            tenCombo = request.TenCombo.Trim(),
            maDichVu = request.MaDichVu,
            bangGia = CanonicalPrices(request.BangGia),
            moTa = request.MoTa?.Trim(),
            request.DangHoatDong
        };

        return ExecuteMutationAsync<CatalogComboDto>(actorId, request.RequestId, "COMBO_CREATE", "Combo", payload, traceId,
            async now =>
            {
                var sizeMap = await LoadSizeMapAsync(cancellationToken);
                if (sizeMap.Count != 4)
                    return (TemporaryFailure<CatalogComboDto>(), null, null);

                var serviceIds = request.MaDichVu.ToList();
                var services = await context.DichVuSet
                    .Where(x => serviceIds.Contains(x.Id))
                    .Include(x => x.BangGiaSizeDichVuItems).ThenInclude(p => p.KhoangSize)
                    .ToListAsync(cancellationToken);
                if (services.Count != serviceIds.Count)
                    return (Validation<CatalogComboDto>("maDichVu", "Một hoặc nhiều dịch vụ thành phần không tồn tại."), null, null);

                if (request.DangHoatDong && await ValidateActiveComponentsAsync(serviceIds, cancellationToken) is { Count: > 0 } activeErrors)
                    return (new CatalogMutationResult<CatalogComboDto>(400, Message: "Dữ liệu không hợp lệ.",
                        ErrorCode: "VALIDATION_FAILED", Errors: activeErrors), null, null);

                var combo = new Combo
                {
                    TenCombo = payload.tenCombo,
                    MoTa = payload.moTa,
                    IsActive = request.DangHoatDong,
                    CreatedAt = now,
                    UpdatedAt = now
                };

                foreach (var service in services)
                {
                    combo.ChiTietComboComboItems.Add(new ChiTietCombo
                    {
                        DichVuId = service.Id,
                        DichVu = service,
                        CreatedAt = now,
                        UpdatedAt = now
                    });
                }

                foreach (var price in request.BangGia)
                {
                    var band = Enum.Parse<SizeBand>(price.MaSize);
                    combo.BangGiaSizeComboItems.Add(new BangGiaSize
                    {
                        DonGia = price.DonGia,
                        SizeId = sizeMap[band].Id,
                        KhoangSize = sizeMap[band],
                        CreatedAt = now,
                        UpdatedAt = now
                    });
                }

                context.ComboSet.Add(combo);
                await context.SaveChangesAsync(cancellationToken);
                return (new CatalogMutationResult<CatalogComboDto>(
                    201, MapCombo(combo), "Tạo combo thành công."), combo.Id, null);
            }, cancellationToken);
    }

    public Task<CatalogMutationResult<CatalogComboDto>> UpdateComboAsync(
        int actorId, int comboId, ComboPatchRequest request, string traceId, CancellationToken cancellationToken = default)
    {
        var payload = new
        {
            comboId,
            tenCombo = request.TenCombo?.Trim(),
            maDichVu = request.MaDichVu,
            bangGia = request.BangGia is null ? null : CanonicalPrices(request.BangGia),
            moTa = request.MoTa?.Trim(),
            request.DangHoatDong
        };

        return ExecuteMutationAsync<CatalogComboDto>(actorId, request.RequestId, "COMBO_PATCH", "Combo", payload, traceId,
            async now =>
            {
                var combo = await context.ComboSet
                    .Include(x => x.BangGiaSizeComboItems).ThenInclude(p => p.KhoangSize)
                    .Include(x => x.ChiTietComboComboItems).ThenInclude(item => item.DichVu)
                        .ThenInclude(s => s.BangGiaSizeDichVuItems).ThenInclude(p => p.KhoangSize)
                    .AsSplitQuery()
                    .SingleOrDefaultAsync(x => x.Id == comboId, cancellationToken);
                if (combo is null)
                    return (Missing<CatalogComboDto>("Không tìm thấy combo."), null, null);

                var effectiveServiceIds = request.MaDichVu ?? combo.ChiTietComboComboItems.Select(item => item.DichVuId).ToList();
                if ((request.DangHoatDong ?? combo.IsActive) &&
                    await ValidateActiveComponentsAsync(effectiveServiceIds, cancellationToken) is { Count: > 0 } activeErrors)
                    return (new CatalogMutationResult<CatalogComboDto>(400, Message: "Dữ liệu không hợp lệ.",
                        ErrorCode: "VALIDATION_FAILED", Errors: activeErrors), null, null);

                var before = MapCombo(combo);
                if (request.MaDichVu is not null)
                {
                    var serviceIds = request.MaDichVu.ToList();
                    var services = await context.DichVuSet
                        .Where(x => serviceIds.Contains(x.Id))
                        .Include(x => x.BangGiaSizeDichVuItems).ThenInclude(p => p.KhoangSize)
                        .ToDictionaryAsync(x => x.Id, cancellationToken);
                    if (services.Count != serviceIds.Count)
                        return (Validation<CatalogComboDto>("maDichVu", "Một hoặc nhiều dịch vụ thành phần không tồn tại."), null, null);

                    var toRemove = combo.ChiTietComboComboItems
                        .Where(item => !serviceIds.Contains(item.DichVuId))
                        .ToList();
                    foreach (var item in toRemove)
                    {
                        combo.ChiTietComboComboItems.Remove(item);
                        context.ChiTietComboSet.Remove(item);
                    }

                    var existingIds = combo.ChiTietComboComboItems.Select(x => x.DichVuId).ToHashSet();
                    foreach (var serviceId in serviceIds.Where(id => !existingIds.Contains(id)))
                    {
                        combo.ChiTietComboComboItems.Add(new ChiTietCombo
                        {
                            ComboId = combo.Id,
                            DichVuId = serviceId,
                            DichVu = services[serviceId],
                            CreatedAt = now,
                            UpdatedAt = now
                        });
                    }
                }

                if (payload.tenCombo is not null) combo.TenCombo = payload.tenCombo;
                if (payload.moTa is not null) combo.MoTa = payload.moTa;
                if (request.DangHoatDong is { } active) combo.IsActive = active;
                combo.UpdatedAt = now;

                if (request.BangGia is not null)
                {
                    var sizeMap = await LoadSizeMapAsync(cancellationToken);
                    if (sizeMap.Count != 4)
                        return (TemporaryFailure<CatalogComboDto>(), null, null);
                    ApplyPrices(combo.BangGiaSizeComboItems, request.BangGia, sizeMap, now);
                }

                await context.SaveChangesAsync(cancellationToken);
                return (new CatalogMutationResult<CatalogComboDto>(
                    200, MapCombo(combo), "Cập nhật combo thành công."), combo.Id, before);
            }, cancellationToken);
    }

    public Task<CatalogMutationResult<IReadOnlyList<CatalogSizeBandDto>>> UpdateWeightCoefficientsAsync(
        int actorId, SizeWriteRequest request, string traceId, CancellationToken cancellationToken = default)
    {
        var orderedBands = request.KhoangSize
            .Select(x => new { Band = Enum.Parse<SizeBand>(x.MaSize), x.TuKg, x.DenKg })
            .OrderBy(x => x.Band)
            .Select(x => new { MaSize = x.Band.ToString(), x.TuKg, x.DenKg })
            .ToArray();

        return ExecuteMutationAsync<IReadOnlyList<CatalogSizeBandDto>>(actorId, request.RequestId, "WEIGHT_BANDS_PUT", "HeSoCanNang",
            new { khoangSize = orderedBands }, traceId,
            async now =>
            {
                var rows = await context.HeSoCanNangSet.OrderBy(x => x.MaSize).ToListAsync(cancellationToken);
                if (rows.Count != 4)
                    return (TemporaryFailure<IReadOnlyList<CatalogSizeBandDto>>(), null, null);

                var before = rows.OrderBy(x => x.CanNangTu)
                    .Select(x => new CatalogSizeBandDto
                    {
                        MaSize = x.MaSize.ToString(), TuKg = x.CanNangTu, DenKg = x.CanNangDen
                    }).ToArray();

                var inputByBand = request.KhoangSize.ToDictionary(x => Enum.Parse<SizeBand>(x.MaSize));
                foreach (var row in rows)
                {
                    var input = inputByBand[row.MaSize];
                    row.CanNangTu = input.TuKg;
                    row.CanNangDen = input.DenKg;
                    row.UpdatedAt = now;
                }

                await context.SaveChangesAsync(cancellationToken);
                IReadOnlyList<CatalogSizeBandDto> data = rows.OrderBy(x => x.CanNangTu)
                    .Select(x => new CatalogSizeBandDto
                    {
                        MaSize = x.MaSize.ToString(), TuKg = x.CanNangTu, DenKg = x.CanNangDen
                    }).ToArray();

                return (new CatalogMutationResult<IReadOnlyList<CatalogSizeBandDto>>(
                    200, data, "Cập nhật khoảng cân nặng thành công."), rows[0].Id, before);
            }, cancellationToken);
    }

    private async Task<CatalogMutationResult<T>> ExecuteMutationAsync<T>(
        int actorId,
        Guid requestId,
        string operation,
        string objectType,
        object payload,
        string traceId,
        Func<DateTimeOffset, Task<(CatalogMutationResult<T> Result, int? TargetId, object? Before)>> perform,
        CancellationToken cancellationToken) where T : class
    {
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(payload, Json)));
        try
        {
            var actor = await FindActorAsync(actorId, cancellationToken);
            if (actor is null)
                return Forbidden<T>();

            var replay = await FindReplayAsync<T>(actorId, requestId, operation, fingerprint, cancellationToken);
            if (replay is not null)
                return replay;

            await using var transaction = context.Database.IsRelational()
                ? await context.Database.BeginTransactionAsync(cancellationToken)
                : null;
            if (context.Database.IsRelational())
            {
                var key = BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(
                    Encoding.UTF8.GetBytes($"catalog-admin:{actorId}:{operation}:{requestId:N}")));
                await context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({key})", cancellationToken);
            }

            actor = await FindActorAsync(actorId, cancellationToken);
            if (actor is null)
                return Forbidden<T>();

            replay = await FindReplayAsync<T>(actorId, requestId, operation, fingerprint, cancellationToken);
            if (replay is not null)
                return replay;

            await AcquireCompositionLockAsync(operation, cancellationToken);

            var now = _clock.GetUtcNow();
            var (result, targetId, before) = await perform(now);
            if (result.StatusCode is < 200 or >= 300)
                return result;

            context.AuditLogSet.Add(new AuditLog
            {
                ActorId = actorId,
                ActorLoai = actor.VaiTro.ToString(),
                HanhDong = operation,
                LoaiDoiTuong = objectType,
                DoiTuongId = targetId,
                RequestId = requestId,
                Fingerprint = fingerprint,
                TraceId = traceId[..Math.Min(traceId.Length, 40)],
                Truoc = before is null ? null : JsonSerializer.Serialize(before, Json),
                Sau = JsonSerializer.Serialize(result.Data, Json),
                KetQua = JsonSerializer.Serialize(result.Data, Json),
                CreatedAt = now
            });

            await context.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
                await transaction.CommitAsync(CancellationToken.None);
            return result;
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ix_audit_log_actor_id_hanh_dong_request_id" })
        {
            context.ChangeTracker.Clear();
            if (await FindActorAsync(actorId, cancellationToken) is null)
                return Forbidden<T>();
            return await FindReplayAsync<T>(actorId, requestId, operation, fingerprint, cancellationToken)
                ?? throw new InvalidOperationException("Committed catalog request could not be read.", error);
        }
        catch (Exception error) when (IsTransient(error))
        {
            return TemporaryFailure<T>();
        }
    }

    private async Task<List<ApiErrorItem>> ValidateActiveComponentsAsync(
        IReadOnlyCollection<int> serviceIds, CancellationToken cancellationToken)
    {
        if (serviceIds.Count > 0 && await context.DichVuSet.CountAsync(
            service => serviceIds.Contains(service.Id) && service.IsActive, cancellationToken) == serviceIds.Count)
            return [];
        return [new ApiErrorItem { Field = "maDichVu", Message = "Combo đang hoạt động phải có dịch vụ thành phần tồn tại và đang hoạt động." }];
    }
    private async Task AcquireCompositionLockAsync(string operation, CancellationToken cancellationToken)
    {
        if (!context.Database.IsRelational() || operation is not ("COMBO_CREATE" or "COMBO_PATCH" or "SERVICE_PATCH"))
            return;

        // Lock before reading composition: request-id locks only serialize replays.
        var key = BinaryPrimitives.ReadInt64BigEndian(SHA256.HashData(
            Encoding.UTF8.GetBytes("catalog-admin:composition:v1")));
        await context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({key})", cancellationToken);
    }
    private Task<NhanVien?> FindActorAsync(int actorId, CancellationToken cancellationToken) =>
        context.NhanVienSet.AsNoTracking().SingleOrDefaultAsync(x => x.Id == actorId && x.IsActive &&
            x.NhanVienQuyenNhanVienItems.Any(g => g.MaQuyen == "SYSTEM_CONFIG"), cancellationToken);

    private async Task<CatalogMutationResult<T>?> FindReplayAsync<T>(
        int actorId, Guid requestId, string operation, string fingerprint, CancellationToken cancellationToken) where T : class
    {
        var audit = await context.AuditLogSet.AsNoTracking().SingleOrDefaultAsync(x =>
            x.ActorId == actorId && x.HanhDong == operation && x.RequestId == requestId, cancellationToken);
        if (audit is null)
            return null;

        if (audit.Fingerprint == fingerprint && audit.KetQua is not null &&
            JsonSerializer.Deserialize<T>(audit.KetQua, Json) is { } data)
            return new(200, data, "Yêu cầu đã được thực hiện.");

        return new(409, ErrorCode: "IDEMPOTENCY_CONFLICT", Message: "RequestId đã được dùng với dữ liệu khác.");
    }

    private Task<Dictionary<SizeBand, HeSoCanNang>> LoadSizeMapAsync(CancellationToken cancellationToken) =>
        context.HeSoCanNangSet.ToDictionaryAsync(x => x.MaSize, cancellationToken);

    private static void ApplyPrices(
        ICollection<BangGiaSize> existingPrices,
        IReadOnlyList<SizePriceInput> inputs,
        IReadOnlyDictionary<SizeBand, HeSoCanNang> sizeMap,
        DateTimeOffset now)
    {
        var byBand = existingPrices.ToDictionary(p => p.KhoangSize.MaSize);
        foreach (var input in inputs)
        {
            var band = Enum.Parse<SizeBand>(input.MaSize);
            if (byBand.TryGetValue(band, out var row))
            {
                row.DonGia = input.DonGia;
                row.UpdatedAt = now;
            }
            else
            {
                existingPrices.Add(new BangGiaSize
                {
                    DonGia = input.DonGia,
                    SizeId = sizeMap[band].Id,
                    KhoangSize = sizeMap[band],
                    CreatedAt = now,
                    UpdatedAt = now
                });
            }
        }
    }

    private static object CanonicalPrices(IEnumerable<SizePriceInput> prices) =>
        prices.Select(p => new { Band = Enum.Parse<SizeBand>(p.MaSize), p.DonGia })
            .OrderBy(p => p.Band)
            .Select(p => new { MaSize = p.Band.ToString(), p.DonGia })
            .ToArray();

    private static CatalogServiceItemDto MapService(DichVu service) => new()
    {
        MaDichVu = service.Id, TenDichVu = service.TenDichVu, LoaiDichVu = service.LoaiDichVu,
        ThoiLuongPhut = service.ThoiLuongPhut, YeuCauTiemChung = service.YeuCauTiemChung,
        MoTa = service.MoTa, DangHoatDong = service.IsActive, BangGia = MapPrices(service.BangGiaSizeDichVuItems)
    };

    private static CatalogComboDto MapCombo(Combo combo) => new()
    {
        MaCombo = combo.Id, TenCombo = combo.TenCombo, MoTa = combo.MoTa, DangHoatDong = combo.IsActive,
        ThanhPhan = combo.ChiTietComboComboItems.OrderBy(item => item.DichVuId).Select(item => MapService(item.DichVu)).ToList(),
        BangGia = MapPrices(combo.BangGiaSizeComboItems)
    };

    private static List<CatalogSizePriceDto> MapPrices(IEnumerable<BangGiaSize> prices) =>
        prices.OrderBy(price => price.KhoangSize.CanNangTu).Select(price => new CatalogSizePriceDto
        {
            MaSize = price.KhoangSize.MaSize.ToString(), DonGia = price.DonGia
        }).ToList();

    private static CatalogMutationResult<T> Forbidden<T>() =>
        new(403, ErrorCode: "FORBIDDEN", Message: "Bạn không có quyền cấu hình danh mục.");

    private static CatalogMutationResult<T> Missing<T>(string message) =>
        new(404, ErrorCode: "NOT_FOUND", Message: message);

    private static CatalogMutationResult<T> Validation<T>(string field, string message) =>
        new(400, ErrorCode: "VALIDATION_FAILED", Message: "Dữ liệu không hợp lệ.",
            Errors: [new() { Field = field, Message = message }]);

    private static CatalogMutationResult<T> TemporaryFailure<T>() =>
        new(503, ErrorCode: "TEMPORARY_FAILURE", Message: "Dịch vụ danh mục tạm thời không khả dụng. Vui lòng thử lại.");

    private static bool IsTransient(Exception error) => error is NpgsqlException { IsTransient: true } ||
        error.InnerException is NpgsqlException { IsTransient: true };
}
