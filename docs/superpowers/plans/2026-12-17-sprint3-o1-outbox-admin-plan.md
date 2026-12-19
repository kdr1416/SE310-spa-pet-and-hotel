# S3-O1 Email Outbox Admin — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Cho admin xem danh sách email outbox (E65), gửi lại bản `DEAD` (E66), tự dọn bản `SENT` > 90 ngày, và có màn hình `/admin/email-outbox`.

**Architecture:** Hướng A đã chốt: `EmailOutboxAdminService` (scoped) + `AdminEmailOutboxController` + `EmailOutboxRetentionService` (BackgroundService), đăng ký trong `AddNotificationOutbox`. Authz/idempotency/audit theo mẫu `CapacityAdminService`. Không đổi schema, không đổi `IEmailOutbox`/`EmailOutboxWorker`; retry chỉ chuyển `DEAD → PENDING` rồi để worker hiện có gửi.

**Tech Stack:** .NET 10 Web API + EF Core/Npgsql, xUnit + `WebApplicationFactory<Program>` + `PostgresTestDatabase`, Vue 3 + PrimeVue 4 + Pinia + Tailwind, Vitest. **Không thêm dependency.**

**Spec:** `docs/superpowers/specs/2026-12-17-sprint3-o1-outbox-admin-design.md` (đã duyệt, mặc định O-Q1…O-Q4). Mã `AC-*`, `PC-*`, `O-Q*` bên dưới lấy từ spec đó.

## Global Constraints

- Không schema change / migration / dependency mới. Không sửa `Program.cs`, `DbInitializer.cs`, `PetSpaDbContext.cs`, `permissions.js`, `auth.js`, `App.vue`, `staffService.js`, `AdminSettingsView.vue`, `OtpService`, `TrackingService`, `SmtpEmailSender`, `EmailOutboxWorker`, `IEmailOutbox`.
- Quyền E65/E66 = `SYSTEM_CONFIG`, kiểm DB mỗi request: actor active + dòng grant `SYSTEM_CONFIG` tường minh; **không** kiểm role (PC-2).
- Thứ tự lỗi: 401 `UNAUTHENTICATED` → 403 `FORBIDDEN` → 400 `VALIDATION_FAILED`/`INVALID_DATE_RANGE` → 404 `NOT_FOUND` → 409 (`INVALID_TRANSITION` | `IDEMPOTENCY_CONFLICT`). Không thêm `errorCode` mới (O-Q4).
- E65: `page ≥ 1` (mặc định 1), `size 1..100` (mặc định 20), `tuNgay`/`denNgay` đủ cả hai, `yyyy-MM-dd`, 1–90 ngày gồm hai đầu, theo ngày Asia/Ho_Chi_Minh trên `created_at`; sắp `created_at desc, id desc`; field query lạ ⇒ 400.
- Không bao giờ trả `payload`, `dedupe_key`, `khoa_den`, tracking code, nội dung email, email gốc; `nguoiNhan` luôn mask (`n***@g***.com`, không hợp lệ ⇒ `***`). Log chỉ chứa id/số lượng, không log message exception hay dữ liệu dòng.
- E66: chỉ `DEAD`; 409 nếu có bản outbox `id` lớn hơn cùng booking; 409 nếu `DEAD` có `created_at` cũ hơn 90 ngày (O-Q1 mặc định); sau retry: `PENDING`, `so_lan_thu=0`, `gui_luc_som_nhat=now`, `khoa_den=null`, `loi_cuoi=null`, booking `email_delivery='QUEUED'`, `email_attempt_at=now` (chỉ khi là bản mới nhất); thứ tự khóa **booking → outbox**; không gọi SMTP trong request; 1 `audit_log` `EMAIL_OUTBOX_RETRY`.
- Retention: chỉ xóa `SENT` có `sent_at < now − 90 ngày` (đúng 90 ngày thì giữ), lô 500, cờ `EmailOutbox:RetentionEnabled` (tắt trong `Testing`), log chỉ `Deleted: n`.
- Không gửi email thật (test dùng sender giả). Test DB chỉ là DB tạm loopback qua `PETSPA_TEST_POSTGRES` (không đọc/in giá trị). Không migrate Neon.
- Git: không commit/push/PR khi chưa được phép; commit (khi được phép) chỉ stage theo đường dẫn cụ thể, trên `feat/sprint3-o1-outbox-admin`, **không** dòng AI attribution, không đụng `.claude/`, `.agents/`, `.codex/`. Các bước "Commit" dưới đây chỉ là điểm dừng đề xuất — chỉ chạy khi Tuấn cho phép.
- Không sửa assertion để che lỗi. Ngoại lệ có chủ đích duy nhất: `NotificationRegistrationTests` đang assert đúng 2 hosted service, Task 5 phải đổi thành 3 vì thêm retention (hành vi thay đổi có chủ đích).

## Review Focus

Các lớp input/failure mà spec ngầm yêu cầu nhưng dễ bị bỏ sót (mỗi dòng đã được gắn test ở task sở hữu):
1. Email lạ: không có `@`, nhiều `@`, local/domain 1 ký tự, domain không có dấu chấm, chuỗi rỗng ⇒ không bao giờ lộ nguyên địa chỉ, không throw (Task 1).
2. `DEAD` có bản `SERVICES_CHANGED` `PENDING` mới hơn cùng booking ⇒ 409, không vi phạm partial unique index, dữ liệu không đổi (Task 3).
3. Replay `requestId` với `id` khác ⇒ 409 `IDEMPOTENCY_CONFLICT`; replay sau khi worker đã gửi thành `SENT` vẫn trả 200 kết quả ghi lúc retry, không audit thêm (Task 3).
4. `DEAD` đúng 90 ngày vs 90 ngày + 1 giây; `SENT` đúng 90 ngày được giữ (Task 3, 5).
5. Hai request retry đồng thời + worker `FinalizeAsync`/enqueue đồng thời không deadlock, đúng 1 thắng (Task 4).
6. Admin có menu nhưng backend 403 ⇒ UI hiện "không có quyền", không hiện bảng cũ, không tự retry; bấm "Gửi lại" lặp dùng cùng `requestId` (Task 6).

