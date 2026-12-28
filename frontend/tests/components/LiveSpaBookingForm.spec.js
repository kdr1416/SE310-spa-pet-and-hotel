// @vitest-environment jsdom
import { mount, flushPromises } from "@vue/test-utils";
import { beforeEach, afterEach, describe, expect, it, vi } from "vitest";

const api = vi.hoisted(() => ({
  catalog: vi.fn(),
  getStayAvailability: vi.fn(),
  callOperation: vi.fn(),
  createCustomerBooking: vi.fn(),
}));
vi.mock("../../src/services/api/catalogService", () => ({ catalogService: api }));
vi.mock("../../src/services/api/operationClient", () => ({ callOperation: api.callOperation }));
vi.mock("../../src/services/api/bookingService", () => ({ createCustomerBooking: api.createCustomerBooking }));

import LiveSpaBookingForm from "../../src/components/booking/LiveSpaBookingForm.vue";
import { next, pickSlot, stayResponse, toggle } from "../fixtures/stayBooking";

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
  const closed = { maKhungGio: null, moNhanKhach: false };
  api.getStayAvailability.mockImplementation(stayResponse({
    shifts: { "2035-01-01-1": { maKhungGio: 701 }, "2035-01-02-1": { maKhungGio: 899 }, "2035-01-01-2": closed, "2035-01-02-2": closed },
  }));
  api.callOperation.mockResolvedValue({ success: true, data: { coTheDat: true, slotConLai: 4, phutConLai: 180 } });
  api.createCustomerBooking.mockResolvedValue({ success: true, data: { trackingCode: "ABCD1234", tongTamTinh: 100, emailDelivery: "FAILED" } });
});

afterEach(() => vi.useRealTimers());

async function toPets(wrapper, slot = "2035-01-01-1") {
  await flushPromises();
  await wrapper.get('[data-testid="mode-spa"]').trigger("click");
  await pickSlot(wrapper, slot);
  await next(wrapper);
}
// Fills every step and stops at step 3, ready to send.
async function fill(wrapper, slot) {
  await toPets(wrapper, slot);
  for (const [field, value] of Object.entries({ name: "Lan", phone: "0912345678", email: "lan@example.test", "pet-name": "Milo", weight: "4" }))
    await wrapper.get(`[data-testid="${field}"]`).setValue(value);
  await toggle(wrapper, "service-card-8");
  await next(wrapper);
}

it("uses real day-specific slots for every service and preserves tracking after email failure", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await fill(wrapper, "2035-01-02-1");
  expect(wrapper.text()).toContain("Chưa có giá");
  expect(wrapper.get('[data-testid="shift-2"]').attributes("disabled")).toBeDefined();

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

  expect(wrapper.get('[data-testid="capacity"]').text()).toContain("Còn chỗ");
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

  expect(wrapper.text()).toContain("chỉ còn 30 phút làm Spa, đơn này cần 60 phút");
  expect(wrapper.get('button[type="submit"]').attributes("disabled")).toBeDefined();
});

