# Màn việc spa của kỹ thuật viên · 27/12/2026

**Trạng thái:** Tuấn đã duyệt spec và C1–C3. Đã triển khai frontend từ ee2a153 theo xác nhận của Tuấn. Đã thử trên Chrome với dữ liệu giả lập. Chờ chụp ảnh trên điện thoại thật. Xem [kết quả kiểm tra](../plans/2026-12-27-technician-care-screen-plan.md).

- Code đối chiếu: `origin/feat/sprint3-enterprise-readiness` tại `1e1ff18`, xem lại tại `ee2a153`: các file của màn này không đổi. Chỉ đọc code, chưa chạy app, chưa chạy test.
- Mã E17, E38… tra trong `docs/design/api-contract.md`.
- Đây là màn đầu trong ba màn làm lại. Lịch booking và lịch làm việc có spec riêng.
- Ba điểm Tuấn chốt và những điều nhỏ mình tự chọn nằm ở mục 11.

## 1. Vấn đề

Kỹ thuật viên (KTV) mở màn này nhiều lần trong ca, tay có thể đang ướt, bằng điện thoại hoặc máy tính. Màn hiện tại khó dùng vì:

| Hiện nay | Hậu quả |
|---|---|
| Bấm một bé thì khung thao tác mở **bên dưới** cả bảng | Phải cuộn đi cuộn lại, dễ nhầm bé |
| Muốn làm gì cũng phải chọn trong ô "Hành động" rồi bấm "Xác nhận hành động" | Ba, bốn thao tác cho việc chỉ cần một nút |
| Thẻ không ghi vì sao bé đang tạm dừng | Phải mở nhật ký ra đọc |
| "Quá hạn" tính theo ca **đầu tiên** của đơn | Bé ở Hotel 3 ngày, buổi spa ở ngày thứ 3, vẫn bị báo "Quá hạn 2 ngày" |
| Mỗi trang có 20 bé, bộ lọc ca lại chạy trên trình duyệt | Số đếm sai khi có hơn 20 bé |
| Việc chăm sóc riêng (uống thuốc, ăn riêng) máy chủ có gửi nhưng màn hình không hiện | KTV không biết bé cần uống thuốc |
| Admin xem bé của người khác thấy "Dị ứng: Chưa ghi nhận" | Hiểu nhầm là bé không dị ứng. Thật ra máy chủ đang ẩn thông tin |

## 2. Mục tiêu

- Mở màn ra là biết: bé nào đang làm, bé nào chờ, bé nào cần để ý.
- Việc hay làm nhất (bắt đầu, làm tiếp, tích bước) chỉ cần **một lần bấm**, ngay trên thẻ của bé.
- Khi chưa báo xong được, màn hình nói rõ vì sao.
- Dùng tốt trên điện thoại 375px và máy tính.

**Không làm trong đợt này**

- Không sửa backend, API, database hay quyền.
- Không làm phần của quầy: tiếp nhận bé, đổi KTV, thêm dịch vụ phát sinh, bàn giao.
- Không thêm chỗ tích "đã cho uống thuốc". Hệ thống chưa có chỗ lưu, KTV ghi vào nhật ký.
- Không sửa màn mock `MockStaffCareTasksView.vue`.

**Coi là thất bại nếu** màn đẹp hơn nhưng KTV bỏ sót dị ứng, bấm nhầm bé, hoặc mất chức năng đang có.

## 3. Luật máy chủ phải theo

Các luật này đã có trong `CareService.cs` và `CareOperation.cs`. Giao diện chỉ diễn giải, máy chủ vẫn là nơi quyết định.

- KTV chỉ thấy bé được giao cho mình. KTV chỉ thao tác được trong **ca đã duyệt đang diễn ra**, ngoài ca nhận lỗi 403.
- Trạng thái: chờ làm → đang làm ⇄ tạm dừng, đang làm → chờ bàn giao. Không quay lại được.
- Tạm dừng phải có lý do, tối đa 2000 ký tự.
- Báo xong phải có ảnh, hoặc mã miễn ảnh do Admin duyệt cho đúng bé đó.
- Bé ở Hotel chưa tới ngày trả thì chưa báo xong được.
- Phần của combo và dịch vụ phát sinh phải xong hết mới báo xong được.
- Tích bước rồi thì không bỏ được.

