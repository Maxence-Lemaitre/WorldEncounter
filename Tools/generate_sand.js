// Génère une texture de sable tileable (Albedo, Normal OpenGL, Mask URP) sans dépendance externe.
// Usage : node Tools/generate_sand.js
// Sortie : Assets/Arts/Textures/Coast/Island_Sand_{Albedo,Normal,Mask}.png
// Mask URP : R = métallique (0), G = occlusion, B = hauteur, A = lissage.
const fs = require("fs");
const zlib = require("zlib");
const path = require("path");

const SIZE = 512;
const OUT = path.join(__dirname, "..", "Assets", "Arts", "Textures", "Coast");
fs.mkdirSync(OUT, { recursive: true });

// ---- bruit de valeur périodique (tileable) ----
function hash(x, y, seed) {
  let h = (x * 374761393 + y * 668265263 + seed * 2147483647) | 0;
  h = Math.imul(h ^ (h >>> 13), 1274126177);
  return ((h ^ (h >>> 16)) >>> 0) / 4294967296;
}
function valueNoise(u, v, period, seed) {
  const x = u * period, y = v * period;
  const x0 = Math.floor(x), y0 = Math.floor(y);
  let fx = x - x0, fy = y - y0;
  fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
  const w = (i) => ((i % period) + period) % period;
  const a = hash(w(x0), w(y0), seed), b = hash(w(x0 + 1), w(y0), seed);
  const c = hash(w(x0), w(y0 + 1), seed), d = hash(w(x0 + 1), w(y0 + 1), seed);
  return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
}
function fbm(u, v, basePeriod, octaves, seed) {
  let sum = 0, amp = 0.5, total = 0, p = basePeriod;
  for (let i = 0; i < octaves; i++) { sum += valueNoise(u, v, p, seed + i * 31) * amp; total += amp; amp *= 0.5; p *= 2; }
  return sum / total;
}

// ---- hauteur : grains fins + ondulations douces ----
const height = new Float32Array(SIZE * SIZE);
for (let y = 0; y < SIZE; y++) {
  for (let x = 0; x < SIZE; x++) {
    const u = x / SIZE, v = y / SIZE;
    const ripples = valueNoise(u + 0.15 * valueNoise(u, v, 4, 5), v * 1.0, 12, 11);
    const grain = fbm(u, v, 64, 3, 21);
    const speckle = valueNoise(u, v, 256, 33);
    height[y * SIZE + x] = 0.35 * fbm(u, v, 6, 4, 3) + 0.25 * ripples + 0.3 * grain + 0.1 * speckle;
  }
}

const albedo = Buffer.alloc(SIZE * SIZE * 4), normal = Buffer.alloc(SIZE * SIZE * 4), mask = Buffer.alloc(SIZE * SIZE * 4);
const sandLight = [0.86, 0.77, 0.58], sandDark = [0.66, 0.55, 0.38];
const at = (x, y) => height[((y + SIZE) % SIZE) * SIZE + ((x + SIZE) % SIZE)];
for (let y = 0; y < SIZE; y++) {
  for (let x = 0; x < SIZE; x++) {
    const i = (y * SIZE + x) * 4, h = height[y * SIZE + x];
    const u = x / SIZE, v = y / SIZE;
    const tint = fbm(u, v, 3, 3, 77);                       // grandes taches plus claires / plus foncées
    const t = Math.min(1, Math.max(0, 0.15 + h * 0.8 + (tint - 0.5) * 0.6));
    const pebble = valueNoise(u, v, 128, 91) > 0.93 ? 0.82 : 1.0;   // quelques grains plus sombres
    for (let c = 0; c < 3; c++) albedo[i + c] = Math.round(255 * (sandDark[c] + (sandLight[c] - sandDark[c]) * t) * pebble);
    albedo[i + 3] = 255;

    const dx = (at(x + 1, y) - at(x - 1, y)) * 3.0, dy = (at(x, y + 1) - at(x, y - 1)) * 3.0;
    let nx = -dx, ny = -dy, nz = 1;                          // OpenGL : Y vers le haut
    const len = Math.hypot(nx, ny, nz); nx /= len; ny /= len; nz /= len;
    normal[i] = Math.round((nx * 0.5 + 0.5) * 255); normal[i + 1] = Math.round((ny * 0.5 + 0.5) * 255);
    normal[i + 2] = Math.round((nz * 0.5 + 0.5) * 255); normal[i + 3] = 255;

    mask[i] = 0;                                             // métallique
    mask[i + 1] = Math.round(255 * (0.75 + 0.25 * h));       // occlusion
    mask[i + 2] = Math.round(255 * h);                       // hauteur
    mask[i + 3] = Math.round(255 * (0.08 + 0.08 * h));       // lissage (sable mat)
  }
}

