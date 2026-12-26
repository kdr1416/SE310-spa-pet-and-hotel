<template>
  <div class="care min-w-0 space-y-4 text-stone-900" :aria-busy="busy || loading">
    <p v-if="message" role="status" class="font-semibold text-emerald-800">{{ message }}</p>
    <p v-if="notice || loadError" role="alert" class="text-rose-800">{{ notice }} {{ loadError }}</p>
    <div class="grid items-start gap-5" :class="{'with-detail':wide && selected}">
      <CareBoard :key="store.scopeEpoch" :pets="store.careTasks" :today="today" :now-ms="nowMs" :loading="loading"
        :load-error="loadError" :locked="locked" :busy="busy" :is-admin="auth.isAdmin" :current-user-id="userId"
        :can-act="canAct" :can-log="canLog" :open-form="form" :selected-id="selectedId"
        :failure="failure?.place==='actions' ? failure : null" :uncertain-id="pending?.place==='actions' && !pending.inDetail ? pending.id : null"
        @act="act" @step="step" @form="setForm" @retry="retry" @open="open" @early="open($event,true)"
        @filter="clearSelection" @reload="load()" />
      <component :is="wide ? 'aside' : Dialog" v-if="selected" :key="store.scopeEpoch+'-'+selectedId"
        v-bind="wide ? {} : dialogProps" :class="wide ? 'side' : 'care-sheet'" @update:visible="!$event && close()"
        @keydown.esc="wide && close()">
        <CarePetDetail ref="detail" :pet="selected" :today="today" :locked="locked" :busy="busy"
          :form="form?.inDetail && form.id===selectedId ? form.kind : null" :can-act="canAct" :can-log="canLog" :open-early="early"
          :is-assignee="userId!=null && selected.maNhanVienPhuTrach===userId"
          :error="failure?.id===selectedId && failure.place==='actions' ? failure.message : ''"
          :log-error="failure?.id===selectedId && failure.place==='log' ? failure.message : ''"
          :uncertain="pending?.id===selectedId && pending.place==='actions' && pending.inDetail"
          :log-uncertain="pending?.id===selectedId && pending.place==='log'"
          @close="close" @update:dirty="dirty=$event" @act="act(selected,$event,true)" @log="log" @step="step(selected,$event,true)"
          @form="setForm(selected,$event,true)" @retry="retry" />
      </component>
    </div>
    <div v-if="page.tongSo>page.kichThuocTrang" class="flex flex-wrap items-center gap-2 text-sm">
      <p>Tổng {{ page.tongSo }} bé · Trang {{ page.trang }}. Số đếm chỉ tính trang này.</p>
      <button class="btn" :disabled="locked || page.trang<=1" @click="changePage(-1)">Trang trước</button>
      <button class="btn" :disabled="locked || page.trang*page.kichThuocTrang>=page.tongSo" @click="changePage(1)">Trang sau</button>
    </div>
  </div>
</template>

<script setup>
import { computed, nextTick, onBeforeUnmount, onMounted, ref, shallowRef, watch } from "vue";
import Dialog from "primevue/dialog";
import { useWorkspaceStore } from "@/stores/workspace";
import { useAuthStore } from "@/stores/auth";
import { bookingService } from "@/services/api/bookingService";
import { useSpaCommand } from "@/composables/useSpaCommand";
import { localDate } from "@/utils/dates";
import CareBoard from "./CareBoard.vue";
import CarePetDetail from "./CarePetDetail.vue";

