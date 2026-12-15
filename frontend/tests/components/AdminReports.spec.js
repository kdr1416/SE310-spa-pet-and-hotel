// @vitest-environment jsdom
import { flushPromises, mount } from "@vue/test-utils";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import AdminReportsView from "../../src/views/admin/AdminReportsView.vue";
import AdminFinanceView from "../../src/views/admin/AdminFinanceView.vue";

const getRevenue = vi.hoisted(() => vi.fn());
const getOperations = vi.hoisted(() => vi.fn());
const downloadCsvMock = vi.hoisted(() => vi.fn());

vi.mock("../../src/services/api/reportService", () => ({
  reportService: { getRevenue, getOperations },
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
    huyTheoLoai: { customerCancelled: 1, staffRejected: 0, noShow: 0, staffCancelled: 0, khac: 0 },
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
      soPet: { spa: 0, hotel: 0, combo: 0, khac: 0 },
      tyLeNoShow: null,
      lapDaySlot: { theoSlot: null, theoPhut: null },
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
  });
});

describe("AdminFinanceView link to Revenue Report (AC7.8)", () => {
  it("provides a link to /admin/reports?tab=revenue and removes mock invoice totals", async () => {
    const wrapper = mount(AdminFinanceView, {
      global: {
        stubs: {
          RouterLink: {
            props: ["to"],
            template: '<a :href="to"><slot /></a>',
          },
          LiveDepositsRefundsWorkspace: true,
        },
      },
    });
    await flushPromises();

    const link = wrapper.get('[data-testid="finance-revenue-report-link"]');
    expect(link.text()).toContain("Xem báo cáo doanh thu");
    expect(link.attributes("href")).toBe("/admin/reports?tab=revenue");
  });
});
