export function localDate(date = new Date()) {
  return new Intl.DateTimeFormat("en-CA", {
    timeZone: "Asia/Ho_Chi_Minh",
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
  }).format(date);
}
export function localTime(date = new Date()) {
  return new Intl.DateTimeFormat("en-GB", {
    timeZone: "Asia/Ho_Chi_Minh",
    hour: "2-digit",
    minute: "2-digit",
    second: "2-digit",
    hourCycle: "h23",
  }).format(date);
}
export function localHourMinute(date = new Date()) {
  return new Intl.DateTimeFormat("en-GB", {
    timeZone: "Asia/Ho_Chi_Minh",
    hour: "2-digit",
    minute: "2-digit",
    hourCycle: "h23",
  }).format(date);
}
export function dateNumber(value) {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value || "")) return NaN;
  const n = Date.parse(value + "T00:00:00Z");
  return Number.isFinite(n) && new Date(n).toISOString().slice(0, 10) === value
    ? n
    : NaN;
}
export function addDays(date, n) {
  return new Date(dateNumber(date) + n * 86400000).toISOString().slice(0, 10);
}
export function nights(start, end) {
  return (dateNumber(end) - dateNumber(start)) / 86400000;
}
// Days whose room unit a stay holds: [start, end), or the day itself for a same-day stay.
export function heldNights(start, end) {
  const count = nights(start, end);
  return Array.from({ length: count === 0 ? 1 : Math.max(0, count || 0) }, (_, i) => addDays(start, i));
}
export function weekDays(date = localDate()) {
  const day = new Date(dateNumber(date)).getUTCDay();
  const monday = addDays(date, -((day + 6) % 7));
  return Array.from({ length: 7 }, (_, i) => addDays(monday, i));
}
export function dateLabel(date) {
  return date?.split("-").reverse().join("/") || "—";
}
export function weekdayLabel(date) {
  if (!Number.isFinite(dateNumber(date))) return "—";
  const day = new Date(dateNumber(date)).getUTCDay();
  return `${day === 0 ? "Chủ nhật" : "Thứ " + ["", "Hai", "Ba", "Tư", "Năm", "Sáu", "Bảy"][day]} · ${dateLabel(date)}`;
}
const SHORT_WEEKDAYS = ["CN", "T2", "T3", "T4", "T5", "T6", "T7"];
export const shortDate = (date) => dateLabel(date).slice(0, 5);
export const shortDay = (date) => `${SHORT_WEEKDAYS[new Date(dateNumber(date)).getUTCDay()]} ${shortDate(date)}`;
