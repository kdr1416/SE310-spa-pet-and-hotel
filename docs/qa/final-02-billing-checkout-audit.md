# Final 02 · Audit tiền, hóa đơn và bàn giao Spa + Hotel

## 1. Kết luận điều hành

**Chưa đủ điều kiện xác nhận toàn bộ workflow tài chính.** Phép cộng các dòng, trừ cọc, thu ròng và doanh thu nhất quán trên các ca chuẩn dưới đây. Rủi ro lớn nhất nằm ở dữ liệu đưa vào phép tính và ở các bước nhân viên không thực hiện được.

- **Có thể thu sai 500.000 đ** với phòng 250.000 đ/đêm khi đổi lịch 1 ↔ 3 đêm. Lịch đổi nhưng số đêm tính tiền và giữ phòng vẫn cũ (B-001).
- **Có thể ghi đã hoàn nhiều hơn thực trả.** Tiền đến muộn làm tăng lệnh đang chờ trong khi Admin có thể đã chuyển số cũ (B-002).
- **Có thể kẹt tại quầy.** Tất cả pet hủy nhưng còn phải thu thì UI ẩn lập hóa đơn. Form chuyển khoản cọc ngay trong booking thiếu ngân hàng. Cả hai có đường xử lý ở API (B-003, B-004).
- **Giữ E26 và E19 tách biệt.** M2 thay rõ quy tắc cũ. Không biến thanh toán thành xác nhận khách đã nhận pet. Không cần viết lại Billing hoặc đổi schema cho nhóm sửa ưu tiên.

### Phạm vi và độ tin cậy

