<template>
  <div data-testid="next-shift" class="flex flex-wrap items-center gap-x-4 gap-y-1 rounded-2xl border border-app-border bg-white px-4 py-3 text-sm text-stone-700">
    <template v-if="failed">
      <span role="alert">Chưa tải được ca tiếp theo</span>
      <button type="button" class="btn min-h-11" @click="emit('retry')">Tải lại</button>
    </template>
    <template v-else-if="next">
      <span>{{ current ? "Ca hiện tại" : "Ca tiếp theo" }}</span>
      <strong class="text-slate-900 tabular-nums" :data-testid="'upcoming-shift-' + next.reg.maDangKy">
        {{ dayText(next.reg.ngay).replace(/^thứ/, "Thứ") }}, {{ shiftText(next.shift) }}
        <template v-if="next.shift.gioBatDau">{{ next.shift.gioBatDau.slice(0, 5) }}–{{ next.shift.gioKetThuc.slice(0, 5) }}</template>
      </strong>
      <span v-if="next.reg.soPetDuocGan > 0">{{ next.reg.soPetDuocGan }} bé được giao</span>
    </template>
    <span v-else>Chưa có ca đã chốt trong 90 ngày tới</span>
  </div>
</template>

<script setup>
import { computed } from "vue";
import { dayText, nextShift, shiftText } from "@/utils/workSchedule";

const props = defineProps({ regs: Array, shifts: Array, clock: Object, failed: Boolean });
const emit = defineEmits(["retry"]);
const next = computed(() => nextShift(props.regs, props.shifts, props.clock));
const current = computed(() => next.value?.reg.ngay === props.clock.today &&
  next.value.shift.gioBatDau <= props.clock.time);
</script>
