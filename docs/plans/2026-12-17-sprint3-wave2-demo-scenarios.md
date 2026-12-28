# Sprint 3 — Kịch bản demo và kiểm chứng Wave 2

**Đã duyệt Wave 2 qua test live local ngày 17/12/2026.** Người dùng xác nhận chuyển sang chuẩn bị Wave 3. Integration tại thời điểm duyệt là `e2d3a3e`, gồm #82 và #76. Nội dung trùng commit CI `7ecef52` đạt 962/962 xUnit và frontend xanh. 17 lỗi bên dưới là kết quả lịch sử tại `d205112`.

Seeder giai đoạn 1 trên nhánh riêng đạt 979/979 xUnit và 491/491 Vitest khi chạy lại. Đã xác nhận 14 ca sẵn sàng cho 18–24/12 qua E03, E27 và E34d. Chưa nghiệm thu Neon, SMTP hoặc Supabase. Không suy diễn kết quả riêng từng TC từ xác nhận chung.

Đối chiếu [D24 và D25](../requirements/scope-and-decisions.md), [API contract](../design/api-contract.md) và [spec M7](../superpowers/specs/2026-12-03-sprint3-enterprise-readiness-design.md). Bảng dưới là kịch bản cần chạy trên môi trường demo, chưa phải kết quả kiểm thử thủ công.

## Demo trên dữ liệu riêng

Dùng bản build với `VITE_USE_MOCK_API=false`, API .NET và PostgreSQL demo có sẵn dữ liệu hai kỳ. Chọn tài khoản có quyền tương ứng. Chỉ thao tác ghi trên bản dữ liệu demo được phép thay đổi. Mở Network để đối chiếu request sau mỗi bước.

| Bước | Thao tác | Kết quả cần kiểm tra |
|---|---|---|
| 1 · C1, C4a, C4 | Mở `/admin/services` với SYSTEM_CONFIG. Xem catalog, tạo dịch vụ đủ bốn giá size và combo dùng dịch vụ đó, sửa giá rồi tải lại. | E30r trả cả mục ngừng hoạt động. E30a/b và E31a/b lưu đúng giá và thành phần. Đổi khoảng size qua E32 trên dữ liệu thử, kiểm tra booking cũ giữ giá snapshot. |
| 2 · C2, C4a, C4 | Mở `/admin/shifts-slots`, xem ca và slot theo ngày. Chọn ngày thử chưa có booking để đổi ca, slot và ngày nghỉ. Mở phần loại phòng ở `/admin/settings`. | E34a/d đọc cấu hình và slot. E34b/c, E56 lưu đúng sau khi tải lại. Với E33 thử giảm công suất dưới số đã đặt, hệ thống phải từ chối và giữ giá trị trước đó. Bỏ qua các mục có nhãn mock. |
| 3 · C3 | Với BOOKING_APPROVE gọi `GET /api/internal/overview` không kèm ngày, sau đó thử khoảng 91 ngày. | E37 mặc định hôm nay theo giờ Việt Nam. Khoảng 91 ngày trả 400 INVALID_DATE_RANGE. Chỉ doanh thu chịu bộ lọc ngày. |
| 4 · B1, B3 | Với REPORT_READ và quyền xem Tài chính, đi từ `/admin/finance` đến `/admin/reports?tab=revenue`. Đổi preset và đối chiếu E70. | Ngày gửi đúng preset. Thực thu bằng thu cọc cộng thu hóa đơn. Hoàn cọc hiển thị riêng. Kỳ trước bằng 0 thì phần trăm thay đổi là null. |
| 5 · B2, B3 | Chuyển sang Vận hành, kiểm tra E71 trên kỳ có booking hủy và kỳ trống. | Tổng từng loại hủy khớp số booking CANCELLED. Heatmap có đủ 7 ngày × số ca hoạt động. Kỳ trống hiển thị dấu “—” cho tỷ lệ null. |
| 6 · B3 | Ở mỗi tab kiểm tra tên truy cập của biểu đồ và bảng tương ứng. Xuất CSV, đối chiếu với khoảng đang chọn. | Biểu đồ có aria-label, bảng đọc được khi không dùng biểu đồ. CSV có BOM, tiêu đề tiếng Việt, CRLF. Kiểm tra escape chuỗi và giữ số âm bằng csv.spec.js. |

