# Final Business Completion Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Hoàn tất P0 từ nhận pet tới đối soát và đánh giá trong 14 ngày, giữ hai ngày cuối freeze.

**Architecture:** Controller → service hiện có → EF Core. Vue gọi service và adapter theo capability. Một transaction cho mỗi command nghiệp vụ, kiểm lại quyền trước replay.

**Tech Stack:** .NET 10, xUnit, PostgreSQL, Vue 3, PrimeVue 4, Vitest.

**Spec:** [Design §2–8](../specs/2026-12-20-final-business-completion-design.md) · [Bổ sung 24/12](../specs/2026-12-24-hotel-spa-booking-amendment-design.md) (ưu tiên khi hai spec khác nhau) · [F0](final-handoffs/F0-contract-freeze.md) · [Regression](../../qa/final-regression-test-matrix.md)

## Global Constraints

**Phiên 09 · Corrective Planning v2.** TL duyệt Q1–Q4 theo [review v2](../reviews/2026-12-20-final-business-completion/07-implementation-readiness-review-v2.md) và triage. HOLD implementation của phiên này đã được thay bằng trạng thái 25/12 bên dưới. Bảy tài liệu là một bộ. Checkbox dành cho phiên triển khai được phép. Không tự mở branch, commit, push, migration, sửa auth/CI, chạm demo hay đổi design/canonical trong phiên planning.

**Cập nhật 25/12.** Base để tách nhánh là integration `43860a4` hoặc SHA mới hơn đã kiểm lại.

