// @vitest-environment jsdom
import { flushPromises, mount } from "@vue/test-utils";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import AdminStaffKpiView from "../../src/views/admin/AdminStaffKpiView.vue";
import { canAccess } from "../../src/utils/permissions";

const getStaffKpi = vi.hoisted(() => vi.fn());
vi.mock("../../src/services/api/staffService", () => ({ staffService: { getStaffKpi } }));

beforeEach(() => {
  vi.useFakeTimers({ toFake: ["Date"] });
  vi.setSystemTime(new Date("2026-12-11T18:00:00Z"));
  getStaffKpi.mockReset();
});

afterEach(() => vi.useRealTimers());

it("loads seven Vietnamese calendar dates and renders KPI nulls separately from zeros", async () => {
  getStaffKpi.mockResolvedValue({ success: true, data: { items: [{
    maNhanVien: 1, tenNhanVien: "Spa A", soCaApproved: 0, soPetHoanTat: 1,
    phutDichVu: 0, petTrenCa: null, tyLeDungHan: null,
  }] } });
  const wrapper = mount(AdminStaffKpiView);
  await flushPromises();

  expect(getStaffKpi).toHaveBeenCalledWith({ tuNgay: "2026-12-06", denNgay: "2026-12-12" });
  expect(wrapper.get("tbody th").text()).toBe("Spa A");
  expect(wrapper.findAll("tbody td").map(cell => cell.text())).toEqual(["0", "1", "0", "—", "—"]);
});

it("displays a range error and lets the admin correct and resubmit the dates", async () => {
  getStaffKpi.mockRejectedValueOnce({ errors: [{ field: "denNgay", message: "Tối đa 92 ngày." }] });
  getStaffKpi.mockResolvedValueOnce({ success: true, data: { items: [] } });
  const wrapper = mount(AdminStaffKpiView);
  await flushPromises();
  expect(wrapper.get('[role="alert"]').text()).toBe("Tối đa 92 ngày.");

  const [from, to] = wrapper.findAll('input[type="date"]');
  await from.setValue("2026-12-01");
  await to.setValue("2026-12-08");
  await wrapper.get("form").trigger("submit");
  await flushPromises();

  expect(getStaffKpi).toHaveBeenLastCalledWith({ tuNgay: "2026-12-01", denNgay: "2026-12-08" });
  expect(wrapper.get('[role="status"]').text()).toBe("Chưa có nhân viên đang hoạt động.");
});

it("requires the actual REPORT_READ grant to expose the KPI view", () => {
  const admin = { maNhanVien: 1, vaiTro: "ADMIN", dangHoatDong: true };
  expect(canAccess({ ...admin, quyen: [] }, "REPORT_VIEW")).toBe(false);
  expect(canAccess({ ...admin, quyen: ["REPORT_READ"] }, "REPORT_VIEW")).toBe(true);
});
