# TV3 · Bộ test trước khi push

Dùng cho hai nhánh `feat/final-shifts` (task D2 Scheduling) và `feat/final-care` (task C1 Care). File này nói test nào phải có, chạy thế nào và khi nào được push. Phạm vi, file được sửa và luật nghiệp vụ vẫn theo [handoff TV3](../superpowers/plans/final-handoffs/TV3-care-scheduling.md), [F0](../superpowers/plans/final-handoffs/F0-contract-freeze.md) và [ma trận QA](final-regression-test-matrix.md). Phần C đã sửa theo [spec 24/12](../superpowers/specs/2026-12-24-hotel-spa-booking-amendment-design.md), phần D không đổi. Nếu lệch nhau thì dừng và hỏi Tech Lead.

TV3 tự viết test theo TDD: chạy test thấy đỏ đúng nguyên nhân, sửa code, chạy lại thấy xanh. Tên test bên dưới là gợi ý, kết quả mong đợi là bắt buộc.

## 1. Chuẩn bị

- [ ] Tách nhánh từ SHA integration mà Tech Lead giao, không lấy `develop`. SHA `0682c92` trong handoff là baseline trước F0, đã cũ. F0 được merge tại `49e5bc059cd89cbec8535ad6d7041ed4d363a5f9`.
- [ ] Có PostgreSQL 17 chạy trên máy. Đặt biến `PETSPA_TEST_POSTGRES` theo `backend/README.md`, trỏ `localhost`, tài khoản có quyền tạo database. Không trỏ Neon, không ghi mật khẩu vào file trong repo hay ảnh chụp.
- [ ] Chạy các lệnh ở mục 4 trước khi sửa code. Mọi test có sẵn phải xanh. Lỗi `28P01` nghĩa là sai mật khẩu PostgreSQL trên máy, chưa phải lỗi code. Sửa kết nối xong mới bắt đầu.

## 2. Nhánh D · `feat/final-shifts`

**Điểm xuất phát.** `POST /api/internal/shift-registrations/{id}/cancel` đã có nhưng chưa có test. Theo code hiện tại, nhân viên tự rút luôn nhận 403, vì `ExecuteMutationAsync` đòi Admin có `SCHEDULE_APPROVE` cho mọi lệnh trừ `SHIFT_REGISTER`. D01 vì vậy phải đỏ với 403 trước khi sửa. Chỉ nới riêng `SHIFT_CANCEL`.

### Backend: `WorkScheduleEndpointTests`

|Mã|Tình huống|Kết quả|
|---|---|---|
|D01|A có `SCHEDULE_REGISTER` rút ca PENDING của mình|200, trả thông tin ca trước khi xóa, dòng đăng ký không còn|
|D02|A rút PENDING sau khi đợt đã đóng|200. Đăng ký lại khi đợt đã đóng bị chặn|
|D03|A rút, đăng ký lại khi đợt còn mở, rồi gửi lại lệnh rút cũ|200 với dữ liệu cũ, đăng ký mới còn nguyên|
|D04|B rút ca của A khi ca còn tồn tại|403, ca không đổi|
|D05|A đã rút xong, B gửi đúng ID và `requestId` của A|403, không lộ dữ liệu ca|
|D06|ID chưa từng tồn tại|404|
|D07|A rút xong rồi mất `SCHEDULE_REGISTER`, gửi lại lệnh cũ|403, không trả dữ liệu cũ|
|D08|Cùng `requestId`, đổi `lyDo` hoặc đổi ID ca|409 `IDEMPOTENCY_CONFLICT`|
|D09|A tự rút ca APPROVED|409 `INVALID_TRANSITION`, ca giữ nguyên|
|D10|A tự rút ca REJECTED|409, lịch sử từ chối còn nguyên, vẫn không đăng ký lại được|
|D11|`lyDo` chỉ có khoảng trắng; bỏ hẳn `lyDo`|400 theo field `lyDo`; 200|
|D12|Admin có `SCHEDULE_APPROVE` rút ca PENDING của A|200|
|D13|Admin đã rút ca của A rồi mất `SCHEDULE_APPROVE`, còn `SCHEDULE_REGISTER`, gửi lại lệnh cũ|403|
|D14|Đọc `AuditLog` bằng context mới sau khi rút|Còn actor, chủ ca trong snapshot, `SHIFT_CANCEL`, `DangKyCa`, ID ca, `requestId`, fingerprint|
|D15|Không đăng nhập|401|

