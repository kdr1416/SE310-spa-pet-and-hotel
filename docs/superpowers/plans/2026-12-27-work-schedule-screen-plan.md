# Màn lịch làm việc Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Trạng thái:** đã sửa theo hai lần review ngày 27/12/2026, Tuấn duyệt ngày 27/12/2026, đã triển khai theo cách Native trên `feat/work-schedule-screen` từ `68ceaec`. Đã đo hai API trên backend thật với PostgreSQL test cục bộ.

**Goal:** Quản lý thấy ngay yêu cầu chờ duyệt và ca có khách chưa ai được duyệt, rồi duyệt lần lượt; nhân viên đăng ký một ca bằng một lần bấm.

**Architecture:** Luật tính ô, ca thiếu và hàng chờ nằm trong một file hàm thuần. `LiveScheduleWorkspace.vue` là nơi duy nhất gọi API và gửi lệnh. Các component còn lại chỉ nhận dữ liệu và phát sự kiện.

**Tech Stack:** Vue 3, Pinia, PrimeVue 4 (`Dialog`), Tailwind 3, Vitest + jsdom.

**Spec:** [2026-12-27-work-schedule-screen-design.md](../specs/2026-12-27-work-schedule-screen-design.md). Đọc spec trước; plan chỉ ghi file, tên hàm, giá trị và test. Hình mẫu: bản xem trước cục bộ `docs/plans/2026-12-27-ba-man-hinh-preview.html`.

## Global Constraints

- Tách nhánh `feat/work-schedule-screen` từ `origin/feat/sprint3-enterprise-readiness` mới nhất (lúc viết là `ee2a153`), không dùng `develop` ở máy.
- Trước Task 1, chạy `git diff ee2a153 HEAD -- frontend/src/components/schedule frontend/src/composables/useSpaCommand.js frontend/src/components/shared/ConfirmReasonDialog.vue frontend/src/utils/dates.js frontend/tests/components/LiveScheduleWorkspace.spec.js frontend/tests/components/ScheduleRosterAndCalendar.spec.js`. Có thay đổi thì so lại với spec trước.
- Chỉ sửa frontend. Không thêm dependency, API, schema, quyền. Không đổi `scheduleService.js`, `useSpaCommand.js`, `ConfirmReasonDialog.vue`, `ScheduleWorkspace.vue`, các màn Mock, `ScheduleRegistration.spec.js`.
- Quyền: chỉ dùng `hasExplicitGrant(auth.user, …)` từ `@/utils/permissions`, không dùng `auth.can` (luôn cho `ADMIN` qua). Quyền quản lý phải kèm `auth.isAdmin`. Test dùng `ADMIN` có đủ `SCHEDULE_REGISTER`, `SCHEDULE_APPROVE`, `SYSTEM_CONFIG`; nhân viên có `SCHEDULE_REGISTER`; trừ test thử thiếu quyền.
- Mock của lệnh đăng ký, duyệt, hủy, chuyển trả đủ `ShiftRegistrationDto` như máy chủ, với `tenNhanVien: null` và không có `soPetDuocGan`. Mock mở đợt trả `ShiftWindowDto` (`maDot`, `tuNgay`, `denNgay`, `moAt`, `dongAt`).
- Lỗi tới component không có mã HTTP: `httpClient` chỉ ném phần thân. Code chỉ xét `errorCode`, không xét `status`. Mock lỗi máy chủ là `{ success: false, errorCode, message }`; mock mất mạng là `{ success: false, message }`. **Lỗi chắc chắn** trong plan này là lỗi mà `useSpaCommand` không đặt `uncertain`.
- Nhân viên không bao giờ gửi `maNhanVien`. Không dùng `window.prompt`.
- Câu chữ lấy đúng từ spec mục 5, 6 và 7. Không tạo `<h1>`.
- Chữ nhỏ nhất 12px, nội dung ô từ 13px, vùng bấm từ 44px, tương phản từ 4,5:1. Trạng thái luôn có chữ. Chuyển động 150–250ms, tắt khi `prefers-reduced-motion`.
- File test dựng component phải mở đầu bằng `// @vitest-environment jsdom`. Lệnh `npm`/`npx` chạy trong `frontend/`.
- Bước commit chỉ chạy khi Tuấn đồng ý. Stage đúng từng file, không `git add -A`, không thêm dòng ghi công AI.
- "Test cũ" chỉ sửa ở chỗ được nêu tên. Test cũ khác bị đỏ thì dừng lại tìm nguyên nhân, không sửa kỳ vọng cho xanh.

## Review Focus

Năm tình huống dễ gặp, test nằm ở task trong ngoặc.

1. Lệnh thành công nhưng lần đọc lại lỗi: ca vẫn hiện trạng thái mới (Task 3, 6).
2. Dải nào đọc lỗi thì chỉ phần của dải đó mất kết luận, dải kia vẫn đúng (Task 5).
3. Đăng ký ca A chưa rõ kết quả: không gửi được ca B (Task 3).
4. `Esc` trong hộp thoại lý do chỉ đóng hộp thoại, khung chi tiết còn nguyên (Task 6).
5. Cửa sổ qua mốc 900px khi đang gõ lý do chuyển ca: chữ còn nguyên (Task 5).

## Các file sẽ đụng tới

Đường dẫn tính từ `frontend/`.

| File | Việc | Task |
|---|---|---|
| `src/utils/workSchedule.js` (mới) | Luật ở spec 5.2, 5.3, hàng chờ, ca tiếp theo, dòng báo đợt | 2 |
| `src/components/schedule/LiveScheduleWorkspace.vue` | Tải dữ liệu, gửi lệnh, khung bên | 1, 3, 5, 6 |
| `src/components/schedule/UpcomingShiftsCard.vue` | Một dòng "Ca tiếp theo" | 3 |
| `src/components/schedule/StaffShiftGrid.vue` (mới) | Tuần và tháng của nhân viên | 3 |
| `src/components/schedule/ShiftApprovalQueue.vue` (mới) | Hàng chờ và ca đã từ chối | 4 |
| `src/components/schedule/ShiftDetail.vue` (mới) | Chi tiết một ca, form chuyển ca | 4 |
| `src/components/schedule/ShiftWindowForm.vue` (mới) | Form mở đợt | 4 |
| `src/components/schedule/AdminRosterMatrix.vue` | Bảng duy nhất của quản lý, bản điện thoại | 5 |

**Điểm dừng nếu hết giờ:** sau Task 3. Khi đó nhân viên có màn mới, quản lý dùng màn cũ đã hết lỗi hủy nhầm. Task 5 và 6 chung một commit, vì giữa hai task đó quản lý xem được nhưng chưa thao tác được.

---

### Task 1: Sửa lỗi hủy ca nhầm ở màn cũ

Lỗi này làm mất ca thật nên sửa trước, merge riêng được. Nguyên nhân: `window.prompt` trả `null` khi bấm "Cancel", code đổi `null` thành "không có lý do" rồi vẫn gửi lệnh.

