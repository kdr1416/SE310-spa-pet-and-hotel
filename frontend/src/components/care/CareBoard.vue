<template>
  <div class="min-w-0 space-y-5">
    <div class="flex flex-wrap items-center justify-between gap-2">
      <p data-testid="care-summary" class="font-semibold text-stone-700">{{ weekdayLabel(today).split(' · ')[0] }} {{ shortDate(today) }} · {{ work.length }} bé cần làm, {{ ready }} bé chờ bàn giao</p>
      <button class="btn" data-testid="care-reload" :disabled="locked || loading" @click="emit('reload')"><RefreshCw :size="16"/>Tải lại</button>
    </div>
    <div v-if="isAdmin || shifts.length>1 || shift" class="flex flex-wrap justify-between gap-3">
      <div v-if="shifts.length>1 || shift" class="filters" role="group" aria-label="Ca làm việc">
        <button v-for="name in ['',...shifts]" :key="name" :data-testid="'shift-'+(name||'all')" :aria-pressed="shift===name"
          :disabled="locked" @click="selectShift(name)">{{ name || 'Cả ngày' }}</button>
      </div>
      <div v-if="isAdmin" class="filters" role="group" aria-label="Người phụ trách">
        <button v-for="value in [true,false]" :key="String(value)" :data-testid="value?'scope-mine':'scope-all'" :disabled="locked"
          :aria-pressed="mine===value" @click="selectMine(value)">{{ value?'Của tôi':'Tất cả' }}</button>
      </div>
    </div>
    <p v-if="loading && !pets.length" role="status">Đang tải…</p>
    <template v-else-if="!loadError">
      <p v-if="shift && !work.some(matches)">Ca này chưa có bé nào.</p>
      <p v-else-if="!rows.length">Chưa có bé nào. Quầy giao bé sẽ hiện ở đây.</p>
      <p v-else-if="!groups.length && staleItems.length">Hôm nay chưa có bé nào.</p>
    </template>
    <section v-for="{key,label,items,compact} in groups" :key="key" :data-testid="'care-group-'+key">
      <h2 class="mb-3 flex flex-wrap items-baseline gap-x-3 font-heading text-lg font-extrabold">{{ label }}
        <span class="text-sm font-medium text-stone-600">{{ items.length }} bé</span>
      </h2>
      <div :class="compact?'space-y-2':'cards'">
        <template v-for="{pet,id,session} in items" :key="id">
          <div v-if="compact" class="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-app-border bg-app-surface px-4 py-2" :data-testid="'care-card-'+id">
            <div class="min-w-0">
              <strong>{{ pet.tenThuCung }}</strong>
              <span v-if="isAdmin && !mine"> · {{ pet.tenNhanVienPhuTrach || 'Chưa phân công' }}</span>
              <p v-if="key==='STAYING'">{{ session ? 'Buổi tới: '+session.tenCa+' '+shortDate(session.ngay) : 'Trả phòng '+shortDate(pet.ngayTraHotel) }}</p>
              <p v-else>{{ petSessions(pet).flatMap(s=>s.dichVu.map(d=>d.tenDichVu)).join(', ') }}</p>
              <p>{{ careTaskLabels(pet).join(', ') }}</p>
            </div>
            <button class="btn" :data-testid="'open-'+id" :aria-label="'Chi tiết '+pet.tenThuCung" :disabled="locked" @click="emit('open',pet)">Chi tiết</button>
          </div>
          <CarePetCard v-else :pet="pet" :today="today" :now-ms="nowMs" :selected="selectedId===id" :show-assignee="isAdmin && !mine"
            :is-assignee="isMine(pet)" :locked="locked" :busy="busy" :can-act="canAct && !(openForm?.inDetail && openForm.id===id)" :can-log="canLog"
            :form="openForm?.id===id?openForm.kind:null" :error="failure?.id===id?failure.message:''" :uncertain="uncertainId===id"
            @open="emit('open',pet)" @act="emit('act',pet,$event)" @form="emit('form',pet,$event)" @early="emit('early',pet)"
            @step="emit('step',pet,$event)" @retry="emit('retry',pet)" @form-dirty="emit('form-dirty',$event)" />
        </template>
      </div>
    </section>
    <details v-if="staleItems.length" :open="staleOpen" data-testid="care-group-STALE"
      class="border-t border-app-border pt-4" @toggle="staleExpanded = $event.target.open">
      <summary class="flex min-h-11 cursor-pointer list-none items-center justify-between gap-2 rounded-xl border border-amber-200 bg-pastel-amber px-4 py-2 font-heading text-base font-extrabold text-amber-950 transition-colors hover:bg-amber-100/70">
        <span class="flex items-center gap-2">
          <History :size="18" class="shrink-0 text-amber-800" aria-hidden="true" />
          <span>Việc cũ chưa xong ({{ staleItems.length }})</span>
        </span>
        <ChevronDown :size="18" class="shrink-0 text-amber-800 transition-transform duration-200" :class="{ 'rotate-180': staleOpen }" aria-hidden="true" />
      </summary>
      <div class="cards mt-3">
        <CarePetCard v-for="{pet,id} in staleItems" :key="id" :pet="pet" :today="today" :now-ms="nowMs"
          :selected="selectedId===id" :show-assignee="isAdmin && !mine" :is-assignee="isMine(pet)" :locked="locked"
          :busy="busy" :can-act="canAct && !(openForm?.inDetail && openForm.id===id)" :can-log="canLog"
          :form="openForm?.id===id?openForm.kind:null" :error="failure?.id===id?failure.message:''"
          :uncertain="uncertainId===id" @open="emit('open',pet)" @act="emit('act',pet,$event)"
          @form="emit('form',pet,$event)" @early="emit('early',pet)" @step="emit('step',pet,$event)"
          @retry="emit('retry',pet)" @form-dirty="emit('form-dirty',$event)" />
      </div>
    </details>
  </div>
