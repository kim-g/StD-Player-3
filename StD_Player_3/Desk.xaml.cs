using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Extentions;
using Sound;
using SQLite;

namespace StD_Player_3
{
    public enum SoundType { Standart, ASIO };

    /// <summary>
    /// Дека плеера. Разметка находится в Desk.xaml, логика и работа со звуком - здесь.
    /// </summary>
    public partial class Desk : UserControl
    {
        // Внутренние свойства
        private int сurrentrack = 0;
        private List<MusicTrack> tracklist = new List<MusicTrack>();
        private const int ListElementsToShow = 9; // Сколько элементов в списке показывать до и после текущего
        private const int ListHeight = 25; // Высота элемента
        private const int ListHeightMargin = 6; // Сдвиг элемента сверху
        private const double DeskModelHeight = 794.0; // Модельная высота деки (масштабируется по вертикали)
        private bool PositionTrackShow = false; // Показывать в треке Label и позицию к мышке
        private string PositionTrackLabel = "";
        private double MouseX;
        private bool _initialized = false;
        private bool _updatingPositionRect = false;
        private const byte LevelsThickness = 1;

        public SoundBase Sound;
        private SoundType AudioCardType;
        protected int[] Level = new int[2];
        protected double[] old_db = new double[2] { 0, 0 };

        // Элементы интерфейса, создаваемые в коде (список треков)
        protected Label[] ListLabels;
        protected ListClick LabelClick;
        protected PlayState DeskState;

        public Desk()
        {
            InitializeComponent();
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            UpdateDeskHorizontalStretch();
        }

        /// <summary>
        /// Масштаб деки определяется по вертикали (как в исходной версии).
        /// Ширина модели пересчитывается так, чтобы после масштабирования Viewbox
        /// дека заполняла доступную ширину без растягивания шрифтов и элементов по горизонтали.
        /// </summary>
        private void UpdateDeskHorizontalStretch()
        {
            double width = ActualWidth;
            double height = ActualHeight;
            if (width <= 0 || height <= 0 ||
                double.IsNaN(width) || double.IsNaN(height) ||
                double.IsInfinity(width) || double.IsInfinity(height))
                return;

            double modelWidth = width * DeskModelHeight / height;
            if (modelWidth <= 0 || double.IsNaN(modelWidth) || double.IsInfinity(modelWidth))
                return;

            if (Math.Abs(DeskGrid.Width - modelWidth) > 0.01)
                DeskGrid.Width = modelWidth;
        }