Đã đối chiếu trực tiếp `git ls-remote` trên [kdr1416/SE310-spa-pet-and-hotel](https://github.com/kdr1416/SE310-spa-pet-and-hotel/tree/0682c92d30d529a9c24b17797777d3f7ed2142b3), nhánh `feat/sprint3-enterprise-readiness`, hai lần cùng SHA **`0682c92d30d529a9c24b17797777d3f7ed2142b3`**. Remote-tracking ref trùng khớp. Đọc Git object theo SHA vì workspace là `develop`. CodeGraph chỉ dùng định hướng. Không có công cụ kiểm tra coverage của codebase-memory trong phiên nên bằng chứng lấy trực tiếp từ source tại SHA. Chỉ xét UI live qua Vue, adapter, DTO và regression tests. Không chạy ứng dụng, test, migration, seed, SQL hoặc giao dịch. “Actual” là kết quả suy ra tĩnh, chưa đo trên môi trường triển khai. Race dưới đây là lịch xen kẽ khả thi, không phải sự cố đã quan sát.

**Tra cứu file:line** theo SHA trên. Tên file duy nhất được viết gọn. Service thuộc `backend/src/PetSpa.Api/Services/{Booking,Care,Billing,Reporting,Overview}` hoặc ngay trong `Services/`, controller thuộc `Controllers/`, cấu hình EF thuộc `Data/Configurations/`. DTO và enum thuộc `backend/src/PetSpa.Core/`. Vue thuộc `frontend/src/components/{booking,finance,reports,tracking}` hoặc `views/{admin,customer}`, JS thuộc `services/api/`, `composables/`, `utils/`. Test thuộc `backend/tests/PetSpa.Tests/` hoặc `frontend/tests/components/`.

## 2. Ma trận nguồn quyết định

Ký hiệu **D** = `docs/requirements/scope-and-decisions.md`, **A** = `docs/design/api-contract.md`, **S** = `docs/design/system-design.md`, **R** = `docs/requirements/SRS_He_Thong_Quan_Ly_Spa_Thu_Cung_AI_Readable.md`. Các spec trong `docs/superpowers/specs/` được nhận diện bằng ngày và tên. Chỉ coi quy tắc cũ bị thay khi có căn cứ rõ.

| Chủ đề | Quyết định và contract | Source và UI | Khuyến nghị |
|---|---|---|---|
| D05–06, Q02–03 | D:31–32,57,64,137 và S:401. Một suất mỗi pet Hotel mỗi đêm [nhận, trả), chung lịch, M2-06 cho pet chỉ Spa cùng đơn | BookingCreateService.cs:248–281, HotelCapacityCalculator.cs:25–49. Tách dòng phòng, cùng hóa đơn | Giữ. Chặn lệch lịch và tiền B-001 |
| D07, Q06 | D:33,78–82 còn hệ số và core không cọc. S:403, A:41,358,380 và amendment 2026-12-12 integration corrections dùng bốn giá snapshot, biên hiện hành. D:132–138 bổ sung extension | CheckinService.cs:336–380, pricing.js:8–20. Có fallback dữ liệu cũ | Giữ bảng giá theo mã size, không nhân thêm hệ số. Chốt riêng nhánh bỏ một dịch vụ R:97 |
| D08, Q08, T09 | D:34,89–93 gộp, nhưng **D:148 tuyên bố thay Q08/T09**, S:411, A:360–363 và R:376–379 tách | InvoiceService.cs:398–436 và HandoverService.cs:159–182 tách. BookingState.cs:5–9 không có READY | Giữ M2. Đề nghị đánh dấu D08 cũ và chỉnh bước READY ở BookingProgress.vue:38–39 khi sửa tài liệu/UI |
| M2-01/02/06/11 | D:132–133,137,142. A:371,415 và amendment 2026-12-19 UI/UX WP-D:49–59. Cọc 30%, 30 phút, xác nhận thủ công | HotelDepositSetting.cs:13–43 và BookingCreateService.cs:286–292,626–639. Thiếu cờ hoặc tắt → off, sai kiểu → Hotel lỗi 503. A:369 cấm cấu hình bật cọc tắt giữ chỗ, reader Q-1 coi tổ hợp đó off | Giữ Q-1 khi đọc, phân biệt validation khi ghi cấu hình. Chuẩn hóa half-up 1 đ theo S:242 còn ghi đề xuất |
| M2-03 và D20 | D:134,160, A:376. Miễn phát sinh sau PAID. D20 chỉ hiệu lực Pha 2 có ca trả và duyệt API | AdminOperationsService.cs:331–365 có E59. E13 vẫn bắt ngày trả sau ngày nhận | Giữ phí thủ công trước PAID. Không tính 50% hoặc 0 đêm như tính năng đang mở |
| M2-04/05/07 | D:135–138, S:447–451, A:360–362,372. Một hóa đơn cả đơn kể cả phần đã làm khi hủy | BillingSettlementHelper.cs:65–96 yêu cầu thêm dấu trả pet hủy, cả đơn hủy phải hết nghĩa vụ cọc. UI lệch B-003 | Giữ dấu trả thực tế, làm rõ điều kiện này trong M2-04. Phân xử hủy sau E48 theo B-009 |
| Hủy toàn đơn | R:287,301–305, S:649. Quầy từ chối hoàn, khách hủy ≥2h hoàn, muộn/no-show giữ | BookingManagementService.cs:232–255,297–338 áp mốc giờ cả khi từ chối. DepositAccounting.cs:21–28 loại STAFF_REJECTED khỏi giữ | Sửa việc tạo lệnh B-006. Chốt cách xử lý tiền đến sau hủy muộn |
| Snapshot và thu | R:390–419, A:192,249,255–256,362–363, S:157,244,447 | E23 tự PAID khi cọc phủ đủ, E26 thu ròng. UI chỉ thông báo phân bổ sau khi đã khóa | Giữ tiền, thêm xác nhận trước khóa. Chốt ai được phân bổ đủ |
| Đối soát | R:433 nói đối chiếu với PAID. Spec 2026-12-03 enterprise readiness M7:329–336,557–558 phân biệt doanh thu và dòng tiền | RevenueReportService.cs:44–112,165–205 và RevenueReportTab.vue:22–76,154–161 tách chỉ tiêu | Giữ M7. Đối chiếu sao kê theo giao dịch, giải trình chênh kỳ, không ép tổng bằng nhau |

## 3. Vòng đời từ màn hình đến sổ tiền

### 3.1 Đặt, duyệt, tiếp nhận và phục vụ

1. **Ước tính → đặt.** LiveSpaBookingForm.vue:463–489,668–674,835–850 dùng pricing.js:23–74 cộng combo, dịch vụ lẻ và phòng. E04/E05 tính lại ở server theo kg thuộc [từ, đến), cộng giá từng dòng tại size khai báo và số ngày lịch × giá phòng. BookingCreateService.cs:265–288,515–546,584–615,626–639 lưu `don_dat_lich.tong_tam_tinh`, size cam kết trong policy, bảng giá dòng và giá lẻ từng thành phần, `GiaPhongCamKet`, `SoDemChot` ngay lúc đặt. Không có ba bộ số đêm độc lập. Cọc snapshot gồm cả pet chỉ Spa nếu có Hotel và bật cọc. BookingProjection.cs:44–108 trả tổng, pet, cọc và phí.
2. **Cọc → duyệt.** LiveSpaBookingDetail.vue:7–15 hoặc LiveDepositsRefundsWorkspace.vue:28–48 → sprint2Adapter.js:260–290 → E42. Mỗi lần nhận tạo một `giao_dich_thu`. Thiếu giữ CHO_THU cùng deadline, đủ trước hạn → DA_DAP_UNG. E11 chỉ PENDING và đủ cọc nếu có → CONFIRMED, không định giá lại (BookingManagementService.cs:184–197). Hết hạn khi giờ server ≥ hạn dưới khóa, hủy và dành hoàn, không khôi phục chỗ (DepositService.cs:125–205, DepositExpiryService.cs:123–161). E43 tải lại sổ cọc.
3. **Check-in E15.** LiveSpaBookingDetail.vue:127,568 → CheckinService.cs:294–310,330–398,530–538. Chỉ NOT_ARRIVED, chưa có invoice hiệu lực, booking CONFIRMED hoặc đã nhận pet khác. Cân thật, xác nhận khách, ảnh và giấy theo policy. SIZE_THUC_TE lấy giá size mới từ snapshot. THU_GON lưu size thực, giữ size tính tiền và giá cũ, cần nội dung. Cập nhật tạm tính theo chênh lệch, không đổi cọc. Phòng ưu tiên giá chốt/cam kết, giữ số đêm đã lưu. Thiếu snapshot có nhánh lấy catalog hiện tại (CheckinService.cs:365–370,592–602, InvoiceService.cs:166), cần khoanh dữ liệu legacy, không suy rộng bảo đảm bất biến cho dữ liệu hỏng.
4. **Phát sinh.** E20 chỉ WAITING/IN_PROGRESS/PAUSED có size chốt, lấy bảng giá lúc thêm, giữ suất/phút và snapshot thành phần. E21 chỉ hủy extra chưa làm, hoàn phút và trừ giá (ExtraChargeService.cs:114–236, CareService.cs:465–510). E22a/b/c phí nguyên dương theo pet hoặc chung, phí gỡ rối cần căn cứ, sửa theo delta, hủy mềm bằng HuyAt. Active invoice khóa thay đổi (ExtraChargeService.cs:266–356,438–472,552–574, LiveBookingFeesPanel.vue:15–47,69–71). Hủy pet không tự xóa phí. Kiểm tra phí trước khi khóa.
5. **READY.** E17 cần booking IN_PROGRESS, phân công và ca hiện tại hoặc Admin override, pet IN_PROGRESS, ảnh cuối hoặc ngoại lệ. Combo/extra phải xong, dịch vụ đơn ban đầu còn chờ được tự đánh HOAN_TAT. PAUSED phải RESUME (CareService.cs:267–317,520–559). Hotel-only không có dòng Spa nên qua điều kiện dịch vụ ngay. Không có điều kiện ngày trả, số đêm đã qua hay xác nhận trả phòng trong đoạn này. READY là trạng thái pet. Một pet READY chưa đủ để xuất hóa đơn khi pet khác đang làm hoặc chưa tới.

### 3.2 Khóa, thu và trả pet

```text
Booking PENDING → CONFIRMED → IN_PROGRESS ── PAID + đủ dấu trả ─→ COMPLETED
         └── hủy trước nhận → CANCELLED          └─ toàn hủy, quyết toán xong → CANCELLED
Pet NOT_ARRIVED → WAITING → IN_PROGRESS ↔ PAUSED
                                └→ READY → E19 sau PAID hoặc E48 có duyệt → DONE
Pet hủy E47 → CANCELLED → E49 ghi TraLaiAt, vẫn CANCELLED
Invoice E23 → UNPAID → E26 PAID
                   └→ E25 REVOKED → E23 mã mới liên kết bản cũ
        E23 → PAID nếu tổng dương được cọc phủ đủ
Refund E44 hoặc hệ thống → CHO_HOAN → E45 DA_HOAN
```

- **Lập.** LiveSpaInvoice.vue:101–117 → sprint1Adapter.js:451–480 → InvoicesController.cs:14–48 → InvoiceService.cs:81–244. E23 yêu cầu chưa có bản hiệu lực, mọi pet READY/DONE/CANCELLED. Dòng thường bỏ HUY, cần HOAN_TAT và giá chốt. Pet hủy chỉ thu dòng đã xong có giá dương, ghi chú phần combo đã làm. Hotel thường lấy SoDemChot, hủy lấy SoDemDaO. Cộng phí chưa hủy. Không tạo hóa đơn rỗng, ≤0 hoặc vượt 99.999.999.999.999 đ. Điều kiện booking cha còn thiếu ở B-007.
- **Lưu và đọc.** `hoa_don` chụp khách, tổng, cọc, còn phải trả. `ct_hoa_don` chụp nguồn, pet, tên khoản, size, số lượng, đơn giá, thành tiền. E24 trả dòng, QR chỉ UNPAID còn phải trả và cấu hình hợp lệ (InvoiceProjection.cs:14–46). Tên người lập và ngày hẹn đọc từ quan hệ hiện tại. BookingProjection.cs:32–34 ưu tiên bản hiệu lực, ẩn diễn giải nội bộ trong projection này. E25 cần quyền và lý do, chỉ UNPAID, giữ lines và số tiền, giải phóng phân bổ. E23 nối ThayTheHoaDonId (InvoiceService.cs:258–285,456–513). Không sửa PAID, không thấy luồng hoàn doanh thu PAID trong E44/E45.
- **Thu.** E26 yêu cầu INVOICE_COLLECT, UNPAID có dư nợ dương, CASH hoặc BANK_TRANSFER. Kiểm VND nguyên, bằng chứng khi trả thừa, thu ròng đúng đến đồng. Sai số → 409 AMOUNT_MISMATCH, sai dữ liệu → 400. Lưu số ròng vào giao dịch, tiền đưa/trả, phương thức, tham chiếu và bằng chứng vào audit. E26 không chia nhiều lần. Cọc đủ → E23 tự ghi PaidAt/ThuBoiId theo người lập, bỏ E26 và không sinh receipt 0 (InvoiceService.cs:268–302,345–436). QR chỉ hướng dẫn, không tự chứng minh đã trả.
- **Trả.** E19 yêu cầu PET_HANDOVER, xác nhận đã nhận, IN_PROGRESS + READY + PAID, ghi BanGiaoAt và người giao. E48 Admin có quyền, lý do, READY và sau thao tác còn pet khác đã check-in chưa DONE/CANCELLED, cho DONE trước PAID mà không tách hóa đơn. E47 chặn hủy pet thực cuối sau nhận sớm. E49 với pet hủy chưa trả kiểm **tổng cả đơn**, dương cần PAID, bằng 0 không được có UNPAID. Pet chưa check-in được đánh dấu trả ngay khi hủy (HandoverService.cs:32–46,159–182,231–270,334–344,371–393,425–445).
- **Đóng.** BillingSettlementHelper.cs:65–96 yêu cầu PAID + mọi pet còn lại DONE + mọi pet hủy có TraLaiAt để COMPLETED, không đợi hoàn dư cho nhánh này. Toàn hủy sau nhận giữ IN_PROGRESS đến khi trả đủ, tổng dương có PAID hoặc tổng 0 không còn UNPAID, hết CHO_HOAN và không còn cọc chưa xử lý, rồi CANCELLED. E45 gọi lại helper. Trước nhận có thể CANCELLED khi còn chờ hoàn. LiveBookingWorkspace.vue:154–169 tải lại server. Không lấy trạng thái suy đoán từ pet cuối làm xác nhận giao dịch.

### 3.3 Bảo toàn tiền, rollback và đối soát

Dùng VND nguyên. Gọi T là tổng dòng hợp lệ, R là tổng cọc thực nhận, H là tổng **mọi** lệnh hoàn, F là phần DA_HOAN, G là giữ lại hợp lệ, K là khấu trừ của invoice hiệu lực. Các ký hiệu này chỉ dùng cho bảng tính.

- DepositAccounting.cs:10–28 tính R, K, H, F, G. Đang chờ = H − F. Phần chưa phân bổ = R − K − G − H. Cần 0 ≤ F ≤ H và K + G + H ≤ R. Không trừ F lần hai. Giữ lại tính từ trạng thái hủy toàn đơn, chưa check-in, loại hủy, hạn và thời điểm, không tạo thêm receipt.
- InvoiceService.cs:242–255 thực hiện K = min(T, max(0, R − H)), Dư cần thu lúc lập = T − K. Công thức giả định không có G trên đơn được phép lập. E26 so với số snapshot, không tính lại K. E44 dưới khóa yêu cầu nghĩa vụ + H + hoàn mới ≤ R. Nghĩa vụ = G nếu hủy trước nhận, nếu không dùng K của bản hiệu lực hoặc min(max(0,R − F), max(0,TongTamTinh)) khi chưa có bản đó (BillingSettlementHelper.cs:55–62, DepositService.cs:310–363). E45 chỉ Admin có quyền sau thực trả, ghi HoanAt, tham chiếu, phương thức và chứng từ nếu có (DepositService.cs:396–475,623–628).
- **Chống ghi hai lần.** InvoiceService.cs:53–65,295–317,367–385,428–446,532–546,565–604 dùng transaction relational, khóa booking → cọc → invoice, đối chiếu actor/action/requestId và fingerprint, lưu kết quả audit trước commit. Cùng key khác nội dung bị từ chối. Key khác vẫn gặp guard UNPAID. DepositService.cs:81–123,209–232,314–336,418–452 khóa cùng booking, kiểm mã ngân hàng. CareOperation.cs:93–142 khóa booking và ghi audit cùng thay đổi. useSpaCommand.js:3–35 giữ payload và key khi chưa rõ kết quả trong vòng đời component. Reload làm mất bộ nhớ này, phải tra trạng thái trước khi thử lại, nhất là CASH cọc thiếu.
- **Ràng buộc.** HoaDonConfiguration.cs:18–23,48–51 giới hạn một invoice chưa REVOKED và một bản thay thế, bảo toàn T − K. CtHoaDonConfiguration.cs:18–23 kiểm số lượng, nguồn, giá không âm và phép nhân. GiaoDichThuConfiguration.cs:18–21,41–42 kiểm số dương, đúng một đích, unique requestId và cặp ngân hàng + mã khi cả hai khác null. HoanCocConfiguration.cs:18–21 kiểm số dương và enum. Các check này không tự đối chiếu tổng nhiều bảng.
- **Rollback.** Lỗi trước commit không được để lại header, lines, receipt hoặc audit lẻ. Có nhánh rollback tường minh khi đụng unique, các lỗi khác dựa vào dispose transaction. File E45 upload ngoài transaction có cleanup ở DepositService.cs:410–435,481–488. Không thể rollback tiền đã trao ngoài quầy hay chuyển ngoài hệ thống. Không suy ra an toàn tuyệt đối từ row lock.
- **E70.** Doanh thu = Σ TongTien của PAID theo PaidAt ngày Việt Nam, kể cả cọc phủ đủ. Đối chiếu bằng Spa + Hotel + phí. OverviewService.cs:42,65–68 cùng cơ sở. Thực thu = thu cọc + thu hóa đơn ròng theo XacNhanAt. Hoàn riêng = DA_HOAN theo HoanAt. Dòng tiền ròng = thực thu − hoàn. Công nợ = Σ ConPhaiTra toàn bộ UNPAID tại lúc đọc, không giới hạn kỳ. Không cộng cọc lần nữa vào doanh thu. Ví dụ ngày 1 thu cọc 150, ngày 2 PAID 500 và thu 350 thì doanh thu hai ngày lần lượt 0/500 và dòng vào 150/350. Với cùng tập đơn, giải trình chênh lệch bằng cọc nhận khác kỳ, phân bổ, giữ và hoàn. Đối soát quỹ CASH và sao kê BANK_TRANSFER riêng theo receipt và chứng từ hoàn. E70 tổng hợp hiện chưa cho breakdown theo phương thức.

## 4. Bảng tính tay B01–B20

Đơn vị **nghìn đồng** trừ nơi ghi đ. Δ = actual − expected trên cùng đại lượng. Giả định dữ liệu hợp lệ, các dòng đã làm xong nếu không ghi khác, cọc tắt trừ ca nêu rõ. Dùng giá minh họa, không dựa vào dữ liệu thật. “Bị chặn” không được quy thành thu 0. Ca chưa có quyết định dùng mốc so sánh ghi rõ, không áp thêm chính sách.

| Ca | Đầu vào và phép tính | Expected | Actual theo SHA | Δ và rủi ro |
|---|---|---|---|---|
| B01 Spa | M 200, CASH đưa 500, trả 300 có chứng cứ | T 200, thu 500 − 300 = 200 | PAID, receipt 200, READY chờ E19 | 0. Thiếu bằng chứng bị 400, B-008 |
| B02 Cân lại | Khai M 200, cân lại L 300, catalog mới L 350 | Theo size mới 200 + 100 = 300, thu gọn 200 | 300 hoặc 200 theo lựa chọn có xác nhận | 0. Không lấy 350 nếu snapshot đủ |
| B03 Combo | Combo 350 gồm 150 + 250 giá lẻ, dịch vụ khác 80 | 350 + 80 = 430 | 430, không cộng thêm 400 thành phần | 0. Nếu gửi lại thành phần thành dòng riêng xem B-012 |
| B04 Hotel 1 đêm | 20→21, 250/đêm | 1 × 250 = 250 | HOTEL số lượng 1, 250 | 0. READY sớm xem B-010 |
| B05 Hotel 3 đêm | 20→23, 250/đêm. Biến thể dời từ 20→21 sang 20→23 | Đặt mới 750. Theo lịch mới cũng 750 nếu chấp nhận đổi số đêm | Đặt mới 750. E13 từ 1 đêm vẫn 250. Đổi ngược vẫn 750 thay vì 250 | 0 hoặc −500/+500 so với lịch, B-001 |
| B06 Mixed một pet | Spa 200 + 2 đêm × 250 | 700 | Hai loại dòng cùng pet, 700 | 0. Không nhân giá phòng theo kg |
| B07 Multi-pet | A Spa 200, B Hotel 500, C combo 350 + 1 đêm 250, chung lịch 1 đêm với phòng B giá 500 | 200 + 500 + 350 + 250 = 1.300 | A READY, B đang ở thì E23 chặn. E48 A khi còn B thực, sau đủ điều kiện T 1.300 | 0. Không thu lẻ A, B-009 |
| B08 Cọc bật | Phòng 500 + Spa pet khác 200, thêm 80 sau đặt | Cọc 700 × 30% = 210. T 780, thu 570 | Nhận 100 còn thiếu 110, chưa duyệt. Đủ đúng hạn K 210, thu 570 | 0. 700.005 đ → 210.002 đ. B-004 |
| B09 Cọc tắt | Như B08, cờ off | K 0, thu 780 | Không tạo yêu cầu, thu 780. Cấu hình hỏng thì Hotel 503 trước đặt | 0. Phân biệt off và invalid |
| B10 Cọc đủ/dư | T 400 sau hủy, R 400 hoặc 510, H 0 | K 400, thu 0, dư 0 hoặc 110 | E23 PAID, không receipt 0. Dư 110 phải tạo E44 rồi E45 | 0 qua API. Toàn hủy kẹt UI B-003 |
| B11 Phí | Spa 200 + extra 80 + phí pet 30 sửa 40 + chung 20 đã hủy | 200 + 80 + 40 = 320 | 320, HuyAt loại 20. UNPAID khóa sửa | 0. Rà phí còn hiệu lực của pet hủy |
| B12 Hủy một phần | A Spa 200 + extra 80 chưa làm bị hủy. B hủy sau tắm 150 trong combo 350, ở 1/3 đêm × 250 | A 200 + B (150 + 250) = 600 | 600 nếu khai 1. Khai 0 còn 350 dù đã ở 1 | 0 hoặc −250, B-005. E49 B chờ PAID cả đơn |
| B13 Hủy | R 150. Khách hủy trước đúng 2h hoặc 119 phút. Sau nhận hủy riêng đã ở 1 × 250 | Hoàn 150 hoặc giữ 150. Sau nhận K 150, thu 100 | Khớp ba nhánh. Quầy từ chối ở 119 phút không tự dành hoàn | 0 với khách, −150 nghĩa vụ vào hàng chờ khi quầy từ chối, B-006 |
| B14 No-show | R 150, chưa nhận, cuối ca +30 phút, xác nhận không liên hệ | G 150, hoàn 0, doanh thu invoice 0 | G 150, thực thu 150 kỳ xác nhận. Nếu HET_HAN thì G 0, hoàn đủ | 0. Tránh dùng E47 thay hủy toàn đơn |
| B15 Sớm/trễ | 3 × 250, nhận bình thường sau 1 đêm hoặc trễ, phí được ghi 50 | Sớm 750. Trễ trước khóa 800. Phí mới sau PAID miễn, giữ 750 | 750/800/750. UNPAID muốn thêm phải E25 rồi E23 | 0. Không mặc định cộng 1 đêm hoặc 50%, B-010 |
| B16 Thu hồi | T 1.050, K 300. E25, thêm 80, E23 | Bản cũ còn 750 theo snapshot, mới 1.130 − 300 = 830 | REVOKED giữ lines, PAID mới thu 830, tổng phân bổ 300 | 0. Không cộng 750 vào nợ |
| B17 Hoàn một phần/toàn bộ | R 510, T 400, dành hoàn 60 rồi 50. Ca độc lập hết hạn nhận 100, sau thêm 155 | Hoàn tối đa 110 hoặc toàn bộ 255 | E44 60 + 50 hợp lệ, thêm 1 bị chặn. Hết hạn H 255, E45 chuyển sang F | 0 nếu trả đúng, rủi ro sửa lệnh B-002 |
| B18 Dành chưa trả | R 510, H 110 gồm F 40 và chờ 70, T 450 sau thêm phí | Có thể trừ 510 − 110 = 400, thu 50, dòng hoàn kỳ này 40 nếu F cùng kỳ | K 400, thu 50. Khi trả nốt 70 thì H vẫn 110 | 0. Trừ F lần hai sẽ thu dư 40 |
| B19 Replay | Dư 200, hai E26 cùng payload/key hoặc hai key. Thử nộp 199 riêng khi chưa thu | Một receipt 200, cùng key trả kết quả cũ, thiếu 1 bị 409 | Lock + replay + state cho một lần 200, key khác sau PAID bị chặn, 199 giữ UNPAID | 0 dự kiến. Không bảo vệ cùng sao kê trên hai đơn, B-011 |
| B20 E70 | Fixture AC7.2. PAID 350 + 150 + 0, cọc 120, thu invoice 230, hoàn 40, UNPAID 90 | Doanh thu 500 = 250 Spa + 200 Hotel + 50 phí. Vào 350, ròng 310, nợ 90 | Source cho 500/350/310/90, đếm 3 PAID, TB 166.667 đ, loại REVOKED | 0. Bản 0 trong fixture báo cáo không chứng minh E23 cho tạo T 0 |

## 5. Findings và biện pháp nhỏ nhất

**P0** có thể làm sai số tiền hoặc ghi sai thực trả. **P1** chặn luồng chính, có thể ghi sai nghĩa vụ hoặc thiếu kiểm soát quan trọng. **P2** gây nhầm, tăng thao tác hoặc cần xác nhận phạm vi. Các điểm cần quyết định chưa được coi là quy tắc mới.

### B-001 · P0 · E13 đổi thời gian nhưng giữ số đêm cũ

LiveSpaBookingDetail.vue:24–32,449–468 cho chọn ngày trả mới. BookingManagementController.cs:50–56 → BookingManagementService.cs:382–417,465–489 kiểm công suất kỳ mới, cập nhật ngày và slot nhưng không đồng bộ SoDemChot, TongTamTinh. CheckinService.cs:363–374 ưu tiên số đêm có sẵn. InvoiceService.cs:166–181 và HotelCapacityCalculator.cs:38–49 tiếp tục dùng số cũ. **B05** cho thấy sai cả hai chiều và nguy cơ bán lại đêm 2–3. Khác với khách thực tế về sớm. **Must** đề nghị từ chối đổi độ dài Hotel ở server trước mọi mutation và giải thích trên UI cho đến khi chốt quy tắc. Vẫn cho dời cùng số đêm. Nếu cần đổi độ dài, dùng giá phòng cam kết, tính delta cho mọi pet còn phòng, kiểm đồng thời công suất, tạm tính, slot Spa và chính sách cọc. Không âm thầm sửa cọc đã xác nhận. Rà riêng đơn đã lệch trước khi thu, không sửa lịch sử PAID.

### B-002 · P0 · Lệnh hoàn đang chờ có thể thay đổi số tiền sau khi Admin đã chuyển

DepositService.cs:161–188 cộng tiền đến sau HET_HAN/HUY vào lệnh CHO_HOAN đầu tiên. LiveDepositsRefundsWorkspace.vue:77–95,213–223 hiển thị số cũ, sprint2Adapter.js:319–349 và DepositDto.cs:39–48 không gửi số đã trả. E45: DepositService.cs:400–408,449–464 kiểm trạng thái rồi xác nhận **toàn bộ số đang lưu**. Ví dụ Admin đọc và chuyển 100, E42 ghi muộn 155 trước E45. Lệnh thành 255, E45 ghi F 255, thiếu trả 155 và E70 ghi hoàn dư 155. Cả hai transaction có thể tuần tự thành công. **Must** giữ nguyên từng lệnh đã phát hành, thêm lệnh riêng cho phần mới cần hoàn. Hiển thị lại mã và số tiền ở bước xác nhận. Regression hiện kỳ vọng tổng 255, cần phân biệt tổng và từng lệnh. Dù E45 chống ghi hai lần cho cùng ID, hai Admin vẫn có thể cùng chuyển tiền ngoài app trước khi xác nhận. Phân công một người chi, đối chiếu chứng từ trước khi chuyển.

### B-003 · P1 · Toàn pet CANCELLED còn tiền nhưng mất nút lập

LiveSpaInvoice.vue:7–8,101 yêu cầu có ít nhất một READY/DONE. API E23 cho toàn hủy có dòng hợp lệ. E49 chặn khi tổng dương chưa PAID (HandoverService.cs:430–438). Ngay cả T 400, cọc 510, hoàn 110 vẫn cần E23 để phân bổ. Flows/Sprint2HotelComboFlowTests.cs:239–302 gọi được API trực tiếp. **Must** mở E23 cho IN_PROGRESS toàn hủy đã quyết toán có khoản dương, kể cả khi cọc đủ. T = 0 hướng E49 và hoàn dư, không dựng hóa đơn giả. Nếu pet A hủy, B còn đang làm và tổng dương, E49 A cũng bị khóa đến khi cả đơn đủ điều kiện. Cần giải thích và chốt ngoại lệ trả thực tế, không tự bỏ kiểm tra PAID.

### B-004 · P1 · Thu cọc chuyển khoản và tiền đến muộn thiếu đường thao tác

LiveSpaBookingDetail.vue:10–15,304–312 mặc định BANK_TRANSFER nhưng không nhập ngân hàng. sprint2Adapter.js:282–289 bỏ trường trống. DepositService.cs:64–68 bắt buộc cả ngân hàng và mã, dẫn tới 400. A:207 đánh dấu optional chung. Form AdminFinanceView.vue:65 → LiveDepositsRefundsWorkspace.vue:31–48 có cả hai nhưng cũng chỉ mở CHO_THU. Khi worker đã đặt HET_HAN hoặc trạng thái HUY, E42 có nhánh ghi tiền muộn, hai UI này đều ẩn. Form điền nguyên yêu cầu sau lần thu thiếu (dòng 147–157), có thể nhập nhầm. **Must** đồng bộ required theo phương thức, điền phần thiếu, vẫn ghi đúng thực nhận khi thừa. Thêm thao tác riêng “Ghi tiền đến muộn để hoàn” có cảnh báo không giữ chỗ. Không đổi sang CASH để vượt validation.

### B-005 · P1 · Số đêm hủy có thể sai trong khoảng hợp lệ

LiveSpaBookingDetail.vue:81,322–330 mặc định 0. sprint2Adapter.js:362–368 đổi số không nguyên hoặc âm thành 0. HandoverService.cs:255–270 so khớp ID thành phần với server nhưng chỉ kiểm khoảng 0…SoDemChot với Hotel đã nhận. BillingSettlementHelper.cs:16–35,99–126 và InvoiceService.cs:187–202 dùng trực tiếp số đó. B12 có thể mất 250 hoặc thu thừa nếu khai nhiều. A:372 đòi bằng chứng. **Must** không tự đổi dữ liệu sai thành 0, hiện ngày nhận, đêm cam kết và đề nghị theo ngày Việt Nam. Chốt mốc đếm với Hotel, kiểm server và buộc giải trình khi khác theo quyết định. Không áp đếm đêm hủy vào nhận sớm thông thường.

### B-006 · P1 · Từ chối muộn và giữ cọc có thể lệch hàng chờ

BookingManagementService.cs:243–255,300–329 chặn STAFF_REJECTED khi CHO_THU, và khi đã đủ cọc nhưng quầy từ chối PENDING dưới 2h thì không tạo CHO_HOAN. DepositAccounting.cs:21–28 cũng không giữ khoản này. Cọc 150 thành R 150, G = H = 0, cần Admin phát hiện và E44 thủ công. R:287 và S:649 yêu cầu hoàn. TrackingService.cs:143–150,191–230 chỉ cho khách tự hủy từ 2h và dành hoàn số chưa xử lý. **Must** tách STAFF_REJECTED khỏi cutoff, tạo lệnh cho phần đủ điều kiện chưa dành hoàn. Chốt từ chối khi cọc đang thiếu. Một nhánh khác cần xác nhận là E42 sau HUY dùng R − H, có thể đưa cả cọc trước đó bị giữ do hủy muộn vào hoàn. Ví dụ giữ 50 rồi đến thêm 20, H có thể lên 70 và G về 0. Xác định khoản nào thật sự đến muộn trước khi gom.

### B-007 · P1 · Phí còn hiệu lực trên đơn hủy trước tiếp nhận

ExtraChargeService.cs:308–356 cho thêm phí khi CONFIRMED. E47 trước check-in ghi TraLaiAt. BillingSettlementHelper.cs:34,81–92 vẫn cộng phí nhưng có thể đóng CANCELLED dù tạm tính dương khi chưa nhận. InvoiceService.cs:78–88,213–255 không kiểm booking cha, vẫn có thể lập qua API nếu mọi pet CANCELLED và còn phí. Ví dụ phí chung 20, hủy pet cuối trước nhận, R 150. Có thể khấu trừ 20 trên đơn đã đóng, hoặc hoàn hết trước rồi phát sinh UNPAID 20. **Must** chốt phí nào được giữ trước tiếp nhận. Chặn tạo mới E23 trên đơn terminal không có phục vụ, xử lý phí trước khi đóng, vẫn cho replay hợp lệ. Không tự xóa phí hoặc bỏ nhánh toàn hủy sau nhận.

### B-008 · P1 · Tiền thừa và dư nợ hiển thị gây nhầm

LiveSpaInvoice.vue:44–73,132–138 gọi bằng chứng “nếu có”, chỉ hiện ròng, cho tham chiếu 200 ký tự. InvoiceService.cs:345–353 yêu cầu bằng chứng khi trả thừa và giới hạn tham chiếu 150. Với 500/300 không nhập bằng chứng bị 400. Sau E26, ConPhaiTra vẫn 200 theo snapshot đúng constraint, UI vẫn ghi “Còn phải trả” và có thể hiện thiếu QR. sprint1Adapter.js:64–72,97–110 và CustomerTrackingView.vue:255–276 lấy ConPhaiTra làm số “Hóa đơn”, nên T 400 được cọc phủ sẽ hiện 0. **Must** hiển thị tổng, phân bổ, phần đã thu và dư hiện tại theo trạng thái. Chỉ UNPAID mới nhắc thu/QR. Tính tiền thừa gợi ý, bắt xác nhận đã trả và bằng chứng có điều kiện. Không sửa ConPhaiTra trong DB.

### B-009 · P1 · Nhận sớm và hủy khi có từ ba pet

R:384 cấm hủy các pet còn lại, A:372 ghi “chưa nhận sớm”, S:451 chặn hủy pet còn lại. HandoverService.cs:237–253 chỉ chặn khi không còn pet thật khác. A đã nhận sớm, B và C đã vào tiệm thì hủy B vẫn được. Với hai pet, chỉ còn B thì chặn. LiveSpaBookingDetail.vue:72–74,303 còn tính NOT_ARRIVED khi bật nút E48, server:377–383 không tính. **Must chốt** cấm mọi E47 sau E48 hay chỉ pet thực cuối. Đồng bộ API, nút và test ba pet. Giữ guard không giao hết trước PAID.

### B-010 · P1 · Hotel có thể kết thúc ngay ngày nhận, thiếu thao tác miễn phí trễ

CareService.cs:267–317 và Flows/Sprint2HotelComboFlowTests.cs:336–338 cho START → READY với Hotel. Không có gate theo ngày ở E23/E19. Trường hợp khách thật sự nhận sớm vẫn thu đủ cam kết theo D:57. Nếu nhân viên nhầm READY là xong phần Spa thì có thể khóa phát sinh Hotel quá sớm, kể cả tự PAID. HotelCapacityCalculator.cs:25–49 không kéo dài giữ chỗ sau kỳ khi khách trễ, không tự nhả riêng DONE sớm trong đơn còn IN_PROGRESS. AdminOperationsController.cs:41–43 có E59 sau PAID khi còn pet chưa trả, chưa thấy binding route này trong frontend live. **Must** hiển thị ngày trả và cảnh báo trước READY/E23, chốt điều kiện xác nhận đón sớm. **Should** đưa E59 vào màn trước bàn giao và cảnh báo Operations khi quá hạn. Không tự thu sau PAID.

### B-011 · P1 · Chống trùng cùng hóa đơn chưa bảo đảm đối chiếu cùng sao kê

InvoiceService.cs:345–365,411–423 cho tham chiếu trống, ghi MaGiaoDich nhưng không gán NganHang. Unique có điều kiện ở GiaoDichThuConfiguration.cs:42 không phủ E26 như E42. Hai invoice mỗi cái 200, khác key, cùng tham chiếu có thể tạo hai receipt 400 dù thực tế chỉ chuyển 200. Đây là rủi ro đối soát liên đơn, không phải double-click cùng invoice. A:192 cho tham chiếu optional. **Must** đối chiếu sao kê trước ghi nhận, cảnh báo tham chiếu trùng. Chốt ngân hàng và phạm vi duy nhất trước khi siết contract. Không coi tham chiếu tự do là định danh duy nhất toàn hệ thống.

### B-012 · P2 · Nút hủy dịch vụ và dịch vụ trùng combo

LiveSpaBookingDetail.vue:54–63 mở hủy cho mọi dòng chờ nhưng CareService.cs:465–473 chỉ nhận extra. BookingProjection.cs:79–98 chưa trả LaPhatSinh. Khách không chấp nhận đổi giá theo R:97 chưa có đường hủy riêng dịch vụ gốc qua E21. LiveSpaBookingForm.vue:463–472 lọc phần trùng combo, BookingCreateService.cs:109–114,214–226,272–274,707–721 cộng từng dòng yêu cầu, distinct ID để tải catalog. Nếu một dịch vụ hợp lệ được gửi riêng cùng combo chứa nó, giá lẻ có thể cộng thêm dù nhân viên không định làm lần hai. **Should** làm rõ mua lặp theo ca, chỉ bật hủy khi được phép. Không tự loại các lần làm riêng hợp lệ.

### B-013 · P2 · Danh sách hoàn và lịch sử chưa đủ để đối soát

LiveDepositsRefundsWorkspace.vue:28–32,129–142,165–195 chỉ lấy trang 1 cỡ 50, không hiện rõ G và có thể đề nghị hoàn cao hơn khả dụng khi chưa có invoice. Ví dụ R 510, tạm tính 400, UI đề nghị 510, E44 chỉ cho 110. Tải lại 409 không bổ sung nghĩa vụ thiếu trong DTO. BookingProjection.cs:32–34 ưu tiên một invoice. LiveSpaInvoice.vue:12–15 chỉ hiện ID thay thế. **Should** phân trang E43/E46, hiện giữ lại và đang chờ, phân biệt cận trên với số được hoàn, cho mở bản trước qua E24 theo quyền. Dữ liệu lịch sử còn lưu.

## 6. Đề xuất màn hình và thao tác

**Trước khi khóa cần preview**, nhất là E23 có thể PAID ngay. Hiện LiveSpaInvoice.vue:17–44 đã có pet, số lượng và đơn giá sau lập nhưng chưa ghi rõ đơn vị đêm, chưa có tổng phụ từng pet, phí chung và tên trùng khó phân biệt. BookingProjection.cs:54–108 thiếu đơn giá phòng, số đêm thực dùng và giá chi tiết trước khóa. Không dựng “giá chính xác” từ catalog hiện tại. Bước nhỏ nhất là bảng kiểm tạm tính từ server, danh sách phí và xác nhận phân bổ. Nếu cần preview chính xác, cho server trả phép tính cùng logic dựng dòng E23. Khi ghi, tính lại dưới khóa và từ chối nếu khác nội dung vừa xác nhận.

```text
Đơn #42   ·   Xem trước, chưa khóa   ·   2/2 pet đã quyết toán
Milo #11    READY       Spa M                         200.000
                        Hotel 20→22    2 đêm × 250.000 500.000
                                          Cộng Milo   700.000
Bông #12    Đã nhận sớm Combo L                       350.000
Phí chung               Đón trễ trước thanh toán       80.000
Tổng                                                1.130.000
Cọc nhận 300.000   Giữ 0   Chờ hoàn 0   Đã hoàn 0
Khấu trừ                                              300.000
Phải thu                                              830.000
[Kiểm tra lại phí]           [Xác nhận phân bổ và lập hóa đơn]

#INV…   UNPAID   ·   Thay thế #…   [Xem bản cũ] [Thu hồi]
(•) Tiền mặt  ( ) Chuyển khoản
Khách đưa 1.000.000     Cần trả lại 170.000
Đã trả lại [170.000]    Bằng chứng [__________________]
Thu ròng 830.000        Chênh lệch 0       [Xác nhận đã thu]

#INV…   PAID   ·   Đã thu 830.000   ·   Còn thu 0   [In]
Milo  [ ] Khách đã nhận đúng pet     [Bàn giao]
Bông  Đã nhận sớm                    Không giao lần hai
```

- **Trước E23** hiện từng pet chưa đủ điều kiện và hành động tiếp theo. Nhóm theo maChiTietDon, không theo tên. Phân biệt số đêm đặt, chốt và dùng khi hủy. T dương và K = T thì ghi rõ “Lập sẽ thanh toán bằng cọc, không thu hồi được”, hiển thị dư cần hoàn. Không dùng E23 để xem thử.
- **UNPAID** hiển thị số hóa đơn, người lập, giờ lập, mã đơn, ngày hẹn và khách theo quyền (R:414–419). CASH gợi ý max(0, khách đưa − cần thu), hiện thiếu nếu âm, không tự đánh dấu đã trả. BANK_TRANSFER hiển thị QR đúng số, nhắc kiểm tra tiền vào và tham chiếu. Giữ cùng requestId khi mất phản hồi. REVOKED hiển thị “Đã thu hồi, không còn hiệu lực”, ẩn QR, khóa thu. PAID chỉ còn giao, trả pet hủy, xử lý dư và E59 nếu phù hợp.
- **Hoàn** tách “Dành hoàn” và “Đã thực trả”. Ví dụ cọc 510.000, khấu trừ 400.000, đang chờ 70.000, đã trả 40.000, tạo thêm tối đa 0. Mở E45 hiện mã đơn, mã lệnh, số tiền cố định, phương thức, thời điểm thực chi, tham chiếu và chứng từ. Khi chưa rõ kết quả, chỉ thử lại việc ghi nhận, không chuyển lần nữa.
- **In tối giản nên có sau khi gỡ lỗi chặn.** Dùng print CSS với E24, gồm thông tin UC34, dòng/tổng phụ, tổng, cọc, số đã thanh toán, trạng thái và bản thay thế. Không in ghi chú nội bộ, chứng từ hoặc QR cũ. Không cần PDF service. Đừng in phương thức hoặc tiền khách đưa từ form chưa được server xác nhận.

## 7. API, schema và dependency

| Bên phụ trách | Trong contract hiện có | Chỉ mở rộng sau khi duyệt |
|---|---|---|
| Hotel + Booking | E13 kiểm độ dài trước ghi, giữ khóa và cùng nguồn tính đêm với capacity. E47 kiểm khoảng, lý do, thời gian và bằng chứng. Cảnh báo overstay cho ca sau | Nếu cần dữ liệu trước khóa, thêm số đêm và giá chốt vào DTO nội bộ. Mốc checkout mới, D20 và migration ca trả nằm ngoài đợt này |
| Billing | E42 tạo lệnh riêng cho phần hoàn mới. E23 kiểm trạng thái trước tạo. E25 giữ liên kết. E26 giữ guard thu đúng. E44/E45 kiểm nghĩa vụ và trạng thái dưới lock | Thống nhất required theo phương thức ở A:192,207. Cân nhắc số có thể hoàn do server tính, xác nhận số tiền dự kiến khi E45, hoặc preview E23 có kiểm thay đổi. Tránh thêm endpoint khi chỉ cần hiển thị |
| Operations + Care | E17 cảnh báo Hotel, E19/E48/E49 hiển thị điều kiện. Hướng dẫn E59 trước khi giao pet cuối. E47 đối chiếu phần đã làm | Xác nhận quy tắc ba pet, nhận pet hủy khi còn pet khác và dịch vụ gốc. Có thể thêm cờ LaPhatSinh cho UI nội bộ |
| Finance UI + Reports | Tách trạng thái, kiểm input, điều hướng, E24 lịch sử, phân trang, đối chiếu E70 và tổng theo dòng | Chỉ bổ sung breakdown phương thức hoặc thông tin receipt theo quyền nếu cần đối chiếu quỹ ngay trong app |

Không đề xuất bảng mới, migration, webhook hay thay API hàng loạt. Khi đổi contract phải cập nhật DTO, adapter và regression cùng nhau. Schema chỉ xét riêng nếu quyết định sau này cần lưu dữ liệu mới. Không mở thêm dữ liệu nhạy cảm cho tracking.

## 8. Regression và fixture

**Đã đọc, chưa chạy.** Các assertion mô tả hành vi kỳ vọng của test tại SHA, không phải kết quả pass.

| Nhóm | Bằng chứng có sẵn | Bổ sung ưu tiên |
|---|---|---|
| Giá và hủy | Care/WeightBandSnapshotEndpointTests.cs:27–50, Foundation/BillingSettlementTests.cs:15–82, Care/PetExceptionsEndpointTests.cs:360–445 | B02, B03, B05, B12. E13 1→3 và 3→1, dời cùng độ dài, pet đã hủy, kiểm cả slot và phòng. E47 số đêm trong khoảng nhưng sai thực tế |
| Invoice | Billing/InvoicesEndpointTests.cs:33–154,208–260,293–354,403–578. Flows/Sprint2HotelComboFlowTests.cs:154–208,336–380 mô phỏng lỗi ghi line PostgreSQL và kiểm không còn header, line, audit | B10, B16, B19. Đua E25/E26 và E23/E44. Lỗi sau ghi receipt trước audit phải giữ UNPAID, 0 receipt, 0 audit thành công, retry đúng một lần. Kiểm E23 trên booking đã đóng |
| Cọc | Billing/DepositsRefundsEndpointTests.cs:35–106,154–275,380, Flows/Sprint2HotelComboFlowTests.cs:390–426, Booking/BookingManagementEndpointTests.cs:316–358 | B08–09, B13–14, B17–18. 29:59 và 30:00, hủy đúng 2h và 119 phút, quầy từ chối, HUY có G, hai E45 cùng lệnh. Chèn E42 giữa đọc lệnh và xác nhận, kiểm cả từng lệnh và E70 |
| Bàn giao | Care/HandoverEndpointTests.cs:283–326,345–502, Care/PetExceptionsEndpointTests.cs:552–712, Foundation/BillingSettlementTests.cs:101–180 | B07, B10, B15. Hai E48 đồng thời không giao hết. Ba pet sau E48. E49 trước/sau E19, E45 cuối. Không COMPLETED khi pet hủy còn tại tiệm |
| UI live | LiveFeeAndInvoice.spec.js:36–140, LiveDepositsAndHandoverExceptions.spec.js:42–79,211–224. Test inline mock thành công chỉ so một phần payload, không bắt thiếu ngân hàng | Mount với adapter thật và HTTP giả lập đúng validation. B01, B04, B08, B10–12. Check PAID còn 0, QR ẩn, bằng chứng, mất phản hồi, trang 2, chuyển khoản muộn và toàn hủy |
| Báo cáo | Reporting/RevenueReportEndpointTests.cs:392–421,451–502 | B20, hai kỳ cọc/thu khác ngày, hoàn chờ qua nửa đêm, xác nhận 17:30 UTC thuộc ngày VN sau, đối chiếu Overview cùng kỳ và công nợ ngoài kỳ |

**Fixture đề nghị cho lần triển khai.** Dùng WebApplicationFactory với clock cố định, PostgreSQL cách ly cho lock/rollback và Vitest cho UI. Dùng ba pet khác ID, hai pet trùng tên, M 200.000/L 300.000, phòng 250.000, combo 350.000 gồm tắm 150.000 và phần còn lại 250.000, extra 80.000, một phí hủy. Tách fixture chưa nhận, đang làm, toàn hủy và PAID. Dựng lại ca 510.000 − 110.000 = 400.000 từ Flows/Sprint2HotelComboFlowTests.cs:239–302 trên UI. Mỗi lần kiểm cả response, trạng thái DB, số receipt, từng lệnh hoàn, audit, snapshot cũ và reload. Dùng hai client độc lập cho race. Tuyệt đối không dùng tiền thật.

## 9. Ưu tiên 14 ngày, 4 người và quyết định cần chốt

Ước lượng theo **ngày công**, gồm test cho thay đổi, chưa phải cam kết phân công. Giả định giữ schema và tạm chặn đổi số đêm nếu chưa chốt. Rủi ro lịch cao nhất là đổi chính sách giữa đợt.

| Mức | Phạm vi và người đề xuất | Công | Điều kiện ra khỏi bước |
|---|---|---|---|
| Must · ngày 1–2 | Lead + Hotel + Operations chốt các câu dưới, thống nhất fixture và tiêu chí | 2–3 | Có đáp án cho nhánh ảnh hưởng tiền hoặc giới hạn tạm được duyệt |
| Must · ngày 2–7 | Người 1 Booking/Hotel B-001,005,006. Người 2 Billing B-002,007 và kiểm soát B-011 | 8–11 | Không lệch số đêm, không sửa lệnh cũ, đúng chính sách hủy, không ghi receipt trùng |
| Must · ngày 2–8 | Người 3 UI B-003,004,008. Người 4 Care/QA B-009,010 và fixture liên luồng | 8–11 | Hoàn tất B10 trên UI, thu/hoàn đúng phương thức, biểu thị rõ pet còn tại tiệm |
| Must · ngày 8–11 | Cả nhóm kiểm chéo B01–B20, race, rollback, đối soát qua ngày | 5–7 | Không còn P0, không kẹt luồng bắt buộc, có số đối chiếu và bằng chứng |
| Should · ngày 11–12 | Phân trang/lịch sử B-013, B-012, E59, preview chi tiết và in tối giản theo sức còn lại | 3–5 | Không mở rộng phạm vi nếu ảnh hưởng Must |
| Deferred · chừa ngày 13–14 cho lỗi | D20, tự gia hạn, chia invoice theo pet, thanh toán nhiều đợt, hoàn sau PAID, tích hợp ngân hàng | Chưa ước lượng | Chỉ mở khi có yêu cầu và duyệt thiết kế riêng |

**Câu hỏi cần chủ nghiệp vụ quyết định, theo thứ tự ảnh hưởng**

1. E13 có cho thay đổi số đêm hay chỉ đổi ngày giữ nguyên độ dài? Nếu cho phép, xử lý phần chênh và cọc snapshot thế nào? Đề xuất giữ nguyên độ dài trong đợt này để tránh thu sai.
2. Hotel READY là sẵn sàng trả thực tế hay chỉ xong việc Spa? Sự kiện nào xác nhận khách đón sớm và mốc nào tính đêm E47 khi qua nửa đêm? Đề xuất xác nhận trả thực tế riêng về mặt thao tác, giữ giá nhận sớm thường.
3. Quầy từ chối lúc cọc thiếu, tiền mới đến sau hủy muộn, và phí đã nhập trước tiếp nhận được xử lý thế nào? Đề xuất tách tiền đủ điều kiện giữ khỏi tiền mới và không tự thu phí chưa được duyệt.
4. Sau E48 cấm hủy mọi pet còn lại hay chỉ pet thực cuối? Có được trả pet hủy chưa phát sinh tiền riêng khi cả đơn còn nợ? Đề xuất giữ kiểm tra tổng đơn đến khi duyệt ngoại lệ.
5. Người có INVOICE_CREATE có được tự xác nhận phân bổ toàn bộ cọc? Có bắt buộc ngân hàng + mã cho E26 chuyển khoản và cùng phạm vi chống trùng với E42? Đề xuất xác nhận rõ trước khóa và đối chiếu chung nếu có định danh tin cậy.
6. Khách từ chối thay giá có được bỏ một dịch vụ gốc như R:97 và có được mua riêng thành phần combo lần hai trong cùng ca? Cần chốt trước khi mở rộng E21 hoặc loại dòng.

## 10. Có cần thay đổi logic nghiệp vụ thanh toán không?

**Có, ở các bước xác định khoản phải thu và ghi nhận hoàn.** Cần ngăn E13 làm lệch số đêm, kiểm bằng chứng đêm thực khi hủy, giữ nguyên số tiền từng lệnh hoàn, đưa khoản quầy từ chối vào đúng hàng chờ hoàn và ngăn lập mới trên đơn đã đóng trước phục vụ khi phí chưa được xử lý. Các lựa chọn về đổi độ dài, giữ cọc, quyền phân bổ và ngoại lệ giao pet cần quyết định như mục 9.

**Giữ công thức E26 thu ròng đúng số đã chốt, một invoice hiệu lực, PAID bất biến, cọc đủ không tạo giao dịch 0, E19 bàn giao riêng và E70 tách doanh thu khỏi dòng tiền.** Gỡ các chặn UI toàn hủy, chuyển khoản cọc và bằng chứng tiền thừa. Không gộp PAID với DONE và không sửa số snapshot chỉ để hiển thị dư nợ bằng 0.
