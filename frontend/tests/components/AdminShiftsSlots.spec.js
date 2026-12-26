// @vitest-environment jsdom
import { flushPromises, mount } from "@vue/test-utils";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import AdminShiftsSlotsView from "../../src/views/admin/AdminShiftsSlotsView.vue";

const svc = vi.hoisted(() => ({
  getCapacitySettings: vi.fn(),
  getSlots: vi.fn(),
  putShift: vi.fn(),
  putSlot: vi.fn(),
  putHoliday: vi.fn(),
}));
vi.mock("../../src/services/api/adminConfigService", () => ({ adminConfigService: svc }));

const settings = () => ({
  success: true,
  data: {
    ca: [
      { maCa: 1, tenCa: "Ca sáng", gioBatDau: "08:00:00", gioKetThuc: "12:00:00", sucChuaPet: 10, tranPhut: 600, dangHoatDong: true },
      { maCa: 2, tenCa: "Ca chiều", gioBatDau: "13:00:00", gioKetThuc: "17:00:00", sucChuaPet: 8, tranPhut: 480, dangHoatDong: true },
      { maCa: 3, tenCa: "Ca tối", gioBatDau: "18:00:00", gioKetThuc: "20:00:00", sucChuaPet: 4, tranPhut: 120, dangHoatDong: false },
    ],
    loaiPhong: [],
    ngayNghi: [{ ngay: "2026-12-14", nghiNhanKhach: true, lyDo: "Bảo trì" }],
    extension: { otpEmail: true, cocHotel: false, giuCho: false, phienBan: 1 },
  },
});
const slots = () => ({
  success: true,
  data: [
    { maKhungGio: 50, ngay: "2026-12-12", maCa: 1, moNhanKhach: true, tongSlot: 10, slotDaDat: 3, phutDaGiu: 90, tranPhut: 600 },
    { maKhungGio: 51, ngay: "2026-12-14", maCa: 1, moNhanKhach: false, tongSlot: 10, slotDaDat: 0, phutDaGiu: 0, tranPhut: 600 },
  ],
});

const DialogStub = { props: ["visible"], template: '<section v-if="visible" data-testid="dialog"><slot /></section>' };

async function mountView() {
  const wrapper = mount(AdminShiftsSlotsView, { global: { stubs: { Dialog: DialogStub } }, attachTo: document.body });
  await flushPromises();
  return wrapper;
}
const byText = (wrapper, selector, text) => wrapper.findAll(selector).find((el) => el.text().trim() === text);
const cell = (wrapper, label) => wrapper.get(`[aria-label="${label}"]`);
const dialog = (wrapper) => wrapper.get('[data-testid="dialog"]');

beforeEach(() => {
  vi.useFakeTimers({ toFake: ["Date"] });
  vi.setSystemTime(new Date("2026-12-11T18:00:00Z"));
  Object.values(svc).forEach((fn) => fn.mockReset());
  svc.getCapacitySettings.mockImplementation(() => Promise.resolve(settings()));
  svc.getSlots.mockImplementation(() => Promise.resolve(slots()));
  vi.spyOn(crypto, "randomUUID").mockReturnValueOnce("id-1").mockReturnValueOnce("id-2").mockReturnValue("id-n");
});

afterEach(() => {
  vi.useRealTimers();
  vi.restoreAllMocks();
  document.body.innerHTML = "";
});

