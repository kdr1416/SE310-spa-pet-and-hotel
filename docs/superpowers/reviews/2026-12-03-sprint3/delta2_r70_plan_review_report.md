# Sprint 3 — Delta Review #2: R7.0 (spec) + Phân công/Review/Mốc (plan)

**Phạm vi:**
- Spec `2026-12-03-sprint3-enterprise-readiness-design.md`: M7 R7.0 "Quy ước chung" (dòng 252–292) và các phần phụ thuộc (R3.6, R7.1–R7.5, AC7.*).
- Plan `2026-12-03-sprint3-enterprise-readiness-plan.md`: bảng việc từng người, ma trận review, mốc đồng bộ (dòng 124–162) + các bảng Wave và Mermaid liên quan.

**Ghi chú:** TV2–TV4 là tên tạm, không tính là lỗi. Review chỉ đọc, không sửa file nguồn.
**Chế độ:** Consolidated (delta). Reviewer: `egm-design`, `egm-codebase-details`, `egm-implementation-readiness`.
**Ngày:** 2026-12-11

---

## 0. Kết luận nhanh

- **Không có Blocker.** Các lỗi Blocker của lần review trước (B1–B7) đã được sửa: schema E71/E72, cắt biên kỳ, mã lỗi, quyền sở hữu `BookingPet`, cạnh `A2 → U2`.
- **Còn 14 Major, 11 Nit** (đã gộp trùng giữa các reviewer). Nhóm có khả năng gây lỗi thật cao nhất:
  1. **CSV:** tiền tố `'` làm hỏng số âm (R7.0 dòng 291).
  2. **Chưa có thứ tự ưu tiên lỗi** 401 → 403 → 400 (dòng 265–269).
  3. **`DateOnly` tràn khi tính kỳ trước** → 500 (dòng 277–281).
  4. **Giới hạn 92 ngày lệch tiền lệ 90 ngày** của E27/E10a trong code và api-contract (dòng 268).
  5. **Mốc đồng bộ quá lạc quan:** "Ngày 1 merge S3-U0", "Ngày 2 merge S3-R1" không khả thi nếu tính cả review.

---

## 1. Spec — R7.0

### Đã xác nhận sửa đúng (so với báo cáo trước)
| Mục cũ | Trạng thái |
|---|---|
| B3 schema E71/E72 | Đã sửa (R7.2, R7.4; E72 không còn `nhom`) |
| B4 cắt biên kỳ, 0 vs null | Đã sửa (dòng 272–276). Phần `soSanhKyTruoc` còn lỗ hổng (xem M2–M4) |
| M1 mã lỗi `INVALID_DATE_RANGE` | Đã sửa (dòng 266–268, R3.6) |
| M6 công thức `soNgay`, ngày tương lai | Đã sửa (dòng 262–263) |
| Nit1 CSV/PII | Đã thêm nhưng quy tắc còn sai/thiếu (xem M1, M7) |

### 🟡 Major

**M1. CSV: tiền tố `'` theo nội dung làm hỏng số âm và bỏ sót ký tự nguy hiểm** — spec dòng 288–292, AC7.7 (~dòng 423)
- `-` nằm trong danh sách tiền tố nên `-0.05` (vd `phanTramThayDoi` âm) thành chuỗi `'-0.05`, Excel không tính được. Dòng 292 "Cột số không định dạng" không gắn với quy tắc này.
- Thiếu ký tự đầu nguy hiểm tab (0x09) và CR (0x0D); thiếu quy tắc nhân đôi `"` bên trong ô; chưa nói `null` → ô rỗng; chưa nói xuống dòng CRLF.
- Tên nhân viên/dịch vụ/khách là dữ liệu người dùng nhập nên nguy cơ injection là thật.
- **Sửa:** áp quy tắc theo *kiểu cột*, không theo nội dung: cột number (kể cả âm; `null` → ô rỗng) xuất nguyên giá trị; cột string bắt đầu bằng `=`, `+`, `-`, `@`, tab hoặc CR ⇒ thêm `'`; ô chứa `,`, `"`, LF, CR ⇒ bọc `"` và nhân đôi `"`; dòng kết thúc CRLF. Đặt logic trong một `utils/csv.js` có test.
- **AC7.7 bổ sung:** text bắt đầu `-`, số `-5` ở cột number không bị prefix, `"` được nhân đôi, `+84…`, ô có xuống dòng, `null` → rỗng.

