# Màn lịch làm việc · 27/12/2026

**Trạng thái:** Đã triển khai frontend và kiểm tra AC1–AC19 bằng dữ liệu test. Đã đo E27 và `getStayAvailability` trên backend thật với PostgreSQL test cục bộ. Cả 44 lượt đều dưới 2 giây, xem Task 7 bước 4 trong plan. Tuấn duyệt ngày 27/12/2026, đã sửa theo hai lần review cùng ngày. Plan: [2026-12-27-work-schedule-screen-plan.md](../plans/2026-12-27-work-schedule-screen-plan.md). Hướng giao diện đã chốt qua bản xem trước cục bộ `docs/plans/2026-12-27-ba-man-hinh-preview.html`.

- Code đối chiếu: `origin/feat/sprint3-enterprise-readiness` tại `ee2a153`. Khi triển khai đã đối chiếu lại đến `68ceaec`. Hai PR #114 và #115 không thay đổi API hay nghiệp vụ lịch.
- Chỉ sửa frontend. Không đổi API, schema, quyền hay thư viện.
- Gồm hai màn dùng chung một component: `/admin/staff-schedule` (quản lý) và `/staff/dashboard` (nhân viên).

## 1. Vấn đề

| Hiện nay | Hậu quả |
|---|---|
| Quản lý thấy hai bảng cùng một dữ liệu: bảng theo nhân viên và bảng ca × ngày | Không biết nhìn bảng nào, thao tác ở hai nơi khác nhau |
| **Lỗi:** đợt đăng ký đã đóng thì bảng dưới ẩn yêu cầu chờ duyệt và mọi nút | Quản lý không duyệt được ở đó, dù máy chủ vẫn cho phép |
| **Lỗi:** quản lý hủy ca, hộp thoại hỏi lý do hiện ra, bấm "Cancel" thì ca **vẫn bị hủy** | Mất ca ngoài ý muốn |
| **Lỗi:** thẻ "Ca sắp tới" chỉ tính trong tuần đang xem | Nhân viên xem tuần sau thì bị báo sai là chưa có ca |
| Yêu cầu chờ duyệt ở tuần khác không hiện ở đâu | Quản lý bỏ sót |
| Nhân viên phải chọn ô rồi tìm nút ở khung khác; trên điện thoại khung đó nằm rất xa bên dưới | Đăng ký ba ca mất nhiều lần cuộn |
| Đợt "Sắp mở" vẫn hiện nút đăng ký | Bấm vào là bị máy chủ từ chối |
| Chữ 10–11px, bảng rộng tối thiểu 640–760px, ô không bấm được bằng bàn phím | Khó dùng trên điện thoại |

## 2. Mục tiêu

1. Quản lý mở màn là biết: bao nhiêu yêu cầu chờ duyệt, ca nào có khách mà chưa ai được duyệt.
2. Quản lý duyệt lần lượt mọi yêu cầu, không cần đi tìm từng tuần.
3. Nhân viên đăng ký một ca bằng một lần bấm.
4. Nhân viên luôn thấy đúng ca tiếp theo của mình.
5. Dùng được ở 360px và bằng bàn phím.

**Không làm trong đợt này:** duyệt nhiều ca một lần, danh sách nhân viên chưa đăng ký, xếp ca tự động, sửa hoặc xóa đợt đăng ký, báo lý do từ chối cho nhân viên, sửa các màn Mock.

**Coi là thất bại nếu:** ghi "đủ người" ở bất kỳ đâu (màn này chỉ biết ca đã có ai được duyệt chưa, không biết đủ sức nhận khách chưa); hoặc làm mất thao tác nào đang có (đăng ký, rút, duyệt, từ chối, hủy, chuyển ca, mở đợt).

## 3. Luật máy chủ phải theo

