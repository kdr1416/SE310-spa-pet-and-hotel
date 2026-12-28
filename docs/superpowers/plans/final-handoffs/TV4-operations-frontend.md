# TV4 · Quầy, Hotel tab, Care UI và routing · Phiên 09

**P0 · feat/final-operations** → origin/feat/sprint3-enterprise-readiness. Review kỹ thuật / nghiệp vụ TV3 / TV1. Baseline 0682c92d30d529a9c24b17797777d3f7ed2142b3. Mốc này là lịch sử, base hiện tại là integration `43860a4` (đã có F0, D, C, A) hoặc SHA mới hơn TV1 đã kiểm. Chỉ dùng SHA server TV1 xác nhận lại, không lấy develop hoặc local 393509c.

**Mở từ 25/12 cho E1, E2** khi TV1 giao file này và chốt lại giờ E1, E2. Đọc master phần Capacity và Review Focus, dùng giờ và SHA đã được TL xác nhận. Tổng D1–5 của TV4 là 31h gồm 5h review/phối hợp. Không mặc định có đủ thời gian. Chỉ chạy Live trên môi trường được phép. Gate chưa đạt thì báo TL, không tự đổi phạm vi hoặc dùng ngày freeze.

**Cập nhật 24/12.** E1, E2 thêm danh sách buổi. Nhận thêm G3. Giờ E1, E2 cần xác nhận lại. Căn cứ: [spec 24/12](../../specs/2026-12-24-hotel-spa-booking-amendment-design.md) và mục "Bổ sung 24/12" trong [F0](F0-contract-freeze.md), ưu tiên khi khác bản cũ.

Đọc [design](../../specs/2026-12-20-final-business-completion-design.md) §3 đúng AC bên dưới (finding ID kế thừa từng dòng), §8 và §4 C/E và §6, D22, audit 03 §1/3/5/6. Đọc [F0](F0-contract-freeze.md) theo E tương ứng cho DTO, grant, lỗi và JSON, [matrix](../../../qa/final-regression-test-matrix.md) theo QA, [master](../2026-12-20-final-business-completion-plan.md) phần đường găng. So canonical api-contract §1–5 và scope-and-decisions theo D liên quan trên SHA được giao.

Whitelist dưới đây dùng S = backend/src/PetSpa.Api/Services, K = backend/src/PetSpa.Core, T = backend/tests/PetSpa.Tests, V = frontend/src, U = frontend/tests/components. Nhóm tên trong {} mở rộng thành từng file. Chỉ ghi file liệt kê trong thời gian được giao. Canonical, factory, shared DTO và interface thuộc F0, không sửa ngoài lượt. Test ở dòng T/U là nơi bổ sung assertion hoặc chạy hồi quy theo owner.

## Trạng thái 25/12 · đọc trước khi làm

Mục này ưu tiên khi khác phần dưới. F0, C1, D2, A1–A3 đã ghép. **E1 và E2 làm được với API thật**, trừ phần đợi B ghi bên dưới. G3 vẫn khóa.

**Bắt đầu**

```powershell
git fetch origin
git switch -c feat/final-operations --no-track origin/feat/sprint3-enterprise-readiness
```

Baseline trình duyệt vẫn phải có trước khi đổi layout. Phần F0 (chuyển `nganHang` E26 trong adapter) đã xong.

**Thứ tự đề xuất**

1. **Nhận bé, thêm `lyDoXacMinh` (E1).** Giấy tiêm thiếu hạn cần cả `xacNhanGiayHopLe` và `lyDoXacMinh`. Form hiện chỉ gửi ô tick nên sẽ nhận 400. Sửa ở `LiveSpaBookingDetail.vue` và `sprint1Adapter.js`.
2. **Đánh dấu từng buổi (E2).** Chưa có nút này thì đơn Hotel nhiều buổi Spa không bấm READY được.
3. **KTV xác nhận đón sớm (E2), rồi quầy chốt đón sớm (E1).**
4. **Tab Lưu trú (E1).**
5. Phần còn lại của E1, E2 theo checkbox. Phần đợi B làm cuối.

**API đã sẵn sàng**

