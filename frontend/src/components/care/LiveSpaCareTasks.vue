<template>
  <div class="care min-w-0 space-y-4 text-stone-900" :aria-busy="busy || loading">
    <div v-if="message || alertText" class="pointer-events-none fixed inset-x-4 top-2 z-[1300] flex flex-col items-center gap-2">
      <div v-if="message" role="status" class="pointer-events-auto flex max-w-full items-center gap-2 rounded-xl border border-emerald-200 bg-pastel-emerald py-1 pl-4 pr-1 text-sm font-semibold text-emerald-900 shadow-modal">
        <span>{{ message }}</span>
        <button type="button" class="inline-flex h-11 w-11 shrink-0 items-center justify-center rounded-lg text-emerald-900 hover:bg-emerald-100"
          aria-label="Đóng thông báo" @click="message = ''"><X :size="16" aria-hidden="true" /></button>
      </div>
      <div v-if="alertText" role="alert" class="pointer-events-auto flex max-w-full items-center gap-2 rounded-xl border border-rose-200 bg-rose-50 py-1 pl-4 pr-1 text-sm font-semibold text-rose-900 shadow-modal">
        <span>{{ alertText }}</span>
        <button type="button" class="inline-flex h-11 w-11 shrink-0 items-center justify-center rounded-lg text-rose-900 hover:bg-rose-100"
          aria-label="Đóng thông báo" @click="alertHidden = true"><X :size="16" aria-hidden="true" /></button>
      </div>
    </div>
    <div class="grid items-start gap-5" :class="{'with-detail':wide && selected}">
      <CareBoard :key="store.scopeEpoch" :pets="store.careTasks" :today="today" :now-ms="nowMs" :loading="loading"
        :load-error="loadError" :locked="locked" :busy="busy" :is-admin="auth.isAdmin" :current-user-id="userId"
        :can-act="canAct" :can-log="canLog" :open-form="form" :selected-id="selectedId" :confirm-filter="onFilter"
        :failure="failure?.place==='actions' ? failure : null" :uncertain-id="pending?.place==='actions' && !pending.inDetail ? pending.id : null"
        @act="act" @step="step" @form="setForm" @retry="retry" @open="open" @early="open($event,true)"
        @form-dirty="formDirty = $event" @reload="load()" />
      <component :is="wide ? 'aside' : Dialog" v-if="selected" :key="store.scopeEpoch+'-'+selectedId"
        v-bind="wide ? {} : dialogProps" :class="wide ? 'side' : 'care-sheet'" @update:visible="!$event && close()"
        @keydown.esc="onAsideEsc">
        <CarePetDetail ref="detail" :pet="selected" :today="today" :locked="locked" :busy="busy"
          :form="form?.inDetail && form.id===selectedId ? form.kind : null" :can-act="canAct" :can-log="canLog" :open-early="early"
          :is-assignee="userId!=null && selected.maNhanVienPhuTrach===userId"
          :error="failure?.id===selectedId && failure.place==='actions' ? failure.message : ''"
          :log-error="failure?.id===selectedId && failure.place==='log' ? failure.message : ''"
          :uncertain="pending?.id===selectedId && pending.place==='actions' && pending.inDetail"
          :log-uncertain="pending?.id===selectedId && pending.place==='log'"
          @close="close" @update:dirty="dirty=$event" @update:draft="detailDraft=$event" @form-dirty="formDirty=$event"
          @act="act(selected,$event,true)" @log="log" @step="step(selected,$event,true)"
          @form="setForm(selected,$event,true)" @retry="retry" />
      </component>
    </div>
    <div v-if="page.tongSo>page.kichThuocTrang" class="flex flex-wrap items-center gap-2 text-sm">
      <p>Trang {{ page.trang }} · {{ page.tongSo }} bé (đếm theo trang này)</p>
      <button class="btn" :disabled="locked || page.trang<=1" @click="changePage(-1)">Trước</button>
      <button class="btn" :disabled="locked || page.trang*page.kichThuocTrang>=page.tongSo" @click="changePage(1)">Sau</button>
    </div>
    <Dialog v-if="discardAction" :visible="true" modal header="Bỏ nội dung đang viết?"
      :style="{ width: '24rem', maxWidth: '92vw' }" @update:visible="!$event && cancelDiscard()">
      <p class="text-sm text-stone-700">Nội dung và ảnh chưa lưu sẽ mất.</p>
      <div class="mt-4 flex justify-end gap-2">
        <button type="button" class="btn" data-testid="discard-cancel" @click="cancelDiscard">Hủy</button>
        <button type="button" class="btn-danger" data-testid="discard-confirm" @click="confirmDiscard">Bỏ</button>
      </div>
    </Dialog>
  </div>
