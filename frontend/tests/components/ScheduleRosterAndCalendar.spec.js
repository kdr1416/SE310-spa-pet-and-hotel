// @vitest-environment jsdom
import { flushPromises, mount } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import PrimeVue from "primevue/config";
import { beforeEach, describe, expect, it, vi } from "vitest";

const scheduleApi = vi.hoisted(() => ({
  getWorkSchedule: vi.fn(),
  listShiftWindows: vi.fn(),
  registerShift: vi.fn(),
  decideShiftRegistration: vi.fn(),
  transferShiftRegistration: vi.fn(),
  cancelShiftRegistration: vi.fn(),
  createShiftWindow: vi.fn(),
}));

const catalogApi = vi.hoisted(() => ({
  getBookingOptions: vi.fn(),
}));

vi.mock("../../src/services/api/scheduleService", () => ({ scheduleService: scheduleApi }));
vi.mock("../../src/services/api/catalogService", () => ({ catalogService: catalogApi }));

import LiveScheduleWorkspace from "../../src/components/schedule/LiveScheduleWorkspace.vue";
import UpcomingShiftsCard from "../../src/components/schedule/UpcomingShiftsCard.vue";
import { useAuthStore } from "../../src/stores/auth";
import { addDays, localDate, weekDays } from "../../src/utils/dates";

const globalMountOptions = (pinia) => ({
  plugins: [pinia, PrimeVue],
  stubs: {
    Dialog: {
      props: ["visible", "header"],
      template: `<div v-if="visible" role="dialog"><h2>{{ header }}</h2><slot /></div>`,
    },
  },
});

describe("S3-U2 UpcomingShiftsCard & Staff Calendar (AC4.1, AC4.3)", () => {
  beforeEach(() => {
    vi.resetAllMocks();
  });

  it("renders up to 3 upcoming APPROVED shifts from today and ignores past or PENDING shifts (AC4.3)", () => {
    const today = "2026-12-15";
    const shifts = [
      { maCa: 1, tenCa: "Ca Sáng", gioBatDau: "08:00:00", gioKetThuc: "12:00:00" },
      { maCa: 2, tenCa: "Ca Chiều", gioBatDau: "13:00:00", gioKetThuc: "17:00:00" },
    ];
    const registrations = [
      { maDangKy: 1, maCa: 1, ngay: "2026-12-14", trangThai: "APPROVED", soPetDuocGan: 3 }, // Đã qua -> bỏ qua
      { maDangKy: 2, maCa: 1, ngay: "2026-12-15", trangThai: "PENDING", soPetDuocGan: 0 },  // PENDING -> bỏ qua
      { maDangKy: 3, maCa: 2, ngay: "2026-12-15", trangThai: "APPROVED", soPetDuocGan: 2 }, // Hợp lệ #1
      { maDangKy: 4, maCa: 1, ngay: "2026-12-16", trangThai: "APPROVED", soPetDuocGan: 1 }, // Hợp lệ #2
      { maDangKy: 5, maCa: 2, ngay: "2026-12-17", trangThai: "APPROVED", soPetDuocGan: 4 }, // Hợp lệ #3
      { maDangKy: 6, maCa: 1, ngay: "2026-12-18", trangThai: "APPROVED", soPetDuocGan: 0 }, // Ca thứ 4 -> cắt bớt
    ];

    const wrapper = mount(UpcomingShiftsCard, {
      props: { registrations, shifts, todayIso: today },
    });

    expect(wrapper.find('[data-testid="upcoming-shift-1"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="upcoming-shift-2"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="upcoming-shift-3"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="upcoming-shift-4"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="upcoming-shift-5"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="upcoming-shift-6"]').exists()).toBe(false);
    expect(wrapper.text()).toContain("2 bé");
  });

  it("queries E27 only for self as STAFF and toggles between week and month views (AC4.1, AC4.3)", async () => {
    const pinia = createPinia();
    setActivePinia(pinia);
    useAuthStore().user = {
      maNhanVien: 5,
      tenNhanVien: "KTV Hà",
      vaiTro: "STAFF",
      isActive: true,
      quyen: ["SCHEDULE_REGISTER"],
    };

    const wk = weekDays();
    catalogApi.getBookingOptions.mockResolvedValue({
      success: true,
      data: {
        ngay: wk[0],
        ca: [{ maCa: 1, tenCa: "Ca Sáng", gioBatDau: "08:00:00", gioKetThuc: "12:00:00", maKhungGio: 10, moNhanKhach: true }],
      },
    });
    scheduleApi.listShiftWindows.mockResolvedValue({ success: true, data: [] });
    scheduleApi.getWorkSchedule.mockResolvedValue({
      success: true,
      data: [
        { maDangKy: 11, maNhanVien: 5, tenNhanVien: "KTV Hà", ngay: wk[1], maCa: 1, trangThai: "APPROVED", soPetDuocGan: 2 },
      ],
    });

    const wrapper = mount(LiveScheduleWorkspace, {
      props: { admin: false },
      global: globalMountOptions(pinia),
    });
    await flushPromises();

    // AC4.1: Staff chỉ gửi request cho chính mình (không có maNhanVien)
    expect(scheduleApi.getWorkSchedule).toHaveBeenCalledWith(
      expect.not.objectContaining({ maNhanVien: expect.anything() }),
    );
    expect(wrapper.find('[data-testid="staff-week-grid"]').exists()).toBe(true);
    expect(wrapper.text()).toContain("2 pet");

    // Chuyển sang chế độ Tháng
    await wrapper.get('[data-testid="calendar-view-month"]').trigger("click");
    await flushPromises();
    expect(wrapper.find('[data-testid="staff-month-grid"]').exists()).toBe(true);
  });
});

