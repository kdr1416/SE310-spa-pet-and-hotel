<template>
  <section class="space-y-4" :aria-busy="loading">
    <!-- The page <h1> is rendered by AppLayout from route.meta.title; this view starts at h2. -->
    <h2 class="sr-only">Danh sách email trong hàng đợi gửi</h2>

    <div v-if="forbidden" data-testid="outbox-forbidden">
      <EmptyState
        title="Bạn không có quyền xem hàng đợi email"
        description="Cần quyền cấu hình hệ thống để xem và gửi lại email. Liên hệ quản trị viên cấp quyền."
        icon="pi pi-lock"
      />
    </div>

    <template v-else>
      <form
        class="panel grid gap-3 sm:grid-cols-2 md:grid-cols-3"
        aria-label="Bộ lọc email"
        data-testid="outbox-filter-form"
        novalidate
        @submit.prevent="applyFilters"
      >
        <label class="label">
          Trạng thái
          <select v-model="draft.trangThai" class="field min-h-11" data-testid="outbox-filter-status">
            <option value="">Tất cả</option>
            <option v-for="(label, value) in statusLabels" :key="value" :value="value">{{ label }}</option>
          </select>
        </label>
        <label class="label">
          Loại email
          <select v-model="draft.loai" class="field min-h-11" data-testid="outbox-filter-loai">
            <option value="">Tất cả</option>
            <option v-for="(label, value) in typeLabels" :key="value" :value="value">{{ label }}</option>
          </select>
        </label>
        <label class="label">
          Mã đơn
          <input
            ref="maDonInput"
            v-model="draft.maDon"
            type="number"
            min="1"
            max="2147483647"
            step="1"
            inputmode="numeric"
            class="field min-h-11"
            :class="maDonIssue && 'border-red-500 bg-red-50/40'"
            :aria-invalid="maDonIssue ? 'true' : undefined"
            :aria-describedby="maDonIssue ? 'outbox-ma-don-error' : undefined"
            data-testid="outbox-filter-ma-don"
          />
        </label>
        <label class="label">
          Từ ngày
          <input
            ref="fromInput"
            v-model="draft.tuNgay"
            type="date"
            lang="vi"
            class="field min-h-11"
            :class="invalidFields.tuNgay && 'border-red-500 bg-red-50/40'"
            :aria-invalid="invalidFields.tuNgay ? 'true' : undefined"
            :aria-describedby="dateDescribedBy"
            data-testid="outbox-filter-from"
          />
        </label>
        <label class="label">
          Đến ngày
          <input
            ref="toInput"
            v-model="draft.denNgay"
            type="date"
            lang="vi"
            class="field min-h-11"
            :class="invalidFields.denNgay && 'border-red-500 bg-red-50/40'"
            :aria-invalid="invalidFields.denNgay ? 'true' : undefined"
            :aria-describedby="dateDescribedBy"
            data-testid="outbox-filter-to"
          />
        </label>
        <div class="flex items-end gap-2">
          <button type="submit" class="btn-primary flex-1" :disabled="loading">Lọc</button>
          <button type="button" class="btn flex-1" :disabled="loading" @click="clearFilters">Xóa lọc</button>
        </div>
        <p id="outbox-date-hint" class="col-span-full text-xs text-slate-500">
          Lọc theo ngày tạo: nhập cả hai ngày, tối đa 90 ngày (tính cả hai đầu), theo giờ Việt Nam.
        </p>
        <p
          v-if="maDonIssue"
          id="outbox-ma-don-error"
          role="alert"
          class="col-span-full text-sm font-semibold text-red-700"
          data-testid="outbox-ma-don-error"
        >
          {{ maDonIssue }}
        </p>
        <p
          v-if="filterIssue"
          id="outbox-filter-error"
          role="alert"
          class="col-span-full text-sm font-semibold text-red-700"
          data-testid="outbox-filter-error"
        >
          {{ filterIssue.message }}
        </p>
      </form>

      <p
        v-if="filterNotApplied"
        class="rounded-md border border-amber-300 bg-amber-50 px-3 py-2 text-sm font-semibold text-amber-900"
        data-testid="outbox-filter-not-applied"
      >
        Bộ lọc mới chưa được áp dụng. Bảng bên dưới vẫn là {{ hasFilters ? "kết quả của bộ lọc trước đó" : "danh sách chưa lọc" }}.
      </p>

      <ActionFeedback v-if="message" :message="message" />
      <LoadingState v-if="loading && !results.items.length" class="!py-6" message="Đang tải danh sách email…" />
      <ErrorState v-else-if="listError" data-testid="outbox-list-error" :message="listError" :retryable="true" @retry="load(requestedPage)" />
      <EmptyState
        v-else-if="!results.items.length"
        class="!py-6"
        :title="hasFilters ? 'Không có email nào khớp bộ lọc.' : 'Chưa có email nào trong hàng đợi.'"
        :description="hasFilters ? 'Thử đổi hoặc xóa bộ lọc để xem thêm email.' : ''"
      >
        <template v-if="hasFilters" #action>
          <button type="button" class="btn" data-testid="outbox-empty-clear" @click="clearFilters">Xóa lọc</button>
        </template>
      </EmptyState>
      <div v-else ref="tableRegion" tabindex="-1" class="panel overflow-hidden !p-0">
        <div
          v-if="loading"
          role="status"
          class="flex items-center gap-2 border-b border-app-border bg-app-subtle px-4 py-2 text-xs font-semibold text-slate-600"
          data-testid="outbox-loading"
        >
          <i aria-hidden="true" class="pi pi-spin pi-spinner text-primary-600" />
          Đang tải danh sách email…
        </div>
        <div class="overflow-x-auto">
          <table
            role="table"
            class="w-full border-collapse text-left text-sm transition-opacity max-md:block"
            :class="loading && 'opacity-60'"
          >
            <caption class="sr-only">Danh sách email trong hàng đợi gửi</caption>
            <thead role="rowgroup" class="bg-app-subtle max-md:sr-only">
              <tr role="row">
                <th role="columnheader" scope="col" class="px-3 py-2.5">Loại email</th>
                <th role="columnheader" scope="col" class="px-3 py-2.5">Người nhận</th>
                <th role="columnheader" scope="col" class="px-3 py-2.5">Trạng thái</th>
                <th role="columnheader" scope="col" class="px-3 py-2.5">Lỗi gần nhất</th>
                <th role="columnheader" scope="col" class="px-3 py-2.5">Tạo lúc</th>
                <th role="columnheader" scope="col" class="px-3 py-2.5"><span class="sr-only">Thao tác</span></th>
              </tr>
            </thead>
            <tbody role="rowgroup" class="max-md:block">
              <tr
                v-for="item in results.items"
                :key="item.id"
                role="row"
                class="border-t border-app-border align-top max-md:grid max-md:grid-cols-2 max-md:gap-x-3 max-md:gap-y-2 max-md:p-4"
              >
                <td role="cell" class="px-3 py-3 max-md:order-1 max-md:border-0 max-md:p-0">
                  <div class="font-semibold text-slate-900">{{ typeLabels[item.loai] || item.loai }}</div>
                  <div v-if="item.maDon" class="mt-0.5 text-xs tabular-nums text-slate-500">Đơn #{{ item.maDon }}</div>
                </td>
                <td role="cell" class="break-all px-3 py-3 max-md:order-3 max-md:col-span-2 max-md:border-0 max-md:p-0">
                  <span class="block text-[11px] font-semibold uppercase tracking-wide text-slate-500 md:hidden" aria-hidden="true">Người nhận</span>
                  {{ item.nguoiNhan }}
                </td>
                <td role="cell" class="px-3 py-3 max-md:order-2 max-md:justify-self-end max-md:border-0 max-md:p-0 max-md:text-right">
                  <span
                    class="inline-flex items-center gap-1 whitespace-nowrap rounded-md border px-2 py-0.5 text-xs font-semibold"
                    :class="statusClass[item.trangThai]"
                    :data-testid="`outbox-status-${item.id}`"
                  >
                    <component :is="statusIcon[item.trangThai] || Clock" class="h-3.5 w-3.5 shrink-0" :class="item.trangThai === 'SENDING' && 'motion-safe:animate-spin'" aria-hidden="true" />
                    {{ statusLabels[item.trangThai] || item.trangThai }}
                  </span>
                  <div v-if="item.trangThai !== 'SENT' || item.soLanThu > 0" class="mt-1 text-xs text-slate-500">{{ attemptsText(item.soLanThu) }}</div>
                </td>
                <td role="cell" class="break-words px-3 py-3 max-md:order-4 max-md:col-span-2 max-md:border-0 max-md:p-0" :class="!item.loiCuoi && 'max-md:hidden'">
                  <template v-if="item.loiCuoi">
                    <span class="block text-[11px] font-semibold uppercase tracking-wide text-slate-500 md:hidden" aria-hidden="true">Lỗi gần nhất</span>
                    <div class="text-slate-800">{{ errorMessage(item.loiCuoi) }}</div>
                    <div class="mt-0.5 font-mono text-[11px] text-slate-500">{{ item.loiCuoi }}</div>
                  </template>
                  <template v-else>—</template>
                </td>
                <td role="cell" class="px-3 py-3 tabular-nums text-slate-700 max-md:order-5 max-md:border-0 max-md:p-0">
                  <span class="block text-[11px] font-semibold uppercase tracking-wide text-slate-500 md:hidden" aria-hidden="true">Tạo lúc</span>
                  {{ formatDateTime(item.createdAt) }}
                </td>
                <td role="cell" class="whitespace-nowrap px-3 py-3 text-right max-md:order-6 max-md:justify-self-end max-md:border-0 max-md:p-0" :class="!item.choPhepGuiLai && !item.lyDoKhongChoGuiLai && 'max-md:hidden'">
                  <button
                    v-if="item.choPhepGuiLai"
                    type="button"
                    class="btn !min-h-9 !px-3"
                    :disabled="loading"
                    :data-testid="`outbox-retry-${item.id}`"
                    :aria-label="`Gửi lại email ${typeLabels[item.loai] || item.loai} tới ${item.nguoiNhan}`"
                    @click="openRetry(item, $event)"
                  >
                    Gửi lại
                  </button>
                  <span
                    v-else-if="item.lyDoKhongChoGuiLai"
                    class="inline-block max-w-[14rem] whitespace-normal text-xs font-medium text-slate-600 max-md:max-w-none"
                    :data-testid="`outbox-retry-blocked-${item.id}`"
                  >
                    {{ blockReasonLabel(item.lyDoKhongChoGuiLai) }}
                  </span>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
        <nav class="flex flex-wrap items-center justify-between gap-2 border-t border-app-border px-4 py-3 text-sm" aria-label="Phân trang email outbox">
          <p class="font-semibold text-slate-700">Trang {{ results.trang }} · {{ results.tongSo }} email</p>
          <div class="flex gap-2">
            <button type="button" class="btn" aria-label="Trang trước" :disabled="loading || results.trang <= 1" @click="load(results.trang - 1)">Trang trước</button>
            <button type="button" class="btn" aria-label="Trang sau" :disabled="loading || results.trang * results.kichThuocTrang >= results.tongSo" @click="load(results.trang + 1)">Trang sau</button>
          </div>
        </nav>
      </div>
    </template>

    <Dialog
      :visible="!!target" modal header="Gửi lại email" :closable="!busy && !uncertain"
      :close-button-props="{ 'aria-label': 'Đóng' }"
      :close-on-escape="!busy && !uncertain" :style="{ width: '30rem', maxWidth: '95vw' }"
      @update:visible="closeRetry"
    >
      <div v-if="target" data-testid="outbox-retry-dialog" class="space-y-4">
        <p>
          Gửi lại email <strong>{{ typeLabels[target.loai] || target.loai }}</strong>
          tới <strong class="break-all">{{ target.nguoiNhan }}</strong>
          <template v-if="target.maDon"> · Xác nhận đơn #{{ target.maDon }}</template>?
        </p>
        <p class="text-sm text-stone-700">Email sẽ được đưa lại vào hàng đợi và gửi trong ít phút.</p>
        <ActionFeedback v-if="busy || retryError" :busy="busy" :error="retryError" />
        <div class="flex flex-wrap justify-end gap-2">
          <button type="button" class="btn" :disabled="busy || uncertain" @click="closeRetry(false)">Hủy</button>
          <button type="button" class="btn-primary" data-testid="outbox-retry-confirm" :disabled="busy" @click="confirmRetry">
            {{ uncertain ? "Thử lại" : "Xác nhận gửi lại" }}
          </button>
        </div>
      </div>
    </Dialog>
  </section>
