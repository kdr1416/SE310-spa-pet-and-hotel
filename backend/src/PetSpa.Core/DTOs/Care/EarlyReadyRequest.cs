using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace PetSpa.Core.DTOs.Care;

public sealed class EarlyReadyRequest
{
    [Required]
    public Guid RequestId { get; set; }

    [Required]
    [StringLength(1000, MinimumLength = 1)]
    public string LyDo { get; set; } = string.Empty;

    [Range(1, int.MaxValue)]
    public int MaNhatKy { get; set; }

    public int[]? MaDichVuBo
    {
        get;
        init => field = value ?? throw new JsonException("MaDichVuBo không được null.");
    }
}
