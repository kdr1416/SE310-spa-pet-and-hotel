# Sprint 3 — Spec chỉnh sửa sau đối chiếu commit, wave và dependency

**Ngày:** 12/12/2026, Asia/Saigon. **Trạng thái: đã duyệt spec và implementation plan v2.1; Task 2–5 đã triển khai và Fix verified theo evidence; full suite còn 17 lỗi baseline. Chưa nghiệm thu S3-W1, đã được phép commit/push/tạo draft PR; chưa merge.**

**Sửa v2:** đối chiếu và xử lý 3 finding P2 + 4 finding P3 từ review độc lập của Astra. Bảng phản hồi từng finding ở mục 11. Chỉ sửa tài liệu này; các quyết định nghiệp vụ đề xuất vẫn chờ duyệt.

Tài liệu bổ sung cho [spec Sprint 3](2026-12-03-sprint3-enterprise-readiness-design.md) và [implementation plan](../plans/2026-12-03-sprint3-enterprise-readiness-plan.md). Nguồn chuẩn về API và nghiệp vụ vẫn là [api-contract](../../design/api-contract.md), [scope-and-decisions](../../requirements/scope-and-decisions.md). Chưa sửa nội dung đã duyệt của các tài liệu đó.

**Execution 12/12/2026:** người dùng đã duyệt implementation plan v2.1. Task 2–5 đã triển khai trong hai checkout fix; snapshot/phát hiện ban đầu bên dưới giữ làm lịch sử. Kết quả thực tế và các gate còn mở ở [evidence](../reviews/2026-12-03-sprint3/integration-corrections-evidence.md); đã được phép commit/push/tạo draft PR; chưa merge, chưa nghiệm thu S3-W1.

## 1. Mục tiêu và giới hạn kết luận

Xác định commit nào thuộc wave nào, phần nào đã có code nhưng còn thiếu dependency/nghiệm thu, các lỗi cần sửa và thứ tự tháo điểm chặn. Không đồng nhất “đã merge”, “test hiện có pass” và “hoàn tất acceptance criteria”.

Snapshot được kiểm tra: `origin/develop = 79f7b67`, phạm vi `b4fb3e9..79f7b67`, 43 file; `origin/feat/sprint3-enterprise-readiness = cb21909`. Review dùng checkout riêng, không sửa code sản phẩm hoặc lịch sử Git.

Các mốc “ngày 1”, “cuối tuần 2/3” trong plan là mốc tương đối; chưa có đủ dữ liệu để kết luận task trễ lịch chỉ từ ngày commit. Commit author cũng không chứng minh phân công TV2–TV4 hoặc trạng thái approve.

## 2. Kết luận đối chiếu commit với plan

| Commit | Nội dung thực tế | Vị trí trong plan | Kết luận |
|---|---|---|---|
| `57318f1`, được merge bằng `c4c3d0d` / PR #53 | Catalog Admin: E30a/b, E31a/b, E32 | **S3-C1, Wave 2** | Đúng scope 5 operation. Đã merge sớm so với nhóm wave, không phải task Wave 1. Có 2 lỗi P2 ở mục 5. |
| `0193131` | Điểm/tải việc và xếp hạng E14 | S3-A1, Wave 1 | Các deliverable chính có mặt; còn lỗi cộng thời lượng HUY và khoảng trống kiểm thử. |
| `79280cb` | E69 KPI, ReportPeriod, E27 `soPetDuocGan` | S3-A2, Wave 1 | Cấu trúc module, quyền, helper và field additive khớp plan; còn lỗi phút dịch vụ HUY. |
| `c24f58c` | UI đề xuất phân công, cảnh báo, KPI | S3-U3, Wave 1 | Đã nối A1/A2; phần cảnh báo còn chờ R1, presentation còn chờ U0. Chưa đủ điều kiện nghiệm thu toàn bộ U3. |
| `707d239` | Màn Admin khách cần lưu ý | S3-U3, Wave 1 | UI và test fixture đã có; E67/E68 còn planned và chưa có backend trong snapshot. Không coi fixture pass là live end-to-end hoàn tất. |
| `79f7b67` / PR #57 | Merge A1/A2/U3 vào develop | Tích hợp nhiều task Wave 1 | Là commit tích hợp, không phải bằng chứng S3-W1 đã thực hiện. |

`c4c3d0d` được tạo ngày 12/12; commit triển khai Catalog `57318f1` được viết ngày 11/12. Vì merge đưa tính năng vào develop hôm nay nên review hôm nay bao gồm C1, nhưng **không đổi phân loại C1 sang Wave 1**.

### 2.1 C1 merge sớm có sai dependency không?

Không có bằng chứng vi phạm prerequisite kỹ thuật tại thời điểm merge:

- Graph trong plan là `S3-00 → C1`, không có cạnh `W1 → C1`.
- S3-00 đã nằm trên develop trước `c4c3d0d`; kiểm tra ancestry xác nhận điều này.
- Phân biệt baseline phát triển với baseline merge: `57318f1` có parent `393509c`, chưa chứa S3-00 (`f74041f`); merge-base của hai commit này là `393509c`. `c4c3d0d` có parents `b4fb3e9, 57318f1`, trong đó first parent đã chứa S3-00. Không suy ra nhánh triển khai C1 đã được kiểm thử cùng schema mới trước merge chỉ từ ancestry này. Evidence bàn giao phải chỉ rõ tree tích hợp đã kiểm thử; các probe PostgreSQL tại 79f7b67 xác nhận ba lỗi, không thay cho full-suite pass.
- C1 là một prerequisite của C4; C4 vẫn còn chờ C2 và U0. C1 sớm không chứng minh C4 hoặc cả Wave 2 hoàn tất.
- Code đặt trong `Services/Billing/CatalogService.cs` thay vì đường dẫn gợi ý `Services/Catalog/*` là dùng lại module đang có, không tự nó là lỗi kiến trúc.
- C1 không thêm schema, dependency hoặc UI ngoài scope. Code mutation không viết lại booking/service/component snapshot cũ.

