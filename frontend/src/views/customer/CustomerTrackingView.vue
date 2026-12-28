<template>
  <div class="page space-y-8">
    <div>
      <p class="eyebrow">Theo dõi & lịch sử</p>
      <h1 class="mt-3">Lịch hẹn của bạn</h1>
      <p class="muted mt-4">
        Dùng mã lịch hẹn và số điện thoại đã đăng ký để tra cứu.
      </p>
    </div>
    <section class="panel">
      <form
        data-testid="lookup-form"
        class="grid items-end gap-4 md:grid-cols-[1fr_1fr_auto]"
        @submit.prevent="search"
      >
        <label class="label" for="tracking-code"
          >Mã tra cứu<input
            id="tracking-code"
            v-model="code"
            class="field uppercase"
            required
            autocomplete="off" /></label
        ><label class="label" for="tracking-phone"
          >Số điện thoại<input
            id="tracking-phone"
            v-model="phone"
            class="field"
            required
            type="tel" /></label
        ><button class="btn-accent" :disabled="store.loading || busy || cancelBusy">Tra cứu</button>
      </form>
      <ActionFeedback
        class="mt-4"
        :error="store.error || error"
        :busy="store.loading"
        :message="message"
      />
    </section>
    <details class="panel">
      <summary class="cursor-pointer font-bold">Bạn quên mã lịch hẹn?</summary>
      <form data-testid="resend-form" class="mt-4 grid items-end gap-3 sm:grid-cols-3" @submit.prevent="resend">
        <label class="label" for="resend-phone">Số điện thoại *
          <input id="resend-phone" v-model="resendPhone" data-testid="resend-phone" type="tel" class="field" pattern="[0-9]{10}" required autocomplete="tel" />
        </label>
        <label class="label" for="resend-email">Email đã dùng khi đặt lịch *
          <input id="resend-email" v-model="resendEmail" data-testid="resend-email" type="email" class="field" maxlength="150" required autocomplete="email" />
        </label>
        <label class="label" for="resend-date">Ngày hẹn (tùy chọn)
          <input id="resend-date" v-model="resendDate" data-testid="resend-date" type="date" class="field" />
        </label>
        <button class="btn-primary sm:col-span-3 justify-self-start" :disabled="resending || cooldown > 0">{{ cooldown ? `Thử lại sau ${cooldown}s` : 'Gửi lại mã' }}</button>
      </form>
      <p class="muted mt-3">Chỉ gửi các mã lịch hẹn chưa hoàn tất về email đã đăng ký.</p>
      <p v-if="resendMessage" class="mt-3 text-sm" role="status">{{ resendMessage }}</p>
    </details>
    <div
      v-if="booking"
      data-testid="tracking-result"
      class="grid items-start gap-6 lg:grid-cols-[1fr_340px]"
    >
      <div class="space-y-6">
        <section class="panel space-y-6">
          <div class="flex flex-wrap justify-between gap-3">
            <h2>Tiến trình lịch hẹn</h2>
            <span class="badge">{{
              getBookingStatusBadge(displayBookingStatus).label
            }}</span>
          </div>
          <BookingProgress :status="displayBookingStatus" />
        </section>
        <section class="panel space-y-5">
          <h2>Tình trạng từng bé</h2>
          <article
            v-for="d in booking.chiTietDonList"
            :key="d.id"
            class="rounded-xl border border-primary-100 p-4"
          >
            <div class="flex flex-wrap justify-between gap-3">
              <div class="flex items-center gap-3">
                <span
                  class="grid h-10 w-10 place-items-center rounded-xl bg-primary-50"
                  ><PawPrint aria-hidden="true" /></span>
                <div>
                  <h3>{{ d.thuCung.tenThuCung }}</h3>
                  <p v-if="d.canNangThucTe != null" class="muted">{{ d.canNangThucTe }}kg</p>
                </div>
              </div>
              <span class="badge">{{
                getCareStatusBadge(d.trangThaiChamSoc).label
              }}</span>
            </div>
            <ul v-if="petLines(d).length" class="muted mt-4 space-y-1">
              <li v-for="(line, i) in petLines(d)" :key="i" data-testid="tracking-pet-line">{{ line }}</li>
            </ul>
            <p v-else class="muted mt-4">{{ d.label }}</p>
            <details class="mt-4">
              <summary class="font-bold text-primary-700">
                Nhật ký & lịch sử chăm sóc ({{ d.nhatKyChamSoc.length }})
              </summary>
              <div class="mt-4 grid gap-4 sm:grid-cols-2">
                <article v-for="log in d.nhatKyChamSoc" :key="log.id">
                  <div v-if="log.photo" class="h-40">
                    <StoredPhoto
                      :blob="log.photo"
                      :alt="'Nhật ký ' + d.thuCung.tenThuCung"
                    />
                  </div>
                  <p class="mt-2 text-sm">{{ log.ghiChuSucKhoe }}</p>
                  <p class="muted">{{ formatDateTime(log.thoiGianGhiNhan) }}</p>
                </article>
                <p v-if="!d.nhatKyChamSoc.length" class="muted">
                  Chưa có nhật ký chăm sóc.
                </p>
              </div>
            </details>
          </article>
          <div
            class="flex flex-wrap items-center justify-between gap-3 border-t border-primary-100 pt-4"
          >
            <p class="muted">
              Dữ liệu tải lúc {{ loadedAt ? formatDateTime(loadedAt) : "—" }}
            </p>
            <button class="btn" :disabled="store.loading || cancelBusy || busy" @click="refresh">
              Tải cập nhật
            </button>
          </div>
        </section>
        <section
          v-if="canCancelTracking"
          data-testid="tracking-cancel-section"
          class="panel space-y-4"
        >
          <button type="button" class="btn" data-testid="tracking-cancel-toggle"
            :aria-expanded="cancelOpen" aria-controls="cancel-form"
            :disabled="cancelBusy" @click="cancelOpen = !cancelOpen">
            Hủy lịch hẹn
          </button>
          <form v-if="cancelOpen" id="cancel-form" class="space-y-3" @submit.prevent="cancelOrder">
            <label class="label">Lý do hủy *
              <textarea v-model="cancelReason" data-testid="tracking-cancel-reason" class="field" rows="2" maxlength="1000" required
                :readonly="cancelUncertain" :disabled="cancelBusy" :aria-invalid="!!reasonError"
                :aria-describedby="reasonError ? 'cancel-error' : undefined" @input="reasonError = ''" />
            </label>
            <p v-if="reasonError" id="cancel-error" role="alert" class="error">{{ reasonError }}</p>
            <p v-if="cancelUncertain" role="status" class="text-sm">Chưa rõ kết quả hủy. Thử lại đúng yêu cầu.</p>
            <button class="btn-danger" data-testid="tracking-cancel-submit" :disabled="cancelBusy || store.loading">
              {{ cancelUncertain ? 'Thử lại hủy lịch' : 'Xác nhận hủy lịch hẹn' }}
            </button>
          </form>
        </section>
        <section v-else-if="['PENDING', 'CONFIRMED'].includes(booking.trangThai) && booking.lyDoKhongTheHuy" class="panel space-y-3">
          <h2>Chưa thể tự hủy lịch hẹn</h2>
          <p>{{ booking.lyDoKhongTheHuy }}</p>
          <p v-if="!booking.lyDoKhongTheHuy.includes('liên hệ PetSpa')" class="muted">Cần hỗ trợ, hãy liên hệ PetSpa.</p>
        </section>
        <p v-if="!IS_MOCK_ENABLED && canAddon" class="panel">
          Muốn thêm dịch vụ? Liên hệ PetSpa, nhân viên sẽ báo giá và ghi vào đơn.
        </p>
        <section
          v-else-if="canAddon || booking.trangThai === 'COMPLETED'"
          data-testid="tracking-feedback-section"
          class="panel space-y-4"
        >
          <h2>
            {{
              booking.trangThai === "COMPLETED"
                ? "Phản hồi & đánh giá sau dịch vụ"
                : "Yêu cầu dịch vụ thêm"
            }}
          </h2>
          <p v-if="!IS_MOCK_ENABLED" class="muted">Nếu cần khiếu nại hoặc hoàn tiền, hãy liên hệ PetSpa.</p>
          <form class="grid gap-4" @submit.prevent="sendRequest">
            <label v-if="IS_MOCK_ENABLED" class="label"
              >Loại yêu cầu<select v-model="request.type" data-testid="request-type" class="field">
                <option v-if="canAddon" value="ADDON">Thêm dịch vụ</option>
                <template v-if="booking.trangThai === 'COMPLETED'"
                  ><option
                    value="REVIEW"
                    :disabled="
                      submittedReview || booking.requests?.some((r) => r.type === 'REVIEW')
                    "
                  >
                    Đánh giá (mỗi đơn một lần)
                  </option>
                  <option value="COMPLAINT">Khiếu nại</option>
                  <option value="REFUND">Yêu cầu hoàn tiền</option></template
                >
              </select></label
            ><template v-if="IS_MOCK_ENABLED && request.type === 'ADDON'"
              ><label class="label"
                >Thú cưng<select v-model="request.detailId" class="field">
                  <option
                    v-for="d in booking.chiTietDonList"
                    :key="d.id"
                    :value="d.id"
                  >
                    {{ d.thuCung.tenThuCung }}
                  </option>
                </select></label
              ><label class="label"
                >Dịch vụ<select
                  v-model.number="request.serviceId"
                  class="field"
                >
                  <option
                    v-for="s in catalog.services.filter(
                      (s) => s.isActive && s.loaiDichVu !== 'SPA_ADVANCED',
                    )"
                    :key="s.id"
                    :value="s.id"
                  >
                    {{ s.tenDichVu }}
                  </option>
                </select></label
              ></template
            ><label v-if="isReview" class="label"
              >Số sao<select v-model.number="request.rating" data-testid="review-rating" class="field">
                <option v-for="n in 5" :key="n" :value="n">{{ n }} sao</option>
              </select></label
            ><label class="label"
              >Nội dung<textarea
                v-model="request.note"
                data-testid="request-note"
                class="field"
                rows="3"
                :required="!isReview"
                maxlength="2000"
              /></label
            ><button class="btn-primary justify-self-start" data-testid="submit-request-btn" :disabled="busy || (isReview && submittedReview)">
              {{ isReview ? 'Gửi đánh giá' : 'Gửi yêu cầu' }}
            </button>
          </form>
        </section>
        <section v-if="booking.requests?.length" class="panel">
          <h2>Yêu cầu đã gửi</h2>
          <ul class="mt-4 space-y-4">
            <li
              v-for="r in booking.requests"
              :key="r.id"
              class="border-b border-primary-100 pb-3 text-sm"
            >
              <p class="font-bold">
                {{ requestLabels[r.type] }} · {{ r.status }}
              </p>
              <p>{{ r.note }}</p>
              <p v-if="r.resolution" class="muted">
                Phản hồi: {{ r.resolution }}
              </p>
            </li>
          </ul>
        </section>
      </div>
      <aside class="panel space-y-5">
        <h2>Thông tin lịch hẹn</h2>
        <p class="break-all font-mono font-bold">{{ booking.trackingCode }}</p>
        <dl class="space-y-3 text-sm">
          <div v-if="booking.khachHang.tenKhachHang">
            <dt class="muted">Khách hàng</dt>
            <dd>{{ booking.khachHang.tenKhachHang }}</dd>
          </div>
          <div>
            <dt class="muted">Điện thoại</dt>
            <dd>
              {{ booking.khachHang.soDienThoai.slice(0, 3) }} •••
              {{ booking.khachHang.soDienThoai.slice(-3) }}
            </dd>
          </div>
          <div>
            <dt class="muted">Ngày tiếp nhận</dt>
            <dd>{{ dateLabel(booking.date) }}</dd>
          </div>
          <div v-if="booking.endDate && booking.chiTietDonList.some((d) => d.maLoaiPhong != null)" data-testid="tracking-return">
            <dt class="muted">Ngày trả</dt>
            <dd>{{ [dateLabel(booking.endDate), booking.tenCaTra].filter(Boolean).join(" · ") }}</dd>
          </div>
        </dl>
        <p class="font-bold">
          {{ booking.hoaDon ? "Hóa đơn" : "Phí tạm tính" }}:
          {{
            formatCurrency(
              booking.hoaDon?.tongThanhToan ?? booking.tongTienTamTinh,
            )
          }}
        </p>
        <ul v-if="!booking.hoaDon && sharedLines.length" class="muted space-y-1">
          <li v-for="(line, i) in sharedLines" :key="i" data-testid="tracking-shared-line">{{ line }}</li>
        </ul>
        <template v-if="booking.hoaDon"
          ><p class="badge">{{ formatEnumLabel("InvoiceState", booking.hoaDon.trangThaiThanhToan) }}</p>
          <ul class="space-y-3 text-sm">
            <li v-for="line in booking.hoaDon.ctHoaDonList" :key="line.id">
              {{ line.tenKhoanMuc }} · {{ formatCurrency(line.thanhTien) }}
            </li>
          </ul></template
        >
        <div v-if="booking.tienCoc" data-testid="tracking-tien-coc" class="rounded-lg border border-amber-200 bg-amber-50 p-3 text-xs text-amber-900">
          <p class="font-semibold">Thông tin đặt cọc</p>
          <p class="mt-1">{{ formatCurrency(booking.tienCoc.soTienYeuCau) }}</p>
          <p class="muted mt-1">{{ formatEnumLabel("DepositRequestState", booking.tienCoc.trangThaiYeuCau) }}</p>
          <p v-if="booking.tienCoc.trangThaiYeuCau === 'CHO_THU' && booking.tienCoc.hetHanAt" class="muted mt-1">Hạn thanh toán: {{ formatDateTime(booking.tienCoc.hetHanAt) }}</p>
          <!-- W2-R05: amounts only; lyDo/thamChieu stay internal -->
          <p v-if="booking.tienCoc.danhHoan > booking.tienCoc.daHoan" class="mt-1">Đang xử lý hoàn cọc: {{ formatCurrency(booking.tienCoc.danhHoan - booking.tienCoc.daHoan) }}</p>
          <p v-if="booking.tienCoc.daHoan > 0" class="mt-1">{{ booking.tienCoc.daHoan >= booking.tienCoc.thucNhan ? "Đã hoàn toàn bộ cọc" : "Đã hoàn một phần cọc" }}: {{ formatCurrency(booking.tienCoc.daHoan) }}</p>
        </div>
        <p class="muted">
          Lịch sử hiển thị cho mã đã xác minh; đánh giá chỉ được Admin xem.
        </p>
      </aside>
    </div>
  </div>
