// @vitest-environment jsdom
import { it, expect, vi, beforeEach, describe, afterEach } from "vitest";
import { addDays, localDate } from "../../src/utils/dates";
import { mount, flushPromises } from "@vue/test-utils";
import { createPinia } from "pinia";
import { useAuthStore } from "../../src/stores/auth";
import Overview from "../../src/components/dashboard/OverviewWorkspace.vue";
const flags = vi.hoisted(() => ({ mock: true }));
const api = vi.hoisted(() => ({
  workspace: vi.fn(), care: vi.fn(), finance: vi.fn(), schedule: vi.fn(),
  revenue: vi.fn(), roster: vi.fn(), options: vi.fn(),
}));
vi.mock("../../src/services/api/httpClient", async importOriginal => ({
  ...await importOriginal(),
  get IS_MOCK_ENABLED() { return flags.mock; },
}));
vi.mock("../../src/services/api/reportService", () => ({ reportService: { getRevenue: api.revenue } }));
vi.mock("../../src/services/api/catalogService", () => ({ catalogService: { getBookingOptions: api.options } }));
vi.mock("../../src/services/api/bookingService", () => ({ bookingService: { getWorkspace: api.workspace, listCareTasks: api.care } }));
vi.mock("../../src/services/api/financeService", () => ({ financeService: { getFinance: api.finance } }));
vi.mock("../../src/services/api/scheduleService", () => ({ scheduleService: { getSchedule: api.schedule, getWorkSchedule: api.roster } }));
beforeEach(() => {
  vi.clearAllMocks();
  api.workspace.mockResolvedValue({ data: { bookings: [] } });
  api.finance.mockResolvedValue({ data: { ledger: [], requests: [] } });
  api.schedule.mockResolvedValue({ data: { assignments: [], periods: [], shifts: [] } });
});
function render(user) {
  const pinia = createPinia();
  useAuthStore(pinia).$patch({ user, sessionStatus: "ready" });
  return mount(Overview, { global: { plugins: [pinia], stubs: { RouterLink: { props: ["to"], template: '<a :href="to"><slot /></a>' } } } });
}
it("never loads finance or shows financial widgets for Spa staff", async () => {
  const w = render({ id: 3, vaiTro: "STAFF", workGroup: "SPA" });
  await flushPromises();
  expect(api.finance).not.toHaveBeenCalled();
  expect(w.text()).not.toContain("Thu ròng");
  expect(w.text()).not.toContain("Yêu cầu đang mở");
  expect(w.text()).toContain("Pet được phân công");
  w.unmount();
});
it("shows unavailable revenue rather than zero when finance fails", async () => {
  api.finance.mockRejectedValue(new Error("Không kết nối được"));
  const w = render({ id: 1, vaiTro: "ADMIN" });
  await flushPromises();
  expect(w.text()).toContain("Tài chính: Không kết nối được");
  const revenue = w.findAll("article").find(x => x.text().includes("Thu ròng"));
  expect(revenue.text()).toContain("—");
  expect(revenue.text()).not.toContain("0 ₫");
  w.unmount();
});
it("keeps permanent reviews out of the actionable request queue", async () => {
  api.finance.mockResolvedValue({ data: { ledger: [], requests: [
    { id: "review", type: "REVIEW", status: "PENDING", trackingCode: "REVIEW-ONLY" },
    { id: "addon", type: "ADDON", status: "PENDING", trackingCode: "ADDON-OPEN" },
  ] } });
  const w = render({ id: 1, vaiTro: "ADMIN" });
  await flushPromises();
  expect(w.text()).not.toContain("REVIEW-ONLY");
  expect(w.text()).toContain("ADDON-OPEN");
  expect(w.findAll("a").find(link => link.text().includes("ADDON-OPEN")).attributes("href")).toBe("/admin/bookings");
  w.unmount();
});

