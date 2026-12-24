using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using Un4seen.Bass;
using Un4seen.BassAsio;
using SQLite;

namespace StD_Player_3
{
    /// <summary>
    /// Логика взаимодействия для SetupWindow.xaml
    /// </summary>
    public partial class SetupWindow : Window
    {
        SetupResult Result = null;
        Dictionary<string, int> BalanceDic = new Dictionary<string, int>() { { "left", -1 }, { "center", 0 }, { "right", 1 } };
        Dictionary<int, string> BalanceDicOut = new Dictionary<int, string>() { { -1, "left" }, { 0, "center" }, { 1, "right" } };
        StandartOption[] standartOptions = new StandartOption[3];
        ASIO_Option[] ASIOOptions = new ASIO_Option[3];
        SQLiteConfig Config;

        public SetupWindow()
        {
            InitializeComponent();
            standartOptions[0] = Desk1;
            standartOptions[1] = Desk2;
            standartOptions[2] = Desk3;

            ASIOOptions[0] = ADesk1;
            ASIOOptions[1] = ADesk2;
            ASIOOptions[2] = ADesk3;

            if (ADesk1 != null && ADesk1.OtherDesks != null)
            {
                ADesk1.OtherDesks[0] = ADesk2;
                ADesk1.OtherDesks[1] = ADesk3;
            }
            if (ADesk2 != null && ADesk2.OtherDesks != null)
            {
                ADesk2.OtherDesks[0] = ADesk1;
                ADesk2.OtherDesks[1] = ADesk3;
            }
            if (ADesk3 != null && ADesk3.OtherDesks != null)
            {
                ADesk3.OtherDesks[0] = ADesk1;
                ADesk3.OtherDesks[1] = ADesk2;
            }
        }

