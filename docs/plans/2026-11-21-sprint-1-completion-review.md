# Tổng hợp Review Kế hoạch Hoàn thành Sprint 1 (Cho Codex chỉnh sửa)

**Tài liệu mục tiêu cần sửa:** `docs/plans/2026-11-21-sprint-1-completion.md` (hiện 73 dòng)  
**Nguồn tổng hợp:** EGM Goldfish Review (Stages 5–9: Zoom Out, Comprehension, Design/Structural/Style Critic, Intermediate Zoom Out, Implementation Readiness & Codebase Details Audit).

---

## Hướng dẫn cho Codex trước khi sửa

1. **Giữ tài liệu gọn (~95–125 dòng):** Đây là kế hoạch hoàn thành Sprint 1 mang tính thực thi, không phải RFC mới. Áp dụng nguyên tắc **chỉ giữ những gì cần để triển khai không mơ hồ**.
2. **Kiểm chứng trên nhánh `origin/develop` (`e8e9af5`) trước khi chốt 2 điểm drift:**
   - Kiểm tra `TargetFramework` thực tế trên `origin/develop` so với `.github/workflows/ci.yml` (`net10.0` hiện có trên nhánh local `feat/issue-05-auth-login`).
   - Kiểm tra xem PR #23 trên `origin/develop` có thực sự đổi `chi_tiet_don.tinh_trang_long` sang JSONB + `FUR_CONDITIONS` hay không (trên nhánh local và `api-contract.md:133` hiện vẫn là enum 4 giá trị `FurCondition?`).
3. **Không phạm vào mục "Không nên làm (Anti-Ceremony / YAGNI)" ở cuối file này.**

---

## 🔴 BLOCKERS — Bắt buộc xử lý / Chốt quyết định

### B1. Xung đột Schema & Contract với `FUR_CONDITIONS` / mảng JSONB
- **Vị trí:** L23, L64, L70
- **Vấn đề:** Kế hoạch yêu cầu *"Xác định cách cấp `FUR_CONDITIONS` ngoài development seed trong tài liệu triển khai, giữ tương thích mảng JSONB của dữ liệu đã migrate"* và test admin tắt mã lông đã dùng. Điều này:
  - Trái với `api-contract.md` (§3.1 `Checkin`, L133), `system-design.md` (§4.10, L307) và `ChiTietDon.cs:26` / `FurCondition.cs` (chỉ có 1 enum 4 giá trị `BINH_THUONG/ROI_NHE/ROI_NANG/VE_RAN`, không có endpoint Admin quản lý mã lông).
  - Đẩy quyết định thiết kế xuống lúc implement (vi phạm Zero-Decision Rule) và trỏ tới *"tài liệu triển khai"* không tồn tại.
- **Yêu cầu sửa:** Kiểm tra `origin/develop` và chọn dứt khoát **1 trong 2**:
  - **(a)** Gỡ bỏ `FUR_CONDITIONS` / JSONB, quay về đúng enum `FurCondition` đã khóa trong `api-contract.md`; hoặc
  - **(b)** Nếu giữ JSONB do PR #23 đã migrate, ghi rõ cần **Schema/Contract Amendment** theo `sprint-1-core-plan.md` §5.1, chỉ định rõ cơ chế seed ngoài Development (migration SQL hoặc idempotent startup seeder), schema JSONB cụ thể và đường dẫn file tài liệu cần cập nhật.

### B2. Chưa định nghĩa kiến trúc lưu/truy xuất ảnh & đảo ngược thứ tự Task + ranh giới External I/O
- **Vị trí:** L7, L23, L47 (Task 02), L53 (Task 03), L64 (Task 05)
- **Vấn đề:**
  - Kế hoạch yêu cầu upload file ở **Task 02** (`E04 vaccinationFileKey`) và **Task 05** (`E15/E17/E18`), kiểm tra quyền xem ảnh theo booking ở **Task 03** (`E08`) và **Task 05**, nhưng cơ chế upload/storage (`503 STORAGE_UNAVAILABLE`, *"URL truy xuất có kiểm soát"*) lại đặt ở **Task 05** (sau Task 02 và Task 03).
  - `api-contract.md` không có endpoint proxy tải ảnh nào trong 68 operations, `NhatKyChamSoc` chỉ lưu `ObjectPath`, CI không có Supabase Storage, và `system-design.md:28-29` quy định Signed URL 5 phút.
  - L7 yêu cầu dùng chung transaction cho một thao tác nghiệp vụ nhưng không tách External I/O (Storage upload, SMTP email) ra khỏi SQL transaction.
