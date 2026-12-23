// Node 22+, pngjs. Coordinates in this file start at the upper left.
const fs = require("fs"),
  z = require("zlib"),
  { PNG } = require("pngjs"),
  assert = require("assert");
const preview = require("path").resolve(process.argv[2]) + "/";
process.chdir(__dirname + "/..");
const env = "Assets/_Project/Art/Environment/",
  masks = env + "../Masks/",
  src = "../tilemap/";
for (const dir of [preview, env + "Props"]) fs.mkdirSync(dir, { recursive: true });
const { floor, round, min, max, abs, sqrt, sin, hypot } = Math,
  clamp = (t) => max(0, min(1, t));
const hex = (s) => s.split(" ").map((x) => parseInt(x, 16));
const rock = hex(
  "f8aec8 e76f93 d5708a c4476c c13e65 b0244e 7b1f43 5c1b35 965266 685460 48555b 0d5852 0b4b46 0a4442 12605a 92edd9",
);
const sea = hex("124c4a 0c3739 08272a 05191d"),
  bark = hex("ffc0eb e76f93 c4476c 721e37"),
  leaf = hex("c4f5ff 99e4f4 80dbee 5fcde4");
function canvas(w, h, fill = -1, ArrayType = Int32Array) {
  const p = new ArrayType(w * h).fill(fill);
  return {
    w,
    h,
    p,
    get: (x, y) => (x < 0 || y < 0 || x >= w || y >= h ? -1 : p[x + w * y]),
    set(x, y, c) {
      if (x >= 0 && x < w && y >= 0 && y < h) p[x + w * y] = c;
    },
    each(fn) {
      for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) fn(x, y, p[x + w * y]);
    },
    blit(a, X, Y, fn = (x, y, c) => c) {
      a.each((x, y, c) => {
        if (c >= 0) this.set(X + x, Y + y, fn(x, y, c));
      });
    },
    bytes() {
      let b = Buffer.alloc(p.length * 4);
      p.forEach((c, i) => {
        if (c >= 0) b.writeUInt32BE(c * 256 + 255, 4 * i);
      });
      return b;
    },
    save(path, k = 1) {
      let out = new PNG({ width: w * k, height: h * k }),
        b = this.bytes();
      for (let y = 0; y < h * k; y++)
        for (let x = 0; x < w * k; x++)
          out.data.writeUInt32BE(b.readUInt32BE(4 * (floor(y / k) * w + floor(x / k))), 4 * (y * w * k + x));
      fs.writeFileSync(path + ".png", PNG.sync.write(out));
      const read = PNG.sync.read(fs.readFileSync(path + ".png"));
      assert(read.width === w * k && read.height === h * k && read.data.equals(out.data));
    },
  };
}
// Decode hand-drawn 64x64 tileset from tilemap/tilemap gabungan.aseprite and downsample cleanly to 32x32.
function loadHandDrawnTileset() {
  const b = fs.readFileSync(src + "tilemap gabungan.aseprite");
  let pos = 128,
    ts = null;
  const nChunks = b.readUInt32LE(pos + 12) || b.readUInt16LE(pos + 6);
  let cpos = pos + 16;
  for (let c = 0; c < nChunks; c++) {
    const csize = b.readUInt32LE(cpos),
      ctype = b.readUInt16LE(cpos + 4);
    if (ctype === 0x2023) {
      const tf = b.readUInt32LE(cpos + 10),
        tcnt = b.readUInt32LE(cpos + 14),
        tw = b.readUInt16LE(cpos + 18),
        th = b.readUInt16LE(cpos + 20);
      let p = cpos + 6 + 32;
      const nlen = b.readUInt16LE(p);
      p += 2 + nlen;
      if (tf & 1) p += 8;
      const compSize = b.readUInt32LE(p);
      p += 4;
      ts = { tcnt, tw, th, raw: z.inflateSync(b.subarray(p, p + compSize)) };
      break;
    }
    cpos += csize;
  }
  assert(ts && ts.tw === 64 && ts.th === 64 && ts.tcnt >= 30, "Invalid tilemap gabungan.aseprite tileset");

  function extractClean64(tid) {
    const a = canvas(64, 64);
    const base = tid * 64 * 64 * 4;
    for (let y = 0; y < 64; y++)
      for (let x = 0; x < 64; x++) {
        const o = base + (y * 64 + x) * 4;
        if (ts.raw[o + 3] > 128) a.set(x, y, (ts.raw[o] << 16) | (ts.raw[o + 1] << 8) | ts.raw[o + 2]);
      }
    // Remove tiny stray disconnected dust specks (< 16 px) so slopes & rims stay spotless.
    const seen = new Uint8Array(64 * 64);
    for (let y = 0; y < 64; y++)
      for (let x = 0; x < 64; x++) {
        const idx = x + y * 64;
        if (seen[idx] || a.p[idx] < 0) continue;
        const q = [idx];
        seen[idx] = 1;
        for (let h = 0; h < q.length; h++) {
          const cur = q[h],
            cx = cur % 64,
            cy = floor(cur / 64);
          for (const [dx, dy] of [
            [1, 0],
            [-1, 0],
            [0, 1],
            [0, -1],
            [1, 1],
            [-1, 1],
            [1, -1],
            [-1, -1],
          ]) {
            const nx = cx + dx,
              ny = cy + dy;
            if (nx < 0 || ny < 0 || nx >= 64 || ny >= 64) continue;
            const ni = nx + ny * 64;
            if (!seen[ni] && a.p[ni] >= 0) {
              seen[ni] = 1;
              q.push(ni);
            }
          }
        }
        if (q.length < 16) for (const ci of q) a.p[ci] = -1;
      }
    // Pad 1px left edge if column 0 is empty while column 1 is solid teal (e.g. T15 / T8).
    for (let y = 0; y < 64; y++) {
      if (a.get(0, y) < 0 && a.get(1, y) >= 0) {
        const c = a.get(1, y),
          r = c >> 16,
          g = (c >> 8) & 255;
        if (r < 40 && g > r) a.set(0, y, c);
      }
    }
    return a;
  }

  const out = {};
  for (let tid = 1; tid < ts.tcnt; tid++) out[tid] = extractClean64(tid);
  return out;
}