</template>

<script setup>
import { computed, nextTick, onBeforeUnmount, onMounted, ref, shallowRef, watch } from "vue";
import Dialog from "primevue/dialog";
import { X } from "lucide-vue-next";
import { useWorkspaceStore } from "@/stores/workspace";
import { useAuthStore } from "@/stores/auth";
import { bookingService } from "@/services/api/bookingService";
import { useSpaCommand } from "@/composables/useSpaCommand";
import { careGroup } from "@/utils/careTasks";
import { localDate } from "@/utils/dates";
import CareBoard from "./CareBoard.vue";
import CarePetDetail from "./CarePetDetail.vue";

const DEFAULT_QUERY = { kichThuocTrang: 100, trangThai: undefined, trang: 1 };
const store = useWorkspaceStore();
const auth = useAuthStore();
const userId = computed(() => auth.currentUser?.maNhanVien ?? auth.currentUser?.id ?? null);
const canAct = computed(() => auth.can("CARE_UPDATE"));
const canLog = computed(() => auth.can("PHOTO_UPLOAD"));
const page = computed(() => store.carePage);
const command = useSpaCommand();
const { busy, uncertain } = command;
const pending = shallowRef(null);
const failure = ref(null);
const locked = computed(() => busy.value || uncertain.value || loading.value);
const nowMs = ref(Date.now());
const today = computed(() => localDate(new Date(nowMs.value)));
const media = window.matchMedia?.("(min-width: 901px)");
const wide = ref(media?.matches ?? true);
const loading = ref(false);
const loadError = ref("");
const notice = ref("");
const message = ref("");
const alertHidden = ref(false);
const alertText = computed(() => alertHidden.value ? "" : [notice.value, loadError.value].filter(Boolean).join(" "));
const selectedId = ref(null);
const detail = ref(null);
const early = ref(false);
const selected = computed(() => store.careTasks.find(p => p.maChiTietDon === selectedId.value));
const form = ref(null);
const dirty = ref(false);
const detailDraft = ref(false);
const formDirty = ref(false);
const discardAction = shallowRef(null);
const sending = ref(false);
const dialogProps = computed(() => ({
  visible: true,
  modal: true,
  position: "bottom",
  closable: !locked.value,
  closeOnEscape: !locked.value && !discardAction.value,
  showHeader: false,
  "aria-label": "Chi tiết chăm sóc",
  style: { width: "100%", maxHeight: "92dvh" },
}));
let opener;
let timer;
let read = 0;
let sendTicket = 0;
let stale = false;
let lastScopeKey = store.scopeKey;
const scopeVersion = ref(0);

function guardDiscard(hasUnsaved, run) {
  if (hasUnsaved) {
    discardAction.value = run;
    return;
  }
  run();
}
function cancelDiscard() {
  discardAction.value = null;
}
function confirmDiscard() {
  const run = discardAction.value;
  discardAction.value = null;
  run?.();
}