describe("live overview", () => {
  let w;
  const admin = { maNhanVien: 1, vaiTro: "ADMIN", quyen: ["REPORT_READ"] };
  const staff = { maNhanVien: 3, vaiTro: "STAFF", quyen: ["SCHEDULE_REGISTER"] };
  const otherDay = localDate() === "2026-12-20" ? "2026-12-19" : "2026-12-20";
  const net = () => w.findAll("article").find(card => card.text().includes("Thu ròng")).text();
  const report = thucThu => ({ data: { tongQuan: { thucThu, hoanCoc: 120000 } } });
  const selectDay = day => w.get('input[type="date"]').setValue(day);
  beforeEach(() => {
    flags.mock = false;
    api.revenue.mockReset().mockResolvedValue(report(500000));
    api.roster.mockResolvedValue({ data: [] });
    api.options.mockResolvedValue({ data: { ca: [] } });
  });
  afterEach(() => {
    w.unmount();
    flags.mock = true;
  });

  it("uses the selected day's net receipts and hides demo panels", async () => {
    w = render(admin);
    await flushPromises();
    expect(api.revenue).toHaveBeenCalledWith({ tuNgay: localDate(), denNgay: localDate(), nhom: "ngay" });
    expect(net()).toContain("380.000");
    expect(api.finance).not.toHaveBeenCalled();
    expect(w.text()).not.toMatch(/Yêu cầu đang mở|Ca làm trong ngày|READY/);
    expect(w.get('a[href="/admin/reports?tab=revenue"]').text()).toContain("Báo cáo doanh thu");
    api.revenue.mockResolvedValueOnce(report(720000));
    await selectDay(otherDay);
    await flushPromises();
    expect(api.revenue).toHaveBeenLastCalledWith({ tuNgay: otherDay, denNgay: otherDay, nhom: "ngay" });
    expect(net()).toContain("600.000");
  });

  it.each(["success", "failure"])("ignores a late %s from the previous day", async outcome => {
    let finish;
    api.revenue.mockReturnValueOnce(new Promise((resolve, reject) => {
      finish = () => outcome === "success" ? resolve(report(900000)) : reject(new Error("Ngày cũ"));
    }));
    w = render(admin);
    await selectDay(otherDay);
    await flushPromises();
    expect(net()).toContain("380.000");
    finish();
    await flushPromises();
    expect(net()).toContain("380.000");
    expect(w.find('[role="alert"]').exists()).toBe(false);
  });

  it("clears previous revenue on failure", async () => {
    w = render(admin);
    await flushPromises();
    api.revenue.mockRejectedValueOnce(new Error("Lỗi báo cáo"));
    await selectDay(otherDay);
    await flushPromises();
    expect(net()).toContain("—");
    expect(net()).not.toContain("0 ₫");
    expect(w.text()).toContain("Lỗi báo cáo");
  });

  it("skips reports without REPORT_READ", async () => {
    w = render({ ...admin, quyen: [] });
    await flushPromises();
    expect(net()).toContain("—");
    expect(api.revenue).not.toHaveBeenCalled();
    expect(api.finance).not.toHaveBeenCalled();
    expect(w.text()).not.toMatch(/Thống kê tài chính|Báo cáo doanh thu/);
    expect(w.find('[role="alert"]').exists()).toBe(false);
  });

  it("lists only my approved shifts with name and time", async () => {
    const row = { maDangKy: 1, maNhanVien: 3, ngay: localDate(), maCa: 7, trangThai: "APPROVED" };
    api.roster.mockResolvedValueOnce({ data: [
      row, { ...row, maDangKy: 2, trangThai: "PENDING" }, { ...row, maDangKy: 3, maNhanVien: 4 },
    ] });
    api.options.mockResolvedValueOnce({ data: { ca: [
      { maCa: 7, tenCa: "Ca Sáng", gioBatDau: "08:00:00", gioKetThuc: "12:00:00" },
    ] } });
    w = render(staff);
    await flushPromises();
    expect(api.schedule).not.toHaveBeenCalled();
    expect(w.text().match(/Ca Sáng/g)).toHaveLength(1);
    expect(w.text()).toContain("08:00–12:00");
    expect(w.text()).not.toContain("READY");
  });

  it("keeps past shifts when the shift catalog fails", async () => {
    api.options.mockRejectedValue(new Error("Thiếu giờ"));
    w = render(staff);
    await flushPromises();
    const ngay = otherDay;
    api.roster.mockResolvedValueOnce({ data: [{ maDangKy: 2, maNhanVien: 3, ngay, maCa: 8, trangThai: "APPROVED" }] });
    await selectDay(ngay);
    await flushPromises();
    expect(api.roster).toHaveBeenLastCalledWith({ tuNgay: ngay, denNgay: ngay });
    expect(api.options).toHaveBeenCalledExactlyOnceWith({ ngay: localDate() });
    expect(w.get("li").text()).toBe("Ca 8");
  });

  it("hides shifts and their shortcut without SCHEDULE_SELF", async () => {
    w = render({ ...staff, quyen: ["BOOKING_READ"] });
    await flushPromises();
    expect(api.roster).not.toHaveBeenCalled();
    expect(api.options).not.toHaveBeenCalled();
    expect(api.schedule).not.toHaveBeenCalled();
    expect(w.text()).not.toMatch(/Ca làm trong ngày|Lịch làm việc của bạn/);
    expect(w.find('[role="alert"]').exists()).toBe(false);
  });

  const card = label => w.findAll("article").find(x => x.text().includes(label)).get("p.text-3xl").text();
  const livePet = trangThai => ({ trangThai, trangThaiChamSoc: trangThai, checkedIn: trangThai !== "NOT_ARRIVED" });
  const live = (maDon, trangThai, date, pets = [], hour = "08") => ({
    id: maDon, maDon, trangThai, date, trackingCode: `CODE${maDon}`, batDauDuKien: `${date}T${hour}:00:00+07:00`,
    khachHang: { tenKhachHang: `Khách ${maDon}` }, thuCung: pets, chiTietDonList: pets,
  });
  // Like the real API: one state per call (PENDING when omitted), filtered by reception date, paged.
  function serveBookings(rows, pageSize = 100) {
    api.workspace.mockImplementation(async ({ trangThai = "PENDING", tuNgay, denNgay, trang = 1 } = {}) => {
      const match = rows.filter(b => b.trangThai === trangThai && (!tuNgay || b.date >= tuNgay) && (!denNgay || b.date <= denNgay));
      return { data: { bookings: match.slice((trang - 1) * pageSize, trang * pageSize), trang, kichThuocTrang: pageSize, tongSo: match.length } };
    });
  }

  it("counts every booking state for the day, not only pending ones", async () => {
    const day = localDate();
    serveBookings([
      live(1, "PENDING", addDays(day, 3)), live(2, "CONFIRMED", day, [livePet("NOT_ARRIVED")]),
      live(3, "IN_PROGRESS", day, [livePet("IN_PROGRESS")]), live(4, "IN_PROGRESS", addDays(day, -1), [livePet("IN_PROGRESS")]),
      live(5, "IN_PROGRESS", day, [livePet("READY")]), live(6, "COMPLETED", day), live(7, "CANCELLED", day),
    ], 1);
    w = render(admin);
    await flushPromises();
    expect(card("Lịch nhận trong ngày")).toBe("4");
    expect(card("Đơn chờ duyệt")).toBe("1");
    expect(card("Pet đang chăm sóc")).toBe("2");
    expect(w.findAll(".overview-queue-link").map(x => x.get("strong").text())).toEqual(["1", "1"]);
  });

  it("reloads arrivals for the selected day and lists them by start time", async () => {
    serveBookings([
      live(1, "COMPLETED", otherDay, [], "13"), live(2, "COMPLETED", otherDay, [], "08"),
    ]);
    w = render(admin);
    await selectDay(otherDay);
    await flushPromises();
    expect(card("Lịch nhận trong ngày")).toBe("2");
    expect(w.findAll("ul.divide-y li").map(x => x.text())).toEqual([expect.stringMatching(/^08:00\s*Khách 2/), expect.stringMatching(/^13:00\s*Khách 1/)]);
    expect(w.text()).not.toContain("Ca undefined");
  });

  it("shows a load failure instead of partial counts", async () => {
    api.workspace.mockImplementation(async ({ trangThai } = {}) => {
      if (trangThai === "IN_PROGRESS") throw new Error("Mất kết nối");
      return { data: { bookings: [], tongSo: 0 } };
    });
    w = render(admin);
    await flushPromises();
    expect(w.get('[role="alert"]').text()).toContain("Lịch hẹn: Mất kết nối");
    expect(card("Lịch nhận trong ngày")).toBe("—");
  });

  it("reads a technician's own care tasks without calling the booking list", async () => {
    const task = (maChiTietDon, trangThai) => ({
      maChiTietDon, trangThai, tenThuCung: `Bé ${maChiTietDon}`, tenCa: "Ca Chiều", dichVu: [{ tenDichVu: "Tắm sấy" }],
    });
    const rows = [task(1, "WAITING"), task(2, "IN_PROGRESS"), task(3, "READY")];
    api.care.mockImplementation(async ({ trang }) => ({ data: { items: rows.slice(trang - 1, trang), trang, kichThuocTrang: 1, tongSo: 3 } }));
    w = render({ ...staff, quyen: ["CARE_UPDATE"] });
    await flushPromises();
    expect(api.workspace).not.toHaveBeenCalled();
    expect(card("Pet được phân công")).toBe("3");
    expect(card("Chờ bạn bắt đầu")).toBe("1");
    expect(card("Đang chăm sóc")).toBe("1");
    expect(w.text()).toContain("Bé 1");
    expect(w.text()).toContain("Tắm sấy · Ca Chiều");
  });
});
