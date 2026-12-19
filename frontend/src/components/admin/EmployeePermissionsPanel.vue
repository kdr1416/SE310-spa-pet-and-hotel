<template>
  <div class="space-y-6">
    <section class="panel space-y-4" aria-labelledby="epp-heading">
      <div class="flex flex-wrap items-center justify-between gap-3">
        <div class="min-w-0 space-y-1">
          <!-- The page H1 ("Quản lý nhân viên") comes from AppLayout; this is a section heading only (QA-W3-02). -->
          <h2 id="epp-heading" class="!text-lg !leading-6">Danh sách nhân viên</h2>
          <p class="muted max-w-2xl">Thay đổi có hiệu lực ở request kế tiếp của nhân viên. Tài khoản của chính bạn và nhân viên ngừng hoạt động chỉ xem được.</p>
        </div>
        <button class="btn" data-action="reload" :disabled="loading" @click="load(page)">Tải lại</button>
      </div>

      <p v-if="loading" role="status" class="muted">Đang tải danh sách nhân viên…</p>
      <div v-else-if="error" role="alert" class="space-y-2">
        <p class="error">{{ error }}</p>
        <button class="btn-primary" data-action="retry" @click="load(page)">Thử lại</button>
      </div>
      <p v-else-if="!rows.length" class="muted">Chưa có nhân viên nào.</p>

      <div v-if="!loading && !error && rows.length" class="table-wrap">
        <table class="lg:min-w-[46rem]">
          <caption class="sr-only">Danh sách nhân viên, vai trò và quyền</caption>
          <thead class="hidden lg:table-header-group">
            <tr>
              <th scope="col" class="w-[28%]">Nhân viên</th>
              <th scope="col" class="w-[14%]">Vai trò</th>
              <th scope="col" class="w-[20%]">Quyền</th>
              <th scope="col" class="w-[16%]">Trạng thái</th>
              <th scope="col" class="bg-stone-50 text-right lg:sticky lg:right-0 lg:border-l lg:border-app-border">Thao tác</th>
            </tr>
          </thead>
          <tbody class="block lg:table-row-group">
            <tr v-for="r in rows" :key="r.maNhanVien" class="block border-t border-app-border first:border-t-0 lg:table-row lg:border-t-0">
              <td class="block !border-t-0 lg:table-cell lg:!border-t">
                <p class="font-semibold text-slate-800">{{ r.tenNhanVien }}</p>
                <p class="text-xs text-slate-500">@{{ r.tenDangNhap }}</p>
              </td>
              <td class="block !border-t-0 !py-1 lg:table-cell lg:!border-t lg:!py-3" data-label="Vai trò">
                <span class="mr-2 text-xs text-slate-500 lg:hidden">Vai trò</span>{{ roleLabel(r.vaiTro) }}
              </td>
              <td class="block !border-t-0 !py-1 lg:table-cell lg:!border-t lg:!py-3" data-label="Quyền">
                <span class="mr-2 text-xs text-slate-500 lg:hidden">Quyền</span>
                <details v-if="r.quyen.length" class="inline-block align-top">
                  <summary class="cursor-pointer rounded-md py-1 font-semibold text-primary-700">{{ r.quyen.length }} quyền</summary>
                  <ul class="mt-1 space-y-0.5 text-xs text-slate-600">
                    <li v-for="code in r.quyen" :key="code" class="break-all">{{ code }}</li>
                  </ul>
                </details>
                <span v-else class="text-slate-500">Chưa có quyền</span>
              </td>
              <td class="block !border-t-0 !py-1 lg:table-cell lg:!border-t lg:!py-3" data-label="Trạng thái">
                <span class="mr-2 text-xs text-slate-500 lg:hidden">Trạng thái</span>
                <span class="inline-flex items-center gap-2 whitespace-nowrap">
                  <span class="h-2 w-2 rounded-full" :class="r.dangHoatDong ? 'bg-emerald-600' : 'bg-slate-400'" aria-hidden="true"></span>{{ r.dangHoatDong ? "Hoạt động" : "Ngừng hoạt động" }}
                </span>
              </td>
              <td class="block bg-white !border-t-0 lg:table-cell lg:sticky lg:right-0 lg:border-l lg:border-app-border lg:!border-t lg:text-right lg:whitespace-nowrap">
                <div class="flex flex-wrap gap-2 lg:flex-nowrap lg:justify-end">
                  <template v-if="isReadOnly(r)">
                    <button class="btn !min-h-9 whitespace-nowrap !px-3" :aria-label="`Xem quyền của ${r.tenNhanVien}`" @click="open($event, r, 'permissions')">Xem</button>
                  </template>
                  <template v-else>
                    <button class="btn !min-h-9 whitespace-nowrap !px-3" :aria-label="`Sửa quyền của ${r.tenNhanVien}`" @click="open($event, r, 'permissions')">Sửa quyền</button>
                    <button class="btn !min-h-9 whitespace-nowrap !px-3" :aria-label="`Đổi vai trò của ${r.tenNhanVien}`" @click="open($event, r, 'role')">Đổi vai trò</button>
                  </template>
                </div>
              </td>
            </tr>
          </tbody>
        </table>
      </div>

      <nav v-if="pages > 1" class="flex items-center gap-3" aria-label="Phân trang">
        <button class="btn" data-action="prev" :disabled="loading || page <= 1" @click="load(page - 1)">Trước</button>
        <span>Trang {{ page }}/{{ pages }}</span>
        <button class="btn" data-action="next" :disabled="loading || page >= pages" @click="load(page + 1)">Sau</button>
      </nav>
      <p v-else-if="rows.length" class="muted">Trang {{ page }}/{{ pages }}</p>
    </section>

    <Dialog :visible="dialogOpen" modal header="Vai trò và quyền" :closable="!closeLocked" :dismissable-mask="false" :style="{ width: '42rem', maxWidth: '95vw', maxHeight: '92vh' }" :pt="{ content: { class: '!pb-0' } }" @update:visible="onVisible" @hide="onHide">
      <EmployeePermissionEditor v-if="target" :employee-id="target.id" :mode="target.mode" @saved="onSaved" @pending="closeLocked = $event" @close="closeDialog" />
    </Dialog>
  </div>
