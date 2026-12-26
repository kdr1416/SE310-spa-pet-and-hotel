import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
const service = vi.hoisted(() => ({ catalogService: { getStayAvailability: vi.fn() } }));
vi.mock("@/services/api/catalogService", () => service);
import { useStayAvailability } from "@/composables/useStayAvailability";

const day = (ngay, slotConLai = 3, extra = {}) => ({
  ngay, ngayNghi: false, phong: [],
  ca: [{ maCa: 1, tenCa: "Sáng", gioBatDau: "08:00", gioKetThuc: "12:00", maKhungGio: 1, moNhanKhach: true, slotConLai, phutConLai: 300 }],
  ...extra,
});
const range = (left) => Array.from({ length: 31 }, (_, i) => day(`2035-01-${String(i + 1).padStart(2, "0")}`, left));

beforeEach(() => {
  vi.useFakeTimers();
  vi.setSystemTime(new Date("2035-01-01T01:00:00Z"));
  service.catalogService.getStayAvailability.mockReset();
});
afterEach(() => vi.useRealTimers());

describe("useStayAvailability", () => {
  it("loads the whole horizon once", async () => {
    service.catalogService.getStayAvailability.mockResolvedValue({ success: true, data: range() });
    const stay = useStayAvailability();
    const loading = stay.load();
    expect(stay.loading.value).toBe(true);
    await loading;
    expect(stay.loading.value).toBe(false);
    expect(service.catalogService.getStayAvailability).toHaveBeenCalledExactlyOnceWith({ tuNgay: "2035-01-01", denNgay: "2035-04-01" });
    expect([stay.today, stay.lastDay]).toEqual(["2035-01-01", "2035-04-01"]);
    expect(stay.dayFor("2035-01-20").ca).toHaveLength(1);
    expect(stay.dayFor("2035-03-20")).toBeUndefined();
  });

  it("keeps showing old numbers while refreshing and when a refresh fails", async () => {
    const api = service.catalogService.getStayAvailability;
    api.mockResolvedValueOnce({ success: true, data: range(3) }).mockRejectedValueOnce({ message: "Mất mạng" });
    const stay = useStayAvailability();
    await stay.load();
    const refresh = stay.load();
    expect(stay.dayFor("2035-01-02").ca[0].slotConLai).toBe(3);
    await refresh;
    expect(stay.error.value).toBe("Mất mạng");
    expect(stay.dayFor("2035-01-02").ca[0].slotConLai).toBe(3);
  });

  it("reports the error when nothing was ever loaded, then recovers", async () => {
    const api = service.catalogService.getStayAvailability;
    api.mockResolvedValueOnce({ success: false, message: "Mất mạng" }).mockResolvedValueOnce({ success: true, data: range() });
    const stay = useStayAvailability();
    await stay.load();
    expect(stay.error.value).toBe("Mất mạng");
    expect(stay.dayFor("2035-01-02")).toBeUndefined();
    await stay.load();
    expect(stay.error.value).toBe("");
    expect(stay.dayFor("2035-01-02")).toBeDefined();
  });

  it("drops a stale response", async () => {
    const api = service.catalogService.getStayAvailability;
    let slow;
    api.mockReturnValueOnce(new Promise((resolve) => { slow = resolve; })).mockResolvedValueOnce({ success: true, data: range(1) });
    const stay = useStayAvailability();
    const first = stay.load();
    await stay.load();
    slow({ success: true, data: range(9) });
    await first;
    expect(stay.dayFor("2035-01-02").ca[0].slotConLai).toBe(1);
  });
});
