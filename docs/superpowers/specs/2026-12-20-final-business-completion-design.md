# Thiết kế hoàn thiện nghiệp vụ PetSpa · 20/12/2026

**Phiên 05 · READY FOR PLANNING · PO đã chốt 25 quyết định tại §8**

## 1. Kết luận điều hành

Mục tiêu demo là một pet ở hai đêm, có Spa, qua hai ca, nhận đúng người, thu đúng tiền và trả đúng pet. Đường thứ hai kiểm tra hủy có phí, cọc và hoàn. Đường thứ ba kiểm tra nhân viên đăng ký, Admin duyệt và bảo vệ ca đang chăm pet. Không tuyên bố sẵn sàng vận hành chỉ từ đọc source.

Chọn một tab Lưu trú trong Booking, một board Care hiện có và một hóa đơn cả đơn. Ưu tiên sửa đường bị kẹt, sai tiền, sai quyền và mất dấu pet. Giữ Vue 3, PrimeVue 4, Pinia, Tailwind, .NET, EF Core và PostgreSQL. Không hệ thống quản lý phòng riêng, dependency mới hay migration trong đề xuất cơ sở. Các thay đổi API dưới đây chỉ là proposal. Không có lịch triển khai trong tài liệu này.

### Bằng chứng và phạm vi tin cậy

Đối chiếu [Hotel](../../qa/final-01-hotel-business-audit.md), [Billing](../../qa/final-02-billing-checkout-audit.md), [Operations](../../qa/final-03-operational-ux-audit.md), [Scheduling](../../qa/final-04-scheduling-workspace-audit.md) và [matrix nháp](../../qa/final-regression-test-matrix.md). Cả năm cùng ghi PR #93, [0682c92d30d529a9c24b17797777d3f7ed2142b3](https://github.com/kdr1416/SE310-spa-pet-and-hotel/tree/0682c92d30d529a9c24b17797777d3f7ed2142b3), khớp origin/feat/sprint3-enterprise-readiness lưu cục bộ. 80e5df1 là nguồn seeder, không phải baseline thứ hai. Không xác nhận HEAD remote hiện thời. Checkout develop 035de7d khác integration. Graph chỉ định vị, dùng git show/grep tại SHA trên cho bằng chứng sau. Các file QA là tài liệu local chưa track. Đọc tĩnh, chưa chạy UI, race, DB, đo latency hay kiểm chứng số click.

Trong bảng dưới, đường dẫn rút gọn theo backend/src/PetSpa.Api/Services, frontend/src/components và docs tại SHA. Đối chiếu [quyết định](../../requirements/scope-and-decisions.md), [contract](../../design/api-contract.md) và [spec Sprint 3](2026-12-03-sprint3-enterprise-readiness-design.md) ở cùng SHA khi review.

|Điểm kiểm tra|Bằng chứng và kết luận|
|---|---|
|Dời lịch|Booking/BookingManagementService.cs 361–482 khóa booking và slot Spa, thay ngày trả, chỉ chuyển dòng ở ca nhận. HotelCapacityCalculator.cs 26–49 lọc theo ngày rồi ưu tiên SoDemChot. Không thấy cập nhật snapshot hoặc khóa loại phòng tương ứng khi dời. Sai số đêm có căn cứ, race cần hai transaction để tái hiện.|
|Tiếp nhận|Care/CheckinService.cs 293–325 so hồ sơ theo ID và pet, bỏ qua hạn, Admin được bỏ kiểm tra ca của người nhận. E15/16 yêu cầu assignment APPROVED. Phân biệt Admin thao tác thay với KTV thực sự có ca.|
|Care|LiveSpaCareTasks.vue 145,344–352 cần laPhatSinh và xếp PAUSE trước. DTO Care thiếu cờ. CareService.cs 267–316 chặn combo/extra chưa xong, tự hoàn tất Spa gốc lúc READY, chưa kiểm ngày trả. Mock tự thêm cờ không chứng minh UI live hoạt động.|
|Tiền|InvoiceService.cs 84–101 cho toàn hủy đi tiếp, LiveSpaInvoice.vue canCreate đòi một READY/DONE. DepositService.cs 169–174 cộng vào lệnh đang chờ. HandoverService.cs 237–268 chỉ kiểm khoảng đêm và điều kiện sau nhận sớm.|
|Quầy|LiveBookingWorkspace.vue changed truyền trạng thái vừa đổi vào load. LiveSpaBookingDetail.vue 72–81,305–323 mặc định 0 đêm. Hủy nhầm hay mất trang là rủi ro, chưa đo tần suất.|
|Ca|WorkScheduleService.cs 244–246,275–297,354–360 đếm theo ca nhận, có nhánh self nhưng guard ngoài yêu cầu Admin. Controller có POST cancel, bảng route contract thiếu. LiveScheduleWorkspace.vue 651–656 chỉ lấy E64 hôm nay.|
|Overview|OverviewWorkspace.vue 255–258 gọi nguồn workspace/finance/schedule. OverviewService.cs 17–51 đã có E37. Router 47–52,178–187 có fallback Care nên kết luận KTV hoàn toàn bị chặn là quá rộng. Có thể bị denied khi vào /staff. Chưa xác nhận lỗi session live.|
|Sức khỏe|ChiTietDon.GhiChuSucKhoe và ThuCung.GhiChuDiUng đã tồn tại. BookingPet/CareTaskBookingPet trong contract thiếu hai field. O-006 không thể chỉ render note từ E38 hiện tại, cũng chưa cần đổi schema. CareTasksService lọc theo ngày nhận và giới hạn theo người được gán.|

### Mâu thuẫn cần ghi nhận khi duyệt

- D08/Q08 cũ ghi gộp. Đoạn sau M2-07 thay Q08/T09 rõ ràng, thống nhất E26 và E19. Giữ một hóa đơn hiệu lực, PAID riêng và DONE khi giao. M2-06 cũng thay giới hạn đơn hỗn hợp Q03. D20 có điều kiện Pha 2, chưa bật 0 đêm hay phụ thu 50%.
- M2-04 nói DONE các pet không hủy, BillingSettlementHelper còn kiểm dấu trả pet hủy. Đề xuất giữ kiểm tra vật lý, làm rõ câu chữ trước khi sửa canonical. E47 ghi chưa nhận sớm, code cho một số trường hợp ba pet. Quyết định 1B thay giới hạn này trong thiết kế. Quyết định 2B cụ thể hóa ngoại lệ E49. Cần đồng bộ contract khi triển khai.
- Spec Sprint 3 §R4.3 đếm theo ngày/ca, E27 có một số đếm, code dùng ca nhận. Không suy ra trực nhiều ngày từ số này. R5 và bảng additive ghi BookingPet rộng hơn CareTaskBookingPet ở contract. Chỉ mở rộng projection nội bộ có quyền, không lan sang Public. Spec AC2.5 gọi tracking E07, đoạn projection chi tiết và contract dùng E08. Theo dõi privacy trên route tracking thực tế.
- E34d vừa ghi implemented vừa còn chú thích chờ duyệt. Kiểm quyền SYSTEM_CONFIG trước khi dùng. E37 trả số tổng, không trả danh sách đơn. Không tạo danh sách giả từ số tổng.

## 2. Quyết định và giới hạn

**PO đã duyệt trong phiên** — tạm chặn E13 với mọi đơn có Hotel, giữ Spa có kiểm công suất. Hotel chỉ READY từ ngày trả hoặc khi quầy xác nhận đón sớm, đủ dịch vụ và ảnh hoặc ngoại lệ E52 hợp lệ theo 19B. Duyệt lệnh riêng có audit để quầy chuyển ngay khi server xác minh đủ bằng chứng KTV. E48 vẫn là quyền Admin giao riêng trước quyết toán. Duyệt hướng này chưa đồng nghĩa duyệt tên route, grant hoặc cách lưu bằng chứng.