Rủi ro là điều phối: theo plan, vai trò TV2 còn R1/R2/N2/N3 của Wave 1. Nếu cùng một người chuyển sang C1/C2 trước khi tháo các dependency đó thì có thể làm chậm Wave 1. Chưa có bằng chứng đủ để quy việc chậm này cho một cá nhân cụ thể.

## 3. Lệch đường merge và baseline

**Đã xác minh từ GitHub:** PR #53 và #57 có base `develop`. **Plan hiện ghi:** mỗi issue là một nhánh con + PR vào `feat/sprint3-enterprise-readiness`.

Nhánh integration hiện ở `cb21909`, chưa có `AssignmentScoring` và `StaffKpiService` của A1/A2. Nhánh develop đã có chúng. Một nhánh mới tạo đúng theo plan từ integration sẽ thiếu dependency mà đồng đội đang coi là đã merge.

Đây là điểm chặn tích hợp thực tế, khác với lỗi nghiệp vụ trong code. Lần người dùng duyệt đưa S3-00/N1 vào develop là quyết định merge cụ thể; không mặc nhiên thay toàn bộ quy ước branch trong plan.

**Luồng branch đã được người dùng chốt ngày 12/12/2026; thao tác đồng bộ Git chưa thực hiện:**

1. TV1 kiểm tra lại head hai nhánh và đồng bộ integration tới baseline develop đã được chọn. Ở snapshot này integration là ancestor của develop, nên có thể fast-forward; không cần reset, force-push hoặc viết lại commit.
2. Giữ một đường merge chính theo plan: nhánh task tạo từ integration và PR vào integration. Các đợt đưa vào develop dùng merge commit để giữ ancestry.
3. Các PR task Sprint 3 tiếp theo tiếp tục vào integration, không trộn thêm luồng PR trực tiếp vào develop. Giữ nguyên lịch sử PR #53/#57 đã merge; không revert tính năng chỉ để sửa đường merge trước đó.
4. Trước khi tiếp tục U2/U3/C3/B1, ghi rõ SHA baseline chứa A1/A2. Không yêu cầu người làm các task này tự sao chép DTO/helper giữa nhánh.

Điều kiện kiểm chứng: baseline được chọn chứa commit prerequisite; diff của mỗi PR chỉ có thay đổi của task; commit local chưa push và file chưa commit được giữ nguyên khi đồng bộ. Tài liệu này không cho phép tự động cập nhật worktree hoặc thay đổi worktree đang có sửa dở.

## 4. Dependency và nút thắt cần tháo

| Điểm | Bằng chứng hiện tại | Tác động / cách xử lý đề xuất |
|---|---|---|
| Hai baseline integration/develop | Integration thiếu A1/A2 trong khi develop đã có | Đồng bộ và chốt đường merge trước các task tiêu thụ A2. |
| U3 chờ R1 | Chưa có implementation E67/E68; E06 chưa project `canhBao` | Hoàn thành R1 rồi nghiệm thu luồng cảnh báo bằng response thật. Không báo lỗi U3 chỉ vì dependency này chưa có. |
| Phần backend U1 chờ R1 | Plan giao R1 sở hữu field `canhBao` của BookingPet; U1 sở hữu các field R5.4 còn lại | UI U1 có thể làm bằng fixture song song; nghiệm thu backend Care board phải chờ projection R1, không để hai người cùng định nghĩa field này. |
| U3 và các màn UI chờ U0 | Chưa có `StatusBadge`, `EmptyState`, `LoadingState`, `ErrorState`; formatter chưa phủ mọi enum | U0 là prerequisite có nhiều bên sử dụng. Hoàn tất nền tảng rồi nối U3, tránh mỗi task tự làm một bộ nhãn/state khác nhau. |
| Hàng công việc TV2 | Prerequisite kỹ thuật: `R1 → R2`, `N1 → N2/N3`. Cạnh `R2 ⇢ N2` chỉ điều phối vì cùng sửa BookingCreateService | Phân biệt thứ tự sửa file với prerequisite dữ liệu và giới hạn nguồn lực cùng owner. N3 không phải chờ R1/R2 hoặc N2 về kỹ thuật; có thể tiếp tục ngay sau N1 nếu có người làm. Giữ ownership đã có trong plan. |
| A1/A2 làm sai phút | Lỗi P2 đã tái hiện | Sửa trước khi chốt UI đề xuất/KPI; C3 cũng sẽ dùng `ComputeAsync` nên không truyền sai số liệu xuống task sau. E27 đếm pet cho U2 không bị lỗi HUY phút này. |
| File dùng chung và review | U0/U3 dùng formatters/booking; router/menu dùng ở nhiều PR; TV1/TV4 còn nhiệm vụ review | Rebase theo baseline thống nhất, giữ thay đổi của cả hai bên, không thêm map nhãn thứ hai. Dùng SLA review ≤ 4 giờ làm việc đã có; không giả định commit đã được approve. |
| Full-suite baseline 17 fail | Lần full trước tại tree N1: 704 pass/17 fail; review hôm nay không chạy full backend | Đây là nợ kiểm thử riêng, có thể chặn tiêu chí “suite xanh” của W1. Cần triage thành task riêng; không gộp vào 3 lỗi đang sửa, không tuyên bố suite mới xanh từ kết quả cũ. |

Chưa có phép đo chứng minh database hoặc UI đang có bottleneck hiệu năng production. Với B4 sau này, không gọi `ComputeAsync` một lần cho mỗi bucket nếu làm lặp toàn bộ truy vấn/kết quả; kiểm chứng cách gom dữ liệu khi thực hiện B4 và đo theo AC7.9. Đây là rủi ro thiết kế tương lai, không phải lỗi hiệu năng đã xác nhận của Wave 1.

## 5. Yêu cầu chỉnh sửa code — ba lỗi đã xác nhận

