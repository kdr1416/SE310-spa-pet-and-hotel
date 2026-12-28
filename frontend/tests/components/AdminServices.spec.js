// @vitest-environment jsdom
import { flushPromises, mount } from "@vue/test-utils";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import AdminServicesView from "../../src/views/admin/AdminServicesView.vue";
import { ENUM_BADGES } from "../../src/utils/formatters";

const svc = vi.hoisted(() => ({
  getCatalog: vi.fn(),
  createService: vi.fn(),
  patchService: vi.fn(),
  createCombo: vi.fn(),
  patchCombo: vi.fn(),
  putWeightBands: vi.fn(),
}));
vi.mock("../../src/services/api/adminConfigService", () => ({ adminConfigService: svc }));

const prices = (s, m, l, xl) => [
  { maSize: "S", donGia: s },
  { maSize: "M", donGia: m },
  { maSize: "L", donGia: l },
  { maSize: "XL", donGia: xl },
];
const activeService = {
  maDichVu: 5, tenDichVu: "Tắm cơ bản", loaiDichVu: "SPA", thoiLuongPhut: 60, yeuCauTiemChung: false,
  bangGia: prices(100000, 120000, 150000, 200000), moTa: "Tắm", dangHoatDong: true,
};
const inactiveService = {
  maDichVu: 6, tenDichVu: "Cắt tỉa cũ", loaiDichVu: "SPA", thoiLuongPhut: 90, yeuCauTiemChung: false,
  bangGia: prices(80000, 90000, 100000, 110000), moTa: null, dangHoatDong: false,
};
const catalog = () => ({
  success: true,
  data: {
    dichVu: [structuredClone(activeService), structuredClone(inactiveService)],
    combo: [
      {
        maCombo: 9, tenCombo: "Combo legacy", thanhPhan: [structuredClone(activeService), structuredClone(inactiveService)],
        bangGia: prices(150000, 160000, 170000, 180000), moTa: null, dangHoatDong: true,
      },
    ],
    loaiPhong: [],
    khoangSize: [
      { maSize: "S", tuKg: 0, denKg: 5 },
      { maSize: "M", tuKg: 5, denKg: 15 },
      { maSize: "L", tuKg: 15, denKg: 25 },
      { maSize: "XL", tuKg: 25, denKg: null },
    ],
  },
});

const DialogStub = { props: ["visible"], template: '<section v-if="visible" data-testid="dialog"><slot /></section>' };

async function mountView() {
  const wrapper = mount(AdminServicesView, { global: { stubs: { Dialog: DialogStub } }, attachTo: document.body });
  await flushPromises();
  return wrapper;
}

const rows = (wrapper) => wrapper.findAll('[data-testid="service-row"]');
const byText = (wrapper, selector, text) => wrapper.findAll(selector).find((el) => el.text().trim() === text);
const field = (wrapper, label) => {
  const lbl = wrapper.findAll("label").find((l) => l.text().replace("*", "").trim().startsWith(label));
  if (!lbl) throw new Error(`label ${label} not found`);
  const id = lbl.attributes("for");
  return id ? wrapper.get(`[id="${id}"]`) : lbl.get("input, select, textarea");
};

async function fillPrices(wrapper, values) {
  for (const [size, value] of Object.entries(values)) await field(wrapper, `Giá size ${size} (VND)`).setValue(value);
}

beforeEach(() => {
  Object.values(svc).forEach((fn) => fn.mockReset());
  svc.getCatalog.mockImplementation(() => Promise.resolve(catalog()));
  vi.spyOn(crypto, "randomUUID").mockReturnValueOnce("id-1").mockReturnValueOnce("id-2").mockReturnValue("id-n");
});

afterEach(() => {
  vi.restoreAllMocks();
  document.body.innerHTML = "";
});

