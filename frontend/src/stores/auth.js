import { defineStore } from "pinia";
import httpClient, { IS_MOCK_ENABLED } from "@/services/api/httpClient";
import { mockCall, transaction } from "@/services/mock/mockRepository";
import { matchesMockPassword } from "@/utils/mockCredentials";
import { employeePermissionService } from "@/services/api/employeePermissionService";
import { canAccess } from "@/utils/permissions";
import { dropAllHeld, validateHeld } from "@/composables/heldCommands";

function normalizeLiveUser(rawUser) {
  const maNhanVien = rawUser?.maNhanVien ?? rawUser?.id;
  if (!Number.isInteger(maNhanVien) || maNhanVien <= 0) return null;

  const tenNhanVien = rawUser.tenNhanVien ?? rawUser.name;
  const vaiTro = rawUser.vaiTro ?? rawUser.role;
  const permissions = rawUser.quyen ?? rawUser.permissions;
  const quyen = Array.isArray(permissions) ? permissions : [];
  const { isActive = true, dangHoatDong = isActive } = rawUser;
  return {
    ...rawUser,
    maNhanVien,
    tenNhanVien,
    vaiTro,
    quyen,
    dangHoatDong,
    id: maNhanVien,
    name: tenNhanVien,
    role: vaiTro,
    permissions: quyen,
    isActive: dangHoatDong,
  };
}

function hasValidSession(token, user) {
  return (
    typeof token === "string" &&
    !!token.trim() &&
    ["ADMIN", "STAFF"].includes(user?.vaiTro) &&
    user.isActive === true
  );
}

function demoActorId(user) {
  return user.vaiTro === "ADMIN" ? 1 : 2;
}

function readStoredLiveSession() {
  const token = localStorage.getItem("petspa_auth_token");
  const user = normalizeLiveUser(JSON.parse(localStorage.getItem("petspa_auth_user") || "null"));
  return hasValidSession(token, user) ? { token, user } : null;
}

export function getStoredLiveRoleForDemoActor(actorId) {
  const session = readStoredLiveSession();
  return session && actorId === demoActorId(session.user) ? session.user.vaiTro : null;
}

function syncDemoSession(user) {
  sessionStorage.setItem(
    "petspa_mock_session",
    JSON.stringify({ id: demoActorId(user) }),
  );
}

const refreshes = new WeakMap();
function validCurrentEmployee(user) {
  return Number.isInteger(user?.maNhanVien) && user.maNhanVien > 0 &&
    typeof user.tenNhanVien === "string" && ["ADMIN", "STAFF"].includes(user.vaiTro) &&
    user.dangHoatDong === true && Array.isArray(user.quyen) && user.quyen.every(code => typeof code === "string");
}
function persistSnapshot(user) {
  const serialized = JSON.stringify(user);
  if (localStorage.getItem("petspa_auth_user") !== serialized)
    localStorage.setItem("petspa_auth_user", serialized);
  const demo = JSON.stringify({ id: demoActorId(user) });
  if (sessionStorage.getItem("petspa_mock_session") !== demo)
    sessionStorage.setItem("petspa_mock_session", demo);
}

