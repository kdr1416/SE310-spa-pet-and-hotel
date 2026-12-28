# Traceability M2 — PetSpa & Hotel

**Phiên bản:** 1.0 — APPROVED (M2-15), 03/11/2026. Mapping phương án [API](api-contract.md) và [thiết kế](system-design.md); không chứng minh code/tests đã tồn tại. SRS v3.0, FR01 và M2-01–M2-15 là baseline. UC19B/UC23B giữ mã nhánh gốc, không dùng số lượng tiêu đề để tự suy ra scope mới.

## 1. Từng operation và kiểm chứng

| Operation | UC/Extension | Module | Bảng chính | Kiểm chứng cần có |
|---|---|---|---|---|
| E01 | FR01 | Identity | nhan_vien/quyen, otp_challenge, bao_ve_tracking | M2-T04 |
| E02 | UC10 | Booking | khach_hang/thu_cung, don_dat_lich/chi_tiet_don, reservation | M2-T01 |
| E03 | UC14 | Booking | khach_hang/thu_cung, don_dat_lich/chi_tiet_don, reservation | M2-T01 |
| E04 | UC14 | Booking | khach_hang/thu_cung, don_dat_lich/chi_tiet_don, reservation | M2-T01 |
| E05 | UC14 | Booking | khach_hang/thu_cung, don_dat_lich/chi_tiet_don, reservation | M2-T01 |
| E06 | UC02/07 | Booking | khach_hang/thu_cung, don_dat_lich/chi_tiet_don, reservation | M2-T01 |
| E07 | UC08 | Booking | khach_hang/thu_cung, don_dat_lich/chi_tiet_don, reservation | M2-T01 |
| E08 | UC15/26/34 | Booking | khach_hang/thu_cung, don_dat_lich/chi_tiet_don, reservation | M2-T01 |
| E09 | UC19 | Booking | khach_hang/thu_cung, don_dat_lich/chi_tiet_don, reservation | M2-T01 |
| E10a | UC16 | Booking | khach_hang/thu_cung, don_dat_lich/chi_tiet_don, reservation | M2-T01 |
| E10b | UC16 | Booking | khach_hang/thu_cung, don_dat_lich/chi_tiet_don, reservation | M2-T01 |
| E11 | UC17 | Booking | khach_hang/thu_cung, don_dat_lich/chi_tiet_don, reservation | M2-T01 |
| E12 | UC17/19 | Booking | khach_hang/thu_cung, don_dat_lich/chi_tiet_don, reservation | M2-T01 |
| E13 | UC18 | Booking | khach_hang/thu_cung, don_dat_lich/chi_tiet_don, reservation | M2-T01 |
| E14 | UC23B | Booking | khach_hang/thu_cung, don_dat_lich/chi_tiet_don, reservation | M2-T01 |
| E15 | UC23 | Care | chi_tiet_don, nhat_ky_cham_soc, dịch vụ/thành phần | M2-T05 |
| E16 | UC23B | Care | chi_tiet_don, nhat_ky_cham_soc, dịch vụ/thành phần | M2-T05 |
| E17 | UC24 | Care | chi_tiet_don, nhat_ky_cham_soc, dịch vụ/thành phần | M2-T05 |
| E18 | UC25 | Care | chi_tiet_don, nhat_ky_cham_soc, dịch vụ/thành phần | M2-T05 |
| E19 | UC30 | Care | chi_tiet_don, nhat_ky_cham_soc, dịch vụ/thành phần | M2-T05 |
| E20 | UC32 | Billing/Care | dịch vụ/giá, hoa_don/ct_hoa_don, thu/cọc/hoàn, audit | M2-T02/M2-T06 |
| E21 | UC24/32 | Billing/Care | dịch vụ/giá, hoa_don/ct_hoa_don, thu/cọc/hoàn, audit | M2-T02/M2-T06 |
| E22a | UC32 | Billing/Care | dịch vụ/giá, hoa_don/ct_hoa_don, thu/cọc/hoàn, audit | M2-T02/M2-T06 |
| E22b | UC32 | Billing/Care | dịch vụ/giá, hoa_don/ct_hoa_don, thu/cọc/hoàn, audit | M2-T02/M2-T06 |
| E22c | UC32 | Billing/Care | dịch vụ/giá, hoa_don/ct_hoa_don, thu/cọc/hoàn, audit | M2-T02/M2-T06 |
| E23 | UC31 | Billing/Care | dịch vụ/giá, hoa_don/ct_hoa_don, thu/cọc/hoàn, audit | M2-T02/M2-T06 |
| E24 | UC34 | Billing/Care | dịch vụ/giá, hoa_don/ct_hoa_don, thu/cọc/hoàn, audit | M2-T02/M2-T06 |
| E25 | UC31 | Billing/Care | dịch vụ/giá, hoa_don/ct_hoa_don, thu/cọc/hoàn, audit | M2-T02/M2-T06 |
| E26 | UC35 | Billing/Care | dịch vụ/giá, hoa_don/ct_hoa_don, thu/cọc/hoàn, audit | M2-T02/M2-T06 |
| E27 | UC53 | Scheduling/Billing | ca/đăng ký, phòng, cấu hình/giá | M2-T03 |
| E28 | UC41 | Scheduling/Billing | ca/đăng ký, phòng, cấu hình/giá | M2-T03 |
| E29 | UC50 | Scheduling/Billing | ca/đăng ký, phòng, cấu hình/giá | M2-T03 |
| E30a | UC11 | Billing/Care | dịch vụ/giá, hoa_don/ct_hoa_don, thu/cọc/hoàn, audit | M2-T02/M2-T06 |
| E30b | UC12 | Billing/Care | dịch vụ/giá, hoa_don/ct_hoa_don, thu/cọc/hoàn, audit | M2-T02/M2-T06 |
| E31a | UC11 | Billing/Care | dịch vụ/giá, hoa_don/ct_hoa_don, thu/cọc/hoàn, audit | M2-T02/M2-T06 |
| E31b | UC12 | Billing/Care | dịch vụ/giá, hoa_don/ct_hoa_don, thu/cọc/hoàn, audit | M2-T02/M2-T06 |
| E32 | UC64 | Scheduling/Billing | ca/đăng ký, phòng, cấu hình/giá | M2-T03 |
| E33 | UC64 | Scheduling/Billing | ca/đăng ký, phòng, cấu hình/giá | M2-T03 |
| E34a | UC64 | Scheduling/Billing | ca/đăng ký, phòng, cấu hình/giá | M2-T03 |
| E34b | UC64.1 | Scheduling/Billing | ca/đăng ký, phòng, cấu hình/giá | M2-T03 |
| E34c | UC64.2 | Scheduling/Billing | ca/đăng ký, phòng, cấu hình/giá | M2-T03 |
| E35 | UC56 | Billing/Care | dịch vụ/giá, hoa_don/ct_hoa_don, thu/cọc/hoàn, audit | M2-T02/M2-T06 |
| E36 | UC56 | Billing/Care | dịch vụ/giá, hoa_don/ct_hoa_don, thu/cọc/hoàn, audit | M2-T02/M2-T06 |
| E37 | UC16/35 | Booking | khach_hang/thu_cung, don_dat_lich/chi_tiet_don, reservation | M2-T01 |
| E38 | UC53 | Care | chi_tiet_don, nhat_ky_cham_soc, dịch vụ/thành phần | M2-T05 |
| E39 | UC14/OTP | Identity | nhan_vien/quyen, otp_challenge, bao_ve_tracking | M2-T04 |
| E40 | UC14/OTP | Identity | nhan_vien/quyen, otp_challenge, bao_ve_tracking | M2-T04 |
| E41 | UC07/14 | Identity | nhan_vien/quyen, otp_challenge, bao_ve_tracking | M2-T04 |
| E42 | Cọc | Billing/Care | dịch vụ/giá, hoa_don/ct_hoa_don, thu/cọc/hoàn, audit | M2-T02/M2-T06 |
| E43 | Cọc | Billing/Care | dịch vụ/giá, hoa_don/ct_hoa_don, thu/cọc/hoàn, audit | M2-T02/M2-T06 |
| E44 | Hoàn cọc | Billing/Care | dịch vụ/giá, hoa_don/ct_hoa_don, thu/cọc/hoàn, audit | M2-T02/M2-T06 |
| E45 | Hoàn cọc | Billing/Care | dịch vụ/giá, hoa_don/ct_hoa_don, thu/cọc/hoàn, audit | M2-T02/M2-T06 |
| E46 | Hoàn cọc | Billing/Care | dịch vụ/giá, hoa_don/ct_hoa_don, thu/cọc/hoàn, audit | M2-T02/M2-T06 |
| E47 | UC19B | Billing/Care | dịch vụ/giá, hoa_don/ct_hoa_don, thu/cọc/hoàn, audit | M2-T02/M2-T06 |
| E48 | UC30 | Care | chi_tiet_don, nhat_ky_cham_soc, dịch vụ/thành phần | M2-T05 |
| E49 | UC19B | Care | chi_tiet_don, nhat_ky_cham_soc, dịch vụ/thành phần | M2-T05 |
| E50 | UC15/D19 | Identity | nhan_vien/quyen, otp_challenge, bao_ve_tracking | M2-T04 |
| E51 | UC15 | Identity | nhan_vien/quyen, otp_challenge, bao_ve_tracking | M2-T04 |
| E52 | UC24 | Care | chi_tiet_don, nhat_ky_cham_soc, dịch vụ/thành phần | M2-T05 |
| E53 | FR01 | Identity | nhan_vien/quyen, otp_challenge, bao_ve_tracking | M2-T04 |
| E54 | UC41 | Scheduling/Billing | ca/đăng ký, phòng, cấu hình/giá | M2-T03 |
| E55 | UC50 | Scheduling/Billing | ca/đăng ký, phòng, cấu hình/giá | M2-T03 |
| E56 | UC64.4 | Scheduling/Billing | ca/đăng ký, phòng, cấu hình/giá | M2-T03 |
| E57 | Extension | Scheduling/Billing | ca/đăng ký, phòng, cấu hình/giá | M2-T03 |
| E58 | M2-08 | Billing/Care | dịch vụ/giá, hoa_don/ct_hoa_don, thu/cọc/hoàn, audit | M2-T02/M2-T06 |
| E59 | M2-03 | Billing/Care | dịch vụ/giá, hoa_don/ct_hoa_don, thu/cọc/hoàn, audit | M2-T02/M2-T06 |
| E60 | D18 | Identity | nhan_vien/quyen, otp_challenge, bao_ve_tracking | M2-T04 |
| E61 | UC24/19B | Care | chi_tiet_don, nhat_ky_cham_soc, dịch vụ/thành phần | M2-T05 |
| E67 | D22 / M2 | Booking / Risk | khach_hang, don_dat_lich, audit_log | AC2.1–AC2.5 |
| E68 | D22 / M2 | Booking / Risk | khach_hang, audit_log | AC2.2–AC2.3 |
| E69 | D23 / M3 / M7 | Reporting | dang_ky_ca, chi_tiet_don, dich_vu_trong_don | AC3.6, AC7.1 |

