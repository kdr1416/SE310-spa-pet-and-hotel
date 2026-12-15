<template>
  <div v-if="report" class="space-y-6" data-testid="operations-report-tab">
    <div class="flex flex-wrap items-center justify-between gap-3">
      <p class="text-sm text-stone-600">
        <strong>Booking mới</strong> tính theo ngày tạo (<code>created_at</code>);
        các chỉ số vận hành khác (trạng thái, hủy, no-show, lấp đầy slot, heatmap, số pet)
        tính theo <strong>ngày hẹn</strong> của khung giờ.
      </p>
      <button
        type="button"
        class="btn"
        :disabled="!chuoi.length"
        data-testid="export-operations-csv"
        @click="exportCsv"
      >
        Xuất CSV
      </button>
    </div>

    <div class="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
      <MetricCard
        label="Booking mới"
        :value="String(tongQuan.bookingMoi?.tong ?? 0)"
        :subtitle="`Public: ${tongQuan.bookingMoi?.public ?? 0} · Quầy: ${tongQuan.bookingMoi?.quay ?? 0}`"
        tooltip="Tổng số booking được tạo trong khoảng ngày (theo ngày Việt Nam của created_at)."
        :comparison="tongQuan.soSanhKyTruoc?.bookingMoi"
        tone="orange"
      />
      <MetricCard
        label="Booking trong kỳ (theo ngày hẹn)"
        :value="String(tongQuan.soBooking ?? 0)"
        :subtitle="`Hoàn tất: ${tongQuan.theoTrangThai?.completed ?? 0} · Đang xử lý: ${tongQuan.theoTrangThai?.inProgress ?? 0}`"
        tooltip="Tổng booking có ngày hẹn nằm trong khoảng báo cáo."
        :comparison="tongQuan.soSanhKyTruoc?.soBooking"
        tone="blue"
      />
      <MetricCard
        label="Tỷ lệ No-show"
        :value="formatPercent(tongQuan.tyLeNoShow)"
        :subtitle="`Số đơn No-show: ${tongQuan.huyTheoLoai?.noShow ?? 0}`"
        tooltip="NO_SHOW / (Tổng booking trong kỳ − STAFF_REJECTED). Hiển thị — khi mẫu số bằng 0."
        :comparison="tongQuan.soSanhKyTruoc?.tyLeNoShow"
        :format-previous="formatPercent"
        :invert-trend="true"
        tone="amber"
      />
      <MetricCard
        label="Tỷ lệ hủy"
        :value="formatPercent(tongQuan.tyLeHuy)"
        :subtitle="`Khách hủy: ${tongQuan.huyTheoLoai?.customerCancelled ?? 0} · Tiệm hủy: ${tongQuan.huyTheoLoai?.staffCancelled ?? 0}`"
        tooltip="(CUSTOMER_CANCELLED + STAFF_CANCELLED) / (Tổng booking trong kỳ − STAFF_REJECTED)."
        :comparison="tongQuan.soSanhKyTruoc?.tyLeHuy"
        :format-previous="formatPercent"
        :invert-trend="true"
      />
      <MetricCard
        label="Lấp đầy slot"
        :value="formatPercent(tongQuan.lapDaySlot?.theoSlot)"
        :subtitle="`Theo phút: ${formatPercent(tongQuan.lapDaySlot?.theoPhut)}`"
        tooltip="Tỷ lệ slot đã đặt / tổng slot và phút đã giữ / trần phút trong các khung giờ thuộc kỳ."
        tone="emerald"
      />
      <MetricCard
        label="Số pet phục vụ"
        :value="String(totalPets)"
        :subtitle="`Spa: ${tongQuan.soPet?.spa ?? 0} · Hotel: ${tongQuan.soPet?.hotel ?? 0} · Combo: ${tongQuan.soPet?.combo ?? 0}`"
        tooltip="Các pet khác CANCELLED thuộc booking trong kỳ, phân nhóm loại trừ nhau."
      />
    </div>

    <div class="grid gap-6 lg:grid-cols-2">
      <section class="panel">
        <h3 class="text-base font-bold">Số pet theo nhóm dịch vụ theo kỳ</h3>
        <div class="mt-4 h-72">
          <Chart
            type="bar"
            :data="petChartData"
            :options="stackedBarOptions"
            class="h-full w-full"
            aria-label="Biểu đồ số pet theo nhóm dịch vụ theo kỳ"
          />
        </div>
      </section>

      <section class="panel">
        <h3 class="text-base font-bold">Phân bố booking theo trạng thái</h3>
        <div class="mt-4 h-72">
          <Chart
            type="bar"
            :data="statusChartData"
            :options="barOptions"
            class="h-full w-full"
            aria-label="Biểu đồ phân bố booking theo trạng thái"
          />
        </div>
      </section>
    </div>

    <section class="panel">
      <h3 class="text-base font-bold">Bản đồ nhiệt số pet theo thứ &amp; ca</h3>
      <p class="mt-1 text-xs text-stone-500">
        Tính trên toàn bộ khoảng ngày (7 thứ × các ca đang hoạt động).
      </p>
      <div v-if="!heatmapRows.length" class="muted mt-4">Chưa có dữ liệu ca làm việc.</div>
      <div
        v-else
        class="mt-4 overflow-x-auto"
        role="region"
        aria-label="Bản đồ nhiệt số pet theo thứ và ca làm việc"
      >
        <div
          class="grid min-w-[540px] gap-1.5 text-xs"
          style="grid-template-columns: minmax(120px, 1.4fr) repeat(7, minmax(48px, 1fr));"
        >
          <div class="p-2 font-semibold text-stone-600">Ca / Thứ</div>
          <div
            v-for="day in WEEKDAYS"
            :key="day.thu"
            class="p-2 text-center font-semibold text-stone-600"
          >
            {{ day.label }}
          </div>

          <template v-for="shift in heatmapRows" :key="shift.maCa">
            <div class="flex items-center rounded-lg bg-app-subtle p-2 font-medium text-stone-800">
              {{ shift.tenCa }}
            </div>
            <div
              v-for="day in WEEKDAYS"
              :key="`${shift.maCa}-${day.thu}`"
              class="flex items-center justify-center rounded-lg border border-app-border p-2 font-semibold tabular-nums"
              :class="heatCellClass(shift.cells[day.thu] ?? 0)"
              :title="`${shift.tenCa} · ${day.label}: ${shift.cells[day.thu] ?? 0} pet`"
            >
              {{ shift.cells[day.thu] ?? 0 }}
            </div>
          </template>
        </div>
      </div>
    </section>

    <section class="panel">
      <h3 class="text-base font-bold">Bảng số liệu vận hành theo kỳ</h3>
      <div class="table-wrap mt-4">
        <table aria-label="Bảng số liệu vận hành theo kỳ" data-testid="operations-table">
          <thead>
            <tr>
              <th scope="col">Kỳ</th>
              <th scope="col" class="text-right">Booking mới</th>
              <th scope="col" class="text-right">Public / Quầy</th>
              <th scope="col" class="text-right">Booking trong kỳ</th>
              <th scope="col" class="text-right">No-show</th>
              <th scope="col" class="text-right">Hủy</th>
              <th scope="col" class="text-right">Tỷ lệ No-show</th>
              <th scope="col" class="text-right">Lấp đầy slot</th>
              <th scope="col" class="text-right">Spa</th>
              <th scope="col" class="text-right">Hotel</th>
              <th scope="col" class="text-right">Combo</th>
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
              <td class="text-right tabular-nums">{{ row.bookingMoi?.tong ?? 0 }}</td>
              <td class="text-right tabular-nums">
                {{ row.bookingMoi?.public ?? 0 }} / {{ row.bookingMoi?.quay ?? 0 }}
              </td>
              <td class="text-right tabular-nums">{{ row.soBooking ?? 0 }}</td>
              <td class="text-right tabular-nums">{{ row.soNoShow ?? 0 }}</td>
              <td class="text-right tabular-nums">{{ row.soHuy ?? 0 }}</td>
              <td class="text-right tabular-nums">{{ formatPercent(row.tyLeNoShow) }}</td>
              <td class="text-right tabular-nums">{{ formatPercent(row.lapDaySlot?.theoSlot) }}</td>
              <td class="text-right tabular-nums">{{ row.soPet?.spa ?? 0 }}</td>
              <td class="text-right tabular-nums">{{ row.soPet?.hotel ?? 0 }}</td>
              <td class="text-right tabular-nums">{{ row.soPet?.combo ?? 0 }}</td>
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
import { dateLabel } from "@/utils/dates";
import { downloadCsv } from "@/utils/csv";