### Tranh chấp và rollback: `WorkScheduleConcurrencyTests`

|Mã|Tình huống|Kết quả|
|---|---|---|
|D16|Admin duyệt xong trước, A rút sau|Duyệt 200, rút 409, ca APPROVED|
|D17|A rút xong trước, Admin duyệt sau|Rút 200, duyệt 404, không còn ca|
|D18|Hai lệnh rút cùng `requestId` chạy đồng thời|Cùng trả 200 và cùng dữ liệu, chỉ một audit|
|D19|Gây lỗi sau khi xóa, trước khi ghi audit|Rollback: ca còn PENDING, không có audit. Gửi lại thì thành công|

Test sẵn có của E27, E28, E29, E54, E55 phải xanh mà không sửa kết quả mong đợi. Không thêm trạng thái `CANCELLED` cho ca.

### Frontend: ba file spec trong lệnh mục 4

|Mã|Tình huống|Kết quả|
|---|---|---|
|D20|Nhân viên mở lịch 14 ngày|E27 không gửi `maNhanVien`|
|D21|Nhân viên xem ca PENDING và APPROVED của mình|Chỉ ca PENDING có nút rút|
|D22|Mở hộp thoại rút rồi hủy; sau đó xác nhận|Hủy: không gửi request. Xác nhận: gửi một request rồi tải lại lịch|
|D23|API trả 409 khi rút|Hiện lỗi, tải lại được trạng thái thật, không báo thành công|
|D24|Ca ngày mai thiếu người|Cảnh báo đúng ngày và đúng `maCa`|
|D25|Thiếu nguồn dữ liệu công suất|Hiện “chưa đủ dữ liệu”, không kết luận đủ hay thiếu|
|D26|Ngày nghỉ có ca trực Hotel|Ca trực vẫn hiện|

## 3. Nhánh C · `feat/final-care`

**Làm C01–C05 trước.** Đây là cổng FD04, dùng PostgreSQL thật trong file mới `Care/FinalCarePostgresTests.cs`. Nếu một test không thể đạt với schema hiện tại, dừng nhánh và báo Tech Lead. Không thêm cột, không dò nội dung ghi chú để thay thế.

### Bằng chứng hoàn tất sớm: `FinalCarePostgresTests`

|Mã|Tình huống|Kết quả|
|---|---|---|
|C01|Lưu log `CARE_EARLY_PROOF`, đọc lại bằng context mới|Còn đủ liên kết pet, log, KTV và ngoại lệ ảnh E52 nếu có|
|C02|Hai thay đổi trùng timestamp|Vẫn xác định đúng thứ tự, không so ID giữa hai bảng|
|C03|Đổi KTV A→B→A sau khi có bằng chứng|Bằng chứng cũ mất hiệu lực|
|C04|Thêm, sửa hoặc hủy dịch vụ sau khi có bằng chứng (E20, E21, E61)|Bằng chứng cũ mất hiệu lực, không lùi về bằng chứng trước đó. Ngoại lệ: bỏ buổi trong chính lệnh `early-ready` không làm lệnh đó 409|
|C05|Có hai bằng chứng|Chỉ dùng bằng chứng mới nhất|
|C06|Đổi KTV (E16) trước rồi E18; E18 trước rồi đổi KTV|KTV cũ 403; bằng chứng cũ mất hiệu lực|
|C07|Đổi KTV trước rồi `early-ready`; `early-ready` trước rồi đổi KTV|409; READY được giữ và E16 theo luật READY sẵn có|
|C08|Hai lệnh `early-ready` khác `requestId` chạy đồng thời|Một 200, một 409, chỉ một audit chuyển READY|
|C09|Upload ảnh xong nhưng ghi DB lỗi|Không có log, giờ hoàn tất hay audit; ảnh vừa upload được dọn; gửi lại không nhân đôi|

