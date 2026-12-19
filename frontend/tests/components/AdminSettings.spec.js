// @vitest-environment jsdom
import { flushPromises, mount } from "@vue/test-utils";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import AdminSettingsView from "../../src/views/admin/AdminSettingsView.vue";

const flags = vi.hoisted(() => ({ mock: false }));
vi.mock("../../src/services/api/httpClient", () => ({
  get IS_MOCK_ENABLED() {
    return flags.mock;
  },
}));
const svc = vi.hoisted(() => ({ getCapacitySettings: vi.fn(), patchRoomType: vi.fn() }));
vi.mock("../../src/services/api/adminConfigService", () => ({ adminConfigService: svc }));
const staff = vi.hoisted(() => ({ updateVaccinePolicy: vi.fn(), getMailOutbox: vi.fn(), updateShift: vi.fn(), updateCapacity: vi.fn() }));
vi.mock("../../src/services/api/staffService", () => ({ staffService: staff }));
const catalog = vi.hoisted(() => ({ catalog: vi.fn() }));
vi.mock("../../src/services/api/catalogService", () => ({ catalogService: catalog }));

const settings = () => ({
  success: true,
  data: {
    ca: [],
    ngayNghi: [],
    loaiPhong: [
      { maLoaiPhong: 1, tenPhong: "Phòng thường", giaMoiDem: 200000, soLuongPhong: 5, dangHoatDong: true },
      { maLoaiPhong: 2, tenPhong: "Phòng VIP", giaMoiDem: 500000, soLuongPhong: 2, dangHoatDong: true },
      { maLoaiPhong: 3, tenPhong: "Phòng cũ", giaMoiDem: 150000, soLuongPhong: 0, dangHoatDong: false },
    ],
    extension: { otpEmail: true, cocHotel: false, giuCho: true, phienBan: 3 },
  },
});

const DialogStub = { props: ["visible"], template: '<section v-if="visible" data-testid="dialog"><slot /></section>' };

async function mountView() {
  const wrapper = mount(AdminSettingsView, { global: { stubs: { Dialog: DialogStub } }, attachTo: document.body });
  await flushPromises();
  return wrapper;
}
const rows = (wrapper) => wrapper.findAll('[data-testid="room-row"]');
const byText = (scope, selector, text) => scope.findAll(selector).find((n) => n.text().trim() === text);

let uuid = 0;
beforeEach(() => {
  flags.mock = false;
  uuid = 0;
  vi.spyOn(crypto, "randomUUID").mockImplementation(() => `id-${++uuid}`);
  svc.getCapacitySettings.mockResolvedValue(settings());
  catalog.catalog.mockResolvedValue({ success: true, data: { vaccinePolicy: {}, shifts: [], availability: [] } });
});
afterEach(() => {
  vi.clearAllMocks();
  vi.restoreAllMocks();
  document.body.innerHTML = "";
});

describe("AdminSettingsView", () => {
  it("lists room types including inactive", async () => {
    const wrapper = await mountView();
    expect(rows(wrapper)).toHaveLength(3);
    expect(rows(wrapper)[2].text()).toContain("Đã tắt");
  });

  it("patch room type sends changed fields", async () => {
    svc.patchRoomType.mockResolvedValue({ success: true, data: {}, message: "ok" });
    const wrapper = await mountView();
    const vip = rows(wrapper)[1];
    await vip.get('input[name="soLuongPhong"]').setValue("4");
    await byText(vip, "button", "Lưu").trigger("click");
    await flushPromises();
    expect(svc.patchRoomType).toHaveBeenCalledWith(2, { requestId: "id-1", soLuongPhong: 4 });
    expect(svc.getCapacitySettings).toHaveBeenCalledTimes(2);
  });

  it("reducing rooms requires confirmation", async () => {
    svc.patchRoomType.mockResolvedValue({ success: true, data: {}, message: "ok" });
    const wrapper = await mountView();
    const normal = rows(wrapper)[0];
    await normal.get('input[name="soLuongPhong"]').setValue("3");
    await byText(normal, "button", "Lưu").trigger("click");
    await flushPromises();
    expect(svc.patchRoomType).not.toHaveBeenCalled();
    const dialog = wrapper.get('[data-testid="dialog"]');
    await dialog.get("form").trigger("submit");
    await flushPromises();
    expect(svc.patchRoomType).toHaveBeenCalledWith(1, { requestId: "id-1", soLuongPhong: 3 });
  });

  it("extension settings are read only", async () => {
    const wrapper = await mountView();
    const ext = wrapper.get('[data-testid="extension-settings"]');
    expect(ext.findAll("input, select, textarea")).toHaveLength(0);
    expect(ext.text()).toContain("3");
    expect(ext.text()).toContain("Chỉ đọc trong phiên bản này");
  });

  it("extension settings không lộ key và mã endpoint", async () => {
    const wrapper = await mountView();
    const ext = wrapper.get('[data-testid="extension-settings"]');
    expect(ext.text()).not.toMatch(/E57|cocHotel|Extension settings/);
    expect(ext.text()).toContain("Cấu hình mở rộng");
  });

  it("live mode hides vaccine policy and mail outbox", async () => {
    const wrapper = await mountView();
    expect(wrapper.text()).not.toContain("Hộp thư");
    expect(wrapper.text()).not.toContain("tiêm chủng");
    expect(staff.updateVaccinePolicy).not.toHaveBeenCalled();
    expect(staff.getMailOutbox).not.toHaveBeenCalled();
    expect(catalog.catalog).not.toHaveBeenCalled();
  });

  it("mock mode keeps vaccine policy and mail outbox", async () => {
    flags.mock = true;
    const wrapper = await mountView();
    expect(wrapper.text()).toContain("Hộp thư");
    expect(wrapper.text()).toContain("tiêm chủng");
  });

  it("no shift or capacity editors remain", async () => {
    flags.mock = true;
    const wrapper = await mountView();
    expect(wrapper.find('input[name="tongSlot"]').exists()).toBe(false);
    expect(wrapper.text()).not.toContain("Sức chứa theo ngày");
    expect(staff.updateShift).not.toHaveBeenCalled();
  });
});
