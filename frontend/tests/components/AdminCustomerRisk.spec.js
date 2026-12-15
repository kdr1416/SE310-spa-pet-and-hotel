// @vitest-environment jsdom
import { flushPromises, mount } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { beforeEach, expect, it, vi } from "vitest";
import AdminCustomerRiskView from "../../src/views/admin/AdminCustomerRiskView.vue";
import { useAuthStore } from "../../src/stores/auth";
import { canAccess } from "../../src/utils/permissions";

const api = vi.hoisted(() => ({ list: vi.fn(), updateFlag: vi.fn() }));
const bookingApi = vi.hoisted(() => ({ lookupCustomer: vi.fn() }));
vi.mock("../../src/services/api/customerRiskService", () => ({ customerRiskService: api }));
vi.mock("../../src/services/api/bookingService", () => ({ bookingService: bookingApi }));

const flagged = {
  maKhachHang: 5, hoTen: "Khách A", soDienThoai: "090****123", muc: "WARNING",
  lyDo: "Đã vắng mặt hai lần", canhBaoAt: "2026-12-10T01:00:00Z", soNoShow90: 2, soHuyMuon90: 0,
};
const suggested = { ...flagged, maKhachHang: 6, hoTen: "Khách B", muc: "NONE", lyDo: null, canhBaoAt: null };
const page = (items, trang = 1, tongSo = items.length) => ({
  success: true, data: { items, trang, kichThuocTrang: 20, tongSo },
});

beforeEach(() => {
  api.list.mockReset().mockResolvedValue(page([flagged]));
  api.updateFlag.mockReset().mockResolvedValue({ success: true });
  bookingApi.lookupCustomer.mockReset().mockResolvedValue({ success: true, data: [] });
});

async function openView(canLookup = true) {
  const pinia = createPinia();
  setActivePinia(pinia);
  const auth = useAuthStore();
  auth.user = {
    maNhanVien: 1,
    vaiTro: "ADMIN",
    quyen: canLookup ? ["CUSTOMER_RISK_MANAGE", "CUSTOMER_LOOKUP"] : ["CUSTOMER_RISK_MANAGE"],
    dangHoatDong: true,
  };
  const wrapper = mount(AdminCustomerRiskView, {
    global: {
      plugins: [pinia],
      stubs: { Dialog: { props: ["visible"], template: '<section v-if="visible"><slot /></section>' } },
    },
  });
  await flushPromises();
  return wrapper;
}

it("lists flagged and suggested customers with separate queries and paging", async () => {
  api.list.mockResolvedValueOnce(page([flagged], 1, 21))
    .mockResolvedValueOnce(page([{ ...flagged, soDienThoai: "0901234567" }], 2, 21))
    .mockResolvedValueOnce(page([suggested]));
  const wrapper = await openView();

  expect(wrapper.get("tbody").text()).toContain("090****123");
  expect(wrapper.get("tbody").text()).toContain("Đã vắng mặt hai lần");
  await wrapper.get('button[aria-label="Trang sau"]').trigger("click");
  await flushPromises();
  expect(api.list).toHaveBeenLastCalledWith({ loai: "FLAGGED", page: 2, size: 20 });
  expect(wrapper.get("tbody").text()).not.toContain("0901234567");

  await wrapper.get('button[data-testid="risk-suggested"]').trigger("click");
  await flushPromises();
  expect(api.list).toHaveBeenLastCalledWith({ loai: "SUGGESTED", page: 1, size: 20 });
  expect(wrapper.get("tbody").text()).toContain("Khách B");
});

it("requires a reason for removing a flag and refreshes the list after success", async () => {
  api.list.mockResolvedValueOnce(page([flagged])).mockResolvedValueOnce(page([]));
  const wrapper = await openView();
  await wrapper.get('button[data-testid="risk-edit-5"]').trigger("click");
  const modalForm = () => wrapper.get('[data-testid="risk-flag-form"]');
  await modalForm().get("select").setValue("NONE");
  await modalForm().get("textarea").setValue("   ");
  expect(modalForm().get('button[type="submit"]').attributes("disabled")).toBeDefined();
  await modalForm().trigger("submit");
  expect(api.updateFlag).not.toHaveBeenCalled();

  await modalForm().get("textarea").setValue(" Đã trao đổi với khách ");
  await modalForm().trigger("submit");
  await flushPromises();
  expect(api.updateFlag).toHaveBeenCalledWith({
    maKhachHang: 5, muc: "NONE", lyDo: "Đã trao đổi với khách", requestId: expect.any(String),
  });
  expect(api.list).toHaveBeenCalledTimes(2);
  expect(wrapper.find('[data-testid="risk-flag-form"]').exists()).toBe(false);
});

