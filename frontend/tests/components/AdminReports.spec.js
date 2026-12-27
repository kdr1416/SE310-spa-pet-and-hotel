// @vitest-environment jsdom
import { flushPromises, mount } from "@vue/test-utils";
import { createPinia, setActivePinia } from "pinia";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { useAuthStore } from "../../src/stores/auth";
import { formatCurrency } from "../../src/utils/formatters";
import AdminReportsView from "../../src/views/admin/AdminReportsView.vue";
import AdminFinanceView from "../../src/views/admin/AdminFinanceView.vue";

const getRevenue = vi.hoisted(() => vi.fn());
const getOperations = vi.hoisted(() => vi.fn());
const getStaffKpi = vi.hoisted(() => vi.fn());
const getCustomers = vi.hoisted(() => vi.fn());
const downloadCsvMock = vi.hoisted(() => vi.fn());
const routeState = vi.hoisted(() => ({ query: {} }));

vi.mock("vue-router", async (importOriginal) => {
  const actual = await importOriginal();
  return { ...actual, useRoute: () => routeState };
});

vi.mock("../../src/services/api/reportService", () => ({
  reportService: { getRevenue, getOperations, getStaffKpi, getCustomers },
}));

vi.mock("../../src/services/api/financeService", () => ({
  financeService: {
    getFinance: vi.fn().mockResolvedValue({
      success: true,
      data: { catalog: { services: [], combos: [], rooms: [] }, bookings: [], requests: [], surchargeRules: [] },
    }),
  },
}));

vi.mock("../../src/services/api/bookingService", () => ({
  bookingService: {
    listAdminReviews: vi.fn().mockResolvedValue({ success: true, data: { items: [], trang: 1, kichThuocTrang: 20, tongSo: 0 } }),
  },
}));

vi.mock("../../src/utils/csv", async (importOriginal) => {
  const actual = await importOriginal();
  return {
    ...actual,
    downloadCsv: downloadCsvMock,
  };
});

vi.mock("primevue/chart", () => ({
  default: {
    name: "Chart",
    props: ["type", "data", "options"],
    template: '<div class="mock-chart" :data-chart-type="type"></div>',
  },
}));

const revenueFixture = {
  tongQuan: {
    doanhThu: 2500000,
    doanhThuTheoLoai: { spa: 1500000, hotel: 800000, phuPhi: 200000 },
    thucThu: 2300000,
    thuCoc: 500000,
    thuHoaDon: 2000000,
    hoanCoc: 200000,
    congNo: { tong: 450000, soHoaDon: 2 },
    soHoaDon: 4,
    giaTriTrungBinh: 625000,
    soSanhKyTruoc: {
      doanhThu: { giaTriKyTruoc: 2000000, phanTramThayDoi: 0.25, kyTruocTuNgay: "2026-11-28", kyTruocDenNgay: "2026-12-04", kyChuaKetThuc: true },
      thucThu: { giaTriKyTruoc: 0, phanTramThayDoi: null, kyTruocTuNgay: "2026-11-28", kyTruocDenNgay: "2026-12-04", kyChuaKetThuc: true },
      thuCoc: { giaTriKyTruoc: 400000, phanTramThayDoi: 0.25, kyTruocTuNgay: "2026-11-28", kyTruocDenNgay: "2026-12-04", kyChuaKetThuc: true },
      thuHoaDon: { giaTriKyTruoc: 1600000, phanTramThayDoi: 0.25, kyTruocTuNgay: "2026-11-28", kyTruocDenNgay: "2026-12-04", kyChuaKetThuc: true },
      hoanCoc: { giaTriKyTruoc: 100000, phanTramThayDoi: 1.0, kyTruocTuNgay: "2026-11-28", kyTruocDenNgay: "2026-12-04", kyChuaKetThuc: true },
      soHoaDon: { giaTriKyTruoc: 4, phanTramThayDoi: 0, kyTruocTuNgay: "2026-11-28", kyTruocDenNgay: "2026-12-04", kyChuaKetThuc: true },
      giaTriTrungBinh: { giaTriKyTruoc: 500000, phanTramThayDoi: 0.25, kyTruocTuNgay: "2026-11-28", kyTruocDenNgay: "2026-12-04", kyChuaKetThuc: true },
    },
  },
  chuoi: [
    {
      kyTuNgay: "2026-12-05",
      kyDenNgay: "2026-12-05",
      doanhThu: 2500000,
      doanhThuTheoLoai: { spa: 1500000, hotel: 800000, phuPhi: 200000 },
      thucThu: 2300000,
      thuCoc: 500000,
      thuHoaDon: 2000000,
      hoanCoc: 200000,
      soHoaDon: 4,
      giaTriTrungBinh: 625000,
    },
    {
      kyTuNgay: "2026-12-06",
      kyDenNgay: "2026-12-06",
      doanhThu: 0,
      doanhThuTheoLoai: { spa: 0, hotel: 0, phuPhi: 0 },
      thucThu: 0,
      thuCoc: 0,
      thuHoaDon: 0,
      hoanCoc: 0,
      soHoaDon: 0,
      giaTriTrungBinh: null,
    },
  ],
};