function setForm(pet, kind, inDetail = false) {
  if (locked.value) return;
  if (!kind) {
    form.value = null;
    formDirty.value = false;
    return;
  }
  const switching = form.value && formDirty.value && (form.value.id !== pet.maChiTietDon || form.value.kind !== kind);
  guardDiscard(Boolean(switching), () => {
    formDirty.value = false;
    form.value = { id: pet.maChiTietDon, kind, inDetail };
  });
}
function clearSelection() {
  selectedId.value = null;
  form.value = null;
  dirty.value = false;
  detailDraft.value = false;
  formDirty.value = false;
  early.value = false;
}
function open(pet, showEarly = false) {
  if (locked.value) return;
  if (selectedId.value === pet.maChiTietDon) {
    if (showEarly) {
      early.value = true;
      nextTick(() => detail.value?.showEarly());
    }
    return;
  }
  const losingDetail = detailDraft.value || Boolean(form.value?.inDetail && formDirty.value);
  const losingOtherForm = Boolean(form.value && form.value.id !== pet.maChiTietDon && formDirty.value);
  guardDiscard(losingDetail || losingOtherForm, () => {
    if (form.value && form.value.id !== pet.maChiTietDon) {
      form.value = null;
      formDirty.value = false;
    }
    dirty.value = false;
    detailDraft.value = false;
    opener = showEarly ? document.querySelector(`[data-testid="care-card-${pet.maChiTietDon}"] [data-testid="early-open"]`) : null;
    selectedId.value = pet.maChiTietDon;
    early.value = showEarly;
    if (showEarly) nextTick(() => detail.value?.showEarly());
  });
}
function onAsideEsc(event) {
  if (!wide.value || discardAction.value) return;
  // Stop bubbling so a newly mounted confirm Dialog does not receive this same Escape event on document.
  event.stopPropagation();
  event.preventDefault();
  close();
}
function close() {
  if (locked.value) return;
  const losingDetail = detailDraft.value || Boolean(form.value?.inDetail && formDirty.value);
  guardDiscard(losingDetail, () => {
    const id = selectedId.value;
    selectedId.value = null;
    dirty.value = false;
    detailDraft.value = false;
    early.value = false;
    if (form.value?.inDetail) {
      form.value = null;
      formDirty.value = false;
    }
    nextTick(() => {
      // Moving groups replaces the original card and its button.
      const target = opener?.isConnected ? opener : document.querySelector(`[data-testid="open-${id}"]`);
      target?.focus();
    });
  });
}
function onFilter(apply) {
  if (locked.value) return;
  guardDiscard(detailDraft.value || formDirty.value, () => {
    clearSelection();
    apply();
  });
}
function reset() {
  read++;
  sendTicket++;
  sending.value = false;
  stale = false;
  command.reset();
  pending.value = null;
  failure.value = null;
  discardAction.value = null;
  loading.value = false;
  notice.value = "";
  loadError.value = "";
  message.value = "";
  alertHidden.value = false;
  opener = null;
  clearSelection();
}
watch(() => store.scopeEpoch, () => {
  reset();
  // Store also bumps scopeEpoch on 403 without changing scopeKey; only reload on real session/grant changes.
  if (store.scopeKey !== lastScopeKey) {
    lastScopeKey = store.scopeKey;
    scopeVersion.value++;
  }
}, { flush: "sync" });
watch(scopeVersion, () => {
  if (auth.isAuthenticated && canAct.value) {
    load(DEFAULT_QUERY);
  }
});
const denied = e => e.status===403 || ["FORBIDDEN","UNAUTHENTICATED"].includes(e.errorCode);
const forbidden = "Bạn chỉ thao tác được trong ca đã duyệt và với bé được giao cho mình.";

