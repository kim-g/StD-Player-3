import React, { useMemo, useRef, useState } from 'react';
import type { PanMode, PlayState, ResolvedDeskTrack, SoundType } from '../types/player';
import { formatTimeMMSS } from '../audio/webAudioEngine';

interface DeckPanelProps {
  deskNumber: 1 | 2 | 3;
  tracks: ResolvedDeskTrack[];
  currentTrackIndex: number;
  playState: PlayState;
  positionSec: number;
  durationSec: number;
  levels: [number, number];
  soundType: SoundType;
  balance: PanMode;
  asioChannels: boolean[];
  onPlay: () => void;
  onPause: () => void;
  onStop: () => void;
  onSelectTrack: (index: number) => void;
  onSeekPermille: (permille: number) => void;
}

const LIST_RADIUS = 9; // 9 above + current + 9 below = 19 rows (matching Desk.cs)

function levelToFillFraction(level: number): number {
  if (level <= 0) return 0;
  const db = Math.max(-23, 10 * Math.log10(level / 32768));
  return Math.max(0, Math.min(1, 1 + db / 23));
}

export const DeckPanel: React.FC<DeckPanelProps> = ({
  deskNumber,
  tracks,
  currentTrackIndex,
  playState,
  positionSec,
  durationSec,
  levels,
  soundType,
  balance,
  asioChannels,
  onPlay,
  onPause,
  onStop,
  onSelectTrack,
  onSeekPermille,
}) => {
  const progressRef = useRef<HTMLDivElement | null>(null);
  const [hoverDragPermille, setHoverDragPermille] = useState<number | null>(null);
  const [isDraggingProgress, setIsDraggingProgress] = useState(false);
  const [pressedRowOffset, setPressedRowOffset] = useState<number | null>(null);

  const currentTrack =
    currentTrackIndex >= 0 && currentTrackIndex < tracks.length ? tracks[currentTrackIndex] : null;

  const statusBg =
    playState === 'play'
      ? 'var(--green)'
      : playState === 'pause'
        ? 'var(--yellow)'
        : 'var(--red)';

  const progressFraction = durationSec > 0 ? Math.max(0, Math.min(1, positionSec / durationSec)) : 0;
  const currentPermille = Math.round(progressFraction * 1000);

  const levelFillL = levelToFillFraction(levels[0]);
  const levelFillR = levelToFillFraction(levels[1]);
  const asioCombinedFill = Math.max(levelFillL, levelFillR);

  const activeAsioChannels = useMemo(() => {
    const nums = asioChannels
      .map((enabled, idx) => (enabled ? idx + 1 : null))
      .filter((v): v is number => v !== null);
    return nums.length > 0 ? `ASIO ch ${nums.join(',')}` : 'ASIO';
  }, [asioChannels]);

  const computePermilleFromEvent = (clientX: number): number => {
    const el = progressRef.current;
    if (!el) return 0;
    const rect = el.getBoundingClientRect();
    if (rect.width <= 0) return 0;
    const rel = Math.max(0, Math.min(1, (clientX - rect.left) / rect.width));
    return Math.round(rel * 1000);
  };

  const handleProgressMouseDown = (e: React.MouseEvent<HTMLDivElement>) => {
    if (!currentTrack) return;
    setIsDraggingProgress(true);
    setHoverDragPermille(computePermilleFromEvent(e.clientX));
  };

  const handleProgressMouseMove = (e: React.MouseEvent<HTMLDivElement>) => {
    if (!isDraggingProgress || !currentTrack) return;
    setHoverDragPermille(computePermilleFromEvent(e.clientX));
  };

  const handleProgressMouseUp = (e: React.MouseEvent<HTMLDivElement>) => {
    if (!isDraggingProgress || !currentTrack) return;
    const p = computePermilleFromEvent(e.clientX);
    setIsDraggingProgress(false);
    setHoverDragPermille(null);
    onSeekPermille(p);
  };

  const handleProgressMouseLeave = () => {
    if (isDraggingProgress) {
      setIsDraggingProgress(false);
      setHoverDragPermille(null);
    }
  };

  const middlePreview = useMemo(() => {
    if (!isDraggingProgress || hoverDragPermille === null || !currentTrack) return null;
    const leftP = Math.min(currentPermille, hoverDragPermille) / 10;
    const widthP = Math.abs(hoverDragPermille - currentPermille) / 10;
    const previewSec = (hoverDragPermille / 1000) * durationSec;
    return {
      leftPercent: leftP,
      widthPercent: widthP,
      label: formatTimeMMSS(previewSec),
      cursorPercent: hoverDragPermille / 10,
      isAhead: hoverDragPermille >= currentPermille,
    };
  }, [isDraggingProgress, hoverDragPermille, currentTrack, currentPermille, durationSec]);

  const rows = useMemo(() => {
    const out: Array<{ offset: number; track: ResolvedDeskTrack | null; absIndex: number }> = [];
    for (let i = -LIST_RADIUS; i <= LIST_RADIUS; i++) {
      const idx = currentTrackIndex + i;
      const track = idx >= 0 && idx < tracks.length ? tracks[idx] : null;
      out.push({ offset: i, track, absIndex: idx });
    }
    return out;
  }, [tracks, currentTrackIndex]);

  const shortcutHint =
    deskNumber === 1
      ? 'S / D / F • E / X'
      : deskNumber === 2
        ? 'K / L / ; • O / ,'
        : 'Num 4 / 5 / 6 • 8 / 2';

  return (
    <div className="flex flex-col h-full min-w-0 select-none px-2 py-1">
      {/* InfoGrid: LabelGrid + FreqGrid */}
      <div className="flex gap-2 shrink-0">
        {/* LabelGrid */}
        <div className="flex-1 min-w-0 flex flex-col gap-2">
          {/* Status bar (дека N + Repeat icon) */}
          <div
            className="h-9 border flex items-center justify-between px-2.5"
            style={{
              backgroundColor: statusBg,
              borderColor: 'var(--border-solid)',
            }}
          >
            <div className="flex items-center gap-2 min-w-0">
              <span
                className="text-sm truncate"
                style={{
                  color: 'var(--deep-bg)',
                  fontFamily: '"Times New Roman", serif',
                }}
              >
                дека {deskNumber}
              </span>
              <span
                className="text-[10px] opacity-75 truncate"
                style={{ color: 'var(--deep-bg)' }}
              >
                {soundType === 'ASIO'
                  ? activeAsioChannels
                  : balance === -1
                    ? 'L'
                    : balance === 1
                      ? 'R'
                      : 'L+R'}
              </span>
            </div>
            <div className="flex items-center gap-2 shrink-0">
              <span
                className="text-[10px] opacity-70 hidden xl:inline"
                style={{ color: 'var(--deep-bg)' }}
              >
                {shortcutHint}
              </span>
              {currentTrack?.repeat && (
                <img
                  src="/images/Repeat.png"
                  alt="Зациклено"
                  title="Зацикленное воспроизведение"
                  className="w-6 h-6 object-contain"
                />
              )}
            </div>
          </div>

          {/* Track Name Box */}
          <div
            className="h-9 border flex items-center px-2 overflow-hidden"
            style={{
              backgroundColor: 'var(--title-rect)',
              borderColor: 'var(--border-solid)',
            }}
          >
            <span
              className="text-base truncate w-full"
              style={{
                fontFamily: '"Courier New", monospace',
                color: 'var(--font-color)',
              }}
              title={currentTrack ? `${currentTrack.number} — ${currentTrack.title}` : ''}
            >
              {currentTrack ? `${currentTrack.number} — ${currentTrack.title}` : ''}
            </span>
          </div>

          {/* Time Boxes: Прошло / Всего */}
          <div className="grid grid-cols-2 gap-2.5 h-24">
            <div
              className="border flex flex-col items-center justify-center relative"
              style={{
                backgroundColor: 'var(--green)',
                borderColor: 'var(--border-solid)',
              }}
            >
              <span
                className="text-xs absolute top-1"
                style={{
                  fontFamily: 'Cambria, Georgia, serif',
                  color: 'var(--deep-bg)',
                }}
              >
                Прошло
              </span>
              <span
                className="text-3xl lg:text-4xl xl:text-5xl font-bold pt-3 tracking-tight"
                style={{
                  fontFamily: '"Courier New", monospace',
                  color: 'var(--deep-bg)',
                }}
              >
                {currentTrack ? formatTimeMMSS(positionSec) : '--:--'}
              </span>
            </div>

            <div
              className="border flex flex-col items-center justify-center relative"
              style={{
                backgroundColor: 'var(--red)',
                borderColor: 'var(--border-solid)',
              }}
            >
              <span
                className="text-xs absolute top-1"
                style={{
                  fontFamily: 'Cambria, Georgia, serif',
                  color: 'var(--deep-bg)',
                }}
              >
                Всего
              </span>
              <span
                className="text-3xl lg:text-4xl xl:text-5xl font-bold pt-3 tracking-tight"
                style={{
                  fontFamily: '"Courier New", monospace',
                  color: 'var(--deep-bg)',
                }}
              >
                {currentTrack ? formatTimeMMSS(durationSec) : '--:--'}
              </span>
            </div>
          </div>
        </div>

        {/* FreqGrid: VU Level Meters */}
        <div className="w-8 shrink-0 flex gap-0.5 py-0.5">
          {soundType === 'ASIO' ? (
            <div
              className="flex-1 border relative overflow-hidden vu-bg"
              style={{ borderColor: 'var(--border-solid)' }}
            >
              <div
                className="absolute bottom-0 left-0 right-0 vu-active transition-[height] duration-75"
                style={{ height: `${asioCombinedFill * 100}%` }}
              />
            </div>
          ) : (
            <>
              {(balance === -1 || balance === 0) && (
                <div
                  className="flex-1 border relative overflow-hidden vu-bg"
                  style={{ borderColor: 'var(--border-solid)' }}
                >
                  <div
                    className="absolute bottom-0 left-0 right-0 vu-active transition-[height] duration-75"
                    style={{ height: `${levelFillL * 100}%` }}
                  />
                </div>
              )}
              {(balance === 1 || balance === 0) && (
                <div
                  className="flex-1 border relative overflow-hidden vu-bg"
                  style={{ borderColor: 'var(--border-solid)' }}
                >
                  <div
                    className="absolute bottom-0 left-0 right-0 vu-active transition-[height] duration-75"
                    style={{ height: `${levelFillR * 100}%` }}
                  />
                </div>
              )}
            </>
          )}
        </div>
      </div>

      {/* Progress / Scrub Bar */}
      <div
        ref={progressRef}
        onMouseDown={handleProgressMouseDown}
        onMouseMove={handleProgressMouseMove}
        onMouseUp={handleProgressMouseUp}
        onMouseLeave={handleProgressMouseLeave}
        className="mt-2 h-6 border relative cursor-pointer shrink-0 overflow-hidden"
        style={{
          backgroundColor: 'var(--green)',
          borderColor: 'var(--border-solid)',
        }}
      >
        <div
          className="absolute top-0 bottom-0 left-0"
          style={{
            width: `${progressFraction * 100}%`,
            backgroundColor: 'var(--green-light)',
          }}
        />
        {middlePreview && (
          <>
            <div
              className="absolute top-0 bottom-0"
              style={{
                left: `${middlePreview.leftPercent}%`,
                width: `${middlePreview.widthPercent}%`,
                backgroundColor: 'var(--green-semi)',
              }}
            />
            <span
              className="absolute top-0 bottom-0 flex items-center text-xs font-bold px-1 pointer-events-none"
              style={{
                left: middlePreview.cursorPercent < 18 ? `${middlePreview.cursorPercent + 1}%` : undefined,
                right:
                  middlePreview.cursorPercent >= 18
                    ? `${100 - middlePreview.cursorPercent + 1}%`
                    : undefined,
                color: middlePreview.isAhead ? '#ffffff' : '#000000',
              }}
            >
              {middlePreview.label}
            </span>
          </>
        )}
      </div>

      {/* Transport Buttons (Play, Pause, Stop) */}
      <div className="h-11 flex items-center justify-center gap-6 shrink-0 my-1">
        <button
          type="button"
          onClick={onPlay}
          title="Воспроизвести"
          className="w-8 h-8 flex items-center justify-center cursor-pointer hover:opacity-80 active:scale-95 transition-transform bg-transparent border-0 p-0"
        >
          <img src="/images/Play.png" alt="Play" className="w-8 h-8 object-contain" />
        </button>
        <button
          type="button"
          onClick={onPause}
          title="Пауза"
          className="w-8 h-8 flex items-center justify-center cursor-pointer hover:opacity-80 active:scale-95 transition-transform bg-transparent border-0 p-0"
        >
          <img src="/images/Pause.png" alt="Pause" className="w-8 h-8 object-contain" />
        </button>
        <button
          type="button"
          onClick={onStop}
          title="Стоп"
          className="w-8 h-8 flex items-center justify-center cursor-pointer hover:opacity-80 active:scale-95 transition-transform bg-transparent border-0 p-0"
        >
          <img src="/images/Stop.png" alt="Stop" className="w-8 h-8 object-contain" />
        </button>
      </div>

      {/* Track Queue List (19 centered rows) */}
      <div
        className="flex-1 min-h-0 border overflow-hidden flex flex-col justify-center"
        style={{
          backgroundColor: tracks.length === 0 ? 'var(--gray)' : 'var(--deep-bg)',
          borderColor: 'var(--border-solid)',
        }}
        onMouseLeave={() => setPressedRowOffset(null)}
      >
        {rows.map((row) => {
          const isCenter = row.offset === 0;
          const isPressed = pressedRowOffset === row.offset && row.track !== null && !isCenter;
          const hasTrack = row.track !== null;

          return (
            <div
              key={row.offset}
              onMouseDown={() => {
                if (hasTrack && !isCenter) setPressedRowOffset(row.offset);
              }}
              onMouseUp={() => {
                if (hasTrack && !isCenter && pressedRowOffset === row.offset) {
                  onSelectTrack(row.absIndex);
                }
                setPressedRowOffset(null);
              }}
              className={`px-2 flex items-center truncate border-y ${
                hasTrack && !isCenter ? 'cursor-pointer' : 'cursor-default'
              }`}
              style={{
                height: 'calc(100% / 19)',
                minHeight: '18px',
                fontFamily: '"Courier New", monospace',
                fontSize: 'clamp(11px, 1.35vh, 18px)',
                backgroundColor:
                  isCenter && hasTrack
                    ? 'var(--selected-bg)'
                    : isPressed
                      ? 'var(--pressed-bg)'
                      : 'transparent',
                color: isCenter && hasTrack ? 'var(--selected-fg)' : 'var(--font-color)',
                fontWeight: isCenter ? 700 : 400,
                borderColor:
                  (isCenter && hasTrack) || isPressed ? 'var(--fg)' : 'transparent',
              }}
              title={row.track ? `${row.track.number} — ${row.track.title}` : ''}
            >
              {row.track ? `${row.track.number} — ${row.track.title}` : '\u00A0'}
            </div>
          );
        })}
      </div>
    </div>
  );
};