describe("AdminShiftsSlotsView — slot", () => {
  it.each([120, 0, null])("shows verified minutes independently of seats: %s", async (minutes) => {
    const response = slots();
    Object.assign(response.data[0], { phutConLai: minutes, slotDaDat: 10 });
    svc.getSlots.mockResolvedValueOnce(response);
    const wrapper = await mountView();
    const target = cell(wrapper, "12/12/2026 – Ca sáng");
    if (minutes === null) expect(target.text()).not.toContain("theo công suất ca");
    else expect(target.text()).toContain(`Còn ${minutes} phút theo công suất ca`);
  });

  it("shows the saved values while a draft differs and handles a new slot", async () => {
    const wrapper = await mountView();
    const target = cell(wrapper, "12/12/2026 – Ca sáng");
    const minutes = target.get('input[name="tranPhut"]');
    await minutes.setValue("480");
    expect(target.get('[role="status"]').text()).toContain("Chưa lưu. Đang áp dụng: 10 chỗ, 600 phút.");
    await minutes.setValue("600");
    expect(target.text()).not.toContain("Chưa lưu");
    const empty = cell(wrapper, "13/12/2026 – Ca sáng");
    await byText(empty, "button", "Tạo slot").trigger("click");
    expect(empty.text()).toContain("Chưa tạo");
  });

  it("does not claim old values after PUT succeeds but GET fails", async () => {
    const initial = slots();
    initial.data[0].phutConLai = 120;
    svc.getSlots.mockResolvedValueOnce(initial);
    const wrapper = await mountView();
    const target = cell(wrapper, "12/12/2026 – Ca sáng");
    expect(target.text()).toContain("Còn 120 phút");
    await target.get('input[name="tranPhut"]').setValue("700");
    let finish;
    svc.putSlot.mockImplementationOnce(() => new Promise(resolve => { finish = resolve; }));
    svc.getSlots.mockRejectedValueOnce(new Error("Lỗi đọc ca"));
    await byText(target, "button", "Lưu").trigger("click");
    expect(wrapper.text()).toContain("Đang xử lý");
    expect(target.text()).not.toContain("Đang áp dụng");
    finish({ success: true });
    await flushPromises();
    expect(wrapper.text()).toContain("Lỗi đọc ca");
    expect(target.text()).not.toContain("Đang áp dụng");
    expect(target.text()).not.toContain("90/600");
    expect(target.text()).not.toContain("Còn 120 phút");
    const saved = slots();
    saved.data[0].tranPhut = 700;
    saved.data[0].phutConLai = 180;
    svc.getSlots.mockResolvedValueOnce(saved);
    await byText(wrapper, "button", "Thử lại").trigger("click");
    await flushPromises();
    expect(target.text()).toContain("90/700");
    expect(target.text()).toContain("Còn 180 phút");
    expect(target.text()).not.toContain("Chưa lưu");
    expect(svc.putSlot).toHaveBeenCalledTimes(1);
  });
  it("defaults to today in Vietnam and 7 days", async () => {
    await mountView();
    expect(svc.getSlots).toHaveBeenCalledWith({ tuNgay: "2026-12-12", denNgay: "2026-12-18" });
  });

  it("range above 31 days is blocked client-side", async () => {
    const wrapper = await mountView();
    svc.getSlots.mockClear();
    await wrapper.get('input[name="soNgay"]').setValue("32");
    await wrapper.get('form[aria-label="Chọn khoảng ngày"]').trigger("submit");
    await flushPromises();
    expect(svc.getSlots).not.toHaveBeenCalled();
    expect(wrapper.get('form[aria-label="Chọn khoảng ngày"]').text()).toContain("tối đa 31 ngày");
    await wrapper.get('input[name="soNgay"]').setValue("31");
    await wrapper.get('form[aria-label="Chọn khoảng ngày"]').trigger("submit");
    await flushPromises();
    expect(svc.getSlots).toHaveBeenCalledWith({ tuNgay: "2026-12-12", denNgay: "2027-01-11" });
  });

  it("only active shifts become columns", async () => {
    const wrapper = await mountView();
    expect(wrapper.find('[aria-label="12/12/2026 – Ca tối"]').exists()).toBe(false);
    expect(wrapper.find('[aria-label="12/12/2026 – Ca chiều"]').exists()).toBe(true);
  });

  it("cell shows booked over total and tongSlot min equals slotDaDat", async () => {
    const wrapper = await mountView();
    const target = cell(wrapper, "12/12/2026 – Ca sáng");
    expect(target.text()).toContain("3/10");
    expect(target.text()).toContain("90/600");
    expect(target.get('input[name="tongSlot"]').attributes("min")).toBe("3");
    expect(target.get('input[name="tranPhut"]').attributes("min")).toBe("90");
  });

  it("keeps a new slot and its retry available when a range reload is requested after timeout", async () => {
    svc.putSlot.mockRejectedValueOnce(new Error("Timeout")).mockResolvedValueOnce({ success: true });
    const wrapper = await mountView();
    const target = cell(wrapper, "13/12/2026 – Ca sáng");
    await byText(target, "button", "Tạo slot").trigger("click");
    await target.get('input[name="tongSlot"]').setValue("5");
    await byText(target, "button", "Lưu").trigger("click");
    await flushPromises();
    await wrapper.get('form[aria-label="Chọn khoảng ngày"]').trigger("submit");
    await flushPromises();
    expect(svc.getSlots).toHaveBeenCalledTimes(1);
    expect(byText(wrapper, "button", "Xem slot").attributes("disabled")).toBeDefined();
    await byText(target, "button", "Thử lại").trigger("click");
    await flushPromises();
    expect(svc.putSlot.mock.calls.map(([, , body]) => [body.requestId, body.tongSlot])).toEqual([["id-1", 5], ["id-1", 5]]);
    expect(byText(wrapper, "button", "Xem slot").attributes("disabled")).toBeUndefined();
  });

  it("empty cell can create slot", async () => {
    svc.putSlot.mockResolvedValue({ success: true, data: {}, message: "Lưu khung giờ thành công." });
    const wrapper = await mountView();
    const target = cell(wrapper, "13/12/2026 – Ca sáng");
    await byText(target, "button", "Tạo slot").trigger("click");
    await target.get('input[name="tongSlot"]').setValue("5");
    await target.get('input[name="tranPhut"]').setValue("300");
    await byText(target, "button", "Lưu").trigger("click");
    await flushPromises();
    expect(svc.putSlot).toHaveBeenCalledWith("2026-12-13", 1, { requestId: "id-1", moNhanKhach: true, tongSlot: 5, tranPhut: 300 });
    expect(svc.getSlots).toHaveBeenCalledTimes(2);
  });

  it("reducing capacity asks confirmation", async () => {
    svc.putSlot.mockResolvedValue({ success: true, data: {}, message: "ok" });
    const wrapper = await mountView();
    const target = cell(wrapper, "12/12/2026 – Ca sáng");
    await target.get('input[name="tongSlot"]').setValue("8");
    await byText(target, "button", "Lưu").trigger("click");
    expect(svc.putSlot).not.toHaveBeenCalled();
    await dialog(wrapper).get("form").trigger("submit");
    await flushPromises();
    expect(svc.putSlot).toHaveBeenCalledWith("2026-12-12", 1, { requestId: "id-1", moNhanKhach: true, tongSlot: 8, tranPhut: 600 });
  });

  it("backend 400 maps to cell field", async () => {
    svc.putSlot.mockRejectedValue({ errorCode: "VALIDATION_FAILED", message: "Dữ liệu không hợp lệ.", errors: [{ field: "tongSlot", message: "Không thấp hơn số đã đặt." }] });
    const wrapper = await mountView();
    const target = cell(wrapper, "12/12/2026 – Ca sáng");
    await target.get('input[name="tranPhut"]').setValue("700");
    await byText(target, "button", "Lưu").trigger("click");
    await flushPromises();
    expect(cell(wrapper, "12/12/2026 – Ca sáng").text()).toContain("Không thấp hơn số đã đặt.");
    expect(cell(wrapper, "12/12/2026 – Ca sáng").get('input[name="tongSlot"]').attributes("aria-invalid")).toBe("true");
  });

  it("retry after 503 reuses requestId", async () => {
    svc.putSlot
      .mockRejectedValueOnce({ errorCode: "TEMPORARY_FAILURE", message: "Hệ thống đang bận." })
      .mockResolvedValueOnce({ success: true, data: {}, message: "ok" });
    const wrapper = await mountView();
    const target = cell(wrapper, "12/12/2026 – Ca sáng");
    await target.get('input[name="tranPhut"]').setValue("700");
    await byText(target, "button", "Lưu").trigger("click");
    await flushPromises();
    const after = cell(wrapper, "12/12/2026 – Ca sáng");
    expect(after.text()).not.toContain("Đang áp dụng");
    expect(after.get('input[name="tranPhut"]').attributes("disabled")).toBeDefined();
    expect(byText(cell(wrapper, "13/12/2026 – Ca chiều"), "button", "Tạo slot").attributes("disabled")).toBeDefined();
    await byText(after, "button", "Thử lại").trigger("click");
    await flushPromises();
    expect(svc.putSlot.mock.calls.map((c) => c[2].requestId)).toEqual(["id-1", "id-1"]);
  });

  it("holiday cell cannot open intake", async () => {
    const wrapper = await mountView();
    const target = cell(wrapper, "14/12/2026 – Ca sáng");
    expect(target.text()).toContain("Ngày nghỉ");
    expect(target.get('input[name="moNhanKhach"]').attributes("disabled")).toBeDefined();
    expect(target.text()).toContain("Bỏ ngày nghỉ trước");
  });
});

