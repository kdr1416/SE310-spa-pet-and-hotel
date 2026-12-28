# Phạm vi và quyết định nghiệp vụ — baseline đã chốt

**Amendment Phase 2 Spa UI, duyệt 2026-11-23:** giữ nguyên D/Q/M2 và schema; bổ sung E64 Public read ca/slot, đưa E38/E62 lên Sprint2 để khép luồng Spa. API contract mục7 ghi71operations hiện hành (15/32/24), đối chiếu drift tổng68 cũ đã bỏ sót E62/E63 trong registry. Hotel/Combo UI vẫn follow-up. Spec `docs/superpowers/specs/2026-11-23-issue-26-phase2-spa-ui-design.md` được người dùng duyệt, cho phép implementation theo executing-plans; không đổi nghiệp vụ thu tiền/bàn giao/assignment.

**M2: APPROVED / BASELINE LOCKED — 03/11/2026.** Nhóm trưởng xác nhận “mình chốt 6 file .md đều ổn cả rồi”. M2-15 ghi nhận phê duyệt trọn gói tài liệu, không phải kết quả chạy code/tests hoặc lệnh triển khai.

**Ưu tiên M2 (03/11/2026):** mục 6 ghi các quyết định mới được người dùng duyệt. Nội dung D/Q/T cũ trái với mục 6 chỉ giữ để truy vết, không dùng sinh code. SRS v3.0 và bổ sung M2 thay baseline SRS 1.1.

**Ngày cập nhật:** 18/10/2026. **Trạng thái:** người dùng đã xác nhận D01–D14, Q01–Q08, T01–T09 và bổ sung D15–D19 ở mục 5. Phần bổ sung mới ưu tiên khi khác baseline cũ; frontend/mock mục 7 đã được duyệt và triển khai. Chưa triển khai Backend/migration; xem progress cho kiểm chứng và giới hạn.

**Mục đích:** lưu quyết định và nguồn thay đổi. [SRS](SRS_He_Thong_Quan_Ly_Spa_Thu_Cung_AI_Readable.md) là bản yêu cầu chuẩn hóa; [system-analysis.md](../design/system-analysis.md) là phân tích nghiệp vụ để duyệt trước thiết kế vật lý/API. Không phải bằng chứng Backend đã được triển khai.

## 1. Phạm vi và công nghệ

- Một cơ sở Spa & Hotel, khoảng 30–50 booking/ngày.
- Phạm vi core: 27 UC + FR01 trong SRS mục 3.1, thêm ngoại lệ UC56 đánh giá tối thiểu gồm `POST /api/tracking/reviews` và `GET /api/admin/reviews`.
- Giữ frontend Vue hiện có. Backend: .NET Web API, EF Core, PostgreSQL; ảnh dùng Supabase Storage; email MailKit/SMTP thật.
- Auth chỉ ADMIN và STAFF. STAFF làm được cả quầy và chăm sóc; người thực hiện chăm sóc phải là người được gán hiện tại. ADMIN được thao tác vận hành như STAFF và được xử lý chăm sóc ngoài assignment của chính mình; các điều kiện nghiệp vụ vẫn phải được tuân thủ.
- Seed 1 Admin và 3–4 Staff; không API CRUD tài khoản nhân viên. Overview/thống kê tính từ dữ liệu core hoặc truy vấn tổng hợp nhẹ, không phân hệ analytics riêng.
- Ngoài phạm vi: payment gateway/webhook, đặt cọc, giảm giá/voucher, hoàn tiền tự động/phức tạp, ticket khiếu nại, mã chuồng vật lý, bảng lịch sử sức khỏe riêng. Các UI ngoài phạm vi giữ demo có nhãn hoặc cắt gọn khi tích hợp, không tự nối API.
- Phiên bản .NET/EF/PostgreSQL, hosting và cấu hình hạ tầng cụ thể sẽ được lựa chọn ở thiết kế kỹ thuật, chưa tự xác nhận thay người dùng.

## 2. Nhật ký quyết định đã xác nhận