it("names the room type and the full night when the check finds no room", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await flushPromises();
  await wrapper.get('[data-testid="room-more-2"]').trigger("click");
  await wrapper.get('[data-testid="weight"]').setValue("4");
  api.getStayAvailability.mockImplementation(stayResponse({ rooms: { "2035-01-01": 0 } }));
  api.callOperation.mockResolvedValue({ success: true, data: { coTheDat: false, lyDo: "VIP đêm 01/01/2035 không đủ chỗ." } });
  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();

  expect(wrapper.get('[data-testid="capacity"]').text()).toContain("VIP đêm 01/01/2035 không đủ chỗ.");
  expect(wrapper.get('[data-testid="room-2"]').text()).toContain("Hết phòng đêm 01/01");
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
  api.getStayAvailability.mockClear();

  api.createCustomerBooking
    .mockRejectedValueOnce({ message: "Mất kết nối" })
    .mockRejectedValueOnce({ errorCode: "CAPACITY_EXCEEDED", message: "Hết chỗ" });
  await wrapper.get("form").trigger("submit");
  await flushPromises();
  await wrapper.get("form").trigger("submit");
  await flushPromises();

  expect(wrapper.get('[data-testid="name"]').attributes("disabled")).toBeUndefined();
  expect(wrapper.get('[data-testid="pet-name"]').attributes("disabled")).toBeUndefined();
  expect(api.getStayAvailability).toHaveBeenCalledWith({ tuNgay: "2035-01-01", denNgay: "2035-04-01" });
  expect(wrapper.get('[data-testid="day-2035-01-01"]').attributes("aria-pressed")).toBe("true");
  expect(wrapper.get('[data-testid="shift-1"]').element.checked).toBe(true);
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
  expect(wrapper.get(`#${phoneErrId}`).text()).toContain("đúng 10 số");

  const emailInput = wrapper.get('[data-testid="email"]');
  await emailInput.setValue("invalid-email");
  await emailInput.trigger("blur");
  expect(emailInput.attributes("aria-invalid")).toBe("true");
  const emailErrId = emailInput.attributes("aria-describedby");
  expect(emailErrId).toBeTruthy();
  expect(wrapper.get(`#${emailErrId}`).text()).toContain("Email chưa đúng");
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

it("submit form trống hiển thị summary tiếng Việt ở từng bước và không gọi API", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await flushPromises();
  await next(wrapper);
  expect(wrapper.get("[role=alert]").text()).toContain("Chọn ít nhất một phòng");
  await toPets(wrapper);
  await next(wrapper);
  expect(wrapper.get("[role=alert]").text()).toContain("Nhập tên bé");
  expect(wrapper.get("[role=alert]").text()).toContain("Nhập cân nặng");
  await fill(wrapper);
  for (const field of ["name", "phone", "email"]) await wrapper.get(`[data-testid="${field}"]`).setValue("");
  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();
  await next(wrapper);
  expect(wrapper.get("[role=alert]").text()).toContain("Số điện thoại cần đúng 10 số");
  expect(api.createCustomerBooking).toHaveBeenCalledTimes(0);
});

it("cân nặng 0 có lỗi inline gắn aria-describedby", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await toPets(wrapper);
  await wrapper.get('[data-testid="weight"]').setValue("0");
  await wrapper.get("form").trigger("submit");
  await flushPromises();
  const weightInput = wrapper.get('[data-testid="weight"]');
  const describedBy = weightInput.attributes("aria-describedby");
  expect(describedBy).toBeTruthy();
  expect(wrapper.get(`#${describedBy}`).text()).toContain("Nhập cân nặng lớn hơn 0");
});

it("internalMode hỏi liên hệ một lần ở bước 1, không hỏi lại", async () => {
  const wrapper = mount(LiveSpaBookingForm, { props: { internalMode: true } });
  await flushPromises();
  await wrapper.get('[data-testid="name"]').setValue("An");
  await wrapper.get('[data-testid="phone"]').setValue("0901234567");
  await wrapper.get('[data-testid="email"]').setValue("a@b.co");
  await toPets(wrapper);
  await wrapper.get("form").trigger("submit");
  await flushPromises();
  expect(wrapper.get('[role="alert"]').text()).toContain("Nhập tên bé");
  expect(wrapper.text()).not.toContain("số điện thoại");
  expect(wrapper.findAll('[data-testid="phone"]')).toHaveLength(1);
});

it("legend không có số thứ tự sai", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await flushPromises();
  await wrapper.get("button[type=button]").trigger("click");
  expect(wrapper.text()).not.toMatch(/1\. Bé 2/);
});

