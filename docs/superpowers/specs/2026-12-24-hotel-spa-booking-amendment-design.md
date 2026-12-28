# Bổ sung đặt lịch Hotel và Spa · 24/12/2026

**Trạng thái:** PO đã yêu cầu sửa plan theo spec này. Master plan, năm handoff, checklist TV3 và ma trận QA đã cập nhật ngày 24/12. PO đã chốt O1–O4 và X1–X8 theo đề xuất ngày 24/12. API contract §5.2 và scope D20, §10 đã cập nhật ngày 24/12. Code chưa sửa.

Tài liệu này bổ sung cho [spec final 20/12](2026-12-20-final-business-completion-design.md). Chỗ nào hai bên khác nhau (liệt kê ở mục 5) thì theo tài liệu này. Phần còn lại của spec 20/12 giữ nguyên.

- Bản xem trước giao diện: [2026-12-23-final-business-preview.html](../../plans/2026-12-23-final-business-preview.html). Đây là mẫu tham khảo, không phải code để chép vào ứng dụng.
- Code đối chiếu: `origin/feat/sprint3-enterprise-readiness` tại `64d2024`. Chỉ đọc code, chưa build hay chạy test.
- Mã E03, E18, D20… tra trong `docs/design/api-contract.md` và `docs/requirements/scope-and-decisions.md`.

## 1. Quyết định PO đã chốt

| Mã | Quyết định |
|---|---|
| P1 | Phí chăm sóc riêng 50.000 đ mỗi đêm mỗi bé, một mức dù chọn mấy việc. Khoản khác thu bằng phụ phí. |
| P2 | Hotel được nhận và trả cùng ngày, kể cả cùng ca. |
| P3 | Bước 1 chọn luôn phòng và xem được tình trạng phòng. Các bước nằm ngang phía trên. "Quay lại" lùi từng bước, không nhảy từ bước 3 về bước 1. |
| P4 | Ngày nhận và ngày trả không được là ngày nghỉ của tiệm. Khi chọn ngày không cần kiểm có người trực hay không. |
| P5 | Đặt Hotel có thể không chọn dịch vụ Spa. |
| P6 | Khi ở Hotel, khách chọn được dịch vụ Spa, số buổi, cách mấy ngày, và xếp vào ca còn trống. |
| P7 | Khách đón sớm: buổi Spa chưa làm bị bỏ và không tính tiền. |
| P8 | Giao diện khách theo kiểu đặt vé tàu, máy bay. Quản lý cần có màn xem phòng. |

## 2. Chi tiết X1–X8 (PO chốt 24/12)

PO đã đồng ý cả bảng.

| Mã | Quyết định | Lý do |
|---|---|---|
| X1 | Việc chăm sóc riêng gồm: uống thuốc, ăn chế độ riêng, đi dạo hoặc chơi thêm, theo dõi sát. Chọn uống thuốc thì phải ghi tên thuốc và liều. | KTV cần thông tin này để làm đúng. |
| X2 | Chăm sóc riêng chỉ chọn lúc đặt. Phát sinh giữa kỳ thì quầy thu bằng phụ phí E22a. Bản xem trước cho bật giữa kỳ, phần đó bỏ. | Bớt một API và một cột dữ liệu. |
| X3 | Gửi trong ngày tính chăm sóc riêng một lần, 50.000 đ. | Có 0 đêm nhưng vẫn phát sinh việc. |
| X4 | Khoảng cách giữa hai buổi Spa từ 1 đến 7 ngày. Hệ thống ưu tiên cùng ca, né ca đầy và ngày nghỉ. Khách chỉnh được từng buổi. | Đủ cho kỳ ở thường gặp. |
| X5 | Cùng một bé, combo và tắm lẻ không xếp cùng ngày. | Combo đã gồm tắm. |
| X6 | Đón sớm: tiền phòng, phụ thu ca trả và phí chăm sóc riêng tính đủ tới ngày trả đã đặt. | Theo D07 và D20, chỉ Spa chưa làm được bỏ. |
| X7 | Combo đang làm dở phải làm xong mới cho về, và tính đủ. | Tránh tính tiền nửa combo. |
| X8 | Màn quản lý phòng đếm theo loại phòng và theo đêm, bấm vào ô thấy các bé đang giữ chỗ. Không đánh số từng phòng. | Dữ liệu hiện chỉ có số lượng theo loại phòng. |