const operationsFixture = {
  tongQuan: {
    bookingMoi: { public: 3, quay: 2, tong: 5 },
    soBooking: 6,
    theoTrangThai: { pending: 1, confirmed: 2, inProgress: 1, completed: 1, cancelled: 1 },
    huyTheoLoai: { customerCancelled: 1, staffRejected: 2, noShow: 3, staffCancelled: 4, khac: 5 },
    tyLeNoShow: 0,
    tyLeHuy: 0.1667,
    lapDaySlot: { theoSlot: 0.5, theoPhut: 0.45 },
    soPet: { spa: 3, hotel: 2, combo: 1, khac: 0 },
    soSanhKyTruoc: {
      bookingMoi: { giaTriKyTruoc: 4, phanTramThayDoi: 0.25, kyTruocTuNgay: "2026-11-28", kyTruocDenNgay: "2026-12-04", kyChuaKetThuc: true },
      soBooking: { giaTriKyTruoc: 5, phanTramThayDoi: 0.2, kyTruocTuNgay: "2026-11-28", kyTruocDenNgay: "2026-12-04", kyChuaKetThuc: true },
      tyLeNoShow: { giaTriKyTruoc: 0, phanTramThayDoi: null, kyTruocTuNgay: "2026-11-28", kyTruocDenNgay: "2026-12-04", kyChuaKetThuc: true },
      tyLeHuy: { giaTriKyTruoc: 0.2, phanTramThayDoi: -0.1665, kyTruocTuNgay: "2026-11-28", kyTruocDenNgay: "2026-12-04", kyChuaKetThuc: true },
    },
  },
  chuoi: [
    {
      kyTuNgay: "2026-12-05",
      kyDenNgay: "2026-12-05",
      bookingMoi: { public: 3, quay: 2, tong: 5 },
      soBooking: 0,
      soNoShow: 0,
      soHuy: 0,
      soPet: { spa: 0, hotel: 0, combo: 0, khac: 7 },
      tyLeNoShow: null,
      lapDaySlot: { theoSlot: null, theoPhut: 0.3 },
    },
  ],
  heatmap: [
    { thu: 1, maCa: 1, tenCa: "Ca sáng", soPet: 2 },
    { thu: 2, maCa: 1, tenCa: "Ca sáng", soPet: 0 },
  ],
};

beforeEach(() => {
  vi.useFakeTimers({ toFake: ["Date"] });
  // 2026-12-11T18:00:00Z = 2026-12-12 01:00 VN time
  vi.setSystemTime(new Date("2026-12-11T18:00:00Z"));
  getRevenue.mockReset();
  getOperations.mockReset();
  downloadCsvMock.mockReset();
  routeState.query = {};
});

afterEach(() => vi.useRealTimers());