- **Yêu cầu sửa:**
  - Đưa abstraction `IFileStorageService` lên **Task 01** (trước Task 02) để dùng chung cho `E04`, `E08`, `E15`, `E17`, `E18`.
  - Chốt rõ cơ chế *"URL truy xuất có kiểm soát"* (Signed URL ngắn hạn 5 phút theo `system-design.md` hay proxy endpoint mới + route/auth/status code) và test double/fake adapter dùng trong `WebApplicationFactory<Program>` / CI.
  - Ghi rõ ranh giới External I/O ở mục `Kiến trúc`: **Storage upload chạy trước SQL transaction** (rollback DB → best-effort delete trong `catch`, lỗi storage trả `503 STORAGE_UNAVAILABLE` không đổi state); **SMTP chạy sau commit** (lỗi trả `emailDelivery: "FAILED"`, không rollback booking).

### B3. Thiếu điều kiện `>= 1` pet không bị hủy trong M2-04 (lỗi Vacuous Truth)
- **Vị trí:** L15, L24
- **Vấn đề:** L15 viết *"Chỉ hoàn tất booking khi invoice đã `PAID` và mọi pet không hủy đã `DONE`."* Thiếu điều kiện bắt buộc của `scope-and-decisions.md` **M2-04**: phải có **`>= 1` pet không bị hủy**. Trong LINQ/C#, `.Where(p => p.State != CANCELLED).All(p => p.State == DONE)` trả `true` trên tập rỗng, có thể chuyển nhầm đơn đã hủy toàn bộ pet (nhưng có hóa đơn thanh toán M2-05) sang `COMPLETED`.
- **Yêu cầu sửa:** Đổi L15 thành: chỉ chuyển booking sang `COMPLETED` khi `invoice == PAID`, **còn `>= 1` pet không bị hủy**, và mọi pet đó đã `DONE`.

### B4. Mâu thuẫn & trì hoãn cấu hình runtime/CI (`net9.0` vs `net10.0`) đến Task 06
- **Vị trí:** L37, L72
- **Vấn đề:** L72 ghi *"Baseline target `net9.0`... Việc đổi target sang .NET 10 cần quyết định riêng"* và đẩy sang Task 06. Thực tế trên nhánh local (`PetSpa.Api.csproj:4`, `PetSpa.Core.csproj:4`, `PetSpa.Tests.csproj:4`), `.github/workflows/ci.yml:60` (`dotnet-version: '10.0.x'`) và `system-design.md:8` đều là `net10.0`. Trì hoãn đến Task 06 sẽ làm gãy CI ở Tasks 01–05.
- **Yêu cầu sửa:** Chốt runtime/CI parity ở bước **trước Task 01** (xác nhận `origin/develop` dùng `net9.0` hay `net10.0`, và chỉ rõ file `.csproj` hoặc `.github/workflows/ci.yml` cần chỉnh tương ứng).

### B5. Thiếu tham số cấu hình Rate Limiter cho `E01 POST /api/auth/login`
- **Vị trí:** L43
- **Vấn đề:** L43 viết *"Bổ sung limiter đúng contract"*, nhưng `api-contract.md` §1 và `system-design.md:629` không chốt số lần cho phép, cửa sổ thời gian, partition key (IP / username / IP+username) hay cách tính `Retry-After` cho E01.
- **Yêu cầu sửa:** Ghi rõ dùng ASP.NET Core built-in `AddRateLimiter`/`UseRateLimiter`, chốt cụ thể permit limit, window, partition key, response `429 RATE_LIMITED` + header `Retry-After`, và cách test rate limit cô lập trạng thái với các test khác.

### B6. Thiếu thiết kế lưu trữ Idempotency, canonical hóa fingerprint và mã HTTP khi replay
- **Vị trí:** L47, L52, L57–58, L64–65
- **Vấn đề:** 9 operations (`E04`, `E11`, `E12`, `E15`, `E17`, `E18`, `E19`, `E23`, `E26`) yêu cầu idempotency + fingerprint + trả `409 IDEMPOTENCY_CONFLICT` khi lệch payload hoặc tái sử dụng cho pet khác, trong khi 33 bảng schema đã freeze (`sprint-1-core-plan.md:115`). Kế hoạch chưa chỉ rõ:
  1. Bảng/cột/unique constraint nào lưu `requestId`, payload fingerprint và kết quả replay (vd. `audit_log` hay cột riêng).
  2. Cách tạo fingerprint cho request `multipart/form-data` có file (`E04`, `E15`, `E17`, `E18` — vd. hash JSON payload + metadata/hash file).
  3. Mã HTTP trả về khi replay các endpoint tạo mới (`201` ở `E04`, `E18`, `E23` → replay trả `200` hay `201` theo `api-contract.md` §1).
