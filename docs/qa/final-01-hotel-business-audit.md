# 01 · Audit nghiệp vụ Hotel và phạm vi demo

**Baseline** · [kdr1416/SE310-spa-pet-and-hotel @ 0682c92d30d529a9c24b17797777d3f7ed2142b3](https://github.com/kdr1416/SE310-spa-pet-and-hotel/tree/0682c92d30d529a9c24b17797777d3f7ed2142b3) · feat/sprint3-enterprise-readiness · merge #93, 20/12/2026 21:27:35 +07. Hai lần đọc `git ls-remote` cùng SHA, object local là commit. Checkout gốc là develop @ 035de7db9655adee0cdf07fc0da888b08956a739. Đọc bằng git show/grep tại SHA, kể cả tài liệu QA. Không dùng bản working tree làm bằng chứng integration.

## 1. Executive summary

**Chưa duyệt demo toàn trình.** Có thể chuẩn bị kịch bản Hotel thuần và Spa đặt kèm từ đầu. Chỉ chuyển sang GO sau khi diễn tập được nhận pet, giao ca, ảnh, quyết toán, bàn giao và kiểm lại capacity. Rủi ro lớn nhất là E13 bán trùng suất, E21 không thể hoàn tất từ Care và E23 bị ẩn khi toàn bộ pet hủy có phí.

Hệ thống quản lý **loại phòng và số suất mỗi đêm**. Một dòng pet Hotel chiếm một suất. Không có căn cứ để hiển thị số phòng, sơ đồ phòng, trạng thái dọn phòng hay gán chuồng cụ thể. Nên thêm một tab **Lưu trú** trong workspace nội bộ, đọc theo pet xuyên ngày, mở lại các thao tác hiện có. Không cần thêm bảng cho MVP.

**Phạm vi bằng chứng.** Implemented = thấy đường xử lý trong source. Partial = có một phần hoặc thiếu quy tắc. Bug = có phản ví dụ từ code. Missing = thiếu trong luồng đã khảo sát. Unverified = chưa chứng minh được khi chạy. Mức Critical chặn dữ liệu hoặc kết thúc luồng, High ảnh hưởng vận hành chính, Medium có cách xử lý thủ công, Low ảnh hưởng thông tin phụ. Mọi mô phỏng dưới đây là phân tích tĩnh. Không chạy test, server, migration, seed hay giao dịch demo. Computer Use lỗi khởi tạo Windows `CreateProcessWithLogonW failed: 3` sau retry, cả browser và Sky không lấy được UI. **UI runtime, PostgreSQL đồng thời, dữ liệu/phân quyền thực tế và storage đều Unverified.** CodeGraph chỉ định hướng do khác checkout, không có MCP codebase-memory để xác minh coverage, nên đối chiếu source trực tiếp.

**Cách tra cứu.** Số dòng tính tại SHA trên. Tên file ngắn tra bằng `git ls-tree -r --name-only 0682c92 | Select-String 'TênFile'`. Backend ở backend/src/PetSpa.Api/{Controllers,Services,Data/Configurations}, PetSpa.Core/{Entities,DTOs,Enums}. Frontend ở frontend/src/{components/booking,components/care,views/admin,services/api,utils,router,stores}. Test ở backend/tests/PetSpa.Tests và frontend/tests/components. Trong các bảng, Form = LiveSpaBookingForm.vue, Detail = LiveSpaBookingDetail.vue, Care = LiveSpaCareTasks.vue, Bill = LiveSpaInvoice.vue, Create = BookingCreateService.cs, Manage = BookingManagementService.cs, Check = CheckinService.cs, Move = HandoverService.cs, Rooms = HotelCapacityCalculator.cs, Settle = BillingSettlementHelper.cs. D/Q/M2 theo docs/requirements/scope-and-decisions.md, E theo docs/design/api-contract.md, SRS theo docs/requirements/SRS_He_Thong_Quan_Ly_Spa_Thu_Cung_AI_Readable.md.

### Quy tắc quyết định kết quả audit

- D04–07, Q02 (scope:30–33,53–57) quy định [ngày nhận, ngày trả) theo Asia/Ho_Chi_Minh. M2-06 (:137) **thay** cấm trộn pet ở Q03 (:62–63). SRS:241–261 xác nhận đơn hỗn hợp. Q08 cũ (:91–93) mô tả READY cấp đơn và trả tiền kèm DONE. M2-03–05 (:134–136), SRS:51–52 và contract:360–363 tách PAID khỏi bàn giao. Diagram bên dưới theo code.
- D15–17 (:110–112), M2-08 (:139) điều chỉnh vaccine và ngày nghỉ. D20 (:160) phụ thuộc Pha 2 có ca trả. BookingCreate.cs:7–10, Create:184–188,514–518 hiện chỉ nhận ngày trả, bắt buộc ít nhất một đêm. Không áp phụ thu theo ca hoặc gửi trong ngày vào MVP.
- Sprint 3 spec `docs/superpowers/specs/2026-12-03-sprint3-enterprise-readiness-design.md`:13,229–236 và plan `docs/superpowers/plans/2026-12-03-sprint3-enterprise-readiness-plan.md`:93,109 mô tả Care board E38 và cấu hình C2. MocCuoiCa là cuối ca **nhận**, không phải hạn trả. frontend-use-case-mapping.md:25–26,30,34 là bản đồ UC lịch sử, đánh dấu mock/thiếu UI dời lịch đã cũ so với Detail:24–29,449–471.
- docs/qa/sprint3-ui-ux-consolidated-audit.md:93–97,155,180 có cảnh báo cọc cũ. :215 ghi WP-D đã xử lý, phù hợp contract:415 và Form:845–849. :351–352,358 ghi nhận preselect và no-show ở vòng trước. :390,400,408,437 cho thấy trở ngại storage và giới hạn diễn tập nhiều pet/hỗn hợp. Không suy rộng thành kết quả của phiên này.

## 2. Bản đồ UI → HTTP → dữ liệu

Các đường dẫn dưới đây ghép với /api. I = /internal, A = /admin, B = I/bookings, P = I/booking-pets/{id}. {id} của P là **maChiTietDon**, không phải maThuCung. Mã E trong ma trận dẫn về đúng route, verb và quyền tại contract:46–73,82–115,132.

| Luồng | Route và điểm nối |
|---|---|
| Tra chỗ, tạo | GET /catalog E02, GET /booking-options E64, POST /availability E03, POST /bookings E04 hoặc B E05. sprint1Adapter.js:35,54–55,189,264, sprint2Adapter.js:55,91, BookingCreateController.cs:29,48 |
| Quầy | GET B, B/{id} E10a/b, POST B/{id}/confirm, cancel, reschedule E11–13. POST /tracking/cancel E09. sprint1Adapter.js:133–135,279–290, sprint2Adapter.js:100,140, BookingManagementController.cs:11–56 |
| Tiếp nhận | GET I/assignment-candidates E14, I/fur-conditions E62, POST P/check-in E15, PUT P/assignment E16. phase2Adapter.js:4–7, sprint1Adapter.js:372, sprint2Adapter.js:193, BookingPetsController.cs:28,55,89 |
| Trực | GET I/care-tasks E38, POST P/care-actions E17, P/care-logs E18, A/booking-pets/{id}/photo-exception E52. CareTasksController.cs:12–15, BookingPetsController.cs:180,266,438, sprint1Adapter.js:417,436 |
| Spa trong kỳ | POST P/extra-services E20, I/extra-services/{id}/actions E21, I/order-services/{id}/components/{componentId}/complete E61. sprint2Adapter.js:231, OrderServicesController.cs:16,54 |
| Rời tiệm | POST P/handover E19, A/booking-pets/{id}/cancel E47, A/booking-pets/{id}/early-handover E48, P/return-cancelled E49. sprint1Adapter.js:445, sprint2Adapter.js:364,381,393, BookingPetsController.cs:352,388,413,472 |
| Tài chính | POST I/deposits/{id}/receipts E42, A/refunds/{id}/confirm E45, B/{id}/invoices E23, I/invoices/{id}/checkout E26. Detail:7–10,167–168, Bill:7,64–79, sprint1Adapter.js:451–453 |
| Cấu hình | GET A/capacity-settings, PATCH A/room-types/{id} E33, PUT A/holidays/{date} E56, GET A/slots E34d. AdminCapacityController.cs:13–55, adminConfigService.js:20–21 |

**Persistence.** LoaiPhongConfiguration.cs:16–25 → loai_phong. DonDatLichConfiguration.cs:16,25,56 → don_dat_lich, request_id unique. ChiTietDonConfiguration.cs:16,34–37,46,52–65 → chi_tiet_don lưu FK loại phòng, nhân viên hiện tại, giá, đêm và thời điểm nhận. NhatKyChamSocConfiguration.cs:16,31–33 → nhat_ky_cham_soc lưu tác giả. Reservation là kết quả truy vấn đơn và pet. Việc nhả Hotel chủ yếu do đổi điều kiện đếm, khác bộ đếm slot/phút Spa.

### Current-state matrix

| Nghiệp vụ | Trạng thái | Quy tắc, evidence và giới hạn |
|---|---|---|
| Danh mục, số lượng, giá | Implemented | UC64, SRS:474. AdminSettingsView.vue:9–44,188–216 → E33 SYSTEM_CONFIG → CapacityAdminService.cs:134–155 khóa loại, chặn giảm dưới đỉnh đã giữ. E02 CatalogService.cs:89–104 lọc active. LoaiPhong.cs:10–20. Có sửa loại sẵn có, chưa thấy POST tạo loại ở controller này. |
| Phòng vật lý | Missing | D05 chỉ cần suất. ChiTietDonConfiguration.cs:52,64 tham chiếu loại. Ngoài phạm vi. |
| Tra theo đêm | Implemented | Form:202–251,705–725 → E64/E03 → BookingOptionsService.cs:14–36, AvailabilityService.cs:120–155, Rooms:20–55. Từng loại, từng ngày, thiếu một đêm trả lỗi toàn yêu cầu. Xem H-012. |
| Hotel thuần | Implemented | E04/E05, D04. Form:666–689 → Create:181–203,232–262,708–710. Không cần dịch vụ, demand Spa 0/0 vẫn cần ca mở và nhân sự APPROVED theo SpaCapacityCalculator.cs:60–73. |
| Nhiều pet, nhiều loại, Spa riêng hoặc cùng pet | Implemented | M2-06. Form:678–689,827–835 → E04/05 → Create:233–260,278–279,513–517,536–546. Chung kỳ, tính một suất mỗi pet có phòng, số pet Spa phân biệt theo slot. FE gán các dịch vụ đặt đầu vào cùng ca, API cho nhiều ca trong kỳ (:191–195). |
| Giữ chỗ và chốt giá | Implemented | D05/D07. E04/05 → Create:124–169,248–262,542–546, Rooms:25–49,59–66. PENDING giữ ngay, CONFIRMED và IN_PROGRESS giữ tiếp. Giá cam kết × SoDemChot, Check:361–374 không nhân size phòng. |
| Cọc, xác nhận | Implemented | M2-01/02/06. Form:319–320,845–849, Detail:7–22 → E42/E11. HotelDepositSetting.cs:13–30, Create:286–294,629–635. Khi bật cả hai cờ, 30% tổng ban đầu, hạn 30 phút. Manage:184–198 yêu cầu DA_DAP_UNG nếu có cọc. Không cọc vẫn giữ PENDING, không có TTL cọc. |
| Hết hạn và hoàn | Implemented | M2-11. Rooms:29–31 bỏ CHO_THU ngay tại hạn. DepositExpiryService.cs:43–45,78–82,142–161 hủy, HET_HAN, CHO_HOAN phần chưa dành hoàn. DepositService.cs:129,161–197,449–464 xử lý tiền muộn và E45. Tốc độ worker thực tế Unverified. |
| Dời lịch | Bug | E13, contract:357. Detail:449–471 → Manage:355–489. Khóa đơn, kiểm tra lịch mới nhưng sai tính nhất quán và khóa phòng H-001/002/008. |
| Nhận từng pet, cân, lông, ảnh | Partial | D16, E14/15/62. Detail:114–123,507–575 → Check:294–301,319–375,380–408,447–456. Chưa có invoice hiệu lực, lưu cân và size, sức khỏe, CHECK_IN, WAITING, đơn IN_PROGRESS. Xem H-006/009. |
| Giấy tiêm | Bug | D15, M2-08. E15 → Create:313–320 snapshot theo dịch vụ/combo, Hotel thuần không tự bắt buộc. Check:303–317,389–393,549–576 xác minh theo pet hoặc giấy tại quầy, thiếu kiểm tra ngày H-005. |
| Giao ca và đổi người | Partial | D11/Q07. Detail:70,88–97,488–524 → E14/16 → Check:49–55,182–203,419–431. Một người hiện tại, cập nhật thủ công, khóa lịch nhân viên, không có xác nhận giao nhận hai bên. H-007. |
| Chăm sóc và nhật ký | Implemented | UC24/25. Care:182–232,240–274,486–501 → E17/18/38. CareService.cs:340–357,522–545,556–559. Nhiều bản ghi qua ngày kể cả READY, theo người/ca hoặc Admin override. CareOperation.cs:363,392–400 sắp thời gian rồi ID, có tên tác giả. |
| Spa hoàn tất trước Hotel, phát sinh | Partial | E17/20/21/61. Detail:71,403–429, Care:145–166,347–354 → ExtraChargeService.cs:118,202–225 giữ Spa, CareService.cs:280–316,440–461. H-003/010. |
| Trả thường, sớm, trễ | Partial | E19/48, M2-03/04. Bill:76–79,141–150 → Move:160–177,372–388. PAID và READY để DONE, Admin nhận sớm cần pet khác thật sự còn ở. Không tự đổi kỳ. H-011. |
| Hủy đơn, no-show | Implemented | E09/12. Detail:217–251,287–295 → Manage:237–255,286–335, TrackingService.cs:150,215–230. Trước mọi check-in, khách hủy trước ≥2h, hủy thường sát ca cần Admin. NO_SHOW từ cuối ca nhận +30 phút, xác nhận không liên hệ. STAFF_REJECTED bị chặn khi CHO_THU. |
| Hủy pet và trả lại | Bug | E47/49, contract:372. Detail:72–84,320–336 → Move:231–270,327–342,425–441. Chưa nhận đánh dấu trả ngay, đã nhận phải trả riêng. H-004/015/013. |
| Giải phóng Hotel | Partial | E12/19/47–49. Rooms:25–49, CapacityTests.cs:13–39. DONE sớm vẫn giữ khi đơn IN_PROGRESS. CANCELLED chưa nhận bỏ ngay, đã nhận chưa trả giữ kỳ, đã trả đếm SoDemDaO. Đơn terminal ra khỏi truy vấn. Không dùng số này làm lịch sử công suất. |
| Invoice, payment và đóng đơn | Bug | E23/26/19/49. InvoiceService.cs:84–96,164–193,243–272,398–426, Settle:65–92. Có luồng backend cho toàn hủy, FE kẹt H-004. |
| Nghỉ nhận khách và trực | Partial | D17. AdminShiftsSlotsView.vue:79,400–412 → E56. CapacityAdminService.cs:421–426,621–648 bảo vệ biên có booking. Create:197–203, Manage:395–405 chặn ngày nhận/trả. WorkScheduleService.cs:174–176,314–321 cho CARE_UPDATE đăng ký nghỉ, bảo vệ assignment. Chưa bảo đảm đủ người từng ca giữa kỳ. |
| Quyền, replay, audit | Partial | permissions.js:18–22, router/index.js:59–66,98–100. Manage:27–28,46,87,530–533 yêu cầu BOOKING_APPROVE cho E10. CareTasksService.cs:30–38 giới hạn Staff theo người. Create:127–131,370–399 và CareOperation.cs:66–128,217–232 khóa/replay, audit lệnh Care, cùng key khác payload → 409. Không suy ra mọi thao tác đều có audit. |
| Quản lý lưu trú hợp nhất | Missing | E10/E38 lọc theo ngày vào, router/index.js:59–77,98–124,148–149 chia Booking, Care và cấu hình. Không có danh sách giao kỳ kèm công suất. H-014. |
| Thao tác thực tế desktop/mobile | Unverified | Không có DOM hay ảnh chụp phiên này. Các kết luận FE dựa trên điều kiện render, adapter và DTO. |

## 3. Lifecycle hiện tại

```text
Đơn E04/05 → PENDING ── E11 không cần cọc hoặc đủ ─→ CONFIRMED
              │                                      │
              ├ hết hạn cọc → CANCELLED              └ E15 pet đầu → IN_PROGRESS
              └ E09/12 trước check-in từ cả hai trạng thái → CANCELLED
E13 trước check-in giữ nguyên trạng thái đơn.
IN_PROGRESS ─┬ còn pet không hủy + PAID + tất cả đã giao/trả → COMPLETED
             └ toàn hủy + trả đủ + quyết toán và cọc/hoàn xong → CANCELLED

Pet NOT_ARRIVED → WAITING → START → IN_PROGRESS ⇄ PAUSED
                                         │ READY (ảnh/ngoại lệ, xong việc)
                                         ↓
                                       READY ─┬ E19 sau PAID → DONE
                                              └ E48 Admin + còn pet → DONE, NhanSom
E47 từ NOT_ARRIVED/WAITING/IN_PROGRESS/PAUSED/READY → CANCELLED
    chưa nhận → TraLaiAt ngay | đã nhận → E49 → TraLaiAt, vẫn CANCELLED
Invoice E23 khi các pet READY/DONE/CANCELLED và có khoản hợp lệ
        → UNPAID → E26 → PAID hoặc PAID ngay nếu cọc bao phủ
```

BookingState.cs:3–10 và PetCareState.cs:3–12 không có CHECKED_OUT riêng. READY thuộc pet, không kết thúc giữ chỗ. Check:294–298 cho nhận pet sau khi pet khác đã check-in. Settle:65–92 còn nhánh toàn hủy trước nhận. E19 ghi BanGiaoAt (Move:177–182), E49 ghi TraLaiAt (:441–445). Dùng mỗi TraLaiAt để đếm đang ở sẽ đếm nhầm DONE.

## 4. Findings ưu tiên theo thiệt hại

| ID · mức · loại | Phản ví dụ và evidence | Tác động và hướng xử lý tối thiểu |
|---|---|---|
| H-001 · Critical · Bug | E13 dời hai đơn khác nhau vào suất cuối. Manage:355–362 khóa key và từng đơn, :406–415 đọc tồn trước khóa slot :425–443, không khóa loại như Create:167–169 và Rooms:59–66. Hai transaction cùng thấy 1, kể cả khác ca. | Có đường bán trùng E13/E13 hoặc E13/E04. Không kết luận đã xảy ra. Dùng cùng thứ tự khóa slot, loại phòng rồi đọc lại dưới khóa, loại chính đơn cũ. Kiểm thử PostgreSQL song song. Nếu không đủ thời gian, chặn E13 cho Hotel cả server và UI sau khi TL duyệt. |
| H-002 · Critical · Bug | Đặt 1 đêm, dời thành 3 cùng ca. Create:546 ghi 1. Manage:465–482 đổi ngày cha, bỏ nguyên SoDemChot. Rooms:38–49 ưu tiên 1, Check:370 giữ 1, InvoiceService.cs:169 cũng đọc 1. | Có thể bán lại hai đêm cuối, sai số đêm tính tiền. Rút ngắn còn lệch snapshot và phụ thuộc cửa sổ lọc :28. Trước demo chỉ cho dời cùng số đêm khi đã xử lý H-001/008 hoặc khóa E13 Hotel. Chuyển chính sách thay đổi giá/cọc sang 02. |
| H-003 · Critical · Bug | Pet ở 3 đêm, E20 thêm Spa lẻ. ExtraChargeService.cs:214 đặt LaPhatSinh. BookingPet.cs:39–50, CareOperation.cs:371–390 và contract:251 thiếu field. Care:145,352 phụ thuộc svc.laPhatSinh. LiveCareComboAndExtras.spec.js:102–122 tự truyền true. | Nút COMPLETE biến mất, E17 READY bị chặn tại CareService.cs:282–288. Detail:56–63 còn cho hủy cả dòng gốc mà E21 từ chối (:465–466). Bổ sung cờ ở projection nội bộ và contract, test FE bằng JSON E38 thật. Không hủy dịch vụ đã làm để thoát kẹt. |
| H-004 · Critical · Bug | Hủy pet duy nhất sau 1 đêm có phí. Bill:101 đòi ít nhất một READY/DONE. Backend cho toàn CANCELLED có khoản thu (InvoiceService.cs:84–96,187–193,243), Move:430–438 yêu cầu PAID khi còn phí. | Quầy không tạo được invoice từ Detail:168, E49 không trả được, giữ phòng đến hết kỳ. Phiên 02 sửa điều kiện theo M2-05, kiểm thử cả nhánh 0 đồng. |
| H-005 · High · Bug | E15 chọn hồ sơ đúng pet đã hết hạn hôm qua. HoSoTiemChung.cs:14–15 có NgayTiem/HieuLucDen, Check:304–309 chỉ đối chiếu ID/pet, :389–392 vẫn ghi xác minh. | Sai M2-08. Kiểm tra ngày hiệu lực theo ngày VN thực nhận, từ chối hồ sơ tương lai/hết hạn, chốt nghĩa hạn null. Giữ lựa chọn xác minh giấy tay hợp lệ. |
| H-006 · High · Partial | Đơn ngày mai đã CONFIRMED. Detail:68,512–524 lấy ca hôm nay. Check:284–325,385 kiểm tra trạng thái và người, không so ngày thực với kỳ hoặc ngày nghỉ. Rooms:25–40 chỉ giữ từ ngày hẹn. | Nhận sớm có thể có pet ngoài reservation. Đối chiếu D17 với TL, mặc định đề xuất chặn nhận lệch ngày và hướng về dời lịch an toàn. Không chặn trả pet thực tế vì ngày nghỉ. |
| H-007 · High · Bug | READY tối qua vẫn ở tiệm. Check:188–199 cho đổi trước invoice, Detail:70 ẩn nút. Staff cũ hết ca bị CareService.cs:522–536 chặn, người mới không thấy E38. Có invoice hiệu lực thì E16 khóa cả backend. | Mất khả năng ghi log của Staff. Mở E16 cho READY chưa invoice trên UI, nêu rõ lý do khóa, dùng quy trình Admin có quyền khi đã khóa. Không nới quyền mặc định. |
| H-008 · High · Bug | E13 đơn có dịch vụ ở hai ca như Sprint2HotelComboFlowTests.cs:219–221. Manage:419–423,448–458 cộng mọi phút vào ca mới và trừ ở ca nhận cũ, :479–482 chỉ di chuyển dòng tại ca nhận. :385–411 còn tính pet đã hủy trước nhận. | Sai số phút, có thể trừ cả phần đơn khác hoặc để dịch vụ ngoài kỳ. Chặn dời nhiều ca đến khi tính delta theo từng slot, chỉ đếm pet còn giữ. |
| H-009 · High · Partial | Contract:358 yêu cầu APPROVED hiện tại. Check:323–325 bỏ qua thiếu ca khi người thao tác là Admin, E16 :198–199 không cho. E14 :49–55 chỉ liệt kê người đúng ca. | Gọi API trực tiếp có thể gán người không thao tác được. Phân biệt Admin override người ghi log với quyền gán người ngoài ca. TL xác nhận trước khi đồng nhất E15/E16. |
| H-010 · High · Partial | Spa lẻ đặt trước kết thúc ngày 1. CareService.cs:305–316 chỉ tự hoàn tất dòng gốc lúc READY, :556–559 không có đường quay lại. ExtraChargeService.cs:118 không thêm Spa sau READY. | READY sớm làm mất thao tác ngày 2. Giữ IN_PROGRESS, ghi log Spa, E61 cho thành phần combo, chỉ READY khi chuẩn bị đón. Nêu rõ giới hạn này trên UI. |
| H-011 · High · Partial | Quá ngày trả vẫn chưa đón hoặc CANCELLED chưa E49. Rooms:28,38–49 hết đếm ở biên trả, kể cả pet còn trong tiệm. D07/Q02 không tự gia hạn. | Có thể thiếu chỗ thực khi nhận lượt kế tiếp. Cảnh báo riêng vượt kỳ, giao quản lý kiểm tra trước nhận. Không tự tăng đêm, thay giá hay cộng trùng vào reservation. |
| H-012 · Low · Partial | Form:244–251 có nhãn hết phòng nhưng AvailabilityService.cs:138–155 trả lỗi không có danh sách đêm khi thiếu. SRS:257 muốn gợi ý. | Người dùng phải dò lại. Giữ lỗi rõ ràng, đề xuất bổ sung ngày và loại đầu tiên thiếu sau MVP. |
| H-013 · Medium · Partial | SRS:384 và contract:372 ghi chặn hủy sau nhận sớm. Move:240–253 chỉ chặn khi không còn pet khác tại tiệm. Với 3 pet, giao A rồi hủy B khi C còn ở vẫn qua guard này. Detail:303,73 còn tính NOT_ARRIVED là pet còn lại cho nút E48, Move:377–383 cần CheckInAt. | Chốt quy tắc ba pet, đồng nhất UI/API. Test cả trường hợp B chưa đến. Không coi test hai pet là đủ. |
| H-014 · High · Missing | E10 mặc định PENDING theo Manage:35–53, lọc ngày nhận. E38 cũng lọc ngày nhận nếu truyền ngày, chỉ pet active theo CareTasksService.cs:15,33–38. workspace.js:14,68–71 mặc định không lọc ngày Care. | Lọc hôm nay có thể bỏ sót pet từ hôm qua. CANCELLED chưa trả không có trên Care. Cần truy vấn giao kỳ và ngoại lệ đang giữ thực tế. Không kết luận Care luôn làm mất pet cũ. |
| H-015 · High · Bug | E47 sau đêm 2/3. Detail:323 và sprint2Adapter.js:362–367 mặc định 0. Move:263–270 và Settle:16,49 chỉ kiểm tra khoảng 0..SoDemChot. | Không đối chiếu chứng cứ như contract:372. Sai số đêm đã ở, tiền và điểm cắt sau E49. Đề xuất server đối chiếu CheckInAt theo ngày VN, chốt mốc tính khi hủy khác lúc trả với 02. |
| H-016 · Medium · Partial | E56 cho nghỉ giữa kỳ, Create:197–203,232–245 kiểm tra hai biên và ca có demand, không chứng minh có trực mọi ngày. WorkScheduleService.cs:314–321 lại có thể chặn bỏ cả ca tương lai ngoài kỳ khi pet chưa trả. | Scheduling cần rà ca trống và phạm vi bảo vệ trước demo. Hiển thị thiếu người độc lập với đóng nhận. |
| H-017 · Low · Partial | CareOperation.cs:392–400 trả TenTacGia, Care:262–275 hiện nội dung, giờ và ảnh. | Khó đọc lại bàn giao. Hiện tên tác giả, nhóm theo ngày VN. Không suy diễn ca lịch sử theo ca nhận. |

## 5. Mô phỏng và thiết kế kiểm thử

Fixture đề xuất, không tạo dữ liệu. D là ngày nhận VN. Loại A có 2 suất × 200.000đ/đêm, B có 1 × 300.000đ. Spa S 100.000đ, 30 phút, size hệ số 1. Ca sáng và chiều đã mở, đủ slot/phút, K1 và K2 có CARE_UPDATE + PHOTO_UPLOAD, APPROVED theo từng ca. Có lễ tân, Admin, thu ngân đủ grant riêng và bản sao bị thu hồi quyền. Đồng hồ giả lập +07, hồ sơ vaccine còn hạn/hết hạn, ảnh hợp lệ, hai phiên độc lập. Số tiền chỉ là oracle đầu vào cho 02.

| Ca | Dữ liệu và thao tác | Kết quả suy ra / điều phải xác minh |
|---|---|---|
| T01 | A thuần D→D+1, không cọc, E03→04→11→15→17→23→26→19 | A còn 1 đêm D, đêm D+1 còn 2. Spa không đổi. 200.000đ. PAID vẫn READY đến E19, sau đó COMPLETED. |
| T02 | A thuần D→D+3, ba log ngày khác nhau | Còn [1,1,1], D+3 còn 2. 600.000đ. E18 cả khi READY nếu đủ quyền. Lọc ngày vào D+1 không tìm thấy T02, H-014. |
| T03 | Hai pet A+A rồi thử thêm A. Lặp độc lập A+B | A+A còn 0, yêu cầu kế bị từ chối. A+B còn A=1, B=0. Thiếu một loại ở một đêm thì không lưu một phần. |
| T04 | Pet S và pet A riêng, 3 đêm, nhận cả hai, S READY ngày 1 | Một đơn, giữ một suất Spa/30 phút và A mỗi đêm. E48 Admin giao S khi A đang ở. A chưa đến thì E48 thất bại. Đơn IN_PROGRESS. |
| T05 | Một pet S+A, Spa xong D, đón D+3 | 700.000đ, cọc nếu bật 210.000đ. Dùng log đánh dấu xong Spa, giữ đang chăm sóc. Thử READY sớm rồi thêm Spa sẽ gặp H-010. |
| T06 | Đổi K1→K2 khi qua ca, log trước/sau, thu hồi quyền K1 | E16 có lý do. K1 không ghi tiếp, K2 thấy log cũ đúng tác giả. Lặp READY trước và sau invoice để bắt H-007. |
| T07 | D+1 nghỉ, A đang ở, K2 APPROVED | E64 đóng nhận nhưng vẫn trả ca active. E18 hợp lệ khi đúng người, E04 có biên ngày nghỉ bị chặn. Thử không có K2 để phát hiện khoảng trống H-016. |
| T08 | A+B, A READY về trước ngày trả, B còn ở | E48 → DONE + NhanSom, A vẫn bị giữ theo CapacityTests.cs:14 tới khi đơn kết thúc hoặc hết kỳ. Không xem là double reservation. Pet duy nhất không dùng E48. |
| T09 | Quá giờ cùng ngày, sau đó qua đêm kế tiếp chưa giao | Vẫn READY nếu chưa E19. Quy trình phí trước PAID hoặc E59 sau PAID thuộc 02. Ngày kế tiếp có nguy cơ H-011. |
| T10 | A+B, hủy A sau 1/3 đêm | E47 giữ A đến E49. Khi đủ điều kiện trả, còn đếm đêm đầu nếu đơn còn active. Nếu có phí và B chưa READY, E23 có thể phải đợi B, E49 bị khóa. Chốt quy trình giữ pet với 02. |
| T11 | Chỉ A, hủy sau 1 đêm, lặp với 0 đêm và có cọc dư | Có phí gặp H-004. Không phí, không UNPAID có thể E49. Toàn hủy chỉ terminal sau xử lý nghĩa vụ M2-05. Thử khai 0 thay 1 để bắt H-015. |
| T12 | Hai người cùng thấy B cuối ở E03, E04/E05 khác requestId và số liên hệ | Kỳ vọng một 201, một 409 CAPACITY_EXCEEDED nhờ khóa. Gửi lại cùng payload/key không thêm pet. Lặp E13/E13 và E13/E04 ở hai ca khác nhau để bắt H-001. Chưa chạy race. |
| T13 | Cọc tắt, bật đủ, thiếu, muộn và hoàn | Tắt không có yêu cầu. Bật A 1 đêm cần 60.000đ. 30.000đ chưa duyệt được. Đủ trước hạn mới E11. Đúng phút 30 chưa đủ thì nhả, tiền đến sau dành hoàn, E45 replay không trả hai lần. |
| T14 | Hủy đơn trước 2h, sát 2h, no-show tại cuối ca +29/+30 | Kiểm E09/12, Admin và lý do. +29 từ chối, +30 cần xác nhận không liên hệ. Sau E15 không hủy toàn đơn. Kiểm lại E03 và bộ đếm Spa một lần. |
| T15 | Dời 1→3, 3→1 và hai ca, sau đó check-in | Đối chiếu từng đêm E03, SoDemChot, ngày từng dịch vụ, tổng phút trước/sau, invoice. H-002/008. Khi bị từ chối phải giữ đơn cũ. |
| T16 | A thêm S giữa kỳ, reload Care từ E38 | Dùng chính JSON server, kiểm nút E21 và READY. Hiện gặp H-003. Thử E61 trên combo chưa xong và ảnh thiếu để xác nhận guard. |
| T17 | Nhận sớm một ngày, giấy hết hạn, người ngoài ca, sai pet | Kiểm riêng H-005/006/009, không gộp lỗi. So sánh Staff/Admin và xác minh giấy tay. |
| T18 | Ba pet đã nhận, E48 A, E47 B. Hai E48 cạnh tranh khi chỉ hai pet | Ghi quyết định TL cho trường hợp đầu. Trường hợp sau luôn còn một pet thực. Kiểm audit và replay theo actor. |

**Bằng chứng test có sẵn, chưa chạy.** Sprint2HotelComboFlowTests.cs:43,215,306,390 bao phủ luồng kết hợp, toàn hủy, Hotel thuần, hết hạn. CapacityTests.cs:13–65,117 và AdminCapacityConcurrencyTests.cs:91 bảo vệ đêm/khóa/ngày nghỉ. DepositExpiryConcurrencyTests.cs:13–118 và BookingManagementEndpointTests.cs:93,132,241,316,358 bảo vệ replay, cọc và hủy. CheckinEndpointTests.cs:346,951,1016,1065, AssignmentEndpointTests.cs:572–694, CareLogsEndpointTests.cs:279–342,474–516, CareActionsEndpointTests.cs:396,515–587, PetExceptionsEndpointTests.cs:424,552,712, HandoverEndpointTests.cs:422 kiểm các chốt riêng. LiveHotelComboBooking.spec.js:65,274 kiểm banner. Test API không chứng minh các nút FE khả dụng.

**Bổ sung trước GO.** xUnit WebApplicationFactory với PostgreSQL thật cho khóa T12/T15, fake clock cho biên cọc và đổi ngày, kiểm số bản ghi và audit sau retry. Vitest dùng response đã loại dữ liệu riêng từ contract cho T04,06,11,16. Diễn tập riêng trên môi trường được phép, kiểm upload và đọc lại ảnh sau reload, không dùng kết quả test giả làm bằng chứng browser.

## 6. Đề xuất Hotel Management MVP

**Nên có một màn tác nghiệp riêng dưới dạng tab trong Booking.** Lễ tân cần biết pet nào còn ở, ai sẽ đến, ai cần đón. KTV dùng Care theo phân công. Admin dùng cấu hình hiện có. E37 (contract:88,301) là tổng quan toàn tiệm, E34d là slot, E03 kiểm một yêu cầu cụ thể và trả lỗi khi thiếu. Cả ba không trực tiếp cho biết đêm nào đầy theo loại và pet nào đang ở quá hạn.

### Wireframe đề xuất

```text
Desktop · Booking / Lưu trú      [Hôm nay ▾] [Loại ▾] [Tìm mã / pet] [Tải lại]
Ngày D+2 · Nghỉ nhận khách, vẫn trực                 Cập nhật 09:10 VN
Đêm         D+2       D+3       D+4       Số suất đang giữ / tổng
A           1/2       0/2       0/2       Còn 1 tối nay
B           1/1       1/1       0/1       Hết tối nay
[Chờ nhận] [Đang ở] [Đến hạn hôm nay] [Quá hạn] [Hủy chờ trả]
Pet · đơn   Loại   Nhận → Trả   Đêm   Phụ trách   Trạng thái   Thao tác
Milo · #21  A      D → D+3       3    K2          Đang ở      [Chi tiết]
  Nhật ký   D+2 08:30 · K2 · Ăn sáng  [Mở Care] [Đổi KTV]
  [Đơn #21] [Hóa đơn] [Bàn giao nếu đủ điều kiện]

Mobile · Lưu trú [D+2 ▾] [Lọc]     [Tải lại]
A còn 1/2 · B hết   [Xem từng đêm]
[Đang ở ▾]    Milo · A · #21
D → D+3 · 3 đêm · K2
08:30 Ăn sáng                  [Chi tiết]
```

Ví dụ minh họa, không phải dữ liệu demo. Trên mobile dùng thẻ một cột, hành động phụ trong chi tiết, phím Tab và focus trở về dòng khi đóng, nhãn chữ đi cùng màu, lỗi tải khác danh sách rỗng. Không đặt nút mutation trực tiếp lên hàng khi thao tác yêu cầu lý do, ảnh hoặc xác nhận.

**User journey.** Lễ tân mở Chờ nhận → vào Detail theo maDon, E15 đúng maChiTietDon → KTV thấy pet trong E38, START và ghi log → cuối ca quầy E16, KTV sau đọc log rồi cập nhật → đến hạn kiểm việc và ảnh, READY → quầy vào Bill, E23/E26 → xác nhận đã nhận đúng pet E19 → tải lại. Nhánh hủy hiện danh sách riêng tới E49. Sau lỗi 403/409 tải lại trạng thái, không đổi trạng thái cục bộ thành công giả.

### A/B/C/D và API/data gaps

| Nhóm | Đề xuất và giới hạn |
|---|---|
| A · Frontend dùng API hiện tại | Tab quầy cho người có BOOKING_APPROVE. E10a gọi riêng PENDING/CONFIRMED/IN_PROGRESS, phân trang đủ, không ép tuNgay = hôm nay cho lưu trú cũ. Lọc pet có maLoaiPhong, join tên từ E02, fallback loại ngừng hoạt động. E10b mở chi tiết chứa invoice và nhatKy đã lọc (BookingProjection.cs:32–34,54–78). E38 trong Care để ghi log khi có quyền. Bổ sung điều hướng chọn đúng pet, hiển thị người ghi, đồng bộ nút READY/E16. Không tải toàn bộ lịch sử làm giải pháp lâu dài. |
| B · Backend/API cần cho bảng đầy đủ | Đề xuất **một GET mới** `/api/internal/hotel-stays?ngay=…&soNgay=3&trang=1&kichThuocTrang=20`, chưa có trong contract. Controller → service EF hiện có, BOOKING_APPROVE như E10, mặc định ngày VN, giới hạn đề xuất 1–7 ngày. Trả tổng theo nhóm trước phân trang, danh sách có thứ tự ổn định, công suất theo loại/đêm từ Rooms dùng một mốc now. Không gọi E03 giả từng phòng. Mở rộng E38 nội bộ cho H-003, giữ projection public nguyên trạng. |
| B · Dữ liệu tối thiểu | maDon, maChiTietDon, trackingCode, tên pet, mã/tên loại, trạng thái cha/pet, batDauDuKien, ketThucDuKien, soDemChot, checkInAt, banGiaoAt, traLaiAt, người phụ trách, thời điểm log mới nhất và trạng thái invoice. Công suất gồm ngày, loại, tổng, còn, cờ nhận mới và cảnh báo pet vượt kỳ. Không trả contact, hồ sơ tiêm, URL ảnh hay lịch sử log trong list. BookingPet.cs:5–36 và contract:248–251 thiếu các mốc cần cho E38. Chi tiết tải khi mở. |
| C · Schema amendment nếu thật sự cần | Mã phòng vật lý, lịch sử chuyển phòng, lịch phân công theo ca có xác nhận, ca trả D20. Không đưa vào MVP. Nếu chốt cần dữ liệu mới, theo Schema Amendment Protocol, nhánh schema/amend-* và TV2 + TV3 duyệt. |
| D · Deferred | Tự gia hạn, tự chuyển phòng, state machine lưu trú mới, housekeeping, tính lại giá, nhắc đón tự động, tối ưu phân ca và lịch sử sử dụng phòng. |

**Quy tắc đọc đề xuất, cần TL duyệt.** Chờ nhận gồm CONFIRMED + NOT_ARRIVED và pet chưa nhận của đơn IN_PROGRESS, PENDING tách thành số đang giữ chờ duyệt. Đang ở = đã check-in, chưa giao/trả, không DONE. Tách CANCELLED chưa trả ra hàng ngoại lệ, không đếm hai lần. Đến hạn và quá hạn là bộ lọc con của pet còn ở, không cộng các thẻ làm tổng. Tạm dùng ngày VN bằng ngày trả và sau ngày trả, không suy diễn giờ đón từ ca nhận. Hiển thị ngày dự kiến và mốc nhận thật riêng. Truy vấn lấy cả pet còn ở ngoài kỳ và ca đến/trả đúng ngày kể cả khi đêm trả không chiếm suất. Đêm dùng [nhận,trả), loại cả cọc hết hạn, giữ đúng hành vi DONE sớm theo test. Không suy ra số pet hiện diện bằng tổng trừ số còn.

**Quyền.** E10 yêu cầu BOOKING_APPROVE, khác capability BOOKING_READ của FE. Không cho người chỉ có CARE_UPDATE đọc danh sách toàn tiệm. E14–16 cần CHECKIN_PERFORM, E17/E61 CARE_UPDATE, E18 PHOTO_UPLOAD kèm kiểm tra người/ca, E20/E23 INVOICE_CREATE, E26 INVOICE_COLLECT, E19/E49 PET_HANDOVER. E47/E48 cần Admin kèm PET_CANCEL_LINE/EARLY_HANDOVER_APPROVE tương ứng. E33/E56 SYSTEM_CONFIG. Kiểm phía API sau mỗi lệnh. Không dùng UI để cấp thêm quyền.

### Acceptance criteria đề xuất

| AC | Có thể nghiệm thu khi |
|---|---|
| AC1 · T01–04 | A có hai pet ở liên tiếp qua biên ngày trả không trùng đêm. Một pet nhiều dịch vụ xuất hiện một lần theo maChiTietDon. Tách suất giữ và pet thật. Không hiện room number. |
| AC2 · T02/07/09/10 | Lọc hôm nay thấy cả pet từ hôm qua, READY quá ngày, CANCELLED chưa trả và pet sắp nhận. Nghỉ chỉ đóng nhận mới, log đúng quyền vẫn hoạt động. E49 làm mất hàng ngoại lệ sau reload. |
| AC3 · T06/17 | K1 và K2 chỉ thấy task được phép. Đổi người không đổi tác giả ảnh cũ. Thu hồi quyền trả 403. Không hiển thị nội dung nhạy cảm trong danh sách. Hồ sơ không hợp lệ không được ghi đã xác minh. |
| AC4 · T05/08/11/16 | Hoàn tất Spa thêm từ E38 thật, chặn READY thiếu việc/ảnh. PAID chưa bàn giao vẫn hiện ở tiệm. E48 không giao pet cuối. Toàn hủy có phí đi tới E49 và đóng đơn khi đủ điều kiện. |
| AC5 · T12–15/18 | Không vượt sức chứa dù hai phiên. E13 bị chặn an toàn hoặc giữ đúng từng đêm/phút. Retry cùng key chỉ một hiệu ứng, khác payload 409. Cọc hết hạn không hồi sinh. |
| AC6 · UI | Kiểm 360px và 1366px, dùng bàn phím, tên dài, rỗng, mất mạng, hết quyền, hai trang dữ liệu. Mở đúng đơn/pet, quay lại giữ lọc. Không hiển thị số tổng từ một trang hoặc số 0 khi tải lỗi. |

## 7. Phạm vi, phụ thuộc và quyết định

| Ưu tiên | Việc và ranh giới |
|---|---|
| Must | Bảo vệ E13 Hotel H-001/002/008. Xử lý H-003/004 nếu demo có phát sinh hoặc hủy sau nhận, nếu chưa xong loại khỏi demo và chặn đường vào có thể gây kẹt. Chốt và kiểm H-005/006/009/015. Tab xuyên ngày, cảnh báo quá hạn, E16 READY, log và link quầy. Diễn tập T01,02,04,06,07,12,13 trước GO. |
| Should | E38 dùng fixture đúng DTO, gap ba pet H-013, rà trực H-016, tác giả H-017, lọc nhiều ngày, lỗi theo đêm H-012. Nếu demo có ba pet hoặc E20 thì test tương ứng là Must. |
| Deferred | Nhóm C/D. Không mở rộng billing, không thêm trạng thái hoặc cài thư viện. |

- **Billing · phiên 02** nhận H-002/004/015, T10–13. E22a–c phí trước chốt, E59 sau PAID chỉ ghi miễn (AdminOperationsService.cs:281–353). E43–46 đối soát hoàn. Cần trả lời khi nào được giao pet hủy có phí trong lúc pet khác chưa READY. Không đề xuất đổi công thức tại đây.
- **Operations** chịu trách nhiệm giấy hợp lệ, ảnh đầu/cuối, quyền Admin, giao ca có người nhận, danh sách chưa trả và xử lý người đến trễ. Kiểm storage trước diễn tập theo QA:390–437.
- **Scheduling** sở hữu E56/E64, ca APPROVED xuyên nghỉ, khóa nhân viên và kiểm ca thiếu. Đừng dùng MoNhanKhach để vô hiệu Care. Giữ E13 theo cùng thứ tự khóa với create.

**Ước lượng đề xuất cho 4 người, 14 ngày còn lại.** Khoảng 3–5 ngày lịch cho MVP giới hạn, 12–16 ngày công gồm review, giả định không migration và dùng lại Detail/Care/Bill. Không bao gồm xử lý đầy đủ mọi finding. Ngày 1 chốt contract/fixture, cắt E13 rủi ro. Ngày 2–3 song song, ngày 4 ráp luồng thật, ngày 5 sửa và diễn tập. Nếu chỉ có 3 ngày, dùng A với tập demo nhỏ và đủ trang, bỏ số tổng chưa chứng minh được, ghi rõ chưa đạt AC công suất đầy đủ. Dành phần còn lại của 14 ngày cho tích hợp các phiên và hồi quy.

| Người đề xuất | Sở hữu độc lập | Công và điểm giao |
|---|---|---|
| TV1 / TL | Chốt quy tắc, contract, guard E13, review race | 3–4 ngày, giao JSON mẫu ngày 1 |
| TV2 | GET lưu trú, projection và kiểm công suất | 3–4 ngày, test DB trước ráp |
| TV3 | Care/Check-in, H-003/005/007 phía API, phối hợp 02 | 3–4 ngày, giao E38 và các ca âm |
| TV4 | Tab responsive, liên kết Detail/Care/Bill, Vitest | 3–4 ngày, khóa phạm vi sửa chung với 02 |

AI hỗ trợ theo phạm vi file đã chia. Một người duyệt contract và fixture chung trước khi sinh UI song song. Rủi ro chính là DTO giả, xung đột cùng component, cấu hình storage, thiếu ca đúng giờ demo và query tải cả log/ảnh. Nếu chưa đạt chốt an toàn, thu hẹp kịch bản công bố thay vì đánh dấu Pass.

### Bảng đề xuất để Tech Lead review

| Cần chốt | Khuyến nghị | Ảnh hưởng |
|---|---|---|
| Cho dời Hotel trước demo? | Tạm khóa E13 Hotel đến khi T12/T15 đạt | Chặn bán trùng, giảm phạm vi |
| Màn riêng hay dùng Booking? | Tab Lưu trú + một GET nội bộ, quầy BOOKING_APPROVE | 3–5 ngày, không đổi schema |
| Tính quá hạn theo ngày hay giờ? | Theo ngày VN, hiện cảnh báo thực tế, giữ capacity đúng D05 | Không giả định ca trả |
| Ai được nhận lệch ngày, gán ngoài ca, xác nhận giấy không hạn? | Chặn lệch ngày, yêu cầu ca APPROVED, hồ sơ không rõ hạn cần xác minh tay | Operations và Scheduling xác nhận |
| Nhận sớm rồi hủy pet thứ hai, đếm đêm hủy thế nào? | Tạm theo guard chặt của contract, đối chiếu đêm thực tế trước E47 | Chốt H-013/015 với 02 |
| Demo đến đâu? | Hotel thuần + Spa đặt sẵn + đổi ca + PAID → giao, chỉ mở E20/toàn hủy khi hết kẹt | GO sau diễn tập, hiện Unverified |
