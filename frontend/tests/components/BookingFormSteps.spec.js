// @vitest-environment jsdom
import { enableAutoUnmount, flushPromises, mount } from "@vue/test-utils";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { next, pickReturn, pickSlot, stayResponse, toggle } from "../fixtures/stayBooking";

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
vi.mock("@/services/api/bookingService", () => ({ createCustomerBooking: api.createCustomerBooking, bookingService: api }));

import LiveSpaBookingForm from "@/components/booking/LiveSpaBookingForm.vue";

const catalog = {
  services: [{ id: 8, tenDichVu: "Tắm", isActive: true, loaiDichVu: "SPA_BASIC", thoiLuongPhut: 60, bangGia: [{ maSize: "S", donGia: 150000 }] }],
  combos: [{ id: 3, tenCombo: "Combo cắt", isActive: true, thanhPhan: [{ maDichVu: 18, tenDichVu: "Cắt", thoiLuongPhut: 60 }], bangGia: [{ maSize: "S", donGia: 300000 }] }],
  rooms: [{ id: 2, tenPhong: "VIP", isActive: true, giaTheoNgay: 250000 }],
  khoangSize: [{ maSize: "S", tuKg: 0, denKg: 5 }],
  chinhSachCoc: { yeuCauCocHotel: true, tyLe: 0.3 },
};

enableAutoUnmount(afterEach);
beforeEach(() => {
  vi.useFakeTimers({ toFake: ["Date", "setTimeout", "clearTimeout"] });
  vi.setSystemTime(new Date("2035-01-01T01:00:00Z"));
  vi.resetAllMocks();
  api.catalog.mockResolvedValue({ success: true, data: catalog });
  api.getStayAvailability.mockImplementation(stayResponse());
  api.callOperation.mockResolvedValue({ success: true, data: { coTheDat: true, slotConLai: 4, phutConLai: 480 } });
  api.createCustomerBooking.mockResolvedValue({ success: true, data: { trackingCode: "HOTL1234" } });
});
afterEach(() => vi.useRealTimers());

const by = (wrapper, id) => wrapper.find(`[data-testid="${id}"]`);
const click = (wrapper, id) => wrapper.get(`[data-testid="${id}"]`).trigger("click");
const pressed = (wrapper, id) => by(wrapper, id).attributes("aria-pressed") === "true";
const checked = (wrapper, id) => by(wrapper, id).element.checked;
const roomCount = (wrapper) => wrapper.get('[data-testid="room-2"] output').text();
const currentStep = (wrapper) => wrapper.get('[aria-current="step"]').text();
async function open(props = {}) {
  const wrapper = mount(LiveSpaBookingForm, { props, attachTo: document.body });
  await flushPromises();
  return wrapper;
}
async function chooseHotel(wrapper, { from = "2035-01-02-1", to = "2035-01-04", shift = 1 } = {}) {
  await click(wrapper, "mode-hotel");
  await pickSlot(wrapper, from);
  await pickReturn(wrapper, to, shift);
  if (roomCount(wrapper) === "0") await click(wrapper, "room-more-2");
}
async function openSpa(slot = "2035-01-02-1") {
  const wrapper = await open();
  await click(wrapper, "mode-spa");
  await pickSlot(wrapper, slot);
  return wrapper;
}

describe("three steps", () => {
  it("shows the steps in order and only the first one is open", async () => {
    const wrapper = await open();
    const steps = wrapper.get('ol[aria-label="Các bước đặt lịch"]');
    expect(steps.findAll("li")).toHaveLength(3);
    expect(steps.findAll("button, a")).toHaveLength(0);
    expect(currentStep(wrapper)).toContain("Ngày");
    expect(by(wrapper, "day-2035-01-02").isVisible()).toBe(true);
    expect(by(wrapper, "pet-name").isVisible()).toBe(false);
    expect(by(wrapper, "name").isVisible()).toBe(false);
    expect(by(wrapper, "back").exists()).toBe(false);
  });

  it("moves one step at a time, focuses the heading and keeps what was typed", async () => {
    const wrapper = await openSpa();
    await next(wrapper);
    expect(document.activeElement.textContent).toBe("Thông tin từng bé");
    await by(wrapper, "pet-name").setValue("Milo");
    await by(wrapper, "weight").setValue("4");
    await toggle(wrapper, "service-card-8");
    await next(wrapper);
    expect(document.activeElement.textContent).toBe("Người liên hệ");
    await by(wrapper, "name").setValue("Lan");

    await click(wrapper, "back");
    expect(by(wrapper, "pet-name").isVisible()).toBe(true);
    expect(document.activeElement.textContent).toBe("Thông tin từng bé");
    await click(wrapper, "back");
    expect(pressed(wrapper, "day-2035-01-02")).toBe(true);
    expect(checked(wrapper, "shift-1")).toBe(true);
    await next(wrapper);
    await next(wrapper);
    expect(by(wrapper, "pet-name").element.value).toBe("Milo");
    expect(by(wrapper, "name").element.value).toBe("Lan");
    expect(api.createCustomerBooking).not.toHaveBeenCalled();
  });

  it("stays on a step with mistakes and reports only that step", async () => {
    const wrapper = await open();
    await next(wrapper);
    expect(currentStep(wrapper)).toContain("Ngày");
    expect(wrapper.get('[role="alert"]').text()).toContain("Chọn ít nhất một phòng");
    expect(wrapper.get('[role="alert"]').text()).not.toContain("cân nặng");
    expect(document.activeElement).toBe(wrapper.get('[role="alert"]').element);
  });

  it("says under the room list that a room is needed until one is picked", async () => {
    const wrapper = await open();
    await next(wrapper);
    expect(by(wrapper, "room-error").text()).toBe("Chọn ít nhất một phòng.");
    await click(wrapper, "room-more-2");
    expect(wrapper.find('[data-testid="room-error"]').exists()).toBe(false);
  });
});

