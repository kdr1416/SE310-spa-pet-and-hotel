# Sprint 3 integration corrections — evidence

Ngày 12/12/2026, Asia/Saigon. Người dùng đã duyệt implementation plan v2.1 sau khi Astra đóng P3-02. Báo cáo này ghi execution, tách khỏi approval tài liệu và nghiệm thu S3-W1.

## Baseline, nhánh và phạm vi

- BASE cho cả hai nhánh: `79f7b67` (`origin/develop`), đã chứa S3-00/N1/C1/A1/A2/U3. Remote integration `cb21909` là ancestor; đây là tree đích của fast-forward đã duyệt. Người dùng đã cho phép commit/push/tạo PR ngày 12/12/2026; integration đã fast-forward cb21909→79f7b67, không sửa lịch sử. Các PR correction có base integration.
- A1/A2: `fix/s3-a1a2-cancelled-minutes`, checkout `C:/Users/LENOVO/.codex/worktrees/s3-a1a2-corrections/FinalProject`.
- C1/characterization/docs: `fix/s3-c1-composition`, checkout `C:/Users/LENOVO/.codex/worktrees/s3-c1-corrections/FinalProject`.
- Đã được phép commit/push/tạo draft PR cho hai nhánh correction; không merge PR, reset/stash develop local hoặc chỉnh worktree integration đang có. Develop local `035de7d`, commit chưa push và 5 report untracked của người dùng được giữ nguyên.
- Không thêm dependency/schema/migration/auth; không đọc/import backend/.env, không update Neon. Test dùng PostgreSQL loopback port 55433 với DB ngẫu nhiên tự migrate/drop; test cluster riêng được dừng sau kiểm chứng.

## Thay đổi

A1/A2:

- `Services/Care/CheckinService.cs`: loại dòng HUY trước Sum phút E14.
- `Services/Reporting/StaffKpiService.cs`: loại HUY trước Sum phút E69; mẫu số on-time dùng phút sau lọc, Hotel chỉ có extra đã hủy trả null.
- Thêm `Reporting/CancelledServiceMinutesPostgresTests.cs` (3 HTTP/real PostgreSQL regressions); mở rộng AssignmentEndpointTests (2 pet/120 phút, ca khác, loại target chỉ khỏi count, biên lịch sử VN/ordering) và StaffKpiEndpointTests (4 biên nửa đêm VN).

C1:

- `Services/Billing/CatalogService.cs`: sau request-id lock/replay thứ hai, lấy composition transaction advisory lock trước perform/read target. Dùng key SHA256 ổn định cho COMBO_CREATE/COMBO_PATCH/SERVICE_PATCH; không khóa GET/booking/E32, InMemory no-op.
- Validate effective active state trước sửa combo, kể cả reactivate không gửi membership; service-off có dependent active combo trả 409. Giữ 400 VALIDATION_FAILED/maDichVu và 409 INVALID_TRANSITION; không cascade/đổi snapshot cũ.
- Thêm `Billing/CatalogPostgresSupport.cs`, `CatalogMutationConcurrencyTests.cs`, `CatalogInvariantPostgresTests.cs`: hai actor/context, barrier hữu hạn, finally release/cancel; observer pg_locks đúng DB/key/PID/holder granted/waiter chưa granted.
- `backend/scripts/audit-active-combos.sql` chạy SELECT ID/reason; csproj chỉ copy file như content vào TestData, không đổi PackageReference. README ghi audit trước mở bán và repair/disable qua E31b.
- Thêm `Care/WeightBandSnapshotEndpointTests.cs`: real PostgreSQL/WAF + fake clock/storage, bốn case E32; ảnh upload qua fake queue. Không sửa production pricing/check-in policy.
- Cập nhật api-contract/spec/plan gốc bằng các quyết định đã duyệt; E67/E68 vẫn planned, E69 có implementation. Ledger bàn giao72 khác 79 row kể cả planned, không đồng nhất với runtime count. Lưu amendment spec/plan trong checkout để PR truy vết.

