// @vitest-environment jsdom
import { mount, flushPromises } from "@vue/test-utils";
import { beforeEach, afterEach, expect, it, vi } from "vitest";

const api = vi.hoisted(() => ({
  catalog: vi.fn(),
  getBookingOptions: vi.fn(),
  callOperation: vi.fn(),
  createCustomerBooking: vi.fn(),
}));
vi.mock("../../src/services/api/catalogService", () => ({ catalogService: api }));
vi.mock("../../src/services/api/operationClient", () => ({ callOperation: api.callOperation }));
vi.mock("../../src/services/api/bookingService", () => ({ createCustomerBooking: api.createCustomerBooking }));

import LiveSpaBookingForm from "../../src/components/booking/LiveSpaBookingForm.vue";

beforeEach(() => {
  vi.useFakeTimers({ toFake: ["Date", "setTimeout", "clearTimeout"] });
  vi.setSystemTime(new Date("2035-01-01T01:00:00Z"));
  vi.resetAllMocks();
  api.catalog.mockResolvedValue({
    success: true,
    data: {
      services: [{ id: 8, tenDichVu: "Tắm", isActive: true, loaiDichVu: "SPA_BASIC", thoiLuongPhut: 60, bangGia: [] }],
      khoangSize: [],
      combos: [],
      rooms: [{ id: 2, tenPhong: "VIP", isActive: true, giaTheoNgay: 200000 }],
    },
  });
  api.getBookingOptions.mockImplementation(async ({ ngay }) => ({
    success: true,
    data: {
      ngay,
      ca: [
        { maCa: 1, maKhungGio: ngay === "2035-01-01" ? 701 : 899, tenCa: "Sáng", gioBatDau: "09:00:00", gioKetThuc: "12:00:00", moNhanKhach: true },
        { maCa: 2, maKhungGio: null, tenCa: "Chiều", gioBatDau: "13:00:00", gioKetThuc: "17:00:00", moNhanKhach: false },
      ],
    },
  }));
  api.callOperation.mockResolvedValue({ success: true, data: { coTheDat: true, slotConLai: 4, phutConLai: 180 } });
  api.createCustomerBooking.mockResolvedValue({ success: true, data: { trackingCode: "ABCD1234", tongTamTinh: 100, emailDelivery: "FAILED" } });
});

afterEach(() => vi.useRealTimers());

async function fill(wrapper, slotTestId = "slot-2035-01-01-1") {
  await flushPromises();
  for (const [field, value] of Object.entries({ name: "Lan", phone: "0912345678", email: "lan@example.test", "pet-name": "Milo", weight: "4" }))
    await wrapper.get(`[data-testid="${field}"]`).setValue(value);
  await wrapper.get('[data-testid="service-card-8"]').trigger("click");
  await wrapper.get(`[data-testid="${slotTestId}"]`).trigger("click");
}

it("uses real day-specific slots for every service and preserves tracking after email failure", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await fill(wrapper, "slot-2035-01-02-1");
  expect(wrapper.text()).toContain("Chưa có giá");
  expect(wrapper.get('[data-testid="slot-2035-01-02-2"]').attributes("disabled")).toBeDefined();

  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();
  expect(api.callOperation).toHaveBeenCalledWith(
    "checkAvailability",
    expect.objectContaining({
      maKhungGio: 899,
      ngayTra: "2035-01-02",
      thuCung: [expect.objectContaining({ dichVu: [{ maDichVu: 8, maKhungGio: 899 }] })],
    }),
    true,
  );

  await wrapper.get("form").trigger("submit");
  await flushPromises();
  expect(api.createCustomerBooking).toHaveBeenCalledWith(
    expect.objectContaining({ maKhungGio: 899, ngayTra: "2035-01-02", requestId: expect.any(String) }),
  );
  expect(wrapper.emitted("created")[0][0].trackingCode).toBe("ABCD1234");
});

it("auto-checks once after debounce", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await fill(wrapper);
  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();
  api.callOperation.mockClear();

  await wrapper.get('[data-testid="weight"]').setValue("5");
  await vi.advanceTimersByTimeAsync(100);
  await wrapper.get('[data-testid="weight"]').setValue("6");
  await vi.advanceTimersByTimeAsync(100);
  await wrapper.get('[data-testid="weight"]').setValue("7");
  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();

  expect(api.callOperation).toHaveBeenCalledTimes(1);
});

