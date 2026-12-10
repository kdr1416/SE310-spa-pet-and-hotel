# Sprint 3 Delta Review Report (D25, M7, R3.6, S3-B1..B5 & Phân công)

**Phạm vi review (Delta):**
1. `docs/requirements/scope-and-decisions.md` — D25 (mục 8, dòng 182) & đối chiếu mục 1 (dòng 69)
2. `docs/superpowers/specs/2026-12-03-sprint3-enterprise-readiness-design.md` — R3.6/AC3.6, M7 (`R7.0`–`R7.5`, `AC7.1`–`AC7.9`), §2, §5, §6, §7, §9
3. `docs/superpowers/plans/2026-12-03-sprint3-enterprise-readiness-plan.md` — `S3-B1`..`S3-B5` & `## Phân công 4 thành viên`

**Ngày:** 2026-12-11 · **Chế độ:** Read-only audit (không sửa file nguồn)

---

## 1. Tóm tắt kết quả theo 4 câu hỏi trọng tâm

1. **Khớp entity thật (`HoaDon`, `CtHoaDon.LoaiKhoan`, `GiaoDichThu`, `HoanCoc`, `KhungGioDatLich`, `DonDatLich.LoaiHuy`, `CreatedAt`), tránh trùng/sót tiền & múi giờ VN:**
   - **Không tính trùng tiền** giữa `doanhThu` và `thucThu` (`HoaDon.TongTien` là tổng trước trừ cọc; hóa đơn 0đ không tạo `GiaoDichThu`; `CheckoutInvoiceAsync` chỉ tạo `GiaoDichThu` cho `ConPhaiTra`). Xử lý múi giờ `Asia/Ho_Chi_Minh` trên `timestamptz`/`DateOnly` là đúng.
   - **2 Blocker thực thể không thể xảy ra:** (a) `InvoiceService.WithdrawInvoiceAsync` chỉ cho `REVOKED` hóa đơn `UNPAID` (không bao giờ có `PAID -> REVOKED`); (b) `GiaoDichThu.XacNhanAt` là `NOT NULL` (`DateTimeOffset`), không thể tồn tại `GiaoDichThu` chưa xác nhận.
   - **Thiếu điều kiện lọc ở E71/E72:** `huyTheoLoai` bỏ sót `LoaiHuy == null` (khi hủy hết pet qua E47); `soPet` (`Spa/Hotel/Combo`) chưa có predicate loại trừ lẫn nhau; `E72` (`khachMoi`/`topDichVu`) thiếu cột ngày "trong kỳ", thiếu lọc `dich_vu_trong_don.trang_thai != 'HUY'` và quy tắc `ComboId`.
2. **Mỗi `R7.*` có `AC*` kiểm chứng được không, mẫu số 0, kỳ trống, giới hạn ngày:**
   - **Chưa đủ.** `E71` và `E72` chưa định nghĩa schema `tongQuan` vs `chuoi[]` vs `soSanhKyTruoc`; `nhom=tuan`/`thang` thiếu quy tắc cắt biên và xung đột giữa "kỳ trống trả 0" với "mẫu số 0 trả `null`"; nhiều trường/quy tắc ở `R3.6` và `R7.0`–`R7.5` chưa có `AC*`.
3. **Mâu thuẫn với `scope-and-decisions.md` mục 1 hoặc `api-contract.md`:**
   - **Không mâu thuẫn với mục 1 / D25:** M7 giữ đúng "aggregate nhẹ" (truy vấn trực tiếp, không bảng analytics/ETL/materialized view), `REPORT_READ` đồng nhất, `E37` giữ nguyên.
   - **Lệch mã lỗi với `api-contract.md`:** R3.6 và R7.0 dùng `400 VALIDATION_FAILED` cho khoảng ngày sai, trong khi `api-contract.md` (§1 L16, §5 E27 L247) và `BookingManagementService` dùng `400 INVALID_DATE_RANGE`.
