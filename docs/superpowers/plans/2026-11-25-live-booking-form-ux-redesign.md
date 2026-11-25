# Live Booking Form UX Redesign Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Thay form đặt lịch live hiện tại (hai bộ điều khiển song song, chọn ngày kiểu đoán mù) bằng: Slot Picker 1 lần bấm, chip ngày trả Hotel, Combo + nhiều dịch vụ lẻ, tự kiểm tra sức chứa, và gợi ý thú cưng theo SĐT tại quầy.

**Architecture:** Chỉ sửa frontend. Tách phần ngày/ca ra composable `useBookingSlots` và 2 component con (`BookingSlotPicker`, `HotelCheckoutPicker`). Tách phần tra khách tại quầy ra `CounterCustomerStep`. `LiveSpaBookingForm.vue` chỉ còn giữ state đơn, ghép payload và gửi lệnh. API (`E02`, `E03`, `E04`, `E05`, `E06`, `E64`) giữ nguyên.

**Tech Stack:** Vue 3 `<script setup>`, Tailwind, Vitest + `@vue/test-utils` (jsdom).

**Spec:** `docs/superpowers/specs/2026-11-25-live-booking-form-ux-redesign-design.md` (đã duyệt 2026-11-25)

## Global Constraints

- Không đổi Backend, DTO, schema hay `docs/design/api-contract.md`. Không thêm dependency mới.
- Không còn `<select>` cho Dịch vụ, Combo, Phòng, Ca (chỉ `loaiPet` của pet mới được giữ `<select>`).
- Thẻ chọn dùng `<button type="button" :aria-pressed>`, `min-h-[44px]`, focus `focus-visible:outline-2 focus-visible:outline-teal-600`.
- Trạng thái chọn: viền `#c2410c` + nền `#fff7ed` (`border-orange-700 bg-orange-50`). Không dùng `border-slate-900`/`ring-slate-900`.
- Không dùng emoji. Trạng thái luôn có nhãn chữ, không chỉ dựa vào màu. `tabular-nums` cho mọi ngày, giờ, số tiền, cân nặng.
- Ngày theo `Asia/Ho_Chi_Minh` qua `localDate()`/`addDays()`/`nights()`/`dateLabel()` trong `frontend/src/utils/dates.js`. Không tự viết lại.
- Giá Hotel giữ nguyên giá/đêm × số đêm (`estimatePet` trong `utils/pricing.js`). **Không** cài phụ thu trả muộn hay gửi trong ngày của D20 trong plan này (thuộc Pha 2). Chip ngày trả (Task 3) chỉ hiển thị số đêm.
- Quyết định D-UX1..4 (spec §7): gợi ý pet **chỉ khi `internalMode`**; **không có ca trả**; cân nặng chỉ gửi trong `canNangKhaiBao`, không gọi `E07`.
- Văn bản cố định: `Đã có trong Combo`, `Nghỉ nhận khách`, `Chọn ngày khác…`, `Giờ trả cụ thể: nhân viên sẽ liên hệ xác nhận.`, `Khách mới — nhập họ tên và email`, `Nhập cân nặng để xem giá`.
- Lệnh kiểm tra: `npm --prefix frontend test` và `npm --prefix frontend run build`.

## Review Focus

1. **Nhập SĐT nhanh rồi đổi sang số khác**: kết quả `E06` của số cũ về muộn không được điền tên/pet của khách cũ (Task 6, test `ignores late lookup for a previous phone`).
2. **Đổi ngày nhận sau khi đã chọn ngày trả**: ngày trả phải luôn > ngày nhận và không rơi vào ngày nghỉ (Task 3, test `moves checkout when intake passes it`).
3. **Kết quả `E03` về sau khi người dùng đã đổi input**: không được bật trạng thái "đủ chỗ" cho input cũ (Task 4, test `discards stale auto-check result`).
4. **Pet gợi ý nhưng chưa nhập cân nặng**: phải chặn gửi và chỉ đúng ô cân nặng, không gửi `canNangKhaiBao: null` (Task 6, test `blocks submit until suggested pet weight entered`).
5. **Một ngày trong 7 ngày tải `E64` lỗi**: chỉ hàng đó báo lỗi + `Thử lại`, các ngày khác vẫn chọn được (Task 1, test `isolates a failed day`).

---

### Task 1: Composable `useBookingSlots` (tải trước 7 ngày E64)

