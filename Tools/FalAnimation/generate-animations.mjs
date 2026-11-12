// Sends the Solid character's GLB to fal.ai's Meshy rigging/multi-animation
// endpoint and downloads the resulting animation FBX files.
// Usage: node generate-animations.mjs <path-to-character.glb>

import { readFileSync, readdirSync, existsSync, mkdirSync, writeFileSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { fal } from "@fal-ai/client";

const __dirname = path.dirname(fileURLToPath(import.meta.url));

// Load FAL_KEY from .env.local without needing the dotenv package.
const envPath = path.join(__dirname, ".env.local");
for (const line of readFileSync(envPath, "utf8").split("\n")) {
  const [key, ...rest] = line.trim().split("=");
  if (key && rest.length && !process.env[key]) process.env[key] = rest.join("=");
}
if (!process.env.FAL_KEY) {
  console.error(`Set FAL_KEY in ${envPath} first.`);
  process.exit(1);
}

const glbPath = process.argv[2];
if (!glbPath || !existsSync(glbPath)) {
  console.error("Usage: node generate-animations.mjs <path-to-character.glb>");
  process.exit(1);
}

// 261 = Push_and_Walk_Forward, 276 = Male_Bend_Over_Pick_Up
// https://docs.meshy.ai/en/api/animation-library
const ACTION_IDS = [261, 276];

const outDir = path.join(__dirname, "output");
mkdirSync(outDir, { recursive: true });

console.log("Uploading GLB...");
const glbFile = new File([readFileSync(glbPath)], path.basename(glbPath), {
  type: "model/gltf-binary",
});
const glbUrl = await fal.storage.upload(glbFile);

console.log("Requesting rig + animations (this can take a few minutes)...");
const result = await fal.subscribe("fal-ai/meshy/rigging/multi-animation", {
  input: {
    model_url: glbUrl,
    animation_action_ids: ACTION_IDS,
  },
  logs: true,
  onQueueUpdate: (update) => {
    if (update.status === "IN_PROGRESS") {
      for (const log of update.logs ?? []) console.log(log.message);
    }
  },
});

const data = result.data;
writeFileSync(path.join(outDir, "result.json"), JSON.stringify(data, null, 2));

async function download(file, name) {
  if (!file?.url) return;
  const res = await fetch(file.url);
  const buf = Buffer.from(await res.arrayBuffer());
  const dest = path.join(outDir, name);
  writeFileSync(dest, buf);
  console.log("Saved", dest);
}

await download(data.rigged_character_fbx, "rigged_character.fbx");
for (const anim of data.animations ?? []) {
  await download(anim.animation_fbx, `action_${anim.action_id}.fbx`);
}

console.log("Done. See", outDir);
