# S3-P1 Permissions & Role Management Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (- [ ]) syntax for tracking.

**Goal:** Triển khai E53/E60, API read và UI live đã duyệt để quản lý grant/role với hiệu lực request tiếp theo, audit, replay và bảo vệ các cam kết vận hành.

**Architecture:** Giữ Controller → Service/DbContext → PostgreSQL và JWT hiện tại; authorization đọc role/grant từ DB. EmployeePermissionService xử lý read/mutation, helper cục bộ xử lý version/policy/lock/guard; frontend dùng httpClient, auth/me và route staff sẵn có. Không đổi policy toàn hệ thống.

**Tech Stack:** .NET 10, EF Core/Npgsql, PostgreSQL, xUnit/WebApplicationFactory<Program>; Vue 3, PrimeVue 4, Pinia, Tailwind, Axios, Vitest.

**Spec:** [2026-12-17-sprint3-p1-permissions-design.md](../specs/2026-12-17-sprint3-p1-permissions-design.md), người dùng duyệt toàn bộ trong chat ngày 17/12/2026.

**Trạng thái:** APPROVED FOR NATIVE EXECUTION — người dùng đã duyệt plan và cho phép triển khai; baseline PostgreSQL đã khôi phục, đang thực thi từng task theo TDD. Owner TV1 (Tuấn); reviewer TV2. Native execution theo yêu cầu executing-plans + TDD đã có, không mặc định dispatch agent triển khai. Chỉ dùng header skill ở trên như hướng dẫn chung; yêu cầu người dùng này có ưu tiên.

## Global Constraints

- Branch feat/sprint3-p1-permissions, worktree C:/Users/LENOVO/.codex/worktrees/s3-p1-permissions/FinalProject, baseline bda02ac40b3bdac7646f2ebd80023b36169c16f2.
- Không thuộc scope: CRUD account, khóa/mở account, reset password, role RECEPTION/SPA, chỉnh schema/migration, thay authentication framework/JWT model, policy engine chung, thay nghiệp vụ Email Outbox, OTP, analytics, tự hủy booking/ca hoặc tự đổi assignment.
- Không bootstrap/cấp quyền trên DB thật hoặc DB dùng chung. Chỉ migrate database test tạm localhost phục vụ automated tests, qua PostgresTestDatabase.
- Actor P1: active + ADMIN + explicit PERMISSION_MANAGE từ DB; ADMIN thiếu grant và STAFF có grant đều 403; giữ các ADMIN override hiện có ngoài P1.
- Nhóm 8 grant chỉ cấp ADMIN: PERMISSION_MANAGE, SYSTEM_CONFIG, SCHEDULE_APPROVE, DEPOSIT_REFUND, EARLY_HANDOVER_APPROVE, TRACKING_UNLOCK, PHOTO_EXCEPTION_APPROVE, REVIEW_READ.
- Không tự commit, push, mở PR, merge/rebase/cherry-pick nhánh khác, thêm dependency, hoặc sửa assertion để che lỗi. Checkpoint của plan không bao gồm Git commit; chỉ stage explicit paths nếu người dùng cho phép về sau.
- Cả API contract hiện có và spec được duyệt là input: nếu khác biệt ngoài amendment P1 đã duyệt, dừng đúng phần liên quan và báo người dùng; không tự mở scope.
- Không thay danh mục permission hoặc ánh xạ SYSTEM_MANAGE → SYSTEM_CONFIG cho O1. Không âm thầm siết ADMIN bypass ngoài capability quản lý P1.
- Mọi endpoint mới có xUnit WebApplicationFactory<Program>; transaction/concurrency phải dùng PostgreSQL thật, không dùng EF InMemory làm bằng chứng.
- Mỗi task dưới đây có contract/decision/AC và test tự động. Chỉ đánh dấu RED/GREEN sau khi thực sự chạy; lỗi cấu hình DB không được tính là RED của behavior.

## Review Focus

1. Unauthorized gửi JSON hỏng/path/query sai vẫn bị chặn trước model binding: Task 1 có Management_UnauthorizedMalformedInput_Returns403 và NoJwt_MalformedInput_Returns401.
2. Hai thay đổi trong cùng tick hoặc thay rồi hoàn nguyên không tái sử dụng ETag: Task 2 có Role_ChangesWithinOneClockTick_ProduceDistinctPersistedEtags; Task 3 có Permissions_RegrantAfterRevoke_RejectsOriginalEtag.
3. Retry sau mất response phải replay snapshot cũ trước stale check, nhưng không vượt quyền đã mất: Tasks 2–4 có Replay_AfterLaterMutation_ReturnsOriginalSnapshotAndEtag và Replay_AfterActorDemotion_Returns403.
4. Resource set thay khi chờ lock, gồm slot chưa tồn tại/Hotel/add-on: Tasks 3–4 có RevokeCare_ConcurrentSlotCreation_RevalidatesResources và RevokeCare_HotelAndAddonCommitmentsRemainProtected.
5. auth/me trả muộn sau khi đổi tài khoản/logout hoặc lỗi 503 không khôi phục private state cũ: Task 5 có Refresh_LateResponseCannotAdoptPreviousActor và Refresh_503BlocksPrivateViewWithoutClearingToken.

---

## 1. Context, dependency và các gate

### Snapshot đã kiểm tra khi lập plan

- Git HEAD và origin integration local cùng bda02ac. Không fetch/merge integration mới trong bước lập plan.
- Baseline đã chạy ở giai đoạn spec: backend 979 total, 614 pass, 365 fail (361 PostgreSQL 28P01, 4 lỗi stream/kết nối); frontend 491/491 pass. Đây là kết quả cũ có evidence trong .tmp và log local, không phải lần chạy mới trong giai đoạn planning.
- Backend có warning NU1903 Microsoft.Bcl.Cryptography 10.0.2. Không tự nâng package trong P1; ghi warning vào handoff.
- PR #66 được kiểm lại qua GitHub API: open, chưa merge, head 0c3648467ae58e83da190032693405557ff27bdd, base integration. Không có dependency cứng cho P1. Program.cs/authorization regressions là vùng giao với TV2.
- O1 hiện chỉ có spec local chưa track; spec đã bổ sung PC-1…PC-8 và ghi PC-2/PC-3 được người dùng chốt: backend O1 active + explicit SYSTEM_CONFIG, không thêm role condition. Không coi toàn bộ spec O1 đã duyệt hoặc đã đồng ý ownership.
- Công cụ: worktree không có .codegraph; codebase-memory MCP không khả dụng ở lần khảo sát. Tiếp tục targeted source fallback theo skill, không dùng index develop thay integration và không tự index.

### Gate trước thực thi

- [x] G0 — Người dùng duyệt plan và cho phép native implementation trong chat; yêu cầu xử lý baseline PostgreSQL trước.
- [x] G1 — Người dùng xác nhận O1 spec đã đồng bộ và chỉ định plan O1; đã đối chiếu ownership: P1 auth/permissions/App/httpClient, Program DI/CORS, block staff; O1 outbox và block riêng. Giữ mapping/override ngoài P1; không sửa worktree O1 hoặc tự nhắn phiên khác.
- [x] G2 — Đã bổ sung username postgres còn thiếu chỉ trong process test, giữ nguyên loopback/password và không sửa server. Full baseline mới: backend 979/979 pass (10m20s), frontend 491/491 pass; evidence trong .superpowers/sdd/2026-12-17-sprint3-p1-permissions-plan. Warning NU1903 cũ chưa sửa.
- [ ] G3 — Trước khi nhận code O1/#66 vào integration, TV1/TV2 review lại patch P1 trên SHA thực tế; không tự rebase/merge và không tuyên bố regression O1 đã chạy khi code O1 chưa hiện diện.
- [ ] G4 — Live UAT chỉ sau khi người dùng chỉ định môi trường/tài khoản test được phép. Không dùng tài khoản thật để thử đổi role/grant, không tự migrate DB UAT.