it("cho biết combo gồm những gì, không lộ mã quy tắc", async () => {
  catalogWith({ combos: [{ id: 3, tenCombo: "Combo", isActive: true, giaCombo: 300000, thanhPhan: [{ maDichVu: 8, tenDichVu: "Tắm sấy" }, { maDichVu: 9, tenDichVu: "Cắt tỉa" }] }] });
  const wrapper = mount(LiveSpaBookingForm);
  await flushPromises();
  expect(wrapper.text()).toContain("Gồm tắm sấy và cắt tỉa");
  expect(wrapper.find('[data-testid="service-card-9"]').exists()).toBe(false);
  expect(wrapper.text()).not.toMatch(/BR-\d/);
});

it("disallows deprecated slate-900 border and ring classes", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await flushPromises();

  expect(wrapper.html()).not.toContain("border-slate-900");
  expect(wrapper.html()).not.toContain("ring-slate-900");
});

it("summary errors are <a href> links pointing to control ids", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await flushPromises();
  await wrapper.get("form").trigger("submit");
  await flushPromises();
  const alert = wrapper.get('[role="alert"]');
  const links = alert.findAll("a[href]");
  expect(links.length).toBeGreaterThan(0);
  for (const link of links) {
    const href = link.attributes("href");
    expect(href).toMatch(/^#.+/);
  }
  expect(api.createCustomerBooking).not.toHaveBeenCalled();
});

it("service not selected shows inline error per pet", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await toPets(wrapper);
  await wrapper.get('[data-testid="pet-name"]').setValue("Milo");
  await wrapper.get('[data-testid="weight"]').setValue("5");
  await wrapper.get('[data-testid="name"]').setValue("Lan");
  await wrapper.get('[data-testid="phone"]').setValue("0912345678");
  await wrapper.get('[data-testid="email"]').setValue("lan@example.test");
  await wrapper.get("form").trigger("submit");
  await flushPromises();
  expect(wrapper.text()).toContain("Chọn ít nhất");
  expect(api.createCustomerBooking).not.toHaveBeenCalled();
});

it("pet 2 error uses stable key after removing pet 1", async () => {
  const DialogStub = { props: ["visible"], template: '<section v-if="visible" role="dialog"><slot /></section>' };
  const wrapper = mount(LiveSpaBookingForm, { global: { stubs: { Dialog: DialogStub } } });
  await toPets(wrapper);
  await wrapper.findAll("button").find((b) => b.attributes("data-testid") === "add-pet").trigger("click");
  await wrapper.findAll('[data-testid="pet-name"]')[0].setValue("Milo");
  await wrapper.findAll('[data-testid="weight"]')[0].setValue("5");
  await wrapper.get("form").trigger("submit");
  await flushPromises();
  const pet2Weight = wrapper.findAll('[data-testid="weight"]')[1];
  const pet2Id = pet2Weight.attributes("id");
  expect(pet2Weight.attributes("aria-invalid")).toBe("true");
  expect(wrapper.findAll('[data-testid="weight"]')[0].attributes("aria-invalid")).toBeUndefined();
  expect(wrapper.get('[role="alert"]').text()).toContain("Bé 2: Nhập cân nặng");

  await wrapper.findAll('[data-testid="remove-pet"]')[0].trigger("click");
  await wrapper.get('[data-testid="remove-pet-confirm"]').trigger("click"); // pet 1 has data (W2-R02)
  await flushPromises();
  const remaining = wrapper.findAll('[data-testid="weight"]');
  expect(remaining).toHaveLength(1);
  expect(remaining[0].attributes("id")).toBe(pet2Id);
  expect(remaining[0].attributes("aria-invalid")).toBe("true");
  expect(wrapper.get(`#${remaining[0].attributes("aria-describedby")}`).text()).toContain("cân nặng");
  expect(api.createCustomerBooking).not.toHaveBeenCalled();
});

it("summary link moves focus to the invalid field without hash navigation", async () => {
  const wrapper = mount(LiveSpaBookingForm, { attachTo: document.body });
  await toPets(wrapper);
  await wrapper.get("form").trigger("submit");
  await flushPromises();
  const link = wrapper.get('[role="alert"] a[href^="#pet-"][href$="-weight"]');
  await link.trigger("click");
  expect(document.activeElement).toBe(wrapper.get('[data-testid="weight"]').element);
  expect(window.location.hash).toBe("");
  wrapper.unmount();
});

