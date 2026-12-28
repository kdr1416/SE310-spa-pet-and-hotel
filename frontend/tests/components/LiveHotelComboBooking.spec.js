// @vitest-environment jsdom
import { mount, flushPromises } from "@vue/test-utils";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { estimatePet } from "@/utils/pricing";

const api = vi.hoisted(() => ({
  catalog: vi.fn(),
  getStayAvailability: vi.fn(),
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
import { next, pickReturn, pickSlot, stayResponse, toggle } from "../fixtures/stayBooking";

const cardText = (wrapper, id) => wrapper.get(`[data-testid="${id}"]`).element.closest("label").textContent;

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
    api.getStayAvailability.mockImplementation(stayResponse({ shifts: { "2035-01-01-1": { maKhungGio: 701 } } }));
    api.callOperation.mockResolvedValue({ success: true, data: { coTheDat: true, slotConLai: 4, phutConLai: 180 } });
    api.createCustomerBooking.mockResolvedValue({ success: true, data: { trackingCode: "HOTL1234" } });
    api.createInternalBooking.mockResolvedValue({ success: true, data: { trackingCode: "CNTR5678" } });
  });

  afterEach(() => vi.useRealTimers());

  it("submits Hotel + Combo with maLoaiPhong, maCombo, ngayTra and displays 30% deposit estimate", async () => {
    const wrapper = mount(LiveSpaBookingForm);
    await flushPromises();

    await pickSlot(wrapper, "2035-01-01-1");
    await pickReturn(wrapper, "2035-01-03", 1);
    await wrapper.get('[data-testid="room-more-2"]').trigger("click");

    await wrapper.get('[data-testid="name"]').setValue("Lan");
    await wrapper.get('[data-testid="phone"]').setValue("0912345678");
    await wrapper.get('[data-testid="email"]').setValue("lan@test.vn");
    await wrapper.get('[data-testid="pet-name"]').setValue("Milo");
    await wrapper.get('[data-testid="weight"]').setValue("4");
    await toggle(wrapper, "combo-card-3");
    expect(wrapper.get('[data-testid="ticket"]').text()).toContain("Cọc trước 30%");
    expect(wrapper.get('[data-testid="deposit-estimate"]').text()).toBe("210.000 đ");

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

    for (let step = 1; step <= 3; step++) await next(wrapper);
    expect(api.createCustomerBooking).toHaveBeenCalledTimes(1);
    expect(api.createInternalBooking).not.toHaveBeenCalled();
  });

  it("combo plus outside service", async () => {
    const wrapper = mount(LiveSpaBookingForm);
    await flushPromises();
    await wrapper.get('[data-testid="mode-spa"]').trigger("click");

    await wrapper.get('[data-testid="pet-name"]').setValue("Milo");
    await wrapper.get('[data-testid="weight"]').setValue("4");
    await toggle(wrapper, "combo-card-3");
    await toggle(wrapper, "service-card-9");
    await pickSlot(wrapper, "2035-01-01-1");

    const coveredCard = wrapper.get('[data-testid="service-card-8"]');
    expect(coveredCard.attributes("disabled")).toBeDefined();
    expect(cardText(wrapper, "service-card-8")).toContain("Đã có trong combo");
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
    await wrapper.get('[data-testid="mode-spa"]').trigger("click");

    await wrapper.get('[data-testid="pet-name"]').setValue("Milo");
    await wrapper.get('[data-testid="weight"]').setValue("4");
    await toggle(wrapper, "service-card-8");
    await toggle(wrapper, "combo-card-3");
    await pickSlot(wrapper, "2035-01-01-1");

    await vi.advanceTimersByTimeAsync(250);
    await flushPromises();
    const sent = api.callOperation.mock.calls.at(-1)[1].thuCung[0].dichVu;
    expect(sent).toEqual([{ maCombo: 3, maKhungGio: 701 }]);
  });

  it("multi-select services", async () => {
    const wrapper = mount(LiveSpaBookingForm);
    await flushPromises();
    await wrapper.get('[data-testid="mode-spa"]').trigger("click");

    await wrapper.get('[data-testid="pet-name"]').setValue("Milo");
    await wrapper.get('[data-testid="weight"]').setValue("4");
    await toggle(wrapper, "service-card-8");
    await toggle(wrapper, "service-card-9");
    await pickSlot(wrapper, "2035-01-01-1");
    expect(wrapper.text()).toContain("200.000");

    await vi.advanceTimersByTimeAsync(250);
    await flushPromises();
    expect(api.callOperation.mock.calls.at(-1)[1].thuCung[0].dichVu).toEqual([
      { maDichVu: 8, maKhungGio: 701 },
      { maDichVu: 9, maKhungGio: 701 },
    ]);

    await toggle(wrapper, "service-card-8");
    await vi.advanceTimersByTimeAsync(250);
    await flushPromises();
    expect(api.callOperation.mock.calls.at(-1)[1].thuCung[0].dichVu).toEqual([
      { maDichVu: 9, maKhungGio: 701 },
    ]);
  });

  it("room stepper", async () => {
    const wrapper = mount(LiveSpaBookingForm);
    await flushPromises();

    expect(wrapper.get('[data-testid="room-2"] output').text()).toBe("0");
    await wrapper.get('[data-testid="room-more-2"]').trigger("click");
    await pickSlot(wrapper, "2035-01-01-1");

    expect(wrapper.get('[data-testid="room-2"] output').text()).toBe("1");
    await pickReturn(wrapper, "2035-01-02", 1);

    await wrapper.get('[data-testid="weight"]').setValue("4");
    await vi.advanceTimersByTimeAsync(250);
    await flushPromises();
    expect(api.callOperation.mock.calls.at(-1)[1].thuCung[0].maLoaiPhong).toBe(2);
  });

  it("shows the lowest price until a weight is typed", async () => {
    const wrapper = mount(LiveSpaBookingForm);
    await flushPromises();

    expect(cardText(wrapper, "service-card-8")).toContain("từ 150.000 đ");
    expect(cardText(wrapper, "combo-card-3")).toContain("từ 300.000 đ");
    await wrapper.get('[data-testid="weight"]').setValue("4");
    expect(cardText(wrapper, "service-card-8")).toContain("150.000 đ");
    expect(cardText(wrapper, "service-card-8")).not.toContain("từ");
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

    await wrapper.get('[data-testid="mode-spa"]').trigger("click");
    await wrapper.get('[data-testid="pet-name"]').setValue("Bông");
    await wrapper.get('[data-testid="weight"]').setValue("4");
    await toggle(wrapper, "service-card-8");
    await pickSlot(wrapper, "2035-01-01-1");
    await vi.advanceTimersByTimeAsync(250);
    await flushPromises();
    for (let step = 1; step <= 3; step++) await next(wrapper);

    expect(api.createInternalBooking).toHaveBeenCalledWith(
      expect.objectContaining({ maKhachHang: 9, maKhungGio: 701 }),
    );
    expect(api.createCustomerBooking).not.toHaveBeenCalled();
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
    await toggle(wrapper, "combo-card-3");
    await pickSlot(wrapper, "2035-01-01-1");
    await pickReturn(wrapper, "2035-01-03", 1);
    await wrapper.get('[data-testid="room-more-2"]').trigger("click");

    expect(wrapper.find('[data-testid="deposit-estimate"]').exists()).toBe(false);
  });
});