**Files:**
- Create: `frontend/src/composables/useBookingSlots.js`
- Test: `frontend/tests/unit/useBookingSlots.spec.js`

**Interfaces:**
- Consumes: `catalogService.getBookingOptions({ ngay })` (`@/services/api/catalogService`) → `{ success, data: { ngay, ca: Shift[] } }`, với `Shift = { maCa, maKhungGio, tenCa, gioBatDau, gioKetThuc, moNhanKhach }`.
- Produces:
  - `useBookingSlots({ days = 7, maxDays = 90 } = {})` → `{ rows: Ref<DayRow[]>, loadInitial(): Promise<void>, addDay(ngay: string): Promise<DayRow>, retry(ngay: string): Promise<void>, rowFor(ngay): DayRow|undefined, today: string, lastDay: string }`
  - `DayRow = { ngay: string, label: string, status: 'loading'|'ready'|'error', shifts: Shift[], open: boolean, error?: string }`. `open` là `true` khi có ≥ 1 ca `isBookable`.
  - `isBookable(shift, ngay, now = new Date()): boolean`: chuyển logic `bookable()` hiện có sang đây (so sánh `gioKetThuc` dạng `HH:mm:ss` với giờ VN).
  - `relativeLabel(ngay, today): string` → `"Hôm nay dd/MM"` / `"Ngày mai dd/MM"` / `"T2..T7 dd/MM"` / `"CN dd/MM"` (chốt 1 định dạng duy nhất, không chèn thứ vào Hôm nay/Ngày mai).
  - `firstOpenCheckout(rows: DayRow[], intakeDate: string): string | null`: hàm thuần trả về `row.ngay` đầu tiên có `row.ngay > intakeDate && row.open === true`, hoặc `null` nếu không có.

- [ ] **Step 1: Viết test lỗi** trong `useBookingSlots.spec.js` (system time `2035-01-01T01:00:00Z`, mock `getBookingOptions`):
  - `loads 7 days in parallel`: `loadInitial()` gọi mock 7 lần với `ngay` từ `2035-01-01` đến `2035-01-07`; `rows.value.length === 7`; `rows.value[0].label === "Hôm nay 01/01"`, `rows.value[1].label === "Ngày mai 02/01"`.
  - `marks a day closed when no bookable shift`: ngày có mọi ca `moNhanKhach: false` thì `open === false`.
  - `isolates a failed day`: mock reject riêng ngày `2035-01-03` → hàng đó `status === 'error'`, các hàng khác `ready`; gọi `retry("2035-01-03")` thì hàng đó thành `ready`.
  - `ignores stale response when a day is retried`: lần tải đầu cho `2035-01-02` treo, gọi `retry("2035-01-02")` trả về kết quả mới trước, sau đó lần cũ mới resolve → hàng giữ nguyên kết quả mới (thay thế cho test `ignores late options for the previous day` cũ của `LiveSpaBookingForm.spec.js`).
  - `addDay appends a far date once`: `addDay("2035-02-10")` thêm 1 hàng; gọi lại lần nữa không thêm trùng; `addDay` ngày > `lastDay` hoặc < `today` thì reject với `message` chứa `"90 ngày"`.
  - `isBookable respects end time`: chuyển test `disables a shift at its exact end…` từ `LiveSpaBookingForm.spec.js:83` sang thành test thuần cho `isBookable`.
  - `firstOpenCheckout skips closed days and returns null when none open`: ngày kế tiếp mở → trả về ngày đó; ngày kế tiếp `open: false` → nhảy sang ngày mở kế tiếp; mọi ngày sau `intakeDate` đều đóng hoặc `intakeDate` là ngày cuối → trả về `null`.
- [ ] **Step 2:** `npm --prefix frontend test -- useBookingSlots` → FAIL (module không tồn tại).
- [ ] **Step 3:** Viết composable. Gọi song song bằng `Promise.allSettled`; mỗi hàng tự cập nhật status. Khi một ngày được tải lại thì bỏ qua kết quả của lần tải trước đó cho chính ngày ấy (đếm sequence theo từng `ngay`).
- [ ] **Step 4:** Chạy lại → PASS.
- [ ] **Step 5:** Commit `feat(booking): add useBookingSlots composable for 7-day E64 preload`.

---

### Task 2: `BookingSlotPicker.vue` (1 lần bấm chọn ngày + ca)

**Files:**
- Create: `frontend/src/components/booking/BookingSlotPicker.vue`
- Test: `frontend/tests/components/BookingSlotPicker.spec.js`

