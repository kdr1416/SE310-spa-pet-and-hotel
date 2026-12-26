import { nights } from "./dates";
export function weightFactor(w) {
  if (!Number.isFinite(Number(w)) || Number(w) <= 0 || Number(w) > 150)
    throw new Error("Cân nặng phải từ 0.1 đến 150kg.");
  return w < 5 ? 1 : w < 10 ? 1.3 : w < 20 ? 1.6 : 2;
}

function spaPrice(item, weight, bands) {
  if (!Array.isArray(item.bangGia)) {
    return Math.round((item.giaCombo ?? item.giaCoBan) * weightFactor(weight));
  }
  if (!Number.isFinite(weight) || weight <= 0)
    throw new Error("Cân nặng phải lớn hơn 0 kg.");
  const band = bands?.find(({ tuKg, denKg }) =>
    weight >= tuKg && (denKg === null || weight < denKg),
  );
  const price = item.bangGia.find(({ maSize }) => maSize === band?.maSize);
  if (!Number.isFinite(price?.donGia))
    throw new Error("Chưa có giá cho cân nặng của thú cưng.");
  return price.donGia;
}

export function estimatePet(pet, date, catalog) {
  const rawIds = Array.isArray(pet.serviceIds)
    ? pet.serviceIds
    : pet.serviceId
      ? [pet.serviceId]
      : [];
  const selectedServices = rawIds
    .map((id) => catalog.services.find((s) => s.id === Number(id)))
    .filter(Boolean);
  const combo = catalog.combos.find((s) => s.id === Number(pet.comboId));
  const room = catalog.rooms.find((s) => s.id === Number(pet.roomId));
  const hasSpa = pet.type !== "HOTEL",
    hasHotel = pet.type !== "SPA";
  if (
    hasSpa &&
    ((!combo && selectedServices.length === 0) ||
      combo?.isActive === false ||
      selectedServices.some((s) => s.isActive === false))
  )
    throw new Error("Chọn dịch vụ đang hoạt động.");
  if (hasSpa && !combo && selectedServices.some((s) => s.loaiDichVu === "SPA_ADVANCED"))
    throw new Error("Cắt tỉa phải chọn trong combo có tắm.");
  if (
    hasHotel &&
    (!room ||
      room.isActive === false ||
      !Number.isInteger(nights(date, pet.checkout)) ||
      nights(date, pet.checkout) <= 0)
  )
    throw new Error("Hotel cần phòng và ngày trả sau ngày nhận.");
  const weight = Number(pet.weight);
  const spa = hasSpa
    ? (combo ? spaPrice(combo, weight, catalog.khoangSize) : 0) +
      selectedServices.reduce(
        (sum, s) => sum + spaPrice(s, weight, catalog.khoangSize),
        0,
      )
    : 0;
  const hotel = hasHotel ? room.giaTheoNgay * nights(date, pet.checkout) : 0;
  const spaLabel = [
    combo?.tenCombo,
    ...selectedServices.map((s) => s.tenDichVu),
  ]
    .filter(Boolean)
    .join(" + ");
  return {
    amount: spa + hotel,
    spa,
    hotel,
    label: [
      hasSpa ? spaLabel : "",
      hasHotel ? `${room.tenPhong} · ${nights(date, pet.checkout)} đêm` : "",
    ]
      .filter(Boolean)
      .join(" + "),
  };
}
export function estimateBooking(payload, catalog) {
  const items = payload.pets.map((p) => estimatePet(p, payload.date, catalog));
  return { items, total: items.reduce((sum, item) => sum + item.amount, 0) };
}

export const PRIVATE_CARE_PER_NIGHT = 50000;
export const LATE_RETURN_FROM = "12:00";

// Mirrors StayPricing on the server: every part is rounded on its own, half away from zero.
export function estimateStay(pet, { nights: count, returnFrom = "" }, catalog) {
  const room = catalog.rooms.find(({ id }) => id === Number(pet.roomId));
  const rate = room?.giaTheoNgay ?? 0;
  const parts = {
    room: Math.round(count > 0 ? rate * count : rate / 2),
    surcharge: count > 0 && returnFrom >= LATE_RETURN_FROM ? Math.round(rate / 2) : 0,
    care: room && pet.privateCare ? PRIVATE_CARE_PER_NIGHT * Math.max(1, count) : 0,
    spa: (pet.sessions ?? []).reduce((sum, { maDichVu, maCombo }) => {
      const item = maCombo
        ? catalog.combos.find(({ id }) => id === maCombo)
        : catalog.services.find(({ id }) => id === maDichVu);
      return sum + spaPrice(item, Number(pet.weight), catalog.khoangSize);
    }, 0),
  };
  return { ...parts, amount: parts.room + parts.surcharge + parts.care + parts.spa };
}

export function estimateDeposit(total, rate) {
  return Math.round((total * Math.round(rate * 100)) / 100); // whole percent keeps halves exact
}