it("discards stale auto-check result", async () => {
  let resolveFirst;
  api.callOperation
    .mockImplementationOnce(() => new Promise((resolve) => { resolveFirst = resolve; }))
    .mockResolvedValueOnce({ success: true, data: { coTheDat: true, slotConLai: 3, phutConLai: 120 } });

  const wrapper = mount(LiveSpaBookingForm);
  await fill(wrapper);
  await vi.advanceTimersByTimeAsync(250);

  await wrapper.get('[data-testid="weight"]').setValue("6");
  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();

  resolveFirst({ success: true, data: { coTheDat: false, lyDo: "Hết chỗ cũ" } });
  await flushPromises();

  expect(wrapper.get('[data-testid="capacity-summary"]').text()).toContain("Còn");
  expect(wrapper.text()).not.toContain("Hết chỗ cũ");
});

it("submit waits for pending check instead of erroring", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await fill(wrapper);
  expect(wrapper.get('button[type="submit"]').attributes("disabled")).toBeDefined();
  await wrapper.get("form").trigger("submit");
  await flushPromises();
  expect(wrapper.text()).not.toContain("Kiểm tra lại chỗ");
  expect(api.createCustomerBooking).not.toHaveBeenCalled();
});

it("blocks submit when minutes exceed", async () => {
  api.callOperation.mockResolvedValue({ success: true, data: { coTheDat: true, slotConLai: 2, phutConLai: 30 } });
  const wrapper = mount(LiveSpaBookingForm);
  await fill(wrapper);
  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();

  expect(wrapper.text()).toContain("cần 60 phút, ca chỉ còn 30 phút");
  expect(wrapper.get('button[type="submit"]').attributes("disabled")).toBeDefined();
});

it("shows real room names and VN dates", async () => {
  api.callOperation.mockResolvedValue({
    success: true,
    data: {
      coTheDat: false,
      lyDo: "Hết phòng",
      slotConLai: 2,
      phutConLai: 120,
      phong: [{ maLoaiPhong: 2, ngay: "2035-01-02", suatConLai: 0 }],
    },
  });
  const wrapper = mount(LiveSpaBookingForm);
  await fill(wrapper, "slot-2035-01-02-1");
  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();

  expect(wrapper.text()).toContain("VIP · Đêm 02/01: Hết phòng");
  expect(wrapper.text()).not.toContain("Phòng #2");
});

it("retains the command on uncertain retry", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await fill(wrapper);
  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();

  api.createCustomerBooking.mockRejectedValueOnce({ message: "Mất kết nối", errorCode: "TEMPORARY_FAILURE" });
  await wrapper.get("form").trigger("submit");
  await flushPromises();
  const first = api.createCustomerBooking.mock.calls[0][0];

  await wrapper.get("form").trigger("submit");
  await flushPromises();
  expect(api.createCustomerBooking.mock.calls[1][0].requestId).toBe(first.requestId);
});

it("keeps vaccine File ownership and rejects invalid uploads visibly", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await fill(wrapper);
  const input = wrapper.get('input[type="file"]');
  const file = new File(["image"], "vaccine.jpg", { type: "image/jpeg" });
  Object.defineProperty(input.element, "files", { value: [file], configurable: true });
  await input.trigger("change");

  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();
  await wrapper.get("form").trigger("submit");
  await flushPromises();
  expect(api.createCustomerBooking.mock.calls[0][0].thuCung[0].vaccinationFile).toBe(file);

  Object.defineProperty(input.element, "files", { value: [new File(["bad"], "bad.txt", { type: "text/plain" })], configurable: true });
  await input.trigger("change");
  await flushPromises();
  expect(wrapper.get('[role="alert"]').text()).toContain("JPEG/PNG/WebP");
});

