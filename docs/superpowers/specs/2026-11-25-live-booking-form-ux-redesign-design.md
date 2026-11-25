# Design Spec — Tái Thiết Kế UI/UX Màn Hình Đặt Lịch (`LiveSpaBookingForm`)

**Ngày:** 2026-11-25  
**Trạng thái:** Đã duyệt — đã triển khai. Plan: `docs/superpowers/plans/2026-11-25-live-booking-form-ux-redesign.md`  
**Phạm vi:** Frontend Vue 3 (`frontend/src/components/booking/LiveSpaBookingForm.vue`, `LiveBookingWorkspace.vue`, `CustomerLookupPanel.vue` và các test liên quan). Không thay đổi API contract hoặc schema Backend.  
**Cập nhật 2026-11-25 (bổ sung 3 yêu cầu):** gợi ý hồ sơ thú cưng theo SĐT, ngày trả Hotel dễ chọn, gộp Ngày & Ca thành 1 bộ chọn — xem §1 (8–10), §4.2, §7.  
**Chuẩn tham chiếu:**
- API Contract: `docs/design/api-contract.md` (`E02`, `E64`, `E03`, `E04`, `E05`)
- Business Decisions: `docs/requirements/scope-and-decisions.md` (`D02`, `D04–D07`, `D10`, `D15`, `M2-06`)
- UI/UX Standard: `ui-ux-pro-max` (Priority 1–8: Accessibility, Touch & Interaction, CLS < 0.1, Style Consistency, Forms & Feedback)

---

## 1. Problem Statement

Màn hình đặt lịch live hiện tại (`LiveSpaBookingForm.vue`) tồn tại 7 mâu thuẫn nghiêm trọng về UX/UI:
1. **Lặp đôi điều khiển (Double Controls):** Vừa hiển thị Combo/Service Cards vừa hiển thị 2 `<select>` trùng lặp ngay bên dưới; tương tự vừa có `<select>` chọn ca vừa có Shift Cards.
2. **Mâu thuẫn chọn Combo + Dịch vụ lẻ:** Văn bản ghi *"chọn Combo tự loại trừ dịch vụ lẻ trùng bên trong"*, nhưng logic hiện tại ép XOR cứng (chọn Combo xóa sạch mọi dịch vụ lẻ kể cả dịch vụ không nằm trong Combo).
3. **Bắt bấm 2 nút rời rạc (`Kiểm tra chỗ` → `Gửi`):** Nếu khách chọn xong và bấm thẳng nút Gửi sẽ bị chặn báo lỗi, gây đứt gãy trải nghiệm.
4. **Thứ tự bước ngược tư duy:** Bắt nhập thông tin liên hệ trước khi biết giá/chỗ; chọn phòng Hotel ở Bước 2 nhưng mãi tới Bước 3 mới có ô Ngày trả Hotel.
5. **Chọn ngày kiểu "đoán mù" (Blind Date Picker) & lộ ID kỹ thuật:** `<input type="date">` không cho biết trước ngày nào đóng/hết giờ; kết quả `E03` hiển thị `2026-11-25` và `Phòng #1` thay vì ngày định dạng Việt Nam và tên phòng thật.
6. **Trộn 2 phong cách UI & nhảy layout (CLS):** Viền đen phẳng (`border-slate-900`) trộn với nút gradient cam; mỗi lần đổi ngày mảng ca bị xóa rỗng gây giật layout.
7. **Bó hẹp trong Dialog tại quầy (`internalMode`):** Bố cục 2 cột `sticky` bị chật khi nhúng vào Dialog rộng `56rem` của `LiveBookingWorkspace.vue`.
8. **Khách cũ phải nhập lại thú cưng:** Tra cứu khách (`CustomerLookupPanel` → `E06`) nằm tách rời khỏi form; bấm `Chọn tạo đơn` thì đổ **toàn bộ** pet của khách vào form (kể cả con không đến), và cân nặng cũ được điền sẵn nên nhân viên dễ quên cân lại.
9. **Ngày trả Hotel khó chọn:** Một `<input type="date">` trần, không biết ngày trả có phải ngày nghỉ không (Backend từ chối `CAPACITY_EXCEEDED`/ngày nghỉ trả mới báo lỗi), không thấy số đêm khi chọn.
10. **Ngày & Ca tiếp nhận rối:** Người dùng phải thao tác 3 nơi (ô ngày → `<select>` ca → Shift Cards) và bấm thêm `Kiểm tra chỗ`; không thấy ngày nào còn ca trước khi chọn.