describe("AdminShiftsSlotsView — ngày nghỉ", () => {
  it("add holiday requires reason", async () => {
    svc.putHoliday.mockResolvedValue({ success: true, data: {}, message: "ok" });
    const wrapper = await mountView();
    await wrapper.get('input[name="ngayNghiMoi"]').setValue("2026-12-24");
    await byText(wrapper, "button", "Thêm ngày nghỉ").trigger("click");
    const submit = dialog(wrapper).get('button[type="submit"]');
    expect(submit.attributes("disabled")).toBeDefined();
    await dialog(wrapper).get("textarea").setValue("Noel");
    await dialog(wrapper).get("form").trigger("submit");
    await flushPromises();
    expect(svc.putHoliday).toHaveBeenCalledWith("2026-12-24", { requestId: "id-1", nghiNhanKhach: true, lyDo: "Noel" });
    expect(svc.getCapacitySettings).toHaveBeenCalledTimes(2);
  });

  it("remove holiday sends nghiNhanKhach false with reason", async () => {
    svc.putHoliday.mockResolvedValue({ success: true, data: {}, message: "ok" });
    const wrapper = await mountView();
    const row = wrapper.get('[data-testid="holiday-row"]');
    expect(row.text()).toContain("Bảo trì");
    await byText(row, "button", "Bỏ ngày nghỉ").trigger("click");
    await dialog(wrapper).get("textarea").setValue("Mở lại");
    await dialog(wrapper).get("form").trigger("submit");
    await flushPromises();
    expect(svc.putHoliday).toHaveBeenCalledWith("2026-12-14", { requestId: "id-1", nghiNhanKhach: false, lyDo: "Mở lại" });
  });

  it("shows the hotel note", async () => {
    const wrapper = await mountView();
    expect(wrapper.text()).toContain("Hotel đang lưu trú vẫn trực");
  });
});