## 2. Kịch bản nghiệm thu

| Mã | Kịch bản phải chứng minh |
|---|---|
| M2-T01 | Đơn nhiều pet, pet chỉ Spa/pet Hotel, idempotency, source ownership, tranh slot/phút/phòng cuối, dời lịch rollback, hủy/check-in đồng thời. |
| M2-T02 | Bảng giá đổi sau đặt không đổi cam kết; cân đổi size/thỏa thuận; combo dở không cộng trùng; invoice source đúng pet/size; REVOKED có mã thay thế, cọc không khấu trừ hai lần. |
| M2-T03 | Ca không nhân viên, hai trần, giảm nhân sự dưới cam kết bị chặn, ngày nghỉ vẫn chăm sóc Hotel, ca APPROVED khóa thay đổi và có lý do điều chuyển. |
| M2-T04 | OTP scope/TTL/replay, email mới không đọc pet cũ, resend không enumeration, mở khóa Admin, thu hồi permission có hiệu lực request kế tiếp, giữ một Admin. |
| M2-T05 | Ảnh tiếp nhận/ngoại lệ ảnh cuối, đúng assignment, PAUSED chỉ RESUME, PAID không DONE, hai nhận sớm đồng thời không lấy hết pet, CANCELLED có thực trả riêng. |
| M2-T06 | Cọc thiếu/thừa/đến muộn, xác nhận đụng hết hạn, refund retry không trả hai lần, tiền dư sau hủy, toàn pet hủy có/không phí, hậu PAID chỉ miễn phí đón trễ. |
| M2-T07 | Storage/SMTP lỗi trước/sau commit, file orphan private, Signed URL chỉ đúng đơn, audit/log không secrets, DELETE không cascade mất tiền. |
| M2-T08 | Đo phần xử lý API/DB <500ms sau khi nhận đủ request theo M2-14; báo cáo upload, SMTP và tổng request riêng; tải/rate limit nhiều IP/SĐT, không tuyên bố đạt khi chưa đo. |

