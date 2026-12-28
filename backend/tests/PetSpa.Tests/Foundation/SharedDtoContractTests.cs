using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using PetSpa.Core.DTOs.Billing;
using PetSpa.Core.DTOs.Booking;

namespace PetSpa.Tests.Foundation;

public sealed class SharedDtoContractTests
{
    private const string Id = "9de41cc1-c2b9-41a6-875c-99a29cd5cecb";
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    [Theory]
    [InlineData("Care.Checkin", "\"lyDoXacMinh\":null")]
    [InlineData("Care.CareLogCreate", "\"xacNhanHoanTatSom\":null")]
    [InlineData("Care.CareLogCreate", "\"maNgoaiLeAnh\":null")]
    [InlineData("Billing.CheckoutRequestDto", "\"nganHang\":null")]
    [InlineData("Care.ReturnCancelledRequest", "\"lyDo\":null")]
    [InlineData("Care.ReturnCancelledRequest", "\"traTruocQuyetToan\":null")]
    public void PendingInputs_CannotSilentlyExecuteLegacyCommands(string name, string field)
    {
        var baseline = name == "Billing.CheckoutRequestDto"
            ? "\"phuongThuc\":\"BANK_TRANSFER\",\"soTienThucNhan\":1,\"soTienDaTraLai\":0,\"thamChieu\":\"QA\""
            : name == "Care.Checkin" ? "\"maNhanVien\":1"
            : name == "Care.ReturnCancelledRequest" ? "\"traTruocQuyetToan\":false"
            : "\"ghiChu\":\"QA\",\"xacNhanHoanTatSom\":false";
        Assert.NotNull(Deserialize(name, Command(baseline)));
        var stripped = baseline
            .Replace(",\"xacNhanHoanTatSom\":false", "")
            .Replace("\"traTruocQuyetToan\":false", "");
        var payload = string.IsNullOrEmpty(stripped) ? Command(field) : Command(stripped + "," + field);
        Assert.Throws<JsonException>(() => Deserialize(name, payload));
    }

    [Fact]
    public void CheckoutRequest_RetainsNganHang()
    {
        var request = (CheckoutRequestDto)Deserialize("Billing.CheckoutRequestDto", Command(
            "\"phuongThuc\":\"BANK_TRANSFER\",\"soTienThucNhan\":1,\"soTienDaTraLai\":0,\"thamChieu\":\"QA\",\"nganHang\":\"Test Bank\""));
        Assert.Equal("Test Bank", request.NganHang);
    }

    [Fact]
    public void InternalDetail_RoundTripsNestedFieldsWithoutChangingLegacyShapes()
    {
        const string fixture = """
            {"choPhepGhiNhanTienMuon":true,"thuCung":[{"maChiTietDon":41,"soDemChot":2,
             "checkInAt":"2026-12-20T09:00:00+07:00","maBangChungSanSang":51,"loaiPet":"CHO","sizeDuKien":"M","ghiChuDiUng":"sữa","ghiChuDiUngTheoDon":"thịt gà","chamSocRieng":{"viec":["UONG_THUOC"],"phiMoiDem":50000,"ghiChuThuoc":"1 viên"},"dichVu":[{"laPhatSinh":true}]}]}
            """;
        JsonElement RoundTrip(string name) => JsonSerializer.SerializeToElement(Deserialize(name, fixture), Options);
        var detail = RoundTrip("Booking.InternalBookingDetailResponse");
        Assert.True(detail.GetProperty("choPhepGhiNhanTienMuon").GetBoolean());
        var pet = detail.GetProperty("thuCung")[0];
        Assert.Equal(2, pet.GetProperty("soDemChot").GetInt32());
        Assert.Equal(51, pet.GetProperty("maBangChungSanSang").GetInt32());
        Assert.Equal("CHO", pet.GetProperty("loaiPet").GetString());
        Assert.Equal("M", pet.GetProperty("sizeDuKien").GetString());
        Assert.Equal("sữa", pet.GetProperty("ghiChuDiUng").GetString());
        Assert.Equal("thịt gà", pet.GetProperty("ghiChuDiUngTheoDon").GetString());
        Assert.Equal(TimeSpan.FromHours(7), pet.GetProperty("checkInAt").GetDateTimeOffset().Offset);
        Assert.Equal("1 viên", pet.GetProperty("chamSocRieng").GetProperty("ghiChuThuoc").GetString());
        Assert.True(pet.GetProperty("dichVu")[0].GetProperty("laPhatSinh").GetBoolean());

        foreach (var name in new[] { "Booking.BookingResponse", "Booking.InternalBookingResponse", "Booking.TrackingResponse" })
        {
            var legacy = RoundTrip(name);
            foreach (var field in new[] { "choPhepGhiNhanTienMuon", "maBangChungSanSang", "checkInAt", "soDemChot", "laPhatSinh", "ghiChuThuoc", "loaiPet", "sizeDuKien", "ghiChuDiUng", "ghiChuDiUngTheoDon" })
                Assert.DoesNotContain(field, legacy.GetRawText());
            Assert.Equal(41, legacy.GetProperty("thuCung")[0].GetProperty("maChiTietDon").GetInt32());
            Assert.Equal(50_000m, legacy.GetProperty("thuCung")[0].GetProperty("chamSocRieng").GetProperty("phiMoiDem").GetDecimal());
        }
    }