const props = defineProps({
  report: { type: Object, default: null },
});

const WEEKDAYS = [
  { thu: 1, label: "T2" },
  { thu: 2, label: "T3" },
  { thu: 3, label: "T4" },
  { thu: 4, label: "T5" },
  { thu: 5, label: "T6" },
  { thu: 6, label: "T7" },
  { thu: 7, label: "CN" },
];

const percentFmt = new Intl.NumberFormat("vi-VN", {
  style: "percent",
  minimumFractionDigits: 1,
  maximumFractionDigits: 2,
});

function formatPercent(val) {
  if (val === null || val === undefined) return "—";
  return percentFmt.format(val);
}

function formatPeriod(from, to) {
  return from === to ? dateLabel(from) : `${dateLabel(from)} – ${dateLabel(to)}`;
}

const tongQuan = computed(() => props.report?.tongQuan || {});
const chuoi = computed(() => props.report?.chuoi || []);
const heatmap = computed(() => props.report?.heatmap || []);

const totalPets = computed(() => {
  const p = tongQuan.value.soPet || {};
  return (p.spa ?? 0) + (p.hotel ?? 0) + (p.combo ?? 0) + (p.khac ?? 0);
});

const maxHeatValue = computed(() => {
  let max = 0;
  for (const cell of heatmap.value) {
    if ((cell.soPet ?? 0) > max) max = cell.soPet;
  }
  return max;
});

