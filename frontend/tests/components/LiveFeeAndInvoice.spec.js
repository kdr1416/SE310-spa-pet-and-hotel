// @vitest-environment jsdom
import { mount, flushPromises } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { beforeEach, describe, expect, it, vi } from "vitest";

const api = vi.hoisted(() => ({
  createInvoice: vi.fn(),
  getInvoice: vi.fn(),
  checkoutInvoice: vi.fn(),
  handoverPet: vi.fn(),
  withdrawInvoice: vi.fn(),
  createFee: vi.fn(),
  updateFee: vi.fn(),
  cancelFee: vi.fn(),
}));
vi.mock("@/services/api/bookingService", () => ({ bookingService: api }));

import { useAuthStore } from "@/stores/auth";
import LiveSpaInvoice from "@/components/booking/LiveSpaInvoice.vue";
import LiveBookingFeesPanel from "@/components/booking/LiveBookingFeesPanel.vue";

describe("Cụm 4 components — Fees panel, Revoke E25, Zero-due PAID", () => {
  let pinia;
  beforeEach(() => {
    vi.resetAllMocks();
    pinia = createPinia();
    setActivePinia(pinia);
    useAuthStore().user = {
      maNhanVien: 1,
      vaiTro: "ADMIN",
      dangHoatDong: true,
      quyen: ["INVOICE_CREATE", "INVOICE_COLLECT", "INVOICE_REVOKE", "PET_HANDOVER"],
    };
  });

  it("renders HOTEL/SPA/PHU_PHI lines, replaces badge, and revokes UNPAID invoice via E25", async () => {
    api.withdrawInvoice.mockResolvedValue({
      success: true,
      data: { maHoaDon: 88, soHoaDon: "HD-088", trangThai: "REVOKED", dongTien: [], tongTien: 500000, cocKhauTru: 150000, conPhaiTra: 350000, qr: null },
    });
    const booking = {
      maDon: 10,
      trangThai: "IN_PROGRESS",
      thuCung: [{ maChiTietDon: 1, tenThuCung: "Milo", trangThai: "READY" }],
      hoaDon: {
        maHoaDon: 88,
        soHoaDon: "HD-088",
        thayTheHoaDon: 77,
        trangThai: "UNPAID",
        tongTien: 500000,
        cocKhauTru: 150000,
        conPhaiTra: 350000,
        qr: { imageUrl: "https://qr.test/88", soTien: 350000, noiDungChuyenKhoan: "HD-088" },
        dongTien: [
          { maDongHoaDon: 1, loaiKhoan: "HOTEL", tenPet: "Milo", tenKhoan: "VIP 1 đêm", soLuong: 1, donGia: 200000, thanhTien: 200000 },
          { maDongHoaDon: 2, loaiKhoan: "SPA", tenPet: "Milo", tenKhoan: "Combo Tắm", size: "S", soLuong: 1, donGia: 250000, thanhTien: 250000 },
          { maDongHoaDon: 3, loaiKhoan: "PHU_PHI", tenPet: "Milo", tenKhoan: "Gỡ rối", soLuong: 1, donGia: 50000, thanhTien: 50000 },
        ],
      },
    };
    const wrapper = mount(LiveSpaInvoice, { props: { booking }, global: { plugins: [pinia] } });
    expect(wrapper.get('[data-testid="replaces-invoice"]').text()).toContain("#77");
    expect(wrapper.text()).toContain("Lưu trú Hotel");
    expect(wrapper.text()).not.toContain("HOTEL");
    expect(wrapper.text()).toContain("Phụ phí");
    expect(wrapper.text()).not.toContain("PHU_PHI");

    await wrapper.get('[data-testid="revoke-reason"]').setValue("Bổ sung phụ phí");
    await wrapper.get('[data-testid="revoke-invoice-form"]').trigger("submit");
    await flushPromises();

    expect(api.withdrawInvoice).toHaveBeenCalledWith(
      expect.objectContaining({ invoiceId: 88, lyDo: "Bổ sung phụ phí", requestId: expect.any(String) }),
    );
    expect(wrapper.find('[data-testid="create-invoice"]').exists()).toBe(true);
    wrapper.unmount();
  });

  it("hides E26 payment form and opens E19 handover immediately on zero-due PAID invoice", () => {
    const booking = {
      maDon: 10,
      trangThai: "IN_PROGRESS",
      thuCung: [{ maChiTietDon: 1, tenThuCung: "Milo", trangThai: "READY" }],
      hoaDon: {
        maHoaDon: 90,
        soHoaDon: "HD-090",
        trangThai: "PAID",
        tongTien: 150000,
        cocKhauTru: 150000,
        conPhaiTra: 0,
        qr: null,
        dongTien: [{ maDongHoaDon: 1, loaiKhoan: "SPA", tenKhoan: "Tắm", soLuong: 1, donGia: 150000, thanhTien: 150000 }],
      },
    };
    const wrapper = mount(LiveSpaInvoice, { props: { booking }, global: { plugins: [pinia] } });
    expect(wrapper.find('[data-testid="zero-due-notice"]').exists()).toBe(true);
    expect(wrapper.get('[data-testid="zero-due-notice"]').text()).not.toContain("PAID");
    expect(wrapper.find('[data-testid="payment-form"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="handover-form-1"]').exists()).toBe(true);
    wrapper.unmount();
  });

  it("renders pre-invoice fees from booking.phuPhi and edits fee via E22b", async () => {
    api.updateFee.mockResolvedValue({ success: true, data: { maPhuPhi: 5, soTien: 90000 } });
    const booking = {
      maDon: 10,
      thuCung: [{ maChiTietDon: 1, tenThuCung: "Milo" }],
      phuPhi: [{ maPhuPhi: 5, tenPhuPhi: "Gỡ rối", soTien: 60000, lyDo: "Rối nặng", huyAt: null }],
    };
    const wrapper = mount(LiveBookingFeesPanel, { props: { booking }, global: { plugins: [pinia] } });
    await wrapper.get('[data-testid="edit-fee-5"]').trigger("click");
    await wrapper.get('[data-testid="edit-fee-amount"]').setValue("90000");
    await wrapper.get('[data-testid="edit-fee-form"]').trigger("submit");
    await flushPromises();
    expect(api.updateFee).toHaveBeenCalledWith(
      expect.objectContaining({ feeId: 5, soTien: 90000, requestId: expect.any(String) }),
    );
    wrapper.unmount();
  });
});