4. **Phân công 4 thành viên & `S3-B1`..`B5`:**
   - **2 Blocker xung đột/phụ thuộc:** `S3-R1` (TV2), `S3-U1` (TV4), `S3-U3` (TV3) cùng chạm `BookingPet.cs`/`CareTasksService`/`CarePetCard.vue`; thiếu cạnh phụ thuộc `A2 --> U2` (`soPetDuocGan` ở E27).
   - **4 Major về file list, phụ thuộc Wave 2/3 và tải review:** TV3 phải review 8/12 PR Wave 1; `S3-B1`..`B5` thiếu danh sách file cụ thể; `S3-C1`..`C4` thiếu trong đồ thị Mermaid.

---

## 2. Báo cáo chi tiết theo mức độ

### 🔴 Blocker

#### B1. `HoaDon` `PAID -> REVOKED` là bất khả thi trong `InvoiceService` & trái D08/Q06
- **Vị trí:** Spec R7.1 (L279), AC7.2 (L335); đối chiếu `InvoiceService.WithdrawInvoiceAsync` (L495), `scope-and-decisions.md` (D08 L34, Q06 L82).
- **Vấn đề:** Spec ghi *"Hóa đơn `REVOKED` không tính, kể cả khi đã từng PAID"* và AC7.2 yêu cầu fixture *"1 hóa đơn PAID rồi REVOKED, cùng hóa đơn thay thế PAID"*. Thực tế `WithdrawInvoiceAsync` chặn mọi hóa đơn khác `UNPAID` (`INVALID_TRANSITION`), và D08/Q06 khóa hóa đơn `PAID` là bất biến.
- **Đề xuất sửa:** Sửa R7.1 L279 thành *"Hóa đơn `REVOKED` không tính (chỉ `UNPAID` mới bị thu hồi; hóa đơn thay thế `PAID` sẽ được tính)"*; sửa AC7.2 L335 thành *"1 hóa đơn `UNPAID` rồi `REVOKED`, cùng hóa đơn thay thế `PAID`"*.

#### B2. `GiaoDichThu.XacNhanAt` là `NOT NULL` — không tồn tại `GiaoDichThu` chưa xác nhận
- **Vị trí:** Spec R7.1 (L281), AC7.2 (L337); đối chiếu `GiaoDichThu.cs` (L19), `GiaoDichThuConfiguration.cs` (L31).
- **Vấn đề:** R7.1 lọc `xac_nhan_at không null` và AC7.2 yêu cầu fixture *"1 giao dịch cọc đã xác nhận và 1 chưa xác nhận"*. Trong schema thật, `xac_nhan_at` là `NOT NULL`; cọc chưa thu là bản ghi `TienCoc` trạng thái `CHO_THU` và chưa có dòng `giao_dich_thu`.
- **Đề xuất sửa:** Bỏ điều kiện `xac_nhan_at không null` ở R7.1 L281 (mọi dòng `giao_dich_thu` đều đã xác nhận); sửa AC7.2 L337 thành *"1 yêu cầu cọc đã thu (có `giao_dich_thu`) và 1 yêu cầu cọc `CHO_THU` chưa thu (chưa có `giao_dich_thu`)"*.

#### B3. Thiếu schema response (`tongQuan` vs `chuoi[]`) và hành vi `nhom` cho `E71` & `E72`
- **Vị trí:** Spec M7 R7.2 (L289–L302), R7.4 (L310–L319), R7.5 (L323).
- **Vấn đề:** E70 định nghĩa rõ `tongQuan` + `chuoi[]` + `soSanhKyTruoc`. Ngược lại, E71 liệt kê 8 chỉ số (kể cả ma trận `heatmap`) nhưng không nói field nào nằm ở `tongQuan`, field nào theo `chuoi[]`, và có `soSanhKyTruoc` hay không. E72 nhận `&nhom` trên URL nhưng cả 4 chỉ số đều là tổng hợp kỳ/ảnh chụp, không có `chuoi[]`.
- **Đề xuất sửa:** Định nghĩa rõ cấu trúc `tongQuan` / `chuoi[]` / `soSanhKyTruoc` cho E71, và bỏ `&nhom` khỏi E72 (hoặc định nghĩa `chuoi[]` nếu giữ).