const hand = loadHandDrawnTileset();

function flipH(a) {
  const b = canvas(a.w, a.h);
  a.each((x, y, c) => {
    if (c >= 0) b.set(a.w - 1 - x, y, c);
  });
  return b;
}
function flipV(a) {
  const b = canvas(a.w, a.h);
  a.each((x, y, c) => {
    if (c >= 0) b.set(x, a.h - 1 - y, c);
  });
  return b;
}
function cloneTile(a) {
  const b = canvas(a.w, a.h);
  b.p.set(a.p);
  return b;
}
function shiftWrap(a, sx, sy) {
  const b = canvas(a.w, a.h);
  a.each((x, y, c) => b.set((x + sx + a.w) % a.w, (y + sy + a.h) % a.h, c));
  return b;
}
function addSubtleInteriorStrata(a, v) {
  const b = cloneTile(a);
  if (v === 0) return b;
  // Keep outer 4px border identical to hand[13] (#0a4c46) so solid 64x64 interior tile joins have zero dashes.
  const shades = [0x0d5852, 0x0c514b, 0x0a4c46];
  b.each((x, y, c) => {
    if (c < 0 || x < 4 || x >= a.w - 4 || y < 4 || y >= a.h - 4) return;
    const r = c >> 16,
      g = (c >> 8) & 255;
    if (r < 40 && g > r) {
      const band = sin(y * 0.22 + v * 1.7 + sin(x * 0.1 + v * 2.3) * 0.8);
      if (band < -0.72) b.set(x, y, shades[2]);
      else if (band < -0.18) b.set(x, y, shades[1]);
    }
  });
  return b;
}

