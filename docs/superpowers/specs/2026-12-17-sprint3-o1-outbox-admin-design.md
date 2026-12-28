# Sprint 3 — S3-O1 Email Outbox Admin (E65/E66 + retention) — Design

**Ngày:** 17/12/2026. **Owner:** TV1 (Tuấn). **Branch:** `feat/sprint3-o1-outbox-admin` (từ `origin/feat/sprint3-enterprise-readiness` @ bda02ac). **Trạng thái:** DRAFT — chờ review, chưa có plan, chưa có code.

Nguồn: [spec Sprint 3 M1](2026-12-03-sprint3-enterprise-readiness-design.md), [plan Sprint 3](../plans/2026-12-03-sprint3-enterprise-readiness-plan.md) (S3-O1), [api-contract](../../design/api-contract.md) (E65/E66 `planned`), [system-design](../../design/system-design.md) (`email_outbox`), quyết định D21.

Quy ước nhãn trong tài liệu: **[Đã chốt]** = người dùng quyết định trong phiên brainstorming 17/12; **[Đề xuất]** = lựa chọn kỹ thuật của spec này, chờ duyệt; **[Giả định]** = chưa xác nhận; **[Mở]** = open question.

---

## 1. Mục tiêu và bối cảnh

D21 đã có outbox + worker retry tự động (1/5/15/60 phút, lần thứ 5 lỗi ⇒ `DEAD`). Hiện `DEAD` chỉ hiện ở log `EmailOutboxDead` và cột `emailDelivery = FAILED` trên booking; không có cách xem hàng đợi hay gửi lại ngoài truy vấn DB. S3-O1 cho Admin:

1. Xem danh sách outbox (lọc, phân trang) để biết email nào chưa tới khách.
2. Gửi lại (retry) một email `DEAD` có kiểm soát, không gửi trùng, không đua với worker.
3. Tự dọn email đã gửi quá 90 ngày để bảng không phình.

**Người dùng:** Admin có quyền `SYSTEM_CONFIG`. **Giá trị:** nhân viên không phải truy vấn DB để xử lý email lỗi; khách không bị mất thông báo âm thầm.

### Non-goals / anti-goals
- Không retry `SENT`, `PENDING`, `SENDING`, `FAILED` **[Đã chốt: chỉ `DEAD`]**. `FAILED` đang được worker tự retry.
- Không xem nội dung email, `payload`, mã tracking, không sửa người nhận/nội dung, không retry hàng loạt, không export, không xóa tay `DEAD`.
- Không đổi thuật toán worker/backoff, không đổi `IEmailOutbox`, không thay đổi OTP (S3-O2) hay permissions (S3-P1).
- Không đổi schema, không migration, không dependency mới **[Đề xuất: Hướng A]**.
- Anti-goal: bất kỳ thiết kế nào làm lộ PII/OTP/token ra API admin hoặc log; hoặc cho phép gửi trùng email do bấm lặp/đua với worker.

## 2. Hiện trạng (đã khảo sát trong code, không phải đề xuất)

| Thành phần | Thực tế |
|---|---|
| `EmailOutbox` | Entity + `EmailOutboxConfiguration` (`email_outbox`): `loai, don_dat_lich_id?, nguoi_nhan, payload jsonb, dedupe_key?, trang_thai, so_lan_thu, gui_luc_som_nhat, khoa_den?, loi_cuoi?, sent_at?, created_at`. |
| Index | `ix_email_outbox_dedupe_key` (unique, partial), `(trang_thai, gui_luc_som_nhat)`, `(don_dat_lich_id, id)`, `ix_email_outbox_services_changed_pending` (unique partial: `SERVICES_CHANGED` + `PENDING`). **Không** có index theo `sent_at`/`created_at`. |
| `EmailOutboxWorker` | 15s/chu kỳ; claim `PENDING`/`FAILED` (đến hạn) và `SENDING` hết lease bằng `FOR UPDATE SKIP LOCKED`; gửi ngoài transaction; `FinalizeAsync` khóa **booking trước, outbox sau**, chỉ ghi nếu `TrangThai == SENDING` và `KhoaDen` khớp lease; cập nhật `don_dat_lich.email_delivery` chỉ khi `NOT EXISTS` bản outbox `id` lớn hơn cùng booking (R1.4). `DEAD` **không bao giờ** bị claim. |
| `loi_cuoi` | Luôn là `"DELIVERY_FAILED"` (không có mã SMTP chi tiết). |
| Dedupe | `dedupe_key` unique; `SERVICES_CHANGED` dồn bằng partial unique index. |
| `ReminderScheduler` | Enqueue `REMINDER_24H` mỗi 15 phút qua `IEmailOutbox`. |
| Quyền Admin | `SYSTEM_CONFIG` kiểm bằng `NhanVien.IsActive` + `NhanVienQuyenNhanVienItems`, mẫu ở `CapacityAdminService.FindActorAsync`. Controller admin dùng `[Authorize]` + service tự kiểm quyền (`AdminCapacityController`). |
| Idempotency/audit | `AuditLog` (`ActorId, HanhDong, RequestId, Fingerprint, KetQua`) + `pg_advisory_xact_lock` theo requestId (mẫu `CapacityAdminService`). |
| Frontend | Admin views ở `frontend/src/views/admin/*`, service ở `frontend/src/services/api/*Service.js` dùng `httpClient`, `ensureRequestId`; route trong `router/index.js` với `meta.capability`; menu trong `AppLayout.vue`; capability UI `SYSTEM_MANAGE` ánh xạ `SYSTEM_CONFIG`. |

### Điểm khác biệt spec ↔ code ↔ tài liệu (cần bạn biết)
1. **OTP không đi qua outbox.** Spec/plan M1 và S3-O2 nói OTP "gửi qua outbox", nhưng nhánh O2 (chưa merge) gửi OTP trực tiếp bằng `IEmailSender.SendOtpAsync`, không đụng file outbox nào. Hệ quả: outbox không chứa OTP. O1 vẫn thiết kế **không bao giờ** trả `payload`/nội dung/mã tracking để không phụ thuộc điểm này; nếu O2 đổi sang outbox sau này, API admin vẫn an toàn. → **[Mở O-Q3]** nhờ TV2 xác nhận.
2. **`loi_cuoi`:** spec M1 mô tả "mã/thông điệp lỗi rút gọn"; code chỉ ghi `DELIVERY_FAILED`. O1 hiển thị đúng giá trị này, không thêm mã lỗi mới (cần đổi worker/schema nếu muốn).
3. **E65/E66** chỉ là đề xuất trong contract ("method/path/quyền/DTO chưa chốt, Wave 3"). Toàn bộ mục 4 là **[Đề xuất]** cần duyệt trước khi sửa contract.
4. **"Mail outbox" mock có sẵn:** `AdminSettingsView.vue` có nút "Tải thư mô phỏng" gọi `staffService.getMailOutbox` (mock, chỉ dữ liệu giả của tracking code). Nó **không liên quan** `email_outbox` thật. O1 không sửa, không dùng, không sửa `staffService.js`; màn mới là view và service riêng. (Spec P1 mục 11 ghi `getMailOutbox` là "của O1" — chưa chính xác; đề nghị P1 chỉ cần tránh sửa file này như đã định.)
5. **Baseline backend:** 979 test, nhưng 365 test PostgreSQL không chạy được trên máy này vì `PETSPA_TEST_POSTGRES` hiện không đăng nhập được (lỗi môi trường, `28P01`). Frontend 491/491 pass. Cần connection string hợp lệ (loopback) trước khi verification.

