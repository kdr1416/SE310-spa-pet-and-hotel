# Sprint 3 UI/UX Remediation Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Sửa các lỗi UI/UX làm sai thông tin nghiệp vụ trong luồng demo (đợt 1, PR1), sau đó polish UX/a11y (đợt 2, PR2). Chỉ sửa frontend, trừ Task 4a (thêm field chính sách cọc vào E02, đã duyệt theo Q-1).

**Architecture:** Chỉ đụng tới template/logic Vue trong `frontend/src`, dùng lại formatter có sẵn (`utils/formatters.js`). Không đổi API, store contract, enum hay payload.

**Tech Stack:** Vue 3, PrimeVue 4, Pinia, Tailwind, Vitest + @vue/test-utils.

**Spec:** `docs/superpowers/specs/2026-12-19-sprint3-ui-ux-remediation-design.md` · **Audit:** `docs/qa/sprint3-ui-ux-consolidated-audit.md`

## Global Constraints

- Không đổi schema, auth, permission, enum, payload hay `<option value>`. Thay đổi contract duy nhất được phép: thêm `chinhSachCoc` vào response `Catalog` (Task 4a).
- Không bypass ca/capacity/quyền; không mở bán lẻ `SPA_ADVANCED`; không gọi API Admin từ Customer; không thêm PII; không đổi snapshot cọc cũ.
- Hotline `1900 1234` giữ nguyên (Q-2). Mã tra cứu cho KTV giữ nguyên (Q-3).
- Mọi chuỗi UI hiển thị cho người dùng phải là tiếng Việt; không có mã `BR-xx`/`Exx` hay key cấu hình.
- Nhánh: PR1 = `fix/s3-ui-ux-wave1` tách từ `origin/feat/sprint3-enterprise-readiness` (baseline `31506f8`); PR2 = `fix/s3-ui-ux-wave2` tách từ nhánh integration **sau khi PR1 merge**, không xếp chồng lên wave1. Chỉ commit local, không push; không amend/squash/rebase/force push. Stage file theo đường dẫn; không commit `.claude/`, `.agents/`, `.codex/`; không có dòng AI attribution.
- Lệnh test một file: `cd frontend && npx vitest run tests/components/<File>.spec.js`. Backend: `dotnet test backend/tests/PetSpa.Tests --filter <Class>`. Gate cuối mỗi PR: `cd frontend && npm test` và `npm run build`.

## Review Focus

1. **Catalog có `chinhSachCoc.yeuCauCocHotel=false` hoặc thiếu field** → form không hiện số cọc nào; màn thành công khi `tienCoc: null` cũng không hiện cọc (Task 4b).
2. **Tracking response đúng shape contract** (không có `giongLoai`/`canNangDangKy`/`updatedAt`, `canNangChot: null`) → không có "undefined", " · kg", "--:--" (Task 5).
3. **Submit form trống ở chế độ `internalMode`** (không có fieldset liên hệ) → summary không liệt kê lỗi liên hệ (Task 3).
4. **Viewport 360 có 2 bé và đã chọn Hotel** → `scrollWidth <= 360` (Task 1, kiểm trên trình duyệt).
5. **Enum lạ chưa có trong bảng nhãn** → `formatEnumLabel` trả về giá trị fallback, không crash (Task 6).

---

## Đợt 1 — PR1 `fix/s3-ui-ux-wave1` (correctness + nền tảng)

Effort ≈ 1,5–2 ngày. Rủi ro chính: spec Vitest cũ assert chuỗi cũ. Rollback: revert PR (chỉ FE, không có migration).

### Task 1: WP-F Responsive nền tảng (UX-S3-002, 003) · S

**Files:**
- Modify: `frontend/src/components/booking/LiveSpaBookingForm.vue` (các `<fieldset>` ở dòng 29, 173, 241)
- Modify: `frontend/src/components/public/PublicNavbar.vue` (CTA header)

- [ ] Thêm `min-w-0` vào class của cả 3 fieldset.
- [ ] CTA "Đặt lịch ngay" trên header: thêm `hidden sm:inline-flex` (menu mobile đã có CTA full-width ở dòng ~82).
- [ ] Kiểm tra trên trình duyệt ở 360 và 390, trang `/booking` và `/`: `document.documentElement.scrollWidth === innerWidth`, chiều cao `header` ≤ 64px. Kiểm tra lại 768 và 1440 không hồi quy.
- [ ] Commit: `fix(ui): prevent 360px overflow and header CTA wrap`

**AC:** không còn tràn ngang ở 360; header một dòng.

### Task 2: WP-A Copy nội bộ và độ tin cậy (QA-S3-03, 09, UX-S3-011, 012) · S

**Files:**
- Modify: `frontend/src/views/customer/CustomerServicesView.vue:33`
- Modify: `frontend/src/components/booking/LiveSpaBookingForm.vue` (nhóm "Dịch vụ Spa lẻ")
- Modify: `frontend/src/views/admin/AdminSettingsView.vue:55-60`
- Modify: `frontend/src/views/auth/LoginView.vue:139,150`
- Test: `frontend/tests/components/AdminSettings.spec.js`, `frontend/tests/components/LiveSpaBookingForm.spec.js`

