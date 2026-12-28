<template>
  <span v-if="shouldShow" class="inline-flex max-w-full flex-wrap items-baseline gap-x-2 gap-y-1 text-sm">
    <StatusBadge domain="CustomerRiskLevel" :value="warning.muc" />
    <span v-if="showReason && warning.lyDo" class="break-words text-stone-700">{{ warning.lyDo }}</span>
  </span>
</template>

<script setup>
import { computed } from "vue";
import StatusBadge from "@/components/shared/StatusBadge.vue";
import { getCustomerRiskBadge } from "@/utils/formatters";

const props = defineProps({
  warning: Object,
  showReason: { type: Boolean, default: true },
  showNone: { type: Boolean, default: false },
});

const shouldShow = computed(() => {
  if (!props.warning?.muc) return false;
  if (props.warning.muc === "NONE") return props.showNone;
  return Boolean(getCustomerRiskBadge(props.warning.muc));
});
</script>
