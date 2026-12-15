using System;
using System.Collections.Generic;
using Un4seen.Bass;
using Un4seen.BassAsio;

namespace Sound
{
    public class ASIO_Channel : SoundBase
    {
        private static readonly object AsioLock = new object();
        private static bool _bassNoSoundInitialized = false;
        private static readonly HashSet<int> _initializedAsioDevices = new HashSet<int>();

        private BassAsioHandler AsioChannel;
        private int _OutputDevice = 0;

        public int[] OutputChannels;

        public int OutputDevice
        {
            get => _OutputDevice;
            set
            {
                _OutputDevice = Math.Max(0, value);
                EnsureDeviceInitialized(_OutputDevice);
            }
        }

        /// <summary>
        /// Универсальная однократная инициализация BASS (No-Sound декодер) и всех доступных ASIO устройств (0..N-1).
        /// </summary>
        public static void InitiateAll(int preferredRate = 48000)
        {
            lock (AsioLock)
            {
                if (!_bassNoSoundInitialized)
                {
                    Bass.BASS_SetConfig(BASSConfig.BASS_CONFIG_UPDATEPERIOD, 0);
                    // Устройство 0 (No sound) является универсальным для декодирования потоков в ASIO
                    if (Bass.BASS_Init(0, preferredRate, BASSInit.BASS_DEVICE_DEFAULT, IntPtr.Zero) ||
                        Bass.BASS_ErrorGetCode() == BASSError.BASS_ERROR_ALREADY)
                    {
                        _bassNoSoundInitialized = true;
                    }
                }

                int deviceCount = BassAsio.BASS_ASIO_GetDeviceCount();
                for (int dev = 0; dev < deviceCount; dev++)
                {
                    EnsureDeviceInitializedInternal(dev);
                }
            }
        }

        /// <summary>
        /// Инициализация конкретного ASIO устройства (совместимость со старым API без уничтожения остальных устройств).
        /// </summary>
        public static void Initiate(int SoundCard = 0, int BitRate = 48000,
            BASSInit DeviceProperties = BASSInit.BASS_DEVICE_DEFAULT)
        {
            lock (AsioLock)
            {
                if (!_bassNoSoundInitialized)
                {
                    Bass.BASS_SetConfig(BASSConfig.BASS_CONFIG_UPDATEPERIOD, 0);
                    if (Bass.BASS_Init(0, BitRate, DeviceProperties, IntPtr.Zero) ||
                        Bass.BASS_ErrorGetCode() == BASSError.BASS_ERROR_ALREADY)
                    {
                        _bassNoSoundInitialized = true;
                    }
                }

                int asioDevice = SoundCard < 0 ? 0 : SoundCard;
                EnsureDeviceInitializedInternal(asioDevice);
            }
        }

        public static bool EnsureDeviceInitialized(int deviceIndex)
        {
            lock (AsioLock)
            {
                return EnsureDeviceInitializedInternal(deviceIndex);
            }
        }

        private static bool EnsureDeviceInitializedInternal(int deviceIndex)
        {
            if (deviceIndex < 0) return false;
            if (_initializedAsioDevices.Contains(deviceIndex))
            {
                BassAsio.BASS_ASIO_SetDevice(deviceIndex);
                return true;
            }

            if (BassAsio.BASS_ASIO_Init(deviceIndex, BASSASIOInit.BASS_ASIO_THREAD) ||
                BassAsio.BASS_ASIO_ErrorGetCode() == BASSError.BASS_ERROR_ALREADY)
            {
                _initializedAsioDevices.Add(deviceIndex);
                BassAsio.BASS_ASIO_SetDevice(deviceIndex);
                NegotiateSampleRate(deviceIndex);
                return true;
            }

            return false;
        }

        private static void NegotiateSampleRate(int deviceIndex)
        {
            BassAsio.BASS_ASIO_SetDevice(deviceIndex);
            double currentRate = BassAsio.BASS_ASIO_GetRate();
            if (currentRate > 0 && BassAsio.BASS_ASIO_CheckRate(currentRate))
            {
                return;
            }

            double[] candidateRates = new double[] { 48000, 44100, 96000, 88200, 32000 };
            foreach (double rate in candidateRates)
            {
                if (BassAsio.BASS_ASIO_CheckRate(rate))
                {
                    BassAsio.BASS_ASIO_SetRate(rate);
                    return;
                }
            }
        }

        public static int GetDeviceOutputChannelCount(int deviceIndex)
        {
            lock (AsioLock)
            {
                if (!EnsureDeviceInitializedInternal(deviceIndex)) return 2;
                BassAsio.BASS_ASIO_SetDevice(deviceIndex);
                BASS_ASIO_INFO info = BassAsio.BASS_ASIO_GetInfo();
                return info != null && info.outputs > 0 ? info.outputs : 2;
            }
        }

        public ASIO_Channel(int[] outputChannels, int volume = 100) : base(0, volume)
        {
            OutputChannels = (outputChannels != null && outputChannels.Length > 0)
                ? outputChannels
                : new int[1] { 0 };
            AudioChannel = BASSFlag.BASS_STREAM_DECODE;
        }

        public ASIO_Channel(int OutputChannel, int volume = 100) : base(OutputChannel, volume)
        {
            IntToChannels(OutputChannel);
            if (OutputChannels.Length == 0) OutputChannels = new int[1] { 0 };
            AudioChannel = BASSFlag.BASS_STREAM_DECODE;
        }

