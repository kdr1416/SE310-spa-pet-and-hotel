# Kế Hoạch Nối Các Cụm Luồng Sprint 2 Lên Frontend (Test Live Full-Stack)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan cluster-by-cluster. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Nối toàn bộ 29 API Sprint 2 lên Frontend (`VITE_USE_MOCK_API=false`) theo 5 cụm nghiệp vụ độc lập + 1 cụm phân quyền đơn giản (và bổ sung `phuPhi: Fee[]` vào `BookingResponse` phía Backend cho Cụm 4), đảm bảo hoàn thành cụm nào là kiểm thử live End-to-End ngay cụm đó với cơ sở dữ liệu PostgreSQL (Neon), Supabase Storage (private bucket + Signed URL) và MailKit Gmail SMTP.

**Architecture:** Giữ nguyên kiến trúc Hybrid Routing của Frontend (`operationClient.js` → `phase2Adapter.js` / `sprint1Adapter.js`), bổ sung `adapterHelpers.js` (module tiện ích độc lập, không refactor `sprint1Adapter.js`) và `sprint2Adapter.js` tập trung toàn bộ mapping DTO + multipart + `requestId` UUID cho Sprint 2. Các màn hình mới/mở rộng tách theo chế độ `IS_MOCK_ENABLED` để bảo toàn chế độ mock, đồng thời không bao giờ fallback sang `mockCall` khi API live trả lỗi.

**Tech Stack:** Vue 3 (Composition API), Pinia, PrimeVue 4, Axios (`httpClient.js`), `useSpaCommand` (idempotency retry), Vitest + `@vue/test-utils`; .NET 9 Web API + EF Core + xUnit (chỉ cập nhật nhỏ ở Cụm 4 cho `BookingResponse.PhuPhi`).

**Spec:**
- API Contract (Single Source of Truth): `docs/design/api-contract.md`
- Business Decisions: `docs/requirements/scope-and-decisions.md` (`D01–D19`, `M2-01..M2-15`)

---

## Problem Statement

Backend trên nhánh `develop` đã hoàn tất toàn bộ 15 API Sprint 1 và 29 API Sprint 2 (+ `E38, E62, E64`) cùng hạ tầng Staging (PostgreSQL Neon, Supabase Storage, MailKit SMTP). Tuy nhiên, Frontend hiện mới nối live cho 15 API Sprint 1 (`sprint1Adapter.js`) và 4 API đọc Spa Phase 2 (`phase2Adapter.js`); toàn bộ các nghiệp vụ Sprint 2 (Hotel/Combo, đơn tại quầy, tra cứu khách/thú cưng, chăm sóc Combo/phát sinh, cọc 30%/hoàn cọc, ngoại lệ bàn giao, phụ phí, thu hồi hóa đơn, lịch làm việc) đang bị chặn trong `unsupportedDemoActions` hoặc chạy trên dữ liệu mock, khiến đội ngũ chưa thể kiểm thử luồng live End-to-End trên trình duyệt.

## Goals & Non-Goals

**Goals:**
- Nối live toàn bộ 29 API Sprint 2 theo 6 cụm độc lập, kiểm thử được ngay trên trình duyệt sau mỗi cụm.
- Đảm bảo tính nhất quán dữ liệu trước hóa đơn cho phụ phí (`E22a–c`) bằng cách bổ sung `phuPhi: Fee[]` vào `BookingResponse` (`E10b`) phía Backend.
- Đảm bảo 100% mutation giữ nguyên `requestId` (UUID) khi retry và mọi thành phần mới đều có kiểm thử tự động (Vitest / xUnit).

**Non-Goals:**
- Không triển khai CRUD tài khoản nhân viên hoặc màn hình phân quyền động (`E53`, `E60`); sử dụng các tài khoản bootstrap sẵn (`Admin`, `Staff1`, `Staff2`) qua `E01 /api/auth/login`.
- Không refactor `sprint1Adapter.js` hoặc thay đổi kiến trúc mock hiện có.
- Không triển khai cấu hình hệ thống Admin (`E30–E34`, `E56–E59`, `E63`) hay đánh giá khách hàng (`E35–E36`) trong phạm vi kế hoạch này.

## Alternatives Considered

| Quyết định | Phương án đã chọn | Phương án thay thế đã cân nhắc | Lý do chọn |
|---|---|---|---|
| **Tổ chức tầng adapter** | Thêm `sprint2Adapter.js` + `adapterHelpers.js` độc lập | Tách lại toàn bộ thành adapter theo domain (`bookingAdapter`, `billingAdapter`, `scheduleAdapter`) | Giữ đồng nhất với `sprint1Adapter.js` và `phase2Adapter.js` đang hoạt động ổn định, không đụng vào 522 dòng mã Sprint 1 đã được kiểm thử. |
| **Chế độ Live vs Mock ở UI** | Tách component bằng cờ `IS_MOCK_ENABLED` (giống `BookingWorkspace.vue`) | Dùng Mock Service Worker (MSW) giả lập HTTP ở tầng mạng | Dự án đã có sẵn `mockRepository.js` và bộ test dựa trên `IS_MOCK_ENABLED`; không thêm dependency mới hay viết lại toàn bộ mock layer. |
| **Vòng đời phụ phí trước hóa đơn (`E22a–c`)** | Bổ sung `phuPhi: Fee[]` vào `BookingResponse` (`E10b`) phía Backend | Giữ danh sách phụ phí trong state tạm của Vue component | Tránh mất danh sách phụ phí khi tải lại trang trước lúc lập hóa đơn (`E23`), đảm bảo thao tác sửa (`E22b`) và hủy (`E22c`) luôn hoạt động đúng nghiệp vụ. |

---

## Global Constraints

1. **Một cờ môi trường duy nhất:** Chỉ dùng `VITE_USE_MOCK_API=false` (qua `IS_MOCK_ENABLED` trong `httpClient.js`); không tạo thêm biến môi trường mới.
2. **Một cửa gọi API duy nhất:** Mọi lời gọi live đi qua `operationClient.js` → `sprint1Adapter.js` / `phase2Adapter.js` / `sprint2Adapter.js`. Cấm import/gọi `httpClient` trực tiếp trong file `.vue`.
3. **Chuyển tiếp cuốn chiếu an toàn & No Silent Fallback:** Trong suốt quá trình triển khai từng cụm với `VITE_USE_MOCK_API=false`, các action thuộc cụm chưa triển khai **phải giữ nguyên** trong `unsupportedDemoActions` tại `operationClient.js` (hiển thị thông báo *"Thao tác này chưa hỗ trợ dữ liệu từ Backend"*). Chỉ gỡ từng action ra khỏi `unsupportedDemoActions` tại đúng cụm triển khai và đã vượt qua kiểm thử. Lỗi HTTP thật (`400/401/403/404/409/422/429/500`) phải trả thẳng về UI, tuyệt đối không fallback sang `mockCall`.
4. **Idempotency bắt buộc:** Mọi mutation (`POST/PUT/PATCH`) phải sinh và giữ `requestId` (UUID) thông qua `useSpaCommand()` ở UI và `ensureRequestId(payload)` ở adapter để retry khi mất mạng/`TEMPORARY_FAILURE` không tạo trùng dữ liệu.
5. **Thứ tự triển khai bắt buộc:** Thực hiện **Cụm 6 (Phân quyền)** trước tiên để mở khóa guard `auth.can(...)`, sau đó chạy tuần tự **Cụm 1 → Cụm 2 → Cụm 3 → Cụm 4 → Cụm 5**.