Các quy tắc mới ở mục này nhằm đóng các trường hợp chưa được spec mô tả đủ. Quy tắc combo/service inactive tại FIX-C1-01 đã được người dùng duyệt ngày 12/12/2026; các quyết định còn chờ được ghi tại mục 9. Việc duyệt quy tắc không xác nhận code đã được sửa hoặc AC đã đạt. Không thêm schema, endpoint, dependency hoặc abstraction mới.

### FIX-C1-01 — Combo bán được phải nhất quán với dịch vụ thành phần

Liên quan E30b/E31a/E31b, quy tắc “combo đúng thành phần; không đổi snapshot cũ” của api-contract mục 6. Mã nguồn: `CatalogService.cs:200–205`, `276–281`, service deactivation dòng 164; consumer `BookingCreateService.cs:381–388`.

**Lỗi:** combo active chứa dịch vụ inactive vẫn được tạo với 201. Public catalog liệt kê thành phần đó nhưng booking loại nó khỏi snapshot/thời lượng trong khi giữ nguyên giá combo. Nếu không còn thành phần active, tổng thời lượng thành 0.

`BookingCreateService` còn xét yêu cầu tiêm chủng trên tất cả thành phần, nên combo không hợp lệ có thể vừa bỏ một dịch vụ khỏi thực hiện, vừa giữ yêu cầu tiêm của dịch vụ đã bị bỏ. Invariant phải nhất quán giữa cấu hình, catalog, availability và booking.

**Quy tắc đã được người dùng duyệt ngày 12/12/2026; chưa triển khai:**

- Combo active phải có ít nhất một thành phần, mọi thành phần tồn tại và active; giữ nguyên validation bốn size/giá hiện hành.
- Tạo, đổi thành phần hoặc bật lại combo phải kiểm tra invariant trên tập thành phần sau mutation, kể cả PATCH chỉ gửi `dangHoatDong=true`.
- Không tạo/sửa combo active có thành phần inactive: 400 `VALIDATION_FAILED`, field `maDichVu`.
- Tắt dịch vụ đang thuộc combo active: từ chối bằng 409 `INVALID_TRANSITION`; Admin tắt hoặc sửa combo trước. Không âm thầm bỏ thành phần, đổi giá hoặc tắt các combo khác thay người dùng.
- Combo inactive được giữ cấu hình nháp có thành phần inactive, nhưng phải qua validation đầy đủ trước khi bật bán.
- Kiểm tra và ghi phải nằm trong cùng transaction có bảo vệ concurrency; cuộc đua tắt service với tạo combo, bật lại combo hoặc thay thành phần combo đang active đều không được để lại combo active không hợp lệ. Kết quả HTTP cho từng thứ tự commit được chốt ở COR-03.
- Thay đổi catalog chỉ áp dụng theo hành vi hiện hành cho các thao tác mới; không viết lại snapshot booking đã lưu.

**Dữ liệu đã tồn tại — điều kiện bàn giao, không giả định database thực tế có lỗi:**

- Trước nghiệm thu và trước khi mở bán trên database mục tiêu, kiểm tra read-only các combo active vi phạm invariant. Ghi kết quả cùng database/môi trường, SHA và thời điểm kiểm tra; chỉ cần ID combo/service, không xuất PII. Tác vụ này chưa được chạy trên database vận hành trong phiên review.
- Nếu phát hiện vi phạm, Admin sửa thành phần hoặc tắt combo qua E31b; không xóa trực tiếp, không viết lại booking cũ và không thêm migration seed để sửa dữ liệu vận hành.
- Nếu chưa thể sửa cấu hình, phải chặn đặt combo đó cho tới khi hợp lệ, hoặc giữ luồng bán liên quan chưa được mở. Không nghiệm thu fix chỉ vì mutation mới đã có validation trong khi combo cũ vẫn được bán với thành phần thiếu. Nếu chọn guard ở consumer, catalog/availability/booking phải xử lý nhất quán, không tự bỏ thành phần rồi giữ nguyên giá.
- Fixture PostgreSQL phải có combo không hợp lệ được tạo **trước** khi áp dụng quy tắc mới, để kiểm chứng đường phát hiện/xử lý; dữ liệu sạch từ đầu không đủ chứng minh phần này. Không tự sửa Neon hoặc giả định đã có dữ liệu vi phạm trên Production.

### FIX-C1-02 — Thay thế thành phần combo phải có thứ tự nhất quán

Liên quan E31b và tính idempotent/audit hiện có. Mã nguồn: `CatalogService.cs:263–295`, `399–400`.

**Lỗi đã tái hiện trên PostgreSQL:** từ `[A]`, hai request khác ID đổi thành `[A,B]` và `[A,C]` đều trả 200, nhưng DB thành `[A,B,C]`. Lock theo actor/operation/requestId chỉ bảo vệ replay cùng request, không bảo vệ target combo.

**Yêu cầu:**

- Chọn **tuần tự hóa mutation cùng combo trước khi đọc collection dùng để tính delta**, giữ contract PATCH hiện tại. Không chọn thêm nhánh trả concurrency conflict cho hai PATCH hợp lệ trong fix này; lỗi validation/state/idempotency/hạ tầng hiện có vẫn giữ nguyên.
- Trong fixture không có lỗi hạ tầng, hai PATCH hợp lệ dùng requestId độc lập `[A,B]` và `[A,C]` đều phải trả **200**. DB cuối phải là chính xác `[A,B]` hoặc `[A,C]` theo thứ tự xử lý; không được là `[A,B,C]`, `[A]` hoặc tập khác.
- Mỗi request có đúng một audit thành công. Replay từng request với cùng dữ liệu trả 200 và snapshot đã commit của chính request đó, không thêm audit hoặc ghi lại thành phần. Hai replay không bắt buộc trả cùng một snapshot. Không bỏ lock idempotency/replay đang có.
- Chọn thứ tự lock nhất quán khi FIX-C1-01 cần bảo vệ nhiều tài nguyên. Không thay lock order của booking ngoài scope.
- Response, audit và replay của mỗi request khớp kết quả đã commit của chính request đó. Replay cũ không bắt buộc trả trạng thái mới nhất sau một mutation hợp lệ khác.
- Kiểm chứng bằng PostgreSQL với hai DbContext/transaction và request ID độc lập, gồm cả hai actor. EF InMemory không đủ để chứng minh hành vi transaction/advisory lock.
- Barrier dùng để khởi động cuộc đua phải đặt **trước bước tranh lock target**, không đợi cả hai request cùng đọc collection sau khi request đầu đã giữ lock. Probe cũ chặn ở query dịch vụ chứng minh race của phiên bản cũ; không tái sử dụng nguyên barrier đó làm test cho phiên bản đã serialize vì nó có thể tự gây deadlock giả. Dùng timeout hữu hạn để test không treo.

