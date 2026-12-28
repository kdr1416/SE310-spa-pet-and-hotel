using System.Text.Json.Serialization;

namespace PetSpa.Core.DTOs.Reporting;

public sealed record CustomerReportQuery(string? TuNgay, string? DenNgay);

public sealed record CustomersReport(
    int KhachMoi,
    int KhachQuayLai,
    IReadOnlyList<TopReportService> TopDichVu,
    IReadOnlyList<TopReportCustomer> TopKhach,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] CustomerReportRisk? RuiRo);

public sealed record TopReportService(int Ma, string Loai, string Ten, int SoLuot, decimal DoanhThu);

public sealed record TopReportCustomer(
    int MaKhachHang, string HoTen, string? SoDienThoai, int SoLuot, decimal TongTien);

public sealed record CustomerReportRisk(int Warning, int Blocked, int DatNguongDeXuat);
