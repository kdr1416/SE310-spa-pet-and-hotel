// @vitest-environment jsdom
import { mount, flushPromises } from "@vue/test-utils";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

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

const customerA = {
  maKhachHang: 7,
  hoTen: "Nguyễn Lan",
  soDienThoai: "0912345678",
  email: "lan@test.vn",
  thuCung: [
    { maThuCung: 11, tenThuCung: "Milo", loaiPet: "CHO", canNang: 4.2, ghiChuDiUng: "Không" },
    { maThuCung: 12, tenThuCung: "Mun", loaiPet: "MEO", canNang: 3.1, ghiChuDiUng: "" },
  ],
};

const customerB = {
  maKhachHang: 8,
  hoTen: "Trần Bình",
  soDienThoai: "0987654321",
  email: "binh@test.vn",
  thuCung: [{ maThuCung: 21, tenThuCung: "Bông", loaiPet: "CHO", canNang: 6.5 }],
};

describe("LiveSpaBookingForm — Counter Customer Pet Suggestions (Task 6)", () => {
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ["Date", "setTimeout", "clearTimeout"] });
    vi.setSystemTime(new Date("2035-01-01T01:00:00Z"));
    vi.resetAllMocks();
    api.catalog.mockResolvedValue({
      success: true,
      data: {
        services: [{ id: 8, tenDichVu: "Tắm", isActive: true, loaiDichVu: "SPA_BASIC", thoiLuongPhut: 45, bangGia: [{ maSize: "S", donGia: 150000 }] }],
        combos: [],
        rooms: [],
        khoangSize: [{ maSize: "S", tuKg: 0, denKg: 10 }],
      },
    });
    api.getBookingOptions.mockImplementation(async ({ ngay }) => ({
      success: true,
      data: {
        ngay,
        ca: [{ maCa: 1, maKhungGio: 701, tenCa: "Sáng", gioBatDau: "09:00:00", gioKetThuc: "12:00:00", moNhanKhach: true }],
      },
    }));
    api.callOperation.mockResolvedValue({ success: true, data: { coTheDat: true, slotConLai: 4, phutConLai: 180 } });
    api.createInternalBooking.mockResolvedValue({ success: true, data: { trackingCode: "CNTR0001" } });
    api.lookupCustomer.mockResolvedValue({ success: true, data: [customerA] });
  });

  afterEach(() => vi.useRealTimers());

  it("does not look up before 10 digits", async () => {
    const wrapper = mount(LiveSpaBookingForm, { props: { internalMode: true } });
    await flushPromises();

    await wrapper.get('[data-testid="phone"]').setValue("091234567");
    await vi.advanceTimersByTimeAsync(400);
    await flushPromises();
    expect(api.lookupCustomer).not.toHaveBeenCalled();

    await wrapper.get('[data-testid="phone"]').setValue("0912345678");
    await vi.advanceTimersByTimeAsync(300);
    await flushPromises();
    expect(api.lookupCustomer).toHaveBeenCalledTimes(1);
    expect(api.lookupCustomer).toHaveBeenCalledWith({ soDienThoai: "0912345678" });
  });

  it("ignores late lookup for a previous phone", async () => {
    let resolveA;
    api.lookupCustomer
      .mockImplementationOnce(() => new Promise((resolve) => { resolveA = resolve; }))
      .mockResolvedValueOnce({ success: true, data: [customerB] });

    const wrapper = mount(LiveSpaBookingForm, { props: { internalMode: true } });
    await flushPromises();

    await wrapper.get('[data-testid="phone"]').setValue("0912345678");
    await vi.advanceTimersByTimeAsync(300);

    await wrapper.get('[data-testid="phone"]').setValue("0987654321");
    await vi.advanceTimersByTimeAsync(300);
    await flushPromises();
    expect(wrapper.get('[data-testid="name"]').element.value).toBe("Trần Bình");

    resolveA({ success: true, data: [customerA] });
    await flushPromises();
    expect(wrapper.get('[data-testid="name"]').element.value).toBe("Trần Bình");
  });

  it("one customer fills contact and shows pet chips", async () => {
    const wrapper = mount(LiveSpaBookingForm, { props: { internalMode: true } });
    await flushPromises();

    await wrapper.get('[data-testid="phone"]').setValue("0912345678");
    await vi.advanceTimersByTimeAsync(300);
    await flushPromises();

    expect(wrapper.get('[data-testid="name"]').element.value).toBe("Nguyễn Lan");
    expect(wrapper.get('[data-testid="email"]').element.value).toBe("lan@test.vn");
    expect(wrapper.get('[data-testid="pet-suggestion-11"]').text()).toContain("Milo · Chó");
  });

  it("suggested pet is read-only with empty weight", async () => {
    const wrapper = mount(LiveSpaBookingForm, { props: { internalMode: true } });
    await flushPromises();

    await wrapper.get('[data-testid="phone"]').setValue("0912345678");
    await vi.advanceTimersByTimeAsync(300);
    await flushPromises();

    await wrapper.get('[data-testid="pet-suggestion-11"]').trigger("click");
    expect(wrapper.text()).toContain("Milo · Chó · Hồ sơ đã lưu");
    expect(wrapper.find('[data-testid="pet-name"]').exists()).toBe(false);
    const weightInput = wrapper.get('[data-testid="weight"]');
    expect(weightInput.element.value).toBe("");
    expect(weightInput.attributes("placeholder")).toBe("Lần trước: 4.2 kg");
  });

  it("blocks submit until suggested pet weight entered", async () => {
    const wrapper = mount(LiveSpaBookingForm, { props: { internalMode: true } });
    await flushPromises();

    await wrapper.get('[data-testid="phone"]').setValue("0912345678");
    await vi.advanceTimersByTimeAsync(300);
    await flushPromises();

    await wrapper.get('[data-testid="pet-suggestion-11"]').trigger("click");
    await wrapper.get('[data-testid="service-card-8"]').trigger("click");
    await wrapper.get('[data-testid="slot-2035-01-01-1"]').trigger("click");
    await vi.advanceTimersByTimeAsync(300);
    await flushPromises();

    await wrapper.get("form").trigger("submit");
    await flushPromises();

    expect(api.callOperation).not.toHaveBeenCalled();
    expect(api.createInternalBooking).not.toHaveBeenCalled();
    expect(wrapper.get('[data-testid="weight"]').attributes("aria-invalid")).toBe("true");
  });

  it("existing pet payload", async () => {
    const wrapper = mount(LiveSpaBookingForm, { props: { internalMode: true } });
    await flushPromises();

    await wrapper.get('[data-testid="phone"]').setValue("0912345678");
    await vi.advanceTimersByTimeAsync(300);
    await flushPromises();

    await wrapper.get('[data-testid="pet-suggestion-11"]').trigger("click");
    await wrapper.get('[data-testid="weight"]').setValue("5");
    await wrapper.get('[data-testid="service-card-8"]').trigger("click");
    await wrapper.get('[data-testid="slot-2035-01-01-1"]').trigger("click");
    await vi.advanceTimersByTimeAsync(250);
    await flushPromises();

    await wrapper.get("form").trigger("submit");
    await flushPromises();

    expect(api.createInternalBooking).toHaveBeenCalledTimes(1);
    const payload = api.createInternalBooking.mock.calls[0][0];
    expect(payload.maKhachHang).toBe(7);
    expect(payload.thuCung[0]).toMatchObject({ maThuCung: 11, canNangKhaiBao: 5 });
    expect(payload.thuCung[0]).not.toHaveProperty("tenThuCung");
    expect(payload.thuCung[0]).not.toHaveProperty("loaiPet");
  });

  it("multiple customers require a choice", async () => {
    api.lookupCustomer.mockResolvedValue({ success: true, data: [customerA, customerB] });
    const wrapper = mount(LiveSpaBookingForm, { props: { internalMode: true } });
    await flushPromises();

    await wrapper.get('[data-testid="phone"]').setValue("0912345678");
    await vi.advanceTimersByTimeAsync(300);
    await flushPromises();

    expect(wrapper.find('[data-testid^="pet-suggestion-"]').exists()).toBe(false);
    await wrapper.get('[data-testid="pick-customer-8"]').trigger("click");
    expect(wrapper.find('[data-testid="pet-suggestion-21"]').exists()).toBe(true);
  });

  it("no customer shows new-customer hint", async () => {
    api.lookupCustomer.mockResolvedValue({ success: true, data: [] });
    const wrapper = mount(LiveSpaBookingForm, { props: { internalMode: true } });
    await flushPromises();

    await wrapper.get('[data-testid="phone"]').setValue("0900000000");
    await vi.advanceTimersByTimeAsync(300);
    await flushPromises();

    expect(wrapper.text()).toContain("Khách mới — nhập họ tên và email");
    await wrapper.get('[data-testid="name"]').setValue("Khách Mới");
    await wrapper.get('[data-testid="email"]').setValue("moi@test.vn");
    await wrapper.get('[data-testid="pet-name"]').setValue("Cún");
    await wrapper.get('[data-testid="weight"]').setValue("4");
    await wrapper.get('[data-testid="service-card-8"]').trigger("click");
    await wrapper.get('[data-testid="slot-2035-01-01-1"]').trigger("click");
    await vi.advanceTimersByTimeAsync(250);
    await flushPromises();

    await wrapper.get("form").trigger("submit");
    await flushPromises();
    expect(api.createInternalBooking.mock.calls[0][0].maKhachHang).toBeUndefined();
  });

  it("changing phone removes previous owner pets", async () => {
    const wrapper = mount(LiveSpaBookingForm, { props: { internalMode: true } });
    await flushPromises();

    await wrapper.get('[data-testid="phone"]').setValue("0912345678");
    await vi.advanceTimersByTimeAsync(300);
    await flushPromises();

    await wrapper.get('[data-testid="pet-suggestion-11"]').trigger("click");
    expect(wrapper.text()).toContain("Milo · Chó · Hồ sơ đã lưu");

    api.lookupCustomer.mockResolvedValueOnce({ success: true, data: [] });
    await wrapper.get('[data-testid="phone"]').setValue("0999999999");
    await flushPromises();

    expect(wrapper.text()).not.toContain("Milo · Chó · Hồ sơ đã lưu");
    expect(wrapper.find('[data-testid="pet-name"]').exists()).toBe(true);
  });

  it("lookup error falls back to new customer", async () => {
    api.lookupCustomer.mockRejectedValueOnce(new Error("Lỗi tra cứu"));
    const wrapper = mount(LiveSpaBookingForm, { props: { internalMode: true } });
    await flushPromises();

    await wrapper.get('[data-testid="phone"]').setValue("0912345678");
    await vi.advanceTimersByTimeAsync(300);
    await flushPromises();

    expect(wrapper.text()).toContain("Lỗi tra cứu");
    expect(wrapper.get('[data-testid="name"]').attributes("disabled")).toBeUndefined();
  });

  it("public mode never calls lookup", async () => {
    const wrapper = mount(LiveSpaBookingForm, { props: { internalMode: false } });
    await flushPromises();

    await wrapper.get('[data-testid="phone"]').setValue("0912345678");
    await vi.advanceTimersByTimeAsync(400);
    await flushPromises();

    expect(api.lookupCustomer).not.toHaveBeenCalled();
  });
});