## Review Focus (Các lỗi dễ phát sinh cần ghim bằng test)

1. **E27 `maNhanVien` leak cho STAFF:** Gửi `maNhanVien` khi actor là `STAFF` (kể cả ID của chính mình) sẽ bị Backend trả `403 FORBIDDEN` → adapter phải loại bỏ/chặn `maNhanVien` nếu không phải `ADMIN`.
2. **E50 `TrackingResend` thiếu SĐT:** UI hiện tại (`CustomerTrackingView.vue`) chỉ có ô `email`, trong khi `api-contract.md` yêu cầu `{ soDienThoai, email, ngayHen? }` → phải bổ sung ô SĐT và validate 10 chữ số.
3. **Zero-due Invoice (`conPhaiTra === 0`):** Khi cọc 30% đã bao phủ toàn bộ hóa đơn, E23 trả về hóa đơn `PAID` ngay lập tức → UI phải ẩn form thu tiền E26 và mở luôn nút bàn giao E19.
4. **E45 `RefundConfirm` multipart key `"bangChung"`:** Khi đính kèm ảnh chứng từ hoàn tiền, phải gửi `FormData` gồm `payload` (JSON) và file dưới key `"bangChung"` (khớp `DepositsController.cs`), không gửi JSON thuần.
5. **Gỡ chặn `unsupported` cho Hotel/Combo:** `LiveSpaBookingDetail.vue` (dòng 57) và `LiveSpaCareTasks.vue` (dòng 64) đang chặn thú cưng có `maLoaiPhong != null || maCombo != null` → phải gỡ đúng chỗ ở Cụm 1 và Cụm 2.

---

## Kiến Trúc Chung Cho Tầng API (`adapterHelpers.js`, `sprint2Adapter.js`, `operationClient.js`)

- **Giữ nguyên (không sửa):** `frontend/src/services/api/sprint1Adapter.js` — không refactor mã đã ổn định.
- **Tạo mới:** `frontend/src/services/api/adapterHelpers.js` — module tiện ích độc lập dành cho `sprint2Adapter.js`, export:
  - `ensureRequestId(payload): string`
  - `validationError(field, message, errorCode = "VALIDATION_FAILED")`
  - `normalizePhone(phone): string` (validate 10 chữ số)
  - `buildMultipartFormData(dto, filesMap): FormData` (append `"payload"` JSON loại bỏ `null/undefined`, và từng `[key, file]` trong `filesMap`)
- **Tạo mới:** `frontend/src/services/api/sprint2Adapter.js` — export `supportsSprint2Action(action)`, `isSprint2Mutation(action)`, `callSprint2Operation(action, payload)`.
- **Cập nhật:** `frontend/src/services/api/operationClient.js` — thêm nhánh `if (!IS_MOCK_ENABLED && supportsSprint2Action(action))` ngay trước `supportsSprint1Action`, phát `notifyWorkspaceUpdated()` khi `!isPublic && result.success === true && isSprint2Mutation(action)`.

---

## Cụm 6 (Làm Trước) — Tài Khoản & Phân Quyền Đơn Giản

> **Phạm vi:** Không triển khai CRUD tài khoản/phân quyền (`E53`, `E60`). Giữ `"updateAccount"` trong `unsupportedDemoActions`. Dùng các tài khoản bootstrap sẵn (`Admin`, `Staff1`, `Staff2`) đăng nhập qua `E01 POST /api/auth/login`.

### 1. Quyền & Mapping (`D03/Q07`, `api-contract.md §2`)
- **Backend permissions hỗ trợ trực tiếp qua `auth.can(code)`:**
  - `BOOKING_CREATE`, `BOOKING_APPROVE`, `BOOKING_RESCHEDULE`, `CUSTOMER_LOOKUP`
  - `CHECKIN_PERFORM`, `CARE_UPDATE`, `PHOTO_UPLOAD`, `PET_HANDOVER`
  - `INVOICE_CREATE`, `INVOICE_COLLECT`, `INVOICE_REVOKE`
  - `DEPOSIT_CONFIRM`, `DEPOSIT_REFUND`, `PET_CANCEL_LINE`, `EARLY_HANDOVER_APPROVE`
  - `SCHEDULE_REGISTER`, `SCHEDULE_APPROVE`
- **Cập nhật `liveUiPermissions` trong `permissions.js`:**
  - `BOOKING_READ`: `["BOOKING_APPROVE", "BOOKING_CREATE", "CUSTOMER_LOOKUP", "CHECKIN_PERFORM"]`
  - `BOOKING_MANAGE`: `["BOOKING_APPROVE", "BOOKING_CREATE", "BOOKING_RESCHEDULE"]`
  - `FINANCE_MANAGE`: `["INVOICE_CREATE", "INVOICE_COLLECT", "INVOICE_REVOKE", "DEPOSIT_CONFIRM", "DEPOSIT_REFUND"]`
  - `STAFF_MANAGE`: `["SCHEDULE_APPROVE", "PERMISSION_MANAGE"]`
  - Với mọi mã quyền Backend trực tiếp không nằm trong `liveUiPermissions`: trả về `user.vaiTro === "ADMIN" || permissions.includes(capability)`.

### 2. Files Frontend Cần Sửa
- **Modify:** `frontend/src/utils/permissions.js` — cập nhật `liveUiPermissions` và nhánh fallback cho `ADMIN`.
- **Modify:** `frontend/src/layouts/AppLayout.vue` — ẩn banner `"Dữ liệu mock lưu trong trình duyệt"` khi `!IS_MOCK_ENABLED`; đảm bảo menu Staff/Admin hiển thị đúng theo `auth.can(...)`.
- *(Không sửa `router/index.js`: giữ `/admin/*` riêng cho `roles: ["ADMIN"]`; thao tác thu cọc `E42` của Staff đặt trong `LiveSpaBookingDetail.vue` thuộc `/staff/bookings` ở Cụm 3.)*

### 3. Unit Tests (Vitest)
- **Create:** `frontend/tests/unit/permissions.spec.js`
  - `ADMIN` luôn pass `canAccess` cho toàn bộ 7 quyền Sprint 2 (`DEPOSIT_CONFIRM`, `DEPOSIT_REFUND`, `PET_CANCEL_LINE`, `EARLY_HANDOVER_APPROVE`, `INVOICE_REVOKE`, `SCHEDULE_APPROVE`, `SCHEDULE_REGISTER`).
  - `STAFF` có `quyen: ["BOOKING_APPROVE", "SCHEDULE_REGISTER"]` chỉ pass đúng các quyền đó, fail `DEPOSIT_REFUND`, `INVOICE_REVOKE`, `EARLY_HANDOVER_APPROVE`, `SCHEDULE_APPROVE`.
  - `STAFF` có `dangHoatDong: false` luôn bị từ chối mọi quyền.
- **Lệnh verify:** `npm --prefix frontend test -- tests/unit/permissions.spec.js`