|Việc|API|Quyền|Cần nhớ|
|---|---|---|---|
|Nhận bé|E15 check-in|`CHECKIN_PERFORM`|`lyDoXacMinh` dài 1–1000. Không dùng thì bỏ field, không gửi null. Giấy sai bé, ở tương lai hoặc hết hạn luôn bị chặn. KTV phải có ca đã duyệt, kể cả khi Admin thao tác|
|Danh sách lưu trú|`GET /api/internal/hotel-stays?nhom=&trang=&kichThuocTrang=`|`BOOKING_APPROVE`|`nhom` là `DANG_O`, `NHAN_HOM_NAY`, `TRA_HOM_NAY`, `QUA_HAN`. Tối đa 100 dòng. Admin thiếu quyền vẫn 403|
|Đánh dấu buổi lẻ|E21 `hanhDong: COMPLETE`|`CARE_UPDATE`|Chỉ khi ca của buổi đã bắt đầu. Combo đi qua E61|
|Bỏ dòng phát sinh|E21 `hanhDong: CANCEL`|`PET_CANCEL_LINE`|Không bỏ được dòng gốc|
|KTV xác nhận đón sớm|E18 `POST /api/internal/booking-pets/{id}/care-logs`, multipart `payload` + `anh`|`PHOTO_UPLOAD` và `CARE_UPDATE`|`xacNhanHoanTatSom=true` cần `maDichVuDaLam` (có thể rỗng) và ảnh mới hoặc `maNgoaiLeAnh`. Chỉ KTV đang được gán và đang trong ca. Cờ `false` thì không gửi hai field kia|
|Miễn ảnh|E52 `POST /api/admin/booking-pets/{id}/photo-exception`|Admin có `PHOTO_EXCEPTION_APPROVE`|Lần đầu 201, gửi lại 200|
|Quầy chốt đón sớm|`POST /api/internal/booking-pets/{id}/early-ready`|`CHECKIN_PERFORM` và `BOOKING_APPROVE`|Gửi `{requestId, lyDo, maNhatKy, maDichVuBo}`. `maDichVuBo` phải đúng toàn bộ buổi còn chờ, không có thì gửi `[]`|

Mẫu một dòng lưu trú:

```json
{"maDon":1,"maChiTietDon":1,"tenThuCung":"Milo","tenLoaiPhong":"Phòng Tiêu Chuẩn","ngayNhan":"2026-11-20","ngayTra":"2026-11-22","checkInAt":"2026-11-20T01:30:00+00:00","trangThai":"IN_PROGRESS","tenNhanVienPhuTrach":"Kỹ thuật viên Spa","choTraLai":false,"quaHan":false}
```

- `choTraLai`: bé đã hủy nhưng còn ở tiệm. `quaHan`: còn ở sau ngày trả.
- E10b có `maBangChungSanSang`, dùng làm `maNhatKy`. Giá trị null nghĩa là chưa có bằng chứng hoặc bằng chứng đã mất hiệu lực do đổi KTV, đánh dấu thêm buổi hoặc thêm dịch vụ. Khi đó nhờ KTV xác nhận lại.
- E38 có `laPhatSinh`, `ngay`, `tenCa` từng buổi và `ngayTraHotel`. Dị ứng, sức khỏe chỉ có với KTV đang được gán. `trackingCode` vẫn còn trong response, không hiện ra màn hình.
- READY trả 409 khi Hotel chưa đến ngày trả, còn buổi ở ca khác, hoặc combo hay phát sinh chưa xong. Hiện đúng thông báo từ server.
- KTV vừa bị đổi khỏi bé mà gửi lại lệnh cũ sẽ nhận 403. Xóa chi tiết cũ, không tự gửi lại.
- Đơn còn phí hiệu lực: E08 không trả action `CANCEL`, E09 và E12 trả 409. Đơn Hotel hoặc Spa nhiều ca không đổi lịch được.

**Đợi TV2 ghép B**

- E42 tiền muộn và cờ `choPhepGhiNhanTienMuon`.
- E49 `traTruocQuyetToan=true`, hiện luôn trả 409.
- Kiểm cuối E47, E48, E19 sau quyết toán và E42 trên cả hai màn.

`docs/design/api-contract.md` dòng 394 còn ghi từ chối `lyDoXacMinh`, `xacNhanHoanTatSom`, `maNgoaiLeAnh`. Phần đó đã cũ, code đã nhận cả ba. Theo code và F0, TV4 không tự sửa api-contract.

**Ghép:** PR E vào sau B và G. Nhánh integration không lên demo trước khi có E.

### E1 · 15h ngày 1–5 · AC01–06/08/09/12/13/16/17/19/20 · QA01/02/05/08–13/17/18 · cao

