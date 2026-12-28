// @vitest-environment jsdom
import { beforeEach, expect, it, vi } from "vitest";

const http = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), patch: vi.fn() }));
vi.mock("@/services/api/httpClient", () => ({ default: http, IS_MOCK_ENABLED: false }));

import { bookingService } from "@/services/api/bookingService";
import { callOperation } from "@/services/api/operationClient";
import { catalogService } from "@/services/api/catalogService";

const requestId = "6d9f3a4e-3f0b-4a59-9a8e-0f0f8f1b2c3d";
const lienHe = { hoTen: "Minh", soDienThoai: "0912345678", email: "minh@test.vn" };
const pet = { tenThuCung: "Milo", loaiPet: "CHO", canNangKhaiBao: 8 };
const dichVu = [
  { maDichVu: 8, maKhungGio: 701 },
  { maDichVu: 8, maKhungGio: 703 },
  { maCombo: 5, maKhungGio: 705 },
];
const chamSocRieng = { viec: ["UONG_THUOC", "DAO_CHOI"], ghiChuThuoc: "Amoxicillin 50mg, sáng 1 viên" };
const stay = () => ({
  maKhungGio: 701, ngayTra: "2035-01-03", maKhungGioTra: 706,
  thuCung: [{ ...pet, maLoaiPhong: 2, dichVu, chamSocRieng }],
});
const spaOnly = () => ({
  maKhungGio: 701, ngayTra: "2035-01-01",
  thuCung: [{ ...pet, dichVu: [dichVu[0]], maLoaiPhong: undefined, chamSocRieng: undefined }],
});
const lastJson = () => JSON.parse(JSON.stringify(http.post.mock.lastCall[1]));
const lastPayload = () => JSON.parse(http.post.mock.lastCall[1].get("payload"));

beforeEach(() => {
  vi.resetAllMocks();
  http.get.mockResolvedValue({ success: true, data: [] });
  http.post.mockResolvedValue({ success: true, data: {} });
});

it("E03 sends the return shift and one slot per session, never private care", async () => {
  await callOperation("checkAvailability", stay(), true);
  expect(http.post.mock.lastCall[0]).toBe("/availability");
  expect(lastJson()).toEqual({
    maKhungGio: 701, ngayTra: "2035-01-03", maKhungGioTra: 706, thuCung: [{ maLoaiPhong: 2, dichVu }],
  });
});

it("E03 leaves Hotel fields out of a Spa-only check", async () => {
  await callOperation("checkAvailability", spaOnly(), true);
  expect(lastJson()).toEqual({ maKhungGio: 701, ngayTra: "2035-01-01", thuCung: [{ dichVu: [dichVu[0]] }] });
});

it.each([
  ["E04", "createBooking", "/bookings"],
  ["E05", "createInternalBooking", "/internal/bookings"],
])("%s sends the return shift, sessions and private care", async (_id, action, url) => {
  await callOperation(action, { ...stay(), requestId, lienHe }, true);
  expect(http.post.mock.lastCall[0]).toBe(url);
  expect(lastPayload()).toEqual({ requestId, lienHe, ...stay() });

  await callOperation(action, { ...spaOnly(), requestId, lienHe }, true);
  expect(lastPayload()).toEqual({
    requestId, lienHe, maKhungGio: 701, ngayTra: "2035-01-01", thuCung: [{ ...pet, dichVu: [dichVu[0]] }],
  });
});

it("reads stay availability and the room calendar by date range", async () => {
  const range = { tuNgay: "2035-01-01", denNgay: "2035-01-14" };
  await catalogService.getStayAvailability(range);
  expect(http.get).toHaveBeenLastCalledWith("/stay-availability", { params: range });
  await bookingService.getRoomCalendar(range);
  expect(http.get).toHaveBeenLastCalledWith("/internal/room-calendar", { params: range });
});