**Files:**
- Modify: `src/components/schedule/LiveScheduleWorkspace.vue` (`cancelRegistration`, `decide`, `openWithdrawal`, template nút hủy của quản lý)
- Test: `tests/components/LiveScheduleWorkspace.spec.js`

**Interfaces:**
- Produces: nút hủy của quản lý mở `ConfirmReasonDialog` đang dùng cho nhân viên (`withdrawTarget`). Test id `cancel-shift-{maDangKy}` giữ nguyên.

- [x] **Step 1: Viết test đỏ** `AC2 admin closes the cancel dialog without sending`: đăng nhập ADMIN, bấm `cancel-shift-11`.
  - Bấm nút "Quay lại" của hộp thoại, rồi thử lại với `Esc`: `cancelShiftRegistration` được gọi 0 lần.
  - Mở lại, bấm nút xác nhận khi để trống lý do: gọi đúng 1 lần, `maDangKy: 11`, `lyDo` là `undefined`.
  - `vi.spyOn(window, "prompt")` được gọi 0 lần ở cả hai trường hợp.
- [x] **Step 2: Chạy** `npx vitest run tests/components/LiveScheduleWorkspace.spec.js`. Expected: FAIL vì lệnh hủy gửi ngay khi bấm nút.
- [x] **Step 3: Viết code.** Cả hai vai trò dùng chung hộp thoại; tiêu đề và nút của quản lý là "Hủy ca này", lý do không bắt buộc, truyền `cancel-label="Quay lại"`. Lỗi chắc chắn thì đóng hộp thoại, tải lại, giữ thông báo cho cả hai vai trò. Bỏ `window.prompt` còn lại trong `decide`: từ chối luôn đi qua hộp thoại lý do.
- [x] **Step 4: Chạy** `npm run test`. Expected: PASS, không sửa test cũ nào.
- [x] **Step 5: Commit** `fix: stop cancelling a shift when the dialog is dismissed`

---

### Task 2: Luật của lịch làm việc

Mọi hàm ở đây là hàm thuần: chỉ tính từ dữ liệu truyền vào, không gọi API, không tự xem giờ (trừ `clockAt`).

**Files:**
- Create: `src/utils/workSchedule.js`
- Test: `tests/unit/workSchedule.spec.js`

**Interfaces:**
- Consumes: `localDate`, `localTime`, `addDays`, `weekDays`, `shortDate`, `weekdayLabel` từ `@/utils/dates`.
- Produces. `clock` là `{ ms, today, time }`; `shift` là một phần tử `ca` của `getBookingOptions`; `reg` là một dòng E27; `slot` là một dòng E34d:
  - `withLeftoverShifts(shifts, regs) -> shift[]`: thêm vào cuối những `maCa` có trong `regs` mà không có trong `shifts`, tên "Ca đã ngừng", `inactive: true`, không có giờ. `shifts` là `null` (chưa tải được giờ ca) thì tên là "Ca chưa rõ", không có `inactive`. Các hàm và component bên dưới nhận danh sách đã qua hàm này.
  - `clockAt(date = new Date()) -> clock`: ngày và giờ Việt Nam.
  - `isShiftEnded(ngay, shift, clock) -> boolean`: ngày trước hôm nay là đúng, ngày sau hôm nay là sai, hôm nay thì đúng khi `gioKetThuc <= time`. Ca không có giờ thì chỉ xét ngày.
  - `windowState(window, ms) -> "OPEN" | "UPCOMING" | "CLOSED"`: tính cả hai đầu mút.
  - `windowLines(windows, ms) -> string[]`: đợt đang mở trước, rồi đợt sắp mở. Rỗng thì trả câu "Hiện chưa mở đăng ký ca".
  - `isDayOpen(ngay, windows, ms) -> boolean`: xét mọi đợt đang mở.
  - `staffCell({ ngay, shift, shifts, mine, windows, holidays, canCare, clock }) -> { kind, label, note, reg }`. `holidays` là `Set` chuỗi ngày. `kind`: `APPROVED | PENDING | REJECTED | PAST | HOLIDAY | CLOSED | OVERLAP | DUTY | REGISTER`.
  - `defaultStaffWeek({ shifts, mine, windows, holidays, canCare, clock }) -> string`: ngày thứ Hai của tuần chứa ô `REGISTER` hoặc `DUTY` gần nhất theo `staffCell`, chỉ tìm từ hôm nay đến +89 ngày; không có thì tuần này.
  - `nextShift(mine, shifts, clock) -> { reg, shift } | null`.
  - `readSlots(response) -> slot[] | null`: `null` nghĩa là không kiểm tra được.
  - `isUncovered({ slot, shift, regs, clock }) -> boolean`: spec 5.2, ca có khách nhưng chưa ai được duyệt.
  - `listUncovered({ slots, regs, shifts, clock }) -> { ngay, maCa, slotDaDat, pending }[]`, gần nhất trước.
  - `pendingQueue(regs, shifts, clock) -> reg[]`, `rejectedList(regs, shifts, clock) -> reg[]`: từ hôm nay, xếp theo ngày, giờ ca, `maDangKy`.
  - `dayStripLabel({ holiday, uncovered, pending, approved }) -> string`.
  - `bookedText(slot) -> string`: "3 bé đã đặt"; `slotDaDat` là 0 mà `phutDaGiu` lớn hơn 0 thì "đã có khách đặt".
  - Hàm chữ (được đổi tên hoặc gộp nếu gọn hơn): `shiftText(shift) -> "ca sáng"`, `shiftShort(shift) -> "Sáng"`, `dayText(ngay) -> "thứ Hai 28/12"` hoặc `"Chủ nhật 03/01"`.

- [x] **Step 1: Viết test đỏ**, giờ cố định `clockAt(new Date("2026-12-28T03:00:00Z"))` (10:00 giờ Việt Nam), đợt đang mở là 27/12–10/01 trừ khi ghi khác. Các dòng trong bảng dùng ngày 04/01 và ca 1 trừ khi ghi khác. Ca 1 là 08:00–12:00, ca 2 là 13:00–17:00, ca 3 là 11:00–14:00 (để thử trùng giờ).
  - `AC7`, `it.each` theo đúng thứ tự bảng spec 5.3:

| Dữ liệu | `kind`, `label`, `note` |
|---|---|
| `APPROVED`, `soPetDuocGan: 2` | `APPROVED`, "Đã chốt", "2 bé" |
| `APPROVED`, `soPetDuocGan: 0` | `APPROVED`, "Đã chốt", "" |
| `PENDING`, đợt đã đóng | `PENDING`, "Chờ duyệt", "Bấm để rút" |
| `REJECTED`, đợt đang mở | `REJECTED`, "Bị từ chối", "" |
| 27/12, đợt đang mở | `PAST`, "Đã kết thúc", "" |
| Ngày nghỉ, `canCare: false`, đợt đang mở | `HOLIDAY`, "Nghỉ", "" |
| Ngày nghỉ, `canCare: true`, không có đợt mở | `CLOSED`, "Không mở", "" |
| Ca đã ngừng, không có đăng ký, đợt đang mở | `CLOSED`, "Không mở", "" |
| Ca chưa rõ giờ, không có đăng ký, đợt đang mở | `CLOSED`, "Chưa rõ", "" |
| Ca đã ngừng, `PENDING` | `PENDING`, "Chờ duyệt", "Bấm để rút" |
| Ca 3, đang chờ ca 1 cùng ngày | `OVERLAP`, "Trùng giờ", "" |
| Ca 2, đang chờ ca 1 cùng ngày | `REGISTER`, "+ Đăng ký", "" |
| Ca 3, ca 1 cùng ngày bị từ chối | `REGISTER`, "+ Đăng ký", "" |
| Ngày nghỉ, `canCare: true`, đợt đang mở | `DUTY`, "+ Đăng ký trực", "" |

  - Ca 1 hôm nay lúc 11:59:59 còn đăng ký được; 12:00:00 thì "Đã kết thúc". Lúc 15:00 hôm nay, ca sáng ngày mai vẫn đăng ký được.
  - `AC5`: đợt có `moAt` sau bây giờ thì `isDayOpen` sai; hai đợt cùng mở thì ngày của cả hai đều đúng. Đúng lúc `moAt` và `dongAt` là `OPEN`; quá `dongAt` 1 ms là `CLOSED`.
  - `windowLines`: ra đúng hai câu mẫu ở spec 6.5; đợt đã đóng không hiện.
  - `defaultStaffWeek`: đợt 04/01–10/01 đang mở ra `"2027-01-04"`; đã đăng ký kín ngày 04/01–10/01 mà đợt 11/01–17/01 cũng mở thì ra `"2027-01-11"`; không có đợt mở ra `"2026-12-28"`. `AC18`: hai đợt trên cùng mở, 04/01–10/01 đều là ngày nghỉ: `canCare: false` ra `"2027-01-11"`, `canCare: true` ra `"2027-01-04"`. Chỉ có đợt 05/04–11/04 (quá 90 ngày) đang mở thì ra `"2026-12-28"`.
  - `nextShift`: ca đang diễn ra vẫn là ca tiếp theo; qua 12:00 thì chuyển sang ca sau; bỏ qua `PENDING`.
  - `AC8`: `slotDaDat: 3`, chỉ có `PENDING` thì `isUncovered` đúng, `pending: 1`; đổi thành `APPROVED` thì sai. Cũng sai khi `moNhanKhach: false`, khi cả hai số bằng 0, hoặc ca đã kết thúc. `phutDaGiu: 60, slotDaDat: 0` thì vẫn đúng.
  - `readSlots`: `data: []` ra `[]`; `success: false`, `data` không phải mảng, hoặc dòng đang nhận khách mà `slotDaDat`/`phutDaGiu` không phải số nguyên thì ra `null`.
  - `pendingQueue`: có ca chờ ba tuần sau (AC3), xếp ca 1 trước ca 2 cùng ngày, bỏ ca của ngày 27/12. `AC19`: ca chờ có `maCa: 9` không có trong `shifts` vẫn nằm trong kết quả, xếp sau các ca có giờ cùng ngày.
  - `dayStripLabel`: ngày vừa nghỉ vừa thiếu ra "Nghỉ"; rồi "Thiếu", "2 chờ", "3 người", "Trống".
- [x] **Step 2: Chạy** `npx vitest run tests/unit/workSchedule.spec.js`. Expected: FAIL vì chưa có file.
- [x] **Step 3: Viết các hàm trên.** Trùng giờ khi hai khoảng giao nhau (`a.bắt đầu < b.kết thúc` và `b.bắt đầu < a.kết thúc`); ca nối tiếp không tính là trùng.
- [x] **Step 4: Chạy lại lệnh ở Step 2.** Expected: PASS.
- [x] **Step 5: Commit** `feat: add work schedule rules`

---

### Task 3: Tải dữ liệu và màn nhân viên

Nhánh quản lý trong `LiveScheduleWorkspace.vue` giữ nguyên giao diện và cách tải cũ ở task này. Chỉ nhánh `!admin` dùng phần mới.

**Files:**
- Create: `src/components/schedule/StaffShiftGrid.vue`
- Modify: `src/components/schedule/LiveScheduleWorkspace.vue`, `src/components/schedule/UpcomingShiftsCard.vue`
- Test: `tests/components/StaffShiftGrid.spec.js` (mới), `LiveScheduleWorkspace.spec.js`, `ScheduleRosterAndCalendar.spec.js`

**Interfaces:**
- Consumes: Task 2; `catalogService.getStayAvailability({ tuNgay, denNgay })` trả `data[].ngay`, `data[].ngayNghi`.
- Produces, trong workspace, Task 5 và 6 dùng tiếp:
  - State: `clock`, `shifts` (`null` khi chưa tải được), `shiftsError`, `windows`, `windowsError`, `canView`, `canCare`, `range` (`{ tuNgay, denNgay }`), `visible`, `visibleError`, `upcoming`, `upcomingError`, `holidays`, `holidaysUnknown`, `commandError`, `message`.
  - `loadVisible()`, `loadUpcoming()`, `loadWindows()`: mỗi hàm có mã lượt đọc riêng như `scheduleLoad`; kết quả của lượt cũ bị bỏ.
  - `command`: **một** `useSpaCommand` cho mọi lệnh mới; `locked = busy || uncertain`.
  - `runCommand({ fields, send, apply, success }) -> Promise<boolean>`: thành công thì gọi `apply(res.data)` để sửa `visible` và `upcoming` ngay, đặt `message`, rồi đọc lại cả hai.
  - `retryCommand() -> Promise<boolean>`: gửi lại lệnh đang chưa rõ kết quả, dùng cho `command-retry` và nút "Thử lại" trong hộp thoại lý do.
  - `resetAll()`: gọi `command.reset()`, tăng mọi mã lượt đọc, xóa dữ liệu và thông báo, đóng hộp thoại (Task 5 thêm: đóng khung).
  - `loadVisible`, `loadUpcoming` ở màn nhân viên (`!admin`) lọc `maNhanVien === auth.user.maNhanVien` trước khi gán vào state.
  - `upsertReg(reg)`, `removeReg(maDangKy)`: sửa cả `visible` và `upcoming`. Giữ `tenNhanVien`, `soPetDuocGan` cũ khi dữ liệu trả về thiếu hoặc là `null`. Danh sách nào không chứa ngày của ca đó thì bỏ ca khỏi danh sách ấy.
- `StaffShiftGrid`: props `mode` (`"week" | "month"`), `days`, `shifts`, `cells` (`{ [ngay]: { [maCa]: staffCell } }`), `regs`, `today`, `locked`, `sendingKey` (`"{ngay}-{maCa}"` hoặc `""`); emits `register(ngay, maCa)`, `withdraw(reg)`, `explain(reg)`, `open-day(ngay)`.
- `UpcomingShiftsCard`: props `regs`, `shifts`, `clock`, `failed` (`upcomingError` hoặc `shiftsError`); emit `retry`.
- Test id: `cell-{ngay}-{maCa}`, `staff-week-grid`, `staff-month-grid`, `calendar-view-month`, `nav-prev-period`, `nav-next-period` giữ nguyên; mới có `nav-today`, `next-shift`, `window-lines`, `command-retry`.