### 4. Checklist Test Live End-to-End (Cụm 6)
- [ ] Đăng nhập `Admin` qua `/login` (`E01`) → nhận JWT + `user.quyen`, hiển thị đầy đủ menu và nút Admin.
- [ ] Đăng nhập `Staff1` / `Staff2` → chỉ hiển thị menu và nút khớp với mảng `user.quyen` trả về từ cơ sở dữ liệu PostgreSQL; tải lại trang giữ nguyên phiên đăng nhập từ `localStorage`.

---

## Cụm 1 — Đặt Lịch Hotel/Combo, Đơn Tại Quầy & Tracking Nâng Cao

### 1. Endpoints, Quy Tắc Nghiệp Vụ & DTO Mapping

| ID | Method & Route | Action Name | Quy tắc | Request DTO → Response DTO |
|---|---|---|---|---|
| **E03** | `POST /api/availability` | `checkAvailability` *(đã có trong `sprint1Adapter.js`)* | D04, D05, D06 | `AvailabilityQuery` (`maKhungGio`, `ngayTra`, `thuCung[{ maLoaiPhong?, dichVu[{ maDichVu?, maCombo?, maKhungGio }] }]`) → `Availability` (`coTheDat`, `slotConLai`, `phutConLai`, `phong[]`, `lyDo`) |
| **E04** | `POST /api/bookings` *(multipart)* | `createBooking` *(đã có trong `sprint1Adapter.js`)* | D02, D04–D06, D15, M2-06 | `FormData`: `payload` (`BookingCreate`) + `vaccinationFileKey` files → `Booking` (`emailDelivery: SENT\|FAILED`, `tienCoc?`) |
| **E05** | `POST /api/internal/bookings` *(multipart)* | `createInternalBooking` | D04–D06, D10 | `FormData`: `payload` (`BookingCreate` + `maKhachHang?`, `thuCung[].maThuCung?`) + files → `Booking` (201) |
| **E10b** | `GET /api/internal/bookings/{id}` | `getBookingDetail` | UC16 | Path `{id}` → `Booking` đầy đủ (`thuCung`, `tienCoc`, `hoaDon`, `lienHe`) |
| **E09** | `POST /api/tracking/cancel` | `cancelTrackingBooking` *(public)* | D09, D13 | `{ soDienThoai, trackingCode, requestId, lyDo }` → `Booking` (200) |
| **E13** | `POST /api/internal/bookings/{id}/reschedule` | `rescheduleBooking` | D14 | `{ requestId, maKhungGio, ngayTra, lyDo }` → `Booking` (200) |
| **E50** | `POST /api/tracking/resend` *(public)* | `resendTracking` | D19, M2-13 | `{ soDienThoai, email, ngayHen? }` → `Acknowledged` (`{ daTiepNhan: true, thongBao }`, 202) |

- **Gỡ khỏi `unsupportedDemoActions`:** Chỉ gỡ `"resendTracking"`. **Không** alias `updateBooking` sang `rescheduleBooking` (giữ `"updateBooking"` trong `unsupportedDemoActions`; UI live gọi trực tiếp `rescheduleBooking`).
- **Idempotency:** `createBooking`, `createInternalBooking`, `cancelTrackingBooking`, `rescheduleBooking` đều mang `requestId` (UUID) giữ nguyên qua `useSpaCommand()`.

### 2. Files Frontend Cần Sửa / Tạo
- **Create:** `frontend/src/services/api/adapterHelpers.js` (các hàm tiện ích độc lập cho Sprint 2).
- **Create:** `frontend/src/services/api/sprint2Adapter.js` (đăng ký `createInternalBooking`, `getBookingDetail`, `cancelTrackingBooking`, `rescheduleBooking`, `resendTracking`).
- **Modify:** `frontend/src/services/api/operationClient.js` (nối `sprint2Adapter.js`, gỡ `"resendTracking"`).
- **Modify:** `frontend/src/services/api/bookingService.js`:
  - Thêm `createInternalBooking`, `getBookingDetail`, `cancelTrackingBooking`, `rescheduleBooking` vào danh sách actions.
  - Bổ sung `"cancelTrackingBooking"` vào mảng `publicActions` (tham số thứ 2 của `service(...)`).
- **Modify:** `frontend/src/components/booking/LiveSpaBookingForm.vue`:
  - Khai báo `defineProps({ internalMode: Boolean, preselectedCustomer: Object, preselectedPets: Array })`.
  - Mở rộng chọn cho từng thú cưng: `SPA` (dịch vụ lẻ), `COMBO` (chọn từ `catalog.combos`), `HOTEL` (chọn `maLoaiPhong` từ `catalog.rooms` + `ngayTra > date`), hoặc **Kết hợp Hotel + Spa/Combo**. Hiển thị ước tính cọc 30% (`M2-06`) nếu đơn có Hotel.
  - Trong `submit()`: gọi `props.internalMode ? bookingService.createInternalBooking(command) : createCustomerBooking(command)`.
- **Modify:** `frontend/src/components/booking/LiveBookingWorkspace.vue` — thêm nút **"Tạo đơn tại quầy"** (`auth.can('BOOKING_CREATE')`, mở Dialog chứa `LiveSpaBookingForm` với `:internal-mode="true"`); khi mở "Chi tiết" gọi `E10b getBookingDetail` để tải snapshot đầy đủ mới nhất.
- **Modify:** `frontend/src/components/booking/LiveSpaBookingDetail.vue` — gỡ bỏ dòng chặn `unsupported` cho Hotel/Combo; thêm form **Dời lịch (`E13`)** cho đơn `PENDING`/`CONFIRMED` chưa có thú cưng nào check-in (`auth.can('BOOKING_RESCHEDULE')`, chọn ngày mới → `E64 getBookingOptions` → chọn ca + `ngayTra` + `lyDo`).
- **Modify:** `frontend/src/views/customer/CustomerTrackingView.vue`:
  - Cập nhật form "Quên mã lịch hẹn" (`E50`) thêm trường **Số điện thoại** (bắt buộc, 10 chữ số) + **Ngày hẹn** (tùy chọn), hiển thị `thongBao` từ phản hồi 202.
  - Thêm form **Khách tự hủy đơn (`E09`)**, chỉ hiển thị khi `booking.hanhDongChoPhep?.includes('CANCEL')`.

### 3. Unit / Component Tests (Vitest)
- **Create:** `frontend/tests/unit/sprint2Cluster1Adapter.spec.js`
  - `E05` gửi `FormData` đúng `POST /api/internal/bookings` kèm `requestId` và file tiêm chủng.
  - `E10b` gọi `GET /api/internal/bookings/:id` và validate `bookingId > 0`.
  - `E09` gọi `POST /api/tracking/cancel` ở chế độ public (`publicActions`) với `{ soDienThoai, trackingCode, requestId, lyDo }`.
  - `E13` gọi `POST /api/internal/bookings/:id/reschedule` với `{ requestId, maKhungGio, ngayTra, lyDo }`.
  - `E50` gửi `{ soDienThoai, email, ngayHen? }` tới `POST /api/tracking/resend` và không bị chặn bởi `unsupportedDemoActions`.
  - Lỗi HTTP `409 CAPACITY_EXCEEDED` / `400 VALIDATION_FAILED` không fallback sang mock.
- **Create/Extend:** `frontend/tests/components/LiveHotelComboBooking.spec.js` & `frontend/tests/components/Tracking.spec.js`
  - Đặt lịch Hotel + Combo gửi đúng `maLoaiPhong`, `maCombo`, `ngayTra` lên `E03`/`E04`; chế độ `internalMode` gọi `createInternalBooking` (`E05`).
  - Form quên mã yêu cầu đủ SĐT + Email; nút Hủy tracking chỉ hiện khi `hanhDongChoPhep.includes('CANCEL')` và giữ `requestId` khi retry.
