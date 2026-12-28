// @vitest-environment jsdom
import { createPinia, setActivePinia } from "pinia";
import { mount } from "@vue/test-utils";
import { afterEach, expect, it, vi } from "vitest";
import router from "../../src/router";
import AppLayout from "../../src/layouts/AppLayout.vue";
import { useAuthStore } from "../../src/stores/auth";
import { resolveHomeRoute } from "../../src/utils/permissions";

afterEach(() => vi.restoreAllMocks());

function signIn(vaiTro, quyen) {
  const pinia = createPinia();
  setActivePinia(pinia);
  const auth = useAuthStore();
  auth.token = "test-access-token";
  auth.user = { maNhanVien: 1, vaiTro, tenNhanVien: "QA", isActive: true, dangHoatDong: true, quyen };
  vi.spyOn(window, "scrollTo").mockImplementation(() => {});
  vi.spyOn(auth, "initAuth").mockResolvedValue();
  return pinia;
}

it.each([
  ["ADMIN", "/admin", ["BOOKING_READ", "BOOKING_APPROVE"], true],
  ["ADMIN", "/admin", ["BOOKING_READ", "SYSTEM_CONFIG"], false],
  ["STAFF", "/staff", ["BOOKING_READ", "BOOKING_APPROVE"], true],
  ["STAFF", "/staff", ["BOOKING_READ"], false],
])("%s room calendar at %s with %j → allowed %s", async (role, base, quyen, allowed) => {
  const pinia = signIn(role, quyen);
  const path = `${base}/room-calendar`;
  await router.push(`${base}/overview`);
  await router.push(path);
  expect(router.currentRoute.value.matched.at(-1)?.name).not.toBe("not-found");
  expect(router.currentRoute.value.path).toBe(allowed ? path : resolveHomeRoute(useAuthStore().user));
  expect(router.currentRoute.value.query.denied).toBe(allowed ? undefined : "1");
  const wrapper = mount(AppLayout, {
    global: { plugins: [pinia, router], stubs: { RouterView: true, BookingNotifications: true } },
  });
  expect(wrapper.find(`nav a[href="${path}"]`).exists()).toBe(allowed);
  if (allowed) expect(wrapper.get("h1").text()).toBe("Lịch phòng");
  wrapper.unmount();
});