        /// <summary>
        /// Открытие окна настроек и получение всех настроек
        /// </summary>
        /// <param name="config">Конфигурационный файл.</param>
        /// <returns></returns>
        public static SetupResult Open(SQLiteConfig config)
        {
            if (config == null) return null;

            SetupWindow SW = new SetupWindow() { Config = config };

            List<AudioDevice> Standartdevices = new List<AudioDevice>();
            List<AudioDevice> ASIOdevices = new List<AudioDevice>();

            SQLiteConfig cfg = SW.Config;
            switch (cfg.GetConfigValue("Device_Type"))
            {
                case "Standart":
                    SW.StandartRB.IsChecked = true;
                    break;
                case "ASIO":
                    SW.ASIORB.IsChecked = true;
                    break;
                default:
                    SW.StandartRB.IsChecked = true;
                    cfg.SetConfigValue("Device_Type", "Standart");
                    break;
            }

            try
            {
                BASS_DEVICEINFO[] Cards = Bass.BASS_GetDeviceInfos();
                if (Cards != null)
                {
                    for (int Card = 0; Card < Cards.Length; Card++)
                    {
                        if (Cards[Card] == null || Cards[Card].id == null) continue;
                        AudioDevice device = new AudioDevice();
                        device.ID = Card;
                        device.Name = Cards[Card].name ?? "";
                        device.ADID = Cards[Card].id;
                        Standartdevices.Add(device);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }

            foreach (StandartOption SO in SW.standartOptions)
            {
                if (SO == null) continue;
                SO.AudioDevices = Standartdevices;
                SO.SetDevice(cfg.GetConfigValue($"Desk_{SO.Desk}_Sound_Card"));
                string panVal = cfg.GetConfigValue($"Desk_{SO.Desk}_Pan");
                int bal = 0;
                if (panVal != null && SW.BalanceDic.TryGetValue(panVal, out bal))
                    SO.Balance = bal;
                else
                    SO.Balance = 0;
            }

            try
            {
                BASS_ASIO_DEVICEINFO[] ASIOCards = BassAsio.BASS_ASIO_GetDeviceInfos();
                if (ASIOCards != null)
                {
                    for (int Card = 0; Card < ASIOCards.Length; Card++)
                    {
                        if (ASIOCards[Card] == null || ASIOCards[Card].name == null) continue;
                        AudioDevice device = new AudioDevice();
                        device.ID = Card;
                        device.Name = ASIOCards[Card].name;
                        device.ADID = ASIOCards[Card].name;
                        ASIOdevices.Add(device);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }

            foreach (ASIO_Option SO in SW.ASIOOptions)
            {
                if (SO == null) continue;
                SO.ASIOAudioDevices = ASIOdevices;
                SO.StandartAudioDevices = Standartdevices;
                SO.SetDevice(cfg.GetConfigValue($"Desk_{SO.Desk}_ASIO_Sound_Card"), true);
                SO.SetDevice(cfg.GetConfigValue($"Desk_{SO.Desk}_ASIO_Output_Sound_Card"), false);
                SO.Channels = cfg.GetConfigValueInt($"Desk_{SO.Desk}_Channels");
            }

            if (SW.ShowDialog() == true)
            {
                SW.Result = new SetupResult();
                if (SW.StandartRB.IsChecked == true)
                {
                    SW.Result.Type = SoundType.Standart;
                    cfg.SetConfigValue("Device_Type", "Standart");
                    for (int i = 0; i < SW.standartOptions.Length; i++)
                    {
                        StandartOption optControl = SW.standartOptions[i];
                        if (optControl == null) continue;
                        DeskOptions options = optControl.Options;
                        SW.Result.Desks[i] = options;
                        if (options == null) continue;

                        cfg.SetConfigValue($"Desk_{optControl.Desk}_Sound_Card", options.DeviceName ?? string.Empty);
                        DeskOptionsStandart so = options as DeskOptionsStandart;
                        int bal = so != null ? so.Balance : 0;
                        string balName;
                        if (!SW.BalanceDicOut.TryGetValue(bal, out balName))
                            balName = "center";
                        cfg.SetConfigValue($"Desk_{optControl.Desk}_Pan", balName);
                    }
                    return SW.Result;
                }
                if (SW.ASIORB.IsChecked == true)
                {
                    SW.Result.Type = SoundType.ASIO;
                    cfg.SetConfigValue("Device_Type", "ASIO");
                    for (int i = 0; i < SW.ASIOOptions.Length; i++)
                    {
                        ASIO_Option optControl = SW.ASIOOptions[i];
                        if (optControl == null) continue;
                        DeskOptions options = optControl.Options;
                        SW.Result.Desks[i] = options;
                        if (options == null) continue;

                        DeskOptionsASIO ao = options as DeskOptionsASIO;
                        cfg.SetConfigValue($"Desk_{optControl.Desk}_ASIO_Sound_Card", options.DeviceName ?? string.Empty);
                        cfg.SetConfigValue($"Desk_{optControl.Desk}_ASIO_Output_Sound_Card",
                            ao != null ? (ao.StandartDeviceName ?? string.Empty) : string.Empty);
                        cfg.SetConfigValue($"Desk_{optControl.Desk}_Channels", optControl.Channels);
                    }
                    return SW.Result;
                }
            }
            return SW.Result;
        }

        private void Grid_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            DragMove();
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void LoadButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
            Close();
        }

        private void StandartRB_Checked(object sender, RoutedEventArgs e)
        {
            if (StandartParametersGrid != null)
                StandartParametersGrid.Visibility = Visibility.Visible;
            if (ASIOParametersGrid != null)
                ASIOParametersGrid.Visibility = Visibility.Collapsed;
        }

        private void ASIORB_Checked(object sender, RoutedEventArgs e)
        {
            if (StandartParametersGrid != null)
                StandartParametersGrid.Visibility = Visibility.Collapsed;
            if (ASIOParametersGrid != null)
                ASIOParametersGrid.Visibility = Visibility.Visible;
        }
    }
}