describe("step 1", () => {
  it("does not ask a Spa-only customer for a room or a return shift", async () => {
    const wrapper = await openSpa();
    expect(pressed(wrapper, "mode-spa")).toBe(true);
    expect(by(wrapper, "room-2").exists()).toBe(false);
    expect(by(wrapper, "checkout-shift-1").exists()).toBe(false);
    await next(wrapper);
    expect(by(wrapper, "pet-name").isVisible()).toBe(true);
  });

  it("does not let a Spa-only customer pick a shift without Spa capacity, a Hotel customer may", async () => {
    api.getStayAvailability.mockImplementation(stayResponse({ shifts: { "2035-01-02-1": { slotConLai: 0, phutConLai: 0 } } }));
    const wrapper = await openSpa("2035-01-02-2");
    expect(by(wrapper, "shift-1").attributes("disabled")).toBeDefined();
    expect(by(wrapper, "shift-1").element.closest("label").textContent).toContain("Hết chỗ Spa");
    await click(wrapper, "mode-hotel");
    expect(by(wrapper, "shift-1").attributes("disabled")).toBeUndefined();
  });

  it("shows the lowest night of the stay for each room type", async () => {
    api.getStayAvailability.mockImplementation(stayResponse({ roomIds: [2, 3], rooms: { "2035-01-03": 1, "2035-01-04": { 2: 0 } } }));
    const wrapper = await open();
    await pickSlot(wrapper, "2035-01-02-1");
    await pickReturn(wrapper, "2035-01-04");
    expect(by(wrapper, "room-2").text()).toContain("Còn 1 phòng");
    await pickReturn(wrapper, "2035-01-05");
    expect(by(wrapper, "room-2").text()).toContain("Hết phòng đêm 04/01");
    expect(by(wrapper, "room-more-2").attributes("disabled")).toBeDefined();
  });

  it("lists the nights only when they differ", async () => {
    api.getStayAvailability.mockImplementation(stayResponse({ rooms: { "2035-01-04": 1 } }));
    const wrapper = await open();
    await pickSlot(wrapper, "2035-01-02-1");
    expect(by(wrapper, "room-2").text()).not.toContain("Chọn ngày");
    await pickReturn(wrapper, "2035-01-04");
    expect(by(wrapper, "room-2").find("li").exists()).toBe(false);
    await pickReturn(wrapper, "2035-01-05");
    expect(by(wrapper, "room-2").findAll("li").map((li) => li.text())).toEqual([expect.stringContaining("02/01"), expect.stringContaining("03/01"), expect.stringContaining("còn 1")]);
  });

  it("counts a same-day stay as one unit of that day", async () => {
    api.getStayAvailability.mockImplementation(stayResponse({ rooms: { "2035-01-02": 1 } }));
    const wrapper = await open();
    await chooseHotel(wrapper, { to: "2035-01-02", shift: 1 });
    expect(by(wrapper, "room-2").text()).toContain("Còn 1 phòng");
    await next(wrapper);
    expect(by(wrapper, "pet-name").isVisible()).toBe(true);
  });

  it("counts every pet in the order against the same room type", async () => {
    api.getStayAvailability.mockImplementation(stayResponse({ rooms: { "2035-01-03": 1 } }));
    const wrapper = await open();
    await chooseHotel(wrapper);
    expect(by(wrapper, "room-more-2").attributes("disabled")).toBeDefined();
    await pickReturn(wrapper, "2035-01-03", 1); // 02/01 still has three rooms
    await click(wrapper, "room-more-2");
    expect(roomCount(wrapper)).toBe("2");
    await pickReturn(wrapper, "2035-01-04", 1);
    expect(by(wrapper, "room-2").text()).toContain("Bạn đang chọn 2 phòng nhưng kỳ này chỉ còn 1");
    await next(wrapper);
    expect(by(wrapper, "pet-name").isVisible()).toBe(false);
    expect(roomCount(wrapper)).toBe("2"); // nothing is dropped for the customer
  });

  it("needs a room and a return day for a Hotel order", async () => {
    const wrapper = await open();
    await pickSlot(wrapper, "2035-01-06-1"); // passes the suggested return day
    await next(wrapper);
    expect(wrapper.get('[role="alert"]').text()).toContain("Chọn ngày trả");
    expect(wrapper.get('[role="alert"]').text()).toContain("Chọn ít nhất một phòng");
  });

  it("keeps a holiday out of intake and return but allows it inside the stay", async () => {
    api.getStayAvailability.mockImplementation(stayResponse({ closed: ["2035-01-03"] }));
    const wrapper = await open();
    expect(by(wrapper, "day-2035-01-03").attributes("disabled")).toBeDefined();
    await pickSlot(wrapper, "2035-01-02-1");
    expect(by(wrapper, "day-2035-01-03").attributes("disabled")).toBeDefined();
    expect(by(wrapper, "day-2035-01-03").text()).toContain("Nghỉ");
    await pickReturn(wrapper, "2035-01-04", 1);
    await click(wrapper, "room-more-2");
    await next(wrapper);
    expect(by(wrapper, "pet-name").isVisible()).toBe(true);
  });

  it("asks for the return day again when the new intake day passes it", async () => {
    const wrapper = await open();
    await chooseHotel(wrapper);
    await pickSlot(wrapper, "2035-01-06-1");
    expect(by(wrapper, "ticket").text()).toContain("Trả béChưa chọn");
    await next(wrapper);
    expect(wrapper.get('[role="alert"]').text()).toContain("Chọn ngày trả");
    expect(roomCount(wrapper)).toBe("1");
  });

  it("keeps a return day that still fits the new intake day", async () => {
    const wrapper = await open();
    await chooseHotel(wrapper);
    await click(wrapper, "day-2035-01-03");
    await next(wrapper);
    expect(by(wrapper, "pet-name").isVisible()).toBe(true);
    expect(by(wrapper, "ticket").text()).toContain("1 đêm");
  });

  it("does not offer a return shift before the intake shift on the same day", async () => {
    const wrapper = await open();
    await pickSlot(wrapper, "2035-01-02-2");
    await pickReturn(wrapper, "2035-01-02");
    expect(by(wrapper, "checkout-shift-1").attributes("disabled")).toBeDefined();
    expect(checked(wrapper, "checkout-shift-2")).toBe(true); // the only one left
    expect(by(wrapper, "checkout-shift-2").element.closest("label").textContent).toContain("Tính nửa giá đêm");
  });

  it("keeps the return shift when only the return day changes", async () => {
    const wrapper = await open();
    await pickSlot(wrapper, "2035-01-02-1");
    await pickReturn(wrapper, "2035-01-03", 2);
    await pickReturn(wrapper, "2035-01-05");
    expect(checked(wrapper, "checkout-shift-2")).toBe(true);
  });

  it("does not take a day past the 90 days the server knows", async () => {
    const wrapper = await open();
    for (let i = 0; i < 3; i++) await click(wrapper, "calendar-next-month");
    expect(by(wrapper, "day-2035-04-01").attributes("disabled")).toBeUndefined();
    expect(by(wrapper, "day-2035-04-02").attributes("disabled")).toBeDefined();
  });

  it("warns about the late return fee only for overnight stays", async () => {
    const wrapper = await open();
    await pickSlot(wrapper, "2035-01-02-1");
    await pickReturn(wrapper, "2035-01-03");
    expect(by(wrapper, "checkout-shift-1").element.closest("label").textContent).toContain("Không phụ thu");
    expect(by(wrapper, "checkout-shift-2").element.closest("label").textContent).toContain("Thêm 50% giá đêm");
    await pickReturn(wrapper, "2035-01-02");
    expect(byId(wrapper, "checkout-section").text()).not.toContain("Thêm 50% giá đêm");
  });

  it("drops the rooms from the order, not from the form, when switching to Spa only", async () => {
    const wrapper = await open();
    await chooseHotel(wrapper);
    await click(wrapper, "mode-spa");
    await next(wrapper);
    await by(wrapper, "pet-name").setValue("Milo");
    await by(wrapper, "weight").setValue("4");
    await toggle(wrapper, "service-card-8");
    await vi.advanceTimersByTimeAsync(250);
    const sent = api.callOperation.mock.calls.at(-1)[1];
    expect(sent.thuCung[0].maLoaiPhong).toBeUndefined();
    expect(sent.maKhungGioTra).toBeUndefined();
    expect(sent.ngayTra).toBe("2035-01-02");
    await click(wrapper, "back");
    await click(wrapper, "mode-hotel");
    expect(roomCount(wrapper)).toBe("1");
  });

  it("opens in Hotel mode when a room was chosen on the services page", async () => {
    const wrapper = await open({ preselect: { phong: "2" } });
    expect(pressed(wrapper, "mode-hotel")).toBe(true);
    expect(roomCount(wrapper)).toBe("1");
  });

  it("carries the chosen room to the saved pet picked at the counter", async () => {
    api.lookupCustomer.mockResolvedValue({ success: true, data: [{ maKhachHang: 7, hoTen: "Lan", soDienThoai: "0912345678", email: "lan@test.vn", thuCung: [{ maThuCung: 11, tenThuCung: "Milo", loaiPet: "CHO", canNang: 4 }] }] });
    const wrapper = await open({ internalMode: true });
    await chooseHotel(wrapper);
    await by(wrapper, "phone").setValue("0912345678");
    await vi.advanceTimersByTimeAsync(300);
    await flushPromises();
    await click(wrapper, "pet-suggestion-11");
    expect(wrapper.findAll('[role="group"].pet')).toHaveLength(1);
    expect(roomCount(wrapper)).toBe("1");
  });
});