**M2. Thứ tự ưu tiên lỗi chưa định nghĩa; thiếu 401** — dòng 265–269
- Đề xuất: 401 `UNAUTHENTICATED` → 403 `FORBIDDEN` → 400 `VALIDATION_FAILED` (thiếu tham số/sai format/`nhom` lạ) → 400 `INVALID_DATE_RANGE` (`tuNgay > denNgay`, rồi giới hạn độ dài). Phân quyền trước validate để STAFF không biết gì về tham số.
- `nhom` lạ cộng khoảng quá dài ⇒ `VALIDATION_FAILED` (vì giới hạn phụ thuộc `nhom`).
- Body lỗi theo `errors[{field,message}]` của api-contract mục 1 với `field` ∈ `tuNgay`/`denNgay`/`nhom`.
- E72 và E69 (khi không gửi `nhom`) nhận tham số `nhom`: nên **bỏ qua** (hợp với nguyên tắc additive) và có AC.
- **AC:** STAFF + thiếu `tuNgay` ⇒ 403 (không phải 400); không JWT ⇒ 401.

**M3. `soSanhKyTruoc` áp dụng cho endpoint nào còn mơ hồ** — dòng 277–281, R7.2 (dòng ~316), R7.3, R7.5
- Dòng 277 đọc như áp cho mọi endpoint, nhưng E69 `tongQuan` và E72 không có chỉ số so sánh; E71 chỉ 4 chỉ số.
- Chỉ số dạng object (`doanhThuTheoLoai`, `bookingMoi{public,quay}`) chưa rõ `giaTriKyTruoc` là scalar hay object.
- `phanTramThayDoi` thiếu đơn vị/làm tròn; thiếu quy tắc khi kỳ hiện tại `null`.
- **Sửa:** "Chỉ E70 (doanhThu, thucThu, thuCoc, thuHoaDon, hoanCoc, soHoaDon, giaTriTrungBinh) và E71 (bookingMoi, soBooking, tyLeNoShow, tyLeHuy) có `soSanhKyTruoc`; E69, E72 không có." Chỉ so sánh scalar tổng (`doanhThu`, `bookingMoi.tong`). `phanTramThayDoi` là tỷ lệ 4 chữ số thập phân (0,1234 = +12,34%); `null` nếu kỳ hiện tại hoặc kỳ trước là `null`/0.
- Trả thêm `kyTruocTuNgay`, `kyTruocDenNgay` trong `soSanhKyTruoc` để UI và AC kiểm chứng được khoảng so sánh.

**M4. "Trọn N tháng dương lịch" chưa định nghĩa; thiếu các trường hợp biên của kỳ trước** — dòng 277–281
- Định nghĩa: `tuNgay` là mùng 1 một tháng và `denNgay` là ngày cuối một tháng ⇒ N = số tháng; kỳ trước = N tháng liền trước (từ mùng 1 đến cuối tháng, không cắt theo số ngày).
- Nêu rõ: `nhom=ngay`/`tuan` trên 01/03–31/03 dùng nhánh "`soNgay` ngày liền trước" (31 ngày → 29/01–28/02), không theo tháng lịch.
- `denNgay` > hôm nay (giờ VN): kỳ hiện tại chưa kết thúc nên so sánh gây hiểu nhầm. Chọn một: trả `kyChuaKetThuc: true`, hoặc `soSanhKyTruoc = null`; thêm AC.
- Kỳ trước không bị ràng buộc giới hạn 92/366 (chỉ áp cho khoảng được yêu cầu). Ghi rõ AC7.9 (<500 ms) **đã gồm** truy vấn kỳ trước.
- `soSanhKyTruoc` chỉ ở `tongQuan`, không ở `chuoi[]`.

