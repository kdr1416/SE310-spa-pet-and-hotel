<template>
  <div v-if="report" class="space-y-6">
    <section class="panel space-y-4">
      <h2>Khách mới và khách quay lại</h2>
      <Chart type="bar" :data="chartData" :options="chartOptions"
        aria-label="Số khách mới và khách quay lại" class="h-56" />
      <table class="w-full text-left text-sm">
        <thead><tr><th scope="col" class="p-2">Nhóm khách</th><th scope="col" class="p-2">Số khách</th></tr></thead>
        <tbody>
          <tr class="border-t">
            <th scope="row" class="p-2 font-normal">
              <span class="inline-flex items-center gap-1.5">
                <span>Khách mới</span>
                <span
                  class="inline-flex h-4 w-4 shrink-0 cursor-help items-center justify-center rounded-full border border-app-border bg-app-surface text-[11px] font-bold text-stone-600"
                  title="Khách đã thanh toán hóa đơn đầu tiên trong kỳ báo cáo."
                  aria-label="Khách đã thanh toán hóa đơn đầu tiên trong kỳ báo cáo."
                  role="img"
                  tabindex="0"
                  data-testid="customers-tooltip-khachMoi"
                >?</span>
              </span>
            </th>
            <td class="p-2">{{ report.khachMoi }}</td>
          </tr>
          <tr class="border-t">
            <th scope="row" class="p-2 font-normal">
              <span class="inline-flex items-center gap-1.5">
                <span>Khách quay lại</span>
                <span
                  class="inline-flex h-4 w-4 shrink-0 cursor-help items-center justify-center rounded-full border border-app-border bg-app-surface text-[11px] font-bold text-stone-600"
                  title="Khách đã thanh toán hóa đơn cả trước và trong kỳ báo cáo."
                  aria-label="Khách đã thanh toán hóa đơn cả trước và trong kỳ báo cáo."
                  role="img"
                  tabindex="0"
                  data-testid="customers-tooltip-khachQuayLai"
                >?</span>
              </span>
            </th>
            <td class="p-2">{{ report.khachQuayLai }}</td>
          </tr>
        </tbody>
      </table>
    </section>

    <section v-for="list in rankings" :key="list.key" class="panel space-y-4">
      <div class="flex flex-wrap items-center justify-between gap-3">
        <h2>{{ list.title }}</h2>
        <button class="btn" type="button" :disabled="!list.rows.length" @click="exportRanking(list)">Xuất CSV</button>
      </div>
      <p v-if="!list.rows.length" class="muted">Không có dữ liệu trong khoảng đã chọn.</p>
      <div v-else class="overflow-x-auto">
        <table class="w-full text-left text-sm">
          <thead><tr><th v-for="column in list.columns" :key="column.key" scope="col" class="p-2">{{ column.label }}</th></tr></thead>
          <tbody>
            <tr v-for="row in list.rows" :key="list.rowKey(row)" class="border-t">
              <td v-for="column in list.columns" :key="column.key" class="p-2">
                {{ column.money ? formatCurrency(row[column.key])
                  : (column.format ? column.format(row) : row[column.key]) ?? "—" }}
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </section>

    <section class="panel space-y-3">
      <h2>Cảnh báo khách hàng</h2>
      <p v-if="report.ruiRo == null" class="muted">Chưa có số liệu cảnh báo.</p>
      <dl v-else class="grid gap-3 sm:grid-cols-3">
        <div>
          <dt class="inline-flex items-center gap-1.5">
            <span>Cảnh báo</span>
            <span
              class="inline-flex h-4 w-4 shrink-0 cursor-help items-center justify-center rounded-full border border-app-border bg-app-surface text-[11px] font-bold text-stone-600"
              title="Số hồ sơ khách hàng theo SĐT hiện đang ở mức cảnh báo WARNING (ảnh chụp lúc gọi)."
              aria-label="Số hồ sơ khách hàng theo SĐT hiện đang ở mức cảnh báo WARNING (ảnh chụp lúc gọi)."
              role="img"
              tabindex="0"
              data-testid="customers-tooltip-warning"
            >?</span>
          </dt>
          <dd>{{ report.ruiRo.warning }}</dd>
        </div>
        <div>
          <dt class="inline-flex items-center gap-1.5">
            <span>Đã chặn</span>
            <span
              class="inline-flex h-4 w-4 shrink-0 cursor-help items-center justify-center rounded-full border border-app-border bg-app-surface text-[11px] font-bold text-stone-600"
              title="Số hồ sơ khách hàng theo SĐT hiện đang bị chặn BLOCKED (ảnh chụp lúc gọi)."
              aria-label="Số hồ sơ khách hàng theo SĐT hiện đang bị chặn BLOCKED (ảnh chụp lúc gọi)."
              role="img"
              tabindex="0"
              data-testid="customers-tooltip-blocked"
            >?</span>
          </dt>
          <dd>{{ report.ruiRo.blocked }}</dd>
        </div>
        <div>
          <dt class="inline-flex items-center gap-1.5">
            <span>Đạt ngưỡng đề xuất</span>
            <span
              class="inline-flex h-4 w-4 shrink-0 cursor-help items-center justify-center rounded-full border border-app-border bg-app-surface text-[11px] font-bold text-stone-600"
              title="Số SĐT chưa gắn cờ có tổng số lần no-show + số lần khách hủy trước giờ bắt đầu dự kiến < 24 giờ đạt ngưỡng trong 90 ngày gần nhất (ảnh chụp lúc gọi)."
              aria-label="Số SĐT chưa gắn cờ có tổng số lần no-show + số lần khách hủy trước giờ bắt đầu dự kiến < 24 giờ đạt ngưỡng trong 90 ngày gần nhất (ảnh chụp lúc gọi)."
              role="img"
              tabindex="0"
              data-testid="customers-tooltip-datNguongDeXuat"
            >?</span>
          </dt>
          <dd>{{ report.ruiRo.datNguongDeXuat }}</dd>
        </div>
      </dl>
    </section>
  </div>
