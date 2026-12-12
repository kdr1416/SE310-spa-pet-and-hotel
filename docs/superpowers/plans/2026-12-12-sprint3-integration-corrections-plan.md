# Sprint 3 Integration Corrections — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use `executing-plans` để thực hiện lần lượt sau khi người dùng cho phép implementation. Steps dùng checkbox `- [ ]`. Không tự chạy plan trong phiên chỉ lập tài liệu; commit/push/merge chỉ khi có chỉ dẫn cho phép tương ứng.

**Goal:** Sửa ba lỗi đã xác nhận, bảo vệ chính sách E32 và khép handoff đúng ownership theo các quyết định người dùng đã chốt.

**Architecture:** Giữ controller → service/DbContext → PostgreSQL; bổ sung private guard/lock trong CatalogService đang có và lọc dòng HUY trong hai phép tính hiện tại. Dùng transaction/advisory lock có sẵn; không thêm framework, repository, schema hoặc lớp analytics. R1/U0 là prerequisite từ plan Sprint 3 gốc, không được triển khai lại toàn bộ trong các PR sửa lỗi này.

**Tech Stack:** .NET 10, EF Core/Npgsql, xUnit/WebApplicationFactory; Vue 3, PrimeVue, Vitest; PostgreSQL loopback cho kiểm chứng transaction.

**Spec:** [2026-12-12-sprint3-integration-corrections-design.md](../specs/2026-12-12-sprint3-integration-corrections-design.md). Tham chiếu [plan Sprint 3 gốc](2026-12-03-sprint3-enterprise-readiness-plan.md), [api-contract](../../design/api-contract.md), [scope-and-decisions](../../requirements/scope-and-decisions.md).

**Trạng thái:** Người dùng duyệt execution sau khi Astra đóng P3-02 ở v2.1. Task 2–5 đã triển khai và targeted GREEN; Task 1 remote sync đã fast-forward tới 79f7b67, Task 6 giữ đúng dependency/ownership, Task 7 đã lưu evidence/checks cho hai nhánh; full suite còn 17 lỗi baseline nên chưa Merge eligible/W1 accepted. Đã được phép commit/push/tạo draft PR; chưa merge. Baseline phân tích là `79f7b67`; phải kiểm tra lại remote khi bắt đầu. Nguồn code mới nằm ở origin/develop/checkout review, không mặc định develop local đã chứa các commit này.

**Sửa v2 (12/12/2026):** đối chiếu 3 finding P2 và 4 finding P3 trong review implementation plan của Astra; bảng phản hồi ở cuối tài liệu. Chỉ làm rõ cách thực thi/kiểm chứng, không thay quyết định nghiệp vụ của spec.

**Sửa v2.1 (12/12/2026):** sau review v2 (6/7 finding đã đóng), bổ sung riêng P3-02 tại 6A.3: precondition, expected HTTP và success payload của các case Public. Không đổi sáu finding đã đóng hoặc scope/ownership R1.

## Global Constraints

- C1 vẫn thuộc Wave 2. Sửa regression đã merge không yêu cầu làm hết C2/C3/C4 hoặc B1–B3 để nghiệm thu Wave 1.
- Giữ integration theo plan; đồng bộ với origin/develop và tiếp tục PR task vào integration. Không reset/force-push hoặc ghi đè commit/file chưa commit của người khác.
- Không thêm dependency, schema, migration hoặc đổi auth. Không chạy database update lên Neon; không import backend/.env để chạy test.
- Mọi test PostgreSQL dùng `PETSPA_TEST_POSTGRES` trỏ loopback theo backend/README.md; PostgresTestDatabase tạo/migrate/drop database thử nghiệm riêng.
- Giữ nguyên route, SYSTEM_CONFIG/REPORT_READ và envelope hiện hành. Chỉ dùng 400 VALIDATION_FAILED, 409 INVALID_TRANSITION và các mã sẵn có đã chốt.
- TDD cho ba bug: RED hành vi → sửa tối thiểu → GREEN. Test đặc tả hành vi đã đúng, như một số case E32, được phép pass ngay; không sửa logic đúng để tạo RED giả.
- Không trộn 17 lỗi baseline, TemporaryDemoBypassCapacity hoặc NU1903 vào các PR này. Chạy baseline mới và đối chiếu thật; không sao chép số 704/17 của tree cũ thành kết quả mới.
- `Program.cs` chỉ theo extension/module hiện có khi task gốc cần; các fix tính phút/Catalog/E32 không cần thay Program.cs.
- Không commit .claude/, .agents/, .codex/ hoặc 5 file report untracked của người dùng. Khi được phép commit, stage file tường minh và dùng Git identity của repo, không ghi công AI.

## Evidence bắt buộc cho mọi lượt test

Các lệnh dưới đây là lệnh sẽ chạy khi execution được phép. Trước baseline, chọn một thư mục evidence ngoài checkout; giữ lại đường dẫn để dùng trong mỗi shell tiếp theo:

```powershell
$correctionsEvidenceRoot = Join-Path $env:TEMP ('petspa-corrections-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $correctionsEvidenceRoot | Out-Null
```

Mỗi lượt có `--logger "trx;LogFileName=..."` và `--results-directory` riêng như các bước bên dưới. Nếu chạy lại, dùng hậu tố lượt mới (`-02`, ...), không ghi đè RED/baseline. Ghi thêm console log và exit code; frontend lưu console test/build log riêng.

Không chỉ dựa exit code: phải có TRX, `executed > 0`, và từng test mới được yêu cầu đã xuất hiện trong Results. Theory phải đủ case của task (ví dụ ma trận COR-03 có 6 case); filter sai, “No test matches”, skip/no-op hoặc compile/setup failure không được tính GREEN hay RED nghiệp vụ. Đọc `ResultSummary.Counters` và tên test/case từ TRX trước khi ghi evidence. Với targeted GREEN, mọi case bắt buộc phải Passed, không có skip; RED phải có assertion fail đúng hành vi được mô tả.

## Review Focus

1. Hai PATCH hợp lệ cùng combo phải cùng thành công và kết thúc ở một tập yêu cầu hoàn chỉnh; audit/replay không ghi union hoặc dùng snapshot mới nhất thay kết quả cũ — Task 3.
2. Tắt service đua với tạo/bật/đổi thành phần combo phải giữ invariant ở cả hai thứ tự commit; không chỉ khóa theo requestId — Task 4.
3. Combo sai đã tồn tại trước fix phải được phát hiện/xử lý trước khi bán tiếp; không giả định môi trường thật đã có hoặc chưa có dữ liệu sai — Task 4.
4. Dòng HUY không tính phút hoặc vào mẫu số KPI Hotel; không làm đổi các chỉ số pet/ca khác — Task 2.
5. Biên size mới không được âm thầm thay giá snapshot, và DTO chung không được làm lộ risk trong JSON Public — Task 5 và gate Task 6.

## Phạm vi, ownership và thứ tự

