<template>
  <div class="space-y-5" :aria-busy="loading">
    <div class="flex flex-wrap items-end justify-between gap-3">
      <div>
        <h2 class="font-heading text-xl font-black text-slate-900">Danh sách lưu trú</h2>
        <p class="muted text-sm">Phân nhóm phòng lưu trú theo tiến độ nhận/trả trong ngày {{ currentDay }}.</p>
      </div>
      <div class="flex flex-wrap items-center gap-2">
        <button
          type="button"
          class="btn !py-1.5 text-xs"
          :data-testid="activeGroup ? `filter-${activeGroup}` : 'filter-ALL'"
          :disabled="loading"
          @click="activeGroup = ''"
        >
          Tất cả ({{ totalStays }})
        </button>
        <button
          v-for="group in groups"
          :key="group.key"
          type="button"
          class="btn !py-1.5 text-xs"
          :class="{ 'btn-primary': activeGroup === group.key }"
          :data-testid="`filter-${group.key}`"
          :disabled="loading"
          @click="activeGroup = group.key"
        >
          {{ group.label }} ({{ groupedStays[group.key].length }})
        </button>
        <button type="button" class="btn !py-1.5 text-xs" :disabled="loading" @click="load()">
          Tải lại
        </button>
      </div>
    </div>

    <div v-if="error" role="alert" class="panel border-rose-200 bg-rose-50 text-sm text-rose-800">
      <p class="font-semibold">{{ errorCode === "FORBIDDEN" ? "Không có quyền truy cập (403)" : "Lỗi tải lưu trú" }}</p>
      <p>{{ error }}</p>
    </div>

    <div class="flex flex-wrap items-center justify-between gap-2 text-xs text-stone-600">
      <p role="status" class="font-medium">
        Tổng <strong>{{ pagination.tongSo }}</strong> đơn · Trang {{ pagination.trang }}
      </p>
      <div class="flex items-center gap-2">
        <button
          type="button"
          class="btn !py-1 !px-2.5 text-xs"
          data-testid="stay-prev-page"
          :disabled="loading || pagination.trang <= 1"
          @click="load({ trang: pagination.trang - 1 })"
        >
          Trang trước
        </button>
        <button
          type="button"
          class="btn !py-1 !px-2.5 text-xs"
          data-testid="stay-next-page"
          :disabled="loading || pagination.trang * pagination.kichThuocTrang >= pagination.tongSo"
          @click="load({ trang: pagination.trang + 1 })"
        >
          Trang sau
        </button>
      </div>
    </div>

    <p v-if="loading && !stayItems.length" role="status" class="panel text-sm text-stone-600">
      Đang tải danh sách lưu trú…
    </p>

    <p v-else-if="!stayItems.length && !error" role="status" class="panel text-sm text-stone-600">
      Không có lượt lưu trú nào trong trang hiện tại.
    </p>

    <div v-else class="grid gap-4 md:grid-cols-2">
      <section
        v-for="group in visibleGroups"
        :key="group.key"
        :data-testid="`stay-group-${group.key}`"
        class="panel space-y-3"
      >
        <div class="flex items-center justify-between border-b border-stone-200 pb-2">
          <h3 class="text-sm font-bold text-slate-900">{{ group.label }}</h3>
          <span class="rounded-full bg-stone-100 px-2.5 py-0.5 text-xs font-semibold text-stone-700">
            {{ groupedStays[group.key].length }}
          </span>
        </div>

        <p v-if="!groupedStays[group.key].length" class="muted text-xs">
          Không có thú cưng trong nhóm này.
        </p>

        <ul v-else class="space-y-2">
          <li
            v-for="item in groupedStays[group.key]"
            :key="`${group.key}-${item.petId}`"
            class="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-stone-200 bg-stone-50/70 px-3 py-2 text-sm"
          >
            <div class="space-y-0.5">
              <p class="font-semibold text-slate-900">
                {{ item.petName }}
                <span class="text-xs font-normal text-stone-500">· {{ item.trackingCode || `#${item.bookingId}` }}</span>
              </p>
              <p class="text-xs text-stone-600">
                {{ formatEnumLabel("PetCareState", item.petState) }}
                <span v-if="item.startDate || item.endDate"> · {{ item.startDate }} → {{ item.endDate }}</span>
              </p>
            </div>
            <button
              type="button"
              class="btn !py-1 !px-2.5 text-xs"
              :data-testid="`open-stay-${item.petId}`"
              @click="emit('open-booking', { bookingId: item.bookingId, petId: item.petId })"
            >
              Mở chi tiết
            </button>
          </li>
        </ul>
      </section>
    </div>
  </div>
