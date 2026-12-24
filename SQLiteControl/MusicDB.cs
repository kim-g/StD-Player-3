using System.Collections.Generic;
using SQLite;
using System.Data;
using System.Data.SQLite;
using System.IO;
using System;
using System.Globalization;

namespace SQLite
{
    public class MusicDB : SQLiteDataBase
    {
        const string CreationQuery = @"BEGIN TRANSACTION;
CREATE TABLE IF NOT EXISTS `info` (
	`id`	INTEGER PRIMARY KEY AUTOINCREMENT,
	`name`	TEXT,
	`description`	TEXT,
	`version`	INTEGER DEFAULT 1,
	`last_d_1`	INTEGER,
	`last_d_2`	INTEGER
);
CREATE TABLE IF NOT EXISTS `files` (
	`id`	INTEGER PRIMARY KEY AUTOINCREMENT,
	`title`	TEXT,
	`comment`	TEXT,
	`cycle`	INTEGER,
	`file`	BLOB
);
CREATE TABLE IF NOT EXISTS `desk` (
	`id`	INTEGER PRIMARY KEY AUTOINCREMENT,
	`desk_n`	INTEGER,
	`number`	TEXT,
	`file`	INTEGER,
	`title`	TEXT,
	`order`	INTEGER
);
COMMIT;";
        readonly CultureInfo EnCI = new CultureInfo("en-US");

        public MusicDB(string FileName) : base (FileName)
        {
            if (File.Exists(FileName))
                OpenDB();
            else
            {
                CreateDB(CreationQuery);
                Initiate();
            }
        }

        /// <summary>
        /// Название спектакля
        /// </summary>
        public string Name
        {
            get
            {
                using (DataTable DT = ReadTable("SELECT name FROM info ORDER BY id DESC LIMIT 1"))
                {
                    if (DT == null || DT.Rows.Count == 0)
                    {
                        Initiate();
                        return "";
                    }
                    return SafeString(DT.Rows[0].ItemArray.Length > 0 ? DT.Rows[0].ItemArray[0] : null);
                }
            }
            set
            {
                Execute("UPDATE info SET name='" + EscapeSql(value) + "'");
            }
        }

        /// <summary>
        /// Комментарий к спектаклю
        /// </summary>
        public string Comment
        {
            get
            {
                using (DataTable DT = ReadTable("SELECT description FROM info ORDER BY id DESC LIMIT 1"))
                {
                    if (DT == null || DT.Rows.Count == 0)
                    {
                        Initiate();
                        return "";
                    }
                    return SafeString(DT.Rows[0].ItemArray.Length > 0 ? DT.Rows[0].ItemArray[0] : null);
                }
            }
            set
            {
                Execute("UPDATE info SET description='" + EscapeSql(value) + "'");
            }
        }

        private static string EscapeSql(string value)
        {
            return (value ?? "").Replace("'", "''");
        }

        private static string SafeString(object value)
        {
            if (value == null || value == DBNull.Value) return "";
            return value.ToString();
        }

        private static byte[] SafeBytes(object value)
        {
            byte[] bytes = value as byte[];
            return bytes ?? new byte[0];
        }