</template>
<script setup>
import { ref, computed, reactive, onBeforeUnmount } from "vue";
import { useRoute } from "vue-router";
import { PawPrint } from "lucide-vue-next";
import { useBookingStore } from "@/stores/booking";
import { bookingService } from "@/services/api/bookingService";
import { catalogService } from "@/services/api/catalogService";
import { IS_MOCK_ENABLED } from "@/services/api/httpClient";
import { useAction } from "@/composables/useAction";
import { useSpaCommand } from "@/composables/useSpaCommand";
import { dateLabel, shortDate } from "@/utils/dates";
import {
  formatCurrency,
  formatDateTime,
  formatEnumLabel,
  getBookingStatusBadge,
  getCareStatusBadge,
} from "@/utils/formatters";
import BookingProgress from "@/components/tracking/BookingProgress.vue";
import StoredPhoto from "@/components/shared/StoredPhoto.vue";
import ActionFeedback from "@/components/shared/ActionFeedback.vue";
const route = useRoute(),
  store = useBookingStore(),
  code = ref(String(route.query.code || "")),
  phone = ref(""),
  verified = ref(null),
  submittedReview = ref(false),
  loadedAt = ref(null),
  catalog = ref({ services: [] }),
  { busy, error, message, perform } = useAction();
const resendPhone = ref(''), resendEmail = ref(''), resendDate = ref(''), resendMessage = ref(''), resending = ref(false), cooldown = ref(0);
const cancelReason = ref(''), cancelCmd = useSpaCommand();
const cancelOpen = ref(false), reasonError = ref("");
const { busy: cancelBusy, uncertain: cancelUncertain } = cancelCmd;
let cooldownTimer;
async function resend() {
  if (resending.value || cooldown.value) return;
  resending.value = true;
  try {
    const result = await bookingService.resendTracking({
      soDienThoai: resendPhone.value,
      email: resendEmail.value,
      ngayHen: resendDate.value || undefined,
    });
    resendMessage.value = result.data?.thongBao ?? result.data?.message ?? result.message;
    cooldown.value = 60;
    cooldownTimer = setInterval(() => { if (--cooldown.value <= 0) clearInterval(cooldownTimer); }, 1000);
  } catch (e) {
    resendMessage.value = e?.message || 'Không thể xử lý lúc này. Vui lòng thử lại sau.';
  } finally { resending.value = false; }
}
const booking = computed(() => verified.value ? store.currentBooking : null),
  displayBookingStatus = computed(() => {
    const b = booking.value;
    if (!b) return "";
    if (b.trangThai === "IN_PROGRESS") {
      const activePets = (b.chiTietDonList ?? []).filter(
        (d) => d.trangThaiChamSoc !== "CANCELLED",
      );
      if (
        activePets.length > 0 &&
        activePets.every((d) => ["READY", "DONE"].includes(d.trangThaiChamSoc)) &&
        activePets.some((d) => d.trangThaiChamSoc === "READY")
      ) {
        return "READY";
      }
    }
    return b.trangThai;
  }),
  canCancelTracking = computed(() =>
    Boolean(booking.value && Array.isArray(booking.value.hanhDongChoPhep) && booking.value.hanhDongChoPhep.includes("CANCEL")),
  ),
  canAddon = computed(
    () =>
      booking.value &&
      ["CONFIRMED", "IN_PROGRESS"].includes(booking.value.trangThai) &&
      !booking.value.hoaDon,
  );
