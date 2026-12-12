# Sprint 3 — Enterprise readiness — Implementation plan

**Spec:** [2026-12-03-sprint3-enterprise-readiness-design.md](../specs/2026-12-03-sprint3-enterprise-readiness-design.md) · **Quyết định:** D21–D25
**Branch tích hợp:** `feat/sprint3-enterprise-readiness` (worktree `.claude/worktrees/sprint3-enterprise`). Mỗi issue bên dưới = 1 nhánh con + 1 PR vào branch tích hợp.
**Thời hạn:** 2–4 tuần (D24). Wave 1 ≈ tuần 1–2, Wave 2 ≈ tuần 3, Wave 3 nếu còn thời gian.

## Quy ước chung

- **TDD:** viết test xUnit/Vitest theo AC của spec trước, xác nhận test fail đúng lý do, rồi mới implement.
- **Lệnh kiểm tra mỗi issue:**
  - Backend: `dotnet test backend/PetSpa.sln`
  - Frontend: `npm --prefix frontend test` và `npm --prefix frontend run build`
- **Transaction:** thứ tự khóa giữ nguyên theo `system-design.md` mục 5. Insert `email_outbox` là bước cuối trong transaction (không khóa thêm).
- **File dùng chung** (tránh conflict, theo EGM delta M10):
  - `docs/design/api-contract.md`:
    - S3-00 tạo sẵn khung cho tất cả route mới. **Tiêu chí xong:** registry có đủ hàng E65–E72 (method, path, quyền — `REPORT_READ` cho E69–E72 —, tên DTO, trạng thái "planned"); mục 1 có mã lỗi mới, thứ tự lỗi báo cáo và ngoại lệ 92 ngày; mục 4 có quy ước `PhoneMask`.
    - Mỗi PR sau chỉ điền chi tiết vào dòng của route mình làm.
    - Tổng số operation ở mục 7 **không** sửa trong từng PR; TV1 cập nhật bằng một commit riêng trên nhánh tích hợp sau mỗi đợt merge.
  - `Program.cs`: mỗi module đăng ký qua extension method riêng trong `Extensions/`, nên mỗi PR chỉ thêm 1–2 dòng vào `Program.cs`.
    - `AddNotificationOutbox` (N1, `Extensions/NotificationExtensions.cs`).
    - `AddPublicBookingRateLimiting` (R2, `Extensions/RateLimitingExtensions.cs`) **cộng** `app.UseRateLimiter()` trong pipeline, tức 2 dòng. Limiter bật/tắt bằng cấu hình `RateLimiting:Enabled` (`appsettings.Testing.json` đặt `false`; test riêng của R2 bật lại).
    - `AddReporting` (A2, `Extensions/ReportingExtensions.cs`). B1, B2, B4, B5 đăng ký service mới **trong** `AddReporting`, không sửa `Program.cs`.
  - `frontend/src/router/index.js` và menu `layouts/AppLayout.vue`: mỗi PR chỉ thêm route/mục menu của mình, ở cuối nhóm Admin/Staff tương ứng. Các PR chạm hai file này: U2, U3, B3, C4 (Wave 2); O1, V1, V2 (Wave 3). B4/B5 chỉ thêm tab trong `/admin/reports`, không thêm route.
- **Quyền sở hữu field `BookingPet`/`CareTasksService`** (theo EGM delta B6):
  - S3-R1 thêm `canhBao`.
  - S3-U1 thêm các field còn lại của R5.4.
  - S3-R1 merge trước phần backend của S3-U1.

- **Correction 12/12/2026:** giữ integration theo plan; FF tới origin/develop đã kiểm tra ancestry, không reset/force hoặc mất code local. Execution hiện dùng 79f7b67 (đích FF), remote integration đã fast-forward cb21909→79f7b67 ngày 12/12/2026; PR task tiếp tục vào integration. Xem [correction plan](2026-12-12-sprint3-integration-corrections-plan.md).
- **Gate tách riêng:** Fix verified yêu cầu targeted GREEN và không regression mới; Merge eligible cần full checks xanh/review/ủy quyền hoặc ngoại lệ cụ thể PR/SHA được duyệt; S3-W1 accepted còn toàn bộ prerequisite, AC6.1 Lighthouse, AC4.5 roster, demo/traceability. Baseline 17 fail không tự miễn gate merge/W1.
- **Handoff:** R1 viết contract/privacy tests trước bàn giao (không chờ U0); U0 bàn giao props/slots/shared tests độc lập; U3 integration/smoke chờ cả hai. Fixture UI pass chưa đóng U3 risk; canhBao Care vẫn thuộc R1. C1 giữ Wave 2, các correction không kéo C2/C3/C4 vào W1.
## Phụ thuộc

