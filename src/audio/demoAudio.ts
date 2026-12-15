// Procedural stereo WAV synthesizer for built-in theatrical demonstration spectacles.
// Produces valid 44.1kHz 16-bit PCM WAV buffers with distinct musical/SFX characters.

function encodeWav(left: Float32Array, right: Float32Array, sampleRate = 44100): ArrayBuffer {
  const numSamples = left.length;
  const buffer = new ArrayBuffer(44 + numSamples * 4);
  const view = new DataView(buffer);

  const writeString = (offset: number, str: string) => {
    for (let i = 0; i < str.length; i++) {
      view.setUint8(offset + i, str.charCodeAt(i));
    }
  };

  writeString(0, 'RIFF');
  view.setUint32(4, 36 + numSamples * 4, true);
  writeString(8, 'WAVE');
  writeString(12, 'fmt ');
  view.setUint32(16, 16, true); // PCM chunk size
  view.setUint16(20, 1, true); // PCM format
  view.setUint16(22, 2, true); // stereo
  view.setUint32(24, sampleRate, true);
  view.setUint32(28, sampleRate * 4, true);
  view.setUint16(32, 4, true);
  view.setUint16(34, 16, true);
  writeString(36, 'data');
  view.setUint32(40, numSamples * 4, true);

  let offset = 44;
  for (let i = 0; i < numSamples; i++) {
    const l = Math.max(-1, Math.min(1, left[i]));
    const r = Math.max(-1, Math.min(1, right[i]));
    view.setInt16(offset, l < 0 ? l * 0x8000 : l * 0x7fff, true);
    view.setInt16(offset + 2, r < 0 ? r * 0x8000 : r * 0x7fff, true);
    offset += 4;
  }

  return buffer;
}

export type DemoCueKind =
  | 'overture'
  | 'piano_theme'
  | 'finale_strings'
  | 'rain_loop'
  | 'wind_loop'
  | 'crowd_ambience'
  | 'theatre_bell'
  | 'door_knock'
  | 'thunder_clap'
  | 'clock_chime';