// Only nightly amounts have a quantity above one.
const estimateLine = (line) => [
  line.tenKhoan,
  line.soLuong > 1 && `${line.soLuong} đêm × ${formatCurrency(line.donGia)}`,
  formatCurrency(line.thanhTien),
].filter(Boolean).join(" · ");
const sharedLines = computed(() =>
  (booking.value?.chiTietTamTinh ?? []).filter((line) => line.maChiTietDon == null).map(estimateLine));
// Without a breakdown (it could not match the total) list only the amounts we have; never derive the missing one.
function petLines(d) {
  const estimate = booking.value.chiTietTamTinh?.filter((line) => line.maChiTietDon === d.id);
  const lines = (d.dichVu ?? []).map((s) => {
    const price = estimate?.find((line) => line.maDichVuTrongDon === s.maDichVuTrongDon)?.thanhTien ?? s.giaChot;
    return [
      s.tenDichVu, shortDate(s.ngay), s.tenCa,
      s.trangThai === "HUY" ? "Đã hủy" : price != null && formatCurrency(price),
    ].filter(Boolean).join(" · ");
  });
  if (estimate) return [...lines, ...estimate.filter((line) => line.maDichVuTrongDon == null).map(estimateLine)];
  if (d.chamSocRieng?.phiMoiDem != null) {
    const unit = booking.value.date === booking.value.endDate ? "" : "/đêm";
    lines.push(`Chăm sóc riêng · ${formatCurrency(d.chamSocRieng.phiMoiDem)}${unit}`);
  }
  return lines;
}
async function cancelOrder() {
  if (!verified.value || !canCancelTracking.value || cancelBusy.value || store.loading) return;
  if (!cancelReason.value.trim()) {
    reasonError.value = "Nhập lý do hủy lịch hẹn.";
    return;
  }
  pollVersion++;
  error.value = "";
  message.value = "";
  try {
    await cancelCmd.run(
      {
        soDienThoai: verified.value.phone,
        trackingCode: verified.value.trackingCode,
        lyDo: cancelReason.value.trim(),
      },
      bookingService.cancelTrackingBooking,
    );
    cancelReason.value = "";
    cancelOpen.value = false;
    message.value = "Đã hủy lịch hẹn.";
    await refresh();
  } catch (e) {
    error.value = e?.message || "Không thể hủy lịch hẹn.";
  }
}
const request = reactive({
    type: "ADDON",
    detailId: "",
    serviceId: 1,
    note: "",
    rating: 5,
  }),
  requestLabels = {
    ADDON: "Thêm dịch vụ",
    REVIEW: "Đánh giá",
    COMPLAINT: "Khiếu nại",
    REFUND: "Hoàn tiền",
  };
