<template>
  <div class="space-y-5" :aria-busy="loading || actionBusy || logBusy || itemBusy">
    <div class="flex flex-wrap items-end justify-between gap-3">
      <div>
        <h2 class="font-heading text-xl font-black text-slate-900">Công việc chăm sóc</h2>
        <p class="muted text-sm">Theo dõi tiến độ chăm sóc thú cưng theo từng trạng thái và ca làm việc.</p>
      </div>
      <div class="flex flex-wrap items-center gap-2.5">
        <label class="label !mb-0 flex items-center gap-2">
          <span class="text-xs">Trạng thái:</span>
          <select
            :value="store.careQuery.trangThai ?? ''"
            class="field !h-11 !py-0 text-xs"
            :disabled="locked"
            @change="load({ trangThai: $event.target.value || undefined })"
          >
            <option value="">Tất cả đang phục vụ</option>
            <option
              v-for="state in ['WAITING', 'IN_PROGRESS', 'PAUSED', 'READY']"
              :key="state"
              :value="state"
            >
              {{ formatEnumLabel("PetCareState", state) }}
            </option>
          </select>
        </label>
        <button type="button" class="btn !py-1.5 text-xs" :disabled="loading || locked" @click="load()">
          Tải lại
        </button>
      </div>
    </div>

    <ErrorState
      v-if="error"
      ref="errorSummary"
      :message="error"
      :retryable="true"
      @retry="load()"
    />
    <p
      v-if="message"
      role="status"
      class="rounded-xl border border-emerald-200 bg-emerald-50 px-3.5 py-2 text-sm font-medium text-emerald-900"
    >
      {{ message }}
    </p>

    <!-- Thanh phân trang -->
    <div class="flex flex-wrap items-center justify-between gap-2 text-xs text-stone-600">
      <p role="status" class="font-medium">
        Tổng <strong>{{ store.carePage.tongSo }}</strong> công việc · Trang {{ store.carePage.trang }}
      </p>
      <div class="flex items-center gap-2">
        <button
          type="button"
          class="btn !py-1 !px-2.5 text-xs"
          :disabled="loading || locked || store.carePage.trang <= 1"
          @click="load({ trang: store.carePage.trang - 1 })"
        >
          Trang trước
        </button>
        <button
          type="button"
          class="btn !py-1 !px-2.5 text-xs"
          :disabled="loading || locked || store.carePage.trang * store.carePage.kichThuocTrang >= store.carePage.tongSo"
          @click="load({ trang: store.carePage.trang + 1 })"
        >
          Trang sau
        </button>
      </div>
    </div>

    <LoadingState v-if="loading && !store.careTasks.length" message="Đang tải danh sách công việc chăm sóc…" />

    <CareBoard
      v-else
      :pets="store.careTasks"
      :selected-pet-id="selected?.maChiTietDon ?? null"
      :locked="locked"
      :is-admin="auth.isAdmin"
      :current-user-id="auth.currentUser?.maNhanVien ?? auth.currentUser?.id ?? null"
      @select="select"
    />

    <!-- Khung chi tiết thú cưng được chọn -->
    <section
      v-if="selected"
      class="panel space-y-5 border-2 border-primary-200"
      aria-labelledby="care-selected"
    >
      <div class="flex flex-wrap items-start justify-between gap-3 border-b border-stone-200 pb-3">
        <div class="space-y-1">
          <div class="flex flex-wrap items-center gap-2">
            <h2 id="care-selected" class="font-heading text-lg font-black text-slate-900">
              {{ selected.tenThuCung }}
            </h2>
            <StatusBadge domain="PetCareState" :value="selected.trangThai" />
          </div>
          <div class="flex flex-wrap items-center gap-3 text-xs text-stone-500">
            <span v-if="selected.canNangChot">Cân chốt: <strong>{{ selected.canNangChot }} kg</strong></span>
            <span v-if="selected.tenLoaiPhong">Phòng: <strong>{{ selected.tenLoaiPhong }}</strong></span>
            <span v-if="selected.ngayTraHotel" data-testid="care-selected-checkout">
              Ngày trả phòng: <strong>{{ dateLabel(selected.ngayTraHotel) }}</strong>
            </span>
            <span v-if="selected.tinhTrangLong?.length">
              Lông: <strong>{{ selected.tinhTrangLong.join(", ") }}</strong>
            </span>
          </div>
          <div class="flex flex-wrap gap-2 pt-1 text-xs">
            <span data-testid="care-selected-allergy" class="rounded-lg border border-amber-200 bg-amber-50 px-2 py-1 text-amber-900">
              <strong>Dị ứng:</strong> {{ selected.ghiChuDiUng?.trim() || "Chưa ghi nhận" }}
            </span>
            <span v-if="selectedHealthNote" data-testid="care-selected-health" class="rounded-lg border border-rose-200 bg-rose-50 px-2 py-1 text-rose-900">
              <strong>Sức khỏe lúc nhận:</strong> {{ selectedHealthNote }}
            </span>
          </div>
        </div>
        <button type="button" class="btn !py-1.5 text-xs" :disabled="locked" @click="selected = null">
          Đóng
        </button>
      </div>

      <p
        v-if="actionUncertain || logUncertain || itemUncertain"
        role="status"
        class="rounded-xl border border-amber-200 bg-amber-50 px-3 py-2 text-xs font-medium text-amber-900"
      >
        Chưa rõ kết quả từ máy chủ. Thử lại cùng yêu cầu để tránh ghi trùng.
      </p>

      <!-- Danh sách dịch vụ & thành phần Combo -->
      <div v-if="selected.dichVu?.length" class="space-y-3">
        <h3 class="text-sm font-bold text-slate-800">Danh sách dịch vụ & thành phần Combo</h3>
        <article
          v-for="svc in selected.dichVu"
          :key="svc.maDichVuTrongDon"
          class="rounded-xl border border-primary-100 bg-stone-50/50 p-3 space-y-2"
        >
          <div class="flex flex-wrap items-center justify-between gap-2">
            <div class="flex flex-wrap items-center gap-2">
              <strong class="text-sm text-slate-900">{{ svc.tenDichVu }}</strong>
              <span v-if="svc.ngay || svc.tenCa" class="text-xs text-stone-500">
                ({{ [svc.ngay, svc.tenCa].filter(Boolean).join(" · ") }})
              </span>
              <StatusBadge domain="OrderServiceState" :value="svc.trangThai" />
            </div>
            <button
              v-if="auth.can('CARE_UPDATE') && !svc.thanhPhan?.length && svc.trangThai === 'CHO_THUC_HIEN' && selected.trangThai === 'IN_PROGRESS'"
              type="button"
              class="btn text-xs"
              :data-testid="`complete-extra-${svc.maDichVuTrongDon}`"
              :disabled="isItemButtonDisabled(`extra:${svc.maDichVuTrongDon}`)"
              @click="completeExtra(svc)"
            >
              {{ itemUncertain && uncertainItemKey === `extra:${svc.maDichVuTrongDon}` ? "Thử lại hoàn tất dịch vụ" : "Hoàn tất dịch vụ" }}
            </button>
          </div>
          <ul v-if="svc.thanhPhan?.length" class="space-y-1.5 border-t border-stone-200 pt-2 text-sm">
            <li
              v-for="comp in svc.thanhPhan"
              :key="comp.maThanhPhan"
              class="flex flex-wrap items-center justify-between gap-2"
            >
              <div class="flex items-center gap-2">
                <span>{{ comp.tenDichVu }}</span>
                <StatusBadge domain="OrderServiceState" :value="comp.trangThai" />
              </div>
              <button
                v-if="auth.can('CARE_UPDATE') && comp.trangThai === 'CHO_THUC_HIEN' && selected.trangThai === 'IN_PROGRESS'"
                type="button"
                class="btn text-xs"
                :data-testid="`complete-comp-${comp.maThanhPhan}`"
                :disabled="isItemButtonDisabled(`comp:${svc.maDichVuTrongDon}:${comp.maThanhPhan}`)"
                @click="completeComponent(svc, comp)"
              >
                {{ itemUncertain && uncertainItemKey === `comp:${svc.maDichVuTrongDon}:${comp.maThanhPhan}` ? "Thử lại hoàn tất bước" : "Hoàn tất bước" }}
              </button>
            </li>
          </ul>
        </article>
      </div>

      <!-- Form chuyển trạng thái -->
      <form
        v-if="auth.can('CARE_UPDATE') && actions.length"
        data-testid="action-form"
        class="space-y-3 rounded-xl border border-stone-200 bg-white p-4"
        @submit.prevent="perform"
      >
        <fieldset :disabled="locked" class="grid gap-3 sm:grid-cols-2">
          <legend class="text-sm font-bold text-slate-800">Cập nhật trạng thái chăm sóc</legend>
          <label class="label">
            Hành động
            <select v-model="action" data-testid="action" class="field">
              <option
                v-for="value in actions"
                :key="value"
                :value="value"
                :disabled="value === 'READY' && !canMarkReady"
              >
                {{ actionLabel(value) }}
              </option>
            </select>
          </label>
          <label class="label">
            Ghi chú / lý do tạm dừng
            <textarea v-model="note" class="field" maxlength="2000" :required="action === 'PAUSE'" />
          </label>
          <label v-if="action === 'READY'" class="label">
            Ảnh thành phẩm (bắt buộc nếu chưa có ngoại lệ ảnh)
            <input ref="readyPhotoInput" type="file" accept="image/jpeg,image/png,image/webp" @change="setPhoto($event, false)" />
          </label>
          <label v-if="action === 'READY'" class="label">
            Mã ngoại lệ ảnh Admin duyệt (nếu không có ảnh)
            <input
              v-model.number="photoExceptionId"
              data-testid="photo-exception-id"
              type="number"
              min="1"
              step="1"
              class="field"
              placeholder="VD: 123"
            />
          </label>
        </fieldset>
        <p
          v-if="!canMarkReady && selected.trangThai === 'IN_PROGRESS'"
          class="muted text-xs"
          data-testid="ready-blocked-hint"
        >
          Hoàn tất tất cả thành phần Combo và dịch vụ phát sinh trước khi chuyển sang sẵn sàng bàn giao.
        </p>
        <button
          class="btn-primary"
          :disabled="actionBusy || logBusy || logUncertain || itemBusy || itemUncertain || (action === 'READY' && !canMarkReady)"
        >
          {{ actionUncertain ? "Thử lại yêu cầu" : "Xác nhận hành động" }}
        </button>
      </form>

      <!-- Form thêm nhật ký & xác nhận đón sớm (E18) -->
      <form
        v-if="auth.can('PHOTO_UPLOAD')"
        data-testid="log-form"
        class="space-y-3 rounded-xl border border-stone-200 bg-white p-4"
        @submit.prevent="addLog"
      >
        <fieldset :disabled="locked" class="grid gap-3 sm:grid-cols-2">
          <legend class="text-sm font-bold text-slate-800">Thêm nhật ký chăm sóc</legend>
          <label class="label">
            Ghi chú
            <textarea v-model="logNote" data-testid="log-note" class="field" maxlength="2000" />
          </label>
          <label class="label">
            Ảnh nhật ký
            <input ref="logPhotoInput" data-testid="log-photo-input" type="file" accept="image/jpeg,image/png,image/webp" @change="setPhoto($event, true)" />
          </label>
          <label
            v-if="auth.can('CARE_UPDATE') && selected.trangThai === 'IN_PROGRESS' && selected.maLoaiPhong != null"
            class="flex items-start gap-2 sm:col-span-2 text-sm"
          >
            <input v-model="earlyProof" data-testid="early-proof-toggle" type="checkbox" />
            <span>Xác nhận hoàn tất sớm (để quầy chốt đón sớm)</span>
          </label>
          <template v-if="earlyProof">
            <div class="space-y-1 sm:col-span-2">
              <p class="text-xs font-medium text-stone-700">Chọn các buổi lẻ gốc đã làm (có thể để trống):</p>
              <label
                v-for="svc in pendingSingleServices"
                :key="svc.maDichVuTrongDon"
                class="flex items-center gap-2 text-sm"
              >
                <input
                  v-model="doneServiceIds"
                  type="checkbox"
                  :value="svc.maDichVuTrongDon"
                  :data-testid="`early-done-${svc.maDichVuTrongDon}`"
                />
                <span>
                  {{ svc.tenDichVu }}
                  <span v-if="svc.ngay || svc.tenCa" class="text-xs text-stone-500">
                    ({{ [svc.ngay ? dateLabel(svc.ngay) : "", svc.tenCa].filter(Boolean).join(" · ") }})
                  </span>
                </span>
              </label>
            </div>
            <label class="label sm:col-span-2">
              Mã miễn ảnh Admin duyệt (nếu không có ảnh mới)
              <input
                v-model.number="earlyPhotoExceptionId"
                data-testid="early-photo-exception-id"
                type="number"
                min="1"
                step="1"
                class="field"
                placeholder="VD: 61"
              />
            </label>
          </template>
        </fieldset>
        <button class="btn" :disabled="actionBusy || logBusy || actionUncertain || itemBusy || itemUncertain">
          {{ logUncertain ? "Thử lại nhật ký" : (earlyProof ? "Gửi xác nhận đón sớm" : "Lưu nhật ký") }}
        </button>
      </form>

      <!-- Lịch sử nhật ký -->
      <div v-if="selected.nhatKy?.length" class="space-y-2">
        <h3 class="text-sm font-bold text-slate-800">Nhật ký đã ghi nhận</h3>
        <article
          v-for="log in selected.nhatKy"
          :key="log.maNhatKy"
          class="rounded-xl border border-stone-200 bg-stone-50 p-3 space-y-2 text-xs"
        >
          <p class="flex flex-wrap items-center gap-2 text-slate-800">
            <span
              v-if="log.loaiNhatKy === 'CARE_EARLY_PROOF'"
              data-testid="early-proof-badge"
              class="rounded-full border border-emerald-200 bg-emerald-50 px-2 py-0.5 text-[10px] font-bold uppercase tracking-wide text-emerald-800"
            >
              Bằng chứng đón sớm
            </span>
            <strong>{{ log.ghiChu || (log.loaiNhatKy === 'CARE_EARLY_PROOF' ? 'Chứng từ hoàn tất sớm' : 'Cập nhật hình ảnh') }}</strong>
            <span class="text-stone-500"> · {{ formatDateTime(log.ghiNhanAt) }}</span>
          </p>
          <div v-if="log.anhUrl" class="h-48">
            <StoredPhoto :blob="log.anhUrl" alt="Ảnh nhật ký chăm sóc" />
          </div>
        </article>
      </div>
    </section>
  </div>