| Task | Owner theo vai trò | Có thể bắt đầu khi | Deliverable |
|---|---|---|---|
| 1. Baseline + tài liệu chuẩn | TV1, phối hợp owner R1/U3 | Người dùng cho phép thực thi Git/docs | Baseline thống nhất, contract/spec/plan phản ánh quyết định |
| 2. Phút HUY | TV3 / A1–A2 | Task 1 | FIX-A1A2-01; COR-05/06/07 |
| 3. Catalog serialization | TV2 / C1 | Task 1 | FIX-C1-02; COR-02 |
| 4. Catalog invariant + legacy | TV2 / C1 | Task 3 | FIX-C1-01; COR-01/03/04/10 |
| 5. E32/check-in snapshot | Owner C1 + owner Checkin phối hợp | Task 4 | COR-04 và chính sách spec §9.1 được kiểm chứng |
| 6A. Contract/privacy R1 | Owner R1 | Trong quá trình làm R1, trước review/bàn giao; không chờ U0 | COR-08 backend và JSON contract |
| 6B. Shared presentation U0 | Owner U0 | Trong quá trình làm U0, trước bàn giao; không chờ R1 | COR-09 foundation và props/slots đã review |
| 6C. Consumer U3 + smoke | Owner U3 | R1 và U0 đã bàn giao, gồm evidence 6A/6B | COR-08/09 tích hợp, không coi fixture là live hoàn tất |
| 7. Verify + evidence + registry | TV1, reviewer theo plan gốc | Phần việc tương ứng đã xong | Kết quả lệnh thật, trạng thái/registry đúng; không tự nhận W1 đạt |

Task 2 chạy độc lập Task 3–5 sau baseline. Task 3–5 cùng CatalogService phải tuần tự, không giao hai người sửa file này song song. 6A/6B chạy trong task gốc tương ứng; chỉ 6C là gate chờ cả hai. Không trì hoãn test backend R1 vì U0 hoặc trì hoãn ba bug fix vì handoff UI chưa xong.

Nhóm branch/PR dự kiến: Task 2 trên `fix/s3-a1a2-cancelled-minutes`; Task 3–5 tuần tự trên cùng `fix/s3-c1-composition`, tách commit theo task khi được phép rồi một PR correction C1 vào integration. Task 4 chỉ cần code Task 3 trong nhánh này, không cần một merge trung gian trước khi viết guard. Các checkpoint 6A/6B/6C tiếp tục trong nhánh task gốc của owner R1/U0/U3. Gate Merge eligible áp dụng cho từng PR, không buộc thêm PR trung gian hoặc cho phép tự merge khi baseline đỏ.

Nếu owner C1 đồng thời đang làm R1 theo vai trò TV2, TV1 chốt khung thực hiện hoặc handoff người khác trước; không tự ngắt R1 để chạy C1 chỉ vì task Catalog nằm sớm trong tài liệu này. Đây là điều phối nguồn lực, không thêm prerequisite kỹ thuật R1 → C1 hoặc R2 → N3.

## Task 1 — Đồng bộ baseline và chuyển quyết định vào tài liệu chuẩn

**Files:** cập nhật đúng mục trong `docs/superpowers/specs/2026-12-03-sprint3-enterprise-readiness-design.md`, `docs/superpowers/plans/2026-12-03-sprint3-enterprise-readiness-plan.md`, `docs/design/api-contract.md`. Giữ amendment spec này làm nguồn truy vết; không thêm quyết định D/Q mới thay các quyết định đã có.

**Interfaces:** Produces baseline SHA chứa S3-00/N1/C1/A1/A2/U3 và contract đã chốt cho E30b/E31a/b/E32/E14/E69/E67/E68. Không đổi tổng operation trong PR feature; tổng thuộc Task 7/TV1.

- [x] **1. Kiểm tra và bảo toàn Git.** `git fetch origin`, `git status --short`, `git worktree list --porcelain`; ghi local/remote SHA, ahead/behind và file chưa commit. Tạo backup ref cần thiết, sao lưu/hash file chưa commit trước mọi thao tác có thể tác động. Không tự stash hoặc ghi đè worktree khác.
- [x] **2. Kiểm tra fast-forward.** `git merge-base --is-ancestor origin/feat/sprint3-enterprise-readiness origin/develop` phải exit 0. Khi đã được phép push, dùng normal fast-forward push `git push origin origin/develop:refs/heads/feat/sprint3-enterprise-readiness`. Nếu không còn ancestor hoặc remote đổi, dừng bước sync để đối chiếu; không reset, force-push hoặc chọn bản ours/theirs hàng loạt.
- [x] **3. Kiểm tra SHA sau sync**, rồi tạo các nhánh fix từ `origin/feat/sprint3-enterprise-readiness`; tránh commit vào develop. Giữ develop local với commit chưa push nguyên trạng, không buộc nó giống remote để bắt đầu task.
- [x] **4. Thu baseline trước code:** tại SHA đã đồng bộ, chạy `dotnet test backend/PetSpa.sln --logger "trx;LogFileName=t1-baseline.trx" --results-directory "$correctionsEvidenceRoot/t1-baseline"`, `npm --prefix frontend run test -- --maxWorkers=2`, `npm --prefix frontend run build`. Lưu SHA/TRX/log, danh sách fail và thông báo lỗi; có thể còn fail baseline, không tự ghi PASS hoặc mặc định đúng 17. Compile/setup lỗi phải được phân biệt với assertion fail. Kết quả này là đầu vào so sánh của Task 7, không phải bắt chạy lại baseline sau khi code đã sửa.
- [x] **5. Ghi quyết định vào các mục sở hữu:** invariant Catalog + HTTP, loại HUY trong R3.2/R3.6, E32/giá snapshot, aggregate nhẹ, shape/projection/privacy R1, đường merge và định nghĩa trạng thái task. Đánh dấu R1 còn planned nếu chưa có implementation; không biến hợp đồng được duyệt thành endpoint đã bàn giao.
- [x] **6. Verify tài liệu:** `git diff --check`, kiểm tra link/registry/projection bằng đối chiếu spec amendment §6/§8.1. Ghi SHA trước/sau và tình trạng file người dùng; không cần tạo unit test giả cho thao tác Git/Markdown. Commit tài liệu chỉ khi được phép, tách khỏi commit tính tổng của Task 7.

## Task 2 — Loại HUY khỏi tải việc E14 và phút KPI E69

**Files:** Modify `backend/src/PetSpa.Api/Services/Care/CheckinService.cs` (`LoadAssignmentWorkloadAsync`), `backend/src/PetSpa.Api/Services/Reporting/StaffKpiService.cs` (`ComputeAsync`). Create `backend/tests/PetSpa.Tests/Reporting/CancelledServiceMinutesPostgresTests.cs` cho ba regression trên PostgreSQL/WAF. Extend `backend/tests/PetSpa.Tests/Care/AssignmentEndpointTests.cs`, `backend/tests/PetSpa.Tests/Reporting/StaffKpiEndpointTests.cs` cho các case boundary/legacy còn thiếu; không đổi fixture dùng chung làm lệch test khác.

