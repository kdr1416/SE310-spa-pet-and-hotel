# S3-N1 — Outbox core

Base được người dùng duyệt: `origin/feat/sprint3-enterprise-readiness` tại `f74041f`; nhánh `feat/s3-n1-outbox-core`, PR target `feat/sprint3-enterprise-readiness`. Chỉ commit local, chưa push.

## Thay đổi

- Core: `IEmailOutbox`, typed internal `EnqueueEmailRequest`/payload chứa ID/tham số lịch.
- API: enqueue SQL idempotent trong transaction caller; không email snapshot thì bỏ qua; dedupe theo loại sự kiện, dồn SERVICES_CHANGED trong 10 phút.
- Worker: claim SKIP LOCKED, lease 2 phút, SMTP ngoài transaction, backoff 1/5/15/60 phút, DEAD ở lỗi thứ 5, lỗi/log không chứa nội dung hay recipient. Chặn kết quả từ lease cũ và cập nhật delivery chỉ cho bản mới nhất.
- Renderer tiếng Việt HTML/text: tracking link chỉ có code, giờ Việt Nam, HTML encode; dữ liệu dịch vụ/phụ phí hiện tại; không đưa ghi chú hủy/hoàn nội bộ vào mail.
- Transport dùng lại MailKit/MimeKit, giữ nguyên bốn phương thức email cũ cho N2. Program.cs chỉ thêm một dòng đăng ký module. README ghi cấu hình, transaction contract và at-least-once.
- Plan và response.md ghi việc tách AC1.10 đã duyệt.

## AC → test

| AC / quy tắc | Test |
|---|---|
| AC1.4 | `RetryBackoff_CountsOnlyFailures_AndStopsAfterFifthFailure` (2 lỗi rồi thành công; 5 lỗi DEAD, backoff, delivery, log an toàn, không nhặt lại) |
| AC1.5 | `OldResult_DoesNotOverwriteDeliveryOfNewerPendingRow` |
| AC1.6 | `BookingTemplates_HtmlAndText_EncodeContent_UseVietnamTimeAndCodeOnlyLink` (6 template), `RefundConfirmed_PreservesAmountIdAndVietnamTime_ExcludesPrivateDetails`, `TrackingResend_RendersMultipleBookingsWithoutRecipientInLink`, `OutboxEmail_SendsHtmlWithPlainTextAlternative`, `InvalidPublicBaseUrl_FailsBeforeSending` |
| AC1.9 | `TwoWorkers_ClaimTwentyRowsWithoutDuplicateSend` |
| Phần core AC1.10 | `Enqueue_UsesBusinessTransaction_Deduplicates_AndNeverNeedsSmtp`; enqueue không có SMTP dependency. **Chưa hoàn tất AC1.10 HTTP**: N2 phải test E04 201 + QUEUED và SMTP gọi 0 lần trong request. |
| R1.1/R1.2, nền tảng AC1.3 | Enqueue transaction bắt buộc, rollback không để lại outbox, email từ snapshot, thiếu email không chèn; không tuyên bố đã kiểm chứng HTTP nghiệp vụ. |
| R1.7, nền tảng AC1.8 | `Enqueue_RequiresTransaction_SkipsMissingEmail_AndCoalescesServicesForTenMinutes`, `ServicesChanged_RendersCurrentServicesAndTotal_NotEnqueuedSnapshot`; N2 kiểm chứng event wiring thêm/hủy dịch vụ thực tế. |
| Lease / cancellation | `Claim_SkipsLockedRows_AndRecoversOnlyExpiredLeases`, `StaleLeaseOwner_CannotFinalizeAfterAnotherWorkerReclaims`, `SmtpRunsWithoutDatabaseLocks_CancellationLeavesLeaseRecoverable` |
| Render đổi lịch trễ | `Rescheduled_RenderAfterAnotherReschedule_PreservesBothEventSchedules`: hai lần đổi lịch liên tiếp không làm email đầu lấy nhầm lịch mới nhất; dùng lịch cũ/mới của payload. |
| R1.4 TRACKING_RESEND | `TrackingResend_DoesNotUpdateAnyBookingDelivery` |
| Reminder dedupe nền tảng | `Reminder_DeduplicatesByBookingDateAndSlot_AllowsNewSlot`; AC1.7 scheduler thuộc N3. |
| DI / cờ Testing | `Module_ResolvesScopedServices_AndDisabledWorkerNeedsNoDatabase`, `TestingWorker_CanBeExplicitlyEnabled_AndStopsOnCancellation` |

## Kiểm chứng

TDD trên PostgreSQL tạm ở loopback, không dùng Neon: enqueue RED 3 fail → GREEN 3 pass; renderer RED 8 fail; worker/refund/MIME RED 9 fail → core GREEN 24 pass; module registration RED 3 fail → GREEN nhóm 27 pass. Các ca bổ sung GREEN 33. Regression sau review RED 1 fail (thiếu lịch mới của sự kiện) → GREEN nhóm cuối 34 pass.

Lệnh nhóm cuối:

```powershell
dotnet test backend/PetSpa.sln --filter 'FullyQualifiedName~PetSpa.Tests.Notification|FullyQualifiedName~SmtpEmailSenderTests'
```

Kết quả thật: **34 pass, 0 fail, 0 skip**, 52 giây (`n1-focused-after-review.trx`). Có 30 test case mới; 4 test SMTP cũ vẫn pass.

Lệnh full suite trên code cuối:

```powershell
dotnet test backend/PetSpa.sln
```

Kết quả thật: **704 pass, 17 fail, 0 skip; tổng 721**, 6 phút 19 giây, exit code 1 (`n1-full-after-review.trx`). So với `baseline-failures.trx` của develop: **0 tên test fail khác nhau; cả 17 thông báo lỗi giống hệt**. Không có test fail mới. Lần full trước sửa review: 703 pass / 17 fail / 720 tổng.

17 lỗi thuộc: `AvailabilityEndpointTests` (7), `BookingCreateEndpointTests` (3), và mỗi lớp 1 lỗi: `ExtraChargesEndpointTests`, `Issue15BookingTests`, `SpaFlowTests`, `CapacityTests`, `DepositExpiryTests`, `SharedDtoContractTests`, `WorkScheduleConcurrencyTests`. TRX, log và `failure-comparison.txt` đã lưu trong thư mục artifact `s3-n1` của phiên làm việc. `git diff --cached --check` không có lỗi whitespace.

## Phạm vi bàn giao

N2 còn event wiring, `QUEUED` trong DTO/contract, thay đoạn M2-14 và kiểm chứng AC1.1/1.2/1.3/1.8/1.10 qua nghiệp vụ HTTP. N3 còn scheduler AC1.7. E65/E66 ở Wave 3. Không thay auth, schema/migration, dependency hay frontend; không update Neon.

Baseline develop có 17 test fail do `TemporaryDemoBypassCapacity` và Scheduling DTO drift. Không sửa các lỗi đó hoặc bypass trong task này. NU1903 là cảnh báo được ghi nhận trước đó, ngoài phạm vi; không đổi dependency để xử lý. Log restore/test cuối không xuất hiện NU1903 hay dòng warning.

## Review cuối nhánh

Reviewer độc lập đọc toàn bộ diff tìm thấy một Important: RESCHEDULED dùng lịch hiện tại thay vì lịch mới của sự kiện. Đã sửa bằng payload lịch cũ/mới và kiểm chứng RED/GREEN cho hai lần đổi lịch trước khi gửi. Không có Critical/Important nào khác được ghi nhận; full suite sau sửa giữ nguyên tập 17 lỗi baseline.
