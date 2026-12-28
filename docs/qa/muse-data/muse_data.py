"""Bộ dữ liệu test PetSpa: bảng đối chiếu tiền, và nạp thử vào API để so.

  python muse_data.py                         chỉ xuất bảng, không gọi mạng
  python muse_data.py --url http://127.0.0.1:5022 --email <hộp thư test> --apply
                                              nạp đơn, thu cọc giả, ghi số server vào bảng

Đáp án tính riêng trong file này từ luật nghiệp vụ, không lấy từ server.
Cùng --tu và --email thì chạy lại không tạo đơn trùng. Không bao giờ in mật khẩu hay token.
"""
import argparse
import getpass
import json
import os
import sys
import urllib.error
import urllib.request
import uuid
from collections import Counter
from datetime import date, datetime, timedelta, timezone
from pathlib import Path
from urllib.parse import urlparse

GIA = {  # S, M, L, XL
    "TAM": ("Tắm sấy vệ sinh", 60, (150_000, 200_000, 250_000, 300_000)),
    "TAI": ("Vệ sinh tai", 30, (50_000, 70_000, 90_000, 110_000)),
    "COMBO": ("Combo Tắm Cắt Toàn Diện", 150, (350_000, 480_000, 620_000, 800_000)),
}
PHONG = {"TC": ("Phòng Tiêu Chuẩn", 250_000), "VIP": ("Phòng VIP", 450_000)}
CHAM_RIENG = 50_000
VIEC = {"UONG_THUOC": "uống thuốc", "AN_RIENG": "ăn riêng", "DAO_CHOI": "dạo chơi", "THEO_DOI_SAT": "theo dõi sát"}
CA = {"S": "Ca Sáng", "C": "Ca Chiều"}
# Chừa chỗ cho người test: tiệm có 5 Tiêu Chuẩn, 3 VIP, 240 phút Spa mỗi ca.
TRAN_NAP = {"TC": 3, "VIP": 2, "SPA": 150}


def be(kg, phong=None, spa=(), cham=(), loai="CHO"):
    """spa: các buổi (gói, cách ngày nhận mấy ngày, ca)."""
    return dict(kg=kg, phong=phong, spa=list(spa), cham=list(cham), loai=loai)


def don(ma, kiem, nhan, dem, tra, *pets, so_voi=None, khach=None, nap=True):
    """tra=None là đơn chỉ Spa."""
    return dict(ma=ma, kiem=kiem, nhan=nhan, dem=dem, tra=tra, be=list(pets), so_voi=so_voi, khach=khach or ma, nap=nap)


