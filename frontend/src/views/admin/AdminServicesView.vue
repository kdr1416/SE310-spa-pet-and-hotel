<template>
  <section class="space-y-4" :aria-busy="loading">
    <h2>Dịch vụ &amp; combo</h2>

    <div role="tablist" aria-label="Cấu hình dịch vụ" class="flex flex-wrap gap-2">
      <button
        v-for="item in TABS"
        :id="`tab-${item.key}`"
        :key="item.key"
        type="button"
        role="tab"
        :aria-selected="tab === item.key ? 'true' : 'false'"
        :aria-controls="`panel-${item.key}`"
        :class="tab === item.key ? 'btn-primary' : 'btn'"
        @click="selectTab(item.key)"
      >
        {{ item.label }}
      </button>
    </div>

    <ActionFeedback :error="feedback.error" :message="feedback.message" />

    <LoadingState v-if="loading" />
    <ErrorState v-else-if="loadError" :message="loadError" :retryable="true" @retry="load" />

    <div v-else-if="tab === 'services'" id="panel-services" role="tabpanel" aria-labelledby="tab-services" class="space-y-4">
      <div class="flex flex-wrap items-center justify-between gap-3">
        <select v-model="filter" class="field" aria-label="Lọc trạng thái">
          <option value="all">Tất cả</option>
          <option value="active">Đang bán</option>
          <option value="inactive">Đã tắt</option>
        </select>
        <div class="flex gap-2">
          <button type="button" class="btn" :disabled="formLocked" @click="load({ quiet: true })">Tải lại</button>
          <button type="button" class="btn-primary" :disabled="formLocked" @click="openForm('service', null)">+ Thêm dịch vụ</button>
        </div>
      </div>

      <ServiceForm
        v-if="editing?.kind === 'service'"
        :key="editing.key"
        :service="editing.item"
        :busy="formCmd.busy.value"
        :locked="formCmd.uncertain.value"
        :errors="fieldErrors"
        @submit="submitService"
        @retry="retryForm"
        @cancel="closeForm"
      />

      <EmptyState v-if="!visibleServices.length" title="Không có dịch vụ phù hợp bộ lọc." />
      <div v-else class="panel overflow-x-auto">
        <table class="w-full border-collapse text-left text-sm" aria-label="Danh sách dịch vụ">
          <thead class="bg-app-subtle">
            <tr>
              <th scope="col" class="p-3">Dịch vụ</th>
              <th scope="col" class="p-3">Loại</th>
              <th scope="col" class="p-3 text-right">Thời lượng</th>
              <th scope="col" class="p-3">Giá S / M / L / XL</th>
              <th scope="col" class="p-3">Trạng thái</th>
              <th scope="col" class="p-3"><span class="sr-only">Thao tác</span></th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="item in visibleServices" :key="item.maDichVu" data-testid="service-row" class="border-t border-app-border">
              <th scope="row" class="p-3 font-medium">{{ item.tenDichVu }}</th>
              <td class="p-3">{{ ENUM_BADGES.ServiceType[item.loaiDichVu]?.label ?? item.loaiDichVu }}</td>
              <td class="p-3 text-right tabular-nums">{{ item.thoiLuongPhut }} phút</td>
              <td class="p-3 tabular-nums">{{ priceList(item.bangGia) }}</td>
              <td class="p-3"><StatusBadge domain="ActiveState" :value="item.dangHoatDong ? 'ACTIVE' : 'INACTIVE'" /></td>
              <td class="p-3">
                <div class="flex justify-end gap-2">
                  <button type="button" class="btn" :disabled="formLocked" @click="openForm('service', item)">Sửa</button>
                  <button
                    type="button"
                    class="btn"
                    :disabled="toggleDisabled('service', item.maDichVu)"
                    @click="requestToggle('service', item)"
                  >
                    {{ toggleLabel('service', item.maDichVu, item.dangHoatDong) }}
                  </button>
                </div>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>

    <div v-else-if="tab === 'combos'" id="panel-combos" role="tabpanel" aria-labelledby="tab-combos" class="space-y-4">
      <div class="flex flex-wrap items-center justify-between gap-3">
        <select v-model="filter" class="field" aria-label="Lọc trạng thái combo">
          <option value="all">Tất cả</option>
          <option value="active">Đang bán</option>
          <option value="inactive">Đã tắt</option>
        </select>
        <div class="flex gap-2">
          <button type="button" class="btn" :disabled="formLocked" @click="load({ quiet: true })">Tải lại</button>
          <button type="button" class="btn-primary" :disabled="formLocked" @click="openForm('combo', null)">+ Thêm combo</button>
        </div>
      </div>

      <ComboForm
        v-if="editing?.kind === 'combo'"
        :key="editing.key"
        :combo="editing.item"
        :services="services"
        :busy="formCmd.busy.value"
        :locked="formCmd.uncertain.value"
        :errors="fieldErrors"
        @submit="submitCombo"
        @retry="retryForm"
        @cancel="closeForm"
      />

      <EmptyState v-if="!visibleCombos.length" title="Không có combo phù hợp bộ lọc." />
      <div v-else class="panel overflow-x-auto">
        <table class="w-full border-collapse text-left text-sm" aria-label="Danh sách combo">
          <thead class="bg-app-subtle">
            <tr>
              <th scope="col" class="p-3">Combo</th>
              <th scope="col" class="p-3">Dịch vụ</th>
              <th scope="col" class="p-3">Giá S / M / L / XL</th>
              <th scope="col" class="p-3">Trạng thái</th>
              <th scope="col" class="p-3"><span class="sr-only">Thao tác</span></th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="item in visibleCombos" :key="item.maCombo" data-testid="combo-row" class="border-t border-app-border">
              <th scope="row" class="p-3 font-medium">{{ item.tenCombo }}</th>
              <td class="p-3">
                {{ item.thanhPhan.map((s) => s.tenDichVu).join(", ") }}
                <span v-if="hasInactiveComponent(item)" class="ml-1 inline-flex rounded-full border border-amber-300 bg-amber-50 px-2 text-xs text-amber-900">
                  Có dịch vụ đã tắt
                </span>
              </td>
              <td class="p-3 tabular-nums">{{ priceList(item.bangGia) }}</td>
              <td class="p-3"><StatusBadge domain="ActiveState" :value="item.dangHoatDong ? 'ACTIVE' : 'INACTIVE'" /></td>
              <td class="p-3">
                <div class="flex justify-end gap-2">
                  <button type="button" class="btn" :disabled="formLocked" @click="openForm('combo', item)">Sửa</button>
                  <button type="button" class="btn" :disabled="toggleDisabled('combo', item.maCombo)" @click="requestToggle('combo', item)">
                    {{ toggleLabel('combo', item.maCombo, item.dangHoatDong) }}
                  </button>
                </div>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>

    <div v-else id="panel-bands" role="tabpanel" aria-labelledby="tab-bands" class="space-y-4">
      <WeightBandsForm
        :key="bandsKey"
        :bands="catalog?.khoangSize ?? []"
        :busy="bandsCmd.busy.value"
        :locked="bandsCmd.uncertain.value"
        :errors="bandsErrors"
        @submit="submitBands"
        @retry="retryBands"
      />
    </div>

    <ConfirmReasonDialog
      :visible="!!toggleTarget"
      :title="toggleTitle"
      description="Mục đã tắt không hiện cho khách đặt mới. Booking đã đặt không bị ảnh hưởng."
      :reason-required="false"
      :busy="toggleCmd.busy.value"
      :uncertain="toggleCmd.uncertain.value"
      :error="toggleError"
      :confirm-label="toggleCmd.uncertain.value ? 'Thử lại' : 'Tắt'"
      @confirm="confirmDeactivate"
      @cancel="toggleTarget = null"
      @update:visible="(open) => { if (!open) toggleTarget = null; }"
    />
  </section>
