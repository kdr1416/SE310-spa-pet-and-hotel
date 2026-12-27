import { addDays, localDate, localTime, shortDate, weekdayLabel, weekDays } from "@/utils/dates";

export function withLeftoverShifts(shifts, regs) {
  const result = [...(shifts ?? [])];
  const seen = new Set(result.map(shift => shift.maCa));
  for (const { maCa } of regs) {
    if (seen.has(maCa)) continue;
    seen.add(maCa);
    result.push(shifts === null
      ? { maCa, tenCa: "Ca chưa rõ" }
      : { maCa, tenCa: "Ca đã ngừng", inactive: true });
  }
  return result;
}

export function clockAt(date = new Date()) {
  return { ms: date.getTime(), today: localDate(date), time: localTime(date) };
}

// API dates and times use fixed-width YYYY-MM-DD and HH:mm:ss in Vietnam.
export function isShiftEnded(ngay, shift, clock) {
  if (ngay !== clock.today) return ngay < clock.today;
  return Boolean(shift?.gioKetThuc && shift.gioKetThuc <= clock.time);
}

export function windowState(window, ms) {
  if (ms < Date.parse(window.moAt)) return "UPCOMING";
  return ms <= Date.parse(window.dongAt) ? "OPEN" : "CLOSED";
}

export function isDayOpen(ngay, windows, ms) {
  return windows.some(w => w.tuNgay <= ngay && ngay <= w.denNgay && windowState(w, ms) === "OPEN");
}

export function dayText(ngay) {
  const weekday = weekdayLabel(ngay).split(" · ")[0].replace(/^Thứ /, "thứ ");
  return `${weekday} ${shortDate(ngay)}`;
}

export function shiftText(shift) {
  return shift.tenCa.toLowerCase();
}

export function shiftShort(shift) {
  const name = shift.tenCa.replace(/^ca\s+/i, "");
  return name.charAt(0).toUpperCase() + name.slice(1);
}

function timeAndDay(instant) {
  const date = new Date(instant);
  return `${localTime(date).slice(0, 5)} ${dayText(localDate(date))}`;
}

export function windowLines(windows, ms) {
  const open = [], upcoming = [];
  for (const window of windows) {
    const range = `${shortDate(window.tuNgay)}–${shortDate(window.denNgay)}`;
    const state = windowState(window, ms);
    if (state === "OPEN") open.push(`Đăng ký ca ${range} đến ${timeAndDay(window.dongAt)}`);
    if (state === "UPCOMING") upcoming.push(`Đợt ${range} mở lúc ${timeAndDay(window.moAt)}`);
  }
  return open.length || upcoming.length ? [...open, ...upcoming] : ["Hiện chưa mở đăng ký ca"];
}

function sameShift(a, b) {
  return a.ngay === b.ngay && a.maCa === b.maCa;
}

export function staffCell({ ngay, shift, shifts, mine, windows, holidays, canCare, clock }) {
  const reg = mine.find(r => r.ngay === ngay && r.maCa === shift.maCa) ?? null;
  const cell = (kind, label, note = "") => ({ kind, label, note, reg });
  if (reg?.trangThai === "APPROVED") {
    return cell("APPROVED", "Đã chốt", reg.soPetDuocGan > 0 ? `${reg.soPetDuocGan} bé` : "");
  }
  if (reg?.trangThai === "PENDING") return cell("PENDING", "Chờ duyệt", "Bấm để rút");
  if (reg?.trangThai === "REJECTED") return cell("REJECTED", "Bị từ chối");
  if (isShiftEnded(ngay, shift, clock)) return cell("PAST", "Đã kết thúc");
  const holiday = holidays.has(ngay);
  if (holiday && !canCare) return cell("HOLIDAY", "Nghỉ");
  if (shift.inactive) return cell("CLOSED", "Không mở");
  if (!shift.gioBatDau || !shift.gioKetThuc) return cell("CLOSED", "Chưa rõ");
  if (!isDayOpen(ngay, windows, clock.ms)) return cell("CLOSED", "Không mở");

  const overlaps = mine.some(r => {
    if (r.ngay !== ngay || !["APPROVED", "PENDING"].includes(r.trangThai)) return false;
    const other = shifts.find(s => s.maCa === r.maCa);
    return other && other.gioBatDau < shift.gioKetThuc && shift.gioBatDau < other.gioKetThuc;
  });
  if (overlaps) return cell("OVERLAP", "Trùng giờ");
  return holiday ? cell("DUTY", "+ Đăng ký trực") : cell("REGISTER", "+ Đăng ký");
}