        /// <summary>
        /// Инициализация деки после загрузки XAML.
        /// </summary>
        /// <param name="balance">Баланс звука (левая -1, правая 1) или маска каналов ASIO</param>
        /// <param name="volume">Громкость трека (0..100)</param>
        /// <param name="N">Номер деки</param>
        /// <param name="scale">Масштаб (оставлен для совместимости; масштабирование выполняет Viewbox)</param>
        /// <param name="sound_card">Номер звуковой карты BASS</param>
        /// <param name="SCType">Протокол вывода звука</param>
        /// <param name="ASIO_Card">Номер ASIO устройства</param>
        public void Initialize(int balance, int volume, byte N, double scale = 1.0,
            int sound_card = -1, SoundType SCType = SoundType.Standart, int ASIO_Card = 0)
        {
            if (_initialized) return;
            _initialized = true;

            AudioCardType = SCType;
            DeskN = N;
            DeskNameLabel.Content = "дека " + DeskN.ToString();

            if (RepeateRect != null)
            {
                RepeateRect.Fill = new ImageBrush(
                    AppResources.LoadBitmapFromResources("Images/Repeat.png"));
            }

            if (FreqLeftBkg != null && FreqLeft != null && FreqRightBkg != null && FreqRight != null)
            {
                if (MainWindow.LevelsI != null)
                {
                    FreqLeftBkg.Fill = MainWindow.LevelsI;
                    FreqRightBkg.Fill = MainWindow.LevelsI;
                }
                if (MainWindow.LevelsO != null)
                {
                    FreqLeft.Fill = MainWindow.LevelsO;
                    FreqRight.Fill = MainWindow.LevelsO;
                }
            }

            ListLabels = new Label[ListElementsToShow * 2 + 1];
            for (int i = 0; i < ListLabels.Length; i++)
            {
                Label NewLabel = new Label
                {
                    Content = "",
                    FontFamily = new FontFamily("Courier New"),
                    FontSize = 24,
                    FontWeight = FontWeights.Normal,
                    VerticalAlignment = VerticalAlignment.Center,
                    Tag = i - ListElementsToShow
                };
                NewLabel.SetResourceReference(Label.ForegroundProperty, "FontColor");
                NewLabel.SetBinding(FrameworkElement.WidthProperty, new Binding("ActualWidth")
                {
                    Source = ListCanvas,
                    Mode = BindingMode.OneWay
                });
                Canvas.SetLeft(NewLabel, 0);
                Canvas.SetTop(NewLabel, i * ListHeight);
                NewLabel.MouseLeftButtonUp += ListElement_Click;
                NewLabel.MouseLeftButtonDown += ListElement_MouseDown;
                NewLabel.MouseEnter += ListElement_MouseEnter;
                ListCanvas.Children.Add(NewLabel);
                ListLabels[i] = NewLabel;
            }
            ListLabels[ListElementsToShow].SetResourceReference(Label.ForegroundProperty,
                "SelectedElementFont");
            ListLabels[ListElementsToShow].FontWeight = FontWeights.Bold;

            switch (AudioCardType)
            {
                case SoundType.Standart:
                    Sound = new SoundChannel(balance);
                    break;
                case SoundType.ASIO:
                    Sound = new ASIO_Channel(balance);
                    ((ASIO_Channel)Sound).OutputDevice = ASIO_Card;
                    break;
            }

            Sound.AutoStop += AutoStop;
            Sound.OnPlay += DoOnPlay;
            Sound.OnPause += DoOnPause;
            Sound.OnStop += DoOnStop;
            Sound.SoundCard = sound_card;

            DeskState = new PlayState(StatusColorRect);
            LabelClick = new ListClick(PressedTrackRect, ListHeightMargin);

            Sound.SetBalance(balance);
            Sound.SetVolume(volume);

            UpdateDeskHorizontalStretch();
            UpdateTrackSelectionVisuals();
            UpdateList();
            UpdateVisualElements();
        }

        // Наследуемые внешние свойства
        protected List<MusicTrack> TrackList
        {
            get { return tracklist; }
            set
            {
                if (ReferenceEquals(value, tracklist)) return;

                try { Sound?.Stop(); } catch { }
                try { Sound?.Close(); } catch { }

                List<MusicTrack> old = tracklist;
                tracklist = value ?? new List<MusicTrack>();
                foreach (MusicTrack MT in old)
                {
                    try { MT?.Dispose(); } catch { }
                }
                old.Clear();

                if (tracklist.Count == 0)
                {
                    сurrentrack = -1;
                    UpdateTrackSelectionVisuals();
                    RepeateRect.Visibility = Visibility.Collapsed;
                    UpdateList();
                    UpdateVisualElements();
                    return;
                }

                CurrentTrack = 0;
                UpdateList();
            }
        }

        public int TracksCount
        {
            get => TrackList.Count;
        }

        public int CurrentTrack
        {
            get
            {
                return сurrentrack;
            }
            set
            {
                if (TrackList.Count == 0)
                {
                    сurrentrack = -1;
                    try { Sound?.Stop(); Sound?.Close(); } catch { }
                    UpdateTrackSelectionVisuals();
                    RepeateRect.Visibility = Visibility.Collapsed;
                    UpdateList();
                    UpdateVisualElements();
                    return;
                }

                try { Sound?.Stop(); } catch { }
                сurrentrack = value;
                if (сurrentrack < 0) сurrentrack = 0;
                if (сurrentrack >= TrackList.Count) сurrentrack = TrackList.Count - 1;

                UpdateTrackSelectionVisuals();

                if (сurrentrack < 0 || Sound == null) return;

                MusicTrack track = TrackList[сurrentrack];
                if (DeskState != null) DeskState.State = PlayState.Stop;
                RepeateRect.Visibility = track.Repeat
                    ? Visibility.Visible
                    : Visibility.Collapsed;
                Sound.Open(track.Data, track.Repeat);
                UpdateList();
                UpdateVisualElements();
            }
        }

