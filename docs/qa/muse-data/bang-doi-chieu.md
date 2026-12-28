# Bảng đối chiếu tiền

Sinh từ [muse_data.py](muse_data.py), ngày bắt đầu 27/12/2026. Đừng sửa tay, chạy lại script.

Tên khách trong app là `MUSE` cộng mã đơn (nhóm E chung khách `MUSE E`), tên bé là `Bé` cộng mã đơn. Cột **Chênh** so với đơn mốc, thường chỉ khác một điểm. Chênh sai là biết ngay khoản nào tính sai.

## A. Chỉ Spa

| Mã | Kiểm gì | Bé | Nhận | Trả | Cách tính | Tổng | Cọc | Chênh |
|---|---|---|---|---|---|---:|---:|---|
| A01 | Tắm, 4,9 kg (S) | chó 4,9 kg, Tắm sấy vệ sinh (ngày nhận, sáng) | 27/12 sáng | trong ngày | Tắm sấy vệ sinh S 150k × 1 | 150.000 | 0 |  |
| A02 | Tắm, đúng 5 kg (đã sang M) | chó 5 kg, Tắm sấy vệ sinh (ngày nhận, sáng) | 27/12 sáng | trong ngày | Tắm sấy vệ sinh M 200k × 1 | 200.000 | 0 | +50.000 so với A01 |
| A03 | Tắm, 14,9 kg (vẫn M) | chó 14,9 kg, Tắm sấy vệ sinh (ngày nhận, sáng) | 28/12 sáng | trong ngày | Tắm sấy vệ sinh M 200k × 1 | 200.000 | 0 | 0 so với A02 |
| A04 | Tắm, đúng 15 kg (đã sang L) | chó 15 kg, Tắm sấy vệ sinh (ngày nhận, sáng) | 28/12 sáng | trong ngày | Tắm sấy vệ sinh L 250k × 1 | 250.000 | 0 | +50.000 so với A03 |
| A05 | Tắm, 24,9 kg (vẫn L) | chó 24,9 kg, Tắm sấy vệ sinh (ngày nhận, sáng) | 29/12 sáng | trong ngày | Tắm sấy vệ sinh L 250k × 1 | 250.000 | 0 | 0 so với A04 |
| A06 | Tắm, đúng 25 kg (đã sang XL) | chó 25 kg, Tắm sấy vệ sinh (ngày nhận, sáng) | 29/12 sáng | trong ngày | Tắm sấy vệ sinh XL 300k × 1 | 300.000 | 0 | +50.000 so với A05 |
| A07 | Mèo cùng cân nặng, giá không đổi | mèo 5 kg, Tắm sấy vệ sinh (ngày nhận, sáng) | 30/12 sáng | trong ngày | Tắm sấy vệ sinh M 200k × 1 | 200.000 | 0 | 0 so với A02 |
| A08 | Vệ sinh tai size S | chó 3 kg, Vệ sinh tai (ngày nhận, sáng) | 27/12 sáng | trong ngày | Vệ sinh tai S 50k × 1 | 50.000 | 0 |  |
| A09 | Vệ sinh tai size M | chó 10 kg, Vệ sinh tai (ngày nhận, sáng) | 28/12 sáng | trong ngày | Vệ sinh tai M 70k × 1 | 70.000 | 0 | +20.000 so với A08 |
| A10 | Vệ sinh tai size L | chó 20 kg, Vệ sinh tai (ngày nhận, sáng) | 29/12 sáng | trong ngày | Vệ sinh tai L 90k × 1 | 90.000 | 0 | +20.000 so với A09 |
| A11 | Vệ sinh tai size XL | chó 30 kg, Vệ sinh tai (ngày nhận, sáng) | 30/12 sáng | trong ngày | Vệ sinh tai XL 110k × 1 | 110.000 | 0 | +20.000 so với A10 |
| A12 | Combo size S | chó 3 kg, Combo (ngày nhận, sáng) | 31/12 sáng | trong ngày | Combo S 350k × 1 | 350.000 | 0 |  |
| A13 | Combo size M | chó 10 kg, Combo (ngày nhận, sáng) | 01/01 sáng | trong ngày | Combo M 480k × 1 | 480.000 | 0 | +130.000 so với A12 |
| A14 | Combo size L | chó 20 kg, Combo (ngày nhận, sáng) | 02/01 sáng | trong ngày | Combo L 620k × 1 | 620.000 | 0 | +140.000 so với A13 |
| A15 | Combo size XL | chó 30 kg, Combo (ngày nhận, sáng) | 03/01 sáng | trong ngày | Combo XL 800k × 1 | 800.000 | 0 | +180.000 so với A14 |
| A16 | Hai dịch vụ lẻ cùng ca | chó 5 kg, Tắm sấy vệ sinh (ngày nhận, sáng), Vệ sinh tai (ngày nhận, sáng) | 04/01 sáng | trong ngày | Tắm sấy vệ sinh M 200k × 1 + Vệ sinh tai M 70k × 1 | 270.000 | 0 | +70.000 so với A02 |
| | **Cộng nhóm** | | | | | **4.390.000** | **0** | |

