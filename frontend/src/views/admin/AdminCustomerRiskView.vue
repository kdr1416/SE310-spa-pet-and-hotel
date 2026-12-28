<template>
  <section class="space-y-4" :aria-busy="loading || searching">
    <h2>Khách cần lưu ý</h2>

    <section v-if="auth.can('CUSTOMER_LOOKUP')" class="panel space-y-3">
      <h2 class="text-base font-semibold">Tìm khách theo số điện thoại</h2>
      <form
        data-testid="risk-phone-search-form"
        class="flex flex-wrap items-end gap-3"
        @submit.prevent="searchByPhone"
      >
        <label class="label">
          Số điện thoại
          <input
            v-model="searchPhone"
            data-testid="risk-search-phone"
            type="tel"
            class="field"
            placeholder="0901234567 hoặc +84 901-234.567"
            :disabled="searching"
            @input="onSearchInput"
          />
        </label>
        <button type="submit" class="btn-primary" data-testid="risk-search-submit" :disabled="searching">
          {{ searching ? "Đang tìm…" : "Tìm khách" }}
        </button>
      </form>
      <p v-if="searchFormatError" data-testid="risk-search-format-error" role="alert" class="text-sm text-rose-700">
        {{ searchFormatError }}
      </p>
      <LoadingState v-if="searching" />
      <ErrorState
        v-else-if="searchError"
        :message="searchError"
        :retryable="true"
        @retry="retrySearch"
      />
      <EmptyState
        v-else-if="hasSearched && !searchResults.length"
        title="Không tìm thấy hồ sơ khớp số điện thoại."
      />
      <div
        v-else-if="hasSearched && primarySearchResult"
        data-testid="risk-search-result-card"
        class="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-app-border p-3"
      >
        <div class="space-y-1">
          <p class="font-medium">
            {{ primarySearchResult.hoTen }} · {{ primarySearchResult.soDienThoai }}
            <span v-if="searchResults.length > 1" class="ml-1 text-xs text-stone-600">
              (Có {{ searchResults.length }} hồ sơ cùng SĐT)
            </span>
          </p>
          <CustomerRiskBadge :warning="searchCardBadge" :show-none="true" />
        </div>
        <button
          type="button"
          class="btn"
          data-testid="risk-search-edit"
          @click="openSearchEditor(primarySearchResult)"
        >
          {{ searchCardBadge.muc === 'NONE' ? 'Gắn cảnh báo' : 'Đổi hoặc gỡ cảnh báo' }}
        </button>
      </div>
    </section>

    <div class="flex flex-wrap gap-2" role="group" aria-label="Loại danh sách">
      <button v-for="filter in filters" :key="filter.value" type="button"
        :class="loai === filter.value ? 'btn-primary' : 'btn'" :aria-pressed="loai === filter.value"
        :data-testid="filter.testId" @click="selectFilter(filter.value)">
        {{ filter.label }}
      </button>
    </div>

    <ActionFeedback v-if="message" :message="message" />
    <LoadingState v-if="loading" />
    <ErrorState v-else-if="listError" :message="listError" :retryable="true" @retry="load(requestedPage)" />
    <EmptyState v-else-if="!results.items.length" title="Danh sách hiện tại chưa có khách hàng." />
    <div v-else class="panel space-y-4">
      <div class="overflow-x-auto">
        <table class="w-full border-collapse text-left text-sm" aria-label="Danh sách khách cần lưu ý">
          <thead class="bg-app-subtle">
            <tr>
              <th scope="col" class="p-3">Khách hàng</th>
              <th scope="col" class="p-3">Mức cảnh báo</th>
              <th scope="col" class="p-3">Vắng hẹn / Hủy muộn trong 90 ngày</th>
              <th scope="col" class="p-3">Cập nhật</th>
              <th scope="col" class="p-3"><span class="sr-only">Thao tác</span></th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="customer in results.items" :key="customer.maKhachHang" class="border-t border-app-border">
              <th scope="row" class="p-3 font-medium">
                <span class="block">{{ customer.hoTen }}</span>
                <span class="block font-normal text-stone-700">{{ displayMaskedPhone(customer.soDienThoai) }}</span>
              </th>
              <td class="p-3">
                <CustomerRiskBadge v-if="customer.muc !== 'NONE'" :warning="customer" />
                <span v-else>Chưa gắn cảnh báo</span>
              </td>
              <td class="p-3 tabular-nums">{{ customer.soNoShow90 }} / {{ customer.soHuyMuon90 }}</td>
              <td class="p-3">{{ customer.canhBaoAt ? formatDateTime(customer.canhBaoAt) : '—' }}</td>
              <td class="p-3 text-right">
                <button type="button" class="btn" :data-testid="`risk-edit-${customer.maKhachHang}`"
                  :disabled="!Number.isInteger(customer.maKhachHang) || customer.maKhachHang <= 0" @click="openEditor(customer)">
                  {{ customer.muc === 'NONE' ? 'Gắn cảnh báo' : 'Đổi hoặc gỡ cảnh báo' }}
                </button>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
      <nav class="flex flex-wrap items-center justify-between gap-2" aria-label="Phân trang khách cần lưu ý">
        <p>Trang {{ results.trang }} · {{ results.tongSo }} khách</p>
        <div class="flex gap-2">
          <button type="button" class="btn" aria-label="Trang trước" :disabled="results.trang <= 1"
            @click="load(results.trang - 1)">Trang trước</button>
          <button type="button" class="btn" aria-label="Trang sau" :disabled="results.trang * results.kichThuocTrang >= results.tongSo"
            @click="load(results.trang + 1)">Trang sau</button>
        </div>
      </nav>
    </div>

    <Dialog :visible="!!target" modal header="Cập nhật cảnh báo khách hàng"
      :closable="!busy && !uncertain" :close-on-escape="!busy && !uncertain" :style="{ width: '32rem', maxWidth: '95vw' }"
      @update:visible="closeEditor">
      <form v-if="target" data-testid="risk-flag-form" class="space-y-4" @submit.prevent="saveFlag">
        <p class="font-semibold">{{ target.hoTen }}</p>
        <label class="label">
          Mức cảnh báo *
          <select v-model="level" class="field" required :disabled="busy || uncertain">
            <option value="">Chọn mức cảnh báo</option>
            <option value="WARNING">{{ getCustomerRiskBadge("WARNING").label }}</option>
            <option value="BLOCKED">{{ getCustomerRiskBadge("BLOCKED").label }}</option>
            <option v-if="target.muc !== 'NONE'" value="NONE">Gỡ cảnh báo</option>
          </select>
        </label>
        <p v-if="level === 'BLOCKED'" class="text-sm text-red-800">Khách sẽ chỉ có thể đặt lịch tại quầy.</p>
        <label class="label">
          Lý do *
          <textarea v-model="reason" class="field" rows="3" maxlength="500" required :disabled="busy || uncertain" />
        </label>
        <ActionFeedback v-if="busy || saveError" :busy="busy" :error="saveError" />
        <div class="flex flex-wrap justify-end gap-2">
          <button type="button" class="btn" :disabled="busy || uncertain" @click="closeEditor(false)">Đóng</button>
          <button type="submit" class="btn-primary" :disabled="busy || !validChange">
            {{ uncertain ? 'Thử lại cập nhật' : 'Xác nhận cập nhật' }}
          </button>
        </div>
      </form>
    </Dialog>
  </section>