- [x] **Step 1: Viết test đỏ cho `StaffShiftGrid`**
  - Ô `REGISTER` là `<button>` có `aria-label` "Đăng ký ca sáng thứ Hai 04/01"; bấm phát `register` đúng một lần với `("2027-01-04", 1)`.
  - Ô `PENDING` phát `withdraw`; ô `REJECTED` chỉ phát `explain`, không bao giờ phát `register` (`AC13`); `PAST`, `CLOSED`, `HOLIDAY`, `OVERLAP`, `APPROVED` không phải nút.
  - `locked`: mọi nút bị khóa; ô của `sendingKey` ghi "Đang gửi".
  - Có `<th scope="col">` và `<th scope="row">`. Đầu cột ca ghi đủ "08:00–12:00". Tháng: ghi "Chọn ngày để xem tuần và đăng ký ca", mỗi ca có chữ "Đã chốt" hoặc "Chờ duyệt"; bấm ngày phát `open-day`.
- [x] **Step 2: Viết test đỏ cho workspace**, đặt giờ bằng `vi.setSystemTime("2026-12-28T03:00:00Z")`, một đợt đang mở 04/01–10/01. Mock thêm `catalogService.getStayAvailability` trả `{ success: true, data: [] }`.
  - `mở màn` và `AC13`: đúng hai lần E27, gồm `{ tuNgay: "2026-12-28", denNgay: "2027-03-27" }` và `{ tuNgay: "2027-01-04", denNgay: "2027-01-10" }`. Lật sang tuần sau, lật về, đăng ký một ca, xét **mọi** lần gọi E27: không lần nào có `maNhanVien`.
  - `AC13` với `ADMIN`: E27 trả ca của ba người. Lưới, `next-shift` và tuần mở đầu chỉ tính ca của `ADMIN`; ca chờ và ca đã chốt của người khác không hiện, không có nút rút. Lệnh đọc vẫn không có `maNhanVien`.
  - `AC18`: hai đợt đang mở 04/01–10/01 và 11/01–17/01, API ngày nghỉ trả cả tuần đầu là nghỉ, không có `CARE_UPDATE`: màn mở ở tuần 11/01. API đó lỗi thì mở ở tuần 04/01.
  - `AC5`: cùng hai đợt đó, không có ngày nghỉ: tuần 04/01 và tuần 11/01 đều có "+ Đăng ký"; đợt sắp mở thì không.
  - `AC10`: ngày nghỉ 05/01: có `CARE_UPDATE` thấy "+ Đăng ký trực", không có thấy "Nghỉ".
  - `thiếu quyền`: không có `SCHEDULE_REGISTER` thì ghi "Tài khoản chưa được cấp quyền xem lịch", gọi E27 0 lần.
  - `tháng`: bấm ngày 13/01 thì về dạng tuần 11/01–17/01.
  - `AC6`: bấm một ô gọi `registerShift` một lần với `ngay`, `maCa`, `requestId`; `role="status"` ghi "Đã đăng ký ca sáng thứ Hai 04/01, chờ duyệt".
  - `Review Focus 1`: `registerShift` thành công, E27 sau đó trả lỗi: ô ghi "Chờ duyệt", không còn "+ Đăng ký".
  - `Review Focus 3` và `AC11`: `registerShift` ném lỗi mạng: hiện "Chưa rõ kết quả" và `command-retry`, ô khác bị khóa; bấm Thử lại thì lần gọi thứ hai cùng `requestId` và cùng ô A. Test riêng: đăng ký, rút, đăng ký lại đúng ô đó thì `requestId` khác lần đầu.
  - `ca hiện tại`: 10:00 hôm nay, ca sáng hôm nay đã chốt thì `next-shift` ghi "Ca hiện tại"; ca ngày mai thì ghi "Ca tiếp theo".
  - `AC4`: lật tuần, `next-shift` không đổi; E27 sắp tới không được đọc lại.
  - `AC12` khi rút ca, `it.each` với `INVALID_TRANSITION` và `NOT_FOUND`: đọc lại cả hai E27, thông báo của máy chủ còn trong `role="alert"`, không có câu báo thành công.
  - `giờ ca lỗi`: `getBookingOptions` lỗi thì ghi "Chưa tải được giờ ca" và "Tải lại", không có chữ "08:00", không có "+ Đăng ký"; ca đang chờ hiện "Ca chưa rõ" và rút được. Tải lại thành công rồi lật sang tuần 04/01 thì có "+ Đăng ký".
  - `AC19`: ca chờ có `maCa: 9` không có trong danh sách giờ ca: có hàng "Ca đã ngừng", rút được; các ngày khác của hàng đó không có "+ Đăng ký".
  - `đang gửi`: khi `registerShift` chưa xong thì nút lật tuần, "Hôm nay" và tuần/tháng bị khóa.
  - `AC14`: lật hai lần, lần đầu về muộn thì không đè lên lần sau.
  - `lỗi đọc`: E27 của dải lỗi ở lần đầu thì có "Tải lại" và không có bảng; lỗi khi tải lại đúng dải thì bảng cũ còn, kèm lỗi; lỗi sau khi lật tuần thì không còn ca của tuần trước; E27 sắp tới lỗi thì bảng vẫn có và ghi "Chưa tải được ca tiếp theo"; đợt lỗi thì "Chưa tải được đợt đăng ký", không ghi "Hiện chưa mở".
  - `ngày nghỉ`: dải nằm trọn trong quá khứ thì không gọi `getStayAvailability`; dải chứa hôm nay thì `tuNgay` gửi đi là hôm nay; API lỗi thì ghi "Chưa kiểm tra được ngày nghỉ" và ô vẫn đăng ký được.
  - `rút ca`: đợt đã đóng, hoặc ca đã ngừng, thì hộp thoại có câu "Ca này hiện không mở đăng ký. Nếu rút, bạn chỉ có thể đăng ký lại khi ca được mở lại."; đợt còn mở thì không có. `AC2`: bấm "Quay lại", rồi thử lại với `Esc`: không gửi lệnh, focus về đúng ô.
  - `qua nửa đêm`: tiến giờ qua 17:00 UTC thì `loadUpcoming` đọc từ ngày mới, `getBookingOptions` và ngày nghỉ được đọc lại. `unmount` thì hết bộ hẹn giờ (`vi.getTimerCount()` là 0).
  - `AC17`: đổi `auth.user` thì lịch của người cũ biến mất ngay, kết quả đọc về muộn bị bỏ. Đổi khi `registerShift` đang gửi: kết quả về muộn không đổi ô, không hiện thông báo. Đổi khi chưa rõ kết quả: `command-retry` biến mất; người mới đăng ký thì `requestId` mới và đúng ô người mới bấm.
