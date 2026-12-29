<template>
  <div class="booking-detail space-y-4">
    <!-- 1. Tên khách, trạng thái, mã đơn, cảnh báo -->
    <div class="space-y-2">
      <div class="flex flex-wrap items-center gap-2">
        <h3 v-if="customerName" class="break-words text-base font-extrabold text-slate-900">{{ customerName }}</h3>
        <StatusBadge domain="BookingState" :value="displayState(booking)" />
        <span class="text-xs font-bold tabular-nums text-stone-500">{{ booking.trackingCode }}</span>
      </div>
      <CustomerRiskBadge :warning="booking.canhBao" />
    </div>

    <div v-if="error" ref="errorSummary" role="alert" tabindex="-1" class="error space-y-1">
      <p class="font-semibold">{{ error }}</p>
      <ul v-if="errors.length" class="list-disc pl-5 text-xs">
        <li v-for="(item, i) in errors" :key="i">{{ item.message ?? item }}</li>
      </ul>
    </div>
    <p v-if="message" role="status" class="success">{{ message }}</p>
    <p v-if="anyUncertain" role="status" class="rounded-xl border border-amber-200 bg-pastel-amber px-3 py-2 text-sm font-semibold text-amber-900">
      Chưa rõ kết quả. Thử lại cùng yêu cầu trước khi thao tác khác.
    </p>

    <!-- 2. Lịch hẹn, điện thoại (bấm để gọi), tạm tính, cọc -->
    <dl class="booking-facts grid gap-x-4 gap-y-2 rounded-2xl border border-app-border bg-app-subtle p-4 text-sm">
      <div v-if="bookingTimeRange">
        <dt class="text-xs font-bold uppercase tracking-wider text-stone-500">Lịch hẹn</dt>
        <dd class="mt-0.5 font-semibold tabular-nums text-slate-900">{{ bookingTimeRange }}</dd>
      </div>
      <div v-if="customerPhone">
        <dt class="text-xs font-bold uppercase tracking-wider text-stone-500">Điện thoại</dt>
        <dd class="mt-0.5">
          <a
            :href="`tel:${customerPhone}`"
            class="-my-2.5 inline-flex min-h-11 items-center font-bold tabular-nums text-primary-700 underline decoration-primary-300 underline-offset-2 hover:text-primary-800"
          >
            {{ customerPhone }}
          </a>
        </dd>
      </div>
      <div>
        <dt class="text-xs font-bold uppercase tracking-wider text-stone-500">Tạm tính</dt>
        <dd class="mt-0.5 font-extrabold tabular-nums text-slate-900">{{ money(booking.tongTamTinh ?? booking.tongTienTamTinh) }}</dd>
      </div>
    </dl>

    <section v-if="booking.tienCoc" data-testid="booking-deposit-panel" class="panel space-y-3">
      <h3>Tiền cọc · {{ formatEnumLabel("DepositRequestState", booking.tienCoc.trangThaiYeuCau) }}</h3>
      <p class="text-sm">
        Yêu cầu: {{ money(booking.tienCoc.soTienYeuCau) }} · Thực nhận: {{ money(booking.tienCoc.thucNhan) }} · Khấu trừ: {{ money(booking.tienCoc.khauTru) }} · Đã hoàn: {{ money(booking.tienCoc.daHoan) }}
      </p>
      <p v-if="canShowLateDeposit" data-testid="late-deposit-warning" role="alert" class="rounded-xl border border-amber-200 bg-pastel-amber px-3 py-2 text-xs font-semibold text-amber-900">
        Tiền đến muộn, không khôi phục giữ chỗ, tạo lệnh chờ hoàn.
      </p>
      <form
        v-if="canShowInlineDeposit"
        data-testid="inline-deposit-form"
        class="form-grid"
        @submit.prevent="confirmDeposit"
      >
        <label class="label">Số tiền thực nhận (VND) *<input v-model.number="depositForm.soTien" data-testid="deposit-amount" type="number" min="1" step="1" class="field" required :disabled="locked" /></label>
        <label class="label">Phương thức *<select v-model="depositForm.phuongThuc" data-testid="deposit-method" class="field" :disabled="locked"><option value="BANK_TRANSFER">Chuyển khoản</option><option value="CASH">Tiền mặt</option></select></label>
        <label class="label">Ngân hàng{{ depositForm.phuongThuc === 'BANK_TRANSFER' ? ' *' : '' }}<input v-model="depositForm.nganHang" data-testid="deposit-bank" class="field" maxlength="100" :required="depositForm.phuongThuc === 'BANK_TRANSFER'" :disabled="locked" /></label>
        <label class="label">Mã giao dịch{{ depositForm.phuongThuc === 'BANK_TRANSFER' ? ' *' : '' }}<input v-model="depositForm.maGiaoDich" data-testid="deposit-ref" class="field" maxlength="150" :required="depositForm.phuongThuc === 'BANK_TRANSFER'" :disabled="locked" /></label>
        <label class="label form-wide">Ghi chú<input v-model="depositForm.ghiChu" class="field" :disabled="locked" /></label>
        <button type="submit" class="btn-primary form-wide justify-self-start" :disabled="busy">{{ depositUncertain ? 'Thử lại thu cọc' : canShowLateDeposit ? 'Xác nhận tiền muộn' : 'Xác nhận thu cọc' }}</button>
      </form>
    </section>

    <ConfirmReasonDialog
      :visible="cancelDialogOpen"
      :title="cancelDialogTitle"
      :description="cancelDialogDescription"
      :reason-label="cancelType === 'NO_SHOW' ? 'Ghi chú bổ sung (tùy chọn)' : 'Lý do hủy đơn'"
      :placeholder="cancelType === 'NO_SHOW' ? 'Nhập ghi chú (nếu có)...' : 'Nhập lý do cụ thể...'"
      :confirm-label="cancelUncertain ? 'Thử lại hủy đơn' : 'Xác nhận hủy đơn'"
      :reason-required="cancelType !== 'NO_SHOW'"
      :max-length="cancelType === 'NO_SHOW' ? 979 : 1000"
      :busy="cancelBusy"
      :uncertain="cancelUncertain"
      :error="cancelDialogError"
      @update:visible="closeCancelDialog"
      @confirm="submitCancelConfirmed"
    />

    <ConfirmReasonDialog
      :visible="reasonDialog.open"
      :title="reasonDialog.title"
      :description="reasonDialog.description"
      :reason-label="reasonDialog.reasonLabel"
      :placeholder="reasonDialog.placeholder"
      :confirm-label="reasonDialog.confirmLabel"
      :reason-required="reasonDialog.required"
      :busy="reasonDialog.busy"
      :uncertain="reasonDialog.uncertain"
      :error="reasonDialog.error"
      @update:visible="closeReasonDialog"
      @confirm="submitReasonDialog"
    />

    <!-- 3. Từng bé: loài, size, cân nặng, dị ứng, rồi các thao tác hiện có -->
    <article
      v-for="pet in booking.thuCung"
      :key="pet.maChiTietDon"
      :ref="el => setPetArticleRef(pet.maChiTietDon, el)"
      :data-pet-id="pet.maChiTietDon"
      :data-testid="`pet-article-${pet.maChiTietDon}`"
      :tabindex="resolvedFocusPetId === pet.maChiTietDon ? -1 : undefined"
      class="panel space-y-3"
      :class="{ 'border-primary-500 ring-2 ring-primary-500/20': resolvedFocusPetId === pet.maChiTietDon }"
    >
      <div class="space-y-1.5">
        <div class="flex flex-wrap items-center justify-between gap-2">
          <h3 class="break-words">{{ pet.tenThuCung }} · {{ formatEnumLabel("PetCareState", pet.trangThai) }}</h3>
          <span class="text-xs font-semibold text-stone-600">
            {{ petFacts(pet) }}<template v-if="pet.canNangChot != null"> · {{ pet.canNangChot }} kg</template>
          </span>
        </div>

        <div
          :data-testid="`pet-allergy-${pet.maChiTietDon}`"
          :class="
            hasAllergyNote(pet)
              ? 'rounded-xl border border-rose-200 bg-rose-50 px-3 py-2 text-xs text-rose-900 space-y-0.5'
              : 'text-xs text-stone-600'
          "
        >
          <template v-if="hasAllergyNote(pet)">
            <span class="font-bold">Dị ứng:</span>
            <p v-for="(line, idx) in allergyLines(pet, detailState)" :key="idx" class="break-words">{{ line }}</p>
          </template>
          <template v-else>
            <span>Dị ứng: {{ allergyLines(pet, detailState)[0] }}</span>
          </template>
        </div>
      </div>

      <p v-if="pet.maLoaiPhong" class="text-sm text-stone-800">Phòng: <strong class="font-semibold">{{ roomNames[pet.maLoaiPhong] ?? pet.tenLoaiPhong ?? "Phòng lưu trú" }}</strong></p>
      <ul v-if="pet.dichVu.length" class="divide-y divide-app-border border-y border-app-border text-sm">
        <li v-for="svc in pet.dichVu" :key="svc.maDichVuTrongDon" class="flex items-start justify-between gap-3 py-2.5">
          <div class="min-w-0">
            <p class="break-words font-semibold text-slate-900">{{ svc.tenDichVu }}</p>
            <p v-if="svc.ngay || svc.tenCa" class="text-xs tabular-nums text-stone-600">{{ [svc.ngay ? dateLabel(svc.ngay) : '', svc.tenCa].filter(Boolean).join(' · ') }}</p>
          </div>
          <div class="flex shrink-0 flex-col items-end gap-1.5">
            <span class="text-xs font-semibold text-stone-600">{{ formatEnumLabel("OrderServiceState", svc.trangThai) }}</span>
            <button
              v-if="svc.laPhatSinh === true && svc.trangThai === 'CHO_THUC_HIEN' && !hasActiveInvoice && auth.can('PET_CANCEL_LINE')"
              type="button"
              class="btn text-xs"
              :data-testid="`cancel-extra-${svc.maDichVuTrongDon}`"
              :disabled="locked"
              @click="promptCancelExtra(svc)"
            >Hủy dịch vụ</button>
          </div>
        </li>
      </ul>
      <p v-if="pet.tenNhanVienPhuTrach || pet.soDemChot != null" class="muted">
        {{ [pet.tenNhanVienPhuTrach && `Phụ trách: ${pet.tenNhanVienPhuTrach}`, pet.soDemChot != null && `Số đêm chốt: ${pet.soDemChot}`].filter(Boolean).join(" · ") }}
      </p>

      <div class="flex flex-wrap gap-2">
        <button
          v-if="['CONFIRMED','IN_PROGRESS'].includes(booking.trangThai) && pet.trangThai === 'NOT_ARRIVED' && auth.can('CHECKIN_PERFORM')"
          :ref="el => setActionBtnRef(`checkin-${pet.maChiTietDon}`, el)"
          class="btn"
          :data-testid="`checkin-${pet.maChiTietDon}`"
          :disabled="locked"
          @click="openIntake(pet)"
        >Tiếp nhận {{ pet.tenThuCung }}</button>
        <p v-if="checkinErrors[pet.maChiTietDon]" role="alert" :data-testid="`checkin-error-${pet.maChiTietDon}`" class="text-sm text-rose-700">{{ checkinErrors[pet.maChiTietDon] }}</p>
        <button
          v-if="['WAITING','IN_PROGRESS','PAUSED'].includes(pet.trangThai) && auth.can('CHECKIN_PERFORM')"
          :ref="el => setActionBtnRef(`reassign-${pet.maChiTietDon}`, el)"
          type="button"
          class="btn"
          :data-testid="`reassign-${pet.maChiTietDon}`"
          :disabled="locked"
          @click="openReassign(pet)"
        >Đổi KTV</button>
        <button
          v-if="['WAITING','IN_PROGRESS','PAUSED'].includes(pet.trangThai) && !hasActiveInvoice && auth.can('INVOICE_CREATE')"
          :ref="el => setActionBtnRef(`extra-${pet.maChiTietDon}`, el)"
          type="button"
          class="btn"
          :data-testid="`add-extra-${pet.maChiTietDon}`"
          :disabled="locked"
          @click="openExtra(pet)"
        >Thêm dịch vụ phát sinh</button>
        <button
          v-if="canShowEarlyReady(pet)"
          :ref="el => setActionBtnRef(`early-ready-${pet.maChiTietDon}`, el)"
          type="button"
          class="btn"
          :data-testid="`early-ready-${pet.maChiTietDon}`"
          :disabled="locked || !pet.maBangChungSanSang"
          :title="!pet.maBangChungSanSang ? 'Cần KTV gửi nhật ký xác nhận hoàn tất sớm (E18) trước' : undefined"
          @click="openEarlyReady(pet)"
        >Chốt sẵn sàng đón sớm</button>
        <button
          v-if="!['DONE','CANCELLED'].includes(pet.trangThai) && !hasActiveInvoice && auth.isAdmin && hasExplicitGrant(auth.user, 'PET_CANCEL_LINE')"
          :ref="el => setActionBtnRef(`cancel-pet-${pet.maChiTietDon}`, el)"
          type="button"
          class="btn"
          :data-testid="`cancel-pet-${pet.maChiTietDon}`"
          :disabled="locked"
          @click="openCancelPet(pet)"
        >Hủy riêng thú cưng</button>
        <button
          v-if="pet.trangThai === 'READY' && remainingActivePetsCount > 1 && auth.isAdmin && hasExplicitGrant(auth.user, 'EARLY_HANDOVER_APPROVE')"
          type="button"
          class="btn"
          :data-testid="`early-handover-${pet.maChiTietDon}`"
          :disabled="locked"
          @click="promptEarlyHandover(pet)"
        >Duyệt nhận sớm</button>
        <button
          v-if="pet.trangThai === 'CANCELLED' && !pet.traLaiAt && auth.can('PET_HANDOVER')"
          type="button"
          class="btn"
          :data-testid="`return-cancelled-${pet.maChiTietDon}`"
          :disabled="locked"
          @click="submitReturnCancelled(pet)"
        >Trả thú cưng đã hủy</button>
        <button
          v-if="pet.trangThai === 'CANCELLED' && !pet.traLaiAt && auth.isAdmin && hasExplicitGrant(auth.user, 'PET_HANDOVER')"
          type="button"
          class="btn"
          :data-testid="`return-cancelled-pre-settlement-${pet.maChiTietDon}`"
          :disabled="locked"
          @click="openReturnCancelledEarly(pet)"
        >Trả trước quyết toán (Admin)</button>
      </div>
      <p
        v-if="canShowEarlyReady(pet) && !pet.maBangChungSanSang"
        :data-testid="`early-ready-missing-proof-${pet.maChiTietDon}`"
        class="text-xs text-amber-800"
      >Chưa có bằng chứng hoàn tất sớm (E18) từ KTV — cần KTV gửi nhật ký xác nhận trước khi chốt đón sớm.</p>

      <!-- Form chốt đón sớm inline bên trong article đúng pet -->
      <form v-if="earlyReadyTargetId === pet.maChiTietDon && canShowEarlyReady(pet)" data-testid="early-ready-form" class="space-y-3 rounded-xl border border-primary-200 bg-primary-50/40 p-4" @submit.prevent="submitEarlyReady">
        <div class="flex flex-wrap items-center justify-between gap-2">
          <h4>Chốt sẵn sàng đón sớm · {{ pet.tenThuCung }}</h4>
          <span class="text-xs text-stone-600">Bằng chứng E18: #{{ pet.maBangChungSanSang }}</span>
        </div>
        <p v-if="earlyReadyStaleNotice" role="alert" data-testid="early-ready-stale-notice" class="text-sm font-medium text-rose-800">
          {{ earlyReadyStaleNotice }}
        </p>
        <div class="space-y-1 text-sm" data-testid="early-ready-drop-summary">
          <p class="font-medium">Các buổi còn chờ sẽ bỏ ({{ pendingServicesFor(pet).length }}):</p>
          <ul v-if="pendingServicesFor(pet).length" class="list-disc pl-5">
            <li v-for="svc in pendingServicesFor(pet)" :key="svc.maDichVuTrongDon">
              {{ svc.tenDichVu }}
              <span v-if="svc.ngay || svc.tenCa"> ({{ [svc.ngay ? dateLabel(svc.ngay) : '', svc.tenCa].filter(Boolean).join(' · ') }})</span>
              <span v-if="svc.giaChot != null"> · -{{ money(svc.giaChot) }}</span>
            </li>
          </ul>
          <p v-else class="muted">Không còn buổi nào chờ thực hiện.</p>
          <p class="font-semibold">Tổng số tiền giảm dự kiến: {{ money(earlyReadyDropAmount(pet)) }}</p>
        </div>
        <label class="label">Lý do chốt đón sớm *<input v-model="earlyReadyForm.lyDo" data-testid="early-ready-reason" class="field" maxlength="1000" required :disabled="locked" /></label>
        <div class="flex gap-2">
          <button type="submit" class="btn-primary" :disabled="busy || !pet.maBangChungSanSang">{{ earlyReadyUncertain ? 'Thử lại chốt đón sớm' : 'Xác nhận chốt đón sớm' }}</button>
          <button type="button" class="btn" :disabled="busy || earlyReadyUncertain" @click="closeEarlyReady">Đóng</button>
        </div>
      </form>

      <!-- Form hủy riêng thú cưng inline -->
      <form v-if="cancelPetTarget?.maChiTietDon === pet.maChiTietDon" data-testid="cancel-pet-form" class="space-y-3 rounded-xl border border-rose-200 bg-rose-50/40 p-4" @submit.prevent="submitCancelPet">
        <h4>Hủy riêng {{ pet.tenThuCung }}</h4>
        <fieldset :disabled="locked" class="form-grid">
          <label class="label form-wide">Lý do hủy *<input v-model="cancelPetForm.lyDo" data-testid="cancel-pet-reason" class="field" maxlength="1000" required /></label>
          <label v-if="pet.maLoaiPhong" class="label">Số đêm đã ở<input v-model.number="cancelPetForm.soDemDaO" type="number" min="0" step="1" class="field" /></label>
        </fieldset>
        <div class="flex gap-2">
          <button type="submit" class="btn-danger" :disabled="busy">{{ cancelPetUncertain ? 'Thử lại hủy thú cưng' : 'Xác nhận hủy thú cưng' }}</button>
          <button type="button" class="btn" :disabled="busy || cancelPetUncertain" @click="closeCancelPet">Đóng</button>
        </div>
      </form>

      <!-- Form đổi KTV inline -->
      <form v-if="reassignPetTarget?.maChiTietDon === pet.maChiTietDon" data-testid="reassign-form" class="space-y-3 border-t border-app-border pt-4" @submit.prevent="submitReassign">
        <h4>Phân công lại KTV cho {{ pet.tenThuCung }}</h4>
        <fieldset :disabled="locked || loading" class="form-grid">
          <label class="label">Ca thao tác *<select v-model.number="maCa" class="field" required @change="loadEmployees"><option value="">Chọn ca</option><option v-for="shift in shifts" :key="shift.maCa" :value="shift.maCa">{{ shift.tenCa }}</option></select></label>
          <AssigneeSelect v-model="reassignForm.maNhanVien" :candidates="employees" :shift="selectedShift" :loading="loading" label="Nhân viên mới" test-id="reassign-employee" />
          <label class="label form-wide">Lý do *<input v-model="reassignForm.lyDo" data-testid="reassign-reason" class="field" maxlength="1000" required /></label>
        </fieldset>
        <div class="flex gap-2">
          <button type="submit" class="btn-primary" :disabled="busy || loading">{{ reassignUncertain ? 'Thử lại đổi KTV' : 'Xác nhận đổi KTV' }}</button>
          <button type="button" class="btn" :disabled="busy || reassignUncertain" @click="closeReassign">Đóng</button>
        </div>
      </form>

      <!-- Form thêm dịch vụ phát sinh inline -->
      <form v-if="extraPetTarget?.maChiTietDon === pet.maChiTietDon" data-testid="extra-service-form" class="space-y-3 border-t border-app-border pt-4" @submit.prevent="submitExtra">
        <h4>Thêm dịch vụ phát sinh cho {{ pet.tenThuCung }}</h4>
        <div v-if="extraComboDuplicateWarning" data-testid="extra-combo-warning" role="alert" class="rounded-xl border border-amber-200 bg-pastel-amber px-3 py-2 text-xs font-semibold text-amber-900 space-y-2">
          <p>{{ extraComboDuplicateWarning }}</p>
          <label class="flex items-center gap-2 font-medium">
            <input v-model="extraForm.xacNhanTrungCombo" data-testid="extra-combo-confirm" type="checkbox" />
            <span>Tôi xác nhận khách vẫn muốn mua thêm dịch vụ lẻ này ngoài combo</span>
          </label>
        </div>
        <p v-else-if="petHasCombo" data-testid="extra-combo-hint" class="rounded-xl border border-amber-200 bg-pastel-amber px-3 py-2 text-xs font-medium text-amber-900">
          Thú cưng đang có Combo: hãy xác nhận kỹ trước khi thêm dịch vụ phát sinh riêng.
        </p>
        <fieldset :disabled="locked" class="form-grid">
          <label class="label">Dịch vụ lẻ<select v-model="extraForm.maDichVu" data-testid="extra-service" class="field" @change="onExtraServiceChange"><option value="">Không chọn</option><option v-for="s in catalogServices" :key="s.id" :value="s.id">{{ s.tenDichVu }}</option></select></label>
          <label class="label">Hoặc Combo<select v-model="extraForm.maCombo" data-testid="extra-combo" class="field" @change="onExtraComboChange"><option value="">Không chọn</option><option v-for="c in catalogCombos" :key="c.id" :value="c.id">{{ c.tenCombo }}</option></select></label>
          <label class="label">Khung giờ thực hiện *<select v-model.number="extraForm.maKhungGio" data-testid="extra-slot" class="field" required><option value="">Chọn ca</option><option v-for="s in extraShifts" :key="s.maCa" :value="s.maKhungGio" :disabled="!s.maKhungGio">{{ s.tenCa }}</option></select></label>
          <label class="label">Lý do phát sinh *<input v-model="extraForm.lyDo" data-testid="extra-reason" class="field" maxlength="1000" required /></label>
        </fieldset>
        <div class="flex gap-2">
          <button type="submit" class="btn-primary" :disabled="busy || (Boolean(extraComboDuplicateWarning) && !extraForm.xacNhanTrungCombo)">{{ extraUncertain ? 'Thử lại thêm dịch vụ' : 'Lưu dịch vụ phát sinh' }}</button>
          <button type="button" class="btn" :disabled="busy || extraUncertain" @click="closeExtra">Đóng</button>
        </div>
      </form>

      <!-- Form tiếp nhận inline -->
      <form v-if="intakePet?.maChiTietDon === pet.maChiTietDon" data-testid="checkin-form" class="space-y-4 border-t border-app-border pt-4" novalidate :aria-busy="busy || loading" @submit.prevent="checkIn">
        <h4>Tiếp nhận {{ pet.tenThuCung }}</h4>
        <div class="flex gap-2">
          <button type="button" class="btn" :disabled="locked || loading" @click="loadReferences">Tải lại ca và danh mục</button>
          <button type="button" class="btn" :disabled="busy || intakeUncertain" @click="closeIntake">Đóng</button>
        </div>
        <p v-if="loading" role="status">Đang tải dữ liệu tiếp nhận…</p>
        <p v-if="!loading && !shifts.length" role="status">Không có ca thao tác hiện tại. Chưa thể tiếp nhận bình thường.</p>
        <fieldset :disabled="locked || loading" class="form-grid">
          <legend>Thông tin thực tế, do người tiếp nhận xác nhận</legend>
          <label class="label">Ca thao tác hiện tại *<select v-model.number="maCa" class="field" required @change="loadEmployees"><option value="">Chọn ca</option><option v-for="shift in shifts" :key="shift.maCa" :value="shift.maCa">{{ shift.tenCa }}</option></select></label>
          <AssigneeSelect v-model="form.maNhanVien" :candidates="employees" :shift="selectedShift" :loading="loading" label="Nhân viên phụ trách" test-id="employee" />
          <label class="label">Cân nặng thực tế (kg) *<input v-model.number="form.canNangThucTe" data-testid="weight" class="field" type="number" min="0.1" max="150" step="0.1" required /></label>
          <label class="label">Tình trạng lông *<select v-model="form.tinhTrangLong" data-testid="fur" class="field" required><option value="">Chọn tình trạng lông</option><option v-for="item in fur" :key="item.ma" :value="item.ma">{{ item.ten }}</option></select></label>
          <label class="label">Sức khỏe lúc tiếp nhận *<textarea v-model="form.ghiChuSucKhoe" data-testid="health" class="field" maxlength="1000" required /></label>
          <label class="label">Quyết định giá *<select v-model="form.quyetDinhGia" data-testid="price" class="field" required><option value="">Chọn sau khi trao đổi với khách</option><option value="SIZE_THUC_TE">Tính theo size thực tế</option><option value="THU_GON">Thu gọn dịch vụ</option></select></label>
          <label v-if="form.quyetDinhGia === 'THU_GON'" class="label">Nội dung thu gọn *<textarea v-model="form.noiDungThuGon" class="field" required maxlength="1000" /></label>
          <label class="label">Ảnh tiếp nhận *<input data-testid="intake-photo" type="file" accept="image/jpeg,image/png,image/webp" required @change="setPhoto" /></label>
          <label class="label">Mã hồ sơ tiêm (nếu có)<input v-model.number="form.maHoSoTiemChung" class="field" type="number" min="1" /></label>
          <label class="flex items-start gap-2"><input v-model="form.xacNhanGiayHopLe" data-testid="vaccine-valid" type="checkbox" />Đã kiểm tra giấy tiêm chủng hợp lệ</label>
          <label v-if="form.xacNhanGiayHopLe" class="label form-wide">Lý do xác minh giấy tiêm (bắt buộc nếu giấy thiếu hạn)<textarea v-model="form.lyDoXacMinh" data-testid="vaccine-verify-reason" class="field" rows="2" maxlength="1000" placeholder="Ghi rõ khi giấy tiêm thiếu ngày hết hạn..." /></label>
          <label class="flex items-start gap-2"><input v-model="form.xacNhanKhach" data-testid="consent" type="checkbox" required />Khách đã đồng thuận với dịch vụ và quyết định giá</label>
        </fieldset>
        <button type="submit" class="btn-primary" :disabled="busy || loading || reviewUncertain">{{ intakeUncertain ? 'Thử lại yêu cầu tiếp nhận' : 'Xác nhận tiếp nhận' }}</button>
      </form>
    </article>

    <!-- 4. Phụ phí và hóa đơn -->
    <LiveBookingFeesPanel :booking="booking" @changed="$emit('changed', $event)" @busy="$emit('busy', $event)" />
    <LiveSpaInvoice :booking="booking" @changed="$emit('changed', $event)" @busy="$emit('busy', $event)" />

    <!-- 5. Thao tác khác, đóng sẵn -->
    <details
      v-if="canReschedule || canCancelConfirmed"
      data-testid="detail-more"
      :open="rescheduleUncertain || cancelUncertain"
      class="booking-more rounded-2xl border border-app-border bg-app-surface p-4"
    >
      <summary class="flex min-h-11 cursor-pointer list-none items-center justify-between gap-2 text-sm font-bold text-stone-800">
        <span>Thao tác khác</span>
        <ChevronDown :size="16" class="text-stone-500" aria-hidden="true" />
      </summary>
      <div class="mt-3 space-y-4">
        <form v-if="canReschedule" data-testid="reschedule-form" class="space-y-3 rounded-xl border border-app-border bg-app-subtle p-4" @submit.prevent="reschedule">
          <h3>Dời lịch hẹn</h3>
          <fieldset :disabled="locked" class="form-grid">
            <label class="label">Ngày nhận mới *<input v-model="rescheduleForm.ngay" data-testid="reschedule-date" class="field" type="date" required @change="loadRescheduleShifts" /></label>
            <label class="label">Ca mới *<select v-model.number="rescheduleForm.maKhungGio" data-testid="reschedule-slot" class="field" required><option value="">Chọn ca</option><option v-for="s in rescheduleShifts" :key="s.maCa" :value="s.maKhungGio" :disabled="!s.moNhanKhach || !s.maKhungGio">{{ s.tenCa }} · {{ s.gioBatDau }}–{{ s.gioKetThuc }}</option></select></label>
            <label class="label">Ngày trả mới *<input v-model="rescheduleForm.ngayTra" data-testid="reschedule-checkout" class="field" type="date" required /></label>
            <label class="label">Lý do dời lịch *<input v-model="rescheduleForm.lyDo" data-testid="reschedule-reason" class="field" maxlength="1000" required /></label>
          </fieldset>
          <button type="submit" class="btn" :disabled="busy">{{ rescheduleUncertain ? 'Thử lại dời lịch' : 'Xác nhận dời lịch' }}</button>
        </form>

        <div v-if="canCancelConfirmed" data-testid="danger-zone">
          <section data-testid="confirmed-cancel-section" class="space-y-3 rounded-xl border border-rose-200 bg-rose-50/40 p-4">
            <h3>Hủy đơn / Khách không đến (No-show)</h3>
            <label class="label">
              Loại hủy *
              <select v-model="cancelType" data-testid="cancel-type-select" class="field" :disabled="locked">
                <option value="">Chọn loại hủy</option>
                <option value="NO_SHOW" :disabled="noShowDisabled">{{ formatEnumLabel("CancellationType", "NO_SHOW") }}</option>
                <option value="STAFF_CANCELLED" :disabled="staffCancelDisabled">{{ formatEnumLabel("CancellationType", "STAFF_CANCELLED") }}</option>
                <option value="CUSTOMER_CANCELLED" :disabled="staffCancelDisabled">{{ formatEnumLabel("CancellationType", "CUSTOMER_CANCELLED") }}</option>
              </select>
            </label>
            <p v-if="noShowDisabled && noShowHint" class="text-xs text-stone-600">{{ noShowHint }}</p>
            <p v-if="staffCancelDisabled" class="text-xs text-stone-600">Cần Admin hủy trong vòng 2 giờ trước giờ hẹn</p>
            <button
              type="button"
              class="btn-danger"
              data-testid="open-cancel-dialog"
              :disabled="locked || !canSubmitCancelType"
              @click="openCancelDialog"
            >
              {{ cancelUncertain ? "Thử lại hủy đơn" : "Tiếp tục hủy đơn" }}
            </button>
          </section>
        </div>
      </div>
    </details>

    <!-- Chân khung cố định cho đơn PENDING duyệt được -->
    <div
      v-if="canReview"
      data-testid="detail-footer"
      class="sticky bottom-0 z-10 -mx-1 border-t border-app-border bg-app-surface px-1 pt-3 pb-1"
    >
      <form
        v-if="rejectOpen || (reviewUncertain && reviewDecision === 'CANCELLED')"
        data-testid="reject-form"
        class="space-y-3"
        @submit.prevent="review('CANCELLED')"
      >
        <label class="label">
          Lý do từ chối, khách sẽ nhận qua email
          <textarea
            v-model="rejection"
            data-testid="reject-reason"
            class="field"
            rows="3"
            :disabled="locked"
            maxlength="1000"
          />
        </label>
        <div class="flex flex-wrap gap-2">
          <button v-if="reviewUncertain" type="submit" class="btn-danger flex-1" :disabled="busy || intakeUncertain">
            Thử lại từ chối đơn
          </button>
          <template v-else>
            <button type="submit" class="btn-danger flex-1" :disabled="busy || intakeUncertain">Từ chối đơn</button>
            <button type="button" class="btn" :disabled="busy || intakeUncertain" @click="rejectOpen = false">Quay lại</button>
          </template>
        </div>
      </form>

      <form v-else class="space-y-2" @submit.prevent="review('CONFIRMED')">
        <p v-if="waitingDeposit && !reviewUncertain" class="text-xs font-semibold text-amber-800">
          Chờ đủ cọc
        </p>
        <div class="flex flex-wrap gap-2">
          <button
            v-if="reviewUncertain"
            type="submit"
            class="btn-primary flex-1"
            :disabled="busy || intakeUncertain"
          >
            Thử lại xác nhận đơn
          </button>
          <template v-else>
            <button
              type="button"
              data-testid="open-reject"
              class="btn"
              :disabled="busy || intakeUncertain"
              @click="rejectOpen = true"
            >
              Từ chối
            </button>
            <button
              type="submit"
              data-testid="confirm-booking"
              class="btn-primary flex-1"
              :disabled="busy || intakeUncertain || waitingDeposit"
            >
              Xác nhận đơn
            </button>
          </template>
        </div>
      </form>
    </div>
  </div>