const slotAt = (wrapper, index, item = "d8") => wrapper.get(`[data-testid="session-${item}-${index}"]`);
const values = (wrapper, item = "d8") => wrapper.findAll(`[data-testid^="session-${item}-"]`).map((select) => select.element.value);
async function openPets(hotel, props) {
  const wrapper = await open(props);
  await chooseHotel(wrapper, hotel);
  await next(wrapper);
  await by(wrapper, "pet-name").setValue("Milo");
  await by(wrapper, "weight").setValue("4");
  return wrapper;
}
async function threeSessions(wrapper) {
  await toggle(wrapper, "service-card-8");
  await click(wrapper, "sessions-more-d8");
  await click(wrapper, "sessions-more-d8");
  await by(wrapper, "sessions-gap-d8").setValue(2);
}
const week = { from: "2035-01-01-1", to: "2035-01-06" };
async function settle() {
  await vi.advanceTimersByTimeAsync(250);
  await flushPromises();
}
const sentPets = () => api.callOperation.mock.calls.at(-1)[1].thuCung;

describe("Spa sessions during the stay", () => {
  it("does not require Spa for a Hotel pet", async () => {
    const wrapper = await openPets();
    await next(wrapper);
    expect(currentStep(wrapper)).toContain("Liên hệ");
    await settle();
    expect(sentPets()[0].dichVu).toEqual([]);
  });

  it("suggests sessions at the chosen gap and sends one entry per session", async () => {
    const wrapper = await openPets(week);
    await toggle(wrapper, "service-card-8");
    expect(values(wrapper)).toEqual(["2035-01-01|1"]);
    await click(wrapper, "sessions-more-d8");
    await click(wrapper, "sessions-more-d8");
    expect(values(wrapper)).toEqual(["2035-01-01|1", "2035-01-02|1", "2035-01-03|1"]);
    await by(wrapper, "sessions-gap-d8").setValue(2);
    expect(values(wrapper)).toEqual(["2035-01-01|1", "2035-01-03|1", "2035-01-05|1"]);
    await settle();
    expect(sentPets()[0].dichVu).toEqual([1, 21, 41].map((maKhungGio) => ({ maDichVu: 8, maKhungGio })));
    await click(wrapper, "sessions-less-d8");
    expect(values(wrapper)).toHaveLength(2);
  });

  it("moves the later sessions with the first one, and only one session otherwise", async () => {
    const wrapper = await openPets(week);
    await threeSessions(wrapper);
    await slotAt(wrapper, 1).setValue("2035-01-04|2");
    expect(values(wrapper)).toEqual(["2035-01-01|1", "2035-01-04|2", "2035-01-05|1"]);
    await slotAt(wrapper, 0).setValue("2035-01-01|2");
    expect(values(wrapper)).toEqual(["2035-01-01|2", "2035-01-03|2", "2035-01-05|2"]);
  });

  it("plans services chosen before the order became a Hotel order", async () => {
    const wrapper = await openSpa("2035-01-01-1");
    await next(wrapper);
    await toggle(wrapper, "service-card-8");
    await click(wrapper, "back");
    await chooseHotel(wrapper, { from: "2035-01-01-1", to: "2035-01-02" });
    expect(by(wrapper, "session-notice").exists()).toBe(false);
    await next(wrapper);
    expect(values(wrapper)).toEqual(["2035-01-01|1"]);
  });

  it("disables full shifts and holidays with the reason", async () => {
    api.getStayAvailability.mockImplementation(stayResponse({ closed: ["2035-01-03"], shifts: { "2035-01-02-1": { slotConLai: 0 } } }));
    const wrapper = await openPets(week);
    await toggle(wrapper, "service-card-8");
    const option = (value) => slotAt(wrapper, 0).get(`option[value="${value}"]`);
    expect(option("2035-01-02|1").attributes("disabled")).toBeDefined();
    expect(option("2035-01-02|1").text()).toContain("hết chỗ");
    expect(option("2035-01-03|1").text()).toContain("tiệm nghỉ");
    expect(option("2035-01-02|2").attributes("disabled")).toBeUndefined();
    expect(slotAt(wrapper, 0).find('option[value="2035-01-06|2"]').exists()).toBe(false); // after the return shift
  });

  it("says how many sessions fit and blocks the step until each has a shift", async () => {
    const wrapper = await openPets(); // 02/01 to 04/01, a gap of 2 fits two sessions
    await threeSessions(wrapper);
    expect(by(wrapper, "sessions-more-d8").attributes("disabled")).toBeDefined();
    expect(wrapper.text()).toContain("chỉ xếp được 2 buổi");
    await next(wrapper);
    expect(currentStep(wrapper)).toContain("Bé");
    expect(wrapper.get('[role="alert"]').text()).toContain("Milo · Tắm buổi 3: chưa có ca");
    await click(wrapper, "sessions-less-d8");
    await next(wrapper);
    expect(currentStep(wrapper)).toContain("Liên hệ");
  });

  it("keeps a combo and a single service of one pet on different days", async () => {
    const wrapper = await openPets(week);
    await toggle(wrapper, "combo-card-3");
    await toggle(wrapper, "service-card-8");
    expect(values(wrapper, "c3")).toEqual(["2035-01-01|1"]);
    expect(values(wrapper)).toEqual(["2035-01-02|1"]);
    expect(slotAt(wrapper, 0).get('option[value="2035-01-01|2"]').text()).toContain("trùng ngày combo và dịch vụ lẻ");
  });

  it("names the sessions a new date breaks and never drops them silently", async () => {
    const wrapper = await openPets(week);
    await threeSessions(wrapper);
    await click(wrapper, "back");
    await pickReturn(wrapper, "2035-01-04", 1);
    const notice = by(wrapper, "session-notice");
    expect(notice.attributes("role")).toBe("status");
    expect(notice.text()).toContain("Milo · Tắm buổi 3 (T6 05/01, Ca Sáng): ngoài kỳ ở");
    expect(notice.text()).not.toContain("buổi 2");
    await next(wrapper);
    expect(values(wrapper)).toEqual(["2035-01-01|1", "2035-01-03|1", "2035-01-05|1"]);
    expect(slotAt(wrapper, 2).attributes("aria-invalid")).toBe("true");
    expect(wrapper.get(`#${slotAt(wrapper, 2).attributes("aria-describedby")}`).text()).toContain("ngoài kỳ ở");
    await next(wrapper);
    const link = wrapper.get('[role="alert"] a');
    await link.trigger("click");
    expect(document.activeElement).toBe(slotAt(wrapper, 2).element);
  });

  it("plans every session again only when asked", async () => {
    const wrapper = await openPets(week);
    await toggle(wrapper, "service-card-8");
    await click(wrapper, "sessions-more-d8");
    await click(wrapper, "back");
    await pickSlot(wrapper, "2035-01-02-1");
    expect(by(wrapper, "session-notice").text()).toContain("Tắm buổi 1 (T2 01/01, Ca Sáng): ngoài kỳ ở");
    await click(wrapper, "replan-sessions");
    expect(by(wrapper, "session-notice").exists()).toBe(false);
    expect(values(wrapper)).toEqual(["2035-01-02|1", "2035-01-03|1"]);
  });

  it("puts every Spa-only service in the intake shift without session controls", async () => {
    const wrapper = await openSpa();
    await next(wrapper);
    await by(wrapper, "weight").setValue("4");
    await toggle(wrapper, "combo-card-3");
    await toggle(wrapper, "service-card-8");
    expect(values(wrapper)).toEqual([]);
    await settle();
    expect(sentPets()[0].dichVu).toEqual([{ maCombo: 3, maKhungGio: 11 }, { maDichVu: 8, maKhungGio: 11 }]);
  });

  it("compares only the minutes booked in the intake shift with that shift", async () => {
    api.callOperation.mockResolvedValue({ success: true, data: { coTheDat: true, slotConLai: 4, phutConLai: 90 } });
    const wrapper = await openPets(week);
    await toggle(wrapper, "service-card-8");
    await click(wrapper, "sessions-more-d8");
    await settle();
    expect(values(wrapper)).toHaveLength(2); // 120 minutes in all, 60 of them in the intake shift
    expect(by(wrapper, "availability-error").exists()).toBe(false);
    expect(by(wrapper, "capacity").text()).toContain("Còn chỗ");
  });
});

