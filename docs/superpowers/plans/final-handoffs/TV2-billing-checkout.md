# TV2 · Cọc, invoice, bàn giao và UI tài chính · Phiên 09

**P0 · feat/final-settlement** → origin/feat/sprint3-enterprise-readiness. Review kỹ thuật / nghiệp vụ TV1 BE + TV4 UI / TV1. Baseline 0682c92d30d529a9c24b17797777d3f7ed2142b3. Mốc này là lịch sử, base hiện tại là integration `43860a4` (đã có F0, D, C, A) hoặc SHA mới hơn TV1 đã kiểm. Chỉ dùng SHA server TV1 xác nhận lại, không lấy develop hoặc local 393509c.

**Mở từ 25/12 cho B1, B2, B3** khi TV1 giao file này. Đọc master phần Capacity và Review Focus, dùng giờ và SHA đã được TL xác nhận. Tổng D1–5 của TV2 là 32h gồm 5h review/phối hợp. Không mặc định có đủ thời gian. Proof PostgreSQL nằm trong G1 module trên DB cô lập. Gate chưa đạt thì báo TL, không tự đổi phạm vi hoặc dùng ngày freeze.

**Cập nhật 24/12.** B2, B3 có ghi chú mới. Nhận thêm G2a và G2b. Căn cứ: [spec 24/12](../../specs/2026-12-24-hotel-spa-booking-amendment-design.md) và mục "Bổ sung 24/12" trong [F0](F0-contract-freeze.md), ưu tiên khi khác bản cũ.

Đọc [design](../../specs/2026-12-20-final-business-completion-design.md) §3 đúng AC bên dưới (finding ID kế thừa từng dòng), §8 và §4 B/F, §6, M2 và audit 02 §4–8. Đọc [F0](F0-contract-freeze.md) theo E tương ứng cho DTO, grant, lỗi và JSON, [matrix](../../../qa/final-regression-test-matrix.md) theo QA, [master](../2026-12-20-final-business-completion-plan.md) phần đường găng. So canonical api-contract §1–5 và scope-and-decisions theo D liên quan trên SHA được giao.

Whitelist dưới đây dùng S = backend/src/PetSpa.Api/Services, K = backend/src/PetSpa.Core, T = backend/tests/PetSpa.Tests, V = frontend/src, U = frontend/tests/components. Nhóm tên trong {} mở rộng thành từng file. Chỉ ghi file liệt kê trong thời gian được giao. Canonical, factory, shared DTO và interface thuộc F0, không sửa ngoài lượt. Test ở dòng T/U là nơi bổ sung assertion hoặc chạy hồi quy theo owner.

## Trạng thái 25/12 · đọc trước khi làm

Mục này ưu tiên khi khác phần dưới. F0, C1, D2, A1–A3 đã ghép. **B1, B2, B3 không còn phải đợi ai.** G2a, G2b vẫn khóa.

**Bắt đầu**

```powershell
git fetch origin
git switch -c feat/final-settlement --no-track origin/feat/sprint3-enterprise-readiness
```

**Thứ tự đề xuất:** B1 → B2 → B3, chạy test sau từng checkbox. Một nhánh, một PR cho cả B.

**Đã có sẵn, không làm lại**

- Phần F0 2h của B2 (DTO, controller, binding E49) đã xong. Controller nay thuộc TV3.
- `CareOperation.ExecuteAsync` đã khóa booking, kiểm quyền trước và sau khóa, xử lý gửi lại và ghi audit. E47, E48, E49, bàn giao thường đã chạy qua hàm này. Race nào đã xanh ngay thì ghi là test hồi quy, không tạo RED giả.
- E47 đã chặn hủy bé cuối còn ở tiệm sau khi có bé nhận sớm.
- Hóa đơn đã bỏ qua dòng `HUY` (`InvoiceService.cs:103`).
- `SpaFlowTests` vẫn xanh sau C1, không cần sửa vì READY.
- Mẫu test PostgreSQL: `Care/FinalCarePostgresTests.cs` và `Booking/FinalBookingPostgresTests.cs`. `Billing/FinalLedgerPostgresTests.cs` chưa có, TV2 tạo mới.

**Còn thiếu trong code**

