// @vitest-environment jsdom
import { createPinia } from "pinia";
import { enableAutoUnmount, flushPromises, mount } from "@vue/test-utils";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { useAuthStore } from "../../src/stores/auth";
import Finance from "../../src/views/admin/AdminFinanceView.vue";
import Account from "../../src/views/shared/AccountSettingsView.vue";
import Login from "../../src/views/auth/LoginView.vue";

const router = vi.hoisted(() => ({ push: vi.fn(), query: {} }));
vi.mock("vue-router", () => ({ useRouter: () => router, useRoute: () => router }));
vi.mock("../../src/services/api/httpClient", async original => ({
  ...await original(), IS_MOCK_ENABLED: false,
}));
enableAutoUnmount(afterEach);
let pinia;
beforeEach(() => {
  pinia = createPinia();
  router.push.mockClear();
  router.query = {};
  useAuthStore(pinia).$patch({
    sessionStatus: "ready",
    user: { maNhanVien: 5, vaiTro: "STAFF", tenNhanVien: "Mai Anh", tenDangNhap: "maianh", dangHoatDong: true, quyen: ["REPORT_READ"] },
  });
});

function render(component) {
  return mount(component, { global: { plugins: [pinia], stubs: {
    LiveDepositsRefundsWorkspace: true,
    RouterLink: { props: ["to"], template: '<a :href="to"><slot /></a>' },
  } } });
}

it.each([undefined, "/staff/settings"])("uses the staff home or preserves a redirect to %s", async redirect => {
  router.query = { redirect };
  vi.spyOn(useAuthStore(pinia), "login").mockResolvedValue({ success: true });
  await render(Login).get("form").trigger("submit");
  await flushPromises();
  expect(router.push).toHaveBeenCalledWith(redirect ?? "/staff/reports");
});

it("links to services instead of offering price or surcharge edits", () => {
  useAuthStore(pinia).user.vaiTro = "ADMIN";
  const view = render(Finance);
  expect(view.findAll("nav button").map(button => button.text())).toEqual(["Hóa đơn", "Khiếu nại / hoàn tiền", "Đánh giá", "Tải lại"]);
  expect(view.get('a[href="/admin/services"]').text()).toBe("Giá dịch vụ và combo");
});

it("shows the live account read-only", () => {
  const view = render(Account);
  expect(view.find("form, input").exists()).toBe(false);
  for (const text of ["Mai Anh", "maianh", "Nhân viên quầy", "liên hệ Admin"]) expect(view.text()).toContain(text);
  expect(view.text()).not.toMatch(/mock|PBKDF2/i);
});