**Interfaces:**
- Consumes: `DayRow[]`, `isBookable` (Task 1).
- Produces: props `rows: DayRow[]`, `modelValue: { ngay: string, maCa: number } | null`, `today`, `lastDay`, `disabled: boolean`; emits `update:modelValue`, `add-day(ngay)`, `retry(ngay)`.
  - Test IDs: `slot-{ngay}-{maCa}`, `slot-other-day` (link), `date` (input ngày khác), `slot-retry-{ngay}`.

- [ ] **Step 1: Viết test lỗi:**
  - `renders shift chips per day and selects date+shift in one click`: bấm `slot-2035-01-02-1` → emit `update:modelValue` `[{ ngay: "2035-01-02", maCa: 1 }]`; chip đó có `aria-pressed="true"` khi `modelValue` khớp.
  - `collapses closed days`: hàng `open:false` hiển thị `Nghỉ nhận khách` và không có nút `slot-…`.
  - `disables non-bookable chip with a text reason`: ca `moNhanKhach:false` → `disabled` + text `đóng`; ca đã qua giờ hôm nay → `hết giờ`.
  - `other day input emits add-day`: bấm `slot-other-day` → xuất hiện `[data-testid="date"]` với `min="2035-01-01"`, `max="2035-04-01"`; `setValue("2035-02-10")` → emit `add-day` `["2035-02-10"]`.
  - `loading row keeps fixed height`: hàng `status:'loading'` có class `min-h-[52px]` và `aria-busy="true"`.
  - `error row offers retry`: bấm `slot-retry-2035-01-03` → emit `retry`.
  - `marks first open day without preselecting`: hôm nay hết ca, ngày mai mở → hàng ngày mai có `data-first-open="true"`, không có chip nào `aria-pressed="true"`, và không emit `update:modelValue` khi mount.
- [ ] **Step 2:** `npm --prefix frontend test -- BookingSlotPicker` → FAIL.
- [ ] **Step 3:** Viết component theo bố cục ở spec §4.2 Bước 2. Mỗi hàng là `role="group"` với `aria-label` = `weekdayLabel(ngay)`.
- [ ] **Step 4:** → PASS.
- [ ] **Step 5:** Commit `feat(booking): add one-tap BookingSlotPicker`.

---

### Task 3: `HotelCheckoutPicker.vue` (chip ngày trả kèm số đêm)

**Files:**
- Create: `frontend/src/components/booking/HotelCheckoutPicker.vue`
- Test: `frontend/tests/components/HotelCheckoutPicker.spec.js`

**Interfaces:**
- Consumes: `DayRow[]`, `addDay`, `firstOpenCheckout` (Task 1), `nights()`, `addDays()` từ `utils/dates.js`.
- Produces: props `rows: DayRow[]`, `intakeDate: string`, `modelValue: string` (ngày trả), `lastDay`; emits `update:modelValue`, `add-day(ngay)`, `adjusted(newDate)`.
  - Test IDs: `checkout-{ngay}`, `checkout-other-day`, `checkout-date`.

- [ ] **Step 1: Viết test lỗi:**
  - `lists days after intake with night counts`: `intakeDate="2035-01-02"` → chip `checkout-2035-01-03` có text `1 đêm`, `checkout-2035-01-05` có `3 đêm`; không có chip cho `2035-01-02` hay ngày trước đó.
  - `disables closed checkout days`: hàng `open:false` → chip `disabled` + text `nghỉ`.
  - `shows pickup note`: luôn có text `Giờ trả cụ thể: nhân viên sẽ liên hệ xác nhận.`
  - `moves checkout when intake passes it`: `modelValue="2035-01-03"`, đổi prop `intakeDate` sang `"2035-01-04"` → emit `update:modelValue` với `firstOpenCheckout(rows,"2035-01-04")` và emit `adjusted`; `role="status"` chứa `Đã dời ngày trả sang`.
  - `other day for checkout`: `checkout-date` có `min = addDays(intakeDate,1)`; chọn ngày chưa có trong `rows` → emit `add-day`.
- [ ] **Step 2:** `npm --prefix frontend test -- HotelCheckoutPicker` → FAIL.
- [ ] **Step 3:** Viết component. Logic dời ngày đặt trong `watch(() => props.intakeDate)`.
- [ ] **Step 4:** `npm --prefix frontend test -- HotelCheckoutPicker` → PASS.
- [ ] **Step 5:** Commit `feat(booking): add HotelCheckoutPicker with night-count chips`.

