# TV3 · Care, assignment và Scheduling · Phiên 09

**P0 · feat/final-shifts và feat/final-care** → origin/feat/sprint3-enterprise-readiness. Review kỹ thuật / nghiệp vụ D TV4 UI + TV1 BE / TV4, C TV4 / TV2. Baseline 0682c92d30d529a9c24b17797777d3f7ed2142b3. Mốc này là lịch sử, base hiện tại là integration `64d2024` hoặc SHA mới hơn TV1 đã kiểm. Chỉ dùng SHA server TV1 xác nhận lại, không lấy develop hoặc local 393509c. Ngày 1 chỉ làm phần F0 được giao, kiểm tĩnh và chuẩn bị fixture sau khi TL cho phép. Đợi G4 và SHA F0 xanh trước implementation module.

**HOLD implementation.** Đọc master phần Capacity và Review Focus, dùng giờ và SHA đã được TL xác nhận. Tổng D1–5 của TV3 là 31h gồm 5h review/phối hợp. Không mặc định có đủ thời gian. Proof PostgreSQL nằm trong G1 module trên DB cô lập. Gate chưa đạt thì báo TL, không tự đổi phạm vi hoặc dùng ngày freeze.

**Cập nhật 24/12.** D2 giữ nguyên, giao được ngay. C1 đã đổi: đánh dấu từng buổi, READY, đón sớm bỏ buổi, trả chỗ ca. Mọi câu cũ nói "đủ mọi dịch vụ" hoặc "không đổi giá" hiểu theo C1 bên dưới. Giờ C1 cần xác nhận lại. Căn cứ: [spec 24/12](../../specs/2026-12-24-hotel-spa-booking-amendment-design.md) và mục "Bổ sung 24/12" trong [F0](F0-contract-freeze.md), ưu tiên khi khác bản cũ.

Đọc [design](../../specs/2026-12-20-final-business-completion-design.md) §3 đúng AC bên dưới (finding ID kế thừa từng dòng), §8 và §4 A/C/D/F, D11/17/22/23, audit 04 §2–4, 01 §5. Đọc [F0](F0-contract-freeze.md) theo E tương ứng cho DTO, grant, lỗi và JSON, [matrix](../../../qa/final-regression-test-matrix.md) theo QA, [master](../2026-12-20-final-business-completion-plan.md) phần đường găng. So canonical api-contract §1–5 và scope-and-decisions theo D liên quan trên SHA được giao.

Whitelist dưới đây dùng S = backend/src/PetSpa.Api/Services, K = backend/src/PetSpa.Core, T = backend/tests/PetSpa.Tests, V = frontend/src, U = frontend/tests/components. Nhóm tên trong {} mở rộng thành từng file. Chỉ ghi file liệt kê trong thời gian được giao. Canonical, factory, shared DTO và interface thuộc F0, không sửa ngoài lượt. Test ở dòng T/U là nơi bổ sung assertion hoặc chạy hồi quy theo owner.

### C1 · 15h (số cũ, TL xác nhận lại sau bổ sung 24/12) · ngày 1–4 · AC02/05/06/10/18 · QA03–04/08–12 · cao

S/Care/{CareOperation,CareService,CareTasksService}.cs, backend/src/PetSpa.Api/Controllers/Care/BookingPetsController.cs, K/Interfaces/Care/ICareService.cs (TV1 bàn giao riêng sau F0), mới S/Care/EarlyReadyEvidence.cs dùng chung cho A3. T/Care/{CareActionsEndpointTests,CareLogsEndpointTests,CareTasksEndpointTests,OrderServiceActionsEndpointTests,ReviewsAndPhotoExceptionTests}.cs, mới T/Care/FinalCarePostgresTests.cs. Nhận K/DTOs/Care/BookingPet.cs và controller sau SHA F0, không đổi binding E49.