V/router/index.js, V/layouts/AppLayout.vue, V/utils/{permissions,formatters}.js, V/services/api/{bookingService,staffService,sprint1Adapter,sprint2Adapter,phase2Adapter,adapterHelpers}.js, V/components/dashboard/OverviewWorkspace.vue, V/components/booking/{LiveBookingWorkspace,LiveSpaBookingDetail,LiveSpaBookingForm}.vue, mới V/components/booking/HotelStayList.vue. U/{LiveBookingWorkspace,LiveSpaBookingDetail,LiveSpaBookingForm,LiveSpaCheckin,DashboardOverview}.spec.js, frontend/tests/unit/permissions.spec.js. Thêm frontend/tests/unit/{sprint1HybridRouting,sprint2Cluster3Adapter}.spec.js. Giữ nguyên BookingNotifications.vue, kiểm mount tại AppLayout. Tạo mới U/HotelStayList.spec.js. Test mount AppLayout trong U/LiveSpaCareTasks.spec.js.

- [ ] Trước đổi layout, browser baseline quầy/KTV/Admin/mixed ở hai viewport, ghi SHA, đường vào, bước tái hiện, focus và request đã che. Không suy redesign từ source. FR-011. Trong F0 chỉ passthrough nganHang E26 collectInvoice khi có và unit test. E42 sprint2Adapter đã chuyển cả hai field, chỉ test payload. Trong E1 TV4 giữ inline E42 và confirmDeposit, thêm ngân hàng/mã theo vector TV2. Không tách component. Giữ changed/busy và uncertain kể cả khi sibling phát busy=false. Timeout không đổi pet, không submit khác, retry cùng key. TV2 giữ finance workspace, invoice và phí. Ngày 1 dành 1h chuẩn bị JSON E10b/E38 cùng pet với TV1. G2 kiểm E42 trên cả hai màn, D6–7 smoke thêm sau merge.
- [ ] RED login và URL trực tiếp sai grant. GREEN home dùng cùng mapping, CARE_UPDATE → Care, chỉ lịch → dashboard, giữ alias schedule, BOOKING_APPROVE → E37, Admin theo quyền, không vòng 403. E37 tách count hiện tại và PAID theo kỳ, không lộ doanh thu quầy. Không fallback mock. FR-003. Kiểm grant thực cho action mới cả Admin. Test login, redirect và URL trực tiếp với permissions.spec.js. Không đổi policy chung ngoài delta được duyệt.
- [ ] RED fixture F0 bốn nhóm, trang 2 pet 3. GREEN tab Lưu trú → dòng pet → E10b theo maDon focus maChiTietDon. Giữ filter, lùi trang rỗng, báo rời filter. Quá hạn nhắc kiểm phòng thực. Khóa E13 Hotel. E12 sát giờ theo A1, E15 xác minh lý do, giá mới hoặc THU_GON, E16 đổi người. E20 cảnh báo combo và xác nhận trước lần mua riêng. Không cho hủy dòng gốc ngoài lệnh đón sớm.
- [ ] FR-V2-005, O-003. Check-in, đổi KTV, thêm extra, hủy pet mở một form inline bên trong `<article>` đúng pet. Focus input đầu, giữ dữ liệu khi lỗi, đóng trả focus về nút gọi. Vitest kiểm pet 3 trên trang 2 ở Detail. HotelStayList dùng trang/kichThuocTrang, kiểm bốn nhóm, trang rỗng, 403 và click đúng pet.
- [ ] FR-V2-001. Inline E42 kiểm DEPOSIT_CONFIRM và cờ choPhepGhiNhanTienMuon cấp đơn từ E10b. Giữ thu thường CHO_THU hợp lệ, tiền muộn theo F0 có cảnh báo, giữ key khi timeout và đọc lại E10b. Vitest QA14d, HET_HAN/HUY và cờ false/thiếu. Không suy quyền từ DA_DAP_UNG hay CANCELLED.
- [ ] Quầy xác nhận đón sớm đúng proof và grant, stale reload. Trước khi gửi, hiện từng buổi sẽ bỏ kèm số tiền giảm và gửi đúng `maDichVuBo`. 409 thì tải lại danh sách và bắt xác nhận lại, không tự gửi lại. Cùng màn này xử lý buổi chưa làm ở ngày trả. Tách E47/48/49 khỏi thao tác thường, Admin lý do đúng nhánh, giữ dư nợ TV2, hủy dialog không POST. Toàn hủy vẫn thấy invoice có phí và lịch sử. Retry cùng key khi chưa rõ kết quả. Chạy lại với BE A/B/C/D thật. feat: keep live desk and stay context. Rollback ẩn tab, giữ đường Booking và guard. E49 chuyển cả flag/lý do. E19 báo DONE khi còn CANCELLED chưa trả thì reload E10b, giữ context và E49. Đối chiếu E42 cả hai màn trên build B+E trước phát hành.

