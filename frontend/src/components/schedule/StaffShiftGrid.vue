<template>
  <div v-if="mode === 'week'" data-testid="staff-week-grid" class="week">
    <table :class="{ compact }" aria-label="Lịch làm việc theo tuần">
      <thead>
        <tr>
          <th scope="col">{{ compact ? "Ngày" : "Ca" }}</th>
          <th v-for="col in columns" :key="col.id" scope="col" :aria-current="col.current">
            {{ col.title }} <span>{{ col.sub }}</span>
          </th>
        </tr>
      </thead>
      <tbody>
        <tr v-for="row in rows" :key="row.id">
          <th scope="row" :aria-current="row.current">{{ row.title }} <span>{{ row.sub }}</span></th>
          <td v-for="{ day, shift, cell, key } in row.entries" :key="key">
            <span v-if="wrap" class="hours">{{ shift.tenCa }} {{ hours(shift) }}</span>
            <component
              :is="actions[cell.kind] ? 'button' : 'div'"
              class="slot" :class="cell.kind" :data-testid="'cell-' + key"
              :type="actions[cell.kind] ? 'button' : undefined"
              :disabled="actions[cell.kind] ? locked : undefined"
              :aria-label="actions[cell.kind] && actionLabel(cell, shift, day)"
              @click="activate(cell, day, shift)"
            >
              <strong>{{ sendingKey === key ? "Đang gửi" : cell.label }}</strong>
              <span v-if="cell.note && sendingKey !== key">{{ cell.note }}</span>
            </component>
          </td>
        </tr>
      </tbody>
    </table>
  </div>
  <div v-else data-testid="staff-month-grid">
    <p class="mb-3 text-sm text-stone-700">Chọn ngày để xem tuần và đăng ký ca</p>
    <div class="month">
      <b v-for="name in ['T2','T3','T4','T5','T6','T7','CN']" :key="name">{{ name }}</b>
      <button v-for="(day, i) in days" :key="day" type="button" :disabled="locked"
        :data-testid="'month-day-' + day" :aria-current="day === today ? 'date' : undefined"
        :style="!i && !compact ? { gridColumnStart: weekDays(day).indexOf(day) + 1 } : undefined"
        @click="emit('open-day', day)">
        <strong>{{ compact ? dayText(day) : day.slice(-2) }}</strong>
        <span v-for="reg in monthRegs[day]" :key="reg.maDangKy" :class="reg.trangThai">
          {{ reg.name }} · {{ reg.trangThai === "APPROVED" ? "Đã chốt" : "Chờ duyệt" }}
        </span>
      </button>
    </div>
  </div>
</template>

<script setup>
import { computed, onUnmounted, ref } from "vue";
import { shortDay, shortDate, weekDays } from "@/utils/dates";
import { dayText, shiftShort, shiftText } from "@/utils/workSchedule";

const props = defineProps({
  mode: String, days: Array, shifts: Array, cells: Object, regs: Array,
  today: String, locked: Boolean, sendingKey: String,
});
const emit = defineEmits(["register", "withdraw", "explain", "open-day"]);
const media = window.matchMedia?.("(max-width: 900px)");
const compact = ref(Boolean(media?.matches));
function updateLayout() { compact.value = media.matches; }
media?.addEventListener("change", updateLayout);
onUnmounted(() => media?.removeEventListener("change", updateLayout));

const actions = { REGISTER: "Đăng ký", DUTY: "Đăng ký trực", PENDING: "Rút yêu cầu", REJECTED: "Bị từ chối" };
function actionLabel(cell, shift, day) {
  return [actions[cell.kind], shiftText(shift), dayText(day)].join(" ");
}
function activate(cell, day, shift) {
  if (props.locked) return;
  if (cell.kind === "PENDING") emit("withdraw", cell.reg);
  if (cell.kind === "REJECTED") emit("explain", cell.reg);
  if (cell.kind === "REGISTER" || cell.kind === "DUTY") emit("register", day, shift.maCa);
}
function hours(shift) {
  return shift.gioBatDau ? shift.gioBatDau.slice(0, 5) + "–" + shift.gioKetThuc.slice(0, 5) : "";
}