const isReview = computed(() => IS_MOCK_ENABLED
  ? request.type === "REVIEW"
  : booking.value?.trangThai === "COMPLETED");
let pollVersion = 0;
let activePoll = null;
async function search() {
  if (store.loading || busy.value || cancelBusy.value) return;
  const pair = { trackingCode: code.value, phone: phone.value };
  pollVersion++;
  if (pair.trackingCode !== verified.value?.trackingCode || pair.phone !== verified.value?.phone) {
    cancelCmd.reset();
    cancelOpen.value = false;
    cancelReason.value = reasonError.value = "";
    submittedReview.value = false;
    request.note = "";
    request.rating = 5;
  }
  error.value = message.value = "";
  verified.value = null;
  const result = await store.fetchByTracking(pair.trackingCode, pair.phone);
  if (result.success) {
    verified.value = pair;
    loadedAt.value = new Date().toISOString();
    if (!IS_MOCK_ENABLED) return;
    request.type =
      result.data.trangThai === "COMPLETED" ? "REVIEW" : "ADDON";
    request.detailId = result.data.chiTietDonList[0]?.id || "";
    await perform(async () => {
      catalog.value = (await catalogService.catalog()).data;
    });
  }
}
async function refresh({ silent = false } = {}) {
  if (verified.value && !store.loading) {
    if (silent && activePoll === pollVersion) return;
    const version = ++pollVersion;
    if (silent) {
      activePoll = version;
      // A background response must not replace a newer lookup or cancellation.
      try {
        const { data } = await bookingService.lookupBooking({ ...verified.value });
        if (version !== pollVersion) return;
        store.currentBooking = data;
        loadedAt.value = new Date().toISOString();
      } catch {
        // Keep the last successful result and its timestamp.
      } finally {
        if (activePoll === version) activePoll = null;
      }
      return;
    }
    const result = await store.fetchByTracking(
      verified.value.trackingCode,
      verified.value.phone,
      { preserveCurrent: true, silent },
    );
    if (result.success) loadedAt.value = new Date().toISOString();
  }
}
async function sendRequest() {
  if (!verified.value || (!IS_MOCK_ENABLED && !isReview.value)) return;
  pollVersion++;
  await perform(async () => {
    if (isReview.value) {
      await bookingService.createTrackingReview({
        soDienThoai: verified.value.phone,
        trackingCode: verified.value.trackingCode,
        soSao: request.rating,
        binhLuan: request.note,
      });
      submittedReview.value = true;
      request.note = "";
      return;
    }
    await bookingService.customerRequest({ ...verified.value, ...request });
    request.note = "";
    await refresh();
  }, isReview.value ? "Cảm ơn bạn đã gửi đánh giá!" : "Đã gửi yêu cầu.");
}
const timer = setInterval(() => {
  if (!document.hidden && verified.value && !busy.value && !cancelBusy.value) refresh({ silent: true });
}, 10000);
onBeforeUnmount(() => {
  pollVersion++;
  clearInterval(cooldownTimer);
  clearInterval(timer);
  store.currentBooking = null;
});
</script>