- [x] **Step 3: Chạy** `npx vitest run tests/components/StaffShiftGrid.spec.js tests/components/LiveScheduleWorkspace.spec.js`. Expected: FAIL vì chưa có component và các lần đọc mới.
- [x] **Step 4: Viết code.**
  - Bỏ hai ca mặc định viết sẵn trong code (Ca Sáng, Ca Chiều) ở nhánh nhân viên.
  - Câu cảnh báo khi rút hiện khi `staffCell` của ô đó, tính như chưa có đăng ký này, không ra `REGISTER` hay `DUTY`. Đang `shiftsError` thì không hiện câu này.
  - Thứ tự mở màn: đọc song song tên ca, đợt, E27 sắp tới; rồi ngày nghỉ từ `tuNgay` sớm nhất đến `denNgay` muộn nhất của các đợt đang mở (không có đợt thì bỏ qua); rồi `defaultStaffWeek`; rồi đọc dải đó. Một lần đọc lỗi không chặn các lần khác.
  - `clock` cập nhật mỗi phút bằng một bộ hẹn giờ trong workspace; bỏ bộ hẹn giờ riêng của `UpcomingShiftsCard`. Ngày đổi thì đọc lại cả hai dải, `getBookingOptions` và ngày nghỉ. Mã nhân viên, vai trò hoặc danh sách quyền đổi thì `resetAll()` rồi tải lại theo quyền mới.
  - Phần gửi `getStayAvailability` cắt vào khoảng hôm nay đến +90 ngày. Dải nằm trọn trong quá khứ thì không gọi. Phần nằm sau +90 ngày thì đặt `holidaysUnknown`. Lần đọc này không chặn bảng.
  - Lỗi của lệnh và lỗi của lần đọc giữ ở hai biến riêng, nên tải lại không xóa thông báo của máy chủ. Mọi lỗi chắc chắn của lệnh đều đọc lại cả hai dải.
  - `runCommand` bị khóa thì trả `false` ngay; khi `uncertain` chỉ `retryCommand` được gửi. Bỏ qua lỗi `COMMAND_SCOPE_CHANGED`.
  - Từ 900px trở xuống: mỗi ngày một hàng, mỗi ca một cột; trên ba ca thì xuống dòng trong ngày.
- [x] **Step 5: Sửa test cũ, giữ điều mỗi test bảo vệ**
  - `LiveScheduleWorkspace.spec.js`: `D20 D21`, `AC26`, `D22`, `D23` thêm mock ngày nghỉ và đặt giờ `2035-01-01T00:00:00Z`, vì đợt đã đóng thì màn mở ở tuần này, không nhảy tới năm 2035 như trước. Bấm thẳng ô thay cho chọn ô rồi bấm `cancel-shift-*`. Số lần gọi E27 là 2 khi mở, 4 sau một lệnh. Dải đọc của `D20 D21` thành một tuần. Mock lỗi `INVALID_TRANSITION` bỏ `status: 409`. Phần nhân viên của test "sorts shift windows" bỏ `window-tab-*`, giữ hai điều: không có nút của quản lý, không gửi `maNhanVien`.
  - `ScheduleRosterAndCalendar.spec.js`: "renders up to 3 upcoming" thành một ca gần nhất, vẫn bỏ ca đã qua và `PENDING`. `COR-W1-17` giữ phần hết ca và nửa đêm qua prop `clock`; phần dọn bộ hẹn giờ đã chuyển sang test workspace. "toggles between week and month" đổi "2 pet" thành "2 bé".
- [x] **Step 6: Chạy** `npm run test` và `npm run build`. Expected: PASS.
- [x] **Step 7: Commit** `feat: register shifts with one tap`

---

### Task 4: Hàng chờ, chi tiết ca và form mở đợt

Ba component mới, chưa gắn vào màn. Test bằng cách truyền props và xem sự kiện phát ra.

**Files:**
- Create: `src/components/schedule/ShiftApprovalQueue.vue`, `ShiftDetail.vue`, `ShiftWindowForm.vue`
- Test: `tests/components/ScheduleAdminPanels.spec.js` (mới)

**Interfaces:**
- Consumes: Task 2.
- Produces:
  - `ShiftApprovalQueue`: props `regs` (đã xếp), `rejected`, `shifts`, `uncovered`, `failed`, `locked`; emits `approve(reg)`, `reject(reg)`, `retry`. Test id `approve-{maDangKy}`, `reject-{maDangKy}`, `rejected-list`.
  - `ShiftDetail`: props `reg` (hoặc `null`), `shift`, `shifts`, `slot` (hoặc `null`), `coworkers` (`reg[]` đã chốt cùng ca, trừ người này), `canApprove`, `locked`; emits `approve(reg)`, `reject(reg)`, `cancel(reg)`, `transfer({ maDangKy, ngay, maCa, lyDo })`. Test id giữ: `cancel-shift-{id}`, `open-transfer-{id}`, `transfer-shift-form`, `transfer-reason`.
  - `ShiftWindowForm`: props `today`, `locked`; emit `submit({ tuNgay, denNgay, moAt, dongAt })` với `moAt`, `dongAt` đã có `:00+07:00`. Test id giữ: `shift-window-form`.

- [x] **Step 1: Viết test đỏ**
  - Hàng chờ: dòng của ca thiếu có "3 bé đã đặt, chưa ai được duyệt"; `failed` thì "Chưa tải được danh sách chờ duyệt" và "Tải lại"; "Đã từ chối (1)" nằm trong `<details>` đóng sẵn, không có nút thao tác, vẫn có khi `regs` rỗng.
  - `AC19`: ca `inactive` ghi "ca đã ngừng", có `reject-*`, không có `approve-*`; chi tiết ca đó có Từ chối và Hủy yêu cầu, không có Duyệt ca; danh sách ca đích của form chuyển không có ca này.
  - Không có `tenNhanVien` thì ghi "Nhân viên", không ghi mã.
  - Chi tiết `PENDING`: có Duyệt ca, Từ chối; "Hủy yêu cầu" nằm trong `<details>` đóng sẵn; không có chuyển ca.
  - Chi tiết `APPROVED`: có "Chuyển ca" và "Hủy ca này", không có Duyệt. `lyDoDieuChuyen` có thì hiện. `slot` là `null` thì không ghi số bé đã đặt.
  - `AC15`: form chuyển ca thiếu lý do, lý do toàn khoảng trắng, dài 1001 ký tự, hoặc đúng ngày và ca cũ thì nút khóa, submit không phát `transfer`. Đổi ca và có lý do thì phát đúng dữ liệu, `maCa` là số.
  - `reg` đổi thành ca khác thì form chuyển ca đóng và trống; `reg` cùng `maDangKy` được đọc lại thì chữ đang gõ còn.
  - `reg: null`: "Ca này không còn trong lịch."
  - Form mở đợt: `tuNgay` sau `denNgay`, hoặc `moAt` không trước `dongAt`, thì lỗi nằm dưới ô (`aria-describedby`) và không phát `submit`. Hợp lệ thì `moAt` là `"2026-12-28T08:00:00+07:00"`.
