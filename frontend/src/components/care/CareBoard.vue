<template>
  <div class="space-y-4">
    <!-- Thanh điều khiển chế độ xem & bộ lọc nhanh -->
    <div class="flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-app-border bg-white p-3.5 shadow-2xs">
      <div class="flex flex-wrap items-center gap-2">
        <!-- Chuyển chế độ Bảng / Danh sách -->
        <div role="group" aria-label="Chế độ hiển thị" class="inline-flex rounded-xl border border-stone-200 bg-stone-100 p-0.5">
          <button
            type="button"
            data-testid="view-board"
            class="min-h-11 rounded-lg px-3 py-1.5 text-xs font-bold transition-colors"
            :class="viewMode === 'board' ? 'bg-white text-slate-900 shadow-2xs' : 'text-stone-600 hover:text-slate-900'"
            :aria-pressed="viewMode === 'board'"
            @click="viewMode = 'board'"
          >
            Bảng trạng thái
          </button>
          <button
            type="button"
            data-testid="view-list"
            class="min-h-11 rounded-lg px-3 py-1.5 text-xs font-bold transition-colors"
            :class="viewMode === 'list' ? 'bg-white text-slate-900 shadow-2xs' : 'text-stone-600 hover:text-slate-900'"
            :aria-pressed="viewMode === 'list'"
            @click="viewMode = 'list'"
          >
            Danh sách
          </button>
        </div>

        <!-- Lọc Của tôi / Tất cả (chỉ Admin có tùy chọn Tất cả - R5.1) -->
        <div v-if="isAdmin" role="group" aria-label="Phạm vi công việc" class="inline-flex rounded-xl border border-stone-200 bg-stone-100 p-0.5">
          <button
            type="button"
            data-testid="scope-mine"
            class="min-h-11 rounded-lg px-3 py-1.5 text-xs font-bold transition-colors"
            :class="scopeFilter === 'mine' ? 'bg-white text-slate-900 shadow-2xs' : 'text-stone-600 hover:text-slate-900'"
            :aria-pressed="scopeFilter === 'mine'"
            @click="scopeFilter = 'mine'"
          >
            Của tôi
          </button>
          <button
            type="button"
            data-testid="scope-all"
            class="min-h-11 rounded-lg px-3 py-1.5 text-xs font-bold transition-colors"
            :class="scopeFilter === 'all' ? 'bg-white text-slate-900 shadow-2xs' : 'text-stone-600 hover:text-slate-900'"
            :aria-pressed="scopeFilter === 'all'"
            @click="scopeFilter = 'all'"
          >
            Tất cả
          </button>
        </div>
      </div>

      <!-- Lọc theo ca -->
      <div class="flex items-center gap-2">
        <label for="care-shift-filter" class="text-xs font-semibold text-stone-600">Ca làm việc:</label>
        <select
          id="care-shift-filter"
          v-model="shiftFilter"
          data-testid="filter-shift"
          class="field !h-11 !py-0 text-xs"
        >
          <option value="">Tất cả các ca</option>
          <option v-for="shiftName in availableShifts" :key="shiftName" :value="shiftName">
            {{ shiftName }}
          </option>
        </select>
      </div>
    </div>

    <EmptyState
      v-if="!filteredPets.length"
      title="Không có thú cưng phù hợp"
      description="Không tìm thấy thú cưng nào trong bộ lọc ca hoặc trạng thái hiện tại."
    />

    <!-- Chế độ Bảng Kanban theo trạng thái (R5.1) -->
    <div
      v-else-if="viewMode === 'board'"
      data-testid="care-kanban-board"
      class="grid gap-4 md:grid-cols-2 xl:grid-cols-4"
    >
      <section
        v-for="col in visibleColumns"
        :key="col.state"
        :data-testid="`board-col-${col.state}`"
        class="flex flex-col rounded-2xl border border-stone-200 bg-stone-50/70 p-3"
      >
        <header class="mb-3 flex items-center justify-between gap-2 border-b border-stone-200 pb-2">
          <div class="flex items-center gap-2">
            <span class="h-2.5 w-2.5 rounded-full" :class="col.dotClass" aria-hidden="true" />
            <h2 class="font-heading text-sm font-extrabold text-slate-800">
              {{ col.title }}
            </h2>
          </div>
          <span class="rounded-full bg-white px-2 py-0.5 text-xs font-bold text-slate-700 border border-stone-200">
            {{ petsByState(col.state).length }}
          </span>
        </header>

        <div class="space-y-3">
          <CarePetCard
            v-for="pet in petsByState(col.state)"
            :key="pet.maChiTietDon"
            :pet="pet"
            :selected="selectedPetId === pet.maChiTietDon"
            :disabled="locked"
            :now-ms="nowMs"
            @select="$emit('select', $event)"
          />
          <p
            v-if="!petsByState(col.state).length"
            class="rounded-xl border border-dashed border-stone-200 py-6 text-center text-xs text-stone-400"
          >
            Trống
          </p>
        </div>
      </section>
    </div>

    <!-- Chế độ Danh sách -->
    <div v-else data-testid="care-list-view" class="grid gap-4 md:grid-cols-2">
      <CarePetCard
        v-for="pet in filteredPets"
        :key="pet.maChiTietDon"
        :pet="pet"
        :selected="selectedPetId === pet.maChiTietDon"
        :disabled="locked"
        :now-ms="nowMs"
        @select="$emit('select', $event)"
      />
    </div>
  </div>
