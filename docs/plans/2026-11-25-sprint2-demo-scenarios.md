# Kịch Bản Demo & Kiểm Thử Live Full-Stack — PetSpa & Hotel (Sprint 1 + Sprint 2)

Tài liệu này tổng hợp quy trình khởi động hệ thống ở chế độ **Live Full-Stack** (`VITE_USE_MOCK_API=false`) và **6 kịch bản demo End-to-End** phủ toàn bộ các luồng nghiệp vụ Sprint 1 + Sprint 2 trên hạ tầng thực tế (**PostgreSQL Neon**, **Supabase Storage private bucket + Signed URL**, **MailKit Gmail SMTP**).

---

## 1. Chuẩn bị trước khi Demo

### 1.1. Công cụ & tài nguyên cần sẵn sàng
- **2 cửa sổ trình duyệt:**
  - Cửa sổ 1 (Thường): đăng nhập tài khoản **`admin`**.
  - Cửa sổ 2 (Ẩn danh): luân phiên đóng vai **Khách hàng** (`/booking`, `/tracking`), **`staff1`** (Lễ tân) và **`staff2`** (Kỹ thuật viên Spa).
- **Ảnh mẫu (JPEG/PNG/WebP, < 5MB):** 3–4 file ảnh để test giấy tiêm chủng, ảnh tiếp nhận (check-in), ảnh thành phẩm chăm sóc và biên lai hoàn cọc.
- **Hộp thư Gmail thật:** để kiểm tra email xác nhận đặt lịch (`E04`) và gửi lại mã tra cứu (`E50`) qua MailKit.

### 1.2. Khởi động Backend (.NET Web API — `http://localhost:5022`)
Mở **Terminal 1** tại thư mục gốc repository, nạp cấu hình từ `backend/.env` (đã có kết nối Neon, Supabase Storage, MailKit SMTP, JWT) rồi chạy API:

```powershell
# 1. Nạp biến môi trường từ backend/.env vào phiên PowerShell hiện tại
$petspaEnvPath = Join-Path (Get-Location) 'backend/.env'
foreach ($petspaEnvLine in [IO.File]::ReadAllLines($petspaEnvPath)) {
    if ([string]::IsNullOrWhiteSpace($petspaEnvLine) -or $petspaEnvLine.TrimStart().StartsWith('#')) { continue }
    $petspaEnvParts = $petspaEnvLine.Split('=', 2)
    $petspaEnvName = $petspaEnvParts[0].Trim()
    $petspaEnvValue = $petspaEnvParts[1].Trim()
    if ($petspaEnvValue.Length -ge 2 -and (
        ($petspaEnvValue.StartsWith('"') -and $petspaEnvValue.EndsWith('"')) -or
        ($petspaEnvValue.StartsWith("'") -and $petspaEnvValue.EndsWith("'")))) {
        $petspaEnvValue = $petspaEnvValue.Substring(1, $petspaEnvValue.Length - 2)
    }
    [Environment]::SetEnvironmentVariable($petspaEnvName, $petspaEnvValue, 'Process')
}
Remove-Variable petspaEnvLine, petspaEnvParts, petspaEnvName, petspaEnvValue -ErrorAction SilentlyContinue

# 2. Khởi động Backend
dotnet run --project backend/src/PetSpa.Api --launch-profile http
```

- **Kiểm tra nhanh:** Mở `http://localhost:5022/api/catalog` thấy trả về JSON danh mục từ Neon.
- *(Nếu DB Neon mới tinh chưa từng bootstrap, chạy 1 lần `dotnet ef database update --project backend/src/PetSpa.Api --startup-project backend/src/PetSpa.Api` và chạy seed với `$env:SeedData__Enabled = 'true'` cùng 3 mật khẩu ≥ 12 ký tự theo [backend/README.md](../../backend/README.md).)*

### 1.3. Khởi động Frontend (Vue 3 + Vite — `http://localhost:5173`)
Mở **Terminal 2** tại thư mục gốc repository:

```powershell
$env:VITE_USE_MOCK_API="false"
$env:VITE_API_BASE_URL="http://localhost:5022/api"
npm --prefix frontend run dev
```

Mở trình duyệt tại **`http://localhost:5173`**.

### 1.4. Tài khoản sử dụng khi Demo
| Tên đăng nhập | Vai trò | Phạm vi thao tác chính |
|---|---|---|
| `admin` | `ADMIN` | Toàn quyền (mở/duyệt/điều chuyển ca, hoàn cọc, hủy riêng thú cưng, duyệt nhận sớm, thu hồi hóa đơn) |
| `staff1` | `STAFF` | Lễ tân (xem/duyệt đơn, tạo đơn tại quầy, tra cứu khách, xác nhận thu cọc 30%, check-in, phụ phí, lập/thu hóa đơn, bàn giao) |
| `staff2` | `STAFF` | Kỹ thuật viên Spa (xem công việc được gán, chăm sóc, hoàn tất bước Combo/phát sinh, tải ảnh nhật ký & thành phẩm) |

---

## 2. Các Kịch Bản Demo Chi Tiết

### Kịch bản 1 — Phân quyền & Lịch làm việc / Ca kíp (Cụm 6 + Cụm 5)
> **APIs:** `E01`, `E54`, `E28`, `E27`, `E29`, `E55`  
> **Mục tiêu:** Chứng minh phân quyền live theo `user.quyen` và chuẩn bị ca `APPROVED` cho `staff1`/`staff2` phục vụ bước check-in.

1. **Đăng nhập Admin (`E01`):**
   - Tại `/login`, đăng nhập `admin`.
   - **Kỳ vọng:** Thấy đầy đủ menu Admin; thanh bên hiển thị thông báo kết nối Backend live.
2. **Admin mở đợt đăng ký ca (`E54`):**
   - Vào `/admin/staff-schedule` → mục **Mở đợt đăng ký ca**.
   - Chọn `Từ ngày` = hôm nay, `Đến ngày` = +7 ngày, `Mở đăng ký` = trước giờ hiện tại, `Đóng đăng ký` = +5 ngày → bấm **Tạo đợt đăng ký ca**.
   - **Kỳ vọng:** Thông báo tạo đợt thành công; Neon có bản ghi mới trong bảng `dot_dang_ky_ca`.
3. **Staff đăng ký ca & xem lịch (`E28`, `E27`):**
   - Mở cửa sổ Ẩn danh → đăng nhập `staff1` → quan sát menu chỉ hiển thị các mục thuộc quyền lễ tân.
   - Vào `/staff/dashboard` → không thấy form Admin và không có ô lọc `Mã nhân viên`.
   - Chọn ngày hôm nay + Ca hiện tại → bấm **Đăng ký ca**.
   - **Kỳ vọng:** Dòng mới xuất hiện với trạng thái `PENDING` (không bị lỗi `403` từ `E27`). Đăng xuất và lặp lại tương tự cho `staff2` ở cùng ngày/ca.
4. **Admin duyệt ca & điều chuyển ca (`E29`, `E55`):**
   - Quay lại cửa sổ `admin` → `/admin/staff-schedule` → bấm **Tải lịch**.
   - Bấm **Duyệt** (`E29 APPROVE`) cho cả `staff1` và `staff2` → trạng thái chuyển `APPROVED` (đồng thời là lịch đã công bố theo D11).
   - *(Test điều chuyển):* Duyệt 1 ca tương lai của `staff1` → bấm **Điều chuyển ca (`E55`)** sang ca khác + nhập lý do → **Kỳ vọng:** cập nhật ngày/ca mới và hiển thị `Điều chuyển: <lý do>`.

---