</template>

<script setup>
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from "vue";
import Dialog from "primevue/dialog";
import { CircleCheck, CircleX, Clock, LoaderCircle, TriangleAlert } from "lucide-vue-next";
import ActionFeedback from "@/components/shared/ActionFeedback.vue";
import EmptyState from "@/components/shared/EmptyState.vue";
import ErrorState from "@/components/shared/ErrorState.vue";
import LoadingState from "@/components/shared/LoadingState.vue";
import { useSpaCommand } from "@/composables/useSpaCommand";
import { emailOutboxService } from "@/services/api/emailOutboxService";
import { formatDateTime } from "@/utils/formatters";

const pageSize = 20;
const statusLabels = {
  PENDING: "Đang chờ gửi",
  SENDING: "Đang gửi",
  SENT: "Đã gửi",
  FAILED: "Lỗi, sẽ thử lại",
  DEAD: "Thất bại",
};
const statusClass = {
  PENDING: "border-stone-300 bg-stone-50 text-stone-800",
  SENDING: "border-sky-300 bg-sky-50 text-sky-900",
  SENT: "border-emerald-300 bg-emerald-50 text-emerald-900",
  FAILED: "border-amber-300 bg-amber-50 text-amber-900",
  DEAD: "border-rose-300 bg-rose-50 text-rose-900",
};
const statusIcon = {
  PENDING: Clock,
  SENDING: LoaderCircle,
  SENT: CircleCheck,
  FAILED: TriangleAlert,
  DEAD: CircleX,
};
// The worker only writes DELIVERY_FAILED today; unknown codes fall back to a generic text and keep the raw code visible.
const errorLabels = {
  DELIVERY_FAILED: "Không gửi được email tới hộp thư người nhận",
};
const typeLabels = {
  BOOKING_CREATED: "Đặt lịch mới",
  BOOKING_CONFIRMED: "Xác nhận đặt lịch",
  BOOKING_RESCHEDULED: "Đổi lịch",
  BOOKING_CANCELLED: "Hủy lịch",
  SERVICES_CHANGED: "Thay đổi dịch vụ",
  REMINDER_24H: "Nhắc lịch 24 giờ",
  REFUND_CONFIRMED: "Xác nhận hoàn tiền",
  TRACKING_RESEND: "Gửi lại liên kết theo dõi",
};