| ID | Quyết định chính thức | Lưu ý triển khai |
|---|---|---|
| D01 / Q04 | Core 28 mục gốc + UC56 tối thiểu. | Giữ mã gốc, không đổi UC56 thành một UC trong 28 để che mở rộng. Mapping không có nghĩa UI đã đầy đủ. |
| D02 / Q05 | .NET/EF/PostgreSQL/Supabase Storage; email bắt buộc, SMTP thật và fallback. | Tracking luôn trả về JSON và màn hình kết quả; SMTP lỗi không rollback booking đã lưu. Không đặt secret trong repo. |
| D03 / Q07 | ADMIN/STAFF; bỏ phân quyền workGroup RECEPTION/SPA ở Backend; Admin có toàn quyền vận hành. | STAFF chăm sóc đúng assignment, server kiểm tra; Admin override quyền actor không được bỏ ảnh bắt buộc, sức chứa hoặc khóa hóa đơn. |
| D04 / Q01 | PENDING giữ sức chứa. Từ chối/hủy/no-show trả đúng tài nguyên đã giữ một lần. | Hotel-only không trừ slot Spa. Slot Spa chỉ đếm pet có Spa, không đếm dòng add-on. |
| D05 / Q02 | loai_phong.so_luong_phong; 1 pet Hotel = 1 suất phòng, từng đêm [nhận, trả). | Các đơn PENDING/CONFIRMED/IN_PROGRESS/READY giữ phòng. Khóa loại phòng trong transaction khi kiểm tra/đặt; không đếm số booking đơn thuần. |
| D06 / Q03, Q08 | Lịch nhận/trả dự kiến nằm ở booking cha; mọi pet qua đêm phải có loại phòng. Được bàn giao thực tế từng pet sớm. | Q08 mới nhất thay thế cấm bàn giao lẻ trước đó. Không phát sinh hóa đơn hoặc thu tiền riêng từng pet. |
| D07 / Q06 | Spa/Combo Spa × hệ số cân nặng; Hotel = giá/đêm × số đêm; kết hợp cộng hai phần. | Check-in chốt theo cân thực tế. Trả sớm không tính lại tiền phòng, buổi Spa chưa làm thì bỏ ([§10](#hotel-spa-2412)); đón trễ thêm phụ phí trước snapshot. |
| D08 / Q06, Q08 | Một hóa đơn hiệu lực, UNPAID khóa thay đổi; được hủy nháp UNPAID để tạo lại; PAID bất biến. | Không thu tiền trước khi mọi pet READY/DONE. Xác nhận đủ tiền + hoàn tất bàn giao là một transaction. |
| D09 / Q05 | Chỉ tra một đơn bằng SĐT + tracking_code thuộc don_dat_lich; bỏ PIN và khach_hang.ma_tracking_hash. | Không Public lookup hồ sơ/lịch sử chỉ bằng SĐT. Không cho QR/khách tự đánh dấu PAID. |
| D10 / Q05 | Public map customer ngầm theo SĐT, không ghi đè tên/email cũ, không gộp pet theo tên. Nội bộ xác minh miệng rồi chọn pet cũ. | Thông tin người đặt/email nhận kết quả của lần đặt phải gắn booking, không làm thay đổi hồ sơ master. Check-in lưu cân thực tế từng lần và cập nhật cân hiện tại tại thu_cung. |
| D11 / Q07 | APPROVED đồng thời là ca đã công bố; không cờ published/bước publish độc lập. | Gán/chuyển người phải có ca APPROVED đúng ngày/ca thao tác; được chuyển người khi pet chưa DONE, kể cả sang ca/ngày kế tiếp của Hotel. |
| D12 / Q04 | Ảnh đầu/cuối bắt buộc; mọi ảnh nhật ký của booking xem được qua Tracking hợp lệ. Đánh giá một lần/COMPLETED, chỉ Admin đọc. | 1–2 sao: Admin liên hệ ngoài hệ thống; không ticket khiếu nại. Storage không được công khai toàn bộ chỉ vì khách được xem ảnh của một đơn. |
| D13 | Booking từ chối/no-show vẫn là CANCELLED; dùng loai_huy và ly_do_huy. | Bộ mã: CUSTOMER_CANCELLED, STAFF_REJECTED, NO_SHOW, STAFF_CANCELLED. Mọi đường hủy dùng cùng logic nhả sức chứa, không thêm enum booking REJECTED/NO_SHOW. |
| D14 | UC18 chỉ PENDING/CONFIRMED và chưa bất kỳ pet nào check-in thực tế. | Dời lịch nguyên tử; nếu không đủ tài nguyên lịch mới thì lịch cũ được giữ nguyên. Không chỉ kiểm tra trạng thái cha mà bỏ qua tiếp nhận từng pet. |

## 3. Chi tiết Q01–Q08 đã đóng

### Q01 — No-show, hủy và slot

- Hết ca 30 phút, chưa bất kỳ pet nào check-in: có thể hủy vì no-show; Staff/Admin có nút đánh dấu. Không bắt buộc background job; lazy evaluation hoặc lệnh dọn quá hạn đều được.
- Khách chỉ tự hủy PENDING/CONFIRMED khi còn ít nhất 2 giờ trước đầu ca; phải xác minh đúng SĐT/tracking.
- STAFF/Admin được hủy PENDING/CONFIRMED, bắt buộc ly_do_huy; không dùng hủy đơn để xóa pet đã check-in một phần. Phải kiểm tra dấu vết tiếp nhận thực tế, không chỉ dựa vào trạng thái cha.
- Hotel-only không giữ slot Spa. SPA/COMBO_SPA_HOTEL chỉ giữ số pet có Spa ở ca ngày bắt đầu.
- Đã duyệt D13: từ chối/no-show đều lưu CANCELLED kèm loại lý do; REJECTED chỉ là quyết định duyệt, không thêm booking state. Chọn cột loai_huy riêng thay vì prefix trong ghi chú để lọc/báo cáo rõ ràng; thiết kế chi tiết vẫn trình duyệt.
- Đã duyệt D14: dời lịch chỉ PENDING/CONFIRMED và chưa pet nào check-in; thay đổi lịch/tài nguyên cùng transaction, không làm mất lịch cũ nếu lịch mới đầy.

### Q02 — Hotel

- Kiểm tra từng đêm d: số suất phòng đang giữ + số pet muốn đặt của loại đó <= so_luong_phong.
- Dòng add-on của cùng pet không giữ thêm suất phòng. Phải tránh đếm lại cùng pet/booking khi mô hình có nhiều dòng dịch vụ.
- Không tự tính lại ngày/tiền khi trả sớm hoặc trễ vài tiếng. Trả sớm giữ giá phòng cam kết, buổi Spa chưa làm thì bỏ và không tính tiền ([§10](#hotel-spa-2412)); đón trễ xử lý bằng phụ phí. Chưa xây dựng hệ thống tự gia hạn lưu trú/quản lý overstay nhiều ngày.
- Khi booking còn hiệu lực, công suất theo khoảng đã đặt; không tự giảm từng đêm chỉ vì pet đã DONE sớm. Nếu mọi pet đã DONE và booking COMPLETED thì không còn là đơn active theo công thức đã chốt.

### Q03 — Multi-pet

- Cùng thời điểm nhận/trả dự kiến ở bảng cha. Booking qua đêm: mọi pet có loai_phong_id, có thể có/không có Spa.
- Không trộn một pet Hotel nhiều ngày và pet chỉ Spa đón ngay; tách booking.
- Được bàn giao thực tế lẻ khi pet READY theo Q08; đây là ngoại lệ thời điểm thực tế, không tạo ngày trả dự kiến độc lập cho mỗi pet.

### Q04 — Ngoại lệ phạm vi

- UC56 tối thiểu là ngoại lệ đã duyệt; không được để mock-only nữa.
- Không CRUD tài khoản; seed. Thống kê/overview chỉ aggregate nhẹ. Bỏ ticket/refund workflow live.

### Q05 — Hồ sơ/email

- Public customer trùng SĐT: map customer ID ngầm, không trả danh sách pet, không ghi đè master. Nội bộ mới được tra SĐT và chọn pet.
- Lưu tên/email người đặt theo lần booking (snapshot hoặc ghi chú có cấu trúc, cách vật lý chốt ở thiết kế). Gửi tracking của lần đặt tới email được cung cấp cho lần đó; không tự coi đó là xác minh/chỉnh email master.
- Không gộp pet theo tên. Cân nặng lịch sử ở chi_tiet_don, sức khỏe/ảnh ở nhật ký; cân hiện tại ở thu_cung.can_nang_dang_ky.
- Email bắt buộc; gửi SMTP sau khi booking được lưu. Lỗi SMTP trả booking/tracking thành công kèm cảnh báo rõ ràng, không tạo đơn lần nữa để thử email.

### Q06 — Giá/hóa đơn

- Spa đơn/combo: giá cơ sở × hệ số; Hotel: giá theo ngày × số đêm; tích hợp: cộng hai phần.
- giam_gia = 0; không tien_coc trong tính tiền core. Dịch vụ thêm/phụ phí do nhân viên ghi sau trao đổi khách, có lý do; không yêu cầu approval web.
- Có snapshot UNPAID thì không chỉnh dòng dịch vụ/phụ phí. Có thể thu hồi nháp chưa trả tiền rồi tạo lại, vẫn chỉ một hóa đơn hiệu lực. Không sửa/xóa PAID.

### Q07 — Ca/assignment

- APPROVED là đủ, không bước published. Điều kiện gán được xét ở ngày/ca hiện tại của thao tác check-in/gán/chuyển người, không yêu cầu một nhân viên có ca suốt toàn kỳ Hotel.
- Pet chưa DONE được đổi người; mọi ảnh cũ giữ nguyên tác giả. Admin có quyền vận hành/care override; việc lọc dropdown không thay kiểm tra server.

### Q08 — Hoàn tất

- Pet: chưa check-in → WAITING → IN_PROGRESS (có ảnh đầu) → READY (có ảnh cuối) → DONE. PAUSED quay lại làm sau khi xử lý phát sinh.
- Mọi pet READY/DONE: booking READY và được tạo invoice. Pet READY có thể DONE lẻ trước khi tất cả pet xong; booking vẫn theo tiến độ những pet còn lại. **Làm rõ 27/12/2026:** trạng thái "Chờ nhận pet" (hiển thị READY ở cấp đơn) do giao diện suy ra từ trạng thái các bé; máy chủ vẫn giữ đơn ở `IN_PROGRESS` (chỉ có 5 trạng thái đơn: `PENDING`, `CONFIRMED`, `IN_PROGRESS`, `COMPLETED`, `CANCELLED`).
- Chỉ thu đủ tiền khi mọi pet READY/DONE, invoice còn UNPAID. Một transaction: PAID + READY còn lại thành DONE + booking COMPLETED. Nếu pet đã DONE thì giữ nguyên, không yêu cầu ảnh READY mới lần nữa.

## 4. Các chi tiết kỹ thuật đã giải quyết bằng T01–T09

Các điểm dưới đây là vấn đề đầu vào đã được giải quyết trong [thiết kế 1.0](../design/system-design.md): T03 lưu ca hẹn Hotel; T05 phụ phí trước invoice; T04 trạng thái NULL trước check-in; T02/T08 dịch vụ thêm và công suất theo ca thực hiện; T06/T09 snapshot và dấu vết. Không còn là câu hỏi chờ trả lời.

- Hotel không giữ slot nhưng vẫn cần liên kết ngày/ca hẹn để tính hạn hủy/no-show; khung_gio_id có thể là lịch hẹn chứ không tự có nghĩa đã giữ slot. Cần quy ước rõ trong ERD/contract.
- Phụ phí tồn tại trước hóa đơn: FK phu_phi.hoa_don_id NOT NULL trong Data Dictionary cũ không thể giữ nguyên máy móc.
- WAITING chỉ sau check-in: phải phân biệt dòng booking mới chưa tiếp nhận với pet đã vào hàng chờ; chốt biểu diễn trong ERD/state model.
- Mô hình pet chính và dòng dịch vụ thêm phải tránh tăng slot/phòng, tránh bàn giao/đếm trạng thái hai lần. Spa phát sinh mới ở một ngày Hotel sau ngày nhận cần quy ước công suất, không âm thầm trừ về ca quá khứ; là điểm cần nêu phương án trong thiết kế tiếp theo.
- Cần lưu vết tiếp nhận, bàn giao, hủy và xác nhận tiền; chọn field/cơ chế version hóa nháp khi thiết kế, không tự thêm nhiều phân hệ.
- Bước tiếp theo: rà soát [API contract](../design/api-contract.md) và [traceability](../design/requirements-traceability.md) trước khi cho phép triển khai. Chưa sửa source/migration; không chạy app tests cho thay đổi chỉ tài liệu.

## 5. Bổ sung ngày 18/10/2026 — đã xác nhận yêu cầu

| ID | Quyết định người dùng đã chốt | Tác động và giới hạn |
|---|---|---|
| D15 | Yêu cầu xác minh giấy tiêm chủng là cấu hình tùy chọn theo loại dịch vụ, mặc định không bắt buộc. Khách luôn được đặt khi chưa tải giấy; khi cấu hình bắt buộc đang bật, nhân viên phải xác minh tại check-in mới được tiếp nhận. | Quyết định mới thay cả quy tắc cũ chỉ bắt buộc Hotel và yêu cầu bắt buộc upload cho mọi dịch vụ trước đó. Upload chỉ là đính kèm, không đồng nghĩa đã xác minh. Nhân viên kiểm tra ảnh hoặc giấy mang tới quầy, lưu người/thời điểm xác minh; client không được tự xác nhận thay nhân viên. Guard áp dụng ở mock service và Backend tương lai, không chỉ ẩn/hiện UI. |
| D16 | Thêm loại lông riêng, giữ tình trạng lông khi check-in. | Loại lông là đặc điểm hồ sơ/khai báo; tình trạng lông là quan sát lúc tiếp nhận. Chưa duyệt hệ số giá theo loại lông. |
| D17 | Ngày nghỉ chặn tiếp nhận Spa và nhận–trả Hotel, vẫn chăm sóc pet đang lưu trú. | Admin cấu hình tuần chưa mở đăng ký; Staff không đăng ký ca tiếp nhận đã đóng. Không đặt công suất Hotel bằng 0 hoặc vô hiệu ca chăm sóc Hotel chỉ vì nghỉ nhận khách. Khoảng lưu trú được đi qua ngày nghỉ nếu vẫn đủ phòng và có chăm sóc. |
| D18 | Admin được đổi ADMIN ↔ STAFF cho account. | Ngoại lệ mới so với account chỉ seed/không CRUD user. Không thêm role RECEPTION/SPA, không tự mở rộng reset mật khẩu hoặc toàn bộ quản lý nhân sự. [Amendment S3-P1 đã duyệt 17/12/2026](../superpowers/specs/2026-12-17-sprint3-p1-permissions-design.md) chốt U01–U12, gồm grant quản trị tường minh, guard Admin cuối và quyền có hiệu lực request kế tiếp; không thay các ADMIN overrides ngoài P1. |
| D19 | Gửi lại Tracking bằng email, gửi các mã booking chưa hoàn tất tới đúng email snapshot đã lưu; màn hình trả thông báo chung. | Không trả mã/danh sách booking trong Public response; không dùng email master thay email lần đặt. Đơn áp dụng PENDING/CONFIRMED/IN_PROGRESS/READY; không COMPLETED/CANCELLED. Cần chống gửi dồn và không tiết lộ email có hồ sơ. |

Người dùng cho phép thay đổi mock data để đáp ứng các yêu cầu trên. Không đồng nghĩa cho phép xóa IndexedDB đang có hoặc ghi đè đơn/ảnh người dùng đã tạo. Seed và cơ chế nâng dữ liệu phải được phân biệt khi triển khai.

Các yêu cầu UI đi kèm: lịch Spa theo suất ca; Hotel theo phòng/ngày với danh sách ngày còn chỗ và ngày nghỉ; thông báo đơn mới; màn từ chối có lý do/xác nhận; nút nhận/từ chối cuối chi tiết PENDING; bấm ca trên lịch để đăng ký; hiển thị thứ trước ngày. Các UC còn thiếu khác vẫn nằm trong backlog riêng, không tự gộp vào đợt này.

Đề xuất bảo vệ khi triển khai, chưa phải yêu cầu người dùng tự nêu: giữ ít nhất một Admin hoạt động; đổi role phải có hiệu lực ở service/phiên mock, không chỉ đổi nhãn; không đánh dấu ngày nghỉ mới làm vô hiệu booking/lịch đã cam kết. Trường hợp xung đột phải báo rõ để Admin xử lý trước.

[Kế hoạch frontend mục 7](../design/frontend-update-plan.md) mô tả phạm vi thực hiện. SRS Markdown đã ghi bổ sung; schema/API draft, Word và Figma cần đồng bộ sau khi chọn cách lưu loại lông/ngày nghỉ và hợp đồng thao tác mới. Không coi ERD 20 bảng cũ là đã phản ánh đủ D15–D19.

<a id="m2-decisions"></a>

## 6. Bổ sung Milestone 2 — ngày 03/11/2026

Nguồn: các quyết định được nhóm trưởng xác nhận trong cuộc trao đổi thiết kế M2. Bảng này ghi nghiệp vụ đã duyệt, không mặc nhiên duyệt mọi cột/route kỹ thuật mới. Không thay source code hoặc chạy migration trong lượt tài liệu này.

| Mã | Quyết định đã duyệt | Thay thế/giới hạn |
|---|---|---|
| M2-01 | Thiết kế chi tiết cả OTP, cọc Hotel 30%, giữ chỗ 30 phút trong milestone này. | Thay phạm vi cũ loại cọc/hoàn cọc. Extension vẫn có cấu hình bật/tắt và snapshot phần áp dụng mỗi booking. |
| M2-02 | Nhân viên xác nhận cọc thủ công sau kiểm tra tiền thực nhận; Admin thực hiện hoàn thủ công. | Không webhook; chỉ ghi Đã hoàn sau thực trả, có số tiền, thời gian và chứng từ/tham chiếu. |
| M2-03 | Không truy thu phụ phí đón trễ mới phát sinh sau PAID; ghi lý do miễn và dấu vết đối soát. | Không sửa invoice PAID, không thêm chứng từ thu bổ sung cho khoản này. Pet chưa nhận vẫn chưa DONE. |
| M2-04 | Đơn còn >=1 pet không bị hủy: COMPLETED khi invoice PAID và mọi pet không hủy DONE; pet hủy giữ CANCELLED. | Thay điều kiện mọi pet phải DONE theo nghĩa bao gồm cả pet đã hủy. Phần dịch vụ pet hủy phải được quyết toán. |
| M2-05 | Toàn bộ pet bị hủy: cho lập invoice phần đã làm; đơn đang phục vụ giữ IN_PROGRESS đến khi quyết toán, xử lý xong cọc/hoàn và trả đủ pet, rồi CANCELLED. | Pet giữ CANCELLED; ghi trả lại thực tế riêng, không đổi giả thành DONE. Nếu chưa phục vụ và không phải thu thì xử lý hủy trước tiếp nhận bình thường. |
| M2-06 | Cọc = 30% × (phòng + mọi Spa/Combo đặt ban đầu toàn đơn), kể cả pet chỉ Spa trong đơn hỗn hợp. | Không gồm phát sinh về sau; snapshot khi đặt, không tính lại do check-in đổi size. Thay Q03 cũ cấm đơn có pet Spa-only cùng pet Hotel. Không mặc định mọi pet trong đơn có Hotel đều cần phòng. |
| M2-07 | Cọc dư sau hủy riêng được hoàn chênh lệch sau khấu trừ phần thực phải thu toàn đơn. | Không tự phạt giữ cọc như hủy toàn đơn muộn/no-show; không vừa khấu trừ vừa hoàn cùng phần tiền. |
| M2-08 | Chính sách tiêm snapshot lúc đặt; kiểm tra giấy đúng pet và hợp lệ tại ngày check-in. | Đổi mặc định chỉ áp dụng đơn mới; Admin áp chính sách mới lên đơn cũ qua thao tác riêng có lý do/thông báo. Upload không đồng nghĩa xác minh. |
| M2-09 | OTP chỉ qua email MailKit; SMS ngoài phạm vi lần này. | Thông số kỹ thuật OTP trong system-design đã được duyệt cùng gói theo M2-15; SMS vẫn ngoài phạm vi. |
| M2-10 | Public chọn pet cũ sau OTP qua email đã lưu của đúng hồ sơ. | OTP email mới không cấp quyền hồ sơ cũ. Tắt OTP/mất email cũ thì nhập pet cho lần đặt mới hoặc nhờ quầy; không merge pet theo tên. Thay Q05 cũ cấm mọi chọn pet Public. |
| M2-11 | Hết 30 phút chưa xác nhận đủ cọc hợp lệ thì hủy, nhả chỗ; tiền phát hiện sau ghi nhận và hoàn toàn bộ. | Không tự hồi sinh reservation; khách muốn tiếp tục tạo đơn mới và kiểm tra công suất lại. Không chỉ dựa timestamp chuyển tiền khách khai để giữ chỗ. |
| M2-12 | Cho phép vượt 19 bảng; bảng bổ sung trình riêng trong báo cáo. | Không chốt 33 bảng hoặc duyệt mọi bảng chỉ vì cho vượt 19. Mỗi bảng phải có trách nhiệm/ràng buộc rõ. |
| M2-13 | Khôi phục tracking nhập SĐT + email snapshot, ngày hẹn tùy chọn; gửi mã hiện có qua email, thông báo Public chung. | Không đổi mã, không trả mã/danh sách đơn Public. Mất quyền email thì xác minh tại quầy. Kế thừa D19; không hỏi duyệt lại việc gửi email vốn đã chốt. |
| M2-14 | NFR <500ms đo phần xử lý API/DB sau khi nhận đủ request; thời gian truyền file và gửi SMTP đo riêng. | Không đồng nghĩa tổng request end-to-end <500ms; không tự đổi SMTP sang async hoặc thay emailDelivery SENT/FAILED. Cần đo thực tế ở implementation. |
| M2-15 | Nhóm trưởng duyệt toàn bộ sáu tệp: system-design.md, api-contract.md, requirements-traceability.md, system-analysis.md, SRS_He_Thong_Quan_Ly_Spa_Thu_Cung_AI_Readable.md và scope-and-decisions.md. | Khóa baseline thiết kế/API hiện tại, gồm 33 bảng, 68 operations và thông số kỹ thuật trong gói. Chấp nhận giới hạn Mermaid chưa render; không chứng nhận implementation, tests, hiệu năng, hoặc tự yêu cầu sang M3. |

Thu tiền và bàn giao là hai hành động: UC35 chỉ PAID; UC30 ghi thực nhận mới DONE và tính lại điều kiện kết thúc đơn. Quy tắc này thay Q08/T09 cũ gộp tất cả trong checkout. Không tự mở workflow phát hành lại yêu cầu cọc hoặc sửa tiền đã xác nhận.

Review L1–L5 đã được tiếp nhận: [phương án dữ liệu M2](../design/system-design.md#m2-data). Chi tiết vật lý và contract đã được duyệt trong gói M2-15; kiểm chứng implementation và render được phân biệt với phê duyệt tài liệu.

### Diễn giải theo checklist M2 mới nhất

Checklist 2.6 của nhóm trưởng yêu cầu khóa tra cứu sai 5 lần: áp dụng khóa ngay lần sai thứ 5 trong 15 phút, khóa 15 phút rồi reset hoặc Admin mở sớm. Quy tắc này thay chữ “quá 5 lần” ở UC15 baseline; không phải câu hỏi cần duyệt lại.

## 7. Bổ sung ngày 25/11/2026 — giá Hotel theo ca trả

| ID | Quyết định người dùng đã chốt | Tác động và giới hạn |
|---|---|---|
| D20 | Giá Hotel giữ **giá/đêm × số đêm** (D07/Q06, đêm tính theo ngày lịch [nhận, trả) như Q02), cộng **phụ thu trả muộn** theo ca trả khách chọn khi đặt: trả ở ca có `gioBatDau` < 12:00 thì không phụ thu; trả ở ca có `gioBatDau` ≥ 12:00 thì phụ thu **50% giá/đêm** của loại phòng. **Gửi trong ngày** (ngày trả = ngày nhận, 0 đêm) tính **50% giá/đêm**. Tỉ lệ 50% là **một mức chung** cho mọi loại phòng. Giá phòng **không** phụ thuộc cân nặng/size. | **Cập nhật 24/12/2026:** bật ở **module G** cùng migration `ca_tra_id`, thay cho mốc Pha 2 cũ, xem [§10](#hotel-spa-2412). Trước khi G được bật vẫn chỉ tính theo đêm và chưa có ca trả. Phụ thu trả muộn không áp cho đơn gửi trong ngày. Phụ thu trả muộn là một phần của đơn ban đầu nên **được tính vào cọc 30%** (mở rộng M2-06) và snapshot lúc đặt cùng giá phòng. Phụ phí đón trễ ngoài ca đã hẹn vẫn tạo tay như trước (D07/Q02), không thay đổi. Trả sớm hơn ngày hoặc ca đã hẹn không giảm tiền phòng, phụ thu và chăm sóc riêng; buổi Spa chưa làm thì bỏ và không tính tiền. Tiệm buộc dừng giữa kỳ (E47) thì chỉ thu phần đã ở. Ca trả phải đang mở nhận/trả vào ngày trả (D17). Đơn gửi trong ngày vẫn giữ 1 suất phòng của chính ngày đó; khi triển khai cần sửa cách đếm công suất phòng (hiện là [nhận, trả), sẽ rỗng khi 0 đêm) và bỏ ràng buộc "ngày trả phải sau ngày nhận". Thêm `maKhungGioTra` vào E03/E04/E05 là thay đổi API contract, đã ghi ở [API §5.2](../design/api-contract.md#amendment-24-12), tên field khóa theo G0. |

Ví dụ nghiệm thu D20 (phòng 200.000đ/đêm, nhận ca sáng 26/11):

| Trả | Số đêm | Phụ thu | Tiền Hotel | Cọc 30% phần Hotel |
|---|---|---|---|---|
| 28/11 ca sáng | 2 | 0 | 400.000đ | 120.000đ |
| 28/11 ca chiều | 2 | 100.000đ | 500.000đ | 150.000đ |
| 26/11 ca chiều (gửi trong ngày) | 0 | — | 100.000đ | 30.000đ |

<a id="s3-decisions"></a>

## 8. Bổ sung Sprint 3 — ngày 03/12/2026 (góp ý demo của giảng viên)

Nguồn: góp ý demo Sprint 2 của giảng viên hướng dẫn; người dùng chọn phương án ngày 03/12/2026. Spec chi tiết: [`docs/superpowers/specs/2026-12-03-sprint3-enterprise-readiness-design.md`](../superpowers/specs/2026-12-03-sprint3-enterprise-readiness-design.md). Các quyết định dưới đây **thay thế** phần trái ngược trong D02/Q05/M2-14 và phạm vi mục 1; schema thay đổi vẫn đi qua Schema Amendment Protocol.

| ID | Quyết định người dùng đã chốt | Tác động và giới hạn |
|---|---|---|
| D21 | Email gửi qua **outbox + worker nền có retry**. API trả `emailDelivery=QUEUED`; worker cập nhật SENT/FAILED. Bổ sung email khi **đổi lịch, hủy (mọi loai_huy), thay đổi dịch vụ/phụ phí/hủy pet** và **nhắc lịch 24h**. | **Thay M2-14** phần "không đổi SMTP sang async / không QUEUED" và câu tương ứng ở api-contract mục 7. Lỗi SMTP vẫn không rollback nghiệp vụ. Không gửi SMS. Email chỉ tới `EmailSnapshot` của booking (giữ D10/Q05), **trừ email OTP (S3-O2)** gửi tới email người dùng nhập (BOOKING) hoặc email master (EXISTING_PETS). |
| D22 | Cảnh báo khách hàng 2 mức: **WARNING** (nhân viên thấy nhãn + lý do) và **BLOCKED** (chặn đặt Public, chỉ đặt tại quầy). Admin gắn/gỡ có lý do + audit. Hệ thống **tự đề xuất** (không tự gắn) khi khách có ≥ N lần no-show/hủy muộn trong 90 ngày. | Phạm vi mới, không có trong 27 UC gốc. Public không được tiết lộ khách bị chặn ngoài thông báo chung. Đề xuất không thay quyết định của Admin. |
| D23 | Phân công chăm sóc dùng **gợi ý xếp hạng** theo tải việc (pet/phút đang giữ trong ca, tải 7 ngày); hiển thị lý do; người vẫn quyết định. Kèm **báo cáo KPI nhân viên** dạng aggregate nhẹ cho Admin. | Không tự động gán. Điều kiện server E14/E16 (ca APPROVED, quyền CARE_UPDATE) giữ nguyên. KPI không phải phân hệ analytics riêng (giữ mục 1). |
| D24 | Thứ tự ưu tiên Sprint 3: **Wave 1** = 6 góp ý của giảng viên + UI/UX; **Wave 2** = op Sprint 3 cần cho vận hành (cấu hình dịch vụ/combo/ca/slot/ngày nghỉ, overview); **Wave 3** (nếu kịp) = OTP, review, phân quyền, các op còn lại. | Thời hạn 2–4 tuần. Op Wave 3 không làm kịp ghi rõ là follow-up, không dựng mock giả live. |
| D25 | Sprint 3 bổ sung **báo cáo/thống kê/KPI** gồm 4 nhóm: doanh thu & tài chính, vận hành & booking, KPI nhân viên nâng cao, khách hàng & dịch vụ. Chia wave: **doanh thu + vận hành ở Wave 2**, **KPI nâng cao + khách hàng ở Wave 3** (nếu kịp). Biểu đồ dùng PrimeVue `Chart` + `chart.js` (thêm 1 dependency frontend). | Làm rõ quy tắc "aggregate nhẹ" ở mục 1: báo cáo là truy vấn tổng hợp **theo yêu cầu** trên dữ liệu core, có giới hạn khoảng ngày; vẫn **không** có bảng analytics/ETL/materialized view, không gửi báo cáo định kỳ, không xuất xlsx. Chi tiết chỉ số ở spec Sprint 3 module M7. |

<a id="final-business"></a>
## 9. Final Business Completion · 20/12/2026

Phần này chốt phạm vi nghiệp vụ cho các module sau F0, bổ sung D05, D07, D11, D15, D17, D22, D23 và M2. [Hợp đồng API §5.1](../design/api-contract.md) ghi thời điểm bật từng thay đổi. F0 chưa bật nghiệp vụ A–E.

### Tiếp nhận và lưu trú

- Nhận đúng ngày Việt Nam. Spa và đơn hỗn hợp đúng ca. Hotel thuần linh hoạt trong ngày khi mở nhận và có trực. Ngày nghỉ vẫn chăm pet đang ở. Giấy phải đúng pet, ngày tiêm không ở tương lai, hạn bằng hôm nay còn hợp lệ. Thiếu hạn cần xác minh trực tiếp và ghi lý do. Không đồng ý giá thì thu gọn có xác nhận hoặc hủy theo chính sách trước nhận.
- Mỗi pet có một KTV tại một thời điểm. Quầy chủ động chuyển người, kể cả Admin phải chọn người có ca APPROVED hiện tại. Ghi nhật ký theo nhu cầu. Có thể mua thêm lần thực hiện trùng thành phần combo sau cảnh báo, xác nhận riêng và kiểm công suất.
- Tab lưu trú hiển thị loại phòng, nhận hôm nay chỉ gồm pet đủ điều kiện chưa nhận. Đang ở tính từ lúc nhận đến giao hoặc trả thực tế kể cả hủy chờ trả. Trả hôm nay và quá hạn chỉ gồm pet còn ở. Quá hạn phải kiểm chỗ thực trước nhận, không tự gia hạn.
- Đón Hotel trước ngày trả cần KTV xác nhận đúng những việc đã làm (24/12, [§10](#hotel-spa-2412)) với ảnh thành phẩm hoặc miễn ảnh do Admin duyệt, rồi quầy xác nhận khách đón bằng chứng cứ còn hiệu lực. READY chưa phải giao. Khách đổi ý sau READY vẫn theo dõi lưu trú, giữ giá và trạng thái, không tự quay lại chăm sóc.

### Hủy, trả và quyết toán

- Trước nhận phải hủy phí chưa thực hiện có lý do trước khi đóng đơn. Từ chối đơn PENDING (STAFF_REJECTED) áp dụng dù chưa nhận cọc, nhận thiếu hay đã nhận đủ; không áp phạt hủy muộn, tạo lệnh chờ hoàn đúng toàn bộ phần thực nhận kể cả sát giờ (không tạo lệnh 0 đồng khi thực nhận bằng 0) và chỉ Admin xác nhận đã hoàn sau thực chi. Hủy riêng Hotel sau nhận chỉ khi tiệm buộc dừng, Admin xác nhận và ghi lý do. Sau E48 chỉ được hủy riêng khi vẫn còn pet khác chưa hủy và chưa giao.
- Pet hủy vẫn CANCELLED. Admin có PET_HANDOVER được trả trước quyết toán khi có lý do và audit dư nợ, nghĩa vụ thanh toán vẫn ở đơn chung. M2-04 yêu cầu trả cả pet hủy đã nhận trước khi đóng đơn hỗn hợp. Toàn hủy theo M2-05 chỉ đóng sau trả đủ, quyết toán và xử lý xong cọc/hoàn.
- Cho ghi tiền muộn khi hủy toàn đơn trước nhận, gồm hết hạn, khách hủy, nhân viên hủy, từ chối hoặc no-show. HET_HAN, HUY và cả DA_DAP_UNG cần căn cứ hủy hợp lệ. Không suy từ CANCELLED do E47. Không cọc, CHO_THU, còn hoạt động, đã hoàn tất hoặc đã nhận pet đều không đủ điều kiện ghi muộn.
- Không mở lại giữ chỗ. Khóa đơn và cọc, giữ nguyên tiền phạt, mỗi lần nhận muộn tạo lệnh chờ hoàn riêng đúng phần tăng. Ví dụ đã nhận và giữ 300.000, nhận thêm 200.000 thì thực nhận 500.000, giữ 300.000, dành hoàn 200.000. Khi chi xong, đã hoàn 200.000 vẫn nằm trong khoản dành hoàn. Không trừ hai lần. Lịch sử không chứng minh được tiền giữ phải dừng đối soát.
- INVOICE_CREATE xác nhận phân bổ, cọc đủ thì tự PAID. Quầy xác nhận tiền thối đã trả khi thu tiền mặt. Chuyển khoản phải có ngân hàng và mã. Trước khi chứng minh chặn trùng xuyên cọc và hóa đơn bằng hai kết nối PostgreSQL, một đầu mối kiểm tuần tự sao kê, mã, ngân hàng, số tiền và thời điểm, giữ giao dịch nghi trùng cho Admin. Sau timeout tra kết quả trước retry.

### Quyền và lịch

- Trên Care, kể cả tài khoản kiêm nhiệm, chỉ hiện dữ liệu phục vụ chăm sóc, tên khách và bốn số cuối khi cần. Không hiện, sao chép hay chuyển tiếp tracking code, số đầy đủ hoặc tài chính qua link và thông báo. E38 vẫn có trackingCode và giaChot trong Network với người được phép. Không dùng E10b làm fallback. Ghi chú sức khỏe và dị ứng theo đúng assignment và grant. **Bổ sung 27/12/2026 (B3, Tuấn duyệt):** nhân viên có `BOOKING_APPROVE` được xem ghi chú dị ứng (`ghiChuDiUng` từ hồ sơ và `ghiChuDiUngTheoDon` từ snapshot khi khác hồ sơ) tại chi tiết đơn E10b để rà soát trước tiếp nhận; không trả dị ứng ở danh sách E10a, vẫn cấm `ghiChuSucKhoe` ở E10b và không lộ các trường mới qua API công khai.
- Giữ duyệt từng ca theo tuần. Tự rút PENDING của mình kể cả sau đóng kỳ, đăng ký lại bằng key mới khi kỳ mở. APPROVED chỉ Admin xử lý có kiểm assignment và slot. Giữ REJECTED, chưa cho đăng ký lại. Replay lệnh rút không được xóa đăng ký mới.
- Quầy và Admin vào tổng quan phù hợp, KTV vào Care theo grant. Ưu tiên schema hiện có, thiếu bằng chứng bền vững cho phân quyền, proof hoặc tiền thì khóa thao tác liên quan để Tech Lead đánh giá.

<a id="hotel-spa-2412"></a>
## 10. Đặt lịch Hotel và Spa · 24/12/2026

Người dùng chốt ngày 24/12/2026. Chi tiết và ví dụ V1–V7: [spec 24/12](../superpowers/specs/2026-12-24-hotel-spa-booking-amendment-design.md). Giao diện: [API §5.2](../design/api-contract.md#amendment-24-12). Khi khác D07, D20, Q02 hoặc §9 thì theo mục này. Code chưa triển khai.

- **Ngày và ca.** Được nhận và trả cùng ngày, kể cả cùng ca. Ngày nhận và ngày trả không là ngày nghỉ. Chọn ngày không cần kiểm người trực, nhưng buổi Spa vẫn cần ca có KTV được duyệt. Đặt Hotel không bắt buộc có Spa.
- **Chăm sóc riêng.** 50.000 đ mỗi đêm mỗi bé, một mức dù chọn mấy việc. Gửi trong ngày tính một lần. Gồm uống thuốc, ăn chế độ riêng, đi dạo hoặc chơi thêm, theo dõi sát. Uống thuốc phải ghi tên thuốc và liều. Chỉ chọn lúc đặt, phát sinh giữa kỳ thu bằng phụ phí. Tính vào cọc 30%.
- **Nhiều buổi Spa.** Khách chọn số buổi, cách nhau 1–7 ngày, xếp vào ca còn trống từ ca nhận tới ca trả. Combo và tắm lẻ của cùng bé không cùng ngày.
- **Khách đón sớm.** Buổi chưa làm bị bỏ và không tính tiền. Tiền phòng, phụ thu ca trả và chăm sóc riêng tính đủ tới ngày trả đã đặt. Combo đang làm dở phải làm xong và tính đủ. KTV xác nhận đúng những việc đã làm, thay cho xác nhận đủ việc.
- **Tiệm lỡ buổi Spa.** Quầy bỏ buổi kèm lý do, không tính tiền.
- **Tiệm buộc dừng (E47, Admin duyệt, sau khi nhận bé).** Chỉ thu phần đã ở: phòng và chăm sóc riêng theo số đêm thực tế, bỏ phụ thu ca trả, Spa theo phần đã làm. Đơn gửi trong ngày đã nhận bé vẫn tính 50% giá đêm và chăm sóc riêng một lần.
- **Quản lý phòng.** Đếm theo loại phòng và theo đêm, xem được các bé đang giữ chỗ. Không đánh số từng phòng.
- **Thứ tự.** Phần đón sớm và đánh dấu từng buổi làm ở C1. Phần đặt lịch, giá và lịch phòng làm ở module G sau khi A, B, C đã ghép.

<a id="don-quay-2712"></a>
## 11. Đơn tạo tại quầy · 27/12/2026

- Tuấn chốt 27/12/2026: đơn tạo tại quầy không phải thu cọc được xác nhận ngay khi tạo. Người tạo được ghi là người duyệt và chỉ cần `BOOKING_CREATE`.
- Đơn này không còn "từ chối" được, chỉ hủy, và không tính vào giới hạn đơn PENDING theo số điện thoại.
- Đơn khách tự đặt vẫn chờ duyệt. Đơn Hotel tại quầy phải thu cọc hiện vẫn PENDING tới khi đủ cọc và được duyệt tay; việc tự xác nhận khi đủ cọc chưa chốt.
- Đơn quầy PENDING có từ trước không tự đổi trạng thái.