### Kịch bản 2 — Đặt lịch Hotel + Combo, Cọc 30%, Duyệt đơn & MailKit (Cụm 1 + Cụm 3)
> **APIs:** `E02`, `E64`, `E03`, `E04`, `E10b`, `E42`, `E13`, `E11`, `E50`, `E09`  
> **Mục tiêu:** Chứng minh khách đặt Hotel + Combo giữ sức chứa thật, gửi email qua MailKit, Staff thu cọc 30% ngay tại `/staff/bookings`, dời lịch, gửi lại mã và khách tự hủy.

1. **Khách đặt Hotel + Combo (`E03`, `E04`):**
   - Vào `/booking` (chế độ khách, không cần đăng nhập).
   - Điền Họ tên, SĐT 10 chữ số, **Email thật của bạn**.
   - Thú cưng 1: chọn **Combo Spa** + chọn **Phòng lưu trú Hotel** + đính kèm 1 ảnh giấy tiêm chủng.
   - Chọn `Ngày nhận` = hôm nay, `Ngày trả Hotel` = +2 ngày, chọn **Ca** → quan sát dòng ước tính **cọc 30%**.
   - Bấm **Kiểm tra chỗ (`E03`)** → bấm **Gửi yêu cầu đặt lịch (`E04`)**.
   - **Kỳ vọng:**
     - Nhận `trackingCode` trên màn hình.
     - Hộp thư Gmail nhận email xác nhận từ **MailKit**.
     - Ảnh giấy tiêm chủng được tải lên **Supabase private bucket**.
     - Neon tạo đơn `PENDING` kèm bản ghi `tien_coc` trạng thái `CHO_THU`.
2. **Staff xác nhận thu cọc 30% tại quầy (`E10b`, `E42`):**
   - Đăng nhập `staff1` → vào `/staff/bookings` (lọc `PENDING`) → bấm **Chi tiết** (gọi `E10b`).
   - Quan sát panel **Tiền cọc 30% · CHO_THU** hiển thị ngay trong chi tiết đơn (Staff không cần vào `/admin/finance`).
   - Nhập đúng số tiền yêu cầu → bấm **Xác nhận thu cọc (`E42`)**.
   - **Kỳ vọng:** Cọc chuyển `DA_DAP_UNG` trong Neon.
3. **Dời lịch (`E13`) & Duyệt đơn (`E11`):**
   - *(Nếu dùng tài khoản có quyền `BOOKING_RESCHEDULE` như `admin`)*: thử đổi ca/ngày trả trong mục **Dời lịch hẹn (`E13`)** kèm lý do → kiểm tra lịch cập nhật.
   - Bấm **Xác nhận đơn (`E11`)** → đơn chuyển `CONFIRMED`.
4. **Gửi lại mã tracking (`E50`) & Khách tự hủy (`E09`):**
   - Tạo thêm 1 đơn Spa phụ (chưa check-in, cách giờ ca ≥ 2 tiếng).
   - Vào `/tracking` → mở **Bạn quên mã lịch hẹn?** → nhập SĐT + Email → bấm **Gửi lại mã (`E50`)** → **Kỳ vọng:** nhận thông báo 202 và Gmail nhận lại mã tracking qua **MailKit**.
   - Tra cứu đơn Spa phụ bằng `trackingCode` + SĐT → nhập lý do ở mục **Hủy lịch hẹn (`E09`)** → bấm **Xác nhận hủy lịch hẹn** → **Kỳ vọng:** đơn chuyển `CANCELLED` (`CUSTOMER_CANCELLED`).

---

### Kịch bản 3 — Tra cứu khách, Sửa thú cưng, Tạo đơn tại quầy, Check-in & Đổi KTV (Cụm 1 + Cụm 2)
> **APIs:** `E06`, `E07`, `E05`, `E14`, `E62`, `E15`, `E16`  
> **Mục tiêu:** Chứng minh quy trình lễ tân tại quầy, tiếp nhận thú cưng có ảnh thật và chuyển giao KTV giữa ca.

