<template>
  <div class="booking-workspace min-w-0" :aria-busy="loading">
    <div
      class="grid min-w-0 items-start gap-5"
      :class="{ 'booking-with-pane': Boolean(pane) && paneMode === 'side' }"
    >
      <div class="min-w-0 space-y-4">
        <!-- Thanh tiêu đề và nút thao tác chính -->
        <div class="flex flex-wrap items-center justify-between gap-3">
          <h2>Lịch booking</h2>
          <div class="flex flex-wrap items-center gap-2">
            <button
              v-if="auth.can('CUSTOMER_LOOKUP')"
              type="button"
              class="btn"
              data-testid="open-lookup"
              :disabled="isLocked"
              @click="openLookup"
            >
              Tra khách
            </button>
            <button
              v-if="auth.can('BOOKING_CREATE')"
              type="button"
              class="btn-primary"
              data-testid="create-counter-booking"
              :disabled="isLocked"
              @click="openCounterCreate"
            >
              + Tạo đơn tại quầy
            </button>
          </div>
        </div>

        <!-- Thanh chuyển Spa/Lưu trú, Theo ngày/7 ngày, Ô tìm -->
        <div class="flex flex-wrap items-center gap-3">
          <div
            v-if="hasExplicitGrant(auth.user, 'BOOKING_APPROVE')"
            class="inline-flex rounded-xl bg-app-border p-1"
            role="tablist"
            aria-label="Chế độ xem quầy"
          >
            <button
              type="button"
              role="tab"
              class="min-h-11 rounded-lg px-3.5 text-sm font-bold transition-colors duration-150"
              :class="viewMode === 'bookings' ? 'bg-app-surface text-primary-700 shadow-sm' : 'text-stone-700 hover:text-slate-900'"
              :aria-selected="viewMode === 'bookings'"
              data-testid="tab-bookings"
              :disabled="isLocked"
              @click="switchTab('bookings')"
            >
              Spa
            </button>
            <button
              type="button"
              role="tab"
              class="min-h-11 rounded-lg px-3.5 text-sm font-bold transition-colors duration-150"
              :class="viewMode === 'stays' ? 'bg-app-surface text-primary-700 shadow-sm' : 'text-stone-700 hover:text-slate-900'"
              :aria-selected="viewMode === 'stays'"
              data-testid="tab-hotel-stays"
              :disabled="isLocked"
              @click="switchTab('stays')"
            >
              Lưu trú
            </button>
          </div>

          <div
            v-if="viewMode === 'bookings' && wide"
            class="inline-flex rounded-xl bg-app-border p-1"
            role="group"
            aria-label="Kiểu xem lịch"
          >
            <button
              type="button"
              data-testid="mode-day"
              class="min-h-11 rounded-lg px-3.5 text-sm font-bold transition-colors duration-150"
              :class="effectiveMode === 'day' ? 'bg-app-surface text-primary-700 shadow-sm' : 'text-stone-700 hover:text-slate-900'"
              :aria-pressed="effectiveMode === 'day'"
              @click="displayMode = 'day'"
            >
              Theo ngày
            </button>
            <button
              type="button"
              data-testid="mode-week"
              class="min-h-11 rounded-lg px-3.5 text-sm font-bold transition-colors duration-150"
              :class="effectiveMode === 'week' ? 'bg-app-surface text-primary-700 shadow-sm' : 'text-stone-700 hover:text-slate-900'"
              :aria-pressed="effectiveMode === 'week'"
              @click="displayMode = 'week'"
            >
              7 ngày
            </button>
          </div>

          <label v-if="viewMode === 'bookings'" class="w-full min-w-0 basis-full sm:basis-auto sm:flex-1 sm:max-w-md">
            <span class="sr-only">Tìm trong 7 ngày</span>
            <input
              v-model="search"
              data-testid="booking-search"
              class="field min-h-11"
              type="search"
              placeholder="Tìm trong 7 ngày: tên, SĐT, bé, mã đơn"
            />
          </label>
        </div>

        <div v-if="error" role="alert" class="error">{{ error }}</div>
        <p v-if="message" role="status" class="success">{{ message }}</p>

        <template v-if="viewMode === 'bookings'">
          <!-- Dải báo hàng chờ duyệt -->
          <button
            v-if="orderedPending.length > 0"
            type="button"
            data-testid="open-queue"
            class="flex min-h-11 w-full flex-wrap items-center justify-between gap-3 rounded-2xl border border-amber-200 bg-pastel-amber px-4 py-3 text-left text-sm text-stone-900 transition-colors duration-150 hover:border-amber-300 hover:bg-amber-50"
            :disabled="isLocked"
            @click="openQueue"
          >
            <span class="break-words">
              <strong class="font-extrabold text-amber-900">{{ orderedPending.length }} đơn chờ duyệt.</strong>
              <span v-if="earliestSummary" class="ml-1 text-stone-700">Sớm nhất: {{ earliestSummary }}</span>
            </span>
            <span class="inline-flex shrink-0 items-center gap-1 font-bold text-primary-700">
              <span>Xem và duyệt</span>
              <ChevronRight :size="16" aria-hidden="true" />
            </span>
          </button>

          <BookingCalendar
            :bookings="store.calendarBookings"
            :failures="store.calendarFailures"
            :unloaded="store.calendarUnloaded"
            :shifts="shifts"
            :week-start="weekStart"
            :day="selectedDay"
            :today="today"
            :mode="effectiveMode"
            :filter="filter"
            :search="search"
            :selected-id="pane?.kind === 'booking' ? (selected?.maDon ?? null) : null"
            :loading="loading"
            @update:day="selectedDay = $event"
            @update:filter="filter = $event"
            @move-week="moveWeek"
            @go-today="goToday"
            @clear="clearFilters"
            @reload="loadAll"
            @open="openDetail"
          />
        </template>

        <HotelStayList
          v-else
          ref="hotelStayListRef"
          :today="today"
          :initial-group="stayGroup"
          @open-booking="openStayFromList"
        />
      </div>

      <!-- Khung phải (>=901px, giữ nguyên instance khi thu hẹp cửa sổ để không mất chữ đang gõ) -->
      <aside
        v-if="pane && paneMode === 'side'"
        data-testid="booking-pane"
        class="booking-side"
        :class="{ 'booking-side-overlay': !wide }"
        @keydown.esc="onPaneEsc"
      >
        <div class="mb-4 flex items-center justify-between gap-2 border-b border-app-border pb-3">
          <div class="min-w-0 space-y-1">
            <button
              v-if="pane.kind === 'booking' && pane.fromQueue"
              type="button"
              data-testid="back-to-queue"
              class="inline-flex min-h-11 items-center gap-1 text-xs font-bold text-primary-700 hover:text-primary-800"
              :disabled="isLocked"
              @click="openQueue"
            >
              <ChevronLeft :size="16" aria-hidden="true" />
              <span>Quay lại hàng chờ</span>
            </button>
            <h2 ref="paneTitleRef" data-testid="pane-title" tabindex="-1" class="min-w-0 break-words text-lg font-extrabold text-slate-900">
              {{ paneHeading }}
            </h2>
          </div>
          <button
            type="button"
            data-testid="close-detail"
            aria-label="Đóng khung"
            class="btn min-w-11 shrink-0 px-2.5"
            :disabled="isLocked"
            @click="closePane"
          >
            <X :size="18" aria-hidden="true" />
          </button>
        </div>

        <LiveSpaBookingDetail
          v-if="pane.kind === 'booking' && selected"
          ref="detailRef"
          :key="selected.maDon"
          :booking="selected"
          :focus-pet-id="focusedPetId"
          :detail-state="detailState"
          @changed="changed"
          @busy="detailBusy = $event"
        />
        <BookingApprovalQueue
          v-else-if="pane.kind === 'queue'"
          ref="queueRef"
          :bookings="store.pendingBookings"
          :shifts="shifts"
          :failed="store.queueFailed"
          @open="openFromQueue"
          @confirmed="onQueueConfirmed"
          @stale="onQueueStale"
          @busy="queueBusy = $event"
          @reload="loadAll"
        />
        <CustomerLookupPanel v-else-if="pane.kind === 'lookup'" @select="applyCustomer" />
      </aside>
    </div>

    <!-- Khung dưới (<=900px lúc mở) -->
    <Dialog
      v-if="pane && paneMode === 'sheet'"
      :visible="true"
      modal
      position="bottom"
      :closable="false"
      :close-on-escape="false"
      :dismissable-mask="false"
      class="booking-sheet"
      :style="{ width: '100%', maxWidth: '42rem', maxHeight: '88dvh' }"
      @update:visible="!$event && closePane()"
    >
      <div data-testid="booking-pane" @keydown.esc="onPaneEsc">
        <div class="mb-4 flex items-center justify-between gap-2 border-b border-app-border pb-3">
          <div class="min-w-0 space-y-1">
            <button
              v-if="pane.kind === 'booking' && pane.fromQueue"
              type="button"
              data-testid="back-to-queue"
              class="inline-flex min-h-11 items-center gap-1 text-xs font-bold text-primary-700 hover:text-primary-800"
              :disabled="isLocked"
              @click="openQueue"
            >
              <ChevronLeft :size="16" aria-hidden="true" />
              <span>Quay lại hàng chờ</span>
            </button>
            <h2 ref="paneTitleRef" data-testid="pane-title" tabindex="-1" class="min-w-0 break-words text-lg font-extrabold text-slate-900">
              {{ paneHeading }}
            </h2>
          </div>
          <button
            type="button"
            data-testid="close-detail"
            aria-label="Đóng khung"
            class="btn min-w-11 shrink-0 px-2.5"
            :disabled="isLocked"
            @click="closePane"
          >
            <X :size="18" aria-hidden="true" />
          </button>
        </div>

        <LiveSpaBookingDetail
          v-if="pane.kind === 'booking' && selected"
          ref="detailRef"
          :key="selected.maDon"
          :booking="selected"
          :focus-pet-id="focusedPetId"
          :detail-state="detailState"
          @changed="changed"
          @busy="detailBusy = $event"
        />
        <BookingApprovalQueue
          v-else-if="pane.kind === 'queue'"
          ref="queueRef"
          :bookings="store.pendingBookings"
          :shifts="shifts"
          :failed="store.queueFailed"
          @open="openFromQueue"
          @confirmed="onQueueConfirmed"
          @stale="onQueueStale"
          @busy="queueBusy = $event"
          @reload="loadAll"
        />
        <CustomerLookupPanel v-else-if="pane.kind === 'lookup'" @select="applyCustomer" />
      </div>
    </Dialog>

    <Dialog
      :visible="createOpen"
      modal
      header="Tạo đơn tại quầy"
      :style="{ width: '72rem', maxWidth: '96vw' }"
      :pt="{ title: { class: '!font-heading !text-[27px] !font-extrabold !text-slate-900' } }"
      @update:visible="closeCounterCreate"
    >
      <LiveSpaBookingForm
        v-if="createOpen"
        :internal-mode="true"
        :initial-phone="initialPhone"
        :initial-customer-id="initialCustomerId"
        :can-lookup="auth.can('CUSTOMER_LOOKUP')"
        @created="counterCreated"
      />
    </Dialog>
  </div>