// Compose any 47-tile blob bitmask + variant directly from the user's hand-drawn tiles!
// Bitmask: N=1, E=2, S=4, W=8, NE=16, SE=32, SW=64, NW=128
//   Top edge    (!N, E+S+W+SE+SW) = 110
//   Bottom edge (!S, N+E+W+NE+NW) = 155
//   Left edge   (!W, N+E+S+NE+SE) = 55
//   Right edge  (!E, N+S+W+SW+NW) = 205
// Source mapping in tilemap gabungan.aseprite:
//   Outer 3x3:   TL=5, Top=6, TR=7, Left=12, Solid=13, Right=14, BL=20, Bot=21, BR=22
//   Inner 3x3:   InnerSE=1, InnerBot=2, InnerSW=3, InnerRight=8, InnerLeft=9, InnerNE=15, InnerTop=16, InnerNW=17
//   Pillar V:    TopCap=4, Mid=11, BotCap=19
//   Bridge H:    LeftCap=24, Mid=23, RightCap=25
//   45° Slopes:  TL=26, TR=27, BL=28, BR=29
function buildBlobTile(m, v) {
  const N = !!(m & 1),
    E = !!(m & 2),
    S = !!(m & 4),
    W = !!(m & 8);
  const NE = !!(m & 16),
    SE = !!(m & 32),
    SW = !!(m & 64),
    NW = !!(m & 128);

  // Full-tile direct matches preserve 100% of the user's hand-drawn tile intact!
  if (m === 255) return addSubtleInteriorStrata(hand[13], v);
  if (m === 110) {
    if (v === 0) return cloneTile(hand[6]);
    if (v === 1) return cloneTile(hand[16]);
    if (v === 2) return flipH(hand[6]);
    return flipH(hand[16]);
  }
  if (m === 155) {
    if (v === 0) return cloneTile(hand[21]);
    if (v === 1) return cloneTile(hand[2]);
    if (v === 2) return flipH(hand[21]);
    return flipH(hand[2]);
  }
  if (m === 55) {
    if (v === 0) return cloneTile(hand[12]);
    if (v === 1) return cloneTile(hand[9]);
    if (v === 2) return flipV(hand[12]);
    return flipV(hand[9]);
  }
  if (m === 205) {
    if (v === 0) return cloneTile(hand[14]);
    if (v === 1) return cloneTile(hand[8]);
    if (v === 2) return flipV(hand[14]);
    return flipV(hand[8]);
  }
  if (m === 38) return v === 0 ? cloneTile(hand[5]) : addSubtleInteriorStrata(hand[5], v);
  if (m === 76) return v === 0 ? cloneTile(hand[7]) : addSubtleInteriorStrata(hand[7], v);
  if (m === 19) return v === 0 ? cloneTile(hand[20]) : addSubtleInteriorStrata(hand[20], v);
  if (m === 137) return v === 0 ? cloneTile(hand[22]) : addSubtleInteriorStrata(hand[22], v);
  if (m === 223) return addSubtleInteriorStrata(hand[1], v);
  if (m === 191) return addSubtleInteriorStrata(hand[3], v);
  if (m === 239) return addSubtleInteriorStrata(hand[15], v);
  if (m === 127) return addSubtleInteriorStrata(hand[17], v);
  if (m === 4) return cloneTile(hand[4]);
  if (m === 5) return v === 0 ? cloneTile(hand[11]) : flipV(hand[11]);
  if (m === 1) return cloneTile(hand[19]);
  if (m === 2) return cloneTile(hand[24]);
  if (m === 10) return v === 0 ? cloneTile(hand[23]) : flipH(hand[23]);
  if (m === 8) return cloneTile(hand[25]);

  // Quadrant stitching for all remaining compound 47-blob shapes using exact hand-drawn quadrants.
  const thinV = !W && !E && (N || S);
  const thinH = !N && !S && (W || E);
  const topSrc = v % 2 ? hand[16] : hand[6];
  const botSrc = v % 2 ? hand[2] : hand[21];
  const leftSrc = v % 2 ? hand[9] : hand[12];
  const rightSrc = v % 2 ? hand[8] : hand[14];

  const qNW = !N && !W ? (thinV ? hand[4] : thinH ? hand[24] : hand[5])
    : !N && W ? (thinH ? hand[23] : topSrc)
    : N && !W ? (thinV ? hand[11] : leftSrc)
    : !NW ? hand[17]
    : hand[13];

  const qNE = !N && !E ? (thinV ? hand[4] : thinH ? hand[25] : hand[7])
    : !N && E ? (thinH ? hand[23] : topSrc)
    : N && !E ? (thinV ? hand[11] : rightSrc)
    : !NE ? hand[15]
    : hand[13];

  const qSW = !S && !W ? (thinV ? hand[19] : thinH ? hand[24] : hand[20])
    : !S && W ? (thinH ? hand[23] : botSrc)
    : S && !W ? (thinV ? hand[11] : leftSrc)
    : !SW ? hand[3]
    : hand[13];

  const qSE = !S && !E ? (thinV ? hand[19] : thinH ? hand[25] : hand[22])
    : !S && E ? (thinH ? hand[23] : botSrc)
    : S && !E ? (thinV ? hand[11] : rightSrc)
    : !SE ? hand[1]
    : hand[13];

  const out = canvas(64, 64);
  for (let y = 0; y < 64; y++)
    for (let x = 0; x < 64; x++) {
      const srcTile = y < 32 ? (x < 32 ? qNW : qNE) : x < 32 ? qSW : qSE;
      out.set(x, y, srcTile.get(x, y));
    }
  return v > 0 ? addSubtleInteriorStrata(out, v) : out;
}