**Interfaces:** Giữ `GetAssignmentCandidatesAsync(int actorId, ShiftQuery query, CancellationToken)` và `Task<StaffKpiReport> ComputeAsync(DateOnly tuNgay, DateOnly denNgay, CancellationToken ct = default)`; không đổi DTO. Consume OrderServiceState.HUY, R3.2/R3.6, D04/D23.

- [x] **1. RED:** thêm `Candidates_CancelledExtraDoesNotCountShiftMinutes`, `Kpi_CancelledExtraDoesNotCountServiceMinutes`, `Kpi_HotelWithOnlyCancelledSpaHasNullOnTimeRatio` trong CancelledServiceMinutesPostgresTests, dùng PostgreSQL/WAF để kiểm chứng SQL projection và JSON endpoint.

```csharp
Assert.Equal(60, candidate.TaiViec.PhutTrongCa); // base60 + extraHUY180
Assert.Equal(60, kpi.PhutDichVu);
Assert.Equal(0, hotelKpi.PhutDichVu);
Assert.Null(hotelKpi.TyLeDungHan);
```

- [x] **2. Chạy RED trước sửa:** `dotnet test backend/PetSpa.sln --filter "FullyQualifiedName~CancelledServiceMinutesPostgresTests" --logger "trx;LogFileName=t2-red.trx" --results-directory "$correctionsEvidenceRoot/t2-red"`. Ba test mới phải thực sự chạy; ghi fail 240 thay 60 và Hotel denominator chưa đúng. Fail fixture/compile không tính RED.
- [x] **3. Sửa hai phép Sum:** lọc `TrangThai != OrderServiceState.HUY` trước khi cộng. Dùng tổng sau lọc để chọn pet có phút dịch vụ của KPI. Không đổi score/tiebreak/eligibility/soPet7Ngay/soPetHoanTat hoặc E27. Thêm fixture literal hai pet/120 phút, ca khác và biên ngày VN cho COR-07; không mở rộng việc loại pet đang gán sang chỉ số khác.
- [x] **4. GREEN:** `dotnet test backend/PetSpa.sln --filter "FullyQualifiedName~CancelledServiceMinutesPostgresTests|FullyQualifiedName~AssignmentEndpointTests|FullyQualifiedName~AssignmentScoringTests|FullyQualifiedName~StaffKpiEndpointTests|FullyQualifiedName~ReportPeriodTests" --logger "trx;LogFileName=t2-green.trx" --results-directory "$correctionsEvidenceRoot/t2-green"`. Expected exit 0; xác nhận ba regression mới Passed, ghi count thật và legacy field còn nguyên. Commit riêng khi được phép: `fix(care): exclude cancelled services from workload and KPI`.

## Task 3 — Serialize thay thành phần combo trước khi đọc

**Files:** Modify `backend/src/PetSpa.Api/Services/Billing/CatalogService.cs`. Create `backend/tests/PetSpa.Tests/Billing/CatalogMutationConcurrencyTests.cs` và test-only `backend/tests/PetSpa.Tests/Billing/CatalogPostgresSupport.cs` cho các chế độ interceptor/barrier/observer bên dưới, dùng lại ở Task 4. Reuse `Infrastructure/PostgresTestDatabase.cs`, `PostgresWebApplicationFactory.cs`, `Foundation/FoundationTestSupport.cs`; không sửa database test guard.

**Interfaces:** E31b; api-contract §1 idempotency và §6 thành phần/snapshot, D07/D08. Giữ ICatalogService và chữ ký CreateComboAsync/UpdateComboAsync/UpdateServiceAsync. Private helper dự kiến `Task AcquireCompositionLockAsync(string operation, CancellationToken cancellationToken)` trong CatalogService, không tạo service interface mới.

**Lựa chọn triển khai của plan:** dùng một transaction-scoped PostgreSQL advisory lock cho nhóm thao tác liên quan composition: `COMBO_CREATE`, `COMBO_PATCH`, `SERVICE_PATCH`. Key ổn định từ SHA256 của chuỗi `catalog-admin:composition:v1`, lấy 8 byte đầu theo cùng cách BinaryPrimitives.ReadInt64BigEndian hiện có. Thứ tự: request-id lock → kiểm tra replay lần hai → composition lock → perform/read target. E30a/E32 và các GET không tranh lock này. Đây là serialization cho ghi cấu hình Admin tần suất thấp, không khóa read/booking; đổi lại các mutation composition/service PATCH được tuần tự hóa. Nếu phải tối ưu lock nhỏ hơn, cần giữ nguyên cả COR-02/03 thay vì bỏ bảo vệ race đa tài nguyên.

**Hai chế độ test-only, phải có trong source repository để checkout sạch tự tái hiện được:**

- **RED — BeforeComponentServiceRead:** `ReaderExecutingAsync` nhận diện query `FROM dich_vu AS ...` và `ANY(...)` của việc nạp `request.MaDichVu` trong UpdateComboAsync, sau khi AsSplitQuery đã nạp collection combo cũ. Không bắt các JOIN dich_vu của query collection. Hai request có interceptor được gắn nhãn A/B riêng; mỗi bên báo đã đến điểm này rồi chờ release chung. Test đợi đủ **2 arrivals** bằng TaskCompletionSource/WaitAsync, kiểm tra cả hai đã tới rồi mới release. Lúc đó cả hai đã đọc `[A]` trước bất kỳ ghi delta nào. Không dùng timing/sleep; barrier thiếu arrival là lỗi orchestration, không phải RED nghiệp vụ.
- **GREEN — BeforeCompositionLock:** chuyển sang `NonQueryExecutingAsync` trước SELECT pg_advisory_xact_lock với đúng key composition; không bắt nhầm key request-id. Báo đủ 2 arrivals trước khi gửi lệnh, rồi release cả hai để database tranh lock. Không yêu cầu hai request cùng vượt lock hoặc cùng đọc collection. Giữ nguyên HTTP/DB/audit/replay assertions; bỏ chế độ barrier sau read khỏi lượt GREEN.
- Mỗi lượt dùng hai context/actor/requestId độc lập, cùng PostgreSQL database thử nghiệm; timeout hữu hạn (ví dụ 10 giây cho mỗi signal), finally release/cancel request còn chờ. Có thể dùng hai WAF cùng DB với interceptor gắn nhãn riêng, không thêm hook/header logic vào code sản phẩm. Chế độ RED và GREEN được chọn tường minh trong fixture khi chuyển bước TDD; probe ngoài repo chỉ là tài liệu tham khảo.

- [x] **1. RED:** test `ConcurrentComboPatches_CommitRequestedSetsAndReplayOwnSnapshots` với hai DbContext/actor/requestId và combo `[A]`. Hai request `[A,B]`, `[A,C]` đều 200; DB đúng một tập yêu cầu, 2 audit thành công. Replay từng request cùng payload trả snapshot riêng, audit vẫn 2. Fixture request hợp lệ qua WebApplicationFactory; PostgreSQL thật.