---

### Task 4: Ghép Slot Picker vào form + tự kiểm tra sức chứa `E03`

**Files:**
- Modify: `frontend/src/components/booking/LiveSpaBookingForm.vue` (bỏ khối dòng 127–205 gồm input ngày, `<select>` ca, Shift Cards, nút kiểm tra; bỏ `loadOptions`/`bookable`/`shifts`; gọi `loadInitial()` trong `onMounted()`; sửa `demand()`, `check()`, `submit()`)
- Modify: `frontend/tests/components/LiveSpaBookingForm.spec.js` (viết lại helper `fill()` dùng `slot-2035-01-01-1`; bỏ test `disables a shift at its exact end…` và `ignores late options for the previous day` vì đã chuyển sang `useBookingSlots.spec.js` ở Task 1)
- Modify: `frontend/tests/components/LiveHotelComboBooking.spec.js` (đổi phần chọn ngày/ca sang `slot-…`/`checkout-…` và fake timers cho debounce; phần thẻ dịch vụ/phòng để Task 5)

**Interfaces:**
- Consumes: Task 1–3 (`useBookingSlots`, `firstOpenCheckout`, `BookingSlotPicker`, `HotelCheckoutPicker`).
- Produces: state trong form gồm `slot: Ref<{ngay, maCa}|null>` thay cho `date` + `selectedMaCa`; `checkoutDate: Ref<string>`; `selectedShift = computed(() => rowFor(slot.ngay)?.shifts.find(...))`. `availabilityState: 'idle'|'checking'|'ok'|'blocked'|'error'` thay cho cặp `availability`/`checking`.

- [ ] **Step 1: Sửa và thêm test trong `LiveSpaBookingForm.spec.js` và `LiveHotelComboBooking.spec.js`:**
  - Sửa `uses real day-specific slots…`: chọn bằng `slot-2035-01-02-1` (không còn `date`/`shift`/`availability` trước khi submit); sau `vi.advanceTimersByTime(250)` thì `callOperation` được gọi với `maKhungGio: 899`, `ngayTra: "2035-01-02"`. Bật fake timers cho cả `setTimeout`: `vi.useFakeTimers({ toFake: ["Date","setTimeout","clearTimeout"] })`.
  - Xóa 2 test lỗi thời khỏi `LiveSpaBookingForm.spec.js`: `disables a shift at its exact end…` (đã chuyển sang `isBookable` ở Task 1) và `ignores late options for the previous day` (dùng `[data-testid="date"]` gốc đã bị xóa; logic chống race theo từng ngày đã được kiểm thử trong `useBookingSlots.spec.js` ở Task 1).
  - `auto-checks once after debounce`: đổi cân nặng 3 lần liền trong 250ms → `callOperation` chỉ được gọi 1 lần.
  - `discards stale auto-check result`: lần check đầu treo; đổi cân nặng; lần check thứ 2 trả `coTheDat:true`; sau đó lần đầu trả `coTheDat:false` → UI vẫn hiển thị trạng thái đủ chỗ (`data-testid="capacity-summary"` chứa `Còn`).
  - `submit waits for pending check instead of erroring`: ngay khi input hợp lệ đổi (trong cửa sổ debounce 250ms hoặc khi đang gọi `E03`), `availabilityState` chuyển `'checking'` ngay lập tức và nút submit bị `disabled`; submit khi đang `checking` không hiện lỗi `Kiểm tra lại chỗ`.
  - `blocks submit when minutes exceed`: E03 trả `{ coTheDat:true, phutConLai: 30 }`, dịch vụ `thoiLuongPhut: 60` → có text `cần 60 phút, ca chỉ còn 30 phút`, nút submit `disabled`.
  - `shows real room names and VN dates`: E03 trả `phong:[{maLoaiPhong:2, ngay:"2035-01-02", suatConLai:0}]` → text chứa `VIP · Đêm 02/01: Hết phòng`, không chứa `Phòng #2`.
  - Giữ các test idempotency/`TEMPORARY_FAILURE`/`CAPACITY_EXCEEDED`. Với `CAPACITY_EXCEEDED`, đổi assertion thành: gọi `retry`/tải lại `E64` cho `slot.ngay` và giữ nguyên lựa chọn nếu ca vẫn mở.