</template>
<script setup>
import { computed, onBeforeUnmount, onMounted, ref, watch, nextTick } from "vue";
import Dialog from "primevue/dialog";
import { useAuthStore } from "@/stores/auth";
import { employeePermissionService } from "@/services/api/employeePermissionService";
import EmployeePermissionEditor from "@/components/admin/EmployeePermissionEditor.vue";
import { peekHeld } from "@/composables/heldCommands";
import { roleLabel } from "@/utils/employeeLabels";

const PAGE_SIZE = 20;
const auth = useAuthStore();
const rows = ref([]), page = ref(1), total = ref(0);
const loading = ref(false), error = ref("");
const dialogOpen = ref(false), target = ref(null);
// QA-W3-10: true while the editor has a mutation in flight or an uncertain outcome; dismissing is then refused.
const closeLocked = ref(false);
let opener = null, loadToken = 0;

const pages = computed(() => Math.max(1, Math.ceil(total.value / PAGE_SIZE)));
const isReadOnly = (r) => r.maNhanVien === auth.user?.maNhanVien || r.dangHoatDong === false;

async function load(n = 1) {
  const token = ++loadToken;
  loading.value = true; error.value = "";
  try {
    const res = await employeePermissionService.list({ trang: n, kichThuocTrang: PAGE_SIZE });
    if (token !== loadToken) return;
    rows.value = res.data.items; page.value = res.data.trang ?? n; total.value = res.data.tongSo ?? res.data.items.length;
  } catch (e) {
    if (token !== loadToken) return;
    rows.value = []; error.value = e?.message || "Không tải được danh sách nhân viên.";
  } finally { if (token === loadToken) loading.value = false; }
}
function open(event, r, mode) { opener = event?.currentTarget ?? null; target.value = { id: r.maNhanVien, mode }; dialogOpen.value = true; }
function closeDialog() { dialogOpen.value = false; target.value = null; closeLocked.value = false; }
// X, Esc and mask clicks arrive here; a locked dialog stays open (Esc is always bound, so the guard lives here, not in closeOnEscape).
function onVisible(v) { if (!v && closeLocked.value) return; dialogOpen.value = v; }
function onHide() { target.value = null; closeLocked.value = false; nextTick(() => { opener?.isConnected && opener.focus?.(); opener = null; }); }
function onSaved(snapshot) {
  const i = rows.value.findIndex((x) => x.maNhanVien === snapshot.maNhanVien);
  if (i >= 0) rows.value.splice(i, 1, snapshot);
}
function resetScope() { loadToken++; rows.value = []; total.value = 0; page.value = 1; error.value = ""; opener = null; closeDialog(); }

// QA-W3-08: an interrupted session (network/503 with the same token) must not close the dialog; if it was unmounted
// meanwhile, reopen the dialog of the command held in memory for this very actor/session (the editor claims it).
const actor = { token: auth.token, id: auth.user?.maNhanVien };
const heldHere = peekHeld(actor).find((h) => h.capability === "EMPLOYEE_PERMISSIONS_MANAGE");
if (heldHere && auth.can("EMPLOYEE_PERMISSIONS_MANAGE")) { target.value = { id: heldHere.employeeId, mode: heldHere.mode }; dialogOpen.value = true; }

onMounted(() => load(1));
watch(() => [auth.token, auth.user?.maNhanVien, auth.sessionStatus], (next, prev) => {
  if (auth.sessionStatus === "unavailable" && auth.token === actor.token) return;
  if (next[0] !== prev[0] || next[1] !== prev[1]) {
    actor.token = auth.token; actor.id = auth.user?.maNhanVien;
    resetScope(); if (auth.token) load(1);
  }
});
onBeforeUnmount(() => { loadToken++; });
</script>