const heatmapRows = computed(() => {
  const map = new Map();
  for (const cell of heatmap.value) {
    if (!map.has(cell.maCa)) {
      map.set(cell.maCa, { maCa: cell.maCa, tenCa: cell.tenCa, cells: {} });
    }
    map.get(cell.maCa).cells[cell.thu] = cell.soPet ?? 0;
  }
  return Array.from(map.values());
});

function heatCellClass(val) {
  if (!val || maxHeatValue.value === 0) return "bg-app-subtle text-stone-400";
  const ratio = val / maxHeatValue.value;
  if (ratio >= 0.75) return "bg-primary-500 text-white";
  if (ratio >= 0.5) return "bg-primary-200 text-primary-900";
  if (ratio >= 0.25) return "bg-primary-100 text-primary-900";
  return "bg-primary-50 text-primary-800";
}

const petChartData = computed(() => ({
  labels: chuoi.value.map((b) => formatPeriod(b.kyTuNgay, b.kyDenNgay)),
  datasets: [
    { label: "Spa", data: chuoi.value.map((b) => b.soPet?.spa ?? 0), backgroundColor: "#EA580C" },
    { label: "Hotel", data: chuoi.value.map((b) => b.soPet?.hotel ?? 0), backgroundColor: "#3B82F6" },
    { label: "Combo", data: chuoi.value.map((b) => b.soPet?.combo ?? 0), backgroundColor: "#10B981" },
    { label: "Khác", data: chuoi.value.map((b) => b.soPet?.khac ?? 0), backgroundColor: "#F59E0B" },
  ],
}));

const statusChartData = computed(() => {
  const s = tongQuan.value.theoTrangThai || {};
  return {
    labels: ["Chờ duyệt", "Đã xác nhận", "Đang thực hiện", "Hoàn thành", "Đã hủy"],
    datasets: [
      {
        label: "Số booking",
        data: [s.pending ?? 0, s.confirmed ?? 0, s.inProgress ?? 0, s.completed ?? 0, s.cancelled ?? 0],
        backgroundColor: ["#F59E0B", "#3B82F6", "#EA580C", "#10B981", "#E11D48"],
      },
    ],
  };
});

const stackedBarOptions = {
  responsive: true,
  maintainAspectRatio: false,
  plugins: { legend: { position: "bottom" } },
  scales: { x: { stacked: true }, y: { stacked: true, beginAtZero: true } },
};

const barOptions = {
  responsive: true,
  maintainAspectRatio: false,
  plugins: { legend: { display: false } },
  scales: { y: { beginAtZero: true } },
};

function exportCsv() {
  const columns = [
    { key: "ky", label: "Kỳ báo cáo", type: "string", format: (r) => formatPeriod(r.kyTuNgay, r.kyDenNgay) },
    { key: "bookingMoiTong", label: "Booking mới", type: "number", format: (r) => r.bookingMoi?.tong ?? 0 },
    { key: "bookingMoiPublic", label: "Booking Public", type: "number", format: (r) => r.bookingMoi?.public ?? 0 },
    { key: "bookingMoiQuay", label: "Booking Quầy", type: "number", format: (r) => r.bookingMoi?.quay ?? 0 },
    { key: "soBooking", label: "Booking trong kỳ", type: "number" },
    { key: "soNoShow", label: "Số No-show", type: "number" },
    { key: "soHuy", label: "Số hủy", type: "number" },
    { key: "tyLeNoShow", label: "Tỷ lệ No-show", type: "number" },
    { key: "lapDaySlot", label: "Lấp đầy slot", type: "number", format: (r) => r.lapDaySlot?.theoSlot ?? null },
    { key: "petSpa", label: "Pet Spa", type: "number", format: (r) => r.soPet?.spa ?? 0 },
    { key: "petHotel", label: "Pet Hotel", type: "number", format: (r) => r.soPet?.hotel ?? 0 },
    { key: "petCombo", label: "Pet Combo", type: "number", format: (r) => r.soPet?.combo ?? 0 },
  ];
  downloadCsv("bao-cao-van-hanh.csv", columns, chuoi.value);
}
</script>