export const useAuthStore = defineStore("auth", {
  state: () => ({ token: null, user: null, loading: false, error: null, sessionStatus: IS_MOCK_ENABLED ? "ready" : "unverified", sessionError: null, sessionEpoch: 0 }),
  getters: {
    isAuthenticated: (s) => (IS_MOCK_ENABLED || s.sessionStatus === "ready") && hasValidSession(s.token, s.user),
    isAdmin: (s) => s.user?.vaiTro === "ADMIN",
    isStaff: (s) => s.user?.vaiTro === "STAFF",
    currentUser: (s) => s.user,
    userName: (s) => s.user?.tenNhanVien || "Nhân viên",
    userRoleLabel: (s) =>
      s.user?.vaiTro === "ADMIN"
        ? "Quản trị viên"
        // Live sessions have no workGroup: a care-only capability set means spa staff (display only).
        : s.user?.workGroup === "SPA" || (s.user?.quyen?.includes("CARE_UPDATE") && !s.user.quyen.includes("BOOKING_APPROVE"))
          ? "Nhân viên spa"
          : "Nhân viên quầy",
  },
  actions: {
    can(capability) {
      return (IS_MOCK_ENABLED || this.sessionStatus === "ready") && canAccess(this.user, capability);
    },
    async demoLogin(id) {
      this.loading = true;
      this.error = null;
      try {
        if (!IS_MOCK_ENABLED)
          throw new Error("Demo chỉ dùng khi mock được bật.");
        this.user = await mockCall("demoUser", { id });
        this.token = "mock-session";
        sessionStorage.setItem(
          "petspa_mock_session",
          JSON.stringify({ id: this.user.id }),
        );
        return { success: true };
      } catch (e) {
        this.error = e.message;
        return { success: false, message: e.message };
      } finally {
        this.loading = false;
      }
    },
    async login(tenDangNhap, matKhau) {
      this.loading = true;
      this.error = null;
      try {
        if (IS_MOCK_ENABLED) {
          const user = await transaction((s) =>
            s.users.find((u) => u.tenDangNhap === tenDangNhap && u.isActive),
          );
          if (!user || !(await matchesMockPassword(matKhau, user.credential)))
            throw new Error(
              "Tên đăng nhập hoặc mật khẩu không chính xác. Tài khoản mẫu dùng nút vào demo.",
            );
          const { credential, ...safeUser } = user;
          this.user = safeUser;
          this.token = "mock-session";
          sessionStorage.setItem(
            "petspa_mock_session",
            JSON.stringify({ id: user.id }),
          );
        } else {
          const res = await httpClient.post("/auth/login", {
            tenDangNhap,
            matKhau,
          });
          if (!res.success) throw res;

          const token = res.data?.accessToken ?? res.data?.token;
          const user = normalizeLiveUser(res.data?.nhanVien ?? res.data?.user);
          if (!hasValidSession(token, user))
            throw new Error("Phiên đăng nhập không hợp lệ.");

          localStorage.setItem("petspa_auth_token", token);
          localStorage.setItem("petspa_auth_user", JSON.stringify(user));
          syncDemoSession(user);
          this.user = user;
          this.token = token;
        }
        this.sessionEpoch++; this.sessionStatus = "ready"; this.sessionError = null;
        return { success: true, user: this.user };
      } catch (e) {
        this.logout();
        this.error = e.message;
        return e.success === false ? e : { success: false, message: e.message };
      } finally {
        this.loading = false;
      }
    },
    async initAuth() {
      try {
        if (IS_MOCK_ENABLED) {
          const session = JSON.parse(
            sessionStorage.getItem("petspa_mock_session") || "null",
          );
          this.user = session
            ? await mockCall("currentUser", {}, session.id)
            : null;
          this.token = this.user ? "mock-session" : null;
        } else {
          const session = readStoredLiveSession();
          if (!session) {
            this.logout();
            return;
          }

          if (this.token !== session.token) this.invalidateCurrentSession();
          this.token = session.token;
          await this.refreshCurrentUser();
        }
      } catch {
        // refreshCurrentUser owns unavailable/401 state. Corrupt local cache is discarded.
        if (this.sessionStatus !== "unavailable") this.logout();
      }
    },
    invalidateCurrentSession() {
      dropAllHeld();
      this.sessionEpoch++; refreshes.delete(this);
      this.user = null; this.token = null; this.sessionStatus = "unverified"; this.sessionError = null;
    },
    refreshCurrentUser() {
      if (IS_MOCK_ENABLED) return Promise.resolve(this.user);
      const token = this.token ?? localStorage.getItem("petspa_auth_token");
      if (!token) { this.logout(); return Promise.resolve(null); }
      if (this.token !== token) { this.invalidateCurrentSession(); this.token = token; }
      const existing = refreshes.get(this);
      if (existing?.token === token && existing.epoch === this.sessionEpoch) return existing.promise;
      const epoch = this.sessionEpoch;
      const current = () => this.sessionEpoch === epoch && this.token === token;
      const sharedCurrent = () => current() && localStorage.getItem("petspa_auth_token") === token;
      const promise = (async () => {
        try {
          const response = await employeePermissionService.getCurrent();
          if (!sharedCurrent()) return null;
          if (response.success !== true || !validCurrentEmployee(response.data))
            throw { errorCode: "TEMPORARY_FAILURE", message: "Không xác minh được phiên làm việc. Vui lòng thử lại." };
          const user = normalizeLiveUser(response.data);
          this.user = user; this.sessionStatus = "ready"; this.sessionError = null;
          persistSnapshot(user);
          validateHeld(token, user);
          return user;
        } catch (error) {
          if (!current()) return null;
          if (!localStorage.getItem("petspa_auth_token") || error.errorCode === "UNAUTHENTICATED") {
            this.logout(); return null;
          }
          if (!sharedCurrent()) return null;
          this.user = null; this.sessionStatus = "unavailable";
          this.sessionError = error.message || "Không thể xác minh phiên làm việc. Vui lòng thử lại.";
          throw error;
        } finally {
          if (refreshes.get(this)?.promise === promise) refreshes.delete(this);
        }
      })();
      refreshes.set(this, { token, epoch, promise });
      return promise;
    },
    logout() {
      dropAllHeld();
      this.sessionEpoch++; refreshes.delete(this); this.sessionStatus = "unverified"; this.sessionError = null;
      this.user = null;
      this.token = null;
      sessionStorage.removeItem("petspa_mock_session");
      localStorage.removeItem("petspa_auth_token");
      localStorage.removeItem("petspa_auth_user");
    },
  },
});
