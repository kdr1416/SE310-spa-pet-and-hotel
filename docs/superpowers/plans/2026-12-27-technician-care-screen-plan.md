# Màn việc spa của kỹ thuật viên Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Kỹ thuật viên mở màn là thấy bé nào cần làm, bấm một lần trên thẻ là bắt đầu, và luôn biết vì sao chưa báo xong được.

**Architecture:** Luật "việc hôm nay" nằm trong một file hàm thuần, `utils/careTasks.js`. Các mảnh giao diện mới làm và test riêng trước (Task 1–4), rồi thay màn cũ một lần ở Task 5. `LiveSpaCareTasks.vue` vẫn là nơi duy nhất gọi API. Backend, store và `useSpaCommand` không đổi.

**Tech Stack:** Vue 3, Pinia, PrimeVue 4 (`Dialog`), Tailwind 3, lucide-vue-next, Vitest + jsdom.

**Spec:** [2026-12-27-technician-care-screen-design.md](../specs/2026-12-27-technician-care-screen-design.md). Đọc spec trước. Kế hoạch này chỉ ghi file, tên hàm và test. Hình mẫu nằm tại docs/plans/2026-12-27-ba-man-hinh-preview.html trong thư mục chính.

## Global Constraints

- Tuấn cho phép bắt đầu từ ee2a153, không chờ đơn tại quầy. Dùng worktree riêng feat/technician-care-screen.
- Trước Task 1, chạy `git diff ee2a153 HEAD -- frontend/src/components/care frontend/src/stores/workspace.js frontend/src/composables/useSpaCommand.js backend/src/PetSpa.Api/Services/Care`. Có thay đổi thì so lại với spec rồi mới viết code.
- Không sửa backend, API, database, quyền, store, `useSpaCommand.js`, `utils/bookingRules.js`, `MockStaffCareTasksView.vue`. Không thêm dependency.
- Mọi câu chữ trên màn lấy đúng từ spec mục 6 và 7.
- Không hiện mã theo dõi, giá, số điện thoại đầy đủ, mã nội bộ. Không tạo `<h1>`.
- Nút và ô tích cao từ 44px, chữ tương phản từ 4.5:1, chuyển động 150–250ms và tắt khi `prefers-reduced-motion`.
- Mọi lệnh chạy trong thư mục `frontend/`.
- Vitest của dự án mặc định chạy môi trường `node`. Mọi file test mới có dựng component hoặc dùng `canvas` phải mở đầu bằng `// @vitest-environment jsdom`.
- Bước commit chỉ chạy khi Tuấn đồng ý. Stage đúng từng file, không dùng `git add -A`, không thêm dòng ghi công AI.
- "Test cũ" là test đang có. Chỉ sửa test cũ ở chỗ được nêu tên. Test cũ khác bị đỏ thì dừng lại tìm nguyên nhân, không sửa kỳ vọng cho xanh.

## Review Focus

Năm tình huống spec không nói rõ nhưng dễ gặp. Mỗi dòng đã có test ở task ghi trong ngoặc.

1. Màn mở qua nửa đêm: bé Hotel có buổi hôm sau phải tự chuyển sang việc hôm nay, không cần tải lại trang (Task 5).
2. Chọn ảnh lớn A rồi chọn ngay ảnh B: ảnh A thu nhỏ xong sau không được đè lên B (Task 2).
3. Bé ở Hotel chỉ thuê phòng, không có dịch vụ: tới ngày trả phải hiện ở việc hôm nay và báo xong được (Task 1).
4. Đang lọc "Ca sáng" mà bé cuối cùng của ca đó làm xong: phải còn nút "Cả ngày" để thoát bộ lọc (Task 5).
5. Bị 403 khi bấm nút trên thẻ mà chưa mở chi tiết: bé đó vẫn phải biến mất (Task 5).

## Các file sẽ đụng tới

| File trong `frontend/` | Việc | Task |
| --- | --- | --- |
| `src/utils/careTasks.js` (mới) | Luật: buổi, nhóm, trễ, bước, lý do chưa báo xong được | 1 |
| `src/components/booking/LiveSpaBookingForm.vue` | Lấy `CARE_TASKS` từ file chung | 1 |
| `src/utils/shrinkImage.js` (mới) | Thu nhỏ ảnh trên 5 MB | 2 |
| `src/components/care/CarePhotoField.vue` (mới) | Ô chọn ảnh | 2 |
| `src/components/care/CarePetActions.vue` (mới) | Bước, nút, form tạm dừng, form báo xong, Thử lại | 3 |
| `src/components/care/CarePetDetail.vue` (mới) | Thông tin đầy đủ, nhật ký, đón sớm | 4 |
| `src/components/care/CarePetCard.vue`, `CareBoard.vue`, `LiveSpaCareTasks.vue` | Viết lại | 5 |
| `src/router/index.js` | Title "Việc spa hôm nay" | 5 |
| `src/assets/main.css`, `src/assets/booking.css`, `src/layouts/AppLayout.vue` | Cam đậm | 6 |

Kế hoạch [hồ sơ khách](2026-12-27-customer-profile-by-phone-plan.md) Task 8 cũng sửa `router/index.js` và `AppLayout.vue`. Làm hai kế hoạch lần lượt, không song song.

---

### Task 1: Luật "việc hôm nay"

**Hàm thuần** là hàm chỉ nhận dữ liệu rồi trả kết quả, không gọi API, không đọc đồng hồ. Vì vậy `today` luôn được truyền vào, và test chọn được ngày bất kỳ.

**Files:**
- Create: `src/utils/careTasks.js`
- Modify: `src/components/booking/LiveSpaBookingForm.vue:335` (bỏ hằng `CARE_TASKS`, import từ file mới)
- Test: `tests/unit/careTasks.spec.js`

