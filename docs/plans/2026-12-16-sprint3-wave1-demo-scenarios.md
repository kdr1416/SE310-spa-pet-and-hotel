# Kịch Bản Demo & Kiểm Thử Live — Sprint 3 Wave 1 (PetSpa & Hotel)

**Phạm vi:** 6 nhóm tính năng Wave 1 (`S3-00`, `S3-N1..N3`, `S3-R1..R2`, `S3-A1..A2`, `S3-U0..U3`) theo [Spec Sprint 3](../superpowers/specs/2026-12-03-sprint3-enterprise-readiness-design.md) và [API Contract](../design/api-contract.md).  
**Cài đặt khởi động:** Dùng cùng quy trình khởi động Live Full-Stack (`VITE_USE_MOCK_API=false`, Backend `http://localhost:5022`, Frontend `http://localhost:5173`) tại [2026-11-25-sprint2-demo-scenarios.md](2026-11-25-sprint2-demo-scenarios.md).

---

## Kịch bản 1 — Email Outbox & Nhắc lịch 24h (M1: `S3-N1`, `S3-N2`, `S3-N3`)

**Mục tiêu:** Chứng minh đặt lịch/dời lịch/hủy/đổi dịch vụ không chặn bởi SMTP đồng bộ (D21), gửi email qua `email_outbox` với retry/dedupe và nhắc lịch tự động trước 24h.

1. **Đặt lịch Public (`E04`):** Mở `/booking`, tạo đơn hợp lệ bằng email thật.
   - **Kỳ vọng:** Response `201` trả nhanh với `emailDelivery = "QUEUED"` (không chờ SMTP); bảng `email_outbox` có dòng `BOOKING_CREATED`. Sau khi `EmailOutboxWorker` xử lý thành công, `emailDelivery` chuyển thành `"SENT"` và email HTML + text tới hộp thư.
2. **Dời lịch (`E13`) & Đổi dịch vụ phát sinh (`E20`/`E21`/`E22`/`E47`):**
   - Dời lịch từ màn nội bộ (`E13`) → tạo dòng outbox `BOOKING_RESCHEDULED` kèm giờ mới.
   - Thêm/chỉnh 2 dịch vụ phát sinh trong vòng 10 phút → dồn thành 1 email `SERVICES_CHANGED` (dedupe window 10 phút).
3. **Hủy đơn (`E09`/`E12`):** Hủy một đơn đang hoạt động → tạo dòng outbox `BOOKING_CANCELLED` kèm lý do và thông tin cọc (nếu có).
4. **Nhắc lịch 24h (`S3-N3`):** Với đơn `CONFIRMED` có lịch hẹn sau ~24 giờ, `ReminderScheduler` (chu kỳ 15 phút) enqueue 1 dòng `REMINDER_24H` duy nhất cho cặp `(don_dat_lich_id, ngay, ca)`; quét lặp lại không tạo bản sao và giữ nguyên `emailDelivery = "SENT"` sau khi đã gửi.

---

## Kịch bản 2 — Quản trị rủi ro khách hàng & Chống spam (M2: `S3-R1`, `S3-R2`)

**Mục tiêu:** Chứng minh luồng gắn/gỡ cảnh báo `WARNING`/`BLOCKED` theo quyết định **D22** (gộp danh tính theo SĐT theo D10), chặn Public đặt lịch cho khách `BLOCKED` nhưng vẫn cho phép đặt tại quầy, và giới hạn chống spam.

1. **Màn hình Admin "Khách cần lưu ý" (`/admin/customer-risk`, `E67`/`E68`):**
   - Đăng nhập `admin`, mở tab **Đề xuất (`SUGGESTED`)** xem khách đạt ngưỡng vi phạm trong 90 ngày (≥ 2 lần `NO_SHOW` hoặc hủy muộn < 24h).
   - Chọn gắn mức **`WARNING`** kèm lý do bắt buộc → kiểm tra tab **Đang cảnh báo (`FLAGGED`)** hiển thị khách với SĐT rút gọn (`090****567`) và bảng `audit_log` ghi 1 dòng `CUSTOMER_RISK_SET`.
   - Thử bấm xác nhận gắn/gỡ khi để trống lý do → dialog chặn xác nhận (R6.4 / AC6.4).