</template>

<script setup>
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from "vue";
import { useWorkspaceStore } from "@/stores/workspace";
import { useAuthStore } from "@/stores/auth";
import { bookingService } from "@/services/api/bookingService";
import { useSpaCommand } from "@/composables/useSpaCommand";
import { validateImage } from "@/utils/bookingRules";
import { dateLabel } from "@/utils/dates";
import { formatDateTime, formatEnumLabel } from "@/utils/formatters";
import CareBoard from "@/components/care/CareBoard.vue";
import ErrorState from "@/components/shared/ErrorState.vue";
import LoadingState from "@/components/shared/LoadingState.vue";
import StatusBadge from "@/components/shared/StatusBadge.vue";
import StoredPhoto from "@/components/shared/StoredPhoto.vue";

const store = useWorkspaceStore();
const auth = useAuthStore();

const selected = ref(null);
const loading = ref(false);
const error = ref("");
const errors = ref([]);
const errorSummary = ref(null);
const message = ref("");

const action = ref("");
const note = ref("");
const photo = ref(null);
const readyPhotoInput = ref(null);
const photoExceptionId = ref(null);
const logNote = ref("");
const logPhoto = ref(null);
const logPhotoInput = ref(null);
const earlyProof = ref(false);
const doneServiceIds = ref([]);
const earlyPhotoExceptionId = ref(null);
const uncertainItemKey = ref(null);

