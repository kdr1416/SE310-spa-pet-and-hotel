<template>
  <div v-if="report" class="space-y-6" data-testid="revenue-report-tab">
    <div class="flex flex-wrap items-center justify-between gap-3">
      <p class="text-sm text-stone-600">
        <strong>Doanh thu</strong> tính theo hóa đơn PAID (<code>paid_at</code>);
        <strong>Thực thu</strong> tính theo dòng tiền thực nhận (thu cọc + thu hóa đơn; hoàn cọc tách riêng, không trừ vào thực thu).
      </p>
      <button
        type="button"
        class="btn"
        :disabled="!chuoi.length"
        data-testid="export-revenue-csv"
        @click="exportCsv"
      >
        Xuất CSV
      </button>
    </div>

    <div class="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
      <MetricCard
        label="Doanh thu (PAID)"
        :value="formatCurrency(tongQuan.doanhThu)"
        tooltip="Tổng tiền các hóa đơn đã thanh toán (PAID) có thời điểm thanh toán trong kỳ."
        :comparison="tongQuan.soSanhKyTruoc?.doanhThu"
        :format-previous="formatCurrency"
        tone="orange"
      />
      <MetricCard
        label="Thực thu (Dòng tiền)"
        :value="formatCurrency(tongQuan.thucThu)"
        tooltip="Tổng tiền thực nhận trong kỳ: Thu cọc + Thu hóa đơn. Hoàn cọc hiển thị riêng, không trừ vào thực thu."
        :comparison="tongQuan.soSanhKyTruoc?.thucThu"
        :format-previous="formatCurrency"
        tone="emerald"
      />
      <MetricCard
        label="Thu cọc"
        :value="formatCurrency(tongQuan.thuCoc)"
        tooltip="Tổng giao dịch thu cọc trong kỳ."
        :comparison="tongQuan.soSanhKyTruoc?.thuCoc"
        :format-previous="formatCurrency"
        tone="blue"
      />
      <MetricCard
        label="Thu hóa đơn"
        :value="formatCurrency(tongQuan.thuHoaDon)"
        tooltip="Tổng tiền thu trực tiếp khi quyết toán hóa đơn (đã trừ phần cọc phân bổ)."
        :comparison="tongQuan.soSanhKyTruoc?.thuHoaDon"
        :format-previous="formatCurrency"
      />
      <MetricCard
        label="Hoàn cọc (Đã hoàn)"
        :value="formatCurrency(tongQuan.hoanCoc)"
        tooltip="Tổng các khoản hoàn cọc có trạng thái Đã hoàn (DA_HOAN) trong kỳ."
        :comparison="tongQuan.soSanhKyTruoc?.hoanCoc"
        :format-previous="formatCurrency"
        :invert-trend="true"
        tone="amber"
      />
      <MetricCard
        label="Số hóa đơn PAID"
        :value="String(tongQuan.soHoaDon ?? 0)"
        tooltip="Số lượng hóa đơn PAID trong kỳ."
        :comparison="tongQuan.soSanhKyTruoc?.soHoaDon"
      />
      <MetricCard
        label="Giá trị TB / hóa đơn"
        :value="tongQuan.giaTriTrungBinh == null ? '—' : formatCurrency(tongQuan.giaTriTrungBinh)"
        tooltip="Doanh thu chia cho số hóa đơn PAID. Hiển thị — khi chưa có hóa đơn."
        :comparison="tongQuan.soSanhKyTruoc?.giaTriTrungBinh"
        :format-previous="formatCurrency"
      />
      <MetricCard
        label="Công nợ hiện tại"
        :value="formatCurrency(tongQuan.congNo?.tong)"
        :subtitle="`${tongQuan.congNo?.soHoaDon ?? 0} hóa đơn UNPAID (ảnh chụp lúc gọi)`"
        tooltip="Ảnh chụp tổng số tiền còn phải trả của các hóa đơn UNPAID tại thời điểm xem báo cáo, không phụ thuộc khoảng ngày."
      />
    </div>

    <div class="grid gap-6 lg:grid-cols-3">
      <section class="panel lg:col-span-2">
        <h3 class="text-base font-bold">Doanh thu &amp; Thực thu theo kỳ</h3>
        <div class="mt-4 h-72">
          <Chart
            type="line"
            :data="trendChartData"
            :options="lineOptions"
            class="h-full w-full"
            role="img"
            aria-label="Biểu đồ doanh thu và thực thu theo kỳ"
          />
        </div>
      </section>

      <section class="panel">
        <h3 class="text-base font-bold">Cơ cấu doanh thu theo loại</h3>
        <div class="mt-4 h-72">
          <Chart
            type="doughnut"
            :data="typeChartData"
            :options="doughnutOptions"
            class="h-full w-full"
            role="img"
            aria-label="Biểu đồ cơ cấu doanh thu theo loại dịch vụ"
          />
        </div>
        <div class="table-wrap mt-4">
          <table aria-label="Bảng cơ cấu doanh thu theo loại" data-testid="revenue-type-table">
            <thead>
              <tr>
                <th scope="col">Loại</th>
                <th scope="col" class="text-right">Doanh thu</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="t in typeRows" :key="t.key" :data-testid="`revenue-type-row-${t.key}`">
                <th scope="row" class="font-medium">{{ t.label }}</th>
                <td class="text-right tabular-nums">{{ formatCurrency(t.value) }}</td>
              </tr>
            </tbody>
          </table>
        </div>
      </section>
    </div>

    <section class="panel">
      <h3 class="text-base font-bold">Bảng số liệu doanh thu theo kỳ</h3>
      <div class="table-wrap mt-4">
        <table aria-label="Bảng số liệu doanh thu theo kỳ" data-testid="revenue-table">
          <thead>
            <tr>
              <th scope="col">Kỳ</th>
              <th scope="col" class="text-right">Doanh thu</th>
              <th scope="col" class="text-right">Spa</th>
              <th scope="col" class="text-right">Hotel</th>
              <th scope="col" class="text-right">Phụ phí</th>
              <th scope="col" class="text-right">Thực thu</th>
              <th scope="col" class="text-right">Thu cọc</th>
              <th scope="col" class="text-right">Thu hóa đơn</th>
              <th scope="col" class="text-right">Hoàn cọc</th>
              <th scope="col" class="text-right">Số HĐ</th>
              <th scope="col" class="text-right">Giá trị TB</th>
            </tr>
          </thead>
          <tbody>
            <tr v-if="!chuoi.length">
              <td colspan="11" class="muted text-center">Không có dữ liệu trong khoảng ngày này.</td>
            </tr>
            <tr v-for="row in chuoi" :key="row.kyTuNgay">
              <th scope="row" class="whitespace-nowrap font-medium">
                {{ formatPeriod(row.kyTuNgay, row.kyDenNgay) }}
              </th>
              <td class="text-right tabular-nums">{{ formatCurrency(row.doanhThu) }}</td>
              <td class="text-right tabular-nums">{{ formatCurrency(row.doanhThuTheoLoai?.spa) }}</td>
              <td class="text-right tabular-nums">{{ formatCurrency(row.doanhThuTheoLoai?.hotel) }}</td>
              <td class="text-right tabular-nums">{{ formatCurrency(row.doanhThuTheoLoai?.phuPhi) }}</td>
              <td class="text-right tabular-nums">{{ formatCurrency(row.thucThu) }}</td>
              <td class="text-right tabular-nums">{{ formatCurrency(row.thuCoc) }}</td>
              <td class="text-right tabular-nums">{{ formatCurrency(row.thuHoaDon) }}</td>
              <td class="text-right tabular-nums">{{ formatCurrency(row.hoanCoc) }}</td>
              <td class="text-right tabular-nums">{{ row.soHoaDon ?? "—" }}</td>
              <td class="text-right tabular-nums">
                {{ row.giaTriTrungBinh == null ? "—" : formatCurrency(row.giaTriTrungBinh) }}
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </section>
  </div>