- [ ] Viết test thất bại:
  - `AdminSettings.spec.js` › `extension settings không lộ key và mã endpoint`: `expect(wrapper.text()).not.toMatch(/E57|cocHotel|Extension settings/)` và `toContain('Cấu hình mở rộng')`.
  - `LiveSpaBookingForm.spec.js` › `giải thích cắt tỉa nằm trong combo`: `toContain('Cắt tỉa được thực hiện kèm tắm sấy')` và `not.toMatch(/BR-\d/)`.
- [ ] Chạy test, kỳ vọng FAIL.
- [ ] Sửa copy theo spec WP-A (chuỗi giống hệt trong spec §3 WP-A).
- [ ] Chạy lại test, kỳ vọng PASS. Grep `grep -rnE "BR-[0-9]" frontend/src --include=*.vue` = 0 kết quả.
- [ ] Commit: `fix(ui): remove internal codes from UI copy`

### Task 3: WP-B Validation form đặt lịch (QA-S3-04, UX-S3-013, 004) · M

**Files:**
- Modify: `frontend/src/components/booking/LiveSpaBookingForm.vue`
- Test: `frontend/tests/components/LiveSpaBookingForm.spec.js`

**Interfaces:**
- Produces: `validateForm(): Array<{ id: string, message: string }>` (cục bộ trong component); `fieldErrors: Ref<Record<string,string>>`.

- [ ] Viết test thất bại:
  - `submit form trống hiển thị summary tiếng Việt và không gọi API`: trigger `submit` trên form → `find('[role=alert]').exists()` là true; text chứa `'Nhập tên thú cưng'`, `'Nhập cân nặng'`, `'Chọn ngày'`, `'Nhập số điện thoại'`; mock `bookingService.createBooking` có `toHaveBeenCalledTimes(0)`.
  - `cân nặng 0 có lỗi inline gắn aria-describedby`: input cân nặng có `aria-describedby` trỏ tới phần tử có text `'Cân nặng phải lớn hơn 0'`.
  - `internalMode không đòi thông tin liên hệ`: mount với `internalMode: true`, submit trống → summary không chứa `'số điện thoại'`.
  - `legend không có số thứ tự sai`: text không khớp `/1\. Thú cưng 2/`.
- [ ] Chạy test, kỳ vọng FAIL.
- [ ] Thêm `novalidate` vào `<form>`. Implement `validateForm()` theo rule ở spec WP-B. Gọi ở đầu `submit()`; khi có lỗi thì gán `fieldErrors`, `await nextTick()`, focus vào summary (`tabindex="-1"`) và return. Render lỗi inline `<p :id="`${id}-error`" class="error text-sm">`. Đổi legend theo spec.
- [ ] Chạy cả file spec, kỳ vọng PASS (bao gồm các test cũ về idempotency/capacity).
- [ ] Commit: `fix(booking): accessible Vietnamese validation summary`

**Rủi ro:** test cũ dựa vào native validation → cập nhật cho đúng hành vi mới; không xóa test idempotency.

### Task 4a: Backend — chính sách cọc public trong E02 (Q-1) · S

> **Superseded by W1-A (870c4ff).** Thiết kế `RequiresAsync(...) : Task<bool>` dưới đây coi cấu hình hỏng là `false`, tức âm thầm tắt cọc. Bản hiện hành là `HotelDepositSetting.ReadAsync(...) : Task<HotelDepositMode>` với `HotelDepositMode { Off, Required, Invalid }`: `Invalid` làm đơn Hotel bị từ chối 503 và Catalog trả `yeuCauCocHotel: null`. Xem Amendment S3-UX Q-1 trong `docs/design/api-contract.md`. Nội dung task giữ nguyên để làm lịch sử.

**Files:**
- Create: `backend/src/PetSpa.Api/Services/Booking/HotelDepositSetting.cs`
- Modify: `backend/src/PetSpa.Api/Services/Booking/BookingCreateService.cs:284-296,634-635`
- Modify: `backend/src/PetSpa.Core/DTOs/Billing/CatalogDto.cs` (thêm `CatalogDepositPolicyDto`, `CatalogDto.ChinhSachCoc`)
- Modify: `backend/src/PetSpa.Api/Services/Billing/CatalogService.cs` (`LoadCatalogAsync`)
- Modify: `docs/design/api-contract.md` (dòng `Catalog` + đoạn amendment "S3-UX Q-1")
- Test: `backend/tests/PetSpa.Tests/Billing/CatalogEndpointTests.cs`

**Interfaces:**
- Produces: `HotelDepositSetting.Rate = 0.30m`; `HotelDepositSetting.RequiresAsync(PetSpaDbContext, CancellationToken) : Task<bool>`; JSON `data.chinhSachCoc = { yeuCauCocHotel: bool, tyLe: 0.3 }`.