```mermaid
flowchart LR
  S0[S3-00 Schema amendment] --> N1[S3-N1 Outbox core]
  N1 --> N2[S3-N2 Event wiring]
  N1 --> N3[S3-N3 Reminder]
  S0 --> R1[S3-R1 Risk backend]
  R1 --> R2[S3-R2 Anti-spam]
  R2 -. cùng BookingCreateService .-> N2
  S0 --> A1[S3-A1 Assignment scoring]
  A1 --> A2[S3-A2 KPI E69]
  U0[S3-U0 UI foundation] --> U1[S3-U1 Care board]
  R1 --> U1
  U0 --> U2[S3-U2 Calendar & roster]
  A2 --> U2
  U0 --> U3[S3-U3 Risk/assign/KPI UI]
  R1 --> U3
  A1 --> U3
  A2 --> U3
  S0 --> C1[S3-C1 Catalog admin]
  S0 --> C2[S3-C2 Capacity admin]
  A2 --> C3[S3-C3 Overview]
  C1 --> C4[S3-C4 Admin UI]
  C2 --> C4
  U0 --> C4
  A2 --> B1[S3-B1 Revenue report]
  B1 --> B2[S3-B2 Operations report]
  B1 --> B3[S3-B3 Reports UI]
  U0 --> B3
  A2 --> B4[S3-B4 KPI trends]
  B1 --> B4
  B3 --> B4
  B1 --> B5[S3-B5 Customers report]
  B3 --> B5
  R1 --> B5
```

**Cách đọc các cạnh phụ thuộc:**
- **`R1 → U1`:** chỉ phần backend `canhBao` cần R1. Phần giao diện của U1 làm song song được, dùng fixture.
- **`A2 → U2`:** U2 dựng lịch bằng fixture có sẵn `soPetDuocGan`. Chỉ phần nối API thật mới cần chờ A2 merge.
- **`B1 → B3`:** B3 bắt đầu ngay khi DTO của E70 đã chốt trong api-contract, không cần chờ B1 merge.
- **`B2 → B3`:** không có cạnh này. Tab Vận hành được nối vào B3 khi B2 xong.
- **`R2 ⇢ N2`** (nét đứt): không phải phụ thuộc dữ liệu, chỉ là thứ tự sửa `BookingCreateService` (cùng TV2).
- **Không vẽ:** S3-W1 chạy sau mọi issue Wave 1, S3-W2 sau mọi issue Wave 2. Ở Wave 3, O1 và O2 cần N1; P1, X1, V1, V2 độc lập (xem bảng Wave 3).

Ngay sau S3-00 có thể làm song song các nhánh Notification (N*), Risk (R*) và Assignment (A*). S3-U0 không cần S3-00 nên bắt đầu được từ đầu.

## Wave 1 — góp ý giảng viên