describe("S3-U2 Admin Roster & Quick Approval (AC4.4, AC4.5)", () => {
  it("loads 14-day roster in a single E27 request, highlights understaffed shifts, and approves inline without reload", async () => {
    const pinia = createPinia();
    setActivePinia(pinia);
    useAuthStore().user = {
      maNhanVien: 1,
      tenNhanVien: "Admin Tuấn",
      vaiTro: "ADMIN",
      isActive: true,
      quyen: ["SCHEDULE_APPROVE"],
    };

    const today = localDate();
    const wk = weekDays();
    catalogApi.getBookingOptions.mockResolvedValue({
      success: true,
      data: {
        ngay: today,
        ca: [
          { maCa: 1, tenCa: "Ca Sáng", gioBatDau: "08:00:00", gioKetThuc: "12:00:00", maKhungGio: 10, moNhanKhach: true },
          { maCa: 2, tenCa: "Ca Chiều", gioBatDau: "13:00:00", gioKetThuc: "17:00:00", maKhungGio: 11, moNhanKhach: true },
        ],
      },
    });
    scheduleApi.listShiftWindows.mockResolvedValue({ success: true, data: [] });

    const initialRegs = [
      { maDangKy: 21, maNhanVien: 2, tenNhanVien: "NV Lan", ngay: wk[0], maCa: 1, trangThai: "PENDING", soPetDuocGan: 0 },
      { maDangKy: 22, maNhanVien: 3, tenNhanVien: "NV Minh", ngay: wk[1], maCa: 2, trangThai: "APPROVED", soPetDuocGan: 1 },
    ];
    const approvedRegs = [
      { ...initialRegs[0], trangThai: "APPROVED" },
      initialRegs[1],
    ];

    scheduleApi.getWorkSchedule
      .mockResolvedValueOnce({ success: true, data: initialRegs })
      .mockResolvedValueOnce({ success: true, data: initialRegs })
      .mockResolvedValueOnce({ success: true, data: approvedRegs });
    scheduleApi.decideShiftRegistration.mockResolvedValue({
      success: true,
      data: { ...initialRegs[0], trangThai: "APPROVED" },
    });

    const wrapper = mount(LiveScheduleWorkspace, {
      props: { admin: true },
      global: globalMountOptions(pinia),
    });
    await flushPromises();

    // Cảnh báo Thiếu người hiện rõ
    expect(wrapper.find('[data-testid="understaffed-banner"]').exists()).toBe(true);
    expect(wrapper.get('[data-testid="understaffed-banner"]').text()).toContain("Thiếu người");

    // Chuyển sang khung 14 ngày -> gọi đúng 1 request E27 cho cả 14 ngày (AC4.5)
    scheduleApi.getWorkSchedule.mockClear();
    await wrapper.get('[data-testid="roster-span-14"]').trigger("click");
    await flushPromises();
    expect(scheduleApi.getWorkSchedule).toHaveBeenCalledTimes(1);
    expect(scheduleApi.getWorkSchedule).toHaveBeenCalledWith({
      tuNgay: wk[0],
      denNgay: addDays(wk[0], 13),
    });

    // Bấm Duyệt nhanh tại ô PENDING -> gọi E29 và cập nhật giao diện không reload (AC4.4)
    await wrapper.get('[data-testid="roster-approve-21"]').trigger("click");
    await flushPromises();

    expect(scheduleApi.decideShiftRegistration).toHaveBeenCalledWith(
      expect.objectContaining({ maDangKy: 21, quyetDinh: "APPROVE" }),
    );
    expect(wrapper.find('[data-testid="roster-approve-21"]').exists()).toBe(false);
  });
});