---

## 2. Goals & Non-Goals

### Goals
- **Một bộ điều khiển duy nhất (Zero Double Controls):** Loại bỏ hoàn toàn `<select>` trùng lặp cho Dịch vụ, Combo, Phòng và Ca tiếp nhận; sử dụng duy nhất các thẻ chọn chuẩn truy cập (`<button type="button" :aria-pressed>`).
- **Chọn Combo + Dịch vụ lẻ không trùng:** Cho phép mỗi thú cưng chọn tối đa 1 Combo **cộng thêm** các dịch vụ Spa lẻ không thuộc `combo.thanhPhan`; các dịch vụ lẻ đã nằm trong Combo tự động vô hiệu hóa với nhãn `Đã có trong Combo`.
- **Gợi ý hồ sơ thú cưng theo SĐT (chỉ tại quầy):** Trong `internalMode`, nhập đủ 10 số SĐT → tự gọi `E06` → gợi ý các thú cưng đã lưu dạng chip `Tên · Loài`; nhân viên tích chọn con nào đến hôm nay, **bắt buộc nhập lại cân nặng**, hoặc `+ Thú cưng mới`.
- **Một bộ chọn Ngày & Ca duy nhất (Slot Picker):** Tải trước `E64` cho 7 ngày tới, hiển thị mỗi ngày là 1 hàng kèm các chip ca ngay trên hàng đó — **1 lần bấm chọn cả ngày lẫn ca**. Ngày nghỉ thu gọn thành 1 dòng xám. Ngày xa hơn qua liên kết `Chọn ngày khác…` (tới +90 ngày).
- **Ngày trả Hotel dạng chip số đêm:** Sau khi chọn ca nhận, nếu có pet lưu trú thì hiện hàng chip `T5 27/11 · 1 đêm`, `T6 28/11 · 2 đêm`… lấy từ cùng dữ liệu `E64` (ngày nghỉ trả bị vô hiệu hóa) + `Ngày khác…`.
- **Tự động kiểm tra sức chứa (`E03`):** Tự gọi `E03` (debounce 250ms) khi đủ điều kiện, hiển thị `slotConLai`, `phutConLai` (cảnh báo rõ nếu tổng phút dịch vụ vượt `phutConLai`) và tình trạng từng đêm theo **tên phòng thật** từ `catalog.rooms`.
- **Thống nhất hệ thống thiết kế & Dialog-safe:** Áp dụng 1 bảng màu ấm nhất quán của PetSpa (`#faf8f5` nền, `#c2410c` nhấn, `#0d9488` focus ring), vùng bấm ≥ 44px, giữ khung chống CLS; tự động chuyển 1 cột khi `internalMode === true`.

### Non-Goals
- Không thay đổi Backend API, DTO hoặc database schema (giữ nguyên `E02`, `E64`, `E03`, `E04`, `E05`).
- Không thay đổi `MockBookingForm.vue` (chế độ mock giữ nguyên).
- Không triển khai phụ thu trả muộn / gửi Hotel trong ngày trong spec này. Cách tính đã chốt ở **D20** (`docs/requirements/scope-and-decisions.md` §7) nhưng thuộc Pha 2 vì cần migration `ca_tra_id`. Spec này vẫn tính giá/đêm × số đêm như hiện tại.
- **Không chọn Ca trả Hotel** trong spec này — *quyết định của người dùng 2026-11-25:* để sang Pha 2 cùng migration `ca_tra_id` (xem `docs/superpowers/plans/2026-11-25-ui-ux-v4-schedule-and-booking.md`). UI ghi rõ *"Giờ trả cụ thể: nhân viên sẽ liên hệ xác nhận"*.
- **Không gợi ý thú cưng trên trang khách `/booking`** — *quyết định của người dùng:* tránh lộ dữ liệu khi chỉ biết SĐT (api-contract: pet cũ chỉ dùng ID sau proof hoặc xác minh quầy). Luồng OTP `E39–E41` chưa có endpoint, để sau.
- **Không cập nhật cân nặng trong hồ sơ thú cưng (`ThuCung.CanNang`)** khi tạo đơn — *quyết định của người dùng:* cân nặng mới chỉ là snapshot `ChiTietDon.CanNangKhaiBao` (đúng hành vi Backend hiện tại). Sửa hồ sơ vẫn qua `E07` (`Sửa thú cưng`).