describe("AdminReportsView (AC7.7 & AC7.8)", () => {
  it("renders Revenue MetricCards, comparison deltas, charts with aria-label, and table with em-dash for null", async () => {
    getRevenue.mockResolvedValue({ success: true, data: revenueFixture });
    const wrapper = mount(AdminReportsView);
    await flushPromises();

    expect(getRevenue).toHaveBeenCalledWith({
      tuNgay: "2026-12-06",
      denNgay: "2026-12-12",
      nhom: "ngay",
    });

    const cards = wrapper.findAll('[data-testid="metric-card"]');
    expect(cards.length).toBe(8);
    expect(wrapper.text()).toContain("2.500.000");
    expect(wrapper.text()).toContain("Kỳ chưa kết thúc");

    // Charts have aria-label (AC7.8)
    expect(wrapper.find('[aria-label="Biểu đồ doanh thu và thực thu theo kỳ"]').exists()).toBe(true);
    expect(wrapper.find('[aria-label="Biểu đồ cơ cấu doanh thu theo loại dịch vụ"]').exists()).toBe(true);

    // Table renders em-dash for null giaTriTrungBinh (AC7.8)
    const rows = wrapper.findAll('[data-testid="revenue-table"] tbody tr');
    expect(rows.length).toBe(2);
    const secondRowCells = rows[1].findAll("td");
    expect(secondRowCells[secondRowCells.length - 1].text()).toBe("—");

    // Export CSV triggers downloadCsv
    await wrapper.get('[data-testid="export-revenue-csv"]').trigger("click");
    expect(downloadCsvMock).toHaveBeenCalledTimes(1);
    expect(downloadCsvMock.mock.calls[0][0]).toBe("bao-cao-doanh-thu.csv");
    const [, revenueColumns, revenueRows] = downloadCsvMock.mock.calls[0];
    expect(revenueColumns.map((c) => c.label)).toEqual([
      "Kỳ báo cáo",
      "Doanh thu (VND)",
      "Spa (VND)",
      "Hotel (VND)",
      "Phụ phí (VND)",
      "Thực thu (VND)",
      "Thu cọc (VND)",
      "Thu hóa đơn (VND)",
      "Hoàn cọc (VND)",
      "Số hóa đơn",
      "Giá trị trung bình (VND)",
    ]);
    expect(revenueColumns.map((c) => c.type)).toEqual([
      "string", "number", "number", "number", "number", "number", "number", "number", "number", "number", "number",
    ]);
    expect(revenueRows).toEqual(revenueFixture.chuoi);
  });

  it("explains thucThu as thu cọc + thu hóa đơn without subtracting hoàn cọc (R7.1)", async () => {
    getRevenue.mockResolvedValue({ success: true, data: revenueFixture });
    const wrapper = mount(AdminReportsView);
    await flushPromises();

    const tab = wrapper.get('[data-testid="revenue-report-tab"]');
    expect(tab.html()).not.toMatch(/\b(?:PAID|UNPAID)\b|paid_at/);
    expect(tab.html()).not.toMatch(/[−-]\s*hoàn cọc/i);
    expect(tab.text()).toMatch(/thu cọc \+ thu hóa đơn/i);
    expect(tab.html()).toContain("Thu cọc + Thu hóa đơn");
  });

  it("formats money on revenue chart axes and tooltips with formatCurrency (R7.5)", async () => {
    getRevenue.mockResolvedValue({ success: true, data: revenueFixture });
    const wrapper = mount(AdminReportsView);
    await flushPromises();

    const charts = wrapper.findAllComponents({ name: "Chart" });
    const line = charts.find((c) => c.props("type") === "line");
    const doughnut = charts.find((c) => c.props("type") === "doughnut");

    expect(line.props("options").scales.y.ticks.callback(1350000)).toBe(formatCurrency(1350000));
    expect(
      line.props("options").plugins.tooltip.callbacks.label({
        dataset: { label: "Doanh thu" },
        parsed: { y: 1350000 },
      }),
    ).toBe(`Doanh thu: ${formatCurrency(1350000)}`);
    expect(
      doughnut.props("options").plugins.tooltip.callbacks.label({ label: "Spa", parsed: 7350000 }),
    ).toBe(`Spa: ${formatCurrency(7350000)}`);
  });

  it("gives the revenue doughnut a data table and role=img on chart wrappers", async () => {
    getRevenue.mockResolvedValue({ success: true, data: revenueFixture });
    const wrapper = mount(AdminReportsView);
    await flushPromises();

    const typeRows = wrapper.findAll('[data-testid="revenue-type-table"] tbody tr');
    expect(typeRows.map((r) => r.attributes("data-testid"))).toEqual([
      "revenue-type-row-spa",
      "revenue-type-row-hotel",
      "revenue-type-row-phuPhi",
    ]);
    expect(typeRows[0].text()).toContain("1.500.000");
    expect(typeRows[1].text()).toContain("800.000");
    expect(typeRows[2].text()).toContain("200.000");

    const labelled = wrapper.findAll("[aria-label^='Biểu đồ']");
    expect(labelled.length).toBeGreaterThan(0);
    for (const el of labelled) expect(el.attributes("role")).toBe("img");
  });

  it("switches presets and calls API with exact VN tuNgay/denNgay", async () => {
    getRevenue.mockResolvedValue({ success: true, data: revenueFixture });
    const wrapper = mount(AdminReportsView);
    await flushPromises();

    await wrapper.get('[data-testid="preset-30d"]').trigger("click");
    await flushPromises();
    expect(getRevenue).toHaveBeenLastCalledWith({
      tuNgay: "2026-11-13",
      denNgay: "2026-12-12",
      nhom: "ngay",
    });

    await wrapper.get('[data-testid="preset-month"]').trigger("click");
    await flushPromises();
    expect(getRevenue).toHaveBeenLastCalledWith({
      tuNgay: "2026-12-01",
      denNgay: "2026-12-12",
      nhom: "ngay",
    });

    await wrapper.get('[data-testid="preset-quarter"]').trigger("click");
    await flushPromises();
    expect(getRevenue).toHaveBeenLastCalledWith({
      tuNgay: "2026-10-01",
      denNgay: "2026-12-12",
      nhom: "ngay",
    });
  });

  it("loads Operations tab with charts, heatmap, and em-dash for null ratios", async () => {
    getRevenue.mockResolvedValue({ success: true, data: revenueFixture });
    getOperations.mockResolvedValue({ success: true, data: operationsFixture });
    const wrapper = mount(AdminReportsView);
    await flushPromises();

    await wrapper.get('[data-testid="report-tab-operations"]').trigger("click");
    await flushPromises();

    expect(getOperations).toHaveBeenCalledWith({
      tuNgay: "2026-12-06",
      denNgay: "2026-12-12",
      nhom: "ngay",
    });

    expect(wrapper.find('[data-testid="operations-report-tab"]').exists()).toBe(true);
    expect(wrapper.find('[aria-label="Biểu đồ số pet theo nhóm dịch vụ theo kỳ"]').exists()).toBe(true);
    expect(wrapper.find('[aria-label="Biểu đồ phân bố booking theo trạng thái"]').exists()).toBe(true);
    expect(wrapper.find('[aria-label="Bản đồ nhiệt số pet theo thứ và ca làm việc"]').exists()).toBe(true);
    expect(wrapper.text()).toContain("Ca sáng");

    const opRowCells = wrapper.findAll('[data-testid="operations-table"] tbody tr td');
    expect(opRowCells[5].text()).toBe("—"); // tyLeNoShow null
    expect(opRowCells[6].text()).toBe("—"); // lapDaySlot.theoSlot null

    const operationsLabelled = wrapper.findAll("[aria-label^='Biểu đồ']");
    expect(operationsLabelled.length).toBe(2);
    for (const el of operationsLabelled) expect(el.attributes("role")).toBe("img");
  });

  it("lists every pet group, including Khác, under the Số pet phục vụ total", async () => {
    getOperations.mockResolvedValue({
      success: true,
      data: { ...operationsFixture, tongQuan: { ...operationsFixture.tongQuan, soPet: { spa: 3, hotel: 2, combo: 1, khac: 4 } } },
    });
    routeState.query = { tab: "operations" };
    const wrapper = mount(AdminReportsView);
    await flushPromises();

    const card = wrapper.findAll('[data-testid="metric-card"]').find((c) => c.text().includes("Số pet phục vụ"));
    expect(card.text()).toContain("10");
    expect(card.text()).toContain("Khác: 4");
  });

  it("marks the active date preset with aria-pressed", async () => {
    getRevenue.mockResolvedValue({ success: true, data: revenueFixture });
    const wrapper = mount(AdminReportsView);
    await flushPromises();

    expect(wrapper.get('[data-testid="preset-7d"]').attributes("aria-pressed")).toBe("true");
    expect(wrapper.get('[data-testid="preset-30d"]').attributes("aria-pressed")).toBe("false");
  });

  it("shows a data table for the status chart using B2 camelCase keys (AC7.8)", async () => {
    getRevenue.mockResolvedValue({ success: true, data: revenueFixture });
    getOperations.mockResolvedValue({ success: true, data: operationsFixture });
    const wrapper = mount(AdminReportsView);
    await flushPromises();
    await wrapper.get('[data-testid="report-tab-operations"]').trigger("click");
    await flushPromises();

    expect(wrapper.find('[aria-label="Bảng số liệu booking theo trạng thái"]').exists()).toBe(true);
    const expected = { pending: 1, confirmed: 2, inProgress: 1, completed: 1, cancelled: 1 };
    for (const [key, value] of Object.entries(expected)) {
      const row = wrapper.get(`[data-testid="status-row-${key}"]`);
      expect(row.get("td").text()).toBe(String(value));
    }
    expect(wrapper.findAll('[data-testid="status-table"] tbody tr').length).toBe(5);
  });

  it("shows cancellation breakdown including staffRejected and khac", async () => {
    getRevenue.mockResolvedValue({ success: true, data: revenueFixture });
    getOperations.mockResolvedValue({ success: true, data: operationsFixture });
    const wrapper = mount(AdminReportsView);
    await flushPromises();
    await wrapper.get('[data-testid="report-tab-operations"]').trigger("click");
    await flushPromises();

    const expected = { customerCancelled: 1, staffRejected: 2, noShow: 3, staffCancelled: 4, khac: 5 };
    for (const [key, value] of Object.entries(expected)) {
      expect(wrapper.get(`[data-testid="cancel-row-${key}"] td`).text()).toBe(String(value));
    }
  });

  it("has a Khác column and theoPhut column in the operations table and CSV", async () => {
    getRevenue.mockResolvedValue({ success: true, data: revenueFixture });
    getOperations.mockResolvedValue({ success: true, data: operationsFixture });
    const wrapper = mount(AdminReportsView);
    await flushPromises();
    await wrapper.get('[data-testid="report-tab-operations"]').trigger("click");
    await flushPromises();

    const headers = wrapper.findAll('[data-testid="operations-table"] thead th').map((h) => h.text());
    const khacIndex = headers.indexOf("Khác");
    expect(khacIndex).toBeGreaterThan(0);
    const cells = wrapper.findAll('[data-testid="operations-table"] tbody tr')[0].findAll("th, td");
    expect(cells[khacIndex].text()).toBe("7");

    const phutIndex = headers.indexOf("Lấp đầy phút");
    expect(phutIndex).toBeGreaterThan(0);
    expect(cells[phutIndex].text()).toContain("30");

    await wrapper.get('[data-testid="export-operations-csv"]').trigger("click");
    const [filename, columns, rows] = downloadCsvMock.mock.calls[0];
    expect(filename).toBe("bao-cao-van-hanh.csv");
    expect(columns.map((c) => c.label)).toEqual([
      "Kỳ báo cáo",
      "Booking mới",
      "Booking Public",
      "Booking Quầy",
      "Booking trong kỳ",
      "Số No-show",
      "Số hủy",
      "Tỷ lệ No-show",
      "Lấp đầy slot",
      "Lấp đầy phút",
      "Pet Spa",
      "Pet Hotel",
      "Pet Combo",
      "Pet Khác",
    ]);
    expect(rows).toEqual(operationsFixture.chuoi);
    const khacCol = columns.find((c) => c.label === "Pet Khác");
    expect(khacCol.type).toBe("number");
    expect(khacCol.format(rows[0])).toBe(7);
  });

  it("tells the admin to press the real submit button after a report error", async () => {
    getRevenue.mockRejectedValue({ message: "Khoảng ngày không được vượt quá 92 ngày." });
    const wrapper = mount(AdminReportsView);
    await flushPromises();
    const submitLabel = wrapper.get('form button[type="submit"]').text();
    expect(wrapper.get('[role="alert"]').text()).toContain(`bấm ${submitLabel}`);
  });

  it("ignores a stale rejection after the new tab has loaded", async () => {
    let rejectRevenue;
    getRevenue.mockReturnValue(new Promise((_, reject) => { rejectRevenue = reject; }));
    getOperations.mockResolvedValue({ success: true, data: operationsFixture });
    const wrapper = mount(AdminReportsView);
    await flushPromises();
    await wrapper.get('[data-testid="report-tab-operations"]').trigger("click");
    await flushPromises();
    rejectRevenue({ message: "Stale request failed" });
    await flushPromises();
    expect(wrapper.get("section").attributes("aria-busy")).toBe("false");
    expect(wrapper.find('[data-testid="operations-report-tab"]').exists()).toBe(true);
    expect(wrapper.text()).not.toContain("Stale request failed");
  });

  it("ignores stale responses when switching tabs quickly", async () => {
    let resolveRevenue;
    getRevenue.mockReturnValue(new Promise((resolve) => { resolveRevenue = resolve; }));
    let resolveOperations;
    getOperations.mockReturnValue(new Promise((resolve) => { resolveOperations = resolve; }));

    const wrapper = mount(AdminReportsView);
    await flushPromises();
    await wrapper.get('[data-testid="report-tab-operations"]').trigger("click");

    // Revenue (stale) finishes while Operations is still loading.
    resolveRevenue({ success: true, data: revenueFixture });
    await flushPromises();
    expect(wrapper.get("section").attributes("aria-busy")).toBe("true");

    resolveOperations({ success: true, data: operationsFixture });
    await flushPromises();
    expect(wrapper.get("section").attributes("aria-busy")).toBe("false");
    expect(wrapper.find('[data-testid="operations-report-tab"]').exists()).toBe(true);
  });

  it("opens the Operations tab from ?tab=operations", async () => {
    routeState.query = { tab: "operations" };
    getOperations.mockResolvedValue({ success: true, data: operationsFixture });
    const wrapper = mount(AdminReportsView);
    await flushPromises();

    expect(getOperations).toHaveBeenCalledTimes(1);
    expect(getRevenue).not.toHaveBeenCalled();
    expect(wrapper.find('[data-testid="operations-report-tab"]').exists()).toBe(true);
  });
});

