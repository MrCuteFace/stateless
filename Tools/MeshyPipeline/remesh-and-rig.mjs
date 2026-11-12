// Takes a model already generated on Meshy's dashboard (too high-poly to rig directly),
// remeshes it down to a rig-safe polycount, then rigs it and pulls basic walk/run animations.
// Usage: node remesh-and-rig.mjs [task_id] [height_meters]
// If task_id is omitted, uses the most recently created Image-to-3D task on the account.

import { readFileSync, existsSync, mkdirSync, writeFileSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const __dirname = path.dirname(fileURLToPath(import.meta.url));

const envPath = path.join(__dirname, ".env.local");
for (const line of readFileSync(envPath, "utf8").split("\n")) {
  const [key, ...rest] = line.trim().split("=");
  if (key && rest.length && !process.env[key]) process.env[key] = rest.join("=");
}
if (!process.env.MESHY_KEY) {
  console.error(`Set MESHY_KEY in ${envPath} first.`);
  process.exit(1);
}

const API = "https://api.meshy.ai/openapi/v1";
const headers = {
  Authorization: `Bearer ${process.env.MESHY_KEY}`,
  "Content-Type": "application/json",
};

async function api(method, urlPath, body) {
  const res = await fetch(`${API}${urlPath}`, {
    method,
    headers,
    body: body ? JSON.stringify(body) : undefined,
  });
  const text = await res.text();
  let json;
  try { json = JSON.parse(text); } catch { json = text; }
  if (!res.ok) throw new Error(`${method} ${urlPath} -> ${res.status}: ${text}`);
  return json;
}

async function pollUntilDone(getPath, label) {
  while (true) {
    const task = await api("GET", getPath);
    process.stdout.write(`\r${label}: ${task.status} (${task.progress ?? 0}%)   `);
    if (task.status === "SUCCEEDED") { console.log(); return task; }
    if (task.status === "FAILED" || task.status === "CANCELED") {
      console.log();
      throw new Error(`${label} ${task.status}: ${JSON.stringify(task.task_error ?? task)}`);
    }
    await new Promise((r) => setTimeout(r, 5000));
  }
}

async function download(url, destPath) {
  if (!url) return;
  const res = await fetch(url);
  const buf = Buffer.from(await res.arrayBuffer());
  writeFileSync(destPath, buf);
  console.log("Saved", destPath);
}

const argTaskId = process.argv[2];
const heightMeters = Number(process.argv[3] ?? 1.2);

const outDir = path.join(__dirname, "output");
mkdirSync(outDir, { recursive: true });

let sourceTaskId = argTaskId;
if (!sourceTaskId) {
  console.log("No task_id given, looking up most recent Image-to-3D task...");
  const list = await api("GET", "/image-to-3d?page_size=1&sort_by=-created_at");
  const tasks = Array.isArray(list) ? list : list.result ?? list.data ?? [];
  if (!tasks.length) throw new Error("No Image-to-3D tasks found on this account.");
  sourceTaskId = tasks[0].id;
  console.log("Using task", sourceTaskId, "created_at", tasks[0].created_at);
}

console.log("Submitting remesh (target 30k tris, so it clears the 300k rigging limit)...");
const remeshSubmit = await api("POST", "/remesh", {
  input_task_id: sourceTaskId,
  topology: "triangle",
  target_polycount: 30000,
  target_formats: ["glb"],
});
const remeshTaskId = remeshSubmit.result;
const remeshTask = await pollUntilDone(`/remesh/${remeshTaskId}`, "Remesh");
writeFileSync(path.join(outDir, "remesh_result.json"), JSON.stringify(remeshTask, null, 2));

console.log("Submitting rig...");
const rigSubmit = await api("POST", "/rigging", {
  input_task_id: remeshTaskId,
  height_meters: heightMeters,
});
const rigTaskId = rigSubmit.result;
const rigTask = await pollUntilDone(`/rigging/${rigTaskId}`, "Rig");
writeFileSync(path.join(outDir, "rig_result.json"), JSON.stringify(rigTask, null, 2));

const r = rigTask.result ?? rigTask;
await download(r.rigged_character_fbx_url, path.join(outDir, "rigged_character.fbx"));
await download(r.rigged_character_glb_url, path.join(outDir, "rigged_character.glb"));
if (r.basic_animations) {
  await download(r.basic_animations.walking_fbx_url, path.join(outDir, "walking.fbx"));
  await download(r.basic_animations.running_fbx_url, path.join(outDir, "running.fbx"));
}

console.log("Done. See", outDir);