**M5. `DateOnly` tràn khi tính kỳ trước ⇒ 500** — dòng 262–263, 277–281
- `tuNgay = 0001-01-01` làm kỳ trước nằm trước `DateOnly.MinValue` ⇒ `ArgumentOutOfRangeException`.
- **Sửa:** "Kỳ trước nằm trước 0001-01-01 ⇒ `soSanhKyTruoc = null`" hoặc ràng buộc `tuNgay ≥ 2000-01-01` (400 `INVALID_DATE_RANGE`). Thêm AC.

**M6. Quy tắc 0/`null` thiếu cho chỉ số tổng hợp, và R7.0 mâu thuẫn với các ngoại lệ trong R7.2/R7.4** — dòng 273–276
- Chưa nêu: danh sách rỗng (`topDichVu`, `topKhach`) ⇒ `[]`; `heatmap` trả đủ ô T2–CN × mọi ca hoạt động (giá trị 0) hay chỉ ô có dữ liệu; `ruiRo`.
- Dòng 273 "Chỉ cộng dữ liệu nằm trong `[tuNgay, denNgay]`" cần thêm "theo mốc ngày của chỉ số đó" (`bookingMoi` theo `created_at`, còn lại theo `khung_gio.ngay`).
- Ngoại lệ chưa ghi ở R7.0: `heatmap`, `congNo`, `ruiRo` không chia kỳ; `khachMoi` xét lịch sử *trước* `tuNgay` (R7.4) nên không "chỉ cộng trong khoảng".
- Thứ tự `chuoi[]`: tăng dần theo `kyTuNgay`. Công thức số kỳ của `nhom=tuan`: số thứ Hai nằm trong khoảng cộng kỳ đầu nếu không bắt đầu thứ Hai (AC7.5 chỉ nói "đủ số tuần").

**M7. Che SĐT: biên và định dạng đầu vào chưa rõ; lệch quy ước đang có** — dòng 285–287, AC7.6
- Chưa nói chuẩn hóa đầu vào (bỏ ký tự không phải chữ số? xử lý `+84`?). Với 7 ký tự `3+****+3` lộ gần hết số. Đề xuất: < 9 chữ số ⇒ `****`; `null` ⇒ `null`.
- Code hiện chưa có helper che SĐT. Đã có `MaskReference` ("***" + 4 cuối, dùng cho mã tham chiếu) và R5.2 hiển thị 4 số cuối ở màn Care. R7.0 tạo quy ước thứ ba.
- **Sửa:** định nghĩa một helper `PhoneMask` phía server (dùng cho E72), ghi vào api-contract mục 4, ghi "R7.0 chỉ áp cho báo cáo", và thêm unit test.
- AC7.6 chỉ thử SĐT 5 ký tự. Bổ sung 6/7/10 chữ số và `null`; assert JSON E72 không có khóa `email` hay ký tự `@`.

