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
        private static readonly Dictionary<int, int> _deviceOutputCountCache = new Dictionary<int, int>();
        private static readonly Dictionary<int, int> _deviceHandlerCounts = new Dictionary<int, int>();
        private static readonly List<HandlerBinding> _activeBindings = new List<HandlerBinding>();
        private static readonly HashSet<ASIO_Channel> _activeInstances = new HashSet<ASIO_Channel>();

        private sealed class HandlerBinding
        {
            public int Device;
            public int BaseChannel;
            public int StreamChannels;
            public int[] MirrorTargets;
            public int[] UsedChannels;
        }

        private sealed class ChannelPlan
        {
            public int BaseChannel;
            public int[] MirrorTargets;
            public int[] OccupiedChannels;
        }

        private BassAsioHandler AsioChannel;
        private HandlerBinding _binding;
        private int _OutputDevice = 0;

        public int[] OutputChannels;

        public int OutputDevice
        {
            get => _OutputDevice;
            set
            {
                int newDevice = value < 0 ? 0 : value;
                lock (AsioLock)
                {
                    if (_OutputDevice == newDevice) return;
                    // Безопасно отцепляем активный обработчик от старого устройства.
                    if (AsioChannel != null || Channel != 0)
                        Close();
                    _OutputDevice = newDevice;
                }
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
                    try
                    {
                        Bass.BASS_SetConfig(BASSConfig.BASS_CONFIG_UPDATEPERIOD, 0);
                        // Устройство 0 (No sound) является универсальным для декодирования потоков в ASIO
                        if (Bass.BASS_Init(0, preferredRate, BASSInit.BASS_DEVICE_DEFAULT, IntPtr.Zero) ||
                            Bass.BASS_ErrorGetCode() == BASSError.BASS_ERROR_ALREADY)
                        {
                            _bassNoSoundInitialized = true;
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine(ex);
                    }
                }

                try
                {
                    int deviceCount = BassAsio.BASS_ASIO_GetDeviceCount();
                    for (int dev = 0; dev < deviceCount; dev++)
                        EnsureDeviceInitializedInternal(dev);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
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
                    try
                    {
                        Bass.BASS_SetConfig(BASSConfig.BASS_CONFIG_UPDATEPERIOD, 0);
                        if (Bass.BASS_Init(0, BitRate, DeviceProperties, IntPtr.Zero) ||
                            Bass.BASS_ErrorGetCode() == BASSError.BASS_ERROR_ALREADY)
                        {
                            _bassNoSoundInitialized = true;
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine(ex);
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
                bool result = EnsureDeviceInitializedInternal(deviceIndex);
                if (result)
                {
                    try { BassAsio.BASS_ASIO_SetDevice(deviceIndex); }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
                }
                return result;
            }
        }

        private static bool EnsureDeviceInitializedInternal(int deviceIndex)
        {
            if (deviceIndex < 0) return false;

            if (_initializedAsioDevices.Contains(deviceIndex))
            {
                if (!_deviceOutputCountCache.ContainsKey(deviceIndex))
                    CacheOutputCountLocked(deviceIndex);
                return true;
            }

            bool initialized = false;
            try
            {
                initialized = BassAsio.BASS_ASIO_Init(deviceIndex, BASSASIOInit.BASS_ASIO_THREAD) ||
                    BassAsio.BASS_ASIO_ErrorGetCode() == BASSError.BASS_ERROR_ALREADY;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                initialized = false;
            }

            if (!initialized) return false;

            _initializedAsioDevices.Add(deviceIndex);
            CacheOutputCountLocked(deviceIndex);
            NegotiateSampleRate(deviceIndex);
            return true;
        }

        private static void NegotiateSampleRate(int deviceIndex)
        {
            int prevDevice = -1;
            try
            {
                prevDevice = BassAsio.BASS_ASIO_GetDevice();
                BassAsio.BASS_ASIO_SetDevice(deviceIndex);
                double currentRate = BassAsio.BASS_ASIO_GetRate();
                if (currentRate > 0 && BassAsio.BASS_ASIO_CheckRate(currentRate))
                    return;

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
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
            finally
            {
                if (prevDevice >= 0 && prevDevice != deviceIndex)
                {
                    try { BassAsio.BASS_ASIO_SetDevice(prevDevice); }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
                }
            }
        }

        private static void CacheOutputCountLocked(int deviceIndex)
        {
            int prevDevice = -1;
            try
            {
                prevDevice = BassAsio.BASS_ASIO_GetDevice();
                BassAsio.BASS_ASIO_SetDevice(deviceIndex);
                BASS_ASIO_INFO info = BassAsio.BASS_ASIO_GetInfo();
                if (info != null && info.outputs > 0)
                    _deviceOutputCountCache[deviceIndex] = info.outputs;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
            finally
            {
                if (prevDevice >= 0 && prevDevice != deviceIndex)
                {
                    try { BassAsio.BASS_ASIO_SetDevice(prevDevice); }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
                }
            }
        }

        /// <summary>
        /// Возвращает число выходных каналов устройства, не инициализируя его.
        /// Если устройство ещё не инициализировано, используется безопасное значение по умолчанию.
        /// </summary>
        public static int GetDeviceOutputChannelCount(int deviceIndex)
        {
            lock (AsioLock)
            {
                if (deviceIndex < 0) return 8;
                if (!_initializedAsioDevices.Contains(deviceIndex)) return 8;

                int cached;
                if (_deviceOutputCountCache.TryGetValue(deviceIndex, out cached) && cached > 0)
                    return cached;

                CacheOutputCountLocked(deviceIndex);
                if (_deviceOutputCountCache.TryGetValue(deviceIndex, out cached) && cached > 0)
                    return cached;
                return 8;
            }
        }

        private static int GetCachedOutputCountLocked(int deviceIndex)
        {
            int count;
            if (_deviceOutputCountCache.TryGetValue(deviceIndex, out count) && count > 0)
                return count;
            return 8;
        }

        private static int GetDeviceHandlerCountLocked(int deviceIndex)
        {
            int count;
            return _deviceHandlerCounts.TryGetValue(deviceIndex, out count) ? count : 0;
        }

        private static bool IsChannelRangeFreeLocked(int deviceIndex, int start, int count)
        {
            if (start < 0 || count <= 0) return false;
            int end = start + count;
            foreach (HandlerBinding b in _activeBindings)
            {
                if (b == null || b.Device != deviceIndex || b.UsedChannels == null) continue;
                foreach (int ch in b.UsedChannels)
                {
                    if (ch >= start && ch < end) return false;
                }
            }
            return true;
        }

        private static void AddBindingLocked(HandlerBinding binding)
        {
            _activeBindings.Add(binding);
            int count;
            _deviceHandlerCounts.TryGetValue(binding.Device, out count);
            _deviceHandlerCounts[binding.Device] = count + 1;
        }

        private static void RemoveBindingLocked(HandlerBinding binding)
        {
            if (binding == null) return;
            if (!_activeBindings.Remove(binding)) return;
            int count;
            if (_deviceHandlerCounts.TryGetValue(binding.Device, out count))
            {
                if (count <= 1) _deviceHandlerCounts.Remove(binding.Device);
                else _deviceHandlerCounts[binding.Device] = count - 1;
            }
        }

        private static int ChannelsToMask(int[] outputChannels)
        {
            uint mask = 0;
            if (outputChannels != null)
            {
                foreach (int channel in outputChannels)
                {
                    if (channel >= 0 && channel < 32)
                        mask |= 1u << channel;
                }
            }
            if (mask == 0) mask = 1u;
            return unchecked((int)mask);
        }

        private static int[] NormalizeChannels(int[] outputChannels)
        {
            List<int> channels = new List<int>();
            if (outputChannels != null)
            {
                foreach (int channel in outputChannels)
                {
                    if (channel < 0 || channel >= 32 || channels.Contains(channel)) continue;
                    channels.Add(channel);
                }
            }
            if (channels.Count == 0) channels.Add(0);
            return channels.ToArray();
        }

        public ASIO_Channel(int[] outputChannels, int volume = 100)
            : base(ChannelsToMask(outputChannels), volume)
        {
            OutputChannels = NormalizeChannels(outputChannels);
            AudioChannel = BASSFlag.BASS_STREAM_DECODE;
            lock (AsioLock) { _activeInstances.Add(this); }
        }

        public ASIO_Channel(int OutputChannel, int volume = 100) : base(OutputChannel, volume)
        {
            IntToChannels(OutputChannel);
            if (OutputChannels == null || OutputChannels.Length == 0)
                OutputChannels = new int[1] { 0 };
            AudioChannel = BASSFlag.BASS_STREAM_DECODE;
            lock (AsioLock) { _activeInstances.Add(this); }
        }

        private void IntToChannels(int OutputChannel)
        {
            List<int> OC = new List<int>();
            uint mask = unchecked((uint)OutputChannel);
            for (int i = 0; i < 32; i++)
            {
                if ((mask & (1u << i)) != 0)
                    OC.Add(i);
            }
            if (OC.Count == 0) OC.Add(0);
            OutputChannels = OC.ToArray();
        }

        protected override long GetPosition()
        {
            if (Channel == 0) return 0;
            try { return Bass.BASS_ChannelGetPosition(Channel); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); return 0; }
        }

        protected override void SetPosition(long NewPosition)
        {
            if (Channel == 0) return;
            try { Bass.BASS_ChannelSetPosition(Channel, NewPosition); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
        }

        protected override bool SetDevice(int device)
        {
            try { return Bass.BASS_SetDevice(device >= 0 ? device : 0); }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                return false;
            }
        }

        protected override long GetLength()
        {
            if (Channel == 0) return 0;
            try
            {
                long length = Bass.BASS_ChannelGetLength(Channel);
                return length > 0 ? length : 0;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                return 0;
            }
        }

        protected override bool ChannelPlay(int Channel, bool repeate)
        {
            lock (AsioLock)
            {
                if (AsioChannel == null) return false;
                try
                {
                    int device = _binding != null ? _binding.Device : _OutputDevice;
                    BassAsio.BASS_ASIO_SetDevice(device);
                    if (!BassAsio.BASS_ASIO_IsStarted())
                    {
                        if (!BassAsio.BASS_ASIO_Start(0, 0)) return false;
                    }
                    if (!State) return AsioChannel.Pause(false);
                    return true;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
                    return false;
                }
            }
        }

        protected override bool ChannelPause(int Channele)
        {
            lock (AsioLock)
            {
                if (AsioChannel == null) return false;
                try { return AsioChannel.Pause(true); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); return false; }
            }
        }

        protected override bool ChannelStop(int Channel)
        {
            lock (AsioLock)
            {
                if (AsioChannel == null) return true;
                try { AsioChannel.Pause(true); return true; }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); return false; }
            }
        }

        public override void SetVolume(int volume)
        {
            lock (AsioLock)
            {
                Volume = ClampVolume(volume);
                if (AsioChannel == null) return;
                try
                {
                    float v = Volume / 100f;
                    AsioChannel.Volume = v;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
                }
            }
        }

        /// <summary>
        /// Строит план каналов: первый выбранный канал — основной (занимает streamChannels
        /// последовательных каналов), остальные выбранные — начала зеркал (каждое также
        /// занимает streamChannels последовательных каналов).
        /// </summary>
        private ChannelPlan BuildChannelPlanLocked(int deviceIndex, int streamChannels, int maxOutputs)
        {
            List<int> candidates = new List<int>();
            if (OutputChannels != null)
            {
                foreach (int ch in OutputChannels)
                {
                    if (ch >= 0 && ch < maxOutputs && !candidates.Contains(ch))
                        candidates.Add(ch);
                }
            }

            int baseChannel = -1;
            foreach (int ch in candidates)
            {
                if (ch + streamChannels <= maxOutputs &&
                    IsChannelRangeFreeLocked(deviceIndex, ch, streamChannels))
                {
                    baseChannel = ch;
                    break;
                }
            }
            if (baseChannel < 0)
            {
                for (int ch = 0; ch + streamChannels <= maxOutputs; ch++)
                {
                    if (IsChannelRangeFreeLocked(deviceIndex, ch, streamChannels))
                    {
                        baseChannel = ch;
                        break;
                    }
                }
            }
            if (baseChannel < 0) return null;

            HashSet<int> occupied = new HashSet<int>();
            for (int i = 0; i < streamChannels; i++)
                occupied.Add(baseChannel + i);

            List<int> mirrors = new List<int>();
            foreach (int ch in candidates)
            {
                if (ch < 0 || ch >= maxOutputs) continue;
                if (occupied.Contains(ch)) continue;
                if (ch + streamChannels > maxOutputs) continue;

                bool overlap = false;
                for (int i = 0; i < streamChannels; i++)
                {
                    if (occupied.Contains(ch + i)) { overlap = true; break; }
                }
                if (overlap) continue;
                if (!IsChannelRangeFreeLocked(deviceIndex, ch, streamChannels)) continue;

                mirrors.Add(ch);
                for (int i = 0; i < streamChannels; i++)
                    occupied.Add(ch + i);
            }

            ChannelPlan plan = new ChannelPlan();
            plan.BaseChannel = baseChannel;
            plan.MirrorTargets = mirrors.ToArray();
            int[] used = new int[occupied.Count];
            occupied.CopyTo(used);
            Array.Sort(used);
            plan.OccupiedChannels = used;
            return plan;
        }

        private static void RestoreDeviceStartLocked(int deviceIndex, bool shouldRun)
        {
            if (!shouldRun) return;
            try
            {
                BassAsio.BASS_ASIO_SetDevice(deviceIndex);
                if (!BassAsio.BASS_ASIO_IsStarted())
                    BassAsio.BASS_ASIO_Start(0, 0);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private static void DisableOutputChannelLocked(int channel)
        {
            try { BassAsio.BASS_ASIO_ChannelEnable(false, channel, null, IntPtr.Zero); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
            try
            {
                const BASSASIOReset resetFlags =
                    BASSASIOReset.BASS_ASIO_RESET_ENABLE |
                    BASSASIOReset.BASS_ASIO_RESET_FORMAT |
                    BASSASIOReset.BASS_ASIO_RESET_RATE |
                    BASSASIOReset.BASS_ASIO_RESET_VOLUME;
                BassAsio.BASS_ASIO_ChannelReset(false, channel, resetFlags);
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
        }

        /// <summary>
        /// Включает группу зеркал вручную: BassAsioHandler поддерживает только одну
        /// группу зеркал, поэтому дополнительные группы настраиваются напрямую.
        /// Устройство должно быть остановлено.
        /// </summary>
        private static bool EnableMirrorGroupLocked(int baseChannel, int target, int streamChannels)
        {
            if (baseChannel < 0 || target < 0 || streamChannels <= 0) return false;

            for (int i = 0; i < streamChannels; i++)
            {
                try
                {
                    if (BassAsio.BASS_ASIO_ChannelIsActive(false, target + i) !=
                        BASSASIOActive.BASS_ASIO_ACTIVE_DISABLED)
                    {
                        return false;
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
                    return false;
                }
            }

            List<int> enabled = new List<int>();
            bool ok = true;
            for (int i = 0; i < streamChannels; i++)
            {
                int targetChannel = target + i;
                bool mirrored = false;
                try
                {
                    mirrored = BassAsio.BASS_ASIO_ChannelEnableMirror(
                        targetChannel, false, baseChannel + i);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
                }
                if (!mirrored)
                {
                    ok = false;
                    break;
                }
                enabled.Add(targetChannel);
                try { BassAsio.BASS_ASIO_ChannelSetVolume(false, targetChannel, 1.0f); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
            }

            if (!ok)
            {
                foreach (int channel in enabled)
                    DisableOutputChannelLocked(channel);
                return false;
            }
            return true;
        }

        private static void DisableMirrorGroupsLocked(int deviceIndex, int[] targets, int streamChannels)
        {
            if (targets == null || targets.Length == 0 || streamChannels <= 0) return;
            try { BassAsio.BASS_ASIO_SetDevice(deviceIndex); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }

            foreach (int target in targets)
            {
                if (target < 0) continue;
                for (int i = 0; i < streamChannels; i++)
                    DisableOutputChannelLocked(target + i);
            }
        }

        /// <summary>
        /// Освобождает обработчик и поток BASS, которым владеет обработчик.
        /// Устройство останавливается только для безопасной перенастройки каналов
        /// и перезапускается, если на нём остались другие обработчики.
        /// </summary>
        private void ReleaseHandlerLocked()
        {
            BassAsioHandler handler = AsioChannel;
            if (handler == null) return;

            HandlerBinding binding = _binding;
            int device = binding != null ? binding.Device : _OutputDevice;
            bool deviceWasStarted = false;

            try
            {
                BassAsio.BASS_ASIO_SetDevice(device);
                deviceWasStarted = BassAsio.BASS_ASIO_IsStarted();
                if (deviceWasStarted)
                    BassAsio.BASS_ASIO_Stop();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }

            AsioChannel = null;
            _binding = null;
            if (binding != null)
                RemoveBindingLocked(binding);

            if (binding != null)
                DisableMirrorGroupsLocked(device, binding.MirrorTargets, binding.StreamChannels);

            try { handler.Dispose(); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }

            // BassAsioHandler.Dispose уже освободил поток BASS, поэтому обнуляем Channel,
            // чтобы FreeCurrentStream не освободил его повторно.
            Channel = 0;
            State = false;
            try { FreeCurrentStream(); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }

            int remaining = GetDeviceHandlerCountLocked(device);
            if (deviceWasStarted && remaining > 0)
                RestoreDeviceStartLocked(device, true);
        }

        private bool ConnectToSoundProtocolLocked()
        {
            if (Channel == 0) return false;
            bool wasPlaying = State;

            if (AsioChannel != null)
            {
                // Старый обработчик владеет текущим потоком; освобождаем его
                // и пересоздаём поток из сохранённого источника.
                ReleaseHandlerLocked();
                if (!ReopenCurrentSource())
                {
                    Close();
                    return false;
                }
            }

            int device = _OutputDevice;
            if (!EnsureDeviceInitializedInternal(device))
            {
                Close();
                return false;
            }

            BASS_CHANNELINFO streamInfo = null;
            try { streamInfo = Bass.BASS_ChannelGetInfo(Channel); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
            if (streamInfo == null || streamInfo.chans <= 0)
            {
                Close();
                return false;
            }

            int streamChannels = streamInfo.chans;
            int maxOutputs = GetCachedOutputCountLocked(device);
            if (maxOutputs <= 0) maxOutputs = 8;
            if (streamChannels > maxOutputs)
            {
                Close();
                return false;
            }

            bool wasStartedBefore = false;
            BassAsioHandler handler = null;
            HandlerBinding binding = null;
            List<int> appliedMirrors = new List<int>();

            try
            {
                BassAsio.BASS_ASIO_SetDevice(device);
                wasStartedBefore = BassAsio.BASS_ASIO_IsStarted();
                if (wasStartedBefore)
                    BassAsio.BASS_ASIO_Stop();

                ChannelPlan plan = BuildChannelPlanLocked(device, streamChannels, maxOutputs);
                if (plan == null)
                {
                    RestoreDeviceStartLocked(device, wasStartedBefore);
                    Close();
                    return false;
                }

                try
                {
                    handler = new BassAsioHandler(device, plan.BaseChannel, Channel);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
                    handler = null;
                }

                if (handler == null)
                {
                    RestoreDeviceStartLocked(device, wasStartedBefore);
                    Close();
                    return false;
                }

                try { handler.UseInput = false; }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }

                // Конструктор BassAsioHandler сам запускает устройство.
                // Для настройки зеркал устройство должно быть остановлено.
                BassAsio.BASS_ASIO_SetDevice(device);
                if (BassAsio.BASS_ASIO_IsStarted())
                    BassAsio.BASS_ASIO_Stop();

                int[] mirrorTargets = plan.MirrorTargets ?? new int[0];
                foreach (int mirror in mirrorTargets)
                {
                    try
                    {
                        if (EnableMirrorGroupLocked(plan.BaseChannel, mirror, streamChannels))
                            appliedMirrors.Add(mirror);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine(ex);
                    }
                }

                float volume = ClampVolume(Volume) / 100f;
                handler.Volume = volume;

                handler.Pause(true);

                binding = new HandlerBinding();
                binding.Device = device;
                binding.BaseChannel = plan.BaseChannel;
                binding.StreamChannels = streamChannels;
                binding.MirrorTargets = appliedMirrors.ToArray();
                List<int> used = new List<int>();
                for (int i = 0; i < streamChannels; i++)
                    used.Add(plan.BaseChannel + i);
                foreach (int mirror in appliedMirrors)
                {
                    for (int i = 0; i < streamChannels; i++)
                        used.Add(mirror + i);
                }
                binding.UsedChannels = used.ToArray();

                // Запускаем устройство только если оно уже работало до перенастройки.
                // Новый обработчик сам запустит устройство при первом Play.
                if (wasStartedBefore)
                {
                    BassAsio.BASS_ASIO_SetDevice(device);
                    if (!BassAsio.BASS_ASIO_IsStarted())
                    {
                        if (!BassAsio.BASS_ASIO_Start(0, 0))
                        {
                            throw new InvalidOperationException("Не удалось запустить ASIO устройство.");
                        }
                    }
                }

                AsioChannel = handler;
                _binding = binding;
                AddBindingLocked(binding);

                if (wasPlaying)
                {
                    bool ok = ChannelPlay(Channel, false);
                    State = ok;
                }
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                try
                {
                    BassAsio.BASS_ASIO_SetDevice(device);
                    if (BassAsio.BASS_ASIO_IsStarted())
                        BassAsio.BASS_ASIO_Stop();
                }
                catch (Exception stopEx) { System.Diagnostics.Debug.WriteLine(stopEx); }

                AsioChannel = null;
                _binding = null;
                RemoveBindingLocked(binding);
                if (handler != null)
                {
                    DisableMirrorGroupsLocked(device, appliedMirrors.ToArray(), streamChannels);
                    try { handler.Dispose(); }
                    catch (Exception disposeEx) { System.Diagnostics.Debug.WriteLine(disposeEx); }
                    // Dispose обработчика освобождает поток BASS.
                    Channel = 0;
                    State = false;
                    try { FreeCurrentStream(); }
                    catch (Exception freeEx) { System.Diagnostics.Debug.WriteLine(freeEx); }
                }

                RestoreDeviceStartLocked(device, wasStartedBefore);
                Close();
                return false;
            }
        }

        public override void ConnectToSoundProtocol()
        {
            lock (AsioLock)
            {
                ConnectToSoundProtocolLocked();
            }
        }

        public override int[] Levels()
        {
            int[] levels = new int[2] { 0, 0 };
            lock (AsioLock)
            {
                if (_binding == null || AsioChannel == null) return levels;

                int prevDevice = -1;
                try
                {
                    prevDevice = BassAsio.BASS_ASIO_GetDevice();
                    BassAsio.BASS_ASIO_SetDevice(_binding.Device);

                    int ch0 = _binding.BaseChannel;
                    int ch1 = _binding.StreamChannels >= 2 ? ch0 + 1 : ch0;

                    float left = BassAsio.BASS_ASIO_ChannelGetLevel(false, ch0);
                    float right = BassAsio.BASS_ASIO_ChannelGetLevel(false, ch1);
                    if (left < 0f) left = 0f;
                    if (right < 0f) right = 0f;
                    if (left > 1f) left = 1f;
                    if (right > 1f) right = 1f;

                    levels[0] = (int)Math.Round(left * 32768f);
                    levels[1] = (int)Math.Round(right * 32768f);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
                }
                finally
                {
                    if (prevDevice >= 0)
                    {
                        try { BassAsio.BASS_ASIO_SetDevice(prevDevice); }
                        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
                    }
                }
            }
            return levels;
        }

        public override void Close()
        {
            lock (AsioLock)
            {
                ReleaseHandlerLocked();
                base.Close();
            }
        }

        public override void Free()
        {
            lock (AsioLock)
            {
                Close();
                _activeInstances.Remove(this);
            }
        }

        /// <summary>
        /// Освобождает все инициализированные ASIO устройства и BASS No-Sound декодер.
        /// Вызывается один раз при завершении работы приложения.
        /// </summary>
        public static void FreeAll()
        {
            lock (AsioLock)
            {
                ASIO_Channel[] instances = new ASIO_Channel[_activeInstances.Count];
                _activeInstances.CopyTo(instances);
                foreach (ASIO_Channel instance in instances)
                {
                    try { instance.Close(); }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
                }
                _activeInstances.Clear();
                _activeBindings.Clear();
                _deviceHandlerCounts.Clear();

                int[] devices = new int[_initializedAsioDevices.Count];
                _initializedAsioDevices.CopyTo(devices);
                _initializedAsioDevices.Clear();
                _deviceOutputCountCache.Clear();

                foreach (int dev in devices)
                {
                    try
                    {
                        BassAsio.BASS_ASIO_SetDevice(dev);
                        BassAsio.BASS_ASIO_Stop();
                        BassAsio.BASS_ASIO_Free();
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine(ex);
                    }
                }

                if (_bassNoSoundInitialized)
                {
                    try
                    {
                        Bass.BASS_SetDevice(0);
                        Bass.BASS_Free();
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine(ex);
                    }
                    _bassNoSoundInitialized = false;
                }
            }
        }

        public override void SetBalance(int balance)
        {
            lock (AsioLock)
            {
                Balance = balance;
                IntToChannels(balance);

                if (AsioChannel == null || Channel == 0) return;

                bool wasPlaying = State;
                long savedLen = Length;
                long savedBytes = 0;
                try { savedBytes = GetPosition(); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }

                // Безопасная перенастройка активного обработчика:
                // освобождаем старый, пересоздаём поток из того же источника в памяти,
                // подключаем новый обработчик с новыми каналами и восстанавливаем позицию.
                ReleaseHandlerLocked();
                if (!ReopenCurrentSource())
                {
                    Close();
                    return;
                }
                if (!ConnectToSoundProtocolLocked())
                {
                    Close();
                    return;
                }

                if (savedLen > 0 && savedBytes > 0 && Length > 0)
                {
                    long scaled = (long)((double)savedBytes * Length / savedLen);
                    if (scaled < 0) scaled = 0;
                    if (scaled >= Length) scaled = Length - 1;
                    if (scaled > 0)
                    {
                        try { SetPosition(scaled); }
                        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
                    }
                }

                if (wasPlaying)
                {
                    try
                    {
                        bool ok = ChannelPlay(Channel, false);
                        State = ok;
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine(ex);
                        State = false;
                    }
                }
            }
        }
    }
}
