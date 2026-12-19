// @vitest-environment jsdom
// QA-W3-08: a temporary loss of connectivity must not destroy the session UI or the pending permission command.
// Real App + real router + real Pinia + real httpClient/auth store; only the transport (axios adapter) is simulated.
import { flushPromises, mount } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { AxiosError } from "axios";
import { afterEach, beforeEach, expect, it, vi } from "vitest";

const DialogStub = { props: ["visible"], emits: ["update:visible", "hide"], template: '<section v-if="visible" role="dialog" data-testid="dialog"><slot /></section>' };
const CATALOG = [
  { maQuyen: "BOOKING_APPROVE", tenQuyen: "Duyệt booking", chiAdmin: false },
  { maQuyen: "CARE_UPDATE", tenQuyen: "Cập nhật chăm sóc", chiAdmin: false },
  { maQuyen: "PERMISSION_MANAGE", tenQuyen: "Quản lý phân quyền", chiAdmin: true },
];
const ADMIN = (over = {}) => ({ maNhanVien: 1, tenNhanVien: "Quản trị 1", vaiTro: "ADMIN", quyen: ["PERMISSION_MANAGE"], dangHoatDong: true, ...over });
const REASON = "Ly do bi mat QA-W3-08";

let net, http, router, auth, wrapper, authModule;
const calls = () => net.calls;
const puts = () => net.calls.filter((c) => c.method === "put");
const meCalls = () => net.calls.filter((c) => c.url === "/auth/me");

function envelope(config, data, headers = {}, status = 200) { return { config, status, statusText: "", headers, data: { success: true, data } }; }
function failure(config, status, body) { throw new AxiosError("fail", "ERR_BAD_RESPONSE", config, {}, { config, status, data: { success: false, ...body }, headers: {} }); }
function installAdapter() {
  http.defaults.adapter = async (config) => {
    const method = (config.method ?? "get").toLowerCase();
    const body = typeof config.data === "string" ? JSON.parse(config.data) : config.data;
    net.calls.push({ method, url: config.url, body, ifMatch: config.headers?.get?.("If-Match") ?? config.headers?.["If-Match"] });
    if (!net.online) throw new AxiosError("Network Error", "ERR_NETWORK", config, {});
    if (config.url === "/auth/me") {
      if (net.meFailure) return failure(config, net.meFailure.status, net.meFailure.body);
      return envelope(config, net.me);
    }
    if (config.url === "/admin/employees") return envelope(config, { items: [net.me, net.target], trang: 1, kichThuocTrang: 20, tongSo: 2 });
    if (config.url === "/admin/permissions") return envelope(config, CATALOG);
    if (config.url === "/admin/employees/2" && method === "get") return envelope(config, net.target, { etag: net.etag });
    if (/^\/admin\/employees\/2\/permissions$/.test(config.url) && method === "put") {
      if (net.putFailure) return failure(config, net.putFailure.status, net.putFailure.body);
      if (config.headers.get("If-Match") !== net.etag) return failure(config, 412, { errorCode: "PRECONDITION_FAILED", message: "Hồ sơ đã thay đổi." });
      net.target = { ...net.target, quyen: [...body.quyen].sort() }; net.etag = `"v${net.version += 1}"`;
      return envelope(config, net.target, { etag: net.etag });
    }
    return envelope(config, { bookings: [], tongSo: 0 });
  };
}

const settle = async () => { for (let i = 0; i < 8; i++) { await flushPromises(); await new Promise((r) => setTimeout(r, 0)); } };
async function boot() {
  localStorage.setItem("petspa_auth_token", "token-a");
  localStorage.setItem("petspa_auth_user", JSON.stringify(net.me));
  const pinia = createPinia(); setActivePinia(pinia);
  await router.push("/admin/staff");
  const App = (await import("@/App.vue")).default;
  wrapper = mount(App, { global: { plugins: [pinia, router], stubs: { Dialog: DialogStub } }, attachTo: document.body });
  auth = (await import("@/stores/auth")).useAuthStore(pinia);
  await settle();
}
const find = (sel) => wrapper.find(sel);
async function toConfirmation() {
  await wrapper.get('button[aria-label="Sửa quyền của Nhân viên 2"]').trigger("click"); await settle();
  await wrapper.get('input[data-grant="CARE_UPDATE"]').setValue(true);
  await wrapper.get('textarea[name="lyDo"]').setValue(REASON);
  await wrapper.get('[data-action="review"]').trigger("click"); await flushPromises();
}
async function confirmOffline() {
  net.online = false;
  await wrapper.get('[data-action="confirm"]').trigger("click"); await settle();
}
const interrupt = async () => {
  window.dispatchEvent(new Event("focus"));
  document.dispatchEvent(new Event("visibilitychange"));
  await settle();
};
async function recover() {
  net.online = true;
  await wrapper.get("main button.btn-primary").trigger("click"); // "Thử lại" on the unavailable notice
  await settle();
}