TAM, TAI, COMBO = ("TAM", 0, "S"), ("TAI", 0, "S"), ("COMBO", 0, "S")
THUOC = ("UONG_THUOC",)
DON = [
    # A. Chỉ Spa: đủ mọi ô giá và hai phía của từng mốc cân nặng
    don("A01", "Tắm, 4,9 kg (S)", "S", 0, None, be(4.9, spa=[TAM])),
    don("A02", "Tắm, đúng 5 kg (đã sang M)", "S", 0, None, be(5, spa=[TAM]), so_voi="A01"),
    don("A03", "Tắm, 14,9 kg (vẫn M)", "S", 0, None, be(14.9, spa=[TAM]), so_voi="A02"),
    don("A04", "Tắm, đúng 15 kg (đã sang L)", "S", 0, None, be(15, spa=[TAM]), so_voi="A03"),
    don("A05", "Tắm, 24,9 kg (vẫn L)", "S", 0, None, be(24.9, spa=[TAM]), so_voi="A04"),
    don("A06", "Tắm, đúng 25 kg (đã sang XL)", "S", 0, None, be(25, spa=[TAM]), so_voi="A05"),
    don("A07", "Mèo cùng cân nặng, giá không đổi", "S", 0, None, be(5, spa=[TAM], loai="MEO"), so_voi="A02"),
    don("A08", "Vệ sinh tai size S", "S", 0, None, be(3, spa=[TAI])),
    don("A09", "Vệ sinh tai size M", "S", 0, None, be(10, spa=[TAI]), so_voi="A08"),
    don("A10", "Vệ sinh tai size L", "S", 0, None, be(20, spa=[TAI]), so_voi="A09"),
    don("A11", "Vệ sinh tai size XL", "S", 0, None, be(30, spa=[TAI]), so_voi="A10"),
    don("A12", "Combo size S", "S", 0, None, be(3, spa=[COMBO])),
    don("A13", "Combo size M", "S", 0, None, be(10, spa=[COMBO]), so_voi="A12"),
    don("A14", "Combo size L", "S", 0, None, be(20, spa=[COMBO]), so_voi="A13"),
    don("A15", "Combo size XL", "S", 0, None, be(30, spa=[COMBO]), so_voi="A14"),
    don("A16", "Hai dịch vụ lẻ cùng ca", "S", 0, None, be(5, spa=[TAM, TAI]), so_voi="A02"),
    # B. Chỉ Hotel: số đêm, loại phòng, ca trả
    don("B01", "Gửi trong ngày = 50% giá đêm", "S", 0, "C", be(8, "TC")),
    don("B02", "Nhận và trả cùng một ca, giá như B01", "S", 0, "S", be(8, "TC"), so_voi="B01"),
    don("B03", "Trong ngày, phòng VIP", "S", 0, "C", be(8, "VIP"), so_voi="B01"),
    don("B04", "1 đêm, trả sáng", "S", 1, "S", be(8, "TC"), so_voi="B01"),
    don("B05", "1 đêm, trả chiều: thêm 50%", "S", 1, "C", be(8, "TC"), so_voi="B04"),
    don("B06", "Nhận chiều, giá như nhận sáng", "C", 1, "S", be(8, "TC"), so_voi="B04"),
    don("B07", "Bé 30 kg, giá phòng không đổi", "S", 1, "S", be(30, "TC"), so_voi="B04"),
    don("B08", "VIP 1 đêm, trả sáng", "S", 1, "S", be(8, "VIP"), so_voi="B04"),
    don("B09", "VIP 1 đêm, trả chiều", "S", 1, "C", be(8, "VIP"), so_voi="B08"),
    don("B10", "3 đêm, trả sáng", "S", 3, "S", be(8, "TC"), so_voi="B04"),
    don("B11", "3 đêm, trả chiều: phụ thu chỉ một lần", "S", 3, "C", be(8, "TC"), so_voi="B10"),
    don("B12", "7 đêm, trả sáng", "S", 7, "S", be(8, "TC"), so_voi="B10"),
    # C. Chăm sóc riêng
    don("C01", "Chăm riêng trong ngày: tính một lần", "S", 0, "C", be(8, "TC", cham=THUOC), so_voi="B01"),
    don("C02", "Chăm riêng 1 đêm", "S", 1, "S", be(8, "TC", cham=["AN_RIENG"]), so_voi="B04"),
    don("C03", "Chọn cả 4 việc, vẫn một mức giá", "S", 1, "S", be(8, "TC", cham=list(VIEC)), so_voi="C02"),
    don("C04", "VIP 2 đêm, trả chiều, chăm riêng", "S", 2, "C", be(8, "VIP", cham=["DAO_CHOI"])),
    # D. Hotel kèm Spa
    don("D01", "2 đêm, không Spa (mốc so)", "S", 2, "S", be(8, "TC")),
    don("D02", "Thêm 1 buổi tắm", "S", 2, "S", be(8, "TC", [("TAM", 1, "S")]), so_voi="D01"),
    don("D03", "Thêm 2 buổi tắm, cách 1 ngày", "S", 2, "S", be(8, "TC", [("TAM", 0, "S"), ("TAM", 1, "S")]), so_voi="D02"),
    don("D04", "Combo và tắm lẻ khác ngày", "S", 2, "S", be(8, "TC", [("COMBO", 0, "S"), ("TAM", 1, "S")]), so_voi="D01"),
    don("D05", "2 buổi tắm cách đúng 7 ngày", "S", 7, "S", be(8, "TC", [("TAM", 0, "S"), ("TAM", 7, "S")]), so_voi="B12"),
    don("D06", "Đủ mọi khoản: VIP, trả chiều, chăm riêng, combo", "S", 1, "C",
        be(20, "VIP", [("COMBO", 0, "S")], THUOC), so_voi="B09"),
    # E. Một khách quen đặt nhiều đơn, nhiều bé
    don("E01", "2 bé khác size, chỉ Spa", "S", 0, None, be(3, spa=[TAM]), be(30, spa=[TAM]), khach="E"),
    don("E02", "2 bé, 2 phòng khác loại", "S", 1, "S", be(8, "TC"), be(8, "VIP"), khach="E", so_voi="B04"),
    don("E03", "2 bé, chỉ 1 bé chăm riêng", "S", 1, "S", be(8, "TC", cham=["AN_RIENG"]), be(8, "TC"), khach="E", so_voi="C02"),
    don("E04", "1 bé ở Hotel, 1 bé chỉ Spa: cọc trên toàn đơn", "S", 1, "S", be(8, "TC"), be(3, spa=[TAM]), khach="E", so_voi="B04"),
    don("E05", "4 bé đủ 4 size, chia hai ca", "S", 0, None, be(4.99, spa=[TAM]), be(5, spa=[TAM]),
        be(15, spa=[("TAM", 0, "C")]), be(25, spa=[("TAM", 0, "C")]), khach="E"),
    # V. Tester tự nhập tay, script không nạp
    don("V1", "Đơn lớn nhiều khoản", "S", 7, "S", be(3, "TC", [("TAM", 1, "S"), ("TAM", 3, "S"), ("TAM", 5, "S")], THUOC), nap=False),
    don("V2", "Gửi trong ngày", "S", 0, "C", be(8, "TC"), nap=False),
    don("V3", "V2 thêm chăm riêng", "S", 0, "C", be(8, "TC", cham=["AN_RIENG"]), so_voi="V2", nap=False),
    don("V4", "2 đêm, trả chiều", "S", 2, "C", be(8, "TC"), nap=False),
    don("V6", "Trong ngày, bé L làm combo", "S", 0, "C", be(20, "TC", [("COMBO", 0, "C")]), nap=False),
    don("V7", "3 đêm, trả chiều, chăm riêng", "S", 3, "C", be(8, "TC", cham=["AN_RIENG"]), nap=False),
]
VF, CAP = "VALIDATION_FAILED", "CAPACITY_EXCEEDED"
CAT = ("CAT", 0, "S")
# Đơn phải bị chặn: (đơn, mã lỗi mong đợi, sửa thẳng vào payload nếu cần)
CHAN = [
    (don("N01", "Đặt lẻ Cắt tỉa (chỉ có trong combo)", "S", 0, None, be(8, spa=[CAT])), VF, None),
    (don("N02", "Combo và tắm lẻ cùng bé, cùng ngày", "S", 1, "S", be(8, "TC", [TAM, COMBO])), VF, None),
    (don("N03", "Hai buổi tắm cùng bé trong một ngày", "S", 1, "S", be(8, "TC", [TAM, ("TAM", 0, "C")])), VF, None),
    (don("N04", "Hai buổi tắm cách 8 ngày", "S", 8, "S", be(8, "TC", [TAM, ("TAM", 8, "S")])), VF, None),
    (don("N05", "Gửi trong ngày mà không chọn ca trả", "S", 0, None, be(8, "TC")), VF, None),
    (don("N06", "Nhận chiều, trả sáng cùng ngày", "C", 0, "S", be(8, "TC")), VF, None),
    (don("N07", "Ngày trả trước ngày nhận", "S", 0, None, be(8, "TC")), "INVALID_DATE_RANGE", "ngay_tra_truoc"),
    (don("N08", "Đơn chỉ Spa mà gửi ca trả", "S", 0, "C", be(8, spa=[TAM])), VF, None),
    (don("N09", "Uống thuốc mà không ghi tên và liều", "S", 1, "S", be(8, "TC", cham=THUOC)), VF, "bo_ghi_chu_thuoc"),
    (don("N10", "Chăm riêng cho bé không ở Hotel", "S", 0, None, be(8, spa=[TAM], cham=["AN_RIENG"])), VF, None),
    (don("N11", "Cân nặng 0", "S", 0, None, be(0, spa=[TAM])), VF, None),
    (don("N12", "Số điện thoại 9 số", "S", 0, None, be(8, spa=[TAM])), VF, "sdt_9_so"),
    (don("N13", "6 bé Tiêu Chuẩn cùng đêm (tiệm có 5 phòng)", "S", 1, "S", *[be(8, "TC") for _ in range(6)]), CAP, None),
    (don("N14", "Buổi Spa chiều nhưng trả ca sáng", "S", 1, "S", be(8, "TC", [("TAM", 1, "C")])), VF, None),
    (don("N15", "Bé không chọn phòng lẫn dịch vụ", "S", 0, None, be(8)), VF, None),
    (don("N16", "5 bé tắm cùng ca (300 phút, ca chỉ có 240)", "S", 0, None, *[be(8, spa=[TAM]) for _ in range(5)]), CAP, None),
]