## 3. Quy tắc và ví dụ tiền

### 3.1 Ngày, ca và công suất phòng

- Số đêm = ngày trả − ngày nhận. Phòng giữ các đêm từ ngày nhận đến trước ngày trả.
- Gửi trong ngày có 0 đêm nhưng vẫn giữ 1 suất phòng của ngày đó.
- Cùng ngày thì ca trả phải bằng hoặc sau ca nhận. Nhận chiều, trả sáng cùng ngày bị từ chối.
- Ngày nghỉ nằm giữa kỳ ở vẫn được, nhưng không xếp buổi Spa vào ngày đó.
- Đơn chỉ có Hotel không cần ca nhận có người trực.
- Buổi Spa nằm từ ca nhận đến ca trả. Khi lưu đơn, server kiểm lại từng ca và phòng trong cùng một giao dịch. Một buổi hết chỗ thì cả đơn không lưu, và lỗi chỉ rõ buổi nào.
- P4 chỉ nói về chọn ngày. Buổi Spa vẫn cần ca có KTV được duyệt như hiện nay, nên ca ở xa có thể chưa đặt được.

### 3.2 Công thức

```text
Tiền phòng     = giá đêm × số đêm            (0 đêm: 50% giá đêm, tính 1 lần)
Phụ thu ca trả = 50% giá đêm nếu ca trả bắt đầu từ 12:00  (không áp cho 0 đêm; PO chốt ở O1)
Chăm sóc riêng = 50.000 × max(1, số đêm)     (chỉ khi bé có chọn)
Spa            = giá theo cân nặng × số buổi
Cọc            = 30% × tổng các khoản trên
```

Mọi đơn giá và tỷ lệ được chốt lúc đặt. Đổi giá sau đó không ảnh hưởng đơn cũ. Giá Spa vẫn cân lại lúc nhận bé như hiện nay.

### 3.3 Ví dụ nghiệm thu

Phòng Tiêu Chuẩn 250.000 đ/đêm.

| Tình huống | Phòng | Chăm sóc riêng | Spa | Tổng | Cọc |
|---|---:|---:|---:|---:|---:|
| V1. 7 đêm, trả ca sáng, có chăm sóc riêng, tắm 3 buổi × 150.000 | 1.750.000 | 350.000 | 450.000 | 2.550.000 | 765.000 |
| V2. Gửi trong ngày, không thêm gì | 125.000 | 0 | 0 | 125.000 | 37.500 |
| V3. Gửi trong ngày, có chăm sóc riêng | 125.000 | 50.000 | 0 | 175.000 | 52.500 |
| V4. 2 đêm, trả ca chiều (O1) | 500.000 + 125.000 | 0 | 0 | 625.000 | 187.500 |

- **V5, đón sớm.** Đơn V1 đã cọc 765.000 đ, mới tắm 1 buổi. Bỏ 2 buổi (300.000 đ), tổng còn 2.250.000 đ, khách trả thêm 1.485.000 đ.
- **V6, cọc dư.** Gửi trong ngày kèm combo 620.000 đ: tổng 745.000 đ, cọc 223.500 đ. Khách đón trước khi làm combo: tổng còn 125.000 đ, dư 98.500 đ vào danh sách chờ hoàn.

### 3.4 Đón sớm

1. KTV đánh dấu buổi nào đã làm, kèm ảnh hoặc miễn ảnh như spec 20/12.
2. Quầy bấm "Khách đón sớm". Màn hình liệt kê buổi sẽ bỏ, số tiền giảm và số còn phải trả.
3. Quầy xác nhận kèm lý do. Trong một giao dịch, server bỏ các buổi chưa làm, trả lại chỗ của ca, tính lại tổng, chuyển bé sang READY và ghi audit.
4. Danh sách buổi quầy thấy đã khác với server (KTV vừa làm xong một buổi) thì trả 409, quầy tải lại. Không tự bỏ thêm hay bớt.

