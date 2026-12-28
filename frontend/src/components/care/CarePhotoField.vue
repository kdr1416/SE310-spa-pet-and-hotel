<template>
  <div>
    <label class="relative flex min-h-16 cursor-pointer items-center justify-center gap-2 rounded-xl border-2 border-dashed p-3 text-center text-sm font-semibold transition-colors focus-within:ring-2 focus-within:ring-primary-700"
      :class="modelValue
        ? 'border-solid border-emerald-200 bg-pastel-emerald text-emerald-900'
        : 'border-stone-300 bg-app-subtle text-slate-700 hover:border-primary-500 hover:bg-primary-50'">
      <Camera :size="20" aria-hidden="true" />
      <span>{{ busy ? "Đang xử lý ảnh…" : modelValue?.name || label }}</span>
      <input type="file" class="absolute inset-0 h-full w-full cursor-pointer opacity-0" :aria-label="label"
        :disabled="disabled" :data-testid="inputTestid" accept="image/jpeg,image/png,image/webp" @change="choose" />
    </label>
    <p v-if="error" role="alert" class="text-rose-800">{{ error }}</p>
  </div>
</template>

<script setup>
import { onBeforeUnmount, ref } from "vue";
import { Camera } from "lucide-vue-next";
import { validateImage } from "@/utils/bookingRules";
import { shrinkImage } from "@/utils/shrinkImage";

defineProps({ modelValue: File, label: String, inputTestid: String, disabled: Boolean });
const emit = defineEmits(["update:modelValue", "update:busy"]);
const busy = ref(false), error = ref("");
let version = 0;
onBeforeUnmount(() => version++);

async function choose(event) {
  const original = event.target.files?.[0];
  event.target.value = "";
  const current = ++version;
  error.value = "";
  busy.value = true;
  emit("update:busy", true);
  emit("update:modelValue", null);
  const file = await shrinkImage(original);
  if (current !== version) return;
  try {
    if (file) {
      validateImage(file);
      emit("update:modelValue", file);
    }
  } catch (e) {
    error.value = e.message;
  } finally {
    busy.value = false;
    emit("update:busy", false);
  }
}
</script>