function toBgSilhouette(a) {
  const b = canvas(a.w, a.h);
  a.each((x, y, c) => {
    if (c < 0) return;
    const r = c >> 16,
      g = (c >> 8) & 255,
      bl = c & 255;
    if (r < 40 && g > r) b.set(x, y, sea[3]);
    else if (r <= 155) b.set(x, y, sea[2]);
    else if (r >= 225 && g >= 105) b.set(x, y, sea[0]);
    else b.set(x, y, sea[1]);
  });
  return b;
}
const names = [
  "tileset_tier1_coral_32",
  "tileset_tier1_coral_bg_silhouette_32",
  "tileset_tier1_coral_slopes_32",
  "tileset_tier1_coral_bg_slopes_32",
];
const slots = [
  ...fs.readFileSync(env + names[0] + ".png.meta", "utf8").matchAll(/name: coral_blob_(\d+)(?:_v(\d+))?/g),
].map((m) => [+m[1], +m[2] || 0]);
assert.equal(slots.length, 64);
function mask(a, terrain) {
  const out = canvas(a.w, a.h, 0);
  let R = canvas(a.w, a.h, 0, Float64Array),
    B = canvas(a.w, a.h, 0, Float64Array);
  let top = a.h,
    bottom = 0;
  a.each((x, y, c) => {
    if (c >= 0) {
      top = min(top, y);
      bottom = max(bottom, y);
    }
  });
  a.each((x, y, c) => {
    if (c < 0) return;
    if (!terrain) {
      const norm = (bottom - y) / max(1, bottom - top);
      R.set(
        x,
        y,
        a.get(x, y - 1) < 0 || (a.get(x + 1, y) < 0 && norm >= 0.35) ? 255 : a.get(x, y - 2) < 0 ? 115 : 0,
      );
      B.set(
        x,
        y,
        a.get(x, y + 1) < 0 || a.get(x - 1, y + 1) < 0 ? 255 : norm < 0.25 ? 175 : norm < 0.55 ? 90 : 0,
      );
      return;
    }
    const rad = a.w >= 64 ? 10 : 6;
    let dx = 0,
      dy = 0,
      dist = rad + 1;
    for (let i = -rad; i <= rad; i++)
      for (let j = -rad; j <= rad; j++) {
        let r = hypot(i, j);
        if (
          !r ||
          r > rad ||
          a.get(x + i, y + j) >= 0 ||
          (terrain && (x + i < 0 || x + i >= a.w || y + j < 0 || y + j >= a.h))
        )
          continue;
        dist = min(r, dist);
        dx += i / r / (r * r + 0.35);
        dy -= j / r / (r * r + 0.35);
      }
    const dot = (dx * 0.24 + dy * 0.97) / (hypot(dx, dy) * hypot(0.24, 0.97) || 1),
      f = clamp(1 - (dist - 1) / (rad - 0.5)) ** 1.65;
    R.set(x, y, 215 * f * clamp((dot + 0.18) / 1.18) ** 1.35);
    B.set(x, y, 210 * f * clamp((0.1 - dot) / 1.1) ** 1.25);
  });
  function blur(a) {
    let b = canvas(a.w, a.h, 0, Float64Array);
    b.each((x, y) => {
      let sum = 0,
        n = 0;
      for (let i = -1; i <= 1; i++)
        for (let j = -1; j <= 1; j++) {
          let c = a.get(max(0, min(a.w - 1, x + i)), max(0, min(a.h - 1, y + j))),
            w = (i ? 1 : 2) * (j ? 1 : 2);
          if (c >= 0) {
            sum += c * w;
            n += w;
          }
        }
      b.set(x, y, sum / n);
    });
    return b;
  }
  if (terrain) {
    R = blur(blur(R));
    B = blur(blur(B));
  }
  a.each((x, y, c) => {
    if (c < 0) return;
    const red = c >> 16,
      grn = (c >> 8) & 255,
      blu = c & 255;
    let g = 0;
    if (terrain) {
      if (red < 40 && grn > red) g = 255;
      else if (red > 160 && red > blu) g = 0;
      else if (red <= 160) {
        // Smooth transition across the hand-drawn plum-slate bridge (#965266 -> #685460 -> #48555B -> teal).
        g = round(clamp((158 - red) / 118) * 220);
      }
    } else {
      g = blu >= 220 && grn >= 190 && blu > red ? 255 : 0;
    }
    out.set(x, y, (round(R.get(x, y)) << 16) + (g << 8) + round(B.get(x, y)));
  });
  return out;
}
function sheet(slopes) {
  const tile = 64,
    size = slopes ? 256 : 512,
    A = canvas(size, size),
    B = canvas(size, size),
    M = canvas(size, size, 0),
    tiles = [];
  if (slopes)
    for (const [i, img] of [
      [2, A],
      [3, B],
    ]) {
      const old = PNG.sync.read(fs.readFileSync(env + names[i] + ".png"));
      const scale = old.width === 128 ? 2 : 1;
      img.each((x, y) => {
        if (y < tile) return;
        const sx = floor(x / scale),
          sy = floor(y / scale);
        let c = old.data.readUInt32BE((sx + sy * old.width) * 4);
        if (c & 255) img.set(x, y, c >>> 8);
      });
    }
  const slopeIds = [26, 27, 28, 29];
  for (let i = 0; i < (slopes ? 16 : 64); i++) {
    let X = (i * tile) % size,
      Y = floor((i * tile) / size) * tile,
      a,
      b;
    if (slopes && i >= 4) {
      a = canvas(tile, tile);
      b = canvas(tile, tile);
      a.each((x, y) => {
        a.set(x, y, A.get(X + x, Y + y));
        b.set(x, y, B.get(X + x, Y + y));
      });
    } else {
      a = slopes ? cloneTile(hand[slopeIds[i]]) : buildBlobTile(slots[i][0], slots[i][1]);
      b = toBgSilhouette(a);
    }
    let m = mask(a, true);
    A.blit(a, X, Y);
    B.blit(b, X, Y);
    M.blit(m, X, Y);
    tiles.push({ a, b, m });
  }
  let n = slopes ? 2 : 0;
  A.save(env + names[n]);
  B.save(env + names[n + 1]);
  M.save(masks + names[n] + "_Mask");
  return { A, B, M, tiles };
}
const blob = sheet(false),
  slope = sheet(true);
