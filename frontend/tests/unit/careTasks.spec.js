import { expect, it } from "vitest";
import { blockReason, careGroup, careSteps, deadlineOf, isStaleOverdue, lateSince, nextSession, overdueDays, pauseReason, petSessions } from "@/utils/careTasks";

const line = (id, ngay, more = {}) => ({ maDichVuTrongDon: id, tenDichVu: "Tắm & sấy", trangThai: "CHO_THUC_HIEN", ngay, tenCa: "Ca sáng", laPhatSinh: false, thanhPhan: [], ...more });
const spa = (more = {}) => ({ maChiTietDon: 1, trangThai: "WAITING", maLoaiPhong: null, dichVu: [line(1, "2026-12-27")], nhatKy: [], ...more });
const bong = (more = {}) => ({ ...spa(), maLoaiPhong: 2, ngayTraHotel: "2026-12-30", dichVu: [line(11, "2026-12-29")], ...more });

it("AC2 bé Hotel chỉ là việc hôm nay khi có buổi hoặc tới ngày trả", () => {
  expect(careGroup(bong(), "2026-12-27")).toBe("STAYING");
  expect(careGroup(bong(), "2026-12-29")).toBe("WAITING");
  expect(careGroup(bong({ trangThai: "PAUSED" }), "2026-12-27")).toBe("PAUSED");
  const done = bong({ trangThai: "IN_PROGRESS", dichVu: [line(11, "2026-12-29", { trangThai: "HOAN_TAT" })] });
  expect(careGroup(done, "2026-12-29")).toBe("STAYING");
  expect(careGroup(done, "2026-12-30")).toBe("IN_PROGRESS");
  expect(careGroup(bong({ trangThai: "READY" }), "2026-12-27")).toBe("READY");
});
it("bé Hotel chỉ thuê phòng: tới ngày trả thì hiện và báo xong được", () => {
  const room = bong({ trangThai: "IN_PROGRESS", dichVu: [] });
  expect(careGroup(room, "2026-12-29")).toBe("STAYING");
  expect(careGroup(room, "2026-12-30")).toBe("IN_PROGRESS");
  expect(blockReason(room, "2026-12-30")).toBeNull();
});
it("AC3 ghi trễ theo buổi tới, hết buổi thì theo ngày trả hoặc buổi cuối", () => {
  expect(careGroup(spa(), "2026-12-28")).toBe("WAITING");
  expect(lateSince(spa(), "2026-12-28")).toBe("2026-12-27");
  expect(lateSince(spa(), "2026-12-27")).toBeNull();
  expect(lateSince(bong({ dichVu: [] }), "2026-12-31")).toBe("2026-12-30");
  expect(lateSince(spa({ trangThai: "IN_PROGRESS", dichVu: [line(1, "2026-12-27", { trangThai: "HOAN_TAT" })] }), "2026-12-28")).toBe("2026-12-27");
});
it("đồng hồ chỉ hiện khi buổi tới đúng là ca đầu của đơn", () => {
  const mocCuoiCa = "2026-12-27T05:00:00Z"; // 12:00 ngày 27/12 giờ Việt Nam
  expect(deadlineOf(spa({ tenCa: "Ca sáng", mocCuoiCa }))).toBe(mocCuoiCa);
  expect(deadlineOf(bong({ tenCa: "Ca sáng", mocCuoiCa }))).toBeNull();
  expect(deadlineOf(spa({ tenCa: "Ca chiều", mocCuoiCa }))).toBeNull();
  expect(deadlineOf(spa({ tenCa: "Ca sáng", mocCuoiCa: "hỏng" }))).toBeNull();
});
it("gom buổi, bỏ dịch vụ đã hủy, ca sáng đứng trước ca chiều dù khác hoa thường", () => {
  const pet = spa({ dichVu: [line(1, "2026-12-27", { tenCa: "Ca Chiều" }), line(2, "2026-12-27", { tenCa: "Ca Sáng" }), line(3, "2026-12-26", { trangThai: "HUY" })] });
  expect(petSessions(pet).map(s => s.tenCa)).toEqual(["Ca Sáng", "Ca Chiều"]);
  expect(nextSession(pet).tenCa).toBe("Ca Sáng");
});
it("AC5 đếm bước combo theo từng phần, không theo dòng combo", () => {
  const part = (id, trangThai) => ({ maThanhPhan: id, tenDichVu: "Bước " + id, trangThai });
  const combo = (a, b) => spa({ trangThai: "IN_PROGRESS", dichVu: [line(5, "2026-12-27", { maCombo: 9, thanhPhan: [part(1, a), part(2, b)] })] });
  expect(blockReason(combo("HOAN_TAT", "CHO_THUC_HIEN"), "2026-12-27")).toEqual({ code: "STEPS", text: "Còn 1 bước chưa tích." });
  expect(blockReason(combo("HOAN_TAT", "HOAN_TAT"), "2026-12-27")).toBeNull();
  expect(careSteps(combo("HOAN_TAT", "CHO_THUC_HIEN"), "2026-12-27").map(s => [s.key, s.done])).toEqual([["comp:5:1", true], ["comp:5:2", false]]);
});
it("dịch vụ lẻ chỉ thành bước khi ở Hotel hoặc có hai buổi, dịch vụ phát sinh luôn là bước", () => {
  expect(careSteps(spa(), "2026-12-27")).toEqual([]);
  expect(careSteps(spa({ dichVu: [line(1, "2026-12-27", { laPhatSinh: true })] }), "2026-12-27")[0].key).toBe("extra:1");
  const two = spa({ trangThai: "IN_PROGRESS", dichVu: [line(1, "2026-12-27", { trangThai: "HOAN_TAT" }), line(2, "2026-12-29")] });
  expect(careSteps(two, "2026-12-27").map(s => s.locked)).toEqual([false, true]);
  expect(blockReason(two, "2026-12-27")).toEqual({ code: "SESSION", text: "Còn buổi Tắm & sấy ngày 29/12." });
});
it("AC6 bé Hotel chưa tới ngày trả: lý do Hotel đứng trước, thiếu ngày trả thì không chặn", () => {
  expect(blockReason(bong({ trangThai: "IN_PROGRESS" }), "2026-12-27")).toEqual({ code: "HOTEL", text: "Trả phòng 30/12." });
  expect(blockReason(bong({ trangThai: "IN_PROGRESS", ngayTraHotel: undefined, dichVu: [] }), "2026-12-27")).toBeNull();
});
it("AC4 lấy lý do của lần dừng mới nhất", () => {
  const log = (id, loaiNhatKy, ghiChu) => ({ maNhatKy: id, loaiNhatKy, ghiChu });
  expect(pauseReason(spa({ nhatKy: [log(1, "CARE_PAUSE", "Cũ"), log(2, "CARE_PAUSE", "Lông rối nặng"), log(3, "CARE", "Khác")] }))).toBe("Lông rối nặng");
  expect(pauseReason({ dichVu: undefined, nhatKy: undefined })).toBe("");
});
it("M-09 chỉ tách việc quá hạn nhiều ngày (>= 3 ngày), giữ việc trễ 1-2 ngày ở việc hôm nay", () => {
  expect(overdueDays(spa({ dichVu: [line(1, "2026-12-26")] }), "2026-12-28")).toBe(2);
  expect(isStaleOverdue(spa({ dichVu: [line(1, "2026-12-26")] }), "2026-12-28")).toBe(false);
  expect(overdueDays(spa({ dichVu: [line(1, "2026-12-25")] }), "2026-12-28")).toBe(3);
  expect(isStaleOverdue(spa({ dichVu: [line(1, "2026-12-25")] }), "2026-12-28")).toBe(true);
  expect(isStaleOverdue(spa({ dichVu: [line(1, "2026-11-26")] }), "2026-12-27")).toBe(true);
  expect(isStaleOverdue(spa({ trangThai: "READY", dichVu: [line(1, "2026-11-26")] }), "2026-12-27")).toBe(false);
});
it("M-09 bé Hotel còn đang ở hoặc đúng ngày trả không bao giờ là việc cũ; quá ngày trả áp dụng quy tắc 3 ngày", () => {
  const stayingLate = bong({
    ngayTraHotel: "2026-12-30",
    dichVu: [line(11, "2026-12-24"), line(12, "2026-12-27")],
  });
  // Đang ở (27/12 < 30/12), sót buổi 24/12 (3 ngày): vẫn ở việc hôm nay và ghi trễ từ 24/12
  expect(isStaleOverdue(stayingLate, "2026-12-27")).toBe(false);
  expect(lateSince(stayingLate, "2026-12-27")).toBe("2026-12-24");
  // Đúng ngày trả (30/12 === 30/12): vẫn ở việc hôm nay
  expect(isStaleOverdue(stayingLate, "2026-12-30")).toBe(false);
  // Đã qua ngày trả (31/12 > 30/12) và quá hạn >= 3 ngày: sang việc cũ
  expect(isStaleOverdue(stayingLate, "2026-12-31")).toBe(true);
  // Bé Hotel chỉ thuê phòng đã qua ngày trả: trễ 1 ngày vẫn ở việc hôm nay, đủ 3 ngày sang việc cũ
  const roomOnly = bong({ ngayTraHotel: "2026-12-30", dichVu: [] });
  expect(isStaleOverdue(roomOnly, "2026-12-31")).toBe(false);
  expect(isStaleOverdue(roomOnly, "2027-01-02")).toBe(true);
});