### FIX-A1A2-01 — Không cộng dịch vụ HUY vào phút tải việc/KPI

Liên quan E14/E69, R3.2/R3.6, D04 và D23. Mã nguồn: `CheckinService.cs:117`, `StaffKpiService.cs:60`.

**Lỗi:** dịch vụ hủy vẫn giữ `ThoiLuongSnapshot`; CareService đã giải phóng phút giữ nhưng hai tổng mới vẫn cộng dòng HUY. Probe dịch vụ gốc 60 phút + extra HUY 180 phút cho KPI 240 thay vì 60.

**Yêu cầu:**

- Khi tính `phutTrongCa` và `phutDichVu`, loại `OrderServiceState.HUY`.
- Khi chọn mẫu số `tyLeDungHan`, dùng phút dịch vụ hợp lệ sau khi loại HUY. Pet Hotel có Spa extra duy nhất đã hủy không được vào mẫu số; nếu không còn pet có phút dịch vụ thì trả null.
- Không sửa công thức điểm, tiebreak, eligibility nhân viên hoặc cách gán đúng một `laGoiY`.
- Giữ R3.2 hiện hành: loại pet đang gán khỏi `soPetTrongCa`; không tự mở rộng việc loại đó sang các chỉ số khác.
- Không đổi cách tính `soPet7Ngay`, `soCaApproved`, `soPetHoanTat` hoặc E27 `soPetDuocGan` trong fix này.

## 6. Handoff R1/U0/U3 cần chốt

### 6.1 R1 → U3: contract dữ liệu thật

Plan đã giao `canhBao` của E06 cho R1 và có cạnh `R1 → U3`. Vì vậy lookup chưa hiện badge lúc này là dependency chưa hoàn tất; không phải lỗi riêng của commit U3.

**Shape R1/U3 đã được người dùng chốt ngày 12/12/2026.** Trước khi nghiệm thu risk UI, ghi rõ các shape dưới đây vào api-contract trong bước triển khai tài liệu được duyệt; chưa sửa contract hoặc code ở phiên chốt quyết định này.

| DTO / request | Shape đã chốt |
|---|---|
| E67 query | `loai=FLAGGED\|SUGGESTED` (default FLAGGED), `page` (default 1, ≥1), `size` (default 20, 1–100); giữ tên query theo spec hiện tại, field sai trả 400 `VALIDATION_FAILED` theo error envelope hiện hành. |
| PageCustomerRiskItem | `items`, `trang`, `kichThuocTrang`, `tongSo`; tổng sau filter/phân quyền, mặc định page 1, size 20/max 100, sort maKhachHang tăng để ổn định phân trang. |
| CustomerRiskItem | `maKhachHang`, `hoTen`, `soDienThoai` đã rút gọn, `muc`, `lyDo`, `canhBaoAt`, `soNoShow90`, `soHuyMuon90`; định nghĩa rõ nullable và thời điểm của từng field. |
| E68 | Giữ `{ requestId, muc, lyDo }`, trả CustomerRiskItem; lý do bắt buộc cả khi gỡ về NONE, theo R2.2. |
| E05/E06/E10a/E10b/E38 nội bộ | `canhBao: { muc, lyDo } \| null`; NONE trả null. Public không có field và lý do này. |

**Chi tiết shape đã được người dùng duyệt; chưa triển khai:**

- CustomerRiskItem giữ đúng các tên field ở bảng trên. `maKhachHang` là ID dương; `muc` thuộc NONE/WARNING/BLOCKED; `soNoShow90` và `soHuyMuon90` là số nguyên không âm, tính theo cửa sổ/quy tắc R2.3.
- `lyDo` là lý do lần gắn/gỡ mức gần nhất nếu đã có; `canhBaoAt` là instant của lần thay đổi mức gần nhất, kể cả gỡ về NONE. Cả hai nullable khi chưa có dữ liệu; NONE không bắt buộc xóa metadata lần gỡ. Projection cảnh báo nội bộ vẫn trả `canhBao=null` khi NONE, không coi metadata đó là một cảnh báo còn hiệu lực.
- `soDienThoai` của E67/E68 là chuỗi server đã che, giữ 3 chữ số đầu + `****` + 3 chữ số cuối khi đủ 9 chữ số sau chuẩn hóa; dữ liệu thiếu/không đủ thì `****`. Không trả số đầy đủ trong DTO risk này. Đây là quy tắc đã chốt riêng cho handoff risk, không tự đổi scope PhoneMask báo cáo hoặc cách trả số ở E06/Care.
- PageCustomerRiskItem có `items: CustomerRiskItem[]`, `trang`, `kichThuocTrang`, `tongSo` là số nguyên; items rỗng trả `[]`, tổng tính sau filter/phân quyền. Sort maKhachHang tăng để ổn định phân trang.
- E68 trả một CustomerRiskItem sau cập nhật, giữ requestId và yêu cầu lý do cả khi gỡ NONE. Không tạo endpoint, mã lỗi hoặc quyền mới trong lần chốt shape này.

**Vị trí projection và kiểm chứng JSON trên wire (R2.4):** các đường dẫn dưới đây tính từ `response.data`.