export function synthesizeDemoCue(kind: DemoCueKind): { buffer: ArrayBuffer; durationSec: number } {
  const sr = 44100;
  let durationSec = 10;

  switch (kind) {
    case 'overture':
      durationSec = 16;
      break;
    case 'piano_theme':
      durationSec = 14;
      break;
    case 'finale_strings':
      durationSec = 18;
      break;
    case 'rain_loop':
      durationSec = 10;
      break;
    case 'wind_loop':
      durationSec = 12;
      break;
    case 'crowd_ambience':
      durationSec = 11;
      break;
    case 'theatre_bell':
      durationSec = 6;
      break;
    case 'door_knock':
      durationSec = 4;
      break;
    case 'thunder_clap':
      durationSec = 7;
      break;
    case 'clock_chime':
      durationSec = 8;
      break;
  }

  const total = sr * durationSec;
  const left = new Float32Array(total);
  const right = new Float32Array(total);

  let noiseState = 1234567;
  const nextRand = () => {
    noiseState = (noiseState * 1664525 + 1013904223) >>> 0;
    return (noiseState / 0xffffffff) * 2 - 1;
  };

  let lpL = 0;
  let lpR = 0;

  for (let i = 0; i < total; i++) {
    const t = i / sr;
    let l = 0;
    let r = 0;

    if (kind === 'overture') {
      const chordIndex = Math.floor(t / 4) % 4;
      const roots = [220, 174.61, 196, 164.81];
      const f = roots[chordIndex];
      const env = Math.min(1, (t % 4) * 1.4) * Math.min(1, (durationSec - t) * 0.6);
      const vib = 1 + 0.003 * Math.sin(2 * Math.PI * 5 * t);
      l =
        (Math.sin(2 * Math.PI * f * vib * t) * 0.35 +
          Math.sin(2 * Math.PI * (f * 1.5) * t) * 0.22 +
          Math.sin(2 * Math.PI * (f * 1.2) * t) * 0.18) *
        env;
      r =
        (Math.sin(2 * Math.PI * (f * 1.002) * vib * t) * 0.35 +
          Math.sin(2 * Math.PI * (f * 1.503) * t) * 0.22 +
          Math.sin(2 * Math.PI * (f * 1.198) * t) * 0.18) *
        env;
    } else if (kind === 'piano_theme') {
      const notes = [261.63, 329.63, 392.0, 493.88, 392.0, 329.63, 293.66, 246.94];
      const step = Math.floor(t / 1.75);
      const nt = t - step * 1.75;
      const freq = notes[step % notes.length];
      const env = Math.exp(-nt * 2.2) * Math.min(1, nt * 120);
      l = (Math.sin(2 * Math.PI * freq * t) * 0.45 + Math.sin(2 * Math.PI * freq * 2 * t) * 0.12) * env;
      r =
        (Math.sin(2 * Math.PI * freq * t + 0.15) * 0.42 + Math.sin(2 * Math.PI * freq * 0.5 * t) * 0.15) *
        env;
    } else if (kind === 'finale_strings') {
      const swell = 0.4 + 0.4 * Math.sin((Math.PI * t) / durationSec);
      const fade = Math.min(1, t * 0.7) * Math.min(1, (durationSec - t) * 0.5);
      l =
        (Math.sin(2 * Math.PI * 196 * t) * 0.3 +
          Math.sin(2 * Math.PI * 293.66 * t) * 0.25 +
          Math.sin(2 * Math.PI * 392 * t) * 0.2) *
        swell *
        fade;
      r =
        (Math.sin(2 * Math.PI * 196.4 * t) * 0.3 +
          Math.sin(2 * Math.PI * 294.1 * t) * 0.25 +
          Math.sin(2 * Math.PI * 493.88 * t) * 0.2) *
        swell *
        fade;
    } else if (kind === 'rain_loop') {
      const nL = nextRand();
      const nR = nextRand();
      lpL = lpL * 0.86 + nL * 0.14;
      lpR = lpR * 0.86 + nR * 0.14;
      const mod = 0.75 + 0.25 * Math.sin(2 * Math.PI * 0.3 * t);
      const loopFade = Math.min(1, t * 4) * Math.min(1, (durationSec - t) * 4);
      l = lpL * 1.1 * mod * loopFade;
      r = lpR * 1.1 * mod * loopFade;
    } else if (kind === 'wind_loop') {
      const nL = nextRand();
      const nR = nextRand();
      lpL = lpL * 0.96 + nL * 0.04;
      lpR = lpR * 0.96 + nR * 0.04;
      const sweep = 0.4 + 0.6 * (0.5 + 0.5 * Math.sin(2 * Math.PI * 0.16 * t));
      const howl = Math.sin(2 * Math.PI * (140 + 45 * Math.sin(2 * Math.PI * 0.16 * t)) * t) * 0.12;
      const loopFade = Math.min(1, t * 3) * Math.min(1, (durationSec - t) * 3);
      l = (lpL * 1.6 * sweep + howl) * loopFade;
      r = (lpR * 1.6 * sweep - howl * 0.7) * loopFade;
    } else if (kind === 'crowd_ambience') {
      const nL = nextRand();
      const nR = nextRand();
      lpL = lpL * 0.92 + nL * 0.08;
      lpR = lpR * 0.92 + nR * 0.08;
      const murmur = Math.sin(2 * Math.PI * 115 * t) * 0.06 * Math.sin(2 * Math.PI * 0.7 * t);
      const loopFade = Math.min(1, t * 3) * Math.min(1, (durationSec - t) * 3);
      l = (lpL * 1.2 + murmur) * loopFade;
      r = (lpR * 1.2 - murmur) * loopFade;
    } else if (kind === 'theatre_bell') {
      const pulse = (t % 1.4) < 0.9 ? 1 : 0;
      const localT = t % 1.4;
      const ring = pulse * Math.exp(-localT * 1.8);
      const sig =
        (Math.sin(2 * Math.PI * 880 * t) * 0.4 +
          Math.sin(2 * Math.PI * 1760 * t) * 0.25 +
          Math.sin(2 * Math.PI * 2637 * t) * 0.15) *
        ring *
        Math.min(1, (durationSec - t) * 2);
      l = sig;
      r = sig * 0.95;
    } else if (kind === 'door_knock') {
      let sig = 0;
      for (const hit of [0.3, 0.75, 1.25]) {
        if (t >= hit && t < hit + 0.22) {
          const dt = t - hit;
          const thud = Math.sin(2 * Math.PI * 115 * dt * Math.exp(-dt * 4)) * Math.exp(-dt * 26);
          const wood = nextRand() * Math.exp(-dt * 45) * 0.4;
          sig += (thud * 0.75 + wood);
        }
      }
      l = sig;
      r = sig * 0.85;
    } else if (kind === 'thunder_clap') {
      const nL = nextRand();
      const nR = nextRand();
      lpL = lpL * 0.97 + nL * 0.03;
      lpR = lpR * 0.97 + nR * 0.03;
      const crack = t < 0.35 ? Math.exp(-t * 14) * nextRand() * 0.7 : 0;
      const rumble = Math.exp(-Math.max(0, t - 0.15) * 0.55) * (0.7 + 0.3 * Math.sin(2 * Math.PI * 3.5 * t));
      l = (lpL * 2.8 * rumble + crack) * Math.min(1, (durationSec - t) * 2);
      r = (lpR * 2.8 * rumble + crack * 0.9) * Math.min(1, (durationSec - t) * 2);
    } else if (kind === 'clock_chime') {
      const beat = Math.floor(t / 2);
      const dt = t - beat * 2;
      const freq = beat % 2 === 0 ? 523.25 : 392.0;
      const env = Math.exp(-dt * 1.4) * Math.min(1, dt * 80);
      const sig =
        (Math.sin(2 * Math.PI * freq * t) * 0.45 +
          Math.sin(2 * Math.PI * freq * 2.0 * t) * 0.2 +
          Math.sin(2 * Math.PI * freq * 3.01 * t) * 0.1) *
        env;
      l = sig;
      r = sig;
    }

    left[i] = Math.max(-0.95, Math.min(0.95, l));
    right[i] = Math.max(-0.95, Math.min(0.95, r));
  }

  return {
    buffer: encodeWav(left, right, sr),
    durationSec,
  };
}
