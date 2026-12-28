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

const countInput = (row) => row.get('input[name="soLuongPhong"]');
async function editCount(row, value) {
  await countInput(row).setValue(String(value));
  await byText(row, "button", "Lưu").trigger("click");
  await flushPromises();
}

it("distinguishes dismissing a decrease from confirming and reloading it", async () => {
  let count = 6;
  svc.getCapacitySettings.mockImplementation(async () => {
    const response = settings();
    response.data.loaiPhong[0].soLuongPhong = count;
    return response;
  });
  svc.patchRoomType.mockImplementation(async (_, body) => {
    count = body.soLuongPhong;
    return { success: true, data: { soLuongPhong: count } };
  });
  let wrapper = await mountView();
  const row = () => rows(wrapper)[0];
  expect(countInput(row()).element.value).toBe("6");
  await editCount(row(), 5);
  await byText(wrapper.get('[data-testid="dialog"]'), "button", "Hủy bỏ").trigger("click");
  expect(wrapper.find('[data-testid="dialog"]').exists()).toBe(false);
  expect(svc.patchRoomType).not.toHaveBeenCalled();
  expect(countInput(row()).element.value).toBe("5");
  const dismissedText = row().text();
  wrapper.unmount();
  wrapper = await mountView();
  expect(countInput(row()).element.value).toBe("6");
  await editCount(row(), 5);
  await wrapper.get('[data-testid="dialog"] form').trigger("submit");
  await flushPromises();
  expect(svc.patchRoomType).toHaveBeenCalledWith(1, { requestId: "id-1", soLuongPhong: 5 });
  expect(svc.getCapacitySettings).toHaveBeenCalledTimes(3);
  expect(countInput(row()).element.value).toBe("5");
  expect(row().text()).not.toContain("Chưa lưu");
  wrapper.unmount();
  wrapper = await mountView();
  expect(countInput(row()).element.value).toBe("5");
  expect(dismissedText).toContain("Chưa lưu. Đang áp dụng: 6 phòng.");
});

it("drops another room's draft and hint together after reloading", async () => {
  const wrapper = await mountView();
  const normal = rows(wrapper)[0];
  await editCount(normal, 4);
  await byText(wrapper.get('[data-testid="dialog"]'), "button", "Hủy bỏ").trigger("click");
  expect(svc.patchRoomType).not.toHaveBeenCalled();
  expect(normal.get('[role="status"]').text()).toContain("Đang áp dụng: 5 phòng");
  svc.patchRoomType.mockResolvedValueOnce({ success: true });
  await editCount(rows(wrapper)[1], 3);
  expect(countInput(rows(wrapper)[0]).element.value).toBe("5");
  expect(rows(wrapper)[0].text()).not.toContain("Chưa lưu");
});

it("distinguishes invalid drafts, uncertain writes and failed readback", async () => {
  const wrapper = await mountView();
  const row = rows(wrapper)[0];
  await row.get('input[name="tenPhong"]').setValue("Phòng khác");
  expect(row.get('[role="status"]').text()).toBe("Chưa lưu.");
  await editCount(row, -1);
  expect(svc.patchRoomType).not.toHaveBeenCalled();
  expect(row.text()).toContain("Đang áp dụng: 5 phòng");
  svc.patchRoomType.mockRejectedValueOnce(new Error("Timeout")).mockResolvedValueOnce({ success: true });
  await editCount(row, 7);
  expect(row.text()).not.toContain("Đang áp dụng");
  svc.getCapacitySettings.mockRejectedValueOnce(new Error("Không đọc được phòng"));
  await byText(row, "button", "Thử lại").trigger("click");
  await flushPromises();
  expect(svc.patchRoomType.mock.calls.map(([, body]) => body.requestId)).toEqual(["id-1", "id-1"]);
  expect(wrapper.text()).toContain("Không đọc được phòng");
  expect(wrapper.text()).not.toContain("Đang áp dụng");
  expect(wrapper.text()).not.toContain("Chưa lưu");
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