describe("Wave 3 reports", () => {
  it("loads grouped KPI, renders nulls as dashes, and exports the selected staff member's series", async () => {
    routeState.query = { tab: "kpi" };
    getStaffKpi.mockResolvedValue({ success: true, data: { items: [{
      maNhanVien: 1, tenNhanVien: "Nhân viên A", soCaApproved: 0, soPetHoanTat: 1,
      phutDichVu: 30, petTrenCa: null, tyLeDungHan: null, diemDanhGiaTb: null,
      chuoi: [{ kyTuNgay: "2026-12-12", kyDenNgay: "2026-12-12", soCaApproved: 0,
        soPetHoanTat: 1, phutDichVu: 30, petTrenCa: null }],
    }] } });
    const wrapper = mount(AdminReportsView);
    await flushPromises();
    expect(wrapper.get('[aria-label^="Xu hướng số pet"]').exists()).toBe(true);
    expect(wrapper.get('[data-testid="kpi-tooltip-soCaApproved"]').attributes("title")).toContain("APPROVED");
    // aria-label is only announced on an element with a role.
    expect(wrapper.findAll('[data-testid^="kpi-tooltip-"]').every((el) => el.attributes("role") === "img")).toBe(true);
    expect(wrapper.get('[data-testid="kpi-tooltip-tyLeDungHan"]').attributes("aria-label")).toContain("mốc cuối ca");
    expect(wrapper.get('[data-testid="kpi-tooltip-diemDanhGiaTb"]').attributes("aria-label")).toBe("Điểm sao trung bình của nhân viên từ các đánh giá trong kỳ, tính theo giờ Việt Nam. Mỗi đánh giá chỉ tính một lần cho mỗi nhân viên. Không có đánh giá hợp lệ hiển thị —.");
    expect(wrapper.get("table").text()).toContain("Nhân viên A");
    expect(wrapper.get("table").text()).toContain("—");
    await wrapper.get('[data-testid="filter-nhom"]').setValue("tuan");
    await wrapper.get("form").trigger("submit");
    await flushPromises();
    expect(getStaffKpi).toHaveBeenLastCalledWith(expect.objectContaining({ nhom: "tuan" }));
    await wrapper.findAll("button").find((button) => button.text() === "Xuất CSV theo kỳ").trigger("click");
    expect(downloadCsvMock).toHaveBeenLastCalledWith("bao-cao-kpi-nhan-vien-1.csv",
      expect.any(Array), [expect.objectContaining({ tenNhanVien: "Nhân viên A", petTrenCa: null })]);
  });

  it("renders TV3 customer metric tooltips and accessible risk counts", async () => {
    routeState.query = { tab: "customers" };
    getCustomers.mockResolvedValue({ success: true, data: {
      khachMoi: 1, khachQuayLai: 0, topDichVu: [],
      ruiRo: { warning: 21, blocked: 34, datNguongDeXuat: 55 },
      topKhach: [{ maKhachHang: 1, hoTen: "Khách A", soDienThoai: "090****567", soLuot: 1, tongTien: 30 }],
    } });
    const wrapper = mount(AdminReportsView);
    await flushPromises();
    expect(getCustomers).toHaveBeenLastCalledWith({ tuNgay: "2026-12-06", denNgay: "2026-12-12" });
    expect(wrapper.find('[data-testid="filter-nhom"]').exists()).toBe(false);
    expect(wrapper.get('[aria-label="Số khách mới và khách quay lại"]').exists()).toBe(true);
    expect(wrapper.get('[data-testid="customers-tooltip-khachMoi"]').attributes("title")).toContain("đã thanh toán");
    expect(wrapper.html()).not.toMatch(/\b(?:PAID|UNPAID)\b|paid_at/);
    expect(wrapper.findAll('[data-testid^="customers-tooltip-"]').every((el) => el.attributes("role") === "img")).toBe(true);
    const suggestionTooltip = wrapper.get('[data-testid="customers-tooltip-datNguongDeXuat"]').attributes("aria-label");
    expect(suggestionTooltip).toContain("no-show + số lần khách hủy");
    expect(suggestionTooltip).toContain("< 24 giờ");
    expect(suggestionTooltip).toContain("90 ngày");
    expect(wrapper.text()).toContain("090****567");
    for (const [key, label, count] of [
      ["warning", "Cảnh báo", "21"],
      ["blocked", "Đã chặn", "34"],
      ["datNguongDeXuat", "Đạt ngưỡng đề xuất", "55"],
    ]) {
      const term = wrapper.get(`dt:has([data-testid="customers-tooltip-${key}"])`);
      expect(term.get("span").text()).toBe(label);
      expect(term.element.nextElementSibling?.tagName).toBe("DD");
      expect(term.element.nextElementSibling?.textContent.trim()).toBe(count);
    }
  });

  it("sends only dates for Customers and renders the masked data and risk state", async () => {
    routeState.query = { tab: "customers" };
    getCustomers.mockResolvedValue({ success: true, data: {
      khachMoi: 1, khachQuayLai: 0, topDichVu: [], ruiRo: null,
      topKhach: [{ maKhachHang: 1, hoTen: "Khách A", soDienThoai: "090****567", soLuot: 1, tongTien: 30 }],
    } });
    const wrapper = mount(AdminReportsView);
    await flushPromises();
    expect(getCustomers).toHaveBeenLastCalledWith({ tuNgay: "2026-12-06", denNgay: "2026-12-12" });
    expect(wrapper.find('[data-testid="filter-nhom"]').exists()).toBe(false);
    expect(wrapper.get('[aria-label="Số khách mới và khách quay lại"]').exists()).toBe(true);
    expect(wrapper.text()).toContain("090****567");
    expect(wrapper.text()).toContain("Chưa có số liệu cảnh báo.");
  });

  it.each([
    [{ warning: 0, blocked: 0, datNguongDeXuat: 0 }],
    [{ warning: 2, blocked: 1, datNguongDeXuat: 4 }],
  ])("renders the real E72 ruiRo counts %j instead of the empty-state text", async (ruiRo) => {
    routeState.query = { tab: "customers" };
    getCustomers.mockResolvedValue({ success: true, data: {
      khachMoi: 0, khachQuayLai: 0, topDichVu: [], topKhach: [], ruiRo,
    } });
    const wrapper = mount(AdminReportsView);
    await flushPromises();
    expect(wrapper.text()).not.toContain("Chưa có số liệu cảnh báo.");
    const text = wrapper.text().replace(/\s+/g, " ");
    expect(text).toContain(String(ruiRo.warning));
    expect(text).toContain(String(ruiRo.blocked));
    expect(text).toContain(String(ruiRo.datNguongDeXuat));
  });
});