## B. Chỉ Hotel

| Mã | Kiểm gì | Bé | Nhận | Trả | Cách tính | Tổng | Cọc | Chênh |
|---|---|---|---|---|---|---:|---:|---|
| B01 | Gửi trong ngày = 50% giá đêm | chó 8 kg, Tiêu Chuẩn | 27/12 sáng | 27/12 chiều | TC 250k × 50% | 125.000 | 37.500 |  |
| B02 | Nhận và trả cùng một ca, giá như B01 | chó 8 kg, Tiêu Chuẩn | 27/12 sáng | 27/12 sáng | TC 250k × 50% | 125.000 | 37.500 | 0 so với B01 |
| B03 | Trong ngày, phòng VIP | chó 8 kg, VIP | 27/12 sáng | 27/12 chiều | VIP 450k × 50% | 225.000 | 67.500 | +100.000 so với B01 |
| B04 | 1 đêm, trả sáng | chó 8 kg, Tiêu Chuẩn | 27/12 sáng | 28/12 sáng | TC 250k × 1 đêm | 250.000 | 75.000 | +125.000 so với B01 |
| B05 | 1 đêm, trả chiều: thêm 50% | chó 8 kg, Tiêu Chuẩn | 28/12 sáng | 29/12 chiều | TC 250k × 1 đêm + trả chiều 250k × 50% | 375.000 | 112.500 | +125.000 so với B04 |
| B06 | Nhận chiều, giá như nhận sáng | chó 8 kg, Tiêu Chuẩn | 28/12 chiều | 29/12 sáng | TC 250k × 1 đêm | 250.000 | 75.000 | 0 so với B04 |
| B07 | Bé 30 kg, giá phòng không đổi | chó 30 kg, Tiêu Chuẩn | 28/12 sáng | 29/12 sáng | TC 250k × 1 đêm | 250.000 | 75.000 | 0 so với B04 |
| B08 | VIP 1 đêm, trả sáng | chó 8 kg, VIP | 27/12 sáng | 28/12 sáng | VIP 450k × 1 đêm | 450.000 | 135.000 | +200.000 so với B04 |
| B09 | VIP 1 đêm, trả chiều | chó 8 kg, VIP | 28/12 sáng | 29/12 chiều | VIP 450k × 1 đêm + trả chiều 450k × 50% | 675.000 | 202.500 | +225.000 so với B08 |
| B10 | 3 đêm, trả sáng | chó 8 kg, Tiêu Chuẩn | 29/12 sáng | 01/01 sáng | TC 250k × 3 đêm | 750.000 | 225.000 | +500.000 so với B04 |
| B11 | 3 đêm, trả chiều: phụ thu chỉ một lần | chó 8 kg, Tiêu Chuẩn | 29/12 sáng | 01/01 chiều | TC 250k × 3 đêm + trả chiều 250k × 50% | 875.000 | 262.500 | +125.000 so với B10 |
| B12 | 7 đêm, trả sáng | chó 8 kg, Tiêu Chuẩn | 29/12 sáng | 05/01 sáng | TC 250k × 7 đêm | 1.750.000 | 525.000 | +1.000.000 so với B10 |
| | **Cộng nhóm** | | | | | **6.100.000** | **1.830.000** | |

## C. Chăm sóc riêng