</template>

<script setup>
import { computed, nextTick, ref, watch } from "vue";
import { ChevronDown } from "lucide-vue-next";
import { useAuthStore } from "@/stores/auth";
import { bookingService } from "@/services/api/bookingService";
import { catalogService } from "@/services/api/catalogService";
import { financeService } from "@/services/api/financeService";
import { useSpaCommand } from "@/composables/useSpaCommand";
import { validateImage } from "@/utils/bookingRules";
import { allergyLines, displayState, needsDeposit, petFacts } from "@/utils/bookingCalendar";
import { formatCurrency as money, formatEnumLabel } from "@/utils/formatters";
import { dateLabel, localDate, localHourMinute } from "@/utils/dates";
import { hasExplicitGrant } from "@/utils/permissions";
import StatusBadge from "@/components/shared/StatusBadge.vue";
import AssigneeSelect from "@/components/care/AssigneeSelect.vue";
import ConfirmReasonDialog from "@/components/shared/ConfirmReasonDialog.vue";
import CustomerRiskBadge from "./CustomerRiskBadge.vue";
import LiveBookingFeesPanel from "./LiveBookingFeesPanel.vue";
import LiveSpaInvoice from "./LiveSpaInvoice.vue";

const props = defineProps({
  booking: { type: Object, required: true },
  focusPetId: { type: Number, default: null },
  detailState: { type: String, default: "ready" },
});
const emit = defineEmits(["changed", "busy"]);
const customerName = computed(
  () => props.booking.khachHang?.tenKhachHang ?? props.booking.khachHang?.hoTen ?? props.booking.lienHe?.hoTen ?? "",
);
const customerPhone = computed(
  () => props.booking.khachHang?.soDienThoai ?? props.booking.lienHe?.soDienThoai ?? "",
);
const bookingTimeRange = computed(() => {
  const startRaw = props.booking.batDauDuKien ?? props.booking.thoiGianBatDau;
  const endRaw = props.booking.ketThucDuKien;
  if (!startRaw) return "";
  const startDate = new Date(startRaw);
  if (!Number.isFinite(startDate.getTime())) return "";
  const d = dateLabel(localDate(startDate));
  const startHm = localHourMinute(startDate);
  const endDate = endRaw ? new Date(endRaw) : null;
  const endHm = endDate && Number.isFinite(endDate.getTime()) ? localHourMinute(endDate) : "";
  return endHm ? `${d} · ${startHm}–${endHm}` : `${d} · ${startHm}`;
});
const hasAllergyNote = (pet) => Boolean(pet?.ghiChuDiUng?.trim() || pet?.ghiChuDiUngTheoDon?.trim());
const resolvedFocusPetId = computed(() => props.focusPetId ?? props.booking.focusPetId ?? null);
const petArticleRefs = new Map();
function setPetArticleRef(petId, el) {
  if (el) petArticleRefs.set(petId, el);
  else petArticleRefs.delete(petId);
}
watch(
  [resolvedFocusPetId, () => props.booking.thuCung],
  async ([petId]) => {
    if (!petId) return;
    await nextTick();
    const el = petArticleRefs.get(petId);
    el?.scrollIntoView?.({ block: "nearest" });
    el?.focus?.();
  },
  { immediate: true },
);

