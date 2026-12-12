// @vitest-environment jsdom
import { flushPromises, mount } from "@vue/test-utils";
import { beforeEach, expect, it, vi } from "vitest";
import AdminCustomerRiskView from "../../src/views/admin/AdminCustomerRiskView.vue";
import { canAccess } from "../../src/utils/permissions";

const api = vi.hoisted(() => ({ list: vi.fn(), updateFlag: vi.fn() }));
vi.mock("../../src/services/api/customerRiskService", () => ({ customerRiskService: api }));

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
});

async function openView() {
  const wrapper = mount(AdminCustomerRiskView, {
    global: {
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
  await wrapper.get("select").setValue("NONE");
  await wrapper.get("textarea").setValue("   ");
  expect(wrapper.get('button[type="submit"]').attributes("disabled")).toBeDefined();
  await wrapper.get("form").trigger("submit");
  expect(api.updateFlag).not.toHaveBeenCalled();

  await wrapper.get("textarea").setValue(" Đã trao đổi với khách ");
  await wrapper.get("form").trigger("submit");
  await flushPromises();
  expect(api.updateFlag).toHaveBeenCalledWith({
    maKhachHang: 5, muc: "NONE", lyDo: "Đã trao đổi với khách", requestId: expect.any(String),
  });
  expect(api.list).toHaveBeenCalledTimes(2);
  expect(wrapper.find("form").exists()).toBe(false);
});

it("reuses the same request id when retrying an uncertain blocking command", async () => {
  api.updateFlag.mockRejectedValueOnce({ errorCode: "TEMPORARY_FAILURE", message: "Mất kết nối" });
  const wrapper = await openView();
  await wrapper.get('button[data-testid="risk-edit-5"]').trigger("click");
  await wrapper.get("select").setValue("BLOCKED");
  await wrapper.get("textarea").setValue("Đã liên hệ và xác minh");
  await wrapper.get("form").trigger("submit");
  await flushPromises();

  expect(wrapper.get('[role="alert"]').text()).toContain("Mất kết nối");
  expect(wrapper.get("textarea").attributes("disabled")).toBeDefined();
  await wrapper.get("form").trigger("submit");
  await flushPromises();
  expect(api.updateFlag).toHaveBeenCalledTimes(2);
  expect(api.updateFlag.mock.calls[1][0]).toEqual(api.updateFlag.mock.calls[0][0]);
});

it("limits the risk page to administrators with the actual grant", () => {
  const admin = { maNhanVien: 1, vaiTro: "ADMIN", dangHoatDong: true };
  expect(canAccess({ ...admin, quyen: [] }, "CUSTOMER_RISK_MANAGE")).toBe(false);
  expect(canAccess({ ...admin, quyen: ["CUSTOMER_RISK_MANAGE"] }, "CUSTOMER_RISK_MANAGE")).toBe(true);
  expect(canAccess({ ...admin, vaiTro: "STAFF", quyen: ["CUSTOMER_RISK_MANAGE"] }, "CUSTOMER_RISK_MANAGE")).toBe(false);
});
