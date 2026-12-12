/**
 * Writes a Brotli (.br) and a gzip (.gz) copy next to every text file of the web build, so the
 * API can send the smallest one the browser accepts (server: Hosting/StaticWebFiles.cs). App
 * Service on Linux does not compress responses itself; uncompressed, opening the app on a phone
 * over 4G downloads about 900 KB of script instead of about 250 KB.
 * Usage: node scripts/compress.mjs dist
 * Uses only Node's built-in zlib, so it adds no dependency.
 */
import { readdir, readFile, writeFile, stat } from 'node:fs/promises';
import { join, extname } from 'node:path';
import { brotliCompressSync, gzipSync, constants } from 'node:zlib';

const dir = process.argv[2];
if (!dir) throw new Error('Usage: node scripts/compress.mjs <build folder>');

/** Text formats worth compressing; images and fonts are already compressed. */
const TEXT = new Set(['.js', '.mjs', '.css', '.html', '.svg', '.json', '.webmanifest', '.txt', '.map']);
/** Below this size the saving does not pay for the extra file. */
const MIN_BYTES = 1024;

async function* files(folder) {
  for (const entry of await readdir(folder, { withFileTypes: true })) {
    const path = join(folder, entry.name);
    if (entry.isDirectory()) yield* files(path);
    else yield path;
  }
}

let before = 0;
let after = 0;
for await (const file of files(dir)) {
  if (!TEXT.has(extname(file)) || (await stat(file)).size < MIN_BYTES) continue;
  const data = await readFile(file);
  const br = brotliCompressSync(data, { params: { [constants.BROTLI_PARAM_QUALITY]: 11, [constants.BROTLI_PARAM_SIZE_HINT]: data.length } });
  const gz = gzipSync(data, { level: 9 });
  // A copy that is not smaller is useless (and the server would still pick it).
  if (br.length < data.length) await writeFile(`${file}.br`, br);
  if (gz.length < data.length) await writeFile(`${file}.gz`, gz);
  before += data.length;
  after += Math.min(br.length, data.length);
}
console.log(`compressed text files: ${Math.round(before / 1024)} KB -> ${Math.round(after / 1024)} KB (Brotli)`);