---

## File ownership

**Tạo mới (O1 sở hữu):**
- `backend/src/PetSpa.Core/DTOs/Notification/EmailOutboxAdminDto.cs`
- `backend/src/PetSpa.Api/Services/Notification/EmailAddressMasker.cs`, `EmailOutboxAdminService.cs`, `EmailOutboxRetentionService.cs`
- `backend/src/PetSpa.Api/Controllers/Notification/AdminEmailOutboxController.cs`
- `backend/tests/PetSpa.Tests/Notification/EmailAddressMaskerTests.cs`, `AdminEmailOutboxListTests.cs`, `AdminEmailOutboxRetryTests.cs`, `AdminEmailOutboxRetryPostgresTests.cs`, `EmailOutboxRetentionTests.cs`
- `frontend/src/services/api/emailOutboxService.js`, `frontend/src/views/admin/AdminEmailOutboxView.vue`
- `frontend/tests/unit/emailOutboxService.spec.js`, `frontend/tests/components/AdminEmailOutbox.spec.js`, `frontend/tests/unit/emailOutboxRoute.spec.js`

**Sửa file có sẵn (nhỏ):**
- `backend/src/PetSpa.Api/Extensions/NotificationExtensions.cs` (+2 dòng đăng ký) — file N1 đã merge.
- `backend/tests/PetSpa.Tests/Notification/NotificationRegistrationTests.cs` (2 → 3 hosted service).

**Shared files — cần phối hợp, chỉ sửa đúng phần của O1, báo Tuấn trước khi sửa:**

| File | Thay đổi O1 | Phối hợp |
|---|---|---|
| `docs/design/api-contract.md` | thêm E65/E66 + 3 DTO (Task 7) | P1/TV2 cũng sửa; **không** sửa tổng operation; TV1 điều phối thứ tự merge |
| `frontend/src/router/index.js` | +1 route `email-outbox` trong khối `/admin` (Task 6) | P1 đổi `meta` route `staff`; khác dòng |
| `frontend/src/layouts/AppLayout.vue` | +1 mục menu nhóm "Quản trị & Hệ thống" (Task 6) | P1 đổi điều kiện mục nhân viên |
| `permissions.js`, `auth.js`, `App.vue`, interceptor | **không sửa** | P1 sở hữu; O1 phụ thuộc ánh xạ `SYSTEM_MANAGE→SYSTEM_CONFIG` (PC-5) |

## Dependencies giữa task

T1 → T2 → T3 → T4; T5 độc lập sau T1 (chỉ chung `NotificationExtensions.cs` với T2/T3 nên làm tuần tự để khỏi conflict trong file đó); T6 cần hợp đồng response của T2/T3 (có thể làm song song sau T3); T7 cuối.

## Ánh xạ requirement → AC → implementation → test

| Yêu cầu | AC | Implementation | Test |
|---|---|---|---|
| Mask PII | AC-L4 | `EmailAddressMasker.Mask` | `EmailAddressMaskerTests` (T1), `AdminEmailOutboxListTests` raw JSON (T2) |
| Authz grant-only | AC-L1, AC-R1 | `EmailOutboxAdminService.FindActorAsync` | `AdminEmailOutboxListTests`, `AdminEmailOutboxRetryTests` (T2, T3) |
| Danh sách/lọc/phân trang | AC-L2, L3, L5 | `ListAsync` | T2 |
| Retry state machine | AC-R2…R6, R9 | `RetryAsync` | T3 |
| Concurrency + worker | AC-R7, R8 | khóa booking→outbox | T4 (PostgreSQL) |
| Retention | AC-D1…D3 | `EmailOutboxRetentionService.PurgeAsync` | T5 |
| UI | AC-F1…F4 | view/service/route/menu | T6 |
| Hồi quy | AC-X1 | không đổi worker/enqueue/renderer | T7 chạy toàn bộ test |

---

### Task 1: DTOs + `EmailAddressMasker`

**Files:**
- Create: `backend/src/PetSpa.Core/DTOs/Notification/EmailOutboxAdminDto.cs`, `backend/src/PetSpa.Api/Services/Notification/EmailAddressMasker.cs`
- Test: `backend/tests/PetSpa.Tests/Notification/EmailAddressMaskerTests.cs`

**Interfaces:**
- Produces (namespace `PetSpa.Core.DTOs.Notification`):
  - `sealed record EmailOutboxItem(int Id, string Loai, int? MaDon, string NguoiNhan, string TrangThai, int SoLanThu, DateTimeOffset GuiLucSomNhat, string? LoiCuoi, DateTimeOffset? SentAt, DateTimeOffset CreatedAt, bool ChoPhepGuiLai)`
  - `sealed record PageEmailOutboxItem(IReadOnlyList<EmailOutboxItem> Items, int Trang, int KichThuocTrang, int TongSo)`
  - `[JsonUnmappedMemberHandling(Disallow)] sealed class EmailOutboxRetryRequest : ContractCommand` (chỉ `RequestId`, không rule thêm)
- Produces (namespace `PetSpa.Api.Services.Notification`): `static class EmailAddressMasker { public static string Mask(string? email); }`