const auth = useAuthStore();
const intake = useSpaCommand();
const approval = useSpaCommand();
const rescheduleCmd = useSpaCommand();
const cancelCmd = useSpaCommand();
const reassignCmd = useSpaCommand();
const extraCmd = useSpaCommand();
const cancelExtraCmd = useSpaCommand();
const depositCmd = useSpaCommand();
const cancelPetCmd = useSpaCommand();
const earlyHandoverCmd = useSpaCommand();
const earlyReadyCmd = useSpaCommand();
const returnCancelledCmd = useSpaCommand();

const { busy: intakeBusy, uncertain: intakeUncertain } = intake;
const { busy: reviewBusy, uncertain: reviewUncertain } = approval;
const { busy: rescheduleBusy, uncertain: rescheduleUncertain } = rescheduleCmd;
const { busy: cancelBusy, uncertain: cancelUncertain } = cancelCmd;
const { busy: reassignBusy, uncertain: reassignUncertain } = reassignCmd;
const { busy: extraBusy, uncertain: extraUncertain } = extraCmd;
const { busy: cancelExtraBusy, uncertain: cancelExtraUncertain } = cancelExtraCmd;
const { busy: depositBusy, uncertain: depositUncertain } = depositCmd;
const { busy: cancelPetBusy, uncertain: cancelPetUncertain } = cancelPetCmd;
const { busy: earlyBusy, uncertain: earlyUncertain } = earlyHandoverCmd;
const { busy: earlyReadyBusy, uncertain: earlyReadyUncertain } = earlyReadyCmd;
const { busy: returnBusy, uncertain: returnUncertain } = returnCancelledCmd;