const actionCommand = useSpaCommand();
const logCommand = useSpaCommand();
const itemCommand = useSpaCommand();
const { busy: actionBusy, uncertain: actionUncertain } = actionCommand;
const { busy: logBusy, uncertain: logUncertain } = logCommand;
const { busy: itemBusy, uncertain: itemUncertain } = itemCommand;

function clearSelectedContext() {
  selected.value = null;
  uncertainItemKey.value = null;
  actionCommand.reset();
  logCommand.reset();
  itemCommand.reset();
  action.value = "";
  note.value = "";
  photo.value = null;
  if (readyPhotoInput.value) readyPhotoInput.value.value = "";
  photoExceptionId.value = null;
  logNote.value = "";
  logPhoto.value = null;
  if (logPhotoInput.value) logPhotoInput.value.value = "";
  earlyProof.value = false;
  doneServiceIds.value = [];
  earlyPhotoExceptionId.value = null;
}

watch(
  () => store.scopeEpoch,
  () => {
    clearSelectedContext();
    message.value = "";
    error.value = "";
  },
  { flush: "sync" },
);

const locked = computed(
  () =>
    actionBusy.value ||
    logBusy.value ||
    itemBusy.value ||
    actionUncertain.value ||
    logUncertain.value ||
    itemUncertain.value,
);