---

## 3. Alternatives Considered

| Quyết định | Phương án đã chọn | Phương án thay thế | Lý do chọn |
|---|---|---|---|
| **Hiển thị chọn ngày + ca** | Slot Picker: 7 hàng ngày × chip ca (1 lần bấm) + `Chọn ngày khác…` | (a) Date Strip ngang + Shift Cards riêng (bản nháp trước); (b) chỉ `<input type="date">` + `<select>` | (a) vẫn là 2 bước và phải nhìn 2 vùng; (b) đoán mù. Slot Picker cho thấy ngay "ngày nào còn ca nào". Trade-off: 7 lần gọi `E64` song song khi mở form (chấp nhận được; nếu chậm, Pha sau có thể thêm query khoảng ngày cho `E64`). |
| **Ngày trả Hotel** | Chip ngày kèm số đêm, tái dùng dữ liệu `E64` đã tải | Stepper `− N đêm +` | Chip cho thấy ngày trả có phải ngày nghỉ không ngay trên chip; stepper phải tự suy ra ngày. |
| **Gợi ý thú cưng** | Tra cứu inline trong form (chỉ `internalMode`), chọn từng pet | Giữ `CustomerLookupPanel` tách rời, đổ toàn bộ pet | Nhân viên không phải rời form; chỉ pet thực sự đến mới vào đơn; cân nặng để trống buộc cân lại. |
| **Gọi `E03 checkAvailability`** | Tự động gọi (debounce 250ms) khi đủ input + nút phụ `Cập nhật lại` | Chỉ gọi khi bấm nút `Kiểm tra chỗ` | Xóa ma sát phải bấm 2 nút; vẫn giữ `data-testid="availability"` cho nút cập nhật lại và bảo toàn tính idempotent khi gửi đơn. |
| **Chọn Dịch vụ + Combo** | `comboId` + `extraServiceIds[]` (loại trừ dịch vụ thuộc `combo.thanhPhan`) | Giữ XOR cứng 1 dịch vụ hoặc 1 combo | Khớp đúng `BookingCreate.thuCung[].dichVu: ServiceSelection[]` của Backend và nhu cầu thực tế (Combo Tắm+Cắt + Vệ sinh tai). |

---

## 4. Kiến Trúc Luồng 3 Bước & Mô Hình Dữ Liệu

### 4.1. Thứ tự hiển thị trên màn hình
- **Trang khách (`/booking`, `internalMode = false`):** Bố cục 2 cột `lg:grid-cols-[1fr_340px]` (trái: 3 bước form; phải: Cột Tóm tắt `sticky top-20` + nút CTA duy nhất).
- **Dialog Tạo đơn tại quầy (`internalMode = true`):** Bố cục 1 cột (`grid-cols-1`), Cột Tóm tắt nằm gọn cuối form trước nút `Tạo đơn tại quầy` (không `sticky`).

| Chế độ | Thứ tự bước | Lý do |
|---|---|---|
| Khách `/booking` | 1. Thú cưng & Dịch vụ → 2. Ngày & Ca → 3. Liên hệ | Khách thấy giá/chỗ trước khi phải để lại thông tin. |
| Quầy (`internalMode`) | 0. Khách hàng (SĐT) → 1. Thú cưng & Dịch vụ → 2. Ngày & Ca | Gợi ý pet phụ thuộc SĐT nên SĐT phải đứng đầu; không cần Bước 3 vì liên hệ đã ở Bước 0. |

### 4.2. Chi tiết từng bước

