<template>
  <div class="rounded-2xl border border-rose-200 bg-rose-50/70 p-4">
    <ActionFeedback :error="message" />
    <div v-if="retryable" class="mt-3 flex justify-end">
      <button
        type="button"
        class="btn inline-flex items-center gap-1.5 text-sm"
        @click="$emit('retry')"
      >
        <i aria-hidden="true" class="pi pi-refresh text-xs" />
        <span>{{ retryLabel }}</span>
      </button>
    </div>
  </div>
</template>

<script setup>
import ActionFeedback from "@/components/shared/ActionFeedback.vue";

defineProps({
  message: { type: String, required: true },
  retryable: { type: Boolean, default: false },
  retryLabel: { type: String, default: "Thử lại" },
});

defineEmits(["retry"]);
</script>
