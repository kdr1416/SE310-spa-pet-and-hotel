# Phản hồi EGM review — Sprint 3 spec (2026-12-11)

Nguồn: [consolidated_review_report.md](consolidated_review_report.md). Spec sau khi sửa: [v2](../../specs/2026-12-03-sprint3-enterprise-readiness-design.md).
Mỗi mục đã được đối chiếu với code/tài liệu trước khi sửa.

| ID | Kết luận | Đã làm |
|---|---|---|
| B1 | Đúng | Bỏ cơ chế đổi `dedupe_key`; dồn `SERVICES_CHANGED` bằng partial unique index `(don_dat_lich_id) WHERE loai='SERVICES_CHANGED' AND trang_thai='PENDING'` + `gui_luc_som_nhat = now()+10m`. Không gom index cho mọi `loai` như báo cáo gợi ý, vì sẽ chặn 2 lần đổi lịch liên tiếp. AC1.8. |
| B2 | Đúng, và còn **sâu hơn báo cáo** | Ngoài 2 lỗi chia 0, mẫu số `TranPhut` là sai: `TranPhut` là trần phút của cả slot (seed 240, dùng trong `SpaCapacityCalculator`), không phải sức chứa một người. Đổi sang `phutCa = GioKetThuc − GioBatDau`. Định nghĩa đủ đầu vào, `int` + làm tròn + clamp, tie-break, luật lý do. AC3.2, AC3.3, AC3.5. |
| B3 | Đúng | Mọi R* trong Wave 1 có AC kiểm chứng được (M1 có AC1.1–1.10, M2 có AC2.1–2.7, …). |
| M1 | Đúng | Link protocol mục 5.1, DDL đầy đủ kiểu/nullable/FK, sửa typo "bảng 34", ghi việc cập nhật `system-design.md` vào S3-00. |
| M2 | Đúng | Ghi rõ D21 thay M2-14; ánh xạ `emailDelivery` theo bản mới nhất (chặn ghi đè khi bản cũ về muộn, `DEAD` ⇒ `FAILED`); `TRACKING_RESEND` không gắn booking; reminder 15 phút; liệt kê phần api-contract phải sửa (mục 1, mục 7, số operation). |
| M3 | Đồng ý | E65/E66 + màn outbox dời Wave 3; Wave 1 dùng log `EmailOutboxDead` + `emailDelivery=FAILED` trên màn quầy (thêm vào Risks). |
| M4 | Đồng ý một phần | Báo cáo nói `CareOperation` ghi `Truoc = null` — đúng, audit `CARE_REASSIGN` chỉ lưu người mới. Bỏ `soLanChuyenNguoi` khỏi Wave 1; E69 gắn quyền KPI (sau đó gộp thành `REPORT_READ` theo D25), định nghĩa lỗi và từng chỉ số. |
| M5 | Đồng ý | Hệ số thành hằng số trong `AssignmentScoring`; bỏ seed hệ số. |
| M6 | Đúng | Mở rộng `formatters.js` thay vì tạo `labels.js`. |
| M7 | Đúng | Link email `?code=` không SĐT; rate limit E04/E50, bỏ E39 (Wave 3) khỏi Wave 1; E68 có `requestId`. |
| M8 | Đúng một phần | Thêm mục 0 Thuật ngữ (`MocCuoiCa`, `phutCa`, "màn live"…), sửa câu chủ quan, AC4.5 có điều kiện đo. **Không đồng ý** câu "fabricated quote": `scope-and-decisions.md` dòng 19 có đúng cụm "không phân hệ analytics riêng" — giữ, thêm link. |
| N1–N5 | Đã sửa | Đồng nhất `diemGoiY`; WARNING không bị chặn ở E04; heading `####`, link tài liệu; Lighthouse preset Desktop + 768px; khóa `CUSTOMER_RISK_THRESHOLD=2`; bỏ `LIMIT 20` và regex khỏi spec. |

## Delta review M7 + phân công (2026-12-11)

Nguồn: [delta_m7_review_report.md](delta_m7_review_report.md). Spec v3 đã sửa M7 và R3.6; plan đã sửa các mục Quy ước, Phụ thuộc, bảng Wave 1–3 và Phân công. Mỗi mục bên dưới đều đã được đối chiếu với code.

