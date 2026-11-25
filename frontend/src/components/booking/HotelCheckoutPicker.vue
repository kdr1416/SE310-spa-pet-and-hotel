<template>
  <div class="space-y-2.5 rounded-lg border border-stone-200 bg-stone-50/60 p-3">
    <div class="flex flex-wrap items-center justify-between gap-2">
      <h4 class="text-xs font-semibold text-zinc-900">Trả thú cưng (Hotel)</h4>
      <button
        type="button"
        data-testid="checkout-other-day"
        class="min-h-[44px] text-xs font-medium text-orange-700 underline underline-offset-2 hover:text-orange-800 focus-visible:outline-2 focus-visible:outline-teal-600"
        :disabled="disabled"
        @click="showOtherDay = !showOtherDay"
      >
        Ngày khác…
      </button>
    </div>

    <div class="flex flex-wrap gap-2">
      <button
        v-for="row in candidateRows"
        :key="row.ngay"
        type="button"
        class="min-h-[44px] rounded-lg border px-3 py-2 text-xs transition-colors tabular-nums focus-visible:outline-2 focus-visible:outline-teal-600"
        :data-testid="`checkout-${row.ngay}`"
        :aria-pressed="modelValue === row.ngay ? 'true' : 'false'"
        :disabled="disabled || isClosed(row)"
        :class="chipClass(row)"
        @click="selectCheckout(row)"
      >
        <span class="font-semibold text-zinc-900">{{ row.label }}</span>
        <span class="ml-1.5 text-stone-600">
          · {{ isClosed(row) ? "nghỉ" : `${nightCount(row.ngay)} đêm` }}
        </span>
      </button>
    </div>

    <div v-if="showOtherDay" class="max-w-xs">
      <label class="label text-xs">
        Chọn ngày trả Hotel
        <input
          v-model="otherDate"
          data-testid="checkout-date"
          type="date"
          class="field min-h-[44px] tabular-nums"
          :min="minCheckout"
          :max="lastDay"
          :disabled="disabled"
          @change="onOtherDateChange"
        />
      </label>
    </div>

    <p v-if="adjustedMessage" role="status" class="text-xs font-medium text-orange-800 tabular-nums">
      {{ adjustedMessage }}
    </p>

    <p class="text-xs text-stone-600">
      Giờ trả cụ thể: nhân viên sẽ liên hệ xác nhận.
    </p>
  </div>
</template>

<script setup>
import { computed, ref, watch } from "vue";
import { firstOpenCheckout } from "@/composables/useBookingSlots";
import { addDays, dateLabel, nights } from "@/utils/dates";

const props = defineProps({
  rows: { type: Array, default: () => [] },
  intakeDate: { type: String, required: true },
  modelValue: { type: String, default: "" },
  lastDay: { type: String, required: true },
  disabled: { type: Boolean, default: false },
});

const emit = defineEmits(["update:modelValue", "add-day", "adjusted"]);

const showOtherDay = ref(false);
const otherDate = ref("");
const adjustedMessage = ref("");

const minCheckout = computed(() => addDays(props.intakeDate, 1));

const candidateRows = computed(() =>
  [...props.rows]
    .filter((row) => row.ngay > props.intakeDate)
    .sort((a, b) => a.ngay.localeCompare(b.ngay)),
);

function isClosed(row) {
  return row.status === "ready" && !row.open;
}

function nightCount(ngay) {
  return nights(props.intakeDate, ngay);
}

function chipClass(row) {
  if (isClosed(row)) {
    return "cursor-not-allowed border-stone-200 bg-stone-100 text-stone-400";
  }
  if (props.modelValue === row.ngay) {
    return "border-orange-700 bg-orange-50 text-zinc-900";
  }
  return "border-stone-200 bg-white hover:border-orange-400";
}

function selectCheckout(row) {
  if (props.disabled || isClosed(row)) return;
  adjustedMessage.value = "";
  emit("update:modelValue", row.ngay);
}

function onOtherDateChange() {
  const picked = otherDate.value;
  if (!picked || picked <= props.intakeDate) return;
  adjustedMessage.value = "";
  const existing = props.rows.find((row) => row.ngay === picked);
  if (!existing) {
    emit("add-day", picked);
    return;
  }
  if (!isClosed(existing)) {
    emit("update:modelValue", picked);
  }
}

watch(
  () => props.intakeDate,
  (newIntake) => {
    if (!newIntake || !props.modelValue || props.modelValue > newIntake) return;
    const next = firstOpenCheckout(props.rows, newIntake) || addDays(newIntake, 1);
    adjustedMessage.value = `Đã dời ngày trả sang ${dateLabel(next).slice(0, 5)}.`;
    emit("update:modelValue", next);
    emit("adjusted", next);
  },
);
</script>