describe("AdminServicesView — Dịch vụ", () => {
  it("lists active and inactive services with status badges", async () => {
    const wrapper = await mountView();
    expect(svc.getCatalog).toHaveBeenCalledTimes(1);
    expect(rows(wrapper)).toHaveLength(2);
    expect(rows(wrapper)[1].text()).toContain("Đã tắt");
    expect(rows(wrapper)[0].text()).toContain("Đang hoạt động");
    expect(wrapper.get('[role="tablist"]').text()).toContain("Khoảng cân nặng");
  });

  it("shows a typed service category as entered and a known one by its label", async () => {
    const data = catalog();
    data.data.dichVu[0].loaiDichVu = "Spa kiểm thử";
    data.data.dichVu[1].loaiDichVu = "SPA";
    svc.getCatalog.mockResolvedValue(data);
    const wrapper = await mountView();
    expect(rows(wrapper)[0].text()).toContain("Spa kiểm thử");
    expect(rows(wrapper)[1].text()).toContain(ENUM_BADGES.ServiceType.SPA.label);
    expect(wrapper.text()).not.toContain("Không xác định");
  });

  it("filter shows only inactive", async () => {
    const wrapper = await mountView();
    await wrapper.get('select[aria-label="Lọc trạng thái"]').setValue("inactive");
    expect(rows(wrapper)).toHaveLength(1);
    expect(rows(wrapper)[0].text()).toContain("Cắt tỉa cũ");
  });

  it("create requires all four size prices", async () => {
    const wrapper = await mountView();
    await byText(wrapper, "button", "+ Thêm dịch vụ").trigger("click");
    await field(wrapper, "Tên dịch vụ").setValue("Tắm");
    await field(wrapper, "Loại dịch vụ").setValue("SPA");
    await field(wrapper, "Thời lượng (phút)").setValue("60");
    await fillPrices(wrapper, { S: "100000", M: "120000", L: "150000" });
    await wrapper.get('form[aria-label="Form dịch vụ"]').trigger("submit");
    await flushPromises();
    expect(svc.createService).not.toHaveBeenCalled();
    expect(field(wrapper, "Giá size XL (VND)").attributes("aria-invalid")).toBe("true");
  });

  it("create sends contract body", async () => {
    svc.createService.mockResolvedValue({ success: true, data: {}, message: "Tạo dịch vụ thành công." });
    const wrapper = await mountView();
    await byText(wrapper, "button", "+ Thêm dịch vụ").trigger("click");
    await field(wrapper, "Tên dịch vụ").setValue("Tắm");
    await field(wrapper, "Loại dịch vụ").setValue("SPA");
    await field(wrapper, "Thời lượng (phút)").setValue("60");
    await fillPrices(wrapper, { S: "100000", M: "120000", L: "150000", XL: "200000" });
    await wrapper.get('form[aria-label="Form dịch vụ"]').trigger("submit");
    await flushPromises();
    expect(svc.createService).toHaveBeenCalledWith({
      requestId: "id-1", tenDichVu: "Tắm", loaiDichVu: "SPA", thoiLuongPhut: 60,
      yeuCauTiemChung: false, dangHoatDong: true,
      bangGia: prices(100000, 120000, 150000, 200000),
    });
    expect(svc.getCatalog).toHaveBeenCalledTimes(2);
    expect(wrapper.get('[role="status"]').text()).toBe("Tạo dịch vụ thành công.");
  });

  it("edit sends only changed fields and no loaiDichVu", async () => {
    svc.patchService.mockResolvedValue({ success: true, data: {}, message: "Cập nhật dịch vụ thành công." });
    const wrapper = await mountView();
    await byText(rows(wrapper)[0], "button", "Sửa").trigger("click");
    expect(wrapper.findAll("label").some((l) => l.text().startsWith("Loại dịch vụ"))).toBe(false);
    await field(wrapper, "Tên dịch vụ").setValue("Mới");
    await wrapper.get('form[aria-label="Form dịch vụ"]').trigger("submit");
    await flushPromises();
    expect(svc.patchService).toHaveBeenCalledWith(5, { requestId: "id-1", tenDichVu: "Mới" });
  });

  it("reactivate inactive service", async () => {
    svc.patchService.mockResolvedValue({ success: true, data: {}, message: "ok" });
    const wrapper = await mountView();
    await byText(rows(wrapper)[1], "button", "Bật lại").trigger("click");
    await flushPromises();
    expect(svc.patchService).toHaveBeenCalledWith(6, { requestId: "id-1", dangHoatDong: true });
  });

  it("deactivate asks for confirmation", async () => {
    svc.patchService.mockResolvedValue({ success: true, data: {}, message: "ok" });
    const wrapper = await mountView();
    await byText(rows(wrapper)[0], "button", "Tắt").trigger("click");
    expect(wrapper.find('[data-testid="dialog"]').exists()).toBe(true);
    expect(svc.patchService).not.toHaveBeenCalled();
    await wrapper.get('[data-testid="dialog"] form').trigger("submit");
    await flushPromises();
    expect(svc.patchService).toHaveBeenCalledWith(5, { requestId: "id-1", dangHoatDong: false });
  });

  it("409 shows backend message", async () => {
    svc.patchService.mockRejectedValue({ errorCode: "INVALID_TRANSITION", message: "Dịch vụ đang thuộc combo đang bán." });
    const wrapper = await mountView();
    await byText(rows(wrapper)[0], "button", "Tắt").trigger("click");
    await wrapper.get('[data-testid="dialog"] form').trigger("submit");
    await flushPromises();
    expect(wrapper.findAll('[role="alert"]').map((a) => a.text())).toContain("Dịch vụ đang thuộc combo đang bán.");
  });

  it("retry after 503 reuses requestId and locks the form", async () => {
    svc.patchService
      .mockRejectedValueOnce({ errorCode: "TEMPORARY_FAILURE", message: "Hệ thống đang bận, vui lòng thử lại." })
      .mockResolvedValueOnce({ success: true, data: {}, message: "ok" });
    const wrapper = await mountView();
    await byText(rows(wrapper)[0], "button", "Sửa").trigger("click");
    await field(wrapper, "Tên dịch vụ").setValue("Mới");
    await wrapper.get('form[aria-label="Form dịch vụ"]').trigger("submit");
    await flushPromises();
    expect(field(wrapper, "Tên dịch vụ").attributes("disabled")).toBeDefined();
    await byText(wrapper, "button", "Thử lại").trigger("click");
    await flushPromises();
    expect(svc.patchService).toHaveBeenCalledTimes(2);
    expect(svc.patchService.mock.calls.map((c) => c[1].requestId)).toEqual(["id-1", "id-1"]);
  });

  it("editing after 400 issues new requestId", async () => {
    svc.createService
      .mockRejectedValueOnce({ errorCode: "VALIDATION_FAILED", message: "Dữ liệu không hợp lệ.", errors: [{ field: "tenDichVu", message: "Trùng tên." }] })
      .mockResolvedValueOnce({ success: true, data: {}, message: "ok" });
    const wrapper = await mountView();
    await byText(wrapper, "button", "+ Thêm dịch vụ").trigger("click");
    await field(wrapper, "Tên dịch vụ").setValue("Tắm");
    await field(wrapper, "Loại dịch vụ").setValue("SPA");
    await field(wrapper, "Thời lượng (phút)").setValue("60");
    await fillPrices(wrapper, { S: "1", M: "2", L: "3", XL: "4" });
    await wrapper.get('form[aria-label="Form dịch vụ"]').trigger("submit");
    await flushPromises();
    const name = field(wrapper, "Tên dịch vụ");
    expect(name.attributes("aria-invalid")).toBe("true");
    expect(wrapper.get(`[id="${name.attributes("aria-describedby")}"]`).text()).toBe("Trùng tên.");
    await name.setValue("Tắm 2");
    await wrapper.get('form[aria-label="Form dịch vụ"]').trigger("submit");
    await flushPromises();
    expect(svc.createService.mock.calls.map((c) => c[0].requestId)).toEqual(["id-1", "id-2"]);
  });
});