|Module|Người làm|Trạng thái|
|---|---|---|
|F0|TV1|Đã ghép, `49e5bc0`|
|C1|TV3|Đã ghép, [PR 99](https://github.com/kdr1416/SE310-spa-pet-and-hotel/pull/99)|
|D2|TV3|Đã ghép, [PR 98](https://github.com/kdr1416/SE310-spa-pet-and-hotel/pull/98)|
|A1–A3|TV1|Đã ghép, [PR 97](https://github.com/kdr1416/SE310-spa-pet-and-hotel/pull/97)|
|B1–B3|TV2|**Làm ngay**, không còn phải đợi ai|
|E1, E2|TV4|**Làm được với API của A, C, D** sau khi TL chốt giờ. Phần tiền đợi B. Ghép cuối|
|G0|TV1|Khóa tới khi B ghép, cần TV2 và TV3 duyệt|
|G2a → G1 → G2b → G3|TV2, TV1, TV2, TV4|Khóa, mở lần lượt sau G0|

Thứ tự ghép còn lại: B → G0 → G2a → G1 → G2b → G3 → E. Chi tiết việc còn thiếu nằm ở mục "Trạng thái 25/12" trong handoff [TV2](final-handoffs/TV2-billing-checkout.md) và [TV4](final-handoffs/TV4-operations-frontend.md). C đã ghép mà E chưa ghép, nên đơn Hotel có Spa ở nhiều ca chưa bấm READY được từ giao diện: không đưa integration lên demo trước khi có E.

**Cập nhật 24/12.** Các gạch dưới về root develop và "trước khi mở F0" là lịch sử, nhưng vẫn kiểm git status, worktree, PR mở và SHA trước mỗi lần tách nhánh. Bộ tài liệu gồm thêm spec 24/12 và [checklist TV3](../../qa/tv3-pre-push-checklist.md). Module mới G nhận phần đặt lịch theo spec 24/12.

O1–O4 và X1–X8 đã chốt ngày 24/12. G0–G3 chỉ còn đợi B ghép xong và TL xếp ngày riêng.

- Root develop 035de7d (+2/−17 với origin/develop), 34 worktree kể cả root, nhánh integration local đang dùng trong .claude/worktrees/sprint3-enterprise ở 393509c. Không dùng cả hai làm base. Git status có tài liệu untracked, kể cả sáu đầu vào. Bàn giao bản đọc cùng phiên bản ngoài checkout nếu chưa được phép đưa vào Git.
- **FR-V2-003 · Preflight 20/12/2026, khoảng 23h32 VN.** Sau lỗi HTTPS 443 và REST timeout, curl đọc GitHub REST kdr1416/SE310-spa-pet-and-hotel thành công. Branch detail và branches?per_page=100 cùng trả feat/sprint3-enterprise-readiness = 0682c92d30d529a9c24b17797777d3f7ed2142b3 (#93). git ls-remote --heads xác nhận lại cùng SHA và 74 heads. pulls?state=open&per_page=100 trả 0 PR, không trùng sáu tên dưới đây trên remote hay refs local/cache. HEAD server trùng origin/feat/sprint3-enterprise-readiness và baseline, diff rỗng. Nhánh local chậm 175 commit. Kết quả chỉ đúng tại thời điểm đọc. Phát cùng phiên bản master, F0, TV1–4, matrix, design, review và audit tham chiếu vì có file untracked.
- [ ] Ngay trước khi mở F0, TV1 kiểm lại git status -sb, worktree list, refs local, heads và PR mở toàn repo qua GitHub REST hoặc CLI, phân trang tới hết. Ghi SHA, PR đụng file và owner. Nếu khác baseline, cần có object để so git diff --name-status 0682c92 <SHA> và đọc hunk, điều chỉnh whitelist rồi bàn giao SHA đã duyệt. Thiếu dữ liệu, tên trùng hoặc conflict chưa xử lý thì HOLD. Không dùng cache thay xác nhận server.
- [ ] Chốt lịch trực, reviewer, giờ rảnh từng người, môi trường test tách biệt, slot demo hợp lệ và quyền media. Duyệt F0 về nghiệp vụ và kỹ thuật trước khi sửa canonical. Chỉ TV1 cập nhật docs/design/api-contract.md và docs/requirements/scope-and-decisions.md khi được duyệt. Báo drift Sprint 3 thay vì âm thầm chọn rule.
- [ ] F0 ghi delta E47 (guard cũ chưa nhận sớm → 1B), E49 (2B), E13, E17, Q3 Wave 2 → 18A trên UI KTV, E12 hoàn STAFF_REJECTED, QA14 và shift cancel theo design. Các đề xuất audit về tự giảm đêm, hoàn khi tự đón, nới ca Admin, nộp lại REJECTED và redesign không còn áp dụng.

## Capacity và Review Focus · Q1 · FR-V2-002

**Ngân sách mục tiêu, chưa phải velocity.** 25A giữ 5+7+2, D1–5 mỗi TV tối đa 6,5 giờ tập trung/ngày. 4 × 32,5h = 130h, phân 126h, dư 4h. So với 144h phiên 08, chuyển 9h smoke liên module sang D6–7. Mục tiêu giảm ròng 9h còn lại dựa trên dùng chung fixture proof/TDD, tái dùng guard, serializer và giảm đồng bộ branch. Không xóa assertion hay tính AI thành nhân lực. Chưa có số đo chứng minh tiết kiệm đủ 9h.

Đơn vị giờ. R gồm tự kiểm, AI review độc lập, peer, sửa sớm, xử lý CI và conflict. Thời gian chờ SHA/CI tính theo lịch riêng. B2 ở TV3 là 2h hỗ trợ test E49, không đồng sở hữu B. E1 gồm 1h chuẩn bị mẫu JSON cho TV1. D1 trong lịch là ngày đầu, task D1 cũ đã nhập A2.

|Handoff|Ngày 1|Ngày 2|Ngày 3|Ngày 4|Ngày 5|Tổng / 32,5h|
|---|---|---|---|---|---|---|
|[TV1 Tuấn](final-handoffs/TV1-hotel-integration.md)|F0 6, R 0.5|A1 6, A2 0.5|A1 1, A2 4, R 1.5|A2 3.5, A3 2, R 1|A3 4, R 2|32|
|[TV2](final-handoffs/TV2-billing-checkout.md)|B1 2, B2 2, B3 1, R 1.5|B1 6, B3 0.5|B1 1, B2 4, B3 1, R 0.5|B3 5, R 1.5|B2 2, B3 2.5, R 1.5|32|
|[TV3](final-handoffs/TV3-care-scheduling.md)|C1 3, D2 2, R 1.5|D2 5, C1 1.5|D2 2, C1 4, R 0.5|C1 6.5|B2 2, R 3|31|
|[TV4](final-handoffs/TV4-operations-frontend.md)|E1 5, E2 1, R 0.5|E1 5, E2 1.5|E1 2, E2 3, R 1.5|E1 1, E2 4, R 1.5|E1 2, E2 1.5, R 1.5|31|

- [ ] Trước mở PR F0 cần preflight còn hiệu lực, TL xác nhận từng người có đủ giờ, lịch peer, DB local và cửa sổ Live, ký delta F0 và cho phép triển khai. Q1 duyệt ngân sách chưa thay xác nhận có mặt. Dư theo người 0,5/0,5/1,5/1,5h. Mất một ngày 6,5h còn 123,5h, thiếu ít nhất 2,5h tổng. Nếu chỉ có 5h/ngày thiếu 26h, thêm D6 vẫn thiếu 6h và phá lịch G6. Khi đó trình PO giãn hạn hoặc tách nguyên luồng sau khi ước lượng lại.
- [ ] Cuối ngày 1, 3 và trước bàn giao ngày 5 so giờ còn lại theo từng người, SHA thực có và lịch review. Nếu thiếu, TL giữ HOLD phần phụ thuộc. Tái dùng E16, index, fixture, bỏ tách form và mọi P1 trước. Nếu vẫn thiếu, trình PO lịch khác hoặc cắt nguyên luồng có khóa thao tác và tính lại toàn bộ. Không tự giảm scope hay dùng ngày freeze. Không coi proof thất bại là giờ tiết kiệm.
- [ ] D6–12 mỗi TV 35h ở mức 5h/ngày. Dự toán 93/140h gồm 14h ghép, 28h G5, 18h G6, 24h corrective/RC và 9h smoke bổ sung. TV1 22h, TV2 25h, TV3 20h, TV4 26h. TV2 thêm 2h D6 + 1h D7, TV4 thêm 3h mỗi ngày D6–7. G2 module vẫn bắt buộc trước merge. Không chuyển test chặn đặt/nhận sang sau khi ghi demo. 47h dư theo tổng không bù được thời gian hai đêm.

**Giờ sau bổ sung 24/12.** Bảng trên chưa tính việc thêm ở C1, E1, E2 và module G. C1 đã xong. TL cùng TV4 xác nhận lại giờ E1, E2 trước khi bắt đầu. Nếu vượt 32,5h thì dời việc, không cắt test. G không nằm trong 126h và cần ngày riêng (O3). Không lấy 47h đệm của ngày 6–12 cho G.

P0 theo §3 và §8 gồm cả giữ lịch sử REJECTED, privacy và fallback ngân hàng. P1 ngoài lịch cam kết. P2 AC07/21/22/27/28 và reset file để ngoài sprint. Deferred gồm đăng ký lại AC26, global search, đổi URL, dashboard mới, bulk, phòng vật lý, bank automation, Playwright mới, prepare-qa, TEMPLATE và fixture framework. O-021 giữ lịch sử invoice P0, xem trước giấy tiêm W2-E2 Deferred, reset file W2-E3 P2.

## Đường găng và quyền ghi

**Q2 · FR-V2-007. F0 → D → C → A → B → G → E.** D, C, A phát triển song song nhưng ghép theo thứ tự này. Phần E không đụng đặt lịch hay đón sớm làm trước G được. G chỉ tách nhánh sau khi A, B, C đã ghép, trong đó G0 → G2a (phép tính tiền) → G1 → G2b → G3. Các PR cùng base integration, không stack nhánh. Các module phát triển song song sau SHA F0 xanh. D chỉ Scheduling. A1/A2 và GET độc lập. C cung cấp duy nhất predicate proof cho A3 và policy/audit cho B2. Khi A3 gọi predicate phải ghép C trước A. B làm nội bộ trước, chờ A để kiểm E12↔42, C để kiểm E49 và E20↔proof. E dùng fixture trước, ghép Live sau đủ producer. Không import symbol chưa merge, không tự viết predicate thứ hai.

|PR · branch feat/|Kỹ thuật / nghiệp vụ|Gate và thời điểm|
|---|---|---|
|F0 final-contract|TV3 kỹ thuật, TV2 nghiệp vụ trừ phần mình viết do TV1 duyệt|D1 guard public, DTO an toàn, E49 tương thích, E26, không bật hành vi mới|
|D final-shifts|TV4 UI + TV1 BE / TV4|D3 chỉ lịch, không giữ CheckinService hay CareOperation|
|A final-hotel|TV2 / TV4|D4 review sớm, D5 sau predicate C, E14–16 cùng TV1|
|C final-care|TV4 / TV2|D4 mục tiêu giao predicate và audit sau G2–4|
|B final-settlement|TV1 BE + TV4 UI / TV1|D5 sau A và C, nhận fixture E49 từ TV3|
|E final-operations|TV3 / TV1|D5 sau A B C D, Live trước merge|
|G0 `schema/amend-hotel-day-stay`|TV2 + TV3 duyệt|Sau A, B, C. O1–O4, X1–X8 đã chốt 24/12. Chỉ thêm cột null|
|G1 final-booking-flow|TV2 / TV4|Sau G0. Đặt lịch, công suất, hai GET mới|
|G2a final-stay-pricing-core|TV1 / TV3|Sau G0, trước G1. Chỉ một hàm thuần và unit test, chưa đổi hành vi|
|G2b final-stay-billing|TV1 / TV3|Sau G1. E47 giữa kỳ tính theo spec 24/12 mục 3.5. Không đưa G1 lên demo khi G2b chưa ghép, vì hóa đơn đơn 0 đêm sẽ bị từ chối|
|G3 final-booking-ui|TV3 / TV1|Sau G1 và G2. Form 3 bước, xếp buổi, lịch phòng|

|File hoặc interface (đường dẫn chi tiết trong handoff)|Writer → consumer, khóa bàn giao|
|---|---|
|Canonical, DTO, interface, factory|TV1 giữ PR F0. TV2 góp lát cắt E49 đồng bộ controller, IHandoverService và HandoverService, TV4 góp E26 và test. Sau SHA xanh TV3 C sửa ICareService cùng implementation. Không sửa factory nếu đủ.|
|BookingManagementService, BookingProjection, TrackingService, GET, calculators|TV1 F0 lọc proof khỏi public trước C, A1 E09/E12 guard phí, A3 projection nội bộ sau C. TV2 cấp vector ledger trước F0, không sửa file A. Test Issue17EndpointTests và BookingManagementEndpointTests.|
|CheckinService, AssignmentEndpointTests|TV1 A2 duy nhất cho E14–16, gồm ReassignAsync. TV3 cung cấp fixture race qua HTTP, giữ chữ ký HasCurrentShiftAsync.|
|CareOperation, CareService, CareTasksService|TV3 C duy nhất, E52 và predicate chung. BookingPetsController TV2 F0 binding E49 → TV3 C cho route mới. TV2 B2 chỉ dùng hook replay/audit sau SHA C. TV3 giao vector E49 và test audit trên build ghép QA12, TV2 giữ FinalLedgerPostgresTests.|
|ExtraChargeService E20 và E22|TV2 B3 duy nhất, TV3 C1 chỉ kiểm chứng qua HTTP, TV4 E1 nối xác nhận.|
|DepositService, DepositAccounting, BillingSettlementHelper, InvoiceService, HandoverService|TV1 F0 chỉ điều kiện cọc muộn chưa bật trong DepositAccounting → TV2 B → TV4. E19/47/48/49 cùng writer và khóa.|
|router/index.js, layouts/AppLayout.vue, utils/permissions.js, utils/formatters.js, services/api/{sprint1Adapter,sprint2Adapter,phase2Adapter,bookingService,staffService,adapterHelpers}.js|TV4 E → B/D giữ chữ ký cũ. TV2 financeService.js, TV3 scheduleService.js tự dùng HTTP hiện có nếu cần field mới, không phụ thuộc E.|
|LiveBookingWorkspace, LiveSpaBookingDetail, LiveSpaBookingForm, Care và overview|TV4 giữ shell và inline E42 trong E1, không tách LiveDepositReceipt. TV2 B giữ finance workspace E42, LiveSpaInvoice E26/E19, LiveBookingFeesPanel, duyệt expected tiền. F0 TV4 chỉ thêm passthrough E26 và unit test sau TL duyệt. E42 đã truyền đủ ở sprint2Adapter. Hai UI thu cọc phải cùng xanh trước phát hành.|
|Test chung|TV1 giữ Infrastructure, Flows/Sprint2HotelComboFlowTests và CareTestSupport, TV2 giữ Flows/SpaFlowTests, test riêng theo handoff. Thay đổi ngoài danh sách phải giao lại một writer và SHA trước sửa.|
|AvailabilityService, BookingCreateService, HotelCapacityCalculator, SpaCapacityCalculator, CapacityAdminService, entity, configuration, migration|TV1: A1 nếu handoff ghi, sau đó G0/G1. Không ai khác sửa.|
|Phép tính tiền kỳ ở dùng chung (file mới, hàm thuần)|TV2 viết ở G2a, TV1 gọi từ G1, TV2 gọi từ G2b. Một công thức duy nhất cho báo giá, tạo đơn, hóa đơn, hủy. Check-in giữ số đã chốt, không tính lại.|
|CheckinService, BookingManagementService, BookingProjection, TrackingService ở module G|TV1, sau khi A ghép.|
|InvoiceService, BillingSettlementHelper, HandoverService, ExtraChargeService ở module G|TV2, sau khi B ghép.|
|Đoạn trả chỗ ca Spa dùng chung cho E21 và early-ready|TV3 C, nằm trong CareService.|
|LiveSpaBookingForm, utils/pricing.js, utils/dates.js, HotelCheckoutPicker, màn lịch phòng|TV4 G3, sau khi E1/E2 không còn sửa form.|

- [ ] Ngày 1 chỉ foundation, baseline và chuẩn bị fixture. TV2/3 mỗi người 1h kiểm tĩnh FD05/07 và FD04/09 song song trong B1/C1. TV2 góp E49 2h trong B2, TV4 góp E26 và mẫu JSON trong E1. TV1 làm phần độc lập đồng thời, gom patch và review sớm, chừa thời gian CI, không chờ 11h proof cũ. Trước G4 F0 không viết logic module. Nếu chưa xanh cuối D1, đánh giá lại lịch, không nén review. Các giờ task còn lại ngày 1 chỉ cho fixture, baseline, chuẩn bị test và review, không bật command.
- [ ] Ngày 2–3 G1 bắt đầu bằng PostgreSQL theo bảng F0. D giao ngày 3. Ngày 4 review C/A/B theo diff. D5 nhận SHA theo thứ tự trên, chạy lại test phụ thuộc tại mỗi lần ghép. R TV2 gồm 1,5h F0, 0,5h đọc sớm, 1,5h review A/C, 1,5h sửa B. D5 có nhiều gate nối tiếp, không cam kết CI xong theo giờ. Cuối D5 TV1 chốt build, smoke và người trực. Nếu trễ, giữ HOLD D6 tới khi đủ điều kiện, không giả định có 24h đệm.
- [ ] Q4 · FR-V2-006. Theo sáu hành trình G6 ở matrix. D5 TV1 xác nhận lịch, giấy, phòng, ca và grant cùng TV3, hạn cọc với TV2, media private với TV4. D6 chỉ đặt sau smoke đặt/cọc/giữ suất thành công trên build được phép. D7 kiểm E15/Care trước nhận. Nếu lỡ, hạn đặt D7 cho D8–10, quá hạn báo dời RC.
- [ ] D8 đổi KTV, kiểm log/quyền qua đêm và extra. D9 READY đúng ngày, thu, giao, đánh giá và đối soát. D8–10 G5 đủ QA và B, chạy thêm nhánh hủy trên đơn độc lập. Ghi SHA mỗi chặng, thay đổi rule giữa kỳ phải diễn tập lại nhánh bị ảnh hưởng. Không chỉnh giờ hệ thống.
- [ ] TV1 giữ manifest G6. D9 quyết định đơn gối đầu D10–12 theo matrix, chỉ khi cần và đủ điều kiện. Cuối D10 khóa evidence chính. D11 phân tích ảnh hưởng, chạy lại từ chặng đầu bị mất hiệu lực. D12 chỉ ký RC sau checkout dự phòng nếu dùng, G5 và xác nhận G6 hợp lệ. Không đủ hai đêm mới thì dời RC. D13–14 freeze.
- [ ] Rollback theo consumer trước producer E → G3 → G2b → G1 → G2a → B → A → C → D → F0 khi an toàn. Cột null của G0 giữ lại, không chạy migration xuống khi đã có đơn dùng ca trả, giữ guard và audit. Không revert dữ liệu, đối soát thủ công nếu có giao dịch. Còn lỗi tiền/quyền/mất pet, blocker demo, trạng thái kẹt, Critical/High hoặc P0 thiếu bằng chứng đều NO-GO.

## Review và bàn giao

SLA phản hồi 4 giờ làm việc theo Sprint 3. TV2 duyệt nghiệp vụ F0 trong R, TV3 review kỹ thuật, TV4 không tự duyệt adapter. Một lượt review chính, gom sửa một lượt và kiểm lại diff cùng ca liên quan. Chưa sạch thì chặn merge và báo TV1. Review độc lập theo correctness, kiến trúc, security, performance và tests. G1–G6 theo matrix. G4 bắt buộc CI pull_request vào integration, không coi push vào branch là CI. Ghi SHA, môi trường, actor theo grant, fixture, oracle trước/sau, pass/fail/skip và ảnh đã che. Chỉ reuse nếu SHA phần liên quan và dependency không đổi. TV1 quyết định GO sau peer sign-off.

FD-01/02 → capacity và writer, FD-03 → F0, FD-04 → C1, FD-05/07 → B1/B3, FD-06 → QA14a–f, FD-08 → A3/C1/E2, FD-09 → D2, FD-10 → E1. Mỗi task kế thừa gates và checklist của handoff, mỗi AC truy ngược finding qua §3 design và matrix.

### Review Focus và truy vết phiên 08

|Finding|Chủ trì · mốc|Điều kiện kiểm|
|---|---|---|
|FR-001|TV1 A1 + TV2 B2/B3|QA01 phí 20 chặn E09/12/47, E22c rồi mới hủy|
|FR-002, FR-003|TV1 F0, TV3 C1, TV4 E2|Public trước C và mixed AppLayout, Q mục Kiểm quyền|
|FR-004, FR-005|TV3 C1/D2 → TV2 B2|Mất role khi replay, tombstone sau delete, audit nợ|
|FR-006, FR-007|TV1 trước D1 và D6–12|Giờ từng người, manifest và cutoff G6|
|FR-008|TV2 trước G1|Q QA05/06/14 và B18/20 dựng được|
|FR-009, FR-010|TV2/3 kiểm tĩnh F0, proof G1|Index, mã 409 và proof timebox có điều kiện dừng|
|FR-011, FR-012|TV4 F0/E1, TV3 C1, TV2 B1|Unit bank, busy, E52 first/replay và E45 JSON|
|FR-013|TV2 handoff|Khối lệnh đóng trước DoD|

### Truy vết review v2 · phiên 09

|Finding|Owner và tiêu chí đóng khi triển khai|
|---|---|
|FR-V2-001|TV2 B1 và TV4 E1, QA14d E42/E43 cả hai màn|
|FR-V2-002|TV1 kiểm giờ từng người và lịch CI D1/D3/D5|
|FR-V2-003|TV1 xác minh lại SHA, PR, trùng tên trước tách nhánh|
|FR-V2-004|TV1 F0/A3, TV3 C1 test DTO riêng E10b/E38, bảo vệ E05 và public|
|FR-V2-005|TV4 baseline Live, inline từng pet và HotelStayList|
|FR-V2-006|TV1 ký G6-01–06 và cutoff từng chặng|
|FR-V2-007|TV1 A2, TV2 E49 F0, TV3 C1 bàn giao predicate và audit|
|FR-V2-008|TV1–3 G1 fixture, biên, grant và race theo matrix|
|FR-V2-009|TV1 chốt phân trang, 409, Q3 UI và note mới|
|FR-V2-010|TV1 đối chiếu AC05/10/19/26, CoreEnvelopeTests và writer|
|FR-V2-011|Mọi TV dùng nguyên tắc tối giản dù thiếu skill, mẫu serializer theo SHA, W2-E2 hoãn|

### Truy vết bổ sung 24/12

|Mã trong spec 24/12 §7|Owner|Module|
|---|---|---|
|N1, N2, N3, N5, N12|TV1|G1|
|N4, N10, N14|TV2|G2a, G2b|
|N6, N7, N8, N9|TV3|C1. TV2 chạy lại N7 trong G2b khi có tiền ca trả và chăm sóc riêng|
|N11|TV4|G3|
|N13|TV4 màn hình, TV1 API|G1 + G3|

**PO đã chốt ngày 24/12:**

|Mã|Quyết định|Module áp dụng|
|---|---|---|
|O1 phụ thu trả ca từ 12:00|Bật, 50% giá đêm, không áp cho 0 đêm|G2a, G3|
|O2 tiệm lỡ buổi, bé vẫn ở tới ngày trả|Quầy bỏ buổi kèm lý do qua `early-ready`, không tính tiền|C1, G2b|
|O3 thời điểm làm G|Sau A, B, C, thêm ngày riêng|G0–G3|
|O4 trang khách và quầy|Dùng chung một form, TV4 phụ trách|G3|

Các dòng trên giao trách nhiệm, chưa xác nhận test pass. TL phê duyệt Q1–Q4 không tự mở quyền ghi canonical hoặc triển khai.