const emptyFilters = () => ({ trangThai: "", loai: "", maDon: "", tuNgay: "", denNgay: "" });
const draft = ref(emptyFilters());
const applied = ref(emptyFilters());
const maxRangeDays = 90;
// { message, fields: ["tuNgay" | "denNgay"] } — shown inline; the last applied results stay on screen.
const filterIssue = ref(null);
const submitted = ref(false);
// Inline message for the Mã đơn control; kept apart from the date issue so each error sits on its own field.
const maDonIssue = ref("");
// True after a filter was rejected (client or server): the table still shows the previous result.
const filterNotApplied = ref(false);
const maDonInput = ref(null);
const invalidFields = computed(() => ({
  tuNgay: filterIssue.value?.fields.includes("tuNgay") ?? false,
  denNgay: filterIssue.value?.fields.includes("denNgay") ?? false,
}));
const dateDescribedBy = computed(() =>
  filterIssue.value ? "outbox-date-hint outbox-filter-error" : "outbox-date-hint",
);
const hasFilters = computed(() => Object.values(applied.value).some(Boolean));

const results = ref({ items: [], trang: 1, kichThuocTrang: pageSize, tongSo: 0 });
const requestedPage = ref(1);
const loading = ref(false);
const listError = ref("");
const forbidden = ref(false);
const message = ref("");
const tableRegion = ref(null);
let loadSequence = 0;