</template>

<script setup>
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import Dialog from "primevue/dialog";
import { ChevronLeft, ChevronRight, X } from "lucide-vue-next";
import { useWorkspaceStore } from "@/stores/workspace";
import { useAuthStore } from "@/stores/auth";
import { bookingService } from "@/services/api/bookingService";
import { catalogService } from "@/services/api/catalogService";
import BookingCalendar from "./BookingCalendar.vue";
import BookingApprovalQueue from "./BookingApprovalQueue.vue";
import LiveSpaBookingDetail from "./LiveSpaBookingDetail.vue";
import HotelStayList from "./HotelStayList.vue";
import LiveSpaBookingForm from "./LiveSpaBookingForm.vue";
import CustomerLookupPanel from "./CustomerLookupPanel.vue";
import { hasExplicitGrant } from "@/utils/permissions";
import { addDays, localDate, localHourMinute } from "@/utils/dates";
import {
  dayText,
  keepPetInfo,
  matchesFilter,
  matchesSearch,
  queueOrder,
  weekDates,
} from "@/utils/bookingCalendar";

const STAY_GROUPS = ["DANG_O", "NHAN_HOM_NAY", "TRA_HOM_NAY", "QUA_HAN"];

const store = useWorkspaceStore();
const auth = useAuthStore();
const route = useRoute();
const router = useRouter();