def size(kg):
    return 0 if kg < 5 else 1 if kg < 15 else 2 if kg < 25 else 3


def tinh(d):
    """Đáp án theo luật. Trả về từng khoản và câu giải thích."""
    phong = phu_thu = cham = spa = 0
    giai = []
    for p in d["be"]:
        if p["phong"]:
            ten, gia = PHONG[p["phong"]]
            if d["dem"] == 0:
                phong += gia // 2
                giai.append(f"{p['phong']} {gia // 1000}k × 50%")
            else:
                phong += gia * d["dem"]
                giai.append(f"{p['phong']} {gia // 1000}k × {d['dem']} đêm")
                if d["tra"] == "C":
                    phu_thu += gia // 2
                    giai.append(f"trả chiều {gia // 1000}k × 50%")
            if p["cham"]:
                lan = max(1, d["dem"])
                cham += CHAM_RIENG * lan
                giai.append(f"chăm riêng 50k × {lan}")
        for goi, n in Counter(s[0] for s in p["spa"]).items():
            gia = GIA[goi][2][size(p["kg"])]
            spa += gia * n
            giai.append(f"{'Combo' if goi == 'COMBO' else GIA[goi][0]} {'S M L XL'.split()[size(p['kg'])]} {gia // 1000}k × {n}")
    tong = phong + phu_thu + cham + spa
    coc = tong * 30 // 100 if any(p["phong"] for p in d["be"]) else 0
    return dict(phong=phong, phu_thu=phu_thu, cham=cham, spa=spa, tong=tong, coc=coc, giai=" + ".join(giai))


