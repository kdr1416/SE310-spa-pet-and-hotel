<template>
  <div class="space-y-2">
    <div
      v-for="row in rows"
      :key="row.ngay"
      role="group"
      :aria-label="weekdayLabel(row.ngay)"
      :aria-busy="row.status === 'loading' ? 'true' : undefined"
      :data-first-open="row.ngay === firstOpenDate ? 'true' : undefined"
      class="flex flex-wrap items-center gap-2 rounded-lg border px-3 py-2 text-xs transition-colors"
      :class="rowClass(row)"
    >
      <span class="w-28 shrink-0 font-semibold tabular-nums text-zinc-900">
        {{ row.label }}
      </span>

      <div v-if="row.status === 'loading'" class="flex flex-1 items-center gap-2 text-stone-500">
        <span class="h-8 w-36 animate-pulse rounded-md bg-stone-200"></span>
        <span class="h-8 w-36 animate-pulse rounded-md bg-stone-200"></span>
      </div>

      <div v-else-if="row.status === 'error'" class="flex flex-1 flex-wrap items-center justify-between gap-2 text-red-800">
        <span>Không tải được — {{ row.error || "Vui lòng thử lại." }}</span>
        <button
          type="button"
          class="btn min-h-[44px] text-xs focus-visible:outline-2 focus-visible:outline-teal-600"
          :data-testid="`slot-retry-${row.ngay}`"
          :disabled="disabled"
          @click="emit('retry', row.ngay)"
        >
          Thử lại
        </button>
      </div>

      <span v-else-if="!row.open" class="text-stone-500">
        Nghỉ nhận khách
      </span>

      <div v-else class="flex flex-1 flex-wrap gap-2">
        <button
          v-for="shift in row.shifts"
          :key="shift.maCa"
          type="button"
          class="min-h-[44px] rounded-lg border px-3 py-2 text-left text-xs transition-colors focus-visible:outline-2 focus-visible:outline-teal-600"
          :data-testid="`slot-${row.ngay}-${shift.maCa}`"
          :aria-pressed="isSelected(row.ngay, shift.maCa) ? 'true' : 'false'"
          :disabled="disabled || !isBookable(shift, row.ngay)"
          :class="chipClass(row.ngay, shift)"
          @click="selectSlot(row.ngay, shift)"
        >
          <span class="font-semibold text-zinc-900">{{ shift.tenCa }}</span>
          <span class="ml-1.5 tabular-nums text-stone-600">
            {{ formatTime(shift.gioBatDau) }}–{{ formatTime(shift.gioKetThuc) }}
          </span>
          <span
            v-if="!isBookable(shift, row.ngay)"
            class="ml-1.5 rounded bg-stone-200 px-1.5 py-0.5 text-[11px] font-medium text-stone-600"
          >
            {{ unavailableReason(shift, row.ngay) }}
          </span>
        </button>
      </div>
    </div>

    <div class="pt-1">
      <button
        type="button"
        data-testid="slot-other-day"
        class="min-h-[44px] text-xs font-medium text-orange-700 underline underline-offset-2 hover:text-orange-800 focus-visible:outline-2 focus-visible:outline-teal-600"
        :disabled="disabled"
        @click="showOtherDay = !showOtherDay"
      >
        Chọn ngày khác…
      </button>

      <div v-if="showOtherDay" class="mt-2 max-w-xs">
        <label class="label text-xs">
          Chọn ngày tiếp nhận
          <input
            v-model="otherDate"
            data-testid="date"
            type="date"
            class="field min-h-[44px] tabular-nums"
            :min="today"
            :max="lastDay"
            :disabled="disabled"
            @change="onOtherDateChange"
          />
        </label>
      </div>
    </div>
  </div>
</template>

<script setup>
import { computed, ref } from "vue";
import { isBookable } from "@/composables/useBookingSlots";
import { weekdayLabel } from "@/utils/dates";

const props = defineProps({
  rows: { type: Array, default: () => [] },
  modelValue: { type: Object, default: null },
  today: { type: String, required: true },
  lastDay: { type: String, required: true },
  disabled: { type: Boolean, default: false },
});

const emit = defineEmits(["update:modelValue", "add-day", "retry"]);

const showOtherDay = ref(false);
const otherDate = ref("");

const firstOpenDate = computed(
  () => props.rows.find((row) => row.status === "ready" && row.open)?.ngay ?? null,
);

function isSelected(ngay, maCa) {
  return props.modelValue?.ngay === ngay && props.modelValue?.maCa === maCa;
}

function selectSlot(ngay, shift) {
  if (props.disabled || !isBookable(shift, ngay)) return;
  emit("update:modelValue", { ngay, maCa: shift.maCa });
}

function formatTime(value) {
  return String(value || "").slice(0, 5);
}

function unavailableReason(shift, ngay) {
  if (!shift?.moNhanKhach || !Number.isInteger(shift.maKhungGio)) return "đóng";
  return isBookable(shift, ngay) ? "" : "hết giờ";
}

function rowClass(row) {
  if (row.status === "loading") return "min-h-[52px] border-stone-200 bg-stone-50";
  if (row.status === "error") return "border-red-200 bg-red-50/70";
  if (!row.open) return "border-stone-200 bg-stone-100/80 text-stone-500";
  if (row.ngay === firstOpenDate.value) return "border-orange-200 bg-white";
  return "border-stone-200 bg-white";
}

function chipClass(ngay, shift) {
  if (!isBookable(shift, ngay)) {
    return "cursor-not-allowed border-stone-200 bg-stone-100 text-stone-400";
  }
  if (isSelected(ngay, shift.maCa)) {
    return "border-orange-700 bg-orange-50 text-zinc-900";
  }
  return "border-stone-200 bg-white hover:border-orange-400";
}

function onOtherDateChange() {
  if (!otherDate.value) return;
  emit("add-day", otherDate.value);
}
</script>