## 3. Quyết định đã chốt (17/12/2026)

| # | Quyết định | Lý do ngắn |
|---|---|---|
| Q1 | Admin **chỉ retry `DEAD`** | `FAILED` đang được worker tự retry ⇒ bấm tay gây gửi trùng/đua; `SENT` ⇒ spam khách. |
| Q2 | Retry `DEAD` bị **409** nếu cùng booking có bản outbox `id` lớn hơn | Tránh gửi thư lỗi thời/sai thứ tự; khớp R1.4 (chỉ bản mới nhất quyết định `emailDelivery`) và bảo vệ partial unique index `SERVICES_CHANGED`. `TRACKING_RESEND` (không gắn booking) thì retry bình thường. |
| Q3 | Retention chỉ xóa **`SENT` cũ hơn 90 ngày** (theo `sent_at`) | `DEAD` là bằng chứng khách chưa nhận thông báo; `PENDING/SENDING/FAILED` còn đang xử lý. |
| Q4 | **Hướng A**: không đổi schema; service + controller + retention service riêng; audit qua `audit_log` | Ít conflict với N2/N3/O2, đủ trong 1,5 ngày. Loại Hướng B (thêm cột — cần Schema Amendment 2 approval) và Hướng C (nhét vào worker/`IEmailOutbox`). |

## 4. API (E65/E66) — [Đề xuất], cần duyệt trước khi sửa contract

Cả hai: quyền `SYSTEM_CONFIG`. Thứ tự kiểm tra, dừng ở lỗi đầu tiên: (1) JWT thiếu/không hợp lệ ⇒ 401 `UNAUTHENTICATED`; (2) actor không active hoặc thiếu `SYSTEM_CONFIG` ⇒ 403 `FORBIDDEN` (kể cả query/body sai); (3) validate ⇒ 400 `VALIDATION_FAILED`/`INVALID_DATE_RANGE`, `errors.field` đúng tên field; (4) tồn tại ⇒ 404 `NOT_FOUND`; (5) state ⇒ 409.

### E65 — `GET /api/admin/email-outbox`
`EmailOutboxQuery` (tất cả optional; field lạ ⇒ 400):

| Field | Quy tắc |
|---|---|
| `trangThai?` | `PENDING/SENDING/SENT/FAILED/DEAD` |
| `loai?` | một trong 8 `loai` hiện có (`BOOKING_CREATED`, `BOOKING_CONFIRMED`, `BOOKING_RESCHEDULED`, `BOOKING_CANCELLED`, `SERVICES_CHANGED`, `REMINDER_24H`, `REFUND_CONFIRMED`, `TRACKING_RESEND`) |
| `maDon?` | id>0; lọc theo booking (tiện hỗ trợ khi khách báo chưa nhận mail) |
| `tuNgay?`, `denNgay?` | `yyyy-MM-dd`, lọc theo `created_at` theo ngày Asia/Ho_Chi_Minh; **phải đủ cả hai hoặc không có**; 1–90 ngày bao gồm hai đầu, đảo/vượt ⇒ 400 `INVALID_DATE_RANGE` (tiền lệ 90 ngày của contract) |
| `page?` | int ≥ 1, mặc định 1 |
| `size?` | int 1..100, mặc định 20 |

Response `200` `PageEmailOutboxItem = {items:EmailOutboxItem[], trang, kichThuocTrang, tongSo}`. Lọc trước khi đếm/phân trang; sắp xếp `created_at` giảm dần, `id` giảm dần (ổn định).

`EmailOutboxItem`:

| Field | Mô tả |
|---|---|
| `id` | int |
| `loai` | text |
| `maDon` | id hoặc null (`TRACKING_RESEND`) |
| `nguoiNhan` | email **đã mask** server-side, ví dụ `n***@g***.com`; không hợp lệ ⇒ `***` |
| `trangThai` | enum 5 giá trị |
| `soLanThu` | int ≥ 0 |
| `guiLucSomNhat` | instant |
| `loiCuoi` | text hoặc null (hiện chỉ `DELIVERY_FAILED`) |
| `sentAt` | instant hoặc null |
| `createdAt` | instant |
| `choPhepGuiLai` | bool, server tính: `trangThai = DEAD` **và** không có bản outbox mới hơn cùng booking. UI chỉ dùng để hiện/ẩn nút; server vẫn kiểm lại ở E66. |
| `lyDoKhongChoGuiLai` | string? — mã lý do dòng `DEAD` bị chặn (xem §18); `null` khi được gửi lại hoặc dòng không phải `DEAD`. |

**Không** trả: `payload`, `dedupe_key`, `khoa_den`, tracking code, nội dung/subject email, email gốc.

### E66 — `POST /api/admin/email-outbox/{id}/retry`
Body `EmailOutboxRetry = {requestId:uuid}`; `{id}` int>0. Thành công `200` trả `EmailOutboxItem` sau retry (`trangThai = PENDING`, `soLanThu = 0`, `choPhepGuiLai = false`).

| Tình huống | Kết quả |
|---|---|
| `id ≤ 0`, thiếu/sai `requestId`, body có field lạ | 400 `VALIDATION_FAILED` |
| Không có bản outbox | 404 `NOT_FOUND` |
| Cùng `requestId` + cùng `id`, đã thực hiện | 200 trả lại kết quả đã ghi (replay), không ghi thêm, không audit thêm |
| Cùng `requestId` nhưng khác `id`/dữ liệu | 409 `IDEMPOTENCY_CONFLICT` |
| `trangThai ≠ DEAD` (kể cả đã `PENDING` do retry trước đó với `requestId` khác) | 409 `INVALID_TRANSITION` |
| Có bản outbox `id` lớn hơn cùng booking | 409 `INVALID_TRANSITION` với message riêng ("đã có email mới hơn") **[Đề xuất: không thêm errorCode mới]** |
| **[Mở O-Q1]** bản `DEAD` quá cũ (xem 6.3) | 409 `INVALID_TRANSITION` |

