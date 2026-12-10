import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

const api = vi.hoisted(() => ({ getBookingOptions: vi.fn() }));
vi.mock("@/services/api/catalogService", () => ({ catalogService: api }));

import {
  firstOpenCheckout,
  isBookable,
  relativeLabel,
  useBookingSlots,
} from "@/composables/useBookingSlots";

const openShift = (ngay, maKhungGio = 701) => ({
  maCa: 1,
  maKhungGio,
  tenCa: "Sáng",
  gioBatDau: "08:00:00",
  gioKetThuc: "12:00:00",
  moNhanKhach: true,
});

const closedShift = {
  maCa: 2,
  maKhungGio: null,
  tenCa: "Chiều",
  gioBatDau: "13:00:00",
  gioKetThuc: "17:00:00",
  moNhanKhach: false,
};

describe("useBookingSlots", () => {
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ["Date"] });
    vi.setSystemTime(new Date("2035-01-01T01:00:00Z"));
    vi.resetAllMocks();
    api.getBookingOptions.mockImplementation(async ({ ngay }) => ({
      success: true,
      data: { ngay, ca: [openShift(ngay), closedShift] },
    }));
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it("loads 7 days in parallel", async () => {
    const { rows, loadInitial } = useBookingSlots();
    await loadInitial();

    expect(api.getBookingOptions).toHaveBeenCalledTimes(7);
    const calledDates = api.getBookingOptions.mock.calls.map(([arg]) => arg.ngay);
    expect(calledDates).toEqual([
      "2035-01-01",
      "2035-01-02",
      "2035-01-03",
      "2035-01-04",
      "2035-01-05",
      "2035-01-06",
      "2035-01-07",
    ]);
    expect(rows.value).toHaveLength(7);
    expect(rows.value[0].label).toBe("Hôm nay 01/01");
    expect(rows.value[1].label).toBe("Ngày mai 02/01");
    expect(rows.value[0].status).toBe("ready");
    expect(rows.value[0].open).toBe(true);
  });

  it("marks a day closed when no bookable shift", async () => {
    api.getBookingOptions.mockImplementation(async ({ ngay }) => ({
      success: true,
      data: {
        ngay,
        ca: ngay === "2035-01-04" ? [closedShift] : [openShift(ngay)],
      },
    }));

    const { loadInitial, rowFor } = useBookingSlots();
    await loadInitial();

    expect(rowFor("2035-01-04")?.open).toBe(false);
    expect(rowFor("2035-01-02")?.open).toBe(true);
  });

  it("isolates a failed day", async () => {
    api.getBookingOptions.mockImplementation(async ({ ngay }) => {
      if (ngay === "2035-01-03") throw new Error("Mất kết nối");
      return { success: true, data: { ngay, ca: [openShift(ngay)] } };
    });

    const { rows, loadInitial, retry, rowFor } = useBookingSlots();
    await loadInitial();

    expect(rowFor("2035-01-03")?.status).toBe("error");
    expect(rows.value.filter((r) => r.ngay !== "2035-01-03").every((r) => r.status === "ready")).toBe(true);

    api.getBookingOptions.mockResolvedValueOnce({
      success: true,
      data: { ngay: "2035-01-03", ca: [openShift("2035-01-03")] },
    });
    await retry("2035-01-03");

    expect(rowFor("2035-01-03")?.status).toBe("ready");
    expect(rowFor("2035-01-03")?.open).toBe(true);
  });

  it("ignores stale response when a day is retried", async () => {
    let resolveStale;
    api.getBookingOptions.mockImplementation(({ ngay }) => {
      if (ngay === "2035-01-02") {
        return new Promise((resolve) => {
          resolveStale = resolve;
        });
      }
      return Promise.resolve({ success: true, data: { ngay, ca: [openShift(ngay)] } });
    });

    const { loadInitial, retry, rowFor } = useBookingSlots();
    const initialPromise = loadInitial();

    api.getBookingOptions.mockResolvedValueOnce({
      success: true,
      data: {
        ngay: "2035-01-02",
        ca: [{ ...openShift("2035-01-02", 999), tenCa: "Ca mới" }],
      },
    });
    await retry("2035-01-02");

    resolveStale({
      success: true,
      data: {
        ngay: "2035-01-02",
        ca: [{ ...openShift("2035-01-02", 111), tenCa: "Ca cũ" }],
      },
    });
    await initialPromise;

    expect(rowFor("2035-01-02")?.shifts[0]?.tenCa).toBe("Ca mới");
  });

  it("addDay appends a far date once", async () => {
    const { rows, loadInitial, addDay } = useBookingSlots();
    await loadInitial();

    const added = await addDay("2035-02-10");
    expect(added.ngay).toBe("2035-02-10");
    expect(rows.value).toHaveLength(8);

    await addDay("2035-02-10");
    expect(rows.value).toHaveLength(8);

    await expect(addDay("2035-05-01")).rejects.toThrow("90 ngày");
    await expect(addDay("2034-12-31")).rejects.toThrow("90 ngày");
  });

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

  it("formats relativeLabel consistently", () => {
    expect(relativeLabel("2035-01-01", "2035-01-01")).toBe("Hôm nay 01/01");
    expect(relativeLabel("2035-01-02", "2035-01-01")).toBe("Ngày mai 02/01");
    expect(relativeLabel("2035-01-03", "2035-01-01")).toBe("T4 03/01");
    expect(relativeLabel("2035-01-07", "2035-01-01")).toBe("CN 07/01");
  });

  it("firstOpenCheckout skips closed days and returns null when none open", () => {
    const sampleRows = [
      { ngay: "2035-01-01", open: true },
      { ngay: "2035-01-02", open: false },
      { ngay: "2035-01-03", open: true },
      { ngay: "2035-01-04", open: false },
    ];

    expect(firstOpenCheckout(sampleRows, "2035-01-01")).toBe("2035-01-03");
    expect(firstOpenCheckout(sampleRows, "2035-01-02")).toBe("2035-01-03");
    expect(firstOpenCheckout(sampleRows, "2035-01-03")).toBeNull();
    expect(firstOpenCheckout(sampleRows, "2035-01-04")).toBeNull();
  });
});
