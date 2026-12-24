using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Un4seen.Bass;
using Un4seen.BassAsio;
using SQLite;

namespace StD_Player_3
{
    /// <summary>
    /// Логика взаимодействия для MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private Desk[] Channels;
        private DispatcherTimer timer;
        private DispatcherTimer LevelsTimer;
        private DispatcherTimer TimeTimer;
        private bool Loading = true;
        private bool _loadInProgress = false;
        private bool _audioShutdownDone = false;
        public SQLiteConfig Config = new SQLiteConfig("Config.db");
        protected double Scale;
        public static LinearGradientBrush LevelsO;
        public static LinearGradientBrush LevelsI;
        public static int UpdateTime = 50;
        private SoundType ST;

        /// <summary>
        /// Количество дек
        /// </summary>
        private byte DeskCount
        {
            get
            {
                if (Channels == null) return 1;
                if (Channels.Length > 2 && Channels[2] != null && Channels[2].TracksCount > 0)
                    return 3;
                if (Channels.Length > 1 && Channels[1] != null && Channels[1].TracksCount > 0)
                    return 2;
                return 1;
            }
        }

        protected string Theme
        {
            get => Config.GetConfigValue("Theme");
            set => Config.SetConfigValue("Theme", value);
        }

        public MainWindow()
        {
            Application.Current.Resources.MergedDictionaries.Clear();
            if (string.IsNullOrEmpty(Theme))
                Theme = "light";
            Application.Current.Resources.MergedDictionaries.Add(
                new ResourceDictionary() { Source = new Uri($"pack://application:,,,/{Theme}.xaml") });

            InitializeComponent();
            // Настройка цветов
            Left = 0;
            Top = 0;
            Width = SystemParameters.WorkArea.Width;
            Height = SystemParameters.WorkArea.Height;

            timer = new DispatcherTimer(DispatcherPriority.Normal);
            timer.Tick += new EventHandler(timerTick);
            timer.Interval = new TimeSpan(0, 0, 0, 0, UpdateTime);
            timer.Start();

            LevelsTimer = new DispatcherTimer(DispatcherPriority.Normal);
            LevelsTimer.Tick += new EventHandler(LevelsTimerTick);
            LevelsTimer.Interval = new TimeSpan(0, 0, 0, 0, 5);
            LevelsTimer.Start();

            TimeTimer = new DispatcherTimer(DispatcherPriority.Normal);
            TimeTimer.Tick += new EventHandler(TimeTimerTick);
            TimeTimer.Interval = new TimeSpan(0, 0, 0, 0, 500);
            TimeTimer.Start();

            Scale = (Height - 1) / 984.0;
        }

        private void LevelsTimerTick(object sender, EventArgs e)
        {
            if (Channels == null) return;
            foreach (Desk Channel in Channels)
                Channel?.SetLevels();
        }

        /// <summary>
        /// Масштабирование значения
        /// </summary>
        private int ScaleTo(int Value)
        {
            return Convert.ToInt32(Value * Scale);
        }

        /// <summary>
        /// Масштабирование значения
        /// </summary>
        private double ScaleTo(double Value)
        {
            if (double.IsNaN(Value))
                return double.NaN;
            return Value * Scale;
        }

