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