### READY thường (E17): `CareActionsEndpointTests`

|Mã|Tình huống|Kết quả|
|---|---|---|
|C10|Hotel trước ngày trả, Spa đã xong và có ảnh|409, vẫn IN_PROGRESS|
|C11|Hotel đúng ngày trả theo giờ Việt Nam, mọi buổi ở ca khác đã đánh dấu|200 READY|
|C12|Pet chỉ có Spa, mọi dịch vụ cùng một ca, bấm READY trong ca và bấm trễ sau giờ ca|Hành vi cũ không đổi|

### KTV xác nhận sớm (E18): `CareLogsEndpointTests`

|Mã|Tình huống|Kết quả|
|---|---|---|
|C13|`xacNhanHoanTatSom=true`, đúng KTV đang gán và đang trực, có ảnh mới, `maDichVuDaLam` chọn 1 trong 3 buổi|201, có log `CARE_EARLY_PROOF`, pet vẫn IN_PROGRESS. Chỉ buổi được chọn thành HOAN_TAT, hai buổi còn lại vẫn chờ|
|C14|Như C13, thay ảnh bằng ngoại lệ E52 đã duyệt đúng pet|201|
|C15|Không có ảnh lẫn ngoại lệ; ngoại lệ của pet khác|400; 409|
|C16|Combo dở (đã xong ít nhất một thành phần); buổi, dịch vụ thêm hoặc combo chưa bắt đầu|409, không ghi một phần; không chặn, trả 201|
|C17|Thiếu `CARE_UPDATE`; thiếu `PHOTO_UPLOAD`; KTV không được gán; ngoài ca trực|Mỗi trường hợp 403|
|C18|Admin gửi thay KTV|403|
|C19|Gửi lại lệnh cũ sau khi đổi KTV hoặc mất quyền|403, không trả dữ liệu hay URL ảnh|
|C20|Cùng `requestId`, đổi cờ, mã ngoại lệ, ảnh hoặc `maDichVuDaLam`. Đổi riêng thứ tự ID thì không tính là khác|409 `IDEMPOTENCY_CONFLICT`|
|C21|Log thường, cờ `false` hoặc không gửi|Hành vi cũ không đổi, không tính là bằng chứng|

Test `E18_F0Guard_RejectsEarlyProofFieldsWith400ValidationFailedAndNoMutation` đang khóa tính năng này. Khi bật C13, thay nó bằng C13–C20 trong cùng thay đổi và ghi rõ trong PR. Giữ lại phần kiểm dữ liệu sai vẫn trả 400.

### Quầy xác nhận đón sớm: `POST /api/internal/booking-pets/{id}/early-ready`

Route này chưa có. Đặt test HTTP trong `CareActionsEndpointTests`.

|Mã|Tình huống|Kết quả|
|---|---|---|
|C22|Có cả `CHECKIN_PERFORM` và `BOOKING_APPROVE`, bằng chứng mới nhất còn hiệu lực, `maDichVuBo` khớp các buổi còn chờ|200 READY, audit có người làm, lý do, ID log, danh sách buổi bỏ|
|C23|Thiếu một trong hai quyền, thử từng quyền, kể cả Admin|403|
|C24|Không đăng nhập; thiếu `lyDo`, `maNhatKy` hoặc `maDichVuBo`; pet không tồn tại|401; 400; 404|
|C25|`maNhatKy` là log thường, log của pet khác hoặc bằng chứng cũ|409|
|C26|Pet PAUSED, READY, đã hủy hoặc đã có hóa đơn|Mỗi trường hợp 409|
|C27|Gửi lại cùng `requestId`; gửi lại sau khi mất quyền|200, không ghi lần hai, không trả chỗ ca lần hai; 403|
|C28|So đơn trước và sau C22|Không tự giao pet. Tiền phòng giữ nguyên, tổng chỉ giảm đúng giá chốt của các buổi bị bỏ. Không bỏ buổi nào thì tổng không đổi|