#### B4. Chưa định nghĩa cắt biên `nhom=tuan`/`thang`, xung đột `0`-fill vs `null`, và `soSanhKyTruoc`
- **Vị trí:** Spec R7.0 (L260–L264), R7.1 (L283, L286).
- **Vấn đề:**
  1. Tuần/tháng bị cắt giữa chừng (vd `tuNgay` thứ Tư) chưa rõ key bucket và quy tắc chỉ cộng trong `[tuNgay, denNgay]`.
  2. R7.0 L264 ghi *"Kỳ không có dữ liệu vẫn trả điểm giá trị `0`"* mâu thuẫn với quy tắc trả `null` khi mẫu số bằng 0 (`giaTriTrungBinh`, `tyLeNoShow`, `tyLeHuy`, `lapDaySlot`).
  3. `soSanhKyTruoc` tính *"cùng độ dài"* ngày sẽ lệch với `nhom=thang` (31 ngày tháng 3 so với 29/01–28/02 thay vì tháng 2), và `tongQuan.congNo` ("không theo khoảng ngày") không có kỳ trước.
- **Đề xuất sửa:** Quy định key bucket (`kyTuNgay`/`kyDenNgay` cắt theo `[tuNgay, denNgay]`); làm rõ điền `0` chỉ áp dụng cho số đếm/tổng tiền, còn tỷ lệ/trung bình mẫu số 0 vẫn là `null`; loại `congNo` khỏi `soSanhKyTruoc` và trả `null` khi kỳ trước bằng 0/`null`.

#### B5. `E72` thiếu cột ngày "trong kỳ" và lệch phạm vi doanh thu với `R7.1`
- **Vị trí:** Spec R7.4 (L315–L317) vs R7.1 (L279–L280).
- **Vấn đề:** `khachMoi`/`khachQuayLai` và `topDichVu` lọc booking `COMPLETED` "trong kỳ" nhưng không ghi lọc theo `khung_gio.ngay`, `hoan_tat_at` hay `hoa_don.paid_at`. Ngoài ra `topDichVu` tính trên booking `COMPLETED` sẽ không khớp tổng `doanhThuTheoLoai.spa` của R7.1 (tính theo hóa đơn `PAID`).
- **Đề xuất sửa:** Chỉ định rõ cột ngày lọc cho `E72` (khuyến nghị `khung_gio.ngay` hoặc `paid_at`), đồng thời thống nhất phạm vi doanh thu `topDichVu` với R7.1 hoặc ghi chú rõ độ lệch trên tooltip.

#### B6. Xung đột sửa file song song trên Care (`S3-R1` vs `S3-U1` vs `S3-U3`)
- **Vị trí:** Plan L48, L53, L55; Spec R2.4 (L148), R5.2 (L224), R5.4 (L226).
- **Vấn đề:** Trong Wave 1, `S3-R1` (TV2) sửa `CareTasksService`/`BookingPet` để thêm `canhBao`; `S3-U1` (TV4) sửa cùng `BookingPet.cs`/`CareTasksService` (R5.4) và dựng `CarePetCard.vue` có nhãn cảnh báo (R5.2); trong khi `S3-U3` (TV3) cũng nhận *"Badge cảnh báo ở booking/lookup/care"*.
- **Đề xuất sửa:** Giao `S3-R1` (TV2) sở hữu field `canhBao` trên `BookingPet.cs`/`CareTasksService` (merge sớm); `S3-U1` (TV4) sở hữu các field R5.4 + render badge trên `CarePetCard.vue`; `S3-U3` (TV3) chỉ gắn badge ở booking/lookup.