const comboRows = (wrapper) => wrapper.findAll('[data-testid="combo-row"]');
async function openTab(wrapper, label) {
  await byText(wrapper, '[role="tab"]', label).trigger("click");
}

describe("AdminServicesView — Combo", () => {
  it("combo picker lists only active services", async () => {
    const wrapper = await mountView();
    await openTab(wrapper, "Combo");
    await byText(wrapper, "button", "+ Thêm combo").trigger("click");
    const boxes = wrapper.findAll('[data-testid="combo-services"] input[type="checkbox"]');
    expect(boxes).toHaveLength(1);
    expect(wrapper.get('[data-testid="combo-services"]').text()).toContain("Tắm cơ bản");
    expect(wrapper.get('[data-testid="combo-services"]').text()).not.toContain("Cắt tỉa cũ");
  });

  it("create combo sends maDichVu and 4 prices", async () => {
    svc.createCombo.mockResolvedValue({ success: true, data: {}, message: "Tạo combo thành công." });
    const wrapper = await mountView();
    await openTab(wrapper, "Combo");
    await byText(wrapper, "button", "+ Thêm combo").trigger("click");
    await field(wrapper, "Tên combo").setValue("Combo A");
    await wrapper.get('[data-testid="combo-services"] input[type="checkbox"]').setValue(true);
    await fillPrices(wrapper, { S: "150000", M: "160000", L: "170000", XL: "180000" });
    await wrapper.get('form[aria-label="Form combo"]').trigger("submit");
    await flushPromises();
    expect(svc.createCombo).toHaveBeenCalledWith({
      requestId: "id-1", tenCombo: "Combo A", maDichVu: [5],
      bangGia: prices(150000, 160000, 170000, 180000), dangHoatDong: true,
    });
    expect(svc.getCatalog).toHaveBeenCalledTimes(2);
  });

  it("legacy combo with inactive component must remove it before saving", async () => {
    svc.patchCombo.mockResolvedValue({ success: true, data: {}, message: "ok" });
    const wrapper = await mountView();
    await openTab(wrapper, "Combo");
    expect(comboRows(wrapper)[0].text()).toContain("Có dịch vụ đã tắt");
    await byText(comboRows(wrapper)[0], "button", "Sửa").trigger("click");
    const form = wrapper.get('form[aria-label="Form combo"]');
    expect(form.text()).toContain("Cắt tỉa cũ");
    expect(byText(form, "button", "Lưu").attributes("disabled")).toBeDefined();
    await byText(form, "button", "Gỡ").trigger("click");
    expect(byText(form, "button", "Lưu").attributes("disabled")).toBeUndefined();
    await form.trigger("submit");
    await flushPromises();
    expect(svc.patchCombo).toHaveBeenCalledWith(9, { requestId: "id-1", maDichVu: [5] });
  });

  it("deactivate combo asks for confirmation", async () => {
    svc.patchCombo.mockResolvedValue({ success: true, data: {}, message: "ok" });
    const wrapper = await mountView();
    await openTab(wrapper, "Combo");
    await byText(comboRows(wrapper)[0], "button", "Tắt").trigger("click");
    expect(svc.patchCombo).not.toHaveBeenCalled();
    await wrapper.get('[data-testid="dialog"] form').trigger("submit");
    await flushPromises();
    expect(svc.patchCombo).toHaveBeenCalledWith(9, { requestId: "id-1", dangHoatDong: false });
  });
});

