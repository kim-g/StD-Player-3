import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { DeckAudioChannel } from './audio/webAudioEngine';
import { DeckPanel } from './components/DeckPanel';
import { EditorView } from './components/EditorView';
import { OpenSpectacleModal } from './components/OpenSpectacleModal';
import { SettingsModal } from './components/SettingsModal';
import {
  deleteSpectacle,
  ensureSeededSpectacles,
  getSpectacle,
  loadPlayerConfig,
  savePlayerConfig,
  saveSpectacle,
} from './storage/spectacleStore';
import type {
  DeckRuntimeState,
  PlayerConfig,
  ResolvedDeskTrack,
  SpectacleRecord,
} from './types/player';

const INITIAL_DECK_STATE: DeckRuntimeState = {
  playState: 'stop',
  positionMs: 0,
  durationMs: 0,
  levels: [0, 0],
  currentTrackIndex: -1,
};

function resolveDeskTracks(
  spectacle: SpectacleRecord | null,
  deskN: 1 | 2 | 3,
): ResolvedDeskTrack[] {
  if (!spectacle) return [];
  const fileMap = new Map(spectacle.files.map((f) => [f.id, f]));
  return spectacle.tracks
    .filter((t) => t.desk === deskN)
    .sort((a, b) => a.order - b.order)
    .map((cue) => {
      const f = fileMap.get(cue.fileId);
      if (!f) return null;
      return {
        cueId: cue.id,
        fileId: f.id,
        number: cue.number,
        title: cue.title || f.title,
        comment: f.comment,
        repeat: f.repeat,
        durationSec: f.durationSec,
        audioData: f.audioData,
      };
    })
    .filter((x): x is ResolvedDeskTrack => x !== null);
}