const now = ref(new Date());
const today = ref(localDate(now.value));
const weekStart = ref(today.value);
const selectedDay = ref(today.value);
const displayMode = ref("day");
const filter = ref("ALL");
const search = ref("");
const shifts = ref([]);

const media = typeof window !== "undefined" ? window.matchMedia?.("(min-width: 901px)") : null;
const wide = ref(media?.matches ?? true);
const effectiveMode = computed(() => (wide.value ? displayMode.value : "day"));

const loading = ref(false);
const error = ref("");
const message = ref("");
const pane = ref(null);
const paneMode = ref("side");
const paneTitleRef = ref(null);
const detailRef = ref(null);
const queueRef = ref(null);
const selected = ref(null);
const detailState = ref("ready");
const detailBusy = ref(false);
const queueBusy = ref(false);
const focusedPetId = ref(null);
const hotelStayListRef = ref(null);
const createOpen = ref(false);
const initialPhone = ref("");
const initialCustomerId = ref(undefined);

function unwrapLocked(refObj) {
  const exposed = refObj.value?.locked;
  return Boolean(typeof exposed === "object" && exposed !== null ? exposed.value : exposed);
}

const isLocked = computed(() =>
  detailBusy.value || queueBusy.value || unwrapLocked(detailRef) || unwrapLocked(queueRef),
);