- **Yêu cầu sửa:** Bổ sung 1 đoạn ngắn trong mục `Kiến trúc` chốt rõ 3 điểm trên dùng chung cho cả 9 operations.

### B7. Lỗi đánh máy `PR #13` thay vì `Issue #13`
- **Vị trí:** L73
- **Vấn đề:** L73 viết *"xác nhận PR #13 và các PR sửa đều đã vào `develop`"*, trong khi `#13` là Issue (PR hiện đã đến `#23`, `#24`).
- **Yêu cầu sửa:** Đổi thành `PR triển khai Issue #13`.

---

## 🟡 MAJORS — Cần làm rõ để thực thi nhất quán

### M1. Chốt cơ chế dùng chung (Cross-Cutting) và bất biến khóa / EF Core
- **Vị trí:** L7, L42–43, L47, L52, L57–58, L63–65
- **Yêu cầu sửa:** Trong mục `Kiến trúc`, gom 4 cơ chế dùng chung và 3 bất biến concurrency:
  1. **FR01 quyền từ DB:** 1 cơ chế ASP.NET Core Authorization policy/handler chung đọc `NhanVienQuyen` (áp dụng cho cả `BOOKING_APPROVE`, `INVOICE_CREATE`, `INVOICE_COLLECT` ở E26, `CARE_UPDATE`/`PHOTO_UPLOAD`).
  2. **Tính công suất Spa (`E03` & `E04`):** Chỉ định 1 service/helper dùng chung (không tự giữ đồng bộ 2 nơi).
  3. **Thứ tự khóa & EF Core:** Luôn khóa `don_dat_lich` trước `hoa_don` (kể cả `E26` Checkout để tránh deadlock với `E19` Handover); luôn đọc lại row tươi từ DB sau `SELECT ... FOR UPDATE` (tránh stale entity từ EF Core Change Tracker); khi 2 request cùng `request_id` chạy song song đụng lỗi PostgreSQL `23505`, catch và đọc lại bản ghi đã commit để so sánh fingerprint.

### M2. Lỗ hổng quy trình: PR #24 còn Open, người duyệt PR khi Tech Lead làm solo, "nhánh tích hợp"
- **Vị trí:** L5, L13, L28, L59, L69
- **Yêu cầu sửa:**
  - **PR #24 (L13):** Bổ sung nhánh *"nếu PR #24 vẫn còn Open khi bắt đầu Task 01/04"* (merge trước nếu pass CI/DoD, hoặc đóng PR #24 và mở nhánh Task 04 sạch từ `develop`). Viết lại câu *"thực hiện cùng task Billing bằng PR sửa"* cho rõ nghĩa.
  - **Review/Approval (L5, L28, L59):** Xác nhận thành viên nào review/approve PR của Tech Lead (đặc biệt quy định ≥2 approvals cho luồng tiền Task 04 theo `sprint-1-core-plan.md` §5.2), hoặc ghi rõ ngoại lệ governance nếu có.
  - **Nhánh tích hợp (L28, L69):** Nêu rõ là `develop` (hay một nhánh tích hợp riêng).

### M3. Xung đột `ApiResponse<T>` Success Envelope với `CoreEnvelopeTests.cs` & thiếu file ở Task 01
- **Vị trí:** L32, L43
- **Vấn đề:** `api-contract.md:12` định nghĩa Success envelope gồm 3 trường (`success`, `data`, `message`), trong khi `ApiResponse<T>.Ok` hiện serialize 6 trường và `CoreEnvelopeTests.cs:23-30` đang assert đủ 6 key; `ApiResponse<T>.Fail` đang để `Errors = null` thay vì `[]`; `AuthController.cs:30,41` và `GlobalExceptionMiddleware.cs:27` đang truyền `null` nhưng bị thiếu trong bảng Task 01.
- **Yêu cầu sửa:** Chốt rõ ở Task 01 có ẩn các trường lỗi `null` trên `Ok` (và cập nhật `CoreEnvelopeTests.cs`) hay giữ 6 key; bắt buộc `errors ?? []` trong `Fail`; bổ sung `AuthController.cs` và `GlobalExceptionMiddleware.cs` vào phạm vi Task 01.

