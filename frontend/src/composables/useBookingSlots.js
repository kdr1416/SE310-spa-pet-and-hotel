import { ref } from "vue";
import { catalogService } from "@/services/api/catalogService";
import { addDays, dateLabel, dateNumber, localDate } from "@/utils/dates";

const SHORT_WEEKDAYS = ["CN", "T2", "T3", "T4", "T5", "T6", "T7"];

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

export function relativeLabel(ngay, today = localDate()) {
  const shortDate = dateLabel(ngay).slice(0, 5);
  if (ngay === today) return `Hôm nay ${shortDate}`;
  if (ngay === addDays(today, 1)) return `Ngày mai ${shortDate}`;
  const day = new Date(dateNumber(ngay)).getUTCDay();
  return `${SHORT_WEEKDAYS[day]} ${shortDate}`;
}

export function firstOpenCheckout(rows, intakeDate) {
  if (!Array.isArray(rows) || !intakeDate) return null;
  const found = rows.find((row) => row.ngay > intakeDate && row.open === true);
  return found ? found.ngay : null;
}

export function useBookingSlots({ days = 7, maxDays = 90 } = {}) {
  const today = localDate();
  const lastDay = addDays(today, maxDays);
  const rows = ref([]);
  const seqByDate = new Map();

  function makeRow(ngay) {
    return {
      ngay,
      label: relativeLabel(ngay, today),
      status: "loading",
      shifts: [],
      open: false,
      error: "",
    };
  }

  function rowFor(ngay) {
    return rows.value.find((row) => row.ngay === ngay);
  }

  async function fetchDay(ngay) {
    let row = rowFor(ngay);
    if (!row) {
      row = makeRow(ngay);
      rows.value.push(row);
    } else {
      row.status = "loading";
      row.error = "";
    }

    const seq = (seqByDate.get(ngay) ?? 0) + 1;
    seqByDate.set(ngay, seq);

    try {
      const response = await catalogService.getBookingOptions({ ngay });
      if (seqByDate.get(ngay) !== seq) return rowFor(ngay);
      if (response?.success === false) throw response;
      const shifts = response?.data?.ca ?? [];
      const target = rowFor(ngay);
      if (target) {
        target.shifts = shifts;
        target.open = shifts.some((shift) => isBookable(shift, ngay));
        target.status = "ready";
        target.error = "";
      }
      return target;
    } catch (e) {
      if (seqByDate.get(ngay) !== seq) return rowFor(ngay);
      const target = rowFor(ngay);
      if (target) {
        target.shifts = [];
        target.open = false;
        target.status = "error";
        target.error = e?.message || "Không tải được lịch nhận khách.";
      }
      return target;
    }
  }

  async function loadInitial() {
    const dates = Array.from({ length: days }, (_, i) => addDays(today, i));
    rows.value = dates.map((ngay) => makeRow(ngay));
    await Promise.allSettled(dates.map((ngay) => fetchDay(ngay)));
  }

  async function addDay(ngay) {
    if (!Number.isFinite(dateNumber(ngay)) || ngay < today || ngay > lastDay) {
      throw new Error(`Chỉ hỗ trợ chọn ngày từ hôm nay trong phạm vi ${maxDays} ngày tới.`);
    }
    const existing = rowFor(ngay);
    if (existing) {
      if (existing.status === "error") return fetchDay(ngay);
      return existing;
    }
    return fetchDay(ngay);
  }

  async function retry(ngay) {
    await fetchDay(ngay);
  }

  return {
    rows,
    loadInitial,
    addDay,
    retry,
    rowFor,
    today,
    lastDay,
  };
}