function isItemButtonDisabled(key) {
  if (actionBusy.value || logBusy.value || itemBusy.value) return true;
  if (actionUncertain.value || logUncertain.value) return true;
  if (itemUncertain.value) return uncertainItemKey.value !== key;
  return false;
}

const actions = computed(
  () => ({ WAITING: ["START"], PAUSED: ["RESUME"], IN_PROGRESS: ["PAUSE", "READY"] }[selected.value?.trangThai] ?? []),
);

const selectedHealthNote = computed(
  () =>
    selected.value?.ghiChuSucKhoe?.trim() ||
    selected.value?.nhatKy?.find((log) => log.loaiNhatKy === "CHECK_IN")?.ghiChu?.trim() ||
    "",
);

const pendingSingleServices = computed(() =>
  (selected.value?.dichVu ?? []).filter(
    (svc) => !svc.thanhPhan?.length && svc.trangThai === "CHO_THUC_HIEN" && svc.laPhatSinh !== true,
  ),
);

const canMarkReady = computed(() => {
  const services = selected.value?.dichVu ?? [];
  for (const svc of services) {
    if (Array.isArray(svc.thanhPhan) && svc.thanhPhan.length > 0) {
      if (svc.thanhPhan.some((c) => c.trangThai !== "HOAN_TAT" && c.trangThai !== "HUY")) return false;
    } else if (svc.trangThai === "CHO_THUC_HIEN" && svc.laPhatSinh) {
      return false;
    }
  }
  return true;
});