#### Bước 0 — Khách hàng (chỉ `internalMode`)
- Ô `soDienThoai` (`inputmode="numeric"`, `data-testid="phone"`) đứng đầu form. Khi đủ đúng 10 chữ số → gọi `bookingService.lookupCustomer({ soDienThoai })` (`E06`), debounce 300ms, chống race bằng `lookupSequence` (bỏ kết quả của SĐT cũ).
- Kết quả:
  - **0 khách:** dòng trạng thái *"Khách mới — nhập họ tên và email"*; hiện `hoTen`, `email` trống; `maKhachHang = undefined`.
  - **1 khách:** tự điền `hoTen`, `email` (vẫn sửa được), gán `maKhachHang`; hiện danh sách **chip gợi ý thú cưng** `Milo · Chó`, `Mun · Mèo` (`<button type="button" :aria-pressed>`, `data-testid="pet-suggestion-{maThuCung}"`).
  - **≥ 2 khách cùng SĐT:** hiện danh sách khách (tên + email che bớt) để nhân viên chọn 1; chưa chọn thì chưa hiện chip pet.
  - **Lỗi `E06`:** hiện lỗi inline, form vẫn dùng được như khách mới (không chặn tạo đơn).
- **Chọn chip pet** → thêm 1 mục vào `pets[]` với `maThuCung`, `tenThuCung`, `loaiPet` **chỉ đọc** (hiển thị dạng nhãn, không phải ô nhập) và **`canNangKhaiBao` để trống, bắt buộc nhập**; placeholder hiển thị *"Lần trước: 4.2 kg"* để tham khảo. Bỏ chọn chip → xóa mục pet tương ứng (nếu chưa có dữ liệu dịch vụ thì xóa ngay; nếu đã chọn dịch vụ thì hỏi xác nhận).
- Nút `+ Thú cưng mới` thêm mục pet trống (nhập tên + loài như cũ).
- Đổi SĐT sau khi đã chọn pet gợi ý → xóa các mục pet có `maThuCung` của khách cũ và reset `maKhachHang` (tránh gán pet sai chủ).
- `CustomerLookupPanel` trong `LiveBookingWorkspace` giữ vai trò **tra cứu & sửa hồ sơ (`E07`)**; nút `Chọn tạo đơn` chỉ mở Dialog với SĐT điền sẵn (form tự tra lại), **không đổ toàn bộ pet** như hiện tại.
- Pet có `maThuCung` gửi lên chỉ cần `maThuCung` + `canNangKhaiBao` + dịch vụ (Backend `IsValid` không bắt tên/loài cho pet cũ); không gửi `tenThuCung`/`loaiPet` để tránh hiểu nhầm là đổi hồ sơ.

#### Bước 1 — Thú cưng & Dịch vụ (hỗ trợ nhiều thú cưng)
- **Thông tin cơ bản mỗi thú cưng:** `tenThuCung` (bắt buộc, ≤ 100 ký tự), `loaiPet` (`CHO` | `MEO`), `canNangKhaiBao` (`0.1–150` kg). Khi nhập cân nặng hợp lệ, hiển thị badge size hiện tại (`Size S/M/L/XL` theo `catalog.khoangSize`) và cập nhật giá ngay trên toàn bộ thẻ Combo/Dịch vụ.
  - Pet từ gợi ý (có `maThuCung`): tên + loài hiển thị dạng nhãn chỉ đọc `Milo · Chó · Hồ sơ đã lưu`; chỉ có ô cân nặng (trống, bắt buộc) + ghi chú dị ứng cho lần này.
  - Khi chưa nhập cân nặng, giá trên thẻ hiển thị `Nhập cân nặng để xem giá` thay vì giá sai size.
- **Combo tiết kiệm (Cards):** Bấm để chọn/bỏ chọn 1 Combo (`pet.comboId`). Khi chọn Combo:
  - Tự động loại bỏ khỏi `pet.serviceIds` mọi `maDichVu` xuất hiện trong `combo.thanhPhan`.
  - Hiển thị tên các dịch vụ thành phần và tổng thời lượng phút của Combo.
- **Dịch vụ Spa lẻ (Cards, multi-select):** Bấm để chọn/bỏ chọn nhiều dịch vụ lẻ (`pet.serviceIds: number[]`, lọc bỏ `SPA_ADVANCED`).
  - Dịch vụ có `id` nằm trong `combo.thanhPhan` của Combo đang chọn → `disabled`, hiển thị nhãn `Đã có trong Combo`.
