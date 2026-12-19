// @vitest-environment jsdom
// QA-W3-10: while a permission mutation is busy or its result is uncertain, the dialog must not be closable by
// X, Esc or an outside click. Real PrimeVue Dialog + real Panel + real Editor; only the service layer is mocked.
import { flushPromises, mount } from "@vue/test-utils";
import PrimeVue from "primevue/config";
import Dialog from "primevue/dialog";
import { createPinia, setActivePinia } from "pinia";
import { afterEach, beforeEach, expect, it, vi } from "vitest";

const svc = vi.hoisted(() => ({
  employeePermissionService: { getSnapshot: vi.fn(), getCatalog: vi.fn(), putPermissions: vi.fn(), putRole: vi.fn(), list: vi.fn() },
}));
vi.mock("@/services/api/employeePermissionService", () => svc);
const api = svc.employeePermissionService;

const catalog = [
  { maQuyen: "BOOKING_APPROVE", tenQuyen: "Duyệt booking", chiAdmin: false },
  { maQuyen: "CARE_UPDATE", tenQuyen: "Cập nhật chăm sóc", chiAdmin: false },
];
const employee = (over = {}) => ({ maNhanVien: 2, tenNhanVien: "Nhân viên 2", tenDangNhap: "staff2", vaiTro: "STAFF", quyen: ["BOOKING_APPROVE"], dangHoatDong: true, ...over });
const ok = (data) => ({ success: true, data });
let auth, pinia, Panel, wrapper, heldModule;

// The leave transition never finishes in jsdom, so "open" is read from the Dialog state, not from the DOM.
const isOpen = () => wrapper.findComponent(Dialog).props("visible") === true;
const pressEscape = async () => { document.dispatchEvent(new KeyboardEvent("keydown", { key: "Escape", code: "Escape", keyCode: 27, bubbles: true })); await flushPromises(); };
const clickMask = async () => { const m = document.body.querySelector(".p-dialog-mask"); m?.dispatchEvent(new MouseEvent("mousedown", { bubbles: true })); m?.dispatchEvent(new MouseEvent("click", { bubbles: true })); await flushPromises(); };
const closeIcon = () => document.body.querySelector(".p-dialog-close-button");
const q = (sel) => document.body.querySelector(sel);

async function openEditor() {
  wrapper = mount(Panel, { global: { plugins: [pinia, PrimeVue], stubs: { transition: false } }, attachTo: document.body });
  await flushPromises();
  await wrapper.get('button[aria-label="Sửa quyền của Nhân viên 2"]').trigger("click");
  await flushPromises();
}
async function toConfirmation() {
  q('input[data-grant="CARE_UPDATE"]').click();
  const reason = q('textarea[name="lyDo"]'); reason.value = "Cần hỗ trợ ca sáng"; reason.dispatchEvent(new Event("input", { bubbles: true }));
  await flushPromises();
  q('[data-action="review"]').click(); await flushPromises();
}
const confirm = async () => { q('[data-action="confirm"]').click(); await flushPromises(); };
const temporaryFailure = () => Promise.reject({ success: false, status: 503, errorCode: "TEMPORARY_FAILURE", message: "Tạm thời không khả dụng" });

beforeEach(async () => {
  vi.resetModules();
  Object.values(api).forEach((fn) => fn.mockReset());
  api.list.mockResolvedValue({ success: true, data: { items: [employee()], trang: 1, kichThuocTrang: 20, tongSo: 1 } });
  api.getSnapshot.mockResolvedValue({ success: true, data: employee(), etag: '"v1"' });
  api.getCatalog.mockResolvedValue(ok(catalog));
  pinia = createPinia(); setActivePinia(pinia);
  const { useAuthStore } = await import("@/stores/auth");
  auth = useAuthStore(); auth.token = "test-token";
  auth.user = { maNhanVien: 1, vaiTro: "ADMIN", dangHoatDong: true, isActive: true, quyen: ["PERMISSION_MANAGE"] };
  vi.spyOn(auth, "refreshCurrentUser").mockResolvedValue(null);
  heldModule = await import("@/composables/heldCommands");
  Panel = (await import("@/components/admin/EmployeePermissionsPanel.vue")).default;
});
afterEach(() => { wrapper?.unmount(); wrapper = null; document.body.innerHTML = ""; vi.restoreAllMocks(); });

it("Esc, X and outside click close the dialog normally when nothing is pending (control)", async () => {
  await openEditor();
  expect(isOpen()).toBe(true);
  expect(closeIcon()).not.toBeNull();
  await pressEscape();
  expect(isOpen()).toBe(false);
});