## 4. Các hướng đã cân nhắc

| Hướng | Được | Mất |
|---|---|---|
| **A. Danh sách theo trạng thái, thao tác ngay trên thẻ, chi tiết mở bên cạnh** (đã chọn) | Ít bấm nhất. Điện thoại và máy tính dùng chung một bố cục | Phải viết lại phần thẻ |
| B. Giữ bảng 4 cột, chuyển khung thao tác lên cạnh | Sửa ít nhất | Bốn cột không vừa điện thoại, vẫn phải chọn hành động từ danh sách xổ xuống |
| C. Mỗi bé một trang riêng | Trang rộng, nhiều chỗ | Làm hai, ba bé cùng lúc phải ra vào liên tục |

Tuấn chọn A khi chốt bản xem trước. Lý do: KTV thường làm vài bé xen kẽ, nên cần thấy tất cả và bấm được ngay.

## 5. "Việc hôm nay" nghĩa là gì

Mục này trả lời câu hỏi còn treo ở M-09 của spec sửa lỗi tester.

**Buổi** là các dịch vụ của bé có cùng ngày và cùng ca. **Buổi tới** là buổi sớm nhất còn dịch vụ chưa làm.

| Bé | Hiện ở đâu |
|---|---|
| Không ở Hotel, đang làm, tạm dừng hoặc chờ làm | Việc hôm nay nếu chưa quá hạn 3 ngày (kể cả sót từ 1–2 ngày trước); quá hạn từ 3 ngày trở lên vào nhóm thu gọn "Việc cũ chưa xong (N)" |
| Ở Hotel và đang tạm dừng, hoặc buổi tới là hôm nay hay ngày đã qua, hoặc đã tới ngày trả | Việc hôm nay (nếu đã qua ngày trả và quá hạn từ 3 ngày trở lên thì vào "Việc cũ chưa xong (N)") |
| Ở Hotel, hôm nay không có gì phải làm | Nhóm riêng "Đang lưu trú" |
| Đã báo xong | Nhóm "Chờ bàn giao" |

Ví dụ: Bông ở Hotel từ 27/12 tới 30/12, có buổi tắm ngày 29/12.

- 27 và 28/12: Bông nằm ở "Đang lưu trú", ghi "Buổi tới: Ca sáng 29/12".
- 29/12: Bông lên nhóm "Chờ làm" hoặc "Đang làm".
- 30/12: Bông lên danh sách việc để báo xong trước khi khách đón.

Không dùng bộ lọc ngày của API, vì nó tính theo ngày bắt đầu đơn nên sẽ giấu mất Bông. "Hôm nay" tính theo giờ Việt Nam.

**Bé làm trễ:** ngày của buổi tới đã qua thì thẻ ghi "Trễ từ 26/12" và lên đầu nhóm. Nếu mọi buổi đã làm mà chưa báo xong thì tính theo ngày trả (Hotel) hoặc ngày của buổi cuối. Riêng các việc quá hạn từ 3 ngày trở lên được gom vào nhóm thu gọn "Việc cũ chưa xong (N)" đặt dưới việc hôm nay để không che việc trong ngày mà vẫn mở ra thao tác được. Ngoại lệ: bé Hotel còn đang ở hoặc đúng ngày trả (`ngayTraHotel >= hôm nay`) không bao giờ vào "Việc cũ chưa xong", vẫn nằm ở việc hôm nay và vẫn ghi "Trễ từ …"; chỉ khi đã qua ngày trả mới áp dụng quy tắc 3 ngày như bé chỉ làm spa.

**Đồng hồ "còn … phút":** API chỉ gửi giờ kết thúc cho ca đầu của đơn. Vì vậy chỉ hiện đồng hồ khi buổi tới đúng là ca đó. Các buổi khác chỉ ghi tên ca và ngày. Thà không có đồng hồ còn hơn báo sai.

## 6. Màn hình

### 6.1. Bố cục