const busy = computed(() =>
  intakeBusy.value || reviewBusy.value || rescheduleBusy.value || cancelBusy.value ||
  reassignBusy.value || extraBusy.value || cancelExtraBusy.value || depositBusy.value ||
  cancelPetBusy.value || earlyBusy.value || earlyReadyBusy.value || returnBusy.value,
);
watch(busy, value => { if (value) message.value = ""; }, { flush: "sync" });

const roomNames = ref({});
watch(() => props.booking.thuCung?.some(pet => pet.maLoaiPhong), async hasRoom => {
  if (!hasRoom || Object.keys(roomNames.value).length) return;
  try {
    const response = await catalogService.catalog();
    if (response?.success) roomNames.value = Object.fromEntries((response.data.rooms ?? []).map(room => [room.id, room.tenPhong]));
  } catch { /* keep generic label */ }
}, { immediate: true });

const anyUncertain = computed(() =>
  intakeUncertain.value || reviewUncertain.value || rescheduleUncertain.value ||
  cancelUncertain.value || reassignUncertain.value || extraUncertain.value || cancelExtraUncertain.value ||
  depositUncertain.value || cancelPetUncertain.value || earlyUncertain.value || earlyReadyUncertain.value || returnUncertain.value,
);
const locked = computed(() => busy.value || anyUncertain.value);

