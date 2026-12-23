using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using PetSpa.Core.Enums;

namespace PetSpa.Core.DTOs.Care;

public class Checkin : IJsonOnDeserialized
{
    [Required]
    public Guid RequestId { get; set; }

    [Range(0.01, 200)]
    public decimal CanNangThucTe { get; set; }

    [Required]
    [MinLength(1)]
    [MaxLength(20)]
    public List<string> TinhTrangLong { get; set; } = new();

    [Range(1, int.MaxValue)]
    public int MaNhanVien { get; set; }

    [Required]
    [StringLength(2000, MinimumLength = 1)]
    public string GhiChuSucKhoe { get; set; } = string.Empty;

    [Required]
    public PriceDecision? QuyetDinhGia { get; set; }

    public bool XacNhanKhach { get; set; }

    [StringLength(1000, MinimumLength = 1)]
    public string? NoiDungThuGon { get; set; }

    [Range(1, int.MaxValue)]
    public int? MaHoSoTiemChung { get; set; }

    public bool? XacNhanGiayHopLe { get; set; }

    [StringLength(1000, MinimumLength = 1)]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LyDoXacMinh
    {
        get;
        init => field = value ?? throw new JsonException("LyDoXacMinh không được null.");
    }

    // F0: reject unsupported intent until A2 persists it and includes it in replay.
    void IJsonOnDeserialized.OnDeserialized()
    {
        if (LyDoXacMinh is not null)
            throw new JsonException("Phiên bản hiện tại chưa hỗ trợ LyDoXacMinh.");
    }
}