export function defaultStaffWeek(input) {
  const { clock, shifts, windows } = input;
  for (let i = 0; i < 90; i++) {
    const ngay = addDays(clock.today, i);
    if (!isDayOpen(ngay, windows, clock.ms)) continue;
    for (const shift of shifts) {
      const { kind } = staffCell({ ...input, ngay, shift });
      if (kind === "REGISTER" || kind === "DUTY") return weekDays(ngay)[0];
    }
  }
  return weekDays(clock.today)[0];
}

function chronological(shifts) {
  const times = new Map(shifts.map(s => [s.maCa, s.gioBatDau]));
  const start = row => times.get(row.maCa) ?? "24:00:00";
  return (a, b) => a.ngay.localeCompare(b.ngay)
    || start(a).localeCompare(start(b))
    || (a.maDangKy ?? a.maCa) - (b.maDangKy ?? b.maCa);
}

function registrationsFromToday(regs, shifts, clock, status) {
  return regs.filter(r => r.ngay >= clock.today && r.trangThai === status)
    .sort(chronological(shifts));
}

export function pendingQueue(regs, shifts, clock) {
  return registrationsFromToday(regs, shifts, clock, "PENDING");
}

export function rejectedList(regs, shifts, clock) {
  return registrationsFromToday(regs, shifts, clock, "REJECTED");
}

export function nextShift(mine, shifts, clock) {
  const end = addDays(clock.today, 89);
  for (const reg of registrationsFromToday(mine, shifts, clock, "APPROVED")) {
    if (reg.ngay > end) break;
    const shift = shifts.find(s => s.maCa === reg.maCa);
    if (shift && !isShiftEnded(reg.ngay, shift, clock)) return { reg, shift };
  }
  return null;
}

export function readSlots(response) {
  if (response?.success === false || !Array.isArray(response?.data)) return null;
  const valid = response.data.every(slot => slot?.moNhanKhach === false ||
    (slot?.moNhanKhach === true && Number.isInteger(slot.slotDaDat) && Number.isInteger(slot.phutDaGiu)));
  return valid ? response.data : null;
}

export function isUncovered({ slot, shift, regs, clock }) {
  return Boolean(slot?.moNhanKhach && shift && !isShiftEnded(slot.ngay, shift, clock)
    && (slot.slotDaDat > 0 || slot.phutDaGiu > 0)
    && !regs.some(r => sameShift(r, slot) && r.trangThai === "APPROVED"));
}

export function listUncovered({ slots, regs, shifts, clock }) {
  const result = [];
  for (const slot of slots ?? []) {
    const shift = shifts.find(s => s.maCa === slot.maCa);
    if (!isUncovered({ slot, shift, regs, clock })) continue;
    const pending = regs.filter(r => sameShift(r, slot) && r.trangThai === "PENDING").length;
    result.push({ ngay: slot.ngay, maCa: slot.maCa, slotDaDat: slot.slotDaDat, pending });
  }
  return result.sort(chronological(shifts));
}

export function dayStripLabel({ holiday, uncovered, pending, approved }) {
  if (holiday) return "Nghỉ";
  if (uncovered) return "Thiếu";
  if (pending) return `${pending} chờ`;
  return approved ? `${approved} người` : "Trống";
}

export function bookedText(slot) {
  return slot.slotDaDat === 0 && slot.phutDaGiu > 0 ? "đã có khách đặt" : `${slot.slotDaDat} bé đã đặt`;
}
