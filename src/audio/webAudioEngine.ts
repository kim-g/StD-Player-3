import type { AudioDeviceInfo, PanMode, PlayState } from '../types/player';

export class DeckAudioChannel {
  private ctx: AudioContext | null = null;
  private buffer: AudioBuffer | null = null;
  private source: AudioBufferSourceNode | null = null;
  private gainNode: GainNode | null = null;
  private panNode: StereoPannerNode | null = null;
  private analyserL: AnalyserNode | null = null;
  private analyserR: AnalyserNode | null = null;
  private timeDataL = new Float32Array(1024);
  private timeDataR = new Float32Array(1024);

  private playState: PlayState = 'stop';
  private repeat = false;
  private balance: PanMode = 0;
  private volume = 100;
  private startedAtCtxTime = 0;
  private pausedAtSec = 0;
  private durationSec = 0;
  private onEndedCallback: (() => void) | null = null;
  private onStateChangeCallback: ((state: PlayState) => void) | null = null;
  private ignoreNextOnEnded = false;

  public setCallbacks(
    onEnded: () => void,
    onStateChange: (state: PlayState) => void,
  ): void {
    this.onEndedCallback = onEnded;
    this.onStateChangeCallback = onStateChange;
  }

  private ensureContext(): AudioContext {
    if (!this.ctx) {
      const AudioCtx = window.AudioContext || (window as unknown as { webkitAudioContext: typeof AudioContext }).webkitAudioContext;
      this.ctx = new AudioCtx();
    }
    if (this.ctx.state === 'suspended') {
      void this.ctx.resume();
    }
    if (!this.gainNode) {
      this.gainNode = this.ctx.createGain();
      this.gainNode.gain.value = this.volume / 100;
    }
    if (!this.panNode) {
      this.panNode = this.ctx.createStereoPanner();
      this.panNode.pan.value = this.balance;
    }
    if (!this.analyserL || !this.analyserR) {
      const splitter = this.ctx.createChannelSplitter(2);
      this.analyserL = this.ctx.createAnalyser();
      this.analyserR = this.ctx.createAnalyser();
      this.analyserL.fftSize = 1024;
      this.analyserR.fftSize = 1024;

      this.gainNode.connect(this.panNode);
      this.panNode.connect(splitter);
      splitter.connect(this.analyserL, 0);
      splitter.connect(this.analyserR, 1);
      this.panNode.connect(this.ctx.destination);
    }
    return this.ctx;
  }

  public async setOutputDevice(deviceId: string): Promise<void> {
    if (!this.ctx) return;
    const ctxAny = this.ctx as AudioContext & { setSinkId?: (id: string) => Promise<void> };
    if (typeof ctxAny.setSinkId === 'function') {
      try {
        await ctxAny.setSinkId(deviceId === 'default' ? '' : deviceId);
      } catch {
        // Ignore unsupported sink errors
      }
    }
  }

  public async loadBuffer(arrayBuffer: ArrayBuffer, repeat: boolean): Promise<number> {
    this.stopInternal(false);
    this.repeat = repeat;
    const ctx = this.ensureContext();
    const copy = arrayBuffer.slice(0);
    const decoded = await ctx.decodeAudioData(copy);
    this.buffer = decoded;
    this.durationSec = decoded.duration;
    this.pausedAtSec = 0;
    this.playState = 'stop';
    this.onStateChangeCallback?.('stop');
    return Math.round(this.durationSec * 1000);
  }

  public clear(): void {
    this.stopInternal(false);
    this.buffer = null;
    this.durationSec = 0;
    this.pausedAtSec = 0;
    this.playState = 'stop';
    this.onStateChangeCallback?.('stop');
  }

  public setBalance(balance: PanMode): void {
    this.balance = balance;
    if (this.panNode) {
      this.panNode.pan.value = balance;
    }
  }

  public setVolume(volume: number): void {
    this.volume = Math.max(0, Math.min(100, volume));
    if (this.gainNode) {
      this.gainNode.gain.value = this.volume / 100;
    }
  }

  public setRepeat(repeat: boolean): void {
    this.repeat = repeat;
    if (this.source) {
      this.source.loop = repeat;
    }
  }

  public play(): void {
    if (!this.buffer) return;
    if (this.playState === 'play') return;
    const ctx = this.ensureContext();

    this.stopSourceNode();
    const src = ctx.createBufferSource();
    src.buffer = this.buffer;
    src.loop = this.repeat;
    src.connect(this.gainNode!);

    const offset = Math.max(0, Math.min(this.pausedAtSec, this.durationSec));
    this.startedAtCtxTime = ctx.currentTime - offset;

    src.onended = () => {
      if (this.ignoreNextOnEnded) {
        this.ignoreNextOnEnded = false;
        return;
      }
      if (!this.repeat && this.playState === 'play') {
        this.playState = 'stop';
        this.pausedAtSec = 0;
        this.source = null;
        this.onStateChangeCallback?.('stop');
        this.onEndedCallback?.();
      }
    };

    src.start(0, offset);
    this.source = src;
    this.playState = 'play';
    this.onStateChangeCallback?.('play');
  }