Dịch vụ phát sinh và combo chưa bắt đầu cũng được bỏ như buổi Spa. Combo đã làm một phần thì theo X7.

Đơn đã có hóa đơn hiệu lực thì không đón sớm theo luồng này.

E47 vẫn chỉ dùng khi tiệm không thể chăm tiếp, không dùng để khách đón sớm.

### 3.5 E47 dừng giữa kỳ (PO chốt 24/12)

Sau khi đã nhận bé, tiệm buộc dừng và Admin duyệt E47 trước ngày trả:

- Chăm sóc riêng tính theo số đêm đã ở, bỏ phụ thu ca trả. Đơn nhiều đêm dừng trước nửa đêm đầu thì cả hai là 0 đ.
- Đơn gửi trong ngày (0 đêm) đã nhận bé thì vẫn tính 50% giá đêm và chăm sóc riêng một lần.
- Tiền phòng vẫn theo số đêm thực tế, Spa theo phần đã làm, như spec 20/12 đã duyệt.
- Bé hủy khi chưa đến tiệm thì cả hai khoản là 0 đ.

**V7.** 3 đêm × 250.000 đ, trả ca chiều, có chăm sóc riêng: 750.000 + 125.000 + 150.000 = 1.025.000 đ, cọc 307.500 đ. Tiệm dừng sau 2 đêm: 500.000 + 100.000 = 600.000 đ, khách trả thêm 292.500 đ.

## 4. Hiện trạng code và phần phải làm

Đường dẫn backend tính từ `backend/src/PetSpa.Api/Services/`.

| Phần | Code hiện tại | Phải làm |
|---|---|---|
| Cùng ngày | `AvailabilityService.cs`, `BookingCreateService.cs` và dời lịch đều từ chối. `HotelCapacityCalculator.cs` ném lỗi khi ngày trả không sau ngày nhận. | Cho phép 0 đêm và giữ 1 suất. Sửa cả chỗ đếm tương tự ở `CapacityAdminService.cs`. |
| Ca trả | Chưa lưu. Giờ kết thúc đang lấy theo ca nhận. | Thêm ca trả vào E03, E04, E05 và dữ liệu đơn. |
| Tiền 0 đêm | Tính ra 0 đ. `InvoiceService.cs` từ chối lập hóa đơn khi số đêm ≤ 0. | Dùng chung một phép tính tiền phòng ở tạo đơn, check-in, hóa đơn và hủy. Dòng hóa đơn là 1 × 50% giá đêm. |
| Ngày nghỉ | Đã chặn ở tra chỗ, tạo đơn và dời lịch. | Giữ nguyên. Buổi Spa rơi vào ngày nghỉ cũng đã bị `SpaCapacityCalculator.cs` chặn, chỉ cần thêm test. |
| **Kiểm người trực** | **Ca nhận luôn bị kiểm có KTV được duyệt, kể cả đơn chỉ có Hotel. Trái P4.** | Đơn không có Spa ở ca nhận thì bỏ kiểm người trực, vẫn kiểm ca đang mở và ngày nghỉ. |
| Nhiều buổi | API tạo đơn đã nhận mỗi dịch vụ một ca riêng. Giao diện `LiveSpaBookingForm.vue` gán mọi dịch vụ vào một ca. | Chủ yếu làm giao diện xếp buổi. |
| Tra chỗ | E03 trả về lỗi đầu tiên và không kèm tình trạng phòng khi hết chỗ. | Thêm API ở mục 4.2. |
| Dời lịch E13 | Chuyển toàn bộ suất và phút như thể mọi buổi nằm ở ca nhận. | Giữ quyết định chặn E13 với đơn có Hotel. |
| **Hoàn tất buổi** | **READY tự đánh dấu mọi dịch vụ lẻ gốc là đã làm. E21 chỉ cho đánh dấu dịch vụ phát sinh.** | **Bắt buộc sửa trước khi mở nhiều buổi, nếu không khách bị tính tiền buổi chưa làm.** Xem 4.3. |
| Bỏ buổi | Trạng thái `HUY` đã có, hóa đơn đã bỏ qua dòng `HUY`. E21 có sẵn đoạn trả chỗ ca nhưng chỉ cho dịch vụ phát sinh. | Tách đoạn trả chỗ đó ra dùng chung cho đón sớm. |