```csharp
Assert.Equal(HttpStatusCode.OK, first.StatusCode);
Assert.Equal(HttpStatusCode.OK, second.StatusCode);
Assert.True(finalIds.SequenceEqual(ab) || finalIds.SequenceEqual(ac));
Assert.Equal(2, successfulAudits.Count);
```

- [x] **2. Chạy RED từ checkout sạch trước sửa**, chọn BeforeComponentServiceRead: `dotnet test backend/PetSpa.sln --filter "FullyQualifiedName~ConcurrentComboPatches_CommitRequestedSetsAndReplayOwnSnapshots" --logger "trx;LogFileName=t3-red.trx" --results-directory "$correctionsEvidenceRoot/t3-red"`. Test phải được discover, đủ 2 arrivals; hai HTTP 200 và DB union `[A,B,C]` làm assertion tập cuối fail. Timeout hoặc không gặp composition lock chưa tồn tại không được dùng làm RED. Sau sửa chọn BeforeCompositionLock, ghi cấu hình fixture khác nhau vào evidence, không đổi assertions để che lỗi.
- [x] **3. Thêm helper và gọi trước perform**, chỉ khi Database.IsRelational; giữ nguyên request-id lock, fingerprint, quyền, audit và replay. Test InMemory không được coi là chứng minh lock. Không thêm lock cho booking, không giữ transaction qua network/SMTP.
- [x] **4. GREEN:** `dotnet test backend/PetSpa.sln --filter "FullyQualifiedName~CatalogMutationConcurrencyTests|FullyQualifiedName~AdminCatalogEndpointTests" --logger "trx;LogFileName=t3-green.trx" --results-directory "$correctionsEvidenceRoot/t3-green"`. Expected exit 0, test mới Passed với đủ 2 arrivals trước lock, không timeout, replay không có mutation/audit mới. Commit riêng khi được phép: `fix(catalog): serialize combo composition mutations`.

## Task 4 — Invariant active và xử lý combo legacy

**Files:** Modify `backend/src/PetSpa.Api/Services/Billing/CatalogService.cs`, extend `Billing/AdminCatalogEndpointTests.cs`, `Billing/CatalogMutationConcurrencyTests.cs`. Create `backend/tests/PetSpa.Tests/Billing/CatalogInvariantPostgresTests.cs`, `backend/scripts/audit-active-combos.sql`. Modify `backend/tests/PetSpa.Tests/PetSpa.Tests.csproj` chỉ để copy SQL audit như test data (không đổi PackageReference). Update `backend/README.md` với cách chạy audit read-only và sửa qua E31b; không sửa migration.

**Interfaces:** E30b/E31a/E31b; quy tắc combo/snapshot api-contract §6, D04/D07/D08. Consume composition lock của Task 3. Private helper dự kiến `Task<List<ApiErrorItem>> ValidateActiveComponentsAsync(IReadOnlyCollection<int> serviceIds, CancellationToken ct)`; dùng Validation/CatalogMutationResult hiện có. Guard tắt service dùng predicate active dependent combo bên trong cùng lock/transaction. Không đổi public ICatalogService signatures.

- [x] **1. RED COR-01:** tạo active `[activeA,inactiveB]` ⇒400/VALIDATION_FAILED/maDichVu; PATCH membership active tương tự ⇒400; chỉ PATCH bật combo nháp có B inactive ⇒400. Combo inactive vẫn lưu được. Tắt B đang thuộc active combo ⇒409/INVALID_TRANSITION. Không có audit thành công hoặc thay đổi một phần khi bị từ chối.
- [x] **2a. Ma trận COR-03:** thêm theory `CatalogRace_StatusMatrix` đủ **6 case** (create/reactivate/replace × hai thứ tự). Có thể gate request thứ hai trước lock tới khi request đầu hoàn tất để ép thứ tự: phần này chỉ chứng minh HTTP/DB/audit, không chứng minh contention. Nếu service-off thắng: 200 rồi 400; nếu combo thắng: 201 ở create hoặc 200 ở PATCH, rồi 409 cho service-off. Trước guard Task 4, các assertion validation/state này phải RED đúng hành vi.
- [x] **2b. Tranh lock thực tế:** thêm theory riêng `CompositionLock_ContentionProtectsRace`, bao phủ cùng các cặp và cả hai thứ tự; đủ 6 case. Request đầu lấy composition lock, test dừng nó trong `NonQueryExecutedAsync` của đúng lock đó trước phần perform. Request thứ hai phải đi tiếp qua `NonQueryExecutingAsync` và thực sự gửi lệnh tranh cùng key, không giữ nó ở gate phía test. Dùng connection observer thứ ba kiểm tra pg_locks: đúng database/key/PID, holder granted=true và waiter granted=false; recorder xác nhận waiter chưa đọc/mutate các bảng catalog (auth/replay query trước lock vẫn được phép). Sau đó mới release request đầu; request hai lấy lock và hoàn tất, kết quả theo ma trận. Như vậy bỏ lock ở một mutation sẽ làm test fail dù ma trận tuần tự vẫn pass.
- [x] **2c. Điều khiển có giới hạn:** test support cung cấp `Task WaitForCompositionLockWaiterAsync(string connectionString, long key, int holderPid, int waiterPid, CancellationToken ct)`. PID lấy từ Npgsql connection đang chạy request; kiểm tra đúng bigint advisory key, không chỉ số lượng command hoặc pg_blocking_pids. Đợi trạng thái server bằng truy vấn async với cancellation/deadline hữu hạn, không sleep để đoán thời điểm. Không có SQL đang chờ/không thấy waiter là FAIL; không biến thành skip. Finally release/cancel để tránh treo. Test lock có thể đã PASS sau Task 3; không ép RED giả cho nó, RED của Task 4 nằm ở guard/matrix chưa đúng.
- [x] **2d. Chạy trước guard:** `dotnet test backend/PetSpa.sln --filter "FullyQualifiedName~CatalogInvariantPostgresTests|FullyQualifiedName~CatalogRace_StatusMatrix|FullyQualifiedName~CompositionLock_ContentionProtectsRace" --logger "trx;LogFileName=t4-red.trx" --results-directory "$correctionsEvidenceRoot/t4-red"`. Xác nhận các case bắt buộc được discover/chạy; phân biệt guard assertion fail với lock/orchestration lỗi. Không chỉ ghi exit code 1.
- [x] **3. Implement tối thiểu:** validate effective state sau PATCH, kể cả không có MaDichVu; khi inactive không áp active-only guard. Kiểm tra dependent active combo trước service-off. Không cascade thành phần/giá/trạng thái các combo khác.
- [x] **4. Legacy COR-10:** script chỉ SELECT ID combo/service và loại vi phạm, dựa trên combo.is_active, chi_tiet_combo và dich_vu.is_active; phát hiện không có thành phần hoặc có thành phần inactive/missing. Trong tests csproj, link `../../scripts/audit-active-combos.sql` vào `TestData/audit-active-combos.sql` với CopyToOutputDirectory=PreserveNewest; test đọc bằng AppContext.BaseDirectory, chạy chính file này trong transaction READ ONLY của PostgreSQL tạm, không chép lại query khác để test. Fixture chèn trạng thái sai từ trước rồi chạy audit; xử lý bằng E31b tắt/sửa và xác minh không còn bán sai, snapshot booking cũ không đổi. Không tự chạy script lên Neon, không đưa repair vào migration. Database vận hành chỉ bàn giao khi audit sạch hoặc luồng bán combo liên quan đã bị chặn/chưa mở; ghi kết quả thật.
- [x] **5. Snapshot COR-04:** combo cũ có snapshot tên/thành phần/giá; sửa catalog, đọc lại booking và downstream invoice fixture. Snapshot đã lưu phải giữ nguyên, không lấy cấu hình mới để viết lại quá khứ.
- [x] **6. GREEN:** `dotnet test backend/PetSpa.sln --filter "FullyQualifiedName~AdminCatalogEndpointTests|FullyQualifiedName~CatalogInvariantPostgresTests|FullyQualifiedName~CatalogMutationConcurrencyTests|FullyQualifiedName~BookingProjectionFeeTests" --logger "trx;LogFileName=t4-green.trx" --results-directory "$correctionsEvidenceRoot/t4-green"`. Expected exit 0, đủ 6 matrix + 6 contention case và các invariant/legacy tests bắt buộc đều Passed. Commit riêng khi được phép: `fix(catalog): enforce active composition and audit legacy combos`.