</template>

<script setup>
import { computed, onBeforeUnmount, onMounted, ref } from "vue";
import Dialog from "primevue/dialog";
import ActionFeedback from "@/components/shared/ActionFeedback.vue";
import EmptyState from "@/components/shared/EmptyState.vue";
import ErrorState from "@/components/shared/ErrorState.vue";
import LoadingState from "@/components/shared/LoadingState.vue";
import CustomerRiskBadge from "@/components/booking/CustomerRiskBadge.vue";
import { useSpaCommand } from "@/composables/useSpaCommand";
import { useAuthStore } from "@/stores/auth";
import { normalizeLookupPhone } from "@/services/api/adapterHelpers";
import { bookingService } from "@/services/api/bookingService";
import { customerRiskService } from "@/services/api/customerRiskService";
import { formatDateTime, getCustomerRiskBadge } from "@/utils/formatters";

const auth = useAuthStore();
const pageSize = 20;
const filters = [
  { value: "FLAGGED", label: "Đã gắn cảnh báo", testId: "risk-flagged" },
  { value: "SUGGESTED", label: "Được đề xuất", testId: "risk-suggested" },
];
const loai = ref("FLAGGED");
const requestedPage = ref(1);
const results = ref({ items: [], trang: 1, kichThuocTrang: pageSize, tongSo: 0 });
const loading = ref(false);
const listError = ref("");
const message = ref("");
let loadSequence = 0;

const searchPhone = ref("");
const searching = ref(false);
const searchError = ref("");
const searchFormatError = ref("");
const hasSearched = ref(false);
const lastSearchedQuery = ref("");
const searchResults = ref([]);
let searchSequence = 0;

const primarySearchResult = computed(() => searchResults.value[0] ?? null);
const searchCardBadge = computed(() => {
  const item = primarySearchResult.value;
  if (!item) return { muc: "NONE", lyDo: null };
  return {
    muc: item.canhBao?.muc ?? "NONE",
    lyDo: item.canhBao?.lyDo ?? null,
  };
});

