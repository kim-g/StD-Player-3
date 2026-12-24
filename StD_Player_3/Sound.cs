using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Un4seen.Bass;

namespace Sound
{
    public abstract class SoundBase
    {
        public int Channel { get; protected set; } = 0;
        public int Balance { get; protected set; } = 0;
        public int Volume { get; protected set; } = 100;
        protected bool Repeate = false;
        public bool State { get; protected set; } = false;
        protected long Length = 0;
        protected System.Windows.Threading.DispatcherTimer timer;
        public event EventHandler AutoStop;
        public event EventHandler OnStop;
        public event EventHandler OnPause;
        public event EventHandler OnPlay;
        protected int _SoundCard;
        protected long LastPos;
        protected BASSFlag AudioChannel = BASSFlag.BASS_SPEAKER_FRONT;
        private GCHandle _hGCFile;
        private string _sourceFileName;
        private byte[] _sourceBytes;

        /// <summary>
        /// Получение текущей позиции.
        /// <returns></returns>
        protected abstract long GetPosition();

        /// <summary>
        /// Задание новой позиции.
        /// </summary>
        /// <param name="Chanel">Канал</param>
        /// <param name="NewPosition">Новоя позиция</param>
        protected abstract void SetPosition(long NewPosition);

        /// <summary>
        /// Установка устройства для воспроизведения
        /// </summary>
        /// <param name="device">Номер устройства</param>
        /// <returns></returns>
        protected abstract bool SetDevice(int device);

        /// <summary>
        /// Выдаёт длину трека
        /// </summary>
        /// <returns></returns>
        protected abstract long GetLength();

        /// <summary>
        /// Выполнение функции Play библиотеки BASS
        /// </summary>
        /// <returns></returns>
        protected abstract bool ChannelPlay(int Channel, bool repeate);

        /// <summary>
        /// Выполнение функции Pause библиотеки BASS
        /// </summary>
        /// <returns></returns>
        protected abstract bool ChannelPause(int Channel);

        /// <summary>
        /// Выполнение функции Stop библиотеки BASS
        /// </summary>
        /// <returns></returns>
        protected abstract bool ChannelStop(int Channel);

        /// <summary>
        /// Задаёт громкость в процентах
        /// </summary>
        /// <param name="volume">Громкость</param>
        public abstract void SetVolume(int volume);

        /// <summary>
        /// Добавляет канал в протокол воспроизведения, если это требуется.
        /// </summary>
        public abstract void ConnectToSoundProtocol();

        /// <summary>
        /// Определяет уровень громкости
        /// </summary>
        /// <returns></returns>
        public abstract int[] Levels();

        /// <summary>
        /// Освобождение всех ресурсов и остановка воспроизведения
        /// </summary>
        public abstract void Free();

        /// <summary>
        /// Установка баланса
        /// </summary>
        /// <param name="balance"></param>
        public abstract void SetBalance(int balance);

        /// <summary>
        /// Определяет позицию трека в промилле (десятые процента)
        /// </summary>
        public int Position
        {
            get
            {
                if (Channel == 0 || Length <= 0) return 0;
                long pos;
                try
                {
                    pos = GetPosition();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
                    return 0;
                }
                if (pos <= 0) return 0;
                if (pos >= Length) return 1000;
                return Convert.ToInt32(Math.Round(pos * 1000.0 / Length));
            }

            set
            {
                if (Channel == 0 || Length <= 0) return;
                int Pos = value;
                if (Pos < 0) Pos = 0;
                if (Pos > 1000) Pos = 1000;

                try
                {
                    SetPosition((long)Pos * Length / 1000);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
                }
            }
        }

        public int SoundCard
        {
            get { return _SoundCard; }
            set
            {
                _SoundCard = value;
                SetDevice(_SoundCard);
            }
        }

        public SoundBase(int balance = 0, int volume = 100)
        {
            Balance = balance;
            Volume = ClampVolume(volume);

            timer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Normal);
            timer.Tick += new EventHandler(timerTick);
            timer.Interval = new TimeSpan(0, 0, 0, 0, 50);
            timer.Start();
        }

        protected static int ClampVolume(int volume)
        {
            if (volume < 0) return 0;
            if (volume > 100) return 100;
            return volume;
        }