```
Việc spa hôm nay                         [Tải lại]
Chủ nhật 27/12 · 5 bé cần làm, 1 bé chờ bàn giao
[Cả ngày] [Ca sáng] [Ca chiều]

Đang làm   2 bé
┌ Mochi ›          Chó, size M, 8 kg ┐
│ ⚠ Dị ứng: thịt gà                  │
│ Combo Spa thư giãn                 │
│ Ca sáng, xong trước 12:00 (còn 45 phút)
│ ☑ Tắm & sấy                        │
│ ☐ Chải lông rụng                   │
│ [Báo xong]  [Tạm dừng]             │
│ Còn 1 bước chưa tích               │
└────────────────────────────────────┘
Tạm dừng   1 bé
Chờ làm    2 bé
Đang lưu trú   1 bé
Chờ bàn giao   1 bé
```

- Nhóm nào trống thì ẩn. Mọi nhóm trống thì hiện: "Chưa có bé nào. Quầy giao bé sẽ hiện ở đây."
- Nút lọc ca lấy từ các buổi đang có, chỉ hiện khi có từ hai ca. Lọc áp dụng cho nhóm việc hôm nay, không ẩn "Đang lưu trú" và "Chờ bàn giao". Lọc ra trống thì ghi "Ca này chưa có bé nào."
- "Đang lưu trú" và "Chờ bàn giao" là các dòng gọn, có nút **Chi tiết**. Dòng lưu trú ghi buổi tới hoặc ngày trả, kèm việc chăm sóc riêng, ví dụ "Uống thuốc, đi dạo".
- Admin vẫn có **Của tôi / Tất cả**, mặc định Tất cả. Xem Tất cả thì thẻ ghi thêm tên người phụ trách.
- Bỏ nút đổi Bảng / Danh sách và ô lọc trạng thái, vì các nhóm đã thay chúng.

### 6.2. Thẻ của bé

Thứ tự từ trên xuống:

1. Tên bé (bấm để mở chi tiết), loài, size, cân nặng.
2. Dị ứng, nền đỏ nhạt. Chỉ hiện khi có.
3. Lưu ý sức khỏe, nền vàng nhạt. Lấy `ghiChuSucKhoe`, không có thì lấy ghi chú lúc tiếp nhận như hiện nay.
4. Chăm sóc riêng nếu có.
5. Cảnh báo khách (`canhBao`) nếu có, giữ như hiện nay.
6. "Đang dừng vì: …" khi tạm dừng. Lấy ghi chú của nhật ký `CARE_PAUSE` mới nhất.
7. Tên dịch vụ, ca, đồng hồ, phòng nếu ở Hotel.
8. Các bước cần tích, từ lúc bé bắt đầu làm.
9. Nút thao tác.

### 6.3. Nút theo trạng thái

| Trạng thái | Nút | Bấm vào thì |
|---|---|---|
| Chờ làm | **Bắt đầu làm** | Gửi luôn |
| Tạm dừng | **Làm tiếp** | Gửi luôn |
| Đang làm | **Báo xong**, Tạm dừng | Mở form ngắn ngay trong thẻ |
| Chờ bàn giao | Không có | |

Bé ở "Đang lưu trú" không có nút trên dòng. Nút nằm trong phần chi tiết, vì bé phải được bắt đầu làm thì mới có thể đón sớm.

**Form tạm dừng:** ô "Vì sao tạm dừng Mochi?" và ba lý do bấm nhanh: "Bé căng thẳng, cần nghỉ", "Chờ khách đồng ý", "Lông rối nặng". Để trống thì báo lỗi ngay dưới ô.

**Form báo xong:** một ô lớn để chụp hoặc chọn ảnh. Bấm "Không chụp được ảnh?" thì đổi sang ô nhập mã miễn ảnh do quản lý cấp. Có cả hai thì gửi ảnh, như hiện nay.

Cả trang chỉ mở một form một lúc.

### 6.4. Các bước cần tích

- Luôn là bước: từng phần của combo, và dịch vụ phát sinh.
- Dịch vụ lẻ bình thường: chỉ thành bước khi bé ở Hotel hoặc có từ hai buổi. Bé một buổi thì máy chủ tự hoàn tất khi báo xong, không bắt KTV tích thêm.
- Buổi của ngày sau: hiện mờ, chưa tích được, ghi "tích được từ 30/12".
- Chỉ tích được khi bé đang làm. Dưới danh sách có dòng "Tích rồi không bỏ được." khi còn bước tích được.