### 4.1 Dữ liệu: cần một schema amendment

| Bảng | Cột đề xuất | Ghi chú |
|---|---|---|
| `don_dat_lich` | `ca_tra_id` (null) | D20 đã dự kiến. Đơn cũ để null và giữ cách tính cũ. |
| `chi_tiet_don` | `phi_cham_soc_moi_dem` (null) | Giá chốt lúc đặt. Null là không chọn. |
| `chi_tiet_don` | `viec_cham_soc` (null) | Danh sách việc và ghi chú thuốc. |

Tỷ lệ 50% (`tyLePhuThuCaTra`) và việc đơn có phụ thu ca trả hay không (`coPhuThuCaTra`) lưu vào `ChinhSachSnapshot` đã có. Hóa đơn và hủy đọc hai giá trị này, không xét lại giờ ca, vì Admin có thể sửa giờ ca sau khi khách đặt. Dòng hóa đơn chăm sóc riêng dùng loại `HOTEL` với tên riêng, vì ràng buộc hiện tại không cần sửa và báo cáo doanh thu tự cộng vào Hotel.

Không lưu phí này thành phụ phí: phụ phí không được tính vào cọc, và theo FR-001 đơn còn phụ phí thì khách không tự hủy được. Cũng không lưu thành dịch vụ Spa, vì sẽ chiếm chỗ của ca Spa.

Thay đổi đi qua nhánh `schema/amend-*`, cần TV2 và TV3 duyệt.

### 4.2 API đề xuất

| API | Thay đổi |
|---|---|
| E03, E04, E05 | Thêm `maKhungGioTra`. Thêm `chamSocRieng` cho từng bé ở E04, E05. Lỗi hết chỗ kèm ca hoặc đêm bị thiếu. |
| `GET` mới, công khai: tình trạng kỳ ở | Nhận từ ngày, đến ngày. Trả mỗi ngày: có nghỉ không, ca nào mở, còn bao nhiêu suất và phút, mỗi loại phòng còn mấy chỗ. Dùng cho bước 1 và xếp buổi Spa. Không trả tên khách hay tên bé. |
| `GET` mới, nội bộ: lịch phòng | Như trên theo loại phòng, kèm danh sách bé giữ chỗ. Cần quyền xem đơn. |
| E18 `xacNhanHoanTatSom` | Thêm `maDichVuDaLam[]`. Chỉ các dòng này thành đã làm, thay cho "mọi dòng lẻ gốc". |
| `early-ready` | Thêm `maDichVuBo[]`. Server so với các dòng còn chờ, khác thì trả 409. |
| E21 `COMPLETE` | Mở cho dịch vụ gốc. `CANCEL` vẫn chỉ cho dịch vụ phát sinh. |
| E10, E10b, E38, tra cứu đơn | Trả ca trả, việc chăm sóc riêng, ca và trạng thái từng buổi. Ghi chú thuốc chỉ hiện cho nội bộ. |

Client cũ không gửi trường mới vẫn chạy như trước.

### 4.3 READY ngày trả bình thường

READY không tự hoàn tất buổi thuộc ca đã qua nữa. Còn buổi chưa đánh dấu thì trả 409 và nêu tên buổi. Đơn chỉ có dịch vụ trong ca hiện tại giữ hành vi cũ. Trường hợp tiệm lỡ buổi nhưng khách vẫn ở tới ngày trả thì theo O2: quầy bỏ buổi kèm lý do, không tính tiền.

## 5. Câu nào trong tài liệu cũ bị thay

