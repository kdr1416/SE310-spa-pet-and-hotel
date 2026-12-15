import httpClient from "./httpClient";

export const reportService = {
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