- [ ] Test thất bại `GetCatalog_DepositPolicy_ReflectsExtensionSettings` (Theory): seed `EXTENSION_SETTINGS` lần lượt `{"cocHotel":true,"giuCho":true}` → `YeuCauCocHotel=true`; `{"cocHotel":true,"giuCho":false}` → false; không có row → false; JSON `"x"` (không phải object) → false. Mọi case đều có `TyLe == 0.30m`.
- [ ] Chạy `dotnet test backend/tests/PetSpa.Tests --filter CatalogEndpointTests`, kỳ vọng FAIL (lỗi compile hoặc assert).
- [ ] Implement helper theo pattern `OtpEmailSetting`. `BookingCreateService` dùng `RequiresAsync` và `Rate`. Catalog điền `ChinhSachCoc`.
- [ ] Chạy lại filter `CatalogEndpointTests|AdminCatalogReadEndpointTests|Booking`, kỳ vọng PASS (các test tạo booking có cọc không hồi quy).
- [ ] Cập nhật api-contract.
- [ ] Commit: `feat(api): expose hotel deposit policy in public catalog (E02)`

### Task 4b: WP-D FE cọc theo chính sách (QA-S3-07, UX-S3-015) · S

**Files:**
- Modify: `frontend/src/components/booking/LiveSpaBookingForm.vue:295-297,669`
- Modify: `frontend/src/views/customer/CustomerBookingView.vue`, `frontend/src/views/customer/CustomerTrackingView.vue`
- Modify (nếu catalog được map lại): adapter catalog trong `frontend/src/services/api/` — giữ nguyên `chinhSachCoc`
- Test: `LiveSpaBookingForm.spec.js`, `LiveHotelComboBooking.spec.js`, `Tracking.spec.js`

**Interfaces:** Consumes `catalog.chinhSachCoc` từ Task 4a.

- [ ] Test thất bại:
  - Form có Hotel, `chinhSachCoc: { yeuCauCocHotel: false, tyLe: 0.3 }` → text không khớp `/đặt cọc/`.
  - Form có Hotel, `yeuCauCocHotel: true` → text chứa `'đặt cọc tạm tính 30%'` và đúng số tiền `round(total*0.3)`.
  - Thiếu `chinhSachCoc` → không có số cọc.
  - Màn thành công `tienCoc: { soTienYeuCau: 150000, hetHanAt: '2026-12-20T03:00:00Z' }` → text chứa `'150.000'`; `tienCoc: null` → không chứa `'cọc'`. Tracking tương tự.
- [ ] Chạy test, kỳ vọng FAIL. Implement theo spec WP-D. Chạy lại, kỳ vọng PASS.
- [ ] Commit: `fix(booking): deposit estimate follows server policy, show server tienCoc`

### Task 5: WP-C Tra cứu khớp contract (QA-S3-06, UX-S3-009) · S

**Files:**
- Modify: `frontend/src/views/customer/CustomerTrackingView.vue:80-125`
- Modify: `frontend/src/components/tracking/BookingProgress.vue`
- Test: `frontend/tests/components/Tracking.spec.js`

- [ ] Viết test thất bại với fixture **đúng shape contract** (BookingPet có `maChiTietDon, maThuCung, tenThuCung, trangThai, canNangChot: null, dichVu: [], nhatKy: []`; Tracking không có `updatedAt`):
  - `không render field thiếu`: text không khớp `/undefined| · kg|--:--/`.
  - `có cân nặng chốt thì hiện kg`: `canNangChot: 4.5` → chứa `'4.5 kg'` (hoặc `'4,5 kg'` nếu dùng định dạng vi-VN, chọn một và giữ nhất quán).
  - `BookingProgress CONFIRMED`: mount `status: 'CONFIRMED'` → phần tử `[aria-current=step]` có text `'Đã xác nhận'`; không có bước nào chứa `'Chờ tiếp nhận'`.
- [ ] Chạy test, kỳ vọng FAIL.
- [ ] Sửa theo spec WP-C: icon `PawPrint`, dòng kg có điều kiện, `loadedAt`, các bước lấy từ `ENUM_BADGES.BookingState`.
- [ ] Chạy test, kỳ vọng PASS.
- [ ] Commit: `fix(tracking): render only contract fields, fix progress steps`

### Task 6: WP-E Nhãn enum và ngày giờ (QA-S3-08, QA-S3-10 copy) · M

**Files:**
- Modify: `frontend/src/utils/formatters.js` (thêm `ServiceType`)
- Modify: `LiveBookingWorkspace.vue:7,22`, `LiveSpaBookingDetail.vue:3,80,84`, `LiveSpaInvoice.vue:12`, `LiveDepositsRefundsWorkspace.vue:29,78,80`, `AdminServicesView.vue:67`, `AdminReportsView.vue:36-45`
- Test: `frontend/tests/unit/s3UiFoundation.spec.js`, `LiveBookingWorkspace.spec.js`, `LiveSpaBookingDetail.spec.js`, `LiveDepositsAndHandoverExceptions.spec.js`, `AdminServices.spec.js`, `AdminReports.spec.js`

- [ ] Viết test thất bại:
  - Unit: `formatEnumLabel('ServiceType','SPA_ADVANCED')` khác `'SPA_ADVANCED'`; `formatEnumLabel('ServiceType','XYZ')` không throw.
  - `LiveBookingWorkspace`: card của booking `CONFIRMED` chứa `'Đã xác nhận'`, không chứa `'CONFIRMED'`; `<option>` vẫn có `value="CONFIRMED"`.
  - `LiveDepositsAndHandoverExceptions`: text không khớp `/\d{4}-\d{2}-\d{2}T/`.
  - `AdminReports`: khi service reject, text chứa `'bấm Áp dụng'` và vẫn không render bảng.
