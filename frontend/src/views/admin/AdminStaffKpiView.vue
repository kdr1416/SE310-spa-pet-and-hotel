<template>
  <section class="space-y-4" :aria-busy="loading">
    <h2>KPI nhân viên</h2>
    <form class="panel flex flex-wrap items-end gap-3" @submit.prevent="load">
      <label class="label">
        Từ ngày
        <input v-model="from" class="field" type="date" min="2000-01-01" required :disabled="loading" />
      </label>
      <label class="label">
        Đến ngày
        <input v-model="to" class="field" type="date" :min="from" required :disabled="loading" />
      </label>
      <button type="submit" class="btn-primary" :disabled="loading">Xem KPI</button>
    </form>

    <LoadingState v-if="loading" />
    <ErrorState v-else-if="error" :message="error" :retryable="true" @retry="load" />
    <EmptyState v-else-if="!items.length" title="Chưa có nhân viên đang hoạt động." />
    <div v-else class="panel space-y-3">
      <p class="text-sm text-stone-700">
        Pet hoàn tất được ghi cho người đang phụ trách. Tỷ lệ đúng hạn tính theo giờ kết thúc ca và chỉ gồm pet có phút dịch vụ.
      </p>
      <div class="overflow-x-auto">
        <table class="w-full border-collapse text-left text-sm" aria-label="Bảng KPI nhân viên">
          <thead class="bg-app-subtle">
            <tr>
              <th scope="col" class="p-3">Nhân viên</th>
              <th scope="col" class="p-3 text-right">Ca đã duyệt</th>
              <th scope="col" class="p-3 text-right">Pet hoàn tất</th>
              <th scope="col" class="p-3 text-right">Phút dịch vụ</th>
              <th scope="col" class="p-3 text-right">Pet mỗi ca</th>
              <th scope="col" class="p-3 text-right">Tỷ lệ đúng hạn</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="item in items" :key="item.maNhanVien" class="border-t border-app-border">
              <th scope="row" class="p-3 font-medium">{{ item.tenNhanVien }}</th>
              <td class="p-3 text-right tabular-nums">{{ item.soCaApproved }}</td>
              <td class="p-3 text-right tabular-nums">{{ item.soPetHoanTat }}</td>
              <td class="p-3 text-right tabular-nums">{{ item.phutDichVu }}</td>
              <td class="p-3 text-right tabular-nums">{{ item.petTrenCa == null ? '—' : perShift.format(item.petTrenCa) }}</td>
              <td class="p-3 text-right tabular-nums">{{ item.tyLeDungHan == null ? '—' : percent.format(item.tyLeDungHan) }}</td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>
  </section>
</template>

<script setup>
import { onMounted, ref } from "vue";
import EmptyState from "@/components/shared/EmptyState.vue";
import ErrorState from "@/components/shared/ErrorState.vue";
import LoadingState from "@/components/shared/LoadingState.vue";
import { staffService } from "@/services/api/staffService";
import { addDays, localDate } from "@/utils/dates";

const to = ref(localDate());
const from = ref(addDays(to.value, -6));
const items = ref([]);
const loading = ref(false);
const error = ref("");
const perShift = new Intl.NumberFormat("vi-VN", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const percent = new Intl.NumberFormat("vi-VN", { style: "percent", maximumFractionDigits: 2 });

async function load() {
  if (loading.value) return;
  loading.value = true;
  error.value = "";
  try {
    const response = await staffService.getStaffKpi({ tuNgay: from.value, denNgay: to.value });
    if (!response.success) throw response;
    items.value = response.data.items;
  } catch (err) {
    const fieldMessage = err.errors?.[0]?.message;
    error.value = fieldMessage || err.message || "Không tải được KPI nhân viên.";
  } finally {
    loading.value = false;
  }
}

onMounted(load);
</script>