const actionBtnRefs = new Map();
function setActionBtnRef(key, el) {
  if (el) actionBtnRefs.set(key, el);
  else actionBtnRefs.delete(key);
}
async function restoreFocus(key) {
  await nextTick();
  actionBtnRefs.get(key)?.focus?.();
}
async function focusFirstInputInPet(petId, formTestId) {
  await nextTick();
  const article = petArticleRefs.get(petId);
  const el = article?.querySelector(`[data-testid="${formTestId}"] input:not([disabled]), [data-testid="${formTestId}"] select:not([disabled]), [data-testid="${formTestId}"] textarea:not([disabled])`);
  el?.focus?.();
}
function clearOpenPetForms() {
  intakePet.value = null;
  reassignPetTarget.value = null;
  extraPetTarget.value = null;
  cancelPetTarget.value = null;
  earlyReadyTargetId.value = null;
  earlyReadyStaleNotice.value = "";
}

const error = ref(""), errors = ref([]), errorSummary = ref(null), message = ref(""), rejection = ref("");
const reviewDecision = ref(null);
const rejectOpen = ref(false);
const canReview = computed(() => props.booking.trangThai === "PENDING" && auth.can("BOOKING_APPROVE"));
const waitingDeposit = computed(() => needsDeposit(props.booking));
watch(() => props.booking.maDon, () => {
  if (!reviewUncertain.value) {
    rejectOpen.value = false;
    rejection.value = "";
  }
});
const checkinErrors = ref({});

const cancelType = ref("");
const cancelDialogOpen = ref(false);
const cancelDialogError = ref("");
const canCancelConfirmed = computed(() =>
  props.booking.trangThai === "CONFIRMED" &&
  Array.isArray(props.booking.thuCung) &&
  props.booking.thuCung.every((pet) => pet.trangThai === "NOT_ARRIVED") &&
  auth.can("BOOKING_APPROVE"),
);
const noShowAllowedAtMs = computed(() => {
  if (!props.booking.mocCuoiCa) return null;
  const parsed = Date.parse(props.booking.mocCuoiCa);
  return Number.isFinite(parsed) ? parsed + 30 * 60 * 1000 : null;
});
const noShowDisabled = computed(() => {
  if (cancelUncertain.value) return false;
  if (noShowAllowedAtMs.value === null) return false;
  return Date.now() < noShowAllowedAtMs.value;
});
const noShowHint = computed(() => {
  if (noShowAllowedAtMs.value === null) return "";
  const allowedDate = new Date(noShowAllowedAtMs.value);
  const hhmm = localHourMinute(allowedDate);
  const allowedDay = localDate(allowedDate);
  const today = localDate(new Date());
  if (allowedDay !== today) {
    const [, mm, dd] = allowedDay.split("-");
    return `Chỉ đánh dấu vắng hẹn sau ${hhmm} ${dd}/${mm}`;
  }
  return `Chỉ đánh dấu vắng hẹn sau ${hhmm}`;
});
const staffCancelDisabled = computed(() => {
  if (cancelUncertain.value) return false;
  if (auth.user?.vaiTro === "ADMIN") return false;
  const startMs = Date.parse(props.booking.batDauDuKien);
  if (!Number.isFinite(startMs)) return false;
  return startMs - Date.now() < 2 * 60 * 60 * 1000;
});
const canSubmitCancelType = computed(() => {
  if (!cancelType.value) return false;
  if (cancelType.value === "NO_SHOW") return !noShowDisabled.value;
  return !staffCancelDisabled.value;
});
const cancelDialogTitle = computed(() =>
  cancelType.value ? `Xác nhận ${formatEnumLabel("CancellationType", cancelType.value)}` : "Xác nhận hủy đơn",
);
const cancelDialogDescription = computed(() =>
  cancelType.value === "NO_SHOW"
    ? 'Hệ thống sẽ tự động ghi nhận chứng thực "Khách không liên hệ" cho đơn này.'
    : "Đơn đã xác nhận sẽ chuyển sang trạng thái Đã hủy (CANCELLED).",
);
function openCancelDialog() {
  if (!canSubmitCancelType.value && !cancelUncertain.value) return;
  cancelDialogError.value = "";
  cancelDialogOpen.value = true;
}
function closeCancelDialog(visible) {
  if (!visible && !cancelBusy.value && !cancelUncertain.value) {
    cancelDialogOpen.value = false;
    cancelDialogError.value = "";
  }
}
async function submitCancelConfirmed(rawNote) {
  if (cancelBusy.value || !cancelType.value) return;
  if (!cancelUncertain.value && !canSubmitCancelType.value) return;
  cancelDialogError.value = "";
  const trimmed = String(rawNote ?? "").trim();
  const lyDo = cancelType.value === "NO_SHOW"
    ? (trimmed ? `Khách không liên hệ: ${trimmed}` : "Khách không liên hệ")
    : trimmed;
  try {
    emit("busy", true);
    const res = await cancelCmd.run(
      { bookingId: props.booking.maDon, loaiHuy: cancelType.value, lyDo },
      bookingService.cancelBooking,
    );
    cancelDialogOpen.value = false;
    cancelType.value = "";
    cancelDialogError.value = "";
    message.value = "Đã cập nhật hủy đơn thành công.";
    error.value = "";
    emit("changed", { trangThai: res.data?.trangThai ?? "CANCELLED", booking: res.data });
  } catch (e) {
    cancelDialogError.value = e?.errors?.[0]?.message || e?.message || "Không thể hủy đơn.";
  } finally {
    emit("busy", locked.value);
  }
}

