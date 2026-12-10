import { beforeEach, describe, expect, it, vi } from "vitest";

const http = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), patch: vi.fn() }));
vi.mock("@/services/api/httpClient", () => ({
  default: http,
  IS_MOCK_ENABLED: false,
}));

import { callOperation } from "@/services/api/operationClient";

describe("sprint2Adapter — Cụm 2 (E06, E07, E16, E61, E20, E21)", () => {
  beforeEach(() => vi.resetAllMocks());

  it("E06 lookupCustomer validates 10-digit phone and calls GET /internal/customers/lookup", async () => {
    http.get.mockResolvedValue({ success: true, data: [{ maKhachHang: 1, thuCung: [] }] });
    await callOperation("lookupCustomer", { soDienThoai: "0912-345-678" });
    expect(http.get).toHaveBeenCalledWith("/internal/customers/lookup", {
      params: { soDienThoai: "0912345678" },
    });
  });

  it("E07 updatePet sends PATCH /internal/pets/:petId with requestId", async () => {
    http.patch.mockResolvedValue({ success: true, data: { maThuCung: 5 } });
    await callOperation("updatePet", { petId: 5, tenThuCung: "Corgi", ghiChuDiUng: "Không sữa" });
    expect(http.patch).toHaveBeenCalledWith(
      "/internal/pets/5",
      expect.objectContaining({
        requestId: expect.any(String),
        tenThuCung: "Corgi",
        ghiChuDiUng: "Không sữa",
      }),
    );
  });

  it("E16 reassignPet sends PUT /internal/booking-pets/:id/assignment", async () => {
    http.put.mockResolvedValue({ success: true, data: { maChiTietDon: 12 } });
    await callOperation("reassignPet", { maChiTietDon: 12, maNhanVien: 3, lyDo: "Đổi ca" });
    expect(http.put).toHaveBeenCalledWith(
      "/internal/booking-pets/12/assignment",
      expect.objectContaining({
        requestId: expect.any(String),
        maNhanVien: 3,
        lyDo: "Đổi ca",
      }),
    );
  });

  it("E61 completeComboComponent sends POST /internal/order-services/:id/components/:componentId/complete", async () => {
    http.post.mockResolvedValue({ success: true, data: { maDichVuTrongDon: 20 } });
    await callOperation("completeComboComponent", { maDichVuTrongDon: 20, maThanhPhan: 31 });
    expect(http.post).toHaveBeenCalledWith(
      "/internal/order-services/20/components/31/complete",
      expect.objectContaining({ requestId: expect.any(String) }),
    );
  });

  it("E20 addExtraService enforces XOR maDichVu/maCombo and posts to extra-services", async () => {
    await expect(
      callOperation("addExtraService", { maChiTietDon: 12, maDichVu: 1, maCombo: 2, maKhungGio: 7, lyDo: "Thêm" }),
    ).rejects.toMatchObject({ errorCode: "VALIDATION_FAILED" });

    http.post.mockResolvedValue({ success: true, data: { maDichVuTrongDon: 55 } });
    await callOperation("addExtraService", { maChiTietDon: 12, maDichVu: 4, maKhungGio: 7, lyDo: "Khách yêu cầu" });
    expect(http.post).toHaveBeenCalledWith(
      "/internal/booking-pets/12/extra-services",
      expect.objectContaining({
        requestId: expect.any(String),
        maDichVu: 4,
        maKhungGio: 7,
        lyDo: "Khách yêu cầu",
      }),
    );
  });

  it("E21 actExtraService validates COMPLETE/CANCEL and posts to /internal/extra-services/:id/actions", async () => {
    http.post.mockResolvedValue({ success: true, data: { maDichVuTrongDon: 55, trangThai: "HOAN_TAT" } });
    await callOperation("actExtraService", { maDichVuTrongDon: 55, hanhDong: "COMPLETE" });
    expect(http.post).toHaveBeenCalledWith(
      "/internal/extra-services/55/actions",
      expect.objectContaining({ requestId: expect.any(String), hanhDong: "COMPLETE" }),
    );
  });
});
