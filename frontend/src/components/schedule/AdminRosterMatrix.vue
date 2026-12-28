<template>
  <div v-if="narrow" class="mobile-roster">
    <div class="strip" role="group" aria-label="Chọn ngày">
      <button v-for="day in days.slice(0, 7)" :key="day" type="button" :data-testid="'strip-' + day"
        :aria-pressed="selectedDay === day" :disabled="locked" @click="emit('update:selectedDay', day)">
        <b>{{ shortDay(day) }}</b><span>{{ summary(day) }}</span>
      </button>
    </div>
    <section v-for="item in counts[selectedDay]" :key="item.shift.maCa" class="border-b border-stone-200 py-4">
      <h3 class="font-bold">{{ item.shift.tenCa }}
        <span v-if="item.shift.gioBatDau">{{ item.shift.gioBatDau.slice(0,5) }}–{{ item.shift.gioKetThuc.slice(0,5) }}</span>
      </h3>
      <p v-if="item.closed">Không nhận khách</p>
      <p v-else-if="item.missing" class="text-rose-800">{{ bookedText(item.slot) }}, chưa ai được duyệt</p>
      <p v-else>{{ item.approved }} người đã chốt</p>
      <button v-for="reg in item.regs" :key="reg.maDangKy" type="button" class="registration"
        :class="reg.trangThai" :data-testid="'roster-shift-' + reg.maDangKy" :disabled="locked"
        :aria-label="label(reg)" @click="emit('open', reg)">
        {{ reg.tenNhanVien || "Nhân viên" }}, {{ status(reg) }}
      </button>
    </section>
  </div>
  <div v-else class="scroll-area" tabindex="0" role="region" aria-label="Lịch theo nhân viên">
    <table>
      <thead>
        <tr>
          <th scope="col">Nhân viên</th>
          <th v-for="day in days" :key="day" scope="col" :aria-current="day === clock.today ? 'date' : undefined">
            {{ shortDay(day) }}<span v-if="holidays.has(day)" class="block text-amber-800">Nghỉ</span>
          </th>
        </tr>
      </thead>
      <tbody>
        <tr class="counts">
          <th scope="row">Đã chốt</th>
          <td v-for="day in days" :key="day">
            <div v-for="item in counts[day]" :key="item.shift.maCa" :class="{ missing: item.missing }"
              :data-testid="'roster-count-' + day + '-' + item.shift.maCa">
              {{ shiftShort(item.shift) }} {{ item.missing ? "Thiếu" : item.approved }}
              <span v-if="item.closed" class="block">Không nhận khách</span>
            </div>
          </td>
        </tr>
        <tr v-for="person in employees" :key="person.id">
          <th scope="row">{{ person.name || "Nhân viên" }}<span class="block font-normal text-stone-600">{{ person.count }} ca đã chốt</span></th>
          <td v-for="day in days" :key="day">
            <button v-for="reg in person.byDay[day]" :key="reg.maDangKy" type="button" class="registration"
              :class="reg.trangThai" :data-testid="'roster-shift-' + reg.maDangKy" :disabled="locked"
              :aria-label="label(reg)" @click="emit('open', reg)">
              {{ shiftShort(byId.get(reg.maCa)) }} · {{ status(reg) }}
            </button>
          </td>
        </tr>
      </tbody>
    </table>
  </div>
  <p v-if="!employees.length" class="py-4 text-sm text-stone-700">Chưa có đăng ký trong khoảng này</p>
</template>

<script setup>
import { computed } from "vue";
import { shortDay } from "@/utils/dates";
import { bookedText, dayStripLabel, dayText, isUncovered, shiftShort, shiftText } from "@/utils/workSchedule";

const props = defineProps({
  days: Array, shifts: Array, regs: Array, slots: Array, closedToday: Array, holidays: Set,
  clock: Object, narrow: Boolean, selectedDay: String, locked: Boolean,
});
const emit = defineEmits(["open", "update:selectedDay"]);
const byId = computed(() => new Map(props.shifts.map(s => [s.maCa, s])));
const rows = computed(() => props.regs.filter(r =>
  r.trangThai !== "REJECTED" && byId.value.has(r.maCa) && props.days.includes(r.ngay)));