- [ ] **Step 2:** `npm --prefix frontend test -- LiveSpaBookingForm` → FAIL.
- [ ] **Step 3:** Sửa form:
  - Gọi `loadInitial()` trong `onMounted()` song song với `catalogService.catalog()`.
  - `scheduleCheck()` debounce 250ms, `watch` cùng nguồn với watcher `inputSequence` hiện có. Chỉ chạy khi `canCheck` (spec §4.2: có ca mở, mọi pet có cân nặng > 0 và có dịch vụ/combo/phòng, `!hasHotel || checkoutDate > slot.ngay`). Ngay khi `scheduleCheck()` được kích hoạt với `canCheck === true`, gán `availabilityState.value = 'checking'` lập tức để khóa nút submit trong cả cửa sổ debounce 250ms lẫn thời gian chờ `E03`; nếu `!canCheck` thì đặt `availabilityState.value = 'idle'`.
  - Nút phụ `Cập nhật lại` giữ `data-testid="availability"` và gọi thẳng `check()`.
  - `submit()`: nếu `availabilityState === 'ok'` thì gửi như cũ; nếu khác thì hiện lỗi từ `demand()`/trạng thái. Không còn câu `Kiểm tra lại chỗ trước khi gửi.` khi đang `checking`.
  - Thêm hàm `roomName(maLoaiPhong)` tra từ `catalog.rooms` (fallback `Loại phòng {id}`). Ngày hiển thị qua `dateLabel()`.
  - Hiện `HotelCheckoutPicker` khi `hasHotel && slot`. Mặc định `checkoutDate = firstOpenCheckout(rows, slot.ngay)` khi lần đầu có Hotel.
- [ ] **Step 4:** Chạy `npm --prefix frontend test -- LiveSpaBookingForm LiveHotelComboBooking` → PASS. `LiveHotelComboBooking.spec.js` sẽ hỏng vì dùng `select`; trong task này chỉ sửa phần chọn ngày/ca của nó sang `slot-…`/`checkout-…`, phần phòng để Task 5.
- [ ] **Step 5:** Commit `feat(booking): wire slot picker and debounced availability into live form`.

---

### Task 5: Combo + nhiều dịch vụ lẻ + Room Cards (bỏ mọi `<select>` dịch vụ)

**Files:**
- Modify: `frontend/src/components/booking/LiveSpaBookingForm.vue` (khối dịch vụ/combo dòng 35–118; `newPet`, `toggleComboCard`, `toggleServiceCard`, `petDurationMinutes`, `petAmount`, `demand()`)
- Modify: `frontend/src/utils/pricing.js` (bắt buộc cập nhật `estimatePet` để hỗ trợ `serviceIds[]` + Combo cộng nhiều dịch vụ lẻ, giữ tương thích ngược cho `serviceId` đơn lẻ của `MockBookingForm.vue`)
- Modify: `frontend/tests/components/LiveHotelComboBooking.spec.js`

**Interfaces:**
- Produces:
  - Pet state `{ comboId: number|"", serviceIds: number[], roomId: number|"" }` (bỏ `serviceId`). Payload `dichVu = [combo?, ...serviceIds]` theo đúng thứ tự ở spec §4.3.
  - `estimatePet(pet, date, catalog)` trong `frontend/src/utils/pricing.js`:
    - Tương thích ngược: lấy `rawIds = Array.isArray(pet.serviceIds) ? pet.serviceIds : (pet.serviceId ? [pet.serviceId] : [])`, map sang `selectedServices` từ `catalog.services`.
    - Validate: khi `hasSpa`, nếu `!combo && !selectedServices.length` hoặc có mục `isActive === false` → throw `"Chọn dịch vụ đang hoạt động."`; nếu `!combo && selectedServices.some(s => s.loaiDichVu === "SPA_ADVANCED")` → throw `"Cắt tỉa phải chọn trong combo có tắm."`.
    - Công thức tính giá: `spa = hasSpa ? (combo ? spaPrice(combo, weight, bands) : 0) + selectedServices.reduce((sum, s) => sum + spaPrice(s, weight, bands), 0) : 0`; `hotel` giữ nguyên `room.giaTheoNgay * nights(date, pet.checkout)`.
    - Nhãn hiển thị: `label = [hasSpa ? [combo?.tenCombo, ...selectedServices.map(s => s.tenDichVu)].filter(Boolean).join(" + ") : "", hasHotel ? `${room.tenPhong} · ${nights(date, pet.checkout)} đêm` : ""].filter(Boolean).join(" + ")`.
  - Test IDs: `combo-card-{id}`, `service-card-{id}`, `room-card-none`, `room-card-{id}`, `covered-by-combo-tag`.

