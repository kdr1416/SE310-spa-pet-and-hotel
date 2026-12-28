// @vitest-environment jsdom
import { mount, flushPromises } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { beforeEach, describe, expect, it, vi } from "vitest";

const bookingApi = vi.hoisted(() => ({
  reviewBooking: vi.fn(),
  checkInPet: vi.fn(),
  getAssignmentCandidates: vi.fn(),
  cancelBookingPet: vi.fn(),
  earlyHandoverPet: vi.fn(),
  returnCancelledPet: vi.fn(),
  rescheduleBooking: vi.fn(),
  reassignPet: vi.fn(),
  addExtraService: vi.fn(),
  actExtraService: vi.fn(),
}));
const financeApi = vi.hoisted(() => ({
  listDeposits: vi.fn(),
  confirmDepositReceipt: vi.fn(),
  listRefunds: vi.fn(),
  createDepositRefund: vi.fn(),
  confirmRefund: vi.fn(),
}));

vi.mock("@/services/api/bookingService", () => ({ bookingService: bookingApi }));
vi.mock("@/services/api/financeService", () => ({ financeService: financeApi }));
vi.mock("@/services/api/catalogService", () => ({ catalogService: { getBookingOptions: vi.fn(), getFurConditions: vi.fn(), catalog: vi.fn() } }));

import { useAuthStore } from "@/stores/auth";
import LiveSpaBookingDetail from "@/components/booking/LiveSpaBookingDetail.vue";
import LiveDepositsRefundsWorkspace from "@/components/finance/LiveDepositsRefundsWorkspace.vue";

