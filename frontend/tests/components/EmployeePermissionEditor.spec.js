// @vitest-environment jsdom
import { flushPromises, mount } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { afterEach, beforeEach, expect, it, vi } from "vitest";

const svc = vi.hoisted(() => ({
  employeePermissionService: {
    getSnapshot: vi.fn(), getCatalog: vi.fn(), putPermissions: vi.fn(), putRole: vi.fn(), list: vi.fn(),
  },
}));
vi.mock("@/services/api/employeePermissionService", () => svc);
const api = svc.employeePermissionService;

const catalog = [
  { maQuyen: "BOOKING_APPROVE", tenQuyen: "Duyệt booking", chiAdmin: false },
  { maQuyen: "CARE_UPDATE", tenQuyen: "Cập nhật chăm sóc", chiAdmin: false },
  { maQuyen: "SYSTEM_CONFIG", tenQuyen: "Cấu hình hệ thống", chiAdmin: true },
];
const employee = (over = {}) => ({
  maNhanVien: 5, tenNhanVien: "Nhân viên 5", tenDangNhap: "staff5", vaiTro: "STAFF",
  quyen: ["BOOKING_APPROVE"], dangHoatDong: true, ...over,
});
const snapshot = (over = {}, etag = '"v1"') => ({ success: true, data: employee(over), etag });
const ok = (data) => ({ success: true, data });
let Editor, auth, pinia;

async function open(props = { employeeId: 5, mode: "permissions" }) {
  const wrapper = mount(Editor, { props, global: { plugins: [pinia] }, attachTo: document.body });
  await flushPromises();
  return wrapper;
}
const grant = (w, code) => w.get(`input[data-grant="${code}"]`);
async function fillReason(w, text = "  Cần hỗ trợ ca sáng  ") { await w.get('textarea[name="lyDo"]').setValue(text); }

beforeEach(async () => {
  vi.resetModules();
  Object.values(api).forEach((fn) => fn.mockReset());
  api.getSnapshot.mockResolvedValue(snapshot());
  api.getCatalog.mockResolvedValue(ok(catalog));
  pinia = createPinia(); setActivePinia(pinia);
  const { useAuthStore } = await import("@/stores/auth");
  auth = useAuthStore();
  auth.token = "test-token";
  auth.user = { maNhanVien: 1, vaiTro: "ADMIN", dangHoatDong: true, isActive: true, quyen: ["PERMISSION_MANAGE"] };
  vi.spyOn(auth, "refreshCurrentUser").mockResolvedValue(null);
  Editor = (await import("@/components/admin/EmployeePermissionEditor.vue")).default;
});
afterEach(() => { document.body.innerHTML = ""; vi.restoreAllMocks(); });

it("fetches a fresh snapshot and catalog, labels every grant and disables Admin-only grants for STAFF", async () => {
  const w = await open();
  expect(api.getSnapshot).toHaveBeenCalledWith(5);
  expect(api.getCatalog).toHaveBeenCalledTimes(1);
  expect(w.get("fieldset legend").text()).toContain("Quyền");
  expect(w.get('label[for="grant-BOOKING_APPROVE"]').text()).toContain("Duyệt booking");
  expect(grant(w, "BOOKING_APPROVE").element.checked).toBe(true);
  expect(grant(w, "CARE_UPDATE").element.disabled).toBe(false);
  expect(grant(w, "SYSTEM_CONFIG").element.disabled).toBe(true);
  expect(w.text()).toContain("chỉ dành cho Admin");
});

// P1-03: legacy STAFF đang giữ Admin-only → chỉ cho gỡ, không cho cấp mới.
const legacyCatalog = [...catalog, { maQuyen: "PERMISSION_MANAGE", tenQuyen: "Quản lý quyền", chiAdmin: true }];

it("lets an Admin untick a legacy Admin-only grant held by STAFF but never tick a new one", async () => {
  api.getCatalog.mockResolvedValue(ok(legacyCatalog));
  api.getSnapshot.mockResolvedValue(snapshot({ quyen: ["SYSTEM_CONFIG", "CARE_UPDATE"] }));
  api.putPermissions.mockResolvedValue({ success: true, data: employee({ quyen: ["CARE_UPDATE"] }), etag: '"v2"' });
  const w = await open();
  expect(grant(w, "SYSTEM_CONFIG").element.checked).toBe(true);
  expect(grant(w, "SYSTEM_CONFIG").element.disabled).toBe(false);
  expect(grant(w, "PERMISSION_MANAGE").element.checked).toBe(false);
  expect(grant(w, "PERMISSION_MANAGE").element.disabled).toBe(true);
  expect(w.text()).toContain("chỉ có thể gỡ");
  await grant(w, "SYSTEM_CONFIG").setValue(false); await fillReason(w, "Gỡ quyền legacy");
  await w.get('[data-action="review"]').trigger("click");
  await w.get('[data-action="confirm"]').trigger("click"); await flushPromises();
  expect(api.putPermissions.mock.calls[0][1].quyen).toEqual(["CARE_UPDATE"]);
  expect(w.text()).not.toContain("Phiên làm việc không còn quyền quản lý");
});

it("lets an Admin change other grants of a legacy STAFF while the Admin-only grant stays retained", async () => {
  api.getCatalog.mockResolvedValue(ok(legacyCatalog));
  api.getSnapshot.mockResolvedValue(snapshot({ quyen: ["SYSTEM_CONFIG"] }));
  api.putPermissions.mockResolvedValue({ success: true, data: employee({ quyen: ["CARE_UPDATE", "SYSTEM_CONFIG"] }), etag: '"v2"' });
  const w = await open();
  await grant(w, "CARE_UPDATE").setValue(true); await fillReason(w, "Thêm chăm sóc");
  await w.get('[data-action="review"]').trigger("click");
  await w.get('[data-action="confirm"]').trigger("click"); await flushPromises();
  expect(api.putPermissions.mock.calls[0][1].quyen).toEqual(["CARE_UPDATE", "SYSTEM_CONFIG"]);
});

it("offers no editable checklist when the catalog cannot be loaded and allows retry", async () => {
  api.getCatalog.mockRejectedValueOnce({ success: false, errorCode: "TEMPORARY_FAILURE", message: "Danh mục tạm thời không khả dụng." });
  const w = await open();
  expect(w.find("input[data-grant]").exists()).toBe(false);
  expect(w.get('[role="alert"]').text()).toContain("Danh mục tạm thời không khả dụng.");
  api.getCatalog.mockResolvedValueOnce(ok(catalog));
  await w.get('[data-action="load-retry"]').trigger("click"); await flushPromises();
  expect(w.find("input[data-grant]").exists()).toBe(true);
});