- [ ] Chạy test, kỳ vọng FAIL.
- [ ] Thêm nhóm `ServiceType` (lấy các giá trị `loaiDichVu` có trong seed `CatalogSeed`). Thay các interpolation bằng `formatEnumLabel`/`formatDateTime`. Option: `<option v-for="s in states" :key="s" :value="s">{{ formatEnumLabel('BookingState', s) }}</option>`.
- [ ] Chạy các file spec trên, kỳ vọng PASS.
- [ ] Commit: `fix(ui): Vietnamese labels for enums and dates in internal screens`

### Task 7: WP-G Phản hồi khi bị chặn (UX-S3-014, 010) · S

**Files:**
- Modify: `frontend/src/components/booking/LiveSpaBookingDetail.vue` (luồng check-in, dòng 97 + handler)
- Modify: `frontend/src/components/care/CarePetCard.vue:155-176`
- Test: `LiveSpaCheckin.spec.js`, `CareBoard.spec.js`

- [ ] Viết test thất bại:
  - `check-in 409 hiện lý do cạnh bé`: mock E15 reject `{ status: 409, message: 'Chưa có ca làm việc được duyệt' }` → phần tử `[data-testid=checkin-error-<id>]` chứa message.
  - `quá hạn dài được định dạng`: `mocCuoiCa` cách hiện tại 35188 phút → text chứa `'Quá hạn 24 ngày'`, không chứa `'35188'`.
- [ ] Chạy test, kỳ vọng FAIL.
- [ ] Implement: lưu lỗi check-in theo `maChiTietDon` và render dưới nút. Nhánh quá hạn dùng lại logic ngày/giờ/phút của nhánh "Còn" (tách thành một hàm cục bộ `formatDuration(mins)` dùng chung cho cả hai nhánh).
- [ ] Chạy test, kỳ vọng PASS.
- [ ] Commit: `fix(ui): explain blocked check-in and humanize overdue time`

### Task 8: Gate đợt 1

- [ ] `cd frontend && npm test`: toàn bộ PASS. `npm run build`: không lỗi.
- [ ] Trình duyệt ở 1440/768/390/360: `/`, `/services`, `/booking` (submit trống), `/tracking`. Chụp bằng chứng.
- [ ] Trên **môi trường cô lập** (Neon branch hoặc DB local, tài khoản test do người dùng cấp), chạy verification plan §6 bước 1–7 của audit: Customer đặt (Spa + Hotel, 2 bé) → tra cứu → Lễ tân xác nhận → tiếp nhận đúng ca → Spa chăm sóc → hoàn thành → thanh toán → bàn giao → đánh giá. Chạy thêm cọc/hoàn cọc, hủy, no-show.
- [ ] Mở PR1 vào `feat/sprint3-enterprise-readiness`; review theo AGENTS.md (TV review).

**Dependency:** Task 4b phụ thuộc Task 4a. Task 3 và Task 4b cùng sửa `LiveSpaBookingForm.vue` → làm tuần tự. Các task khác độc lập với nhau.

### Kết quả thực tế đợt 1 (2026-12-20)

Phần trên là **kế hoạch gốc**, giữ nguyên để đối chiếu. Phần này ghi kết quả thực tế.

| Task | Commit | Ghi chú |
|---|---|---|
| T1 | 1a70841 | |
| T2 | 9eef1c2 | |
| T3 | a627be2 | sửa tiếp ở W1-B |
| T4a | 298596d | sửa tiếp ở W1-A |
| T4b | 8a25580 | sửa tiếp ở W1-C |
| T5 | ad340b6 | sửa tiếp ở W1-C |
| T6 | ef36720 | sửa tiếp ở W1-D |
| T7 | 4a9267a | sửa tiếp ở W1-E/F |

**Corrective tasks** (sau khi Tech Lead review lần 1 trả REQUEST CHANGES):

| ID | Nội dung | Commit |
|---|---|---|
| W1-A | Cọc Hotel fail-closed: `HotelDepositMode {Off, Required, Invalid}`; cấu hình hỏng → 503 cho đơn Hotel; `CatalogDepositPolicyDto`; cập nhật api-contract | 870c4ff |
| W1-B | Validation a11y: id theo `pet.key`, nhãn "Thú cưng N: …", cân nặng tối đa 2 chữ số thập phân, link summary focus field (không đổi `location.hash`), không gọi API khi lỗi | 004794e |
| W1-C | Banner cọc dùng `tyLe` server; màn thành công hiện số tiền và hạn; Tracking hiện nhãn DepositRequestState, hạn chỉ khi CHO_THU, `loadedAt` chỉ cập nhật khi thành công | 004794e |
| W1-D | Nhãn enum/ngày/tiền ở hóa đơn, cọc/hoàn cọc, filter đơn; không đổi value. Bỏ đổi select ở ServiceForm vì contract cho phép free text | f1d170c |
| W1-E | Lỗi check-in theo từng bé (`checkinErrors[petId]`), gồm TEMPORARY_FAILURE và ASSIGNMENT_UNAVAILABLE | cf1fbe3 |
| W1-F | Self-review: `formatDuration` thống nhất ("X ngày Y giờ"); phát hiện trên trình duyệt: ngày ISO trên card đơn và tiêu đề "Cọc 30%" cứng | 1eba718, 58b9044 |
| Review độc lập | Khôi phục assertion "30%" bị nới lỏng ở 8a25580 | 986171b |
| M11 | Summary lỗi đồng bộ với validation client sau lần submit đầu: xóa lỗi đã sửa, đánh lại số pet, ẩn khi hết lỗi, không focus lại, giữ nguyên lỗi server | f7f549c |
| M12 | Tracking: heading "Thông tin đặt cọc" cho mọi trạng thái; hạn chỉ hiện khi CHO_THU | f7f549c |
| M13 | Cảnh báo sức chứa tách sang `availabilityError` (hiện trong vùng trạng thái sức chứa); kiểm tra sức chứa không xóa summary validation client; cảnh báo xóa khi input đổi hoặc re-check | commit M13 |