        private static bool SafeCycle(object value)
        {
            if (value == null || value == DBNull.Value) return false;
            string text = value.ToString();
            if (text == "1") return true;
            return string.Equals(text, "true", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Производит загрузку всех дек за один запрос без конкурентного доступа к соединению
        /// </summary>
        public Dictionary<byte, List<MusicTrack>> LoadAllDesks(Action<int, int> progress = null)
        {
            var result = new Dictionary<byte, List<MusicTrack>>
            {
                { 1, new List<MusicTrack>() },
                { 2, new List<MusicTrack>() },
                { 3, new List<MusicTrack>() }
            };

            const string query = @"SELECT desk.desk_n, desk.number, files.file, 
	case when desk.title='' then files.title else desk.title end title, files.cycle  
FROM files INNER JOIN desk ON (desk.file = files.id) 
WHERE desk.desk_n IN (1, 2, 3) 
ORDER BY desk.desk_n, desk.`order`";

            int total = 0;
            try
            {
                if (Connection == null || Connection.State != ConnectionState.Open)
                {
                    progress?.Invoke(0, 0);
                    return result;
                }

                using (SQLiteCommand countCmd = new SQLiteCommand(
                    "SELECT COUNT(*) FROM files INNER JOIN desk ON (desk.file = files.id) WHERE desk.desk_n IN (1, 2, 3)",
                    Connection))
                {
                    object countResult = countCmd.ExecuteScalar();
                    if (countResult != null && countResult != DBNull.Value)
                        total = Convert.ToInt32(countResult, EnCI);
                }
            }
            catch (Exception ex)
            {
                ErrorMsg = ex.Message;
                total = 0;
            }

            progress?.Invoke(0, total);

            try
            {
                if (Connection == null || Connection.State != ConnectionState.Open)
                    return result;

                using (SQLiteCommand cmd = new SQLiteCommand(query, Connection))
                using (SQLiteDataReader reader = cmd.ExecuteReader())
                {
                    int done = 0;
                    while (reader.Read())
                    {
                        byte deskN = Convert.ToByte(reader.GetValue(0), EnCI);
                        string number = reader.IsDBNull(1) ? "" : SafeString(reader.GetValue(1));
                        byte[] rawBytes = reader.IsDBNull(2) ? new byte[0] : SafeBytes(reader.GetValue(2));
                        string title = reader.IsDBNull(3) ? "" : SafeString(reader.GetValue(3));
                        bool cycle = !reader.IsDBNull(4) && SafeCycle(reader.GetValue(4));

                        MusicTrack mt = new MusicTrack(rawBytes, number, title, cycle);
                        if (result.TryGetValue(deskN, out List<MusicTrack> list))
                            list.Add(mt);
                        else
                            mt.Dispose();

                        done++;
                        progress?.Invoke(done, total > 0 ? total : done);
                    }
                }
            }
            catch (Exception ex)
            {
                ErrorMsg = ex.Message;
            }

            return result;
        }

        /// <summary>
        /// Производит загрузку деки
        /// </summary>
        /// <param name="DeskN"></param>
        /// <returns></returns>
        public List<MusicTrack> LoadDesk(byte DeskN)
        {
            List<MusicTrack> DeskList = new List<MusicTrack>();

            using (DataTable DeskData = ReadTable(@"SELECT desk.id, desk.number, files.file, 
	case when desk.title='' then files.title else desk.title end title, files.cycle  
FROM files INNER JOIN desk ON (desk.file = files.id) 
WHERE desk.desk_n = " + DeskN.ToString(EnCI) + @" 
ORDER BY desk.`order`"))
            {
                if (DeskData == null) return DeskList;

                foreach (DataRow row in DeskData.Rows)
                {
                    object[] values = row.ItemArray;
                    if (values == null || values.Length < 5) continue;

                    byte[] rawBytes = SafeBytes(values[2]);
                    MusicTrack MT = new MusicTrack(rawBytes,
                        SafeString(values[1]), SafeString(values[3]), SafeCycle(values[4]));
                    DeskList.Add(MT);
                }
            }

            return DeskList;
        }

        /// <summary>
        /// Выдаёт список файлов в таблице files
        /// </summary>
        /// <returns></returns>
        public List<MusicFile> GetFiles(string Where = null)
        {
            List<MusicFile> Result = new List<MusicFile>();
            string WhereCase = Where == null ? "" : $" WHERE {Where}";
            using (DataTable DT = ReadTable($"SELECT `id`, `title`, `comment`, `cycle` FROM `files`{WhereCase};"))
            {
                if (DT == null) return Result;

                int idIndex = DT.Columns.IndexOf("id");
                int titleIndex = DT.Columns.IndexOf("title");
                int commentIndex = DT.Columns.IndexOf("comment");
                int cycleIndex = DT.Columns.IndexOf("cycle");
                if (idIndex < 0 || titleIndex < 0 || commentIndex < 0 || cycleIndex < 0)
                    return Result;

                foreach (DataRow row in DT.Rows)
                {
                    object[] values = row.ItemArray;
                    MusicFile MF = new MusicFile(this,
                        Convert.ToInt32(values[idIndex], EnCI),
                        SafeString(values[titleIndex]),
                        SafeString(values[commentIndex]),
                        SafeCycle(values[cycleIndex]));
                    Result.Add(MF);
                }
            }

            return Result;
        }

        /// <summary>
        /// Позволяет получить все треки определённой деки
        /// </summary>
        /// <param name="Desk"></param>
        /// <param name="Where"></param>
        /// <returns></returns>
        public List<Track> GetTracks(int Desk, string Where=null)
        {
            List<Track> Result = new List<Track>();

            string WhereCase = Where == null ? $" WHERE `desk_n`={Desk}" : $" WHERE `desk_n`={Desk} AND {Where}";
            using (DataTable DT = ReadTable($"SELECT `id`, `number`, `file`, `title`, `order` FROM `desk`{WhereCase} ORDER BY `order`;"))
            {
                if (DT == null) return Result;

                int idIndex = DT.Columns.IndexOf("id");
                int numberIndex = DT.Columns.IndexOf("number");
                int fileIndex = DT.Columns.IndexOf("file");
                int titleIndex = DT.Columns.IndexOf("title");
                int orderIndex = DT.Columns.IndexOf("order");
                if (idIndex < 0 || numberIndex < 0 || fileIndex < 0 ||
                    titleIndex < 0 || orderIndex < 0)
                    return Result;

                foreach (DataRow row in DT.Rows)
                {
                    object[] values = row.ItemArray;
                    Track track = new Track(this,
                        Convert.ToInt32(values[idIndex], EnCI),
                        Desk,
                        SafeString(values[numberIndex]),
                        SafeString(values[titleIndex]),
                        Convert.ToInt32(values[fileIndex], EnCI),
                        Convert.ToInt32(values[orderIndex], EnCI)
                        );
                    Result.Add(track);
                }
            }

            return Result;
        }

        /// <summary>
        /// Инициация новой базы с нужной информацией о названии и комментарии
        /// </summary>
        public void Initiate()
        {
            Execute("INSERT INTO `info`(`name`, `description`) VALUES ('', '');");
        }

        /// <summary>
        /// Показывает, имеется ли номер на треке
        /// </summary>
        /// <param name="Number">Номер трека</param>
        /// <param name="Desk">Номер деки</param>
        /// <returns></returns>
        public bool NumberExists(string Number, int Desk)
        {
            return NumberExists(Number, Desk, 0);
        }

        /// <summary>
        /// Показывает, имеется ли номер на треке
        /// </summary>
        /// <param name="Number">Номер трека</param>
        /// <param name="Desk">Номер деки</param>
        /// <param name="TrackToExclude">ID трека, который нужно игнорировать (0 - ничего не игнорировать)</param>
        /// <returns></returns>
        public bool NumberExists(string Number, int Desk, long TrackToExclude)
        {
            string Condition = TrackToExclude == 0 ? "" : $" AND (`id`<>{TrackToExclude})";
            return GetCount("desk", $"(`desk_n`={Desk}) AND (`number`=\"{Number}\"){Condition}") > 0;
        }
    }
}
