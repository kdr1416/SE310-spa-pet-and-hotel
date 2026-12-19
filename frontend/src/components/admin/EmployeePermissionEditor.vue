<template>
  <section :aria-labelledby="titleId" class="space-y-4">
    <h3 :id="titleId" class="text-lg font-semibold">
      {{ mode === "role" ? "Đổi vai trò" : "Chỉnh quyền" }}<span v-if="employee"> · {{ employee.tenNhanVien }}</span>
    </h3>

    <p v-if="loading" role="status" class="muted">Đang tải hồ sơ và danh mục quyền…</p>
    <div v-else-if="loadError" role="alert" class="space-y-2">
      <p class="error">{{ loadError }}</p>
      <button class="btn" data-action="load-retry" @click="load">Tải lại</button>
    </div>

    <template v-else-if="employee">
      <p v-if="readOnlyReason" data-testid="readonly-notice" class="muted" role="note">{{ readOnlyReason }}</p>
      <p v-if="staleNotice" class="muted" role="note">{{ staleNotice }}</p>
      <p v-if="draftNotice" data-testid="draft-notice" class="error" role="status">{{ draftNotice }}</p>

      <form class="space-y-4" novalidate @submit.prevent="review">
        <template v-if="mode === 'permissions'">
          <div class="sticky top-0 z-10 -mx-1 flex flex-wrap items-end gap-x-4 gap-y-1 bg-white px-1 pb-2">
            <div class="min-w-[13rem] flex-1">
              <label class="label" :for="`${uid}-search`">Tìm quyền theo tên hoặc mã</label>
              <input :id="`${uid}-search`" v-model="query" type="search" class="field" autocomplete="off" placeholder="Ví dụ: hóa đơn, BOOKING_APPROVE" data-testid="permission-search" @keydown.enter.prevent />
            </div>
            <p data-testid="selection-summary" class="pb-3 text-sm font-semibold text-slate-700" aria-live="polite">
              {{ readOnly ? "Đang giữ" : "Đã chọn" }} {{ selected.length }}/{{ catalog.length }} quyền
            </p>
          </div>
        </template>
        <fieldset :disabled="locked" class="space-y-4">
          <template v-if="mode === 'permissions'">
            <fieldset class="space-y-3">
              <legend class="label">Quyền được cấp</legend>
              <p v-if="!visibleGroups.length" role="status" data-testid="search-empty" class="muted">Không có quyền nào khớp “{{ query.trim() }}”.</p>
              <section v-for="group in visibleGroups" :key="group.key" :data-group="group.key" class="rounded-xl border border-app-border">
                <h4 class="text-sm font-bold text-slate-800">
                  <button type="button" class="flex min-h-11 w-full items-center justify-between gap-3 px-3 py-2 text-left" :aria-expanded="isOpen(group)" :aria-controls="`${uid}-group-${group.key}`" :data-group-toggle="group.key" @click="toggleGroup(group)">
                    <span>{{ group.label }}</span>
                    <span class="shrink-0 text-xs font-semibold text-slate-600" :data-group-count="group.key">{{ groupCount(group) }}/{{ group.items.length }} đã chọn</span>
                  </button>
                </h4>
                <div v-show="isOpen(group)" :id="`${uid}-group-${group.key}`" class="space-y-0.5 border-t border-app-border px-2 py-1">
                  <div v-for="item in group.shown" :key="item.maQuyen" class="flex items-start gap-3 rounded-lg px-2 py-1.5 hover:bg-stone-50">
                    <input :id="`grant-${item.maQuyen}`" v-model="selected" type="checkbox" class="mt-1 h-5 w-5 shrink-0 accent-primary-600" :value="item.maQuyen" :data-grant="item.maQuyen" :disabled="locked || adminOnlyBlocked(item)" :aria-describedby="item.chiAdmin ? `grant-hint-${item.maQuyen}` : undefined" />
                    <div class="min-w-0 flex-1">
                      <label :for="`grant-${item.maQuyen}`" class="block cursor-pointer">
                        <span class="text-sm font-semibold text-slate-800">{{ labelOf(item) }}</span>
                        <span v-if="labelOf(item) !== item.maQuyen" class="muted block break-all text-xs">{{ item.maQuyen }}</span>
                      </label>
                      <p v-if="item.chiAdmin" :id="`grant-hint-${item.maQuyen}`" class="muted text-xs">Quyền này chỉ dành cho Admin.<template v-if="legacyRemoveOnly(item)"> Nhân viên đang giữ quyền cũ nên chỉ có thể gỡ.</template></p>
                    </div>
                  </div>
                </div>
              </section>
            </fieldset>
          </template>
          <template v-else>
            <label class="label">
              Vai trò mới
              <select v-model="role" name="vaiTro" class="field" :disabled="locked">
                <option value="ADMIN">{{ roleLabel("ADMIN") }} (ADMIN)</option>
                <option value="STAFF">{{ roleLabel("STAFF") }} (STAFF)</option>
              </select>
            </label>
            <p data-testid="role-note" class="muted">Đổi vai trò không tự thêm hoặc gỡ quyền đã cấp. Muốn hạ xuống STAFF, hãy gỡ các quyền chỉ dành cho Admin trước.</p>
            <p v-if="demoteBlockers.length" data-testid="demote-blocker" role="alert" class="error">
              Không thể hạ vai trò khi còn quyền chỉ dành cho Admin: {{ demoteBlockers.join(", ") }}.
            </p>
          </template>
        </fieldset>

        <div v-if="hasChange" data-testid="diff" class="panel space-y-1 !p-4 md:!p-4" aria-live="polite">
          <template v-if="mode === 'permissions'">
            <p v-if="!selected.length" class="font-semibold">Thu hồi toàn bộ quyền</p>
            <p v-if="added.length">Thêm: {{ names(added) }} <span class="muted">({{ added.length }} quyền)</span></p>
            <p v-if="removed.length">Gỡ: {{ names(removed) }} <span class="muted">({{ removed.length }} quyền)</span></p>
            <p v-if="!selected.length && employee.vaiTro === 'ADMIN'" data-testid="admin-override-warning" class="muted">
              Admin vẫn giữ các quyền ngầm định ngoài danh sách này theo cấu hình hiện hành.
            </p>
          </template>
          <p v-else>Vai trò: {{ roleLabel(employee.vaiTro) }} ({{ employee.vaiTro }}) → {{ roleLabel(role) }} ({{ role }})</p>
        </div>

        <div v-if="confirming" data-testid="confirmation" class="panel space-y-2 !p-4 md:!p-4" role="group" aria-label="Xác nhận thay đổi">
          <p>Xác nhận áp dụng thay đổi cho <strong>{{ employee.tenNhanVien }}</strong>. Hiệu lực ở request kế tiếp của nhân viên.</p>
          <p>Lý do: {{ reviewed?.lyDo ?? reason.trim() }}</p>
        </div>

        <div v-if="command.uncertain.value" class="panel space-y-2 !p-4 md:!p-4" role="group" aria-label="Kết quả chưa xác định">
          <p>Chưa biết yêu cầu đã được áp dụng hay chưa. Bạn có thể thử lại đúng yêu cầu cũ, hoặc bỏ yêu cầu và tải lại hồ sơ.</p>
          <div class="flex flex-wrap gap-2">
            <button type="button" class="btn-primary" data-action="retry" :disabled="command.busy.value" @click="submit">Thử lại cùng yêu cầu</button>
            <button type="button" class="btn" data-action="discard" :disabled="command.busy.value" @click="discard">Bỏ yêu cầu và tải lại</button>
          </div>
        </div>
        <div v-if="stale" class="panel space-y-2 !p-4 md:!p-4" role="group" aria-label="Hồ sơ đã thay đổi">
          <p>Hồ sơ đã thay đổi từ lúc bạn mở. Bản nháp được giữ nguyên; hãy tải bản mới để so sánh rồi xác nhận lại.</p>
          <button type="button" class="btn-primary" data-action="reload" @click="reloadSnapshot">Tải bản mới để so sánh</button>
        </div>

        <div aria-live="polite">
          <p v-if="error" role="alert" class="error">{{ error }}</p>
          <p v-if="message" role="status" class="success">{{ message }}</p>
        </div>

        <!-- One footer, fixed button slots: [secondary] [primary]. The primary slot never changes position, so a
             double click on "Xác nhận lưu" cannot land on "Đóng" after the state flips (QA-W3-05). -->
        <div data-testid="dialog-footer" class="sticky bottom-0 -mx-1 space-y-2 border-t border-app-border bg-white px-1 pb-4 pt-3">
          <div v-if="!readOnly" class="space-y-1">
            <div class="flex items-baseline justify-between gap-3">
              <label class="label" :for="`${uid}-reason`">Lý do thay đổi (bắt buộc)</label>
              <p :id="`${uid}-reason-hint`" class="muted text-xs">{{ reason.trim().length }}/1000 ký tự</p>
            </div>
            <textarea :id="`${uid}-reason`" v-model="reason" name="lyDo" class="field normal-case" rows="2" maxlength="1000" :disabled="locked" :aria-invalid="reasonError ? 'true' : undefined" :aria-describedby="reasonDescribedBy" required />
            <p v-if="reasonError" :id="`${uid}-reason-error`" class="error">{{ reasonError }}</p>
          </div>
          <div class="flex flex-wrap items-center justify-between gap-x-4 gap-y-2">
            <p v-if="showReviewHint" :id="reviewHintId" data-testid="review-hint" class="min-w-[12rem] flex-1 text-sm text-slate-700">{{ reviewHint }}</p>
            <div class="ml-auto flex flex-wrap items-center justify-end gap-2">
              <button v-if="!confirming" type="button" class="btn min-w-[7.5rem]" data-action="close" @click="$emit('close')">Đóng</button>
              <button v-else type="button" class="btn min-w-[7.5rem]" data-action="back" :disabled="command.busy.value || command.uncertain.value" @click="backToEdit">Quay lại sửa</button>
              <button v-if="confirming" type="button" class="btn-primary min-w-[10.5rem]" data-action="confirm" :disabled="command.busy.value" :aria-busy="command.busy.value ? 'true' : undefined" @click="submit">{{ command.busy.value ? "Đang lưu…" : "Xác nhận lưu" }}</button>
              <button v-else-if="!readOnly" type="submit" class="btn-primary min-w-[10.5rem]" data-action="review" :disabled="!canReview" :aria-describedby="showReviewHint ? reviewHintId : undefined">Xem lại và xác nhận</button>
            </div>
          </div>
        </div>
      </form>
    </template>
  </section>