        public byte DeskN { get; protected set; }

        private void UpdateTrackSelectionVisuals()
        {
            bool hasTrack = CurrentTrack >= 0 && CurrentTrack < TrackList.Count;
            if (ListRect != null)
            {
                ListRect.SetResourceReference(Shape.FillProperty,
                    hasTrack ? "DeepBkgd" : "Gray");
            }
            if (CurrentTrackRect != null)
            {
                CurrentTrackRect.Visibility = hasTrack
                    ? Visibility.Visible
                    : Visibility.Hidden;
            }
        }

        /// <summary>
        /// Обновление списка треков
        /// </summary>
        protected void UpdateList()
        {
            if (ListLabels == null) return;

            if (TrackList.Count == 0 || CurrentTrack < 0)
            {
                foreach (Label L in ListLabels)
                    L.Content = "";
                return;
            }

            for (int i = 0; i < ListElementsToShow * 2 + 1; i++)
            {
                int index = CurrentTrack + i - ListElementsToShow;
                if (index < 0 || index >= TrackList.Count)
                {
                    ListLabels[i].Content = "";
                    continue;
                }
                ListLabels[i].Content = TrackList[index].FullName();
            }
        }

        /// <summary>
        /// Обновление всех изменяющихся элементов интерфейса
        /// </summary>
        public void UpdateVisualElements()
        {
            if (CurrentTrack < 0 || TrackList.Count == 0 || CurrentTrack >= TrackList.Count)
            {
                if (PositionLabel != null && "--:--" != PositionLabel.Content?.ToString())
                    PositionLabel.Content = "--:--";
                if (LengthLabel != null && "--:--" != LengthLabel.Content?.ToString())
                    LengthLabel.Content = "--:--";
                if (NameLabel != null && (string)NameLabel.Content != "")
                    NameLabel.Content = "";
                if (PositionRect != null)
                {
                    PositionRect.BeginAnimation(FrameworkElement.WidthProperty, null);
                    PositionRect.Width = 0;
                }
                UpdateMiddleRect();
                return;
            }

            if (Sound == null) return;

            // Вычисление текущего времени
            string Pos = Sound.PositionTime();
            if (PositionLabel != null && Pos != PositionLabel.Content?.ToString())
                PositionLabel.Content = Pos;

            // Вычисление времени длины
            Pos = Sound.LengthTime();
            if (LengthLabel != null && Pos != LengthLabel.Content?.ToString())
                LengthLabel.Content = Pos;

            // Отображение позиции трека
            long PositionT = Sound.Position;
            double bgWidth = BackgroundRect != null
                ? (BackgroundRect.ActualWidth > 0 ? BackgroundRect.ActualWidth : BackgroundRect.Width)
                : 0;
            if (double.IsNaN(bgWidth) || bgWidth <= 0) bgWidth = 0;
            if (PositionRect != null)
                Animator.ChangeWidth(PositionRect, bgWidth * PositionT / 1000.0,
                    MainWindow.UpdateTime);
            UpdateMiddleRect();

            // Отображение названия трека
            string NewName = TrackList[CurrentTrack].FullName();
            if (NameLabel != null && (string)NameLabel.Content != NewName)
                NameLabel.Content = NewName;
        }