**Interfaces:**
- Consumes: `localDate`, `shortDate` từ `@/utils/dates`.
- Produces (`pet` là một dòng của E38, `today` dạng `"2026-12-27"`):
  - `CARE_TASKS`: object `{ UONG_THUOC, AN_RIENG, DAO_CHOI, THEO_DOI_SAT }` chuyển nguyên từ form đặt lịch.
  - `CARE_GROUPS`: `[["IN_PROGRESS", "Đang làm"], ["PAUSED", "Tạm dừng"], ["WAITING", "Chờ làm"], ["STAYING", "Đang lưu trú"], ["READY", "Chờ bàn giao"]]`, vừa là thứ tự nhóm vừa là chữ hiển thị.
  - `careTaskLabels(pet) → string[]`: tên các việc trong `pet.chamSocRieng.viec`.
  - `petSessions(pet) → Array<{ ngay, tenCa, dichVu[] }>`: bỏ dịch vụ `HUY`, sắp theo ngày rồi theo ca.
  - `nextSession(pet) → session | null`
  - `careGroup(pet, today) → "IN_PROGRESS" | "PAUSED" | "WAITING" | "STAYING" | "READY"`
  - `lateSince(pet, today) → "YYYY-MM-DD" | null`
  - `deadlineOf(pet) → ISO string | null`
  - `careSteps(pet, today) → Array<{ key, kind: "comp" | "extra", svc, comp, name, done, date, locked }>`, `key` giữ dạng cũ `comp:{maDichVuTrongDon}:{maThanhPhan}` và `extra:{maDichVuTrongDon}`. `locked` là buổi của ngày sau.
  - `blockReason(pet, today) → { code: "HOTEL" | "SESSION" | "STEPS", text } | null`
  - `pauseReason(pet) → string`, `healthNote(pet) → string`

**Quy tắc cho dữ liệu thiếu (mình tự chọn):** thiếu `ngay` thì coi là việc hôm nay, thiếu `ngayTraHotel` thì coi như đã tới ngày trả. Thà hiện thừa còn hơn giấu mất bé, và máy chủ vẫn là nơi chặn cuối.

- [x] **Step 1: Viết test đỏ**

```js
import { expect, it } from "vitest";
import { blockReason, careGroup, careSteps, deadlineOf, lateSince, nextSession, pauseReason, petSessions } from "@/utils/careTasks";

const line = (id, ngay, more = {}) => ({ maDichVuTrongDon: id, tenDichVu: "Tắm & sấy", trangThai: "CHO_THUC_HIEN", ngay, tenCa: "Ca sáng", laPhatSinh: false, thanhPhan: [], ...more });
const spa = (more = {}) => ({ maChiTietDon: 1, trangThai: "WAITING", maLoaiPhong: null, dichVu: [line(1, "2026-12-27")], nhatKy: [], ...more });
const bong = (more = {}) => ({ ...spa(), maLoaiPhong: 2, ngayTraHotel: "2026-12-30", dichVu: [line(11, "2026-12-29")], ...more });

it("AC2 bé Hotel chỉ là việc hôm nay khi có buổi hoặc tới ngày trả", () => {
  expect(careGroup(bong(), "2026-12-27")).toBe("STAYING");
  expect(careGroup(bong(), "2026-12-29")).toBe("WAITING");
  expect(careGroup(bong({ trangThai: "PAUSED" }), "2026-12-27")).toBe("PAUSED");
  const done = bong({ trangThai: "IN_PROGRESS", dichVu: [line(11, "2026-12-29", { trangThai: "HOAN_TAT" })] });
  expect(careGroup(done, "2026-12-29")).toBe("STAYING");
  expect(careGroup(done, "2026-12-30")).toBe("IN_PROGRESS");
  expect(careGroup(bong({ trangThai: "READY" }), "2026-12-27")).toBe("READY");
});
it("bé Hotel chỉ thuê phòng: tới ngày trả thì hiện và báo xong được", () => {
  const room = bong({ trangThai: "IN_PROGRESS", dichVu: [] });
  expect(careGroup(room, "2026-12-29")).toBe("STAYING");
  expect(careGroup(room, "2026-12-30")).toBe("IN_PROGRESS");
  expect(blockReason(room, "2026-12-30")).toBeNull();
});
it("AC3 ghi trễ theo buổi tới, hết buổi thì theo ngày trả hoặc buổi cuối", () => {
  expect(careGroup(spa(), "2026-12-28")).toBe("WAITING");
  expect(lateSince(spa(), "2026-12-28")).toBe("2026-12-27");
  expect(lateSince(spa(), "2026-12-27")).toBeNull();
  expect(lateSince(bong({ dichVu: [] }), "2026-12-31")).toBe("2026-12-30");
  expect(lateSince(spa({ trangThai: "IN_PROGRESS", dichVu: [line(1, "2026-12-27", { trangThai: "HOAN_TAT" })] }), "2026-12-28")).toBe("2026-12-27");
});
it("đồng hồ chỉ hiện khi buổi tới đúng là ca đầu của đơn", () => {
  const mocCuoiCa = "2026-12-27T05:00:00Z"; // 12:00 ngày 27/12 giờ Việt Nam
  expect(deadlineOf(spa({ tenCa: "Ca sáng", mocCuoiCa }))).toBe(mocCuoiCa);
  expect(deadlineOf(bong({ tenCa: "Ca sáng", mocCuoiCa }))).toBeNull();
  expect(deadlineOf(spa({ tenCa: "Ca chiều", mocCuoiCa }))).toBeNull();
  expect(deadlineOf(spa({ tenCa: "Ca sáng", mocCuoiCa: "hỏng" }))).toBeNull();
});
it("gom buổi, bỏ dịch vụ đã hủy, ca sáng đứng trước ca chiều dù khác hoa thường", () => {
  const pet = spa({ dichVu: [line(1, "2026-12-27", { tenCa: "Ca Chiều" }), line(2, "2026-12-27", { tenCa: "Ca Sáng" }), line(3, "2026-12-26", { trangThai: "HUY" })] });
  expect(petSessions(pet).map(s => s.tenCa)).toEqual(["Ca Sáng", "Ca Chiều"]);
  expect(nextSession(pet).tenCa).toBe("Ca Sáng");
});
it("AC5 đếm bước combo theo từng phần, không theo dòng combo", () => {
  const part = (id, trangThai) => ({ maThanhPhan: id, tenDichVu: "Bước " + id, trangThai });
  const combo = (a, b) => spa({ trangThai: "IN_PROGRESS", dichVu: [line(5, "2026-12-27", { maCombo: 9, thanhPhan: [part(1, a), part(2, b)] })] });
  expect(blockReason(combo("HOAN_TAT", "CHO_THUC_HIEN"), "2026-12-27")).toEqual({ code: "STEPS", text: "Còn 1 bước chưa tích." });
  expect(blockReason(combo("HOAN_TAT", "HOAN_TAT"), "2026-12-27")).toBeNull();
  expect(careSteps(combo("HOAN_TAT", "CHO_THUC_HIEN"), "2026-12-27").map(s => [s.key, s.done])).toEqual([["comp:5:1", true], ["comp:5:2", false]]);
});
it("dịch vụ lẻ chỉ thành bước khi ở Hotel hoặc có hai buổi, dịch vụ phát sinh luôn là bước", () => {
  expect(careSteps(spa(), "2026-12-27")).toEqual([]);
  expect(careSteps(spa({ dichVu: [line(1, "2026-12-27", { laPhatSinh: true })] }), "2026-12-27")[0].key).toBe("extra:1");
  const two = spa({ trangThai: "IN_PROGRESS", dichVu: [line(1, "2026-12-27", { trangThai: "HOAN_TAT" }), line(2, "2026-12-29")] });
  expect(careSteps(two, "2026-12-27").map(s => s.locked)).toEqual([false, true]);
  expect(blockReason(two, "2026-12-27")).toEqual({ code: "SESSION", text: "Còn buổi Tắm & sấy ngày 29/12." });
});
it("AC6 bé Hotel chưa tới ngày trả: lý do Hotel đứng trước, thiếu ngày trả thì không chặn", () => {
  expect(blockReason(bong({ trangThai: "IN_PROGRESS" }), "2026-12-27")).toEqual({ code: "HOTEL", text: "Trả phòng 30/12." });
  expect(blockReason(bong({ trangThai: "IN_PROGRESS", ngayTraHotel: undefined, dichVu: [] }), "2026-12-27")).toBeNull();
});
it("AC4 lấy lý do của lần dừng mới nhất", () => {
  const log = (id, loaiNhatKy, ghiChu) => ({ maNhatKy: id, loaiNhatKy, ghiChu });
  expect(pauseReason(spa({ nhatKy: [log(1, "CARE_PAUSE", "Cũ"), log(2, "CARE_PAUSE", "Lông rối nặng"), log(3, "CARE", "Khác")] }))).toBe("Lông rối nặng");
  expect(pauseReason({ dichVu: undefined, nhatKy: undefined })).toBe("");
});
```

