# Final Implementation Readiness Review (v2 — Độc lập trên bộ tài liệu Phiên 08)

> **Lưu ý về phiên bản file:** File `07-implementation-readiness-review.md` đã tồn tại trong thư mục này (từ lượt review trước đó, và 7 tài liệu planning trên đĩa hiện mang nhãn `Phiên 08 · Corrective Planning · HOLD implementation`). Theo quy tắc không ghi đè, báo cáo review độc lập này được lưu tại `07-implementation-readiness-review-v2.md` và đối chiếu trực tiếp bộ 7 tài liệu hiện hữu trên đĩa với design đã duyệt và source code tại SHA `0682c92d30d529a9c24b17797777d3f7ed2142b3`.

---

## 1. Executive Summary và Verdict

### Kết luận tổng thể: **NO-GO (cho giao toàn bộ team ngay) / CONDITIONAL HOLD (chỉ cho phép preflight GitHub + chỉnh sửa nhanh trước khi mở F0)**

Bộ tài liệu hiện hữu (đã qua lượt corrective Phiên 08) có độ phủ nghiệp vụ tốt trên 25 quyết định PO và đã khóa đúng nhiều rủi ro kiến trúc lớn (FR-001..FR-013 như lọc `CARE_EARLY_PROOF` khỏi public E08, kiểm quyền trước replay ở `CareOperation`, tombstone `SHIFT_CANCEL`, dùng `409 INVALID_TRANSITION` theo mapping thực tế của `DepositsController`). Tuy nhiên, **chưa thể giao nguyên trạng cho 4 thành viên + 4 AI triển khai độc lập** vì còn **2 lỗi Critical** và **5 lỗi High** đã được chứng minh bằng source `0682c92`:

1. **Lỗ hổng nghiệp vụ & UI cho khoản cọc chuyển muộn (FD-05 / QA14d — Critical):** Khi đơn `CONFIRMED` đã đủ cọc (`DA_DAP_UNG`) bị hủy muộn hoặc `NO_SHOW`, `BookingManagementService.ApplyCancellationAsync` giữ nguyên `deposit.TrangThaiYeuCau = DA_DAP_UNG`. Khi khách chuyển thêm tiền sau hủy, `DepositService.RecordReceiptAsync` rơi vào nhánh `else` trả `409 INVALID_TRANSITION` ("Yêu cầu cọc này đã được đáp ứng đủ"), đồng thời cả `LiveDepositsRefundsWorkspace.vue:31` lẫn `LiveSpaBookingDetail.vue:10` đều chỉ hiện form E42 khi `trangThaiYeuCau === 'CHO_THU'`. Cả TV2 lẫn TV4 handoff đều bỏ sót điểm này.
2. **Kế hoạch workload 144h / 5 ngày chưa được duyệt & Ngày 1 bất khả thi về mặt vật lý (Critical):** Kế hoạch yêu cầu 36/37/36/35h trong D1–D5 (7,2–8h tập trung/ngày — vượt trần 5h/ngày tới **44 giờ-người** và tự ghi nhận là *chưa được phê duyệt*), trong khi D1 yêu cầu ~12–14h công việc nối tiếp (TV2 5h proof + TV3 6h proof + TV4 patch E26 + review + CI G4) mới chốt được F0 của TV1 (8h, 0h buffer). Ngược lại D6–D12 có 56h nhàn rỗi nhưng PR B/E đã tràn sang D6, triệt tiêu hoàn toàn buffer trước diễn tập G6.
3. **Chưa xác minh được HEAD mới nhất và open PR trên GitHub remote (High):** `git ls-remote`, GitHub REST API đều timeout và không có `gh` CLI; worktree local `feat/sprint3-enterprise-readiness` đang tụt 175 commit so với `origin/feat/sprint3-enterprise-readiness` (`0682c92`).
4. **F0 chưa chốt rõ cấu trúc class DTO C# cho E10b/E38 (`laPhatSinh`), `TV4` handoff làm rơi P0 `O-003` (form inline theo pet) và dính boilerplate backend, chuỗi merge 6 bậc nối tiếp `F0→D→C→A→B→E` tự tạo 3 nút thắt không cần thiết.**

### Bảng Readiness độc lập (3 mức + từng thành phần)

| Hạng mục | Verdict | Lý do cốt lõi |
| :--- | :--- | :--- |
| **A. Documentation Readiness** | **NO-GO** | Thiếu đường ghi cọc muộn cho `DA_DAP_UNG` cancelled + UI `HET_HAN`/`HUY`; `TV4` mất P0 `O-003` và lẫn boilerplate backend; 4 điểm lệch fixture QA/AC. |
| **B. Foundation / F0 Readiness** | **NO-GO (`F0 REQUIRES REVISION`)** | Chưa chốt kiến trúc class DTO C# tách `OrderService` nội bộ/public; Ngày 1 quá tải nối tiếp 12–14h; `hotel-stays` lệch tên tham số `page/pageSize` vs `trang/kichThuocTrang`; chưa quyết định thu hẹp E38 payload. |
| **C. Team Implementation Readiness** | **NO-GO** | Chưa duyệt kịch bản giờ công (thiếu 44h ở mức 5h/ngày); chưa xác minh GitHub remote HEAD & open PR; `D6` rehearsal không còn buffer deploy/smoke. |
| **GitHub Revision Readiness** | **BLOCKED (UNVERIFIED)** | Không kết nối được `github.com:443` / `api.github.com`; chưa xác minh delta sau `0682c92` và danh sách PR đang mở. |
| **TV1 Handoff** | **READY WITH MINOR CHANGES** | Cần ghi rõ ref `origin/feat/sprint3-enterprise-readiness`, bổ sung `CoreEnvelopeTests` vào filter/whitelist, bỏ skill `ponytail`. |
| **TV2 Handoff** | **REQUIRES REVISION** | Bổ sung xử lý `DA_DAP_UNG` trên đơn `CANCELLED` ở `DepositService` + UI cọc muộn ở `LiveDepositsRefundsWorkspace.vue`; tăng ngân sách review `R` (hiện chỉ 3h cho 3 PR); đồng bộ `AC05`. |
| **TV3 Handoff** | **READY WITH MINOR CHANGES** | Làm rõ `CareOperation.cs` không bị `C1` sửa trước SHA `D`; đồng bộ `AC10`; cân nhắc chuyển `D1` sang TV1 `A2` để phá nút thắt `D→A2`. |
| **TV4 Handoff** | **REQUIRES REVISION** | Khôi phục P0 `O-003` (form inline trong từng `<article>` pet); thêm UI cọc muộn E42; xóa boilerplate `WebApplicationFactory`/`PostgresWebApplicationFactory`; bổ sung hướng dẫn chạy local live baseline Ngày 1. |
| **Integration & Merge Strategy** | **CONDITIONAL GO (sau khi chỉnh)** | Chống conflict tốt về single-writer, nhưng chuỗi nối tiếp 6 bậc làm dồn merge vào D5–D6; có thể mở song song bằng cách chuyển `D1` và đưa binding E49 (default `false`) vào F0. |
| **QA & Release Readiness** | **CONDITIONAL GO (sau khi sửa matrix)** | Oracle tài chính `QA14a–f` và `B01–B20` đúng toán học, nhưng cần sửa 4 fixture sai (`B09/B10/B18/QA18`), bổ sung 7 case thiếu/race (`E12↔E42`, `E23↔E44`, E13 Spa, biên vaccine/UTC) và giải quyết nghịch lý D11 cho diễn tập 2 đêm. |

---

## 2. Repository, Revision và Evidence

### Kết quả xác minh Git / GitHub (Chỉ đọc, 2026-12-20 23:15 +07:00)