Các kịch bản M2-L01–09 ở system-design bổ sung test dữ liệu. Ở implementation: xUnit WebApplicationFactory cho mọi endpoint, PostgreSQL thật cho concurrency/FK/locking; Vitest cho UI state và DTO adapter. Các dòng ở đây là kế hoạch kiểm chứng, không phải kết quả tests.

## 3. Cửa duyệt

### Sprint 3 — Wave 1 Verification (`S3-W1`, ngày 2026-12-16, base `origin/feat/sprint3-enterprise-readiness` `9f98304` — *đã chốt accepted bởi TV1; phê duyệt ngoại lệ 16 test nền `TemporaryDemoBypassCapacity` theo SHA khi merge; TV1 sẽ chạy thêm 1 lượt test live full-stack*)

- **Phạm vi bàn giao Wave 1:** `S3-00`, `S3-N1..N3`, `S3-R1..R2`, `S3-A1..A2`, `S3-U0..U3` (D21–D24). Đã triển khai đủ 3 operation Wave 1 (`E67`, `E68`, `E69`). Tổng operation hiện hành: **74** (71 baseline + E67 + E68 + E69; 5 route Wave 2/3 `E65`, `E66`, `E70`, `E71`, `E72` giữ `planned`). Schema hiện hành: **34 bảng** (+`email_outbox`, +4 cột risk trên `khach_hang`).
- **Kịch bản demo Wave 1:** [2026-12-16-sprint3-wave1-demo-scenarios.md](../plans/2026-12-16-sprint3-wave1-demo-scenarios.md).
- **Kết quả kiểm chứng chạy thật (`S3-W1`):**
  - **Backend (`dotnet test backend/PetSpa.sln --no-build` trên PostgreSQL 17 local):** **835 / 851 Pass, 16 Fail, 0 Skip** (8m 30s). Đã sửa 1 lỗi contract `SharedDtoContractTests` cho `Scheduling.ShiftRegistrationDto` (`fixedFails = 1`, `newFails = 0`). Toàn bộ 16 fail còn lại là lỗi nền đã biết do `SpaCapacityCalculator.TemporaryDemoBypassCapacity = true` (`TODO(TEMP-DEMO)` từ `23f4399`).
  - **Frontend (`npm --prefix frontend test` & `npm --prefix frontend run build`):** **50 / 50 files (399 / 399 tests) Pass**; `vite build` exit `0`.
  - **AC6.1 — Lighthouse Accessibility (Chrome, Navigation, Desktop, ngưỡng ≥ 90):**
    - *Môi trường đo:* Frontend production bundle live-mode (`VITE_USE_MOCK_API=false`) chạy trên local Node HTTP API fixture server (không phải backend .NET/PostgreSQL thật).
    - *Kết quả:* Đạt **7 / 7** — Đặt lịch (`/booking`, 1350×940): **94**; Tracking (`/tracking`, 1350×940): **93**; Care tasks (`/staff/care-tasks`): **96** (1350×940) và **96** (768×1024); Lịch của tôi (`/staff/dashboard`): **96** (1350×940) và **96** (768×1024); Roster (`/admin/staff-schedule`, 1350×940): **96**.
  - **AC4.5 — Hiệu năng Roster 4 nhân viên × 14 ngày & điều hướng bàn phím:**
    - *Môi trường & phương pháp đo:* Frontend production bundle live-mode (`VITE_USE_MOCK_API=false`) + local Node HTTP API fixture server (không phải backend .NET/PostgreSQL thật); Chrome Desktop (`1350×940`, không throttle), thu bằng **Chrome DevTools Performance trace** (`CDP Tracing: devtools.timeline`), đo từ `ResourceReceiveResponse`/`ResourceFinish` của request `E27` tới sự kiện `Paint` sau khi DOM render đủ `4` nhân viên × `14` ngày (`55` ô đăng ký).
    - *Kết quả:* Đúng **1** request `E27` (`GET /api/internal/work-schedule?tuNgay=2026-12-16&denNgay=2026-12-29`) cho toàn khoảng 14 ngày; `ResourceReceiveResponse → Paint end` = **70.03 ms**, `ResourceFinish → Paint end` = **60.54 ms** (< 300 ms); điều hướng hai chiều bằng bàn phím (`Tab` + `Enter` sang tuần sau và `Shift+Tab` + `Enter` về tuần trước): **PASS**.
  - **Ghi nhận khoảng cách tài liệu/runtime (không sửa ngoài scope `S3-W1`):** `CareBoard` runtime có 4 cột thường trực (`WAITING`, `IN_PROGRESS`, `PAUSED`, `READY`) + cột `NOT_ARRIVED` tùy chọn (ẩn khi `E38` chỉ trả 4 trạng thái sau check-in, khác mô tả 5 cột thường trực ở `R5.1`); `AC2.5` trong spec còn ghi mã cũ `E07` thay cho `E08` (tracking lookup).