**Hiệu ứng thành công** (một transaction, thứ tự khóa **booking → outbox** như `FinalizeAsync`):
1. Kiểm quyền + tìm replay theo `(actorId, "EMAIL_OUTBOX_RETRY", requestId)`; `pg_advisory_xact_lock` theo requestId.
2. Nếu có `don_dat_lich_id`: `SELECT … FOR UPDATE` booking; sau đó `SELECT … FOR UPDATE` dòng outbox.
3. Kiểm `DEAD` và `NOT EXISTS` bản có `id` lớn hơn cùng booking.
4. Cập nhật: `trang_thai = PENDING`, `so_lan_thu = 0`, `gui_luc_som_nhat = now`, `khoa_den = null`, `loi_cuoi = null`. **[Đề xuất]** reset `so_lan_thu` để có đủ 5 lần thử với backoff (giữ 5 thì lần lỗi kế tiếp lại `DEAD` ngay).
5. Nếu có booking (và theo bước 3 đây là bản mới nhất): `email_delivery = QUEUED`, `email_attempt_at = now` (đúng R1.4: `FAILED → QUEUED`).
6. Ghi `audit_log` (`HanhDong = EMAIL_OUTBOX_RETRY`, `LoaiDoiTuong = EMAIL_OUTBOX`, `DoiTuongId = id`, fingerprint, kết quả). Commit.

Retry **không gọi SMTP**; worker nhặt bản `PENDING` ở chu kỳ kế tiếp (≤15s). Nội dung được render lúc gửi từ dữ liệu hiện tại (trừ `BOOKING_RESCHEDULED` dùng lịch lưu trong payload).

### Tương tranh
- Worker không claim `DEAD`, nên retry không đua với worker ở thời điểm bấm. Sau khi chuyển `PENDING`, worker xử lý như mọi bản `PENDING`.
- Hai admin bấm đồng thời: dòng outbox bị `FOR UPDATE`; người sau thấy `PENDING` ⇒ 409 `INVALID_TRANSITION` (hoặc replay nếu cùng `requestId`).
- Retry đua với enqueue bản mới cùng booking: cả hai khóa booking trước ⇒ tuần tự hóa; nếu bản mới vào trước ⇒ 409, nếu retry vào trước ⇒ bản mới vào sau vẫn hợp lệ (id lớn hơn là bản mới nhất theo R1.4).

## 5. Retention (> 90 ngày)

- **[Đã chốt]** Chỉ xóa `trang_thai = 'SENT'` và `sent_at < now − 90 ngày`. Không bao giờ xóa `PENDING/SENDING/FAILED/DEAD`.
- **[Đề xuất]** `EmailOutboxRetentionService : BackgroundService` đăng ký trong `AddNotificationOutbox`; chạy 1 lần/ngày (và một lần sau khi khởi động, có độ trễ); xóa theo lô nhỏ (`DELETE … WHERE id IN (SELECT id … ORDER BY id LIMIT 500)`) lặp đến hết hoặc hết ngân sách thời gian; dùng `TimeProvider`; cờ `EmailOutbox:RetentionEnabled` (mặc định bật; tắt trong `Testing` như `WorkerEnabled`); chỉ log số dòng đã xóa (`EmailOutboxRetentionCompleted Deleted: n`), không log dữ liệu dòng.
- **An toàn dữ liệu:** `emailDelivery` nằm trên booking nên không đổi; không còn FK trỏ vào `email_outbox`; xóa `SENT` giải phóng `dedupe_key`, nhưng các cửa sổ chống trùng thực tế (nhắc 24h, idempotency `requestId`) đều ≪ 90 ngày. Quét theo `(trang_thai, …)`; không có index `sent_at` — chấp nhận ở quy mô ~50 booking/ngày **[Giả định]** (nếu cần, thêm index là schema amendment riêng, ngoài phạm vi).
- **Tác dụng phụ cần biết:** vì `SENT` mới hơn bị xóa, một bản `DEAD` rất cũ có thể "trở thành mới nhất" và qua được guard Q2 → xem **[Mở O-Q1]**.

## 6. Bảo mật, PII, lỗi

### 6.1 PII/bí mật
`nguoiNhan` luôn mask; không trả payload/nội dung/tracking code/OTP/token; log chỉ chứa `OutboxId`, `ActorId`, loại lỗi (theo mẫu worker: không log exception message). `loiCuoi` chỉ là mã cố định.

### 6.2 Authorization — quy tắc chung với S3-P1 (đã đối chiếu 17/12)
Đã đọc spec S3-P1 (`2026-12-17-sprint3-p1-permissions-design.md` trong worktree `s3-p1-permissions`; U01–U12, mục 9, mục 11; trạng thái "ready for review", chưa duyệt) và đối chiếu với code `SYSTEM_CONFIG` hiện có. Quy tắc **[Đề xuất — chờ bạn chốt]**:

