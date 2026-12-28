// @vitest-environment jsdom
import { it, expect, vi } from "vitest";
import { createPinia, setActivePinia } from "pinia";
import { useAuthStore } from "../../src/stores/auth";
vi.mock("../../src/services/mock/mockRepository", () => ({
  mockCall: async () => ({ id: 9, vaiTro: "UNKNOWN", isActive: true }),
  transaction: vi.fn(),
}));
it("does not treat an unsupported role as authenticated (avoids redirect loops)", async () => {
  setActivePinia(createPinia());
  sessionStorage.setItem("petspa_mock_session", JSON.stringify({ id: 9 }));
  const auth = useAuthStore();
  await auth.initAuth();
  expect(auth.isAuthenticated).toBe(false);
});
it("Wave2 2D labels a care-only live staff session as spa staff, a receptionist as counter staff", () => {
  setActivePinia(createPinia());
  const auth = useAuthStore();
  auth.user = { vaiTro: "STAFF", quyen: ["CARE_UPDATE", "CATALOG_VIEW", "PHOTO_UPLOAD", "SCHEDULE_REGISTER"] };
  expect(auth.userRoleLabel).toBe("Nhân viên spa");
  auth.user = { vaiTro: "STAFF", quyen: ["BOOKING_APPROVE", "CHECKIN_PERFORM", "SCHEDULE_REGISTER"] };
  expect(auth.userRoleLabel).toBe("Nhân viên quầy");
  auth.user = { vaiTro: "STAFF", workGroup: "SPA" };
  expect(auth.userRoleLabel).toBe("Nhân viên spa");
  auth.user = { vaiTro: "ADMIN", quyen: [] };
  expect(auth.userRoleLabel).toBe("Quản trị viên");
});
