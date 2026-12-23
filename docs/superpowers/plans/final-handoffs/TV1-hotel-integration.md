# TV1 · Tuấn · Foundation, Hotel và integration · Phiên 09

**P0 · feat/final-contract rồi feat/final-hotel** → origin/feat/sprint3-enterprise-readiness. Review kỹ thuật / nghiệp vụ F0 TV3 / TV2, A TV2 / TV4. Baseline 0682c92d30d529a9c24b17797777d3f7ed2142b3. Mốc này là lịch sử, base hiện tại là integration `64d2024` hoặc SHA mới hơn TV1 đã kiểm. Chỉ dùng SHA server TV1 xác nhận lại, không lấy develop hoặc local 393509c. Ngày 1 chỉ làm phần F0 được giao, kiểm tĩnh và chuẩn bị fixture sau khi TL cho phép. Đợi G4 và SHA F0 xanh trước implementation module.

**HOLD implementation.** Đọc master phần Capacity và Review Focus, dùng giờ và SHA đã được TL xác nhận. Tổng D1–5 của TV1 là 32h gồm 5h review/phối hợp. Không mặc định có đủ thời gian. Proof PostgreSQL nằm trong G1 module trên DB cô lập. Gate chưa đạt thì báo TL, không tự đổi phạm vi hoặc dùng ngày freeze.

**Cập nhật 24/12.** A1, A2, A3 giữ nguyên phạm vi. F0 đã xong. Nhận thêm G0 và G1 ở cuối phần việc. Căn cứ: [spec 24/12](../../specs/2026-12-24-hotel-spa-booking-amendment-design.md) và mục "Bổ sung 24/12" trong [F0](F0-contract-freeze.md), ưu tiên khi khác bản cũ.

Đọc [design](../../specs/2026-12-20-final-business-completion-design.md) §3 đúng AC bên dưới (finding ID kế thừa từng dòng), §8 và §4 A/F, D05/07/11/15/17 và audit 01 §4–6. Đọc [F0](F0-contract-freeze.md) theo E tương ứng cho DTO, grant, lỗi và JSON, [matrix](../../../qa/final-regression-test-matrix.md) theo QA, [master](../2026-12-20-final-business-completion-plan.md) phần đường găng. So canonical api-contract §1–5 và scope-and-decisions theo D liên quan trên SHA được giao.

Whitelist dưới đây dùng S = backend/src/PetSpa.Api/Services, K = backend/src/PetSpa.Core, T = backend/tests/PetSpa.Tests, V = frontend/src, U = frontend/tests/components. Nhóm tên trong {} mở rộng thành từng file. Chỉ ghi file liệt kê trong thời gian được giao. Canonical, factory, shared DTO và interface thuộc F0, không sửa ngoài lượt. Test ở dòng T/U là nơi bổ sung assertion hoặc chạy hồi quy theo owner.

### F0 · 6h ngày 1 · AC01–06,08–10,12–20,23–24,26 · 24A/25A · cao