        /// <summary>
        /// Обновление промежуточного прямоугольника трека
        /// </summary>
        private void UpdateMiddleRect()
        {
            if (MiddleRect == null || TrackTimeLabel == null || ProgressCanvas == null) return;

            if (CurrentTrack < 0 || TrackList.Count == 0 || CurrentTrack >= TrackList.Count)
            {
                TrackTimeLabel.Content = "";
                MiddleRect.Width = 0;
                return;
            }

            TrackTimeLabel.Content = PositionTrackShow
                            ? PositionTrackLabel
                            : "";

            if (_updatingPositionRect) return;
            _updatingPositionRect = true;
            try
            {
                if (PositionTrackShow && ProgressCanvas.ActualWidth > 0 && Sound != null)
                {
                    double NewPosition = MouseX * 1000 / ProgressCanvas.ActualWidth;
                    int currentPosition = Sound.Position;
                    string ForeStr = currentPosition < NewPosition
                        ? "White"
                        : "Black";
                    TrackTimeLabel.SetResourceReference(Label.ForegroundProperty, ForeStr);

                    MiddleRect.Margin = currentPosition < NewPosition
                        ? new Thickness(currentPosition * ProgressCanvas.ActualWidth / 1000.0 - 0.5, 0, 0, 0)
                        : new Thickness(MouseX, 0, 0, 0);

                    MiddleRect.Width = currentPosition < NewPosition
                        ? MouseX - currentPosition * ProgressCanvas.ActualWidth / 1000.0
                        : currentPosition * ProgressCanvas.ActualWidth / 1000.0 - MouseX + 0.5;
                }
                else
                {
                    MiddleRect.Width = 0;
                }
            }
            finally
            {
                _updatingPositionRect = false;
            }
        }

        /// <summary>
        /// Событие нажатия на кнопку Play
        /// </summary>
        private void PlayButton_Click(object sender, RoutedEventArgs e)
        {
            Sound?.Play();
            UpdateVisualElements();
        }

        /// <summary>
        /// Событие нажатия на кнопку Pause
        /// </summary>
        private void PauseButton_Click(object sender, RoutedEventArgs e)
        {
            Sound?.Pause();
            UpdateVisualElements();
        }

        /// <summary>
        /// Событие нажатия на кнопку Stop
        /// </summary>
        private void StopButton_Click(object sender, RoutedEventArgs e)
        {
            Sound?.Stop();
            UpdateVisualElements();
        }

        /// <summary>
        /// Событие списка треков. OnMouseUp
        /// </summary>
        private void ListElement_Click(object sender, RoutedEventArgs e)
        {
            if (LabelClick == null || !LabelClick.MouseDown) return;
            LabelClick.Free();

            if (sender is Label label && (string)label.Content == "") return;
            if (!(sender is Label clicked)) return;
            if (!(clicked.Tag is int delta) || delta == 0) return;
            CurrentTrack += delta;
        }

        /// <summary>
        /// Событие списка треков. OnMouseDown
        /// </summary>
        private void ListElement_MouseDown(object sender, RoutedEventArgs e)
        {
            if (!(sender is Label label)) return;
            if ((string)label.Content == "") return;

            LabelClick?.Set(label);
        }

        /// <summary>
        /// Событие списка треков. OnMouseEnter
        /// </summary>
        private void ListElement_MouseEnter(object sender, MouseEventArgs e)
        {
            if (!(sender is Label label)) return;
            if ((string)label.Content == "") return;
            if (LabelClick == null) return;
            if (e.LeftButton == MouseButtonState.Pressed)
                LabelClick.Element = label;
            else
                LabelClick.Free();
        }

        /// <summary>
        /// Событие списка треков. OnMouseLeave
        /// </summary>
        private void List_MouseLeave(object sender, MouseEventArgs e)
        {
            if (LabelClick != null && LabelClick.MouseDown) LabelClick.Bleach();
        }

        /// <summary>
        /// Событие полосы трекинга. OnMouseUp
        /// </summary>
        private void TrackLabel_MouseUp(object sender, MouseEventArgs e)
        {
            PositionTrackShow = false;
            if (!(sender is Canvas canvas) || canvas.ActualWidth <= 0 || Sound == null) return;
            Sound.Position = Convert.ToInt32(e.GetPosition(canvas).X *
                1000 / canvas.ActualWidth);
        }