function actionLabel(code) {
  return (
    {
      START: "Bắt đầu chăm sóc",
      PAUSE: "Tạm dừng (phát sinh)",
      RESUME: "Tiếp tục chăm sóc",
      READY: "Hoàn tất & Sẵn sàng bàn giao",
    }[code] ?? code
  );
}

async function showError(e) {
  error.value = e.message || "Không thể xử lý yêu cầu.";
  errors.value = e.errors ?? [];
  await nextTick();
  errorSummary.value?.$el?.focus?.();
}

function select(pet) {
  selected.value = { ...pet };
  action.value = ({ WAITING: "START", PAUSED: "RESUME", IN_PROGRESS: "PAUSE" })[pet.trangThai] ?? "";
  note.value = "";
  photo.value = null;
  if (readyPhotoInput.value) readyPhotoInput.value.value = "";
  photoExceptionId.value = null;
  logNote.value = "";
  logPhoto.value = null;
  if (logPhotoInput.value) logPhotoInput.value.value = "";
  earlyProof.value = false;
  doneServiceIds.value = [];
  earlyPhotoExceptionId.value = null;
  error.value = "";
}

async function load(query = {}) {
  loading.value = true;
  try {
    const response = await store.loadCareTasks(query);
    if (response?.success === false) throw response;
    if (selected.value && !locked.value) {
      const current = store.careTasks.find((pet) => pet.maChiTietDon === selected.value.maChiTietDon);
      if (current) {
        selected.value = { ...current };
        action.value = actions.value[0] ?? "";
      } else {
        clearSelectedContext();
      }
    }
  } catch (e) {
    if (e?.status === 403 || ["FORBIDDEN", "UNAUTHENTICATED"].includes(e?.errorCode)) {
      clearSelectedContext();
      store.careTasks = [];
    }
    await showError(e);
  } finally {
    loading.value = false;
  }
}