1. **Tra cứu khách (`E06`), Sửa thú cưng (`E07`) & Tạo đơn tại quầy (`E05`):**
   - Ở `/staff/bookings`, bấm **Tạo đơn tại quầy**.
   - Nhập SĐT khách ở Kịch bản 2 vào khung **Tra cứu hồ sơ khách hàng (`E06`)** → hiện thông tin khách + thú cưng cũ.
   - Bấm **Sửa thú cưng (`E07`)** → cập nhật `Ghi chú dị ứng` → lưu → xác minh lưu vào bảng `thu_cung`.
   - Bấm **Chọn tạo đơn** → form tự điền thông tin khách & thú cưng → chọn dịch vụ → Kiểm tra chỗ → bấm **Tạo đơn tại quầy (`E05`)** → tạo thành công.
2. **Check-in (`E15`) & Phân công lại KTV (`E16`):**
   - Mở lại đơn Hotel + Combo ở Kịch bản 2 (đang `CONFIRMED`) → bấm **Tiếp nhận (`E15`)**.
   - Chọn ca hiện tại, chọn **`staff1`**, nhập cân nặng thực tế, tình trạng lông (`E62`), ghi chú sức khỏe, quyết định giá, tick đồng thuận, chọn **ảnh tiếp nhận** → bấm **Xác nhận tiếp nhận**.
   - Sau khi thú cưng sang `WAITING`, bấm **Đổi KTV (`E16`)** → chọn **`staff2`** + nhập lý do → xác nhận.
   - **Kỳ vọng:** Ảnh tiếp nhận lưu lên **Supabase private bucket**; đăng nhập `staff2` vào `/staff/care-tasks` (`E38`) thấy ngay thú cưng vừa được chuyển giao.

---

### Kịch bản 4 — Chăm sóc Combo, Dịch vụ phát sinh & Ảnh Supabase Signed URL (Cụm 2)
> **APIs:** `E20`, `E21`, `E38`, `E61`, `E17`, `E18`, `E08`  
> **Mục tiêu:** Chứng minh quy trình chăm sóc Combo từng bước, thêm/hủy dịch vụ phát sinh và hiển thị ảnh private qua Signed URL.

1. **Thêm dịch vụ phát sinh (`E20`) & Hủy dịch vụ phát sinh (`E21 CANCEL`):**
   - Ở cửa sổ `admin` → mở chi tiết đơn đang `IN_PROGRESS` → bấm **Thêm dịch vụ phát sinh (`E20`)** → chọn 1 dịch vụ lẻ + ca + lý do → lưu.
   - *(Tùy chọn)* Thêm thêm 1 dịch vụ phát sinh thứ 2 rồi bấm **Hủy dịch vụ (`E21 CANCEL`)** (quyền `PET_CANCEL_LINE`) → xác minh chuyển `HUY`.
2. **Chăm sóc & Hoàn tất từng bước Combo (`E17`, `E61`, `E21 COMPLETE`):**
   - Ở cửa sổ `staff2` → `/staff/care-tasks` → mở thú cưng → bấm **START** (`IN_PROGRESS`).
   - Kiểm tra dropdown hành động: **`READY` đang bị vô hiệu hóa** kèm thông báo phải hoàn tất các bước Combo trước.
   - Bấm **Hoàn tất bước (`E61`)** cho từng thành phần Combo và **Hoàn tất dịch vụ (`E21 COMPLETE`)** cho dịch vụ phát sinh.
   - *(Tùy chọn)* Thêm 1 nhật ký chăm sóc kèm ảnh (`E18`).
   - Khi xong hết, **`READY` được mở khóa** → chọn `READY` + tải **ảnh thành phẩm** → bấm **Xác nhận hành động**.
   - **Kỳ vọng:**
     - Ảnh thành phẩm lưu lên **Supabase private bucket**.
     - Ảnh hiển thị rõ ở `/staff/care-tasks` và cả trên trang `/tracking` (`E08`) của khách hàng thông qua **Signed URL**.