it("rejects weight with more than 2 decimals per contract", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await fill(wrapper);
  await wrapper.get('[data-testid="weight"]').setValue("4.555");
  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();
  await wrapper.get("form").trigger("submit");
  await flushPromises();
  expect(wrapper.text()).toContain("Cân nặng tối đa 2 chữ số thập phân");
  expect(api.createCustomerBooking).not.toHaveBeenCalled();
});

it("fixing weight error clears its inline message", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await toPets(wrapper);
  // Submit empty to trigger validation
  await wrapper.get("form").trigger("submit");
  await flushPromises();
  const weightInput = wrapper.get('[data-testid="weight"]');
  expect(weightInput.attributes("aria-invalid")).toBe("true");
  // Fix the weight
  await weightInput.setValue("5");
  await flushPromises();
  expect(weightInput.attributes("aria-invalid")).toBeFalsy();
});

it("hotel checkout before intake is never accepted as a return day", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await flushPromises();
  await wrapper.get('[data-testid="room-more-2"]').trigger("click");
  await pickSlot(wrapper, "2035-01-02-1");
  await wrapper.get('[data-testid="day-2035-01-01"]').trigger("click"); // before the intake day: starts over
  expect(wrapper.get('[data-testid="day-2035-01-02"]').attributes("aria-pressed")).toBe("false");
  await next(wrapper);
  expect(summaryText(wrapper)).toContain("Chọn ngày trả");
  expect(wrapper.get("#checkout-section").isVisible()).toBe(true);
  expect(api.createCustomerBooking).not.toHaveBeenCalled();
});

// M11: summary must stay in sync with client validation after the first submit
const summaryText = (wrapper) => wrapper.find('[role="alert"]').exists() ? wrapper.get('[role="alert"]').text() : "";

it("M11 fixing one field drops it from the summary, keeps the rest and does not steal focus", async () => {
  const wrapper = mount(LiveSpaBookingForm, { attachTo: document.body });
  await toPets(wrapper);
  await wrapper.get("form").trigger("submit");
  await flushPromises();
  expect(summaryText(wrapper)).toContain("Bé 1: Nhập cân nặng");
  const weight = wrapper.get('[data-testid="weight"]');
  weight.element.focus();
  await weight.setValue("5");
  await flushPromises();
  expect(summaryText(wrapper)).not.toContain("Nhập cân nặng");
  expect(summaryText(wrapper)).toContain("Bé 1: Nhập tên bé");
  expect(document.activeElement).toBe(weight.element);
  wrapper.unmount();
});

it("M11 fixing every error hides the summary without calling the API", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await toPets(wrapper);
  await next(wrapper);
  expect(summaryText(wrapper)).toContain("Còn vài chỗ cần sửa");
  await wrapper.get('[data-testid="pet-name"]').setValue("Milo");
  await wrapper.get('[data-testid="weight"]').setValue("4");
  await toggle(wrapper, "service-card-8");
  await flushPromises();
  expect(wrapper.find('[role="alert"]').exists()).toBe(false);
  expect(api.createCustomerBooking).not.toHaveBeenCalled();
});

it("M11 removing a pet drops its summary items and relabels the rest; a pet added later is not flagged before the next submit", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await toPets(wrapper);
  await wrapper.findAll("button").find((b) => b.attributes("data-testid") === "add-pet").trigger("click");
  await wrapper.findAll('[data-testid="weight"]')[1].setValue("5");
  await wrapper.get("form").trigger("submit");
  await flushPromises();
  expect(summaryText(wrapper)).toContain("Bé 1: Nhập cân nặng");
  expect(summaryText(wrapper)).toContain("Bé 2: Nhập tên bé");

  await wrapper.findAll('[data-testid="remove-pet"]')[0].trigger("click");
  await flushPromises();
  expect(summaryText(wrapper)).not.toContain("Nhập cân nặng");
  expect(summaryText(wrapper)).not.toContain("Bé 2");
  expect(summaryText(wrapper)).toContain("Bé 1: Nhập tên bé");

  await wrapper.findAll("button").find((b) => b.attributes("data-testid") === "add-pet").trigger("click");
  await flushPromises();
  expect(summaryText(wrapper)).not.toContain("Bé 2");
});

