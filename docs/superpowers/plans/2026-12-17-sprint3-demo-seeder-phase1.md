# Demo Data Seeder giai đoạn 1 — Kế hoạch triển khai

**Phạm vi triển khai đã duyệt** · Sprint 3 · baseline `e2d3a3e` · nhánh `feat/sprint3-demo-seeder-phase1`

**Mục tiêu.** Trước mỗi buổi test live, người vận hành có thể xem và bổ sung lịch Spa cho 7 ngày liên tiếp bằng một lệnh. Dùng cùng quy tắc sức chứa với E03. Không cần khởi động lại API hoặc nhập lại mật khẩu nhân viên.

**Kiến trúc.** Dùng .NET 10, EF Core, Npgsql và xUnit có sẵn. Thêm chế độ dòng lệnh chạy một lần trong PetSpa.Api. Agent gọi trực tiếp lệnh .NET. Chế độ này kết thúc trước seed khởi động, HTTP server và background worker. Không có endpoint, package, migration hay thay đổi schema mới.

**Căn cứ.** [Runbook seed và Staging](../../../backend/README.md), [D04 và D17](../../requirements/scope-and-decisions.md), [E03–05, E27–29, E34c/d, E54–56](../../design/api-contract.md), [spec Sprint 3](../specs/2026-12-03-sprint3-enterprise-readiness-design.md). Giai đoạn 1 là công cụ hỗ trợ test. Xem hướng dẫn vận hành trong backend/README.md.

## Cách dùng từ root repo

- `dotnet run --project backend/src/PetSpa.Api --no-launch-profile -- prepare-demo` xem trước 7 ngày từ hôm nay theo Asia/Ho_Chi_Minh. Không ghi dữ liệu.
- `dotnet run --project backend/src/PetSpa.Api --no-launch-profile -- prepare-demo --days 7 --apply` bổ sung phần thiếu. Có thể chọn `--start-date yyyy-MM-dd` từ hôm nay trở đi. Giới hạn 1–31 ngày, gồm cả ngày đầu.
- In theo ngày và ca, gồm mục sẽ thêm hoặc đã thêm, lý do bỏ qua, số chỗ và số phút còn lại. Tách tình trạng hiện tại khỏi dự kiến. Chỉ kết luận đủ công suất cho một pet Spa dùng dịch vụ mẫu 60 phút khi kiểm tra thật sau ghi. Không cam kết mọi dịch vụ, Hotel hoặc Combo đều đặt được.

## Ranh giới và điểm cần review

1. **Nhầm database.** Chỉ cho phép Development/Testing trên loopback hoặc Staging đã cấu hình đích demo riêng. Đối chiếu host và database với đích cho phép do người vận hành cấu hình riêng. Từ chối Production, đích không khớp, cấu hình thiếu hoặc bật song song seed khởi động. Không ghi thông tin kết nối vào log. Chưa chạy trên Neon trong task này.
2. **Quyền và cấu hình cũ.** Bootstrap một lần qua DbInitializer là điều kiện đầu vào. Kiểm tra tài khoản demo admin, staff1, staff2 và quyền cần cho kịch bản. Chỉ staff2 active có CARE_UPDATE và SCHEDULE_REGISTER mới được xếp lịch. Cần admin active có SCHEDULE_APPROVE. Báo thiếu thay vì tự cấp quyền, tạo lại tài khoản, đổi mật khẩu, sửa catalog hoặc bật cờ nghiệp vụ. Không gọi DbInitializer lặp theo ngày vì có thể khôi phục grant bị thu hồi.
3. **Lịch có quyết định trước đó.** Dùng định nghĩa Ca Sáng và Ca Chiều đã bootstrap cùng giới hạn hiện hành. Nếu thiếu định nghĩa, báo cần bootstrap. Bỏ qua ngày nghỉ, ca ngừng hoạt động, slot đóng, ca đã kết thúc, đăng ký PENDING/REJECTED hoặc chồng giờ. Không tự mở lại lịch. Giữ nguyên đăng ký APPROVED hợp lệ.
4. **Tính lặp lại.** Chỉ bổ sung slot thiếu và đăng ký APPROVED thiếu cho staff2 theo quy ước seed. Dùng đợt đăng ký phù hợp đã có, nếu thiếu thì tạo đợt một ngày đã đóng như seed hiện tại, chỉ khi cần tạo đăng ký. Không mở cửa đăng ký E28 và không thay quyết định E29. Không tạo thêm đợt nếu gặp lịch mơ hồ. Không tăng giới hạn hoặc xóa booking khi hết chỗ. Không tạo giao dịch mẫu.
5. **Ghi đồng thời.** Một transaction cho mỗi lần áp dụng, cùng advisory lock với bootstrap. Dùng quy ước khóa nhân viên và slot của Scheduling khi có thể ghi đồng thời. Đọc lại sau khóa, kiểm tra trùng và chồng ca. Lỗi DB phải rollback cả lượt. Các ca bị chặn theo nghiệp vụ được báo riêng. Không sửa lock dùng chung trong giai đoạn này.

