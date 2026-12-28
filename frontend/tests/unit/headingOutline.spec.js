import { readFileSync, readdirSync } from "node:fs";
import { resolve } from "node:path";
import { it, expect } from "vitest";

// AppLayout renders the single page <h1> from route.meta.title; views inside it start at h2.
const root = resolve(__dirname, "../../src");
const inLayout = [
  ...readdirSync(resolve(root, "views/admin")).map((f) => `views/admin/${f}`),
  "components/booking/LiveBookingWorkspace.vue",
  "components/care/LiveSpaCareTasks.vue",
];

it.each(inLayout)("%s does not render a second <h1> under AppLayout", (file) => {
  expect(readFileSync(resolve(root, file), "utf8").replace(/<!--[\s\S]*?-->/g, "")).not.toMatch(/<h1[\s>]/);
});
