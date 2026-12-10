import { beforeEach, describe, expect, it, vi } from "vitest";

const http = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), patch: vi.fn() }));
vi.mock("@/services/api/httpClient", () => ({
  default: http,
  IS_MOCK_ENABLED: false,
}));

import { callOperation } from "@/services/api/operationClient";

describe("sprint2Adapter — Cụm 5 (E54, E28, E29, E27, E55)", () => {
  beforeEach(() => vi.resetAllMocks());

  it("E54 createShiftWindow posts ShiftWindowWrite + requestId", async () => {
    http.post.mockResolvedValue({ success: true, data: { maDot: 1 } });
    await callOperation("createShiftWindow", {
      tuNgay: "2035-01-08",
      denNgay: "2035-01-14",
      moAt: "2035-01-01T08:00:00+07:00",
      dongAt: "2035-01-06T18:00:00+07:00",
    });
    expect(http.post).toHaveBeenCalledWith(
      "/admin/shift-windows",
      expect.objectContaining({
        requestId: expect.any(String),
        tuNgay: "2035-01-08",
        denNgay: "2035-01-14",
      }),
    );
  });

  it("E28 registerShift posts ShiftRegister + requestId", async () => {
    http.post.mockResolvedValue({ success: true, data: { maDangKy: 5, trangThai: "PENDING" } });
    await callOperation("registerShift", { ngay: "2035-01-08", maCa: 1 });
    expect(http.post).toHaveBeenCalledWith(
      "/internal/shift-registrations",
      expect.objectContaining({ requestId: expect.any(String), ngay: "2035-01-08", maCa: 1 }),
    );
  });

  it("E29 decideShiftRegistration validates APPROVE/REJECT and posts decision", async () => {
    http.post.mockResolvedValue({ success: true, data: { maDangKy: 5, trangThai: "APPROVED" } });
    await callOperation("decideShiftRegistration", { maDangKy: 5, quyetDinh: "APPROVE" });
    expect(http.post).toHaveBeenCalledWith(
      "/admin/shift-registrations/5/decision",
      expect.objectContaining({ requestId: expect.any(String), quyetDinh: "APPROVE" }),
    );
  });

  it("E27 getWorkSchedule omits maNhanVien when not provided and rejects ranges > 90 days", async () => {
    await expect(
      callOperation("getWorkSchedule", { tuNgay: "2035-01-01", denNgay: "2035-05-01" }),
    ).rejects.toMatchObject({ errorCode: "INVALID_DATE_RANGE" });

    http.get.mockResolvedValue({ success: true, data: [] });
    await callOperation("getWorkSchedule", { tuNgay: "2035-01-01", denNgay: "2035-01-07" });
    expect(http.get).toHaveBeenCalledWith("/internal/work-schedule", {
      params: { tuNgay: "2035-01-01", denNgay: "2035-01-07" },
    });
    expect(http.get.mock.calls[0][1].params).not.toHaveProperty("maNhanVien");
  });

  it("E55 transferShiftRegistration posts new date, shift, lyDo and requestId", async () => {
    http.post.mockResolvedValue({ success: true, data: { maDangKy: 5 } });
    await callOperation("transferShiftRegistration", { maDangKy: 5, ngay: "2035-01-09", maCa: 2, lyDo: "Điều phối nhân sự" });
    expect(http.post).toHaveBeenCalledWith(
      "/admin/shift-registrations/5/transfer",
      expect.objectContaining({
        requestId: expect.any(String),
        ngay: "2035-01-09",
        maCa: 2,
        lyDo: "Điều phối nhân sự",
      }),
    );
  });
});