**PO đã duyệt E47 sau check-in Hotel.** Khách chủ động đón sớm vẫn trả đủ tiền phòng đã đặt theo D07. Chỉ khi tiệm không thể tiếp tục chăm sóc, Admin mới được duyệt E47 có lý do và audit, tính theo số đêm thực tế. Server đếm số lần qua nửa đêm giờ Việt Nam từ check-in đến lúc hủy, tối đa soDemChot. Đặt 3 đêm × 250.000 đ, đón sau 1 đêm thì tiền phòng là 750.000 đ nếu khách chủ động, 250.000 đ nếu tiệm buộc dừng và Admin duyệt E47. Phần Spa khi hủy tính theo bằng chứng đã làm. Không thay đổi chính sách trước check-in.

**Đã có căn cứ duyệt trước** — D04–05, D07, D11, D15, D17, D22–23 và M2 áp dụng theo thứ tự sửa đổi ở trên. §8 ghi quyết định PO. Chi tiết kỹ thuật ở §5 là proposal. S là dưới nửa ngày-người, M khoảng 0,5–1, L khoảng 1–2, tính trong ngân sách từng owner, không cộng lặp theo finding.

|Chủ đề và căn cứ|Phương án đề nghị|Đánh đổi và rủi ro|
|---|---|---|
|MVP, E10/E38 lọc ngày nhận|Tab quầy theo pet với GET riêng, board KTV theo assignment. D05 một suất mỗi pet theo loại phòng.|L, vừa. Query mới tránh quét nhiều trang trên client. Chưa quản lý số phòng vật lý.|
|E13 và D05|Chặn ở server sau replay, FE giải thích. Spa nhiều ca chưa ánh xạ được thì từ chối nguyên đơn, không dồn ca.|S, vừa. Giảm linh hoạt, tránh thay đổi giá và cọc. Không tự hủy đặt lại.|
|D11, D15, E15|Đúng ngày VN, đúng ca APPROVED của người nhận kể cả khi Admin gán. Hồ sơ hết hạn không dùng, không rõ hạn cần xác minh tay.|M, cao. Có thể chặn ca demo thiếu người, cần fixture đúng giờ.|
|E17 và E21|Tách log chăm, bằng chứng hoàn tất, READY và giao. Giữ Spa lẻ gốc hoàn tất khi READY thường, combo theo thành phần, extra theo E21.|L, cao. Lệnh sớm phải chống dùng ảnh cũ, tránh tạo trạng thái pet mới.|
|E47–49, M2|Sau E48, E47 phải còn pet chưa giao và chưa hủy. Admin có thể trả pet hủy khi còn nợ theo 2B.|L, cao. Cần khóa đơn và giữ nguyên công nợ.|
|M2-02/06/07|**PO đã duyệt A**. Quầy được từ chối đơn PENDING (STAFF_REJECTED) dù chưa nhận cọc, nhận thiếu hay đủ. Hoàn 100% thực nhận kể cả sát giờ, không áp phạt hủy muộn. Chỉ Admin xác nhận đã hoàn sau thực chi.|L, cao. Không tạo lệnh 0 đồng hoặc dành hoàn trùng khi retry.|
|E23/26|Giữ INVOICE_CREATE phân bổ cọc bằng công thức server, hiển thị xác nhận trước khi khóa. Không tự cấp INVOICE_COLLECT.|M, cao. Khi cọc phủ toàn bộ, E23 tự PAID nên cần thấy rõ hậu quả.|
|D22 và E38|Hiện dị ứng từ hồ sơ hiện tại, sức khỏe từ lần nhận và cảnh báo khách tách biệt. Giới hạn theo assignment.|M, vừa. Dị ứng không phải snapshot lịch sử, không suy ra an toàn từ null.|
|D11 và R4|Giữ tuần, cho tự rút PENDING, duyệt từng dòng, không đăng ký lại REJECTED ở đợt này. Không sửa lịch sử để tái sử dụng ô.|M, vừa. Chưa giải quyết nhu cầu nộp lại.|
|Ngày nghỉ, quá hạn|D17 giữ chăm giữa kỳ. D05 không tự gia hạn. Quầy đối chiếu pet quá hạn trước nhận cùng loại.|M, cao. Cảnh báo không bảo đảm còn phòng thực, phải dừng nhận nếu không có chỗ.|

## 3. Master traceability

Ký hiệu L là lỗi có đường đi trong source, T là thiếu rule hoặc giao diện, I là cải tiến, Đ là hành vi đúng cần bảo vệ, ? là giả thuyết cần kiểm chứng. Một dòng có thể bao gồm lỗi và giới hạn đúng. Mã AC là tiêu chí kiểm thử, chữ A–F trỏ đến thiết kế bên dưới. P0 bắt buộc, P1 chỉ nhận khi còn sức, P2 tùy chọn, D hoãn. Với dòng có hai mức, phần sau dấu / là phần cắt.