- **Lưu trú Hotel (Room Cards, tùy chọn):** Gồm thẻ `Không lưu trú (0đ)` + danh sách `catalog.rooms` đang hoạt động (tên phòng, giá/đêm).
- **Phụ trợ mỗi thú cưng:** `ghiChuDiUng` (tùy chọn), `vaccinationFile` (ảnh JPEG/PNG/WebP ≤ 5MB, validate bằng `validateImage`).

#### Bước 2 — Ngày & Ca tiếp nhận (+ Ngày trả Hotel)

Bố cục mục tiêu (Slot Picker — **1 lần bấm chọn cả ngày và ca**):

```
Ngày & ca mang thú cưng đến
┌────────────────────────────────────────────────────────────┐
│ Hôm nay  T4 25/11   [Sáng 08:00–11:00 ✕ hết giờ] [Chiều 13:30–17:00] │
│ Ngày mai T5 26/11   [Sáng 08:00–11:00]  [Chiều 13:30–17:00]          │
│ T6 27/11            [Sáng 08:00–11:00]  [Chiều 13:30–17:00]          │
│ T7 28/11 · Nghỉ nhận khách                                           │
│ …                                                                    │
│ Chọn ngày khác…                                                      │
└────────────────────────────────────────────────────────────┘
✓ Còn 4 suất Spa · 180 phút trống (đơn cần 90 phút)      [Cập nhật lại]

Trả thú cưng (Hotel)                       ← chỉ hiện khi có pet lưu trú
[T5 26/11 · 1 đêm] [T6 27/11 · 2 đêm] [T7 28/11 · nghỉ ✕] [CN 29/11 · 4 đêm] [Ngày khác…]
Giờ trả cụ thể: nhân viên sẽ liên hệ xác nhận.
```

- **Tải trước 7 ngày (`E64`):** Khi mount, gọi song song `catalogService.getBookingOptions({ ngay })` cho `[today .. today+6]` (múi giờ `Asia/Ho_Chi_Minh`), lưu vào `optionsByDate: Record<date, Shift[]>`. Mỗi ngày tải lỗi riêng thì hàng đó hiện *"Không tải được — Thử lại"*, không làm hỏng các ngày khác.
- **Mỗi hàng ngày** (`role="group"`, `aria-label="Thứ Năm 26/11"`): nhãn tương đối (`Hôm nay`, `Ngày mai`, `T6`…) + `dd/MM`, rồi các **chip ca** (`<button type="button" :aria-pressed>`, `data-testid="slot-{ngay}-{maCa}"`, `min-h-[44px]`) hiển thị `tenCa` + `HH:mm–HH:mm`.
  - Chip không `bookable(shift)` → `disabled` + nhãn chữ `hết giờ`/`đóng` (không chỉ dựa vào màu).
  - Ngày không có ca nào mở → thu gọn thành 1 dòng xám `T7 28/11 · Nghỉ nhận khách`, không có chip.
  - Bấm chip → gán đồng thời `date` và `selectedMaCa`; chip được chọn viền `#c2410c` + nền `#fff7ed`.
