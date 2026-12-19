<template>
  <article
    class="rounded-2xl border p-4 shadow-card transition-shadow"
    :class="toneClasses"
    data-testid="metric-card"
  >
    <div class="flex items-start justify-between gap-2">
      <p class="text-xs font-semibold uppercase tracking-wide text-stone-600">
        {{ label }}
      </p>
      <span
        v-if="tooltip"
        class="inline-flex h-5 w-5 shrink-0 cursor-help items-center justify-center rounded-full border border-app-border bg-app-surface text-xs font-bold text-stone-600"
        :title="tooltip"
        :aria-label="tooltip"
        tabindex="0"
      >
        ?
      </span>
    </div>

    <p class="mt-2 text-2xl font-extrabold tabular-nums text-stone-900">
      {{ value }}
    </p>

    <p v-if="subtitle" class="mt-1 text-xs text-stone-600">
      {{ subtitle }}
    </p>

    <div v-if="comparison" class="mt-2 flex flex-wrap items-center gap-1.5 text-xs">
      <span
        v-if="deltaText !== null"
        class="inline-flex items-center rounded-full px-2 py-0.5 font-semibold tabular-nums"
        :class="deltaBadgeClass"
      >
        {{ deltaText }}
      </span>
      <span v-else class="text-stone-500">
        Kỳ trước: {{ previousFormatted }}
      </span>

      <span class="text-stone-500">
        so với {{ dateLabel(comparison.kyTruocTuNgay) }}–{{ dateLabel(comparison.kyTruocDenNgay) }}
      </span>

      <span
        v-if="comparison.kyChuaKetThuc"
        class="rounded-full bg-amber-100 px-2 py-0.5 text-[11px] font-medium text-amber-800"
      >
        Kỳ chưa kết thúc
      </span>
    </div>
  </article>
</template>

<script setup>
import { computed } from "vue";
import { dateLabel } from "@/utils/dates";

const props = defineProps({
  label: { type: String, required: true },
  value: { type: String, required: true },
  subtitle: { type: String, default: "" },
  tooltip: { type: String, default: "" },
  comparison: { type: Object, default: null },
  formatPrevious: { type: Function, default: null },
  invertTrend: { type: Boolean, default: false },
  tone: { type: String, default: "surface" },
});

const toneClasses = computed(() => {
  switch (props.tone) {
    case "orange":
      return "border-orange-200 bg-pastel-orange";
    case "amber":
      return "border-amber-200 bg-pastel-amber";
    case "emerald":
      return "border-emerald-200 bg-pastel-emerald";
    case "blue":
      return "border-blue-200 bg-pastel-blue";
    default:
      return "border-app-border bg-app-surface";
  }
});

const percentFmt = new Intl.NumberFormat("vi-VN", {
  style: "percent",
  minimumFractionDigits: 1,
  maximumFractionDigits: 2,
});

const deltaText = computed(() => {
  const pct = props.comparison?.phanTramThayDoi;
  if (pct === null || pct === undefined) return null;
  const sign = pct > 0 ? "+" : "";
  return `${sign}${percentFmt.format(pct)}`;
});

const deltaBadgeClass = computed(() => {
  const pct = props.comparison?.phanTramThayDoi;
  if (pct == null || pct === 0) return "bg-stone-100 text-stone-700";
  const isPositive = props.invertTrend ? pct < 0 : pct > 0;
  return isPositive
    ? "bg-emerald-100 text-emerald-800"
    : "bg-rose-100 text-rose-800";
});

const previousFormatted = computed(() => {
  const prev = props.comparison?.giaTriKyTruoc;
  if (prev === null || prev === undefined) return "—";
  return props.formatPrevious ? props.formatPrevious(prev) : String(prev);
});
</script>
