// @vitest-environment jsdom
import { flushPromises, mount } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { beforeEach, expect, it, vi } from "vitest";
import { addDays, localDate } from "@/utils/dates";

const api = vi.hoisted(() => ({ getRoomCalendar: vi.fn(), catalog: vi.fn(), getStayAvailability: vi.fn() }));
vi.mock("@/services/api/bookingService", () => ({ bookingService: api }));
vi.mock("@/services/api/catalogService", () => ({ catalogService: api }));

import RoomCalendarView from "@/views/shared/RoomCalendarView.vue";
import { useWorkspaceStore } from "@/stores/workspace";

const today = localDate();
const cell = (ngay, suatConLai, dangGiu = [], maLoaiPhong = 1, tenPhong = "Standard") => ({
  maLoaiPhong, tenPhong, ngay, tongSuat: 3, suatConLai, dangGiu,
});
const bong = { maDon: 31, maChiTietDon: 41, tenThuCung: "Bông" };
const mun = { maDon: 32, maChiTietDon: 42, tenThuCung: "Mun" };

// Server order is not promised by the contract, so the fixture is deliberately shuffled.
const calendar = ({ tuNgay }) => ({
  success: true,
  data: [
    cell(addDays(tuNgay, 1), 3),
    cell(tuNgay, 0, [], 2, "Suite"),
    cell(tuNgay, 1, [bong, mun]),
    cell(addDays(tuNgay, 1), 2, [], 2, "Suite"),
  ],
});

let pinia;
beforeEach(() => {
  vi.resetAllMocks();
  pinia = createPinia();
  setActivePinia(pinia);
  api.getRoomCalendar.mockImplementation(async (query) => calendar(query));
  api.catalog.mockResolvedValue({ success: true, data: { rooms: [{ maLoaiPhong: 1, giaTheoNgay: 250000 }] } });
  api.getStayAvailability.mockImplementation(async ({ tuNgay }) => ({
    success: true, data: [{ ngay: tuNgay, ngayNghi: false }, { ngay: addDays(tuNgay, 1), ngayNghi: true }],
  }));
});

async function open() {
  const wrapper = mount(RoomCalendarView, { global: { plugins: [pinia] }, attachTo: document.body });
  await flushPromises();
  return wrapper;
}
const at = (wrapper, room, day) => wrapper.get(`[data-testid="room-cell-${room}-${day}"]`);

it("loads 14 days from today and shows held/total per room type and day", async () => {
  const wrapper = await open();
  expect(api.getRoomCalendar).toHaveBeenCalledWith({ tuNgay: today, denNgay: addDays(today, 13) });
  expect(at(wrapper, 1, today).text()).toBe("2/3Còn 1");
  expect(at(wrapper, 2, today).text()).toBe("3/3Đầy");
  expect(at(wrapper, 1, addDays(today, 1)).text()).toBe("0/3Còn 3");
  expect(at(wrapper, 2, addDays(today, 1)).text()).toBe("1/3Còn 2");
  expect(wrapper.findAll("tbody th").map((th) => th.text())).toEqual(["Standard250.000 đ/đêm", "Suite"]);
  wrapper.unmount();
});

it("marks the closed days in the heading", async () => {
  const wrapper = await open();
  const heads = wrapper.findAll("thead th").map((th) => th.text());
  expect(heads[1]).not.toContain("Nghỉ");
  expect(heads[2]).toContain("Nghỉ");
  wrapper.unmount();
});

it("still shows the rooms when prices and closed days cannot be loaded", async () => {
  api.catalog.mockRejectedValue({ message: "Mất mạng" });
  api.getStayAvailability.mockRejectedValue({ message: "Mất mạng" });
  const wrapper = await open();
  expect(at(wrapper, 1, today).text()).toContain("2/3");
  expect(wrapper.find('[role="alert"]').exists()).toBe(false);
  wrapper.unmount();
});

it("asks for closed days only inside the 90 days the server knows", async () => {
  const wrapper = await open();
  await wrapper.get('[data-testid="calendar-start"]').setValue(addDays(today, 85));
  await flushPromises();
  expect(api.getStayAvailability).toHaveBeenLastCalledWith({ tuNgay: addDays(today, 85), denNgay: addDays(today, 90) });
  const calls = api.getStayAvailability.mock.calls.length;
  await wrapper.get('[data-testid="calendar-start"]').setValue(addDays(today, 100));
  await flushPromises();
  expect(api.getStayAvailability).toHaveBeenCalledTimes(calls);
  wrapper.unmount();
});

it("says the numbers are counted per room type, not per physical room", async () => {
  const wrapper = await open();
  expect(wrapper.text()).toContain("đếm theo loại phòng");
  expect(wrapper.text()).toContain("không có số phòng vật lý");
  wrapper.unmount();
});

