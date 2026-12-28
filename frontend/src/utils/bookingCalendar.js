import { addDays, dateNumber, localHourMinute, nights, shortDate } from "@/utils/dates";
import { normalizeSearch } from "@/utils/employeeLabels";

export const BOOKING_STATES = ["PENDING", "CONFIRMED", "IN_PROGRESS", "COMPLETED", "CANCELLED"];
export const CALENDAR_FILTERS = ["ALL", "PENDING", "CONFIRMED", "IN_PROGRESS", "READY", "COMPLETED", "CANCELLED"];

const WEEKDAYS = ["Chủ nhật", "Thứ hai", "Thứ ba", "Thứ tư", "Thứ năm", "Thứ sáu", "Thứ bảy"];
const SPECIES_LABELS = { CHO: "chó", MEO: "mèo" };
const PRESERVED_PET_KEYS = ["loaiPet", "sizeDuKien", "ghiChuDiUng", "ghiChuDiUngTheoDon"];

export function weekDates(start) {
  return Array.from({ length: 7 }, (_, i) => addDays(start, i));
}

export function dayText(date) {
  const ms = dateNumber(date);
  if (!Number.isFinite(ms)) return "—";
  const day = new Date(ms).getUTCDay();
  return `${WEEKDAYS[day]} ${shortDate(date)}`;
}

export function displayState(booking) {
  if (booking?.trangThai !== "IN_PROGRESS") return booking?.trangThai;
  const active = (booking.thuCung ?? []).filter((pet) => pet.trangThai !== "CANCELLED");
  if (
    active.length > 0 &&
    active.every((pet) => pet.trangThai === "READY" || pet.trangThai === "DONE") &&
    active.some((pet) => pet.trangThai === "READY")
  ) {
    return "READY";
  }
  return "IN_PROGRESS";
}

export function uniqueBookings(bookings) {
  const map = new Map();
  for (const booking of bookings ?? []) {
    const prev = map.get(booking.maDon);
    if (!prev || BOOKING_STATES.indexOf(booking.trangThai) > BOOKING_STATES.indexOf(prev.trangThai)) {
      map.set(booking.maDon, booking);
    }
  }
  return [...map.values()];
}

export function groupByShift(bookings, shifts = []) {
  const groups = new Map();
  for (const shift of shifts ?? []) {
    const key = String(shift.gioBatDau ?? "").slice(0, 5);
    if (!key) continue;
    groups.set(key, {
      key,
      tenCa: shift.tenCa,
      gioBatDau: shift.gioBatDau,
      gioKetThuc: shift.gioKetThuc ?? null,
      bookings: [],
    });
  }

  for (const booking of bookings ?? []) {
    const raw = booking.thoiGianBatDau ?? booking.batDauDuKien;
    const ms = raw ? Date.parse(raw) : NaN;
    const key = Number.isFinite(ms) ? localHourMinute(new Date(ms)) : "--:--";
    if (!groups.has(key)) {
      groups.set(key, {
        key,
        tenCa: key === "--:--" ? "Chưa rõ giờ" : `Bắt đầu ${key}`,
        gioBatDau: key,
        gioKetThuc: null,
        bookings: [],
      });
    }
    groups.get(key).bookings.push(booking);
  }

  const ordered = [...groups.values()].sort(
    (a, b) => (a.key === "--:--" ? 1 : 0) - (b.key === "--:--" ? 1 : 0) || a.key.localeCompare(b.key),
  );
  for (const group of ordered) {
    group.bookings.sort(
      (a, b) =>
        (a.trangThai === "CANCELLED" ? 1 : 0) - (b.trangThai === "CANCELLED" ? 1 : 0) ||
        (a.maDon ?? 0) - (b.maDon ?? 0),
    );
  }
  return ordered;
}

export function countStates(bookings, failures = []) {
  const counts = Object.fromEntries(CALENDAR_FILTERS.map((key) => [key, 0]));
  for (const booking of bookings ?? []) {
    const state = displayState(booking);
    if (Object.hasOwn(counts, state)) counts[state]++;
    counts.ALL++;
  }
  const failed = new Set(failures ?? []);
  if (failed.size > 0) {
    counts.ALL = null;
    for (const state of failed) {
      if (Object.hasOwn(counts, state)) counts[state] = null;
      if (state === "IN_PROGRESS") counts.READY = null;
    }
  }
  return counts;
}