const command = useSpaCommand();
const { busy, uncertain } = command;
const target = ref(null);
const level = ref("");
const reason = ref("");
const saveError = ref("");
const validChange = computed(() => ["WARNING", "BLOCKED", "NONE"].includes(level.value) &&
  !(target.value?.muc === "NONE" && level.value === "NONE") &&
  reason.value.trim().length > 0 && reason.value.trim().length <= 500);

function displayMaskedPhone(phone) {
  // E67 supplies a masked phone. Avoid showing a full number if a projection drifts.
  return typeof phone === "string" && phone.replace(/\D/g, "").length < 9 ? phone : "—";
}

function resetSearchState() {
  searchSequence++;
  searching.value = false;
  hasSearched.value = false;
  lastSearchedQuery.value = "";
  searchResults.value = [];
  searchError.value = "";
  searchFormatError.value = "";
}

function onSearchInput() {
  searchFormatError.value = "";
  if (!searchPhone.value.trim()) {
    resetSearchState();
  }
}

async function runSearch(normalizedPhone) {
  const sequence = ++searchSequence;
  searching.value = true;
  searchError.value = "";
  searchFormatError.value = "";
  try {
    const response = await bookingService.lookupCustomer({ soDienThoai: normalizedPhone });
    if (sequence !== searchSequence) return;
    if (!response?.success) throw response;
    searchResults.value = Array.isArray(response.data) ? response.data : [];
    lastSearchedQuery.value = normalizedPhone;
    hasSearched.value = true;
  } catch (error) {
    if (sequence === searchSequence) {
      searchError.value = error?.errors?.[0]?.message || error?.message || "Không tra cứu được khách hàng.";
    }
  } finally {
    if (sequence === searchSequence) searching.value = false;
  }
}

async function searchByPhone() {
  if (!searchPhone.value.trim()) {
    resetSearchState();
    return;
  }
  let normalized;
  try {
    normalized = normalizeLookupPhone(searchPhone.value);
  } catch (error) {
    searchSequence++;
    searching.value = false;
    hasSearched.value = false;
    lastSearchedQuery.value = "";
    searchResults.value = [];
    searchError.value = "";
    searchFormatError.value = error?.errors?.[0]?.message || error?.message || "Số điện thoại cần có 10 chữ số.";
    return;
  }
  await runSearch(normalized);
}

function retrySearch() {
  if (lastSearchedQuery.value) {
    void runSearch(lastSearchedQuery.value);
  } else {
    void searchByPhone();
  }
}

function openSearchEditor(customer) {
  openEditor({
    maKhachHang: customer.maKhachHang,
    hoTen: customer.hoTen,
    soDienThoai: customer.soDienThoai,
    muc: customer.canhBao?.muc ?? "NONE",
    lyDo: customer.canhBao?.lyDo ?? null,
  });
}

async function load(page) {
  const sequence = ++loadSequence;
  requestedPage.value = page;
  loading.value = true;
  listError.value = "";
  try {
    const response = await customerRiskService.list({ loai: loai.value, page, size: pageSize });
    if (sequence !== loadSequence) return;
    if (!response.success) throw response;
    if (!Array.isArray(response.data?.items)) throw new Error("Dữ liệu danh sách cảnh báo chưa đúng định dạng.");
    if (!response.data.items.length && page > 1) {
      await load(page - 1);
      return;
    }
    results.value = response.data;
  } catch (error) {
    if (sequence === loadSequence)
      listError.value = error.message || "Không tải được danh sách khách cần lưu ý.";
  } finally {
    if (sequence === loadSequence) loading.value = false;
  }
}

function selectFilter(value) {
  if (loai.value === value) return;
  loai.value = value;
  message.value = "";
  void load(1);
}

function openEditor(customer) {
  command.reset();
  target.value = customer;
  level.value = "";
  reason.value = "";
  saveError.value = "";
  message.value = "";
}

function closeEditor(visible) {
  if (!visible && !busy.value && !uncertain.value) target.value = null;
}

async function saveFlag() {
  if (!target.value || busy.value || !validChange.value) return;
  saveError.value = "";
  try {
    await command.run({
      maKhachHang: target.value.maKhachHang,
      muc: level.value,
      lyDo: reason.value.trim(),
    }, customerRiskService.updateFlag);
    target.value = null;
    message.value = "Đã cập nhật cảnh báo khách hàng.";
    await load(results.value.trang);
    if (hasSearched.value && lastSearchedQuery.value) {
      try {
        await runSearch(lastSearchedQuery.value);
      } catch {
        // Isolated inside runSearch; do not overwrite mutation message or modal state.
      }
    }
  } catch (error) {
    saveError.value = error.errors?.[0]?.message || error.message || "Không cập nhật được cảnh báo.";
  }
}

onMounted(() => load(1));
onBeforeUnmount(() => {
  loadSequence++;
  searchSequence++;
  command.reset();
});
</script>