- [x] **Step 2: Chạy** `npx vitest run tests/components/ScheduleAdminPanels.spec.js`. Expected: FAIL vì chưa có component.
- [x] **Step 3: Viết code.** Form mở đợt giữ giá trị mặc định hiện có: thứ Hai tuần sau đến Chủ nhật, mở 08:00 hôm nay, đóng 18:00 sau 5 ngày. `locked` thì khóa mọi ô nhập và nút. Hộp thoại lý do do workspace mở, không nằm trong các component này.
- [x] **Step 4: Chạy lại lệnh ở Step 2.** Expected: PASS.
- [x] **Step 5: Commit** `feat: add shift approval panels`

---

### Task 5: Bảng quản lý, dải báo và khung bên

**Files:**
- Modify: `src/components/schedule/AdminRosterMatrix.vue` (viết lại), `LiveScheduleWorkspace.vue` (thay nhánh quản lý)
- Test: `tests/components/ScheduleRosterAndCalendar.spec.js`, `LiveScheduleWorkspace.spec.js`

**Interfaces:**
- Consumes: Task 2, 3, 4; `adminConfigService.getSlots({ tuNgay, denNgay })`.
- Produces:
  - `AdminRosterMatrix`: props `days`, `shifts`, `regs`, `slots` (`slot[] | null`), `closedToday`, `holidays`, `clock`, `narrow`, `selectedDay`; emits `open(reg)`, `update:selectedDay(ngay)`. Test id `roster-count-{ngay}-{maCa}`, `roster-shift-{maDangKy}`, `strip-{ngay}`.
  - Trong workspace: `canManage` (`auth.isAdmin` và có `SCHEDULE_APPROVE`), `pane` (`null | { kind: "queue" } | { kind: "detail", maDangKy } | { kind: "window" }`), `openPane(next)`, `closePane()`, `visibleSlots`, `upcomingSlots`, `narrow`. Tiêu đề khung có test id `pane-title`. Dải báo `alert-strip`, xem ca thiếu `show-uncovered`, đổi 7/14 ngày `roster-span-7`, `roster-span-14`, lọc ca `filter-shift-all` và `filter-shift-{maCa}` (nhóm nút, có `aria-pressed`), mở đợt `toggle-window-form`.

- [x] **Step 1: Viết test đỏ cho `AdminRosterMatrix`**
  - Hàng "Đã chốt": ca thiếu ghi "Sáng Thiếu", ca có 2 người ghi "Sáng 2"; `moNhanKhach: false` ghi "Không nhận khách".
  - Mỗi nhân viên một hàng theo `maNhanVien`; hai người trùng tên vẫn là hai hàng. Ca `REJECTED` không hiện. `roster-shift-11` có `aria-label` "Lan, ca sáng thứ Hai 28/12, chờ duyệt"; bấm phát `open` đúng ca. Dưới tên ghi "3 ca đã chốt".
  - Hàng "Đã chốt" chỉ ghi ca đã ngừng khi có người đã chốt ca đó.
  - `AC9`: `slots: null` thì không có chữ "Thiếu" và chữ "đủ".
  - `AC10`: ngày nghỉ ghi "Nghỉ" ở đầu cột và vẫn có người trực.
  - Không có đăng ký: vẫn có hàng "Đã chốt" và "Chưa có đăng ký trong khoảng này".
  - `narrow`: có 7 nút `strip-*` kể cả khi `days` có 14; bấm phát `update:selectedDay`; ca xếp dọc, ca thiếu ghi "3 bé đã đặt, chưa ai được duyệt".
- [x] **Step 2: Viết test đỏ cho workspace**, ADMIN đủ ba quyền, giờ như Task 3.
  - `mở màn`: E27 đọc `2026-12-28..2027-01-03` và `2026-12-28..2027-03-27`; `getSlots` đọc `2026-12-28..2027-01-03` và `2026-12-28..2027-01-27`. Máy tính: hàng chờ mở sẵn, focus không đổi. `narrow`: khung đóng.
  - `thiếu quyền`: thiếu `SCHEDULE_REGISTER` thì gọi E27 0 lần và có câu báo thiếu quyền; thiếu `SCHEDULE_APPROVE` thì có bảng, không có dải báo, hàng chờ, nút mở đợt.
  - `AC1`: mọi đợt đã đóng, dải báo và hàng chờ vẫn có ca chờ. `AC3`: ca chờ ngày 18/01 có trong hàng chờ khi bảng ở tuần này.
  - `dải báo`: 5 chờ, 2 thiếu ghi "5 yêu cầu chờ duyệt", "2 ca có khách nhưng chưa ai được duyệt" và "Xem và duyệt". Không có ca chờ thì "Không có yêu cầu chờ duyệt" xuất hiện đúng một lần, khung ghi "Chờ duyệt (0)", nút "Xem yêu cầu đã từ chối" tới được "Đã từ chối (N)"; không có cả ca từ chối thì không có nút. Lọc ca không đổi số.
  - `xem ca thiếu`: đang lọc ca chiều, ca thiếu là ca sáng, vẫn còn yêu cầu chờ: bấm "Xem ca thiếu" thì bộ lọc về "Mọi ca", `range` chứa ngày thiếu gần nhất và `selectedDay` là ngày đó.
  - `Review Focus 2`, cả hai chiều. E27 sắp tới lỗi: dải báo không ghi số nào, có "Chưa tải được danh sách chờ duyệt", bảng tuần vẫn ghi "Thiếu". E27 dải đang xem lỗi: không có bảng, dải báo và hàng chờ vẫn đúng.
  - `AC9`: không có `SYSTEM_CONFIG` thì không gọi `getSlots`; cả trường hợp này, khi `getSlots` bị reject và khi trả `success: false` đều có đúng một dòng "Chưa kiểm tra được tình trạng đặt khách"; hai trường hợp lỗi vẫn hiện đủ lịch.
  - `giờ ca lỗi`: có "Chưa tải được giờ ca", hàng chờ vẫn có ca, không có "Thiếu".
  - `7 sang 14 ngày`: thêm đúng một lần E27, dải `2026-12-28..2027-01-10`; không đọc lại E27 sắp tới.
  - `thu hẹp`: đang 14 ngày, `selectedDay` là ngày thứ 10, đổi sang `narrow`: `selectedDay` về ngày đầu, không đọc thêm E27; bấm kế tiếp thì dải mới dài 7 ngày, bắt đầu sau đúng 7 ngày.
  - `khung`: người dùng bấm mở thì focus vào `pane-title`; `Esc` đóng và focus về nút đã bấm.
  - `Review Focus 5`: gõ lý do chuyển ca, đổi `matchMedia` và phát `change`: `transfer-reason` còn chữ.
  - `AC17`: đổi tài khoản thì khung và hộp thoại đóng, hàng chờ trống.
