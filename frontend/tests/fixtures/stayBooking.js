import { flushPromises } from "@vue/test-utils";
import StayCalendar from "@/components/booking/StayCalendar.vue";
import { addDays, nights } from "@/utils/dates";

export const morning = { maCa: 1, tenCa: "Sáng", gioBatDau: "08:00:00", gioKetThuc: "12:00:00", moNhanKhach: true, slotConLai: 4, phutConLai: 480 };
export const afternoon = { maCa: 2, tenCa: "Chiều", gioBatDau: "13:00:00", gioKetThuc: "17:00:00", moNhanKhach: true, slotConLai: 4, phutConLai: 480 };

// maKhungGio = <day number in the range><maCa>, e.g. 21 is the morning of the third day.
export function stayDays({ tuNgay, denNgay }, { closed = [], rooms = {}, roomIds = [2], shifts = {} } = {}) {
  return Array.from({ length: nights(tuNgay, denNgay) + 1 }, (_, i) => {
    const ngay = addDays(tuNgay, i);
    const ngayNghi = closed.includes(ngay);
    return {
      ngay,
      ngayNghi,
      ca: [morning, afternoon].map((shift) => ({
        ...shift, maKhungGio: i * 10 + shift.maCa, ...(ngayNghi ? { moNhanKhach: false } : {}), ...shifts[`${ngay}-${shift.maCa}`],
      })),
      phong: roomIds.map((maLoaiPhong) => ({ maLoaiPhong, ngay, suatConLai: [rooms[ngay]?.[maLoaiPhong], rooms[ngay], 3].find(Number.isInteger) })),
    };
  });
}
export const stayResponse = (options) => async (range) => ({ success: true, data: stayDays(range, options) });

// Steps 1 and 2 use the same submit button to move on.
export async function next(wrapper) {
  await wrapper.get("form").trigger("submit");
  await flushPromises();
}

const get = (wrapper, id) => wrapper.get(`[data-testid="${id}"]`);
const calendar = (wrapper) => wrapper.findComponent(StayCalendar);

// The calendar sets the intake day first, then the return day. Keys look like "2035-01-02-1" (day, shift).
export async function pickSlot(wrapper, key) {
  if (calendar(wrapper).props("picking") === "to") await get(wrapper, `day-${calendar(wrapper).props("from")}`).trigger("click");
  await get(wrapper, `day-${key.slice(0, 10)}`).trigger("click");
  await get(wrapper, `shift-${key.slice(11)}`).setValue();
}
export async function pickReturn(wrapper, ngay, maCa) {
  if (calendar(wrapper).props("picking") === "from") await get(wrapper, `day-${calendar(wrapper).props("from")}`).trigger("click");
  await get(wrapper, `day-${ngay}`).trigger("click");
  if (maCa) await get(wrapper, `checkout-shift-${maCa}`).setValue();
}
export function toggle(wrapper, id, index = 0) {
  const box = wrapper.findAll(`[data-testid="${id}"]`)[index];
  return box.setValue(!box.element.checked);
}