</template>

<script setup>
import { computed, onMounted, reactive, ref } from "vue";
import ComboForm from "@/components/admin/ComboForm.vue";
import ServiceForm from "@/components/admin/ServiceForm.vue";
import WeightBandsForm from "@/components/admin/WeightBandsForm.vue";
import ActionFeedback from "@/components/shared/ActionFeedback.vue";
import ConfirmReasonDialog from "@/components/shared/ConfirmReasonDialog.vue";
import EmptyState from "@/components/shared/EmptyState.vue";
import ErrorState from "@/components/shared/ErrorState.vue";
import LoadingState from "@/components/shared/LoadingState.vue";
import StatusBadge from "@/components/shared/StatusBadge.vue";
import { useSpaCommand } from "@/composables/useSpaCommand";
import { adminConfigService } from "@/services/api/adminConfigService";
import { ENUM_BADGES, formatCurrency } from "@/utils/formatters";

const TABS = [
  { key: "services", label: "Dịch vụ" },
  { key: "combos", label: "Combo" },
  { key: "bands", label: "Khoảng cân nặng" },
];
const SIZES = ["S", "M", "L", "XL"];

const catalog = ref(null);
const loading = ref(true);
const loadError = ref("");
const tab = ref("services");
const filter = ref("all");
const editing = ref(null);
const fieldErrors = ref({});
const feedback = reactive({ error: "", message: "" });