describe("private care", () => {
  it("is offered per pet with a room and sent only when booking", async () => {
    const wrapper = await openPets(week);
    await by(wrapper, "care-DAO_CHOI").setValue(true);
    await by(wrapper, "care-UONG_THUOC").setValue(true);
    await next(wrapper);
    expect(currentStep(wrapper)).toContain("Bé");
    const name = by(wrapper, "medicine-name");
    const dose = by(wrapper, "medicine-dose");
    const note = by(wrapper, "medicine-note");
    expect(note.attributes("maxlength")).toBe("500");
    for (const [field, message] of [[name, "Nhập tên thuốc."], [dose, "Nhập liều và giờ uống."]]) {
      expect(field.attributes("required")).toBeDefined();
      expect(field.attributes("aria-invalid")).toBe("true");
      expect(wrapper.get("#" + field.attributes("aria-describedby")).text()).toBe(message);
    }
    await name.setValue(" Amoxicillin ");
    await dose.setValue("   ");
    await next(wrapper);
    expect(name.attributes("aria-invalid")).toBeUndefined();
    expect(dose.attributes("aria-invalid")).toBe("true");
    await dose.setValue(" 1 viên sau ăn ");
    expect(wrapper.find('[role="alert"]').exists()).toBe(false);
    await settle();
    expect(sentPets()[0].chamSocRieng.ghiChuThuoc).toBe("Amoxicillin · 1 viên sau ăn");
    await note.setValue(" Trộn vào pate ");
    await next(wrapper);
    await settle();
    for (const [field, value] of Object.entries({ name: "Lan", phone: "0912345678", email: "lan@example.test" })) await by(wrapper, field).setValue(value);
    await next(wrapper);
    expect(api.createCustomerBooking.mock.calls[0][0].thuCung[0].chamSocRieng)
      .toEqual({ viec: ["DAO_CHOI", "UONG_THUOC"], ghiChuThuoc: "Amoxicillin · 1 viên sau ăn · Trộn vào pate" });
  });

  it("requires a nonblank medicine name on the correct pet", async () => {
    const wrapper = await open();
    await chooseHotel(wrapper, week);
    await click(wrapper, "room-more-2");
    await next(wrapper);
    const fields = id => wrapper.findAll(`[data-testid="${id}"]`);
    for (const [i, name] of ["Milo", "Nâu"].entries()) {
      await fields("pet-name")[i].setValue(name);
      await fields("weight")[i].setValue("4");
      await fields("care-UONG_THUOC")[i].setValue(true);
      await fields("medicine-name")[i].setValue(i ? "   " : "Thuốc A");
      await fields("medicine-dose")[i].setValue("Theo đơn buổi sáng");
    }
    await next(wrapper);
    expect(fields("medicine-name")[0].attributes("aria-invalid")).toBeUndefined();
    expect(fields("medicine-name")[1].attributes("aria-invalid")).toBe("true");
    expect(wrapper.get('[role="alert"]').text()).toContain("Nâu: Nhập tên thuốc.");
    await wrapper.get('[role="alert"] a').trigger("click");
    await flushPromises();
    expect(document.activeElement).toBe(fields("medicine-name")[1].element);
  });

  it("counts separators in the combined 500 character limit without truncating", async () => {
    const wrapper = await openPets(week);
    await by(wrapper, "care-UONG_THUOC").setValue(true);
    await by(wrapper, "medicine-name").setValue("A");
    await by(wrapper, "medicine-dose").setValue("B");
    const note = by(wrapper, "medicine-note");
    await note.setValue("x".repeat(493));
    await next(wrapper);
    expect(note.attributes("aria-invalid")).toBe("true");
    expect(wrapper.get("#" + note.attributes("aria-describedby")).text()).toContain("500");
    await note.setValue("x".repeat(492));
    await settle();
    expect(sentPets()[0].chamSocRieng.ghiChuThuoc).toBe("A · B · " + "x".repeat(492));
    await next(wrapper);
    expect(currentStep(wrapper)).not.toContain("Bé");
  });

  it("counts one fee for several tasks and keeps the note as instructions without medicine", async () => {
    const wrapper = await openPets({ from: "2035-01-01-1", to: "2035-01-03" });
    expect(by(wrapper, "estimate-total").text()).toContain("500.000");
    await by(wrapper, "care-UONG_THUOC").setValue(true);
    await by(wrapper, "medicine-name").setValue("Thuốc A");
    await by(wrapper, "medicine-dose").setValue("Theo đơn");
    await by(wrapper, "medicine-note").setValue("Hạt cho bé dạ dày");
    await by(wrapper, "care-UONG_THUOC").setValue(false);
    expect(by(wrapper, "medicine-note").exists()).toBe(false);
    await by(wrapper, "care-AN_RIENG").setValue(true);
    await by(wrapper, "care-THEO_DOI_SAT").setValue(true);
    expect(by(wrapper, "estimate-total").text()).toContain("600.000");
    await settle();
    expect(sentPets()[0].chamSocRieng).toEqual({ viec: ["AN_RIENG", "THEO_DOI_SAT"], ghiChuThuoc: "Hạt cho bé dạ dày" });
    await by(wrapper, "medicine-note").setValue("x".repeat(500));
    await settle();
    expect(sentPets()[0].chamSocRieng.ghiChuThuoc).toHaveLength(500);
    await by(wrapper, "medicine-note").setValue(" ");
    await settle();
    expect(sentPets()[0].chamSocRieng).toEqual({ viec: ["AN_RIENG", "THEO_DOI_SAT"] });
  });

  it("is hidden for a Spa-only order", async () => {
    const spa = await openSpa();
    await next(spa);
    expect(by(spa, "care-AN_RIENG").exists()).toBe(false);
  });
});