def xep_lich():
    """Xếp từng đơn vào ngày sớm nhất còn chỗ trong TRAN_NAP. Kết quả luôn giống nhau."""
    dung = Counter()
    for d in DON:
        if not d["nap"]:
            continue
        can = Counter()
        for p in d["be"]:
            if p["phong"]:
                for i in range(max(1, d["dem"])):
                    can[p["phong"], i, ""] += 1
            for goi, i, ca in p["spa"]:
                can["SPA", i, ca] += GIA[goi][1]
        n = 0
        while any(dung[k, n + i, ca] + v > TRAN_NAP[k] for (k, i, ca), v in can.items()):
            n += 1
        for (k, i, ca), v in can.items():
            dung[k, n + i, ca] += v
        d["ngay"] = n
    return max(d["ngay"] + d["dem"] for d in DON if d["nap"])


def tu_kiem():
    dap_an = {"V1": (2_550_000, 765_000), "V2": (125_000, 37_500), "V3": (175_000, 52_500),
              "V4": (625_000, 187_500), "V6": (745_000, 223_500), "V7": (1_025_000, 307_500)}
    theo_ma = {d["ma"]: d for d in DON}
    assert len(theo_ma) == len(DON)
    for ma, mong in dap_an.items():
        r = tinh(theo_ma[ma])
        assert (r["tong"], r["coc"]) == mong, ma
    assert all(d["so_voi"] is None or d["so_voi"] in theo_ma for d in DON)


# ---------- Gọi API ----------

class Api:
    def __init__(self, url):
        self.url, self.token = url.rstrip("/"), None

    def goi(self, method, path, body=None):
        req = urllib.request.Request(self.url + path, method=method,
                                     data=None if body is None else json.dumps(body).encode())
        req.add_header("Content-Type", "application/json")
        if self.token:
            req.add_header("Authorization", "Bearer " + self.token)
        try:
            with urllib.request.urlopen(req, timeout=60) as r:
                return r.status, json.load(r)
        except urllib.error.HTTPError as e:
            try:
                return e.code, json.loads(e.read())
            except ValueError:
                return e.code, {"errorCode": f"HTTP_{e.code}", "message": ""}

    def lay(self, method, path, body=None):
        ma, r = self.goi(method, path, body)
        if ma >= 400:
            sys.exit(f"DỪNG: {method} {path} trả {ma} {r.get('errorCode')} {r.get('message')}")
        return r["data"]


def rid(*phan):
    return str(uuid.uuid5(uuid.NAMESPACE_URL, "petspa-muse|" + "|".join(map(str, phan))))


def so_dien_thoai(khach):
    ds = sorted({d["khach"] for d in DON} | {d["ma"] for d, _, _ in CHAN})
    return f"0900000{ds.index(khach):03d}"


def lam_payload(d, tu, email, slot, id_goi, id_phong, sua=None):
    nhan = tu + timedelta(days=d.get("ngay", 0))
    tra = nhan + timedelta(days=d["dem"])
    be_json = []
    for i, p in enumerate(d["be"], 1):
        b = dict(canNangKhaiBao=p["kg"], loaiPet=p["loai"], tenThuCung=f"Bé {d['ma']}-{i}",
                 dichVu=[{("maCombo" if g == "COMBO" else "maDichVu"): id_goi[g],
                          "maKhungGio": slot[nhan + timedelta(days=n), ca]} for g, n, ca in p["spa"]])
        if p["phong"]:
            b["maLoaiPhong"] = id_phong[p["phong"]]
        if p["cham"]:
            b["chamSocRieng"] = {"viec": p["cham"]}
            if "UONG_THUOC" in p["cham"] and sua != "bo_ghi_chu_thuoc":
                b["chamSocRieng"]["ghiChuThuoc"] = "Thuốc giả A, 1 viên sau ăn sáng"
        be_json.append(b)
    sdt = so_dien_thoai(d["khach"])
    body = dict(requestId=rid(d["ma"], tu, email), maKhungGio=slot[nhan, d["nhan"]], ngayTra=tra.isoformat(),
                lienHe=dict(hoTen=f"MUSE {d['khach']}", soDienThoai=sdt[:9] if sua == "sdt_9_so" else sdt, email=email),
                thuCung=be_json, ghiChu=f"Dữ liệu test {d['ma']}: {d['kiem']}")
    if d["tra"]:
        body["maKhungGioTra"] = slot[tra, d["tra"]]
    if sua == "ngay_tra_truoc":
        body["ngayTra"] = (nhan - timedelta(days=1)).isoformat()
    return body


