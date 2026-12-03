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
});
