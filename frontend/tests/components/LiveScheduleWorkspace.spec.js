// @vitest-environment jsdom
import { mount, flushPromises } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { beforeEach, describe, expect, it, vi } from "vitest";

const scheduleApi = vi.hoisted(() => ({
  getWorkSchedule: vi.fn(),
  listShiftWindows: vi.fn(),
  createShiftWindow: vi.fn(),
  registerShift: vi.fn(),
  cancelShiftRegistration: vi.fn(),
  decideShiftRegistration: vi.fn(),
  transferShiftRegistration: vi.fn(),
}));
const catalogApi = vi.hoisted(() => ({
  getBookingOptions: vi.fn(),
}));
vi.mock("@/services/api/scheduleService", () => ({ scheduleService: scheduleApi }));
vi.mock("@/services/api/catalogService", () => ({ catalogService: catalogApi }));

import { useAuthStore } from "@/stores/auth";
import LiveScheduleWorkspace from "@/components/schedule/LiveScheduleWorkspace.vue";

describe("LiveScheduleWorkspace v4 Master-Detail Board", () => {
  let pinia;
  beforeEach(() => {
    vi.resetAllMocks();
    pinia = createPinia();
    setActivePinia(pinia);
    scheduleApi.listShiftWindows.mockResolvedValue({
      success: true,
      data: [
        { maDot: 2, tuNgay: "2035-01-08", denNgay: "2035-01-14", moAt: "2020-01-01T00:00:00Z", dongAt: "2040-01-01T00:00:00Z" },
        { maDot: 1, tuNgay: "2035-01-01", denNgay: "2035-01-07", moAt: "2020-01-01T00:00:00Z", dongAt: "2020-01-02T00:00:00Z" },
      ],
    });
    scheduleApi.getWorkSchedule.mockResolvedValue({ success: true, data: [] });
    catalogApi.getBookingOptions.mockResolvedValue({
      success: true,
      data: {
        ca: [
          { maCa: 1, tenCa: "Ca Sáng", gioBatDau: "08:00:00", gioKetThuc: "12:00:00" },
          { maCa: 2, tenCa: "Ca Chiều", gioBatDau: "13:00:00", gioKetThuc: "17:00:00" },
        ],
      },
    });
  });

  it("sorts shift windows ascending, hides Admin controls for STAFF, and never sends maNhanVien on E27", async () => {
    useAuthStore().user = { maNhanVien: 2, vaiTro: "STAFF", dangHoatDong: true, quyen: ["SCHEDULE_REGISTER"] };
    scheduleApi.getWorkSchedule.mockResolvedValue({
      success: true,
      data: [{ maDangKy: 10, maNhanVien: 2, tenNhanVien: "Staff1", ngay: "2035-01-08", maCa: 1, trangThai: "PENDING" }],
    });
    scheduleApi.cancelShiftRegistration.mockResolvedValue({ success: true, data: { maDangKy: 10 } });

    const wrapper = mount(LiveScheduleWorkspace, { props: { admin: false }, global: { plugins: [pinia] } });
    await flushPromises();

    // Window tabs sorted ascending: maDot 1 (2035-01-01) before maDot 2 (2035-01-08)
    const tabs = wrapper.findAll('[data-testid^="window-tab-"]');
    expect(tabs.map((t) => t.attributes("data-testid"))).toEqual(["window-tab-1", "window-tab-2"]);

    expect(wrapper.find('[data-testid="toggle-window-form"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="filter-employee"]').exists()).toBe(false);
    expect(scheduleApi.getWorkSchedule.mock.calls[0][0]).not.toHaveProperty("maNhanVien");

    // Staff can cancel their own PENDING shift
    await wrapper.get('[data-testid="cell-2035-01-08-1"]').trigger("click");
    await wrapper.get('[data-testid="cancel-shift-10"]').trigger("click");
    await flushPromises();
    expect(scheduleApi.cancelShiftRegistration).toHaveBeenCalledWith(
      expect.objectContaining({ maDangKy: 10, requestId: expect.any(String) }),
    );
    wrapper.unmount();
  });

  it("allows ADMIN to open shift window (E54), approve (E29), and transfer (E55) from Inspector", async () => {
    useAuthStore().user = { maNhanVien: 1, vaiTro: "ADMIN", dangHoatDong: true, quyen: [] };
    scheduleApi.getWorkSchedule.mockResolvedValue({
      success: true,
      data: [
        { maDangKy: 10, maNhanVien: 2, tenNhanVien: "Staff1", ngay: "2035-01-08", maCa: 1, trangThai: "PENDING" },
        { maDangKy: 11, maNhanVien: 2, tenNhanVien: "Staff1", ngay: "2035-01-09", maCa: 1, trangThai: "APPROVED" },
      ],
    });
    scheduleApi.createShiftWindow.mockResolvedValue({
      success: true,
      data: { maDot: 3, tuNgay: "2035-01-15", denNgay: "2035-01-21", moAt: "2020-01-01T00:00:00Z", dongAt: "2040-01-01T00:00:00Z" },
    });
    scheduleApi.decideShiftRegistration.mockResolvedValue({ success: true, data: { maDangKy: 10, trangThai: "APPROVED" } });
    scheduleApi.transferShiftRegistration.mockResolvedValue({ success: true, data: { maDangKy: 11 } });

    const wrapper = mount(LiveScheduleWorkspace, { props: { admin: true }, global: { plugins: [pinia] } });
    await flushPromises();

    // Open window form & submit E54
    await wrapper.get('[data-testid="toggle-window-form"]').trigger("click");
    await wrapper.get('[data-testid="shift-window-form"]').trigger("submit");
    await flushPromises();
    expect(scheduleApi.createShiftWindow).toHaveBeenCalledWith(expect.objectContaining({ requestId: expect.any(String) }));

    // Select open window 2 to inspect cells 2035-01-08 and 2035-01-09
    await wrapper.get('[data-testid="window-tab-2"]').trigger("click");
    await flushPromises();

    await wrapper.get('[data-testid="cell-2035-01-08-1"]').trigger("click");
    await wrapper.get('[data-testid="approve-10"]').trigger("click");
    await flushPromises();
    expect(scheduleApi.decideShiftRegistration).toHaveBeenCalledWith(
      expect.objectContaining({ maDangKy: 10, quyetDinh: "APPROVE", requestId: expect.any(String) }),
    );

    await wrapper.get('[data-testid="cell-2035-01-09-1"]').trigger("click");
    await wrapper.get('[data-testid="open-transfer-11"]').trigger("click");
    await wrapper.get('[data-testid="transfer-reason"]').setValue("Đổi ca");
    await wrapper.get('[data-testid="transfer-shift-form"]').trigger("submit");
    await flushPromises();
    expect(scheduleApi.transferShiftRegistration).toHaveBeenCalledWith(
      expect.objectContaining({ maDangKy: 11, lyDo: "Đổi ca", requestId: expect.any(String) }),
    );
    wrapper.unmount();
  });
});