</template>

<script setup>
import { computed, ref } from "vue";
import { ChevronDown, History, RefreshCw } from "lucide-vue-next";
import { CARE_GROUPS, careGroup, compareSessions, isStaleOverdue, nextSession, lateSince, careTaskLabels, petSessions } from "@/utils/careTasks";
import { shortDate, weekdayLabel, localDate } from "@/utils/dates";
import CarePetCard from "./CarePetCard.vue";

const props = defineProps({
  pets:Array, today:{type:String,default:()=>localDate()}, nowMs:Number, loading:Boolean, loadError:String,
  locked:Boolean, busy:Boolean, isAdmin:Boolean, currentUserId:Number, canAct:Boolean, canLog:Boolean,
  openForm:Object, failure:Object, uncertainId:Number, selectedId:Number, confirmFilter:Function,
});
const emit = defineEmits(["open","act","form","step","early","retry","reload","filter","form-dirty"]);
const mine = ref(false), shift = ref(""), staleExpanded = ref(false);
function selectShift(name) {
  if (shift.value === name) return;
  const apply = () => {
    shift.value = name;
  };
  if (props.confirmFilter) {
    props.confirmFilter(apply);
  } else {
    apply();
    emit("filter");
  }
}
function selectMine(value) {
  if (mine.value === value) return;
  const apply = () => {
    mine.value = value;
    shift.value = "";
  };
  if (props.confirmFilter) {
    props.confirmFilter(apply);
  } else {
    apply();
    emit("filter");
  }
}
const isMine = pet => props.currentUserId != null && pet.maNhanVienPhuTrach === props.currentUserId;
const rows = computed(() => props.pets.filter(p => !mine.value || isMine(p)).map(pet => ({
  pet,
  id: pet.maChiTietDon,
  group: careGroup(pet, props.today),
  session: nextSession(pet),
  late: lateSince(pet, props.today),
  stale: isStaleOverdue(pet, props.today),
})));
const work = computed(() => rows.value.filter(r => !r.stale && !["READY", "STAYING"].includes(r.group)));
const ready = computed(() => rows.value.filter(r => r.group === "READY").length);
const staleItems = computed(() => rows.value.filter(r => r.stale).sort((a, b) => compareSessions(a.session, b.session)));
const staleOpen = computed(() =>
  staleExpanded.value ||
  staleItems.value.some(r => r.id === props.uncertainId || (props.openForm?.id === r.id && !props.openForm.inDetail)),
);
const shifts = computed(() => [...new Set(work.value.map(r => r.session?.tenCa).filter(Boolean))]
  .sort((a, b) => compareSessions({ tenCa: a }, { tenCa: b })));
const matches = r => !shift.value || !r.session?.tenCa || r.session.tenCa === shift.value;
const groups = computed(() => CARE_GROUPS.map(([key, label]) => {
  const compact = key === "READY" || key === "STAYING";
  const items = rows.value.filter(r => !r.stale && r.group === key && (compact || matches(r)));
  items.sort((a, b) => Number(!!b.late) - Number(!!a.late) || compareSessions(a.session, b.session));
  return { key, label, compact, items };
}).filter(g => g.items.length));
</script>

<style scoped>
.cards { display:grid; grid-template-columns:repeat(auto-fill,minmax(min(100%,19rem),1fr)); gap:1rem; }
.filters { @apply flex flex-wrap rounded-xl border border-app-border bg-app-surface p-1; }
.filters button { @apply min-h-11 rounded-lg px-3 text-sm font-bold text-stone-700; }
.filters button[aria-pressed=true] { @apply bg-primary-50 text-primary-700; }
</style>
