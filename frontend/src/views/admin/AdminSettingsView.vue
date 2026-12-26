<template>
  <div class="space-y-6">
    <h2>Cài đặt</h2>
    <ActionFeedback :error="feedback.error" :message="feedback.message" />

    <LoadingState v-if="loading" />
    <ErrorState v-else-if="loadError" :message="loadError" :retryable="true" @retry="load" />
    <template v-else>
      <section class="panel space-y-3" aria-labelledby="rooms-heading">
        <h2 id="rooms-heading">Loại phòng Hotel</h2>
        <p class="muted text-sm">Giảm số phòng hoặc tắt loại phòng không ảnh hưởng booking đã đặt.</p>
        <EmptyState v-if="!rooms.length" title="Chưa có loại phòng." />
        <div v-else class="overflow-x-auto">
          <table class="w-full border-collapse text-left text-sm" aria-label="Danh sách loại phòng">
            <thead class="bg-app-subtle">
              <tr>
                <th scope="col" class="p-2">Tên phòng</th>
                <th scope="col" class="p-2">Giá mỗi đêm (VND)</th>
                <th scope="col" class="p-2">Số phòng</th>
                <th scope="col" class="p-2">Hoạt động</th>
                <th scope="col" class="p-2"><span class="sr-only">Thao tác</span></th>
              </tr>
            </thead>
            <tbody>
              <template v-for="room in rooms" :key="room.maLoaiPhong">
                <tr v-if="drafts[room.maLoaiPhong]" data-testid="room-row" class="border-t border-app-border align-top">
                  <td class="p-2">
                    <input v-model="drafts[room.maLoaiPhong].tenPhong" name="tenPhong" class="field w-full" maxlength="150" :aria-label="`Tên phòng ${room.tenPhong}`" :disabled="rowDisabled(room.maLoaiPhong)" :aria-invalid="errorOf(room.maLoaiPhong, 'tenPhong') ? 'true' : undefined" />
                  </td>
                  <td class="p-2">
                    <input v-model.number="drafts[room.maLoaiPhong].giaMoiDem" name="giaMoiDem" type="number" min="0" step="1000" class="field w-36" :aria-label="`Giá mỗi đêm ${room.tenPhong}`" :disabled="rowDisabled(room.maLoaiPhong)" :aria-invalid="errorOf(room.maLoaiPhong, 'giaMoiDem') ? 'true' : undefined" />
                  </td>
                  <td class="p-2">
                    <input v-model.number="drafts[room.maLoaiPhong].soLuongPhong" name="soLuongPhong" type="number" min="0" class="field w-24" :aria-label="`Số phòng ${room.tenPhong}`" :disabled="rowDisabled(room.maLoaiPhong)" :aria-invalid="errorOf(room.maLoaiPhong, 'soLuongPhong') ? 'true' : undefined" />
                  </td>
                  <td class="p-2">
                    <label class="flex items-center gap-2">
                      <input v-model="drafts[room.maLoaiPhong].dangHoatDong" name="dangHoatDong" type="checkbox" :disabled="rowDisabled(room.maLoaiPhong)" />
                      <StatusBadge domain="ActiveState" :value="room.dangHoatDong ? 'ACTIVE' : 'INACTIVE'" />
                    </label>
                  </td>
                  <td class="p-2">
                    <button v-if="lockedRoom === room.maLoaiPhong" type="button" class="btn-primary" :disabled="roomCmd.busy.value" @click="retryRoom">Thử lại</button>
                    <button v-else type="button" class="btn" :disabled="rowDisabled(room.maLoaiPhong)" @click="saveRoom(room)">Lưu</button>
                    <p v-if="roomHint(room)" role="status" class="muted mt-1 text-xs">{{ roomHint(room) }}</p>
                    <p v-for="msg in messagesOf(room.maLoaiPhong)" :key="msg" class="error mt-1 text-xs">{{ msg }}</p>
                  </td>
                </tr>
              </template>
            </tbody>
          </table>
        </div>
      </section>

      <section class="panel space-y-3" aria-labelledby="extension-heading" data-testid="extension-settings">
        <h2 id="extension-heading">Cấu hình mở rộng</h2>
        <p class="muted text-sm">Chỉ đọc trong phiên bản này.</p>
        <dl class="grid gap-2 sm:grid-cols-2">
          <div v-for="item in extensionItems" :key="item.key" class="rounded-xl border border-app-border p-3">
            <dt class="text-xs text-stone-600">{{ item.label }}</dt>
            <dd class="font-medium">{{ item.value }}</dd>
          </div>
        </dl>
      </section>
    </template>

    <!-- Mock-only tools: no backend exists, so live mode must not show a fake write path (spec §6.4). -->
    <template v-if="mockMode">
      <section class="panel space-y-4">
        <h2>Xác minh giấy tiêm chủng khi check-in (mock)</h2>
        <p class="muted">Mặc định không bắt buộc. Khách luôn đặt được khi chưa tải ảnh; khi bật, nhân viên phải kiểm tra ảnh hoặc giấy mang tới quầy trước tiếp nhận.</p>
        <form class="space-y-4" @submit.prevent="savePolicy">
          <label v-for="(label, type) in serviceTypes" :key="type" class="flex items-center gap-3">
            <input v-model="vaccinePolicy[type]" type="checkbox" />Yêu cầu xác minh với {{ label }}
          </label>
          <button class="btn-primary" :disabled="mockAction.busy.value">Lưu cấu hình vaccine</button>
        </form>
      </section>
      <section class="panel space-y-4">
        <div class="flex flex-wrap items-center justify-between gap-3">
          <h2>Hộp thư gửi lại mã (mock)</h2>
          <button class="btn" :disabled="mockAction.busy.value" @click="loadOutbox">Tải thư mô phỏng</button>
        </div>
        <p class="muted">Chỉ Admin xem. Không có thư nào được gửi SMTP thật.</p>
        <p v-if="!outbox.length" class="muted">Chưa tải thư hoặc chưa có yêu cầu phù hợp.</p>
        <article v-for="mail in outbox" :key="mail.id" class="rounded-xl border border-primary-100 p-3">
          <strong>{{ mail.to }}</strong><p class="mt-1 text-sm">{{ mail.trackingCodes.join(", ") }}</p>
        </article>
      </section>
      <ActionFeedback :error="mockAction.error.value" :busy="mockAction.busy.value" :message="mockAction.message.value" />
    </template>

    <ConfirmReasonDialog
      :visible="!!confirm"
      :title="confirm?.title"
      :description="confirm?.description"
      :reason-required="false"
      :busy="roomCmd.busy.value"
      :uncertain="roomCmd.uncertain.value"
      :error="confirmError"
      :confirm-label="roomCmd.uncertain.value ? 'Thử lại' : 'Xác nhận'"
      @confirm="runRoom(confirm.payload)"
      @cancel="confirm = null"
      @update:visible="(open) => { if (!open) confirm = null; }"
    />
  </div>