| Issue | Nội dung | File/khu vực chính | Kiểm chứng (AC) | Ước lượng |
|---|---|---|---|---|
| **S3-00** Schema amendment | Làm theo Schema Amendment Protocol (sprint-1-core-plan mục 5.1):<br>• entity `EmailOutbox` + config (DDL và partial unique index ở spec M1);<br>• 4 cột risk ở `KhachHang` (spec §5);<br>• seed quyền `CUSTOMER_RISK_MANAGE`, `REPORT_READ` và config `CUSTOMER_RISK_THRESHOLD=2`, ở cả `DbInitializer` lẫn migration (SQL idempotent cho Production);<br>• 1 migration `Sprint3EnterpriseReadiness`;<br>• `system-design.md`: ERD 4.11 + dictionary, 33 → 34 bảng;<br>• khung api-contract (xem Quy ước) | `PetSpa.Core/Entities`, `Data/Configurations`, `Migrations`, `DbInitializer`, `docs/design/system-design.md`, `docs/design/api-contract.md` | Cập nhật `DatabaseModelTests`, `SeedDataTests`; migration apply được trên DB test | 0,5 ngày |
| **S3-N1** Outbox core | • `IEmailOutbox.Enqueue`;<br>• `EmailOutboxWorker`: SKIP LOCKED, backoff, chuyển DEAD + log `EmailOutboxDead`, crash recovery, cập nhật `emailDelivery` theo R1.4;<br>• `EmailTemplateRenderer` (HTML + text);<br>• cờ `EmailOutbox:WorkerEnabled`;<br>• `AddNotificationOutbox` | `Services/Notification/*`, `Program.cs` (1 dòng) | AC1.4, AC1.5, AC1.6, AC1.9; phần enqueue không gọi SMTP của AC1.10 | 1,5 ngày |
| **S3-N2** Event wiring | • Chuyển 4 email cũ sang outbox;<br>• thêm RESCHEDULED;<br>• thêm CANCELLED (E09/E12/no-show/deposit expiry);<br>• thêm SERVICES_CHANGED (E20/E21/E22/E47), dồn trong 10 phút;<br>• `emailDelivery=QUEUED`;<br>• sửa đoạn M2-14 trong api-contract | `BookingCreateService`, `BookingManagementService`, `TrackingService`, `DepositService`, `DepositExpiryService`, `ExtraChargeService`, `CareService` | AC1.1, AC1.2, AC1.3, AC1.8, AC1.10 (E04 trả 201 + QUEUED, request không gọi SMTP); sửa các test hiện có đang assert `SENT/FAILED` | 1,5 ngày |
| **S3-N3** Reminder | `ReminderScheduler` chạy mỗi 15 phút (REMINDER_24H, dedupe theo booking + ngày + ca) | `Services/Notification` | AC1.7 | 0,5 ngày |
| **S3-R1** Risk backend | • E67, E68 (`requestId`);<br>• `canhBao` trong E05/E06/E10a/E10b và E38 nội bộ (**sở hữu** field `canhBao` của `BookingPet`);<br>• E04 chặn khách BLOCKED bằng `403 BOOKING_NOT_ALLOWED`;<br>• ghi audit log | `Services/Booking/CustomerRiskService.cs`, `CustomersController`, `BookingCreateService`, `DTOs/Care/BookingPet.cs` (chỉ `canhBao`), `CareTasksService` (chỉ projection `canhBao`) | AC2.1–AC2.5 | 1,5 ngày |
| **S3-R2** Anti-spam | • Rate limiter theo IP cho E04/E50;<br>• tối đa 3 đơn PENDING/SĐT, vượt ⇒ `429 TOO_MANY_PENDING` (chỉ Public);<br>• `AddPublicBookingRateLimiting` | `Program.cs` (2 dòng), `Extensions/RateLimitingExtensions.cs`, `appsettings.Testing.json`, `BookingCreateService` | AC2.6, AC2.7; limiter tắt bằng `RateLimiting:Enabled=false` ở `Testing` | 0,5 ngày |
| **S3-A1** Assignment scoring | • Mở rộng E14: `taiViec`, `diemGoiY`, `lyDo`, `laGoiY`;<br>• lớp thuần `AssignmentScoring` (hằng số đặt trong code) | `CheckinService.GetAssignmentCandidatesAsync`, `Services/Care/AssignmentScoring.cs`, DTO `AssignmentCandidate` | AC3.1–AC3.5 (viết unit test bảng ví dụ trước) | 1 ngày |
| **S3-A2** KPI | • E69 `/api/admin/reports/staff-kpi` (R3.6): helper `ReportPeriod` (parse `yyyy-MM-dd` bằng `TryParseExact`, thứ tự lỗi R7.0, gom kỳ; giờ VN dùng lại `CareOperation.HcmDate`), `ReportsController`, `AddReporting`;<br>• E27 thêm `soPetDuocGan` | `Services/Reporting/{ReportPeriod,StaffKpiService}.cs`, `Controllers/ReportsController.cs`, `DTOs/Reporting/*`, `WorkScheduleService` | AC3.6, AC4.2, phần E69 của AC7.1 | 1,5 ngày |
| **S3-U0** UI foundation | • `utils/formatters.js` thành map nhãn duy nhất cho mọi enum;<br>• `StatusBadge`, `EmptyState`, `LoadingState`, `ErrorState`, dialog lý do;<br>• thay enum thô ở các màn live **trừ** Care và Schedule (U1/U2 tự thay) | `frontend/src/utils/formatters.js`, `components/shared/*` | AC6.2–AC6.4 | 1 ngày |
| **S3-U1** Care board | • Bảng theo trạng thái + chế độ danh sách;<br>• thẻ pet theo R5.2, bỏ ID, render badge cảnh báo trên thẻ;<br>• backend: các field R5.4 **trừ** `canhBao`;<br>• bám theo mockup `docs/design/mockups/2026-12-10-sprint3-care-flow.html` | Tách `LiveSpaCareTasks.vue` thành `care/CareBoard.vue` và `care/CarePetCard.vue`; `DTOs/Care/BookingPet.cs`, `CareTasksService` | AC5.1–AC5.4 | 2 ngày |
| **S3-U2** Calendar & roster | • "Lịch của tôi" dạng tuần/tháng, thẻ "Ca sắp tới";<br>• roster Admin + duyệt nhanh;<br>• dùng fixture `soPetDuocGan` cho tới khi A2 merge | `components/schedule/*`, `views/admin/AdminStaffScheduleView.vue`, `views/staff/StaffMyScheduleView.vue`, `router/index.js` | AC4.1, AC4.3–AC4.5 | 2 ngày |
| **S3-U3** Risk/assign/KPI UI | • Badge cảnh báo ở booking và lookup (**không** ở Care — thuộc U1);<br>• màn Admin "Khách cần lưu ý" (FLAGGED/SUGGESTED, dialog gắn/gỡ có lý do);<br>• dropdown phân công hiện tải + đề xuất (R3.5);<br>• màn KPI | `views/admin/AdminCustomerRiskView.vue`, `views/admin/AdminStaffKpiView.vue`, `components/booking/*`, `components/care/AssigneeSelect.vue` (gắn vào form check-in và form "Đổi KTV" trong `components/booking/LiveSpaBookingDetail.vue`, **không** chạm `LiveSpaCareTasks.vue` của U1), `services/api/bookingService.js`, `services/api/staffService.js`, `router/index.js`, `layouts/AppLayout.vue` (menu) | Vitest component; demo kịch bản | 2 ngày |
| **S3-W1** Wave 1 verify | • Chạy full test;<br>• Lighthouse a11y (AC6.1);<br>• đo roster (AC4.5);<br>• cập nhật demo scenarios và traceability | `docs/plans/…demo-scenarios`, `docs/design/requirements-traceability.md` | Báo cáo kết quả lệnh đã chạy thật | 0,5 ngày |