  public pauseToggle(): void {
    if (!this.buffer) return;
    if (this.playState === 'play') {
      this.pausedAtSec = this.getPositionSec();
      this.stopSourceNode();
      this.playState = 'pause';
      this.onStateChangeCallback?.('pause');
    } else {
      this.play();
    }
  }

  public stop(): void {
    this.stopInternal(true);
  }

  private stopInternal(notify: boolean): void {
    this.stopSourceNode();
    this.pausedAtSec = 0;
    this.playState = 'stop';
    if (notify) {
      this.onStateChangeCallback?.('stop');
    }
  }

  private stopSourceNode(): void {
    if (this.source) {
      this.ignoreNextOnEnded = true;
      try {
        this.source.stop();
      } catch {
        // Ignore already stopped
      }
      try {
        this.source.disconnect();
      } catch {
        // Ignore
      }
      this.source = null;
    }
  }

  public seekPermille(permille: number): void {
    if (!this.buffer || this.durationSec <= 0) return;
    const clamped = Math.max(0, Math.min(1000, permille));
    const targetSec = (clamped / 1000) * this.durationSec;
    const wasPlaying = this.playState === 'play';
    this.stopSourceNode();
    this.pausedAtSec = targetSec;
    if (wasPlaying) {
      this.playState = 'pause';
      this.play();
    }
  }

  public getPositionSec(): number {
    if (!this.buffer || this.durationSec <= 0) return 0;
    if (this.playState === 'play' && this.ctx) {
      const elapsed = this.ctx.currentTime - this.startedAtCtxTime;
      if (this.repeat) {
        return elapsed % this.durationSec;
      }
      return Math.min(this.durationSec, Math.max(0, elapsed));
    }
    return this.pausedAtSec;
  }

  public getDurationSec(): number {
    return this.durationSec;
  }

  public getState(): PlayState {
    return this.playState;
  }

  public getLevels(): [number, number] {
    if (this.playState !== 'play' || !this.analyserL || !this.analyserR) {
      return [0, 0];
    }

    this.analyserL.getFloatTimeDomainData(this.timeDataL);
    this.analyserR.getFloatTimeDomainData(this.timeDataR);

    let peakL = 0;
    let peakR = 0;
    for (let i = 0; i < this.timeDataL.length; i++) {
      const aL = Math.abs(this.timeDataL[i]);
      const aR = Math.abs(this.timeDataR[i]);
      if (aL > peakL) peakL = aL;
      if (aR > peakR) peakR = aR;
    }

    return [
      Math.min(32768, Math.round(peakL * 32768)),
      Math.min(32768, Math.round(peakR * 32768)),
    ];
  }

  public dispose(): void {
    this.stopInternal(false);
    if (this.ctx) {
      void this.ctx.close();
      this.ctx = null;
    }
  }
}

export async function enumerateAudioDevices(): Promise<{
  standartDevices: AudioDeviceInfo[];
  asioDevices: AudioDeviceInfo[];
}> {
  const standartDevices: AudioDeviceInfo[] = [
    {
      id: 'default',
      name: 'По умолчанию (Системная звуковая карта)',
      isDefault: true,
    },
  ];

  if (navigator.mediaDevices?.enumerateDevices) {
    try {
      const devices = await navigator.mediaDevices.enumerateDevices();
      const outputs = devices.filter((d) => d.kind === 'audiooutput');
      for (const dev of outputs) {
        if (dev.deviceId === 'default' || !dev.deviceId) continue;
        standartDevices.push({
          id: dev.deviceId,
          name: dev.label || `Аудиоустройство (${dev.deviceId.slice(0, 8)})`,
        });
      }
    } catch {
      // Ignore permission errors
    }
  }

  const asioDevices: AudioDeviceInfo[] = [
    {
      id: 'asio-virtual-0',
      name: 'ASIO Universal Virtual Driver (8ch, 44.1/48 kHz)',
      maxOutputs: 8,
      sampleRate: 48000,
    },
    {
      id: 'asio-virtual-1',
      name: 'ASIO4ALL v2 (Многоканальный адаптер)',
      maxOutputs: 8,
      sampleRate: 44100,
    },
  ];

  return { standartDevices, asioDevices };
}

export function formatTimeMMSS(seconds: number | null): string {
  if (seconds === null || !Number.isFinite(seconds) || seconds < 0) return '--:--';
  const mins = Math.floor(seconds / 60);
  const secs = Math.floor(seconds - mins * 60);
  return `${String(mins).padStart(2, '0')}:${String(secs).padStart(2, '0')}`;
}