## Task 5 — Đặc tả E32 và check-in booking cũ bằng test

**Files:** Extend `backend/tests/PetSpa.Tests/Care/CheckinEndpointTests.cs`; create `backend/tests/PetSpa.Tests/Care/WeightBandSnapshotEndpointTests.cs` dùng PostgreSQL/WAF để gọi E32 rồi E15. Chỉ sửa `CatalogService.UpdateWeightCoefficientsAsync`, `CheckinService.CheckinAsync`/`ResolveActualPriceAsync` nếu test chỉ ra lệch chính sách đã chốt; không viết lại vì style.

**Interfaces:** E32/E15, D07/D08 và spec amendment §9.1. E32 dùng SizeWriteRequest.KhoangSize; E15 giữ multipart Checkin, PriceDecision.SIZE_THUC_TE/THU_GON và guard hiện hành. Giá dùng BangGiaSizeSnapshot theo mã size; SizeCamKet trong policy/SizeChot cũ không bị E32 backfill. Không lưu thêm lịch sử biên.

**Fixture bắt buộc, không dùng default storage/clock của host:**

- Tạo database bằng `PostgresTestDatabase.CreateAsync()`. Dùng `PostgresWebApplicationFactory(database.ConnectionString)` và bọc bằng `CareTestSupport.Configure(factory, storage, clock)`, với `storage = new CareTestSupport.Storage()` và `clock = new CareTestSupport.Clock(new DateTimeOffset(2035, 1, 1, 1, 30, 0, TimeSpan.Zero))`. Cả E32/E15 dùng host đã bọc này; không dùng CareTestSupport.Create vì helper đó chọn EF InMemory.
- `Configure` thay IFileStorageService và TimeProvider trong test DI. Fake storage trả URI photo.test, ghi queue upload/read/delete; không Supabase/SMTP thật, không dùng credential/.env. Assert upload queue có một ảnh khi case check-in thành công, để bảo đảm thực sự đi qua nhánh upload.
- Seed Admin có SYSTEM_CONFIG/CHECKIN_PERFORM, assignee active có CARE_UPDATE và ca APPROVED ngày 01/01/2035, giờ VN 08:00–12:00; clock ở 08:30 VN. Booking CONFIRMED, pet NOT_ARRIVED, slot hợp lệ, snapshot tiêm phù hợp, payload xác nhận hợp lệ. Seed trực tiếp trong database test, không bật bootstrap Production.
- Case E15 thành công không có invoice hiệu lực. Các case E32 không sửa pet đã check-in/invoice dùng fixture riêng, không cố check-in pet đang bị invoice guard chặn. Multipart dùng JSON Checkin và PNG byte hợp lệ/Content-Type image/png theo mẫu CheckinEndpointTests; chỉ thay biên/giá/quyết định cần kiểm chứng.

- [x] **1. Viết characterization:** `E32_DoesNotRewriteBookedSnapshotsOrInvoices`, `Checkin_AfterE32UsesCurrentBandsAndBookedPriceTable`, `Checkin_ThuGonAfterE32KeepsCommittedPrice`, `Checkin_MissingPriceDecisionDoesNotApplyIncrease`. Giữ test ThuGon snapshot hiện có.
- [x] **2. Fixture cụ thể:** đặt 8kg ở M; snapshot M=200000/L=300000; giá L hiện hành của catalog đổi thành450000. E32 đổi M từ[5,15) sang[5,7), L thành[7,25), S/XL còn liên tục. Sau E32 chưa check-in: giá/size cam kết, JSON snapshot và invoice fixture không đổi. E15 SIZE_THUC_TE được xác nhận ⇒size thực tế/chốt L, giá300000; THU_GON có nội dung thỏa thuận ⇒size thực tế L, size chốt M, giá200000. Thiếu quyết định ⇒validation fail, không ghi tiền/nhận pet. E32 cũng không sửa pet đã check-in hoặc invoice đã lập/PAID.
- [x] **3. Chạy trước sửa:** `dotnet test backend/PetSpa.sln --filter "FullyQualifiedName~WeightBandSnapshotEndpointTests" --logger "trx;LogFileName=t5-before.trx" --results-directory "$correctionsEvidenceRoot/t5-before"`. Cả bốn test mới phải được discover/chạy. Expected: hành vi đã đúng có thể PASS ngay; không ép RED giả. Nếu FAIL đúng chính sách thì làm RED→GREEN tối thiểu; lỗi storage/ca/ảnh/fixture không tính bug giá. Đối với legacy snapshot thiếu/hỏng, ghi rõ behavior/nguồn dữ liệu và phạm vi riêng; không tự đổi fallback legacy khi chưa có quyết định, không coi giá catalog mới là snapshot hoặc thêm migration để khôi phục biên cũ.
- [x] **4. Verify:** `dotnet test backend/PetSpa.sln --filter "FullyQualifiedName~WeightBandSnapshotEndpointTests|FullyQualifiedName~CheckinEndpointTests|FullyQualifiedName~AdminCatalogEndpointTests" --logger "trx;LogFileName=t5-verify.trx" --results-directory "$correctionsEvidenceRoot/t5-verify"`. Expected exit 0 và các test mới Passed, không cần đổi invoice/auth. Commit khi được phép, chỉ các thay đổi thực sự cần thiết: `test(care): pin E32 check-in snapshot policy` (hoặc fix tương ứng nếu phát hiện lệch).

