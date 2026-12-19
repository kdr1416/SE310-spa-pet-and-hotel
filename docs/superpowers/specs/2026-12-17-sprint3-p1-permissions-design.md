# Sprint 3 — S3-P1 Permissions & Role Management — Design

Ngày: 2026-12-17\
Owner: TV1 (Tuấn). Reviewer dự kiến: TV2.\
Branch: feat/sprint3-p1-permissions\
Integration: feat/sprint3-enterprise-readiness\
Trạng thái: APPROVED — người dùng duyệt toàn bộ spec trong chat ngày 17/12/2026. Implementation plan đã được người dùng duyệt và cho phép native execution; implementation Task 1–7 hoàn tất ở worktree (chưa commit): backend 1087/1087, frontend 548/548, build OK; G3 (tích hợp O1/X1) và G4 (UAT live) còn PENDING — xem handoff 2026-12-17-s3-p1-handoff.md.

## 1. Mục tiêu, nguồn và ranh giới

Cho Admin quản lý grant và đổi ADMIN ↔ STAFF trên account có sẵn bằng E53/E60, có audit, replay và bảo vệ các cam kết vận hành. Chuyển phần tương ứng của màn Quản lý nhân viên sang live theo lựa chọn của người dùng trong phiên này.

Nguồn canonical:

- [API contract](../../design/api-contract.md): registry E53/E60; DTO PermissionsWrite, RoleWrite, Employee; mục 1 về error envelope/idempotency; mục 5 E52/53/60.
- [Scope and decisions](../../requirements/scope-and-decisions.md): D03, D18, D23; phân biệt ghi chú đề xuất dưới D18 với yêu cầu đã duyệt.
- [Sprint 3 spec](2026-12-03-sprint3-enterprise-readiness-design.md): Wave 3, R2.2, R7.0 và schema seed.
- [Sprint 3 plan](../plans/2026-12-03-sprint3-enterprise-readiness-plan.md): S3-P1, S3-X1, S3-O1, TV1 và review TV2.
- [Authorization review](../reviews/2026-12-03-sprint3/delta2_r70_plan_review_report.md): M10, permission phải kiểm trong service; [triage](../reviews/2026-12-03-sprint3/response.md).
- Source code được khảo sát trực tiếp tại baseline bda02ac; tài liệu không khẳng định những endpoint mới đã được triển khai.

Không thuộc scope: CRUD account, khóa/mở account, reset password, role RECEPTION/SPA, chỉnh schema/migration, thay authentication framework/JWT model, policy engine chung, thay nghiệp vụ Email Outbox, OTP, analytics, tự hủy booking/ca hoặc tự đổi assignment. Không bootstrap/cấp quyền trên DB thật hoặc DB dùng chung.

## 2. Bằng chứng context và baseline

### 2.1 Git, công cụ và kiểm thử

- Origin: kdr1416/SE310-spa-pet-and-hotel. Fetch integration ngày 17/12/2026, HEAD bda02ac, merge PR #85. Lịch sử có merge #76, #82, #84, #85.
- Worktree riêng: C:/Users/LENOVO/.codex/worktrees/s3-p1-permissions/FinalProject. Không checkout/ghi đè workspace develop và các worktree khác; không commit/push/PR.
- Đã đọc AGENTS.md và .codex/instructions.md ở workspace gốc. Worktree mới không có .codex/instructions.md vì local-only. Hướng dẫn cũ ép pooler port 6543 mâu thuẫn AGENTS.md mới: theo AGENTS.md, lấy host/port từ Neon Console; không đụng Neon trong P1.
- Đã đọc skill codebase-memory. Session không cung cấp các tool list_projects/index_status/check_index_coverage của codebase-memory. Worktree mới không có .codegraph nên không dùng index ở workspace develop để suy luận source của integration; không tự index. Dùng rg và đọc source có mục tiêu làm fallback. Không tuyên bố graph coverage đã được kiểm.
- Backend: đã chạy dotnet test backend/PetSpa.sln -m:1, live spike bị tắt trong process test. Kết quả 979 total, 614 pass, 365 fail, 0 skipped. Trong số failures: 361 lỗi PostgreSQL 28P01 authentication; 4 lỗi Npgsql đọc stream/kết nối bị đóng. Chưa xác nhận được baseline 979/979. Không sửa assertion hoặc tự thay credentials/quyền DB để làm xanh.
- Test fixture PostgresTestDatabase chỉ nhận loopback, tạo/migrate/drop petspa_test_<GUID> do fixture sở hữu. Không chạy migration Neon hoặc service live.
- Backend restore/build trong lệnh test có warning NU1903 cho Microsoft.Bcl.Cryptography 10.0.2; là quan sát baseline, chưa nâng dependency trong task.
- Frontend: npm ci theo lockfile, bỏ lifecycle scripts; npm test đạt 56 files / 491 tests pass. Không đổi package.json/package-lock.json.
- Evidence local: .tmp-backend-baseline.log, .tmp-frontend-baseline.log và .tmp/s3-p1-baseline/s3-p1-baseline.trx. Artifacts không đưa vào commit.
- Không coi 3 live spike tests no-op trong suite là nghiệm thu Neon/Storage/SMTP.

### 2.2 Implementation đang có

