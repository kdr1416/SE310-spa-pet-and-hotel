# Sprint 3 — Thiết kế khắc phục UI/UX

- **Ngày:** 2026-12-19 (cập nhật 2026-12-20 sau review Wave 1) · **Trạng thái:** Đã duyệt; Wave 1 đã triển khai, chờ Tech Lead review · **Baseline:** `31506f8`
- **Input:** [audit hợp nhất](../../qa/sprint3-ui-ux-consolidated-audit.md) · **Plan:** [2026-12-19-sprint3-ui-ux-remediation-plan.md](../plans/2026-12-19-sprint3-ui-ux-remediation-plan.md)

## 1. Mục tiêu và non-goal

**Mục tiêu:** sửa các lỗi làm sai thông tin nghiệp vụ hoặc làm mất niềm tin trong luồng demo (cọc, tra cứu, mã nội bộ, validation, tràn màn hình), rồi polish UX/a11y ở PR thứ hai.

**Non-goal (ràng buộc cứng):**
- Không đổi schema, auth, permission, enum hay payload. **Ngoại lệ đã duyệt (Q-1):** thêm field chỉ đọc `chinhSachCoc` vào response `Catalog` (E02/E30r), không đổi request hay DB.
- Không bypass ca, capacity hay quyền. Không mở bán lẻ `SPA_ADVANCED` (BR-05).
- Không gọi API Admin từ màn Customer. Không thêm PII vào Tracking. Không đổi snapshot cọc của đơn cũ.
- Hotline 1900 1234 giữ nguyên ở dạng tượng trưng (Q-2).
- Không đưa vào phạm vi: wizard, lưu nháp, global search, redesign dashboard, PWA (cost/benefit ở §6).

## 2. Nguyên tắc thiết kế

1. **Server là nguồn sự thật cho tiền.** FE không tự khẳng định một con số mà server có thể không tạo ra.
2. **Contract là ranh giới hiển thị.** Template chỉ đọc field có trong contract; field thiếu thì ẩn, không render rỗng.
3. **Dùng lại formatter có sẵn.** `utils/formatters.js` đã có `ENUM_BADGES`, `formatEnumLabel`, `formatDateTime`, `getBookingStatusBadge`, `getCareStatusBadge`. Chỉ thêm các nhóm enum còn thiếu, không tạo module mới.
4. **Lỗi luôn bằng tiếng Việt, đọc được bằng screen reader và có hướng xử lý.**
5. **Persuade cho public, Operate cho nội bộ** (impeccable): public mỗi màn một hành động chính; nội bộ ưu tiên mật độ thông tin và nhãn rõ ràng, không thêm trang trí.

## 3. Thiết kế theo work package

### WP-A — Copy nội bộ và độ tin cậy (QA-03, 09, UX-011, 012)
- `CustomerServicesView.vue:33`: thay bằng "Cắt tỉa được thực hiện kèm tắm sấy — chọn combo khi đặt lịch."
- `LiveSpaBookingForm.vue`: thêm cùng nội dung đó thành một dòng `muted` ở nhóm "Dịch vụ Spa lẻ".
- **Hotline:** giữ nguyên `1900 1234` ở dạng tượng trưng (quyết định Q-2).
- `AdminSettingsView.vue`: tiêu đề "Cấu hình mở rộng"; bỏ `<code>{{ item.key }}</code>`; mô tả "Chỉ đọc trong phiên bản này."
- `LoginView.vue`: nhãn "Tên đăng nhập"; placeholder "Nhập tên đăng nhập".
- *Phương án đã loại:* thêm một trang "liên hệ" có dữ liệu cấu hình → cần backend và dữ liệu thật, vượt scope.

### WP-B — Validation form đặt lịch (QA-04, UX-013, 004)
- Thêm `novalidate` vào `<form>` để giữ thuộc tính `required`/`pattern`/`maxlength` làm tài liệu, nhưng tắt bong bóng native.
- Thêm hàm `validateForm(): Array<{ id: string, message: string }>` cục bộ trong component. Rule: tên bé bắt buộc; cân nặng > 0 và tối đa 2 chữ số thập phân (theo contract); mỗi bé chọn ít nhất một dịch vụ hoặc phòng; đã chọn ngày và ca; tên, SĐT 10 chữ số và email hợp lệ (ẩn khi `internalMode` không cần liên hệ).
- `submit()` gọi `validateForm()` trước `demand()`. Nếu có lỗi: gán `fieldErrors`, render summary (`role="alert"`, `tabindex="-1"`, danh sách `<a href="#id">`), focus vào summary và không gọi API.
- Lỗi inline: `<p :id="id+'-error'">` cạnh field, field có `aria-describedby` và `aria-invalid`.
- **Sửa theo review W1-B:** id field dựa trên `pet.key` ổn định (không theo index) để không trùng khi thêm/bỏ bé; lỗi trong summary có tiền tố "Thú cưng N: …"; cân nặng kiểm `^\d+(\.\d{1,2})?$`; link trong summary focus field bằng `click.prevent` (không đổi `location.hash`). Lỗi sửa xong thì tự biến mất.
- Legend: "Thú cưng {{ i+1 }}", "Ngày & ca mang thú cưng đến", "Thông tin liên hệ" (bỏ đánh số, vì số lượng bé thay đổi làm số bước không còn ổn định).
- *Phương án đã loại:* `setCustomValidity` tiếng Việt → bong bóng vẫn không vào a11y tree và mỗi lần chỉ hiện một lỗi.