- [ ] **Step 1: Viết test lỗi (`LiveHotelComboBooking.spec.js`):**
  - `combo plus outside service`: catalog có combo `3` với `thanhPhan:[{maDichVu:8}]` và service `9 "Vệ sinh tai"`. Chọn `combo-card-3` rồi `service-card-9` → `service-card-8` có `disabled` + `Đã có trong Combo`. Payload E03 có `dichVu: [{maCombo:3, maKhungGio:701}, {maDichVu:9, maKhungGio:701}]`; tổng tạm tính cộng cả giá combo 3 lẫn giá dịch vụ 9.
  - `choosing combo drops covered services`: chọn `service-card-8` trước rồi mới chọn combo 3 → `serviceIds` không còn 8 (payload không có `maDichVu: 8`).
  - `multi-select services`: chọn 8 và 9 → payload có 2 mục `maDichVu`; bấm lại 8 thì bỏ chọn; tổng tạm tính bằng tổng giá 2 dịch vụ.
  - `room cards`: `room-card-none` mặc định `aria-pressed="true"`; bấm `room-card-2` → `maLoaiPhong: 2` và hiện `HotelCheckoutPicker`.
  - `price placeholder before weight`: chưa nhập cân nặng → thẻ hiển thị `Nhập cân nặng để xem giá`.
  - Không còn phần tử `select[data-testid="service"]`, `[data-testid="combo"]`, `[data-testid="room"]`, `[data-testid="shift"]` (assert `exists() === false`).
  - Kiểm thử tương thích ngược `estimatePet` với `serviceId` đơn lẻ (đảm bảo `MockBookingForm` và test pricing hiện có không vỡ).
- [ ] **Step 2:** `npm --prefix frontend test -- LiveHotelComboBooking` → FAIL.
- [ ] **Step 3:** Cài đặt `pricing.js` và `LiveSpaBookingForm.vue`. Bỏ khối `<!-- Accessible select controls -->`. `isCoveredByCombo` giữ nguyên. Thời lượng Spa = thời lượng combo + tổng thời lượng các `serviceIds`. Bỏ lỗi `Chỉ chọn dịch vụ Spa lẻ hoặc Combo` trong `demand()`.
- [ ] **Step 4:** `npm --prefix frontend test -- LiveHotelComboBooking LiveSpaBookingForm ServiceCardPrice` → PASS.
- [ ] **Step 5:** Commit `feat(booking): allow combo plus extra services and room cards`.

---

### Task 6: `CounterCustomerStep.vue`: gợi ý thú cưng theo SĐT (chỉ `internalMode`)

**Files:**
- Create: `frontend/src/components/booking/CounterCustomerStep.vue`
- Modify: `frontend/src/components/booking/LiveSpaBookingForm.vue` (bỏ prop `preselectedCustomer`, `preselectedPets`; thêm prop `initialPhone` và `canLookup` mặc định `true`; thứ tự bước theo `internalMode`; `demand()` cho pet cũ)
- Modify: `frontend/src/components/booking/LiveBookingWorkspace.vue` (dời `<CustomerLookupPanel>` **ra ngoài** `<Dialog :visible="createOpen">` sang trang workspace chính để tra cứu & sửa hồ sơ `E07`, tránh trùng 2 ô nhập SĐT trong popup; trong `<Dialog>` chỉ giữ `<LiveSpaBookingForm :internal-mode="true" :initial-phone="initialPhone" :can-lookup="auth.can('CUSTOMER_LOOKUP')" @created="counterCreated" />`; `applyCustomer({ soDienThoai })` set `initialPhone` và mở `createOpen = true`)
- Modify: `frontend/src/components/booking/CustomerLookupPanel.vue` (`selectCustomer` emit `{ soDienThoai: customer.soDienThoai }`)
- Create: `frontend/tests/components/LiveCustomerPetSuggestion.spec.js`
- Modify: `frontend/tests/components/LiveHotelComboBooking.spec.js` (cập nhật test `dispatches to createInternalBooking (E05) when internalMode is true` đang truyền `preselectedCustomer` sang dùng `initialPhone`/mock `bookingService.lookupCustomer` qua `CounterCustomerStep`)
- Modify: `frontend/tests/components/LiveBookingWorkspace.spec.js` (nếu cần bổ sung kiểm tra `CustomerLookupPanel` nằm ngoài dialog và mở dialog với `initialPhone`)