| Khu vực | Hiện trạng và hệ quả |
|---|---|
| NhanVien | Role chỉ ADMIN/STAFF; IsActive, UpdatedAt; không có lock state độc lập hoặc security stamp. UI “Đã khóa” tương ứng inactive. |
| Quyen | Catalog DB; MaQuyen tối đa 60 ký tự. DbInitializer có 26 code, gồm CUSTOMER_RISK_MANAGE/REPORT_READ. Không tạo catalog mới từ payload E53. |
| NhanVienQuyen | Composite PK (NhanVienId, MaQuyen), FK Restrict, metadata CapBoiId/CapAt/CreatedAt/UpdatedAt. Grant là explicit DB row. |
| JWT | TokenService phát id/username/role/jti, không chứa grant. Token hiện còn hợp lệ sau đổi role; role claim có thể cũ. |
| Backend authz | Controller dùng Authorize; service đọc active/role/grant DB. CareOperation, WorkScheduleService, reports, overview yêu cầu grant. BookingCreateController, BookingManagementService và CustomerLookupService có một số ADMIN override. Không có một policy “ADMIN luôn toàn quyền” nhất quán. |
| Employee API | AuthController chỉ có login và trả Employee snapshot. Chưa có E53/E60 hoặc API đọc danh sách/catalog grant/current employee cho UI quản lý. Assignment candidates chỉ gồm người đủ điều kiện theo ca; không thay thế employee directory. |
| Audit/replay | AuditLog có Truoc/Sau/LyDo/ActorId/CreatedAt, RequestId/Fingerprint/KetQua; unique theo actor/action/requestId. Đủ lưu kết quả có cấu trúc, không cần schema mới. |
| Concurrency | Services dùng transaction, advisory lock, FOR UPDATE và recheck authorization/replay; EmployeeScheduleLock phối hợp schedule/check-in/demo seeder. |
| Frontend | AdminStaffView.vue dùng getStaff/changeRole qua operationClient, hiện fallback mock cả live. Form tạo account và khóa account cũng là mock. Không có permission editor. |
| Session/UI | auth.initAuth ở live chỉ đọc localStorage, không hỏi server. Router gọi initAuth khi điều hướng. App.vue có đồng bộ thay session giữa tab và reset private workspace. canAccess có ADMIN bypass cho nhiều capabilities, riêng REPORT_READ đọc grant. STAFF_MANAGE còn gộp SCHEDULE_APPROVE và PERMISSION_MANAGE. |
| Seed | DbInitializer bổ sung grant còn thiếu cho seed accounts khi bootstrap lại; không phải công cụ bảo toàn việc thu hồi quyền. DemoScheduleSeeder kiểm đúng role/grant, không tự cấp lại. |