| # | Quy tắc chung | Cơ sở |
|---|---|---|
| PC-1 | Quyền E65/E66 = `SYSTEM_CONFIG`, tên và mã giữ nguyên. O1 **không** thêm permission mới, không seed, không sửa catalog `Quyen`. | P1 mục 7 ("không seed permission mới cho O1"); `DbInitializer` đã có `SYSTEM_CONFIG`. |
| PC-2 | Kiểm trên server, đọc từ DB mỗi request: **active + có dòng grant `SYSTEM_CONFIG` tường minh**. Không tin claim role trong JWT. Admin thiếu grant ⇒ 403. **Không** thêm điều kiện `role = ADMIN` riêng cho O1. | Cùng mẫu `CapacityAdminService.FindActorAsync` và `CatalogService.FindActorAsync` (E30/E34…); P1 U08 giữ nguyên ADMIN override hiện có, không đổi policy toàn hệ thống. |
| PC-3 | `SYSTEM_CONFIG` thuộc nhóm 8 grant "chỉ ADMIN" của P1 (U07): sau P1, E53 không cho cấp cho STAFF ⇒ trên thực tế chỉ ADMIN giữ quyền này. Grant STAFF cũ (legacy) nếu còn vẫn được các endpoint họ `SYSTEM_CONFIG` chấp nhận (test hiện có `AdminCatalogEndpointTests` dùng STAFF có `SYSTEM_CONFIG`); P1 xử lý dữ liệu legacy riêng (P1 mục 12.4). | P1 U07 + mục 12; tránh O1 lệch hành vi so với Catalog/Capacity. |
| PC-4 | Thu hồi `SYSTEM_CONFIG` qua P1 có hiệu lực ở request kế tiếp: O1 đọc DB mỗi request nên không cần thay đổi; JWT cũ không giữ được quyền. | P1 R03, AC11. |
| PC-5 | **(Được thay bởi §16 — QA-W3-07.)** Frontend O1 dùng capability sẵn có `SYSTEM_MANAGE` (→ `SYSTEM_CONFIG`) cho route và menu, **không** tạo capability mới. P1 cam kết không đổi ánh xạ `SYSTEM_MANAGE → SYSTEM_CONFIG`. | `permissions.js`; P1 mục 8 chỉ thêm capability riêng cho quản lý quyền. |
| PC-6 | `canAccess` hiện cho **ADMIN bypass** capability `SYSTEM_MANAGE` ở UI, trong khi backend đòi grant tường minh ⇒ Admin bị thu `SYSTEM_CONFIG` vẫn thấy menu rồi nhận 403. O1 xử lý ở màn hình: 403 ⇒ trạng thái "Bạn không có quyền xem/gửi lại email outbox", không hiện lỗi chung, không retry tự động. Việc siết bypass là phạm vi P1 (`auth/me` + `permissions.js`); O1 không sửa. | `permissions.js` dòng 71–74; P1 mục 8. |
| PC-7 | Thứ tự lỗi giữ 401 → 403 → 400 → 404 → 409; P1 dùng cùng thứ tự (+412/428 chỉ cho E53/E60, vì O1 không dùng ETag; chống ghi trùng bằng `requestId` + khóa dòng). | P1 mục 5.3. |
| PC-8 | Error code mới 412/428 và read routes của P1, E65/E66 của O1 cùng sửa `api-contract.md`: mỗi bên chỉ sửa phần của mình, TV1 điều phối thứ tự merge và là người duy nhất cập nhật tổng số operation. | P1 mục 11. |

**[Đã chốt 17/12 — PC-2/PC-3]**: E65/E66 kiểm "active + grant `SYSTEM_CONFIG` tường minh, không kiểm role", đồng bộ với Catalog/Capacity. Nếu sau này muốn siết thành "ADMIN + grant" thì siết cả họ `SYSTEM_CONFIG` trong một task riêng, không để E65/E66 lệch với endpoint anh em. PC-1, PC-4…PC-8 vẫn là đề xuất chờ duyệt cùng toàn bộ spec.

### 6.3 Open question về "bản DEAD quá cũ"
Sau retention, một `DEAD` 100 ngày tuổi có thể retry được (bản mới hơn đã bị xóa) và gửi email lỗi thời. **[Đề xuất]** E66 từ chối `DEAD` có `created_at` cũ hơn 90 ngày (409 `INVALID_TRANSITION`). Chờ bạn xác nhận (O-Q1).

## 7. Frontend [Đề xuất]

- Route `/admin/email-outbox`, `meta.capability = "EMAIL_OUTBOX_MANAGE"` (thay `SYSTEM_MANAGE` từ §16), title "Hàng đợi email"; một mục menu trong nhóm Hệ thống/Quản trị của `AppLayout.vue`.
- `AdminEmailOutboxView.vue` (PrimeVue 4 DataTable + Tailwind) và `services/api/emailOutboxService.js` (`list`, `retry` dùng `ensureRequestId`).
- Bộ lọc: trạng thái, loại, mã đơn, khoảng ngày; phân trang server-side; lọc ⇒ về trang 1.
- Cột: ID, loại, người nhận (đã mask), mã đơn, trạng thái (tag **có chữ**, không chỉ màu), số lần thử, tạo lúc, gửi sớm nhất, lỗi; cột thao tác với nút **Gửi lại** chỉ khi `choPhepGuiLai`.
- **Gửi lại:** hộp xác nhận nêu rõ "gửi lại email {loại} cho {email đã mask}"; trong lúc gọi API nút bị khóa; thành công ⇒ toast + refresh dòng; 409 ⇒ thông báo "đã có email mới hơn / đã được gửi lại" rồi refresh; 403 ⇒ thông báo thiếu quyền.
- Trạng thái: loading (skeleton), rỗng (có/không có bộ lọc), lỗi tải (nút thử lại).
- Accessibility: bảng có caption, nhãn cho mọi control lọc, dialog trả focus về nút gọi, kết quả thao tác qua vùng `aria-live`, thao tác hoàn toàn bằng bàn phím.

## 8. Acceptance Criteria (kiểm thử được)

**E65**
- AC-L1 Không token ⇒ 401 `UNAUTHENTICATED`; actor inactive, hoặc **bất kỳ role nào (kể cả ADMIN) không có grant `SYSTEM_CONFIG` trong DB** ⇒ 403 `FORBIDDEN`, kể cả query sai. Thu hồi grant giữa hai request với cùng JWT ⇒ request sau 403 (PC-4). Actor có grant `SYSTEM_CONFIG` (theo PC-2/PC-3) ⇒ 200.
- AC-L2 Mặc định trả `page=1,size=20`, sort `created_at desc, id desc`; `tongSo` đúng sau lọc.
- AC-L3 Lọc `trangThai`, `loai`, `maDon`, khoảng ngày (giờ VN) đúng và kết hợp được; `tuNgay` không kèm `denNgay`, đảo ngày, >90 ngày ⇒ 400; `size=101`, `page=0`, `trangThai=XYZ`, field lạ ⇒ 400 với `errors.field` đúng.
- AC-L4 Response **không** chứa `payload`, `dedupeKey`, `khoaDen`, email gốc, tracking code; `nguoiNhan` đúng quy tắc mask; test kiểm tra chuỗi JSON thô không chứa email đầy đủ/tracking code.
- AC-L5 `choPhepGuiLai = true` ⇔ `DEAD` và không có bản mới hơn cùng booking.

**E66**
- AC-R1 401/403 như AC-L1; `requestId` thiếu/không phải uuid ⇒ 400; `id` không tồn tại ⇒ 404.
- AC-R2 `DEAD` mới nhất ⇒ 200: `PENDING`, `so_lan_thu=0`, `gui_luc_som_nhat≈now`, `khoa_den/loi_cuoi=null`; `email_delivery` booking `FAILED→QUEUED`; có đúng 1 `audit_log` `EMAIL_OUTBOX_RETRY`; **không** gọi SMTP trong request.
- AC-R3 Bản `PENDING/SENDING/SENT/FAILED` ⇒ 409 `INVALID_TRANSITION`, không đổi dữ liệu, không audit.
- AC-R4 `DEAD` có bản `id` lớn hơn cùng booking (mọi trạng thái, gồm `SERVICES_CHANGED` `PENDING`) ⇒ 409, không đổi dữ liệu, không vi phạm unique index.
- AC-R5 `TRACKING_RESEND` `DEAD` (booking null) ⇒ 200, không đụng booking.
- AC-R6 Replay cùng `requestId`+`id` ⇒ 200 cùng kết quả, không audit/ghi thêm; cùng `requestId` khác `id` ⇒ 409 `IDEMPOTENCY_CONFLICT`.
- AC-R7 (PostgreSQL) hai request đồng thời khác `requestId` trên cùng bản `DEAD` ⇒ đúng 1 thành công, 1 là 409; không deadlock với worker `FinalizeAsync`/enqueue đồng thời (thứ tự khóa booking → outbox).
- AC-R8 (PostgreSQL) sau retry, `EmailOutboxWorker.ProcessBatchAsync` gửi đúng 1 lần và đưa về `SENT`, `emailDelivery=SENT`; nếu lại lỗi, đi theo backoff từ lần 1 (đủ 5 lần trước khi `DEAD`).
- AC-R9 **[O-Q1]** `DEAD` cũ hơn 90 ngày ⇒ 409.