2. **Chặn khách `BLOCKED` tại Public (`E04`) vs Quầy (`E05`):**
   - Nâng mức khách sang **`BLOCKED`** (nhập lý do) → mở `/booking` (Public) đặt bằng SĐT đó → nhận `403 BOOKING_NOT_ALLOWED` (thông báo chung, không giữ slot).
   - Đăng nhập `staff`/`admin`, tạo đơn tại quầy (`E05`) cho cùng SĐT → tạo đơn thành công (`201`) kèm badge cảnh báo **`BLOCKED`** hiển thị trên booking và tra cứu nội bộ (`E06`/`E10a`/`E38`), trong khi `/tracking` Public (`E08` — *lưu ý: `AC2.5` trong spec ghi nhầm mã cũ `E07`*) **không** lộ `canhBao`.
3. **Chống spam Public (`S3-R2`):**
   - Tạo 3 đơn `PENDING` liên tiếp cùng 1 SĐT qua `/booking` → thành công; đơn thứ 4 cùng SĐT qua `/booking` bị chặn `429 TOO_MANY_PENDING` (đặt tại quầy `E05` không bị chặn).
   - Vượt hạn mức IP (10 req/giờ cho `E04`, 5 req/giờ cho `E50`) → `429 RATE_LIMITED` kèm header `Retry-After`.

---

## Kịch bản 3 — Phân công KTV thông minh & KPI nhân viên (M3: `S3-A1`, `S3-A2`, `S3-U3`)

**Mục tiêu:** Chứng minh đề xuất nhân viên theo tải thực tế trong ca và theo dõi KPI nhân viên theo khoảng ngày.

1. **Gợi ý phân công khi Check-in (`E14` → `E15`) & Đổi KTV (`E16`):**
   - Mở chi tiết một đơn sắp check-in hoặc đang chăm sóc, mở dropdown chọn KTV (`AssigneeSelect`).
   - **Kỳ vọng:** Hiển thị thanh tải công việc trong ca, badge **"Đề xuất"** cho KTV điểm cao nhất, danh sách tối đa 3 lý do (vd: *"Chưa giữ pet nào trong ca"*, *"Ít việc nhất 7 ngày qua"*), và nút **"Gán người đề xuất"** chọn sẵn để nhân viên bấm xác nhận.
2. **Màn hình Admin "KPI nhân viên" (`/admin/staff-kpi`, `E69`):**
   - Chọn khoảng ngày hợp lệ (≤ 92 ngày) → hiển thị bảng KPI cho các nhân viên `active`: số ca `APPROVED`, số pet hoàn tất, phút dịch vụ (đã loại dịch vụ `HUY`), `pet/ca` (`null` khi 0 ca) và tỷ lệ đúng hạn (`ReadyAt ≤ MocCuoiCa`, bỏ pet chỉ Hotel).
   - Tài khoản `staff` gọi `E69` bị chặn `403 FORBIDDEN`.

---

## Kịch bản 4 — Lịch làm việc trực quan & Roster Admin (M4: `S3-A2`, `S3-U2`)

**Mục tiêu:** Chứng minh trải nghiệm xem lịch tuần/tháng cho Staff và bảng Roster duyệt nhanh / cảnh báo thiếu người cho Admin.

1. **Staff "Lịch của tôi" (`/staff/dashboard`):**
   - Đăng nhập `staff`, kiểm tra thẻ **"Ca sắp tới"** chỉ hiển thị tối đa 3 ca `APPROVED` sắp diễn ra (bỏ ca đã qua và ca `PENDING`).
   - Chuyển đổi chế độ **Tuần** (mặc định) ↔ **Tháng**; mỗi ô ca hiển thị tên ca, giờ, nhãn trạng thái tiếng Việt (màu + chữ) và `soPetDuocGan`.
