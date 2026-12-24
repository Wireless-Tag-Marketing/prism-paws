import type { AccessoryHead } from './accessories';
import type { CustomCastId } from './cast';
import echo from '../echo.json';
import paopao from '../paopao.json';

// Each stock rig has different markings. Remap its lit and shadowed fur
// separately from pupils, irises, nose, ears and whiskers. Coordinates are
// relative to the moving head in the 1024 x 768 capture, not the desktop.
const clamp = (v: number) => Math.min(1, Math.max(0, v));

const rgb = (hex: string) => [1, 3, 5].map(i => parseInt(hex.slice(i, i + 2), 16));
const tabbyPalette = (skin: typeof echo | typeof paopao) =>
  [...rgb(skin.furColor), ...rgb(skin.stripeColor), ...rgb(skin.bellyBibColor)];
const ginger = tabbyPalette(echo);
const silver = tabbyPalette(paopao);

// Both orange-tabby actors use the original ringed tail and side stripes.
// The guest face is sampled at six-degree increments, the resident turns
// continuously in the other direction. Project the blaze onto each view.
function colorTabby(pixels: ImageData, head: AccessoryHead, left: number, sx: number, sy: number, isSilver: boolean) {
  const [red, green, blue, stripeR, stripeG, stripeB, bibR, bibG, bibB] = isSilver ? silver : ginger;
  const { data: p, width, height } = pixels;
  const unit = 281.47 / head.width;
  const dx = unit / sx;
  const x0 = (left / sx - head.x) * unit;
  const yaw = head.yaw > 0 ? Math.min(45, Math.round(head.yaw / 6) * 6) : head.yaw;
  const turn = Math.sin(yaw * Math.PI / 180) * Math.SQRT2;
  const profile = Math.abs(turn);
  const nose = -3 - 88 * turn;
  for (let y = 0, i = 0; y < height; y++) {
    const v = (y / sy - head.y) * unit;
    const faceY = v + 12 * profile;
    const bridge = -3 - turn * (61 + 27 * clamp((faceY + 18) / 94));
    const bridgeWidth = isSilver ? 24 * clamp((faceY + 23) / 36) : 18 * clamp((faceY + 16) / 34);
    const blaze = (bridgeWidth + 52 * clamp((faceY - 47) / 36)) * (1 - .34 * profile);
    const chest = clamp((v - 82) / 31);
    const chestWidth = (isSilver ? 95 : 137) - 35 * clamp((v - 141) / 143) + 35 * profile;
    const seatedSocks = (1 - profile) * clamp((v - 287) / 29);
    for (let x = 0; x < width; x++, i += 4) {
      const r = p[i], g = p[i + 1], b = p[i + 2];
      if (p[i + 3] < 12 || r < 100 || b > 240) continue;
      const u = x0 + x * dx;
      let keep = 0;
      let eye = 0;
      if (v < 105 && Math.abs(u) < 154) {
        // Feather the compressed edges of the eyelids, nose and ears.
        if (v < -27) keep = clamp((b - g + 70) / 58) * clamp((-v - 27) / 12);
        if (v > -10 && v < 73) {
          eye = clamp((82 - r + g) / 32) * clamp((g - b - 22) / 31) * clamp((73 - v) / 9);
          keep = Math.max(eye, clamp((185 - r) / 62));
        }
        if (faceY > 60) {
          const pink = clamp((b - g + 55) / 53) * clamp((r - g - 19) / 33);
          const muzzle = clamp((29 - Math.abs(u - nose)) / 9) * clamp((faceY - 60) / 10);
          keep = Math.max(keep, muzzle * Math.max(pink, clamp((224 - r) / 37)));
        }
      }
      const walkingSocks = profile * clamp((v - 154 - 55 * clamp((Math.abs(u) - 203) / 139)) / 54);
      const white = Math.max(
        clamp((64 - (r - g)) / 47),
        clamp((blaze - Math.abs(u - bridge)) / 5),
        chest * clamp((chestWidth - Math.abs(u + 21 * turn)) / 17),
        seatedSocks + walkingSocks,
      );
      // The atlas ranges from G=95 on the stripes to G=163 on lit fur.
      // Retain shadows across the muzzle, under the belly and between paws.
      const light = (g - 95) / 68;
      const shade = Math.min(1, (r + 66 * (1 - clamp(light))) / 249) * white * (1 - keep);
      const tabby = (1 - white) * (1 - keep);
      p[i] = (stripeR + light * (red - stripeR)) * tabby + bibR * shade + r * (keep - (isSilver ? .32 : .12) * eye);
      p[i + 1] = (stripeG + light * (green - stripeG)) * tabby + bibG * shade + g * (keep - .11 * eye);
      p[i + 2] = (stripeB + light * (blue - stripeB)) * tabby + bibB * shade + b * (keep - (isSilver ? -.18 : .15) * eye);
      if (isSilver && faceY > 66 && faceY < 86) {
        const xSpot = u - nose;
        const delta = Math.abs(xSpot) - 24 * (1 - .28 * profile);
        const d2 = delta * delta + (faceY - 76) ** 2;
        const ink = .66 * clamp(((xSpot < 0 ? 50 : 27) - d2) / 23) * (1 - profile) * white;
        p[i] += (82 - p[i]) * ink;
        p[i + 1] += (72 - p[i + 1]) * ink;
        p[i + 2] += (68 - p[i + 2]) * ink;
      }
    }
  }
}