</template>

<script setup>
import { computed } from "vue";
import Chart from "primevue/chart";
import MetricCard from "./MetricCard.vue";
import { formatCurrency } from "@/utils/formatters";
import { dateLabel } from "@/utils/dates";
import { downloadCsv } from "@/utils/csv";

const props = defineProps({
  report: { type: Object, default: null },
});

const tongQuan = computed(() => props.report?.tongQuan || {});
const chuoi = computed(() => props.report?.chuoi || []);

function formatPeriod(from, to) {
  return from === to ? dateLabel(from) : `${dateLabel(from)} – ${dateLabel(to)}`;
}

const trendChartData = computed(() => ({
  labels: chuoi.value.map((b) => formatPeriod(b.kyTuNgay, b.kyDenNgay)),
  datasets: [
    {
      label: "Doanh thu",
      data: chuoi.value.map((b) => b.doanhThu ?? 0),
      borderColor: "#EA580C",
      backgroundColor: "rgba(234, 88, 12, 0.15)",
      tension: 0.25,
      fill: true,
    },
    {
      label: "Thực thu",
      data: chuoi.value.map((b) => b.thucThu ?? 0),
      borderColor: "#10B981",
      backgroundColor: "rgba(16, 185, 129, 0.12)",
      tension: 0.25,
      fill: false,
    },
  ],
}));