- **Mặc định:** không tự chọn ca (tránh khách gửi nhầm), nhưng **cuộn/đánh dấu ngày mở đầu tiên**; nếu hôm nay hết ca thì hàng hôm nay hiển thị mờ.
- **Chọn ngày khác…:** mở `<input type="date" data-testid="date">` (`min = today`, `max = today + 90`); chọn xong → gọi `E64` ngày đó và chèn thêm 1 hàng cùng định dạng ở cuối danh sách (đánh dấu đã chọn ngày). Không còn `<select>` ca hay Shift Cards riêng.
- **Chống CLS:** khi đang tải, mỗi hàng giữ skeleton cao cố định (`min-h-[52px]`); không xóa trắng danh sách khi đổi ngày.
- **Ngày trả Hotel** (chỉ hiện khi `hasHotel === true` **và** đã chọn ca nhận):
  - **Ngày trả sớm nhất = ngày sau ngày nhận** (tối thiểu 1 đêm). Gửi trong ngày (`ngayTra == ngayNhan`, tính 50% giá/đêm) **chưa hỗ trợ** — thuộc D20, Pha 2 — nên **không** có chip cho chính ngày nhận và `min` của ô ngày luôn là `nextDay(date)`. Đây là chủ ý, không phải sót.
  - Hàng chip `data-testid="checkout-{ngay}"` cho các ngày từ `nextDay(date)` trong phạm vi đã tải; nhãn `T6 27/11 · 2 đêm`. Ngày đóng nhận/trả (không có ca nào `moNhanKhach`) → `disabled` + nhãn `nghỉ`, vì Backend từ chối trả vào ngày nghỉ.
  - `Ngày khác…` → `<input type="date" data-testid="checkout-date">` (`min = nextDay(date)`, `max = today + 90`); ngày ngoài phạm vi đã tải gọi `E64` để kiểm tra mở/đóng trước khi chấp nhận.
  - Mặc định chọn sẵn **1 đêm** nếu ngày kế tiếp mở (phổ biến nhất, sửa được bằng 1 lần bấm).
  - Đổi ngày nhận khiến ngày trả ≤ ngày nhận → tự dời ngày trả về ngày mở hợp lệ gần nhất và báo `role="status"` *"Đã dời ngày trả sang 27/11"*.
  - Một đơn chỉ có **một** `ngayTra` chung cho mọi pet lưu trú (đúng `BookingCreate.ngayTra`).
  - Ghi rõ dưới hàng chip: *"Giờ trả cụ thể: nhân viên sẽ liên hệ xác nhận."* (Ca trả thuộc Pha 2.)
- **Tự động kiểm tra sức chứa (`E03 checkAvailability`):**
  - Tự chạy (debounce 250ms, bảo vệ chống race condition bằng `checkSequence`) khi: có `selected` shift hợp lệ + mọi thú cưng có cân nặng > 0 và ít nhất 1 dịch vụ/combo/phòng + (`!hasHotel || checkoutDate > date`).
  - Hiển thị hộp trạng thái (`role="status" aria-live="polite"`):
    - **Đang kiểm tra:** *"Đang kiểm tra sức chứa ca & phòng trống…"*
    - **Đủ chỗ (`coTheDat === true`):** Hiện `Còn X suất Spa · Y phút trống` + danh sách đêm phòng với **tên phòng thật** (`Phòng VIP · Đêm 26/11: còn 2`) + nút phụ `Cập nhật lại` (`data-testid="availability"`).
    - **Không đủ chỗ (`coTheDat === false`):** Hiện lý do cụ thể từ Backend + cảnh báo rõ nếu `totalSpaMinutes > availabilityInfo.phutConLai` (*"Đơn cần 135 phút, ca chỉ còn 60 phút — hãy chọn ca khác"*) hoặc đêm nào hết phòng (`Phòng VIP · Đêm 27/11: Hết phòng`).

#### Bước 3 — Thông tin liên hệ (chỉ trang khách; tại quầy đã nằm ở Bước 0)
- `hoTen` (≤ 100 ký tự), `soDienThoai` (10 chữ số, `inputmode="numeric"`, không chặn paste), `email` (định dạng email hợp lệ).
- **Inline Validation (`onBlur` + `aria-describedby`):** Hiển thị lỗi cụ thể ngay dưới từng ô không hợp lệ; giữ nguyên 100% giá trị khách đã nhập khi submit thất bại (*Preserve Input After Failed Submit*).

### 4.3. Ánh xạ DTO gửi lên Backend (`E03`, `E04`, `E05`)
```js
// Mỗi thú cưng ánh xạ sang PetSelection:
{
  maThuCung: pet.maThuCung,                          // chỉ có khi chọn từ gợi ý E06 (internalMode)
  tenThuCung: pet.maThuCung ? undefined : pet.tenThuCung, // pet cũ: không gửi tên/loài
  loaiPet: pet.maThuCung ? undefined : pet.loaiPet,
  giong: pet.giong,
  canNangKhaiBao: pet.canNangKhaiBao,
  ghiChuDiUng: pet.ghiChuDiUng,
  maLoaiPhong: toPositiveNumber(pet.roomId),
  dichVu: [
    ...(comboId ? [{ maCombo: comboId, maKhungGio: selected.maKhungGio }] : []),
    ...pet.serviceIds.map(id => ({ maDichVu: id, maKhungGio: selected.maKhungGio })),
  ],
  vaccinationFile: pet.vaccinationFile,
}
```
- **Idempotency:** Giữ nguyên cơ chế `command` + `requestId: crypto.randomUUID()` khi retry sau lỗi mạng / `TEMPORARY_FAILURE`; tự động khóa các `fieldset` khi `busy || uncertain` và mở khóa lại ngay khi nhận lỗi dứt khoát (`CAPACITY_EXCEEDED`, `VALIDATION_FAILED`, `INVALID_TRANSITION`).
- **Submit dispatch:** `props.internalMode ? bookingService.createInternalBooking(command) : createCustomerBooking(command)`.