| Endpoint | Vị trí bắt buộc / điều kiện kiểm tra |
|---|---|
| E05, E10b | `Booking.canhBao`, tức `data.canhBao` |
| E06 | Mỗi `Customer[].canhBao`, tức `data[i].canhBao` |
| E10a | `PageBooking.items[].canhBao`, tức `data.items[i].canhBao` |
| E38 | `PageBookingPet.items[].canhBao` trên từng BookingPet, tức `data.items[i].canhBao`; field vẫn thuộc R1 |
| E04, E08, E09 Public | Toàn bộ JSON, kể cả các DTO lồng nhau, **không có property `canhBao`** và không chứa lý do cảnh báo riêng tư. Không chỉ kiểm tra giá trị null. |

Test nội bộ cần cả NONE (property có mặt với giá trị null) và WARNING/BLOCKED (đúng mức/lý do). Test Public dùng dữ liệu có lý do sentinel riêng để chứng minh không serialize lý do đó; không cấm chung mọi field `lyDo` vì các lý do nghiệp vụ khác có thể hợp lệ. Với E04, kiểm tra cả WARNING được đặt và BLOCKED bị từ chối bằng thông báo chung; E08/E09 dùng booking hiện có và pair hợp lệ để kiểm tra response thành công.

Booking/BookingPet được dùng ở nhiều endpoint, nên không thêm field vào DTO chung rồi dựa vào một cấu hình omit-null toàn cục: cách đó có thể làm mất property null bắt buộc ở nội bộ hoặc vẫn lộ field/giá trị khi Public trả cùng DTO. R1 phải chọn projection/DTO theo ngữ cảnh endpoint phía server và kiểm tra payload đã serialize; client không được quyết định có lấy dữ liệu risk hay không. Chưa có bằng chứng rò rỉ thực tế trong snapshot; đây là test bảo vệ yêu cầu đã duyệt.

E67 UI hiện từ chối hiển thị chuỗi còn đủ 9 chữ số trở lên (`displayMaskedPhone`), nên backend cần bàn giao chuỗi đã rút gọn; không trả số đầy đủ rồi coi UI đã tương thích. Quy ước `PhoneMask` của báo cáo vẫn giữ phạm vi theo spec R7.0, không tự áp vào Care/lookup.

Shape đã được chốt không có nghĩa các DTO/endpoint còn planned đã được backend triển khai. Backend xUnit phải khẳng định shape; fixture cho Vitest phải lấy cùng shape đó. Chỉ fixture UI tự đặt field chưa đủ bằng chứng tích hợp.

### 6.2 U0 → U3: hợp nhất presentation

- Hoàn thiện map enum duy nhất trong `formatters.js` và bốn component state/badge theo R6.1/R6.2. Giá trị không biết trả “Không xác định”, không trả mã thô.
- Sau khi U0 sẵn sàng, U3 dùng primitives chung cho loading/error/empty/status. Có thể giữ wrapper `CustomerRiskBadge` nếu nó dùng chung nhãn/interface thay vì tạo hệ thống nhãn mới.
- Giữ nguyên xác nhận có lý do khi gắn BLOCKED, không tự gán người đề xuất, không đổi semantics requestId/retry của command đang có.
- Không giao thêm Care board cho U3; phần đó vẫn thuộc U1.

## 7. Chỉnh lời spec và bổ sung acceptance

**Đã được người dùng chốt ngày 12/12/2026 — làm rõ R3.6 với R7.0:** “aggregate nhẹ” cho phép truy vấn projection các field cần thiết, có giới hạn nhân viên/khoảng ngày; lọc ngày Việt Nam và tổng hợp trong bộ nhớ khi cần theo R7.0. Tránh load graph rộng và N+1; không thêm analytics table, ETL hoặc materialized view. Giữ `ComputeAsync`/`ReportPeriod` hiện có; câu “chỉ truy vấn aggregate” không được hiểu là cấm mọi in-memory aggregation mà R7.0 yêu cầu. Hiệu năng được kết luận bằng phép đo; chưa có benchmark để coi cách hiện tại là lỗi hiệu năng. Chưa sửa code hoặc tài liệu gốc đã duyệt.

| AC bổ sung đề xuất | Tình huống và kết quả bắt buộc | Kiểm chứng / nơi chịu trách nhiệm |
|---|---|---|
| COR-01 | Tạo/đổi/bật combo active có thành phần inactive bị từ chối; combo nháp có thể lưu; tắt thành phần của combo active không để lại trạng thái sai | E30b/E31a/E31b xUnit + PostgreSQL; C1 |
| COR-02 | Hai PATCH hợp lệ từ `[A]` sang `[A,B]` / `[A,C]` cùng trả 200; DB cuối đúng một trong hai tập; 2 audit thành công; replay mỗi request trả snapshot riêng, vẫn chỉ 2 audit | Hai context/actor/requestId, barrier trước tranh lock target; C1 |
| COR-03 | Chạy đủ ba cuộc đua E30b tắt B với E31a tạo combo, E31b bật lại combo và E31b thêm B vào combo đang active; HTTP/state theo ma trận bên dưới, invariant còn đúng | PostgreSQL concurrency test, kiểm soát cả hai thứ tự commit; C1 |
| COR-04 | Sau đổi tên/giá/thành phần combo hoặc E32, các snapshot đã lưu của booking cũ không bị viết lại | Mở rộng test snapshot hiện có; C1. Chính sách size khi check-in ở mục 9 cần chốt riêng. |
| COR-05 | Pet đang làm có base 60 + extra HUY 180 ⇒ `phutTrongCa=60`; cùng dữ liệu READY ⇒ `phutDichVu=60` | E14/E69 endpoint fixtures; A1/A2 |
| COR-06 | Hotel có Spa extra duy nhất HUY ⇒ 0 phút; không tính vào mẫu số đúng hạn; mẫu số rỗng ⇒ null | E69 fixture; A2 |
| COR-07 | Fixture literal AC3.1 gồm 2 pet/120 phút; recent history có mốc đầu/cuối ngày VN và pet ca khác; thứ tự/legacy field không đổi | E14 xUnit, giữ tests AssignmentScoring hiện có; A1 |
| COR-08 | E67 hai filter, trang 2 và gỡ phần tử cuối trang; E68 retry giữ requestId; cảnh báo nội bộ đúng từng vị trí ở mục 6.1, NONE là null; E04/E08/E09 không có property risk ở bất kỳ tầng JSON và không có lý do sentinel | R1 xUnit kiểm tra JSON serialize + U3 Vitest + browser smoke live sau handoff |
| COR-09 | Enum coverage/unknown fallback và shared states đúng; màn risk/KPI dùng foundation sau U0, confirmation vẫn yêu cầu lý do | U0/U3 Vitest theo AC6.2–AC6.4 |
| COR-10 | Audit read-only phát hiện fixture combo active có thành phần inactive đã tồn tại; sau sửa/tắt qua E31b hoặc guard tạm, combo đó không còn được bán thiếu thành phần; snapshot booking cũ không đổi | PostgreSQL fixture legacy + checklist kiểm tra database mục tiêu; C1/TV1 |

