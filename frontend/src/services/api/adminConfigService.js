/**
 * S3-C4 admin configuration API (E30a–E30r, E33, E34a–E34d, E56).
 * Calls httpClient directly so an unsupported action can never fall through to operationClient's mockCall.
 * Every write body already carries `requestId` (added by useSpaCommand.run).
 */
import httpClient, { IS_MOCK_ENABLED } from "./httpClient";
import { adminConfigMock } from "./adminConfigMock";

const live = {
  getCatalog: () => httpClient.get("/admin/catalog"),
  createService: (body) => httpClient.post("/admin/services", body),
  patchService: (id, body) => httpClient.patch(`/admin/services/${id}`, body),
  createCombo: (body) => httpClient.post("/admin/combos", body),
  patchCombo: (id, body) => httpClient.patch(`/admin/combos/${id}`, body),
  putWeightBands: (body) => httpClient.put("/admin/weight-coefficients", body),
  getCapacitySettings: () => httpClient.get("/admin/capacity-settings"),
  getSlots: ({ tuNgay, denNgay }) => httpClient.get("/admin/slots", { params: { tuNgay, denNgay } }),
  putShift: (id, body) => httpClient.put(`/admin/shifts/${id}`, body),
  putSlot: (date, shiftId, body) => httpClient.put(`/admin/slots/${date}/${shiftId}`, body),
  putHoliday: (date, body) => httpClient.put(`/admin/holidays/${date}`, body),
  patchRoomType: (id, body) => httpClient.patch(`/admin/room-types/${id}`, body),
};

export const adminConfigService = Object.fromEntries(
  Object.entries(live).map(([name, call]) => [
    name,
    (...args) => (IS_MOCK_ENABLED ? adminConfigMock[name](...args) : call(...args)),
  ]),
);