| Mã | Kiểm gì | Bé | Nhận | Trả | Cách tính | Tổng | Cọc | Chênh |
|---|---|---|---|---|---|---:|---:|---|
| C01 | Chăm riêng trong ngày: tính một lần | chó 8 kg, Tiêu Chuẩn, chăm riêng: uống thuốc | 01/01 sáng | 01/01 chiều | TC 250k × 50% + chăm riêng 50k × 1 | 175.000 | 52.500 | +50.000 so với B01 |
| C02 | Chăm riêng 1 đêm | chó 8 kg, Tiêu Chuẩn, chăm riêng: ăn riêng | 01/01 sáng | 02/01 sáng | TC 250k × 1 đêm + chăm riêng 50k × 1 | 300.000 | 90.000 | +50.000 so với B04 |
| C03 | Chọn cả 4 việc, vẫn một mức giá | chó 8 kg, Tiêu Chuẩn, chăm riêng: uống thuốc, ăn riêng, dạo chơi, theo dõi sát | 02/01 sáng | 03/01 sáng | TC 250k × 1 đêm + chăm riêng 50k × 1 | 300.000 | 90.000 | 0 so với C02 |
| C04 | VIP 2 đêm, trả chiều, chăm riêng | chó 8 kg, VIP, chăm riêng: dạo chơi | 28/12 sáng | 30/12 chiều | VIP 450k × 2 đêm + trả chiều 450k × 50% + chăm riêng 50k × 2 | 1.225.000 | 367.500 |  |
| | **Cộng nhóm** | | | | | **2.000.000** | **600.000** | |

## D. Hotel kèm Spa

| Mã | Kiểm gì | Bé | Nhận | Trả | Cách tính | Tổng | Cọc | Chênh |
|---|---|---|---|---|---|---:|---:|---|
| D01 | 2 đêm, không Spa (mốc so) | chó 8 kg, Tiêu Chuẩn | 02/01 sáng | 04/01 sáng | TC 250k × 2 đêm | 500.000 | 150.000 |  |
| D02 | Thêm 1 buổi tắm | chó 8 kg, Tiêu Chuẩn, Tắm sấy vệ sinh (ngày nhận +1, sáng) | 03/01 sáng | 05/01 sáng | TC 250k × 2 đêm + Tắm sấy vệ sinh M 200k × 1 | 700.000 | 210.000 | +200.000 so với D01 |
| D03 | Thêm 2 buổi tắm, cách 1 ngày | chó 8 kg, Tiêu Chuẩn, Tắm sấy vệ sinh (ngày nhận, sáng), Tắm sấy vệ sinh (ngày nhận +1, sáng) | 05/01 sáng | 07/01 sáng | TC 250k × 2 đêm + Tắm sấy vệ sinh M 200k × 2 | 900.000 | 270.000 | +200.000 so với D02 |
| D04 | Combo và tắm lẻ khác ngày | chó 8 kg, Tiêu Chuẩn, Combo (ngày nhận, sáng), Tắm sấy vệ sinh (ngày nhận +1, sáng) | 07/01 sáng | 09/01 sáng | TC 250k × 2 đêm + Combo M 480k × 1 + Tắm sấy vệ sinh M 200k × 1 | 1.180.000 | 354.000 | +680.000 so với D01 |
| D05 | 2 buổi tắm cách đúng 7 ngày | chó 8 kg, Tiêu Chuẩn, Tắm sấy vệ sinh (ngày nhận, sáng), Tắm sấy vệ sinh (ngày nhận +7, sáng) | 05/01 sáng | 12/01 sáng | TC 250k × 7 đêm + Tắm sấy vệ sinh M 200k × 2 | 2.150.000 | 645.000 | +400.000 so với B12 |
| D06 | Đủ mọi khoản: VIP, trả chiều, chăm riêng, combo | chó 20 kg, VIP, chăm riêng: uống thuốc, Combo (ngày nhận, sáng) | 09/01 sáng | 10/01 chiều | VIP 450k × 1 đêm + trả chiều 450k × 50% + chăm riêng 50k × 1 + Combo L 620k × 1 | 1.345.000 | 403.500 | +670.000 so với B09 |
| | **Cộng nhóm** | | | | | **6.775.000** | **2.032.500** | |

## E. Khách quen, nhiều bé

