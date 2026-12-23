# Final regression test matrix · Phiên 09

Kế hoạch kiểm thử trên baseline 0682c92 (PR #93), chưa chạy. [Design §2–5, §8](../superpowers/specs/2026-12-20-final-business-completion-design.md) và FD-01–10 thay expected cũ trong bốn audit. [Master plan](../superpowers/plans/2026-12-20-final-business-completion-plan.md) định nghĩa thời điểm bàn giao. Dùng bộ phiên 09 theo Q1–Q4. [Spec 24/12](../superpowers/specs/2026-12-24-hotel-spa-booking-amendment-design.md) thay các expected về đón sớm, 0 đêm và nhiều buổi, xem mục Bổ sung 24/12. FR-V2-001–011 là corrective cần kiểm, chưa phải kết quả pass.

## Trace theo AC

Đọc ngang rồi tra mã task lấy owner và file, số fixture lấy điều kiện bên dưới. Mã finding giữ nguyên theo bốn audit. Mỗi phần P0 phải qua G1–G5 và chạy hành trình tương ứng G6. Phần sau dấu / theo design §3 chỉ kiểm khi nhận scope, ngoại trừ bảo vệ hành vi đang có (REJECTED, link cũ). P2 và D không chặn release.

| AC và finding | Rule và mức | Task (đầu mối trước) | QA | Thao tác và kết quả cần chứng minh |
|---|---|---|---|---|
|AC01 H-001 H-002 B-001 H-008 | L/? D05/07 · P0 | A1/E1 | 01,08,11 | Đổi 1↔3 hay cùng số đêm đều bị chặn, lịch/cọc/phút/outbox không đổi. Hai đơn Spa tranh suất cuối chỉ một thành công. |
|AC02 H-003 B-012 | L E20/21 · C P0 | A3/B3/C1/E1/E2 | 03,11 | JSON thật cho hoàn tất extra, không hủy gốc hoặc dòng đã làm. E20 cho mua lại dịch vụ thuộc combo khi xác nhận lần bổ sung và đủ công suất. Cảnh báo trùng, không nhân đôi dòng cũ. |
|AC03 H-004 B-003 O-021 | L/Đ M2-05 · C P0 | B2/B3/E1 | 05,07,12 | Toàn hủy có phí tạo được invoice, 0 đồng không tạo rỗng. Giữ lịch sử trên đơn đã đóng. W2-E2 xem trước giấy tiêm Deferred, reset file P2. |
|AC04 H-005 H-006 H-009 S-007 | L/T D11/15 · D P0 | A2/E1 | 02,08,11,17 | Hôm sau, hồ sơ sai pet/hết hạn, người ngoài ca đều không ghi nhận. Admin không biến người ngoài ca thành hợp lệ. |
|AC05 H-007 H-010 B-010 | L/T D07 · B P0 | C1/A2/B2/B3/E1/E2 | 09,10,11 | Xong Spa ngày 1/3 vẫn chăm được. Không có xác nhận sớm thì READY bị chặn. Đón sớm bỏ buổi chưa làm và trả chỗ ca, giữ tiền phòng. UI miễn trễ P1. |
|AC06 H-011 H-014 S-012 | T D05 · P0 | A3/C1/E1/E2 | 08,09,10,12 | Nhận hôm qua vẫn thấy hôm nay, quá hạn và hủy chờ trả còn hiện, giao xong biến mất khỏi danh sách đang ở. |
|AC07 H-012 | I E03 · P2 | E1 | 08 | Lỗi hết phòng không hiện như danh sách trống hay cho submit. |
|AC08 H-013 B-009 | T E47/48/49 · P0 | B2/E1 | 12 | A đã giao sớm, Admin được hủy B nếu còn C. Hủy B và C đồng thời chỉ một thành công. Admin trả B trước thu có audit, nợ giữ nguyên. |
|AC09 H-015 B-005 | L E47 · B P0 | B2/A2/E1 | 09,11,14c | Khách tự đón không được dùng E47 để giảm tiền phòng. Tiệm buộc dừng sau hai đêm, Admin duyệt thì server từ chối 0 đêm. Combo dở chỉ tính phần có dấu.  Đơn 0 đêm: số đêm đã ở là 0 và không bị chặn vì sai đêm (G2b). Dừng giữa kỳ: tiền phòng và chăm sóc riêng theo số đêm đã ở, bỏ phụ thu ca trả, kiểm V7 = 600.000 (G2b).|
|AC10 H-016 S-013 | Đ/T D17 · D P0 / P1 | A1/A2/D2/C1 | 08,09,17 | Nghỉ giữa kỳ vẫn ghi log, không nhận/trả theo lịch nghỉ mới. Cảnh báo slot lệch P1. |
|AC11 H-017 O-007 | I E18 · P1 | E2 | 09 | Hiện giờ VN, tác giả, ưu tiên trễ có hạn thật, không dùng hạn ca nhận cho ngày trả. |
|AC12 B-002 B-006 | L M2-02 · P0 | A1/B1/A3/E1 | 13,14a,14d,15 | Cọc yêu cầu 300.000 đ, thực nhận 0, 200.000 hoặc 300.000 đ. Quầy từ chối trước giờ hẹn 15 phút đều thành công, tổng dành hoàn bằng thực nhận. Retry không tăng tổng. Lệnh 100 và 155 riêng biệt, xác nhận lệnh đầu chỉ ghi 100. |
|AC13 B-004 O-016 O-017 | T M2 · C P0 ghi tiền / P1 hướng dẫn | B1/A3/E1 | 13,15 | Thiếu tiền không đổi hạn. Không hiện tài khoản giả hay hứa webhook. Tiền muộn đi đối soát. |
|AC14 B-007 | L M2-05 · P0 | A1/B2/B3 | 01 sau confirm,12 | Phí 20 chưa xử lý ngăn E09/E12/E47 cuối đóng trước nhận. Không lập mới trên đơn đã đóng. |
|AC15 B-008 O-015 | I E26 · P0 | B3 | 05,06 | Đưa 500 nợ 420 hiển thị trả 80. PAID nợ hiện tại 0, snapshot 420 giữ nguyên. |
|AC16 B-011 B-013 | T M2-02 · P0 / P1 lịch sử | B1/B3/E1 | 05,13,18 | Thiếu ngân hàng hoặc mã khi chuyển khoản trả 400. Thử cùng chứng từ qua hai route đồng thời theo 13A. Một Admin phụ trách chi. |
|AC17 O-001 O-003 O-004 O-009 O-020 O-022 | L/I · P0 / P1 | E1 | 01,12 | Duyệt ở trang 2 giữ bộ lọc. Check-in, đổi KTV, extra và hủy mở một form trong article pet 3, focus input đầu, không mất dữ liệu khi lỗi. Một alert và lỗi tại trường P1. |
|AC18 O-002 O-005 O-006 | L/T · P0 | C1/E2/A3 | 03,11,12,17 | 390px mở việc thấy đúng pet, không PAUSE mặc định, null khác không dị ứng. |
|AC19 O-008 S-002 | L/? · E P0 / P1 | E1/E2/D2 | 17,18 | KTV vào Care không denied, không gọi finance. Quầy không thấy doanh thu. Link lọc P1. |
|AC20 O-010 O-011 | I · P0 / P1 | B3/E1 | 05,12 | Thu hồi không cạnh Thu tiền. Hủy dialog không POST. Thay toàn bộ prompt P1. |
|AC21 O-012 O-013 O-018 O-019 | I · P2 | E1 | 01 | Nhãn Việt đúng enum, footer không che input, card không lặp thông tin. |
|AC22 O-014 | Đ/I · P2 / D | E1 | 01 | Không gắn nhãn tìm toàn hệ thống cho kết quả trong trang. Search server hoãn. |
|AC23 S-001 | L E28 liên quan · P0 | D2 | 16 | Chính chủ rút một lần, replay được, người khác 403, đã duyệt 409 cho self. |
|AC24 S-003 S-008 | L/T R4 · P0 / P1 | D2/A2 | 16,17 | Không có dữ liệu hiện chưa rõ. Ca mai có slot mở thiếu người báo đúng khi có quyền. Không rút ca phá assignment. |
|AC25 S-004 S-005 S-006 | I D11 · P1 | D2 | 16,17 | Đổi tuần không mất ca hiện tại, ngoài cửa sổ không gửi, cũ thu gọn. |
|AC26 S-009 | T · P0 giữ lịch sử / D nộp lại | D2/F0 | 16 | Ô bị từ chối có giải thích, không xóa lịch sử để nộp lại. |
|AC27 S-010 S-011 S-014 | I · P1 / P2 | D2/E1 | 16 | Chọn ô thấy panel, link cũ hoạt động. Gộp bảng và đổi tên URL hoãn. |
|AC28 S-015 | ? · P2 | D2 | 17 | Cùng instant cho cùng ngày VN trên môi trường hỗ trợ, chỉ sửa khi tái hiện. |

## Owner và file kiểm thử

Backend tính từ `backend/tests/PetSpa.Tests/` với đuôi `.cs`, UI tính từ `frontend/tests/components/` với đuôi `.spec.js`. File dưới là điểm chạy hồi quy và bổ sung assertion. Test PostgreSQL mới gồm Booking/FinalBookingPostgresTests (A1), Billing/FinalLedgerPostgresTests (B1–3), Care/FinalCarePostgresTests (C1), không dùng InMemory để kết luận về tiền, transaction hay race.

|Task|Owner|Backend|UI|
|---|---|---|---|
|F0|TV1, TV2 E49, TV4 E26|Foundation/SharedDtoContractTests, CoreEnvelopeTests, Care/HandoverEndpointTests, Foundation/BillingSettlementTests, Booking/BookingManagementEndpointTests|../unit/sprint1HybridRouting, ../unit/sprint2Cluster3Adapter. Kiểm JSON cũ/mới, nội bộ và public với từng consumer.|
|A1|TV1|Booking/BookingManagementEndpointTests, Booking/Issue17EndpointTests, Foundation/CapacityTests|E1|
|A2|TV1|Care/AssignmentEndpointTests, Care/CheckinEndpointTests, Care/WeightBandSnapshotEndpointTests|E1|
|A3|TV1|Flows/Sprint2HotelComboFlowTests, Booking/BookingManagementEndpointTests|E1|
|B1|TV2|Billing/DepositsRefundsEndpointTests, Reporting/RevenueReportEndpointTests|LiveDepositsAndHandoverExceptions|
|B2|TV2|Care/HandoverEndpointTests, Care/PetExceptionsEndpointTests, Flows/SpaFlowTests|LiveDepositsAndHandoverExceptions|
|B3|TV2|Billing/InvoicesEndpointTests, Billing/ExtraChargesEndpointTests, Foundation/BillingSettlementTests|LiveFeeAndInvoice, LiveSpaSettlement|
|C1|TV3|Care/ReviewsAndPhotoExceptionTests, Care/CareActionsEndpointTests, Care/CareLogsEndpointTests, Care/CareTasksEndpointTests, Care/OrderServiceActionsEndpointTests|E2|
|B2 hỗ trợ|TV3|Fixture QA12 và kiểm audit từ build ghép, TV2 giữ assertion E49 trong Care/PetExceptionsEndpointTests|E1|
|D2|TV3|Scheduling/WorkScheduleEndpointTests, Scheduling/WorkScheduleConcurrencyTests|LiveScheduleWorkspace, ScheduleRegistration, ScheduleRosterAndCalendar|
|E1|TV4|Overview/OverviewEndpointTests (chỉ đọc)|HotelStayList (mới), LiveBookingWorkspace, LiveSpaBookingDetail, LiveSpaBookingForm, LiveSpaCheckin, DashboardOverview, ../unit/permissions, ../unit/sprint1HybridRouting, ../unit/sprint2Cluster3Adapter|
|E2|TV4|C1 và A2 chạy theo owner|LiveSpaCareTasks, LiveCareComboAndExtras, CareBoard và test mount AppLayout trong LiveSpaCareTasks|
|G0|TV1, TV2 + TV3 duyệt|Sau A, B, C|Migration lên/xuống trên PostgreSQL tạm, đơn cũ đọc null|
|G1|TV1|Sau G0 và G2a|AvailabilityEndpointTests, BookingCreateEndpointTests, CapacityTests, AdminCapacityEndpointTests, AdminCapacityPostgresTests, FinalBookingPostgresTests|
|G2a, G2b|TV2|G2a trước G1, G2b sau G1|Unit test phép tính tiền V1–V4, InvoicesEndpointTests, BillingSettlementTests, HandoverEndpointTests, FinalLedgerPostgresTests|
|G3|TV4|Sau G1 và G2b|LiveSpaBookingForm, HotelCheckoutPicker, LiveHotelComboBooking, LiveBookingWorkspace, BookingForm, rules và test màn lịch phòng mới|

**PO §8 → điểm kiểm**. 1B AC08, 2B QA12, 3A/4A/5A AC04, 6A AC06, 7A/8A QA09, 9A AC06, 10A AC14, 11A QA05–06, 12A/13A AC16, 14A AC15, 15A QA02, 16A AC02, 17A AC04, 18A AC18–19, 19B AC05, 20A AC23, 21A AC26, 22A AC23–27, 23A AC19, 24A F0 G1/G3 (duyệt field, quyền, lỗi, kiểm public projection), 25A TV1 G5/G6 (5+7+2).

## Fixture và expected

D0 theo Asia/Ho_Chi_Minh, T_ca nằm trong ca hợp lệ. Dựng từng nhánh độc lập qua API, định danh tổng hợp và requestId riêng. Không ghi thẳng trạng thái cuối trong E2E. FR-008 tách seed regression B20 có sẵn ra khỏi flow API. Dữ liệu trong từng hàng là checkpoint, các nhánh âm phải dựng lại từ trạng thái trước hành động. Dùng TimeProvider cô lập cho biên ngày, cutoff và đổi ca. QA08–10 có thể giữ D0 cố định là ngày nhận rồi đi tiếp hai ngày tương ứng.

|QA|Trạng thái|Cách dựng|Kiểm tra|
|---|---|---|---|
|QA01|Spa PENDING|Slot `D0` mở, `staff2` có ca `APPROVED` trên `D0`; 1 đơn Spa `PENDING` (1 pet, `Tắm sấy vệ sinh`), chưa check-in.|Duyệt đúng grant một lần, tách race suất và phút. FR-001 biến thể CONFIRMED chưa nhận trước hẹn ≥2h, thêm phí 20 qua E22a. Trên đơn riêng thử E09 đúng pair, E12 và E47 cuối phải bị chặn 409, không đổi slot/cọc. E22c có lý do rồi hủy thành công. Thử E09↔E22 cả hai hướng.|
|QA02|Spa CONFIRMED đúng ca|Từ QA01 → đã `CONFIRMED`; đồng hồ đang ở `T_ca` khớp ca `APPROVED` của `staff2`; pet ở `NOT_ARRIVED`.|Chặn sai giờ, xác minh hồ sơ. Cân lại từ chối giá mới chỉ THU_GON hoặc hủy hợp lệ, không mất dòng gốc.|
|QA03|Spa IN_PROGRESS|Từ QA02 → đã check-in (có ảnh `CHECK_IN`, gán `staff2`) và `staff2` đã bấm `START` → pet `IN_PROGRESS`.|Người khác không xem sức khỏe, ghi log hoặc tải ảnh. Kiểm PAUSE/RESUME tường minh.|
|QA04|Pet READY|Từ QA03 → `staff2` hoàn tất dịch vụ và gửi `READY` kèm ảnh thành phẩm (`anhThanhPham`). Pet ở `READY`, đơn vẫn `IN_PROGRESS`, chưa lập hóa đơn.|Thiếu cả ảnh lẫn miễn hợp lệ hoặc dùng miễn sai pet đều bị chặn. Có miễn E52 hợp lệ đúng pet thì được thay ảnh. READY hợp lệ chưa giao. FR-012 E52 baseline 200, sau delta 201 lần đầu/200 replay, cùng ID đúng pet.|
|QA05|Invoice UNPAID|Từ QA04 → `staff1` đã tạo hóa đơn (`UNPAID`), chưa thu tiền.|Tách actor chỉ INVOICE_CREATE, thiếu COLLECT không được E26. staff1 thiếu INVOICE_REVOKE, thử 403 rồi dùng actor có grant E25, lập lại giữ snapshot cũ. Race E25↔26 chỉ một thắng.|
|QA06|Invoice PAID|Từ QA05 → `staff1` đã thu đủ tiền (`PAID`, `PaidAt != null`), pet vẫn `READY` chưa `handover`.|Nhánh khác từ trước E23 có cọc đủ, tự PAID không sinh receipt 0. Hai E23 đồng thời chỉ một invoice hiệu lực. Hai key E26 chỉ một ghi. Nợ hiện tại 0.|
|QA07|COMPLETED chưa đánh giá|Từ QA06 → `staff1` đã bàn giao pet (`DONE`, `BanGiaoAt != null`), đơn chuyển `COMPLETED`, chưa có `DanhGia`.|E19 đúng điều kiện rồi khách đánh giá một lần, replay không nhân bản.|
|QA08|Hotel chờ nhận|`cocHotel = true`, `giuCho = true`; đơn Hotel 2 đêm (`D0` → `D0+2`, `Phòng Tiêu Chuẩn`) đã thu đủ cọc 30% (`DA_DAP_UNG`) và `CONFIRMED`, pet `NOT_ARRIVED`.|Cùng ngày mở nhận có trực cho Hotel thuần. E13 bị chặn cả khi giữ số đêm.|
|QA09|Hotel đang lưu trú nhiều ngày|Từ QA08 nhận rồi START tại `D0` (trả `D0+2`, 2 đêm) → tại thời điểm `D0+1`, pet đang `IN_PROGRESS` (ngày thứ 2 của kỳ lưu trú).|Đổi người, một assignment hiệu lực, mất quyền cũ ngay. Ngày nghỉ vẫn chăm, không quota log. Xong buổi 1 không làm buổi sau thành đã làm (N6).|
|QA10|Hotel đến hạn trả|Từ QA09 tiến đồng hồ test tới `D0+2` (ngày `KetThucDuKien`) — pet hoàn tất chăm sóc `READY` hoặc cần tính phụ phí quá giờ / trả sớm.|READY thường đúng ngày khi mọi buổi ở ca khác đã đánh dấu, còn buổi thì 409 nêu tên. Quá hạn còn thấy đến khi giao. Không gia hạn ngầm.|
|QA11|Spa + Hotel (Combo)|1 pet vừa đặt `Phòng Tiêu Chuẩn` (2 đêm) vừa đặt `Combo Tắm Cắt Toàn Diện` (2 thành phần: Tắm sấy + Cắt tỉa), đã thu cọc 30% tổng đơn và `CONFIRMED` / `IN_PROGRESS`.|Đúng ca, combo theo phần, extra riêng, kiểm phút. Thử nhánh sớm ở dưới. Combo dở chặn đón sớm (N9).|
|QA12|Multi-pet nhiều trạng thái|1 đơn có ≥ 2 pet: Pet A đang `IN_PROGRESS` (hoặc `READY`), Pet B đang `NOT_ARRIVED` (hoặc `WAITING` / đã `CANCELLED`).|Tạo biến thể 3 pet đã nhận, A READY được Admin giao E48, B và C đủ điều kiện E47 cùng tranh hủy theo AC08. E49 đặc cách quầy 403, Admin thiếu lý do 400, hợp lệ trả một lần, giữ nợ. Thêm E47↔E48 cùng/khác pet, cả hai thứ tự. FR-004 E49 retry sau mất role 403, đổi lý do/flag 409, audit đúng nợ. E19 trước E49 không đóng sớm. Toàn hủy dùng đơn riêng chưa E48, kiểm phí 0/dương và trạng thái cha.|
|QA13|Đơn đã thu cọc|Đơn Hotel (hoặc Combo) có `TienCoc.TrangThaiYeuCau = DA_DAP_UNG`, `ThucNhan = SoTienYeuCau`, đã có `GiaoDichThu`, đơn ở `PENDING` (chờ confirm) hoặc `CONFIRMED`.|Biến thể thiếu/đủ/dư, hết hạn và STAFF_REJECTED. Kiểm B08–10.|
|QA14|Hoàn cọc|Tách sáu nhánh bên dưới|So sổ trước và sau reload|
|QA15|Hủy / No-show|Gồm 2 biến thể: (a) Đơn `CONFIRMED` bị hủy trước giờ nhận (`CANCELLED`) giải phóng slot/phòng; (b) Đơn `CONFIRMED` bị đánh dấu `NO_SHOW` (tăng bộ đếm rủi ro khách hàng).|Hủy đúng mốc, no-show giải phóng một lần, đối chiếu risk và khoản giữ.|
|QA16|Ca đang chờ duyệt|Admin mở 1 đợt đăng ký (`DotDangKyCa`) đang mở (`MoAt <= now <= DongAt`) cho tuần tới (`D0+7 .. D0+13`); `staff2` (và `staff1`) đăng ký 2 ca ở trạng thái `PENDING`.|Thử cả hai phía thời điểm đóng, duyệt từng dòng. Xem race bên dưới.|
|QA17|Nhân viên được duyệt ca hiện tại|`staff2` có ca `APPROVED` ngay tại ngày `D0` và khung giờ bao trùm `T_ca` (vd `Ca Sáng` + `Ca Chiều`), slot `D0` đang `MoNhanKhach = true`.|Kiểm slot hôm sau, cấm gỡ ca phá việc, qua ngày VN không gán sai ca.|
|QA18|Báo cáo qua kỳ|Dùng tháng trước thực sự và tháng hiện tại, ví dụ 30/11 và 01/12 theo giờ VN, thêm D0. Dữ liệu riêng Spa, Hotel, phí, no-show, hoàn và đánh giá.|E37 đúng grant. E70 kiểm 30/11 16:59:59Z và 17:00:00Z lần lượt thuộc tháng 11 và 12 VN. Tách PAID, giao, thực thu và thực chi.|

### QA14 và đối soát FD-05/06

Đơn vị bảng tiền là nghìn đồng. R thực nhận, H tổng dành hoàn kể cả đã hoàn, F đã hoàn, G giữ hợp lệ, K khấu trừ hiệu lực. Kiểm **K + G + H ≤ R, 0 ≤ F ≤ H**. Chờ chi H − F. Còn khả dụng R − G − H − K. Không trừ F thêm lần nữa.

|QA|Task và AC|Dữ liệu, thao tác và expected|
|---|---|---|
|QA14a|A1/B1 AC12|Hủy đủ điều kiện R150 → H150. STAFF_REJECTED trước hẹn 15 phút R0/200/300 → G0, H bằng R, không lệnh 0.|
|QA14b|C1/B3 AC05/09|Khách đón sau 1/3 đêm ×250, đủ 19B → tiền phòng vẫn 750, không hoàn phòng vì đón sớm. Buổi Spa chưa làm thì bỏ, tính theo V5, V6.|
|QA14c|B2/B3 AC09|Tiệm buộc dừng, Admin E47 kèm lý do và audit. Hai nửa đêm VN từ nhận → 500, gửi 0 bị chặn. Tối đa số đêm chốt, Spa theo dấu làm, tính dư riêng.|
|QA14d|B1/A3/E1 AC12/13/16|FR-V2-001 từ CONFIRMED, DA_DAP_UNG còn nguyên sau CANCELLED. No-show và hủy muộn từng case khóa, đọc G300 trước receipt. E43 và E10b cho phép ghi muộn ở cả hai UI có DEPOSIT_CONFIRM. E42 thêm 200 trả 201, replay 200 → R500 G300 H200 F0 K0. E45 → F200, E70 ghi một lần. Thử hai khoản 80+120 đồng thời, hai lệnh độc lập. STAFF_REJECTED cùng số → G0 H500. Không mở lại đơn. FR-010 kiểm G qua restart và E12↔42, không suy từ lịch sử đã sai.|
|QA14e|B1 AC12|Hết hạn, 100 rồi 155. Giữ nguyên lệnh đầu, E45 đầu → H255 F100 chờ155.|
|QA14f|B1 AC12|Dựng dư chưa dành riêng cho E44. Hai E44 tranh cùng phần dư và hai E45 tranh cùng lệnh, khác key chỉ một ghi mỗi race. Replay cùng key trả kết quả cũ. Một Admin chi thực sau đối chiếu. FR-012 kiểm E45 JSON hợp lệ, multipart bangChung, file >5 MiB trả 400, upload xong rollback không chi lặp.|

Khóa theo đơn, thử lỗi giữa receipt và lệnh hoàn để chứng minh rollback cả hai. Đọc context mới sau commit, retry E42/E45 và restart. Nếu schema không tái dựng được G hoặc liên kết lệnh, báo TV1 trước khi triển khai. E42/E26 BANK_TRANSFER thiếu ngân hàng hoặc mã → 400, thử biến thể khoảng trắng và hoa thường, hai transaction khác booking đồng thời. Chỉ công nhận tự chặn khi nguyên tử xuyên route. Nếu thiếu bảo đảm, chỉ định một người ghi tuần tự, tra sao kê và cả hai nguồn trước ghi, tạm dừng khi nghi trùng, ghi bằng chứng đã che và đối chiếu cuối ca. CASH giữ nguyên. FR-009 kiểm filtered unique trên DB test, khác requestId, cả hai thứ tự E42↔26. Nếu bật chặn, loser 409 INVALID_TRANSITION và rollback, winner replay 200. Thử lịch sử bank null và khác casing trước chốt fallback. Kiểm E43 trả choPhepGhiNhanTienMuon trên item, E10b ở cấp đơn. HET_HAN/HUY hợp lệ ghi muộn, còn hoạt động đã đủ cọc hoặc COMPLETED trả 409, không mở lại do toàn hủy E47. Thiếu grant 403, cờ thiếu khóa UI. Reload sau timeout giữ requestId, không ghi hai lần.

### B01–B20

Dùng input [audit Billing §4](final-02-billing-checkout-audit.md), thay expected theo bảng này. TV2 G1–G5, chạy giao dịch đại diện G6.

|Case|Task · QA|Expected|
|---|---|---|
|B01|B3 · 05|200, đưa 500 trả 300 có xác nhận, receipt 200|
|B02|A2/B3 · 02|300 theo snapshot hoặc THU_GON 200 đã xác nhận, không 350|
|B03|B3/C1 · 11|350 + 80 = 430, không cộng thành phần, lần thêm riêng cần xác nhận|
|B04|B3 · 08 biến thể 1 đêm|1 đêm 250|
|B05|A1/B3 · 08 biến thể 3 đêm|3 đêm 750, E13 chặn cả đổi cùng số đêm|
|B06|B3 · 11 đổi combo thành Spa 200|200 + 500 = 700|
|B07|B3 · 12|200 + 500 + 350 + 250 = 1300|
|B08|B1/B3 · 13|Cọc 210, nhận 100 thiếu 110, extra 80 → tổng 780 thu 570 khi cọc đủ|
|B09|B1/B3 · B08 biến thể|Tạo mới mixed Hotel 500 + Spa 200 với cọc tắt, thêm 80 sau đặt, K0 thu 780. Cấu hình hỏng 503.|
|B10|B2/B3/B1 · 12 toàn hủy|Từ đơn nhiều pet có cọc R400 hoặc R510 đã nhận và đang IN_PROGRESS. Hủy toàn bộ hợp lệ sau nhận, nghĩa vụ T400, H0, chưa invoice. E23 K400 PAID, dư 0/110, không receipt 0. Không qua QA06 E26.|
|B11|B3 · 05|200 + 80 + 40 = 320, bỏ phí hủy, khóa khi UNPAID|
|B12|B2/B3 · 12|Tiệm dừng E47 có duyệt, 200 + 150 + 250 = 600|
|B13|B1/B2 · 14a,c|Đúng 2h hoàn 150, 119 phút giữ 150. Sau nhận tiệm dừng hợp lệ 250 khấu trừ 150 thu 100|
|B14|B1 · 15|No-show G150, doanh thu invoice 0|
|B15|B3 · 14b,10|Khách sớm 750, trễ phí trước khóa 800, sau PAID giữ 750, E59 trước E19 có lý do và audit|
|B16|B3 · 05|REVOKED giữ snapshot 750, mới 1130 − 300 = 830|
|B17|B1 · 13 dư, 14e riêng|R510 K400 hoàn tối đa 110 chia 60/50, case 255 riêng|
|B18|B1/B2/B3 · 12 hủy một phần|Đặt tổng 1700, thu đủ 30% R510, confirm, nhận, hủy một phần hợp lệ còn nghĩa vụ 400. Pet còn lại READY, đơn IN_PROGRESS chưa invoice. E44 tạo 40 và 70, E45 chi 40, thêm phí 50 rồi E23. H110 F40 chờ70 T450 → K400 thu50.|
|B19|B3 · 05|Thiếu 1 bị chặn, race/replay chỉ một receipt 200|
|B20|B1 · 18|backend/tests/PetSpa.Tests/Reporting/RevenueReportEndpointTests.cs AC7.2 seed riêng có PAID tổng 0. E70 doanh thu 500, vào 350, ròng 310, nợ 90, 3 PAID, bỏ REVOKED. E2E chỉ tạo T>0, tính oracle từ receipt/hoàn thực từng kỳ, không buộc API tạo invoice rỗng.|

### Kiểm quyền và chuyển trạng thái

- QA09/11 C1/A2/E1/E2. Log thường không đủ. E18 xác nhận đúng các buổi đã làm kèm ảnh mới hoặc E52 đúng pet Admin duyệt, sau đó quầy xác nhận. Thử thiếu quyền, đổi KTV kể cả đổi lại, thêm dịch vụ, hai log chỉ nhận log hợp lệ mới nhất, hai lệnh đồng thời chỉ một READY. Upload thành công DB lỗi không có proof dùng được. E18 thành công bước sau lỗi chỉ retry bước sau, khách đổi ý trước lệnh vẫn IN_PROGRESS. Không tự giao. Tiền phòng giữ nguyên, tổng chỉ giảm bằng giá chốt của buổi bị bỏ. FR-004/010 kiểm E18 replay sau mất grant/assignment, timestamp trùng, đổi dòng rồi hủy, không lùi về proof cũ. Commit chưa rõ phải kiểm DB trước dọn object.
- QA03/17 C1/E2. 18A thay Q3 UI KTV. Kiểm riêng DOM, network E38/E10b và tracking public. KTV kể cả mixed grant không thấy tracking code, tài chính hay số đầy đủ, tối đa bốn số cuối khi cần. Chỉ đúng assignment và grant xem sức khỏe. Public không có field nội bộ. Đề xuất thu hẹp payload ngoài scope phải xin duyệt. FR-002 trước C dùng fixture test chứa CARE_EARLY_PROOF có ảnh và log thường. E08 đúng pair 200 giữ log thường, proof không ID/loại/URL, spy ký media không nhận object proof. FR-003 mixed CARE_UPDATE + BOOKING_APPROVE từ quầy mở chuông vào Care. Kiểm cả AppLayout, DOM/href, polling và refresh session, Admin thiếu grant và note ngoài assignment.
- QA16 D2. A rút PENDING cả sau đóng, replay sau xóa trả snapshot cũ của A. B dùng key A → 403 không snapshot. Kiểm grant và chủ thể trước replay, EmployeeScheduleLock và transaction cùng duyệt. A đăng ký lại khi còn mở, replay không xóa dòng mới. Duyệt thắng → self 409, rút thắng → duyệt không còn dòng. REJECTED giữ lịch sử. FR-005 sau xóa B dùng key A vẫn 403, ID chưa tồn tại 404, A mất grant 403, đổi payload 409. Tiêm lỗi giữa delete và audit phải rollback. Kiểm E28/E29/E54/E55 không bị nới.

### FR-V2-008 · G1/G2 bắt buộc

Mỗi race dùng hai connection PostgreSQL độc lập, barrier, đổi thứ tự commit và reload bằng context mới. Kiểm cả response, audit, snapshot, replay và không ghi một phần. Owner dưới đây lưu evidence trước merge PR phụ thuộc.

|Owner và suite|Fixture và oracle|
|---|---|
|TV1 FinalBookingPostgresTests|QA01/02 E13 Spa đơn ca chuyển đúng suất/phút, nhiều ca không map 409 giữ nguyên. Hai đơn tranh suất cuối còn phút và phút cuối còn suất, mỗi race một thắng.|
|TV2 FinalLedgerPostgresTests sau A|QA13/14 E12↔E42 trên PENDING thiếu cọc với STAFF_REJECTED. Thu trước hoặc hủy trước đều kết thúc hủy, H=R, G=0, không lệnh 0 hay dành trùng.|
|TV2 FinalLedgerPostgresTests|B18 biến thể E23↔E44 tranh phần dư trước khi dành hoàn. E44 trước thì K theo H mới. E23 trước thì E44 không vượt dư sau K. E23↔E22a phí trước được tính một lần, phí sau khóa bị chặn.|
|TV1 CheckinEndpointTests|QA02/08 E15 hạn đúng ngày VN được dùng, hôm qua hết hạn và ngày tiêm tương lai không override.|
|TV2 RevenueReportEndpointTests|QA18 kiểm cả biên UTC nêu trên, hoàn chỉ ghi một lần theo kỳ thực chi.|
|TV2 HandoverEndpointTests và PetExceptionsEndpointTests|QA12 E49 false còn nợ 409, chưa hủy/chưa nhận/đã trả 409 với key mới. F0 true đủ quyền chưa bật 409, B2 chuyển test này sang thành công có audit.|
|TV1 BookingManagementEndpointTests và TV3 FinalCarePostgresTests|Hotel GET chỉ BOOKING_READ 403, Admin thiếu BOOKING_APPROVE 403. Early-ready Admin thiếu từng grant 403.|
|TV3 FinalCarePostgresTests, phối hợp TV1 A2|QA09/11 E16↔E18 và E16↔early-ready. Đổi trước chặn người cũ hoặc proof cũ. Proof trước rồi đổi làm stale. READY trước thì E16 theo guard READY chưa invoice, không đảo READY. E21, E61, E18 ↔ early-ready: bên vào sau nhận 409, không buổi nào vừa xong vừa bị bỏ, không trả chỗ hai lần (N7, N8).|

## Bổ sung 24/12 · N1–N14

Kết quả cần có nằm ở [spec 24/12 §7](../superpowers/specs/2026-12-24-hotel-spa-booking-amendment-design.md#7-tiêu-chí-nghiệm-thu). Bảng này chỉ ghi người và nơi đặt test. Chưa chạy.

|Mã|Module · người|Nơi đặt test|
|---|---|---|
|N1|G1 TV1|AvailabilityEndpointTests, BookingCreateEndpointTests|
|N2|G1 TV1|FinalBookingPostgresTests, bắt buộc PostgreSQL|
|N3|G1 TV1|AvailabilityEndpointTests, BookingCreateEndpointTests, CapacityTests|
|N4|G2a, G2b TV2|Unit test phép tính tiền, InvoicesEndpointTests, DepositsRefundsEndpointTests|
|N5|G1 TV1|BookingCreateEndpointTests, FinalBookingPostgresTests|
|N6|C1 TV3|OrderServiceActionsEndpointTests, CareTasksEndpointTests, CareActionsEndpointTests|
|N7|C1 TV3, G2b TV2 chạy lại|CareActionsEndpointTests, FinalCarePostgresTests|
|N8|C1 TV3|FinalCarePostgresTests, bắt buộc PostgreSQL|
|N9|C1 TV3|CareActionsEndpointTests, CareLogsEndpointTests|
|N10|G2b TV2|BookingManagementEndpointTests, TV1 đồng ý vì là file của TV1|
|N11|G3 TV4|LiveSpaBookingForm.spec.js, HotelCheckoutPicker.spec.js và chạy thật ở 390px|
|N12|G1 TV1|AvailabilityEndpointTests, khóa JSON công khai|
|N13|G1 TV1, G3 TV4|AvailabilityEndpointTests, test màn lịch phòng mới|
|N14|G2b TV2|BookingManagementEndpointTests, InvoicesEndpointTests, HandoverEndpointTests với đơn có ba cột mới null|

V1–V4 chạy ở G2a. V5, V6 chạy ở B3 với phần có trước G, rồi chạy lại đủ ở G2b. O1 đã chốt nên V4 là expected chính thức. Theo O2, buổi tiệm làm lỡ không tính tiền. X4, X5 có test riêng trong BookingCreateEndpointTests (G1). G1 thêm: đơn 0 đêm khi hết phòng bị từ chối ở cả E03 và E04, đơn chỉ có Hotel tra chỗ được khi ca nhận chưa có KTV, buổi Spa sau ca trả bị từ chối. Đơn 0 đêm, có ca trả và chăm sóc riêng, phải có tổng bằng nhau trước và sau check-in (CheckinEndpointTests, G1).

## G1–G6 và evidence

1. G1 owner dựng fixture riêng, RED đúng lý do rồi GREEN. Dùng DbInitializer, CatalogSeed, WebApplicationFactory<Program>, PostgresWebApplicationFactory và PostgresTestDatabase. TVN dùng DB local petspa_test_final_tvN, API 510N, FE 5173 trên máy riêng hoặc chia lượt theo CORS Program.cs:189, N=1..4. PETSPA_TEST_POSTGRES trỏ server test local, factory tạo DB riêng theo GUID. Tách DB Live khỏi DB GUID. prepare-demo chỉ khi đúng guard, Testing loopback cho petspa_test_*, Development cần petspa_demo_*, không seed quá khứ, migration pending hoặc đè lịch. Bổ sung KTV thứ hai qua flow hợp lệ. Hai context đồng bộ trước ghi. Stub media cô lập, thử 503, timeout sau commit, retry không lặp log, tiền, email hoặc slot. Ví dụ `dotnet test backend/PetSpa.sln --filter FullyQualifiedName~WorkScheduleConcurrencyTests`, trong frontend `npx vitest run tests/components/LiveSpaCareTasks.spec.js`.
2. G2 chạy module và flow liên quan, smoke Backend Live 1366×768 và 390×844. TV4 đo trước sửa trường hợp chỉ có source evidence, thử trang 2, pet 3, hủy dialog không POST, kiểm focus, back và reload. TV2 kiểm tiền, TV3 ca và Care, TV1 nhận và danh sách. JSON fixture không chứng minh live. FR-011 B kiểm workspace E42 và E26, E kiểm cả inline E42 và workspace trên HTTP thật, timeout khóa sibling dù nhận busy=false. G2 theo module dùng build ghép cô lập có manifest, thiếu producer thì chặn phần phụ thuộc. D6–7 chỉ smoke bổ sung sau merge.
3. G3 AI độc lập và peer so AC, contract, permission, transaction, race và rollback.
4. G4 bắt buộc GitHub CI theo .github/workflows/ci.yml trên SHA PR. PR vào feat/sprint3-enterprise-readiness, PostgreSQL 17. Push feature không thay thế CI PR. Kiểm danh sách test chạy thực tế, kể cả file mới, không chỉ exit code của filter.
5. G5 integration chạy `dotnet test backend/PetSpa.sln` với PostgreSQL, trong frontend `npm test` và `npm run build`. Chạy lại cross-role và các luồng chịu ảnh hưởng sau corrective.
6. G6 bắt buộc sáu hành trình Live trên môi trường được phép, giờ thật, Supabase private, OTP/email chỉ đích thử được phép. Không reset Neon, không đổi giờ production, không thử race tiền trên demo.

|ID · owner|Hành trình và bằng chứng tối thiểu|
|---|---|
|G6-01 TV1|Hotel hai đêm + Spa. D6 đặt/cọc, D7 E15, D8 log, đổi KTV và extra, D9 READY, E23/26, E19, đánh giá và E70.|
|G6-02 TV2|Đơn riêng đủ cọc 300, no-show đúng mốc hoặc hủy muộn. E42 thêm 200, giữ 300, E45 hoàn 200 kèm ảnh Supabase private, E70 đúng kỳ.|
|G6-03 TV3|Đơn Hotel riêng 19B trước ngày trả. KTV chọn đúng buổi đã làm kèm ảnh hoặc E52, quầy xác nhận đúng log và danh sách buổi bỏ. Chỗ ca được trả, giữ tiền phòng, không tự giao.|
|G6-04 TV2|Ba pet đã nhận. E48 giao A, E47 hủy B khi còn C, E49 trả B trước thu, nợ không mất, quyết toán và giao C.|
|G6-05 TV3|Đăng ký, rút PENDING, đăng ký lại khi mở, duyệt, bảo vệ ca đang có assignment.|
|G6-06 TV4|Ghi cùng các chặng trên. Quầy, KTV, Admin và mixed, hai viewport, trang 2 pet 3, tracking public, notification và kiểm media trái quyền.|

D6–10 TV2/3 đặt trước slot và actor riêng cho từng nhánh, không thay trạng thái đơn chính để diễn tập ngoại lệ. Nhánh còn lại của từng cặp, rollback và contention vẫn phải đủ tại G5.

**Q4 · FR-V2-006.** D5 TV1 chốt manifest build SHA và dependency từng chặng, giờ VN, actor, fixture, reviewer, smoke trước D6. TV3 kiểm giấy/ca, TV2 cọc, TV4 media. Không đặt nếu build đặt/cọc chưa kiểm, không nhận nếu chưa có E15/Care an toàn. Nếu trễ, D7 hạn đặt cho D8–10. D9 chỉ đặt đơn gối đầu D10–12 nếu có nguy cơ phải chạy lại chặng sau, đủ phòng, ca, giấy, cọc, media, quyền và người hoàn tất đơn. D10 nhận thật, D11 đổi ca, D12 checkout trước ký RC. Không bỏ đơn dự phòng đã tạo.

Cuối D10 khóa evidence chính. D11 sửa CSS/focus chỉ chạy lại UI liên quan. Projection kiểm lại payload và consumer. Checkout/invoice/E19/E49 chạy lại từ trước bước thu/giao. Sửa assignment, proof, ngày nhận thì bắt đầu từ bước bị ảnh hưởng. Nếu đặt/cọc/capacity hoặc cả kỳ bị thay đổi, đơn gối đầu đã qua bước đó không thay thế được hai đêm mới. Thiếu thời gian thì TL dời RC. D12 G5 và ký G6 sau khi kiểm manifest từng chặng. Không chạy bù trong D13–14.

Lưu SHA, dependency, môi trường, actor theo grant, QA/AC, lệnh và số test thực chạy, expected/actual, ảnh đã che, reviewer, trạng thái và lý do block. Chỉ tái dùng khi SHA và dependency liên quan không đổi. Skip/no-op không Pass. GO khi đủ evidence P0, rehearsal thật, hết Critical/High và blocker demo, không sai tiền, mất pet, vượt quyền, nhân đôi receipt/invoice/refund hoặc kẹt trạng thái. Hoãn Playwright mới, prepare-qa, PostgreSQL TEMPLATE, hệ thống fixture mới và tự động hóa ngân hàng.