- [ ] Ngày 1 kiểm tĩnh FD04/09 tổng 1h, chuẩn bị fixture C1/D2 và mẫu audit E49. G1 C1 kiểm FD04 trên schema thật theo **toàn bộ bảng F0**. Round-trip log, audit E52, thứ tự đổi gán kể cả đổi về, thay dòng và serialization. Chứng minh tìm được log hợp lệ mới nhất không dựa text, nếu không thì dừng. Chốt predicate cho A3, giao sau merge C. Dùng fixture media stub, chưa ghi demo. FR-010. Không so ID khác bảng. Kiểm tie timestamp, lịch sử E20/21/61 và E16 với TV2. Không cho override Admin thay KTV ở proof. FR-002 chỉ phát proof sau guard public F0.
- [ ] RED E17 Hotel ngày đầu dù xong Spa. GREEN giữ IN_PROGRESS tới ngày trả, log bình thường không quota. E61 từng phần, E20 do B3. E21 CANCEL chỉ extra, COMPLETE thêm dòng lẻ gốc. E18 xác nhận sớm phải đúng KTV trực, đủ grant, không combo dở, ảnh mới hoặc E52 hợp lệ. Chỉ đánh dấu các dòng trong `maDichVuDaLam` cùng log, liên kết bằng chứng, audit, replay nguyên tử. Buổi và phát sinh chưa bắt đầu không chặn. E52 ApprovePhotoExceptionAsync giữ Admin đúng pet.
- [ ] RED quầy thiếu một grant, sai pet, hai log, stale, khách hoãn, race early-ready. GREEN command riêng khóa lại, kiểm state, invoice, phân công, evidence, so `maDichVuBo` với dòng còn chờ, bỏ buổi, trả chỗ, tính lại tổng, READY một lần. Không E48, không đổi tiền phòng. Rollback upload theo cơ chế media hiện có, không log giả. E18 thành công nhưng command lỗi thì retry command, không upload lại. Nếu khách hoãn trước xác nhận vẫn chăm, sau READY không tự đảo. Test Admin chỉ có một trong hai grant 403. TV3 giữ E16↔E18/early-ready cả hai hướng trong FinalCarePostgresTests, kiểm lại với A trước merge A.
- [ ] E38 thêm ngày, ca, trạng thái từng buổi, trả field F0 theo assignment trước ký media, kiểm KTV cũ 403, mixed grant và public JSON. Gửi TV4 JSON thật. Giữ trackingCode/giaChot theo Q3, tách CareTaskBookingPet khỏi BookingPet và đổi TaskPet/Populate cùng PR. Không phát note ngoài assignment. Giao predicate và policy sau C, controller vẫn thuộc C. feat: verify hotel early readiness. Rollback tắt nhánh sớm, giữ guard thường.
- [ ] FR-004. Trong CareOperation kiểm scope/role/grant trước mọi replay kể cả catch unique. RED đổi gán hoặc mất một grant không được đọc lại snapshot. GREEN giao cho TV2 sau C policy E49 true và audit nội bộ theo F0, không import B. FR-012 E52 chốt 201 mới/200 replay sau TL ký, WAF kiểm body và ID miễn đúng pet. Kiểm E38 không trả note ngoài assignment kể cả mixed/Admin thiếu scope.

### C1 bổ sung 24/12 · N6–N9

**Thêm vào whitelist:** `backend/src/PetSpa.Core/DTOs/Care/CareLogCreate.cs`, DTO request của early-ready, DTO dịch vụ trong BookingPet.cs.