## Đo AC7.9

Chọn 92 ngày liên tiếp có dữ liệu demo, tính cả hai đầu. Lượt đo từ 17/09 đến 17/12/2026, kỳ trước từ 17/06 đến 16/09/2026. Dùng cùng query cho cả hai request.

```http
GET /api/admin/reports/revenue?tuNgay=2026-09-17&denNgay=2026-12-17&nhom=ngay
GET /api/admin/reports/operations?tuNgay=2026-09-17&denNgay=2026-12-17&nhom=ngay
```

**AC7.9 đạt trên dữ liệu demo localhost tại `d205112`.** Cả 12 lượt trả HTTP 200, mỗi lượt có 92 phần tử trong `chuoi` và đúng số liệu của hai kỳ.

- Dùng ASP.NET Core .NET 10 (Debug, Development) và PostgreSQL 17.10 trên cùng máy. Chạy EF Core migration và `DbInitializer` trên DB tạm riêng. Dùng chương trình seed ngoài repo để tạo 12 khách, 12 pet, 460 booking Spa hoàn tất, mỗi booking có một dịch vụ, một hóa đơn PAID và một giao dịch tiền mặt 150.000 đồng.
- Kỳ trước 17/06–16/09/2026 có 2 booking/ngày, tổng 184 booking và 27.600.000 đồng. Kỳ đo 17/09–17/12/2026 có 3 booking/ngày, tổng 276 booking và 41.400.000 đồng. Đã kiểm tra `tongQuan`, `soSanhKyTruoc` và hai mốc ngày kỳ trước trên mỗi response.
- Sau health check và đăng nhập Admin, gọi tuần tự E70 rồi E71, lặp tổng cộng 6 vòng với query trên. Đọc thời gian `Request finished` của ASP.NET Core Hosting Diagnostics, gồm truy vấn kỳ trước. Cột đầu là lần đầu gọi từng endpoint trên cùng tiến trình. Không tính các request khác khi đo Lighthouse.

| Endpoint | Lần đầu (ms) | 5 lần tiếp theo (ms) | Trung vị 5 lần lặp (ms) | Dưới 500 ms |
|---|---:|---|---:|---:|
| E70 | 458,11 | 78,69 · 26,91 · 27,79 · 26,26 · 24,92 | 26,91 | 6/6 |
| E71 | 279,78 | 81,89 · 31,61 · 31,52 · 31,26 · 50,85 | 31,61 | 6/6 |

Lần đầu E70 chỉ cách ngưỡng 41,89 ms. Phép đo này chưa đánh giá tải đồng thời, độ trễ Neon, booking Hotel/Combo, hủy hay hoàn cọc.

## Kết quả tại d205112

- `dotnet build backend/PetSpa.sln` thành công, 0 lỗi, 5 cảnh báo, gồm NU1903 và ASP0026.
- `dotnet test backend/PetSpa.sln --no-build --filter "FullyQualifiedName~ReportPeriodTests|FullyQualifiedName~OperationsReportServiceTests"` đạt 30/30.
- `npm --prefix frontend test` đạt 491/491 trong 56 file, gồm AdminReports và csv (AC7.7, AC7.8).
- `npm --prefix frontend run build` thành công cả mặc định và live. Bản mặc định tách Chart.js vào `auto-DaDcfd2_.js`, riêng với `AdminReportsView-BZHIIRbK.js`.
- `git diff --stat c4c3d0d^1 d205112 -- backend/src/PetSpa.Api/Migrations` không có thay đổi từ trước merge C1. Rà soát AC7.10 cho thấy E70/E71 đọc trực tiếp các bảng nghiệp vụ. Không thấy thay đổi DbContext, bảng, view hoặc cache báo cáo mới trong phần đã kiểm tra.

### Full xUnit và lỗi nền