</template>

<script setup>
import { computed, onMounted, reactive, ref } from "vue";
import ActionFeedback from "@/components/shared/ActionFeedback.vue";
import ConfirmReasonDialog from "@/components/shared/ConfirmReasonDialog.vue";
import EmptyState from "@/components/shared/EmptyState.vue";
import ErrorState from "@/components/shared/ErrorState.vue";
import LoadingState from "@/components/shared/LoadingState.vue";
import StatusBadge from "@/components/shared/StatusBadge.vue";
import { useAction } from "@/composables/useAction";
import { useSpaCommand } from "@/composables/useSpaCommand";
import { adminConfigService } from "@/services/api/adminConfigService";
import { catalogService } from "@/services/api/catalogService";
import { IS_MOCK_ENABLED } from "@/services/api/httpClient";
import { staffService } from "@/services/api/staffService";

const mockMode = IS_MOCK_ENABLED;
const settings = ref(null);
const loading = ref(true);
const loadError = ref("");
const feedback = reactive({ error: "", message: "" });

const rooms = computed(() => settings.value?.loaiPhong ?? []);
const EXTENSION_LABELS = { otpEmail: "OTP qua email", cocHotel: "Đặt cọc Hotel", giuCho: "Giữ chỗ", phienBan: "Phiên bản" };
const extensionItems = computed(() => {
  const ext = settings.value?.extension ?? {};
  return Object.keys(EXTENSION_LABELS).map((key) => ({
    key,
    label: EXTENSION_LABELS[key],
    value: typeof ext[key] === "boolean" ? (ext[key] ? "Bật" : "Tắt") : ext[key] ?? "—",
  }));
});

async function load() {
  loading.value = true;
  loadError.value = "";
  try {
    await loadSettings();
  } catch (error) {
    loadError.value = error?.message || "Không tải được cài đặt.";
  } finally {
    loading.value = false;
  }
}

async function loadSettings() {
  const response = await adminConfigService.getCapacitySettings();
  settings.value = response.data;
  resetDrafts();
}

/* ---------- room types (E33) ---------- */
const drafts = reactive({});
const roomErrors = ref({});
const roomCmd = useSpaCommand();
const pendingRoom = ref(null);
const lockedRoom = computed(() => (roomCmd.uncertain.value ? pendingRoom.value?.id ?? null : null));
const rowDisabled = (id) => roomCmd.busy.value || lockedRoom.value !== null;
const errorOf = (id, field) => roomErrors.value[id]?.[field] || "";
const messagesOf = (id) => [...new Set(Object.values(roomErrors.value[id] ?? {}))];
const confirm = ref(null);
const confirmError = ref("");

function resetDrafts() {
  for (const key of Object.keys(drafts)) delete drafts[key];
  for (const room of rooms.value) {
    drafts[room.maLoaiPhong] = { tenPhong: room.tenPhong, giaMoiDem: room.giaMoiDem, soLuongPhong: room.soLuongPhong, dangHoatDong: room.dangHoatDong };
  }
}