### WP-C — Tra cứu khớp contract (QA-06, UX-009)
- `CustomerTrackingView.vue`: icon dùng `PawPrint` cho mọi bé; dòng phụ chỉ hiện `{{ d.canNangThucTe }} kg` khi khác null; bỏ `giongLoai`. Thay "Cập nhật: {{ booking.updatedAt }}" bằng "Dữ liệu tải lúc {{ formatDateTime(loadedAt) }}", trong đó `loadedAt` là một `ref` lưu chuỗi ISO, được gán khi lookup/refresh thành công.
- `BookingProgress.vue`: các bước = `PENDING → CONFIRMED → IN_PROGRESS → READY → COMPLETED`, lấy nhãn từ `ENUM_BADGES.BookingState`. `current = steps.findIndex(s => s.status === status)`. CANCELLED giữ nguyên thông báo. Bỏ bước `WAITING` (không thuộc BookingState).
- *Phương án đã loại:* thêm `giongLoai`/`loaiPet` vào DTO Tracking → đổi contract và lộ thêm dữ liệu.

### WP-D — Cọc theo chính sách server (QA-07, UX-015) — có thay đổi contract đã duyệt (Q-1)
- **Backend:** tạo `PetSpa.Api/Services/Booking/HotelDepositSetting.cs` (static, theo đúng pattern `OtpEmailSetting`):
  - `public const decimal Rate = 0.30m;`
  - `public static Task<HotelDepositMode> ReadAsync(PetSpaDbContext db, CancellationToken ct)`, với `HotelDepositMode { Off, Required, Invalid }`. Thiếu row hoặc thiếu key → `Off` (giữ mặc định seed). JSON lỗi, không phải object, hoặc `cocHotel`/`giuCho` không phải bool → `Invalid`.
  - **Fail-closed (sửa theo review W1-A):** bản đầu (298596d) coi cấu hình hỏng là `false`, tức âm thầm tắt cọc. Đã đổi: `BookingCreateService` trả 503 `TEMPORARY_FAILURE` cho đơn có Hotel khi `Invalid`, không ghi đơn/giữ chỗ. Đơn chỉ Spa không đọc chính sách nên không bị ảnh hưởng. Catalog trả `yeuCauCocHotel: null` khi `Invalid`.
  - *Phương án đã loại:* coi `Invalid` là `Off` → khách được giữ chỗ Hotel không cọc trong khi chủ tiệm đã bật cọc.
- **DTO:** `CatalogDto.ChinhSachCoc : CatalogDepositPolicyDto { bool? YeuCauCocHotel; decimal TyLe }`. `CatalogService.LoadCatalogAsync` điền field này cho cả E02 và E30r.
- **Contract:** `api-contract.md` dòng `Catalog` thêm `chinhSachCoc:{yeuCauCocHotel:bool hoặc null; tyLe:decimal}` (`null` khi cấu hình hỏng, khớp `bool?` trong DTO và dòng `DepositPolicy`), kèm ghi chú amendment "S3-UX Q-1". Field public-safe, không chứa dữ liệu khách.
- **Form:** `estimatedDeposit = hasHotel && catalog.chinhSachCoc?.yeuCauCocHotel ? round(total * tyLe) : 0`. Banner chỉ hiện khi `estimatedDeposit > 0`, với text "Đơn có lưu trú Hotel cần đặt cọc tạm tính {tyLe*100}%: {số tiền}. Số tiền chính xác hiển thị sau khi gửi." Tỷ lệ lấy từ `tyLe` server, không hard-code 30% ở bất kỳ màn nào (kể cả tiêu đề màn tài chính, 58b9044). Thiếu `chinhSachCoc` hoặc `yeuCauCocHotel` khác `true` thì không hiện số tiền.
- **Màn thành công và Tracking:** hiện `tienCoc` thật từ server (`soTienYeuCau`, "Hạn thanh toán" = `hetHanAt` theo giờ VN) khi khác null. Tracking hiện nhãn `DepositRequestState` qua `formatEnumLabel`; hạn thanh toán chỉ hiện khi trạng thái `CHO_THU`. `loadedAt` chỉ cập nhật khi lookup/refresh thành công; refresh lỗi giữ dữ liệu và thời điểm cũ (W1-C). Adapter `projectBooking` spread `...booking` nên giữ nguyên `tienCoc` (`sprint1Adapter.js:97,266`).
- Snapshot cọc của các đơn cũ không bị đụng tới.