        /// <summary>
        /// Событие полосы трекинга. OnMouseDown
        /// </summary>
        private void TrackLabel_MouseDown(object sender, MouseEventArgs e)
        {
            PositionTrackShow = true;
        }

        /// <summary>
        /// Событие полосы трекинга. OnMouseEnter
        /// </summary>
        private void TrackLabel_MouseEnter(object sender, MouseEventArgs e)
        {
            PositionTrackShow = e.LeftButton == MouseButtonState.Pressed;
        }

        /// <summary>
        /// Событие полосы трекинга. OnMouseLeave
        /// </summary>
        private void TrackLabel_MouseLeave(object sender, MouseEventArgs e)
        {
            PositionTrackShow = false;
        }

        /// <summary>
        /// Событие полосы трекинга. OnMouseMove
        /// </summary>
        private void TrackLabel_MouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Released) return;
            if (!(sender is Canvas canvas) || canvas.ActualWidth <= 0 || Sound == null) return;

            MouseX = e.GetPosition(canvas).X;
            bool LabelPos = MouseX < TrackTimeLabel.ActualWidth + 10;
            double NewPosition = MouseX * 1000 / canvas.ActualWidth;

            PositionTrackLabel = Sound.PositionTime(Convert.ToInt32(NewPosition));
            UpdateMiddleRect();