- [ ] Khóa baseline, quyền ghi và JSON theo checklist F0, đối chiếu FD04/05/09 với TV2/3. RED bằng test serializer cho shape nội bộ tách riêng và test public không lộ. GREEN với DTO tương thích, không bật route. Duyệt diff docs/design/api-contract.md, docs/requirements/scope-and-decisions.md trước ghi. K/DTOs/{Care/BookingPet,Care/CareLogCreate,Care/Checkin,Booking/BookingManagement,Booking/BookingResponse,Billing/InvoiceDto}.cs, T/Booking/BookingManagementEndpointTests.cs, T/CoreEnvelopeTests.cs. Không sửa factory nếu đủ.
- [ ] FR-002, D22. TV1 giữ S/Booking/BookingProjection.cs và T/{Foundation/SharedDtoContractTests,Booking/Issue17EndpointTests}.cs. Lọc cả log CARE_EARLY_PROOF trước ký URL E08, giữ log thường. RED E08 pair hợp lệ với cả hai log và ảnh, E04/09 success không có field nội bộ kể cả null. GREEN guard trước C, không đưa cờ mặc định vào OrderService chung. So cả E05 và E11–13. Giữ guard khi rollback.
- [ ] FR-V2-004/009. Trong K/DTOs/Booking/BookingResponse.cs và K/DTOs/Care/BookingPet.cs khai báo InternalBookingDetailResponse, InternalBookingPet, InternalOrderService theo F0. Không sửa E05 FromBooking. Sau F0 giao file Care cho TV3. TV1 giữ S/Billing/DepositAccounting.cs trong F0 chỉ để định nghĩa điều kiện tiền muộn chưa kích hoạt. TV2 review vector AC12/13, nhận lại file B1. Test trạng thái qua T/Foundation/BillingSettlementTests.cs rồi giao B3. TV2 góp lát cắt E49, TV1 duyệt tương thích cả replay false.
- [ ] Nhận patch adapter E26 và unit test của TV4, TV2 duyệt nghiệp vụ trong cùng PR, kiểm client cũ. DTO mới chỉ cho nội bộ, tránh default false khi chưa có projection. Dùng request riêng ReturnCancelledRequest trong Care/Handover.cs, không đổi BookingCommand chung. Bàn giao F0 cho tất cả, duyệt G4 bằng dotnet restore backend/PetSpa.sln, dotnet build backend/PetSpa.sln --no-restore, dotnet test backend/PetSpa.sln --no-build và npm ci, npm run test, npm run build trong frontend. Ghi lịch G5–G6 ở master. Gợi ý docs: freeze final business interfaces. Rollback giữ bản canonical trước và chặn consumer nếu chưa merge.

### A1 · 7h ngày 2–3 · AC01/10/12/14 · QA01/08/11/13–15 · cao

S/Booking/BookingManagementService.cs, S/{HotelCapacityCalculator,SpaCapacityCalculator}.cs, T/{Booking/BookingManagementEndpointTests,Foundation/CapacityTests}.cs, mới T/Booking/FinalBookingPostgresTests.cs. Thêm S/Booking/TrackingService.cs và T/Booking/Issue17EndpointTests.cs.

- [ ] RED E12 CancelAsync theo vector B1 giao D1, STAFF_REJECTED sát 15 phút 0/200/300 nghìn. GREEN khóa booking, kiểm phí còn hiệu lực, hoàn hết phần thực nhận chưa dành, không lệnh 0. Replay trước guard state, giữ cutoff khách 2h và no-show. TV2 giữ race E12↔E42 tại B1 trước merge B, TV1 so oracle sau SHA A.
- [ ] FR-001, M2-05. QA01 phải CONFIRMED, chưa nhận, còn ít nhất 2h và có phí 20 qua E22a. RED E09 public pair và E12 trên hai đơn độc lập. GREEN kiểm phí còn hiệu lực dưới booking lock trước nhả slot/hoàn. 409 không đổi state, phí, cọc, outbox hay suất. E22c có lý do rồi thử ý định mới thành công. Race E09↔E22 và E15↔E12/13 cả hai hướng trong FinalBookingPostgresTests. TV2 kiểm E47 cuối.
- [ ] RED RescheduleAsync Hotel 1↔3 và cùng kỳ, Spa nhiều ca không map, hai request tranh slot. GREEN sau replay chặn Hotel 409, Spa khóa slot theo ID, đọc lại suất và phút trước ghi. Snapshot outbox, lịch, cọc không đổi khi lỗi. E04/05 phòng hết đêm giữa từ chối cả kỳ, Hotel thuần không trừ Spa, D17 vẫn chăm giữa kỳ. Thêm Spa đơn ca thành công, hai ca không map 409 và tranh suất cuối khi đủ phút hoặc phút cuối khi đủ suất. Chỉ một commit mỗi race.
- [ ] Giao TV4 lỗi INVALID_TRANSITION/CAPACITY_EXCEEDED. fix: guard reschedule and staff rejection. Lỗi thì dừng đổi lịch và từ chối có tiền, đối soát cùng TV2.

### A3 · 6h ngày 4–5 · AC02/06/12/13/18 · QA08–15 · vừa

S/Booking/{BookingManagementService,BookingProjection}.cs, backend/src/PetSpa.Api/Controllers/Booking/BookingManagementController.cs, mới K/DTOs/Booking/HotelStay.cs, T/{Flows/Sprint2HotelComboFlowTests,Booking/BookingManagementEndpointTests}.cs.