## Task 6 — Ba checkpoint bàn giao R1/U0 và tích hợp U3

6A và 6B thuộc quá trình thực hiện các task gốc, phải có evidence trước review/bàn giao; không chờ cả R1/U0 merge mới viết test. Chỉ 6C có prerequisite cả hai đã bàn giao trên integration. Không tạo lại CustomerRiskService/anti-spam/UI foundation chỉ để làm ba fix; chưa có prerequisite thì 6C ghi BLOCKED, không tạo API giả hoặc bắt owner U3 tự làm backend R1.

**Files/ownership:** R1 sở hữu `backend/src/PetSpa.Api/Services/Booking/CustomerLookupService.cs`, BookingCreateService/BookingManagementService, CareTasksService, DTO Customer/Booking/BookingPet và các controller/DTO risk do task R1 tạo. U0 sở hữu `frontend/src/utils/formatters.js`, shared StatusBadge/LoadingState/EmptyState/ErrorState. U3 sở hữu `frontend/src/views/admin/AdminCustomerRiskView.vue`, `AdminStaffKpiView.vue`, `components/booking/CustomerRiskBadge.vue`, `services/api/customerRiskService.js` và các view consumer. Không sửa chéo branch đang có người làm.

**Interfaces:** D22/D23/D25, HTTP E67/E68 và projection E05/E06/E10a/E10b/E38 theo spec §6.1; giữ page/size query, DTO items/trang/kichThuocTrang/tongSo, masked phone, nullability và lần gắn/gỡ gần nhất. U0 bàn giao component public props/slots trong PR của nó; U3 dùng contract đó, không tự tạo bộ props/map nhãn cạnh tranh. Không định nghĩa service API nội bộ mới cho R1.

### 6A — Contract và privacy trong quá trình làm R1, trước bàn giao

Owner R1 create/extend `backend/tests/PetSpa.Tests/Booking/CustomerRiskContractTests.cs` trên chính nhánh R1; không cần U0. Các rule suggest90 ngày/threshold/grant/audit/enforcement vẫn theo task R1 gốc.

- [ ] **1. Pin query và pagination:** E67 mặc định FLAGGED/page1/size20; hai filter, trang2, tổng sau filter/quyền và sort maKhachHang tăng. Với actor có quyền và dữ liệu hợp lệ khác, từng query `loai=INVALID`, `page=0`, `size=0`, `size=101` trả 400 VALIDATION_FAILED với errors.field tương ứng; không chỉ test HTTP 400 chung.
- [ ] **2. Pin mask và metadata:** E67/E68 trả `0901234567` thành chính xác `090****567` (3 số đầu, 4 dấu *, 3 số cuối); helper/projection với dữ liệu thiếu hoặc dưới9 chữ số trả `****`, không lộ số đầy đủ. E68 cập nhật rồi gỡ NONE: item trả muc=NONE nhưng giữ lyDo của lần gỡ và canhBaoAt bằng clock lần gỡ (timestamp cố định để so); replay không đổi metadata/audit.
- [ ] **3. Pin JSON nội bộ/Public:** E05/E10b data.canhBao; E06 data[i].canhBao; E10a/E38 data.items[i].canhBao. NONE có property và ValueKind.Null dù CustomerRiskItem giữ metadata lần gỡ; WARNING/BLOCKED đúng mức/lý do. E04/E08/E09 Public không có property risk ở bất kỳ tầng JSON và không có lý do sentinel, gồm E04 BLOCKED 403. Không dùng global omit-null để che Public rồi làm mất property nội bộ.

**Bốn case Public bắt buộc của bước 6A.3:** seed lý do risk sentinel riêng, clock cố định, payload/slot/công suất và các guard khác hợp lệ. Assert HTTP/envelope/trạng thái nghiệp vụ trước assertion privacy; không chấp nhận 400/404/rate-limit hoặc error payload thay cho response thành công cần kiểm chứng.

| Test trong CustomerRiskContractTests | Precondition | Expected trước khi kiểm tra privacy |
|---|---|---|
| PublicCreate_WarningSucceedsWithoutRiskFields | Khách WARNING, E04 request hợp lệ và các guard đặt lịch khác được đáp ứng | 201, success=true, data có booking vừa tạo; DB có booking đúng request. |
| PublicCreate_BlockedReturnsGeneric403WithoutRiskFields | Khách BLOCKED, request hợp lệ ngoài điều kiện risk | 403 BOOKING_NOT_ALLOWED, success=false; message chung “Vui lòng liên hệ quầy để đặt lịch”, không nêu mức/lý do. Không tạo booking hoặc giữ sức chứa. |
| TrackingLookup_ValidPairReturnsSuccessWithoutRiskFields | Booking hiện có gắn khách có cảnh báo, trackingCode/SĐT đúng pair; không bị khóa/rate-limit | E08 trả 200, success=true, data tracking của đúng booking; không dùng pair sai để lấy error JSON. |
| TrackingCancel_EligibleBookingReturnsSuccessWithoutRiskFields | Booking PENDING/CONFIRMED, chưa pet nào check-in, còn ít nhất 2 giờ trước đầu ca; khách có cảnh báo, pair hợp lệ, không bị khóa/rate-limit | E09 trả 200, success=true, data của đúng booking; booking thực sự chuyển CANCELLED. |

Sau các assertion trên, kiểm tra **toàn bộ JSON đã serialize** của cả bốn response: không có property `canhBao` ở bất kỳ tầng nào và không có lý do sentinel. Với BLOCKED, kiểm tra thêm message không tiết lộ mức; không cấm các field lý do nghiệp vụ khác hợp lệ. Các precondition/status này hiện thực hóa spec §6.1, không đổi nghiệp vụ hay chuyển ownership khỏi R1.

- [ ] **4. Verify trong R1 trước review:** `dotnet test backend/PetSpa.sln --filter "FullyQualifiedName~CustomerRiskContractTests" --logger "trx;LogFileName=t6a-contract.trx" --results-directory "$correctionsEvidenceRoot/t6a-contract"`. Expected exit0, tất cả case query/mask/NONE/privacy và đủ bốn test Public mang tên ở trên được discover/chạy và Passed. Bàn giao SHA, fixture JSON cùng shape và TRX; không đợi U0 mới viết/chạy những test này.

### 6B — Shared presentation trong quá trình làm U0, trước bàn giao

- [ ] **1. Owner U0** tạo/mở rộng test enum coverage/unknown fallback và shared states trong nhánh U0 theo AC6.2–AC6.4. Hoàn tất props/slots StatusBadge/LoadingState/EmptyState/ErrorState; không phụ thuộc R1 để kiểm thử chúng và không tạo map nhãn thứ hai.
- [ ] **2. Verify và bàn giao:** `npm --prefix frontend run test -- --maxWorkers=2` và `npm --prefix frontend run build`, lưu log riêng `t6b-*`; required tests của U0 phải thực sự chạy, không chỉ các test cũ pass. Bàn giao SHA, đường dẫn test, public props/slots và trạng thái review để U3 tiêu thụ. Không coi U0 hoàn tất chỉ vì component file tồn tại.