describe("Cụm 3 components — Staff inline E42 & Admin refund retry", () => {
  let pinia;
  beforeEach(() => {
    vi.resetAllMocks();
    pinia = createPinia();
    setActivePinia(pinia);
  });

  it("allows STAFF with DEPOSIT_CONFIRM to confirm deposit inside LiveSpaBookingDetail while hiding Admin-only E47/E48", async () => {
    useAuthStore().user = {
      maNhanVien: 2,
      vaiTro: "STAFF",
      dangHoatDong: true,
      quyen: ["BOOKING_APPROVE", "DEPOSIT_CONFIRM"],
    };
    financeApi.confirmDepositReceipt.mockResolvedValue({ success: true, data: { maTienCoc: 7, trangThaiYeuCau: "DA_DAP_UNG" } });

    const booking = {
      maDon: 10,
      trackingCode: "HOTL0010",
      trangThai: "PENDING",
      tienCoc: { maTienCoc: 7, trangThaiYeuCau: "CHO_THU", soTienYeuCau: 300000, thucNhan: 0, khauTru: 0, daHoan: 0 },
      thuCung: [
        { maChiTietDon: 11, tenThuCung: "Milo", trangThai: "READY", dichVu: [] },
        { maChiTietDon: 12, tenThuCung: "Bông", trangThai: "IN_PROGRESS", dichVu: [] },
      ],
    };

    const wrapper = mount(LiveSpaBookingDetail, {
      props: { booking },
      global: { plugins: [pinia], stubs: { LiveSpaInvoice: true } },
    });

    expect(wrapper.find('[data-testid="inline-deposit-form"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="cancel-pet-11"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="early-handover-11"]').exists()).toBe(false);

    await wrapper.get('[data-testid="deposit-bank"]').setValue("VCB");
    await wrapper.get('[data-testid="deposit-ref"]').setValue("DEP-001");
    await wrapper.get('[data-testid="inline-deposit-form"]').trigger("submit");
    await flushPromises();
    expect(financeApi.confirmDepositReceipt).toHaveBeenCalledWith(
      expect.objectContaining({ depositId: 7, soTien: 300000, requestId: expect.any(String) }),
    );
    wrapper.unmount();
  });

  it("retains the same requestId when retrying E45 confirmRefund after TEMPORARY_FAILURE", async () => {
    useAuthStore().user = { maNhanVien: 1, vaiTro: "ADMIN", dangHoatDong: true, quyen: [] };
    financeApi.listDeposits.mockResolvedValue({ success: true, data: { items: [] } });
    financeApi.listRefunds.mockResolvedValue({
      success: true,
      data: { items: [{ maHoanCoc: 3, maTienCoc: 7, soTien: 100000, lyDo: "Dư", trangThai: "CHO_HOAN" }] },
    });
    financeApi.confirmRefund
      .mockRejectedValueOnce({ errorCode: "TEMPORARY_FAILURE", message: "Mất mạng" })
      .mockResolvedValueOnce({ success: true, data: { maHoanCoc: 3, trangThai: "DA_HOAN" } });

    const wrapper = mount(LiveDepositsRefundsWorkspace, { global: { plugins: [pinia] } });
    await flushPromises();
    await wrapper.findAll("button")[1].trigger("click");
    await flushPromises();
    await wrapper.get('[data-testid="open-confirm-refund-3"]').trigger("click");
    await wrapper.get('[data-testid="refund-ref"]').setValue("FT-999");

    await wrapper.get('[data-testid="confirm-refund-form"]').trigger("submit");
    await flushPromises();
    const firstRequestId = financeApi.confirmRefund.mock.calls[0][0].requestId;

    await wrapper.get('[data-testid="confirm-refund-form"]').trigger("submit");
    await flushPromises();
    expect(financeApi.confirmRefund.mock.calls[1][0].requestId).toBe(firstRequestId);
    wrapper.unmount();
  });

  it("deposit filter options show Vietnamese DepositRequestState labels, not raw codes", async () => {
    useAuthStore().user = { maNhanVien: 1, vaiTro: "ADMIN", dangHoatDong: true, quyen: [] };
    financeApi.listDeposits.mockResolvedValue({ success: true, data: { items: [] } });
    const wrapper = mount(LiveDepositsRefundsWorkspace, { global: { plugins: [pinia] } });
    await flushPromises();
    const opts = wrapper.findAll('select.field option');
    const optTexts = opts.map(o => o.text());
    expect(optTexts.some(t => t === "CHO_THU")).toBe(false);
    expect(optTexts.some(t => t === "DA_DAP_UNG")).toBe(false);
    expect(optTexts.some(t => t === "HET_HAN")).toBe(false);
    expect(optTexts.some(t => t.includes("Chờ thu cọc"))).toBe(true);
    expect(optTexts.some(t => t.includes("Đã nhận đủ cọc"))).toBe(true);
    wrapper.unmount();
  });

  it("deposit list row shows Vietnamese status label and formatted datetime, not raw codes or ISO", async () => {
    useAuthStore().user = { maNhanVien: 1, vaiTro: "ADMIN", dangHoatDong: true, quyen: [] };
    financeApi.listDeposits.mockResolvedValue({
      success: true, data: { items: [{ maTienCoc: 1, maDon: 2, trackingCode: "HOTL0002", trangThaiYeuCau: "CHO_THU", soTienYeuCau: 100000, thucNhan: 0, khauTru: 0, danhHoan: 0, daHoan: 0, hetHanAt: "2026-12-20T05:00:00.000Z" }] },
    });
    const wrapper = mount(LiveDepositsRefundsWorkspace, { global: { plugins: [pinia] } });
    await flushPromises();
    const text = wrapper.text();
    expect(text).toContain("HOTL0002");
    expect(text).toContain("Chờ thu cọc");
    expect(text).not.toContain("CHO_THU");
    expect(text).not.toContain("2026-12-20T05:00:00");
    expect(text).not.toContain("30%"); // rate comes from server policy, never hard-coded
    wrapper.unmount();
  });

  it("refund filter options show Vietnamese RefundState labels, not raw codes", async () => {
    useAuthStore().user = { maNhanVien: 1, vaiTro: "ADMIN", dangHoatDong: true, quyen: [] };
    financeApi.listDeposits.mockResolvedValue({ success: true, data: { items: [] } });
    financeApi.listRefunds.mockResolvedValue({ success: true, data: { items: [] } });
    const wrapper = mount(LiveDepositsRefundsWorkspace, { global: { plugins: [pinia] } });
    await flushPromises();
    // Switch to refunds tab
    await wrapper.findAll("button")[1].trigger("click");
    await flushPromises();
    const opts = wrapper.findAll('select.field option');
    const optTexts = opts.map(o => o.text());
    expect(optTexts.some(t => t === "CHO_HOAN")).toBe(false);
    expect(optTexts.some(t => t === "DA_HOAN")).toBe(false);
    expect(optTexts.some(t => t.includes("Chờ hoàn tiền"))).toBe(true);
    expect(optTexts.some(t => t.includes("Đã hoàn tiền"))).toBe(true);
    wrapper.unmount();
  });

  it("refund list row shows Vietnamese status label and formatted datetime, not raw codes or ISO", async () => {
    useAuthStore().user = { maNhanVien: 1, vaiTro: "ADMIN", dangHoatDong: true, quyen: [] };
    financeApi.listDeposits.mockResolvedValue({ success: true, data: { items: [] } });
    financeApi.listRefunds.mockResolvedValue({
      success: true, data: { items: [{ maHoanCoc: 5, maTienCoc: 1, soTien: 50000, lyDo: "Dư", trangThai: "CHO_HOAN", hoanAt: null, thamChieu: "REF-1" }] },
    });
    const wrapper = mount(LiveDepositsRefundsWorkspace, { global: { plugins: [pinia] } });
    await flushPromises();
    await wrapper.findAll("button")[1].trigger("click");
    await flushPromises();
    const text = wrapper.text();
    expect(text).toContain("Chờ hoàn tiền");
    expect(text).not.toContain("CHO_HOAN");
    wrapper.unmount();
  });
});

