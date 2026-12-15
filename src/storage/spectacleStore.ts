import { synthesizeDemoCue } from '../audio/demoAudio';
import type {
  DeskConfig,
  MusicFileRecord,
  PlayerConfig,
  SpectacleRecord,
  TrackCueRecord,
} from '../types/player';

const CONFIG_STORAGE_KEY = 'std_player_3_config_v1';
const DB_NAME = 'std_player_3_db';
const DB_VERSION = 1;
const STORE_SPECTACLES = 'spectacles';

function defaultDeskConfig(deskIndex: number): DeskConfig {
  const channels = [false, false, false, false, false, false, false, false];
  channels[deskIndex] = true;
  return {
    standart: {
      deviceId: 'default',
      deviceName: 'По умолчанию (Системная звуковая карта)',
      balance: 0,
    },
    asio: {
      asioDeviceId: 'asio-virtual-0',
      asioDeviceName: 'ASIO Universal Virtual Driver (8ch)',
      standartDeviceId: 'default',
      standartDeviceName: 'По умолчанию (Системная звуковая карта)',
      channels,
    },
  };
}

export function getDefaultConfig(): PlayerConfig {
  return {
    theme: 'dark',
    activeSpectacleId: 'demo-hamlet',
    soundType: 'Standart',
    closeAction: 'close',
    desks: [defaultDeskConfig(0), defaultDeskConfig(1), defaultDeskConfig(2)],
  };
}

export function loadPlayerConfig(): PlayerConfig {
  try {
    const raw = localStorage.getItem(CONFIG_STORAGE_KEY);
    if (!raw) return getDefaultConfig();
    const parsed = JSON.parse(raw) as Partial<PlayerConfig>;
    const def = getDefaultConfig();
    return {
      theme: parsed.theme === 'light' || parsed.theme === 'dark' ? parsed.theme : def.theme,
      activeSpectacleId: parsed.activeSpectacleId || def.activeSpectacleId,
      soundType: parsed.soundType === 'ASIO' ? 'ASIO' : 'Standart',
      closeAction: parsed.closeAction === 'shutdown' ? 'shutdown' : 'close',
      desks: [
        parsed.desks?.[0] ?? def.desks[0],
        parsed.desks?.[1] ?? def.desks[1],
        parsed.desks?.[2] ?? def.desks[2],
      ],
    };
  } catch {
    return getDefaultConfig();
  }
}

export function savePlayerConfig(config: PlayerConfig): void {
  try {
    localStorage.setItem(CONFIG_STORAGE_KEY, JSON.stringify(config));
  } catch {
    // Ignore quota errors
  }
}

function openDB(): Promise<IDBDatabase> {
  return new Promise((resolve, reject) => {
    const req = indexedDB.open(DB_NAME, DB_VERSION);
    req.onupgradeneeded = () => {
      const db = req.result;
      if (!db.objectStoreNames.contains(STORE_SPECTACLES)) {
        db.createObjectStore(STORE_SPECTACLES, { keyPath: 'id' });
      }
    };
    req.onsuccess = () => resolve(req.result);
    req.onerror = () => reject(req.error);
  });
}

