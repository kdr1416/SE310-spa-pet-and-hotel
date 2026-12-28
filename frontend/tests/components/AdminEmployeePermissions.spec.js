// @vitest-environment jsdom
import { flushPromises, mount } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { afterEach, beforeEach, expect, it, vi } from "vitest";

const svc = vi.hoisted(() => ({
  employeePermissionService: { getSnapshot: vi.fn(), getCatalog: vi.fn(), putPermissions: vi.fn(), putRole: vi.fn(), list: vi.fn() },
}));
vi.mock("@/services/api/employeePermissionService", () => svc);
const api = svc.employeePermissionService;
const DialogStub = { props: ["visible"], emits: ["update:visible", "hide"], template: '<section v-if="visible" role="dialog" data-testid="dialog"><slot /></section>' };
const EditorStub = { props: ["employeeId", "mode"], emits: ["saved", "close"], template: '<div data-testid="editor">{{ mode }}:{{ employeeId }}<button data-testid="editor-saved" @click="$emit(\'saved\', { maNhanVien: employeeId, tenNhanVien: \'Đã sửa\', tenDangNhap: \'x\', vaiTro: \'STAFF\', quyen: [], dangHoatDong: true })">saved</button></div>' };
const row = (id, over = {}) => ({ maNhanVien: id, tenNhanVien: `Nhân viên ${id}`, tenDangNhap: `user${id}`, vaiTro: "STAFF", quyen: ["CARE_UPDATE"], dangHoatDong: true, ...over });
const page = (items, trang = 1, tongSo = items.length) => ({ success: true, data: { items, trang, kichThuocTrang: 20, tongSo } });
let auth, pinia, Panel, Wrapper;

async function mountPanel() {
  const w = mount(Panel, { global: { plugins: [pinia], stubs: { Dialog: DialogStub, EmployeePermissionEditor: EditorStub } }, attachTo: document.body });
  await flushPromises();
  return w;
}
beforeEach(async () => {
  vi.resetModules(); vi.doUnmock("@/components/admin/EmployeePermissionsPanel.vue"); vi.doUnmock("@/views/admin/MockAdminStaffView.vue");
  Object.values(api).forEach((fn) => fn.mockReset());
  pinia = createPinia(); setActivePinia(pinia);
  const { useAuthStore } = await import("@/stores/auth");
  auth = useAuthStore(); auth.token = "test-token";
  auth.user = { maNhanVien: 1, vaiTro: "ADMIN", dangHoatDong: true, isActive: true, quyen: ["PERMISSION_MANAGE"] };
  Panel = (await import("@/components/admin/EmployeePermissionsPanel.vue")).default;
});
afterEach(() => { document.body.innerHTML = ""; vi.unstubAllEnvs(); vi.restoreAllMocks(); });

it("LiveStaff_NoMockFallbackAndNoAccountCrud: lists live rows and offers only role/grant actions", async () => {
  api.list.mockResolvedValue(page([row(1, { vaiTro: "ADMIN" }), row(2), row(3, { dangHoatDong: false })]));
  const w = await mountPanel();
  expect(api.list).toHaveBeenCalledWith({ trang: 1, kichThuocTrang: 20 });
  expect(w.findAll("tbody tr")).toHaveLength(3);
  expect(w.text()).not.toMatch(/Tạo tài khoản|Khóa|Kích hoạt|mật khẩu|Username mới/i);
  expect(w.find('input[type="password"]').exists()).toBe(false);
  expect(w.find('button[aria-label="Sửa quyền của Nhân viên 2"]').exists()).toBe(true);
  expect(w.find('button[aria-label="Đổi vai trò của Nhân viên 2"]').exists()).toBe(true);
});

it("shows self and inactive rows as readable (view) but labels them non-editable", async () => {
  api.list.mockResolvedValue(page([row(1, { vaiTro: "ADMIN" }), row(3, { dangHoatDong: false })]));
  const w = await mountPanel();
  expect(w.get('button[aria-label="Xem quyền của Nhân viên 1"]').text()).toContain("Xem");
  expect(w.get('button[aria-label="Xem quyền của Nhân viên 3"]').text()).toContain("Xem");
  expect(w.text()).toContain("Ngừng hoạt động");
});

it("handles loading, empty, 503 with retry and paging", async () => {
  let release; api.list.mockReturnValueOnce(new Promise((resolve) => { release = resolve; }));
  const w = mount(Panel, { global: { plugins: [pinia], stubs: { Dialog: DialogStub, EmployeePermissionEditor: EditorStub } } });
  await flushPromises();
  expect(w.get('[role="status"]').text()).toContain("Đang tải");
  release(page([])); await flushPromises();
  expect(w.text()).toContain("Chưa có nhân viên");
  api.list.mockRejectedValueOnce({ success: false, errorCode: "TEMPORARY_FAILURE", message: "Dịch vụ tạm thời gián đoạn." });
  await w.get('[data-action="reload"]').trigger("click"); await flushPromises();
  expect(w.get('[role="alert"]').text()).toContain("Dịch vụ tạm thời gián đoạn.");
  expect(w.find("tbody tr").exists()).toBe(false);
  api.list.mockResolvedValueOnce(page([row(2)], 1, 45));
  await w.get('[data-action="retry"]').trigger("click"); await flushPromises();
  expect(w.text()).toContain("Trang 1/3");
  api.list.mockResolvedValueOnce(page([row(21)], 2, 45));
  await w.get('[data-action="next"]').trigger("click"); await flushPromises();
  expect(api.list).toHaveBeenLastCalledWith({ trang: 2, kichThuocTrang: 20 });
  expect(w.get('[data-action="prev"]').element.disabled).toBe(false);
});