it("requires a reason, shows a diff, and sends only the canonical body with If-Match in the header", async () => {
  api.putPermissions.mockResolvedValue({ success: true, data: employee({ quyen: ["BOOKING_APPROVE", "CARE_UPDATE"] }), etag: '"v2"' });
  const saved = [];
  const w = await open();
  w.vm.$.emit; // keep wrapper alive for emitted assertions
  await grant(w, "CARE_UPDATE").setValue(true);
  expect(w.get('[data-action="review"]').element.disabled).toBe(true);
  await fillReason(w);
  expect(w.get('[data-action="review"]').element.disabled).toBe(false);
  expect(w.get('[data-testid="diff"]').text()).toContain("Cập nhật chăm sóc");
  await w.get('[data-action="review"]').trigger("click");
  expect(api.putPermissions).not.toHaveBeenCalled();
  expect(w.get('[data-testid="confirmation"]').text()).toContain("Cần hỗ trợ ca sáng");
  await w.get('[data-action="confirm"]').trigger("click"); await flushPromises();
  expect(api.putPermissions).toHaveBeenCalledTimes(1);
  const [id, body, etag] = api.putPermissions.mock.calls[0];
  expect([id, etag]).toEqual([5, '"v1"']);
  expect(Object.keys(body).sort()).toEqual(["lyDo", "quyen", "requestId"]);
  expect(body).toMatchObject({ quyen: ["BOOKING_APPROVE", "CARE_UPDATE"], lyDo: "Cần hỗ trợ ca sáng" });
  expect(w.get('[role="status"]').text()).toContain("Đã lưu");
  expect(w.emitted("saved")[0][0]).toMatchObject({ maNhanVien: 5 });
  saved.push(w.emitted("saved"));
});

it("shows revoking everything for [] and warns that ADMIN overrides remain", async () => {
  api.getSnapshot.mockResolvedValue(snapshot({ vaiTro: "ADMIN", quyen: ["CARE_UPDATE", "SYSTEM_CONFIG"] }));
  const w = await open();
  expect(grant(w, "SYSTEM_CONFIG").element.disabled).toBe(false);
  await grant(w, "CARE_UPDATE").setValue(false); await grant(w, "SYSTEM_CONFIG").setValue(false);
  await fillReason(w, "Thu hồi toàn bộ");
  expect(w.get('[data-testid="diff"]').text()).toContain("Thu hồi toàn bộ quyền");
  expect(w.get('[data-testid="admin-override-warning"]').text()).toContain("Admin");
  await w.get('[data-action="review"]').trigger("click");
  api.putPermissions.mockResolvedValue({ success: true, data: employee({ vaiTro: "ADMIN", quyen: [] }), etag: '"v2"' });
  await w.get('[data-action="confirm"]').trigger("click"); await flushPromises();
  expect(api.putPermissions.mock.calls[0][1].quyen).toEqual([]);
});

it("keeps the draft on 412, requires an explicit reload and a new confirmation, then uses a new key and ETag", async () => {
  api.putPermissions.mockRejectedValueOnce({ success: false, errorCode: "PRECONDITION_FAILED", message: "Hồ sơ đã thay đổi." });
  const w = await open();
  await grant(w, "CARE_UPDATE").setValue(true); await fillReason(w);
  await w.get('[data-action="review"]').trigger("click");
  await w.get('[data-action="confirm"]').trigger("click"); await flushPromises();
  expect(w.get('[role="alert"]').text()).toContain("Hồ sơ đã thay đổi.");
  expect(grant(w, "CARE_UPDATE").element.checked).toBe(true);
  expect(w.get('textarea[name="lyDo"]').element.value).toContain("Cần hỗ trợ ca sáng");
  expect(api.getSnapshot).toHaveBeenCalledTimes(1);
  expect(w.find('[data-action="confirm"]').exists()).toBe(false);
  api.getSnapshot.mockResolvedValueOnce(snapshot({ quyen: ["BOOKING_APPROVE", "SYSTEM_CONFIG"] }, '"v9"'));
  await w.get('[data-action="reload"]').trigger("click"); await flushPromises();
  expect(api.putPermissions).toHaveBeenCalledTimes(1);
  expect(grant(w, "CARE_UPDATE").element.checked).toBe(true);
  expect(w.find('[data-action="confirm"]').exists()).toBe(false);
  api.putPermissions.mockResolvedValueOnce({ success: true, data: employee(), etag: '"v10"' });
  await w.get('[data-action="review"]').trigger("click");
  await w.get('[data-action="confirm"]').trigger("click"); await flushPromises();
  const [first, second] = api.putPermissions.mock.calls;
  expect(second[2]).toBe('"v9"');
  expect(second[1].requestId).not.toBe(first[1].requestId);
});

it("retries an unknown outcome with the same requestId, body and If-Match and locks the payload meanwhile", async () => {
  api.putPermissions.mockRejectedValueOnce({ success: false, message: "Mất kết nối" });
  const w = await open();
  await grant(w, "CARE_UPDATE").setValue(true); await fillReason(w);
  await w.get('[data-action="review"]').trigger("click");
  await w.get('[data-action="confirm"]').trigger("click"); await flushPromises();
  expect(w.get('[role="alert"]').text()).toContain("Mất kết nối");
  expect(w.get("fieldset").element.disabled).toBe(true);
  expect(w.get('textarea[name="lyDo"]').element.disabled).toBe(true);
  api.putPermissions.mockResolvedValueOnce({ success: true, data: employee(), etag: '"v2"' });
  await w.get('[data-action="retry"]').trigger("click"); await flushPromises();
  const [first, second] = api.putPermissions.mock.calls;
  expect(second).toEqual(first);
  expect(w.emitted("saved")).toHaveLength(1);
});

it("discarding an unknown outcome is explicit, reloads the snapshot and releases the payload", async () => {
  api.putPermissions.mockRejectedValueOnce({ success: false, message: "Mất kết nối" });
  const w = await open();
  await grant(w, "CARE_UPDATE").setValue(true); await fillReason(w);
  await w.get('[data-action="review"]').trigger("click");
  await w.get('[data-action="confirm"]').trigger("click"); await flushPromises();
  await w.get('[data-action="discard"]').trigger("click"); await flushPromises();
  expect(api.getSnapshot).toHaveBeenCalledTimes(2);
  expect(w.get("fieldset").element.disabled).toBe(false);
});

it("sends one request for a double click", async () => {
  let release; api.putPermissions.mockReturnValue(new Promise((resolve) => { release = resolve; }));
  const w = await open();
  await grant(w, "CARE_UPDATE").setValue(true); await fillReason(w);
  await w.get('[data-action="review"]').trigger("click");
  const confirm = w.get('[data-action="confirm"]');
  await confirm.trigger("click"); await confirm.trigger("click");
  expect(api.putPermissions).toHaveBeenCalledTimes(1);
  expect(confirm.element.disabled).toBe(true);
  release({ success: true, data: employee(), etag: '"v2"' }); await flushPromises();
});