Amendment Phase2SpaUI được duyệt 2026-11-23: UC14/23B → E64 booking options; UC23 → E62 fur conditions; UC53 → E38 assignment-filtered tasks. D03/D04/D09/D11/D12/D15/D17 áp dụng. Acceptance P2-01..P2-10 ở `docs/superpowers/specs/2026-11-23-issue-26-phase2-spa-ui-design.md`; cần xUnit endpoint và Vitest/component tests trước nghiệm thu. Tổng tại mốc Phase2SpaUI (baseline lịch sử): 71 operations (15/32/24), schema 33 bảng (tổng hiện hành sau Wave 1 là 74 operations / 34 bảng theo mục S3-W1 phía trên); tổng 68 bên dưới chỉ giữ lịch sử M2-15.

Baseline M2 đã được nhóm trưởng duyệt theo M2-15, gồm 33 bảng và 68 operations. Các kịch bản ở đây là yêu cầu kiểm chứng cho implementation, không phải kết quả tests. Mermaid chưa render được ghi nhận tại design mục 9; phê duyệt tài liệu không tự yêu cầu bắt đầu M3.

### Sprint 3 — Wave 2 (S3-W2, 17/12/2026)

Người dùng đã duyệt test live local. Xem [kịch bản, số đo và bàn giao Wave 3](../plans/2026-12-17-sprint3-wave2-demo-scenarios.md). Integration `e2d3a3e` có cùng Git tree với [CI #76 đạt 962/962](https://github.com/kdr1416/SE310-spa-pet-and-hotel/actions/runs/50045455219). Phạm vi duyệt không bao gồm dịch vụ cloud.

| Nhóm | Operation | Bằng chứng |
|---|---|---|
| C1, C2, C4a, C4 · D24 | E30a/b/r, E31a/b, E32, E33, E34a–d, E56 | Demo bước 1–2, xUnit, Vitest các màn cấu hình và Lighthouse |
| C3 · D24 | E37 | Demo bước 3 và OverviewEndpointTests |
| B1–B3 · D25 | E70, E71 | Demo bước 4–6, AC7.7–7.10. Trên localhost cả 12 lượt dưới 500 ms, hai tab đạt Lighthouse Accessibility 95/100. |