        /// <summary>
        /// Событие для определения остановки по достижении финала
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void timerTick(object sender, EventArgs e)
        {
            if (!State || Channel == 0 || Length <= 0) return;

            try
            {
                long Pos = GetPosition();
                if (Pos < 0) return;
                if (Pos >= Length)
                {
                    State = false;
                    Stop();
                    OnAutoStop(new EventArgs());
                }
                LastPos = Pos;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Событие остановки по окончанию.
        /// </summary>
        /// <param name="e"></param>
        protected virtual void OnAutoStop(EventArgs e)
        {
            AutoStop?.Invoke(this, e);
        }

        /// <summary>
        /// Закрывает текущий поток и освобождает закреплённый буфер в памяти.
        /// </summary>
        public virtual void Close()
        {
            State = false;
            LastPos = 0;
            Repeate = false;
            Length = 0;
            FreeCurrentStream();
            _sourceFileName = null;
            _sourceBytes = null;
        }

        /// <summary>
        /// Создаёт декодирующий поток из файла.
        /// </summary>
        private bool CreateStreamFromFile(string FileName, bool repeate)
        {
            if (string.IsNullOrWhiteSpace(FileName) || !File.Exists(FileName)) return false;
            BASSFlag Loop = repeate
                ? BASSFlag.BASS_MUSIC_LOOP
                : BASSFlag.BASS_DEFAULT;
            Channel = Bass.BASS_StreamCreateFile(FileName, 0, 0,
                BASSFlag.BASS_SAMPLE_FLOAT | Loop | AudioChannel);
            return Channel != 0;
        }

        /// <summary>
        /// Создаёт декодирующий поток из массива байтов, закреплённого в памяти.
        /// </summary>
        private bool CreateStreamFromBytes(byte[] ByteStream, bool repeate)
        {
            if (ByteStream == null || ByteStream.Length == 0) return false;
            BASSFlag Loop = repeate
                ? BASSFlag.BASS_MUSIC_LOOP
                : BASSFlag.BASS_DEFAULT;

            try
            {
                _hGCFile = GCHandle.Alloc(ByteStream, GCHandleType.Pinned);
                Channel = Bass.BASS_StreamCreateFile(_hGCFile.AddrOfPinnedObject(),
                                  0L, ByteStream.Length, BASSFlag.BASS_SAMPLE_FLOAT | Loop | AudioChannel);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                Channel = 0;
            }

            if (Channel == 0)
            {
                if (_hGCFile.IsAllocated)
                {
                    try { _hGCFile.Free(); } catch { }
                }
                return false;
            }
            return true;
        }

        /// <summary>
        /// Пересоздаёт поток из ранее открытого источника (файла или буфера в памяти).
        /// Используется для безопасной перенастройки ASIO без потери трека.
        /// </summary>
        protected bool ReopenCurrentSource()
        {
            FreeCurrentStream();
            bool created = false;
            if (_sourceBytes != null && _sourceBytes.Length > 0)
                created = CreateStreamFromBytes(_sourceBytes, Repeate);
            else if (!string.IsNullOrWhiteSpace(_sourceFileName))
                created = CreateStreamFromFile(_sourceFileName, Repeate);
            if (!created) return false;

            SetOpenParameters();
            return Channel != 0;
        }

        /// <summary>
        /// Открыть файл для проигрывания из файла.
        /// </summary>
        /// <param name="FileName">Имя файла для открытия</param>
        /// <param name="repeate">Повторять ли звук после окончания</param>
        public void Open(string FileName, bool repeate = false)
        {
            Close();
            if (string.IsNullOrWhiteSpace(FileName) || !File.Exists(FileName)) return;

            SetDevice(SoundCard);
            Repeate = repeate;
            if (!CreateStreamFromFile(FileName, repeate)) return;
            _sourceFileName = FileName;
            _sourceBytes = null;
            SetOpenParameters();

            ConnectToSoundProtocol();
        }

        /// <summary>
        /// Настройка параметров при открытии
        /// </summary>
        private void SetOpenParameters()
        {
            if (Channel == 0) return;
            State = false;
            LastPos = 0;
            Bass.BASS_ChannelSetAttribute(Channel, BASSAttribute.BASS_ATTRIB_VOL, ClampVolume(Volume) / 100f);
            SetBalance(Balance);
            Length = GetLength();
            if (Length < 0) Length = 0;
        }

        /// <summary>
        /// Освобождает текущий поток и закрепленный буфер в памяти
        /// </summary>
        protected void FreeCurrentStream()
        {
            int oldChannel = Channel;
            Channel = 0;
            try
            {
                if (oldChannel != 0)
                    Bass.BASS_StreamFree(oldChannel);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
            finally
            {
                if (_hGCFile.IsAllocated)
                {
                    try { _hGCFile.Free(); } catch { }
                }
                Length = 0;
                LastPos = 0;
            }
        }

        /// <summary>
        /// Открыть файл для проигрывания из потока.
        /// </summary>
        /// <param name="FileStream">Поток</param>
        /// <param name="repeate">Повторять ли звук после окончания</param>
        public void Open(Stream FileStream, bool repeate = false)
        {
            Close();
            if (FileStream == null) return;

            try
            {
                MemoryStream ms = FileStream as MemoryStream;
                if (ms != null)
                {
                    ArraySegment<byte> seg;
                    if (ms.TryGetBuffer(out seg) && seg.Array != null &&
                        seg.Offset == 0 && seg.Count == ms.Length && seg.Array.Length == ms.Length)
                    {
                        Open(seg.Array, repeate);
                        return;
                    }
                    Open(ms.ToArray(), repeate);
                    return;
                }

                using (MemoryStream buffer = new MemoryStream())
                {
                    if (FileStream.CanSeek) FileStream.Position = 0;
                    FileStream.CopyTo(buffer);
                    Open(buffer.ToArray(), repeate);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        /// <summary>
        /// Открыть файл для проигрывания из массива байтов (byte[]).
        /// </summary>
        /// <param name="ByteStream">массива байтов</param>
        /// <param name="repeate">Повторять ли звук после окончания</param>
        public void Open(byte[] ByteStream, bool repeate = false)
        {
            Close();
            if (ByteStream == null || ByteStream.Length == 0) return;
            SetDevice(SoundCard);
            Repeate = repeate;
            if (!CreateStreamFromBytes(ByteStream, repeate)) return;
            _sourceBytes = ByteStream;
            _sourceFileName = null;
            SetOpenParameters();
            ConnectToSoundProtocol();
        }

        /// <summary>
        /// Запуск воспроизведения
        /// </summary>
        public void Play()
        {
            if (Channel == 0) return;
            bool ok = false;
            try
            {
                ok = ChannelPlay(Channel, false);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
            if (!ok) return;
            State = true;
            DoOnPlay(null);
        }

        protected virtual void DoOnPlay(object InObject)
        {
            OnPlay?.Invoke(this, new EventArgs());
        }

        public void Pause()
        {
            if (Channel == 0) return;

            try
            {
                if (State)
                {
                    if (!ChannelPause(Channel)) return;
                    State = false;
                    DoOnPause(null);
                }
                else
                {
                    if (!ChannelPlay(Channel, false)) return;
                    State = true;
                    DoOnPlay(null);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        protected virtual void DoOnPause(object InObject)
        {
            OnPause?.Invoke(this, new EventArgs());
        }

        public void Stop()
        {
            if (Channel != 0)
            {
                try { ChannelStop(Channel); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
            }
            State = false;
            if (Channel != 0)
            {
                try { SetPosition(0); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
            }
            DoOnStop(null);
        }

        protected virtual void DoOnStop(object InObject)
        {
            OnStop?.Invoke(this, new EventArgs());
        }

        private static string FormatSeconds(double seconds, bool roundToNearest)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
                return "--:--";

            long totalSeconds = roundToNearest
                ? (long)Math.Round(seconds)
                : (long)Math.Floor(seconds);
            if (totalSeconds < 0) totalSeconds = 0;

            long minutes = totalSeconds / 60;
            long secs = totalSeconds % 60;
            return minutes.ToString("D2") + ":" + secs.ToString("D2");
        }

        /// <summary>
        /// Возвращает текщее время трека в формате MM:SS или "--:--", если трек не загружен
        /// </summary>
        /// <returns></returns>
        public string PositionTime()
        {
            if (Channel == 0) return "--:--";
            try
            {
                double PosSeconds = Bass.BASS_ChannelBytes2Seconds(Channel, GetPosition());
                return FormatSeconds(PosSeconds, false);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                return "--:--";
            }
        }

        /// <summary>
        /// Возвращает время трека в формате MM:SS или "--:--", если трек не загружен
        /// </summary>
        /// <param name="position">Время в промилле (десятые процента)</param>
        public string PositionTime(int position)
        {
            if (Channel == 0 || Length <= 0) return "--:--";
            if (position < 0) position = 0;
            if (position > 1000) position = 1000;
            try
            {
                double PosSeconds = Bass.BASS_ChannelBytes2Seconds(Channel,
                    (long)position * Length / 1000);
                return FormatSeconds(PosSeconds, false);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                return "--:--";
            }
        }

        /// <summary>
        /// Возвращает длину трека в формате MM:SS или "--:--", если трек не загружен
        /// </summary>
        /// <returns></returns>
        public string LengthTime()
        {
            if (Channel == 0 || Length <= 0) return "--:--";
            try
            {
                double PosSeconds = Bass.BASS_ChannelBytes2Seconds(Channel, Length);
                return FormatSeconds(PosSeconds, true);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                return "--:--";
            }
        }

        /// <summary>
        /// Выдаёт номер канала
        /// </summary>
        /// <returns></returns>
        public int GetChannel()
        {
            return Channel;
        }
    }
}
