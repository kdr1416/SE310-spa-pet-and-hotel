<template>
  <section class="space-y-6" :aria-busy="loading">
    <header class="flex flex-wrap items-center justify-between gap-3">
      <div>
        <h2>Báo cáo quản trị</h2>
        <p class="muted mt-1">
          Theo dõi doanh thu, vận hành, KPI nhân viên và khách hàng theo ngày Việt Nam.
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
      :show-grouping="activeTab !== 'customers'"
      @apply="onApplyFilters"
    />

    <ActionFeedback v-if="loading || error" :busy="loading" :error="error ? error + ' Sửa lỗi rồi bấm Xem báo cáo để xem và xuất CSV.' : ''" />
    <p v-if="customerRangeTooLong" role="alert" class="error">
      Báo cáo khách hàng chỉ hỗ trợ tối đa {{ CUSTOMER_MAX_DAYS }} ngày. Hãy thu hẹp khoảng ngày rồi bấm áp dụng.
    </p>

    <!-- Không hiển thị (và không cho xuất) dữ liệu của kỳ trước khi đang tải hoặc khoảng ngày bị chặn. -->
    <component
      :is="tabComponents[activeTab]"
      v-if="!error"
      :report="loading || customerRangeTooLong ? null : reports[activeTab]"
    />
  </section>
</template>

<script setup>
import { computed, onMounted, reactive, ref } from "vue";
import { useRoute } from "vue-router";
import ActionFeedback from "@/components/shared/ActionFeedback.vue";
import ReportFilters from "@/components/reports/ReportFilters.vue";
import RevenueReportTab from "@/components/reports/RevenueReportTab.vue";
import OperationsReportTab from "@/components/reports/OperationsReportTab.vue";
import StaffKpiReportTab from "@/components/reports/StaffKpiReportTab.vue";
import CustomersReportTab from "@/components/reports/CustomersReportTab.vue";
import { reportService } from "@/services/api/reportService";
import { addDays, localDate, nights } from "@/utils/dates";

const tabs = [
  { id: "revenue", label: "Doanh thu" },
  { id: "operations", label: "Vận hành" },
  { id: "kpi", label: "KPI" },
  { id: "customers", label: "Khách hàng" },
];
const tabComponents = {
  revenue: RevenueReportTab,
  operations: OperationsReportTab,
  kpi: StaffKpiReportTab,
  customers: CustomersReportTab,
};

const route = useRoute();
const activeTab = ref(tabs.find((tab) => tab.id === route.query?.tab)?.id ?? "revenue");
const today = localDate();
const filters = reactive({
  tuNgay: addDays(today, -6),
  denNgay: today,
  nhom: "ngay",
});

// Khớp giới hạn R7.5 của E72: tối đa 92 ngày (tính cả hai đầu).
const CUSTOMER_MAX_DAYS = 92;
const customerRangeTooLong = computed(() =>
  activeTab.value === "customers" && nights(filters.tuNgay, filters.denNgay) + 1 > CUSTOMER_MAX_DAYS);

const loading = ref(false);
const error = ref("");
const reports = reactive({});
const fetchReport = {
  revenue: (params) => reportService.getRevenue(params),
  operations: (params) => reportService.getOperations(params),
  kpi: (params) => reportService.getStaffKpi(params),
  customers: ({ tuNgay, denNgay }) => reportService.getCustomers({ tuNgay, denNgay }),
};

// Mỗi lần tải tăng id; phản hồi của lần tải cũ (đổi tab/lọc nhanh) bị bỏ qua.
let latestRequestId = 0;

async function loadCurrentTab() {
  const requestId = ++latestRequestId;
  error.value = "";
  if (customerRangeTooLong.value) {
    loading.value = false;
    return;
  }
  loading.value = true;
  try {
    const params = {
      tuNgay: filters.tuNgay,
      denNgay: filters.denNgay,
      nhom: filters.nhom,
    };
    const tab = activeTab.value;
    const res = await fetchReport[tab](params);
    if (requestId !== latestRequestId) return;
    if (!res?.success) throw res;
    reports[tab] = res.data;
  } catch (err) {
    if (requestId !== latestRequestId) return;
    reports[activeTab.value] = null;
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