            TrackTimeLabel.Margin = LabelPos
                ? new Thickness(MouseX + 5, 0, 0, 0)
                : new Thickness(MouseX - 5 - TrackTimeLabel.ActualWidth, 0, 0, 0);
        }

        /// <summary>
        /// Событие на автоматическую остановку
        /// </summary>
        private void AutoStop(object sender, EventArgs e)
        {
            if (TrackList.Count == 0 || CurrentTrack < 0 || CurrentTrack >= TrackList.Count)
            {
                UpdateVisualElements();
                return;
            }
            if (TrackList[CurrentTrack].Repeat)
                Sound?.Play();
            else CurrentTrack++;
            UpdateVisualElements();
        }

        /// <summary>
        /// Добавить файл в список из файла
        /// </summary>
        public void AddTrack(string FileName, string Number, string Name, bool Repeat = false)
        {
            AddTrack(new MusicTrack(FileName, Number, Name, Repeat));
        }

        /// <summary>
        /// Добавить файл в список из потока
        /// </summary>
        public void AddTrack(Stream FileStream, string Number, string Name, bool Repeat = false)
        {
            AddTrack(new MusicTrack(FileStream, Number, Name, Repeat));
        }

        /// <summary>
        /// Добавить MusicTrack в список
        /// </summary>
        public void AddTrack(MusicTrack Track)
        {
            if (Track == null) return;
            TrackList.Add(Track);
            if (TrackList.Count == 1 || CurrentTrack < 0 || CurrentTrack >= TrackList.Count)
            {
                CurrentTrack = 0;
            }
            else
            {
                if (Sound != null && Sound.GetChannel() == 0)
                {
                    if (DeskState != null) DeskState.State = PlayState.Stop;
                    Sound.Open(TrackList[CurrentTrack].Data, TrackList[CurrentTrack].Repeat);
                }
                UpdateTrackSelectionVisuals();
                UpdateList();
            }
        }

        /// <summary>
        /// Загрузить новый список треков
        /// </summary>
        public void LoadTrackList(List<MusicTrack> InTrackList = null)
        {
            TrackList = InTrackList;
        }

        /// <summary>
        /// Событие Bass.dll. OnPlay
        /// </summary>
        protected void DoOnPlay(object sender, EventArgs e)
        {
            if (DeskState != null) DeskState.State = PlayState.Play;
        }

        /// <summary>
        /// Событие Bass.dll. OnPause
        /// </summary>
        protected void DoOnPause(object sender, EventArgs e)
        {
            if (DeskState != null) DeskState.State = PlayState.Pause;
        }

        /// <summary>
        /// Событие Bass.dll. OnStop
        /// </summary>
        protected void DoOnStop(object sender, EventArgs e)
        {
            if (DeskState != null) DeskState.State = PlayState.Stop;
        }

        /// <summary>
        /// Рисует частотную зависимость для трека
        /// </summary>
        public void DrawFriq()
        {
            if (FreqLeftBkg == null || FreqLeft == null || FreqRightBkg == null ||
                FreqRight == null) return;

            double[] db = new double[2];
            for (int i = 0; i < 2; i++)
            {
                if (Level[i] <= 0)
                    db[i] = -23;
                else
                {
                    db[i] = 10 * Math.Log10(Level[i] / 32768.0);
                    if (db[i] < -23) db[i] = -23;
                }
            }

            Level = new int[] { 0, 0 };

            bool[] Rise = new bool[2];
            for (int i = 0; i < 2; i++)
                Rise[i] = db[i] > old_db[i];
            old_db = db;

            double leftHeight = FreqLeftBkg.ActualHeight;
            if (leftHeight > 0)
            {
                double NewHeight = leftHeight * (0 - db[0] / 23.0);
                if (NewHeight < LevelsThickness) NewHeight = LevelsThickness;
                double maxHeight = Math.Max(LevelsThickness, leftHeight - LevelsThickness);
                if (NewHeight > maxHeight) NewHeight = maxHeight;

                Animator.Margin(FreqLeft, new Thickness(LevelsThickness, LevelsThickness,
                    LevelsThickness, Math.Max(0, leftHeight - NewHeight)), 0,
                    Rise[0] ? 10 : MainWindow.UpdateTime);
            }

            double rightHeight = FreqRightBkg.ActualHeight;
            if (rightHeight > 0)
            {
                double NewHeight = rightHeight * (0 - db[1] / 23.0);
                if (NewHeight < LevelsThickness) NewHeight = LevelsThickness;
                double maxHeight = Math.Max(LevelsThickness, rightHeight - LevelsThickness);
                if (NewHeight > maxHeight) NewHeight = maxHeight;

                Animator.Margin(FreqRight, new Thickness(LevelsThickness, LevelsThickness,
                    LevelsThickness, Math.Max(0, rightHeight - NewHeight)), 0,
                    Rise[1] ? 10 : MainWindow.UpdateTime);
            }
        }

        public void SetLevels(Brush I, Brush O)
        {
            if (FreqLeft == null || FreqLeftBkg == null || FreqRight == null ||
                FreqRightBkg == null) return;
            if (O != null)
            {
                FreqLeft.Fill = O;
                FreqRight.Fill = O;
            }
            if (I != null)
            {
                FreqLeftBkg.Fill = I;
                FreqRightBkg.Fill = I;
            }
        }

        /// <summary>
        /// Устанавливает баланс и рисует соответствующие линии уровней
        /// </summary>
        /// <param name="balance">Значение баланса (-1, 0, +1) или маска каналов ASIO</param>
        public void SetBalance(int balance)
        {
            Sound?.SetBalance(balance);
            if (FreqGrid == null) return;
            FreqGrid.ColumnDefinitions.Clear();
            switch (AudioCardType)
            {
                case SoundType.Standart:
                    int pan = Sound != null ? Sound.Balance : balance;
                    if (pan < -1) pan = -1;
                    if (pan > 1) pan = 1;
                    switch (pan)
                    {
                        case -1:
                            FreqGrid.ColumnDefinitions.Add(new ColumnDefinition()
                            { Width = new GridLength(1, GridUnitType.Star) });
                            FreqGrid.ColumnDefinitions.Add(new ColumnDefinition()
                            { Width = new GridLength(0, GridUnitType.Star) });
                            break;
                        case 1:
                            FreqGrid.ColumnDefinitions.Add(new ColumnDefinition()
                            { Width = new GridLength(0, GridUnitType.Star) });
                            FreqGrid.ColumnDefinitions.Add(new ColumnDefinition()
                            { Width = new GridLength(1, GridUnitType.Star) });
                            break;
                        default:
                            FreqGrid.ColumnDefinitions.Add(new ColumnDefinition()
                            { Width = new GridLength(1, GridUnitType.Star) });
                            FreqGrid.ColumnDefinitions.Add(new ColumnDefinition()
                            { Width = new GridLength(1, GridUnitType.Star) });
                            break;
                    }
                    break;
                case SoundType.ASIO:
                    FreqGrid.ColumnDefinitions.Add(new ColumnDefinition()
                    { Width = new GridLength(1, GridUnitType.Star) });
                    FreqGrid.ColumnDefinitions.Add(new ColumnDefinition()
                    { Width = new GridLength(0, GridUnitType.Star) });
                    break;
                default:
                    FreqGrid.ColumnDefinitions.Add(new ColumnDefinition()
                    { Width = new GridLength(1, GridUnitType.Star) });
                    FreqGrid.ColumnDefinitions.Add(new ColumnDefinition()
                    { Width = new GridLength(1, GridUnitType.Star) });
                    break;
            }
        }

        public void SetLevels()
        {
            if (Sound != null && Sound.State)
            {
                int[] Levels = Sound.Levels();
                if (Levels != null && Levels.Length >= 2)
                {
                    Level[1] = Math.Max(Levels[1], Level[1]);
                    Level[0] = Math.Max(Levels[0], Level[0]);
                    return;
                }
            }
            Level[0] = 0;
            Level[1] = 0;
        }
    }


    public class ListClick
    {
        private Label element = null;
        private bool mousedown = false;
        private Rectangle PressedRect;
        private int ListHeightMargin;

        public ListClick(Rectangle MovableRect, int TopMargin)
        {
            PressedRect = MovableRect;
            ListHeightMargin = TopMargin;
        }

        // Свойства
        public bool MouseDown
        {
            get { return mousedown; }
        }

        public Label Element
        {
            get { return element; }
            set
            {
                if (!MouseDown) return;
                if (element != null && (int)element.Tag != 0) Bleach();
                element = value;
                if (element != null && (int)element.Tag != 0) Colorize();
            }
        }

        /// <summary>
        /// Окрашивает выделяемый элемент в определённый цвет
        /// </summary>
        public void Colorize()
        {
            if (PressedRect == null || Element == null) return;
            double top = Canvas.GetTop(Element);
            if (double.IsNaN(top)) top = 0;
            PressedRect.Margin = new Thickness(Element.Margin.Left, top + ListHeightMargin,
                Element.Margin.Right, Element.Margin.Bottom);
            PressedRect.Visibility = Visibility.Visible;
        }

        /// <summary>
        /// Возвращает выделенному элементу прозрачность.
        /// </summary>
        public void Bleach()
        {
            if (PressedRect != null) PressedRect.Visibility = Visibility.Hidden;
        }

        public void Set(Label LabelToSet)
        {
            mousedown = true;
            Element = LabelToSet;
        }

        public void Free()
        {
            Element = null;
            mousedown = false;
        }
    }

    /// <summary>
    /// Показывает состояние плеера (Играет, пауза, остановка)
    /// и управляет графическими элементами интерфейса
    /// </summary>
    public class PlayState
    {
        // Внутренние параметры
        private byte state = 0;
        private Rectangle Rect;

        // Константы
        public const byte Stop = 0;
        public const byte Play = 1;
        public const byte Pause = 2;

        public PlayState(Rectangle StateRect)
        {
            Rect = StateRect;
        }

        public byte State
        {
            get
            {
                return state;
            }

            set
            {
                if (value > 2) return;
                if (Rect == null) return;

                if (value == Stop)
                {
                    state = value;
                    Rect.SetResourceReference(Shape.FillProperty, "Red");
                    return;
                }

                if (value == Play)
                {
                    state = value;
                    Rect.SetResourceReference(Shape.FillProperty, "Green");
                    return;
                }

                if (value == Pause)
                {
                    state = value;
                    Rect.SetResourceReference(Shape.FillProperty, "Yellow");
                    return;
                }
            }
        }
    }
}