- [x] **Step 3: Chạy** `npx vitest run tests/components/ScheduleRosterAndCalendar.spec.js tests/components/LiveScheduleWorkspace.spec.js`. Expected: FAIL.
- [x] **Step 4: Viết code.**
  - E27 và E34d của cùng một dải đọc bằng `Promise.all` và gán cùng lúc, để không so khách mới với người làm cũ. E34d đổi lỗi thành `null` trước khi vào `Promise.all`: `getSlots(...).then(readSlots, () => null)`. `shiftsError` thì coi như cả hai dải khách là `null`.
  - Dải báo chỉ dùng `upcoming` và `upcomingSlots`; bảng chỉ dùng `visible` và `visibleSlots`. Lỗi của cặp này không xóa kết luận của cặp kia.
  - Không có `SYSTEM_CONFIG`: vẫn lấy ca hôm nay không nhận khách từ `getBookingOptions` như code hiện tại (`closedToday`).
  - `narrow` theo `window.matchMedia?.("(max-width: 900px)")`; không có (jsdom) thì coi là máy tính; gỡ listener khi unmount. Khi hẹp thì cắt `range` còn 7 ngày đầu, không đọc lại; `selectedDay` nằm ngoài thì về ngày đầu. Dải 7 ngày dùng khoảng cách tối đa 3px.
  - Khung là `<aside>` trên 900px, `Dialog position="bottom"` từ 900px. Kiểu khung chốt lúc mở và giữ tới khi đóng. `<aside>` còn mở khi cửa sổ thu nhỏ thì phủ kín màn bằng CSS.
  - Không có `SCHEDULE_APPROVE`: chỉ xem bảng; không có dải báo, hàng chờ, nút mở đợt.
  - `locked` thì `openPane`, `closePane`, lật tuần, "Hôm nay", 7/14 ngày và "Xem ca thiếu" không làm gì, các nút tương ứng bị khóa.
  - Bảng cuộn ngang trong khung riêng, cột tên `sticky left-0` có nền đặc.
  - Chi tiết tìm ca theo `maDangKy` trong `visible` và `upcoming`. Lật tuần thì đóng khung chi tiết; hàng chờ vẫn mở.
  - Xóa tab đợt, ô lọc theo mã nhân viên, bảng ca × ngày cũ, khung "Inspector" cũ.
- [x] **Step 5: Sửa test cũ**
  - `ScheduleRosterAndCalendar.spec.js`: `D24`–`D26` và test 14 ngày đặt giờ `2035-01-01T00:00:00Z`, thêm `SCHEDULE_REGISTER`, và mock trả kết quả theo `tuNgay`/`denNgay` được gọi thay cho thứ tự gọi, vì nay có hai dải đọc song song. `D24` tính lại số lần gọi `getSlots` (hai dải) và giữ việc bỏ kết quả về muộn. `D25`: "no grant", "error", "incomplete" ra dòng "Chưa kiểm tra được tình trạng đặt khách"; "empty" nay là chưa có khách, không có dòng đó. `D26` giữ nguyên ý. `COR-W1-13` và test giữ ca đóng chuyển sang props và nhãn mới, vẫn đúng một lần `getBookingOptions`. Phần duyệt của test 14 ngày để lại cho Task 6.
  - `LiveScheduleWorkspace.spec.js`: thêm mock `adminConfigService.getSlots`.
- [x] **Step 6: Chạy lại lệnh ở Step 3.** Expected: chỉ còn các test duyệt, từ chối, hủy, chuyển, mở đợt của quản lý bị đỏ. Test khác đỏ thì dừng lại tìm nguyên nhân. Chưa commit, làm tiếp Task 6.

---

### Task 6: Lệnh của quản lý

**Files:**
- Modify: `src/components/schedule/LiveScheduleWorkspace.vue`
- Test: `tests/components/LiveScheduleWorkspace.spec.js`, `ScheduleRosterAndCalendar.spec.js`

**Interfaces:**
- Consumes: `runCommand`, `upsertReg`, `removeReg` (Task 3); sự kiện của Task 4; `pane` (Task 5).
- Produces: `confirmTarget` (`null | { kind: "reject" | "cancel" | "withdraw", reg }`), dùng chung một `ConfirmReasonDialog` cho cả hai vai trò.

- [x] **Step 1: Viết test đỏ**, dùng `Dialog` thật cho test `Esc`.
  - `duyệt lần lượt`: 3 ca chờ, duyệt ca đầu: `decideShiftRegistration` nhận `{ maDangKy, quyetDinh: "APPROVE", requestId }`, không có `lyDo` khác `undefined`; `role="status"` ghi "Đã duyệt ca sáng 28/12 của Lan"; focus ở `approve-` của ca kế tiếp. Hết ca thì focus vào `pane-title`.
  - `Review Focus 1`: duyệt xong mà đọc lại lỗi: ca đã rời hàng chờ, bảng ghi đã chốt.
  - `AC1`: mọi đợt đã đóng, bấm Duyệt: `decideShiftRegistration` đúng 1 lần, ca rời hàng chờ và vẫn còn tên "Lan" trên bảng.
  - `AC8`: duyệt ca đang thiếu thì dải báo và bảng hết "Thiếu", không có chữ "đủ".
  - `AC2`: mở hộp thoại từ chối và hủy rồi bấm "Quay lại" hoặc `Esc`: 0 lệnh. `AC15`: từ chối khi lý do trống, toàn khoảng trắng, hoặc 1001 ký tự thì 0 lệnh. Hộp thoại từ chối có "Nếu từ chối, nhân viên không thể đăng ký lại ca này."
  - `từ chối`: nhập "  Đủ người  ": `decideShiftRegistration` nhận `{ maDangKy, quyetDinh: "REJECT", lyDo: "Đủ người", requestId }`; ca rời hàng chờ và nằm trong "Đã từ chối (1)".
  - `hủy người duy nhất`: ca đang có khách và không còn ai khác thì hộp thoại có "Ca này đã có khách và chỉ có một người được duyệt."; còn người khác hoặc `slots` là `null` thì không có câu đó. Máy chủ trả `CAPACITY_EXCEEDED`: ca còn nguyên, có thông báo.
  - `chuyển ca`: gửi đúng `{ maDangKy, ngay, maCa, lyDo }`; xong thì khung đóng, ca cũ mất và ca mới hiện dù đọc lại lỗi; ca cũ có "2 bé" thì ca mới không ghi số bé tới khi E27 đọc lại được. Trả `INVALID_TRANSITION`: ca cũ còn nguyên, chữ trong form còn.
  - `AC12` khi duyệt. `INVALID_TRANSITION`: thông báo của máy chủ nằm trong khung, cả hai dải được đọc lại, vẫn bấm Từ chối được. `NOT_FOUND` (nhân viên vừa rút): ca biến khỏi hàng chờ sau khi đọc lại, thông báo còn, không có câu "Đã duyệt".
  - `chưa rõ kết quả`: khóa các lệnh khác; Thử lại dùng cùng `requestId` (AC11).
  - `đang gửi`: khi lệnh duyệt chưa xong, thử cả `<aside>` và `Dialog`: `Esc`, nút đóng, bấm ca khác, lật tuần, 14 ngày, "Mở đợt đăng ký" đều không đổi khung hay dải ngày.
  - `Review Focus 4`: đang mở hộp thoại lý do trên khung, `Esc` chỉ đóng hộp thoại. Thử cả `<aside>` và `Dialog`.
  - `mở đợt`: `createShiftWindow` nhận giờ có `+07:00`; xong thì khung đóng, `windows` được đọc lại, dòng báo đợt có đợt mới.