</template>

<script setup>
import { computed, onBeforeUnmount, onMounted, ref } from "vue";
import CarePetCard from "@/components/care/CarePetCard.vue";
import EmptyState from "@/components/shared/EmptyState.vue";

const props = defineProps({
  pets: { type: Array, default: () => [] },
  selectedPetId: { type: Number, default: null },
  locked: { type: Boolean, default: false },
  isAdmin: { type: Boolean, default: false },
  currentUserId: { type: Number, default: null },
});

defineEmits(["select"]);

const viewMode = ref("board");
const scopeFilter = ref(props.isAdmin ? "all" : "mine");
const shiftFilter = ref("");
const nowMs = ref(Date.now());
let timer = null;

onMounted(() => {
  timer = setInterval(() => {
    nowMs.value = Date.now();
  }, 30000);
});

onBeforeUnmount(() => {
  if (timer) clearInterval(timer);
});

const BOARD_COLUMNS = [
  { state: "NOT_ARRIVED", title: "Chờ tiếp nhận", dotClass: "bg-slate-400", optional: true },
  { state: "WAITING", title: "Chờ làm", dotClass: "bg-amber-500", optional: false },
  { state: "IN_PROGRESS", title: "Đang làm", dotClass: "bg-blue-500", optional: false },
  { state: "PAUSED", title: "Tạm dừng", dotClass: "bg-orange-500", optional: false },
  { state: "READY", title: "Sẵn sàng bàn giao", dotClass: "bg-emerald-500", optional: false },
];

const availableShifts = computed(() => {
  const names = new Set();
  for (const p of props.pets) {
    if (p.tenCa) names.add(p.tenCa);
  }
  return Array.from(names);
});

const filteredPets = computed(() => {
  return props.pets.filter((pet) => {
    if (shiftFilter.value && pet.tenCa !== shiftFilter.value) return false;
    if (props.isAdmin && scopeFilter.value === "mine") {
      return (
        pet.maNhanVienPhuTrach != null &&
        props.currentUserId != null &&
        pet.maNhanVienPhuTrach === props.currentUserId
      );
    }
    return true;
  });
});

const visibleColumns = computed(() =>
  BOARD_COLUMNS.filter(
    (col) => !col.optional || filteredPets.value.some((p) => p.trangThai === col.state),
  ),
);

function petsByState(state) {
  return filteredPets.value.filter((p) => p.trangThai === state);
}
</script>