---

### Kịch bản 5 — Phụ phí bền vững sau F5, Thu hồi hóa đơn & Thanh toán (Cụm 4)
> **APIs:** `E22a`, `E10b`, `E22b`, `E22c`, `E23`, `E25`, `E26`, `E19`  
> **Mục tiêu:** Chứng minh `BookingResponse.PhuPhi` đồng bộ bền vững sau reload, hóa đơn tổng hợp đủ loại khoản thu, thu hồi `UNPAID → REVOKED` và lập lại có `thayTheHoaDon`.

1. **Thêm / F5 Reload / Sửa / Hủy phụ phí (`E22a`, `E10b`, `E22b`, `E22c`):**
   - Mở chi tiết đơn (thú cưng đã `READY`) → mục **Phụ phí phát sinh**:
     - Thêm phụ phí 1 (ví dụ: *"Gỡ rối lông"*, `50000`, lý do) → lưu (`E22a`).
     - Thêm phụ phí 2 (ví dụ: *"Đón trễ"*, `30000`, lý do) → lưu (`E22a`).
   - **Bấm F5 tải lại toàn bộ trang**, mở lại chi tiết đơn (`E10b`).
   - **Kỳ vọng:** Cả 2 phụ phí vẫn hiển thị đầy đủ từ `BookingResponse.PhuPhi` (Neon).
   - Bấm **Sửa (`E22b`)** phụ phí 1 thành `70000`; bấm **Hủy (`E22c`)** phụ phí 2 kèm lý do → phụ phí 2 hiện badge `Đã hủy`.
2. **Hóa đơn tổng hợp (`E23`) → Thu hồi (`E25`) → Lập lại (`E23`) → Thu tiền (`E26`) → Bàn giao (`E19`):**
   - Bấm **Lập hóa đơn (`E23`)** → kiểm tra bảng hiển thị đủ các dòng badge `HOTEL`, `SPA`, `PHU_PHI`, khấu trừ `Cọc khấu trừ` và số tiền `Còn phải trả`.
   - Ở cửa sổ `admin` (có `INVOICE_REVOKE`), nhập lý do ở mục **Thu hồi hóa đơn (`E25`)** → bấm **Thu hồi hóa đơn**.
   - **Kỳ vọng:** Hóa đơn chuyển `REVOKED`, QR bị ẩn, nút **Lập hóa đơn** hiện lại.
   - Bấm **Lập hóa đơn** lần 2 → thấy badge **`Thay thế hóa đơn #<mã cũ>`**.
   - Nhập số tiền thực nhận & tiền thối → bấm **Xác nhận thu tiền thực tế (`E26`)** → hóa đơn chuyển `PAID`.
   - Tick xác nhận & bấm **Bàn giao (`E19`)** → thú cưng chuyển `DONE`, đơn chuyển `COMPLETED`.

---

### Kịch bản 6 — Ngoại lệ bàn giao, Zero-due `PAID` & Hoàn cọc kèm ảnh Supabase (Cụm 3 + Cụm 4)
> **APIs:** `E48`, `E47`, `E49`, `E23` (zero-due), `E43`, `E44`, `E46`, `E45`  
> **Mục tiêu:** Chứng minh các tình huống ngoại lệ phức tạp: nhận sớm 1 bé, hủy riêng 1 bé, hóa đơn zero-due tự động `PAID` không gọi `E26`, và hoàn cọc kèm chứng từ.

1. **Chuẩn bị:** Tạo 1 đơn **Hotel gồm 2 thú cưng** (Thú cưng A và Thú cưng B) → xác nhận thu cọc 30% (`E42`) → duyệt đơn (`E11`) → check-in cả 2 thú cưng (`E15`).
2. **Duyệt nhận sớm (`E48`):**
   - Cho Thú cưng A hoàn tất lên `READY` (Thú cưng B vẫn `WAITING`/`IN_PROGRESS`).
   - Đăng nhập `admin` → trên Thú cưng A bấm **Duyệt nhận sớm (`E48`)** + nhập lý do.
   - **Kỳ vọng:** Thú cưng A chuyển `DONE` (`nhan_som = true`), đơn vẫn giữ `IN_PROGRESS`.
