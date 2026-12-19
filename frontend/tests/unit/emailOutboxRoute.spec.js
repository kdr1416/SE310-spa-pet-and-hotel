// @vitest-environment jsdom
import { createPinia, setActivePinia } from "pinia";
import { mount } from "@vue/test-utils";
import { afterEach, expect, it, vi } from "vitest";

// EMAIL_OUTBOX_MANAGE is a shared capability owned by S3-P1 (permissions.js).
// O1 only consumes it, so this spec bounds the dependency with a limited mock:
// the capability is granted per test through `user.__outboxManage`, every other
// capability keeps its real behaviour.
vi.mock("../../src/utils/permissions", async (importOriginal) => {
  const actual = await importOriginal();
  return {
    ...actual,
    canAccess: (user, capability) =>
      capability === "EMAIL_OUTBOX_MANAGE"
        ? user?.__outboxManage === true
        : actual.canAccess(user, capability),
  };
});

import router from "../../src/router";
import AppLayout from "../../src/layouts/AppLayout.vue";
import { useAuthStore } from "../../src/stores/auth";

afterEach(() => vi.restoreAllMocks());

function signIn(user) {
  const pinia = createPinia(); setActivePinia(pinia);
  const auth = useAuthStore();
  auth.token = "test-access-token";
  auth.user = user;
  vi.spyOn(window, "scrollTo").mockImplementation(() => {});
  vi.spyOn(auth, "initAuth").mockResolvedValue();
  return pinia;
}
// ADMIN with SYSTEM_CONFIG passes SYSTEM_MANAGE (settings page) but is NOT granted
// EMAIL_OUTBOX_MANAGE unless the test says so: the two capabilities must not be conflated.
const admin = { maNhanVien: 1, vaiTro: "ADMIN", tenNhanVien: "Admin", isActive: true, dangHoatDong: true, quyen: ["SYSTEM_CONFIG"] };
const adminWithOutbox = { ...admin, __outboxManage: true };

function mountLayout(pinia) {
  return mount(AppLayout, { global: { plugins: [pinia, router], stubs: { RouterView: true, BookingNotifications: true } } });
}

it("registers /admin/email-outbox behind EMAIL_OUTBOX_MANAGE", async () => {
  signIn(adminWithOutbox);
  const record = router.resolve("/admin/email-outbox").matched.at(-1);
  expect(record.redirect).toBeUndefined();
  expect(record.meta).toMatchObject({ capability: "EMAIL_OUTBOX_MANAGE", title: "Hàng đợi email" });
  expect((await record.components.default()).default.__file ?? "").toMatch(/AdminEmailOutboxView\.vue$/);
});

it("lets a user with EMAIL_OUTBOX_MANAGE open the route", async () => {
  signIn(adminWithOutbox);
  await router.push("/admin/overview");
  await router.push("/admin/email-outbox");
  expect(router.currentRoute.value.path).toBe("/admin/email-outbox");
});

it("redirects an admin without EMAIL_OUTBOX_MANAGE even though SYSTEM_MANAGE passes", async () => {
  signIn(admin);
  await router.push("/admin/overview");
  await router.push("/admin/email-outbox");
  expect(router.currentRoute.value.path).not.toBe("/admin/email-outbox");
  expect(router.currentRoute.value.path).toBe("/admin/overview");
});

it("shows the menu item only with EMAIL_OUTBOX_MANAGE and keeps other menu items untouched", async () => {
  const pinia = signIn(adminWithOutbox);
  await router.push("/admin/settings");
  const wrapper = mountLayout(pinia);
  const link = wrapper.find('a[href="/admin/email-outbox"]');
  expect(link.exists()).toBe(true);
  expect(link.text()).toContain("Hàng đợi email");
  wrapper.unmount();

  const withoutPinia = signIn(admin);
  const without = mountLayout(withoutPinia);
  expect(without.find('a[href="/admin/email-outbox"]').exists()).toBe(false);
  expect(without.find('a[href="/admin/settings"]').exists()).toBe(true);
  without.unmount();

  const staffPinia = signIn({ maNhanVien: 72, vaiTro: "STAFF", tenNhanVien: "Spa", isActive: true, dangHoatDong: true, quyen: ["BOOKING_READ"] });
  const staffWrapper = mountLayout(staffPinia);
  expect(staffWrapper.find('a[href="/admin/email-outbox"]').exists()).toBe(false);
  staffWrapper.unmount();
});
