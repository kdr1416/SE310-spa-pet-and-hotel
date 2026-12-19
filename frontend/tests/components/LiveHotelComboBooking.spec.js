// @vitest-environment jsdom
import { mount, flushPromises } from "@vue/test-utils";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { estimatePet } from "@/utils/pricing";

const api = vi.hoisted(() => ({
  catalog: vi.fn(),
  getBookingOptions: vi.fn(),
  callOperation: vi.fn(),
  createCustomerBooking: vi.fn(),
  createInternalBooking: vi.fn(),
  lookupCustomer: vi.fn(),
}));
vi.mock("@/services/api/catalogService", () => ({ catalogService: api }));
vi.mock("@/services/api/operationClient", () => ({ callOperation: api.callOperation }));
vi.mock("@/services/api/bookingService", () => ({
  createCustomerBooking: api.createCustomerBooking,
  bookingService: {
    createInternalBooking: api.createInternalBooking,
    lookupCustomer: api.lookupCustomer,
  },
}));

import LiveSpaBookingForm from "@/components/booking/LiveSpaBookingForm.vue";

const sampleCatalog = {
  services: [
    { id: 8, tenDichVu: "Tắm", isActive: true, loaiDichVu: "SPA_BASIC", thoiLuongPhut: 45, bangGia: [{ maSize: "S", donGia: 150000 }] },
    { id: 9, tenDichVu: "Vệ sinh tai", isActive: true, loaiDichVu: "SPA_BASIC", thoiLuongPhut: 15, bangGia: [{ maSize: "S", donGia: 50000 }] },
  ],
  combos: [
    {
      id: 3,
      tenCombo: "Combo Tắm + Cắt",
      isActive: true,
      thanhPhan: [{ maDichVu: 8, tenDichVu: "Tắm", thoiLuongPhut: 45 }],
      bangGia: [{ maSize: "S", donGia: 300000 }],
    },
  ],
  rooms: [{ id: 2, tenPhong: "VIP", isActive: true, giaTheoNgay: 200000 }],
  khoangSize: [{ maSize: "S", tuKg: 0, denKg: 5 }],
  chinhSachCoc: { yeuCauCocHotel: true, tyLe: 0.30 },
};

