<template>
  <section class="space-y-6" :aria-busy="loading">
    <header class="flex flex-wrap items-center justify-between gap-3">
      <div>
        <h1>Báo cáo quản trị</h1>
        <p class="muted mt-1">
          Theo dõi doanh thu, dòng tiền thực thu và hiệu suất vận hành theo ngày Việt Nam.
        </p>
      </div>
    </header>

    <nav class="flex flex-wrap gap-2" aria-label="Nhóm báo cáo">
      <button
        v-for="t in tabs"
        :key="t.id"
        type="button"
        class="btn"
        :class="activeTab === t.id ? 'border-primary-500 bg-primary-50 text-primary-700 font-bold' : ''"
        :aria-pressed="activeTab === t.id"
        :data-testid="`report-tab-${t.id}`"
        @click="selectTab(t.id)"
      >
        {{ t.label }}
      </button>
    </nav>

    <ReportFilters
      :tu-ngay="filters.tuNgay"
      :den-ngay="filters.denNgay"
      :nhom="filters.nhom"
      :loading="loading"
      @apply="onApplyFilters"
    />

    <ActionFeedback v-if="loading || error" :busy="loading" :error="error" />

    <RevenueReportTab
      v-if="activeTab === 'revenue' && !error"
      :report="revenueReport"
    />
    <OperationsReportTab
      v-else-if="activeTab === 'operations' && !error"
      :report="operationsReport"
    />
  </section>
</template>

<script setup>
import { onMounted, reactive, ref } from "vue";
import { useRoute } from "vue-router";
import ActionFeedback from "@/components/shared/ActionFeedback.vue";
import ReportFilters from "@/components/reports/ReportFilters.vue";
import RevenueReportTab from "@/components/reports/RevenueReportTab.vue";
import OperationsReportTab from "@/components/reports/OperationsReportTab.vue";
import { reportService } from "@/services/api/reportService";
import { addDays, localDate } from "@/utils/dates";

const tabs = [
  { id: "revenue", label: "Doanh thu" },
  { id: "operations", label: "Vận hành" },
];

const route = useRoute();
const activeTab = ref(route.query?.tab === "operations" ? "operations" : "revenue");
const today = localDate();
const filters = reactive({
  tuNgay: addDays(today, -6),
  denNgay: today,
  nhom: "ngay",
});

const loading = ref(false);
const error = ref("");
const revenueReport = ref(null);
const operationsReport = ref(null);

// Mỗi lần tải tăng id; phản hồi của lần tải cũ (đổi tab/lọc nhanh) bị bỏ qua.
let latestRequestId = 0;

async function loadCurrentTab() {
  const requestId = ++latestRequestId;
  loading.value = true;
  error.value = "";
  try {
    const params = {
      tuNgay: filters.tuNgay,
      denNgay: filters.denNgay,
      nhom: filters.nhom,
    };
    if (activeTab.value === "revenue") {
      const res = await reportService.getRevenue(params);
      if (requestId !== latestRequestId) return;
      if (!res?.success) throw res;
      revenueReport.value = res.data;
    } else {
      const res = await reportService.getOperations(params);
      if (requestId !== latestRequestId) return;
      if (!res?.success) throw res;
      operationsReport.value = res.data;
    }
  } catch (err) {
    if (requestId !== latestRequestId) return;
    const fieldMessage = err?.errors?.[0]?.message;
    error.value = fieldMessage || err?.message || "Không tải được dữ liệu báo cáo.";
  } finally {
    if (requestId === latestRequestId) loading.value = false;
  }
}

function selectTab(tabId) {
  if (activeTab.value === tabId) return;
  activeTab.value = tabId;
  loadCurrentTab();
}

function onApplyFilters(next) {
  filters.tuNgay = next.tuNgay;
  filters.denNgay = next.denNgay;
  filters.nhom = next.nhom;
  loadCurrentTab();
}

onMounted(loadCurrentTab);
</script>