it("M11 server errors stay in the summary while the user edits", async () => {
  api.createCustomerBooking.mockRejectedValueOnce({ errorCode: "VALIDATION_FAILED", message: "Dữ liệu không hợp lệ", errors: ["Email đã bị chặn"] });
  const wrapper = mount(LiveSpaBookingForm);
  await fill(wrapper);
  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();
  await wrapper.get("form").trigger("submit");
  await flushPromises();
  expect(summaryText(wrapper)).toContain("Email đã bị chặn");
  await wrapper.get('[data-testid="pet-name"]').setValue("Milo 2");
  await flushPromises();
  expect(summaryText(wrapper)).toContain("Dữ liệu không hợp lệ");
  expect(summaryText(wrapper)).toContain("Email đã bị chặn");
});

// M13: availability feedback lives apart from the client-validation summary
const blocked = { success: true, data: { coTheDat: false, lyDo: "Ca này đã hết chỗ", slotConLai: 0, phutConLai: 0 } };
async function submitWithoutName(wrapper) {
  await wrapper.get('[data-testid="name"]').setValue("");
  await wrapper.get("form").trigger("submit");
  await flushPromises();
  expect(summaryText(wrapper)).toContain("Nhập họ tên");
}

it("M13 an availability check does not wipe validation errors that still apply", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await fill(wrapper);
  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();
  await submitWithoutName(wrapper);
  await wrapper.get('[data-testid="weight"]').setValue("5");
  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();
  expect(api.callOperation).toHaveBeenCalledTimes(2);
  expect(summaryText(wrapper)).toContain("Nhập họ tên");
});

it("M13 fixing input errors keeps the capacity warning", async () => {
  api.callOperation.mockResolvedValue(blocked);
  const wrapper = mount(LiveSpaBookingForm);
  await fill(wrapper);
  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();
  await submitWithoutName(wrapper);
  await wrapper.get('[data-testid="name"]').setValue("Lan");
  await flushPromises();
  expect(wrapper.find('[role="alert"]').exists()).toBe(false);
  expect(wrapper.text()).toContain("Ca này đã hết chỗ");
});

it("M13 a successful re-check clears the old capacity warning but keeps validation errors", async () => {
  api.callOperation.mockResolvedValueOnce(blocked);
  const wrapper = mount(LiveSpaBookingForm);
  await fill(wrapper);
  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();
  await submitWithoutName(wrapper);
  await wrapper.get('[data-testid="weight"]').setValue("5");
  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();
  expect(wrapper.text()).not.toContain("Ca này đã hết chỗ");
  expect(summaryText(wrapper)).toContain("Nhập họ tên");
});

it("M13 the capacity warning is not shown stale after pet, service or slot changes", async () => {
  api.callOperation.mockResolvedValue(blocked);
  const wrapper = mount(LiveSpaBookingForm);
  await fill(wrapper);
  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();
  expect(wrapper.text()).toContain("Ca này đã hết chỗ");
  await wrapper.get('[data-testid="weight"]').setValue("5");
  await vi.advanceTimersByTimeAsync(100);
  expect(wrapper.text()).not.toContain("Ca này đã hết chỗ");
  await vi.advanceTimersByTimeAsync(150);
  await flushPromises();
  expect(wrapper.text()).toContain("Ca này đã hết chỗ");
  await toggle(wrapper, "service-card-8");
  await flushPromises();
  expect(wrapper.text()).not.toContain("Ca này đã hết chỗ");
});