it("reuses the same request id when retrying an uncertain blocking command", async () => {
  api.updateFlag.mockRejectedValueOnce({ errorCode: "TEMPORARY_FAILURE", message: "Mất kết nối" });
  const wrapper = await openView();
  await wrapper.get('button[data-testid="risk-edit-5"]').trigger("click");
  const modalForm = () => wrapper.get('[data-testid="risk-flag-form"]');
  await modalForm().get("select").setValue("BLOCKED");
  await modalForm().get("textarea").setValue("Đã liên hệ và xác minh");
  await modalForm().trigger("submit");
  await flushPromises();

  expect(modalForm().get('[role="alert"]').text()).toContain("Mất kết nối");
  expect(modalForm().get("textarea").attributes("disabled")).toBeDefined();
  await modalForm().trigger("submit");
  await flushPromises();
  expect(api.updateFlag).toHaveBeenCalledTimes(2);
  expect(api.updateFlag.mock.calls[1][0]).toEqual(api.updateFlag.mock.calls[0][0]);
});

it("normalizes phone search, merges duplicate profiles to items[0], maps CustomerDto to modal, and reloads both E67 and E06", async () => {
  bookingApi.lookupCustomer
    .mockResolvedValueOnce({
      success: true,
      data: [
        { maKhachHang: 10, hoTen: "Nguyễn Văn A", soDienThoai: "0901234567", canhBao: null },
        { maKhachHang: 12, hoTen: "Nguyễn Văn A (2)", soDienThoai: "0901234567", canhBao: null },
      ],
    })
    .mockResolvedValueOnce({
      success: true,
      data: [
        { maKhachHang: 10, hoTen: "Nguyễn Văn A", soDienThoai: "0901234567", canhBao: { muc: "WARNING", lyDo: "Chủ động gắn cờ" } },
      ],
    });
  const wrapper = await openView();

  // Invalid phone shows format error without calling API
  await wrapper.get('[data-testid="risk-search-phone"]').setValue("09012");
  await wrapper.get('[data-testid="risk-phone-search-form"]').trigger("submit");
  await flushPromises();
  expect(bookingApi.lookupCustomer).not.toHaveBeenCalled();
  expect(wrapper.get('[data-testid="risk-search-format-error"]').text()).toContain("10 chữ số");

  // Valid formatted phone normalizes +84 901-234.567 -> 0901234567
  await wrapper.get('[data-testid="risk-search-phone"]').setValue("+84 901-234.567");
  await wrapper.get('[data-testid="risk-phone-search-form"]').trigger("submit");
  await flushPromises();

  expect(bookingApi.lookupCustomer).toHaveBeenCalledWith({ soDienThoai: "0901234567" });
  const card = wrapper.get('[data-testid="risk-search-result-card"]');
  expect(card.text()).toContain("0901234567");
  expect(card.text()).toContain("Có 2 hồ sơ cùng SĐT");

  // Open modal -> target.muc is NONE so "Gỡ cảnh báo" option is absent
  await wrapper.get('[data-testid="risk-search-edit"]').trigger("click");
  const modalForm = wrapper.get('[data-testid="risk-flag-form"]');
  expect(modalForm.find('option[value="NONE"]').exists()).toBe(false);

  await modalForm.get("select").setValue("WARNING");
  await modalForm.get("textarea").setValue("Chủ động gắn cờ");
  await modalForm.trigger("submit");
  await flushPromises();

  expect(api.updateFlag).toHaveBeenCalledWith({
    maKhachHang: 10, muc: "WARNING", lyDo: "Chủ động gắn cờ", requestId: expect.any(String),
  });
  expect(api.list).toHaveBeenCalledTimes(2);
  expect(bookingApi.lookupCustomer).toHaveBeenCalledTimes(2);
});

it("limits the risk page to administrators with the actual grant", () => {
  const admin = { maNhanVien: 1, vaiTro: "ADMIN", dangHoatDong: true };
  expect(canAccess({ ...admin, quyen: [] }, "CUSTOMER_RISK_MANAGE")).toBe(false);
  expect(canAccess({ ...admin, quyen: ["CUSTOMER_RISK_MANAGE"] }, "CUSTOMER_RISK_MANAGE")).toBe(true);
  expect(canAccess({ ...admin, vaiTro: "STAFF", quyen: ["CUSTOMER_RISK_MANAGE"] }, "CUSTOMER_RISK_MANAGE")).toBe(false);
});