function colorCoat(pixels: ImageData, id: CustomCastId, head: AccessoryHead, left: number, sx: number, sy: number) {
  const { data: p, width, height } = pixels;
  const unit = 281.47 / head.width;
  const dx = unit / sx;
  const x0 = (left / sx - head.x) * unit;
  const turn = Math.max(-1, Math.min(1, head.yaw / 45));
  const somali = id === 'nannan';
  const bicolor = id === 'ruyi';
  for (let y = 0, i = 0; y < height; y++) {
    const v = (y / sy - head.y) * unit;
    const bibCenter = turn * Math.min(96, Math.max(0, v - 80) * 0.52);
    const bibWidth = 62 + 63 * clamp(1 - Math.abs(v - 135) / 52) - 24 * clamp((v - 216) / 84);
    for (let x = 0; x < width; x++, i += 4) {
      if (p[i + 3] < 12) continue;
      const r = p[i], g = p[i + 1], b = p[i + 2];
      const u = x0 + x * dx;
      const face = v > -45 && v < 103 && Math.abs(u) < 154;
      if (face && (Math.max(r, g, b) < (bicolor ? 15 : 40) || Math.min(r, g, b) > 249)) continue;
      // The blue eyes on the fluffy and short-haired rigs and the green
      // eyes on the white-bib rig are the only saturated cool colors.
      if (face && (bicolor ? g > b + 18 && g > r + 5 : b > r + 22 && b > g + 9)) {
        const f = clamp(((bicolor ? g : b) - 94) / 153);
        p[i] = somali ? 60 + 148 * f : 118 + 136 * f;
        p[i + 1] = somali ? 98 + 133 * f : (bicolor ? 78 + 143 * f : 50 + 131 * f);
        p[i + 2] = somali ? 37 + 63 * f : (bicolor ? 29 + 110 * f : 12 + 67 * f);
        continue;
      }
      if (r > g + 27 && b > g - 10) {
        // Pink inner ears and nose, including the open mouth in the yowl.
        if (somali && face && v > 54 && Math.abs(u) < 24) {
          p[i] = r * .53; p[i + 1] = g * .35; p[i + 2] = b * .27;
        }
        continue;
      }
      if (bicolor) {
        // Preserve the white muzzle, socks, chest, tail tip and highlights.
        if (g > 212) continue;
        const shade = clamp((Math.max(r, g, b) - 13) / 13);
        const light = Math.min(1, g / 48);
        const white = clamp((g - 54) / 158);
        p[i] = (96 + 42 * light) * shade * (1 - white) + 243 * white;
        p[i + 1] = (112 + 40 * light) * shade * (1 - white) + 243 * white;
        p[i + 2] = (140 + 38 * light) * shade * (1 - white) + 240 * white;
      } else if (somali) {
        const light = clamp((g - 116) / 130);
        const bib = clamp((v - 84) / 17) * clamp((bibWidth - Math.abs(u - bibCenter)) / 12)
          * clamp((v < 335 ? 1 : (355 - v) / 20)) * light;
        p[i] = 146 + light * 50 + bib * 59;
        p[i + 1] = 61 + light * 44 + bib * 103;
        p[i + 2] = 32 + light * 25 + bib * 87;
      } else {
        if (v < -55 && Math.abs(u) < 121 && r > g + 13 && g < 121 && g > 73) {
          p[i] = 190; p[i + 1] = 148; p[i + 2] = 160;
          continue;
        }
        const light = clamp((g - 34) / 210);
        p[i] = 89 + light * 29;
        p[i + 1] = 101 + light * 30;
        p[i + 2] = 123 + light * 30;
      }
    }
  }
}

/** Reuse a single CPU-backed surface at the actual stage resolution for
 * both performers. The main canvas stays GPU-backed and is never read. */
export class CoatLayer {
  private readonly canvas = document.createElement('canvas');
  private readonly ctx = this.canvas.getContext('2d', { willReadFrequently: true })!;

  begin(target: CanvasRenderingContext2D) {
    const { width, height } = target.canvas;
    if (this.canvas.width !== width || this.canvas.height !== height) {
      this.canvas.width = width;
      this.canvas.height = height;
    }
    this.ctx.resetTransform();
    this.ctx.clearRect(0, 0, width, height);
    this.ctx.setTransform(target.getTransform());
    return this.ctx;
  }

  paint(target: CanvasRenderingContext2D, id: CustomCastId | 'orange-tabby', head: AccessoryHead) {
    const { a: sx, d: sy } = target.getTransform();
    const left = Math.max(0, Math.floor((head.x - 600) * sx));
    const right = Math.min(this.canvas.width, Math.ceil((head.x + 600) * sx));
    if (right <= left) return;
    const frame = this.ctx.getImageData(left, 0, right - left, this.canvas.height);
    if (id === 'orange-tabby' || id === 'paopao') colorTabby(frame, head, left, sx, sy, id === 'paopao');
    else colorCoat(frame, id, head, left, sx, sy);
    this.ctx.putImageData(frame, left, 0);
    target.save();
    target.resetTransform();
    target.drawImage(this.canvas, 0, 0);
    target.restore();
  }

  dispose() {
    this.canvas.width = this.canvas.height = 1;
  }
}