def nap(url, email, tu, cuoi):
    u = urlparse(url)
    if u.scheme != "https" and u.hostname not in ("localhost", "127.0.0.1"):
        sys.exit("DỪNG: ngoài máy này thì phải dùng https.")
    api = Api(url)
    _, health = api.goi("GET", "/api/health")
    if health.get("environment") not in ("Development", "Testing", "Staging"):
        sys.exit(f"DỪNG: môi trường là {health.get('environment')!r}, chỉ nạp vào Development, Testing hoặc Staging.")
    mk = os.environ.get("PETSPA_STAFF1_PASSWORD") or getpass.getpass("Mật khẩu staff1 (không hiện): ")
    api.token = api.lay("POST", "/api/auth/login", dict(tenDangNhap="staff1", matKhau=mk))["accessToken"]

    cat = api.lay("GET", "/api/catalog")
    dv = {x["tenDichVu"]: x for x in cat["dichVu"]}
    cb = {x["tenCombo"]: x for x in cat["combo"]}
    lp = {x["tenPhong"]: x for x in cat["loaiPhong"]}
    sai = []
    for goi, (ten, _, gia) in GIA.items():
        x = (cb if goi == "COMBO" else dv).get(ten)
        web = {g["maSize"]: g["donGia"] for g in x["bangGia"]} if x else {}
        if tuple(web.get(s) for s in ("S", "M", "L", "XL")) != gia:
            sai.append(ten)
    sai += [ten for ten, gia in PHONG.values() if lp.get(ten, {}).get("giaMoiDem") != gia]
    if sai:
        sys.exit("DỪNG: giá trên server khác bảng giá mẫu: " + ", ".join(sai) + ". Chưa tạo đơn nào.")
    id_goi = {g: (cb[t]["maCombo"] if g == "COMBO" else dv[t]["maDichVu"]) for g, (t, _, _) in GIA.items()}
    id_goi["CAT"] = dv["Cắt tỉa tạo kiểu"]["maDichVu"]
    id_phong = {k: lp[t]["maLoaiPhong"] for k, (t, _) in PHONG.items()}

    den = tu + timedelta(days=cuoi)
    lich = api.lay("GET", f"/api/stay-availability?tuNgay={tu}&denNgay={den}")
    ten_ca = {v: k for k, v in CA.items()}
    slot = {(date.fromisoformat(n["ngay"]), ten_ca[c["tenCa"]]): c["maKhungGio"]
            for n in lich for c in n["ca"] if c["tenCa"] in ten_ca and c["maKhungGio"] and c["moNhanKhach"]}
    thieu = [f"{tu + timedelta(days=i)} {CA[c]}" for i in range(cuoi + 1) for c in CA if (tu + timedelta(days=i), c) not in slot]
    if thieu:
        sys.exit(f"DỪNG: {len(thieu)} ca chưa mở nhận khách, ví dụ {', '.join(thieu[:3])}. "
                 f"Chạy prepare-demo tới hết {den}. Chưa tạo đơn nào.")

    thuc, loi = {}, 0
    for d in (x for x in DON if x["nap"]):
        mong = tinh(d)
        ma, r = api.goi("POST", "/api/internal/bookings", lam_payload(d, tu, email, slot, id_goi, id_phong))
        if ma >= 400:
            loi += 1
            thuc[d["ma"]] = dict(loi=f"{r.get('errorCode')}: {r.get('message')}")
            print(f"LỖI   {d['ma']} {thuc[d['ma']]['loi']}")
            continue
        ct = api.lay("GET", f"/api/internal/bookings/{r['data']['maDon']}")
        coc = ct["tienCoc"]
        if coc and coc["thucNhan"] == 0:
            ma2, r2 = api.goi("POST", f"/api/internal/deposits/{coc['maTienCoc']}/receipts",
                              dict(requestId=rid("coc", d["ma"], tu, email, coc["maTienCoc"]), soTien=coc["soTienYeuCau"], phuongThuc="CASH",
                                   giaoDichAt=datetime.now(timezone.utc).isoformat(), ghiChu="Cọc giả cho dữ liệu test"))
            if ma2 >= 400:
                loi += 1
                print(f"LỖI   {d['ma']} thu cọc: {r2.get('errorCode')} {r2.get('message')}")
        so = dict(don=ct["maDon"], tong=ct["tongTamTinh"], coc=coc["soTienYeuCau"] if coc else 0, trang_thai=ct["trangThai"])
        dung = so["tong"] == mong["tong"] == r["data"]["tongTamTinh"] and so["coc"] == mong["coc"]
        loi += not dung
        thuc[d["ma"]] = so
        print(f"{'ĐẠT  ' if dung else 'LỆCH '} {d['ma']} đơn {so['don']:<5} tổng {so['tong']:>11,.0f} / {mong['tong']:>11,}"
              f"   cọc {so['coc']:>9,.0f} / {mong['coc']:>9,}")
    for d, mong, sua in CHAN:
        ma, r = api.goi("POST", "/api/internal/bookings", lam_payload(d, tu, email, slot, id_goi, id_phong, sua))
        co = r.get("errorCode") if ma >= 400 else f"ĐÃ TẠO ĐƠN {r['data']['maDon']}"
        loi += co != mong
        # Nhiều luật chung một mã lỗi, nên ghi cả lời báo để người đọc thấy đúng lý do bị chặn.
        thuc[d["ma"]] = dict(ma_loi=co, loi=" | ".join([r.get("message") or ""] + [e["message"] for e in r.get("errors") or []]))
        print(f"{'ĐẠT  ' if co == mong else 'LỆCH '} {d['ma']} {d['kiem']}: {co} ({thuc[d['ma']]['loi']})")
    print("\nKHỚP HẾT." if not loi else f"\n{loi} CHỖ KHÔNG KHỚP. Nếu mọi đơn Hotel lệch cọc thì là chưa bật cọc.")
    return thuc, loi