for (const s of [blob, slope]) {
  for (const bit of [0, 8, 16]) assert(s.M.p.some((c) => (c >> bit) & 255));
}
assert.equal(new Set(slope.tiles.slice(0, 4).map((t) => t.a.bytes().toString("hex"))).size, 4);

// Reference cel is a single, cropped RGBA layer.
function reference() {
  const b = fs.readFileSync(src + "tananman.aseprite");
  for (let i = 144; i < b.length; i += b.readUInt32LE(i))
    if (b.readUInt16LE(i + 4) === 0x2005) {
      const a = canvas(b.readUInt16LE(i + 22), b.readUInt16LE(i + 24)),
        pixels = z.inflateSync(b.subarray(i + 26));
      a.each((x, y) => {
        let c = pixels.readUInt32BE(4 * (x + y * a.w));
        if (c & 255) a.set(x, y, c >>> 8);
      });
      return a;
    }
}
const log = reference();
const plants =
  "coral_log_curved coral_stump_short coral_branch_tall sunpetall_bush cyan_kelp coral_anemone coral_pebbles ceiling_tendrils".split(
    " ",
  );
const atlas = canvas(256, 128),
  glow = canvas(256, 128, 0);
const flora = plants.map((name, i) => {
  const [w, h, X, Y] = [
    [96, 48, 0, 16],
    [48, 32, 104, 32],
    [48, 64, 160, 0],
    [48, 32, 0, 96],
    [32, 64, 56, 64],
    [32, 32, 104, 96],
    [32, 16, 160, 112],
    [32, 48, 216, 80],
  ][i];
  let a = canvas(w, h);
  function oval(cx, cy, rx, ry, p = bark) {
    a.each((x, y) => {
      let u = (x - cx) / rx,
        v = (y - cy) / ry,
        d = u * u + v * v;
      if (d <= 1)
        a.set(
          x,
          y,
          p[v > 0.48 || u < -0.78 ? 3 : v > 0.05 || u < -0.45 ? 2 : v < -0.48 && u > -0.35 ? 0 : 1],
        );
    });
  }
  function stem(points, p = bark) {
    let f = canvas(w, h);
    for (let k = 1; k < points.length; k++) {
      let [x, y, r] = points[k - 1],
        [X, Y, R] = points[k];
      for (let t = 0; t <= 1; t += 0.025) {
        let cx = x + (X - x) * t,
          cy = y + (Y - y) * t,
          s = r + (R - r) * t;
        for (let l = floor(cx - s); l <= cx + s; l++)
          for (let j = floor(cy - s); j <= cy + s; j++) {
            let u = (l - cx) / s,
              v = (j - cy) / s;
            if (u * u + v * v <= 1) f.set(l, j, max(f.get(l, j), round(100 * (1 + 0.65 * u - 0.76 * v))));
          }
      }
    }
    f.each((x, y, c) => {
      if (c >= 0) a.set(x, y, p[c > 174 ? 0 : c > 119 ? 1 : c > 74 ? 2 : 3]);
    });
  }
  function frond(x, y, dx, dy, r) {
    let L = hypot(dx, dy);
    a.each((u, v) => {
      let t = ((u - x) * dx + (v - y) * dy) / L / L;
      if (t < 0 || t > 1) return;
      let s = ((v - y) * dx - (u - x) * dy) / L + sin(t * 3.14) * r * 0.4;
      if (abs(s) < r * sin(t * 3.14) ** 0.77 + 0.4)
        a.set(u, v, leaf[t > 0.8 || abs(s) < 0.55 ? 0 : s > 0 ? 1 : s < -0.6 * r ? 3 : 2]);
    });
  }
  function spray(x, y, k = 1) {
    frond(x, y, -6 * k, -6, 2);
    frond(x, y, 4 * k, -10, 2.6);
    frond(x, y, 8 * k, -3, 1.7);
  }
  switch (i) {
    case 0:
      a.each((x, y) => a.set(x, y, log.get(floor((x * log.w) / w), floor((y * log.h) / h))));
      break;
    case 1:
      stem([
        [14, 30, 6],
        [28, 22, 7],
        [33, 11, 6],
      ]);
      stem([
        [26, 23, 4],
        [13, 18, 3],
        [9, 12, 2],
      ]);
      oval(33, 10, 6, 3);
      oval(33, 10, 4, 1, bark.slice().reverse());
      spray(10, 13);
      spray(24, 20, -1);
      oval(8, 29, 7, 2);
      break;
    case 2:
      stem([
        [20, 62, 7],
        [26, 47, 5],
        [20, 33, 4],
        [23, 18, 3],
        [19, 11, 1.6],
      ]);
      stem([
        [24, 47, 4],
        [36, 36, 3],
        [36, 23, 1.6],
      ]);
      stem([
        [21, 36, 3],
        [10, 30, 2],
        [8, 20, 1.4],
      ]);
      stem([
        [22, 23, 2],
        [31, 15, 1],
      ]);
      for (let [x, y] of [
        [8, 20],
        [19, 11],
        [31, 15],
        [36, 24],
        [35, 39],
        [17, 46],
      ])
        spray(x, y);
      for (let x of [6, 36])
        stem([
          [21, 56, 4],
          [x, 63, 1],
        ]);
      break;
    case 3:
      for (let j = -2; j <= 2; j++) {
        let x = 23 + j * 8,
          y = 11 + j * j * 2;
        stem([
          [23, 32, 4],
          [x, y, 1.5],
        ]);
        spray(x, y, j < 0 ? -1 : 1);
      }
      for (let j = -3; j <= 3; j++) frond(23 + j * 3, 31, j * 4, -14 + abs(j) * 2, 3.6);
      break;
    case 4:
      for (let j = -1; j <= 1; j++) {
        let pts = [];
        for (let k = 0; k <= 50; k++) {
          let t = k / 50;
          pts.push([
            15 + j * t * 9 + 4 * sin(10 * t + j),
            60 - t * (57 - j * j * 12 + j * 4),
            0.6 + 3 * abs(sin(t * 7 + j)) * (1 - t ** 6),
          ]);
        }
        stem(pts, leaf);
      }
      oval(14, 60, 10, 4);
      oval(23, 61, 6, 3);
      break;
    case 5:
      for (let [x, y, r] of [
        [16, 9, 9],
        [6, 20, 6],
        [24, 17, 7],
        [15, 25, 5],
      ]) {
        stem([
          [15, 31, 3],
          [x, y, 2],
        ]);
        oval(x, y, r, r * 0.72);
        for (let j = -1; j <= 1; j++) oval(x + j * r * 0.53, y + r * 0.41, 1.5, 2, leaf);
        oval(x + 1, y - 2, r * 0.48, 1.5, leaf);
      }
      break;
    case 6:
      for (let [x, y, r, p] of [
        [17, 10, 7, bark],
        [7, 12, 5, sea],
        [25, 13, 5, bark],
        [14, 14, 4, sea],
        [2, 15, 2, bark],
      ])
        oval(x, y, r, r * 0.72, p);
      frond(23, 10, 4, -6, 1.4);
      frond(22, 10, -1, -4, 1);
      break;
    case 7:
      for (let j = -1; j <= 1; j++) {
        let pts = [],
          len = 39 - 13 * j * j + j * 5;
        for (let k = 0; k <= len; k++)
          pts.push([16 + 9 * j + 3 * sin(k * 0.23 + j), k, 3.4 - (2.5 * k) / len]);
        stem(pts);
        let x = pts.at(-1)[0];
        oval(x, len + 2, 2.6, 4, leaf);
        frond(x, len - 5, j ? 5 * j : -5, 5, 2);
      }
      oval(16, 0, 15, 5);
  }
  const m = mask(a, false);
  assert(a.p.includes(-1) && [0, 8, 16].every((s) => m.p.some((c) => (c >> s) & 255)), name);
  a.save(env + "Props/spr_prop_" + name);
  m.save(masks + "spr_prop_" + name + "_Mask");
  atlas.blit(a, X, Y);
  glow.blit(m, X, Y, (x, y, c) => (c & 65280 ? leaf[1] : 0));
  return { a, m, X, Y };
});
const props = canvas(272, 280, 0x082531);
props.blit(atlas, 8, 8);
props.blit(glow, 8, 144);
props.save(preview + "preview_sunpetall_props", 4);
const contact = canvas(1600, 624, 0x082531);
for (const [k, key] of ["A", "B", "M"].entries()) {
  blob.tiles.forEach((q, i) =>
    contact.blit(q[key.toLowerCase()], 12 + 532 * k + (i % 8) * 65, 12 + floor(i / 8) * 65),
  );
  slope.tiles.slice(0, 4).forEach((q, i) => contact.blit(q[key.toLowerCase()], 120 + 532 * k + i * 74, 544));
}
contact.save(preview + "preview_tileset_64_and_slopes", 1);