it("shows the pets holding the clicked cell and moves focus to them", async () => {
  const wrapper = await open();
  expect(wrapper.find('[data-testid="room-cell-detail"]').exists()).toBe(false);
  await at(wrapper, 1, today).trigger("click");
  const detail = wrapper.get('[data-testid="room-cell-detail"]');
  expect(detail.text()).toContain("Standard");
  expect(detail.text()).toContain("Bông");
  expect(detail.text()).toContain("#31");
  expect(detail.text()).toContain("Mun");
  expect(detail.text()).toContain("#32");
  expect(at(wrapper, 1, today).attributes("aria-pressed")).toBe("true");
  expect(document.activeElement).toBe(detail.get("h2").element);
  await at(wrapper, 1, today).trigger("click"); // the same cell again closes it
  expect(wrapper.find('[data-testid="room-cell-detail"]').exists()).toBe(false);
  expect(at(wrapper, 1, today).attributes("aria-pressed")).toBe("false");
  wrapper.unmount();
});

it("says so when nobody holds the clicked cell", async () => {
  const wrapper = await open();
  await at(wrapper, 1, addDays(today, 1)).trigger("click");
  expect(wrapper.get('[data-testid="room-cell-detail"]').text()).toContain("Chưa có bé nào giữ phòng đêm này.");
  wrapper.unmount();
});

it("names each cell for screen readers", async () => {
  const wrapper = await open();
  const label = at(wrapper, 1, today).attributes("aria-label");
  expect(label).toContain("Standard");
  expect(label).toContain("đã giữ 2 trên 3");
  wrapper.unmount();
});

it("moves by 14 days and closes the open cell", async () => {
  const wrapper = await open();
  await at(wrapper, 1, today).trigger("click");
  await wrapper.get('[data-testid="calendar-next"]').trigger("click");
  await flushPromises();
  expect(api.getRoomCalendar).toHaveBeenLastCalledWith({ tuNgay: addDays(today, 14), denNgay: addDays(today, 27) });
  expect(wrapper.find('[data-testid="room-cell-detail"]').exists()).toBe(false);
  await wrapper.get('[data-testid="calendar-prev"]').trigger("click");
  await flushPromises();
  expect(api.getRoomCalendar).toHaveBeenLastCalledWith({ tuNgay: today, denNgay: addDays(today, 13) });
  wrapper.unmount();
});

it("jumps to a chosen start date and ignores an emptied one", async () => {
  const wrapper = await open();
  const input = wrapper.get('[data-testid="calendar-start"]');
  await input.setValue(addDays(today, 30));
  await flushPromises();
  expect(api.getRoomCalendar).toHaveBeenLastCalledWith({ tuNgay: addDays(today, 30), denNgay: addDays(today, 43) });
  const calls = api.getRoomCalendar.mock.calls.length;
  await input.setValue("");
  await flushPromises();
  expect(api.getRoomCalendar).toHaveBeenCalledTimes(calls);
  expect(input.element.value).toBe(addDays(today, 30));
  wrapper.unmount();
});

it("shows only the latest answer when ranges are switched quickly", async () => {
  const wrapper = await open();
  let resolveSlow;
  api.getRoomCalendar.mockImplementationOnce(() => new Promise((resolve) => { resolveSlow = resolve; }));
  await wrapper.get('[data-testid="calendar-start"]').setValue(addDays(today, 20));
  await wrapper.get('[data-testid="calendar-start"]').setValue(addDays(today, 40));
  await flushPromises();
  resolveSlow(calendar({ tuNgay: addDays(today, 20) }));
  await flushPromises();
  expect(wrapper.find(`[data-testid="room-cell-1-${addDays(today, 40)}"]`).exists()).toBe(true);
  expect(wrapper.find(`[data-testid="room-cell-1-${addDays(today, 20)}"]`).exists()).toBe(false);
  wrapper.unmount();
});

it("announces a 403 and drops the old numbers", async () => {
  const wrapper = await open();
  api.getRoomCalendar.mockRejectedValueOnce({ success: false, errorCode: "FORBIDDEN", message: "Không có quyền." });
  await wrapper.get('[data-testid="calendar-reload"]').trigger("click");
  await flushPromises();
  expect(wrapper.get('[role="alert"]').text()).toContain("Không có quyền truy cập (403)");
  expect(wrapper.find("table").exists()).toBe(false);
  wrapper.unmount();
});

it("recovers with Tải lại after a failure", async () => {
  api.getRoomCalendar.mockRejectedValueOnce({ success: false, message: "Mất kết nối." });
  const wrapper = await open();
  expect(wrapper.get('[role="alert"]').text()).toContain("Mất kết nối.");
  await wrapper.get('[data-testid="calendar-reload"]').trigger("click");
  await flushPromises();
  expect(wrapper.find('[role="alert"]').exists()).toBe(false);
  expect(at(wrapper, 1, today).text()).toBe("2/3Còn 1");
  wrapper.unmount();
});

it("clears pet names as soon as the signed-in scope changes", async () => {
  const wrapper = await open();
  await at(wrapper, 1, today).trigger("click");
  useWorkspaceStore().scopeEpoch++;
  await flushPromises();
  expect(wrapper.text()).not.toContain("Bông");
  expect(wrapper.find("table").exists()).toBe(false);
  wrapper.unmount();
});
