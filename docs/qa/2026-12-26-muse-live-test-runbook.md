# Bật app cho Muse test qua Tailscale

Dùng cùng [prompt cho Muse](2026-12-26-muse-live-test-prompt.md). Muse gọi `https://<máy>.<tailnet>.ts.net`: `/` vào bản build frontend cổng 5173, `/api` vào API cổng 5022. Hai phần cùng một địa chỉ nên không phải sửa CORS hay code.

## 0. Điều kiện trước khi bật

- [ ] G3 đã ghép vào nhánh tích hợp, test và build đều xanh. Mở terminal tại thư mục chứa đúng code đó.
- [ ] Database là **Staging riêng**, không phải Production. Test sẽ tạo đơn, hóa đơn và gửi email thật.
- [ ] Có email test do bạn giữ, vài ảnh JPG giả dưới 5 MB, và mật khẩu ba tài khoản để đưa Muse qua kênh riêng.
- [ ] Tailscale trên máy này đang bật và đã đăng nhập (`tailscale status` phải liệt kê máy, lúc soạn file này nó chưa chạy).
- [ ] Muse mở được trình duyệt và nằm trong tailnet của bạn.
- [ ] Bắt đầu khi ca đang mở, tốt nhất từ 08:00 (ca mẫu 08:00–12:00 và 13:30–17:30). Nhận bé và làm Spa ngoài giờ ca sẽ bị chặn đúng luật.
- [ ] Cắm sạc và tắt chế độ ngủ của máy.

## 1. Terminal A: API

Nạp `backend/.env` bằng đoạn PowerShell ở mục 2 phần Staging của [backend/README.md](../../backend/README.md). Nếu đang ở worktree khác, sửa `$petspaEnvPath` thành đường dẫn tuyệt đối tới file `.env` ở repo chính. Sau đó, trong **cùng terminal**:

```powershell
$env:SeedData__Enabled = 'false'
$env:CatalogSeed__Enabled = 'false'
$env:ASPNETCORE_URLS = 'http://127.0.0.1:5022'
$env:RateLimiting__PublicBooking__PermitLimit = '200'
$env:RateLimiting__TrackingResend__PermitLimit = '50'
$env:RateLimiting__Login__PermitLimit = '100'
```

Ba dòng cuối nới giới hạn cho buổi test. Mặc định chỉ được 10 lượt đặt mỗi giờ từ một IP nên Muse sẽ bị chặn sớm. Chúng mất khi đóng terminal.

Cập nhật schema của Staging. Lệnh này ghi vào database, xác nhận đúng đích trong Neon Console trước:

```powershell
dotnet ef database update --project backend/src/PetSpa.Api --startup-project backend/src/PetSpa.Api
```

Xem trước ca và suất Spa cho 21 ngày. Bộ dữ liệu mẫu trải 17 ngày kể từ ngày mai:

```powershell
dotnet run --project backend/src/PetSpa.Api --no-launch-profile -- prepare-demo --days 21
```

Đúng ý thì ghi thật:

```powershell
dotnet run --project backend/src/PetSpa.Api --no-launch-profile -- prepare-demo --days 21 --apply
```

Lệnh trên Staging đòi ba biến `DemoSchedule__AllowedHost`, `DemoSchedule__AllowedPort`, `DemoSchedule__AllowedDatabase`. Điền theo README, mục "Agent chuẩn bị lịch demo Spa".

Chạy API và để terminal mở:

```powershell
dotnet run --no-launch-profile --project backend/src/PetSpa.Api
```

## 2. Terminal B: frontend

Lấy tên máy trong tailnet:

```powershell
$petspaHost = (tailscale status --json | ConvertFrom-Json).Self.DNSName.TrimEnd('.'); $petspaHost
```

Build với dữ liệu thật. Thiếu dòng đầu thì web chạy **mock** và cả buổi test vô nghĩa:

```powershell
$env:VITE_USE_MOCK_API = 'false'
$env:VITE_API_BASE_URL = '/api'
$env:__VITE_ADDITIONAL_SERVER_ALLOWED_HOSTS = $petspaHost
Set-Location frontend
npm run build
npx vite preview --host 127.0.0.1 --port 5173 --strictPort
```

## 3. Terminal C: Tailscale

```powershell
tailscale serve --bg http://127.0.0.1:5173
```

```powershell
tailscale serve --bg --set-path /api http://127.0.0.1:5022/api
```

```powershell
tailscale serve status
```

Lần đầu Tailscale có thể đưa link để bật HTTPS cho tailnet. Phải dùng link `https://`, vì form đặt lịch không gửi được qua `http://` với tên máy. Chỉ dùng `serve`, **không dùng `funnel`** vì `funnel` mở app ra Internet.

## 4. Bật cọc và giữ chỗ

