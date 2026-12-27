<template>
  <div class="min-w-0 space-y-4" :aria-busy="loading">
    <!-- Thanh tiêu đề và nút thao tác chính -->
    <div class="flex flex-wrap items-center justify-between gap-3">
      <h2>Lịch booking</h2>
      <div class="flex flex-wrap items-center gap-2">
        <button
          v-if="auth.can('CUSTOMER_LOOKUP')"
          type="button"
          class="btn"
          data-testid="open-lookup"
          :disabled="detailBusy"
          @click="lookupOpen = true"
        >
          Tra khách
        </button>
        <button
          v-if="auth.can('BOOKING_CREATE')"
          type="button"
          class="btn-primary"
          data-testid="create-counter-booking"
          :disabled="detailBusy"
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
        class="inline-flex rounded-xl border border-app-border bg-app-surface p-1"
        role="tablist"
        aria-label="Chế độ xem quầy"
      >
        <button
          type="button"
          role="tab"
          class="min-h-11 rounded-lg px-3.5 text-sm font-bold transition-colors duration-150"
          :class="viewMode === 'bookings' ? 'bg-teal-50 text-teal-800 ring-1 ring-inset ring-teal-200' : 'text-stone-700 hover:bg-app-subtle'"
          :aria-selected="viewMode === 'bookings'"
          data-testid="tab-bookings"
          :disabled="detailBusy"
          @click="switchTab('bookings')"
        >
          Spa
        </button>
        <button
          type="button"
          role="tab"
          class="min-h-11 rounded-lg px-3.5 text-sm font-bold transition-colors duration-150"
          :class="viewMode === 'stays' ? 'bg-teal-50 text-teal-800 ring-1 ring-inset ring-teal-200' : 'text-stone-700 hover:bg-app-subtle'"
          :aria-selected="viewMode === 'stays'"
          data-testid="tab-hotel-stays"
          :disabled="detailBusy"
          @click="switchTab('stays')"
        >
          Lưu trú
        </button>
      </div>

      <div
        v-if="viewMode === 'bookings' && wide"
        class="inline-flex rounded-xl border border-app-border bg-app-surface p-1"
        role="group"
        aria-label="Kiểu xem lịch"
      >
        <button
          type="button"
          data-testid="mode-day"
          class="min-h-11 rounded-lg px-3.5 text-sm font-bold transition-colors duration-150"
          :class="effectiveMode === 'day' ? 'bg-teal-50 text-teal-800 ring-1 ring-inset ring-teal-200' : 'text-stone-700 hover:bg-app-subtle'"
          :aria-pressed="effectiveMode === 'day'"
          @click="displayMode = 'day'"
        >
          Theo ngày
        </button>
        <button
          type="button"
          data-testid="mode-week"
          class="min-h-11 rounded-lg px-3.5 text-sm font-bold transition-colors duration-150"
          :class="effectiveMode === 'week' ? 'bg-teal-50 text-teal-800 ring-1 ring-inset ring-teal-200' : 'text-stone-700 hover:bg-app-subtle'"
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
        class="flex min-h-11 w-full flex-wrap items-center justify-between gap-3 rounded-2xl border border-amber-300 bg-pastel-amber px-4 py-3 text-left text-sm text-slate-900 transition-colors duration-150 hover:border-amber-400 hover:bg-amber-50"
        :disabled="detailBusy"
        @click="openFirstPending"
      >
        <span class="break-words">
          <strong class="font-extrabold text-amber-900">{{ orderedPending.length }} đơn chờ duyệt.</strong>
          <span v-if="earliestSummary" class="ml-1 text-slate-700">Sớm nhất: {{ earliestSummary }}</span>
        </span>
        <span class="inline-flex shrink-0 items-center gap-1 font-bold text-primary-700">
          <span>Xem và duyệt</span>
          <ChevronRight :size="16" aria-hidden="true" />
        </span>
      </button>

      <BookingCalendar
        :bookings="store.calendarBookings"
        :failures="store.calendarFailures"
        :shifts="shifts"
        :week-start="weekStart"
        :day="selectedDay"
        :today="today"
        :mode="effectiveMode"
        :filter="filter"
        :search="search"
        :selected-id="selected?.maDon ?? null"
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
      :initial-group="stayGroup"
      @open-booking="openStayFromList"
    />

    <Dialog
      :visible="!!selected"
      modal
      header="Chi tiết đơn"
      :closable="!detailBusy"
      :close-on-escape="!detailBusy"
      :style="{ width: '60rem', maxWidth: '96vw' }"
      @update:visible="close"
    >
      <LiveSpaBookingDetail
        v-if="selected"
        :key="selected.maDon"
        :booking="selected"
        :focus-pet-id="focusedPetId"
        @changed="changed"
        @busy="detailBusy = $event"
      />
    </Dialog>

    <Dialog
      :visible="lookupOpen"
      modal
      header="Tra khách"
      :style="{ width: '48rem', maxWidth: '96vw' }"
      @update:visible="lookupOpen = $event"
    >
      <CustomerLookupPanel v-if="lookupOpen" @select="applyCustomer" />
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
import { computed, onBeforeUnmount, onMounted, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import Dialog from "primevue/dialog";
import { ChevronRight } from "lucide-vue-next";
import { useWorkspaceStore } from "@/stores/workspace";
import { useAuthStore } from "@/stores/auth";
import { bookingService } from "@/services/api/bookingService";
import { catalogService } from "@/services/api/catalogService";
import BookingCalendar from "./BookingCalendar.vue";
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
const selected = ref(null);
const detailBusy = ref(false);
const focusedPetId = ref(null);
const hotelStayListRef = ref(null);
const lookupOpen = ref(false);
const createOpen = ref(false);
const initialPhone = ref("");
const initialCustomerId = ref(undefined);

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
    selected.value = null;
    focusedPetId.value = null;
    lookupOpen.value = false;
    createOpen.value = false;
    initialPhone.value = "";
    initialCustomerId.value = undefined;
    detailBusy.value = false;
    loading.value = false;
    message.value = "";
    error.value = "";
    search.value = "";
    filter.value = "ALL";
  },
  { flush: "sync" },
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