**Interfaces:**
- Consumes: `bookingService.lookupCustomer({ soDienThoai })` (`@/services/api/bookingService`) → `{ success, data: Customer[] }`, với `Customer = { maKhachHang, hoTen, soDienThoai, email, thuCung: Pet[] }`.
- Produces: `CounterCustomerStep` props `modelValue: { soDienThoai, hoTen, email, maKhachHang?: number }`, `selectedPetIds: number[]`, `disabled`, `canLookup: boolean` (default `true`; khi `false` thì không gọi `E06` để tránh lỗi 403 với nhân viên thiếu quyền `CUSTOMER_LOOKUP`); emits `update:modelValue`, `toggle-pet(pet: Pet)`, `add-new-pet()`, `customer-changed()` (khi SĐT đổi hoặc chọn khách khác). Test IDs: `phone`, `name`, `email`, `pet-suggestion-{maThuCung}`, `pick-customer-{maKhachHang}`, `new-pet`.
  - Form: `addSuggestedPet(pet)` tạo mục `{ maThuCung, tenThuCung, loaiPet, lastWeight: pet.canNang, canNangKhaiBao: null, … }` — nếu `pets` hiện chỉ có đúng 1 pet trống ban đầu (chưa có `maThuCung`, tên rỗng, chưa nhập cân nặng, chưa chọn dịch vụ/combo/phòng) thì **thay thế** pet trống đó thay vì nối thêm; `removePetsOf(maThuCung[])`.

- [ ] **Step 1: Viết test lỗi** (mount form với `internalMode: true`, fake timers):
  - `does not look up before 10 digits`: nhập `091234567` → `lookupCustomer` không được gọi; nhập đủ `0912345678`, chờ 300ms → gọi đúng 1 lần.
  - `ignores late lookup for a previous phone`: lookup của số A treo, đổi sang số B và nhận kết quả B; sau đó A mới trả về → `name` có giá trị là tên khách B.
  - `one customer fills contact and shows pet chips`: hiện `pet-suggestion-11` với text `Milo · Chó`; `name`/`email` được điền sẵn.
  - `suggested pet is read-only with empty weight`: bấm chip → thay thế pet trống ban đầu, có text `Milo · Chó · Hồ sơ đã lưu`, không có input `pet-name` cho mục này; `weight` rỗng với placeholder `Lần trước: 4.2 kg`.
  - `blocks submit until suggested pet weight entered`: chọn dịch vụ + slot nhưng chưa nhập cân → không gọi `callOperation`/`createInternalBooking`; ô `weight` có `aria-invalid="true"`.
  - `existing pet payload`: sau khi nhập cân `5`, payload E05 có `maKhachHang: 7`, `thuCung[0]` có `maThuCung: 11`, `canNangKhaiBao: 5`, và `not.toHaveProperty("tenThuCung")`, `not.toHaveProperty("loaiPet")`.
  - `multiple customers require a choice`: E06 trả 2 khách → chưa có `pet-suggestion-*`; bấm `pick-customer-8` → hiện pet của khách 8.
  - `no customer shows new-customer hint`: text `Khách mới — nhập họ tên và email`; `maKhachHang` không có trong payload.
  - `changing phone removes previous owner pets`: đổi SĐT → các mục có `maThuCung` của khách cũ bị xóa; nếu không còn pet nào thì còn 1 mục pet trống.
  - `lookup error falls back to new customer`: E06 reject → hiện lỗi inline, các ô vẫn nhập được.
  - `public mode never calls lookup`: `internalMode: false`, nhập SĐT 10 số → `lookupCustomer` không được gọi.
  - Cập nhật `LiveHotelComboBooking.spec.js`: mock `bookingService.lookupCustomer`, bỏ prop `preselectedCustomer` đã xóa trong test `internalMode`.