const typeRows = computed(() => {
  const byType = tongQuan.value.doanhThuTheoLoai || {};
  return [
    { key: "spa", label: "Spa", value: byType.spa ?? 0 },
    { key: "hotel", label: "Hotel", value: byType.hotel ?? 0 },
    { key: "phuPhi", label: "Phụ phí", value: byType.phuPhi ?? 0 },
  ];
});

const typeChartData = computed(() => ({
  labels: typeRows.value.map((r) => r.label),
  datasets: [
    {
      data: typeRows.value.map((r) => r.value),
      backgroundColor: ["#EA580C", "#3B82F6", "#F59E0B"],
      borderWidth: 1,
    },
  ],
}));

// Trục và tooltip hiển thị tiền bằng formatCurrency như phần còn lại của màn (R7.5).
const lineOptions = {
  responsive: true,
  maintainAspectRatio: false,
  plugins: {
    legend: { position: "bottom" },
    tooltip: {
      callbacks: {
        label: (ctx) => `${ctx.dataset.label}: ${formatCurrency(ctx.parsed.y)}`,
      },
    },
  },
  scales: {
    y: { beginAtZero: true, ticks: { callback: (value) => formatCurrency(value) } },
  },
};

const doughnutOptions = {
  responsive: true,
  maintainAspectRatio: false,
  plugins: {
    legend: { position: "bottom" },
    tooltip: {
      callbacks: {
        label: (ctx) => `${ctx.label}: ${formatCurrency(ctx.parsed)}`,
      },
    },
  },
};

function exportCsv() {
  const columns = [
    { key: "ky", label: "Kỳ báo cáo", type: "string", format: (r) => formatPeriod(r.kyTuNgay, r.kyDenNgay) },
    { key: "doanhThu", label: "Doanh thu (VND)", type: "number" },
    { key: "spa", label: "Spa (VND)", type: "number", format: (r) => r.doanhThuTheoLoai?.spa ?? 0 },
    { key: "hotel", label: "Hotel (VND)", type: "number", format: (r) => r.doanhThuTheoLoai?.hotel ?? 0 },
    { key: "phuPhi", label: "Phụ phí (VND)", type: "number", format: (r) => r.doanhThuTheoLoai?.phuPhi ?? 0 },
    { key: "thucThu", label: "Thực thu (VND)", type: "number" },
    { key: "thuCoc", label: "Thu cọc (VND)", type: "number" },
    { key: "thuHoaDon", label: "Thu hóa đơn (VND)", type: "number" },
    { key: "hoanCoc", label: "Hoàn cọc (VND)", type: "number" },
    { key: "soHoaDon", label: "Số hóa đơn", type: "number" },
    { key: "giaTriTrungBinh", label: "Giá trị trung bình (VND)", type: "number" },
  ];
  downloadCsv("bao-cao-doanh-thu.csv", columns, chuoi.value);
}
</script>
