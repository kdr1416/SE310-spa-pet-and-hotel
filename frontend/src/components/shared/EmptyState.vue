<template>
  <div
    role="status"
    class="flex flex-col items-center justify-center rounded-2xl border border-dashed border-slate-300 bg-slate-50/60 px-6 py-10 text-center"
  >
    <div
      v-if="icon"
      aria-hidden="true"
      class="mb-3 flex h-11 w-11 items-center justify-center rounded-full bg-slate-100 text-slate-600"
    >
      <i :class="icon" class="text-lg" />
    </div>
    <h3 class="text-base font-semibold text-slate-800">{{ title }}</h3>
    <p v-if="description" class="mt-1 max-w-md text-sm text-slate-600">
      {{ description }}
    </p>
    <div v-if="$slots.action" class="mt-4">
      <slot name="action" />
    </div>
  </div>
</template>

<script setup>
defineProps({
  title: { type: String, default: "Chưa có dữ liệu" },
  description: { type: String, default: "" },
  icon: { type: String, default: "pi pi-inbox" },
});
</script>