**Ma trận bắt buộc cho COR-03:** B ban đầu active và chưa thuộc combo active nào khác; A active. Dùng hai actor có quyền, requestId độc lập. Hai thao tác hợp lệ riêng lẻ, không có lỗi hạ tầng.

| Cuộc đua | E30b tắt B commit trước | Mutation combo commit trước |
|---|---|---|
| Tạo combo active `[A,B]` | E30b 200; E31a 400 `VALIDATION_FAILED`, field `maDichVu`; không tạo combo active sai | E31a 201; E30b 409 `INVALID_TRANSITION`; B vẫn active |
| Bật combo inactive `[A,B]` | E30b 200; E31b 400 `VALIDATION_FAILED`, field `maDichVu`; combo vẫn inactive | E31b 200; E30b 409 `INVALID_TRANSITION`; combo và B vẫn active |
| Đổi combo active `[A]` thành `[A,B]` | E30b 200; E31b 400 `VALIDATION_FAILED`, field `maDichVu`; combo vẫn là `[A]` | E31b 200; E30b 409 `INVALID_TRANSITION`; combo `[A,B]` và B vẫn active |

Mỗi test kiểm tra HTTP, trạng thái DB và audit theo semantics success/error hiện hành, không chỉ assert “không có exception” hoặc invariant cuối. Không thêm mã lỗi mới để xử lý các cuộc đua này.

Các test Catalog hiện dùng `AuthApplicationFactory` với EF InMemory. Chúng hữu ích cho HTTP/validation nhưng không chứng minh transaction, constraint hay advisory lock PostgreSQL. Tests PostgreSQL bổ sung không thay thế tests hiện có.

`ReportPeriod.Buckets()` và `StaffKpiService.ComputeAsync` đã có để task sau dùng; không yêu cầu A2 làm `nhom`/chuỗi xu hướng E69 vốn thuộc Wave 3. Có thể bổ sung test bucket ngày, biên thứ Hai/Chủ nhật và cuối tháng khi khép handoff helper; không coi việc chưa có những case đó là một lỗi runtime đã tái hiện.

## 8. Thứ tự khắc phục và điều kiện S3-W1

Thứ tự dưới đây là đề xuất phối hợp, không chuyển task Wave 2 thành Wave 1:

1. Chốt/sync baseline và một đường merge; xác nhận owner theo vai trò TV1–TV4 trong plan, không suy từ Git author. Sau mỗi đợt merge, TV1 đồng bộ registry/trạng thái/tổng operation theo checklist 8.1.
2. Sửa FIX-A1A2-01 vì ảnh hưởng trực tiếp A1/A2/U3 và C3 kế tiếp. Xử lý hai fix C1 trên nhánh riêng theo owner Catalog; không trộn chúng vào PR Risk/Notification.
3. Ưu tiên U0 và R1 để mở đường cho U1/U3 và các UI liên quan. R2 ⇢ N2 là thứ tự điều phối sửa BookingCreateService; prerequisite kỹ thuật là R1 → R2 và N1 → N2/N3. N3 có thể tiếp tục sau N1 mà không chờ R2/N2 nếu nguồn lực cho phép. Không coi N1 core là đã hoàn tất event wiring hoặc AC1.10 HTTP của N2.
4. Nối R1/U0 vào U3; hoàn tất các task Wave 1 còn lại và ghi evidence theo AC. Dùng các phần đã sẵn sàng: U2 có thể lấy E27 từ A2, C3 có public ComputeAsync, B1/B2 có ReportPeriod.
5. Chạy S3-W1 sau khi toàn bộ prerequisite Wave 1 đạt điều kiện; chưa cần hoàn tất C2/C3/C4 hoặc B1–B3 chỉ vì C1 đã merge sớm.

**S3-W1 vẫn gồm:** full backend/frontend checks, Lighthouse Accessibility ≥90 trên các màn/viewport trong AC6.1, roster 4 nhân viên ×14 ngày gọi E27 một lần và paint <300ms theo AC4.5, demo scenarios và requirements traceability. Ghi SHA, lệnh, cấu hình đo và kết quả thật.

**Gate kiểm thử:** plan hiện yêu cầu suite xanh. Nợ 17 test baseline phải được xử lý trong task triage riêng trước khi khẳng định W1 đạt; nếu người dùng muốn chấp nhận ngoại lệ thì cần một quyết định ghi rõ danh sách/cơ sở, không suy ra từ việc đã cho merge. Không tự sửa TemporaryDemoBypassCapacity, 17 lỗi đó hoặc NU1903 trong các fix ở tài liệu này.

C1 đã nằm trên nhánh được kiểm tra, nên regression của C1 vẫn phải được xem xét trong toàn bộ suite. Điều đó không biến W1 thành nghiệm thu toàn bộ Wave 2, và cũng không miễn lỗi C1 chỉ vì nhãn “Wave 2”.

### 8.1 Checklist TV1 — registry và tổng operation sau merge

