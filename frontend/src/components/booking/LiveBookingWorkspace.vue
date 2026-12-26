<template>
  <div class="space-y-5" :aria-busy="loading">
    <h2>Lịch hẹn Spa</h2>
    <div v-if="hasExplicitGrant(auth.user, 'BOOKING_APPROVE')" class="flex flex-wrap gap-2" role="tablist" aria-label="Chế độ xem quầy">
      <button
        type="button"
        role="tab"
        class="btn"
        :class="{ 'btn-primary': viewMode === 'bookings' }"
        :aria-selected="viewMode === 'bookings'"
        data-testid="tab-bookings"
        :disabled="detailBusy"
        @click="switchTab('bookings')"
      >
        Lịch hẹn Spa
      </button>
      <button
        type="button"
        role="tab"
        class="btn"
        :class="{ 'btn-primary': viewMode === 'stays' }"
        :aria-selected="viewMode === 'stays'"
        data-testid="tab-hotel-stays"
        :disabled="detailBusy"
        @click="switchTab('stays')"
      >
        Lưu trú
      </button>
    </div>
    <div v-if="error" role="alert" class="panel text-red-800">{{ error }}</div>
    <p v-if="message" role="status">{{ message }}</p>
    <template v-if="viewMode === 'bookings'">
      <div class="flex flex-wrap items-end gap-3">
        <label class="label">Trạng thái<select data-testid="status" :value="store.bookingsQuery.trangThai ?? ''" class="field" :disabled="loading || detailBusy" @change="load({ trangThai: $event.target.value || undefined })"><option value="">Tất cả</option><option v-for="state in states" :key="state" :value="state">{{ formatEnumLabel("BookingState", state) }}</option></select></label>
        <label class="label">Từ ngày<input v-model="from" class="field" type="date" :disabled="detailBusy" /></label>
        <label class="label">Đến ngày<input v-model="to" class="field" type="date" :disabled="detailBusy" /></label>
        <button class="btn" :disabled="loading || detailBusy" @click="load({ tuNgay: from || undefined, denNgay: to || undefined })">Lọc ngày</button>
        <label class="label">Tìm trong trang<input v-model="search" data-testid="booking-search" class="field" type="search" placeholder="Mã đơn, tên, SĐT, thú cưng" /></label>
        <button class="btn" :disabled="loading || detailBusy" @click="load()">Tải lại</button>
        <button class="btn" :aria-pressed="calendar" @click="calendar = !calendar">{{ calendar ? 'Xem danh sách' : 'Xem theo ngày' }}</button>
        <button v-if="auth.can('BOOKING_CREATE')" class="btn-primary" data-testid="create-counter-booking" :disabled="detailBusy" @click="openCounterCreate">Tạo đơn tại quầy</button>
      </div>
      <div class="flex flex-wrap gap-2" role="group" aria-label="Lọc nhanh">
        <button class="btn" data-testid="preset-today" :disabled="loading || detailBusy" @click="preset(0)">Hôm nay</button>
        <button class="btn" data-testid="preset-tomorrow" :disabled="loading || detailBusy" @click="preset(1)">Ngày mai</button>
        <button class="btn" data-testid="preset-pending" :disabled="loading || detailBusy" @click="presetPending">Chờ xác nhận</button>
      </div>
      <CustomerLookupPanel @select="applyCustomer" />
      <p role="status">{{ store.bookingsPage.tongSo }} lịch hẹn · Trang {{ store.bookingsPage.trang }} · Đang hiển thị {{ store.bookings.length }} lịch trên trang này.</p>
      <p v-if="calendar" class="muted">Các ngày dưới đây chỉ gồm dữ liệu của trang đã tải.</p>
      <p v-if="loading" role="status">Đang tải lịch hẹn…</p>
      <p v-else-if="!store.bookings.length" role="status">Không có lịch hẹn trong bộ lọc này.</p>
      <div class="grid gap-4 md:grid-cols-2">
        <article v-for="booking in displayed" :key="booking.maDon" class="panel space-y-3">
          <h3>{{ booking.trackingCode }}</h3><p>{{ dateLabel(booking.date) }}<template v-if="booking.thoiGianBatDau"> · {{ localHourMinute(new Date(booking.thoiGianBatDau)) }}</template> · {{ formatEnumLabel("BookingState", booking.trangThai) }}</p>
          <p class="break-words">{{ booking.khachHang?.tenKhachHang ?? booking.khachHang?.hoTen ?? 'Thông tin khách chưa khả dụng' }}<template v-if="booking.khachHang?.soDienThoai"> · {{ booking.khachHang.soDienThoai }}</template></p>
          <CustomerRiskBadge :warning="booking.canhBao" :show-reason="false" />
          <p class="break-words">{{ booking.thuCung.length }} thú cưng<template v-if="serviceNames(booking)"> · {{ serviceNames(booking) }}</template></p>
          <button class="btn-primary" :data-testid="`open-${booking.maDon}`" :disabled="detailBusy" @click="openDetail(booking)">Chi tiết</button>
        </article>
      </div>
      <div class="flex gap-3">
        <button class="btn" :disabled="loading || detailBusy || store.bookingsPage.trang <= 1" @click="load({ trang: store.bookingsPage.trang - 1 })">Trang trước</button>
        <button class="btn" data-testid="next-page" :disabled="loading || detailBusy || store.bookingsPage.trang * store.bookingsPage.kichThuocTrang >= store.bookingsPage.tongSo" @click="load({ trang: store.bookingsPage.trang + 1 })">Trang sau</button>
      </div>
    </template>
    <HotelStayList
      v-else
      ref="hotelStayListRef"
      :initial-group="stayGroup"
      @open-booking="openStayFromList"
    />
    <Dialog :visible="!!selected" modal header="Chi tiết đơn" :closable="!detailBusy" :close-on-escape="!detailBusy" :style="{ width: '60rem', maxWidth: '96vw' }" @update:visible="close">
      <LiveSpaBookingDetail v-if="selected" :key="selected.maDon" :booking="selected" :focus-pet-id="focusedPetId" @changed="changed" @busy="detailBusy = $event" />
    </Dialog>
    <Dialog :visible="createOpen" modal header="Tạo đơn tại quầy" :style="{ width: '72rem', maxWidth: '96vw' }" :pt="{ title: { class: '!font-heading !text-[27px] !font-extrabold !text-slate-900' } }" @update:visible="closeCounterCreate">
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
import { computed, onMounted, onBeforeUnmount, ref, watch } from "vue";
import { useRoute, useRouter } from "vue-router";
import Dialog from "primevue/dialog";
import { useWorkspaceStore } from "@/stores/workspace";
import { useAuthStore } from "@/stores/auth";
import { bookingService } from "@/services/api/bookingService";
import LiveSpaBookingDetail from "./LiveSpaBookingDetail.vue";
import HotelStayList from "./HotelStayList.vue";
import LiveSpaBookingForm from "./LiveSpaBookingForm.vue";
import CustomerLookupPanel from "./CustomerLookupPanel.vue";
import CustomerRiskBadge from "./CustomerRiskBadge.vue";
import { formatEnumLabel } from "@/utils/formatters";
import { hasExplicitGrant } from "@/utils/permissions";
import { addDays, dateLabel, localDate, localHourMinute } from "@/utils/dates";
const store = useWorkspaceStore(), auth = useAuthStore(), route = useRoute(), router = useRouter();
const states = ["PENDING", "CONFIRMED", "IN_PROGRESS", "COMPLETED", "CANCELLED"];
const STAY_GROUPS = ["DANG_O", "NHAN_HOM_NAY", "TRA_HOM_NAY", "QUA_HAN"];
const loading = ref(false), error = ref(""), selected = ref(null), detailBusy = ref(false), from = ref(""), to = ref(""), calendar = ref(false), createOpen = ref(false);
const focusedPetId = ref(null);
const hotelStayListRef = ref(null);
const initialPhone = ref("");
const initialCustomerId = ref(undefined);
const message = ref("");
const stayGroup = computed(() =>
  STAY_GROUPS.includes(route.query.group) ? route.query.group : "DANG_O",
);
const viewMode = computed(() =>
  route.query.tab === "stays" && hasExplicitGrant(auth.user, "BOOKING_APPROVE") ? "stays" : "bookings",
);
let sequence = 0, lookupSequence = 0, detailSequence = 0;
watch(() => store.scopeEpoch, () => { sequence++; lookupSequence++; detailSequence++; selected.value = null; focusedPetId.value = null; createOpen.value = false; initialPhone.value = ""; initialCustomerId.value = undefined; detailBusy.value = false; loading.value = false; message.value = ""; }, { flush: "sync" });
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
  message.value = `Đã tạo đơn ${created.trackingCode}.`;
  selected.value = { ...created };
  await load({ trangThai: created.trangThai ?? "PENDING" });
}
const search = ref("");
const startKey = booking => booking.thoiGianBatDau ?? booking.date ?? "";
const serviceNames = booking => [...new Set(booking.thuCung.flatMap(pet => (pet.dichVu ?? []).map(service => service.tenDichVu)).filter(Boolean))].join(", ");
// shortcut: search only filters the loaded page; the backend has no text query param.
const displayed = computed(() => {
  const term = search.value.trim().toLocaleLowerCase("vi");
  const rows = term ? store.bookings.filter(booking => [booking.trackingCode, booking.khachHang?.tenKhachHang, booking.khachHang?.hoTen, booking.khachHang?.soDienThoai, ...booking.thuCung.map(pet => pet.tenThuCung)]
    .some(value => value?.toLocaleLowerCase("vi").includes(term))) : store.bookings;
  return [...rows].sort((a, b) => new Date(startKey(a)) - new Date(startKey(b)) || a.maDon - b.maDon);
});
function preset(offset) {
  const day = addDays(localDate(), offset);
  from.value = day; to.value = day;
  return load({ tuNgay: day, denNgay: day });
}
function presetPending() {
  from.value = ""; to.value = "";
  return load({ trangThai: "PENDING", tuNgay: undefined, denNgay: undefined });
}
async function load(query = {}) {
  const current = ++sequence; loading.value = true;
  try {
    const response = await store.loadBookings(query); if (current !== sequence) return null;
    if (response?.success === false) throw response;
    if (selected.value && !detailBusy.value) { const updated = store.bookings.find(booking => booking.maDon === selected.value.maDon); if (updated) selected.value = { ...updated }; }
    error.value = "";
    return true;
  } catch (e) {
    if (current === sequence) error.value = e.message || "Không tải được lịch hẹn.";
    return current === sequence ? false : null;
  } finally { if (current === sequence) loading.value = false; }
}
async function changed(change = {}) {
  if (change.booking) {
    selected.value = {
      ...selected.value,
      ...change.booking,
      canhBao: change.booking.canhBao ?? selected.value?.canhBao,
      mocCuoiCa: change.booking.mocCuoiCa ?? selected.value?.mocCuoiCa,
    };
  }
  if (change.invoice && selected.value) selected.value = { ...selected.value, hoaDon: change.invoice };
  if (change.pet && selected.value) selected.value = { ...selected.value, trangThai: change.reloadOnly ? selected.value.trangThai : change.trangThai,
    thuCung: selected.value.thuCung.map(pet => pet.maChiTietDon === change.pet.maChiTietDon ? change.pet : pet) };
  const loaded = await load(change.trangThai ? { trangThai: change.trangThai } : {});
  if (loaded === null) return;
  if (change.reloadOnly && selected.value && !store.bookings.some(booking => booking.maDon === selected.value.maDon)) {
    selected.value = null;
    message.value = "Đã bàn giao. Đơn không nằm trong trang hiện tại; đổi bộ lọc hoặc trang để xem trạng thái từ server.";
    return;
  }
  if (!change.reloadOnly && selected.value) {
    const refreshed = loaded ? store.bookings.find(booking => booking.maDon === selected.value.maDon) : null;
    await openDetail(refreshed ? { ...selected.value, ...refreshed } : selected.value, focusedPetId.value);
  }
  if (viewMode.value === "stays") {
    await hotelStayListRef.value?.refresh({ checkPetId: change.pet?.maChiTietDon ?? focusedPetId.value });
  }
}
async function openNotification(code) {
  if (!code || detailBusy.value) return;
  const current = ++lookupSequence; selected.value = null; loading.value = true;
  try {
    for (let trang = 1; ; trang++) {
      const response = await bookingService.getWorkspace({ trang, kichThuocTrang: 100, trangThai: "PENDING" });
      if (current !== lookupSequence) return;
      if (response.success === false) throw response;
      const found = response.data.bookings.find(booking => booking.trackingCode === code);
      if (found) { selected.value = { ...found }; error.value = ""; return; }
      if (trang * 100 >= response.data.tongSo || !response.data.bookings.length) break;
    }
    message.value = "Không tìm thấy lịch hẹn đang chờ từ thông báo. Đơn có thể đã đổi trạng thái; chọn bộ lọc để kiểm tra lại.";
  } catch (e) {
    if (current === lookupSequence) { error.value = e.message || "Không tải được lịch hẹn từ thông báo."; if (["FORBIDDEN", "UNAUTHENTICATED"].includes(e.errorCode)) store.resetPrivate(); }
  } finally { if (current === lookupSequence) loading.value = false; }
}
watch(() => route.query.code, code => { if (code) openNotification(code); });
function close(visible) { if (!visible && !detailBusy.value) { selected.value = null; focusedPetId.value = null; lookupSequence++; if (route.query.code) router.replace({ query: { ...route.query, code: undefined } }); } }
function refresh() { if (!detailBusy.value) load(); }
onMounted(() => { window.addEventListener("petspa-workspace-updated", refresh); load(); if (route.query.code) openNotification(route.query.code); });
onBeforeUnmount(() => { sequence++; lookupSequence++; window.removeEventListener("petspa-workspace-updated", refresh); });
</script>