</template>

<script setup>
import { computed, onMounted, ref } from "vue";
import { bookingService } from "@/services/api/bookingService";
import { localDate } from "@/utils/dates";
import { formatEnumLabel } from "@/utils/formatters";

const props = defineProps({
  today: { type: String, default: "" },
  pageSize: { type: Number, default: 20 },
});
const emit = defineEmits(["open-booking"]);

const groups = [
  { key: "NHAN_HOM_NAY", label: "Nhận hôm nay" },
  { key: "DANG_O", label: "Đang ở" },
  { key: "TRA_HOM_NAY", label: "Trả hôm nay" },
  { key: "QUA_HAN", label: "Quá hạn" },
];

const activeGroup = ref("");
const loading = ref(false);
const error = ref("");
const errorCode = ref("");
const bookings = ref([]);
const pagination = ref({ trang: 1, kichThuocTrang: props.pageSize, tongSo: 0 });

const currentDay = computed(() => props.today || localDate(new Date()));

function normalizeDay(value) {
  if (!value) return "";
  if (/^\d{4}-\d{2}-\d{2}$/.test(value)) return value;
  const parsed = new Date(value);
  return Number.isNaN(parsed.getTime()) ? "" : localDate(parsed);
}

function classifyStay(booking, pet, day) {
  const startDate = normalizeDay(booking.date ?? booking.batDauDuKien);
  const endDate = normalizeDay(booking.endDate ?? booking.ketThucDuKien);
  if (pet.trangThai === "NOT_ARRIVED" && startDate === day) return "NHAN_HOM_NAY";
  if (endDate && endDate < day && !["DONE", "CANCELLED"].includes(pet.trangThai)) return "QUA_HAN";
  if (endDate === day && !["DONE", "CANCELLED"].includes(pet.trangThai)) return "TRA_HOM_NAY";
  return "DANG_O";
}

const stayItems = computed(() => {
  const day = currentDay.value;
  const items = [];
  for (const booking of bookings.value ?? []) {
    const bookingId = booking.maDon ?? booking.id;
    const pets = (booking.thuCung ?? booking.chiTietDonList ?? []).filter(
      (pet) => pet.maLoaiPhong != null || pet.tenLoaiPhong != null,
    );
    for (const pet of pets) {
      const petId = pet.maChiTietDon ?? pet.id;
      items.push({
        bookingId,
        petId,
        trackingCode: booking.trackingCode ?? "",
        petName: pet.tenThuCung ?? pet.thuCung?.tenThuCung ?? `Bé #${petId}`,
        petState: pet.trangThai ?? pet.trangThaiChamSoc ?? "NOT_ARRIVED",
        startDate: normalizeDay(booking.date ?? booking.batDauDuKien),
        endDate: normalizeDay(booking.endDate ?? booking.ketThucDuKien),
        group: classifyStay(booking, pet, day),
      });
    }
  }
  return items;
});

const groupedStays = computed(() => {
  const map = { NHAN_HOM_NAY: [], DANG_O: [], TRA_HOM_NAY: [], QUA_HAN: [] };
  for (const item of stayItems.value) map[item.group].push(item);
  return map;
});

const totalStays = computed(() => stayItems.value.length);
const visibleGroups = computed(() =>
  activeGroup.value ? groups.filter((g) => g.key === activeGroup.value) : groups,
);

async function load(query = {}) {
  loading.value = true;
  error.value = "";
  errorCode.value = "";
  try {
    const trang = query.trang ?? pagination.value.trang;
    const kichThuocTrang = query.kichThuocTrang ?? pagination.value.kichThuocTrang;
    const res = await bookingService.getWorkspace({ trang, kichThuocTrang });
    if (res?.success === false) throw res;
    const data = res?.data ?? {};
    bookings.value = Array.isArray(data.bookings) ? data.bookings : [];
    pagination.value = {
      trang: data.trang ?? trang,
      kichThuocTrang: data.kichThuocTrang ?? kichThuocTrang,
      tongSo: data.tongSo ?? bookings.value.length,
    };
  } catch (e) {
    errorCode.value = e?.errorCode || (e?.status === 403 ? "FORBIDDEN" : "");
    error.value = e?.message || "Không thể tải danh sách lưu trú.";
  } finally {
    loading.value = false;
  }
}

onMounted(() => load());
</script>