### M4. Thiếu `WebApplicationFactory` kết hợp PostgreSQL + JWT & đặt `PETSPA_TEST_POSTGRES` quá muộn
- **Vị trí:** L16, L37, L48, L69, L73
- **Vấn đề:** Hiện có `PostgresTestDatabase.cs`, nhưng `SeedApplicationFactory` dùng Postgres không có `Jwt:SecretKey`, còn `AuthApplicationFactory` có JWT nhưng dùng `UseInMemoryDatabase` (không test được lock/transaction). Ngoài ra, `PETSPA_TEST_POSTGRES` chỉ xuất hiện ở dòng cuối (L73) dù L16 yêu cầu dùng cho mọi task.
- **Yêu cầu sửa:** Nêu tên fixture + biến môi trường `PETSPA_TEST_POSTGRES` (và cơ chế cô lập DB theo test) ngay ở `Baseline và phạm vi` (L16); ghi rõ tạo 1 `WebApplicationFactory` dùng chung kết hợp Postgres + JWT trong `backend/tests/PetSpa.Tests/Infrastructure/`.

### M5. Thiếu cột lưu tiền thực nhận / tiền thừa / bằng chứng ở `GiaoDichThu` (`E26`)
- **Vị trí:** L58
- **Vấn đề:** `GiaoDichThu.cs` không có cột `soTienThucNhan`, `soTienDaTraLai`, `bangChungTraThua`, nhưng schema đang freeze.
- **Yêu cầu sửa:** Chỉ rõ nơi lưu các trường này (ví dụ trong `AuditLog.Sau`/`KetQua` và/hoặc `GiaoDichThu.GhiChu`) để đảm bảo lưu trữ và kiểm tra xung đột replay khi `soTienDaTraLai` thay đổi.

### M6. Test bị tách/hoãn ở Task 03 gây mâu thuẫn với nguyên tắc không skip test
- **Vị trí:** L28, L52, L53, L73
- **Vấn đề:** L52 (`Cancel_RacingCheckIn_OnlyLegalOutcomeCommits`) và L53 (tích hợp kiểm tra ảnh booking trong `E08`) bị hoãn đến sau Task 05, trong khi L28 yêu cầu chạy pass từng task và L73 cấm skip test.
- **Yêu cầu sửa:** Chuyển hẳn phần tích hợp kiểm tra ảnh lên Task 01/03 (khi `IFileStorageService` đã có từ Task 01) và ghi rõ mỗi ca kiểm tra thuộc task nào thì viết và chạy pass ngay tại task đó (không viết test skip ở Task 03).

### M7. Bổ sung các chi tiết & mã lỗi còn thiếu ở Tasks 01–05
- **Task 01 (L42):** Ghi rõ `400 VALIDATION_FAILED` cho payload sai; đổi `slot thiếu` → `slot không tồn tại`; ghi rõ lỗi trả về cho input ngoài phạm vi Sprint 1 (`maCombo`, `maLoaiPhong`, nhiều ngày, slot đóng/ngày nghỉ).
- **Task 02 (L47–48):** Chốt format tracking code (`TRK-XXXX` theo `api-contract.md:251` hay 8 ký tự alphanumeric + số lần retry trùng); chỉ rõ interface `IEmailSender` + test double cho ca lỗi email sau commit; nêu rõ `ownership` đang kiểm tra quan hệ nào; nêu rõ Sprint 1 chỉ kiểm tra cờ `EXTENSION_SETTINGS.otpEmail` (không kéo OTP/MailKit đầy đủ từ Sprint 3).
- **Task 03 (L52):** Chốt cột sort ổn định của `E10a` (vd. `tao_at DESC, id DESC`) và hành vi khi `kichThuocTrang > 100`; chốt mã lỗi cho `E12` (non-Admin hủy `<2h` → `403 FORBIDDEN`, `NO_SHOW` sớm → `409 INVALID_TRANSITION`, hủy sau khi đã check-in 1 phần); nếu triển khai đủ các biến thể `Cancel` ở Sprint 1 thì ghi rõ là chủ động làm sớm so với Issue #7.
- **Task 04 (L57–59):** Thay `Command` bằng tên DTO cụ thể; đổi `kiểm tra một invoice hiệu lực` → `đảm bảo tối đa một invoice hiệu lực`; chốt format `soHoaDon`, giá trị `qr` ở Sprint 1, mã lỗi thiếu `bangChungTraThua` (`400 VALIDATION_FAILED`), nguồn kiểm tra `INVOICE_COLLECT` từ DB, và cách verify DI (`ValidateOnBuild` hoặc test resolve).
- **Task 05 (L63–65):** Ghi rõ mã quyền thay vì *"có quyền care"* (`CARE_UPDATE`, `PHOTO_UPLOAD`); chốt cách khớp ca `APPROVED` (theo giờ hiện tại `Asia/Ho_Chi_Minh` với `ca_lam_viec` hay theo `khung_gio_id` của booking); chốt action/payload `audit_log` khi Admin override; đổi `Lưu ... điều kiện hoàn tất` → `cập nhật trạng thái booking sang COMPLETED khi đủ điều kiện` và thay `dấu bàn giao` bằng tên trường cụ thể (vd. `thời điểm bàn giao`).