beforeEach(async () => {
  vi.resetModules();
  vi.stubEnv("VITE_USE_MOCK_API", "false");
  localStorage.clear(); sessionStorage.clear();
  window.scrollTo = vi.fn();
  Object.defineProperty(document, "hidden", { configurable: true, get: () => false });
  Object.defineProperty(document, "visibilityState", { configurable: true, get: () => "visible" });
  net = {
    online: true, calls: [], version: 1, etag: '"v1"', meFailure: null, putFailure: null,
    me: ADMIN(), target: { maNhanVien: 2, tenNhanVien: "Nhân viên 2", tenDangNhap: "staff2", vaiTro: "STAFF", quyen: ["BOOKING_APPROVE"], dangHoatDong: true },
  };
  http = (await import("@/services/api/httpClient")).default;
  authModule = await import("@/stores/auth");
  router = (await import("@/router")).default;
  installAdapter();
});
afterEach(() => {
  wrapper?.unmount(); wrapper = null;
  document.body.innerHTML = "";
  vi.unstubAllEnvs(); vi.restoreAllMocks(); localStorage.clear(); sessionStorage.clear();
});

it("offline in-flight mutation keeps the uncertain command (baseline)", async () => {
  await boot(); await toConfirmation(); await confirmOffline();
  expect(puts()).toHaveLength(1);
  expect(wrapper.get('[aria-label="Kết quả chưa xác định"]').text()).toContain("Chưa biết");
});

it("prolonged offline: auth/me failing keeps the route + session, hides private data and does not redirect to /login", async () => {
  await boot(); await toConfirmation(); await confirmOffline();
  await interrupt();
  expect(router.currentRoute.value.path).toBe("/admin/staff");
  expect(auth.sessionStatus).toBe("unavailable");
  expect(auth.token).toBe("token-a");
  expect(localStorage.getItem("petspa_auth_token")).toBe("token-a");
  expect(wrapper.text()).toContain("Chưa xác minh được phiên làm việc");
  const html = wrapper.html();
  expect(html).not.toContain("Nhân viên 2");
  expect(html).not.toContain(REASON);
  expect(wrapper.find("[data-grant]").exists()).toBe(false);
  expect(puts()).toHaveLength(1); // no replay and no new mutation while interrupted
});

it("repeated focus/visibility failures while offline never create another mutation", async () => {
  await boot(); await toConfirmation(); await confirmOffline();
  for (let i = 0; i < 3; i++) await interrupt();
  expect(puts()).toHaveLength(1);
  expect(router.currentRoute.value.path).toBe("/admin/staff");
});

it("back online: verifies the same actor, restores the dialog and does NOT auto-replay; user retry reuses requestId/body/If-Match", async () => {
  await boot(); await toConfirmation(); await confirmOffline();
  const first = puts()[0];
  await interrupt();
  await recover();
  expect(auth.sessionStatus).toBe("ready");
  expect(router.currentRoute.value.path).toBe("/admin/staff");
  expect(puts()).toHaveLength(1); // reconnect alone must not resend
  expect(wrapper.find('[role="dialog"]').exists()).toBe(true);
  expect(wrapper.get('[aria-label="Kết quả chưa xác định"]').exists()).toBe(true);
  await wrapper.get('[data-action="retry"]').trigger("click"); await settle();
  expect(puts()).toHaveLength(2);
  expect(puts()[1].body).toEqual(first.body);
  expect(puts()[1].body.requestId).toBe(first.body.requestId);
  expect(puts()[1].ifMatch).toBe(first.ifMatch);
  expect(net.target.quyen).toEqual(["BOOKING_APPROVE", "CARE_UPDATE"]);
  expect(wrapper.text()).toContain("Đã lưu thay đổi.");
});

it.each([
  ["503", { status: 503, body: { errorCode: "TEMPORARY_FAILURE", message: "Tạm thời không khả dụng" } }],
])("auth/me %s (not a real 401) keeps the session and the pending command", async (_n, failureSpec) => {
  await boot(); await toConfirmation(); await confirmOffline();
  net.online = true; net.meFailure = failureSpec;
  await interrupt();
  expect(router.currentRoute.value.path).toBe("/admin/staff");
  expect(auth.token).toBe("token-a");
  net.meFailure = null;
  await wrapper.get("main button.btn-primary").trigger("click"); await settle();
  expect(wrapper.get('[aria-label="Kết quả chưa xác định"]').exists()).toBe(true);
});

it("PUT answered 503 TEMPORARY_FAILURE keeps the command and the retry reuses it", async () => {
  await boot(); await toConfirmation();
  net.putFailure = { status: 503, body: { errorCode: "TEMPORARY_FAILURE", message: "retry" } };
  await wrapper.get('[data-action="confirm"]').trigger("click"); await settle();
  net.putFailure = null;
  await wrapper.get('[data-action="retry"]').trigger("click"); await settle();
  expect(puts()).toHaveLength(2);
  expect(puts()[1].body.requestId).toBe(puts()[0].body.requestId);
});