- [ ] RED BOOKING_READ thiếu BOOKING_APPROVE 403 kể cả Admin thiếu grant, trang/kichThuocTrang sai 400, pet nhận hôm qua và hủy chờ trả. GREEN GET bằng template tuyệt đối /api/internal/hotel-stays (tránh prefix bookings) theo bốn nhóm F0, AsNoTracking lọc trước page, quá hạn trước rồi ngày trả và ID, không N+1. E49/E19 loại đúng pet, không tự gia hạn hay hứa còn chỗ.
- [ ] E10b dùng InternalBookingDetailResponse với choPhepGhiNhanTienMuon từ rule F0, trả laPhatSinh thật, đêm, giờ nhận, proof theo C1. Test JSON public không có field nội bộ, proof stale null. Giao TV4 fixture trước, serialize thực sau C. feat: expose internal stay list. Rollback ẩn tab, dùng Booking không lọc ngày. Ngày 4 chỉ GET/fixture. Ngày 5 nhận SHA C trước khi gọi predicate. Không để projection nội bộ rò sang public.

### A2 · 8h ngày 2–4 · AC04/05/09/10/24 · QA02/04/08/09/11/17 · cao

TV1 giữ toàn bộ S/Care/CheckinService.cs và T/Care/{AssignmentEndpointTests,CheckinEndpointTests,WeightBandSnapshotEndpointTests}.cs. D1 cũ nhập A2, không đợi D. TV3 C giữ CareOperation và chữ ký HasCurrentShiftAsync.

- [ ] E16 ReassignAsync regression trước khi sửa. L188–201 đã có guard. READY chưa invoice được đổi, invoice hiệu lực chặn, không tự PAUSE, Admin không gán ngoài ca. Khóa booking rồi employee và kiểm lại ca/grant, audit đổi A→B→A. TV3 C1 kiểm cạnh tranh E16↔E18/early-ready trên bản ghép với A trước merge A.

- [ ] RED ngày kế VN, sai ca, giấy sai pet/tương lai/hết hạn, thiếu hạn thiếu lý do. GREEN E14 lọc và E15 kiểm lại ca APPROVED kể cả Admin, đúng ngày mở, mixed đúng ca, Hotel thuần linh hoạt cùng ngày có trực. Giấy bằng ngày nhận theo F0, thiếu hạn xác minh tay và audit. Test hết ca giữa chọn và submit, race rút ca, upload lỗi/replay. Kiểm hạn bằng ngày nhận VN được dùng, hôm qua hết hạn, ngày tiêm ngày mai bị chặn.
- [ ] Bảo vệ CheckInAt đã lưu tại CheckinService:385 cho B2, cân và giá theo snapshot, khách từ chối thì THU_GON hoặc hủy hợp lệ, giữ dòng gốc. TV4 chứng minh trên trình duyệt. fix: validate admission at check-in. Rollback dừng nhận sai điều kiện. TV1 chịu trách nhiệm đặt lịch rehearsal D6, không làm fixture thay người khác.

### G0 · schema amendment · sau A/B/C · giờ TL chốt cùng O3 · cao

**Điều kiện:** O1–O4 và X1–X8 đã chốt ngày 24/12. A, B, C đã ghép. Nhánh `schema/amend-hotel-day-stay`, TV2 và TV3 duyệt trước khi ghép.