const store = useWorkspaceStore(), auth = useAuthStore();
const userId = computed(()=>auth.currentUser?.maNhanVien ?? auth.currentUser?.id ?? null);
const canAct = computed(()=>auth.can("CARE_UPDATE")), canLog = computed(()=>auth.can("PHOTO_UPLOAD"));
const page = computed(()=>store.carePage);
const command = useSpaCommand();
const { busy, uncertain } = command;
const pending = shallowRef(null), failure = ref(null);
const locked = computed(()=>busy.value || uncertain.value || loading.value);
const nowMs = ref(Date.now()), today = computed(()=>localDate(new Date(nowMs.value)));
const media = window.matchMedia?.("(min-width: 901px)");
const wide = ref(media?.matches ?? true);
const dialogProps = computed(()=>({
  visible:true, modal:true, position:"bottom", closable:!locked.value, closeOnEscape:!locked.value,
  showHeader:false, "aria-label":"Chi tiết chăm sóc", style:{width:"100%",maxHeight:"92dvh"},
}));
const loading = ref(false), loadError = ref(""), notice = ref(""), message = ref("");
const selectedId = ref(null), detail = ref(null), early = ref(false);
const selected = computed(()=>store.careTasks.find(p=>p.maChiTietDon===selectedId.value));
const form = ref(null), dirty = ref(false);
let opener, timer, read = 0;

function setForm(pet,kind,inDetail=false) {
  if (!locked.value) form.value = kind ? {id:pet.maChiTietDon,kind,inDetail} : null;
}
function clearSelection() {
  selectedId.value = form.value = null;
  dirty.value = early.value = false;
}
function open(pet,showEarly=false) {
  if (locked.value) return;
  form.value = null;
  if (selectedId.value !== pet.maChiTietDon) dirty.value = false;
  opener = showEarly ? document.querySelector(`[data-testid="care-card-${pet.maChiTietDon}"] [data-testid="early-open"]`) : null;
  selectedId.value = pet.maChiTietDon;
  early.value = showEarly;
  if (showEarly) nextTick(()=>detail.value?.showEarly());
}
function close() {
  if (locked.value) return;
  const id = selectedId.value;
  clearSelection();
  nextTick(()=>{
    // Moving groups replaces the original card and its button.
    const target = opener?.isConnected ? opener : document.querySelector(`[data-testid="open-${id}"]`);
    target?.focus();
  });
}
function reset() {
  read++;
  command.reset();
  pending.value = failure.value = null;
  loading.value = false;
  notice.value = loadError.value = message.value = "";
  opener = null;
  clearSelection();
}
watch(()=>store.scopeEpoch,reset,{flush:"sync"});
const denied = e => e.status===403 || ["FORBIDDEN","UNAUTHENTICATED"].includes(e.errorCode);
const forbidden = "Bạn chỉ thao tác được trong ca đã duyệt và với bé được giao cho mình.";

async function load(query={}) {
  const ticket = ++read, scope = store.scopeKey;
  loading.value = true;
  loadError.value = "";
  try {
    const response = await store.loadCareTasks(query);
    if (response?.success===false) throw response;
    if (ticket!==read) return;
    if (selectedId.value!=null && !selected.value) clearSelection();
    if (form.value && !store.careTasks.some(p=>p.maChiTietDon===form.value.id && p.trangThai==="IN_PROGRESS"))
      form.value = null;
  } catch (e) {
    if (scope!==store.scopeKey || (ticket!==read && !denied(e))) return;
    if (denied(e)) {
      store.careTasks = [];
      clearSelection();
      notice.value = forbidden;
    }
    loadError.value = e.message || "Không thể tải danh sách.";
  } finally {
    if (ticket===read) loading.value = false;
  }
}
function changePage(delta) {
  clearSelection();
  load({trang:page.value.trang+delta});
}