- [x] **Step 2: Chạy để thấy đỏ**

Run: `npx vitest run tests/unit/careTasks.spec.js`
Expected: FAIL, không tìm thấy `@/utils/careTasks`.

- [x] **Step 3: Viết `src/utils/careTasks.js`**

- Thứ tự ca: sáng, chiều, tối (so tên viết thường), tên lạ xếp cuối. API không gửi giờ của từng buổi nên phải dựa vào tên.
- Dịch vụ xong khi mọi `thanhPhan` là `HOAN_TAT` hoặc `HUY`. Không có `thanhPhan` thì xét `trangThai` của dòng.
- `deadlineOf` cần khớp cả `tenCa` lẫn ngày (`localDate(new Date(mocCuoiCa))`) với buổi tới. Kiểm tra `Date.parse` trước, vì `localDate` ném lỗi khi ngày hỏng.
- `healthNote` chuyển nguyên từ `CarePetCard.vue`.

- [x] **Step 4: Đổi `LiveSpaBookingForm.vue`** sang `import { CARE_TASKS } from "@/utils/careTasks"` và xóa hằng ở dòng 335.

- [x] **Step 5: Chạy lại**

Run: `npx vitest run tests/unit/careTasks.spec.js tests/components/LiveSpaBookingForm.spec.js`
Expected: PASS. Nếu test của form đặt lịch mang tên khác thì tìm bằng `git grep -l LiveSpaBookingForm -- tests`.

- [x] **Step 6: Commit** `feat(care): add today-work rules`

---

### Task 2: Chọn ảnh và thu nhỏ ảnh lớn

`createImageBitmap` đọc file ảnh thành các điểm ảnh, `canvas` vẽ lại ở kích thước nhỏ hơn, `toBlob` xuất ra JPEG. Cả ba có sẵn trong trình duyệt nhưng không có trong jsdom, nên test phải giả lập.

**Files:**
- Create: `src/utils/shrinkImage.js`, `src/components/care/CarePhotoField.vue`
- Test: `tests/unit/shrinkImage.spec.js`, `tests/components/CarePhotoField.spec.js`

**Interfaces:**
- Consumes: `validateImage(file)` từ `@/utils/bookingRules`.
- Produces:
  - `shrinkImage(file: File) → Promise<File>`. Không bao giờ ném lỗi: thu nhỏ hỏng thì trả lại file gốc.
  - `CarePhotoField`: props `{ modelValue: File | null, label: String, inputTestid: String, disabled: Boolean }`, emits `update:modelValue(File | null)`, `update:busy(Boolean)`. Lỗi hiện ngay dưới ô với `role="alert"`.

- [x] **Step 1: Viết test đỏ cho `shrinkImage`**

