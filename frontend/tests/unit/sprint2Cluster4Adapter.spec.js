import { beforeEach, describe, expect, it, vi } from "vitest";

const http = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), patch: vi.fn() }));
vi.mock("@/services/api/httpClient", () => ({
  default: http,
  IS_MOCK_ENABLED: false,
}));

import { callOperation } from "@/services/api/operationClient";

describe("sprint2Adapter — Cụm 4 (E22a, E22b, E22c, E25)", () => {
  beforeEach(() => vi.resetAllMocks());

  it("E22a createFee / addSurcharge posts FeeCreate with requestId", async () => {
    http.post.mockResolvedValue({ success: true, data: { maPhuPhi: 1 } });
    await callOperation("createFee", { bookingId: 10, tenPhuPhi: "Gỡ rối", soTien: 50000, lyDo: "Lông rối nặng", maChiTietDon: 3 });
    expect(http.post).toHaveBeenCalledWith(
      "/internal/bookings/10/fees",
      expect.objectContaining({
        requestId: expect.any(String),
        tenPhuPhi: "Gỡ rối",
        soTien: 50000,
        lyDo: "Lông rối nặng",
        maChiTietDon: 3,
      }),
    );
  });

  it("E22b updateFee sends PATCH /internal/fees/:id with requestId", async () => {
    http.patch.mockResolvedValue({ success: true, data: { maPhuPhi: 1, soTien: 70000 } });
    await callOperation("updateFee", { feeId: 1, soTien: 70000, lyDo: "Điều chỉnh" });
    expect(http.patch).toHaveBeenCalledWith(
      "/internal/fees/1",
      expect.objectContaining({ requestId: expect.any(String), soTien: 70000, lyDo: "Điều chỉnh" }),
    );
  });

  it("E22c cancelFee sends POST /internal/fees/:id/cancel with requestId and lyDo", async () => {
    http.post.mockResolvedValue({ success: true, data: { maPhuPhi: 1, huyAt: "2035-01-01T10:00:00Z" } });
    await callOperation("cancelFee", { feeId: 1, lyDo: "Miễn phí" });
    expect(http.post).toHaveBeenCalledWith(
      "/internal/fees/1/cancel",
      expect.objectContaining({ requestId: expect.any(String), lyDo: "Miễn phí" }),
    );
  });

  it("E25 withdrawInvoice sends POST /internal/invoices/:id/withdraw with requestId and lyDo", async () => {
    http.post.mockResolvedValue({ success: true, data: { maHoaDon: 99, trangThai: "REVOKED" } });
    await callOperation("withdrawInvoice", { invoiceId: 99, lyDo: "Thiếu phụ phí" });
    expect(http.post).toHaveBeenCalledWith(
      "/internal/invoices/99/withdraw",
      expect.objectContaining({ requestId: expect.any(String), lyDo: "Thiếu phụ phí" }),
    );
  });
});
