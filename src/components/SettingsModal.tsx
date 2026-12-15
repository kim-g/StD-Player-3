import React, { useEffect, useState } from 'react';
import type { AudioDeviceInfo, DeskConfig, PanMode, PlayerConfig, SoundType } from '../types/player';
import { enumerateAudioDevices } from '../audio/webAudioEngine';

interface SettingsModalProps {
  config: PlayerConfig;
  onSave: (nextConfig: PlayerConfig) => void;
  onClose: () => void;
}

export const SettingsModal: React.FC<SettingsModalProps> = ({
  config,
  onSave,
  onClose,
}) => {
  const [soundType, setSoundType] = useState<SoundType>(config.soundType);
  const [desks, setDesks] = useState<[DeskConfig, DeskConfig, DeskConfig]>(() => [
    structuredClone(config.desks[0]),
    structuredClone(config.desks[1]),
    structuredClone(config.desks[2]),
  ]);

  const [standartDevices, setStandartDevices] = useState<AudioDeviceInfo[]>([]);
  const [asioDevices, setAsioDevices] = useState<AudioDeviceInfo[]>([]);

  useEffect(() => {
    let active = true;
    void enumerateAudioDevices().then(({ standartDevices: sd, asioDevices: ad }) => {
      if (!active) return;
      setStandartDevices(sd);
      setAsioDevices(ad);
    });
    return () => {
      active = false;
    };
  }, []);

  const updateStandartDevice = (deskIdx: number, deviceId: string) => {
    const dev = standartDevices.find((d) => d.id === deviceId);
    setDesks((prev) => {
      const next = structuredClone(prev);
      next[deskIdx].standart.deviceId = deviceId;
      next[deskIdx].standart.deviceName = dev?.name || deviceId;
      return next;
    });
  };

  const updateStandartBalance = (deskIdx: number, balance: PanMode) => {
    setDesks((prev) => {
      const next = structuredClone(prev);
      next[deskIdx].standart.balance = balance;
      return next;
    });
  };

  const updateAsioDevice = (deskIdx: number, asioDeviceId: string) => {
    const dev = asioDevices.find((d) => d.id === asioDeviceId);
    setDesks((prev) => {
      const next = structuredClone(prev);
      next[deskIdx].asio.asioDeviceId = asioDeviceId;
      next[deskIdx].asio.asioDeviceName = dev?.name || asioDeviceId;
      return next;
    });
  };

  const updateAsioStandartDevice = (deskIdx: number, deviceId: string) => {
    const dev = standartDevices.find((d) => d.id === deviceId);
    setDesks((prev) => {
      const next = structuredClone(prev);
      next[deskIdx].asio.standartDeviceId = deviceId;
      next[deskIdx].asio.standartDeviceName = dev?.name || deviceId;
      return next;
    });
  };

  const toggleAsioChannel = (deskIdx: number, chIdx: number) => {
    setDesks((prev) => {
      const next = structuredClone(prev);
      const willEnable = !next[deskIdx].asio.channels[chIdx];
      next[deskIdx].asio.channels[chIdx] = willEnable;
      if (willEnable) {
        // Non-overlapping channel constraint across decks (matching ASIO_Option.xaml.cs)
        for (let other = 0; other < 3; other++) {
          if (other !== deskIdx) {
            next[other].asio.channels[chIdx] = false;
          }
        }
      }
      return next;
    });
  };

  const isChannelClaimedByOtherDesk = (deskIdx: number, chIdx: number): boolean => {
    for (let other = 0; other < 3; other++) {
      if (other !== deskIdx && desks[other].asio.channels[chIdx]) {
        return true;
      }
    }
    return false;
  };

  const handleSave = () => {
    onSave({
      ...config,
      soundType,
      desks,
    });
  };

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/50">
      <div
        className="w-[940px] max-w-[96vw] max-h-[92vh] flex flex-col border-2 shadow-2xl overflow-hidden"
        style={{
          backgroundColor: 'var(--bg)',
          borderColor: 'var(--gray)',
          color: 'var(--fg)',
        }}
      >
        {/* Title bar */}
        <div
          className="m-1.5 h-9 flex items-center justify-center shrink-0"
          style={{ backgroundColor: 'var(--gray)' }}
        >
          <span className="text-xl text-white font-normal">Настройки</span>
        </div>

        {/* Protocol Radio */}
        <div className="px-4 py-2 flex flex-wrap items-center gap-4 border-b shrink-0" style={{ borderColor: 'var(--gray)' }}>
          <span className="text-sm font-medium">Протокол передачи аудиоданных:</span>
          <label className="flex items-center gap-1.5 cursor-pointer text-sm">
            <input
              type="radio"
              name="soundType"
              checked={soundType === 'Standart'}
              onChange={() => setSoundType('Standart')}
            />
            <span>Стандартный</span>
          </label>
          <label className="flex items-center gap-1.5 cursor-pointer text-sm">
            <input
              type="radio"
              name="soundType"
              checked={soundType === 'ASIO'}
              onChange={() => setSoundType('ASIO')}
            />
            <span>ASIO</span>
          </label>
        </div>

        {/* 3 Deck Options */}
        <div className="p-3 overflow-y-auto grid grid-cols-1 md:grid-cols-3 gap-3">
          {[0, 1, 2].map((deskIdx) => {
            const desk = desks[deskIdx];
            return (
              <div
                key={deskIdx}
                className="border p-3 flex flex-col gap-3"
                style={{
                  borderColor: 'var(--border-solid)',
                  backgroundColor: 'var(--deep-bg)',
                }}
              >
                <div
                  className="text-center font-bold text-lg pb-1 border-b"
                  style={{ borderColor: 'var(--gray)' }}
                >
                  Дека {deskIdx + 1}
                </div>

                {soundType === 'Standart' ? (
                  <>
                    <div className="flex flex-col gap-1">
                      <label className="text-xs opacity-80">Звуковая карта:</label>
                      <select
                        value={desk.standart.deviceId}
                        onChange={(e) => updateStandartDevice(deskIdx, e.target.value)}
                        className="border px-2 py-1 text-sm w-full"
                        style={{
                          backgroundColor: 'var(--bg)',
                          color: 'var(--fg)',
                          borderColor: 'var(--border-solid)',
                        }}
                      >
                        {standartDevices.map((d) => (
                          <option key={d.id} value={d.id}>
                            {d.name}
                          </option>
                        ))}
                      </select>
                    </div>

                    <div className="flex flex-col gap-1.5">
                      <span className="text-xs opacity-80">Канал воспроизведения:</span>
                      <div className="flex items-center justify-between gap-2 text-sm">
                        <label className="flex items-center gap-1 cursor-pointer">
                          <input
                            type="radio"
                            name={`pan-${deskIdx}`}
                            checked={desk.standart.balance === -1}
                            onChange={() => updateStandartBalance(deskIdx, -1)}
                          />
                          <span>Левый</span>
                        </label>
                        <label className="flex items-center gap-1 cursor-pointer">
                          <input
                            type="radio"
                            name={`pan-${deskIdx}`}
                            checked={desk.standart.balance === 0}
                            onChange={() => updateStandartBalance(deskIdx, 0)}
                          />
                          <span>Центр (L+R)</span>
                        </label>
                        <label className="flex items-center gap-1 cursor-pointer">
                          <input
                            type="radio"
                            name={`pan-${deskIdx}`}
                            checked={desk.standart.balance === 1}
                            onChange={() => updateStandartBalance(deskIdx, 1)}
                          />
                          <span>Правый</span>
                        </label>
                      </div>
                    </div>
                  </>
                ) : (
                  <>
                    <div className="flex flex-col gap-1">
                      <label className="text-xs opacity-80">ASIO устройство:</label>
                      <select
                        value={desk.asio.asioDeviceId}
                        onChange={(e) => updateAsioDevice(deskIdx, e.target.value)}
                        className="border px-2 py-1 text-sm w-full"
                        style={{
                          backgroundColor: 'var(--bg)',
                          color: 'var(--fg)',
                          borderColor: 'var(--border-solid)',
                        }}
                      >
                        {asioDevices.map((d) => (
                          <option key={d.id} value={d.id}>
                            {d.name}
                          </option>
                        ))}
                      </select>
                    </div>

                    <div className="flex flex-col gap-1">
                      <label className="text-xs opacity-80">Декодирующее устройство (BASS):</label>
                      <select
                        value={desk.asio.standartDeviceId}
                        onChange={(e) => updateAsioStandartDevice(deskIdx, e.target.value)}
                        className="border px-2 py-1 text-sm w-full"
                        style={{
                          backgroundColor: 'var(--bg)',
                          color: 'var(--fg)',
                          borderColor: 'var(--border-solid)',
                        }}
                      >
                        {standartDevices.map((d) => (
                          <option key={d.id} value={d.id}>
                            {d.name}
                          </option>
                        ))}
                      </select>
                    </div>

                    <div className="flex flex-col gap-1.5">
                      <span className="text-xs opacity-80">
                        Выходные каналы ASIO (не пересекаются):
                      </span>
                      <div className="grid grid-cols-4 gap-1.5 text-xs">
                        {Array.from({ length: 8 }, (_, chIdx) => {
                          const disabled = isChannelClaimedByOtherDesk(deskIdx, chIdx);
                          const checked = desk.asio.channels[chIdx];
                          return (
                            <label
                              key={chIdx}
                              className={`flex items-center gap-1 border px-1.5 py-1 ${
                                disabled ? 'opacity-40 cursor-not-allowed' : 'cursor-pointer'
                              }`}
                              style={{ borderColor: 'var(--gray)' }}
                            >
                              <input
                                type="checkbox"
                                checked={checked}
                                disabled={disabled}
                                onChange={() => toggleAsioChannel(deskIdx, chIdx)}
                              />
                              <span>Кан. {chIdx + 1}</span>
                            </label>
                          );
                        })}
                      </div>
                    </div>
                  </>
                )}
              </div>
            );
          })}
        </div>

        {/* Footer buttons */}
        <div className="p-3 flex items-center justify-center gap-3 shrink-0">
          <button
            type="button"
            onClick={handleSave}
            className="std-btn px-5 py-1.5 text-lg"
          >
            Сохранить настройки
          </button>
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