**M8. Hạ tầng khoảng ngày lệch tiền lệ trong code: 92 ngày vs 90 ngày, và cách parse** — dòng 262–268, 187; code `WorkScheduleService.cs:232–234`, `WorkScheduleController.cs:15–27`, `BookingManagementService.cs:38–40`, api-contract mục 1 (dòng 12)
- Tiền lệ E27/E10a: tối đa **90 ngày** (từ chối khi chênh ≥ 90); api-contract: "giới hạn đề xuất 90 ngày". Spec dùng 92 mà không nói là ngoại lệ có chủ đích.
- Tiền lệ E27 chỉ hoạt động vì controller nhận `string?` và `TryParseExact("yyyy-MM-dd")`. Nếu bind `[FromQuery] DateOnly` thì lỗi model-binding sẽ không khớp `VALIDATION_FAILED`.
- **Sửa:** hoặc dùng 90, hoặc ghi 92 là ngoại lệ có chủ đích (một quý) và cập nhật api-contract mục 1. Yêu cầu `ReportPeriod` parse bằng `TryParseExact("yyyy-MM-dd", InvariantCulture)`. Giá trị `default` coi như thiếu.
- R3.6 (dòng 187) viết "≤ 92 ngày" nhưng E69 giờ có `nhom` (giới hạn 366): sửa thành "theo R7.0 (92 hoặc 366 tùy `nhom`)".

**M9. Dùng lại giờ VN, không tạo bản sao thứ tư** — spec R7.0 dòng 271; code `CareOperation.cs:45–48`, `BookingCreateService.cs:37`, `HotelCapacityCalculator.cs:10`
- Đã có 3 bản `Asia/Ho_Chi_Minh` (`CareOperation.HcmDate` là phù hợp nhất cho đổi `ReadyAt` sang ngày VN).
- **Sửa:** R7.0 và S3-A2 ghi `ReportPeriod` tái dùng `CareOperation.HcmDate` (hoặc tách ra `ClinicTime` dùng chung). Nêu cách chuyển múi giờ: trong bộ nhớ hay SQL `AT TIME ZONE` (EF/Npgsql chỉ dịch được khi viết đúng dạng).
- Tuần bắt đầu thứ Hai/gom tháng chưa có helper backend nên `ReportPeriod` tự sở hữu. Frontend đã có `localDate`, `addDays`, `weekDays` (thứ Hai) trong `utils/dates.js` cho preset.

**M10. api-contract chưa có khung E65–E72 / `REPORT_READ`; quyền ở Production** — plan S3-00 (dòng 78), code `DbInitializer.cs:12–25, 69–92`
- api-contract hiện dừng ở E64. S3-00 hứa "khung" nhưng chưa nêu tiêu chí: phải gồm hàng E65–E72 (path, quyền `REPORT_READ`, tên DTO), mã lỗi mới, và quyết định 90/92.
- `DbInitializer` chỉ chạy ở Development/Testing/Staging. Production không nhận quyền mới từ seeder. Nếu cần ở Production, S3-00 phải có `InsertData` trong migration hoặc script tay.
- Quyền được kiểm trong service (`FindActorAsync(actorId, "...")`), không bằng attribute: `ReportsController` cần kiểm tra `REPORT_READ` tường minh.
- `SeedDataTests` đang assert danh sách quyền, phải cập nhật.

**M11. AC cho R7.0 còn thiếu** (gộp từ design + codebase)
- Thiếu: không JWT ⇒ 401; thiếu `denNgay`; format sai (`2026-13-01`); `tuNgay = denNgay` ⇒ 200; ngày tương lai ⇒ 200; biên 366 (200) / 367 (400) cho cả `tuan` lẫn `thang`; `nhom=tuan` 93–366 ngày ⇒ 200; kỳ cuối bị cắt theo `denNgay`; `soSanhKyTruoc` nhánh "`soNgay` ngày liền trước" và `congNo`/`ruiRo` không có; làm tròn `phanTramThayDoi`; E72 nhận `nhom`.
- AC3.6 viện dẫn AC7.1 cho lỗi: E69 không có `nhom` dùng mặc định `ngay` nên 93 ngày ⇒ 400, cần nói rõ.
- "Không có bảng analytics/cache" chưa có AC; thêm "Wave 2/3 không có migration mới (trừ Schema Amendment)".