### 6C — Consumer integration và smoke sau bàn giao R1 + U0

- [ ] **1. Kiểm tra prerequisite:** ghi SHA đã merge và evidence 6A/6B của cả R1/U0. Thiếu bên nào thì 6C BLOCKED, nhưng không block việc viết/chạy 6A/6B hoặc ba bug fix.
- [ ] **2. U3 consumer tests:** extend `frontend/tests/components/AdminCustomerRisk.spec.js`, `CustomerRiskBadge.spec.js`, `AdminStaffKpi.spec.js`; dùng JSON fixture của 6A. Hai filter/trang2/gỡ dòng cuối trang refresh membership/count; retry giữ requestId, BLOCKED cần lý do/xác nhận; UI không gọi update chỉ vì chọn người đề xuất. Hiển thị được metadata lần gỡ theo shape đã chốt nhưng không coi NONE là cảnh báo còn hiệu lực.
- [ ] **3. Dùng U0:** thay presentation cục bộ bằng shared components theo props đã review, unknown enum ⇒Không xác định. Backend canhBao của Care thuộc R1, Care board thuộc U1; không kéo các task này vào U3.
- [ ] **4. Verify integration:** `dotnet test backend/PetSpa.sln --filter "FullyQualifiedName~CustomerRiskContractTests" --logger "trx;LogFileName=t6c-integration.trx" --results-directory "$correctionsEvidenceRoot/t6c-integration"`, `npm --prefix frontend run test -- --maxWorkers=2`, `npm --prefix frontend run build`. Expected exit0, required tests được chạy/Passed; lưu log riêng `t6c-*` và SHA tích hợp. Sau đó browser smoke trên backend thật trong môi trường test được cấp, ghi evidence; fixture-only PASS không đóng 6C. PR/review vẫn theo owner R1/U0/U3 và matrix gốc.

## Task 7 — Kiểm chứng cuối, registry và evidence

**Files:** create `docs/superpowers/reviews/2026-12-03-sprint3/integration-corrections-evidence.md`; TV1 cập nhật registry/§7 của `docs/design/api-contract.md` bằng commit riêng sau đợt merge khi được phép. Cập nhật trạng thái plan/traceability đúng phần có bằng chứng, không đánh dấu tất cả Wave1 xong.

**Ba mức trạng thái phải ghi riêng trong evidence/PR:**

| Trạng thái | Điều kiện |
|---|---|
| Fix verified | Targeted cases bắt buộc đã thực sự chạy và GREEN; có RED đúng hành vi cho bug fix, evidence/TRX và không có regression mới qua đối chiếu baseline. Characterization đã đúng không cần RED giả. Trạng thái này không cấp quyền merge. |
| Merge eligible | Đạt gate plan gốc: backend test và frontend test/build xanh, review theo matrix, cùng chỉ dẫn/ủy quyền merge; hoặc có ngoại lệ riêng được người dùng chấp thuận cho PR/SHA đó, ghi rõ failing cases, phạm vi và điều kiện. “Chỉ còn lỗi baseline” không tự miễn gate. |
| S3-W1 accepted | Tất cả prerequisite Wave1 và các checks/đo/traceability của W1 đã đạt; quyết định ngoại lệ W1 nếu có phải được ghi riêng, không tự kế thừa ngoại lệ merge của một PR. |

Task 7 chạy cho từng PR/phần việc sẵn sàng: Task 2–5 có thể được verify dù 6C đang BLOCKED. Report dependency còn thiếu đúng trạng thái; không trì hoãn test fix vì UI chưa bàn giao và không nâng Fix verified thành Merge eligible/W1 accepted.

- [x] **1. Chạy full suite trên tree cuối:** `dotnet test backend/PetSpa.sln --logger "trx;LogFileName=t7-final.trx" --results-directory "$correctionsEvidenceRoot/t7-final"`, `npm --prefix frontend run test -- --maxWorkers=2`, `npm --prefix frontend run build`. Lưu SHA/command/TRX/log và đối chiếu baseline Task 1. Full suite chỉ ghi PASS nếu exit0, có TRX và thực sự chạy test; required targeted cases phải có trong kết quả, không được mất discovery. Nếu vẫn có baseline fail, đối chiếu tên/thông báo và báo số thật; phát sinh fail mới thì xử lý trong scope hoặc ghi blocker cụ thể. Full đỏ dù không có fail mới vẫn chưa đạt gate merge mặc định.
- [x] **2. Ghi evidence cho từng COR-01…COR-10**, tách codefix đã có, test đã pass, handoff còn BLOCKED và việc chưa đo. Cất log/probe read-only ngoài repo nếu chưa chuyển thành test chính thức; không chép test thử nghiệm có dependency đường dẫn máy vào project.
- [x] **3. TV1 đồng bộ registry:** E69 có implementation; E67/E68 chỉ được ghi đã bàn giao khi R1 có thật. Mốc72/74 theo ledger amendment khác79 row kể cả planned và khác số endpoint runtime. C1 không cộng thêm5operation đã có trong baseline. Không tự đóng AC từ việc đổi trạng thái registry.
- [x] **4. Review toàn diff đúng phạm vi**, sửa findings quan trọng với regression RED/GREEN; kiểm tra git status, user files và stage list. Commit hoặc tạo draft PR khi được phép, base integration, ghi rõ nếu chỉ đạt Fix verified và còn gate merge đỏ. Chỉ merge PR correction khi Merge eligible; merge tiếp develop bằng merge commit sau review và chỉ dẫn tương ứng. Không coi việc đã cho phép một merge cũ là ngoại lệ cho PR này; không bypass branch protection hoặc thêm AI attribution.
- [ ] **5. Gate S3-W1 riêng:** ba bug fix và plan này không thay W1. W1 còn tất cả task Wave1, full checks đạt tiêu chí, Lighthouse AC6.1, roster AC4.5, demo scenarios/traceability. Nợ17baseline cần task triage riêng hoặc quyết định ngoại lệ được ghi rõ; không tự coi việc user đã cho merge là waiver W1.

## Kiểm tra độ phủ trước khi giao thực thi

| Quyết định / acceptance | Task chịu trách nhiệm |
|---|---|
| Branch integration, bảo toàn commit/file local | 1 |
| Aggregate nhẹ; không viết lại ComputeAsync/ReportPeriod | 1/2; giữ giới hạn và đo khi task báo cáo cần |
| FIX-A1A2-01, COR-05/06/07 | 2 |
| FIX-C1-02, COR-02 và audit/replay | 3 |
| FIX-C1-01, COR-01/03/10, snapshot Catalog COR-04 | 4 |
| E32 current bands + giá snapshot + xác nhận, COR-04 | 5 |
| Shape/privacy R1/U3, COR-08 | 1 quy định contract; 6A trong R1 trước bàn giao, 6C kiểm chứng tích hợp |
| U0/U3 shared presentation, COR-09 | 6B trong U0 trước bàn giao, 6C tiêu thụ; không triển khai lại task U0 |
| Registry, counters, evidence, W1 không bị thay thế | 7 |