- **Quyền:** `ADMIN` không tự có mọi quyền. Máy chủ đòi quyền được cấp riêng cho từng việc: xem lịch và đợt cần `SCHEDULE_REGISTER`; duyệt, hủy, chuyển, mở đợt cần vai trò `ADMIN` và `SCHEDULE_APPROVE`; đọc khách đã đặt cần `SYSTEM_CONFIG`. `auth.can` luôn cho `ADMIN` qua, nên màn này kiểm bằng `hasExplicitGrant` có sẵn trong `utils/permissions.js`.
- **Lịch của ai:** `ADMIN` đọc E27 mà không gửi mã nhân viên thì nhận lịch của **mọi người**, và hủy được ca của người khác. `ADMIN` cũng vào được `/staff/dashboard`, nên màn nhân viên phải tự lọc chỉ giữ ca của người đang đăng nhập.
- **Đăng ký:** ngày phải nằm trong một đợt đang mở ngay lúc bấm. Không được trùng giờ với ca mình đang chờ hoặc đã chốt.
- **Bị từ chối:** không đăng ký lại đúng ca và ngày đó được nữa. Ca đã rút hoặc bị quản lý hủy thì đăng ký lại được, khi đợt còn mở.
- **Rút ca:** nhân viên chỉ rút được ca đang chờ duyệt, kể cả khi đợt đã đóng.
- **Duyệt, từ chối, hủy, chuyển ca:** quản lý làm được cả sau khi đợt đóng (UC50).
- **Chuyển ca:** chỉ với ca đã chốt, bắt buộc có lý do (tối đa 1000 ký tự). Ngày đích không cần nằm trong đợt đăng ký, nhưng vẫn theo điều kiện của ca đích: ca đang dùng, luật ngày nghỉ, không trùng giờ, không phải ca người đó từng bị từ chối. Máy chủ không cho thì ca cũ giữ nguyên.
- **Hủy hoặc chuyển ca đã chốt** có thể bị từ chối vì nhân viên còn bé đang phụ trách, hoặc vì ca không còn đủ sức nhận khách. Giao diện không đoán trước được (`soPetDuocGan` đếm cả bé đã xong), nên hiện đúng thông báo của máy chủ.
- **Ca đã ngừng:** quản lý tắt được một ca khi ca đó còn yêu cầu chờ duyệt. Ca đã tắt không còn trong danh sách giờ ca, nhưng yêu cầu cũ vẫn còn: nhân viên rút được, quản lý từ chối hoặc hủy được, không duyệt được.
- **Ngày nghỉ:** chỉ người có quyền `CARE_UPDATE` được đăng ký, để trực lưu trú. Vì vậy ngày nghỉ vẫn có thể có người làm.

## 4. Các hướng đã cân nhắc

| Hướng | Ưu | Nhược |
|---|---|---|
| **A. Một bảng theo nhân viên, hàng chờ ở khung bên; nhân viên bấm thẳng vào ô (chọn)** | Bỏ được bảng trùng, đúng bản xem trước, không cần backend | Viết lại phần hiển thị |
| B. Giữ hai bảng, chỉ sửa lỗi và cỡ chữ | Ít việc nhất | Vẫn rối, trái hướng đã chốt |
| C. Thêm API riêng trả cả nhân viên, ca thiếu và hàng chờ | Có đủ nhân viên chưa đăng ký | Thêm backend và hợp đồng khi chỉ còn ít ngày |

## 5. Dữ liệu

### 5.1 Các lần đọc

| Lần đọc | API | Dùng cho |
|---|---|---|
| Lịch đang xem | E27, đúng dải ngày trên màn | Bảng tuần, tháng |
| Lịch sắp tới | E27, hôm nay đến +89 ngày | Quản lý: hàng chờ, ca đã từ chối. Nhân viên: ca tiếp theo |
| Đợt đăng ký | `listShiftWindows` | Dòng báo đợt, ô nào đăng ký được |
| Tên và giờ ca | `getBookingOptions`, đọc lại khi sang ngày mới | Hàng ca |
| Ngày nghỉ | `catalogService.getStayAvailability`, chỉ phần từ hôm nay đến +90 ngày. Dải đang xem; riêng nhân viên lúc mở màn đọc thêm dải của các đợt đang mở | Ô "Nghỉ"; chọn tuần mở đầu của nhân viên |
| Khách đã đặt | E34d `getSlots`, quản lý có `SYSTEM_CONFIG`: dải đang xem, và hôm nay đến +30 ngày | Ca có khách chưa ai được duyệt |

