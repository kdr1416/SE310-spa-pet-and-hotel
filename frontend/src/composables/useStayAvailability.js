import { ref } from "vue";
import { catalogService } from "@/services/api/catalogService";
import { addDays, localDate } from "@/utils/dates";

// shortcut: one request covers all 90 days, page it by month if the payload gets slow.
export function useStayAvailability({ maxDays = 90 } = {}) {
  const today = localDate();
  const lastDay = addDays(today, maxDays);
  const byDate = ref(new Map());
  const loading = ref(false);
  const error = ref("");
  let sequence = 0;

  const dayFor = (ngay) => byDate.value.get(ngay);

  async function load() {
    const current = ++sequence;
    loading.value = true;
    error.value = "";
    try {
      const response = await catalogService.getStayAvailability({ tuNgay: today, denNgay: lastDay });
      if (current !== sequence) return;
      if (response?.success === false) throw response;
      byDate.value = new Map((response?.data ?? []).map((day) => [day.ngay, day]));
    } catch (e) {
      if (current === sequence) error.value = e?.message || "Không tải được lịch nhận khách.";
    } finally {
      if (current === sequence) loading.value = false;
    }
  }

  return { dayFor, load, today, lastDay, loading, error };
}