// Aseprite single-frame RGBA with one editable compressed cel per layer.
const join = Buffer.concat,
  zeros = Buffer.alloc;
function word(x) {
  let b = zeros(2);
  b.writeUInt16LE(x);
  return b;
}
function uint(x) {
  let b = zeros(4);
  b.writeUInt32LE(x);
  return b;
}
function chunk(type, ...data) {
  let b = join(data);
  return join([uint(b.length + 6), word(type), b]);
}
function ase(name, w, h, layers) {
  const palette = [...new Set([...rock, ...bark, ...leaf, ...sea])];
  let chunks = [
    chunk(
      0x2019,
      uint(palette.length),
      uint(0),
      uint(palette.length - 1),
      zeros(8),
      ...palette.map((c) => Buffer.from([0, 0, c >> 16, c >> 8, c, 255])),
    ),
  ];
  layers.forEach(([title, a, x, y, visible = true], i) => {
    chunks.push(
      chunk(
        0x2004,
        word(visible ? 3 : 2),
        zeros(10),
        Buffer.from([255, 0, 0, 0]),
        word(title.length),
        Buffer.from(title),
      ),
    );
    chunks.push(
      chunk(
        0x2005,
        word(i),
        word(x),
        word(y),
        Buffer.from([255]),
        word(2),
        zeros(7),
        word(a.w),
        word(a.h),
        z.deflateSync(a.bytes()),
      ),
    );
  });
  const frame = join([
    uint(16 + join(chunks).length),
    word(0xf1fa),
    word(chunks.length),
    word(100),
    word(0),
    uint(chunks.length),
    ...chunks,
  ]);
  const header = join([
    uint(frame.length + 128),
    word(0xa5e0),
    word(1),
    word(w),
    word(h),
    word(32),
    uint(1),
    word(100),
    zeros(12),
    word(palette.length),
    Buffer.from([1, 1]),
    zeros(4),
    word(32),
    word(32),
    zeros(84),
  ]);
  assert.equal(header.length, 128);
  let path = src + name + ".aseprite";
  fs.writeFileSync(path, join([header, frame]));
  let b = fs.readFileSync(path),
    pos = 144,
    count = 0;
  assert.equal(b.length, b.readUInt32LE(0));
  assert.equal(b.length - 128, b.readUInt32LE(128));
  for (let i = 0; i < b.readUInt32LE(140); i++) {
    let end = pos + b.readUInt32LE(pos);
    if (b.readUInt16LE(pos + 4) === 0x2005) {
      let a = layers[b.readUInt16LE(pos + 6)][1];
      assert.equal(a.w, b.readUInt16LE(pos + 22));
      assert.equal(a.h, b.readUInt16LE(pos + 24));
      assert(z.inflateSync(b.subarray(pos + 26, end)).equals(a.bytes()));
      count++;
    }
    pos = end;
  }
  assert(pos === b.length && count === layers.length);
  console.log(name, count, "cels verified");
}
function strip(a) {
  let q = canvas(256, 64);
  q.blit(a, 0, 0);
  return q;
}
ase("sunpetall_coral_tileset_32", 512, 576, [
  ["Terrain_64Blob", blob.A, 0, 0],
  ["Slopes_45Deg", strip(slope.A), 0, 512],
  ["BG_Silhouette_64Blob", blob.B, 0, 0, false],
  ["BG_Slopes_45Deg", strip(slope.B), 0, 512, false],
]);
ase("sunpetall_flora_props_32", 256, 128, [
  ...flora.map(({ a, X, Y }, i) => [plants[i], a, X, Y]),
  ["Reference_tananman", log, 0, 0, false],
]);

