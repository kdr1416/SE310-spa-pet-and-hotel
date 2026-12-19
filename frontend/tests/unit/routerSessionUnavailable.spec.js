// @vitest-environment jsdom
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { AxiosError } from "axios";
import { createPinia, setActivePinia } from "pinia";

let http;
let router;
let auth;

function failWith(status) {
  http.defaults.adapter = async (config) => {
    throw new AxiosError("down", "ERR_BAD_RESPONSE", config, {}, {
      config, status, data: { success: false, errorCode: "TEMPORARY_FAILURE" }, headers: {},
    });
  };
}

beforeEach(async () => {
  window.scrollTo = vi.fn();
  vi.resetModules();
  vi.stubEnv("VITE_USE_MOCK_API", "false");
  localStorage.clear();
  sessionStorage.clear();
  localStorage.setItem("petspa_auth_token", "test-token");
  localStorage.setItem("petspa_auth_user", JSON.stringify({
    maNhanVien: 7, tenNhanVien: "Employee 7", vaiTro: "ADMIN", quyen: [], dangHoatDong: true,
  }));
  http = (await import("@/services/api/httpClient")).default;
  setActivePinia(createPinia());
  auth = (await import("@/stores/auth")).useAuthStore();
  router = (await import("@/router")).default;
});

afterEach(() => {
  vi.unstubAllEnvs();
  localStorage.clear();
  sessionStorage.clear();
});

it("keeps the protected route (no /login redirect loop) while the session is unavailable", async () => {
  failWith(503);
  await router.push("/admin/overview");
  await router.isReady().catch(() => {});

  expect(auth.sessionStatus).toBe("unavailable");
  expect(auth.token).toBe("test-token");
  expect(router.currentRoute.value.path).toBe("/admin/overview");
});

it("applies login redirect again after the unavailable state resolves to an expired session", async () => {
  failWith(503);
  await router.push("/admin/overview");
  failWith(401);
  await auth.refreshCurrentUser().catch(() => {});
  await router.replace({ path: "/admin/overview", force: true });

  expect(auth.token).toBeNull();
  expect(router.currentRoute.value.path).toBe("/login");
});
