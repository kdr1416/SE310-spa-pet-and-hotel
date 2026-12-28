<template>
  <fieldset class="grid gap-3 sm:grid-cols-4">
    <legend class="label mb-1">Bảng giá theo size</legend>
    <div v-for="size in SIZES" :key="size" class="space-y-1">
      <label :for="`${baseId}-${size}`" class="label">Giá size {{ size }} (VND)</label>
      <input
        :id="`${baseId}-${size}`"
        class="field w-full"
        type="number"
        min="0"
        step="1000"
        inputmode="numeric"
        :value="priceOf(size)"
        :disabled="disabled"
        :aria-invalid="invalid.includes(size) ? 'true' : undefined"
        @input="update(size, $event.target.value)"
      />
    </div>
  </fieldset>
</template>

<script setup>
import { useId } from "vue";

const SIZES = ["S", "M", "L", "XL"];
const props = defineProps({
  modelValue: { type: Array, default: () => [] },
  disabled: { type: Boolean, default: false },
  invalid: { type: Array, default: () => [] },
});
const emit = defineEmits(["update:modelValue"]);
const baseId = useId();

function priceOf(size) {
  const value = props.modelValue.find((p) => p.maSize === size)?.donGia;
  return value == null ? "" : value;
}

function update(size, raw) {
  const donGia = raw === "" ? null : Number(raw);
  emit("update:modelValue", SIZES.map((maSize) => ({
    maSize,
    donGia: maSize === size ? donGia : props.modelValue.find((p) => p.maSize === maSize)?.donGia ?? null,
  })));
}
</script>
