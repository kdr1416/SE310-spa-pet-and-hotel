import { describe, expect, it } from "vitest";
import { isBookable, shiftName } from "@/composables/useBookingSlots";
import { shortDay } from "@/utils/dates";

describe("useBookingSlots", () => {
  it("isBookable respects end time", () => {
    const exactEnd = new Date("2035-01-01T05:00:00Z"); // 12:00:00 Asia/Ho_Chi_Minh
    const shift = {
      maCa: 1,
      maKhungGio: 701,
      tenCa: "Sáng",
      gioBatDau: "08:00:00",
      gioKetThuc: "12:00:00",
      moNhanKhach: true,
    };

    expect(isBookable(shift, "2035-01-01", exactEnd)).toBe(false);
    expect(isBookable(shift, "2035-01-01", new Date("2035-01-01T04:59:59Z"))).toBe(true);
    expect(isBookable(shift, "2035-01-02", exactEnd)).toBe(true);
    expect(isBookable({ ...shift, moNhanKhach: false }, "2035-01-02", exactEnd)).toBe(false);
  });

  it("names a shift once, with or without \"Ca\" in the data", () => {
    expect(shiftName({ tenCa: "Sáng" })).toBe("Ca Sáng");
    expect(shiftName({ tenCa: "Ca Chiều" })).toBe("Ca Chiều");
    expect(shiftName(undefined)).toBe("Ca");
  });

  it("writes a day as weekday and date", () => {
    expect(shortDay("2035-01-03")).toBe("T4 03/01");
    expect(shortDay("2035-01-07")).toBe("CN 07/01");
  });});