|Task|Chỗ cần sửa|Hiện tại|Cần đạt|
|---|---|---|---|
|B1|E42, `DepositService.cs:204`|Yêu cầu `DA_DAP_UNG` luôn bị 409|Dùng `DepositAccounting.CanRecordLateReceipt`, kiểm sau khóa|
|B1|E42, `DepositService.cs:173`|Tiền muộn cộng vào lệnh `CHO_HOAN` cũ, chưa trừ phần giữ lại G|Đọc G dưới khóa, tạo lệnh mới, không tăng lệnh cũ|
|B1|E43|Trả `DepositDto`, chưa có cờ từng dòng|`DepositListItemDto` có `choPhepGhiNhanTienMuon`, giữ nguyên các field trang|
|B2|E49, `HandoverService.cs:154`|`traTruocQuyetToan=true` luôn bị 409|Gỡ chặn khi đủ kiểm quyền, lý do và audit nợ|
|B2|E47|`SoDemDaO` chỉ kiểm không vượt `SoDemChot`|Khớp số nửa đêm VN đã qua từ `CheckInAt`, sai thì 409|
|B2|E47 bé cuối, chưa nhận|Phí còn hiệu lực chưa chặn|409 tới khi E22c hủy phí có lý do|
|B3|E26, `InvoiceDto.cs:47`|Gửi `nganHang` bị 400|Gỡ chặn cùng lúc với kiểm dữ liệu, fingerprint và lưu|

**Cách dùng hook của C cho E49 `true`**

- `CareCommand` với `RequireAdmin: true`. Quyền `PET_HANDOVER` được kiểm lại trước khi trả kết quả gửi lại.
- `CareResult.AuditAfter` ghi số nợ, booking, bé và dấu đã trả. `OverrideReason` ghi lý do.
- `LegacyFingerprint` chỉ truyền cho `false` không có lý do.
- Không sửa `CareOperation`. Thiếu gì thì báo TV1 và TV3.

**Mở khóa nhờ A và C:** race E12↔E42 (B1, A1 đã chừa lại cho TV2), E49 thật (B2), E20 với bằng chứng đón sớm (B3).

**Fixture cho phần đón sớm của B3** (dựng qua HTTP, xem `FinalCarePostgresTests`):

1. KTV đang được gán và đang trong ca gửi E18 `POST /api/internal/booking-pets/{id}/care-logs` với `xacNhanHoanTatSom=true`, `maDichVuDaLam` và ảnh.
2. Quầy có `CHECKIN_PERFORM` và `BOOKING_APPROVE` gửi `POST /api/internal/booking-pets/{id}/early-ready` với `{requestId, lyDo, maNhatKy, maDichVuBo}`.
3. Kiểm dòng bỏ thành `HUY`, `TongTamTinh` giảm theo `GiaChot`, hóa đơn khớp số đó.

**Báo lại cho nhóm**

- Khi E42 chạy được: báo TV4 bật form tiền muộn ở màn chi tiết đơn.
- Khi E26 nhận `nganHang`: TV2 bật ô ngân hàng ở `LiveSpaInvoice.vue` trong cùng PR. Adapter đã chuyển sẵn.
- Khi B ghép: báo TV1 để mở G0. TV2 và TV3 duyệt G0, sau đó TV2 làm G2a.

### B1 · 9h ngày 1–3 · AC12/13/16 · QA13–15/18, B08–10/13–14/17–20 · cao

S/Billing/{DepositService,DepositAccounting,BillingSettlementHelper}.cs, S/Reporting/RevenueReportService.cs nếu sai E70, V/components/finance/LiveDepositsRefundsWorkspace.vue, V/services/api/financeService.js, T/{Billing/DepositsRefundsEndpointTests,Reporting/RevenueReportEndpointTests}.cs, mới T/Billing/FinalLedgerPostgresTests.cs, U/LiveDepositsAndHandoverExceptions.spec.js. TV2 B1 sau F0 giữ K/DTOs/Billing/DepositDto.cs cho DepositListItemDto và PageDeposit E43. Không thêm field nội bộ vào DepositDto public.

