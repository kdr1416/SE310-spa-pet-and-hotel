<template>
  <span v-if="badge" class="inline-flex max-w-full flex-wrap items-baseline gap-x-2 gap-y-1 text-sm">
    <span class="rounded-full border px-2 py-1 font-semibold" :class="badge.colorClass">{{ badge.label }}</span>
    <span v-if="showReason && warning.lyDo" class="break-words text-stone-700">{{ warning.lyDo }}</span>
  </span>
</template>

<script setup>
import { computed } from "vue";
import { getCustomerRiskBadge } from "@/utils/formatters";

const props = defineProps({
  warning: Object,
  showReason: { type: Boolean, default: true },
});
const badge = computed(() => props.warning ? getCustomerRiskBadge(props.warning.muc) : null);
</script>