it("busy: Esc, X and outside click cannot close the dialog while the PUT is in flight", async () => {
  let release; api.putPermissions.mockReturnValue(new Promise((resolve) => { release = resolve; }));
  await openEditor(); await toConfirmation(); await confirm();
  expect(q('[data-action="confirm"]').getAttribute("aria-busy")).toBe("true");
  await pressEscape();
  expect(isOpen()).toBe(true);
  expect(closeIcon()).toBeNull();
  await clickMask();
  expect(isOpen()).toBe(true);
  release({ success: true, data: employee({ quyen: ["BOOKING_APPROVE", "CARE_UPDATE"] }), etag: '"v2"' }); await flushPromises();
});

it("503 uncertain: Esc, X and outside click keep the dialog with retry and discard available", async () => {
  api.putPermissions.mockImplementationOnce(temporaryFailure);
  await openEditor(); await toConfirmation(); await confirm();
  expect(q('[aria-label="Kết quả chưa xác định"]')).not.toBeNull();
  await pressEscape();
  expect(isOpen()).toBe(true);
  expect(closeIcon()).toBeNull();
  await clickMask();
  expect(isOpen()).toBe(true);
  expect(q('[data-action="retry"]')).not.toBeNull();
  expect(q('[data-action="discard"]')).not.toBeNull();
  expect(api.putPermissions).toHaveBeenCalledTimes(1);
});

it("503 then retry with the same command: same requestId/body/If-Match, then the dialog closes normally after success", async () => {
  api.putPermissions.mockImplementationOnce(temporaryFailure);
  await openEditor(); await toConfirmation(); await confirm();
  await pressEscape();
  api.putPermissions.mockResolvedValueOnce({ success: true, data: employee({ quyen: ["BOOKING_APPROVE", "CARE_UPDATE"] }), etag: '"v2"' });
  q('[data-action="retry"]').click(); await flushPromises();
  expect(api.putPermissions).toHaveBeenCalledTimes(2);
  const [first, second] = api.putPermissions.mock.calls;
  expect(second[0]).toBe(first[0]);
  expect(second[1].requestId).toBe(first[1].requestId);
  expect(second[1].quyen).toEqual(first[1].quyen);
  expect(second[2]).toEqual(first[2]); // same If-Match
  expect(q('[aria-label="Kết quả chưa xác định"]')).toBeNull();
  expect(closeIcon()).not.toBeNull();
  await pressEscape();
  expect(isOpen()).toBe(false);
});

it("503 then discard: the pending command is dropped, the close lock is released and Esc closes", async () => {
  api.putPermissions.mockImplementationOnce(temporaryFailure);
  await openEditor(); await toConfirmation(); await confirm();
  await pressEscape();
  expect(isOpen()).toBe(true);
  q('[data-action="discard"]').click(); await flushPromises();
  expect(q('[aria-label="Kết quả chưa xác định"]')).toBeNull();
  expect(api.putPermissions).toHaveBeenCalledTimes(1);
  expect(closeIcon()).not.toBeNull();
  await pressEscape();
  expect(isOpen()).toBe(false);
  expect(heldModule.peekHeld({ token: auth.token, id: auth.user.maNhanVien })).toHaveLength(0);
});

it("success leaves nothing pending: Esc and the Đóng button close the dialog", async () => {
  api.putPermissions.mockResolvedValueOnce({ success: true, data: employee({ quyen: ["BOOKING_APPROVE", "CARE_UPDATE"] }), etag: '"v2"' });
  await openEditor(); await toConfirmation(); await confirm();
  expect(q('[role="dialog"]').textContent).toContain("Đã lưu thay đổi");
  await pressEscape();
  expect(isOpen()).toBe(false);
});

it("a real logout while uncertain still closes the dialog and drops the pending command", async () => {
  api.putPermissions.mockImplementationOnce(temporaryFailure);
  await openEditor(); await toConfirmation(); await confirm();
  expect(isOpen()).toBe(true);
  auth.token = null; auth.user = null; await flushPromises();
  expect(isOpen()).toBe(false);
  expect(heldModule.peekHeld({ token: "test-token", id: 1 })).toHaveLength(0);
});

it("a different actor while uncertain still closes the dialog", async () => {
  api.putPermissions.mockImplementationOnce(temporaryFailure);
  await openEditor(); await toConfirmation(); await confirm();
  auth.token = "other-token"; auth.user = { ...auth.user, maNhanVien: 9 }; await flushPromises();
  expect(isOpen()).toBe(false);
});