const reasonDialog = ref({
  open: false,
  kind: null,
  target: null,
  title: "",
  description: "",
  reasonLabel: "Lý do",
  placeholder: "Nhập lý do (1–1000 ký tự)...",
  confirmLabel: "Xác nhận",
  required: true,
  busy: false,
  uncertain: false,
  error: "",
});
function closeReasonDialog(visible) {
  if (!visible && !reasonDialog.value.busy && !reasonDialog.value.uncertain) {
    reasonDialog.value.open = false;
    reasonDialog.value.error = "";
  }
}
function promptCancelExtra(svc) {
  reasonDialog.value = {
    open: true,
    kind: "cancelExtra",
    target: svc,
    title: `Hủy dịch vụ phát sinh · ${svc.tenDichVu}`,
    description: "Chỉ áp dụng cho dịch vụ phát sinh còn chờ thực hiện.",
    reasonLabel: "Lý do hủy dịch vụ phát sinh *",
    placeholder: "Nhập lý do hủy...",
    confirmLabel: "Xác nhận hủy dịch vụ",
    required: true,
    busy: false,
    uncertain: false,
    error: "",
  };
}
function promptEarlyHandover(pet) {
  reasonDialog.value = {
    open: true,
    kind: "earlyHandover",
    target: pet,
    title: `Duyệt nhận sớm · ${pet.tenThuCung}`,
    description: "Giao riêng thú cưng đã sẵn sàng bàn giao khi vẫn còn thú cưng khác trong đơn.",
    reasonLabel: "Lý do duyệt nhận sớm *",
    placeholder: "Nhập lý do duyệt nhận sớm...",
    confirmLabel: "Xác nhận duyệt nhận sớm",
    required: true,
    busy: false,
    uncertain: false,
    error: "",
  };
}
function openReturnCancelledEarly(pet) {
  if (locked.value) return;
  reasonDialog.value = {
    open: true,
    kind: "returnCancelledEarly",
    target: pet,
    title: `Trả trước quyết toán · ${pet.tenThuCung}`,
    description: "Thao tác ngoại lệ Admin (E49): ghi nhận bàn giao thú cưng đã hủy trước khi quyết toán hóa đơn.",
    reasonLabel: "Lý do trả trước quyết toán *",
    placeholder: "Nhập lý do áp dụng E49...",
    confirmLabel: "Xác nhận trả trước quyết toán",
    required: true,
    busy: false,
    uncertain: false,
    error: "",
  };
}
async function submitReturnCancelled(pet) {
  if (busy.value) return;
  try {
    emit("busy", true);
    const res = await returnCancelledCmd.run(
      { maChiTietDon: pet.maChiTietDon },
      bookingService.returnCancelledPet,
    );
    message.value = `Đã ghi nhận trả ${pet.tenThuCung} đã hủy.`;
    error.value = "";
    emit("changed", { trangThai: props.booking.trangThai, pet: res.data });
  } catch (e) { await showError(e); }
  finally { emit("busy", locked.value); }
}
async function submitReasonDialog(rawReason) {
  const { kind, target } = reasonDialog.value;
  if (!kind || !target || busy.value) return;
  const lyDo = String(rawReason ?? "").trim();
  reasonDialog.value.error = "";
  try {
    emit("busy", true);
    reasonDialog.value.busy = true;
    if (kind === "cancelExtra") {
      if (!cancelExtraUncertain.value && !lyDo) throw new Error("Nhập lý do hủy dịch vụ phát sinh.");
      await cancelExtraCmd.run(
        { maDichVuTrongDon: target.maDichVuTrongDon, hanhDong: "CANCEL", lyDo },
        bookingService.actExtraService,
      );
      message.value = "Đã hủy dịch vụ phát sinh.";
      error.value = "";
      reasonDialog.value.open = false;
      emit("changed", { trangThai: props.booking.trangThai });
    } else if (kind === "earlyHandover") {
      if (!earlyUncertain.value && !lyDo) throw new Error("Nhập lý do duyệt nhận sớm.");
      const res = await earlyHandoverCmd.run(
        { maChiTietDon: target.maChiTietDon, lyDo },
        bookingService.earlyHandoverPet,
      );
      message.value = `Đã duyệt nhận sớm ${target.tenThuCung}.`;
      error.value = "";
      reasonDialog.value.open = false;
      emit("changed", { trangThai: props.booking.trangThai, pet: res.data });
    } else if (kind === "returnCancelledEarly") {
      if (!returnUncertain.value && !lyDo) throw new Error("Nhập lý do trả trước quyết toán.");
      const res = await returnCancelledCmd.run(
        { maChiTietDon: target.maChiTietDon, traTruocQuyetToan: true, lyDo },
        bookingService.returnCancelledPet,
      );
      message.value = `Đã trả trước quyết toán ${target.tenThuCung}.`;
      error.value = "";
      reasonDialog.value.open = false;
      emit("changed", { trangThai: props.booking.trangThai, pet: res.data });
    }
  } catch (e) {
    reasonDialog.value.uncertain = e?.errorCode === "TEMPORARY_FAILURE";
    reasonDialog.value.error = e?.errors?.[0]?.message || e?.message || "Không thể xử lý yêu cầu.";
  } finally {
    reasonDialog.value.busy = false;
    emit("busy", locked.value);
  }
}

const hasActiveInvoice = computed(() => Boolean(props.booking.hoaDon && props.booking.hoaDon.trangThai !== "REVOKED"));
const remainingActivePetsCount = computed(() => props.booking.thuCung.filter(pet => !["DONE", "CANCELLED"].includes(pet.trangThai)).length);
const canShowNormalDeposit = computed(() => props.booking.tienCoc?.trangThaiYeuCau === "CHO_THU" && auth.can("DEPOSIT_CONFIRM"));
const canShowLateDeposit = computed(() =>
  Boolean(props.booking.tienCoc) &&
  props.booking.tienCoc.trangThaiYeuCau !== "CHO_THU" &&
  props.booking.choPhepGhiNhanTienMuon === true &&
  auth.can("DEPOSIT_CONFIRM"),
);
const canShowInlineDeposit = computed(() => canShowNormalDeposit.value || canShowLateDeposit.value);

const depositForm = ref({
  soTien: canShowLateDeposit.value ? null : (props.booking.tienCoc?.soTienYeuCau ?? null),
  phuongThuc: "BANK_TRANSFER",
  nganHang: "",
  maGiaoDich: "",
  ghiChu: "",
});
watch(
  [() => props.booking.tienCoc?.maTienCoc, () => props.booking.tienCoc?.trangThaiYeuCau, canShowLateDeposit],
  () => {
    if (depositUncertain.value) return;
    depositForm.value = {
      soTien: canShowLateDeposit.value ? null : (props.booking.tienCoc?.soTienYeuCau ?? null),
      phuongThuc: "BANK_TRANSFER",
      nganHang: "",
      maGiaoDich: "",
      ghiChu: "",
    };
  },
);
async function confirmDeposit() {
  if (!props.booking.tienCoc || !canShowInlineDeposit.value || busy.value) return;
  try {
    const bank = depositForm.value.nganHang?.trim() ?? "";
    const txCode = depositForm.value.maGiaoDich?.trim() ?? "";
    const note = depositForm.value.ghiChu?.trim() ?? "";
    if (!depositUncertain.value && depositForm.value.phuongThuc === "BANK_TRANSFER" && (!bank || !txCode)) {
      throw new Error("Ngân hàng và mã giao dịch là bắt buộc khi chuyển khoản.");
    }
    emit("busy", true);
    const payload = {
      depositId: props.booking.tienCoc.maTienCoc,
      soTien: depositForm.value.soTien,
      phuongThuc: depositForm.value.phuongThuc,
      giaoDichAt: new Date().toISOString(),
      ...(depositForm.value.phuongThuc === "BANK_TRANSFER" ? { nganHang: bank, maGiaoDich: txCode } : {}),
      ...(note ? { ghiChu: note } : {}),
    };
    await depositCmd.run(payload, financeService.confirmDepositReceipt);
    message.value = canShowLateDeposit.value ? "Đã ghi nhận tiền muộn và tạo lệnh chờ hoàn." : "Đã xác nhận thu cọc.";
    error.value = "";
    emit("changed", { trangThai: props.booking.trangThai });
  } catch (e) { await showError(e); }
  finally { emit("busy", locked.value); }
}

const earlyReadyTargetId = ref(null);
const earlyReadyForm = ref({ lyDo: "" });
const earlyReadyStaleNotice = ref("");
function canShowEarlyReady(pet) {
  return (
    props.booking.trangThai === "IN_PROGRESS" &&
    pet.trangThai === "IN_PROGRESS" &&
    pet.maLoaiPhong != null &&
    !hasActiveInvoice.value &&
    hasExplicitGrant(auth.user, "CHECKIN_PERFORM") &&
    hasExplicitGrant(auth.user, "BOOKING_APPROVE")
  );
}
function pendingServicesFor(pet) {
  return (pet?.dichVu ?? []).filter(svc => svc.trangThai === "CHO_THUC_HIEN");
}
function earlyReadyDropAmount(pet) {
  return pendingServicesFor(pet).reduce((sum, svc) => sum + (Number(svc.giaChot) || 0), 0);
}
async function openEarlyReady(pet) {
  if (!pet.maBangChungSanSang || locked.value) return;
  clearOpenPetForms();
  earlyReadyTargetId.value = pet.maChiTietDon;
  earlyReadyForm.value = { lyDo: "" };
  earlyReadyStaleNotice.value = "";
  error.value = "";
  await focusFirstInputInPet(pet.maChiTietDon, "early-ready-form");
}
function closeEarlyReady() {
  if (busy.value || earlyReadyUncertain.value) return;
  const id = earlyReadyTargetId.value;
  earlyReadyTargetId.value = null;
  earlyReadyStaleNotice.value = "";
  if (id) restoreFocus(`early-ready-${id}`);
}
async function submitEarlyReady() {
  if (!earlyReadyTargetId.value || busy.value) return;
  const pet = props.booking.thuCung.find(p => p.maChiTietDon === earlyReadyTargetId.value);
  if (!pet) return;
  const lyDo = earlyReadyForm.value.lyDo.trim();
  try {
    if (!earlyReadyUncertain.value && !lyDo) throw new Error("Nhập lý do chốt đón sớm.");
    if (!pet.maBangChungSanSang) throw new Error("Thiếu bằng chứng hoàn tất sớm (E18) từ KTV.");
    emit("busy", true);
    earlyReadyStaleNotice.value = "";
    const maDichVuBo = pendingServicesFor(pet).map(svc => svc.maDichVuTrongDon);
    const res = await earlyReadyCmd.run(
      {
        maChiTietDon: pet.maChiTietDon,
        maNhatKy: pet.maBangChungSanSang,
        lyDo,
        maDichVuBo,
      },
      bookingService.earlyReadyPet,
    );
    earlyReadyTargetId.value = null;
    earlyReadyForm.value = { lyDo: "" };
    message.value = `Đã chốt sẵn sàng đón sớm ${pet.tenThuCung}.`;
    error.value = "";
    emit("changed", { trangThai: props.booking.trangThai, pet: res.data });
  } catch (e) {
    if (e?.status === 409 || ["INVALID_TRANSITION", "CONFLICT"].includes(e?.errorCode)) {
      earlyReadyStaleNotice.value = `${e.message || "Dữ liệu buổi chờ hoặc bằng chứng đã thay đổi."} Danh sách đã được tải lại — vui lòng kiểm tra và xác nhận lại.`;
      emit("changed", { trangThai: props.booking.trangThai });
    }
    await showError(e);
  } finally {
    emit("busy", locked.value);
  }
}