---

## 5. Yêu Cầu Accessibility, Hiệu Năng & Thẩm Mỹ (`ui-ux-pro-max`)

- **Contrast & Tokens:** Văn bản chính `#18181b` trên `#ffffff`/`#faf8f5` (tỉ lệ > 14:1); trạng thái chọn dùng viền `#c2410c` + nền `#fff7ed`; vòng focus bàn phím dùng `focus-visible:outline-2 focus-visible:outline-teal-600`.
- **Touch Target:** Mọi button/thẻ chọn/ô nhập liệu có `min-h-[44px]`.
- **Zero Emojis:** Không dùng emoji làm icon; chỉ dùng chữ rõ ràng, chấm màu `6–8px` kèm nhãn văn bản (không dựa vào màu đơn thuần).
- **Tabular Numbers:** Áp dụng `tabular-nums` cho mọi ngày, giờ, phút, cân nặng, số suất và tiền VND.
- **Error Summary Focus:** Giữ `<div ref="errorSummary" role="alert" tabindex="-1">` ở đầu form và focus vào đó khi submit lỗi.

---

## 6. Kế Hoạch Kiểm Thử (Vitest) & Tiêu Chí Nghiệm Thu

### 6.1. Unit & Component Tests (`frontend/tests/components/`)
1. **`LiveSpaBookingForm.spec.js` (cập nhật theo giao diện mới không dùng `<select>` trùng):**
   - Tải trước 7 ngày `E64`, tự chọn ngày mở đầu tiên khi hôm nay hết giờ.
   - Chọn dịch vụ lẻ bằng Service Card + chọn Ca bằng Shift Card → tự động gọi `E03` (debounce) và gửi `E04` với `requestId` + bảo toàn `trackingCode` khi `emailDelivery === 'FAILED'`.
   - Thay đổi cân nặng/dịch vụ sau khi check → tự động check lại; lỗi `TEMPORARY_FAILURE` giữ nguyên `requestId` khi retry; lỗi `CAPACITY_EXCEEDED` mở khóa form và tải lại options.
   - Đính kèm ảnh tiêm chủng hợp lệ (`File`) và từ chối tệp sai định dạng.
   - Bỏ qua phản hồi `E64` trễ của ngày cũ (race-condition guard).
2. **`LiveHotelComboBooking.spec.js` (mở rộng):**
   - Chọn Combo + dịch vụ lẻ ngoài Combo (*Vệ sinh tai*) → dịch vụ nằm trong `combo.thanhPhan` bị `disabled` + hiện nhãn `Đã có trong Combo`; payload gửi lên `E03`/`E04` chứa cả `{ maCombo }` và `{ maDichVu }` của dịch vụ ngoài Combo.
   - Chọn Phòng Hotel + Ngày trả → `E03` hiển thị **tên phòng thật** (không hiện `Phòng #1`) và cột tóm tắt tính đúng cọc 30%.
   - Khi `phutConLai < totalSpaMinutes` → hiển thị cảnh báo thiếu phút chăm sóc và vô hiệu hóa nút Gửi.
   - Chế độ `internalMode = true` chuyển bố cục 1 cột và gọi `bookingService.createInternalBooking` (`E05`).
   - Inline validation trên blur cho SĐT/Email/Cân nặng và giữ nguyên giá trị input khi submit lỗi.