**Retention**
- AC-D1 Chỉ xóa `SENT` có `sent_at` < 90 ngày trước; bản đúng 90 ngày/mới hơn được giữ (kiểm biên); `DEAD/FAILED/PENDING/SENDING` cũ đến mấy cũng giữ.
- AC-D2 Xóa theo lô, chạy lặp không lỗi, không ảnh hưởng `email_delivery` của booking; log chỉ có số lượng.
- AC-D3 Không chạy khi `EmailOutbox:RetentionEnabled=false`/môi trường `Testing`; hàm xóa gọi trực tiếp được để test với `TimeProvider` giả.

**Frontend**
- AC-F1 Route/menu chỉ hiện với capability `EMAIL_OUTBOX_MANAGE` (§16); STAFF bị chặn.
- AC-F2 Hiển thị loading, rỗng, lỗi tải (thử lại), danh sách mask; lọc/phân trang gọi đúng query.
- AC-F3 Nút **Gửi lại** chỉ ở dòng `choPhepGuiLai`; có xác nhận; gửi `requestId` ổn định khi bấm lặp; 200/409/403 hiển thị đúng thông báo và refresh.
- AC-F4 (PC-6) Admin có menu nhưng backend trả 403 (thiếu grant) ⇒ màn hình hiện trạng thái "không có quyền", không hiện bảng cũ, không tự retry.

**Hồi quy**
- AC-X1 Toàn bộ test N1/N2/N3 hiện có vẫn pass (không đổi worker/enqueue/renderer).

## 9. Approaches đã cân nhắc

| Hướng | Nội dung | Kết luận |
|---|---|---|
| **A** | Service + controller + retention service riêng, dùng `audit_log`, không đổi schema | **Chọn [Đã chốt]** |
| B | Thêm cột (người retry, thời điểm retry, mã lỗi chi tiết) | Loại: cần Schema Amendment (2 approval TV2+TV3) + migration; `audit_log` đã ghi actor; mã lỗi chi tiết tăng rủi ro lộ thông tin |
| C | Đặt retry trong `EmailOutboxWorker`/mở rộng `IEmailOutbox` | Loại: dính vào lõi N1 mà N2/N3/O2 đang dùng ⇒ rủi ro conflict |

## 10. File ownership và điểm phối hợp (dự kiến, chốt trong plan)

**O1 sở hữu (mới):**
`backend/src/PetSpa.Core/DTOs/Notification/EmailOutboxAdminDto.cs`; `backend/src/PetSpa.Api/Services/Notification/EmailOutboxAdminService.cs`, `EmailOutboxRetentionService.cs`; `backend/src/PetSpa.Api/Controllers/Notification/AdminEmailOutboxController.cs`; tests trong `backend/tests/PetSpa.Tests/Notification/`; `frontend/src/views/admin/AdminEmailOutboxView.vue`, `frontend/src/services/api/emailOutboxService.js`, tests Vitest tương ứng.

**Sửa file hiện có nhỏ (nguy cơ conflict thấp):** `Extensions/NotificationExtensions.cs` (đăng ký service; file thuộc N1 đã merge).

**Shared files cần phối hợp với P1/TV2/TV1** — chỉ sửa đúng vài dòng và báo trước:
| File | Việc của O1 | Rủi ro |
|---|---|---|
| `docs/design/api-contract.md` | Chốt E65/E66 (registry + DTO), đổi `planned` → implemented khi xong | Cao: nhiều task cùng sửa; **không** sửa tổng số operation — TV1 cập nhật bằng commit riêng sau mỗi đợt merge |
| `frontend/src/router/index.js` | +1 route (khối `/admin`, gần `services`/`slots`) | Thấp–trung bình: P1 chỉ đổi `meta` của route `staff` (dòng ~115) — khác dòng nhưng cùng khối |
| `frontend/src/layouts/AppLayout.vue` | +1 mục menu | Thấp–trung bình: P1 đổi điều kiện hiển thị mục "Quản lý nhân viên" |
| `frontend/src/utils/permissions.js` | **Không sửa** (đã có `SYSTEM_MANAGE`→`SYSTEM_CONFIG`) | **P1 sở hữu** file này; điều kiện: giữ ánh xạ `SYSTEM_MANAGE→SYSTEM_CONFIG` (PC-5) |
| `frontend/src/stores/auth.js`, `App.vue`, `services/api/httpClient` interceptor | **Không sửa** | P1 sở hữu (`auth/me`, refresh sau 403); O1 hưởng lợi |
| `Program.cs`, `DbInitializer.cs`, `PetSpaDbContext.cs`, migrations | **Không sửa** | — |

Không đụng: `OtpService`, `TrackingService`, `SmtpEmailSender`/`IEmailSender` (O2).

## 11. Kiểm thử và xác minh

- xUnit `WebApplicationFactory<Program>`: E65/E66 authz, validation, DTO, mask, không lộ dữ liệu.
- PostgreSQL integration (`PostgresTestDatabase`, DB tạm trên loopback): concurrency retry, lock order với worker/enqueue, worker sau retry, retention theo biên thời gian và theo lô, guard Q2 với `SERVICES_CHANGED`.
- Vitest: service (`requestId` ổn định), view (loading/rỗng/lỗi/lọc/phân trang/xác nhận/409), route/menu theo capability.
- Lệnh: `dotnet test backend/PetSpa.sln`, `npm --prefix frontend test`, `npm --prefix frontend run build`, backend build. Baseline: frontend 491; backend 979 (cần `PETSPA_TEST_POSTGRES` hợp lệ để chạy đủ).
- UAT với Demo Data Seeder: tạo booking có email, ép bản outbox thành `DEAD` trên DB cục bộ test, thao tác retry trong UI (kịch bản chi tiết trong plan). Không gửi email thật; SMTP dùng sender giả.