it("keeps field errors and does not report success on validation, 409 and unexpected failures", async () => {
  api.putPermissions.mockRejectedValueOnce({ success: false, errorCode: "VALIDATION_FAILED", message: "Dữ liệu không hợp lệ", errors: [{ field: "lyDo", message: "Lý do quá dài." }] });
  const w = await open();
  await grant(w, "CARE_UPDATE").setValue(true); await fillReason(w);
  await w.get('[data-action="review"]').trigger("click");
  await w.get('[data-action="confirm"]').trigger("click"); await flushPromises();
  expect(w.emitted("saved")).toBeUndefined();
  expect(w.text()).not.toContain("Đã lưu");
  const reason = w.get('textarea[name="lyDo"]');
  expect(reason.attributes("aria-invalid")).toBe("true");
  const described = document.getElementById(reason.attributes("aria-describedby").split(" ").at(-1));
  expect(described.textContent).toContain("Lý do quá dài.");
  api.putPermissions.mockRejectedValueOnce({ success: false, errorCode: "CONFLICT", message: "Nhân viên còn thú cưng đang chăm sóc, không thể thu hồi CARE_UPDATE." });
  await w.get('[data-action="review"]').trigger("click");
  await w.get('[data-action="confirm"]').trigger("click"); await flushPromises();
  expect(w.get('[role="alert"]').text()).toContain("còn thú cưng đang chăm sóc");
  expect(w.emitted("saved")).toBeUndefined();
});

it("disables the editor and refreshes the session on 403, and handles a manipulated self target", async () => {
  api.putPermissions.mockRejectedValueOnce({ success: false, errorCode: "FORBIDDEN", message: "Không có quyền." });
  const w = await open();
  await grant(w, "CARE_UPDATE").setValue(true); await fillReason(w);
  await w.get('[data-action="review"]').trigger("click");
  await w.get('[data-action="confirm"]').trigger("click"); await flushPromises();
  expect(auth.refreshCurrentUser).toHaveBeenCalled();
  expect(w.get("fieldset").element.disabled).toBe(true);
  expect(w.find('[data-action="review"]').exists()).toBe(false);
  expect(w.find('[data-action="confirm"]').exists()).toBe(false);
});

it.each([
  ["self", { maNhanVien: 1 }, "tài khoản của chính bạn"],
  ["inactive", { dangHoatDong: false }, "ngừng hoạt động"],
])("shows %s targets read-only with the reason", async (_n, over, text) => {
  api.getSnapshot.mockResolvedValue(snapshot(over));
  const w = await open({ employeeId: over.maNhanVien ?? 5, mode: "permissions" });
  expect(w.get('[data-testid="readonly-notice"]').text()).toContain(text);
  expect(w.get("fieldset").element.disabled).toBe(true);
  expect(w.find('[data-action="review"]').exists()).toBe(false);
  // Read-only dialogs never ask for a (pointless) required reason; only "Đóng" remains in the footer.
  expect(w.find('textarea[name="lyDo"]').exists()).toBe(false);
  expect(w.get('[data-action="close"]').exists()).toBe(true);
});

it("changes role through E60 with canonical body and blocks demotion while Admin-only grants remain", async () => {
  api.getSnapshot.mockResolvedValue(snapshot({ vaiTro: "ADMIN", quyen: ["CARE_UPDATE"] }));
  api.putRole.mockResolvedValue({ success: true, data: employee({ vaiTro: "STAFF", quyen: ["CARE_UPDATE"] }), etag: '"v2"' });
  const w = await open({ employeeId: 5, mode: "role" });
  expect(w.find("input[data-grant]").exists()).toBe(false);
  await w.get('select[name="vaiTro"]').setValue("STAFF");
  expect(w.get('[data-testid="diff"]').text()).toContain("Quản trị viên → Nhân viên");
  expect(w.get('[data-testid="diff"]').text()).not.toMatch(/\b(ADMIN|STAFF)\b/);
  expect(w.get('select[name="vaiTro"]').text()).not.toMatch(/\b(ADMIN|STAFF)\b/);
  expect(w.get('[data-testid="role-note"]').text()).not.toMatch(/\bSTAFF\b/);
  expect(w.get('[data-testid="role-note"]').text()).toContain("không tự thêm hoặc gỡ quyền");
  await fillReason(w, "Chuyển bộ phận");
  await w.get('[data-action="review"]').trigger("click");
  await w.get('[data-action="confirm"]').trigger("click"); await flushPromises();
  const [id, body, etag] = api.putRole.mock.calls[0];
  expect([id, etag]).toEqual([5, '"v1"']);
  expect(Object.keys(body).sort()).toEqual(["lyDo", "requestId", "vaiTro"]);
  expect(body).toMatchObject({ vaiTro: "STAFF", lyDo: "Chuyển bộ phận" });

  api.getSnapshot.mockResolvedValue(snapshot({ vaiTro: "ADMIN", quyen: ["SYSTEM_CONFIG"] }));
  const blocked = await open({ employeeId: 5, mode: "role" });
  await blocked.get('select[name="vaiTro"]').setValue("STAFF"); await fillReason(blocked);
  expect(blocked.get('[data-testid="demote-blocker"]').text()).toContain("Cấu hình hệ thống");
  expect(blocked.get('[data-action="review"]').element.disabled).toBe(true);
});

it("ignores a late response of the previous target and resets when the actor changes", async () => {
  let releaseOld; api.getSnapshot.mockReturnValueOnce(new Promise((resolve) => { releaseOld = resolve; }));
  const w = mount(Editor, { props: { employeeId: 5, mode: "permissions" }, global: { plugins: [pinia] } });
  api.getSnapshot.mockResolvedValueOnce(snapshot({ maNhanVien: 6, tenNhanVien: "Nhân viên 6" }, '"v6"'));
  await w.setProps({ employeeId: 6 }); await flushPromises();
  releaseOld(snapshot({ maNhanVien: 5, tenNhanVien: "Nhân viên 5" })); await flushPromises();
  expect(w.text()).toContain("Nhân viên 6");
  expect(w.text()).not.toContain("Nhân viên 5");
  auth.user = { ...auth.user, maNhanVien: 2 }; await flushPromises();
  expect(w.emitted("close")).toHaveLength(1);
});

// P1-01: the payload sent must be exactly what the user reviewed.
async function toConfirmation(w) {
  await grant(w, "CARE_UPDATE").setValue(true); await fillReason(w);
  await w.get('[data-action="review"]').trigger("click");
}

it("locks grants and reason while confirming; 'Quay lại sửa' releases them and the new review is what is sent", async () => {
  api.putPermissions.mockResolvedValue({ success: true, data: employee(), etag: '"v2"' });
  const w = await open();
  await toConfirmation(w);
  expect(w.find('[data-action="confirm"]').exists()).toBe(true);
  for (const code of ["BOOKING_APPROVE", "CARE_UPDATE"]) expect(grant(w, code).element.disabled).toBe(true);
  expect(w.get('textarea[name="lyDo"]').element.disabled).toBe(true);
  expect(w.find('[data-action="review"]').exists()).toBe(false);

  await w.get('[data-action="back"]').trigger("click");
  expect(w.find('[data-action="confirm"]').exists()).toBe(false);
  expect(grant(w, "CARE_UPDATE").element.disabled).toBe(false);
  expect(w.get('textarea[name="lyDo"]').element.disabled).toBe(false);
  await grant(w, "BOOKING_APPROVE").setValue(false);
  await fillReason(w, "Lý do đã sửa");
  await w.get('[data-action="review"]').trigger("click");
  expect(w.get('[data-testid="confirmation"]').text()).toContain("Lý do đã sửa");
  await w.get('[data-action="confirm"]').trigger("click"); await flushPromises();
  const body = api.putPermissions.mock.calls[0][1];
  expect(body.quyen).toEqual(["CARE_UPDATE"]);
  expect(body.lyDo).toBe("Lý do đã sửa");
});