### Ngoại lệ ảnh và dữ liệu trả về

|Mã|File|Tình huống|Kết quả|
|---|---|---|---|
|C29|`ReviewsAndPhotoExceptionTests`|E52 lần đầu; gửi lại|201; 200 cùng ID|
|C30|`CareTasksEndpointTests`|E38 của KTV đang gán|Có ngày, ca, trạng thái từng buổi, `laPhatSinh`, `ghiChuDiUng`, `ghiChuSucKhoe`, `ngayTraHotel`; giữ `trackingCode`, `giaChot`|
|C31|`CareTasksEndpointTests`|KTV cũ, hoặc Admin ngoài assignment|Không thấy ghi chú sức khỏe và dị ứng|
|C32|`CareTasksEndpointTests`|JSON công khai của E04, E08, E09|Không có field nội bộ mới, kể cả `null`; không có log `CARE_EARLY_PROOF`|

### Nhiều buổi Spa và đón sớm bỏ buổi · N6–N9

Mã có chữ PG đặt trong `FinalCarePostgresTests`. Dựng bé Hotel có ba buổi tắm ở ba ca khác nhau.

|Mã|File|Tình huống|Kết quả|
|---|---|---|---|
|C33|`OrderServiceActionsEndpointTests`|E21 COMPLETE buổi 1, là dòng lẻ gốc|200, chỉ buổi 1 HOAN_TAT, buổi 2 và 3 vẫn chờ|
|C34|`OrderServiceActionsEndpointTests`|E21 COMPLETE dòng gốc: ca ở tương lai; là combo; pet chưa IN_PROGRESS|Mỗi trường hợp 409|
|C35|`OrderServiceActionsEndpointTests`|E21 CANCEL dòng gốc|409, như cũ|
|C36|`CareActionsEndpointTests`|READY thường (E17, không phải `early-ready`) ngày trả khi còn buổi ở ca khác chưa đánh dấu|409, thông báo có tên buổi, không dòng nào đổi trạng thái|
|C37|`CareLogsEndpointTests`|`maDichVuDaLam`: ID lạ, trùng hoặc của pet khác; thiếu trường khi cờ `true`; có trường khi cờ `false`; dòng đã xong|400; 400; 400; 409|
|C38|`CareActionsEndpointTests`|`early-ready` bỏ buổi 2 và 3|Hai dòng HUY có lý do và giờ. Mỗi ca giảm đúng suất và phút. Giữ tiền phòng. Một email|
|C39|PG|Bỏ hai dòng cùng một ca; ca còn dòng khác hiệu lực của bé đó|Suất giảm 1, phút giảm đủ hai dòng; suất không giảm|
|C40|`CareActionsEndpointTests`|`maDichVuBo` thiếu buổi, thừa buổi hoặc có buổi vừa xong|409, không ghi gì|
|C41|PG|KTV COMPLETE (E21 hoặc E61) cùng lúc quầy `early-ready`|Lệnh vào sau nhận 409. Không có buổi vừa xong vừa bị bỏ|
|C42|PG|E18 cùng lúc `early-ready`|Không mất trạng thái, không READY bằng bằng chứng cũ|
|C43|PG|Lỗi ghi sau khi đã trả chỗ ca|Rollback hết: suất, phút, trạng thái, tổng và audit như trước|
|C44|`CareActionsEndpointTests`|Combo dở; combo chưa bắt đầu nằm trong `maDichVuBo`|409; 200, mọi thành phần cũng HUY|
|C45|`CareActionsEndpointTests`|Ngày trả: còn buổi chưa làm, quầy bỏ buổi; không còn buổi nào|200 READY; 409, dùng READY thường|

C41: khi KTV xong trước, quầy nhận 409 do danh sách đã lệch. Khi quầy xong trước, KTV nhận 409 do buổi đã bị bỏ.

## 4. Chạy test