### M8. Chuẩn hóa cấu trúc, phạm vi file và độ cao (Altitude)
- **Vị trí:** Toàn tài liệu (L3–L73)
- **Yêu cầu sửa:**
  - **Cấu trúc:** Đưa `Kiến trúc` thành H2 (`## Kiến trúc`); hạ `## 01`–`## 06` thành H3 (`### 01`–`### 06`) dưới một H2 `## Chi tiết các task`.
  - **Bảng Target Scope (L30–37):** Dùng đường dẫn tương đối nhất quán từ root repo (hoặc `backend/`), gắn nhãn `[Create]`/`[Modify]`, thay các cụm mơ hồ (`DTO Booking`, `test Care`, `fixture`), thêm `TrackingService.cs`, `AuthController.cs`, `GlobalExceptionMiddleware.cs`, và ánh xạ rõ `#9/#10/#12` với `E15/E17/E18/E19`.
  - **Độ cao (Altitude):** Thay 25+ tên method xUnit PascalCase cứng nhắc bằng các bất biến/hành vi cần kiểm chứng ngắn gọn.
  - **Ngữ cảnh đầu file:** Thêm 2 câu ngắn trong `Baseline và phạm vi` nêu lý do cần sửa các endpoint đã có ở `e8e9af5`; gom Non-Goals vào 1 dòng rõ (Hotel/đặt cọc, combo, hủy từng pet E47, hủy hóa đơn E25, tích hợp Vue); bổ sung link `UC10`, `Q01–Q08` ở `Nguồn chuẩn` (L9); giải thích ngắn trong ngoặc cho `THU_GON`, `KhungGioDatLich`, `fingerprint` (hash payload).

---

## 🟢 NITS — Dọn dẹp văn phong & chi tiết nhỏ

1. **`AuditLog.TraceId` giới hạn `varchar(40)` (`AuditLogConfiguration.cs:22`):** Lưu ý cắt/guard `HttpContext.TraceIdentifier` khi ghi `AuditLog` ở Tasks 02–05 nếu vượt 40 ký tự.
2. **E02 số truy vấn cố định (L41):** Nêu rõ pattern truy vấn (vd. 4 truy vấn `AsNoTracking()` độc lập) hoặc cách assert thay vì chỉ nêu yêu cầu chung.
3. **Build gate (L73):** Thay *"build sạch"* bằng `0 errors, 0 warnings` (khớp `sprint-1-core-plan.md:143`).
4. **Chuẩn hóa thuật ngữ & câu chữ:**
   - Thống nhất `operations` vs `endpoint` (L3/L5/L16) và `trạng thái` vs `state` (L47/L52/L63–65).
   - L3: Làm rõ *"toàn bộ luồng"* (luồng chính + nhánh hủy/từ chối phủ đủ 15 operations).
   - L15: *"mọi pet không hủy"* → *"mọi pet không bị hủy"*.
   - L16: *"chạy filter của test để xác nhận fail đúng lý do"* → *"chạy `dotnet test --filter` để xác nhận fail với lỗi kỳ vọng"*.
   - L23: *"người dùng xin ảnh"* → *"người dùng truy cập ảnh"* và map về cả Task 03 (`E08`) lẫn Task 05.
   - L24: Tách câu mô tả Task 06 cho đồng đều định dạng `<tình huống> → Task XX`.
   - L47–48: *"pet riêng biệt"* → *"số pet phân biệt"*; *"thiếu proof"* → *"thiếu file `vaccinationFileKey`"*.
   - L69: Thêm chữ `nhánh` trước `` `test/issue-13-e2e-spa-flow` ``; L72: thống nhất `` `net9.0` `` / `` `net10.0` ``.