        private void IntToChannels(int OutputChannel)
        {
            List<int> OC = new List<int>();
            for (int i = 0; i < 8; i++)
                if ((OutputChannel & (1 << i)) > 0) OC.Add(i);
            if (OC.Count == 0) OC.Add(0);
            OutputChannels = OC.ToArray();
        }

        protected override long GetPosition()
        {
            return Channel != 0 ? Bass.BASS_ChannelGetPosition(Channel) : 0;
        }

        protected override void SetPosition(long NewPosition)
        {
            if (Channel != 0)
                Bass.BASS_ChannelSetPosition(Channel, NewPosition);
        }

        protected override bool SetDevice(int device)
        {
            // Для BASS_STREAM_DECODE в ASIO режиме всегда используем устройство 0 (No sound),
            // если указан некорректный индекс
            return Bass.BASS_SetDevice(device >= 0 ? device : 0);
        }

        protected override long GetLength()
        {
            return Channel != 0 ? Bass.BASS_ChannelGetLength(Channel) : 0;
        }

        protected override bool ChannelPlay(int Channel, bool repeate)
        {
            if (AsioChannel == null) return false;
            lock (AsioLock)
            {
                EnsureDeviceStarted();
                if (!State) return AsioChannel.Pause(false);
                return true;
            }
        }

        protected override bool ChannelPause(int Channele)
        {
            if (AsioChannel == null) return false;
            return AsioChannel.Pause(State);
        }

        protected override bool ChannelStop(int Channel)
        {
            if (AsioChannel == null) return true;
            AsioChannel.Pause(true);
            return true;
        }

        public override void SetVolume(int volume)
        {
            Volume = volume;
            if (AsioChannel != null)
            {
                AsioChannel.Volume = volume / 100f;
                AsioChannel.VolumeMirror = AsioChannel.Volume;
            }
        }

        private void EnsureDeviceStarted()
        {
            BassAsio.BASS_ASIO_SetDevice(OutputDevice);
            if (!BassAsio.BASS_ASIO_IsStarted())
            {
                BassAsio.BASS_ASIO_Start(0, 0);
            }
        }

        private int[] ResolveValidHardwareChannels(int deviceIndex)
        {
            int maxOutputs = GetDeviceOutputChannelCount(deviceIndex);
            var valid = new List<int>();
            if (OutputChannels != null)
            {
                foreach (int ch in OutputChannels)
                {
                    if (ch >= 0 && ch < maxOutputs && !valid.Contains(ch))
                        valid.Add(ch);
                }
            }
            if (valid.Count == 0)
                valid.Add(0);
            return valid.ToArray();
        }

        public override void ConnectToSoundProtocol()
        {
            if (Channel == 0) return;

            lock (AsioLock)
            {
                if (AsioChannel != null)
                {
                    AsioChannel.Pause(true);
                    AsioChannel.Dispose();
                    AsioChannel = null;
                }

                if (!EnsureDeviceInitializedInternal(OutputDevice)) return;

                BassAsio.BASS_ASIO_SetDevice(OutputDevice);
                int[] validChannels = ResolveValidHardwareChannels(OutputDevice);

                // Если устройство уже запущено другим каналом/декой, останавливаем на время перенастройки каналов
                bool wasStarted = BassAsio.BASS_ASIO_IsStarted();
                if (wasStarted)
                {
                    BassAsio.BASS_ASIO_Stop();
                }

                AsioChannel = new BassAsioHandler(OutputDevice, validChannels[0], Channel);
                AsioChannel.UseInput = false;

                if (!BassAsio.BASS_ASIO_IsStarted())
                {
                    AsioChannel.Start(0, 0);
                }

                AsioChannel.Pause(true);

                for (int i = 1; i < validChannels.Length; i++)
                {
                    AsioChannel.SetMirror(validChannels[i]);
                }

                AsioChannel.Volume = Volume / 100f;
                AsioChannel.VolumeMirror = AsioChannel.Volume;
            }
        }

        public override int[] Levels()
        {
            int[] levels = new int[2] { 0, 0 };
            if (OutputChannels == null || OutputChannels.Length == 0) return levels;

            lock (AsioLock)
            {
                if (!_initializedAsioDevices.Contains(OutputDevice)) return levels;
                BassAsio.BASS_ASIO_SetDevice(OutputDevice);
                int maxOutputs = GetDeviceOutputChannelCount(OutputDevice);
                int ch = Math.Min(Math.Max(0, OutputChannels[0]), Math.Max(0, maxOutputs - 1));
                float rawLevel = BassAsio.BASS_ASIO_ChannelGetLevel(false, ch);
                if (rawLevel < 0) rawLevel = 0;
                int scaled = Convert.ToInt32(Math.Min(1f, rawLevel) * 32768);
                levels[0] = scaled;
                levels[1] = scaled;
                return levels;
            }
        }

        public override void Free()
        {
            lock (AsioLock)
            {
                if (AsioChannel != null)
                {
                    AsioChannel.Pause(true);
                    AsioChannel.Dispose();
                    AsioChannel = null;
                }
                FreeCurrentStream();

                foreach (int dev in _initializedAsioDevices)
                {
                    BassAsio.BASS_ASIO_SetDevice(dev);
                    BassAsio.BASS_ASIO_Stop();
                    BassAsio.BASS_ASIO_Free();
                }
                _initializedAsioDevices.Clear();

                if (_bassNoSoundInitialized)
                {
                    Bass.BASS_Free();
                    _bassNoSoundInitialized = false;
                }
            }
        }

        public override void SetBalance(int balance)
        {
            Balance = balance;
            IntToChannels(balance);
        }
    }
}
