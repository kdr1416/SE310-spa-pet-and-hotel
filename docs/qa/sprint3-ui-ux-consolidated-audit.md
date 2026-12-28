# Sprint 3 — Audit UI/UX hợp nhất (baseline `31506f8`)

- **Ngày:** 2026-12-19 · **Baseline:** `origin/feat/sprint3-enterprise-readiness` = `31506f8` (PR #90). Từ lúc tester audit đến nay chưa có commit mới.
- **Nguồn:** audit độc lập trên trình duyệt (read-only), báo cáo tester `sprint3-baseline-ui-ux-audit.md` (QA-S3-01..10), source baseline, `docs/design/api-contract.md` và `scope-and-decisions.md`.
- **Môi trường:** FE http://localhost:5173, BE http://localhost:5022 (live, catalog lấy từ API). Không restart, không ghi dữ liệu.
- **Skill đã dùng:** impeccable (Operate cho nội bộ, Persuade cho public, detector CLI), design-taste-frontend (chỉ áp cho trang public), ponytail, writing-plans.
- **Tài liệu liên quan:** [design](../superpowers/specs/2026-12-19-sprint3-ui-ux-remediation-design.md) · [plan](../superpowers/plans/2026-12-19-sprint3-ui-ux-remediation-plan.md)

## 0. Phạm vi kiểm chứng và giới hạn

| Khu vực | Trình duyệt | Source | Ghi chú |
|---|---|---|---|
| A. Customer/Public (`/`, `/services`, `/booking`, `/tracking`, `/about`, 404) | ✅ 1440 / 390 / 360 | ✅ | Chưa gửi booking thật, chưa tra cứu bằng mã thật |
| B. Lễ tân · C. Spa · D. Admin | ⛔ **Blocked** | ✅ | Pane không có phiên đăng nhập, mình không có mật khẩu seed (lấy từ user-secrets) và không được tự đoán |
| E. Shared (login, 404, guard, nav mobile) | ✅ một phần | ✅ | Chưa test offline: không có công cụ ngắt mạng mà không ảnh hưởng môi trường |
| Luồng có ghi dữ liệu (đặt → xác nhận → check-in → chăm sóc → thanh toán → bàn giao → đánh giá, cọc/hoàn cọc, hủy, no-show) | ⛔ **Blocked** | ✅ | Chưa có môi trường cô lập. Đã đưa vào verification plan (§6) |

Viewport 768/1366 chỉ kiểm theo source (breakpoint Tailwind `sm/md/lg`), không chụp trên trình duyệt.

## 1. Tổng hợp số liệu

**Theo severity** (gồm 10 mục của tester và 21 finding mới, sau khi đã loại trùng):

| Severity | Số lượng | ID |
|---|---|---|
| Critical | 0 | — |
| High | 5 | QA-S3-03, QA-S3-04, QA-S3-06, QA-S3-07, UX-S3-003 |
| Medium | 12 | QA-S3-08, UX-S3-001, 002, 005, 009, 010, 011, 013, 014, 015, 019, QA-S3-09 (phần copy) |
| Low | 11 | UX-S3-004, 006, 007, 008, 012, 016, 017, 018, 020, 021, QA-S3-10 (phần còn lại) |
| Không phải lỗi | 3 | QA-S3-01 (không tái hiện), QA-S3-02 (môi trường), QA-S3-05 (business rule) |

**Theo loại:** Confirmed bug 6 · UX defect 13 · Accessibility 4 · Improvement 5 · Expected behavior 3 (05, 09, CSV trong 10) · Environment 1 (02) · Unverified 1 (offline trong 10).

**Đối chiếu tester:**

| Kết luận | Mục |
|---|---|
| Đúng, đã tái hiện và có root cause | 03, 04, 06, 07, 08 |
| Đúng một phần | 09 (luật BR-05 đúng, nhưng thiếu giải thích trong form), 10 (hotline đúng; nav mobile **sai**; CSV ẩn khi lỗi là **đúng thiết kế**) |
| Không tái hiện | 01 (click thật vào CTA trong dialog vẫn điều hướng; nghi do selector của công cụ test bị mơ hồ) |
| Môi trường / Expected | 02, 05 |
| Đã xử lý trên baseline | Không có (chưa có commit nào sau `31506f8`) |

## 2. Chấm điểm theo 10 tiêu chí (0–10)

Tiêu chí: 1 IA · 2 Visual hierarchy · 3 Typography · 4 Color · 5 Interaction & feedback · 6 Task efficiency · 7 Forms/validation · 8 Responsive · 9 A11y · 10 Business clarity & trust. Điểm của B/C/D dựa trên source, độ tin cậy thấp hơn.

| Khu vực | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | TB | Lý do chính |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| A. Public/Customer | 7 | 6 | 7 | 7 | 6 | 5 | 4 | 5 | 6 | 4 | **5,7** | Lộ BR-05, hotline giả, cọc 30% sai, validation native tiếng Anh, tràn ngang ở 360 |
| B. Lễ tân (source) | 6 | 5 | 6 | 6 | 6 | 5 | 6 | 5 | 6 | 5 | **5,6** | Enum thô ở danh sách và chi tiết; nút check-in không nói lý do bị khóa |
| C. Spa (source) | 6 | 6 | 6 | 6 | 6 | 6 | 6 | 6 | 6 | 5 | **5,9** | "Quá hạn 35188 phút"; KTV thấy mã tra cứu |
| D. Admin (source) | 6 | 6 | 6 | 6 | 6 | 6 | 6 | 5 | 6 | 5 | **5,8** | Settings lộ key/E57, tiếng Anh; ISO ở tài chính; enum loại dịch vụ |
| E. Shared | 6 | 6 | 7 | 7 | 5 | 6 | 5 | 6 | 6 | 6 | **6,0** | Redirect âm thầm khi thiếu quyền; login "Username" |

Kết quả detector của impeccable (`impeccable detect --json frontend/src`): 3 cảnh báo, gồm `overused-font` (Plus Jakarta Sans, `assets/main.css:12`) và `side-tab` (`border-l-4`, `LiveScheduleWorkspace.vue:324,366`). Không có lỗi P0.

## 3. Đối chiếu từng mục của tester (QA-S3-01..10)

Đường dẫn trong bảng là tương đối từ `frontend/src/` của baseline.

### QA-S3-01 — CTA trong dialog dịch vụ không bấm được → **Không tái hiện**
- **Evidence:** ở 1440, mở dialog "Cắt tỉa tạo kiểu" rồi click chuột thật vào "Đặt lịch" thì vẫn tới `/booking`. Focus trap Tab giữa nút đóng và link hoạt động bình thường.
- **Root cause khả nghi:** selector `text=Đặt lịch` cũng khớp link header "Đặt lịch ngay", mà link này nằm dưới mask modal nên click bị chặn và timeout. Không sửa z-index.
- **Defect thật đã tách ra:** UX-S3-001.

### QA-S3-02 — Nhầm môi trường mock/live → **Environment**
- Catalog lấy từ BE thật, không có banner mock. `IS_MOCK_ENABLED` chỉ bật nhánh `PaymentQrPanel` (`views/customer/CustomerBookingView.vue:18`). Không cần sửa. Nên ghi chú vào hướng dẫn demo.

### QA-S3-03 — Lộ mã nội bộ, hotline không thật → **Confirmed, High**
- **Actual:** dialog in ra "…combo có tắm theo BR-05." (`views/customer/CustomerServicesView.vue:33`). Header và menu mobile có `tel:19001234` (`components/public/PublicNavbar.vue:40,82`), trong khi trang About tự ghi "Địa chỉ và hotline chính thức chưa được nhóm xác nhận" (`views/customer/CustomerAboutView.vue:14`). Hai trang mâu thuẫn nhau.
- **Expected:** khách không thấy mã nội bộ; không hiển thị số liên hệ chưa xác nhận.
- **Hướng sửa:** viết lại câu cho khách ("Cắt tỉa được thực hiện kèm tắm sấy, đặt qua combo"). **Hotline:** người dùng chốt Q-2 ngày 2026-12-19 là giữ `1900 1234` ở dạng tượng trưng, nên phần hotline không còn là defect cần sửa (Expected theo quyết định).
- **AC:** grep `BR-\d` trong template public = 0. Hotline giữ nguyên (Q-2).

### QA-S3-04 — Validation form đặt lịch → **Confirmed, High (A11y)**
- **Evidence:** ở 1440, bấm "Gửi yêu cầu đặt lịch" khi form trống thì hiện bong bóng native "Please fill out this field." (tiếng Anh). `[role=alert]` = 0 và có 7 control `:invalid`.
- **Root cause:** form có thuộc tính `required`/`pattern` native, nên trình duyệt chặn submit trước khi `submit()` chạy. Error summary `role="alert"` (`components/booking/LiveSpaBookingForm.vue:12-14`) vì vậy không bao giờ hiện với lỗi thiếu trường. Cân nặng chỉ có `aria-invalid`, không có message (UX-S3-013).
- **Hướng sửa:** thêm `novalidate` vào form. Hàm `validate()` gom lỗi theo field, hiển thị lỗi inline tiếng Việt (`aria-describedby`) và một summary có link tới từng field, focus vào summary. Giữ nguyên `demand()` và payload.
- **AC:** submit form trống thì thấy summary tiếng Việt, liệt kê từng trường, focus vào summary, không có bong bóng native, không gọi API.

### QA-S3-05 — Không tiếp nhận được ngoài ca → **Expected behavior + Environment**
- Theo contract, E15/E16 yêu cầu ca APPROVED hiện tại. Đây là business rule, **không bypass**.
- **UX defect tách ra (UX-S3-014):** nút "Tiếp nhận …" vẫn hiện bình thường (`components/booking/LiveSpaBookingDetail.vue:97`). Người dùng chỉ biết bị chặn sau khi gọi API và nhận 409.

### QA-S3-06 — Tra cứu hiển thị sai hoặc thiếu dữ liệu → **Confirmed bug, High**
- **Root cause:** `views/customer/CustomerTrackingView.vue:83-90,124` đọc `thuCung.loaiPet`, `thuCung.giongLoai`, `thuCung.canNangDangKy` và `booking.updatedAt`. Các field này **không có** trong `Tracking`/`BookingPet` của contract (api-contract dòng 248, 259). Adapter (`services/api/sprint1Adapter.js:76-95`) chỉ map `maThuCung` và `tenThuCung`. Hệ quả: giống loài trống, " · kg" khi bé chưa check-in, bé nào cũng hiện icon mèo, "Cập nhật: --:--".
- **Bước tiến trình trùng (UX-S3-009):** `components/tracking/BookingProgress.vue:42-44` cho `CONFIRMED` nhảy thẳng tới chỉ mục 2 "Chờ tiếp nhận"; `WAITING` không phải BookingState. Nhãn cũng lệch với badge: "Chờ xác nhận" so với "Chờ duyệt", "Hoàn tất" so với "Hoàn thành".
- **Hướng sửa:** chỉ render field có trong contract. Ẩn dòng phụ khi thiếu dữ liệu, dùng icon trung tính, đổi "Cập nhật" thành "Đã tải lúc HH:mm" lấy theo giờ client. **Không thêm PII vào DTO.**
- **AC:** với fixture đúng shape contract, không còn chuỗi "undefined", " · kg" hay "--:--". Một booking CONFIRMED chỉ đánh dấu bước 1–2.

### QA-S3-07 — Cọc 30% hiển thị sai → **Confirmed bug, High**
- **Root cause:** FE luôn tính `estimatedDeposit = hasHotel ? total*0.3 : 0` (`components/booking/LiveSpaBookingForm.vue:669`) và hiển thị câu khẳng định "yêu cầu đặt cọc tạm tính 30%" (`:296`). Backend chỉ tạo `TienCoc` khi `cocHotel && giuCho` (`backend/.../BookingCreateService.cs:284-296`). Seed để `cocHotel=false`. E02/E03 không có field nào cho biết chính sách cọc.
- **Impact:** khách thấy một khoản cọc không tồn tại, mất niềm tin, có thể mang tiền tới quầy sai.
- **Hướng sửa (không đổi API):** trước khi gửi chỉ ghi điều kiện ("Đơn có lưu trú có thể cần đặt cọc. Số tiền cọc, nếu có, sẽ hiện sau khi gửi."). Sau khi tạo đơn hoặc khi tra cứu thì hiển thị `tienCoc` từ server (`soTienYeuCau`, `hetHanAt` theo giờ VN). Snapshot cọc của đơn cũ giữ nguyên.
- **Quyết định Q-1 (đã chốt 2026-12-19):** thêm `chinhSachCoc { yeuCauCocHotel, tyLe }` public vào E02/E30r (Amendment S3-UX Q-1 trong api-contract). Form chỉ hiện số tạm tính khi `yeuCauCocHotel=true`, dùng `tyLe` server trả.
- **AC:** khi đơn có Hotel và server trả `tienCoc=null`, không hiện con số cọc nào. Khi có `tienCoc` thì hiện đúng `soTienYeuCau`.

### QA-S3-08 — Enum thô, ngày giờ, nhãn vai trò → **Confirmed, Medium**
| Vị trí | Actual |
|---|---|
| `components/booking/LiveBookingWorkspace.vue:7,60` | Filter trạng thái là `PENDING/CONFIRMED…`, không có lựa chọn "Tất cả" |
| `LiveBookingWorkspace.vue:22` | Card hiển thị `· CONFIRMED` |
| `components/booking/LiveSpaBookingDetail.vue:3,80,84` | Tiêu đề đơn, trạng thái bé, trạng thái dịch vụ đều là enum thô |
| `components/booking/LiveSpaInvoice.vue:12` | Trạng thái hóa đơn là enum thô |
| `components/finance/LiveDepositsRefundsWorkspace.vue:29,78,80` | `hetHanAt`, `hoanAt` dạng ISO; trạng thái hoàn cọc là enum thô |
| `views/admin/AdminServicesView.vue:67` | `loaiDichVu` thô (`SPA_ADVANCED`) |
| `views/auth/LoginView.vue:139,150` | Nhãn "Username"; placeholder gợi ý `admin, receptionist, spa`, không khớp tài khoản seed |
- **Hướng sửa:** dùng lại `getBookingStatusBadge`, `getCareStatusBadge`, `formatEnumLabel` và `formatDateTime` có sẵn trong `utils/formatters.js`. Chỉ bổ sung bảng nhãn còn thiếu (InvoiceState, RefundState, ServiceType). Payload và giá trị `<option value>` giữ nguyên enum.
- **AC:** grep template cho `{{ *.trangThai }}` (interpolation trực tiếp) = 0; không còn chuỗi ISO `T..:..:..` trong DOM.

### QA-S3-09 — Không đặt lẻ được cắt tỉa → **Expected (BR-05) + thiếu copy, Medium**
- `LiveSpaBookingForm.vue:369` lọc bỏ `SPA_ADVANCED` là đúng chủ đích. **Không mở bán lẻ.** Chỉ cần thêm một dòng giải thích ở nhóm "Dịch vụ Spa lẻ" để khách biết cắt tỉa nằm trong combo.

### QA-S3-10 — Báo cáo, CSV, offline, nav mobile, hotline → **Đúng một phần**
- CSV và bảng bị ẩn khi có lỗi (`views/admin/AdminReportsView.vue:41-45`) là **thiết kế đúng**, để không xuất dữ liệu cũ. Chỉ nên thêm câu "Sửa lỗi rồi bấm Áp dụng để xuất CSV" (Low).
- Nav mobile: **tester sai.** Ở 390, menu có `aria-controls`, `aria-expanded` và đủ nhãn chữ.
- Hotline: trùng với QA-S3-03. Offline: **Unverified**.

## 4. Finding mới (UX-S3-xxx)

Cột "Đợt": 1 = PR1 (correctness), 2 = PR2 (polish), D = deferred.

| ID | Khu vực · file | Sev · Loại | Actual → Expected | Hướng sửa | Effort | Đợt |
|---|---|---|---|---|---|---|
| 001 | Public · `CustomerServicesView.vue:31,35` | Med · UX | Dialog ghi giá thiếu "Từ"/"/ đêm", mô tả gần như rỗng, CTA không mang theo dịch vụ đã chọn → giá giống card, CTA dẫn tới `/booking?dichVu=<ma>` và form chọn sẵn dịch vụ | Dùng chung hàm định dạng giá với `ServiceCard`; form đọc query param để chọn sẵn | S | 2 |
| 002 | Public · `PublicNavbar.vue` | Med · Responsive | Ở 390/360, CTA header bẻ thành 3 dòng, header cao 95–110px → header một dòng ≤ 64px | Ẩn CTA header dưới `sm` (trong menu đã có) hoặc `whitespace-nowrap` kèm nhãn ngắn | S | 1 |
| 003 | Public/Nội bộ · `LiveSpaBookingForm.vue:29,173,241` | **High** · Responsive | Ở 360, `scrollWidth`=367 do `FIELDSET.panel` có `min-width:min-content` → không tràn ngang | Thêm `min-w-0` cho các `fieldset` | S | 1 |
| 004 | Form · `:32,174` | Low · UX | Legend hiển thị "1. Thú cưng 2"; bước "Ngày & ca" không đánh số → "Thú cưng 2", các bước 1/2/3 nhất quán | Sửa chuỗi | S | 1 |
| 005 | Form mobile | Med · UX | Ở 360, nút gửi và tổng tiền nằm ở y≈2914/3435 → thanh dính đáy hiện tạm tính và nút gửi | Thanh `sticky bottom-0` dưới `lg` | M | 2 |
| 006 | Form · `:166` | Low · UX | Input file hiện "Choose File / No file chosen" → nút tiếng Việt kèm tên file | Ẩn input, dùng label làm nút | S | 2 |
| 007 | Form · `:461` | Low · UX | `window.confirm` native khi bỏ một bé → dialog của ứng dụng | Dùng PrimeVue `ConfirmDialog`/`Dialog` đang có | S | 2 |
| 008 | Shared · `router/index.js:185-187` | Low · UX | Thiếu quyền thì redirect âm thầm về trang chủ → có thông báo "Bạn không có quyền truy cập trang này" | Redirect kèm `query.denied=1`, layout hiện `ActionFeedback` | S | 2 |
| 009 | Tracking · `BookingProgress.vue:34-44` | Med · Bug | CONFIRMED nhảy tới "Chờ tiếp nhận"; nhãn lệch badge → bước tương ứng đúng BookingState, nhãn lấy từ `ENUM_BADGES` | Map lại các bước theo BookingState | S | 1 |
| 010 | Spa · `CarePetCard.vue:163` | Med · UX | "Quá hạn 35188 phút" → "Quá hạn 24 ngày 10 giờ" | Định dạng lại cho nhánh quá hạn, giống nhánh "Còn" | S | 1 |
| 011 | Admin · `AdminSettingsView.vue:55-60,130` | Med · UX | Tiêu đề "Extension settings", hiện key thô, câu "khi E57 được triển khai" → tiêu đề tiếng Việt, ẩn key và mã endpoint | Sửa copy | S | 1 |
| 012 | Login · `LoginView.vue:139,150` | Low · Content | "Username"; placeholder gợi ý tài khoản không tồn tại → "Tên đăng nhập", không gợi ý tài khoản | Sửa copy | S | 1 |
| 013 | Form · cân nặng | Med · A11y | Chỉ có `aria-invalid`, không có message → lỗi inline gắn với `aria-describedby` | Gộp vào WP-B | S | 1 |
| 014 | Lễ tân · `LiveSpaBookingDetail.vue:97` | Med · UX | Nút tiếp nhận hiện khi không có ca APPROVED và chỉ fail sau khi gọi API → hiển thị lý do rõ ràng | Hiển thị message 409 ngay cạnh nút, map mã lỗi sang tiếng Việt. Không tự suy luận ca ở FE (tránh lệch với BE) | S | 1 |
| 015 | Public · `CustomerBookingView.vue:8-26` | Med · UX | Màn thành công không có thông tin cọc hay bước tiếp theo → nếu có `tienCoc` thì hiện số tiền và hạn; nêu bước tiếp theo | Đi chung với QA-S3-07 | S | 1 |
| 016 | Spa · `LiveSpaCareTasks.vue:102-111` | Low · Privacy | KTV thấy và copy được mã tra cứu (contract E38 cho phép) | **Q-3 đã chốt: giữ nguyên** → Expected, không sửa | — | — |
| 017 | Shared · `AppLayout.vue:20,42` | Low · Content/A11y | "Workspace Hub" tiếng Anh; chấm `animate-ping` không tôn trọng reduced-motion → "Không gian làm việc"; thêm `motion-reduce:animate-none` | Sửa copy và class | S | 2 |
| 018 | Schedule · `LiveScheduleWorkspace.vue:324,366` | Low · Visual | Detector bắt `side-tab` (`border-l-4`) | Đổi sang nền hoặc badge trạng thái | S | 2 |
| 019 | Lễ tân · `LiveSpaBookingDetail.vue:35-55` | Med · UX | Hủy/No-show dùng `.btn` thường, nằm giữa các thao tác hằng ngày → nút nguy hiểm dùng `btn-danger` và tách thành khu riêng | Đổi style và vị trí. Đã có `ConfirmReasonDialog` | S | 2 |
| 020 | Public · trang chủ | Low · Improvement | "Đặt lịch ngay" xuất hiện 3 lần trong màn đầu; ảnh hero có caption overlay → mỗi màn một CTA chính | Bỏ CTA lặp và caption | S | 2 |
| 021 | Public · nav mobile | Low · A11y | `aria-label` vẫn là "Mở menu" khi menu đang mở → "Đóng menu" | Đổi nhãn theo state | S | 2 |

## 5. Work package (gom theo root cause)

| WP | Gồm | Root cause chung | Nhóm |
|---|---|---|---|
| **WP-A** Copy nội bộ và độ tin cậy | QA-03, 09 (copy), UX-011, 012 | Chuỗi dành cho dev bị lọt vào UI | Must |
| **WP-B** Validation form đặt lịch | QA-04, UX-013, 004 | Native validation chặn summary JS | Must |
| **WP-C** Tra cứu khớp contract | QA-06, UX-009 | FE đọc field không có trong contract | Must |
| **WP-D** Cọc theo server | QA-07, UX-015 | FE tự đặt chính sách cọc | Must |
| **WP-E** Nhãn enum và ngày giờ | QA-08, QA-10 (copy CSV) | Không dùng formatter chung | Must |
| **WP-F** Responsive nền tảng | UX-002, 003 | Ràng buộc min-width và CTA không co | Must |
| **WP-G** Phản hồi khi bị chặn | UX-014, 010 | Thiếu thông điệp lý do | Must |
| **WP-H** Polish public | UX-001, 005, 006, 007, 020, 021 | — | Should (đợt 2) |
| **WP-I** Polish nội bộ và a11y | UX-008, 017, 018, 019 | — | Should/Optional (đợt 2) |
| Deferred | Wizard, lưu nháp, global search, redesign dashboard, PWA (UX-016 và Q-1 đã chốt, xem §3/§4) | Cost/benefit riêng | Deferred |

## 6. Verification plan cho các luồng bị Blocked

Cần một môi trường cô lập: một Neon branch riêng hoặc DB local, cùng tài khoản test do người dùng cung cấp ngoài chat. **Không** chạy trên dữ liệu demo hiện tại.

1. Khách đặt Spa + Hotel cho 2 bé, chạy hai lần với `cocHotel` tắt rồi bật → kiểm tra màn thành công và tra cứu hiển thị đúng `tienCoc` (WP-D).
2. Tra cứu bằng mã vừa tạo → không có "undefined"/"--:--", bước tiến trình đúng (WP-C).
3. Lễ tân xác nhận đơn → thử tiếp nhận ngoài ca (thấy thông điệp 409 tiếng Việt), rồi tiếp nhận trong ca APPROVED.
4. Spa: bắt đầu → nhật ký → sẵn sàng. Kiểm tra nhãn thời gian quá hạn.
5. Thanh toán → bàn giao → khách đánh giá (E35).
6. Hủy ≥2h trước ca, no-show, hủy riêng một bé, hoàn cọc.
7. Double-click mọi nút ghi dữ liệu (đã có `busy` và `requestId` trong source, cần xác nhận trên trình duyệt).
8. Offline: DevTools Network Offline khi submit và khi tra cứu.
9. Dữ liệu dài/null: tên bé 100 ký tự, ghi chú 1000 ký tự, đơn có 5 bé.

## 7. Demo readiness

- **Demo rút gọn** (public → đặt lịch Spa không Hotel → tra cứu → nội bộ xem đơn): **GO có điều kiện** sau khi xong WP-A, WP-C và WP-F (khoảng 0,5 ngày).
- **Demo toàn trình có Hotel/cọc:** **NO-GO** cho đến khi xong WP-D và chạy được §6 bước 1–6.

---

## 8. Sau khắc phục Wave 1 (2026-12-20, nhánh `fix/s3-ui-ux-wave1`)

Phần này **bổ sung** cho baseline ở §0–§7, không thay thế. Baseline vẫn phản ánh trạng thái `31506f8`.

**Môi trường kiểm chứng:** FE cô lập 127.0.0.1:5181 → API 127.0.0.1:5122 (Staging) → PostgreSQL tạm `127.0.0.1:55432/petspa_verify`. Không chạm 5173/5022, không chạm Neon, SMTP để trống nên không gửi email thật. Dữ liệu test chỉ nằm trong DB tạm. Cluster đã dừng; thư mục `D:/pgtmp-s3uiux` chờ người dùng tự xóa vì cơ chế an toàn chặn agent xóa.

**Revision của từng loại kiểm chứng (L08):**

| Kiểm chứng | Revision | Kết quả |
|---|---|---|
| Backend `dotnet test` toàn bộ (PostgreSQL tạm) | `870c4ff` | 1380/1380 PASS. Backend không đổi sau commit này nên không chạy lại |
| Trình duyệt (các mục ở §8.1) | `004794e`…`58b9044` | Như §8.1. **Không** chạy lại trên `986171b` hay `f7f549c` vì môi trường cô lập đã tắt |
| Vitest toàn bộ + `npm run build` | `58b9044` | 731/731 PASS, build PASS |
| Vitest một file `LiveHotelComboBooking.spec.js` | `986171b` | 11/11 PASS (chỉ đổi assertion trong test) |
| Vitest toàn bộ + `npm run build` + `git diff --check` | `f7f549c` (M11/M12) | 739/739 PASS, build PASS, diff sạch |
| Vitest toàn bộ + `npm run build` + `git diff --check` | commit M13 `fix(booking): preserve validation and availability feedback independently` | 744/744 PASS, build PASS, diff sạch |
| M11/M12/M13 trên trình duyệt | — | **Chưa kiểm**, chỉ có unit test |

**Trạng thái:** Resolved = đã sửa và kiểm bằng test + trình duyệt · Partial = đã sửa, chỉ kiểm bằng unit test hoặc chỉ kiểm được một phần trên trình duyệt · Expected = đúng theo thiết kế/quyết định · Deferred = sang Wave 2 hoặc backlog · Blocked = không kiểm được trong môi trường hiện có.

### 8.1 Bảng truy vết QA/UX → WP → Task → commit → test

| QA/UX ID | Loại | WP · Task | Commit | Test | Trình duyệt | Trạng thái |
|---|---|---|---|---|---|---|
| QA-S3-01 | Không tái hiện | — | — | — | — | Expected (không sửa) |
| QA-S3-02 | Environment | — | — | — | — | Expected |
| QA-S3-03 (BR-05) | Bug | WP-A · T2 | 9eef1c2 | `LiveSpaBookingForm.spec.js` (không `BR-\d`) | `/services` dialog | Resolved |
| QA-S3-03 (hotline) | Quyết định Q-2 | — | — | — | 1440 hiện `1900 1234` | Expected (Q-2) |
| QA-S3-04 / UX-013 / UX-004 | Bug + A11y | WP-B · T3 + W1-B | a627be2, 004794e | `LiveSpaBookingForm.spec.js` (summary, `aria-describedby`, id theo `pet.key`, nhãn "Thú cưng N:", cân nặng 2 chữ số thập phân, không gọi API) | `/booking` 390: focus summary, 7 link, không id trùng, không gọi API, link cân nặng focus field | Resolved |
| QA-S3-05 | Expected (business rule) | — | — | — | — | Expected |
| QA-S3-06 / UX-009 | Bug | WP-C · T5 + W1-C | ad340b6, 004794e | `Tracking.spec.js` (fixture đúng shape contract, `loadedAt` chỉ cập nhật khi thành công, nhãn DepositRequestState) | `/tracking` với mã thật: "Chờ thu cọc", hạn, "Dữ liệu tải lúc"; refresh lỗi giữ dữ liệu cũ | Resolved |
| QA-S3-07 / UX-015 | Bug | WP-D · T4a/4b + W1-A/W1-C | 298596d, 8a25580, 870c4ff, 004794e, 58b9044 | `CatalogEndpointTests`, `AdminCatalogReadEndpointTests`, `Issue15BookingTests` (fail-closed 503), `LiveHotelComboBooking.spec.js`, `LiveSpaBookingForm.spec.js`, `LiveDepositsAndHandoverExceptions.spec.js` (không "30%" cứng) | Cọc BẬT: banner 30% đúng số; màn thành công hiện số tiền + hạn. Cọc TẮT: không banner | Resolved |
| QA-S3-08 | Bug | WP-E · T6 + W1-D | ef36720, f1d170c, 58b9044 | `s3UiFoundation.spec.js`, `LiveBookingWorkspace.spec.js` (ngày dd/MM/yyyy), `LiveFeeAndInvoice.spec.js`, `LiveDepositsAndHandoverExceptions.spec.js`, `AdminServices.spec.js` | Lễ tân và Admin tài chính 1440/768: nhãn tiếng Việt, không ISO | Resolved (hóa đơn: Partial, chưa mở trên trình duyệt) |
| QA-S3-09 | Expected + copy | WP-A · T2 | 9eef1c2 | `LiveSpaBookingForm.spec.js` | — | Resolved |
| QA-S3-10 (copy CSV) | Improvement | WP-E · T6 | ef36720 | `s3UiFoundation.spec.js` | Chưa mở `/admin/reports` | Partial |
| QA-S3-10 (offline) | Unverified | — | — | — | Mô phỏng lỗi mạng khi refresh tracking | Partial (copy lỗi kỹ thuật → 2F) |
| UX-002, UX-003 | Responsive | WP-F · T1 | 1a70841 | — (chỉ kiểm trên trình duyệt) | 360/390/768/1366/1440 trên `/`, `/services`, `/booking`, `/tracking`: không tràn | Resolved |
| UX-010 | UX | WP-G · T7 + W1-F | 4a9267a, 1eba718 | `CareBoard.spec.js` ("X ngày Y giờ") | Không có bé đang làm → chưa thấy trên trình duyệt | Partial |
| UX-011, UX-012 | Content | WP-A · T2 | 9eef1c2 | `AdminSettings.spec.js` | — | Resolved (unit test) |
| UX-014 | UX | WP-G · T7 + W1-E | 4a9267a, cf1fbe3 | `LiveSpaCheckin.spec.js` (409, TEMPORARY_FAILURE, ASSIGNMENT_UNAVAILABLE, lỗi reload theo từng bé) | Thông điệp chặn theo bé hiện khi không có ca; nhánh lỗi server/mạng chưa kích hoạt được | Partial |
| UX-016 | Privacy | — | — | — | — | Expected (Q-3) |
| M11 (review TL) | Bug: summary giữ lỗi đã sửa | WP-B · W1-B | f7f549c | `LiveSpaBookingForm.spec.js` (4 test "M11": sửa từng field, sửa hết, xóa/thêm pet, giữ lỗi server) | Chưa kiểm | Partial (unit test) |
| M12 (review TL) | Content: heading "Yêu cầu đặt cọc" sai nghĩa khi đã thu/hết hạn/hủy | WP-C · W1-C | f7f549c | `Tracking.spec.js` ("M12" × CHO_THU, DA_DAP_UNG, HET_HAN, HUY) | Chưa kiểm | Partial (unit test) |
| M13 (review TL) | Bug: kiểm tra sức chứa xóa summary validation; cảnh báo hết chỗ ghi chung `error` nên bị xóa nhầm hoặc hiện stale | WP-B · W1-B | commit M13 | `LiveSpaBookingForm.spec.js` (5 test "M13": giữ validation khi re-check, giữ cảnh báo hết chỗ khi sửa input, re-check OK xóa cảnh báo cũ, không stale khi đổi pet/dịch vụ/ca, lỗi kiểm tra không xóa validation) | Chưa kiểm | Partial (unit test) |
| UX-001, 005, 006, 007, 008, 017–021 | UX/A11y | Wave 2 | — | — | — | Deferred (Wave 2) |

### 8.2 Ứng viên mới phát hiện trên trình duyệt (chưa sửa, đưa vào Wave 2)

| Ứng viên | Vị trí | Loại | Gói Wave 2 |
|---|---|---|---|
| Filter trạng thái đơn thiếu "Tất cả" | `LiveBookingWorkspace.vue` | Improvement | 2C |
| Thông báo "Đã xác nhận thu cọc." còn lại sau khi xác nhận đơn | `LiveSpaBookingDetail.vue` | Bug (stale feedback) | 2C |
| Card hiện "Phòng #1" (id phòng) | `LiveSpaBookingDetail.vue` | UX | 2C |
| Mã vai trò thô trong trình sửa quyền | `EmployeePermissionEditor.vue:81` | UX | 2E |
| Copy lỗi mạng "Không thể kết nối đến máy chủ Backend .NET." | `services/httpClient.js:108` | Content | 2F |
| Tooltip native tiếng Anh khi submit form check-in | form check-in trong `LiveSpaBookingDetail.vue` | A11y/Content | 2F |

### 8.3 Chưa kiểm trên trình duyệt (không ghi Pass)

- Luồng đầy đủ tiếp nhận → chăm sóc → thanh toán → bàn giao → đánh giá: **Blocked**. Lúc kiểm (00:xx) không có ca APPROVED nên E15 chặn đúng luật; không bypass.
- Màn hóa đơn, `/admin/reports`, `/admin/settings`, Outbox: chỉ có unit test.
- Màn nội bộ ở 360: chưa kiểm (đã kiểm 390 cho `/staff/care-tasks`, 768 cho tài chính).
- Hủy, no-show, hoàn cọc, double-click, dữ liệu dài: chưa chạy (§6 bước 6, 7, 9).

## 9. Sau khắc phục Wave 2 (2026-12-20, nhánh `fix/s3-ui-ux-wave2`)

Phần này **bổ sung** cho §0–§8, không thay thế. Nhánh tách từ `ddb4b50` (PR #91 đã merge vào `feat/sprint3-enterprise-readiness`). Chỉ đổi FE và tài liệu; không đổi backend, schema, auth, quyền, API contract hay dependency.

**Môi trường kiểm chứng:** giống §8. FE cô lập 127.0.0.1:5181 → API 127.0.0.1:5122 (Staging) → PostgreSQL tạm `127.0.0.1:55432`. Không chạm 5173/5022 hay Neon. SMTP để trống nên không gửi email thật. Mã tra cứu và SĐT được che trong tài liệu này.

### 9.1 Commit theo gói

| Gói | Commit | Nội dung chính |
|---|---|---|
| 2B Customer | `db38c8b` | Chọn sẵn dịch vụ từ `/services` (`?dichVu=`), thanh gửi dính đáy dưới `lg`, dialog bỏ bé trong app, nút "Chọn ảnh", `scroll-mb-28`, giá dialog dùng chung `formatCatalogPrice` |
| 2C Lễ tân | `b012312`, `e9d7e47` | Filter "Tất cả" (bỏ tham số trạng thái), preset Hôm nay/Ngày mai/Chờ xác nhận, tìm trong trang, card đủ thông tin, khu thao tác nguy hiểm tách riêng, xóa thông báo cũ khi bắt đầu thao tác mới, tên phòng thay `#id`, `novalidate` cho form tiếp nhận, nhãn nút đóng "Đóng"; heading card là h3 |
| 2D KTV Spa | `5eedc3d` | Nhãn "Nhân viên spa" cho phiên có CARE_UPDATE mà không có BOOKING_APPROVE; ghi chú sức khỏe lúc tiếp nhận hiện trên card |
| 2E/2F Dùng chung, Admin, a11y | `f1ac34d`, `e9cda6e` | T12 thông báo thiếu quyền; mỗi trang một h1; form phụ phí chỉ hiện khi đơn CONFIRMED/IN_PROGRESS; nhãn vai trò thay mã; copy lỗi mạng; "Không gian làm việc"; `motion-reduce`; `aria-label` menu theo state; bỏ `border-l-4`; bỏ caption ảnh hero; touch target 44px |
| 2G phát sinh | `b93e4da` | Thông báo lỗi báo cáo bảo bấm "Áp dụng" trong khi nút là "Xem báo cáo" |
| Corrective R01 + R05 | `c5f0fb9` | Một hàm `refundable` cho nút hoàn cọc, số điền sẵn và validate; tra cứu hiện trạng thái hoàn cọc theo số tiền |
| Corrective R02 + R03 + R04 | `39fb40e` | Một hàm `requestRemovePet` cho cả hai lối bỏ bé; một watcher cho thông báo thiếu quyền; chọn sẵn phòng Hotel không phụ thuộc danh sách Spa |
| Minor fix R06 | commit `fix(booking): preserve entered pet data…` (sau `9971e59`) | `isBlankPet` dùng lại `hasPetData`: chọn hồ sơ đã lưu không còn ghi đè bé đang có ảnh tiêm chủng hoặc ghi chú dị ứng |

### 9.2 Bảng truy vết finding Wave 2 và retest

Định nghĩa trạng thái (dùng chung cho §9):

- **Verified**: đã sửa, có test tự động, đã kiểm trên trình duyệt với backend live.
- **Fixed**: đã sửa, có test tự động, chưa kiểm được trên trình duyệt (ghi lý do).
- **Pass**: kịch bản đã chạy thật trên trình duyệt và đúng kỳ vọng.
- **Blocked**: không chạy được vì môi trường (ghi lý do và bằng chứng); không tính là Pass.
- **Không chạy**: chưa thực hiện ở vòng này; không tính là Pass.
- **Accepted limitation**: giữ nguyên có chủ ý, có lý do.
- **Deferred**: cần quyết định nghiệp vụ hoặc API, chuyển ra ngoài Wave 2.
- **Expected**: đúng quy tắc nghiệp vụ.

| ID | Gói · commit | Test | Trình duyệt (vai trò · viewport) | Trước → Sau | Trạng thái |
|---|---|---|---|---|---|
| QA-S3-01 / UX-001 | 2B · `db38c8b` | `LiveSpaBookingForm.spec.js` (chọn sẵn chỉ bé 1, một lần, không ghi đè; bỏ qua SPA_ADVANCED và mã sai; bỏ qua ở chế độ nội bộ) | Khách · 390: Chi tiết → "Đặt lịch" sang `/booking?dichVu=1`, "Tắm sấy vệ sinh" được chọn; dialog đóng | CTA không mang dịch vụ, giá thiếu "Từ" → chọn sẵn, giá giống card | Verified |
| UX-005 | 2B · `db38c8b` | `LiveSpaBookingForm.spec.js` (thanh dính đáy dùng chung form, không có ở chế độ nội bộ) | Khách · 360/390: thanh tạm tính + nút gửi dính đáy; input không bị che (`scroll-mb-28`) | Nút gửi ở y≈2914 → luôn thấy | Verified |
| UX-006 | 2B · `db38c8b` | `LiveSpaBookingForm.spec.js` | Khách · 390 | "Choose File" → "Chọn ảnh" kèm tên file | Verified |
| UX-007 | 2B · `db38c8b`, sửa tiếp ở W2-R02 `39fb40e` | `LiveCustomerPetSuggestion.spec.js`, `LiveSpaBookingForm.spec.js` (describe "W2-R02") | Khách · 390 (lối bỏ chọn bé gợi ý, vòng trước) và 375 (lối nút "Bỏ thú cưng", vòng corrective): cả hai lối đều qua cùng dialog | `window.confirm` → dialog của app cho cả hai lối | Verified |
| UX-008 (T12) | 2E · `f1ac34d` | `Phase2Navigation.spec.js` (+4: redirect kèm `denied=1`, không loop khi home bị chặn, 401 về login, query bị xóa) | KTV Spa · 1440: vào `/admin/overview` → về `/staff/care-tasks`, alert "Bạn không có quyền truy cập trang này…", query đã xóa | Redirect âm thầm → có thông báo | Verified |
| UX-017 | 2E · `f1ac34d` | — (chỉ kiểm trên trình duyệt) | Mọi vai trò: "Không gian làm việc", không còn "Hub" | | Verified |
| UX-018 | 2F · `f1ac34d` | — | Lịch làm việc · 1440 | `border-l-4` → nền trạng thái | Verified |
| UX-019 / T13 | 2C · `b012312` | `LiveSpaBookingDetail.spec.js` (khu nguy hiểm sau thao tác theo bé, nút `btn-danger`) | Lễ tân · 390: Hủy/No-show nằm cuối, tách khỏi thao tác hằng ngày | | Verified |
| UX-020 | 2F · `f1ac34d` | — | Khách · 1440/360: bỏ caption ảnh hero | | Verified |
| UX-021 | 2F · `f1ac34d` | `Phase2Navigation.spec.js` | Khách · 390: "Mở menu" ↔ "Đóng menu", nút 44px | | Verified |
| §8.2 filter "Tất cả" | 2C · `b012312` | `LiveBookingWorkspace.spec.js` (không gửi `trangThai`, không gửi ALL, reset trang; preset; card) | Lễ tân · 390/1366 | | Verified |
| §8.2 thông báo cũ sau thao tác | 2C · `b012312` | `LiveSpaBookingDetail.spec.js` (xóa thông báo thu cọc khi xác nhận đơn) | Lễ tân · 390: xác nhận đơn chỉ hiện "Đã xác nhận đơn." | | Verified |
| §8.2 "Phòng #1" | 2C · `b012312` | `LiveSpaBookingDetail.spec.js` | Lễ tân · 390: hiện tên phòng | | Verified |
| §8.2 mã vai trò thô | 2E · `f1ac34d` | `EmployeePermissionEditor.spec.js` | Admin · 1440 `/admin/staff` | Mã → nhãn tiếng Việt | Verified |
| §8.2 copy lỗi mạng | 2F · `f1ac34d` | `sprint1HybridRouting.spec.js` | Đã kiểm ở W1 bằng mô phỏng lỗi mạng trên tracking | "Backend .NET" → "Không kết nối được hệ thống. Kiểm tra mạng rồi thử lại." | Fixed (unit test) |
| §8.2 tooltip native form tiếp nhận | 2C/2F · `b012312` | — (chỉ kiểm trên trình duyệt) | Lễ tân · 390: gửi trống → alert trong app, có focus, không có tooltip tiếng Anh | | Verified |
| 2A: nhãn vai trò KTV | 2D · `5eedc3d` | `auth.spec.js` | KTV · 390: "Nhân viên spa" | | Verified |
| 2A: ghi chú sức khỏe trên card KTV | 2D · `5eedc3d` | `CareBoard.spec.js` | Không kiểm được: tiếp nhận trả 503 `STORAGE_UNAVAILABLE` nên không có card chăm sóc mới (§9.4) | | Fixed (unit test; Blocked trên trình duyệt) |
| 2A: nhiều h1 trên một trang | 2E · `f1ac34d`, `e9d7e47` | `headingOutline.spec.js` | 13 màn Admin + màn Lễ tân/KTV ở 1440/1366/768/390/360: đúng một h1 | 2 h1 → 1 | Verified |
| 2A: form phụ phí trên đơn PENDING | 2E · `f1ac34d` | `LiveFeeAndInvoice.spec.js` (`it.each` 5 trạng thái) | Lễ tân · 390: đơn PENDING không còn form tạo phụ phí | Form hiện rồi backend trả lỗi → ẩn form | Verified |
| 2A: touch target < 44px | 2F · `e9cda6e` | — | Lễ tân/KTV/Admin · 360 | | Verified |
| 2G: copy lỗi báo cáo | 2G · `b93e4da` | `AdminReports.spec.js` (câu hướng dẫn khớp nhãn nút thật) | Admin · 1440: khoảng 111 ngày → "…bấm Xem báo cáo để xem và xuất CSV." | "bấm Áp dụng" → "bấm Xem báo cáo" | Verified |
| M11 | W1 `f7f549c` | đã có | Khách · 390: gửi trống → summary 7 link, focus summary; nhập tên → còn 6 link | | Verified (trước là Partial) |
| M12 | W1 `f7f549c` | đã có | Khách · 390: tra cứu đơn đã hủy, cọc đã thu → "Thông tin đặt cọc", "Đã nhận đủ cọc" | | Verified (trước là Partial) |
| M13 | W1 commit M13 | đã có | Khách · 390: chọn dịch vụ + ca → "Đủ chỗ…", summary validation vẫn giữ các lỗi còn lại | | Verified (trước là Partial) |
| QA-S3-10 (CSV khi lỗi) | W1 `ef36720`, 2G `b93e4da` | `AdminReports.spec.js` | Admin · 1440: lỗi 92 ngày hiện hướng dẫn sửa; nút CSV chỉ hiện khi có dữ liệu | | Verified |
| QA-S3-10 (offline) | — | — | Trang lỗi trắng khi mất mạng lúc tải trang là hành vi trình duyệt; xử lý cần PWA/service worker, nằm ngoài phạm vi | | Deferred (ngoài phạm vi: PWA) |
| W2-R01 (W2-D2) | Corrective · `c5f0fb9` | `LiveDepositsAndHandoverExceptions.spec.js` describe "W2-R01 refund availability" (17/17: 4 ca không hiện nút, 5 ca điền sẵn, chặn vượt mức không gọi API, 409 `AMOUNT_MISMATCH` đóng form và tải lại) | Admin · 1440 `/admin/finance`: cọc #1 đã hoàn đủ → không có nút hoàn cọc | Nút hiện và điền 75.000 khi không còn gì để hoàn, trừ `daHoan` hai lần → số khả dụng = `thucNhan − max(khauTru, giuLai) − danhHoan`; backend vẫn là chốt cuối | Verified |
| W2-R02 (UX-007) | Corrective · `39fb40e` | `LiveSpaBookingForm.spec.js` describe "W2-R02" (3 test) + test "stable key" cập nhật; `LiveCustomerPetSuggestion.spec.js` (bé gợi ý chưa sửa gì bỏ ngay, có cân nặng thì hỏi) | Khách · 375: bé trống bỏ ngay; bé có phòng → dialog "Bỏ thú cưng 1 khỏi đơn?…", `aria-modal=true`, có nhãn; Escape giữ cả hai bé; focus vào dialog sau transition; Tab tới "Bỏ khỏi đơn" + Enter → bỏ đúng bé; còn một bé thì ẩn nút bỏ | Nút "Bỏ" xóa ngay không hỏi → hỏi khi bé có dữ liệu | Verified |
| W2-R03 | Corrective · `39fb40e` | `Phase2Navigation.spec.js` "W2-R03 a mounted layout keeps the denied notice…" (RED ở dòng 122 trước khi sửa) | KTV Spa · 375: đang ở `/staff/settings` → `/admin/reports` → về `/staff/care-tasks`, query đã xóa, thông báo hiện; điều hướng tiếp thì thông báo tắt | Hai watcher đua nhau làm mất thông báo khi đổi path → một watcher | Verified |
| W2-R04 | Corrective · `39fb40e` | `LiveSpaBookingForm.spec.js` "W2-R04 preselects a Hotel room even when the Spa list is empty", "W2-R04 never preselects an inactive room or combo" | Khách · 375 `/booking?phong=1`: phòng "Phòng Tiêu Chuẩn" được chọn. Ca danh sách Spa rỗng chỉ có unit test (catalog live có dịch vụ) | Chọn sẵn bị bỏ khi danh sách Spa rỗng → khớp từng mã với danh sách active của chính nó | Verified |
| W2-R05 (W2-D5) | Corrective · `c5f0fb9` | `Tracking.spec.js` describe "W2-R05 refund status in tracking" (RED 3 fail → GREEN 20/20; không render `lyDo`, `thamChieu`) | Khách · 390 `/tracking` đơn #1: "Đã hoàn toàn bộ cọc: 75.000 ₫", không có lý do hay mã tham chiếu | Không thấy việc hoàn cọc → thấy trạng thái và số tiền | Verified |
| W2-R06 (Medium) | Minor fix · commit R06 | `LiveCustomerPetSuggestion.spec.js`: "W2-R06 picking a saved profile keeps a first pet that only has %s" (ghi chú dị ứng; ảnh tiêm chủng) RED 2 fail → GREEN; "W2-R06 a fully blank first pet is still replaced" | Lễ tân · 1440, form tạo đơn tại quầy trên môi trường demo (§9.4b): bé 1 chỉ có ghi chú dị ứng → chọn hồ sơ đã lưu → 2 bé, ghi chú bé 1 giữ nguyên; form trống → hồ sơ thay bé 1, còn 1 bé. Không gửi đơn | `isBlankPet` bỏ qua `vaccinationFile` và `ghiChuDiUng` nên bé có ảnh/ghi chú bị thay âm thầm → dùng chung quy tắc `hasPetData` với dialog bỏ bé; bé có `maThuCung` vẫn không bị thay | Verified |

### 9.3 Ma trận vai trò × viewport (màn hình, không tràn ngang, đúng một h1, không mã thô, không kẹt loading)

| Vai trò | 1440 | 1366 | 768 | 390 | 360 |
|---|---|---|---|---|---|
| Khách (`/`, `/services`, `/booking`, `/tracking`) | Pass | Pass | Pass | Pass | Pass |
| Lễ tân (tổng quan, danh sách đơn, lịch, tài khoản) | Pass | Pass | Pass | Pass | Pass |
| KTV Spa (công việc chăm sóc, lịch, tài khoản) | Pass | Pass | Pass | Pass | Pass |
| Admin (13 màn ở §9.2) | Pass | Pass | Pass | Pass | Không kiểm (Admin không dùng điện thoại nhỏ trong demo) |

### 9.4 Luồng xuyên vai trò và kịch bản (backend live, DB tạm)

> Bằng chứng ở mục này là **DB tạm** (PostgreSQL cô lập). Buổi diễn tập trên **môi trường demo** (Neon + cấu hình Supabase của demo) nằm riêng ở §9.4b.

Revision: kịch bản ghi "corrective" chạy trên `39fb40e`; các kịch bản còn lại chạy ở vòng Wave 2 trước (`b012312`..`b93e4da`), không có thay đổi nào sau đó chạm vào màn hình liên quan. Không dùng mock; mọi request đi tới API Staging cô lập.

**Giới hạn môi trường quan trọng:** ảnh chỉ lưu qua Supabase (`SupabaseFileStorage`), là dịch vụ bên ngoài. Môi trường cô lập không cấu hình storage nên mọi upload trả **503 `STORAGE_UNAVAILABLE`**. Form tiếp nhận bắt buộc có ảnh, nên tiếp nhận và mọi bước sau nó không chạy được. Không cấu hình Supabase thật (phá cô lập) và không chèn dữ liệu thẳng vào DB (bỏ qua business rule).

**Luồng chính:**

| # | Bước | Vai trò · viewport | Kết quả quan sát | Trạng thái |
|---|---|---|---|---|
| 1 | Đặt lịch Spa, cọc tắt (đơn mới, 2 dịch vụ, ca sáng hôm nay) | Khách · 390 | Báo "Đủ chỗ…", tạm tính 270.000 ₫; gửi → 201, màn thành công có mã tra cứu | Pass (corrective) |
| 2 | Tra cứu đơn vừa đặt | Khách · 390 | Trạng thái chờ duyệt, SĐT bị che, đúng tổng tiền, không có khu cọc (cọc tắt) | Pass (corrective) |
| 3 | Lễ tân xác nhận đơn | Lễ tân · 1440 | Đơn hiện "08:00 · Chờ duyệt" → "Xác nhận đơn" → "Đã xác nhận đơn." | Pass (corrective) |
| 4 | Tiếp nhận đúng ca | Lễ tân · 1440 | Gợi ý "Chỉ đánh dấu vắng hẹn sau 12:30" đúng ca; form đủ trường → `POST …/check-in` trả 503 `STORAGE_UNAVAILABLE` | **Blocked** (storage) |
| 5 | KTV chăm sóc → hoàn tất (READY) | KTV · 390 | Cần bước 4 | **Blocked** (phụ thuộc bước 4) |
| 6 | Lập hóa đơn → thanh toán | Lễ tân · 1440 | Cần bước 5 | **Blocked** (phụ thuộc bước 4) |
| 7 | Bàn giao | Lễ tân · 1440 | Cần bước 6 | **Blocked** (phụ thuộc bước 4) |
| 8 | Khách đánh giá | Khách · 390 | Cần bước 7 | **Blocked** (phụ thuộc bước 4) |

**Kịch bản:**

| Kịch bản | Bằng chứng | Trạng thái |
|---|---|---|
| Spa | Luồng chính bước 1–3 | Pass |
| Hotel | Đơn Hotel tạo và xác nhận ở vòng trước; corrective: `/booking?phong=1` chọn sẵn phòng (R04); no-show đơn Hotel (bên dưới) | Pass |
| Đơn hỗn hợp Spa + Hotel | Không gửi đơn hỗn hợp ở vòng này | Không chạy |
| Nhiều bé | Form 2 bé, bỏ bé (R02) ở 375; chưa gửi đơn nhiều bé ở vòng corrective | Pass (form) · Không chạy (gửi đơn) |
| Cọc bật, thu cọc | Vòng trước: đơn có cọc 75.000 ₫, thu đủ; tra cứu hiện "Đã nhận đủ cọc" (M12) | Pass |
| Cọc tắt | Luồng chính bước 2: không có khu cọc | Pass |
| Hoàn cọc | Vòng trước: hủy đơn có cọc → lệnh hoàn tạo và xác nhận (đã hoàn). Corrective: Admin 1440 không còn nút hoàn cho cọc đã hoàn đủ (R01); tra cứu hiện "Đã hoàn toàn bộ cọc: 75.000 ₫" (R05) | Pass |
| Hủy đơn | Vòng trước: hủy đơn có cọc; từ chối đơn có lý do | Pass |
| No-show | Corrective · Lễ tân 1440: đơn Hotel đã xác nhận, quá giờ ca → chọn "Khách không đến (No-show)" → dialog xác nhận → "Đã cập nhật hủy đơn thành công."; DB: CANCELLED, loại NO_SHOW | Pass |
| Upload ảnh | Đặt lịch kèm ảnh tiêm phòng và tiếp nhận đều trả 503; app hiện "Không thể truy cập kho lưu trữ ảnh." và mở lại nút | **Blocked** (storage); đường lỗi Pass |
| Phụ phí | Vòng trước: đơn PENDING không có form phụ phí. Thêm phụ phí trên đơn CONFIRMED chưa chạy | Pass (ẩn) · Không chạy (thêm) |
| Double click | Corrective: gửi đặt lịch bấm đúp → đúng 1 POST. Vòng trước: bấm đúp "Xác nhận đơn" → 1 POST | Pass |
| Replay / idempotency | Không phát lại request thủ công | Không chạy |
| Lỗi mạng | W1: mô phỏng lỗi mạng trên tra cứu; corrective: lỗi 503 thật hiện thông báo và cho thử lại | Pass |
| Báo cáo | Admin 1440: khoảng > 92 ngày → hướng dẫn "bấm Xem báo cáo"; CSV chỉ hiện khi có dữ liệu | Pass |
| Cài đặt, Outbox | Admin 13 màn ở 1440/1366/768/390 mở được, đúng một h1, không mã thô (§9.3) | Pass |
| Phân quyền | KTV vào trang Admin → về trang chính kèm thông báo (T12, R03) | Pass |
| M11, M12, M13 | §9.2 | Pass |
| R01–R05 | §9.2 | Pass |
| Mobile 360/390 | §9.3 Khách, Lễ tân, KTV | Pass |
| Admin 360 | Không kiểm (Admin không dùng màn nhỏ trong demo) | Không chạy |

### 9.4b Diễn tập trên môi trường demo (Neon + Supabase của demo)

**Revision:** code ở nhánh Wave 2 kèm fix R06 (working tree trên `9971e59`, nội dung giống commit R06). Cổng 5173/5022 không chạy, và checkout chính đang ở `develop` cũ hơn Wave 2, nên code mới chạy trên cổng riêng: FE 5181 → API 5122 (Staging), đọc cấu hình runtime từ `backend/.env` của demo. DB demo ở migration mới nhất, khớp nhánh. Tắt worker email/nhắc lịch/retention/hết hạn cọc và seeding cho tiến trình QA; không migration, không seed, không sửa dữ liệu có sẵn. Dữ liệu QA dùng tên "QA …" và email `@example.com`.

**Nguyên nhân gốc lỗi ảnh:** API gọi `POST https://<project>.supabase.co/storage/v1/object/<bucket>/…` và nhận `HttpRequestException: No such host is known`. Tra DNS host project Supabase trong cấu hình demo trả **NXDOMAIN** trên cả DNS máy lẫn 8.8.8.8, trong khi `supabase.co` phân giải bình thường. Vậy project Supabase mà `.env` demo trỏ tới **không còn tồn tại**, có thể đã bị xóa hoặc đổi. Đây là lỗi cấu hình môi trường, không phải lỗi code; tên biến cấu hình (`Supabase:Storage:Url/Bucket/ServiceRoleKey`) khớp với `SupabaseFileStorage`. Không tự đổi cấu hình (ngoài phạm vi được phép). Demo thật trên 5022 dùng cùng `.env` nên gặp đúng lỗi này.

> **Đính chính (20/12/2026):** NXDOMAIN là do project Supabase bị **tạm dừng (paused)**, không phải bị xóa. Sau khi project được resume, cùng cấu hình `.env` hoạt động bình thường (xem "Lần 2" bên dưới). Bảng dưới đây giữ nguyên làm lịch sử lần chạy thứ nhất.

**Lần 1 (trước khi resume Supabase):**

| # | Bước | Vai trò · viewport | Kỳ vọng | Thực tế | Trạng thái |
|---|---|---|---|---|---|
| 1a | Đặt lịch kèm ảnh tiêm chủng | Khách · 390 | Tạo đơn, ảnh lưu | "Không thể truy cập kho lưu trữ ảnh.", nút gửi mở lại; DB không có đơn mới | **Blocked** (Supabase NXDOMAIN); đường lỗi Pass |
| 1b | Đặt lịch không ảnh (1 bé, Tắm sấy vệ sinh, ca sáng hôm nay) | Khách · 390 | "Đủ chỗ…", tạm tính 200.000 ₫, lưu thành công | Đúng; màn "Đã lưu lịch hẹn" có mã tra cứu; DB: đơn mới PENDING | Pass |
| 2 | Tra cứu | Khách · 390 | Chờ duyệt, SĐT che, đúng tạm tính | "Chờ duyệt", SĐT dạng `090 ••• …`, 200.000 ₫, 1 bé "Chưa tiếp nhận" | Pass |
| 3 | Xác nhận đơn | Lễ tân · 1440 | Đơn chuyển CONFIRMED | "Xác nhận đơn" → DB CONFIRMED; tra cứu khách hiện "Đã xác nhận" | Pass |
| 4 | Tiếp nhận đúng ca, có ảnh | Lễ tân · 1440 | Tiếp nhận thành công, ảnh lưu | Form tự chọn Ca Sáng (ca hiện tại), đề xuất đúng KTV; gửi kèm ảnh → "Không thể truy cập kho lưu trữ ảnh."; DB đơn vẫn CONFIRMED | **Blocked** (Supabase NXDOMAIN) |
| 5 | KTV bắt đầu chăm sóc | KTV · — | — | Cần bước 4 (bé chưa tiếp nhận nên không có trên bảng KTV) | **Blocked** (phụ thuộc 4) |
| 6 | Nhật ký chăm sóc có ảnh | KTV · — | — | Cần bước 4 và storage | **Blocked** |
| 7 | READY | KTV · — | — | Cần bước 5 | **Blocked** |
| 8 | Lập hóa đơn | Lễ tân · — | — | Chỉ lập khi bé READY | **Blocked** |
| 9 | Thanh toán QA | Lễ tân · — | — | Cần bước 8 | **Blocked** |
| 10 | Bàn giao | Lễ tân · — | — | Cần bước 9 | **Blocked** |
| 11 | Khách đánh giá | Khách · — | — | Cần đơn hoàn tất | **Blocked** |
| 12 | Trạng thái cuối | DB | — | Đơn QA dừng ở CONFIRMED, bé chưa tiếp nhận | Ghi nhận |
| R06 | Chọn hồ sơ đã lưu khi bé 1 có ghi chú dị ứng / khi form trống | Lễ tân · 1440 (form tại quầy) | Giữ bé 1 và thêm bé 2 / thay bé 1 | Đúng cả hai; không gửi đơn | Pass |
| Quyền | KTV vào `/staff/bookings` | KTV · 1440 | Bị chặn, có thông báo | Về "Thực hiện dịch vụ" kèm "Bạn không có quyền truy cập trang này…"; không có nút "Tạo đơn tại quầy" | Pass |

Không chạy trên demo: đơn hỗn hợp Spa + Hotel và đơn nhiều bé (vẫn dừng ở tiếp nhận vì cùng lỗi storage; phần form đã có bằng chứng ở §9.4). Email do đơn QA tạo nằm ở outbox trạng thái PENDING (worker tắt khi diễn tập), gửi tới địa chỉ `@example.com`.

**Quan sát ngoài phạm vi (không sửa):** lỗi tiếp nhận hiện trong hai vùng `role=alert` (panel form và `checkin-error-*`) nên trình đọc màn hình đọc hai lần (Low, a11y). URL tra cứu chứa tham số `code` (có từ trước, rủi ro lộ mã qua lịch sử trình duyệt; Low).

#### Lần 2 (20/12/2026, sau khi Supabase được resume)

**Revision:** `origin/feat/sprint3-enterprise-readiness` @ `6760508` (merge PR #92). Commit R06 `9fbabaa` là tổ tiên và `git diff 9fbabaa..6760508` rỗng, nên chạy worktree Wave 2 sạch tại `9fbabaa` là chạy đúng code đã merge. Cùng cách chạy như lần 1: FE 5181 → API 5122, `.env` demo, tắt worker và seeding. Thao tác bằng trình duyệt tích hợp (built-in browser), không dùng computer-use vì đây là ứng dụng web.

**Kết nối Supabase:** ba biến `Supabase:Storage:Url/Bucket/ServiceRoleKey` đều có giá trị; DNS host project phân giải được; API lấy thông tin bucket trả 200 (~1 s), đúng tên, `public=false`. Sau khi đặt lịch, tải lại object ảnh bằng service key trả 200 (`image/png`, đúng kích thước); truy cập ẩn danh qua đường public bị từ chối (đúng với bucket private). Ảnh tiếp nhận và ảnh nhật ký hiển thị qua signed URL ở màn KTV và màn tra cứu của khách (ảnh tải xong, `naturalWidth` > 0).

Ca Sáng hôm nay chỉ còn ít phút nên form khách chặn đúng ("Tổng thời gian dịch vụ vượt quá số phút còn lại của ca", availability 409); đơn có ảnh vì vậy đặt vào Ca Chiều. Phần tiếp nhận → bàn giao dùng tiếp đơn QA của lần 1 (đã CONFIRMED, Ca Sáng hôm nay) để chạy đúng ca, không bypass điều kiện ca.

| # | Bước | Vai trò · viewport | HTTP | Trạng thái đơn sau bước | Kết quả |
|---|---|---|---|---|---|
| 1a | Đặt lịch kèm ảnh tiêm chủng (đơn QA mới, Ca Chiều) | Khách · 390 | `POST /api/bookings` 201 | PENDING | Pass. Ảnh lưu trên Supabase; đường dẫn nằm trong `chinh_sach_snapshot` của đơn (đúng thiết kế hiện tại, `ho_so_tiem_chung` không ghi lúc đặt lịch) |
| 2 | Tra cứu đơn mới | Khách · 390 | 200 | PENDING ("Chờ duyệt", SĐT che) | Pass |
| 3 | Xác nhận đơn mới | Lễ tân · 1440 | `POST …/bookings/{id}/confirm` 200 | CONFIRMED | Pass. Tiếp nhận đơn này phải chờ Ca Chiều, chưa chạy |
| 4 | Tiếp nhận đơn QA lần 1 có ảnh, đúng Ca Sáng | Lễ tân · 1440 | `POST …/booking-pets/{id}/check-in` 200 | IN_PROGRESS; bé WAITING | Pass. Đề xuất đúng KTV đang trong ca |
| 5 | KTV bắt đầu chăm sóc | KTV · 1440 | `POST …/care-actions` 200 | IN_PROGRESS | Pass. Bảng KTV có thêm 3 việc của khách có sẵn, không đụng tới |
| 6 | Nhật ký chăm sóc có ảnh | KTV · 1440 | `POST …/care-logs` 201 | IN_PROGRESS | Pass |
| 7 | READY (bắt buộc ảnh thành phẩm) | KTV · 1440 | `care-actions` 200 | Bé READY | Pass. Thiếu ảnh thì form chặn trước khi gửi |
| 8 | Lập hóa đơn | Lễ tân · 1440 | `POST …/bookings/{id}/invoices` 201 | Hóa đơn 200.000 ₫ | Pass |
| 9 | Thanh toán QA tiền mặt (đủ số, tham chiếu QA) | Lễ tân · 1440 | `POST …/invoices/{id}/checkout` 200 | Hóa đơn PAID | Pass. Không có giao dịch tiền thật |
| 10 | Bàn giao | Lễ tân · 1440 | `POST …/booking-pets/{id}/handover` 200 | **COMPLETED**, có `hoan_tat_at`; bé DONE | Pass. Tra cứu khách hiện "Hoàn tất", 4 ảnh nhật ký tải được, có form đánh giá |
| 11 | Khách đánh giá 5 sao | Khách · 390 | `POST /api/tracking/reviews` **500** | COMPLETED; `danh_gia` không có bản ghi | **Fail (lỗi code)** |
| 12 | Trạng thái cuối | DB | — | Đơn lần 1: COMPLETED, hóa đơn PAID, 4 nhật ký đều có ảnh. Đơn lần 2: CONFIRMED (Ca Chiều) | Ghi nhận |

**W2-E1 — Đánh giá của khách trả 500 (High, lỗi code, không phải môi trường).** `TrackingService.SubmitReviewAsync` ghi audit với `ActorId = 0`, `ActorLoai = "CUSTOMER"` (`TrackingService.cs:428`). Cột `audit_log.actor_id` cho phép NULL nhưng có FK `fk_audit_log_actor_id → nhan_vien(id)`, nên giá trị 0 vi phạm FK (PostgreSQL 23503) ở `SaveChangesAsync`; `GlobalExceptionMiddleware` trả 500 và transaction không commit nên đánh giá không được lưu. Cùng file, luồng audit khác của khách (`TrackingService.cs:240`) đã dùng `ActorId = null`. Hướng sửa có thể chỉ là code (`ActorId = null`), không cần đổi schema; cần thêm test tích hợp cho `POST /api/tracking/reviews` trên PostgreSQL vì test hiện tại không bắt được lỗi FK này. Không sửa trong vòng diễn tập (ngoài phạm vi được phép).

*(Đoạn trên giữ nguyên làm lịch sử lỗi FK ở lần 2.)*

**Quan sát khác (không chặn demo):**

- W2-E2 (Medium, cần đối chiếu contract): ảnh tiêm chủng khách gửi lúc đặt lịch đã lưu nhưng không màn nào hiển thị lại. API chi tiết đơn nội bộ không có trường ảnh; signed URL chỉ được tạo cho ảnh nhật ký chăm sóc.
- W2-E3 (Low): sau khi "Lưu nhật ký", ô chọn file vẫn giữ tên file cũ, dễ gửi trùng ảnh ở lần lưu sau.
- Email do đơn QA tạo vẫn ở outbox PENDING, chỉ tới địa chỉ `@example.com`.

Không chạy ở lần 2: tiếp nhận đơn Ca Chiều (chưa tới ca), màn admin xem đánh giá, đơn hỗn hợp Spa + Hotel và đơn nhiều bé trên demo.

#### Lần 3 — retest W2-E1 trên hotfix local (20/12/2026)

**Revision:** nhánh `fix/s3-w2-e1-review-audit-actor` tách từ `6760508`, chạy từ working tree hotfix (commit W2-E1 tạo ngay sau lần retest này, nội dung giống). **Đây là kết quả trên hotfix local, chưa phải integration:** integration `6760508` vẫn còn lỗi W2-E1 cho tới khi hotfix được merge.

**Fix:** `TrackingService.SubmitReviewAsync` ghi audit `TRACKING_REVIEW_CREATE` với `ActorId = null`, giữ `ActorLoai = "CUSTOMER"`, giống audit khách hủy đơn. Không đổi business rule, API contract, transaction, schema, permission hay dependency.

**Test (TDD):**

| Test | Trước fix | Sau fix |
|---|---|---|
| `ReviewsAndPhotoExceptionTests.E35_And_E36_…` (InMemory) thêm assertion audit `ActorId` null, `ActorLoai` CUSTOMER | RED: "Did not expect a value, but found 0" | GREEN |
| `ReviewAuditPostgresTests` mới (PostgreSQL tạm, FK thật): 201 → gửi lại 409 `REVIEW_ALREADY_EXISTS` → đúng 1 `danh_gia`, đúng 1 audit (`ActorId` null, CUSTOMER) → admin E36 thấy 1 đánh giá | RED: 500 thay vì 201 (cùng lỗi FK như demo) | GREEN |

**E2E trên demo** (API 5122 chạy từ worktree hotfix, FE 5181 proxy `/api` tới đúng API này; dùng lại đơn QA đã COMPLETED, hóa đơn PAID 200.000 ₫ của lần 2; bước 1–10 không chạy lại):

| # | Bước | Vai trò · viewport | HTTP | DB sau bước | Kết quả |
|---|---|---|---|---|---|
| 0 | Điều kiện trước | DB | — | Đơn COMPLETED, hóa đơn PAID 200.000 ₫, 0 đánh giá, 0 audit review | Đủ điều kiện |
| 1 | Khách tra cứu đơn | Khách · 375 | `POST /api/tracking/lookup` 200 | — | Pass. Lần bấm đầu FE báo "Không kết nối được hệ thống" vì lời gọi ký signed URL đầu tiên tới Supabase mất ~16 s (khởi động nguội sau resume), FE hết thời gian chờ; API vẫn xử lý xong. Bấm lại: 1,2 s. Lỗi môi trường, không phải code |
| 2 | Gửi đánh giá 5 sao, nội dung QA | Khách · 375 | `POST /api/tracking/reviews` **201** | 1 `danh_gia` (5 sao); 1 audit `TRACKING_REVIEW_CREATE`, `actor_id` null, `actor_loai` CUSTOMER | Pass; UI hiện "Cảm ơn bạn đã gửi đánh giá!" |
| 3 | Gửi lại cho cùng đơn | Khách | **409** `REVIEW_ALREADY_EXISTS` | Vẫn 1 `danh_gia`, 1 audit | Pass. UI khóa nút gửi sau lần thành công, nên request lặp được gửi từ trang qua cùng proxy FE |
| 4 | Admin xem đánh giá (E36) | Admin · desktop | `GET /api/admin/reviews` 200 | — | Pass: "Tổng cộng 1 đánh giá", 5/5 sao, đúng nội dung |
| 5 | Trạng thái cuối | DB | — | Đơn COMPLETED, hóa đơn PAID 200.000 ₫; toàn DB có 1 `danh_gia` | Pass |

Không kiểm lại trên demo: Staff thiếu `REVIEW_READ` bị 403 ở E36 (đã có trong test `E35_And_E36_…`).

### 9.5 Finding mới và mục Deferred

| ID | Mô tả | Sev | Lý do / xử lý | Đề xuất | Trạng thái |
|---|---|---|---|---|---|
| W2-D1 | Card KTV không hiện dị ứng khách khai báo lúc đặt lịch. Card chỉ hiện ghi chú sức khỏe lễ tân nhập lúc tiếp nhận, nên KTV chỉ biết dị ứng nếu lễ tân chép lại vào ghi chú đó | Medium | DTO chăm sóc (E38) không có trường dị ứng; thêm vào là đổi API contract | Đề xuất bổ sung trường vào E38 qua quy trình contract | Accepted limitation |
| W2-D2 | Admin tài chính: nút "Tạo lệnh hoàn cọc" vẫn hiện và điền sẵn 75.000 khi toàn bộ cọc đã được giữ cho lệnh hoàn tự tạo; bấm thì backend trả 409 | Medium | Cần quy tắc FE suy ra số khả dụng; rủi ro lệch backend | Ẩn nút hoặc điền `danhHoan` còn lại khi backend trả sẵn số khả dụng | Resolved bởi W2-R01 (`c5f0fb9`) |
| W2-D3 | Đơn CANCELLED vẫn hiện khu "Hóa đơn và bàn giao" với câu "Chỉ lập hóa đơn khi…" | Low | Không sai dữ liệu, chỉ thừa | Ẩn khu này khi đơn đã hủy | Deferred |
| W2-D4 | Tìm kiếm ở danh sách đơn chỉ lọc trong trang đã tải | Low | Tìm toàn bộ cần tham số API mới | Nhãn đã ghi rõ "Tìm trong trang" | Deferred (cần API tìm toàn bộ) |
| W2-D5 | Trang tra cứu của khách không thể hiện việc cọc đã được hoàn | Low | Cần xác minh DTO E08 có trường hoàn cọc không | Xác minh contract rồi quyết định | Resolved bởi W2-R05 (`c5f0fb9`): E08 đã có `tienCoc.danhHoan`/`daHoan`, không cần đổi contract |
| W2-D6 | `ScheduleRosterAndCalendar.spec.js` fail một lần khi chạy cả bộ, chạy lại 3/3 PASS | Low (flaky) | Có từ trước, Wave 2 không đụng file này | Theo dõi; tăng timeout hoặc `flushPromises` nếu lặp lại | Không tái hiện: lần chạy cả bộ ở `39fb40e` PASS 817/817; không tăng timeout. Theo dõi tiếp |

### 9.6 Kiểm chứng tự động

| Kiểm tra | Revision | Kết quả |
|---|---|---|
| Test mục tiêu R01 + R05 (`LiveDepositsAndHandoverExceptions`, `Tracking`) | `c5f0fb9` | 37/37 PASS (R05 RED 3 fail trước khi sửa) |
| Test mục tiêu R02–R04 (`LiveSpaBookingForm`, `LiveCustomerPetSuggestion`, `Phase2Navigation`) | `39fb40e` | 77/77 PASS (R03 RED trước khi sửa) |
| Vitest toàn bộ | `39fb40e` | 817/817 PASS, 70 file; `ScheduleRosterAndCalendar` không flaky |
| `npm run build` | `39fb40e` | OK |
| `git diff --check` | `39fb40e` và commit tài liệu | OK |
| Backend `dotnet test` (DB tạm `petspa_testhost`) | `b93e4da` | 1380/1380 PASS. Wave 2 không đổi backend nên kết quả còn giá trị |
| Review độc lập diff `ddb4b50..39fb40e` (frontend) | `39fb40e` | R01–R05 PASS, không Critical/High/Medium, không regression Wave 1. 2 Low không sửa: lỗi 409 bị thay bằng lỗi tải lại nếu tải danh sách cọc cũng hỏng; `savedAllergyNote` không làm mới (form không có đường làm mới nên không xảy ra) |
| Test mục tiêu R06 (`LiveCustomerPetSuggestion`, `LiveSpaBookingForm`, `BookingForm`, `Phase2Navigation`) | commit R06 | 84/84 PASS (R06 RED 2 fail "expected length 2 but got 1" trước khi sửa) |
| Vitest toàn bộ | commit R06 | 820/820 PASS, 70 file |
| `npm run build` | commit R06 | OK |
| `git diff --check` | commit R06 | OK |
| Test mục tiêu W2-E1 (`ReviewsAndPhotoExceptionTests`, `ReviewAuditPostgresTests`, PostgreSQL tạm) | hotfix W2-E1 | 3/3 PASS (RED trước fix: InMemory "found 0", PostgreSQL 500) |
| Backend `dotnet test` toàn bộ (PostgreSQL tạm) | hotfix W2-E1 | 1381/1381 PASS. Frontend không đổi nên không chạy lại Vitest |
| Tích hợp | `39fb40e` | `ddb4b50` là tổ tiên; `origin/feat/sprint3-enterprise-readiness` không có commit nào ngoài HEAD; không xung đột |

### 9.7 Sẵn sàng PR và sẵn sàng demo (tách riêng)

**PR readiness (code):** READY FOR PR. Không còn Critical/High/Medium mở trong phạm vi Wave 2 (W2-R06 đã sửa, có regression test và đã kiểm trên UI demo); mọi Must có test và bằng chứng trình duyệt hoặc ghi rõ Blocked; không có regression Wave 1 ở các màn đã kiểm lại.

**Cập nhật 20/12/2026 (lần 3, hotfix W2-E1):**

- **PR readiness (hotfix W2-E1):** READY FOR PR. Có regression test RED → GREEN trên cả InMemory lẫn PostgreSQL FK thật; backend full gate 1381/1381 PASS (§9.6).
- **Demo readiness — bản hotfix đã kiểm chứng:** **GO cho demo toàn trình.** Bước 1a–10 Pass ở lần 2, bước đánh giá Pass ở lần 3 (201, 409 khi gửi lại, admin E36 thấy đánh giá, audit hợp lệ).
- **Demo readiness — integration `6760508`:** **NO-GO** vì còn W2-E1. Chuyển GO khi hotfix được merge vào integration và demo chạy đúng revision đã merge (kiểm nhanh lại bước đánh giá trên revision đó).
- Checklist bên dưới giữ nguyên; mục 5 được đáp ứng khi demo chạy revision chứa hotfix. Thêm: mở trước trang tra cứu một lần để "làm nóng" Supabase, tránh lần ký ảnh đầu tiên chậm làm FE hết thời gian chờ.

*Lịch sử — đánh giá lần 2:*

**Demo readiness — cập nhật 20/12/2026 (lần 2):** **NO-GO cho demo đầy đủ; GO có điều kiện nếu bỏ bước đánh giá.** Blocker Supabase đã hết (project từng bị paused, nay đã resume; bucket private, upload và hiển thị ảnh qua signed URL đều Pass). Bước 1a–10 Pass trên backend demo thật. Còn lại một lỗi code: khách gửi đánh giá trả 500 (W2-E1, §9.4b lần 2), nên bước cuối của kịch bản không chạy được. Chuyển sang GO đầy đủ khi W2-E1 được sửa, có test, và chạy lại bước 11 trên demo.

Checklist trước buổi demo:

1. Project Supabase đang active (không paused); kiểm tra bucket trả 200 và `public=false`.
2. Ca của buổi demo có KTV đã duyệt lịch; đơn demo đặt trước, đúng ca sẽ tiếp nhận (không đặt sát cuối ca).
3. Tạo đơn QA mới cho buổi demo, tên "QA …", email `@example.com`; không dùng dữ liệu khách thật.
4. Chuẩn bị sẵn ảnh cho tiếp nhận, nhật ký và ảnh thành phẩm (READY bắt buộc ảnh).
5. W2-E1 đã sửa, hoặc kịch bản bỏ bước đánh giá.
6. Worker email chỉ bật nếu outbox chỉ chứa địa chỉ test.

*Lịch sử — đánh giá lần 1 (giữ nguyên):*

**Demo readiness:** **NO-GO với cấu hình hiện tại.** Lý do là môi trường, không phải code: project Supabase trong `.env` demo không còn tồn tại (NXDOMAIN, §9.4b). Tiếp nhận bắt buộc ảnh nên cả luồng từ tiếp nhận tới đánh giá (bước 4–11) không chạy được trên demo. Đặt lịch, tra cứu, xác nhận, phân quyền và R06 đã Pass trên demo. Điều kiện để chuyển sang GO:

1. Tech Lead cấp project/bucket Supabase hợp lệ cho `.env` demo.
2. Chạy lại bước 1a và 4–11 ở §9.4b (đặt lịch có ảnh → tiếp nhận có ảnh → chăm sóc, nhật ký có ảnh → READY → hóa đơn → thanh toán QA → bàn giao → đánh giá), xác nhận ảnh hiển thị.

Đơn QA đang ở CONFIRMED có thể dùng tiếp cho lần chạy lại.