it("sends the reviewed payload even if a locked control is mutated through the DOM during confirmation", async () => {
  api.putPermissions.mockResolvedValue({ success: true, data: employee(), etag: '"v2"' });
  const w = await open();
  await toConfirmation(w);
  const box = grant(w, "BOOKING_APPROVE").element; box.checked = false; box.dispatchEvent(new Event("change"));
  const reason = w.get('textarea[name="lyDo"]').element; reason.value = "Bị đổi lén"; reason.dispatchEvent(new Event("input"));
  await w.get('[data-action="confirm"]').trigger("click"); await flushPromises();
  const body = api.putPermissions.mock.calls[0][1];
  expect(body.quyen).toEqual(["BOOKING_APPROVE", "CARE_UPDATE"]);
  expect(body.lyDo).toBe("Cần hỗ trợ ca sáng");
});

it("locks the role select and reason while confirming and sends the reviewed role", async () => {
  api.getSnapshot.mockResolvedValue(snapshot({ vaiTro: "ADMIN", quyen: ["CARE_UPDATE"] }));
  api.putRole.mockResolvedValue({ success: true, data: employee({ vaiTro: "STAFF", quyen: ["CARE_UPDATE"] }), etag: '"v2"' });
  const w = await open({ employeeId: 5, mode: "role" });
  await w.get('select[name="vaiTro"]').setValue("STAFF"); await fillReason(w, "Chuyển bộ phận");
  await w.get('[data-action="review"]').trigger("click");
  expect(w.get('select[name="vaiTro"]').element.disabled).toBe(true);
  expect(w.get('textarea[name="lyDo"]').element.disabled).toBe(true);
  const select = w.get('select[name="vaiTro"]').element; select.value = "ADMIN"; select.dispatchEvent(new Event("change"));
  await w.get('[data-action="confirm"]').trigger("click"); await flushPromises();
  expect(api.putRole.mock.calls[0][1]).toMatchObject({ vaiTro: "STAFF", lyDo: "Chuyển bộ phận" });
  expect(api.putRole).toHaveBeenCalledTimes(1);
});

it("a double confirm click and a retry-free second click create one mutation, and 412 leaves no confirm button until reload + review", async () => {
  api.putPermissions.mockRejectedValueOnce({ success: false, errorCode: "PRECONDITION_FAILED", message: "Hồ sơ đã thay đổi." });
  const w = await open();
  await toConfirmation(w);
  const confirm = w.get('[data-action="confirm"]');
  confirm.trigger("click"); confirm.trigger("click"); await flushPromises();
  expect(api.putPermissions).toHaveBeenCalledTimes(1);
  expect(w.find('[data-action="confirm"]').exists()).toBe(false);
  await confirm.trigger("click"); await flushPromises(); // stale handler after the 412 must be inert
  expect(api.putPermissions).toHaveBeenCalledTimes(1);
  // Reviewing again without reloading must not allow a send with the stale ETag.
  expect(w.get('[data-action="review"]').element.disabled).toBe(true);
  await w.get('[data-action="review"]').trigger("click");
  expect(w.find('[data-action="confirm"]').exists()).toBe(false);
  expect(w.find('[data-action="reload"]').exists()).toBe(true);
  expect(api.putPermissions).toHaveBeenCalledTimes(1);
});

// P1-05: a 503 TEMPORARY_FAILURE is an unknown outcome exactly like a network error:
// the reviewed command must survive and be retried unchanged.
const temporary = (message = "Hệ thống tạm thời gián đoạn") => ({ success: false, errorCode: "TEMPORARY_FAILURE", message });
async function confirmPermissions(w) {
  await toConfirmation(w);
  await w.get('[data-action="confirm"]').trigger("click"); await flushPromises();
}
async function confirmRole(w) {
  await w.get('select[name="vaiTro"]').setValue("STAFF"); await fillReason(w, "Chuyển bộ phận");
  await w.get('[data-action="review"]').trigger("click");
  await w.get('[data-action="confirm"]').trigger("click"); await flushPromises();
}
const adminRoleSnapshot = () => snapshot({ vaiTro: "ADMIN", quyen: ["CARE_UPDATE"] });

it("P1-05: a 503 on permissions keeps the reviewed command; retry resends the same requestId, body and If-Match", async () => {
  api.putPermissions.mockRejectedValueOnce(temporary());
  const w = await open();
  await confirmPermissions(w);
  expect(w.get('[role="alert"]').text()).toContain("tạm thời gián đoạn");
  expect(w.get('[aria-label="Kết quả chưa xác định"]').exists()).toBe(true);
  api.putPermissions.mockResolvedValueOnce({ success: true, data: employee({ quyen: ["BOOKING_APPROVE", "CARE_UPDATE"] }), etag: '"v2"' });
  await w.get('[data-action="retry"]').trigger("click"); await flushPromises();
  expect(api.putPermissions).toHaveBeenCalledTimes(2);
  const [first, second] = api.putPermissions.mock.calls;
  expect(second).toEqual(first);
  expect(second[0]).toBe(5);
  expect(second[1].requestId).toBe(first[1].requestId);
  expect(second[2]).toBe('"v1"');
  expect(w.emitted("saved")).toHaveLength(1);
  expect(w.text()).toContain("Đã lưu thay đổi.");
  expect(w.find('[data-action="retry"]').exists()).toBe(false);
  expect(w.find('[role="alert"]').exists()).toBe(false);
  expect(api.getSnapshot).toHaveBeenCalledTimes(1);
});

it("P1-05: a 503 on a role change keeps the reviewed command; retry resends the same requestId, body and If-Match", async () => {
  api.getSnapshot.mockResolvedValue(adminRoleSnapshot());
  api.putRole.mockRejectedValueOnce(temporary());
  const w = await open({ employeeId: 5, mode: "role" });
  await confirmRole(w);
  expect(w.get('[data-action="retry"]').exists()).toBe(true);
  api.putRole.mockResolvedValueOnce({ success: true, data: employee({ vaiTro: "STAFF", quyen: ["CARE_UPDATE"] }), etag: '"v2"' });
  await w.get('[data-action="retry"]').trigger("click"); await flushPromises();
  expect(api.putRole).toHaveBeenCalledTimes(2);
  const [first, second] = api.putRole.mock.calls;
  expect(second).toEqual(first);
  expect(second[1]).toMatchObject({ vaiTro: "STAFF", lyDo: "Chuyển bộ phận", requestId: first[1].requestId });
  expect(second[2]).toBe('"v1"');
  expect(w.emitted("saved")).toHaveLength(1);
});