### WP-E — Nhãn enum và ngày giờ (QA-08)
- `ENUM_BADGES` đã có sẵn `BookingState`, `PetCareState`, `InvoiceState`, `OrderServiceState`, `RefundState` (`formatters.js:14-182`). Chỉ cần thêm nhóm `ServiceType` với các giá trị `loaiDichVu` lấy từ catalog seed.
- Thay interpolation thô tại các vị trí đã liệt kê ở audit QA-S3-08 bằng `formatEnumLabel(domain, value)` (`formatters.js:389`). Thay ISO bằng `formatDateTime`.
- Filter trạng thái: giữ nguyên `value` enum và danh sách hiện có (store mặc định `PENDING`, `stores/workspace.js:11`); chỉ đổi phần text của option sang nhãn tiếng Việt. Lựa chọn "Tất cả" là việc khác, chuyển sang gói 2C.
- Ngày dạng `yyyy-mm-dd` (không có giờ) dùng `dateLabel` trong `utils/dates` (tách chuỗi, không lệch múi giờ), ví dụ card đơn ở `LiveBookingWorkspace` (58b9044).
- `ServiceForm` giữ input tự do cho `loaiDichVu` vì contract cho phép giá trị tự do; không đổi sang select.
- `AdminReportsView.vue`: khi có `error`, thêm câu "Sửa lỗi rồi bấm Áp dụng để xem và xuất CSV." Vẫn **không** render dữ liệu cũ.

### WP-F — Responsive nền tảng (UX-002, 003)
- `LiveSpaBookingForm.vue`: thêm `min-w-0` cho mọi `<fieldset>`. Kiểm tra `scrollWidth <= innerWidth` ở 360.
- `PublicNavbar.vue`: dưới `sm`, CTA header dùng `hidden sm:inline-flex` (menu mobile đã có CTA full-width). Header ≤ 64px ở 360.

### WP-G — Phản hồi khi bị chặn (UX-014, 010)
- `LiveSpaBookingDetail.vue`: lỗi check-in lưu theo `checkinErrors[petId]` và hiện inline dưới nút của đúng bé, gồm lỗi cục bộ, 409 (message server), `TEMPORARY_FAILURE` ("thử lại"), `ASSIGNMENT_UNAVAILABLE` và lỗi reload sau check-in (W1-E). **Không** suy luận ca ở FE.
- `CarePetCard.vue`: hàm cục bộ `formatDuration(mins)` dùng chung cho nhánh "Còn" và "Quá hạn": "X ngày Y giờ" / "X giờ Y phút" / "N phút".

### WP-H / WP-I — Đợt 2 (Should/Optional)
UX-001 (dialog dịch vụ + query `dichVu`), 005 (thanh dính đáy mobile), 006 (input file), 007 (confirm dialog), 008 (thông báo thiếu quyền), 017 (copy và reduced-motion), 018 (side-tab), 019 (nút nguy hiểm), 020 (CTA lặp/caption), 021 (aria-label menu).
- UX-001 cần thêm đọc `route.query.dichVu` trong form, chỉ để chọn sẵn và phải validate với catalog. Nếu id không hợp lệ hoặc là `SPA_ADVANCED` thì bỏ qua.

## 4. Ảnh hưởng

- **Dữ liệu và API:** không đổi schema, request hay quyền. Thay đổi API duy nhất là field chỉ đọc `chinhSachCoc` trong `Catalog` (Q-1) và hành vi 503 fail-closed cho đơn Hotel khi cấu hình cọc hỏng. Đã ghi vào api-contract (Amendment S3-UX Q-1).
- **Bảo mật:** WP-C giảm phụ thuộc vào field không có trong contract; không thêm PII. Hotline giữ nguyên theo Q-2. `chinhSachCoc` không lộ key cấu hình khác.
- **A11y:** WP-B đưa lỗi vào a11y tree; WP-F loại tràn ngang; WP-I xử lý reduced-motion và nhãn menu.
- **Regression:** các spec Vitest hiện có có thể assert chuỗi cũ ("30%", "BR-05", enum thô, "Username", bước "Chờ tiếp nhận"). Cập nhật trong cùng task.

## 5. Kiểm thử