**Gate thực tế** (revision ghi rõ từng dòng, chi tiết ở audit §8):
1. Test mục tiêu: PASS. Mỗi lỗi sửa đều có test RED trước rồi mới GREEN, gồm M11 (3 test RED; test giữ lỗi server xanh từ đầu, giữ lại làm guard) M12 (4 test RED) và M13 (5 test RED).
2. `dotnet test` toàn bộ trên PostgreSQL tạm: 1380/1380 PASS ở `870c4ff`. Backend không đổi sau đó nên không chạy lại.
3. `npm test`: 731/731 PASS ở `58b9044`; **739/739 PASS ở `f7f549c`**; **744/744 PASS ở commit M13**.
4. `npm run build`: PASS ở `58b9044`, `f7f549c` và commit M13.
5. `git diff --check`: sạch ở `f7f549c` và commit M13.
6. Trình duyệt (FE 5181 → API 5122 → DB tạm): chạy trên `004794e`…`58b9044`, xem audit §8.1. **Không** chạy lại cho `986171b`/`f7f549c`; M11/M12/M13 chưa kiểm trên trình duyệt.
7. E02/E30r/E04 với cọc BẬT/TẮT, Tracking, form nội bộ: PASS trên trình duyệt ở revision của dòng 6.
8. Regression đầy đủ đến thanh toán/bàn giao/đánh giá: **Blocked**, vì không có ca APPROVED vào giờ kiểm. Xem audit §8.3.
9. Review độc lập (`31506f8..58b9044` + docs): APPROVE với 2 góp ý nhỏ. Một góp ý đã sửa ở `986171b`; còn lại test 503 với `giuCho: null` chưa thêm (logic đã có test ở Catalog). Tech Lead review: APPROVE WITH MINOR FIXES → M11, M12, L06–L08; vòng sau → M13.

**Effort thực tế:** khoảng 2,5 ngày (kế hoạch 1,5–2). Phần vượt là vòng corrective W1-A..F và việc dựng môi trường kiểm chứng cô lập.

---

## Đợt 2 — PR2 `fix/s3-ui-ux-wave2` (polish, responsive, a11y)