- [ ] **Step 1: Viết test fail** — `EmailAddressMaskerTests` (`[Theory]`): `"nguyen@gmail.com"→"n***@g***.com"`, `"a@b.co"→"a***@b***.co"`, `"x@mail.example.com"→"x***@m***.example.com"` (chỉ che nhãn domain đầu, giữ phần còn lại), và các input lạ `null`, `""`, `"   "`, `"no-at"`, `"a@@b.com"`, `"@gmail.com"`, `"a@"`, `"a@nodot"` ⇒ đúng `"***"`. Thêm `Fact`: với 8 input trên, kết quả không chứa nguyên input (trừ `"***"`) và không throw.
- [ ] **Step 2: Chạy** `dotnet test backend/PetSpa.sln --filter FullyQualifiedName~EmailAddressMaskerTests` → FAIL (không compile: type chưa có).
- [ ] **Step 3: Implement** `EmailAddressMasker.Mask(string? email): string` — trim; hợp lệ khi đúng một `@`, local và domain không rỗng, domain có ≥1 dấu `.` không ở đầu/cuối; hợp lệ ⇒ `local[0] + "***@" + domainLabel0[0] + "***" + phần domain từ dấu chấm đầu`; ngược lại `"***"`. Tạo luôn DTO ở Core (record chỉ dữ liệu, `ContractCommand` theo mẫu `RoomPatchRequest`).
- [ ] **Step 4: Chạy lại** test trên → PASS; `dotnet build backend/PetSpa.sln` không thêm warning mới.
- [ ] **Step 5: Commit (chỉ khi được phép)** — `git add -- backend/src/PetSpa.Core/DTOs/Notification/EmailOutboxAdminDto.cs backend/src/PetSpa.Api/Services/Notification/EmailAddressMasker.cs backend/tests/PetSpa.Tests/Notification/EmailAddressMaskerTests.cs`; message `[S3-O1] Email outbox admin DTOs and recipient masking`.

---

### Task 2: E65 danh sách — service + controller

**Files:**
- Create: `backend/src/PetSpa.Api/Services/Notification/EmailOutboxAdminService.cs`, `backend/src/PetSpa.Api/Controllers/Notification/AdminEmailOutboxController.cs`
- Modify: `backend/src/PetSpa.Api/Extensions/NotificationExtensions.cs` (đăng ký `AddScoped<EmailOutboxAdminService>()`)
- Test: `backend/tests/PetSpa.Tests/Notification/AdminEmailOutboxListTests.cs`

**Interfaces:**
- Consumes: T1 DTOs + `EmailAddressMasker`; `PetSpaDbContext` (`EmailOutboxSet`, `NhanVienSet`); `TimeProvider`.
- Produces:
  - `sealed record OutboxAdminResult<T>(int StatusCode, T? Data, string Message, string? ErrorCode, List<ApiErrorItem>? Errors)` (cùng hình dạng `CapacityMutationResult<T>`; đặt cùng file service).
  - `sealed record EmailOutboxQuery(string? TrangThai, string? Loai, string? MaDon, string? TuNgay, string? DenNgay, string? Page, string? Size)` — mọi tham số là **string thô** (như `GetSlots`) để tự phát hiện sai định dạng và `errors.field`; `null` = không gửi, `""` = gửi rỗng ⇒ 400.
  - `Task<OutboxAdminResult<PageEmailOutboxItem>> EmailOutboxAdminService.ListAsync(int actorId, EmailOutboxQuery query, IReadOnlyCollection<string> unknownKeys, CancellationToken ct)`
  - Controller: `[HttpGet("/api/admin/email-outbox")]`; controller tự tính `unknownKeys` = key query không thuộc 7 tên hợp lệ; `TryActor`/`Unauthenticated`/`Respond` sao theo `AdminCapacityController`.

- [ ] **Step 1: Viết test fail** `AdminEmailOutboxListTests` (`PostgresWebApplicationFactory` + JWT helper sao từ `AdminCapacityEndpointTests.CreateClient`, seed `NhanVien` + `Quyen SYSTEM_CONFIG` + `NhanVienQuyen`). Test (tên → assertion chính):
  - `NoToken_Returns401_Unauthenticated`; `InactiveActor_403`; `AdminWithoutGrant_403_EvenWithBadQuery` (role ADMIN, không grant, `?size=999` ⇒ 403 `FORBIDDEN`, **không** 400); `RevokedGrantBetweenRequests_SecondIs403` (cùng JWT); `StaffWithGrant_200` (PC-3).
  - `Defaults_PageOneSizeTwenty_SortedByCreatedAtDescThenIdDesc` (seed 25 dòng, một cặp `created_at` bằng nhau để kiểm `id desc`); `TongSo_CountsAfterFilter`.
  - `Filters_TrangThai_Loai_MaDon_DateRange_AndCombined`; khoảng ngày theo giờ VN: dòng `created_at = 2026-12-10T17:30:00Z` thuộc ngày VN `2026-12-11`.
  - `InvalidQuery_Returns400_WithField` (Theory): `trangThai=XYZ`→`trangThai`; `loai=FOO`→`loai`; `maDon=0`/`abc`→`maDon`; `page=0`/`size=0`/`size=101`/`size=`→`page`/`size`; `foo=1`→`foo`; `tuNgay` không kèm `denNgay` (và ngược lại) → 400 `INVALID_DATE_RANGE`, đảo ngày, khoảng 91 ngày → 400 `INVALID_DATE_RANGE`, đúng 90 ngày ⇒ 200, ngày sai định dạng `2026-13-01` → 400.
  - `Response_DoesNotLeak`: seed dòng có `Payload` chứa `"trackingCode":"TRK-SECRET"`, `DedupeKey`, `KhoaDen`, `NguoiNhan = "khach.hang@example.com"`; đọc **chuỗi JSON thô** và assert không chứa `khach.hang@example.com`, `TRK-SECRET`, `payload`, `dedupeKey`, `khoaDen`; có `"k***@e***.com"`.
  - `ChoPhepGuiLai_TrueOnlyForDeadWithoutNewerSibling` (DEAD mới nhất=true; DEAD có sibling id lớn hơn=false; SENT/FAILED=false; `TRACKING_RESEND` DEAD booking null=true).