it("P1-05: consecutive 503s never lose the command and never mint a new requestId", async () => {
  api.putPermissions.mockRejectedValueOnce(temporary()).mockRejectedValueOnce(temporary()).mockRejectedValueOnce(temporary());
  const w = await open();
  await confirmPermissions(w);
  for (let i = 0; i < 2; i += 1) {
    await w.get('[data-action="retry"]').trigger("click"); await flushPromises();
    expect(w.get('[data-action="retry"]').exists()).toBe(true);
    expect(w.get("fieldset").element.disabled).toBe(true);
  }
  api.putPermissions.mockResolvedValueOnce({ success: true, data: employee(), etag: '"v2"' });
  await w.get('[data-action="retry"]').trigger("click"); await flushPromises();
  expect(api.putPermissions).toHaveBeenCalledTimes(4);
  const ids = new Set(api.putPermissions.mock.calls.map((c) => c[1].requestId));
  expect(ids.size).toBe(1);
  const bodies = new Set(api.putPermissions.mock.calls.map((c) => JSON.stringify(c)));
  expect(bodies.size).toBe(1);
  expect(w.emitted("saved")).toHaveLength(1);
});

it("P1-05: no automatic retry loop after a 503", async () => {
  api.putPermissions.mockRejectedValue(temporary());
  const w = await open();
  await confirmPermissions(w);
  await flushPromises(); await new Promise((r) => setTimeout(r, 20)); await flushPromises();
  expect(api.putPermissions).toHaveBeenCalledTimes(1);
});

it("P1-05: a double click on retry after a 503 keeps one request in flight", async () => {
  api.putPermissions.mockRejectedValueOnce(temporary());
  const w = await open();
  await confirmPermissions(w);
  let release; api.putPermissions.mockReturnValueOnce(new Promise((resolve) => { release = resolve; }));
  const retry = w.get('[data-action="retry"]');
  retry.trigger("click"); retry.trigger("click"); await flushPromises();
  expect(api.putPermissions).toHaveBeenCalledTimes(2);
  expect(retry.element.disabled).toBe(true);
  release({ success: true, data: employee(), etag: '"v2"' }); await flushPromises();
  expect(api.putPermissions).toHaveBeenCalledTimes(2);
  expect(w.emitted("saved")).toHaveLength(1);
});

it("P1-05: grants, role select and reason stay locked while the outcome is uncertain after a 503", async () => {
  api.putPermissions.mockRejectedValueOnce(temporary());
  const w = await open();
  await confirmPermissions(w);
  expect(w.get("fieldset").element.disabled).toBe(true);
  for (const code of ["BOOKING_APPROVE", "CARE_UPDATE"]) expect(grant(w, code).element.disabled).toBe(true);
  expect(w.get('textarea[name="lyDo"]').element.disabled).toBe(true);
  expect(w.find('[data-action="review"]').exists()).toBe(false);
  expect(w.find('[data-action="back"]').exists() ? w.get('[data-action="back"]').element.disabled : true).toBe(true);

  api.getSnapshot.mockResolvedValue(adminRoleSnapshot());
  api.putRole.mockRejectedValueOnce(temporary());
  const r = await open({ employeeId: 5, mode: "role" });
  await confirmRole(r);
  expect(r.get('select[name="vaiTro"]').element.disabled).toBe(true);
  expect(r.get('textarea[name="lyDo"]').element.disabled).toBe(true);
});

it("P1-05: discarding after a 503 reloads a fresh snapshot, releases the form and drops the old command", async () => {
  api.putPermissions.mockRejectedValueOnce(temporary());
  const w = await open();
  await confirmPermissions(w);
  api.getSnapshot.mockResolvedValueOnce(snapshot({ quyen: ["BOOKING_APPROVE", "CARE_UPDATE"] }, '"v7"'));
  await w.get('[data-action="discard"]').trigger("click"); await flushPromises();
  expect(api.getSnapshot).toHaveBeenCalledTimes(2);
  expect(w.get("fieldset").element.disabled).toBe(false);
  expect(w.find('[data-action="retry"]').exists()).toBe(false);
  expect(api.putPermissions).toHaveBeenCalledTimes(1);
  api.putPermissions.mockResolvedValueOnce({ success: true, data: employee(), etag: '"v8"' });
  await grant(w, "CARE_UPDATE").setValue(false); await fillReason(w, "Lý do mới");
  await w.get('[data-action="review"]').trigger("click");
  await w.get('[data-action="confirm"]').trigger("click"); await flushPromises();
  const [first, second] = api.putPermissions.mock.calls;
  expect(second[1].requestId).not.toBe(first[1].requestId);
  expect(second[2]).toBe('"v7"');
});

it("P1-05: 503 then 412 on retry forces a reload, shows the new snapshot and requires a new confirmation with a new requestId", async () => {
  api.putPermissions.mockRejectedValueOnce(temporary()).mockRejectedValueOnce({ success: false, errorCode: "PRECONDITION_FAILED", message: "Hồ sơ đã thay đổi." });
  const w = await open();
  await confirmPermissions(w);
  await w.get('[data-action="retry"]').trigger("click"); await flushPromises();
  expect(api.putPermissions).toHaveBeenCalledTimes(2);
  expect(w.text()).toContain("Hồ sơ đã thay đổi.");
  expect(w.find('[data-action="retry"]').exists()).toBe(false);
  expect(w.find('[data-action="confirm"]').exists()).toBe(false);
  expect(w.find('[data-action="reload"]').exists()).toBe(true);
  expect(grant(w, "CARE_UPDATE").element.checked).toBe(true); // draft kept
  api.getSnapshot.mockResolvedValueOnce(snapshot({ quyen: ["BOOKING_APPROVE"] }, '"v9"'));
  await w.get('[data-action="reload"]').trigger("click"); await flushPromises();
  expect(api.putPermissions).toHaveBeenCalledTimes(2);
  expect(w.find('[data-action="confirm"]').exists()).toBe(false);
  api.putPermissions.mockResolvedValueOnce({ success: true, data: employee(), etag: '"v10"' });
  await w.get('[data-action="review"]').trigger("click");
  await w.get('[data-action="confirm"]').trigger("click"); await flushPromises();
  const [first, , third] = api.putPermissions.mock.calls;
  expect(third[1].requestId).not.toBe(first[1].requestId);
  expect(third[2]).toBe('"v9"');
});

it("P1-05: 503 then 403 on retry stops mutating, blocks the editor and refreshes the session", async () => {
  api.putPermissions.mockRejectedValueOnce(temporary()).mockRejectedValueOnce({ success: false, errorCode: "FORBIDDEN", message: "Không có quyền." });
  const w = await open();
  await confirmPermissions(w);
  await w.get('[data-action="retry"]').trigger("click"); await flushPromises();
  expect(auth.refreshCurrentUser).toHaveBeenCalled();
  expect(w.get("fieldset").element.disabled).toBe(true);
  expect(w.find('[data-action="retry"]').exists()).toBe(false);
  expect(w.find('[data-action="confirm"]').exists()).toBe(false);
  expect(w.find('[data-action="review"]').exists()).toBe(false);
  expect(api.putPermissions).toHaveBeenCalledTimes(2);
});