### 6.5. Khi chưa báo xong được

Nút **Báo xong** bị khóa và có một dòng lý do. Chỉ hiện lý do đầu tiên gặp:

1. Bé ở Hotel chưa tới ngày trả: "Trả phòng 30/12." kèm nút "Khách muốn đón sớm" mở thẳng phần đó trong chi tiết.
2. Còn buổi ở ngày sau: "Còn buổi Tắm & sấy ngày 29/12."
3. Còn bước: "Còn 2 bước chưa tích."

Trường hợp giao diện không biết trước, máy chủ từ chối thì hiện đúng câu của máy chủ trong thẻ.

### 6.6. Chi tiết

- Máy tính (trên 900px): cột phải rộng 380px, danh sách vẫn dùng được.
- Điện thoại và máy tính bảng dọc (tới 900px): tấm trượt từ dưới lên. Dùng `Dialog` của PrimeVue với `position="bottom"`, nó đã lo giữ focus và phím Esc.

Nội dung:

- Bé, chủ và 4 số cuối điện thoại, dịch vụ theo từng buổi, phòng, ngày trả, tình trạng lông, dị ứng, sức khỏe, chăm sóc riêng kèm ghi chú thuốc.
- Mỗi dịch vụ hiện một lần, không có ô tích. Buổi của ngày sau ghi "Đến ngày mới tích được". Bé đang lưu trú không có nút **Báo xong** ở đây.
- Dị ứng trống: "Chưa ghi nhận". Nếu người xem **không phải** người phụ trách: "Chỉ người phụ trách xem được". Sức khỏe và ghi chú thuốc cũng vậy.
- Nhật ký: giờ, nội dung, ảnh. Nhật ký đón sớm vẫn có nhãn "Bằng chứng đón sớm".
- Ghi thêm: ghi chú tối đa 2000 ký tự, ảnh tùy chọn, phải có ít nhất một thứ.
- "Khách muốn đón sớm": thu gọn, chỉ có khi bé ở Hotel và đang làm. Giữ nguyên luật: chọn buổi lẻ đã làm, thêm ảnh hoặc mã miễn ảnh.
- **Không hiện** mã theo dõi, giá, số điện thoại đầy đủ và mã nội bộ, như hiện nay.

## 7. Lỗi và trường hợp khó

| Trường hợp | Màn hình làm gì |
|---|---|
| Đang gửi | Khóa các nút gửi trên cả trang để không bấm trùng |
| Mất mạng, chưa rõ kết quả | Thẻ ghi "Chưa rõ máy chủ đã nhận chưa." và nút **Thử lại**. Thử lại gửi đúng yêu cầu cũ (cùng `requestId`) nên không bị ghi hai lần. Các thao tác khác, đổi bé và đóng chi tiết bị khóa tới khi rõ kết quả |
| 403 | Xóa ngay thông tin bé khỏi màn hình rồi tải lại, như hiện nay. Thêm câu: "Bạn chỉ thao tác được trong ca đã duyệt và với bé được giao cho mình." |
| Người khác vừa đổi trạng thái | Hiện câu của máy chủ và tải lại |
| Đổi tài khoản | Xóa sạch bé đang chọn, form và ảnh |
| Chọn ảnh sai loại hoặc quá lớn | Bỏ cả ảnh cũ, báo lỗi ngay ô ảnh |
| Tải danh sách lỗi | Hiện lỗi và nút Tải lại, không hiện "chưa có bé nào" |
| Thao tác thành công | Thông báo ngắn "Đã bắt đầu làm Mochi", có `role="status"` |

**Cập nhật danh sách:** tải lại khi bấm Tải lại, sau mỗi thao tác, khi có sự kiện `petspa-workspace-updated` như hiện nay, và khi người dùng quay lại tab. Không tự tải khi đang mở form hoặc đang viết dở, vì mở máy ảnh trên điện thoại cũng tính là rời tab.