- [ ] **Step 2: Chạy** `dotnet test backend/PetSpa.sln --filter FullyQualifiedName~AdminEmailOutboxListTests` → FAIL (404 route chưa tồn tại / không compile).
- [ ] **Step 3: Implement** `ListAsync` + controller. Điểm quyết định: `FindActorAsync` giống hệt `CapacityAdminService` (active + `SYSTEM_CONFIG` grant, `AsNoTracking`); validate **sau** authz; lọc `created_at` bằng `[startUtc, endExclusiveUtc)` từ ngày VN (`TimeZoneInfo` `SE Asia Standard Time` trên Windows / `Asia/Ho_Chi_Minh` nơi khác, tự viết helper trong service, không dùng private của Capacity); `ChoPhepGuiLai` tính trong **cùng query SQL** bằng `DEAD && !EmailOutboxSet.Any(o => o.DonDatLichId == x.DonDatLichId && o.Id > x.Id)` (booking null ⇒ true) và `&& x.CreatedAt >= now − 90 ngày` (O-Q1, để UI khớp E66); `Select` thẳng sang `EmailOutboxItem` rồi mask ở bộ nhớ; không `Include`, không đọc `Payload`.
- [ ] **Step 4: Chạy lại** test trên → PASS; chạy `--filter FullyQualifiedName~Notification` để chắc không phá `NotificationRegistrationTests` (service scoped chưa thêm hosted service).
- [ ] **Step 5: Commit (chỉ khi được phép)** — stage 5 file trên theo đường dẫn; message `[S3-O1] E65 admin email outbox list`.

---

### Task 3: E66 retry — service + controller + test hành vi

**Files:**
- Modify: `EmailOutboxAdminService.cs`, `AdminEmailOutboxController.cs`
- Test: `backend/tests/PetSpa.Tests/Notification/AdminEmailOutboxRetryTests.cs`

**Interfaces:**
- Consumes: T2 (`OutboxAdminResult<T>`, `FindActorAsync`, helper mask/map), `AuditLog`, `EmailOutboxSet.FromSqlInterpolated`.
- Produces: `Task<OutboxAdminResult<EmailOutboxItem>> RetryAsync(int actorId, int id, EmailOutboxRetryRequest request, string traceId, CancellationToken ct)`; controller `[HttpPost("/api/admin/email-outbox/{id}/retry")]` với `[FromRoute] int id` (route không constraint `:int` để `id=abc`/`0` ⇒ 400 `VALIDATION_FAILED` field `id` thay vì 404 route) và `[FromBody] EmailOutboxRetryRequest`.

- [ ] **Step 1: Viết test fail** `AdminEmailOutboxRetryTests` (cùng helper như T2). Các test:
  - `Auth`: 401/403 (inactive; admin không grant; thu hồi giữa hai request) với body hợp lệ — *ghi chú:* body sai bị model-binding 400 trước action theo `Program.cs:44` (hành vi chung của repo, giống Capacity), nên AC-R1 "403 kể cả body sai" chỉ kiểm cho query ở E65; test E66 403 dùng body hợp lệ.
  - `Validation_400`: thiếu `requestId`, `requestId` không phải uuid, `Guid.Empty`, field lạ, `id=0`, `id=abc`; `Missing_404` (id không tồn tại).
  - `DeadLatest_Retry_Returns200_AndMutatesRow` (AC-R2): seed booking `email_delivery=FAILED` + outbox `DEAD`(`SoLanThu=5`, `KhoaDen`/`LoiCuoi="DELIVERY_FAILED"`), fake `Clock` cố định; assert response `trangThai=PENDING, soLanThu=0, choPhepGuiLai=false`; DB: `GuiLucSomNhat=now`, `KhoaDen=null`, `LoiCuoi=null`, booking `QUEUED` + `email_attempt_at=now`; đúng 1 `AuditLog` (`HanhDong=EMAIL_OUTBOX_RETRY`, `LoaiDoiTuong=EMAIL_OUTBOX`, `DoiTuongId=id`, `ActorId`); sender giả được đếm **0 lần** gọi.
  - `NonDead_409_InvalidTransition_NoChange_NoAudit` Theory `PENDING/SENDING/SENT/FAILED` (AC-R3).
  - `DeadWithNewerSibling_409` Theory sibling `SENT/PENDING/FAILED/DEAD` cùng booking, gồm `SERVICES_CHANGED` `PENDING` mới hơn (AC-R4); message chứa "mới hơn"; dữ liệu và audit không đổi; không `DbUpdateException`.
  - `TrackingResendDeadWithoutBooking_200_BookingUntouched` (AC-R5).
  - `Replay_SameRequestIdSameId_200_NoExtraAudit` (kể cả sau khi đổi dòng sang `SENT` thủ công: vẫn 200, trả kết quả đã ghi); `SameRequestIdDifferentId_409_IdempotencyConflict` (AC-R6).
  - `DeadOlderThan90Days_409` (`created_at = now − 90d − 1s`), `Dead_ExactlyAt90Days_200` (biên: `created_at = now − 90d` được retry; quy ước "cũ hơn 90 ngày" = `<`) (AC-R9).
