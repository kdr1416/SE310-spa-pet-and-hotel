import { describe, expect, it } from "vitest";
import {
  bookedText, clockAt, dayStripLabel, dayText, defaultStaffWeek, isDayOpen,
  isShiftEnded, isUncovered, listUncovered, nextShift, pendingQueue, readSlots,
  rejectedList, shiftShort, shiftText, staffCell, windowLines, windowState, withLeftoverShifts,
} from "@/utils/workSchedule";

const clock = clockAt(new Date("2026-12-28T03:00:00Z"));
const today = "2026-12-28";
const ngay = "2027-01-04";
const morning = { maCa: 1, tenCa: "Ca Sáng", gioBatDau: "08:00:00", gioKetThuc: "12:00:00" };
const afternoon = { maCa: 2, tenCa: "Ca Chiều", gioBatDau: "13:00:00", gioKetThuc: "17:00:00" };
const middle = { maCa: 3, tenCa: "Ca Trưa", gioBatDau: "11:00:00", gioKetThuc: "14:00:00" };
const shifts = [morning, afternoon, middle];
const inactive = { maCa: 9, tenCa: "Ca đã ngừng", inactive: true };
const unknown = { maCa: 9, tenCa: "Ca chưa rõ" };
const open = {
  tuNgay: "2026-12-27", denNgay: "2027-01-10",
  moAt: "2026-12-26T01:00:00Z", dongAt: "2027-01-01T13:00:00Z",
};
const first = { ...open, tuNgay: ngay };
const second = { ...open, tuNgay: "2027-01-11", denNgay: "2027-01-17" };
const future = { ...second, moAt: "2027-01-04T01:00:00Z", dongAt: "2027-01-08T13:00:00Z" };
const closed = { ...open, dongAt: "2026-12-27T13:00:00Z" };
const pending = { maDangKy: 10, ngay, maCa: 1, trangThai: "PENDING" };
const approved = { ...pending, trangThai: "APPROVED" };
const rejected = { ...pending, trangThai: "REJECTED" };
const base = { ngay, shift: morning, shifts, mine: [], windows: [open], holidays: new Set(), canCare: false, clock };
const holidays = new Set([ngay]);

describe("Giờ Việt Nam và đợt đăng ký", () => {
  it("đổi ngày lúc nửa đêm Việt Nam", () => {
    expect(clock).toEqual({ today, time: "10:00:00", ms: Date.parse("2026-12-28T03:00:00Z") });
    expect(clockAt(new Date("2026-12-27T17:00:00Z"))).toMatchObject({ today, time: "00:00:00" });
  });

  it("AC5 xét mọi đợt đang mở và tính cả hai đầu mút", () => {
    expect(windowState(future, clock.ms)).toBe("UPCOMING");
    expect(isDayOpen(second.tuNgay, [future], clock.ms)).toBe(false);
    expect(isDayOpen(first.denNgay, [first, second], clock.ms)).toBe(true);
    expect(isDayOpen(second.tuNgay, [first, second], clock.ms)).toBe(true);
    expect(windowState(open, Date.parse(open.moAt))).toBe("OPEN");
    expect(windowState(open, Date.parse(open.dongAt))).toBe("OPEN");
    expect(windowState(open, Date.parse(open.dongAt) + 1)).toBe("CLOSED");
  });

  it("báo đợt đang mở trước, bỏ đợt đã đóng", () => {
    expect(windowLines([future, closed, first], clock.ms)).toEqual([
      "Đăng ký ca 04/01–10/01 đến 20:00 thứ Sáu 01/01",
      "Đợt 11/01–17/01 mở lúc 08:00 thứ Hai 04/01",
    ]);
    expect(windowLines([closed], clock.ms)).toEqual(["Hiện chưa mở đăng ký ca"]);
    expect(dayText("2027-01-03")).toBe("Chủ nhật 03/01");
    expect(shiftText(morning)).toBe("ca sáng");
    expect(shiftShort(morning)).toBe("Sáng");
  });
});