it("P1-05: 503 then VALIDATION_FAILED on retry returns an editable draft with field errors", async () => {
  api.putPermissions.mockRejectedValueOnce(temporary()).mockRejectedValueOnce({ success: false, errorCode: "VALIDATION_FAILED", message: "Dữ liệu không hợp lệ", errors: [{ field: "lyDo", message: "Lý do quá dài." }] });
  const w = await open();
  await confirmPermissions(w);
  await w.get('[data-action="retry"]').trigger("click"); await flushPromises();
  expect(w.find('[data-action="retry"]').exists()).toBe(false);
  expect(w.get("fieldset").element.disabled).toBe(false);
  expect(w.get('textarea[name="lyDo"]').attributes("aria-invalid")).toBe("true");
  expect(w.emitted("saved")).toBeUndefined();
});

it.each([
  ["IDEMPOTENCY_CONFLICT", "Request id đã dùng với nội dung khác."],
  ["INVALID_TRANSITION", "Không thể chuyển trạng thái."],
  ["CAPACITY_EXCEEDED", "Vượt giới hạn."],
])("P1-05: 503 then %s is a determined outcome, not an uncertain one", async (errorCode, message) => {
  api.putPermissions.mockRejectedValueOnce(temporary()).mockRejectedValueOnce({ success: false, errorCode, message });
  const w = await open();
  await confirmPermissions(w);
  await w.get('[data-action="retry"]').trigger("click"); await flushPromises();
  expect(w.get('[role="alert"]').text()).toContain(message);
  expect(w.find('[data-action="retry"]').exists()).toBe(false);
  expect(w.get("fieldset").element.disabled).toBe(false);
  expect(w.emitted("saved")).toBeUndefined();
});

it("P1-05: an actor change after a 503 closes the editor and never resends the old command", async () => {
  api.putPermissions.mockRejectedValueOnce(temporary());
  const w = await open();
  await confirmPermissions(w);
  auth.user = { ...auth.user, maNhanVien: 2 }; await flushPromises();
  expect(w.emitted("close")).toHaveLength(1);
  expect(w.find('[data-action="retry"]').exists()).toBe(false);
  expect(api.putPermissions).toHaveBeenCalledTimes(1);
});

it("P1-05: a logout (token cleared) after a 503 never resends the old command", async () => {
  api.putPermissions.mockRejectedValueOnce(temporary());
  const w = await open();
  await confirmPermissions(w);
  auth.token = null; await flushPromises();
  expect(w.find('[data-action="retry"]').exists()).toBe(false);
  expect(w.emitted("close")).toHaveLength(1);
  expect(api.putPermissions).toHaveBeenCalledTimes(1);
});

it("P1-05: switching target after a 503 never sends the old command to the new target", async () => {
  api.putPermissions.mockRejectedValueOnce(temporary());
  const w = await open();
  await confirmPermissions(w);
  api.getSnapshot.mockResolvedValueOnce(snapshot({ maNhanVien: 6, tenNhanVien: "Nhân viên 6" }, '"v6"'));
  await w.setProps({ employeeId: 6 }); await flushPromises();
  expect(w.text()).toContain("Nhân viên 6");
  expect(w.find('[data-action="retry"]').exists()).toBe(false);
  expect(w.find('[data-action="confirm"]').exists()).toBe(false);
  expect(api.putPermissions).toHaveBeenCalledTimes(1);
});

it("P1-05: when the service cannot read the ETag of a successful write (unavailable()), retry only replays the same requestId", async () => {
  const unreadable = { success: false, errorCode: "TEMPORARY_FAILURE", message: "Không đọc được phiên bản hồ sơ. Vui lòng tải lại trước khi sửa." };
  api.putPermissions.mockRejectedValueOnce(unreadable);
  const w = await open();
  await confirmPermissions(w);
  expect(w.get('[data-action="retry"]').exists()).toBe(true);
  expect(w.emitted("saved")).toBeUndefined();
  api.putPermissions.mockResolvedValueOnce({ success: true, data: employee({ quyen: ["BOOKING_APPROVE", "CARE_UPDATE"] }), etag: '"v2"' }); // idempotent replay
  await w.get('[data-action="retry"]').trigger("click"); await flushPromises();
  const [first, second] = api.putPermissions.mock.calls;
  expect(second).toEqual(first);
  expect(api.putPermissions).toHaveBeenCalledTimes(2);
  expect(w.emitted("saved")).toHaveLength(1);
});

// P1-06: after a 412 the kept draft must be reconciled with the fresh snapshot and policy.
const preconditionFailed = { success: false, errorCode: "PRECONDITION_FAILED", message: "Hồ sơ đã thay đổi." };
async function conflictThenReload(w, freshData, freshEtag = '"v9"', mutate = "putPermissions") {
  api[mutate].mockRejectedValueOnce(preconditionFailed);
  await w.get('[data-action="review"]').trigger("click");
  await w.get('[data-action="confirm"]').trigger("click"); await flushPromises();
  api.getSnapshot.mockResolvedValueOnce(snapshot(freshData, freshEtag));
  await w.get('[data-action="reload"]').trigger("click"); await flushPromises();
}

it("P1-06: a legacy Admin-only grant revoked by another Admin is dropped from the draft after 412 + reload; valid changes stay", async () => {
  api.getCatalog.mockResolvedValue(ok(legacyCatalog));
  api.getSnapshot.mockResolvedValue(snapshot({ quyen: ["BOOKING_APPROVE", "SYSTEM_CONFIG"] }));
  const w = await open();
  await grant(w, "CARE_UPDATE").setValue(true); await fillReason(w);
  await conflictThenReload(w, { quyen: ["BOOKING_APPROVE"] });
  expect(grant(w, "SYSTEM_CONFIG").element.checked).toBe(false);
  expect(grant(w, "SYSTEM_CONFIG").element.disabled).toBe(true);
  expect(grant(w, "CARE_UPDATE").element.checked).toBe(true);
  expect(w.get('[data-testid="draft-notice"]').text()).toContain("Cấu hình hệ thống");
  expect(w.get('[data-testid="diff"]').text()).toContain("Thêm: Cập nhật chăm sóc");
  expect(w.get('[data-testid="diff"]').text()).not.toContain("Cấu hình hệ thống");
  expect(w.find('[data-action="confirm"]').exists()).toBe(false); // explicit re-confirmation needed
  expect(api.putPermissions).toHaveBeenCalledTimes(1);          // no automatic mutation
  api.putPermissions.mockResolvedValueOnce({ success: true, data: employee({ quyen: ["BOOKING_APPROVE", "CARE_UPDATE"] }), etag: '"v10"' });
  await w.get('[data-action="review"]').trigger("click");
  await w.get('[data-action="confirm"]').trigger("click"); await flushPromises();
  const [first, second] = api.putPermissions.mock.calls;
  expect(second[1].quyen).toEqual(["BOOKING_APPROVE", "CARE_UPDATE"]);
  expect(second[2]).toBe('"v9"');
  expect(second[1].requestId).not.toBe(first[1].requestId);
  expect(auth.refreshCurrentUser).not.toHaveBeenCalled();
  expect(w.text()).not.toContain("Phiên làm việc không còn quyền quản lý");
  expect(w.emitted("saved")).toHaveLength(1);
});