- [ ] Sau khi thống nhất baseline, rà bảng E65–E72, phần mô tả nhóm planned và amendment mục 7 của api-contract. E69 đã có implementation tại snapshot; không tiếp tục mô tả toàn bộ E65–E72 là chưa triển khai. Ghi riêng wave, trạng thái implementation và evidence nghiệm thu; ba khái niệm này không thay thế nhau.
- [ ] Giữ E67/E68 planned cho tới khi R1 bàn giao backend/contract tương ứng. UI fixture, placeholder hoặc menu mới không làm tăng số operation đã bàn giao.
- [ ] Đối chiếu ledger amendment đang quy định baseline **71 → 74** cho ba route mới Wave 1: nếu ghi nhận riêng E69 thì mốc đối chiếu **72**; sau khi E67/E68 cùng được bàn giao thì **74**. C1 triển khai các operation đã có trong baseline, không cộng thêm 5 vào ledger này.
- [ ] Phân biệt phép đếm: snapshot có **71 dòng registry baseline + 8 dòng amendment = 79 dòng kể cả planned**. Các mốc 72/74 là cách theo dõi baseline cộng các route mới được bàn giao theo mục 7, không phải khẳng định 72/74 endpoint runtime đều đã triển khai hoặc đã đạt AC. Đối chiếu implementation/OpenAPI và evidence riêng, không dùng số dòng placeholder để tuyên bố tính năng hoàn tất.
- [ ] TV1 cập nhật trạng thái và tổng bằng commit tài liệu riêng sau đợt merge, theo ownership trong plan; không giao mỗi task tự sửa tổng. Checklist này chỉ là yêu cầu cho bước sau, phiên sửa spec hiện tại không tạo commit hay tự đổi api-contract.

## 9. Điểm cần quyết định khi duyệt

- **Đã chốt — branch (người dùng, 12/12/2026):** giữ nhánh integration theo plan, đồng bộ nó với `origin/develop`, rồi các PR task tiếp tục vào integration. Chưa thực hiện sync/merge/push trong bước chốt quyết định này.
- **Đã chốt — combo/service inactive (người dùng, 12/12/2026):** combo active chỉ chứa service active; combo nháp có thể chứa service inactive. Tạo/sửa/bật combo vi phạm trả 400 `VALIDATION_FAILED`; tắt service thuộc combo active trả 409 `INVALID_TRANSITION`, Admin sửa/tắt combo trước. Kiểm tra và xử lý combo sai đã tồn tại trước khi tiếp tục bán; giữ nguyên snapshot đơn cũ. Chưa sửa code hoặc dữ liệu.
- **Đã chốt — “aggregate nhẹ” (người dùng, 12/12/2026):** truy vấn projection có giới hạn nhân viên/khoảng ngày; cho phép lọc ngày Việt Nam và tổng hợp trong bộ nhớ khi cần. Tránh N+1, không thêm analytics table/ETL/materialized view; giữ ComputeAsync/ReportPeriod, đánh giá hiệu năng bằng phép đo. Chi tiết ở mục 7; chưa sửa code.
- **Đã chốt — shape R1/U3 (người dùng, 12/12/2026):** giữ query/pagination và CustomerRiskItem tại mục 6.1; server che SĐT, E68 trả item cập nhật. Nội bộ có `canhBao` hoặc null khi NONE; Public không có field này ở bất kỳ tầng JSON. Chưa sửa backend, frontend hoặc api-contract.
- **Đã chốt — E32 và check-in booking cũ (người dùng, 12/12/2026):** pet chưa check-in dùng biên size hiện hành; booking cũ dùng bảng giá snapshot lúc đặt. Chênh lệch giá/dịch vụ phải qua quyết định check-in được xác nhận, giữ lựa chọn THU_GON hiện hành. E32 không tự tính lại pet đã check-in hoặc invoice đã lập; không bổ sung lịch sử biên size. Chi tiết ở mục 9.1; chưa sửa code.

Các quyết định đã đủ để lập [implementation plan](../plans/2026-12-12-sprint3-integration-corrections-plan.md). Bước triển khai tài liệu sẽ cập nhật đúng các mục tương ứng trong spec gốc, api-contract và plan: quy ước branch/status; R3.2/R3.6; invariant Catalog và xử lý dữ liệu cũ; DTO/projection R1; registry/tổng operation theo ownership TV1; DoD U3/W1. Giữ C1 ở Wave 2 và ownership E06 `canhBao` ở R1. Việc lập plan không tự cho phép chạy code, đồng bộ Git, commit/push hay cập nhật database trong phiên hiện tại.

### 9.1 Chính sách E32 đã được người dùng chốt

**Quan sát hiện tại:** booking lưu size cam kết và bảng giá theo size trong snapshot; check-in tìm size thực tế bằng khoảng cân hiện tại. `ResolveActualPriceAsync` ưu tiên giá snapshot theo mã size; các nhánh fallback dữ liệu legacy vẫn cần được phân biệt khi kiểm chứng. Quan sát này không tự chứng minh mọi booking cũ có snapshot đầy đủ hoặc code đã đáp ứng toàn bộ chính sách dưới đây.

**Người dùng duyệt ngày 12/12/2026 — giữ hành vi phân loại hiện hành, làm rõ tác động giá:**

- E32 cập nhật khoảng cân dùng cho booking mới và bước xác định size thực tế của pet chưa check-in, kể cả booking đã đặt trước khi đổi khoảng cân.
- E32 không tự sửa size cam kết, bảng giá snapshot, giá đã chốt của pet đã check-in hoặc invoice cũ. Booking cũ tiếp tục dùng bảng giá snapshot theo mã size, không tự thay bằng bảng giá catalog mới.
- Do thay biên size, cùng một cân nặng có thể được xếp sang size khác lúc check-in. Nếu việc đó làm thay đổi giá/dịch vụ, phải qua quyết định và thỏa thuận check-in hiện hành; không tự ghi tăng tiền chỉ vì Admin chạy E32. Giữ lựa chọn THU_GON và điều kiện xác nhận đã có, không tự quyết định thay khách/nhân viên.
- Acceptance cần booking đặt trước E32, đổi biên rồi check-in: kiểm tra size thực tế theo biên mới, size/giá cam kết chưa bị E32 viết lại, và giá sau quyết định được đối chiếu với bảng giá snapshot. Pet đã check-in và invoice đã lập/PAID không bị E32 tính lại.
- Không lưu/khôi phục lịch sử biên cân trong phạm vi này. Dữ liệu hiện tại không đủ để suy ra chính xác biên quá khứ; chính sách đã chọn dùng biên hiện hành và bảng giá snapshot, không thêm schema/migration để giữ biên cũ.