describe("Ô lịch nhân viên", () => {
  it.each([
    [{ mine: [{ ...approved, soPetDuocGan: 2 }] }, "APPROVED", "Đã chốt", "2 bé"],
    [{ mine: [{ ...approved, soPetDuocGan: 0 }] }, "APPROVED", "Đã chốt", ""],
    [{ mine: [pending], windows: [closed] }, "PENDING", "Chờ duyệt", "Bấm để rút"],
    [{ mine: [rejected] }, "REJECTED", "Bị từ chối", ""],
    [{ ngay: "2026-12-27" }, "PAST", "Đã kết thúc", ""],
    [{ holidays }, "HOLIDAY", "Nghỉ", ""],
    [{ holidays, canCare: true, windows: [] }, "CLOSED", "Không mở", ""],
    [{ shift: inactive }, "CLOSED", "Không mở", ""],
    [{ shift: unknown }, "CLOSED", "Chưa rõ", ""],
    [{ shift: inactive, mine: [{ ...pending, maCa: 9 }] }, "PENDING", "Chờ duyệt", "Bấm để rút"],
    [{ shift: middle, mine: [pending] }, "OVERLAP", "Trùng giờ", ""],
    [{ shift: afternoon, mine: [pending] }, "REGISTER", "+ Đăng ký", ""],
    [{ shift: middle, mine: [rejected] }, "REGISTER", "+ Đăng ký", ""],
    [{ holidays, canCare: true }, "DUTY", "+ Đăng ký trực", ""],
  ])("AC7 dòng %# %j", (options, kind, label, note) => {
    const cell = staffCell({ ...base, ...options });
    expect(cell).toMatchObject({ kind, label, note });
    if (["APPROVED", "PENDING", "REJECTED"].includes(kind)) expect(cell.reg).toBe(options.mine[0]);
    else expect(cell.reg).toBeNull();
  });

  it("ca nối tiếp không trùng, ca đã chốt giao giờ thì trùng", () => {
    const input = { ...base, mine: [approved] };
    expect(staffCell({ ...input, shift: middle }).kind).toBe("OVERLAP");
    expect(staffCell({ ...input, shift: { ...middle, gioBatDau: "12:00:00" } }).kind).toBe("REGISTER");
  });

  it.each([
    [today, "11:59:59", "REGISTER"],
    [today, "12:00:00", "PAST"],
    ["2026-12-29", "15:00:00", "REGISTER"],
  ])("xét cả ngày %s và giờ %s", (date, time, kind) => {
    const at = clockAt(new Date(today + "T" + time + "+07:00"));
    expect(staffCell({ ...base, ngay: date, clock: at }).kind).toBe(kind);
  });

  it("AC19 giữ mỗi ca thiếu đúng một lần và phân biệt lỗi tải giờ ca", () => {
    const regs = [pending, { maCa: 9 }, { maCa: 9 }];
    expect(withLeftoverShifts(shifts, regs)).toEqual([...shifts, inactive]);
    expect(withLeftoverShifts(null, regs.slice(1))).toEqual([unknown]);
    expect(isShiftEnded(today, inactive, clock)).toBe(false);
    expect(isShiftEnded("2026-12-27", inactive, clock)).toBe(true);
  });
});

describe("Tuần mở đầu và ca tiếp theo", () => {
  const days = ["04", "05", "06", "07", "08", "09", "10"].map(d => "2027-01-" + d);
  const both = { ...base, windows: [first, second] };
  it("chỉ tìm trong 90 ngày, bỏ tuần đã đăng ký kín", () => {
    expect(defaultStaffWeek({ ...base, windows: [first] })).toBe(ngay);
    const mine = days.flatMap(date => shifts.map(s => ({ ...pending, ngay: date, maCa: s.maCa })));
    expect(defaultStaffWeek({ ...both, mine })).toBe("2027-01-11");
    expect(defaultStaffWeek({ ...base, windows: [] })).toBe(today);
    const late = { ...open, tuNgay: "2027-04-05", denNgay: "2027-04-11" };
    expect(defaultStaffWeek({ ...base, windows: [late] })).toBe(today);
  });
  it("AC18 bỏ tuần nghỉ trừ khi có quyền trực", () => {
    const input = { ...both, holidays: new Set(days) };
    expect(defaultStaffWeek(input)).toBe("2027-01-11");
    expect(defaultStaffWeek({ ...input, canCare: true })).toBe(ngay);
  });
  it("tính ca đang làm, bỏ ca chờ và ca đã kết thúc", () => {
    const current = { ...approved, ngay: today };
    const later = { ...current, maCa: 2, maDangKy: 12 };
    const mine = [later, { ...pending, ngay: today, maCa: 3 }, current];
    expect(nextShift(mine, shifts, clock)).toEqual({ reg: current, shift: morning });
    expect(nextShift(mine, shifts, { ...clock, time: "12:00:00" })).toEqual({ reg: later, shift: afternoon });
    expect(nextShift([pending], shifts, clock)).toBeNull();
  });
});

