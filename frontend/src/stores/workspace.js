import { defineStore } from "pinia";
import { computed, reactive, toRefs, watch } from "vue";
import { useAuthStore } from "./auth";
import { bookingService } from "@/services/api/bookingService";
import { catalogService } from "@/services/api/catalogService";
import { addDays } from "@/utils/dates";
import { BOOKING_STATES, keepPetInfo, uniqueBookings, weekDates } from "@/utils/bookingCalendar";

const WEEK_STATES = BOOKING_STATES.filter((name) => name !== "PENDING");
const CALENDAR_PAGE_SIZE = 100;

export const useWorkspaceStore = defineStore("workspace", () => {
  const auth = useAuthStore();
  const state = reactive({
    scopeKey: "", scopeEpoch: 0,
    bookings: [],
    bookingsQuery: { trang: 1, kichThuocTrang: 20, trangThai: "PENDING" },
    bookingsPage: { trang: 1, kichThuocTrang: 20, tongSo: 0 },
    bookingQueue: [],
    queueFailed: false,
    queueReady: false,
    accessDenied: false,
    bookingWeek: { start: "", bookings: [], failures: [], ready: false },
    careTasks: [],
    careQuery: { trang: 1, kichThuocTrang: 20 },
    carePage: { trang: 1, kichThuocTrang: 20, tongSo: 0 },
    bookingsSequence: 0,
    queueSequence: 0,
    weekSequence: 0,
    careSequence: 0,
    users: [],
    requests: [],
    catalog: {
      services: [],
      combos: [],
      rooms: [],
      shifts: [],
      availability: [],
      surchargeRules: [],
    },
  });
  function resetPrivate(resetQueries = false) {
    state.bookingsSequence++; state.queueSequence++; state.weekSequence++; state.careSequence++; state.scopeEpoch++;
    state.bookings = []; state.users = []; state.requests = []; state.careTasks = [];
    state.bookingQueue = []; state.queueFailed = false; state.queueReady = false; state.accessDenied = false;
    state.bookingWeek = { start: "", bookings: [], failures: [], ready: false };
    state.bookingsPage = { trang: 1, kichThuocTrang: 20, tongSo: 0 };
    state.carePage = { trang: 1, kichThuocTrang: 20, tongSo: 0 };
    if (resetQueries) {
      state.bookingsQuery = { trang: 1, kichThuocTrang: 20, trangThai: "PENDING" };
      state.careQuery = { trang: 1, kichThuocTrang: 20 };
    }
  }
  // Pinia outlives routed views; private rows and pending reads belong to one principal and grant set.
  watch(() => JSON.stringify(auth.user && {
    id: auth.user.maNhanVien ?? auth.user.id, role: auth.user.vaiTro,
    active: auth.user.dangHoatDong ?? auth.user.isActive, group: auth.user.workGroup,
    grants: [...(auth.user.quyen ?? [])].sort(),
  }), key => { state.scopeKey = key; resetPrivate(true); }, { immediate: true, flush: "sync" });
  async function readProtected(send) {
    const epoch = state.scopeEpoch;
    function denied(error) {
      if (epoch !== state.scopeEpoch || !["FORBIDDEN", "UNAUTHENTICATED"].includes(error?.errorCode)) return;
      resetPrivate();
      state.accessDenied = true;
    }
    try { const response = await send(); if (response.success === false) denied(response); return response; }
    catch (error) { denied(error); throw error; }
  }
  async function readAll({ trangThai, tuNgay, denNgay }, isStale) {
    const byId = new Map();
    let gotAnyPage = false;
    let lastTotal = 0;
    for (let trang = 1; ; trang++) {
      const query = { trang, kichThuocTrang: CALENDAR_PAGE_SIZE, trangThai };
      if (tuNgay !== undefined) query.tuNgay = tuNgay;
      if (denNgay !== undefined) query.denNgay = denNgay;
      let response;
      try {
        response = await readProtected(() => bookingService.getWorkspace(query));
      } catch {
        if (isStale()) return { stale: true, items: [], failed: false, gotAnyPage };
        return { stale: false, items: [...byId.values()], failed: true, gotAnyPage };
      }
      if (isStale()) return { stale: true, items: [], failed: false, gotAnyPage };
      if (!response || response.success === false || !response.data) {
        return { stale: false, items: [...byId.values()], failed: true, gotAnyPage };
      }
      const rows = response.data.bookings ?? [];
      gotAnyPage = true;
      lastTotal = response.data.tongSo ?? rows.length;
      const pageSize = response.data.kichThuocTrang || CALENDAR_PAGE_SIZE;
      for (const row of rows) byId.set(row.maDon, row);
      if (rows.length === 0 || trang * pageSize >= lastTotal) break;
    }
    const items = [...byId.values()];
    return { stale: false, items, failed: items.length < lastTotal, gotAnyPage };
  }
  const pendingBookings = computed(() => {
    const weekIds = new Set(state.bookingWeek.bookings.map((row) => row.maDon));
    return state.bookingQueue.filter((row) => !weekIds.has(row.maDon));
  });
  const calendarBookings = computed(() => {
    const dates = state.bookingWeek.start ? new Set(weekDates(state.bookingWeek.start)) : null;
    const pendingInWeek = dates ? pendingBookings.value.filter((row) => dates.has(row.date)) : [];
    return uniqueBookings([...pendingInWeek, ...state.bookingWeek.bookings]);
  });
  // A denied read clears every private row, so the whole calendar counts as failed until the next load.
  const calendarFailures = computed(() => state.accessDenied ? [...BOOKING_STATES] : [
    ...(state.queueFailed ? ["PENDING"] : []),
    ...state.bookingWeek.failures,
  ]);
  const calendarUnloaded = computed(() => [
    ...(state.queueReady ? [] : ["PENDING"]),
    ...(state.bookingWeek.ready ? [] : WEEK_STATES),
  ]);
  const actions = {
    async loadBookings(query = {}) {
      const changed = ["trangThai", "tuNgay", "denNgay", "kichThuocTrang"].some(key => key in query && query[key] !== this.bookingsQuery[key]);
      this.bookingsQuery = { ...this.bookingsQuery, ...query, ...(changed ? { trang: 1 } : {}) };
      const sequence = ++this.bookingsSequence;
      const response = await readProtected(() => bookingService.getWorkspace({ ...this.bookingsQuery }));
      if (sequence !== this.bookingsSequence || response.success === false) return response;
      const { data } = response;
      this.bookings = data.bookings;
      this.users = data.users ?? [];
      this.requests = data.requests ?? [];
      this.bookingsPage = { trang: data.trang ?? 1, kichThuocTrang: data.kichThuocTrang ?? data.bookings.length, tongSo: data.tongSo ?? data.bookings.length };
      return response;
    },
    async loadBookingQueue() {
      state.accessDenied = false;
      const sequence = ++state.queueSequence;
      const epoch = state.scopeEpoch;
      const isStale = () => sequence !== state.queueSequence || epoch !== state.scopeEpoch;
      const result = await readAll({ trangThai: "PENDING" }, isStale);
      if (result.stale || isStale()) return;
      if (result.failed) {
        if (result.gotAnyPage && result.items.length > 0) state.bookingQueue = result.items;
        state.queueFailed = true;
      } else {
        state.bookingQueue = result.items;
        state.queueFailed = false;
      }
      state.queueReady = true;
    },
    async loadBookingWeek(start) {
      state.accessDenied = false;
      const sequence = ++state.weekSequence;
      const epoch = state.scopeEpoch;
      const isStale = () => sequence !== state.weekSequence || epoch !== state.scopeEpoch;
      const isNewWeek = start !== state.bookingWeek.start;
      const previousByState = new Map();
      if (isNewWeek) {
        state.bookingWeek = { start, bookings: [], failures: [], ready: false };
      } else {
        for (const row of state.bookingWeek.bookings) {
          if (!previousByState.has(row.trangThai)) previousByState.set(row.trangThai, []);
          previousByState.get(row.trangThai).push(row);
        }
      }
      const denNgay = addDays(start, 6);
      const results = await Promise.all(
        WEEK_STATES.map(async (trangThai) => ({
          trangThai,
          ...(await readAll({ trangThai, tuNgay: start, denNgay }, isStale)),
        })),
      );
      if (isStale() || results.some((r) => r.stale)) return;
      const failures = [];
      const merged = [];
      for (const r of results) {
        if (r.failed) {
          failures.push(r.trangThai);
          if (r.gotAnyPage && r.items.length > 0) merged.push(...r.items);
          else if (!isNewWeek) merged.push(...(previousByState.get(r.trangThai) ?? []));
        } else {
          merged.push(...r.items);
        }
      }
      state.bookingWeek = { start, bookings: uniqueBookings(merged), failures, ready: true };
    },
    settleBooking(booking) {
      if (!booking?.maDon) return;
      const prev =
        state.bookingQueue.find((row) => row.maDon === booking.maDon) ??
        state.bookingWeek.bookings.find((row) => row.maDon === booking.maDon);
      const next =
        prev?.thuCung && Array.isArray(booking.thuCung)
          ? { ...booking, thuCung: keepPetInfo(prev.thuCung, booking.thuCung) }
          : booking;
      state.bookingQueue = state.bookingQueue.filter((row) => row.maDon !== next.maDon);
      const nextWeekBookings = state.bookingWeek.bookings.filter((row) => row.maDon !== next.maDon);
      if (next.trangThai === "PENDING") {
        state.bookingQueue = [...state.bookingQueue, next];
      } else if (state.bookingWeek.start && weekDates(state.bookingWeek.start).includes(next.date)) {
        nextWeekBookings.push(next);
      }
      state.bookingWeek = { ...state.bookingWeek, bookings: nextWeekBookings };
    },
    async loadCareTasks(query = {}) {
      const changed = ["trangThai", "tuNgay", "denNgay", "kichThuocTrang"].some(key => key in query && query[key] !== this.careQuery[key]);
      this.careQuery = { ...this.careQuery, ...query, ...(changed ? { trang: 1 } : {}) };
      const sequence = ++this.careSequence;
      const response = await readProtected(() => bookingService.listCareTasks({ ...this.careQuery }));
      if (sequence !== this.careSequence || response.success === false) return response;
      this.careTasks = response.data.items;
      const { trang, kichThuocTrang, tongSo } = response.data;
      this.carePage = { trang, kichThuocTrang, tongSo };
      return response;
    },
    async loadCatalog(date) {
      const { data } = await catalogService.catalog({ date });
      this.catalog = data;
    },
  };
  return { ...toRefs(state), pendingBookings, calendarBookings, calendarFailures, calendarUnloaded, ...actions, resetPrivate };
});