it("opens the editor for the chosen mode and updates the row from the saved snapshot", async () => {
  api.list.mockResolvedValue(page([row(2)]));
  const w = await mountPanel();
  await w.get('button[aria-label="Sửa quyền của Nhân viên 2"]').trigger("click");
  expect(w.get('[data-testid="editor"]').text()).toContain("permissions:2");
  await w.get('[data-testid="editor-saved"]').trigger("click");
  expect(w.text()).toContain("Đã sửa");
});

it("closes the dialog and drops private rows when the actor changes", async () => {
  api.list.mockResolvedValue(page([row(2)]));
  const w = await mountPanel();
  await w.get('button[aria-label="Đổi vai trò của Nhân viên 2"]').trigger("click");
  expect(w.find('[data-testid="editor"]').exists()).toBe(true);
  api.list.mockResolvedValue(page([row(9, { tenNhanVien: "Của actor khác" })]));
  auth.user = { ...auth.user, maNhanVien: 7 }; await flushPromises();
  expect(w.find('[data-testid="editor"]').exists()).toBe(false);
  expect(w.text()).not.toContain("Nhân viên 2");
});

it("MockStaff_PreservesExistingCreateToggleRoleFlow: wrapper picks the mock screen in mock mode and the live panel in live mode", async () => {
  vi.stubEnv("VITE_USE_MOCK_API", "true"); vi.resetModules();
  const Mock = { template: "<div data-testid='mock-staff'>mock</div>" };
  const Live = { template: "<div data-testid='live-staff'>live</div>" };
  vi.doMock("@/views/admin/MockAdminStaffView.vue", () => ({ default: Mock }));
  vi.doMock("@/components/admin/EmployeePermissionsPanel.vue", () => ({ default: Live }));
  const mockWrapper = mount((await import("@/views/admin/AdminStaffView.vue")).default);
  expect(mockWrapper.find('[data-testid="mock-staff"]').exists()).toBe(true);
  expect(mockWrapper.find('[data-testid="live-staff"]').exists()).toBe(false);
  vi.stubEnv("VITE_USE_MOCK_API", "false"); vi.resetModules();
  vi.doMock("@/views/admin/MockAdminStaffView.vue", () => ({ default: Mock }));
  vi.doMock("@/components/admin/EmployeePermissionsPanel.vue", () => ({ default: Live }));
  const liveWrapper = mount((await import("@/views/admin/AdminStaffView.vue")).default);
  expect(liveWrapper.find('[data-testid="live-staff"]').exists()).toBe(true);
  expect(liveWrapper.find('[data-testid="mock-staff"]').exists()).toBe(false);
});

// ---- S3-P1 QA-W3-01/02: one H1 per page, friendly labels, compact permission summary ----
it("renders no h1 (the page title lives in AppLayout) and a single section heading (QA-W3-02)", async () => {
  api.list.mockResolvedValue(page([row(1), row(2)]));
  const w = await mountPanel();
  expect(w.findAll("h1")).toHaveLength(0);
  expect(w.findAll("h2")).toHaveLength(1);
  expect(w.get("h2").text()).not.toMatch(/Quản lý vai trò và quyền nhân viên/);
});

it("shows Vietnamese role labels and a permission count instead of a long code list (QA-W3-01)", async () => {
  api.list.mockResolvedValue(page([row(1, { vaiTro: "ADMIN" }), row(2, { quyen: ["CARE_UPDATE", "BOOKING_APPROVE", "INVOICE_CREATE"] }), row(3, { quyen: [] })]));
  const w = await mountPanel();
  const rowsText = w.findAll("tbody tr").map((r) => r.text());
  expect(rowsText[0]).toContain("Quản trị viên");
  expect(rowsText[1]).toContain("Nhân viên");
  expect(rowsText[1]).toContain("3 quyền");
  expect(w.get("tbody tr:nth-child(2) summary").text()).toBe("3 quyền");
  expect(w.findAll("tbody tr:nth-child(2) li").map((l) => l.text())).toEqual(["CARE_UPDATE", "BOOKING_APPROVE", "INVOICE_CREATE"]);
  expect(rowsText[2]).toContain("Chưa có quyền");
  expect(w.text()).not.toMatch(/\bSTAFF\b|\bADMIN\b/);
  // action buttons never wrap and stay reachable
  const btn = w.get('button[aria-label="Sửa quyền của Nhân viên 2"]');
  expect(btn.classes()).toContain("whitespace-nowrap");
});