describe("Khách đã đặt và hàng chờ", () => {
  const slot = { ngay, maCa: 1, moNhanKhach: true, slotDaDat: 3, phutDaGiu: 0 };
  const input = { slot, shift: morning, regs: [pending], clock };
  it("AC8 chỉ tính người được duyệt cùng ca và ngày, xếp ngày gần trước", () => {
    expect(isUncovered(input)).toBe(true);
    expect(isUncovered({ ...input, regs: [approved] })).toBe(false);
    const regs = [pending, { ...approved, maCa: 2 }, { ...approved, ngay: today }];
    expect(listUncovered({ slots: [slot, { ...slot, ngay: today, maCa: 2 }], shifts, regs, clock })).toEqual([
      { ngay: today, maCa: 2, slotDaDat: 3, pending: 0 },
      { ngay, maCa: 1, slotDaDat: 3, pending: 1 },
    ]);
    expect(bookedText(slot)).toBe("3 bé đã đặt");
    const held = { ...slot, slotDaDat: 0, phutDaGiu: 60 };
    expect(isUncovered({ ...input, slot: held })).toBe(true);
    expect(bookedText(held)).toBe("đã có khách đặt");
  });
  it.each([{ moNhanKhach: false }, { slotDaDat: 0 }, { ngay: "2026-12-27" }])(
    "AC8 không báo thiếu khi %j", change => {
      expect(isUncovered({ ...input, slot: { ...slot, ...change } })).toBe(false);
    },
  );
  it("AC9 phân biệt không có khách và không đọc được dữ liệu", () => {
    expect(readSlots({ data: [] })).toEqual([]);
    expect(readSlots({ data: [slot] })).toEqual([slot]);
    expect(readSlots({ success: false, data: [] })).toBeNull();
    expect(readSlots({ data: {} })).toBeNull();
    expect(readSlots({ data: [{ ...slot, slotDaDat: "3" }] })).toBeNull();
    expect(readSlots({ data: [{ ...slot, phutDaGiu: 1.5 }] })).toBeNull();
    const off = { moNhanKhach: false };
    expect(readSlots({ data: [off] })).toEqual([off]);
  });
  it("AC3 AC19 giữ ca ba tuần sau, xếp ca không giờ cuối ngày", () => {
    const late = { ...pending, ngay: "2027-01-18" };
    const stopped = { ...pending, maCa: 9 };
    const pm = { ...pending, maCa: 2 };
    const earlier = { ...pending, maDangKy: 2 };
    const past = { ...pending, ngay: "2026-12-27" };
    const regs = [late, stopped, pm, past, rejected, pending, earlier];
    expect(pendingQueue(regs, shifts, clock)).toEqual([earlier, pending, pm, stopped, late]);
    expect(rejectedList(regs, shifts, clock)).toEqual([rejected]);
  });
  it.each([
    [true, true, 2, 3, "Nghỉ"], [false, true, 2, 3, "Thiếu"],
    [false, false, 2, 3, "2 chờ"], [false, false, 0, 3, "3 người"],
    [false, false, 0, 0, "Trống"],
  ])("nhãn dải ngày %#", (holiday, uncovered, pending, approved, label) => {
    expect(dayStripLabel({ holiday, uncovered, pending, approved })).toBe(label);
  });
});