## Kế hoạch và kiểm chứng

### 1. Lệnh xem trước an toàn

- [ ] Viết xUnit trong `backend/tests/PetSpa.Tests/Seeding/DemoScheduleTests.cs` cho sai môi trường, đích không khớp, ngày không hợp lệ, mốc nửa đêm Việt Nam và mặc định không ghi. Xác nhận test đỏ trước khi triển khai.
- [ ] Thêm `backend/src/PetSpa.Api/Data/Seeding/DemoScheduleCommand.cs`, nối vào `backend/src/PetSpa.Api/Program.cs` trước seed thường. Agent gọi trực tiếp chế độ `prepare-demo` với `--start-date`, `--days`, `--apply`. Không truyền bí mật qua tham số. Kiểm tra schema hiện hữu, dừng nếu thiếu migration.
- [ ] Chạy `dotnet test backend/PetSpa.sln --filter FullyQualifiedName~DemoScheduleTests`. Kiểm tra preview không đổi số bản ghi và không khởi động dịch vụ nền.

### 2. Bổ sung lịch và bảo toàn dữ liệu

- [ ] Viết test PostgreSQL trong `backend/tests/PetSpa.Tests/Seeding/DemoScheduleTests.cs` với dữ liệu bootstrap một ngày, ngày nghỉ, hết chỗ, thiếu quyền, slot đóng, quyết định cũ, lịch chồng, hai lệnh đồng thời và rollback. Xác nhận các trường hợp chưa hỗ trợ đều đỏ.
- [ ] Thêm `backend/src/PetSpa.Api/Data/Seeding/DemoScheduleSeeder.cs` dùng chung logic chọn ngày và ca cho preview và apply. Kiểm tra khóa theo `EmployeeScheduleLock` và `CapacityAdminService`. Giữ nguyên bản ghi đã có, kể cả bộ đếm giữ chỗ.
- [ ] Chạy `dotnet test backend/PetSpa.sln --filter FullyQualifiedName~DemoScheduleTests`. Với 7 ngày đủ điều kiện, 2 ca/ngày và ngày đầu đã bootstrap đủ, dự kiến thêm 12 slot và 12 đăng ký. Chạy lần hai thêm 0. Dịch cửa sổ thêm một ngày chỉ thêm 2 slot và 2 đăng ký nếu đủ điều kiện. Đối chiếu E27 và E34d.

### 3. Kiểm tra khả năng đặt lịch và bàn giao

- [ ] Thêm test đối chiếu báo cáo với E03 cho một pet và dịch vụ mẫu 60 phút, cả khi đã có booking, hết phút hoặc thiếu nhân viên. Dùng WebApplicationFactory trên PostgreSQL tạm. Không tạo booking live.
- [ ] Dùng `SpaCapacityCalculator.CheckAsync` với `readAsOfNow` như AvailabilityService, kèm kiểm tra thời gian và dịch vụ mẫu. Báo rõ ngày nào còn dùng được. Mã thoát 0 khi mọi ca cần chuẩn bị đã đáp ứng hoặc preview có kế hoạch hợp lệ, 2 khi còn ca bị chặn, 1 cho lỗi cấu hình hoặc thực thi.
- [ ] Bổ sung hướng dẫn ở `backend/README.md`. Chạy full `dotnet test backend/PetSpa.sln`, `dotnet build backend/PetSpa.sln` và `git diff --check`. Yêu cầu giữ xanh 962 ca nền và toàn bộ test mới. Chỉ chạy migration của test trên DB localhost tạm.

**Phối hợp.** Dự kiến TV1 phụ trách, TV2 review phần lịch. Kiểm tra trước khi sửa Program.cs và backend/README.md vì dùng chung với Wave 3. Nếu cần đổi interface dùng chung hoặc phát hiện conflict thì dừng phần đó để phối hợp. Demo Seeder giai đoạn 2 và cập nhật W2 nằm ngoài phạm vi nhánh này.