### 🟢 Nit
1. Dòng 253: "thay `STAFF_KPI_READ` của bản v2" là lịch sử thay đổi trong spec; chuyển sang changelog. (Không còn tham chiếu `STAFF_KPI_READ` trong code/plan; chỉ còn ở các báo cáo review cũ.)
2. Dòng 262: nên nói rõ ngày tương lai với doanh thu chỉ trả 0.
3. `chart.js` là dependency mới và `package.json` hiện chưa có (PrimeVue `^4.3.1` đã có, wrapper `Chart` không đóng gói chart.js). R7.0/R7.5 chưa nhắc là dependency mới.
4. Route `/admin/reports` cần ghi `meta.capability` sẽ dùng (frontend dùng `capability`, không phải tên quyền backend). Đã có `/admin/dashboard` tên "Thống kê": cần chốt tên "Báo cáo" vs "Thống kê".

---

## 2. Plan — Phân công, ma trận review, mốc đồng bộ

### Đã xác nhận sửa đúng
B6 (sở hữu `BookingPet`), B7 (`A2 → U2`), M7 (cột file, tách B4/B5), M8 (Mermaid Wave 2), Nit4 (phạm vi U0), Nit5 (ước lượng Wave 1). Phép tính ngày công khớp: TV1 2,5 / TV2 4 / TV3 4,5 / TV4 5; tổng Wave 1 = 16; Wave 2 = 10; số PR review Wave 1 TV1=5, TV2=4, TV3=3, TV4=1; không ai tự review PR của mình.

### 🟡 Major

**P1. Mốc đồng bộ quá lạc quan** — plan dòng 157–160
- "Ngày 1: merge S3-00 và S3-U0": U0 tốn trọn 1 ngày code, review + merge xong chỉ có thể là ngày 2; chuỗi U1/U2 của TV4 trượt 0,5–1 ngày.
- "Ngày 2: merge S3-R1": S3-00 0,5 + R1 1,5 = 2,0 ngày code chưa tính review (TV3 đang bận A1) ⇒ ngày 2,5–3. U1 backend nên ghi "Ngày 2–3".
- "Ngày 3–4: merge A2": 0,5 + 1 + 1,5 = 3,0 ngày code + review ⇒ ~3,5–4, chỉ đúng nếu S3-00 merge giữa ngày 1 (cổng ≥ 2 approve).
- TV2 có khoảng trống ~0,5 ngày giữa R2 (xong ~2,5) và N1 merge (ngày 3).
- **Sửa:** chỉnh mốc sang "ngày 1–2 / 2–3 / 3 / 3,5–4" hoặc cho U1/U2 bắt đầu từ nhánh U0 trước khi merge.

**P2. Đường găng nêu chưa đúng và lệch "Cuối tuần 2"** — dòng 92, 5, 161
- Chuỗi TV3 (chờ S0 0,5 + A1 1 + A2 1,5 + U3 2 = 5,0) cũng ~5 ngày, và U3 cần A2 merge rồi TV4 (đang làm U2) review. Hai chuỗi xấp xỉ nhau.
- Dòng 92 nói 5–6 ngày làm việc, dòng 5/161 nói tuần 1–2/"cuối tuần 2". Ghi rõ phần chênh là đệm.

**P3. Ma trận review thiếu hàng** — dòng 142–154
- Wave 3 (B4, B5, O1, P1, O2, X1, V1, V2) không có người duyệt.
- Phần backend do TV4 làm (backend của U1, V1/V2) chỉ do TV1 duyệt; nên thêm "TV4 backend → TV2" (TV2 sở hữu `BookingPet.canhBao`).
- Chưa nói S3-W1/W2 có tính trong "Số PR" hay không; dòng 154 chưa ghi.

**P4. TV1 là người duyệt/merge duy nhất và nút thắt frontend** — dòng 147–152
- TV1 code ít nhất nhưng duyệt 5 PR (3 PR Vue lớn: U0, U1, U2), đồng thời là người merge duy nhất và chủ nhánh schema.
- TV3 chỉ duyệt 3 PR. Gợi ý chuyển U-series sang TV3 hoặc người duyệt thứ hai, hoặc đặt SLA duyệt (vd ≤ 4 giờ).