# ---------- Xuất bảng ----------

def mo_ta_be(d):
    ra = []
    for p in d["be"]:
        kg = f"{p['kg']:g}".replace(".", ",")
        y = [f"{'mèo' if p['loai'] == 'MEO' else 'chó'} {kg} kg"]
        if p["phong"]:
            y.append("Tiêu Chuẩn" if p["phong"] == "TC" else "VIP")
        if p["cham"]:
            y.append("chăm riêng: " + ", ".join(VIEC[v] for v in p["cham"]))
        for g, n, ca in p["spa"]:
            ten = "Cắt tỉa" if g == "CAT" else "Combo" if g == "COMBO" else GIA[g][0]
            y.append(f"{ten} ({'ngày nhận' if n == 0 else f'ngày nhận +{n}'}, {'sáng' if ca == 'S' else 'chiều'})")
        ra.append(", ".join(y))
    return "; ".join(f"Bé {i}: {x}" for i, x in enumerate(ra, 1)) if len(ra) > 1 else ra[0]


def lich_don(d, tu):
    """(ngày nhận, ngày trả) dạng chữ. Đơn nhập tay để tester chọn ngày."""
    ca = lambda c: "sáng" if c == "S" else "chiều"
    if not d["nap"]:
        return f"tự chọn, {ca(d['nhan'])}", f"+{d['dem']} đêm, {ca(d['tra'])}" if d["dem"] else f"cùng ngày, {ca(d['tra'])}"
    a = tu + timedelta(days=d["ngay"])
    b = a + timedelta(days=d["dem"])
    return f"{a:%d/%m} {ca(d['nhan'])}", f"{b:%d/%m} {ca(d['tra'])}" if d["tra"] else "trong ngày"


NHOM = {"A": "A. Chỉ Spa", "B": "B. Chỉ Hotel", "C": "C. Chăm sóc riêng", "D": "D. Hotel kèm Spa",
        "E": "E. Khách quen, nhiều bé", "V": "V. Tester tự nhập tay"}


def xuat_md(path, tu):
    vnd = lambda n: f"{n:,}".replace(",", ".") if n else "0"
    kq = {d["ma"]: tinh(d) for d in DON}
    o = ["# Bảng đối chiếu tiền", "",
         f"Sinh từ [muse_data.py](muse_data.py), ngày bắt đầu {tu:%d/%m/%Y}. Đừng sửa tay, chạy lại script.", "",
         "Tên khách trong app là `MUSE` cộng mã đơn (nhóm E chung khách `MUSE E`), tên bé là `Bé` cộng mã đơn. "
         "Cột **Chênh** so với đơn mốc, thường chỉ khác một điểm. Chênh sai là biết ngay khoản nào tính sai.", ""]
    for k, ten in NHOM.items():
        o += [f"## {ten}", "", "| Mã | Kiểm gì | Bé | Nhận | Trả | Cách tính | Tổng | Cọc | Chênh |", "|---|---|---|---|---|---|---:|---:|---|"]
        for d in (x for x in DON if x["ma"][0] == k):
            r, (a, b) = kq[d["ma"]], lich_don(d, tu)
            c = r["tong"] - kq[d["so_voi"]]["tong"] if d["so_voi"] else None
            chenh = "" if c is None else f"{'+' if c > 0 else ''}{vnd(c)} so với {d['so_voi']}"
            o.append(f"| {d['ma']} | {d['kiem']} | {mo_ta_be(d)} | {a} | {b} | {r['giai']} | {vnd(r['tong'])} | {vnd(r['coc'])} | {chenh} |")
        ds = [kq[d["ma"]] for d in DON if d["ma"][0] == k]
        o += [f"| | **Cộng nhóm** | | | | | **{vnd(sum(r['tong'] for r in ds))}** | **{vnd(sum(r['coc'] for r in ds))}** | |", ""]
    ds = [kq[d["ma"]] for d in DON if d["nap"]]
    o += [f"**Cộng A đến E (nạp sẵn, {len(ds)} đơn):** tổng {vnd(sum(r['tong'] for r in ds))}, cọc {vnd(sum(r['coc'] for r in ds))}.", "",
          "## N. Đơn phải bị chặn", "",
          "Trên form, tốt nhất là không chọn được ngay từ đầu. Nếu vẫn gửi được thì server phải từ chối và báo dễ hiểu.", "",
          "| Mã | Thử làm | Đơn | Mã lỗi server |", "|---|---|---|---|"]
    o += [f"| {d['ma']} | {d['kiem']} | {mo_ta_be(d)} | `{m}` |" for d, m, _ in CHAN]
    path.write_text("\n".join(o) + "\n", encoding="utf-8")


