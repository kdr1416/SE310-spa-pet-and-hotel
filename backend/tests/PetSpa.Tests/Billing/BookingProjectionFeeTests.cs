using PetSpa.Api.Services.Booking;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Enums;

namespace PetSpa.Tests.Billing;

public class BookingProjectionFeeTests
{
    [Fact]
    public void Project_IncludesOrderedPreInvoiceFeesAndCancelledTimestamp()
    {
        var cancelledAt = new DateTimeOffset(2035, 1, 2, 10, 0, 0, TimeSpan.Zero);
        var booking = new DonDatLich
        {
            Id = 42,
            TrackingCode = "FEE00042",
            TrangThai = BookingState.IN_PROGRESS,
            BatDauDuKien = new DateTimeOffset(2035, 1, 2, 2, 0, 0, TimeSpan.Zero),
            KetThucDuKien = new DateTimeOffset(2035, 1, 2, 4, 0, 0, TimeSpan.Zero),
            TenNguoiDat = "Lan",
            SoDienThoaiSnapshot = "0912345678",
            EmailSnapshot = "lan@test.vn",
            TongTamTinh = 200000,
            EmailDelivery = "SENT",
            PhuPhiDonDatLichItems =
            {
                new PhuPhi { Id = 2, DonDatLichId = 42, ChiTietDonId = null, TenPhuPhi = "Đón trễ", SoTien = 50000, LyDo = "Trễ 1h", HuyAt = cancelledAt },
                new PhuPhi { Id = 1, DonDatLichId = 42, ChiTietDonId = 9, TenPhuPhi = "Gỡ rối", SoTien = 80000, LyDo = "Lông rối nặng", HuyAt = null },
            }
        };

        var projected = BookingProjection.Project(booking);

        Assert.NotNull(projected.PhuPhi);
        Assert.Equal(2, projected.PhuPhi!.Count);
        Assert.Equal(1, projected.PhuPhi[0].MaPhuPhi);
        Assert.Equal("Gỡ rối", projected.PhuPhi[0].TenPhuPhi);
        Assert.Equal(80000, projected.PhuPhi[0].SoTien);
        Assert.Null(projected.PhuPhi[0].HuyAt);
        Assert.Equal(2, projected.PhuPhi[1].MaPhuPhi);
        Assert.Equal(cancelledAt, projected.PhuPhi[1].HuyAt);
    }
}
