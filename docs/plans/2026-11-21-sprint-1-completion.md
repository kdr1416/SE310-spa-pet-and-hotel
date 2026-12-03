# Kế hoạch hoàn thành Sprint 1

**Mục tiêu** — Đưa đủ 15 operations Spa vào `develop` và nghiệm thu luồng chính cùng nhánh từ chối qua HTTP trên PostgreSQL test riêng.

**Người thực hiện** — Tech Lead tự triển khai toàn bộ. Thành viên tham gia duyệt PR theo quy định Sprint 1. Việc phân công triển khai bắt đầu từ Sprint 2.

**Nguồn chuẩn** — [Sprint 1 và quy tắc duyệt PR](sprint-1-core-plan.md), [API contract và UC10](../design/api-contract.md#2-registry-từng-operation), [D01–D19, Q01–Q08 và amendment M2](../requirements/scope-and-decisions.md), [FR01, storage và transaction](../design/system-design.md).

## Baseline và phạm vi

- `origin/develop` tại `e8e9af5` target `net9.0` và có 7/15 operations. [PR #23](https://github.com/kdr1416/SE310-spa-pet-and-hotel/pull/23) đã thêm Catalog. [PR #20](https://github.com/kdr1416/SE310-spa-pet-and-hotel/pull/20) đã đưa mảng JSONB mã lông vào cả schema và contract. Các API đã có cần sửa các lỗi về công suất, quyền, retry, trạng thái và ảnh được phát hiện trong audit.
- Phạm vi là backend Spa trong ngày, dịch vụ đơn. Hotel/đặt cọc, đặt combo, hủy từng pet E47, thu hồi invoice E25, OTP và tích hợp Vue là hạng mục riêng.
- Từ PR #24, dùng một `PostgresWebApplicationFactory` tại `backend/tests/PetSpa.Tests/Infrastructure/`, kết hợp JWT cấu hình riêng cho test và `PostgresTestDatabase`. Dùng `PETSPA_TEST_POSTGRES` trỏ PostgreSQL test local, mỗi test dùng database riêng do fixture tạo và dọn. Tái sử dụng factory này từ E04 đến Issue #13.
- Mỗi task viết test hồi quy, chạy `dotnet test --filter` để xác nhận lỗi kỳ vọng, rồi sửa và chạy lại. Mỗi endpoint dùng auth helper phải có integration test âm tính cho hai trường hợp: tài khoản thiếu quyền và tài khoản bị thu hồi quyền trong DB khi JWT vẫn còn hiệu lực. Cả hai trả `403 FORBIDDEN`.

## Kiến trúc

- Giữ `PetSpa.Core`, `PetSpa.Api`, `PetSpa.Tests`. Controller ánh xạ HTTP, service dùng trực tiếp `PetSpaDbContext`. FR01 đọc tài khoản active và quyền hiện tại từ DB. Có thể dùng helper nhỏ. Kiểm tra lại quyền, assignment và trạng thái trong transaction khi chúng quyết định mutation.
- E03/E04 gọi chung `SpaCapacityCalculator` để tính suất pet phân biệt và phút theo `KhungGioDatLich` (slot của một ngày và ca). E04 tính lại dưới khóa. Với booking đã tồn tại, khóa booking trước, rồi khóa các slot theo ID, đăng ký ca và invoice khi cần. E26 và E19 đều khóa booking trước invoice. Sau khi lấy khóa, đọc lại từ DB bằng projection hoặc reload để tránh dùng entity cũ trong EF Change Tracker.
- Storage private. Upload và kiểm tra ảnh trước transaction SQL. Nếu SQL rollback, dọn file best effort. Nếu upload lỗi, trả `503 STORAGE_UNAVAILABLE` và giữ nguyên trạng thái. DB chỉ lưu object path. Sinh signed URL 5 phút sau khi kiểm tra quyền truy cập đúng booking. SMTP chạy sau commit. Gửi lỗi vẫn giữ booking và trả `emailDelivery: "FAILED"`.
- Idempotency áp dụng cho E04/E11/E12/E15/E17/E18/E19/E23/E26. E04 dùng unique `don_dat_lich.request_id` và audit anonymous có unique theo operation/requestId. Lệnh nội bộ dùng unique `audit_log` theo `(actor_id, hanh_dong, request_id)`. Tìm replay theo đúng phạm vi unique. Đưa ID đích vào hash để key dùng lại cho pet hoặc invoice khác trả `409`.
- Lưu SHA-256 của payload chuẩn hóa và dữ liệu dựng lại response trong `audit_log.fingerprint`/`ket_qua`, cùng transaction nghiệp vụ. Multipart hash cả JSON chuẩn hóa và SHA-256 bytes của từng file theo field/key. Giữ thứ tự mảng có ý nghĩa, bỏ boundary và thứ tự phần multipart. Không lưu proof hay signed URL thô vào audit. Khi cần URL cho replay, ký lại sau khi áp quyền hiện tại.
- Cùng key và hash trả `200`, gồm replay của E04/E18/E23 vốn trả `201` lần đầu. Hash khác trả `409 IDEMPOTENCY_CONFLICT`. Với PostgreSQL `23505` của đúng index request key, rollback transaction hoặc về savepoint, bỏ trạng thái EF chưa commit và đọc bản đã commit để quyết định `200/409`. Xử lý riêng xung đột tracking code, invoice hiệu lực và tham chiếu ngân hàng. Khi ghi audit, chuẩn hóa trace ID về tối đa 40 ký tự và dùng cùng ID trong lỗi HTTP.
- E26 chỉ chuyển invoice sang `PAID`. E19 chỉ chuyển booking sang `COMPLETED` khi invoice `PAID`, có **ít nhất một** pet không bị hủy và mọi pet không bị hủy đều `DONE` (M2-04).

## Thứ tự PR và runtime

- [ ] **Sửa PR #24 trước trên `net9.0`.** Đồng bộ nhánh PR với `develop` và thực hiện toàn bộ tiêu chí Billing ở Task 04 dưới đây. Chạy build/test với runtime .NET 9, gồm checkout đồng thời qua PostgreSQL. Merge vào `develop` sau khi ca này qua và có **hai approvals từ người khác tác giả**. Nếu PR đã được merge bên ngoài kế hoạch, đưa các sửa chữa tương đương vào `develop` trước PR runtime.
- [ ] **Tạo PR riêng nâng lên `net10.0`**, dựa trên `develop` đã có Billing. Đồng bộ ba `.csproj`, CI và `dotnet-tools.json` theo bộ phiên bản tương thích. Chạy `dotnet build backend/PetSpa.sln -m:1`, `dotnet test backend/PetSpa.sln -m:1`, `dotnet tool restore`, `dotnet ef --version` và `dotnet ef migrations has-pending-model-changes --project backend/src/PetSpa.Api --startup-project backend/src/PetSpa.Api`. Kiểm tra thêm sinh SQL migration offline bằng EF. Merge PR runtime trước Task 01.
- [ ] **Sau hai PR trên, triển khai lần lượt `01 → 02 → 03 → 05 → 06`.** Task 04 được hoàn thành ở PR #24 nên không lặp lại. Lấy `develop` đã tích hợp làm base cho Issue #13. Áp review độc lập theo mục 5.2, gồm ít nhất một thành viên duyệt PR triển khai Issue #13.

## Ca hồi quy ưu tiên

- Hai checkout đồng thời hoặc replay có tiền thừa khác → PR #24 / Task 04.
- Hai khách tranh suất cuối hoặc khách retry sau khi đã giữ suất → Task 02.
- Tracking sai cặp hoặc đọc ảnh thuộc booking khác → Task 03.
- Hủy và check-in đồng thời, hoặc retry sau khi mã lông đã bị tắt → Task 05.
- Hai pet cuối bàn giao đồng thời hoặc tất cả pet đã bị hủy → Task 05 và Task 06.

## Phạm vi file dự kiến

Các đường dẫn tính từ root repo. [Create] và [Modify] chỉ vị trí dự kiến khi triển khai.

| Task | File chính |
|---|---|
| PR #24 / 04 · Billing | [Modify] `backend/src/PetSpa.Api/Controllers/Billing/InvoicesController.cs`, `backend/src/PetSpa.Api/Services/Billing/InvoiceService.cs`, `backend/src/PetSpa.Core/DTOs/Billing/InvoiceDto.cs`, `backend/tests/PetSpa.Tests/Billing/InvoicesEndpointTests.cs`. [Create] `backend/tests/PetSpa.Tests/Infrastructure/PostgresWebApplicationFactory.cs`. |
| PR runtime | [Modify] `backend/src/PetSpa.Core/PetSpa.Core.csproj`, `backend/src/PetSpa.Api/PetSpa.Api.csproj`, `backend/tests/PetSpa.Tests/PetSpa.Tests.csproj`, `.github/workflows/ci.yml` và `dotnet-tools.json` nếu cần đồng bộ tool. |
| 01 · Nền | [Modify] `backend/src/PetSpa.Api/Program.cs`, `backend/src/PetSpa.Api/Controllers/Identity/AuthController.cs`, `backend/src/PetSpa.Api/Middleware/GlobalExceptionMiddleware.cs`, `backend/src/PetSpa.Core/Common/ApiResponse.cs`, `backend/src/PetSpa.Api/Services/Billing/CatalogService.cs`, `backend/src/PetSpa.Api/Controllers/AvailabilityController.cs`, `backend/src/PetSpa.Api/Services/AvailabilityService.cs`, `backend/tests/PetSpa.Tests/CoreEnvelopeTests.cs`. [Create] `backend/src/PetSpa.Api/Services/SpaCapacityCalculator.cs` và `backend/src/PetSpa.Api/Services/Storage/IFileStorageService.cs`, `backend/src/PetSpa.Api/Data/Seeding/CatalogSeed.cs`. [Modify] `backend/src/PetSpa.Api/Data/Seeding/DbInitializer.cs` và `backend/README.md`. |
| 02 · E04 | [Create] `backend/src/PetSpa.Api/Controllers/Booking/BookingsController.cs`, `backend/src/PetSpa.Api/Services/Booking/BookingService.cs`, `backend/src/PetSpa.Core/DTOs/Booking/BookingCreate.cs`, `backend/src/PetSpa.Api/Services/Booking/IEmailSender.cs`, `backend/tests/PetSpa.Tests/Booking/BookingCreateEndpointTests.cs`. |
| 03 · E10a/E11/E12/E08 | [Modify] Booking controller/service của Task 02. [Create] `backend/src/PetSpa.Api/Controllers/Booking/TrackingController.cs`, `backend/src/PetSpa.Api/Services/Booking/TrackingService.cs`, `backend/tests/PetSpa.Tests/Booking/BookingManagementEndpointTests.cs`, `backend/tests/PetSpa.Tests/Booking/TrackingEndpointTests.cs`. |
| 05 · #9/E15, #10/E17–E18, #12/E19 | [Modify] `backend/src/PetSpa.Api/Controllers/Care/BookingPetsController.cs`, `backend/src/PetSpa.Api/Services/Care/CheckinService.cs`, `backend/src/PetSpa.Api/Services/Care/CareService.cs`, `backend/src/PetSpa.Api/Services/Care/HandoverService.cs` và endpoint tests tương ứng trong `backend/tests/PetSpa.Tests/Care/`. |
| 06 · #13 | [Create] `backend/tests/PetSpa.Tests/Flows/SpaFlowTests.cs`. [Modify] fixture chung nếu cần cấp dữ liệu nền cho luồng. |

## Chi tiết các task

### 01 · Sửa API nền và chuẩn bị storage

- [ ] **E01 và envelope · FR01.** Dùng ASP.NET Core `AddRateLimiter`/`UseRateLimiter` với `FixedWindowRateLimiter` áp riêng E01, partition theo client IP, mặc định **20 request/60 giây**, không queue. Đọc `RateLimiting:Login:PermitLimit` và `RateLimiting:Login:WindowSeconds` từ config. Lấy IP từ connection sau xử lý forwarded headers của proxy tin cậy nếu có. Vượt ngưỡng trả `429 RATE_LIMITED` và `Retry-After` tính bằng số giây nguyên, làm tròn lên thời gian còn lại. Test bằng factory riêng và ngưỡng override, kiểm tra request vượt ngưỡng và IP khác vẫn còn quota.
- [ ] Success envelope chỉ có `success`, `data`, `message`. Error envelope giữ `data: null`, `errorCode`, `errors: []` nếu không có lỗi field, và `traceId` có giá trị. Cập nhật `CoreEnvelopeTests`, map thiếu/hết hạn JWT thành `401 UNAUTHENTICATED`, giữ `400 VALIDATION_FAILED` khi thông tin đăng nhập sai.
- [ ] **E02 · UC10.** Trả đủ dịch vụ, combo, loại phòng active và khoảng size. Dùng query đọc `AsNoTracking()` theo nhóm, dùng projection hoặc eager loading. Test active/inactive, mảng rỗng và đo số lệnh SQL không tăng theo số dòng danh mục.
- [ ] **E03 · D04/Q01, D11/Q07, D17.** Tính theo giới hạn slot và số phút của nhân viên active có `CARE_UPDATE` và ca `APPROVED`. Trả `400 VALIDATION_FAILED` cho dịch vụ/ca không hợp lệ, `maCombo`, `maLoaiPhong` hay yêu cầu qua ngày. Slot không tồn tại trả `404 NOT_FOUND`. Slot đóng, ngày nghỉ hoặc không đủ suất/phút trả `409 CAPACITY_EXCEEDED`.
- [ ] **Storage · D02, D12.** Tạo một adapter `IFileStorageService` dùng chung cho E04/E08/E15/E17/E18. Adapter thật dùng private Supabase Storage. Trong test, fixture thay bằng fake upload/xóa/ký URL, hỗ trợ giả lập lỗi. Dùng tên object do server sinh, kiểm tra kích thước và signature/decode theo contract. Test fake ghi/xóa đúng object và ký TTL 5 phút.
- [ ] **Catalog Seed.** Dùng idempotent `insert-if-missing`. Tách mã lông từ `backend/src/PetSpa.Api/Data/Seeding/DbInitializer.cs` sang `CatalogSeed` với cờ `CatalogSeed:Enabled` độc lập. Cho phép chạy trên staging khi Dev Seed tắt, dùng ID của Admin hiện hữu làm `SuaBoiId` khi tạo cấu hình. Dưới transaction, tạo key `FUR_CONDITIONS` nếu thiếu hoặc khóa dòng cấu hình rồi chỉ thêm mã chuẩn chưa có vào mảng. Nếu hai lần seed cùng tạo key, đọc lại dòng thắng dưới khóa và tính lại danh sách mã thiếu. Giữ nguyên tên, trạng thái, cờ phụ phí và mã tùy chỉnh đã lưu. Ghi cấu hình và quy trình vào `backend/README.md`. Test chạy hai lần và chạy trên cấu hình đã chỉnh sửa với Dev Seed tắt.

### 02 · Tạo booking #6

- [ ] **E04 · D02/Q05, D04/Q01, D10/Q05, D15–D17.** Nhận multipart `BookingCreate`. Giấy tiêm là tùy chọn, nhưng `vaccinationFileKey` đã khai báo phải trỏ đến file trong request. `maThuCung` và `maHoSoTiemChung` phải thuộc đúng hồ sơ và proof scope, không suy luận ownership từ SĐT hoặc tên pet. Thiếu proof bắt buộc trả `403 PROOF_SCOPE_INVALID`. Đọc `EXTENSION_SETTINGS.otpEmail` và giữ cờ tắt trên staging Sprint 1. Khi cờ bật, áp guard proof theo contract. Luồng phát hành OTP dành cho Sprint 3.
- [ ] Tạo `PENDING`, snapshot giá/thời lượng, chi tiết pet/dịch vụ và giữ công suất cùng transaction. Kiểm tra replay trước guard công suất/proof thay đổi và trước I/O. Sinh tracking code **8 ký tự ngẫu nhiên** từ `A–Z` và `0–9`, không prefix, bằng `RandomNumberGenerator` và unique index ở DB. Nếu đụng index tracking, thử sinh lại tối đa ba lần. Nếu hết lượt, trả `503 TEMPORARY_FAILURE`. Dùng `IEmailSender` và fake để kiểm tra SMTP chạy sau commit. Ghi kết quả email vào dữ liệu dựng lại response. Trước khi có kết quả, replay dùng `FAILED` làm fallback và không gọi SMTP lần nữa.
- [ ] Kiểm chứng `201` lần đầu và `200` khi retry, `409` khi đổi payload, chỉ một booking commit khi tranh suất cuối và rollback nhả mọi thay đổi. Kiểm tra file đã tham chiếu bị thiếu, proof sai scope và SMTP lỗi vẫn trả thành công với `emailDelivery: "FAILED"`.

### 03 · Duyệt, từ chối và tra cứu #7/#8

- [ ] **E10a/E11/E12 · D04/Q01, D13, FR01.** Kiểm tra `BOOKING_APPROVE` hiện tại từ DB. List lọc `PENDING` theo `BookingQuery`, sort thời điểm tạo giảm dần rồi ID giảm dần. `kichThuocTrang > 100` trả `400 VALIDATION_FAILED`. Confirm và `STAFF_REJECTED` chỉ từ `PENDING`. Với biến thể `Cancel` khác đã có trong E12, áp guard contract. Staff hủy dưới 2 giờ trả `403 FORBIDDEN`, no-show trước mốc cuối ca + 30 phút hoặc hủy theo luồng này sau khi đã check-in trả `409 INVALID_TRANSITION`. Test phân trang, thu hồi quyền, transition và nhả suất/phút đúng một lần.
- [ ] **E08 · D09/Q05, D12.** Xác minh cặp SĐT/tracking từng request. Cặp sai trả chung `404 TRACKING_NOT_FOUND`. Khóa từ lần sai thứ năm trong 15 phút, khóa 15 phút và trả `429 RATE_LIMITED` cùng `Retry-After`. Chỉ trả projection public-safe của đúng booking. Test với metadata ảnh được fixture chuẩn bị rằng adapter chỉ ký URL cho ảnh đúng booking. Test hủy cạnh tranh check-in thuộc Task 05.

### 04 · Billing #11, thực hiện trong PR #24 trước Task 01

- [ ] **E23/E24 · D08/Q06, FR01.** Dùng request `CreateInvoiceCommand` theo wire schema `Command` và response `Invoice`/`InvoiceLine`. Tra `INVOICE_CREATE` từ DB. Khóa booking trước invoice, đọc lại pet, đảm bảo tối đa một invoice hiệu lực và snapshot đủ dòng giá đã chốt. Dùng format `INV-yyyyMMdd-XXXX` hiện có cho `soHoaDon` và unique ở DB. `qr` chỉ cấp cho invoice hiệu lực `UNPAID` còn phải trả nếu đã cấu hình chuyển khoản, còn lại trả `null`. Test tạo/replay đồng thời, DTO và `404 NOT_FOUND`.
- [ ] **E26 · D08/Q06, M2.** Tra `INVOICE_COLLECT` từ DB. Validate `Collect`, phương thức, số VND nguyên và `bangChungTraThua` khi có tiền trả lại. Thiếu bằng chứng trả `400 VALIDATION_FAILED`. Thực nhận trừ tiền trả lại lệch số phải thu trả `409 AMOUNT_MISMATCH`. Lưu số thu ròng trong `GiaoDichThu` và lưu tiền thực nhận, tiền trả lại, tham chiếu, bằng chứng trong `AuditLog.Sau` cùng transaction. Chỉ ghi một giao dịch thu và chuyển invoice sang `PAID`. Pet giữ nguyên trạng thái.
- [ ] PostgreSQL test dùng hai HTTP request với requestId khác nhau và cùng invoice, xác minh chỉ một receipt commit. Cùng requestId, cùng payload trả kết quả gốc. Đổi tiền nhận hoặc trả lại với cùng số ròng trả `409`. Kiểm tra test âm tính FR01 cho E23/E24/E26 và resolve Catalog, Invoice, Care qua DI.

### 05 · Care và Handover #9/#10/#12

- [ ] **E15/E17/E18 · FR01, D03/Q07, D11/Q07, D15–D16.** E15 yêu cầu `CHECKIN_PERFORM`, kỹ thuật viên được gán active có `CARE_UPDATE` và đăng ký `APPROVED` theo ngày và khung giờ thực tế của `ca_lam_viec` tại `Asia/Ho_Chi_Minh`. E17 yêu cầu `CARE_UPDATE`, E18 yêu cầu `PHOTO_UPLOAD`. Kiểm tra assignment và ca hiện tại. Admin override chỉ assignment/ca, vẫn áp quyền, trạng thái và ảnh. Ghi audit chứa actor, pet ID, operation, assignment và lý do do server ghi theo guard assignment/ca đã override. Khi `THU_GON` (khách đồng ý thu gọn), giữ size và giá cam kết từ snapshot. Test sai quyền, ca không hợp lệ, giá `THU_GON` và hủy cạnh tranh check-in chỉ commit kết quả hợp lệ.
- [ ] **Mã lông, ảnh và replay.** Đọc mã active từ cấu hình `FUR_CONDITIONS`, lưu mảng JSONB và dùng kết quả đã commit khi replay dù mã sau đó bị tắt. Dùng adapter Task 01 cho `anhTiepNhan`, `anhThanhPham` và ảnh care log. Sau upload, khóa và kiểm tra lại guard trước khi ghi metadata. Test mã lông nhiều lựa chọn, replay sau khi tắt mã bằng fixture, file lỗi không đổi trạng thái và cùng request key cho pet khác trả `409`.
- [ ] **E19 · PET_HANDOVER, M2-04.** Khóa booking trước invoice, đọc lại danh sách pet, yêu cầu `READY` và invoice `PAID`. Ghi `DONE`, `BanGiaoAt`, `BanGiaoBoiId` và audit. Cập nhật `COMPLETED` cùng transaction khi đủ bất biến ở trên. Test invoice unpaid, hai pet cuối bàn giao đồng thời, booking toàn pet hủy và replay giữ nguyên thời điểm bàn giao.

### 06 · Issue #13 và nghiệm thu

- [ ] Tạo nhánh `test/issue-13-e2e-spa-flow` từ `develop` đã tích hợp. Fixture chung chỉ cấp dữ liệu nền. Lấy JWT bằng E01 và tạo booking/invoice qua HTTP.
- [ ] **Luồng chính:** Catalog → Availability → đặt booking → list/duyệt → tracking → check-in nhiều mã lông → care action/log có ảnh → lập/xem invoice → checkout → bàn giao. Kiểm tra signed URL đúng phạm vi, snapshot giá, pet vẫn `READY` sau checkout và booking chỉ `COMPLETED` ở lần bàn giao cuối.
- [ ] **Nhánh từ chối:** Booking thứ hai đi qua E12. Kiểm tra nhả công suất đúng một lần và E15 từ chối booking đã hủy. Cộng hai kịch bản phủ đủ 15 operations.
- [ ] Chạy `dotnet build backend/PetSpa.sln -m:1` và `dotnet test backend/PetSpa.sln -m:1` với `PETSPA_TEST_POSTGRES`. Yêu cầu **0 errors, 0 warnings**, suite gồm `SeedDataTests` và không skip test giao dịch. Xác nhận PR triển khai Issue #13 và các PR sửa đã vào `develop`.