</template>
<script setup>
import { computed, onBeforeUnmount, ref, watch } from "vue";
import { useAuthStore } from "@/stores/auth";
import { useSpaCommand } from "@/composables/useSpaCommand";
import { claimHeld, holdCommand } from "@/composables/heldCommands";
import { employeePermissionService } from "@/services/api/employeePermissionService";
import { normalizeSearch, permissionGroup, permissionLabel, roleLabel } from "@/utils/employeeLabels";

const props = defineProps({ employeeId: { type: Number, required: true }, mode: { type: String, default: "permissions", validator: (v) => ["permissions", "role"].includes(v) } });
const emit = defineEmits(["saved", "close", "pending"]);
const auth = useAuthStore();
const uid = `epe-${Math.random().toString(36).slice(2, 9)}`;
const titleId = `${uid}-title`;
const reviewHintId = `${uid}-review-hint`;

// QA-W3-08: the draft/command state lives in plain refs so it can be parked in memory (heldCommands) while the session
// is only temporarily unverifiable, and picked up again by a new editor for the same actor + session + target.
const makeState = () => ({
  employee: ref(null), etag: ref(""), catalog: ref([]), selected: ref([]), role: ref("STAFF"), reason: ref(""),
  confirming: ref(false), stale: ref(false), blocked: ref(false),
  reviewed: ref(null), // frozen logical command the user actually reviewed
  error: ref(""), message: ref(""), fieldErrors: ref({}), staleNotice: ref(""), draftNotice: ref(""),
});
const actor = { token: auth.token, id: auth.user?.maNhanVien };
const heldKey = `${props.mode}:${props.employeeId}`;
const held = claimHeld(heldKey, actor);
let restored = !!held;
const command = held?.command ?? useSpaCommand();
const state = held?.state ?? makeState();
const { employee, etag, catalog, selected, role, reason, confirming, stale, blocked, reviewed, error, message, fieldErrors, staleNotice, draftNotice } = state;
const loading = ref(false), loadError = ref("");
let loadToken = 0;
const interrupted = computed(() => auth.sessionStatus === "unavailable");
// QA-W3-10: tell the host dialog when a mutation is in flight or its outcome is unknown, so it cannot be dismissed (X/Esc/mask)
// and lose the only way to retry the same command or discard it deliberately.
watch(() => command.busy.value || command.uncertain.value, (pending) => emit("pending", pending), { immediate: true });