| Mã | Kiểm gì | Bé | Nhận | Trả | Cách tính | Tổng | Cọc | Chênh |
|---|---|---|---|---|---|---:|---:|---|
| E01 | 2 bé khác size, chỉ Spa | Bé 1: chó 3 kg, Tắm sấy vệ sinh (ngày nhận, sáng); Bé 2: chó 30 kg, Tắm sấy vệ sinh (ngày nhận, sáng) | 10/01 sáng | trong ngày | Tắm sấy vệ sinh S 150k × 1 + Tắm sấy vệ sinh XL 300k × 1 | 450.000 | 0 |  |
| E02 | 2 bé, 2 phòng khác loại | Bé 1: chó 8 kg, Tiêu Chuẩn; Bé 2: chó 8 kg, VIP | 04/01 sáng | 05/01 sáng | TC 250k × 1 đêm + VIP 450k × 1 đêm | 700.000 | 210.000 | +450.000 so với B04 |
| E03 | 2 bé, chỉ 1 bé chăm riêng | Bé 1: chó 8 kg, Tiêu Chuẩn, chăm riêng: ăn riêng; Bé 2: chó 8 kg, Tiêu Chuẩn | 09/01 sáng | 10/01 sáng | TC 250k × 1 đêm + chăm riêng 50k × 1 + TC 250k × 1 đêm | 550.000 | 165.000 | +250.000 so với C02 |
| E04 | 1 bé ở Hotel, 1 bé chỉ Spa: cọc trên toàn đơn | Bé 1: chó 8 kg, Tiêu Chuẩn; Bé 2: chó 3 kg, Tắm sấy vệ sinh (ngày nhận, sáng) | 06/01 sáng | 07/01 sáng | TC 250k × 1 đêm + Tắm sấy vệ sinh S 150k × 1 | 400.000 | 120.000 | +150.000 so với B04 |
| E05 | 4 bé đủ 4 size, chia hai ca | Bé 1: chó 4,99 kg, Tắm sấy vệ sinh (ngày nhận, sáng); Bé 2: chó 5 kg, Tắm sấy vệ sinh (ngày nhận, sáng); Bé 3: chó 15 kg, Tắm sấy vệ sinh (ngày nhận, chiều); Bé 4: chó 25 kg, Tắm sấy vệ sinh (ngày nhận, chiều) | 11/01 sáng | trong ngày | Tắm sấy vệ sinh S 150k × 1 + Tắm sấy vệ sinh M 200k × 1 + Tắm sấy vệ sinh L 250k × 1 + Tắm sấy vệ sinh XL 300k × 1 | 900.000 | 0 |  |
| | **Cộng nhóm** | | | | | **3.000.000** | **495.000** | |

## V. Tester tự nhập tay

| Mã | Kiểm gì | Bé | Nhận | Trả | Cách tính | Tổng | Cọc | Chênh |
|---|---|---|---|---|---|---:|---:|---|
| V1 | Đơn lớn nhiều khoản | chó 3 kg, Tiêu Chuẩn, chăm riêng: uống thuốc, Tắm sấy vệ sinh (ngày nhận +1, sáng), Tắm sấy vệ sinh (ngày nhận +3, sáng), Tắm sấy vệ sinh (ngày nhận +5, sáng) | tự chọn, sáng | +7 đêm, sáng | TC 250k × 7 đêm + chăm riêng 50k × 7 + Tắm sấy vệ sinh S 150k × 3 | 2.550.000 | 765.000 |  |
| V2 | Gửi trong ngày | chó 8 kg, Tiêu Chuẩn | tự chọn, sáng | cùng ngày, chiều | TC 250k × 50% | 125.000 | 37.500 |  |
| V3 | V2 thêm chăm riêng | chó 8 kg, Tiêu Chuẩn, chăm riêng: ăn riêng | tự chọn, sáng | cùng ngày, chiều | TC 250k × 50% + chăm riêng 50k × 1 | 175.000 | 52.500 | +50.000 so với V2 |
| V4 | 2 đêm, trả chiều | chó 8 kg, Tiêu Chuẩn | tự chọn, sáng | +2 đêm, chiều | TC 250k × 2 đêm + trả chiều 250k × 50% | 625.000 | 187.500 |  |
| V6 | Trong ngày, bé L làm combo | chó 20 kg, Tiêu Chuẩn, Combo (ngày nhận, chiều) | tự chọn, sáng | cùng ngày, chiều | TC 250k × 50% + Combo L 620k × 1 | 745.000 | 223.500 |  |
| V7 | 3 đêm, trả chiều, chăm riêng | chó 8 kg, Tiêu Chuẩn, chăm riêng: ăn riêng | tự chọn, sáng | +3 đêm, chiều | TC 250k × 3 đêm + trả chiều 250k × 50% + chăm riêng 50k × 3 | 1.025.000 | 307.500 |  |
| | **Cộng nhóm** | | | | | **5.245.000** | **1.573.500** | |