describe("AdminShiftsSlotsView — ca", () => {
  const shiftRow = (wrapper, index = 0) => wrapper.findAll('[data-testid="shift-row"]')[index];

  it("edit shift sends the full body", async () => {
    svc.putShift.mockResolvedValue({ success: true, data: {}, message: "ok" });
    const wrapper = await mountView();
    await shiftRow(wrapper).get('input[name="tenCa"]').setValue("Ca sớm");
    await byText(shiftRow(wrapper), "button", "Lưu ca").trigger("click");
    await flushPromises();
    expect(svc.putShift).toHaveBeenCalledWith(1, {
      requestId: "id-1", tenCa: "Ca sớm", gioBatDau: "08:00:00", gioKetThuc: "12:00:00",
      sucChuaPet: 10, tranPhut: 600, dangHoatDong: true,
    });
    expect(svc.getCapacitySettings).toHaveBeenCalledTimes(2);
  });

  it("reducing shift capacity asks confirmation", async () => {
    svc.putShift.mockResolvedValue({ success: true, data: {}, message: "ok" });
    const wrapper = await mountView();
    await shiftRow(wrapper).get('input[name="sucChuaPet"]').setValue("6");
    await byText(shiftRow(wrapper), "button", "Lưu ca").trigger("click");
    expect(svc.putShift).not.toHaveBeenCalled();
    await dialog(wrapper).get("form").trigger("submit");
    await flushPromises();
    expect(svc.putShift).toHaveBeenCalledWith(1, expect.objectContaining({ requestId: "id-1", sucChuaPet: 6 }));
  });

  it("deactivating a shift asks confirmation", async () => {
    svc.putShift.mockResolvedValue({ success: true, data: {}, message: "ok" });
    const wrapper = await mountView();
    await shiftRow(wrapper).get('input[name="dangHoatDong"]').setValue(false);
    await byText(shiftRow(wrapper), "button", "Lưu ca").trigger("click");
    expect(svc.putShift).not.toHaveBeenCalled();
    expect(wrapper.find('[data-testid="dialog"]').exists()).toBe(true);
  });
});