- **Lệnh verify:** `npm --prefix frontend test -- tests/unit/sprint2Cluster1Adapter.spec.js tests/components/LiveHotelComboBooking.spec.js tests/components/Tracking.spec.js`

### 4. Checklist Test Live End-to-End (Cụm 1)
- [ ] **Khách đặt Hotel + Combo (`E03`/`E04`):** Trên `/booking`, tạo đơn 1 thú cưng Hotel (2 đêm) + 1 Combo + tải ảnh tiêm chủng → xác minh bản ghi trong cơ sở dữ liệu PostgreSQL (`don_dat_lich`, `chi_tiet_don`, `tien_coc` 30%), file tiêm chủng lưu lên Supabase private bucket, email xác nhận gửi qua MailKit (`emailDelivery === 'SENT'`).
- [ ] **Tạo đơn tại quầy (`E05`) & xem chi tiết (`E10b`):** Đăng nhập Staff/Admin → `/staff/bookings` → "Tạo đơn tại quầy" → tạo thành công, mở chi tiết tải đủ `tienCoc` và danh sách thú cưng/dịch vụ từ `E10b`.
- [ ] **Dời lịch (`E13`):** Trên đơn `PENDING`/`CONFIRMED` chưa check-in, chọn ngày/ca mới + lý do → lưu thành công, kiểm tra PostgreSQL cập nhật `bat_dau_du_kien` / `ket_thuc_du_kien` và nhả slot cũ.
- [ ] **Gửi lại mã tracking (`E50`):** Trên `/tracking`, nhập SĐT + Email đặt lịch → nhận 202 + kiểm tra hộp thư Gmail nhận email chứa mã tracking từ MailKit.
- [ ] **Khách tự hủy (`E09`):** Tra cứu đơn `PENDING` (cách ca >= 2h) → nhập lý do hủy → đơn chuyển `CANCELLED` (`loai_huy = CUSTOMER_CANCELLED`) trong PostgreSQL.

---

## Cụm 2 — Khách Hàng, Thú Cưng & Chăm Sóc Combo / Phát Sinh

### 1. Endpoints, Quy Tắc Nghiệp Vụ & DTO Mapping

| ID | Method & Route | Action Name | Quy tắc | Request DTO → Response DTO |
|---|---|---|---|---|
| **E06** | `GET /api/internal/customers/lookup` | `lookupCustomer` | D10, UC02/07 | Query `{ soDienThoai }` (10 số) → `Customer[]` (kèm `thuCung: Pet[]`) |
| **E07** | `PATCH /api/internal/pets/{petId}` | `updatePet` | UC08 | `{ requestId, tenThuCung?, giong?, canNang?, ghiChuDiUng?, loaiLong?, ngaySinh? }` → `Pet` (200) |
| **E16** | `PUT /api/internal/booking-pets/{id}/assignment` | `reassignPet` | D11, UC23B | `{ requestId, maNhanVien, lyDo }` → `BookingPet` (200) |
| **E61** | `POST /api/internal/order-services/{id}/components/{componentId}/complete` | `completeComboComponent` | D03, UC24/19B | `{ requestId }` → `OrderService` (200, cập nhật `thanhPhan[].trangThai = HOAN_TAT`, `hoanTatAt`) |
| **E20** | `POST /api/internal/booking-pets/{id}/extra-services` | `addExtraService` | D04, UC32 | `{ requestId, maDichVu?, maCombo?, maKhungGio, lyDo }` (XOR `maDichVu`/`maCombo`) → `OrderService` (201) |
| **E21** | `POST /api/internal/extra-services/{id}/actions` | `actExtraService` | UC24/32 | `{ requestId, hanhDong: 'COMPLETE' \| 'CANCEL', lyDo? }` → `OrderService` (200) |

### 2. Files Frontend Cần Sửa / Tạo
- **Modify:** `frontend/src/services/api/sprint2Adapter.js` — thêm 6 operations: `lookupCustomer`, `updatePet`, `reassignPet`, `completeComboComponent`, `addExtraService`, `actExtraService`.
- **Modify:** `frontend/src/services/api/bookingService.js` — expose 6 actions trên.
- **Create:** `frontend/src/components/booking/CustomerLookupPanel.vue` — khung tìm kiếm khách theo SĐT (`E06`, guard `auth.can('CUSTOMER_LOOKUP')`), liệt kê hồ sơ khách + danh sách thú cưng cũ để:
  - Chọn nhanh khách và thú cưng truyền qua `preselectedCustomer` / `preselectedPets` vào `LiveSpaBookingForm` khi tạo đơn tại quầy (`E05`),
  - Mở form cập nhật thông tin thú cưng (`E07`: tên, giống, cân nặng, loại lông, dị ứng, ngày sinh).
- **Modify:** `frontend/src/components/booking/LiveSpaBookingDetail.vue`:
  - Thêm block **Phân công lại KTV (`E16`)** cho từng thú cưng đang `WAITING`/`IN_PROGRESS`/`PAUSED` (`auth.can('CHECKIN_PERFORM')`), tải danh sách ứng viên từ `E14 getAssignmentCandidates` + nhập `lyDo`.
  - Thêm block **Dịch vụ phát sinh (`E20`)** cho từng thú cưng đang `WAITING`/`IN_PROGRESS`/`PAUSED` chưa có hóa đơn hiệu lực (`auth.can('INVOICE_CREATE')`): chọn Dịch vụ hoặc Combo (XOR), chọn ca (`E64`), nhập `lyDo`.
  - Hiển thị nút **Hủy dịch vụ phát sinh (`E21 CANCEL`)** với guard `auth.can('PET_CANCEL_LINE')` (khi phần việc chưa hoàn tất).
- **Modify:** `frontend/src/components/care/LiveSpaCareTasks.vue`:
  - Gỡ chặn `unsupported(pet)` cho Hotel/Combo.
  - Với mỗi `OrderService` có `thanhPhan.length > 0` (Combo): hiển thị checklist từng thành phần + nút **"Hoàn tất bước"** gọi `E61 completeComboComponent` (`auth.can('CARE_UPDATE')`).
  - Với dịch vụ phát sinh đang `CHO_THUC_HIEN`: thêm nút **"Hoàn tất dịch vụ thêm"** gọi `E21 COMPLETE` (`auth.can('CARE_UPDATE')`).
  - Chỉ bật tùy chọn chuyển trạng thái `READY` khi 100% thành phần combo đạt `HOAN_TAT` và toàn bộ dịch vụ phát sinh đã ở trạng thái `HOAN_TAT` hoặc `HUY`.

### 3. Unit / Component Tests (Vitest)
- **Create:** `frontend/tests/unit/sprint2Cluster2Adapter.spec.js`
  - `E06` validate SĐT 10 chữ số, gọi `GET /api/internal/customers/lookup?soDienThoai=...`.
  - `E07` gọi `PATCH /api/internal/pets/:petId` với `requestId` và các trường thay đổi.
  - `E16` gọi `PUT /api/internal/booking-pets/:id/assignment` yêu cầu `maNhanVien > 0` và `lyDo`.
  - `E61` gọi `POST /api/internal/order-services/:id/components/:componentId/complete` với `requestId`.
  - `E20` kiểm tra XOR (`maDichVu` vs `maCombo`), gọi `POST /api/internal/booking-pets/:id/extra-services`.
  - `E21` kiểm tra `hanhDong` ∈ `['COMPLETE', 'CANCEL']`, gọi `POST /api/internal/extra-services/:id/actions`.
