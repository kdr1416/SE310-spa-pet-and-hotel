// @vitest-environment jsdom
import { mount, flushPromises } from "@vue/test-utils";
import { expect, it, vi, afterEach } from "vitest";
import Field from "@/components/care/CarePhotoField.vue";
import { shrinkImage } from "@/utils/shrinkImage";
vi.mock("@/utils/shrinkImage",()=>({shrinkImage:vi.fn(async f=>f)}));
const img = name => new File(["x"],name,{type:"image/jpeg"});
const render = () => mount(Field,{ props:{ label:"Ảnh",inputTestid:"photo",modelValue:img("old")} });
async function choose(w,file) {
  const input = w.get("input");
  Object.defineProperty(input.element,"files",{value:[file],configurable:true});
  await input.trigger("change");
}
it("báo bận và trả ảnh",async()=>{
  const w=render(), f=img("B");
  await choose(w,f);
  expect(w.emitted("update:busy")).toEqual([[true],[false]]);
  expect(w.emitted("update:modelValue")).toEqual([[null],[f]]);
  expect(w.get("input").element.value).toBe("");
});
it("bỏ ảnh cũ khi sai loại",async()=>{
  const w=render();
  await choose(w,new File(["bad"],"bad.txt"));
  expect(w.emitted("update:modelValue").at(-1)).toEqual([null]);
  expect(w.get('[role=alert]').text()).toContain("Ảnh phải là JPEG/PNG/WebP, tối đa 5MB.");
});
it.each([true,false])("bỏ kết quả cũ, unmount=%s",async remove=>{
  const listener=vi.fn(), b=img("b");
  const w=mount(Field,{props:{"onUpdate:modelValue":listener}});
  let finish;
  shrinkImage.mockImplementationOnce(()=>new Promise(resolve=>finish=resolve));
  await choose(w,img("a"));
  if(remove) w.unmount(); else await choose(w,b);
  finish(img("a"));
  await flushPromises();
  expect(listener.mock.calls.at(-1)[0]).toBe(remove ? null : b);
});