|AC · Finding ID|Loại · rule → giải pháp|Module · mức · phụ thuộc|Điều kiện đạt|
|---|---|---|---|
|01 H-001 H-002 B-001 H-008|L/? D05/07 → chặn Hotel, kiểm slot Spa|A P0 · E13|Đổi 1↔3 hay cùng số đêm đều bị chặn, lịch/cọc/phút/outbox không đổi. Hai đơn Spa tranh suất cuối chỉ một thành công.|
|02 H-003 B-012|L E20/21 → cờ phát sinh, đúng nút|A/C P0 · projection|JSON thật cho hoàn tất extra, không hủy gốc hoặc dòng đã làm. E20 cho mua lại dịch vụ thuộc combo khi xác nhận lần bổ sung và đủ công suất. Cảnh báo trùng, không nhân đôi dòng cũ.|
|03 H-004 B-003 O-021|L/Đ M2-05 → tách hủy trước nhận và đang quyết toán|B/C P0 · E23/49|Toàn hủy có phí tạo được invoice, 0 đồng không tạo rỗng. Giữ lịch sử trên đơn đã đóng. Reset file P2.|
|04 H-005 H-006 H-009 S-007|L/T D11/15 → thống nhất E14–16|A/D P0 · giờ VN|Hôm sau, hồ sơ sai pet/hết hạn, người ngoài ca đều không ghi nhận. Admin không biến người ngoài ca thành hợp lệ.|
|05 H-007 H-010 B-010|L/T D07 → đổi ca READY trước khóa, kiểm bằng chứng đón sớm|A/B P0 · E16/17|Xong Spa ngày 1/3 vẫn chăm được. Không có xác nhận sớm thì READY bị chặn. Không giảm giá. UI miễn trễ P1.|
|06 H-011 H-014 S-012|T D05 → tách lưu trú thực và suất bán|A P0 · GET|Nhận hôm qua vẫn thấy hôm nay, quá hạn và hủy chờ trả còn hiện, giao xong biến mất khỏi danh sách đang ở.|
|07 H-012|I E03 → giải thích hết chỗ|C P2 · availability|Lỗi hết phòng không hiện như danh sách trống hay cho submit.|
|08 H-013 B-009|T E47/48/49 → khóa theo đơn|B P0 · A|A đã giao sớm, Admin được hủy B nếu còn C. Hủy B và C đồng thời chỉ một thành công. Admin trả B trước thu có audit, nợ giữ nguyên.|
|09 H-015 B-005|L E47 → server tính đêm|A/B P0 · check-in|Khách tự đón không được dùng E47 để giảm tiền phòng. Tiệm buộc dừng sau hai đêm, Admin duyệt thì server từ chối 0 đêm. Combo dở chỉ tính phần có dấu.|
|10 H-016 S-013|Đ/T D17 → tách nhận và trực|A/D P0 / P1 · holiday|Nghỉ giữa kỳ vẫn ghi log, không nhận/trả theo lịch nghỉ mới. Cảnh báo slot lệch P1.|
|11 H-017 O-007|I E18 → tác giả và hạn|C P1 · E38|Hiện giờ VN, tác giả, ưu tiên trễ có hạn thật, không dùng hạn ca nhận cho ngày trả.|
|12 B-002 B-006|L M2-02 → lệnh bất biến|B P0 · E12/42/45|Cọc yêu cầu 300.000 đ, thực nhận 0, 200.000 hoặc 300.000 đ. Quầy từ chối trước giờ hẹn 15 phút đều thành công, tổng dành hoàn bằng thực nhận. Retry không tăng tổng. Lệnh 100 và 155 riêng biệt, xác nhận lệnh đầu chỉ ghi 100.|
|13 B-004 O-016 O-017|T M2 → chỉ dẫn và ghi đúng phương thức|B/C P0 ghi tiền / P1 hướng dẫn · E42|Thiếu tiền không đổi hạn. Không hiện tài khoản giả hay hứa webhook. Tiền muộn đi đối soát.|
|14 B-007|L M2-05 → guard phí|B P0 · E22/23|Phí 20 chưa xử lý ngăn đóng trước nhận. Không lập mới trên đơn đã đóng.|
|15 B-008 O-015|I E26 → tính tiền thối và dư nợ|B P0 · snapshot|Đưa 500 nợ 420 hiển thị trả 80. PAID nợ hiện tại 0, snapshot 420 giữ nguyên.|
|16 B-011 B-013|T M2-02 → chứng từ và đối soát|B P0 / P1 lịch sử · E26/42/46|Thiếu ngân hàng hoặc mã khi chuyển khoản trả 400. Thử cùng chứng từ qua hai route đồng thời theo 13A. Một Admin phụ trách chi.|
|17 O-001 O-003 O-004 O-009 O-020 O-022|L/I → giữ ngữ cảnh và lỗi|C P0 / P1 · E10|Duyệt ở trang 2 giữ bộ lọc. Form pet 3 mở đúng chỗ. Một alert và lỗi tại trường P1.|
|18 O-002 O-005 O-006|L/T → focus, nút rõ, dữ liệu an toàn|C P0 · A/E38|390px mở việc thấy đúng pet, không PAUSE mặc định, null khác không dị ứng.|
|19 O-008 S-002|L/? → theo grant, nguồn live|D/E P0 / P1 · E37|KTV vào Care không denied, không gọi finance. Quầy không thấy doanh thu. Link lọc P1.|
|20 O-010 O-011|I → tách thao tác nguy hiểm|C P0 / P1 · B|Thu hồi không cạnh Thu tiền. Hủy dialog không POST. Thay toàn bộ prompt P1.|
|21 O-012 O-013 O-018 O-019|I → footer và nhãn|C P2 · E08|Nhãn Việt đúng enum, footer không che input, card không lặp thông tin.|
|22 O-014|Đ/I → giữ mặc định PENDING, ghi rõ phạm vi tìm|C P2 / D · E10|Không gắn nhãn tìm toàn hệ thống cho kết quả trong trang. Search server hoãn.|
|23 S-001|L E28 liên quan → cancel riêng|D P0 · E|Chính chủ rút một lần, replay được, người khác 403, đã duyệt 409 cho self.|
|24 S-003 S-008|L/T R4 → slot theo khoảng, phân biệt tải với guard|D P0 / P1 · E27/34d|Không có dữ liệu hiện chưa rõ. Ca mai có slot mở thiếu người báo đúng khi có quyền. Không rút ca phá assignment.|
|25 S-004 S-005 S-006|I D11 → tuần mở, ca hiện tại|D P1 · E27/28|Đổi tuần không mất ca hiện tại, ngoài cửa sổ không gửi, cũ thu gọn.|
|26 S-009|T → giữ REJECTED|D D · unique|Ô bị từ chối có giải thích, không xóa lịch sử để nộp lại.|
|27 S-010 S-011 S-014|I → focus mobile, giữ URL|D P1 / P2 · E|Chọn ô thấy panel, link cũ hoạt động. Gộp bảng và đổi tên URL hoãn.|
|28 S-015|? → kiểm timezone runtime|F P2 · môi trường|Cùng instant cho cùng ngày VN trên môi trường hỗ trợ, chỉ sửa khi tái hiện.|

## 4. Thiết kế module và giao diện giữa các phần

### A · Hotel Management — AC01–06, 09–11

Quầy BOOKING_APPROVE vào Booking → Lưu trú → chọn pet → E10b mở cùng dialog theo maDon, focus maChiTietDon. Tab mặc định Đang ở, cạnh đó Nhận hôm nay, Trả hôm nay, Quá hạn. Một dòng mỗi pet, không nhân bản theo dịch vụ. Thời gian dùng Asia/Ho_Chi_Minh qua TimeProvider. Ngày dự kiến lấy từ lịch booking, không suy từ mocCuoiCa. Không màn sơ đồ phòng, khóa số chuồng, tự kéo dài kỳ hay sinh công việc mỗi đêm.

~~~text
PENDING → CONFIRMED → IN_PROGRESS (pet đầu check-in) → kết thúc theo B
NOT_ARRIVED → WAITING → IN_PROGRESS ⇄ PAUSED
                           ↓ đủ điều kiện
                          READY → DONE (E19 hoặc E48)
trước DONE → CANCELLED (E47 nếu hợp lệ) → ghi traLaiAt (E49 nếu còn giữ)
E16 đổi người và E18 ghi log không đổi trạng thái
~~~

- E03 chỉ tư vấn. E04/E05 kiểm lại từng đêm [nhận,trả) dưới khóa loại phòng theo ID ổn định trong transaction. PENDING còn hiệu lực giữ chỗ. Một pet Hotel giữ một suất, Spa thêm không tăng phòng. Phòng 2 suất, đêm giữa đã đủ thì từ chối cả kỳ, không giữ lẻ. Hotel thuần không trừ Spa. Spa đặt sẵn theo ca, giữ suất pet và phút, E20 ở ngày sau theo ca thực, không trừ ngày cũ. E13 Spa kiểm cả suất/phút dưới khóa slot cũ và mới có thứ tự, đọc lại sau khóa. Giữ nguyên khi lỗi.
- E15 chặn lệch ngày VN. Spa và đơn kết hợp phải đúng ca đã đặt hoặc dời hợp lệ trước nhận, E13 vẫn khóa đơn có Hotel. Hotel thuần cho phép khác ca khi mở nhận và có người trực. Thiếu hạn phải xác minh tay kèm lý do. E15 đối chiếu ngày nhận, policy snapshot, cân, giá khách đồng ý, ảnh và ca. Hạn giấy bằng ngày nhận còn hợp lệ theo đề xuất. Hồ sơ ngày tiêm tương lai hoặc hết hạn không thay được xác nhận hợp lệ. Quầy chọn từ E14, server kiểm lại E15/E16. KTV chủ động ghi trước khi hết ca, không bắt buộc số log mỗi ngày. Dùng E18 tình trạng, giờ ăn, phần còn lại. Quầy chuyển E16 sang KTV đang trực. KTV mới thấy log và tác giả, người cũ mất quyền request tiếp. Không chuyển PAUSED khi chỉ đổi người. READY qua ca cho đổi trước khóa như API, sau khóa quầy theo dõi giao, không chỉnh invoice.
- E38 **bỏ filter ngày** ở chế độ việc đang giữ, phân trang theo contract. S-012 là dùng sai mục đích bộ lọc ngày nhận. Không sửa nghĩa E38. Pet hủy chờ trả chỉ ở tab quầy. Ngày trả tính theo lịch VN, quá hạn từ ngày kế tiếp khi còn ở. Sau mốc trả, calculator không tự giữ đêm tiếp. Cảnh báo quầy và kiểm tra thực địa trước nhận, không hứa ngăn bán trùng do lưu quá hạn trên kênh public.
- E17 READY thường khi IN_PROGRESS, đủ việc, ảnh thành phẩm hoặc E52 hợp lệ theo contract. Hotel trước ngày trả cần luồng sớm bên dưới. Hoàn thành Spa ngày đầu ghi log, E61 cho từng phần combo, E21 COMPLETE cho extra lẻ. Không dùng READY làm dấu hoàn tất Spa giữa kỳ. Nếu khách muốn rời khi Spa chưa làm, không tự đánh dấu xong, chuyển Admin xử lý theo chính sách hủy đã duyệt.
- TV1 cung cấp projection lưu trú và điều kiện theo ngày cho TV4. TV3 sở hữu bằng chứng Care và E16. Khi rollback ẩn tab mới, mở Booking/E38 không lọc ngày, giữ chặn E13. Không fallback về READY sớm vô điều kiện. Nếu mất truy vết người đang giữ pet thì ngừng demo Hotel.