**ĐÃ TRIỂN KHAI VÀ ĐÃ QUA VÒNG CORRECTIVE (2026-12-20), chờ Tech Lead review cuối trước khi push/PR. Kết quả ở mục "Kết quả Wave 2" cuối đợt.** Nhánh `fix/s3-ui-ux-wave2` tách từ `ddb4b50` sau khi PR1 (#91) merge. Commit, bằng chứng và trạng thái từng finding: audit §9. Kế hoạch gốc giữ nguyên bên dưới để đối chiếu. Effort ≈ 3–4 ngày (bản cũ ước 1,5 ngày khi chưa có 2A/2C/2D/2E). Rollback: revert PR, vì chỉ có FE, không migration.

**Quy tắc chung:**
- Mục đánh dấu *ứng viên* mới chỉ thấy qua source hoặc một lần trên trình duyệt. Phải tái hiện trước khi sửa; không tái hiện được thì ghi "Không tái hiện" và bỏ.
- Kiểm qua source không được ghi Pass trên trình duyệt.
- Không đổi state machine, filter semantics, schema, auth, quyền hay dependency.
- Mỗi gói ghi lại: bằng chứng, Must/Should/Optional, file, dependency, AC, cách test, rủi ro hồi quy, rollback và effort thực tế.

### Gói 2A — Audit bổ sung nội bộ (Must, làm đầu tiên) · M
- **Phạm vi:** Lễ tân, KTV Spa, Admin trên trình duyệt ở 768 và 1366 (cộng 390 cho KTV). Chạy trong giờ có ca APPROVED để mở được luồng tiếp nhận → chăm sóc → thanh toán → bàn giao → đánh giá. Luồng này đang Blocked ở audit §8.3.
- **Đầu ra:** bổ sung audit §9 với bằng chứng; xác nhận hoặc loại các ứng viên của 2C–2F.
- **AC:** mỗi màn nội bộ trong phạm vi có kết quả Pass, Fail hoặc Blocked kèm lý do; không có mục nào "chưa kiểm" mà không có lý do.
- **Dependency:** chặn 2C, 2D và 2E. Cần môi trường cô lập như Wave 1 (port riêng, DB tạm, không Neon, không SMTP thật).

### Gói 2B — Customer (Must: T9, T11; Should: T10) · M
- **Task:** T9 (dialog giá + chọn sẵn), T10 (thanh dính đáy mobile), T11 (input file + dialog xác nhận).
- **AC bổ sung:**
  - Chọn sẵn dịch vụ đúng phạm vi lẻ, combo hoặc Hotel; `SPA_ADVANCED` không bán lẻ.
  - Catalog tải lại không ghi đè lựa chọn người dùng đã sửa.
  - Form nội bộ (`internalMode`) không bị ảnh hưởng.
  - Nhiều bé: chọn sẵn chỉ áp vào bé 1.
  - Bàn phím ảo không che input (kiểm ở 360/390).
  - Không double submit: nút khóa khi đang gửi; idempotency key giữ nguyên.
- **Test:** spec T9–T11, test idempotency cũ phải còn PASS, và kiểm trên trình duyệt ở 360/390.
- **Rủi ro:** `LiveSpaBookingForm.vue` được dùng chung cho Customer và nội bộ, nên T9, T10 và T11 phải làm tuần tự.

### Gói 2C — Lễ tân (Must sau khi 2A xác nhận) · M
- **Ứng viên** (audit §8.2):
  - Filter thiếu "Tất cả" ở `LiveBookingWorkspace.vue`. Trước khi sửa phải xác minh:
    - Backend list đơn chấp nhận việc bỏ tham số trạng thái.
    - Store không tự chèn `PENDING` khi trạng thái rỗng.
    - FE không gửi enum `ALL` hay value mới.
    - Đổi filter thì reset pagination về trang đầu.
    - Quyền xem đơn giữ nguyên.

    Nếu backend không hỗ trợ bỏ trạng thái thì dừng và báo lại, không thêm endpoint.
  - Thông báo "Đã xác nhận thu cọc." vẫn còn sau khi xác nhận đơn ở `LiveSpaBookingDetail.vue` (bug). **Must** nếu tái hiện được trên trình duyệt.
  - Card hiện "Phòng #1" thay cho tên phòng.
- **Task gốc:** T13 (thứ bậc nút hủy/no-show/phụ phí).
- **Hạng mục cần 2A xác nhận:**
  - Tìm đơn theo mã/SĐT bằng các component có sẵn, không thêm endpoint.
  - Preset hôm nay, ngày mai, chờ xác nhận.
  - Card có đủ thông tin để ra quyết định, với một hành động chính rõ ràng.
  - Trạng thái empty, error và retry.
- **AC:**
  - Filter giữ nguyên semantics: "Tất cả" tương đương bỏ tham số trạng thái và không gửi value mới.
  - Thông báo thành công bị xóa khi có thao tác tiếp theo.
  - Không còn hiện id kỹ thuật.
- **Test:** `LiveBookingWorkspace.spec.js`, `LiveSpaBookingDetail.spec.js`, cộng trình duyệt ở 1366/768.

### Gói 2D — KTV Spa (Should; một phần thành Must sau khi xác minh) · S–M
- **Nâng Must:** nếu 2A xác minh được một trong hai vấn đề sau thì mục đó thành Must:
  - Cảnh báo sức khỏe/dị ứng không thấy được trên card mà không mở chi tiết.
  - Nhãn vai trò hiển thị sai hoặc là mã thô.
- **Phạm vi:**
  - Nhãn vai trò.
  - Cảnh báo sức khỏe và dị ứng nổi bật trên card.
  - Hạn và độ ưu tiên.
  - Giảm cuộn trên mobile 390.
  - Kiểm `formatDuration` trên trình duyệt khi có bé đang làm (UX-010, hiện mới Partial).
- **Ràng buộc:** không đổi state machine chăm sóc; giữ Q-3 (mã tra cứu vẫn hiện cho KTV).
- **AC:** cảnh báo sức khỏe hiện được mà không cần mở chi tiết; không tràn ngang ở 390.
- **Test:** `CareBoard.spec.js`, `CarePetCard`, cộng trình duyệt.

### Gói 2E — Admin và dùng chung (Must: T12; Should phần còn lại) · M
- **Task:** T12 (thông báo thiếu quyền).
- **AC bổ sung cho T12:**
  - Không có redirect loop.
  - Refresh không lặp lại thông báo (xóa `denied` khỏi query sau khi hiện).
  - Hết phiên (401) vẫn về đăng nhập, không bị hiểu nhầm thành thiếu quyền.
- **Ứng viên:** mã vai trò thô ở `EmployeePermissionEditor.vue:81`.
- **Phạm vi kiểm:**
  - Báo cáo B4/B5, Settings, Outbox, tài chính.
  - Trạng thái loading, empty, error và retry.
  - Bảng, filter và dialog ở 768.
- **Test:** `phase2Routing.spec.js`, spec của từng màn Admin, cộng trình duyệt ở 1366/768.

### Gói 2F — A11y và polish (Should/Optional) · S–M
- **Task:** T14.
- **Ứng viên:**
  - Copy lỗi kỹ thuật "Không thể kết nối đến máy chủ Backend .NET." ở `services/httpClient.js:108`.
  - Tooltip native tiếng Anh ở form check-in. Dùng `novalidate` + validation riêng như WP-B.
- **Phạm vi:**
  - Bàn phím, focus, aria, reduced motion.
  - Touch target ≥ 44px, tương phản, zoom 200%, tràn ngang.
  - Component dùng chung cho nhất quán.
- **Ràng buộc:** không sửa chỉ để report impeccable về 0. Mỗi sửa phải gắn với một vấn đề người dùng thấy được.
- **Test:** spec liên quan, cộng Tab qua các form chính và bật reduced-motion trên trình duyệt.

### Gói 2G — Verification cuối (Must) · S
- **Việc:** chạy T15.
- **Retest:** mọi QA-S3 và UX-S3 ID, gồm các mục Partial/Blocked ở audit §8.
- **Phạm vi:** desktop và mobile, đủ 4 vai trò (Customer, Lễ tân, KTV, Admin).
- **Điều kiện Go:**
  - Không còn lỗi Critical/High mở, không còn blocker trên luồng demo chính.
  - Mọi mục Must có bằng chứng retest: revision, viewport, vai trò, kết quả.
  - Mục không kiểm được ghi rõ **Blocked** kèm lý do, không ghi Pass.
  - Tài chính (cọc, hoàn cọc, hóa đơn, thanh toán) và luồng xuyên vai trò (Customer → Lễ tân → KTV → thanh toán → bàn giao → đánh giá) được kiểm trên backend live cô lập, không chỉ mock.
  - Unit test không thay cho kiểm trên trình duyệt với mục UX.
- **Kết quả:** quyết định demo Go/No-Go, ghi vào audit.

**Thứ tự:** 2A → (2B song song với 2C/2D/2E theo kết quả 2A) → 2F → 2G. 2C và 2F cùng sửa `LiveSpaBookingDetail.vue` (check-in), nên làm tuần tự.

Các Task 9–15 dưới đây là bước chi tiết của các gói trên.

### Task 9: UX-S3-001 Dialog dịch vụ và chọn sẵn · M
**Files:** `CustomerServicesView.vue`, `ServiceCard.vue`, `LiveSpaBookingForm.vue` · **Test:** `ServiceCardPrice.spec.js`, `LiveSpaBookingForm.spec.js`
- [ ] Test: giá trong dialog giống chuỗi giá của card (cùng hàm định dạng, có "Từ"/"/ đêm"); CTA `href` chứa `dichVu=<id>`; form mount với `route.query.dichVu` hợp lệ thì dịch vụ đó được chọn ở bé 1; nếu id là `SPA_ADVANCED` hoặc không tồn tại thì không chọn gì và không lỗi.
- [ ] Implement, chạy test, commit `feat(public): carry selected service into booking`.

### Task 10: UX-S3-005 Thanh dính đáy trên mobile · M
**Files:** `LiveSpaBookingForm.vue` · **Test:** `LiveSpaBookingForm.spec.js`
- [ ] Test: tồn tại `[data-testid=mobile-submit-bar]` có class `lg:hidden`, chứa tạm tính và nút submit (`type=submit`, cùng `form`).
- [ ] Implement `sticky bottom-0`, có `padding-bottom: env(safe-area-inset-bottom)`. Kiểm trên trình duyệt ở 360: thanh không che field đang focus. Commit.

### Task 11: UX-S3-006, 007 Input file và dialog xác nhận · S
**Files:** `LiveSpaBookingForm.vue` · **Test:** `LiveSpaBookingForm.spec.js`
- [ ] Test: không còn `window.confirm` (spy `toHaveBeenCalledTimes(0)`) khi bỏ một bé đã chọn dịch vụ, thay vào đó hiện dialog xác nhận; label upload chứa `'Chọn ảnh'`.
- [ ] Implement bằng PrimeVue `Dialog` có sẵn. Commit.

### Task 12: UX-S3-008 Thông báo thiếu quyền · S
**Files:** `router/index.js:185-187`, `layouts/AppLayout.vue` · **Test:** `tests/unit/phase2Routing.spec.js`
- [ ] Test: user không có `FINANCE_MANAGE` vào `/admin/dashboard` → redirect tới trang chủ theo vai trò, kèm `query.denied === '1'`; AppLayout render `'Bạn không có quyền truy cập trang này'`.
- [ ] Implement (không đổi logic phân quyền, chỉ thêm query). Commit.

### Task 13: UX-S3-019 Thứ bậc nút nguy hiểm · S
**Files:** `LiveSpaBookingDetail.vue:35-55` · **Test:** `LiveSpaBookingDetail.spec.js`
- [ ] Test: nút submit hủy/no-show có class `btn-danger`; khu vực có `data-testid=danger-zone` nằm sau các thao tác thường.
- [ ] Implement, commit.

### Task 14: UX-S3-017, 018, 020, 021 Polish nhỏ · S
**Files:** `AppLayout.vue`, `LiveScheduleWorkspace.vue:324,366`, `CustomerHomeView.vue`, `PublicNavbar.vue`
- [ ] "Workspace Hub" → "Không gian làm việc"; thêm `motion-reduce:animate-none` cho chấm ping.
- [ ] `border-l-4` → nền hoặc badge trạng thái; chạy lại `impeccable detect` cho file này, `side-tab` = 0.
- [ ] Home: giữ một CTA chính trong màn đầu, bỏ caption overlay.
- [ ] Nút menu: `:aria-label="open ? 'Đóng menu' : 'Mở menu'"` (test trong `Phase2Navigation.spec.js` hoặc spec của navbar).
- [ ] Commit.

### Task 15: Gate đợt 2
- [ ] `npm test`, `npm run build` PASS.
- [ ] Trình duyệt 1440/1366/768/390/360 cho public và (khi có phiên) nội bộ; Tab qua form đặt lịch; bật reduced-motion.
- [ ] Mở PR2.

### Kết quả Wave 2 (ghi sau khi làm; kế hoạch gốc ở trên không sửa)

**Gói và task:**

| Gói / Task | Commit | Kết quả |
|---|---|---|
| 2A audit nội bộ | (tài liệu) | Xong. Ứng viên §8.2 đã xác nhận và gắn vào 2C–2F. Luồng tiếp nhận → đánh giá vẫn Blocked, nhưng lý do mới là storage ảnh (audit §9.4), không phải thiếu ca |
| 2B / T9, T10, T11 | `db38c8b` | Xong, Verified |
| 2C / T13 | `b012312`, `e9d7e47` | Xong, Verified. Filter "Tất cả" = bỏ tham số trạng thái, không thêm endpoint |
| 2D | `5eedc3d` | Nhãn vai trò Verified. Ghi chú sức khỏe trên card: Fixed (unit test), Blocked trên trình duyệt. Dị ứng lúc đặt lịch: Accepted limitation W2-D1 |
| 2E / T12 | `f1ac34d` | Xong, Verified |
| 2F / T14 | `f1ac34d`, `e9cda6e` | Xong, Verified |
| 2G / T15 | `b93e4da` + tài liệu | Gate chạy xong: test, build, trình duyệt, review độc lập. Chưa mở PR2 theo yêu cầu, chờ Tech Lead review cuối |

**Corrective sau review Tech Lead (REQUEST CHANGES):**

| Mục | Commit | Thay đổi | Test |
|---|---|---|---|
| W2-R01 (+R05) | `c5f0fb9` | Một hàm số hoàn khả dụng cho nút, số điền sẵn và validate; không trừ `daHoan` hai lần; 409 → tải lại | `LiveDepositsAndHandoverExceptions.spec.js` |
| W2-R05 | `c5f0fb9` | Tra cứu hiện đang xử lý / một phần / toàn bộ kèm số tiền, không lộ thông tin nội bộ | `Tracking.spec.js` |
| W2-R02 | `39fb40e` | Một hàm `requestRemovePet` cho cả hai lối bỏ bé | `LiveSpaBookingForm.spec.js`, `LiveCustomerPetSuggestion.spec.js` |
| W2-R03 | `39fb40e` | Một watcher thay cho hai | `Phase2Navigation.spec.js` |
| W2-R04 | `39fb40e` | Chọn sẵn Hotel không phụ thuộc danh sách Spa | `LiveSpaBookingForm.spec.js` |
| W2-R06 (minor fix, APPROVE WITH MINOR FIX) | commit `fix(booking): preserve entered pet data…` | `isBlankPet` dùng lại `hasPetData`: chọn hồ sơ đã lưu không ghi đè bé có ảnh tiêm chủng hoặc ghi chú dị ứng; bé trống vẫn được thay | `LiveCustomerPetSuggestion.spec.js` (3 test W2-R06, RED trước khi sửa) |

**Verification:**
- Vitest 820/820 PASS (sau R06; trước R06 là 817/817).
- `npm run build` OK.
- `git diff --check` OK.
- Backend 1380/1380 PASS; không đổi backend từ lúc chạy.
- Trình duyệt và E2E trên DB tạm: audit §9.2–§9.4.
- Diễn tập trên môi trường demo: audit §9.4b. Đặt lịch, tra cứu, xác nhận, phân quyền và R06 Pass; từ tiếp nhận trở đi Blocked vì project Supabase trong cấu hình demo không còn tồn tại (NXDOMAIN).
- Bảng tổng hợp: audit §9.6.

**Còn lại sau Wave 2 (cần quyết định nghiệp vụ hoặc API, không mở Wave 3):**
- **W2-D1:** thêm trường dị ứng vào E38 (đổi API contract).
- **W2-D3:** ẩn khu hóa đơn trên đơn đã hủy.
- **W2-D4:** tìm đơn toàn bộ (cần tham số API).
- **Môi trường:** cấp project/bucket Supabase hợp lệ cho cấu hình demo, rồi retest đặt lịch có ảnh, tiếp nhận → chăm sóc → hóa đơn → thanh toán → bàn giao → đánh giá. Đây là điều kiện để demo chuyển từ NO-GO sang GO (audit §9.7).
- **Quan sát Low ngoài phạm vi:**
  - lỗi tiếp nhận được đọc hai lần vì có hai `role=alert`;
  - URL tra cứu chứa mã.

**Effort thực tế:** khoảng 3,5 ngày, gồm vòng corrective.

---

## Deferred (không làm nếu chưa có quyết định)

- Đã chốt 2026-12-19: Q-1 làm ở Task 4a; Q-2 giữ hotline tượng trưng; Q-3 giữ nguyên mã tra cứu cho KTV. Không còn mục deferred từ các câu hỏi này.
- Backlog giữ nguyên, không đưa vào Wave 2: wizard đặt lịch mới, lưu nháp, global search, redesign dashboard, PWA/offline, đổi state machine, viết lại design system, thêm dependency UI. Cost/benefit ở spec §6.
