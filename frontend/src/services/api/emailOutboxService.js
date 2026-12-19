import httpClient from "./httpClient";
import { ensureRequestId, requirePositiveInt } from "./adapterHelpers";

export const emailOutboxService = {
  // E65: omit empty filters so the API applies its own defaults.
  list(filters = {}) {
    const params = Object.fromEntries(
      Object.entries(filters).filter(([, value]) => value !== undefined && value !== null && value !== ""),
    );
    return httpClient.get("/admin/email-outbox", { params });
  },

  // E66: requestId is written back to payload so a retry of an uncertain call reuses it.
  retry(payload) {
    const id = requirePositiveInt(payload.id, "id", "Cần mã email hợp lệ.");
    return httpClient.post(`/admin/email-outbox/${id}/retry`, { requestId: ensureRequestId(payload) });
  },
};
