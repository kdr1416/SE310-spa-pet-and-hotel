import httpClient from "./httpClient";

export const reportService = {
  getStaffKpi({ tuNgay, denNgay, nhom = "ngay" }) {
    return httpClient.get("/admin/reports/staff-kpi", { params: { tuNgay, denNgay, nhom } });
  },
  getCustomers({ tuNgay, denNgay }) {
    return httpClient.get("/admin/reports/customers", { params: { tuNgay, denNgay } });
  },
  getRevenue({ tuNgay, denNgay, nhom = "ngay" }) {
    return httpClient.get("/admin/reports/revenue", {
      params: { tuNgay, denNgay, nhom },
    });
  },
  getOperations({ tuNgay, denNgay, nhom = "ngay" }) {
    return httpClient.get("/admin/reports/operations", {
      params: { tuNgay, denNgay, nhom },
    });
  },
};
