using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace StD_Player_3
{
    /// <summary>
    /// Логика взаимодействия для ASIO_Option.xaml
    /// </summary>
    public partial class ASIO_Option : UserControl
    {
        private int _desk = 0;
        private List<AudioDevice> _ASIOaudioDevices = new List<AudioDevice>();
        private List<AudioDevice> _BassaudioDevices = new List<AudioDevice>();
        private CheckBox[] Boxes = new CheckBox[8];
        private int _outputCount = 8;
        private bool _updating = false;
        public ASIO_Option[] OtherDesks = new ASIO_Option[2];

        /// <summary>
        /// Номер деки
        /// </summary>
        public int Desk
        {
            get => _desk;
            set
            {
                if (_desk == value) return;
                _desk = value;
                TitleLabel.Content = $"Дека {_desk}";
            }
        }

        /// <summary>
        /// Список доступных ASIO аудиокарт
        /// </summary>
        public List<AudioDevice> ASIOAudioDevices
        {
            get => _ASIOaudioDevices;
            set
            {
                _ASIOaudioDevices = value ?? new List<AudioDevice>();
                CardCB.ItemsSource = _ASIOaudioDevices;
            }
        }

        /// <summary>
        /// Выбранная ASIO аудиокарта
        /// </summary>
        public AudioDevice SelectedASIODevice
        {
            get => CardCB.SelectedItem as AudioDevice;
        }

        /// <summary>
        /// Список доступных стандартных аудиокарт
        /// </summary>
        public List<AudioDevice> StandartAudioDevices
        {
            get => _BassaudioDevices;
            set
            {
                _BassaudioDevices = value ?? new List<AudioDevice>();
                StandartCardCB.ItemsSource = _BassaudioDevices;
            }
        }

        /// <summary>
        /// Выбранная стандартная аудиокарта
        /// </summary>
        public AudioDevice SelectedStandartDevice
        {
            get => StandartCardCB.SelectedItem as AudioDevice;
        }

        /// <summary>
        /// Выбранные каналы как число
        /// </summary>
        public int Channels
        {
            get
            {
                int Res = 0;
                for (int i = 0; i < Boxes.Length; i++)
                    if (Boxes[i] != null && Boxes[i].IsChecked == true)
                        Res += (1 << i);
                return Res;
            }
            set
            {
                _updating = true;
                try
                {
                    int mask = value;
                    for (int i = 0; i < Boxes.Length; i++)
                    {
                        if (Boxes[i] == null) continue;
                        bool supported = i < _outputCount;
                        bool wanted = (mask & (1 << i)) != 0;
                        bool usedByOther = IsUsedByOtherDesk(i);
                        Boxes[i].IsChecked = supported && wanted && !usedByOther;
                    }
                }
                finally
                {
                    _updating = false;
                }
                SetCheckBoxes();
                NotifyOtherDesks();
            }
        }

        public ASIO_Option()
        {
            InitializeComponent();

            Boxes[0] = C1;
            Boxes[1] = C2;
            Boxes[2] = C3;
            Boxes[3] = C4;
            Boxes[4] = C5;
            Boxes[5] = C6;
            Boxes[6] = C7;
            Boxes[7] = C8;
        }

        private bool IsUsedByOtherDesk(int channel)
        {
            if (OtherDesks == null) return false;
            foreach (ASIO_Option other in OtherDesks)
            {
                if (other == null || ReferenceEquals(other, this)) continue;
                if (other.Boxes == null || channel < 0 || channel >= other.Boxes.Length) continue;
                CheckBox box = other.Boxes[channel];
                if (box != null && box.IsChecked == true) return true;
            }
            return false;
        }

        private void NotifyOtherDesks()
        {
            if (OtherDesks == null) return;
            foreach (ASIO_Option other in OtherDesks)
            {
                if (other == null || ReferenceEquals(other, this)) continue;
                other.SetCheckBoxes();
            }
        }

        private void CheckBox_Checked(object sender, RoutedEventArgs e)
        {
            if (_updating) return;
            NotifyOtherDesks();
        }

        public void SetCheckBoxes()
        {
            if (_updating) return;
            _updating = true;
            try
            {
                for (int i = 0; i < Boxes.Length; i++)
                {
                    if (Boxes[i] == null) continue;
                    bool supported = i < _outputCount;
                    bool usedByOther = IsUsedByOtherDesk(i);
                    if (!supported || usedByOther)
                    {
                        if (Boxes[i].IsChecked == true)
                            Boxes[i].IsChecked = false;
                        Boxes[i].IsEnabled = false;
                    }
                    else
                    {
                        Boxes[i].IsEnabled = true;
                    }
                }
            }
            finally
            {
                _updating = false;
            }
        }

        private void ApplyOutputCount(int outputs)
        {
            if (outputs <= 0) outputs = 8;
            if (outputs > 8) outputs = 8;
            _outputCount = outputs;

            _updating = true;
            try
            {
                for (int i = 0; i < Boxes.Length; i++)
                {
                    if (Boxes[i] == null) continue;
                    if (i >= _outputCount)
                    {
                        Boxes[i].IsChecked = false;
                        Boxes[i].IsEnabled = false;
                    }
                }
            }
            finally
            {
                _updating = false;
            }
            SetCheckBoxes();
            NotifyOtherDesks();
        }

        /// <summary>
        /// Установка устройства по VEN ID
        /// </summary>
        /// <param name="VEN"></param>
        public void SetDevice(string VEN, bool ASIO = true)
        {
            if (ASIO)
            {
                List<AudioDevice> devices = _ASIOaudioDevices ?? new List<AudioDevice>();
                bool found = false;
                if (!string.IsNullOrEmpty(VEN))
                {
                    foreach (AudioDevice device in devices)
                    {
                        if (device != null && device.ADID == VEN)
                        {
                            CardCB.SelectedItem = device;
                            found = true;
                            break;
                        }
                    }
                }
                if (!found && devices.Count > 0)
                    CardCB.SelectedIndex = 0;

                AudioDevice selected = CardCB.SelectedItem as AudioDevice;
                if (selected != null)
                {
                    int outputs = Sound.ASIO_Channel.GetDeviceOutputChannelCount(selected.ID);
                    ApplyOutputCount(outputs);
                }
                else
                {
                    ApplyOutputCount(8);
                }
            }
            else
            {
                List<AudioDevice> devices = _BassaudioDevices ?? new List<AudioDevice>();
                bool found = false;
                if (!string.IsNullOrEmpty(VEN))
                {
                    foreach (AudioDevice device in devices)
                    {
                        if (device != null && device.ADID == VEN)
                        {
                            StandartCardCB.SelectedItem = device;
                            found = true;
                            break;
                        }
                    }
                }
                if (!found && devices.Count > 0)
                    StandartCardCB.SelectedIndex = 0;
            }
        }

        /// <summary>
        /// Возвращает параметры деки.
        /// </summary>
        public DeskOptions Options
        {
            get
            {
                DeskOptionsASIO DO = new DeskOptionsASIO();
                AudioDevice asioDev = CardCB.SelectedItem as AudioDevice;
                AudioDevice stdDev = StandartCardCB.SelectedItem as AudioDevice;
                DO.DeviceID = asioDev != null ? asioDev.ID : 0;
                DO.DeviceName = asioDev != null && asioDev.ADID != null ? asioDev.ADID : string.Empty;
                DO.StandartDeviceID = stdDev != null ? stdDev.ID : 0;
                DO.StandartDeviceName = stdDev != null && stdDev.ADID != null ? stdDev.ADID : string.Empty;
                if (DO.OutputChannels != null)
                {
                    for (int i = 0; i < DO.OutputChannels.Length && i < Boxes.Length; i++)
                        DO.OutputChannels[i] = Boxes[i] != null && Boxes[i].IsChecked == true;
                }
                return DO;
            }
        }
    }
}