**Cộng A đến E (nạp sẵn, 43 đơn):** tổng 22.265.000, cọc 4.957.500.

## N. Đơn phải bị chặn

Trên form, tốt nhất là không chọn được ngay từ đầu. Nếu vẫn gửi được thì server phải từ chối và báo dễ hiểu.

| Mã | Thử làm | Đơn | Mã lỗi server |
|---|---|---|---|
| N01 | Đặt lẻ Cắt tỉa (chỉ có trong combo) | chó 8 kg, Cắt tỉa (ngày nhận, sáng) | `VALIDATION_FAILED` |
| N02 | Combo và tắm lẻ cùng bé, cùng ngày | chó 8 kg, Tiêu Chuẩn, Tắm sấy vệ sinh (ngày nhận, sáng), Combo (ngày nhận, sáng) | `VALIDATION_FAILED` |
| N03 | Hai buổi tắm cùng bé trong một ngày | chó 8 kg, Tiêu Chuẩn, Tắm sấy vệ sinh (ngày nhận, sáng), Tắm sấy vệ sinh (ngày nhận, chiều) | `VALIDATION_FAILED` |
| N04 | Hai buổi tắm cách 8 ngày | chó 8 kg, Tiêu Chuẩn, Tắm sấy vệ sinh (ngày nhận, sáng), Tắm sấy vệ sinh (ngày nhận +8, sáng) | `VALIDATION_FAILED` |
| N05 | Gửi trong ngày mà không chọn ca trả | chó 8 kg, Tiêu Chuẩn | `VALIDATION_FAILED` |
| N06 | Nhận chiều, trả sáng cùng ngày | chó 8 kg, Tiêu Chuẩn | `VALIDATION_FAILED` |
| N07 | Ngày trả trước ngày nhận | chó 8 kg, Tiêu Chuẩn | `INVALID_DATE_RANGE` |
| N08 | Đơn chỉ Spa mà gửi ca trả | chó 8 kg, Tắm sấy vệ sinh (ngày nhận, sáng) | `VALIDATION_FAILED` |
| N09 | Uống thuốc mà không ghi tên và liều | chó 8 kg, Tiêu Chuẩn, chăm riêng: uống thuốc | `VALIDATION_FAILED` |
| N10 | Chăm riêng cho bé không ở Hotel | chó 8 kg, chăm riêng: ăn riêng, Tắm sấy vệ sinh (ngày nhận, sáng) | `VALIDATION_FAILED` |
| N11 | Cân nặng 0 | chó 0 kg, Tắm sấy vệ sinh (ngày nhận, sáng) | `VALIDATION_FAILED` |
| N12 | Số điện thoại 9 số | chó 8 kg, Tắm sấy vệ sinh (ngày nhận, sáng) | `VALIDATION_FAILED` |
| N13 | 6 bé Tiêu Chuẩn cùng đêm (tiệm có 5 phòng) | Bé 1: chó 8 kg, Tiêu Chuẩn; Bé 2: chó 8 kg, Tiêu Chuẩn; Bé 3: chó 8 kg, Tiêu Chuẩn; Bé 4: chó 8 kg, Tiêu Chuẩn; Bé 5: chó 8 kg, Tiêu Chuẩn; Bé 6: chó 8 kg, Tiêu Chuẩn | `CAPACITY_EXCEEDED` |
| N14 | Buổi Spa chiều nhưng trả ca sáng | chó 8 kg, Tiêu Chuẩn, Tắm sấy vệ sinh (ngày nhận +1, chiều) | `VALIDATION_FAILED` |
| N15 | Bé không chọn phòng lẫn dịch vụ | chó 8 kg | `VALIDATION_FAILED` |
| N16 | 5 bé tắm cùng ca (300 phút, ca chỉ có 240) | Bé 1: chó 8 kg, Tắm sấy vệ sinh (ngày nhận, sáng); Bé 2: chó 8 kg, Tắm sấy vệ sinh (ngày nhận, sáng); Bé 3: chó 8 kg, Tắm sấy vệ sinh (ngày nhận, sáng); Bé 4: chó 8 kg, Tắm sấy vệ sinh (ngày nhận, sáng); Bé 5: chó 8 kg, Tắm sấy vệ sinh (ngày nhận, sáng) | `CAPACITY_EXCEEDED` |