- Màn nhân viên lọc theo mã người đang đăng nhập ngay khi nhận kết quả E27, trước mọi phép tính và nút bấm.
- Ca có trong E27 mà không có trong danh sách giờ ca thì vẫn hiện, tên là "Ca đã ngừng", không có giờ; chỉ coi là kết thúc khi ngày đã qua.
- Lật tuần chỉ đọc lại phần của dải đang xem. Chỉ dữ liệu của lần lật cuối được hiện.
- Sau mỗi lệnh thành công, đọc lại cả hai lần E27 và E34d.
- Nhân viên không bao giờ gửi `maNhanVien` (máy chủ trả 403).

### 5.2 Ca có khách nhưng chưa ai được duyệt

Trong ô bảng ghi ngắn là **"Thiếu"**, chỉ khi đủ cả bốn điều: ca chưa kết thúc; `moNhanKhach` đúng; đã có khách (`slotDaDat` hoặc `phutDaGiu` lớn hơn 0); chưa ai được duyệt cho ngày và ca đó.

| Tình huống | Hiện |
|---|---|
| Đọc E34d được, không có dòng cho ca đó | Chưa có khách, không cảnh báo |
| Quản lý không có `SYSTEM_CONFIG`, E34d lỗi, hoặc chưa tải được giờ ca | Một dòng "Chưa kiểm tra được tình trạng đặt khách". Phần nào thiếu dữ liệu thì phần đó không ghi "Thiếu" |
| Có yêu cầu chờ duyệt nhưng chưa ai được duyệt | Vẫn báo, kèm "N chờ duyệt" |
| Đã có ít nhất một người được duyệt | Hết báo. Không có nghĩa là đủ người |

`slotDaDat` là số bé, nên câu chữ là "3 bé đã đặt".

### 5.3 Ô nào đăng ký được

Tính cho từng ngày, từ **tất cả** các đợt có `moAt ≤ bây giờ ≤ dongAt`, không phụ thuộc đợt đang chọn. Xét theo thứ tự, gặp dòng đúng đầu tiên thì dừng:

| Điều kiện của ô | Nhân viên thấy |
|---|---|
| Đã chốt | "Đã chốt", thêm "N bé" khi `soPetDuocGan` lớn hơn 0 |
| Đang chờ duyệt | "Chờ duyệt", bấm để rút |
| Bị từ chối | "Bị từ chối", bấm xem giải thích |
| Ngày đã qua, hoặc ca hôm nay đã kết thúc | "Đã kết thúc" |
| Ngày nghỉ, không có `CARE_UPDATE` | "Nghỉ" |
| Không nằm trong đợt đang mở, hoặc ca đã ngừng | "Không mở" |
| Trùng giờ với ca khác của mình đang chờ hoặc đã chốt | "Trùng giờ" |
| Ngày nghỉ, có `CARE_UPDATE` | "+ Đăng ký trực" |
| Còn lại | "+ Đăng ký" |

Không đọc được ngày nghỉ thì vẫn cho đăng ký; máy chủ quyết định cuối cùng.

## 6. Màn hình

### 6.1 Quản lý, máy tính

```text
Lịch nhân viên                                           [Mở đợt đăng ký]
Đăng ký ca 04/01–10/01 đến 20:00 thứ Sáu 01/01
┌ 5 yêu cầu chờ duyệt. 2 ca có khách nhưng chưa ai được duyệt  Xem và duyệt > ┐
[<] 28/12 – 03/01 [>] [Hôm nay]   [7 ngày | 14 ngày]   [Mọi ca|Sáng|Chiều]
┌───────────┬──────────────┬──────────────┬─────────┐│ Chờ duyệt (5)
│           │ T2 28        │ T3 29        │ T6 01   ││ Lan, thứ Hai 28/12
│           │              │              │ Nghỉ    ││ Ca sáng
├───────────┼──────────────┼──────────────┼─────────┤│ 3 bé đã đặt,
│ Đã chốt   │ Sáng 2       │ Sáng Thiếu   │         ││ chưa ai được duyệt
│           │ Chiều 1      │ Chiều 1      │         ││ [Từ chối] [Duyệt]
├───────────┼──────────────┼──────────────┼─────────┤│
│ Lan       │ [Sáng, chờ]  │ [Chiều, 2 bé]│         ││ Minh, ...
│ 3 đã chốt │              │              │         ││
└───────────┴──────────────┴──────────────┴─────────┘│
```

