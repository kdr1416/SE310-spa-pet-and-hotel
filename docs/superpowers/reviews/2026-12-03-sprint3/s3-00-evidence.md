# S3-00 — Schema amendment Sprint 3: bằng chứng và mô tả PR

## Thay đổi sau review

Tiếp trên commit `9ed13f1`, nhánh `schema/amend-sprint3`. Migration chạy được trên DB trống: luôn tạo hai quyền mới, không tạo ADMIN, không grant hoặc chèn threshold khi chưa có ADMIN. Người dùng xác nhận không còn DB local; Neon chưa update. Các DB test tạm đã xóa không thuộc điều kiện bảo toàn migration đã áp dụng.

- Sinh lại đúng một migration `20261211100916_Sprint3EnterpriseReadiness` bằng `dotnet ef migrations add`, gồm index thường `ix_email_outbox_booking_latest (don_dat_lich_id, id)` phục vụ R1.4 và kiểm FK. Giữ partial unique SERVICES_CHANGED/PENDING.
- Bỏ LOCK TABLE/guard ADMIN. Cả grant và threshold chọn actor theo `ORDER BY is_active DESC, id LIMIT 1`: ưu tiên ADMIN active, nếu không có thì ADMIN inactive ID nhỏ nhất. Không có ADMIN: chỉ có hai permission definitions. SQL idempotent bảo toàn dữ liệu cũ.
- `EmailOutboxStatus` và `CustomerRiskLevel` thay hai property string, `HasConversion<string>()`; kiểu cột varchar(10), default, CHECK và tên chuỗi trong PostgreSQL không đổi. Core có 17 enums, 34 entities.
- Fixture PostgreSQL trở lại migrate latest bình thường, không ADMIN giả/cleanup. Runbook Staging là migrate → bootstrap. Checklist Production riêng: migrate → tạo ADMIN theo quy trình được duyệt → đủ 26 quyền/grant → ba cấu hình nền; không chạy DbInitializer ở Production.
- Thiếu `CUSTOMER_RISK_THRESHOLD`: phần đọc của S3-R1 phải fallback `2` theo R2.3, không triển khai reader trong S3-00.
- Rate limit E04/E50 dùng `RATE_LIMITED` kèm Retry-After; giữ `TOO_MANY_PENDING`. Cập nhật spec/contract, không triển khai limiter ở đây.
- Chuyển bằng chứng triển khai khỏi Plan sang file này. E65/E66 vẫn planned, đề xuất Wave 3; các task runtime và ownership contract giữ nguyên.

## Kiểm chứng

Preflight: `dotnet ef migrations list` trên PostgreSQL tạm trống hiển thị cả ba migration Pending, gồm ID cũ `20261211084809`; EF remove đã gỡ ID đó, rồi EF add sinh ID mới `20261211100916`. Log cảnh báo thiếu __EFMigrationsHistory là do DB tạm chưa có schema. Không dùng kết quả này để suy diễn trạng thái DB khác; căn cứ sinh lại gồm xác nhận người dùng không còn DB local và Neon chưa update.

RED: 11 fail / 33 pass cho schema/migration: thiếu index, property còn string và guard còn chặn no-ADMIN/inactive-ADMIN. Lượt sửa ở `64946d0`: GREEN theo đúng filter yêu cầu **101/101 pass, 0 skipped**, 44 giây. **Full suite tại `64946d0`: 673 pass / 17 fail / 0 skipped**, 690 test, 5m09s; 0 timeout/abort. So sánh XML TRX xác nhận tập 17 case fail khớp chính xác baseline develop đã lưu: không có case lỗi mới hoặc case baseline bị che đi.

```powershell
dotnet test backend/PetSpa.sln --filter "FullyQualifiedName~Sprint3SchemaMigrationTests|FullyQualifiedName~SeedDataTests|FullyQualifiedName~DatabaseModelTests|FullyQualifiedName~DbContextFactoryTests|FullyQualifiedName~LiveIntegrationSpikeSupportTests"
dotnet test backend/PetSpa.sln
```

Các lệnh có thêm TRX logger để giữ bằng chứng. Test PostgreSQL xác nhận DB trống không cần ADMIN; chỉ ADMIN inactive vẫn có grant/threshold actor ID nhỏ nhất; active được ưu tiên hơn inactive dù ID lớn hơn; seed replay bảo toàn threshold, kiểu/default/CHECK/FK và index. Enum round-trip kiểm đủ 5 trạng thái outbox và 3 mức risk, string trong PostgreSQL giữ nguyên. Snapshot không có pending model changes. Không dùng/import backend/.env cho migration/test vì các connection trong đó là Neon. Chỉ dùng cluster PostgreSQL tạm loopback, live smoke tắt. Không chạy database update lên Neon. Việc push và mở draft PR được người dùng cho phép sau khi bổ sung test metadata grant; xem kết quả xuất bản ở PR/chat.