function onMediaChange(event) {
  wide.value = event.matches;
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
    if (seq !== loadSequence) return false;
    if (selected.value && !detailBusy.value) {
      const updated =
        store.calendarBookings.find((b) => b.maDon === selected.value.maDon) ??
        store.pendingBookings.find((b) => b.maDon === selected.value.maDon);
      if (updated) {
        selected.value = {
          ...selected.value,
          ...updated,
          thuCung: keepPetInfo(selected.value.thuCung, updated.thuCung),
        };
      }
    }
    return true;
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

function openFirstPending() {
  if (detailBusy.value || !orderedPending.value.length) return;
  openDetail(orderedPending.value[0]);
}

function switchTab(tab) {
  if (detailBusy.value) return;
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
  lookupOpen.value = false;
  initialPhone.value = soDienThoai ?? "";
  initialCustomerId.value = maKhachHang ?? undefined;
  createOpen.value = true;
}

async function openDetail(booking, petId = null) {
  focusedPetId.value = petId ?? null;
  selected.value = { ...booking };
  if (typeof bookingService.getBookingDetail !== "function") return;
  const current = ++detailSequence;
  try {
    const response = await bookingService.getBookingDetail({ bookingId: booking.maDon });
    if (current === detailSequence && selected.value?.maDon === booking.maDon && response?.success && response.data) {
      selected.value = { ...selected.value, ...response.data };
    }
  } catch (e) {
    if (current === detailSequence) error.value = e.message || "Không tải được chi tiết đơn.";
  }
}

async function openStayFromList({ bookingId, petId, maDon, maChiTietDon } = {}) {
  const id = maDon ?? bookingId;
  const targetPetId = maChiTietDon ?? petId ?? null;
  if (!id || detailBusy.value) return;
  focusedPetId.value = targetPetId;
  error.value = "";
  const current = ++detailSequence;
  try {
    const response = await bookingService.getBookingDetail({ bookingId: id });
    if (current !== detailSequence) return;
    if (response?.success === false || !response?.data) throw response || new Error("Không tải được chi tiết đơn.");
    selected.value = { ...response.data };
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
  if (change.booking) {
    const merged = normalizeBooking({
      ...selected.value,
      ...change.booking,
      canhBao: change.booking.canhBao ?? selected.value?.canhBao,
      mocCuoiCa: change.booking.mocCuoiCa ?? selected.value?.mocCuoiCa,
      thuCung: Array.isArray(change.booking.thuCung)
        ? keepPetInfo(selected.value?.thuCung, change.booking.thuCung)
        : selected.value?.thuCung,
    });
    selected.value = merged;
    store.settleBooking(merged);
  }
  if (change.invoice && selected.value) {
    selected.value = { ...selected.value, hoaDon: change.invoice };
  }
  if (change.pet && selected.value) {
    selected.value = {
      ...selected.value,
      trangThai: change.reloadOnly ? selected.value.trangThai : change.trangThai,
      thuCung: (selected.value.thuCung ?? []).map((pet) =>
        pet.maChiTietDon === change.pet.maChiTietDon ? keepPetInfo([pet], [change.pet])[0] : pet,
      ),
    };
  }

  const loaded = await loadAll();
  if (!loaded) return;

  const stillLoaded =
    selected.value &&
    (store.calendarBookings.some((b) => b.maDon === selected.value.maDon) ||
      store.pendingBookings.some((b) => b.maDon === selected.value.maDon));

  if (change.reloadOnly && selected.value && !stillLoaded) {
    selected.value = null;
    message.value =
      "Đã bàn giao. Đơn không nằm trong trang hiện tại; đổi bộ lọc hoặc trang để xem trạng thái từ server.";
    return;
  }
  if (!change.reloadOnly && selected.value) {
    const refreshed =
      store.calendarBookings.find((b) => b.maDon === selected.value.maDon) ??
      store.pendingBookings.find((b) => b.maDon === selected.value.maDon);
    await openDetail(refreshed ? { ...selected.value, ...refreshed } : selected.value, focusedPetId.value);
  }
  if (viewMode.value === "stays") {
    await hotelStayListRef.value?.refresh({ checkPetId: change.pet?.maChiTietDon ?? focusedPetId.value });
  }
}

async function openNotification(code, pendingLoad = null) {
  if (!code || detailBusy.value) return;
  const current = ++lookupSequence;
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

function close(visible) {
  if (!visible && !detailBusy.value) {
    selected.value = null;
    focusedPetId.value = null;
    lookupSequence++;
    if (route.query.code) router.replace({ query: { ...route.query, code: undefined } });
  }
}

function refresh() {
  if (!detailBusy.value) loadAll();
}

onMounted(() => {
  window.addEventListener("petspa-workspace-updated", refresh);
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
  document.removeEventListener("visibilitychange", onVisibilityChange);
  media?.removeEventListener?.("change", onMediaChange);
});

defineExpose({ goToDay, showBooking });
</script>