// One command per surface: the service/combo form, the weight-bands form and the row
// toggle. Each keeps its requestId across a retry while the outcome is uncertain
// (useSpaCommand), so a retry on one surface can never resend another surface's request.
const formCmd = useSpaCommand();
const bandsCmd = useSpaCommand();
const toggleCmd = useSpaCommand();
let lastForm = null;
let lastBands = null;
const bandsErrors = ref({});
const toggleTarget = ref(null);
const toggleError = ref("");
const pendingToggle = ref(null);
const bandsKey = ref(0);

const formLocked = computed(() => formCmd.busy.value || formCmd.uncertain.value);
const services = computed(() => catalog.value?.dichVu ?? []);
const matchesFilter = (item) => filter.value === "all" || (filter.value === "active") === item.dangHoatDong;
const visibleServices = computed(() => services.value.filter(matchesFilter));
const visibleCombos = computed(() => (catalog.value?.combo ?? []).filter(matchesFilter));

const priceList = (bangGia) =>
  SIZES.map((size) => formatCurrency(bangGia.find((p) => p.maSize === size)?.donGia ?? 0)).join(" / ");

async function load({ quiet = false } = {}) {
  if (!quiet) loading.value = true;
  loadError.value = "";
  try {
    const response = await adminConfigService.getCatalog();
    catalog.value = response.data;
  } catch (error) {
    loadError.value = error?.message || "Không tải được catalog.";
  } finally {
    loading.value = false;
  }
}

function selectTab(key) {
  tab.value = key;
  feedback.error = "";
  feedback.message = "";
}

function openForm(kind, item) {
  if (formLocked.value) return;
  fieldErrors.value = {};
  feedback.error = "";
  feedback.message = "";
  editing.value = { kind, item, key: `${kind}-${item ? "edit" : "new"}-${Date.now()}` };
}

function closeForm() {
  if (formCmd.busy.value) return;
  // Abandoning an uncertain command: the reload shows whether it was applied.
  const wasUncertain = formCmd.uncertain.value;
  formCmd.reset();
  editing.value = null;
  fieldErrors.value = {};
  if (wasUncertain) load({ quiet: true });
}

// Fields each form shows inline. A server error on any other field goes to general
// feedback, so a failed save is never silent.
const SHOWN_FIELDS = {
  serviceCreate: ["tenDichVu", "loaiDichVu", "thoiLuongPhut", "bangGia", "moTa"],
  serviceEdit: ["tenDichVu", "thoiLuongPhut", "bangGia", "moTa"],
  combo: ["tenCombo", "maDichVu", "bangGia", "moTa"],
  bands: ["khoangSize"],
};

function splitErrors(error, shown) {
  const mapped = {};
  const general = [];
  for (const item of error?.errors ?? []) {
    if (item.field && shown.includes(item.field)) mapped[item.field] = item.message;
    else general.push(item.message);
  }
  const message = general.join(" ") || (Object.keys(mapped).length ? "" : error?.message || "Không lưu được thay đổi.");
  return { mapped, message };
}

async function runForm(fields, send, shown) {
  lastForm = { fields, send, shown };
  fieldErrors.value = {};
  feedback.error = "";
  feedback.message = "";
  try {
    const response = await formCmd.run(fields, send);
    if (!response) return;
    editing.value = null;
    feedback.message = response.message || "Đã lưu.";
    await load({ quiet: true });
  } catch (error) {
    const { mapped, message } = splitErrors(error, shown);
    fieldErrors.value = mapped;
    feedback.error = message;
  }
}

function retryForm() {
  if (lastForm) runForm(lastForm.fields, lastForm.send, lastForm.shown);
}