### E2 · 11h ngày 1–5 · AC02/05/06/18/19 · QA03/04/09–12/17 · cao

V/components/care/{LiveSpaCareTasks,CareBoard,CarePetCard,AssigneeSelect}.vue, adapter E1. U/{LiveSpaCareTasks,LiveCareComboAndExtras,CareBoard}.spec.js.

- [ ] RED E38 pet nhận hôm qua và null dị ứng, actor vừa Care vừa finance. GREEN chế độ đang giữ bỏ ngày, phân trang, không dùng E10b/E37/finance để bù. Tên pet, cân/lông, phòng, việc, cảnh báo khách, sức khỏe lúc nhận và dị ứng hồ sơ riêng, null “Chưa ghi nhận”. Chỉ bốn số cuối nếu cần, không tracking, full phone, tiền kể cả mixed. Kiểm DOM và payload riêng, báo TL nếu cần thu hẹp response. FR-003 mount AppLayout thật với CARE_UPDATE + BOOKING_APPROVE và đơn PENDING. Mở chuông từ quầy rồi vào Care, kiểm không còn mã ở DOM/href, popup hay polling BookingNotifications sau refresh session. Guard mount theo route, không chỉ ẩn CSS. Bỏ ngày cũ bằng undefined khi chuyển mode. Q3 giữ field mạng hiện hữu, kiểm không render trackingCode/giaChot kể cả popup, link, copy.
- [ ] 390px chọn thẻ focus đúng chi tiết, START/RESUME theo state, PAUSE cần lý do, không mặc định. Hiện từng buổi theo ngày và ca, nút đánh dấu xong cho dòng lẻ gốc và phát sinh qua E21, combo qua E61. Tách log thường, xác nhận đón sớm E18 cho KTV chọn buổi đã làm kèm ảnh/E52, READY theo ngày và báo tên buổi chưa đánh dấu. Upload lỗi giữ form, không toast thành công, retry không trùng. Đổi KTV xóa chi tiết cũ khi mất quyền. Browser kiểm tracking public và Supabase ở G6. fix: protect assigned care context. Rollback layout giữ guard, nút hoàn tất và cảnh báo. Chuyển xacNhanHoanTatSom/maNgoaiLeAnh/maDichVuDaLam và file qua sprint1Adapter, nhận E52 200/201. Không gọi POST để dò version.

### G3 · KHÓA tới khi G1 và G2b ghép · form 3 bước, xếp buổi, lịch phòng · N11, màn của N13 · cao

**Files:** LiveSpaBookingForm.vue, HotelCheckoutPicker.vue, utils/pricing.js, utils/dates.js, bookingService và adapter, màn lịch phòng mới, router, permissions. Form dùng chung cho CustomerBookingView (qua BookingForm.vue) và LiveBookingWorkspace. MockBookingForm.vue là nhánh mock riêng, không phải nơi làm tính năng này.

- [ ] Ba bước dàn ngang ở trên. Nút quay lại lùi từng bước, giữ dữ liệu. Không nhảy từ bước 3 về bước 1.
- [ ] Bước 1 chọn ngày, ca nhận, ca trả, loại phòng và xem luôn số chỗ còn từ GET công khai. Ngày nghỉ không chọn được làm ngày nhận hoặc trả.
- [ ] Hotel không cần chọn Spa. Có Spa thì xếp mỗi buổi vào một ca còn chỗ, chọn số lần và cách 1–7 ngày. Form hiện gán mọi dịch vụ vào một ca (`LiveSpaBookingForm.vue:681-682`), phải thay.
- [ ] Chăm sóc riêng 50.000 đ/đêm mỗi bé, chọn việc và ghi chú, chỉ chọn lúc đặt.
- [ ] Báo giá khớp server, gồm cùng ngày và ca trả. `utils/pricing.js` đang chặn số đêm ≤ 0. Số tiền cuối lấy theo phản hồi E04.
- [ ] Hết chỗ thì chỉ đúng buổi hoặc đêm thiếu và giữ các bước đã nhập.
- [ ] Lịch phòng theo loại phòng và ngày, thêm route và capability theo quyền xem đơn. Không hiện số phòng vật lý.
- [ ] Bàn phím, thông báo lỗi cho trình đọc màn hình và bề ngang 390px đều dùng được. Chạy cả trang khách lẫn quầy.