// ---- encodeur PNG minimal ----
const crcTable = (() => { const t = new Uint32Array(256); for (let n = 0; n < 256; n++) { let c = n; for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1; t[n] = c >>> 0; } return t; })();
function crc32(buf) { let c = 0xffffffff; for (const b of buf) c = crcTable[(c ^ b) & 0xff] ^ (c >>> 8); return (c ^ 0xffffffff) >>> 0; }
function chunk(type, data) {
  const len = Buffer.alloc(4); len.writeUInt32BE(data.length);
  const td = Buffer.concat([Buffer.from(type, "ascii"), data]);
  const crc = Buffer.alloc(4); crc.writeUInt32BE(crc32(td));
  return Buffer.concat([len, td, crc]);
}
function png(rgba) {
  const ihdr = Buffer.alloc(13); ihdr.writeUInt32BE(SIZE, 0); ihdr.writeUInt32BE(SIZE, 4); ihdr[8] = 8; ihdr[9] = 6;
  const raw = Buffer.alloc((SIZE * 4 + 1) * SIZE);
  for (let y = 0; y < SIZE; y++) { raw[y * (SIZE * 4 + 1)] = 0; rgba.copy(raw, y * (SIZE * 4 + 1) + 1, y * SIZE * 4, (y + 1) * SIZE * 4); }
  return Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk("IHDR", ihdr), chunk("IDAT", zlib.deflateSync(raw, { level: 9 })), chunk("IEND", Buffer.alloc(0))]);
}

fs.writeFileSync(path.join(OUT, "Island_Sand_Albedo.png"), png(albedo));
fs.writeFileSync(path.join(OUT, "Island_Sand_Normal.png"), png(normal));
fs.writeFileSync(path.join(OUT, "Island_Sand_Mask.png"), png(mask));

// planche 2x2 pour vérifier le tiling
const sheet = Buffer.alloc(SIZE * 2 * SIZE * 2 * 4);
for (let y = 0; y < SIZE * 2; y++) for (let x = 0; x < SIZE * 2; x++) albedo.copy(sheet, (y * SIZE * 2 + x) * 4, ((y % SIZE) * SIZE + (x % SIZE)) * 4, ((y % SIZE) * SIZE + (x % SIZE)) * 4 + 4);
const sheetPng = (() => {
  const W = SIZE * 2, ihdr = Buffer.alloc(13); ihdr.writeUInt32BE(W, 0); ihdr.writeUInt32BE(W, 4); ihdr[8] = 8; ihdr[9] = 6;
  const raw = Buffer.alloc((W * 4 + 1) * W);
  for (let y = 0; y < W; y++) { raw[y * (W * 4 + 1)] = 0; sheet.copy(raw, y * (W * 4 + 1) + 1, y * W * 4, (y + 1) * W * 4); }
  return Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk("IHDR", ihdr), chunk("IDAT", zlib.deflateSync(raw)), chunk("IEND", Buffer.alloc(0))]);
})();
fs.writeFileSync(path.join(__dirname, "sand_tiling_2x2.png"), sheetPng);
console.log("OK : textures de sable écrites dans " + OUT);