Các source anchors: backend/src/PetSpa.Core/Entities/Identity/*; Data/Configurations/NhanVien* và AuditLogConfiguration; Controllers/Identity/AuthController.cs; Services/Identity/TokenService.cs; Services/Care/CareOperation.cs; Services/Scheduling/WorkScheduleService.cs; Services/SpaCapacityCalculator.cs; frontend/src/stores/auth.js; frontend/src/utils/permissions.js; frontend/src/views/admin/AdminStaffView.vue.

### 2.3 Dependency và phiên song song

- [PR #66](https://github.com/kdr1416/SE310-spa-pet-and-hotel/pull/66): GitHub API xác nhận open, merged=false; head 0c3648467ae58e83da190032693405557ff27bdd, base integration. Chứa AdminOperationsController/Service, AdminOpsDto và sửa Program.cs cùng capacity tests. Không có dependency cứng để P1 dùng E53/E60: làm từ baseline integration, không cherry-pick/merge/rebase PR này.
- Diff ba chấm của #66 có nhiều merge base; chỉ dùng để nhận diện vùng sửa. Không dùng diff hai HEAD để quy toàn bộ code còn thiếu trên PR thành ownership của X1.
- Worktree O1 cùng baseline lúc khảo sát; sau đó xuất hiện spec local chưa track: docs/superpowers/specs/2026-12-17-sprint3-o1-outbox-admin-design.md. Đây là snapshot đề xuất, chưa xem như đã duyệt.
- O1 đề xuất dùng SYSTEM_CONFIG, không đổi permissions model hoặc IEmailOutbox, không sửa Program.cs/DbInitializer/permissions.js. Router, AppLayout và api-contract là shared files.
- P1 giữ nguyên tên SYSTEM_CONFIG và không sửa logic worker/outbox. Policy mới giới hạn việc cấp grant cho STAFF cần được báo qua người dùng cho O1/TV2 trước khi sửa shared contract. Không tự nhắn phiên khác hoặc mặc định đã phối hợp.

## 3. Quyết định và yêu cầu

### 3.1 Đã chốt từ canonical docs

| ID | Yêu cầu |
|---|---|
| R01 | E53 PUT /api/admin/employees/{id}/permissions, PERMISSION_MANAGE, trả Employee, 200. |
| R02 | E60 PUT /api/admin/employees/{id}/role, PERMISSION_MANAGE, ADMIN ↔ STAFF, trả Employee, 200. |
| R03 | E53/E60 Admin-only; giữ ít nhất một Admin hoạt động; thay đổi có hiệu lực request tiếp theo. |
| R04 | Cả hai request có requestId UUID và lyDo 1..1000. Mutation phải có replay/fingerprint và audit có cấu trúc, đúng error envelope. |
| R05 | Không mở CRUD account/reset password, không thêm role; giữ booking/assignment/capacity invariants. |

R03 đã có ở API contract, trong khi ghi chú dưới D18 còn gọi một phần là đề xuất. Spec này ghi nhận drift về mức độ chốt; không trình bày toàn bộ security policy dưới đây là nội dung D18.

### 3.2 Người dùng đã xác nhận trong phiên thiết kế

| ID | Quyết định |
|---|---|
| U01 | E60 giữ grant, không tự cấp khi nâng role; chặn hạ role nếu còn grant chỉ dành cho ADMIN. |
| U02 | E53/E60 chặn tự đổi role và tự sửa grant của tài khoản actor. |
| U03 | Scope gồm E53/E60, UI live và các API read tối thiểu; không có live CRUD account. |
| U04 | Thu hồi CARE_UPDATE bị chặn nếu còn pet phụ trách chưa DONE/CANCELLED hoặc làm công suất ca hiện tại/tương lai thấp hơn cam kết. Trả 409, xử lý assignment/nhân sự trước, không tự hủy/chuyển. |
| U05 | E53 replace-all; [] thu hồi hết qua guard; thiếu/null là 400; unknown/case sai/duplicate bị từ chối, không tự sửa code. |
| U06 | Chống stale write bằng ETag/If-Match và GET chi tiết nhân viên, không thêm cột DB; bổ sung 412/428 vào contract sau phối hợp. |
| U07 | Nhóm 8 grant chỉ cấp cho ADMIN: PERMISSION_MANAGE, SYSTEM_CONFIG, SCHEDULE_APPROVE, DEPOSIT_REFUND, EARLY_HANDOVER_APPROVE, TRACKING_UNLOCK, PHOTO_EXCEPTION_APPROVE, REVIEW_READ. E53 không cấp MỚI nhóm này cho STAFF (grant legacy STAFF đang giữ được giữ nguyên hoặc gỡ — Tech Lead duyệt 18/12/2026, P1-03); E60 yêu cầu gỡ trước khi hạ role. REPORT_READ và CUSTOMER_RISK_MANAGE vẫn theo grant. |
| U08 | Actor E53/E60 và API admin read phải active + ADMIN + explicit PERMISSION_MANAGE đọc từ DB. ADMIN thiếu grant và STAFF có grant đều 403. Giữ các ADMIN override hiện có ngoài P1, không thay policy toàn hệ thống. |
| U09 | Sau mỗi thay đổi phải còn ít nhất một active ADMIN có PERMISSION_MANAGE; vi phạm trả 409 INVALID_TRANSITION. Kiểm lại invariant trong transaction và dưới lock, kể cả hai Admin cập nhật đồng thời. |
| U10 | Target inactive/“đã khóa” được xem hồ sơ nhưng E53/E60 trả 409 INVALID_TRANSITION, kể cả no-op. Kích hoạt lại account nằm ngoài P1. Target không tồn tại trả 404 theo quy ước chung. |
| U11 | Thu hồi SCHEDULE_REGISTER giữ nguyên ca PENDING/APPROVED, assignment và booking; không đổi công suất nếu CARE_UPDATE còn. Chặn E27/E28 theo grant mới; chăm sóc tiếp tục theo CARE_UPDATE/assignment và các điều kiện hiện có, Admin quản lý lịch bằng quyền riêng. |
| U12 | Admin có PERMISSION_MANAGE được quản lý mọi grant hợp lệ theo policy role người nhận, kể cả grant actor chưa có; không dùng mô hình subset delegation. Vẫn chặn cấp mới 8 grant U07 cho STAFF (giữ/gỡ grant legacy đã có thì cho phép). |

U07 là policy mới của thao tác quản lý grant. Không suy ngược rằng tất cả service hiện tại đều đã enforce nhóm này bằng role. Grant cũ bất thường không được tự migrate/xóa; báo rõ để người vận hành xử lý riêng.

### 3.3 Chi tiết kỹ thuật đã duyệt cùng toàn bộ spec

| ID | Đề xuất, lý do |
|---|---|
| P06 | Những đường dẫn, DTO read, error codes, refresh UX và lock protocol dưới đây đã được duyệt cùng toàn bộ spec; chưa sửa shared API contract, vẫn cần điều phối ownership trước khi sửa. |

## 4. Phương án và kiến trúc

Chọn hướng tận dụng Controller → Service/DbContext → PostgreSQL hiện có: DB là nguồn role/grant, JWT chỉ chứng minh identity đã xác thực, current employee read để làm mới UI. U03 đã chọn làm UI live thay vì defer frontend.

Phương án thay token/security stamp hoặc policy engine chung đòi thay authentication/schema và ảnh hưởng mọi module; không phù hợp scope hiện tại. Chỉ làm E53/E60 không có directory/current employee sẽ để UI quản lý và session tiếp tục dùng mock/snapshot cũ, không đạt U03.

Thêm một EmployeePermissionService trong module Identity, controller employee riêng, DTO request/read tập trung ở Core/DTOs/Identity; tái sử dụng Employee response, AuditLog và lock helper đang có. Không sửa hàng loạt service ngoài scope để “thống nhất toàn quyền Admin”.

Data flow: UI load directory/catalog → mở employee detail lấy ETag → hiển thị diff role/grant và lý do → PUT có requestId + If-Match → service kiểm actor DB, replay, transaction/locks, version, guards → ghi employee/grant + audit/kết quả nguyên tử → Employee + ETag → UI tải lại current snapshot/list/detail theo nhu cầu.

## 5. API chi tiết — amendment đã duyệt cho P1, chờ đồng bộ contract

### 5.1 Mutation giữ nguyên body canonical

| Operation | Body |
|---|---|
| E53 | requestId: UUID khác empty; quyen: string[] bắt buộc; lyDo: string 1..1000 sau trim. |
| E60 | requestId: UUID khác empty; vaiTro: ADMIN hoặc STAFF đúng case; lyDo: string 1..1000 sau trim. |

Cả hai trả success envelope với Employee: maNhanVien, tenNhanVien, tenDangNhap, vaiTro, quyen, dangHoatDong. quyen sort ordinal ổn định; không trả password hash, email hoặc nội dung nhạy cảm khác.

E53 validate mỗi code 1..60, đúng dạng UPPER_SNAKE_CASE và tồn tại exact trong Quyen; từ chối whitespace, sai case, null/non-string và duplicate. Không tự Trim/ToUpper code. Giới hạn số phần tử hợp lý theo catalog đang đọc, không dùng 26 làm giới hạn vĩnh viễn. JSON thiếu field, sai type, UUID/role sai, ID <=0/sai format → 400 VALIDATION_FAILED, errors[].field đúng field/index. Không bind enum dạng số.

E53 là delta lưu trữ từ replace-all: giữ nguyên CapBoiId/CapAt/CreatedAt của grant không đổi, chỉ tạo metadata grant mới bằng actor/thời điểm server; xóa đúng grant bị thu hồi. Không xóa rồi tạo lại cả tập làm mất provenance. E60 chỉ đổi VaiTro/UpdatedAt; không sửa grant.

### 5.2 Read tối thiểu

| Tên tạm | Method/path đề xuất | Actor | Response |
|---|---|---|---|
| P1-R1 | GET /api/admin/employees | Theo U08 | PageEmployee theo PageQuery canonical, sort maNhanVien tăng; gồm active/inactive để nhận diện; không thêm tìm kiếm/filter ngoài nhu cầu. |
| P1-R2 | GET /api/admin/employees/{id} | Theo U08 | Employee + ETag; read được inactive nhưng UI không cho sửa theo U10. |
| P1-R3 | GET /api/admin/permissions | Theo U08 | PermissionItem[] từ catalog DB, sort maQuyen, gồm maQuyen/tenQuyen/chiAdmin; chiAdmin là metadata policy U07, không cột mới. |
| P1-R4 | GET /api/auth/me | JWT hợp lệ; employee active trong DB | Employee hiện tại, không đòi PERMISSION_MANAGE; nhân viên bị xóa/inactive → 401 UNAUTHENTICATED để kết thúc session UI. |

PageEmployee = items: Employee[], trang, kichThuocTrang, tongSo. Không dùng assignment-candidates hoặc mock users để lấp directory. Không tự gán số E mới; TV1 phối hợp registry chung khi duyệt amendment. Tất cả response hồ sơ quyền dùng Cache-Control: no-store.

### 5.3 ETag, validation order và lỗi

- Strong ETag cho snapshot role/active/grant, tạo từ canonical projection gồm ID, role, active, UpdatedAt và metadata grant (sort code + CapAt/UpdatedAt, chuẩn microsecond PostgreSQL). Đồng hồ cập nhật phải bảo đảm version đổi giữa hai mutation có hiệu lực, kể cả cùng clock tick. Không dựa chỉ vào timestamp mặc định vì EF không tự cập nhật UpdatedAt.
- GET detail và PUT success trả ETag; PUT yêu cầu đúng một strong If-Match do detail/success trả, không nhận wildcard hoặc weak ETag. Thiếu → 428 PRECONDITION_REQUIRED; sai header format → 400 VALIDATION_FAILED; version cũ → 412 PRECONDITION_FAILED.
- ETag không nằm trong Employee body, không thêm schema column. CORS expose ETag và cho If-Match theo cấu hình hiện tại; kiểm chứng truy cập cross-origin local/staging ở implementation.
- Thứ tự: JWT/id claim → actor DB authorization → cấu trúc request/header → replay hợp lệ → target existence/self/inactive → version hiện tại → role/grant/business guards → commit. Lỗi JSON tự động của ApiController có thể chạy trước service; controller/filter phải giữ nguyên nguyên tắc 403 trước lỗi business payload cho actor không có quyền, không thay cấu hình MVC toàn app tùy tiện.
- Replay đã commit hợp lệ được nhận trước kiểm stale version; vẫn phải qua authorization hiện tại của actor. Không lách mất quyền bằng requestId cũ.

| HTTP | Code | Trường hợp |
|---|---|---|
| 400 | VALIDATION_FAILED | ID/body/header sai, code không tồn tại/trùng/sai format, reason rỗng; field/index chính xác. |
| 401 | UNAUTHENTICATED | Thiếu/sai/hết hạn JWT, không có identity ID hợp lệ; auth/me không còn employee active. |
| 403 | FORBIDDEN | Actor P1 không active/không ADMIN/thiếu grant; tự sửa theo U02; cấp MỚI grant U07 cho STAFF (giữ/gỡ grant đã có không bị chặn). |
| 404 | NOT_FOUND | Target hợp lệ nhưng không tồn tại, chỉ sau actor authorization. |
| 409 | INVALID_TRANSITION | Inactive target; hạ role còn grant U07; phá invariant Admin; còn assignment bảo vệ. |
| 409 | CAPACITY_EXCEEDED | Thu hồi CARE_UPDATE làm hụt công suất cam kết. |
| 409 | IDEMPOTENCY_CONFLICT | Cùng actor/action/requestId khác target hoặc logical request. |
| 412 | PRECONDITION_FAILED | If-Match không khớp version hiện hành. |
| 428 | PRECONDITION_REQUIRED | Thiếu If-Match cho mutation mới. |
| 503 | TEMPORARY_FAILURE | Lỗi DB/timeout tạm thời; không lộ SQL/stack trace. |

412/428 và read routes/DTO là bổ sung đã duyệt trong spec P1, cần phối hợp trước khi đồng bộ contract; spec không tự tuyên bố contract đã sửa.

## 6. Transactions, replay và chống privilege escalation

Mọi quyết định cuối đọc role/grant/active từ DB; không tin claim role cũ hoặc quyền UI. Không dựa Authorize(Roles) trên JWT. Trong S3-P1 chưa hủy JWT vật lý, chưa có session registry/token revocation; hiệu lực bảo mật là service không còn cho request kế tiếp sau commit đi qua.

E53/E60 dùng action audit riêng EMPLOYEE_PERMISSIONS_SET / EMPLOYEE_ROLE_SET. Fingerprint canonical gồm operation, target ID, desired set đã sort hoặc role, reason sau trim và expected ETag. Thứ tự gửi cùng set không tạo khác biệt; duplicate bị từ chối trước fingerprint. Actor/action/requestId xác định key.

Audit cùng transaction với write, gồm actor ID + role DB, target, before/after Employee và metadata cần thiết, reason, thời điểm server UTC, requestId, traceId giới hạn 40, fingerprint và kết quả. KetQua có cấu trúc lưu Employee và ETag gốc để replay đúng snapshot; không trả field kỹ thuật audit ra public response.

No-op hợp lệ dùng key mới: 200, một audit thể hiện before=after, không đổi CapAt/UpdatedAt/ETag khi không có state change. Retry cùng key: cùng 200/snapshot/ETag, không audit/grant lần hai. Cùng key khác payload/target/header kỳ vọng: 409. Sau mất quyền actor, retry cũng 403. Không tự retry mutation với key/ETag mới khi nhận 412 hoặc không rõ commit.

Lock protocol đã duyệt trong spec, cần chứng minh bằng PostgreSQL tests khi implementation:

1. Transaction; phối hợp bootstrap bằng advisory key hiện có của DbInitializer/DemoScheduleSeeder trước lock riêng P1.
2. Một advisory lock riêng cho role/grant management để serialize mọi E53/E60, recheck actor/replay và invariant Admin. Không giữ lock khi chờ thao tác UI/network ngoài DB.
3. Khi mất CARE_UPDATE, lấy EmployeeScheduleLock của target trước các khóa slot/registration; lấy affected slots theo ID tăng, registration theo ID tăng, đồng bộ order hiện tại. Không lấy booking lock sau slot lock.
4. Đọc lại target/version, actor, danh sách grant và cam kết sau lock; không dùng entity EF tracked từ trước lock.
5. Áp delta + audit + kết quả, commit một lần; xử lý unique replay theo pattern đã có.
6. Nếu không xác minh được snapshot/resource set ổn định sau khi đợi lock, trả lỗi tạm thời/retry cùng request hoặc restart transaction có giới hạn; không ghi dựa trên danh sách tài nguyên cũ.

Global lock P1 bảo vệ hai Admin hạ role/thu hồi quyền của nhau và phép đếm Admin; EmployeeScheduleLock/slot locks bảo vệ tương tác scheduling/assignment/booking. Chỉ khóa riêng row target không đủ cho invariant nhiều Admin hoặc capacity nhiều ca.

## 7. Cam kết vận hành và seed

- U04: chặn mất CARE_UPDATE nếu target giữ bất kỳ pet chưa DONE/CANCELLED. Không chặn chỉ vì lịch sử pet đã kết thúc; không sửa tác giả ảnh hoặc history.
- Với approved shifts chưa kết thúc theo Asia/Ho_Chi_Minh, tính lại staffing sau loại target, cùng công thức SpaCapacityCalculator: còn người nếu slot đã có reservation; phút khả dụng min(slot.TranPhut, số người đủ grant × phút ca) phải >= PhutDaGiu. Khóa cả ca không có slot khi cần ngăn scheduling bổ sung resource giữa lúc kiểm tra.
- Xem mọi slot của dịch vụ phát sinh và Hotel còn lưu trú như logic WorkScheduleService/CheckinService hiện có; không chỉ ngày booking gốc. Assignment Hotel đang giữ cũng qua U04. Không thay Hotel room inventory hoặc snapshot giá.
- Không hủy hoặc giảm APPROVED/PENDING khi thu hồi grant. Phải cho Admin xử lý assignment/nhân sự trước rồi gửi request mới với snapshot mới sau lỗi guard.
- U11: mất SCHEDULE_REGISTER không làm mất CARE_UPDATE, không tự xóa ca/booking; các hoạt động chăm sóc còn phải đạt grant/assignment riêng.
- DemoScheduleSeeder giữ cách fail khi seed actors sai role/grant; không bypass hoặc sửa account để demo chạy được. Sau P1, người vận hành có thể chủ động làm demo seeder không còn đủ điều kiện.
- DbInitializer là bootstrap có quyền bổ sung grants seed; chạy lại có thể cấp lại quyền đã thu hồi. Spec không thay semantics bootstrap hoặc tự chạy nó trong UAT. Runtime phải tắt SeedData như runbook; test chứng minh P1 không tự gọi seeder. Nếu muốn bootstrap bảo toàn revocation cần yêu cầu riêng, không lén thêm vào P1.
- Không seed permission mới cho O1; SYSTEM_CONFIG và catalog giữ tên/mã. Nếu O1 đổi yêu cầu grant, quay lại người dùng điều phối.

## 8. Frontend UX và session

Dùng route /admin/staff sẵn có với chế độ live thật; loại form tạo/khóa account khỏi live flow (mock mode cũ vẫn phân biệt rõ). Không đưa mock rows vào live table, không fallback mock khi API lỗi.

Màn live:

- List phân trang: tên, username, role, active, thao tác Xem/chỉnh quyền, Đổi role.
- Dialog fetch detail+ETag và catalog trước khi cho chỉnh; self/inactive hiển thị lý do không được sửa. Catalog lỗi → không có editor giả.
- Permission checkbox có label và nhóm dễ hiểu, đánh dấu nhóm chiAdmin; hiển thị persisted grants và cảnh báo các ADMIN overrides còn tồn tại. Không hiển thị [] như “không còn quyền nào” khi role vẫn có override.
- Role và permission lưu bằng request riêng; không tự gộp hai API thành atomic flow. Hạ role còn grant U07 → hướng dẫn chỉnh quyền, tải lại detail rồi đổi role.
- Confirmation hiển thị role cũ/mới hoặc quyền thêm/bớt, bắt buộc lý do; pending khóa submit/dismiss gây nhầm lẫn, feedback có aria-live; dialog quản lý focus, keyboard, field errors và focus lỗi đầu.
- 412: giữ draft để người dùng xem, hiển thị conflict, tải snapshot mới và yêu cầu xem/xác nhận lại; không tự merge hoặc tự submit. 403/401: vô hiệu editor, refresh session/chuyển màn phù hợp; 409 hiện lý do guard; 503/mất mạng giữ requestId/If-Match cho retry khi logical request không đổi.
- Thêm UI capability riêng cho quản lý permission/role yêu cầu ADMIN + PERMISSION_MANAGE. Không dùng STAFF_MANAGE gộp SCHEDULE_APPROVE để cho phép truy cập P1. Chỉ đổi meta của /admin/staff và mục menu tương ứng; không làm hỏng route lịch.
- auth/me dùng khi khôi phục session/route navigation và khi tab quay lại foreground; sau API 403 làm mới current employee, không replay write tự động. Dedupe refresh đồng thời, tránh vòng lặp interceptor/auth/me.
- Token giữ nguyên. Persist snapshot mới vào localStorage chỉ khi khác; kế thừa cross-tab resetPrivate hiện có, không gây vòng lặp storage event. Snapshot/session thay thì xóa private data cũ trước render dữ liệu actor mới.
- UI đã mở ở máy khác không có push realtime: backend vẫn chặn từ request tiếp theo; UI cập nhật tại navigation/focus/403. Đây là giới hạn chủ ý, không hứa đồng bộ mọi menu tức thời.
- Khi auth/me lỗi hạ tầng, fail đóng các protected flows với thông báo thử lại, không tin cache cũ như đã được server xác minh và không xóa token do 503.

## 9. Authorization matrix đã duyệt

| Actor DB hiện tại | Admin directory/catalog/detail | E53/E60 đối với người khác | auth/me |
|---|---|---|---|
| Không JWT hợp lệ | 401 | 401 | 401 |
| Không có employee active | 403 | 403 | 401 |
| STAFF, dù có PERMISSION_MANAGE cũ | 403 | 403 | 200 Employee của mình |
| ADMIN thiếu PERMISSION_MANAGE | 403 | 403 | 200 |
| ADMIN active có PERMISSION_MANAGE | 200 | Qua guards/ETag; 200 khi hợp lệ | 200 |
| ADMIN tự làm target | Đọc 200 | 403 theo U02 | 200 |

Không dùng role claim đã phát từ trước để thay hàng matrix. ADMIN cũ đã bị hạ role phải bị từ chối P1 ngay trên JWT cũ.

## 10. Acceptance Criteria và cách xác minh

Các quyết định U01–U12, chi tiết kỹ thuật P06 và toàn bộ AC dưới đây đã được duyệt cùng spec. Chỉ bắt đầu implementation khi plan được duyệt và người dùng cho phép triển khai.

| AC | Yêu cầu liên quan | Kết quả quan sát/test |
|---|---|---|
| AC01 | R01/R02/R04 | WAF gọi đúng route/verb, request camelCase canonical, trả Employee envelope 200; không lộ credentials; thiếu lý do/requestId bị 400. |
| AC02 | R03/U08 | WAF đủ matrix, ADMIN thiếu grant và STAFF có grant đều 403; malformed business payload không tiết lộ dữ liệu cho actor không quyền. |
| AC03 | U05 | Replace-all thêm/bớt đúng, [] hợp lệ qua guard; missing/null/unknown/duplicate/case/format/type sai → 400 và không có partial write. |
| AC04 | U01/U07 | Nâng role không auto-grant; hạ role giữ grant vận hành và chặn nếu còn một trong 8 grant; STAFF không được nhận MỚI 8 grant (grant legacy đã có được giữ/gỡ). |
| AC05 | U02 | Admin không tự sửa bằng cả hai endpoints; không có audit thành công/write. |
| AC06 | R03/U09 | Giữ Admin hoạt động và đường quản lý quyền; hai Admin cùng tác động nhau không làm mất invariant. PostgreSQL barrier/lock tests. |
| AC07 | U10 | Không có target 404, inactive 409; unauthorized vẫn 403 trước việc tiết lộ target. |
| AC08 | U06 | GET detail có strong ETag; write thiếu 428, malformed 400, cũ 412; hai Admin cùng ETag chỉ một mutation có hiệu lực; role và grant dùng chung version. |
| AC09 | R04 | Cùng key/same logical payload replay đúng snapshot+ETag, một audit; khác target/data/reason/expected ETag → 409; retry sau commit với version cũ gốc vẫn replay được. |
| AC10 | R04 | Audit before/after/actor/reason/time/request/fingerprint/result đầy đủ, rollback không có partial grant; metadata grant giữ lại không bị viết lại. |
| AC11 | R03/U08 | JWT đã phát: grant/role thay trong DB → P1 từ chối/cho phép đúng ở request kế tiếp; auth/me trả snapshot mới. Test nhiều actor, không tạo token mới để che stale-claim bug. |
| AC12 | U04 | Mất CARE_UPDATE với pet chưa kết thúc →409; DONE/CANCELLED lịch sử không chặn sai; assignment cũ không bị đổi/hủy. |
| AC13 | U04/R05 | Capacity ca hiện tại/tương lai không thấp hơn cam kết; PostgreSQL race với booking mới, check-in/reassign, approve/transfer ca và demo seeder không lọt guard/deadlock kéo dài. |
| AC14 | U11 | Mất SCHEDULE_REGISTER chỉ mất khả năng theo grant; ca/booking/assignment/capacity giữ đúng; E27/E28 trên JWT cũ phản ánh grant mới. |
| AC15 | U03 | Live staff screen không gọi mock employee operations; load/empty/error/pagination/retry và inactive/self read-only có component tests. |
| AC16 | U03/U05/U06 | Permission/role confirmation có diff/reason, pending chống double-submit, 412 yêu cầu xác nhận lại; accessible keyboard/focus/labels/error feedback. |
| AC17 | R03/U03 | auth store/router/menu dùng current snapshot; stale role không còn mở P1; đổi account/cross-tab clear private rows; 503 không dùng snapshot cũ như đã xác minh. |
| AC18 | R05 | Regression booking/care/schedule/reports/catalog/outbox giữ semantics đã ghi; không suy diễn bỏ grant Admin là bỏ tất cả override. |
| AC19 | R05 | DemoScheduleSeeder không tự regrant sau P1; bootstrap caveat được ghi ở UAT; không gọi DB thật/migration cloud. |
| AC20 | U03/P06 | API read có WAF matrix, pagination/catalog/current identity; ETag/If-Match hoạt động qua CORS; no-store; contract amendment và traceability khớp phần được duyệt. |

Tests: xUnit WebApplicationFactory<Program> cho mọi endpoint mới; PostgreSQL thật localhost tạm cho transaction/unique/locks/capacity/concurrency, không dùng EF InMemory chứng minh race. Vitest unit/component cho service/auth/permissions/router/screen. Implementation plan sau duyệt spec sẽ map AC sang file/test cụ thể và RED–GREEN–REFACTOR.

Verification tương lai: targeted tests → full dotnet test backend/PetSpa.sln → npm --prefix frontend test → npm --prefix frontend run build → dotnet build backend/PetSpa.sln; diff/status/migration check. Baseline PostgreSQL đã được khôi phục sau khi bổ sung username bị thiếu chỉ trong process test: backend979/979, frontend491/491; vẫn phải chạy lại toàn bộ regression sau implementation.

## 11. Ownership dự kiến và điều phối

| File/khu vực | Chủ sở hữu P1 / ranh giới |
|---|---|
| Core/DTOs/Identity, Controllers/Identity, Services/Identity cho employee management | P1; không đổi TokenService/login model trừ mapping dùng chung cần thiết. |
| Tests/Identity employee permissions/roles/read/session + PostgreSQL concurrency | P1; dùng factory sẵn có, không thay fixture toàn suite nếu không cần. |
| frontend/src/views/admin/AdminStaffView.vue, component editor, employeePermissionService.js và tests | P1; live dùng HTTP trực tiếp, tránh sửa staffService.js có getMailOutbox của O1. |
| frontend/src/stores/auth.js, App.vue, utils/permissions.js | P1 dự kiến cho refresh/capability; O1 spec hiện nói không sửa permissions.js. Vẫn xác nhận qua người dùng trước implementation. |
| router/index.js | P1 chỉ đổi guard route staff; O1 thêm route outbox. Shared: cần phối hợp. |
| AppLayout.vue | P1 chỉ visibility menu staff; O1 thêm menu outbox. Shared: cần phối hợp. |
| Program.cs / CORS / DI | P1 đăng ký Identity service và ETag headers nếu cần; #66 cũng sửa Program.cs. Ưu tiên extension nhỏ theo conventions; không merge #66 vào P1. |
| docs/design/api-contract.md | P1 amendment chỉ E53/E60, read routes/DTO, ETag/412/428; O1 E65/E66, TV2 X1. Giữ phần liên quan dừng đến khi người dùng điều phối ownership. |
| DbInitializer/DemoScheduleSeeder/entities/configurations/migrations | Không thuộc write scope hiện tại. Nếu phát hiện cần đổi, nêu impact và quay lại duyệt; không tự sửa schema. |
| Services/Notification, outbox worker/interface và DTO O1 | O1 sở hữu; P1 chỉ kiểm regression hành vi khi role/grant đổi. |

Implementation plan: [2026-12-17-sprint3-p1-permissions-plan.md](../plans/2026-12-17-sprint3-p1-permissions-plan.md), đang chờ review. Plan đã được duyệt; đã đối chiếu ownership với plan O1 theo xác nhận người dùng, chỉ sửa các block P1 đã phân công. Không có quyền merge/rebase/commit/push/PR từ spec này.

## 12. Trạng thái quyết định và gate

Ba open questions của bản draft trước đã đóng:

- OQ01 → U08: active + ADMIN + PERMISSION_MANAGE; giữ ADMIN overrides ngoài P1.
- OQ02 → U09: luôn còn ít nhất một active ADMIN có PERMISSION_MANAGE.
- OQ03 → U10: inactive được xem, không được sửa role/grant.

Hai đề xuất nghiệp vụ còn lại cũng đã xác nhận: P04 → U11 (thu hồi SCHEDULE_REGISTER giữ cam kết), P05 → U12 (quản lý toàn bộ grant hợp lệ theo role người nhận). Không còn câu hỏi nghiệp vụ/security đang chờ trả lời trong spec này.

Trạng thái các gate:

1. Gate duyệt toàn bộ spec đã hoàn tất ngày 17/12/2026, gồm P06: API read/DTO, ETag/412/428, thứ tự validation/replay, session refresh, lock protocol và AC. Gate tiếp theo: người dùng duyệt implementation plan trước code; ownership shared files vẫn cần điều phối riêng.
2. Shared-file coordination với O1/TV2: người dùng điều phối trước khi sửa contract/router/menu; trạng thái O1 trong tài liệu là snapshot draft lúc khảo sát, không phải xác nhận ownership đã hoàn tất. Có thể đưa dependency/gate này vào plan sau khi spec được duyệt, chưa sửa shared files.
3. Gate baseline test DB đã hoàn tất: backend979/979 và frontend491/491. Chỉ bổ sung username còn thiếu trong process test; không đổi credential/quyền/server live. Kết quả sau implementation vẫn chờ verification đầy đủ.
4. Risk còn lại: legacy STAFF đang có grant trong U07 và service chỉ check grant không bị tự chỉnh bởi P1; kiểm tra dữ liệu qua quy trình riêng được phép trước UAT/rollout. Không tự sửa tài khoản thật để phù hợp spec.
5. Verification cần bảo vệ các điểm đã nêu: capacity/assignment Hotel và resource-set thay đổi trong khi chờ lock, lỗi payload trước authorization do ApiController, ETag qua CORS, storage-event loop khi refresh snapshot.

DỪNG SAU SPEC: người dùng duyệt toàn bộ spec → mới dùng writing-plans và tạo implementation plan → dừng để người dùng duyệt plan → chỉ code khi được đồng ý triển khai. Không tự commit, push, mở PR hoặc migrate Neon.

### Builder check — 17/12/2026

Reviewer độc lập đã đọc bản draft theo brainstorming builder-check-prompt. Kết quả: không còn câu hỏi quan trọng ngoài OQ01–OQ03; cần người dùng duyệt P04–P06 và toàn bộ spec trước khi lập plan. Reviewer nhấn mạnh các verification bắt buộc đã có: replay trước stale check, recheck actor dưới lock, capacity/assignment, ETag qua CORS và tránh storage-event loop. Đây là doc-only check, không phải source review hoặc lần chạy tests độc lập. Gate shared-file coordination và baseline PostgreSQL vẫn chưa hoàn tất.


### Cập nhật sau builder check

Người dùng đã lần lượt xác nhận OQ01–OQ03 và P04–P05; các quyết định được chuyển thành U08–U12. Những điểm còn lại là đề xuất kỹ thuật P06 chờ duyệt toàn bộ spec, các dependency điều phối và điều kiện verification. Cập nhật này chỉ phản ánh câu trả lời, không thay kiến trúc đã được builder check và không cho phép bắt đầu plan/code trước gate.


### Duyệt spec và chuyển sang planning — 17/12/2026

Người dùng xác nhận: “Mình duyệt spec S3-P1”, yêu cầu dùng writing-plans lập implementation plan, nêu ownership/phối hợp O1/TV2 và dừng duyệt plan trước code. Approval này thay thế trạng thái chờ duyệt spec trong các bản ghi lịch sử ở trên; không phải approval implementation hoặc xác nhận ownership từ các phiên khác.


### Native execution — 18/12/2026

Người dùng đã duyệt plan, cho phép native execution và xác nhận O1 đã đồng bộ qua plan O1. Baseline đã khôi phục; T1 reads/authz/version hoàn tất với35 tests xanh gồm regression. T2 role/audit/replay đang được kiểm chứng, chưa nghiệm thu toàn bộ P1. Không có commit/push/PR/migration Neon.