const adminOnly = computed(() => new Set(catalog.value.filter((c) => c.chiAdmin).map((c) => c.maQuyen)));
const isSelf = computed(() => employee.value && employee.value.maNhanVien === auth.user?.maNhanVien);
const readOnlyReason = computed(() => {
  if (!employee.value) return "";
  if (isSelf.value) return "Đây là tài khoản của chính bạn nên không thể tự sửa vai trò hoặc quyền.";
  if (employee.value.dangHoatDong === false) return "Nhân viên ngừng hoạt động nên chỉ có thể xem.";
  if (blocked.value) return "Phiên làm việc không còn quyền quản lý. Hồ sơ đang ở chế độ chỉ xem.";
  return "";
});
const readOnly = computed(() => !!readOnlyReason.value);
const locked = computed(() => readOnly.value || confirming.value || command.uncertain.value || command.busy.value || interrupted.value);
const baseline = computed(() => [...(employee.value?.quyen ?? [])].sort());
const sortedSelected = computed(() => [...selected.value].sort());
const added = computed(() => sortedSelected.value.filter((c) => !baseline.value.includes(c)));
const removed = computed(() => baseline.value.filter((c) => !sortedSelected.value.includes(c)));
const hasChange = computed(() => (props.mode === "role" ? employee.value && role.value !== employee.value.vaiTro : added.value.length + removed.value.length > 0));
const demoteBlockers = computed(() => (props.mode === "role" && employee.value?.vaiTro === "ADMIN" && role.value === "STAFF"
  ? baseline.value.filter((c) => adminOnly.value.has(c)).map((c) => labelByCode(c)) : []));