const paneHeading = computed(() => {
  if (pane.value?.kind === "lookup") return "Tra khách";
  if (pane.value?.kind === "queue") return "Đơn chờ duyệt";
  return "Chi tiết đơn";
});

const stayGroup = computed(() =>
  STAY_GROUPS.includes(route.query.group) ? route.query.group : "DANG_O",
);
const viewMode = computed(() =>
  route.query.tab === "stays" && hasExplicitGrant(auth.user, "BOOKING_APPROVE") ? "stays" : "bookings",
);
const orderedPending = computed(() => queueOrder(store.pendingBookings, now.value));
const earliestSummary = computed(() => {
  const first = orderedPending.value[0];
  if (!first) return "";
  const name = first.khachHang?.tenKhachHang ?? first.khachHang?.hoTen ?? first.lienHe?.hoTen ?? "";
  const dayPart = first.date === today.value ? "hôm nay" : dayText(first.date).toLowerCase();
  const hhmm = first.thoiGianBatDau ? localHourMinute(new Date(first.thoiGianBatDau)) : "";
  const shift = shifts.value.find((s) => String(s.gioBatDau ?? "").slice(0, 5) === hhmm);
  const shiftPart = shift ? shift.tenCa.toLowerCase() : hhmm;
  return [name, dayPart, shiftPart].filter(Boolean).join(", ");
});

let loadSequence = 0;
let lookupSequence = 0;
let detailSequence = 0;
let clockTimer = null;

