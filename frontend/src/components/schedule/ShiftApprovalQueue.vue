<template>
  <div v-if="failed" role="alert">
    Chưa tải được danh sách chờ duyệt
    <button type="button" class="btn min-h-11" :disabled="locked" @click="emit('retry')">Tải lại</button>
  </div>
  <div v-else class="text-sm">
    <ul class="divide-y divide-stone-200">
      <li v-for="reg in regs" :key="reg.maDangKy" class="space-y-2 py-4">
        <strong class="block text-base text-slate-900">{{ reg.tenNhanVien || "Nhân viên" }}</strong>
        <p>{{ description(reg) }}</p>
        <p v-if="missing(reg)" class="font-semibold text-rose-800">{{ bookedText(missing(reg)) }}, chưa ai được duyệt</p>
        <div class="flex flex-wrap justify-end gap-2">
          <button class="btn min-h-11" type="button" :data-testid="'reject-' + reg.maDangKy"
            :disabled="locked" @click="emit('reject', reg)">Từ chối</button>
          <button v-if="!byId.get(reg.maCa)?.inactive" class="btn-primary min-h-11" type="button"
            :data-testid="'approve-' + reg.maDangKy" :disabled="locked" @click="emit('approve', reg)">Duyệt</button>
        </div>
      </li>
    </ul>
    <details v-if="rejected.length" data-testid="rejected-list" class="border-t border-stone-200">
      <summary class="cursor-pointer py-3 font-semibold">Đã từ chối ({{ rejected.length }})</summary>
      <p v-for="row in rejected" :key="row.maDangKy" class="py-2">
        {{ row.tenNhanVien || "Nhân viên" }} · {{ description(row) }}
      </p>
    </details>
  </div>
</template>

<script setup>
import { computed } from "vue";
import { bookedText, dayText, shiftText } from "@/utils/workSchedule";

const props = defineProps({ regs: Array, rejected: Array, shifts: Array, uncovered: Array, failed: Boolean, locked: Boolean });
const emit = defineEmits(["approve", "reject", "retry"]);
const byId = computed(() => new Map(props.shifts.map(s => [s.maCa, s])));
function description(reg) {
  return dayText(reg.ngay) + ", " + shiftText(byId.value.get(reg.maCa));
}
function missing(reg) {
  return props.uncovered.find(s => s.ngay === reg.ngay && s.maCa === reg.maCa);
}
</script>