describe("AdminServicesView — Khoảng cân nặng", () => {
  it("weight bands submit replaces all four", async () => {
    svc.putWeightBands.mockResolvedValue({ success: true, data: [], message: "ok" });
    const wrapper = await mountView();
    await openTab(wrapper, "Khoảng cân nặng");
    expect(field(wrapper, "Đến kg size XL").attributes("disabled")).toBeDefined();
    await field(wrapper, "Đến kg size M").setValue("10");
    await field(wrapper, "Từ kg size L").setValue("10");
    await field(wrapper, "Đến kg size L").setValue("20");
    await field(wrapper, "Từ kg size XL").setValue("20");
    await wrapper.get('form[aria-label="Form khoảng cân nặng"]').trigger("submit");
    await flushPromises();
    expect(svc.putWeightBands).toHaveBeenCalledWith({
      requestId: "id-1",
      khoangSize: [
        { maSize: "S", tuKg: 0, denKg: 5 },
        { maSize: "M", tuKg: 5, denKg: 10 },
        { maSize: "L", tuKg: 10, denKg: 20 },
        { maSize: "XL", tuKg: 20, denKg: null },
      ],
    });
  });

  it("weight bands note about old bookings", async () => {
    const wrapper = await mountView();
    await openTab(wrapper, "Khoảng cân nặng");
    expect(wrapper.text()).toContain("Không thay đổi giá của booking đã đặt");
  });
});

describe("AdminServicesView — lỗi trạng thái", () => {
  it("409 closes the dialog and shows the message in ActionFeedback", async () => {
    svc.patchService.mockRejectedValue({ errorCode: "INVALID_TRANSITION", message: "Dịch vụ đang thuộc combo đang bán." });
    const wrapper = await mountView();
    await byText(rows(wrapper)[0], "button", "Tắt").trigger("click");
    await wrapper.get('[data-testid="dialog"] form').trigger("submit");
    await flushPromises();
    expect(wrapper.find('[data-testid="dialog"]').exists()).toBe(false);
    expect(wrapper.get('[role="alert"]').text()).toBe("Dịch vụ đang thuộc combo đang bán.");
  });
});

