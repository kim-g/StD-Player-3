using Extentions;
using System;
using System.Collections.Generic;
using Un4seen.Bass;

namespace Sound
{
    public class SoundChannel : SoundBase
    {
        private static readonly object DeviceLock = new object();
        private static readonly HashSet<int> _initializedDevices = new HashSet<int>();

        /// <summary>
        /// Инициализация звуковой карты в стандартном режиме.
        /// </summary>
        /// <param name="SoundCard"></param>
        /// <param name="BitRate"></param>
        /// <param name="DeviceProperties"></param>
        public static void Initiate(int SoundCard = -1, int BitRate = 44100,
            BASSInit DeviceProperties = BASSInit.BASS_DEVICE_DEFAULT)
        {
            lock (DeviceLock)
            {
                try
                {
                    bool initialized = Bass.BASS_Init(SoundCard, BitRate, DeviceProperties, IntPtr.Zero);
                    if (!initialized && Bass.BASS_ErrorGetCode() != BASSError.BASS_ERROR_ALREADY)
                        return;

                    int deviceNumber = SoundCard >= 0 ? SoundCard : Bass.BASS_GetDevice();
                    if (deviceNumber >= 0)
                    {
                        _initializedDevices.Add(deviceNumber);
                        Bass.BASS_SetDevice(deviceNumber);
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
                }
            }
        }

        /// <summary>
        /// Освобождает все инициализированные устройства BASS один раз.
        /// </summary>
        public static void FreeAll()
        {
            lock (DeviceLock)
            {
                int[] devices = new int[_initializedDevices.Count];
                _initializedDevices.CopyTo(devices);
                _initializedDevices.Clear();

                foreach (int dev in devices)
                {
                    try
                    {
                        Bass.BASS_SetDevice(dev);
                        Bass.BASS_Free();
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine(ex);
                    }
                }
            }
        }

        /// <summary>
        /// Создание нового экземпляра SoundChannel
        /// </summary>
        /// <param name="balance"></param>
        /// <param name="volume"></param>
        public SoundChannel(int balance=0, int volume=100): base(balance, volume)
        {
           
        }

        /// <summary>
        /// Получение текущей позиции.
        /// </summary>
        /// <param name="Chanel">Канал</param>
        /// <returns></returns>
        protected override long GetPosition()
        {
            if (Channel == 0) return 0;
            return Bass.BASS_ChannelGetPosition(Channel);
        }

        /// <summary>
        /// Задание новой позиции.
        /// </summary>
        /// <param name="Chanel">Канал</param>
        /// <param name="NewPosition">Новоя позиция</param>
        protected override void SetPosition(long NewPosition)
        {
            if (Channel == 0) return;
            Bass.BASS_ChannelSetPosition(Channel, NewPosition);
        }

        /// <summary>
        /// Установка устройства для воспроизведения
        /// </summary>
        /// <param name="device">Номер устройства</param>
        /// <returns></returns>
        protected override bool SetDevice(int device)
        {
            int target = device;
            if (target < 0)
            {
                lock (DeviceLock)
                {
                    int lowest = -1;
                    foreach (int dev in _initializedDevices)
                    {
                        if (lowest < 0 || dev < lowest) lowest = dev;
                    }
                    if (lowest < 0) return true;
                    target = lowest;
                }
            }

            try
            {
                return Bass.BASS_SetDevice(target);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                return false;
            }
        }

        /// <summary>
        /// Выдаёт длину трека
        /// </summary>
        /// <returns></returns>
        protected override long GetLength()
        {
            if (Channel == 0) return 0;
            long length = Bass.BASS_ChannelGetLength(Channel);
            return length > 0 ? length : 0;
        }

        /// <summary>
        /// Выполнение функции Play библиотеки BASS
        /// </summary>
        /// <returns></returns>
        protected override bool ChannelPlay(int Channel, bool repeate)
        {
            if (Channel == 0) return false;
            return Bass.BASS_ChannelPlay(Channel, repeate);
        }

        /// <summary>
        /// Выполнение функции Play библиотеки BASS
        /// </summary>
        /// <returns></returns>
        protected override bool ChannelPause(int Channele)
        {
            if (Channel == 0) return false;
            return Bass.BASS_ChannelPause(Channel);
        }

        /// <summary>
        /// Выполнение функции Stop библиотеки BASS
        /// </summary>
        /// <returns></returns>
        protected override bool ChannelStop(int Channel)
        {
            if (Channel == 0) return true;
            return Bass.BASS_ChannelStop(Channel);
        }

        /// <summary>
        /// Задаёт громкость в процентах
        /// </summary>
        /// <param name="volume">Громкость</param>
        public override void SetVolume(int volume)
        {
            Volume = ClampVolume(volume);
            if (Channel != 0)
                Bass.BASS_ChannelSetAttribute(Channel, BASSAttribute.BASS_ATTRIB_VOL, Volume / 100f);
        }

        public override void ConnectToSoundProtocol()
        {
            // Дополнительных операций не требуется.
        }

        public override int[] Levels()
        {
            int[] levels = new int[2] { 0, 0 };
            if (Channel == 0) return levels;

            int commonLevels = Bass.BASS_ChannelGetLevel(Channel);
            if (commonLevels < 0) return levels;

            levels[0] = commonLevels.LowWord();
            levels[1] = commonLevels.HighWord();
            return levels;
        }

        public override void Free()
        {
            Close();
        }

        /// <summary>
        /// Установка баланса
        /// </summary>
        /// <param name="balance"></param>
        public override void SetBalance(int balance)
        {
            if (balance < -1) balance = -1;
            if (balance > 1) balance = 1;
            Balance = balance;
            if (Channel != 0)
                Bass.BASS_ChannelSetAttribute(Channel, BASSAttribute.BASS_ATTRIB_PAN, (float)Balance);
        }
    }

}