    public static TheoryData<string, string> ValidRequests => new()
    {
        { "Billing.ReceiptCreate", Command("\"soTien\":100000,\"phuongThuc\":\"CASH\",\"giaoDichAt\":\"2035-01-01T08:00:00+07:00\"") },
        { "Billing.RefundCreate", Command("\"soTien\":100000,\"lyDo\":\"Hoàn cọc\"") },
        { "Billing.RefundConfirm", Command("\"phuongThuc\":\"BANK_TRANSFER\",\"hoanAt\":\"2035-01-01T08:00:00+07:00\",\"thamChieu\":\"TEST-12345678\"") },
        { "Billing.FeeCreate", Command("\"tenPhuPhi\":\"Gỡ rối\",\"soTien\":50000,\"lyDo\":\"Khách đồng ý\"") },
        { "Billing.FeeEdit", Command("\"soTien\":60000,\"lyDo\":\"Điều chỉnh\"") },
        { "Billing.ExtraServiceRequest", Command("\"maDichVu\":1,\"maKhungGio\":2,\"lyDo\":\"Thêm dịch vụ\"") },
        { "Billing.ServiceActionRequest", Command("\"hanhDong\":\"COMPLETE\"") },
        { "Billing.ReasonCommand", Command("\"lyDo\":\"Khách yêu cầu\"") },
        { "Booking.CustomerQuery", "{\"soDienThoai\":\"0901234567\"}" },
        { "Booking.PetEdit", Command("\"tenThuCung\":\"Milo\"") },
        { "Booking.RescheduleRequest", Command("\"maKhungGio\":2,\"ngayTra\":\"2035-01-02\",\"lyDo\":\"Dời lịch\"") },
        { "Booking.TrackingCancel", Command("\"soDienThoai\":\"0901234567\",\"trackingCode\":\"TRK-1111\",\"lyDo\":\"Khách hủy\"") },
        { "Booking.TrackingResend", "{\"soDienThoai\":\"0901234567\",\"email\":\"guest@example.test\"}" },
        { "Booking.AssignmentRequest", Command("\"maNhanVien\":1,\"lyDo\":\"Đổi người phụ trách\"") },
        { "Booking.ShiftQuery", "{\"ngay\":\"2035-01-01\",\"maCa\":1}" },
        { "Booking.PetCancelRequest", Command("\"lyDo\":\"Hủy riêng\",\"soDemDaO\":0,\"maThanhPhanDaLam\":[]") },
        { "Scheduling.ScheduleQuery", "{\"tuNgay\":\"2035-01-01\",\"denNgay\":\"2035-01-02\",\"maNhanVien\":1}" },
        { "Scheduling.ShiftRegisterRequest", Command("\"ngay\":\"2035-01-01\",\"maCa\":1") },
        { "Scheduling.ShiftDecisionRequest", Command("\"quyetDinh\":\"APPROVE\"") },
        { "Scheduling.ShiftWindowWriteRequest", Command("\"tuNgay\":\"2035-01-01\",\"denNgay\":\"2035-01-02\",\"moAt\":\"2034-12-01T00:00:00Z\",\"dongAt\":\"2034-12-31T00:00:00Z\"") },
        { "Scheduling.ShiftTransferRequest", Command("\"ngay\":\"2035-01-01\",\"maCa\":1,\"lyDo\":\"Điều chuyển\"") }
    };