it("unlocks input and refreshes the slot day when an uncertain retry resolves as CAPACITY_EXCEEDED", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await fill(wrapper);
  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();
  api.getBookingOptions.mockClear();

  api.createCustomerBooking
    .mockRejectedValueOnce({ message: "Mất kết nối" })
    .mockRejectedValueOnce({ errorCode: "CAPACITY_EXCEEDED", message: "Hết chỗ" });
  await wrapper.get("form").trigger("submit");
  await flushPromises();
  await wrapper.get("form").trigger("submit");
  await flushPromises();

  expect(wrapper.get('[data-testid="name"]').element.closest("fieldset").disabled).toBe(false);
  expect(api.getBookingOptions).toHaveBeenCalledWith({ ngay: "2035-01-01" });
  expect(wrapper.get('[data-testid="slot-2035-01-01-1"]').attributes("aria-pressed")).toBe("true");
});

it("inline contact validation on blur", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await flushPromises();

  const phoneInput = wrapper.get('[data-testid="phone"]');
  await phoneInput.setValue("09123");
  await phoneInput.trigger("blur");
  expect(phoneInput.attributes("aria-invalid")).toBe("true");
  const phoneErrId = phoneInput.attributes("aria-describedby");
  expect(phoneErrId).toBeTruthy();
  expect(wrapper.get(`#${phoneErrId}`).text()).toContain("10 chữ số");

  const emailInput = wrapper.get('[data-testid="email"]');
  await emailInput.setValue("invalid-email");
  await emailInput.trigger("blur");
  expect(emailInput.attributes("aria-invalid")).toBe("true");
  const emailErrId = emailInput.attributes("aria-describedby");
  expect(emailErrId).toBeTruthy();
  expect(wrapper.get(`#${emailErrId}`).text()).toContain("Email chưa đúng định dạng");
});

it("preserves input after failed submit", async () => {
  api.createCustomerBooking.mockRejectedValueOnce({
    errorCode: "VALIDATION_FAILED",
    message: "Dữ liệu không hợp lệ",
  });
  const wrapper = mount(LiveSpaBookingForm, { attachTo: document.body });
  await fill(wrapper);
  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();

  await wrapper.get("form").trigger("submit");
  await flushPromises();

  expect(wrapper.get('[data-testid="name"]').element.value).toBe("Lan");
  expect(wrapper.get('[data-testid="phone"]').element.value).toBe("0912345678");
  expect(wrapper.get('[data-testid="weight"]').element.value).toBe("4");
  expect(document.activeElement?.getAttribute("role")).toBe("alert");
  wrapper.unmount();
});

it("submit form trống hiển thị summary tiếng Việt và không gọi API", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await flushPromises();
  await wrapper.get("form").trigger("submit");
  await flushPromises();
  expect(wrapper.find('[role=alert]').exists()).toBe(true);
  expect(wrapper.text()).toContain("Nhập tên thú cưng");
  expect(wrapper.text()).toContain("Nhập cân nặng");
  expect(wrapper.text()).toContain("Chọn ngày");
  expect(wrapper.text()).toContain("Nhập số điện thoại");
  expect(api.createCustomerBooking).toHaveBeenCalledTimes(0);
});

it("cân nặng 0 có lỗi inline gắn aria-describedby", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await flushPromises();
  await wrapper.get('[data-testid="weight"]').setValue("0");
  await wrapper.get("form").trigger("submit");
  await flushPromises();
  const weightInput = wrapper.get('[data-testid="weight"]');
  const describedBy = weightInput.attributes("aria-describedby");
  expect(describedBy).toBeTruthy();
  expect(wrapper.get(`#${describedBy}`).text()).toContain("Cân nặng phải lớn hơn 0");
});

it("internalMode không đòi thông tin liên hệ", async () => {
  const wrapper = mount(LiveSpaBookingForm, { props: { internalMode: true } });
  await flushPromises();
  await wrapper.get("form").trigger("submit");
  await flushPromises();
  expect(wrapper.text()).not.toContain("số điện thoại");
});

it("legend không có số thứ tự sai", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await flushPromises();
  await wrapper.get("button[type=button]").trigger("click");
  expect(wrapper.text()).not.toMatch(/1\. Thú cưng 2/);
});

it("giải thích cắt tỉa nằm trong combo", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await flushPromises();
  expect(wrapper.text()).toContain("Cắt tỉa được thực hiện kèm tắm sấy");
  expect(wrapper.text()).not.toMatch(/BR-\d/);
});

it("disallows deprecated slate-900 border and ring classes", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await flushPromises();

  expect(wrapper.html()).not.toContain("border-slate-900");
  expect(wrapper.html()).not.toContain("ring-slate-900");
});
