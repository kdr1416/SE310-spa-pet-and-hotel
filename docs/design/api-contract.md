# Hợp đồng API — PetSpa & Hotel

**Phiên bản:** 1.0, 03/11/2026. **Trạng thái:** APPROVED / API CONTRACT LOCKED — nhóm trưởng đã duyệt gói sáu tài liệu theo M2-15. Không đồng nghĩa API đã triển khai hoặc tests đã pass.
**Nguồn:** [SRS v3.0](../requirements/SRS_He_Thong_Quan_Ly_Spa_Thu_Cung_AI_Readable.md), [quyết định M2](../requirements/scope-and-decisions.md#m2-decisions), [thiết kế hệ thống](system-design.md). Tài liệu này thay draft 0.1/0.2; không hỗ trợ alias tùy ý cho DTO cũ.

## 1. Quy ước schema, HTTP và lỗi

Base /api. JSON business fields tiếng Việt không dấu camelCase; giữ requestId, trackingCode, challengeId, proof, accessToken và envelope kỹ thuật. ID int>0; money là số nguyên VND trong numeric(14,0), weight là số kg >0 có tối đa 2 số thập phân. date=YYYY-MM-DD, time=HH:mm:ss, instant=ISO8601 có offset; lưu timestamptz, ngày nghiệp vụ Asia/Ho_Chi_Minh. Size=S/M/L/XL. BookingState/PetState/InvoiceState đúng bảng trạng thái trong system-design.

Trong bảng DTO: field không ? bắt buộc; ? được bỏ, không tự cho phép null; response ghi |null nếu có thể null. [] là mảng, [a..b] là số phần tử; enum phân cách /. text mặc định <=2000 ký tự nếu không ghi giới hạn. secret là token opaque, không log/persist rõ phía server. PATCH phải có >=1 business field và không chấp nhận trường lạ; không nhận actor/state/giá do client áp đặt.

Success: {success:true,data:<response DTO>,message:string}. Error: {success:false,data:null,message:string,errorCode:string,errors:[{field:string,message:string}],traceId:string}. Không 200 khi lỗi nghiệp vụ. PageX={items:X[],trang:int,kichThuocTrang:int,tongSo:int}; stable sort thời gian+ID. Bộ lọc nhiều ngày giới hạn đề xuất 90 ngày; pageSize<=100.

| HTTP | errorCode và ý nghĩa |
|---|---|
| 400 | VALIDATION_FAILED, INVALID_DATE_RANGE, OTP_INVALID: sai field/enum/OTP. |
| 401 | UNAUTHENTICATED: thiếu/hết hạn JWT. |
| 403 | FORBIDDEN, PROOF_SCOPE_INVALID: thiếu permission, assignment hoặc proof sai scope. |
| 403 | BOOKING_NOT_ALLOWED: E04 từ chối nhận đặt lịch; thông báo chung “Vui lòng liên hệ quầy để đặt lịch”, không tiết lộ mức/lý do cảnh báo (Sprint 3 planned). |
| 404 | NOT_FOUND, TRACKING_NOT_FOUND: ID không có; pair tracking sai/nonexistent cùng thông báo. |
| 409 | INVALID_TRANSITION, CAPACITY_EXCEEDED, INVOICE_LOCKED, IDEMPOTENCY_CONFLICT, ASSIGNMENT_UNAVAILABLE, DEPOSIT_EXPIRED, AMOUNT_MISMATCH, REVIEW_EXISTS: xung đột state/data. |
| 412 | PRECONDITION_FAILED: E53/E60 dùng version cũ; tải lại hồ sơ và xác nhận lại. |
| 428 | PRECONDITION_REQUIRED: E53/E60 thiếu If-Match. |
| 413 / 415 | FILE_TOO_LARGE / UNSUPPORTED_FILE. |
| 429 | RATE_LIMITED: kèm Retry-After, không dùng 423 riêng cho khóa tracking. |
| 429 | TOO_MANY_PENDING: vượt số booking PENDING qua E04; Rate limit Public E04/E50 dùng RATE_LIMITED kèm Retry-After (Sprint 3 planned). |
| 503 | STORAGE_UNAVAILABLE, TEMPORARY_FAILURE: integration lỗi trước commit; SMTP sau booking commit không đổi success thành 503. |

Mỗi operation áp các lỗi chung thích hợp: 400 cho query/body/path sai; 401/403 nội bộ; 404 khi target không tồn tại; 409 cho command không đạt guard; 413/415 multipart; 429 Public/login/OTP/tracking; 503 hạ tầng chưa commit. Các lỗi nghiệp vụ cụ thể ở mục 5. Không để SQL/stack trace ra response.

**Báo cáo E69–E72 (E69–E72 đã có code; D25/R7.0):** dùng `REPORT_READ`; `tuNgay`, `denNgay` bắt buộc, đúng `yyyy-MM-dd`, tính cả hai đầu. Kiểm tra theo thứ tự, dừng ở lỗi đầu tiên: (1) JWT thiếu/không hợp lệ ⇒ 401 `UNAUTHENTICATED`; (2) thiếu quyền ⇒ 403 `FORBIDDEN`, kể cả query sai; (3) thiếu/sai format hoặc `nhom` không thuộc `ngay/tuan/thang` ⇒ 400 `VALIDATION_FAILED`; (4) `tuNgay > denNgay` hoặc `tuNgay < 2000-01-01` ⇒ 400 `INVALID_DATE_RANGE`; (5) khoảng quá dài ⇒ 400 `INVALID_DATE_RANGE`. Giữ error envelope trên, `errors[].field` thuộc `tuNgay/denNgay/nhom`.

`nhom` mặc định `ngay`: tối đa **92 ngày**, là ngoại lệ có chủ đích so với tiền lệ 90 ngày E27/E10a để hỗ trợ quý dài 92 ngày. `tuan/thang`: tối đa 366 ngày. E72 bỏ qua hoàn toàn `nhom`, kể cả giá trị lạ, áp giới hạn 92 ngày cho khoảng tổng. Cho phép ngày tương lai. `soNgay = denNgay - tuNgay + 1` theo ngày lịch Việt Nam. Chi tiết: spec Sprint 3 M7.

Mọi mutation nghiệp vụ có requestId phải lưu fingerprint/kết quả hoặc kiểm tra unique và state dưới transaction. Cùng key+cùng dữ liệu trả 200 bản đã ghi, khác dữ liệu 409. Sau commit nhưng mất response vẫn retry cùng key, không thu/hoàn/gửi mail lại mù. Các key cho command ngoài booking lưu trong audit/kết quả có cấu trúc và unique theo actor/operation/requestId, không chỉ log text. Không có requestId ở login, OTP verify, tracking lookup/resend vì không tạo giao dịch tiền.

## 2. Registry từng operation

Path {id}, {petId}, {componentId}, {shiftId} là id>0; {date} là date. GET request DTO là query, None không body/query nghiệp vụ; còn lại JSON trừ multipart nêu mục 4. Status là lần đầu thành công; mọi create idempotent lặp hợp lệ trả 200. Không có route “quét hết hạn” Public; BackgroundService gọi service nội bộ theo cùng protocol.

E03 đổi GET draft thành POST cùng /api/availability để truyền nhu cầu nhiều pet/dịch vụ bằng body, tránh query nhạy cảm/phức tạp; thay đổi này đã được duyệt trong baseline M2-15. E32 giữ đường dẫn weight-coefficients để truy vết draft nhưng payload giờ là khoảng size chuẩn, không nhân hệ số vào giá trực tiếp; tên route được giữ và đã duyệt theo M2-15.

| ID | Method | Path | Permission/actor | UC | Request | Response data | Status |
|---|---|---|---|---|---|---|---|
| E01 | POST | /api/auth/login | Public | FR01 | Login | Session | 200 |
| E02 | GET | /api/catalog | Public | UC10 | None | Catalog | 200 |
| E03 | POST | /api/availability | Public | UC14 | AvailabilityQuery | Availability | 200 |
| E04 | POST | /api/bookings | Public+OTP nếu bật | UC14 | BookingCreate | Booking | 201 |
| E05 | POST | /api/internal/bookings | BOOKING_CREATE | UC14 | BookingCreate | Booking | 201 |
| E06 | GET | /api/internal/customers/lookup | CUSTOMER_LOOKUP hoặc ADMIN | UC02/07 | CustomerQuery | Customer[] | 200 |
| E07 | PATCH | /api/internal/pets/{petId} | CUSTOMER_LOOKUP hoặc ADMIN | UC08 | PetEdit | Pet | 200 |
| E08 | POST | /api/tracking/lookup | Public pair | UC15/26/34 | TrackingPair | Tracking | 200 |
| E09 | POST | /api/tracking/cancel | Public pair | UC19 | TrackingCancel | Booking | 200 |
| E10a | GET | /api/internal/bookings | BOOKING_APPROVE | UC16 | BookingQuery | PageBooking | 200 |
| E10b | GET | /api/internal/bookings/{id} | BOOKING_APPROVE | UC16 | None | Booking | 200 |
| E11 | POST | /api/internal/bookings/{id}/confirm | BOOKING_APPROVE | UC17 | Command | Booking | 200 |
| E12 | POST | /api/internal/bookings/{id}/cancel | BOOKING_APPROVE | UC17/19 | Cancel | Booking | 200 |
| E13 | POST | /api/internal/bookings/{id}/reschedule | BOOKING_RESCHEDULE | UC18 | Reschedule | Booking | 200 |
| E14 | GET | /api/internal/assignment-candidates | CHECKIN_PERFORM | UC23B | ShiftQuery | AssignmentCandidate[] | 200 |
| E15 | POST | /api/internal/booking-pets/{id}/check-in | CHECKIN_PERFORM | UC23 | Checkin | BookingPet | 200 |
| E16 | PUT | /api/internal/booking-pets/{id}/assignment | CHECKIN_PERFORM | UC23B | Assignment | BookingPet | 200 |
| E17 | POST | /api/internal/booking-pets/{id}/care-actions | CARE_UPDATE | UC24 | CareAction | BookingPet | 200 |
| E18 | POST | /api/internal/booking-pets/{id}/care-logs | PHOTO_UPLOAD | UC25 | CareLogCreate | CareLog | 201 |
| E19 | POST | /api/internal/booking-pets/{id}/handover | PET_HANDOVER | UC30 | Handover | BookingPet | 200 |
| E20 | POST | /api/internal/booking-pets/{id}/extra-services | INVOICE_CREATE | UC32 | ExtraService | OrderService | 201 |
| E21 | POST | /api/internal/extra-services/{id}/actions | CARE_UPDATE hoặc PET_CANCEL_LINE | UC24/32 | ServiceAction | OrderService | 200 |
| E22a | POST | /api/internal/bookings/{id}/fees | INVOICE_CREATE | UC32 | FeeCreate | Fee | 201 |
| E22b | PATCH | /api/internal/fees/{id} | INVOICE_CREATE | UC32 | FeeEdit | Fee | 200 |
| E22c | POST | /api/internal/fees/{id}/cancel | INVOICE_CREATE | UC32 | Reason | Fee | 200 |
| E23 | POST | /api/internal/bookings/{id}/invoices | INVOICE_CREATE | UC31 | Command | Invoice | 201 |
| E24 | GET | /api/internal/invoices/{id} | INVOICE_CREATE | UC34 | None | Invoice | 200 |
| E25 | POST | /api/internal/invoices/{id}/withdraw | INVOICE_REVOKE | UC31 | Reason | Invoice | 200 |
| E26 | POST | /api/internal/invoices/{id}/checkout | INVOICE_COLLECT | UC35 | Collect | Invoice | 200 |
| E27 | GET | /api/internal/work-schedule | SCHEDULE_REGISTER | UC53 | ScheduleQuery | ShiftRegistration[] | 200 |
| E28 | POST | /api/internal/shift-registrations | SCHEDULE_REGISTER | UC41 | ShiftRegister | ShiftRegistration | 201 |
| E29 | POST | /api/admin/shift-registrations/{id}/decision | SCHEDULE_APPROVE | UC50 | ShiftDecision | ShiftRegistration | 200 |
| E30a | POST | /api/admin/services | SYSTEM_CONFIG | UC11 | ServiceWrite | Service | 201 |
| E30b | PATCH | /api/admin/services/{id} | SYSTEM_CONFIG | UC12 | ServicePatch | Service | 200 |
| E31a | POST | /api/admin/combos | SYSTEM_CONFIG | UC11 | ComboWrite | Combo | 201 |
| E31b | PATCH | /api/admin/combos/{id} | SYSTEM_CONFIG | UC12 | ComboPatch | Combo | 200 |
| E32 | PUT | /api/admin/weight-coefficients | SYSTEM_CONFIG | UC64 | SizeWrite | SizeBand[] | 200 |
| E33 | PATCH | /api/admin/room-types/{id} | SYSTEM_CONFIG | UC64 | RoomPatch | RoomType | 200 |
| E34a | GET | /api/admin/capacity-settings | SYSTEM_CONFIG | UC64 | None | Settings | 200 |
| E34b | PUT | /api/admin/shifts/{id} | SYSTEM_CONFIG | UC64.1 | ShiftWrite | Shift | 200 |
| E34c | PUT | /api/admin/slots/{date}/{shiftId} | SYSTEM_CONFIG | UC64.2 | SlotWrite | Slot | 200 |
| E35 | POST | /api/tracking/reviews | Public pair | UC56 | ReviewCreate | Review | 201 |
| E36 | GET | /api/admin/reviews | REVIEW_READ | UC56 | PageQuery | PageReview | 200 |
| E37 | GET | /api/internal/overview | BOOKING_APPROVE | UC16/35 | OverviewQuery | Overview | 200 |
| E38 | GET | /api/internal/care-tasks | CARE_UPDATE | UC53 | BookingQuery | PageBookingPet | 200 |
| E39 | POST | /api/otp/challenges | Public | UC14/OTP | OtpSend | OtpChallenge | 202 |
| E40 | POST | /api/otp/verify | Public | UC14/OTP | OtpVerify | OtpProof | 200 |
| E41 | POST | /api/verified-pets/lookup | Public proof EXISTING_PETS | UC07/14 | VerifiedPetQuery | Pet[] | 200 |
| E42 | POST | /api/internal/deposits/{id}/receipts | DEPOSIT_CONFIRM | Cọc | ReceiptCreate | Deposit | 201 |
| E43 | GET | /api/internal/deposits | DEPOSIT_CONFIRM | Cọc | BookingQuery | PageDeposit | 200 |
| E44 | POST | /api/admin/deposits/{id}/refunds | DEPOSIT_REFUND | Hoàn cọc | RefundCreate | Refund | 201 |
| E45 | POST | /api/admin/refunds/{id}/confirm | DEPOSIT_REFUND | Hoàn cọc | RefundConfirm | Refund | 200 |
| E46 | GET | /api/admin/refunds | DEPOSIT_REFUND | Hoàn cọc | BookingQuery | PageRefund | 200 |
| E47 | POST | /api/admin/booking-pets/{id}/cancel | PET_CANCEL_LINE | UC19B | PetCancel | BookingPet | 200 |
| E48 | POST | /api/admin/booking-pets/{id}/early-handover | EARLY_HANDOVER_APPROVE | UC30 | Reason | BookingPet | 200 |
| E49 | POST | /api/internal/booking-pets/{id}/return-cancelled | PET_HANDOVER (+ Admin nếu true) | UC19B | ReturnCancelledRequest | BookingPet | 200 |
| E50 | POST | /api/tracking/resend | Public | UC15/D19 | TrackingResend | Acknowledged | 202 |
| E51 | POST | /api/admin/tracking/unlock | TRACKING_UNLOCK | UC15 | Unlock | Acknowledged | 200 |
| E52 | POST | /api/admin/booking-pets/{id}/photo-exception | PHOTO_EXCEPTION_APPROVE | UC24 | Reason | PhotoException | 201 |
| E53 | PUT | /api/admin/employees/{id}/permissions | PERMISSION_MANAGE | FR01 | PermissionsWrite | Employee | 200 |
| E54 | POST | /api/admin/shift-windows | SCHEDULE_APPROVE | UC41 | ShiftWindowWrite | ShiftWindow | 201 |
| E55 | POST | /api/admin/shift-registrations/{id}/transfer | SCHEDULE_APPROVE | UC50 | ShiftTransfer | ShiftRegistration | 200 |
| E56 | PUT | /api/admin/holidays/{date} | SYSTEM_CONFIG | UC64.4 | HolidayWrite | Holiday | 200 |
| E57 | PUT | /api/admin/extension-settings | SYSTEM_CONFIG | Extension | ExtensionWrite | ExtensionSettings | 200 |
| E58 | POST | /api/admin/bookings/{id}/vaccination-policy | SYSTEM_CONFIG | M2-08 | VaccinationOverride | Booking | 200 |
| E59 | POST | /api/internal/bookings/{id}/late-fee-waiver | INVOICE_COLLECT | M2-03 | FeeWaiver | Acknowledged | 201 |
| E60 | PUT | /api/admin/employees/{id}/role | PERMISSION_MANAGE | D18 | RoleWrite | Employee | 200 |
| E61 | POST | /api/internal/order-services/{id}/components/{componentId}/complete | CARE_UPDATE | UC24/19B | Command | OrderService | 200 |
| E62 | GET | /api/internal/fur-conditions | CHECKIN_PERFORM | UC23 | None | FurConditionItem[] | 200 |
| E63 | PUT | /api/admin/fur-conditions | SYSTEM_CONFIG | UC64 | FurConditionsWrite | FurConditionItem[] | 200 |
| E64 | GET | /api/booking-options | Public | UC14/23B | BookingOptionsQuery | BookingOptions | 200 |

### Sprint 3 — operation registry (S3-00 và bàn giao task)

Các dòng planned chưa xác nhận implementation. E67–E68 đã có code R1 và E69 đã có code A2; trạng thái code không thay nghiệm thu/gate test. DTO planned do task sở hữu hoàn thiện theo shape đã chốt bên dưới. **E65/E66 (Wave 3, S3-O1) đã chốt ở mục 3.4 và đã có code.** E67–E69 Wave 1, E70–E71 Wave 2, E72 Wave 3.

| ID | Method | Path | Permission/actor | Request | Response data | HTTP dự kiến | Trạng thái |
|---|---|---|---|---|---|---|---|
| E65 | GET | /api/admin/email-outbox | SYSTEM_CONFIG | EmailOutboxQuery | PageEmailOutboxItem | 200 | implemented (O1) |
| E66 | POST | /api/admin/email-outbox/{id}/retry | SYSTEM_CONFIG | EmailOutboxRetry | EmailOutboxItem | 200 | implemented (O1) |
| E67 | GET | /api/admin/customers/risk | CUSTOMER_RISK_MANAGE | CustomerRiskQuery | PageCustomerRiskItem | 200 | implemented (R1) |
| E68 | PUT | /api/admin/customers/{id}/risk-flag | CUSTOMER_RISK_MANAGE | CustomerRiskFlagUpdate | CustomerRiskItem | 200 | implemented (R1) |
| E69 | GET | /api/admin/reports/staff-kpi | REPORT_READ | ReportPeriodQuery | StaffKpiReport | 200 | implemented (A2 + B4) |
| E70 | GET | /api/admin/reports/revenue | REPORT_READ | ReportPeriodQuery | RevenueReport | 200 | implemented (B1) |
| E71 | GET | /api/admin/reports/operations | REPORT_READ | ReportPeriodQuery | OperationsReport | 200 | implemented (B2) |
| E72 | GET | /api/admin/reports/customers | REPORT_READ | CustomerReportQuery | CustomersReport | 200 | implemented (B5) |
| E30r | GET | /api/admin/catalog | SYSTEM_CONFIG | None | Catalog (gồm cả mục dangHoatDong=false) | 200 | implemented (C4a) |
| E34d | GET | /api/admin/slots | SYSTEM_CONFIG | AdminSlotQuery | Slot[] | 200 | implemented (C4a) |

### S3-P1 — employee reads (amendment được duyệt 17/12/2026)

Bốn read routes đã triển khai trong P1. Giữ nhãn P1-R1–P1-R4 theo spec; TV1 điều phối registry ID/tổng operation khi tích hợp, không lấy số E của task song song.

| ID | Method | Path | Permission/actor | Request | Response data | Status |
|---|---|---|---|---|---|---|
| P1-R1 | GET | /api/admin/employees | active ADMIN + PERMISSION_MANAGE | PageQuery | PageEmployee | 200 |
| P1-R2 | GET | /api/admin/employees/{id} | active ADMIN + PERMISSION_MANAGE | None | Employee + ETag header | 200 |
| P1-R3 | GET | /api/admin/permissions | active ADMIN + PERMISSION_MANAGE | None | PermissionItem[] | 200 |
| P1-R4 | GET | /api/auth/me | JWT và employee active trong DB | None | Employee hiện tại | 200 |

P1-R1 mặc định trang=1, kichThuocTrang=20, tối đa100; sort maNhanVien tăng, gồm inactive, không trả credential/email. Detail đọc được inactive; ID không tồn tại404. Admin thiếu grant và STAFF có grant vẫn403 trên ba admin read routes. auth/me trả401 nếu employee không còn active/tồn tại; không đòi PERMISSION_MANAGE, đọc role/grant DB mới thay vì claim JWT. Cache-Control: no-store. Lỗi DB tạm thời503 TEMPORARY_FAILURE.

P1-R2 trả strong ETag từ cùng snapshot Employee/grant metadata; CORS expose ETag và cho If-Match. E53/E60 sẽ sử dụng version này theo [spec P1 đã duyệt](../superpowers/specs/2026-12-17-sprint3-p1-permissions-design.md); E60 và E53 đã triển khai; toàn bộ Identity tests (gồm concurrency/same-JWT regression) pass trên PostgreSQL test cục bộ (114/114 ở Task 4); full suite P1 backend 1087/1087, frontend 548/548 (18/12/2026, chưa commit).

**P1 mutation headers/replay (spec được duyệt 17/12/2026):** E53/E60 cần đúng một strong If-Match từ detail/PUT success; thiếu428 PRECONDITION_REQUIRED, weak/wildcard/multi-value/sai syntax400 VALIDATION_FAILED, version cũ412 PRECONDITION_FAILED. Body giữ nguyên PermissionsWrite/RoleWrite, reason validate 1..1000 sau trim. Cùng actor/action/requestId + target/body/reason/expected ETag tương đương trả200 Employee + ETag gốc trước stale check; khác logical request409 IDEMPOTENCY_CONFLICT. Actor phải còn quyền ở DB cả lúc replay. Audit/role hoặc grant commit nguyên tử; no-op hợp lệ có một audit cho key mới, không bump version. E60 không tự cấp/gỡ grant. Nhóm8 Admin-only: PERMISSION_MANAGE, SYSTEM_CONFIG, SCHEDULE_APPROVE, DEPOSIT_REFUND, EARLY_HANDOVER_APPROVE, TRACKING_UNLOCK, PHOTO_EXCEPTION_APPROVE, REVIEW_READ. Không áp policy role này hồi tố lên các endpoint khác.

## 3. Dictionary DTO

### 3.1 Request và kiểu lồng nhau

| DTO | Trường và kiểu |
|---|---|
| None | Không body/query ngoài path. |
| Command | requestId:uuid |
| ReturnCancelledRequest | requestId:uuid, traTruocQuyetToan?:bool mặc định false, lyDo?:text(1..1000) sau trim, bắt buộc khi true. Xem §5.1 về giới hạn F0. |
| Reason | requestId:uuid; lyDo:text(1..1000) |
| Login | tenDangNhap:text(1..50); matKhau:text(1..128) |
| PageQuery | trang?:int>=1=1; kichThuocTrang?:int[1,100]=20 |
| DateQuery | tuNgay:date; denNgay:date |
| OverviewQuery (E37) | tuNgay?:date; denNgay?:date. Vắng cả hai key = hôm nay Asia/Ho_Chi_Minh; có một key thì phải đủ hai giá trị hợp lệ (thiếu, rỗng, sai yyyy-MM-dd → VALIDATION_FAILED). 1–90 ngày bao gồm hai đầu; đảo ngày, vượt 90 ngày hoặc ngoài phạm vi biểu diễn → INVALID_DATE_RANGE. Kiểm tra quyền trước validation. Khoảng ngày chỉ lọc doanhThu. |
| AdminSlotQuery (E34d) | tuNgay:date; denNgay:date, cả hai bắt buộc, `yyyy-MM-dd`, 1–31 ngày bao gồm hai đầu. Kiểm tra quyền trước validation. Thiếu, rỗng, sai format ⇒ VALIDATION_FAILED; `denNgay < tuNgay` hoặc vượt 31 ngày ⇒ INVALID_DATE_RANGE (field `denNgay`). Chỉ trả slot đã tồn tại, sắp `ngay`, `gioBatDau` của ca, `maCa`. |
| ReportPeriodQuery | tuNgay:date; denNgay:date; nhom?:ngay/tuan/thang=ngay (bao gồm hai đầu; tối đa 92 ngày cho ngay, 366 ngày cho tuan/thang). E69 không truyền nhom ⇒ giữ shape Wave 1; có nhom ⇒ thêm chuoi[] và diemDanhGiaTb (R7.3). |
| CustomerReportQuery (E72) | tuNgay:date; denNgay:date, bắt buộc, `yyyy-MM-dd`, tối đa **92 ngày** bao gồm hai đầu; bỏ qua mọi tham số `nhom` (R7.0). |
| BookingQuery | trang?:int>=1=1; kichThuocTrang?:int[1,100]=20; tuNgay?:date; denNgay?:date; trangThai?:code |
| CustomerQuery | soDienThoai:text(10 chữ số) |
| ShiftQuery | ngay:date; maCa:id; maChiTietDon?:id (loại dòng pet này khỏi soPetTrongCa) |
| BookingOptionsQuery | ngay:date (hôm nay Asia/Ho_Chi_Minh đến +90 ngày, inclusive) |
| ScheduleQuery | tuNgay:date; denNgay:date; maNhanVien?:id (Admin-only) |
| AvailabilityQuery | maKhungGio:id; ngayTra:date; thuCung:PetDemand[] |
| PetDemand | maLoaiPhong?:id; dichVu:ServiceSelection[] |
| ServiceSelection | maDichVu?:id; maCombo?:id (XOR); maKhungGio:id |
| BookingCreate | requestId:uuid; lienHe:Contact; maKhungGio:id; ngayTra:date; thuCung:PetSelection[1..20]; ghiChu?:text(0..2000); bookingProof?:secret; petProof?:secret; maKhachHang?:id (nội bộ hoặc proof scope) |
| Contact | hoTen:text(1..150); soDienThoai:text(10 chữ số); email:email |
| PetSelection | maThuCung?:id; tenThuCung?:text(1..150); loaiPet?:CHO/MEO; giong?:text(0..150); canNangKhaiBao:weight; loaiLong?:text(0..100); ghiChuDiUng?:text(0..2000); maLoaiPhong?:id; dichVu:ServiceSelection[]; vaccinationFileKey?:text; maHoSoTiemChung?:id |
| PetEdit | requestId:uuid; tenThuCung?:text(1..150); giong?:text(0..150); canNang?:weight; ghiChuDiUng?:text(0..2000); loaiLong?:text(0..100); ngaySinh?:date |
| TrackingPair | soDienThoai:text(10 chữ số); trackingCode:text(8) |
| TrackingCancel | soDienThoai:text(10 chữ số); trackingCode:text(8); requestId:uuid; lyDo:text(1..1000) |
| Cancel | requestId:uuid; loaiHuy:CUSTOMER_CANCELLED/STAFF_REJECTED/NO_SHOW/STAFF_CANCELLED; lyDo:text(1..1000) |
| Reschedule | requestId:uuid; maKhungGio:id; ngayTra:date; lyDo:text(1..1000) |
| Checkin | requestId:uuid; canNangThucTe:weight; tinhTrangLong:code[1..20]; maNhanVien:id; ghiChuSucKhoe:text(1..2000); quyetDinhGia:SIZE_THUC_TE/THU_GON; xacNhanKhach:true; noiDungThuGon?:text(1..1000); maHoSoTiemChung?:id; xacNhanGiayHopLe?:bool |
| Assignment | requestId:uuid; maNhanVien:id; lyDo:text(1..1000) |
| CareAction | requestId:uuid; hanhDong:START/PAUSE/RESUME/READY; ghiChu?:text(1..2000); maNgoaiLeAnh?:id |
| CareLogCreate | requestId:uuid; ghiChu?:text(1..2000); canNangTheoDoi?:weight |
| Handover | requestId:uuid; xacNhanDaNhan:true |
| ExtraService | requestId:uuid; maDichVu?:id; maCombo?:id (XOR); maKhungGio:id; lyDo:text(1..1000) |
| ServiceAction | requestId:uuid; hanhDong:COMPLETE/CANCEL; lyDo?:text(1..1000) |
| FeeCreate | requestId:uuid; tenPhuPhi:text(1..150); soTien:money>0; lyDo:text(1..1000); maChiTietDon?:id |
| FeeEdit | requestId:uuid; tenPhuPhi?:text(1..150); soTien?:money>0; lyDo:text(1..1000) |
| Collect | requestId:uuid; phuongThuc:CASH/BANK_TRANSFER; soTienThucNhan:money; soTienDaTraLai:money; thamChieu?:text(1..150); bangChungTraThua?:text(1..2000) |
| ShiftRegister | requestId:uuid; ngay:date; maCa:id |
| ShiftDecision | requestId:uuid; quyetDinh:APPROVE/REJECT; lyDo?:text(1..1000) |
| ServiceWrite | requestId:uuid; tenDichVu:text(1..150); loaiDichVu:text(1..40); thoiLuongPhut:int>0; yeuCauTiemChung:bool; bangGia:SizePrice[4]; moTa?:text; dangHoatDong:bool |
| ServicePatch | requestId:uuid; tenDichVu?:text(1..150); thoiLuongPhut?:int>0; yeuCauTiemChung?:bool; bangGia?:SizePrice[4]; moTa?:text; dangHoatDong?:bool |
| ComboWrite | requestId:uuid; tenCombo:text(1..150); maDichVu:id[1..50]; bangGia:SizePrice[4]; moTa?:text; dangHoatDong:bool |
| ComboPatch | requestId:uuid; tenCombo?:text(1..150); maDichVu?:id[1..50]; bangGia?:SizePrice[4]; moTa?:text; dangHoatDong?:bool |
| SizeWrite | requestId:uuid; khoangSize:SizeBand[4] |
| RoomPatch | requestId:uuid; tenPhong?:text(1..150); giaMoiDem?:money; soLuongPhong?:int>=0; dangHoatDong?:bool |
| ShiftWrite | requestId:uuid; tenCa:text(1..150); gioBatDau:time; gioKetThuc:time; sucChuaPet:int>=0; tranPhut:int>=0; dangHoatDong:bool |
| SlotWrite | requestId:uuid; moNhanKhach:bool; tongSlot:int>=0; tranPhut:int>=0 |
| ReviewCreate | soDienThoai:text(10 chữ số); trackingCode:text(8); requestId:uuid; soSao:int[1,5]; binhLuan?:text(0..2000); maChiTietDon?:id; maDichVuTrongDon?:id |
| OtpSend | requestId:uuid; mucDich:BOOKING/EXISTING_PETS; soDienThoai:text(10 chữ số); email:email |
| OtpVerify | challengeId:uuid; maOtp:text(6 chữ số) |
| VerifiedPetQuery | petProof:secret |
| ReceiptCreate | requestId:uuid; soTien:money>0; phuongThuc:CASH/BANK_TRANSFER; giaoDichAt:instant; maGiaoDich?:text(1..150); nganHang?:text(1..100); ghiChu?:text |
| RefundCreate | requestId:uuid; soTien:money>0; lyDo:text(1..1000) |
| RefundConfirm | requestId:uuid; phuongThuc:CASH/BANK_TRANSFER; hoanAt:instant; thamChieu:text(1..150); bangChungFileKey?:text |
| PetCancel | requestId:uuid; lyDo:text(1..1000); soDemDaO:int>=0; maThanhPhanDaLam:id[] |
| TrackingResend | soDienThoai:text(10 chữ số); email:email; ngayHen?:date |
| Unlock | requestId:uuid; soDienThoai:text(10 chữ số); ip:text; lyDo:text(1..1000) |
| PermissionsWrite | requestId:uuid; quyen:text[]; lyDo:text(1..1000) |
| ShiftWindowWrite | requestId:uuid; tuNgay:date; denNgay:date; moAt:instant; dongAt:instant |
| ShiftTransfer | requestId:uuid; ngay:date; maCa:id; lyDo:text(1..1000) |
| HolidayWrite | requestId:uuid; nghiNhanKhach:bool; lyDo:text(1..1000) |
| ExtensionWrite | requestId:uuid; otpEmail:bool; cocHotel:bool; giuCho:bool |
| VaccinationOverride | requestId:uuid; maDichVuTrongDon:id[]; yeuCau:bool; lyDo:text(1..1000); xacNhanDaThongBao:true |
| FeeWaiver | requestId:uuid; soTienDuKien:money; lyDo:text(1..1000) |
| RoleWrite | requestId:uuid; vaiTro:ADMIN/STAFF; lyDo:text(1..1000) |
| FurConditionsWrite | requestId:uuid; items:FurConditionItem[1..50] |
| FurConditionItem | ma:code(1..40); ten:text(1..100); dangHoatDong:bool; choPhepPhuPhiGoRoi:bool |

### 3.2 Response data và kiểu lồng nhau

Các response scalar/object không có trường tùy ý ngoài bảng. Các kiểu dùng lại Contact/SizePrice/SizeBand dùng đúng schema chung; PageBooking/PageReview/PageBookingPet/PageDeposit/PageRefund dùng quy tắc PageX mục 1.

| DTO | Trường và kiểu |
|---|---|
| Acknowledged | daTiepNhan:true; thongBao:text |
| Session | accessToken:secret; expiresIn:int>0; nhanVien:Employee |
| Employee | maNhanVien:id; tenNhanVien:text; tenDangNhap:text; vaiTro:ADMIN/STAFF; quyen:text[]; dangHoatDong:bool |
| PageEmployee | items:Employee[]; trang:int; kichThuocTrang:int; tongSo:int |
| PermissionItem | maQuyen:text; tenQuyen:text; chiAdmin:bool (policy nhóm8 grant P1, không cột DB mới) |
| AssignmentCandidate | Các field Employee; taiViec:AssignmentWorkload; diemGoiY:int[0,100]; lyDo:text[1..3]; laGoiY:bool (chỉ phần tử đầu). Thứ tự: diemGoiY giảm, soPet7Ngay tăng, maNhanVien tăng (Sprint 3 R3.1–R3.4). |
| AssignmentWorkload | soPetTrongCa:int; phutTrongCa:int; soPetDangXuLy:int; soPet7Ngay:int |
| Pet | maThuCung:id; tenThuCung:text; loaiPet:CHO/MEO; giong:text hoặc null; canNang:weight; ngaySinh:date hoặc null; loaiLong:text hoặc null; ghiChuDiUng:text hoặc null |
| Customer | maKhachHang:id; hoTen:text; soDienThoai:text; email:email; thuCung:Pet[] |
| Catalog | dichVu:Service[]; combo:Combo[]; loaiPhong:RoomType[]; khoangSize:SizeBand[]; chinhSachCoc:DepositPolicy |
| DepositPolicy | yeuCauCocHotel:bool hoặc null; tyLe:decimal (0.30). Chỉ đọc, xem Amendment S3-UX Q-1 |
| SizeBand | maSize:S/M/L/XL; tuKg:number; denKg:number hoặc null |
| SizePrice | maSize:S/M/L/XL; donGia:money |
| Service | maDichVu:id; tenDichVu:text; loaiDichVu:text; thoiLuongPhut:int; yeuCauTiemChung:bool; bangGia:SizePrice[]; moTa:text hoặc null; dangHoatDong:bool |
| Combo | maCombo:id; tenCombo:text; thanhPhan:Service[]; bangGia:SizePrice[]; moTa:text hoặc null; dangHoatDong:bool |
| RoomType | maLoaiPhong:id; tenPhong:text; giaMoiDem:money; soLuongPhong:int; dangHoatDong:bool |
| Availability | maKhungGio:id; slotConLai:int; phutConLai:int; phong:RoomAvailability[]; coTheDat:bool; lyDo:text hoặc null |
| RoomAvailability | maLoaiPhong:id; ngay:date; suatConLai:int |
| Booking | maDon:id; trackingCode:text; trangThai:BookingState; batDauDuKien:instant; ketThucDuKien:instant; lienHe:Contact; tongTamTinh:money; thuCung:BookingPet[]; tienCoc:Deposit hoặc null; hoaDon:Invoice hoặc null; emailDelivery:QUEUED/SENT/FAILED; phuPhi:Fee[]; mocCuoiCa?:instant (chỉ E05/E10a/E10b nội bộ) |
| InternalBookingListItem | Chỉ dùng cho E10a (`InternalPageBooking.items`); giữ nguyên trường Booking nội bộ (`canhBao`, `mocCuoiCa`, `maKhungGioTra`, `tenCaTra`), riêng `thuCung:InternalBookingListPet[]`. |
| BookingPet | maChiTietDon:id; maThuCung:id; tenThuCung:text; trangThai:PetState; canNangChot:weight hoặc null; sizeThucTe:Size hoặc null; sizeChot:Size hoặc null; tinhTrangLong:code[] hoặc null; maLoaiPhong:id hoặc null; tenNhanVienPhuTrach:text hoặc null; dichVu:OrderService[]; nhatKy:CareLog[]; nhanSom:bool; banGiaoAt:instant hoặc null; traLaiAt:instant hoặc null |
| InternalBookingListPet | Kế thừa BookingPet (chỉ dùng cho E10a); thêm `loaiPet:CHO/MEO hoặc null` (từ `ThuCung.LoaiPet`), `sizeDuKien:Size hoặc null` (theo thứ tự tiếp nhận: `sizeCamKet` snapshot → `sizeChot` pet → `sizeChot` dịch vụ chưa hủy → bảng size theo cân nặng khai báo; `null` khi đã check-in hoặc không xác định được size từ nguồn nào). Không chứa dị ứng. |
| CareTaskBookingPet | Kế thừa BookingPet (chỉ dùng cho E38 nội bộ); canhBao:CustomerRiskBadge hoặc null; tenLoaiPhong:text hoặc null; tenCa:text hoặc null; gioBatDauCa:time hoặc null; gioKetThucCa:time hoặc null; mocCuoiCa:instant hoặc null; loaiPet:CHO/MEO hoặc null; tenKhachHang:text hoặc null; soDienThoaiCuoi4:text(4 chữ số cuối) hoặc null; trackingCode:text hoặc null; maNhanVienPhuTrach:id hoặc null |
| OrderService | maDichVuTrongDon:id; maDichVu:id hoặc null; maCombo:id hoặc null; maKhungGio:id; tenDichVu:text; trangThai:CHO_THUC_HIEN/HOAN_TAT/HUY; sizeChot:Size hoặc null; giaChot:money hoặc null; thanhPhan:Component[] |
| Component | maThanhPhan:id; maDichVu:id; tenDichVu:text; trangThai:CHO_THUC_HIEN/HOAN_TAT/HUY; hoanTatAt:instant hoặc null |
| CareLog | maNhatKy:id; loaiNhatKy:text; ghiChu:text hoặc null; anhUrl:url hoặc null; canNangTheoDoi:weight hoặc null; tenTacGia:text; ghiNhanAt:instant |
| Fee | maPhuPhi:id; maDon:id; maChiTietDon:id hoặc null; tenPhuPhi:text; soTien:money; lyDo:text; huyAt:instant hoặc null |
| Invoice | maHoaDon:id; soHoaDon:text; maDon:id; thayTheHoaDon:id hoặc null; trangThai:InvoiceState; lapAt:instant; nguoiLap:text; khach:Contact; ngayHen:date; dongTien:InvoiceLine[]; tongTien:money; cocKhauTru:money; conPhaiTra:money; paidAt:instant hoặc null; thuHoiAt:instant hoặc null; qr:Qr hoặc null |
| InvoiceLine | maDongHoaDon:id; loaiKhoan:SPA/HOTEL/PHU_PHI; maChiTietDon:id hoặc null; maDichVuTrongDon:id hoặc null; maPhuPhi:id hoặc null; tenPet:text hoặc null; tenKhoan:text; size:Size hoặc null; soLuong:int>0; donGia:money; thanhTien:money; dienGiai:text hoặc null |
| Qr | imageUrl:url; soTien:money; noiDungChuyenKhoan:text |
| Deposit | maTienCoc:id; maDon:id; trangThaiYeuCau:CHO_THU/DA_DAP_UNG/HET_HAN/HUY; coSoTinh:money; tyLe:number; soTienYeuCau:money; hetHanAt:instant; thucNhan:money; khauTru:money; giuLai:money; danhHoan:money; daHoan:money; hoanCoc:Refund[] |
| Refund | maHoanCoc:id; maTienCoc:id; soTien:money; lyDo:text; trangThai:CHO_HOAN/DA_HOAN; hoanAt:instant hoặc null; thamChieu:text hoặc null |
| Tracking | maDon:id; trackingCode:text; trangThai:BookingState; batDauDuKien:instant; ketThucDuKien:instant; tongTamTinh:money; thuCung:BookingPet[]; hoaDon:Invoice hoặc null; tienCoc:Deposit hoặc null; hanhDongChoPhep:text[]; lyDoKhongTheHuy:text hoặc null (null khi có CANCEL, nếu bị chặn thì cùng lý do với E09 tại thời điểm tra cứu); chiTietTamTinh:EstimateLine[] hoặc null |
| EstimateLine | maChiTietDon:id hoặc null (null là khoản chung của đơn); maDichVuTrongDon:id hoặc null (chỉ có ở khoản dịch vụ); tenKhoan:text; soLuong:int>0 (số đêm với tiền phòng và chăm sóc riêng nhiều đêm, còn lại là 1); donGia:money; thanhTien:money. Chỉ E08 trả. Tính từ giá đã khóa trong đơn, bỏ dịch vụ và phụ phí đã hủy, tổng thanhTien luôn bằng tongTamTinh. Đơn thiếu giá đã khóa hoặc tổng không khớp thì cả danh sách là null, E08 vẫn 200. Không trả lyDo của phụ phí. |
| Shift | maCa:id; tenCa:text; gioBatDau:time; gioKetThuc:time; sucChuaPet:int; tranPhut:int; dangHoatDong:bool |
| Slot | maKhungGio:id; ngay:date; maCa:id; moNhanKhach:bool; tongSlot:int; slotDaDat:int; phutDaGiu:int; tranPhut:int; phutConLai:int hoặc null. E34d trả số phút còn theo trần và KTV đủ điều kiện, loại giữ chỗ hết hạn, bằng 0 khi đóng, tắt ca hoặc nghỉ, độc lập với số chỗ. PUT E34c trả null. |
| BookingOptions | ngay:date; ca:BookingShiftOption[] |
| BookingShiftOption | maCa:id; tenCa:text; gioBatDau:time; gioKetThuc:time; maKhungGio:id hoặc null; moNhanKhach:bool |
| PageBookingPet | items:CareTaskBookingPet[]; trang:int; kichThuocTrang:int; tongSo:int |
| ShiftRegistration | maDangKy:id; maNhanVien:id; ngay:date; maCa:id; trangThai:PENDING/APPROVED/REJECTED; lyDoDieuChuyen:text hoặc null; tenNhanVien:text hoặc null (E27 điền tên nhân viên; các command khác trả null); soPetDuocGan:int (chỉ E27, đếm pet khác CANCELLED gán cho nhân viên trong ngày và ca của đăng ký) |
| StaffKpiReport | items:StaffKpiItem[] (nhân viên đang hoạt động, theo maNhanVien tăng dần) |
| StaffKpiItem | maNhanVien:id; tenNhanVien:text; soCaApproved:int; soPetHoanTat:int; phutDichVu:int; petTrenCa:number hoặc null (2 chữ số thập phân, null khi 0 ca); tyLeDungHan:number[0,1] hoặc null (ReadyAt ≤ MocCuoiCa trên pet có phút dịch vụ > 0, null khi mẫu số 0). Pet hoàn tất tính theo ReadyAt ngày Việt Nam và người phụ trách hiện tại. Có `nhom` ⇒ item là StaffKpiGroupedItem (thêm `chuoi`, `diemDanhGiaTb`); không có `nhom` ⇒ đúng 7 field trên. |
| StaffKpiGroupedItem | StaffKpiItem + chuoi:StaffKpiBucket[]; diemDanhGiaTb:number hoặc null (luôn có key khi có `nhom`). Trung bình `so_sao` đơn giản, làm tròn 2 chữ số (half away from zero), null khi không có đánh giá. Mỗi đánh giá tính **một lần cho mỗi nhân viên đang hoạt động** là người phụ trách hiện tại của ≥ 1 pet khác CANCELLED trong booking; đánh giá gắn pet/dịch vụ chỉ tính cho người phụ trách pet đó. Ngày tính = ngày Việt Nam của `danh_gia.created_at` trong `[tuNgay, denNgay]`; mọi đánh giá, kể cả không hiển thị công khai. |
| StaffKpiBucket | kyTuNgay:date; kyDenNgay:date; soCaApproved:int; soPetHoanTat:int; phutDichVu:int; petTrenCa:number hoặc null. Bucket theo quy tắc R7.0; Σ bucket = tổng của item. Bucket không mang điểm đánh giá. |
| CustomersReport | khachMoi:int; khachQuayLai:int; topDichVu:TopReportService[] (≤ 10); topKhach:TopReportCustomer[] (≤ 10); ruiRo:CustomerReportRisk (luôn có key) |
| TopReportService | ma:id; loai:DICH_VU/COMBO; ten:text (che token chứa `@` bằng `[đã ẩn]` theo AC7.6, sau khi xếp hạng và lấy `Take(10)`; không đổi grouping/tie-break); soLuot:int; doanhThu:money |
| TopReportCustomer | maKhachHang:id; hoTen:text (che token chứa `@` bằng `[đã ẩn]` theo AC7.6, sau khi xếp hạng và lấy `Take(10)`; không đổi grouping/tie-break); soDienThoai:text hoặc null (đã mask `PhoneMask` theo R7.0); soLuot:int; tongTien:money |
| CustomerReportRisk | warning:int; blocked:int (theo D10, mỗi SĐT có cờ chỉ tính một lần, `BLOCKED > WARNING`; hồ sơ thiếu SĐT hoặc SĐT chỉ có khoảng trắng được tính riêng theo ID); datNguongDeXuat:int (số SĐT chưa gắn cờ có tổng `NO_SHOW` + `CUSTOMER_CANCELLED` hủy trước giờ bắt đầu dự kiến < 24 giờ trong cửa sổ 90 ngày theo E67 ≥ `CUSTOMER_RISK_THRESHOLD`, mặc định 2). Ảnh chụp lúc gọi, không lọc theo `tuNgay`/`denNgay`. |
| RevenueReport | tongQuan:RevenueOverview; chuoi:RevenueBucket[] |
| RevenueOverview | doanhThu:money; doanhThuTheoLoai:RevenueByType; thucThu:money; thuCoc:money; thuHoaDon:money; hoanCoc:money; congNo:RevenueDebtSnapshot; soHoaDon:int; giaTriTrungBinh:money hoặc null; soSanhKyTruoc:RevenueComparisonSet |
| RevenueByType | spa:money; hotel:money; phuPhi:money |
| RevenueDebtSnapshot | tong:money; soHoaDon:int (ảnh chụp hóa đơn UNPAID lúc gọi) |
| RevenueComparisonSet | doanhThu:PeriodComparison; thucThu:PeriodComparison; thuCoc:PeriodComparison; thuHoaDon:PeriodComparison; hoanCoc:PeriodComparison; soHoaDon:PeriodComparison; giaTriTrungBinh:PeriodComparison |
| PeriodComparison | giaTriKyTruoc:number hoặc null; phanTramThayDoi:number hoặc null (4 chữ số thập phân); kyTruocTuNgay:date; kyTruocDenNgay:date; kyChuaKetThuc:bool |
| RevenueBucket | kyTuNgay:date; kyDenNgay:date; doanhThu:money; doanhThuTheoLoai:RevenueByType; thucThu:money; thuCoc:money; thuHoaDon:money; hoanCoc:money; soHoaDon:int; giaTriTrungBinh:money hoặc null |
| OperationsReport | tongQuan:OperationsOverview; chuoi:OperationsBucket[]; heatmap:OperationsHeatmapCell[] |
| OperationsOverview | bookingMoi:OperationsNewBookings; soBooking:int; theoTrangThai:OperationsStatusBreakdown; huyTheoLoai:OperationsCancellationBreakdown; tyLeNoShow:number hoặc null; tyLeHuy:number hoặc null; lapDaySlot:OperationsSlotFill; soPet:OperationsPetBreakdown; soSanhKyTruoc:OperationsComparisonSet |
| OperationsNewBookings | public:int; quay:int; tong:int (gom theo ngày Việt Nam của CreatedAt) |
| OperationsStatusBreakdown | pending:int; confirmed:int; inProgress:int; completed:int; cancelled:int |
| OperationsCancellationBreakdown | customerCancelled:int; staffRejected:int; noShow:int; staffCancelled:int; khac:int (loai_huy null) |
| OperationsSlotFill | theoSlot:number hoặc null; theoPhut:number hoặc null |
| OperationsPetBreakdown | spa:int; hotel:int; combo:int; khac:int (đếm chi_tiet_don khác CANCELLED, dịch vụ khác HUY) |
| OperationsComparisonSet | bookingMoi:OperationsPeriodComparison; soBooking:OperationsPeriodComparison; tyLeNoShow:OperationsPeriodComparison; tyLeHuy:OperationsPeriodComparison |
| OperationsPeriodComparison | giaTriKyTruoc:number hoặc null; phanTramThayDoi:number hoặc null (4 chữ số thập phân); kyTruocTuNgay:date; kyTruocDenNgay:date; kyChuaKetThuc:bool |
| OperationsBucket | kyTuNgay:date; kyDenNgay:date; bookingMoi:OperationsNewBookings; soBooking:int; soNoShow:int; soHuy:int; soPet:OperationsPetBreakdown; tyLeNoShow:number hoặc null; lapDaySlot:OperationsSlotFill |
| OperationsHeatmapCell | thu:int(1..7); maCa:id; tenCa:text; soPet:int |
| ShiftWindow | maDot:id; tuNgay:date; denNgay:date; moAt:instant; dongAt:instant |
| Holiday | ngay:date; nghiNhanKhach:bool; lyDo:text |
| ExtensionSettings | otpEmail:bool; cocHotel:bool; giuCho:bool; phienBan:int |
| Settings | ca:Shift[]; loaiPhong:RoomType[]; ngayNghi:Holiday[]; extension:ExtensionSettings |
| PhotoException | maNgoaiLe:id; maChiTietDon:id; lyDo:text; duyetAt:instant |
| OtpChallenge | challengeId:uuid; hetHanAt:instant; guiLaiSau:int |
| OtpProof | proof:secret; mucDich:BOOKING/EXISTING_PETS; hetHanAt:instant |
| Review | maDanhGia:id; maDon:id; soSao:int; binhLuan:text hoặc null; anhUrl:url[]; maChiTietDon:id hoặc null; maDichVuTrongDon:id hoặc null; taoAt:instant |
| Overview | ngay:date (hôm nay tại tiệm, không theo kỳ); soDonCho:int; soPetTrongTiem:int; soPetSanSang:int (ba số đếm là trạng thái hiện tại); doanhThu:money hoặc null (Admin: tổng TongTien hóa đơn PAID có paidAt trong kỳ; người khác luôn null) |
### 3.3 Risk contract đã chốt — R1 còn planned

| DTO | Trường và kiểu |
|---|---|
| CustomerRiskQuery | loai?:FLAGGED/SUGGESTED (default FLAGGED); page?:int>=1 (default 1); size?:int[1..100] (default 20). Sai field ⇒400 VALIDATION_FAILED, errors.field đúng tên query. |
| PageCustomerRiskItem | items:CustomerRiskItem[]; trang:int; kichThuocTrang:int; tongSo:int. Filter/phân quyền trước count/page, sort maKhachHang tăng. |
| CustomerRiskItem | maKhachHang:id; hoTen:text; soDienThoai:text đã mask server; muc:NONE/WARNING/BLOCKED; lyDo:text hoặc null; canhBaoAt:instant hoặc null; soNoShow90:int>=0; soHuyMuon90:int>=0. |
| CustomerRiskFlagUpdate | requestId:uuid; muc:NONE/WARNING/BLOCKED; lyDo:text(1..500), bắt buộc cả khi gỡ NONE; E68 trả CustomerRiskItem. |

`lyDo`/`canhBaoAt` là metadata lần SET/CLEAR gần nhất, null nếu chưa từng đặt/gỡ; NONE vẫn giữ lý do/thời điểm lần gỡ trong CustomerRiskItem. Replay giữ nguyên metadata/audit. Theo D10 (1 SĐT = 1 danh tính rủi ro): E67 trả 1 dòng đại diện/SĐT (FLAGGED ưu tiên `BLOCKED > WARNING` -> `canhBaoAt` có giá trị và mới nhất -> `id` nhỏ nhất; SUGGESTED gom vi phạm 90 ngày theo `soDienThoai` của hồ sơ chưa xóa, loại mọi SĐT đang có ít nhất 1 dòng khác `NONE`, đại diện `id` nhỏ nhất; SĐT rỗng fallback theo `id` đơn lẻ; threshold mặc định 2 nếu thiếu config). E68 đồng bộ toàn bộ dòng `khach_hang` chưa xóa cùng `soDienThoai` dưới khóa cấp transaction và ghi đúng 1 `AuditLog` (`Truoc` là trạng thái hiệu lực theo SĐT trước khi đổi).

### 3.4 Email outbox admin (S3-O1) — E65/E66

| DTO | Trường và kiểu |
|---|---|
| EmailOutboxQuery | trangThai?:PENDING/SENDING/SENT/FAILED/DEAD; loai?:BOOKING_CREATED/BOOKING_CONFIRMED/BOOKING_RESCHEDULED/BOOKING_CANCELLED/SERVICES_CHANGED/REMINDER_24H/REFUND_CONFIRMED/TRACKING_RESEND; maDon?:int>=1; tuNgay?:date; denNgay?:date (ngày theo giờ Việt Nam, lọc theo `createdAt`; phải đi cùng nhau, `tuNgay`<=`denNgay`, tối đa 90 ngày tính cả hai đầu; mọi ngày hợp lệ `0001-01-01`…`9999-12-31` đều xử lý được, không ⇒500); page?:int>=1 (default 1; page vượt trang cuối, kể cả `2147483647`, ⇒200 với `items` rỗng và `tongSo` thật); size?:int[1..100] (default 20). `trangThai` phải đúng một tên trạng thái, khớp chính xác hoa/thường (không nhận số, danh sách ngăn cách bằng dấu phẩy, chuỗi rỗng/khoảng trắng, hoặc key `trangThai` lặp lại). Sai giá trị hoặc query key lạ ⇒400 VALIDATION_FAILED, errors.field đúng tên query; thiếu một đầu ngày, đảo ngược hoặc quá 90 ngày ⇒400 INVALID_DATE_RANGE. |
| PageEmailOutboxItem | items:EmailOutboxItem[]; trang:int; kichThuocTrang:int; tongSo:int. Sort `createdAt` giảm dần rồi `id` giảm dần. |
| EmailOutboxItem | id:id; loai:text; maDon:id hoặc null; nguoiNhan:text đã mask server; trangThai:PENDING/SENDING/SENT/FAILED/DEAD; soLanThu:int>=0; guiLucSomNhat:instant; loiCuoi:text hoặc null; sentAt:instant hoặc null; createdAt:instant; choPhepGuiLai:bool; lyDoKhongChoGuiLai:text-code hoặc null (xem dưới). Không bao giờ trả payload, dedupeKey, khóa lease, nội dung email hay địa chỉ đầy đủ. |
| EmailOutboxRetry | requestId:uuid (body duy nhất; field lạ ⇒400). E66 trả EmailOutboxItem sau khi cập nhật. |

**Quyền:** actor phải đang hoạt động và có grant `SYSTEM_CONFIG` tường minh trong DB (không suy từ role ADMIN); thiếu ⇒403 FORBIDDEN, kiểm trước validation tham số/route. Riêng E66, body sai kiểu bị `[ApiController]` model-binding trả 400 trước khi tới action (hành vi chung của repo).

**Mask email:** `nguoiNhan` hợp lệ ⇒ ký tự đầu của local part + `***` + `@` + ký tự đầu của domain + `***` + phần domain từ dấu chấm đầu tiên (`khach@example.com` ⇒ `k***@e***.com`); không phải email hợp lệ ⇒ `***`.

**`choPhepGuiLai`:** `true` khi `trangThai=DEAD`, `createdAt` trong vòng 90 ngày và không có dòng outbox mới hơn (id lớn hơn) của cùng đơn. Với `loai=REMINDER_24H`, thêm điều kiện còn phù hợp (O1-05): lịch hẹn còn ở tương lai (`batDauDuKien` > hiện tại, đúng bằng thời điểm bắt đầu là không còn), đơn đang `CONFIRMED` (trạng thái duy nhất S3-N3 gửi nhắc) và `dedupeKey` còn khớp ngày + ca hiện tại của đơn (nhắc cũ trước khi đổi lịch sang ngày/ca khác bị coi là hết hiệu lực); các loại email khác không bị ảnh hưởng. UI chỉ hiện nút "Gửi lại" khi `true`.

**`lyDoKhongChoGuiLai`:** mã lý do (không phải câu chữ) cho biết vì sao một dòng `DEAD` không được gửi lại; `null` khi `choPhepGuiLai=true` hoặc dòng không phải `DEAD` (nên khác `null` ⇒ `trangThai=DEAD` và `choPhepGuiLai=false`). Cùng một quy tắc với E66, kiểm theo thứ tự: `NEWER_EMAIL_EXISTS` (có dòng outbox mới hơn của cùng đơn) → `EMAIL_EXPIRED` (`createdAt` quá 90 ngày) → chỉ với `REMINDER_24H`: `BOOKING_STATE_INVALID` (thiếu đơn hoặc đơn không ở `CONFIRMED`, trừ `CANCELLED`) / `BOOKING_CANCELLED` (đơn `CANCELLED`) / `APPOINTMENT_CHANGED` (`dedupeKey` null hoặc không còn khớp ngày + ca hiện tại) / `APPOINTMENT_PASSED` (`batDauDuKien` <= hiện tại). Mã không lấy từ `loiCuoi` (`DELIVERY_FAILED` chỉ là lỗi gửi, không phải lý do chặn). Client gặp mã lạ phải hiển thị thông báo chung. Field thêm vào response, không đổi E66, phân quyền, idempotency, audit, retention hay schema DB; E66 không đổi message hiện có.

**E66 retry:** chỉ gửi lại bản `DEAD`. 404 NOT_FOUND nếu không có `id`; `id` không phải số nguyên dương hợp lệ (<=0, chữ, số thập phân hoặc vượt Int32) ⇒400 VALIDATION_FAILED field `id` (sau kiểm quyền; route `id` không bị model binding chặn trước 403). 409 INVALID_TRANSITION với bốn message: "Chỉ gửi lại được email ở trạng thái DEAD." (không phải DEAD), "Đơn đã có email mới hơn…" (có dòng mới hơn của cùng đơn), "Bản email quá cũ…" (>90 ngày), "Không thể gửi lại email nhắc lịch vì lịch hẹn đã qua hoặc không còn phù hợp." (chỉ `REMINDER_24H`, quy tắc `choPhepGuiLai` ở trên được kiểm lại lúc ghi, sau khi khóa dòng đơn rồi dòng outbox; khi từ chối không đổi dòng, `emailDelivery`, audit hay `soLanThu`, và `requestId` không bị tiêu thụ). Replay `requestId` đã thành công vẫn ⇒200 dù lịch hẹn sau đó đã qua. Thành công: dòng về `PENDING`, `soLanThu=0`, `guiLucSomNhat=now`, xóa `khoaDen`/`loiCuoi`; đơn liên quan `emailDelivery=QUEUED`; ghi `audit_log` (`EMAIL_OUTBOX_RETRY`, đối tượng `EMAIL_OUTBOX`). Message 200: "Đã đưa email vào hàng đợi gửi lại."; replay cùng `requestId` và cùng `id` ⇒200 "Yêu cầu đã được thực hiện." không đổi thêm gì; cùng `requestId` khác `id` ⇒409 IDEMPOTENCY_CONFLICT. Lỗi tạm thời ⇒503 TEMPORARY_FAILURE.

**Retention (không có endpoint):** job nền `EmailOutboxRetentionService` xóa dòng `SENT` có `sentAt` cũ hơn 90 ngày theo lô 500; không đụng `PENDING/SENDING/FAILED/DEAD`. Bật bằng `EmailOutbox:RetentionEnabled` (mặc định tắt khi môi trường Testing). Spec: `docs/superpowers/specs/2026-12-17-sprint3-o1-outbox-admin-design.md`.

## 4. Multipart, ownership và projection

**Risk & `mocCuoiCa` projection đã chốt:** E05/E10b `data.canhBao`, E06 `data[i].canhBao`, E10a/E38 `data.items[i].canhBao` là `{ muc, lyDo }` hoặc null, giải theo `soDienThoai` theo D10 (`BLOCKED > WARNING` -> `canhBaoAt` mới nhất -> `id` nhỏ nhất trên các dòng chưa xóa; E06 vẫn giữ tách `Customer[]` theo `maKhachHang` để bảo toàn thú cưng). E05/E10a/E10b nội bộ trả thêm trường tùy chọn `mocCuoiCa?: instant` (mốc cuối ca để kiểm tra ngưỡng `NO_SHOW` + 30 phút); E11/E12/E13 tiếp tục trả `Booking` không chứa `canhBao`/`mocCuoiCa`. Với NONE, property `canhBao` nội bộ vẫn hiện diện và bằng null, dù item quản trị còn metadata lần gỡ. E04/E08/E09 Public không có property `canhBao` ở bất kỳ tầng nào, kể cả null, và không có lý do risk riêng tư. Bổ sung 27/12/2026 (B3): E10a dùng `InternalBookingListItem` (`thuCung: InternalBookingListPet[]` có `loaiPet`, `sizeDuKien`, không có dị ứng); E10b trả thêm `loaiPet`, `sizeDuKien`, `ghiChuDiUng`, `ghiChuDiUngTheoDon` trên `InternalBookingPet`; E04/E05/E08/E09/E11–E13 giữ nguyên `BookingPet` và không có bất kỳ trường mới nào kể cả null. Kiểm JSON serialize thực tế: E04 WARNING 201, E04 BLOCKED 403 BOOKING_NOT_ALLOWED message chung “Vui lòng liên hệ quầy để đặt lịch”, E08 pair hợp lệ 200, E09 đủ điều kiện hủy 200. Assert HTTP/envelope/nghiệp vụ trước privacy; không dùng omit-null toàn cục thay projection.

**SĐT risk (E67/E68):** server giữ 3 chữ số đầu + `****` + 3 chữ số cuối khi đủ 9 chữ số sau chuẩn hóa; `0901234567` ⇒ `090****567`; thiếu/không đủ ⇒ `****`. Chỉ áp field SĐT trong risk item; không tự mở rộng PhoneMask của báo cáo sang Care/lookup. Lý do risk chỉ nội bộ có quyền.
**PhoneMask — báo cáo (planned, R7.0):** server bỏ mọi ký tự không phải chữ số; nếu có 11 chữ số bắt đầu bằng `84`, đổi thành `0` + 9 số cuối. Đủ 9 chữ số trở lên ⇒ 3 số đầu + `****` + 3 số cuối; ít hơn 9 ⇒ `****`; null ⇒ null. `0901234567` và `+84901234567` đều thành `090****567`. E72 không trả email; quy ước này chỉ áp cho báo cáo, màn Care giữ R5.2. Helper và unit test thuộc task báo cáo.

**Amendment D21 (S3-N2):** `Booking.emailDelivery` là `QUEUED|SENT|FAILED` (null vẫn theo projection khi không có email). Các sự kiện email được ghi vào `email_outbox` trong cùng transaction nghiệp vụ; worker gửi SMTP bất đồng bộ và cập nhật `SENT` / `FAILED`. Nguồn: [spec Sprint 3 M1](../superpowers/specs/2026-12-03-sprint3-enterprise-readiness-design.md).

E04/E05: multipart/form-data gồm payload JSON BookingCreate và file được từng pet tham chiếu bằng vaccinationFileKey. Tên/loài của pet mới bắt buộc; pet cũ chỉ dùng ID sau proof đúng hồ sơ hoặc xác minh quầy. Mọi pet phải có dịch vụ hoặc Hotel. ServiceSelection XOR dịch vụ/combo, ca hợp lệ. Không gộp pet theo tên; khi SĐT dùng chung mà chưa xác định master an toàn thì tạo/giữ thông tin người đặt theo snapshot và yêu cầu quầy xử lý liên kết, không trả master cũ.

E15: payload Checkin + file anhTiepNhan bắt buộc. E17: payload CareAction + anhThanhPham bắt buộc khi READY, trừ maNgoaiLeAnh Admin duyệt hợp lệ. START kế thừa ảnh check-in, PAUSE có lý do. E18: payload CareLogCreate + anh tùy chọn, phải có nội dung hoặc ảnh. E35: payload ReviewCreate + anh[] tùy chọn. E45: payload RefundConfirm + file bằng chứng nếu cần, không nhận arbitrary object path.

Đề xuất JPEG/PNG/WebP <=5MiB/file, <=10file/request; validate signature/decode, server sinh đường dẫn. File upload ngoài SQL transaction; kiểm tra lại permission/state trước commit metadata. File orphan vẫn private và được dọn; không giữ SQL lock khi chờ upload/xóa.

Booking và Tracking dùng projection Public-safe: không password/JWT, object path, tên đăng nhập, ghi chú nội bộ, audit/override nội bộ hay danh sách đơn khác. CareLog chỉ nội dung được phép xem của đúng booking. Deposit/Refund không lộ tài khoản ngân hàng hoặc chứng từ có dữ liệu nhạy cảm; response chỉ tham chiếu hiển thị đã được che phù hợp. Catalog không có dữ liệu khách. Internal customer lookup exact SĐT, redact query khỏi log. Overview.doanhThu chỉ Admin, người khác null.

## 5. Guard và HTTP lỗi theo nhóm

| Operation | Guard và lỗi nghiệp vụ cụ thể |
|---|---|
| E03–05 | Ngày nghỉ nhận/trả, nhân sự APPROVED đủ quyền care, hai trần pet/phút, phòng từng đêm; không đủ 409 CAPACITY_EXCEEDED. Proof thiếu khi yêu cầu 403; giá/state/tracking client gửi 400. Booking và mọi con commit nguyên tử; retry requestId đã commit đọc kết quả trước kiểm tra proof đã dùng/hết hạn; email ghi outbox trong cùng transaction, success kèm emailDelivery QUEUED (lỗi SMTP do worker thử lại bất đồng bộ). Bổ sung 28/12/2026: E05 không phải thu cọc thì tạo thẳng CONFIRMED, người tạo là người duyệt; E05 có cọc và mọi đơn E04 vẫn PENDING. |
| E08/09/35 | Xác minh lại pair từng request, không dùng bookingId bỏ xác minh; sai 404 TRACKING_NOT_FOUND, bị khóa 429. E09 chỉ >=2h trước ca, trước mọi check-in. E35 COMPLETED trong 30 ngày, một lần, source đúng đơn; trùng 409 REVIEW_EXISTS. |
| E11/12/13 | Cọc đủ nếu yêu cầu mới duyệt; từ chối chỉ PENDING; no-show sau cuối ca+30 phút, chưa nhận, không liên hệ. Hủy muộn <2h Admin-only dù có BOOKING_APPROVE. Dời chỉ PENDING/CONFIRMED trước mọi check-in; hợp nhất khóa tài nguyên, lỗi giữ lịch cũ. |
| E15/16 | Pet NOT_ARRIVED trong đơn CONFIRMED hoặc IN_PROGRESS do pet khác; chưa invoice hiệu lực. Assignment có ca APPROVED hiện tại; 409 ASSIGNMENT_UNAVAILABLE. Size thực tế theo biên hiện hành, giá theo bảng snapshot đã cam kết; SIZE_THUC_TE cần xác nhận, THU_GON cần nội dung; không đồng thuận chưa check-in. Giấy hợp lệ khi policy snapshot yêu cầu, actor server. |
| E17/18/61 | Assignment hiện tại + ca phù hợp; Admin override actor. PAUSED chỉ RESUME; READY cần phần việc xong và ảnh/ngoại lệ. Thành phần hoàn tất tạo dấu thời điểm, không giả hoàn tất cả combo. 403 khi actor sai, 409 khi state sai. |
| E19/48/49 | Bình thường invoice PAID rồi mới DONE; E48 Admin thực hiện duyệt+bàn giao READY trong cùng transaction và còn pet thật sau thao tác. Chặn hai request nhận hết. E49 chỉ pet CANCELLED, ghi traLaiAt sau kiểm tra quyết toán/ngoại lệ hợp lệ; không đổi DONE. |
| E20/21/22 | Chưa invoice hiệu lực, pet chưa DONE; Spa thêm ở WAITING/IN_PROGRESS/PAUSED, dùng size chốt; giữ cả phút và suất ca thực hiện. CANCEL cần PET_CANCEL_LINE/Admin theo nhánh và phần việc chưa hoàn tất; không hủy phần đã làm để nhả lại phút. COMPLETE cần care. Phí gỡ rối phải có tình trạng lông đánh dấu cho phép phụ phí gỡ rối (mặc định ROI_NANG) hoặc ảnh chứng minh. |
| E23/25 | Một invoice hiệu lực; pet không hủy READY/DONE và pet hủy đã quyết toán. Toàn pet hủy vẫn invoice phần đã làm. Invoice không rỗng; zero due được cọc bao phủ vẫn invoice/PAID có xác nhận phân bổ. Thu hồi chỉ UNPAID; giữ lines, ẩn QR; bản mới maHoaDon mới và thayTheHoaDon. |
| E26 | soTienThucNhan-soTienDaTraLai đúng conPhaiTra; cọc phân bổ hợp lệ, tiền thừa đã trả có dấu vết. Sai 409 AMOUNT_MISMATCH, giữ UNPAID. Chỉ PAID, không DONE. Retry không thu lại; không giao dịch thu 0 khi cọc đã đủ. |
| E27 | STAFF chỉ xem lịch của chính mình và không được truyền maNhanVien, kể cả ID chính mình (403 FORBIDDEN); ADMIN được dùng filter này. Khoảng ngày tối đa 90 ngày tính cả hai đầu; đảo/vượt khoảng trả 400 INVALID_DATE_RANGE; thiếu/sai format trả 400 VALIDATION_FAILED. |
| E28/29/54/55 | Chỉ E28 bắt buộc ngày đăng ký thuộc đợt đang mở (moAt <= now <= dongAt). E54 tạo đợt độc lập; E29/E55 cho phép Admin duyệt/điều chuyển sau deadline theo UC50. Không chồng ca; APPROVED là công bố. Đổi ca đã duyệt chỉ Admin có lý do; không phá assignment hoặc giảm phút dưới cam kết. |
| E54 (chi tiết) | Mốc moAt/dongAt được chuẩn hóa UTC theo độ chính xác microsecond lưu trữ trước khi kiểm tra khoảng, fingerprint và trả snapshot. Khoảng chuẩn hóa có moAt >= dongAt trả 400 VALIDATION_FAILED; không để lỗi constraint thành 500. |
| E29 (chi tiết) | Chỉ quyết định bản ghi PENDING; state khác trả 409 INVALID_TRANSITION, trừ replay hợp lệ. APPROVE/REJECT đều lưu người và thời điểm quyết định; REJECT ghi REJECTED, lý do tùy chọn lưu audit, không tạo slot và không ghi vào lý do điều chuyển. |
| E55 (chi tiết) | State không phải APPROVED, trùng/chồng ca đích hoặc assignment nguồn đang được bảo vệ trả 409 INVALID_TRANSITION; giảm công suất dưới cam kết trả 409 CAPACITY_EXCEEDED. Key replay cùng dữ liệu trả 200 snapshot; khác dữ liệu/target trả 409 IDEMPOTENCY_CONFLICT theo quy tắc chung. Không dùng ASSIGNMENT_UNAVAILABLE cho guard rút ca này. |
| E30–34/56/57 | Giá đủ 4 size, combo đúng thành phần, khoảng size chuẩn, không giảm công suất dưới reservation. Giá/policy mới không đổi snapshot đơn cũ. Ngày nghỉ đóng nhận/trả mới, giữ trực Hotel đang ở. cocHotel=true yêu cầu giuCho=true. |
| E39/40/41 | Email OTP mới chỉ BOOKING, EXISTING_PETS phải email master đúng hồ sơ. Không tìm thấy vẫn E39 trả challenge giả/thông báo chung, không tiết lộ master. Wrong OTP 400; hết hạn/rate 429 hoặc 400 OTP_INVALID không tiết lộ hồ sơ. Proof TTL/scope kiểm tra server, dùng cho lookup chỉ đúng hồ sơ; booking tiêu thụ proof một lần và gắn requestId. E39 gửi mail qua outbox M1 (loai `OTP_CHALLENGE`) trong cùng transaction nên 202 không phụ thuộc SMTP; replay cùng requestId+dữ liệu trả 200 bản đã ghi (`hetHanAt` = hạn challenge, `guiLaiSau` = giá trị đã ghi) và không gửi lại. Khi `otpEmail` không bật (tắt/thiếu/hỏng cấu hình): E39 trả 202 challenge giả không gửi mail, E40/E41 trả lỗi OTP chung, E04 từ chối `petProof` (`PROOF_SCOPE_INVALID`). |
| E42–46 | Nhân viên đối soát thực nhận; thiếu không đổi deadline, đủ trước hạn mới đáp ứng; hết hạn không hồi sinh đơn. Tiền muộn vẫn ghi thực nhận và tạo nghĩa vụ hoàn. Khoản dành hoàn gồm CHO_HOAN; không khấu trừ/giữ/hoàn vượt thực nhận; sai 409 AMOUNT_MISMATCH. E45 chỉ Admin sau thực trả, không trả lại lần nữa khi retry. |
| E47 | Admin, chưa invoice hiệu lực, chưa nhận sớm; soDemDaO và thành phần đã làm phải khớp bằng chứng/server, không tin giá client. Tính giá lẻ snapshot cho combo dở, Hotel đêm đã ở; nhả phần chưa dùng, giữ dấu pet đang ở thực tế. |
| E50/51 | Resend chỉ email snapshot các đơn chưa kết thúc theo D19; luôn 202 cùng message, không trả mã/list. Mất mã đơn hủy còn hoàn thì quầy hỗ trợ. Unlock Admin reset scope cụ thể, audit; không bypass pair. |
| E52 | Admin-only; ngoại lệ ảnh gắn pet/lý do trong audit. |
| E53/E60 | Active ADMIN + explicit PERMISSION_MANAGE từ DB, ADMIN thiếu grant/STAFF có grant vẫn403. Chặn tự sửa403; E53 không cấp MỚI một trong8 grant Admin-only cho STAFF (403), nhưng grant legacy STAFF đang giữ được giữ nguyên hoặc gỡ (Tech Lead duyệt 18/12/2026, P1-03); target inactive409 INVALID_TRANSITION, giữ >=1 active ADMIN có PERMISSION_MANAGE. E60 giữ grant, không auto-grant khi nâng role; hạ role còn một trong8 grant Admin-only409. Không mở CRUD account/reset password; request kế tiếp dùng role/grant DB mới, giữ các ADMIN overrides ngoài P1. |
| E58/59 | Đổi vaccine đơn cũ có lý do và xác nhận thông báo; không sửa snapshot lịch sử invoice/giá. Miễn phí đón trễ sau PAID ghi audit, không tạo invoice phụ hoặc thu thêm. |

**Catalog/E32 — correction đã duyệt 12/12/2026:** Combo active có ít nhất một thành phần, tất cả tồn tại/active và giá đủ 4 size. E31a/E31b tạo/đổi/bật active vi phạm ⇒400 VALIDATION_FAILED (`maDichVu`), kể cả PATCH chỉ bật lại. Draft inactive được chứa service inactive. E30b tắt service thuộc combo active ⇒409 INVALID_TRANSITION; Admin sửa/tắt combo trước, không cascade/drop thành phần/đổi giá. Ghi cấu hình liên quan serialize trước đọc target: hai E31b hợp lệ với requestId độc lập đều 200, tập cuối đúng một tập yêu cầu, mỗi request một audit và replay snapshot riêng. Cuộc đua tắt service với tạo/bật/thay thành phần giữ invariant theo thứ tự commit. Audit read-only phát hiện combo sai cũ; xử lý qua E31b hoặc giữ luồng bán liên quan chưa mở, không sửa booking/snapshot cũ.

E32 áp biên mới cho pet chưa check-in kể cả booking cũ; không tự sửa size cam kết, bảng giá snapshot, pet đã check-in hoặc invoice cũ/PAID. Chênh giá/dịch vụ lúc check-in cần quyết định/xác nhận hiện hành; SIZE_THUC_TE lấy giá size trong snapshot, THU_GON giữ giá cam kết. Không thêm lịch sử biên cân; fallback legacy thiếu/hỏng snapshot chưa được đổi chính sách. Chi tiết: [amendment đã duyệt](../superpowers/specs/2026-12-12-sprint3-integration-corrections-design.md).

E14 `phutTrongCa`, E69 `phutDichVu` loại HUY; mẫu số `tyLeDungHan` dùng phút sau lọc, null khi không còn pet có phút Spa hợp lệ. Không đổi chỉ số pet/ca/công thức điểm.
**Clarification Scheduling Task 11 (GitHub #48) — được người dùng duyệt 2026-11-24:** Phân biệt thời hạn nhân viên đăng ký (E28) với thao tác Admin chốt/điều chuyển lịch (E29/E55); không yêu cầu một đợt đang mở để tạo E54. Không đổi route, DTO, schema hoặc thêm bước publish. Thiết kế chi tiết: [Issue #24](../superpowers/specs/2026-11-23-issue-24-shift-scheduling-design.md).

### 5.1. Amendment F0 · Final Business Completion · 20/12/2026

Baseline 0682c92. Các dòng dưới bổ sung hoặc thay thế đúng phần tương ứng của §2–5 khi module ghi trong dòng được bật. Giữ envelope, quyền, format và guard khác. Không cấp mã E hoặc cộng route dự kiến vào số đã bàn giao. Xem [quyết định nghiệp vụ §9](../requirements/scope-and-decisions.md#final-business).

**Hiệu lực ở F0**

- E04/E08/E09 loại toàn bộ log CARE_EARLY_PROOF trước khi ký ảnh. Không trả field nội bộ mới, audit, risk hay ghi chú sức khỏe/dị ứng kể cả null. E05 và E11–13 giữ response hiện hành (E10a/E10b mở rộng bằng kiểu riêng theo mục 27/12/2026). Không thêm laPhatSinh vào OrderService chung.
- E49 bỏ flag và false không lý do dùng cùng fingerprint cũ. Nếu có lý do, fingerprint gồm flag và lý do đã trim. Không nhận field lạ hoặc null. True cần đăng nhập, PET_HANDOVER hiện hành và Admin, thiếu quyền 403, thiếu hoặc sai lý do 400. Yêu cầu hợp lệ vẫn trả 409 INVALID_TRANSITION trước replay và không ghi đến B2. Không trả snapshot false cho true.
- Adapter E26 chuyển nguyên nganHang khi được cung cấp. Chưa gửi từ UI. F0 từ chối 400 nếu gửi nganHang ở E26, lyDoXacMinh ở E15, xacNhanHoanTatSom=true hoặc maNgoaiLeAnh ở E18 để tránh bỏ qua ý định mới. E18 false tương đương bỏ cờ. Chỉ gỡ chặn cùng validation, fingerprint và lưu dữ liệu của module tương ứng. Khi lệch version, dừng thao tác, tải lại, không tự bỏ field để retry.

**Giao diện đã chốt cho các module tiếp theo**

I = /api/internal. Dấu ? ở input cho phép bỏ field, không nhận null. Các field output ghi nullable phải hiện diện khi chưa có giá trị. Quyền và scope hiện tại được kiểm trước replay, kể cả sau chờ khóa hoặc conflict. Cùng actor, operation, target, requestId và fingerprint chuẩn hóa trả snapshot 200. Đổi payload cùng key trả 409 IDEMPOTENCY_CONFLICT. Mutation trên cùng đơn khóa booking trước đọc lại, ghi dữ liệu, audit và snapshot trong cùng transaction.

| Module | Giao diện và giới hạn |
|---|---|
| A1 · E09/12/13 | Còn phí hiệu lực chặn đóng trước nhận, xử lý E22c trước, kể cả E47 cuối. STAFF_REJECTED chỉ trên PENDING (dù chưa nhận cọc, nhận thiếu hay đã nhận đủ), không áp phạt hủy muộn, hoàn toàn bộ thực nhận kể cả sát giờ (không tạo lệnh hoàn 0 đồng khi chưa nhận cọc; chỉ Admin xác nhận đã hoàn sau thực chi). E13 có Hotel hoặc Spa nhiều ca không ánh xạ được trả 409 INVALID_TRANSITION, thiếu phút/suất trả 409 CAPACITY_EXCEEDED. |
| A2 · E14–16 | Gợi ý phải được kiểm lại khi gán, kể cả Admin. Ca APPROVED hiện tại, sai trả 409 ASSIGNMENT_UNAVAILABLE. E15 Checkin thêm lyDoXacMinh?:text(1..1000), bắt buộc cùng xacNhanGiayHopLe=true khi thiếu hạn. Sai pet, ngày tiêm tương lai, hết hạn không được override. E16 đổi người kể cả READY trước khóa, không tự PAUSE, vô hiệu proof. |
| A3 · GET I/hotel-stays | BOOKING_APPROVE, nhom bắt buộc DANG_O/NHAN_HOM_NAY/TRA_HOM_NAY/QUA_HAN. Chỉ dùng trang ≥1 mặc định 1, kichThuocTrang 1–100 mặc định 20 thay page/pageSize. Sai nhóm/biên 400. 200 PageHotelStay theo PageX, vượt cuối items rỗng, giữ tongSo. Item gồm maDon:id, maChiTietDon:id, tenThuCung:text, tenLoaiPhong:text, ngayNhan:date, ngayTra:date, checkInAt:instant nullable, trangThai:PetState, tenNhanVienPhuTrach:text nullable, choTraLai:bool, quaHan:bool, tenKhachHang:text (`DonDatLich.TenNguoiDat`), soDienThoai:text (`DonDatLich.SoDienThoaiSnapshot`). Lọc trước phân trang, quá hạn trước rồi ngayTra và maChiTietDon tăng. |
| A3 · E10a/E10b | E10a trả `InternalPageBooking` với `items:InternalBookingListItem[]`, từng bé là `InternalBookingListPet` thêm `loaiPet:CHO/MEO`, `sizeDuKien:Size` (đều nullable; `sizeDuKien` null khi đã check-in hoặc không xác định được size từ nguồn nào), không chứa dị ứng. E10b trả `InternalBookingDetailResponse` giữ field Booking nội bộ, thêm `choPhepGhiNhanTienMuon:bool` cấp đơn, false nếu không cọc. `thuCung` dùng `InternalBookingPet` giữ field `BookingPet`, thêm `soDemChot:int ≥0`, `checkInAt:instant`, `maBangChungSanSang:id`, `loaiPet:CHO/MEO`, `sizeDuKien:Size`, `ghiChuDiUng:text` (hồ sơ `ThuCung.GhiChuDiUng`), `ghiChuDiUngTheoDon:text` (ghi chú trong `ChinhSachSnapshot` đã trim; `null` khi rỗng hoặc trùng `ghiChuDiUng` không phân biệt hoa thường sau trim) đều nullable; vẫn không trả `ghiChuSucKhoe`. Chỉ trả ID proof còn hiệu lực theo C1. |
| C1 · E38 | Giữ field CareTaskBookingPet cũ kể cả trackingCode và giaChot trong payload. Thêm ghiChuDiUng:text, ghiChuSucKhoe:text, ngayTraHotel:date đều nullable. Giới hạn note theo grant và assignment trước projection và ký ảnh, kể cả Admin. Cả E38 và E10b dùng dichVu:InternalOrderService[] giữ field OrderService và thêm laPhatSinh:bool bắt buộc. Thiếu cờ phải đọc lại. |
| C1 · E17/18/52 | E17 READY thường chặn Hotel trước ngày trả. E18 multipart CareLogCreate thêm xacNhanHoanTatSom?:bool mặc định false, maNgoaiLeAnh?:id chỉ khi true. True cần PHOTO_UPLOAD + CARE_UPDATE, đúng KTV đang trực, Hotel IN_PROGRESS trước ngày trả, chưa khóa. Kiểm combo và phát sinh đã xong, ghi hoàn tất Spa lẻ gốc cùng log CARE_EARLY_PROOF, vẫn IN_PROGRESS. **24/12:** không hoàn tất mọi dòng nữa, chỉ dòng trong maDichVuDaLam; combo chưa bắt đầu và phát sinh còn chờ không chặn, xem [§5.2](#amendment-24-12). Cần ảnh anh mới hoặc E52 đúng pet còn hiệu lực và ghi chú server khi miễn. Thiếu cả hai 400. Fingerprint gồm cờ, ID miễn và hash file. 201 CareLog. E52 hiện trả 200, C1 chuyển lần đầu sang 201, replay 200. |
| C1 · POST I/booking-pets/{id}/early-ready | CHECKIN_PERFORM + BOOKING_APPROVE, Reason + maNhatKy:id → 200 BookingPet. Kiểm lại trạng thái, công việc, file hoặc E52, người đang gán và proof mới nhất. Đổi người kể cả đổi lại hoặc sửa việc sau log làm stale, trả 409. Ghi READY, ReadyAt và audit, không giao. **24/12:** thêm maDichVuBo, bỏ tiền buổi chưa làm và giữ tiền phòng, xem [§5.2](#amendment-24-12). Không chứng minh được thứ tự mutation và liên kết thì khóa nhánh này. |
| B1 · E42/43 | E43 PageDeposit dùng item DepositListItemDto = Deposit + choPhepGhiNhanTienMuon:bool + trackingCode:text (bổ sung 28/12/2026, để quầy đối chiếu đơn). E42 vẫn trả Deposit, đọc lại eligibility dưới khóa sau xử lý hết hạn. Dùng cùng quy tắc §9 với E10b, không dựa vào cờ client. |
| B1/B3 · E42/26 | Collect thêm nganHang?:text(1..100). BANK_TRANSFER bắt buộc ngân hàng và mã text(1..150) là maGiaoDich ở E42, thamChieu ở E26. Trim, uppercase invariant, giữ số 0 đầu, kiểm độ dài, sai 400. Replay trước kiểm trùng. Khi đã chứng minh unique nguyên tử trên cả hai nguồn, trùng khác key trả 409 INVALID_TRANSITION thay đề xuất DUPLICATE_TRANSACTION. Trước đó đối soát thủ công. CASH giữ quy tắc cũ. |
| B1 · E44/45 | Tạo từng lệnh trong dư khả dụng. Xác nhận đúng ID CHO_HOAN sau thực chi. E45 giữ JSON khi đủ điều kiện hoặc multipart payload + bangChung, file quá 5 MiB trả 400 VALIDATION_FAILED. |
| B2 · E47–49 | E47 sau nhận Hotel cần Admin xác nhận tiệm buộc dừng có lý do, kiểm số nửa đêm VN đã qua tối đa soDemChot, sai 409. Đơn 0 đêm, phụ thu và chăm sóc riêng theo [§5.2](#amendment-24-12). E47/E48 cùng khóa và giữ pet khả dụng cuối sau giao riêng. E49 true hợp lệ mới ghi traLaiAt một lần, audit actor, pet, đơn, lý do, cờ, dư nợ và thời điểm, giữ CANCELLED và invoice. |
| B3 · E20/23/25, C1 · E21 | Mua thêm lần riêng sau xác nhận và kiểm công suất. E21 CANCEL chỉ thao tác dòng phát sinh hợp lệ, COMPLETE thêm dòng lẻ gốc theo [§5.2](#amendment-24-12). E23 xác nhận phân bổ trước khóa, đủ cọc tự PAID không tạo receipt 0. Toàn hủy còn phí dương vẫn lập, không lập rỗng. E25 giữ snapshot REVOKED, lần lập mới tính lại. |
| D2 · hai route đã có | GET I/shift-windows với SCHEDULE_REGISTER → 200 ShiftWindow[]. POST I/shift-registrations/{id}/cancel với Command + lyDo?:text không trắng → 200 ShiftRegistration snapshot trước xóa. Self SCHEDULE_REGISTER hoặc Admin SCHEDULE_APPROVE. Khóa theo chủ đăng ký. Kiểm actor, owner và target từ audit SHIFT_CANCEL sau xóa, mất quyền 403, không có target/lịch sử trong scope 404. Không thêm state CANCELLED. |

<a id="amendment-24-12"></a>
### 5.2. Amendment đặt lịch Hotel và Spa · 24/12/2026

Người dùng đã duyệt nghiệp vụ. Nguồn: [spec 24/12](../superpowers/specs/2026-12-24-hotel-spa-booking-amendment-design.md) và [scope §10](../requirements/scope-and-decisions.md#hotel-spa-2412). **Planned, chưa có trong code** (riêng ba cột dữ liệu của phần G đã có từ G0). Mỗi dòng có hiệu lực khi module ghi trong dòng được bật. Khi khác §2–5.1 thì theo mục này. Không cộng route mới vào số operation đã bàn giao.

- **Phần C1** đã chốt, TV3 làm theo được ngay.
- **Phần G** đã chốt hành vi. Tên field và đường dẫn dưới đây khóa theo G0 (migration `AmendHotelDayStay`). Đổi tên sau mốc này phải duyệt lại.

**Phần C1 · đánh dấu từng buổi và đón sớm**

| Giao diện | Quy tắc |
|---|---|
| E18 `CareLogCreate` | Thêm `maDichVuDaLam?:id[]`, là `maDichVuTrongDon`. Bắt buộc có khi `xacNhanHoanTatSom=true`, mảng rỗng hợp lệ. Gửi khi cờ false, ID lạ, trùng hoặc của bé khác: 400. Chỉ nhận dòng lẻ gốc đang chờ, ca không ở tương lai. Dòng không còn chờ: 409. Chỉ các dòng này thành `HOAN_TAT`, buổi khác giữ trạng thái chờ và không chặn. |
| POST I/booking-pets/{id}/early-ready | Body `requestId, lyDo, maNhatKy:id, maDichVuBo:id[]`. Bắt buộc có `maDichVuBo`, mảng rỗng khi không bỏ gì. Phải trùng khớp tập dòng còn chờ (lẻ gốc, phát sinh, combo chưa bắt đầu) lúc server đã khóa. Lệch: 409, không ghi gì. |
| early-ready thành công | Một transaction: dòng bị bỏ thành `HUY` kèm lý do và giờ, trả suất và phút của ca, tính lại tổng, READY, audit. Giữ tiền phòng, phụ thu ca trả và chăm sóc riêng. Một email sau commit. Replay cùng key không trả chỗ lần hai. |
| Guard chung của hai lệnh | Bé phải `IN_PROGRESS`. Combo đã làm một phần hoặc còn hóa đơn hiệu lực: 409. Ở ngày trả hoặc sau đó vẫn dùng được khi còn buổi chưa làm, không còn buổi nào thì 409 và dùng READY thường. Tiệm lỡ buổi cũng bỏ qua luồng này, kèm lý do. |
| Bằng chứng | Ghi tập buổi còn chờ lúc E18. Thay đổi dịch vụ sau đó làm bằng chứng mất hiệu lực, trừ việc bỏ buổi trong chính lệnh early-ready. |
| Fingerprint | E18 thêm `maDichVuDaLam` đã sắp thứ tự. early-ready gồm `maNhatKy`, `lyDo`, `maDichVuBo` đã sắp thứ tự. |
| E21 | `COMPLETE` nhận thêm dòng lẻ gốc khi bé `IN_PROGRESS`, ca của buổi đã bắt đầu, KTV đúng phân công. Combo gốc: 409, dùng E61. `CANCEL` vẫn chỉ cho dòng phát sinh. |
| E17 READY | Chỉ tự hoàn tất dòng lẻ gốc thuộc ca hiện tại. Dòng chờ ở ca khác: 409 và nêu tên buổi. Bé không có Hotel và mọi dòng cùng một ca giữ hành vi cũ, kể cả bấm trễ. |
| E10b, E38 | `InternalOrderService` thêm `ngay:date` và `tenCa:text` của buổi. `trangThai` giữ như `OrderService`. |

**Phần G · đặt lịch, giá và lịch phòng**

| Giao diện | Quy tắc |
|---|---|
| E03 `AvailabilityQuery`, E04/E05 `BookingCreate` | Thêm `maKhungGioTra?:id`. Có Hotel mới dùng. Không gửi thì chạy như trước: ngày trả phải sau ngày nhận, không tính phụ thu ca trả. |
| Cùng ngày | Có `maKhungGioTra` thì `ngayTra` được bằng ngày nhận, ca trả bằng hoặc sau ca nhận, sai: 400. Đơn 0 đêm giữ 1 suất phòng của ngày đó. |
| E04/E05 `PetSelection` | Thêm `chamSocRieng?:PrivateCare`, chỉ cho bé có Hotel. `PrivateCare` = `viec:(UONG_THUOC/AN_RIENG/DAO_CHOI/THEO_DOI_SAT)[1..4]` không trùng; `ghiChuThuoc?:text(1..500)`, bắt buộc ghi tên thuốc và liều khi có `UONG_THUOC`. Client không gửi giá. |
| Ngày nghỉ và người trực | Ngày nhận hoặc ngày trả là ngày nghỉ: từ chối như hiện hành. Ngày nghỉ giữa kỳ vẫn ở được, không xếp Spa. Đơn không có Spa ở ca nhận không cần KTV trực ca đó, ca vẫn phải đang mở. |
| Nhiều buổi Spa | Mỗi buổi là một `ServiceSelection` có `maKhungGio` riêng, nằm từ ca nhận tới ca trả. Hai buổi của gói lặp cách nhau 1–7 ngày. Combo và tắm lẻ của cùng bé không cùng ngày. Sai: 400, không lưu đơn. |
| Hết chỗ | E04/E05 trả 409 `CAPACITY_EXCEEDED`, `errors[]` nêu ca hoặc đêm thiếu. E03 giữ 200 với `coTheDat=false`, `lyDo` nêu ca hoặc đêm thiếu. Một buổi hết chỗ thì cả đơn không lưu. |
| Giá, chốt lúc đặt | Phòng = giá đêm × số đêm, 0 đêm là 50% giá đêm một lần. Phụ thu 50% giá đêm khi ca trả bắt đầu từ 12:00, không áp cho 0 đêm. Chăm sóc riêng = 50.000 × max(1, số đêm) mỗi bé. Cọc 30% trên tổng gồm cả các khoản này. |
| E23/E25 | Chăm sóc riêng và phụ thu ca trả là dòng `loaiKhoan=HOTEL` có tên riêng. Đơn 0 đêm: 1 × 50% giá đêm. Dòng `HUY` không vào hóa đơn. |
| E47 sau nhận | Tiệm buộc dừng, Admin duyệt: phòng và chăm sóc riêng theo `soDemDaO`, bỏ phụ thu ca trả, Spa theo phần đã làm. Đơn nhiều đêm dừng trước nửa đêm đầu: phòng và chăm sóc riêng 0 đ. Đơn 0 đêm đã nhận: vẫn 50% giá đêm và chăm sóc riêng một lần. Hủy trước nhận: 0 đ. |
| GET /api/stay-availability | Public. Query `tuNgay:date; denNgay:date`, `tuNgay<=denNgay`, từ hôm nay đến +90 ngày như E64. 200 `StayDay[]`. `StayDay` = `ngay:date; ngayNghi:bool; ca:StayShift[]; phong:RoomAvailability[]`. `StayShift` = `BookingShiftOption` của E64 thêm `slotConLai:int; phutConLai:int`, ca chưa mở slot trả 0. Không trả tên khách, tên bé, ghi chú. |
| GET I/room-calendar | BOOKING_APPROVE. Query `tuNgay:date; denNgay:date`, tối đa 90 ngày. 200 `RoomCalendarCell[]` = `maLoaiPhong:id; tenPhong:text; ngay:date; tongSuat:int; suatConLai:int; dangGiu:{maDon:id; maChiTietDon:id; tenThuCung:text}[]`. Cùng phép đếm với lúc tạo đơn, gồm đơn gửi trong ngày. |
| E08, E10a, E10b, E38 | `Booking` thêm `maKhungGioTra`, `tenCaTra` nullable. `BookingPet` thêm `chamSocRieng` nullable gồm `viec` và `phiMoiDem`. E08 còn trả `ngay`, `tenCa` của từng buổi. `ghiChuThuoc` chỉ có ở API nội bộ, E38 theo assignment và grant như ghi chú sức khỏe. Bổ sung 27/12/2026: `loaiPet` và `sizeDuKien` có ở E10a/E10b; `ghiChuDiUng` và `ghiChuDiUngTheoDon` có ở E10b (người có `BOOKING_APPROVE`), không có ở E10a. API công khai (E04/E08/E09) và E05/E11–E13 không có các property này, kể cả null. |
| E13 | Vẫn chặn đơn có Hotel. |
| Lưu trữ (G0) | `maKhungGioTra` → `don_dat_lich.ca_tra_id`, là id của `khung_gio_dat_lich`. `phiMoiDem` → `chi_tiet_don.phi_cham_soc_moi_dem`. `viec`, `ghiChuThuoc` → object jsonb `chi_tiet_don.viec_cham_soc` cùng tên key. Cả ba nullable; null là đơn cũ hoặc không chọn, không backfill. `ghiChuThuoc` nằm chung cột với `viec` nên không trả nguyên cột ra API công khai. |

Chưa mở phần đặt lịch G1 cho người dùng khi G2b chưa ghép, vì hóa đơn còn từ chối đơn 0 đêm.

## 6. Ví dụ và quy tắc ánh xạ

Ví dụ response lỗi: {"success":false,"data":null,"message":"Không đủ công suất ca đã chọn.","errorCode":"CAPACITY_EXCEEDED","errors":[],"traceId":"server-generated"}.

Ví dụ Tracking request: {"soDienThoai":"0912345678","trackingCode":"TRK-8X2A"}. Mã 8 ký tự theo SRS; server sinh ngẫu nhiên, unique, không suy ra từ ID/SĐT.

DB can_nang_chot -> JSON canNangChot; size_chot ->sizeChot; so_dien_thoai ->soDienThoai; don_dat_lich.id ->maDon; chi_tiet_don.id ->maChiTietDon; hoa_don.id ->maHoaDon, mã hiển thị ->soHoaDon. Không đổi CT thành chứng từ; ct_hoa_don là chi tiết hóa đơn snapshot.

QR chỉ invoice UNPAID hiệu lực và conPhaiTra>0; nội dung mã đơn/mã invoice, không SĐT/email. Deposit QR chỉ yêu cầu còn hiệu lực; hết hạn ẩn và hướng dẫn quầy, không tự xác nhận. Không Public command PAID/DA_HOAN.

## 7. Cửa khóa

**Theo dõi amendment Sprint 3:** E67–E68 có implementation R1 và E69 có implementation A2 (đã triển khai đủ 3 operation Wave 1); E65/E66 có implementation S3-O1 (mục 3.4); E70/E71 đã có code (B1/B2) và E72 đã có code (B5, PR không đổi tổng operation; TV1 cộng +1 bằng commit riêng). S3-N2 đã thay M2-14 (SMTP đồng bộ → outbox) và các dòng `emailDelivery` thành `QUEUED|SENT|FAILED` theo D21. Tổng operation do TV1 cập nhật bằng commit riêng trên nhánh tích hợp sau mỗi đợt merge theo Quy ước của Plan: 71 → 74 trong Wave 1, +2 khi có E70/E71, +1 khi có E72, +2 khi có E65/E66. S3-00 không cộng route planned vào số operation đã bàn giao.

**Amendment được người dùng duyệt 2026-11-23 — Phase 2 Spa UI:** E64 Public đọc ca/slot, không ghi DB; active ca left join slot đúng ngày, nghỉ/đóng/missing slot không nhận khách. Không trả counters/employee/private data; E03/E04 vẫn quyết định sức chứa. Ngày ngoài khoảng hoặc sai format: 400 VALIDATION_FAILED; hạ tầng: 503 TEMPORARY_FAILURE. Sort gioBatDau rồi maCa.

**Amendment được nhóm duyệt 2026-12-16 — S3-C3 E37:** E37 dùng OverviewQuery thay DateQuery, cho phép vắng đồng thời hai key để mặc định hôm nay; route, quyền BOOKING_APPROVE và field Overview giữ nguyên. Không gọi KPI, không cần REPORT_READ, không áp quy tắc 92 ngày của ReportPeriodQuery. Admin thiếu grant vẫn 403; role và grant đọc lại từ DB mỗi request. Lỗi hạ tầng: 503 TEMPORARY_FAILURE. Spec: `docs/superpowers/specs/2026-12-16-sprint3-c3-overview-design.md`.

E62 đưa lên Sprint 2, chỉ trả FUR_CONDITIONS active theo schema FurConditionItem; không seed khi GET; thiếu/hỏng config: 503 TEMPORARY_FAILURE. E38 đưa lên Sprint 2, CARE_UPDATE; STAFF chỉ current assignment, ADMIN theo scope. Chỉ booking IN_PROGRESS và pet WAITING/IN_PROGRESS/PAUSED/READY. E38 dùng BookingQuery nhưng trangThai là PetState trong bốn mã này; date filters là ngày nhận booking, absent không lọc ngày; from<=to và khoảng tối đa 90 ngày. Count sau authorization, page default 20/max100; sort batDauDuKien rồi maChiTietDon. Media private ký sau filter/page. Không nhận maNhanVien để STAFF tự mở scope; permission/state errors theo mục1.

Ledger bàn giao amendment tại S3-W1 (từ 9f98304): 71 baseline + E67 + E68 + E69 = **74** (đạt mốc Wave 1; 79 hàng gồm 5 placeholder Wave 2/3 E65, E66, E70, E71, E72 không phải 79 operation runtime). E30a/b, E31a/b, E32 nằm trong baseline, không cộng lại 5. Runtime cần đối chiếu source/evidence, không suy từ ledger.

Registry baseline có **71 operation riêng biệt** sau E64: Sprint1=15, Sprint2=32, Sprint3=24. Con số68 bên dưới là baseline lịch sử M2-15; E62/E63 đã có trong registry nhưng bị bỏ sót ở tổng cũ (registry trước E64 có70). Amendment này chuẩn hóa số đếm và không đổi schema33bảng. Spec: `docs/superpowers/specs/2026-11-23-issue-26-phase2-spa-ui-design.md` đã duyệt.

68 operations thuộc baseline được nhóm trưởng duyệt, không chứng minh endpoints đã tồn tại. Route bổ sung E39–61, E03 POST và ngữ nghĩa E32 đã được chấp nhận trong M2-15. Các tên DTO mới là quyết định thiết kế đã duyệt, không phải tên được suy diễn là có sẵn trong SRS.

Tracking khóa từ lần sai thứ 5 theo checklist mới nhất. NFR <500ms đo xử lý API/DB sau khi nhận đủ request; truyền file đo riêng và gửi email qua outbox theo D21 (thay thế M2-14), `emailDelivery` bắt đầu ở `QUEUED` và được worker cập nhật sang `SENT`/`FAILED`. Gói đã được duyệt và khóa theo M2-15; kiểm chứng OpenAPI/contract tests khi triển khai, không tự thay đổi route/DTO/status. Không chạy xUnit/Vitest cho bản tài liệu, không tuyên bố concurrency/latency đã kiểm chứng.

**Amendment S3-C4a — E30r/E34d (chờ Tech Lead duyệt):** hai endpoint chỉ đọc cho màn Admin C4, không đổi schema. E30r cùng shape Catalog của E02 nhưng trả cả dịch vụ/combo/loại phòng `dangHoatDong=false`; `combo[].thanhPhan` giữ cả thành phần đã tắt; sắp theo id; E02 giữ nguyên chỉ trả mục đang hoạt động. E34d trả Slot[] theo AdminSlotQuery. Lỗi hạ tầng: 503 TEMPORARY_FAILURE. Spec: `docs/superpowers/specs/2026-12-17-sprint3-c4-admin-ui-design.md`.

**Amendment S3-UX Q-1 — chính sách cọc Hotel trong Catalog (người dùng duyệt 2026-12-19):** E02 và E30r trả thêm `chinhSachCoc` cùng giá trị, đọc từ một nguồn duy nhất `EXTENSION_SETTINGS` mà E04/E05 internal dùng khi tạo đơn. `yeuCauCocHotel=true` khi `cocHotel=true` và `giuCho=true`; `false` khi cấu hình thiếu, thiếu key hoặc tắt; `null` khi cấu hình hỏng (JSON lỗi, không phải object, `cocHotel`/`giuCho` không phải boolean). `tyLe` luôn là 0.30. Khi cấu hình hỏng, đơn có Hotel bị từ chối 503 TEMPORARY_FAILURE, không ghi đơn/giữ chỗ; đơn chỉ Spa không đọc chính sách cọc nên không bị ảnh hưởng. Không đổi request, schema, quyền; không lộ các key cấu hình khác. Đơn đã tạo giữ `tienCoc` snapshot, replay cùng `requestId` trả lại bản đã ghi. Frontend chỉ hiển thị số cọc tạm tính khi `yeuCauCocHotel=true`; số chính xác là `tienCoc` server trả sau khi tạo. Spec: `docs/superpowers/specs/2026-12-19-sprint3-ui-ux-remediation-design.md`.
