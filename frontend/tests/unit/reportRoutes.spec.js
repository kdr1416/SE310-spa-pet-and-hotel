// @vitest-environment jsdom
import { createPinia, setActivePinia } from "pinia";
import { mount, enableAutoUnmount } from "@vue/test-utils";
import { afterEach, expect, it, vi } from "vitest";
import router from "../../src/router";
import AppLayout from "../../src/layouts/AppLayout.vue";
import { useAuthStore } from "../../src/stores/auth";

vi.mock("../../src/services/api/httpClient", async original => ({
  ...await original(), IS_MOCK_ENABLED: false,
}));
enableAutoUnmount(afterEach);
afterEach(() => vi.restoreAllMocks());

async function openPage(role, quyen, path) {
  const pinia = createPinia();
  setActivePinia(pinia);
  const auth = useAuthStore();
  auth.$patch({
    sessionStatus: "ready",
    user: { maNhanVien: 5, vaiTro: role, tenNhanVien: "QA", isActive: true, dangHoatDong: true, quyen },
  });
  vi.spyOn(auth, "isAuthenticated", "get").mockReturnValue(true);
  vi.spyOn(auth, "initAuth").mockResolvedValue();
  vi.spyOn(window, "scrollTo").mockImplementation(() => {});
  await router.push("/");
  await router.push(path);
  return mount(AppLayout, {
    global: { plugins: [pinia, router], stubs: { RouterView: true, BookingNotifications: true } },
  });
}

it("opens reports and shows the menu for report-only staff", async () => {
  const view = await openPage("STAFF", ["REPORT_READ"], "/staff/reports");
  expect(router.currentRoute.value.fullPath).toBe("/staff/reports");
  expect(view.get('nav a[href="/staff/reports"]').text()).toContain("Báo cáo");
  expect(view.get("h1").text()).toBe("Báo cáo");
});

it("denies staff without REPORT_READ and hides the menu", async () => {
  const view = await openPage("STAFF", ["BOOKING_APPROVE"], "/staff/reports");
  expect(router.currentRoute.value.path).toBe("/staff/overview");
  expect(router.currentRoute.value.query.denied).toBe("1");
  expect(view.find('nav a[href="/staff/reports"]').exists()).toBe(false);
});

it("redirects the old admin dashboard to revenue without duplicate navigation", async () => {
  const view = await openPage("ADMIN", ["REPORT_READ"], "/admin/dashboard");
  expect(router.currentRoute.value.fullPath).toBe("/admin/reports?tab=revenue");
  expect(view.find('nav a[href="/admin/dashboard"]').exists()).toBe(false);
  expect(view.get('nav a[href="/admin/reports"]').text()).toContain("Báo cáo");
});

it("keeps the report permission check when redirecting an admin", async () => {
  const view = await openPage("ADMIN", [], "/admin/dashboard");
  expect(router.currentRoute.value.path).toBe("/admin/overview");
  expect(router.currentRoute.value.query.denied).toBe("1");
  expect(view.find('nav a[href="/admin/reports"]').exists()).toBe(false);
});