## 12. Câu hỏi mở và giả định

| Mã | Nội dung | Mặc định nếu không trả lời |
|---|---|---|
| **O-Q1** | Có chặn retry `DEAD` cũ hơn 90 ngày (do retention làm mất bản mới hơn)? | Có, 409 `INVALID_TRANSITION` |
| **O-Q2** | Có cần guard ngữ cảnh thêm (vd `REMINDER_24H` đã quá giờ hẹn, booking đã hủy mà bản `DEAD` không phải `BOOKING_CANCELLED`)? | Không thêm ở v1 (chỉ guard "có bản mới hơn"); ghi vào risks |
| **O-Q3** | TV2 xác nhận O2 gửi OTP trực tiếp, không qua outbox | Giả định đúng; API admin không lộ payload dù thế nào |
| **O-Q4** | Thêm `errorCode` riêng (vd `EMAIL_SUPERSEDED`) cho 409 "có email mới hơn"? | Không; dùng `INVALID_TRANSITION` + message |
| **O-Q5** | ~~PC-2/PC-3: grant tường minh hay ADMIN + grant~~ — **ĐÃ ĐÓNG 17/12: grant `SYSTEM_CONFIG` tường minh, không kiểm role** | — |
| **G1** | `SYSTEM_CONFIG` giữ nguyên tên/mã/ý nghĩa sau S3-P1 (P1 mục 7 cam kết) | — |
| **G2** | Quy mô bảng nhỏ ⇒ không cần index `sent_at`/`created_at` | — |
| **G3** | Lọc `maDon` được chấp nhận trong scope (cho phép hỗ trợ khách) | Giữ; bỏ nếu bạn muốn tối thiểu |

## 13. Rủi ro

| Rủi ro | Tác động | Giảm thiểu |
|---|---|---|
| Gửi lại thư lỗi thời | Khách nhận thông tin cũ | Guard Q2 + O-Q1/O-Q2 |
| Deadlock với worker/enqueue | Request lỗi, kẹt | Thứ tự khóa booking → outbox; test PostgreSQL đồng thời |
| Lộ PII qua API/log | Vi phạm riêng tư | Mask server, không trả payload, test chuỗi JSON thô, log chỉ id |
| Xóa nhầm dữ liệu | Mất bằng chứng | Chỉ `SENT` + `sent_at`, test biên, theo lô, cờ tắt |
| Conflict `api-contract.md`/router/menu với P1/O2 | Mất thời gian merge | Sửa tối thiểu, báo trước, TV1 điều phối thứ tự merge |
| Baseline backend chưa chạy đủ | Che hồi quy | Yêu cầu `PETSPA_TEST_POSTGRES` hợp lệ trước verification |

## 14. Bổ sung sau re-review 2 (18/12/2026) — O1-05, O1-06

Bổ sung, không thay đổi các quyết định D-A…D-D, PC-2/PC-3, O-Q1…O-Q4. **Không thêm mã quyết định mới, không đổi schema/payload/errorCode.**

### 14.1 O1-05 — chặn gửi lại `REMINDER_24H` không còn phù hợp (Tech Lead duyệt phương án B)

Một dòng `REMINDER_24H` ở `DEAD` chỉ được gửi lại khi **cả ba** điều kiện đúng tại thời điểm xét:

1. Lịch hẹn còn ở tương lai: `don_dat_lich.bat_dau_du_kien > now` (so sánh chặt; đúng bằng thời điểm bắt đầu ⇒ không còn phù hợp). Không có giới hạn thời gian nào khác.
2. Đơn ở trạng thái được nhận nhắc lịch theo S3-N3: `CONFIRMED` (scheduler chỉ chọn `CONFIRMED`; `PENDING`, `IN_PROGRESS`, `COMPLETED`, `CANCELLED` không đủ điều kiện).
3. Nhắc lịch còn tương ứng với lịch hiện tại: `dedupeKey == "REMINDER_24H:{maDon}:{khungGio.ngay:yyyy-MM-dd}:{khungGio.caLamViecId}"` (đúng định dạng S3-N2 dùng khi enqueue). Đổi lịch sang ngày/ca khác làm khóa lệch ⇒ nhắc cũ bị coi là stale. `dedupeKey` null/rỗng, hoặc dòng không gắn đơn ⇒ không đủ điều kiện (từ chối an toàn).

Các loại email khác giữ nguyên quy tắc cũ (DEAD + ≤90 ngày + không có dòng mới hơn).

- **E65:** `choPhepGuiLai = (điều kiện cũ) && ReminderRetryEligibility.IsRetryAllowed(...)`. Dữ kiện đơn lấy bằng một LEFT JOIN trong cùng câu truy vấn projection (không N+1; số câu lệnh SQL không đổi theo số dòng — có test đếm lệnh). Không trả thêm field nào ra API; `dedupeKey` và dữ kiện đơn chỉ dùng trong server.
- **E66:** sau ba kiểm tra cũ (không phải DEAD / có dòng mới hơn / >90 ngày) và **trước** khi đổi trạng thái, kiểm lại cùng quy tắc với dữ liệu đơn đọc **sau khi đã khóa** dòng đơn rồi dòng outbox. Từ chối ⇒ 409 `INVALID_TRANSITION`, message "Không thể gửi lại email nhắc lịch vì lịch hẹn đã qua hoặc không còn phù hợp."; transaction rollback: dòng vẫn `DEAD`, `soLanThu`/`loiCuoi` giữ nguyên, `emailDelivery` của đơn không đổi, không audit thành công, `requestId` không bị tiêu thụ. Replay `requestId` đã thành công vẫn ⇒200 "Yêu cầu đã được thực hiện." (idempotency kiểm trước quy tắc nghiệp vụ, đúng hành vi đã duyệt).
- **Implementation:** `ReminderRetryEligibility` (public static, thuần, dễ test với đồng hồ giả) dùng chung cho E65 và E66 để hai nơi không thể lệch nhau.

### 14.2 Tương tranh và khoảng trống với worker