- [ ] Ngày 1 dành 1h kiểm tĩnh FD05/07 và 1h giao vector cho A1/A3, review rule F0 trong R. G1 B1 bắt đầu bằng reload G và race trên PostgreSQL. Thiếu căn cứ lịch sử thì khóa ghi và báo TV1, không đoán.
- [ ] FR-011. TV4 giữ inline E42 và LiveSpaBookingDetail, không tách form. TV2 giao vector bank, cash, thiếu cọc và timeout cho TV4, duyệt HTTP và kiểm cả hai màn trên build ghép. TV2 chỉ sửa E42 trong finance workspace.
- [ ] FR-V2-001. RED với CONFIRMED + DA_DAP_UNG → hủy muộn/NO_SHOW vẫn DA_DAP_UNG. GREEN sửa RecordReceiptAsync sau khóa, áp rule DepositAccounting F0 trước khi cộng receipt. E43 GetDepositsAsync map cờ choPhepGhiNhanTienMuon từng item, đủ grant mới hiện hành động muộn trong workspace. Không gọi E10b từng dòng. Kiểm cả HET_HAN/HUY, DA_DAP_UNG đang hoạt động và COMPLETED 409, không tự mở cho E47. Test Vitest workspace, reload sau ghi.
- [ ] RED E42 khi no-show/hủy muộn G300 +200 nghìn. GREEN dưới khóa đọc G trước receipt, ghi receipt và lệnh mới cùng transaction. R500 G300 H200 F0 → E45 F200, E70 hoàn một lần. Không tăng pending cũ. Tiêm lỗi giữa hai ghi, retry, hai khoản đồng thời, reload, STAFF_REJECTED G0, thiếu cọc không dời hạn. E44 không vượt dư, E45 đúng ID, chứng cứ và Admin, 100+155 chỉ chi 100. Kiểm QA14a–f. TV2 giữ E12↔E42 trong FinalLedgerPostgresTests sau SHA A. Hai chiều commit theo matrix. E70 thử 16:59:59Z và 17:00:00Z ở biên ngày VN.
- [ ] Hai màn E42 có ngân hàng/mã theo F0 như B3, hiển thị từng lệnh, một Admin đối chiếu trước ghi và sau thực chi. fix: preserve retained deposit and refund orders. Sai ledger thì dừng thu/chi, giữ audit và đối soát từng ID. FR-012 giữ JSON E45 khi hợp lệ và multipart payload + bangChung khi cần file. Test file quá 5 MiB trả 400, replay không chi thêm.

### B2 · 8h ngày 1, 3, 5 · AC03/05/08/09/14 · QA07/10/12/14b–c, B07/12/15 · cao

Ngày 1 TV2 góp patch F0 2h đồng bộ K/DTOs/Care/Handover.cs (ReturnCancelledRequest do TV1 chốt shape, TV2 ghi file), backend/src/PetSpa.Api/Controllers/Care/BookingPetsController.cs, K/Interfaces/Care/IHandoverService.cs, S/Care/HandoverService.cs và T/Care/HandoverEndpointTests.cs. WAF request cũ và false giữ replay, true kiểm Admin + PET_HANDOVER và lý do, đủ điều kiện vẫn 409 chưa bật. Sau F0 giao controller cho TV3. B2 không sửa lại binding. Ngày 3 làm logic nội bộ. Sau C mới dùng hook replay/audit. B2 giữ HandoverService, S/Billing/BillingSettlementHelper.cs, T/Care/{HandoverEndpointTests,PetExceptionsEndpointTests}.cs, T/Flows/SpaFlowTests.cs và FinalLedgerPostgresTests. TV3 hỗ trợ 2h fixture/audit E49 trong test riêng của C, không sửa file B.