| Lượt chạy | Qua | Lỗi | Bỏ qua | Diễn giải |
|---|---:|---:|---:|---|
| `dotnet test backend/PetSpa.sln` với cấu hình local ban đầu | 593 | 369 | 0 | Chạy riêng Kpi_CancelledExtraDoesNotCountServiceMinutes tái hiện lỗi xác thực PostgreSQL 28P01 trước khi tạo DB. Không dùng lượt này để đánh giá regression. |
| `dotnet test backend/PetSpa.sln --no-restore` trên PostgreSQL 17.10 tạm | 945 | 17 | 0 | 962 ca, 7 phút 4 giây, exit 1. Full suite chưa đạt. |

Lượt thứ hai dùng cluster riêng chỉ lắng nghe trên `127.0.0.1`. Test tự tạo và migrate các DB `petspa_test_<GUID>`. Số DB theo mẫu này trước và sau lượt chạy đều là 0. Đã dừng và dọn cluster tạm.

Đối chiếu [evidence Sprint 3](../superpowers/reviews/2026-12-03-sprint3/integration-corrections-evidence.md) cho thấy cả 10 phương thức và số ca lỗi của từng phương thức đều khớp. Chưa so từng bộ tham số hay thông báo lỗi. Các test thuộc lớp RevenueReportEndpointTests, OperationsReportEndpointTests, OperationsReportServiceTests và ReportPeriodTests đều qua trong lượt này. Số đo AC7.9 được ghi riêng ở trên.

| Phương thức xUnit (bỏ tiền tố `PetSpa.Tests.`) | Số ca lỗi |
|---|---:|
| `AvailabilityEndpointTests.Availability_ValidatesSpaDemandAndUsesSlotLimits` | 7 |
| `Billing.ExtraChargesEndpointTests.AddExtraService_SingleAndComboInSameSlot_AddsMinutesWithoutExtraPetSeatAndSupportsReplay` | 1 |
| `Booking.BookingCreateEndpointTests.ConcurrentRequestsReserveLastSeatOnce` | 1 |
| `Booking.BookingCreateEndpointTests.InvalidBookingDoesNotReserveCapacity` | 2 |
| `Booking.Issue15BookingTests.Availability_HotelOnlyPet_ConsumesZeroSpaSlots` | 1 |
| `Flows.SpaFlowTests.TwoPets_KeepBookedPricesAndCompleteOnlyAfterPaidFinalHandover` | 1 |
| `Foundation.CapacityTests.Spa_ReadCompensation_CountsPetOnceAndComboMinutesOnce_WithoutWriting` | 1 |
| `Foundation.DepositExpiryTests.CleanupCommit_SurvivesNextWriterRollback_AndCapacityDoesNotDoubleCompensate` | 1 |
| `Foundation.SharedDtoContractTests.Response_OnlyExposesContractProperties` | 1 |
| `Scheduling.WorkScheduleConcurrencyTests.E04_LastReservationVersusE55TransferRechecksCapacityUnderSlotLock` | 1 |

- 16 ca liên quan đến công suất trùng nhóm lỗi nền đã ghi nhận ở W1. Tại SHA này `SpaCapacityCalculator.TemporaryDemoBypassCapacity` vẫn là `true`. Cần chủ sở hữu xác nhận nguyên nhân từng ca trước khi kết luận.
- 1 ca kiểm tra DTO. `ShiftRegistrationDto` có thêm `tenNhanVien` và `soPetDuocGan` so với danh sách trong test. Nhánh W1 tại `f3830fa` đã cập nhật kỳ vọng nhưng thay đổi chưa có trên integration.
- Theo [plan Sprint 3](../superpowers/plans/2026-12-03-sprint3-enterprise-readiness-plan.md), lỗi nền không tự miễn điều kiện merge. TV1 cần phối hợp xử lý hoặc ghi nhận ngoại lệ được duyệt cho đúng PR và SHA.

### Lighthouse Accessibility

Đo bổ sung bằng Lighthouse CLI 13.8.0, Chrome headless, Navigation, `--preset=desktop --only-categories=accessibility`, Vite preview bản live trên localhost, chưa kết nối API demo. Đây là kiểm tra hồi quy hai trang công khai. AC6.1 trong spec thuộc W1, ngưỡng ≥ 90.

| Trang | Điểm | Audit còn lỗi |
|---|---:|---|
| /booking | 94 | color-contrast, heading-order, label-content-name-mismatch |
| /tracking | 93 | color-contrast, heading-order, label-content-name-mismatch |

