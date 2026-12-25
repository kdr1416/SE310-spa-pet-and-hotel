// @vitest-environment jsdom
import { flushPromises, mount } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import PrimeVue from "primevue/config";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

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
const slotsApi = vi.hoisted(() => ({ getSlots: vi.fn() }));
vi.mock("../../src/services/api/adminConfigService", () => ({ adminConfigService: slotsApi }));

import AdminRosterMatrix from "../../src/components/schedule/AdminRosterMatrix.vue";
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

  afterEach(() => {
    vi.useRealTimers();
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
      props: { registrations, shifts, todayIso: today, nowTime: "08:00:00" },
    });

    expect(wrapper.find('[data-testid="upcoming-shift-1"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="upcoming-shift-2"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="upcoming-shift-3"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="upcoming-shift-4"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="upcoming-shift-5"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="upcoming-shift-6"]').exists()).toBe(false);
    expect(wrapper.text()).toContain("2 bé");
    wrapper.unmount();
  });

  it("drops ended shifts reactively across shift end and VN midnight, sorts by shift time, and cleans up interval on unmount (COR-W1-17)", async () => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date("2026-12-15T11:59:00+07:00"));
    const clearSpy = vi.spyOn(globalThis, "clearInterval");

    const shifts = [
      { maCa: 1, tenCa: "Ca Sáng", gioBatDau: "08:00:00", gioKetThuc: "12:00:00" },
      { maCa: 2, tenCa: "Ca Chiều", gioBatDau: "13:00:00", gioKetThuc: "17:00:00" },
      { maCa: 5, tenCa: "Ca Sớm", gioBatDau: "06:00:00", gioKetThuc: "08:00:00" },
    ];
    const registrations = [
      { maDangKy: 101, maCa: 1, ngay: "2026-12-15", trangThai: "APPROVED", soPetDuocGan: 1 },
      { maDangKy: 102, maCa: 2, ngay: "2026-12-15", trangThai: "APPROVED", soPetDuocGan: 2 },
      { maDangKy: 103, maCa: 1, ngay: "2026-12-16", trangThai: "APPROVED", soPetDuocGan: 3 },
      { maDangKy: 104, maCa: 5, ngay: "2026-12-16", trangThai: "APPROVED", soPetDuocGan: 4 },
    ];

    const wrapper = mount(UpcomingShiftsCard, {
      props: { registrations, shifts },
    });

    const renderedIds = () =>
      wrapper.findAll('li[data-testid^="upcoming-shift-"]').map((el) => el.attributes("data-testid"));

    // 11:59+07:00 -> [today Ca 1 (101), today Ca 2 (102), tomorrow Ca 5 06:00 (104)]
    expect(renderedIds()).toEqual(["upcoming-shift-101", "upcoming-shift-102", "upcoming-shift-104"]);

    // Advance 2 minutes -> 12:01+07:00: Ca 1 today ended -> [today Ca 2 (102), tomorrow Ca 5 (104), tomorrow Ca 1 (103)]
    await vi.advanceTimersByTimeAsync(2 * 60 * 1000);
    expect(renderedIds()).toEqual(["upcoming-shift-102", "upcoming-shift-104", "upcoming-shift-103"]);

    // Advance 12 hours -> 2026-12-16T00:01+07:00: all 2026-12-15 shifts gone -> [tomorrow Ca 5 (104), tomorrow Ca 1 (103)]
    await vi.advanceTimersByTimeAsync(12 * 60 * 60 * 1000);
    expect(renderedIds()).toEqual(["upcoming-shift-104", "upcoming-shift-103"]);

    wrapper.unmount();
    expect(clearSpy).toHaveBeenCalled();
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
  describe("D24–D26 roster capacity", () => {
    const today = "2035-01-01";
    const tomorrow = "2035-01-02";
    const open = { ngay: tomorrow, maCa: 2, moNhanKhach: true, slotDaDat: 1, phutDaGiu: 30 };
    const closed = { ngay: tomorrow, maCa: 1, moNhanKhach: false };

    async function roster(withGrant = true) {
      const pinia = createPinia();
      setActivePinia(pinia);
      useAuthStore().user = { maNhanVien: 1, vaiTro: "ADMIN", isActive: true,
        quyen: withGrant ? ["SCHEDULE_APPROVE", "SYSTEM_CONFIG"] : ["SCHEDULE_APPROVE"] };
      catalogApi.getBookingOptions.mockResolvedValue({ success: true, data: { ngay: today, ca: [
        { maCa: 1, tenCa: "Ca Sáng", moNhanKhach: true },
        { maCa: 2, tenCa: "Ca Chiều", moNhanKhach: true },
      ] } });
      scheduleApi.listShiftWindows.mockResolvedValue({ success: true, data: [
        { maDot: 1, tuNgay: today, denNgay: "2035-01-07", moAt: "2020-01-01T00:00:00Z", dongAt: "2040-01-01T00:00:00Z" },
      ] });
      scheduleApi.getWorkSchedule.mockResolvedValue({ success: true, data: [
        { maDangKy: 8, maNhanVien: 2, tenNhanVien: "KTV trực Hotel", ngay: tomorrow, maCa: 1, trangThai: "APPROVED" },
        { maDangKy: 9, maNhanVien: 2, ngay: today, maCa: 2, trangThai: "APPROVED" },
      ] });
      const wrapper = mount(LiveScheduleWorkspace, { props: { admin: true }, global: globalMountOptions(pinia) });
      await flushPromises();
      return wrapper;
    }

    beforeEach(() => { slotsApi.getSlots.mockReset(); });
    afterEach(() => { vi.clearAllMocks(); });

    it("D24 joins one range by date and shift, including tomorrow", async () => {
      slotsApi.getSlots.mockResolvedValue({ success: true, data: [closed, open] });
      const wrapper = await roster();
      expect(slotsApi.getSlots).toHaveBeenCalledTimes(1);
      expect(slotsApi.getSlots).toHaveBeenCalledWith({ tuNgay: today, denNgay: "2035-01-07" });
      const banner = wrapper.get('[data-testid="understaffed-banner"]').text();
      expect(banner).toContain("02/01 · Ca Chiều");
      expect(banner).not.toContain("Ca Sáng");
      await wrapper.get('[data-testid="roster-span-14"]').trigger("click");
      await flushPromises();
      expect(slotsApi.getSlots).toHaveBeenCalledTimes(2);
      expect(slotsApi.getSlots).toHaveBeenLastCalledWith({ tuNgay: today, denNgay: "2035-01-14" });
      wrapper.unmount();
    });

    it.each(["no grant", "empty", "error", "incomplete"])("D25 shows unknown capacity on %s", async (mode) => {
      if (mode === "error") slotsApi.getSlots.mockRejectedValue(new Error("Unavailable"));
      else if (mode === "incomplete") slotsApi.getSlots.mockResolvedValue({ success: true, data: [
        { ngay: today, maCa: 1, moNhanKhach: true },
      ] });
      else slotsApi.getSlots.mockResolvedValue({ success: true, data: [] });
      const wrapper = await roster(mode !== "no grant");
      expect(slotsApi.getSlots).toHaveBeenCalledTimes(mode === "no grant" ? 0 : 1);
      expect(wrapper.get('[data-testid="roster-day-unknown-2035-01-01"]').text()).toContain("Chưa đủ dữ liệu");
      expect(wrapper.find('[data-testid="understaffed-banner"]').exists()).toBe(false);
      wrapper.unmount();
    });

    it("D26 keeps Hotel duty visible when the holiday is closed for intake", async () => {
      slotsApi.getSlots.mockResolvedValue({ success: true, data: [closed, { ...open, moNhanKhach: false }] });
      const wrapper = await roster();
      expect(wrapper.find('[data-testid="roster-day-closed-2035-01-02"]').exists()).toBe(true);
      expect(wrapper.get('[data-testid="roster-cell-reg-8"]').text()).toContain("Ca Sáng");
      expect(wrapper.find('[data-testid="understaffed-banner"]').exists()).toBe(false);
      wrapper.unmount();
    });

    it("D24 ignores an older range response and does not warn for zero demand", async () => {
      let finish;
      slotsApi.getSlots.mockReturnValueOnce(new Promise((resolve) => { finish = resolve; }))
        .mockResolvedValueOnce({ success: true, data: [{ ...open, slotDaDat: 0, phutDaGiu: 0 }, closed] });
      const wrapper = await roster();
      await wrapper.get('[data-testid="roster-span-14"]').trigger("click");
      await flushPromises();
      finish({ success: true, data: [open] });
      await flushPromises();
      expect(wrapper.find('[data-testid="understaffed-banner"]').exists()).toBe(false);
      expect(wrapper.find('[data-testid="roster-day-unknown-2035-01-02"]').exists()).toBe(false);
      wrapper.unmount();
    });
  });

  it("loads 14-day roster in a single E27 request, highlights understaffed shifts, and approves inline without reload", async () => {
    const pinia = createPinia();
    setActivePinia(pinia);
    useAuthStore().user = {
      maNhanVien: 1,
      tenNhanVien: "Admin Tuấn",
      vaiTro: "ADMIN",
      isActive: true,
      quyen: ["SCHEDULE_APPROVE", "SYSTEM_CONFIG"],
    };

    const today = localDate();
    const wk = weekDays();
    slotsApi.getSlots.mockResolvedValue({ success: true, data: [
      { ngay: wk[0], maCa: 1, moNhanKhach: true, slotDaDat: 1, phutDaGiu: 30 },
    ] });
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

  it("AdminRosterMatrix distinguishes open, closed, and unknown slots across a multi-day fixture (COR-W1-13)", () => {
    const days = ["2026-12-15", "2026-12-16", "2026-12-17"];
    const shifts = [
      { maCa: 1, tenCa: "Ca Sáng", gioBatDau: "08:00:00", gioKetThuc: "12:00:00" },
      { maCa: 2, tenCa: "Ca Chiều", gioBatDau: "13:00:00", gioKetThuc: "17:00:00" },
    ];
    const openSlots = [
      { ngay: "2026-12-15", maCa: 1, moNhanKhach: true },
      { ngay: "2026-12-15", maCa: 2, moNhanKhach: false },
      { ngay: "2026-12-16", maCa: 1, moNhanKhach: false },
      { ngay: "2026-12-16", maCa: 2, moNhanKhach: false },
    ];

    const wrapper = mount(AdminRosterMatrix, {
      props: {
        days,
        shifts,
        registrations: [],
        openSlots,
        spanDays: 7,
        todayIso: "2026-12-15",
      },
    });

    // Only 2026-12-15 Ca Sáng (open, 0 APPROVED) is understaffed
    const banner = wrapper.find('[data-testid="understaffed-banner"]');
    expect(banner.exists()).toBe(true);
    expect(banner.text()).toContain("Thiếu người");
    expect(banner.text()).toContain("1");
    expect(banner.text()).toContain("Ca Sáng");
    expect(banner.text()).not.toContain("Ca Chiều");

    // 2026-12-16: both shifts closed -> closed badge, NOT unknown
    expect(wrapper.find('[data-testid="roster-day-closed-2026-12-16"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="roster-day-unknown-2026-12-16"]').exists()).toBe(false);

    // 2026-12-17: no openSlots entries -> unknown badge, NOT closed and NOT understaffed
    expect(wrapper.find('[data-testid="roster-day-unknown-2026-12-17"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="roster-day-closed-2026-12-17"]').exists()).toBe(false);
    expect(banner.text()).not.toContain("17/12");
  });

  it("LiveScheduleWorkspace preserves closed/holiday slots when maKhungGio is null and keeps 1 E27 + 1 booking-options call", async () => {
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
          {
            maCa: 1,
            tenCa: "Ca Sáng",
            gioBatDau: "08:00:00",
            gioKetThuc: "12:00:00",
            maKhungGio: null,
            moNhanKhach: false,
          },
        ],
      },
    });
    scheduleApi.listShiftWindows.mockResolvedValue({ success: true, data: [] });
    scheduleApi.getWorkSchedule.mockResolvedValue({ success: true, data: [] });

    const wrapper = mount(LiveScheduleWorkspace, {
      props: { admin: true },
      global: globalMountOptions(pinia),
    });
    await flushPromises();

    const roster = wrapper.findComponent(AdminRosterMatrix);
    expect(roster.exists()).toBe(true);
    expect(roster.props("openSlots")).toContainEqual({
      ngay: today,
      maCa: 1,
      moNhanKhach: false,
    });
    expect(wrapper.find('[data-testid="understaffed-banner"]').exists()).toBe(false);
    expect(wrapper.find(`[data-testid="roster-day-closed-${today}"]`).exists()).toBe(true);
    expect(wrapper.find(`[data-testid="roster-day-unknown-${today}"]`).exists()).toBe(false);

    // Switch to 14 days: 1 E27 call, total getBookingOptions stays 1 (no N+1)
    scheduleApi.getWorkSchedule.mockClear();
    await wrapper.get('[data-testid="roster-span-14"]').trigger("click");
    await flushPromises();
    expect(scheduleApi.getWorkSchedule).toHaveBeenCalledTimes(1);
    expect(catalogApi.getBookingOptions).toHaveBeenCalledTimes(1);

    // Navigate next and prev period (keyboard-accessible native buttons, not disabled)
    scheduleApi.getWorkSchedule.mockClear();
    const nextBtn = wrapper.get('[data-testid="nav-next-period"]');
    expect(nextBtn.element.tagName).toBe("BUTTON");
    expect(nextBtn.attributes("type")).toBe("button");
    expect(nextBtn.attributes("disabled")).toBeUndefined();
    await nextBtn.trigger("click");
    await flushPromises();
    expect(scheduleApi.getWorkSchedule).toHaveBeenLastCalledWith(
      expect.objectContaining({ tuNgay: addDays(wk[0], 7) }),
    );
    const prevBtn = wrapper.get('[data-testid="nav-prev-period"]');
    expect(prevBtn.element.tagName).toBe("BUTTON");
    expect(prevBtn.attributes("type")).toBe("button");
    expect(prevBtn.attributes("disabled")).toBeUndefined();
    await prevBtn.trigger("click");
    await flushPromises();
    expect(scheduleApi.getWorkSchedule).toHaveBeenLastCalledWith(
      expect.objectContaining({ tuNgay: wk[0] }),
    );
    expect(catalogApi.getBookingOptions).toHaveBeenCalledTimes(1);
  });
});
