import httpClient from "./httpClient";
import { ensureRequestId, requirePositiveInt } from "./adapterHelpers";

export const customerRiskService = {
  list({ loai, page, size }) {
    return httpClient.get("/admin/customers/risk", { params: { loai, page, size } });
  },

  updateFlag(payload) {
    const id = requirePositiveInt(payload.maKhachHang, "maKhachHang", "Cần mã khách hàng hợp lệ.");
    return httpClient.put(`/admin/customers/${id}/risk-flag`, {
      requestId: ensureRequestId(payload),
      muc: payload.muc,
      lyDo: payload.lyDo,
    });
  },
};