- **Create:** `frontend/tests/components/LiveCareComboAndExtras.spec.js`
  - Render thú cưng có Combo và dịch vụ phát sinh: xác minh nút `READY` bị vô hiệu hóa khi còn thành phần combo hoặc dịch vụ phát sinh `CHO_THUC_HIEN`, và chỉ bật sau khi 100% thành phần combo `HOAN_TAT` và mọi dịch vụ phát sinh `HOAN_TAT`/`HUY`.
  - Render `CustomerLookupPanel` tìm SĐT (`E06`) và sửa thú cưng (`E07`).
- **Lệnh verify:** `npm --prefix frontend test -- tests/unit/sprint2Cluster2Adapter.spec.js tests/components/LiveCareComboAndExtras.spec.js`

### 4. Checklist Test Live End-to-End (Cụm 2)
- [ ] **Tra cứu khách & sửa thú cưng (`E06`/`E07`):** Nhập SĐT khách đã có đơn trong PostgreSQL → trả về danh sách thú cưng → sửa `ghiChuDiUng` / `giong` → tải lại trang xác minh lưu trong bảng `thu_cung`.
- [ ] **Phân công lại KTV (`E16`):** Check-in 1 thú cưng cho `Staff1` → đổi phân công sang `Staff2` (có ca `APPROVED`) kèm lý do → đăng nhập `Staff2` thấy thú cưng xuất hiện trong `/staff/care-tasks` (`E38`).
- [ ] **Hoàn tất thành phần Combo (`E61`):** Mở thú cưng đặt Combo trong `/staff/care-tasks` → tích hoàn tất từng thành phần → kiểm tra `hoanTatAt` được ghi nhận trong PostgreSQL, tải ảnh thành phẩm (`E17 READY`) lên Supabase private bucket và hiển thị qua Signed URL (`StoredPhoto`).
- [ ] **Dịch vụ phát sinh (`E20`/`E21`):** Thêm 1 dịch vụ lẻ phát sinh cho thú cưng đang `IN_PROGRESS` → hoàn tất bằng `E21 COMPLETE` (và thử thêm 1 dịch vụ khác rồi hủy bằng `E21 CANCEL` với quyền `PET_CANCEL_LINE`) → kiểm tra PostgreSQL cập nhật đúng trạng thái `HOAN_TAT`/`HUY`.

---

## Cụm 3 — Cọc 30%, Hoàn Cọc & Ngoại Lệ Bàn Giao

### 1. Endpoints, Quy Tắc Nghiệp Vụ & DTO Mapping

| ID | Method & Route | Action Name | Quy tắc | Request DTO → Response DTO |
|---|---|---|---|---|
| **E43** | `GET /api/internal/deposits` | `listDeposits` | M2-01, M2-02, M2-11 | `BookingQuery` (`trang`, `kichThuocTrang`, `tuNgay?`, `denNgay?`, `trangThai?`) → `PageDeposit` |
| **E42** | `POST /api/internal/deposits/{id}/receipts` | `confirmDepositReceipt` | M2-02, M2-06 | `{ requestId, soTien, phuongThuc, giaoDichAt, maGiaoDich?, nganHang?, ghiChu? }` → `Deposit` (201) |
| **E46** | `GET /api/admin/refunds` | `listRefunds` | M2-02, M2-07 | `BookingQuery` → `PageRefund` |
| **E44** | `POST /api/admin/deposits/{id}/refunds` | `createDepositRefund` | M2-07 | `{ requestId, soTien, lyDo }` → `Refund` (201) |
| **E45** | `POST /api/admin/refunds/{id}/confirm` *(multipart)* | `confirmRefund` | M2-02, §4 | `FormData`: `payload` (`{ requestId, phuongThuc, hoanAt, thamChieu }`) + file dưới key `"bangChung"` nếu có → `Refund` (200) |
| **E47** | `POST /api/admin/booking-pets/{id}/cancel` | `cancelBookingPet` | M2-04, M2-05, M2-07 | `{ requestId, lyDo, soDemDaO, maThanhPhanDaLam: id[] }` → `BookingPet` (200) |
| **E48** | `POST /api/admin/booking-pets/{id}/early-handover` | `earlyHandoverPet` | D06/Q08 | `{ requestId, lyDo }` → `BookingPet` (200) |
| **E49** | `POST /api/internal/booking-pets/{id}/return-cancelled` | `returnCancelledPet` | M2-05 | `{ requestId }` → `BookingPet` (200, ghi `traLaiAt`, giữ `CANCELLED`) |

### 2. Files Frontend Cần Sửa / Tạo
- **Modify:** `frontend/src/services/api/sprint2Adapter.js` — thêm 8 operations trên (`confirmRefund` dùng `buildMultipartFormData` gửi `payload` JSON + file dưới key `"bangChung"` khi có ảnh chứng từ).
- **Modify:** `frontend/src/services/api/bookingService.js` — expose `cancelBookingPet`, `earlyHandoverPet`, `returnCancelledPet`.
- **Modify:** `frontend/src/services/api/financeService.js` — expose `listDeposits`, `confirmDepositReceipt`, `listRefunds`, `createDepositRefund`, `confirmRefund`.
- **Create:** `frontend/src/components/finance/LiveDepositsRefundsWorkspace.vue` *(dành cho Admin đối soát)*:
  - Tab **Danh sách Cọc 30% (`E43`, `E42`)**: lọc theo trạng thái (`CHO_THU`, `DA_DAP_UNG`, `HET_HAN`, `HUY`), hiển thị `soTienYeuCau`, `hetHanAt`, `thucNhan`, `khauTru`, `danhHoan`, `daHoan`; nút xác nhận thu cọc `E42`.
  - Tab **Hoàn cọc (`E46`, `E44`, `E45`)**: danh sách lệnh hoàn (`CHO_HOAN`, `DA_HOAN`), form tạo lệnh hoàn từ cọc dư (`E44`), form xác nhận đã hoàn tiền (`E45`) có input tải ảnh chứng từ (validate JPEG/PNG/WebP <= 5MB qua `validateImage`, gửi dưới key `"bangChung"`).
