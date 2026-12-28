<template>
  <div class="bk-page">
    <h1>Đặt lịch cho bé</h1>
    <section v-if="created" class="panel space-y-5" role="status">
      <h2 ref="createdHeading" tabindex="-1">Đã lưu lịch hẹn</h2>
      <p class="break-all font-mono text-lg font-bold">
        {{ created.trackingCode }}
      </p>
      <p class="muted">
        Lưu lại mã và dùng số điện thoại đăng ký để tra cứu.
        <span v-if="IS_MOCK_ENABLED">Bản mock không gửi email.</span>
        <span v-else-if="created.emailDelivery === 'FAILED'">Đã lưu lịch hẹn nhưng chưa gửi được email. Hãy lưu mã tra cứu này.</span>
      </p>
      <p v-if="total != null" data-testid="booking-total">Tổng tiền tạm tính: <strong>{{ formatCurrency(total) }}</strong></p>
      <div v-if="created.tienCoc" data-testid="booking-tien-coc" class="rounded-lg border border-amber-200 bg-amber-50 px-3 py-2 text-sm text-amber-900">
        Đơn yêu cầu đặt cọc: <strong>{{ formatCurrency(created.tienCoc.soTienYeuCau) }}</strong>.<span v-if="created.tienCoc.hetHanAt"> Hạn thanh toán: {{ formatDateTime(created.tienCoc.hetHanAt) }}.</span>
      </div>
      <PaymentQrPanel
        v-if="IS_MOCK_ENABLED"
        :code="created.trackingCode"
        :amount="created.tongTienTamTinh"
      /><RouterLink
        :to="{ path: '/tracking', query: { code: created.trackingCode } }"
        class="btn-primary"
        >Tra cứu lịch hẹn</RouterLink
      ><button class="btn ml-3" @click="created = null">Đặt lịch khác</button>
    </section>
    <BookingForm v-else :preselect="$route?.query" @created="showCreated" />
  </div>
</template>
<script setup>
import { computed, nextTick, onActivated, onDeactivated, ref } from "vue";
import { IS_MOCK_ENABLED } from "@/services/api/httpClient";
import BookingForm from "@/components/booking/BookingForm.vue";
import PaymentQrPanel from "@/components/booking/PaymentQrPanel.vue";
import { formatCurrency, formatDateTime } from "@/utils/formatters";
const created = ref(null);
const createdHeading = ref(null);
const total = computed(() => created.value?.tongTienTamTinh ?? created.value?.tongTamTinh);
// The layout keeps this page alive: a confirmation already seen gives way to a new form on the next visit.
let seen = false;
onDeactivated(() => { seen = Boolean(created.value); });
onActivated(() => { if (seen) created.value = null; });
async function showCreated(booking) {
  created.value = booking;
  await nextTick();
  createdHeading.value?.focus();
}
</script>