def xuat_xlsx(path, tu, thuc):
    try:
        from openpyxl import Workbook
        from openpyxl.formatting.rule import CellIsRule, FormulaRule
        from openpyxl.styles import Alignment, Border, Font, PatternFill, Side
        from openpyxl.utils import get_column_letter as L
    except ImportError:
        print("Bỏ qua file Excel vì chưa có openpyxl. Cài: python -m pip install openpyxl")
        return
    mau = lambda c: PatternFill("solid", fgColor=c, bgColor=c)
    dam, thuong, tien = Font(name="Arial", size=10, bold=True), Font(name="Arial", size=10), '#,##0;[Red]-#,##0;"-"'
    ke = Border(bottom=Side(style="thin", color="D9D9D9"))
    wb = Workbook()

    def trang(ws, cot, dong_dau):
        for i, (ten, rong) in enumerate(cot, 1):
            c = ws.cell(dong_dau, i, ten)
            c.font, c.fill = Font(name="Arial", size=10, bold=True, color="FFFFFF"), mau("1F4E4A")
            c.alignment = Alignment(wrap_text=True, vertical="center", horizontal="center")
            ws.column_dimensions[L(i)].width = rong
        ws.row_dimensions[dong_dau].height = 32
        ws.freeze_panes = ws.cell(dong_dau + 1, 3)
        ws.sheet_view.showGridLines = False
        ws.page_setup.orientation, ws.page_setup.fitToWidth, ws.page_setup.fitToHeight = "landscape", 1, 0
        ws.sheet_properties.pageSetUpPr.fitToPage = True

    ws = wb.active
    ws.title = "Đối chiếu tiền"
    ws["A1"] = "Đối chiếu tiền PetSpa"
    ws["A1"].font = Font(name="Arial", size=14, bold=True)
    ws["A2"] = ("Chỉ điền ô vàng. Q và R là số server (script tự điền khi nạp). S là tổng thấy trên màn hình. "
                "Cột T báo KHỚP hoặc LỆCH. Dòng cộng đổi theo bộ lọc. Đơn vị: đồng.")
    ws["A2"].font = Font(name="Arial", size=10, italic=True)
    cot = [("Mã", 6), ("Kiểm gì", 34), ("Bé, phòng, dịch vụ", 46), ("Nhận", 14), ("Trả", 17), ("Số đêm", 7),
           ("Cách tính", 44), ("Tiền phòng", 12), ("Phụ thu trả chiều", 12), ("Chăm riêng", 11), ("Spa", 12),
           ("Tổng đúng", 13), ("Cọc đúng", 12), ("Còn trả sau cọc", 13), ("Đơn mốc", 8), ("Chênh so với mốc", 13),
           ("Tổng server", 13), ("Cọc server", 12), ("Tổng trên màn hình", 13), ("Kết quả", 10), ("Ghi chú", 30)]
    dau, dong = 5, {d["ma"]: 6 + i for i, d in enumerate(DON)}
    cuoi = max(dong.values())
    trang(ws, cot, dau)
    ws.cell(4, 2, "CỘNG các dòng đang hiện")
    for c in "HIJKLMNQRS":
        ws[f"{c}4"] = f"=SUBTOTAL(9,{c}{dau + 1}:{c}{cuoi})"
        ws[f"{c}4"].number_format = tien
    for c in ws[4]:
        c.font, c.fill = dam, mau("E3EFED")
    for d in DON:
        n, r, t = dong[d["ma"]], tinh(d), thuc.get(d["ma"], {})
        a, b = lich_don(d, tu)
        hotel = any(p["phong"] for p in d["be"])
        gt = [d["ma"], d["kiem"], mo_ta_be(d), a, b, d["dem"], r["giai"], r["phong"], r["phu_thu"], r["cham"], r["spa"],
              f"=SUM(H{n}:K{n})", f"=L{n}*30%" if hotel else 0, f"=L{n}-M{n}", d["so_voi"],
              f"=L{n}-L{dong[d['so_voi']]}" if d["so_voi"] else None, t.get("tong"), t.get("coc"), None,
              f'=IF(COUNT(Q{n}:S{n})=0,"",IF(OR(AND(Q{n}<>"",Q{n}<>L{n}),AND(R{n}<>"",R{n}<>M{n}),AND(S{n}<>"",S{n}<>L{n})),"LỆCH","KHỚP"))',
              t.get("loi") or (f"Đơn {t['don']}" if "don" in t else None)]
        for i, v in enumerate(gt, 1):
            c = ws.cell(n, i, v)
            c.font, c.border = dam if i in (1, 12, 20) else thuong, ke
            c.alignment = Alignment(wrap_text=i in (2, 3, 7, 21), vertical="top", horizontal="center" if i in (6, 15, 20) else None)
            if 8 <= i <= 14 or 16 <= i <= 19:
                c.number_format = '+#,##0;[Red]-#,##0;"-"' if i == 16 else tien
            if i in (17, 18, 19):
                c.fill = mau("FFFBE0")
    ws.auto_filter.ref = f"A{dau}:{L(len(cot))}{cuoi}"
    vung = f"T{dau + 1}:T{cuoi}"
    ws.conditional_formatting.add(vung, CellIsRule(operator="equal", formula=['"KHỚP"'], fill=mau("C6EFCE")))
    ws.conditional_formatting.add(vung, CellIsRule(operator="equal", formula=['"LỆCH"'], fill=mau("FFC7CE")))

    ws = wb.create_sheet("Phải bị chặn")
    ws["A1"] = "Đơn phải bị chặn"
    ws["A1"].font = Font(name="Arial", size=14, bold=True)
    trang(ws, [("Mã", 6), ("Thử làm", 44), ("Bé, phòng, dịch vụ", 60), ("Mã lỗi đúng", 22), ("Server trả", 22),
               ("Lời báo của server", 60), ("Kết quả", 10)], 3)
    for n, (d, mong, _) in enumerate(CHAN, 4):
        t = thuc.get(d["ma"], {})
        for i, v in enumerate([d["ma"], d["kiem"], mo_ta_be(d), mong, t.get("ma_loi"), t.get("loi"),
                               f'=IF(E{n}="","",IF(E{n}=D{n},"KHỚP","LỆCH"))'], 1):
            c = ws.cell(n, i, v)
            c.font, c.border, c.alignment = dam if i in (1, 7) else thuong, ke, Alignment(wrap_text=True, vertical="top")
            if i in (5, 6):
                c.fill = mau("FFFBE0")
    ws.conditional_formatting.add(f"G4:G{3 + len(CHAN)}", FormulaRule(formula=['G4="LỆCH"'], fill=mau("FFC7CE")))
    ws.conditional_formatting.add(f"G4:G{3 + len(CHAN)}", FormulaRule(formula=['G4="KHỚP"'], fill=mau("C6EFCE")))

    ws = wb.create_sheet("Bảng giá mẫu")
    trang(ws, [("Dịch vụ", 32), ("Phút", 8), ("S dưới 5 kg", 14), ("M 5 đến dưới 15", 16), ("L 15 đến dưới 25", 16), ("XL từ 25 kg", 14)], 1)
    for ten, phut, gia in GIA.values():
        ws.append([ten, phut, *gia])
    ws.append([])
    for ten, gia in PHONG.values():
        ws.append([ten + ", một đêm", None, gia])
    ws.append(["Chăm sóc riêng, một đêm mỗi bé", None, CHAM_RIENG])
    ws.append([])
    ws.append(["Nguồn: giá seed của dự án và quyết định D20, api-contract. Cọc 30% toàn đơn có Hotel."])
    for hang in ws.iter_rows(min_row=2):
        for c in hang:
            c.font = thuong
            if c.column > 2:
                c.number_format = tien
    wb.save(path)