Tổng Wave 1 ≈ 16 ngày-người. Có **hai chuỗi dài gần bằng nhau**:
- TV4: U0 → U1 → U2 ≈ 5 ngày code;
- TV3: chờ S3-00 (0,5) → A1 (1) → A2 (1,5) → U3 (2) ≈ 5 ngày; U3 còn cần A2 merge và TV4 review.

Cộng thời gian review, Wave 1 cần khoảng 6–7 ngày làm việc. Mốc "cuối tuần 2" để phần chênh còn lại (≈ 3 ngày) làm đệm cho review, sửa lỗi và S3-W1.

## Wave 2 — vận hành + báo cáo (D24, D25)

| Issue | Op / nội dung | File/khu vực chính | AC / ghi chú | Ước lượng |
|---|---|---|---|---|
| **S3-C1** Catalog admin | E30a/b, E31a/b, E32 | `Services/Catalog/*`, `Controllers/Admin*` | Giá đủ 4 size; active invariant, composition concurrency/audit/replay và audit legacy theo correction; E32 giữ giá snapshot/quyết định check-in | 1,5 ngày |
| **S3-C2** Capacity admin | E33, E34a/b/c, E56 | `Services/Scheduling/*` | Không giảm công suất xuống dưới số đã đặt chỗ; ngày nghỉ theo D17 | 1,5 ngày |
| **S3-C3** Overview | E37 `GET /api/internal/overview` (controller mới, code chưa có) | `Controllers/OverviewController.cs`, `Services/Overview/OverviewService.cs`, `DTOs/Overview*` | Aggregate nhẹ; gọi `StaffKpiService.ComputeAsync(tuNgay, denNgay)` mà A2 để `public` trong `Services/Reporting` | 0,5 ngày |
| **S3-C4** Admin UI | Màn Services, Shifts-Slots, Settings chạy với dữ liệu thật | `views/admin/AdminServicesView.vue`, `AdminShiftsSlotsView.vue`, `AdminSettingsView.vue`, `router/index.js` | Thay mock hiện có | 2 ngày |
| **S3-B1** Báo cáo doanh thu | E70 (R7.0, R7.1); dùng lại `ReportPeriod` | `Services/Reporting/RevenueReportService.cs`, `DTOs/Reporting/*`, `ReportsController` | AC7.1–AC7.3 | 1 ngày |
| **S3-B2** Báo cáo vận hành | E71 (R7.2) | `Services/Reporting/OperationsReportService.cs`, `DTOs/Reporting/Operations*`, action trong `ReportsController`, đăng ký trong `AddReporting` | AC7.1, AC7.4 | 1 ngày |
| **S3-B3** Màn Báo cáo | • Thêm `chart.js` (TV1 duyệt dependency);<br>• route `/admin/reports` import động;<br>• tab Doanh thu + Vận hành;<br>• bộ lọc/preset, `MetricCard`, bảng số liệu, CSV;<br>• link từ `AdminFinanceView` | `frontend/package.json`, `views/admin/AdminReportsView.vue`, `components/reports/*`, `utils/csv.js`, `services/api/reportService.js`, `router/index.js`, `layouts/AppLayout.vue` (menu "Báo cáo"), `views/admin/AdminFinanceView.vue` | AC7.7, AC7.8 | 2 ngày |
| **S3-W2** Wave 2 verify | Full test, đo AC7.9, cập nhật demo + traceability | docs | Báo cáo kết quả lệnh đã chạy thật | 0,5 ngày |

