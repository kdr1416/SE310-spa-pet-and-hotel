<template>
  <div class="bk">
    <div class="stack" :aria-busy="loading">
      <div class="row">
        <label class="row b">Từ ngày <input type="date" class="field" style="width: auto; margin: 0" data-testid="calendar-start" :value="start" @change="chooseStart" /></label>
        <button type="button" class="btn" data-testid="calendar-prev" @click="load(addDays(start, -DAYS))">{{ DAYS }} ngày trước</button>
        <button type="button" class="btn" data-testid="calendar-next" @click="load(addDays(start, DAYS))">{{ DAYS }} ngày sau</button>
        <button type="button" class="btn" data-testid="calendar-reload" :disabled="loading" @click="load()">Tải lại</button>
      </div>
      <div v-if="error" class="err" role="alert"><b>{{ errorCode === "FORBIDDEN" ? "Không có quyền truy cập (403)" : "Chưa tải được lịch phòng" }}</b><br />{{ error }}</div>
      <p v-else-if="loading" class="panel mut" role="status">Đang tải lịch phòng…</p>
      <p v-else-if="!cells.length" class="panel mut" role="status">Chưa có loại phòng nào để hiển thị.</p>
      <section v-else class="panel tw" tabindex="0" aria-label="Lịch phòng theo loại phòng">
        <table class="rg">
          <thead>
            <tr>
              <th scope="col">Loại phòng</th>
              <th v-for="day in days" :key="day" scope="col">{{ weekday(day) }}<br />{{ shortDate(day) }}<template v-if="closed.has(day)"><br /><span class="badge sl">Nghỉ</span></template></th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="room in rooms" :key="room.maLoaiPhong">
              <th scope="row">{{ room.tenPhong }}<template v-if="prices.has(room.maLoaiPhong)"><br /><span class="mut">{{ vnd.format(prices.get(room.maLoaiPhong)) }} đ/đêm</span></template></th>
              <td v-for="day in days" :key="day">
                <template v-for="cell in [cellAt(room.maLoaiPhong, day)]" :key="day">
                  <button
                    v-if="cell"
                    type="button"
                    class="rc"
                    :class="{ max: cell.suatConLai < 1, low: cell.suatConLai === 1 }"
                    :data-testid="`room-cell-${room.maLoaiPhong}-${day}`"
                    :aria-pressed="selected === cell"
                    :aria-label="`${cell.tenPhong}, đêm ${shortDate(day)}, đã giữ ${held(cell)} trên ${cell.tongSuat}`"
                    @click="select(cell)"
                  ><b class="num">{{ held(cell) }}/{{ cell.tongSuat }}</b><br />{{ cell.suatConLai < 1 ? "Đầy" : `Còn ${cell.suatConLai}` }}</button>
                </template>
              </td>
            </tr>
          </tbody>
        </table>
      </section>
      <p class="mut">Đã giữ / tổng, đếm theo loại phòng, không có số phòng vật lý.</p>
      <section v-if="selected" class="panel" data-testid="room-cell-detail">
        <h2 ref="detailHeading" tabindex="-1">{{ selected.tenPhong }}, đêm {{ shortDate(selected.ngay) }}</h2>
        <div class="list" style="margin-top: 12px">
          <div v-for="pet in selected.dangGiu" :key="pet.maChiTietDon" class="item"><span class="grow"><span class="b">{{ pet.tenThuCung }}</span> · đơn #{{ pet.maDon }}</span></div>
          <p v-if="!selected.dangGiu.length" class="mut">Chưa có bé nào giữ phòng đêm này.</p>
        </div>
      </section>
    </div>
  </div>
</template>

<script setup>
import { computed, nextTick, onMounted, ref, shallowRef, watch } from "vue";
import "@/assets/booking.css";
import { bookingService } from "@/services/api/bookingService";
import { catalogService } from "@/services/api/catalogService";
import { useWorkspaceStore } from "@/stores/workspace";
import { addDays, dateNumber, localDate, shortDate, shortDay } from "@/utils/dates";

const vnd = new Intl.NumberFormat("vi-VN");
const DAYS = 14;
const KNOWN_DAYS = 90; // stay-availability answers from today to +90 days
const store = useWorkspaceStore();
const today = localDate();
const start = ref(today);
const cells = shallowRef([]);
const selected = shallowRef(null);
const prices = shallowRef(new Map());
const closed = shallowRef(new Set());
const detailHeading = ref(null);
const loading = ref(false);
const error = ref("");
const errorCode = ref("");
let sequence = 0;

const byKey = computed(() => new Map(cells.value.map((cell) => [`${cell.maLoaiPhong}|${cell.ngay}`, cell])));
const rooms = computed(() => [...new Map(cells.value.map((cell) => [cell.maLoaiPhong, cell])).values()]);
const days = computed(() => [...new Set(cells.value.map((cell) => cell.ngay))].sort());
const cellAt = (room, day) => byKey.value.get(`${room}|${day}`);
const held = (cell) => cell.tongSuat - cell.suatConLai;
const weekday = (day) => shortDay(day).split(" ")[0];

function reset() {
  sequence++;
  cells.value = [];
  selected.value = null;
  error.value = "";
  errorCode.value = "";
  loading.value = false;
}
// Pet names must not outlive the signed-in scope that was allowed to read them.
watch(() => store.scopeEpoch, reset, { flush: "sync" });

async function load(from = start.value) {
  reset();
  const current = sequence;
  start.value = from;
  loading.value = true;
  loadClosedDays(from, current);
  try {
    const res = await bookingService.getRoomCalendar({ tuNgay: from, denNgay: addDays(from, DAYS - 1) });
    if (current !== sequence) return;
    if (res?.success === false) throw res;
    cells.value = res?.data ?? [];
  } catch (e) {
    if (current !== sequence) return;
    errorCode.value = e?.errorCode || (e?.status === 403 ? "FORBIDDEN" : "");
    error.value = e?.message || "Không thể tải lịch phòng.";
  } finally {
    if (current === sequence) loading.value = false;
  }
}

function chooseStart(event) {
  if (Number.isFinite(dateNumber(event.target.value))) load(event.target.value);
  else event.target.value = start.value;
}

// Prices and closed days only annotate the table, so a failure leaves them out.
async function loadPrices() {
  try {
    const res = await catalogService.catalog();
    prices.value = new Map((res?.data?.rooms ?? []).map((room) => [room.maLoaiPhong, room.giaTheoNgay]));
  } catch { /* the calendar works without prices */ }
}
async function loadClosedDays(from, current) {
  closed.value = new Set();
  const last = addDays(today, KNOWN_DAYS);
  const tuNgay = from < today ? today : from;
  const denNgay = addDays(from, DAYS - 1) > last ? last : addDays(from, DAYS - 1);
  if (tuNgay > denNgay) return;
  try {
    const res = await catalogService.getStayAvailability({ tuNgay, denNgay });
    if (current === sequence) closed.value = new Set((res?.data ?? []).filter((day) => day.ngayNghi).map((day) => day.ngay));
  } catch { /* the calendar works without the closed-day badge */ }
}

async function select(cell) {
  selected.value = selected.value === cell ? null : cell;
  await nextTick();
  detailHeading.value?.focus();
}

onMounted(() => {
  load();
  loadPrices();
});
</script>