3. **Hủy riêng thú cưng (`E47`) & Trả thú cưng đã hủy (`E49`):**
   - Trên Thú cưng B, `admin` bấm **Hủy riêng thú cưng (`E47`)** với `soDemDaO = 0` + nhập lý do → Thú cưng B chuyển `CANCELLED`.
   - Bấm **Trả thú cưng đã hủy (`E49`)** → **Kỳ vọng:** Neon ghi `tra_lai_at`, trạng thái vẫn giữ `CANCELLED` (không đổi giả sang `DONE`).
4. **Zero-due Invoice (`conPhaiTra = 0`) & Hoàn cọc dư kèm ảnh chứng từ (`E43`–`E46`):**
   - Nếu tiền cọc đã thu ≥ tổng tiền còn lại của đơn → bấm **Lập hóa đơn (`E23`)** → **Kỳ vọng:** hóa đơn tự động **`PAID`**, hiện thông báo *"Cọc đã khấu trừ đủ — hóa đơn tự động xác nhận PAID, không cần thu thêm"*, không hiển thị form `E26`.
   - Vào `/admin/finance` (tab **Khiếu nại / hoàn tiền**):
     - Mục **Danh sách Cọc 30% (`E43`)** → bấm **Tạo lệnh hoàn cọc (`E44`)** cho phần cọc dư.
     - Chuyển sang mục **Lệnh hoàn cọc (`E46`)** → bấm **Xác nhận đã hoàn tiền (`E45`)**, nhập mã tham chiếu và **tải ảnh biên lai chuyển khoản**.
     - **Kỳ vọng:** Lệnh hoàn chuyển `DA_HOAN` trong Neon và ảnh biên lai được lưu lên **Supabase private bucket** (key `"bangChung"`).

---

## 3. Bảng Checklist Nghiệm Thu Nhanh

- [ ] **Phân quyền (Cụm 6):** `admin`, `staff1`, `staff2` thấy đúng menu và nút thao tác theo `user.quyen`.
- [ ] **Lịch & Ca kíp (Cụm 5):** Mở đợt (`E54`) → Đăng ký (`E28`) → Xem lịch không 403 (`E27`) → Duyệt (`E29`) → Điều chuyển (`E55`).
- [ ] **Hotel/Combo & Tracking (Cụm 1):** Đặt Hotel+Combo (`E03`/`E04`) → Email MailKit → Đơn tại quầy (`E05`) → Chi tiết (`E10b`) → Dời lịch (`E13`) → Gửi lại mã (`E50`) → Khách hủy (`E09`).
- [ ] **Khách/Thú cưng & Chăm sóc (Cụm 2):** Tra cứu (`E06`) → Sửa pet (`E07`) → Đổi KTV (`E16`) → Hoàn tất bước Combo (`E61`) → Dịch vụ phát sinh (`E20`/`E21`) → Ảnh Supabase Signed URL.
- [ ] **Cọc 30% & Ngoại lệ (Cụm 3):** Staff thu cọc tại `/staff/bookings` (`E42`) → Nhận sớm (`E48`) → Hủy riêng pet (`E47`) → Trả pet hủy (`E49`) → Hoàn cọc kèm ảnh Supabase (`E43`–`E46`).
- [ ] **Phụ phí & Hóa đơn (Cụm 4):** Phụ phí bền vững sau F5 (`E22a`/`E10b`/`E22b`/`E22c`) → Thu hồi (`E25`) → Lập lại có `thayTheHoaDon` (`E23`) → Zero-due tự động `PAID` → Thu tiền (`E26`) → Bàn giao (`E19`).