it("M13 a failed availability check keeps validation errors and reports in the capacity status", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await fill(wrapper);
  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();
  await submitWithoutName(wrapper);
  api.callOperation.mockRejectedValueOnce(new Error("Mất kết nối khi kiểm tra"));
  await wrapper.get('[data-testid="weight"]').setValue("5");
  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();
  expect(summaryText(wrapper)).toContain("Nhập họ tên");
  expect(wrapper.get('[data-testid="capacity"][aria-live="polite"]').text()).toContain("Mất kết nối khi kiểm tra");
});

// ---- Wave 2 / 2B (T9–T11) ----
const DialogStub = { props: ["visible", "header"], emits: ["update:visible"], template: '<section v-if="visible" role="dialog" :aria-label="header"><slot /><slot name="footer" /></section>' };
function catalogWith(extra = {}) {
  api.catalog.mockResolvedValue({
    success: true,
    data: {
      services: [
        { id: 8, tenDichVu: "Tắm", isActive: true, loaiDichVu: "SPA_BASIC", thoiLuongPhut: 60, bangGia: [] },
        { id: 9, tenDichVu: "Cắt tỉa", isActive: true, loaiDichVu: "SPA_ADVANCED", thoiLuongPhut: 60, bangGia: [] },
      ],
      khoangSize: [],
      combos: [{ id: 3, tenCombo: "Combo Tắm Cắt", isActive: true, giaCombo: 300000, thanhPhan: [{ maDichVu: 8, tenDichVu: "Tắm" }] }],
      rooms: [{ id: 2, tenPhong: "VIP", isActive: true, giaTheoNgay: 200000 }],
      ...extra,
    },
  });
}
const checked = (w) => w.findAll('input[type="checkbox"]').filter((box) => box.element.checked).map((box) => box.attributes("data-testid"));
const roomCount = (w) => w.get('[data-testid="room-2"] output').text();

it.each([
  [{ dichVu: "8" }, "service-card-8"],
  [{ combo: "3" }, "combo-card-3"],
])("preselects %o from the services page on pet 1", async (preselect, card) => {
  catalogWith();
  const wrapper = mount(LiveSpaBookingForm, { props: { preselect } });
  await flushPromises();
  expect(checked(wrapper)).toEqual([card]);
  expect(wrapper.get('[data-testid="mode-spa"]').attributes("aria-pressed")).toBe("true");
});

it.each([{ dichVu: "9" }, { dichVu: "999" }, { combo: "abc" }])("ignores invalid or SPA_ADVANCED preselect %o without error", async (preselect) => {
  catalogWith();
  const wrapper = mount(LiveSpaBookingForm, { props: { preselect } });
  await flushPromises();
  expect(checked(wrapper)).toEqual([]);
  expect(roomCount(wrapper)).toBe("0");
  expect(wrapper.find('[role="alert"]').exists()).toBe(false);
});

it("applies preselect only to pet 1, once, and never over user edits", async () => {
  catalogWith();
  const wrapper = mount(LiveSpaBookingForm, { props: { preselect: { dichVu: "8" } } });
  await flushPromises();
  await toggle(wrapper, "service-card-8"); // user un-selects
  await wrapper.setProps({ preselect: { dichVu: "8" } });
  await flushPromises();
  expect(checked(wrapper)).toEqual([]);
  await wrapper.get('[data-testid="add-pet"]').trigger("click");
  expect(wrapper.findAll('[data-testid="service-card-8"]')).toHaveLength(2);
  expect(checked(wrapper)).toEqual([]);
});

it("W2-R04 preselects a Hotel room even when the Spa list is empty", async () => {
  catalogWith({ services: [] });
  const wrapper = mount(LiveSpaBookingForm, { props: { preselect: { phong: "2" } } });
  await flushPromises();
  expect(roomCount(wrapper)).toBe("1");
});