3. **Slot Picker & ngày trả (trong `LiveSpaBookingForm.spec.js`):**
   - 7 hàng ngày từ `E64`; ngày không còn ca mở hiển thị `Nghỉ nhận khách`, chip ca hết giờ `disabled`.
   - Bấm chip `slot-{ngay}-{maCa}` gán cả `ngay` và `maKhungGio` vào payload `E03`/`E04`; không còn `data-testid="shift"` dạng `<select>`.
   - `Chọn ngày khác…` gọi `E64` cho ngày đó và thêm hàng mới.
   - Có pet Hotel: mặc định 1 đêm; chip ngày trả rơi vào ngày nghỉ bị `disabled`; đổi ngày nhận vượt ngày trả → ngày trả tự dời và có thông báo `role="status"`.
4. **`LiveCustomerPetSuggestion.spec.js` (mới, `internalMode`):**
   - Nhập 9 số → không gọi `E06`; đủ 10 số → gọi 1 lần (debounce); phản hồi trễ của SĐT cũ bị bỏ qua.
   - 1 khách: tự điền họ tên/email + hiện chip `Tên · Loài`; chọn chip tạo pet có `maThuCung`, tên/loài chỉ đọc, cân nặng trống và chặn submit đến khi nhập.
   - Payload `E05` của pet cũ chứa `maThuCung` + `canNangKhaiBao`, **không** có `tenThuCung`/`loaiPet`; có `maKhachHang`.
   - ≥ 2 khách: phải chọn khách trước khi thấy chip; 0 khách: hiện `Khách mới`.
   - Đổi SĐT xóa pet gợi ý của khách cũ.
   - Trang khách (`internalMode = false`) **không** gọi `E06`.

### 6.2. Tiêu chí nghiệm thu (DoD)
- `npm --prefix frontend test` — **100% PASS** (0 test hỏng).
- `npm --prefix frontend run build` — **PASS** (0 lỗi).
- Không còn bất kỳ `<select>` trùng lặp nào cho Dịch vụ, Combo, Phòng hoặc Ca tiếp nhận trong `LiveSpaBookingForm.vue`.
- Test live trên `http://localhost:5173/booking` và Dialog Tạo đơn tại quầy ở `/staff/bookings` với Backend thật (`VITE_USE_MOCK_API=false`).
- Kịch bản tay tại quầy: nhập SĐT khách seed có 2 pet → chọn 1 pet, nhập cân nặng mới → tạo đơn thành công; hồ sơ pet (`E06`) vẫn giữ cân nặng cũ (đúng quyết định "chỉ lưu vào đơn").
- Chọn ngày + ca tiếp nhận bằng **đúng 1 lần bấm**; đơn Hotel chọn ngày trả bằng 1 lần bấm chip.

---

## 7. Quyết Định Đã Chốt, Giả Định & Câu Hỏi Mở

**Quyết định của người dùng (2026-11-25):**
- D-UX1: Gợi ý thú cưng theo SĐT **chỉ tại quầy** (`E06`); trang khách không gợi ý. OTP `E39–E41` để sau.
- D-UX2: **Ca trả Hotel để sang Pha 2** (migration `ca_tra_id`); lần này chỉ cải thiện chọn ngày trả. Cách tính giá khi có ca trả đã chốt ở **D20**.
- D-UX4 (theo D20): Chip ngày trả và cột tóm tắt chỉ hiển thị tiền theo đêm. **Không** hiển thị trước phụ thu trả muộn cho tới Pha 2, để giá tạm tính không lệch với Backend.
- D-UX3: Cân nặng nhập khi đặt **chỉ lưu vào đơn** (`ChiTietDon.CanNangKhaiBao`), không ghi đè `ThuCung.CanNang`.

**Giả định (chưa được xác nhận — sửa nếu sai):**
- A1: 7 lần gọi `E64` song song khi mở form là chấp nhận được về tốc độ trên Neon pooled endpoint.
- A2: Mặc định 1 đêm khi có Hotel là hợp lý; không tự chọn sẵn ca nhận.
- A3: Placeholder *"Lần trước: X kg"* được phép hiển thị cho nhân viên (dữ liệu nội bộ, đã có quyền `CUSTOMER_LOOKUP`).

**Câu hỏi mở:**
- Q-UX1: Khách cũ đặt trên `/booking` sẽ tạo pet trùng tên trong hồ sơ (Backend không gộp theo tên). Có cần nhân viên gộp/liên kết lại ở quầy không, hay chấp nhận cho tới khi có OTP?
