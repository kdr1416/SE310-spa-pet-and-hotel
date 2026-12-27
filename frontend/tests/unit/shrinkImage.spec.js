// @vitest-environment jsdom
import { expect, it, vi, beforeEach, afterEach } from "vitest";
import { shrinkImage } from "@/utils/shrinkImage";
const big = new File([new Uint8Array(8*1024*1024)], "img.jpg", { type:"image/jpeg" });
let canvas, blob;
beforeEach(() => {
  vi.stubGlobal("createImageBitmap", vi.fn(async () => ({ width:4000, height:3000, close:vi.fn() })));
  vi.spyOn(HTMLCanvasElement.prototype,"getContext").mockImplementation(function() {
    canvas = this;
    return { fillRect(){}, drawImage(){} };
  });
  blob = vi.spyOn(HTMLCanvasElement.prototype,"toBlob").mockImplementation(cb => cb(new Blob(["ok"], { type:"image/jpeg" })));
});
afterEach(() => { vi.restoreAllMocks(); vi.unstubAllGlobals() });
it("AC14 thu nhỏ JPEG 8MB", async () => {
  const out = await shrinkImage(big);
  expect(out).toBeInstanceOf(File);
  expect(out.type).toBe("image/jpeg");
  expect(out.size).toBeLessThan(5*1024*1024);
  expect([canvas.width,canvas.height]).toEqual([2560,1920]);
});
it("thử lại ở 1600px", async () => {
  blob.mockImplementationOnce(cb => cb(big));
  expect((await shrinkImage(big)).size).toBe(2);
  expect(canvas.width).toBe(1600);
});
it("giữ ảnh nhỏ và file lạ", async () => {
  for (const f of [new File(["x"],"x.jpg",{type:"image/jpeg"}), new File([big],"a.txt",{type:"text/plain"})])
    expect(await shrinkImage(f)).toBe(f);
  expect(createImageBitmap).not.toHaveBeenCalled();
});
it("lỗi đọc, lỗi xuất, thiếu API đều giữ bản gốc", async () => {
  createImageBitmap.mockRejectedValueOnce(new Error());
  expect(await shrinkImage(big)).toBe(big);
  blob.mockImplementation(cb => cb(null));
  expect(await shrinkImage(big)).toBe(big);
  vi.stubGlobal("createImageBitmap",undefined);
  expect(await shrinkImage(big)).toBe(big);
});