Chạy từ thư mục gốc repo, trên PowerShell. Hai nhóm backend tách riêng để thấy lỗi thuộc nhánh nào.

Test của nhánh D:

```powershell
dotnet test backend/PetSpa.sln --filter "FullyQualifiedName~WorkScheduleEndpointTests|FullyQualifiedName~WorkScheduleConcurrencyTests"
```

Test của nhánh C:

```powershell
dotnet test backend/PetSpa.sln --filter "FullyQualifiedName~CareActionsEndpointTests|FullyQualifiedName~CareLogsEndpointTests|FullyQualifiedName~CareTasksEndpointTests|FullyQualifiedName~OrderServiceActionsEndpointTests|FullyQualifiedName~ReviewsAndPhotoExceptionTests|FullyQualifiedName~FinalCarePostgresTests"
```

Nhánh C kiểm thêm rằng test PostgreSQL mới thật sự được tìm thấy. Lệnh phải liệt kê tên test. Nếu không có tên nào thì lệnh trên đã bỏ qua nhóm này mà không báo lỗi:

```powershell
dotnet test backend/PetSpa.sln --list-tests --filter "FullyQualifiedName~FinalCarePostgresTests"
```

Test giao diện lịch, bắt buộc với nhánh D:

```powershell
npm --prefix frontend test -- tests/components/LiveScheduleWorkspace.spec.js tests/components/ScheduleRegistration.spec.js tests/components/ScheduleRosterAndCalendar.spec.js
```

Trước khi mở PR, cả hai nhánh chạy đủ bộ:

```powershell
dotnet test backend/PetSpa.sln
```

```powershell
npm --prefix frontend test
```

```powershell
npm --prefix frontend run build
```

## 5. Soát diff sau khi commit, trước khi push

```powershell
git fetch origin
```

Lỗi khoảng trắng trong toàn nhánh, phải không in gì:

```powershell
git diff --check origin/feat/sprint3-enterprise-readiness...HEAD
```

Danh sách file đã đổi, so với whitelist trong handoff:

```powershell
git diff --name-only origin/feat/sprint3-enterprise-readiness...HEAD
```

- [ ] Đọc hết diff. Không có mật khẩu, token, connection string, dữ liệu khách thật, `.claude/`, `.agents/` hay `.codex/`.
- [ ] Không có migration, thay đổi schema hay sửa `docs/design/api-contract.md`.
- [ ] Nhánh D không sửa file Care. Nhánh C không sửa file Scheduling hay `CheckinService`.
- [ ] Không xóa, skip hay nới test cũ để qua. Ngoại lệ: test F0 guard ở C13, và test READY cũ đang trông vào việc tự hoàn tất buổi ở ca khác. Nhóm sau chỉ thêm bước đánh dấu buổi, chủ file phải đồng ý: `SpaFlowTests` là TV2, `Sprint2HotelComboFlowTests` là TV1.
- [ ] Nhánh D có màn hình: chạy thử thật ở 1366×768 và 390×844, cả lúc thành công lẫn lúc API lỗi.

## 6. Khi nào được push

Được push khi mọi mã D hoặc C của nhánh đã có test, các lệnh mục 4 cho **0 failed, 0 skipped**, và mục 5 đã soát xong. Còn một test đỏ thì chưa mở PR để review. Nếu cần giúp, gửi Tech Lead tên test và thông báo lỗi.

PR mở vào `feat/sprint3-enterprise-readiness`, sau đó chờ CI xanh và reviewer: D là TV4 (UI, nghiệp vụ) và TV1 (backend); C là TV4 (kỹ thuật) và TV2 (nghiệp vụ).

Dán vào mô tả PR:

```text
Task / nhánh:
SHA integration đã tách nhánh:
SHA đã test:
Test D/C đã có (mã → tên test):
Test chưa có và lý do:
Backend: pass / fail / skip
Frontend: pass / fail / skip
Build:
Test đã thấy đỏ trước khi sửa (mã, lỗi):
Ảnh 1366×768 và 390×844 (hoặc lý do N/A):
Giới hạn hoặc phần chưa kiểm:
```