Wave 2 ≈ 10 ngày-người; báo cáo chiếm 4 ngày (B1 + B2 + B3), cộng 0,5 ngày verify.

**Bàn giao B3 giữa TV3 và TV4:** Wave 2 lệch tải (TV3 4 ngày, TV4 2 ngày). TV3 dựng vỏ B3 (route, bộ lọc, `utils/csv.js`, `reportApi.js`). Khi xong C4, TV4 nhận tab Vận hành (biểu đồ + heatmap CSS grid) trên nhánh của B3, theo DTO E71 đã chốt trong api-contract.

## Wave 3 — nếu kịp

| Issue | Nội dung | Phụ thuộc | Người nhận | Ước lượng |
|---|---|---|---|---|
| **S3-B4** KPI nâng cao | E69 + `nhom`; tab KPI so sánh nhân viên (`components/reports/*`) | A2, B1, B3 | TV3 | 1,5 ngày |
| **S3-B5** Báo cáo khách hàng | E72 + tab Khách hàng (`Services/Reporting/CustomerReportService.cs`) | B1, B3, R1 | TV3 | 1,5 ngày |
| **S3-O1** Outbox admin | E65/E66 + màn Admin outbox; dọn outbox > 90 ngày | N1 | TV1 | 1,5 ngày |
| **S3-P1** Permissions/role | E53/E60 | — | TV1 | 1 ngày |
| **S3-O2** OTP & tracking | E39–E41 (OTP, gửi qua outbox M1), E51 | N1 | TV2 | 2 ngày |
| **S3-X1** Op còn lại | E57–E59, E63 | — | TV2 | 1,5 ngày |
| **S3-V1** Review | E35/E36 (backend + UI) | — | TV4 | 2 ngày |
| **S3-V2** Photo exception | E52 | — | TV4 | 1 ngày |

Mục nào không kịp thì ghi follow-up trong traceability, không dựng mock giả live.

## Phân công 4 thành viên