**P5. `AssigneeSelect.vue` (U3) không nói gắn vào đâu; có thể va chạm với tách `LiveSpaCareTasks.vue` của U1** — dòng 87, 89
- Nếu gắn trong khu vực Care thì U3 (TV3) chạm file mà U1 (TV4) đang tách; U3 đã loại Care khỏi badge nhưng không loại khỏi dropdown.
- **Sửa:** nêu view chủ (nếu trong `CareBoard` thì thêm "U3 tích hợp sau khi U1 merge"); liệt kê file cụ thể thay cho `services/*Api.js`.

**P6. "sheet phân công" không được định nghĩa** — dòng 126
- Plan nhắc "cập nhật tên ở đây và trong sheet phân công" nhưng không có sheet nào được liên kết. Liên kết hoặc xóa cụm từ.

**P7. "Program.cs chỉ 1 dòng" không đúng cho rate limiting** — dòng 19–22, 83
- `AddPublicBookingRateLimiting` cần thêm `app.UseRateLimiter()` ở pipeline (dòng thứ hai). Chưa nêu file chứa `AddReporting` (A2) và việc B1/B2 đăng ký service trong `AddReporting`.
- "Limiter tắt được ở môi trường `Testing`" chưa nêu cơ chế (cờ cấu hình hay kiểm tra môi trường) là quyết định để người cài tự chọn.

### 🟢 Nit
1. Dòng 107: "báo cáo ≈ 4,5 ngày" thực tế B1+B2+B3 = 4 (4,5 nếu cộng W2). Sửa "4 + 0,5 verify".
2. Chưa có cột tải Wave 3 (ước tính TV1 2,5 / TV2 3,5 / TV3 3 / TV4 3 = 12).
3. Wave 2 lệch tải: TV3 4 ngày, TV4 2 ngày; dòng 140 chỉ "hỗ trợ B3 khi cần". Cân nhắc giao vỏ frontend B3 cho TV4 hoặc nêu quy tắc bàn giao.
4. B2 (dòng 103) chỉ liệt kê `OperationsReportService.cs`; thiếu action `ReportsController`, DTO, đăng ký `AddReporting`. C3 (dòng 100) thiếu controller chứa E37 và giao diện tái dùng query KPI (nêu tên phương thức A2 phải mở).
5. Danh sách PR chạm `router/index.js` (dòng 23) thiếu các route Wave 3 (O1, V1, B4/B5 nếu thêm route) và chưa nói file menu/sidebar.
6. Mermaid: thiếu nút W1/W2 (ngầm "sau tất cả") và các mục Wave 3 độc lập; chưa có cạnh thứ tự `R2 → N2` trên `BookingCreateService` (chỉ được đảm bảo vì cùng TV2).
7. "Tổng số operation mục 7 do TV1 cập nhật lúc merge": ghi là commit sau merge trên nhánh tích hợp, không nằm trong từng PR.

---

## 3. Việc nên làm trước khi duyệt (theo thứ tự ưu tiên)

1. Sửa quy tắc CSV theo kiểu cột (M1) và thêm AC.
2. Chốt thứ tự lỗi 401 → 403 → 400 và AC (M2).
3. Chốt `soSanhKyTruoc` (endpoint nào, scalar, đơn vị, kỳ chưa kết thúc, tràn `DateOnly`) (M3–M5).
4. Chốt 90 hay 92 ngày và cách parse chuỗi `yyyy-MM-dd` (M8); ghi vào api-contract mục 1.
5. Sửa mốc đồng bộ (P1), đường găng (P2), thêm hàng review còn thiếu (P3, P4).
6. Chỉ rõ nơi gắn `AssigneeSelect` (P5); định nghĩa hoặc bỏ "sheet phân công" (P6).
7. Làm rõ tiêu chí S3-00 cho khung api-contract và quyền ở Production (M10).