const wrap = computed(() => compact.value && props.shifts.length > 3);
const dates = computed(() => props.days.map(day => ({
  id: day, title: shortDay(day).split(" ")[0], sub: shortDate(day),
  current: day === props.today ? "date" : undefined,
})));
const times = computed(() => props.shifts.map(s => ({ id: s.maCa, title: s.tenCa, sub: hours(s), shift: s })));
const columns = computed(() => wrap.value ? [{ id: "all", title: "Ca làm việc" }]
  : compact.value ? times.value : dates.value);
const rows = computed(() => {
  const [vertical, horizontal] = compact.value ? [dates.value, times.value] : [times.value, dates.value];
  return vertical.map(row => ({
    ...row,
    entries: horizontal.map(col => {
      const day = compact.value ? row.id : col.id;
      const shift = compact.value ? col.shift : row.shift;
      return { day, shift, cell: props.cells[day][shift.maCa], key: day + "-" + shift.maCa };
    }),
  }));
});
const monthRegs = computed(() => {
  const result = {};
  for (const reg of props.regs) {
    if (reg.trangThai === "REJECTED") continue;
    const shift = props.shifts.find(s => s.maCa === reg.maCa);
    (result[reg.ngay] ??= []).push({ ...reg, name: shift ? shiftShort(shift) : "Ca chưa rõ" });
  }
  return result;
});
</script>

<style scoped>
.week, .month { font-size: 13px; color: #334155; font-variant-numeric: tabular-nums; }
.week { overflow-x: auto; border: 1px solid #ede5da; border-radius: 14px; background: white; }
table { width: 100%; table-layout: fixed; border-collapse: collapse; min-width: 800px; }
th, td { padding: 6px; text-align: center; overflow-wrap: anywhere; }
th { padding-block: 12px; background: #fffdfa; color: #334155; }
th:first-child { width: 112px; }
th span, .hours { display: block; font-size: 12px; font-weight: 500; color: #57534e; }
tbody tr { border-top: 1px solid #f0e9df; }
[aria-current="date"] { background: #fff7ed; color: #9a3412; }
.slot { display: grid; width: 100%; min-height: 62px; align-content: center; padding: 5px; border: 1px solid transparent; border-radius: 10px; line-height: 1.4; color: #57534e; }
div.slot:not(.APPROVED) strong { font-weight: 500; }
.REGISTER, .DUTY { border: 1px dashed #a8a29e; }
.APPROVED { background: #ecfdf5; border-color: #a7f3d0; color: #065f46; }
.PENDING { background: #fffbeb; border-color: #fde68a; color: #92400e; }
.REJECTED { background: #fff1f2; border-color: #fecdd3; color: #9f1239; }
.month { display: grid; grid-template-columns: repeat(7,minmax(0,1fr)); gap: 5px; text-align: center; }
.month button { background: white; border: 1px solid #e7e5e4; border-radius: 10px; padding: 7px; min-height: 84px; display: grid; align-content: start; text-align: left; gap: 4px; overflow-wrap: anywhere; }
.month button[aria-current] { border-color: theme('colors.primary.500'); background: #fff7ed; }
.month span { border-radius: 5px; padding: 3px; }
button { transition: background-color 180ms, border-color 180ms; }
button:enabled:hover { border-color: theme('colors.primary.500'); background: #fff7ed; color: #9a3412; }
button:focus-visible { outline: 2px solid #9a3412; outline-offset: 1px; }
button:disabled { cursor: wait; }
.compact { min-width: 0; }
.compact th:first-child { width: 54px; }
.compact th, .compact td { padding: 4px 2px; }
.compact .slot { padding: 4px 2px; }
@media (max-width: 900px) {
  .month { grid-template-columns: 1fr; }
  .month b { display: none; }
  .month button { min-height: 44px; align-content: center; }
  .compact tr:has(.hours) { display: grid; grid-template-columns: 54px repeat(2, minmax(0,1fr)); align-items: stretch; }
  .compact tr:has(.hours) th { grid-row: 1 / -1; }
  .compact td:has(.hours):nth-child(even) { grid-column: 2; }
}
@media (prefers-reduced-motion: reduce) { button { transition: none; } }
</style>