describe("Report export locking and Customers range limit", () => {
  const kpiItem = (id, name) => ({
    maNhanVien: id, tenNhanVien: name, soCaApproved: 1, soPetHoanTat: 2, phutDichVu: 30,
    petTrenCa: 2, tyLeDungHan: null, diemDanhGiaTb: null,
    chuoi: [{ kyTuNgay: "2026-12-12", kyDenNgay: "2026-12-12", soCaApproved: 1, soPetHoanTat: 2, phutDichVu: 30, petTrenCa: 2 }],
  });
  const kpiData = (...items) => ({ success: true, data: { items } });
  const exportButtons = (wrapper) => wrapper.findAll("button").filter((b) => b.text().startsWith("Xuất CSV"));
  const applyFrom = async (wrapper, tuNgay) => {
    await wrapper.get('[data-testid="filter-tu-ngay"]').setValue(tuNgay);
    await wrapper.get("form").trigger("submit");
    await flushPromises();
  };

  beforeEach(() => {
    getStaffKpi.mockReset();
    getCustomers.mockReset();
  });

  it("locks KPI export while the next period loads, then exports only the new data", async () => {
    routeState.query = { tab: "kpi" };
    getStaffKpi.mockResolvedValueOnce(kpiData(kpiItem(1, "Nhân viên A")));
    const wrapper = mount(AdminReportsView);
    await flushPromises();
    expect(exportButtons(wrapper).length).toBeGreaterThan(0);

    let resolveNext;
    getStaffKpi.mockReturnValueOnce(new Promise((resolve) => { resolveNext = resolve; }));
    await wrapper.get('[data-testid="filter-tu-ngay"]').setValue("2026-12-01");
    await wrapper.get("form").trigger("submit");
    expect(wrapper.get("section").attributes("aria-busy")).toBe("true");
    expect(wrapper.text()).not.toContain("Nhân viên A");
    for (const button of exportButtons(wrapper)) {
      expect(button.attributes("disabled")).toBeDefined();
      await button.trigger("click");
    }
    expect(downloadCsvMock).not.toHaveBeenCalled();

    resolveNext(kpiData(kpiItem(1, "Nhân viên B")));
    await flushPromises();
    await exportButtons(wrapper)[0].trigger("click");
    expect(downloadCsvMock).toHaveBeenCalledTimes(1);
    expect(downloadCsvMock.mock.calls[0][2]).toEqual([expect.objectContaining({ tenNhanVien: "Nhân viên B" })]);
  });

  it("keeps export locked and shows no previous data after a failed reload", async () => {
    routeState.query = { tab: "kpi" };
    getStaffKpi.mockResolvedValueOnce(kpiData(kpiItem(1, "Nhân viên A")));
    const wrapper = mount(AdminReportsView);
    await flushPromises();

    getStaffKpi.mockResolvedValueOnce({ success: false, message: "Máy chủ bận" });
    await applyFrom(wrapper, "2026-12-01");
    expect(wrapper.get('[role="alert"]').text()).toContain("Máy chủ bận");
    expect(wrapper.text()).not.toContain("Nhân viên A");
    expect(exportButtons(wrapper)).toHaveLength(0);
    expect(downloadCsvMock).not.toHaveBeenCalled();
  });

  it("does not show or export KPI data after a fast switch to another tab", async () => {
    routeState.query = { tab: "kpi" };
    let resolveKpi;
    getStaffKpi.mockReturnValueOnce(new Promise((resolve) => { resolveKpi = resolve; }));
    let resolveCustomers;
    getCustomers.mockReturnValueOnce(new Promise((resolve) => { resolveCustomers = resolve; }));
    const wrapper = mount(AdminReportsView);
    await wrapper.get('[data-testid="report-tab-customers"]').trigger("click");

    resolveKpi(kpiData(kpiItem(1, "Nhân viên A")));
    await flushPromises();
    expect(wrapper.get("section").attributes("aria-busy")).toBe("true");
    expect(wrapper.text()).not.toContain("Nhân viên A");
    expect(exportButtons(wrapper)).toHaveLength(0);

    resolveCustomers({ success: true, data: { khachMoi: 1, khachQuayLai: 0, topDichVu: [], topKhach: [], ruiRo: { warning: 0, blocked: 0, datNguongDeXuat: 0 } } });
    await flushPromises();
    expect(wrapper.text()).not.toContain("Nhân viên A");
    expect(wrapper.get("section").attributes("aria-busy")).toBe("false");
  });

  it("keeps the selected KPI employee when still present and resets only when missing", async () => {
    routeState.query = { tab: "kpi" };
    getStaffKpi.mockResolvedValueOnce(kpiData(kpiItem(1, "Nhân viên A"), kpiItem(2, "Nhân viên B")));
    const wrapper = mount(AdminReportsView);
    await flushPromises();
    const picker = () => wrapper.findAll("select").find((select) => !select.attributes("data-testid"));
    await picker().setValue(2);

    getStaffKpi.mockResolvedValueOnce(kpiData(kpiItem(1, "Nhân viên A"), kpiItem(2, "Nhân viên B")));
    await applyFrom(wrapper, "2026-12-02");
    expect(picker().element.value).toBe("2");

    getStaffKpi.mockResolvedValueOnce(kpiData(kpiItem(1, "Nhân viên A")));
    await applyFrom(wrapper, "2026-12-03");
    expect(picker().element.value).toBe("1");
  });

  describe("Customers 92-day limit (R7.5)", () => {
    const customers = { khachMoi: 0, khachQuayLai: 0, topDichVu: [], topKhach: [], ruiRo: { warning: 0, blocked: 0, datNguongDeXuat: 0 } };

    it("warns instead of requesting more than 92 days and leaves the date filters unchanged", async () => {
      routeState.query = { tab: "kpi" };
      getStaffKpi.mockResolvedValue(kpiData(kpiItem(1, "Nhân viên A")));
      const wrapper = mount(AdminReportsView);
      await flushPromises();
      await wrapper.get('[data-testid="filter-nhom"]').setValue("tuan");
      await applyFrom(wrapper, "2026-08-15");

      await wrapper.get('[data-testid="report-tab-customers"]').trigger("click");
      await flushPromises();
      expect(getCustomers).not.toHaveBeenCalled();
      expect(wrapper.get('[role="alert"]').text()).toContain("92");
      expect(wrapper.get('[data-testid="filter-tu-ngay"]').element.value).toBe("2026-08-15");
      expect(wrapper.get('[data-testid="filter-den-ngay"]').element.value).toBe("2026-12-12");
      expect(exportButtons(wrapper)).toHaveLength(0);
    });

    it.each([
      ["2026-09-12", true], // 92 days inclusive
      ["2026-09-11", false], // 93 days inclusive
    ])("from %s: API called = %s", async (tuNgay, called) => {
      routeState.query = { tab: "customers" };
      getCustomers.mockResolvedValue({ success: true, data: customers });
      const wrapper = mount(AdminReportsView);
      await flushPromises();
      getCustomers.mockClear();
      await applyFrom(wrapper, tuNgay);
      expect(getCustomers).toHaveBeenCalledTimes(called ? 1 : 0);
      expect(wrapper.find('[role="alert"]').exists()).toBe(!called);
    });

    it("loads again once the range shrinks back to 92 days", async () => {
      routeState.query = { tab: "customers" };
      getCustomers.mockResolvedValue({ success: true, data: customers });
      const wrapper = mount(AdminReportsView);
      await flushPromises();
      await applyFrom(wrapper, "2026-01-01");
      getCustomers.mockClear();
      await applyFrom(wrapper, "2026-09-12");
      expect(getCustomers).toHaveBeenCalledWith({ tuNgay: "2026-09-12", denNgay: "2026-12-12" });
      expect(wrapper.find('[role="alert"]').exists()).toBe(false);
    });
  });
});

