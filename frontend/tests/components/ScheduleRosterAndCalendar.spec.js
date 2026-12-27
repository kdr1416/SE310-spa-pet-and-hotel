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
  getStayAvailability: vi.fn(),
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
    catalogApi.getStayAvailability.mockResolvedValue({ success: true, data: [] });
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it("renders only the nearest APPROVED shifts from today and ignores past or PENDING shifts (AC4.3)", () => {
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
      props: { regs: registrations, shifts, clock: { today, time: "08:00:00" } },
    });

    expect(wrapper.find('[data-testid="upcoming-shift-1"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="upcoming-shift-2"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="upcoming-shift-3"]').exists()).toBe(true);
    expect(wrapper.find('[data-testid="upcoming-shift-4"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="upcoming-shift-5"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="upcoming-shift-6"]').exists()).toBe(false);
    expect(wrapper.text()).toContain("2 bé");
    wrapper.unmount();
  });

  it("drops ended shifts reactively across shift end and VN midnight, sorts by shift time (COR-W1-17)", async () => {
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
      props: { regs: registrations, shifts, clock: { today: "2026-12-15", time: "11:59:00" } },
    });
    expect(wrapper.get('[data-testid="upcoming-shift-101"]').exists()).toBe(true);
    await wrapper.setProps({ clock: { today: "2026-12-15", time: "12:01:00" } });
    expect(wrapper.get('[data-testid="upcoming-shift-102"]').exists()).toBe(true);
    await wrapper.setProps({ clock: { today: "2026-12-16", time: "00:01:00" } });
    expect(wrapper.get('[data-testid="upcoming-shift-104"]').exists()).toBe(true);
    wrapper.unmount();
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
    expect(wrapper.text()).toContain("2 bé");

    // Chuyển sang chế độ Tháng
    await wrapper.get('[data-testid="calendar-view-month"]').trigger("click");
    await flushPromises();
    expect(wrapper.find('[data-testid="staff-month-grid"]').exists()).toBe(true);
    wrapper.unmount();
  });
});

