// @vitest-environment jsdom
import { mount, flushPromises } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import PrimeVue from "primevue/config";
import { addDays } from "@/utils/dates";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

const getSlots = vi.hoisted(() => vi.fn());
vi.mock("@/services/api/adminConfigService", () => ({ adminConfigService: { getSlots } }));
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
  getBookingOptions: vi.fn(), getStayAvailability: vi.fn(),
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

  afterEach(() => vi.useRealTimers());

  const dialogStub = { props: ["visible"], template: '<div v-if="visible" role="dialog"><slot /></div>' };

  async function staffBoard(closed = false, registrations = [
    { maDangKy: 10, maNhanVien: 2, ngay: "2035-01-01", maCa: 1, trangThai: "PENDING" },
    { maDangKy: 11, maNhanVien: 2, ngay: "2035-01-01", maCa: 2, trangThai: "APPROVED" },
  ]) {
    vi.useFakeTimers({ toFake: ["Date"] });
    vi.setSystemTime(new Date("2035-01-01T00:00:00Z"));
    catalogApi.getStayAvailability.mockResolvedValue({ success: true, data: [] });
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
    expect(scheduleApi.getWorkSchedule).toHaveBeenCalledTimes(2);
    expect(scheduleApi.getWorkSchedule).toHaveBeenCalledWith({ tuNgay: "2035-01-01", denNgay: "2035-01-07" });
    await wrapper.get('[data-testid="cell-2035-01-01-1"]').trigger("click");
    expect(wrapper.get('[role="dialog"]').text()).toContain("Xác nhận rút ca");
    await wrapper.get('form button[type="button"]').trigger("click");
    expect(wrapper.get('[data-testid="cell-2035-01-01-2"]').element.tagName).not.toBe("BUTTON");
    wrapper.unmount();
  });

  it.each([false, true])("AC26 explains a rejected shift and never offers to register it again (closed: %s)", async (closed) => {
    const wrapper = await staffBoard(closed, [{ maDangKy: 12, maNhanVien: 2, ngay: "2035-01-01", maCa: 1, trangThai: "REJECTED" }]);
    const cell = wrapper.get('[data-testid="cell-2035-01-01-1"]');
    expect(cell.text()).toContain("Bị từ chối");
    await cell.trigger("click");
    expect(wrapper.get('[role="status"]').text()).toContain("không thể đăng ký lại ca này");
    expect(scheduleApi.registerShift).not.toHaveBeenCalled();
    expect(wrapper.find('[role="dialog"]').exists()).toBe(false);
    wrapper.unmount();
  });

  it("D22 cancels without sending then confirms once and refreshes", async () => {
    const wrapper = await staffBoard();
    const withdraw = wrapper.get('[data-testid="cell-2035-01-01-1"]');
    await withdraw.trigger("click");
    await wrapper.get('[role="dialog"] button[type="button"]').trigger("click");
    expect(scheduleApi.cancelShiftRegistration).not.toHaveBeenCalled();
    scheduleApi.cancelShiftRegistration.mockResolvedValue({ success: true, data: { maDangKy: 10, maNhanVien: 2, ngay: "2035-01-01", maCa: 1, trangThai: "PENDING", tenNhanVien: null, lyDoDieuChuyen: null } });
    scheduleApi.getWorkSchedule.mockResolvedValue({ success: true, data: [] });
    await withdraw.trigger("click");
    await wrapper.get('[role="dialog"] form').trigger("submit");
    await flushPromises();
    expect(scheduleApi.cancelShiftRegistration).toHaveBeenCalledTimes(1);
    expect(scheduleApi.getWorkSchedule).toHaveBeenCalledTimes(4);
    expect(wrapper.get('[data-testid="cell-2035-01-01-1"]').text()).toContain("+ Đăng ký");
    wrapper.unmount();
  });

  it("D22 retries an uncertain withdrawal with the same request and reason", async () => {
    const wrapper = await staffBoard();
    scheduleApi.cancelShiftRegistration
      .mockRejectedValueOnce({ success: false, errorCode: "TEMPORARY_FAILURE", message: "Mất kết nối" })
      .mockResolvedValueOnce({ success: true, data: { maDangKy: 10, maNhanVien: 2, ngay: "2035-01-01", maCa: 1, trangThai: "PENDING", tenNhanVien: null, lyDoDieuChuyen: null } });
    await wrapper.get('[data-testid="cell-2035-01-01-1"]').trigger("click");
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
    expect(scheduleApi.getWorkSchedule).toHaveBeenCalledTimes(4);
    wrapper.unmount();
  });

  it("D23 refreshes a 409 without hiding the error or showing success", async () => {
    const wrapper = await staffBoard();
    scheduleApi.cancelShiftRegistration.mockRejectedValue({ success: false, errorCode: "INVALID_TRANSITION", message: "Ca vừa được duyệt" });
    scheduleApi.getWorkSchedule.mockResolvedValue({ success: true, data: [
      { maDangKy: 10, maNhanVien: 2, ngay: "2035-01-01", maCa: 1, trangThai: "APPROVED" },
    ] });
    await wrapper.get('[data-testid="cell-2035-01-01-1"]').trigger("click");
    await wrapper.get('[role="dialog"] form').trigger("submit");
    await flushPromises();
    expect(wrapper.text()).toContain("Ca vừa được duyệt");
    expect(wrapper.text()).not.toContain("Đã rút yêu cầu");
    expect(wrapper.get('[data-testid="cell-2035-01-01-1"]').text()).toContain("Đã chốt");
    expect(scheduleApi.getWorkSchedule).toHaveBeenCalledTimes(4);
    wrapper.unmount();
  });

  it("hides Admin controls for STAFF, and never sends maNhanVien on E27", async () => {
    vi.useFakeTimers({ toFake: ["Date"] });
    vi.setSystemTime(new Date("2035-01-01T00:00:00Z"));
    catalogApi.getStayAvailability.mockResolvedValue({ success: true, data: [] });
    useAuthStore().user = { maNhanVien: 2, vaiTro: "STAFF", dangHoatDong: true, quyen: ["SCHEDULE_REGISTER"] };
    scheduleApi.getWorkSchedule.mockResolvedValue({
      success: true,
      data: [{ maDangKy: 10, maNhanVien: 2, tenNhanVien: "Staff1", ngay: "2035-01-08", maCa: 1, trangThai: "PENDING" }],
    });
    scheduleApi.cancelShiftRegistration.mockResolvedValue({ success: true, data: { maDangKy: 10, maNhanVien: 2, ngay: "2035-01-08", maCa: 1, trangThai: "PENDING", tenNhanVien: null, lyDoDieuChuyen: null } });

    const wrapper = mount(LiveScheduleWorkspace, { props: { admin: false }, global: { plugins: [pinia], stubs: { Dialog: dialogStub } } });
    await flushPromises();

    expect(wrapper.find('[data-testid="toggle-window-form"]').exists()).toBe(false);
    expect(wrapper.find('[data-testid="filter-employee"]').exists()).toBe(false);
    expect(scheduleApi.getWorkSchedule.mock.calls[0][0]).not.toHaveProperty("maNhanVien");

    // Staff can cancel their own PENDING shift
    await wrapper.get('[data-testid="cell-2035-01-08-1"]').trigger("click");
    await wrapper.get('[role="dialog"] form').trigger("submit");
    await flushPromises();
    expect(scheduleApi.cancelShiftRegistration).toHaveBeenCalledWith(
      expect.objectContaining({ maDangKy: 10, requestId: expect.any(String) }),
    );
    wrapper.unmount();
  });

  it("AC2 admin closes the cancel dialog without sending", async () => {
    vi.useFakeTimers({ toFake: ["Date"] });
    vi.setSystemTime(new Date("2035-01-08T00:00:00Z"));
    catalogApi.getStayAvailability.mockResolvedValue({ success: true, data: [] });
    getSlots.mockResolvedValue({ success: true, data: [] });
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
      await wrapper.get('[data-testid="roster-shift-11"]').trigger("click");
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

  it("allows ADMIN to open shift window (E54), approve (E29), and transfer (E55) from roster", async () => {
    vi.useFakeTimers({ toFake: ["Date"] });
    vi.setSystemTime(new Date("2035-01-08T00:00:00Z"));
    catalogApi.getStayAvailability.mockResolvedValue({ success: true, data: [] });
    getSlots.mockResolvedValue({ success: true, data: [] });
    useAuthStore().user = { maNhanVien: 1, vaiTro: "ADMIN", dangHoatDong: true, quyen: ["SCHEDULE_REGISTER", "SCHEDULE_APPROVE", "SYSTEM_CONFIG"] };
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
    scheduleApi.decideShiftRegistration.mockResolvedValue({ success: true, data: { maDangKy: 10, trangThai: "APPROVED", maNhanVien: 2, tenNhanVien: null, ngay: "2035-01-08", maCa: 1, lyDoDieuChuyen: null } });
    scheduleApi.transferShiftRegistration.mockResolvedValue({ success: true, data: { maDangKy: 11, maNhanVien: 2, tenNhanVien: null, ngay: "2035-01-09", maCa: 2, trangThai: "APPROVED", lyDoDieuChuyen: "Đổi ca" } });

    const wrapper = mount(LiveScheduleWorkspace, { props: { admin: true }, global: { plugins: [pinia] } });
    await flushPromises();

    // Open window form & submit E54
    await wrapper.get('[data-testid="toggle-window-form"]').trigger("click");
    await wrapper.get('[data-testid="shift-window-form"]').trigger("submit");
    await flushPromises();
    expect(scheduleApi.createShiftWindow).toHaveBeenCalledWith(expect.objectContaining({ requestId: expect.any(String) }));

    await wrapper.get('[data-testid="roster-shift-10"]').trigger("click");
    await wrapper.get('[data-testid="approve-10"]').trigger("click");
    await flushPromises();
    expect(scheduleApi.decideShiftRegistration).toHaveBeenCalledWith(
      expect.objectContaining({ maDangKy: 10, quyetDinh: "APPROVE", requestId: expect.any(String) }),
    );

    await wrapper.get('[data-testid="roster-shift-11"]').trigger("click");
    await wrapper.get('[data-testid="open-transfer-11"]').trigger("click");
    await wrapper.get("select").setValue("2");
    await wrapper.get('[data-testid="transfer-reason"]').setValue("Đổi ca");
    await wrapper.get('[data-testid="transfer-shift-form"]').trigger("submit");
    await flushPromises();
    expect(scheduleApi.transferShiftRegistration).toHaveBeenCalledWith(
      expect.objectContaining({ maDangKy: 11, lyDo: "Đổi ca", requestId: expect.any(String) }),
    );
    wrapper.unmount();
  });

  describe("Staff calendar", () => {
    const day = "2027-01-04";
    const first = { maDot: 1, tuNgay: day, denNgay: "2027-01-10", moAt: "2026-12-27T00:00:00Z", dongAt: "2027-01-01T13:00:00Z" };
    const second = { ...first, maDot: 2, tuNgay: "2027-01-11", denNgay: "2027-01-17" };
    const user = { maNhanVien: 2, vaiTro: "STAFF", dangHoatDong: true, quyen: ["SCHEDULE_REGISTER"] };
    const reg = { maDangKy: 10, maNhanVien: 2, ngay: day, maCa: 1, trangThai: "PENDING", tenNhanVien: null, lyDoDieuChuyen: null };
    const approved = { ...reg, trangThai: "APPROVED", soPetDuocGan: 2 };
    const ok = data => ({ success: true, data });
    const failure = { success: false, message: "Mất kết nối" };
    const read = scheduleApi.getWorkSchedule;
    const stay = catalogApi.getStayAvailability;
    const register = scheduleApi.registerShift;
    const cancel = scheduleApi.cancelShiftRegistration;
    const windows = scheduleApi.listShiftWindows;
    let board;
    const byId = id => board.find('[data-testid="' + id + '"]');
    const cell = (date = day, id = 1) => byId("cell-" + date + "-" + id);
    async function click(id) {
      await byId(id).trigger("click");
      await flushPromises();
    }
    async function start(rows = [], account = user, realDialog = false) {
      useAuthStore().user = { ...account };
      read.mockResolvedValue(ok(rows));
      board = mount(LiveScheduleWorkspace, {
        attachTo: document.body,
        global: { plugins: [pinia, PrimeVue], stubs: realDialog ? { transition: false } : { Dialog: dialogStub } },
      });
      await flushPromises();
    }
    async function withdraw() {
      await cell().trigger("click");
      await board.get('[role="dialog"] form').trigger("submit");
      await flushPromises();
    }
    beforeEach(() => {
      vi.useFakeTimers({ toFake: ["Date", "setInterval", "clearInterval"] });
      vi.setSystemTime(new Date("2026-12-28T03:00:00Z"));
      windows.mockResolvedValue(ok([first]));
      stay.mockResolvedValue(ok([]));
      register.mockResolvedValue(ok(reg));
      cancel.mockResolvedValue(ok(reg));
    });
    afterEach(() => {
      board?.unmount();
      board = null;
    });

    it("AC6 AC13 opens two ranges, navigates and sends one registration without employee filters", async () => {
      await start();
      expect(read).toHaveBeenCalledTimes(2);
      expect(read).toHaveBeenCalledWith({ tuNgay: "2026-12-28", denNgay: "2027-03-27" });
      expect(read).toHaveBeenCalledWith({ tuNgay: day, denNgay: "2027-01-10" });
      await click("nav-next-period");
      await click("nav-prev-period");
      await click("cell-2027-01-04-1");
      expect(register).toHaveBeenCalledExactlyOnceWith({ ngay: day, maCa: 1, requestId: expect.any(String) });
      expect(board.get('[role="status"]').text()).toContain("Đã đăng ký ca sáng thứ Hai 04/01, chờ duyệt");
      expect(read).toHaveBeenCalledTimes(6);
      for (const [query] of read.mock.calls) expect(query).not.toHaveProperty("maNhanVien");
    });

    it("AC13 ADMIN sees only self in the grid, first available week and next shift", async () => {
      windows.mockResolvedValue(ok([first, second]));
      const others = Array.from({ length: 7 }, (_, i) => [1, 2].map(maCa => ({
        ...reg, ngay: addDays(day, i), maCa, maNhanVien: maCa + 2, trangThai: maCa === 1 ? "APPROVED" : "PENDING",
      }))).flat();
      await start([...others, { ...approved, ngay: "2027-01-06" }], {
        ...user, vaiTro: "ADMIN", quyen: ["SCHEDULE_REGISTER", "SCHEDULE_APPROVE", "SYSTEM_CONFIG"],
      });
      expect(cell().text()).toContain("+ Đăng ký");
      expect(cell(day, 2).text()).toContain("+ Đăng ký");
      expect(byId("next-shift").text()).toContain("06/01");
      expect(board.text()).not.toContain("Bấm để rút");
      for (const [query] of read.mock.calls) expect(query).not.toHaveProperty("maNhanVien");
    });

    it.each([true, false])("AC18 skips a holiday week only with known holidays (%s)", async known => {
      windows.mockResolvedValue(ok([first, second]));
      const days = Array.from({ length: 7 }, (_, i) => ({ ngay: addDays(day, i), ngayNghi: true }));
      stay.mockResolvedValue(known ? ok(days) : failure);
      await start();
      expect(stay).toHaveBeenCalledWith({ tuNgay: day, denNgay: second.denNgay });
      expect(cell(known ? second.tuNgay : day).text()).toContain("+ Đăng ký");
      if (!known) expect(board.text()).toContain("Chưa kiểm tra được ngày nghỉ");
    });

    it("AC5 both open windows allow registration but upcoming does not", async () => {
      windows.mockResolvedValue(ok([first, second, { ...second, maDot: 3, tuNgay: "2027-01-18", denNgay: "2027-01-24",
        moAt: "2027-01-02T00:00:00Z", dongAt: "2027-01-08T00:00:00Z" }]));
      await start();
      expect(cell().text()).toContain("+ Đăng ký");
      await click("nav-next-period");
      expect(cell(second.tuNgay).text()).toContain("+ Đăng ký");
      await click("nav-next-period");
      expect(cell("2027-01-18").text()).toContain("Không mở");
    });

    it.each([true, false])("AC10 holiday care grant %s", async care => {
      stay.mockResolvedValue(ok([{ ngay: "2027-01-05", ngayNghi: true }]));
      await start([], care ? { ...user, quyen: [...user.quyen, "CARE_UPDATE"] } : user);
      expect(cell("2027-01-05").text()).toContain(care ? "+ Đăng ký trực" : "Nghỉ");
    });

    it("no explicit grant, no reads", async () => {
      await start([], { ...user, vaiTro: "ADMIN", quyen: [] });
      expect(board.text()).toContain("Tài khoản chưa được cấp quyền xem lịch");
      expect(read).not.toHaveBeenCalled();
      expect(windows).not.toHaveBeenCalled();
    });

    it("opens the week of a date selected in month view", async () => {
      await start();
      await click("calendar-view-month");
      await click("month-day-2027-01-13");
      expect(read).toHaveBeenLastCalledWith({ tuNgay: second.tuNgay, denNgay: second.denNgay });
      expect(byId("staff-week-grid").exists()).toBe(true);
    });

    it("keeps confirmed registration on failed refresh, retries the same range", async () => {
      await start();
      read.mockResolvedValue(failure);
      await click("cell-2027-01-04-1");
      expect(cell().text()).toContain("Chờ duyệt");
      expect(cell().text()).not.toContain("+ Đăng ký");
      expect(byId("visible-retry").text()).toContain("Tải lại");
      await click("visible-retry");
      expect(cell().text()).toContain("Chờ duyệt");
    });

    it("AC11 uncertain A locks B, retries exactly A", async () => {
      register.mockRejectedValueOnce(failure);
      await start();
      await click("cell-2027-01-04-1");
      expect(board.text()).toContain("Chưa rõ kết quả");
      expect(cell(day, 2).element.disabled).toBe(true);
      await cell(day, 2).trigger("click");
      expect(register).toHaveBeenCalledTimes(1);
      await click("command-retry");
      expect(register).toHaveBeenCalledTimes(2);
      expect(register.mock.calls[1][0]).toEqual(register.mock.calls[0][0]);
    });

    it("AC11 a new request after withdrawal has a fresh ID", async () => {
      await start();
      read.mockResolvedValue(ok([reg]));
      await click("cell-2027-01-04-1");
      read.mockResolvedValue(ok([]));
      await withdraw();
      await click("cell-2027-01-04-1");
      expect(register.mock.calls[1][0].requestId).not.toBe(register.mock.calls[0][0].requestId);
    });

    it.each([["2026-12-28", "Ca hiện tại"], ["2026-12-29", "Ca tiếp theo"]])("AC4 %s stays on navigation", async (ngay, title) => {
      await start([{ ...approved, ngay }]);
      const text = byId("next-shift").text();
      expect(text).toContain(title);
      await click("nav-next-period");
      expect(byId("next-shift").text()).toBe(text);
      expect(read).toHaveBeenCalledTimes(3);
    });

    it.each(["INVALID_TRANSITION", "NOT_FOUND"])("AC12 refreshes both after %s", async errorCode => {
      await start([reg]);
      cancel.mockRejectedValue({ success: false, message: "Ca vừa thay đổi", errorCode });
      await withdraw();
      expect(read).toHaveBeenCalledTimes(4);
      expect(board.get('[role="alert"]').text()).toContain("Ca vừa thay đổi");
      expect(board.find('[role="status"]').exists()).toBe(false);
    });

    it("failed hours still allow withdrawal, never invent shift times", async () => {
      catalogApi.getBookingOptions.mockRejectedValueOnce(failure);
      await start([{ ...reg, ngay: "2026-12-28" }]);
      expect(board.text()).toContain("Chưa tải được giờ ca");
      expect(board.text()).toContain("Ca chưa rõ");
      expect(board.text()).not.toContain("08:00");
      expect(board.text()).not.toContain("+ Đăng ký");
      await cell("2026-12-28").trigger("click");
      expect(board.get("form").text()).not.toContain("không mở đăng ký");
      await board.get('form button[type="button"]').trigger("click");
      await click("shifts-retry");
      await click("nav-next-period");
      expect(cell().text()).toContain("+ Đăng ký");
    });

    it.each(["closed", "inactive", "open"])("AC2 AC19 withdrawal warning and focus for %s", async mode => {
      const inactive = mode === "inactive";
      const closed = mode === "closed";
      if (closed) windows.mockResolvedValue(ok([]));
      const target = { ...reg, ngay: closed ? "2026-12-28" : day, maCa: inactive ? 9 : 1 };
      await start([target], user, true);
      if (inactive) {
        expect(board.text()).toContain("Ca đã ngừng");
        expect(cell("2027-01-05", 9).text()).not.toContain("+ Đăng ký");
      }
      const button = cell(target.ngay, target.maCa);
      button.element.focus();
      for (const escape of [false, true]) {
        await button.trigger("click");
        const form = document.querySelector('[role="dialog"] form');
        expect(form.textContent.includes("Ca này hiện không mở đăng ký. Nếu rút, bạn chỉ có thể đăng ký lại khi ca được mở lại.")).toBe(closed || inactive);
        if (escape) document.dispatchEvent(new KeyboardEvent("keydown", { code: "Escape", key: "Escape" }));
        else form.querySelector('button[type="button"]').click();
        await flushPromises();
        expect(document.querySelector('[role="dialog"]')).toBeNull();
        expect(document.activeElement).toBe(button.element);
        expect(cancel).not.toHaveBeenCalled();
      }
    });

    it("locks navigation while sending", async () => {
      const pending = Promise.withResolvers();
      register.mockReturnValueOnce(pending.promise);
      await start();
      await click("cell-2027-01-04-1");
      for (const id of ["nav-prev-period", "nav-next-period", "nav-today", "calendar-view-week", "calendar-view-month"])
        expect(byId(id).element.disabled).toBe(true);
      pending.resolve(ok(reg));
      await flushPromises();
    });

    it("AC14 ignores a late week response", async () => {
      await start();
      const late = Promise.withResolvers();
      read.mockReturnValueOnce(late.promise).mockResolvedValueOnce(ok([{ ...reg, ngay: "2027-01-18" }]));
      await click("nav-next-period");
      await click("nav-next-period");
      late.resolve(ok([]));
      await flushPromises();
      expect(cell("2027-01-18").text()).toContain("Chờ duyệt");
    });

    it("keeps the current grid, locked, until the next period has loaded", async () => {
      await start([reg]);
      for (const [button, day] of [["nav-next-period", "2027-01-11"], ["calendar-view-month", null]]) {
        const before = byId("staff-week-grid").text();
        const late = Promise.withResolvers();
        read.mockReturnValueOnce(late.promise);
        await click(button);
        expect(byId("staff-week-grid").text()).toBe(before);
        expect(board.find("[aria-busy=true]").exists()).toBe(true);
        expect(byId("staff-week-grid").findAll("button").every(b => b.element.disabled)).toBe(true);
        late.resolve(ok([]));
        await flushPromises();
        expect(board.find("[aria-busy=true]").exists()).toBe(false);
        if (day) expect(cell(day).exists()).toBe(true);
      }
      expect(byId("staff-month-grid").exists()).toBe(true);
    });

    it("failed initial range hides grid, failed navigation clears previous rows", async () => {
      read.mockResolvedValueOnce(ok([])).mockRejectedValueOnce(failure);
      await start([reg]);
      expect(byId("staff-week-grid").exists()).toBe(false);
      await click("visible-retry");
      expect(cell().text()).toContain("Chờ duyệt");
      read.mockRejectedValueOnce(failure);
      await click("nav-next-period");
      expect(byId("staff-week-grid").exists()).toBe(false);
      expect(cell().exists()).toBe(false);
    });

    it("upcoming and window errors leave visible schedule readable", async () => {
      read.mockRejectedValueOnce(failure);
      windows.mockRejectedValueOnce(failure);
      await start();
      expect(byId("staff-week-grid").exists()).toBe(true);
      expect(board.text()).toContain("Chưa tải được ca tiếp theo");
      expect(board.text()).toContain("Chưa tải được đợt đăng ký");
      expect(board.text()).not.toContain("Hiện chưa mở");
    });

    it("clips holidays to today and skips the past", async () => {
      vi.setSystemTime(new Date("2026-12-30T03:00:00Z"));
      windows.mockResolvedValue(ok([]));
      await start();
      expect(stay).toHaveBeenCalledExactlyOnceWith({ tuNgay: "2026-12-30", denNgay: "2027-01-03" });
      await click("nav-prev-period");
      expect(stay).toHaveBeenCalledTimes(1);
    });

    it("refreshes both ranges, shifts and holidays across VN midnight and clears timer", async () => {
      vi.setSystemTime(new Date("2026-12-28T16:59:30Z"));
      await start();
      stay.mockClear();
      await vi.advanceTimersByTimeAsync(60000);
      expect(read).toHaveBeenCalledWith({ tuNgay: "2026-12-29", denNgay: "2027-03-28" });
      expect(read).toHaveBeenCalledTimes(4);
      expect(catalogApi.getBookingOptions).toHaveBeenCalledWith({ ngay: "2026-12-29" });
      expect(stay).toHaveBeenCalled();
      board.unmount();
      board = null;
      expect(vi.getTimerCount()).toBe(0);
    });

    it("AC17 clears rows immediately, discards old reads on permission loss", async () => {
      await start([reg]);
      expect(cell().text()).toContain("Chờ duyệt");
      const late = Promise.withResolvers();
      read.mockReturnValueOnce(late.promise);
      await click("nav-today");
      useAuthStore().user = { ...user, maNhanVien: 4, quyen: [] };
      await flushPromises();
      expect(byId("staff-week-grid").exists()).toBe(false);
      late.resolve(ok([approved]));
      await flushPromises();
      expect(board.text()).not.toContain("Đã chốt");
    });

    it("AC17 ignores a late command after switching accounts", async () => {
      const late = Promise.withResolvers();
      register.mockReturnValueOnce(late.promise);
      await start();
      await click("cell-2027-01-04-1");
      useAuthStore().user = { ...user, maNhanVien: 4 };
      await flushPromises();
      late.resolve(ok(reg));
      await flushPromises();
      expect(cell().text()).toContain("+ Đăng ký");
      expect(board.text()).not.toContain("Đã đăng ký");
    });

    it("AC17 drops uncertain request before another account sends", async () => {
      register.mockRejectedValueOnce(failure);
      await start();
      await click("cell-2027-01-04-1");
      expect(byId("command-retry").exists()).toBe(true);
      useAuthStore().user = { ...user, maNhanVien: 4 };
      await flushPromises();
      expect(byId("command-retry").exists()).toBe(false);
      register.mockResolvedValue(ok({ ...reg, maNhanVien: 4, maCa: 2 }));
      await click("cell-2027-01-04-2");
      expect(register.mock.calls[1][0]).toEqual({ ngay: day, maCa: 2, requestId: expect.any(String) });
      expect(register.mock.calls[1][0].requestId).not.toBe(register.mock.calls[0][0].requestId);
    });
  });

  describe("Manager schedule", () => {
    const today = "2026-12-28";
    const rights = ["SCHEDULE_REGISTER", "SCHEDULE_APPROVE", "SYSTEM_CONFIG"];
    const account = { maNhanVien: 1, vaiTro: "ADMIN", dangHoatDong: true, quyen: rights };
    const reg = { maDangKy: 11, maNhanVien: 2, tenNhanVien: "Lan", ngay: today, maCa: 1, trangThai: "PENDING", lyDoDieuChuyen: null, soPetDuocGan: 0 };
    const approved = { ...reg, trangThai: "APPROVED", soPetDuocGan: 2 };
    const slot = { ngay: today, maCa: 1, moNhanKhach: true, slotDaDat: 3, phutDaGiu: 60 };
    const ok = data => ({ success: true, data });
    const fail = { success: false, message: "Lỗi đọc" };
    const read = scheduleApi.getWorkSchedule;
    const decide = scheduleApi.decideShiftRegistration;
    const transfer = scheduleApi.transferShiftRegistration;
    const cancel = scheduleApi.cancelShiftRegistration;
    const within = (list, q) => list.filter(r => r.ngay >= q.tuNgay && r.ngay <= q.denNgay);
    let board, rows, slots, media, resize, readError;
    const byId = id => board.find('[data-testid="' + id + '"]');
    async function click(id) {
      await byId(id).trigger("click");
      await flushPromises();
    }
    async function esc() {
      document.dispatchEvent(new KeyboardEvent("keydown", { key: "Escape", code: "Escape", bubbles: true }));
      await flushPromises();
    }
    async function start({ narrow = false, grants = rights, real = false } = {}) {
      media.matches = narrow;
      useAuthStore().user = { ...account, quyen: grants };
      board = mount(LiveScheduleWorkspace, { props: { admin: true }, attachTo: document.body,
        global: { plugins: [pinia, PrimeVue], stubs: real ? { transition: false } : { Dialog: dialogStub } } });
      await flushPromises();
    }
    beforeEach(() => {
      vi.useFakeTimers({ toFake: ["Date"] });
      vi.setSystemTime(new Date("2026-12-28T03:00:00Z"));
      media = { matches: false, addEventListener: (_, fn) => { resize = fn; }, removeEventListener: vi.fn() };
      vi.stubGlobal("matchMedia", () => media);
      rows = [reg];
      slots = [slot];
      readError = "";
      catalogApi.getStayAvailability.mockResolvedValue(ok([]));
      scheduleApi.listShiftWindows.mockResolvedValue(ok([{
        maDot: 1, tuNgay: today, denNgay: "2027-01-03", moAt: "2026-12-10T00:00:00Z", dongAt: "2026-12-20T00:00:00Z",
      }]));
      read.mockImplementation(async q => q.denNgay === readError ? fail : ok(within(rows, q)));
      getSlots.mockImplementation(async q => ok(within(slots, q)));
    });
    afterEach(() => {
      board?.unmount();
      board = null;
      vi.unstubAllGlobals();
    });

    it("keeps the current roster until the next period has loaded", async () => {
      await start();
      const late = Promise.withResolvers();
      read.mockReturnValueOnce(late.promise);
      await click("nav-next-period");
      const roster = board.findComponent({ name: "AdminRosterMatrix" });
      expect(roster.props()).toMatchObject({ selectedDay: today, locked: true });
      expect(roster.props("days")[0]).toBe(today);
      late.resolve(ok([]));
      await flushPromises();
      expect(roster.props()).toMatchObject({ selectedDay: addDays(today, 7), locked: false });
      expect(roster.props("days")[0]).toBe(addDays(today, 7));
    });

    it("AC1 AC3 opens both ranges without stealing focus, counts across weeks and filters", async () => {
      rows = [0, 1, 2, 3, 21].map((n, i) => ({ ...reg, ngay: addDays(today, n), maDangKy: 11 + i }));
      slots.push({ ...slot, ngay: "2027-01-05" });
      const focus = document.activeElement;
      await start();
      expect(document.activeElement).toBe(focus);
      for (const fn of [read, getSlots]) {
        expect(fn).toHaveBeenCalledTimes(2);
        expect(fn).toHaveBeenCalledWith({ tuNgay: today, denNgay: "2027-01-03" });
      }
      expect(read).toHaveBeenCalledWith({ tuNgay: today, denNgay: "2027-03-27" });
      expect(getSlots).toHaveBeenCalledWith({ tuNgay: today, denNgay: "2027-01-27" });
      expect(byId("approve-15").exists()).toBe(true);
      await click("filter-shift-2");
      const strip = byId("alert-strip").text();
      expect(strip).toContain("5 yêu cầu chờ duyệt");
      expect(strip).toContain("2 ca có khách nhưng chưa ai được duyệt");
      expect(strip).toContain("Xem và duyệt");
      await click("nav-next-period");
      await click("show-uncovered");
      expect(byId("filter-shift-all").attributes("aria-pressed")).toBe("true");
      expect(byId("roster-count-2026-12-28-1").text()).toContain("Thiếu");
      expect(board.findComponent({ name: "AdminRosterMatrix" }).props("selectedDay")).toBe(today);
    });

    it.each([true, false])("empty queue with rejected rows %s", async hasRejected => {
      rows = hasRejected ? [{ ...reg, trangThai: "REJECTED" }] : [];
      await start();
      expect(board.text().match(/Không có yêu cầu chờ duyệt/g)).toHaveLength(1);
      expect(byId("pane-title").text()).toBe("Chờ duyệt (0)");
      expect(byId("open-queue").exists()).toBe(hasRejected);
      if (hasRejected) {
        expect(byId("open-queue").text()).toContain("Xem yêu cầu đã từ chối");
        await click("open-queue");
        expect(byId("rejected-list").text()).toContain("Đã từ chối (1)");
      }
    });

    it.each(["SCHEDULE_REGISTER", "SCHEDULE_APPROVE"])("AC9 missing %s", async grant => {
      await start({ grants: rights.filter(g => g !== grant) });
      if (grant === "SCHEDULE_REGISTER") {
        expect(read).not.toHaveBeenCalled();
        expect(board.text()).toContain("Tài khoản chưa được cấp quyền xem lịch");
      } else {
        expect(board.find("table").exists()).toBe(true);
        expect(board.find("aside").exists()).toBe(false);
        expect(byId("alert-strip").exists()).toBe(false);
        expect(byId("toggle-window-form").exists()).toBe(false);
      }
    });

    it.each(["no grant", "reject", "failure"])("AC9 one unknown demand notice on %s", async mode => {
      if (mode === "reject") getSlots.mockRejectedValue(fail);
      if (mode === "failure") getSlots.mockResolvedValue(fail);
      await start({ grants: mode === "no grant" ? rights.slice(0, 2) : rights });
      if (mode === "no grant") expect(getSlots).not.toHaveBeenCalled();
      expect(board.text().match(/Chưa kiểm tra được tình trạng đặt khách/g)).toHaveLength(1);
      expect(board.text()).not.toMatch(/Thiếu|đủ/);
      expect(byId("roster-shift-11").exists()).toBe(true);
    });

    it("failed shift metadata preserves queue without coverage claims", async () => {
      catalogApi.getBookingOptions.mockRejectedValue(fail);
      await start();
      expect(board.text()).toContain("Chưa tải được giờ ca");
      expect(byId("approve-11").exists()).toBe(true);
      expect(board.text()).not.toContain("Thiếu");
    });

    it.each(["2027-01-03", "2027-03-27"])("independent errors for range ending %s", async end => {
      readError = end;
      await start();
      if (end === "2027-03-27") {
        expect(byId("alert-strip").text()).not.toMatch(/\d/);
        expect(board.text()).toContain("Chưa tải được danh sách chờ duyệt");
        expect(byId("roster-count-2026-12-28-1").text()).toContain("Thiếu");
      } else {
        expect(board.find("table").exists()).toBe(false);
        expect(byId("alert-strip").text()).toContain("1 yêu cầu chờ duyệt");
        expect(byId("approve-11").exists()).toBe(true);
      }
    });

    it("narrow starts closed", async () => {
      await start({ narrow: true });
      expect(byId("pane-title").exists()).toBe(false);
      expect(byId("strip-2026-12-28").exists()).toBe(true);
    });

    it("shrinks 14 days without reloading, resets selected day and advances 7", async () => {
      slots = [{ ...slot, ngay: "2027-01-06" }];
      await start();
      await click("roster-span-14");
      expect(read).toHaveBeenLastCalledWith({ tuNgay: today, denNgay: "2027-01-10" });
      expect(read).toHaveBeenCalledTimes(3);
      await click("show-uncovered");
      expect(board.findComponent({ name: "AdminRosterMatrix" }).props("selectedDay")).toBe("2027-01-06");
      media.matches = true;
      resize(media);
      await flushPromises();
      expect(read).toHaveBeenCalledTimes(3);
      expect(byId("strip-2026-12-28").attributes("aria-pressed")).toBe("true");
      await click("nav-next-period");
      expect(read).toHaveBeenLastCalledWith({ tuNgay: "2027-01-04", denNgay: "2027-01-10" });
    });

    it("preserves reason on resize and restores focus on Escape", async () => {
      rows = [approved];
      await start();
      const opener = byId("roster-shift-11").element;
      opener.focus();
      await click("roster-shift-11");
      expect(document.activeElement).toBe(byId("pane-title").element);
      await click("open-transfer-11");
      await byId("transfer-reason").setValue("Đang gõ");
      media.matches = true;
      resize(media);
      await flushPromises();
      expect(byId("transfer-reason").element.value).toBe("Đang gõ");
      await esc();
      expect(byId("pane-title").exists()).toBe(false);
      expect(document.activeElement).toBe(byId("roster-shift-11").element);
    });

    it("AC17 closes pane on account change", async () => {
      await start();
      await click("roster-shift-11");
      useAuthStore().user = { ...account, maNhanVien: 5, quyen: [] };
      await flushPromises();
      expect(byId("pane-title").exists()).toBe(false);
      expect(board.text()).not.toContain("Lan");
    });

    function dto(row) {
      const { maDangKy, maNhanVien, ngay, maCa, trangThai } = row;
      return { maDangKy, maNhanVien, ngay, maCa, trangThai, tenNhanVien: null, lyDoDieuChuyen: null };
    }
    function respondToDecision() {
      decide.mockImplementation(async ({ maDangKy, quyetDinh }) => {
        const changed = { ...rows.find(r => r.maDangKy === maDangKy),
          trangThai: quyetDinh === "APPROVE" ? "APPROVED" : "REJECTED" };
        rows = rows.map(r => r.maDangKy === maDangKy ? changed : r);
        return ok(dto(changed));
      });
    }

    it("AC1 AC8 approves after deadline, focuses next item then heading", async () => {
      rows = [11, 12, 13].map(id => ({ ...reg, maDangKy: id, maNhanVien: id }));
      respondToDecision();
      await start();
      await click("approve-11");
      expect(decide).toHaveBeenCalledExactlyOnceWith({ maDangKy: 11, quyetDinh: "APPROVE", requestId: expect.any(String) });
      expect(board.get('[role="status"]').text()).toBe("Đã duyệt ca sáng 28/12 của Lan");
      expect(byId("approve-11").exists()).toBe(false);
      expect(board.get("table").text()).toContain("Lan");
      expect(board.text()).not.toMatch(/Thiếu|chưa ai được duyệt|đủ/);
      expect(document.activeElement).toBe(byId("approve-12").element);
      await click("approve-12");
      await click("approve-13");
      expect(document.activeElement).toBe(byId("pane-title").element);
    });

    it("keeps local approval, name and assigned count if refresh fails", async () => {
      rows = [{ ...reg, soPetDuocGan: 2 }];
      respondToDecision();
      await start();
      read.mockRejectedValue(fail);
      await click("approve-11");
      expect(byId("approve-11").exists()).toBe(false);
      expect(byId("roster-shift-11").text()).toContain("2 bé");
      expect(board.get("table").text()).toContain("Lan");
      expect(byId("roster-count-2026-12-28-1").text()).toContain("Sáng 1");
    });

    it("keeps the open dialog and typed reason when the same session is verified again", async () => {
      await start();
      await click("reject-11");
      await board.get("textarea").setValue("Trùng lịch");
      const reads = read.mock.calls.length;
      useAuthStore().user = { ...account, quyen: [...account.quyen] };
      await flushPromises();
      expect(board.find("textarea").exists()).toBe(true);
      expect(board.get("textarea").element.value).toBe("Trùng lịch");
      expect(read).toHaveBeenCalledTimes(reads);
    });

    it("AC2 AC15 validates rejection then trims and moves to rejected", async () => {
      respondToDecision();
      await start();
      await click("reject-11");
      await board.get('form button[type="button"]').trigger("click");
      expect(decide).not.toHaveBeenCalled();
      await click("reject-11");
      const form = board.get("form");
      expect(form.text()).toContain("Nếu từ chối, nhân viên không thể đăng ký lại ca này.");
      for (const value of ["", "   ", "a".repeat(1001)]) {
        await form.get("textarea").setValue(value);
        await form.trigger("submit");
        expect(decide).not.toHaveBeenCalled();
      }
      await form.get("textarea").setValue("  Đủ người  ");
      await form.trigger("submit");
      await flushPromises();
      expect(decide).toHaveBeenCalledExactlyOnceWith({ maDangKy: 11, quyetDinh: "REJECT", lyDo: "Đủ người", requestId: expect.any(String) });
      expect(byId("rejected-list").text()).toContain("Đã từ chối (1)");
      expect(byId("approve-11").exists()).toBe(false);
    });

    it.each(["only", "others", "unknown"])("cancellation warning and capacity refusal: %s", async mode => {
      rows = [approved];
      if (mode === "others") rows.push({ ...approved, maDangKy: 12, maNhanVien: 3 });
      if (mode === "unknown") getSlots.mockResolvedValue(fail);
      cancel.mockRejectedValue({ ...fail, errorCode: "CAPACITY_EXCEEDED", message: "Không thể hủy ca này" });
      await start();
      await click("roster-shift-11");
      await click("cancel-shift-11");
      expect(board.get("form").text().includes("Ca này đã có khách và chỉ có một người được duyệt.")).toBe(mode === "only");
      await board.get("form").trigger("submit");
      await flushPromises();
      expect(byId("roster-shift-11").exists()).toBe(true);
      expect(board.get("aside [role=alert]").text()).toContain("Không thể hủy ca này");
      expect(board.find("form").exists()).toBe(false);
    });

    it.each([true, false])("transfer preserves draft on failure, clears old count on success %s", async success => {
      rows = [approved];
      await start();
      await click("roster-shift-11");
      await click("open-transfer-11");
      await board.get("select").setValue("2");
      await byId("transfer-reason").setValue(" Bận học ");
      if (success) {
        transfer.mockResolvedValue(ok({ ...dto(approved), maCa: 2, lyDoDieuChuyen: "Bận học" }));
        read.mockResolvedValue(fail);
      } else transfer.mockRejectedValue({ ...fail, errorCode: "INVALID_TRANSITION" });
      await byId("transfer-shift-form").trigger("submit");
      await flushPromises();
      expect(transfer).toHaveBeenCalledExactlyOnceWith({ maDangKy: 11, maCa: 2, ngay: today, lyDo: "Bận học", requestId: expect.any(String) });
      if (success) {
        expect(byId("pane-title").exists()).toBe(false);
        expect(byId("roster-shift-11").text()).toContain("Chiều");
        expect(byId("roster-shift-11").text()).not.toContain("2 bé");
        expect(byId("roster-count-2026-12-28-1").text()).toContain("Thiếu");
      } else {
        expect(byId("transfer-reason").element.value).toBe(" Bận học ");
        expect(byId("roster-shift-11").text()).toContain("Sáng");
      }
    });

    it.each(["INVALID_TRANSITION", "NOT_FOUND"])("AC12 %s refreshes both and retains only server error", async errorCode => {
      await start();
      if (errorCode === "NOT_FOUND") rows = [];
      decide.mockRejectedValue({ ...fail, errorCode, message: "Ca đã thay đổi" });
      await click("approve-11");
      expect(read).toHaveBeenCalledTimes(4);
      expect(getSlots).toHaveBeenCalledTimes(4);
      expect(board.get("aside [role=alert]").text()).toBe("Ca đã thay đổi");
      expect(board.text()).not.toContain("Đã duyệt");
      expect(byId("reject-11").exists()).toBe(errorCode !== "NOT_FOUND");
      if (errorCode !== "NOT_FOUND") expect(byId("reject-11").element.disabled).toBe(false);
    });

    it("AC11 prevents another action and reuses the same request ID", async () => {
      respondToDecision();
      decide.mockRejectedValueOnce(fail);
      await start();
      await click("approve-11");
      expect(byId("reject-11").element.disabled).toBe(true);
      await click("command-retry");
      expect(decide).toHaveBeenCalledTimes(2);
      expect(decide.mock.calls[1]).toEqual(decide.mock.calls[0]);
    });

    it.each([false, true])("AC2 nested Escape, lock and focus in narrow=%s", async narrow => {
      const pending = Promise.withResolvers();
      decide.mockReturnValueOnce(pending.promise);
      rows.push({ ...reg, maDangKy: 12, maNhanVien: 3 });
      await start({ narrow, real: true });
      await click("open-queue");
      const element = id => document.querySelector('[data-testid="' + id + '"]');
      const press = async id => { element(id).click(); await flushPromises(); };
      await press("reject-11");
      expect(document.querySelector("textarea")).toBeTruthy();
      await esc();
      expect(document.querySelector("textarea")).toBeNull();
      expect(element("pane-title")).toBeTruthy();
      expect(decide).not.toHaveBeenCalled();
      await press("approve-11");
      await esc();
      for (const id of ["close-pane", "roster-shift-12", "nav-next-period", "nav-today", "toggle-window-form", ...(narrow ? [] : ["roster-span-14"])]) {
        expect(element(id).disabled).toBe(true);
        await press(id);
      }
      expect(element("pane-title").textContent).toContain("Chờ duyệt");
      expect(read).toHaveBeenCalledTimes(2);
      rows = [approved];
      pending.resolve(ok(dto(approved)));
      await flushPromises();
    });

    it("AC17 closes the reason dialog as permissions change", async () => {
      await start();
      await click("reject-11");
      expect(board.find("textarea").exists()).toBe(true);
      useAuthStore().user = { ...account, quyen: ["SCHEDULE_REGISTER"] };
      await flushPromises();
      expect(board.find("textarea").exists()).toBe(false);
      expect(byId("pane-title").exists()).toBe(false);
    });

    it("opens a window in Vietnam time, reloads and closes", async () => {
      await start();
      await click("toggle-window-form");
      const window = { maDot: 2, tuNgay: "2027-01-04", denNgay: "2027-01-10",
        moAt: today + "T08:00:00+07:00", dongAt: "2027-01-02T18:00:00+07:00" };
      scheduleApi.createShiftWindow.mockResolvedValue(ok(window));
      scheduleApi.listShiftWindows.mockResolvedValue(ok([window]));
      await byId("shift-window-form").trigger("submit");
      await flushPromises();
      expect(scheduleApi.createShiftWindow).toHaveBeenCalledWith(expect.objectContaining({ moAt: window.moAt, dongAt: window.dongAt }));
      expect(scheduleApi.listShiftWindows).toHaveBeenCalledTimes(2);
      expect(byId("pane-title").exists()).toBe(false);
      expect(byId("window-lines").text()).toContain("04/01–10/01");
    });

    it("AC14 ignores late show-uncovered navigation after moving to a newer week", async () => {
      slots = [{ ...slot, ngay: "2027-01-06" }];
      await start({ narrow: true });
      const late = Promise.withResolvers();
      read.mockReturnValueOnce(late.promise);
      await click("show-uncovered");
      await click("nav-next-period");
      late.resolve(ok([]));
      await flushPromises();
      expect(byId("strip-2027-01-11").attributes("aria-pressed")).toBe("true");
      expect(board.get(".mobile-roster").text()).toContain("Ca Sáng");
    });

    it("does not declare an empty queue or closed registration during slow reads", async () => {
      const future = Promise.withResolvers();
      const periods = Promise.withResolvers();
      read.mockImplementation(async q => q.denNgay === "2027-03-27" ? future.promise : ok(rows));
      scheduleApi.listShiftWindows.mockReturnValueOnce(periods.promise);
      await start();
      expect(byId("roster-shift-11").exists()).toBe(true);
      expect(board.text()).not.toMatch(/Không có yêu cầu chờ duyệt|Chờ duyệt \(0\)|Hiện chưa mở đăng ký ca/);
      future.resolve(ok([]));
      await flushPromises();
      expect(board.text()).toContain("Không có yêu cầu chờ duyệt");
      expect(board.text()).not.toContain("Hiện chưa mở đăng ký ca");
      periods.resolve(ok([]));
      await flushPromises();
      expect(board.text()).toContain("Hiện chưa mở đăng ký ca");
    });

    it.each([false, true])("AC2 Escape in rejection returns to the same shift detail, narrow=%s", async narrow => {
      await start({ narrow, real: true });
      await click("roster-shift-11");
      document.querySelector('[data-testid="reject-11"]').click();
      await flushPromises();
      expect(document.querySelector("textarea")).toBeTruthy();
      await esc();
      expect(document.querySelector("textarea")).toBeNull();
      const panel = document.querySelector(".schedule-pane");
      expect(panel.textContent).toContain("Chi tiết ca");
      expect(panel.textContent).toContain("Lan");
      expect(panel.querySelector('[data-testid="approve-11"]')).toBeTruthy();
      expect(decide).not.toHaveBeenCalled();
    });

  });
});