### B · Billing, Invoice và Checkout — AC03, 05, 08–09, 12–16, 20

Quầy xem các dòng dịch vụ, số đêm, phụ phí và cọc → xác nhận khóa → thu tiền nếu còn thiếu → đối chiếu người nhận từng pet. Admin xử lý ngoại lệ và hoàn ở LiveDepositsRefundsWorkspace. Không tách hóa đơn, không thanh toán từng đợt hay sửa PAID.

~~~text
chưa invoice → E23 → UNPAID → E26 → PAID → E19 từng READY → DONE
                 ↘ đủ cọc → PAID
UNPAID → E25 REVOKED → E23 mã mới liên kết bản cũ
tiền cần hoàn → CHO_HOAN → E45 sau thực chi → DA_HOAN
toàn hủy sau nhận → IN_PROGRESS → hết nợ, xử lý cọc, trả đủ → CANCELLED
~~~

- Tổng T = Σ dòng Spa/Combo theo giá chốt và hệ số size đúng một lần + Σ giá phòng snapshot × đêm tính + extra đã tính riêng + phí còn hiệu lực. Không cộng lại thành phần trong combo hoàn tất. Combo hủy dở tính giá lẻ snapshot của phần có bằng chứng. Cọc yêu cầu khi áp dụng = 30% phần đặt ban đầu toàn đơn gồm Spa và phòng, không tính lại vì cân hay extra. Giữ quy tắc làm tròn server.
- R là tổng thực nhận cọc, H tổng mọi lệnh hoàn kể cả đã trả, F phần đã hoàn trong H, G khoản giữ hợp lệ. Khi lập mới K = min(T, R − H − G), với R ≥ H + G. Còn thu C = T − K. Bất biến K + G + H ≤ R, 0 ≤ F ≤ H. Không trừ F lần hai. T = 0 không lập rỗng. T > 0 và C = 0 xác nhận phân bổ rồi E23 PAID, không tạo E26 số 0. Ví dụ phòng 250k × 2 + Spa 100k = 600k, R = 180k, C = 420k. Đưa 500k, trả 80k có chứng cứ. Sai 1 đồng trả 409 AMOUNT_MISMATCH và giữ UNPAID.
- E23 khóa khi mọi pet còn hiệu lực READY/DONE và phần hủy đã tính, kể cả chỉ còn phần hủy có tiền. E22 phí trước khi hủy cuối chưa nhận phải xử lý bằng E22c có lý do trước khi đóng, không tự xóa. Chặn lệnh tạo mới trên booking terminal, giữ replay. E25 chỉ khi UNPAID, giải phóng phân bổ một lần, không xóa dòng. E26 chuyển khoản thu đúng C, không tính tiền thối. Sau PAID hiển thị “Còn nợ 0” dù conPhaiTra gốc vẫn dương. Đón trễ thêm phí trước khóa, nếu đã UNPAID cần thu hồi hợp lệ trước. Sau PAID dùng E59 miễn có lý do và audit, không truy thu.
- E48 Admin duyệt kèm lý do và giao READY khi còn pet thật, khóa booking và đếm lại. Không dùng E48 để đánh dấu READY. Sau E48, E47 chỉ hợp lệ nếu sau hủy vẫn còn ít nhất một pet chưa giao và chưa hủy. E47 và E48 dùng chung khóa booking, đọc lại toàn bộ pet trước ghi. E49 giữ CANCELLED, ghi trả một lần. Khi còn nợ, chỉ Admin có PET_HANDOVER và lý do mới được giao ngoại lệ. Ghi audit actor, thời điểm, pet, đơn, lý do và số còn phải quyết toán, giữ nguyên dòng phí. Không tự PAID hay đóng đơn. Quầy thường vẫn cần quyết toán. Có pet không hủy thì chỉ COMPLETED sau PAID, tất cả pet đó DONE và đã trả pet hủy đang giữ. Kiểm lại mỗi khi E19/E45/E49 hoặc E23 zero due thay điều kiện.
- E42 ghi nhận thực, không tin giờ client để hồi sinh giữ chỗ. Chưa đủ không đổi deadline. E12 STAFF_REJECTED tách khỏi cutoff khách hủy. Khách hủy đúng 2h trở lên hoàn, dưới 2h theo quyền Admin và no-show áp chính sách giữ. Dư do E47 quyết toán toàn đơn trước khi hoàn. Ghi khoản mới sau hủy dưới khóa booking/cọc, giữ G đã xác định trước receipt, chỉ dành phần mới đủ điều kiện. Tạo lệnh mới với requestId duy nhất, không tăng lệnh cũ. HoanCocConfiguration có unique RequestId, cần test hai lệnh trên cùng cọc. E44 không dành trùng. E45 kiểm ID, trạng thái, chứng từ và quyền dưới khóa. Một Admin chịu trách nhiệm chi bên ngoài. Hai giao dịch ngân hàng thực không được bảo vệ chỉ bằng idempotency HTTP.
- TV2 sở hữu InvoiceService, DepositService, DepositAccounting, BillingSettlementHelper, HandoverService và UI hóa đơn/hoàn. TV1 sở hữu BookingManagementService gọi cùng logic cọc khi E12. Regression tập trung E70 phân biệt doanh thu PAID và hoàn thực, receipt muộn sau hủy, double-submit, thu hồi cạnh tranh thu. Rollback dừng ghi nhánh lỗi, đối soát từng mã, không hoàn tác tiền thật hay ghi đè PAID.

### C · Quầy và KTV — AC02–07, 11, 13, 15, 17–22

TV4 giữ LiveBookingWorkspace → LiveSpaBookingDetail → LiveBookingFeesPanel và LiveSpaInvoice của TV2. Một dialog, header mã đơn, khách, lịch và số pet, tiếp theo là hành động hợp lệ theo grant. Từng article pet chỉ mở một form, giữ dữ liệu khi validate lỗi. Action hủy tách vào menu cần lý do. Không dựng trang chi tiết mới.

~~~text
danh sách → chi tiết → chọn pet → form inline → đang gửi → đọc lại → giữ bộ lọc
                                        ↘ chưa rõ kết quả → thử lại cùng requestId