// W2-R01: refundable = thucNhan − max(khauTru, giuLai) − danhHoan (danhHoan already includes daHoan),
// mirroring DepositService's guard obligated + danhHoan + soTien ≤ thucNhan.
describe("W2-R01 refund availability", () => {
  let pinia;
  const dep = (over) => ({ maTienCoc: 7, maDon: 1, trangThaiYeuCau: "DA_DAP_UNG", soTienYeuCau: 75000, thucNhan: 75000, khauTru: 0, giuLai: 0, danhHoan: 0, daHoan: 0, ...over });
  async function mountWith(deposit) {
    useAuthStore().user = { maNhanVien: 1, vaiTro: "ADMIN", dangHoatDong: true, quyen: [] };
    financeApi.listDeposits.mockResolvedValue({ success: true, data: { items: [deposit] } });
    const wrapper = mount(LiveDepositsRefundsWorkspace, { global: { plugins: [pinia] } });
    await flushPromises();
    return wrapper;
  }
  const openBtn = (w) => w.find('[data-testid="open-create-refund-7"]');
  beforeEach(() => { vi.resetAllMocks(); pinia = createPinia(); setActivePinia(pinia); });

  it.each([
    ["whole deposit already reserved by a pending refund", { danhHoan: 75000 }],
    ["whole deposit refunded", { danhHoan: 75000, daHoan: 75000 }],
    ["whole deposit kept after a late cancel / no-show", { giuLai: 75000 }],
    ["whole deposit applied to the invoice", { khauTru: 75000 }],
  ])("offers no refund when %s", async (_name, over) => {
    const w = await mountWith(dep(over));
    expect(openBtn(w).exists()).toBe(false);
    w.unmount();
  });

  it.each([
    ["partial pending refund", { danhHoan: 30000 }, 45000],
    ["partial refund done", { danhHoan: 30000, daHoan: 30000 }, 45000],
    ["several refunds, one done", { danhHoan: 50000, daHoan: 20000 }, 25000],
    ["invoice deduction", { khauTru: 50000 }, 25000],
    ["kept amount", { giuLai: 60000 }, 15000],
  ])("prefills only the refundable amount with %s", async (_name, over, expected) => {
    const w = await mountWith(dep(over));
    await openBtn(w).trigger("click");
    expect(Number(w.get('[data-testid="create-refund-form"] input[type="number"]').element.value)).toBe(expected);
    w.unmount();
  });

  it("blocks an amount above what is refundable without calling the API", async () => {
    const w = await mountWith(dep({ danhHoan: 30000 }));
    await openBtn(w).trigger("click");
    const form = w.get('[data-testid="create-refund-form"]');
    await form.get('input[type="number"]').setValue(60000);
    await form.findAll("input")[1].setValue("Khách hủy");
    await form.trigger("submit");
    await flushPromises();
    expect(financeApi.createDepositRefund).not.toHaveBeenCalled();
    expect(w.get('[role="alert"]').text()).toContain("45.000");
    w.unmount();
  });

  it("reloads the deposit when the server rejects because the data changed meanwhile", async () => {
    const w = await mountWith(dep({ danhHoan: 30000 }));
    financeApi.listDeposits.mockResolvedValue({ success: true, data: { items: [dep({ danhHoan: 75000 })] } });
    financeApi.createDepositRefund.mockRejectedValue({ errorCode: "AMOUNT_MISMATCH", message: "Số tiền yêu cầu hoàn vượt quá phần cọc khả dụng chưa ràng buộc nghĩa vụ." });
    await openBtn(w).trigger("click");
    const form = w.get('[data-testid="create-refund-form"]');
    await form.findAll("input")[1].setValue("Khách hủy");
    await form.trigger("submit");
    await flushPromises();
    expect(financeApi.createDepositRefund).toHaveBeenCalledTimes(1);
    expect(w.get('[role="alert"]').text()).toContain("vượt quá");
    expect(w.find('[data-testid="create-refund-form"]').exists()).toBe(false);
    expect(openBtn(w).exists()).toBe(false);
    w.unmount();
  });
});

