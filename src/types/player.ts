export type ThemeMode = 'light' | 'dark';
export type SoundType = 'Standart' | 'ASIO';
export type PlayState = 'stop' | 'play' | 'pause';
export type PanMode = -1 | 0 | 1;
export type CloseAction = 'close' | 'shutdown';

export interface DeskStandartConfig {
  deviceId: string;
  deviceName: string;
  balance: PanMode;
}

export interface DeskAsioConfig {
  asioDeviceId: string;
  asioDeviceName: string;
  standartDeviceId: string;
  standartDeviceName: string;
  channels: boolean[]; // 8 channels (0..7)
}

export interface DeskConfig {
  standart: DeskStandartConfig;
  asio: DeskAsioConfig;
}

export interface PlayerConfig {
  theme: ThemeMode;
  activeSpectacleId: string;
  soundType: SoundType;
  closeAction: CloseAction;
  desks: [DeskConfig, DeskConfig, DeskConfig];
}

export interface AudioDeviceInfo {
  id: string;
  name: string;
  isDefault?: boolean;
  maxOutputs?: number;
  sampleRate?: number;
}

export interface MusicFileRecord {
  id: string;
  title: string;
  comment: string;
  repeat: boolean;
  durationSec: number;
  fileName: string;
  mimeType: string;
  audioData: ArrayBuffer;
}

export interface TrackCueRecord {
  id: string;
  desk: 1 | 2 | 3;
  number: string;
  title: string;
  fileId: string;
  order: number;
}

export interface SpectacleRecord {
  id: string;
  name: string;
  comment: string;
  version: number;
  updatedAt: number;
  files: MusicFileRecord[];
  tracks: TrackCueRecord[];
}

export interface ResolvedDeskTrack {
  cueId: string;
  fileId: string;
  number: string;
  title: string;
  comment: string;
  repeat: boolean;
  durationSec: number;
  audioData: ArrayBuffer;
}

export interface DeckRuntimeState {
  playState: PlayState;
  positionMs: number;
  durationMs: number;
  levels: [number, number]; // L, R in 0..32768 scale (matching BASS)
  currentTrackIndex: number;
}
