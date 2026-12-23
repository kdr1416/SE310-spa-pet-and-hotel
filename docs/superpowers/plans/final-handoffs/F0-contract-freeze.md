# F0 · Contract freeze proposal | TV1 Tuấn | P0 | D1 · Phiên 09

**Phiên 09.** TL đã duyệt Q1–Q4 về ngân sách, ownership, privacy và G6. 24A cho phép đề xuất delta. Cần ký từng dòng trước triển khai F0. Căn cứ [design §2–5, §8](../../specs/2026-12-20-final-business-completion-design.md), [contract §1–5](../../../design/api-contract.md) tại **0682c92** (đọc bằng git show theo SHA nếu checkout khác). Các DTO gọi theo tên kế thừa nguyên bộ field, giới hạn, kiểu và status canonical trừ delta ghi rõ. Không tự đặt mã E, mở schema amendment hay sửa canonical trong phiên 09.

## Bổ sung 24/12 · thay một phần FD-04

F0 đã merge tại `49e5bc0`. Mục này ghi contract mới theo [spec 24/12](../../specs/2026-12-24-hotel-spa-booking-amendment-design.md) §4.2–4.3, không mở lại PR F0. Khi khác phần cũ bên dưới thì theo mục này. TV3 đưa DTO vào ở C1. Canonical đã cập nhật ở [api-contract §5.2](../../../design/api-contract.md#amendment-24-12) và [scope §10](../../../requirements/scope-and-decisions.md#hotel-spa-2412), TV3 không sửa canonical.

|Contract|Quy tắc|
|---|---|
|E18 `maDichVuDaLam?:id[]`|Bắt buộc khi `xacNhanHoanTatSom=true`. ID là `maDichVuTrongDon`. Mảng rỗng hợp lệ khi buổi đã làm được đánh dấu từ trước hoặc chưa làm buổi nào. Chỉ nhận dòng lẻ gốc đang chờ của đúng bé, ca không ở tương lai. ID lạ, trùng hoặc của bé khác 400. Dòng không còn chờ 409. Gửi trường này khi cờ là false 400.|
|early-ready `maDichVuBo:id[]`|Bắt buộc có trường, mảng rỗng khi không bỏ gì. Phải trùng khớp tập dòng còn chờ (dòng lẻ gốc, phát sinh, combo chưa bắt đầu) lúc server đã khóa. Lệch 409, không ghi gì.|
|early-ready thành công|Một transaction: dòng bị bỏ thành `HUY` kèm lý do và giờ, trả suất và phút của ca, tính lại tổng, READY, audit. Giữ tiền phòng và chăm sóc riêng. Một email sau commit. Replay cùng key không trả chỗ lần hai.|
|Combo dở|Có thành phần đã xong mà chưa xong hết: chặn cả hai lệnh, 409.|
|Hóa đơn còn hiệu lực|Chặn cả hai lệnh, 409.|
|E21 `COMPLETE`|Nhận thêm dòng lẻ gốc khi bé `IN_PROGRESS`, ca của buổi đã bắt đầu, KTV đúng phân công. Combo gốc vẫn đi qua E61. `CANCEL` vẫn chỉ cho dòng phát sinh.|
|E17 READY|Chỉ tự hoàn tất dòng lẻ gốc thuộc ca hiện tại. Dòng chờ ở ca khác 409 và nêu tên buổi. Bé không có Hotel và mọi dòng cùng một ca giữ hành vi cũ, kể cả bấm READY trễ sau giờ ca.|
|E10b, E38|Mỗi buổi có thêm ngày, tên ca, trạng thái. Chỉ thêm field. Ca trả và chăm sóc riêng thêm ở G1.|
|Ngày trả hoặc sau đó|`early-ready` và E18 xác nhận vẫn dùng được khi còn buổi chưa làm. Bắt buộc có, vì khách gửi trong ngày đón trước khi làm combo (V6) là P7 đã chốt, và nếu thiếu thì đơn còn buổi lỡ không READY được. Không còn buổi nào thì 409, dùng READY thường.|
|O2, PO chốt 24/12|Tiệm lỡ buổi thì quầy bỏ buổi kèm lý do, không tính tiền.|
|Bé còn WAITING|Hai lệnh vẫn cần IN_PROGRESS. KTV bấm START trước, không thêm lối tắt từ WAITING.|

Bằng chứng ghi tập buổi còn chờ tại lúc E18. Mọi thay đổi dịch vụ sau đó làm bằng chứng cũ mất hiệu lực. Ngoại lệ duy nhất: việc bỏ buổi trong chính lệnh `early-ready` không tự làm hỏng bằng chứng của lệnh đó.

Contract đặt lịch của module G (`maKhungGioTra`, `chamSocRieng`, hai GET mới) nằm ở api-contract §5.2 phần G, spec 24/12 §4.2 và handoff TV1 G1. Tên field và đường dẫn chưa đóng băng trước khi G0 được duyệt.

## Cổng bàn giao FD-03

- [ ] TV1 đối chiếu lại SHA integration, ghi version bằng SHA F0, thống nhất DTO dùng chung, route, mã lỗi và đường serialize nội bộ. TV2 kiểm tiền, TV3 kiểm assignment, proof và replay, TV4 kiểm JSON thành công/lỗi và fallback.
- [ ] FR-V2-002/007. D1 chỉ kiểm tĩnh schema, index, đường replay và điểm ghi audit trong 2 giờ-người, TV2 và TV3 mỗi người 1h song song. Ghi rủi ro còn mở. Chuyển proof PostgreSQL vào test đầu G1 của module sau SHA F0 xanh. Dùng hai connection, hai chiều commit, reload context mới, lưu SHA và reviewer. Không coi kiểm tĩnh là proof.
- [ ] TL ký phạm vi, version, giờ bàn giao và người nhận cho từng dòng. TV1 mới cập nhật canonical trên nhánh triển khai được phép. Thay đổi tiếp theo phải có diff, consumer xác nhận và rerun case ảnh hưởng. F0 phải build với clients hiện tại, không thêm action giả hay interface bắt buộc chưa có implementation. Chủ module tự viết test WebApplicationFactory cho mọi route thêm/đổi.
- [ ] D1 giao JSON bên dưới cùng DTO baseline cho mọi consumer. D2–5 owner cung cấp mẫu serialize thật đã khử dữ liệu nhạy cảm cho consumer trước review. Kiểm cả bản cũ/mới trên integration và lưu evidence SHA. Fixture chỉ phục vụ phát triển.

|Proof G1 trong ngân sách task|Điều kiện qua gate module|Không đạt|
|---|---|---|
|TV3 FD04 C1|Lưu/đọc lại pet–log–actor–E52 và thứ tự mutation kể cả trùng timestamp, đổi A→B→A và sửa dòng. Có cách phát hiện stale không dựa text|Khóa E18 true, early-ready và ID proof E10b. TL đánh giá amendment nếu thiếu dữ liệu|
|TV3 FD09 D2|Sau delete audit còn actor, owner, operation, target, key, fingerprint và snapshot. Phân biệt target khác chủ với ID chưa từng có|Giữ khóa self-cancel, không nới helper chung|
|TV2 FD05 B1|G giữ nguyên sau hai receipt và reload, rollback không lệch R/H, tách được lịch sử đáng tin|Dừng receipt liên quan, E12 có tiền và settlement phụ thuộc, đối soát dữ liệu không xác định|
|TV2 FD07 B1/B3|Xác minh index thật, chuẩn hóa cả hai nguồn và hành vi conflict trên hai connection|Chốt 13A thủ công, không tuyên bố tự chặn, vẫn bắt buộc chứng từ|

F0 ký shape và fallback sau kiểm tĩnh. Nếu đã thấy thiếu dữ liệu làm thay đổi interface thì dừng trước ký. Khi G1 thất bại, khóa command và consumer liên quan, báo TL, chỉ mở lại sau proof hoặc duyệt lại contract. Không tự giảm P0 hay mở schema. F0 giới hạn ở docs sau duyệt, điều kiện E42/E43 chưa kích hoạt, DTO an toàn chưa phát field giả, lọc proof public, E26 passthrough và lát cắt E49 tương thích.

## Giao thức chung

I = /api/internal, A = /api/admin, p = booking-pets/{id}. ID nguyên dương. Ngày YYYY-MM-DD theo Asia/Ho_Chi_Minh, instant ISO 8601 có offset, VND nguyên. ? ở input là được bỏ, không nhận null. Ở output, |null cho biết field có mặt nhưng chưa có giá trị. Mảng rỗng trả []. Thiếu field mới chỉ là dấu hiệu client đang đọc phiên bản cũ. Không suy đoán quyền, không dùng null như số 0. GET không ghi. Không gửi actor, trạng thái hay giá tự tính.

Command có requestId UUID, Reason thêm lyDo trim 1–1000. JSON trừ multipart ghi rõ bên dưới. Kiểm đăng nhập → quyền hiện hành và scope kể cả ownership → replay theo actor, operation, target, requestId và fingerprint payload chuẩn hóa gồm nội dung file nếu có → kiểm state mới. Cùng yêu cầu đã commit trả snapshot 200, không lặp side effect. Cùng key khác payload trả 409 IDEMPOTENCY_CONFLICT sau authorization. Retry timeout dùng lại key và payload, ý định mới dùng key mới. Serialize replay cạnh tranh, khóa booking trước khi đọc lại pet/dòng/cọc/invoice và ghi mutation, audit, kết quả replay trong cùng transaction. Không áp khóa booking cho shift độc lập.

**FR-004.** TV3 C giữ CareOperation. Kiểm role, mọi grant và assignment cần thiết trước cả replay đầu, sau khóa và nhánh catch unique. Phân biệt quyền hiện hành với guard state đã đổi sau commit. Không chỉ chặn ký ảnh. Giao TV2 policy cho E49 true và cách ghi audit nội bộ gồm booking, pet, actor, lyDo, flag, dư nợ tại thao tác và dấu trả, không đổi public DTO. Fingerprint E49 bao gồm flag và lyDo trim, alias cũ chỉ cho false không lý do. E18 gồm flag, ID miễn, hash ảnh và maDichVuDaLam đã sắp thứ tự. early-ready gồm maNhatKy, lyDo và maDichVuBo đã sắp thứ tự. Test mất role/grant hoặc đổi KTV khi retry → 403 không data. Cùng key đổi ý định sau khi đủ quyền → 409.

400 VALIDATION_FAILED theo field, 401 UNAUTHENTICATED, 403 FORBIDDEN, 404 NOT_FOUND trong scope, 409 INVALID_TRANSITION mặc định cho guard mới, 413/415 cho file, 503 TEMPORARY_FAILURE trước commit. Giữ mã chuyên biệt hiện có trừ delta duyệt. Không ghi payload, thông tin sức khỏe, URL ký hoặc chứng từ vào telemetry.

## Bảng giao diện D1 · owner backend → consumer

|Route|Grant và request → response lần đầu|Delta, guard và hành vi khi lệch phiên bản|Giao|
|---|---|---|---|
|GET I/hotel-stays|BOOKING_APPROVE · nhom bắt buộc DANG_O/NHAN_HOM_NAY/TRA_HOM_NAY/QUA_HAN, trang ≥1 mặc định 1, kichThuocTrang 1–100 mặc định 20 → 200 PageHotelStay|FR-V2-009 theo 24A thay tên query proposal §5 cho đồng nhất E10/E38, không nhận alias. Sai nhóm hoặc biên 400, vượt cuối trả [] với tổng thật. 404 route cũ ẩn tab, mở danh sách Booking không lọc ngày.|TV1 A3 → TV4 E1|
|E10b GET I/bookings/{id}|BOOKING_APPROVE · không body → 200 InternalBookingDetailResponse (Booking nội bộ)|Thêm choPhepGhiNhanTienMuon:bool cấp đơn và thuCung[] thêm soDemChot:int≥0 hoặc null, checkInAt:instant hoặc null, maBangChungSanSang:id hoặc null (chỉ proof còn dùng được). Không có ID thì khóa xác nhận sớm. Đọc lại sau command.|TV1 A3 nhận điều kiện C1 → TV4 E1, TV2 B3 Từng buổi kèm ngày, ca, trạng thái (24/12).|
|E38 GET I/care-tasks|CARE_UPDATE · BookingQuery → 200 PageBookingPet|CareTaskBookingPet thêm ghiChuDiUng:text hoặc null từ hồ sơ, ghiChuSucKhoe:text hoặc null từ nhận, ngayTraHotel:date hoặc null. Thiếu dữ liệu hiện chưa rõ. Không gộp canhBao khách với sức khỏe.|TV3 C1 → TV4 E2 Từng buổi kèm ngày, ca, trạng thái (24/12).|
|E12 POST I/bookings/{id}/cancel|BOOKING_APPROVE · Cancel → 200 Booking|STAFF_REJECTED trên PENDING hoàn toàn bộ thực nhận bất kể sát giờ, giữ guard từng loại khác. FR-001 chặn đóng trước nhận khi còn phí, kể cả E09 public pair và E47 cuối. E22c có lý do trước khi thử lại. Chờ B1 trước thử tiền thật trên test.|TV1 A1 nhận rule TV2 B1 → TV4 E1|
|E13 POST I/bookings/{id}/reschedule|BOOKING_RESCHEDULE · Reschedule → 200 Booking|Có Hotel hoặc Spa nhiều ca không ánh xạ được trả 409 INVALID_TRANSITION. Thiếu phút/suất 409 CAPACITY_EXCEEDED. Client ẩn đổi Hotel ngay và giải thích lỗi cũ.|TV1 A1 → TV4 E1|
|E14 GET I/assignment-candidates|CHECKIN_PERFORM · ShiftQuery → 200 AssignmentCandidate[]|Danh sách gợi ý không đảm bảo còn ca. E15/E16 kiểm lại dưới khóa, 409 ASSIGNMENT_UNAVAILABLE thì tải lại.|TV1 A2 → TV4 E1|
|E15 POST I/p/check-in|CHECKIN_PERFORM · multipart payload Checkin + anhTiepNhan → 200 BookingPet|Thêm lyDoXacMinh?:text 1–1000 bắt buộc cùng xacNhanGiayHopLe=true nếu thiếu hạn. Sai pet, ngày tiêm tương lai, giấy hết hạn không được override. Hạn bằng hôm nay hợp lệ theo proposal. 3A–5A,15A,17A. Cần client mới trước khi bật nhánh thiếu hạn.|TV1 A2 → TV4 E1|
|E16 PUT I/p/assignment|CHECKIN_PERFORM · Assignment → 200 BookingPet|Chỉ ca APPROVED hiện tại kể cả Admin gán. Đổi READY trước khóa, không tự PAUSE. Hủy hiệu lực proof cũ. Client refresh E10b/E38.|TV1 A2 → TV4 E1|
|E17 POST I/p/care-actions|CARE_UPDATE · multipart payload CareAction + anhThanhPham khi READY trừ E52 hợp lệ → 200 BookingPet|START/PAUSE/RESUME/READY giữ nghĩa. READY thường từ IN_PROGRESS đủ việc, Hotel trước ngày trả 409 kể cả có ảnh. Còn buổi ở ca khác chưa đánh dấu 409 nêu tên buổi. Client cũ không được fallback khi luồng sớm lỗi.|TV3 C1 → TV4 E2|
|E18 POST I/p/care-logs|PHOTO_UPLOAD · multipart payload CareLogCreate + anh → 201 CareLog|Thêm xacNhanHoanTatSom?:bool mặc định false, maNgoaiLeAnh?:id và maDichVuDaLam?:id[] chỉ nhánh true. False giữ log thường có nội dung hoặc ảnh. True thêm CARE_UPDATE và kiểm bảng FD-04. Chỉ coi thành công khi loại trả về đúng CARE_EARLY_PROOF.|TV3 C1 → TV4 E2|
|POST I/p/early-ready|CHECKIN_PERFORM **và** BOOKING_APPROVE · Reason + maNhatKy:id + maDichVuBo:id[] → 200 BookingPet|FD-04. Chỉ mở sau cả E18 mới và E10b mới. 404/409 tải lại, không tự gọi E17 hay E48.|TV3 C1 → TV4 E1|
|E52 POST A/p/photo-exception|Admin + PHOTO_EXCEPTION_APPROVE · Reason → 201 PhotoException|FR-012 source BookingPetsController:469 trả 200. Đề nghị sửa trong C thành 201 lần đầu theo canonical, 200 replay, client chấp nhận cả hai. Kiểm ngoại lệ đúng pet bằng dữ liệu server. Thiếu liên kết tin cậy thì chặn miễn ảnh.|TV3 C1 → TV4 E2|
|E20 POST I/p/extra-services, E21 POST I/extra-services/{id}/actions|INVOICE_CREATE · ExtraService → 201 OrderService. CARE_UPDATE cho COMPLETE, PET_CANCEL_LINE cho hủy · ServiceAction → 200 OrderService|16A cảnh báo và xác nhận lần thêm riêng trong UI, gửi requestId mới sau xác nhận, kiểm công suất lại. Không tự thêm field ngoài DTO. E20 và E21 CANCEL chỉ tác động extra còn hợp lệ. E21 COMPLETE nhận thêm dòng lẻ gốc theo mục Bổ sung 24/12.|TV2 B3 E20 → TV4 E1, TV3 C1 E21 → TV4 E2|
|E47 POST A/p/cancel|Admin + PET_CANCEL_LINE · PetCancel → 200 BookingPet|Sau nhận Hotel chỉ Admin xác nhận tiệm buộc dừng bằng hành động có lyDo và audit. So soDemDaO với số nửa đêm VN đã qua tối đa soDemChot. Sai 409. 1B, combo tính theo dấu server. UI cũ khóa nhánh này.|TV2 B2 → TV4 E1|
|E48 POST A/p/early-handover|Admin + EARLY_HANDOVER_APPROVE · Reason → 200 BookingPet|Giao riêng READY khi vẫn còn pet chưa giao, chưa hủy. E47/E48 tranh cùng khóa, sau E48 không được hủy pet khả dụng cuối. Tải lại cả đơn.|TV2 B2 → TV4 E1|
|E49 POST I/p/return-cancelled|PET_HANDOVER · ReturnCancelledRequest (Command mở rộng riêng) → 200 BookingPet|traTruocQuyetToan?:bool mặc định false giữ guard cũ. True thêm Admin và lyDo 1–1000 bắt buộc. Ghi traLaiAt một lần, audit dư nợ, giữ CANCELLED và invoice. Ẩn ngoại lệ trên server cũ.|TV2 F0 binding, B2 behavior → TV4 E1|
|E23 POST I/bookings/{id}/invoices|INVOICE_CREATE · Command → 201 Invoice|Xác nhận phân bổ trước khóa, đủ cọc tự PAID không tạo receipt 0. Toàn hủy phí dương vẫn lập, 0 không tạo rỗng. Đọc lại trước hiển thị thu.|TV2 B3 → UI TV2, TV4 refresh|
|E25 POST I/invoices/{id}/withdraw|INVOICE_REVOKE · Reason → 200 Invoice|Giữ snapshot REVOKED, tính lại lần lập mới. Tách nút khỏi thu.|TV2 B3 → UI TV2|
|E26 POST I/invoices/{id}/checkout|INVOICE_COLLECT · Collect → 200 Invoice|Thêm nganHang?:text 1–100. BANK_TRANSFER bắt buộc cả nganHang và thamChieu 1–150. CASH giữ quy tắc trả thừa, xác nhận trước gửi. Sai tiền 409 AMOUNT_MISMATCH.|TV2 B3 → UI TV2|
|E42 POST I/deposits/{id}/receipts|DEPOSIT_CONFIRM · ReceiptCreate → 201 Deposit|BANK_TRANSFER bắt buộc nganHang và maGiaoDich cùng giới hạn E26. CASH giữ cũ. Tiền muộn theo FD-05 dưới đây, không hồi sinh đơn. FD-05/07.|TV2 B1 → TV2 workspace, TV4 inline E1|
|E43 GET I/deposits|DEPOSIT_CONFIRM · BookingQuery → 200 PageDeposit|Giữ filter và trang/kichThuocTrang. items[] dùng DepositListItemDto nội bộ với toàn bộ field DepositDto và choPhepGhiNhanTienMuon:bool bắt buộc. Không thêm field vào DepositDto dùng chung. Thiếu cờ khóa ghi muộn.|TV2 B1 → finance workspace|
|E44 POST A/deposits/{id}/refunds|Admin + DEPOSIT_REFUND · RefundCreate → 201 Refund|Chỉ dư chưa dành hoàn, vượt 409 AMOUNT_MISMATCH. Mỗi lệnh độc lập, reload theo ID.|TV2 B1 → UI TV2|
|E45 POST A/refunds/{id}/confirm|Admin + DEPOSIT_REFUND · giữ JSON RefundConfirm khi đủ điều kiện theo §4 và multipart payload + bangChung khi cần file → 200 Refund|FR-012 file quá 5 MiB giữ 400 VALIDATION_FAILED như DepositsController, không áp 413 Care. Chỉ CHO_HOAN sau thực chi, xác nhận đúng một ID sang DA_HOAN. Client không gộp lệnh, retry cùng key.|TV2 B1 → UI TV2|
|GET I/shift-windows|SCHEDULE_REGISTER · không body → 200 ShiftWindow[]|maDot:id, tuNgay/denNgay:date, moAt/dongAt:instant. Không suy kỳ mở từ lỗi tải.|TV3 D2 → UI TV3|
|POST I/shift-registrations/{id}/cancel|Self SCHEDULE_REGISTER hoặc Admin SCHEDULE_APPROVE · Command + lyDo?:text không trắng → 200 ShiftRegistration|Snapshot trước xóa theo FD-09. Không thêm state CANCELLED. Nếu chưa hỗ trợ, ẩn hành động, không gửi E29 thay.|TV3 D2 → UI TV3|

**FD-08.** InternalOrderService trong E10b và E38 thêm laPhatSinh:bool bắt buộc. Thiếu cờ thì đọc lại, không đoán từ tên hay cho thao tác. E38 giới hạn thông tin sức khỏe theo assignment và grant trước projection và ký media. 18A thay Wave 2 Q3 trên màn KTV kể cả mixed capability, không render trackingCode, SĐT đầy đủ, giá hay tài chính, chỉ dùng soDienThoaiCuoi4 khi cần. Không gọi E10b bằng CARE_UPDATE hoặc dùng E10b làm fallback KTV. Q3 giữ trackingCode và giaChot hiện hữu trong response E38. Người có quyền vẫn có thể xem qua Network. Không render, copy, polling hoặc lộ qua link/chuông trên Care. E04/E08/E09 tuyệt đối không serialize field mới kể cả null, proof/audit, risk hay ghi chú nội bộ. Test JSON thực qua DTO lồng, không bỏ null toàn cục.

**FR-002/003.** TV1 F0 lọc cả log CARE_EARLY_PROOF trong BookingProjection trước TrackingService ký URL, kể cả dữ liệu tồn tại sau rollback. Test E08 pair hợp lệ có log thường và proof có ảnh, chỉ log thường được hiện và ký. Không thêm bool mặc định vào BookingPet.OrderService dùng chung. Tách shape nội bộ E10b/E38, kiểm E05, E11–13 và E04/08/09 không đổi ngoài delta. TV3 giữ note mới trong assignment được phép, kể cả Admin thiếu scope. TV4 bảo vệ cả AppLayout, link và polling notification khi vào Care. Grant route mới kiểm tường minh, không kế thừa Admin bypass của BookingManagementService. Không cấp note ngoài assignment kể cả Admin.

### DTO và bàn giao · FR-V2-004/007/009

- TV1 F0 khai báo InternalOrderService kế thừa OrderService với LaPhatSinh bool, InternalBookingPet độc lập chứa List<InternalOrderService> DichVu cùng field pet và ba field E10b. InternalBookingDetailResponse có IReadOnlyList<InternalBookingPet> ThuCung. A3 chỉ đổi mapping, kiểu trả service và controller GET E10b cùng một PR. Giữ nguyên InternalBookingResponse.FromBooking cho E05, BookingPet và OrderService dùng chung. Không dùng new để che property.
- TV3 C1 chuyển CareTaskBookingPet sang shape độc lập giữ đủ field E38 cũ, List<InternalOrderService> DichVu và ba field Care mới. Đổi CareProjection.TaskPet cùng lần, xử lý ràng buộc Populate<T> where T : BookingPet trong CareOperation. Không ép cast hay phát false khi chưa có nguồn. TV1 giao K/DTOs/Care/BookingPet.cs sau F0 cho TV3. Một predicate EarlyReadyEvidence của C dùng cho cả E10b và lệnh quầy.
- TV2 F0 đổi đồng bộ ReturnCancelledRequest, BookingPetsController, IHandoverService, HandoverService và WAF. Giữ requestId, bỏ flag tương đương false, replay cũ tương thích. Không sửa BookingCommand dùng chung. Khi true, kiểm đăng nhập, PET_HANDOVER, Admin và lý do. Trước B2 yêu cầu hợp lệ trả 409 INVALID_TRANSITION không ghi hoặc trả snapshot của false. B2 mới bật behavior sau hook C. Controller sau F0 thuộc TV3 C, B2 không sửa binding.

**Phối hợp version.** `maDichVuDaLam` và `maDichVuBo` phát hành cùng cặp C và E1/E2, không bật riêng một bên. Với E15, E26 và E42, ghép UI và validation trong cùng build phát hành, không gửi field lạ sang server cũ. Nếu lệch phiên bản, tạm dừng thao tác bị ảnh hưởng, giữ read-only và thông báo tải lại. E18/early-ready, ngoại lệ E49 và E47 chỉ khả dụng trên cặp đã xác minh. Không hạ guard hoặc tự retry bằng payload thiếu chứng từ.

## FD-04 · transition và cổng khả thi 19B

TV3 kiểm đầu tiên NhatKyChamSocConfiguration, mapping loại log (<40 ký tự), object_path/ghiChu, audit liên kết pet–log–actor–E52, timestamp và thứ tự lịch sử E16/E20/E21/E61. Test ghi/đọc lại từ context mới, serializer của mọi projection và rollback. Hai command là hai transaction, cùng khóa booking với thay đổi assignment/dòng, mỗi transaction tự ghi audit và replay. Nếu không thể xác định lịch sử hoặc liên kết bền vững, dừng nhánh và báo TL, không parse ghi chú, không thêm cột. Dùng thứ tự audit trong cùng khóa khi bao phủ đủ các mutation. Không so ID khác bảng hay suy từ timestamp bằng nhau. Không cho Admin override thay xác nhận KTV ở nhánh proof. E20 phải để lại dấu kiểm được theo cùng thứ tự, TV2 xác nhận với TV3 trước ký.

|Trước / sự kiện|Kết quả bắt buộc và bằng chứng kiểm|
|---|---|
|Hotel trước ngày trả, IN_PROGRESS, chưa khóa, KTV đang gán và trực, E18 true|KTV chọn đúng buổi đã làm trong maDichVuDaLam, server kiểm không có combo dở. Chỉ các dòng này ghi HOAN_TAT và dấu giờ cùng log CARE_EARLY_PROOF. Buổi chưa làm giữ trạng thái chờ và không chặn. Giữ IN_PROGRESS. Combo dở 409, thiếu grant 403, không ghi một phần.|
|Ảnh thành phẩm mới hoặc miễn E52|Nhận file anh, không URL, hoặc ID miễn đã duyệt đúng pet. Khi miễn, server tạo ghiChu và audit liên kết. Thiếu cả hai 400, sai liên kết 409. Ảnh cũ hay log thường không thay proof.|
|Quầy xác nhận khách đón kèm lý do và ID log|Kiểm lại cả hai grant, pet Hotel trước ngày trả, IN_PROGRESS, chưa invoice, maDichVuBo khớp mọi dòng còn chờ, không combo dở, chứng cứ mới nhất đúng người đang gán, file tồn tại hoặc E52 còn hợp lệ. READY + ReadyAt + audit actor/lý do/log. Không giao. Giữ tiền phòng, chỉ bỏ tiền buổi chưa làm. PAUSED/hủy/READY mới 409.|
|Đổi người kể cả đổi về người cũ, thêm hay sửa việc sau log|Vô hiệu proof cũ, E10b trả null, 409 khi dùng lại. Trừ việc bỏ buổi trong chính lệnh early-ready. KTV hiện tại phải xác nhận lại sau hoàn tất. Test race theo cả hai thứ tự commit.|
|Hai log xác nhận|Chọn log proof mới nhất theo thời điểm ghi server và ID trong thứ tự ghi tuần tự. Không lùi về log trước nếu mới nhất mất hiệu lực. Không chứng minh thứ tự với mutation khác thì yêu cầu chứng cứ mới.|
|Hai early-ready đồng thời|Một lần ghi READY. Cùng key và payload replay 200, khác key 409. Chỉ một audit chuyển trạng thái.|
|E18 thành công, lệnh quầy lỗi|Log đã commit còn nguyên. Tải lại ID, retry đúng key nếu không rõ kết quả. Nếu stale, tạo proof mới và command mới, không upload lại chỉ vì timeout.|
|Khách đổi ý|Trước lệnh quầy giữ IN_PROGRESS và chăm tiếp. Sau READY chưa giao vẫn hiện lưu trú, giữ giá, không tự lùi state hay tự giao. Quầy theo dõi, chuyển ca theo E16 trước khóa. Nếu cần mở lại việc ngoài transition đã duyệt, báo TL.|
|Upload xong DB rollback|Không log, dấu giờ, audit thành công hay replay thành công. Dọn đúng object mới theo cơ chế hiện có, kiểm orphan và retry không nhân bản. Không xóa ảnh đã commit.|

## FD-05/07 · gate TV2

**FR-V2-001 · QA14d.** BookingManagementService:301 chỉ đổi CHO_THU sang HUY. DA_DAP_UNG có thể còn nguyên sau hủy. TV2 B1 tính cùng điều kiện cho E43 và E42 trên booking thật, E42 đọc lại dưới khóa sau authorization và replay, xử lý hết hạn trước khi phân nhánh. Không tin trạng thái client.

|Điều kiện|E42 và E43|
|---|---|
|CHO_THU còn hiệu lực trên đơn hợp lệ|Thu thường, cờ muộn false|
|HET_HAN hoặc HUY thuộc luồng hết hạn/hủy toàn đơn trước nhận|Cho ghi muộn, cờ true, không đổi hạn hoặc mở lại đơn|
|DA_DAP_UNG + CANCELLED trước nhận có loại hủy toàn đơn hợp lệ|Cho ghi muộn cả no-show, hủy muộn, hủy đúng hạn hoặc STAFF_REJECTED, cờ true. Giữ G đúng chính sách|
|DA_DAP_UNG trên đơn hoạt động hoặc COMPLETED, hoặc chỉ suy từ CANCELLED sau E47|Không mở ghi muộn, cờ false, từ chối 409. E47 quyết toán riêng, thiếu căn cứ thì đối soát|

- [ ] Cả hai UI cần DEPOSIT_CONFIRM. E43 dùng cờ theo từng item, không gọi E10b từng dòng. E10b thêm choPhepGhiNhanTienMuon:bool ở cấp đơn nội bộ, false khi không cọc. TV1 A3 lấy từ cùng rule với B1. Để tránh A phụ thuộc B, TV1 F0 sở hữu duy nhất điều kiện eligibility thuần dùng chung trong backend/src/PetSpa.Api/Services/Billing/DepositAccounting.cs, TV2 review và nhận file sau F0. Chỉ A3/B1 gọi khi có projection thật, không bật thu muộn ở F0. E42 trả DepositDto cũ, tải lại E43 hoặc E10b sau ghi. Cảnh báo “Tiền đến muộn, không khôi phục giữ chỗ, tạo lệnh chờ hoàn”.
- [ ] Trước receipt sau no-show/hủy muộn, chứng minh suy lại G từ dữ liệu bền vững trước khi thay R. Khóa booking/cọc, ghi receipt và lệnh mới cùng transaction. R=300000, G=300000 → nhận 200000 → R=500000, G=300000, H=200000, F=0 → E45 F=200000, H không đổi. Không tăng lệnh chờ, K+G+H≤R và 0≤F≤H. Test reload, hai receipt cạnh tranh, replay, lỗi giữa hai ghi, STAFF_REJECTED (G=0), E70 không trừ F hai lần. Không chứng minh được thì khóa merge. Đọc G trước khi thêm GiaoDichThu, tạo lệnh mới đúng delta nhận thêm, không dành lại G. Nếu lịch sử mâu thuẫn dừng và đối soát.
- [ ] Chuẩn hóa chung trim, uppercase invariant cho cặp ngân hàng/mã, giữ số 0 đầu và ký tự nội bộ, loại trắng rỗng, kiểm độ dài sau chuẩn hóa. Lưu NganHang/MaGiaoDich ở GiaoDichThu. FR-009 và FR-V2-009 thay mã đề xuất DUPLICATE_TRANSACTION tại design §5 bằng 409 INVALID_TRANSITION đã có mapping ở cả hai controller khi chứng minh nguyên tử xuyên E42/E26 kể cả hai booking và hai kết nối PostgreSQL. SELECT đơn lẻ không đủ. Replay hợp lệ đi trước kiểm trùng. GiaoDichThuConfiguration:42 có filtered unique khi cả hai field khác null. Kiểm index trên DB test, giữ catch BankReceiptIndex của DepositService:226–231, bổ sung xử lý cùng constraint cho InvoiceService, rollback loser. Không dùng mã lỗi mới hoặc đổi controller. Không coi lịch sử null hay khác casing là đã được index bảo vệ.
- [ ] Mặc định 13A thủ công nếu chưa có bảo đảm. Một đầu mối tuần tự so sao kê, cặp chuẩn hóa, số tiền và thời điểm với cả hai loại receipt trước ghi, giữ giao dịch nghi trùng để Admin đối chiếu, ghi tham chiếu kiểm tra trong hồ sơ đối soát được phép. Sau timeout tra kết quả trước retry. Một Admin chi hoàn, so từng ID và E70 cuối ca. Evidence chỉ lưu ID giả lập, kết quả và SHA.

## FD-09 · snapshot self-cancel

WorkScheduleController, ScheduleDto và WorkScheduleService.CancelRegistrationAsync đã có tại baseline. Kiểm cả lớp authorization và ExecuteMutationAsync trước callback. Trong transaction, xác minh actor active, grant và chủ sở hữu từ registration hoặc metadata replay đáng tin khi đã xóa. Đối chiếu actor gốc, operation, registrationId và requestId trước trả snapshot. Khóa EmployeeScheduleLock theo nhân viên chủ đăng ký như E29, đọc lại ownership/state và replay sau chờ khóa. Ghi snapshot, audit và xóa nguyên tử. Nếu metadata sau xóa không đủ để kiểm owner thì chặn bàn giao.

**FR-005.** Chỉ thay policy SHIFT_CANCEL. Giữ E28/29/54/55. Dòng sống kiểm ownership trực tiếp. Dòng mất dùng audit SHIFT_CANCEL đúng loại DangKyCa và DoiTuongId, đối chiếu MaNhanVien trong snapshot. Actor khác không đủ quyền dùng key A trên target A trả 403, không tiết lộ snapshot. Không có target hay lịch sử thì 404 trong scope. Chỉ replay khi actor gốc, target, operation, key, fingerprint và quyền hiện tại khớp. Không tra requestId trần. Admin mất APPROVE không dùng REGISTER lấy dữ liệu người khác. Kiểm lại sau advisory lock, khóa chủ → slot ID tăng → registration như E29/E55 khi cần. Delete và audit chung transaction, lỗi giữa hai ghi phải rollback.

|Ca|AC23 và AC26|
|---|---|
|A rút PENDING của mình, kể cả sau đóng kỳ|200 snapshot trước xóa, đúng một lần. A replay khi còn quyền trả cùng snapshot kể cả sau xóa. Mất quyền 403.|
|B dùng key của A hoặc rút hộ không có quyền|403 không snapshot kể cả sau xóa. Cùng A đổi payload 409. ID chưa từng có, không replay trong scope 404.|
|A đăng ký lại khi mở|E28 key mới tạo ID mới. Replay cũ không xóa ID mới. Kỳ đóng không cho đăng ký mới.|
|E29 duyệt song song|Rút thắng thì duyệt 404. Duyệt thắng thì self 409. Không có kết quả cả hai cùng ghi thành công.|
|APPROVED hoặc REJECTED|Self 409. Admin xử lý APPROVED theo guard assignment và slot. REJECTED giữ lịch sử, không xóa để nộp lại.|

## JSON fixture D1 · dữ liệu giả lập

TV4 chuẩn bị mẫu tổng hợp E10b/E38 theo cùng pet. TV1 xuất mẫu từ SharedDtoContractTests cho kiểu đã có, TV2 giao E43/E49, TV3 giao E52→E18→early-ready. Dùng fixture tạm cho shape chưa sản xuất, thay bằng JSON serialize thật đã che khi module sẵn sàng trước G2. Kiểm null, omission, first/replay và actor. Không dùng pet chưa gán ở ví dụ dưới làm proof. E10b cấp đơn và E43 từng item cùng trả {"choPhepGhiNhanTienMuon":true} cho QA14d, false cho DA_DAP_UNG đang hoạt động.

GET I/hotel-stays?nhom=DANG_O&trang=1&kichThuocTrang=20. Đã nhận, chưa banGiaoAt và chưa traLaiAt kể cả hủy chờ trả. Nhận hôm nay chỉ đơn đủ điều kiện chưa nhận. Trả hôm nay và quá hạn chỉ pet còn ở. Sort quá hạn trước, ngày trả tăng, maChiTietDon tăng. Filter và page ở DB trước projection. checkInAt và tenNhanVienPhuTrach nullable, hai cờ boolean bắt buộc.

```json
{"success":true,"data":{"items":[{"maDon":31,"maChiTietDon":41,"tenThuCung":"Pet QA","tenLoaiPhong":"Standard","ngayNhan":"2026-12-20","ngayTra":"2026-12-22","checkInAt":"2026-12-20T09:00:00+07:00","trangThai":"IN_PROGRESS","tenNhanVienPhuTrach":null,"choTraLai":false,"quaHan":false}],"trang":1,"kichThuocTrang":20,"tongSo":1},"message":"OK"}
```

Delta E10b thuCung[0], E38 items[0] và OrderService tương ứng để ghép vào DTO đầy đủ cùng pet (không dùng cả mảng này làm response).

```json
[{"soDemChot":2,"checkInAt":"2026-12-20T09:00:00+07:00","maBangChungSanSang":51},{"ghiChuDiUng":null,"ghiChuSucKhoe":"QA","ngayTraHotel":"2026-12-22"},{"laPhatSinh":true}]
```

E18 payload nhánh miễn → 201 → body early-ready → ví dụ 409 stale.

```json
[{"requestId":"00000000-0000-4000-8000-000000000001","xacNhanHoanTatSom":true,"maNgoaiLeAnh":61,"maDichVuDaLam":[91]},
{"success":true,"data":{"maNhatKy":51,"loaiNhatKy":"CARE_EARLY_PROOF","ghiChu":"Miễn ảnh đã duyệt","anhUrl":null,"canNangTheoDoi":null,"tenTacGia":"KTV QA","ghiNhanAt":"2026-12-21T09:10:00+07:00"},"message":"OK"},
{"requestId":"00000000-0000-4000-8000-000000000002","maNhatKy":51,"lyDo":"Khách xác nhận đón sớm","maDichVuBo":[92,93]},
{"success":false,"data":null,"message":"Cần xác nhận lại công việc.","errorCode":"INVALID_TRANSITION","errors":[],"traceId":"qa-409"}]
```

E26 thiếu ngân hàng và snapshot rút ca dùng lại khi replay.

```json
[{"success":false,"data":null,"message":"Kiểm tra chứng từ.","errorCode":"VALIDATION_FAILED","errors":[{"field":"nganHang","message":"Bắt buộc khi chuyển khoản."}],"traceId":"qa-400"},
{"success":true,"data":{"maDangKy":71,"maNhanVien":81,"ngay":"2026-12-22","maCa":1,"trangThai":"PENDING","lyDoDieuChuyen":null,"tenNhanVien":null},"message":"OK"}]
```