const command = useSpaCommand();
const { busy, uncertain } = command;
const target = ref(null);
const retryError = ref("");
let trigger = null;

// Reason codes come from E65 (`lyDoKhongChoGuiLai`); unknown codes fall back to a generic message.
const blockReasonLabels = {
  APPOINTMENT_PASSED: "Lịch hẹn đã qua",
  APPOINTMENT_CHANGED: "Lịch hẹn đã thay đổi",
  BOOKING_CANCELLED: "Đơn đã hủy",
  BOOKING_STATE_INVALID: "Trạng thái đơn không phù hợp để gửi lại",
  NEWER_EMAIL_EXISTS: "Đã có email mới hơn cho cùng đơn",
  EMAIL_EXPIRED: "Email quá hạn gửi lại (hơn 90 ngày)",
};
const blockReasonLabel = (code) => blockReasonLabels[code] || "Không thể gửi lại email này";

function attemptsText(count) {
  const attempts = Number(count) || 0;
  return attempts > 0 ? `Đã thử ${attempts} lần` : "Chưa thử";
}

function errorMessage(code) {
  return errorLabels[code] || "Lỗi gửi email chưa xác định";
}

function dayNumber(value) {
  const [year, month, day] = value.split("-").map(Number);
  return Date.UTC(year, month - 1, day) / 86400000;
}

