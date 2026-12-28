# Final Audit 04 — Scheduling & Staff Workspace

- **Ngày:** 2026-12-20
- **Baseline kiểm chứng:** `origin/feat/sprint3-enterprise-readiness` (`0682c92`, PR #93).
  - Lưu ý workspace local: nhánh `develop` đang ở `035de7d`, local `feat/sprint3-enterprise-readiness` đang ở `393509c` (cũ hơn `origin`), trong khi worktree `D:/Năm 3/dotnet/s3-uiux` (`8e1c09a`) khớp 100% nội dung với `origin/feat/sprint3-enterprise-readiness` (`0682c92`).
  - Nhánh `feat/sprint3-demo-seeder-phase1` (`80e5df1`, worktree `C:/Users/LENOVO/.codex/worktrees/s3-demo-seed/FinalProject`) đã được merge vào `origin/feat/sprint3-enterprise-readiness` (diff 0 dòng với 3 file seeder/test).
- **Phạm vi:** Audit read-only toàn bộ luồng Scheduling (ca làm việc, công suất, ngày nghỉ, đợt đăng ký, duyệt/điều chuyển/hủy ca, sức chứa Spa & Hotel nhiều ngày) và Staff Workspace (Tổng quan/Dashboard, Lịch làm việc, Phân công KTV, Công việc chăm sóc). Không sửa code, không chạy test/seeder, không ghi dữ liệu.
- **Tài liệu liên quan:** `docs/qa/final-regression-test-matrix.md` (chiến lược fixture QA01–QA18 & regression), `docs/qa/sprint3-ui-ux-consolidated-audit.md` (audit UI/UX Sprint 3 trước đó).

---

## 1. Tóm tắt điều hành & Hiện trạng kiến trúc

### 1.1. Bản đồ thành phần hiện có (API, Permissions, UI, Tests)

| Lớp | Thành phần hiện có | Đường dẫn chính | Ghi chú kiểm chứng |
| :--- | :--- | :--- | :--- |
| **Backend API — Capacity & Shifts** | `GET /api/admin/capacity-settings`, `GET /api/admin/slots` (E34d), `PATCH /api/admin/room-types/{id}`, `PUT /api/admin/shifts/{id}`, `PUT /api/admin/slots/{date}/{shiftId}`, `PUT /api/admin/holidays/{date}` | `backend/src/PetSpa.Api/Controllers/Scheduling/AdminCapacityController.cs`, `Services/Scheduling/CapacityAdminService.cs` | Yêu cầu `SYSTEM_CONFIG`. Có advisory lock + idempotency audit. |
| **Backend API — Work Schedule** | `GET /api/internal/work-schedule`, `GET /api/internal/shift-windows`, `POST /api/admin/shift-windows`, `POST /api/internal/shift-registrations`, `POST /api/internal/shift-registrations/{id}/cancel`, `POST /api/admin/shift-registrations/{id}/decision`, `POST /api/admin/shift-registrations/{id}/transfer` | `backend/src/PetSpa.Api/Controllers/Scheduling/WorkScheduleController.cs`, `Services/Scheduling/WorkScheduleService.cs` | **Lỗi P0:** `SHIFT_CANCEL` bị chặn bởi `ExecuteMutationAsync` đối với Staff. |
| **Backend API — Capacity & Care** | `SpaCapacityCalculator`, `HotelCapacityCalculator`, `CheckinService` (`GET /api/internal/assignment-candidates`, `check-in`, `reassign`), `CareTasksService` (`GET /api/internal/care-tasks`), `OverviewService` (`GET /api/internal/overview`) | `Services/SpaCapacityCalculator.cs`, `Services/HotelCapacityCalculator.cs`, `Services/Care/CheckinService.cs`, `Services/Care/CareTasksService.cs`, `Services/Overview/OverviewService.cs` | `GET /api/internal/overview` chưa được Frontend gọi ở bất kỳ màn nào. |
| **Permissions** | `SCHEDULE_REGISTER`, `SCHEDULE_APPROVE`, `SYSTEM_CONFIG`, `CHECKIN_PERFORM`, `CARE_UPDATE`, `BOOKING_APPROVE` | `Data/Seeding/DbInitializer.cs:85-88`, `frontend/src/utils/permissions.js` | `staff1` (Lễ tân) có `BOOKING_APPROVE`, `CHECKIN_PERFORM`, `SCHEDULE_REGISTER`; `staff2` (KTV Spa) chỉ có `CATALOG_VIEW`, `CARE_UPDATE`, `PHOTO_UPLOAD`, `SCHEDULE_REGISTER`. |
| **Frontend Views & Components** | `AdminShiftsSlotsView.vue`, `SlotGrid.vue`, `LiveScheduleWorkspace.vue`, `AdminRosterMatrix.vue`, `UpcomingShiftsCard.vue`, `OverviewWorkspace.vue` (dùng chung cho `/staff/overview` & `/admin/overview`), `LiveSpaCareTasks.vue`, `CareBoard.vue`, `AssigneeSelect.vue` | `frontend/src/views/admin/AdminShiftsSlotsView.vue`, `frontend/src/components/schedule/*`, `frontend/src/components/dashboard/OverviewWorkspace.vue`, `frontend/src/components/care/*` | `OverviewWorkspace.vue` vẫn gọi mock action (`getSchedule`, `getFinance`) trong live mode. |
| **Tests hiện có** | BE: `AdminCapacityEndpointTests`, `AdminCapacityConcurrencyTests`, `AdminCapacityPostgresTests`, `AdminSlotsReadEndpointTests`, `WorkScheduleEndpointTests`, `WorkScheduleConcurrencyTests`, `AssignmentEndpointTests`, `AssignmentScoringTests`, `CheckinEndpointTests`, `CareTasksEndpointTests`, `OverviewEndpointTests`.<br>FE: `AdminShiftsSlots.spec.js`, `LiveScheduleWorkspace.spec.js`, `ScheduleRegistration.spec.js`, `ScheduleRosterAndCalendar.spec.js`, `CareBoard.spec.js`, `LiveSpaCareTasks.spec.js`, `LiveSpaCheckin.spec.js`, `DashboardOverview.spec.js`. | `backend/tests/PetSpa.Tests/Scheduling/*`, `Care/*`, `Overview/*`; `frontend/tests/components/*` | **Khoảng trống lớn:** 0 test backend cho `POST /api/internal/shift-registrations/{id}/cancel`; FE test mock `scheduleService` nên không phát hiện lỗi 403/mock-fallback. |

### 1.2. Tổng hợp số lượng Findings

| Mức độ ưu tiên | Số lượng | Danh sách ID |
| :--- | :---: | :--- |
| **P0 (Critical / Blocker)** | 3 | `S-001`, `S-002`, `S-003` |
| **P1 (High — Core UX & Correctness)** | 6 | `S-004`, `S-005`, `S-006`, `S-007`, `S-008`, `S-009` |
| **P2 (Medium — Workflow & Mobile Polish)** | 5 | `S-010`, `S-011`, `S-012`, `S-013`, `S-014` |
| **P3 (Low — Hardening / Consistency)** | 1 | `S-015` |

---

## 2. Audit chi tiết theo luồng nghiệp vụ & UI/UX (Findings `S-001` – `S-015`)

### Nhóm 1 — Blocker vận hành & Hợp đồng Frontend/Backend (P0)

#### `S-001` [P0 · Bug] Nhân viên không thể tự hủy đăng ký ca `PENDING` (Backend luôn trả `403 FORBIDDEN`)
- **Luồng ảnh hưởng:** Nhân viên đăng ký lịch làm việc → Hủy yêu cầu ca đang chờ duyệt.
- **Evidence (`file:line`):**
  - `backend/src/PetSpa.Api/Services/Scheduling/WorkScheduleService.cs:275-297` (`CancelRegistrationAsync`): viết rõ logic cho phép `selfActor` (nhân viên thường có quyền `SCHEDULE_REGISTER`) tự hủy đăng ký `PENDING` của chính mình.
  - `backend/src/PetSpa.Api/Services/Scheduling/WorkScheduleService.cs:354-360` (`ExecuteMutationAsync`):
    ```csharp
    var permission = operation == "SHIFT_REGISTER" ? "SCHEDULE_REGISTER" : "SCHEDULE_APPROVE";
    var adminOnly = operation != "SHIFT_REGISTER";
    ```
    Vì `CancelRegistrationAsync` truyền `operation = "SHIFT_CANCEL"` (khác `"SHIFT_REGISTER"`), `ExecuteMutationAsync` kiểm tra `FindActorAsync(actorId, "SCHEDULE_APPROVE", adminOnly: true)` **trước khi** chạy vào callback `perform`. Mọi tài khoản `STAFF` đều nhận `403 FORBIDDEN`.
  - `backend/tests/PetSpa.Tests/Scheduling/WorkScheduleEndpointTests.cs`: không có test case nào gọi `/api/internal/shift-registrations/{id}/cancel`.
- **Dependency:** Không có; sửa độc lập tại `WorkScheduleService.cs`.
- **AC:**
  1. Staff có `SCHEDULE_REGISTER` gọi `POST /api/internal/shift-registrations/{id}/cancel` với đăng ký `PENDING` của chính mình → `200 OK`, xóa đăng ký, ghi `AuditLog` với `ActorLoai = "STAFF"`.
  2. Staff cố hủy đăng ký của người khác hoặc đăng ký đã `APPROVED` → `403 FORBIDDEN` / `409 INVALID_TRANSITION`.
  3. Admin có `SCHEDULE_APPROVE` vẫn hủy được cả `PENDING` và `APPROVED` (khi không còn pet/vi phạm capacity).
  4. Có xUnit integration test phủ cả 3 nhánh trên.

#### `S-002` [P0 · Bug] Trang Tổng quan (`/staff/overview`, `/admin/overview`) hỏng ở chế độ Live & chặn KTV Spa
- **Luồng ảnh hưởng:** Dashboard & Staff Workspace nhận biết việc tiếp theo, xem ca làm trong ngày.
- **Evidence (`file:line`):**
  - `frontend/src/components/dashboard/OverviewWorkspace.vue:254-259`: gọi `bookingService.getWorkspace()`, `financeService.getFinance()` (Admin), và `scheduleService.getSchedule()` (Staff).
  - `frontend/src/services/api/operationClient.js:33-85`, `sprint1Adapter.js:488-510`, `sprint2Adapter.js:622-657`: cả `getFinance` lẫn `getSchedule` đều **không** nằm trong adapter live nào, nên bị rơi xuống `mockCall(...)` → yêu cầu `petspa_mock_session` trong `sessionStorage` → ném lỗi `"Vui lòng đăng nhập lại."` ngay khi tải trang ở môi trường live!
  - `backend/src/PetSpa.Api/Services/Overview/OverviewService.cs:17-51` (`GET /api/internal/overview`): đã implement trên backend nhưng **không được gọi ở bất kỳ file frontend nào**.
  - `frontend/src/router/index.js:47-52` + `frontend/src/utils/permissions.js:18`: `/staff` redirect sang `/staff/overview`, route này yêu cầu `capability: "BOOKING_READ"` (map sang `BOOKING_APPROVE | BOOKING_CREATE | CUSTOMER_LOOKUP`). KTV Spa (`staff2`) chỉ có `CARE_UPDATE`, `PHOTO_UPLOAD`, `SCHEDULE_REGISTER` → đăng nhập xong bị chặn ngay lập tức ở trang mặc định và hiện cảnh báo thiếu quyền!
- **Dependency:** Cần thống nhất hợp đồng hiển thị tổng quan cho 3 vai trò (Admin / Lễ tân / KTV Spa) — dùng `GET /api/internal/overview` + `GET /api/internal/work-schedule` + `GET /api/internal/care-tasks`.
- **AC:**
  1. KTV Spa đăng nhập vào `/staff` được điều hướng tới trang hợp lệ (`/staff/care-tasks` hoặc `/staff/overview` không đòi `BOOKING_READ`), không bị redirect `denied=1`.
  2. Ở chế độ live (`IS_MOCK_ENABLED = false`), `/staff/overview` và `/admin/overview` không gọi bất kỳ mock action nào (`getSchedule`, `getFinance`), không phát sinh lỗi `"Vui lòng đăng nhập lại."`.
  3. Staff thấy rõ: **Ca hiện tại / Ca sắp tới hôm nay** (từ `getWorkSchedule`), và **Việc tiếp theo** (Lễ tân: đơn `PENDING`, lịch nhận hôm nay, pet `READY`; KTV Spa: pet `WAITING`/`IN_PROGRESS`/`PAUSED` từ `listCareTasks`).

#### `S-003` [P0 · Bug] Cảnh báo "Thiếu người" trên Roster Admin vô tác dụng cho mọi ngày ngoài hôm nay
- **Luồng ảnh hưởng:** Admin nhận biết thiếu người theo ca/ngày trong tuần và 14 ngày tới.
- **Evidence (`file:line`):**
  - `frontend/src/components/schedule/LiveScheduleWorkspace.vue:650-665`: `loadShiftMetadata()` chỉ gọi `catalogService.getBookingOptions({ ngay: today })`, nên `openSlots.value` **chỉ chứa slot của duy nhất ngày `today`**.
  - `frontend/src/components/schedule/AdminRosterMatrix.vue:238-259`: `understaffedSlots` bỏ qua mọi ngày có `slotStatus(day, maCa) === "unknown"`. Kết quả: mọi ngày từ ngày mai trở đi trong bảng 7 ngày / 14 ngày đều hiển thị nhãn `"Chưa có dữ liệu mở ca"` (`AdminRosterMatrix.vue:108-113`), **không bao giờ cảnh báo thiếu người** cho ngày mai hay tuần sau dù khung giờ đã mở nhận khách nhưng 0 nhân viên duyệt!
  - Backend đã có sẵn `GET /api/admin/slots?tuNgay=...&denNgay=...` (`AdminCapacityController.cs:21`, `adminConfigService.getSlots`) nhưng `LiveScheduleWorkspace.vue` chưa gọi.
- **Dependency:** Quyền `SYSTEM_CONFIG` cho `GET /api/admin/slots` (cần kiểm tra nếu Admin chỉ có `SCHEDULE_APPROVE` mà không có `SYSTEM_CONFIG` — xem Blocker B2).
- **AC:**
  1. Khi Admin đổi khoảng ngày (7 ngày / 14 ngày / chuyển kỳ / chọn đợt), `LiveScheduleWorkspace.vue` gọi `adminConfigService.getSlots({ tuNgay, denNgay })` (nếu có quyền) để nạp đầy đủ trạng thái `moNhanKhach` của toàn bộ khung ngày hiển thị.
  2. Mọi slot có `moNhanKhach = true` (không phải ngày nghỉ) và `0` KTV có `CARE_UPDATE` được `APPROVED` đều hiển thị cảnh báo `"Thiếu người"` rõ ràng ở banner và tiêu đề cột ngày.

---

### Nhóm 2 — Lỗi nghiệp vụ & Trải nghiệm cốt lõi (P1)

#### `S-004` [P1 · UX/Logic] Thẻ "Ca sắp tới" của nhân viên bị sai phạm vi dữ liệu & không phân biệt "Đang trong ca"
- **Luồng ảnh hưởng:** Nhân viên xem ca hiện tại, ca sắp tới, ca đã qua.
- **Evidence (`file:line`):**
  - `frontend/src/components/schedule/LiveScheduleWorkspace.vue:67-71, 673-678`: `<UpcomingShiftsCard :registrations="items" :shifts="shiftRows" />`. Khi mở trang, `loadWindows()` tự chọn đợt đang mở (thường là **tuần sau**), kéo theo `items` chỉ chứa đăng ký của **tuần sau**. Toàn bộ ca đã duyệt của **hôm nay và phần còn lại của tuần này bị ẩn khỏi thẻ "Ca sắp tới"**! Tương tự, khi nhân viên bấm `← Kỳ trước` xem lịch cũ, thẻ "Ca sắp tới" báo rỗng `"Chưa có ca sắp tới"`.
  - `frontend/src/components/schedule/UpcomingShiftsCard.vue:86-110`: chỉ lọc `gioKetThuc > nowTime`, không tách trạng thái **"Đang trong ca"** (`gioBatDau <= nowTime < gioKetThuc` và `ngay === today`) với **"Ca sắp tới"**.
- **Dependency:** Độc lập; cần 1 query nhẹ độc lập `getWorkSchedule({ tuNgay: today, denNgay: addDays(today, 14) })` dành riêng cho `UpcomingShiftsCard`.
- **AC:**
  1. `UpcomingShiftsCard` luôn lấy dữ liệu từ khoảng `[today, today + 14]` độc lập với tuần/đợt đang xem trên bảng lịch.
  2. Nếu có ca `APPROVED` đang diễn ra tại thời điểm hiện tại, hiển thị nổi bật nhãn **"Đang trong ca"**; các ca sau đó hiển thị **"Sắp tới"**.

#### `S-005` [P1 · UX/Logic] Nhân viên không biết tuần/ngày nào đang mở đăng ký; bấm nhầm tuần đóng/quá khứ mới báo lỗi 409
- **Luồng ảnh hưởng:** Nhân viên đăng ký lịch làm việc; phân biệt tuần mở/đóng và lịch quá khứ.
- **Evidence (`file:line`):**
  - `frontend/src/components/schedule/LiveScheduleWorkspace.vue:503-505, 595, 612`: khi nhân viên bấm `← Kỳ trước`, `Kỳ sau →` hoặc chuyển sang chế độ `Tháng`, `selectedWindowId` bị đặt về `null` → `isSelectedWindowClosed` trở thành `false`!
  - Kết quả: Inspector bên phải (`LiveScheduleWorkspace.vue:389-400`) vẫn hiện nút `+ Yêu cầu làm ca này` ngay cả cho **ngày quá khứ** hoặc **tuần không có đợt đăng ký đang mở**. Nhân viên bấm vào mới nhận lỗi 409 từ server (`WorkScheduleService.cs:156`).
  - `backend/src/PetSpa.Api/Services/Scheduling/WorkScheduleService.cs:151-156`: backend cũng **không chặn** đăng ký cho ngày/ca đã qua nếu ngày đó vô tình nằm trong một đợt có `MoAt <= now <= DongAt`.
- **Dependency:** Độc lập.
- **AC:**
  1. Trên từng ô/ngày, UI xác định trạng thái đăng ký dựa theo đối chiếu `ngay` với danh sách `windows` đang mở (`moAt <= now <= dongAt`) **và** `ngay >= today` (không phụ thuộc `selectedWindowId`).
  2. Ngày/ca quá khứ hiển thị tông xám (muted), khóa nút đăng ký kèm giải thích ngắn (`"Ca đã qua"` hoặc `"Chưa mở đợt đăng ký cho ngày này"`).
  3. Backend `RegisterAsync` từ chối đăng ký ngày quá khứ (`request.Ngay < today` theo giờ `Asia/Ho_Chi_Minh`) với `409 INVALID_TRANSITION`.

#### `S-006` [P1 · UX] Kỳ đăng ký cũ & dữ liệu quá khứ chiếm diện tích màn hình và đẩy đợt hiện tại ra ngoài tầm nhìn
- **Luồng ảnh hưởng:** Lịch quá khứ và kỳ đăng ký cũ chiếm diện tích (cả Staff và Admin).
- **Evidence (`file:line`):**
  - `backend/src/PetSpa.Api/Services/Scheduling/WorkScheduleService.cs:263-266` (`ListWindowsAsync`): trả toàn bộ `DotDangKyCa` trong DB, không phân trang/lọc, sắp xếp tăng dần theo `TuNgay` (cũ nhất lên đầu).
  - `frontend/src/components/schedule/LiveScheduleWorkspace.vue:92-111, 486-488`: render toàn bộ `sortedWindows` theo chiều ngang từ cũ nhất → mới nhất.
  - `backend/src/PetSpa.Api/Data/Seeding/DemoScheduleSeeder.cs:114-119`: mỗi lần chạy `prepare-demo --days 7` tạo thêm tối đa **7 đợt đăng ký 1 ngày đã đóng** (`TuNgay = DenNgay = plan.Day`), khiến thanh `window-strip` bị tràn ngập các thẻ `"Đã đóng"` ở bên trái!
- **Dependency:** Có thể xử lý ngay ở Frontend (nhóm/ẩn đợt đã đóng vào dropdown `"Đợt cũ (N)"`, ưu tiên hiện đợt `"Đang mở"` / `"Sắp mở"` lên đầu); lâu dài nâng cấp `DemoScheduleSeeder` gom 1 window cho cả range thay vì 1 window/ngày.
- **AC:**
  1. Mặc định `window-strip` chỉ hiển thị các đợt **Đang mở** và **Sắp mở** (sắp theo ngày bắt đầu gần nhất); các đợt **Đã đóng** được gom gọn vào 1 nút/menu `"Lịch sử đợt (N)"` có thể mở khi cần tra cứu.
  2. Trạng thái mặc định khi vào trang luôn làm nổi bật rõ: **"Đang xem: Tuần dd/MM – dd/MM (Đợt đang mở · đóng lúc HH:mm dd/MM)"**.

#### `S-007` [P1 · Logic] Lệch điều kiện ca làm việc giữa "Gợi ý KTV" và "Check-in / Phân công lại"
- **Luồng ảnh hưởng:** Nhận khách, phân công KTV, phân công lại KTV.
- **Evidence (`file:line`):**
  - `backend/src/PetSpa.Api/Services/Care/CheckinService.cs:49-56` (`GetAssignmentCandidatesAsync`): lọc KTV có ca `APPROVED` theo `(query.Ngay, query.MaCa)` của booking.
  - `backend/src/PetSpa.Api/Services/Care/CheckinService.cs:323-325` (`CheckInPetAsync`): lại kiểm tra `HasCurrentShiftAsync(assignee.Id, now)` theo **đồng hồ thực tế `now`**! Nếu khách đến check-in sớm 10 phút trước giờ bắt đầu ca (vd 07:50 cho Ca Sáng 08:00) hoặc trễ 5 phút qua mốc giờ kết thúc ca, Lễ tân chọn đúng KTV được hệ thống "Đề xuất" nhưng bấm Check-in bị trả `409 ASSIGNMENT_UNAVAILABLE`!
  - `backend/src/PetSpa.Api/Services/Care/CheckinService.cs:198-199` (`ReassignPetAsync`): khác với `CheckInPetAsync` (có `actor.VaiTro != Role.ADMIN` override), `ReassignPetAsync` **không cho phép Admin override** khi cần phân công lại ngoài khung giờ hiện tại.
- **Dependency:** Cần Tech Lead chốt chính sách grace window (vd cho phép check-in sớm 15–30 phút trước giờ ca của booking) — xem Blocker B1.
- **AC:**
  1. Nếu chính sách giữ kiểm tra ca hiện tại: UI `AssigneeSelect.vue` hiển thị cảnh báo rõ khi đang ngoài giờ ca hoặc chỉ đánh dấu "Đề xuất" cho KTV đủ điều kiện check-in tại `now`.
  2. Nếu Tech Lead duyệt grace window: `CheckInPetAsync` cho phép gán KTV thuộc ca của booking trong khoảng grace window trước giờ bắt đầu ca, đồng thời giữ audit.
  3. Admin có thể `ReassignPetAsync` với audit override nhất quán với `CheckInPetAsync`.

#### `S-008` [P1 · Logic] Sai lệch đếm số pet được gán (`SoPetDuocGan`) & chặn điều chuyển/hủy ca với Hotel nhiều ngày
- **Luồng ảnh hưởng:** Thay đổi lịch và xung đột khi đã có booking; quan hệ giữa ca làm việc và Hotel nhiều ngày.
- **Evidence (`file:line`):**
  - `backend/src/PetSpa.Api/Services/Scheduling/WorkScheduleService.cs:244-246` (`ListAsync`): `SoPetDuocGan` chỉ đếm pet có `DonDatLich.KhungGio` trùng `(Ngay, CaLamViecId)`. **Không đếm** dịch vụ phát sinh (`DichVuTrongDon`) nằm ở ca đó và **không đếm** pet Hotel đang lưu trú sang ngày thứ 2, 3!
  - Ngược lại, `TransferAsync` (`WorkScheduleService.cs:64-70`) và `CancelRegistrationAsync` (`WorkScheduleService.cs:315-321`) kiểm tra cả 3 điều kiện — trong đó điều kiện Hotel là `currentOrFuture && p.LoaiPhongId != null && p.CheckInAt != null && p.TraLaiAt == null` (không giới hạn theo `KetThucDuKien`!).
  - Hệ quả kép:
    1. Admin nhìn Roster thấy `0 pet`, bấm Điều chuyển/Hủy ca → bị `409 INVALID_TRANSITION` mà không hiểu lý do.
    2. KTV đang phụ trách 1 pet Hotel 2 đêm (hôm nay → ngày kia) bị khóa **mọi ca tương lai** (kể cả tuần sau!) không thể điều chuyển/hủy cho tới khi pet trả phòng!
- **Dependency:** Độc lập; sửa query trong `WorkScheduleService.cs`.
- **AC:**
  1. Điều kiện Hotel trong `TransferAsync` / `CancelRegistrationAsync` chỉ chặn các ca nằm trong khoảng lưu trú (`source.Ngay <= expectedCheckoutDay`, hoặc mọi ca hôm nay nếu pet quá hạn trả phòng).
  2. `SoPetDuocGan` trong `ListAsync` phản ánh nhất quán cả pet có dịch vụ trong ca và pet Hotel đang lưu trú trong ngày đó (hoặc tách thêm chỉ số `SoPetHotelLuuTru`).

#### `S-009` [P1 · Logic] Đăng ký bị `REJECTED` khóa vĩnh viễn ô `(Nhân viên, Ngày, Ca)` không thể đăng ký lại
- **Luồng ảnh hưởng:** Nhân viên đăng ký lại sau khi bị từ chối nhầm hoặc thay đổi kế hoạch trong cùng đợt mở.
- **Evidence (`file:line`):**
  - `backend/src/PetSpa.Api/Services/Scheduling/WorkScheduleService.cs:178-182` (`ConflictsAsync`): kiểm tra `x.CaLamViecId == shift.Id` **không loại trừ `REJECTED`**, và DB có unique index `ix_dang_ky_ca_nhan_vien_id_ngay_ca_lam_viec_id` (`WorkScheduleService.cs:403`).
  - `WorkScheduleService.cs:298-299`: `CancelRegistrationAsync` cũng chặn xóa bản ghi `REJECTED`.
  - Hệ quả: nếu Admin lỡ bấm Từ chối 1 đăng ký, nhân viên không thể đăng ký lại ca đó trong đợt vẫn đang mở, và Admin cũng không thể đổi quyết định từ `REJECTED` sang `APPROVED`.
- **Dependency:** Cần Tech Lead chốt: cho phép `RegisterAsync` tái sử dụng/cập nhật bản ghi `REJECTED` về `PENDING` khi đợt vẫn đang mở, hay cho Admin hủy bản ghi `REJECTED` — xem Blocker B3.
- **AC:**
  1. Trong thời gian đợt còn mở, khi đăng ký bị `REJECTED`, có đường hồi phục hợp lệ (tái đăng ký về `PENDING` kèm audit log hoặc Admin thu hồi quyết định) mà không phải đụng DB thủ công.

---

### Nhóm 3 — Cải thiện UX, Phân quyền hiển thị & Mobile (P2)

#### `S-010` [P2 · UX] Trang lịch Admin bị nhân đôi 2 bảng lịch lớn chồng lên nhau; lọc nhân viên bằng "mã số ID"
- **Luồng ảnh hưởng:** Admin duyệt, từ chối và quản lý phân công.
- **Evidence (`file:line`):**
  - `frontend/src/components/schedule/LiveScheduleWorkspace.vue:114-126` (hiển thị `AdminRosterMatrix`: Nhân viên × Ngày) **và ngay bên dưới** `129-309` (hiển thị bảng `Ca × Ngày` + Inspector). Cả 2 bảng đều rộng `min-w-[640px]` / `min-w-[760px]`, tạo cảm giác lặp thông tin và cuộn rất dài.
  - `AdminRosterMatrix.vue:221-236`: danh sách `employees` chỉ lấy từ người đã có đăng ký trong kỳ → Admin không thấy nhân viên active nào **chưa đăng ký ca nào**.
  - `LiveScheduleWorkspace.vue:169-181`: bộ lọc dùng `<input type="number" placeholder="Tất cả">` bắt Admin nhớ mã số nhân viên (`Lọc mã NV:`) thay vì chọn theo tên!
  - `LiveScheduleWorkspace.vue:799`: Admin bấm "Hủy ca" mở `window.prompt(...)` native của trình duyệt thay vì `ConfirmReasonDialog`.
- **Dependency:** Độc lập (FE).
- **AC:**
  1. Gộp trải nghiệm Admin thành 1 không gian thống nhất (mặc định xem **Roster Nhân viên × Ngày**, bấm vào ô bất kỳ mở Inspector/Drawer bên phải hoặc phía dưới để Duyệt/Từ chối/Điều chuyển/Hủy ca; cung cấp tab chuyển nhanh sang dạng **Ca × Ngày** nếu cần).
  2. Thay `input[type=number]` bằng dropdown/search theo tên nhân viên.
  3. Thay `window.prompt` khi hủy ca bằng `ConfirmReasonDialog` có lý do rõ ràng.

#### `S-011` [P2 · Mobile UX] Trên màn hình nhỏ (`< 1024px`), bấm ô lịch không thấy khung thao tác; lịch Tháng bị ép 7 cột quá hẹp
- **Luồng ảnh hưởng:** Mobile UX cho Staff & Admin.
- **Evidence (`file:line`):**
  - `frontend/src/components/schedule/LiveScheduleWorkspace.vue:129, 312`: layout `lg:grid-cols-[1fr_320px]` xếp `<aside data-testid="schedule-inspector">` xuống tận cuối trang trên mobile. Khi người dùng bấm vào 1 ô trên bảng lịch, màn hình không tự mở drawer/modal và không cuộn tới Inspector → người dùng tưởng nút bấm không phản hồi.
  - `LiveScheduleWorkspace.vue:186-233`: lịch tháng dùng `grid-cols-7` cố định không đổi breakpoint; ở viewport 360–390px mỗi cột chỉ rộng ~44px, nội dung tên ca + trạng thái + số pet bị cắt cụt.
  - `frontend/src/layouts/AppLayout.vue:69-106`: sidebar nội bộ trên mobile mở toàn bộ danh sách link thành nhiều dòng phía trên `<main>` (đặc biệt Admin có 13 mục menu!), chiếm gần hết màn hình đầu tiên trước khi thấy nội dung.
- **Dependency:** Độc lập (FE).
- **AC:**
  1. Trên mobile (`< lg`), chọn 1 ngày/ca mở **Bottom Sheet / Dialog thao tác** (hoặc dùng chế độ **Danh sách theo ngày — Agenda view** mặc định cho mobile).
  2. Chế độ Tháng trên mobile chỉ hiện chấm trạng thái (xanh = đã duyệt, vàng = chờ duyệt) trong ô ngày, bấm vào ngày hiện chi tiết ca ngay bên dưới.
  3. Menu nội bộ trên mobile gom gọn vào nút Drawer (hamburger) hoặc thanh tab chính 3–4 mục.

#### `S-012` [P2 · Logic/UX] Lọc ngày trên `GET /api/internal/care-tasks` bỏ sót thú cưng Hotel lưu trú từ ngày trước
- **Luồng ảnh hưởng:** Công việc chăm sóc (`StaffCareTasksView`), quan hệ với Hotel nhiều ngày.
- **Evidence (`file:line`):**
  - `backend/src/PetSpa.Api/Services/Care/CareTasksService.cs:37-38`: lọc `tuNgay`/`denNgay` dựa trên `pet.DonDatLich.KhungGio.Ngay` (ngày nhận khách), không xét `pet.DonDatLich.KetThucDuKien` cho pet Hotel đang ở lại nhiều ngày. (Hiện tại `LiveSpaCareTasks.vue` chưa gửi `tuNgay`/`denNgay` nên chưa lộ, nhưng bất kỳ bộ lọc ngày nào thêm vào sau này sẽ làm mất pet Hotel đang lưu trú.)
- **Dependency:** Độc lập.
- **AC:** Nếu có tham số `tuNgay`/`denNgay`, pet Hotel (`LoaiPhongId != null`) đang `IN_PROGRESS` có khoảng lưu trú giao với `[tuNgay, denNgay]` vẫn được trả về.

#### `S-013` [P2 · UX/Data] Đặt ngày nghỉ không tự đóng cờ `MoNhanKhach` trên slot đã tồn tại & thiếu cảnh báo trực lễ cho Hotel
- **Luồng ảnh hưởng:** Admin cấu hình ngày nghỉ; quan hệ ngày nghỉ ↔ Hotel nhiều ngày.
- **Evidence (`file:line`):**
  - `backend/src/PetSpa.Api/Services/Scheduling/CapacityAdminService.cs:429-462` (`SetHolidayAsync`): chỉ thêm bản ghi `NgayNghi`, không cập nhật `MoNhanKhach = false` trên các dòng `KhungGioDatLich` đã tạo sẵn của ngày đó. Dù `SpaCapacityCalculator.cs:67` vẫn chặn booking mới theo `NgayNghi`, trên `SlotGrid.vue:28-34` checkbox `"Nhận khách"` của ngày nghỉ vẫn hiển thị **đang tích chọn** (gây hiểu nhầm cho Admin!).
  - Khi đánh dấu ngày nghỉ nằm giữa kỳ lưu trú của một đơn Hotel nhiều ngày, `SetHolidayAsync` cho phép (đúng nghiệp vụ vì không phải ngày nhận/trả), nhưng không cảnh báo nếu ngày nghỉ đó **chưa có KTV nào đăng ký trực lễ** (`HolidayAllowedAsync`).
- **Dependency:** Độc lập.
- **AC:**
  1. `SlotGrid.vue` hiển thị rõ trạng thái "Đóng do ngày nghỉ" (không hiện checkbox đang bật gây nhầm lẫn).
  2. Khi ngày nghỉ có đơn Hotel lưu trú qua đêm nhưng 0 KTV `APPROVED`, Roster hiển thị cảnh báo `"Cần KTV trực lễ cho Hotel"`.

#### `S-014` [P2 · UX/Consistency] Điều hướng URL `/staff/dashboard` thực chất là Lịch làm việc; fallback giờ Ca Chiều lệch seed
- **Luồng ảnh hưởng:** Staff Workspace navigation & metadata.
- **Evidence (`file:line`):**
  - `frontend/src/router/index.js:54-57, 78`: `/staff/schedule` redirect về `/staff/dashboard`, còn `/staff/dashboard` render `ScheduleWorkspace` ("Lịch làm việc của bạn") trong khi Tổng quan lại nằm ở `/staff/overview`.
  - `frontend/src/components/schedule/LiveScheduleWorkspace.vue:468`: fallback `Ca Chiều` là `13:00:00–17:00:00`, lệch với `DbInitializer.cs:186` (`13:30–17:30`).
- **Dependency:** Độc lập.
- **AC:** Đồng bộ fallback giờ ca với `DbInitializer` (`13:30–17:30`), tải danh sách ca từ `/api/admin/capacity-settings` cho Admin (không phụ thuộc public `booking-options` của riêng ngày hôm nay).

---

### Nhóm 4 — Hardening (P3)

#### `S-015` [P3 · Hardening] `HotelCapacityCalculator` chưa có fallback TimeZone Windows (`SE Asia Standard Time`)
- **Evidence (`file:line`):** `backend/src/PetSpa.Api/Services/HotelCapacityCalculator.cs:10` gọi trực tiếp `TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh")`, khác với `CapacityAdminService.cs:724-728` có fallback `"SE Asia Standard Time"`. (Trên .NET 10 ICU mặc định chạy được, nhưng nên đồng nhất 1 helper `ClinicClock` chung.)
- **AC:** Dùng chung 1 helper múi giờ `Asia/Ho_Chi_Minh` toàn dự án.

---

## 3. Đề xuất Wireframe tối giản (Desktop & Mobile)

Nguyên tắc thiết kế áp dụng từ `impeccable` (Operate mode cho giao diện nội bộ): **1 hệ thống thống nhất, tối đa thông tin hành động ngay trên màn đầu, không lặp bảng, không ẩn lỗi vào prompt native**.

### 3.1. Staff Schedule (`/staff/dashboard` hoặc `/staff/schedule`)

```text
+------------------------------------------------------------------------------+
| LỊCH LÀM VIỆC CỦA BẠN                        [ Tuần | Tháng ]  [ Tải lại ]   |
+------------------------------------------------------------------------------+
| [● ĐANG TRONG CA] Ca Sáng (08:00–12:00) · Hôm nay · 2 pet  [ Mở việc ngay → ]|
| [SẮP TỚI]         Ca Chiều (13:30–17:30) · Hôm nay · 0 pet                   |
| [SẮP TỚI]         Ca Sáng (08:00–12:00) · T2 21/12 · 0 pet                   |
+------------------------------------------------------------------------------+
| Đợt đang mở: [● 21/12 – 27/12 (Đóng 18:00 20/12)]  [ Lịch sử đợt cũ (7) ▾ ] |
+-----------------------------------------------------+------------------------+
| Tuần 21/12 – 27/12        [← Tuần trước] [Hôm nay] [Tuần sau →]  | CHI TIẾT Ô|
|-----------------------------------------------------|------------------------|
| Ca        | T2 21 | T3 22 | T4 23 | T5 24 | ... CN  | T3 22/12 · Ca Sáng     |
| Ca Sáng   | [Đã   | [Chờ  |  +    |  +    |   —     | 08:00 – 12:00          |
| 08:00-12  | duyệt]| duyệt]|       |       | (Nghỉ)  | Trạng thái: Chờ duyệt  |
| Ca Chiều  |  +    | [Đã   |  +    |  +    |   —     | Đợt mở đến: 20/12 18h  |
| 13:30-1730|       | duyệt]|       |       |         |                        |
|           |       |       |       |       |         | [ Hủy yêu cầu ca ]     |
| (Ngày quá khứ tô xám nhạt, khóa bấm đăng ký)        | (hoặc [+ Đăng ký ca])  |
+-----------------------------------------------------+------------------------+
| ▸ Yêu cầu đã từ chối (1)                                                     |
+------------------------------------------------------------------------------+

Mobile (< 1024px):
- Ẩn bảng ngang 7 cột → chuyển sang **Danh sách theo ngày (Agenda)** có thanh chọn nhanh
  T2..CN ở trên; mỗi ngày hiện 2 dòng Ca Sáng / Ca Chiều với nút [Đăng ký] / [Hủy] trực tiếp
  ngay trên dòng (0 lần cuộn ngang, 0 lần tìm Inspector cuối trang).
```

### 3.2. Admin Schedule (`/admin/staff-schedule`) — Gộp 2 bảng thành 1

```text
+------------------------------------------------------------------------------+
| LỊCH LÀM VIỆC NHÂN VIÊN      [+ Mở đợt đăng ký]  [7 ngày | 14 ngày] [Tải lại]|
+------------------------------------------------------------------------------+
| Đợt: [● Đang mở: 21/12–27/12] [Sắp mở: 28/12–03/01]  [Lịch sử đợt cũ (7) ▾]  |
+------------------------------------------------------------------------------+
| [!] THIẾU NGƯỜI (2 ca mở chưa có KTV duyệt): T4 23/12 Ca Chiều · T6 25/12 Sáng|
| [!] TRỰC LỄ HOTEL (1 ngày): CN 27/12 có 2 pet lưu trú, chưa có KTV trực      |
+------------------------------------------------------------------------------+
| Bộ lọc: [Tìm/chọn nhân viên ▾] [Tất cả ca ▾] [Chế độ: Roster ▾ | Theo ca]    |
+-----------------------------------------------------+------------------------+
| Nhân viên      | T2 21   | T3 22   | T4 23 [!] | ...| CHI TIẾT PHÂN CÔNG     |
|----------------|---------|---------|-----------|----| (Mở khi bấm 1 ô/badge) |
| KTV Spa (4 ca) | S [Duyệt| S [OK 2p| —         |    | KTV Spa · T3 22/12     |
|                |  Từ chối| C [OK 0p|           |    | Ca Sáng · Đã duyệt     |
| Lễ tân (3 ca)  | S [OK]  | S [OK]  | S [Chờ]   |    | Đang gán: 2 pet        |
| NV mới (0 ca)  | —       | —       | —         |    | [Điều chuyển] [Hủy ca] |
+-----------------------------------------------------+------------------------+
```

### 3.3. Staff Workspace Overview (`/staff/overview` theo vai trò — 100% Live API)

```text
+------------------------------------------------------------------------------+
| Chào [Tên NV] · [Vai trò] · Hôm nay dd/MM/yyyy        [ Hành động chính → ]  |
+------------------------------------------------------------------------------+
| KPI 1          | KPI 2          | KPI 3          | KPI 4                     |
| (Admin/Lễ tân: Đơn chờ duyệt | Đang tại shop | Sẵn sàng bàn giao | Doanh thu)|
| (KTV Spa:      Chờ làm       | Đang làm      | Tạm dừng          | Sẵn sàng) |
+----------------------------------------+-------------------------------------+
| VIỆC TIẾP THEO (Top 5 cần xử lý)       | CA LÀM HÔM NAY (từ work-schedule)   |
| - Lễ tân: Đơn PENDING cần duyệt /      | ● Đang trong ca: Ca Sáng 08:00-12:00|
|   Đơn CONFIRMED sắp đến check-in /     | ○ Sắp tới: Ca Chiều 13:30-17:30     |
|   Pet READY chờ thanh toán & bàn giao  | [Xem lịch & đăng ký ca →]           |
| - KTV Spa: Pet WAITING/IN_PROGRESS     |                                     |
|   được gán cho mình (từ care-tasks)    |                                     |
+----------------------------------------+-------------------------------------+
```

---

## 4. Phạm vi ưu tiên (14 ngày cuối — 4 thành viên)

| Đợt | Scope (ID) | Ước tính Effort | Giá trị mang lại |
| :--- | :--- | :---: | :--- |
| **Wave 1 (Bắt buộc trước Integration)** | `S-001` (fix BE 403 self-cancel + xUnit test), `S-002` (nối live API cho Overview + mở quyền KTV Spa), `S-003` (nối `GET /api/admin/slots` cho cảnh báo thiếu người Roster) | **1.5–2 ngày-người** | Gỡ 3 blocker vận hành thật; KTV Spa đăng nhập không bị chặn; Staff tự hủy ca được; Admin thấy cảnh báo thiếu người thật. |
| **Wave 2 (Nên làm ngay sau Wave 1)** | `S-004` (tách query UpcomingShifts + badge Đang trong ca), `S-005` (khóa đăng ký ngày quá khứ/ngoài đợt cả FE & BE), `S-006` (gom đợt cũ vào menu), `S-008` (sửa điều kiện Hotel & `SoPetDuocGan`), `S-009` (xử lý `REJECTED` đăng ký lại) | **2–2.5 ngày-người** | Chấm dứt lỗi 409 gây hiểu nhầm, sạch giao diện khi nhiều tuần, đúng nghiệp vụ Hotel nhiều ngày. |
| **Wave 3 (Polish nếu còn thời gian)** | `S-010` (gộp 2 bảng Admin + lọc theo tên + `ConfirmReasonDialog`), `S-011` (mobile agenda/drawer), `S-012`, `S-013`, `S-014`, `S-015` | **2–3 ngày-người** | Trải nghiệm gọn gàng cho demo/chấm bài trên cả desktop và mobile. |

---

## 5. Blocker cần Tech Lead quyết định

1. **B1 — Chính sách Check-in sớm/muộn quanh biên ca (`S-007`):**
   - Hiện `GetAssignmentCandidates` lấy KTV theo ca của booking `(ngay, maCa)` nhưng `CheckInPetAsync` chặn theo `HasCurrentShiftAsync(now)`.
   - **Đề xuất:** Cho phép grace window **15–30 phút trước giờ bắt đầu ca** của booking khi check-in, đồng thời cho Admin quyền override nhất quán ở `ReassignPetAsync`.
2. **B2 — Quyền đọc `GET /api/admin/slots` cho màn Roster (`S-003`):**
   - Hiện `GET /api/admin/slots` yêu cầu `SYSTEM_CONFIG`, trong khi màn `/admin/staff-schedule` kiểm tra `SCHEDULE_APPROVE`.
   - **Đề xuất:** Cho phép `GET /api/admin/slots` chấp nhận `SYSTEM_CONFIG || SCHEDULE_APPROVE` (chỉ đọc) để Admin quản lý lịch luôn thấy được trạng thái mở ca & cảnh báo thiếu người.
3. **B3 — Hồi phục sau khi đăng ký ca bị `REJECTED` (`S-009`):**
   - Hiện unique index `(nhan_vien_id, ngay, ca_lam_viec_id)` + `ConflictsAsync` khóa vĩnh viễn ô đã bị từ chối.
   - **Đề xuất:** Cho phép `RegisterAsync` chuyển bản ghi `REJECTED` về `PENDING` (ghi `AuditLog`) nếu đợt đăng ký vẫn đang mở; không cần đổi schema DB.
4. **B4 — Phạm vi sửa `OverviewWorkspace.vue` (`S-002`):**
   - Chốt có giữ route `/staff/overview` cho cả Lễ tân và KTV Spa (bỏ yêu cầu `BOOKING_READ` trên route, hiển thị nội dung theo quyền) hay điều hướng mặc định KTV Spa thẳng sang `/staff/care-tasks`.
   - **Đề xuất:** Mở `/staff/overview` cho mọi `STAFF` active (chỉ cần đăng nhập) và phân nhánh 2 API thật: Lễ tân gọi `GET /api/internal/overview` + `bookings`, KTV Spa gọi `GET /api/internal/care-tasks`, cả hai cùng gọi `GET /api/internal/work-schedule` cho hộp "Ca làm hôm nay".