## TDD và kết quả lệnh

Mỗi lượt backend chạy `dotnet test backend/PetSpa.sln`, filter theo plan khi targeted, `--logger "trx;LogFileName=<label>.trx" --results-directory "<evidence-root>/<label>"`; console log riêng `<label>.log`. TRX được đọc lại: executed>0, không skip/no-op; đủ named tests/theory cases. Không ghi đè lượt trước.

| Lượt | Pass | Fail | Kết luận |
|---|---:|---:|---|
| t1-baseline |740|17|757 thực thi trước production edits, exit1 |
| t2-red-03 |0|3|E14/KPI240 thay60; Hotel180 thay0; đúng assertion nghiệp vụ |
| t2-green-03 |61|0|Gồm 3 regression, E14 recent bounds 4 case và KPI midnight 4 case; exit0 |
| t3-red-03 |0|1|Đủ 2 arrivals, hai HTTP 200, DB cuối[A,B,C] sai yêu cầu |
| t3-green |7|0|Composition barrier trước lock; tập cuối đúng request, audit/replay riêng |
| t4-red |0|13|6 matrix + 6 contention+inactive draft: sai HTTP400/409, không lỗi orchestration |
| t4-green |20|0|Guard/matrix/contention + Catalog regressions; exit0 |
| t4-legacy-02 |1|0|Actual audit SQL READ ONLY; repair/disable; đổi tên/giá/membership rồi invoice vẫn dùng snapshot cũ |
| t5-before |4|0|Bốn characterization pass ngay, không tạo RED giả |
| t5-verify |50|0|Catalog/concurrency/invariant/check-in/E32 liên quan; exit0 |
| t7-a1a2-final-02 |753|17|770 thực thi, exit1; đủ case mới Passed, không skip; 17 tên/message giống baseline |
| t7-c1-final-02 |759|17|776 thực thi, exit1; đủ case mới Passed, không skip; 17 tên/message giống baseline |

Các lượt đầu t2-red/t2-red-02 gặp constraint fixture, t3-red compile và t3-red-02 serialize null gây400 trước barrier; đã sửa fixture/test và chạy lại tên lượt riêng. Những lượt này không tính RED nghiệp vụ. RED hợp lệ là các dòng ghi ở bảng.

Frontend baseline: `npm --prefix frontend run test -- --maxWorkers=2` ⇒372 pass, exit0; `npm --prefix frontend run build` ⇒exit0. Lượt frontend cuối ghi riêng `t7-frontend-*`; 372 pass, exit0; build pass, exit0. Manifest/lockfile giống baseline, không cài/thêm dependency.

Full lượt đầu trước bổ sung coverage: A1/A2749 pass / 17 fail / 766; C1 759 pass / 17 fail / 776, exit1. Cả 17 tên test và message giống baseline (đã so sánh, delta 0). Lượt cuối sau bổ sung coverage: A1/A2 753/17 và C1 759/17; nameDelta=0, messageChanges=0 ở cả hai. Kết quả từng lượt lưu riêng, không ghi đè baseline.

## Độ phủ spec và review

