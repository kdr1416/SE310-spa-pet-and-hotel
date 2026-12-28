import { localDate } from "@/utils/dates";

function vnTime(now = new Date()) {
  return new Intl.DateTimeFormat("en-GB", {
    timeZone: "Asia/Ho_Chi_Minh",
    hour: "2-digit",
    minute: "2-digit",
    second: "2-digit",
    hour12: false,
  }).format(now);
}

export function isBookable(shift, ngay, now = new Date()) {
  if (!shift?.moNhanKhach || !Number.isInteger(shift.maKhungGio)) return false;
  const today = localDate(now);
  if (ngay > today) return true;
  if (ngay < today) return false;
  return String(shift.gioKetThuc || "") > vnTime(now);
}

// The shift names in the database come with and without the word "Ca".
export const shiftName = (shift) => (/^ca\s/i.test(shift?.tenCa ?? "") ? shift.tenCa : `Ca ${shift?.tenCa ?? ""}`.trim());