describe("B1 late receipt and refund orders in LiveDepositsRefundsWorkspace", () => {
  let pinia;
  beforeEach(() => {
    vi.resetAllMocks();
    pinia = createPinia();
    setActivePinia(pinia);
  });

  it("shows late receipt action only when choPhepGhiNhanTienMuon is true and user has DEPOSIT_CONFIRM, and renders each refund order", async () => {
    useAuthStore().user = { maNhanVien: 2, vaiTro: "STAFF", dangHoatDong: true, quyen: ["DEPOSIT_CONFIRM"] };
    financeApi.listDeposits.mockResolvedValue({
      success: true,
      data: {
        items: [
          {
            maTienCoc: 10, maDon: 100, trangThaiYeuCau: "DA_DAP_UNG", soTienYeuCau: 300000,
            thucNhan: 500000, khauTru: 0, giuLai: 300000, danhHoan: 200000, daHoan: 0,
            hetHanAt: "2026-12-20T05:00:00.000Z", choPhepGhiNhanTienMuon: true,
            hoanCoc: [{ maHoanCoc: 51, maTienCoc: 10, soTien: 200000, trangThai: "CHO_HOAN", lyDo: "Muộn" }],
          },
          {
            maTienCoc: 11, maDon: 101, trangThaiYeuCau: "DA_DAP_UNG", soTienYeuCau: 300000,
            thucNhan: 300000, khauTru: 0, giuLai: 0, danhHoan: 0, daHoan: 0,
            hetHanAt: "2026-12-20T05:00:00.000Z", choPhepGhiNhanTienMuon: false,
            hoanCoc: [],
          },
        ],
      },
    });
    financeApi.confirmDepositReceipt.mockResolvedValue({ success: true, data: { maTienCoc: 10 } });

    const w = mount(LiveDepositsRefundsWorkspace, { global: { plugins: [pinia] } });
    await flushPromises();

    expect(w.get('[data-testid="open-receipt-10"]').text()).toContain("Ghi nhận tiền muộn");
    expect(w.find('[data-testid="open-receipt-11"]').exists()).toBe(false);
    expect(w.get('[data-testid="deposit-refund-orders"]').text()).toContain("#51");

    await w.get('[data-testid="open-receipt-10"]').trigger("click");
    const form = w.get('[data-testid="deposit-receipt-form"]');
    expect(form.text()).toContain("Ghi nhận tiền muộn #10");
    expect(form.text()).toContain("Tiền đến muộn, không khôi phục giữ chỗ, tạo lệnh chờ hoàn");
    expect(form.text()).not.toContain("Xác nhận thu cọc");
    expect(form.get('input[type="number"]').element.value).toBe("");
    await form.get('input[type="number"]').setValue(200000);
    await w.get('[data-testid="deposit-receipt-form"]').trigger("submit");
    await flushPromises();
    expect(financeApi.confirmDepositReceipt).not.toHaveBeenCalled();
    expect(w.get('[role="alert"]').text()).toContain("ngân hàng");

    await w.get('[data-testid="receipt-bank"]').setValue(" VCB ");
    await w.get('[data-testid="receipt-tx-code"]').setValue(" LATE-001 ");
    await w.get('[data-testid="deposit-receipt-form"]').trigger("submit");
    await flushPromises();

    expect(financeApi.confirmDepositReceipt).toHaveBeenCalledWith(
      expect.objectContaining({ depositId: 10, soTien: 200000, phuongThuc: "BANK_TRANSFER", nganHang: "VCB", maGiaoDich: "LATE-001" }),
    );
    expect(financeApi.listDeposits).toHaveBeenCalledTimes(2);
    expect(w.get('[role="status"]').text()).toBe("Đã ghi nhận tiền muộn và tạo lệnh chờ hoàn.");
    w.unmount();
  });
});
