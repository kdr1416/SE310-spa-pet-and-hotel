import { beforeEach, describe, expect, it, vi } from "vitest";

const { http, mockCall, flags } = vi.hoisted(() => ({
  http: { get: vi.fn(), post: vi.fn(), patch: vi.fn(), put: vi.fn() },
  mockCall: vi.fn(),
  flags: { mock: false },
}));

vi.mock("@/services/api/httpClient", () => ({
  default: http,
  get IS_MOCK_ENABLED() {
    return flags.mock;
  },
}));
vi.mock("@/services/api/operationClient", () => ({
  mockCall,
  callOperation: mockCall,
  service: () => ({}),
}));

async function load() {
  vi.resetModules();
  return (await import("@/services/api/adminConfigService")).adminConfigService;
}

const body = { requestId: "11111111-1111-4111-8111-111111111111", x: 1 };

const cases = [
  ["getCatalog", [], "get", ["/admin/catalog"]],
  ["createService", [body], "post", ["/admin/services", body]],
  ["patchService", [7, body], "patch", ["/admin/services/7", body]],
  ["createCombo", [body], "post", ["/admin/combos", body]],
  ["patchCombo", [8, body], "patch", ["/admin/combos/8", body]],
  ["putWeightBands", [body], "put", ["/admin/weight-coefficients", body]],
  ["getCapacitySettings", [], "get", ["/admin/capacity-settings"]],
  [
    "getSlots",
    [{ tuNgay: "2026-12-01", denNgay: "2026-12-07" }],
    "get",
    ["/admin/slots", { params: { tuNgay: "2026-12-01", denNgay: "2026-12-07" } }],
  ],
  ["putShift", [2, body], "put", ["/admin/shifts/2", body]],
  ["putSlot", ["2026-12-12", 3, body], "put", ["/admin/slots/2026-12-12/3", body]],
  ["putHoliday", ["2026-12-24", body], "put", ["/admin/holidays/2026-12-24", body]],
  ["patchRoomType", [4, body], "patch", ["/admin/room-types/4", body]],
];

describe("adminConfigService (live)", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    flags.mock = false;
    for (const fn of Object.values(http)) fn.mockResolvedValue({ success: true, data: null });
  });

  it("getSlots calls GET /admin/slots with params", async () => {
    const svc = await load();
    await svc.getSlots({ tuNgay: "2026-12-01", denNgay: "2026-12-07" });
    expect(http.get).toHaveBeenCalledWith("/admin/slots", {
      params: { tuNgay: "2026-12-01", denNgay: "2026-12-07" },
    });
  });

  it.each(cases)("%s uses %s with the contract URL and passes body unchanged", async (name, args, verb, expected) => {
    const svc = await load();
    await svc[name](...args);
    expect(http[verb]).toHaveBeenCalledTimes(1);
    expect(http[verb]).toHaveBeenCalledWith(...expected);
  });

  it("never touches operationClient", async () => {
    const svc = await load();
    for (const [name, args] of cases) await svc[name](...args);
    expect(mockCall).not.toHaveBeenCalled();
  });

  it("propagates the rejected error envelope", async () => {
    const err = { success: false, errorCode: "CONFLICT", errors: [{ field: "x", message: "m" }] };
    http.patch.mockRejectedValueOnce(err);
    const svc = await load();
    await expect(svc.patchCombo(1, body)).rejects.toBe(err);
  });
});

describe("adminConfigService (mock mode)", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    flags.mock = true;
  });

  it("getCatalog returns contract-shaped catalog with 4 prices", async () => {
    const svc = await load();
    const res = await svc.getCatalog();
    expect(res.success).toBe(true);
    expect(res.data.dichVu[0].bangGia).toHaveLength(4);
    expect(res.data.khoangSize).toHaveLength(4);
    expect(res.data.dichVu.some((s) => s.dangHoatDong === false)).toBe(true);
    expect(http.get).not.toHaveBeenCalled();
  });

  it("getSlots returns SlotDto-shaped items without HTTP", async () => {
    const svc = await load();
    const res = await svc.getSlots({ tuNgay: "2026-12-12", denNgay: "2026-12-13" });
    expect(res.data.length).toBeGreaterThan(0);
    expect(Object.keys(res.data[0]).sort()).toEqual(
      ["maKhungGio", "ngay", "maCa", "moNhanKhach", "tongSlot", "slotDaDat", "phutDaGiu", "tranPhut"].sort(),
    );
    expect(res.data.every((s) => s.ngay >= "2026-12-12" && s.ngay <= "2026-12-13")).toBe(true);
    expect(http.get).not.toHaveBeenCalled();
  });

  it("mock writes update in-memory state", async () => {
    const svc = await load();
    const before = await svc.getCatalog();
    const id = before.data.dichVu[0].maDichVu;
    await svc.patchService(id, { requestId: "r", tenDichVu: "Đổi tên" });
    const after = await svc.getCatalog();
    expect(after.data.dichVu.find((s) => s.maDichVu === id).tenDichVu).toBe("Đổi tên");
    expect(mockCall).not.toHaveBeenCalled();
  });
});