describe("parts of a pet", () => {
  it("lets the customer fold Spa away for a pet in a room, not for a Spa-only pet", async () => {
    const wrapper = await openPets(week);
    const spa = () => wrapper.get('[id$="-services"]');
    expect(spa().element.tagName).toBe("DETAILS");
    expect(spa().get("summary").text()).toContain("Thêm Spa trong lúc ở");
    const spaOnly = await openSpa();
    expect(spaOnly.get('[id$="-services"]').element.tagName).toBe("FIELDSET");
  });

  it("moves to the missing dose from the error link", async () => {
    const wrapper = await openPets(week);
    await by(wrapper, "care-UONG_THUOC").setValue(true);
    await by(wrapper, "medicine-name").setValue("Thuốc A");
    await next(wrapper);
    await wrapper.get('[role="alert"] a').trigger("click");
    await flushPromises();
    expect(document.activeElement).toBe(by(wrapper, "medicine-dose").element);
  });

  it("offers the allergy note and the vaccination photo", async () => {
    const wrapper = await openPets(week);
    expect(by(wrapper, "allergy").attributes("maxlength")).toBe("1000");
    expect(by(wrapper, "vaccination-upload").exists()).toBe(true);
  });
});

describe("order summary", () => {
  it("lists each priced line while the order is being built", async () => {
    const wrapper = await openPets(week);
    await toggle(wrapper, "service-card-8");
    const text = wrapper.get("aside").text();
    expect(text).toContain("VIP × 5 đêm");
    expect(text).toContain("Tắm");
    expect(text).toContain("150.000");
    expect(text).not.toContain("Milo");
    await click(wrapper, "add-pet");
    expect(wrapper.get("aside").text()).toContain("Milo: VIP × 5 đêm");
    expect(wrapper.get("aside").text()).toContain("Milo: Tắm");
  });

  it("shows rooms left per day only for Hotel orders", async () => {
    const wrapper = await openSpa();
    expect(by(wrapper, "room-2").exists()).toBe(false);
    await click(wrapper, "mode-hotel");
    await pickReturn(wrapper, "2035-01-04");
    expect(by(wrapper, "room-2").text()).toMatch(/Còn \d+ phòng/);
  });
});