Ví dụ minh họa đã được duyệt: booking cam kết size M giá 200.000, snapshot giá L là 300.000. Sau E32, cân thực tế được xếp L thì giá đối chiếu là L trong snapshot (300.000), không phải giá L mới của catalog; phần chênh phải đi qua quyết định check-in được xác nhận. Quyết định này chưa chứng minh code hiện tại đạt mọi trường hợp và không bỏ qua guard invoice/assignment/xác nhận đang có.

## 10. Bằng chứng và giới hạn kiểm chứng

Từ phiên review snapshot 79f7b67:

- Backend nhóm Catalog/Assignment/Scoring/ReportPeriod/StaffKpi: **54 pass**.
- Frontend lần đầu: 371 pass, 1 timeout; chạy lại `npm run test -- --maxWorkers=2`: **372 pass**; production build pass.
- Ba probe lỗi ở mục 5 đều fail đúng hành vi kỳ vọng: combo unsafe trả 201; concurrent replacement 3 thành phần thay vì 2; KPI 240 phút thay vì 60. Probe thứ tư xác nhận E06 chưa có cảnh báo, được phân loại là dependency R1, không phải finding U3.
- Probe source, log và TRX lưu ngoài repo trong artifact `review-20261212`; không đưa probe thử nghiệm vào tests đã commit và không tính chúng như lỗi của suite hiện hành.
- Chưa chạy lại full backend tại snapshot mới; số 704 pass/17 fail thuộc tree N1 đã kiểm tra trước đó, không phải kết quả full-suite của 79f7b67.
- Không đo Lighthouse, roster hoặc benchmark database trong review này; không kết luận S3-W1 đã đạt.
- Chỉ tạo spec draft; chưa sửa source sản phẩm, chưa đổi plan/spec đã duyệt, đã được phép commit/push/tạo draft PR; chưa merge/merge thêm, không update Neon.

## 11. Đối chiếu từng finding Astra — bản sửa v2

Review độc lập dùng cùng snapshot `b4fb3e9..79f7b67`; kết quả dưới đây được đối chiếu lại với source/Git/tài liệu gốc. Review Astra là source review, không chạy lại probe/full suite; bản v2 này cũng không tạo thêm kết quả runtime.

| Finding | Đánh giá và bằng chứng đối chiếu | Thay đổi trong draft |
|---|---|---|
| P2-01 — combo sai đã tồn tại | **Chấp nhận.** Catalog chỉ lọc combo active, booking loại thành phần inactive nhưng vẫn lấy giá và xét tiêm trên toàn bộ thành phần. Chưa biết DB vận hành có bản ghi vi phạm hay không. | Mục 5 FIX-C1-01 thêm kiểm tra read-only, xử lý qua E31b/guard hoặc chưa mở bán, không tự sửa dữ liệu/migration; thêm COR-10. |
| P2-02 — concurrent PATCH thiếu outcome đầy đủ | **Chấp nhận.** Lock requestId không tuần tự hóa cùng target; điều kiện “không thành union” chưa loại trường hợp cả hai fail/không ghi gì. | Chọn serialize trước đọc; COR-02 bắt buộc hai 200, tập cuối chính xác, hai audit và replay riêng. Barrier đặt trước tranh lock. |
| P2-03 — bỏ sót race thay thành phần | **Chấp nhận.** E31b còn thay collection của combo đang active; cùng invariant với create/reactivate. | FIX-C1-01 và COR-03 bao phủ đủ ba đường, có ma trận HTTP/DB cho cả hai thứ tự commit. |
| P3-01 — baseline triển khai khác baseline merge | **Chấp nhận.** Parent 57318f1 là 393509c; merge-base với f74041f cũng là 393509c. First parent c4c3d0d là b4fb3e9 đã chứa S3-00. | Mục 2.1 ghi rõ hai baseline và giới hạn evidence; không đổi kết luận C1 Wave 2 hoặc tự kết luận merge sai dependency. |
| P3-02 — mô tả dependency N3 không nhất quán | **Chấp nhận.** Plan có N1 → N2/N3; cạnh R2 ⇢ N2 chỉ điều phối, không có R2 → N3. | Sửa bảng mục 4 và thứ tự mục 8; tách prerequisite kỹ thuật khỏi giới hạn nguồn lực TV2, nêu cả backend U1 chờ R1. |
| P3-03 — vị trí cảnh báo và test chống lộ chưa đủ | **Chấp nhận.** Booking/BookingPet dùng trong nhiều response; “Public không có dữ liệu risk” phải kiểm ở JSON thực tế, không chỉ DTO/property null. | Mục 6.1 có bảng projection theo endpoint, NONE nội bộ/null, kiểm đệ quy Public và sentinel lý do; mở rộng COR-08. Không khẳng định đã có rò rỉ. |
| P3-04 — registry/tổng operation chưa có checklist | **Chấp nhận, làm rõ định nghĩa phép đếm.** E69 row ghi Wave 1 nhưng mục 7 vẫn mô tả cả nhóm planned; ownership cập nhật tổng thuộc TV1. Đếm source thấy 71 baseline + 8 amendment, không phải 79 operation đã triển khai. | Thêm checklist 8.1; mốc 72/74 chỉ đối chiếu ledger bàn giao theo quy ước amendment, tách khỏi row count/runtime/AC. Chưa tự cập nhật contract. |

Giữ nguyên ba nhóm fix nghiệp vụ, không thêm module, framework hay migration. Bảy finding đã được xử lý ở mức tài liệu; việc duyệt bản Draft và việc nghiệm thu S3-W1 vẫn là hai bước riêng.
