<template>
  <div class="page space-y-8">
    <div>
      <p class="eyebrow">Đặt lịch nhiều bé</p>
      <h1 class="mt-3">Một lịch hẹn, nhiều niềm vui.</h1>
      <p class="muted mt-4">Thêm từng bé, chọn dịch vụ và thời gian phù hợp.</p>
    </div>
    <section v-if="created" class="panel space-y-5" role="status">
      <h2>Đã lưu lịch hẹn</h2>
      <p class="break-all font-mono text-lg font-bold">
        {{ created.trackingCode }}
      </p>
      <p class="muted">
        Lưu lại mã và dùng số điện thoại đăng ký để tra cứu.
        <span v-if="IS_MOCK_ENABLED">Bản mock không gửi email.</span>
        <span v-else-if="created.emailDelivery === 'FAILED'">Đã lưu lịch hẹn nhưng chưa gửi được email. Hãy lưu mã tra cứu này.</span>
      </p>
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
    <BookingForm v-else :preselect="$route?.query" @created="created = $event" />
  </div>
</template>
<script setup>
import { ref } from "vue";
import { IS_MOCK_ENABLED } from "@/services/api/httpClient";
import BookingForm from "@/components/booking/BookingForm.vue";
import PaymentQrPanel from "@/components/booking/PaymentQrPanel.vue";
import { formatCurrency, formatDateTime } from "@/utils/formatters";
const created = ref(null);
</script>
