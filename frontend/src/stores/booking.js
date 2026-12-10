import { defineStore } from "pinia";
import { bookingService } from "@/services/api/bookingService";
export const useBookingStore = defineStore("booking", {
  state: () => ({ currentBooking: null, loading: false, error: null }),
  actions: {
    async fetchByTracking(
      trackingCode,
      phone,
      { preserveCurrent = false, silent = false } = {},
    ) {
      if (!silent) this.loading = true;
      this.error = null;
      if (!preserveCurrent) this.currentBooking = null;
      try {
        const { data } = await bookingService.lookupBooking({
          trackingCode,
          phone,
        });
        this.currentBooking = data;
        return { success: true, data };
      } catch (e) {
        if (!silent) this.error = e.message;
        return { success: false, message: e.message };
      } finally {
        if (!silent) this.loading = false;
      }
    },
  },
});