function validateDates({ tuNgay, denNgay }) {
  if (!tuNgay && !denNgay) return null;
  if (!tuNgay || !denNgay) {
    return {
      message: "Cần nhập cả hai ngày khi lọc theo khoảng ngày.",
      fields: [tuNgay ? "denNgay" : "tuNgay"],
    };
  }
  const span = dayNumber(denNgay) - dayNumber(tuNgay) + 1;
  if (span < 1) return { message: "Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.", fields: ["denNgay"] };
  if (span > maxRangeDays) {
    return { message: `Khoảng ngày tối đa ${maxRangeDays} ngày (tính cả hai đầu).`, fields: ["denNgay"] };
  }
  return null;
}

const maxMaDon = 2147483647;
const maDonMessage = "Mã đơn phải là số nguyên dương, tối đa 2147483647.";

// Blank means "no filter". Anything else must be a positive Int32 written as plain digits (the same rule as
// the API); 0, negatives, decimals, exponent notation and overflow are rejected here instead of being sent or,
// worse, silently dropped as a falsy value.
function validateMaDon(value) {
  if (maDonInput.value?.validity?.badInput) return maDonMessage;
  if (value === "" || value === null || value === undefined) return "";
  const text = String(value).trim();
  if (!text) return "";
  if (!/^\d+$/.test(text)) return maDonMessage;
  const id = Number(text);
  return id >= 1 && id <= maxMaDon ? "" : maDonMessage;
}

// Route a server rejection to the control it names (errors[].field); anything else goes to the general slot.
function applyServerIssues(error) {
  const items = Array.isArray(error?.errors) ? error.errors : [];
  const named = (field) => items.find((item) => String(item?.field).toLowerCase() === field.toLowerCase());
  const maDonError = named("maDon");
  maDonIssue.value = maDonError ? maDonError.message || maDonMessage : "";
  const dateFields = ["tuNgay", "denNgay"].filter((field) => named(field));
  const rest = items.filter((item) => !["maDon", "tuNgay", "denNgay"].includes(item?.field));
  if (dateFields.length) {
    filterIssue.value = { message: named(dateFields[0]).message || error.message, fields: dateFields };
  } else if (rest.length || (!maDonError && error?.message)) {
    // INVALID_DATE_RANGE without a field still belongs to the range inputs.
    const fields = error?.errorCode === "INVALID_DATE_RANGE" ? ["denNgay"] : [];
    filterIssue.value = { message: rest[0]?.message || error.message, fields };
  } else {
    filterIssue.value = null;
  }
  filterNotApplied.value = true;
}

