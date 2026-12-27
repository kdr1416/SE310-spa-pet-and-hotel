const limit = 5 * 1024 * 1024;

export async function shrinkImage(file) {
  if (!file || file.size <= limit || !["image/jpeg", "image/png", "image/webp"].includes(file.type)) return file;
  let image;
  try {
    image = await createImageBitmap(file, { imageOrientation: "from-image" });
    const canvas = document.createElement("canvas");
    for (const edge of [2560, 1600]) {
      const scale = Math.min(1, edge / Math.max(image.width, image.height));
      canvas.width = Math.max(1, Math.round(image.width * scale));
      canvas.height = Math.max(1, Math.round(image.height * scale));
      const ctx = canvas.getContext("2d");
      ctx.fillStyle = "#fff";
      ctx.fillRect(0, 0, canvas.width, canvas.height);
      ctx.drawImage(image, 0, 0, canvas.width, canvas.height);
      const blob = await new Promise(resolve => canvas.toBlob(resolve, "image/jpeg", 0.85));
      if (!blob?.size) break;
      if (blob.size <= limit) return new File([blob], file.name.replace(/\.[^.]+$/, "") + ".jpg", { type: "image/jpeg" });
    }
  } catch {
    // validateImage reports the original size error if decoding is unavailable.
  } finally {
    image?.close?.();
  }
  return file;
}
