<template>
  <form class="panel space-y-4" aria-label="Form khoảng cân nặng" novalidate @submit.prevent="submit">
    <p class="text-sm text-stone-700">
      Lưu sẽ thay cả bộ 4 khoảng. Không thay đổi giá của booking đã đặt: booking cũ giữ size và giá đã chốt.
    </p>
    <table class="w-full border-collapse text-left text-sm" aria-label="Khoảng cân nặng theo size">
      <thead class="bg-app-subtle">
        <tr>
          <th scope="col" class="p-3">Size</th>
          <th scope="col" class="p-3">Từ (kg)</th>
          <th scope="col" class="p-3">Đến (kg)</th>
        </tr>
      </thead>
      <tbody>
        <tr v-for="(band, index) in rows" :key="band.maSize" class="border-t border-app-border">
          <th scope="row" class="p-3 font-medium">{{ band.maSize }}</th>
          <td class="p-3">
            <label :for="`${baseId}-${band.maSize}-from`" class="sr-only">Từ kg size {{ band.maSize }}</label>
            <input :id="`${baseId}-${band.maSize}-from`" v-model.number="band.tuKg" class="field w-full" type="number" min="0" step="0.1"
              :disabled="locked" :aria-invalid="rowError(index) ? 'true' : undefined" />
          </td>
          <td class="p-3">
            <label :for="`${baseId}-${band.maSize}-to`" class="sr-only">Đến kg size {{ band.maSize }}</label>
            <input :id="`${baseId}-${band.maSize}-to`" v-model.number="band.denKg" class="field w-full" type="number" min="0" step="0.1"
              :disabled="locked || band.maSize === 'XL'" :placeholder="band.maSize === 'XL' ? 'Không giới hạn' : ''"
              :aria-invalid="rowError(index) ? 'true' : undefined" />
          </td>
        </tr>
      </tbody>
    </table>
    <p v-if="error" class="error text-sm">{{ error }}</p>
    <div class="flex justify-end gap-2">
      <button v-if="locked" type="button" class="btn-primary" :disabled="busy" @click="$emit('retry')">Thử lại</button>
      <button v-else type="submit" class="btn-primary" :disabled="busy">{{ busy ? "Đang lưu…" : "Lưu khoảng cân nặng" }}</button>
    </div>
  </form>
</template>

<script setup>
import { computed, reactive, ref, useId } from "vue";

const SIZES = ["S", "M", "L", "XL"];
const props = defineProps({
  bands: { type: Array, default: () => [] },
  busy: { type: Boolean, default: false },
  errors: { type: Object, default: () => ({}) },
  locked: { type: Boolean, default: false },
});
const emit = defineEmits(["submit", "retry"]);
const baseId = useId();

const rows = reactive(SIZES.map((maSize) => {
  const band = props.bands.find((b) => b.maSize === maSize);
  return { maSize, tuKg: band?.tuKg ?? null, denKg: maSize === "XL" ? null : band?.denKg ?? null };
}));
const invalidRows = ref([]);
const localError = ref("");
const error = computed(() => localError.value || props.errors.khoangSize || "");
const rowError = (index) => invalidRows.value.includes(index);

const isNumber = (value) => typeof value === "number" && Number.isFinite(value) && value >= 0;

function validate() {
  const bad = [];
  rows.forEach((row, index) => {
    const last = row.maSize === "XL";
    if (!isNumber(row.tuKg) || (!last && (!isNumber(row.denKg) || row.denKg <= row.tuKg))) bad.push(index);
    else if (index > 0 && rows[index - 1].denKg !== row.tuKg) bad.push(index);
  });
  invalidRows.value = bad;
  localError.value = bad.length ? "Mỗi khoảng phải có Đến > Từ, và Từ của size sau bằng Đến của size trước." : "";
  return bad.length === 0;
}

function submit() {
  if (!validate()) return;
  emit("submit", { khoangSize: rows.map((row) => ({ maSize: row.maSize, tuKg: row.tuKg, denKg: row.maSize === "XL" ? null : row.denKg })) });
}
</script>