</template>

<script setup>
import { computed } from "vue";
import Chart from "primevue/chart";
import { downloadCsv } from "@/utils/csv";
import { formatCurrency } from "@/utils/formatters";

const props = defineProps({ report: { type: Object, default: null } });

const chartData = computed(() => ({
  labels: ["Khách mới", "Khách quay lại"],
  datasets: [{
    label: "Số khách",
    data: [props.report?.khachMoi ?? 0, props.report?.khachQuayLai ?? 0],
    backgroundColor: ["#EA580C", "#2563EB"],
  }],
}));
const chartOptions = {
  maintainAspectRatio: false,
  plugins: { legend: { display: false } },
  scales: { y: { beginAtZero: true, ticks: { precision: 0 } } },
};
const rankings = computed(() => [
  {
    key: "dich-vu", title: "Top dịch vụ", rows: props.report?.topDichVu ?? [],
    rowKey: (row) => `${row.loai}-${row.ma}`,
    columns: [
      { key: "ten", label: "Tên dịch vụ" },
      { key: "loai", label: "Loại", format: (row) => row.loai === "COMBO" ? "Combo" : "Dịch vụ lẻ" },
      { key: "soLuot", label: "Số lượt", type: "number" },
      { key: "doanhThu", label: "Doanh thu (VND)", type: "number", money: true },
    ],
  },
  {
    key: "khach-hang", title: "Top khách hàng", rows: props.report?.topKhach ?? [],
    rowKey: (row) => row.maKhachHang,
    columns: [
      { key: "hoTen", label: "Khách hàng" },
      { key: "soDienThoai", label: "Số điện thoại" },
      { key: "soLuot", label: "Số hóa đơn", type: "number" },
      { key: "tongTien", label: "Tổng tiền (VND)", type: "number", money: true },
    ],
  },
]);

function exportRanking({ key, columns, rows }) {
  downloadCsv(`bao-cao-top-${key}.csv`, columns, rows);
}
</script>
