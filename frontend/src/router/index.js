import { createRouter, createWebHistory } from "vue-router";
import { useAuthStore } from "@/stores/auth";
import { IS_MOCK_ENABLED } from "@/services/api/httpClient";
import { hasExplicitGrant, resolveHomeRoute } from "@/utils/permissions";
import CustomerLayout from "@/layouts/CustomerLayout.vue";
import AppLayout from "@/layouts/AppLayout.vue";
const routes = [
  {
    path: "/",
    component: CustomerLayout,
    children: [
      {
        path: "",
        component: () => import("@/views/customer/CustomerHomeView.vue"),
        meta: { title: "Trang chủ" },
      },
      {
        path: "services",
        component: () => import("@/views/customer/CustomerServicesView.vue"),
        meta: { title: "Dịch vụ" },
      },
      {
        path: "about",
        component: () => import("@/views/customer/CustomerAboutView.vue"),
        meta: { title: "Về chúng mình" },
      },
      {
        path: "booking",
        component: () => import("@/views/customer/CustomerBookingView.vue"),
        meta: { title: "Đặt lịch" },
      },
      {
        path: "tracking",
        component: () => import("@/views/customer/CustomerTrackingView.vue"),
        meta: { title: "Tra cứu" },
      },
    ],
  },
  {
    path: "/login",
    component: () => import("@/views/auth/LoginView.vue"),
    meta: { guestOnly: true, title: "Đăng nhập" },
  },
  {
    path: "/staff",
    component: AppLayout,
    meta: { requiresAuth: true },
    children: [
      { path: "", redirect: () => resolveHomeRoute(useAuthStore().user) },
      {
        path: "overview",
        component: () => import("@/views/staff/StaffOverviewView.vue"),
        meta: { capability: "BOOKING_READ", title: "Tổng quan" },
      },
      {
        path: "dashboard",
        component: () => import("@/views/staff/StaffDashboardView.vue"),
        meta: { capability: "SCHEDULE_SELF", title: "Lịch làm việc của bạn" },
      },
      {
        path: "bookings",
        component: () => import("@/views/staff/StaffBookingsView.vue"),
        meta: { capability: "BOOKING_READ", title: "Danh sách lịch hẹn" },
      },
      {
        path: "room-calendar",
        component: () => import("@/views/shared/RoomCalendarView.vue"),
        meta: { grant: "BOOKING_APPROVE", title: "Lịch phòng" },
      },
      {
        path: "care-tasks",
        component: () => import("@/views/staff/StaffCareTasksView.vue"),
        meta: { capability: "CARE_UPDATE", title: "Thực hiện dịch vụ" },
      },
      {
        path: "reports",
        component: () => import("@/views/admin/AdminReportsView.vue"),
        meta: { capability: "REPORT_VIEW", title: "Báo cáo" },
      },
      {
        path: "settings",
        component: () => import("@/views/shared/AccountSettingsView.vue"),
        meta: { title: "Cài đặt tài khoản" },
      },
      {
        path: "check-in",
        redirect: (to) => ({ path: "/staff/bookings", query: to.query }),
      },
      { path: "cashier", redirect: "/staff/bookings" },
      { path: "schedule", redirect: "/staff/dashboard" },
    ],
  },
  {
    path: "/admin",
    component: AppLayout,
    meta: { requiresAuth: true, roles: ["ADMIN"] },
    children: [
      { path: "", redirect: "/admin/overview" },
      {
        path: "overview",
        component: () => import("@/views/admin/AdminOverviewView.vue"),
        meta: { capability: "BOOKING_READ", title: "Tổng quan" },
      },
      IS_MOCK_ENABLED
        ? {
            path: "dashboard",
            component: () => import("@/views/admin/AdminDashboardView.vue"),
            meta: { capability: "FINANCE_MANAGE", title: "Thống kê" },
          }
        : { path: "dashboard", redirect: { path: "/admin/reports", query: { tab: "revenue" } } },
      {
        path: "bookings",
        component: () => import("@/views/admin/AdminBookingsView.vue"),
        meta: { capability: "BOOKING_MANAGE", title: "Lịch booking" },
      },
      {
        path: "room-calendar",
        component: () => import("@/views/shared/RoomCalendarView.vue"),
        meta: { grant: "BOOKING_APPROVE", title: "Lịch phòng" },
      },
      {
        path: "staff-schedule",
        component: () => import("@/views/admin/AdminStaffScheduleView.vue"),
        meta: { capability: "STAFF_MANAGE", title: "Lịch làm việc nhân viên" },
      },
      {
        path: "finance",
        component: () => import("@/views/admin/AdminFinanceView.vue"),
        meta: { capability: "FINANCE_MANAGE", title: "Tài chính & khiếu nại" },
      },
      {
        path: "staff",
        component: () => import("@/views/admin/AdminStaffView.vue"),
        meta: { capability: "EMPLOYEE_PERMISSIONS_MANAGE", title: "Quản lý nhân viên" },
      },
      {
        path: "settings",
        component: () => import("@/views/admin/AdminSettingsView.vue"),
        meta: { capability: "SYSTEM_MANAGE", title: "Cài đặt hệ thống" },
      },
      {
        path: "account",
        component: () => import("@/views/shared/AccountSettingsView.vue"),
        meta: { title: "Tài khoản của bạn" },
      },
      {
        path: "staff-kpi",
        component: () => import("@/views/admin/AdminStaffKpiView.vue"),
        meta: { capability: "REPORT_VIEW", title: "KPI nhân viên" },
      },
      {
        path: "reports",
        component: () => import("@/views/admin/AdminReportsView.vue"),
        meta: { capability: "REPORT_VIEW", title: "Báo cáo" },
      },
      {
        path: "customer-risk",
        component: () => import("@/views/admin/AdminCustomerRiskView.vue"),
        meta: { capability: "CUSTOMER_RISK_MANAGE", title: "Khách cần lưu ý" },
      },
      {
        path: "services",
        component: () => import("@/views/admin/AdminServicesView.vue"),
        meta: { capability: "SYSTEM_MANAGE", title: "Dịch vụ & combo" },
      },
      {
        path: "shifts-slots",
        component: () => import("@/views/admin/AdminShiftsSlotsView.vue"),
        meta: { capability: "SYSTEM_MANAGE", title: "Ca & slot" },
      },
      {
        path: "email-outbox",
        name: "admin-email-outbox",
        component: () => import("@/views/admin/AdminEmailOutboxView.vue"),
        meta: { capability: "EMAIL_OUTBOX_MANAGE", title: "Hàng đợi email" },
      },
    ],
  },
  {
    path: "/:pathMatch(.*)*",
    component: () => import("@/views/NotFoundView.vue"),
    meta: { title: "Không tìm thấy trang" },
  },
];
const router = createRouter({
  history: createWebHistory(),
  routes,
  scrollBehavior: () => ({ top: 0 }),
});
router.beforeEach(async (to) => {
  const auth = useAuthStore();
  await auth.initAuth();
  document.title = (to.meta.title || "PetSpa") + " · PetSpa & Hotel";
  if (to.meta.requiresAuth && auth.sessionStatus === "unavailable") return true;
  if (to.meta.requiresAuth && !auth.isAuthenticated)
    return { path: "/login", query: { redirect: to.fullPath } };
  const home = resolveHomeRoute(auth.user);
  if (to.meta.guestOnly && auth.isAuthenticated) return home;
  if (
    (to.meta.roles && !to.meta.roles.includes(auth.user?.vaiTro)) ||
    (to.meta.capability && !auth.can(to.meta.capability)) ||
    (to.meta.grant && !hasExplicitGrant(auth.user, to.meta.grant))
  )
    // denied=1 lets AppLayout explain the redirect; home itself never gets it (no loop).
    return to.path === home ? home : { path: home, query: { denied: "1" } };
});
export default router;