const employees = computed(() => {
  const people = new Map();
  for (const r of rows.value) {
    const person = people.get(r.maNhanVien) ?? { id: r.maNhanVien, count: 0, byDay: {} };
    person.name ||= r.tenNhanVien;
    (person.byDay[r.ngay] ??= []).push(r);
    if (r.trangThai === "APPROVED") person.count++;
    people.set(person.id, person);
  }
  return [...people.values()];
});
const counts = computed(() => {
  const result = {};
  for (const day of props.days) {
    result[day] = [];
    for (const shift of props.shifts) {
      const matches = r => r.ngay === day && r.maCa === shift.maCa;
      const regs = rows.value.filter(matches);
      const approved = regs.filter(r => r.trangThai === "APPROVED").length;
      if (shift.inactive && !(props.narrow ? regs.length : approved)) continue;
      const slot = props.slots?.find(matches) ?? props.closedToday?.find(matches);
      result[day].push({ shift, regs, approved, slot, closed: slot?.moNhanKhach === false,
        missing: isUncovered({ slot, shift, regs, clock: props.clock }) });
    }
  }
  return result;
});

function summary(day) {
  const regs = rows.value.filter(r => r.ngay === day);
  return dayStripLabel({
    holiday: props.holidays.has(day), uncovered: counts.value[day].some(item => item.missing),
    pending: regs.filter(r => r.trangThai === "PENDING").length,
    approved: new Set(regs.filter(r => r.trangThai === "APPROVED").map(r => r.maNhanVien)).size,
  });
}
function status(reg) {
  if (reg.trangThai === "PENDING") return "Chờ duyệt";
  return reg.soPetDuocGan > 0 ? reg.soPetDuocGan + " bé" : "Đã chốt";
}
function label(reg) {
  const state = reg.trangThai === "PENDING" ? "chờ duyệt" : "đã chốt";
  return `${reg.tenNhanVien || "Nhân viên"}, ${shiftText(byId.value.get(reg.maCa))} ${dayText(reg.ngay)}, ${state}`;
}
</script>

<style scoped>
.scroll-area { overflow-x: auto; border: 1px solid #e7e5e4; border-radius: 14px; background: white; }
table { width: 100%; border-collapse: separate; border-spacing: 0; text-align: left; font-size: 13px; }
td, th { min-width: 132px; border-bottom: 1px solid #f0e9df; padding: 10px; overflow-wrap: anywhere; }
th { background: #fffdfa; }
th:first-child { position: sticky; left: 0; z-index: 1; min-width: 154px; max-width: 180px; border-right: 1px solid #e7e5e4; }
th[aria-current] { color: #9a3412; background: #fff7ed; }
.counts { background: #fafaf9; }
.counts div { padding: 3px; }
.missing { color: #9f1239; background: #fff1f2; font-weight: 700; border-radius: 6px; }
.registration { display: block; width: 100%; min-height: 44px; margin: 4px 0; padding: 6px; text-align: left; border-radius: 9px; border: 1px solid; font-weight: 600; overflow-wrap: anywhere; }
.PENDING { background: #fffbeb; border-color: #fde68a; color: #92400e; }
.APPROVED { background: #ecfdf5; border-color: #a7f3d0; color: #065f46; }
.mobile-roster { overflow-wrap: anywhere; font-size: 14px; }
.strip { display: grid; grid-template-columns: repeat(7,minmax(0,1fr)); gap: 2px; }
.strip button { min-height: 64px; background: white; border: 1px solid #d6d3d1; border-radius: 8px; font-size: 12px; }
.strip b { display: block; white-space: pre-line; word-spacing: 20px; }
.strip [aria-pressed=true] { background: #fff7ed; border-color: theme('colors.primary.500'); color: #9a3412; }
button:enabled:hover { border-color: theme('colors.primary.500'); }
button:focus-visible, .scroll-area:focus-visible { outline: 2px solid #9a3412; outline-offset: -2px; }
@media (prefers-reduced-motion: no-preference) { button { transition: border-color 180ms, background-color 180ms; } }
</style>
