import httpClient from "./httpClient";

const unavailable = () => ({ success: false, errorCode: "TEMPORARY_FAILURE", message: "Không đọc được phiên bản hồ sơ. Vui lòng tải lại trước khi sửa." });
const strongEtag = value => typeof value === "string" && /^"[\x21\x23-\x7e\x80-\xff]*"$/.test(value);

// Capture this request's headers before the shared interceptor unwraps its envelope.
function versioned(config = {}) {
  return {
    ...config,
    transformResponse: [
      ...httpClient.defaults.transformResponse,
      (data, headers, status) => {
        if (status < 200 || status >= 300 || data?.success === false) return data;
        const etag = headers.get?.("etag") ?? headers.etag;
        if (!strongEtag(etag) || data?.success !== true) throw unavailable();
        return { ...data, etag };
      },
    ],
  };
}
export const employeePermissionService = {
  list: params => httpClient.get("/admin/employees", { params }),
  getCatalog: () => httpClient.get("/admin/permissions"),
  getSnapshot: id => httpClient.get(`/admin/employees/${id}`, versioned()),
  getCurrent: () => httpClient.get("/auth/me", { skipSessionRefresh: true }),
  putPermissions: (id, body, etag) => httpClient.put(`/admin/employees/${id}/permissions`, body, versioned({ headers: { "If-Match": etag } })),
  putRole: (id, body, etag) => httpClient.put(`/admin/employees/${id}/role`, body, versioned({ headers: { "If-Match": etag } })),
};
