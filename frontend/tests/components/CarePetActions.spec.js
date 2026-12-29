// @vitest-environment jsdom
import { mount, flushPromises } from "@vue/test-utils";
import { expect, it, vi, afterEach } from "vitest";
import View from "@/components/care/CarePetActions.vue";
const render = (pet={},props={}) => mount(View,{attachTo:document.body,
  props:{today:"2026-12-27",pet:{maChiTietDon:1,tenThuCung:"Milo",trangThai:"IN_PROGRESS",...pet},...props}});
const get=(w,id)=>w.get('[data-testid="'+id+'"]');
const submit=w=>w.get("form").trigger("submit");
it.each([["WAITING","START"],["PAUSED","RESUME"]])("%s gửi ngay",async(trangThai,hanhDong)=>{
  const w=render({trangThai});
  await get(w,"act-start-1").trigger("click");
  expect(w.find("form").exists()).toBe(false);
  expect(w.emitted("act")).toEqual([[{hanhDong}]]);
});
it("lý do bắt buộc, chọn nhanh",async()=>{
  const w=render({},{form:"pause"});
  await submit(w);
  expect(w.get("[role=alert]").text()).toContain("Nhập lý do tạm dừng.");
  expect(w.emitted("act")).toBeUndefined();
  await w.findAll("button").find(b=>b.text()==="Lông rối nặng").trigger("click");
  await submit(w);
  expect(w.emitted("act")[0][0]).toEqual({hanhDong:"PAUSE",ghiChu:"Lông rối nặng"});
});
it("AC7 thiếu ảnh, mã 0, mã hợp lệ, ảnh ưu tiên",async()=>{
  const w=render({},{form:"ready"});
  await submit(w);
  expect(w.get("[role=alert]").text()).toContain("Chọn ảnh hoặc nhập mã miễn ảnh đã duyệt.");
  await get(w,"photo-exception-toggle").trigger("click");
  await get(w,"photo-exception-id").setValue("0");
  await submit(w);
  expect(w.emitted("act")).toBeUndefined();
  await get(w,"photo-exception-id").setValue("45");
  await submit(w);
  expect(w.emitted("act")[0][0]).toEqual({hanhDong:"READY",maNgoaiLeAnh:45});
  const field=w.getComponent({name:"CarePhotoField"}), file=new File(["x"],"x.jpg");
  field.vm.$emit("update:busy",true);
  await flushPromises();
  expect(w.get("[type=submit]").element.disabled).toBe(true);
  field.vm.$emit("update:modelValue",file);
  field.vm.$emit("update:busy",false);
  await submit(w);
  expect(w.emitted("act")[1][0]).toStrictEqual({hanhDong:"READY",anhThanhPham:file});
});
it("AC5, AC6 khóa theo bước, ngày và trạng thái",async()=>{
  const svc={laPhatSinh:true,maDichVuTrongDon:2,tenDichVu:"Tắm"};
  const w=render({dichVu:[svc]});
  expect(get(w,"act-ready-1").element.disabled).toBe(true);
  expect(w.text()).toContain("Còn 1 bước chưa tích.");
  await w.get("[role=checkbox]").trigger("click");
  expect(w.emitted("step")[0][0].key).toBe("extra:2");
  for(const more of [{trangThai:"PAUSED"},{dichVu:[{...svc,trangThai:"HOAN_TAT"}]},{dichVu:[{...svc,ngay:"2026-12-29"}]}]){
    await w.setProps({pet:{...w.props("pet"),trangThai:"IN_PROGRESS",...more}});
    expect(w.get("[role=checkbox]").element.disabled).toBe(true);
  }
  expect(w.text()).toContain("tích được từ 29/12");
  expect(w.text()).not.toContain("Tích rồi không bỏ được.");
  await w.setProps({pet:{...w.props("pet"),maLoaiPhong:2,ngayTraHotel:"2026-12-30"}});
  expect(w.text()).toContain("Trả phòng 30/12.");
  await get(w,"early-open").trigger("click");
  expect(w.emitted("early")).toHaveLength(1);
  expect(render({trangThai:"READY"}).find("button").exists()).toBe(false);
});
it("giữ nháp và chỉ cho thử lại, trả focus",async()=>{
  const w=render();
  await w.setProps({form:"pause"});
  expect(document.activeElement).toBe(w.get("textarea").element);
  await w.get("textarea").setValue("test");
  await w.setProps({locked:true,uncertain:true});
  expect(w.get("textarea").element.value).toBe("test");
  expect(w.text()).toContain("Chưa rõ máy chủ đã nhận chưa.");
  expect(w.findAll("button:enabled")).toHaveLength(1);
  await get(w,"care-retry").trigger("click");
  expect(w.emitted("retry")).toHaveLength(1);
  await w.setProps({locked:false,uncertain:false,form:null});
  await flushPromises();
  expect(document.activeElement).toBe(get(w,"act-pause-1").element);
  w.unmount();
});