const reasonOk = computed(() => reason.value.trim().length >= 1 && reason.value.trim().length <= 1000);
const canReview = computed(() => !readOnly.value && !locked.value && !stale.value && hasChange.value && reasonOk.value && !demoteBlockers.value.length);
// Grouping/search are pure presentation over the API catalog: the checkbox model stays `selected`, so collapsing a group
// or filtering never drops a grant. Admin-only policy comes from catalog metadata (chiAdmin), not from this file.
const query = ref("");
const collapsed = ref(new Set());
const needle = computed(() => normalizeSearch(query.value.trim()));
const visibleGroups = computed(() => {
  const byKey = new Map();
  for (const item of catalog.value) {
    const g = permissionGroup(item.maQuyen);
    if (!byKey.has(g.key)) byKey.set(g.key, { ...g, items: [], shown: [] });
    const group = byKey.get(g.key);
    group.items.push(item);
    if (!needle.value || normalizeSearch(`${labelOf(item)} ${item.tenQuyen} ${item.maQuyen}`).includes(needle.value)) group.shown.push(item);
  }
  return [...byKey.values()].filter((g) => g.shown.length).sort((a, b) => a.order - b.order);
});
const isOpen = (group) => !!needle.value || !collapsed.value.has(group.key);
function toggleGroup(group) {
  const next = new Set(collapsed.value);
  if (next.has(group.key)) next.delete(group.key); else next.add(group.key);
  collapsed.value = next;
}
const groupCount = (group) => group.items.filter((i) => selected.value.includes(i.maQuyen)).length;
// QA-W3-04: say why "Xem lại và xác nhận" is disabled instead of leaving a silent grey button.
const reviewHint = computed(() => {
  if (stale.value) return "Hồ sơ đã thay đổi. Hãy tải bản mới để so sánh trước khi tiếp tục.";
  if (interrupted.value) return "Đang chờ xác minh lại phiên làm việc. Bạn có thể tiếp tục sau khi kết nối trở lại.";
  if (command.uncertain.value) return "Hãy xử lý kết quả chưa xác định ở trên trước khi tạo yêu cầu mới.";
  if (command.busy.value) return "Đang lưu thay đổi…";
  const missing = [];
  if (!hasChange.value) missing.push(props.mode === "role" ? "chọn vai trò khác với vai trò hiện tại" : "chọn ít nhất một thay đổi quyền");
  if (!reasonOk.value) missing.push("nhập lý do thay đổi");
  if (demoteBlockers.value.length) missing.push("gỡ các quyền chỉ dành cho Admin trước khi hạ vai trò");
  return missing.length ? `Để tiếp tục: ${missing.join("; ")}.` : "";
});
const showReviewHint = computed(() => !readOnly.value && !confirming.value && !canReview.value && !!reviewHint.value && !(message.value && !hasChange.value));
const reasonError = computed(() => fieldErrors.value.lyDo || "");
const reasonDescribedBy = computed(() => [`${uid}-reason-hint`, reasonError.value ? `${uid}-reason-error` : null].filter(Boolean).join(" "));
const labelOf = (item) => permissionLabel(item.maQuyen, item.tenQuyen);
const labelByCode = (code) => permissionLabel(code, catalog.value.find((i) => i.maQuyen === code)?.tenQuyen);
const names = (codes) => codes.map(labelByCode).join(", ");
// STAFF không được cấp MỚI quyền Admin-only; grant legacy đang giữ chỉ được gỡ (và tick lại trong bản nháp).
const heldByServer = (item) => (employee.value?.quyen ?? []).includes(item.maQuyen);
const adminOnlyBlocked = (item) => item.chiAdmin && employee.value?.vaiTro !== "ADMIN" && !heldByServer(item);
const legacyRemoveOnly = (item) => item.chiAdmin && employee.value?.vaiTro !== "ADMIN" && heldByServer(item);