Baseline rerun sau G0/G2, không in connection string:

~~~powershell
$env:PETSPA_LIVE_SPIKE_ENABLED = 'false'
if (-not $env:PETSPA_TEST_POSTGRES) { throw 'Cấu hình PostgreSQL test local ngoài Git trước khi chạy.' }
dotnet test backend/PetSpa.sln -m:1
npm --prefix frontend test
~~~

## 2. File ownership và phối hợp O1/TV2

Đây là đề xuất phân quyền sửa file, chưa phải xác nhận từ phiên khác. Mọi production/test path ở bảng là root-relative; tạo mới chỉ khi chưa tồn tại, không overwrite file của người dùng.

| Owner | File/area | Trách nhiệm và giới hạn |
|---|---|---|
| P1 / TV1 | backend/src/PetSpa.Core/DTOs/Identity/EmployeePermissionDto.cs | PermissionsWriteRequest, RoleWriteRequest, PageEmployee, PermissionItem; giữ Employee.cs response hiện có. |
| P1 / TV1 | backend/src/PetSpa.Api/Controllers/Identity/EmployeesController.cs | 3 admin GET + E53/E60, response headers/envelope. |
| P1 / TV1 | backend/src/PetSpa.Api/Controllers/Identity/AuthController.cs | Chỉ thêm GET auth/me; login/JWT shape giữ nguyên. |
| P1 / TV1 | backend/src/PetSpa.Api/Services/Identity/EmployeePermissionService.cs | Read, role/grant mutation, transaction/replay/audit. |
| P1 / TV1 | backend/src/PetSpa.Api/Services/Identity/EmployeePermissionPolicy.cs, EmployeeVersion.cs, EmployeePermissionLock.cs, EmployeeCareGrantGuard.cs | Helper cục bộ policy 8 grant, ETag, lock và guard care; không framework/abstraction đa module mới. |
| P1 / TV1 | backend/src/PetSpa.Api/Filters/EmployeeAdminAccessFilter.cs | Resource filter chỉ áp controller employee, authz trước binding; không đổi MVC global. |
| P1 / TV1 | backend/src/PetSpa.Api/Extensions/EmployeePermissionExtensions.cs | AddEmployeePermissions đăng ký service/filter/helper cần DI. |
| P1 / TV1 | backend/tests/PetSpa.Tests/Identity/EmployeeTestSupport.cs và các test Identity được liệt kê từng task | Test fixture riêng; consume factory/lock-wait helpers hiện có; không đổi cấu hình toàn suite. |
| P1 / TV1 | frontend/src/services/api/employeePermissionService.js | API P1 trực tiếp, đọc ETag; không chạm staffService.js/getMailOutbox. |
| P1 / TV1 | frontend/src/views/admin/AdminStaffView.vue | Wrapper chọn mock/live rõ ràng. |
| P1 / TV1 | frontend/src/views/admin/MockAdminStaffView.vue | Di chuyển nguyên nội dung mock cũ, giữ hành vi; không sửa mockRepository/data. |
| P1 / TV1 | frontend/src/components/admin/EmployeePermissionsPanel.vue, EmployeePermissionEditor.vue | List live và dialog role/grant, error/retry/accessibility. |
| P1 / TV1 | frontend/src/components/shared/SessionUnavailableNotice.vue | Khóa protected content và retry khi auth/me lỗi hạ tầng. |
| P1 / TV1 | frontend/src/utils/permissions.js; frontend/src/stores/auth.js; frontend/src/App.vue | Chỉ capability EMPLOYEE_PERMISSIONS_MANAGE, auth/me/refresh và clear private state; G1. |
| P1 / TV1 | frontend/src/services/api/httpClient.js | Chỉ event auth:forbidden cho 403, tránh refresh đệ quy; envelope hiện tại giữ nguyên; G1. |
| Shared P1 + O1 / TV1 | frontend/src/router/index.js | P1 chỉ guard route staff + session unavailable handling; O1 thêm route outbox. Sửa các block cụ thể, không format/reorder toàn file; G1. |
| Shared P1 + O1 / TV1 | frontend/src/layouts/AppLayout.vue | P1 chỉ visibility Quản lý nhân viên; O1 thêm outbox menu; G1. |
| Shared P1 + X1 / TV2 | backend/src/PetSpa.Api/Program.cs | P1 một AddEmployeePermissions và expose ETag trong CORS hiện có. X1 DI riêng; giữ nguyên origins/credentials; G1. |
| Shared P1 + O1 + X1 | docs/design/api-contract.md | P1 chỉ E53/E60 + 4 read routes/DTO, ETag/error 412/428; O1 E65/E66; TV2 E57–59/E63. G1. TV1 điều phối ID/count operation; không tự lấy số E của task khác. |
| Shared docs / TV1+TV2 | docs/requirements/scope-and-decisions.md; docs/design/requirements-traceability.md | Link amendment P1 U01–U12 từ D18 và mapping triển khai; không viết lại D03 hoặc decisions O1; G1. |
| O1 sở hữu | Services/Notification/*, outbox controller/DTO/views/service, retention | P1 không sửa; chỉ regression khi có code. |
| TV2 sở hữu | AdminOperationsController/Service, AdminOpsDto và capacity fixes trên #66 | P1 không nhận copy helper/cherry-pick; reuse infrastructure integration hiện có. |
| Ngoài write scope | Entities/configurations/migrations, DbInitializer/DemoScheduleSeeder, PetSpaDbContext, TokenService, global exception middleware | Nếu phát hiện cần sửa để đạt spec, dừng phần đó, nêu source evidence/impact và quay lại người dùng. |

**Handoff cần người dùng chuyển cho O1/TV2 trước G1:**

- P1 cung cấp U07/U08 và EMPLOYEE_PERMISSIONS_MANAGE; giữ tên SYSTEM_CONFIG và mapping SYSTEM_MANAGE → SYSTEM_CONFIG.
- O1 PC-6 hiện kỳ vọng P1 siết ADMIN bypass của SYSTEM_MANAGE. P1 đã duyệt giữ override ngoài scope, nên P1 KHÔNG nhận kỳ vọng này. Đề xuất giữ O1 explicit 403 state như draft của O1; nếu muốn siết toàn họ SYSTEM_CONFIG, đó là thay đổi scope phải duyệt riêng.
- Đề xuất P1 sở hữu auth/permissions/App/httpClient; O1 không sửa các file đó. Với router/menu, mỗi bên chỉ sửa block riêng trong worktree mình sau xác nhận; không tự hợp nhất thay người dùng.
- Contract amendment phải ghi nhận 412/428 + bốn read routes, không đổi body Employee/E53/E60 hoặc permission catalog. Trong plan dùng P1-R1…P1-R4 như spec; TV1 chốt registry IDs ở G1 trước cập nhật canonical doc.
- Sau mỗi phiên sửa shared file, cung cấp SHA khi được phép commit hoặc diff đúng block nếu chưa có commit. Bên còn lại chỉ rà tác động; không reset/overwrite/merge tự động.
- Integration regression với O1/X1 là gate bàn giao sau khi có code của các task đó, không phải dependency để viết P1 service.

## 3. Authorization, HTTP và interfaces chung

| Actor/target | Admin reads | E53/E60 | auth/me |
|---|---|---|---|
| JWT thiếu/sai/hết hạn hoặc id claim không hợp lệ | 401 UNAUTHENTICATED | 401 UNAUTHENTICATED | 401 UNAUTHENTICATED |
| JWT hợp lệ, employee mất/inactive | 403 FORBIDDEN | 403 FORBIDDEN | 401 UNAUTHENTICATED |
| STAFF, kể cả legacy PERMISSION_MANAGE | 403 | 403 | 200 của mình |
| ADMIN active thiếu PERMISSION_MANAGE | 403 | 403 | 200 |
| ADMIN active có PERMISSION_MANAGE, target khác active | 200 | 200 nếu qua version/guard | 200 |
| Target chính actor | 200 | 403 FORBIDDEN | 200 |
| Target inactive | Detail/list đọc được | 409 INVALID_TRANSITION | Theo actor |
| Target không tồn tại | Detail 404 NOT_FOUND | 404 NOT_FOUND sau authz | Theo actor |

Validation/replay order, reason và grant formats đúng spec §5–6. E53 [] được phép qua guard, missing/null bị 400. RequestId Guid.Empty bị 400. E60 chỉ ADMIN/STAFF string đúng case, không enum số. Unknown/duplicate/wrong-case grant bị 400; grant U07 trên STAFF bị 403. Không cho client áp actor, isActive hoặc catalog mới.

ETag: một strong quoted token, tính từ snapshot employee/grant metadata cùng một SQL snapshot, sort ordinal và UTC microseconds. If-Match thiếu 428 PRECONDITION_REQUIRED; malformed/weak/wildcard/multi-value 400 VALIDATION_FAILED; không khớp 412 PRECONDITION_FAILED. Same-key replay hợp lệ trả Employee + ETag gốc trước stale check, luôn recheck actor trước replay. Cache-Control: no-store.

Public/internal interfaces dùng thống nhất ở các task:

~~~csharp
public sealed record EmployeeResult<T>(
    int StatusCode, T? Data = default, string Message = "",
    string? ErrorCode = null, List<ApiErrorItem>? Errors = null,
    string? ETag = null) where T : class;

// EmployeePermissionService; dùng PetSpaDbContext + TimeProvider.
Task<bool> CanManageAsync(int actorId, CancellationToken ct);
Task<EmployeeResult<PageEmployee>> ListAsync(int actorId, int? trang, int? kichThuocTrang, CancellationToken ct);
Task<EmployeeResult<Employee>> GetAsync(int actorId, int targetId, CancellationToken ct);
Task<EmployeeResult<IReadOnlyList<PermissionItem>>> GetPermissionsAsync(int actorId, CancellationToken ct);
Task<EmployeeResult<Employee>> MeAsync(int actorId, CancellationToken ct);
Task<EmployeeResult<Employee>> SetRoleAsync(int actorId, int targetId, RoleWriteRequest request, string? ifMatch, string traceId, CancellationToken ct);
Task<EmployeeResult<Employee>> SetPermissionsAsync(int actorId, int targetId, PermissionsWriteRequest request, string? ifMatch, string traceId, CancellationToken ct);
~~~

DTO request kế thừa Core/DTOs/ContractCommand.cs; thêm immutable init fields và validation scoped, không đổi base. LyDo validate độ dài 1..1000 sau trim trong ValidateBusiness, không áp StringLength lên raw text rồi vô tình từ chối giá trị hợp lệ sau trim; test boundary raw whitespace + 1000 ký tự. RoleWriteRequest { RequestId, VaiTro, LyDo }; PermissionsWriteRequest { RequestId, Quyen, LyDo }. PageEmployee { Items: IReadOnlyList<Employee>, Trang, KichThuocTrang, TongSo }; PermissionItem { MaQuyen, TenQuyen, ChiAdmin }. JSON đúng camelCase, không thêm field version vào Employee.

Helper signatures: EmployeePermissionPolicy.IsAdminOnly(string code): bool; EmployeeVersion.Compute(NhanVien employeeWithGrants): string; EmployeeVersion.NextUpdatedAt(DateTimeOffset previous, DateTimeOffset now): DateTimeOffset; EmployeePermissionLock.AcquireAsync(PetSpaDbContext db, CancellationToken ct): Task. EmployeeCareGrantGuard.CheckRemovalAsync(int employeeId, DateTimeOffset now, CancellationToken ct): Task<EmployeeResult<Employee>?>, null = guards pass, non-null = error; gọi bên trong transaction và sau P1 global lock.

Test support mới EmployeeTestSupport.CreateAsync(): Task<Fixture>; Fixture : IAsyncDisposable cung cấp Database (PostgresTestDatabase), Factory (WebApplicationFactory<Program>), Clock (TimeProvider test), ClientAsync(string username): Task<HttpClient>, IdAsync(string username): Task<int>. Fixture arrange account/catalog/grant trong DB petspa_test_<GUID>, runtime SeedData=false; không dùng mật khẩu thật, không SMTP/cloud thật. Mỗi client giữ JWT riêng để kiểm stale token. Dùng sẵn AuthApplicationFactory/PostgresWebApplicationFactory và CareTestSupport.WaitForLockWaitersAsync, không sửa shared factories.

## 4. Thứ tự thực hiện

T1 (read/authz/version) → T2 (E60) → T3 (E53 + care guards) → T4 (concurrency và permission regressions) → T5 (HTTP/session/capability) → T6 (UI live) → T7 (full verification/docs/UAT handoff).

T5 có thể đọc contract đã chốt từ T1, nhưng không nghiệm thu session tới khi T2–T4 xanh. Giữ thứ tự native để tránh làm nhiều phần chưa xác minh; không parallel implementation trên shared files.

### Task 1 — Employee reads, authz trước binding và version

**Contract/business:** P1-R1 GET /api/admin/employees; P1-R2 GET /api/admin/employees/{id}; P1-R3 GET /api/admin/permissions; P1-R4 GET /api/auth/me; FR01, D03/D18, U03/U08/U10. **AC:** AC02, AC07, AC20. **Dependency:** G0/G1/G2.

**Files:** Create Core/DTOs/Identity/EmployeePermissionDto.cs; API Controllers/Identity/EmployeesController.cs; Services/Identity/EmployeePermissionService.cs, EmployeePermissionPolicy.cs, EmployeeVersion.cs; Filters/EmployeeAdminAccessFilter.cs; Extensions/EmployeePermissionExtensions.cs. Modify Controllers/Identity/AuthController.cs (chỉ me) và Program.cs (DI/CORS) theo bảng ownership. Create tests/Identity/EmployeeTestSupport.cs, EmployeeReadEndpointTests.cs, EmployeeVersionTests.cs, EmployeeRequestGateTests.cs. Root backend/src/PetSpa.* và backend/tests/PetSpa.Tests như mục 2.

**Consumes:** Employee response hiện có, PetSpaDbContext, ContractCommand, factory/TimeProvider; API snapshot interfaces mục 3.
**Produces:** CanManageAsync/ListAsync/GetAsync/GetPermissionsAsync/MeAsync và EmployeeVersion.Compute; controller resource filter hoạt động trước binding; các routes read live.

- [x] **1. RED test:** EmployeeReadEndpointTests bao phủ matrix, PageQuery trang=1/kichThuocTrang=20 mặc định/max100, invalid page →400, sort ID tăng, list chứa inactive, detail missing404, không trả MatKhauHash/Email. EmployeeRequestGateTests dùng raw request JSON hỏng/path/query sai: Management_UnauthorizedMalformedInput_Returns403 và NoJwt_MalformedInput_Returns401. Me_UsesDatabaseRoleAndGrantsWithOriginalJwt đổi fixture data rồi gọi lại cùng token, expected snapshot mới.
- [x] **2. Run RED:** dotnet test backend/PetSpa.sln -m:1 --filter "FullyQualifiedName~EmployeeReadEndpointTests|FullyQualifiedName~EmployeeRequestGateTests|FullyQualifiedName~EmployeeVersionTests". Expected fail vì routes/classes chưa có, thường 404; 28P01 không phải expected RED.
- [x] **3. GREEN read slice:** triển khai interfaces read, employee projection một snapshot nhất quán, PageEmployee và catalog ChiAdmin từ đúng 8 code. EmployeeAdminAccessFilter : IAsyncResourceFilter chỉ áp EmployeesController; đọc actor DB trước model binding, service vẫn check riêng. Scope catch TimeoutException/Npgsql transient →503 trong service/filter; không sửa global middleware. auth/me không dùng admin filter. No-store cho success/errors của P1.
- [x] **4. GREEN version/CORS:** Compute hash deterministic từ ID/role/active/UpdatedAt và grant code/CapAt/UpdatedAt đã normalize microsecond, không phụ thuộc order navigation. Detail giữ Employee+ETag cùng snapshot, không query ETag tách khỏi employee. Giữ AllowAnyHeader/Method và origins cũ, thêm WithExposedHeaders("ETag") trong CORS. Test Cors_ExposesEtagAndAllowsIfMatch bằng WAF Origin hợp lệ + OPTIONS/GET.
- [x] **5. Check docs sau G1:** cập nhật đúng read routes/DTO + role/grant semantics của P1 vào api-contract, trạng thái read implemented chỉ sau GREEN; ghi amendment link từ D18, giữ nguyên D03. E53/E60 chưa GREEN chưa ghi đã implemented. Không đổi vùng O1/X1 hoặc operation count chưa được điều phối.
- [x] **6. Verify/refactor:** rerun ba test classes và dotnet test backend/PetSpa.sln -m:1 --filter "FullyQualifiedName~AuthLoginTests|FullyQualifiedName~TokenServiceTests|FullyQualifiedName~CoreEnvelopeTests". Expected 0 failures; chỉ gom mapping/helper cục bộ rồi rerun cùng tập.

### Task 2 — E60 role, audit/replay và optimistic concurrency

**Contract/business:** PUT /api/admin/employees/{id}/role; D18, U01/U02/U06/U07/U08/U09/U10/U12. **AC:** AC01, AC04–AC11. **Dependency:** T1.

**Files:** Modify EmployeePermissionDto.cs, EmployeesController.cs, EmployeePermissionService.cs, EmployeeVersion.cs; create Services/Identity/EmployeePermissionLock.cs. Create tests/Identity/EmployeeRoleEndpointTests.cs và EmployeeMutationPostgresTests.cs. Scoped contract update E60 sau G1.

**Consumes:** RoleWriteRequest/EmployeeResult<Employee>, T1 auth/version/fixtures.
**Produces:** SetRoleAsync signature mục 3; mutation executor trong cùng service dùng audit action EMPLOYEE_ROLE_SET; lock helper được T3 dùng lại.

- [x] **1. RED role tests:** Role_PromoteDoesNotGrant và Role_DemoteKeepsOperationalGrants; theory đủ 8 grant chặn demote409; self403, inactive409, missing404, role số/lạ/case sai400, reason trắng/1001 ký tự400; ADMIN không grant/STAFF legacy grant403. Header missing428/weak/wildcard/multiple malformed400/stale412. Body response chỉ Employee.
- [x] **2. RED replay/version tests:** Role_SameKeyReplaysOriginalSnapshotAndEtag; changed target/reason/desired role/If-Match cùng key409; valid no-op200 tạo đúng một audit cho key mới, version không đổi. Role_ChangesWithinOneClockTick_ProduceDistinctPersistedEtags kiểm sau reload PostgreSQL; role A→B→A vẫn không nhận ETag cũ. Audit rollback không có partial role/audit, timestamp/actor/reason/before/after/result đúng.
- [x] **3. Run RED:** dotnet test backend/PetSpa.sln -m:1 --filter "FullyQualifiedName~EmployeeRoleEndpointTests|FullyQualifiedName~EmployeeMutationPostgresTests". Expected E60 chưa có404 hoặc behavior assertion fail.
- [x] **4. GREEN transaction:** Acquire bootstrap advisory 2026110302 trước lock P1 riêng 2026121753 (kiểm lại chưa trùng key trong code trước dùng). Recheck actor/replay sau wait, không dùng role claim. Chỉ đổi role/UpdatedAt, không auto-grant hoặc xóa grant; giữ ít nhất một active ADMIN có PERMISSION_MANAGE. Self check403 đứng trước mutation; target inactive409. PostgreSQL resource timeout/transient trả503, không lộ exception.
- [x] **5. GREEN replay/version:** fingerprint canonical {operation,targetId,vaiTro,trimmedLyDo,expectedEtag}; audit unique actor/action/requestId. Replay sau authorization/structural validation nhưng trước target/version guards, trả snapshot+ETag gốc. Lưu KetQua JSON { employee, etag } nội bộ; mapping trả body Employee. Non-noop UpdatedAt=max(UTC now truncated microseconds, previous+1 microsecond), no-op không bump; requery persisted snapshot trong transaction trước tạo kết quả. Nếu commit outcome chưa rõ, client retry cùng key, không compensating role write.
- [x] **6. Verify/refactor:** chạy lại hai test classes và T1; expected0 failures. Contract E60/If-Match/error rows đồng bộ phần đã triển khai sau G1; không chạm token issuance. Chưa có lệnh commit.

### Task 3 — E53 replace-all, metadata và bảo vệ care/schedule

**Contract/business:** PUT /api/admin/employees/{id}/permissions; FR01, D03/D04/D17/D18/D23, U02/U04/U05/U06/U07/U08/U09/U10/U11/U12. **AC:** AC01–AC14, AC19. **Dependency:** T2.

**Files:** Modify EmployeePermissionDto.cs, EmployeesController.cs, EmployeePermissionService.cs; create Services/Identity/EmployeeCareGrantGuard.cs. Create tests/Identity/EmployeePermissionEndpointTests.cs, EmployeeCareGrantPostgresTests.cs; extend EmployeeMutationPostgresTests.cs. Consume EmployeeScheduleLock.cs/SpaCapacityCalculator.cs/WorkScheduleService.cs/DemoScheduleSeeder.cs read-only, không sửa chúng mặc định.

**Consumes:** SetRole mutation conventions T2, EmployeeVersion, EmployeePermissionPolicy.IsAdminOnly, existing EmployeeScheduleLock.AcquireAsync.
**Produces:** SetPermissionsAsync và EmployeeCareGrantGuard.CheckRemovalAsync; E53 đầy đủ, không phát hành intermediate endpoint cho phép bỏ CARE_UPDATE mà chưa có guard.

- [x] **1. RED replace/validation:** Permissions_ReplaceAllPreservesRetainedGrantMetadata, Permissions_EmptyClearsAllowedSet; payload missing/null/non-string/null-element/unknown/duplicate/case/whitespace/format/code>60 →400 đúng field/index và không partial write. Regex anchored ^[A-Z][A-Z0-9]*(?:_[A-Z0-9]+)*$; mọi code còn phải exact-match Quyen DB, không Trim/ToUpper. StaffTarget_AdminOnlyGrant_Returns403 đủ8 code; ManagerCanGrantPermissionNotHeldByActor200.
- [x] **2. RED guards:** RevokeCare_OpenPet_Returns409 cho WAITING/IN_PROGRESS/PAUSED/READY và assigned NOT_ARRIVED nếu tồn tại; DONE/CANCELLED history không chặn sai. RevokeCare_InsufficientCommittedMinutes_Returns409Capacity, RevokeCare_LastEligibleWorkerWithReservation_Returns409Capacity; đủ người/phút200, slot rỗng200, past-ended shift không chặn sai. Hotel đang ở/add-on ở ngày khác không mất coverage; không sửa room inventory/assignment/booking. RevokeSchedule_PreservesPendingApprovedAssignmentsAndBooking200, E27/E28 cùng JWT sau đó403.
- [x] **3. Run RED:** dotnet test backend/PetSpa.sln -m:1 --filter "FullyQualifiedName~EmployeePermissionEndpointTests|FullyQualifiedName~EmployeeCareGrantPostgresTests". Expected missing E53/guard behavior, không dùng DB config fail làm RED.
- [x] **4. GREEN grant delta/replay:** chỉ remove grant bị bỏ và add grant mới với actor/CapAt từ server; retained grant metadata giữ nguyên. [] qua guards, lý do bắt buộc, fingerprint {operation,targetId,ordinalSortedDesiredSet,trimmedLyDo,expectedEtag}. Audit EMPLOYEE_PERMISSIONS_SET, no-op/replay/rollback như T2; E53/E60 dùng chung ETag version. Không sửa IsActive/catalog hoặc seed.
- [x] **5. GREEN care guard:** transaction và bootstrap/P1 locks từ T2 → EmployeeScheduleLock target khi mất CARE_UPDATE → ca_lam_viec rows liên quan theo ID tăng (kể cả ca chưa có slot) → slots theo ID tăng → registrations theo ID tăng. Không lấy booking lock sau slot lock. Requery resource set/actor/version/assignment sau mọi wait cần thiết; nếu resource set đổi, bỏ transaction và thử lại tối đa 2 lần sau lần đầu (tổng 3 attempts) rồi503, không commit với resource list cũ. Theo thời gian Asia/Ho_Chi_Minh, với ca chưa kết thúc: nếu SlotDaDat>0 cần ít nhất một eligible worker còn lại, min(TranPhut, workerCount×shiftMinutes)>=PhutDaGiu. Dùng đủ slots add-on và bảo vệ Hotel như spec/WorkScheduleService; chỉ read guard, không hủy/chuyển dữ liệu. Không thực hiện guard care khi grant vốn đã thiếu hoặc vẫn được giữ.
- [x] **6. Verify/refactor:** rerun hai classes + EmployeeMutationPostgresTests + T1/T2. Thêm Permissions_RegrantAfterRevoke_RejectsOriginalEtag, same-set-reordered replay200, duplicate vẫn400 và GrantRemoval_DoesNotInvokeBootstrap test. E53 contract status chỉ implemented khi GREEN. Nếu lock order đòi sửa service TV2 hoặc schema mới, dừng phần liên quan và báo trước, không lén mở scope.


### Task 4 — Chứng minh concurrency và hiệu lực quyền với JWT cũ

**Contract/business:** E53/E60 ↔ E05/E14–E18/E27–E29/E37/E38/E54/E55/E69–E71; D03/D04/D17/D18/D23, U04/U06/U08/U09/U11. **AC:** AC06, AC08–AC14, AC18–AC19. **Dependency:** T3. Đây là lát tích hợp có test độc lập; không tạo cơ chế authz mới cho module khác.

**Files:** Create tests/Identity/EmployeePermissionConcurrencyTests.cs, EmployeePermissionRegressionTests.cs; extend EmployeeMutationPostgresTests.cs và EmployeeTestSupport.cs. Khi test phát hiện lỗi, chỉ sửa helper/service Identity của P1 trước; không đổi service TV2/O1 ngoài write scope nếu chưa điều phối.

**Consumes:** Factory/clients/clock từ T1, E53/E60 từ T2–T3, existing booking/scheduling flows.
**Produces:** Bộ test PostgreSQL có synchronization thật, bằng chứng DB authz từ request kế tiếp và audit/replay không bị race.

- [x] **1. RED race tests:** TwoAdmins_SameVersion_OneSuccessOne412, RoleAndPermissions_ShareOneVersion, SameKeyConcurrentRequests_OneMutationOneAudit, TwoManagers_RevokeOrDemoteEachOther_OneSuccessOther403_OneManagerRemains. Gửi hai orders bằng barrier/interceptor và quan sát pg_stat_activity lock waiter theo CareTestSupport; timeout15s, không dựa Task.Delay/Thread.Sleep để đoán thứ tự.
- [x] **2. RED interaction tests:** theory chạy cả hai thứ tự commit cho revoke CARE vs booking reserve, check-in/reassignment, approve/transfer ca và demo seeder. Assignment thắng → revoke409; revoke thắng → assignment mới không dùng được target thiếu grant; booking thắng → guard không phá capacity; revoke thắng → booking dùng staffing mới. RevokeCare_ConcurrentSlotCreation_RevalidatesResources và RevokeCare_HotelAndAddonCommitmentsRemainProtected kiểm resource set mới/ca chưa có slot, không chỉ ngày booking gốc. Nếu slot set đổi liên tục, bounded restart rồi503, không deadlock treo hoặc partial write.
- [x] **3. RED JWT/replay regression:** dùng nguyên Authorization header đã phát trước thay đổi: demote/revoke PERMISSION_MANAGE → P1 request mới403; elevate + grant explicit → P1 cho phép theo DB; remove CARE_UPDATE → care403 khi guard cho phép thu hồi; remove SCHEDULE_REGISTER → E27/E28 403 nhưng rows giữ nguyên; remove REPORT_READ → reports403; remove SYSTEM_CONFIG → catalog403. Booking ADMIN overrides và CUSTOMER_LOOKUP override vẫn giữ. Replay_AfterLaterMutation_ReturnsOriginalSnapshotAndEtag200; Replay_AfterActorDemotion_Returns403.
- [x] **4. Run targeted:** dotnet test backend/PetSpa.sln -m:1 --filter "FullyQualifiedName~EmployeePermissionConcurrencyTests|FullyQualifiedName~EmployeePermissionRegressionTests|FullyQualifiedName~EmployeeMutationPostgresTests". Test đã pass ngay là evidence characterization, không thay code để tạo RED giả; ghi rõ test nào RED thật rồi sửa nhỏ nhất trong P1.
- [x] **5. Resolve/refactor và xác nhận invariant:** recheck actor/replay sau lock wait; giữ actor+action+requestId unique. Self edit403 + global serialization khiến nhánh “actor hợp lệ xóa manager cuối” không thể đi qua API bình thường; test đúng self/mutual behavior và count cuối >=1, không bypass authz trong test để ép409. Guard count vẫn tồn tại phòng trạng thái thay đổi ngoài protocol. Test seeder chỉ dùng disposable PostgreSQL, không sửa bootstrap để tự regrant.
- [x] **6. Verify GREEN:** chạy toàn bộ Identity tests rồi Scheduling/Care/Booking/Reporting/Billing/Notification tests hiện có qua full suite ở T7. Với O1 chưa có code, chỉ đánh dấu existing outbox worker regression; thêm case E65/E66 same-JWT revoke SYSTEM_CONFIG vào checklist integration chờ O1, không viết assertion404 rồi coi là pass authz.

### Task 5 — API client, current session và capability quản lý

**Contract/business:** bốn read routes + E53/E60; D03/D18, U03/U06/U08/U11. **AC:** AC11, AC15, AC17, AC20. **Dependency:** T1–T4; G1 cho shared files.

**Files:** Create frontend/src/services/api/employeePermissionService.js và components/shared/SessionUnavailableNotice.vue; modify stores/auth.js, utils/permissions.js, services/api/httpClient.js, App.vue, router/index.js. Create tests/unit/employeePermissionService.spec.js, liveAuthRefresh.spec.js, employeePermissionAccess.spec.js, httpClientPermissionEvents.spec.js và tests/components/SessionUnavailable.spec.js; extend tests/components/LiveSessionScope.spec.js. Không sửa canAccess override ngoài capability mới.

**Consumes:** T1 route/DTO/ETag; existing httpClient interceptors, useWorkspaceStore.resetPrivate, auth normalization/mock behavior.
**Produces:** client và store contract sau:

~~~javascript
employeePermissionService.list({ trang, kichThuocTrang }) // Promise<Envelope<PageEmployee>>
employeePermissionService.getCatalog() // Promise<Envelope<PermissionItem[]>>
employeePermissionService.getSnapshot(id) // Promise<{ success: true, data: Employee, etag: string }>
employeePermissionService.getCurrent() // Promise<Envelope<Employee>>, GET /auth/me
employeePermissionService.putPermissions(id, body, etag) // Promise<{ success: true, data: Employee, etag: string }>
employeePermissionService.putRole(id, body, etag) // cùng shape
// auth store:
auth.refreshCurrentUser() // Promise<Employee|null>, rejects hạ tầng error
// sessionStatus: "unverified" | "ready" | "unavailable"; sessionError: string|null
// capability: EMPLOYEE_PERMISSIONS_MANAGE
~~~

- [x] **1. RED client:** test đúng method/path/body camelCase/If-Match, list query, reject thiếu ETag, giữ errorCode/traceId/field errors; live không gọi mockCall/operationClient. Test adapter thực thi response transforms để kiểm ETag qua interceptor unwrap, không mock httpClient chỉ trả ETag giả rồi bỏ qua điểm metadata đang bị mất.
- [x] **2. RED session/security:** concurrent navigation/focus/403 chỉ một auth/me request; current DB snapshot thay cache, same snapshot không ghi localStorage lần nữa; Refresh_LateResponseCannotAdoptPreviousActor sau storage switch/logout; 401 clear token + private state; Refresh_503BlocksPrivateViewWithoutClearingToken kiểm token giữ lại nhưng sessionStatus=unavailable, user/current capabilities không được xem như verified. Invalid me envelope fail đóng; me không có PERMISSION_MANAGE vẫn hợp lệ. Mock initAuth không gọi me.
- [x] **3. Run RED:** npm --prefix frontend test -- tests/unit/employeePermissionService.spec.js tests/unit/liveAuthRefresh.spec.js tests/unit/employeePermissionAccess.spec.js tests/unit/httpClientPermissionEvents.spec.js tests/components/LiveSessionScope.spec.js tests/components/SessionUnavailable.spec.js. Expected thiếu client/refresh hoặc behavior assertion fail.
- [x] **4. GREEN transport/store:** per-call transformResponse sau Axios JSON transform để capture ETag trong employeePermissionService; dùng httpClient hiện có, không tạo axios instance mới và không đổi global success envelope. Missing ETag là TEMPORARY_FAILURE client-side, không cho sửa thiếu version. httpClient phát auth:forbidden chỉ cho live request /admin/* hoặc /internal/* có token hiện tại và status403, bỏ qua /auth/me/refresh request có cờ skip; không replay write. Store refresh promise theo token/store và generation chống response cũ; initAuth live phải xác minh me thay vì tin localStorage. Login thành công vẫn dùng Session canonical; không decode role claim làm quyền.
- [x] **5. GREEN protected flow:** App nghe focus/visibilitychange trở lại visible/auth:forbidden và storage hiện có, dedupe qua store; clear private state trước render khi snapshot/identity thay hoặc session không xác minh được. App chỉ che protected RouterView bằng loading/SessionUnavailableNotice khi chưa ready; public pages vẫn hoạt động. Router xử lý sessionStatus unavailable trước nhánh redirect login/capability, không loop, retry khôi phục route mong muốn. auth.can cho live chỉ dùng user đã verified. EMPLOYEE_PERMISSIONS_MANAGE = active ADMIN + explicit grant, còn mock ADMIN vẫn vào mock staff qua capability tương đương cũ. Giữ SYSTEM_MANAGE mapping và ADMIN overrides ngoài P1.
- [x] **6. Verify/refactor:** rerun targeted tests và tests/unit/auth.spec.js, tests/unit/permissions.spec.js, tests/components/Phase2Navigation.spec.js. Với existing live tests phụ thuộc initAuth, thêm response me đúng account trong fixture khi test mới làm phát sinh request; giữ toàn bộ assertions cũ, không bỏ mock/live regression. Expected0 failures, không network ngoài test adapters.

### Task 6 — Màn quản lý live, confirmation và recovery

**Contract/business:** E53/E60 + P1-R1…P1-R3; D18, U01–U12. **AC:** AC15–AC17, AC20. **Dependency:** T5; G1 cho router/menu.

**Files:** Modify frontend/src/views/admin/AdminStaffView.vue; create views/admin/MockAdminStaffView.vue, components/admin/EmployeePermissionsPanel.vue, EmployeePermissionEditor.vue. Modify router/index.js chỉ meta staff và layouts/AppLayout.vue chỉ menu staff. Create tests/components/AdminEmployeePermissions.spec.js, EmployeePermissionEditor.spec.js; extend employeePermissionAccess.spec.js/Phase2Navigation.spec.js cho route/menu. Consume useSpaCommand.js/useAction.js/ActionFeedback.vue/PrimeVue Dialog read-only.

**Consumes:** service/store/capability T5, useSpaCommand.run(fields, send)/reset.
**Produces:** wrapper mock/live rõ ràng; EmployeePermissionsPanel live table; EmployeePermissionEditor props {employeeId:number, mode:"permissions"|"role"} và emits saved/close, không trộn hai mutation thành một transaction.

- [x] **1. RED list/visibility:** LiveStaff_NoMockFallbackAndNoAccountCrud; list loading/empty/503/retry/page, self/inactive đọc được nhưng không sửa; thiếu capability không hiện menu/route/action; STAFF có SCHEDULE_APPROVE không mở P1. MockStaff_PreservesExistingCreateToggleRoleFlow test wrapper dùng mock component, không chuyển mock sang backend vô ý.
- [x] **2. RED editor:** open fetch detail+catalog, lỗi catalog không có editable checklist; role/grant diff và reason bắt buộc; eight ChiAdmin grants disabled/forbidden trên STAFF; [] hiển thị thu hồi grant, ADMIN vẫn có cảnh báo override. Editor_Conflict412PreservesDraftAndRequiresNewConfirmation; network/503 retry giữ nguyên target/body/requestId/If-Match; double click chỉ một request; failure giữ field errors và không báo success; self target API403 vẫn được xử lý nếu UI bị thao túng.
- [x] **3. Run RED:** npm --prefix frontend test -- tests/components/AdminEmployeePermissions.spec.js tests/components/EmployeePermissionEditor.spec.js tests/unit/employeePermissionAccess.spec.js tests/components/Phase2Navigation.spec.js. Expected missing component hoặc unsupported old mock path, không coi assertion đã sửa bớt là GREEN.
- [x] **4. GREEN components:** giữ nguyên mock screen cũ trong MockAdminStaffView, wrapper chọn bằng IS_MOCK_ENABLED; live chỉ dùng employeePermissionService. Editor fetch snapshot/catalog mới mỗi lần mở, bỏ response của target cũ khi đổi target/đóng. Dùng useSpaCommand với logical fields gồm operation/targetId/expectedEtag và desired role/sorted set/reason; send chỉ body canonical + If-Match header, không lọt metadata operation/target/etag vào JSON. Editor disable sửa payload khi uncertain; chỉ retry command cũ hoặc người dùng chủ động bỏ/tải lại, không tự đổi requestId khi outcome chưa rõ.
- [x] **5. GREEN recovery/accessibility:** 412 giữ draft để so sánh, tải snapshot mới chỉ theo hành động rõ của người dùng, phải xác nhận lại mới gửi key mới; 409 hiển thị assignment/capacity/demote guard cụ thể; 401/403 disable editor và refresh session; 503/mất mạng không nuốt draft. Dialog có accessible name, checkbox labels/fieldset, field error association, aria-live, keyboard Tab/Enter/Escape đúng pending state, focus trả nút mở khi đóng. Khi actor/session đổi, reset pending command và private rows, không render response thuộc actor trước.
- [x] **6. Verify/refactor:** targeted component tests + npm --prefix frontend test; expected0 failures. Kiểm menu staff guard mới không làm mất schedule route; không sửa menu outbox, staffService.getMailOutbox hoặc visibility SYSTEM_MANAGE.

### Task 7 — Regression, documentation và UAT handoff

**Contract/business:** toàn bộ P1 và các dependent routes trong T4; D03/D04/D17/D18/D21/D23. **AC:** AC01–AC20. **Dependency:** T1–T6 GREEN; G3/G4 cho integration/UAT tương ứng.

**Files:** update scoped api-contract.md, scope-and-decisions.md, requirements-traceability.md theo G1; update spec/plan trạng thái đúng thực tế; create docs/superpowers/reviews/2026-12-03-sprint3/2026-12-17-s3-p1-handoff.md khi có kết quả thật. Không tạo tài liệu requirements/design trùng lặp, không stage logs/.tmp hoặc agent folders.

**Consumes:** implementation/tests từ T1–T6 và snapshot code O1/X1 khi người dùng tích hợp.
**Produces:** bằng chứng test counts, AC/test mapping, shared-file handoff và checklist UAT; không đồng nghĩa deploy/merge.

- [x] **1. Targeted checkpoint:** chạy commands mục 6, lưu SHA/worktree, test names, counts, exit code và sanitized artifact paths. Nếu compile/test fail, sửa trong scope rồi chạy lại tập bị ảnh hưởng; không ghi số test mới dự đoán.
- [x] **2. Full verification:** chạy đủ backend tests, frontend tests/build, backend build theo mục6. Phân biệt failures baseline, failures mới, warning dependency và no-op live spikes. Full suite fail thì ghi BLOCKED/FAIL; không dùng targeted GREEN để gọi toàn bộ task nghiệm thu.
- [x] **3. Docs/contract sync:** E53/E60 + read routes/DTO/ETag/412/428 khớp implementation, traceability gắn D18 + U01–U12 → AC → tests; giữ numbering/count operation theo G1. Ghi giới hạn legacy STAFF grants, bootstrap regrant, UI không push realtime và overrides ngoài P1. Không đổi spec security để hợp thức hóa code khác yêu cầu.
- [x] **4. Diff/schema/shared review:** chạy git diff --check; git status --short; git diff --name-only bda02ac --; liệt kê cả untracked files và kiểm không có new migration/schema/dependency/deploy change. Đối chiếu ownership table; phát hiện file ngoài scope thì dừng phần đó/báo, không tự revert thay đổi của người khác.
- [ ] **5. Integration/UAT:** thực hiện mục7 chỉ sau G3/G4. Với O1 chưa có code hoặc không có môi trường được phép, đánh dấu PENDING rõ ở handoff, không tự tạo user/quyền hoặc restart service live.
- [x] **6. Automated DoD cuối:** sau thay đổi cuối (nếu có) chạy lại relevant tests và commands full được ảnh hưởng; expected0 failures. Tạo summary actual baseline → actual after, số discovered test mới và pass/fail/skip, source/doc paths; bàn giao TV2 review. Dừng, không commit/push/PR/merge hoặc deploy nếu chưa được phép.

## 5. Mapping requirement → AC → implementation → test

Các test names là deliverables cần tạo, chưa tồn tại và chưa chạy ở giai đoạn plan.

| Requirement | AC | Task/implementation | Automated evidence |
|---|---|---|---|
| R01/R02/R04, D18 | AC01 | T2/T3 controller+DTO+service | EmployeeRoleEndpointTests; EmployeePermissionEndpointTests: response envelope/body/validation |
| R03/U08 | AC02 | T1 resource filter + service checks | EmployeeRequestGateTests.Management_UnauthorizedMalformedInput_Returns403 |
| U05 | AC03 | T3 SetPermissionsAsync | EmployeePermissionEndpointTests.Permissions_ReplaceAllPreservesRetainedGrantMetadata và invalid payload theories |
| U01/U07/U12 | AC04 | T2 role guard, T3 policy | Role_DemoteKeepsOperationalGrants; StaffTarget_AdminOnlyGrant_Returns403; ManagerCanGrantPermissionNotHeldByActor |
| U02 | AC05 | T2/T3 self guard | E53/E60_SelfTarget_Returns403 trong endpoint classes |
| R03/U09 | AC06 | T2 global transaction lock | EmployeePermissionConcurrencyTests.TwoManagers_RevokeOrDemoteEachOther_OneSuccessOther403_OneManagerRemains |
| U10 | AC07 | T1/T2/T3 target guards | ReadInactive200; Missing404; InactiveMutation409; unauthorized403 |
| U06 | AC08 | T1 version; T2/T3 If-Match | TwoAdmins_SameVersion_OneSuccessOne412; RoleAndPermissions_ShareOneVersion; microsecond/ABA tests |
| R04 | AC09 | T2/T3 audit result/fingerprint | SameKeyConcurrentRequests_OneMutationOneAudit; changed target/body/reason/If-Match conflict409; reordered set replay200 |
| R04 | AC10 | T2/T3 transaction+delta | EmployeeMutationPostgresTests audit fields/rollback/no-op; retained metadata assertions |
| R03/U08 | AC11 | T2–T5 DB authz/auth/me | EmployeePermissionRegressionTests stale-JWT role/grant changes; liveAuthRefresh.spec.js |
| U04 | AC12 | T3 EmployeeCareGrantGuard | RevokeCare_OpenPet_Returns409; historical DONE/CANCELLED allowed |
| U04/R05/D04/D17/D23 | AC13 | T3/T4 resource locks/guards | capacity/booking/assignment/slot-creation/Hotel/add-on PostgreSQL races |
| U11 | AC14 | T3/T4 preserve schedule | RevokeSchedule_PreservesPendingApprovedAssignmentsAndBooking; old JWT E27/E28 403 |
| U03 | AC15 | T5/T6 HTTP+live panel | employeePermissionService.spec.js; AdminEmployeePermissions.spec.js loading/error/mock isolation |
| U03/U05/U06 | AC16 | T6 editor/useSpaCommand | EmployeePermissionEditor.spec.js conflict/uncertain replay/confirmation/keyboard+focus |
| R03/U03 | AC17 | T5 store/App/router; T6 visibility | liveAuthRefresh.spec.js; LiveSessionScope.spec.js; SessionUnavailable.spec.js; employeePermissionAccess.spec.js |
| R05/D03/D21 | AC18 | T4/T7 regression | EmployeePermissionRegressionTests + existing Booking/Care/Scheduling/Reporting/Billing/Notification suite; O1 same-JWT tests after G3 |
| R05 | AC19 | T3/T4 no seed side effects | GrantRemoval_DoesNotInvokeBootstrap; demo-seeder race and existing DemoScheduleTests, SeedDataTests |
| U03/P06 | AC20 | T1 read/CORS; T5 transport; T7 docs | EmployeeReadEndpointTests; Cors_ExposesEtagAndAllowsIfMatch; service tests; full contract/traceability check |

## 6. Verification commands và cách ghi kết quả

Thực thi từ worktree P1 sau khi được phép implement. Không cần chạy lại app tests chỉ để tạo/chỉnh plan.

~~~powershell
$env:PETSPA_LIVE_SPIKE_ENABLED = 'false'

# P1 backend, bao gồm WebApplicationFactory + PostgreSQL concurrency:
dotnet test backend/PetSpa.sln -m:1 --filter "FullyQualifiedName~PetSpa.Tests.Identity"

# Existing seed regression; không chạy seeder trên runtime live:
dotnet test backend/PetSpa.sln -m:1 --filter "FullyQualifiedName~DemoScheduleTests|FullyQualifiedName~SeedDataTests"

# P1 frontend:
npm --prefix frontend test -- tests/unit/employeePermissionService.spec.js tests/unit/liveAuthRefresh.spec.js tests/unit/employeePermissionAccess.spec.js tests/unit/httpClientPermissionEvents.spec.js tests/components/AdminEmployeePermissions.spec.js tests/components/EmployeePermissionEditor.spec.js tests/components/SessionUnavailable.spec.js tests/components/LiveSessionScope.spec.js

# Full regression và builds:
dotnet test backend/PetSpa.sln -m:1
npm --prefix frontend test
npm --prefix frontend run build
dotnet build backend/PetSpa.sln --no-restore

# Review:
git diff --check
git status --short
git diff --name-only bda02ac --
git diff bda02ac -- backend/src/PetSpa.Api/Migrations
git diff bda02ac -- frontend/package.json frontend/package-lock.json
git ls-files --others --exclude-standard
~~~

DoD: tất cả relevant/full tests 0 failures, build exit0, diff whitespace clean, không có schema/dependency change ngoài scope. Warnings ghi đầy đủ; không tự coi baseline warning là đã sửa. Ghi số test mới từ actual discovered inventory sau khi baseline rerun trên cùng SHA/command; cùng test count không chứng minh regression coverage.

Regression bắt buộc: booking create/approve/reschedule/cancel với overrides cũ; care assignment/actions/photo; E27/E28/E29/E54/E55; reports explicit REPORT_READ; catalog explicit SYSTEM_CONFIG; existing outbox worker/templates/dedupe. Chạy E65/E66 integration khi O1 có code trên checkout được người dùng cho phép; chạy tests #66 khi TV2 tích hợp qua quy trình được phép. Không tự fetch+merge/rebase để đạt gate.

Không dùng backend/.env staging, không mở live integration spikes hoặc gửi mail thật. Các test snapshot tamper/legacy/inactive dùng fixture test DB riêng, không sửa account runtime.

## 7. Live UAT nhiều tài khoản — checklist có điều kiện

Owner UAT: TV1 thao tác, TV2 review kết quả; chỉ làm trên môi trường và account test đã được người dùng chỉ định theo G4. Data setup/migration/quyền truy cập không được plan này tự cấp phép. Không dừng/restart môi trường live local của người dùng.

Tài khoản cần người vận hành chuẩn bị qua quy trình được phép: A/B = hai active ADMIN có PERMISSION_MANAGE; C = STAFF có CARE_UPDATE/SCHEDULE_REGISTER và ca/assignment test; D = inactive; E = ADMIN thiếu PERMISSION_MANAGE; F = STAFF legacy có PERMISSION_MANAGE, chỉ nếu có sandbox phù hợp để kiểm negative case. F không được tạo qua E53 vì policy phải từ chối. Không đưa username/password/token thật vào report.

- [ ] A/B đăng nhập bằng hai browser profiles; giữ session C/E và các JWT trước thay đổi để kiểm next-request behavior.
- [ ] E không có route/menu/action P1 và gọi API trực tiếp403; F dù có grant cũng403; không token401. Backend độc lập với việc ẩn UI.
- [ ] A xem directory/catalog/detail gồm D; D không sửa được409. A tự sửa quyền/role403, không tạo successful audit.
- [ ] A nâng C sang ADMIN: grant không auto-tăng; cấp grant U07 chỉ sau role ADMIN. Muốn hạ C về STAFF phải gỡ toàn bộ8 grant trước; grant vận hành giữ nguyên.
- [ ] A/B mở cùng target; A lưu trước, B lưu snapshot cũ nhận412, draft giữ lại, không tự overwrite; B tải và xác nhận lại mới lưu.
- [ ] Mô phỏng mất response trên request test bằng công cụ môi trường đã cho phép; retry key/body/If-Match cũ chỉ một audit, trả snapshot/ETag gốc. Không gửi lại mù bằng key mới.
- [ ] A/B cùng cố thu hồi PERMISSION_MANAGE/hạ role của nhau; một người mất khả năng quản trị theo DB, luôn còn >=1 active manager; JWT cũ không vượt guard.
- [ ] Thu hồi CARE_UPDATE khi C còn pet/thiếu capacity →409, dữ liệu nguyên vẹn. Sau xử lý assignment/nhân sự qua luồng nghiệp vụ được phép, revoke thành công; request care kế tiếp bị403.
- [ ] Thu hồi SCHEDULE_REGISTER: ca PENDING/APPROVED, booking/assignment giữ nguyên; C mất E27/E28, vẫn care nếu còn CARE_UPDATE/assignment và đủ điều kiện.
- [ ] Thu hồi REPORT_READ/SYSTEM_CONFIG trong dataset test: request kế tiếp reports/catalog403 trên JWT cũ. Booking Admin override vẫn giữ; UI không diễn đạt “không còn mọi quyền” chỉ vì bỏ grant.
- [ ] Khi O1 sẵn sàng: revoke SYSTEM_CONFIG rồi gọi E65/E66 cùng JWT cũ →403, không retry/send mail; kiểm O1 explicit forbidden state. Không hứa menu SYSTEM_MANAGE biến mất khi Admin bypass ngoài P1 còn giữ.
- [ ] Tab focus/navigation/403 cập nhật auth/me; cross-tab đổi account xóa private rows trước render; mất kết nối me hiển thị retry, giữ token nhưng không hiện nội dung bảo vệ. Public pages vẫn dùng được.
- [ ] Keyboard-only: mở editor, duyệt checkbox, nhập reason, xác nhận, lỗi field, đóng/quay lại; labels/focus/aria-live rõ, pending không double-submit.
- [ ] Không rerun DbInitializer sau khi thu hồi grant để “sửa demo”. DemoScheduleSeeder có thể báo thiếu quyền đúng thiết kế; không cấp lại ngoài luồng.
- [ ] Ghi PASS/FAIL/PENDING từng dòng, thời điểm, SHA, role của actor, HTTP/errorCode và audit count đã che dữ liệu nhạy cảm. Thu dọn/khôi phục chỉ dataset test theo sự cho phép riêng; không đụng tài khoản thật.

## 8. Self-review và điểm dừng bàn giao

- [x] Đủ R01–R05/U01–U12 và AC01–AC20 → tasks/tests trong mục5; Review Focus đủ năm failure modes và tests có owner.
- [x] Interfaces result/DTO/service/client, tên capability và headers thống nhất; requestId/body/ETag không bị rơi qua Axios unwrap hoặc useSpaCommand.
- [x] Toàn bộ task gắn contract và business decisions, có RED/GREEN/refactor hoặc regression characterization rõ; không yêu cầu commit.
- [x] Không có task mặc định sửa auth model/schema/seed/outbox hoặc nhận code #66; shared-file gates nêu cụ thể.
- [x] Baseline hiện chưa xanh, O1/X1 integration/UAT chưa chạy được ghi đúng status; plan không dùng kết quả dự kiến như evidence.
- [x] Plan ghi rõ người dùng phải duyệt plan trước code. Khi được phép implement, đọc executing-plans + test-driven-development, thực thi từng task và dùng verification-before-completion lúc bàn giao.

**DỪNG Ở ĐÂY:** gửi plan để người dùng review. Không bắt đầu T1, không tạo DTO/controller/tests hoặc sửa canonical shared docs chỉ vì plan đã được ghi ra đĩa.