- [ ] **Step 2: Chạy** `--filter FullyQualifiedName~AdminEmailOutboxRetryTests` → FAIL (route chưa có).
- [ ] **Step 3: Implement `RetryAsync`**, theo `ExecuteMutationAsync` của Capacity: fingerprint = SHA256 hex của `{id}` + `requestId`; `FindActorAsync` → `FindReplayAsync(actorId, "EMAIL_OUTBOX_RETRY", requestId)` (cùng fingerprint & `KetQua` hợp lệ ⇒ 200 "Yêu cầu đã được thực hiện." trả lại `KetQua` đã lưu; khác ⇒ 409 `IDEMPOTENCY_CONFLICT`) → nếu relational: transaction + `pg_advisory_xact_lock` khóa từ SHA256(`"email-outbox-admin:{actorId}:retry:{requestId:N}"`) 8 byte đầu → kiểm lại actor/replay → nạp dòng (404) → nếu có `DonDatLichId`: `SELECT id FROM don_dat_lich WHERE id = {x} FOR UPDATE` → **sau đó** `SELECT * FROM email_outbox WHERE id = {id} FOR UPDATE` (cùng cách `FinalizeAsync`) → kiểm `DEAD` (409 "chỉ gửi lại được email ở trạng thái DEAD"), sibling `Id >` (409 "đã có email mới hơn"), tuổi ≤ 90 ngày (409 "bản email quá cũ") → cập nhật dòng + booking (`UPDATE don_dat_lich SET email_delivery='QUEUED', email_attempt_at=now WHERE id=…`; guard sibling đã kiểm nên không cần `NOT EXISTS`) → `AuditLog` (`Truoc`/`Sau` chỉ chứa trạng thái, không email) → `SaveChanges` + commit; bắt unique violation `ix_audit_log_actor_id_hanh_dong_request_id` ⇒ replay; `IsTransient` ⇒ 503 `TEMPORARY_FAILURE`. Các 409 từ kiểm tra state **không** ghi audit.
- [ ] **Step 4: Chạy lại** → PASS; cộng `--filter FullyQualifiedName~Notification` → vẫn pass.
- [ ] **Step 5: Commit (chỉ khi được phép)** — stage service, controller, test; message `[S3-O1] E66 admin email outbox retry`.

---

### Task 4: Concurrency + worker integration (chỉ test PostgreSQL)

**Files:**
- Test: `backend/tests/PetSpa.Tests/Notification/AdminEmailOutboxRetryPostgresTests.cs` (nếu lộ lỗi thì sửa `EmailOutboxAdminService.cs`)

**Interfaces:**
- Consumes: T3 `RetryAsync`; `FoundationTestSupport.CreateAsync(now)`; helper `Services/Worker/Sender/Row/AddRow` của `EmailOutboxWorkerTests` (sao chép mẫu sang file này, không sửa file cũ); sender giả đếm lần gửi.

- [ ] **Step 1: Viết test** (PostgreSQL thật):
  - `ConcurrentRetries_DifferentRequestIds_ExactlyOneSucceeds` (AC-R7): `Task.WhenAll` hai `RetryAsync` trên cùng DEAD từ hai scope ⇒ một 200, một 409 `INVALID_TRANSITION`; đúng 1 audit.
  - `RetryRacingWorkerFinalizeAndEnqueue_NoDeadlock`: chạy đồng thời `RetryAsync` (DEAD A), `worker.ProcessBatchAsync()` trên dòng PENDING khác cùng booking, và enqueue một `SERVICES_CHANGED` mới cùng booking; `WaitAsync(30s)` — không timeout/`PostgresException 40P01`; kết quả hợp lệ ở cả hai thứ tự (retry thắng ⇒ 200; enqueue vào trước ⇒ 409).
  - `RetryThenWorker_SendsOnce_SetsSent` (AC-R8): sau retry, `ProcessBatchAsync` ⇒ sender nhận đúng 1 lần, dòng `SENT`, booking `email_delivery=SENT`; gọi lần hai không gửi nữa.
  - `RetryThenWorkerFails_FollowsBackoffFromAttemptOne`: sender ném lỗi ⇒ `SoLanThu=1`, `FAILED`, `GuiLucSomNhat = now + 1 phút`; lặp tới `SoLanThu=5` ⇒ `DEAD` (đủ 5 lần).
- [ ] **Step 2: Chạy** `--filter FullyQualifiedName~AdminEmailOutboxRetryPostgresTests`. Kỳ vọng: PASS nếu T3 đúng; nếu FAIL do deadlock/thứ tự khóa ⇒ sửa thứ tự khóa trong `RetryAsync` (không sửa worker), không sửa assertion.
- [ ] **Step 3: Chạy lặp** test concurrency 10 lần liên tiếp (`for i in $(seq 10)`), cả 10 phải pass — chống flaky.
- [ ] **Step 4: Commit (chỉ khi được phép)** — test (+ service nếu sửa); message `[S3-O1] Outbox retry concurrency and worker integration tests`.

---

### Task 5: Retention service + đăng ký DI

**Files:**
- Create: `backend/src/PetSpa.Api/Services/Notification/EmailOutboxRetentionService.cs`
- Modify: `backend/src/PetSpa.Api/Extensions/NotificationExtensions.cs` (`AddHostedService<EmailOutboxRetentionService>()`), `backend/tests/PetSpa.Tests/Notification/NotificationRegistrationTests.cs` (hosted service 2 → 3; thêm `Assert.Single(...OfType<EmailOutboxRetentionService>())` và khởi động service khi cờ tắt không cần DB)
- Test: `backend/tests/PetSpa.Tests/Notification/EmailOutboxRetentionTests.cs`

**Interfaces:**
- Produces: `sealed class EmailOutboxRetentionService(IServiceScopeFactory scopes, IConfiguration config, TimeProvider clock, ILogger<EmailOutboxRetentionService> logger, IHostEnvironment? env = null) : BackgroundService` với `public async Task<int> PurgeAsync(CancellationToken ct)` — xóa theo lô 500 đến hết, trả tổng số dòng đã xóa; `ExecuteAsync` chờ 5 phút sau khởi động rồi lặp mỗi 24 giờ (`clock`-agnostic: dùng `Task.Delay`), không chạy khi `EmailOutbox:RetentionEnabled=false` hoặc môi trường `Testing` (cùng quy tắc mặc định của `WorkerEnabled`).