- [ ] RED sau E48 A, hai E47 B/C đồng thời. GREEN HandoverAsync, EarlyHandoverAsync, CancelPetAsync và ReturnCancelledPetAsync cùng khóa booking, đọc lại cả đơn. E48 Admin READY còn pet khác, E47 sau đó phải còn pet thật. Không cho dùng E47 giảm giá khách tự đón. Dùng giờ nhận A2, đếm nửa đêm VN tối đa soDemChot, Admin tiệm buộc dừng có audit, sai đêm 409. E47 chỉ dùng khi tiệm không chăm tiếp được, khách tự đón sớm đi qua early-ready. Đơn 0 đêm: số đêm đã ở là 0, phần tiền 50% do G2b nối sau. Combo dở tính phần có dấu. Thử E47↔E48 cùng và khác pet cả hai thứ tự. FR-001 E47 cuối trước nhận có phí 20 phải chặn tới E22c có lý do, không nhả slot sai.
- [ ] E49 trước thu chỉ Admin + PET_HANDOVER có lý do, audit nợ, giữ CANCELLED, trả đúng một lần. Quầy thường theo guard cũ. Kiểm lại cha sau E19/45/49 và E23/26, toàn hủy hết nghĩa vụ mới CANCELLED, còn pet phải PAID, DONE và trả đủ. Giao lỗi cho E1. fix: serialize exception handovers. Rollback khóa ngoại lệ và kiểm kê pet. Kiểm mất role còn PET_HANDOVER trước replay 403, đổi flag/lý do cùng key 409. Chỉ alias fingerprint cũ cho false không lý do. Audit có nợ, actor, booking/pet, lyDo và dấu trả. E19 xong trước E49 vẫn không suy COMPLETED. Test E49 false còn nợ 409, pet chưa nhận/chưa hủy/đã trả 409. Bật true trong B sau khi đủ hook, kiểm cả nhánh âm qua HTTP.

### B3 · 10h ngày 1–5 · AC02/03/05/14–16/20 · QA05–07/12/14/18, B01–20 · cao

S/Billing/{InvoiceService,InvoiceProjection,ExtraChargeService}.cs, V/components/booking/{LiveSpaInvoice,LiveBookingFeesPanel}.vue, T/{Billing/InvoicesEndpointTests,Billing/ExtraChargesEndpointTests,Foundation/BillingSettlementTests}.cs, U/{LiveFeeAndInvoice,LiveSpaSettlement}.spec.js. Ngày 1 B3 chuẩn bị fixture, review tính riêng trong R. FR-008 tách CREATE-only, COLLECT, REVOKE. B09 mixed cọc tắt, B10 toàn hủy, B18 hủy một phần trước invoice theo matrix. B20 dùng seed regression E70 riêng, không ép qua API.

- [ ] RED E20 combo thêm lần mới thiếu suất, E22 phí 20 trước đóng, toàn hủy T0 và T>0. GREEN AddExtraServiceAsync kiểm ca thực, không sửa dòng combo, E22c lý do. E23 xác nhận INVOICE_CREATE, K=min(T,R−H−G), không trừ F lần hai. T0 không invoice, đủ cọc tự PAID. E25 chỉ UNPAID, tranh E26 chỉ một thắng, giữ snapshot. Trễ sau PAID E59 có audit. Test E23 đồng thời một invoice, E59 sau PAID trước E19 có lý do/audit và giữ tiền, không thêm UI P1. TV2 chạy E23↔E44 và E23↔E22a hai chiều trong FinalLedgerPostgresTests, kiểm snapshot và phần dư sau reload.
- [ ] E26 thu đúng, lệch 1 trả 409. CASH đưa 500 nợ 420 hiện 80, xác nhận bằng chứng trước ghi, PAID nợ 0. UI thu hồi tách khỏi thu. BANK_TRANSFER E26/E42 thiếu ngân hàng/mã 400, normalize theo F0. Hai connection khác booking cùng cặp, chỉ bật tự chặn nếu cả hai route nguyên tử. Nếu không, một người tra sao kê và cả hai nguồn, giữ giao dịch nghi trùng để kiểm tra trước submit, lưu tham chiếu đối soát, không hứa tự chặn. FR-009 kiểm filtered unique GiaoDichThuConfiguration:42, hai service bắt đúng conflict → 409 INVALID_TRANSITION, rollback loser. Kiểm lịch sử null và mixed case, giữ 13A thủ công nếu chưa bảo đảm. Giữ catch BankReceiptIndex hiện có ở DepositService. Bổ sung ở InvoiceService, không bắt nhầm constraint requestId.
- [ ] G2 kiểm workspace và invoice, ghép inline với TV4 trước E, D6–7 smoke lại cả hai, timeout cùng key, reload, hủy dialog không POST. fix: reconcile settlement and transfer evidence. Rollback ngưng ghi và đối soát, không đảo tiền thật hay sửa PAID. Sau SHA B, TV2 báo TV4 mới bật form muộn trên E. B chưa có E thì G2 kiểm riêng workspace và HTTP.

