import React, { useEffect, useRef, useState } from 'react';
import { DeckAudioChannel, formatTimeMMSS } from '../audio/webAudioEngine';
import type { MusicFileRecord, SpectacleRecord, TrackCueRecord } from '../types/player';

interface EditorViewProps {
  spectacle: SpectacleRecord;
  onSaveSpectacle: (updated: SpectacleRecord) => Promise<void>;
  onReturnToPlayer: (spectacleId: string) => void;
}

export const EditorView: React.FC<EditorViewProps> = ({
  spectacle,
  onSaveSpectacle,
  onReturnToPlayer,
}) => {
  const [draft, setDraft] = useState<SpectacleRecord>(() => ({
    ...spectacle,
    files: [...spectacle.files],
    tracks: [...spectacle.tracks],
  }));

  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [editingField, setEditingField] = useState<{
    id: string;
    field: 'file-title' | 'file-comment' | 'track-number' | 'track-title';
    value: string;
  } | null>(null);
  const [openMenuId, setOpenMenuId] = useState<string | null>(null);
  const [expandedTracks, setExpandedTracks] = useState<Record<string, boolean>>({});
  const [previewId, setPreviewId] = useState<string | null>(null);
  const [previewPlaying, setPreviewPlaying] = useState(false);
  const [previewPosSec, setPreviewPosSec] = useState(0);
  const [previewDurSec, setPreviewDurSec] = useState(0);
  const [addHoverLeft, setAddHoverLeft] = useState(false);
  const [addHoverRight, setAddHoverRight] = useState(false);
  const [dragPayload, setDragPayload] = useState<
    | { kind: 'file'; fileId: string }
    | { kind: 'track'; trackId: string }
    | null
  >(null);

  const fileInputRef = useRef<HTMLInputElement | null>(null);
  const replaceInputRef = useRef<{ fileId: string } | null>(null);
  const previewChannelRef = useRef<DeckAudioChannel | null>(null);

  useEffect(() => {
    const ch = new DeckAudioChannel();
    ch.setCallbacks(
      () => {
        setPreviewPlaying(false);
        setPreviewPosSec(0);
      },
      (st) => {
        setPreviewPlaying(st === 'play');
      },
    );
    previewChannelRef.current = ch;

    const timer = window.setInterval(() => {
      if (previewChannelRef.current) {
        setPreviewPosSec(previewChannelRef.current.getPositionSec());
      }
    }, 80);

    return () => {
      window.clearInterval(timer);
      ch.dispose();
    };
  }, []);

  const commitDraft = (next: SpectacleRecord) => {
    const updated = { ...next, updatedAt: Date.now() };
    setDraft(updated);
    void onSaveSpectacle(updated);
  };

  const togglePreview = async (itemKey: string, file: MusicFileRecord) => {
    const ch = previewChannelRef.current;
    if (!ch) return;

    if (previewId === itemKey) {
      ch.pauseToggle();
      return;
    }

    const durMs = await ch.loadBuffer(file.audioData, file.repeat);
    setPreviewId(itemKey);
    setPreviewDurSec(durMs / 1000);
    ch.play();
  };

  const stopPreview = () => {
    previewChannelRef.current?.stop();
    setPreviewPosSec(0);
    setPreviewPlaying(false);
  };

  const handleFilesAdded = async (fileList: FileList | null) => {
    if (!fileList || fileList.length === 0) return;
    const added: MusicFileRecord[] = [];
    const probeCtx = new AudioContext();

    for (const f of Array.from(fileList)) {
      if (!f.type.startsWith('audio/') && !/\.(mp3|wav|ogg|m4a|flac|aac)$/i.test(f.name)) {
        continue;
      }
      try {
        const buf = await f.arrayBuffer();
        let durationSec = 0;
        try {
          const decoded = await probeCtx.decodeAudioData(buf.slice(0));
          durationSec = decoded.duration;
        } catch {
          durationSec = 0;
        }
        const title = f.name.replace(/\.[^.]+$/, '');
        added.push({
          id: `file-${Date.now()}-${Math.random().toString(36).slice(2, 7)}`,
          title,
          comment: '',
          repeat: false,
          durationSec,
          fileName: f.name,
          mimeType: f.type || 'audio/mpeg',
          audioData: buf,
        });
      } catch {
        // Ignore unreadable files
      }
    }

    void probeCtx.close();
    if (added.length > 0) {
      commitDraft({
        ...draft,
        files: [...draft.files, ...added],
      });
    }
  };

  const handleReplaceAudio = async (fileId: string, fileList: FileList | null) => {
    if (!fileList || fileList.length === 0) return;
    const f = fileList[0];
    const buf = await f.arrayBuffer();
    let durationSec = 0;
    try {
      const probeCtx = new AudioContext();
      const decoded = await probeCtx.decodeAudioData(buf.slice(0));
      durationSec = decoded.duration;
      void probeCtx.close();
    } catch {
      durationSec = 0;
    }

    commitDraft({
      ...draft,
      files: draft.files.map((mf) =>
        mf.id === fileId
          ? { ...mf, fileName: f.name, mimeType: f.type || mf.mimeType, audioData: buf, durationSec }
          : mf,
      ),
    });
    setOpenMenuId(null);
  };

  const handleExportFile = (file: MusicFileRecord) => {
    const blob = new Blob([file.audioData], { type: file.mimeType || 'audio/wav' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = file.fileName || `${file.title}.wav`;
    document.body.appendChild(a);
    a.click();
    a.remove();
    URL.revokeObjectURL(url);
    setOpenMenuId(null);
  };

  const handleDeleteFile = (fileId: string) => {
    commitDraft({
      ...draft,
      files: draft.files.filter((f) => f.id !== fileId),
      tracks: draft.tracks.filter((t) => t.fileId !== fileId),
    });
    setOpenMenuId(null);
  };

  const handleDeleteTrack = (trackId: string) => {
    commitDraft({
      ...draft,
      tracks: draft.tracks.filter((t) => t.id !== trackId),
    });
    setOpenMenuId(null);
  };

  const handleDropOnDesk = (deskN: 1 | 2 | 3, insertIndex?: number) => {
    if (!dragPayload) return;

    if (dragPayload.kind === 'file') {
      const mf = draft.files.find((f) => f.id === dragPayload.fileId);
      if (!mf) return;

      let nextNum = 1;
      while (draft.tracks.some((t) => t.number === String(nextNum))) {
        nextNum++;
      }

      const deskTracks = draft.tracks
        .filter((t) => t.desk === deskN)
        .sort((a, b) => a.order - b.order);

      const newCue: TrackCueRecord = {
        id: `cue-${Date.now()}-${Math.random().toString(36).slice(2, 6)}`,
        desk: deskN,
        number: String(nextNum),
        title: '',
        fileId: mf.id,
        order: deskTracks.length + 1,
      };

      const targetIdx = insertIndex ?? deskTracks.length;
      deskTracks.splice(targetIdx, 0, newCue);
      const reindexed = deskTracks.map((t, idx) => ({ ...t, order: idx + 1 }));
      const others = draft.tracks.filter((t) => t.desk !== deskN);
      commitDraft({ ...draft, tracks: [...others, ...reindexed] });
    } else if (dragPayload.kind === 'track') {
      const moving = draft.tracks.find((t) => t.id === dragPayload.trackId);
      if (!moving) return;

      const withoutMoving = draft.tracks.filter((t) => t.id !== moving.id);
      const targetDeskTracks = withoutMoving
        .filter((t) => t.desk === deskN)
        .sort((a, b) => a.order - b.order);

      const movedTrack: TrackCueRecord = { ...moving, desk: deskN };
      const targetIdx = insertIndex ?? targetDeskTracks.length;
      targetDeskTracks.splice(targetIdx, 0, movedTrack);

      const reindexedTarget = targetDeskTracks.map((t, idx) => ({ ...t, order: idx + 1 }));
      const reindexedOther = withoutMoving.filter((t) => t.desk !== deskN);
      commitDraft({ ...draft, tracks: [...reindexedOther, ...reindexedTarget] });
    }

    setDragPayload(null);
  };

  const commitInlineEdit = () => {
    if (!editingField) return;
    const { id, field, value } = editingField;
    if (field === 'file-title') {
      commitDraft({
        ...draft,
        files: draft.files.map((f) => (f.id === id ? { ...f, title: value || f.title } : f)),
      });
    } else if (field === 'file-comment') {
      commitDraft({
        ...draft,
        files: draft.files.map((f) => (f.id === id ? { ...f, comment: value } : f)),
      });
    } else if (field === 'track-number') {
      commitDraft({
        ...draft,
        tracks: draft.tracks.map((t) => (t.id === id ? { ...t, number: value } : t)),
      });
    } else if (field === 'track-title') {
      commitDraft({
        ...draft,
        tracks: draft.tracks.map((t) => (t.id === id ? { ...t, title: value } : t)),
      });
    }
    setEditingField(null);
  };

  return (
    <div
      className="h-screen w-screen flex flex-col p-3 gap-2.5 overflow-hidden bg-[#F0F0F0] text-black"
      onKeyUp={(e) => {
        if (editingField) return;
        const activeTag = (e.target as HTMLElement)?.tagName;
        if (activeTag === 'INPUT' || activeTag === 'TEXTAREA') return;
        if (e.key === 'Delete' && selectedId) {
          if (draft.files.some((f) => f.id === selectedId)) {
            handleDeleteFile(selectedId);
          } else if (draft.tracks.some((t) => t.id === selectedId)) {
            handleDeleteTrack(selectedId);
          }
        }
      }}
    >
      <input
        ref={fileInputRef}
        type="file"
        accept="audio/*,.mp3,.wav,.ogg,.m4a,.flac"
        multiple
        className="hidden"
        onChange={(e) => {
          void handleFilesAdded(e.target.files);
          e.target.value = '';
        }}
      />
      <input
        type="file"
        accept="audio/*,.mp3,.wav,.ogg,.m4a,.flac"
        className="hidden"
        id="replace-audio-input"
        onChange={(e) => {
          if (replaceInputRef.current) {
            void handleReplaceAudio(replaceInputRef.current.fileId, e.target.files);
          }
          e.target.value = '';
        }}
      />

      {/* Top Metadata Header */}
      <div className="flex items-start justify-between gap-4 shrink-0">
        <div className="flex-1 flex flex-col gap-1.5">
          <div className="flex items-center gap-2">
            <label className="w-44 text-base font-medium">Название спектакля</label>
            <input
              type="text"
              value={draft.name}
              onChange={(e) => commitDraft({ ...draft, name: e.target.value })}
              className="flex-1 bg-white border border-neutral-400 px-2 py-1 text-base"
            />
          </div>
          <div className="flex items-center gap-2">
            <label className="w-44 text-base font-medium">Комментарий</label>
            <input
              type="text"
              value={draft.comment}
              onChange={(e) => commitDraft({ ...draft, comment: e.target.value })}
              className="flex-1 bg-white border border-neutral-400 px-2 py-1 text-base"
            />
          </div>
        </div>
        <button
          type="button"
          onClick={() => {
            stopPreview();
            onReturnToPlayer(draft.id);
          }}
          className="px-4 py-2 border border-black bg-[#DDDDDD] hover:bg-[#BBBBBB] text-base font-medium cursor-pointer shrink-0"
        >
          Открыть в плеере
        </button>
      </div>

      {/* Horizontal Audio Files Pool (FilesPanel) */}
      <div
        className="h-[172px] shrink-0 overflow-x-auto overflow-y-hidden border border-neutral-400 bg-white/70 p-2 flex items-center gap-2"
        onDragOver={(e) => e.preventDefault()}
        onDrop={(e) => {
          e.preventDefault();
          if (e.dataTransfer.files?.length > 0) {
            void handleFilesAdded(e.dataTransfer.files);
          }
        }}
      >
        <img
          src={addHoverLeft ? '/images/editor/Add_left_Up.png' : '/images/editor/Add_left.png'}
          alt="Добавить аудиофайл"
          title="Добавить аудиофайлы (.mp3, .wav, .ogg)"
          className="h-[150px] cursor-pointer shrink-0"
          onMouseEnter={() => setAddHoverLeft(true)}
          onMouseLeave={() => setAddHoverLeft(false)}
          onClick={() => fileInputRef.current?.click()}
        />

        {draft.files.map((mf) => {
          const isSelected = selectedId === mf.id;
          const isPreviewing = previewId === `file:${mf.id}`;
          const posSec = isPreviewing ? previewPosSec : 0;
          const durSec = isPreviewing && previewDurSec > 0 ? previewDurSec : mf.durationSec;
          const pct = durSec > 0 ? Math.min(100, (posSec / durSec) * 100) : 0;

          return (
            <div
              key={mf.id}
              draggable
              onDragStart={() => setDragPayload({ kind: 'file', fileId: mf.id })}
              onClick={() => setSelectedId(mf.id)}
              className="w-[290px] h-[150px] shrink-0 p-1.5 flex flex-col justify-between relative cursor-grab active:cursor-grabbing"
              style={{
                background: 'linear-gradient(to bottom, #C6FFC4 0%, #0CFF00 100%)',
                border: isSelected ? '3px solid #000B78' : '1px solid #444',
              }}
            >
              <div>
                {editingField?.id === mf.id && editingField.field === 'file-title' ? (
                  <input
                    autoFocus
                    value={editingField.value}
                    onChange={(e) => setEditingField({ ...editingField, value: e.target.value })}
                    onBlur={commitInlineEdit}
                    onKeyDown={(e) => e.key === 'Enter' && commitInlineEdit()}
                    className="w-full bg-white text-base font-bold px-1 border border-black"
                  />
                ) : (
                  <div
                    onDoubleClick={() =>
                      setEditingField({ id: mf.id, field: 'file-title', value: mf.title })
                    }
                    className="text-base font-bold truncate"
                    title="Двойной клик — переименовать"
                  >
                    {mf.title}
                  </div>
                )}

                {editingField?.id === mf.id && editingField.field === 'file-comment' ? (
                  <input
                    autoFocus
                    value={editingField.value}
                    onChange={(e) => setEditingField({ ...editingField, value: e.target.value })}
                    onBlur={commitInlineEdit}
                    onKeyDown={(e) => e.key === 'Enter' && commitInlineEdit()}
                    className="w-full bg-white text-xs px-1 border border-black mt-0.5"
                  />
                ) : (
                  <div
                    onDoubleClick={() =>
                      setEditingField({ id: mf.id, field: 'file-comment', value: mf.comment })
                    }
                    className="text-xs truncate opacity-80"
                    title="Двойной клик — изменить комментарий"
                  >
                    {mf.comment || 'Комментарий (двойной клик)'}
                  </div>
                )}
              </div>

              <div>
                <div className="text-xs text-center font-mono mb-1">
                  {formatTimeMMSS(posSec)} | {formatTimeMMSS(durSec)}
                </div>
                <div
                  className="h-2.5 bg-[#787878] relative cursor-pointer mb-2"
                  onClick={(e) => {
                    if (!isPreviewing) return;
                    const rect = e.currentTarget.getBoundingClientRect();
                    const p = Math.round(((e.clientX - rect.left) / rect.width) * 1000);
                    previewChannelRef.current?.seekPermille(p);
                  }}
                >
                  <div
                    className="h-full bg-[#BDBDBD] border border-black"
                    style={{ width: `${Math.max(8, pct)}%` }}
                  />
                </div>
                <div className="flex items-center justify-center gap-2.5">
                  <button
                    type="button"
                    onClick={() => void togglePreview(`file:${mf.id}`, mf)}
                    className="w-8 h-8 bg-white/60 border border-neutral-500 flex items-center justify-center cursor-pointer"
                  >
                    <img
                      src={
                        isPreviewing && previewPlaying
                          ? '/images/editor/Pause.png'
                          : '/images/editor/Play.png'
                      }
                      alt="Play"
                      className="w-5 h-5"
                    />
                  </button>
                  <button
                    type="button"
                    onClick={stopPreview}
                    className="w-8 h-8 bg-white/60 border border-neutral-500 flex items-center justify-center cursor-pointer"
                  >
                    <img src="/images/editor/Stop.png" alt="Stop" className="w-5 h-5" />
                  </button>
                  <button
                    type="button"
                    onClick={() =>
                      commitDraft({
                        ...draft,
                        files: draft.files.map((f) =>
                          f.id === mf.id ? { ...f, repeat: !f.repeat } : f,
                        ),
                      })
                    }
                    title="Зациклить файл"
                    className="w-8 h-8 bg-white/60 border border-neutral-500 flex items-center justify-center mr-6 cursor-pointer"
                  >
                    <img
                      src={
                        mf.repeat
                          ? '/images/editor/Repeat.png'
                          : '/images/editor/Repeat_Disabled.png'
                      }
                      alt="Repeat"
                      className="w-5 h-5"
                    />
                  </button>
                  <button
                    type="button"
                    onClick={() => setOpenMenuId(openMenuId === mf.id ? null : mf.id)}
                    className="w-8 h-8 bg-white/60 border border-neutral-500 flex items-center justify-center cursor-pointer"
                  >
                    <img src="/images/editor/other.png" alt="Меню" className="w-5 h-5" />
                  </button>
                </div>
              </div>

              {openMenuId === mf.id && (
                <div className="absolute right-2 bottom-11 bg-[#F0F0F0] border border-black shadow-lg z-20 flex flex-col p-1 gap-1 text-xs">
                  <button
                    type="button"
                    onClick={() => handleExportFile(mf)}
                    className="px-3 py-1 hover:bg-[#DDDDDD] text-left cursor-pointer"
                  >
                    Экспорт в файл
                  </button>
                  <button
                    type="button"
                    onClick={() => {
                      replaceInputRef.current = { fileId: mf.id };
                      document.getElementById('replace-audio-input')?.click();
                    }}
                    className="px-3 py-1 hover:bg-[#DDDDDD] text-left cursor-pointer"
                  >
                    Заменить
                  </button>
                  <button
                    type="button"
                    onClick={() => handleDeleteFile(mf.id)}
                    className="px-3 py-1 hover:bg-red-200 text-left cursor-pointer"
                  >
                    Удалить
                  </button>
                </div>
              )}
            </div>
          );
        })}

        <img
          src={addHoverRight ? '/images/editor/Add_right_Up.png' : '/images/editor/Add_right.png'}
          alt="Добавить аудиофайл"
          title="Добавить аудиофайлы (.mp3, .wav, .ogg)"
          className="h-[150px] cursor-pointer shrink-0"
          onMouseEnter={() => setAddHoverRight(true)}
          onMouseLeave={() => setAddHoverRight(false)}
          onClick={() => fileInputRef.current?.click()}
        />
      </div>

      {/* 3 Desk Columns */}
      <div className="flex-1 min-h-0 grid grid-cols-3 gap-3">
        {([1, 2, 3] as const).map((deskN) => {
          const deskTracks = draft.tracks
            .filter((t) => t.desk === deskN)
            .sort((a, b) => a.order - b.order);

          return (
            <div key={deskN} className="flex flex-col min-h-0">
              <div className="text-lg font-medium mb-1">Дека {deskN}</div>
              <div
                className="flex-1 min-h-0 overflow-y-auto border border-neutral-400 bg-white/80 p-2 flex flex-col gap-2"
                onDragOver={(e) => e.preventDefault()}
                onDrop={(e) => {
                  e.preventDefault();
                  handleDropOnDesk(deskN);
                }}
              >
                {deskTracks.length === 0 && (
                  <div className="h-24 border border-dashed border-neutral-400 flex items-center justify-center text-sm text-neutral-500 text-center px-3">
                    Перетащите звуковой файл сюда для добавления на деку {deskN}
                  </div>
                )}

                {deskTracks.map((track, idx) => {
                  const file = draft.files.find((f) => f.id === track.fileId);
                  if (!file) return null;
                  const isExpanded = expandedTracks[track.id] ?? false;
                  const isSelected = selectedId === track.id;
                  const isPreviewing = previewId === `track:${track.id}`;
                  const posSec = isPreviewing ? previewPosSec : 0;
                  const durSec =
                    isPreviewing && previewDurSec > 0 ? previewDurSec : file.durationSec;
                  const pct = durSec > 0 ? Math.min(100, (posSec / durSec) * 100) : 0;

                  return (
                    <div
                      key={track.id}
                      draggable
                      onDragStart={() => setDragPayload({ kind: 'track', trackId: track.id })}
                      onDragOver={(e) => e.preventDefault()}
                      onDrop={(e) => {
                        e.preventDefault();
                        e.stopPropagation();
                        handleDropOnDesk(deskN, idx);
                      }}
                      onClick={() => setSelectedId(track.id)}
                      className="flex flex-col justify-between relative shrink-0 cursor-grab active:cursor-grabbing"
                      style={{
                        background: 'linear-gradient(to bottom, #EAEAEA 0%, #C3C3C3 100%)',
                        border: isSelected ? '3px solid #000B78' : '1px solid #666',
                      }}
                    >
                      <div className="p-2">
                        {/* Number + Title + Repeat icon */}
                        <div className="flex items-center justify-between gap-1">
                          <div className="flex items-center gap-1.5 min-w-0">
                            {editingField?.id === track.id &&
                            editingField.field === 'track-number' ? (
                              <input
                                autoFocus
                                value={editingField.value}
                                onChange={(e) =>
                                  setEditingField({ ...editingField, value: e.target.value })
                                }
                                onBlur={commitInlineEdit}
                                onKeyDown={(e) => e.key === 'Enter' && commitInlineEdit()}
                                className="w-14 bg-white text-base font-bold px-1 border border-black"
                              />
                            ) : (
                              <span
                                onDoubleClick={() =>
                                  setEditingField({
                                    id: track.id,
                                    field: 'track-number',
                                    value: track.number,
                                  })
                                }
                                className="text-base font-bold cursor-text shrink-0"
                                title="Двойной клик — изменить номер"
                              >
                                {track.number}
                              </span>
                            )}
                            <span>—</span>
                            {editingField?.id === track.id &&
                            editingField.field === 'track-title' ? (
                              <input
                                autoFocus
                                value={editingField.value}
                                onChange={(e) =>
                                  setEditingField({ ...editingField, value: e.target.value })
                                }
                                onBlur={commitInlineEdit}
                                onKeyDown={(e) => e.key === 'Enter' && commitInlineEdit()}
                                className="flex-1 bg-white text-base font-bold px-1 border border-black min-w-0"
                              />
                            ) : (
                              <span
                                onDoubleClick={() =>
                                  setEditingField({
                                    id: track.id,
                                    field: 'track-title',
                                    value: track.title || file.title,
                                  })
                                }
                                className="text-base font-bold truncate cursor-text"
                                title="Двойной клик — изменить название трека"
                              >
                                {track.title || file.title}
                              </span>
                            )}
                          </div>
                          <img
                            src={
                              file.repeat
                                ? '/images/editor/Repeat.png'
                                : '/images/editor/Repeat_Disabled.png'
                            }
                            alt="Repeat"
                            className="w-6 h-6 shrink-0"
                          />
                        </div>

                        {file.comment && (
                          <div className="text-xs opacity-75 truncate">{file.comment}</div>
                        )}

                        {isExpanded && (
                          <div className="mt-2">
                            <div className="text-xs text-center font-mono mb-1">
                              {formatTimeMMSS(posSec)} | {formatTimeMMSS(durSec)}
                            </div>
                            <div className="h-2.5 bg-[#787878] relative mb-2">
                              <div
                                className="h-full bg-[#BDBDBD] border border-black"
                                style={{ width: `${Math.max(8, pct)}%` }}
                              />
                            </div>
                            <div className="flex items-center justify-center gap-2.5">
                              <button
                                type="button"
                                onClick={() => void togglePreview(`track:${track.id}`, file)}
                                className="w-7 h-7 bg-white/70 border border-neutral-500 flex items-center justify-center cursor-pointer"
                              >
                                <img
                                  src={
                                    isPreviewing && previewPlaying
                                      ? '/images/editor/Pause.png'
                                      : '/images/editor/Play.png'
                                  }
                                  alt="Play"
                                  className="w-4 h-4"
                                />
                              </button>
                              <button
                                type="button"
                                onClick={stopPreview}
                                className="w-7 h-7 bg-white/70 border border-neutral-500 flex items-center justify-center cursor-pointer"
                              >
                                <img src="/images/editor/Stop.png" alt="Stop" className="w-4 h-4" />
                              </button>
                              <button
                                type="button"
                                onClick={() => handleDeleteTrack(track.id)}
                                title="Удалить из деки"
                                className="px-2 h-7 bg-white/70 border border-neutral-500 text-xs cursor-pointer"
                              >
                                Удалить
                              </button>
                            </div>
                          </div>
                        )}
                      </div>

                      {/* Up / Down toggle bar */}
                      <button
                        type="button"
                        onClick={() =>
                          setExpandedTracks((prev) => ({
                            ...prev,
                            [track.id]: !isExpanded,
                          }))
                        }
                        className="h-5 w-full flex items-center justify-center cursor-pointer border-t border-neutral-400"
                        style={{
                          background: 'linear-gradient(to bottom, #A0A0A0 0%, #C7C7C7 100%)',
                        }}
                      >
                        <img
                          src={
                            isExpanded
                              ? '/images/editor/Up.png'
                              : '/images/editor/Down.png'
                          }
                          alt="Toggle"
                          className="w-3.5 h-3.5"
                        />
                      </button>
                    </div>
                  );
                })}
              </div>
            </div>
          );
        })}
      </div>

      {/* Info Footer */}
      <div className="text-xs text-neutral-600 shrink-0">
        Подсказка: перетаскивайте зелёные файлы в колонки дек, двойной клик редактирует название/номер, Delete удаляет выбранный элемент.
      </div>
    </div>
  );
};