- Mở màn: 7 ngày bắt đầu từ thứ Hai của tuần này. Hàng chờ mở sẵn, không chiếm focus và không phụ thuộc tuần đang xem.
- Hàng "Đã chốt" ghi số người mỗi ca. Ca thiếu ghi "Thiếu" bằng chữ, nền đỏ nhạt.
- Mỗi nhân viên có đăng ký trong dải là một hàng, dưới tên ghi "3 ca đã chốt". Mỗi ca là một nút; bấm mở chi tiết ở khung phải. Ca bị từ chối không hiện trong bảng, chỉ nằm cuối hàng chờ.
- Tuần không có đăng ký nào: vẫn giữ hàng "Đã chốt" và ghi "Chưa có đăng ký trong khoảng này".
- Bảng rộng hơn chỗ trống thì cuộn ngang bên trong, cột tên đứng yên.
- Lọc ca là nhóm nút, chỉ đổi phần hiển thị. Số trên dải báo không đổi theo bộ lọc.
- Ngày nghỉ ghi "Nghỉ" ở đầu cột và vẫn hiện người trực. Ca đóng nhận khách ghi "Không nhận khách".

### 6.2 Quản lý, điện thoại (từ 900px trở xuống)

Thay bảng bằng dải 7 ngày. Mỗi ngày có một chữ, theo thứ tự ưu tiên: "Nghỉ", "Thiếu", "N chờ", "N người", "Trống". Chọn ngày thì hiện các ca xếp dọc:

```text
Ca sáng 08:00–12:00
3 bé đã đặt, chưa ai được duyệt
[Lan, chờ duyệt]
Ca chiều 13:00–17:00
1 người đã chốt
[Minh, 2 bé]
```

Ẩn nút 7/14 ngày, luôn dùng 7 ngày. Khung phải thành `Dialog position="bottom"`, đóng khi mới vào màn. Mốc 900px giống màn booking và màn KTV.

### 6.3 Dải báo và hàng chờ

- Dải báo ghi số yêu cầu chờ duyệt trong 90 ngày tới và số ca có khách chưa ai được duyệt trong 31 ngày tới. Số nào bằng 0 thì bỏ câu đó.
- Không có yêu cầu chờ: ghi "Không có yêu cầu chờ duyệt", nền trung tính. Có ca đã từ chối thì nút đổi thành "Xem yêu cầu đã từ chối", không có thì ẩn nút.
- Còn ca thiếu: có thêm nút phụ "Xem ca thiếu", bỏ lọc ca rồi đưa bảng tới ngày thiếu gần nhất.
- Hàng chờ xếp theo ngày và giờ ca, gần nhất trước. Mỗi dòng: tên, ngày, ca, "3 bé đã đặt, chưa ai được duyệt" khi đúng, nút **Duyệt** và **Từ chối**. Ca đã ngừng chỉ có **Từ chối**.
- Duyệt xong: dòng rời hàng, báo "Đã duyệt ca sáng 28/12 của Lan", focus sang dòng kế tiếp.
- Từ chối: mở `ConfirmReasonDialog`, bắt buộc có lý do, ghi rõ "Nếu từ chối, nhân viên không thể đăng ký lại ca này".
- Cuối hàng chờ có mục đóng sẵn "Đã từ chối (N)", chỉ để xem.
- Hết yêu cầu: tiêu đề ghi "Chờ duyệt (0)"; câu "Không có yêu cầu chờ duyệt" chỉ nằm ở dải báo.

### 6.4 Chi tiết một ca

Khung phải ghi: tên nhân viên, trạng thái, ngày, ca và giờ, số bé đã đặt ca này, những người đã chốt cùng ca, số bé được giao, lý do chuyển ca nếu có.

