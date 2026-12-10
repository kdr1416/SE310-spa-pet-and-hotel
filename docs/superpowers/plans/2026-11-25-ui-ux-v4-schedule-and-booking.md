# Kế Hoạch Nâng Cấp UI/UX v4 — Lịch Làm Việc & Đặt Lịch (Spa, Combo, Hotel)

**Goal:** Nâng cấp toàn bộ trải nghiệm người dùng cho Lịch làm việc (`Admin` & `Staff`) và Đặt lịch (`/booking` & Đơn tại quầy) theo phong cách tối giản v4 (không AI slop), chia thành 2 pha an toàn để triển khai ngay trên Neon mà không làm gián đoạn schema đang chạy.

## Pha 1 — Triển khai ngay (Không đổi Schema DB / Không cần Migration)

### 1. Backend (`.NET 9 Web API` — Additive, không sửa migration cũ)
- **`GET /api/internal/shift-windows`** (quyền `SCHEDULE_REGISTER`): trả về danh sách `ShiftWindowDto[]` (`maDot`, `tuNgay`, `denNgay`, `moAt`, `dongAt`) sắp xếp tăng dần theo `tuNgay`, phục vụ thanh đợt đăng ký cho cả Admin và Staff sau khi F5.
- **`POST /api/internal/shift-registrations/{id}/cancel`** (quyền `SCHEDULE_REGISTER` hoặc `SCHEDULE_APPROVE`):
  - `STAFF`: chỉ được hủy yêu cầu `PENDING` của chính mình (chuyển `REJECTED`, không cho hủy ca `APPROVED`).
  - `ADMIN` (`SCHEDULE_APPROVE`): được hủy ca `PENDING` hoặc `APPROVED` (giữ nguyên toàn bộ guard bảo vệ assignment & công suất cam kết như `E55`), chuyển `REJECTED` kèm lý do lưu audit để nhân viên có thể yêu cầu lại (`E28`).
- **Bổ sung `TenNhanVien` (optional) vào `ShiftRegistrationDto`** để Board hiển thị tên thật thay vì `NV #2`.
- **xUnit test:** `backend/tests/PetSpa.Tests/Scheduling/WorkScheduleUiSupportTests.cs` kiểm chứng sắp xếp tăng dần đợt, Staff hủy `PENDING` / bị chặn hủy `APPROVED`, và Admin hủy ca.

### 2. Frontend — Nâng cấp `LiveScheduleWorkspace.vue` (Master-Detail Board v4)
- Thanh đợt đăng ký sắp xếp tăng dần theo thời gian (`GET /api/internal/shift-windows`), bỏ điều hướng tuần thừa.
- Đợt đã đóng: Board chỉ hiển thị ca `APPROVED` (chỉ đọc), ẩn nút thao tác và mục bị từ chối.
- Đợt đang mở:
  - Lưới 7 ngày × Các ca siêu thoáng (chỉ hiện tên + chấm màu trạng thái trong ô).
  - Khung chi tiết cố định bên phải (**Inspector Panel**) chứa toàn bộ nút thao tác rộng rãi: Admin (`Duyệt`, `Từ chối`, `Điều chuyển`, `Hủy ca`), Staff (`+ Yêu cầu làm ca này`, `Hủy yêu cầu đang chờ`).
  - Khu vực thu gọn bên dưới Board chứa riêng `REJECTED` (bên Staff có nút **`Yêu cầu lại`**).

### 3. Frontend — Nâng cấp `LiveSpaBookingForm.vue` (v4)
- **Danh mục Combo & Dịch vụ Spa lẻ trực quan** hiển thị giá theo size cân nặng (`khoangSize`); chọn Combo tự động bỏ chọn & đánh dấu **`Đã có trong Combo`** cho các dịch vụ thành phần (`combo.thanhPhan`).
- **Ngày tiếp nhận & Ca tiếp nhận:** Chỉ cho chọn các ngày còn ca mở nhận khách (`moNhanKhach && maKhungGio != null`); tự động kiểm tra sức chứa (`E03`) hiển thị `slotConLai`, `phutConLai` và cảnh báo rõ nếu tổng phút dịch vụ vượt `phutConLai`.
- **Lưu trú Hotel:** Chọn Ngày nhận + Ca nhận & Ngày trả (Ca trả dời sang Pha 2 — quyết định 2026-11-25, xem spec `2026-11-25-live-booking-form-ux-redesign-design.md` §7), chọn loại phòng bằng Room Cards hiển thị tình trạng phòng trống từng đêm từ `E03.phong[]`, cột tóm tắt tách bạch Spa/Combo + Hotel + Cọc 30%.

## Pha 2 — Mở rộng Schema DB (Thực hiện riêng sau khi duyệt Migration Neon)
1. **Migration 1 (`dang_ky_ca`):** Mở rộng `ShiftRegistrationState` thêm `PROPOSED` (Admin đề xuất ca) và `TRANSFER_PENDING` (Điều chuyển chờ nhân viên xác nhận) + cột `ngay_dich`, `ca_dich_id` + cập nhật check constraint `ck_dang_ky_ca_trang_thai_values`.
2. **Migration 2 (`don_dat_lich`) — theo D20 (`docs/requirements/scope-and-decisions.md` §7):** Thêm `ca_tra_id` (nullable) trên `don_dat_lich`, cùng snapshot phụ thu trả muộn cho từng pet có phòng. **Không** thêm `gia_moi_ca`: giá vẫn là giá/đêm × số đêm, cộng 50% giá/đêm nếu ca trả có `gioBatDau` ≥ 12:00; gửi trong ngày (`ngayTra == ngayNhan`) tính 50% giá/đêm. Tỉ lệ 50% là một mức chung, lưu ở cấu hình. Cập nhật `Availability` (đơn 0 đêm giữ phòng chính ngày đó), `BookingCreate`, `InvoiceService`, `DepositService` (phụ thu tính vào cọc 30%), cùng `frontend/src/utils/pricing.js`. Thêm `maKhungGioTra` vào E03/E04/E05 cần duyệt riêng thay đổi API contract. xUnit nghiệm thu dùng đúng 3 ví dụ trong bảng D20.