const byId = (wrapper, id) => wrapper.get(`[id="${id}"]`);
const contact = { name: "Lan", phone: "0912345678", email: "lan@example.test" };
async function openReview(hotel = week, { sessions = 0, care = [] } = {}) {
  const wrapper = await openPets(hotel);
  if (sessions) await toggle(wrapper, "service-card-8");
  for (let i = 1; i < sessions; i++) await click(wrapper, "sessions-more-d8");
  if (sessions) await by(wrapper, "sessions-gap-d8").setValue(2);
  for (const task of care) await by(wrapper, `care-${task}`).setValue(true);
  await next(wrapper);
  await settle();
  for (const [field, value] of Object.entries(contact)) await by(wrapper, field).setValue(value);
  return wrapper;
}
const full = (errors) => api.createCustomerBooking.mockRejectedValueOnce({ success: false, errorCode: "CAPACITY_EXCEEDED", message: "Không đủ chỗ.", errors });

describe("review and submit", () => {
  it("lists what is sent and how the price adds up", async () => {
    const wrapper = await openReview({ from: "2035-01-01-1", to: "2035-01-06", shift: 2 }, { sessions: 2, care: ["AN_RIENG"] });
    const ticket = by(wrapper, "ticket").text();
    for (const text of ["T2 01/01", "T7 06/01", "5 đêm", "VIP × 5 đêm", "1.250.000", "Phụ thu trả ca chiều", "125.000", "Chăm sóc riêng × 5 đêm", "250.000", "Tắm × 2 buổi", "300.000"])
      expect(ticket).toContain(text);
    expect(wrapper.get("aside").text()).toContain("1.925.000");
    expect(by(wrapper, "deposit-estimate").text()).toContain("577.500");
  });

  it("shows the counter customer without asking for contact again", async () => {
    api.lookupCustomer.mockResolvedValue({ success: true, data: [{ maKhachHang: 7, hoTen: "Trần Lan", soDienThoai: "0912345678", email: "lan@test.vn", thuCung: [{ maThuCung: 11, tenThuCung: "Milo", loaiPet: "CHO", canNang: 4 }] }] });
    const wrapper = await open({ internalMode: true });
    await by(wrapper, "phone").setValue("0912345678");
    await vi.advanceTimersByTimeAsync(300);
    await flushPromises();
    await click(wrapper, "pet-suggestion-11");
    await chooseHotel(wrapper);
    await next(wrapper);
    await by(wrapper, "weight").setValue("4");
    await next(wrapper);
    expect(currentStep(wrapper)).toContain("Liên hệ");
    expect(by(wrapper, "contact-summary").text()).toContain("Trần Lan");
    expect(by(wrapper, "contact-summary").text()).toContain("0912345678");
  });

  it("asks the counter for the customer in step 1, where those fields are", async () => {
    const wrapper = await open({ internalMode: true });
    await chooseHotel(wrapper);
    await next(wrapper);
    expect(currentStep(wrapper)).toContain("Ngày và phòng");
    const links = wrapper.findAll('[role="alert"] a');
    expect(links.map(link => link.text())).toEqual(["Nhập họ tên.", "Số điện thoại cần đúng 10 số.", "Email chưa đúng, ví dụ ten@gmail.com."]);
    await links[1].trigger("click");
    expect(document.activeElement).toBe(by(wrapper, "phone").element);
  });

  it("keeps the server's reason on screen after the capacity check that follows", async () => {
    const wrapper = await openReview();
    api.createCustomerBooking.mockRejectedValueOnce({ success: false, errorCode: "VALIDATION_FAILED", message: "Email không hợp lệ.", errors: [] });
    await next(wrapper);
    expect(wrapper.get('[role="alert"]').text()).toContain("Email không hợp lệ.");
    api.callOperation.mockClear();
    await settle();
    expect(api.callOperation).toHaveBeenCalledTimes(1);
    expect(wrapper.get('[role="alert"]').text()).toContain("Email không hợp lệ.");
  });
});