---

## 🚫 KHÔNG NÊN LÀM (Anti-Ceremony / YAGNI Guardrails từ Stage 8)

Để tránh phình tài liệu từ 73 dòng thành RFC 300 dòng, **KHÔNG** thực hiện các đề xuất mang tính hình thức nặng từ Stage 7:
- **Không** viết mục `Alternatives Considered` dài dòng để tranh luận lại kiến trúc đã khóa trong `AGENTS.md` / `system-design.md` (như `PetSpaDbContext` trực tiếp hay `FOR UPDATE` vs `SERIALIZABLE`). Nếu cần, chỉ ghi tối đa 2–3 dòng cho quyết định cấp kế hoạch (Tech Lead làm solo; xử lý PR #24).
- **Không** viết bài luận `Problem Statement`, `Risks & Limits` hay lặp lại NFR đã có sẵn (Neon PgBouncer port 6543, `<500ms` latency). Chỉ cần 2 câu tóm tắt lỗ hổng baseline ở `e8e9af5` và 3–4 gạch đầu dòng rủi ro thực thi (PR #24, `.NET 9/10` CI, reviewer PR, rollback file upload).
- **Không** thiết kế background job/outbox dọn file mồ côi cho Sprint 1 — chỉ dùng best-effort delete trong `catch` khi rollback SQL.
- **Không** chép lại toàn bộ 15 HTTP method/route và bảng glossary từ `api-contract.md` vào kế hoạch — chỉ ghi nhãn ngắn trong bảng Task (vd. `E10a list / E11 confirm / E12 cancel`) để tránh drift với Single Source of Truth.

---

## Traceability Matrix

| Hạng mục tổng hợp | Nguồn Stage |
|---|---|
| **B1** (`FUR_CONDITIONS` / JSONB drift) | Stage 5 B1 · Stage 6 M1/M4 · Stage 8 B1 · Stage 9 B1/M10 |
| **B2** (Media storage, thứ tự Task, External I/O) | Stage 5 B2 · Stage 7 B4 · Stage 8 B2 · Stage 9 B2 |
| **B3** (M2-04 `>= 1` pet không bị hủy) | Stage 7 B3 · Stage 8 B3 |
| **B4** (Runtime/CI `net9.0` vs `net10.0`) | Stage 5 M1 · Stage 7 M4 · Stage 8 M1 · Stage 9 B3 |
| **B5** (E01 Rate Limiter params) | Stage 5 M2 · Stage 9 B4 |
| **B6** (Idempotency storage, multipart hash, replay code) | Stage 5 M2 · Stage 7 M1 · Stage 9 B5 |
| **B7** (`PR #13` typo) | Stage 6 Nit 6 · Stage 8 M3 · Stage 9 B6 |
| **M1** (Cross-cutting reuse & locking/EF invariants) | Stage 5 M2 · Stage 7 M1 · Stage 8 M2 · Stage 9 M6/M8 |
| **M2** (PR #24, reviewer solo, nhánh tích hợp) | Stage 5 Nit 2 · Stage 6 M3 · Stage 7 M2/M3 · Stage 8 M3 |
| **M3** (`ApiResponse<T>` & Task 01 files) | Stage 9 M1/M2 |
| **M4** (Postgres+JWT fixture & `PETSPA_TEST_POSTGRES`) | Stage 6 M2 · Stage 9 M3 |
| **M5** (`GiaoDichThu` gross/change/evidence) | Stage 9 M4 |
| **M6** (Task 03 deferred tests vs no-skip) | Stage 6 Nit 7 · Stage 9 M5 |
| **M7** (Edge-case error codes & specs Tasks 01–05) | Stage 5 Nit 1 · Stage 9 M6/M7/M8/M9 |
| **M8** (Structure, Target Scope, Altitude, Links) | Stage 5 M3 · Stage 6 M1/M4/M5 · Stage 7 M5–M8 · Stage 8 §3 · Stage 9 M1 |
| **Nits** (`TraceId`, E02 query, 0 warnings, wording) | Stage 6 Nit 8 · Stage 7 Nit 1–9 · Stage 9 Nit 1–6 |