watch(
  () => store.scopeEpoch,
  () => {
    loadSequence++;
    lookupSequence++;
    detailSequence++;
    pane.value = null;
    selected.value = null;
    detailState.value = "ready";
    focusedPetId.value = null;
    createOpen.value = false;
    initialPhone.value = "";
    initialCustomerId.value = undefined;
    detailBusy.value = false;
    queueBusy.value = false;
    loading.value = false;
    message.value = "";
    error.value = "";
    search.value = "";
    filter.value = "ALL";
  },
  { flush: "sync" },
);

// A different account or grant set clears the calendar while this screen stays open.
watch(
  () => store.scopeKey,
  () => {
    if (auth.user) loadAll();
  },
);

function normalizeBooking(booking) {
  if (!booking) return booking;
  const startIso = booking.thoiGianBatDau ?? booking.batDauDuKien;
  const endIso = booking.ketThucDuKien;
  const contact = booking.lienHe ?? booking.hoaDon?.khach;
  return {
    ...booking,
    id: booking.id ?? booking.maDon,
    date: booking.date || (startIso ? localDate(new Date(startIso)) : ""),
    endDate: booking.endDate || (endIso ? localDate(new Date(endIso)) : ""),
    thoiGianBatDau: startIso,
    tongTienTamTinh: booking.tongTienTamTinh ?? booking.tongTamTinh,
    khachHang: booking.khachHang ?? (contact ? { ...contact, tenKhachHang: contact.hoTen } : undefined),
  };
}

function syncClock() {
  const nextNow = new Date();
  now.value = nextNow;
  const nextToday = localDate(nextNow);
  if (nextToday !== today.value) {
    const prevToday = today.value;
    today.value = nextToday;
    if (selectedDay.value === prevToday) {
      selectedDay.value = nextToday;
      weekStart.value = nextToday;
      loadWeek(nextToday);
    }
  }
}

function onVisibilityChange() {
  if (typeof document === "undefined" || document.visibilityState === "visible") {
    syncClock();
  }
}

function syncWide() {
  if (media) wide.value = media.matches;
}

function onMediaChange(event) {
  wide.value = event.matches;
}

function openPane(nextPane) {
  if (isLocked.value) return false;
  if (!pane.value) {
    syncWide();
    paneMode.value = wide.value ? "side" : "sheet";
  }
  if (nextPane.kind !== "booking") {
    detailSequence++;
    selected.value = null;
    focusedPetId.value = null;
    detailState.value = "ready";
  }
  pane.value = nextPane;
  nextTick(() => paneTitleRef.value?.focus?.());
  return true;
}

function closePane() {
  if (isLocked.value) return;
  const closedId = selected.value?.maDon ?? null;
  detailSequence++;
  lookupSequence++;
  pane.value = null;
  selected.value = null;
  focusedPetId.value = null;
  detailState.value = "ready";
  if (route.query.code) router.replace({ query: { ...route.query, code: undefined } });
  nextTick(() => {
    if (typeof document === "undefined") return;
    const card = closedId != null ? document.querySelector(`[data-testid="open-${closedId}"]`) : null;
    const target = card ?? document.querySelector('[data-testid="state-ALL"]');
    target?.focus?.();
  });
}

function hasNestedDialogOpen() {
  if (typeof document === "undefined") return false;
  const dialogs = document.querySelectorAll('[role="dialog"]');
  return paneMode.value === "sheet" ? dialogs.length > 1 : dialogs.length > 0;
}

function onPaneEsc() {
  if (!isLocked.value && !createOpen.value && !hasNestedDialogOpen()) closePane();
}

function onWindowKeydown(event) {
  if (event.key === "Escape" && pane.value && !createOpen.value && !isLocked.value && !hasNestedDialogOpen()) {
    closePane();
  }
}

function openLookup() {
  openPane({ kind: "lookup" });
}