describe("W1-D — InvoiceState / InvoiceLineType Vietnamese labels (AC6.2)", () => {
  let pinia;
  beforeEach(() => {
    pinia = createPinia();
    setActivePinia(pinia);
    useAuthStore().user = { maNhanVien: 1, vaiTro: "ADMIN", quyen: [] };
  });
  it("renders trangThai as Vietnamese InvoiceState label, not raw code", () => {
    const booking = {
      maDon: 10, trangThai: "IN_PROGRESS",
      thuCung: [{ maChiTietDon: 1, tenThuCung: "Milo", trangThai: "READY" }],
      hoaDon: { maHoaDon: 88, soHoaDon: "HD-088", trangThai: "UNPAID", tongTien: 100000, cocKhauTru: 0, conPhaiTra: 100000, qr: null, dongTien: [] },
    };
    const wrapper = mount(LiveSpaInvoice, { props: { booking }, global: { plugins: [pinia] } });
    expect(wrapper.text()).toContain("Chờ thanh toán");
    expect(wrapper.text()).not.toMatch(/UNPAID|REVOKED/);
    wrapper.unmount();
  });

  it("renders InvoiceLineType loaiKhoan as Vietnamese label, not raw code", () => {
    const booking = {
      maDon: 10, trangThai: "IN_PROGRESS", thuCung: [],
      hoaDon: {
        maHoaDon: 88, soHoaDon: "HD-088", trangThai: "UNPAID", tongTien: 500000, cocKhauTru: 0, conPhaiTra: 500000, qr: null,
        dongTien: [
          { maDongHoaDon: 1, loaiKhoan: "HOTEL", tenPet: "Milo", tenKhoan: "Hotel", soLuong: 1, donGia: 200000, thanhTien: 200000 },
          { maDongHoaDon: 2, loaiKhoan: "PHU_PHI", tenPet: "Milo", tenKhoan: "Phụ phí", soLuong: 1, donGia: 50000, thanhTien: 50000 },
          { maDongHoaDon: 3, loaiKhoan: "SPA", tenPet: "Milo", tenKhoan: "Tắm", soLuong: 1, donGia: 250000, thanhTien: 250000 },
        ],
      },
    };
    const wrapper = mount(LiveSpaInvoice, { props: { booking }, global: { plugins: [pinia] } });
    expect(wrapper.text()).toContain("Lưu trú Hotel");
    expect(wrapper.text()).not.toContain("HOTEL");
    expect(wrapper.text()).toContain("Phụ phí");
    expect(wrapper.text()).not.toContain("PHU_PHI");
    expect(wrapper.text()).toContain("Dịch vụ Spa");
    wrapper.unmount();
  });
  it.each([
    ["PENDING", false], ["CONFIRMED", true], ["IN_PROGRESS", true], ["COMPLETED", false], ["CANCELLED", false],
  ])("offers the create-fee form only when the backend accepts it (status %s)", (trangThai, shown) => {
    const booking = { maDon: 12, trangThai, thuCung: [{ maChiTietDon: 1, tenThuCung: "Milo", trangThai: "WAITING" }], phuPhi: [], hoaDon: null };
    const wrapper = mount(LiveBookingFeesPanel, { props: { booking }, global: { plugins: [pinia] } });
    expect(wrapper.find('[data-testid="create-fee-form"]').exists()).toBe(shown);
    wrapper.unmount();
  });
});