Self-review của plan: đã đối chiếu đủ các quyết định mục9 và COR-01…10; không yêu cầu Wave3 nhom của E69 trong A2, không thêm lịch sử biên size, không mặc định dữ liệu vận hành đang sai. Các test/command/commit/PR ở trên là công việc tương lai, chưa được chạy hoặc tạo trong phiên lập plan này.

## Đối chiếu review implementation plan của Astra — v2

Cả 7 finding được đối chiếu với spec đã chốt và source tại 79f7b67. Các thay đổi dưới đây chỉ chỉnh khả năng thực thi/kiểm chứng, không đổi spec nghiệp vụ, không phải bằng chứng code đã được sửa hoặc test mới đã chạy.

| Finding | Đánh giá đối chiếu | Cập nhật plan |
|---|---|---|
| P2-01 — RED COR-02 phụ thuộc probe ngoài repo | Chấp nhận. Spec yêu cầu tái hiện union và barrier không tự deadlock; composition lock chưa có tại baseline nên interceptor chỉ bắt lock không tạo RED ổn định. | Task 3 định nghĩa BeforeComponentServiceRead bằng ReaderExecutingAsync và BeforeCompositionLock bằng NonQueryExecutingAsync; đủ 2 arrivals, deadline/finally, cùng assertions và lệnh RED riêng. Test support nằm trong repository. |
| P2-02 — ma trận tuần tự không chứng minh contention | Chấp nhận. Hai thứ tự HTTP/DB/audit theo COR-03 vẫn cần, nhưng không thay bằng chứng các mutation tranh cùng lock. | Task 4 tách 6 matrix case và 6 contention case; request hai gửi lệnh thật, observer kiểm tra holder/waiter pg_locks đúng key/PID trước release. Không chỉ đếm command hoặc ngủ để đoán thời điểm. |
| P2-03 — E32/E15 phụ thuộc storage/clock thật | Chấp nhận. PostgresWebApplicationFactory chỉ thay connection/JWT/seed; CareTestSupport.Configure thay clock/storage mà vẫn giữ PostgreSQL. | Task 5 ghi rõ factory composition, fake storage, thời gian/ca APPROVED, grants/state/multipart PNG và fixture invoice tách riêng; kiểm tra upload thật qua fake queue, không gọi Supabase. |
| P3-01 — test R1 viết sau prerequisite bàn giao | Chấp nhận. Spec yêu cầu backend chứng minh shape/privacy trước nghiệm thu; test này không cần U0. | 6A thuộc R1 trước bàn giao, 6B thuộc U0 trước bàn giao; 6C mới chờ cả hai để nối consumer/smoke. Bảng ownership và độ phủ được cập nhật. |
| P3-02 — thiếu assertion DTO đã chốt | Chấp nhận. Spec §6.1 đã chốt validation, mask chính xác, metadata lần gỡ khác projection NONE và kiểm tra response Public thành công. | 6A có query/mask/NONE metadata; v2.1 bổ sung bốn Public test: E04 WARNING 201, BLOCKED 403 với message chung, E08 pair hợp lệ 200, E09 đủ điều kiện hủy 200. Assert HTTP/envelope/DB trước kiểm JSON không có risk/sentinel, tránh error payload làm privacy test pass giả. |
| P3-03 — lệnh không bảo đảm TRX/discovery | Chấp nhận. Không có cấu hình logger mặc định bảo đảm TRX; exit0 không chứng minh filter chạy đúng test. | Thêm quy ước evidence, logger/results-directory riêng cho baseline/RED/GREEN/characterization/contract/final; bắt buộc có TRX, executed>0 và đủ named/theory cases, không skip/no-op/ghi đè evidence. |
| P3-04 — Fix verified bị hiểu thành quyền merge | Chấp nhận. Gate suite xanh/review của plan gốc áp dụng cho PR correction, không chỉ W1. | Task 7 tách Fix verified / Merge eligible / S3-W1 accepted; full đỏ mặc định chặn merge dù chỉ còn baseline fail, ngoại lệ phải được chấp thuận riêng; draft PR không đồng nghĩa được merge. |

Ghi nhận lịch sử review: bản v2.1 khi lập tài liệu chưa có approval execution. Người dùng sau đó đã duyệt execution; tiến độ/kết quả thực tế được ghi tại [evidence](../reviews/2026-12-03-sprint3/integration-corrections-evidence.md). Không suy từ review tài liệu rằng S3-W1 đã đạt.

Review v2 của Astra xác nhận sáu finding còn lại đã đóng; bản v2.1 hoàn thiện P3-02 và được người dùng duyệt execution. Evidence runtime của lượt triển khai được ghi riêng, không thay nghiệm thu S3-W1.

## Tiến độ execution — 12/12/2026

- Baseline dùng SHA 79f7b67, đích fast-forward của integration; remote cb21909 là ancestor. Đã fast-forward integration tới 79f7b67 sau khi được cho phép push. Hai nhánh fix lấy đúng tree đích, không reset develop local hoặc worktree khác.
- Task 2 ở `fix/s3-a1a2-cancelled-minutes`; Task 3–5 và tài liệu/evidence ở `fix/s3-c1-composition`. Tách nhánh đúng phạm vi; commit code A1/A2 ae14879, C1 98fb592/7c91bf4/ca3d32d; draft PR đang được tạo theo yêu cầu người dùng.
- Task 4 dùng theory `CompositionInvariant_BothCommitOrders` thay tên dự kiến `CatalogRace_StatusMatrix`; đủ 6 case và theory contention riêng đủ 6 case. Coverage snapshot combo/giá/tên qua invoice đặt trong CatalogInvariantPostgresTests; test dịch vụ cũ trong AdminCatalogEndpointTests giữ nguyên.
- Task 5 dùng FoundationTestSupport (PostgresWebApplicationFactory bên trong) bọc CareTestSupport.Configure với fake storage/clock. Bốn characterization đều PASS ngay, không sửa code giá để tạo RED giả.
- Review cuối không thấy lỗi source; đã bổ sung E14 Vietnamese-midnight/history ordering và invoice snapshot sau đổi combo theo hai finding coverage. Xem evidence để biết lượt test cuối, trạng thái merge và các dependency còn BLOCKED.
Kết quả cuối: A1/A2 753 pass / 17 fail (770); C1 759 pass / 17 fail (776); 17 tên/message giống baseline ở cả hai. Frontend 372 pass/build pass. Fix verified cho Task 2–5; chưa Merge eligible/S3-W1 accepted. PostgreSQL test riêng đã dừng/xóa; không update Neon, đã được phép commit/push/tạo draft PR; chưa merge.