Giả lập: `vi.stubGlobal("createImageBitmap", …)` trả `{ width: 4000, height: 3000, close() {} }`, `HTMLCanvasElement.prototype.getContext` trả `{ fillRect() {}, drawImage() {} }`, `toBlob` gọi lại với `Blob` JPEG 1 MB. File 8 MB tạo bằng `new File([new Uint8Array(8 * 1024 * 1024)], "IMG_1.JPG", { type: "image/jpeg" })`.

```js
it("AC14 ảnh 8 MB thành JPEG dưới 5 MB, cạnh dài tối đa 2560", async () => {
  const out = await shrinkImage(big);
  expect(out).toBeInstanceOf(File);
  expect(out.type).toBe("image/jpeg");
  expect(out.size).toBeLessThanOrEqual(5 * 1024 * 1024);
  expect([canvas.width, canvas.height]).toEqual([2560, 1920]);
});
it("giữ nguyên file từ 5 MB trở xuống và file không phải ảnh", async () => {
  expect(await shrinkImage(small)).toBe(small);
  expect(await shrinkImage(bigText)).toBe(bigText);
  expect(createImageBitmap).not.toHaveBeenCalled();
});
it("thiếu createImageBitmap, giải mã lỗi hoặc toBlob trả null thì trả file gốc", async () => {
  // ba lần gọi, mỗi lần một kiểu hỏng
  expect(await shrinkImage(big)).toBe(big);
});
```

- [x] **Step 2: Viết test đỏ cho `CarePhotoField`** (mock `@/utils/shrinkImage`)

```js
it("đang thu nhỏ thì báo busy, xong thì trả ảnh và xóa giá trị ô file", …)
// emitted("update:busy") là [[true], [false]], emitted("update:modelValue").at(-1)[0] là file, input.element.value là ""
it("file sai loại: bỏ ảnh cũ và báo lỗi tại ô", …)
// emitted("update:modelValue").at(-1)[0] là null, [role="alert"] có "Ảnh phải là JPEG/PNG/WebP, tối đa 5MB."
it("ảnh A thu nhỏ xong sau ảnh B thì không đè B", …)
// giữ promise của A, chọn B, trả B trước rồi trả A: lần emit file cuối cùng là B
it("gỡ khỏi trang khi đang thu nhỏ thì không emit thêm ảnh", …)
```

- [x] **Step 3: Chạy để thấy đỏ**

Run: `npx vitest run tests/unit/shrinkImage.spec.js tests/components/CarePhotoField.spec.js`
Expected: FAIL vì chưa có hai file.

- [x] **Step 4: Viết `shrinkImage.js`**: chỉ xử lý JPEG/PNG/WebP trên 5 MB. Gọi `createImageBitmap(file, { imageOrientation: "from-image" })` để ảnh dọc không bị xoay. Tô nền trắng trước khi vẽ vì JPEG không có nền trong suốt. Xuất chất lượng 0.85, vẫn quá 5 MB thì thử thêm một lần với cạnh dài 1600.

- [x] **Step 5: Viết `CarePhotoField.vue`**: mỗi lần chọn thì emit `null` trước, tăng một số thứ tự, thu nhỏ, rồi `validateImage`. Kết quả có số thứ tự cũ thì bỏ. Ô file là `<input type="file" accept="image/jpeg,image/png,image/webp">` có nhãn bấm được, không đặt `capture` để vẫn chọn được ảnh trong thư viện. Khi xong hiện tên ảnh.

- [x] **Step 6: Chạy lại** lệnh ở Step 3. Expected: PASS.

- [x] **Step 7: Commit** `feat(care): shrink large photos before upload`

---

### Task 3: Bước, nút và form trong thẻ

**Files:**
- Create: `src/components/care/CarePetActions.vue`
- Test: `tests/components/CarePetActions.spec.js`

**Interfaces:**
- Consumes: `careSteps`, `blockReason` (Task 1), `CarePhotoField` (Task 2).
- Produces: `CarePetActions`
  - Props: `pet`, `today`, `locked: Boolean`, `form: null | "pause" | "ready"`, `uncertain: Boolean`, `error: String`.
  - Emits: `act({ hanhDong, ghiChu?, anhThanhPham?, maNgoaiLeAnh? })`, `step(careStep)`, `form(kind | null)`, `retry()`, `early()`.
  - Testid: `act-start-{id}` (Bắt đầu làm và Làm tiếp), `act-ready-{id}`, `act-pause-{id}`, `action-form`, `pause-note`, `photo-exception-toggle`, `photo-exception-id`, `ready-photo-input`, `ready-blocked-hint`, `early-open`, `care-retry`. Bước giữ `complete-comp-{maThanhPhan}` và `complete-extra-{maDichVuTrongDon}`.

Component này không gọi API. Nó chỉ kiểm tra dữ liệu nhập rồi `emit` cho cha gửi. Nhờ vậy lỗi nhập liệu không bao giờ chạm tới `useSpaCommand`.

- [x] **Step 1: Viết test đỏ**

