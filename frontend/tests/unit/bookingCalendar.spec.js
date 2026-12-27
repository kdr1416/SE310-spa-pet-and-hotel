import { expect, it } from "vitest";
import * as cal from "@/utils/bookingCalendar";

const shifts = [
  { tenCa: "Ca sáng", gioBatDau: "08:00:00", gioKetThuc: "12:00:00" },
  { tenCa: "Ca chiều", gioBatDau: "13:00:00", gioKetThuc: "17:00:00" },
];
const order = (maDon, more = {}) => ({
  maDon,
  trackingCode: `CODE${maDon}`,
  trangThai: "CONFIRMED",
  date: "2026-12-27",
  thoiGianBatDau: "2026-12-27T01:00:00Z", // 08:00 giờ Việt Nam
  khachHang: { tenKhachHang: "Trần Lan", soDienThoai: "0901234567" },
  thuCung: [],
  ...more,
});
const pets = (...states) => ({
  trangThai: "IN_PROGRESS",
  thuCung: states.map((trangThai, i) => ({ maChiTietDon: i + 1, trangThai })),
});

it("xuất đúng thứ tự trạng thái và bộ lọc lịch", () => {
  expect(cal.BOOKING_STATES).toEqual(["PENDING", "CONFIRMED", "IN_PROGRESS", "COMPLETED", "CANCELLED"]);
  expect(cal.CALENDAR_FILTERS).toEqual(["ALL", "PENDING", "CONFIRMED", "IN_PROGRESS", "READY", "COMPLETED", "CANCELLED"]);
  expect(cal.weekDates("2026-12-27")).toEqual([
    "2026-12-27", "2026-12-28", "2026-12-29", "2026-12-30", "2026-12-31", "2027-01-01", "2027-01-02",
  ]);
});

it.each([ // AC18
  [["READY", "IN_PROGRESS"], "IN_PROGRESS"],
  [["READY", "READY"], "READY"],
  [["DONE", "READY"], "READY"],
  [["DONE", "DONE"], "IN_PROGRESS"],
  [["READY", "CANCELLED"], "READY"],
  [["CANCELLED"], "IN_PROGRESS"],
])("các bé %j thì đơn là %s", (states, expected) => {
  expect(cal.displayState(order(1, pets(...states)))).toBe(expected);
});

it("đơn không phải IN_PROGRESS giữ nguyên trạng thái", () => {
  expect(cal.displayState(order(1, { trangThai: "CONFIRMED", thuCung: [{ trangThai: "READY" }] }))).toBe("CONFIRMED");
  expect(cal.matchesFilter(order(1, pets("READY")), "READY")).toBe(true);
  expect(cal.matchesFilter(order(1, pets("READY")), "IN_PROGRESS")).toBe(false);
  expect(cal.matchesFilter(order(1, pets("READY")), "ALL")).toBe(true);
});

it("AC18 mỗi đơn chỉ đếm ở một nút", () => {
  const counts = cal.countStates([order(1, pets("READY")), order(2, pets("IN_PROGRESS"))], []);
  expect(counts).toMatchObject({ ALL: 2, READY: 1, IN_PROGRESS: 1, CONFIRMED: 0 });
});

it("AC3 trạng thái tải lỗi là chưa biết, không phải 0", () => {
  expect(cal.countStates([order(1)], ["IN_PROGRESS"])).toMatchObject({
    ALL: null, IN_PROGRESS: null, READY: null, CONFIRMED: 1,
  });
  expect(cal.isMissing("READY", ["IN_PROGRESS"])).toBe(true);
  expect(cal.isMissing("ALL", ["IN_PROGRESS"])).toBe(true);
  expect(cal.isMissing("CONFIRMED", ["IN_PROGRESS"])).toBe(false);
});

it("đơn đổi trạng thái giữa hai lần đọc chỉ hiện một lần", () => {
  const rows = cal.uniqueBookings([order(1, { trangThai: "IN_PROGRESS" }), order(1)]);
  expect(rows.map(row => row.trangThai)).toEqual(["IN_PROGRESS"]);
});

it("AC4 đơn lệch giờ vẫn hiện, ca trống vẫn có cột", () => {
  const groups = cal.groupByShift(
    [order(2, { trangThai: "CANCELLED" }), order(3), order(4, { thoiGianBatDau: "2026-12-27T01:30:00Z" })],
    shifts,
  );
  expect(groups.map(g => [g.tenCa, g.bookings.map(b => b.maDon)])).toEqual([
    ["Ca sáng", [3, 2]],
    ["Bắt đầu 08:30", [4]],
    ["Ca chiều", []],
  ]);
  expect(groups[1].gioKetThuc).toBeNull();
  expect(cal.groupByShift([order(3)], []).map(g => g.tenCa)).toEqual(["Bắt đầu 08:00"]);
});