| AC correction | Bằng chứng / trạng thái |
|---|---|
| COR-01 | 6-case status matrix và inactive draft/reactivate; guard validation/rollback/no audit thành công khi bị từ chối |
| COR-02 | ConcurrentComboPatches_CommitRequestedSetsAndReplayOwnSnapshots: hai200, tập cuốiAB hoặcAC, hai audit, replay snapshot từng request |
| COR-03 | 6matrix + 6CompositionLock_ContentionProtectsRace; observer xác nhận lock waiter thật trước release |
| COR-04 | Legacy combo snapshot + invoice sau đổi tên/giá/membership; bốn E32 snapshot/current-band/confirmed price/THU_GON/missing-decision cases |
| COR-05 | Candidates_CancelledExtraDoesNotCountShiftMinutes trên HTTP/PostgreSQL |
| COR-06 | Kpi_CancelledExtraDoesNotCountServiceMinutes và Kpi_HotelWithOnlyCancelledSpaHasNullOnTimeRatio |
| COR-07 | TwoPetsKeep120MinutesAndOtherShiftIsExcluded (2case), RecentHistoryUsesVietnameseMidnightBounds (4case), E69_UsesExactVietnameseMidnightBoundaries (4case), legacy field/tiebreak tests |
| COR-08 | Contract/privacy đã ghi chuẩn; R1 chưa có service/E67/E68 tại baseline. 6A thuộc owner R1, chưa được thực thi ở correction này |
| COR-09 | U0 chưa có StatusBadge/LoadingState/EmptyState/ErrorState/evidence; 6B thuộc owner U0, 6C U3 integration + live smoke BLOCKED chờ cả R1/U0 |
| COR-10 | Audit SQL thực tế trong transaction READ ONLY nhận diện legacy inactive/empty; E31b sửa/tắt rồi audit 0, snapshot/invoice giữ nguyên. Audit môi trường vận hành chưa chạy, còn gate trước mở bán |

Fresh-context reviewer không thấy lỗi correctness sản phẩm, nêu hai khoảng trống acceptance: E14 lịch sử cần biên VN/ordering và combo cần invoice sau đổi tên/giá/membership. Đã thêm vào tests và chạy GREEN (61 targeted A1/A2, legacy-02=1). Đây là characterization hành vi hiện có; không sửa code đúng để ép RED giả. Review read-only, sau đó một fix pass coverage; không dùng báo cáo reviewer thay evidence test.

## Gate còn mở

- Fix verified: **đạt cho Task 2–5 trong phạm vi local**. Targeted GREEN; TRX full cuối có đủ case mới Passed, không skip; so với baseline có nameDelta=0/messageChanges=0 ở cả hai nhánh. Không có regression mới trong các suite đã chạy.
- Merge eligible: **chưa đạt** vì full suite còn đỏ; chưa có ngoại lệ PR/SHA; đã được phép commit/push/tạo draft PR nhưng chưa được phép merge. Không tự coi17 baseline là waiver.
- S3-W1 accepted: **chưa đạt**. Còn prerequisite Wave 1, R1/U0 handoff, full gate, Lighthouse AC6.1, roster AC4.5, demo/traceability. Không đo benchmark/Lighthouse/roster ở đây.
- Legacy price snapshot thiếu/hỏng: CheckinService.ResolveActualPriceAsync vẫn có fallback catalog hiện hành. Case mới dùng snapshot đầy đủ; không suy ra dữ liệu legacy đã đạt chính sách mới, không đổi fallback ngoài scope.
- Nợ ngoài task: TemporaryDemoBypassCapacity, NU1903 Microsoft.Bcl.Cryptography 10.0.2 và 17 fail baseline. Không sửa ở correction này.

## Baseline fail giữ nguyên phạm vi

Evidence root ngoài Git: `C:\Users\LENOVO\AppData\Local\Temp\petspa-corrections-23bb74dea1ba4030991989620527e6f3`; có console logs, TRX và summary JSON từng lượt. Không đưa TRX/build artifacts vào commit.

- PetSpa.Tests.AvailabilityEndpointTests.Availability_ValidatesSpaDemandAndUsesSlotLimits(scenario: "valid", status: OK, code: null)

- PetSpa.Tests.Foundation.DepositExpiryTests.CleanupCommit_SurvivesNextWriterRollback_AndCapacityDoesNotDoubleCompensate

- PetSpa.Tests.AvailabilityEndpointTests.Availability_ValidatesSpaDemandAndUsesSlotLimits(scenario: "no-grant", status: Conflict, code: "CAPACITY_EXCEEDED")