**TV1 = Tuấn (Tech Lead).** Ba vị trí TV2–TV4 để thành viên tự chọn sau. Khi có người nhận, cập nhật tên ở đây và trong [sheet phân công (tab "Trang tính3")](https://docs.google.com/spreadsheets/d/19y7AzsabDVnRx_IAzKzbud2QaTdSJokjW5wBLknLJ8c/edit?gid=900626493#gid=900626493). Việc được chia theo **luồng dọc**: mỗi người giữ một nhóm service/file để hạn chế conflict.

| Thành viên | Vai trò | Wave 1 | Wave 2 | Wave 3 | Code W1 / W2 / W3 |
|---|---|---|---|---|---|
| **TV1 — Tuấn (Tech Lead)** | Kiến trúc, schema, merge | S3-00, S3-N1, S3-W1 | S3-C3, S3-W2 | S3-O1, S3-P1 | 2,5 / 1 / 2,5 ngày + review |
| **TV2 — Backend nghiệp vụ** | Booking, Notification | S3-R1, S3-R2 (làm trước, trong lúc chờ N1) → S3-N2, S3-N3 | S3-C1, S3-C2 | S3-O2, S3-X1 | 4 / 3 / 3,5 ngày |
| **TV3 — Fullstack Care/Báo cáo** | Phân công, KPI, báo cáo | S3-A1, S3-A2, S3-U3 | S3-B1, S3-B2, S3-B3 | S3-B4, S3-B5 | 4,5 / 4 / 3 ngày |
| **TV4 — Frontend/UI** | UI nền, care board, lịch | S3-U0 (ngày 1), S3-U1, S3-U2 | S3-C4 | S3-V1, S3-V2 | 5 / 2 / 3 ngày |

**Lý do chia như vậy:**
- `BookingCreateService` bị S3-N2, S3-R1, S3-R2 cùng sửa ⇒ giao cả ba cho TV2.
- Báo cáo B1–B5 dùng lại `ReportPeriod` và `ReportsController` từ S3-A2 ⇒ giao cho TV3.
- TV1 code ít nhất vì còn review nhiều PR và giữ nhánh schema.
- TV4 làm S3-U0 trước tiên vì U1, U2, U3, B3, C4 đều dùng component của U0.
- Wave 2: TV4 ít code hơn nên nhận tab Vận hành của B3 (xem "Bàn giao B3") và Lighthouse/a11y cho S3-W2.
- Wave 3 ≈ 12 ngày-người.

**Ma trận review** (1 người duyệt chéo cho mỗi phần; PR có cả backend lẫn frontend thì mỗi phần một người). TV1 merge khi `dotnet test` và `npm test`/`build` xanh; TV2 merge thay khi TV1 vắng. **SLA duyệt:** ≤ 4 giờ làm việc kể từ khi PR sẵn sàng, để TV1 không thành nút thắt.

| Tác giả → | Người duyệt |
|---|---|
| TV1 (S3-00) | TV2 + TV3 (≥ 2 theo Schema Amendment Protocol) |
| TV1 (N1, C3, O1, P1) | TV2 |
| TV1 (W1, W2 — chỉ docs/kết quả lệnh) | TV3 |
| TV2 (R1, R2) | TV3 |
| TV2 (N2, N3, C1, C2, O2, X1) | TV1 (người viết N1) |
| TV3 backend (A1, A2, B1, B2, B4, B5) | TV2 |
| TV3 frontend (U3, B3, tab B4/B5) | TV4 |
| TV4 frontend (U0, U1, U2, C4, UI của V1/V2) | TV1 |
| TV4 backend (phần backend của U1, V1, V2) | TV2 (người sở hữu `BookingPet.canhBao`) |

Số PR mỗi người phải review ở Wave 1 (tính cả W1): TV1 = 5 (N2, N3, U0, U1, U2), TV2 = 5 (S3-00, N1, A1, A2, backend U1), TV3 = 4 (S3-00, R1, R2, W1), TV4 = 1 (U3). TV4 review ít ở Wave 1 vì đang ở chuỗi dài nhất. PR thêm `chart.js` (S3-B3) cần thêm TV1 duyệt phần dependency.

**Mốc đồng bộ** (đã tính thời gian review):
- **Ngày 1 (muộn nhất giữa ngày 2):** merge S3-00 (gồm khung api-contract), khi đủ 2 approve.
- **Ngày 1–2:** merge S3-U0. TV4 bắt đầu U1/U2 từ nhánh U0 trước khi U0 merge, rồi rebase.
- **Ngày 2–3:** merge S3-R1, sau đó nối phần backend của S3-U1.
- **Ngày 3:** merge S3-N1, sau đó TV2 làm S3-N2. Khoảng trống ~0,5 ngày giữa R2 và N1, TV2 dùng để review A1 và viết trước test của N2.
- **Ngày 3,5–4:** merge S3-A2, sau đó TV4 nối `soPetDuocGan` thật cho S3-U2 và TV3 nối E69 thật cho U3.
- **Cuối tuần 2:** S3-W1.
- **Cuối tuần 3:** S3-W2.

## Rủi ro kế hoạch

- S3-N2 sửa nhiều service đã có test ⇒ làm sau S3-N1, chạy full suite trước khi mở PR.
- S3-00 phải merge đầu tiên vào branch tích hợp để các nhánh con rebase.
- Nếu tuần 2 kết thúc mà Wave 1 chưa xong: cắt màn KPI (giữ E69) và chế độ tháng của "Lịch của tôi" trước.
- Nếu tuần 3 chật: giữ S3-B1 + tab Doanh thu; dời S3-B2 sang Wave 3 trước khi cắt C1–C4 (cấu hình vận hành quan trọng hơn biểu đồ).
- S3-00 theo Schema Amendment Protocol cần ≥ 2 approve — xếp người review sớm để không chặn các nhánh còn lại.
