import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { planIssues, returnIssue, roomStay, slotIssue, suggestSlots } from "@/utils/stayPlan";

const shift = (maCa, gioBatDau, gioKetThuc, extra = {}) => ({
  maCa, tenCa: `Ca ${maCa}`, gioBatDau, gioKetThuc, maKhungGio: maCa, moNhanKhach: true, slotConLai: 3, phutConLai: 300, ...extra,
});
const makeDay = (ngay, { closed = false, shifts = {}, rooms = 2 } = {}) => ({
  ngay,
  ngayNghi: closed,
  ca: [
    shift(1, "08:00:00", "12:00:00", closed ? { moNhanKhach: false } : shifts[1]),
    shift(2, "13:00:00", "17:00:00", closed ? { moNhanKhach: false } : shifts[2]),
    shift(3, "17:00:00", "20:00:00", closed ? { moNhanKhach: false } : shifts[3]),
  ],
  phong: [{ maLoaiPhong: 5, ngay, suatConLai: rooms }],
});
const calendar = (overrides = {}) => {
  const days = Array.from({ length: 14 }, (_, i) => `2035-01-${String(i + 1).padStart(2, "0")}`);
  const map = new Map(days.map((ngay) => [ngay, makeDay(ngay, overrides[ngay])]));
  return (ngay) => map.get(ngay);
};
const at = (day, maCa) => ({ ngay: `2035-01-${String(day).padStart(2, "0")}`, maCa });
const stay = { from: at(2, 2), to: at(9, 2) };
const session = (slot, extra = {}) => ({ petKey: 1, itemKey: "d8", combo: false, minutes: 60, slot, ...extra });

beforeEach(() => {
  vi.useFakeTimers();
  vi.setSystemTime(new Date("2035-01-01T01:00:00Z"));
});
afterEach(() => vi.useRealTimers());

describe("returnIssue", () => {
  it("accepts a same-day return in the same shift and rejects an earlier shift", () => {
    expect(returnIssue(at(2, 2), at(2, 2), calendar())).toBe("");
    expect(returnIssue(at(2, 2), at(2, 1), calendar())).toContain("trước ca nhận");
  });
  it("rejects a return day before the intake day", () => {
    expect(returnIssue(at(4, 1), at(3, 3), calendar())).toContain("trước ngày nhận");
  });
  it("asks for whatever is missing", () => {
    expect(returnIssue(at(2, 2), null, calendar())).toBe("Chọn ngày trả.");
    expect(returnIssue(at(2, 2), { ngay: "2035-01-03", maCa: null }, calendar())).toBe("Chọn ca trả.");
  });
  it("allows a holiday inside the stay but not as return day", () => {
    const dayFor = calendar({ "2035-01-04": { closed: true } });
    expect(returnIssue(at(2, 2), at(5, 1), dayFor)).toBe("");
    expect(returnIssue(at(2, 2), at(4, 1), dayFor)).toContain("nghỉ");
  });
  it("rejects a closed return shift", () => {
    const dayFor = calendar({ "2035-01-04": { shifts: { 1: { moNhanKhach: false } } } });
    expect(returnIssue(at(2, 2), at(4, 1), dayFor)).toContain("Ca 1");
  });
});

describe("roomStay", () => {
  const dayFor = calendar({ "2035-01-03": { rooms: 1 }, "2035-01-05": { rooms: 0 } });
  it("uses the lowest night and ignores the return day", () => {
    expect(roomStay(5, "2035-01-02", "2035-01-05", dayFor)).toEqual({ left: 1, short: [] });
  });
  it("lists every night that cannot hold the demand", () => {
    expect(roomStay(5, "2035-01-02", "2035-01-06", dayFor, 2)).toEqual({ left: 0, short: ["2035-01-03", "2035-01-05"] });
  });
  it("counts a same-day stay as that day", () => {
    expect(roomStay(5, "2035-01-05", "2035-01-05", dayFor)).toEqual({ left: 0, short: ["2035-01-05"] });
  });
  it("knows nothing when a day is not loaded", () => {
    expect(roomStay(5, "2035-02-05", "2035-02-06", dayFor)).toEqual({ left: null, short: [] });
  });
});