- [x] **Step 2: Chạy** `npx vitest run tests/components/LiveScheduleWorkspace.spec.js`. Expected: FAIL vì chưa nối lệnh.
- [x] **Step 3: Viết code.**
  - Chọn ca nhận focus **trước** khi gửi, focus sau khi đọc lại xong và `nextTick`.
  - Hủy dùng `removeReg(reg.maDangKy)`, không đọc `res.data`. Chuyển ca: máy chủ giữ nguyên `maDangKy`, nên gọi `removeReg` rồi `upsertReg({ ...res.data, tenNhanVien: tên cũ })` để không mang theo số bé của ca cũ. Duyệt, từ chối dùng `upsertReg(res.data)`.
  - Lỗi của lệnh chỉ hiện một chỗ: trong hộp thoại khi `uncertain`, trong khung khi khung mở, còn lại ở đầu màn. `command-retry` nằm cạnh lỗi. Lỗi chắc chắn thì đóng hộp thoại lý do.
  - Khung: `closable` và `close-on-escape` của `Dialog`, cùng phím `Esc` và nút đóng của `<aside>`, tắt khi `locked` hoặc `confirmTarget` khác `null`. PrimeVue cho mọi `Dialog` đang mở cùng nghe `Esc`, nên phải tắt ở khung bên dưới.
  - Xóa hai ca mặc định viết sẵn, các `useSpaCommand` cũ, các biến và hàm không còn ai gọi.
- [x] **Step 4: Sửa test cũ.** Test "allows ADMIN to open shift window (E54), approve (E29), and transfer (E55)": mở ca bằng `roster-shift-*`; đổi ca đích sang ca khác, vì chọn đúng ca cũ nay bị khóa. Test 14 ngày: `roster-approve-21` thành mở `roster-shift-21` rồi bấm Duyệt ca. `AC2` ở Task 1 giữ nguyên ý, đi qua khung chi tiết.
- [x] **Step 5: Chạy** `npx vitest run tests/components/LiveScheduleWorkspace.spec.js tests/components/ScheduleRosterAndCalendar.spec.js tests/components/ScheduleAdminPanels.spec.js` và `git grep -n "window.prompt" -- src/components/schedule`. Expected: test PASS, `git grep` không ra dòng nào.
- [x] **Step 6: Commit** Task 5 và 6 `feat: manage shifts from one roster table`

---

### Task 7: Kiểm tra toàn bộ

**Files:** cập nhật trạng thái trong spec và đánh dấu plan này.

- [x] **Step 1:** Trong `frontend/`: `npm run test` và `npm run build`. Expected: tất cả thành công.
- [x] **Step 2 (AC16):** chạy app với dữ liệu test ở 360×800, 768×1024, 1280×800. Ở mỗi cỡ: mở đợt, đăng ký, rút, đăng ký lại, duyệt, chuyển, hủy. Expected: `document.documentElement.scrollWidth <= clientWidth`, vùng bấm từ 44px, console không có lỗi. Ở 1280 mở khung phải: bảng cuộn được tới cột cuối, cột tên đứng yên. Ở 360 thử thêm một tên nhân viên dài và một ca tên dài.
- [x] **Step 3 (AC16):** chỉ dùng bàn phím: nhân viên đăng ký và rút một ca; quản lý mở hàng chờ, duyệt hai ca, từ chối một ca, `Esc`. Expected: luôn thấy focus và focus về đúng chỗ.
- [x] **Step 4:** ghi thời gian E27 trong 90 ngày và `getStayAvailability`. Lần nào trên 2 giây thì báo Tuấn, chưa tự tối ưu.
- [x] **Step 5:** báo kết quả từng AC1–AC19; việc nào chưa chạy thì ghi rõ. Commit tài liệu khi Tuấn đồng ý.

## Kết quả kiểm tra ngày 27/12/2026

- `npm run test` đạt 1.146/1.146 test trong 83 file. `npm run build` thành công.
- AC1–AC15 và AC17–AC19 đạt trong Vitest. Các test nằm ở `workSchedule.spec.js`, `StaffShiftGrid.spec.js`, `LiveScheduleWorkspace.spec.js`, `ScheduleAdminPanels.spec.js` và `ScheduleRosterAndCalendar.spec.js`.
- AC16 đạt trong Chrome ở 360×800, 768×1024 và 1280×800. Dùng AppLayout và hai view thật với tài khoản, router và phản hồi API giả lập cục bộ, tắt thông báo booking trong môi trường kiểm tra. Đã mở đợt, đăng ký, rút, đăng ký lại, duyệt hai yêu cầu, từ chối, chuyển và hủy. Kiểm tra bàn phím, Esc, trả focus, vùng bấm 44px, tên dài, cuộn ngang trong bảng và cột tên cố định. Không có lỗi console hoặc tràn ngang trang.
- Review độc lập toàn bộ thay đổi frontend từ `68ceaec` tới `ef5955d` phát hiện hai lỗi. Đã tái hiện và sửa việc ngày đang chọn bị ghi đè khi lật tuần nhanh và thông báo rỗng khi đợt hoặc hàng chờ chưa tải xong. Đã bổ sung test Esc ở chi tiết ca cho cả hai kiểu khung.

### Task 7 bước 4 · Đo API ngày 27/12/2026

PetSpa.Api bản Release tại `5383e85` chạy trên Kestrel qua HTTP localhost với PostgreSQL 17 cục bộ trong môi trường Testing. Database tạm có 180 đăng ký của một nhân viên, 180 khung giờ và 90 đợt. Dải 90 ngày từ 27/12/2026 đến hết 26/03/2027. Dải 7 ngày kết thúc ngày 02/01/2027.

Đo tuần tự từ lúc gửi GET đến khi nhận đủ nội dung HTTP, không tính thời gian đăng nhập và tạo dữ liệu. Mỗi trường hợp có một lượt đầu và 10 lượt lặp, dùng chung tiến trình máy chủ. Cả 44 lượt trả HTTP 200 và đủ số ngày. Không lượt nào vượt 2 giây.

| API | Dữ liệu trả về | Lượt đầu (ms) | Trung vị 10 lượt sau (ms) | Chậm nhất trong 10 lượt sau (ms) |
|---|---|---:|---:|---:|
| E27 quản lý | 180 đăng ký, 90 ngày | 224,45 | 17,32 | 20,62 |
| E27 nhân viên | 180 đăng ký, 90 ngày | 42,68 | 17,48 | 21,24 |
| `getStayAvailability` | 90 ngày | 221,10 | 29,11 | 34,11 |
| `getStayAvailability` | 7 ngày | 22,22 | 18,18 | 21,96 |

Kết quả chỉ đại diện cho dữ liệu test cục bộ trên một máy. Chưa đo với Neon, nhiều nhân viên hoặc nhiều người dùng đồng thời.
