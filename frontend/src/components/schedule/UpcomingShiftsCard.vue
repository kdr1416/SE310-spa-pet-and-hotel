<template>
  <section
    aria-labelledby="upcoming-shifts-heading"
    data-testid="upcoming-shifts-card"
    class="rounded-2xl border border-app-border bg-white p-4 shadow-2xs space-y-3"
  >
    <div class="flex items-center justify-between gap-2 border-b border-stone-100 pb-2.5">
      <div class="flex items-center gap-2">
        <span class="h-2.5 w-2.5 rounded-full bg-emerald-500" aria-hidden="true" />
        <h3 id="upcoming-shifts-heading" class="font-heading text-sm font-extrabold text-slate-900">
          Ca sắp tới
        </h3>
      </div>
      <span class="text-xs font-medium text-stone-500">Tối đa 3 ca đã chốt</span>
    </div>

    <EmptyState
      v-if="!upcomingShifts.length"
      title="Chưa có ca sắp tới"
      description="Bạn chưa có ca làm việc nào được duyệt từ hôm nay trở đi."
      icon="pi pi-calendar"
    />

    <ul v-else class="grid gap-2.5 sm:grid-cols-3">
      <li
        v-for="item in upcomingShifts"
        :key="item.maDangKy"
        :data-testid="`upcoming-shift-${item.maDangKy}`"
        class="rounded-xl border border-emerald-200 bg-emerald-50/40 p-3 space-y-1.5 text-xs"
      >
        <div class="flex items-center justify-between gap-2">
          <strong class="font-heading text-sm font-bold text-slate-900">
            {{ shiftName(item.maCa) }}
          </strong>
          <StatusBadge domain="ShiftRegistrationState" :value="item.trangThai" :show-dot="false" />
        </div>
        <p class="font-semibold text-slate-700 tabular-nums">
          {{ formatDisplayDate(item.ngay) }}
          <span v-if="shiftHours(item.maCa)" class="text-stone-500"> · {{ shiftHours(item.maCa) }}</span>
        </p>
        <p class="text-stone-600">
          Thú cưng được gán: <strong>{{ item.soPetDuocGan ?? 0 }}</strong> bé
        </p>
      </li>
    </ul>
  </section>
</template>

<script setup>
import { computed, onBeforeUnmount, onMounted, ref } from "vue";
import EmptyState from "@/components/shared/EmptyState.vue";
import StatusBadge from "@/components/shared/StatusBadge.vue";
import { localDate, localTime } from "@/utils/dates";
import { formatTime } from "@/utils/formatters";

const props = defineProps({
  registrations: { type: Array, default: () => [] },
  shifts: { type: Array, default: () => [] },
  todayIso: { type: String, default: "" },
  nowTime: { type: String, default: "" },
});

const nowMs = ref(Date.now());
let timerId = null;

onMounted(() => {
  timerId = setInterval(() => {
    nowMs.value = Date.now();
  }, 30_000);
});

onBeforeUnmount(() => {
  if (timerId != null) {
    clearInterval(timerId);
    timerId = null;
  }
});

const effectiveTodayIso = computed(() => props.todayIso || localDate(new Date(nowMs.value)));
const effectiveNowTime = computed(() => props.nowTime || localTime(new Date(nowMs.value)));

function findShift(maCa) {
  return props.shifts.find((s) => s.maCa === maCa) ?? null;
}

const upcomingShifts = computed(() => {
  const today = effectiveTodayIso.value;
  const nowTime = effectiveNowTime.value;
  return [...props.registrations]
    .filter((r) => {
      if (r.trangThai !== "APPROVED") return false;
      if (r.ngay > today) return true;
      if (r.ngay < today) return false;
      const shift = findShift(r.maCa);
      if (!shift?.gioKetThuc) return true;
      return shift.gioKetThuc > nowTime;
    })
    .sort((a, b) => {
      const dateCmp = a.ngay.localeCompare(b.ngay);
      if (dateCmp !== 0) return dateCmp;
      const sa = findShift(a.maCa);
      const sb = findShift(b.maCa);
      const startCmp = (sa?.gioBatDau ?? "").localeCompare(sb?.gioBatDau ?? "");
      if (startCmp !== 0) return startCmp;
      const endCmp = (sa?.gioKetThuc ?? "").localeCompare(sb?.gioKetThuc ?? "");
      if (endCmp !== 0) return endCmp;
      return a.maCa - b.maCa || a.maDangKy - b.maDangKy;
    })
    .slice(0, 3);
});

function shiftName(maCa) {
  return props.shifts.find((s) => s.maCa === maCa)?.tenCa ?? "Ca làm việc";
}

function shiftHours(maCa) {
  const s = props.shifts.find((x) => x.maCa === maCa);
  if (!s?.gioBatDau || !s?.gioKetThuc) return "";
  return `${formatTime(s.gioBatDau)}–${formatTime(s.gioKetThuc)}`;
}

function formatDisplayDate(iso) {
  if (!iso || iso.length < 10) return iso ?? "";
  const dows = ["CN", "T2", "T3", "T4", "T5", "T6", "T7"];
  const d = new Date(`${iso}T00:00:00Z`);
  return `${dows[d.getUTCDay()]}, ${iso.slice(8, 10)}/${iso.slice(5, 7)}/${iso.slice(0, 4)}`;
}
</script>