### Ghi chú B3 · bỏ buổi khi đón sớm · 24/12

- [ ] Hóa đơn bỏ dòng `HUY`, tổng khớp TongTamTinh sau early-ready. Kiểm V5: bỏ hai buổi, còn 2.250.000, trả thêm 1.485.000.
- [ ] Tổng giảm xuống dưới số cọc: phần dư vào diện chờ hoàn, không ghi hoàn tự động, theo công thức K = min(T, R − H − G) đã chốt.
- [ ] B không sửa CareService. TV3 giao fixture đơn đã bỏ buổi, TV2 chạy hóa đơn, thu, hoàn trên fixture đó.
- [x] SpaFlowTests vẫn xanh sau khi C1 đổi READY, không phải sửa. TV2 tiếp tục giữ file này.

### G2a · KHÓA tới khi G0 ghép · phép tính tiền kỳ ở · trước G1 · N4 phần tính · cao

- [ ] Một hàm thuần trong PetSpa.Core, đầu vào là giá, số đêm, ca trả có phụ thu hay không, phí chăm sóc và tỷ lệ đã chốt. Trả tiền phòng, phụ thu ca trả, chăm sóc riêng. Không đọc cấu hình hiện hành.
- [ ] 0 đêm: 50% một lần, không cộng phụ thu ca trả. Chăm sóc riêng 50.000 × max(1, số đêm). Cọc 30% trên tổng.
- [ ] Unit test V1–V4 đúng từng đồng: 2.550.000/765.000, 125.000/37.500, 175.000/52.500, 625.000/187.500. V4 theo O1. Đơn cũ không có trường mới cho kết quả như trước.

### G2b · KHÓA tới khi G1 ghép · hóa đơn, hủy, hoàn · N4/N10/N14, chạy lại N7 · cao

**Files:** InvoiceService, BillingSettlementHelper, HandoverService, ExtraChargeService, EmailTemplateRenderer.

- [ ] InvoiceService bỏ từ chối số đêm ≤ 0 riêng cho Hotel cùng ngày. Dòng phòng 0 đêm là 1 × 50% giá đêm, vì ràng buộc yêu cầu số lượng > 0 và thành tiền = số lượng × đơn giá.
- [ ] Phụ thu ca trả và chăm sóc riêng là dòng riêng loại `HOTEL`. Không tạo phụ phí.
- [ ] BillingSettlementHelper dựng lại TongTamTinh từ các phần. Phải cộng đủ hai khoản mới và tiền 0 đêm, nếu không lần tính lại đầu tiên sẽ làm mất tiền.
- [ ] HandoverService và E47 nhận số đêm đã ở bằng 0. Phân biệt bằng `SoDemChot`: đơn gửi trong ngày (0) đã nhận bé vẫn tính 50%, đơn nhiều đêm dừng trước nửa đêm đầu vẫn 0 đ, bé hủy khi chưa đến là 0 đ. Sửa cả `RoomTotal` và nhánh pet đã hủy trong InvoiceService, vì cả hai đang bỏ qua khi số đêm là 0.
- [ ] E47 giữa kỳ (đã chốt 24/12, spec mục 3.5): khi số đêm đã ở ít hơn `SoDemChot`, tiền phòng và chăm sóc riêng tính theo số đêm đã ở, bỏ phụ thu ca trả. Đơn nhiều đêm dừng trước nửa đêm đầu thì cả ba là 0 đ, không gọi nhánh 0 đêm của hàm G2a. Bé hủy khi chưa đến cũng là 0 đ. Test V7: 1.025.000, cọc 307.500, dừng sau 2 đêm còn 600.000, trả thêm 292.500.
- [ ] ExtraChargeService so ngày quá hạn đúng với đơn cùng ngày và ca trả.
- [ ] N10: đơn có chăm sóc riêng, không phụ phí, khách vẫn tự hủy được. Test nằm trong BookingManagementEndpointTests của TV1, xin TV1 giao file trước khi sửa. N14: đơn cũ xem, nhận, lập hóa đơn, trả như trước.
- [ ] Chạy lại N7, V5 và V6 trên build có ca trả và chăm sóc riêng. V6: tổng từ 745.000 còn 125.000, cọc 223.500, dư 98.500 chờ hoàn.