export function isMissing(filter, failures = []) {
  const list = failures ?? [];
  if (!list.length) return false;
  if (filter === "ALL") return true;
  if (filter === "READY") return list.includes("IN_PROGRESS");
  return list.includes(filter);
}

export function matchesFilter(booking, filter) {
  return !filter || filter === "ALL" || displayState(booking) === filter;
}

export function matchesSearch(booking, text) {
  const query = normalizeSearch(text).trim();
  if (!query) return true;
  const candidates = [
    booking?.khachHang?.tenKhachHang,
    booking?.khachHang?.hoTen,
    booking?.lienHe?.hoTen,
    booking?.khachHang?.soDienThoai,
    booking?.lienHe?.soDienThoai,
    booking?.trackingCode,
    booking?.maDon != null ? String(booking.maDon) : "",
    ...(booking?.thuCung ?? []).map((pet) => pet?.tenThuCung),
  ];
  return candidates.some((value) => value && normalizeSearch(value).includes(query));
}

export function isPast(booking, now) {
  const raw = booking?.thoiGianBatDau ?? booking?.batDauDuKien;
  const ms = raw ? Date.parse(raw) : NaN;
  return Number.isFinite(ms) && ms < now.getTime();
}

export function queueOrder(bookings, now) {
  const timeOf = (booking) => {
    const ms = Date.parse(booking?.thoiGianBatDau ?? booking?.batDauDuKien ?? "");
    return Number.isFinite(ms) ? ms : Number.MAX_SAFE_INTEGER;
  };
  return [...(bookings ?? [])].sort((a, b) => {
    const pastDiff = Number(isPast(a, now)) - Number(isPast(b, now));
    if (pastDiff !== 0) return pastDiff;
    return timeOf(a) - timeOf(b) || (a.maDon ?? 0) - (b.maDon ?? 0);
  });
}

export function needsDeposit(booking) {
  return Boolean(booking?.tienCoc && booking.tienCoc.trangThaiYeuCau !== "DA_DAP_UNG");
}

export function petFacts(pet) {
  const species = SPECIES_LABELS[pet?.loaiPet] ?? "";
  let sizeText = "chưa rõ size";
  if (pet?.sizeThucTe) {
    sizeText = `size ${pet.sizeChot ?? pet.sizeThucTe}`;
  } else if (pet?.sizeDuKien) {
    sizeText = `size ${pet.sizeDuKien} dự kiến`;
  } else if (pet?.sizeChot) {
    sizeText = `size ${pet.sizeChot}`;
  }
  return [species, sizeText].filter(Boolean).join(", ");
}

export function allergyLines(pet, detailState = "ready") {
  const profile = pet?.ghiChuDiUng?.trim() || "";
  const orderNote = pet?.ghiChuDiUngTheoDon?.trim() || "";
  if (profile && orderNote) {
    if (profile.toLowerCase() === orderNote.toLowerCase()) return [profile];
    return [`Hồ sơ: ${profile}`, `Đơn này: ${orderNote}`];
  }
  if (profile) return [profile];
  if (orderNote) return [orderNote];
  if (detailState === "loading") return ["Đang tải dị ứng"];
  if (detailState === "error") return ["Chưa tải được dị ứng"];
  return ["Chưa ghi nhận"];
}

export function keepPetInfo(oldPets, newPets) {
  const oldById = new Map((oldPets ?? []).map((pet) => [pet.maChiTietDon, pet]));
  return (newPets ?? []).map((pet) => {
    const prev = oldById.get(pet.maChiTietDon);
    if (!prev) return pet;
    const merged = { ...pet };
    for (const key of PRESERVED_PET_KEYS) {
      if (!Object.hasOwn(pet, key) && Object.hasOwn(prev, key)) {
        merged[key] = prev[key];
      }
    }
    return merged;
  });
}

export function stayProgress(stay, today) {
  const rawTotal = nights(stay?.ngayNhan, stay?.ngayTra);
  const total = Number.isFinite(rawTotal) ? Math.max(0, Math.round(rawTotal)) : 0;
  const rawStayed = nights(stay?.ngayNhan, today);
  const stayed = Number.isFinite(rawStayed) ? Math.min(total, Math.max(0, Math.round(rawStayed))) : 0;
  const rawLate = nights(stay?.ngayTra, today);
  const lateDays = Number.isFinite(rawLate) ? Math.max(0, Math.round(rawLate)) : 0;
  return { total, stayed, lateDays };
}
