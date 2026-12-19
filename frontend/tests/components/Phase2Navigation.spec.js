// @vitest-environment jsdom
import { createPinia, setActivePinia } from "pinia";
import { mount } from "@vue/test-utils";
import { afterEach, expect, it, vi } from "vitest";
import router from "../../src/router";
import AppLayout from "../../src/layouts/AppLayout.vue";
import { useAuthStore } from "../../src/stores/auth";
afterEach(() => vi.restoreAllMocks());

it("sends care-only Staff to care tasks and hides inaccessible workspace links", async () => {
  const pinia = createPinia(); setActivePinia(pinia);
  const auth = useAuthStore();
  auth.token = "test-access-token";
  auth.user = { maNhanVien: 72, vaiTro: "STAFF", tenNhanVien: "Spa", isActive: true, dangHoatDong: true, quyen: ["CARE_UPDATE"] };
  vi.spyOn(window, "scrollTo").mockImplementation(() => {});
  vi.spyOn(auth, "initAuth").mockResolvedValue();
  // Guest redirect must never choose overview, which this actor cannot read.
  await router.push("/login");
  expect(router.currentRoute.value.path).toBe("/staff/care-tasks");
  const wrapper = mount(AppLayout, { global: { plugins: [pinia, router], stubs: { RouterView: true, BookingNotifications: true } } });
  expect(wrapper.find('a[href="/staff/bookings"]').exists()).toBe(false);
  expect(wrapper.find('a[href="/staff/overview"]').exists()).toBe(false);
  expect(wrapper.find('a[href="/staff/care-tasks"]').exists()).toBe(true);
  wrapper.unmount();
});

function signIn(user) {
  const pinia = createPinia(); setActivePinia(pinia);
  const auth = useAuthStore();
  auth.token = "test-access-token";
  auth.user = user;
  vi.spyOn(window, "scrollTo").mockImplementation(() => {});
  vi.spyOn(auth, "initAuth").mockResolvedValue();
  return pinia;
}
const admin = { maNhanVien: 1, vaiTro: "ADMIN", tenNhanVien: "Admin", isActive: true, dangHoatDong: true, quyen: ["SYSTEM_MANAGE", "BOOKING_MANAGE"] };

it("/admin/services renders AdminServicesView without redirect", async () => {
  signIn(admin);
  const record = router.resolve("/admin/services").matched.at(-1);
  expect(record.redirect).toBeUndefined();
  expect(record.meta).toMatchObject({ capability: "SYSTEM_MANAGE", title: "Dịch vụ & combo" });
  expect((await record.components.default()).default.__file ?? "").toMatch(/AdminServicesView\.vue$/);
  await router.push("/admin/services");
  expect(router.currentRoute.value.path).toBe("/admin/services");
});

it("/admin/shifts-slots renders AdminShiftsSlotsView without redirect", async () => {
  signIn(admin);
  const record = router.resolve("/admin/shifts-slots").matched.at(-1);
  expect(record.redirect).toBeUndefined();
  expect(record.meta).toMatchObject({ capability: "SYSTEM_MANAGE", title: "Ca & slot" });
  expect((await record.components.default()).default.__file ?? "").toMatch(/AdminShiftsSlotsView\.vue$/);
  await router.push("/admin/shifts-slots");
  expect(router.currentRoute.value.path).toBe("/admin/shifts-slots");
});

it("admin menu ends with the two new items", async () => {
  const pinia = signIn(admin);
  await router.push("/admin/settings");
  const wrapper = mount(AppLayout, { global: { plugins: [pinia, router], stubs: { RouterView: true, BookingNotifications: true } } });
  const hrefs = wrapper.findAll("nav a").map((a) => a.attributes("href")).filter((h) => h?.startsWith("/admin/"));
  expect(hrefs.slice(-2)).toEqual(["/admin/services", "/admin/shifts-slots"]);
  expect(wrapper.text()).toContain("Dịch vụ & combo");
  expect(wrapper.text()).toContain("Ca & slot");
  wrapper.unmount();
});

it("user without SYSTEM_MANAGE cannot open them", async () => {
  signIn({ maNhanVien: 72, vaiTro: "STAFF", tenNhanVien: "Spa", isActive: true, dangHoatDong: true, quyen: ["BOOKING_READ"] });
  for (const path of ["/admin/services", "/admin/shifts-slots"]) {
    await router.push(path);
    expect(router.currentRoute.value.path).not.toBe(path);
    expect(router.currentRoute.value.path.startsWith("/admin/")).toBe(false);
  }
});