- **Retry vs. đổi/hủy/dời lịch:** mọi thao tác sửa đơn đã khóa dòng `don_dat_lich` (`FOR UPDATE`). E66 khóa đơn trước, outbox sau (cùng thứ tự với scheduler/enqueue ⇒ không deadlock). Nếu đơn đang bị giao dịch khác giữ khóa, E66 chờ rồi đọc trạng thái đã commit ⇒ từ chối đúng nếu đơn vừa bị hủy/dời. Nếu E66 giữ khóa trước, thao tác sửa đơn chờ E66 commit (đơn khi đó vẫn hợp lệ). Hai trường hợp đều có test PostgreSQL.
- **GET → POST:** `choPhepGuiLai` là ảnh chụp tại lúc GET; E66 luôn xét lại nên không tin cờ cũ (có test hủy/đã qua giờ giữa GET và POST).
- **Khoảng trống còn lại (báo Tech Lead, KHÔNG sửa trong S3-O1):** sau khi retry thành công dòng về `PENDING`; `EmailOutboxWorker` (S3-N2/N3) **không có guard lúc gửi** theo trạng thái đơn/thời điểm. Nếu giữa lúc retry và lúc worker gửi (thường vài giây, tối đa thời gian worker polling + backoff) đơn bị hủy hoặc giờ hẹn qua, email vẫn có thể được gửi. Nội dung render theo dữ liệu đơn hiện tại nên không gửi giờ cũ sai lệch, nhưng có thể gửi nhắc cho đơn đã hủy. Thêm guard ở worker thuộc phạm vi S3-N2/N3 ⇒ cần Tech Lead quyết.
- **Giới hạn đã biết của tiêu chí (3):** khóa nhắc chỉ chứa ngày + ca. Dời lịch **trong cùng ngày và cùng ca** giữ nguyên khóa nên không nhận ra là stale; chấp nhận vì renderer dùng giờ hiện tại của đơn (email không sai giờ) và không đổi schema/payload.

## 15. Bổ sung — O1-06: `trangThai` của E65 chỉ nhận đúng một tên trạng thái

Trước đây `Enum.TryParse` chấp nhận chuỗi số (`0`…`4`, kể cả ngoài miền), danh sách phân tách bằng dấu phẩy (`SENDING,SENT` là hợp lệ) và khoảng trắng; key lặp (`?trangThai=DEAD&trangThai=SENT`) bị bỏ qua phần sau. Quy tắc mới: giá trị phải **khớp chính xác, phân biệt hoa/thường** với một trong `PENDING, SENDING, SENT, FAILED, DEAD`; mọi giá trị khác (số, danh sách, rỗng, khoảng trắng, chữ thường, không tồn tại) và **key `trangThai` xuất hiện nhiều lần** ⇒ 400 `VALIDATION_FAILED`, `errors.field=trangThai`. Không đổi enum hay contract: không truyền `trangThai` ⇒ không lọc; năm trạng thái hợp lệ vẫn lọc đúng. Controller đọc `Request.Query` trực tiếp và nối các giá trị lặp bằng dấu phẩy để so khớp chính xác bị từ chối.

### AC bổ sung

- AC-O1-05a Reminder DEAD, đơn `CONFIRMED`, lịch ở tương lai, khóa khớp ⇒ `choPhepGuiLai=true` và E66 ⇒ 200.
- AC-O1-05b Lịch đã qua / đúng giờ bắt đầu / đơn CANCELLED·COMPLETED·IN_PROGRESS·PENDING / khóa lệch (đổi ca) / khóa null ⇒ `choPhepGuiLai=false` và E66 ⇒ 409 với message mới, không mutate, không audit.
- AC-O1-05c E65 và E66 luôn đồng thuận; trạng thái đơn đổi giữa GET và POST ⇒ E66 từ chối; replay `requestId` thành công ⇒ 200; loại email khác không bị ảnh hưởng; không N+1; race PostgreSQL đúng thứ tự khóa.
- AC-O1-06 `trangThai` đúng một tên khớp chính xác; các dạng còn lại ⇒ 400 trên field `trangThai`; key lặp ⇒ 400.

## 16. Bổ sung — QA Wave 3: UI/UX màn hình Hàng đợi email và capability riêng (18/12/2026)

Nguồn: báo cáo QA Wave 3 (bằng chứng, không phải yêu cầu đã duyệt); các mục dưới đây đã được Tech Lead duyệt triển khai. Không đổi backend, API, DTO, schema, errorCode.

### 16.1 Capability `EMAIL_OUTBOX_MANAGE` (QA-W3-07, thay PC-5)
- Route `/admin/email-outbox` (`router/index.js`) và mục menu trong `AppLayout.vue` dùng `EMAIL_OUTBOX_MANAGE`; **không** fallback sang `SYSTEM_MANAGE`. Backend vẫn đòi `SYSTEM_CONFIG` (D-A…D-D giữ nguyên), 403 vẫn hiển thị trạng thái "không có quyền".
- **Phụ thuộc P1:** `utils/permissions.js` do S3-P1 sở hữu và phải ánh xạ `EMAIL_OUTBOX_MANAGE` (giả định: `["EMAIL_OUTBOX_MANAGE", ["SYSTEM_CONFIG"]]`). Trong nhánh O1 chưa có ánh xạ ⇒ không ai thấy route/menu cho tới khi P1 tích hợp. Test hồi quy mock `canAccess` ở mức tối thiểu, không có stub production.
- Tiêu đề route/menu đổi thành "Hàng đợi email" (cũng là `document.title` và H1 do layout render).

### 16.2 Quy tắc UI
- **Một H1:** H1 do `AppLayout` render từ `route.meta.title`; view không render H1, bắt đầu từ `h2` (sr-only) để `h3` của trạng thái rỗng/quyền nằm đúng thứ bậc.
- **Bảng (QA-W3-01):** 6 cột — Loại email (kèm "Đơn #N"), Người nhận, Trạng thái (badge có icon + chữ + "Đã thử N lần"), Lỗi gần nhất, Tạo lúc, Thao tác (header sr-only). Bố cục bảng tự co giãn (không table-fixed), không còn cuộn ngang cấp trang; container giữ `overflow-x-auto` như lưới an toàn. Dưới 768px mỗi dòng thành thẻ xếp dọc (nhãn trường là phụ trợ `aria-hidden`; thead chỉ còn cho trình đọc màn hình); không ẩn thông tin nghiệp vụ. Nút "Gửi lại" có `aria-label` nêu loại email và người nhận (đã che).
- **Bộ lọc (QA-W3-03):** lưới 3 cột cân đối (Trạng thái, Loại, Mã đơn / Từ ngày, Đến ngày, Lọc + Xóa lọc), mọi control cao `min-h-11`. Ngày dùng `<input type="date">` native (hiển thị theo locale trình duyệt; không thêm thư viện). Validate phía client trước khi gọi API: thiếu một đầu, đảo ngược, > 90 ngày tính cả hai đầu — thông báo inline (`role="alert"`, `aria-invalid` trên ô lỗi, `aria-describedby` trỏ hint + lỗi); kết quả đã áp dụng **được giữ nguyên**, không thay bảng bằng panel lỗi, thông báo biến mất ngay khi khoảng hợp lệ. Server từ chối `INVALID_DATE_RANGE`/`VALIDATION_FAILED` khi áp dụng bộ lọc ⇒ hiển thị inline, quay về bộ lọc đã áp dụng trước đó, giữ kết quả. Múi giờ và contract E65 không đổi.
- **Trạng thái:** tải lần đầu → `LoadingState` gọn; tải lại khi đang có dòng → giữ bảng, mờ nhẹ, `aria-busy`, chỉ báo "Đang tải…", khóa "Gửi lại"/phân trang; rỗng → `EmptyState` gọn, có "Xóa lọc" chỉ khi đang lọc; 403 → "Bạn không có quyền xem hàng đợi email" (không card lồng card, không nút thử lại).
- **Lỗi cuối:** `DELIVERY_FAILED` → "Không gửi được email tới hộp thư người nhận"; mã lạ → "Lỗi gửi email chưa xác định"; luôn kèm mã kỹ thuật nhỏ để tra cứu. Không hiển thị payload, dedupeKey, email đầy đủ.
- **Dialog xác nhận:** giữ focus trap/Esc/khôi phục focus; nút đóng `aria-label="Đóng"` (PrimeVue mặc định tiếng Anh).