it("P1-06: a legacy Admin-only grant still held after reload stays tickable-to-remove and no notice is shown", async () => {
  api.getCatalog.mockResolvedValue(ok(legacyCatalog));
  api.getSnapshot.mockResolvedValue(snapshot({ quyen: ["BOOKING_APPROVE", "SYSTEM_CONFIG"] }));
  const w = await open();
  await grant(w, "CARE_UPDATE").setValue(true); await fillReason(w);
  await conflictThenReload(w, { quyen: ["BOOKING_APPROVE", "SYSTEM_CONFIG"], tenNhanVien: "Nhân viên 5" });
  expect(grant(w, "SYSTEM_CONFIG").element.checked).toBe(true);
  expect(grant(w, "SYSTEM_CONFIG").element.disabled).toBe(false);
  expect(w.find('[data-testid="draft-notice"]').exists()).toBe(false);
});

it("P1-06: when the Admin-only grant the draft removed was already removed by someone else the draft stays consistent", async () => {
  api.getCatalog.mockResolvedValue(ok(legacyCatalog));
  api.getSnapshot.mockResolvedValue(snapshot({ quyen: ["BOOKING_APPROVE", "SYSTEM_CONFIG"] }));
  const w = await open();
  await grant(w, "SYSTEM_CONFIG").setValue(false); await fillReason(w);
  await conflictThenReload(w, { quyen: ["BOOKING_APPROVE"] });
  expect(w.find('[data-testid="draft-notice"]').exists()).toBe(false);
  expect(w.find('[data-testid="diff"]').exists()).toBe(false);
  expect(w.get('[data-action="review"]').element.disabled).toBe(true);
});

it("P1-06: a concurrent demotion ADMIN → STAFF drops the Admin-only grants added in the draft and keeps the rest", async () => {
  api.getCatalog.mockResolvedValue(ok(legacyCatalog));
  api.getSnapshot.mockResolvedValue(snapshot({ vaiTro: "ADMIN", quyen: ["BOOKING_APPROVE"] }));
  const w = await open();
  expect(grant(w, "SYSTEM_CONFIG").element.disabled).toBe(false);
  await grant(w, "SYSTEM_CONFIG").setValue(true); await grant(w, "CARE_UPDATE").setValue(true); await fillReason(w);
  await conflictThenReload(w, { vaiTro: "STAFF", quyen: ["BOOKING_APPROVE"] });
  expect(grant(w, "SYSTEM_CONFIG").element.checked).toBe(false);
  expect(grant(w, "SYSTEM_CONFIG").element.disabled).toBe(true);
  expect(grant(w, "CARE_UPDATE").element.checked).toBe(true);
  expect(w.get('[data-testid="draft-notice"]').text()).toContain("Cấu hình hệ thống");
  api.putPermissions.mockResolvedValueOnce({ success: true, data: employee({ quyen: ["BOOKING_APPROVE", "CARE_UPDATE"] }), etag: '"v10"' });
  await w.get('[data-action="review"]').trigger("click");
  await w.get('[data-action="confirm"]').trigger("click"); await flushPromises();
  expect(api.putPermissions.mock.calls[1][1].quyen).toEqual(["BOOKING_APPROVE", "CARE_UPDATE"]);
});

it("P1-06: a concurrent demotion leaves nothing to save when the draft only added Admin-only grants", async () => {
  api.getCatalog.mockResolvedValue(ok(legacyCatalog));
  api.getSnapshot.mockResolvedValue(snapshot({ vaiTro: "ADMIN", quyen: ["BOOKING_APPROVE"] }));
  const w = await open();
  await grant(w, "SYSTEM_CONFIG").setValue(true); await fillReason(w);
  await conflictThenReload(w, { vaiTro: "STAFF", quyen: ["BOOKING_APPROVE"] });
  expect(grant(w, "SYSTEM_CONFIG").element.checked).toBe(false);
  expect(w.get('[data-action="review"]').element.disabled).toBe(true);
  expect(w.find('[data-action="confirm"]').exists()).toBe(false);
  expect(api.putPermissions).toHaveBeenCalledTimes(1);
});

it("P1-06: a concurrent promotion STAFF → ADMIN keeps the draft and needs no notice", async () => {
  api.getCatalog.mockResolvedValue(ok(legacyCatalog));
  api.getSnapshot.mockResolvedValue(snapshot({ quyen: ["BOOKING_APPROVE"] }));
  const w = await open();
  await grant(w, "CARE_UPDATE").setValue(true); await fillReason(w);
  await conflictThenReload(w, { vaiTro: "ADMIN", quyen: ["BOOKING_APPROVE"] });
  expect(grant(w, "CARE_UPDATE").element.checked).toBe(true);
  expect(grant(w, "SYSTEM_CONFIG").element.disabled).toBe(false);
  expect(w.find('[data-testid="draft-notice"]').exists()).toBe(false);
});

it("P1-06: a role draft is re-validated against the fresh snapshot (already demoted / new Admin-only grant)", async () => {
  api.getCatalog.mockResolvedValue(ok(legacyCatalog));
  api.getSnapshot.mockResolvedValue(adminRoleSnapshot());
  const w = await open({ employeeId: 5, mode: "role" });
  await w.get('select[name="vaiTro"]').setValue("STAFF"); await fillReason(w, "Chuyển bộ phận");
  await conflictThenReload(w, { vaiTro: "STAFF", quyen: ["CARE_UPDATE"] }, '"v9"', "putRole");
  expect(w.get('[data-action="review"]').element.disabled).toBe(true); // already STAFF: nothing to change
  expect(w.find('[data-action="confirm"]').exists()).toBe(false);
  expect(api.putRole).toHaveBeenCalledTimes(1);

  const w2 = await open({ employeeId: 5, mode: "role" });
  await w2.get('select[name="vaiTro"]').setValue("STAFF"); await fillReason(w2, "Chuyển bộ phận");
  await conflictThenReload(w2, { vaiTro: "ADMIN", quyen: ["CARE_UPDATE", "SYSTEM_CONFIG"] }, '"v10"', "putRole");
  expect(w2.get('[data-testid="demote-blocker"]').text()).toContain("Cấu hình hệ thống");
  expect(w2.get('[data-action="review"]').element.disabled).toBe(true);
  expect(api.putRole).toHaveBeenCalledTimes(2);
});

// ---- S3-P1 QA-W3 UI/UX (QA-W3-01/04/05): grouping, search, counts, review hint, stable footer ----
const bigCatalog = [
  ...catalog,
  { maQuyen: "INVOICE_CREATE", tenQuyen: "Tạo hóa đơn", chiAdmin: false },
  { maQuyen: "DEPOSIT_CONFIRM", tenQuyen: "Xác nhận tiền cọc", chiAdmin: false },
  { maQuyen: "NEW_FUTURE_CODE", tenQuyen: "Quyền mới chưa phân nhóm", chiAdmin: false },
];