- [ ] Thêm ba cột null theo spec 24/12 §4.1: `don_dat_lich.ca_tra_id` (FK ca), `chi_tiet_don.phi_cham_soc_moi_dem`, `chi_tiet_don.viec_cham_soc`. Không backfill, không đổi ràng buộc cũ.
- [ ] Kiểm migration lên và xuống trên PostgreSQL tạm có đơn cũ. Đơn cũ đọc ra null và không đổi giá.
- [ ] Khóa tên field và đường dẫn phần G trong [api-contract §5.2](../../../design/api-contract.md#amendment-24-12), cập nhật tài liệu dữ liệu, báo SHA cho TV2 để làm G2a.

### G1 · đặt lịch, công suất, hai GET mới · sau G0 và G2a · N1/N2/N3/N5/N12, API của N13 · cao

**Files:** AvailabilityService, BookingCreateService, BookingManagementService, HotelCapacityCalculator, SpaCapacityCalculator, CapacityAdminService, CheckinService, BookingProjection, TrackingService, DTO Availability/Booking, controller cho hai GET.

- [ ] RED: cùng ngày cùng ca 201. Nhận chiều trả sáng cùng ngày 400. Hai đơn 0 đêm giành chỗ cuối trên PostgreSQL chỉ một 201.
- [ ] 0 đêm giữ một suất của ngày nhận. HotelCapacityCalculator có ba chỗ: lệnh ném lỗi khi ngày trả không sau ngày nhận, `endNight` bằng ngày trả nên khoảng truy vấn rỗng, và hai vòng `day < ...` nên đơn 0 đêm không chiếm chỗ nào. CapacityAdminService có vòng đếm cùng kiểu. Ngoài ra AvailabilityService và BookingCreateService tự có vòng `day < NgayTra` để so số chỗ cần: đơn 0 đêm không vào vòng nào nên không bị kiểm phòng, kể cả khi calculator đã sửa. Sửa cùng quy tắc, sót một chỗ là bán quá phòng. Bé đã hủy và đã trả vẫn nhả chỗ như cũ.
- [ ] AvailabilityService, BookingCreateService bỏ chặn cùng ngày. BookingManagementService: kiểm lại chỗ chặn cùng ngày, E13 vẫn chặn đơn Hotel.
- [ ] Bỏ `demands.TryAdd(intake.Id, new SpaSlotDemand(intake,0,0))` khi đơn không có Spa ở ca nhận, ở cả AvailabilityService và BookingCreateService. Vẫn kiểm ca đang mở và ngày nghỉ. Ca có Spa vẫn cần KTV đã duyệt. AvailabilityService đọc `spaResult[intake.Id]` khi trả kết quả: bỏ `TryAdd` mà không sửa chỗ này thì E03 của đơn chỉ có Hotel lỗi 500. Vẫn phải trả số chỗ và phút còn của ca nhận. Test E03 và E04 đơn chỉ có Hotel, ca nhận chưa có KTV.
- [ ] Ngày nhận, ngày trả là ngày nghỉ thì từ chối. Ngày nghỉ giữa kỳ vẫn ở được, không nhận buổi Spa.
- [ ] Buổi Spa phải nằm từ ca nhận đến ca trả. Code hiện chỉ chặn ca trước ca nhận, chưa chặn ca sau ca trả trong ngày trả. Thêm ở cả AvailabilityService và BookingCreateService, có test ca sau ca trả bị từ chối. Đơn cũ hoặc client không gửi ca trả giữ cách kiểm như trước. Combo và tắm lẻ của cùng bé không cùng ngày (X5), kiểm ở server vì hiện chưa có chỗ nào chặn. Một buổi hết chỗ thì cả đơn không lưu, lỗi nêu buổi.
- [ ] Lưu ca trả, chăm sóc riêng, giá và tỷ lệ chốt lúc đặt. Tạo đơn gọi hàm của G2a. `KetThucDuKien` lấy giờ kết thúc ca trả, đơn cũ giữ theo ca nhận.
- [ ] Tạo đơn 0 đêm phải ghi `SoDemChot = 0`, không để null. CheckinService dùng `Math.Max(1, ...)` khi giá trị này null, sẽ ghi thành 1 và hóa đơn thu cả đêm. Test: tổng của đơn 0 đêm, có ca trả và chăm sóc riêng, trước và sau check-in bằng nhau.
- [ ] Test riêng cho X4, X5: khoảng cách buổi ngoài 1–7 ngày và combo cùng ngày tắm lẻ đều bị từ chối, đơn không lưu.
- [ ] Không đưa G1 lên demo khi G2b chưa ghép: InvoiceService còn từ chối đơn 0 đêm nên đơn sẽ kẹt ở bước lập hóa đơn.
- [ ] GET công khai tình trạng kỳ ở chỉ trả số, giới hạn khoảng ngày, không có tên hay ghi chú. GET nội bộ lịch phòng cần quyền xem đơn. Hai GET dùng chung phép đếm với tạo đơn.
- [ ] E10, E10b, E38, tra cứu trả ca trả và chăm sóc riêng. Ghi chú thuốc chỉ có ở API nội bộ, thêm test khóa JSON công khai.
- [ ] E13 vẫn chặn đơn Hotel. Client không gửi trường mới có kết quả như trước.

```powershell
dotnet test backend/PetSpa.sln --filter "FullyQualifiedName~AvailabilityEndpointTests|FullyQualifiedName~BookingCreateEndpointTests|FullyQualifiedName~CapacityTests|FullyQualifiedName~AdminCapacity|FullyQualifiedName~FinalBookingPostgresTests|FullyQualifiedName~Sprint2HotelComboFlowTests"
```

## Kiểm chứng và gửi review

FR-006/007. TV1 review BE D, B và nghiệp vụ E theo master. Trước D1 kiểm PR mở, xác nhận 32/32/31/31h. TV1 giữ manifest SHA theo từng chặng G6, ký preflight trước D6, hạn đặt dự phòng D7. D9 xét đơn gối đầu D10–12 theo matrix. Nếu cần hai đêm mới không còn đủ giờ thì dừng RC. Trước baseline TV4, xác nhận DB Testing loopback đã sẵn sàng, tài khoản tổng hợp và ca hợp lệ, không tự chạy seeder.

Dùng local petspa_test_final_tv1, API 5101, Vue 5173 trên máy riêng hoặc chia lượt. Tự dựng QA qua flow hợp lệ, seed local có guard, TimeProvider và stub media riêng. WebApplicationFactory cho từng endpoint, PostgresWebApplicationFactory với hai context đồng bộ khi tranh chấp, đọc lại sau commit. Không ghi dữ liệu nhạy cảm vào evidence. Lệnh từ root, dòng npm chạy trong frontend.

```text
dotnet test backend/PetSpa.sln --filter "FullyQualifiedName~CoreEnvelopeTests|FullyQualifiedName~AssignmentEndpointTests|FullyQualifiedName~BillingSettlementTests|FullyQualifiedName~Issue17EndpointTests|FullyQualifiedName~SharedDtoContractTests|FullyQualifiedName~BookingManagementEndpointTests|FullyQualifiedName~CapacityTests|FullyQualifiedName~FinalBookingPostgresTests|FullyQualifiedName~CheckinEndpointTests|FullyQualifiedName~WeightBandSnapshotEndpointTests|FullyQualifiedName~Sprint2HotelComboFlowTests"
git diff --check
```

- [ ] DoD từng task gồm RED đúng nguyên nhân, GREEN đúng AC, lỗi 400/403/409 và timeout sau ghi giữ dữ liệu, không nhân đôi, G1/G2 không skip. UI kiểm live 1366×768 và 390×844 cả happy/error. Ghi SHA và bằng chứng trước/sau. Báo TL nếu sai contract, thiếu quyền, race chưa chứng minh, vượt giờ hoặc file chưa bàn giao.
- [ ] Tự đọc toàn diff, AI độc lập phiên khác, so AC/API/rule, security và concurrency, kiểm conflict với integration, xử lý Critical/High/Medium trong scope, gửi peer G3, chờ CI G4. G5–G6 tham gia lại đúng QA của mình trên build chung.
- [ ] Mẫu PR để điền — Scope và task/AC | thay đổi API và nghiệp vụ | dependency SHA | lệnh và số pass/fail/skip | ảnh desktop/mobile hoặc lý do N/A | rollback | giới hạn, deferred và chưa kiểm | reviewer xác nhận quyền, race, dữ liệu và AC.

## Prompt triển khai

> Chỉ bắt đầu khi có cho phép của Tech Lead. Tôi là TV1, triển khai đúng final-handoffs/TV1-hotel-integration.md trong docs/superpowers/plans, đọc AGENTS.md, master, F0 (gồm mục Bổ sung 24/12), spec 24/12 và các mục đã dẫn. Giữ giải pháp tối giản, dùng ponytail nếu có. Dùng codebase-memory, executing-plans, test-driven-development (TDD), systematic-debugging khi có lỗi, verification-before-completion, requesting-code-review và impeccable/design-taste-frontend khi có UI. Kiểm Git, bản tài liệu phiên 09, lịch đã duyệt và SHA được giao. Không tự bật command chưa ký hoặc coi fixture là Live. Theo checkbox, dừng phần chưa qua gate và báo TL. Không tự đổi contract, đè việc hoặc file người khác, mở rộng scope, migration Neon, chạm demo, né business rule, tự commit/push/merge. Trả evidence SHA theo mẫu PR và yêu cầu review độc lập.