async function send(request) {
  if (loading.value || busy.value || (uncertain.value && request!==pending.value)) return;
  const {id,place,fields,api,success} = request;
  failure.value = null;
  notice.value = message.value = "";
  try {
    const result = await command.run(fields,api);
    pending.value = null;
    if (fields.xacNhanHoanTatSom && result.data?.loaiNhatKy!=="CARE_EARLY_PROOF") {
      failure.value = {id,place,message:"Máy chủ chưa xác nhận bằng chứng đón sớm. Vui lòng tải lại."};
      return;
    }
    if (place==="log") {
      detail.value?.clearDraft();
      early.value = false;
    } else if (form.value?.id===id) form.value = null;
    message.value = success;
    await load();
  } catch (e) {
    if (e.errorCode==="COMMAND_SCOPE_CHANGED") return;
    if (uncertain.value && !denied(e)) {
      pending.value = request;
      return;
    }
    pending.value = null;
    command.reset();
    if (denied(e)) {
      if (selectedId.value===id) clearSelection();
      if (form.value?.id===id) form.value = null;
      store.careTasks = store.careTasks.filter(p=>p.maChiTietDon!==id);
      notice.value = forbidden;
      await load();
      return;
    }
    failure.value = {id,place,message:e.message || "Không thể xử lý yêu cầu."};
    if (["INVALID_TRANSITION","NOT_FOUND"].includes(e.errorCode)) {
      await load();
      if (failure.value && !store.careTasks.some(p=>p.maChiTietDon===id)) notice.value = failure.value.message;
    }
  }
}
function retry() {
  if (pending.value) send(pending.value);
}
function act(pet,payload,inDetail=false) {
  const labels = {START:"Đã bắt đầu làm",RESUME:"Đã làm tiếp",PAUSE:"Đã tạm dừng",READY:"Đã báo xong"};
  const id = pet.maChiTietDon;
  send({id,inDetail,place:"actions",fields:{maChiTietDon:id,...payload},api:bookingService.performCareAction,
    success:labels[payload.hanhDong]+" "+pet.tenThuCung});
}
function step(pet,{svc,comp,name},inDetail=false) {
  const fields = {maDichVuTrongDon:svc.maDichVuTrongDon};
  if (comp) fields.maThanhPhan = comp.maThanhPhan;
  else fields.hanhDong = "COMPLETE";
  send({id:pet.maChiTietDon,inDetail,place:"actions",fields,
    api:comp ? bookingService.completeComboComponent : bookingService.actExtraService,
    success:`Đã hoàn tất ${comp ? "bước " : ""}${name}.`});
}
function log(payload) {
  const id = selectedId.value;
  send({id,place:"log",fields:{maChiTietDon:id,...payload},api:bookingService.addCareLog,
    success:payload.xacNhanHoanTatSom ? "Đã gửi xác nhận đón sớm." : "Đã lưu nhật ký."});
}
const drafting = computed(()=>locked.value || !!form.value || dirty.value);
function resize() {
  if (!drafting.value) wide.value = media?.matches ?? true;
}
watch(drafting,resize);
function refresh() {
  if (!drafting.value) load();
}
function visibility() {
  if (!document.hidden) refresh();
}
onMounted(()=>{
  load({kichThuocTrang:100,trangThai:undefined,trang:1});
  timer = setInterval(()=>nowMs.value=Date.now(),30000);
  media?.addEventListener?.("change",resize);
  window.addEventListener("petspa-workspace-updated",refresh);
  document.addEventListener("visibilitychange",visibility);
});
onBeforeUnmount(()=>{
  reset();
  clearInterval(timer);
  media?.removeEventListener?.("change",resize);
  window.removeEventListener("petspa-workspace-updated",refresh);
  document.removeEventListener("visibilitychange",visibility);
});
</script>

<style scoped>
.care, :global(.care-sheet) { overflow-wrap:anywhere; }
.with-detail { grid-template-columns:minmax(0,1fr) 380px; }
.side { @apply sticky top-4 max-h-[calc(100dvh-2rem)] overflow-auto rounded-2xl border bg-white p-5; }
:global(.care-sheet .p-dialog-content) { padding:1rem; }
.care :deep(button), :global(.care-sheet button) { min-height:44px; transition-duration:180ms; }
.care :deep(button:disabled), :global(.care-sheet button:disabled) { cursor:not-allowed; opacity:1; color:#57534e; background:#f5f5f4; }
@media (prefers-reduced-motion:reduce) {
  .care :deep(*), :global(.care-sheet *), :global(.care-sheet) { transition:none !important; animation:none !important; }
}
</style>