async function loadShifts() {
  try {
    const response = await catalogService.getBookingOptions({ ngay: today.value });
    if (response?.success !== false && Array.isArray(response?.data?.ca)) {
      shifts.value = response.data.ca;
    }
  } catch {
    shifts.value = [];
  }
}

async function loadWeek(start = weekStart.value) {
  // A denied read also cleared the queue, so both parts must be read again.
  if (store.accessDenied) return loadAll();
  const seq = ++loadSequence;
  loading.value = true;
  try {
    await store.loadBookingWeek(start);
  } finally {
    if (seq === loadSequence) loading.value = false;
  }
}

async function loadAll() {
  const seq = ++loadSequence;
  loading.value = true;
  try {
    await Promise.all([store.loadBookingQueue(), store.loadBookingWeek(weekStart.value)]);
    return seq === loadSequence;
  } finally {
    if (seq === loadSequence) loading.value = false;
  }
}

async function goToDay(date) {
  if (!date) return;
  selectedDay.value = date;
  if (!weekDates(weekStart.value).includes(date)) {
    weekStart.value = date;
    await loadWeek(date);
  }
}

async function showBooking(booking) {
  if (!booking) return;
  if (booking.date) await goToDay(booking.date);
  if (!matchesFilter(booking, filter.value)) filter.value = "ALL";
  if (!matchesSearch(booking, search.value)) search.value = "";
}

function moveWeek(delta) {
  weekStart.value = addDays(weekStart.value, delta);
  selectedDay.value = addDays(selectedDay.value, delta);
  loadWeek(weekStart.value);
}

function goToday() {
  syncClock();
  weekStart.value = today.value;
  selectedDay.value = today.value;
  loadWeek(today.value);
}

function clearFilters() {
  filter.value = "ALL";
  search.value = "";
}

function openQueue() {
  openPane({ kind: "queue" });
}

function openFromQueue(booking) {
  openDetail(booking, null, { fromQueue: true });
}

function onQueueConfirmed(booking) {
  store.settleBooking(normalizeBooking(booking));
  loadAll();
}

function onQueueStale() {
  loadAll();
}

function switchTab(tab) {
  if (isLocked.value) return;
  const query = { ...route.query };
  if (tab === "stays") {
    query.tab = "stays";
    if (!STAY_GROUPS.includes(query.group)) query.group = "DANG_O";
  } else {
    delete query.tab;
    delete query.group;
  }
  router.replace({ query });
}

function openCounterCreate() {
  if (isLocked.value) return;
  initialPhone.value = "";
  initialCustomerId.value = undefined;
  createOpen.value = true;
}

function closeCounterCreate(visible) {
  createOpen.value = visible;
  if (!visible) {
    initialPhone.value = "";
    initialCustomerId.value = undefined;
  }
}

function applyCustomer({ soDienThoai, maKhachHang } = {}) {
  if (pane.value?.kind === "lookup") closePane();
  initialPhone.value = soDienThoai ?? "";
  initialCustomerId.value = maKhachHang ?? undefined;
  createOpen.value = true;
}

async function refreshDetail(bookingId) {
  if (typeof bookingService.getBookingDetail !== "function") {
    detailState.value = "ready";
    return;
  }
  const current = ++detailSequence;
  detailState.value = "loading";
  try {
    const response = await bookingService.getBookingDetail({ bookingId });
    if (current !== detailSequence || pane.value?.kind !== "booking" || selected.value?.maDon !== bookingId) return;
    if (response?.success === false || !response?.data) {
      detailState.value = "error";
      return;
    }
    const fresh = response.data;
    const nextStart = fresh.batDauDuKien ?? fresh.thoiGianBatDau;
    selected.value = normalizeBooking({
      ...selected.value,
      ...fresh,
      date: fresh.date || (nextStart ? localDate(new Date(nextStart)) : selected.value.date),
      canhBao: fresh.canhBao ?? selected.value.canhBao,
      mocCuoiCa: fresh.mocCuoiCa ?? selected.value.mocCuoiCa,
      thuCung: Array.isArray(fresh.thuCung)
        ? keepPetInfo(selected.value.thuCung, fresh.thuCung)
        : selected.value.thuCung,
    });
    detailState.value = "ready";
  } catch {
    if (current !== detailSequence || pane.value?.kind !== "booking" || selected.value?.maDon !== bookingId) return;
    detailState.value = "error";
  }
}