        private async Task LoadMusicAsync(string MusicDBFileName)
        {
            if (_loadInProgress) return;

            if (string.IsNullOrWhiteSpace(MusicDBFileName))
            {
                Loading = false;
                UpdateDeskLayout();
                return;
            }

            string musicDir = OpenSpectacle.ResolveMusicDirectory(Config.GetConfigValue("MusicDir"));
            string dbPath;
            try
            {
                dbPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(
                    musicDir,
                    System.IO.Path.ChangeExtension(MusicDBFileName, ".sdb")));
            }
            catch (Exception ex)
            {
                Loading = false;
                SpNameLabel.Content = "Ошибка загрузки спектакля";
                MessageBox.Show(this, "Некорректный путь к файлу спектакля:\n" + ex.Message,
                    "Ошибка загрузки", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (!File.Exists(dbPath))
            {
                Loading = false;
                SpNameLabel.Content = "Файл спектакля не найден";
                MessageBox.Show(this, "Файл спектакля не найден:\n" + dbPath,
                    "Ошибка загрузки", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            _loadInProgress = true;
            Loading = true;

            // Оверлей создаётся синхронно до начала любой блокирующей работы
            Grid LoadGrid = new Grid();
            Panel.SetZIndex(LoadGrid, 999);
            LoadGrid.Background = Brushes.Transparent;
            Rectangle LoadRect = new Rectangle() { Margin = new Thickness(0) };
            LoadRect.SetResourceReference(Rectangle.FillProperty, "LoadingBackground");
            LoadGrid.Children.Add(LoadRect);

            StackPanel LoadPanel = new StackPanel()
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            Label LoadLabel = new Label()
            {
                Margin = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Content = "Загрузка спектакля",
                FontSize = ScaleTo(48.0),
                FontWeight = FontWeights.Bold,
            };
            LoadLabel.SetResourceReference(Label.ForegroundProperty, "Foreground");
            LoadPanel.Children.Add(LoadLabel);

            Label LoadPercentLabel = new Label()
            {
                Margin = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Center,
                Content = "0%",
                FontSize = ScaleTo(36.0),
                FontWeight = FontWeights.Bold,
            };
            LoadPercentLabel.SetResourceReference(Label.ForegroundProperty, "Foreground");
            LoadPanel.Children.Add(LoadPercentLabel);

            ProgressBar LoadProgressBar = new ProgressBar()
            {
                Width = ScaleTo(400.0),
                Height = ScaleTo(24.0),
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Margin = new Thickness(0, ScaleTo(10.0), 0, 0)
            };
            LoadPanel.Children.Add(LoadProgressBar);

            LoadGrid.Children.Add(LoadPanel);
            Grid.SetRow(LoadGrid, 0);
            Grid.SetRowSpan(LoadGrid, 3);
            MainGrid.Children.Add(LoadGrid);

            int currentProgress = -1;
            Action<int> applyProgress = (int value) =>
            {
                if (value < 0) value = 0;
                if (value > 100) value = 100;
                if (value == currentProgress) return;
                currentProgress = value;
                LoadPercentLabel.Content = value.ToString() + "%";
                LoadProgressBar.Value = value;
            };
            applyProgress(0);
            IProgress<int> progress = new Progress<int>(applyProgress);

            try
            {
                // Гарантируем, что WPF успеет отрисовать окно «Загрузка спектакля» до начала чтения БД
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);

                var loaded = await Task.Run(() =>
                {
                    using (MusicDB mdb = new MusicDB(dbPath))
                    {
                        string spName = mdb.Name;
                        progress.Report(5);
                        Dictionary<byte, List<MusicTrack>> desks = mdb.LoadAllDesks(
                            (done, total) =>
                            {
                                int pct = total > 0
                                    ? 5 + (int)(80.0 * done / total)
                                    : 85;
                                progress.Report(pct);
                            });
                        return Tuple.Create(spName, desks);
                    }
                });

                string spectacleName = loaded.Item1;
                if (string.IsNullOrWhiteSpace(spectacleName))
                    spectacleName = System.IO.Path.GetFileNameWithoutExtension(MusicDBFileName);
                SpNameLabel.Content = spectacleName;

                Dictionary<byte, List<MusicTrack>> loadedDesks = loaded.Item2;
                int deskCount = Channels != null ? Channels.Length : 0;
                for (int i = 0; i < deskCount; i++)
                {
                    Desk desk = Channels[i];
                    if (desk == null) continue;

                    List<MusicTrack> tracks = loadedDesks != null &&
                        loadedDesks.TryGetValue(desk.DeskN, out List<MusicTrack> list)
                        ? list
                        : new List<MusicTrack>();
                    desk.LoadTrackList(tracks);

                    progress.Report(85 + (int)(15.0 * (i + 1) / Math.Max(1, deskCount)));
                    await Dispatcher.Yield(DispatcherPriority.Background);
                }

                UpdateDeskLayout();
                applyProgress(100);
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
            }
            catch (Exception ex)
            {
                SpNameLabel.Content = "Ошибка загрузки спектакля";
                MessageBox.Show(this, "Не удалось загрузить спектакль:\n" + ex.Message,
                    "Ошибка загрузки", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                MainGrid.Children.Remove(LoadGrid);
                Loading = false;
                _loadInProgress = false;
            }
        }

        private void UpdateDeskLayout()
        {
            if (Channels == null) return;
            switch (DeskCount)
            {
                case 1:
                    Grid.SetColumnSpan(Desk1, 6);
                    Grid.SetColumn(Desk1, 0);
                    Desk2.Visibility = Visibility.Collapsed;
                    Desk3.Visibility = Visibility.Collapsed;
                    break;
                case 2:
                    Grid.SetColumnSpan(Desk1, 3);
                    Grid.SetColumn(Desk1, 0);
                    Grid.SetColumnSpan(Desk2, 3);
                    Grid.SetColumn(Desk2, 3);
                    Desk2.Visibility = Visibility.Visible;
                    Desk3.Visibility = Visibility.Collapsed;
                    break;
                case 3:
                    Grid.SetColumnSpan(Desk1, 2);
                    Grid.SetColumn(Desk1, 0);
                    Grid.SetColumnSpan(Desk2, 2);
                    Grid.SetColumn(Desk2, 2);
                    Grid.SetColumnSpan(Desk3, 2);
                    Grid.SetColumn(Desk3, 4);
                    Desk2.Visibility = Visibility.Visible;
                    Desk3.Visibility = Visibility.Visible;
                    break;
            }
        }

        private void timerTick(object sender, EventArgs e)
        {
            if (!Loading) Update();
        }

        private void TimeTimerTick(object sender, EventArgs e)
        {
            TimeLabel.Content = DateTime.Now.Hour.ToString("D2") + ":" + DateTime.Now.Minute.ToString("D2");
        }

        private void Update()
        {
            if (Loading || Channels == null) return;
            foreach (Desk Channel in Channels)
            {
                if (Channel == null) continue;
                Channel.UpdateVisualElements();
                Channel.DrawFriq();
            }
        }

        private void ShutdownAudio()
        {
            if (_audioShutdownDone) return;
            _audioShutdownDone = true;

            if (Channels != null)
            {
                foreach (Desk D in Channels)
                {
                    try { D?.Sound?.Free(); }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
                }
            }

            try
            {
                if (ST == SoundType.ASIO)
                    Sound.ASIO_Channel.FreeAll();
                else
                    Sound.SoundChannel.FreeAll();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private void Button_Click_3(object sender, RoutedEventArgs e)
        {
            switch (Config.GetConfigValue("Close"))
            {
                case "shutdown":
                    ShutdownAudio();
                    System.Diagnostics.Process.Start("shutdown", "/s /f /t 00");
                    Application.Current.Shutdown();
                    break;
                case "close":
                default:
                    ShutdownAudio();
                    Application.Current.Shutdown();
                    break;
            }
        }

        private async void button_Click_4(object sender, RoutedEventArgs e)
        {
            if (_loadInProgress) return;
            string musicDir = OpenSpectacle.ResolveMusicDirectory(Config.GetConfigValue("MusicDir"));
            string LoadSp = OpenSpectacle.Open(this, musicDir);
            if (LoadSp == null) return;
            string fullPath = System.IO.Path.Combine(musicDir, LoadSp);
            if (!File.Exists(fullPath))
            {
                MessageBox.Show(this, "Файл спектакля не найден:\n" + fullPath,
                    "Ошибка загрузки", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            Config.SetConfigValue("file", LoadSp);
            await LoadMusicAsync(LoadSp);
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (Loading || Channels == null) return;
            if (Channels.Length < 3 || Channels[0] == null || Channels[1] == null ||
                Channels[2] == null) return;

            switch (e.Key)
            {
                // Управление первой декой
                case Key.S: Channels[0].Sound.Play(); Channels[0].UpdateVisualElements(); break;
                case Key.D: Channels[0].Sound.Pause(); Channels[0].UpdateVisualElements(); break;
                case Key.F: Channels[0].Sound.Stop(); Channels[0].UpdateVisualElements(); break;
                case Key.E:
                    Channels[0].Sound.Stop(); Channels[0].CurrentTrack--;
                    Channels[0].UpdateVisualElements(); break;
                case Key.X:
                    Channels[0].Sound.Stop(); Channels[0].CurrentTrack++;
                    Channels[0].UpdateVisualElements(); break;

                // Управление второй декой
                case Key.K: if (DeskCount < 2) return; Channels[1].Sound.Play(); Channels[1].UpdateVisualElements(); break;
                case Key.L: if (DeskCount < 2) return; Channels[1].Sound.Pause(); Channels[1].UpdateVisualElements(); break;
                case Key.OemSemicolon: if (DeskCount < 2) return; Channels[1].Sound.Stop(); Channels[1].UpdateVisualElements(); break;
                case Key.O:
                    if (DeskCount < 2) return;
                    Channels[1].Sound.Stop(); Channels[1].CurrentTrack--;
                    Channels[1].UpdateVisualElements(); break;
                case Key.OemComma:
                    if (DeskCount < 2) return;
                    Channels[1].Sound.Stop(); Channels[1].CurrentTrack++;
                    Channels[1].UpdateVisualElements(); break;

                // Управление третьей декой
                case Key.NumPad4: if (DeskCount < 3) return; Channels[2].Sound.Play(); Channels[2].UpdateVisualElements(); break;
                case Key.NumPad5: if (DeskCount < 3) return; Channels[2].Sound.Pause(); Channels[2].UpdateVisualElements(); break;
                case Key.NumPad6: if (DeskCount < 3) return; Channels[2].Sound.Stop(); Channels[2].UpdateVisualElements(); break;
                case Key.NumPad8:
                    if (DeskCount < 3) return;
                    Channels[2].Sound.Stop(); Channels[2].CurrentTrack--;
                    Channels[2].UpdateVisualElements(); break;
                case Key.NumPad2:
                    if (DeskCount < 3) return;
                    Channels[2].Sound.Stop(); Channels[2].CurrentTrack++;
                    Channels[2].UpdateVisualElements(); break;

                // Общие элементы управления
                case Key.Tab:
                    if (Theme == "dark")
                        Theme = "light";
                    else Theme = "dark";
                    Application.Current.Resources.MergedDictionaries.Clear();
                    Application.Current.Resources.MergedDictionaries.Add(
                        new ResourceDictionary() { Source = new Uri($"pack://application:,,,/{Theme}.xaml") });
                    LevelsO = TryFindResource("LevelsOut") as LinearGradientBrush;
                    LevelsI = TryFindResource("LevelsOutLight") as LinearGradientBrush;
                    if (LevelsO != null) LevelsO.EndPoint = new Point(0, ScaleTo(200.0));
                    if (LevelsI != null) LevelsI.EndPoint = new Point(0, ScaleTo(200.0));
                    foreach (Desk Channel in Channels)
                        Channel?.SetLevels(LevelsI, LevelsO);
                    break;
                case Key.Add:
                    OptionsShow();
                    break;
            }
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            TopRow.Height = new GridLength(ScaleTo(120.0));
            BottomRow.Height = new GridLength(ScaleTo(70.0));
            LoadButton.FontSize = ScaleTo(24.0);
            LoadButton.Height = ScaleTo(46.0);
            loadImage.Width = ScaleTo(32.0);
            loadImage.Height = ScaleTo(32.0);
            CloseButton.FontSize = ScaleTo(24.0);
            CloseButton.Height = ScaleTo(46.0);
            TimeLabel.FontSize = ScaleTo(48.0);
            SpNameLabel.FontSize = ScaleTo(60.0);

            LevelsO = TryFindResource("LevelsOut") as LinearGradientBrush;
            LevelsI = TryFindResource("LevelsOutLight") as LinearGradientBrush;
            if (LevelsO != null) LevelsO.EndPoint = new Point(0, ScaleTo(200.0));
            if (LevelsI != null) LevelsI.EndPoint = new Point(0, ScaleTo(200.0));

            string SoundTypeDB = Config.GetConfigValue("Device_Type");
            switch (SoundTypeDB)
            {
                case "Standart": ST = SoundType.Standart; break;
                case "ASIO": ST = SoundType.ASIO; break;
                default: ST = SoundType.Standart; break;
            }

            try
            {
                switch (ST)
                {
                    case SoundType.Standart:
                        BASS_DEVICEINFO[] bassDevices = Bass.BASS_GetDeviceInfos();
                        if (bassDevices != null)
                        {
                            for (int i = 1; i < bassDevices.Length; i++)
                                Sound.SoundChannel.Initiate(i);
                        }
                        break;
                    case SoundType.ASIO:
                        Sound.ASIO_Channel.InitiateAll();
                        break;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Ошибка инициализации звукового устройства:\n" + ex.Message,
                    "Ошибка звука", MessageBoxButton.OK, MessageBoxImage.Error);
            }

            Channels = new Desk[3];
            Channels[0] = Desk1;
            Channels[1] = Desk2;
            Channels[2] = Desk3;

            Channels[0].Initialize(GetPan(1), 100, 1, Scale, -1, ST);
            Channels[1].Initialize(GetPan(2), 100, 2, Scale, -1, ST);
            Channels[2].Initialize(GetPan(3), 100, 3, Scale, -1, ST);

            SetSoundCards(Channels);

            await LoadMusicAsync(Config.GetConfigValue("file"));
        }

        /// <summary>
        /// Настройка звуковых карт для дек из конфига
        /// </summary>
        public void SetSoundCards(Desk[] SoundCards)
        {
            if (SoundCards == null) return;

            if (ST == SoundType.Standart)
            {
                int[] CardsForDesk = new int[SoundCards.Length];
                for (int i = 0; i < CardsForDesk.Length; i++)
                    CardsForDesk[i] = -1;
                BASS_DEVICEINFO[] Cards = Bass.BASS_GetDeviceInfos();
                if (Cards != null)
                {
                    for (int Card = 0; Card < Cards.Length; Card++)
                    {
                        if (Cards[Card]?.id == null) continue;
                        for (int i = 0; i < SoundCards.Length; i++)
                            if (Cards[Card].id == Config.GetConfigValue($"Desk_{i + 1}_Sound_Card"))
                                CardsForDesk[i] = Card;
                    }
                }
                for (int i = 0; i < SoundCards.Length; i++)
                {
                    if (SoundCards[i]?.Sound != null)
                        SoundCards[i].Sound.SoundCard = CardsForDesk[i];
                }
                foreach (Desk D in SoundCards)
                {
                    if (D?.Sound == null) continue;
                    D.SetBalance(GetPan(D.DeskN));
                    D.CurrentTrack = D.CurrentTrack;
                }
                return;
            }

            // Настройка универсального ASIO
            int[] asioDevices = new int[SoundCards.Length];
            for (int i = 0; i < asioDevices.Length; i++)
                asioDevices[i] = 0;

            BASS_ASIO_DEVICEINFO[] ASIOCards = BassAsio.BASS_ASIO_GetDeviceInfos();
            if (ASIOCards != null)
            {
                for (int Card = 0; Card < ASIOCards.Length; Card++)
                {
                    if (ASIOCards[Card]?.name == null) continue;
                    for (int i = 0; i < SoundCards.Length; i++)
                        if (ASIOCards[Card].name == Config.GetConfigValue($"Desk_{i + 1}_ASIO_Sound_Card"))
                            asioDevices[i] = Card;
                }
            }

            for (int i = 0; i < SoundCards.Length; i++)
            {
                Desk desk = SoundCards[i];
                if (desk?.Sound == null) continue;
                desk.Sound.SoundCard = 0; // BASS No-Sound декодер
                if (desk.Sound is Sound.ASIO_Channel asioChannel)
                {
                    asioChannel.OutputDevice = asioDevices[i];
                }
            }
            foreach (Desk D in SoundCards)
            {
                if (D?.Sound == null) continue;
                D.SetBalance(GetPan(D.DeskN));
                D.CurrentTrack = D.CurrentTrack;
            }
        }

        private void LoadButtonLabel_Loaded(object sender, RoutedEventArgs e)
        {
        }

        private int GetPan(byte DeskN)
        {
            switch (ST)
            {
                case SoundType.Standart:
                    switch (Config.GetConfigValue($"Desk_{DeskN}_Pan"))
                    {
                        case "left":
                            return -1;
                        case "center":
                            return 0;
                        case "right":
                            return 1;
                        default:
                            return 0;
                    }
                case SoundType.ASIO:
                    return Config.GetConfigValueInt($"Desk_{DeskN}_Channels");
                default: return 0;
            }
        }

        private void TimeLabel_MouseDown(object sender, MouseButtonEventArgs e)
        {
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            try { timer?.Stop(); } catch { }
            try { LevelsTimer?.Stop(); } catch { }
            try { TimeTimer?.Stop(); } catch { }
            ShutdownAudio();
        }

        private void OptionsButton_Click(object sender, RoutedEventArgs e)
        {
            if (Loading) return;
            OptionsShow();
        }

        /// <summary>
        /// Показывает окно настроек.
        /// </summary>
        public void OptionsShow()
        {
            SetupResult SR = SetupWindow.Open(Config);
            if (SR == null) return;
            if (ST != SR.Type)
            {
                ShutdownAudio();
                Application.Current.Shutdown();
                try
                {
                    System.Diagnostics.Process.Start(Assembly.GetExecutingAssembly().Location);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
                }
                return;
            }

            if (Channels == null) return;
            try
            {
                switch (SR.Type)
                {
                    case SoundType.Standart:
                        foreach (Desk Channel in Channels)
                        {
                            if (Channel?.Sound == null) continue;
                            DeskOptions option = SR.Desks != null &&
                                Channel.DeskN >= 1 && Channel.DeskN <= SR.Desks.Length
                                ? SR.Desks[Channel.DeskN - 1]
                                : null;
                            if (option is DeskOptionsStandart standart)
                            {
                                Channel.Sound.SoundCard = standart.DeviceID;
                                Channel.SetBalance(standart.Balance);
                            }
                            Channel.CurrentTrack = Channel.CurrentTrack;
                        }
                        break;

                    case SoundType.ASIO:
                        foreach (Desk Channel in Channels)
                        {
                            if (Channel?.Sound == null) continue;
                            Channel.Sound.SoundCard = 0;
                            DeskOptions option = SR.Desks != null &&
                                Channel.DeskN >= 1 && Channel.DeskN <= SR.Desks.Length
                                ? SR.Desks[Channel.DeskN - 1]
                                : null;
                            if (option is DeskOptionsASIO asioOptions &&
                                Channel.Sound is Sound.ASIO_Channel asioChannel)
                            {
                                asioChannel.OutputDevice = asioOptions.DeviceID;
                                Channel.SetBalance(asioOptions.ChannelsToInt());
                            }
                            Channel.CurrentTrack = Channel.CurrentTrack;
                        }
                        break;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Не удалось применить настройки:\n" + ex.Message,
                    "Ошибка настроек", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
