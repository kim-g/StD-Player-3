import React, { useState } from 'react';
import type { SpectacleRecord } from '../types/player';

interface OpenSpectacleModalProps {
  spectacles: SpectacleRecord[];
  activeId: string;
  onSelect: (spectacleId: string) => void;
  onEdit: (spectacleId: string) => void;
  onCreateNew: () => void;
  onDelete: (spectacleId: string) => void;
  onClose: () => void;
}

export const OpenSpectacleModal: React.FC<OpenSpectacleModalProps> = ({
  spectacles,
  activeId,
  onSelect,
  onEdit,
  onCreateNew,
  onDelete,
  onClose,
}) => {
  const [selectedId, setSelectedId] = useState<string>(
    activeId || spectacles[0]?.id || '',
  );

  const handleLoad = () => {
    if (!selectedId) return;
    onSelect(selectedId);
  };

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/50">
      <div
        className="w-[540px] max-w-[95vw] flex flex-col border-2 shadow-2xl"
        style={{
          backgroundColor: 'var(--bg)',
          borderColor: 'var(--gray)',
          color: 'var(--fg)',
        }}
      >
        {/* Title bar */}
        <div
          className="m-1.5 h-9 flex items-center justify-center"
          style={{ backgroundColor: 'var(--gray)' }}
        >
          <span className="text-xl text-white font-normal">Открыть спектакль</span>
        </div>

        {/* FileList */}
        <div className="p-2">
          <div
            className="h-[310px] overflow-y-auto border p-1"
            style={{
              backgroundColor: 'var(--deep-bg)',
              borderColor: 'var(--border-solid)',
            }}
          >
            {spectacles.length === 0 ? (
              <div className="h-full flex items-center justify-center opacity-60 text-base">
                Нет сохранённых спектаклей
              </div>
            ) : (
              spectacles.map((sp) => {
                const isSelected = sp.id === selectedId;
                return (
                  <div
                    key={sp.id}
                    onClick={() => setSelectedId(sp.id)}
                    onDoubleClick={() => onSelect(sp.id)}
                    className="px-3 py-1.5 text-lg cursor-pointer flex items-center justify-between gap-2"
                    style={{
                      backgroundColor: isSelected ? 'var(--selected-bg)' : 'transparent',
                      color: isSelected ? 'var(--selected-fg)' : 'var(--fg)',
                    }}
                  >
                    <span className="truncate">{sp.name || '(Без названия)'}</span>
                    <span className="text-xs opacity-70 shrink-0">
                      {sp.tracks.length} трек.
                    </span>
                  </div>
                );
              })
            )}
          </div>
        </div>

        {/* Footer buttons */}
        <div className="px-3 pb-3 pt-1 flex flex-wrap items-center justify-center gap-2.5">
          <button
            type="button"
            onClick={handleLoad}
            disabled={!selectedId}
            className="std-btn px-5 py-1.5 text-lg disabled:opacity-40"
          >
            Загрузить
          </button>
          <button
            type="button"
            onClick={() => selectedId && onEdit(selectedId)}
            disabled={!selectedId}
            className="std-btn px-4 py-1.5 text-lg disabled:opacity-40"
          >
            Редактировать
          </button>
          <button
            type="button"
            onClick={onCreateNew}
            className="std-btn px-4 py-1.5 text-lg"
          >
            Новый
          </button>
          {spectacles.length > 1 && selectedId && (
            <button
              type="button"
              onClick={() => onDelete(selectedId)}
              className="std-btn px-3 py-1.5 text-lg"
            >
              Удалить
            </button>
          )}
          <button
            type="button"
            onClick={onClose}
            className="std-btn px-5 py-1.5 text-lg"
          >
            Закрыть
          </button>
        </div>
      </div>
    </div>
  );
};