it("groups the catalog by business domain with a fallback group, and shows total and per-group counts", async () => {
  api.getCatalog.mockResolvedValue(ok(bigCatalog));
  api.getSnapshot.mockResolvedValue(snapshot({ quyen: ["BOOKING_APPROVE", "INVOICE_CREATE"] }));
  const w = await open();
  const groups = w.findAll("[data-group]").map((g) => g.attributes("data-group"));
  expect(groups).toEqual(["booking", "care", "finance", "system", "other"]);
  expect(w.get('[data-group="other"]').text()).toContain("Quyền mới chưa phân nhóm");
  expect(w.get('[data-testid="selection-summary"]').text()).toContain("Đã chọn 2/6 quyền");
  expect(w.get('[data-group-count="booking"]').text()).toContain("1/1");
  expect(w.get('[data-group-count="finance"]').text()).toContain("1/2");
  await grant(w, "CARE_UPDATE").setValue(true);
  expect(w.get('[data-group-count="care"]').text()).toContain("1/1");
  expect(w.get('[data-testid="selection-summary"]').text()).toContain("Đã chọn 3/6 quyền");
});

it("shows the friendly name once, with the technical code as secondary text", async () => {
  const w = await open();
  const label = w.get('label[for="grant-BOOKING_APPROVE"]');
  expect(label.text()).toContain("Duyệt booking");
  expect(label.text()).toContain("BOOKING_APPROVE");
});

it("searches by name or code (diacritics-insensitive) and never loses a selection while filtered or collapsed", async () => {
  api.getCatalog.mockResolvedValue(ok(bigCatalog));
  api.putPermissions.mockResolvedValue({ success: true, data: employee({ quyen: ["BOOKING_APPROVE", "INVOICE_CREATE"] }), etag: '"v2"' });
  const w = await open();
  await grant(w, "INVOICE_CREATE").setValue(true);
  await w.get('[data-testid="permission-search"]').setValue("cham soc");
  expect(w.findAll("[data-group]").map((g) => g.attributes("data-group"))).toEqual(["care"]);
  await w.get('[data-testid="permission-search"]').setValue("approve");
  expect(w.find('input[data-grant="BOOKING_APPROVE"]').exists()).toBe(true);
  expect(w.find('input[data-grant="CARE_UPDATE"]').exists()).toBe(false);
  await w.get('[data-testid="permission-search"]').setValue("khong co quyen nay");
  expect(w.get('[data-testid="search-empty"]').attributes("role")).toBe("status");
  // collapse the finance group, then clear the filter: selection must be intact
  await w.get('[data-testid="permission-search"]').setValue("");
  await w.get('[data-group-toggle="finance"]').trigger("click");
  expect(w.get('[data-group-toggle="finance"]').attributes("aria-expanded")).toBe("false");
  expect(w.get('[data-testid="selection-summary"]').text()).toContain("Đã chọn 2/6 quyền");
  await fillReason(w);
  await w.get('[data-action="review"]').trigger("click");
  await w.get('[data-action="confirm"]').trigger("click"); await flushPromises();
  expect(api.putPermissions.mock.calls[0][1].quyen).toEqual(["BOOKING_APPROVE", "INVOICE_CREATE"]);
});

it("explains why review is disabled and links the explanation with aria-describedby (QA-W3-04)", async () => {
  const w = await open();
  const btn = w.get('[data-action="review"]');
  expect(btn.element.disabled).toBe(true);
  const hint = w.get('[data-testid="review-hint"]');
  expect(btn.attributes("aria-describedby")).toBe(hint.attributes("id"));
  expect(hint.text()).toContain("chọn ít nhất một thay đổi");
  expect(hint.text()).toContain("nhập lý do");
  await grant(w, "CARE_UPDATE").setValue(true);
  expect(w.get('[data-testid="review-hint"]').text()).not.toContain("chọn ít nhất một thay đổi");
  expect(w.get('[data-testid="review-hint"]').text()).toContain("nhập lý do");
  await fillReason(w);
  expect(w.find('[data-testid="review-hint"]').exists()).toBe(false);
  expect(w.get('[data-action="review"]').element.disabled).toBe(false);
  expect(w.get('[data-action="review"]').attributes("aria-describedby")).toBeUndefined();
});

it("keeps the primary action in the same footer slot so a double click on confirm sends one request and never hits Đóng (QA-W3-05)", async () => {
  let resolve; api.putPermissions.mockImplementation(() => new Promise((r) => { resolve = r; }));
  const w = await open();
  await grant(w, "CARE_UPDATE").setValue(true); await fillReason(w);
  await w.get('[data-action="review"]').trigger("click");
  const slots = () => w.findAll('[data-testid="dialog-footer"] button').map((b) => b.attributes("data-action"));
  expect(slots()).toEqual(["back", "confirm"]);
  await w.get('[data-action="confirm"]').trigger("click");
  await w.get('[data-action="confirm"]').trigger("click"); // second click while busy
  expect(api.putPermissions).toHaveBeenCalledTimes(1);
  expect(w.get('[data-action="confirm"]').text()).toContain("Đang lưu");
  resolve({ success: true, data: employee({ quyen: ["BOOKING_APPROVE", "CARE_UPDATE"] }), etag: '"v2"' }); await flushPromises();
  // after success the footer flips back: the primary slot is now the (disabled) review button, not Đóng
  expect(slots()).toEqual(["close", "review"]);
  expect(w.get('[data-action="review"]').element.disabled).toBe(true);
  await w.get('[data-action="review"]').trigger("click"); // a late second click lands on a disabled primary, not on Đóng
  expect(w.emitted("close")).toBeUndefined();
  expect(api.putPermissions).toHaveBeenCalledTimes(1);
});

it("falls back to the Vietnamese display table when the API catalog returns the code as the name, and still finds it by code", async () => {
  api.getCatalog.mockResolvedValue(ok([
    { maQuyen: "BOOKING_APPROVE", tenQuyen: "BOOKING_APPROVE", chiAdmin: false },
    { maQuyen: "INVOICE_CREATE", tenQuyen: "INVOICE_CREATE", chiAdmin: false },
    { maQuyen: "UNMAPPED_CODE", tenQuyen: "UNMAPPED_CODE", chiAdmin: false },
  ]));
  const w = await open();
  const label = w.get('label[for="grant-BOOKING_APPROVE"]').text();
  expect(label).toContain("Duyệt booking");
  expect(label).toContain("BOOKING_APPROVE");
  expect(w.get('label[for="grant-UNMAPPED_CODE"]').text().match(/UNMAPPED_CODE/g)).toHaveLength(1); // never name + identical code
  await w.get('[data-testid="permission-search"]').setValue("hoa don");
  expect(w.find('input[data-grant="INVOICE_CREATE"]').exists()).toBe(true);
  expect(w.find('input[data-grant="BOOKING_APPROVE"]').exists()).toBe(false);
});
