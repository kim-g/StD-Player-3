using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace StD_Player_3
{
    /// <summary>
    /// Логика взаимодействия для OpenSpectacle.xaml
    /// </summary>
    public partial class OpenSpectacle : Window
    {
        private string Result = null;
        List<string> Files = new List<string>();
        Dictionary<string, string> FilesAndNames = new Dictionary<string, string>();

        public OpenSpectacle(Window DialogParentWindow)
        {
            InitializeComponent();
            Owner = DialogParentWindow;
        }

        /// <summary>
        /// Возвращает директорию со спектаклями из конфига или папку Music рядом с программой.
        /// </summary>
        internal static string ResolveMusicDirectory(string ConfiguredDir)
        {
            if (!string.IsNullOrWhiteSpace(ConfiguredDir))
                return ConfiguredDir;

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            if (string.IsNullOrWhiteSpace(baseDir))
                baseDir = Environment.CurrentDirectory;
            if (string.IsNullOrWhiteSpace(baseDir))
                return "Music";

            return System.IO.Path.Combine(baseDir, "Music");
        }

        public static string Open(Window ParentWindow, string FilesDir)
        {
            OpenSpectacle OS = new OpenSpectacle(ParentWindow);
            string dir = ResolveMusicDirectory(FilesDir);

            bool dirReady = false;
            try
            {
                if (!string.IsNullOrEmpty(dir))
                {
                    if (!Directory.Exists(dir))
                        Directory.CreateDirectory(dir);
                    dirReady = Directory.Exists(dir);
                }
            }
            catch (Exception e)
            {
                MessageBox.Show($"Ошибка создания звуковой директории\n{e.Message}");
            }

            OS.Files = new List<string>();
            if (dirReady)
            {
                try
                {
                    OS.Files = Directory.EnumerateFiles(dir, "*.sdb").ToList<string>();
                }
                catch (Exception e)
                {
                    MessageBox.Show($"Ошибка парсинга звуковой директории\n{e.Message}");
                    OS.Files = new List<string>();
                }
            }

            foreach (string FileToAdd in OS.Files)
            {
                if (string.IsNullOrEmpty(FileToAdd)) continue;
                try
                {
                    using (SQLite.MusicDB MDB = new SQLite.MusicDB(FileToAdd))
                    {
                        string baseKey = MDB.Name ?? string.Empty;
                        string fileName = System.IO.Path.GetFileName(FileToAdd);
                        if (string.IsNullOrEmpty(fileName)) fileName = FileToAdd;

                        string key = baseKey.Length > 0 ? baseKey : fileName;
                        int attempt = 0;
                        while (OS.FilesAndNames.ContainsKey(key))
                        {
                            attempt++;
                            if (baseKey.Length > 0)
                                key = baseKey + " (" + fileName + ")" +
                                    (attempt > 1 ? " #" + attempt : string.Empty);
                            else
                                key = fileName + " #" + (attempt + 1);
                        }

                        OS.FileList.Items.Add(key);
                        OS.FilesAndNames.Add(key, fileName);
                    }
                }
                catch (Exception e)
                {
                    MessageBox.Show($"Ошибка открытия файла \"{FileToAdd}\"\n{e.Message}");
                }
            }

            OS.ShowDialog();
            return OS.Result;
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void LoadButton_Click(object sender, RoutedEventArgs e)
        {
            LoadSp();
        }

        private void LoadSp()
        {
            string key = FileList.SelectedItem as string;
            if (key == null) return;

            string fileName;
            if (!FilesAndNames.TryGetValue(key, out fileName)) return;

            Result = fileName;
            Close();
        }

        private void LoadButton_Click(object sender, MouseButtonEventArgs e)
        {
            LoadSp();
        }

        private void Grid_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            this.DragMove();
        }
    }
}