```js
it("AC1 chờ làm: một lần bấm gửi START, không có form", async () => {
  await w.get('[data-testid="act-start-1"]').trigger("click");
  expect(w.emitted("act")).toEqual([[{ hanhDong: "START" }]]);
});
it("tạm dừng: nút Làm tiếp gửi RESUME", …)          // [[{ hanhDong: "RESUME" }]]
it("tạm dừng thiếu lý do thì báo lỗi dưới ô, không gửi", …)
// form="pause", submit: [role="alert"] có "Nhập lý do tạm dừng.", emitted("act") undefined
it("bấm nhanh 'Lông rối nặng' rồi gửi", …)          // [[{ hanhDong: "PAUSE", ghiChu: "Lông rối nặng" }]]
it("AC7 báo xong không ảnh, không mã hoặc mã 0 thì không gửi", …)
// [role="alert"] có "Chọn ảnh thành phẩm hợp lệ hoặc nhập mã ngoại lệ ảnh đã duyệt."
it("có mã 45 và không ảnh", …)                       // [[{ hanhDong: "READY", maNgoaiLeAnh: 45 }]]
it("có cả ảnh lẫn mã thì chỉ gửi ảnh", …)            // payload có anhThanhPham, không có khóa maNgoaiLeAnh
it("đang thu nhỏ ảnh thì nút gửi bị khóa", …)
it("AC5 còn bước thì Báo xong bị khóa và ghi 'Còn 1 bước chưa tích.'", …)
it("AC6 bé Hotel chưa tới ngày trả: 'Trả phòng 30/12.' và nút 'Khách đón sớm thì bấm Khách muốn đón sớm.' emit early", …)
it("bước: role checkbox, chỉ bấm được khi đang làm, chưa xong và không locked", …)
// PAUSED: disabled. Buổi 29/12: disabled và có chữ "29/12"
it("chưa rõ kết quả: chỉ còn Thử lại bấm được, chữ đang nhập vẫn còn", …)
// uncertain + locked: có "Chưa rõ máy chủ đã nhận chưa.", mọi nút khác disabled, bấm care-retry emit retry
it("READY không có nút thao tác nào", …)
it("mở form thì focus vào ô đầu, đóng thì focus về nút đã mở nó", …) // mount với attachTo: document.body
```

- [x] **Step 2: Chạy để thấy đỏ**

Run: `npx vitest run tests/components/CarePetActions.spec.js`
Expected: FAIL vì chưa có component.

- [x] **Step 3: Viết `CarePetActions.vue`**

- Mỗi thẻ chỉ một nút `btn-primary`: Bắt đầu làm, Làm tiếp hoặc Báo xong. Nút khác dùng `btn`.
- `error` của cha hiện trong thẻ với `role="alert"`.
- Bước chỉ hiện khi bé khác `WAITING` và `READY`, dưới cùng có dòng "Tích rồi không bỏ được."
- Bấm "Không chụp được ảnh?" đổi sang ô mã nhưng giữ ảnh đã chọn, nên ảnh vẫn được ưu tiên.

- [x] **Step 4: Chạy lại** lệnh ở Step 2. Expected: PASS.

- [x] **Step 5: Commit** `feat(care): add one-tap pet actions`

---

### Task 4: Chi tiết của bé

**Files:**
- Create: `src/components/care/CarePetDetail.vue`
- Test: `tests/components/CarePetDetail.spec.js`

**Interfaces:**
- Consumes: `CARE_GROUPS`, `careTaskLabels`, `careGroup`, `petSessions`, `healthNote` (Task 1), `CarePhotoField` (Task 2), `CarePetActions` (Task 3), `StoredPhoto`, `dateLabel`, `formatDateTime`.
- Produces: `CarePetDetail`
  - Props: mọi prop của `CarePetActions`, thêm `isAssignee`, `canAct`, `canLog`, `openEarly`, `logUncertain: Boolean`, `logError: String`.
  - Emits: `close()`, các sự kiện của `CarePetActions` chuyển tiếp nguyên, `log({ ghiChu?, anh?, xacNhanHoanTatSom?, maDichVuDaLam?, maNgoaiLeAnh? })`, `update:dirty(Boolean)`.
  - `defineExpose({ clearDraft })`: cha gọi sau khi lưu nhật ký thành công.
  - Testid giữ như cũ: `care-selected-health`, `care-selected-allergy`, `care-selected-checkout`, `log-form`, `log-note`, `log-photo-input`, `early-proof-toggle`, `early-done-{id}`, `early-photo-exception-id`, `early-proof-badge`. Thêm `care-detail-close`.

- [x] **Step 1: Viết test đỏ**

```js
it("AC10 người không phụ trách thấy 'Chỉ người phụ trách xem được' cho dị ứng, sức khỏe và ghi chú thuốc", …)
// isAssignee=false, ba trường null: care-selected-allergy không có "Chưa ghi nhận"
it("người phụ trách: dị ứng trống ghi 'Chưa ghi nhận'", …)
it("AC11 hiện 'Uống thuốc', 'Đi dạo hoặc chơi thêm' và ghi chú thuốc, không hiện phí", …)
// chamSocRieng: { viec: ["UONG_THUOC", "DAO_CHOI"], phiMoiDem: 50000, ghiChuThuoc: "Amoxi 1 viên" }: text không có "50.000" và "50000"
it("không lộ trackingCode, giá, mã nội bộ", …)
it("nút thao tác chỉ có ở đây khi bé thuộc nhóm STAYING", …)
it("không có quyền PHOTO_UPLOAD thì không có log-form", …)
it("ghi thêm trống thì báo 'Nhập ghi chú hoặc chọn ảnh nhật ký.' và không emit", …)
it("đón sớm chỉ có khi ở Hotel, đang làm, canAct và canLog. openEarly thì mở sẵn", …)
it("đón sớm: danh sách buổi lẻ bỏ dịch vụ phát sinh và combo, thiếu ảnh lẫn mã thì báo 'Cần ảnh mới hoặc mã miễn ảnh đã duyệt.'", …)
// gửi hợp lệ: { xacNhanHoanTatSom: true, maDichVuDaLam: [501], maNgoaiLeAnh: 61 }
it("dirty là true khi có chữ hoặc ảnh, clearDraft đưa về false", …)
it("logUncertain: có nút Thử lại nhật ký emit retry, các ô nhập bị khóa", …)
```

- [x] **Step 2: Chạy để thấy đỏ**

Run: `npx vitest run tests/components/CarePetDetail.spec.js`
Expected: FAIL vì chưa có component.