async function handleFailure(e) {
  const isForbidden = e?.status === 403 || e?.errorCode === "FORBIDDEN";
  if (isForbidden) {
    const lostPetId = selected.value?.maChiTietDon;
    clearSelectedContext();
    if (lostPetId != null) {
      store.careTasks = store.careTasks.filter((pet) => pet.maChiTietDon !== lostPetId);
    }
  }
  await showError(e);
  if (isForbidden || ["INVALID_TRANSITION", "NOT_FOUND"].includes(e?.errorCode)) {
    await load();
  }
}

async function completeComponent(svc, comp) {
  const key = `comp:${svc.maDichVuTrongDon}:${comp.maThanhPhan}`;
  if (!selected.value || isItemButtonDisabled(key)) return;
  uncertainItemKey.value = key;
  try {
    await itemCommand.run(
      { maDichVuTrongDon: svc.maDichVuTrongDon, maThanhPhan: comp.maThanhPhan },
      bookingService.completeComboComponent,
    );
    uncertainItemKey.value = null;
    message.value = `Đã hoàn tất bước ${comp.tenDichVu}.`;
    error.value = "";
    await load();
  } catch (e) {
    if (!itemUncertain.value) uncertainItemKey.value = null;
    await handleFailure(e);
  }
}

async function completeExtra(svc) {
  const key = `extra:${svc.maDichVuTrongDon}`;
  if (!selected.value || isItemButtonDisabled(key)) return;
  uncertainItemKey.value = key;
  try {
    await itemCommand.run(
      { maDichVuTrongDon: svc.maDichVuTrongDon, hanhDong: "COMPLETE" },
      bookingService.actExtraService,
    );
    uncertainItemKey.value = null;
    message.value = `Đã hoàn tất ${svc.tenDichVu}.`;
    error.value = "";
    await load();
  } catch (e) {
    if (!itemUncertain.value) uncertainItemKey.value = null;
    await handleFailure(e);
  }
}