Seed để hai cờ này tắt, và màn Cài đặt Admin hiện **chỉ đọc**. API đã có đường cập nhật nên dùng đoạn sau. Nó hỏi tài khoản Admin bằng hộp thoại, không in mật khẩu:

```powershell
$api = 'http://127.0.0.1:5022/api'
$cred = Get-Credential -UserName 'admin' -Message 'Admin PetSpa Staging'
$login = @{ tenDangNhap = $cred.UserName; matKhau = $cred.GetNetworkCredential().Password } | ConvertTo-Json
$session = Invoke-RestMethod "$api/auth/login" -Method Post -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($login))
$body = @{ requestId = [guid]::NewGuid(); otpEmail = $false; giuCho = $true; cocHotel = $true } | ConvertTo-Json
(Invoke-RestMethod "$api/admin/extension-settings" -Method Put -ContentType 'application/json' -Headers @{ Authorization = "Bearer $($session.data.accessToken)" } -Body $body).data
Remove-Variable cred, login, session
```

Muốn trả về như cũ, chạy lại với `giuCho` và `cocHotel` là `$false`. `otpEmail` để tắt ở vòng chính.

## 4b. Nạp bộ dữ liệu so tiền

Làm sau khi đã bật cọc. Cài thư viện Excel một lần:

```powershell
python -m pip install openpyxl
```

Xem trước bảng, chưa gọi mạng:

```powershell
python docs/qa/muse-data/muse_data.py
```

Nạp thật. Thay email bằng hộp thư test của bạn, và ghi ngày mai vào `--tu`. Script hỏi mật khẩu `staff1`:

```powershell
python docs/qa/muse-data/muse_data.py --url http://127.0.0.1:5022 --tu 2026-12-27 --email EMAIL_TEST --apply
```

- Tạo 43 đơn, thu cọc giả 4.957.500 đ, và gửi 43 email tới hộp thư đó. Sau đó thử 16 đơn sai để xem server có chặn không.
- Kết thúc phải là `KHỚP HẾT`. Có `LỆCH` thì giữ nguyên bảng Excel vừa sinh, đó là lỗi tiền cần xem trước khi gọi Muse.
- Chạy lại thì giữ **nguyên `--tu` và email** để không tạo đơn trùng. Đổi một trong hai là thêm 43 đơn mới.
- Báo "ca chưa mở" thì chưa có đơn nào được tạo. Thường do `prepare-demo` chưa đủ ngày hoặc có ngày nghỉ trong khoảng đó.
- Script chưa có lệnh xóa. Các đơn này sẽ nằm trong báo cáo của Staging, nên đừng nạp vào database dùng để demo nếu bạn muốn số liệu sạch.

Đưa Muse file `docs/qa/muse-data/bang-doi-chieu.md`. Bạn giữ `bang-doi-chieu.xlsx` để lọc và điền số thấy trên màn hình.

## 5. Tự thử năm phút trước khi gọi Muse

Mở link `https://` từ **một máy khác** trong tailnet:

- [ ] `/api/health` trả đúng môi trường Staging.
- [ ] Trang Dịch vụ hiện giá lấy từ database. Tải lại `/booking` không bị 404.
- [ ] Đăng nhập được cả ba tài khoản.
- [ ] Đặt một đơn Hotel gửi trong ngày: tổng 125.000 đ, cọc 37.500 đ, có mã tra cứu.
- [ ] Email tới hộp thư test. Tải được một ảnh nhận bé.

Hỏng mục nào thì sửa trước. Để Muse chạy khi môi trường hỏng chỉ tạo ra báo cáo rác.

## 6. Tắt sau buổi test

```powershell
tailscale serve status
```

Nếu danh sách chỉ có hai đường của PetSpa thì xóa cấu hình:

```powershell
tailscale serve reset
```

Rồi bấm Ctrl+C ở Terminal A và B.

## 7. Dùng báo cáo trong ngày cuối

Mọi lỗi của Muse là **nghi vấn** cho tới khi tái hiện được. Lưu báo cáo thành `docs/qa/2026-12-26-muse-live-test-report.md`, nhờ một phiên review đối chiếu với code và contract, rồi chia:

| Nhóm | Làm gì |
|---|---|
| S1, S2 đã xác nhận | Sửa trước, mỗi lỗi có test tái hiện |
| S3 sửa nhỏ, nhiều người gặp | Sửa sau khi hết S1, S2 |
| Câu hỏi nghiệp vụ | Bạn chốt trước khi ai sửa code |
| S4, tính năng mới, đổi schema | Để sau |

Chia ngày cuối: buổi sáng xác nhận và sửa S1, S2. Đầu chiều sửa S3 đã chọn. **Giữa chiều ngừng nhận sửa mới**, chạy lại toàn bộ test, rồi cho Muse test lại các lỗi đã sửa cùng J1, J3, J4 và bảy ca tiền.