def main():
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--tu", type=date.fromisoformat, default=date.today() + timedelta(days=1), help="ngày đầu, mặc định ngày mai")
    p.add_argument("--ra", type=Path, default=Path(__file__).parent, help="thư mục xuất bảng")
    p.add_argument("--url")
    p.add_argument("--email", help="hộp thư test nhận email của mọi đơn")
    p.add_argument("--apply", action="store_true", help="ghi thật vào server ở --url")
    a = p.parse_args()
    if a.apply and not (a.url and a.email):
        p.error("--apply cần cả --url và --email")
    tu_kiem()
    # N04 cần 8 ngày sau ngày đầu
    cuoi = max(xep_lich(), 8)
    n = sum(d["nap"] for d in DON)
    print(f"{n} đơn nạp sẵn, {len(DON) - n} đơn nhập tay, {len(CHAN)} đơn phải bị chặn. "
          f"Cần ca mở từ {a.tu} đến hết {a.tu + timedelta(days=cuoi)}.")
    thuc, loi = nap(a.url, a.email, a.tu, cuoi) if a.apply else ({}, 0)
    xuat_md(a.ra / "bang-doi-chieu.md", a.tu)
    xuat_xlsx(a.ra / "bang-doi-chieu.xlsx", a.tu, thuc)
    print(f"Bảng ở {a.ra}")
    return 1 if loi else 0


if __name__ == "__main__":
    sys.exit(main())
