<template>
  <span
    class="inline-flex items-center gap-1.5 rounded-full border px-2.5 py-0.5 text-xs font-medium leading-5"
    :class="badge.colorClass"
  >
    <span
      v-if="showDot"
      aria-hidden="true"
      class="h-1.5 w-1.5 shrink-0 rounded-full"
      :class="badge.dotClass"
    />
    <span>{{ customLabel || badge.label }}</span>
  </span>
</template>

<script setup>
import { computed } from "vue";
import { getEnumBadge } from "@/utils/formatters";

const props = defineProps({
  domain: { type: String, default: "" },
  value: { type: String, default: "" },
  customLabel: { type: String, default: "" },
  showDot: { type: Boolean, default: true },
});

const badge = computed(() => getEnumBadge(props.domain, props.value));
</script>