- [ ] **Step 2:** `npm --prefix frontend test -- LiveCustomerPetSuggestion LiveHotelComboBooking` → FAIL.
- [ ] **Step 3:** Cài đặt.
  - Debounce 300ms, chống race bằng `lookupSequence`. Nếu `!canLookup` thì bỏ qua gọi `E06`.
  - Bỏ chip của pet đã chọn dịch vụ thì hỏi `window.confirm("Bỏ {ten} khỏi đơn?")`.
  - Ở `internalMode`, vẽ `CounterCustomerStep` trên cùng và ẩn fieldset liên hệ cũ. Ở trang khách, đưa fieldset liên hệ xuống cuối (Bước 3).
  - Trong `LiveBookingWorkspace.vue`, đưa `<CustomerLookupPanel @select="applyCustomer" />` ra ngoài `<Dialog :visible="createOpen">` (trên trang workspace chính); khi `applyCustomer({ soDienThoai })` chạy thì set `initialPhone.value = soDienThoai` và `createOpen.value = true`; khi đóng dialog hoặc tạo đơn xong thì reset `initialPhone.value = ""`.
  - `demand()`: pet có `maThuCung` thì không gửi `tenThuCung`/`loaiPet`. `maKhachHang` lấy từ `modelValue` của bước 0, không lấy từ `preselectedCustomer` nữa.
- [ ] **Step 4:** `npm --prefix frontend test -- LiveCustomerPetSuggestion LiveBookingWorkspace LiveHotelComboBooking` → PASS.
- [ ] **Step 5:** Commit `feat(booking): suggest saved pets by phone at the counter`.

---

### Task 7: Bố cục dialog, validate inline liên hệ, dọn style, kiểm thử toàn bộ

**Files:**
- Modify: `frontend/src/components/booking/LiveSpaBookingForm.vue` (grid gốc `lg:grid-cols-[1fr_340px]` → khi `internalMode` thì dùng `grid-cols-1`, aside bỏ `sticky`; validate onBlur cho Bước 3 trang khách)
- Modify: `frontend/src/components/booking/CounterCustomerStep.vue` (áp dụng cùng quy tắc validate onBlur cho `phone`/`email` ở Bước 0 tại quầy)
- Test: `frontend/tests/components/LiveSpaBookingForm.spec.js`, `frontend/tests/components/LiveHotelComboBooking.spec.js`

- [ ] **Step 1: Viết test lỗi:**
  - `internal mode is single column`: form gốc không có class `lg:grid-cols-[1fr_340px]`; aside không có `sticky`.
  - `inline contact validation on blur`: `phone` = `09123` rồi `blur` → `aria-invalid="true"` và `aria-describedby` trỏ tới phần tử có text `10 chữ số`; `email` sai → text `Email chưa đúng định dạng`.
  - `preserves input after failed submit`: E04 trả `VALIDATION_FAILED` → `name`, `phone`, `weight` giữ nguyên giá trị và `errorSummary` được focus (`document.activeElement` có `role="alert"`).
  - `disallows deprecated slate-900 border and ring classes`: `wrapper.html()` không chứa `border-slate-900` hay `ring-slate-900`.
- [ ] **Step 2:** `npm --prefix frontend test -- LiveSpaBookingForm LiveHotelComboBooking` → FAIL.
- [ ] **Step 3:** Cài đặt. Thêm `touched` + `fieldErrors` cục bộ, không thêm thư viện validate. Thay class màu theo Global Constraints.
- [ ] **Step 4: Kiểm thử toàn bộ:**
  - `npm --prefix frontend test` → 0 failed.
  - `npm --prefix frontend run build` → không lỗi.
  - `grep -n "<select" frontend/src/components/booking/LiveSpaBookingForm.vue` → chỉ còn đúng 1 dòng (`loaiPet` của pet mới).
- [ ] **Step 5: Kiểm thử tay với Backend thật** (`VITE_USE_MOCK_API=false`) theo spec §6.2:
  - `/booking`: chọn ngày + ca bằng 1 lần bấm; đơn Hotel chọn ngày trả bằng 1 chip.
  - `/staff/bookings` → Tạo đơn tại quầy: SĐT khách seed có 2 pet → chọn 1, nhập cân mới → tạo đơn thành công; `E06` vẫn trả cân nặng cũ.
  - Nếu không chạy được Backend: ghi rõ bước này chưa chạy và lý do vào handoff.
- [ ] **Step 6:** Commit `feat(booking): dialog-safe layout and inline contact validation`. Sửa dòng `**Trạng thái:**` của spec thành `Đã duyệt — đã triển khai` trong cùng commit.

---

## Thứ tự & phụ thuộc

Task 1 → (2, 3 làm song song được) → 4 → 5 → 6 → 7. Task 4–7 cùng sửa `LiveSpaBookingForm.vue` nên **phải làm tuần tự**.