2. **Admin Roster (`/admin/staff-schedule`):**
   - Đăng nhập `admin`, chọn chế độ **14 ngày** (`roster-span-14`) → mở DevTools Network xác nhận chỉ gửi **1** request `GET /api/internal/work-schedule` cho cả 14 ngày (AC4.5).
   - Kiểm tra ô ca đang mở nhưng có 0 nhân viên `APPROVED` hiển thị cảnh báo **"Thiếu người"**.
   - Bấm **Duyệt** trên ô `PENDING` → gọi `E29` cập nhật trạng thái tại chỗ không reload trang; bấm **Từ chối** mở dialog yêu cầu nhập lý do bắt buộc.
   - Dùng bàn phím `Tab` + `Enter` trên nút tuần trước / tuần sau để điều hướng khoảng ngày.

---

## Kịch bản 5 — Bảng chăm sóc thú cưng (M5: `S3-U1`)

**Mục tiêu:** Chứng minh màn `/staff/care-tasks` hiển thị trực quan theo cột trạng thái và không lộ ID kỹ thuật.

1. Đăng nhập `staff` (hoặc `admin`), mở `/staff/care-tasks`.
2. Kiểm tra bố cục bảng theo trạng thái gồm **4 cột thường trực** (*Chờ làm* `WAITING`, *Đang làm* `IN_PROGRESS`, *Tạm dừng* `PAUSED`, *Sẵn sàng bàn giao* `READY`) và **1 cột tùy chọn** (*Chờ tiếp nhận* `NOT_ARRIVED`, chỉ hiển thị khi dữ liệu có pet ở trạng thái `NOT_ARRIVED`), cùng nút chuyển đổi sang chế độ **Danh sách**, lọc **"Của tôi" / "Tất cả"** (Admin), lọc theo ca.
   - *Ghi nhận khoảng cách với `R5.1`:* Spec `R5.1` nêu 5 cột gồm *Chờ tiếp nhận*, trong khi runtime `E38` theo `api-contract.md` chỉ trả 4 trạng thái sau check-in (`WAITING`/`IN_PROGRESS`/`PAUSED`/`READY`), nên cột `NOT_ARRIVED` không xuất hiện với dữ liệu `E38` tiêu chuẩn (giữ nguyên contract `E38`, không tự mở rộng ở `S3-W1`).
3. Trên mỗi thẻ pet (`CarePetCard`):
   - Có đủ: tên pet + loài + size, tên khách + 4 số cuối SĐT, chip tên dịch vụ theo loại Spa/Hotel/Combo, tên loại phòng (nếu Hotel), tên ca + giờ, KTV phụ trách, thời gian còn lại tới `MocCuoiCa`, và badge cảnh báo khách (nếu có).
   - **Không** hiển thị ID số dạng `#<số>` hay tên field kỹ thuật (`maChiTiet`, `maLoaiPhong`, `maCa`).
4. Thực hiện một hành động chăm sóc (vd: Bắt đầu / Tạm dừng kèm lý do / Tiếp tục) ngay trên thẻ → thẻ chuyển sang cột tương ứng không reload trang.

---

## Kịch bản 6 — UI/UX nền tảng & A11y (M6: `S3-U0`, `S3-W1`)

**Mục tiêu:** Xác nhận nhãn tiếng Việt đồng nhất trên các màn live, trạng thái loading/empty/error nhất quán và khả năng hiển thị tốt trên màn hình `768px`.

1. Kiểm tra các màn live (`/booking`, `/tracking`, `/staff/care-tasks`, `/staff/dashboard`, `/admin/staff-schedule`, `/admin/customer-risk`, `/admin/staff-kpi`): không còn mã enum thô (`WAITING_CHECKIN`, `PENDING`, `IN_PROGRESS`...).
2. Thu hẹp chiều rộng trình duyệt về **`768px`** trên `/staff/care-tasks` và `/staff/dashboard`: giao diện không vỡ layout, thao tác được toàn bộ bộ lọc và thẻ chính.
3. Đối chiếu kết quả đo Lighthouse Accessibility (≥ 90 trên cả 5 màn, gồm 768px cho Care tasks và Lịch của tôi) và Roster performance (< 300ms) tại [requirements-traceability.md](../design/requirements-traceability.md).
