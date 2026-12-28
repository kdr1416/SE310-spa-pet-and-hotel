import { beforeEach, describe, expect, it, vi } from "vitest";

const http = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), patch: vi.fn() }));
vi.mock("@/services/api/httpClient", () => ({
  default: http,
  IS_MOCK_ENABLED: false,
}));

import { callOperation } from "@/services/api/operationClient";

describe("sprint2Adapter — Cụm 3 (E42–E49)", () => {
  beforeEach(() => vi.resetAllMocks());

  it("E43 listDeposits calls GET /internal/deposits with query params", async () => {
    http.get.mockResolvedValue({ success: true, data: { items: [], trang: 1, kichThuocTrang: 20, tongSo: 0 } });
    await callOperation("listDeposits", { trang: 1, kichThuocTrang: 20, trangThai: "CHO_THU" });
    expect(http.get).toHaveBeenCalledWith("/internal/deposits", {
      params: { trang: 1, kichThuocTrang: 20, tuNgay: undefined, denNgay: undefined, trangThai: "CHO_THU" },
    });
  });

  it("E42 confirmDepositReceipt posts ReceiptCreate + requestId", async () => {
    http.post.mockResolvedValue({ success: true, data: { maTienCoc: 7, trangThaiYeuCau: "DA_DAP_UNG" } });
    await callOperation("confirmDepositReceipt", {
      depositId: 7,
      soTien: 300000,
      phuongThuc: "BANK_TRANSFER",
      giaoDichAt: "2035-01-01T10:00:00Z",
      maGiaoDich: "FT123",
      nganHang: "Test Bank",
    });
    expect(http.post).toHaveBeenCalledWith(
      "/internal/deposits/7/receipts",
      expect.objectContaining({
        requestId: expect.any(String),
        soTien: 300000,
        phuongThuc: "BANK_TRANSFER",
        maGiaoDich: "FT123",
        nganHang: "Test Bank",
      }),
    );
  });

  it("E44 createDepositRefund posts RefundCreate + requestId", async () => {
    http.post.mockResolvedValue({ success: true, data: { maHoanCoc: 3 } });
    await callOperation("createDepositRefund", { depositId: 7, soTien: 100000, lyDo: "Hoàn cọc dư" });
    expect(http.post).toHaveBeenCalledWith(
      "/admin/deposits/7/refunds",
      expect.objectContaining({ requestId: expect.any(String), soTien: 100000, lyDo: "Hoàn cọc dư" }),
    );
  });

  it("E45 confirmRefund sends multipart FormData with key 'bangChung' when evidence file is provided", async () => {
    http.post.mockResolvedValue({ success: true, data: { maHoanCoc: 3, trangThai: "DA_HOAN" } });
    const file = new File(["receipt"], "refund.png", { type: "image/png" });
    await callOperation("confirmRefund", {
      refundId: 3,
      phuongThuc: "BANK_TRANSFER",
      hoanAt: "2035-01-02T10:00:00Z",
      thamChieu: "REF-001",
      bangChung: file,
    });
    expect(http.post).toHaveBeenCalledWith("/admin/refunds/3/confirm", expect.any(FormData));
    const form = http.post.mock.calls[0][1];
    const parsed = JSON.parse(form.get("payload"));
    expect(parsed.requestId).toBeTruthy();
    expect(parsed.bangChungFileKey).toBe("bangChung");
    expect(form.get("bangChung")).toBe(file);
  });

  it("E46 listRefunds calls GET /admin/refunds", async () => {
    http.get.mockResolvedValue({ success: true, data: { items: [] } });
    await callOperation("listRefunds", { trang: 1, trangThai: "CHO_HOAN" });
    expect(http.get).toHaveBeenCalledWith("/admin/refunds", expect.objectContaining({ params: expect.objectContaining({ trangThai: "CHO_HOAN" }) }));
  });

  it("E47, E48, E49 send handover exception requests with requestId", async () => {
    http.post.mockResolvedValue({ success: true, data: { maChiTietDon: 15 } });
    await callOperation("cancelBookingPet", { maChiTietDon: 15, lyDo: "Khách hủy 1 bé", soDemDaO: 1, maThanhPhanDaLam: [31] });
    expect(http.post).toHaveBeenCalledWith(
      "/admin/booking-pets/15/cancel",
      expect.objectContaining({ requestId: expect.any(String), lyDo: "Khách hủy 1 bé", soDemDaO: 1, maThanhPhanDaLam: [31] }),
    );

    await callOperation("earlyHandoverPet", { maChiTietDon: 15, lyDo: "Nhận sớm" });
    expect(http.post).toHaveBeenCalledWith(
      "/admin/booking-pets/15/early-handover",
      expect.objectContaining({ requestId: expect.any(String), lyDo: "Nhận sớm" }),
    );

    await callOperation("returnCancelledPet", { maChiTietDon: 15 });
    expect(http.post).toHaveBeenCalledWith(
      "/internal/booking-pets/15/return-cancelled",
      expect.objectContaining({ requestId: expect.any(String) }),
    );

    await callOperation("returnCancelledPet", { maChiTietDon: 15, traTruocQuyetToan: true, lyDo: "Khách cần đón gấp" });
    expect(http.post).toHaveBeenLastCalledWith(
      "/internal/booking-pets/15/return-cancelled",
      expect.objectContaining({ requestId: expect.any(String), traTruocQuyetToan: true, lyDo: "Khách cần đón gấp" }),
    );

    await expect(
      callOperation("returnCancelledPet", { maChiTietDon: 15, traTruocQuyetToan: true, lyDo: "   " }),
    ).rejects.toMatchObject({ errorCode: "VALIDATION_FAILED" });
  });

  it("getHotelStays calls GET /internal/hotel-stays with required nhom and pagination", async () => {
    http.get.mockResolvedValue({ success: true, data: { items: [], trang: 2, kichThuocTrang: 10, tongSo: 15 } });
    await callOperation("getHotelStays", { nhom: "QUA_HAN", trang: 2, kichThuocTrang: 10 });
    expect(http.get).toHaveBeenCalledWith("/internal/hotel-stays", {
      params: { nhom: "QUA_HAN", trang: 2, kichThuocTrang: 10 },
    });
    await expect(callOperation("getHotelStays", { nhom: "INVALID" })).rejects.toMatchObject({
      errorCode: "VALIDATION_FAILED",
    });
  });
});