// Preview uses native 64x64 tiles with the same NESW and gated diagonal bits as the two SeabedRuleTiles.
const cave = canvas(1536, 896),
  bayer = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5];
function mix(a, b, t, l = 1) {
  return [16, 8, 0].reduce(
    (c, s) => c + (min(255, round(l * (((a >> s) & 255) * (1 - t) + ((b >> s) & 255) * t))) << s),
    0,
  );
}
cave.each((x, y) =>
  cave.set(
    x,
    y,
    mix(
      0x247e92,
      0x072541,
      clamp(y / 800 + 0.035 * sin(x * 0.021 + y * 0.009) + 0.025 * sin(x * 0.04 + y * 0.02)),
    ),
  ),
);
function paint(bg) {
  const floorY = bg
    ? [7, 7, 6, 6, 7, 8, 8, 9, 8, 8, 7, 6, 6, 7, 7, 9, 9, 8, 7, 6, 6, 6, 7, 7]
    : [7, 7, 7, 7, 7, 8, 9, 9, 9, 9, 10, 11, 11, 11, 11, 10, 9, 9, 9, 9, 8, 7, 7, 7];
  const roof = bg
    ? [6, 6, 5, 4, 3, 2, 2, 2, 2, 3, 4, 4, 4, 4, 4, 3, 3, 3, 4, 4, 5, 5, 5, 5]
    : [4, 4, 3, 3, 3, 3, 3, 2, 2, 1, 1, 0, 0, 0, 1, 1, 2, 2, 2, 2, 3, 3, 4, 4];
  const solid = (x, y) => {
    x = max(0, min(x, 23));
    return y >= floorY[x] || y < roof[x];
  };
  const grid = [],
    air = [];
  let n = 0;
  for (let y = 0; y < 14; y++)
    for (let x = 0; x < 24; x++) {
      if (!solid(x, y)) {
        air.push([x, y]);
        continue;
      }
      let m = 0;
      [
        [0, -1],
        [1, 0],
        [0, 1],
        [-1, 0],
        [1, -1],
        [1, 1],
        [-1, 1],
        [-1, -1],
      ].forEach(([i, j], k) => {
        if (solid(x + i, y + j) && (k < 4 || (solid(x + i, y) && solid(x, y + j)))) m |= 1 << k;
      });
      let k = [38, 76, 19, 137].indexOf(m);
      if (k >= 0 && ++n % 3 !== 0) {
        grid.push([x, y, slope.tiles[k]]);
        air.push([x, y]);
        continue;
      }
      let choices = blob.tiles.filter((_, i) => slots[i][0] === m);
      grid.push([x, y, choices[floor(abs(sin(x * 99 + y * 11)) * choices.length) % choices.length]]);
    }
  const depth = Array.from({ length: 336 }, (_, i) =>
    min(1, ...air.map(([x, y]) => hypot((i % 24) - x, floor(i / 24) - y) / 4)),
  );
  const sample = (x, y) => depth[min(23, max(0, x)) + 24 * min(13, max(0, y))];
  for (let [x, y, q] of grid) {
    if (bg) {
      cave.blit(q.b, x * 64, y * 64, (i, j, c) => mix(c, 0x16617a, 0.46));
      continue;
    }
    cave.blit(q.a, x * 64, y * 64, (i, j, c) => {
      let g = ((q.m.get(i, j) >> 8) & 255) / 255;
      if (!g) return c;
      let u = x + (i - 31.5) / 64,
        v = y + (j - 31.5) / 64,
        X = floor(u),
        Y = floor(v);
      const row = (r) => sample(X, r) * (1 - u + X) + sample(X + 1, r) * (u - X);
      let d = row(Y) * (1 - v + Y) + row(Y + 1) * (v - Y);
      let bi = floor(i / 2) % 4,
        bj = floor(j / 2) % 4;
      let t = clamp(round(d * 4 + ((bayer[bi + 4 * bj] + 0.5) / 16 - 0.5) * 0.35) / 4);
      return mix(c, mix(0x146e66, 0x04181a, t, ((c >> 8) & 255) / 79), g * 0.85);
    });
  }
}
paint(true);
paint(false);
for (let [i, x, y] of [
  [0, 2.5, 7],
  [1, 7.5, 9],
  [2, 18.5, 9],
  [3, 13, 11],
  [4, 22.5, 7],
  [5, 9, 9],
  [6, 14.5, 11],
  [7, 4.5, 3],
  [7, 17.5, 2],
  [7, 21.5, 3],
]) {
  let a = flora[i].a;
  let ox = round(64 * x - a.w),
    oy = round(64 * y + (i === 7 ? -10 : 4 - a.h * 2));
  a.each((px, py, c) => {
    if (c < 0) return;
    for (let dy = 0; dy < 2; dy++) for (let dx = 0; dx < 2; dx++) cave.set(ox + px * 2 + dx, oy + py * 2 + dy, c);
  });
}
cave.save(preview + "preview_cave_mockup_24x14", 1);
console.log("Verified PNG round trips:", preview);