Lượt trước (`9ed13f1`): full 668 pass / 17 fail / 0 skipped trên 685 test. 17 case fail đã khớp hoàn toàn với baseline develop `2b700cc` bằng TRX; lượt sửa này đã đối chiếu cùng tập case, không sửa lỗi ngoài phạm vi.

Các test lỗi baseline cần xử lý riêng:

| Test | Case lỗi |
|---|---|
| `AvailabilityEndpointTests.Availability_ValidatesSpaDemandAndUsesSlotLimits` | valid, closed, holiday, no-grant, disabled-staff, minute-limit, pet-limit (7) |
| `ExtraChargesEndpointTests.AddExtraService_SingleAndComboInSameSlot_AddsMinutesWithoutExtraPetSeatAndSupportsReplay` | 1 |
| `Issue15BookingTests.Availability_HotelOnlyPet_ConsumesZeroSpaSlots` | 1 |
| `SharedDtoContractTests.Response_OnlyExposesContractProperties` | Scheduling.ShiftRegistrationDto có thêm tenNhanVien (1) |
| `SpaFlowTests.TwoPets_KeepBookedPricesAndCompleteOnlyAfterPaidFinalHandover` | 1 |
| `BookingCreateEndpointTests.InvalidBookingDoesNotReserveCapacity` | holiday, minutes (2) |
| `CapacityTests.Spa_ReadCompensation_CountsPetOnceAndComboMinutesOnce_WithoutWriting` | 1 |
| `DepositExpiryTests.CleanupCommit_SurvivesNextWriterRollback_AndCapacityDoesNotDoubleCompensate` | 1 |
| `WorkScheduleConcurrencyTests.E04_LastReservationVersusE55TransferRechecksCapacityUnderSlotLock` | bookingFirst=false (1) |
| `BookingCreateEndpointTests.ConcurrentRequestsReserveLastSeatOnce` | sameRequest=false (1) |

Baseline vẫn bật `SpaCapacityCalculator.TemporaryDemoBypassCapacity=true`; các lỗi capacity tái hiện ngoài nhánh task. Không đổi bypass hoặc DTO Scheduling trong S3-00. NuGet restore cũng báo NU1903 cho dependency hiện có `Microsoft.Bcl.Cryptography` 10.0.2; task không thay dependency.


## Quyết định và giới hạn

- Quyết định cũ bắt buộc ADMIN active và bootstrap trước migration đã được người dùng thay thế; không còn là điều kiện vận hành.
- Down giữ seed chung vì ON CONFLICT có thể tái sử dụng dữ liệu đã có; không thể xác định ownership an toàn để xóa khi rollback.
- Production bootstrap là checklist, không tạo tool hay tài khoản tự động. Migration chỉ grant cho ADMIN đã tồn tại tại thời điểm chạy; ADMIN tạo sau đó cần bước cấp quyền bootstrap riêng.
- Schema Amendment Protocol vẫn cần hai approve trước merge. Commit dùng identity của repo, không AI trailer; không commit .claude/.agents/.codex. Người dùng đã cho phép push và tạo PR sau khi test bổ sung hoàn tất.

## Review độc lập lượt sửa

Không có finding Critical/Important. Regenerated migration, designer và snapshot thống nhất; actor rule và các nhánh no-ADMIN/inactive/mixed đã có PostgreSQL test.

Dòng smoke Staging README đã được sửa 33 → 34 tên bảng để hướng dẫn nghiệm thu trong runbook đã sửa khớp helper/schema.

Góp ý Minor về metadata grant đã được bổ sung theo yêu cầu tiếp theo của người dùng:

- `Migration_ReplayedSeed_PreservesExistingGrantActorAndTimestamp`: actor seed được chọn là ADMIN 3, nhưng grant có sẵn của ADMIN 9 được ghi actor 9 và timestamp UTC `2025-01-02T03:04:05Z`; replay SQL thật của migration phải giữ cả hai trường, không thêm grant trùng.
- Kiểm tra âm trên PostgreSQL tạm: biến thể SQL cố tình ghi đè riêng `cap_boi_id` làm test fail (9 → 3); biến thể chỉ ghi đè `cap_at` cũng làm test fail. Migration khôi phục byte-for-byte sau kiểm tra.
- Nhóm S3-00 sau bổ sung: **102/102 pass, 0 skipped**. Full suite không chạy lại ở bước chỉ bổ sung test này; bằng chứng full gần nhất tại `64946d0` vẫn là 673 pass / 17 fail, khớp baseline develop. Không thay SQL seed hoặc code production trong bước bổ sung.
- Nhánh tích hợp `393509c` và baseline develop `2b700cc` có tree giống hệt. Commit mới ghi nhận lịch sử chung, không đổi code production, để PR vào nhánh tích hợp chỉ có diff S3-00; giữ nguyên các commit S3-00 đã tạo.

Các phần reviewer không đánh giá trong lượt này theo phạm vi đã chốt: 17 lỗi baseline, demo bypass, NU1903; runtime reader fallback/limiter ở task sau; bootstrap Production thực tế, trạng thái live Neon và approve của nhóm. Không có tuyên bố live PASS hoặc Production đã được bootstrap.
