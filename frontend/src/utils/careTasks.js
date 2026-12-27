import { localDate, shortDate } from "@/utils/dates";

export const CARE_GROUPS = [
  ["IN_PROGRESS", "Đang làm"], ["PAUSED", "Tạm dừng"], ["WAITING", "Chờ làm"],
  ["STAYING", "Đang lưu trú"], ["READY", "Chờ bàn giao"],
];

export const careTaskLabels = pet => (pet.chamSocRieng?.viec ?? []).map(key => CARE_TASKS[key]).filter(Boolean);
export const healthNote = pet => pet.ghiChuSucKhoe?.trim() ||
  pet.nhatKy?.find(log => log.loaiNhatKy === "CHECK_IN")?.ghiChu?.trim() || "";
export const latestLogs = pet => [...(pet.nhatKy ?? [])].sort((a,b) =>
  Date.parse(b.ghiNhanAt) - Date.parse(a.ghiNhanAt) || b.maNhatKy - a.maNhatKy);
export const pauseReason = pet => latestLogs(pet).find(log => log.loaiNhatKy === "CARE_PAUSE")?.ghiChu ?? "";

function shiftRank(name) {
  const index = ["sáng", "chiều", "tối"].findIndex(word => name?.toLowerCase().includes(word));
  return index < 0 ? 3 : index;
}
export function compareSessions(a,b) {
  return (a?.ngay || "").localeCompare(b?.ngay || "") || shiftRank(a?.tenCa) - shiftRank(b?.tenCa);
}
export function petSessions(pet) {
  const sessions = new Map();
  for (const svc of pet.dichVu ?? []) {
    if (svc.trangThai === "HUY") continue;
    const { ngay, tenCa } = svc;
    const key = JSON.stringify([ngay, tenCa?.toLowerCase()]);
    if (!sessions.has(key)) sessions.set(key, { ngay, tenCa, dichVu: [] });
    sessions.get(key).dichVu.push(svc);
  }
  return [...sessions.values()].sort(compareSessions);
}
const done = item => ["HOAN_TAT", "HUY"].includes(item.trangThai);
const pending = svc => svc.thanhPhan?.length ? !svc.thanhPhan.every(done) : !done(svc);
export const nextSession = pet => petSessions(pet).find(s => s.dichVu.some(pending)) ?? null;

export function careGroup(pet, today) {
  if (pet.maLoaiPhong != null && pet.ngayTraHotel > today && !["PAUSED", "READY"].includes(pet.trangThai)) {
    const session = nextSession(pet);
    if (!session || session.ngay > today) return "STAYING";
  }
  return pet.trangThai;
}
export const STALE_OVERDUE_DAYS = 3;
export function lateSince(pet, today) {
  if (pet.trangThai === "READY") return null;
  const next = nextSession(pet);
  const date = next ? next.ngay : pet.maLoaiPhong != null ? pet.ngayTraHotel : petSessions(pet).at(-1)?.ngay;
  return date && date < today ? date : null;
}
export function overdueDays(pet, today) {
  const since = lateSince(pet, today);
  if (!since) return 0;
  return Math.round((Date.parse(today + "T00:00:00Z") - Date.parse(since + "T00:00:00Z")) / 86400000);
}
export function isStaleOverdue(pet, today) {
  if (pet.maLoaiPhong != null && pet.ngayTraHotel && pet.ngayTraHotel >= today) return false;
  return overdueDays(pet, today) >= STALE_OVERDUE_DAYS;
}
export function deadlineOf(pet) {
  const next = nextSession(pet);
  return next?.tenCa && next.tenCa === pet.tenCa && Number.isFinite(Date.parse(pet.mocCuoiCa))
    && localDate(new Date(pet.mocCuoiCa)) === next.ngay ? pet.mocCuoiCa : null;
}
export function careSteps(pet, today) {
  const sessions = petSessions(pet);
  const steps = [];
  for (const { ngay: date, dichVu } of sessions) {
    for (const svc of dichVu) {
      const base = { svc, date, locked: date > today };
      if (svc.thanhPhan?.length) {
        for (const comp of svc.thanhPhan) {
          if (comp.trangThai !== "HUY") steps.push({ ...base, kind: "comp", comp, name: comp.tenDichVu,
            key: `comp:${svc.maDichVuTrongDon}:${comp.maThanhPhan}`, done: done(comp) });
        }
      } else if (svc.laPhatSinh || pet.maLoaiPhong != null || sessions.length > 1) {
        steps.push({ ...base, kind: "extra", name: svc.tenDichVu, key: "extra:" + svc.maDichVuTrongDon, done: done(svc) });
      }
    }
  }
  return steps;
}
export function blockReason(pet, today) {
  if (pet.maLoaiPhong != null && pet.ngayTraHotel > today)
    return { code: "HOTEL", text: `Trả phòng ${shortDate(pet.ngayTraHotel)}.` };
  const future = petSessions(pet).find(s => s.ngay > today && s.dichVu.some(pending));
  if (future) return { code: "SESSION", text: `Còn buổi ${future.dichVu.find(pending).tenDichVu} ngày ${shortDate(future.ngay)}.` };
  const count = careSteps(pet, today).filter(step => !step.done).length;
  return count ? { code: "STEPS", text: `Còn ${count} bước chưa tích.` } : null;
}
export const CARE_TASKS = { UONG_THUOC: "Uống thuốc", AN_RIENG: "Ăn theo chế độ riêng", DAO_CHOI: "Đi dạo hoặc chơi thêm", THEO_DOI_SAT: "Theo dõi sát" };