- [x] **Step 3: Viết `CarePetDetail.vue`**: thứ tự nội dung theo spec 6.6. Chuyển luật của `addLog()` cũ sang đây: đón sớm chỉ khi `maLoaiPhong != null`, ảnh thắng mã. Đón sớm dùng `<details>`, nhật ký mới nhất ở trên. Trạng thái lấy chữ từ `CARE_GROUPS`, không dùng `StatusBadge`, vì nó ghi "Đang chăm sóc" khác với tên nhóm. Tiêu đề tên bé là `<h2 tabindex="-1">` để nhận focus khi mở.

- [x] **Step 4: Chạy lại** lệnh ở Step 2. Expected: PASS.

- [x] **Step 5: Commit** `feat(care): add pet detail panel`

---

### Task 5: Thay màn cũ

Thẻ, bảng và màn cha phụ thuộc nhau nên đổi cùng một commit. Test cũ đỏ giữa chừng là bình thường, cuối task phải xanh hết.

**Files:**
- Rewrite: `src/components/care/CarePetCard.vue`, `src/components/care/CareBoard.vue`, `src/components/care/LiveSpaCareTasks.vue`
- Modify: `src/router/index.js:73` (`title: "Việc spa hôm nay"`)
- Test: `tests/components/LiveSpaCareTasks.spec.js`, `LiveCareComboAndExtras.spec.js`, `CareBoard.spec.js` và `tests/integration/phase2SpaWorkflow.spec.js`

**Interfaces:**
- Consumes: mọi thứ của Task 1, 3, 4; `useSpaCommand()`, `store.loadCareTasks(query)`, `store.scopeEpoch`, và bốn hàm `performCareAction`, `addCareLog`, `completeComboComponent`, `actExtraService` của `bookingService`.
- Produces:
  - `CarePetCard`: props của `CarePetActions` cộng `nowMs`, `showAssignee`, `canAct`. Emits của `CarePetActions` cộng `open(pet)`.
  - `CareBoard`: props `pets`, `today`, `nowMs`, `loading`, `locked`, `isAdmin`, `currentUserId`, `canAct`, `openForm: { id, kind } | null`, `failure: { id, message } | null`, `uncertainId`. Emits như thẻ nhưng kèm `pet` ở đầu (ví dụ `act(pet, payload)`), và `reload()`. Tự giữ bộ lọc ca và Của tôi / Tất cả. Thêm filter() để cha đóng form, loadError để phân biệt lỗi và trống. Truyền isAssignee để ẩn ghi chú và busy để khóa retry khi đang gửi. Sau review, openForm thêm inDetail để giữ đúng vị trí form qua nửa đêm.
  - Testid: giữ `care-card-{id}`, `open-{id}`, `care-allergy-note`, `care-health-note`, `scope-mine`, `scope-all`. Nhóm là `care-group-{IN_PROGRESS|PAUSED|WAITING|STAYING|READY}`. Thêm `shift-all`, `shift-{tên ca}`, `care-summary`, `care-reload`, `care-late`.

- [x] **Step 1: Sửa test cũ theo cách bấm mới**

Giữ nguyên điều mỗi test bảo vệ, chỉ đổi đường bấm:

| Cách cũ | Cách mới |
| --- | --- |
| `open-301` rồi submit `action-form` với START | bấm `act-start-301` |
| `action` = "PAUSE" / "READY" | bấm `act-pause-301` / `act-ready-301`, rồi submit `action-form` |
| `photo-exception-id` hiện sẵn | bấm `photo-exception-toggle` trước |
| gửi lại form hoặc bấm lại bước khi chưa rõ kết quả | bấm `care-retry` |
| `board-col-X` không chứa Milo | `care-group-X` không tồn tại hoặc không chứa Milo |
| ô `filter-shift` | nút `shift-…` |
| "Đang chăm sóc" (`phase2SpaWorkflow`) | "Đang làm" |

Đổi dữ liệu mẫu hoặc kỳ vọng ở đúng các chỗ này:

- `LiveSpaCareTasks.spec.js`: test hiện sức khỏe và dị ứng thêm `maNhanVienPhuTrach: 72`. Test E21 cho dòng 501 thành `laPhatSinh: true`, vì dịch vụ lẻ một buổi không còn là bước. Test đón sớm giữ nguyên yêu cầu `CARE_EARLY_PROOF`. Test giá thêm `kichThuocTrang: 100` vào lời gọi E38. Đổi early-proof-toggle thành summary bấm mở details. Kiểm tra loại CARE_EARLY_PROOF qua phản hồi và câu báo lỗi dễ hiểu, không in mã. Thêm kiểm tra tham số E38 thực tế.
- `CareBoard.spec.js`: dịch vụ mẫu thêm `ngay` và `tenCa` khớp `mocCuoiCa`, mount thẻ kèm `today`. "Quá hạn 24 ngày 10 giờ" đổi thành "Trễ từ 17/12", "Quá hạn 2 giờ 5 phút" giữ nguyên. Thẻ không có dị ứng thì không có `care-allergy-note`, "Chưa ghi nhận" đã được canh ở Task 4. Ngày trả trên thẻ là "28/12". Kiểm tra lọc khi có hai ca trước khi chọn Của tôi.
- `LiveCareComboAndExtras.spec.js`: ngày hiện "26/12" thay cho "2026-12-26". Test `CustomerLookupPanel` trong file này không đụng. Cố định ngày test bằng đồng hồ giả để không phụ thuộc máy chạy.

- [x] **Step 2: Thêm test mới vào `LiveSpaCareTasks.spec.js`**

