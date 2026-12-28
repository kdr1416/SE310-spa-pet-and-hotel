<template>
  <div v-if="report" class="space-y-6">
    <section class="panel space-y-4">
      <div class="flex flex-wrap items-center justify-between gap-3">
        <h2>KPI theo nhân viên</h2>
        <button class="btn" type="button" :disabled="!items.length" @click="exportComparison">
          Xuất CSV tổng hợp
        </button>
      </div>
      <p v-if="!items.length" class="muted">Không có nhân viên đang hoạt động.</p>
      <div v-else class="overflow-x-auto">
        <table class="w-full text-left text-sm">
          <thead>
            <tr>
              <th v-for="column in comparisonColumns" :key="column.key" scope="col" class="p-2">
                <span class="inline-flex items-center gap-1.5">
                  <span>{{ column.label }}</span>
                  <span
                    v-if="column.tooltip"
                    class="inline-flex h-4 w-4 shrink-0 cursor-help items-center justify-center rounded-full border border-app-border bg-app-surface text-[11px] font-bold text-stone-600"
                    :title="column.tooltip"
                    :aria-label="column.tooltip"
                    role="img"
                    tabindex="0"
                    :data-testid="`kpi-tooltip-${column.key}`"
                  >?</span>
                </span>
              </th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="item in items" :key="item.maNhanVien" class="border-t">
              <td v-for="column in comparisonColumns" :key="column.key" class="p-2">
                {{ column.key === "tyLeDungHan" && item.tyLeDungHan != null
                  ? percent.format(item.tyLeDungHan)
                  : item[column.key] ?? "—" }}
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </section>

    <section v-if="selected" class="panel space-y-4">
      <h2>Xu hướng KPI</h2>
      <div class="flex flex-wrap items-end justify-between gap-3">
        <label class="label">
          Nhân viên
          <select v-model="selectedId" class="field">
            <option v-for="item in items" :key="item.maNhanVien" :value="item.maNhanVien">{{ item.tenNhanVien }}</option>
          </select>
        </label>
        <button class="btn" type="button" :disabled="!series.length" @click="exportSeries">Xuất CSV theo kỳ</button>
      </div>
      <Chart v-if="series.length" type="line" :data="chartData" :options="chartOptions"
        aria-label="Xu hướng số pet hoàn tất và số ca được duyệt theo kỳ" class="h-64" />
      <div v-if="series.length" class="overflow-x-auto">
        <table class="w-full text-left text-sm">
          <thead><tr><th v-for="column in periodColumns" :key="column.key" scope="col" class="p-2">{{ column.label }}</th></tr></thead>
          <tbody>
            <tr v-for="row in series" :key="row.kyTuNgay" class="border-t">
              <td v-for="column in periodColumns" :key="column.key" class="p-2">
                {{ column.format ? column.format(row) : row[column.key] ?? "—" }}
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </section>
  </div>
</template>

<script setup>
import { computed, ref, watch } from "vue";
import Chart from "primevue/chart";
import { downloadCsv } from "@/utils/csv";
import { dateLabel } from "@/utils/dates";

const props = defineProps({ report: { type: Object, default: null } });
const items = computed(() => props.report?.items ?? []);
const selectedId = ref(null);
// Giữ nhân viên đã chọn khi dữ liệu tạm rỗng (đang tải kỳ mới); chỉ đổi khi có dữ liệu mới không chứa người đó.
watch(items, (rows) => {
  if (rows.length && !rows.some((row) => row.maNhanVien === selectedId.value)) {
    selectedId.value = rows[0].maNhanVien;
  }
}, { immediate: true });

const selected = computed(() => items.value.find((row) => row.maNhanVien === selectedId.value));
const series = computed(() => selected.value?.chuoi ?? []);
const percent = new Intl.NumberFormat("vi-VN", { style: "percent", maximumFractionDigits: 1 });
const totals = [
  {
    key: "soCaApproved",
    label: "Ca được duyệt",
    type: "number",
    tooltip: "Số đăng ký ca trạng thái APPROVED có ngày nằm trong kỳ báo cáo.",
  },
  {
    key: "soPetHoanTat",
    label: "Pet hoàn tất",
    type: "number",
    tooltip: "Số pet có thời điểm sẵn sàng (ReadyAt) trong kỳ theo giờ Việt Nam và đang được gán cho nhân viên.",
  },
  {
    key: "phutDichVu",
    label: "Phút dịch vụ",
    type: "number",
    tooltip: "Tổng phút dịch vụ khác HUY của các pet hoàn tất trong kỳ.",
  },
  {
    key: "petTrenCa",
    label: "Pet trên ca",
    type: "number",
    tooltip: "Số pet hoàn tất chia cho số ca được duyệt. Hiển thị — khi chưa có ca được duyệt.",
  },
];
const comparisonColumns = [
  { key: "tenNhanVien", label: "Nhân viên" },
  ...totals,
  {
    key: "tyLeDungHan",
    label: "Tỷ lệ đúng hạn",
    type: "number",
    tooltip: "Tỷ lệ pet có phút dịch vụ > 0 hoàn tất trước hoặc đúng mốc cuối ca. Hiển thị — khi mẫu số bằng 0.",
  },
  {
    key: "diemDanhGiaTb",
    label: "Điểm đánh giá trung bình",
    type: "number",
    tooltip: "Điểm sao trung bình của nhân viên từ các đánh giá trong kỳ, tính theo giờ Việt Nam. Mỗi đánh giá chỉ tính một lần cho mỗi nhân viên. Không có đánh giá hợp lệ hiển thị —.",
  },
];
function periodLabel(row) {
  const start = dateLabel(row.kyTuNgay);
  return row.kyTuNgay === row.kyDenNgay ? start : `${start} – ${dateLabel(row.kyDenNgay)}`;
}
const periodColumns = [{ key: "ky", label: "Kỳ báo cáo", format: periodLabel }, ...totals];
const chartData = computed(() => ({
  labels: series.value.map(periodLabel),
  datasets: [
    { label: "Pet hoàn tất", data: series.value.map((row) => row.soPetHoanTat), borderColor: "#EA580C" },
    { label: "Ca được duyệt", data: series.value.map((row) => row.soCaApproved), borderColor: "#2563EB" },
  ],
}));
const chartOptions = {
  responsive: true,
  maintainAspectRatio: false,
  scales: { y: { beginAtZero: true, ticks: { precision: 0 } } },
};

function exportComparison() {
  downloadCsv("bao-cao-kpi-nhan-vien.csv", comparisonColumns, items.value);
}
function exportSeries() {
  downloadCsv(`bao-cao-kpi-nhan-vien-${selectedId.value}.csv`, [
    comparisonColumns[0], ...periodColumns,
  ], series.value.map((row) => ({ ...row, tenNhanVien: selected.value.tenNhanVien })));
}
</script>