| Trạng thái | Thao tác |
|---|---|
| Chờ duyệt | Chân khung: **Từ chối**, **Duyệt ca** (ca đã ngừng thì không có Duyệt ca). Phần "Thao tác khác" đóng sẵn: Hủy yêu cầu |
| Đã chốt | "Chuyển ca" mở form ngày, ca, lý do bắt buộc. "Hủy ca này" mở `ConfirmReasonDialog`, lý do không bắt buộc |

- Không còn dùng `window.prompt`. Nút thoát của hộp thoại là "Quay lại"; thoát thì **không** gửi lệnh nào.
- Hủy ca đã chốt mà người đó là người duy nhất của ca đang có khách: hộp thoại ghi thêm "Ca này đã có khách và chỉ có một người được duyệt." Vẫn cho gửi; máy chủ từ chối thì hiện đúng thông báo của máy chủ.
- Chọn đúng ngày và ca cũ thì khóa nút chuyển.
- Chuyển xong, chưa biết số bé của ca mới thì không ghi số bé, chờ E27 đọc lại.

### 6.5 Mở đợt đăng ký

Nút "Mở đợt đăng ký" mở form ở khung phải: từ ngày, đến ngày, mở lúc, hạn chót. Giữ cách đổi giờ Việt Nam hiện có. Kiểm trước khi gửi: từ ngày không sau đến ngày, mở lúc trước hạn chót; lỗi ghi ngay dưới ô.

Dòng báo đợt, dùng chung cho cả hai màn, ghi mỗi đợt một dòng:

- Đang mở: "Đăng ký ca 04/01–10/01 đến 20:00 thứ Sáu 01/01".
- Sắp mở: "Đợt 11/01–17/01 mở lúc 08:00 thứ Hai 04/01".
- Không có cả hai: "Hiện chưa mở đăng ký ca".
- Đọc đợt bị lỗi: "Chưa tải được đợt đăng ký" kèm nút "Tải lại", không ghi là chưa có đợt.

### 6.6 Nhân viên

```text
Lịch làm việc                                             [Tuần | Tháng]
Ca tiếp theo: Thứ Hai 28/12, ca sáng 08:00–12:00. 2 bé được giao
Đăng ký ca 04/01–10/01 đến 20:00 thứ Sáu 01/01
[<] 04/01 – 10/01 [>] [Hôm nay]
┌───────────┬────────────┬────────────┬────────────┐
│           │ T2 04      │ T3 05      │ T4 06      │
│ Ca sáng   │ + Đăng ký  │ Chờ duyệt  │ Đã chốt    │
│ 08–12     │            │ Bấm để rút │ 2 bé       │
│ Ca chiều  │ Trùng giờ  │ Bị từ chối │ + Đăng ký  │
└───────────┴────────────┴────────────┴────────────┘
```

- Mở màn: tuần chứa ô gần nhất đang hiện "+ Đăng ký" hoặc "+ Đăng ký trực" theo đúng bảng 5.3; không có ô nào thì tuần này. Chỉ tìm trong 90 ngày đã đọc; đợt mở xa hơn thì nhân viên tự lật tới. Không đọc được ngày nghỉ thì chọn tuần mà không xét ngày nghỉ.
- Bấm "+ Đăng ký" là gửi ngay, không hỏi lại, vì còn rút được. Ô hiện "Đang gửi", xong thành "Chờ duyệt" và màn báo "Đã đăng ký ca sáng thứ Hai 04/01, chờ duyệt".
- Rút ca vẫn hỏi lại qua `ConfirmReasonDialog`, lý do không bắt buộc. Nếu lúc đó ca không còn cho đăng ký (đợt đã đóng, ca đã ngừng) thì ghi "Ca này hiện không mở đăng ký. Nếu rút, bạn chỉ có thể đăng ký lại khi ca được mở lại."
- Bấm "Bị từ chối": "Bạn không thể đăng ký lại ca này. Hãy chọn ca khác hoặc liên hệ quản lý."
- Ca tiếp theo là ca đã chốt gần nhất chưa kết thúc trong 90 ngày tới; đang trong giờ ca thì ghi "Ca hiện tại". Không có thì ghi "Chưa có ca đã chốt trong 90 ngày tới".
- Điện thoại: đổi chiều bảng, mỗi ngày một hàng, mỗi ca một cột có đủ giờ bắt đầu và kết thúc. Nhiều hơn ba ca thì các ca trong một ngày xuống dòng, không cuộn ngang trang.
- Tháng chỉ để xem: mỗi ngày ghi các ca đã chốt và đang chờ, trạng thái bằng chữ. Bấm một ngày thì về tuần chứa ngày đó. Có dòng "Chọn ngày để xem tuần và đăng ký ca".