async function runBands(fields) {
  lastBands = fields;
  bandsErrors.value = {};
  feedback.error = "";
  feedback.message = "";
  try {
    const response = await bandsCmd.run(fields, (body) => adminConfigService.putWeightBands(body));
    if (!response) return;
    feedback.message = response.message || "Đã lưu.";
    await load({ quiet: true });
    bandsKey.value++;
  } catch (error) {
    const { mapped, message } = splitErrors(error, SHOWN_FIELDS.bands);
    bandsErrors.value = mapped;
    feedback.error = message;
  }
}

function retryBands() {
  if (lastBands) runBands(lastBands);
}

function submitService(fields) {
  const item = editing.value?.item;
  if (item) runForm({ id: item.maDichVu, ...fields }, ({ id, ...body }) => adminConfigService.patchService(id, body), SHOWN_FIELDS.serviceEdit);
  else runForm(fields, (body) => adminConfigService.createService(body), SHOWN_FIELDS.serviceCreate);
}

const TOGGLE = {
  service: { id: (item) => item.maDichVu, name: (item) => item.tenDichVu, patch: (id, body) => adminConfigService.patchService(id, body) },
  combo: { id: (item) => item.maCombo, name: (item) => item.tenCombo, patch: (id, body) => adminConfigService.patchCombo(id, body) },
};
const toggleTitle = computed(() => {
  const target = toggleTarget.value;
  if (!target) return "";
  return `Tắt ${target.kind === "combo" ? "combo" : "dịch vụ"} ${TOGGLE[target.kind].name(target.item)}`;
});

function toggleLabel(kind, id, active) {
  if (toggleCmd.uncertain.value && pendingToggle.value === `${kind}:${id}`) return "Thử lại";
  return active ? "Tắt" : "Bật lại";
}

function toggleDisabled(kind, id) {
  return toggleCmd.busy.value || (toggleCmd.uncertain.value && pendingToggle.value !== `${kind}:${id}`);
}

async function runToggle(kind, item, dangHoatDong) {
  const config = TOGGLE[kind];
  pendingToggle.value = `${kind}:${config.id(item)}`;
  toggleError.value = "";
  feedback.error = "";
  feedback.message = "";
  try {
    const response = await toggleCmd.run(
      { kind, id: config.id(item), dangHoatDong },
      ({ kind: _kind, id, ...body }) => config.patch(id, body),
    );
    if (!response) return;
    toggleTarget.value = null;
    pendingToggle.value = null;
    feedback.message = response.message || "Đã cập nhật trạng thái.";
    await load({ quiet: true });
  } catch (error) {
    const message = error?.message || "Không cập nhật được trạng thái.";
    if (toggleCmd.uncertain.value && toggleTarget.value) {
      // Outcome unknown: keep the dialog so the same request can be retried.
      toggleError.value = message;
      return;
    }
    if (!toggleCmd.uncertain.value) pendingToggle.value = null;
    toggleTarget.value = null;
    // Uncertain without a dialog (reactivate): the other rows stay locked, so say which row to retry.
    feedback.error = toggleCmd.uncertain.value
      ? `${message} Chưa rõ kết quả cho ${config.name(item)}: bấm "Thử lại" ở dòng đó.`
      : message;
  }
}

function requestToggle(kind, item) {
  if (item.dangHoatDong) {
    toggleError.value = "";
    toggleTarget.value = { kind, item };
  } else {
    runToggle(kind, item, true);
  }
}

function confirmDeactivate() {
  // The dialog's reason is optional and is not part of the PATCH body (spec §6.2).
  if (toggleTarget.value) runToggle(toggleTarget.value.kind, toggleTarget.value.item, false);
}

function hasInactiveComponent(combo) {
  return combo.thanhPhan.some((part) => !services.value.find((s) => s.maDichVu === part.maDichVu)?.dangHoatDong);
}

function submitCombo(fields) {
  const item = editing.value?.item;
  if (item) runForm({ id: item.maCombo, ...fields }, ({ id, ...body }) => adminConfigService.patchCombo(id, body), SHOWN_FIELDS.combo);
  else runForm(fields, (body) => adminConfigService.createCombo(body), SHOWN_FIELDS.combo);
}

function submitBands(fields) {
  runBands(fields);
}

onMounted(load);
</script>