describe("AdminServicesView — tách command theo tab", () => {
  it("uncertain service save does not lock or hijack the weight-bands form", async () => {
    svc.patchService.mockRejectedValueOnce({ errorCode: "TEMPORARY_FAILURE", message: "Hệ thống đang bận, vui lòng thử lại." });
    svc.putWeightBands.mockResolvedValue({ success: true, data: [], message: "ok" });
    const wrapper = await mountView();
    await byText(rows(wrapper)[0], "button", "Sửa").trigger("click");
    await field(wrapper, "Tên dịch vụ").setValue("Mới");
    await wrapper.get('form[aria-label="Form dịch vụ"]').trigger("submit");
    await flushPromises();

    await openTab(wrapper, "Khoảng cân nặng");
    const bands = wrapper.get('form[aria-label="Form khoảng cân nặng"]');
    expect(byText(bands, "button", "Thử lại")).toBeUndefined();
    expect(field(wrapper, "Từ kg size M").attributes("disabled")).toBeUndefined();
    await bands.trigger("submit");
    await flushPromises();
    expect(svc.putWeightBands).toHaveBeenCalledTimes(1);
    expect(svc.patchService).toHaveBeenCalledTimes(1);

    await openTab(wrapper, "Dịch vụ");
    expect(wrapper.find('form[aria-label="Form dịch vụ"]').exists()).toBe(true);
    expect(byText(wrapper, "button", "Thử lại")).toBeDefined();
  });
});

describe("AdminServicesView — lỗi field không hiển thị trong form", () => {
  it("moTa textarea is capped at 2000 characters", async () => {
    const wrapper = await mountView();
    await byText(wrapper, "button", "+ Thêm dịch vụ").trigger("click");
    expect(field(wrapper, "Mô tả").attributes("maxlength")).toBe("2000");
    await openTab(wrapper, "Combo");
    await byText(wrapper, "button", "+ Thêm combo").trigger("click");
    expect(field(wrapper, "Mô tả").attributes("maxlength")).toBe("2000");
  });

  it("server error on moTa is shown next to the field", async () => {
    svc.patchService.mockRejectedValueOnce({ errorCode: "VALIDATION_FAILED", message: "Dữ liệu không hợp lệ.", errors: [{ field: "moTa", message: "Mô tả tối đa 2000 ký tự." }] });
    const wrapper = await mountView();
    await byText(rows(wrapper)[0], "button", "Sửa").trigger("click");
    await field(wrapper, "Mô tả").setValue("Khác");
    await wrapper.get('form[aria-label="Form dịch vụ"]').trigger("submit");
    await flushPromises();
    const moTa = field(wrapper, "Mô tả");
    expect(moTa.attributes("aria-invalid")).toBe("true");
    expect(wrapper.get(`[id="${moTa.attributes("aria-describedby")}"]`).text()).toBe("Mô tả tối đa 2000 ký tự.");
  });

  it("server error on a field the form does not render falls back to general feedback", async () => {
    svc.patchService.mockRejectedValueOnce({ errorCode: "VALIDATION_FAILED", message: "Dữ liệu không hợp lệ.", errors: [{ field: "loaiDichVu", message: "Không được đổi loại dịch vụ." }] });
    const wrapper = await mountView();
    await byText(rows(wrapper)[0], "button", "Sửa").trigger("click");
    await field(wrapper, "Tên dịch vụ").setValue("Mới");
    await wrapper.get('form[aria-label="Form dịch vụ"]').trigger("submit");
    await flushPromises();
    expect(wrapper.findAll('[role="alert"]').map((a) => a.text())).toContain("Không được đổi loại dịch vụ.");
  });
});

describe("AdminServicesView — toggle chưa rõ kết quả", () => {
  it("pending row shows Thử lại and the message names it", async () => {
    svc.patchService
      .mockRejectedValueOnce({ errorCode: "TEMPORARY_FAILURE", message: "Hệ thống đang bận." })
      .mockResolvedValueOnce({ success: true, data: {}, message: "ok" });
    const wrapper = await mountView();
    await byText(rows(wrapper)[1], "button", "Bật lại").trigger("click");
    await flushPromises();
    expect(byText(rows(wrapper)[1], "button", "Thử lại")).toBeDefined();
    expect(byText(rows(wrapper)[0], "button", "Tắt").attributes("disabled")).toBeDefined();
    expect(wrapper.get('[role="alert"]').text()).toContain("Cắt tỉa cũ");
    await byText(rows(wrapper)[1], "button", "Thử lại").trigger("click");
    await flushPromises();
    expect(svc.patchService.mock.calls.map((c) => c[1].requestId)).toEqual(["id-1", "id-1"]);
  });
});

describe("W1-D — ServiceType Vietnamese labels (AC6.2)", () => {
  it("service table shows Vietnamese ServiceType label not raw code", async () => {
    const wrapper = await mountView();
    // activeService.loaiDichVu = "SPA" → should show "Spa tổng hợp", not "SPA"
    expect(rows(wrapper)[0].text()).toContain("Spa tổng hợp");
    expect(rows(wrapper)[0].text()).not.toContain(" SPA ");
  });

});