- **Modify:** `frontend/src/views/admin/AdminFinanceView.vue` — **không** thay thế toàn bộ view khi `!IS_MOCK_ENABLED`; giữ nguyên các tab hiện có và mount `LiveDepositsRefundsWorkspace.vue` riêng trong tab `requests` (thay thế phần khiếu nại/hoàn tiền mock khi live).
- **Modify:** `frontend/src/components/booking/LiveSpaBookingDetail.vue`:
  - Đặt form **Xác nhận thu cọc (`E42`)** trực tiếp trong panel tóm tắt `booking.tienCoc` (guard `auth.can('DEPOSIT_CONFIRM')`) để Staff tại `/staff/bookings` thao tác được mà không cần vào `/admin/finance`.
  - Thêm nút tạo lệnh hoàn cọc (`E44`, guard `auth.can('DEPOSIT_REFUND')`) khi đơn có cọc dư.
  - Trên từng thú cưng:
    - Nút **Hủy riêng thú cưng (`E47`)** (`auth.can('PET_CANCEL_LINE')`): dialog nhập `lyDo`, `soDemDaO` (nếu Hotel), checkbox chọn `maThanhPhanDaLam` (nếu Combo).
    - Nút **Duyệt nhận sớm (`E48`)** (`auth.can('EARLY_HANDOVER_APPROVE')`): hiển thị khi thú cưng `READY` và đơn còn >= 1 thú cưng khác chưa hủy/chưa `DONE`, nhập `lyDo`.
    - Nút **Trả thú cưng đã hủy (`E49`)** (`auth.can('PET_HANDOVER')`): hiển thị khi thú cưng `CANCELLED` và `traLaiAt == null`.

### 3. Unit / Component Tests (Vitest)
- **Create:** `frontend/tests/unit/sprint2Cluster3Adapter.spec.js`
  - `E42` gửi đúng `ReceiptCreate` + `requestId`; `E43` gửi query phân trang/trạng thái.
  - `E44` gửi `RefundCreate`; `E45` gửi `FormData` đúng `payload` JSON + file dưới key `"bangChung"` khi có ảnh, và vẫn hoạt động khi không có ảnh.
  - `E47` gửi `{ requestId, lyDo, soDemDaO, maThanhPhanDaLam }`; `E48` gửi `{ requestId, lyDo }`; `E49` gửi `{ requestId }`.
- **Create:** `frontend/tests/components/LiveDepositsAndHandoverExceptions.spec.js`
  - `STAFF` có `DEPOSIT_CONFIRM` thấy và gửi được form thu cọc `E42` ngay trong `LiveSpaBookingDetail.vue`; bị ẩn các nút `E47`/`E48`/`E44`/`E45`.
  - Xác nhận hoàn cọc `E45` giữ nguyên `requestId` khi gặp lỗi mạng và retry.
- **Lệnh verify:** `npm --prefix frontend test -- tests/unit/sprint2Cluster3Adapter.spec.js tests/components/LiveDepositsAndHandoverExceptions.spec.js`

### 4. Checklist Test Live End-to-End (Cụm 3)
- [ ] **Staff thu cọc 30% (`E42`) ngay tại `/staff/bookings`:** Tạo đơn Hotel → đăng nhập Staff có quyền `DEPOSIT_CONFIRM` → mở chi tiết đơn → xác nhận thu đủ số tiền yêu cầu → `trangThaiYeuCau` chuyển `DA_DAP_UNG` trong PostgreSQL → bấm `E11` xác nhận đơn thành công.
- [ ] **Hủy riêng 1 thú cưng (`E47`) & Trả thú cưng đã hủy (`E49`):** Trên đơn 2 thú cưng đang `IN_PROGRESS`, Admin hủy 1 thú cưng với `soDemDaO=0` → chuyển `CANCELLED` → bấm "Trả thú cưng đã hủy" (`E49`) → PostgreSQL ghi `tra_lai_at`, giữ trạng thái `CANCELLED`.
- [ ] **Duyệt nhận sớm (`E48`):** Trên đơn 2 thú cưng (1 `READY`, 1 `IN_PROGRESS`), Admin duyệt nhận sớm thú cưng `READY` kèm lý do → chuyển `DONE`, `nhan_som = true`, đơn vẫn `IN_PROGRESS` chờ thú cưng còn lại.
- [ ] **Hoàn cọc kèm ảnh chứng từ (`E44`/`E45`/`E46`):** Trên `/admin/finance` tab Hoàn tiền → tạo lệnh hoàn phần cọc dư (`E44`) → xác nhận hoàn tiền (`E45`) kèm ảnh biên lai chuyển khoản (`"bangChung"`) → xác minh lệnh chuyển `DA_HOAN` trong PostgreSQL và file biên lai được lưu lên Supabase private bucket.

---

## Cụm 4 — Phụ Phí (Full-Stack `BookingResponse.PhuPhi`), Thu Hồi Hóa Đơn & Hóa Đơn Tổng Hợp

### 1. Endpoints, Quy Tắc Nghiệp Vụ & DTO Mapping

| ID | Method & Route | Action Name | Quy tắc | Request DTO → Response DTO |
|---|---|---|---|---|
| **E10b** *(cập nhật Backend)* | `GET /api/internal/bookings/{id}` | `getBookingDetail` | UC16, UC32 | `BookingResponse` bổ sung `phuPhi: FeeDto[]` (truy vấn từ `PhuPhiSet` theo `MaDon`) |
| **E22a** | `POST /api/internal/bookings/{id}/fees` | `createFee` (alias `addSurcharge`) | D07, UC32 | `{ requestId, tenPhuPhi, soTien, lyDo, maChiTietDon? }` → `Fee` (201) |
| **E22b** | `PATCH /api/internal/fees/{id}` | `updateFee` | UC32 | `{ requestId, tenPhuPhi?, soTien?, lyDo? }` → `Fee` (200) |
| **E22c** | `POST /api/internal/fees/{id}/cancel` | `cancelFee` | UC32 | `{ requestId, lyDo }` → `Fee` (200, ghi `huyAt`) |
| **E25** | `POST /api/internal/invoices/{id}/withdraw` | `withdrawInvoice` | D08, UC31 | `{ requestId, lyDo }` → `Invoice` (200, `trangThai = REVOKED`, `thuHoiAt != null`, `qr = null`) |
| **E23/E24/E26** | *(đã nối ở `sprint1Adapter.js`)* | `createInvoice`, `getInvoice`, `checkoutInvoice` | D08, M2-04, M2-05 | Cập nhật UI đọc đầy đủ `dongTien[].loaiKhoan` (`SPA`/`HOTEL`/`PHU_PHI`), `tenPet`, `size`, `cocKhauTru`, `conPhaiTra`, `thayTheHoaDon`, zero-due `PAID`. |

- **Gỡ khỏi `unsupportedDemoActions`:** `"addSurcharge"`.

### 2. Files Backend & Frontend Cần Sửa / Tạo
- **Backend & Contract (đồng bộ `phuPhi: Fee[]`):**
  - **Modify:** `docs/design/api-contract.md` (§3.2 bảng `Booking` thêm `phuPhi:Fee[]`).
  - **Modify:** `backend/src/PetSpa.Core/DTOs/Booking/BookingResponse.cs` — thêm `IReadOnlyList<FeeDto> PhuPhi`.
  - **Modify:** `backend/src/PetSpa.Api/Services/Booking/BookingProjection.cs` — tải và map `PhuPhiSet` của đơn (`MaDon == booking.Id`) vào `BookingResponse.PhuPhi`.