| Tài liệu | Nội dung cũ | Nội dung mới |
|---|---|---|
| scope D20 | Chỉ có hiệu lực ở Pha 2 | Bật phần gửi trong ngày và ca trả. Bật phụ thu ca chiều theo O1. |
| scope D20, Q02 | Trả sớm không giảm tiền, giữ giá cam kết | Chỉ áp cho phòng và chăm sóc riêng. Buổi Spa chưa làm thì bỏ (P7). |
| Spec 20/12 §1, §7 | Chưa bật 0 đêm, D20 ở nhóm Deferred | Rút phần gửi trong ngày khỏi Deferred. |
| Spec 20/12 §2, AC05 | Đón sớm cần đủ dịch vụ, không giảm giá | Cần mọi buổi **còn hiệu lực** đã xong sau khi bỏ buổi chưa làm. |
| Spec 20/12 §4A, E17 | Khách rời khi Spa chưa làm thì chuyển Admin theo chính sách hủy | Quầy xử lý bằng đón sớm. |
| Spec 20/12 §5 | E18 xác nhận mọi dòng lẻ gốc, `early-ready` không đổi giá | Theo mục 4.2. |
| Quyết định 15A | Không tự bỏ dòng gốc | Vẫn đúng khi cân lại giá. Ngoại lệ duy nhất là đón sớm. |
| Quyết định 19B | KTV xác nhận đủ việc | KTV xác nhận đúng những việc đã làm. |
| Master plan, Deferred | Wizard | Form đặt 3 bước vào phạm vi. |

Số phòng vật lý, gia hạn tự động và phân ca từng đêm vẫn để sau.

## 6. Có cần sửa plan trước không

**Có.** Năm handoff và master plan vẫn dùng được khung, nhưng phải sửa các chỗ dưới trước khi giao phần liên quan. Cỡ việc theo spec 20/12: S dưới nửa ngày-người, M 0,5–1, L 1–2. Đây là ước lượng thô.

| Tài liệu | Phải sửa | Phần mới | Giao ngay được? |
|---|---|---|---|
| Master plan | Thêm module G, rút "wizard" khỏi Deferred, cập nhật giờ và thứ tự ghi file | | Sửa trước |
| F0 | Bổ sung contract mục 4.2. Sửa FD-04: điều kiện "đủ việc" và "không đổi giá" | S–M | Sửa trước khi TV3 làm C1 |
| TV1 | A1, A2, A3 giữ nguyên. Nhận G1 | L | A1 được. A2 theo thứ tự cũ |
| TV2 | B1 giữ nguyên. B2 ghi E47 với đơn 0 đêm. B3 ghi hóa đơn có dòng bị bỏ và cọc dư. Nhận G2 | M | B1 được |
| TV3 | **C1 phải sửa:** đánh dấu từng buổi, READY, đón sớm bỏ buổi, trả chỗ ca. D2 giữ nguyên | M | **D2 được. C1 chờ sửa handoff** |
| TV4 | E1, E2 thêm xác nhận đón sớm có danh sách buổi bỏ, đánh dấu từng buổi. Nhận G3 | L | Phần không liên quan đặt lịch và đón sớm được |
| QA matrix | AC05 và QA09–11 đổi kết quả mong đợi. Thêm nhóm test ở mục 7 | S | Sửa cùng F0 |
| Checklist TV3 trước khi push | Sửa C13, C16 (việc chưa làm không còn chặn, trừ combo dở), C22 và C28 (tổng tiền có thể giảm do bỏ buổi). C04: bỏ buổi trong chính lệnh đón sớm không làm hỏng bằng chứng. Thêm N6–N9 | S | Phần D2 dùng được |

### Module G đề xuất

Tách phần đặt lịch mới thành module riêng, làm sau A, B, C để không hai người cùng sửa một file.

| Việc | Người đề xuất | File chính |
|---|---|---|
| G0 schema amendment | TV1 viết, TV2 và TV3 duyệt | Entity, configuration, migration |
| G1 đặt lịch, công suất, hai API mới | TV1 | `AvailabilityService`, `BookingCreateService`, `HotelCapacityCalculator`, `CapacityAdminService` |
| G2 tiền phòng trong ngày, chăm sóc riêng | TV2 | `InvoiceService`, `BillingSettlementHelper` |
| G3 form 3 bước, xếp buổi, lịch phòng | TV4 | `LiveSpaBookingForm.vue`, màn lịch phòng mới |