function applySnapshot(data, nextEtag, keepDraft = false) {
  employee.value = data; etag.value = nextEtag;
  if (!keepDraft) { selected.value = [...data.quyen]; role.value = data.vaiTro; }
}
async function load() {
  const token = ++loadToken;
  loading.value = true; loadError.value = ""; error.value = ""; message.value = ""; draftNotice.value = "";
  try {
    const [snapshot, items] = await Promise.all([employeePermissionService.getSnapshot(props.employeeId), employeePermissionService.getCatalog()]);
    if (token !== loadToken) return;
    catalog.value = items.data; applySnapshot(snapshot.data, snapshot.etag);
  } catch (e) {
    if (token !== loadToken) return;
    employee.value = null; catalog.value = [];
    loadError.value = e?.message || "Không tải được hồ sơ hoặc danh mục quyền.";
  } finally { if (token === loadToken) loading.value = false; }
}
function resetScope() {
  loadToken++; command.reset();
  employee.value = null; etag.value = ""; catalog.value = []; selected.value = []; reason.value = "";
  confirming.value = false; reviewed.value = null; stale.value = false; blocked.value = false; error.value = ""; message.value = ""; fieldErrors.value = {}; staleNotice.value = ""; draftNotice.value = "";
}
function review() { if (canReview.value) { error.value = ""; message.value = ""; reviewed.value = logicalFields(); confirming.value = true; } }
function backToEdit() { if (command.busy.value || command.uncertain.value) return; confirming.value = false; reviewed.value = null; }
function logicalFields() {
  const base = { operation: props.mode, targetId: employee.value.maNhanVien, expectedEtag: etag.value, lyDo: reason.value.trim() };
  return props.mode === "role" ? { ...base, vaiTro: role.value } : { ...base, quyen: sortedSelected.value };
}
// Only the canonical body goes to JSON; operation/target/ETag stay in the logical identity and the header.
function send(f) {
  return f.operation === "role"
    ? employeePermissionService.putRole(f.targetId, { requestId: f.requestId, vaiTro: f.vaiTro, lyDo: f.lyDo }, f.expectedEtag)
    : employeePermissionService.putPermissions(f.targetId, { requestId: f.requestId, quyen: f.quyen, lyDo: f.lyDo }, f.expectedEtag);
}
async function submit() {
  if (command.busy.value || interrupted.value || !employee.value || !reviewed.value || readOnly.value || (!confirming.value && !command.uncertain.value)) return;
  error.value = ""; message.value = ""; fieldErrors.value = {};
  try {
    const response = await command.run(reviewed.value, send);
    if (!response) return;
    applySnapshot(response.data, response.etag);
    confirming.value = false; reviewed.value = null; stale.value = false; reason.value = "";
    message.value = "Đã lưu thay đổi."; draftNotice.value = "";
    emit("saved", response.data);
  } catch (e) { handleFailure(e); }
}
function handleFailure(e) {
  if (e?.errorCode === "COMMAND_SCOPE_CHANGED") return;
  error.value = e?.message || "Không thể lưu thay đổi.";
  fieldErrors.value = Object.fromEntries((e?.errors ?? []).map((i) => [String(i.field).split(/[.[]/)[0].replace(/^./, (c) => c.toLowerCase()), i.message]));
  if (e?.errorCode === "PRECONDITION_FAILED") { stale.value = true; confirming.value = false; reviewed.value = null; }
  else if (e?.errorCode === "FORBIDDEN" || e?.errorCode === "UNAUTHENTICATED") {
    blocked.value = true; confirming.value = false; reviewed.value = null;
    auth.refreshCurrentUser?.()?.catch?.(() => {});
  } else if (e?.errorCode && !command.uncertain.value) {
    // Determined failure (400/409/...): release the draft for editing.
    // An unknown outcome (network error or 503 TEMPORARY_FAILURE) keeps the reviewed
    // command so "Thử lại cùng yêu cầu" resends the same requestId, body and If-Match (P1-05).
    confirming.value = false; reviewed.value = null;
  }
}
// P1-06: after a 412 the kept draft may contain Admin-only grants that the fresh snapshot/role no longer allows
// (revoked meanwhile, or the target was demoted). Drop them instead of sending a doomed 403; never re-grant anything.
function reconcileDraft(fresh) {
  if (props.mode !== "permissions" || fresh.vaiTro === "ADMIN") return [];
  const held = new Set(fresh.quyen ?? []);
  const dropped = selected.value.filter((c) => adminOnly.value.has(c) && !held.has(c));
  if (dropped.length) selected.value = selected.value.filter((c) => !dropped.includes(c));
  return dropped;
}
async function reloadSnapshot() {
  const token = ++loadToken;
  error.value = ""; loading.value = false;
  try {
    const fresh = await employeePermissionService.getSnapshot(props.employeeId);
    if (token !== loadToken) return;
    applySnapshot(fresh.data, fresh.etag, true);
    const dropped = reconcileDraft(fresh.data);
    command.reset(); stale.value = false; confirming.value = false; reviewed.value = null;
    staleNotice.value = "Đã tải bản mới. Bản nháp được giữ; hãy xem lại phần khác biệt rồi xác nhận lại.";
    draftNotice.value = dropped.length
      ? `Đã loại khỏi bản nháp vì nhân viên không còn giữ quyền chỉ dành cho Admin và không thể cấp mới: ${names(dropped)}. Các thay đổi hợp lệ khác được giữ; hãy xem lại phần khác biệt rồi xác nhận lại.`
      : "";
  } catch (e) { if (token === loadToken) error.value = e?.message || "Không tải được bản mới."; }
}
async function discard() { command.reset(); reviewed.value = null; confirming.value = false; await load(); }

watch(() => [props.employeeId, props.mode], () => {
  if (restored) { restored = false; return; } // resumed an in-memory command: keep draft, ETag and requestId as they were
  resetScope(); load();
}, { immediate: true });
// Scope = actor + session token. A temporary "unavailable" status (network/503, same token) is not a scope change;
// a real logout, token swap or different employee id is, and discards the draft and the pending command.
watch(() => [auth.token, auth.user?.maNhanVien, auth.sessionStatus], () => {
  if (auth.sessionStatus === "unavailable" && auth.token === actor.token) return;
  if (auth.token !== actor.token || (auth.user && auth.user.maNhanVien !== actor.id)) { resetScope(); emit("close"); }
});
onBeforeUnmount(() => {
  loadToken++;
  const sameSession = auth.sessionStatus === "unavailable" && !!auth.token && auth.token === actor.token && actor.id != null;
  const worthKeeping = !!employee.value && (command.busy.value || command.uncertain.value || confirming.value || reason.value.trim() !== "" || hasChange.value);
  // Memory only, never replayed automatically: the next editor of the same actor/session claims it and the user retries.
  if (sameSession && worthKeeping) holdCommand({ key: heldKey, employeeId: props.employeeId, mode: props.mode, actor, capability: "EMPLOYEE_PERMISSIONS_MANAGE", command, state });
  else command.reset();
});
</script>