- **Frontend:**
  - **Modify:** `frontend/src/services/api/sprint2Adapter.js` — thêm `createFee`, `updateFee`, `cancelFee`, `withdrawInvoice` (và alias `addSurcharge` → `createFee`).
  - **Modify:** `frontend/src/services/api/operationClient.js` — gỡ `"addSurcharge"` khỏi `unsupportedDemoActions`.
  - **Modify:** `frontend/src/services/api/bookingService.js` — expose `createFee`, `updateFee`, `cancelFee`, `withdrawInvoice`.
  - **Create:** `frontend/src/components/booking/LiveBookingFeesPanel.vue` — đọc trực tiếp `booking.phuPhi` (đồng bộ bền vững sau mỗi lần reload `E10b`), hiển thị khi chưa có hóa đơn hiệu lực `UNPAID`/`PAID` và `auth.can('INVOICE_CREATE')`:
    - Form thêm phụ phí (`E22a`): chọn thú cưng (tùy chọn `maChiTietDon`), nhập `tenPhuPhi`, `soTien > 0`, `lyDo`.
    - Danh sách phụ phí từ `booking.phuPhi`: cho phép sửa inline (`E22b`) và hủy kèm `lyDo` (`E22c`) đối với các mục có `huyAt == null`.
  - **Modify:** `frontend/src/components/booking/LiveSpaBookingDetail.vue` — nhúng `LiveBookingFeesPanel.vue` phía trên `LiveSpaInvoice.vue`.
  - **Modify:** `frontend/src/components/booking/LiveSpaInvoice.vue`:
    - Bảng dòng tiền hiển thị đầy đủ: Badge `loaiKhoan` (`SPA` / `HOTEL` / `PHU_PHI`), `tenPet`, `tenKhoan`, `size`, `soLuong`, `donGia`, `thanhTien`, `dienGiai`.
    - Hiển thị badge **"Thay thế hóa đơn #{{ invoice.thayTheHoaDon }}"** nếu `invoice.thayTheHoaDon != null`.
    - **Thu hồi hóa đơn (`E25`):** Khi `invoice.trangThai === 'UNPAID'` và `auth.can('INVOICE_REVOKE')`, hiện form nhập `lyDo` + nút **"Thu hồi hóa đơn"** → gọi `withdrawInvoice`, chuyển sang `REVOKED` (ẩn QR, mở lại nút "Lập hóa đơn").
    - **Zero-due (`conPhaiTra === 0` & `trangThai === 'PAID'`):** Hiển thị thông báo *"Cọc đã khấu trừ đủ — hóa đơn tự động xác nhận PAID, không cần thu thêm"* (ẩn hoàn toàn form `E26`) và mở ngay danh sách nút bàn giao `E19`.

### 3. Unit / Component / Integration Tests (xUnit + Vitest)
- **Backend xUnit:** Cập nhật/thêm test trong `backend/tests/PetSpa.Tests/` xác minh `E10b GET /api/internal/bookings/{id}` trả về mảng `phuPhi` phản ánh đúng trạng thái sau `E22a` (tạo), `E22b` (sửa), `E22c` (hủy có `huyAt`).
  - **Lệnh verify Backend:** `dotnet test backend/PetSpa.sln --filter "FullyQualifiedName~Fee|FullyQualifiedName~Booking"`
- **Create:** `frontend/tests/unit/sprint2Cluster4Adapter.spec.js`
  - `E22a`/`E22b`/`E22c` gửi đúng payload + `requestId` và validate `soTien > 0`, `lyDo`.
  - `E25` gọi `POST /api/internal/invoices/:id/withdraw` với `{ requestId, lyDo }`.
- **Create/Extend:** `frontend/tests/components/LiveSpaSettlement.spec.js`
  - Render `LiveBookingFeesPanel` từ `booking.phuPhi`, sửa (`E22b`) và hủy (`E22c`) đúng payload.
  - Hóa đơn hiển thị đủ 3 loại dòng `SPA`, `HOTEL`, `PHU_PHI`, `cocKhauTru`, `thayTheHoaDon`.
  - Khi `invoice.trangThai === 'UNPAID'` và user có `INVOICE_REVOKE`: bấm thu hồi gọi `E25`, ẩn QR, mở lại nút `E23`.
  - Khi `E23` trả về hóa đơn zero-due (`conPhaiTra: 0, trangThai: 'PAID'`): ẩn form `E26`, không gọi `checkoutInvoice`, hiện form bàn giao `E19`.
- **Lệnh verify Frontend:** `npm --prefix frontend test -- tests/unit/sprint2Cluster4Adapter.spec.js tests/components/LiveSpaSettlement.spec.js`

### 4. Checklist Test Live End-to-End (Cụm 4)
- [ ] **Thêm/Reload/Sửa/Hủy phụ phí (`E22a`/`E10b`/`E22b`/`E22c`):** Thêm phụ phí gỡ rối → bấm F5 tải lại trang và mở lại chi tiết đơn (`E10b`) → xác minh phụ phí vẫn hiển thị đầy đủ từ PostgreSQL → sửa số tiền (`E22b`) → thêm phụ phí thứ 2 rồi hủy (`E22c`) → kiểm tra bảng `phu_phi` chỉ còn phụ phí hiệu lực.
- [ ] **Hóa đơn tổng hợp & Thu hồi (`E23`/`E25`):** Lập hóa đơn cho đơn có Hotel + Combo + Phụ phí + Cọc 30% → xác minh UI hiện đủ dòng `HOTEL`, `SPA`, `PHU_PHI` và khấu trừ `cocKhauTru` → bấm Thu hồi (`E25`) kèm lý do → hóa đơn cũ chuyển `REVOKED`, lập lại hóa đơn mới thấy `thayTheHoaDon` trỏ tới hóa đơn cũ trong PostgreSQL.
- [ ] **Zero-due Invoice:** Trên đơn mà cọc đã thu ≥ tổng tiền sau khi hủy bớt thú cưng → lập hóa đơn (`E23`) → hóa đơn tự `PAID` với `conPhaiTra = 0`, UI không gọi `E26` và cho bàn giao ngay (`E19`).

---

## Cụm 5 — Lịch Làm Việc & Ca Kíp

### 1. Endpoints, Quy Tắc Nghiệp Vụ & DTO Mapping

| ID | Method & Route | Action Name | Quy tắc | Request DTO → Response DTO |
|---|---|---|---|---|
| **E54** | `POST /api/admin/shift-windows` | `createShiftWindow` | UC41, Task 11 | `{ requestId, tuNgay, denNgay, moAt, dongAt }` (ISO UTC instant) → `ShiftWindow` (201) |
| **E28** | `POST /api/internal/shift-registrations` | `registerShift` | UC41, D11 | `{ requestId, ngay, maCa }` → `ShiftRegistration` (`PENDING`, 201) |
| **E29** | `POST /api/admin/shift-registrations/{id}/decision` | `decideShiftRegistration` | UC50, D11 | `{ requestId, quyetDinh: 'APPROVE' \| 'REJECT', lyDo? }` → `ShiftRegistration` (200) |
| **E27** | `GET /api/internal/work-schedule` | `getWorkSchedule` | UC53, Guard E27 | Query `{ tuNgay, denNgay, maNhanVien? }` *(STAFF tuyệt đối không gửi `maNhanVien`; khoảng tối đa 90 ngày)* → `ShiftRegistration[]` (200) |
| **E55** | `POST /api/admin/shift-registrations/{id}/transfer` | `transferShiftRegistration` | UC50, Task 11 | `{ requestId, ngay, maCa, lyDo }` → `ShiftRegistration` (200, cập nhật `lyDoDieuChuyen`) |

> **Lưu ý kiến trúc (D11 & Task 11):** Backend live không có bước `publishSchedule` hay `togglePeriod` riêng — trạng thái `APPROVED` đồng thời là lịch đã công bố.