describe("no capacity when submitting", () => {
  it("opens the step with the short session, names it and keeps everything", async () => {
    const wrapper = await openReview(week, { sessions: 3 });
    api.getStayAvailability.mockClear();
    full([{ field: "thuCung[0].dichVu[1].maKhungGio", message: "Sáng ngày 03/01/2035: Ca đã hết suất Spa." }]);
    await next(wrapper);

    expect(currentStep(wrapper)).toContain("Bé");
    const alert = wrapper.get('[role="alert"]');
    expect(document.activeElement).toBe(alert.element);
    expect(alert.text()).toContain("Milo · Tắm buổi 2");
    expect(alert.text()).toContain("Ca đã hết suất Spa");
    await alert.get("a").trigger("click");
    expect(document.activeElement).toBe(slotAt(wrapper, 1).element);
    expect(api.getStayAvailability).toHaveBeenCalledTimes(1);
    expect(by(wrapper, "pet-name").element.value).toBe("Milo");
    expect(by(wrapper, "name").element.value).toBe("Lan");
    expect(values(wrapper)).toEqual(["2035-01-01|1", "2035-01-03|1", "2035-01-05|1"]);

    await settle(); // the re-check must not wipe the message
    expect(wrapper.get('[role="alert"]').text()).toContain("Tắm buổi 2");
    await slotAt(wrapper, 1).setValue("2035-01-03|2");
    expect(wrapper.find('[role="alert"]').exists()).toBe(false);
    await next(wrapper);
    await settle();
    await next(wrapper);
    expect(api.createCustomerBooking).toHaveBeenCalledTimes(2);
    expect(api.createCustomerBooking.mock.calls[1][0].requestId).not.toBe(api.createCustomerBooking.mock.calls[0][0].requestId);
  });

  it.each([
    ["maKhungGio", "date-slot-section"],
    ["maKhungGioTra", "checkout-section"],
    ["thuCung[0].maLoaiPhong", "room-section"],
  ])("goes back to step 1 for %s", async (field, section) => {
    const wrapper = await openReview();
    full([{ field, message: "VIP đêm 03/01/2035 không đủ chỗ." }]);
    await next(wrapper);
    expect(currentStep(wrapper)).toContain("Ngày và phòng");
    const link = wrapper.get('[role="alert"] a');
    expect(link.attributes("href")).toBe(`#${section}`);
    expect(link.text()).toContain("VIP đêm 03/01/2035 không đủ chỗ.");
    await link.trigger("click");
    expect(byId(wrapper, section).element.contains(document.activeElement)).toBe(true);
  });

  it("starts at the earliest step and still lists the later problems", async () => {
    const wrapper = await openReview(week, { sessions: 2 });
    full([
      { field: "thuCung[0].dichVu[0].maKhungGio", message: "Sáng ngày 01/01/2035: Ca đã hết suất Spa." },
      { field: "thuCung[0].maLoaiPhong", message: "VIP đêm 03/01/2035 không đủ chỗ." },
    ]);
    await next(wrapper);
    expect(currentStep(wrapper)).toContain("Ngày và phòng");
    const alert = wrapper.get('[role="alert"]');
    expect(alert.findAll("li")).toHaveLength(2);
    expect(alert.findAll("a").map((a) => a.attributes("href"))).toEqual(["#room-section"]);
  });

  it("sends a Spa-only customer back to the intake shift", async () => {
    const wrapper = await openSpa();
    await next(wrapper);
    await by(wrapper, "pet-name").setValue("Milo");
    await by(wrapper, "weight").setValue("4");
    await toggle(wrapper, "service-card-8");
    await next(wrapper);
    await settle();
    for (const [field, value] of Object.entries(contact)) await by(wrapper, field).setValue(value);
    full([{ field: "thuCung[0].dichVu[0].maKhungGio", message: "Sáng ngày 02/01/2035: Ca đã hết suất Spa." }]);
    await next(wrapper);
    expect(currentStep(wrapper)).toContain("Ngày gửi");
    expect(wrapper.get('[role="alert"] a').attributes("href")).toBe("#date-slot-section");
  });

  it("goes to step 1 when the server names no field, e.g. a new holiday", async () => {
    const wrapper = await openReview();
    full([]);
    api.getStayAvailability.mockImplementation(stayResponse({ closed: ["2035-01-06"] }));
    await next(wrapper);
    expect(currentStep(wrapper)).toContain("Ngày và phòng");
    await settle();
    expect(wrapper.get('[role="alert"]').text()).toContain("Không đủ chỗ.");
  });

  it("reloads the numbers once when the check says the stay is full", async () => {
    const wrapper = await openPets(week);
    api.getStayAvailability.mockClear();
    api.getStayAvailability.mockImplementation(stayResponse({ rooms: { "2035-01-03": 0 } }));
    api.callOperation.mockResolvedValue({ success: true, data: { coTheDat: false, lyDo: "VIP đêm 03/01/2035 không đủ chỗ." } });
    await settle();
    await vi.advanceTimersByTimeAsync(3000);
    expect(api.getStayAvailability).toHaveBeenCalledTimes(1);
    expect(by(wrapper, "availability-error").text()).toContain("03/01/2035");
    expect(by(wrapper, "room-2").text()).toContain("Hết phòng đêm 03/01");
  });

  it("reloads the numbers with the refresh button", async () => {
    const wrapper = await openPets(week);
    api.callOperation.mockResolvedValue({ success: true, data: { coTheDat: false, lyDo: "VIP đêm 03/01/2035 không đủ chỗ." } });
    await settle();
    await vi.advanceTimersByTimeAsync(3000);
    api.getStayAvailability.mockClear();
    api.callOperation.mockClear();
    api.callOperation.mockResolvedValue({ success: true, data: { coTheDat: true } });
    await click(wrapper, "availability");
    await flushPromises();
    expect(api.getStayAvailability).toHaveBeenCalledTimes(1);
    expect(api.callOperation).toHaveBeenCalledTimes(1);
  });

  it("keeps the same request and step after a timeout", async () => {
    const wrapper = await openReview();
    api.createCustomerBooking.mockRejectedValueOnce({ message: "Mất kết nối" });
    await next(wrapper);
    expect(currentStep(wrapper)).toContain("Liên hệ");
    expect(by(wrapper, "back").attributes("disabled")).toBeDefined();
    await next(wrapper);
    const [first, second] = api.createCustomerBooking.mock.calls;
    expect(second[0]).toEqual(first[0]);
  });
});