## 7. Lỗi và trường hợp khó

| Trường hợp | Màn hình làm gì |
|---|---|
| E27 lỗi ở lần tải đầu, hoặc khi chuyển sang dải ngày khác | Báo lỗi và nút "Tải lại". Không vẽ bảng trống, không để lại lịch của dải cũ |
| E27 lỗi khi tải lại đúng dải đang xem | Giữ lịch cũ, kèm báo lỗi và nút "Tải lại" |
| E27 sắp tới lỗi | Bảng vẫn dùng được và vẫn báo ca thiếu theo dữ liệu của chính nó. Dải báo không ghi số nào. Quản lý: "Chưa tải được danh sách chờ duyệt". Nhân viên: "Chưa tải được ca tiếp theo" |
| Không đọc được giờ ca | Ghi "Chưa tải được giờ ca" và nút "Tải lại", không dùng giờ mặc định, không có ô đăng ký (ô trống ghi "Chưa rõ"). Ca đã đăng ký vẫn hiện là "Ca chưa rõ" và vẫn rút, duyệt, từ chối được |
| Không đọc được ngày nghỉ | Ghi "Chưa kiểm tra được ngày nghỉ", các phần khác vẫn chạy |
| Đang tải lại đúng dải đang xem | Giữ dữ liệu cũ, không nháy về khung chờ |
| Mất mạng, chưa rõ lệnh đã chạy chưa | Hiện "Chưa rõ kết quả" và "Thử lại" với cùng `requestId`. Khóa các lệnh khác tới khi rõ |
| Máy chủ từ chối lệnh: người khác đã xử lý, nhân viên vừa rút ca, không đủ điều kiện | Giữ thông báo của máy chủ, tải lại lịch và hàng chờ. Nhận biết bằng `errorCode`; lỗi tới màn hình không có mã HTTP |
| Đợt đóng khi màn đang mở | Trạng thái đợt tính lại mỗi phút; bấm trễ thì hiện lỗi của máy chủ |
| Màn mở qua nửa đêm | "Hôm nay" chuyển sang ngày mới, đọc lại lịch, giờ ca và ngày nghỉ |
| Nhân viên có yêu cầu chờ duyệt đã nghỉ việc | Duyệt bị máy chủ từ chối; hiện thông báo, vẫn từ chối được yêu cầu |
| Đang gửi lệnh, hoặc chưa rõ kết quả | Khóa việc đóng khung, đổi khung, sang ca khác, lật tuần, đổi 7/14 ngày hay tuần/tháng. Áp dụng cả khung bên và `Dialog` |
| Đang xem 14 ngày thì cửa sổ thu hẹp | Còn 7 ngày đầu, mỗi lần lật 7 ngày. Ngày đang chọn nằm ngoài thì về ngày đầu |
| Đổi tài khoản hoặc mất quyền | Xóa lịch, hàng chờ, khung và hộp thoại; bỏ lệnh đang dở và lệnh chưa rõ kết quả; kết quả về trễ của tài khoản cũ không được hiện |
| Thiếu `SCHEDULE_REGISTER` (cả hai màn), hoặc quản lý thiếu `SCHEDULE_APPROVE` | Thiếu quyền đầu: ghi "Tài khoản chưa được cấp quyền xem lịch", không gọi API. Thiếu quyền sau: chỉ xem bảng, không có dải báo, hàng chờ và nút thao tác |

## 8. Hình thức và tiếp cận