describe("slotIssue", () => {
  it("keeps sessions between the intake and return shifts", () => {
    expect(slotIssue(session(at(2, 1)), [], stay, calendar())).toBe("ngoài kỳ ở");
    expect(slotIssue(session(at(2, 2)), [], stay, calendar())).toBe("");
    expect(slotIssue(session(at(9, 2)), [], stay, calendar())).toBe("");
    expect(slotIssue(session(at(9, 3)), [], stay, calendar())).toBe("ngoài kỳ ở");
    expect(slotIssue(session(at(10, 1)), [], stay, calendar())).toBe("ngoài kỳ ở");
  });
  it("names holidays and closed shifts", () => {
    const dayFor = calendar({ "2035-01-03": { closed: true }, "2035-01-04": { shifts: { 1: { moNhanKhach: false } } } });
    expect(slotIssue(session(at(3, 1)), [], stay, dayFor)).toBe("tiệm nghỉ");
    expect(slotIssue(session(at(4, 1)), [], stay, dayFor)).toBe("ca đóng");
  });
  it("counts pets and minutes already placed in the same slot", () => {
    const dayFor = calendar({ "2035-01-03": { shifts: { 1: { slotConLai: 1 }, 2: { phutConLai: 100 } } } });
    const others = [session(at(3, 1)), session(at(3, 2))];
    expect(slotIssue(session(at(3, 1), { petKey: 2 }), others, stay, dayFor)).toBe("hết chỗ");
    expect(slotIssue(session(at(3, 1), { itemKey: "d9" }), others, stay, dayFor)).toBe("");
    expect(slotIssue(session(at(3, 2), { itemKey: "d9" }), others, stay, dayFor)).toBe("không đủ phút");
  });
  it("keeps a combo and a single service of one pet on different days", () => {
    const others = [session(at(3, 1))];
    const combo = { itemKey: "c4", combo: true };
    expect(slotIssue(session(at(3, 3), combo), others, stay, calendar())).toContain("combo");
    expect(slotIssue(session(at(3, 3), { ...combo, petKey: 2 }), others, stay, calendar())).toBe("");
    expect(slotIssue(session(at(4, 1), combo), others, stay, calendar())).toBe("");
  });
});

describe("suggestSlots", () => {
  const plan = (options, dayFor = calendar(), others = []) =>
    suggestSlots({ session: session(null), count: 3, gap: 2, others, stay, dayFor, ...options });

  it("repeats the intake shift at the chosen gap", () => {
    expect(plan()).toEqual([at(2, 2), at(4, 2), at(6, 2)]);
  });
  it("takes the next free shift when the usual one is full", () => {
    expect(plan({}, calendar({ "2035-01-04": { shifts: { 2: { slotConLai: 0 } } } }))).toEqual([at(2, 2), at(4, 3), at(6, 2)]);
  });
  it("moves past a holiday and returns to the usual shift", () => {
    expect(plan({}, calendar({ "2035-01-04": { closed: true } }))).toEqual([at(2, 2), at(5, 2), at(7, 2)]);
  });
  it("follows a first session chosen by the customer", () => {
    expect(plan({ kept: [at(3, 1)] })).toEqual([at(3, 1), at(5, 1), at(7, 1)]);
  });
  it("adds sessions after the kept ones without moving them", () => {
    expect(plan({ kept: [at(2, 2), at(3, 1)] })).toEqual([at(2, 2), at(3, 1), at(5, 2)]);
  });
  it("leaves unplaced sessions visible as null", () => {
    expect(plan({ count: 3, gap: 7 })).toEqual([at(2, 2), at(9, 2), null]);
  });
  it("never leaves more than 7 days between sessions", () => {
    const closed = Object.fromEntries([9, 10].map((d) => [at(d, 1).ngay, { closed: true }]));
    expect(plan({ count: 2, gap: 7, stay: { from: at(2, 2), to: at(12, 2) } }, calendar(closed))).toEqual([at(2, 2), null]);
  });
  it("avoids the days taken by the pet's combo", () => {
    const others = [session(at(4, 1), { itemKey: "c4", combo: true })];
    expect(plan({ count: 2 }, calendar(), others)).toEqual([at(2, 2), at(5, 2)]);
  });
});

describe("planIssues", () => {
  it("accepts a valid plan", () => {
    expect(planIssues([session(at(2, 2)), session(at(4, 2)), session(at(4, 2), { petKey: 2 })], stay, calendar())).toEqual([]);
  });
  it("names exactly the session that no longer fits", () => {
    const sessions = [session(at(2, 2)), session(at(4, 2)), session(at(6, 2))];
    const issues = planIssues(sessions, { from: at(2, 2), to: at(5, 1) }, calendar());
    expect(issues).toEqual([{ petKey: 1, itemKey: "d8", index: 2, message: "ngoài kỳ ở" }]);
  });
  it("reports a session without a slot", () => {
    expect(planIssues([session(at(2, 2)), session(null)], stay, calendar())).toEqual([
      { petKey: 1, itemKey: "d8", index: 1, message: "chưa có ca" },
    ]);
  });
  it("only blames the session that overflows a slot", () => {
    const dayFor = calendar({ "2035-01-03": { shifts: { 1: { slotConLai: 1 } } } });
    expect(planIssues([session(at(3, 1)), session(at(3, 1), { petKey: 2 })], stay, dayFor)).toEqual([
      { petKey: 2, itemKey: "d8", index: 0, message: "hết chỗ" },
    ]);
  });
  it("keeps repeats of one service 1 to 7 days apart", () => {
    const long = { from: at(1, 1), to: at(14, 1) };
    expect(planIssues([session(at(2, 1)), session(at(2, 3))], long, calendar())[0]).toMatchObject({ index: 1, message: expect.stringContaining("1–7 ngày") });
    expect(planIssues([session(at(2, 1)), session(at(10, 1))], long, calendar())[0]).toMatchObject({ index: 1, message: expect.stringContaining("1–7 ngày") });
    expect(planIssues([session(at(2, 1)), session(at(9, 1))], long, calendar())).toEqual([]);
  });
});