- PetSpa.Tests.AvailabilityEndpointTests.Availability_ValidatesSpaDemandAndUsesSlotLimits(scenario: "closed", status: Conflict, code: "CAPACITY_EXCEEDED")

- PetSpa.Tests.AvailabilityEndpointTests.Availability_ValidatesSpaDemandAndUsesSlotLimits(scenario: "minute-limit", status: Conflict, code: "CAPACITY_EXCEEDED")

- PetSpa.Tests.Foundation.CapacityTests.Spa_ReadCompensation_CountsPetOnceAndComboMinutesOnce_WithoutWriting

- PetSpa.Tests.Billing.ExtraChargesEndpointTests.AddExtraService_SingleAndComboInSameSlot_AddsMinutesWithoutExtraPetSeatAndSupportsReplay

- PetSpa.Tests.Booking.Issue15BookingTests.Availability_HotelOnlyPet_ConsumesZeroSpaSlots

- PetSpa.Tests.Foundation.SharedDtoContractTests.Response_OnlyExposesContractProperties(name: "Scheduling.ShiftRegistrationDto", expected: "maDangKy,maNhanVien,ngay,maCa,trangThai,lyDoDieuCh"···)

- PetSpa.Tests.Booking.BookingCreateEndpointTests.InvalidBookingDoesNotReserveCapacity(scenario: "minutes", status: Conflict, code: "CAPACITY_EXCEEDED")

- PetSpa.Tests.AvailabilityEndpointTests.Availability_ValidatesSpaDemandAndUsesSlotLimits(scenario: "pet-limit", status: Conflict, code: "CAPACITY_EXCEEDED")

- PetSpa.Tests.Booking.BookingCreateEndpointTests.ConcurrentRequestsReserveLastSeatOnce(sameRequest: False)

- PetSpa.Tests.AvailabilityEndpointTests.Availability_ValidatesSpaDemandAndUsesSlotLimits(scenario: "holiday", status: Conflict, code: "CAPACITY_EXCEEDED")

- PetSpa.Tests.Scheduling.WorkScheduleConcurrencyTests.E04_LastReservationVersusE55TransferRechecksCapacityUnderSlotLock(bookingFirst: False)

- PetSpa.Tests.AvailabilityEndpointTests.Availability_ValidatesSpaDemandAndUsesSlotLimits(scenario: "disabled-staff", status: Conflict, code: "CAPACITY_EXCEEDED")

- PetSpa.Tests.Booking.BookingCreateEndpointTests.InvalidBookingDoesNotReserveCapacity(scenario: "holiday", status: Conflict, code: "CAPACITY_EXCEEDED")

- PetSpa.Tests.Flows.SpaFlowTests.TwoPets_KeepBookedPricesAndCompleteOnlyAfterPaidFinalHandover

## Bàn giao PR — được phép ngày 12/12/2026

Integration remote đã fast-forward `cb21909` → `79f7b67`. Hai nhánh correction được commit/push và tạo draft PR vào `feat/sprint3-enterprise-readiness`; không merge PR hoặc đưa correction vào develop ở bước này.

- A1/A2: `ae14879` — exclude cancelled services from workload and KPI.
- C1: `98fb592` — serialize composition mutations; `7c91bf4` — enforce active composition/audit legacy; `ca3d32d` — characterize E32 check-in snapshot policy.
- Các commit tài liệu bàn giao theo sau các commit code; tổng operation/ledger được tách commit riêng theo ownership TV1. Thay đổi sau verification chỉ là Markdown và bỏ dòng trống dư cuối test file, không đổi logic đã test.
- TV3 Wave 1: A1/A2 đạt Fix verified; U3 risk chưa nghiệm thu vì còn R1/U0, contract/privacy handoff và demo/smoke thật. C1 là correction Wave 2. Commit/push/PR không tự đóng U3 hoặc S3-W1; 17 lỗi baseline vẫn chặn merge mặc định.