**Số bé mỗi lần tải:** xin 100, mức tối đa API cho phép, để lọc và đếm đúng. Quá 100 bé thì hiện lại nút chuyển trang và ghi "Trang Y · X bé (đếm theo trang này)".

## 8. Hình thức và tiếp cận

Theo bản xem trước, dùng font, màu và class đang có.

- Nút chính màu cam đậm `#c2410c`, chữ trắng, thay cho dải chuyển màu hiện nay vì chữ trắng trên phần cam sáng khó đọc.
- Mỗi thẻ chỉ có một nút màu cam. Nền màu chỉ dành cho cảnh báo.
- Nút và ô tích cao ít nhất 44px. Chữ tương phản ít nhất 4.5:1.
- Trạng thái luôn có chữ, không chỉ có màu.
- Dùng được hết bằng bàn phím. Mở form thì focus vào ô đầu, đóng thì focus về nút cũ.
- Chuyển động 150–250ms, tắt khi máy bật giảm chuyển động.
- `<h1>` do `AppLayout` tạo từ `route.meta.title`, màn này không tạo thêm. Đổi title của route thành "Việc spa hôm nay". Tên menu "Thực hiện dịch vụ" giữ nguyên.

## 9. Phần code bị ảnh hưởng

| File trong `frontend/src` | Thay đổi |
|---|---|
| `utils/careTasks.js` (mới) | Hàm thuần: gom buổi, tìm buổi tới, xếp nhóm, đếm bước còn lại, lý do chưa báo xong được |
| `components/care/LiveSpaCareTasks.vue` | Giữ phần gọi API, thử lại, 403, đổi tài khoản. Thay phần giao diện |
| `components/care/CareBoard.vue` | Đổi từ bảng cột sang các nhóm |
| `components/care/CarePetCard.vue` | Thẻ mới: thông tin của bé |
| `components/care/CarePetActions.vue` (mới) | Các bước, nút và hai form ngắn. Dùng cho cả thẻ lẫn chi tiết của bé lưu trú |
| `components/care/CarePhotoField.vue` (mới) | Ô chọn ảnh, dùng cho báo xong và nhật ký |
| `utils/shrinkImage.js` (mới) | Thu nhỏ ảnh trên 5 MB (C2) |
| `components/booking/LiveSpaBookingForm.vue` | Chỉ đổi chỗ lấy tên các việc chăm sóc riêng, để hai màn dùng chung |
| `components/care/CarePetDetail.vue` (mới) | Nội dung chi tiết, dùng chung cho cột phải và tấm trượt |
| `router/index.js` | Đổi title của route |
| `assets/main.css`, `assets/booking.css`, `layouts/AppLayout.vue` | Màu nút chính (C3) |

Luồng dữ liệu không đổi: E38 lấy danh sách, E17 đổi trạng thái, E18 ghi nhật ký, E21 và E61 tích bước. Không thêm thư viện, không đổi `useSpaCommand` hay store.

**Hiệu năng:** máy chủ ký link cho từng ảnh nhật ký, nên thời gian tải tăng theo số bé thật chứ không theo con số 100. KTV thường chỉ có vài bé. Admin xem Tất cả là trường hợp nặng nhất, cần đo khi làm.

**Để người làm tự quyết:** cách chia class, tên biến, số cột thẻ theo bề rộng, kiểu hiện thông báo ngắn.

## 10. Kiểm tra

**Tiêu chí nghiệm thu**

