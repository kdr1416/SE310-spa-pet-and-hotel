<template>
  <div
    role="status"
    aria-live="polite"
    class="flex flex-col items-center justify-center gap-3 rounded-2xl border border-slate-200 bg-white px-6 py-10 text-center"
  >
    <i aria-hidden="true" class="pi pi-spin pi-spinner text-2xl text-primary-600" />
    <p class="text-sm font-medium text-slate-700">{{ message }}</p>
  </div>
</template>

<script setup>
defineProps({
  message: { type: String, default: "Đang tải dữ liệu…" },
});
</script>