it("W2-R04 never preselects an inactive room or combo", async () => {
  catalogWith({ rooms: [{ id: 2, tenPhong: "VIP", isActive: false, giaTheoNgay: 200000 }], combos: [{ id: 3, tenCombo: "Cũ", isActive: false, giaCombo: 1, thanhPhan: [] }] });
  for (const preselect of [{ phong: "2" }, { combo: "3" }]) {
    const wrapper = mount(LiveSpaBookingForm, { props: { preselect } });
    await flushPromises();
    expect(checked(wrapper)).toEqual([]);
    expect(wrapper.find('[data-testid="room-2"]').exists()).toBe(false);
    wrapper.unmount();
  }
});

it("ignores preselect in internal counter mode", async () => {
  catalogWith();
  const wrapper = mount(LiveSpaBookingForm, { props: { internalMode: true, preselect: { dichVu: "8" } } });
  await flushPromises();
  expect(checked(wrapper)).toEqual([]);
});

it.each([false, true])("shows the estimate next to the only submit button (internalMode: %s)", async (internalMode) => {
  const wrapper = mount(LiveSpaBookingForm, { props: { internalMode } });
  await flushPromises();
  expect(wrapper.findAll('button[type="submit"]')).toHaveLength(1);
  const bar = wrapper.get('button[type="submit"]').element.parentElement;
  expect(bar.textContent).toContain("Tạm tính");
});

it("labels the vaccination upload in Vietnamese", async () => {
  const wrapper = mount(LiveSpaBookingForm);
  await flushPromises();
  expect(wrapper.get('[data-testid="vaccination-upload"]').text()).toContain("Chọn ảnh");
});

// W2-R02: the "Bỏ bé này" button shares the suggested-pet removal path
describe("W2-R02 pet removal confirmation", () => {
  const DialogStub = { props: ["visible", "header"], emits: ["update:visible"], template: '<section v-if="visible" role="dialog" :aria-label="header"><slot /></section>' };
  const mountForm = async () => {
    const w = mount(LiveSpaBookingForm, { global: { stubs: { Dialog: DialogStub } } });
    await flushPromises();
    await w.findAll("button").find((b) => b.attributes("data-testid") === "add-pet").trigger("click");
    return w;
  };
  const removeBtn = (w, n) => w.findAll('[data-testid="remove-pet"]')[n - 1];

  it("removes a fully empty pet immediately", async () => {
    const w = await mountForm();
    await w.findAll('[data-testid="pet-name"]')[0].setValue("Milo");
    await removeBtn(w, 2).trigger("click");
    expect(w.find('[data-testid="remove-pet-dialog"]').exists()).toBe(false);
    expect(w.findAll('[data-testid="pet-name"]')).toHaveLength(1);
    expect(w.get('[data-testid="pet-name"]').element.value).toBe("Milo");
  });

  it("asks before removing a pet with data; cancel keeps it, confirm removes only that pet", async () => {
    const w = await mountForm();
    await w.findAll('[data-testid="pet-name"]')[0].setValue("Milo");
    await w.findAll('[data-testid="pet-name"]')[1].setValue("Su");
    await w.findAll('[data-testid="weight"]')[1].setValue("6");
    await removeBtn(w, 1).trigger("click");
    expect(w.get('[data-testid="remove-pet-dialog"]').text()).toContain("Milo");
    await w.get('[data-testid="remove-pet-cancel"]').trigger("click");
    expect(w.findAll('[data-testid="pet-name"]').map((i) => i.element.value)).toEqual(["Milo", "Su"]);

    await removeBtn(w, 1).trigger("click");
    await w.get('[data-testid="remove-pet-confirm"]').trigger("click");
    expect(w.findAll('[data-testid="pet-name"]').map((i) => i.element.value)).toEqual(["Su"]);
    expect(w.get('[data-testid="weight"]').element.value).toBe("6");
    expect(removeBtn(w, 1)).toBeUndefined();
  });

  it("treats a selected service alone as data", async () => {
    const w = await mountForm();
    await toggle(w, "service-card-8", 1);
    await removeBtn(w, 2).trigger("click");
    expect(w.get('[data-testid="remove-pet-dialog"]').text()).toContain("bé 2");
  });
});