#### B7. Thiếu phụ thuộc `A2 --> U2` trong đồ thị Mermaid và mốc đồng bộ
- **Vị trí:** Plan L18–L36, L51, L54, L105–L109; Spec R4.1 (L206), R4.3 (L208).
- **Vấn đề:** `S3-U2` (TV4) hiển thị `soPetDuocGan` trên ô ca (R4.1), nhưng field này do `S3-A2` (TV3) thêm vào E27 (`WorkScheduleService`). Đồ thị Mermaid chỉ nối `U0 --> U2` mà thiếu `A2 --> U2`.
- **Đề xuất sửa:** Thêm `A2 --> U2` vào Mermaid và thêm mốc merge `S3-A2` trước khi TV4 ghép `soPetDuocGan` ở `S3-U2`.

---

### 🟡 Major

#### M1. Mã lỗi khoảng ngày `VALIDATION_FAILED` lệch `api-contract.md` (`INVALID_DATE_RANGE`)
- **Vị trí:** Spec R3.6 (L187), R7.0 (L262) vs `api-contract.md` (§1 L16, §5 E27 L247), `BookingManagementService.cs` (L38–40).
- **Vấn đề:** Codebase và contract hiện tại dùng `400 INVALID_DATE_RANGE` cho `tuNgay > denNgay` hoặc vượt ngưỡng ngày.
- **Đề xuất sửa:** Đổi sang `400 INVALID_DATE_RANGE` cho lỗi đảo/quá khoảng ngày (giữ `VALIDATION_FAILED` cho `nhom` sai hoặc thiếu tham số).

#### M2. `E71` `huyTheoLoai` bỏ sót `CANCELLED` có `LoaiHuy == null` (E47 hủy hết pet)
- **Vị trí:** Spec R7.2 (L296) vs `DonDatLich.cs` (L30), `BillingSettlementHelper.cs` (L92–95).
- **Vấn đề:** Khi mọi pet trong đơn `IN_PROGRESS` bị hủy qua E47, `BillingSettlementHelper` chuyển đơn sang `CANCELLED` và để `LoaiHuy = null`. Nếu không gom nhóm riêng hoặc loại trừ rõ, `Σ huyTheoLoai` sẽ khác `theoTrangThai.CANCELLED`.
- **Đề xuất sửa:** Quy định rõ `loai_huy IS NULL` được gom vào mục riêng (vd `HUY_PET` / `KHAC`) trong `huyTheoLoai`.

#### M3. `E71` `soPet` (Spa/Hotel/Combo) chưa có predicate phân loại rõ ràng
- **Vị trí:** Spec R7.2 (L301) vs `ChiTietDon.cs` (L37, L60), `DichVuTrongDon.cs` (L18, L27–28).
- **Vấn đề:** `ChiTietDon` không có cột enum `Spa/Hotel/Combo`, mà một pet có thể vừa có `LoaiPhongId != null` vừa có `DichVuTrongDon` (gồm `DichVuId` hoặc `ComboId`, có thể bị `HUY`).
- **Đề xuất sửa:** Chốt điều kiện loại trừ lẫn nhau trên `ChiTietDon != CANCELLED` và `DichVuTrongDon != HUY` (vd `hasHotel = LoaiPhongId != null`, `hasSpa = có dịch vụ chưa HUY` → `Combo = hasHotel && hasSpa`, `Hotel = hasHotel && !hasSpa`, `Spa = !hasHotel && hasSpa`).

#### M4. `E72` `topDichVu` thiếu điều kiện `TrangThai != HUY` và quy tắc `ComboId`
- **Vị trí:** Spec R7.4 (L316) vs `DichVuTrongDon.cs` (L18, L27–28).
- **Vấn đề:** Đơn `COMPLETED` vẫn có thể có dòng `DichVuTrongDon` trạng thái `HUY` (E21), và dòng `DichVuTrongDon` có thể gắn `ComboId` thay vì `DichVuId`.
- **Đề xuất sửa:** Thêm điều kiện `dich_vu_trong_don.trang_thai != 'HUY'` và nêu rõ `topDichVu` chỉ đếm dịch vụ lẻ (`DichVuId != null`) hay gồm cả combo.