    [Theory, MemberData(nameof(ValidRequests))]
    public void Requests_DeserializeAndValidateWithoutExtraBusinessFields(string name, string json)
    {
        var request = Deserialize(name, json);
        Assert.Empty(Errors(request));
        using var input = JsonDocument.Parse(json);
        using var output = JsonDocument.Parse(JsonSerializer.Serialize(request, request.GetType(), Options));
        foreach (var property in input.RootElement.EnumerateObject())
            Assert.True(output.RootElement.TryGetProperty(property.Name, out _), property.Name);
        Assert.False(output.RootElement.TryGetProperty("actorId", out _));
    }

    [Theory]
    [InlineData("Booking.PetEdit", "tenThuCung")]
    [InlineData("Booking.PetEdit", "canNang")]
    [InlineData("Billing.FeeEdit", "soTien")]
    [InlineData("Billing.RefundConfirm", "bangChungFileKey")]
    [InlineData("Scheduling.ScheduleQuery", "maNhanVien")]
    public void OptionalField_ExplicitNullRejected(string name, string field)
    {
        var valid = ValidRequests.Single(row => (string)row[0] == name)[1].ToString()!;
        var json = valid[..^1] + $",\"{field}\":null}}";
        Assert.Throws<JsonException>(() => Deserialize(name, json));
    }

    [Theory]
    [InlineData("Booking.PetEdit")]
    [InlineData("Billing.FeeEdit")]
    public void Patch_RejectsUnknownFieldsAndNoBusinessChanges(string name)
    {
        Assert.Throws<JsonException>(() => Deserialize(name, Command("\"actorId\":1")));
        Assert.NotEmpty(Errors(Deserialize(name, Command("\"lyDo\":\"Lý do\"").Replace(",\"lyDo\":\"Lý do\"", name.EndsWith("PetEdit") ? "" : ",\"lyDo\":\"Lý do\""))));
    }

    [Theory]
    [InlineData("Billing.ReceiptCreate", "\"soTien\":0,\"phuongThuc\":\"CASH\",\"giaoDichAt\":\"2035-01-01T00:00:00Z\"")]
    [InlineData("Billing.RefundCreate", "\"soTien\":1.5,\"lyDo\":\"Hoàn\"")]
    [InlineData("Billing.RefundCreate", "\"soTien\":100000000000000,\"lyDo\":\"Hoàn\"")]
    [InlineData("Booking.PetEdit", "\"canNang\":0")]
    [InlineData("Booking.PetEdit", "\"canNang\":1.234")]
    [InlineData("Booking.PetCancelRequest", "\"soDemDaO\":-1,\"lyDo\":\"Hủy\",\"maThanhPhanDaLam\":[]")]
    [InlineData("Billing.ExtraServiceRequest", "\"maDichVu\":1,\"maCombo\":2,\"maKhungGio\":1,\"lyDo\":\"Thêm\"")]
    [InlineData("Billing.ExtraServiceRequest", "\"maKhungGio\":1,\"lyDo\":\"Thêm\"")]
    [InlineData("Billing.ServiceActionRequest", "\"hanhDong\":\"CANCEL\"")]
    [InlineData("Billing.ServiceActionRequest", "\"hanhDong\":\"complete\"")]
    public void Requests_RejectInvalidBusinessValues(string name, string properties) =>
        Assert.NotEmpty(Errors(Deserialize(name, Command(properties))));

    [Theory, MemberData(nameof(ValidRequests))]
    public void RequiredFields_CannotBeOmitted(string name, string json)
    {
        if (!json.Contains("requestId")) return;
        Assert.Throws<JsonException>(() => Deserialize(name, json.Replace($"\"requestId\":\"{Id}\",", "")));
        Assert.NotEmpty(Errors(Deserialize(name, json.Replace(Id, Guid.Empty.ToString()))));
    }