- Dùng màu, chữ và nút hiện có. Mỗi khu chỉ có một nút màu chính.
- Chữ nhỏ nhất 12px, nội dung ô từ 13px. Tương phản từ 4,5:1. Vùng bấm từ 44px. Dải 7 ngày ở 360px chỉ còn 328px, nên khoảng cách giữa các ngày tối đa 3px và không bọc thêm lề.
- Trạng thái luôn có chữ, không chỉ màu.
- Mọi ô bấm được là `<button>`, có nhãn đọc đủ nghĩa, ví dụ "Đăng ký ca sáng thứ Hai 04/01". Bảng dùng `<table>` với `<th scope>`.
- Kết quả đọc qua `role="status"`, lỗi qua `role="alert"`.
- Mở khung thì focus vào tiêu đề; đóng thì trả về nút đã bấm. `Esc` đóng khung khi không đang gửi.
- Chuyển động 150–250ms, tắt khi bật `prefers-reduced-motion`.
- `<h1>` do `AppLayout` tạo; màn này bắt đầu từ `<h2>`.

## 9. Phần code bị ảnh hưởng

| File trong `frontend/` | Thay đổi |
|---|---|
| `src/components/schedule/LiveScheduleWorkspace.vue` | Tải dữ liệu, gửi lệnh, dòng báo đợt; chọn phần quản lý hoặc nhân viên |
| `src/components/schedule/AdminRosterMatrix.vue` | Thành bảng duy nhất của quản lý, kèm bản điện thoại |
| `src/components/schedule/UpcomingShiftsCard.vue` | Thành một dòng "Ca tiếp theo", đọc từ dữ liệu 90 ngày |
| File mới cho lưới nhân viên, khung hàng chờ và chi tiết | Chỉ hiển thị và phát sự kiện, không gọi API |
| File mới cho luật ở mục 5.2, 5.3 | Hàm thuần, test riêng được |
| `tests/components/LiveScheduleWorkspace.spec.js`, `ScheduleRosterAndCalendar.spec.js` | Sửa theo giao diện mới, giữ điều mỗi test bảo vệ |

Giữ nguyên `scheduleService.js`, `useSpaCommand.js`, `ConfirmReasonDialog`, `ScheduleWorkspace.vue`, các màn Mock và `ScheduleRegistration.spec.js`.

**Để người làm tự quyết:** tên file và hàm mới, khoảng cách, khung chờ. Giữ các `data-testid` còn ý nghĩa.

## 10. Kiểm tra

| Mã | Điều phải đúng |
|---|---|
| AC1 | Đợt đã đóng, quản lý vẫn thấy và duyệt được ca chờ |
| AC2 | Bấm "Quay lại" hoặc `Esc` ở hộp thoại hủy, từ chối, rút thì không có lệnh nào được gửi |
| AC3 | Ca chờ ở ba tuần sau vẫn nằm trong hàng chờ khi đang xem tuần này |
| AC4 | Nhân viên lật sang tuần khác, "Ca tiếp theo" không đổi |
| AC5 | Đợt "Sắp mở" không có ô "+ Đăng ký"; hai đợt đang mở thì ngày của cả hai đều đăng ký được |
| AC6 | Một lần bấm "+ Đăng ký" gửi đúng một lệnh với đúng ngày và ca |
| AC7 | Mỗi dòng của bảng ở mục 5.3 ra đúng nhãn |
| AC8 | Ca có 3 bé, chỉ có người đang chờ duyệt: báo "chưa ai được duyệt". Duyệt một người: hết báo, không ghi "đủ" |
| AC9 | Không có `SYSTEM_CONFIG` hoặc E34d lỗi: có dòng "Chưa kiểm tra được tình trạng đặt khách", không có chữ "Thiếu" hay "đủ". `ADMIN` thiếu từng quyền ở mục 3 thì màn hiện đúng như mục 7 |
| AC10 | Ngày nghỉ vẫn hiện người trực. Nhân viên có `CARE_UPDATE` thấy "+ Đăng ký trực", người khác thấy "Nghỉ" |
| AC11 | Chưa rõ kết quả rồi "Thử lại" thì dùng cùng `requestId`. Rút rồi đăng ký lại đúng ca đó thì dùng `requestId` mới |
| AC12 | Máy chủ từ chối lệnh (gồm cả ca vừa bị rút, `NOT_FOUND`) thì tải lại lịch, hàng chờ và vẫn còn thông báo lỗi |
| AC13 | Màn nhân viên không bao giờ gửi `maNhanVien`; `ADMIN` mở màn này chỉ thấy và chỉ thao tác được ca của mình; ca bị từ chối không có nút đăng ký lại |
| AC14 | Lật tuần nhanh hai lần, chỉ dữ liệu của tuần cuối được hiện |
| AC15 | Từ chối và chuyển ca thiếu lý do, hoặc lý do quá 1000 ký tự, thì không gửi |
| AC16 | Ở 360px không cuộn ngang trang; đăng ký, rút và duyệt được bằng bàn phím. Ở 1280px mở khung phải thì bảng vẫn cuộn được tới cột cuối |
| AC17 | Đổi tài khoản khi lệnh đang gửi hoặc chưa rõ kết quả: màn trống, không gửi lại lệnh cũ |
| AC18 | Đợt mở chỉ gồm ngày nghỉ ở tuần đầu, không có `CARE_UPDATE`: mở màn ở tuần kế tiếp còn đăng ký được |
| AC19 | Ca đã ngừng còn yêu cầu chờ: nhân viên thấy và rút được; quản lý thấy, từ chối được, không có nút Duyệt |

