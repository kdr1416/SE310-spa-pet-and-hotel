using System.Text.Json;
using System.Text.Json.Serialization;

namespace PetSpa.Core.DTOs.Care;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ReturnCancelledRequest
{
    public Guid RequestId { get; init; }
    public bool TraTruocQuyetToan { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LyDo
    {
        get;
        init => field = value?.Trim() ?? throw new JsonException("lyDo không được null.");
    }
}

public class Handover
{
    public Guid RequestId { get; set; }
    public bool XacNhanDaNhan { get; set; }
}