describe("AdminShiftsSlotsView — review nits", () => {
  const shiftRow = (wrapper, index = 0) => wrapper.findAll('[data-testid="shift-row"]')[index];

  it("lowering a shift's tranPhut asks confirmation", async () => {
    svc.putShift.mockResolvedValue({ success: true, data: {}, message: "ok" });
    const wrapper = await mountView();
    await shiftRow(wrapper).get('input[name="tranPhut"]').setValue("300");
    await byText(shiftRow(wrapper), "button", "Lưu ca").trigger("click");
    expect(svc.putShift).not.toHaveBeenCalled();
    expect(wrapper.find('[data-testid="dialog"]').exists()).toBe(true);
  });

  it("saving one shift keeps unsaved edits in other shifts", async () => {
    svc.putShift.mockResolvedValue({ success: true, data: {}, message: "ok" });
    const wrapper = await mountView();
    await shiftRow(wrapper, 1).get('input[name="tenCa"]').setValue("Chiều mới");
    await shiftRow(wrapper, 0).get('input[name="tenCa"]').setValue("Ca sớm");
    await byText(shiftRow(wrapper, 0), "button", "Lưu ca").trigger("click");
    await flushPromises();
    expect(svc.getCapacitySettings).toHaveBeenCalledTimes(2);
    expect(shiftRow(wrapper, 1).get('input[name="tenCa"]').element.value).toBe("Chiều mới");
    expect(shiftRow(wrapper, 0).get('input[name="tenCa"]').element.value).toBe("Ca sáng");
  });

  it("Lưu ca is disabled until the shift changes", async () => {
    const wrapper = await mountView();
    const save = () => byText(shiftRow(wrapper), "button", "Lưu ca");
    expect(save().attributes("disabled")).toBeDefined();
    await shiftRow(wrapper).get('input[name="tenCa"]').setValue("Ca sớm");
    expect(save().attributes("disabled")).toBeUndefined();
  });

  it("saving one slot keeps unsaved edits in other cells", async () => {
    svc.putSlot.mockResolvedValue({ success: true, data: {}, message: "ok" });
    const wrapper = await mountView();
    await cell(wrapper, "12/12/2026 – Ca sáng").get('input[name="tranPhut"]').setValue("700");
    const target = cell(wrapper, "13/12/2026 – Ca sáng");
    await byText(target, "button", "Tạo slot").trigger("click");
    svc.getSlots.mockImplementation(() => {
      const next = slots();
      next.data.push({ maKhungGio: 52, ngay: "2026-12-13", maCa: 1, moNhanKhach: true, tongSlot: 10, slotDaDat: 0, phutDaGiu: 0, tranPhut: 600 });
      return Promise.resolve(next);
    });
    await byText(target, "button", "Lưu").trigger("click");
    await flushPromises();
    expect(svc.getSlots).toHaveBeenCalledTimes(2);
    expect(cell(wrapper, "12/12/2026 – Ca sáng").get('input[name="tranPhut"]').element.value).toBe("700");
    expect(cell(wrapper, "12/12/2026 – Ca sáng").text()).toContain("Đang áp dụng: 10 chỗ, 600 phút.");
    expect(cell(wrapper, "13/12/2026 – Ca sáng").text()).toContain("0/10");
    expect(cell(wrapper, "13/12/2026 – Ca sáng").text()).not.toContain("Chưa tạo");
  });

  it("holiday buttons stay locked while a holiday write is uncertain", async () => {
    svc.putHoliday.mockRejectedValueOnce({ errorCode: "TEMPORARY_FAILURE", message: "Hệ thống đang bận." });
    const wrapper = await mountView();
    await wrapper.get('input[name="ngayNghiMoi"]').setValue("2026-12-24");
    await byText(wrapper, "button", "Thêm ngày nghỉ").trigger("click");
    await dialog(wrapper).get("textarea").setValue("Noel");
    await dialog(wrapper).get("form").trigger("submit");
    await flushPromises();
    expect(byText(wrapper, "button", "Thêm ngày nghỉ").attributes("disabled")).toBeDefined();
    expect(byText(wrapper.get('[data-testid="holiday-row"]'), "button", "Bỏ ngày nghỉ").attributes("disabled")).toBeDefined();
  });

  it("slot cell group is an inner element, not the table cell", async () => {
    const wrapper = await mountView();
    const group = cell(wrapper, "12/12/2026 – Ca sáng");
    expect(group.element.tagName).not.toBe("TD");
    expect(group.attributes("role")).toBe("group");
    expect(wrapper.findAll("td[role]")).toHaveLength(0);
  });
});
