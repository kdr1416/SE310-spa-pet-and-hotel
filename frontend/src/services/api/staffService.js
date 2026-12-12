import httpClient from "./httpClient";
import { service } from "./operationClient";

export const staffService = {
  ...service([
    "getStaff",
    "createStaff",
    "toggleStaff",
    "updateAccount",
    "getSettings",
    "updateCapacity",
    "updateShift",
    "updateVaccinePolicy",
    "changeRole",
    "getMailOutbox",
  ]),
  getStaffKpi({ tuNgay, denNgay }) {
    return httpClient.get("/admin/reports/staff-kpi", { params: { tuNgay, denNgay } });
  },
};