function buildDemoSpectacles(): SpectacleRecord[] {
  const mkFile = (
    id: string,
    title: string,
    comment: string,
    repeat: boolean,
    kind: Parameters<typeof synthesizeDemoCue>[0],
  ): MusicFileRecord => {
    const { buffer, durationSec } = synthesizeDemoCue(kind);
    return {
      id,
      title,
      comment,
      repeat,
      durationSec,
      fileName: `${id}.wav`,
      mimeType: 'audio/wav',
      audioData: buffer,
    };
  };

  const hamletFiles: MusicFileRecord[] = [
    mkFile('h-overture', 'Увертюра (Выход на сцену)', 'Перед открытием занавеса', false, 'overture'),
    mkFile('h-piano', 'Тема Офелии (Фортепиано)', 'Акт 1, сцена 3', false, 'piano_theme'),
    mkFile('h-finale', 'Финал акта (Струнные)', 'Закрытие занавеса', false, 'finale_strings'),
    mkFile('h-rain', 'Дождь на террасе', 'Фоновая петля (зациклено)', true, 'rain_loop'),
    mkFile('h-wind', 'Ночной ветер Эльсинора', 'Башня замка, петля', true, 'wind_loop'),
    mkFile('h-crowd', 'Гул двора в зале', 'Реплики придворных', true, 'crowd_ambience'),
    mkFile('h-bell', 'Театральный звонок', 'Третий звонок перед началом', false, 'theatre_bell'),
    mkFile('h-knock', 'Стук в тяжелую дверь', 'Появление стражи', false, 'door_knock'),
    mkFile('h-thunder', 'Раскат грома', 'Появление Призрака', false, 'thunder_clap'),
    mkFile('h-clock', 'Бой замковых часов', 'Полночь, 4 удара', false, 'clock_chime'),
  ];

  const hamletTracks: TrackCueRecord[] = [
    { id: 'ht-1', desk: 1, number: '1', title: 'Увертюра — Открытие', fileId: 'h-overture', order: 1 },
    { id: 'ht-2', desk: 1, number: '2', title: 'Тема Офелии', fileId: 'h-piano', order: 2 },
    { id: 'ht-3', desk: 1, number: '3', title: 'Финал первого акта', fileId: 'h-finale', order: 3 },
    { id: 'ht-4', desk: 1, number: '4', title: 'Поклон (Финал)', fileId: 'h-overture', order: 4 },

    { id: 'ht-5', desk: 2, number: '1', title: 'Ветер на башне (цикл)', fileId: 'h-wind', order: 1 },
    { id: 'ht-6', desk: 2, number: '2', title: 'Шум толпы во дворце', fileId: 'h-crowd', order: 2 },
    { id: 'ht-7', desk: 2, number: '3', title: 'Дождь за окном (цикл)', fileId: 'h-rain', order: 3 },

    { id: 'ht-8', desk: 3, number: '1', title: 'Третий звонок', fileId: 'h-bell', order: 1 },
    { id: 'ht-9', desk: 3, number: '2', title: 'Бой часов (Полночь)', fileId: 'h-clock', order: 2 },
    { id: 'ht-10', desk: 3, number: '3', title: 'Гром и молния', fileId: 'h-thunder', order: 3 },
    { id: 'ht-11', desk: 3, number: '4', title: 'Стук в дверь', fileId: 'h-knock', order: 4 },
  ];

  const cherryFiles: MusicFileRecord[] = [
    mkFile('c-piano', 'Вальс в усадьбе', 'Акт 1, приезд Раневской', false, 'piano_theme'),
    mkFile('c-wind', 'Сад на рассвете', 'Утренний фон', true, 'wind_loop'),
    mkFile('c-clock', 'Старинные часы', 'Гостиная', false, 'clock_chime'),
    mkFile('c-knock', 'Стук топора / Дверь', 'Финальная сцена', false, 'door_knock'),
  ];

  const cherryTracks: TrackCueRecord[] = [
    { id: 'ct-1', desk: 1, number: '1', title: 'Приезд из Парижа', fileId: 'c-piano', order: 1 },
    { id: 'ct-2', desk: 1, number: '2', title: 'Бой часов в детской', fileId: 'c-clock', order: 2 },
    { id: 'ct-3', desk: 2, number: '1', title: 'Вишнёвый сад (цикл)', fileId: 'c-wind', order: 1 },
    { id: 'ct-4', desk: 2, number: '2', title: 'Удар — прощание', fileId: 'c-knock', order: 2 },
  ];

  return [
    {
      id: 'demo-hamlet',
      name: 'Гамлет (Театр «Старый Дом»)',
      comment: 'Основной спектакль — 3 независимые деки',
      version: 1,
      updatedAt: Date.now(),
      files: hamletFiles,
      tracks: hamletTracks,
    },
    {
      id: 'demo-cherry',
      name: 'Вишнёвый сад (Репетиция)',
      comment: 'Репетиционная база — 2 деки',
      version: 1,
      updatedAt: Date.now() - 1000,
      files: cherryFiles,
      tracks: cherryTracks,
    },
  ];
}

export async function ensureSeededSpectacles(): Promise<SpectacleRecord[]> {
  const existing = await listSpectacles();
  if (existing.length > 0) return existing;

  const seeded = buildDemoSpectacles();
  for (const sp of seeded) {
    await saveSpectacle(sp);
  }
  return seeded;
}

export async function listSpectacles(): Promise<SpectacleRecord[]> {
  const db = await openDB();
  return new Promise((resolve, reject) => {
    const tx = db.transaction(STORE_SPECTACLES, 'readonly');
    const store = tx.objectStore(STORE_SPECTACLES);
    const req = store.getAll();
    req.onsuccess = () => resolve((req.result as SpectacleRecord[]) || []);
    req.onerror = () => reject(req.error);
  });
}

export async function getSpectacle(id: string): Promise<SpectacleRecord | null> {
  const db = await openDB();
  return new Promise((resolve, reject) => {
    const tx = db.transaction(STORE_SPECTACLES, 'readonly');
    const store = tx.objectStore(STORE_SPECTACLES);
    const req = store.get(id);
    req.onsuccess = () => resolve((req.result as SpectacleRecord) ?? null);
    req.onerror = () => reject(req.error);
  });
}

export async function saveSpectacle(spectacle: SpectacleRecord): Promise<void> {
  const db = await openDB();
  return new Promise((resolve, reject) => {
    const tx = db.transaction(STORE_SPECTACLES, 'readwrite');
    const store = tx.objectStore(STORE_SPECTACLES);
    store.put(spectacle);
    tx.oncomplete = () => resolve();
    tx.onerror = () => reject(tx.error);
  });
}

export async function deleteSpectacle(id: string): Promise<void> {
  const db = await openDB();
  return new Promise((resolve, reject) => {
    const tx = db.transaction(STORE_SPECTACLES, 'readwrite');
    const store = tx.objectStore(STORE_SPECTACLES);
    store.delete(id);
    tx.oncomplete = () => resolve();
    tx.onerror = () => reject(tx.error);
  });
}