- **Tự động:** Vitest cho AC1–AC15, AC17–AC19. Chạy `npm run test` và `npm run build` trong `frontend/`.
- **Bằng tay:** AC16, kèm một lượt mở đợt, đăng ký, duyệt, chuyển, hủy ở 360px, 768px và 1280px.
- Test cũ "14 ngày chỉ gọi E27 một lần" đổi thành: đổi từ 7 sang 14 ngày chỉ đọc lại dải đang xem, đúng một lần E27.

## 11. Quyết định

| Mã | Nội dung | Trạng thái |
|---|---|---|
| L1 | Bỏ ô lọc theo mã nhân viên. Bảng đã có mỗi người một hàng, còn ô này bắt nhớ mã và làm tắt cảnh báo ca thiếu | Tuấn duyệt 27/12 |
| L2 | Bảng quản lý chỉ có nhân viên **đã đăng ký** trong dải. Bản xem trước vẽ cả người chưa đăng ký, nhưng API lịch không trả họ | Tuấn duyệt 27/12 |
| L3 | Bấm "+ Đăng ký" là gửi ngay, không hỏi lại | Tuấn duyệt 27/12 |

Lựa chọn nhỏ tôi đã tự quyết, sửa được:

- Số ca thiếu đếm trong 31 ngày tới, vì E34d chỉ cho tối đa 31 ngày.
- Từ chối bắt buộc có lý do; hủy và rút thì không bắt buộc.
- Hàng chờ chỉ gồm ca từ hôm nay. Ca chờ của ngày đã qua vẫn xem được khi lật về tuần đó.

## 12. Thứ tự và rủi ro

1. So lại spec với code mới nhất trước khi làm. Màn này không sửa chung file với màn booking, màn KTV hay kế hoạch khách hàng, nên làm song song được.
2. Luật ở mục 5.2, 5.3 và test của chúng.
3. Tải dữ liệu và màn nhân viên.
4. Bảng quản lý, rồi khung hàng chờ, chi tiết và mở đợt.

| Rủi ro | Cách giảm |
|---|---|
| Mất phần thử lại hoặc giữ thông báo lỗi khi viết lại | Giữ test cũ của hai việc này (AC11, AC12) |
| E27 trong 90 ngày trả nhiều dòng | Đo trên dữ liệu test. Chậm thì báo Tuấn, không tự thu ngắn dải vì sẽ sót yêu cầu |
| `getStayAvailability` tính cả phòng nên nặng hơn cần thiết | Chỉ đọc các dải ở mục 5.1 và không chặn bảng khi đang chờ |
| Không kịp thời gian | Dừng được sau bước 3: màn nhân viên mới, màn quản lý cũ. Nhưng phải sửa trước lỗi hủy ca nhầm (AC2) ở màn cũ |