function roomChanges(room) {
  const draft = drafts[room.maLoaiPhong];
  const changes = {};
  if (draft.tenPhong.trim() !== room.tenPhong) changes.tenPhong = draft.tenPhong.trim();
  if (draft.giaMoiDem !== room.giaMoiDem) changes.giaMoiDem = draft.giaMoiDem;
  if (draft.soLuongPhong !== room.soLuongPhong) changes.soLuongPhong = draft.soLuongPhong;
  if (draft.dangHoatDong !== room.dangHoatDong) changes.dangHoatDong = draft.dangHoatDong;
  return changes;
}

function roomHint(room) {
  if (pendingRoom.value?.id === room.maLoaiPhong) {
    return roomCmd.uncertain.value ? "Chưa rõ kết quả lưu." : "Đang lưu…";
  }
  const changes = roomChanges(room);
  if ("soLuongPhong" in changes) return `Chưa lưu. Đang áp dụng: ${room.soLuongPhong} phòng.`;
  return Object.keys(changes).length ? "Chưa lưu." : "";
}

function saveRoom(room) {
  feedback.error = "";
  feedback.message = "";
  const draft = drafts[room.maLoaiPhong];
  const errors = {};
  if (!draft.tenPhong.trim()) errors.tenPhong = "Nhập tên phòng.";
  if (typeof draft.giaMoiDem !== "number" || !Number.isFinite(draft.giaMoiDem) || draft.giaMoiDem < 0) errors.giaMoiDem = "Giá phải là số ≥ 0.";
  if (!Number.isInteger(draft.soLuongPhong) || draft.soLuongPhong < 0) errors.soLuongPhong = "Số phòng phải là số nguyên ≥ 0.";
  roomErrors.value = { ...roomErrors.value, [room.maLoaiPhong]: errors };
  if (Object.keys(errors).length) return;

  // PATCH: send only changed fields, never null (RoomPatchRequest rejects explicit null).
  const changes = roomChanges(room);
  if (!Object.keys(changes).length) {
    feedback.message = "Chưa có thay đổi nào để lưu.";
    return;
  }
  const payload = { id: room.maLoaiPhong, ...changes };
  const isReduction = draft.soLuongPhong < room.soLuongPhong || (room.dangHoatDong && !draft.dangHoatDong);
  if (isReduction) {
    confirmError.value = "";
    confirm.value = {
      title: `Giảm số phòng hoặc tắt ${room.tenPhong}`,
      description: "Khách sẽ không đặt mới được phần đã giảm. Booking đã đặt giữ nguyên.",
      payload,
    };
  } else {
    runRoom(payload);
  }
}

async function runRoom(payload) {
  pendingRoom.value = { id: payload.id, payload };
  confirmError.value = "";
  try {
    const response = await roomCmd.run(payload, ({ id, ...body }) => adminConfigService.patchRoomType(id, body));
    if (!response) return;
    confirm.value = null;
    pendingRoom.value = null;
    roomErrors.value = { ...roomErrors.value, [payload.id]: {} };
    feedback.message = response.message || "Đã lưu loại phòng.";
    await load();
  } catch (error) {
    const message = error?.message || "Không lưu được loại phòng.";
    if (roomCmd.uncertain.value) {
      if (confirm.value) confirmError.value = message;
      else roomErrors.value = { ...roomErrors.value, [payload.id]: { _: message } };
      return;
    }
    confirm.value = null;
    pendingRoom.value = null;
    const mapped = {};
    for (const item of error?.errors ?? []) mapped[item.field || "_"] = item.message;
    if (!Object.keys(mapped).length) mapped._ = message;
    roomErrors.value = { ...roomErrors.value, [payload.id]: mapped };
  }
}

function retryRoom() {
  if (pendingRoom.value) runRoom(pendingRoom.value.payload);
}

/* ---------- mock-only tools ---------- */
const mockAction = useAction();
const serviceTypes = { SPA: "Spa", HOTEL: "Hotel", COMBO_SPA_HOTEL: "Spa + Hotel" };
const vaccinePolicy = reactive({ SPA: false, HOTEL: false, COMBO_SPA_HOTEL: false });
const outbox = ref([]);

async function loadPolicy() {
  await mockAction.perform(async () => {
    const data = (await catalogService.catalog({})).data;
    Object.assign(vaccinePolicy, data?.vaccinePolicy || {});
  });
}
async function savePolicy() {
  await mockAction.perform(async () => {
    await staffService.updateVaccinePolicy({ policy: { ...vaccinePolicy } });
  }, "Đã lưu cấu hình xác minh tại check-in.");
}
async function loadOutbox() {
  await mockAction.perform(async () => {
    outbox.value = (await staffService.getMailOutbox()).data.slice().reverse();
  });
}

onMounted(() => {
  load();
  if (mockMode) loadPolicy();
});
</script>