```powershell
npm --prefix frontend test -- tests/components/LiveSpaBookingForm.spec.js tests/components/HotelCheckoutPicker.spec.js tests/components/LiveHotelComboBooking.spec.js tests/components/LiveBookingWorkspace.spec.js tests/components/BookingForm.spec.js tests/unit/rules.spec.js
```

## Kiểm chứng và gửi review

Baseline ngày 1 trước layout trên SHA integration đã xác minh. TV1 chuẩn bị sẵn Testing loopback petspa_test_final_tv4, dữ liệu giả và tài khoản quầy, KTV, Admin, mixed có grant đúng. Nhận cấu hình qua kênh được phép, không ghi credential. Kiểm DB Live khác DB test GUID, không tự seed/migrate. Thiếu tài khoản hoặc API thì báo TL, chặn baseline và đổi layout.

1. Từ root với cấu hình local đã kiểm, chạy `dotnet run --project backend/src/PetSpa.Api --no-launch-profile -- --urls http://localhost:5104`.
2. Trong frontend, đặt biến môi trường phiên VITE_USE_MOCK_API=false và VITE_API_BASE_URL=http://localhost:5104/api. Chạy `npm run dev -- --host localhost --port 5173 --strictPort`. Program.cs:189 chỉ cho origin 5173. Dùng máy riêng hoặc chia lượt, không đổi CORS.
3. Kiểm Network trỏ đúng API, E10/E38 theo grant, không mock. Lưu SHA, đường vào, viewport, bước tái hiện và ảnh đã che. TV4 chỉ chạy Vitest, build và Live. Lệnh npm dưới đây từ frontend.

```text
npm test -- tests/components/LiveBookingWorkspace.spec.js tests/components/LiveSpaBookingDetail.spec.js tests/components/LiveSpaBookingForm.spec.js tests/components/LiveSpaCheckin.spec.js tests/components/DashboardOverview.spec.js tests/unit/permissions.spec.js tests/components/LiveSpaCareTasks.spec.js tests/components/LiveCareComboAndExtras.spec.js tests/components/CareBoard.spec.js tests/unit/sprint1HybridRouting.spec.js tests/unit/sprint2Cluster3Adapter.spec.js tests/components/HotelStayList.spec.js
npm run build
git diff --check
```

- [ ] DoD từng task gồm RED đúng nguyên nhân, GREEN đúng AC, lỗi 400/403/409 và timeout sau ghi giữ dữ liệu, không nhân đôi, G1/G2 không skip. UI kiểm live 1366×768 và 390×844 cả happy/error. Ghi SHA và bằng chứng trước/sau. Báo TL nếu sai contract, thiếu quyền, race chưa chứng minh, vượt giờ hoặc file chưa bàn giao.
- [ ] Tự đọc toàn diff, AI độc lập phiên khác, so AC/API/rule, security và concurrency, kiểm conflict với integration, xử lý Critical/High/Medium trong scope, gửi peer G3, chờ CI G4. G5–G6 tham gia lại đúng QA của mình trên build chung.
- [ ] Mẫu PR để điền — Scope và task/AC | thay đổi API và nghiệp vụ | dependency SHA | lệnh và số pass/fail/skip | ảnh desktop/mobile hoặc lý do N/A | rollback | giới hạn, deferred và chưa kiểm | reviewer xác nhận quyền, race, dữ liệu và AC.

## Prompt triển khai

> Chỉ bắt đầu khi có cho phép của Tech Lead. Tôi là TV4, triển khai đúng final-handoffs/TV4-operations-frontend.md trong docs/superpowers/plans, đọc AGENTS.md, master, F0 (gồm mục Bổ sung 24/12), spec 24/12 và các mục đã dẫn. Giữ giải pháp tối giản, dùng ponytail nếu có. Dùng codebase-memory, executing-plans, test-driven-development (TDD), systematic-debugging khi có lỗi, verification-before-completion, requesting-code-review và impeccable/design-taste-frontend khi có UI. Đọc mục Trạng thái 25/12 trước, làm theo thứ tự ở đó, không làm G3 khi TV1 chưa mở. Kiểm Git, base từ `43860a4` trở lên và SHA được giao. Không tự bật command chưa ký hoặc coi fixture là Live. Theo checkbox, dừng phần chưa qua gate và báo TL. Không tự đổi contract, đè việc hoặc file người khác, mở rộng scope, migration Neon, chạm demo, né business rule, tự commit/push/merge. Trả evidence SHA theo mẫu PR và yêu cầu review độc lập.
