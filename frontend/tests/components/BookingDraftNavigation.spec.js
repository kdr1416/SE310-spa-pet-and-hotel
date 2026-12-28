// @vitest-environment jsdom
import { mount, flushPromises } from "@vue/test-utils";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { createMemoryHistory, createRouter } from "vue-router";

const api = vi.hoisted(() => ({
  catalog: vi.fn(), getStayAvailability: vi.fn(), callOperation: vi.fn(), createCustomerBooking: vi.fn(),
}));
vi.mock("../../src/services/api/httpClient", () => ({ IS_MOCK_ENABLED: false }));
vi.mock("../../src/services/api/catalogService", () => ({ catalogService: api }));
vi.mock("../../src/services/api/operationClient", () => ({ callOperation: api.callOperation }));
vi.mock("../../src/services/api/bookingService", () => ({ bookingService: {}, createCustomerBooking: api.createCustomerBooking }));

import CustomerLayout from "../../src/layouts/CustomerLayout.vue";
import CustomerBookingView from "../../src/views/customer/CustomerBookingView.vue";
import { next, pickSlot, stayResponse, toggle } from "../fixtures/stayBooking";

let wrapper, router;
const field = (id) => wrapper.get(`[data-testid="${id}"]`);
const service = (id) => ({ id, tenDichVu: `Dịch vụ ${id}`, isActive: true, loaiDichVu: "SPA", thoiLuongPhut: 60, bangGia: [] });

async function go(move) {
  await move();
  await vi.advanceTimersByTimeAsync(1);
  await flushPromises();
}
const back = () => go(() => router.back());
const forward = () => go(() => router.forward());

beforeEach(async () => {
  vi.useFakeTimers({ toFake: ["Date", "setTimeout", "clearTimeout"] });
  vi.setSystemTime(new Date("2035-01-01T01:00:00Z"));
  vi.resetAllMocks();
  api.catalog.mockResolvedValue({ success: true, data: { services: [service(8), service(9)], khoangSize: [], combos: [], rooms: [{ id: 2, tenPhong: "VIP", isActive: true, giaTheoNgay: 200000 }] } });
  api.getStayAvailability.mockImplementation(stayResponse());
  api.callOperation.mockResolvedValue({ success: true, data: { coTheDat: true, slotConLai: 4, phutConLai: 180 } });
  router = createRouter({ history: createMemoryHistory(), routes: [{ path: "/", component: CustomerLayout, children: [
    { path: "", component: { template: "<p>Trang chủ</p>" } },
    { path: "booking", component: CustomerBookingView },
  ] }] });
  await router.push("/");
  wrapper = mount({ template: "<RouterView />" }, { global: { plugins: [router], stubs: { PublicNavbar: true, PublicFooter: true } } });
  await go(() => router.push("/booking"));
});
afterEach(() => { wrapper.unmount(); vi.useRealTimers(); });

async function toPets() {
  await field("mode-spa").trigger("click");
  await pickSlot(wrapper, "2035-01-03-1");
  await next(wrapper);
}

it("keeps the step and typed data across Back and Forward, and reloads what may be stale", async () => {
  await toPets();
  await field("pet-name").setValue("Milo");
  await field("weight").setValue("4.9");
  await back();
  expect(wrapper.text()).toContain("Trang chủ");
  api.getStayAvailability.mockClear();
  api.catalog.mockClear();
  await forward();
  expect(field("pet-name").element.value).toBe("Milo");
  expect(field("weight").element.value).toBe("4.9");
  expect(api.getStayAvailability).toHaveBeenCalledTimes(1);
  expect(api.catalog).toHaveBeenCalledTimes(1);
});

it("loads once on the first visit", () => {
  expect(api.getStayAvailability).toHaveBeenCalledTimes(1);
  expect(api.catalog).toHaveBeenCalledTimes(1);
});

it("checks the capacity again when the visitor returns to a complete draft", async () => {
  await toPets();
  await field("weight").setValue("4");
  await toggle(wrapper, "service-card-8");
  await vi.advanceTimersByTimeAsync(250);
  await back();
  api.callOperation.mockClear();
  await forward();
  await vi.advanceTimersByTimeAsync(250);
  expect(api.callOperation).toHaveBeenCalledTimes(1);
});

it("starts a new form when another service is chosen on the services page", async () => {
  await go(() => router.push("/booking?dichVu=8"));
  await go(() => router.push("/"));
  await go(() => router.push("/booking?dichVu=9"));
  await pickSlot(wrapper, "2035-01-03-1");
  await next(wrapper);
  expect(field("service-card-9").element.checked).toBe(true);
  expect(field("service-card-8").element.checked).toBe(false);
});

it("opens a blank form after a finished booking was seen", async () => {
  await toPets();
  wrapper.findComponent({ name: "LiveSpaBookingForm" }).vm.$emit("created", { trackingCode: "ABCD1234" });
  await flushPromises();
  expect(wrapper.text()).toContain("ABCD1234");
  await go(() => router.push("/"));
  await go(() => router.push("/booking"));
  expect(wrapper.text()).not.toContain("ABCD1234");
  expect(wrapper.find("form").exists()).toBe(true);
});

it("still shows the confirmation when the booking finished while the visitor was away", async () => {
  const form = wrapper.findComponent({ name: "LiveSpaBookingForm" });
  await back();
  form.vm.$emit("created", { trackingCode: "ABCD1234" });
  await forward();
  expect(wrapper.text()).toContain("ABCD1234");
});

const leavePage = () => {
  const event = new Event("beforeunload", { cancelable: true });
  window.dispatchEvent(event);
  return event.defaultPrevented;
};

it("M-11 asks before a reload throws away what was typed, and only while the form is on screen", async () => {
  await toPets();
  expect(leavePage()).toBe(false);
  await field("pet-name").setValue("Milo");
  expect(leavePage()).toBe(true);
  await back();
  expect(leavePage()).toBe(false);
  await forward();
  expect(leavePage()).toBe(true);
  wrapper.findComponent({ name: "LiveSpaBookingForm" }).vm.$emit("created", { trackingCode: "ABCD1234" });
  await flushPromises();
  expect(leavePage()).toBe(false);
});