describe("LiveSpaBookingForm — remove suggested pet confirmation (T11)", () => {
  const DialogStub = { props: ["visible", "header"], emits: ["update:visible"], template: '<section v-if="visible" role="dialog" :aria-label="header"><slot /><slot name="footer" /></section>' };
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ["Date", "setTimeout", "clearTimeout"] });
    vi.setSystemTime(new Date("2035-01-01T01:00:00Z"));
    vi.resetAllMocks();
    api.catalog.mockResolvedValue({ success: true, data: { services: [{ id: 8, tenDichVu: "Tắm", isActive: true, loaiDichVu: "SPA_BASIC", thoiLuongPhut: 45, bangGia: [] }], combos: [], rooms: [], khoangSize: [] } });
    api.getBookingOptions.mockResolvedValue({ success: true, data: { ngay: "2035-01-01", ca: [] } });
    api.lookupCustomer.mockResolvedValue({ success: true, data: [customerA] });
  });
  afterEach(() => vi.useRealTimers());

  async function withSelectedMilo() {
    const confirmSpy = vi.spyOn(window, "confirm").mockReturnValue(true);
    const wrapper = mount(LiveSpaBookingForm, { props: { internalMode: true }, global: { stubs: { Dialog: DialogStub } } });
    await flushPromises();
    await wrapper.get('[data-testid="phone"]').setValue("0912345678");
    await vi.advanceTimersByTimeAsync(300);
    await flushPromises();
    await wrapper.get('[data-testid="pet-suggestion-11"]').trigger("click");
    await wrapper.get('[data-testid="service-card-8"]').trigger("click");
    await wrapper.get('[data-testid="pet-suggestion-11"]').trigger("click");
    return { wrapper, confirmSpy };
  }

  it("asks with an in-app dialog instead of window.confirm and keeps the pet on cancel", async () => {
    const { wrapper, confirmSpy } = await withSelectedMilo();
    expect(confirmSpy).toHaveBeenCalledTimes(0);
    const dialog = wrapper.get('[data-testid="remove-pet-dialog"]');
    expect(dialog.text()).toContain("Milo");
    await dialog.get('[data-testid="remove-pet-cancel"]').trigger("click");
    expect(wrapper.find('[data-testid="remove-pet-dialog"]').exists()).toBe(false);
    expect(wrapper.text()).toContain("Milo · Chó · Hồ sơ đã lưu");
    confirmSpy.mockRestore();
  });

  it("W2-R02 untouched suggested pet leaves at once; one with a weight asks first", async () => {
    const wrapper = mount(LiveSpaBookingForm, { props: { internalMode: true }, global: { stubs: { Dialog: DialogStub } } });
    await flushPromises();
    await wrapper.get('[data-testid="phone"]').setValue("0912345678");
    await vi.advanceTimersByTimeAsync(300);
    await flushPromises();
    await wrapper.get('[data-testid="pet-suggestion-11"]').trigger("click");
    await wrapper.get('[data-testid="pet-suggestion-11"]').trigger("click");
    expect(wrapper.find('[data-testid="remove-pet-dialog"]').exists()).toBe(false);
    expect(wrapper.text()).not.toContain("Milo · Chó · Hồ sơ đã lưu");

    await wrapper.get('[data-testid="pet-suggestion-11"]').trigger("click");
    await wrapper.get('[data-testid="weight"]').setValue("4");
    await wrapper.get('[data-testid="pet-suggestion-11"]').trigger("click");
    expect(wrapper.get('[data-testid="remove-pet-dialog"]').text()).toContain("Milo");
  });

  it.each([
    ["an allergy note", async (w) => w.get('input[maxlength="1000"]').setValue("Dị ứng phấn hoa")],
    ["a vaccination photo", async (w) => {
      const input = w.get('[data-testid="vaccination-upload"] input[type="file"]');
      Object.defineProperty(input.element, "files", { value: [new File(["x"], "tiem.png", { type: "image/png" })] });
      await input.trigger("change");
    }],
  ])("W2-R06 picking a saved profile keeps a first pet that only has %s", async (_, fill) => {
    const wrapper = mount(LiveSpaBookingForm, { props: { internalMode: true } });
    await flushPromises();
    await fill(wrapper);
    await wrapper.get('[data-testid="phone"]').setValue("0912345678");
    await vi.advanceTimersByTimeAsync(300);
    await flushPromises();
    await wrapper.get('[data-testid="pet-suggestion-11"]').trigger("click");
    expect(wrapper.findAll('input[maxlength="1000"]')).toHaveLength(2);
    expect(wrapper.text()).toContain("Milo · Chó · Hồ sơ đã lưu");
  });

  it("W2-R06 a fully blank first pet is still replaced by the saved profile", async () => {
    const wrapper = mount(LiveSpaBookingForm, { props: { internalMode: true } });
    await flushPromises();
    await wrapper.get('[data-testid="phone"]').setValue("0912345678");
    await vi.advanceTimersByTimeAsync(300);
    await flushPromises();
    await wrapper.get('[data-testid="pet-suggestion-11"]').trigger("click");
    expect(wrapper.findAll('input[maxlength="1000"]')).toHaveLength(1);
    expect(wrapper.text()).toContain("Milo · Chó · Hồ sơ đã lưu");
  });

  it("removes the pet after confirming in the dialog", async () => {
    const { wrapper, confirmSpy } = await withSelectedMilo();
    await wrapper.get('[data-testid="remove-pet-confirm"]').trigger("click");
    expect(wrapper.text()).not.toContain("Milo · Chó · Hồ sơ đã lưu");
    expect(confirmSpy).toHaveBeenCalledTimes(0);
    confirmSpy.mockRestore();
  });
});