it("AC9 tìm không dấu theo khách, bé, số điện thoại và mã", () => {
  const row = order(12, { thuCung: [{ tenThuCung: "Bông" }] });
  for (const text of ["tran", "bong", "0901", "code12", "12", ""]) {
    expect(cal.matchesSearch(row, text)).toBe(true);
  }
  expect(cal.matchesSearch(row, "minh")).toBe(false);
});

it("hàng chờ: gần giờ hẹn trước, đơn quá giờ nằm cuối", () => {
  const now = new Date("2026-12-27T05:00:00Z");
  const rows = [
    order(1),
    order(2, { thoiGianBatDau: "2026-12-29T01:00:00Z" }),
    order(3, { thoiGianBatDau: "2026-12-27T06:00:00Z" }),
  ];
  expect(cal.queueOrder(rows, now).map(row => row.maDon)).toEqual([3, 2, 1]);
  expect(cal.isPast(rows[0], now)).toBe(true);
  expect(cal.isPast(rows[2], now)).toBe(false);
});

it("nhận diện đơn đang chờ đủ cọc", () => {
  expect(cal.needsDeposit(order(1, { tienCoc: { trangThaiYeuCau: "CHO_THU" } }))).toBe(true);
  expect(cal.needsDeposit(order(1, { tienCoc: { trangThaiYeuCau: "DA_DAP_UNG" } }))).toBe(false);
  expect(cal.needsDeposit(order(1, { tienCoc: null }))).toBe(false);
});

it("size và loài không đoán", () => {
  expect(cal.petFacts({ loaiPet: "CHO", sizeDuKien: "M" })).toBe("chó, size M dự kiến");
  expect(cal.petFacts({ loaiPet: "MEO", sizeChot: "S" })).toBe("mèo, size S");
  expect(cal.petFacts({})).toBe("chưa rõ size");
  // AC19: vừa tiếp nhận, size dự kiến cũ còn sót lại
  expect(cal.petFacts({ loaiPet: "CHO", sizeDuKien: "M", sizeChot: "L", sizeThucTe: "L" })).toBe("chó, size L");
});

it("AC16 dị ứng", () => {
  expect(cal.allergyLines({ ghiChuDiUng: "sữa", ghiChuDiUngTheoDon: "thịt gà" }, "ready")).toEqual(["Hồ sơ: sữa", "Đơn này: thịt gà"]);
  expect(cal.allergyLines({ ghiChuDiUng: "Sữa", ghiChuDiUngTheoDon: " sữa " }, "ready")).toEqual(["Sữa"]);
  expect(cal.allergyLines({ ghiChuDiUng: "sữa" }, "loading")).toEqual(["sữa"]);
  expect(cal.allergyLines({ ghiChuDiUngTheoDon: "thịt gà" }, "ready")).toEqual(["thịt gà"]);
  expect(cal.allergyLines({}, "ready")).toEqual(["Chưa ghi nhận"]);
  expect(cal.allergyLines({}, "loading")).toEqual(["Đang tải dị ứng"]);
  expect(cal.allergyLines({}, "error")).toEqual(["Chưa tải được dị ứng"]);
});

it("AC19 giữ thông tin bé khi lệnh trả thiếu trường, nhận null khi API nói rõ", () => {
  const old = [{ maChiTietDon: 1, loaiPet: "CHO", sizeDuKien: "M", ghiChuDiUng: "sữa" }];
  expect(cal.keepPetInfo(old, [{ maChiTietDon: 1, trangThai: "WAITING", sizeDuKien: null }])[0])
    .toMatchObject({ trangThai: "WAITING", loaiPet: "CHO", ghiChuDiUng: "sữa", sizeDuKien: null });
});

it("tên ngày", () => {
  expect(cal.dayText("2026-12-29")).toBe("Thứ ba 29/12");
  expect(cal.dayText("2026-12-27")).toBe("Chủ nhật 27/12");
});

it("vạch đêm và số ngày trễ", () => {
  const stay = { ngayNhan: "2026-12-25", ngayTra: "2026-12-30" };
  expect(cal.stayProgress(stay, "2026-12-27")).toEqual({ total: 5, stayed: 2, lateDays: 0 });
  expect(cal.stayProgress(stay, "2027-01-01")).toEqual({ total: 5, stayed: 5, lateDays: 2 });
  expect(cal.stayProgress(stay, "2026-12-24")).toEqual({ total: 5, stayed: 0, lateDays: 0 });
});