### 16.3 AC bổ sung
- AC-W3-01 không H1 trong view; một H1 trên trang (layout). AC-W3-02 route/menu theo `EMAIL_OUTBOX_MANAGE`; ADMIN có `SYSTEM_CONFIG` nhưng thiếu capability bị chuyển hướng. AC-W3-03 ba kiểu lỗi ngày → inline, không gọi API, giữ bảng; đúng 90 ngày hợp lệ, 91 bị chặn. AC-W3-04 lỗi server khi áp dụng bộ lọc → inline, hoàn nguyên bộ lọc áp dụng, giữ kết quả. AC-W3-05 trạng thái có chữ + icon, không chỉ màu. AC-W3-06 "Xóa lọc" trong trạng thái rỗng chỉ khi đang lọc. AC-W3-07 loading giữ dòng cũ, khóa retry. AC-W3-08 nút đóng dialog có nhãn tiếng Việt. Không page-level horizontal overflow ở 1440/1366/768/390.

### 16.4 Giới hạn
- QA-W3-08 (khôi phục offline) thuộc P1, QA-W3-06 không cần sửa. Skill `impeccable`/`design-taste-frontend` không có trong môi trường; hướng thiết kế được áp dụng thủ công theo yêu cầu.

## 17. Bổ sung — QA-W3-09: validate Mã đơn (19/12/2026)
- Mã đơn để trống = không lọc; còn lại phải là số nguyên dương trong Int32 (1…2147483647), chỉ gồm chữ số. `0`, số âm, số thập phân, overflow và ô number có text không parse được (`validity.badInput`) bị chặn ở client, **không gọi API** và không bị bỏ qua như giá trị falsy.
- Lỗi hiện inline ngay ô Mã đơn (`aria-invalid`, `aria-describedby="outbox-ma-don-error"`, viền đỏ), tách khỏi lỗi ngày. Lỗi server `VALIDATION_FAILED` được map theo `errors[].field` (`maDon` → ô Mã đơn, `tuNgay`/`denNgay` → ô ngày, field khác → thông báo chung, không đổ lên ô ngày).
- Khi bộ lọc mới bị từ chối (client hoặc server) bảng giữ kết quả hợp lệ gần nhất và hiện ghi chú "Bộ lọc mới chưa được áp dụng…"; ghi chú biến mất khi áp dụng bộ lọc hợp lệ hoặc "Xóa lọc". Bộ lọc đang áp dụng được hoàn nguyên, "Trang sau" dùng lại bộ lọc cũ.
- QA-W3-10 thuộc P1 (dialog quyền), không đổi ở đây.

## 18. Bổ sung — Demo 2: hiển thị lý do email không được gửi lại (19/12/2026)

Tech Lead đã duyệt. E65 trước đây chỉ trả `choPhepGuiLai` (bool) nên Admin không biết vì sao nút "Gửi lại" biến mất.

- **Contract:** `EmailOutboxItem` thêm `lyDoKhongChoGuiLai: string?` (mã, không phải câu chữ; **quyết định thiết kế của người triển khai**, chờ review). Mã: `APPOINTMENT_PASSED`, `APPOINTMENT_CHANGED`, `BOOKING_CANCELLED`, `BOOKING_STATE_INVALID`, `NEWER_EMAIL_EXISTS`, `EMAIL_EXPIRED`. `null` khi được gửi lại hoặc không phải `DEAD`. Bất biến: khác `null` ⇒ `DEAD` và `choPhepGuiLai=false`.
- **Một nguồn quy tắc:** `ReminderRetryEligibility.BlockReason(...)` là nơi duy nhất quyết định lý do phía reminder; `IsRetryAllowed` = `BlockReason is null`, nên E65 và E66 không thể lệch nhau. Thứ tự ưu tiên giống E66: dòng mới hơn → quá 90 ngày → quy tắc reminder (đơn thiếu/trạng thái khác → `BOOKING_STATE_INVALID`; `CANCELLED` → `BOOKING_CANCELLED`; khóa lệch → `APPOINTMENT_CHANGED`; lịch đã qua → `APPOINTMENT_PASSED`). Loại email khác không bao giờ có lý do dựa trên đơn.
- **Không đổi:** E66 (message, 409), phân quyền, idempotency, audit, retention, schema DB. Không dùng `loiCuoi`/`DELIVERY_FAILED` làm lý do. Không N+1: E65 vẫn một câu projection với dữ kiện đơn LEFT JOIN, "có bản mới hơn" là subquery `EXISTS` trong cùng câu lệnh (test đếm lệnh hiện có vẫn đạt).
- **Frontend:** cột Thao tác hiển thị lý do tiếng Việt (văn bản thường, không chỉ màu; `data-testid="outbox-retry-blocked-{id}"`) cho dòng `DEAD` bị chặn; dòng hợp lệ vẫn có nút "Gửi lại"; mã lạ → "Không thể gửi lại email này". Thẻ mobile (<768px) vẫn hiện ô này cho dòng bị chặn. Không hardcode theo mã đơn.
- **AC-O1-07a** Reminder `DEAD` bị chặn ⇒ đúng mã theo bảng trên (test từng mã, thứ tự ưu tiên, đơn CANCELLED + lịch đã qua ⇒ `BOOKING_CANCELLED`). **07b** Dòng được phép gửi lại / không phải `DEAD` ⇒ `null`; JSON thô có field. **07c** Response E66 mang `null`. **07d** Hồi quy Demo 2: #1 "Gửi lại", #2 "Lịch hẹn đã qua", #3 "Lịch hẹn đã thay đổi", #4 "Đơn đã hủy".
