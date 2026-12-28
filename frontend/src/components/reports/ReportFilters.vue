<template>
  <form class="panel space-y-4" @submit.prevent="submit">
    <div class="flex flex-wrap items-center gap-2" role="group" aria-label="Chọn nhanh khoảng thời gian">
      <span class="text-xs font-semibold uppercase tracking-wide text-stone-500">Chọn nhanh:</span>
      <button
        v-for="preset in presets"
        :key="preset.id"
        type="button"
        class="btn text-xs"
        :class="activePreset === preset.id ? 'border-primary-500 bg-primary-50 text-primary-700' : ''"
        :aria-pressed="activePreset === preset.id"
        :disabled="loading"
        :data-testid="`preset-${preset.id}`"
        @click="applyPreset(preset)"
      >
        {{ preset.label }}
      </button>
    </div>

    <div class="flex flex-wrap items-end gap-3">
      <label class="label">
        Từ ngày
        <input
          v-model="localFrom"
          class="field"
          type="date"
          min="2000-01-01"
          required
          :disabled="loading"
          data-testid="filter-tu-ngay"
        />
      </label>
      <label class="label">
        Đến ngày
        <input
          v-model="localTo"
          class="field"
          type="date"
          :min="localFrom"
          required
          :disabled="loading"
          data-testid="filter-den-ngay"
        />
      </label>
      <label v-if="showGrouping" class="label">
        Nhóm theo
        <select
          v-model="localGroup"
          class="field"
          :disabled="loading"
          data-testid="filter-nhom"
        >
          <option value="ngay">Theo ngày (tối đa 92 ngày)</option>
          <option value="tuan">Theo tuần (tối đa 366 ngày)</option>
          <option value="thang">Theo tháng (tối đa 366 ngày)</option>
        </select>
      </label>
      <span v-else class="muted text-sm">Tối đa 92 ngày</span>
      <button type="submit" class="btn-primary" :disabled="loading">
        {{ loading ? "Đang tải..." : "Xem báo cáo" }}
      </button>
    </div>
  </form>
</template>

<script setup>
import { computed, ref, watch } from "vue";
import { addDays, localDate } from "@/utils/dates";

const props = defineProps({
  tuNgay: { type: String, required: true },
  denNgay: { type: String, required: true },
  nhom: { type: String, default: "ngay" },
  loading: { type: Boolean, default: false },
  showGrouping: { type: Boolean, default: true },
});

const emit = defineEmits(["apply"]);

const localFrom = ref(props.tuNgay);
const localTo = ref(props.denNgay);
const localGroup = ref(props.nhom);

watch(
  () => [props.tuNgay, props.denNgay, props.nhom],
  ([f, t, g]) => {
    localFrom.value = f;
    localTo.value = t;
    localGroup.value = g;
  },
);

function getMonthStart(today) {
  return `${today.slice(0, 7)}-01`;
}

function getQuarterStart(today) {
  const year = today.slice(0, 4);
  const month = Number(today.slice(5, 7));
  const qStartMonth = String(Math.floor((month - 1) / 3) * 3 + 1).padStart(2, "0");
  return `${year}-${qStartMonth}-01`;
}

const presets = computed(() => {
  const today = localDate();
  return [
    { id: "7d", label: "7 ngày", tuNgay: addDays(today, -6), denNgay: today },
    { id: "30d", label: "30 ngày", tuNgay: addDays(today, -29), denNgay: today },
    { id: "month", label: "Tháng này", tuNgay: getMonthStart(today), denNgay: today },
    { id: "quarter", label: "Quý này", tuNgay: getQuarterStart(today), denNgay: today },
  ];
});

const activePreset = computed(() => {
  const match = presets.value.find(
    (p) => p.tuNgay === localFrom.value && p.denNgay === localTo.value,
  );
  return match?.id || null;
});

function applyPreset(preset) {
  localFrom.value = preset.tuNgay;
  localTo.value = preset.denNgay;
  emit("apply", {
    tuNgay: localFrom.value,
    denNgay: localTo.value,
    nhom: localGroup.value,
  });
}

function submit() {
  emit("apply", {
    tuNgay: localFrom.value,
    denNgay: localTo.value,
    nhom: localGroup.value,
  });
}
</script>