CareBoard → chọn CarePetCard → focus chi tiết → START / RESUME / ghi log / READY
~~~

- Sau ghi, cập nhật theo ID và reload trang với filter ban đầu. Nếu hết trang lùi một trang hợp lệ. Đơn rời filter báo rõ, giữ chi tiết qua E10b khi còn thao tác, không mở nhầm pet. Không suy COMPLETED chỉ từ danh sách con. LiveSpaCareTasks dùng scroll và focus trước, hoãn Drawer. PAUSE cần lý do, không mặc định. Phân biệt “Đã xong Spa” trong nhật ký với “Sẵn sàng trả”. Ảnh lỗi không báo thành công, giữ nội dung và hỗ trợ retry.
- KTV thấy tên pet, loại, tình trạng lông, ghi chú sức khỏe lúc nhận, dị ứng hồ sơ, nhãn rủi ro khách theo D22, việc chưa xong, phòng, người phụ trách, hạn phù hợp và log. Null ghi “Chưa ghi nhận”, không diễn giải “Không dị ứng”. Không đặt mã tracking hoặc nút sao chép làm thông tin nhận dạng chính. Không lộ ghi chú trên tracking Public.
- Customer giữ form và tracking hiện tại. Nếu thêm P1, hiện mức cọc ước tính trước gửi, số chính thức và hạn sau đặt, cách liên hệ quầy đã cấu hình, điều kiện hoàn. Không bật thanh toán tự động. Rollback layout vẫn giữ nút COMPLETE, guard hóa đơn, quyền và đường mở việc.

### D · Scheduling và Staff Workspace — AC04, 06, 10, 19, 23–27

TV3 giữ WorkScheduleController/Service, LiveScheduleWorkspace và AdminRosterMatrix. Nhân viên xem tuần của mình, chọn ca mở → E28 → rút PENDING nếu cần. Admin xem hàng chờ theo ngày/ca → E29 duyệt hoặc từ chối → E55 điều chuyển có lý do. Không publish riêng, không bulk approve, không tự gán KTV.

~~~text
ô trống → PENDING → APPROVED → điều chuyển có kiểm tra
              ↓          ↘ Admin hủy có guard
           REJECTED
PENDING → tự rút → ô trống nếu đợt còn mở
~~~

- GET /api/internal/shift-windows + E27 cho khoảng tuần, staff bỏ hẳn maNhanVien. E28 chỉ trong đợt bao gồm hai biên, đúng ngày, không chồng ca. E29/E55 có thể sau khi đóng. APPROVED là công bố. Cho tự rút PENDING chính mình kể cả sau đóng đợt. Giữ REJECTED. Khi rút cạnh tranh duyệt, khóa EmployeeScheduleLock, đọc mới, chỉ một thắng. Xác minh quyền trước replay và quyền sở hữu dưới khóa. Không nới toàn bộ ExecuteMutationAsync.
- E27 một request cho 14 ngày. Số pet theo ca nhận không chứng minh còn được rút ca. WorkScheduleService 313–320 còn chặn ca tương lai khi giữ Hotel, có thể quá rộng. Giữ guard bảo thủ khi chưa có lịch trực riêng, chỉ dẫn chuyển người trước. Kiểm thử rút/đổi không làm thiếu phút hoặc bỏ pet. Không gán tất cả pet đang ở vào mọi ca.
- Nếu có SYSTEM_CONFIG dùng E34d một khoảng, ghép theo ngày + maCa với roster. Slot mở có nhu cầu nhưng thiếu KTV hợp lệ thì cảnh báo. Nếu chưa biết grant KTV chỉ ghi số đăng ký APPROVED, không khẳng định đủ năng lực. Thiếu quyền, slot chưa tạo hay lỗi nguồn hiện “Chưa đủ dữ liệu”, không gọi E64 từng ngày. Ngày nghỉ đóng tiếp nhận không xóa trực. P1 hiển thị ca hiện tại độc lập tuần đang xem, ẩn kỳ cũ mặc định, mobile focus panel.
- Rollback về lịch tuần chỉ đọc khi lỗi ghi. Giữ guard và link trực tiếp, không bật mock. Trường hợp thiếu dữ liệu ẩn kết luận đủ/thiếu.


### E · Shared UI, routing và permission — AC17–20, 23–24, 27

TV4 sở hữu router, permissions.js, OverviewWorkspace và điểm nối adapter chung. Không đổi role/grant trong DB. Vue route chỉ quyết định điều hướng, mọi API xác minh grant hiện hành và phạm vi object ở server. Không dùng role để giả lập quyền bị thiếu.

~~~text
đăng nhập → session hợp lệ → chọn trang theo grant → tải live → dữ liệu / retry
           ↘ hết phiên → login        ↘ 403 → trang hợp lệ, không lặp
~~~

|Actor|Đường vào và dữ liệu tối thiểu|Giới hạn|
|---|---|---|
|Quầy|BOOKING_APPROVE → /staff/overview E37 → /staff/bookings E10. CHECKIN_PERFORM E14–16, PET_HANDOVER E19/49.|BOOKING_READ có thể rộng hơn E37. Không gọi E37 chỉ vì có quyền lookup. Không render doanh thu khi null.|
|KTV|CARE_UPDATE → /staff/care-tasks E38, E17/21/61 theo assignment. PHOTO_UPLOAD cho E18. SCHEDULE_REGISTER → /staff/dashboard.|Không gọi E10/E37 để bù DTO. Nếu chỉ có quyền lịch thì vào lịch.|
|Admin|/admin/overview khi được E37, lịch với SCHEDULE_APPROVE, cấu hình với SYSTEM_CONFIG, hoàn DEPOSIT_REFUND, E47 PET_CANCEL_LINE, E48 EARLY_HANDOVER_APPROVE.|Mỗi thao tác kiểm grant, role bổ sung theo contract. Không giả định mọi Admin đủ quyền.|
|Khách|E04 đặt, E08 tracking theo pair.|Không có note nội bộ, risk, danh sách ca nhân viên hay audit.|