- [ ] **Step 1: Viết test fail** `EmailOutboxRetentionTests` (PostgreSQL, fake `Clock` đặt `now`):
  - `Purge_DeletesOnlySentOlderThan90Days`: `SENT` `sent_at = now−90d−1s` bị xóa; `sent_at = now−90d` (đúng biên) và `now−89d` được giữ; `DEAD/FAILED/PENDING/SENDING` với `created_at` rất cũ (kể cả `sent_at` giả) được giữ (AC-D1).
  - `Purge_BatchesOf500_AndIsIdempotent`: seed 1.201 dòng `SENT` cũ ⇒ trả 1.201, bảng còn 0; gọi lần hai trả 0, không lỗi (AC-D2).
  - `Purge_DoesNotChangeBookingEmailDelivery` (AC-D2).
  - `Purge_LogsOnlyCount`: logger giả thu thập; có `EmailOutboxRetentionCompleted` với `Deleted`, không chứa email/`NguoiNhan` (AC-D2).
  - `Disabled_FlagFalse_AndTestingEnvironment_StartsWithoutTouchingDb` — đưa vào `NotificationRegistrationTests` (AC-D3) theo mẫu worker.
- [ ] **Step 2: Chạy** `--filter FullyQualifiedName~EmailOutboxRetention|FullyQualifiedName~NotificationRegistration` → FAIL.
- [ ] **Step 3: Implement** `PurgeAsync` bằng `ExecuteSqlInterpolatedAsync`: `DELETE FROM email_outbox WHERE id IN (SELECT id FROM email_outbox WHERE trang_thai = 'SENT' AND sent_at < {cutoff} ORDER BY id LIMIT 500)` lặp tới khi trả 0; `cutoff = clock.GetUtcNow() − 90 ngày`; mỗi vòng dùng scope + `PetSpaDbContext` mới; bắt `OperationCanceledException` thoát êm, lỗi khác chỉ log loại lỗi (không message) rồi chờ chu kỳ sau. Tên cột đúng theo cấu hình EF của `email_outbox` (đọc `PetSpaDbContext`/migration trước khi viết SQL).
- [ ] **Step 4: Chạy lại** → PASS; chạy `--filter FullyQualifiedName~Notification` toàn bộ → PASS (kiểm AC-X1 cho N1/N2/N3).
- [ ] **Step 5: Commit (chỉ khi được phép)** — 4 file; message `[S3-O1] Email outbox retention for sent rows older than 90 days`.

---

### Task 6: Frontend — service, view, route, menu

**Files:**
- Create: `frontend/src/services/api/emailOutboxService.js`, `frontend/src/views/admin/AdminEmailOutboxView.vue`
- Modify (shared, báo trước): `frontend/src/router/index.js` (+1 route), `frontend/src/layouts/AppLayout.vue` (+1 menu)
- Test: `frontend/tests/unit/emailOutboxService.spec.js`, `frontend/tests/components/AdminEmailOutbox.spec.js`, `frontend/tests/unit/emailOutboxRoute.spec.js`

**Interfaces:**
- Produces: `emailOutboxService = { list({ trangThai, loai, maDon, tuNgay, denNgay, page, size }), retry(payload /* {id, requestId?} */) }`; `list` → `httpClient.get("/admin/email-outbox", { params })` loại bỏ param `undefined`/rỗng; `retry` → `requirePositiveInt(payload.id, "id", ...)` rồi `httpClient.post(`/admin/email-outbox/${id}/retry`, { requestId: ensureRequestId(payload) })` (mẫu `customerRiskService`).
- Route: `{ path: "email-outbox", name: "admin-email-outbox", component: () => import("../views/admin/AdminEmailOutboxView.vue"), meta: { capability: "SYSTEM_MANAGE", title: "Email outbox" } }`; menu: `{ to: "/admin/email-outbox", label: "Email outbox", icon: Mail }` trong nhóm "Quản trị & Hệ thống", hiện theo `auth.can("SYSTEM_MANAGE")` như các mục hệ thống khác (đọc `menuGroups` trước khi thêm để bám đúng cách điều kiện đang dùng).

- [ ] **Step 1: Viết test fail.**
  - `emailOutboxService.spec.js`: `list` gửi đúng params và bỏ param rỗng; `retry({id:7})` POST `/admin/email-outbox/7/retry` với `requestId` được sinh và **ghi ngược vào payload** (gọi lại cùng payload ⇒ cùng `requestId`); `retry({id:0})` reject lỗi validation field `id`.
  - `AdminEmailOutbox.spec.js` (mẫu `AdminCustomerRisk.spec.js`, mock service, stub `Dialog`): hiện loading rồi bảng, `nguoiNhan` hiển thị đúng chuỗi đã mask, trạng thái hiển thị bằng chữ; rỗng (không bộ lọc / có bộ lọc: thông điệp khác); lỗi tải ⇒ nút "Thử lại" gọi lại `list`; đổi bộ lọc ⇒ `page=1` và `list` đúng params; phân trang `aria-label="Trang sau"` ⇒ `page: 2`; nút "Gửi lại" **chỉ** ở dòng `choPhepGuiLai`; bấm ⇒ dialog nêu loại + email mask, xác nhận ⇒ `retry` được gọi với `requestId`, thành công ⇒ toast/aria-live và refresh; bấm xác nhận lại sau lỗi mạng `TEMPORARY_FAILURE` dùng **cùng** `requestId`; 409 ⇒ thông báo chứa "mới hơn" rồi refresh; 403 ở `list` ⇒ hiện "Bạn không có quyền xem email outbox", **không** còn bảng, không gọi `list` lần hai (AC-F4); 403 ở `retry` ⇒ thông báo thiếu quyền.
  - `emailOutboxRoute.spec.js`: route tồn tại với `meta.capability = "SYSTEM_MANAGE"`; `canAccess` cho STAFF không có `SYSTEM_CONFIG` = false, cho người có `SYSTEM_CONFIG` = true; menu `AppLayout` có mục này với capability đúng (cách kiểm theo test layout hiện có nếu có, nếu không kiểm qua `menuGroups` export/mount tối thiểu).
