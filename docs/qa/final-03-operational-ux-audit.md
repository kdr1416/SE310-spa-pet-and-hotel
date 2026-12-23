# Final 03 · Audit UX vận hành theo tác vụ (Customer · Lễ tân · KTV Spa)

> Phiên 03. Ngày 2026-12-20. Chỉ audit và đề xuất, chưa sửa code.
> Phiên 04 (Scheduling), 01 (Hotel) và 02 (Billing) chỉ được ghi ở dạng dependency.

## 0. Phạm vi, revision và mức độ bằng chứng

| Mục | Giá trị |
|---|---|
| Revision audit | `origin/feat/sprint3-enterprise-readiness` @ **`0682c92`** (Merge PR #93 W2-E1). Trước đó là `6760508` (PR #92 Wave 2) và `9fbabaa` (R06) |
| Cách lấy source | `git archive 0682c92 frontend/src docs/...` → thư mục tạm, chỉ đọc. Checkout local (`develop` @ `035de7d`) **không** được dùng làm nguồn |
| Line number | Mọi `file:line` trong tài liệu này lấy theo revision `0682c92`. File local trên `develop` có thể lệch dòng |
| Backend live | **BLOCKED.** Lúc audit (2026-12-20) không có service nào chạy trên các cổng 5173/5181/5022/5122. `.claude/launch.json` chỉ có `reports-fixture-api`, là node fixture (mock) nên không được dùng làm bằng chứng. Chưa có mật khẩu tài khoản staff. Tự khởi động API trên Neon demo có thể kích hoạt worker ghi dữ liệu (email/expiry), vi phạm ràng buộc "không ghi dữ liệu" |
| Hệ quả | Toàn bộ finding dưới đây là **bằng chứng từ source** (đọc template và logic render). **Không có** screenshot hay số click đo trên browser. Mọi con số ở §7 đều là **ước tính từ code**, có ghi rõ |
| Nền tảng đã kiểm | Audit hợp nhất `docs/qa/sprint3-ui-ux-consolidated-audit.md` (§8 Wave 1, §9 Wave 2), `utils/permissions.js`, `stores/workspace.js`, các view và component ở §4 |
| Skill | `impeccable` (Operate mode, critique heuristics) · `ponytail` (thay đổi nhỏ nhất, tái dùng) · `codebase-memory` (index trỏ `develop`, không trỏ `0682c92`, nên chủ yếu dựa vào đọc source) · `computer-use` và browser: không dùng được vì không có backend. `design-taste-frontend` chủ yếu dành cho trang marketing nên chỉ áp dụng nguyên tắc anti-slop (không nested card, không pill hay gradient trang trí) |

Không lặp lại audit thẩm mỹ của Wave 1/2. Các mục đã fix ở Wave 1/2 (preset Hôm nay/Ngày mai/Chờ xác nhận, danger zone UX-019, touch target 44px, dialog bỏ pet R02…) được coi là baseline.

---

## 1. Coverage matrix (role × task × viewport)

Ký hiệu: **S** = đã audit qua source (layout được suy ra từ class Tailwind/breakpoint) · **L** = đã kiểm trên browser live · **B** = live bị chặn · **—** = ngoài phạm vi.

| Role | Tác vụ | 1440 | 1366 | 768 | 390 | 360 | Ghi chú |
|---|---|---|---|---|---|---|---|
| Customer | Xem và chọn Spa/Combo/Hotel (`CustomerServicesView`) | S/B | S/B | S/B | S/B | S/B | |
| Customer | Form đặt lịch nhiều pet (`LiveSpaBookingForm`) | S/B | S/B | S/B | S/B | S/B | Có mobile sticky submit |
| Customer | Ước tính, cọc, chính sách | S/B | S/B | S/B | S/B | S/B | Dependency phiên 02 |
| Customer | Chọn ngày/ca (`BookingSlotPicker`) | S/B | S/B | S/B | S/B | S/B | Dependency phiên 04 |
| Customer | Upload giấy tiêm | S/B | S/B | S/B | S/B | S/B | |
| Customer | Xác nhận, tracking, tiến trình, thanh toán, đánh giá | S/B | S/B | S/B | S/B | S/B | |
| Lễ tân | Đăng nhập, xem việc tiếp theo (`OverviewWorkspace`) | S/B | S/B | S/B | — | — | Quầy chủ yếu dùng desktop |
| Lễ tân | Tìm đơn tại quầy (`LiveBookingWorkspace`, `CustomerLookupPanel`) | S/B | S/B | S/B | S/B | — | |
| Lễ tân | Tạo đơn tại quầy (Form `internalMode`) | S/B | S/B | S/B | — | — | |
| Lễ tân | Duyệt, từ chối, no-show, hủy | S/B | S/B | S/B | — | — | |
| Lễ tân | Dialog chi tiết đơn | S/B | S/B | S/B | S/B | — | |
| Lễ tân | Tiếp nhận từng pet (cân, giá, ảnh, giấy tiêm) | S/B | S/B | S/B | — | — | |
| Lễ tân | Phát sinh, phụ phí, ghi chú (`LiveBookingFeesPanel`) | S/B | S/B | S/B | — | — | Dependency phiên 02 |
| Lễ tân | Hóa đơn, thanh toán, bàn giao (`LiveSpaInvoice`) | S/B | S/B | S/B | — | — | Dependency phiên 02 |
| Lễ tân | Điều hướng sang Hotel | — | — | — | — | — | Dependency phiên 01 |
| KTV Spa | Tìm việc của mình (`LiveSpaCareTasks`, `CareBoard`) | S/B | S/B | S/B | S/B | S/B | |
| KTV Spa | Ưu tiên, hạn ca, trạng thái pet (`CarePetCard`) | S/B | S/B | S/B | S/B | S/B | |
| KTV Spa | Chi tiết chăm sóc, chuyển trạng thái | S/B | S/B | S/B | S/B | S/B | |
| KTV Spa | Log, ảnh, sức khỏe, dị ứng | S/B | S/B | S/B | S/B | S/B | W2-D1 dependency |
| KTV Spa | Một tay trên mobile | — | — | — | S/B | S/B | |

**Cần làm khi có môi trường:** chạy lại bảng này ở chế độ **L**. Cần FE→API Staging với worker tắt, tài khoản lễ tân và KTV do người dùng tự đăng nhập, chỉ điều hướng và mở dialog, không submit. Cách thực hiện ở §11.4.

---

## 2. User journey và friction map

### 2.1 Customer (A)

```
Trang dịch vụ ─► Form đặt lịch ─► Chọn ngày/ca ─► Liên hệ ─► Gửi ─► Màn "Đã lưu" ─► Tracking
                    │                                          │            │
   [F] lưới combo/dịch vụ/phòng           [F] chỉ có "cọc tạm tính X%",       [F] live không có
   lặp lại cho mỗi pet (dài gấp N)        không có chính sách hủy/hoàn         hướng dẫn trả cọc
                                                                              (QR chỉ ở mock)
```

| Bước | Lần đầu | Giờ cao điểm / lặp lại | Friction |
|---|---|---|---|
| Chọn dịch vụ | Ổn, card rõ | Không áp dụng | — |
| Thêm pet thứ 2 | Không biết phải cuộn qua toàn bộ lưới của pet 1 | Không áp dụng | O-012 |
| Cọc và chính sách | Không biết điều kiện hủy hay hoàn cọc | Không áp dụng | O-017 (phiên 02) |
| Sau khi gửi | Thấy số tiền cọc và hạn nhưng không biết trả bằng cách nào | Không áp dụng | O-016 (phiên 02) |
| Tracking | Badge hóa đơn hiện mã thô `UNPAID/PAID` | Không áp dụng | O-019 |

### 2.2 Lễ tân (B)

```
Overview ─► Danh sách đơn ─► [Chi tiết] dialog ─► Duyệt / Tiếp nhận pet / Phụ phí / Hóa đơn / Thu tiền / Bàn giao
   │              │                   │
 [F] link hàng đợi   [F] filter bị đổi   [F] header không có tên khách, giờ hẹn hay bước tiếp
 không mang filter   sau MỌI hành động   [F] form từng pet render dưới cùng, xa nút mở
 hay mã đơn          (về trạng thái mới, [F] mọi form mở sẵn: cọc, review, dời lịch, phụ phí, thu hồi
                     trang 1)            [F] thu hồi hóa đơn nằm TRƯỚC form thu tiền
```

| Bước | Lần đầu | Giờ cao điểm | Friction |
|---|---|---|---|
| Vào ca | Overview có "Đơn chờ duyệt" và "Sẵn sàng bàn giao", nhưng cả hai link đều dẫn về cùng `/staff/bookings` (mặc định lọc PENDING) | Bấm "Sẵn sàng bàn giao" lại ra danh sách PENDING | O-008 |
| Duyệt hàng đợi | Dễ | Sau mỗi lần duyệt, list nhảy sang CONFIRMED và trang 1, phải bấm "Chờ xác nhận" lại | **O-001** |
| Tiếp nhận pet | Bấm "Tiếp nhận Mochi" nhưng form xuất hiện sau toàn bộ danh sách pet, không cuộn tới | 3 pet × cuộn qua lại | **O-003** |
| Validate tiếp nhận | Chỉ có một câu lỗi chung | Phải đoán thiếu trường nào | O-009 |
| Thu tiền | Phải tự nhập "tiền khách đưa" và "tiền thối" | Dễ nhập sai lúc đông khách | O-015 (phiên 02) |
| Bàn giao | Handover ở cuối dialog, sau hóa đơn | Cuộn dài | O-004 |

### 2.3 KTV Spa (C)

```
Overview (5 pet đầu) ─► Care tasks ─► Bảng Kanban ─► [Mở công việc] ─► chi tiết render DƯỚI cả bảng
                                    │                                   │
                       [F] không sort theo hạn ca         [F] không scroll/focus; mobile cuộn rất xa
                       [F] card không có quick action     [F] hành động mặc định IN_PROGRESS = PAUSE
                                                          [F] chi tiết không có ghi chú sức khỏe/dị ứng
```

| Bước | Lần đầu | Giờ cao điểm | Friction |
|---|---|---|---|
| Tìm pet gấp | Badge hạn ca đã có (amber ≤30', rose quá hạn) | Cột không sort, pet quá hạn có thể nằm cuối cột | O-007 |
| Mở việc | Bấm xong "không thấy gì xảy ra" vì chi tiết nằm dưới board | Mỗi pet một lần cuộn dài, trên mobile tệ nhất | **O-002** |
| Báo xong | Select đang để "Tạm dừng", nút ghi "Xác nhận hành động" | Rủi ro bấm nhầm PAUSE | **O-005** |
| An toàn | Chi tiết không nhắc dị ứng hay sức khỏe | Không áp dụng | O-006 (W2-D1) |

---

## 3. Findings (O-xxx)

Thang mức độ: **P0** = gây thao tác sai hoặc mất ngữ cảnh lặp lại ở luồng chính · **P1** = chậm, dễ sai, cần sửa trước demo · **P2** = cải thiện · **P3** = nhỏ.
Mọi finding có bằng chứng **source** tại `0682c92`; chưa có finding nào được xác minh live.

### P0

**O-001 · Filter danh sách bị đổi sau mọi hành động trong dialog**
- File: `frontend/src/components/booking/LiveBookingWorkspace.vue:145-172` (`changed()`, cụ thể L157 `load(change.trangThai ? { trangThai } : {})`), `frontend/src/stores/workspace.js:54-56` (merge query và reset page).
- Evidence: Mỗi lần duyệt (→CONFIRMED), tiếp nhận (→IN_PROGRESS) hay thêm phụ phí (emit trạng thái hiện tại), danh sách bị lọc theo trạng thái mới và quay về trang 1.
- Impact: Lễ tân đang xử lý hàng đợi "Chờ xác nhận" hoặc "Hôm nay" mất view sau mỗi đơn. Đơn vừa duyệt biến khỏi tầm mắt và phải bấm preset lại. Ở giờ cao điểm điều này nhân lên theo số đơn.
- Root cause: `changed()` dùng trạng thái mới của đơn làm query lọc, thay vì reload với query hiện tại của người dùng.
- Fix đề xuất: reload giữ nguyên `store.query` và trang hiện tại, chỉ cập nhật lại bản ghi đã đổi (`load()` không truyền trạng thái). Nhỏ, khoảng 1–3 dòng.

**O-002 · Chi tiết công việc KTV render dưới toàn bộ board, không scroll hay focus**
- File: `frontend/src/components/care/LiveSpaCareTasks.vue:86-278` (section chi tiết), `:388-397` (`select()`).
- Evidence: Bấm "Mở công việc" chỉ set `selected`; section chi tiết nằm sau CareBoard. Ở mobile, board là 1 cột xếp chồng (`md:grid-cols-2 xl:grid-cols-4` trong `CareBoard.vue`), nên chi tiết nằm dưới tất cả card của mọi cột.
- Impact: Người dùng lần đầu tưởng nút không hoạt động. Người dùng lâu năm phải cuộn xuống rồi cuộn lên cho mỗi pet. Lỗi hành động hiển thị ở ErrorState đầu trang (L33-39) và focus nhảy lên đó, cách form rất xa.
- Root cause: chi tiết được thiết kế inline-below thay vì là một vùng làm việc gắn với lựa chọn.
- Fix đề xuất: đưa chi tiết vào PrimeVue `Drawer` (mobile full-screen, desktop bên phải 32–40rem). Nếu muốn nhỏ hơn: `scrollIntoView` và focus h2 chi tiết khi `select()`. Xem §6.2.

**O-003 · Form theo từng pet (tiếp nhận, đổi KTV, phát sinh, hủy pet) render sau toàn bộ danh sách pet**
- File: `frontend/src/components/booking/LiveSpaBookingDetail.vue:77-135` (cancel-pet, reassign, extra, intake L114-135); nút mở ở L66-73.
- Evidence: Form là khối chung đặt sau vòng `v-for` pet. Mở form không cuộn và không focus tới form.
- Impact: Với đơn 2–3 pet, form xuất hiện ngoài viewport ở 1366×768 (ước tính). Lễ tân mất ngữ cảnh "đang nhập cho bé nào", dễ nhập nhầm pet.
- Root cause: một state form dùng chung, render ở vị trí cố định.
- Fix đề xuất: render form inline ngay trong `<article>` của pet đang mở (cùng component và state, chỉ đổi vị trí), focus trường đầu tiên.

### P1

**O-004 · Dialog chi tiết đơn: header thiếu ngữ cảnh, mọi form mở sẵn, hành động chính bị chôn**
- File: `LiveSpaBookingDetail.vue:3` (h2 = mã · trạng thái), `:7-17` (form cọc), `:18-23` (review, textarea từ chối luôn hiện), `:24-33` (dời lịch luôn mở khi `canReschedule`, L449), `:167` FeesPanel, `:168` Invoice ở cuối. `LiveBookingFeesPanel.vue`: form tạo phụ phí luôn mở.
- Evidence: Trên một đơn CONFIRMED có cọc chờ thu, dialog chồng: form cọc → form dời lịch → danh sách pet → form từng pet → danger zone → form phụ phí → hóa đơn. Header không có tên khách, SĐT, giờ hẹn, số pet.
- Impact: Không trả lời được "bước tiếp theo là gì". Hành động chính (Tiếp nhận / Lập hóa đơn / Thu tiền / Bàn giao) nằm ở vị trí khác nhau tùy trạng thái và phải cuộn tìm.
- Root cause: dialog lớn lên theo từng feature (append section), không có tầng "tóm tắt + hành động chính".
- Fix đề xuất: phương án B ở §4.1 (header dính có tóm tắt, tab hoặc section, các form phụ thu gọn).

**O-005 · KTV: hành động mặc định của IN_PROGRESS là PAUSE; READY bị giấu trong select với nút chung chung**
- File: `LiveSpaCareTasks.vue:181-236` (select và "Xác nhận hành động"), `:390` và `:407` (`actions[0]` = PAUSE).
- Impact: Ý định chính của KTV đang làm (báo xong / READY) cần mở select và chọn đúng option. Nút không nói sẽ làm gì. Rủi ro bấm nhầm Tạm dừng.
- Fix đề xuất: thay select bằng nút tường minh theo trạng thái: `WAITING`→[Bắt đầu]; `IN_PROGRESS`→[Hoàn tất · Sẵn sàng bàn giao] (primary) + [Tạm dừng] (secondary); `PAUSED`→[Tiếp tục]. Giữ nguyên API `performCareAction`.

**O-006 · Chi tiết KTV không có ghi chú sức khỏe/dị ứng, risk hay cảnh báo; lại hiện tracking code + nút copy**
- File: `LiveSpaCareTasks.vue:102-115` (mã + copy); ghi chú sức khỏe chỉ có ở `CarePetCard.vue` (lấy từ log CHECK_IN, comment ghi DTO không có trường dị ứng).
- Impact: Thông tin an toàn chỉ có trên card nhỏ và mất khi mở chi tiết. Mã đơn không giúp KTV làm việc (UX-S3 đã nêu).
- Dependency: **W2-D1** (DTO E38 không có allergy). Trong phạm vi FE: render lại đúng note mà card đang dùng ở đầu chi tiết, không đổi API.

**O-007 · Board không sort theo hạn ca hay ưu tiên; card không có quick action**
- File: `frontend/src/components/care/CareBoard.vue` (`petsByState` không sort; grep `sort` trong `care/` và store không có kết quả), `CarePetCard.vue` (chỉ có nút "Mở công việc").
- Impact: Pet quá hạn có thể nằm cuối cột. KTV phải tự quét màu badge.
- Fix đề xuất: sort mỗi cột theo `hạn cuối ca` tăng dần (quá hạn lên đầu), khoảng 1 dòng `toSorted`. Quick action trên card là Should.

**O-008 · Overview lễ tân: link hàng đợi không mang filter; dòng lịch nhận không mở được đơn**
- File: `frontend/src/components/dashboard/OverviewWorkspace.vue:123,130` (cả hai `:to="bookingPath"`), `:85-97` (dòng arrival không phải link).
- Evidence: Workspace đã hỗ trợ `?code=` để mở dialog (`LiveBookingWorkspace.vue:190,193`) nhưng Overview không dùng.
- Fix đề xuất: dòng arrival `RouterLink :to="{ path: bookingPath, query: { code } }"`; link "Sẵn sàng bàn giao" mang query trạng thái (cần workspace đọc `route.query.trangThai`, vài dòng).

**O-009 · Validate tiếp nhận chỉ có một câu lỗi chung, không có lỗi theo trường**
- File: `LiveSpaBookingDetail.vue:563-568` (message "Nhập đủ thông tin thực tế, ảnh và đồng thuận của khách."); lỗi tổng ở L5 (focus lên đầu dialog).
- Fix đề xuất: kiểm từng trường, `aria-invalid` + message dưới trường, focus trường lỗi đầu tiên. Giữ error summary hiện có.

**O-010 · Hành động nguy hiểm đặt cạnh hành động thường**
- `LiveSpaBookingDetail.vue:72` "Hủy riêng thú cưng" dùng class `btn` giống "Đổi KTV"/"Thêm dịch vụ phát sinh".
- `LiveSpaInvoice.vue:55-62` form thu hồi (btn-danger + ô lý do luôn hiện) nằm **trước** form thu tiền L64-74.
- Fix đề xuất: chuyển "Hủy riêng" vào menu ⋯ hoặc dùng style `btn-danger` text; đưa thu hồi xuống dưới thu tiền và thu gọn sau nút "Thu hồi hóa đơn…".

**O-011 · `window.prompt` dùng cho thao tác nghiệp vụ (3 chỗ), không nhất quán với `ConfirmReasonDialog`**
- `LiveSpaBookingDetail.vue:342` (duyệt nhận sớm), `:435` (hủy dịch vụ phát sinh), `LiveBookingFeesPanel.vue` (hủy phụ phí, khoảng L128).
- Impact: Native prompt không có style và không validate. Đây là dialog lồng trong dialog không có focus management của app, trông như lỗi.
- Fix đề xuất: tái dùng `ConfirmReasonDialog.vue` (đã dùng cho hủy đơn ở L34-48).

**O-012 · Form tạo đơn tại quầy: tóm tắt và submit không dính, lưới catalog lặp theo từng pet**
- File: `LiveSpaBookingForm.vue:307-331` (aside chỉ sticky ở public; `internalMode` = `grid-cols-1` nên tóm tắt và submit nằm cuối dialog 56rem), `:30-184` (mỗi pet render đủ lưới combo/dịch vụ/phòng).
- Fix đề xuất: ở `internalMode`, đưa tổng tiền và nút "Tạo đơn" vào `#footer` của PrimeVue Dialog (luôn hiện). Lưới catalog: thu gọn pet đã chọn xong thành một dòng tóm tắt + "Sửa" (Should).

### P2

**O-013 · Thuật ngữ nội bộ ở form tiếp nhận và READY**
- "Mã hồ sơ tiêm chủng" (ID số) `LiveSpaBookingDetail.vue:130`; "Mã ngoại lệ ảnh Admin duyệt" (số) `LiveSpaCareTasks.vue:211-220`; mã thô "(CANCELLED)" `LiveSpaBookingDetail.vue:263`; "PAID" `LiveSpaInvoice.vue:47`; "#maPhuPhi" trong tiêu đề sửa phụ phí.
- Fix đề xuất: dùng nhãn tiếng Việt qua `formatEnumLabel`; ẩn trường ID sau "Có ngoại lệ do Admin duyệt?".

**O-014 · Mặc định danh sách là PENDING, không phải hôm nay; lọc ngày cần bấm "Lọc ngày" riêng; search chỉ trên trang đã tải (W2-D4)**
- `stores/workspace.js:11`, `LiveBookingWorkspace.vue:6-15` (toolbar 8 control), `:116` (shortcut comment).
- Ghi nhận: mặc định PENDING hợp lý cho buổi sáng, nhưng sau O-001 người dùng càng hay bị đẩy ra khỏi view. Chỉ sửa O-001, giữ mặc định.

**O-015 · Thu tiền: "khách đưa" và "tiền thối" nhập tay, không điền sẵn từ `conPhaiTra`** (`LiveSpaInvoice.vue:64-74`). **Dependency phiên 02.** UX đề xuất: prefill bằng `conPhaiTra`, tự tính tiền thối và chỉ hiển thị.

**O-016 · Customer (live): sau khi đặt, có số tiền và hạn cọc nhưng không có cách trả** (`CustomerBookingView.vue`: `PaymentQrPanel` chỉ khi `IS_MOCK_ENABLED`). **Dependency phiên 02.**

**O-017 · Form đặt lịch chỉ có "cần đặt cọc tạm tính X%" (`LiveSpaBookingForm.vue:319-321`), không có điều kiện hủy hay hoàn cọc trước khi gửi.** **Dependency phiên 02** (nội dung policy).

**O-018 · Card KTV có info box lồng (nested card)** `CarePetCard.vue` (box stone-50 cho Ca/Phụ trách/Hạn ca). Đề xuất: chuyển thành 1–2 dòng meta, đưa "Hạn cuối ca" lên cạnh tên pet.

### P3

**O-019** Tracking hiện mã thô `hoaDon.trangThaiThanhToan` (`CustomerTrackingView.vue:263`).
**O-020** Lỗi check-in hiện ở 2 vùng `role=alert` (L5 và L67), đọc lặp với screen reader (đã biết từ audit hợp nhất).
**O-021** W2-D3: đơn CANCELLED vẫn hiện section hóa đơn. W2-E3: input file log không reset sau khi lưu (`LiveSpaCareTasks.vue:239-259`). W2-E2: ảnh giấy tiêm upload lúc đặt không hiện ở đâu, nên lễ tân không đối chiếu được khi tiếp nhận.
**O-022** "Tải lại ca và danh mục" đặt đầu form tiếp nhận, trông như hành động chính.

---

## 4. Audit sâu dialog và workspace

### 4.1 `LiveSpaBookingDetail.vue` (dialog chi tiết đơn, 60rem/96vw)

**Section theo thứ tự render và điều kiện hiển thị**

| # | Section | Dòng | Hiện khi |
|---|---|---|---|
| 1 | h2 mã · trạng thái, `CustomerRiskBadge` | 3-4 | Luôn hiện |
| 2 | Error summary (focus) | 5 | Có lỗi |
| 3 | Panel cọc + form xác nhận cọc | 7-17 | Có `tienCoc`; form khi `CHO_THU` + `DEPOSIT_CONFIRM` |
| 4 | Review: textarea lý do, Xác nhận / Từ chối | 18-23 | `PENDING` + `BOOKING_APPROVE` |
| 5 | Form dời lịch (mở sẵn) | 24-33 | `canReschedule` (L449) |
| 6 | `ConfirmReasonDialog` (dialog lồng) | 34-48 | Khi bấm hủy hoặc no-show |
| 7 | Mỗi pet: dịch vụ, "Hủy dịch vụ", phụ trách, cân chốt, nút hành động | 50-76 | Luôn hiện |
| 8 | Form hủy pet / đổi KTV / phát sinh / **tiếp nhận** | 77-135 | Khi đang mở cho một pet |
| 9 | Danger zone: hủy / no-show | 136-166 | Theo quyền và thời gian |
| 10 | `LiveBookingFeesPanel` | 167 | Luôn hiện, form tạo mở sẵn |
| 11 | `LiveSpaInvoice` (hóa đơn, QR, thu hồi, thu tiền, bàn giao) | 168 | Luôn hiện (cả khi CANCELLED, W2-D3) |

**Checklist**

| Tiêu chí | Kết quả | Ghi chú |
|---|---|---|
| Nội dung hiện sai thời điểm | Có | Phụ phí và hóa đơn hiện ở PENDING; form dời lịch mở sẵn; hóa đơn hiện ở CANCELLED |
| Quá nhiều form trong một dialog | Có | Tối đa khoảng 7 form cùng lúc |
| Cuộn dài mới tới hành động chính | Có | Thu tiền và bàn giao ở cuối |
| Dialog lồng | Có | `ConfirmReasonDialog` (chấp nhận được, một cấp), remove-pet, 3 × `window.prompt` (không chấp nhận) |
| Focus trap | PrimeVue Dialog có trap | Form mở không nhận focus; lỗi kéo focus về đầu (L5) |
| Overflow | Bảng hóa đơn 7 cột trong 96vw trên 390px | Ước tính cần cuộn ngang; chưa kiểm live |
| Mất ngữ cảnh | Có | Header không có khách/giờ; form pet xa pet (O-003) |
| Nguy hiểm cạnh thường | Có | O-010 |
| Bước tiếp theo rõ không | Không | Không có hành động chính theo trạng thái |
| Lỗi chỉ chỗ sửa | Một phần | Có error summary; tiếp nhận không có lỗi theo trường (O-009) |

**So sánh phương án**

| | A. Giữ dialog + progressive disclosure | **B. Dialog có header/action bar dính + tab** | C. Drawer hoặc trang chi tiết riêng |
|---|---|---|---|
| Mô tả | Thu gọn form phụ sau nút, form pet inline | A + header dính (khách, giờ, pet, trạng thái, nút chính) + tab "Thú cưng · Phí & hóa đơn · Lịch sử/Hủy" | Route `/staff/bookings/:code` hoặc Drawer phải |
| Giải quyết | O-003, O-004 một phần, O-010 | O-003, O-004, O-010, cuộn dài | Như B, giữ được list bên cạnh (drawer) |
| Effort | 1–1.5 ngày | 2–2.5 ngày | 3–4 ngày (route, deep link, back) |
| Regression risk | Thấp | Trung bình (test chọn theo `data-testid` vẫn giữ; test giả định "mọi thứ hiển thị cùng lúc" phải mở tab) | Cao (đổi điều hướng, `?code=`, `petspa-workspace-updated`) |
| Tái dùng | Toàn bộ | PrimeVue `Dialog` (`#header`/`#footer`) + `Tabs` (đã có PrimeVue 4) | `Drawer` PrimeVue |

**Khuyến nghị: B, triển khai theo hai lớp.** Lớp 1 (Must) = A: form inline theo pet, thu gọn form phụ, đổi chỗ thu hồi, header tóm tắt. Lớp 2 (Should) = tab + action bar dính. Lý do: dialog đang là mental model của quầy (mở đơn → làm → đóng), nên giữ. Vấn đề nằm ở cấu trúc bên trong, không phải ở container. C tốn effort và rủi ro điều hướng quá lớn khi còn 14 ngày.

### 4.2 `LiveSpaCareTasks.vue` + `CareBoard.vue` + `CarePetCard.vue` (workspace KTV)

| # | Section | Dòng | Hiện khi |
|---|---|---|---|
| 1 | Header: select trạng thái, Tải lại | 3-31 | Luôn hiện |
| 2 | ErrorState | 33-39 | Có lỗi (cũng là chỗ báo lỗi hành động) |
| 3 | Phân trang (nằm trên board) | 49-71 | Nhiều trang |
| 4 | CareBoard (toggle Bảng/Danh sách, Của tôi/Tất cả cho admin, lọc ca) | 75-83 | Luôn hiện |
| 5 | Chi tiết: mã + copy, dịch vụ/thành phần + "Hoàn tất bước/dịch vụ" | 86-178 | Có `selected` |
| 6 | Form hành động: select + "Xác nhận hành động" (+ ảnh/ngoại lệ khi READY) | 181-236 | Có hành động |
| 7 | Form log | 239-259 | `selected` |
| 8 | Lịch sử log | 262-277 | `selected` |

| | A. Scroll và focus khi chọn | **B. Drawer (PrimeVue `Drawer`)** | C. Trang riêng `/staff/care-tasks/:id` |
|---|---|---|---|
| Giải quyết | O-002 một phần (vẫn phải cuộn lại để chọn pet khác) | O-002 hoàn toàn; board vẫn còn phía sau | O-002, có deep link |
| Mobile một tay | Trung bình | Tốt (full-screen, nút chính dính đáy) | Tốt |
| Effort | 0.25 ngày | 1 ngày | 2 ngày |
| Risk | Rất thấp | Thấp–TB (test tìm section chi tiết trong DOM; Drawer teleport) | TB |

**Khuyến nghị: B (Drawer).** Nếu thiếu thời gian thì làm A như bước đệm. Kèm theo: nút hành động tường minh (O-005), ghi chú sức khỏe ở đầu drawer (O-006), sort theo hạn (O-007).

### 4.3 `LiveSpaInvoice.vue`

Section: nút lập hóa đơn (L7) → bảng 7 cột (L17-43) → tổng 1 dòng (L44) → zero-due (L46) → QR (L51) → **thu hồi (L55)** → **thu tiền (L64)** → note bàn giao (L75) → bàn giao từng pet (L76-80).
**Khuyến nghị: A (giữ nguyên, sắp lại).** Thứ tự đề xuất: Tổng phải trả (to, nổi bật) → Thu tiền → Bàn giao → bảng dòng (thu gọn trên mobile còn 3 cột Khoản · SL · Thành tiền) → "Thu hồi hóa đơn…" thu gọn cuối cùng. Logic tiền và khóa giữ nguyên (phiên 02).

### 4.4 `LiveBookingFeesPanel.vue`

Luôn hiện "Chưa có phụ phí nào" và form tạo mở sẵn. **Khuyến nghị: A.** Đóng form sau nút "+ Thêm phụ phí"; thay `window.prompt` bằng `ConfirmReasonDialog`; bỏ `#maPhuPhi` khỏi tiêu đề. Emit `changed` vẫn giữ, nhưng nhờ O-001 không còn đổi filter.

### 4.5 `LiveSpaBookingForm.vue`

Public: có error summary với anchor (tốt), có mobile sticky submit (tốt). Vấn đề: lưới lặp theo pet (O-012), thiếu chính sách (O-017).
Internal (quầy): tóm tắt và submit không dính (O-012).
**Khuyến nghị: A.** Thêm `#footer` dính cho `internalMode`; thu gọn pet đã chọn xong. Không đổi bước nghiệp vụ.

### 4.6 `LiveBookingWorkspace.vue` (danh sách lễ tân)

**Khuyến nghị: A.** Sửa O-001. Thêm một dòng "Bước tiếp" trên mỗi card (suy từ trạng thái: Chờ duyệt / Chờ tiếp nhận N bé / Đang chăm sóc / Sẵn sàng bàn giao / Chờ thu tiền) và đổi nút "Chi tiết" thành nhãn đó. Bỏ nút "Lọc ngày" bằng cách áp ngày khi `change` (Should).

---

## 5. Bảng hiển thị hành động theo trạng thái và capability

Nguồn: `LiveSpaBookingDetail.vue:18,24,64-73,449`, `LiveSpaInvoice.vue:7,55,64,76`, `LiveSpaCareTasks.vue:181-236`, `utils/permissions.js`. Role mặc định: RECEPTION = `BOOKING_READ/MANAGE` → APPROVE/CREATE/RESCHEDULE; quyền tiền (`INVOICE_*`, `DEPOSIT_*`) phải được cấp rõ qua `user.quyen`. SPA = `CARE_UPDATE`.

| Hành động | Booking state | Pet state | Capability | Hiện tại | Đề xuất vị trí |
|---|---|---|---|---|---|
| Xác nhận đơn | PENDING | — | BOOKING_APPROVE | Panel giữa dialog | **Primary trong action bar** |
| Từ chối đơn | PENDING | — | BOOKING_APPROVE | Cạnh Xác nhận, textarea luôn hiện | Secondary → mở `ConfirmReasonDialog` |
| Dời lịch | PENDING/CONFIRMED | mọi pet NOT_ARRIVED | BOOKING_RESCHEDULE | Form mở sẵn | Nút "Dời lịch…" → mở form |
| Xác nhận cọc | có cọc CHO_THU | — | DEPOSIT_CONFIRM | Form mở sẵn đầu dialog | Primary khi đơn có cọc chờ thu, form mở theo nút |
| Tiếp nhận pet | CONFIRMED/IN_PROGRESS | NOT_ARRIVED | CHECKIN_PERFORM | Nút trong pet, form dưới cùng | **Primary trong pet**, form inline |
| Đổi KTV | — | WAITING/IN_PROGRESS/PAUSED | CHECKIN_PERFORM | Nút trong pet | Secondary trong pet |
| Thêm dịch vụ phát sinh | — | WAITING/IN_PROGRESS/PAUSED, chưa có HĐ active | INVOICE_CREATE | Nút trong pet | Secondary trong pet |
| Hủy riêng thú cưng | — | ≠DONE/CANCELLED, chưa có HĐ active | PET_CANCEL_LINE | Nút thường | Menu ⋯ / text danger |
| Duyệt nhận sớm | — | READY, còn >1 pet active | EARLY_HANDOVER_APPROVE | `window.prompt` | `ConfirmReasonDialog` |
| Trả pet đã hủy | — | CANCELLED, chưa trả | PET_HANDOVER | Nút thường | Giữ |
| Thêm phụ phí | CONFIRMED/IN_PROGRESS | — | (Fees panel) | Form mở sẵn | Nút "+ Thêm phụ phí" |
| Lập hóa đơn | (canCreate) | — | INVOICE_CREATE | Đầu section hóa đơn | **Primary trong action bar** khi đủ điều kiện |
| Thu tiền | HĐ UNPAID, `conPhaiTra>0` | — | INVOICE_COLLECT | Sau form thu hồi | **Primary**, đặt trước thu hồi |
| Thu hồi hóa đơn | HĐ UNPAID | — | INVOICE_REVOKE | Trước thu tiền, mở sẵn | Cuối, thu gọn "Thu hồi…" |
| Bàn giao pet | HĐ PAID | READY | PET_HANDOVER | Cuối dialog | **Primary** khi HĐ PAID |
| Hủy đơn / No-show | theo D-rules | — | (danger zone) | Danger zone riêng (UX-019) | Giữ, đặt trong tab "Lịch sử/Hủy" |
| KTV: Bắt đầu | — | WAITING | CARE_UPDATE | Select | **Nút primary** |
| KTV: Hoàn tất · Sẵn sàng | — | IN_PROGRESS | CARE_UPDATE (+ ảnh hoặc ngoại lệ) | Ẩn trong select, mặc định PAUSE | **Nút primary** |
| KTV: Tạm dừng / Tiếp tục | — | IN_PROGRESS / PAUSED | CARE_UPDATE | Select | Secondary / primary |
| KTV: Thêm log, ảnh | — | đang làm | CARE_UPDATE, PHOTO_UPLOAD | Form riêng dưới | Giữ, đặt sau nút hành động |

**Quy tắc "một hành động chính":** action bar luôn hiện **đúng một** nút primary, chọn theo thứ tự ưu tiên: Xác nhận đơn → Xác nhận cọc → Tiếp nhận (pet đầu tiên còn NOT_ARRIVED) → Lập hóa đơn → Thu tiền → Bàn giao. Đây là hàm thuần (state, capability) → action, nên test bằng Vitest được.

---

## 6. Đề xuất layout (Before/After) cho màn P0

Giữ style hiện tại: `panel`, `btn`, `btn-primary`, `btn-danger`, `badge`, `muted`. Không thêm card lồng, gradient hay pill trang trí.

### 6.1 Dialog chi tiết đơn (lễ tân), 1366×768

**Before** (suy từ source, đơn CONFIRMED 2 pet, cọc chờ thu):
```
┌ PNS-8F2K · Đã xác nhận   [Rủi ro] ─────────────────────────── ✕ ┐
│ [lỗi tổng nếu có]                                               │
│ ┌ Cọc 300.000đ · Chờ thu ─ form: số tiền, phương thức, [Xác nhận cọc] ┐
│ ┌ Dời lịch ─ ngày, ca, [Dời lịch] ─────────────────────────────┐ │  ← mở sẵn
│ ┌ Mochi · Spa cơ bản [Hủy dịch vụ] ──────────────────────────┐   │
│ │ [Tiếp nhận Mochi] [Hủy riêng thú cưng]                     │   │
│ ┌ Bơ · Combo + Hotel ────────────────────────────────────────┐   │
│ │ [Tiếp nhận Bơ] [Hủy riêng thú cưng]                        │   │
│ ┌ Tiếp nhận ─ ca, KTV, cân, lông, sức khỏe, giá, ảnh, mã HS tiêm… ┐ │  ← form của AI? (xa nút)
│ ┌ Hủy / no-show ─────────────────────────────────────────────┐   │
│ ┌ Phụ phí ─ "Chưa có phụ phí nào" + form tạo mở sẵn ─────────┐   │
│ ┌ Hóa đơn ─ [Lập hóa đơn] … ─────────────────────────────────┐   │  ← cuộn ~3–4 màn (ước tính)
└─────────────────────────────────────────────────────────────────┘
```

**After** (phương án B):
```
┌ Nguyễn Lan · 09xx…123 · 14:00 Ca 2 · 2 bé      Đã xác nhận   ✕ ┐  ← header dính
│ PNS-8F2K  [Rủi ro]          Bước tiếp: Thu cọc 300.000đ          │
│ ─ Thú cưng (2) ─┬─ Phí & hóa đơn ─┬─ Lịch sử & hủy ─            │
│                                                                 │
│ Mochi · Spa cơ bản                 Chưa đến    [Tiếp nhận]  ⋯   │
│ Bơ · Combo + Hotel                 Chưa đến    [Tiếp nhận]  ⋯   │
│   └ (khi bấm) form tiếp nhận INLINE ngay dưới Bơ, focus ô "Cân" │
│      lỗi hiện dưới từng trường                                  │
│                                                                 │
├─────────────────────────────────────────────────────────────────┤
│ [Dời lịch…]                                [ Xác nhận cọc ]     │  ← action bar dính (#footer)
└─────────────────────────────────────────────────────────────────┘
⋯ = Đổi KTV · Thêm dịch vụ phát sinh · Hủy riêng thú cưng (đỏ, tách bằng divider)
Tab "Phí & hóa đơn": Tổng phải trả → Thu tiền → Bàn giao → bảng dòng → [Thu hồi hóa đơn…]
```

### 6.2 Workspace KTV, mobile 390

**Before:**
```
┌ Công việc chăm sóc  [trạng thái▾][Tải lại] ┐
│ (phân trang)                               │
│ ── Chờ thực hiện ──                        │
│ ┌ Mochi  M · Chó  ┌ box lồng ┐ [Mở công việc]┐
│ ┌ Bơ …            └──────────┘ [Mở công việc]┐
│ ── Đang làm ── … ── Tạm dừng ── … ── Sẵn sàng ──
│        ↓ (cuộn qua mọi card)               │
│ PNS-8F2K [copy]                            │
│ Dịch vụ … [Hoàn tất bước]                  │
│ Hành động: [Tạm dừng ▾] [Xác nhận hành động]│  ← mặc định PAUSE
│ Log …                                      │
└────────────────────────────────────────────┘
```

**After** (Drawer full-screen trên mobile):
```
Board                                   Drawer (sau khi chạm card)
┌ ── Đang làm (3) ── sort theo hạn ─┐   ┌ ← Mochi · Chó M · 5,2kg     ┐
│ Mochi · Quá hạn 10'          [›]  │   │ ⚠ Dị ứng/sức khỏe: …        │ ← đầu drawer
│ Spa cơ bản · Ca 2 · Bạn           │   │ Hạn ca: còn 25'             │
│ Bơ · còn 40'                 [›]  │   │ ─ Các bước ─                │
│ …                                 │   │ ☑ Tắm  ☐ Sấy  [Hoàn tất bước]│
└───────────────────────────────────┘   │ ─ Nhật ký ─ [+ Ghi chú/ảnh] │
                                        ├─────────────────────────────┤
                                        │ [Tạm dừng] [Hoàn tất·Sẵn sàng]│ ← dính đáy, ≥44px, vùng ngón cái
                                        └─────────────────────────────┘
```

### 6.3 Danh sách lễ tân (card)

```
Before: PNS-8F2K / 14:00 · Đã xác nhận / Nguyễn Lan 09xx / 2 bé …        [Chi tiết]
After : Nguyễn Lan · 14:00 Ca 2 · 2 bé                 Đã xác nhận
        PNS-8F2K · 09xx…123                     [Tiếp nhận 2 bé ›]   ← nhãn = bước tiếp
```

---

## 7. Đánh giá thực tế: số liệu

> **Không có số đo live** (§0). Bảng dưới là **ước tính từ code**: đếm click theo template và ước lượng cuộn theo thứ tự section, giả định viewport 1366×768 và đơn 2 pet. Phải đo lại khi có môi trường.

| Tác vụ | Hiện tại (ước tính) | Sau đề xuất (ước tính) | Cơ sở |
|---|---|---|---|
| Lễ tân duyệt 10 đơn PENDING liên tiếp | 3 click/đơn (Chi tiết, Xác nhận, bấm lại "Chờ xác nhận") ≈ 30 click + 10 lần reload danh sách | 2 click/đơn ≈ 20 | O-001 |
| Tiếp nhận 1 pet | 2 click mở + 1–2 lần cuộn tìm form + khoảng 9 trường + ảnh + Xác nhận | 2 click mở, 0 cuộn tìm form | O-003 |
| KTV IN_PROGRESS → READY (mobile) | Mở công việc + cuộn qua board (nhiều màn) + mở select + chọn READY + ảnh + Xác nhận ≈ 5 click + cuộn | Chạm card + "Hoàn tất·Sẵn sàng" + ảnh ≈ 3 | O-002, O-005 |
| Thu tiền và bàn giao | Cuộn tới cuối dialog qua phụ phí và thu hồi | Tab "Phí & hóa đơn", thu tiền ở đầu | O-004, O-010 |
| Số dialog mở/đóng mỗi đơn | 1 dialog + tối đa 3 `window.prompt` + 1 `ConfirmReasonDialog` | 1 dialog + `ConfirmReasonDialog` khi cần | O-011 |

**Ghi nhớ giữa màn hình (memory load):** lễ tân phải nhớ đang ở filter nào (O-001), form đang nhập cho pet nào (O-003), và phải tự tính tiền thối (O-015). KTV phải nhớ dị ứng đọc trên card khi đã mở chi tiết (O-006).

**Mật độ / touch:** 44px đã đạt từ Wave 2 (baseline). Toolbar workspace có 8 control nên sẽ wrap nhiều hàng ở 768 (suy từ flex-wrap, chưa đo).

**Loading/error/empty/retry:** đã có uncertain-retry (`useSpaCommand`), ErrorState và "Trống". Thiếu: lỗi hành động KTV hiển thị xa form (O-002); lỗi tiếp nhận không theo trường (O-009).

**Copy tiếng Việt:** lẫn mã thô `CANCELLED`, `PAID`, `UNPAID` và thuật ngữ "Mã hồ sơ", "Mã ngoại lệ" (O-013, O-019). Động từ trên nút chưa nhất quán ("Xác nhận hành động" so với "Xác nhận đơn").

---

## 8. Component: giữ / bỏ / gộp / chuyển

| Component / phần | Quyết định | Lý do |
|---|---|---|
| `ConfirmReasonDialog` | **Giữ và mở rộng dùng** | Thay 3 × `window.prompt` |
| `useSpaCommand`, error summary | Giữ | Retry và idempotency tốt |
| `CustomerRiskBadge`, `CustomerLookupPanel`, `BookingSlotPicker` | Giữ | — |
| `CarePetCard` info box lồng | **Bỏ box**, chuyển thành dòng meta | Nested card |
| `CarePetCard` nút "Mở công việc" | Giữ, cả card bấm được | Target lớn hơn |
| Tracking code + copy trong chi tiết KTV | **Bỏ** (hoặc chuyển xuống meta nhỏ) | KTV không dùng |
| Select hành động KTV | **Bỏ**, thay bằng nút theo trạng thái | O-005 |
| Form tiếp nhận / đổi KTV / phát sinh / hủy pet | **Chuyển** vào trong `<article>` của pet | O-003 |
| Nút pet phụ (Đổi KTV, Phát sinh, Hủy riêng) | **Gộp** vào menu ⋯ | Giảm nhiễu, tách danger |
| Form thu hồi hóa đơn | **Chuyển** xuống cuối, thu gọn | O-010 |
| Form dời lịch, tạo phụ phí, xác nhận cọc | **Thu gọn** sau nút | Progressive disclosure |
| Tổng tiền + submit form quầy | **Chuyển** vào `#footer` Dialog | O-012 |
| Nút "Lọc ngày" | Bỏ (Should), áp khi đổi ngày | Bớt 1 click |

---

## 9. Có thực sự cần redesign không?

**Không cần redesign tổng thể.** Visual system (Wave 1/2) ổn và quen tay. Vấn đề nằm ở **kiến trúc thông tin bên trong 2 vùng làm việc**: dialog chi tiết đơn và workspace KTV. Cụ thể là thứ tự section, vị trí form và hành động chính, cộng thêm **một lỗi logic UX** (O-001). Toàn bộ đề xuất tái dùng component sẵn có (PrimeVue `Dialog #header/#footer`, `Tabs`, `Drawer`, `ConfirmReasonDialog`) và **không đổi API hay nghiệp vụ**. Một restructure có trọng tâm là đủ; làm redesign trong 14 ngày sẽ đem rủi ro regression cao hơn lợi ích.

---

## 10. Top 10 thay đổi có tác động cao nhất

| # | Thay đổi | Finding | Effort | Risk |
|---|---|---|---|---|
| 1 | Giữ filter và trang sau hành động | O-001 | XS (≤0.25d) | Thấp |
| 2 | Chi tiết KTV vào `Drawer` (tối thiểu: scroll và focus) | O-002 | S–M (0.25–1d) | Thấp–TB |
| 3 | Nút hành động KTV tường minh, READY là primary | O-005 | S (0.5d) | Thấp |
| 4 | Form theo pet render inline + focus | O-003 | S (0.5d) | Thấp |
| 5 | Header dính tóm tắt + action bar "một hành động chính" | O-004 | M (1d) | TB |
| 6 | Đổi chỗ thu tiền/thu hồi; "Hủy riêng" vào menu ⋯ | O-010 | S (0.25–0.5d) | Thấp |
| 7 | Thay `window.prompt` bằng `ConfirmReasonDialog` | O-011 | S (0.5d) | Thấp |
| 8 | Sort board theo hạn ca + note sức khỏe ở đầu chi tiết | O-007, O-006 | XS–S (0.25d) | Thấp |
| 9 | Lỗi theo trường ở form tiếp nhận | O-009 | S (0.5d) | Thấp |
| 10 | Footer dính cho form quầy; Overview link mang `?code=`/filter | O-012, O-008 | S (0.5d) | Thấp |

---

## 11. Effort, dependency, AC và regression

### 11.1 Dependency

| Finding | Phụ thuộc | Ghi chú |
|---|---|---|
| O-006 dị ứng | **W2-D1** / backend DTO E38 | FE chỉ render note đã có; trường allergy cần amendment (Schema Amendment Protocol) |
| O-015 tiền thối, O-016 hướng dẫn trả cọc, O-017 chính sách | **Phiên 02 (Billing)** | UX đề xuất, phiên 02 quyết nghiệp vụ và copy |
| Slot/ca trong form, dời lịch | **Phiên 04 (Scheduling)** | Không đổi `BookingSlotPicker` |
| Pet có Hotel: tab và điều hướng | **Phiên 01 (Hotel)** | Tab "Thú cưng" chỉ hiển thị, không đổi logic phòng |
| O-021 W2-E2 ảnh giấy tiêm | Backend có trả URL hay không | Cần kiểm contract trước |

### 11.2 Acceptance criteria (Must)

- **AC-1 (O-001):** Ở filter "Chờ xác nhận" trang 2, sau khi xác nhận một đơn, danh sách vẫn ở filter "Chờ xác nhận" trang 2 (đơn vừa duyệt biến mất khỏi list theo dữ liệu); tương tự với "Hôm nay" + tất cả trạng thái sau khi tiếp nhận.
- **AC-2 (O-002):** Chạm "Mở công việc" ở 390px làm vùng chi tiết hiện trong viewport ngay lập tức và focus vào tiêu đề chi tiết. Đóng thì focus trở về card đã mở.
- **AC-3 (O-005):** Pet IN_PROGRESS hiện nút "Hoàn tất · Sẵn sàng bàn giao" là primary và "Tạm dừng" là secondary; không còn select. Pet WAITING hiện "Bắt đầu"; PAUSED hiện "Tiếp tục".
- **AC-4 (O-003):** Bấm "Tiếp nhận Bơ" (pet thứ 2) làm form hiện ngay dưới Bơ và focus trường đầu; form có nhãn tên pet.
- **AC-5 (O-010):** Ở hóa đơn UNPAID, form thu tiền đứng trước thu hồi; thu hồi chỉ mở khi bấm "Thu hồi hóa đơn…".
- **AC-6 (O-007):** Trong mỗi cột, pet quá hạn đứng đầu, sau đó là hạn tăng dần.

### 11.3 Kịch bản regression (chạy Vitest hiện có + kiểm thủ công)

1. Toàn bộ flow 1a–10 của audit hợp nhất (duyệt → tiếp nhận → chăm sóc → READY → hóa đơn → thu → bàn giao) với 2 pet.
2. Uncertain-retry: mất mạng giữa lúc xác nhận đơn hoặc thu tiền thì nút "Thử lại…" vẫn hiện đúng chỗ mới.
3. Capability: RECEPTION không có `INVOICE_COLLECT` thì không thấy thu tiền; SPA không thấy hành động quầy; admin "Của tôi/Tất cả".
4. `?code=` deep link từ notification vẫn mở đúng dialog; `petspa-workspace-updated` vẫn reload.
5. Focus trap: Dialog + `ConfirmReasonDialog` lồng, Esc đóng đúng tầng; Drawer KTV trả focus.
6. READY không ảnh: vẫn yêu cầu ảnh hoặc ngoại lệ; lỗi hiện cạnh nút (không chỉ ở đầu trang).
7. Test hiện có chọn theo `data-testid` (`checkin-*`, `reassign-*`, `payment-form`, `revoke-invoice-form`…) phải giữ nguyên testid khi di chuyển markup.

### 11.4 Cần làm để chuyển bằng chứng sang live

Chạy FE→API Staging (`.env` demo, **worker tắt**). Người dùng tự đăng nhập lễ tân và KTV trong browser pane. Audit viên chỉ điều hướng, mở dialog và resize 1440/1366/768/390/360, không bấm submit. Đo lại §7 và cập nhật cột **L** ở §1.

---

## 12. Must / Should / Deferred

| Must (trước demo) | Should | Deferred |
|---|---|---|
| O-001 giữ filter | O-004 lớp 2: tab + action bar dính | Phương án C (trang chi tiết riêng) |
| O-002 Drawer hoặc scroll+focus KTV | O-008 Overview link `?code=`/filter | Trường allergy backend (W2-D1, cần amendment) |
| O-005 nút hành động KTV | O-009 lỗi theo trường | O-015/16/17 (phiên 02 quyết) |
| O-003 form pet inline | O-011 bỏ `window.prompt` | W2-D4 search server-side |
| O-010 thứ tự thu tiền/thu hồi + tách danger | O-012 footer form quầy, thu gọn pet đã chọn | Quick action trên card KTV |
| O-007 sort theo hạn + O-006 note sức khỏe ở chi tiết | O-013/O-019 nhãn tiếng Việt | O-014 bỏ "Lọc ngày", đổi mặc định |
| O-004 lớp 1: header tóm tắt (khách, giờ, số bé, bước tiếp) | O-018 bỏ box lồng | O-021 W2-E2/E3 |

---

## 13. Đề xuất phạm vi cho 1 thành viên, 3–5 ngày

**Mục tiêu:** sửa đúng các điểm gây sai thao tác và mất ngữ cảnh ở 2 vùng làm việc chính, không đổi API, nghiệp vụ hay style.

| Ngày | Việc | File | Kiểm |
|---|---|---|---|
| 1 | O-001 giữ filter và trang (test Vitest store/workspace trước theo TDD). O-007 sort theo hạn. O-010 đổi thứ tự hóa đơn + "Hủy riêng" dùng style danger/menu | `LiveBookingWorkspace.vue`, `stores/workspace.js`, `CareBoard.vue`, `LiveSpaInvoice.vue`, `LiveSpaBookingDetail.vue` | AC-1, AC-5, AC-6 |
| 2 | O-005 nút hành động KTV theo trạng thái. O-006 render note sức khỏe ở đầu chi tiết, bỏ mã + copy | `LiveSpaCareTasks.vue` | AC-3 |
| 3 | O-002 chi tiết KTV vào PrimeVue `Drawer` (fallback: scroll+focus), action bar dính đáy trên mobile | `LiveSpaCareTasks.vue` | AC-2, regression 5–6 |
| 4 | O-003 form pet inline + focus; O-004 lớp 1 header tóm tắt "Bước tiếp" (hàm thuần + unit test) | `LiveSpaBookingDetail.vue` (+1 util nhỏ nếu cần) | AC-4, regression 1–4, 7 |
| 5 (dự phòng) | O-011 thay `window.prompt` bằng `ConfirmReasonDialog`; chạy toàn bộ Vitest + flow 1a–10 thủ công trên Staging | `LiveSpaBookingDetail.vue`, `LiveBookingFeesPanel.vue` | Toàn bộ §11.3 |

**Ngoài phạm vi gói này:** tab hóa dialog (lớp 2), mọi thay đổi tiền/cọc/chính sách (phiên 02), slot (phiên 04), Hotel (phiên 01), trường allergy backend.