| ID | Kết luận | Đã làm |
|---|---|---|
| B1 | Đúng (lỗi của spec) | `WithdrawInvoiceAsync` chỉ thu hồi hóa đơn `UNPAID`. Đã sửa R7.1; fixture AC7.2 đổi thành "UNPAID → REVOKED + hóa đơn thay thế PAID", và thêm hóa đơn 0 đ PAID. |
| B2 | Đúng (lỗi của spec) | `GiaoDichThu.XacNhanAt` là NOT NULL. Đã bỏ điều kiện lọc trên cột này; fixture dùng `TienCoc` `CHO_THU` (chưa có dòng thu). |
| B3 | Đúng | E71 định nghĩa `tongQuan` / `chuoi[]` / `heatmap` và nêu rõ chỉ số nào có `soSanhKyTruoc`. Bỏ `nhom` khỏi E72. |
| B4 | Đúng | R7.0: kỳ có `kyTuNgay`/`kyDenNgay` cắt theo khoảng; số đếm điền `0`, tỷ lệ là `null`; kỳ trước so theo tháng dương lịch khi `nhom=thang`; chỉ số ảnh chụp không có so sánh. AC7.3. |
| B5 | Đúng | E72 dùng chung phạm vi với E70 (hóa đơn PAID theo `paid_at`), nên `topKhach.tongTien` khớp `doanhThu`. AC7.6. |
| B6 | Đúng | Chia quyền sở hữu: R1 làm `canhBao`; U1 làm các field R5.4 còn lại + badge trên thẻ Care; U3 chỉ làm badge ở booking/lookup. R1 merge trước backend của U1. |
| B7 | Đúng | Thêm cạnh `A2 → U2`; U2 dùng fixture cho tới mốc A2 merge. |
| M1 | Đúng | Lỗi khoảng ngày trả `INVALID_DATE_RANGE`; tham số sai trả `VALIDATION_FAILED` (như E27). |
| M2 | Đúng | E47 để `LoaiHuy = null` (`BillingSettlementHelper`) ⇒ thêm mục `KHAC`, kèm ràng buộc tổng = `CANCELLED`. |
| M3 | Đúng | `soPet` tách 3 nhóm loại trừ nhau theo `loai_phong_id` và dịch vụ chưa `HUY`, cộng nhóm `khac`. |
| M4 | Đúng | `topDichVu` loại dòng `HUY`, gom cả dịch vụ lẻ và combo (`loai`), có thứ tự khi hòa. |
| M5 | Đúng | Bổ sung assertion vào AC3.6 và AC7.1–AC7.8 cho từng trường/quy tắc được liệt kê. |
| M6 | Đúng | Công thức `soNgay`, cho phép ngày tương lai, thiếu tham số ⇒ 400; định nghĩa `topKhach`; ghi rõ `giao_dich_thu` không có cột trạng thái. |
| M7 | Đúng | Wave 2 có cột file + ước lượng; Wave 3 thành bảng có phụ thuộc và người nhận. |
| M8 | Đúng | Vẽ lại Mermaid: thêm C1–C4 và B4/B5, bỏ `B2 → B3`. |
| M9 | Đúng | Ma trận review mới (Wave 1: TV1 5, TV2 4, TV3 3, TV4 1 PR); mọi việc Wave 3 đều có người nhận. |
| M10 | Đúng | S3-00 tạo khung api-contract; dùng extension method cho `Program.cs`; liệt kê các PR chạm `router/index.js`. |
| Nit 1–5 | Đã sửa | Chống CSV injection + quote; che SĐT ngắn; nhãn "ngày tạo" / "ngày hẹn"; E69 nằm trong `ReportsController` từ Wave 1; thu hẹp phạm vi U0; ước lượng theo đội 4 người. |

Ghi thêm: chuyển helper `ReportPeriod` sang S3-A2 (vì E69 cần trước), nên S3-A2 tăng từ 1 lên 1,5 ngày.

Tech Lead đã chốt: TV1 = Tuấn. 2 người approve nhánh `schema/amend-*` là TV2 + TV3 (ma trận review).

## Delta review #2 — R7.0 + phân công (2026-12-11)

Nguồn: [delta2_r70_plan_review_report.md](delta2_r70_plan_review_report.md). Spec lên v4 (viết lại R7.0); plan sửa Quy ước, bảng Wave, Phân công. Các điểm về code đã được kiểm tra: `WorkScheduleService.cs:233`, `BookingManagementService.cs:39` (90 ngày), `DbInitializer` chặn Production, `CareOperation.HcmDate`, `MaskReference`, `utils/permissions.js`, route `/admin/dashboard` "Thống kê", form "Đổi KTV" trong `LiveSpaBookingDetail.vue`.