async function perform() {
  if (!selected.value || actionBusy.value || logBusy.value || itemBusy.value || logUncertain.value || itemUncertain.value) return;
  try {
    if (!actionUncertain.value && action.value === "PAUSE" && !note.value.trim()) {
      throw new Error("Nhập lý do tạm dừng.");
    }
    if (!actionUncertain.value && action.value === "READY" && !canMarkReady.value) {
      throw new Error("Hoàn tất tất cả thành phần Combo và dịch vụ phát sinh trước khi chuyển sẵn sàng bàn giao.");
    }
    const hasPhoto = photo.value instanceof File && photo.value.size > 0;
    const hasException = Number.isInteger(photoExceptionId.value) && photoExceptionId.value > 0;
    if (!actionUncertain.value && action.value === "READY" && !hasPhoto && !hasException) {
      throw new Error("Chọn ảnh thành phẩm hợp lệ hoặc nhập mã ngoại lệ ảnh đã duyệt.");
    }
    await actionCommand.run(
      {
        maChiTietDon: selected.value.maChiTietDon,
        hanhDong: action.value,
        ghiChu: note.value || undefined,
        anhThanhPham: photo.value ?? undefined,
        maNgoaiLeAnh: !hasPhoto && hasException ? photoExceptionId.value : undefined,
      },
      bookingService.performCareAction,
    );
    photo.value = null;
    if (readyPhotoInput.value) readyPhotoInput.value.value = "";
    message.value = "Đã cập nhật trạng thái.";
    error.value = "";
    await load();
  } catch (e) {
    await handleFailure(e);
  }
}

async function addLog() {
  if (!selected.value || actionBusy.value || logBusy.value || itemBusy.value || actionUncertain.value || itemUncertain.value) return;
  try {
    const hasPhoto = logPhoto.value instanceof File && logPhoto.value.size > 0;
    const hasException = Number.isInteger(earlyPhotoExceptionId.value) && earlyPhotoExceptionId.value > 0;
    const isEarly = earlyProof.value && selected.value.maLoaiPhong != null;
    if (!logUncertain.value && isEarly) {
      if (!hasPhoto && !hasException) {
        throw new Error("Cần ảnh mới hoặc mã miễn ảnh đã duyệt.");
      }
    } else if (!logUncertain.value && !logNote.value.trim() && !logPhoto.value) {
      throw new Error("Nhập ghi chú hoặc chọn ảnh nhật ký.");
    }
    const payload = {
      maChiTietDon: selected.value.maChiTietDon,
      ghiChu: logNote.value || undefined,
      anh: logPhoto.value ?? undefined,
    };
    if (isEarly) {
      payload.xacNhanHoanTatSom = true;
      payload.maDichVuDaLam = [...doneServiceIds.value];
      if (!hasPhoto && hasException) payload.maNgoaiLeAnh = earlyPhotoExceptionId.value;
    }
    const res = await logCommand.run(payload, bookingService.addCareLog);
    if (isEarly && res?.data?.loaiNhatKy !== "CARE_EARLY_PROOF") {
      throw new Error("Máy chủ chưa trả về nhật ký CARE_EARLY_PROOF. Vui lòng tải lại và kiểm tra phiên bản hệ thống.");
    }
    logNote.value = "";
    logPhoto.value = null;
    if (logPhotoInput.value) logPhotoInput.value.value = "";
    earlyProof.value = false;
    doneServiceIds.value = [];
    earlyPhotoExceptionId.value = null;
    error.value = "";
    message.value = isEarly ? "Đã gửi xác nhận đón sớm." : "Đã lưu nhật ký.";
    await load();
  } catch (e) {
    await handleFailure(e);
  }
}

function setPhoto(event, log) {
  try {
    const file = event.target.files?.[0];
    if (file) validateImage(file);
    if (log) logPhoto.value = file ?? null;
    else photo.value = file ?? null;
  } catch (e) {
    if (log) logPhoto.value = null;
    else photo.value = null;
    event.target.value = "";
    showError(e);
  }
}

function refresh() {
  if (!locked.value) load();
}

onMounted(() => {
  load();
  window.addEventListener("petspa-workspace-updated", refresh);
});

onBeforeUnmount(() => window.removeEventListener("petspa-workspace-updated", refresh));
</script>