it("offline then genuine 401: session is cleared, redirected to /login and the pending command is dropped for good", async () => {
  await boot(); await toConfirmation(); await confirmOffline();
  await interrupt();
  net.online = true; net.meFailure = { status: 401, body: { errorCode: "UNAUTHENTICATED", message: "expired" } };
  await wrapper.get("main button.btn-primary").trigger("click"); await settle();
  expect(auth.token).toBeNull();
  expect(localStorage.getItem("petspa_auth_token")).toBeNull();
  await vi.waitFor(() => expect(router.currentRoute.value.path).toBe("/login"), { timeout: 3000 }); // lazy route chunk
  // same actor signs in again later: nothing from the old session may come back
  net.meFailure = null;
  localStorage.setItem("petspa_auth_token", "token-a2"); localStorage.setItem("petspa_auth_user", JSON.stringify(net.me));
  await router.push("/admin/staff"); await settle();
  expect(wrapper.find('[role="dialog"]').exists()).toBe(false);
  expect(puts()).toHaveLength(1);
});

it("offline then the actor loses the management permission: nothing is restored or resent", async () => {
  await boot(); await toConfirmation(); await confirmOffline();
  await interrupt();
  net.online = true; net.me = ADMIN({ quyen: [] });
  await wrapper.get("main button.btn-primary").trigger("click"); await settle();
  await vi.waitFor(() => expect(router.currentRoute.value.path).not.toBe("/admin/staff"), { timeout: 3000 }); // lazy route chunk
  expect(wrapper.find('[role="dialog"]').exists()).toBe(false);
  expect(puts()).toHaveLength(1);
  net.me = ADMIN(); // permission granted again later: the old command must not come back
  await auth.refreshCurrentUser(); await router.push("/admin/staff"); await settle();
  expect(wrapper.find('[role="dialog"]').exists()).toBe(false);
});

it("offline then the account changes (verified actor differs): the command of the previous actor is discarded", async () => {
  await boot(); await toConfirmation(); await confirmOffline();
  await interrupt();
  net.online = true; net.me = ADMIN({ maNhanVien: 9, tenNhanVien: "Quản trị 9" });
  await wrapper.get("main button.btn-primary").trigger("click"); await settle();
  await router.push("/admin/staff"); await settle();
  expect(wrapper.find('[role="dialog"]').exists()).toBe(false);
  expect(wrapper.html()).not.toContain(REASON);
  expect(puts()).toHaveLength(1);
});

it("offline then another tab switches the account (storage event): previous command is discarded", async () => {
  await boot(); await toConfirmation(); await confirmOffline();
  await interrupt();
  net.online = true; net.me = ADMIN({ maNhanVien: 9, tenNhanVien: "Quản trị 9" });
  localStorage.setItem("petspa_auth_token", "token-b"); localStorage.setItem("petspa_auth_user", JSON.stringify(net.me));
  window.dispatchEvent(new StorageEvent("storage", { key: "petspa_auth_token" }));
  await settle();
  await router.push("/admin/staff"); await settle();
  expect(wrapper.find('[role="dialog"]').exists()).toBe(false);
  expect(puts()).toHaveLength(1);
});

it("retry after the target changed while offline is rejected with 412 (no overwrite) and keeps the draft for review", async () => {
  await boot(); await toConfirmation(); await confirmOffline();
  await interrupt();
  net.etag = '"v7"'; net.target = { ...net.target, quyen: ["BOOKING_APPROVE", "PERMISSION_MANAGE"] };
  await recover();
  await wrapper.get('[data-action="retry"]').trigger("click"); await settle();
  expect(puts()).toHaveLength(2);
  expect(net.target.quyen).toEqual(["BOOKING_APPROVE", "PERMISSION_MANAGE"]);
  expect(wrapper.get('[aria-label="Hồ sơ đã thay đổi"]').exists()).toBe(true);
});

it("double-clicking retry after recovery sends exactly one request", async () => {
  await boot(); await toConfirmation(); await confirmOffline();
  await interrupt(); await recover();
  const button = wrapper.get('[data-action="retry"]');
  button.trigger("click"); button.trigger("click");
  await settle();
  expect(puts()).toHaveLength(2);
});

it("navigating away while offline discards the held command (no resurrection on a later visit)", async () => {
  await boot(); await toConfirmation(); await confirmOffline();
  await interrupt();
  await router.push("/admin/settings"); net.online = true; await recover();
  await router.push("/admin/staff"); await settle();
  expect(wrapper.find('[role="dialog"]').exists()).toBe(false);
  expect(puts()).toHaveLength(1);
});