it.each([
  ["ADMIN with explicit PERMISSION_MANAGE", "ADMIN", ["PERMISSION_MANAGE"], true],
  ["ADMIN without the grant", "ADMIN", ["SYSTEM_CONFIG"], false],
  ["STAFF holding SCHEDULE_APPROVE only", "STAFF", ["SCHEDULE_APPROVE"], false],
])("P1 route and menu for %s", async (_name, vaiTro, quyen, allowed) => {
  const pinia = signIn({ maNhanVien: 1, vaiTro, tenNhanVien: "A", isActive: true, dangHoatDong: true, quyen });
  await router.push("/admin/overview").catch(() => {});
  await router.push("/admin/staff");
  expect(router.currentRoute.value.path === "/admin/staff").toBe(allowed);
  await router.push("/admin/overview").catch(() => {});
  if (vaiTro === "ADMIN") {
    const wrapper = mount(AppLayout, { global: { plugins: [pinia, router], stubs: { RouterView: true, BookingNotifications: true } } });
    expect(wrapper.find('a[href="/admin/staff"]').exists()).toBe(allowed);
    wrapper.unmount();
  }
});

it("keeps the schedule route on the legacy STAFF_MANAGE capability for an Admin without PERMISSION_MANAGE", async () => {
  signIn({ maNhanVien: 2, vaiTro: "ADMIN", tenNhanVien: "S", isActive: true, dangHoatDong: true, quyen: ["SCHEDULE_APPROVE"] });
  await router.push("/admin/staff-schedule");
  expect(router.currentRoute.value.path).toBe("/admin/staff-schedule");
});

const careOnlyStaff = { maNhanVien: 72, vaiTro: "STAFF", tenNhanVien: "Spa", isActive: true, dangHoatDong: true, quyen: ["CARE_UPDATE"] };
it("Wave2 T12 denied route goes to the role home with denied=1, and the layout explains it once", async () => {
  const pinia = signIn(careOnlyStaff);
  await router.push("/admin/overview");
  expect(router.currentRoute.value.path).toBe("/staff/care-tasks");
  expect(router.currentRoute.value.query.denied).toBe("1");
  const wrapper = mount(AppLayout, { global: { plugins: [pinia, router], stubs: { RouterView: true, BookingNotifications: true } } });
  await new Promise(resolve => setTimeout(resolve));
  expect(wrapper.get('[data-testid="access-denied"]').text()).toContain("Bạn không có quyền truy cập trang này");
  expect(router.currentRoute.value.query.denied).toBeUndefined();
  expect(router.currentRoute.value.path).toBe("/staff/care-tasks");
  wrapper.unmount();
});
it("W2-R03 a mounted layout keeps the denied notice across a different-path redirect, clears it on the next navigation", async () => {
  const pinia = signIn(careOnlyStaff);
  await router.push("/staff/settings");
  const wrapper = mount(AppLayout, { global: { plugins: [pinia, router], stubs: { RouterView: true, BookingNotifications: true } } });
  const tick = () => new Promise(resolve => setTimeout(resolve));
  await router.push("/admin/overview"); // different path: settings -> care-tasks?denied=1
  await tick();
  expect(router.currentRoute.value.fullPath).toBe("/staff/care-tasks");
  expect(wrapper.find('[data-testid="access-denied"]').exists()).toBe(true);

  await router.push("/staff/bookings"); // same path: care-tasks -> care-tasks?denied=1
  await tick();
  expect(router.currentRoute.value.fullPath).toBe("/staff/care-tasks");
  expect(wrapper.find('[data-testid="access-denied"]').exists()).toBe(true);

  await router.push("/staff/settings");
  await tick();
  expect(wrapper.find('[data-testid="access-denied"]').exists()).toBe(false);
  wrapper.unmount();

  await router.push("/staff/care-tasks"); // "refresh" on the stripped URL shows nothing
  const again = mount(AppLayout, { global: { plugins: [pinia, router], stubs: { RouterView: true, BookingNotifications: true } } });
  await tick();
  expect(again.find('[data-testid="access-denied"]').exists()).toBe(false);
  again.unmount();
});
it("Wave2 T12 an unauthenticated visitor still goes to login, not the denied notice", async () => {
  const pinia = signIn(careOnlyStaff);
  useAuthStore(pinia).token = null; useAuthStore(pinia).user = null;
  await router.push("/admin/reports");
  expect(router.currentRoute.value.path).toBe("/login");
  expect(router.currentRoute.value.query.denied).toBeUndefined();
});
it("Wave2 2F internal shell uses the Vietnamese workspace label, not 'Hub'", async () => {
  const pinia = signIn(careOnlyStaff);
  await router.push("/staff/care-tasks");
  const wrapper = mount(AppLayout, { global: { plugins: [pinia, router], stubs: { RouterView: true, BookingNotifications: true } } });
  expect(wrapper.text()).not.toMatch(/Workspace Hub|PetSpa Hub/);
  wrapper.unmount();
});
it("Wave2 2F public mobile menu button announces open/close state", async () => {
  const { default: PublicNavbar } = await import("../../src/components/public/PublicNavbar.vue");
  const pinia = signIn(careOnlyStaff);
  const wrapper = mount(PublicNavbar, { global: { plugins: [pinia, router] } });
  const toggle = wrapper.get('[aria-controls="mobile-nav"]');
  expect(toggle.attributes("aria-label")).toBe("Mở menu");
  await toggle.trigger("click");
  expect(toggle.attributes("aria-label")).toBe("Đóng menu");
  wrapper.unmount();
});