// After the first submit attempt the message follows the inputs, so it disappears as soon as the range is valid.
watch(
  () => [draft.value.tuNgay, draft.value.denNgay],
  () => {
    if (submitted.value) filterIssue.value = validateDates(draft.value);
  },
);
watch(
  () => draft.value.maDon,
  (value) => {
    if (submitted.value) maDonIssue.value = validateMaDon(value);
  },
);

async function load(page, { revertTo = null } = {}) {
  const sequence = ++loadSequence;
  requestedPage.value = page;
  loading.value = true;
  listError.value = "";
  try {
    const filters = Object.fromEntries(Object.entries(applied.value).filter(([, value]) => value));
    const response = await emailOutboxService.list({ ...filters, page, size: pageSize });
    if (sequence !== loadSequence) return;
    if (!response?.success) throw response;
    if (!Array.isArray(response.data?.items)) throw new Error("Dữ liệu email outbox chưa đúng định dạng.");
    // A retry can move the only row on the last page out of the filtered list. Go back to the last page that
    // still exists instead of showing an empty state. lastPage < page, so each redirect strictly lowers the page
    // and this cannot loop; applied filters are untouched.
    const total = Number(response.data.tongSo) || 0;
    const lastPage = Math.max(1, Math.ceil(total / (Number(response.data.kichThuocTrang) || pageSize)));
    if (!response.data.items.length && total > 0 && page > lastPage) {
      await load(lastPage);
      return;
    }
    results.value = response.data;
  } catch (error) {
    if (sequence !== loadSequence) return;
    if (revertTo && ["INVALID_DATE_RANGE", "VALIDATION_FAILED"].includes(error?.errorCode)) {
      // The server rejected the new filter: keep the previous results and filters, explain next to the input it names.
      applied.value = revertTo;
      applyServerIssues(error);
      return;
    }
    if (error?.errorCode === "FORBIDDEN") forbidden.value = true;
    else listError.value = error?.message || "Không tải được danh sách email outbox.";
  } finally {
    if (sequence === loadSequence) loading.value = false;
  }
}

function applyFilters() {
  submitted.value = true;
  filterIssue.value = validateDates(draft.value);
  maDonIssue.value = validateMaDon(draft.value.maDon);
  if (filterIssue.value || maDonIssue.value) {
    // Nothing is sent: the table keeps the last valid result and says so.
    filterNotApplied.value = true;
    return;
  }
  filterNotApplied.value = false;
  const previous = applied.value;
  const maDon = String(draft.value.maDon ?? "").trim();
  applied.value = { ...draft.value, maDon: maDon ? Number(maDon) : "" };
  message.value = "";
  void load(1, { revertTo: previous });
}

function clearFilters() {
  draft.value = emptyFilters();
  submitted.value = false;
  filterIssue.value = null;
  maDonIssue.value = "";
  filterNotApplied.value = false;
  applied.value = emptyFilters();
  message.value = "";
  void load(1);
}

function openRetry(item, event) {
  command.reset();
  trigger = event?.currentTarget ?? null;
  target.value = item;
  retryError.value = "";
  message.value = "";
}

function closeRetry(visible) {
  if (visible || busy.value || uncertain.value) return;
  target.value = null;
  void nextTick(() => (trigger?.isConnected ? trigger : tableRegion.value)?.focus?.());
}

async function confirmRetry() {
  if (!target.value || busy.value) return;
  retryError.value = "";
  try {
    const response = await command.run({ id: target.value.id }, emailOutboxService.retry);
    target.value = null;
    message.value = response?.message || "Đã đưa email vào hàng đợi gửi lại.";
    await load(requestedPage.value);
    void nextTick(() => (trigger?.isConnected ? trigger : tableRegion.value)?.focus?.());
  } catch (error) {
    if (error?.errorCode === "FORBIDDEN") {
      retryError.value = "Bạn không có quyền gửi lại email.";
    } else if (error?.errorCode === "INVALID_TRANSITION") {
      retryError.value = error.message;
      await load(requestedPage.value);
    } else {
      retryError.value = error?.errors?.[0]?.message || error?.message || "Không gửi lại được email.";
    }
  }
}

onMounted(() => load(1));
onBeforeUnmount(() => {
  loadSequence++;
  command.reset();
});
</script>