#### M5. `R3.6` và `R7.*` còn nhiều yêu cầu/trường chưa có `AC*` kiểm chứng được
- **Vị trí:** Spec R3.6/AC3.6 (L187–L201), M7 (L258–L348).
- **Vấn đề:** Thiếu AC cho:
  - `R3.6`: `tuNgay > denNgay` (400), `soCaApproved`, mẫu số 0 (`petTrenCa == null`, `tyLeDungHan == null`), chỉ lọc nhân viên active, múi giờ VN của `ReadyAt`.
  - `R7.0`: `nhom` không hợp lệ (400), `nhom=thang`, ẩn email.
  - `R7.1`: `soSanhKyTruoc` (kể cả `null` khi kỳ trước 0), `soHoaDon`, `giaTriTrungBinh` (`null` khi 0), tách `thuCoc`/`thuHoaDon`.
  - `R7.2`: `bookingMoi` (`created_at`, `public`/`quay`), `theoTrangThai`, `soPet`, tỷ lệ phút `lapDaySlot`.
  - `R7.3`: `diemDanhGiaTb` (`null` khi chưa có E35/E36), danh sách field trong `chuoi[]`.
  - `R7.4`: `topDichVu`, `ruiRo`, `topKhach` (thứ tự, `soLuot`, `tongTien`).
  - `R7.5`: thay `IS_MOCK_ENABLED` trong `AdminFinanceView` bằng link sang tab Doanh thu, tab Vận hành/KPI/Khách hàng, tooltip giải thích chỉ số.
- **Đề xuất sửa:** Bổ sung assertion tương ứng vào `AC3.6` và `AC7.1`–`AC7.8`.

#### M6. Mơ hồ công thức giới hạn ngày, ngày tương lai, `soPet`/`topKhach`, và trạng thái `giao_dich_thu`
- **Vị trí:** Spec R3.6 (L187), R7.0 (L260–262), R7.1 (L281), R7.4 (L317).
- **Đề xuất sửa:**
  - Chốt công thức `denNgay.DayNumber - tuNgay.DayNumber + 1 <= 92` (và `366`), cho phép ngày tương lai (cần cho `lapDaySlot` E71), và trả 400 nếu thiếu `tuNgay`/`denNgay`.
  - Chốt `topKhach` group theo `khach_hang_id` (khác null), lấy tên/SĐT từ `khach_hang`, `soLuot` = số hóa đơn `PAID` (hoặc số booking distinct).
  - Xác nhận `giao_dich_thu` không có cột trạng thái hủy/từ chối (hiện entity thật không có cột trạng thái, mọi dòng đều là đã thu).

#### M7. Thiếu file manifest và chi tiết triển khai cho `S3-B1`..`S3-B5`
- **Vị trí:** Plan Wave 2 (L60–L73) & Wave 3 (L77).
- **Vấn đề:** Bảng Wave 2 không có cột `File/khu vực chính` (thiếu đường dẫn `Services/Reporting/*`, `ReportsController.cs`, `Program.cs`, `router/index.js`, `AdminReportsView.vue`, `AdminFinanceView.vue`). `S3-B4`/`S3-B5` gộp chung một dòng ở Wave 3, thiếu ước lượng ngày, phụ thuộc (`S3-B4` cần `S3-A2`, `S3-B1`, `S3-B3`; `S3-B5` cần `S3-B1`, `S3-B3`, `S3-R1`).
- **Đề xuất sửa:** Thêm cột `File/khu vực chính` và ước lượng cho Wave 2 (`C1..C4`, `B1..B3`), tách bảng Wave 3 cho `S3-B4`, `S3-B5`.