- Vitest component cho từng WP: `LiveSpaBookingForm.spec.js`, `Tracking.spec.js`, `LiveBookingWorkspace.spec.js`, `LiveSpaBookingDetail.spec.js`, `AdminSettings.spec.js`, `AdminReports.spec.js`, `ServiceCardPrice.spec.js`, `CareBoard.spec.js`.
- Kiểm tra trình duyệt ở 1440/768/390/360: `scrollWidth`, chiều cao header, summary validation.
- Gate đợt 1: chạy verification plan §6 của audit trên môi trường cô lập.

## 6. Cost/benefit của các đề xuất lớn (không nằm trong scope)

| Đề xuất | Lợi ích | Chi phí/rủi ro | Khuyến nghị |
|---|---|---|---|
| Wizard đặt lịch nhiều bước | Giảm tải nhận thức trên mobile | L; viết lại form 684 dòng, rủi ro hồi quy idempotency/capacity | Hoãn; thanh dính đáy (UX-005) giải quyết phần lớn |
| Lưu nháp | Không mất dữ liệu khi rời trang | M; localStorage chứa PII của khách | Hoãn |
| Global search nội bộ | Lễ tân tìm đơn nhanh | M–L; cần endpoint mới | Hoãn; đã có CustomerLookupPanel |
| Redesign dashboard | Thẩm mỹ | L; không sửa lỗi nghiệp vụ | Không làm |
| PWA/offline | Dùng khi mất mạng | L; xung đột với idempotency | Không làm |

## 7. Quyết định đã chốt

Đã chốt ngày 2026-12-19:
- **Q-1:** thêm cờ chính sách cọc public vào E02 (Catalog). Chỉ thêm field response, không đổi DB.
- **Q-2:** giữ hotline tượng trưng.
- **Q-3:** giữ nguyên mã tra cứu cho KTV.
- **Q-4:** Claude triển khai bằng subagent (Sonnet 5.5).

## 8. Wave 2 (đã triển khai 2026-12-20, nhánh `fix/s3-ui-ux-wave2`)

Thiết kế ban đầu (giữ nguyên để đối chiếu). Chi tiết gói 2A–2G, AC và effort ở plan. Nguyên tắc:
- Giữ 2 wave. PR2 `fix/s3-ui-ux-wave2` tách từ nhánh integration **sau khi** PR1 merge, không xếp chồng lên wave1.
- Dùng lại Task 9–15; ứng viên mới (audit §8.2) gắn vào gói phù hợp, không tạo task trùng.
- Không đổi state machine, filter semantics, schema, quyền hay dependency. Kiểm qua source không được ghi là Pass trên trình duyệt.

### 8.1 Quyết định thực tế và điểm lệch so với thiết kế

Kết quả kiểm chứng đầy đủ ở audit §9 (`docs/qa/sprint3-ui-ux-consolidated-audit.md`). Q-1..Q-3 ở §7 giữ nguyên, không có quyết định nghiệp vụ mới.

- **Đúng thiết kế:** nhánh tách từ `ddb4b50` sau khi PR #91 merge; dùng lại Task 9–15; không đổi backend, schema, quyền, API contract hay dependency.
- **Lệch 1, gói 2G:** phát sinh một sửa nhỏ ngoài danh sách ban đầu (copy lỗi báo cáo nhắc đúng nút "Xem báo cáo", `b93e4da`). Được thêm vì là lỗi copy trên luồng báo cáo đang kiểm.
- **Lệch 2, vòng corrective sau review Tech Lead (W2-R01..R05):**
  - **R01 hoàn cọc:** FE tính số khả dụng = `thucNhan − max(khauTru, giuLai) − danhHoan`, dùng chung cho nút, số điền sẵn và validate. DTO không có `TongTamTinh` nên đây là cận trên; backend vẫn là chốt cuối (409 → đóng form, tải lại).
  - **R05 tra cứu hoàn cọc:** hiện trạng thái hoàn cọc từ `tienCoc.danhHoan`/`daHoan` đã có sẵn trong E08, không đổi contract. Chỉ hiện số tiền, không hiện lý do hay mã tham chiếu.
  - **R02 bỏ thú cưng:** cả hai lối bỏ bé đi qua một hàm `requestRemovePet`.
    - Bé có dữ liệu thì hỏi bằng dialog của app.
    - Bé trống, hoặc bé gợi ý chưa sửa gì, thì bỏ ngay vì chọn lại là khôi phục được.
  - **R03 thông báo thiếu quyền:** gộp hai watcher thành một để hết race.
  - **R04 chọn sẵn Hotel:** không phụ thuộc danh sách Spa; mỗi mã khớp với danh sách active của chính nó.
- **Giới hạn chấp nhận (W2-D1):** card KTV không hiện dị ứng khai báo lúc đặt lịch vì E38 không có trường này. Muốn có phải đổi API contract nên để ngoài Wave 2.
- **Deferred:**
  - W2-D3 (khu hóa đơn trên đơn đã hủy);
  - W2-D4 (tìm toàn bộ cần API).