| AC | Kiểm tra |
|---|---|
| AC1 | Bé chờ làm: một lần bấm trên thẻ là gửi START, không phải mở chi tiết |
| AC2 | Bé Hotel có buổi ngày 29/12: ngày 27 nằm ở "Đang lưu trú" và không báo quá hạn, ngày 29 nằm ở việc hôm nay |
| AC3 | Bé không ở Hotel còn sót từ hôm trước vẫn hiện, ghi "Trễ từ …" và đứng đầu nhóm |
| AC4 | Bé tạm dừng hiện lý do của lần dừng mới nhất |
| AC5 | Combo còn phần chưa làm thì Báo xong bị khóa và ghi đúng số bước. Tích hết thì mở |
| AC6 | Bé Hotel chưa tới ngày trả: Báo xong bị khóa, ghi ngày trả và mở được phần đón sớm |
| AC7 | Báo xong không có ảnh lẫn mã miễn ảnh thì không gửi |
| AC8 | Mất mạng rồi Thử lại: cùng `requestId`, các thao tác khác bị khóa |
| AC9 | 403: tên bé, dị ứng, sức khỏe biến mất ngay, kể cả khi tải lại bị lỗi |
| AC10 | Admin xem bé của người khác thấy "Chỉ người phụ trách xem được", không thấy "Chưa ghi nhận" |
| AC11 | Việc chăm sóc riêng hiện ở thẻ hoặc dòng lưu trú và trong chi tiết. Không hiện giá |
| AC12 | Ở 375×812 và 1440×900: không cuộn ngang, nút cao từ 44px, làm hết một bé từ bắt đầu tới báo xong được |
| AC13 | Dùng bàn phím mở chi tiết, Esc để đóng, focus về đúng chỗ |
| AC14 | Ảnh JPEG 8 MB được thu nhỏ xuống dưới 5 MB và gửi được. File không phải ảnh vẫn bị từ chối |

**Test tự động**

- Test mới cho `careTasks.js`: AC2, AC3, AC5, AC6 và mốc nửa đêm giờ Việt Nam.
- Sửa `LiveSpaCareTasks.spec.js`, `LiveCareComboAndExtras.spec.js`, `CareBoard.spec.js` theo giao diện mới, **giữ nguyên điều chúng bảo vệ**: cùng `requestId`, 403 xóa thông tin, ảnh thắng mã miễn ảnh, không lộ mã theo dõi và giá, đổi tài khoản thì xóa sạch.
- Sửa test đầu của `tests/integration/phase2SpaWorkflow.spec.js`, vì nó bấm qua khung thao tác cũ.
- `tests/unit/headingOutline.spec.js` vẫn phải qua.

**Chạy tay:** AC12 và AC13 trên trình duyệt, cộng một lần chụp ảnh bằng điện thoại thật.

## 11. Các điểm đã chốt

Tuấn chốt cả ba ngày 27/12.

| Mã | Quyết định |
|---|---|
| C1 | "Việc hôm nay" theo mục 5. Bé Hotel hôm nay không có việc nằm ở nhóm "Đang lưu trú" |
| C2 | Ảnh trên 5 MB được thu nhỏ trên trình duyệt trước khi gửi, không thêm thư viện. Không thu nhỏ được thì báo lỗi như cũ |
| C3 | Nút cam đậm đổi ở chỗ dùng chung một lần, cả app đồng bộ. Đây là thay đổi duy nhất chạm màn khác nên làm commit riêng |

Những điều nhỏ mình tự chọn, sửa lại được:

- Khác bản xem trước: "bé đã xong" đổi thành "bé chờ bàn giao", vì bé đã giao cho khách không còn trong danh sách của API.
- Khác bản xem trước: tiêu đề "Việc của bạn hôm nay" đổi thành "Việc spa hôm nay", vì Admin mở màn này thấy cả bé của người khác. Nút lọc chỉ hiện những ca đang có bé.
- Khác bản xem trước: thêm nhóm "Đang lưu trú", chăm sóc riêng, cảnh báo khách, các lý do chưa báo xong được. Lý do tạm dừng dài tối đa 2000 ký tự thay vì 1000, theo API.
- Bỏ ô ghi chú khi bắt đầu, làm tiếp và báo xong. Cần ghi thì dùng "Ghi thêm" trong chi tiết.
- Bé có nhiều buổi phải tích từng buổi lẻ, chặt hơn máy chủ một chút, để giờ hoàn tất ghi đúng.
- Tự tải lại khi quay về tab.

## 12. Thứ tự và rủi ro

- Làm **sau** khi đợt sửa lỗi tester đã merge, vì đợt đó quy định không đổi màu và bố cục.
- Trước khi viết code, so lại spec với code mới nhất.
- Rủi ro lớn nhất là làm hỏng phần thử lại và 403 khi viết lại giao diện. Các test cũ ở mục 10 canh việc này.
- Chưa xem dữ liệu thật, nên chưa biết Admin xem Tất cả thường có bao nhiêu bé.
