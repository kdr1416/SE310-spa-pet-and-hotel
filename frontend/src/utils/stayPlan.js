import { isBookable } from "@/composables/useBookingSlots";
import { addDays, dateLabel, heldNights, nights } from "./dates";

export const MAX_GAP = 7;

const shiftOf = (slot, dayFor) => dayFor(slot?.ngay)?.ca.find(({ maCa }) => maCa === slot.maCa);
const position = (slot, dayFor) => `${slot.ngay} ${shiftOf(slot, dayFor)?.gioBatDau ?? ""}`;
const isBefore = (a, b, dayFor) => position(a, dayFor) < position(b, dayFor);

export const isSpaFull = (shift) => shift?.slotConLai <= 0 || shift?.phutConLai <= 0;

// Why the customer cannot bring the pet home at `to`; "" when they can.
export function returnIssue(from, to, dayFor) {
  if (!to?.ngay) return "Chọn ngày trả.";
  if (to.ngay < from.ngay) return `Ngày trả ${dateLabel(to.ngay)} trước ngày nhận ${dateLabel(from.ngay)}. Chọn lại ngày trả.`;
  const day = dayFor(to.ngay);
  if (day?.ngayNghi) return `Tiệm nghỉ ngày ${dateLabel(to.ngay)}. Chọn ngày trả khác.`;
  if (!to.maCa) return "Chọn ca trả.";
  const shift = shiftOf(to, dayFor);
  if (!isBookable(shift, to.ngay)) return `${shift?.tenCa ?? "Ca trả"} ngày ${dateLabel(to.ngay)} đang đóng. Chọn ca trả khác.`;
  if (isBefore(to, from, dayFor)) return "Ca trả đang trước ca nhận. Chọn ca trả từ ca nhận trở đi.";
  return "";
}

// Rooms left for the whole stay is the lowest night; `left` is null while the days are unknown.
export function roomStay(roomId, start, end, dayFor, demand = 1) {
  const cells = heldNights(start, end).map((ngay) => dayFor(ngay)?.phong.find(({ maLoaiPhong }) => maLoaiPhong === roomId));
  if (!cells.length || cells.some((cell) => !cell)) return { left: null, short: [] };
  return {
    left: Math.min(...cells.map(({ suatConLai }) => suatConLai)),
    short: cells.filter(({ suatConLai }) => suatConLai < demand).map(({ ngay }) => ngay),
  };
}

// A session is { petKey, itemKey, combo, minutes, slot }. Returns why it cannot sit in its slot, or "".
export function slotIssue(session, others, stay, dayFor) {
  const { slot, petKey, combo, minutes } = session;
  if (isBefore(slot, stay.from, dayFor) || isBefore(stay.to, slot, dayFor)) return "ngoài kỳ ở";
  if (dayFor(slot.ngay)?.ngayNghi) return "tiệm nghỉ";
  const shift = shiftOf(slot, dayFor);
  if (!isBookable(shift, slot.ngay)) return "ca đóng";
  const sameDay = others.filter((other) => other.slot?.ngay === slot.ngay);
  if (sameDay.some((other) => other.petKey === petKey && other.combo !== combo)) return "trùng ngày combo và dịch vụ lẻ";
  const sameSlot = [session, ...sameDay.filter((other) => other.slot.maCa === slot.maCa)];
  if (new Set(sameSlot.map((item) => item.petKey)).size > shift.slotConLai) return "hết chỗ";
  if (sameSlot.reduce((sum, item) => sum + (item.minutes || 0), 0) > shift.phutConLai) return "không đủ phút";
  return "";
}

// Suggests `count` slots after the `kept` ones: usual shift, then later and earlier shifts of that day, then the next days.
export function suggestSlots({ session, count, gap, kept = [], others, stay, dayFor }) {
  const usual = kept[0] ?? stay.from;
  const usualStart = shiftOf(usual, dayFor)?.gioBatDau ?? "";
  const place = (from, until) => {
    for (let ngay = from; ngay <= until && ngay <= stay.to.ngay; ngay = addDays(ngay, 1)) {
      const shifts = [...(dayFor(ngay)?.ca ?? [])].sort((a, b) => a.gioBatDau.localeCompare(b.gioBatDau));
      const free = [
        ...shifts.filter(({ maCa }) => maCa === usual.maCa),
        ...shifts.filter(({ gioBatDau }) => gioBatDau > usualStart),
        ...shifts,
      ].find(({ maCa }) => !slotIssue({ ...session, slot: { ngay, maCa } }, others, stay, dayFor));
      if (free) return { ngay, maCa: free.maCa };
    }
    return null;
  };
  const slots = kept.length ? [...kept] : [place(stay.from.ngay, stay.to.ngay)];
  while (slots.length < count) {
    const previous = slots.at(-1);
    slots.push(previous && place(addDays(previous.ngay, gap), addDays(previous.ngay, MAX_GAP)));
  }
  return slots;
}

// Checks every session in order, so only the one that breaks a rule is named. `index` counts per pet and item.
export function planIssues(sessions, stay, dayFor) {
  const accepted = [];
  const seen = new Map();
  return sessions.flatMap((session) => {
    const key = `${session.petKey}:${session.itemKey}`;
    const earlier = seen.get(key) ?? [];
    seen.set(key, [...earlier, session]);
    const gap = nights(earlier.at(-1)?.slot?.ngay, session.slot?.ngay);
    const message = !session.slot
      ? "chưa có ca"
      : slotIssue(session, accepted, stay, dayFor)
        || (gap < 1 || gap > MAX_GAP ? "phải cách buổi trước 1–7 ngày" : "");
    if (!message) accepted.push(session);
    return message ? [{ petKey: session.petKey, itemKey: session.itemKey, index: earlier.length, message }] : [];
  });
}