Thứ tự: **D → C (đã sửa) → A → B → G → E**. Phần E không đụng đặt lịch có thể làm trước G.

**Rủi ro lịch:** kế hoạch hiện chỉ dư 4 giờ cho cả nhóm trong 5 ngày làm song song, module G không vừa. Ngày 6–12 còn dư 47 giờ trên giấy, nhưng đó là phần đệm cho sửa lỗi và kiểm thử. Dùng cho G thì phần đệm này giảm. PO đã chốt ở O3: thêm ngày riêng cho G, không lấy phần đệm này.

## 7. Tiêu chí nghiệm thu

| Mã | Kết quả cần có | Người |
|---|---|---|
| N1 | Đặt cùng ngày, cùng ca thành công. Nhận chiều, trả sáng cùng ngày bị từ chối. | TV1 |
| N2 | Loại phòng còn 1 chỗ, hai đơn gửi trong ngày gửi đồng thời: chỉ một đơn thành công. Chạy trên PostgreSQL. | TV1 |
| N3 | Đơn chỉ có Hotel đặt được khi ca nhận chưa có người trực. Ngày nhận hoặc trả là ngày nghỉ bị từ chối. Ngày nghỉ giữa kỳ được ở, không xếp được Spa. | TV1 |
| N4 | Các ví dụ V1–V7 đúng tới từng đồng ở báo giá, cọc, hóa đơn và hoàn cọc. V4 theo O1. | TV2 |
| N5 | Ba buổi tắm lưu ở ba ca khác nhau, mỗi ca giữ đúng suất và phút. Một ca hết chỗ thì không lưu gì. | TV1 |
| N6 | Xong buổi 1 không làm buổi 2, 3 thành đã làm. KTV thấy đúng buổi của từng ngày. | TV3 |
| N7 | Đón sớm bỏ đúng buổi chưa làm, trả đúng chỗ ca, giữ tiền phòng. Gửi lại cùng yêu cầu không trả chỗ hai lần. | TV3 |
| N8 | KTV hoàn tất một buổi trong lúc quầy đang xác nhận: quầy nhận 409, không mất tiền buổi đã làm. | TV3 |
| N9 | Combo dở chặn đón sớm. | TV3 |
| N10 | Đơn có chăm sóc riêng, không có phụ phí: khách vẫn tự hủy được theo quy định cũ. | TV2 |
| N11 | Form 3 bước lùi từng bước mà không mất dữ liệu, dùng được bằng bàn phím và ở bề ngang 390px. Hotel không Spa gửi được. | TV4 |
| N12 | API công khai không lộ tên khách, tên bé hay ghi chú thuốc. | TV1 |
| N13 | Số trên lịch phòng khớp với số chỗ khi đặt, gồm cả đơn gửi trong ngày. | TV4, TV1 |
| N14 | Đơn tạo trước thay đổi vẫn xem, nhận, lập hóa đơn và trả được như cũ. | TV2 |

## 8. Quyết định O1–O4 (PO chốt 24/12)

E47 dừng giữa kỳ cũng đã chốt, xem mục 3.5.

| Mã | Câu hỏi | Đã chốt |
|---|---|---|
| O1 | Có bật phụ thu 50% khi trả ca chiều không? D20 đã ghi và bản xem trước đang tính. | Bật luôn, vì đã phải lưu ca trả. |
| O2 | Tiệm lỡ một buổi Spa mà khách vẫn ở tới ngày trả thì sao? | Quầy bỏ buổi đó kèm lý do, không tính tiền, giống đón sớm. |
| O3 | Module G vào đợt này hay đợt sau? | Làm C1 đã sửa trong đợt này. G làm sau khi A, B, C đã ghép, thêm ngày riêng thay vì lấy phần đệm kiểm thử. |
| O4 | Trang khách tự đặt và form tại quầy có dùng chung không? Plan chưa ghi rõ ai phụ trách trang khách. | Dùng chung một form, TV4 phụ trách. |