```js
it("AC2 bé Hotel có buổi 29/12: ngày 27 ở Đang lưu trú, không có chữ 'Quá hạn' và 'Trễ từ'", …)
it("qua nửa đêm giờ Việt Nam thì bé tự sang nhóm Chờ làm, không gọi lại E38", …)
// vi.useFakeTimers, setSystemTime("2026-12-28T16:59:50Z"), tiến 60 giây
it("AC3 bé trễ đứng đầu nhóm", …)
it("AC4, AC11 thẻ có 'Đang dừng vì: Lông rối nặng' và việc chăm sóc riêng, dòng lưu trú có 'Uống thuốc', cả hai không có phí", …)
it("AC8 mất mạng rồi Thử lại: cùng requestId, nút của bé khác, bộ lọc và Tải lại bị khóa, quay lại tab không tải lại", …)
it("AC9 403 từ nút trên thẻ khi chưa mở chi tiết: bé biến mất kể cả khi tải lại lỗi", …)
// có câu "Bạn chỉ thao tác được trong ca đã duyệt và với bé được giao cho mình."
it("lọc Ca sáng rồi bé cuối của ca xong: hiện 'Ca này bạn chưa có bé nào.' và vẫn còn nút Cả ngày", …)
it("bé Hotel tới ngày trả không còn buổi nào thì lọc ca nào cũng thấy", …)
it("tải lỗi khi chưa có dữ liệu: có lỗi và Tải lại, không có 'Bạn chưa có bé nào.'", …)
it("quay lại tab thì tải lại, nhưng đang mở form hoặc viết nhật ký dở thì không", …)
it("mỗi lúc chỉ một form: mở form bé B thì form bé A đóng", …)
it("đổi tài khoản khi lệnh đang bay: không còn bé, form hay thông báo lỗi của người cũ", …)
it("Admin xem Tất cả thấy tên người phụ trách trên thẻ", …)
it("màn hẹp (matchMedia trả matches: false) mở chi tiết bằng Dialog, khóa đóng khi chưa rõ kết quả", …)
it("màn rộng: Esc đóng cột chi tiết và focus về open-301", …)
```

- [x] **Step 3: Chạy để thấy đỏ**

Run: `npx vitest run tests/components/LiveSpaCareTasks.spec.js tests/components/LiveCareComboAndExtras.spec.js tests/components/CareBoard.spec.js tests/integration/phase2SpaWorkflow.spec.js`
Expected: FAIL ở các testid mới như `act-start-301`.

- [x] **Step 4: Viết `CarePetCard.vue`** theo spec 6.2, phần dưới là `CarePetActions` (chỉ khi `canAct`). Có `lateSince` thì hiện "Trễ từ …" thay đồng hồ. Đồng hồ dùng lại `formatDuration` đang có.

- [x] **Step 5: Viết `CareBoard.vue`**

- Dòng tóm tắt đếm theo Của tôi / Tất cả, không theo bộ lọc ca.
- Ca của bé là `nextSession(pet)?.tenCa`. Bé không có buổi tới thì ca nào cũng hiện.
- Nút ca hiện khi có từ hai ca **hoặc đang lọc**. Đổi bộ lọc thì đóng form đang mở.
- Trong nhóm: bé trễ trước, rồi theo ngày và ca của buổi tới.
- STAYING và READY là dòng gọn với nút Chi tiết mang testid `open-{id}`.

- [x] **Step 6: Viết lại `LiveSpaCareTasks.vue`**

- Giữ `selectedId`, `selected` là `computed` tìm trong `store.careTasks`. Danh sách mới về thì chi tiết tự mới, không mất chữ đang gõ.
- Chỉ còn **một** `useSpaCommand()`, vì mọi lệnh vốn đã khóa lẫn nhau. Mọi thao tác đi qua `async function send({ pet, place, fields, api, onDone })`, `place` là `"actions"` hoặc `"log"` để biết hiện Thử lại ở đâu. `retry()` gọi lại `send` với đúng đối tượng cũ, `useSpaCommand` tự gửi lại `requestId` cũ. Giữ retry trong Dialog nếu đang mở. Reset command khi kết quả đã rõ. Test gửi lại cả file nhật ký. Chặn gửi trùng lúc đang tải.
- Bỏ qua lỗi `COMMAND_SCOPE_CHANGED`: tài khoản đã đổi, người mới không cần thấy.
- 403: bỏ bé của **lệnh vừa gửi** khỏi `store.careTasks`, đóng chi tiết nếu đang mở bé đó, hiện lỗi ở đầu trang, rồi tải lại. `INVALID_TRANSITION` và `NOT_FOUND`: hiện câu của máy chủ trong thẻ và tải lại. Tải lại này không xóa lỗi vừa hiện.
- Watcher `store.scopeEpoch` giữ `flush: "sync"`, xóa mọi state và gọi `command.reset()`. Bỏ phản hồi tải cũ theo scopeKey và số lượt tải. Gắn key theo tài khoản và bé để xóa cả ảnh.
- `refresh()` dùng cho `petspa-workspace-updated` và `visibilitychange`, bỏ qua khi đang khóa, mở form hoặc viết dở. Tính cả thời gian xử lý ảnh, mở đón sớm và chọn dịch vụ vào dirty. Test cả hai sự kiện.
- `nowMs` cập nhật mỗi 30 giây, `today = localDate(new Date(nowMs))`. Gỡ timer và listener khi rời màn.
- Lần tải đầu: `load({ kichThuocTrang: 100, trangThai: undefined })`. `tongSo > kichThuocTrang` thì hiện nút chuyển trang và "Số đếm chỉ tính trang này."
- Màn rộng khi `window.matchMedia?.("(min-width: 901px)").matches ?? true`. Không đổi kiểu hiển thị khi đang viết dở, để xoay máy tính bảng không mất chữ.
- Màn hẹp: `<Dialog modal position="bottom" :closable="!locked" :close-on-escape="!locked">`. Dialog tự trả focus. Cột phải thì tự xử lý Esc và focus.
- Thông báo: "Đã bắt đầu làm {tên}", "Đã làm tiếp {tên}", "Đã tạm dừng {tên}", "Đã báo xong {tên}". Câu của bước và nhật ký giữ như cũ.

