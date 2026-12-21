using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PetSpa.Core.DTOs.Care;

public class CareLogCreate : IJsonOnDeserialized
{
    [Required]
    public Guid RequestId { get; set; }

    [StringLength(2000, MinimumLength = 1)]
    public string? GhiChu { get; set; }

    [Range(0.01, 999.99)]
    public decimal? CanNangTheoDoi { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool XacNhanHoanTatSom { get; init; }

    [Range(1, int.MaxValue)]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MaNgoaiLeAnh
    {
        get;
        init => field = value ?? throw new JsonException("MaNgoaiLeAnh không được null.");
    }

    // F0: reject unsupported intent until C1 persists it and includes it in replay.
    void IJsonOnDeserialized.OnDeserialized()
    {
        if (XacNhanHoanTatSom || MaNgoaiLeAnh is not null)
            throw new JsonException("Phiên bản hiện tại chưa hỗ trợ xác nhận hoàn tất sớm.");
    }
}