| Mục kiểm tra | Kết quả thực tế | Đánh giá |
| :--- | :--- | :--- |
| `git status --short --branch` | Root ở `develop` (`035de7d`, `ahead 2, behind 17` so với `origin/develop`). Nhiều file untracked thuộc `docs/qa/`, `docs/superpowers/plans/`, `docs/superpowers/specs/`, `docs/superpowers/reviews/`. | **Không dùng root `develop` làm base.** |
| `git worktree list` | 34 worktree. `.claude/worktrees/sprint3-enterprise` đang giữ local `feat/sprint3-enterprise-readiness` ở `393509c01a0f493f0833de6fbdd199a93fb45387`. | Local integration **tụt 175 commit** (`0 ahead, 175 behind`) so với `origin/feat/sprint3-enterprise-readiness`. |
| `origin/feat/sprint3-enterprise-readiness` | `0682c92d30d529a9c24b17797777d3f7ed2142b3` (Merge PR #93 `fix/s3-w2-e1-review-audit-actor`). | Khớp tuyệt đối baseline audit/planning. |
| `git ls-remote --heads origin` | **LỖI:** `Failed to connect to github.com port 443 after 21079 ms: Could not connect to server`. | Không xác minh được remote HEAD mới nhất. |
| `gh` CLI | **KHÔNG CÓ:** `where.exe gh` không tìm thấy file. | Không truy vấn được PR bằng CLI. |
| GitHub REST API (`api.github.com`) | **LỖI:** `Invoke-RestMethod` timeout (8s) cho cả `/branches/feat/sprint3-enterprise-readiness` và `/pulls?state=open`. | Không xác minh được open PR và commit mới sau `0682c92`. |
| Trùng tên 6 nhánh đề xuất (`feat/final-contract`, `final-shifts`, `final-hotel`, `final-care`, `final-settlement`, `final-operations`) | Kiểm tra trên toàn bộ local + remote-tracking cache: **0 trùng tên**. (Chưa kiểm chứng được nhánh mới đẩy lên GitHub sau lần fetch gần nhất). | Sạch trên cache local; cần kiểm lại lúc preflight. |
| `codebase-memory-mcp` graph index | Project `D-Nc483m-3-dotnet-FinalProject-.claude-worktrees-sprint3-enterprise` trỏ vào worktree ở `393509c` (tụt 175 commit). | **Graph bị cũ (stale).** Chỉ dùng để định vị; mọi kết luận source trong báo cáo đều xác minh trực tiếp bằng `git show 0682c92:...` và `git grep ... 0682c92`. |
| Sự tồn tại của toàn bộ đường dẫn file trong 7 tài liệu | Kiểm tra tự động 99 đường dẫn backend/test/frontend bằng `git cat-file -e 0682c92:<path>`: **99/99 file tồn tại (0 file sai đường dẫn).** | Đường dẫn file trong planning chính xác với `0682c92`. |

> [!WARNING]
> **Tách biệt Readiness:** Vì không thể kết nối GitHub trong phiên này, **không khẳng định remote không có commit mới hoặc PR đang mở**. Kể cả sau khi sửa xong toàn bộ tài liệu, team vẫn phải chạy preflight GitHub thành công trên máy có mạng trước khi tách bất kỳ nhánh nào.

---

## 3. Review Methodology và Limitations

- **Tổ chức review độc lập:**
  - **Reviewer chính (Architecture, Backend, Contract F0, Concurrency, Git/CI, Workload & Synthesis):** Xác minh trực tiếp bằng `git show 0682c92:...` và `git grep ... 0682c92` trên DTOs (`BookingPet.cs`, `BookingResponse.cs`, `BookingManagement.cs`, `CareLogCreate.cs`, `Checkin.cs`, `Handover.cs`, `InvoiceDto.cs`, `DepositDto.cs`), EF Configurations (`NhatKyChamSocConfiguration`, `GiaoDichThuConfiguration`, `HoanCocConfiguration`), Services & Controllers (`BookingManagementService`, `BookingProjection`, `TrackingService`, `CheckinService`, `CareOperation`, `BookingPetsController`, `DepositService`, `DepositAccounting`, `InvoiceService`, `DepositsController`, `WorkScheduleService`), Frontend (`sprint1Adapter.js`, `sprint2Adapter.js`, `AppLayout.vue`, `LiveSpaBookingDetail.vue`, `LiveDepositsRefundsWorkspace.vue`) và `.github/workflows/ci.yml`.
  - **Subagent độc lập 1 (Read-only — Business Traceability & Cold Start Auditor):** Đối chiếu 25 PO decisions, AC01–AC28, toàn bộ P0 của 4 audit, FD-01–FD-10 và giả lập Cold Start 18 câu hỏi cho TV1–TV4.
  - **Subagent độc lập 2 (Read-only — QA Matrix & Ponytail/YAGNI Auditor):** Kiểm chứng oracle toán học `QA14a–f` và `B01–B20`, tính khả thi fixture, cổng G1–G6 và phát hiện nút thắt/overengineering.
- **Giới hạn (Limitations):**
  - Phiên chỉ thực hiện phân tích tĩnh (không chạy `dotnet test`, `vitest`, `build`, PostgreSQL thực hay browser live theo đúng §19).
  - Các hành vi cần runtime PostgreSQL thực (race `E42↔E26`, `E12↔E42`, `E47↔E48`, `E25↔E26`, `E29↔self-cancel`, `19B` tie-timestamp) và hành vi UI trình duyệt (`1366×768`, `390×844`, focus/scroll/keyboard, Supabase signed URL) chỉ có thể xác minh trong quá trình triển khai/rehearsal.
  - GitHub remote và danh sách open PR chưa xác minh được do lỗi kết nối HTTPS tới `github.com` và `api.github.com`.

---

## 4. Business Coverage

### 4.1. 25 Quyết định PO (§8) và quyết định bổ sung (§2/§8)

| Trạng thái | Danh sách quyết định | Ghi chú bằng chứng |
| :--- | :--- | :--- |
| **Phủ đầy đủ (21/25)** | `1B`, `2B`, `3A`, `4A`, `5A`, `6A`, `7A`, `8A`, `9A`, `10A`, `11A`, `12A`, `13A`, `14A`, `15A`, `16A`, `17A`, `19B`, `20A`, `21A`, `22A`, `23A` + quyết định `E13` chặn Hotel, `E47` tiệm buộc dừng, `STAFF_REJECTED` hoàn 100% | Đều có task, owner, AC và kiểm chứng trong F0/handoff/matrix. Lưu ý `9A` có drift nhỏ trong wireframe `design.md:228` (vẽ 3 tab, thiếu `Nhận hôm nay`), nhưng `F0:35`, `TV1:30`, `TV4:17` đã đủ 4 nhóm. |
| **Triển khai một phần / Thiếu mắt xích (2)** | **PO §8:294 (Tiền chuyển thêm sau hủy muộn / no-show)**; **`18A` (Privacy KTV)** | (1) Backend `DepositService` chưa mở nhánh `DA_DAP_UNG` trên đơn `CANCELLED` và UI TV2/TV4 đều ẩn E42 khi `!= 'CHO_THU'` (`FR-V2-001`). (2) `18A` che đủ trên UI/AppLayout, nhưng payload `E38` baseline vẫn mang `trackingCode` và `giaChot` — `F0:60,62` treo quyết định thu hẹp payload cho TL. |
| **Chưa khả thi / Chưa duyệt (2)** | **`24A` (Contract Freeze)**; **`25A` (Lịch 5+7+2)** | `24A`: F0 còn thiếu chi tiết tách class DTO C# (`FR-V2-004`). `25A`: D1–D5 cần 144h (thiếu 44h ở mức 5h/ngày), PR B/E đã tràn sang D6 làm mất buffer G6 (`FR-V2-002`, `FR-V2-006`). |

### 4.2. AC01–AC28 và P0 của 4 bản Audit

- **0 P0 bị bỏ rơi hoàn toàn (Zero orphan P0):** Toàn bộ P0 từ 4 audit (`H-001..004`, `B-001..002`, `O-001..003`, `S-001..003`) đều được truy vết vào AC P0.
- **1 P0 bị rớt chi tiết thực thi khi nén tài liệu Phiên 08:** `O-003` (`AC17`, form thao tác theo pet phải mở inline trong từng `<article>` của pet) bị rút gọn trong `TV4:17` thành `trang 2 pet 3`, dễ khiến AI không chuyển form về inline (`FR-V2-005`).
- **4 điểm lệch bảng mapping AC ↔ Task giữa `matrix.md` và Handoffs:** `AC05` (Matrix ghi `B3`, TV2 ghi `B2`), `AC10` (Matrix ghi `A2/D2/C1`, TV3 ghi `D1`, TV1 ghi `A1`), `AC19` (Matrix ghi `E1`, TV4 ghi thêm `E2`, TV3 ghi thêm `D2`), `AC26` (thiếu ở header F0 `TV1:11`).
- **Scope creep:** Không phát hiện scope creep; toàn bộ P1/P2/Deferred (`master:40`) được tách rõ khỏi lịch cam kết P0.

### 4.3. Xác minh FD-01–FD-10

| FD | Phân loại | Bằng chứng & Đánh giá thực tế |
| :--- | :--- | :--- |
| **FD-01** (Capacity sát trần) | **PARTIALLY ADDRESSED** | `master:25–39` thừa nhận thiếu 44h ở mức 5h/ngày và đặt `HOLD`, nhưng kịch bản 8h/ngày chưa được duyệt, D1 TV1 0h buffer và tổng D1 không khả thi vật lý (`FR-V2-002`). |
| **FD-02** (Cân tải & single-writer) | **ADDRESSED** | `master:44–65` phân định rõ single-writer, tránh xung đột file. Tuy nhiên chuỗi merge 6 bậc còn tự tạo 3 nút thắt có thể tháo gỡ an toàn (`FR-V2-007`) và TV2 thiếu giờ review `R`. |
| **FD-03** (Contract Freeze F0) | **PARTIALLY ADDRESSED** | Đã có cổng ký, lỗi chuẩn, guard public FR-002 và passthrough E26 FR-011, nhưng thiếu thiết kế class DTO C# tách `OrderService` nội bộ/public (`FR-V2-004`) và lệch tên tham số `hotel-stays`. |
| **FD-04** (Early-ready 19B & stale) | **REQUIRES IMPLEMENTATION PROOF** | `F0:14,66–80`, `TV3:15–19` có cổng proof PostgreSQL 4h với điều kiện dừng rõ. Tuy nhiên nên đổi từ spike tách rời trên D1 sang TDD trực tiếp trong C1 sau kiểm tra tĩnh 30 phút (`FR-V2-002`). |
| **FD-05** (Cọc giữ G + tiền sau hủy) | **REGRESSION / GAP INTRODUCED** | Cổng proof 3h có nêu mục tiêu đúng, nhưng bỏ sót defect thực tế trên `0682c92`: đơn `NO_SHOW`/hủy muộn đã `DA_DAP_UNG` bị `DepositService` chặn `409` và cả 2 màn UI ẩn E42 (`FR-V2-001`). |
| **FD-06** (QA14 theo chính sách mới) | **ADDRESSED** | `matrix:86–98` tách đủ `QA14a–f`, đúng công thức bất biến, không trừ `F` hai lần. Chỉ cần sửa lỗi mô tả setup fixture của `B18/B09/B10` (`FR-V2-008`). |
| **FD-07** (Chứng từ ngân hàng E42/E26) | **REQUIRES IMPLEMENTATION PROOF** | Đã xác minh trên `0682c92`: `GiaoDichThuConfiguration.cs:42` **đã có sẵn** filtered unique index `ix_giao_dich_thu_ngan_hang_ma_giao_dich`, `InvoiceService.cs:409–419` chưa lưu `NganHang`, và `DepositsController.cs:165` map sẵn `409 INVALID_TRANSITION`. Kế hoạch có fallback 13A thủ công hợp lệ. |
| **FD-08** (Privacy KTV & mixed grant) | **ADDRESSED** | `F0:60,62`, `TV1:14`, `TV3:18–19`, `TV4:24` khóa đủ public filter trước ký ảnh (FR-002) và mount `BookingNotifications` trong `AppLayout` (FR-003). Còn 1 quyết định mở của TL về thu hẹp payload E38. |
| **FD-09** (Self-cancel & replay sau delete) | **REQUIRES IMPLEMENTATION PROOF** | Đã xác minh trên `0682c92`: `WorkScheduleService.cs:367–410` ghi đủ `AuditLog` (`SHIFT_CANCEL`, `DangKyCa`, `DoiTuongId`, `Truoc/KetQua`), nhưng `FindReplayAsync` hiện chưa lọc `DoiTuongId`. Kế hoạch `FR-005` giải quyết đúng gốc, cần proof/TDD trên PostgreSQL. |
| **FD-10** (Browser validation trước layout) | **PARTIALLY ADDRESSED** | `TV4:15` có yêu cầu baseline 2 viewport, nhưng thiếu hướng dẫn dựng local live API/seed/account cho TV4 (trong khi Audit 03 từng bị block môi trường live) và có thể rút gọn chỉ đo các điểm `?`. |

---

## 5. Findings theo Severity

| Mức độ | Số lượng | Mã Finding |
| :--- | :---: | :--- |
| **CRITICAL** | **2** | `FR-V2-001`, `FR-V2-002` |
| **HIGH** | **5** | `FR-V2-003`, `FR-V2-004`, `FR-V2-005`, `FR-V2-006`, `FR-V2-007` |
| **MEDIUM** | **3** | `FR-V2-008`, `FR-V2-009`, `FR-V2-010` |
| **LOW** | **1** | `FR-V2-011` |
| **Tổng** | **11** | (Không trùng lặp nguyên nhân gốc; đã kiểm chứng bằng source `0682c92`) |

---

### CRITICAL Findings

#### `FR-V2-001` — Luồng ghi nhận cọc chuyển thêm sau hủy muộn / no-show (FD-05 / QA14d) bị chặn cứng ở cả Backend (`DA_DAP_UNG`) lẫn 2 màn hình Frontend (`CHO_THU`)
- **Severity:** CRITICAL | **Confidence:** High | **Category:** Data Integrity / Billing & UI Integration (Confirmed defect trong planning + existing code chưa được giao đủ)
- **File planning:** `F0-contract-freeze.md:54,84`, `TV2-billing-checkout.md:17–18`, `TV4-operations-frontend.md:15`
- **Source path (`0682c92`):**
  - `backend/src/PetSpa.Api/Services/Booking/BookingManagementService.cs:298–307` (`ApplyCancellationAsync`)
  - `backend/src/PetSpa.Api/Services/Billing/DepositService.cs:165–204` (`RecordReceiptAsync`)
  - `frontend/src/components/finance/LiveDepositsRefundsWorkspace.vue:31`
  - `frontend/src/components/booking/LiveSpaBookingDetail.vue:10`
- **Design/AC/PO/FD liên quan:** Design §8:294 (PO duyệt A cho tiền đến sau hủy muộn/no-show), AC12, AC13, B-004, FD-05, QA14d.
- **Hiện trạng:**
  1. Ở backend: khi đơn `CONFIRMED` đã thu đủ cọc (`deposit.TrangThaiYeuCau == DA_DAP_UNG`) bị hủy muộn hoặc `NO_SHOW`, `ApplyCancellationAsync` chỉ đổi `TrangThaiYeuCau` sang `HUY` nếu đang là `CHO_THU` — do đó cọc vẫn giữ nguyên `DA_DAP_UNG`. Khi gọi `DepositService.RecordReceiptAsync` cho khoản 200.000đ chuyển thêm, code chỉ nhận `HET_HAN` hoặc `HUY` hoặc `CHO_THU`, và rơi vào nhánh `else` trả `409 INVALID_TRANSITION` ("Yêu cầu cọc này đã được đáp ứng đủ").
  2. Ở frontend: cả `LiveDepositsRefundsWorkspace.vue:31` (`v-if="dep.trangThaiYeuCau === 'CHO_THU'"`) lẫn `LiveSpaBookingDetail.vue:10` (`v-if="booking.tienCoc.trangThaiYeuCau === 'CHO_THU' && auth.can('DEPOSIT_CONFIRM')"`) đều ẩn hoàn toàn nút/form E42 cho mọi đơn `HET_HAN`, `HUY`, và `DA_DAP_UNG` đã hủy.
- **Vấn đề:** Planning chỉ tập trung vào công thức tính `G` trong `DepositService` mà không phát hiện nhánh trạng thái `DA_DAP_UNG` trên đơn `CANCELLED` sẽ bị chặn `409`, đồng thời không có task nào ở TV2 hay TV4 mở lại UI E42 cho tiền đến muộn.
- **Scenario cụ thể gây lỗi:** Khách đặt Hotel cọc 300k (`DA_DAP_UNG`, `CONFIRMED`), sau đó bị `NO_SHOW` (`G=300k`, `booking.TrangThai=CANCELLED`, `deposit.TrangThaiYeuCau=DA_DAP_UNG`). Khách chuyển nhầm thêm 200k. Quầy/Admin mở màn cọc → không thấy nút ghi nhận thu cọc; gọi API E42 trực tiếp → bị chặn `409`.
- **Impact:** Sai quyết định PO §8:294 và thất bại ca bắt buộc `QA14d` ngay trên cả API lẫn UI; không thể tạo lệnh hoàn 200k trong hệ thống.
- **Root cause:** Kế hoạch giả định đơn hủy muộn/no-show luôn có `deposit.TrangThaiYeuCau == HUY` và không đối chiếu điều kiện `v-if` ở hai component Vue.
- **Đề xuất sửa nhỏ nhất:**
  - `TV2 B1`: Trong `DepositService.RecordReceiptAsync`, cho phép nhánh ghi nhận tiền muộn khi `deposit.TrangThaiYeuCau is HET_HAN or HUY` **HOẶC** `booking.TrangThai == BookingState.CANCELLED` (kể cả khi `deposit.TrangThaiYeuCau == DA_DAP_UNG`), đồng thời vẫn chặn `DA_DAP_UNG` trên đơn còn hoạt động (`PENDING/CONFIRMED/IN_PROGRESS/COMPLETED`).
  - `TV2 B1` (`LiveDepositsRefundsWorkspace.vue`) và `TV4 E1` (`LiveSpaBookingDetail.vue`): Cho phép mở form E42 khi `DEPOSIT_CONFIRM` trên cọc `HET_HAN`/`HUY` hoặc đơn `CANCELLED` kèm cảnh báo rõ "Tiền đến muộn — không khôi phục giữ chỗ, tự động tạo lệnh chờ hoàn".
- **Owner:** TV2 (backend + finance workspace) và TV4 (inline booking detail) | **Thời điểm:** Bắt buộc sửa trong planning trước khi giao việc.
- **Cách xác minh:** Test `QA14d` trên `FinalLedgerPostgresTests` (đơn `CONFIRMED` + `DA_DAP_UNG` 300k → `NO_SHOW` → E42 +200k → `201`, `R=500k, G=300k, H=200k`) + Vitest cho cả 2 component UI.
- **Cần TL/PO quyết định:** Không (đã chốt ở PO §8:294).

---

#### `FR-V2-002` — Ngân sách 144h / 5 ngày chưa được phê duyệt, Ngày 1 bất khả thi về đường găng vật lý và TV2 thiếu giờ review
- **Severity:** CRITICAL | **Confidence:** High | **Category:** Engineering Management / Schedule & Capacity (Confirmed defect trong planning)
- **File planning:** `2026-12-20-final-business-completion-plan.md:25–39,67,76`, `F0-contract-freeze.md:12–19`, `TV1:11`, `TV2:5,15,27`, `TV3:5,11,27`
- **Source path:** N/A (kế hoạch & cấu trúc phụ thuộc)
- **Design/AC/PO/FD liên quan:** PO 25A (5+7+2), FD-01, FD-02.
- **Hiện trạng:**
  1. D1–D5 lên lịch 144 giờ-người (TV1 36h, TV2 37h, TV3 36h, TV4 35h = 7,2–8h tập trung/ngày), tự ghi nhận mức 8h/ngày **chưa được duyệt** và ở mức chuẩn 5h/ngày (100h) bị **thiếu 44h**.
  2. Ngày 1 bị tắc nghẽn vật lý: TV1 chỉ có 8h F0 (0h buffer), nhưng F0 không thể hoàn tất/review/chạy CI G4 trước khi TV3 xong 6h proof (FD04 4h + FD09 2h), TV2 xong 5h proof (FD05 3h + FD07 2h), TV4 nộp patch E26, TV3 review 1h, TV2 duyệt nghiệp vụ và chạy CI (~12–14h nối tiếp trong 1 ngày).
  3. TV2 chỉ có **3h tổng `R`** trong 5 ngày nhưng phải review nghiệp vụ F0 + kỹ thuật PR A + nghiệp vụ PR C + xử lý review PR B (riêng review F0 bị giấu vào 2h fixture B3).
  4. D6–D12 lại dư 56h danh nghĩa (140h khả dụng vs 84h dự toán) nhưng PR B và PR E đã mặc định tràn sang D6.
- **Impact:** F0 chắc chắn trượt sang D2, kéo dây chuyền toàn bộ `D→C→A→B→E`, đẩy merge cuối sang D7–D8 và phá vỡ cửa sổ diễn tập Hotel 2 đêm thực tế.
- **Root cause:** Giữ nguyên cơ chế "proof-only 11h trên D1 không được viết logic" (gây lặp công với TDD trên D2–D4) kết hợp chuỗi merge 6 bậc nối tiếp.
- **Đề xuất sửa nhỏ nhất:**
  1. Thay 11h proof tách rời trên D1 bằng **2h kiểm tra tĩnh schema/index + kiểm chứng nhanh** trước F0, đưa toàn bộ test PostgreSQL vào TDD của C1/D2/B1 (**tiết kiệm ~8–9h**, mở khóa merge F0 ngay trong D1).
  2. Phá 3 nút thắt merge (`FR-V2-007`), chuyển ~6–8h smoke UI cross-module của E1/E2 sang ngân sách ghép D6, tăng `R` cho TV2 lên 5h.
  3. TL chốt chính thức giờ cam kết/ngày (khuyến nghị **6–6,5h tập trung/ngày** trong D1–D5 sau khi tối ưu xuống ~122–126h, thay vì 8h/ngày dễ kiệt sức).
- **Owner:** Tech Lead (TV1) | **Thời điểm:** Bắt buộc sửa trước khi giao việc.
- **Cách xác minh:** Bảng tải mới không có ngày nào vượt quá giờ thực có mặt của từng TV, D1 chốt được F0 trong ≤8h wall-clock, TV2 có ≥5h `R`.
- **Cần TL/PO quyết định:** **CÓ** — TL chốt mức giờ tập trung thực tế/ngày của từng TV (5h vs 6,5h vs 8h) hoặc trình PO điều chỉnh lịch nếu chỉ có 5h/ngày.

---

### HIGH Findings

#### `FR-V2-003` — Chưa xác minh được HEAD integration mới nhất và Open PR trên GitHub remote
- **Severity:** HIGH | **Confidence:** High | **Category:** Configuration Management / Revision Control (Environment blocker)
- **File planning:** `2026-12-20-final-business-completion-plan.md:17–19`, `TV1:3`, `TV2:3`, `TV3:3`, `TV4:3`
- **Source path:** Local refs: `develop` (`035de7d`), `feat/sprint3-enterprise-readiness` (`393509c`), `origin/feat/sprint3-enterprise-readiness` (`0682c92`).
- **Vấn đề:** Cả `git ls-remote`, GitHub REST API đều timeout và máy không cài `gh` CLI. Chưa thể khẳng định không có PR nào mới merge hoặc đang mở trên `kdr1416/SE310-spa-pet-and-hotel` sau `0682c92`. Ngoài ra, 4 handoff ở dòng 3 không ghi tường minh tên ref `origin/feat/sprint3-enterprise-readiness` (dễ khiến AI lấy nhầm local `feat/sprint3-enterprise-readiness` ở `393509c` tụt 175 commit).
- **Đề xuất sửa nhỏ nhất:** Giữ cổng `HOLD` cho đến khi TV1 chạy preflight GitHub thành công trên máy có kết nối mạng, ghi rõ SHA thực tế và ghi tường minh `origin/feat/sprint3-enterprise-readiness` vào dòng 3 của cả 4 handoff.
- **Owner:** TV1 | **Thời điểm:** Trước D1 (preflight). | **Cần TL/PO quyết định:** TL xác nhận SHA trước khi mở F0.

---

#### `FR-V2-004` — F0 chưa định nghĩa kiến trúc class DTO C# khi tách `OrderService` nội bộ (`laPhatSinh`) khỏi `BookingPet` dùng chung
- **Severity:** HIGH | **Confidence:** High | **Category:** Contract / Backend Compilation & Privacy (Confirmed defect trong F0)
- **File planning:** `F0-contract-freeze.md:36–37,60,62`, `TV1-hotel-integration.md:13–15`
- **Source path (`0682c92`):**
  - `backend/src/PetSpa.Core/DTOs/Care/BookingPet.cs:5–47` (`BookingPet`, `CareTaskBookingPet : BookingPet`, `OrderService`)
  - `backend/src/PetSpa.Core/DTOs/Booking/BookingResponse.cs:18–39` (`InternalBookingResponse`, `FromBooking`)
  - `backend/src/PetSpa.Core/DTOs/Booking/BookingManagement.cs:37–48` (`TrackingResponse`)
- **Hiện trạng & Vấn đề:** Tại `0682c92`, `BookingResponse` (E04/05/11/12/13), `TrackingResponse` (E08) và `InternalBookingResponse` (E10b) đều dùng `IReadOnlyList<BookingPet> ThuCung`, còn `CareTaskBookingPet` (E38) kế thừa trực tiếp `BookingPet` (chứa `List<OrderService> DichVu`). F0 cấm thêm `bool laPhatSinh` vào `OrderService` dùng chung và yêu cầu "tách shape nội bộ E10b/E38", nhưng **không chốt tên class/kế thừa cụ thể**. Trong C#, nếu `CareTaskBookingPet` vẫn kế thừa `BookingPet` thì không thể đổi kiểu thuộc tính `DichVu` sang `List<InternalOrderService>` mà không dùng `new` hiding (gây lỗi serialize trùng property ở `System.Text.Json`), và `InternalBookingResponse.FromBooking(BookingResponse, ...)` sẽ không compile nếu đổi kiểu `ThuCung`.
- **Impact:** TV1 và TV3 có nguy cơ tự sáng tác 2 cấu trúc DTO lệch nhau, hoặc phải sửa lại F0 giữa chừng làm gãy `BookingProjection` và `CareTasksService`.
- **Đề xuất sửa nhỏ nhất:** Chốt trực tiếp trong F0 một thiết kế C# cụ thể: tạo `InternalOrderService : OrderService { public bool LaPhatSinh { get; set; } }` (hoặc tách `InternalBookingPet` không kế thừa `BookingPet`, dùng chung helper copy), đổi `InternalBookingResponse.ThuCung` sang `IReadOnlyList<InternalBookingPet>` (gồm `SoDemChot`, `CheckInAt`, `MaBangChungSanSang`, `List<InternalOrderService> DichVu`), và để `CareTaskBookingPet` dùng `List<InternalOrderService> DichVu` (tách khỏi kế thừa `BookingPet` hoặc tạo base chung `BookingPetBase` không có `DichVu`). Kiểm tra bằng `SharedDtoContractTests` xác nhận E04/E08/E09 không serialize `laPhatSinh` hay 3 field E10b.
- **Owner:** TV1 (F0) phối hợp TV3 | **Thời điểm:** Bắt buộc chốt trong F0 trước khi duyệt/merge F0. | **Cần TL/PO quyết định:** TL duyệt thiết kế DTO trong F0.

---

#### `FR-V2-005` — TV4 Handoff làm rơi yêu cầu P0 `O-003` (form inline theo pet), chứa boilerplate backend và thiếu setup live baseline Ngày 1
- **Severity:** HIGH | **Confidence:** High | **Category:** Frontend / Cold Start Handoff (Confirmed defect trong planning)
- **File planning:** `TV4-operations-frontend.md:13,15,17,29,32`
- **Design/AC/PO/FD liên quan:** `O-003` (P0, `final-03-operational-ux-audit.md:133–138`), `design.md:133`, `AC17`, `FD-10`.
- **Vấn đề:**
  1. `TV4:17` nén P0 `O-003` thành cụm `trang 2 pet 3`, làm mất yêu cầu cốt lõi: form check-in, đổi KTV, thêm extra và hủy pet trong `LiveSpaBookingDetail.vue` phải hiển thị **inline ngay trong `<article>` của từng pet** và focus input đầu tiên.
  2. `TV4:29` copy-paste nguyên đoạn `WebApplicationFactory cho từng endpoint, PostgresWebApplicationFactory với hai context đồng bộ khi tranh chấp` trong khi TV4 không sở hữu bất kỳ file C# nào.
  3. `TV4:15` yêu cầu chạy browser baseline live trên 4 vai trò × 2 viewport trước khi sửa layout, nhưng không hướng dẫn cách khởi chạy API local port 5104 / `petspa_test_final_tv4` / tài khoản test (trong khi Audit 03 từng bị block môi trường live).
  4. `TV4:13,32` chưa chỉ rõ file spec test cho component mới `HotelStayList.vue` và chưa ghi vị trí test mount `AppLayout` (chỉ ghi ở `matrix.md:57`).
- **Đề xuất sửa nhỏ nhất:** Bổ sung 3 dòng rõ ràng vào `TV4:15,17,32` (khôi phục O-003 inline form, thêm hướng dẫn chạy local live baseline rút gọn cho các mục `?`, chỉ rõ spec `HotelStayList`), và xóa đoạn `WebApplicationFactory`/`PostgresWebApplicationFactory` ở `TV4:29`.
- **Owner:** TV1 / TV4 | **Thời điểm:** Bắt buộc sửa trước khi giao việc cho TV4. | **Cần TL/PO quyết định:** Không.

---

#### `FR-V2-006` — Không có buffer deploy/smoke trước diễn tập Hotel 2 đêm (D6) và nghịch lý corrective D11
- **Severity:** HIGH | **Confidence:** High | **Category:** Release Management / QA Rehearsal (Confirmed defect trong planning)
- **File planning:** `2026-12-20-final-business-completion-plan.md:52–53,68–71`, `final-regression-test-matrix.md:141–143`
- **Vấn đề:**
  1. PR B (`final-settlement`, chứa E42 cọc) dự kiến merge **D5–D6** và PR E (`final-operations`) merge **D6** — trùng đúng ngày TV1 phải hoàn tất preflight G6 và đặt đơn Hotel 2 đêm thực (`D7→D9`). Chỉ cần trượt nửa ngày, team mất luôn cửa sổ chính và rơi vào cửa sổ dự phòng cuối (`D7 đặt → D8–D10`), còn **0 ngày đệm** trước cutoff cuối D10.
  2. Nếu phát hiện lỗi Hotel/Billing/Care vào D9–D10 và sửa vào D11, không còn đủ 2 đêm thực để diễn tập lại trước RC D12 (`master:71` thừa nhận phải NO-GO và dời RC).
  3. Matrix chưa nêu rõ các nhánh P0 khác (`19B early-ready`, `E49 trả pet hủy còn nợ`, `E45 hoàn cọc kèm ảnh Supabase`, `self-cancel ca`) có bắt buộc chạy trong G6 live hay chỉ bắt buộc ở G5.
- **Đề xuất sửa nhỏ nhất:**
  1. Phá nút thắt merge (`FR-V2-007`) để `A/B/C/D` merge xong trong D4 và `E` merge trong D5 → tạo **trọn 1 ngày đệm** trước khi đặt đơn G6 trên D6.
  2. Quy định đặt **1 đơn dự phòng gối đầu vào D9** (cho D10–D12, chỉ dùng nếu D11 có corrective nhỏ không đổi bước đặt/nhận) hoặc chấp nhận phạm vi tái diễn tập theo phân tích ảnh hưởng từng chặng.
  3. Ghi rõ trong `matrix:141–143` danh sách các luồng P0 bắt buộc chạy live trên G6 (2 đêm happy path + 1 đơn hủy/hoàn + 1 ca `19B` + 1 ca `E45` Supabase + 1 ca `self-cancel`) để tránh hiểu lầm khi nghiệm thu.
- **Owner:** TV1 | **Thời điểm:** Bắt buộc sửa trước khi giao việc. | **Cần TL/PO quyết định:** TL chốt danh sách luồng live G6.

---

#### `FR-V2-007` — Chuỗi merge 6 bậc nối tiếp `F0 → D → C → A → B → E` tự tạo 3 nút thắt chặn song song không cần thiết
- **Severity:** HIGH | **Confidence:** High | **Category:** Parallelization / File Ownership (Confirmed planning inefficiency)
- **File planning:** `2026-12-20-final-business-completion-plan.md:44–65`, `TV1:33–38`, `TV2:22`, `TV3:21–25`
- **Source path (`0682c92`):** `backend/src/PetSpa.Api/Services/Care/CheckinService.cs:188–201` (`ReassignAsync` đã có sẵn guard `HoaDon`, `TrangThaiChamSoc`, `CARE_UPDATE` và `HasCurrentShiftAsync`).
- **Vấn đề:**
  1. **Nút thắt `D → A2`:** TV3 giữ `CheckinService.cs` tới hết D3 chỉ để kiểm tra/chỉnh nhỏ `ReassignAsync` (vốn đã có guard tại `0682c92`), khiến TV1 `A2` (7h) bị khóa tới D4.
  2. **Nút thắt `C → B2`:** TV2 `B2` phải chờ `C` merge đầu D5 chỉ để đổi 1 chữ ký binding `[FromBody] ReturnCancelledRequest` cho `E49` trong `BookingPetsController.cs` và `IHandoverService.cs`.
  3. **Nút thắt `C → A3 → B`:** Gộp `A1` (độc lập), `A2` (chờ D), `A3` (chờ predicate `C`) vào chung 1 PR `feat/final-hotel` làm `A` chỉ merge được D5, kéo theo `B` sang D5–D6 và `E` sang D6.
- **Đề xuất sửa nhỏ nhất:**
  1. Chuyển `D1` (`CheckinService.ReassignAsync`, chỉ còn ~2h test/verify) từ TV3 sang TV1 (`A2`) → TV1 sở hữu trọn `CheckinService.cs`, xóa bỏ hoàn toàn cạnh `D → A`.
  2. Đưa binding `ReturnCancelledRequest` cho `E49` (với default `traTruocQuyetToan = false`, reject `true` bằng `409` tạm thời cho tới khi B2 bật) vào `F0` → xóa bỏ cạnh compile/file `C → B2` trên `BookingPetsController.cs`.
  3. Cho `A3` đọc `maBangChungSanSang` qua helper truy vấn tối giản (chốt trong F0 hoặc tách predicate nhận sau), giúp `D`, `C`, `A`, `B` chạy song song và merge trong **D3–D4**, còn `E` merge cuối **D5**.
- **Owner:** TV1 (TL) | **Thời điểm:** Trước khi giao việc (cập nhật ownership table). | **Cần TL/PO quyết định:** TL duyệt điều chỉnh ownership `D1` và F0 binding E49.

---

### MEDIUM Findings

#### `FR-V2-008` — 4 lỗi mô tả fixture và 7 ca test biên / race / phân quyền bị thiếu hoặc vô chủ trong QA Matrix
- **Severity:** MEDIUM | **Confidence:** High | **Category:** QA / Regression Test Matrix (Confirmed defect trong planning)
- **File planning:** `docs/qa/final-regression-test-matrix.md:11,14,53–54,67–84,95,115–116,124,126,130`
- **Vấn đề:**
  1. **4 fixture sai/mâu thuẫn:** `B18` (`matrix:124`) không dựng được từ `QA13` (`PENDING/CONFIRMED` có `R ≤ 0.3T`, không thể `R=510 > T=400` hay gọi E23; phải dựng từ đơn `IN_PROGRESS` đã hủy một phần); `B09` (`780`, `matrix:115`) không khớp `QA08` (`500`, 1 pet Hotel); `B10` (`matrix:116`) là đơn toàn hủy `IN_PROGRESS` chứ không phải `QA06`; `QA18` (`matrix:84`) ghi `Tháng trước D0-10` nhưng với `D0=2026-12-20` thì `D0-10` vẫn cùng tháng 12.
  2. **7 ca test thiếu/vô chủ:** (a) E13 Spa dời ca đơn, chặn Spa nhiều ca và race suất/phút chưa xuất hiện trong `QA01–18`; (b) Race `E12 ↔ E42` (`TV1:21` hoãn sau B, `TV2:17` không ghi) bị bỏ ngỏ ở cấp PR; (c) Race `E23 ↔ E44` và `E23 ↔ E22a` (từng cảnh báo ở `audit02:209`) bị rơi; (d) Biên hạn tiêm chủng E15 (`expiry == ngày nhận` vs hôm qua vs ngày tiêm tương lai); (e) Biên nửa đêm VN trên E70 (`17:30 UTC`); (f) Ca âm E49 (`traTruocQuyetToan=false` còn nợ → 409, pet chưa hủy/chưa nhận → 409); (g) Ca âm phân quyền (`GET /hotel-stays` chỉ có `BOOKING_READ` → 403; `early-ready` Admin chỉ có 1 trong 2 grant → 403); và chưa ghi rõ `C1` là owner của race `E16 ↔ E18/early-ready`.
- **Đề xuất sửa nhỏ nhất:** Sửa 4 dòng fixture (`B09/B10/B18/QA18`) và bổ sung 7 dòng test trên vào `matrix.md` + handoff `TV1/TV2/TV3` tương ứng (giao `E12↔E42` cho TV2 `FinalLedgerPostgresTests`, `E16↔E18/early-ready` cho TV3 `FinalCarePostgresTests`).
- **Owner:** TV1/TV2/TV3 | **Thời điểm:** Trước G1 (hoặc trong phiên chỉnh sửa planning).

---

#### `FR-V2-009` — Lệch nhỏ giữa Design §5 và F0 (`DUPLICATE_TRANSACTION` vs `INVALID_TRANSITION`, `page/pageSize` vs `trang/kichThuocTrang`, thu hẹp payload E38)
- **Severity:** MEDIUM | **Confidence:** High | **Category:** Contract Consistency (Confirmed drift)
- **File planning:** `F0-contract-freeze.md:29,35,56,60,62,85,109` vs `design.md:209,216,228`
- **Source path (`0682c92`):** `DepositsController.cs:165` (chỉ map `INVALID_TRANSITION`/`AMOUNT_MISMATCH`/`IDEMPOTENCY_CONFLICT` sang 409; mã khác rơi về 400).
- **Vấn đề:**
  1. `F0:85` đổi mã trùng giao dịch ngân hàng sang `409 INVALID_TRANSITION` (đúng với controller thực tế tại `0682c92`), khác đề xuất `DUPLICATE_TRANSACTION` ở `design.md:216` — cần ghi nhận chính thức khi cập nhật canonical.
  2. `GET /api/internal/hotel-stays` (`F0:35,109`) nhận query `page`/`pageSize` nhưng trả JSON `trang`/`kichThuocTrang` — tự tạo bất nhất với toàn bộ hệ thống (`E10`/`E38` dùng `trang`/`kichThuocTrang`).
  3. `F0:60,62` để ngỏ việc thu hẹp field `trackingCode` và `giaChot` khỏi response `E38` (đang che ở UI). Nếu không chốt trước F0, TV3/TV4 dễ lệch kỳ vọng khi test network payload.
- **Đề xuất sửa nhỏ nhất:** Đổi query `GET /api/internal/hotel-stays` về `trang`/`kichThuocTrang` (đồng nhất E10/E38); TL chốt 1 câu dứt khoát: (a) giữ `409 INVALID_TRANSITION` cho trùng chứng từ ngân hàng, và (b) **giữ nguyên DTO E38 ở backend (chỉ che UI theo 18A)** hoặc **xóa `trackingCode`/`giaChot` khỏi E38 ngay trong F0/C1**.
- **Owner:** TV1 (TL) | **Thời điểm:** Trong F0 trước khi ký.

---

#### `FR-V2-010` — Lệch mapping chéo giữa Master Plan, Matrix và 4 Handoffs (`AC05`, `AC10`, `AC19`, `AC26`, `CoreEnvelopeTests`, `CareOperation.cs`)
- **Severity:** MEDIUM | **Confidence:** High | **Category:** Documentation Consistency / Cold Start
- **File planning:** `TV1:11,13,17,47`, `TV2:20,27`, `TV3:11,21,23`, `master:33`, `matrix:15,20,29,46`
- **Vấn đề:**
  - `TV1:13,47` thiếu `Foundation/CoreEnvelopeTests` dù `matrix:46` xếp vào F0.
  - `TV3:23` cho phép `D1` (`feat/final-shifts`) giữ `CareOperation.cs` tới hết D3 nếu phải sửa `HasCurrentShiftAsync`, nhưng `master:33` xếp `C1` (`feat/final-care`) làm 3h ngay trong D3 — có rủi ro chồng nhánh nếu không ghi rõ `C1` không chạm `CareOperation.cs` trước SHA `D`.
  - Lệch cột AC giữa `matrix` và handoffs ở `AC05`, `AC10`, `AC19`, `AC26`.
- **Đề xuất sửa nhỏ nhất:** Đồng bộ 4 mã AC, thêm `CoreEnvelopeTests` vào `TV1:13,47`, và làm rõ quy tắc `CareOperation.cs` (hoặc loại bỏ hoàn toàn nếu chuyển `D1` sang TV1 theo `FR-V2-007`).
- **Owner:** TV1 | **Thời điểm:** Trước khi giao việc.

---

### LOW Findings

#### `FR-V2-011` — Tên skill `ponytail` không tồn tại trong 4 AI prompt, `O-021` (W2-E2) thiếu nhãn Deferred và thủ tục ghép JSON thủ công ở F0
- **Severity:** LOW | **Confidence:** High | **Category:** Cold Start UX & Simplicity
- **File planning:** `TV1:57`, `TV2:53`, `TV3:51`, `TV4:43`, `F0:10,102–132`, `design.md:64`
- **Vấn đề:** Cả 4 prompt triển khai đều gọi skill `ponytail` (không được cài đặt trong môi trường này); `O-021` (W2-E2 xem trước ảnh tiêm chủng) chưa có nhãn Deferred tường minh; F0 yêu cầu ghép tay JSON fixture rồi D2–D5 gửi thêm một đợt mẫu serialize nữa thay vì xuất thẳng từ `SharedDtoContractTests`.
- **Đề xuất sửa nhỏ nhất:** Bỏ `ponytail` khỏi 4 prompt (hoặc thay bằng nguyên tắc YAGNI/simplicity), xuất JSON fixture mẫu trực tiếp từ `SharedDtoContractTests` trong F0.
- **Owner:** TV1 | **Thời điểm:** Có thể sửa cùng đợt corrective planning hoặc trong F0.

---

## 6. Contract Freeze Review (F0)

### Kết luận riêng cho F0: **`F0 REQUIRES REVISION`**

**Lý do:** F0 (`F0-contract-freeze.md`) đã xác minh tốt hầu hết route thực tế tại `0682c92` (tách `ReturnCancelledRequest` khỏi `BookingCommand` vốn có `JsonUnmappedMemberHandling.Disallow`; dùng `409 INVALID_TRANSITION` theo `DepositsController:165`; giữ `400 VALIDATION_FAILED` cho E45 >5 MiB; chặn Admin bypass ở `BookingManagementService.GetRoleAsync:536`; lọc `CARE_EARLY_PROOF` trước ký ảnh E08; nhận diện `E52` đang trả 200 ở `BookingPetsController:469`; xác nhận `sprint1Adapter.collectInvoice` đang rơi `nganHang` trong khi `sprint2Adapter` đã gửi đủ E42). Tuy nhiên, F0 chưa sẵn sàng ký duyệt vì **5 điểm chưa đủ để 4 dev + 4 AI làm độc lập không phải tự quyết**:

1. **Thiếu nhánh `DA_DAP_UNG` trên đơn `CANCELLED` ở E42 (`FR-V2-001`):** F0:54,84 chỉ nói "ghi muộn không hồi sinh đơn", không ghi delta bỏ chặn `409` khi `deposit.TrangThaiYeuCau == DA_DAP_UNG` mà `booking.TrangThai == CANCELLED` (trường hợp bắt buộc của `QA14d`).
2. **Thiếu định nghĩa cấu trúc class DTO C# cho E10b/E38 (`FR-V2-004`):** Cấm thêm `laPhatSinh` vào `OrderService` chung nhưng chưa chỉ rõ `InternalBookingPet` / `InternalOrderService` và việc tách `CareTaskBookingPet` khỏi kế thừa `BookingPet`.
3. **Bất nhất tham số phân trang `GET /api/internal/hotel-stays` (`FR-V2-009`):** Input dùng `page`/`pageSize` nhưng output trả `trang`/`kichThuocTrang` (`F0:35,109`).
4. **Chưa chốt phạm vi response E38 (`FR-V2-009`):** `F0:60,62` vẫn treo câu hỏi có xóa `trackingCode`/`giaChot` khỏi `CareTaskBookingPet` hay chỉ che trên UI.
5. **Khả năng hoàn thành trong 1 ngày (D1):** **KHÔNG KHẢ THI** với quy trình hiện tại vì F0 bị cột vào 11h proof nối tiếp của TV2 (5h) và TV3 (6h) trước khi ký và chạy CI G4. Nếu tách proof PostgreSQL vào TDD của module (chỉ chạy 2h kiểm tra tĩnh trước F0) và bổ sung binding `E49` (default `false`), **F0 hoàn toàn hoàn thành được trong 1 ngày (6–7h thực tế)**.

---

## 7. Architecture, Data Integrity và Concurrency

Kiểm chứng tĩnh trực tiếp trên source `0682c92`:

| Khu vực | Xác minh từ source `0682c92` | Đánh giá & Rủi ro còn lại |
| :--- | :--- | :--- |
| **Hotel, Booking & Capacity (7.1)** | `BookingManagementService.GetRoleAsync:536` có bypass `employee.VaiTro == Role.ADMIN`. `CheckinService.ReassignAsync:188–201` đã có sẵn guard `HoaDon`, `TrangThaiChamSoc`, `CARE_UPDATE` và `HasCurrentShiftAsync`. | Kế hoạch A1/A2/A3 nắm đúng lỗi hiện hành. Cần đảm bảo `GET /hotel-stays` kiểm grant `BOOKING_APPROVE` tường minh (không dùng `GetRoleAsync`). |
| **Early-ready 19B (7.2)** | `NhatKyChamSocConfiguration.cs` có `loai_nhat_ky varchar(40)`, check `object_path IS NOT NULL OR ghi_chu IS NOT NULL`, index `(chi_tiet_don_id, ghi_nhan_at)`. `CareOperation.cs:54–110` kiểm actor và replay trước lock/transaction. | **Không cần schema amendment nếu dùng `AuditLog` trong cùng `BookingRowLock` để so thứ tự mutation.** Tuy nhiên thứ tự tie-timestamp giữa `E16`/`E20`/`E21`/`E61` và `E18` vẫn **phải kiểm chứng trên PostgreSQL thực** (phải chắc chắn `E20` trong `ExtraChargeService` cũng ghi `AuditLog` cùng `BookingRowLock` hoặc so được mốc thời gian/ID tin cậy). Không có circular dependency compile. |
| **Deposit, Refund & Ledger (7.3)** | `DepositAccounting.cs:10–28` tính `G` động (`forfeited ? Max(0, R - K - H) : 0`). `InvoiceService.cs:250–253` tính `K = Min(T, Max(0, R - H))` (không trừ `F` 2 lần). `HoanCocConfiguration.cs` có unique `RequestId`. **`BookingManagementService.cs:301` giữ nguyên `DA_DAP_UNG` khi hủy muộn/no-show → `DepositService.cs:204` chặn `409` khi nhận thêm 200k!** | **CRITICAL (`FR-V2-001`):** Phải sửa `DepositService.RecordReceiptAsync` cho phép nhận tiền muộn khi `booking.TrangThai == CANCELLED` dù `deposit.TrangThaiYeuCau == DA_DAP_UNG`, và tính `G` trước khi add `GiaoDichThu` mới. Ngoài ra `InvoiceService` nên gọi chung `DepositAccounting.Calculate` để đảm bảo 1 công thức duy nhất (`R - H - G`). |
| **Bank Transfer E42/E26 (7.4)** | `GiaoDichThuConfiguration.cs:42` **đã có sẵn** filtered unique index `ix_giao_dich_thu_ngan_hang_ma_giao_dich` (`WHERE ngan_hang IS NOT NULL AND ma_giao_dich IS NOT NULL`). `InvoiceService.cs:409–419` chưa gán `NganHang`. `DepositService.cs:145–152` mới chỉ `Trim()` (chưa `ToUpperInvariant()`) và chỉ dùng `AnyAsync` (không bắt `PostgresException 23505`). `DepositsController.cs:165` map `INVALID_TRANSITION` → 409. | **Có thể đạt chống trùng nguyên tử xuyên E42/E26 & xuyên booking mà KHÔNG cần migration**, bằng cách chuẩn hóa `Trim().ToUpperInvariant()` ở cả 2 service, lưu `NganHang` ở `InvoiceService` và bắt `23505` trên đúng constraint `ix_giao_dich_thu_ngan_hang_ma_giao_dich` → trả `409 INVALID_TRANSITION`. Giữ fallback thủ công 13A cho dữ liệu lịch sử cũ (null/mixed case). |
| **Handover & Invoice (7.5)** | `BookingPetsController.cs:486` bind `E49` bằng `BookingCommand` (`Disallow` extra fields). `BookingPetsController.cs:469` trả `200 OK` cho E52. | Thiết kế `ReturnCancelledRequest` riêng và dùng chung `BookingRowLock` cho `E47/E48/E49/E19` là chính xác. Cần bổ sung test race `E23↔E44` và `E23↔E22a` (`FR-V2-008`). |
| **Scheduling & Self-cancel (8)** | `WorkScheduleService.cs:367–410` ghi `AuditLog` (`SHIFT_CANCEL`, `DangKyCa`, `DoiTuongId = registrationId`, `Truoc`, `KetQua`) trong cùng transaction xóa `DangKyCa`. Nhưng `ExecuteMutationAsync` hardcode `adminOnly = operation != "SHIFT_REGISTER"` và `FindReplayAsync` chưa kiểm `DoiTuongId`. | **Schema hiện tại ĐỦ** để xác minh ownership + replay sau delete qua `AuditLog` tombstone (không cần migration), miễn `FindReplayAsync` kiểm thêm `DoiTuongId == registrationId` và đối chiếu `MaNhanVien` từ snapshot `Truoc`/`KetQua`, khóa `EmployeeScheduleLock` đúng thứ tự với `E29/E55`. |

---

## 8. Frontend, UX và Privacy

Xác minh trực tiếp trên source `0682c92`:

- **Adapters & E42/E26:**
  - `sprint1Adapter.js:473–476` (`collectInvoice` — E26) hiện **đang làm rơi `nganHang`**. Kế hoạch thêm passthrough ở F0 (FR-011) là chính xác.
  - `sprint2Adapter.js` (`confirmDepositReceipt` — E42) đã truyền đủ `nganHang` và `maGiaoDich`.
  - Quyết định **không tách `LiveDepositReceipt` trong F0** (giữ inline E42 ở `LiveSpaBookingDetail.vue` do TV4 sở hữu, và workspace E42 ở `LiveDepositsRefundsWorkspace.vue` do TV2 sở hữu) là **hợp lý về mặt Ponytail**, tránh dependency chéo lớn — với điều kiện cả 2 component đều phải mở nhánh cọc muộn (`FR-V2-001`) và dùng chung vector validation.
- **UI Cọc muộn (`FR-V2-001`):** Cả `LiveSpaBookingDetail.vue:10` lẫn `LiveDepositsRefundsWorkspace.vue:31` đều khóa `v-if="...trangThaiYeuCau === 'CHO_THU'"`. Phải cập nhật cả 2 file cho `HET_HAN`/`HUY` và đơn `CANCELLED`.
- **P0 `O-003` (`FR-V2-005`):** `TV4:17` bị mất yêu cầu mở form check-in/đổi KTV/extra/hủy pet **inline trong `<article>` từng pet** của `LiveSpaBookingDetail.vue`. Phải khôi phục tường minh.
- **Privacy 18A & Mixed Capability:**
  - `AppLayout.vue:42` hiện mount `<BookingNotifications />` vô điều kiện cho mọi route — do đó yêu cầu FR-003 (guard mount theo route, không chỉ ẩn CSS, để tài khoản mixed `CARE_UPDATE + BOOKING_APPROVE` khi vào Care không lộ mã tracking qua chuông/DOM/polling) là **chính xác 100%**.
  - Lưu ý: Phiên review chỉ kiểm tĩnh; toàn bộ hành vi layout `1366×768` / `390×844`, focus/keyboard, giữ filter trang 2, `busy`/`uncertain` khi timeout, và kiểm tra DOM/Network của mixed capability **chỉ có thể xác minh khi chạy browser live trong G2/G5/G6**.

---

## 9. File Ownership và Dependency Graph

### Đánh giá ma trận ownership hiện tại
- **Điểm mạnh:** Không có file nào bị 2 owner ghi đồng thời trong cùng đợt. Các file nhạy cảm (`BookingManagementService`, `BookingProjection`, `DepositService`, `InvoiceService`, `HandoverService`, `WorkScheduleService`, `LiveSpaBookingDetail`) đều có single-writer rõ ràng.
- **3 nút thắt nhân tạo do phân công hiện tại:**
  1. `CheckinService.cs`: TV3 `D1` giữ đến hết D3 → khóa TV1 `A2` đến D4 (trong khi `ReassignAsync` đã có guard ở `0682c92`).
  2. `BookingPetsController.cs` + `IHandoverService.cs`: TV3 `C1` giữ đến đầu D5 → khóa TV2 `B2` đổi binding `E49` đến D5.
  3. `EarlyReadyEvidence.cs`: TV3 `C1` giao đầu D5 → khóa TV1 `A3` (và toàn bộ PR `A` gồm cả `A1`/`A2`) đến D5 → khóa PR `B` đến D5–6 → khóa PR `E` đến D6.

### Dependency Graph thực tế vs Đề xuất tối ưu

```mermaid
flowchart LR
    subgraph Current["Phiên 08 hiện tại (6 bậc nối tiếp → dồn D5-D6)"]
        F0c["F0 (D1 - quá tải)"] --> Dc["D (D3)"]
        Dc --> Cc["C (D5)"]
        Dc --> Ac["A (D5)"]
        Cc --> Ac
        Cc --> Bc["B (D5-6)"]
        Ac --> Bc
        Bc --> Ec["E (D6 - mất buffer G6)"]
    end
```

```mermaid
flowchart LR
    subgraph Proposed["Đề xuất tối ưu (3 sóng song song → dư buffer D6)"]
        F0p["F0 (D1: DTO + public guard + E26 + E49 binding)"] --> Dp["D: Shifts only (D3)"]
        F0p --> Cp["C: Care + 19B (D4)"]
        F0p --> Ap["A: Hotel + Checkin/D1 (D4)"]
        F0p --> Bp["B: Billing + E47/48/49 (D4)"]
        Dp --> Ep["E: Ops FE Live (D5)"]
        Cp --> Ep
        Ap --> Ep
        Bp --> Ep
    end
```

---

## 10. PR Strategy, Merge Order và Rollback

- **Phiên 08:** 6 PR (`F0 → D → C → A → B → E`). Không có circular dependency, nhưng là chuỗi nối tiếp 6 bậc làm dồn merge vào D5–D6.
- **Đề xuất giữ nguyên 6 PR nhưng đổi cấu trúc phụ thuộc & thứ tự merge thành:**
  **`F0 (D1)` → song song `D (D3)`, `C (D4)`, `A (D4)` → `B (D4–đầu D5)` → `E (D5)`**
  - *Điều kiện để mở song song:*
    1. Chuyển `D1` (`CheckinService.ReassignAsync`) sang `A2` (TV1 giữ trọn `CheckinService.cs`).
    2. Đưa binding `ReturnCancelledRequest` của `E49` (default `traTruocQuyetToan = false`) vào `F0` → `B2` không phải chạm `BookingPetsController.cs` hay chờ `C`.
    3. `A3` đọc `maBangChungSanSang` qua helper tối giản (hoặc nhận predicate `C` ngay khi `C` merge sáng D4, trước khi `A` merge chiều D4).
    4. `B` chỉ còn phụ thuộc logic tích hợp với `A` (test `E12↔E42`) nên có thể hoàn tất dev/unit từ D2–D4 và rebase nhẹ sau `A` để merge cuối D4 / sáng D5.
- **Rollback order:** `E → B → A → C → D → F0` là đúng chiều consumer trước producer. **Lưu ý an toàn:** không rollback guard lọc `CARE_EARLY_PROOF` khỏi public E08 (FR-002) nếu đã có dữ liệu proof trong DB; không revert giao dịch tiền thật — chỉ khóa nhánh ghi lỗi và đối soát thủ công.

---

## 11. Independent Workload Estimation

Đơn vị: **giờ tập trung thực tế** (bao gồm đọc source, TDD, PostgreSQL concurrency tests, Vitest, browser validation, self/AI/peer review, corrective sớm và triage CI; không double-count; không tính AI là thành viên thứ 5).

### 11.1. So sánh Phiên 08 vs Ước lượng độc lập (D1–D5)

| Thành viên | Phiên 08 (D1–D5) | Độc lập: Optimistic | Độc lập: Realistic (giữ plan hiện tại) | Độc lập: Realistic (sau tối ưu Ponytail) | Độc lập: Pessimistic |
| :--- | :---: | :---: | :---: | :---: | :---: |
| **TV1** (F0 + A1/A2/A3 + R) | 36h | 26h | **38h** | **33h** (nhận D1 +2h, bỏ thủ công F0 -3h, giảm rebase -4h) | 52h |
| **TV2** (B1/B2/B3 + R) | 37h | 28h | **41h** (thêm `FR-V2-001` +2h, tăng `R` +2h) | **34h** (gộp proof 5h vào TDD -4h, dời smoke ghép sang D6 -3h) | 56h |
| **TV3** (C1 + D1 + D2 + R) | 36h | 25h | **37h** | **29h** (chuyển D1 -4h, gộp proof 6h vào TDD -4h) | 50h |
| **TV4** (E1 + E2 + R) | 35h | 24h | **36h** (thêm `O-003` & E42 muộn +2h, bớt baseline thừa -1h) | **30h** (dời 6h live cross-module smoke sang D6) | 48h |
| **Tổng D1–D5** | **144h** | **103h** | **152h** | **126h** | **206h** |

*(Ghi chú: D6–D12 giữ dự toán 84h trên 140h khả dụng ở mức 5h/ngày — nếu dời 9h live cross-module smoke của TV2/TV4 sang D6, D6–D12 dùng 93h/140h, vẫn dư 47h buffer cho G5/G6/corrective).*

### 11.2. Đánh giá 3 kịch bản Capacity (D1–D5)

| Kịch bản | Capacity thực (D1–D5) | Effort Realistic (Plan hiện tại: 152h) | Effort Realistic (Sau tối ưu: 126h) | Critical Path & Khả năng đạt deadline 14 ngày |
| :--- | :---: | :---: | :---: | :--- |
| **A. 5 ngày × 5h/người/ngày** | **100h** (25h/người) | **Thiếu 52h** (TV1 -13h, TV2 -16h, TV3 -12h, TV4 -11h) | **Thiếu 26h** (TV1 -8h, TV2 -9h, TV3 -4h, TV4 -5h) | **KHÔNG ĐẠT** nếu giữ cứng D1–D5 và không tăng giờ. Chỉ đạt nếu chuyển thêm 1 ngày impl sang D6 (làm mất buffer G6) hoặc tăng lên **6,5h/ngày** trong 5 ngày. |
| **B. 4 ngày × 5h/người/ngày** | **80h** (20h/người) | **Thiếu 72h** | **Thiếu 46h** | **NO-GO.** Không thể hoàn thành trọn bộ P0; bắt buộc xin PO cắt bớt phạm vi P0 (không tự cắt). |
| **C. 1 thành viên mất 1 ngày** | **95h** (ở mức 5h/ngày) hoặc **123,5h** (ở mức 6,5h/ngày) | **Thiếu 57h** (5h/ngày) | Ở mức **6,5h/ngày (32,5h/người)**: TV3/TV4 gánh được; nếu TV1 hoặc TV2 mất 1 ngày sẽ **thiếu 6–8h riêng người đó** → tràn sang D6. | Đạt được deadline 14 ngày **chỉ khi** áp dụng tối ưu Ponytail + mức 6,5h/ngày + có kế hoạch dự phòng chuyển bớt task (VD: TV3 hỗ trợ TV2 test E49/ledger hoặc TV1 hỗ trợ TV2 review). |

> [!IMPORTANT]
> **Khuyến nghị quản trị:** Không dùng trần **8h tập trung/ngày** (rủi ro kiệt sức và sai sót tiền/quyền rất cao), và cũng **không giả vờ đủ giờ ở mức 5h/ngày**. Phương án khả thi nhất để giữ trọn P0 và deadline 14 ngày là: **Áp dụng tối ưu Ponytail (giảm D1–D5 từ 152h xuống 126h) + xin team xác nhận mức 6,5h tập trung/ngày trong 5 ngày D1–D5 (130h capacity, còn 4h buffer)**, rồi trở về 5h/ngày từ D6–D12.

---

## 12. QA, Regression và Release Readiness

- **Oracle tài chính (`QA14a–f` và `B01–B20`):** Toàn bộ 26 ca đã kiểm toán số học — khớp `K + G + H ≤ R`, `0 ≤ F ≤ H`, `K = min(T, R − H − G)`, `C = T − K`, không trừ `F` hai lần.
- **CI Workflow (`.github/workflows/ci.yml` tại `0682c92`):** Xác nhận CI **chạy thật** trên `pull_request` vào `feat/sprint3-enterprise-readiness` với `postgres:17`, `PETSPA_TEST_POSTGRES`, `.NET 10`, `Node 22` (`npm run test` + `npm run build`), và tổng hợp file `.trx`. Yêu cầu G4 hoàn toàn khả thi.
- **Cần sửa trước G1 (`FR-V2-008`):** Sửa 4 fixture sai (`B09`, `B10`, `B18`, `QA18`), bổ sung 7 ca test/race/biên/quyền thiếu, và ghi rõ owner cho `E12↔E42` (TV2) và `E16↔E18/early-ready` (TV3).
- **Diễn tập Hotel 2 đêm thực tế (G6):** Phải giữ nguyên quy tắc không chỉnh đồng hồ production. Do đó **bắt buộc có 1 ngày đệm trước D6** (đạt được khi phá nút thắt merge `FR-V2-007`), đặt 1 đơn dự phòng gối đầu vào D9 nếu cần bảo vệ D11 corrective, và chốt danh sách các nhánh P0 chạy live trong G6 (`FR-V2-006`).
- **Release Gate:** Đủ khả năng bảo vệ tiền, quyền, trạng thái pet và đối soát **sau khi** bổ sung `FR-V2-001` (cọc muộn trên `DA_DAP_UNG` cancelled) và các ca race còn thiếu trong `FR-V2-008`.

---

## 13. Cold Start Review TV1–TV4

Giả lập từng thành viên mở phiên AI hoàn toàn mới chỉ với `AGENTS.md` + handoff + tài liệu dẫn chiếu:

| Tiêu chí Cold Start (18 điểm tóm gọn) | TV1 | TV2 | TV3 | TV4 |
| :--- | :---: | :---: | :---: | :---: |
| Biết điểm bắt đầu, branch & base SHA (`origin/feat/sprint3-enterprise-readiness`) | Thiếu tên ref ở dòng 3 | Thiếu tên ref ở dòng 3 | Thiếu tên ref ở dòng 3 | Thiếu tên ref ở dòng 3 |
| Đọc đúng section, hiểu business rule không cần hỏi PO | Tốt | **Thiếu đường `DA_DAP_UNG` cancelled + UI cọc muộn** | Tốt | **Rơi P0 `O-003` (form inline theo pet) & thiếu UI cọc muộn** |
| Whitelist file được/không được sửa & owner dependency | Thiếu `CoreEnvelopeTests` | Tốt (nhưng chờ `C` cho E49) | Chồng nhẹ `CareOperation.cs` D3 | Thiếu tên spec `HotelStayList` |
| Fixture, test command, negative/race/retry/rollback | Tốt | Thiếu `E12↔E42`, `E23↔E44` | Tốt | **Copy-paste nhầm `WebApplicationFactory`/`Postgres`** |
| Browser evidence, DoD, PR template & AI guardrail | Dính skill `ponytail` | Dính skill `ponytail` | Dính skill `ponytail` | Thiếu setup live baseline D1 + `ponytail` |
| **Xếp hạng độc lập** | **READY WITH MINOR CHANGES** | **REQUIRES REVISION** | **READY WITH MINOR CHANGES** | **REQUIRES REVISION** |

---

## 14. Pre-mortem và Top Risks

### 5 nguyên nhân có khả năng cao nhất khiến demo D12 thất bại

| # | Nguyên nhân thất bại tại D12 | Dấu hiệu cảnh báo sớm | Ngày phải phát hiện | Owner | Phòng tránh | Dự phòng |
| :---: | :--- | :--- | :---: | :---: | :--- | :--- |
| 1 | **F0 trượt sang D2–D3 vì kẹt 11h proof D1 & chưa chốt class DTO C#** | Cuối D1 chưa có PR F0 mở hoặc CI F0 đỏ | Cuối D1 | TV1 | Bỏ proof tách rời 11h, chốt class DTO C# trước F0 (`FR-V2-002`, `FR-V2-004`) | Tách F0 tối thiểu (chỉ DTO + public guard + E26) để mở khóa A/B/C/D sáng D2 |
| 2 | **Thất bại live demo `QA14d` (tiền chuyển thêm sau no-show bị 409 / ẩn nút UI)** | Test E42 trên đơn `NO_SHOW` `DA_DAP_UNG` fail ở G1/G2 | D2 | TV2 + TV4 | Sửa ngay `FR-V2-001` ở cả `DepositService` và 2 màn hình Vue | Nếu UI chưa kịp, chỉ cho phép Admin ghi ở `LiveDepositsRefundsWorkspace` trước, không để tắc backend |
| 3 | **Trễ merge PR B/E sang D6–D7 làm lỡ cửa sổ Hotel 2 đêm thực** | D4 chưa merge xong C hoặc A | Cuối D4 | TV1 | Phá 3 nút thắt merge (`FR-V2-007`) để B xong D4, E xong D5 | Kích hoạt cửa sổ dự phòng `D7 đặt → D8–D10`; nếu lỡ D7 thì báo dời RC sớm |
| 4 | **Corrective D11 chạm luồng Hotel/Checkout làm mất bằng chứng 2 đêm thực** | Bug High xuất hiện ở chặng D9–D10 | D9 | TV1 + TV2 | Chạy G5 full PostgreSQL từ D8; chỉ merge fix có phân tích ảnh hưởng | Đặt sẵn 1 đơn Hotel 2 đêm dự phòng vào D9 (`D10–D12`) để chạy lại nếu cần |
| 5 | **Lệch SHA / open PR trên GitHub sau `0682c92` gây conflict lớn khi mở PR** | Preflight phát hiện commit mới trên `origin/feat/sprint3-enterprise-readiness` | Trước D1 | TV1 | Bắt buộc chạy `git ls-remote` + kiểm tra PR trên máy có mạng trước khi tách nhánh | Chạy diff `0682c92..<SHA>` và cập nhật lại whitelist trước khi phát lệnh D1 |

### Trả lời trực tiếp 10 câu hỏi chốt (§16)

1. **Có thể giao việc nguyên trạng không?** **KHÔNG.**
2. **Có thể bắt đầu riêng F0 không?** **CHƯA** — cần 1 lượt sửa planning nhỏ (~1–2h) để chốt `FR-V2-001`, `FR-V2-004`, `FR-V2-009` và preflight GitHub `FR-V2-003` trước khi mở F0.
3. **Có thể bắt đầu feasibility task nào trước không?** **CÓ** — sau khi xác minh SHA GitHub, có thể chạy ngay kiểm tra tĩnh/nhanh (≤2h) cho `19B` (`AuditLog` ordering của `E20/E21/E61/E16`) và `GiaoDichThu` unique index mà không sửa code.
4. **Task nào tuyệt đối chưa được implement?** Toàn bộ 5 nhánh module (`A`, `B`, `C`, `D`, `E`) và việc sửa canonical `api-contract.md` / `scope-and-decisions.md` chưa được bắt đầu khi chưa qua preflight GitHub, chưa chốt giờ công và chưa có SHA F0 xanh.
5. **Có cần phiên corrective planning trước implementation?** **CÓ** — 1 phiên corrective ngắn (tập trung sửa đúng các mục bắt buộc ở §15, ~60–90 phút), không viết lại toàn bộ plan.
6. **Có cần PO quyết định thêm điều gì thực sự quan trọng?** **KHÔNG cần hỏi lại 25 quyết định PO** nếu team xác nhận được mức **6,5h/ngày** trong D1–D5 sau khi tối ưu xuống 126h. Chỉ cần hỏi PO nếu team chỉ có tối đa 5h/ngày (thiếu 26h) hoặc 4 ngày (thiếu 46h).
7. **Team có khả năng hoàn thành 14 ngày không?** **CÓ, có điều kiện:** (a) áp dụng tối ưu Ponytail giảm D1–D5 xuống ~126h, (b) phá 3 nút thắt merge để E xong trong D5, và (c) cam kết 6,5h tập trung/ngày trong D1–D5.
8. **Merge order có cần điều chỉnh không?** **CÓ:** Đổi từ nối tiếp 6 bậc `F0→D→C→A→B→E` sang `F0` → song song `D, C, A` → `B` → `E` (`FR-V2-007`).
9. **Có cần cân lại workload không?** **CÓ:** Chuyển `D1` từ TV3 sang TV1 (`A2`), gộp 11h proof tách rời vào TDD, tăng `R` cho TV2 từ 3h → 5h, chuyển ~6–9h smoke UI ghép sang D6.
10. **Nếu chỉ được sửa 5 điểm trước khi giao việc:**
    1. Sửa `FR-V2-001` (nhánh `DA_DAP_UNG` trên đơn `CANCELLED` ở `DepositService` + mở UI E42 cọc muộn ở TV2 & TV4).
    2. Chốt `FR-V2-002` + `FR-V2-007` (bỏ proof tách rời 11h D1, chuyển `D1` sang TV1, đưa E49 binding vào F0, chốt giờ công 6,5h/ngày và tăng `R` cho TV2).
    3. Chạy preflight GitHub `FR-V2-003` và ghi tường minh `origin/feat/sprint3-enterprise-readiness` vào 4 handoff.
    4. Chốt thiết kế class DTO C# trong F0 (`FR-V2-004`) + đổi `hotel-stays` sang `trang`/`kichThuocTrang` + chốt phạm vi E38 (`FR-V2-009`).
    5. Sửa `TV4` handoff (`FR-V2-005`: khôi phục P0 `O-003` inline form, xóa boilerplate backend, thêm hướng dẫn live baseline D1).

---

## 15. Recommended Corrections

### A. Bắt buộc sửa trước khi giao việc (Phiên corrective ngắn trước D1)

| Finding | File cần sửa | Section | Nội dung đề xuất | Owner | Effort | Dependency | Verification | Deadline |
| :--- | :--- | :--- | :--- | :---: | :---: | :--- | :--- | :---: |
| `FR-V2-001` | `F0`, `TV2`, `TV4` | Bảng E42, B1, E1 | Cho phép E42 nhận tiền muộn trên đơn `CANCELLED` dù `deposit.TrangThaiYeuCau == DA_DAP_UNG`; mở UI E42 trên `HET_HAN`/`HUY`/`CANCELLED` ở cả `LiveDepositsRefundsWorkspace` và `LiveSpaBookingDetail`. | TV1 + TV2 | 20m | Không | Cross-check `QA14d` | Trước D1 |
| `FR-V2-002`, `FR-V2-007` | `master`, `F0`, `TV1–TV4` | Capacity, Đường găng, D1 | Thay 11h proof tách rời D1 bằng 2h kiểm tĩnh + TDD; chuyển `D1` sang TV1 `A2`; đưa binding E49 (default `false`) vào F0; đổi merge order sang `F0 → (D,C,A) → B → E`; tăng `R` TV2 lên 5h; chốt 6,5h/ngày D1–D5. | TV1 | 40m | TL duyệt giờ | Tổng giờ ≤ capacity từng TV; D1 wall-clock ≤ 8h | Trước D1 |
| `FR-V2-003` | `master`, `TV1–TV4` | Header dòng 3 | Chạy preflight GitHub thực trên máy có mạng; ghi SHA mới nhất và tên ref `origin/feat/sprint3-enterprise-readiness` vào 4 handoff. | TV1 | 15m | Kết nối GitHub | Log `git ls-remote` + danh sách open PR | Trước D1 |
| `FR-V2-004`, `FR-V2-009` | `F0` | DTO E10b/E38, `hotel-stays` | Chốt cấu trúc class C# (`InternalBookingPet`/`InternalOrderService`, tách `CareTaskBookingPet`); đổi query `hotel-stays` về `trang`/`kichThuocTrang`; chốt dứt khoát có thu hẹp payload E38 hay giữ UI-only. | TV1 | 20m | TL duyệt | Không còn ambiguity compile C# | Trước D1 |
| `FR-V2-005` | `TV4` | E1, Kiểm chứng | Khôi phục P0 `O-003` (inline form trong `<article>` pet); xóa đoạn `WebApplicationFactory`/`PostgresWebApplicationFactory`; thêm hướng dẫn chạy local live baseline D1 và tên spec `HotelStayList`. | TV1 / TV4 | 15m | Không | Cold Start TV4 đạt READY | Trước D1 |
| `FR-V2-006` | `master`, `matrix` | G6 Rehearsal | Ghi rõ danh sách luồng P0 bắt buộc trên G6 và đơn dự phòng gối đầu D9 cho trường hợp corrective D11. | TV1 | 10m | `FR-V2-007` | D6 có buffer 24h sau merge E | Trước D1 |

### B. Có thể xử lý trong F0 / Trước G1

| Finding | File cần sửa | Section | Nội dung đề xuất | Owner | Effort | Dependency | Verification | Deadline |
| :--- | :--- | :--- | :--- | :---: | :---: | :--- | :--- | :---: |
| `FR-V2-008` | `matrix`, `TV1–TV3` | B09/B10/B18/QA18, Race | Sửa 4 fixture sai; thêm 7 ca biên/race/auth thiếu (`E12↔E42` ở TV2, `E16↔E18/early-ready` ở TV3, `E23↔E44`, `E23↔E22a`, E13 Spa, biên vaccine/UTC, E49 âm, 403 grant). | TV1/TV2/TV3 | 30m | Không | Matrix sạch mâu thuẫn | Trước G1 (D1) |
| `FR-V2-010` | `TV1–TV3`, `matrix` | Header AC, Test filter | Đồng bộ `AC05/10/19/26`; thêm `CoreEnvelopeTests` vào `TV1:13,47`. | TV1 | 10m | Không | Khớp 100% giữa 7 file | Trước G1 (D1) |

### C. Có thể xử lý trong PR / Có thể hoãn

| Finding | File cần sửa | Nội dung đề xuất | Owner | Thời điểm |
| :--- | :--- | :--- | :---: | :--- |
| `FR-V2-011` | `TV1–TV4`, `F0` | Bỏ tên skill `ponytail` trong 4 prompt; xuất JSON mẫu từ `SharedDtoContractTests` trong PR F0; đánh dấu `O-021` (W2-E2) là Deferred khi cập nhật docs. | TV1 | Trong PR F0 hoặc hoãn |

---

## 16. Decisions Required from Tech Lead / PO

Chỉ 4 quyết định thực sự cần Tech Lead phê duyệt trước khi mở khóa:

1. **[TL — Bắt buộc] Chốt mức giờ tập trung D1–D5:** Chấp nhận phương án tối ưu Ponytail (126h) + cam kết **6,5h tập trung/ngày** trong D1–D5 (130h capacity), **HOẶC** nếu giữ cứng 5h/ngày (100h) thì phải trình PO dời lịch / cắt nguyên luồng P0.
2. **[TL — Bắt buộc] Duyệt tái cấu trúc ownership & merge order (`FR-V2-007`):** Chuyển `D1` (`CheckinService.ReassignAsync`) sang TV1 `A2`, đưa binding `E49` (default `false`) vào F0, và gộp 11h proof D1 vào TDD module.
3. **[TL — Bắt buộc] Chốt phạm vi payload E38 (18A — `FR-V2-009`):** Chỉ che `trackingCode`/`giaChot` ở UI KTV (ít rủi ro tương thích nhất), hay xóa hẳn khỏi response DTO `CareTaskBookingPet` trong F0/C1?
4. **[TL — Bắt buộc] Chốt danh sách luồng live G6 & xác nhận preflight GitHub (`FR-V2-003`, `FR-V2-006`):** Chạy `git ls-remote` + kiểm tra open PR trên máy có kết nối mạng và ghi SHA chính thức làm base.

*(Không cần hỏi lại bất kỳ quyết định nào trong 25 quyết định PO đã chốt ở §8).*

---

## 17. Final Go/No-Go Checklist

- [ ] **GitHub Preflight:** Đã xác minh HEAD mới nhất của `origin/feat/sprint3-enterprise-readiness`, danh sách open PR và không trùng 6 tên nhánh trên remote (`FR-V2-003`).
- [ ] **Capacity Signed Off:** Đã chốt bảng giờ thực tế/ngày của TV1–TV4, tăng `R` cho TV2 ≥ 5h và loại bỏ tắc nghẽn D1 (`FR-V2-002`).
- [ ] **FD-05 / QA14d Closed:** Đã bổ sung nhánh `DA_DAP_UNG` trên đơn `CANCELLED` ở `DepositService` và mở UI cọc muộn ở cả TV2 & TV4 (`FR-V2-001`).
- [ ] **F0 DTO & Naming Locked:** Đã chốt class DTO C# cho E10b/E38 (`FR-V2-004`), thống nhất `trang`/`kichThuocTrang` cho `hotel-stays` và chốt phạm vi payload E38 (`FR-V2-009`).
- [ ] **TV4 Cold Start Fixed:** Đã khôi phục P0 `O-003` (inline form theo pet), xóa boilerplate backend và bổ sung hướng dẫn live baseline D1 (`FR-V2-005`).
- [ ] **Parallel Merge & G6 Buffer:** Đã cập nhật merge order mở song song `D, C, A → B → E` để có buffer trước D6 và chốt luồng live G6 (`FR-V2-006`, `FR-V2-007`).
- [ ] **QA Matrix Cleaned:** Đã sửa 4 fixture sai (`B09/B10/B18/QA18`) và gán owner cho 7 ca biên/race/auth còn thiếu (`FR-V2-008`, `FR-V2-010`).

---

## 18. Final Verdict và Recommended Next Session

- **Final Verdict:** **NO-GO (chưa giao nguyên trạng cho 4 thành viên).**
- **Recommended Next Session:** Chạy **1 phiên Corrective Planning ngắn (~60–90 phút)** để áp dụng đúng 6 mục bắt buộc ở §15A + chạy preflight GitHub trên máy có mạng. Ngay sau khi Tech Lead ký 4 quyết định ở §16 và xác nhận SHA preflight, chuyển sang **bắt đầu PR F0 (D1)** — không cần thêm vòng review nặng nào nữa.