#### M8. Lệch phụ thuộc Wave 2 (`B2 --> B3` vs song song, thiếu `C1..C4` trong Mermaid)
- **Vị trí:** Plan L18–L36, L64–L67, L73.
- **Vấn đề:** Mermaid vẽ `B2 --> B3`, nhưng dòng 73 ghi `S3-B3` làm song song sau khi chốt DTO E70. Các task `S3-C1`..`C4` thiếu khỏi Mermaid (`C3` Overview tái dùng query KPI từ `A2`; `C4` phụ thuộc `C1`, `C2`, `U0`).
- **Đề xuất sửa:** Đồng bộ Mermaid với dòng 73 và bổ sung `C1..C4` + cạnh `A2 --> C3`, `C1/C2 --> C4`.

#### M9. Nghẽn cổ chai review trên TV3 & task Wave 3 chưa có người nhận
- **Vị trí:** Plan L77, L83–L103.
- **Vấn đề:** Theo quy tắc `TV2 ↔ TV3` (backend) và `TV3 ↔ TV4` (frontend) + `S3-00`, **TV3 phải review 8/12 PR của Wave 1** trong khi tự code 4 ngày (`S3-A1`, `S3-A2`, `S3-U3`), và tiếp tục review `C1/C2/C4` ở Wave 2 khi đang code `B1..B3`. Ngược lại TV4 chỉ review 1 PR/wave nhưng gánh 5 ngày code Wave 1. Ngoài ra Wave 3 liệt kê `E35/E36` backend, `E53/E60`, `E57–E59`, `E63`, dọn outbox nhưng không có ai nhận trong bảng phân công (làm `E35/E36 review UI` của TV4 bị treo).
- **Đề xuất sửa:** Chia lại tải review (vd TV1/TV2 san sẻ review FE/BE với TV3), bổ sung ước lượng `C1..C4`, và gán chủ sở hữu hoặc cắt `E35/E36 review UI` khỏi bảng Wave 3.

#### M10. Nguy cơ conflict khi sửa chung `Program.cs`, `api-contract.md`, `router/index.js`
- **Vị trí:** Plan L13, L45, L49, L54, L55, L70; Spec §5 (L369–L374).
- **Đề xuất sửa:** Cho `S3-00` (hoặc TV1) cập nhật trước khung registry/tổng số operation của `api-contract.md`; đóng gói DI ở `Program.cs` thành extension method riêng (`AddNotificationOutbox`, `AddPublicBookingRateLimiting`); liệt kê rõ `router/index.js` vào `S3-U2`, `S3-U3`, `S3-B3`, `S3-C4`.

---

### 🟢 Nit

1. **CSV formula injection & che SĐT (`R7.0` L271–272, `AC7.7` L346):** Escape/prefix các ô bắt đầu bằng `=`, `+`, `-`, `@` khi xuất CSV, quote chuỗi có dấu phẩy/xuống dòng, và guard SĐT ngắn hơn 7 ký tự khi che `090****123`.
2. **Nhãn phân biệt mốc thời gian ở `E71` (`R7.2` L294–295):** `bookingMoi` gom theo `created_at` còn `theoTrangThai` theo `khung_gio.ngay` nên tổng hai nhóm khác nhau; ghi chú rõ trên UI ("theo ngày tạo" vs "theo ngày hẹn").
3. **Đặt `E69` vào `Services/Reporting` / `ReportsController` ngay từ Wave 1 (`R3.6` L187, `R7.0` L268–269):** Plan `S3-A2` đã làm đúng, cần đồng bộ câu chữ ở `R3.6` để tránh hiểu nhầm.
4. **Phạm vi `S3-U0` trùng nhẹ với `S3-U1`/`S3-U2` (Plan L52–54):** Giới hạn `S3-U0` vào `formatters.js`, `components/shared`, và các màn không phải Care/Schedule.
5. **Con số ước lượng Wave 1 bị cũ (Plan L58):** *"2 người song song ≈ 8 ngày"* chưa cập nhật theo đội 4 người (~4–5 ngày theo critical path của TV4).