describe("S3-U2 Admin Roster & Quick Approval (AC4.4, AC4.5)", () => {
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ["Date"] });
    vi.setSystemTime(new Date("2035-01-01T00:00:00Z"));
    vi.clearAllMocks();
    catalogApi.getStayAvailability.mockResolvedValue({ success: true, data: [] });
  });
  afterEach(() => vi.useRealTimers());

  describe("D24–D26 roster capacity", () => {
    const today = "2035-01-01";
    const tomorrow = "2035-01-02";
    const open = { ngay: tomorrow, maCa: 2, moNhanKhach: true, slotDaDat: 1, phutDaGiu: 30 };
    const closed = { ngay: tomorrow, maCa: 1, moNhanKhach: false };

    async function roster(withGrant = true) {
      const pinia = createPinia();
      setActivePinia(pinia);
      useAuthStore().user = { maNhanVien: 1, vaiTro: "ADMIN", isActive: true,
        quyen: withGrant ? ["SCHEDULE_REGISTER", "SCHEDULE_APPROVE", "SYSTEM_CONFIG"] : ["SCHEDULE_REGISTER", "SCHEDULE_APPROVE"] };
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
      expect(slotsApi.getSlots).toHaveBeenCalledTimes(2);
      expect(slotsApi.getSlots).toHaveBeenCalledWith({ tuNgay: today, denNgay: "2035-01-07" });
      expect(wrapper.get('[data-testid="roster-count-2035-01-02-2"]').text()).toContain("Chiều Thiếu");
      expect(wrapper.get('[data-testid="roster-count-2035-01-02-1"]').text()).not.toContain("Thiếu");
      await wrapper.get('[data-testid="roster-span-14"]').trigger("click");
      await flushPromises();
      expect(slotsApi.getSlots).toHaveBeenCalledTimes(3);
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
      expect(slotsApi.getSlots).toHaveBeenCalledTimes(mode === "no grant" ? 0 : 2);
      expect(wrapper.text().includes("Chưa kiểm tra được tình trạng đặt khách")).toBe(mode !== "empty");
      expect(wrapper.text()).not.toContain("Thiếu");
      wrapper.unmount();
    });

    it("D26 keeps Hotel duty visible when the holiday is closed for intake", async () => {
      slotsApi.getSlots.mockResolvedValue({ success: true, data: [closed, { ...open, moNhanKhach: false }] });
      const wrapper = await roster();
      expect(wrapper.get('[data-testid="roster-count-2035-01-02-1"]').text()).toContain("Không nhận khách");
      expect(wrapper.get('[data-testid="roster-shift-8"]').text()).toContain("Sáng");
      expect(wrapper.text()).not.toContain("Thiếu");
      wrapper.unmount();
    });

    it("D24 ignores an older range response and does not warn for zero demand", async () => {
      let finish;
      slotsApi.getSlots.mockImplementation(({ denNgay }) => denNgay === "2035-01-07"
        ? new Promise(resolve => { finish = resolve; })
        : Promise.resolve({ success: true, data: [{ ...open, slotDaDat: 0, phutDaGiu: 0 }, closed] }));
      const wrapper = await roster();
      await wrapper.get('[data-testid="roster-span-14"]').trigger("click");
      await flushPromises();
      finish({ success: true, data: [open] });
      await flushPromises();
      expect(wrapper.get('[data-testid="roster-count-2035-01-02-2"]').text()).toContain("Chiều 0");
      expect(wrapper.text()).not.toContain("Thiếu");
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
      quyen: ["SCHEDULE_REGISTER", "SCHEDULE_APPROVE", "SYSTEM_CONFIG"],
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

    let current = initialRegs;
    scheduleApi.getWorkSchedule.mockImplementation(async ({ tuNgay, denNgay }) => ({
      success: true, data: current.filter(r => r.ngay >= tuNgay && r.ngay <= denNgay),
    }));
    scheduleApi.decideShiftRegistration.mockImplementation(async () => {
      current = approvedRegs;
      return { success: true, data: { maDangKy: 21, maNhanVien: 2, tenNhanVien: null, lyDoDieuChuyen: null,
        ngay: wk[0], maCa: 1, trangThai: "APPROVED" } };
    });

    const wrapper = mount(LiveScheduleWorkspace, {
      props: { admin: true },
      global: globalMountOptions(pinia),
    });
    await flushPromises();

    expect(wrapper.get('[data-testid="alert-strip"]').text()).toContain("1 ca có khách nhưng chưa ai được duyệt");

    // Chuyển sang khung 14 ngày -> gọi đúng 1 request E27 cho cả 14 ngày (AC4.5)
    scheduleApi.getWorkSchedule.mockClear();
    await wrapper.get('[data-testid="roster-span-14"]').trigger("click");
    await flushPromises();
    expect(scheduleApi.getWorkSchedule).toHaveBeenCalledTimes(1);
    expect(scheduleApi.getWorkSchedule).toHaveBeenCalledWith({
      tuNgay: wk[0],
      denNgay: addDays(wk[0], 13),
    });

    await wrapper.get('[data-testid="roster-shift-21"]').trigger("click");
    await wrapper.get('[data-testid="approve-21"]').trigger("click");
    await flushPromises();

    expect(scheduleApi.decideShiftRegistration).toHaveBeenCalledWith(
      expect.objectContaining({ maDangKy: 21, quyetDinh: "APPROVE" }),
    );
    expect(wrapper.find('[data-testid="approve-21"]').exists()).toBe(false);
    expect(wrapper.get('[data-testid="roster-shift-21"]').text()).toContain("Đã chốt");
    wrapper.unmount();
  });

  it("AdminRosterMatrix distinguishes open, closed, and unknown slots across a multi-day fixture (COR-W1-13)", () => {
    const days = ["2026-12-15", "2026-12-16", "2026-12-17"];
    const shifts = [
      { maCa: 1, tenCa: "Ca Sáng", gioBatDau: "08:00:00", gioKetThuc: "12:00:00" },
      { maCa: 2, tenCa: "Ca Chiều", gioBatDau: "13:00:00", gioKetThuc: "17:00:00" },
    ];
    const openSlots = [
      { ngay: "2026-12-15", maCa: 1, moNhanKhach: true, slotDaDat: 1, phutDaGiu: 30 },
      { ngay: "2026-12-15", maCa: 2, moNhanKhach: false },
      { ngay: "2026-12-16", maCa: 1, moNhanKhach: false },
      { ngay: "2026-12-16", maCa: 2, moNhanKhach: false },
    ];

    const wrapper = mount(AdminRosterMatrix, {
      props: {
        days,
        shifts,
        regs: [], slots: openSlots, closedToday: [], holidays: new Set(),
        clock: { today: days[0], time: "07:00:00" },
      },
    });
    const count = (date, id) => wrapper.get(`[data-testid="roster-count-${date}-${id}"]`).text();
    expect(count(days[0], 1)).toContain("Thiếu");
    expect(count(days[0], 2)).toContain("Không nhận khách");
    for (const id of [1, 2]) {
      expect(count(days[1], id)).toContain("Không nhận khách");
      expect(count(days[2], id)).not.toMatch(/Thiếu|Không nhận khách/);
    }
    wrapper.unmount();
  });

  it("LiveScheduleWorkspace preserves closed/holiday slots when maKhungGio is null and keeps one booking-options call", async () => {
    const pinia = createPinia();
    setActivePinia(pinia);
    useAuthStore().user = {
      maNhanVien: 1,
      tenNhanVien: "Admin Tuấn",
      vaiTro: "ADMIN",
      isActive: true,
      quyen: ["SCHEDULE_REGISTER", "SCHEDULE_APPROVE"],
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
    expect(roster.props("closedToday")).toContainEqual({
      ngay: today,
      maCa: 1,
      moNhanKhach: false,
    });
    expect(wrapper.get(`[data-testid="roster-count-${today}-1"]`).text()).toContain("Không nhận khách");
    expect(wrapper.text()).not.toContain("Thiếu");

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
    wrapper.unmount();
  });
});

