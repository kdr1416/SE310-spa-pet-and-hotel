// @vitest-environment jsdom
import { mount, flushPromises } from "@vue/test-utils";
import { expect, it, vi, afterEach } from "vitest";
import View from "@/components/care/CarePetDetail.vue";
const svc={maDichVuTrongDon:501,tenDichVu:"Tắm",trangThai:"CHO_THUC_HIEN"};
const pet={maChiTietDon:1,tenThuCung:"Milo",trangThai:"IN_PROGRESS",maLoaiPhong:2,ngayTraHotel:"2026-12-30",
  dichVu:[svc,{...svc,maDichVuTrongDon:502,laPhatSinh:true},{...svc,maDichVuTrongDon:503,maCombo:1}],
  trackingCode:"hidden",soDienThoai:"0901234567",soDienThoaiCuoi4:"4567",ghiChuDiUng:null,
  chamSocRieng:{viec:["UONG_THUOC","DAO_CHOI"],phiMoiDem:50000,ghiChuThuoc:"Amoxi 1 viên"}};
const render=(props={})=>mount(View,{props:{pet,today:"2026-12-27",canAct:true,canLog:true,isAssignee:true,...props}});
it("AC10, AC11 bảo vệ dữ liệu và hiện việc riêng",()=>{
  const w=render({isAssignee:false});
  expect(w.text().split("Chỉ người phụ trách xem được")).toHaveLength(4);
  expect(w.text()).not.toMatch(/Chưa ghi nhận|Amoxi|0901234567|hidden|50\.?000|501/);
  const mine=render();
  expect(mine.text()).toContain("Chưa ghi nhận");
  expect(mine.text()).toContain("••4567");
  expect(mine.text()).toContain("Uống thuốc");
  expect(mine.text()).toContain("Đi dạo hoặc chơi thêm");
  expect(mine.text()).toContain("Amoxi 1 viên");
});
it("quyền ghi nhật ký, thao tác chỉ ở dòng lưu trú",()=>{
  const w=render({canLog:false});
  expect(w.find("form").exists()).toBe(false);
  expect(w.find("[data-testid=act-pause-1]").exists()).toBe(false);
  expect(render({pet:{...pet,dichVu:[]}}).find("[data-testid=act-pause-1]").exists()).toBe(true);
  expect(render({canAct:false}).find("details").exists()).toBe(false);
});
it("ghi trống, nháp và xóa nháp",async()=>{
  const w=render();
  await w.get("form").trigger("submit");
  expect(w.text()).toContain("Nhập ghi chú hoặc chọn ảnh.");
  expect(w.emitted("log")).toBeUndefined();
  await w.get("textarea").setValue("Nghỉ");
  expect(w.emitted("update:dirty").at(-1)).toEqual([true]);
  w.vm.clearDraft();
  await flushPromises();
  expect(w.emitted("update:dirty").at(-1)).toEqual([false]);
});
it("đón sớm chỉ chọn dịch vụ lẻ, phải có bằng chứng",async()=>{
  const w=render({openEarly:true});
  expect(w.get("details").element.open).toBe(true);
  expect(w.findAll("input[type=checkbox]")).toHaveLength(1);
  await w.get("form").trigger("submit");
  expect(w.text()).toContain("Chọn ảnh hoặc nhập mã miễn ảnh đã duyệt.");
  await w.get("input[type=checkbox]").setValue(true);
  await w.get("input[type=number]").setValue("61");
  await w.get("form").trigger("submit");
  expect(w.emitted("log")[0][0]).toEqual({xacNhanHoanTatSom:true,maDichVuDaLam:[501],maNgoaiLeAnh:61});
});
it("khóa nhật ký khi thử lại",async()=>{
  const w=render({locked:true,logUncertain:true});
  expect(w.get("textarea").element.disabled).toBe(true);
  await w.get("[data-testid=care-retry]").trigger("click");
  expect(w.emitted("retry")).toHaveLength(1);
});
it("dirty bỏ qua early khi bé không còn đủ điều kiện đón sớm",async()=>{
  const w=render({openEarly:true});
  expect(w.emitted("update:dirty").at(-1)).toEqual([true]);
  await w.setProps({pet:{...pet,trangThai:"PAUSED"}});
  await flushPromises();
  expect(w.emitted("update:dirty").at(-1)).toEqual([false]);
});
it("buổi ngày sau: mỗi bước hiện một lần và nói rõ khi nào tích được",()=>{
  const combo={...svc,ngay:"2026-12-28",tenCa:"Ca Chiều",maCombo:1,tenDichVu:"Combo",
    thanhPhan:[{maThanhPhan:9,tenDichVu:"Tắm sấy",trangThai:"CHO_THUC_HIEN"}]};
  const w=render({pet:{...pet,dichVu:[combo],tinhTrangLong:["ROI_NHE"]}});
  expect(w.text().split("Tắm sấy")).toHaveLength(2);
  expect(w.get("[data-testid=session-locked]").text()).toBe("Đến ngày mới tích được");
  expect(w.text()).toContain("Rối nhẹ");
  expect(w.text()).not.toMatch(/ROI_NHE|Chờ thực hiện|Tích rồi/);
  expect(w.text().split("Khách muốn đón sớm")).toHaveLength(2);
  expect(w.find("[data-testid=act-ready-1]").exists()).toBe(false);
  const today=render({today:"2026-12-28",pet:{...pet,dichVu:[combo]}});
  expect(today.find("[data-testid=session-locked]").exists()).toBe(false);
});