| ID | Kết luận | Đã làm |
|---|---|---|
| M1 | Đúng | CSV theo kiểu cột trong `utils/csv.js`: số âm không prefix, thêm tab/CR, nhân đôi `"`, `null` ⇒ rỗng, CRLF. AC7.7 có đủ ca. |
| M2 | Đúng | Thứ tự 401 → 403 → `VALIDATION_FAILED` → `INVALID_DATE_RANGE`; `errors[].field`; E72 bỏ qua `nhom`. AC7.1. |
| M3 | Đúng | `soSanhKyTruoc` chỉ ở `tongQuan` của E70/E71 (liệt kê chỉ số), chỉ scalar (`bookingMoi.tong`), `phanTramThayDoi` là tỷ lệ 4 chữ số, thêm `kyTruocTuNgay/DenNgay`. |
| M4 | Đúng | Định nghĩa "trọn N tháng"; nhánh `soNgay` ngày cho `ngay`/`tuan`; chọn `kyChuaKetThuc: true` (giữ số so sánh, UI ghi nhãn) thay vì trả `null`; kỳ trước không bị giới hạn; AC7.9 gồm kỳ trước. |
| M5 | Đúng | Chọn ràng buộc `tuNgay ≥ 2000-01-01` ⇒ `INVALID_DATE_RANGE` (đơn giản hơn nhánh `null`). AC7.1. |
| M6 | Đúng | Mốc ngày theo từng chỉ số; mục "Ngoại lệ không chia kỳ"; `[]` cho danh sách; heatmap đủ ô; thứ tự và số kỳ của `chuoi[]`. |
| M7 | Đúng | Helper `PhoneMask` phía server, chuẩn hóa chữ số và `84`, < 9 chữ số ⇒ `****`; chỉ áp cho báo cáo; ghi api-contract mục 4. AC7.6 có 5–8 chữ số, `+84`, `null`, không `@`. |
| M8 | Đúng một phần | **Giữ 92 ngày** nhưng ghi là ngoại lệ có chủ đích: preset "quý này" dài tới 92 ngày, hạ xuống 90 sẽ làm preset lỗi. Parse `string?` + `TryParseExact`. R3.6 sửa thành "92 hoặc 366 tùy `nhom`". |
| M9 | Đúng | Dùng lại `CareOperation.HcmDate`; chuyển múi giờ trong bộ nhớ sau khi lọc thô UTC ±1 ngày. |
| M10 | Đúng | Tiêu chí xong cho khung api-contract của S3-00; quyền mới chèn bằng SQL idempotent trong migration cho Production; kiểm quyền trong service; cập nhật `SeedDataTests`. |
| M11 | Đúng | Bổ sung AC7.1, AC7.3; thêm AC7.10 (không migration/bảng báo cáo ở Wave 2/3). |
| Nit 1–4 | Đã sửa | Chuyển ghi chú `STAFF_KPI_READ` lên dòng lịch sử sửa; ngày tương lai ⇒ 0; ghi `chart.js` là dependency mới; capability `REPORT_VIEW`, giữ "Thống kê" (E37) và thêm "Báo cáo" ngay dưới. |
| P1 | Đúng | Mốc mới: ngày 1 (muộn nhất giữa ngày 2) / 1–2 / 2–3 / 3 / 3,5–4; U1/U2 bắt đầu từ nhánh U0. |
| P2 | Đúng | Ghi hai chuỗi ≈ 5 ngày (TV3 và TV4), ước 6–7 ngày kể cả review, phần còn lại tới cuối tuần 2 là đệm. |
| P3 | Đúng | Thêm hàng Wave 3, W1/W2 (TV3 duyệt), "TV4 backend → TV2". Đếm lại số PR. |
| P4 | Đồng ý một phần | Giữ TV1 duyệt UI của TV4 (TV1 code ít nhất; TV3 đang ở chuỗi dài nhất), thêm SLA ≤ 4 giờ và TV2 merge thay khi TV1 vắng. |
| P5 | Đúng | `AssigneeSelect` gắn vào form check-in và "Đổi KTV" của `LiveSpaBookingDetail.vue`, không chạm `LiveSpaCareTasks.vue`; liệt kê file service thật. |
| P6 | Đúng | Link tới sheet phân công. |
| P7 | Đúng | R2 thêm 2 dòng (`UseRateLimiter`); cờ `RateLimiting:Enabled`; tên file extension; B1/B2/B4/B5 đăng ký trong `AddReporting`. |
| Nit 1–7 (plan) | Đã sửa | Báo cáo = 4 + 0,5 verify; cột tải Wave 3; bàn giao tab Vận hành của B3 cho TV4; file đầy đủ cho B2/C3; router + `AppLayout.vue` có cả Wave 3; Mermaid thêm `R2 ⇢ N2` và ghi chú W1/W2; tổng số operation cập nhật bằng commit riêng sau merge. |

## S3-N1 — Tách trách nhiệm AC1.10 (11/12/2026)

Đã được người dùng duyệt: N1 kiểm chứng enqueue chỉ ghi outbox trong transaction nghiệp vụ và không gọi SMTP. N2 chịu trách nhiệm test HTTP E04 trả 201 với emailDelivery=QUEUED khi SMTP lỗi, đồng thời Fake SMTP đếm 0 lần trong request. Chỉ đánh dấu AC1.10 hoàn tất sau N2; N1 không đổi event wiring, DTO HTTP hay đoạn M2-14 của api-contract. Nhánh N1 và PR lấy feat/sprint3-enterprise-readiness làm base theo quyết định đã duyệt.