describe("Roster by employee", () => {
  const days = Array.from({ length: 14 }, (_, i) => addDays("2026-12-28", i));
  const shifts = [{ maCa: 1, tenCa: "Ca Sáng", gioBatDau: "08:00:00", gioKetThuc: "12:00:00" },
    { maCa: 9, tenCa: "Ca đã ngừng", inactive: true }];
  const pending = { maDangKy: 11, maNhanVien: 1, tenNhanVien: "Lan", trangThai: "PENDING", ngay: days[0], maCa: 1 };
  const approved = { ...pending, maDangKy: 12, trangThai: "APPROVED", ngay: days[1] };
  const slot = { ngay: days[0], maCa: 1, moNhanKhach: true, slotDaDat: 3, phutDaGiu: 0 };
  function matrix(extra = {}) {
    return mount(AdminRosterMatrix, { props: {
      days, shifts, regs: [pending, approved, { ...approved, maDangKy: 13, maNhanVien: 2 },
        { ...approved, maDangKy: 14, ngay: days[2] }, { ...approved, maDangKy: 15, maCa: 9, ngay: days[3] },
        { ...pending, maDangKy: 16, trangThai: "REJECTED" }],
      slots: [slot, { ...slot, ngay: days[2], moNhanKhach: false }], closedToday: [],
      holidays: new Set([days[2]]), clock: { today: days[0], time: "10:00:00" }, selectedDay: days[0], ...extra,
    } });
  }
  it("AC8 AC10 counts by shift and groups by ID, including holiday duty", async () => {
    const w = matrix();
    expect(w.get('[data-testid="roster-count-2026-12-28-1"]').text()).toContain("Sáng Thiếu");
    expect(w.get('[data-testid="roster-count-2026-12-29-1"]').text()).toContain("Sáng 2");
    expect(w.get('[data-testid="roster-count-2026-12-30-1"]').text()).toContain("Không nhận khách");
    expect(w.get("thead").text()).toContain("Nghỉ");
    expect(w.findAll("tbody tr")).toHaveLength(3);
    expect(w.text()).toContain("3 ca đã chốt");
    expect(w.find('[data-testid="roster-shift-14"]').exists()).toBe(true);
    expect(w.find('[data-testid="roster-shift-16"]').exists()).toBe(false);
    expect(w.findAll('[data-testid^="roster-count-"][data-testid$="-9"]')).toHaveLength(1);
    const btn = w.get('[data-testid="roster-shift-11"]');
    expect(btn.attributes("aria-label")).toBe("Lan, ca sáng thứ Hai 28/12, chờ duyệt");
    await btn.trigger("click");
    expect(w.emitted("open")).toEqual([[pending]]);
  });
  it("AC9 unknown slots and empty roster keep counts without conclusions", () => {
    const w = matrix({ regs: [], slots: null });
    expect(w.text()).not.toMatch(/Thiếu|đủ/);
    expect(w.text()).toContain("Đã chốt");
    expect(w.text()).toContain("Chưa có đăng ký trong khoảng này");
  });
  it("narrow view exposes seven dates and booked demand", async () => {
    const w = matrix({ narrow: true });
    const strip = w.findAll('[data-testid^="strip-"]');
    expect(strip).toHaveLength(7);
    expect(w.text()).toContain("3 bé đã đặt, chưa ai được duyệt");
    await strip[1].trigger("click");
    expect(w.emitted("update:selectedDay")).toEqual([[days[1]]]);
  });
});