- [ ] CareLogCreate hiện có guard `OnDeserialized` từ chối các field đón sớm. Gỡ guard, thêm `MaDichVuDaLam` và luồng xử lý trong cùng commit. Đổi test `E18_F0Guard_RejectsEarlyProofFieldsWith400ValidationFailedAndNoMutation` thành test hành vi mới, không chỉ xóa.
- [ ] READY hiện đặt HOAN_TAT cho mọi dòng lẻ gốc đang chờ. Đổi: chỉ dòng ở ca hiện tại, dòng chờ ở ca khác 409 nêu tên buổi. Bé chỉ có Spa và mọi dòng cùng một ca giữ hành vi cũ, kể cả bấm trễ.
- [ ] E21 COMPLETE cho dòng lẻ gốc: chỉ khi bé IN_PROGRESS và ca của buổi đã bắt đầu. Không nới quy tắc phát sinh. Combo gốc 409, vẫn dùng E61, vì E21 đánh dấu mọi thành phần cùng lúc.
- [ ] Tách đoạn trả chỗ ca trong E21 CANCEL thành hàm dùng chung cho early-ready. Khóa ca theo ID tăng dần. Tính suất theo cả nhóm dòng bị bỏ của bé: hai dòng cùng ca chỉ trả một suất, còn dòng khác hiệu lực ở ca đó thì không trả suất. Truy vấn `AsNoTracking` hiện tại không thấy thay đổi chưa lưu nên gọi lặp từng dòng sẽ sai. Phút trừ theo từng dòng.
- [ ] Early-ready ghi `HuyAt`, lý do, hủy cả thành phần của combo chưa bắt đầu, giảm tổng theo GiaChot, một email sau commit. Lỗi ở bất kỳ bước nào thì rollback hết.
- [ ] Mọi lệnh E17, E18, E21, E61, early-ready khóa cùng thứ tự để KTV hoàn tất một buổi lúc quầy đang xác nhận thì quầy nhận 409 (N8).
- [ ] Ở ngày trả hoặc sau đó, E18 xác nhận và early-ready vẫn chạy khi còn buổi chưa làm. Bắt buộc ghép cùng thay đổi READY, nếu thiếu thì đơn lỡ buổi bị kẹt. Buổi bị bỏ không tính tiền (O2, PO chốt 24/12).
- [ ] Buổi đã làm nhưng quên đánh dấu, KTV cũ đã hết ca: KTV mới được gán và đang trực, hoặc Admin, đánh dấu qua E21. Dùng luật phân công sẵn có, không thêm quyền.

**Test cũ sẽ đổi:** CareActionsEndpointTests, OrderServiceActionsEndpointTests (TV3), Flows/SpaFlowTests (TV2 duyệt), Flows/Sprint2HotelComboFlowTests (TV1 duyệt). TV3 sửa trong PR C sau khi chủ file đồng ý, không nới assertion để xanh.

### Hỗ trợ B2 · 2h ngày 5 · AC08 · QA12

TV1 A2 sở hữu E14–16, CheckinService và AssignmentEndpointTests. TV3 C duy nhất giữ CareOperation. PR D chỉ xử lý lịch.

- [ ] TV3 dựng fixture QA12 trên build ghép B+C, kiểm audit nợ và replay E49 theo test FinalCarePostgresTests đã chuẩn bị ở C. Bàn giao kết quả cho TV2 trước G2 B. Không đưa assertion phụ thuộc B chưa merge vào PR C, TV2 sở hữu assertion E49 cuối trong PetExceptionsEndpointTests.

### D2 · 9h ngày 1–3 · AC10/19/23/24/26 · QA16–17 · cao

backend/src/PetSpa.Api/Controllers/Scheduling/WorkScheduleController.cs, S/Scheduling/{WorkScheduleService,EmployeeScheduleLock}.cs, V/services/api/scheduleService.js, V/components/schedule/{LiveScheduleWorkspace,AdminRosterMatrix}.vue, T/Scheduling/{WorkScheduleEndpointTests,WorkScheduleConcurrencyTests}.cs, U/{LiveScheduleWorkspace,ScheduleRegistration,ScheduleRosterAndCalendar}.spec.js.

- [ ] G1 D2 xác minh identity trong replay sau delete với F0 FD09. RED B dùng key A, A replay sau rút và sau đăng ký lại. GREEN chỉ nới riêng cancel. Grant hiện hành và owner trước trả snapshot, EmployeeScheduleLock như E29, kiểm state dưới khóa, xóa PENDING + audit + lưu snapshot cùng transaction. Chủ rút được sau đóng, chỉ đăng ký lại kỳ mở. APPROVED self 409, REJECTED giữ lịch sử. Hai thứ tự duyệt/rút một thắng, replay không xóa bản mới. Ngày 1 chuẩn bị fixture, proof trong TDD. Đối chiếu SHIFT_CANCEL + DangKyCa + target và snapshot MaNhanVien sau xóa theo F0. B dùng key A sau delete 403, unknown 404, mất quyền 403, payload đổi 409. Lỗi sau delete trước audit phải rollback. E28/29/54/55 không đổi. D giao SHA cuối ngày 3, C review và giao mục tiêu ngày 4.
- [ ] Browser staff E27 14 ngày bỏ maNhanVien, E28 gồm biên, E29 từng ca, E55 không bỏ pet hay thiếu phút. Giữ guard bảo thủ khi giữ Hotel. SYSTEM_CONFIG dùng E34d theo khoảng ghép ngày+maCa, thiếu nguồn ghi chưa đủ dữ liệu, không kết luận từ số đăng ký. Kiểm ca mai thiếu người và holiday vẫn trực. fix: authorize self withdrawal and roster warnings. Rollback lịch tuần chỉ đọc.