async function openDetail(booking, petId = null, options = {}) {
  if (isLocked.value) return;
  focusedPetId.value = petId ?? null;
  selected.value = normalizeBooking({ ...booking });
  if (!openPane({ kind: "booking", fromQueue: Boolean(options.fromQueue) })) return;
  await refreshDetail(booking.maDon);
}

async function openStayFromList({ bookingId, petId, maDon, maChiTietDon } = {}) {
  const id = maDon ?? bookingId;
  const targetPetId = maChiTietDon ?? petId ?? null;
  if (!id || isLocked.value) return;
  focusedPetId.value = targetPetId;
  error.value = "";
  const current = ++detailSequence;
  try {
    const response = await bookingService.getBookingDetail({ bookingId: id });
    if (current !== detailSequence) return;
    if (response?.success === false || !response?.data) throw response || new Error("Không tải được chi tiết đơn.");
    selected.value = normalizeBooking({ ...response.data });
    detailState.value = "ready";
    openPane({ kind: "booking" });
  } catch (e) {
    if (current === detailSequence) {
      focusedPetId.value = null;
      error.value = e?.message || "Không tải được chi tiết đơn lưu trú.";
    }
  }
}

async function counterCreated(created) {
  createOpen.value = false;
  initialPhone.value = "";
  initialCustomerId.value = undefined;
  const normalized = normalizeBooking(created);
  message.value = `Đã tạo đơn ${normalized.trackingCode}.`;
  store.settleBooking(normalized);
  await showBooking(normalized);
  await openDetail(normalized);
  if (normalized.trangThai === "PENDING") {
    store.loadBookingQueue();
  }
}

async function changed(change = {}) {
  const prevDate = selected.value?.date;
  const openedFromQueue = Boolean(pane.value?.kind === "booking" && pane.value.fromQueue);
  if (change.booking) {
    const nextStart = change.booking.batDauDuKien ?? change.booking.thoiGianBatDau;
    const nextDate = change.booking.date || (nextStart ? localDate(new Date(nextStart)) : prevDate);
    const merged = normalizeBooking({
      ...selected.value,
      ...change.booking,
      date: nextDate,
      canhBao: change.booking.canhBao ?? selected.value?.canhBao,
      mocCuoiCa: change.booking.mocCuoiCa ?? selected.value?.mocCuoiCa,
      thuCung: Array.isArray(change.booking.thuCung)
        ? keepPetInfo(selected.value?.thuCung, change.booking.thuCung)
        : selected.value?.thuCung,
    });
    selected.value = merged;
    store.settleBooking(merged);
    if (openedFromQueue && merged.trangThai && merged.trangThai !== "PENDING") {
      detailBusy.value = false;
      openPane({ kind: "queue" });
      loadAll();
      return;
    }
    if (merged.date && merged.date !== prevDate) {
      await showBooking(merged);
    }
  }
  if (change.invoice && selected.value) {
    selected.value = { ...selected.value, hoaDon: change.invoice };
  }
  if (change.pet && selected.value) {
    const updatedPets = (selected.value.thuCung ?? []).map((pet) =>
      pet.maChiTietDon === change.pet.maChiTietDon ? keepPetInfo([pet], [change.pet])[0] : pet,
    );
    selected.value = {
      ...selected.value,
      trangThai: change.reloadOnly ? selected.value.trangThai : change.trangThai,
      thuCung: updatedPets,
    };
    store.settleBooking(selected.value);
  }

  const loaded = await loadAll();
  // Stays can start before the loaded week, so refresh them before any early return below.
  if (viewMode.value === "stays") {
    hotelStayListRef.value?.refresh({ checkPetId: change.pet?.maChiTietDon ?? focusedPetId.value });
  }
  if (!loaded) return;

  const stillLoaded =
    selected.value &&
    (store.calendarBookings.some((b) => b.maDon === selected.value.maDon) ||
      store.pendingBookings.some((b) => b.maDon === selected.value.maDon));

  if (change.reloadOnly && selected.value && !stillLoaded) {
    detailSequence++;
    pane.value = null;
    selected.value = null;
    focusedPetId.value = null;
    message.value = "Đã bàn giao thú cưng.";
    return;
  }
  if (!change.reloadOnly && selected.value) {
    await refreshDetail(selected.value.maDon);
  }
}

