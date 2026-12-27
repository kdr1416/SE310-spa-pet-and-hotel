// @vitest-environment jsdom
import { mount, flushPromises } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import PrimeVue from "primevue/config";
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

  const dialogStub = { props: ["visible"], template: '<div v-if="visible" role="dialog"><slot /></div>' };

  async function staffBoard(closed = false, registrations = [
    { maDangKy: 10, maNhanVien: 2, ngay: "2035-01-01", maCa: 1, trangThai: "PENDING" },
    { maDangKy: 11, maNhanVien: 2, ngay: "2035-01-01", maCa: 2, trangThai: "APPROVED" },
  ]) {
    useAuthStore().user = { maNhanVien: 2, vaiTro: "STAFF", dangHoatDong: true, quyen: ["SCHEDULE_REGISTER"] };
    scheduleApi.listShiftWindows.mockResolvedValue({ success: true, data: [{
      maDot: 1, tuNgay: "2035-01-01", denNgay: "2035-01-14", moAt: "2020-01-01T00:00:00Z",
      dongAt: closed ? "2020-01-02T00:00:00Z" : "2040-01-01T00:00:00Z",
    }] });
    scheduleApi.getWorkSchedule.mockResolvedValue({ success: true, data: registrations });
    const wrapper = mount(LiveScheduleWorkspace, { global: { plugins: [pinia], stubs: { Dialog: dialogStub } } });
    await flushPromises();
    return wrapper;
  }

  it("D20 D21 shows only self withdrawal for pending shifts even after closing", async () => {
    const wrapper = await staffBoard(true);
    expect(scheduleApi.getWorkSchedule).toHaveBeenCalledWith({ tuNgay: "2035-01-01", denNgay: "2035-01-14" });
    await wrapper.get('[data-testid="cell-2035-01-01-1"]').trigger("click");
    expect(wrapper.find('[data-testid="cancel-shift-10"]').exists()).toBe(true);
    await wrapper.get('[data-testid="cell-2035-01-01-2"]').trigger("click");
    expect(wrapper.find('[data-testid^="cancel-shift-"]').exists()).toBe(false);
    wrapper.unmount();
  });

  it.each([false, true])("AC26 explains a rejected shift and never offers to register it again (closed: %s)", async (closed) => {
    const wrapper = await staffBoard(closed, [{ maDangKy: 12, maNhanVien: 2, ngay: "2035-01-01", maCa: 1, trangThai: "REJECTED" }]);
    const cell = wrapper.get('[data-testid="cell-2035-01-01-1"]');
    expect(cell.text()).toContain("Từ chối ca");
    await cell.trigger("click");
    const inspector = wrapper.get('[data-testid="schedule-inspector"]');
    expect(inspector.text()).toContain("Yêu cầu đã bị từ chối");
    expect(inspector.text()).toContain("không thể đăng ký lại ca này");
    expect(inspector.find('[data-testid="register-selected-cell"]').exists()).toBe(false);
    expect(inspector.find('[data-testid^="cancel-shift-"]').exists()).toBe(false);
    wrapper.unmount();
  });

  it("D22 cancels without sending then confirms once and refreshes", async () => {
    const wrapper = await staffBoard();
    const withdraw = wrapper.get('[data-testid="cancel-shift-10"]');
    await withdraw.trigger("click");
    await wrapper.get('[role="dialog"] button[type="button"]').trigger("click");
    expect(scheduleApi.cancelShiftRegistration).not.toHaveBeenCalled();
    scheduleApi.cancelShiftRegistration.mockResolvedValue({ success: true });
    scheduleApi.getWorkSchedule.mockResolvedValue({ success: true, data: [] });
    await withdraw.trigger("click");
    await wrapper.get('[role="dialog"] form').trigger("submit");
    await flushPromises();
    expect(scheduleApi.cancelShiftRegistration).toHaveBeenCalledTimes(1);
    expect(scheduleApi.getWorkSchedule).toHaveBeenCalledTimes(2);
    expect(wrapper.find('[data-testid="cancel-shift-10"]').exists()).toBe(false);
    wrapper.unmount();
  });

  it("D22 retries an uncertain withdrawal with the same request and reason", async () => {
    const wrapper = await staffBoard();
    scheduleApi.cancelShiftRegistration
      .mockRejectedValueOnce({ errorCode: "TEMPORARY_FAILURE", message: "Mất kết nối" })
      .mockResolvedValueOnce({ success: true });
    await wrapper.get('[data-testid="cancel-shift-10"]').trigger("click");
    const form = wrapper.get('[role="dialog"] form');
    await form.get("textarea").setValue("  Bận  ");
    await form.trigger("submit");
    await flushPromises();
    expect(form.text()).toContain("Thử lại");
    expect(form.get("textarea").element.disabled).toBe(true);
    await form.trigger("submit");
    await flushPromises();
    const calls = scheduleApi.cancelShiftRegistration.mock.calls;
    expect(calls).toHaveLength(2);
    expect(calls[0][0]).toEqual({ maDangKy: 10, lyDo: "Bận", requestId: expect.any(String) });
    expect(calls[1][0]).toEqual(calls[0][0]);
    expect(scheduleApi.getWorkSchedule).toHaveBeenCalledTimes(2);
    wrapper.unmount();
  });

  it("D23 refreshes a 409 without hiding the error or showing success", async () => {
    const wrapper = await staffBoard();
    scheduleApi.cancelShiftRegistration.mockRejectedValue({ status: 409, errorCode: "INVALID_TRANSITION", message: "Ca vừa được duyệt" });
    scheduleApi.getWorkSchedule.mockResolvedValue({ success: true, data: [
      { maDangKy: 10, maNhanVien: 2, ngay: "2035-01-01", maCa: 1, trangThai: "APPROVED" },
    ] });
    await wrapper.get('[data-testid="cancel-shift-10"]').trigger("click");
    await wrapper.get('[role="dialog"] form').trigger("submit");
    await flushPromises();
    expect(wrapper.text()).toContain("Ca vừa được duyệt");
    expect(wrapper.text()).not.toContain("Đã hủy yêu cầu");
    expect(wrapper.find('[data-testid="cancel-shift-10"]').exists()).toBe(false);
    expect(scheduleApi.getWorkSchedule).toHaveBeenCalledTimes(2);
    wrapper.unmount();
  });

  it("sorts shift windows ascending, hides Admin controls for STAFF, and never sends maNhanVien on E27", async () => {
    useAuthStore().user = { maNhanVien: 2, vaiTro: "STAFF", dangHoatDong: true, quyen: ["SCHEDULE_REGISTER"] };
    scheduleApi.getWorkSchedule.mockResolvedValue({
      success: true,
      data: [{ maDangKy: 10, maNhanVien: 2, tenNhanVien: "Staff1", ngay: "2035-01-08", maCa: 1, trangThai: "PENDING" }],
    });
    scheduleApi.cancelShiftRegistration.mockResolvedValue({ success: true, data: { maDangKy: 10 } });

    const wrapper = mount(LiveScheduleWorkspace, { props: { admin: false }, global: { plugins: [pinia], stubs: { Dialog: dialogStub } } });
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
    await wrapper.get('[role="dialog"] form').trigger("submit");
    await flushPromises();
    expect(scheduleApi.cancelShiftRegistration).toHaveBeenCalledWith(
      expect.objectContaining({ maDangKy: 10, requestId: expect.any(String) }),
    );
    wrapper.unmount();
  });

  it("AC2 admin closes the cancel dialog without sending", async () => {
    useAuthStore().user = {
      maNhanVien: 1, vaiTro: "ADMIN", dangHoatDong: true,
      quyen: ["SCHEDULE_REGISTER", "SCHEDULE_APPROVE", "SYSTEM_CONFIG"],
    };
    const reg = {
      maDangKy: 11, maNhanVien: 2, ngay: "2035-01-09", maCa: 1,
      trangThai: "APPROVED", lyDoDieuChuyen: null, tenNhanVien: "An", soPetDuocGan: 0,
    };
    scheduleApi.getWorkSchedule.mockResolvedValue({ success: true, data: [reg] });
    scheduleApi.cancelShiftRegistration.mockResolvedValue({
      success: true, data: { maDangKy: 11, maNhanVien: 2, ngay: reg.ngay, maCa: 1,
        trangThai: "APPROVED", lyDoDieuChuyen: null, tenNhanVien: null },
    });
    const prompt = vi.spyOn(window, "prompt").mockReturnValue(null);
    const wrapper = mount(LiveScheduleWorkspace, {
      props: { admin: true }, global: { plugins: [pinia, PrimeVue], stubs: { transition: false } },
    });
    try {
      await flushPromises();
      await wrapper.get('[data-testid="cell-2035-01-09-1"]').trigger("click");
      const cancel = wrapper.get('[data-testid="cancel-shift-11"]');
      const dialog = () => document.querySelector('[role="dialog"]');
      await cancel.trigger("click");
      expect(scheduleApi.cancelShiftRegistration).not.toHaveBeenCalled();
      const back = dialog().querySelector('form button[type="button"]');
      expect(back.textContent.trim()).toBe("Quay lại");
      back.click();
      await flushPromises();
      expect(dialog()).toBeNull();
      expect(scheduleApi.cancelShiftRegistration).not.toHaveBeenCalled();

      await cancel.trigger("click");
      expect(dialog()).toBeTruthy();
      document.dispatchEvent(new KeyboardEvent("keydown", { key: "Escape", code: "Escape" }));
      await flushPromises();
      expect(dialog()).toBeNull();
      expect(scheduleApi.cancelShiftRegistration).not.toHaveBeenCalled();

      await cancel.trigger("click");
      const confirm = dialog().querySelector('button[type="submit"]');
      expect(confirm.textContent.trim()).toBe("Hủy ca này");
      confirm.click();
      await flushPromises();
      expect(scheduleApi.cancelShiftRegistration).toHaveBeenCalledExactlyOnceWith(
        expect.objectContaining({ maDangKy: 11, lyDo: undefined }),
      );
      expect(prompt).not.toHaveBeenCalled();
    } finally {
      wrapper.unmount();
      prompt.mockRestore();
    }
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