## Kiểm chứng và gửi review

Dùng local petspa_test_final_tv3, API 5103, Vue 5173. Tự dựng QA qua flow hợp lệ, seed local có guard, TimeProvider và stub media riêng. WebApplicationFactory cho từng endpoint, PostgresWebApplicationFactory với hai context đồng bộ khi tranh chấp, đọc lại sau commit. Không ghi dữ liệu nhạy cảm vào evidence. Lệnh từ root, dòng npm chạy trong frontend.

```text
dotnet test backend/PetSpa.sln --filter "FullyQualifiedName~ReviewsAndPhotoExceptionTests|FullyQualifiedName~WorkScheduleEndpointTests|FullyQualifiedName~WorkScheduleConcurrencyTests|FullyQualifiedName~CareActionsEndpointTests|FullyQualifiedName~CareLogsEndpointTests|FullyQualifiedName~CareTasksEndpointTests|FullyQualifiedName~OrderServiceActionsEndpointTests|FullyQualifiedName~FinalCarePostgresTests"
npm test -- tests/components/LiveScheduleWorkspace.spec.js tests/components/ScheduleRegistration.spec.js tests/components/ScheduleRosterAndCalendar.spec.js
npm run build
git diff --check
```

- [ ] DoD từng task gồm RED đúng nguyên nhân, GREEN đúng AC, lỗi 400/403/409 và timeout sau ghi giữ dữ liệu, không nhân đôi, G1/G2 không skip. UI kiểm live 1366×768 và 390×844 cả happy/error. Ghi SHA và bằng chứng trước/sau. Báo TL nếu sai contract, thiếu quyền, race chưa chứng minh, vượt giờ hoặc file chưa bàn giao.
- [ ] Tự đọc toàn diff, AI độc lập phiên khác, so AC/API/rule, security và concurrency, kiểm conflict với integration, xử lý Critical/High/Medium trong scope, gửi peer G3, chờ CI G4. G5–G6 tham gia lại đúng QA của mình trên build chung.
- [ ] Mẫu PR để điền — Scope và task/AC | thay đổi API và nghiệp vụ | dependency SHA | lệnh và số pass/fail/skip | ảnh desktop/mobile hoặc lý do N/A | rollback | giới hạn, deferred và chưa kiểm | reviewer xác nhận quyền, race, dữ liệu và AC.

## Prompt triển khai

> Chỉ bắt đầu khi có cho phép của Tech Lead. Tôi là TV3, triển khai đúng final-handoffs/TV3-care-scheduling.md trong docs/superpowers/plans, đọc AGENTS.md, master, F0 (gồm mục Bổ sung 24/12), spec 24/12 và các mục đã dẫn. Giữ giải pháp tối giản, dùng ponytail nếu có. Dùng codebase-memory, executing-plans, test-driven-development (TDD), systematic-debugging khi có lỗi, verification-before-completion, requesting-code-review và impeccable/design-taste-frontend khi có UI. Kiểm Git, bản tài liệu phiên 09, lịch đã duyệt và SHA được giao. Không tự bật command chưa ký hoặc coi fixture là Live. Theo checkbox, dừng phần chưa qua gate và báo TL. Không tự đổi contract, đè việc hoặc file người khác, mở rộng scope, migration Neon, chạm demo, né business rule, tự commit/push/merge. Trả evidence SHA theo mẫu PR và yêu cầu review độc lập.