```powershell
dotnet test backend/PetSpa.sln --filter "FullyQualifiedName~PetSpa.Tests.Billing|FullyQualifiedName~HandoverEndpointTests|FullyQualifiedName~FinalLedgerPostgresTests|FullyQualifiedName~SpaFlowTests"
```

## Kiểm chứng và gửi review

Dùng local petspa_test_final_tv2, API 5102, Vue 5173 trên máy riêng hoặc chia lượt. Tự dựng QA qua flow hợp lệ, seed local có guard, TimeProvider và stub media riêng. WebApplicationFactory cho từng endpoint, PostgresWebApplicationFactory với hai context đồng bộ khi tranh chấp, đọc lại sau commit. Không ghi dữ liệu nhạy cảm vào evidence. Lệnh từ root, dòng npm chạy trong frontend.

```text
dotnet test backend/PetSpa.sln --filter "FullyQualifiedName~DepositsRefundsEndpointTests|FullyQualifiedName~RevenueReportEndpointTests|FullyQualifiedName~FinalLedgerPostgresTests|FullyQualifiedName~HandoverEndpointTests|FullyQualifiedName~PetExceptionsEndpointTests|FullyQualifiedName~SpaFlowTests|FullyQualifiedName~InvoicesEndpointTests|FullyQualifiedName~ExtraChargesEndpointTests|FullyQualifiedName~BillingSettlementTests"
npm test -- tests/components/LiveFeeAndInvoice.spec.js tests/components/LiveSpaSettlement.spec.js tests/components/LiveDepositsAndHandoverExceptions.spec.js
npm run build
git diff --check
```


- [ ] DoD từng task gồm RED đúng nguyên nhân, GREEN đúng AC, lỗi 400/403/409 và timeout sau ghi giữ dữ liệu, không nhân đôi, G1/G2 không skip. UI kiểm live 1366×768 và 390×844 cả happy/error. Ghi SHA và bằng chứng trước/sau. Báo TL nếu sai contract, thiếu quyền, race chưa chứng minh, vượt giờ hoặc file chưa bàn giao.
- [ ] Tự đọc toàn diff, AI độc lập phiên khác, so AC/API/rule, security và concurrency, kiểm conflict với integration, xử lý Critical/High/Medium trong scope, gửi peer G3, chờ CI G4. G5–G6 tham gia lại đúng QA của mình trên build chung.
- [ ] Mẫu PR để điền — Scope và task/AC | thay đổi API và nghiệp vụ | dependency SHA | lệnh và số pass/fail/skip | ảnh desktop/mobile hoặc lý do N/A | rollback | giới hạn, deferred và chưa kiểm | reviewer xác nhận quyền, race, dữ liệu và AC.

## Prompt triển khai

> Chỉ bắt đầu khi có cho phép của Tech Lead. Tôi là TV2, triển khai đúng final-handoffs/TV2-billing-checkout.md trong docs/superpowers/plans, đọc AGENTS.md, master, F0 (gồm mục Bổ sung 24/12), spec 24/12 và các mục đã dẫn. Giữ giải pháp tối giản, dùng ponytail nếu có. Dùng codebase-memory, executing-plans, test-driven-development (TDD), systematic-debugging khi có lỗi, verification-before-completion, requesting-code-review và impeccable/design-taste-frontend khi có UI. Đọc mục Trạng thái 25/12 trước, làm B1 → B2 → B3, không làm G2a, G2b khi TV1 chưa mở. Kiểm Git, base từ `43860a4` trở lên và SHA được giao. Không tự bật command chưa ký hoặc coi fixture là Live. Theo checkbox, dừng phần chưa qua gate và báo TL. Không tự đổi contract, đè việc hoặc file người khác, mở rộng scope, migration Neon, chạm demo, né business rule, tự commit/push/merge. Trả evidence SHA theo mẫu PR và yêu cầu review độc lập.