- [x] **Step 7: Đổi title ở `router/index.js`**. Tên menu trong `AppLayout.vue` giữ nguyên.

- [x] **Step 8: Chạy lại**

Run: lệnh ở Step 3, rồi `npm test`
Expected: PASS toàn bộ, gồm `tests/unit/headingOutline.spec.js`.

- [x] **Step 9: Commit** `feat(care): rebuild technician work screen`

---

### Task 6: Cam đậm cho nút chính (C3)

**Files:**
- Modify: `src/assets/main.css:79,82`, `src/assets/booking.css:46-48`, `src/layouts/AppLayout.vue:91`
- Test: `tests/unit/primaryColor.spec.js`

- [x] **Step 1: Viết test đỏ** (đọc file như `headingOutline.spec.js` đang làm)

```js
it("nút chính và menu đang chọn dùng cam đậm, không dùng dải chuyển màu", () => {
  for (const name of [".btn-primary", ".btn-accent"]) {
    const rule = main.slice(main.indexOf(name + " {")).split("}")[0];
    expect(rule).toContain("bg-primary-600");
    expect(rule).toContain("hover:bg-primary-700");
    expect(rule).not.toContain("bg-sunset");
  }
  expect(booking).not.toContain("backgroundImage.sunset");
  expect(layout).not.toContain("bg-sunset");
});
```

- [x] **Step 2: Chạy để thấy đỏ**

Run: `npx vitest run tests/unit/primaryColor.spec.js`
Expected: FAIL ở `bg-primary-600`.

- [x] **Step 3: Đổi màu.** Phải ghi `hover:bg-primary-700`, vì `.btn` có `hover:bg-stone-50` và chữ trắng sẽ mất trên nền đó. `.bk .btn.pri:hover:enabled` cũng cần nền `primary.700`. Giữ nguyên tên class. Không đụng `.brand-squircle`, `.overview-banner` và chữ ở `LoginView.vue`. Kiểm tra mã màu và hover của booking.

- [x] **Step 4: Chạy** `npm test`. Expected: PASS.

- [x] **Step 5: Commit riêng** `style: use solid orange for primary buttons`

---

### Task 7: Kiểm tra trên trình duyệt

**Files:** cập nhật trạng thái triển khai trong spec và kết quả trong kế hoạch.

- [x] **Step 1:** Run: `npm test` rồi `npm run build`. Expected: cả hai thành công.
- [x] **Step 2 (AC12):** chạy app với dữ liệu test, ở 375×812 và 1440×900. Làm một bé từ Bắt đầu, Tạm dừng, Làm tiếp, tích bước tới Báo xong. Expected: `document.documentElement.scrollWidth` không lớn hơn `clientWidth`, nút cao từ 44px, không có lỗi trong console.
- [x] **Step 3 (AC13):** chỉ dùng bàn phím ở cả hai cỡ. Mở chi tiết, Esc, focus về đúng nút. Mở và đóng form cũng vậy.
- [ ] **Step 4 (AC14):** Tuấn chụp một ảnh bằng điện thoại thật và báo xong một bé. Ảnh dọc phải hiện dọc trong nhật ký.
- [x] **Step 5 (dữ liệu test):** giả lập phiên Admin, xem Tất cả và đo E38. Không đăng nhập hoặc đo với dữ liệu thật.
- [x] **Step 6 (C3):** xem nhanh trang chủ khách, đăng nhập, lịch booking, hóa đơn. Nút chính là cam đậm, chữ còn đọc rõ khi rê chuột.
- [x] **Step 7:** báo kết quả từng AC, việc nào chưa chạy thì ghi rõ. Commit tài liệu khi Tuấn đồng ý.

## Kết quả Task 7 trên dữ liệu kiểm thử

- Chrome 375×812 và 1440×900, trong AppLayout, chạy START → PAUSE → RESUME → E61 → READY. Không tràn ngang, nút trên màn việc spa từ 44px, không có lỗi console. Esc trả focus khi đóng chi tiết và cả hai form.
- JPEG dọc 8 MiB thu nhỏ và gửi qua E17 giả lập, cả yêu cầu khoảng 2,54 MB. Còn chờ Tuấn chụp bằng điện thoại thật và xem chiều ảnh trong nhật ký.
- Dùng phiên Admin giả lập, 100 thẻ, E38 giả lập mất 10 ms. Chưa đo máy chủ thật hoặc đăng nhập thật.
- Trang chủ, đăng nhập, lịch hẹn và hóa đơn có nút #c2410c, rê chuột #9a3412, chữ trắng. Kiểm tra component với dữ liệu test.
- Trước khi sửa lỗi từ review cuối, npm test qua 1058 test và npm run build thành công. So sánh với 1019 test trước khi sửa.

## Sau review toàn nhánh

- Thêm 5 test ở LiveSpaCareTasks.spec.js. Cả 5 thất bại trước sửa và chạy qua sau sửa.
- Giữ nút Thử lại trong chi tiết và giữ form tại nơi đã mở khi bé đổi nhóm qua nửa đêm. Nếu bộ lọc ẩn thẻ, vẫn gửi lại được cùng requestId.
- Khóa tích bước khi đang nhập form trên cùng bé. Muốn tích tiếp, gửi hoặc đóng form trước. Tránh mất lý do tạm dừng khi tích bước cuối làm bé chuyển nhóm.
- Esc tìm lại nút mở theo bé sau khi đổi nhóm và trả focus về nút đón sớm nếu mở từ đó.
- Chạy lại Chrome ở hai kích thước. Cột phải rộng 380px trên máy tính. File văn bản bị từ chối, JPEG 8 MiB gửi thành công tới API giả lập. E38 giả lập với 100 bé mất khoảng 11 ms.
- Kết quả cuối cùng là 1063/1063 test trong 85 file và build thành công.