describe("LiveSpaBookingForm — Hotel/Combo & Counter Booking (Cụm 1)", () => {
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ["Date", "setTimeout", "clearTimeout"] });
    vi.setSystemTime(new Date("2035-01-01T01:00:00Z"));
    vi.resetAllMocks();
    api.catalog.mockResolvedValue({ success: true, data: sampleCatalog });
    api.getBookingOptions.mockImplementation(async ({ ngay }) => ({
      success: true,
      data: {
        ngay,
        ca: [{ maCa: 1, maKhungGio: 701, tenCa: "Sáng", gioBatDau: "09:00:00", gioKetThuc: "12:00:00", moNhanKhach: true }],
      },
    }));
    api.callOperation.mockResolvedValue({ success: true, data: { coTheDat: true, slotConLai: 4, phutConLai: 180 } });
    api.createCustomerBooking.mockResolvedValue({ success: true, data: { trackingCode: "HOTL1234" } });
    api.createInternalBooking.mockResolvedValue({ success: true, data: { trackingCode: "CNTR5678" } });
  });

  afterEach(() => vi.useRealTimers());

  it("submits Hotel + Combo with maLoaiPhong, maCombo, ngayTra and displays 30% deposit estimate", async () => {
    const wrapper = mount(LiveSpaBookingForm);
    await flushPromises();

    await wrapper.get('[data-testid="name"]').setValue("Lan");
    await wrapper.get('[data-testid="phone"]').setValue("0912345678");
    await wrapper.get('[data-testid="email"]').setValue("lan@test.vn");
    await wrapper.get('[data-testid="pet-name"]').setValue("Milo");
    await wrapper.get('[data-testid="weight"]').setValue("4");
    await wrapper.get('[data-testid="combo-card-3"]').trigger("click");
    await wrapper.get('[data-testid="room-card-2"]').trigger("click");
    await wrapper.get('[data-testid="slot-2035-01-01-1"]').trigger("click");
    await wrapper.get('[data-testid="checkout-2035-01-03"]').trigger("click");

    expect(wrapper.get('[data-testid="deposit-estimate"]').text()).toContain("30%");

    await vi.advanceTimersByTimeAsync(250);
    await flushPromises();
    expect(api.callOperation).toHaveBeenCalledWith(
      "checkAvailability",
      expect.objectContaining({
        maKhungGio: 701,
        ngayTra: "2035-01-03",
        thuCung: [
          expect.objectContaining({
            maLoaiPhong: 2,
            dichVu: [{ maCombo: 3, maKhungGio: 701 }],
          }),
        ],
      }),
      true,
    );

    await wrapper.get("form").trigger("submit");
    await flushPromises();
    expect(api.createCustomerBooking).toHaveBeenCalledTimes(1);
    expect(api.createInternalBooking).not.toHaveBeenCalled();
  });

  it("combo plus outside service", async () => {
    const wrapper = mount(LiveSpaBookingForm);
    await flushPromises();

    await wrapper.get('[data-testid="pet-name"]').setValue("Milo");
    await wrapper.get('[data-testid="weight"]').setValue("4");
    await wrapper.get('[data-testid="combo-card-3"]').trigger("click");
    await wrapper.get('[data-testid="service-card-9"]').trigger("click");
    await wrapper.get('[data-testid="slot-2035-01-01-1"]').trigger("click");

    const coveredCard = wrapper.get('[data-testid="service-card-8"]');
    expect(coveredCard.attributes("disabled")).toBeDefined();
    expect(coveredCard.text()).toContain("Đã có trong Combo");
    expect(wrapper.text()).toContain("350.000");

    await vi.advanceTimersByTimeAsync(250);
    await flushPromises();
    expect(api.callOperation).toHaveBeenCalledWith(
      "checkAvailability",
      expect.objectContaining({
        thuCung: [
          expect.objectContaining({
            dichVu: [
              { maCombo: 3, maKhungGio: 701 },
              { maDichVu: 9, maKhungGio: 701 },
            ],
          }),
        ],
      }),
      true,
    );
  });

  it("choosing combo drops covered services", async () => {
    const wrapper = mount(LiveSpaBookingForm);
    await flushPromises();

    await wrapper.get('[data-testid="pet-name"]').setValue("Milo");
    await wrapper.get('[data-testid="weight"]').setValue("4");
    await wrapper.get('[data-testid="service-card-8"]').trigger("click");
    await wrapper.get('[data-testid="combo-card-3"]').trigger("click");
    await wrapper.get('[data-testid="slot-2035-01-01-1"]').trigger("click");

    await vi.advanceTimersByTimeAsync(250);
    await flushPromises();
    const sent = api.callOperation.mock.calls.at(-1)[1].thuCung[0].dichVu;
    expect(sent).toEqual([{ maCombo: 3, maKhungGio: 701 }]);
  });

  it("multi-select services", async () => {
    const wrapper = mount(LiveSpaBookingForm);
    await flushPromises();

    await wrapper.get('[data-testid="pet-name"]').setValue("Milo");
    await wrapper.get('[data-testid="weight"]').setValue("4");
    await wrapper.get('[data-testid="service-card-8"]').trigger("click");
    await wrapper.get('[data-testid="service-card-9"]').trigger("click");
    await wrapper.get('[data-testid="slot-2035-01-01-1"]').trigger("click");
    expect(wrapper.text()).toContain("200.000");

    await vi.advanceTimersByTimeAsync(250);
    await flushPromises();
    expect(api.callOperation.mock.calls.at(-1)[1].thuCung[0].dichVu).toEqual([
      { maDichVu: 8, maKhungGio: 701 },
      { maDichVu: 9, maKhungGio: 701 },
    ]);

    await wrapper.get('[data-testid="service-card-8"]').trigger("click");
    await vi.advanceTimersByTimeAsync(250);
    await flushPromises();
    expect(api.callOperation.mock.calls.at(-1)[1].thuCung[0].dichVu).toEqual([
      { maDichVu: 9, maKhungGio: 701 },
    ]);
  });

  it("room cards", async () => {
    const wrapper = mount(LiveSpaBookingForm);
    await flushPromises();

    expect(wrapper.get('[data-testid="room-card-none"]').attributes("aria-pressed")).toBe("true");
    await wrapper.get('[data-testid="weight"]').setValue("4");
    await wrapper.get('[data-testid="room-card-2"]').trigger("click");
    await wrapper.get('[data-testid="slot-2035-01-01-1"]').trigger("click");

    expect(wrapper.get('[data-testid="room-card-2"]').attributes("aria-pressed")).toBe("true");
    expect(wrapper.find('[data-testid="checkout-2035-01-02"]').exists()).toBe(true);

    await vi.advanceTimersByTimeAsync(250);
    await flushPromises();
    expect(api.callOperation.mock.calls.at(-1)[1].thuCung[0].maLoaiPhong).toBe(2);
  });

  it("price placeholder before weight", async () => {
    const wrapper = mount(LiveSpaBookingForm);
    await flushPromises();

    expect(wrapper.get('[data-testid="service-card-8"]').text()).toContain("Nhập cân nặng để xem giá");
    expect(wrapper.get('[data-testid="combo-card-3"]').text()).toContain("Nhập cân nặng để xem giá");
  });

  it("removes duplicate select controls", async () => {
    const wrapper = mount(LiveSpaBookingForm);
    await flushPromises();

    expect(wrapper.find('select[data-testid="service"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="combo"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="room"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="shift"]').exists()).toBe(false);
  });

  it("estimatePet keeps backward compatibility with singular serviceId and sums combo + serviceIds", () => {
    const single = estimatePet(
      { type: "SPA", serviceId: 8, weight: 4 },
      "2035-01-01",
      sampleCatalog,
    );
    expect(single.amount).toBe(150000);
    expect(single.label).toBe("Tắm");

    const combined = estimatePet(
      { type: "COMBO_SPA_HOTEL", comboId: 3, serviceIds: [9], roomId: 2, weight: 4, checkout: "2035-01-03" },
      "2035-01-01",
      sampleCatalog,
    );
    expect(combined.spa).toBe(350000);
    expect(combined.hotel).toBe(400000);
    expect(combined.amount).toBe(750000);
    expect(combined.label).toBe("Combo Tắm + Cắt + Vệ sinh tai + VIP · 2 đêm");
  });

  it("dispatches to createInternalBooking (E05) when internalMode is true", async () => {
    api.lookupCustomer.mockResolvedValue({
      success: true,
      data: [{ maKhachHang: 9, hoTen: "An", soDienThoai: "0988777666", email: "an@test.vn", thuCung: [] }],
    });
    const wrapper = mount(LiveSpaBookingForm, {
      props: {
        internalMode: true,
        initialPhone: "0988777666",
      },
    });
    await flushPromises();
    await vi.advanceTimersByTimeAsync(300);
    await flushPromises();

    await wrapper.get('[data-testid="pet-name"]').setValue("Bông");
    await wrapper.get('[data-testid="weight"]').setValue("4");
    await wrapper.get('[data-testid="service-card-8"]').trigger("click");
    await wrapper.get('[data-testid="slot-2035-01-01-1"]').trigger("click");
    await vi.advanceTimersByTimeAsync(250);
    await flushPromises();
    await wrapper.get("form").trigger("submit");
    await flushPromises();

    expect(api.createInternalBooking).toHaveBeenCalledWith(
      expect.objectContaining({ maKhachHang: 9, maKhungGio: 701 }),
    );
    expect(api.createCustomerBooking).not.toHaveBeenCalled();
  });

  it("internal mode is single column", async () => {
    const wrapper = mount(LiveSpaBookingForm, { props: { internalMode: true } });
    await flushPromises();

    const form = wrapper.get("form");
    expect(form.classes()).toContain("grid-cols-1");
    expect(form.classes()).not.toContain("lg:grid-cols-[1fr_340px]");
    expect(wrapper.get("aside").classes()).not.toContain("sticky");
  });

  it("deposit estimate hidden when server policy yeuCauCocHotel=false", async () => {
    api.catalog.mockResolvedValue({
      success: true,
      data: { ...sampleCatalog, chinhSachCoc: { yeuCauCocHotel: false, tyLe: 0.30 } },
    });
    const wrapper = mount(LiveSpaBookingForm);
    await flushPromises();

    await wrapper.get('[data-testid="name"]').setValue("Lan");
    await wrapper.get('[data-testid="phone"]').setValue("0912345678");
    await wrapper.get('[data-testid="email"]').setValue("lan@test.vn");
    await wrapper.get('[data-testid="pet-name"]').setValue("Milo");
    await wrapper.get('[data-testid="weight"]').setValue("4");
    await wrapper.get('[data-testid="combo-card-3"]').trigger("click");
    await wrapper.get('[data-testid="room-card-2"]').trigger("click");
    await wrapper.get('[data-testid="slot-2035-01-01-1"]').trigger("click");
    await wrapper.get('[data-testid="checkout-2035-01-03"]').trigger("click");

    expect(wrapper.find('[data-testid="deposit-estimate"]').exists()).toBe(false);
  });
});