async function openNotification(code, pendingLoad = null) {
  if (!code || isLocked.value) return;
  const current = ++lookupSequence;
  detailSequence++;
  pane.value = null;
  selected.value = null;
  loading.value = true;
  try {
    if (pendingLoad) {
      await pendingLoad;
    } else {
      await store.loadBookingQueue();
    }
    if (current !== lookupSequence) return;
    if (store.queueFailed) {
      error.value = "Không tải được lịch hẹn từ thông báo.";
      return;
    }
    const found = store.pendingBookings.find((b) => b.trackingCode === code);
    if (found) {
      error.value = "";
      await openDetail(found);
      return;
    }
    message.value =
      "Không tìm thấy lịch hẹn đang chờ từ thông báo. Đơn có thể đã đổi trạng thái; chọn bộ lọc để kiểm tra lại.";
  } finally {
    if (current === lookupSequence) loading.value = false;
  }
}

watch(
  () => route.query.code,
  (code) => {
    if (code) openNotification(code);
  },
);

function refresh() {
  if (!isLocked.value) loadAll();
}

onMounted(() => {
  window.addEventListener("petspa-workspace-updated", refresh);
  window.addEventListener("keydown", onWindowKeydown);
  window.addEventListener("resize", syncWide);
  document.addEventListener("visibilitychange", onVisibilityChange);
  media?.addEventListener?.("change", onMediaChange);
  clockTimer = setInterval(syncClock, 60_000);
  loadShifts();
  const initialLoad = loadAll();
  if (route.query.code) openNotification(route.query.code, initialLoad);
});

onBeforeUnmount(() => {
  loadSequence++;
  lookupSequence++;
  detailSequence++;
  if (clockTimer) clearInterval(clockTimer);
  window.removeEventListener("petspa-workspace-updated", refresh);
  window.removeEventListener("keydown", onWindowKeydown);
  window.removeEventListener("resize", syncWide);
  document.removeEventListener("visibilitychange", onVisibilityChange);
  media?.removeEventListener?.("change", onMediaChange);
});

defineExpose({ goToDay, showBooking, openPane, closePane });
</script>

<style scoped>
.booking-workspace,
:global(.booking-sheet) {
  overflow-wrap: anywhere;
}

@media (min-width: 901px) {
  .booking-with-pane {
    grid-template-columns: minmax(0, 1fr) clamp(390px, 42%, 560px);
  }
}

.booking-side {
  @apply sticky top-20 max-h-[calc(100dvh-6rem)] overflow-auto rounded-2xl border border-app-border bg-app-surface p-5 shadow-card;
}

.booking-side-overlay {
  position: fixed;
  inset: 0;
  top: 0;
  z-index: 1200;
  max-height: 100dvh;
  border-radius: 0;
}

:global(.booking-sheet) {
  border-radius: 1.25rem 1.25rem 0 0;
  margin: 0;
}

:global(.booking-sheet .p-dialog-content) {
  padding: 1.25rem;
}
</style>