describe("AdminFinanceView link to Revenue Report (AC7.8)", () => {
  function mountFinance(quyen) {
    const pinia = createPinia();
    setActivePinia(pinia);
    useAuthStore().user = { maNhanVien: 1, vaiTro: "ADMIN", quyen, dangHoatDong: true };
    return mount(AdminFinanceView, {
      global: {
        plugins: [pinia],
        stubs: {
          RouterLink: {
            props: ["to"],
            template: '<a :href="to"><slot /></a>',
          },
          LiveDepositsRefundsWorkspace: true,
        },
      },
    });
  }

  it("hides report links for users without REPORT_VIEW", async () => {
    const wrapper = mountFinance(["INVOICE_CREATE"]);
    await flushPromises();

    expect(wrapper.find('[data-testid="finance-revenue-report-link"]').exists()).toBe(false);
    const invoicesTab = wrapper.findAll("nav button").find((b) => b.text() === "Hóa đơn");
    await invoicesTab.trigger("click");
    const redirect = wrapper.get('[data-testid="finance-invoices-redirect"]');
    expect(redirect.find("a").exists()).toBe(false);
    expect(redirect.text()).toContain("quyền xem báo cáo");
  });

  it("provides a link to /admin/reports?tab=revenue and removes mock invoice totals", async () => {
    const wrapper = mountFinance(["INVOICE_CREATE", "REPORT_READ"]);
    await flushPromises();

    const link = wrapper.get('[data-testid="finance-revenue-report-link"]');
    expect(link.text()).toContain("Xem báo cáo doanh thu");
    expect(link.attributes("href")).toBe("/admin/reports?tab=revenue");

    const invoicesTab = wrapper.findAll("nav button").find((b) => b.text() === "Hóa đơn");
    await invoicesTab.trigger("click");
    const redirect = wrapper.get('[data-testid="finance-invoices-redirect"]');
    expect(redirect.find("table").exists()).toBe(false);
    expect(wrapper.text()).not.toContain("Danh sách hóa đơn snapshot");
    expect(wrapper.text()).not.toContain("Chưa có hóa đơn");
    expect(redirect.get("a").attributes("href")).toBe("/admin/reports?tab=revenue");
  });
});