const cancelPetTarget = ref(null);
const cancelPetForm = ref({ lyDo: "", soDemDaO: 0, maThanhPhanDaLam: [] });
async function openCancelPet(pet) {
  clearOpenPetForms();
  cancelPetTarget.value = { ...pet };
  const completedCompIds = (pet.dichVu ?? []).flatMap(s => (s.thanhPhan ?? []).filter(c => c.trangThai === "HOAN_TAT").map(c => c.maThanhPhan));
  cancelPetForm.value = { lyDo: "", soDemDaO: 0, maThanhPhanDaLam: completedCompIds };
  await focusFirstInputInPet(pet.maChiTietDon, "cancel-pet-form");
}
function closeCancelPet() {
  if (busy.value || cancelPetUncertain.value) return;
  const id = cancelPetTarget.value?.maChiTietDon;
  cancelPetTarget.value = null;
  if (id) restoreFocus(`cancel-pet-${id}`);
}
async function submitCancelPet() {
  if (!cancelPetTarget.value || busy.value) return;
  try {
    emit("busy", true);
    const res = await cancelPetCmd.run(
      { maChiTietDon: cancelPetTarget.value.maChiTietDon, ...cancelPetForm.value },
      bookingService.cancelBookingPet,
    );
    cancelPetTarget.value = null;
    message.value = "Đã hủy riêng thú cưng.";
    error.value = "";
    emit("changed", { trangThai: props.booking.trangThai, pet: res.data });
  } catch (e) { await showError(e); }
  finally { emit("busy", locked.value); }
}

const reassignPetTarget = ref(null), reassignForm = ref({ maNhanVien: "", lyDo: "" });
const extraPetTarget = ref(null), extraForm = ref({ maDichVu: "", maCombo: "", maKhungGio: "", lyDo: "", xacNhanTrungCombo: false });
const catalogServices = ref([]), catalogCombos = ref([]), extraShifts = ref([]);
const petHasCombo = computed(() =>
  (extraPetTarget.value?.dichVu ?? []).some(svc => svc.trangThai !== "HUY" && (Boolean(svc.maCombo) || (Array.isArray(svc.thanhPhan) && svc.thanhPhan.length > 0))),
);
const extraComboDuplicateWarning = computed(() => {
  if (!extraPetTarget.value || !extraForm.value.maDichVu) return "";
  const svcId = Number(extraForm.value.maDichVu);
  const matchingCombo = (extraPetTarget.value.dichVu ?? []).find(
    (s) => s.trangThai !== "HUY" && (s.thanhPhan ?? []).some((c) => c.maDichVu === svcId && c.trangThai !== "HUY"),
  );
  if (!matchingCombo) return "";
  return `Cảnh báo: dịch vụ lẻ này đã có trong combo "${matchingCombo.tenDichVu}" của ${extraPetTarget.value.tenThuCung}.`;
});
function onExtraServiceChange() {
  if (extraForm.value.maDichVu) extraForm.value.maCombo = "";
  extraForm.value.xacNhanTrungCombo = false;
}
function onExtraComboChange() {
  if (extraForm.value.maCombo) extraForm.value.maDichVu = "";
  extraForm.value.xacNhanTrungCombo = false;
}

async function openReassign(pet) {
  clearOpenPetForms();
  reassignPetTarget.value = { ...pet };
  reassignForm.value = { maNhanVien: "", lyDo: "" };
  error.value = "";
  await loadReferences();
  await focusFirstInputInPet(pet.maChiTietDon, "reassign-form");
}
function closeReassign() {
  if (busy.value || reassignUncertain.value) return;
  const id = reassignPetTarget.value?.maChiTietDon;
  reassignPetTarget.value = null;
  if (id) restoreFocus(`reassign-${id}`);
}
async function submitReassign() {
  if (!reassignPetTarget.value || busy.value || loading.value) return;
  try {
    if (!reassignUncertain.value && !employees.value.some(employee => employee.maNhanVien === reassignForm.value.maNhanVien))
      throw new Error("Chọn nhân viên được duyệt trong ca hiện tại.");
    emit("busy", true);
    const res = await reassignCmd.run(
      { maChiTietDon: reassignPetTarget.value.maChiTietDon, maNhanVien: Number(reassignForm.value.maNhanVien), lyDo: reassignForm.value.lyDo.trim() },
      bookingService.reassignPet,
    );
    reassignPetTarget.value = null;
    message.value = "Đã phân công lại KTV.";
    error.value = "";
    emit("changed", { trangThai: props.booking.trangThai, pet: res.data });
  } catch (e) { await showError(e); }
  finally { emit("busy", locked.value); }
}

async function openExtra(pet) {
  clearOpenPetForms();
  extraPetTarget.value = { ...pet };
  extraForm.value = { maDichVu: "", maCombo: "", maKhungGio: "", lyDo: "", xacNhanTrungCombo: false };
  error.value = "";
  try {
    const today = new Intl.DateTimeFormat("en-CA", { timeZone: "Asia/Ho_Chi_Minh", year: "numeric", month: "2-digit", day: "2-digit" }).format(new Date());
    const [cat, opts] = await Promise.all([catalogService.catalog(), catalogService.getBookingOptions({ ngay: today })]);
    if (cat.success) {
      catalogServices.value = (cat.data.services ?? []).filter(s => s.isActive !== false);
      catalogCombos.value = (cat.data.combos ?? []).filter(c => c.isActive !== false);
    }
    if (opts.success) extraShifts.value = opts.data.ca ?? [];
  } catch (e) { await showError(e); }
  await focusFirstInputInPet(pet.maChiTietDon, "extra-service-form");
}
function closeExtra() {
  if (busy.value || extraUncertain.value) return;
  const id = extraPetTarget.value?.maChiTietDon;
  extraPetTarget.value = null;
  if (id) restoreFocus(`extra-${id}`);
}
async function submitExtra() {
  if (!extraPetTarget.value || busy.value) return;
  try {
    if (!extraUncertain.value && extraComboDuplicateWarning.value && !extraForm.value.xacNhanTrungCombo) {
      throw new Error("Vui lòng xác nhận trước khi thêm dịch vụ lẻ đã có trong combo.");
    }
    emit("busy", true);
    const f = extraForm.value;
    await extraCmd.run(
      {
        maChiTietDon: extraPetTarget.value.maChiTietDon,
        maDichVu: f.maDichVu ? Number(f.maDichVu) : undefined,
        maCombo: f.maCombo ? Number(f.maCombo) : undefined,
        maKhungGio: Number(f.maKhungGio),
        lyDo: f.lyDo.trim(),
      },
      bookingService.addExtraService,
    );
    extraPetTarget.value = null;
    message.value = "Đã thêm dịch vụ phát sinh.";
    error.value = "";
    emit("changed", { trangThai: props.booking.trangThai });
  } catch (e) { await showError(e); }
  finally { emit("busy", locked.value); }
}

const isHotelBooking = computed(() =>
  Boolean(props.booking.maLoaiPhong || props.booking.tenLoaiPhong || props.booking.thuCung?.some(pet => pet.maLoaiPhong || pet.tenLoaiPhong)),
);
const canReschedule = computed(() =>
  !isHotelBooking.value &&
  ["PENDING", "CONFIRMED"].includes(props.booking.trangThai) &&
  props.booking.thuCung.every(pet => pet.trangThai === "NOT_ARRIVED") &&
  auth.can("BOOKING_RESCHEDULE"),
);
const rescheduleForm = ref({ ngay: "", maKhungGio: "", ngayTra: "", lyDo: "" });
const rescheduleShifts = ref([]);
async function loadRescheduleShifts() {
  rescheduleShifts.value = []; rescheduleForm.value.maKhungGio = "";
  if (!rescheduleForm.value.ngay) return;
  if (!rescheduleForm.value.ngayTra) rescheduleForm.value.ngayTra = rescheduleForm.value.ngay;
  try {
    const response = await catalogService.getBookingOptions({ ngay: rescheduleForm.value.ngay });
    if (!response.success) throw response;
    rescheduleShifts.value = response.data.ca;
  } catch (e) { await showError(e); }
}
async function reschedule() {
  if (busy.value) return;
  try {
    const f = rescheduleForm.value;
    if (!rescheduleUncertain.value && (!f.maKhungGio || !f.ngayTra || !f.lyDo.trim())) throw new Error("Chọn ca, ngày trả mới và nhập lý do dời lịch.");
    emit("busy", true);
    const response = await rescheduleCmd.run({ bookingId: props.booking.maDon, maKhungGio: f.maKhungGio, ngayTra: f.ngayTra, lyDo: f.lyDo.trim() }, bookingService.rescheduleBooking);
    message.value = "Đã dời lịch hẹn."; error.value = "";
    rescheduleForm.value = { ngay: "", maKhungGio: "", ngayTra: "", lyDo: "" };
    emit("changed", { trangThai: response.data.trangThai, booking: response.data });
  } catch (e) { await showError(e); }
  finally { emit("busy", locked.value); }
}