- [ ] **Step 2: Chạy** `npm --prefix frontend test -- emailOutbox AdminEmailOutbox` → FAIL.
- [ ] **Step 3: Implement** service, view, route, menu. View: `DataTable` lazy/server-side, caption bảng, `label` cho mọi control lọc, dialog xác nhận trả focus về nút gọi, vùng `aria-live="polite"` cho kết quả, `Tag` có chữ; lưu `pendingRetry = { id, payload }` để dùng lại `requestId` cho đến khi thành công/409; không đụng `AdminSettingsView.vue`/`staffService.getMailOutbox` (mock cũ).
- [ ] **Step 4: Chạy lại** test trên → PASS; `npm --prefix frontend test` toàn bộ (baseline 491 + mới) và `npm --prefix frontend run build` → thành công.
- [ ] **Step 5: Commit (chỉ khi được phép)** — 7 file theo đường dẫn; message `[S3-O1] Admin email outbox screen`.

---

### Task 7: Contract + regression + UAT checklist

**Files:**
- Modify (shared, báo trước): `docs/design/api-contract.md` — **chỉ** hàng E65/E66 trong registry, 4 DTO (`EmailOutboxQuery`, `PageEmailOutboxItem`, `EmailOutboxItem`, `EmailOutboxRetry`), mô tả 409 `INVALID_TRANSITION` (hai message) và quy tắc 90 ngày; **không** đổi tổng số operation.
- Modify: spec `2026-12-17-sprint3-o1-outbox-admin-design.md` nếu hành vi thực tế lệch (ví dụ ghi chú body-binding 400 trước 403).

- [ ] **Step 1:** Mở đúng phần liên quan trong `api-contract.md` (không đọc toàn bộ docs), cập nhật E65/E66 theo hành vi đã implement; đối chiếu từng field với DTO thật.
- [ ] **Step 2: Hồi quy backend** — `dotnet build backend/PetSpa.sln`; `dotnet test backend/PetSpa.sln` với `PETSPA_TEST_POSTGRES` hợp lệ do Tuấn cấp. Kỳ vọng: **0 fail**; báo số tổng (baseline 979) và số test mới. Nếu env vẫn sai (28P01) thì nêu rõ lệnh chưa chạy được, chạy được phần không cần DB và báo 365 fail baseline do môi trường — không tuyên bố pass.
- [ ] **Step 3: Hồi quy frontend** — `npm --prefix frontend test` (baseline 56 files/491 tests + mới) và `npm --prefix frontend run build`.
- [ ] **Step 4: Rà diff** — `git status`, `git diff --stat`; xác nhận không đổi file ngoài danh sách ownership, không secret, không file `.claude/`/`.agents/`/`.codex/` bị stage.
- [ ] **Step 5: UAT (cần Tuấn đồng ý trước; DB cục bộ test, không Neon, không SMTP thật, không dừng môi trường live đang chạy):**
  1. Dùng Demo Data Seeder tạo booking có email; trên DB cục bộ test ép 1 dòng outbox thành `DEAD` (qua script SQL chỉ chạy trên localhost).
  2. Đăng nhập admin có `SYSTEM_CONFIG` → `/admin/email-outbox`: thấy dòng DEAD, email đã mask, nút "Gửi lại".
  3. Bấm "Gửi lại" → xác nhận → dòng thành `PENDING`; với sender giả/Mailpit cục bộ thấy worker chuyển `SENT`; booking `emailDelivery` đổi `QUEUED → SENT`.
  4. Tạo thêm bản mới cùng booking (đổi dịch vụ) → dòng DEAD cũ mất nút; gọi API trực tiếp ⇒ 409.
  5. Gỡ `SYSTEM_CONFIG` của admin test → tải lại trang ⇒ thấy trạng thái "không có quyền".
  6. Đăng nhập STAFF thường ⇒ không có menu, vào thẳng URL bị chặn.
- [ ] **Step 6: Commit (chỉ khi được phép)** — `git add -- docs/design/api-contract.md [spec nếu đổi]`; message `[S3-O1] Document E65/E66 email outbox admin contract`. Không push/PR khi chưa được phép.

---

## Self-review (đã chạy)

- **Spec coverage:** AC-L1…L5 → T2; AC-R1…R6, R9 → T3; AC-R7, R8 → T4; AC-D1…D3 → T5; AC-F1…F4 → T6; AC-X1 → T5 Step 4 + T7 Step 2; PC-1…PC-8 và shared-files → mục File ownership + T7; O-Q1 → `ChoPhepGuiLai` (T2) + guard (T3).
- **Điểm lệch/lưu ý đã ghi trong plan:** (1) body sai bị `[ApiController]` model-binding trả 400 trước 403 — hành vi chung repo; AC-R1 chỉ kiểm 403 với body hợp lệ. (2) `choPhepGuiLai` gồm cả điều kiện tuổi ≤ 90 ngày để UI khớp E66 (spec định nghĩa chưa nhắc điều kiện này, nhưng O-Q1 mặc định đã duyệt ⇒ nhất quán). (3) `NotificationRegistrationTests` đổi 2→3 hosted service có chủ đích.
- **Type consistency:** `OutboxAdminResult<T>`, `EmailOutboxQuery`, `EmailOutboxItem`, `PageEmailOutboxItem`, `EmailOutboxRetryRequest`, `EmailAddressMasker.Mask`, `ListAsync`, `RetryAsync`, `PurgeAsync` dùng nhất quán giữa các task.
- **Giả định cần xác minh khi implement (không phải TBD về hành vi):** tên cột chính xác của `email_outbox` trong SQL xóa; cách `AppLayout.vue` điều kiện hóa mục menu; mẫu kiểm menu trong test hiện có.

---

## Bổ sung kế hoạch — sau re-review 2 (18/12/2026): O1-05, O1-06

