using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace StD_Player_3
{
    /// <summary>
    /// Сохраняет и передаёт настройки аппаратной части деки в режиме ASIO
    /// </summary>
    public class DeskOptionsASIO: DeskOptions
    {
        public byte ChannelsNumber = 8;
        
        /// <summary>
        /// Список выводных каналов
        /// </summary>
        public bool[] OutputChannels { get; set; }

        /// <summary>
        /// Номер устройства воспроизведения в списке устройств
        /// </summary>
        public int StandartDeviceID { get; set; }

        /// <summary>
        /// Имя устройства воспроизведения для БД
        /// </summary>
        public string StandartDeviceName { get; set; }

        public DeskOptionsASIO(byte Number = 8)
        {
            ChannelsNumber = Number;
            OutputChannels = new bool[Number];
        }

        /// <summary>
        /// Получение списка номеров каналов для вывода
        /// </summary>
        /// <returns></returns>
        public int[] GetChannels()
        {
            List<int> channels = new List<int>();
            if (OutputChannels == null) return channels.ToArray();

            int limit = Math.Min(OutputChannels.Length, Math.Min((int)ChannelsNumber, 32));
            for (int i = 0; i < limit; i++)
                if (OutputChannels[i])
                    channels.Add(i);
            return channels.ToArray();
        }

        /// <summary>
        /// Выдаёт список каналов в виде числа
        /// </summary>
        /// <returns></returns>        
        public int ChannelsToInt()
        {
            if (OutputChannels == null) return 0;

            int result = 0;
            int limit = Math.Min(OutputChannels.Length, Math.Min((int)ChannelsNumber, 32));
            for (int i = 0; i < limit; i++)
                if (OutputChannels[i])
                    result |= 1 << i;
            return result;
        }
    }
}