const intakePet = ref(null), shifts = ref([]), fur = ref([]), employees = ref([]), maCa = ref(""), loading = ref(false);
const selectedShift = computed(() => shifts.value.find(shift => shift.maCa === maCa.value));
let day = "", employeeSequence = 0, referencesSequence = 0;
const blank = () => ({ canNangThucTe: null, tinhTrangLong: "", maNhanVien: "", ghiChuSucKhoe: "", quyetDinhGia: "", noiDungThuGon: "", xacNhanKhach: false, xacNhanGiayHopLe: false, lyDoXacMinh: "", maHoSoTiemChung: "", anhTiepNhan: null });
const form = ref(blank());
function setPhoto(event) {
  const file = event.target.files?.[0];
  try { if (file) validateImage(file); form.value.anhTiepNhan = file ?? null; }
  catch (e) { form.value.anhTiepNhan = null; event.target.value = ""; showError(e); }
}
async function showError(e) {
  error.value = e.message || "Không thể xử lý yêu cầu.";
  errors.value = e.errors ?? [];
  await nextTick();
  errorSummary.value?.focus?.();
}
async function loadEmployees() {
  const sequence = ++employeeSequence;
  employees.value = [];
  form.value.maNhanVien = "";
  reassignForm.value.maNhanVien = "";
  const pet = reassignPetTarget.value ?? intakePet.value;
  if (!maCa.value || !pet) return;
  try {
    const response = await bookingService.getAssignmentCandidates({
      ngay: day, maCa: maCa.value, maChiTietDon: pet.maChiTietDon,
    });
    if (sequence !== employeeSequence) return;
    if (!response.success) throw response;
    employees.value = response.data;
  } catch (e) {
    if (sequence === employeeSequence) await showError(e);
  }
}
async function loadReferences() {
  const sequence = ++referencesSequence;
  employeeSequence++;
  loading.value = true;
  try {
    const now = new Date();
    day = localDate(now);
    const time = new Intl.DateTimeFormat("en-GB", {
      timeZone: "Asia/Ho_Chi_Minh", hour: "2-digit", minute: "2-digit", second: "2-digit", hour12: false,
    }).format(now);
    const [options, conditions] = await Promise.all([catalogService.getBookingOptions({ ngay: day }), catalogService.getFurConditions()]);
    if (sequence !== referencesSequence) return;
    if (!options.success) throw options;
    if (!conditions.success) throw conditions;
    shifts.value = options.data.ca.filter(shift => shift.gioBatDau <= time && time < shift.gioKetThuc);
    fur.value = conditions.data.filter(item => item.dangHoatDong);
    maCa.value = shifts.value.length === 1 ? shifts.value[0].maCa : "";
    await loadEmployees();
  } catch (e) {
    if (sequence !== referencesSequence) return;
    shifts.value = [];
    fur.value = [];
    employees.value = [];
    maCa.value = "";
    await showError(e);
    if (intakePet.value) {
      checkinErrors.value = { ...checkinErrors.value, [intakePet.value.maChiTietDon]: 'Tải dữ liệu tiếp nhận thất bại — bấm "Tải lại ca và danh mục" để thử lại.' };
    }
  } finally {
    if (sequence === referencesSequence) loading.value = false;
  }
}
async function openIntake(pet) {
  clearOpenPetForms();
  intakePet.value = { ...pet };
  form.value = blank();
  error.value = "";
  if (checkinErrors.value[pet.maChiTietDon]) {
    const { [pet.maChiTietDon]: _, ...rest } = checkinErrors.value;
    checkinErrors.value = rest;
  }
  await loadReferences();
  await focusFirstInputInPet(pet.maChiTietDon, "checkin-form");
}
function closeIntake() {
  if (busy.value || intakeUncertain.value) return;
  const id = intakePet.value?.maChiTietDon;
  intakePet.value = null;
  if (id) restoreFocus(`checkin-${id}`);
}
async function checkIn() {
  if (!intakePet.value || busy.value || loading.value) return;
  const petId = intakePet.value.maChiTietDon;
  try {
    if (!intakeUncertain.value) {
      const f = form.value;
      if (!maCa.value) {
        throw new Error(shifts.value.length === 0
          ? 'Không có ca nào đang mở hôm nay — bấm "Tải lại ca và danh mục" để kiểm tra.'
          : "Chọn ca thao tác.");
      }
      if (!employees.value.some(employee => employee.maNhanVien === f.maNhanVien)) {
        throw new Error(employees.value.length === 0
          ? "Ca này chưa có KTV được phân công — liên hệ quản lý hoặc tải lại."
          : "Chọn KTV được duyệt trong ca hiện tại.");
      }
      if (!(f.canNangThucTe > 0) || !fur.value.some(item => item.ma === f.tinhTrangLong) || !f.ghiChuSucKhoe.trim() || !["SIZE_THUC_TE", "THU_GON"].includes(f.quyetDinhGia) || !f.xacNhanKhach || !f.anhTiepNhan) throw new Error("Nhập đủ thông tin thực tế, ảnh và đồng thuận của khách.");
      if (f.quyetDinhGia === "THU_GON" && !f.noiDungThuGon.trim()) throw new Error("Nhập nội dung thu gọn.");
    }
    emit("busy", true);
    const f = form.value;
    const verifyReason = f.xacNhanGiayHopLe && typeof f.lyDoXacMinh === "string" ? f.lyDoXacMinh.trim() : "";
    const payload = {
      ...f,
      tinhTrangLong: [f.tinhTrangLong],
      maChiTietDon: petId,
      maHoSoTiemChung: f.maHoSoTiemChung || undefined,
      xacNhanGiayHopLe: f.xacNhanGiayHopLe || undefined,
      noiDungThuGon: f.quyetDinhGia === "THU_GON" ? f.noiDungThuGon : undefined,
    };
    if (verifyReason) payload.lyDoXacMinh = verifyReason;
    else delete payload.lyDoXacMinh;
    const response = await intake.run(payload, bookingService.checkInPet);
    intakePet.value = null;
    const { [petId]: _, ...rest } = checkinErrors.value;
    checkinErrors.value = rest;
    message.value = "Đã tiếp nhận thú cưng."; error.value = "";
    emit("changed", { trangThai: "IN_PROGRESS", pet: response.data });
  } catch (e) {
    await showError(e);
    if (["FORBIDDEN", "INVALID_TRANSITION", "ASSIGNMENT_UNAVAILABLE"].includes(e.errorCode)) emit("changed", { trangThai: props.booking.trangThai });
    if (["VALIDATION_FAILED", "ASSIGNMENT_UNAVAILABLE"].includes(e.errorCode)) await loadReferences();
    checkinErrors.value = {
      ...checkinErrors.value,
      [petId]: e.errorCode === "TEMPORARY_FAILURE"
        ? "Kết quả chưa rõ — thử lại cùng yêu cầu, không tạo thao tác mới."
        : (e.message || "Lỗi không xác định — tải lại trang để tiếp tục."),
    };
  } finally { emit("busy", locked.value); }
}
watch(form, () => {
  if (intakePet.value) {
    const id = intakePet.value.maChiTietDon;
    if (checkinErrors.value[id]) {
      const { [id]: _, ...rest } = checkinErrors.value;
      checkinErrors.value = rest;
    }
  }
}, { deep: true });

async function review(decision) {
  if (busy.value) return;
  try {
    if (reviewUncertain.value) decision = reviewDecision.value;
    if (decision === "CANCELLED" && !rejection.value.trim() && !reviewUncertain.value) throw new Error("Nhập lý do từ chối.");
    emit("busy", true);
    reviewDecision.value = decision;
    const response = await approval.run({ bookingId: props.booking.maDon, decision, lyDo: rejection.value || undefined }, bookingService.reviewBooking);
    message.value = decision === "CONFIRMED" ? "Đã xác nhận đơn." : "Đã từ chối đơn.";
    emit("changed", { trangThai: response.data.trangThai, booking: response.data });
    error.value = "";
  } catch (e) { await showError(e); if (["FORBIDDEN", "INVALID_TRANSITION"].includes(e.errorCode)) emit("changed", { trangThai: props.booking.trangThai }); }
  finally { emit("busy", locked.value); }
}

defineExpose({ locked });
</script>

<style scoped>
.booking-facts {
  grid-template-columns: repeat(auto-fit, minmax(min(100%, 195px), 1fr));
}

/* Biểu mẫu chia cột theo bề rộng khung, không theo bề rộng màn hình. */
.booking-detail :deep(.panel),
.booking-more {
  container-type: inline-size;
}

.booking-detail :deep(.panel) {
  padding: 1rem;
  box-shadow: none;
}

.booking-detail :deep(.form-grid) {
  display: grid;
  grid-template-columns: minmax(0, 1fr);
  gap: 0.75rem 0.875rem;
}

.booking-detail :deep(.form-grid > *) {
  min-width: 0;
}

.booking-detail :deep(.form-grid > legend) {
  margin-bottom: 0.625rem;
}

@container (min-width: 400px) {
  .booking-detail :deep(.form-grid) {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }

  .booking-detail :deep(.form-wide) {
    grid-column: 1 / -1;
  }
}
</style>