### 2. Files Frontend Cần Sửa / Tạo
- **Modify:** `frontend/src/services/api/sprint2Adapter.js` — thêm 5 operations: `createShiftWindow`, `registerShift`, `decideShiftRegistration`, `getWorkSchedule`, `transferShiftRegistration`.
  - Riêng `getWorkSchedule`: validate `tuNgay <= denNgay` và khoảng ngày ≤ 90 ngày; chỉ đính kèm `maNhanVien` khi có truyền (UI chỉ gửi khi `auth.isAdmin`).
- **Modify:** `frontend/src/services/api/scheduleService.js` — expose 5 actions trên.
- **Create:** `frontend/src/components/schedule/MockScheduleWorkspace.vue` — tách nguyên trạng nội dung mock hiện tại của `ScheduleWorkspace.vue`.
- **Create:** `frontend/src/components/schedule/LiveScheduleWorkspace.vue` (nhận `defineProps({ admin: Boolean })`):
  - **Khu vực Admin — Mở đợt đăng ký (`E54`, guard `auth.can('SCHEDULE_APPROVE')`):** Form chọn `tuNgay`, `denNgay`, `moAt`, `dongAt` (ISO string có timezone `+07:00`/UTC).
  - **Khu vực Staff — Đăng ký ca (`E28`, guard `auth.can('SCHEDULE_REGISTER')`):** Chọn `ngay`, chọn `maCa` (lấy danh sách ca từ `E64 getBookingOptions` cho ngày đó) → gửi đăng ký qua `useSpaCommand()`.
  - **Bảng lịch làm việc (`E27`):** Bộ lọc `tuNgay`, `denNgay` (mặc định tuần hiện tại); chỉ khi `admin` mới hiện ô lọc `maNhanVien`, Staff **không** gửi `maNhanVien`.
  - **Hành động Admin trên từng dòng (`auth.can('SCHEDULE_APPROVE')`):**
    - Dòng `PENDING`: nút **Duyệt (`E29 APPROVE`)** và **Từ chối (`E29 REJECT` kèm `lyDo`)**.
    - Dòng `APPROVED`: form **Điều chuyển ca (`E55`)** chọn `ngay` mới, `maCa` mới và nhập `lyDo` (hiển thị lỗi `409 INVALID_TRANSITION` / `CAPACITY_EXCEEDED` trực tiếp từ Backend nếu ca đang bị bảo vệ).
- **Modify:** `frontend/src/components/schedule/ScheduleWorkspace.vue` — chuyển thành wrapper mỏng khai báo `defineProps({ admin: Boolean })`, render `MockScheduleWorkspace` khi `IS_MOCK_ENABLED` và `LiveScheduleWorkspace` khi live, forward đầy đủ `:admin="admin"` và `v-bind="$attrs"`.

### 3. Unit / Component Tests (Vitest)
- **Create:** `frontend/tests/unit/sprint2Cluster5Adapter.spec.js`
  - `E54` gửi `ShiftWindowWrite` + `requestId` tới `POST /api/admin/shift-windows`.
  - `E28` gửi `{ requestId, ngay, maCa }` tới `POST /api/internal/shift-registrations`.
  - `E29` validate `quyetDinh` ∈ `['APPROVE', 'REJECT']`, gọi `POST /api/admin/shift-registrations/:id/decision`.
  - `E27` validate khoảng ngày ≤ 90 ngày, gọi `GET /api/internal/work-schedule`, đảm bảo khi `maNhanVien == null` không đẩy param `maNhanVien` lên query string.
  - `E55` yêu cầu `lyDo`, gọi `POST /api/admin/shift-registrations/:id/transfer`.
- **Create:** `frontend/tests/components/LiveScheduleWorkspace.spec.js`
  - `STAFF` không thấy form `E54`/nút `E29`/`E55` và gọi `E27` không truyền `maNhanVien`.
  - `ADMIN` mở đợt (`E54`), duyệt (`E29`), điều chuyển (`E55`) hoạt động đúng và hiển thị lỗi `409` từ server.
  - `ScheduleWorkspace.vue` forward đúng `:admin="admin"` cho cả `LiveScheduleWorkspace` và `MockScheduleWorkspace`.
- **Lệnh verify:** `npm --prefix frontend test -- tests/unit/sprint2Cluster5Adapter.spec.js tests/components/LiveScheduleWorkspace.spec.js`

### 4. Checklist Test Live End-to-End (Cụm 5)
- [ ] **Mở đợt đăng ký (`E54`):** Đăng nhập `Admin` → `/admin/staff-schedule` → tạo đợt đăng ký cho tuần tới (`moAt` ≤ hiện tại < `dongAt`) → xác minh bản ghi mới trong bảng `dot_dang_ky_ca` (PostgreSQL).
- [ ] **Staff đăng ký ca (`E28`) & xem lịch (`E27`):** Đăng nhập `Staff1` → `/staff/dashboard` → đăng ký 1 ca thuộc đợt vừa mở → thấy dòng `PENDING` trong bảng lịch của mình (không bị 403 do truyền `maNhanVien`).
- [ ] **Admin duyệt/từ chối (`E29`):** Đăng nhập `Admin` → thấy đăng ký của `Staff1` → bấm Duyệt → chuyển `APPROVED` trong PostgreSQL (và xác minh `Staff1` xuất hiện trong `E14 getAssignmentCandidates` khi check-in ngày/ca đó).
- [ ] **Admin điều chuyển ca (`E55`):** Trên ca `APPROVED` của `Staff1`, điều chuyển sang ca khác kèm lý do → PostgreSQL cập nhật `ngay`/`ma_ca`/`ly_do_dieu_chuyen`; thử điều chuyển ca đang có thú cưng được phân công → xác minh UI hiển thị đúng thông báo lỗi `409` từ Backend.

---

## Bảng Tổng Hợp Kiểm Chứng Toàn Bộ (Final Gate)

Sau khi hoàn thành cả 6 cụm:
- [ ] Chạy toàn bộ Backend xUnit suite: `dotnet test backend/PetSpa.sln` — 100% PASS.
- [ ] Chạy toàn bộ Frontend Vitest suite: `npm --prefix frontend test` — 100% PASS.
- [ ] Build production Frontend kiểm tra syntax/import: `npm --prefix frontend run build` — PASS không lỗi.
- [ ] Kiểm tra `operationClient.js`: chỉ còn các action ngoài phạm vi Sprint 2 (`updateBooking`, `customerRequest`, `reviewRequest`, `updateAccount`) nằm trong `unsupportedDemoActions`.
- [ ] Chạy một luồng khép kín trên trình duyệt (`VITE_USE_MOCK_API=false`): **Mở ca (`E54`) → Staff đăng ký (`E28`) → Admin duyệt (`E29`) → Khách đặt Hotel+Combo (`E03`/`E04`, nhận email MailKit) → Staff xác nhận cọc tại `/staff/bookings` (`E42`) → Duyệt đơn (`E11`) → Check-in (`E15`, ảnh lên Supabase) → Chăm sóc Combo + Phát sinh (`E61`/`E20`/`E21`, ảnh thành phẩm Supabase) → Phụ phí + F5 xác minh bền vững (`E22a`/`E10b`) → Lập hóa đơn (`E23`) → Thu hồi (`E25`) → Lập lại & Thu tiền (`E23`/`E26`) → Bàn giao (`E19`)**.