export function App() {
  const [config, setConfig] = useState<PlayerConfig>(() => loadPlayerConfig());
  const [spectacles, setSpectacles] = useState<SpectacleRecord[]>([]);
  const [activeSpectacle, setActiveSpectacle] = useState<SpectacleRecord | null>(null);
  const [loading, setLoading] = useState(true);
  const [loadingText, setLoadingText] = useState('Загрузка спектакля');
  const [loadingPercent, setLoadingPercent] = useState(0);

  const [deskTracks, setDeskTracks] = useState<
    [ResolvedDeskTrack[], ResolvedDeskTrack[], ResolvedDeskTrack[]]
  >([[], [], []]);
  const [deskStates, setDeskStates] = useState<
    [DeckRuntimeState, DeckRuntimeState, DeckRuntimeState]
  >([
    { ...INITIAL_DECK_STATE },
    { ...INITIAL_DECK_STATE },
    { ...INITIAL_DECK_STATE },
  ]);

  const [clockText, setClockText] = useState(() => {
    const now = new Date();
    return `${String(now.getHours()).padStart(2, '0')}:${String(now.getMinutes()).padStart(2, '0')}`;
  });

  const [showOpenModal, setShowOpenModal] = useState(false);
  const [showSettingsModal, setShowSettingsModal] = useState(false);
  const [editingSpectacle, setEditingSpectacle] = useState<SpectacleRecord | null>(null);
  const [poweredOff, setPoweredOff] = useState(false);

  const channelsRef = useRef<[DeckAudioChannel, DeckAudioChannel, DeckAudioChannel] | null>(
    null,
  );
  const deskTracksRef = useRef(deskTracks);
  deskTracksRef.current = deskTracks;
  const deskStatesRef = useRef(deskStates);
  deskStatesRef.current = deskStates;

  // Apply theme attribute to document root
  useEffect(() => {
    document.documentElement.setAttribute('data-theme', config.theme);
    savePlayerConfig(config);
  }, [config]);

  // Clock timer (500ms matching MainWindow.TimeTimer)
  useEffect(() => {
    const updateClock = () => {
      const now = new Date();
      setClockText(
        `${String(now.getHours()).padStart(2, '0')}:${String(now.getMinutes()).padStart(2, '0')}`,
      );
    };
    const id = window.setInterval(updateClock, 500);
    return () => window.clearInterval(id);
  }, []);

  const selectTrackOnDesk = useCallback(
    async (deskIndex: 0 | 1 | 2, trackIndex: number, autoPlay = false) => {
      const list = deskTracksRef.current[deskIndex];
      const ch = channelsRef.current?.[deskIndex];
      if (!ch || list.length === 0) return;

      const clamped = Math.max(0, Math.min(list.length - 1, trackIndex));
      const track = list[clamped];

      ch.stop();
      setDeskStates((prev) => {
        const next: [DeckRuntimeState, DeckRuntimeState, DeckRuntimeState] = [
          { ...prev[0] },
          { ...prev[1] },
          { ...prev[2] },
        ];
        next[deskIndex] = {
          ...next[deskIndex],
          currentTrackIndex: clamped,
          playState: 'stop',
          positionMs: 0,
          durationMs: Math.round(track.durationSec * 1000),
          levels: [0, 0],
        };
        return next;
      });

      const durMs = await ch.loadBuffer(track.audioData, track.repeat);
      setDeskStates((prev) => {
        const next: [DeckRuntimeState, DeckRuntimeState, DeckRuntimeState] = [
          { ...prev[0] },
          { ...prev[1] },
          { ...prev[2] },
        ];
        next[deskIndex] = {
          ...next[deskIndex],
          durationMs: durMs,
        };
        return next;
      });

      if (autoPlay) {
        ch.play();
      }
    },
    [],
  );

  // Initialize 3 independent DeckAudioChannels once
  useEffect(() => {
    const ch0 = new DeckAudioChannel();
    const ch1 = new DeckAudioChannel();
    const ch2 = new DeckAudioChannel();
    channelsRef.current = [ch0, ch1, ch2];

    const wireChannel = (ch: DeckAudioChannel, idx: 0 | 1 | 2) => {
      ch.setCallbacks(
        () => {
          const list = deskTracksRef.current[idx];
          const curIdx = deskStatesRef.current[idx].currentTrackIndex;
          const track = curIdx >= 0 && curIdx < list.length ? list[curIdx] : null;
          if (track?.repeat) {
            ch.play();
          } else if (curIdx + 1 < list.length) {
            void selectTrackOnDesk(idx, curIdx + 1, false);
          } else {
            setDeskStates((prev) => {
              const next: [DeckRuntimeState, DeckRuntimeState, DeckRuntimeState] = [
                { ...prev[0] },
                { ...prev[1] },
                { ...prev[2] },
              ];
              next[idx] = { ...next[idx], playState: 'stop', positionMs: 0, levels: [0, 0] };
              return next;
            });
          }
        },
        (playState) => {
          setDeskStates((prev) => {
            const next: [DeckRuntimeState, DeckRuntimeState, DeckRuntimeState] = [
              { ...prev[0] },
              { ...prev[1] },
              { ...prev[2] },
            ];
            next[idx] = { ...next[idx], playState };
            return next;
          });
        },
      );
    };

    wireChannel(ch0, 0);
    wireChannel(ch1, 1);
    wireChannel(ch2, 2);

    // 50ms UI & VU level update loop (matching MainWindow.UpdateTime = 50)
    const timer = window.setInterval(() => {
      const chs = channelsRef.current;
      if (!chs) return;
      setDeskStates((prev) => {
        let changed = false;
        const next: [DeckRuntimeState, DeckRuntimeState, DeckRuntimeState] = [
          { ...prev[0] },
          { ...prev[1] },
          { ...prev[2] },
        ];
        for (let i = 0; i < 3; i++) {
          const ch = chs[i];
          const posMs = Math.round(ch.getPositionSec() * 1000);
          const levels = ch.getLevels();
          if (
            next[i].positionMs !== posMs ||
            next[i].levels[0] !== levels[0] ||
            next[i].levels[1] !== levels[1]
          ) {
            next[i].positionMs = posMs;
            next[i].levels = levels;
            changed = true;
          }
        }
        return changed ? next : prev;
      });
    }, 50);

    return () => {
      window.clearInterval(timer);
      ch0.dispose();
      ch1.dispose();
      ch2.dispose();
      channelsRef.current = null;
    };
  }, [selectTrackOnDesk]);

  // Apply audio balance & sink settings whenever config updates
  useEffect(() => {
    const chs = channelsRef.current;
    if (!chs) return;
    for (let i = 0; i < 3; i++) {
      const deskCfg = config.desks[i];
      if (config.soundType === 'Standart') {
        chs[i].setBalance(deskCfg.standart.balance);
        void chs[i].setOutputDevice(deskCfg.standart.deviceId);
      } else {
        chs[i].setBalance(0);
        void chs[i].setOutputDevice(deskCfg.asio.standartDeviceId);
      }
    }
  }, [config.soundType, config.desks]);

  const loadSpectacleAsync = useCallback(
    async (spectacleId: string) => {
      setLoading(true);
      setLoadingText('Загрузка спектакля');
      setLoadingPercent(10);

      // Yield a paint frame so the loading overlay renders immediately without freezing UI
      await new Promise((r) => requestAnimationFrame(() => r(undefined)));

      const sp = await getSpectacle(spectacleId);
      if (!sp) {
        setLoading(false);
        return;
      }

      setLoadingText(`Загрузка: ${sp.name}`);
      setLoadingPercent(35);

      const t1 = resolveDeskTracks(sp, 1);
      const t2 = resolveDeskTracks(sp, 2);
      const t3 = resolveDeskTracks(sp, 3);
      const all: [ResolvedDeskTrack[], ResolvedDeskTrack[], ResolvedDeskTrack[]] = [t1, t2, t3];

      setActiveSpectacle(sp);
      setDeskTracks(all);
      deskTracksRef.current = all;

      const chs = channelsRef.current;
      const nextStates: [DeckRuntimeState, DeckRuntimeState, DeckRuntimeState] = [
        { ...INITIAL_DECK_STATE },
        { ...INITIAL_DECK_STATE },
        { ...INITIAL_DECK_STATE },
      ];

      for (let i = 0; i < 3; i++) {
        chs?.[i].clear();
        if (all[i].length > 0 && chs) {
          const first = all[i][0];
          const durMs = await chs[i].loadBuffer(first.audioData, first.repeat);
          nextStates[i] = {
            playState: 'stop',
            positionMs: 0,
            durationMs: durMs,
            levels: [0, 0],
            currentTrackIndex: 0,
          };
        }
        setLoadingPercent(55 + (i + 1) * 15);
      }

      setDeskStates(nextStates);
      setConfig((prev) => ({ ...prev, activeSpectacleId: sp.id }));
      setLoading(false);
    },
    [],
  );

  // Initial startup load
  useEffect(() => {
    let active = true;
    void (async () => {
      const list = await ensureSeededSpectacles();
      if (!active) return;
      setSpectacles(list);
      const targetId =
        list.find((s) => s.id === config.activeSpectacleId)?.id || list[0]?.id;
      if (targetId) {
        await loadSpectacleAsync(targetId);
      } else {
        setLoading(false);
      }
    })();
    return () => {
      active = false;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  // DeskCount matches MainWindow.cs logic (1, 2, or 3 active columns)
  const deskCount = useMemo<1 | 2 | 3>(() => {
    if (deskTracks[2].length === 0) {
      if (deskTracks[1].length === 0) return 1;
      return 2;
    }
    return 3;
  }, [deskTracks]);

  // Keyboard shortcuts matching MainWindow.xaml.cs
  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      if (loading || showOpenModal || showSettingsModal || editingSpectacle || poweredOff) {
        return;
      }
      const target = e.target as HTMLElement | null;
      if (target && (target.tagName === 'INPUT' || target.tagName === 'TEXTAREA')) {
        return;
      }

      const chs = channelsRef.current;
      if (!chs) return;

      switch (e.code) {
        // Deck 1
        case 'KeyS':
          chs[0].play();
          break;
        case 'KeyD':
          chs[0].pauseToggle();
          break;
        case 'KeyF':
          chs[0].stop();
          break;
        case 'KeyE':
          void selectTrackOnDesk(0, deskStatesRef.current[0].currentTrackIndex - 1);
          break;
        case 'KeyX':
          void selectTrackOnDesk(0, deskStatesRef.current[0].currentTrackIndex + 1);
          break;

        // Deck 2
        case 'KeyK':
          if (deskCount >= 2) chs[1].play();
          break;
        case 'KeyL':
          if (deskCount >= 2) chs[1].pauseToggle();
          break;
        case 'Semicolon':
          if (deskCount >= 2) chs[1].stop();
          break;
        case 'KeyO':
          if (deskCount >= 2) {
            void selectTrackOnDesk(1, deskStatesRef.current[1].currentTrackIndex - 1);
          }
          break;
        case 'Comma':
          if (deskCount >= 2) {
            void selectTrackOnDesk(1, deskStatesRef.current[1].currentTrackIndex + 1);
          }
          break;

        // Deck 3
        case 'Numpad4':
          if (deskCount >= 3) chs[2].play();
          break;
        case 'Numpad5':
          if (deskCount >= 3) chs[2].pauseToggle();
          break;
        case 'Numpad6':
          if (deskCount >= 3) chs[2].stop();
          break;
        case 'Numpad8':
          if (deskCount >= 3) {
            void selectTrackOnDesk(2, deskStatesRef.current[2].currentTrackIndex - 1);
          }
          break;
        case 'Numpad2':
          if (deskCount >= 3) {
            void selectTrackOnDesk(2, deskStatesRef.current[2].currentTrackIndex + 1);
          }
          break;

        // Global
        case 'Tab':
          e.preventDefault();
          setConfig((prev) => ({
            ...prev,
            theme: prev.theme === 'dark' ? 'light' : 'dark',
          }));
          break;
        case 'NumpadAdd':
        case 'Equal':
          if (e.code === 'NumpadAdd' || e.shiftKey) {
            setShowSettingsModal(true);
          }
          break;
      }
    };

    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [loading, showOpenModal, showSettingsModal, editingSpectacle, poweredOff, deskCount, selectTrackOnDesk]);

  const handleCreateNewSpectacle = async () => {
    const newSp: SpectacleRecord = {
      id: `sp-${Date.now()}`,
      name: 'Новый спектакль',
      comment: '',
      version: 1,
      updatedAt: Date.now(),
      files: [],
      tracks: [],
    };
    await saveSpectacle(newSp);
    const updatedList = await ensureSeededSpectacles();
    setSpectacles(updatedList);
    setShowOpenModal(false);
    setEditingSpectacle(newSp);
  };

  const handleDeleteSpectacle = async (id: string) => {
    await deleteSpectacle(id);
    const updatedList = await ensureSeededSpectacles();
    setSpectacles(updatedList);
    if (activeSpectacle?.id === id && updatedList[0]) {
      await loadSpectacleAsync(updatedList[0].id);
    }
  };

  if (editingSpectacle) {
    return (
      <EditorView
        spectacle={editingSpectacle}
        onSaveSpectacle={async (updated) => {
          await saveSpectacle(updated);
          const list = await ensureSeededSpectacles();
          setSpectacles(list);
          setEditingSpectacle(updated);
        }}
        onReturnToPlayer={(id) => {
          setEditingSpectacle(null);
          void loadSpectacleAsync(id);
        }}
      />
    );
  }

  if (poweredOff) {
    return (
      <div
        className="h-screen w-screen flex flex-col items-center justify-center gap-6"
        style={{ backgroundColor: 'var(--bg)', color: 'var(--fg)' }}
      >
        <div
          className="text-3xl font-bold"
          style={{ fontFamily: '"Times New Roman", serif' }}
        >
          StD-Player-3 — Проигрыватель выключен
        </div>
        <button
          type="button"
          onClick={() => setPoweredOff(false)}
          className="std-btn px-6 py-3 text-xl"
        >
          Включить проигрыватель
        </button>
      </div>
    );
  }

  return (
    <div
      className="h-screen w-screen flex flex-col overflow-hidden relative"
      style={{ backgroundColor: 'var(--bg)', color: 'var(--fg)' }}
    >
      {/* Top Row: Spectacle Title Banner */}
      <header className="h-[88px] lg:h-[108px] shrink-0 p-2.5">
        <div
          className="w-full h-full flex items-center justify-center px-4 relative"
          style={{ backgroundColor: 'var(--gray)' }}
        >
          <h1
            className="text-3xl md:text-5xl font-bold text-white truncate m-0"
            style={{ fontFamily: '"Times New Roman", serif' }}
          >
            {activeSpectacle ? activeSpectacle.name : 'Загрузка спектакля'}
          </h1>

          {/* Quick Theme Switcher (Tab also toggles) */}
          <button
            type="button"
            onClick={() =>
              setConfig((prev) => ({
                ...prev,
                theme: prev.theme === 'dark' ? 'light' : 'dark',
              }))
            }
            title="Переключить тему (Tab)"
            className="std-btn absolute right-3 top-1/2 -translate-y-1/2 px-2.5 py-1 text-xs"
          >
            {config.theme === 'dark' ? 'Светлая (Tab)' : 'Тёмная (Tab)'}
          </button>
        </div>
      </header>

      {/* Main Content: 1, 2, or 3 Decks */}
      <main
        className={`flex-1 min-h-0 grid px-1 ${
          deskCount === 1
            ? 'grid-cols-1'
            : deskCount === 2
              ? 'grid-cols-2'
              : 'grid-cols-3'
        }`}
      >
        {([0, 1, 2] as const).slice(0, deskCount).map((idx) => (
          <DeckPanel
            key={idx}
            deskNumber={(idx + 1) as 1 | 2 | 3}
            tracks={deskTracks[idx]}
            currentTrackIndex={deskStates[idx].currentTrackIndex}
            playState={deskStates[idx].playState}
            positionSec={deskStates[idx].positionMs / 1000}
            durationSec={deskStates[idx].durationMs / 1000}
            levels={deskStates[idx].levels}
            soundType={config.soundType}
            balance={config.desks[idx].standart.balance}
            asioChannels={config.desks[idx].asio.channels}
            onPlay={() => channelsRef.current?.[idx].play()}
            onPause={() => channelsRef.current?.[idx].pauseToggle()}
            onStop={() => channelsRef.current?.[idx].stop()}
            onSelectTrack={(trackIdx) => void selectTrackOnDesk(idx, trackIdx)}
            onSeekPermille={(permille) => channelsRef.current?.[idx].seekPermille(permille)}
          />
        ))}
      </main>

      {/* Bottom Panel */}
      <footer className="h-[64px] shrink-0 px-4 flex items-center justify-between gap-3">
        <div className="flex items-center gap-3">
          <button
            type="button"
            onClick={() => setShowOpenModal(true)}
            className="std-btn h-11 px-4 text-lg flex items-center gap-2"
          >
            <img src="/images/Open.png" alt="Open" className="w-7 h-7 object-contain" />
            <span>Выбрать спектакль</span>
          </button>

          <button
            type="button"
            onClick={() => setShowSettingsModal(true)}
            className="std-btn h-11 px-5 text-lg"
          >
            Настройки
          </button>

          {activeSpectacle && (
            <button
              type="button"
              onClick={() => {
                channelsRef.current?.forEach((c) => c.stop());
                setEditingSpectacle(activeSpectacle);
              }}
              className="std-btn h-11 px-4 text-lg hidden sm:inline-flex items-center"
            >
              Редактор
            </button>
          )}
        </div>

        {/* Digital Clock */}
        <div
          className="text-3xl md:text-4xl font-normal tracking-wide"
          style={{ fontFamily: 'Tahoma, sans-serif', color: 'var(--fg)' }}
        >
          {clockText}
        </div>

        <button
          type="button"
          onClick={() => {
            channelsRef.current?.forEach((c) => c.stop());
            setPoweredOff(true);
          }}
          className="std-btn h-11 px-4 text-lg"
        >
          Выключить проигрыватель
        </button>
      </footer>

      {/* Async Non-Blocking Loading Overlay */}
      {loading && (
        <div
          className="fixed inset-0 z-40 flex flex-col items-center justify-center gap-4"
          style={{ backgroundColor: 'var(--loading-bg)' }}
        >
          <div className="text-3xl md:text-5xl font-bold" style={{ color: 'var(--fg)' }}>
            {loadingText}
          </div>
          <div
            className="w-80 max-w-[80vw] h-4 border overflow-hidden"
            style={{
              borderColor: 'var(--border-solid)',
              backgroundColor: 'var(--deep-bg)',
            }}
          >
            <div
              className="h-full transition-all duration-150"
              style={{
                width: `${loadingPercent}%`,
                backgroundColor: 'var(--green-light)',
              }}
            />
          </div>
        </div>
      )}

      {/* Open Spectacle Modal */}
      {showOpenModal && (
        <OpenSpectacleModal
          spectacles={spectacles}
          activeId={activeSpectacle?.id || ''}
          onSelect={(id) => {
            setShowOpenModal(false);
            void loadSpectacleAsync(id);
          }}
          onEdit={(id) => {
            const sp = spectacles.find((s) => s.id === id);
            if (sp) {
              channelsRef.current?.forEach((c) => c.stop());
              setShowOpenModal(false);
              setEditingSpectacle(sp);
            }
          }}
          onCreateNew={() => void handleCreateNewSpectacle()}
          onDelete={(id) => void handleDeleteSpectacle(id)}
          onClose={() => setShowOpenModal(false)}
        />
      )}

      {/* Settings Modal */}
      {showSettingsModal && (
        <SettingsModal
          config={config}
          onSave={(next) => {
            setConfig(next);
            setShowSettingsModal(false);
          }}
          onClose={() => setShowSettingsModal(false)}
        />
      )}
    </div>
  );
}

export default App;
