# Sprint 3 — Enterprise readiness (góp ý demo) — Spec & Design

**Ngày:** 2026-12-03 · **Sửa v2:** 2026-12-11 theo [EGM consolidated review](../reviews/2026-12-03-sprint3/consolidated_review_report.md) ([phản hồi từng mục](../reviews/2026-12-03-sprint3/response.md)) · **Sửa v3:** 2026-12-11 thêm M7 (D25) và sửa theo [EGM delta review](../reviews/2026-12-03-sprint3/delta_m7_review_report.md) · **Sửa v4:** 2026-12-11 viết lại R7.0 theo [EGM delta review #2](../reviews/2026-12-03-sprint3/delta2_r70_plan_review_report.md); quyền `STAFF_KPI_READ` của v2 được gộp vào `REPORT_READ`
**Branch:** `feat/sprint3-enterprise-readiness` · **Trạng thái:** DRAFT v4 — chờ người dùng duyệt
**Quyết định nền:** D21–D25 ([scope-and-decisions mục 8](../../requirements/scope-and-decisions.md#s3-decisions)). Các mục ghi *Đề xuất* là khuyến nghị của spec, **chưa** phải quyết định người dùng.

---

## 0. Thuật ngữ

| Thuật ngữ | Nghĩa trong code hiện tại |
|---|---|
| `MocCuoiCa` | `don_dat_lich.moc_cuoi_ca`: thời điểm kết thúc ca của booking = ngày hẹn + `CaLamViec.GioKetThuc` theo `Asia/Ho_Chi_Minh`, lưu UTC; cập nhật khi đổi lịch (E13). Dùng cho cả Spa và Hotel (với Hotel là ca nhận pet). |
| `phutCa` | Độ dài một ca = `CaLamViec.GioKetThuc − GioBatDau` (phút). **Khác** `TranPhut`: `TranPhut` là trần phút của **cả slot** (mọi nhân viên cộng lại, seed = 240), không dùng làm sức chứa của một người. |
| Phút dịch vụ của 1 pet | Tổng `dich_vu_trong_don.thoi_luong_snapshot` của pet đó; dòng Hotel có thời lượng 0. |
| Pet "còn việc" | `chi_tiet_don.trang_thai ∈ {WAITING, IN_PROGRESS, PAUSED}`. |
| Màn live | Các màn Vue đã gọi API thật (không còn mock): đặt lịch, tracking, care tasks, lịch làm việc, finance. |

## 1. Problem statement

Sau demo Sprint 2, giảng viên chỉ ra 6 điểm hệ thống còn thiếu để vận hành thật:

| # | Góp ý | Hiện trạng trong code (quét ngày 03/12) |
|---|---|---|
| G1 | Email: gửi mã, thông báo khi lịch/dịch vụ thay đổi | `IEmailSender` có 4 template plain-text (tracking, confirmed, resend, refund). Gửi **đồng bộ** trong request (timeout 8s, `SmtpEmailSender`). Reschedule (`BookingManagementService.RescheduleAsync`), cancel (E09/E12), extra service/fee (E20–E22), pet cancel (E47) **không gửi email**. Không lưu lịch sử gửi, không retry. |
| G2 | Blacklist khách: chống spam, cảnh báo | `KhachHang` không có cờ/ghi chú cảnh báo. Không có truy vấn lịch sử no-show theo khách. Public `POST /api/bookings` không giới hạn theo SĐT/IP (chỉ `login` có rate limiter). |
| G3 | Cơ chế chọn nhân viên: phân bổ đều việc, KPI, khối lượng | `CheckinService.GetAssignmentCandidatesAsync` trả mọi nhân viên có ca APPROVED + quyền `CARE_UPDATE`, `OrderBy(Id)`. Không có thông tin tải việc, không có KPI. |
| G4 | Lịch làm việc sắp tới của nhân viên hiển thị trực quan | E27 `GET /api/internal/work-schedule` đã có (≤90 ngày). `LiveScheduleWorkspace.vue` hiển thị dạng danh sách đăng ký; không có lịch tuần/tháng, không có roster Admin. |
| G5 | Ca dịch vụ trực quan, dễ theo dõi; mã khó theo dõi | `LiveSpaCareTasks.vue` hiển thị mã thô (vd `Phòng #{{ maLoaiPhong }}`), danh sách phẳng, không nhóm theo trạng thái/ca. |
| G6 | Cải thiện UI/UX | Nhãn enum/ID lộ ra UI ở nhiều màn; trạng thái loading/empty/error không đồng nhất; chưa có tiêu chí a11y. |

Ngoài ra còn 24 operation Sprint 3 gốc chưa triển khai (E30–E37, E39–E41, E51–E53, E56–E60, E63) — xử lý theo D24 ở Wave 2/3.

## 2. Goals & Non-goals

### Goals (Wave 1 — bắt buộc)
1. Khách nhận email cho mọi thay đổi ảnh hưởng tới lịch hẹn hoặc tiền, kể cả khi SMTP tạm lỗi (G1).
2. Nhân viên thấy cảnh báo khách rủi ro ngay trên thẻ/booking; khách BLOCKED không đặt online được; Public booking có chống spam (G2).
3. Người phân công thấy tải việc từng nhân viên + một người được đề xuất kèm lý do; Admin xem KPI nhân viên theo khoảng ngày (G3).
4. Nhân viên xem ca sắp tới dạng lịch tuần/tháng; Admin xem roster nhân viên × ngày (G4).
5. Màn chăm sóc hiển thị tên/giờ/trạng thái có nghĩa, nhóm theo trạng thái; **không còn ID kỹ thuật** trên màn Staff (G5, G6).

### Goals (Wave 2/3 — theo D24)
6. Wave 2: E30a/b, E31a/b, E32, E33, E34a/b/c, E56, E37 (cấu hình + overview) để Admin vận hành không cần sửa DB.
7. Wave 3 (nếu kịp): E35/E36, E39–E41, E51–E53, E57–E60, E63; màn Admin outbox (E65/E66, xem M1).
8. Báo cáo (G7, D25): Wave 2 có báo cáo doanh thu (E70) + vận hành (E71) kèm màn "Báo cáo" có biểu đồ; Wave 3 có xu hướng KPI (E69 + `nhom`) + khách hàng/dịch vụ (E72). Xem M7.

### Non-goals
- SMS/Zalo/push notification; email marketing; khách tự hủy đăng ký nhận email.
- Tự động gán nhân viên (D23); tối ưu hóa lịch bằng solver; tính lương/thưởng từ KPI.
- Hệ thống CRM/khiếu nại; tự động BLOCK khách (chỉ đề xuất — D22).
- Dời khỏi kiến trúc hiện tại (không MediatR/CQRS, không message broker, không thêm frontend framework).
- Phân hệ analytics/BI riêng (bảng tổng hợp, ETL, materialized view); gửi báo cáo định kỳ qua email; xuất xlsx; dashboard tự cấu hình (D25).

## 3. Kiến trúc tổng quan

```mermaid
flowchart LR
  subgraph API[PetSpa.Api]
    S[Services nghiệp vụ<br/>Booking/Care/Billing] -->|enqueue cùng transaction| O[(email_outbox)]
    W[EmailOutboxWorker<br/>BackgroundService] -->|SKIP LOCKED batch| O
    W --> R[EmailTemplateRenderer] --> M[SmtpEmailSender/MailKit]
    RM[ReminderScheduler] -->|enqueue REMINDER_24H| O
    A[AssignmentScoring] --> C[(chi_tiet_don, dang_ky_ca)]
    K[CustomerRiskService] --> KH[(khach_hang + audit_log)]
  end
  FE[Vue 3 + PrimeVue] -->|REST /api| API
```

Nguyên tắc: thêm service trong `PetSpa.Api/Services/<Module>`, DTO trong `PetSpa.Core/DTOs/<Module>`, test `WebApplicationFactory<Program>` trong `backend/tests/PetSpa.Tests/<Module>`. Đúng layering trong AGENTS.md.

## 4. Thiết kế theo module

### M1 — Notification (G1, D21)

**D21 thay thế M2-14.** M2-14 (khóa ở [api-contract mục 7](../../design/api-contract.md)) quy định gửi SMTP đồng bộ và "không đổi `emailDelivery` sang `QUEUED`". D21 (người dùng duyệt 03/12) bỏ ràng buộc đó: email đi qua outbox, `emailDelivery` có thêm `QUEUED`. PR S3-N2 sửa đoạn M2-14 trong contract thành tham chiếu D21.

#### Yêu cầu
- R1.1 Mỗi sự kiện trong bảng dưới tạo **đúng một** bản outbox (trừ khi bị dồn theo R1.7) gửi tới `don_dat_lich.email_snapshot`; booking không có email ⇒ không tạo bản nào.
- R1.2 Enqueue nằm **trong cùng transaction** với thay đổi nghiệp vụ, là bước ghi cuối (không thêm khóa); rollback nghiệp vụ ⇒ không có email.
- R1.3 SMTP lỗi không ảnh hưởng kết quả API. Worker thử lại sau 1, 5, 15, 60 phút; lần gửi thứ 5 vẫn lỗi ⇒ `DEAD`, không tự thử nữa.
- R1.4 `emailDelivery` của booking phản ánh **bản outbox mới nhất** (id lớn nhất) gắn với booking: `PENDING/SENDING/FAILED` ⇒ `QUEUED`; `SENT` ⇒ `SENT`; `DEAD` ⇒ `FAILED`. Worker chỉ cập nhật booking khi bản đang xử lý vẫn là bản mới nhất (`NOT EXISTS` bản có id lớn hơn) ⇒ kết quả cũ về muộn không ghi đè.
- R1.5 Email HTML + plain-text fallback, tiếng Việt, có mã tracking, thời gian theo `Asia/Ho_Chi_Minh`, link `{PublicBaseUrl}/tracking?code={trackingCode}` — **không** đưa SĐT/email vào URL; trang tracking vẫn hỏi SĐT như hiện tại.
- R1.6 `ReminderScheduler` chạy mỗi 15 phút, enqueue `REMINDER_24H` cho booking `CONFIRMED` có giờ bắt đầu ca trong (now+23h, now+25h]. Mỗi cặp (booking, ngày, ca) tối đa 1 lần; đổi lịch sang ca khác thì được nhắc lại cho ca mới.
- R1.7 Các thay đổi dịch vụ của cùng booking trong 10 phút được dồn thành 1 email `SERVICES_CHANGED`; nội dung render lúc gửi từ dữ liệu hiện tại.

| Sự kiện (`loai`) | Nguồn | Nội dung chính | `dedupe_key` |
|---|---|---|---|
| `BOOKING_CREATED` | E04, E05 | Mã tracking, ngày/ca, dịch vụ, tổng tạm tính, cọc nếu có | `BOOKING_CREATED:{bookingId}` |
| `BOOKING_CONFIRMED` | E11 | Đã xác nhận + lịch | `BOOKING_CONFIRMED:{bookingId}` |
| `BOOKING_RESCHEDULED` | E13 | Lịch cũ → lịch mới | `BOOKING_RESCHEDULED:{bookingId}:{requestId}` |
| `BOOKING_CANCELLED` | E09, E12, no-show, hết hạn cọc ([M2-11](../../requirements/scope-and-decisions.md)) | Lý do theo `loai_huy` (câu chữ chuẩn hóa, không lộ ghi chú nội bộ), hướng dẫn hoàn cọc nếu có | `BOOKING_CANCELLED:{bookingId}` |
| `SERVICES_CHANGED` | E20, E21 (CANCEL), E22a/b/c, E47 | Bảng dịch vụ/phụ phí hiện tại + tổng mới | `null` — dồn bằng partial unique index (dưới) |
| `REMINDER_24H` | ReminderScheduler | Nhắc giờ hẹn, giấy tiêm nếu chính sách yêu cầu | `REMINDER_24H:{bookingId}:{ngay}:{caId}` |
| `REFUND_CONFIRMED` | E45 | Giữ nội dung hiện có | `REFUND_CONFIRMED:{refundId}` |
| `TRACKING_RESEND` | E50 | Giữ nội dung hiện có (có thể nhiều booking cùng SĐT) | `null`; `don_dat_lich_id = null`, **không** đổi `emailDelivery`; chống lạm dụng bằng rate limit R2.5 |
| `OTP_CHALLENGE` | E39 | Mã OTP 6 số, hạn 5 phút (S3-O2). Người nhận = email người dùng nhập (BOOKING) hoặc email master (EXISTING_PETS khớp hồ sơ); challenge giả và replay không tạo hàng. Mã được suy từ `challengeId` + secret khi render, **không** lưu plaintext | `OTP_CHALLENGE:{challengeId:N}`; `don_dat_lich_id = null`, payload chỉ `challengeId`+`mucDich`; worker bỏ qua (DEAD, `loi_cuoi` = `OTP_EXPIRED`/`OTP_ALREADY_USED`/`OTP_CHALLENGE_MISSING`) khi challenge hết hạn/đã verify/mất; **không** đổi `emailDelivery` |

`dedupe_key` có unique ⇒ API retry cùng `requestId` hoặc job chạy lặp không tạo email trùng.

#### Dữ liệu — bảng mới `email_outbox` (Schema Amendment, xem §5)

| Cột | Kiểu | Ràng buộc |
|---|---|---|
| `id` | `integer` identity | PK |
| `loai` | `varchar(40)` | not null |
| `don_dat_lich_id` | `integer` | null, FK `don_dat_lich(id)` `ON DELETE RESTRICT` |
| `nguoi_nhan` | `varchar(254)` | not null |
| `payload` | `jsonb` | not null, default `'{}'`; chỉ chứa id/tham số (vd lịch cũ của RESCHEDULED), **không** ghi chú nội bộ |
| `dedupe_key` | `varchar(200)` | null; unique khi not null |
| `trang_thai` | `varchar(10)` | not null, default `PENDING`, check ∈ `PENDING, SENDING, SENT, FAILED, DEAD` |
| `so_lan_thu` | `integer` | not null, default 0 |
| `gui_luc_som_nhat` | `timestamptz` | not null |
| `khoa_den` | `timestamptz` | null |
| `loi_cuoi` | `varchar(500)` | null; mã/thông điệp lỗi SMTP rút gọn, không chứa nội dung email |
| `sent_at` | `timestamptz` | null |
| `created_at` | `timestamptz` | not null, default `now()` |

Index: `(trang_thai, gui_luc_som_nhat)`; index thường `ix_email_outbox_booking_latest (don_dat_lich_id, id)` cho bản mới nhất của booking (R1.4) và kiểm FK; **partial unique** `(don_dat_lich_id) WHERE loai = 'SERVICES_CHANGED' AND trang_thai = 'PENDING'`.

- **Dồn `SERVICES_CHANGED` (R1.7):** enqueue = `INSERT … gui_luc_som_nhat = now() + 10 phút … ON CONFLICT DO NOTHING`. Đã có bản PENDING ⇒ không chèn (nội dung render lúc gửi nên tự gồm thay đổi mới). Bản đang `SENDING`/`FAILED`/`DEAD`/`SENT` không còn PENDING ⇒ thay đổi mới tạo bản PENDING mới, không mất cập nhật và không kẹt vĩnh viễn.
- **Worker:** mỗi 15s, trong 1 transaction ngắn: `SELECT … WHERE (trang_thai IN ('PENDING','FAILED') AND gui_luc_som_nhat <= now()) OR (trang_thai = 'SENDING' AND khoa_den < now()) ORDER BY id LIMIT {batch} FOR UPDATE SKIP LOCKED`, đặt `SENDING`, `khoa_den = now()+2m`, commit. Gửi ngoài transaction, rồi cập nhật: OK ⇒ `SENT`, `sent_at`; lỗi ⇒ `so_lan_thu+1`, `FAILED` + `gui_luc_som_nhat` theo backoff, hoặc `DEAD` nếu `so_lan_thu = 5`. Cập nhật booking theo R1.4 trong cùng transaction kết quả. Cờ `EmailOutbox:WorkerEnabled` (false trong `Testing`, như `DepositExpiry:BackgroundEnabled`).
- **Ngữ nghĩa giao hàng: at-least-once.** Crash giữa "SMTP gửi xong" và "cập nhật SENT" có thể gửi lặp — chấp nhận, ghi ở Risks.
- `IEmailSender` của service nghiệp vụ đổi thành `IEmailOutbox.Enqueue(…)`; `SmtpEmailSender` chỉ còn được worker gọi.

**Contract:** `Booking.emailDelivery: QUEUED|SENT|FAILED` theo R1.4. Sửa api-contract dòng 197, 238, 282 và đoạn M2-14 ở mục 7. **E65/E66 (màn Admin outbox) dời sang Wave 3** — Wave 1 xử lý `DEAD` bằng log cảnh báo `EmailOutboxDead` (không chứa nội dung email) và truy vấn DB khi cần.

#### Acceptance
- AC1.1 E13 thành công ⇒ 1 bản `BOOKING_RESCHEDULED` có lịch cũ và mới trong `payload`; E13 trả 409 ⇒ 0 bản; gọi lại E13 cùng `requestId` ⇒ vẫn 1 bản.
- AC1.2 Với mỗi nguồn trong bảng sự kiện (E04, E05, E09, E11, E12, no-show, hết hạn cọc, E20, E21, E22a/b/c, E45, E47, E50): thao tác thành công ⇒ có bản outbox đúng `loai`, `nguoi_nhan = email_snapshot`; booking không có email ⇒ 0 bản.
- AC1.3 Thao tác nghiệp vụ bị rollback (vd E09 trên booking đã COMPLETED trả 409) ⇒ 0 bản outbox.
- AC1.4 Fake SMTP lỗi 2 lần rồi OK ⇒ `SENT`, `so_lan_thu = 2` lỗi được ghi, booking `emailDelivery = SENT`. Fake SMTP lỗi 5 lần ⇒ `DEAD`, booking `emailDelivery = FAILED`, worker không nhặt lại bản đó.
- AC1.5 Booking có bản A đang `SENDING` và bản B mới hơn `PENDING`; A gửi xong sau ⇒ `emailDelivery` vẫn `QUEUED` (theo B).
- AC1.6 Email render (test renderer): có HTML và text, có mã tracking, giờ hiển thị theo `Asia/Ho_Chi_Minh`, link chứa `code=` và **không** chứa SĐT/email.
- AC1.7 Scheduler chạy 2 lần liên tiếp ⇒ 1 bản `REMINDER_24H`; booking có ca bắt đầu ở now+22h hoặc now+26h ⇒ 0 bản; booking đổi sang ca khác trong cửa sổ ⇒ thêm 1 bản cho ca mới.
- AC1.8 Thêm 3 dòng dịch vụ trong 1 phút ⇒ 1 bản `SERVICES_CHANGED`, `gui_luc_som_nhat ≈ lần thêm đầu + 10 phút`, email liệt kê đủ 3 dòng. Thêm dòng thứ 4 khi bản đó đang `SENDING` ⇒ có bản PENDING thứ hai.
- AC1.9 Hai worker chạy song song trên 20 bản ⇒ mỗi bản được gửi đúng 1 lần (Fake SMTP đếm).
- AC1.10 E04 khi SMTP chết ⇒ 201, `emailDelivery = QUEUED`; request không gọi SMTP (Fake SMTP đếm 0 lần trong request).
- AC1.11 E39 trả 202 độc lập SMTP: challenge thật ghi đúng 1 hàng `OTP_CHALLENGE` cùng transaction; challenge giả, replay cùng `requestId` và `otpEmail` không bật không tạo hàng; rollback không để hàng mồ côi; mail OTP hết hạn/đã verify không được gửi.

### M2 — Customer risk / blacklist (G2, D22)

#### Yêu cầu
- R2.1 `khach_hang` thêm cột (xem §5). Mỗi lần gắn/gỡ ghi `audit_log` với `HanhDong = CUSTOMER_RISK_SET`, `Truoc`/`Sau` = `{ muc, lyDo }`, actor là Admin.
- R2.2 Chỉ người có quyền mới `CUSTOMER_RISK_MANAGE` (seed cho ADMIN) gắn/gỡ qua E68; `lyDo` bắt buộc (1..500 ký tự) cho mọi lần đổi, kể cả gỡ về `NONE`.
- R2.3 Danh sách đề xuất: khách đang `NONE` có số booking thỏa `loai_huy = NO_SHOW` **hoặc** (`loai_huy = CUSTOMER_CANCELLED` và hủy < 24h trước giờ bắt đầu ca) với ngày hẹn trong 90 ngày gần nhất ≥ N. N = `cau_hinh_he_thong` khóa `CUSTOMER_RISK_THRESHOLD`, mặc định `2`. Tính khi truy vấn, không chạy job.
- R2.4 **Enforcement**
  - E04 Public: khách (map theo SĐT, D10) `BLOCKED` ⇒ `403 BOOKING_NOT_ALLOWED`, message chung "Vui lòng liên hệ quầy để đặt lịch", không nêu lý do/mức. `WARNING` **không** bị chặn ở E04.
  - E05 Quầy: được đặt; response có `canhBao`. Không chặn.
  - Response nội bộ E05, E06, E10a/E10b, care tasks (E38): thêm `canhBao: { muc, lyDo } | null` (`null` khi `NONE`). Response Public không bao giờ có `canhBao`.
- R2.5 **Chống spam Public** (áp cho mọi khách, kể cả NONE):
  - Rate limiter theo IP: E04 *Đề xuất* 10 req/giờ/IP, E50 *Đề xuất* 5 req/giờ/IP ⇒ `429 RATE_LIMITED` kèm `Retry-After`. Tắt được qua cấu hình trong `Testing`.
  - Tối đa 3 booking `PENDING` cùng khách (theo SĐT) ⇒ booking thứ 4 qua E04 trả `429 TOO_MANY_PENDING`. Không áp cho E05.

**API mới (Wave 1):**
- E67 `GET /api/admin/customers/risk?loai=FLAGGED|SUGGESTED&page&size` — quyền `CUSTOMER_RISK_MANAGE`. Mỗi dòng: tên, SĐT rút gọn, `muc`, `lyDo`, `canhBaoAt`, `soNoShow90`, `soHuyMuon90`. `FLAGGED` = `muc ≠ NONE`; `SUGGESTED` = R2.3.
- E68 `PUT /api/admin/customers/{id}/risk-flag` `{ requestId: uuid, muc, lyDo }` — idempotent theo `requestId` như các command hiện có; 404 khách không tồn tại; 400 `VALIDATION_FAILED`.
- Mã lỗi mới thêm vào api-contract mục 1: `BOOKING_NOT_ALLOWED` (403), `TOO_MANY_PENDING` (429).

#### Acceptance
- AC2.1 Khách BLOCKED gọi E04 ⇒ 403 message chung, không tạo booking, không giữ slot; cùng khách tại E05 ⇒ 201 + `canhBao.muc = BLOCKED`. Khách WARNING gọi E04 ⇒ 201.
- AC2.2 Admin gắn WARNING qua E68 ⇒ 1 dòng `audit_log` `CUSTOMER_RISK_SET` có Truoc `NONE`, Sau `WARNING` + lý do; gọi lại cùng `requestId` ⇒ không thêm dòng audit.
- AC2.3 STAFF gọi E67/E68 ⇒ 403; Admin gửi `lyDo` rỗng (kể cả khi gỡ) ⇒ 400.
- AC2.4 Khách có 2 NO_SHOW trong 90 ngày ⇒ có trong `SUGGESTED`; 1 NO_SHOW + 1 hủy muộn (23h trước ca) ⇒ có; NO_SHOW cách 91 ngày hoặc hủy 25h trước ca ⇒ không tính; khách đã WARNING ⇒ chỉ ở `FLAGGED`.
- AC2.5 E06/E10a/E38 trả `canhBao` cho khách WARNING; tracking Public (E07) không có field `canhBao`.
- AC2.6 SĐT có 3 PENDING ⇒ booking thứ 4 qua E04 trả 429 `TOO_MANY_PENDING`; qua E05 vẫn 201.
- AC2.7 Bật rate limiter (cấu hình test riêng): request thứ 11 tới E04 trong 1 giờ từ cùng IP ⇒ 429.

**Shape/handoff R1 đã chốt 12/12/2026:** E67 default FLAGGED/page 1/size 20, page>=1, size 1..100, enum sai trả 400 VALIDATION_FAILED đúng field; PageCustomerRiskItem `{items,trang,kichThuocTrang,tongSo}`, count sau filter/quyền, sort maKhachHang tăng. Item `{maKhachHang,hoTen,soDienThoai,muc,lyDo,canhBaoAt,soNoShow90,soHuyMuon90}`; server mask 0901234567⇒090****567, thiếu⇒****. lyDo/canhBaoAt là metadata SET/CLEAR cuối, null nếu chưa có, NONE có thể giữ metadata lần gỡ. E68 giữ requestId/muc/lyDo, trả item; lý do bắt buộc cả NONE, replay không đổi metadata/audit.

Projection: E05/E10b data.canhBao; E06 data[i].canhBao; E10a/E38 data.items[i].canhBao. NONE nội bộ phải có property=null. Public E04/E08/E09 không có property ở mọi tầng kể cả null, không có lý do sentinel; test success E04 WARNING 201, E08 valid pair200, E09 eligible cancel200 và BLOCKED 403 message chung. Assert status/envelope/nghiệp vụ trước privacy. Contract chi tiết ở api-contract §3.3/§4; owner R1 thực hiện/test trước bàn giao, không đợi U0. R1 chưa có code trong baseline này.
### M3 — Smart assignment + KPI (G3, D23)

#### Yêu cầu
- R3.1 E14 giữ route và điều kiện lọc (ca APPROVED + `CARE_UPDATE`); **thêm field** (additive) cho mỗi `Employee`: `taiViec: { soPetTrongCa, phutTrongCa, soPetDangXuLy, soPet7Ngay }`, `diemGoiY: int`, `lyDo: string[]`, `laGoiY: bool`.
- R3.2 **Định nghĩa đầu vào**, với ca X = (ngày hẹn, ca) của pet đang được gán, hôm nay theo `Asia/Ho_Chi_Minh`:
  - `soPetTrongCa` = số pet gán cho nhân viên, thuộc ca X, trạng thái ≠ `CANCELLED` (không tính pet đang gán).
  - `phutTrongCa` = tổng phút dịch vụ khác HUY của các pet gán cho nhân viên, thuộc ca X, đang "còn việc". Không loại pet đang gán khỏi phút; chỉ loại khỏi soPetTrongCa như trên.
  - `soPetDangXuLy` = số pet gán cho nhân viên, mọi ca hôm nay, đang "còn việc".
  - `soPet7Ngay` = số pet có `chi_tiet_don.nhan_vien_id` = nhân viên và `ReadyAt` trong [hôm nay − 7 ngày, hôm nay).
- R3.3 **Điểm** (hằng số trong lớp `AssignmentScoring`, không lưu DB):
  - `a = phutCa > 0 ? min(1, phutTrongCa / phutCa) : 1`
  - `b = min(1, soPetDangXuLy / 4)`
  - `c = maxNhom > 0 ? soPet7Ngay / maxNhom : 0`, với `maxNhom` = `soPet7Ngay` lớn nhất trong danh sách
  - `diemGoiY = clamp(round(100 − 60a − 25b − 15c, MidpointRounding.AwayFromZero), 0, 100)` (kiểu `int`)
  - Sắp xếp: `diemGoiY` giảm dần, rồi `soPet7Ngay` tăng dần, rồi `maNhanVien` tăng dần. `laGoiY = true` cho đúng phần tử đầu (nếu danh sách không rỗng).
- R3.4 **Lý do** (tối đa 3, theo thứ tự):
  1. `soPetTrongCa = 0` ⇒ "Chưa giữ pet nào trong ca"; ngược lại "Đang giữ {soPetTrongCa} pet · còn {phutTrongCa} phút việc trong ca".
  2. `a ≥ 0.75` ⇒ "Gần kín ca".
  3. `maxNhom > min` của nhóm: `soPet7Ngay = min` ⇒ "Ít việc nhất 7 ngày qua"; `= maxNhom` ⇒ "Nhiều việc nhất 7 ngày qua".
- R3.5 Frontend: dropdown phân công (check-in E15 và đổi người E16) hiển thị thanh tải `a`, badge "Đề xuất", lý do, nút "Gán người đề xuất" (chọn sẵn, người dùng vẫn bấm xác nhận). Server vẫn kiểm tra E16 như cũ.
- R3.6 KPI: E69 `GET /api/admin/reports/staff-kpi?tuNgay&denNgay` — ngay từ Wave 1 đặt trong `ReportsController` + `Services/Reporting`. Quyền, tham số, thứ tự và mã lỗi theo R7.0 (giới hạn 92 hoặc 366 ngày tùy `nhom`; Wave 1 chưa có `nhom` nên dùng mặc định `ngay` ⇒ 92). Ngày của `ReadyAt` tính theo giờ VN. Mỗi nhân viên `active` (nhân viên đã khóa không xuất hiện):
  - `soCaApproved` = số `dang_ky_ca` APPROVED có ngày trong khoảng.
  - `soPetHoanTat` = số pet có `ReadyAt` trong khoảng và `chi_tiet_don.nhan_vien_id` **hiện tại** là nhân viên đó (xấp xỉ — không lưu người phụ trách tại thời điểm READY).
  - `phutDichVu` = tổng phút dịch vụ khác HUY của các pet trên. Mẫu số tyLeDungHan dùng phút sau lọc; Hotel chỉ còn Spa HUY không tham gia mẫu số.
  - `petTrenCa` = `soPetHoanTat / soCaApproved`, 2 chữ số thập phân; `null` khi `soCaApproved = 0`.
  - `tyLeDungHan` (*Đề xuất*) = tỷ lệ pet có `ReadyAt ≤ MocCuoiCa` trên các pet có phút dịch vụ > 0 (loại pet chỉ Hotel); `null` khi mẫu số 0.
  - Aggregate nhẹ cho phép bounded projection theo nhân viên/ngày, lọc đúng ngày VN và gom trong bộ nhớ; không N+1 hoặc nạp graph rộng. Giữ ComputeAsync/ReportPeriod, không thêm analytics/ETL/materialized view; hiệu năng vẫn cần đo. Chỉ truy vấn aggregate, theo [scope-and-decisions mục 1](../../requirements/scope-and-decisions.md) ("không phân hệ analytics riêng"). Không có `soLanChuyenNguoi` ở Wave 1 (audit `CARE_REASSIGN` hiện chỉ lưu người mới).

#### Acceptance
- AC3.1 Ca có A giữ 2 pet còn việc (120 phút, ca 240 phút) và B giữ 0 ⇒ B `laGoiY = true`, `diemGoiY` B > A; lý do của A chứa "Đang giữ 2 pet".
- AC3.2 DB mới (mọi `soPet7Ngay = 0`) ⇒ không lỗi, `c = 0` cho mọi người; ca có `phutCa ≤ 0` (dữ liệu lỗi) ⇒ không lỗi, `a = 1`.
- AC3.3 Hai người cùng điểm ⇒ người có `soPet7Ngay` thấp hơn đứng trước; vẫn hòa ⇒ `maNhanVien` nhỏ hơn đứng trước.
- AC3.4 Client cũ đọc E14 không lỗi (field cũ giữ nguyên tên/kiểu; test so snapshot field cũ).
- AC3.5 Unit test `AssignmentScoring` với bảng ví dụ: (0,0,0,max0) ⇒ 100; (240 phút, 4 pet, max) ⇒ 0; (120/240, 2/4, max) ⇒ 43.
- AC3.6 E69: lỗi tham số/khoảng/quyền theo AC7.1. Fixture 2 nhân viên active + 1 nhân viên đã khóa, 3 pet READY (1 pet chỉ Hotel), 1 pet có `ReadyAt` 17:30 UTC ngày cuối khoảng (⇒ ngoài khoảng theo giờ VN). Kết quả: `soCaApproved`, `soPetHoanTat`, `phutDichVu`, `petTrenCa`, `tyLeDungHan` khớp tính tay; nhân viên 0 ca ⇒ `petTrenCa = null`; nhân viên chỉ có pet Hotel ⇒ `tyLeDungHan = null`; nhân viên đã khóa không có trong response.

### M4 — Lịch làm việc trực quan (G4)

#### Yêu cầu
- R4.1 Staff: trang "Lịch của tôi" dạng **tuần** (mặc định) và **tháng**; ô ca hiển thị tên ca, giờ, trạng thái đăng ký (màu + chữ), `soPetDuocGan`. Thẻ "Ca sắp tới" (3 đăng ký APPROVED gần nhất từ hôm nay) trên trang chủ Staff.
- R4.2 Admin: **roster** nhân viên × ngày (7/14 ngày), lọc theo ca. Ô PENDING có nút duyệt/từ chối nhanh (gọi E29, từ chối cần lý do theo R6.4). Ô ca thiếu người (slot đang mở nhận khách nhưng 0 nhân viên APPROVED) có nhãn chữ "Thiếu người" + màu cảnh báo.
- R4.3 Backend: E27 thêm `soPetDuocGan` cho mỗi đăng ký = số pet ≠ `CANCELLED` gán cho nhân viên đó trong ngày + ca đó (additive). Không thêm route.
- R4.4 Component lịch tự viết bằng CSS grid + PrimeVue có sẵn; **không thêm thư viện calendar** (*Đề xuất*, xem Alternatives).

#### Acceptance
- AC4.1 Staff gọi E27 với nhân viên khác ⇒ 403 như contract; trang "Lịch của tôi" chỉ gửi request cho chính mình.
- AC4.2 E27 trả `soPetDuocGan` khớp fixture (2 pet gán + 1 pet CANCELLED ⇒ 2).
- AC4.3 Vitest: lịch tuần render đúng ô theo fixture, mỗi trạng thái có nhãn chữ; thẻ "Ca sắp tới" bỏ qua ca đã qua và ca PENDING.
- AC4.4 Vitest: roster đánh dấu "Thiếu người" đúng ô theo fixture; bấm duyệt gọi E29 đúng payload và cập nhật ô không reload trang.
- AC4.5 Roster 4 nhân viên × 14 ngày lấy dữ liệu bằng **1** lần gọi E27 cho cả khoảng; đo thủ công (Chrome DevTools Performance, desktop, không throttle, từ lúc nhận response tới lần paint) < 300ms — ghi kết quả ở S3-W1. Điều hướng tuần trước/sau bằng bàn phím (Tab + Enter).

### M5 — Màn chăm sóc dễ theo dõi (G5)

Mockup tương tác: [2026-12-10-sprint3-care-flow.html](../../design/mockups/2026-12-10-sprint3-care-flow.html) (dữ liệu giả).

#### Yêu cầu
- R5.1 Bố cục **bảng theo trạng thái** (Chờ tiếp nhận / Chờ làm / Đang làm / Tạm dừng / Sẵn sàng bàn giao) + chế độ danh sách; lọc "Của tôi"/"Tất cả" (Tất cả chỉ cho Admin), lọc theo ca.
- R5.2 Thẻ pet: tên pet + loài + size, tên khách + 4 số cuối SĐT, **tên** dịch vụ (chip màu + chữ theo loại Spa/Hotel/Combo), tên loại phòng (nếu Hotel), tên ca + giờ, người phụ trách, thời gian còn lại tới `MocCuoiCa`, nhãn cảnh báo khách (M2).
- R5.3 Mã tracking chỉ hiển thị ở chi tiết, có nút copy; **không hiển thị ID số** (`maChiTiet`, `maLoaiPhong`, `maCa`…).
- R5.4 Backend: DTO `BookingPet` thêm `tenLoaiPhong`, `tenCa`, `gioBatDauCa`, `gioKetThucCa`, `mocCuoiCa`, `canhBao` (additive).

#### Acceptance
- AC5.1 Vitest: fixture 1 pet mỗi trạng thái ⇒ mỗi pet nằm đúng cột; lọc "Của tôi" chỉ còn pet của người đăng nhập; lọc ca đúng.
- AC5.2 Vitest: thẻ pet render đủ trường R5.2 từ fixture; text hiển thị không chứa chuỗi dạng `#<số>` hoặc tên field `ma…`.
- AC5.3 xUnit: E38 trả đủ field mới R5.4 cho pet Spa và pet Hotel; client cũ không lỗi.
- AC5.4 Vitest: thực hiện care action từ thẻ (mock API) ⇒ thẻ chuyển đúng cột, không reload trang.

### M6 — UI/UX nền tảng (G6)

#### Yêu cầu
- R6.1 Mở rộng `frontend/src/utils/formatters.js` (đã có `getCareStatusBadge`, `getBookingStatusBadge`) thành nơi **duy nhất** chứa nhãn tiếng Việt cho mọi enum (`BookingState`, `PetCareState`, `InvoiceState`, `ShiftRegistrationState`, `CancellationType`, `EmailDelivery`, mức cảnh báo…); các hàm badge cũ dùng lại map này. Không tạo file nhãn thứ hai.
- R6.2 Component chung `StatusBadge`, `EmptyState`, `LoadingState`, `ErrorState` (dùng `ActionFeedback` sẵn có) thay cho phần tự viết ở các màn live.
- R6.3 Dùng token trong [design system PetSpa](../../design/design-system/petspa/MASTER.md); tương phản chữ ≥ 4.5:1; mọi nút/ô nhập có label truy cập được; màn Staff dùng được ở chiều rộng 768px.
- R6.4 Hành động nguy hiểm (hủy booking, từ chối đăng ký ca, gắn BLOCKED) có dialog xác nhận + ô lý do bắt buộc.

#### Acceptance
- AC6.1 Lighthouse Accessibility (Chrome DevTools, chế độ Navigation, preset Desktop) ≥ 90 trên: Đặt lịch, Tracking, Care tasks, Lịch của tôi, Roster; Care tasks và Lịch của tôi đo thêm ở viewport 768px.
- AC6.2 Vitest: nhãn trong `formatters.js` phủ mọi giá trị enum backend (danh sách enum chép vào test); giá trị lạ ⇒ trả nhãn "Không xác định", không trả mã thô.
- AC6.3 Vitest: `StatusBadge`/`EmptyState`/`LoadingState`/`ErrorState` render đúng theo props; màn live không còn chuỗi enum thô trong snapshot.
- AC6.4 Vitest: dialog R6.4 không cho xác nhận khi lý do rỗng.

### M7 — Báo cáo / thống kê / KPI (G7, D25)

**Người dùng đã chốt (D25):** 4 nhóm báo cáo. Wave 2 làm doanh thu và vận hành. Wave 3 làm KPI nâng cao và khách hàng/dịch vụ. Biểu đồ dùng PrimeVue `Chart` + `chart.js`. Các định nghĩa chỉ số bên dưới là *Đề xuất* của spec. Bản v3 (sau EGM delta) đã đối chiếu chúng với entity thật.

#### Quy ước chung (R7.0)
- **Quyền:** mọi route báo cáo (E69–E72) dùng một quyền `REPORT_READ`, seed cho ADMIN.
  - Kiểm tra trong service bằng `FindActorAsync(actorId, "REPORT_READ")`, giống các service hiện có (không dùng attribute).
  - Production: `DbInitializer` chỉ chạy ở Development/Testing/Staging, nên migration của S3-00 phải chèn `REPORT_READ` và `CUSTOMER_RISK_MANAGE` rồi gán ADMIN bằng SQL idempotent (`ON CONFLICT DO NOTHING`). Cập nhật `SeedDataTests` theo danh sách quyền mới.
  - Frontend: thêm capability `REPORT_VIEW` ↔ `REPORT_READ` trong `utils/permissions.js` (bảng `liveUiPermissions`, `knownBackendPermissions`, quyền ADMIN).
- **Route:** tất cả nằm trong `ReportsController`:
  - E69 `/api/admin/reports/staff-kpi`;
  - E70 `/api/admin/reports/revenue`;
  - E71 `/api/admin/reports/operations`;
  - E72 `/api/admin/reports/customers`.

  Service đặt ở `Services/Reporting`, DTO ở `DTOs/Reporting`. E37 Overview giữ nguyên contract.
- **Tham số:**
  - `tuNgay` và `denNgay` bắt buộc, tính cả hai đầu. Controller nhận `string?` và `ReportPeriod` parse bằng `DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, …)`, như tiền lệ E27 (`WorkScheduleController`). Không bind `[FromQuery] DateOnly`, vì lỗi model binding sẽ không ra `VALIDATION_FAILED`.
  - `tuNgay ≥ 2000-01-01`, nếu không ⇒ 400 `INVALID_DATE_RANGE`. Mục đích: kỳ trước không bao giờ tràn `DateOnly.MinValue`.
  - Được phép là ngày tương lai, ví dụ để xem `lapDaySlot`. Chỉ số theo dòng tiền (doanh thu, thực thu…) ở ngày tương lai đơn giản là `0`.
  - `soNgay = denNgay.DayNumber − tuNgay.DayNumber + 1`.
  - `nhom ∈ {ngay, tuan, thang}`, mặc định `ngay`. E69, E70, E71 dùng `nhom`. E72 **bỏ qua** `nhom` nếu được gửi (không lỗi, không validate).
- **Lỗi**, theo api-contract mục 1 (body có `errors[{field, message}]`, `field` ∈ `tuNgay`/`denNgay`/`nhom`). Kiểm tra theo thứ tự, dừng ở lỗi đầu tiên:
  1. Không có JWT hợp lệ ⇒ 401 `UNAUTHENTICATED`.
  2. Không có `REPORT_READ` ⇒ 403 `FORBIDDEN`. Phân quyền đứng trước validate, nên STAFF gửi tham số sai vẫn nhận 403.
  3. Thiếu tham số, sai format, hoặc `nhom` lạ ⇒ 400 `VALIDATION_FAILED`. `nhom` lạ kèm khoảng quá dài vẫn là `VALIDATION_FAILED`, vì giới hạn độ dài phụ thuộc `nhom`.
  4. `tuNgay > denNgay`, hoặc `tuNgay < 2000-01-01` ⇒ 400 `INVALID_DATE_RANGE`.
  5. `soNgay > 92` khi `nhom=ngay`, hoặc `soNgay > 366` khi `nhom=tuan`/`thang` ⇒ 400 `INVALID_DATE_RANGE`.

  **92 ngày là ngoại lệ có chủ đích** so với tiền lệ 90 ngày của E27/E10a: preset "quý này" dài tối đa 92 ngày (01/07–30/09). S3-00 ghi ngoại lệ này vào api-contract mục 1.
- **Giờ VN:** dùng lại `CareOperation.ClinicTimeZone` / `CareOperation.HcmDate`. Không tạo thêm bản sao `Asia/Ho_Chi_Minh`. Chuyển múi giờ trong bộ nhớ sau khi lọc thô theo khoảng UTC mở rộng ±1 ngày; không phụ thuộc vào việc EF dịch `AT TIME ZONE`. `ReportPeriod` tự sở hữu phần gom tuần (bắt đầu thứ Hai) và tháng.
- **Gom kỳ** (`chuoi[]`):
  - Tính theo ngày địa phương `Asia/Ho_Chi_Minh`. Tuần bắt đầu thứ Hai; tháng là tháng dương lịch.
  - Mỗi phần tử có `kyTuNgay` và `kyDenNgay`, được cắt cho nằm trong `[tuNgay, denNgay]`. Ví dụ `tuNgay` là thứ Tư thì kỳ đầu là thứ Tư → Chủ nhật; kỳ cuối cũng bị cắt ở `denNgay`.
  - Số kỳ của `nhom=tuan` = số thứ Hai nằm trong khoảng, cộng 1 nếu `tuNgay` không phải thứ Hai. `nhom=thang` tương tự với ngày mùng 1.
  - `chuoi[]` sắp tăng dần theo `kyTuNgay`.
  - Mỗi chỉ số chỉ cộng dữ liệu có **mốc ngày của chính chỉ số đó** nằm trong `[tuNgay, denNgay]`. Ví dụ `doanhThu` theo `paid_at`, `bookingMoi` theo `created_at`, các chỉ số booking khác theo `khung_gio.ngay`.
- **Ngoại lệ không chia kỳ** (chỉ ở `tongQuan` hoặc ngoài `chuoi[]`):
  - ảnh chụp lúc gọi: `congNo` (R7.1), `ruiRo` (R7.4);
  - tổng cả khoảng: `heatmap` (R7.2), toàn bộ E72;
  - `khachMoi`/`khachQuayLai` xét thêm lịch sử **trước** `tuNgay` để phân loại (R7.4).
- **Giá trị rỗng:**
  - Kỳ trống vẫn có phần tử trong `chuoi[]`. Số đếm và tổng tiền ⇒ `0`.
  - Tỷ lệ và trung bình ⇒ `null` khi mẫu số bằng 0. Biểu đồ vẽ `null` thành khoảng trống, không vẽ thành 0.
  - Danh sách (`topDichVu`, `topKhach`) không có dữ liệu ⇒ `[]`.
  - `heatmap` luôn đủ ô: 7 thứ × mọi ca đang hoạt động, ô không có pet ⇒ `0`.
- **So sánh kỳ trước** (`soSanhKyTruoc`):
  - **Chỉ** có ở `tongQuan` của E70 (`doanhThu`, `thucThu`, `thuCoc`, `thuHoaDon`, `hoanCoc`, `soHoaDon`, `giaTriTrungBinh`) và E71 (`bookingMoi`, `soBooking`, `tyLeNoShow`, `tyLeHuy`). Không có ở `chuoi[]`, E69, E72, và các chỉ số ảnh chụp.
  - Chỉ so scalar tổng. Với chỉ số dạng object thì so phần tổng: `bookingMoi.tong`. `doanhThuTheoLoai` không có so sánh.
  - **Khoảng kỳ trước:**
    - "Trọn N tháng dương lịch" nghĩa là `tuNgay` là mùng 1 và `denNgay` là ngày cuối tháng. Khi đó, nếu `nhom=thang`, kỳ trước là N tháng liền trước, từ mùng 1 đến ngày cuối tháng.
    - Mọi trường hợp khác, kể cả `nhom=ngay`/`tuan` trên trọn tháng, kỳ trước là `soNgay` ngày liền trước. Ví dụ 01/03–31/03 với `nhom=ngay` ⇒ 29/01–28/02.
    - Kỳ trước không bị giới hạn 92/366 ngày. Thời gian đo ở AC7.9 đã gồm truy vấn kỳ trước.
  - Trả về `{ giaTriKyTruoc, phanTramThayDoi, kyTruocTuNgay, kyTruocDenNgay, kyChuaKetThuc }`:
    - `phanTramThayDoi = (hienTai − kyTruoc) / kyTruoc`, làm tròn 4 chữ số thập phân (`0.1234` = +12,34%). Là `null` khi giá trị hiện tại hoặc kỳ trước là `null` hay kỳ trước bằng 0.
    - `kyChuaKetThuc = true` khi `denNgay` ≥ hôm nay (giờ VN). UI hiện nhãn "kỳ chưa kết thúc" cạnh phần trăm để tránh hiểu nhầm.
- **Kiến trúc** (D25):
  - Truy vấn aggregate ngay lúc gọi. Không có bảng analytics, ETL, materialized view hay cache.
  - Wave 2/3 không thêm migration (ngoài Schema Amendment của S3-00). Index chỉ thêm khi `EXPLAIN ANALYZE` cho thấy cần, và phải đi qua một Schema Amendment riêng.
- **PII** (quy ước này chỉ áp cho báo cáo; màn Care giữ R5.2):
  - SĐT được che bằng helper server `PhoneMask` (dùng cho E72, có unit test). Bỏ mọi ký tự không phải chữ số; số có 11 chữ số bắt đầu bằng `84` được đổi thành `0` + 9 số cuối.
  - Đủ ≥ 9 chữ số ⇒ `3 số đầu + **** + 3 số cuối`; ít hơn 9 ⇒ `****`; `null` ⇒ `null`.
  - Không trả email. S3-00 ghi quy ước này vào api-contract mục 4.
- **CSV:** frontend tự tạo từ dữ liệu đã tải (không thêm endpoint, không xlsx). Logic đặt trong `utils/csv.js` có unit test. Quy tắc theo **kiểu cột**, không theo nội dung:
  - File UTF-8 có BOM; mỗi dòng kết thúc bằng CRLF.
  - Cột số: xuất nguyên giá trị, kể cả số âm, không định dạng; `null` ⇒ ô rỗng.
  - Cột chuỗi bắt đầu bằng `=`, `+`, `-`, `@`, tab hoặc CR ⇒ thêm tiền tố `'` để chống formula injection; `null` ⇒ ô rỗng.
  - Ô chứa `,`, `"`, LF hoặc CR ⇒ bọc trong `"`, và mỗi `"` bên trong được nhân đôi.

#### Wave 2 — Doanh thu & tài chính (R7.1)
E70 trả `{ tongQuan, chuoi[] }`.
- `tongQuan` chứa mọi chỉ số bên dưới, tính trên cả khoảng, cùng với `congNo` và `soSanhKyTruoc`.
- Mỗi phần tử `chuoi[]` chứa `doanhThu`, `doanhThuTheoLoai`, `thucThu`, `thuCoc`, `thuHoaDon`, `hoanCoc`, `soHoaDon`.

| Chỉ số | Định nghĩa |
|---|---|
| `doanhThu` | Σ `hoa_don.tong_tien` của hóa đơn `PAID`, gom theo ngày địa phương của `paid_at`. **Không tính:** hóa đơn `REVOKED`. Chỉ hóa đơn `UNPAID` mới bị thu hồi được (`InvoiceService`, D08/Q06). **Có tính:** hóa đơn thay thế đã PAID; hóa đơn 0 đ (cọc trả đủ) vì nó là PAID và có `paid_at`. |
| `doanhThuTheoLoai` | `{ spa, hotel, phuPhi }` = Σ `ct_hoa_don.thanh_tien` theo `loai_khoan` (`SPA`/`HOTEL`/`PHU_PHI`) của các hóa đơn trên. Tổng 3 phần = `doanhThu`, vì `tong_tien` là tổng các dòng **trước** khi trừ cọc. Doanh thu được ghi nhận khi hóa đơn PAID, không phải khi nhận cọc. |
| `thucThu` = `thuCoc` + `thuHoaDon` | Σ `giao_dich_thu.so_tien`, gom theo `xac_nhan_at`. Cột này NOT NULL, nên mọi dòng là tiền đã thu; bảng không có trạng thái hủy. `thuCoc` là dòng có `tien_coc_id`; `thuHoaDon` là dòng có `hoa_don_id`. Yêu cầu cọc `CHO_THU` chưa có dòng `giao_dich_thu` nên không được tính. |
| `hoanCoc` | Σ `hoan_coc.so_tien` có trạng thái `DA_HOAN`, gom theo `hoan_at`. |
| `congNo` | Chỉ có ở `tongQuan`. Là **ảnh chụp lúc gọi**, không phụ thuộc khoảng ngày: `{ tong: Σ con_phai_tra, soHoaDon }` của các hóa đơn `UNPAID`. |
| `soHoaDon`, `giaTriTrungBinh` | `soHoaDon` = số hóa đơn trong `doanhThu`. `giaTriTrungBinh = round(doanhThu / soHoaDon)`, tính theo đồng; `null` khi `soHoaDon = 0`. |

`doanhThu` và `thucThu` khác nhau có chủ đích: một bên theo hóa đơn, một bên theo dòng tiền. UI có tooltip giải thích điểm này. Cọc bị giữ lại không tách riêng (xem câu hỏi mở 5).

#### Wave 2 — Vận hành & booking (R7.2)
E71 trả `{ tongQuan, chuoi[], heatmap }`.
- **Hai mốc ngày** (UI ghi rõ từng mốc):
  - "Booking trong kỳ" = booking có `khung_gio.ngay` trong khoảng (**ngày hẹn**).
  - Riêng `bookingMoi` dùng **ngày tạo**.
- `chuoi[]` chứa các chỉ số đếm theo kỳ: `bookingMoi`, `soBooking`, `soNoShow`, `soHuy`, `soPet`, `tyLeNoShow`, `lapDaySlot`.
- `tongQuan` chứa mọi chỉ số tính trên cả khoảng, cùng `soSanhKyTruoc` cho `bookingMoi` (so phần `tong`), `soBooking`, `tyLeNoShow` và `tyLeHuy`.
- `bookingMoi` có dạng `{ public, quay, tong }`.

| Chỉ số | Định nghĩa |
|---|---|
| `bookingMoi` | Số booking theo ngày địa phương của `created_at`, tách `{ public, quay }`. `tao_boi_id` null ⇒ public. |
| `theoTrangThai` | Số booking trong kỳ theo `BookingState` hiện tại. Luôn đủ 5 trạng thái; trạng thái không có ⇒ 0. |
| `huyTheoLoai` | Số booking `CANCELLED` trong kỳ theo `loai_huy`: 4 loại, cộng mục `KHAC` cho `loai_huy IS NULL`. `KHAC` là đơn kết thúc vì mọi pet bị hủy qua E47 (`BillingSettlementHelper`). Ràng buộc: Σ `huyTheoLoai` = `theoTrangThai.CANCELLED`. |
| `tyLeNoShow` | `NO_SHOW / mauSo`, với `mauSo` = số booking trong kỳ trừ `STAFF_REJECTED`. Làm tròn 4 chữ số thập phân; `null` khi `mauSo = 0`. |
| `tyLeHuy` | `(CUSTOMER_CANCELLED + STAFF_CANCELLED) / mauSo`. Không tính `KHAC`, vì đó không phải hủy cả đơn từ đầu. |
| `lapDaySlot` | `{ theoSlot: Σ slot_da_dat / Σ tong_slot, theoPhut: Σ phut_da_giu / Σ tran_phut }`, tính trên các `khung_gio_dat_lich` có `ngay` trong kỳ. Mỗi tỷ lệ `null` khi mẫu bằng 0. |
| `heatmap` | Danh sách `{ thu: 1..7 (T2..CN), maCa, tenCa, soPet }`, tính trên cả khoảng (không theo kỳ). Luôn đủ 7 thứ × mọi ca đang hoạt động; ô không có pet ⇒ `0`. `soPet` = số `chi_tiet_don` khác `CANCELLED` của booking trong kỳ. |
| `soPet` | `chi_tiet_don` khác `CANCELLED` của booking trong kỳ, chia thành các nhóm loại trừ nhau. Đặt `hasHotel = loai_phong_id IS NOT NULL` và `hasSpa` = có `dich_vu_trong_don` trạng thái ≠ `HUY`. Khi đó `combo = hasHotel ∧ hasSpa`, `hotel = hasHotel ∧ ¬hasSpa`, `spa = ¬hasHotel ∧ hasSpa`; pet không thuộc nhóm nào ⇒ `khac`. |

#### Wave 3 — KPI nhân viên nâng cao (R7.3)
- E69 nhận thêm `nhom`. Khi đó mỗi nhân viên có thêm `chuoi[]`, mỗi phần tử gồm `{ kyTuNgay, kyDenNgay, soCaApproved, soPetHoanTat, phutDichVu, petTrenCa }`, gom theo quy tắc ở R7.0.
- Không truyền `nhom` ⇒ response giữ nguyên như Wave 1 (additive).
- `diemDanhGiaTb` chỉ xuất hiện khi có `nhom`; `null` khi nhân viên không có đánh giá nào trong kỳ, không ước lượng. Quy tắc (làm rõ theo quyết định TV1, chờ gán số D): mỗi đánh giá tính một lần cho mỗi nhân viên đang hoạt động là người phụ trách hiện tại (`chi_tiet_don.nhan_vien_id`) của ≥ 1 pet khác `CANCELLED` trong booking (đánh giá gắn pet/dịch vụ chỉ tính cho người phụ trách pet đó); ngày tính = ngày Việt Nam của `danh_gia.created_at` trong khoảng; trung bình đơn giản `so_sao`, làm tròn 2 chữ số half away from zero; tính mọi đánh giá, kể cả không hiển thị công khai.
- Không có `soLanChuyenNguoi` (lý do ở R3.6).

#### Wave 3 — Khách hàng & dịch vụ (R7.4)
E72 `GET /api/admin/reports/customers?tuNgay&denNgay` bỏ qua `nhom` (R7.0), chỉ trả tổng của cả khoảng.

"Trong kỳ" ở E72 dùng cùng phạm vi với R7.1: **hóa đơn PAID có `paid_at` trong khoảng**. Nhờ vậy số tiền ở E72 khớp `doanhThu` của E70.

| Chỉ số | Định nghĩa |
|---|---|
| `khachMoi` / `khachQuayLai` | Xét các khách (`khach_hang_id`) có ≥ 1 hóa đơn PAID trong kỳ. Khách "mới" là khách **không** có hóa đơn PAID nào trước `tuNgay`; còn lại là "quay lại". Tổng hai nhóm = số khách. |
| `topDichVu` | 10 mục nhiều lượt nhất. Gom theo `dich_vu_id` (dịch vụ lẻ) hoặc `combo_id` (combo); response có `loai: DICH_VU \| COMBO` và tên snapshot. Chỉ lấy dòng `dich_vu_trong_don` trạng thái ≠ `HUY` có dòng `ct_hoa_don` loại `SPA` thuộc hóa đơn trong kỳ. `doanhThu` = Σ `ct_hoa_don.thanh_tien` của các dòng đó. Thứ tự: `soLuot` giảm, rồi `doanhThu` giảm, rồi tên tăng. |
| `topKhach` | 10 khách. `tongTien` = Σ `tong_tien` hóa đơn PAID trong kỳ; `soLuot` = số hóa đơn đó. Thứ tự: `tongTien` giảm, rồi `soLuot` giảm, rồi `khach_hang_id` tăng. Tên và SĐT lấy từ `khach_hang`; SĐT được che. |
| `ruiRo` | Ảnh chụp lúc gọi: `{ warning, blocked, datNguongDeXuat }`, theo `muc_canh_bao` hiện tại và ngưỡng M2. |

#### Frontend (R7.5)
- **Màn Admin "Báo cáo"** (`/admin/reports`, import động, `meta: { capability: "REPORT_VIEW", title: "Báo cáo" }`), chia tab theo nhóm. Màn `/admin/dashboard` "Thống kê" hiện có giữ nguyên tên và vai trò (tổng quan nhanh, E37); menu đặt "Báo cáo" ngay dưới "Thống kê". Tab:
  - Wave 2: Doanh thu, Vận hành.
  - Wave 3: KPI, Khách hàng.
- **Thành phần dùng chung:**
  - Bộ lọc khoảng ngày, preset (7 ngày / 30 ngày / tháng này / quý này) và `nhom`.
  - `MetricCard` có so sánh kỳ trước.
  - Biểu đồ, bảng số liệu, nút "Xuất CSV".
  - Tooltip giải thích từng chỉ số.
- **Biểu đồ:**
  - PrimeVue `Chart` + `chart.js`, chỉ dùng line, bar, stacked bar, doughnut. `chart.js` là dependency **mới** của `frontend/package.json` (PrimeVue `Chart` không đóng gói sẵn); thêm ở S3-B3, TV1 duyệt.
  - Heatmap tự vẽ bằng CSS grid.
  - Màu theo [design system](../../design/design-system/petspa/MASTER.md).
- **A11y:**
  - Mỗi biểu đồ có `aria-label` và bảng số liệu tương ứng ngay bên dưới.
  - Tiền hiển thị bằng `formatCurrency`.
- **`AdminFinanceView`:** thay phần số liệu tài chính đang mock (`IS_MOCK_ENABLED`) bằng link "Xem báo cáo doanh thu". Các phần còn lại của màn giữ nguyên.

#### Acceptance
- **AC7.1 — Validation và quyền** (E69–E72):
  - Thiếu `tuNgay` ⇒ 400 `VALIDATION_FAILED`.
  - `nhom=nam` ⇒ 400 `VALIDATION_FAILED`.
  - `tuNgay > denNgay` ⇒ 400 `INVALID_DATE_RANGE`.
  - `nhom=ngay`: `soNgay` 93 ⇒ 400 `INVALID_DATE_RANGE`; `soNgay` 92 ⇒ 200.
  - `nhom=tuan` và `nhom=thang`: `soNgay` 366 ⇒ 200; 367 ⇒ 400 `INVALID_DATE_RANGE`. `nhom=tuan` với 93 ngày ⇒ 200.
  - E69 không gửi `nhom` (mặc định `ngay`) với 93 ngày ⇒ 400 `INVALID_DATE_RANGE`.
  - Thiếu `denNgay` ⇒ 400 `VALIDATION_FAILED`, `errors[0].field = "denNgay"`. `tuNgay=2026-13-01` ⇒ 400 `VALIDATION_FAILED`.
  - `tuNgay = 1999-12-31` ⇒ 400 `INVALID_DATE_RANGE`.
  - `tuNgay = denNgay` ⇒ 200; khoảng hoàn toàn ở tương lai ⇒ 200, doanh thu bằng 0.
  - Không có JWT ⇒ 401. Tài khoản STAFF gọi ⇒ 403; STAFF gọi **thiếu** `tuNgay` vẫn ⇒ 403 (không phải 400).
  - E72 gửi kèm `nhom=nam` ⇒ 200 (tham số bị bỏ qua).
- **AC7.2 — Doanh thu (E70)**, với fixture gồm:
  - hóa đơn A PAID có đủ dòng SPA, HOTEL, PHU_PHI;
  - hóa đơn B UNPAID bị REVOKED, cùng hóa đơn thay thế B′ đã PAID;
  - hóa đơn C UNPAID;
  - hóa đơn D 0 đ đã PAID (cọc trả đủ);
  - 1 yêu cầu cọc đã thu (có dòng `giao_dich_thu`) và 1 yêu cầu cọc `CHO_THU` (chưa có dòng nào);
  - 1 hoàn cọc `DA_HOAN` và 1 hoàn cọc `CHO_HOAN`.

  Kết quả phải khớp số tính tay:
  - `doanhThu` = A + B′ + D, không gồm B;
  - Σ `doanhThuTheoLoai` = `doanhThu`;
  - `thuCoc` và `thuHoaDon` tách đúng;
  - `hoanCoc` chỉ gồm khoản `DA_HOAN`;
  - `congNo` chỉ gồm C;
  - `soHoaDon = 3`, và `giaTriTrungBinh` khớp.
- **AC7.3 — Gom kỳ:**
  - Hóa đơn có `paid_at` = 17:30 UTC ngày X ⇒ thuộc ngày VN X+1 (00:30 giờ VN).
  - Kỳ không có dữ liệu ⇒ số đếm là `0`, `giaTriTrungBinh = null`.
  - `nhom=tuan` với `tuNgay` là thứ Tư ⇒ kỳ đầu là thứ Tư → Chủ nhật, các kỳ sau bắt đầu thứ Hai.
  - `nhom=tuan` cho thứ Tư → thứ Sáu tuần sau ⇒ 2 kỳ, kỳ cuối là thứ Hai → thứ Sáu (bị cắt ở `denNgay`); `chuoi[]` tăng dần theo `kyTuNgay`.
  - `nhom=thang` cho 01/03–31/03 ⇒ `soSanhKyTruoc` so với 01/02–28/02 (`kyTruocTuNgay`/`kyTruocDenNgay` đúng như vậy).
  - `nhom=ngay` cho 01/03–31/03 (năm không nhuận) ⇒ kỳ trước là 29/01–28/02 (31 ngày liền trước).
  - Kỳ trước bằng 0 ⇒ `phanTramThayDoi = null`. Hiện tại 112, kỳ trước 100 ⇒ `phanTramThayDoi = 0.12`.
  - `denNgay` là hôm nay ⇒ `kyChuaKetThuc = true`.
  - `congNo`, `ruiRo` và các phần tử `chuoi[]` không có `soSanhKyTruoc`.
- **AC7.4 — Vận hành (E71)**, với fixture gồm:
  - mỗi `loai_huy` một booking, cộng 1 booking `CANCELLED` có `loai_huy` null;
  - 1 booking STAFF_REJECTED;
  - 1 booking public và 1 booking tạo ở quầy;
  - 2 khung giờ có số slot khác nhau;
  - 3 pet thuộc 3 nhóm Spa, Hotel, Combo; pet Combo có thêm 1 dịch vụ HUY.

  Kết quả phải đúng:
  - `huyTheoLoai.KHAC = 1`, và Σ `huyTheoLoai` = `theoTrangThai.CANCELLED`;
  - `tyLeNoShow` và `tyLeHuy` loại STAFF_REJECTED khỏi mẫu số;
  - `bookingMoi.public` và `bookingMoi.quay`;
  - cả 2 tỷ lệ của `lapDaySlot`;
  - `heatmap` đủ 7 × số ca đang hoạt động, ô trống = 0;
  - `soPet.spa`, `soPet.hotel`, `soPet.combo` mỗi nhóm = 1.

  Khoảng không có booking ⇒ các tỷ lệ là `null`, không lỗi.
- **AC7.5 — KPI theo kỳ (E69):**
  - Không có `nhom` ⇒ response giống Wave 1 (so bằng snapshot).
  - `nhom=tuan` ⇒ `chuoi` đủ số tuần, và Σ `soPetHoanTat` trong `chuoi` = tổng của cả khoảng.
  - Chưa có review ⇒ `diemDanhGiaTb = null`.
- **AC7.6 — Khách hàng & dịch vụ (E72):**
  - Khách có hóa đơn PAID đầu tiên trong kỳ ⇒ `khachMoi`; khách đã có hóa đơn PAID trước kỳ ⇒ `khachQuayLai`.
  - `topDichVu` không đếm dòng HUY; combo có `loai = COMBO`; khi hòa thì thứ tự đúng quy tắc.
  - `topKhach`: `tongTien` khớp E70. `PhoneMask` (unit test): `0901234567` ⇒ `090****567`; `+84901234567` ⇒ `090****567`; SĐT 5, 6, 7 hoặc 8 chữ số ⇒ `****`; `null` ⇒ `null`.
  - JSON của E72 không có khóa `email` và không chứa ký tự `@`.
  - Khoảng không có hóa đơn ⇒ `topDichVu = []`, `topKhach = []`.
  - `ruiRo` khớp số khách theo từng mức.
- **AC7.7 — Tab Doanh thu (Vitest):**
  - Render `MetricCard` (có so sánh kỳ trước) và bảng số liệu từ fixture.
  - Đổi preset ⇒ gọi API với đúng `tuNgay`/`denNgay`.
  - CSV có BOM, header tiếng Việt, dòng kết thúc CRLF.
  - `utils/csv.js` (unit test): cột chuỗi `=SUM(A1)`, `-abc`, `+84…`, `@x` có tiền tố `'`; cột số `-5` và `-0.05` **không** có tiền tố; `null` ⇒ ô rỗng; ô có dấu phẩy hoặc xuống dòng được quote; `a"b` ⇒ `"a""b"`.
- **AC7.8 — A11y, bundle và Finance (Vitest + build):**
  - Mỗi biểu đồ có `aria-label` và bảng số liệu; giá trị `null` hiện "—" trong bảng.
  - `npm run build` cho thấy `chart.js` nằm trong chunk riêng của route Báo cáo.
  - `AdminFinanceView` không còn số liệu mock tài chính và có link sang tab Doanh thu.
- **AC7.9 — Hiệu năng** (đo thủ công, ghi ở bước verify của wave): E70 và E71 với khoảng 92 ngày trên dữ liệu demo phản hồi server < 500 ms, đã gồm truy vấn kỳ trước.
- **AC7.10 — Không thêm hạ tầng analytics:** diff của Wave 2/3 không có migration mới (ngoài Schema Amendment S3-00), không có bảng/view/cache báo cáo. Kiểm bằng review PR và `git diff --stat backend/src/PetSpa.Api/Migrations`.

### Clarification Catalog/E32 (12/12/2026, đã duyệt)

E30b/E31a/E31b giữ invariant combo active: ít nhất một thành phần, mọi service tồn tại/active, đủ 4 size/giá. Combo active vi phạm ⇒400 VALIDATION_FAILED field maDichVu; tắt service thuộc active combo ⇒409 INVALID_TRANSITION. Draft inactive có thể giữ service inactive. Serialize mutation liên quan trước đọc collection; hai PATCH hợp lệ đều 200 và kết thúc ở đúng một tập request, audit/replay riêng. Bao phủ race create/reactivate/replace với tắt service ở cả hai thứ tự, gồm PostgreSQL waiter thật.

Trước mở bán, audit read-only combo active cũ; Admin sửa/tắt qua E31b hoặc giữ bán liên quan chưa mở, không migration sửa dữ liệu hay ghi lại snapshot booking. E32 áp biên hiện hành cho pet chưa check-in kể cả booking cũ, giữ bảng giá snapshot theo mã size. Khi thay giá/dịch vụ cần xác nhận SIZE_THUC_TE/THU_GON hiện hành; không tự cập nhật tiền/size cũ hoặc invoice PAID, không thêm lịch sử biên cân. Fallback legacy thiếu/hỏng snapshot ngoài phạm vi đổi chính sách. Chi tiết COR-01…10 và ví dụ 8kg M200000/L300000 ở [amendment](2026-12-12-sprint3-integration-corrections-design.md).
## 5. Tổng hợp thay đổi dữ liệu & API

| Loại | Thay đổi | Module |
|---|---|---|
| Bảng mới | `email_outbox` (DDL ở M1) | M1 |
| Cột mới | `khach_hang.muc_canh_bao varchar(10) not null default 'NONE'` check ∈ `NONE, WARNING, BLOCKED`; `ly_do_canh_bao varchar(500) null`; `canh_bao_boi_id integer null` FK `nhan_vien(id) ON DELETE RESTRICT`; `canh_bao_at timestamptz null` | M2 |
| Seed | quyền `CUSTOMER_RISK_MANAGE`, `REPORT_READ` (grant ADMIN hiện có); `CUSTOMER_RISK_THRESHOLD` = JSON số `2` khi có ADMIN. Actor cho grant/config: `ORDER BY is_active DESC, id LIMIT 1` trong tập ADMIN. Không có ADMIN: chỉ chèn hai quyền, không grant/config; reader S3-R1 fallback `2` theo R2.3. Seed ở `DbInitializer` **và** migration SQL idempotent; seeder không chạy Production (R7.0). | M2, M3, M7 |
| Route mới | E67, E68 (risk), E69 (KPI). E65/E66 giữ số hiệu, dời Wave 3. E70, E71 (báo cáo, Wave 2); E72 (Wave 3) | M2, M3, M7 |
| Dependency mới | Frontend `chart.js` (MIT, ~70 KB gzip; chỉ trong chunk route Báo cáo). Backend không thêm package | M7 |
| Field additive | E14 `taiViec/diemGoiY/lyDo/laGoiY`; E27 `soPetDuocGan`; BookingPet `tenLoaiPhong/tenCa/gioBatDauCa/gioKetThucCa/mocCuoiCa/canhBao`; Booking nội bộ `canhBao` | M2–M5 |
| Ngữ nghĩa đổi | `emailDelivery` thêm `QUEUED` (D21 thay M2-14) | M1 |
| Mã lỗi mới | `BOOKING_NOT_ALLOWED` 403, `TOO_MANY_PENDING` 429 | M2 |

**Schema Amendment:** đây là thay đổi schema đầu tiên sau khi đóng băng 33 bảng, nên đi theo [Schema Amendment Protocol](../../plans/sprint-1-core-plan.md) mục 5.1. Cụ thể là nhánh `schema/amend-*` do Tech Lead tạo từ `develop`, PR cần ≥ 2 approve. Lý do không dùng được cột hiện có:
- outbox cần trạng thái/retry riêng cho từng email;
- mức cảnh báo phải đọc được ở E04 mà không cần join lịch sử.

Một migration duy nhất `Sprint3EnterpriseReadiness` (1 bảng + 4 cột), tạo bằng direct endpoint Neon theo AGENTS.md và chạy thử trên DB test trước. Cùng PR, cập nhật [system-design](../../design/system-design.md) ERD 4.11 và dictionary (33 → 34 bảng).

**api-contract cần sửa** (mỗi PR sửa phần nó chạm):
- registry E65–E72;
- tổng số operation ở mục 7 (71 → 74 trong Wave 1, +2 khi có E70/E71, +1 khi có E72, +2 khi có E65/E66);
- mã lỗi mục 1, thứ tự lỗi 401 → 403 → 400 của báo cáo, và ngoại lệ 92 ngày (R7.0);
- quy ước che SĐT `PhoneMask` ở mục 4;
- đoạn M2-14;
- các dòng `emailDelivery`.

## 6. Alternatives considered

| Vấn đề | Phương án bị loại | Lý do loại |
|---|---|---|
| Email | Giữ gửi đồng bộ, thêm sự kiện | Mỗi thao tác quầy chờ SMTP tới 8s; lỗi SMTP mất email vĩnh viễn; không thể nhắc 24h. Người dùng chọn outbox (D21). |
| Email | Message broker (RabbitMQ/Hangfire) | Thêm hạ tầng/dependency cho ~50 booking/ngày; bảng outbox + `BackgroundService` đủ và đã có tiền lệ `DepositExpiryBackgroundService`. |
| Email | Gửi trực tiếp trong `Task.Run` sau commit | Mất email khi process restart, không retry, khó test. |
| Email | Dồn `SERVICES_CHANGED` bằng đổi `dedupe_key` sau khi gửi (v1) | Mất cập nhật khi bản đang `SENDING`, kẹt vĩnh viễn khi `DEAD` (EGM B1). Thay bằng partial unique index. |
| Email | Màn Admin outbox trong Wave 1 | D21 chỉ yêu cầu outbox + retry; dời Wave 3 để giữ tiến độ (EGM M3). |
| Blacklist | Bảng `canh_bao_khach_hang` riêng có lịch sử | Lịch sử đã có ở `audit_log`; một khách chỉ có một mức hiệu lực ⇒ cột trên `khach_hang` đơn giản hơn, ít join ở E04/E06. |
| Blacklist | Tự động BLOCK theo ngưỡng | Rủi ro chặn nhầm khách thật (no-show do sự cố); người dùng chọn chỉ đề xuất (D22). |
| Assignment | Tự gán khi check-in | Người dùng chọn gợi ý (D23); tự gán khó giải thích khi sai, xung đột với kỹ năng thực tế chưa mô hình hóa. |
| Assignment | Solver tối ưu (ILP) toàn ca | Quá mức cho 3–4 nhân viên; heuristic theo tải giải thích được. |
| Assignment | Hệ số điểm lưu trong `cau_hinh_he_thong` | Không có màn chỉnh, 3–4 nhân viên; hằng số trong code dễ test hơn (EGM M5). |
| Lịch | FullCalendar/vue-cal | Thêm dependency + license/CSS xung đột Tailwind/PrimeVue; nhu cầu chỉ là lưới tuần/tháng tĩnh. Đánh giá lại nếu cần kéo-thả. |
| Báo cáo | Bảng tổng hợp theo ngày (snapshot/ETL) | Dữ liệu ~50 booking/ngày, truy vấn trực tiếp đủ nhanh; bảng tổng hợp cần đồng bộ khi hóa đơn bị thu hồi hoặc booking đổi trạng thái — dễ lệch. D25 giữ aggregate theo yêu cầu. |
| Báo cáo | Tự vẽ SVG như `TrendChart.vue` | Cần line/bar/stacked/doughnut + tooltip + responsive cho 4 nhóm; tự vẽ tốn công và khó a11y đồng đều. Người dùng chọn `chart.js` (D25). |
| Báo cáo | ApexCharts/ECharts | Nặng hơn và không có wrapper PrimeVue sẵn; `chart.js` đủ cho các loại biểu đồ cần dùng. |
| Báo cáo | Xuất xlsx ở backend | Thêm package + endpoint; CSV có BOM mở được bằng Excel. |
| Care UI | Giữ danh sách, chỉ thay mã bằng tên | Không giải quyết "dễ quan sát": nhân viên vẫn phải đọc từng dòng để biết pet nào đang chờ. |

## 7. Risks & mitigations

| Rủi ro | Ảnh hưởng | Giảm thiểu |
|---|---|---|
| Email gửi lặp (at-least-once) | Khách nhận 2 email | `dedupe_key`; khóa `SENDING` + `khoa_den`; chấp nhận hiếm, ghi trong contract. |
| Worker chạy nhiều instance | Gửi trùng | `FOR UPDATE SKIP LOCKED`; AC1.9, theo mẫu `DepositExpiryConcurrencyTests`. |
| Email `DEAD` không ai thấy (chưa có màn outbox) | Khách không nhận thông báo | Log `EmailOutboxDead`; booking hiện `emailDelivery = FAILED` ở màn quầy để nhân viên báo khách; màn outbox ở Wave 3. |
| Bảng outbox lớn dần | Chậm truy vấn | Index `(trang_thai, gui_luc_som_nhat)`; *Đề xuất* dọn bản SENT > 90 ngày (Wave 3). |
| Lộ trạng thái blacklist qua Public | Quyền riêng tư / bị lách | Message chung; không trả lý do/mức; không có `canhBao` ở response Public. |
| Chặn nhầm khách thật | Mất khách | Chỉ Admin, bắt buộc lý do, audit, đặt quầy vẫn được. |
| Gợi ý phân công sai lệch (phút snapshot ≠ thực tế) | Phân công kém | Hiển thị lý do + số liệu thô; người quyết định. |
| KPI `soPetHoanTat` xấp xỉ theo người phụ trách hiện tại | Lệch khi pet bị chuyển người sau READY | Ghi rõ trên màn KPI; hiếm vì đổi người sau READY ít xảy ra. |
| Rate limiter IP sau proxy/NAT | Chặn nhầm nhiều khách cùng mạng | Dùng `X-Forwarded-For` chỉ khi cấu hình proxy tin cậy; giới hạn đủ rộng; giới hạn theo SĐT là chính. |
| Schema đóng băng / làm việc nhóm | Conflict với nhánh khác | Một migration qua Schema Amendment Protocol, merge đầu tiên trong Wave 1. |
| PII trong email/log | Lộ dữ liệu | Không log nội dung email hay SĐT đầy đủ; `payload` không chứa ghi chú nội bộ; link email không chứa SĐT. |
| Phạm vi 2–4 tuần | Không kịp Wave 3 | D24: Wave 3 là tùy chọn, ghi follow-up rõ ràng. |
| Số liệu báo cáo sai/lệch với màn tài chính | Admin mất tin vào báo cáo | Định nghĩa chỉ số trong spec M7 + fixture tính tay (AC7.2, AC7.4); tooltip giải thích chỉ số trên UI. |
| Truy vấn báo cáo chậm khi dữ liệu lớn | Màn Báo cáo treo | Giới hạn khoảng ngày; đo AC7.9; thêm index qua amendment riêng nếu `EXPLAIN` cần. |
| `chart.js` làm nặng bundle | Màn Public/Staff tải chậm | Import động theo route (AC7.8). |

## 8. Kiểm thử

- Backend xUnit (`WebApplicationFactory<Program>`, Postgres test DB như hiện tại): mỗi AC backend ở trên là ít nhất một test. Dùng `FakeEmailSender` ghi nhận và giả lỗi, có test concurrency 2 worker, test idempotency theo `requestId`.
- Frontend Vitest: các AC frontend ở M4–M6.
- Thủ công: mở rộng [kịch bản demo Sprint 2](../../plans/2026-11-25-sprint2-demo-scenarios.md) cho Sprint 3. Thử SMTP thật trên sandbox (Mailtrap), không dùng SMTP production khi test.
- Lighthouse và đo hiệu năng roster theo AC6.1, AC4.5; ghi kết quả ở S3-W1.

## 9. Câu hỏi mở (không chặn Wave 1)

1. Ngưỡng đề xuất blacklist N = 2 trong 90 ngày? (*Đề xuất*, cấu hình được.)
2. "Hủy muộn" để tính rủi ro = hủy < 24h trước ca? (*Đề xuất*.)
3. Có cần email nhắc đón pet khi Hotel trả phòng không? Mặc định: chỉ nhắc ca bắt đầu.
4. KPI `tyLeDungHan` dùng `MocCuoiCa` có đúng kỳ vọng của giảng viên không? Có thể thay bằng thời lượng dịch vụ snapshot.
5. **Đã chốt (2026-12-11, người dùng đồng ý đề xuất):** Wave 2 không tách cọc bị giữ lại (khách hủy muộn/no-show) thành chỉ số riêng; xem qua `thucThu − hoanCoc`.
6. **Đã chốt (2026-12-11, người dùng đồng ý đề xuất):** doanh thu ghi nhận theo ngày thanh toán hóa đơn (`paid_at`), khớp sổ thu tiền.