**Lượt đo nội bộ trên `d205112` đạt 94–96/100.** Dùng Lighthouse 13.8.0 qua Node API, Chrome headless 150.0.7871.115, Navigation, cấu hình Desktop, chỉ đo Accessibility. Vite preview dùng bản production `VITE_USE_MOCK_API=false` kết nối API .NET và PostgreSQL demo localhost. Đăng nhập qua API cho Admin và nhân viên chăm sóc, giữ phiên khi điều hướng. Cả 10 lượt đều kết thúc tại đúng URL đích, gồm cả query chọn tab. Hai tab báo cáo gọi E70 và E71 thành công.

| Màn | 1350 × 940 | 768 × 1024 | Audit còn lỗi |
|---|---:|---:|---|
| Care tasks · `/staff/care-tasks` | 94 | 94 | A, B, C |
| Lịch của tôi · `/staff/dashboard` | 96 | 96 | A, B |
| Roster · `/admin/staff-schedule` | 96 | — | A, B |
| Doanh thu · `/admin/reports?tab=revenue` | 95 | — | A, B, C |
| Vận hành · `/admin/reports?tab=operations` | 95 | — | A, B, C |
| Dịch vụ & combo · `/admin/services` | 96 | — | A, B |
| Ca & slot · `/admin/shifts-slots` | 96 | — | A, B |
| Cài đặt · `/admin/settings` | 96 | — | A, B |

A = `color-contrast`, B = `label-content-name-mismatch`, C = `heading-order`. Dấu “—” là viewport không đo. Dữ liệu Care tasks chỉ có booking đã hoàn tất nên chưa đánh giá thẻ công việc đang xử lý.

Cả 7 tổ hợp màn và viewport trong AC6.1 đều vượt 90 trên SHA này. Hai trang công khai ở bảng trên đo riêng, chưa kết nối API demo. Năm lượt bổ sung cho màn Wave 2 dùng cùng cấu hình Desktop để tham khảo. AC7.8 kiểm bằng Vitest và build.

Sau khi đo, đã dừng API, Vite preview và PostgreSQL, dọn cluster và chương trình seed tạm. Không thay đổi schema hoặc dữ liệu của môi trường dùng chung.

### Bàn giao

TV1 cần phối hợp cập nhật [traceability](../design/requirements-traceability.md) sau khi đồng bộ W1 vì nhánh `fix/s3-w1-wave1-verify` đang sửa cùng file. Dùng bảng demo trên để liên kết C1–C4a/C4 và B1–B3 với bằng chứng sau khi chạy. Bảng route trong API contract ghi E70/E71 đã triển kha### Bàn giao Wave 3

Theo [plan Sprint 3](../superpowers/plans/2026-12-03-sprint3-enterprise-readiness-plan.md), đối chiếu GitHub ngày 17/12/2026. Mọi PR Sprint 3 nhắm vào `feat/sprint3-enterprise-readiness`.

| Owner | Việc tiếp theo |
|---|---|
| TV1 | Đề xuất bắt đầu P1 (E53/E60, D18). Chốt method, route, quyền và DTO cho E65/E66 trước O1. Kiểm tra điểm chung với O2 ở outbox. |
| TV2 | [#66 X1](https://github.com/kdr1416/SE310-spa-pet-and-hotel/pull/66) và [#67 O2](https://github.com/kdr1416/SE310-spa-pet-and-hotel/pull/67) đang mở đúng đích. Đồng bộ baseline và kiểm tra CI, review trước merge. |
| TV3 | [#83 B4/B5](https://github.com/kdr1416/SE310-spa-pet-and-hotel/pull/83) đang nhắm develop. Đổi base sang integration, kiểm tra lại diff E69/E72 và CI. |
| TV4 | [#63 V1/V2](https://github.com/kdr1416/SE310-spa-pet-and-hotel/pull/63) đã merge. Kiểm chứng E35/E36/E52 trên integration và ghi nhận phần cần Storage thật. |

[Traceability](../design/requirements-traceability.md) liên kết các nhóm C1–C4 và B1–B3. TV1 cần đồng bộ ghi chú planned của E70/E71 với bảng route khi cập nhật API contract. Seeder và tài liệu W2 vẫn cần review riêng trước khi tích hợp.
