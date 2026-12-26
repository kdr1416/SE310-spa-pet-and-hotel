<template>
  <section class="page grid gap-8 md:grid-cols-2">
    <div>
      <p class="eyebrow">Về chúng mình</p>
      <h1 class="mt-4">Chăm sóc tử tế.<br />Luôn gần bên bạn.</h1>
      <p class="muted mt-6">
        PetSpa & Hotel là đồ án hệ thống quản lý spa và lưu trú thú cưng. Cổng
        khách hàng giúp đặt lịch và theo dõi từng bé bằng nhật ký chăm sóc.
      </p>
    </div>
    <div class="panel space-y-6">
      <h2>Thông tin liên hệ</h2>
      <p class="muted">
        Cần tư vấn trước khi đặt lịch, hãy liên hệ PetSpa.
      </p>
      <div v-if="shifts.length">
        <h3>Giờ nhận bé</h3>
        <ul class="mt-3 space-y-2 text-sm">
          <li v-for="s in shifts" :key="s.maCa ?? s.id">
            {{ s.tenCa }}<span v-if="s.gioBatDau && s.gioKetThuc"> · {{ s.gioBatDau.slice(0, 5) }}–{{ s.gioKetThuc.slice(0, 5) }}</span>
          </li>
        </ul>
      </div>
      <RouterLink to="/booking" class="btn-accent">Đặt lịch</RouterLink
      ><ActionFeedback :error="error" />
    </div>
  </section>
</template>
<script setup>
import { onMounted, ref } from "vue";
import { IS_MOCK_ENABLED } from "@/services/api/httpClient";
import { catalogService } from "@/services/api/catalogService";
import { localDate } from "@/utils/dates";
import { useWorkspaceStore } from "@/stores/workspace";
import { useAction } from "@/composables/useAction";
import ActionFeedback from "@/components/shared/ActionFeedback.vue";
const store = useWorkspaceStore(),
  { error, perform } = useAction();
const shifts = ref([]);
onMounted(() => perform(async () => {
  if (IS_MOCK_ENABLED) {
    await store.loadCatalog();
    shifts.value = store.catalog.shifts ?? [];
  } else {
    const { data } = await catalogService.getBookingOptions({ ngay: localDate() });
    shifts.value = data?.ca ?? [];
  }
}));
</script>