    [Fact]
    public void ScheduleQuery_RejectsReversedDatesWithoutRejectingEmployeeFilter()
    {
        Assert.NotEmpty(Errors(Deserialize("Scheduling.ScheduleQuery", "{\"tuNgay\":\"2035-02-01\",\"denNgay\":\"2035-01-01\"}")));
        Assert.Empty(Errors(Deserialize("Scheduling.ScheduleQuery", "{\"tuNgay\":\"2035-01-01\",\"denNgay\":\"2035-01-02\",\"maNhanVien\":1}")));
    }

    [Theory]
    [InlineData("Billing.DepositDto", "maTienCoc,maDon,trangThaiYeuCau,coSoTinh,tyLe,soTienYeuCau,hetHanAt,thucNhan,khauTru,giuLai,danhHoan,daHoan,hoanCoc")]
    [InlineData("Billing.RefundDto", "maHoanCoc,maTienCoc,soTien,lyDo,trangThai,hoanAt,thamChieu")]
    [InlineData("Billing.PageDeposit", "items,trang,kichThuocTrang,tongSo")]
    [InlineData("Billing.PageRefund", "items,trang,kichThuocTrang,tongSo")]
    [InlineData("Billing.FeeDto", "maPhuPhi,maDon,maChiTietDon,tenPhuPhi,soTien,lyDo,huyAt")]
    [InlineData("Booking.CustomerDto", "maKhachHang,hoTen,soDienThoai,email,thuCung,canhBao")]
    [InlineData("Booking.PetDto", "maThuCung,tenThuCung,loaiPet,giong,canNang,ngaySinh,loaiLong,ghiChuDiUng")]
    [InlineData("Booking.AcknowledgedResponse", "daTiepNhan,thongBao")]
    [InlineData("Scheduling.ShiftRegistrationDto", "maDangKy,maNhanVien,ngay,maCa,trangThai,lyDoDieuChuyen,tenNhanVien,soPetDuocGan")]
    [InlineData("Scheduling.ShiftWindowDto", "maDot,tuNgay,denNgay,moAt,dongAt")]
    public void Response_OnlyExposesContractProperties(string name, string expected)
    {
        var type = typeof(BookingQuery).Assembly.GetType("PetSpa.Core.DTOs." + name);
        Assert.NotNull(type);
        Assert.Equal(expected.Split(',').Order(), type.GetProperties().Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name)).Order());
    }

    private static string Command(string properties) => $"{{\"requestId\":\"{Id}\",{properties}}}";

    [Theory]
    [InlineData("Billing.ReceiptCreate", "giaoDichAt")]
    [InlineData("Billing.RefundConfirm", "hoanAt")]
    [InlineData("Scheduling.ShiftWindowWriteRequest", "moAt")]
    [InlineData("Scheduling.ShiftWindowWriteRequest", "dongAt")]
    public void InstantInput_RequiresExplicitOffset(string name, string field)
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse(ValidRequests.Single(row => (string)row[0] == name)[1].ToString()!)!;
        foreach (var invalid in new[] { "2035-01-02T10:30:00", "2035-01-02" })
        {
            json[field] = invalid;
            Assert.Throws<JsonException>(() => Deserialize(name, json.ToJsonString()));
        }
        foreach (var valid in new[] { "2035-01-02T10:30:00Z", "2035-01-02T10:30:00+07:00", "2035-01-02T10:30:00-05:00" })
        {
            json[field] = valid;
            Assert.NotNull(Deserialize(name, json.ToJsonString()));
        }
    }

    [Theory]
    [InlineData(999.99, true)]
    [InlineData(1000, false)]
    public void PetEdit_WeightFitsPostgresPrecision(double weight, bool valid) =>
        Assert.Equal(valid, Errors(new PetEdit { RequestId = Guid.NewGuid(), CanNang = (decimal)weight }).Count == 0);

    private static object Deserialize(string name, string json)
    {
        var type = typeof(BookingQuery).Assembly.GetType("PetSpa.Core.DTOs." + name);
        Assert.NotNull(type);
        return JsonSerializer.Deserialize(json, type, Options)!;
    }
    private static List<ValidationResult> Errors(object request)
    {
        var errors = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), errors, true);
        return errors;
    }
}