async function load(query={}) {
  const ticket = ++read;
  const scope = store.scopeKey;
  stale = false;
  loading.value = true;
  loadError.value = "";
  alertHidden.value = false;
  try {
    const response = await store.loadCareTasks(query);
    if (response?.success===false) throw response;
    if (ticket!==read) return;
    if (selectedId.value!=null && !selected.value) clearSelection();
    if (form.value && !store.careTasks.some(p=>p.maChiTietDon===form.value.id && p.trangThai==="IN_PROGRESS")) {
      form.value = null;
      formDirty.value = false;
    }
  } catch (e) {
    if (scope!==store.scopeKey || (ticket!==read && !denied(e))) return;
    if (denied(e)) {
      store.careTasks = [];
      discardAction.value = null;
      clearSelection();
      notice.value = forbidden;
    }
    loadError.value = e.message || "Không tải được danh sách.";
  } finally {
    if (ticket===read) loading.value = false;
  }
}
function changePage(delta) {
  if (locked.value) return;
  guardDiscard(detailDraft.value || formDirty.value, () => {
    clearSelection();
    load({ trang: page.value.trang + delta });
  });
}

async function send(request) {
  if (loading.value || busy.value || (uncertain.value && request!==pending.value)) return;
  const {id,place,fields,api,success} = request;
  const mySend = ++sendTicket;
  sending.value = true;
  failure.value = null;
  notice.value = "";
  message.value = "";
  alertHidden.value = false;
  try {
    const result = await command.run(fields,api);
    pending.value = null;
    if (fields.xacNhanHoanTatSom && result.data?.loaiNhatKy!=="CARE_EARLY_PROOF") {
      failure.value = {id,place,message:"Máy chủ chưa xác nhận bằng chứng đón sớm. Hãy tải lại."};
      return;
    }
    if (place==="log") {
      detail.value?.clearDraft();
      early.value = false;
    } else if (form.value?.id===id) {
      form.value = null;
      formDirty.value = false;
    }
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
      discardAction.value = null;
      if (selectedId.value===id) clearSelection();
      if (form.value?.id===id) {
        form.value = null;
        formDirty.value = false;
      }
      store.careTasks = store.careTasks.filter(p=>p.maChiTietDon!==id);
      notice.value = forbidden;
      await load();
      return;
    }
    failure.value = {id,place,message:e.message || "Không thực hiện được."};
    if (["INVALID_TRANSITION","NOT_FOUND"].includes(e.errorCode)) {
      await load();
      const updated = store.careTasks.find(p => p.maChiTietDon === id);
      const compact = updated && ["READY", "STAYING"].includes(careGroup(updated, today.value));
      if (failure.value && !notice.value && (!updated || (compact && selectedId.value !== id))) {
        notice.value = failure.value.message;
      }
    }
  } finally {
    if (mySend === sendTicket) sending.value = false;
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
const drafting = computed(() => locked.value || sending.value || !!form.value || dirty.value);
function resize() {
  if (!drafting.value) wide.value = media?.matches ?? true;
}
watch(drafting, isDrafting => {
  if (isDrafting) return;
  wide.value = media?.matches ?? true;
  if (stale) {
    stale = false;
    load();
  }
});
function refresh(event) {
  // Ignore self-dispatched workspace updates from send(), which already calls load().
  if (sending.value && event?.type === "petspa-workspace-updated") return;
  if (drafting.value) {
    stale = true;
    return;
  }
  load();
}
function visibility() {
  if (!document.hidden) refresh();
}
onMounted(()=>{
  load(DEFAULT_QUERY);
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
.side { @apply sticky top-20 max-h-[calc(100dvh-6rem)] overflow-auto rounded-2xl border border-app-border bg-app-surface p-5 shadow-card; }
:global(.care-sheet) { border-radius:1.25rem 1.25rem 0 0; margin:0; }
:global(.care-sheet .p-dialog-content) { padding:1.25rem; }
.care :deep(button), :global(.care-sheet button) { min-height:44px; transition-duration:180ms; }
.care :deep(button:disabled), :global(.care-sheet button:disabled) { cursor:not-allowed; opacity:1; @apply text-stone-600 bg-stone-100; }
@media (prefers-reduced-motion:reduce) {
  .care :deep(*), :global(.care-sheet *), :global(.care-sheet) { transition:none !important; animation:none !important; }
}
</style>