Bổ sung vào kế hoạch hiện có; spec §14–§15 là nguồn quy tắc. TDD: viết test RED trước, rồi implementation.

### Task 8: O1-06 — `trangThai` chỉ nhận một tên trạng thái chính xác

**Files:** Modify `backend/src/PetSpa.Api/Services/Notification/EmailOutboxAdminService.cs` (so khớp `Enum.GetNames<EmailOutboxStatus>()` với `StringComparison.Ordinal` thay `Enum.TryParse`), `backend/src/PetSpa.Api/Controllers/Notification/AdminEmailOutboxController.cs` (đọc `Request.Query` trực tiếp, nối giá trị lặp bằng dấu phẩy); Test `AdminEmailOutboxListTests.cs`.

- [x] RED: theory số/danh sách/khoảng trắng/rỗng/chữ thường/không tồn tại ⇒ 400 `trangThai`; key lặp ⇒ 400; năm trạng thái hợp lệ lọc đúng; không truyền ⇒ trả tất cả.
- [x] GREEN: sửa service + controller; chạy lại các test trên.

### Task 9: O1-05 — chặn retry reminder không còn phù hợp

**Files:** Create `backend/src/PetSpa.Api/Services/Notification/ReminderRetryEligibility.cs` (public: `ReminderBookingFacts`, `IsRetryAllowed`, `RejectedMessage`); Modify `EmailOutboxAdminService.cs` (E65 projection LEFT JOIN một câu lệnh; E66 kiểm lại sau khóa); Test `AdminEmailOutboxReminderRetryTests.cs` (30 case: tương lai, đã qua, đúng giờ bắt đầu, các trạng thái đơn, đổi ca, khóa null/lạ, ma trận E65↔E66, thay đổi giữa GET/POST, không tiêu thụ requestId, replay, loại email khác, quy tắc cũ), `AdminEmailOutboxReminderRetryPostgresTests.cs` (hủy/dời ca khi retry đang chờ khóa đơn; retry giữ khóa chặn hủy; đếm lệnh SQL không đổi theo số dòng).

- [x] RED: test hành vi (15/30 fail trước khi nối).
- [x] GREEN: nối `ReminderRetryEligibility` vào E65/E66; 30/30 pass; 4/4 PostgreSQL pass.
- [x] Không đổi worker, schema, payload, errorCode, DTO; không thêm mã quyết định.

### Task 10: Frontend + contract + hồi quy

- [x] `AdminEmailOutbox.spec.js` +2 test: reminder `choPhepGuiLai=false` không có nút; 409 reminder hiện message server và tải lại danh sách (nút biến mất). View không cần đổi (đã xử lý `INVALID_TRANSITION` bằng cách hiển thị `error.message` và tải lại).
- [x] `api-contract.md` §3.4: `trangThai` chặt, `choPhepGuiLai` cho reminder, E66 bốn message 409.
- [ ] Hồi quy đầy đủ (xUnit toàn bộ, Vitest toàn bộ, build backend + frontend, `git diff --check`) — kết quả ghi trong báo cáo bàn giao.

## Bổ sung kế hoạch — QA Wave 3 (18/12/2026): UI/UX và EMAIL_OUTBOX_MANAGE

Spec: §16. Thực hiện inline theo TDD (RED → GREEN), không commit.

### Task 11: Route/menu `EMAIL_OUTBOX_MANAGE`

- [x] RED: `tests/unit/emailOutboxRoute.spec.js` viết lại (4 test, mock `canAccess` tối thiểu): meta route; user có capability vào được; ADMIN có `SYSTEM_CONFIG` nhưng không có capability bị chuyển hướng; menu chỉ hiện với capability. 3 fail.
- [x] GREEN: `router/index.js` + `AppLayout.vue` (chỉ mục Email outbox) đổi sang `EMAIL_OUTBOX_MANAGE`, tiêu đề "Hàng đợi email". `permissions.js` KHÔNG sửa (thuộc P1).

### Task 12: Viết lại `AdminEmailOutboxView.vue`

- [x] RED: `AdminEmailOutbox.spec.js` +12 test / chỉnh test cũ (không H1, hàng bảng, badge, validate ngày, 90/91 ngày, lỗi server, rỗng + Xóa lọc, loading, close label, forbidden text) — 12 fail.
- [x] GREEN: view mới (6 cột, thẻ dưới 768px, validate inline, hoàn nguyên bộ lọc khi server từ chối, loading giữ dòng cũ). 27/27 test view, 34/34 cùng route + service.

### Task 13: Xác minh trực quan và hồi quy

- [x] Trình duyệt thật 1440 / 1366 / 768 / 390: không overflow cấp trang (scrollWidth ≤ viewport), một H1, nút "Gửi lại" nằm trong khung nhìn; các trạng thái dữ liệu, lỗi bộ lọc, rỗng, hộp thoại gửi lại, phân trang, 403, lỗi tải.
- [ ] Hồi quy đầy đủ — kết quả ghi trong báo cáo bàn giao.

## Bổ sung kế hoạch — Demo 2 (19/12/2026): lý do không gửi lại

### Task 14: `lyDoKhongChoGuiLai` (spec §18)

- [x] Backend: `OutboxRetryBlockReason` + `ReminderRetryEligibility.BlockReason(...)`; E65 trả `LyDoKhongChoGuiLai` (một câu projection, `EXISTS` cho dòng mới hơn). Test: `AdminEmailOutboxReminderRetryTests` (`Reason_*`, `BlockReason_*`).
- [x] Frontend: cột Thao tác hiện lý do tiếng Việt cho dòng `DEAD` bị chặn; mã lạ → thông báo chung. Test `AdminEmailOutbox.spec.js` (RED trước: 9 test, rồi GREEN).
- [x] Contract §3.4 và spec §18 cập nhật. Không đổi schema, E66, phân quyền, retention.