Giữ /staff/schedule alias và guard URL nhập tay. Chọn home dùng chung cho login và /staff, fallback settings nếu không có màn hợp lệ. E37 map ngay, soDonCho, soPetTrongTiem, soPetSanSang và doanhThu. Tiền là tổng PAID theo kỳ, các đếm là hiện tại. Chỉ link bộ lọc hỗ trợ thật, không gán READY của pet cho trạng thái booking. API live đi qua services/api/*Service.js, mapping adapter rõ ràng, không fallback mock khi lỗi. Rollback bỏ widget lỗi, giữ link hợp lệ.

### F · Test và fixture — tất cả AC

TV1 giữ bộ dữ liệu mẫu dùng chung, mỗi owner chịu test phần mình. Tái dùng PostgresWebApplicationFactory, WebApplicationFactory<Program>, Sprint2HotelComboFlowTests, test endpoint hiện có và Vitest. Không clone DB runtime, không yêu cầu seeder hay framework e2e mới.

~~~text
DB test riêng → clock cố định → dựng qua flow hợp lệ → snapshot trước
→ action/replay/race → đọc lại bằng context khác → so ledger/quyền → bỏ môi trường test
~~~

|Matrix|Biến thể và oracle|
|---|---|
|QA01–04|Spa PENDING → nhận → START → READY, thiếu cả ảnh lẫn ngoại lệ không chuyển, E52 sai pet bị chặn. Dùng JSON thực đã khử thông tin nhạy cảm kiểm nút Care.|
|QA05–07|UNPAID, thu hồi/tạo lại, PAID chưa DONE, E19 rồi COMPLETED. Hai request khác key thu cùng invoice chỉ một ghi.|
|QA08–11|Hai đêm qua ngày nghỉ, đổi người ngày hai, hôm trả và trễ. Thêm Spa đặt sẵn và extra. Kiểm từng đêm, số phút, log, bằng chứng sớm sai pet/cũ và mất quyền sau chuyển.|
|QA12|Sau E48 thử E47 cạnh tranh theo AC08. E49 còn nợ kiểm quầy 403 khi xin ngoại lệ, Admin thiếu lý do 400, đủ điều kiện ghi một lần kể cả replay. Kiểm toàn hủy phí dương/0 và trạng thái cha.|
|QA13–15|Cọc thiếu, đủ, dư, cutoff 2h, hết hạn, từ chối, tiền muộn 100 + 155. Với cả hủy muộn và no-show, giữ hợp lệ 300.000 đ rồi nhận thêm 200.000 đ thì R = 500.000, G = 300.000, H = 200.000, F = 0 trước thực chi. Sau E45, F = 200.000. Replay E42/E45 không tăng tổng, E70 chỉ ghi hoàn một lần.|
|QA16–17|Hai nhân viên khác quyền, đợt đóng đúng biên, duyệt/rút cùng lúc, thiếu ca hôm sau, qua nửa đêm VN.|
|QA18|E37 theo quyền và E70 theo kỳ, phân biệt invoice PAID với giao pet và thời điểm hoàn.|

Dùng TimeProvider test riêng, không thay đồng hồ production. DB/schema test cô lập theo người chạy, không dùng chung Neon demo. Race cần PostgreSQL thật, hai context và điểm đồng bộ trước ghi. Không tính test bị skip/no-op là đạt. Media test dùng stub riêng và kiểm HTTP 403 ngoài assignment. 503, timeout sau ghi, rollback transaction, lỗi upload và retry cùng key phải không nhân đôi log, tiền, email hoặc slot. Fixture lỗi dừng suite, không chạy lại bằng quyền Admin để né lỗi. Chưa chạy trong phiên thiết kế.

Gate đề xuất khi có code gồm dotnet test backend/PetSpa.sln với PostgreSQL test, npm test và npm run build trong frontend, smoke live bốn vai trò ở 1366×768 và 390×844. Ghi SHA, kết quả, test bị bỏ qua, ảnh đã che dữ liệu. Chỉ GO khi toàn bộ P0 đạt và diễn tập qua ca, ảnh, cọc, giao, hủy, đối chiếu phòng không cần sửa DB.

## 5. Proposal contract cần duyệt

Tên mới dưới đây là đề xuất, không tự cấp mã E. Giữ envelope, ID và định dạng thời gian dự án. Các command có requestId, kiểm quyền hiện hành trước replay, cùng key và payload trả kết quả cũ, khác payload 409 IDEMPOTENCY_CONFLICT. Khóa cùng booking trước khi đánh giá lại trạng thái, audit và ghi cùng transaction. 400 VALIDATION_FAILED theo field, 403 FORBIDDEN, 404 NOT_FOUND theo scope, 409 INVALID_TRANSITION cho state, 503 TEMPORARY_FAILURE cho lỗi tạm. GET không tạo dữ liệu. Bắt buộc xUnit WebApplicationFactory cho mọi route thêm hoặc thay đổi.

|Giao diện|Dữ liệu và điều kiện|Tương thích / lỗi|
|---|---|---|
|GET /api/internal/hotel-stays?nhom=DANG_O&page=1&pageSize=20|BOOKING_APPROVE. nhom = DANG_O, NHAN_HOM_NAY, TRA_HOM_NAY, QUA_HAN. Page theo convention E10a, item gồm maDon, maChiTietDon, tenThuCung, tenLoaiPhong, ngayNhan, ngayTra, checkInAt?, trangThai, tenNhanVienPhuTrach?, choTraLai, quaHan.|Route mới 200, nhóm sai 400. Không đổi E10. Đang ở khi đã nhận, chưa banGiaoAt và chưa traLaiAt. Nhận hôm nay chỉ pet chưa nhận đơn đủ điều kiện, trả hôm nay và quá hạn lọc pet còn ở. Sort quá hạn, ngày trả, ID.|
|E10b và E38 nội bộ|OrderService.laPhatSinh bool. E38 thêm ghiChuDiUng?, ghiChuSucKhoe?, ngayTraHotel?. E10b thêm soDemChot?, checkInAt?, maBangChungSanSang? cho từng pet.|Additive. Không trả qua Public hoặc dùng DTO chung làm rò field. Thiếu cờ không suy từ tên. Client đọc lại sau mutation trả DTO hẹp.|
|E18 POST /api/internal/booking-pets/{id}/care-logs|Đề xuất thêm xacNhanHoanTatSom?:bool mặc định false. Nhánh true cần PHOTO_UPLOAD và CARE_UPDATE, đúng KTV đang trực, IN_PROGRESS, ảnh thành phẩm mới hoặc maNgoaiLeAnh trỏ E52 hợp lệ đúng pet, combo/extra xong. KTV xác nhận các dòng Spa lẻ gốc đã làm, server ghi HOAN_TAT và dấu giờ cho chúng cùng log loại CARE_EARLY_PROOF, trả CareLog 201.|Không nhận URL client, không parse nội dung tự do. Ghi liên kết log và E52 trong audit cùng transaction. Log có object_path hoặc ghiChu do server tạo khi miễn ảnh, loại dưới 40 ký tự phù hợp NhatKyChamSocConfiguration. Trước khi duyệt cần test mọi projection và constraint. Log thường không đủ làm bằng chứng.|
|POST /api/internal/booking-pets/{id}/early-ready|Đề xuất CHECKIN_PERFORM + BOOKING_APPROVE. Body requestId, maNhatKy, lyDo bắt buộc. 200 BookingPet. Kiểm pet Hotel trước ngày trả, đang IN_PROGRESS, chưa invoice, đúng bằng chứng mới nhất của KTV đang gán, ảnh tồn tại hoặc server kiểm lại E52 gắn log, đúng pet và Admin duyệt, mọi dòng hiệu lực đã xong. Ghi READY, ReadyAt, actor, lý do, ID log trong audit.|Không gọi E48, không giao, không đổi giá. 409 nếu có thay đổi công việc/assignment sau chứng cứ, đã hủy, PAUSED hoặc READY. Kiểm thời điểm log so với thay đổi pet/dòng và audit, không xác định được thì cần bằng chứng mới. 19B chỉ miễn ảnh, vẫn cần log xác nhận của KTV. Test cả ảnh thật, miễn hợp lệ, thiếu cả hai, E52 sai pet và log cũ.|
|E13 POST /api/internal/bookings/{id}/reschedule|BOOKING_RESCHEDULE, Reschedule giữ nguyên. Chặn mọi đơn có Hotel và Spa nhiều ca không ánh xạ được.|409 INVALID_TRANSITION có thông báo rõ. Thiếu suất/phút 409 CAPACITY_EXCEEDED. Thay đổi hành vi cần cập nhật client.|
|E15/16/17, E47|E15 thêm lyDoXacMinh bắt buộc khi giấy thiếu hạn, lưu audit. E47 dùng PetCancel.lyDo bắt buộc, sau nhận Hotel cần Admin xác nhận tiệm buộc dừng, ghi audit. Assignment ngoài ca 409 ASSIGNMENT_UNAVAILABLE.|E47 đối chiếu soDemDaO server. 409 nếu sai ngày/ca, sai đêm, READY sớm trái phép hoặc vi phạm 1B.|
|POST /api/internal/booking-pets/{id}/return-cancelled E49|Mở rộng Command thêm traTruocQuyetToan?:bool mặc định false, lyDo? bắt buộc khi true. Admin + PET_HANDOVER cho nhánh true. 200 BookingPet.|Giữ guard cũ nếu false. 403 sai quyền, 400 thiếu lý do, 409 sai trạng thái. Không thay invoice.|
|E23/25/26, E42/44/45|BANK_TRANSFER bắt buộc nganHang và mã tại E26 (Collect thêm nganHang, dùng thamChieu làm mã) và E42 (ReceiptCreate.maGiaoDich). Lưu GiaoDichThu.NganHang và MaGiaoDich. CASH không đổi. E45 hiển thị từng lệnh riêng.|Cần đồng bộ client vì siết validation. Thiếu trường 400, sai tiền 409 AMOUNT_MISMATCH. Đề xuất 409 DUPLICATE_TRANSACTION khi trùng chứng từ khác requestId. Kiểm replay trước chống trùng.|
|GET /api/internal/shift-windows và POST /api/internal/shift-registrations/{id}/cancel|Ghi nhận route controller đã có. GET SCHEDULE_REGISTER → ShiftWindow[]. POST requestId, lyDo? → 200 ShiftRegistration snapshot trước khi xóa. Self SCHEDULE_REGISTER chỉ PENDING chính mình. Admin SCHEDULE_APPROVE theo guard.|Bổ sung contract thiếu, không thêm route trùng. Duyệt đồng thời có thể 404 nếu bản ghi đã rút hoặc 409 nếu đã duyệt. Không tạo state CANCELLED cho ca.|

Query tab quầy dùng AsNoTracking, filter và phân trang trước projection, giới hạn 100, không lấy log/ảnh hay gọi một lần mỗi dòng. E38 ký media sau phân quyền. Không thêm index nếu chưa đo. Cấm ghi nội dung nhạy cảm vào telemetry. Đánh giá tải theo số query, không giả định đã đạt mục tiêu paint roster <300 ms từ AC4.5.


## 6. Wireframe và quy tắc tương tác

Giữ token và cách trình bày hiện có của Booking, CareBoard và lịch. Ngoặc vuông là action, dấu * đánh dấu primary theo trạng thái. Dùng chữ kèm màu. Desktop 1366×768 ưu tiên bảng ngắn, mobile 390×844 một cột, không ép lịch tháng vào chiều ngang.

~~~text
Màn                    Desktop                                  Mobile
Quầy / Lưu trú         Đơn | Lưu trú  [Đang ở] [Trả] [Quá hạn]   Lưu trú [Đang ở ▾]
                       Pet   Phòng   Trả   KTV    Việc tiếp      Mít · Tiêu chuẩn
                       Mít   TC      22/12 An     [Mở đơn*]      Trả 22/12 · An [Mở*]

Chi tiết               #42 · Lan · 2 pet · nhận hôm nay   [×]   #42 · 2 pet       [×]
                       Mít  [Tiếp nhận*]  [Khác]                 Mít [Tiếp nhận*]
                         Cân | Giấy | KTV | Ảnh | [Lưu*]         Cân / Giấy / KTV / Ảnh
                       Bông    Đang chăm · An                    [Lưu*] [Quay lại]
                       Phí và hóa đơn ▸     Bàn giao ▸           Bông · Đang chăm

KTV                    Chờ | Đang làm | Tạm dừng | Sẵn sàng     [Đang làm ▾] Mít
                       Mít → Dị ứng · Sức khỏe · Hạn trả         Dị ứng / Sức khỏe
                       Việc còn lại | Log giờ và người ghi       Việc còn lại · Log
                       [Ghi log*] [Tạm dừng] [Chuẩn bị trả]      [Ghi log*] [Khác]

Hóa đơn                Dòng tiền            Tổng 600 · Cọc 180   Tổng 600 · Cọc 180
(nghìn đồng)           Phí [Xem]            Còn thu 420          Còn thu 420
                       Khách đưa 500        Trả 80 [Thu 420*]    Đưa 500 · Trả 80
                       Thao tác khác ▸ Thu hồi                   [Thu 420*] [Khác]
                       PAID → Mít [Bàn giao*]                    Đã thu [Bàn giao*]

Admin hoàn             Mã | Cọc | Số tiền | Trạng thái           #R1 · Chờ hoàn 100
                       R1  C1   100  [Đối chiếu*]                [Đối chiếu*]
                       R2  C1   155  Chờ hoàn                    #R2 · Chờ hoàn 155

Lịch nhân viên         Ca hiện tại · Kỳ mở   [‹ Tuần ›]          [Ngày ▾] · Kỳ mở
                       Ca | T2 | T3 | T4 …   Ô chọn → [Đăng ký*] Sáng [Đăng ký*]
                       PENDING [Rút yêu cầu]                     Chiều · Chờ [Rút]

Lịch Admin             Tuần | Chờ duyệt | Thiếu dữ liệu          [Ngày ▾] [Chờ duyệt]
                       Ngày · Ca · Người · Tải | [Duyệt*] [⋯]    An · Sáng [Duyệt*] [⋯]

Overview               Chờ duyệt | Trong tiệm | Sẵn sàng        Chờ duyệt [Xem*]
                       Doanh thu theo kỳ chỉ khi được phép       Trong tiệm / Sẵn sàng
Khách                  Pet + lịch | Tạm tính · Cọc [Đặt*]        Pet / Lịch / Cọc [Đặt*]
~~~

- Primary thay theo bước, khi form mở chỉ còn Lưu là primary. Hành động phụ gồm tải lại, xem log, đổi người. Hủy pet, từ chối, rút ca và thu hồi đặt xa nút thu/giao. Dùng ConfirmReasonDialog khi cần lý do. Dialog chi tiết → form inline → tối đa một xác nhận, không chồng form khác. Trước E23 hiện tổng, cọc dự kiến và khả năng tự PAID. Trước E45 nhắc chỉ xác nhận sau thực chi. Quầy đón sớm thấy “Giữ đủ tiền phòng” và tên người xác nhận.
- Loading giữ khung và aria-busy. Empty phân biệt không có kết quả, không có ca và thiếu quyền. Error một role=alert, gắn lỗi trường bằng aria-describedby, giữ input. Disabled kèm lý do thấy được ngay. Success qua aria-live polite, đọc lại server. Gửi chưa rõ kết quả dùng useSpaCommand cùng requestId, khóa thao tác xung đột. Không tự gửi lại khi đổi payload.
- Tab theo thứ tự đọc, Enter/Space kích hoạt, Esc đóng lớp trên khi an toàn, focus trả về nút gọi hoặc hàng kế. Focus tiêu đề khi mở chi tiết trên mobile, không che bởi footer, vùng chạm mục tiêu 44px. Không phụ thuộc hover, màu hoặc animation. Kiểm zoom 200%, tên dài, ảnh hỏng và bàn phím ảo.

## 7. Phụ thuộc, ownership và ngân sách

~~~text
F (clock, role, JSON thật) ───────→ A, B, C, D, E
D (ca APPROVED) → A (E15/16, Care) → B (quyết toán và giao)
A (ở thực, dấu hoàn tất) + B (invoice, trả pet) → C (hành động quầy/KTV)
E (routing, grant, adapter) → C và D
A + B + C + D + E → F (đối soát end-to-end)
~~~

Ownership đề xuất, chưa phải phân công đã duyệt. Một người ghi mỗi file chung. Người dùng interface gửi mẫu JSON và ca lỗi cho owner, không tự sửa cả hai đầu trong nhánh khác. Review chéo TV1↔TV2 về tiền và transaction, TV3↔TV4 về DTO, quyền và luồng mobile.

|Owner|Biên công việc P0 gồm test mục tiêu|Ngày-người dự kiến|
|---|---|---|
|TV1 Tuấn|Contract đề xuất, fixture chung, BookingManagement E12/E13, Hotel GET và rule đêm, hỗ trợ E15/16 trong CheckinService|4–4,5|
|TV2|Billing, Deposit, Handover, invoice và refund UI. Nhận kết quả đêm từ TV1, phát trạng thái tiền cho TV4|4–5|
|TV3|CareService, CareOperation, DTO Care, E18 và early-ready, guard hủy ca và roster thiếu dữ liệu. Nhận rule ngày từ TV1|4–5|
|TV4|LiveBookingWorkspace/Detail, tab, Care UI, quyền và live overview tối thiểu, adapter chung. Nhận mẫu từ TV1–3|4–5|

Tổng 16–19,5 ngày-người trên 16–20 khả dụng, biên hẹp, mặc định **không cam kết P1**. Không tính AI thành nhân sự bổ sung. Ước lượng chưa đo velocity. Nếu chỉ có 4 ngày, cắt bảng lọc nâng cao còn danh sách đang ở + cờ trả/quá hạn, overview chỉ giữ link hợp quyền, roster chỉ bỏ cảnh báo không có căn cứ, form dùng focus thay bố trí lại. Mục tiêu tiết kiệm 0,5 ngày TV1 và 0,5–1 ngày mỗi TV3/4. TV2 ưu tiên guard và hiển thị số tiền, giữ form đối soát hiện tại nếu thiếu giờ. Nếu vẫn vượt 4 ngày, cần ngày thứ 5 hoặc báo chưa đủ điều kiện. Không cắt test tiền, quyền, bằng chứng, tính đêm hay race để đủ số.

Trong 14 ngày, tối đa 5 ngày song song, giữ ít nhất 7 ngày cho integration, kiểm thử, rehearsal và bugfix, freeze tối thiểu 2 ngày cuối. P1 theo thứ tự đối soát cọc và miễn phí trễ, lịch tuần và cảnh báo đủ dữ liệu, lỗi theo trường. P2 chỉ polish theo bảng. Deferred gồm số phòng vật lý, gia hạn tự động, D20, phân ca từng đêm, nhiều ca khi dời, thay giá/cọc, chia hóa đơn, hoàn sau PAID ngoài policy, tự động hóa ngân hàng, sửa unique REJECTED, bulk, redesign, tìm toàn server, hệ thống fixture mới và Playwright. Nếu cần schema, dừng phần liên quan để trình schema/amend-* và hai duyệt TV2 + TV3 theo protocol.

## 8. Biên bản chốt thiết kế và kết luận

**PO đã duyệt A cho tiền đến sau khi khách hủy muộn hoặc no-show.** Giữ nguyên phần cọc đã giữ hợp lệ tại thời điểm hủy. Hoàn 100% khoản khách chuyển thêm sau đó, không mở lại đơn. Phân biệt với STAFF_REJECTED đã chốt ở §2.

|PO|Quyết định áp dụng|Kiểm tra|
|---|---|---|
|1B|Admin hủy riêng sau E48 khi còn pet khác chưa hủy, chưa giao. Giữ điều kiện E47 tại §2.|AC08–09|
|2B|Admin trả pet hủy trước quyết toán có lý do và audit, nợ ở hóa đơn chung.|QA12|
|3A|Chặn nhận sai ngày VN.|AC04|
|4A|Spa và hỗn hợp đúng ca. Hotel thuần linh hoạt cùng ngày khi mở nhận và có trực.|QA02/08/11|
|5A|Từ chối giấy hết hạn. Thiếu hạn phải xác minh trực tiếp, ghi lý do.|AC04|
|6A|Cảnh báo quá hạn, kiểm tra chỗ thực trước nhận, không tự gia hạn.|AC06|
|7A|Nhật ký tự nguyện theo nhu cầu, không quota mỗi ngày.|QA09|
|8A|Một KTV tại một thời điểm, quầy chủ động chuyển ca.|QA09|
|9A|Tab Lưu trú theo loại phòng, đủ bốn nhóm ở §5.|AC06|
|10A|Hủy phí chưa thực hiện có lý do trước đóng đơn chưa nhận.|AC14|
|11A|INVOICE_CREATE xác nhận phân bổ, đủ cọc tự PAID.|QA05–06|
|12A|Thu chuyển khoản bắt buộc ngân hàng và mã giao dịch cho cả cọc và hóa đơn.|AC16|
|13A|Chặn trùng theo cặp ngân hàng và mã giữa E42/E26 nếu schema cho phép. Nếu cần đổi schema thì hoãn tự động, đối soát thủ công trước ghi.|AC16|
|14A|Tự tính tiền thối, quầy xác nhận đã trả trước ghi thu.|AC15|
|15A|Không đồng ý giá mới thì THU_GON hoặc hủy trước nhận theo chính sách. Không tự bỏ dòng gốc.|QA02|
|16A|Cho mua thêm lần thực hiện riêng dù trùng thành phần combo, có cảnh báo, xác nhận, kiểm công suất.|AC02|
|17A|Cả Admin chỉ gán người có ca APPROVED hiện tại.|AC04|
|18A|KTV thấy tên pet, loại, cân nặng, lông, dị ứng, sức khỏe, dịch vụ, phòng, nhật ký, cảnh báo, tên khách và bốn số cuối khi cần. Không hiện tracking code, số đầy đủ hay tài chính trên màn KTV.|AC18|
|19B|Ảnh thành phẩm hoặc ngoại lệ E52 do Admin duyệt như READY thường. Đón sớm vẫn cần KTV xác nhận đủ việc và quầy xác nhận khách đón.|AC05, QA08–11|
|20A|Tự rút PENDING của mình cả sau khi đóng đợt, APPROVED chỉ Admin xử lý.|AC23|
|21A|Giữ REJECTED, chưa cho đăng ký lại.|AC26|
|22A|Giữ tuần và duyệt từng ca. Self-cancel, quyền, cảnh báo sai P0. Ca hiện tại, kỳ mở và mobile P1.|AC23–27|
|23A|Quầy và Admin vào tổng quan tương ứng, KTV vào Care theo grant.|AC19|
|24A|Duyệt hướng amendment §5, ưu tiên schema hiện có. Tên field, grant kết hợp và mã lỗi mới là đề xuất kỹ thuật.|A–F|
|25A|5 ngày triển khai song song, 7 ngày tích hợp, kiểm thử và sửa lỗi, 2 ngày freeze.|§7|

### Rủi ro cần kiểm chứng khi lập kế hoạch

- Với 13A, kiểm tra cùng khóa chứng từ chuẩn hóa ở cả hai đường ghi, kể cả khi khác booking. Thử hai transaction PostgreSQL độc lập và replay. Nếu chưa bảo đảm nguyên tử, áp dụng đối soát thủ công, không tuyên bố đã chống trùng. Không tự chạy migration.
- TV2 cần ước lượng lại E49 và đối soát ngân hàng, TV3 cần tính cả E52 trong nhánh sớm. Ngân sách §7 là ước tính ban đầu. Cắt P1 trước nếu vượt 5 ngày, không bỏ các kiểm tra quyền và tiền.
- Các thay đổi so với contract hiện hành ở §5 phải được đồng bộ khi triển khai. Không còn câu hỏi chính sách chặn lập kế hoạch.

**READY FOR PLANNING** — đã chốt phạm vi cho phiên 06. Chưa lập implementation plan, sửa canonical hoặc xác nhận demo GO.
