using System;
using System.Data;
using System.Data.SQLite;
using System.Drawing;
using System.IO;

namespace SQLite
{
    public class SQLiteDataBase : IDisposable
    {
        protected string dbFileName;
        protected SQLiteConnection Connection;
        protected SQLiteCommand Command;

        public string ErrorMsg;

        public SQLiteDataBase(string FileName = "")
        {
            dbFileName = FileName;
            Connection = new SQLiteConnection();
            Command = new SQLiteCommand();
        }

        static public SQLiteDataBase Create(string FileName, string Query)
        {
            SQLiteDataBase NewBase = new SQLiteDataBase(FileName);

            if (NewBase.CreateDB(Query))
                return NewBase;
            else
                return null;
        }

        static public SQLiteDataBase Open(string FileName)
        {
            if (File.Exists(FileName))
            {
                SQLiteDataBase NewBase = new SQLiteDataBase(FileName);

                if (NewBase.OpenDB())
                    return NewBase;
                else
                    return null;
            }
            return null;
        }

        protected bool OpenDB()
        {
            if (!File.Exists(dbFileName))
            {
                ErrorMsg = "Database file not found";
                return false;
            }

            try
            {
                try { Command?.Dispose(); } catch { }
                try { Connection?.Dispose(); } catch { }
                Connection = new SQLiteConnection("Data Source=" + dbFileName + ";Version=3;");
                Connection.Open();
                Command = new SQLiteCommand { Connection = Connection };
            }
            catch (SQLiteException ex)
            {
                ErrorMsg = ex.Message;
                return false;
            }
            return true;
        }

        protected bool CreateDB(string Query)
        {
            if (!File.Exists(dbFileName))
                SQLiteConnection.CreateFile(dbFileName);

            try
            {
                try { Command?.Dispose(); } catch { }
                try { Connection?.Dispose(); } catch { }
                Connection = new SQLiteConnection("Data Source=" + dbFileName + ";Version=3;");
                Connection.Open();
                Command = new SQLiteCommand { Connection = Connection };

                Command.CommandText = Query;
                Command.ExecuteNonQuery();
            }
            catch (SQLiteException ex)
            {
                ErrorMsg = ex.Message;
                return false;
            }
            return true;
        }

        /// <summary>
        /// Выполняет запрос. Возвращает таблицу.
        /// </summary>
        /// <param name="Query">Запрос</param>
        /// <returns></returns>
        public DataTable ReadTable(string Query)
        {
            DataTable dTable = new DataTable();

            if (Connection == null || Connection.State != ConnectionState.Open)
            {
                ErrorMsg = "Open Database";
                return null;
            }

            try
            {
                using (SQLiteDataAdapter adapter = new SQLiteDataAdapter(Query, Connection))
                    adapter.Fill(dTable);
            }
            catch (SQLiteException ex)
            {
                ErrorMsg = ex.Message;
                dTable.Dispose();
                return null;
            }

            return dTable;
        }

        /// <summary>
        /// Выдаёт количество записей в таблице с условиями
        /// </summary>
        /// <param name="Table">Имя таблицы</param>
        /// <param name="Where">Условия</param>
        /// <returns></returns>
        public int GetCount(string Table, string Where = null)
        {
            using (DataTable dTable = new DataTable())
            {
                if (Connection == null || Connection.State != ConnectionState.Open)
                {
                    ErrorMsg = "Open Database";
                    return 0;
                }

                try
                {
                    string Query = Where == null
                        ? "SELECT COUNT() AS 'C' FROM `" + Table + "`;"
                        : "SELECT COUNT() AS 'C' FROM `" + Table + "` WHERE " + Where + ";";
                    using (SQLiteDataAdapter adapter = new SQLiteDataAdapter(Query, Connection))
                        adapter.Fill(dTable);
                }
                catch (SQLiteException ex)
                {
                    ErrorMsg = ex.Message;
                    return 0;
                }

                if (dTable.Rows.Count == 0 || dTable.Rows[0].ItemArray.Length == 0)
                    return 0;
                object value = dTable.Rows[0].ItemArray[0];
                if (value == null || value == DBNull.Value) return 0;
                return Convert.ToInt32(value);
            }
        }

        /// <summary>
        /// Выполнить запрос. Возврещает true в случае удачного выполнения и false в случае ошибки
        /// </summary>
        /// <param name="Query">Запрос</param>
        /// <returns></returns>
        public bool Execute(string Query)
        {
            if (Connection == null || Connection.State != ConnectionState.Open || Command == null)
            {
                ErrorMsg = "Open connection with database";
                return false;
            }

            try
            {
                Command.Parameters.Clear();
                Command.CommandText = Query;
                Command.ExecuteNonQuery();
            }
            catch (SQLiteException ex)
            {
                ErrorMsg = ex.Message;
                return false;
            }
            return true;
        }

        /// <summary>
        /// Выполнить запрос. Возврещает true в случае удачного выполнения и false в случае ошибки
        /// </summary>
        /// <param name="Query">Запрос. Значение @BLOB заменяется на поток</param>
        /// <param name="BLOB">Поток для BLOB</param>
        /// <returns></returns>
        public bool ExecuteBLOB(string Query, Stream BLOB)
        {
            if (Connection == null || Connection.State != ConnectionState.Open || Command == null)
            {
                ErrorMsg = "Open connection with database";
                return false;
            }
            if (BLOB == null) return false;

            try
            {
                byte[] byteBLOB;
                using (MemoryStream buffer = new MemoryStream())
                {
                    if (BLOB.CanSeek) BLOB.Position = 0;
                    BLOB.CopyTo(buffer);
                    byteBLOB = buffer.ToArray();
                }

                Command.Parameters.Clear();
                Command.CommandText = Query;
                SQLiteParameter parameter = Command.Parameters.Add("@BLOB", DbType.Binary, byteBLOB.Length);
                parameter.Value = byteBLOB;
                Command.ExecuteNonQuery();
                Command.Parameters.Clear();
            }
            catch (SQLiteException ex)
            {
                ErrorMsg = ex.Message;
                try { Command?.Parameters.Clear(); } catch { }
                return false;
            }
            return true;
        }

        public long LastID
        {
            get { return Connection != null ? Connection.LastInsertRowId : 0; }
        }

        public void Dispose()
        {
            try { Command?.Dispose(); } catch { }
            try { Connection?.Dispose(); } catch { }
            Command = null;
            Connection = null;
            dbFileName = null;
            ErrorMsg = null;
        }
    }

    public class SQLiteConfig : SQLiteDataBase
    {
        public SQLiteConfig(string FileName) : base (FileName)
        {
            if (File.Exists(FileName))
            {
                OpenDB();
            }
            else
            {
                CreateDB("CREATE TABLE `config` (`id` INTEGER PRIMARY KEY AUTOINCREMENT, `name`	TEXT NOT NULL, `value` TEXT); ");
            }
        }

        public static new SQLiteConfig Open(string FileName)
        {
            return new SQLiteConfig(FileName);
        }

        //Работа с конфигом, получение значения

        private static string EscapeSql(string value)
        {
            return (value ?? "").Replace("'", "''");
        }

        private string GetConfigRaw(string name)
        {
            using (DataTable Conf = ReadTable("SELECT `value` FROM `config` WHERE `name`='" + EscapeSql(name) + "' LIMIT 1"))
            {
                if (Conf == null || Conf.Rows.Count == 0) return "";
                object value = Conf.Rows[0].ItemArray.Length > 0 ? Conf.Rows[0].ItemArray[0] : null;
                if (value == null || value == DBNull.Value) return "";
                return value.ToString();
            }
        }

        public string GetConfigValue(string name)
        {
            return GetConfigRaw(name);
        }

        public int GetConfigValueInt(string name)
        {
            int result;
            return int.TryParse(GetConfigRaw(name), out result) ? result : 0;
        }

        public bool GetConfigValueBool(string name)
        {
            string value = GetConfigRaw(name);
            return value == "1" || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
        }


        //Работа с конфигом, установка значения

        public bool SetConfigValue(string name, string value)
        {
            string safeName = EscapeSql(name);
            string safeValue = EscapeSql(value);
            if (GetCount("config", "`name`='" + safeName + "'") > 0)
                return Execute("UPDATE `config` SET `value`='" + safeValue + "' WHERE `name`='" + safeName + "';");
            else
                return Execute("INSERT INTO `config` (`name`, `value`) VALUES ('" + safeName + "','" + safeValue + "');");
        }

        public bool SetConfigValue(string name, int value)
        {
            string safeName = EscapeSql(name);
            if (GetCount("config", "`name`='" + safeName + "'") > 0)
                return Execute("UPDATE `config` SET `value`='" + value.ToString() + "' WHERE `name`='" + safeName + "'");
            else
                return Execute("INSERT INTO `config` (`name`, `value`) VALUES ('" + safeName + "','" + value.ToString() + "');");
        }

        public bool SetConfigValue(string name, bool value)
        {
            string val = value ? "1" : "0";
            string safeName = EscapeSql(name);
            if (GetCount("config", "`name`='" + safeName + "'") > 0)
                return Execute("UPDATE `config` SET `value`='" + val + "' WHERE `name`='" + safeName + "'");
            else
                return Execute("INSERT INTO `config` (`name`, `value`) VALUES ('" + safeName + "','" + val + "');");
        }
    }

    public class SQLiteLanguage : SQLiteDataBase
    {
        string Language = "ru";

        public SQLiteLanguage(string FileName)
        {
            dbFileName = FileName;
            Connection = new SQLiteConnection();
            Command = new SQLiteCommand();
        }

        public static SQLiteLanguage Open(string FileName, string Lang="ru")
        {
            if (Lang == null) Lang = "ru";

            SQLiteLanguage NewConf = new SQLiteLanguage(FileName) { Language = Lang.Length == 0 ? "ru" : Lang };
            if (Lang.Length == 0) Lang = "ru";

            bool opened;
            if (File.Exists(FileName))
                opened = NewConf.OpenDB();
            else
                opened = NewConf.CreateDB("CREATE TABLE `texts` (`id` INTEGER PRIMARY KEY AUTOINCREMENT, `class` TEXT NOT NULL, `name` TEXT NOT NULL, `text_" + Lang + "` TEXT); ");

            if (opened)
                return NewConf;

            NewConf.Dispose();
            return null;
        }

        public void AddLanguage(string LanguageName)
        {
            this.Execute("ALTER TABLE `texts` ADD COLUMN `text_" + LanguageName + "` TEXT;");
        }

        public string GetText(string Class, string TextName)
        {
            using (DataTable Conf = ReadTable("SELECT `text_" + Language + "` AS 'text' FROM `texts` WHERE `class`='" + (Class ?? "").Replace("'", "''") + "' AND `name`='" + (TextName ?? "").Replace("'", "''") + "' LIMIT 1"))
            {
                if (Conf == null) return "ERROR";
                int index = Conf.Columns.IndexOf("text");
                if (Conf.Rows.Count == 0 || index < 0) return "ERROR";
                object value = Conf.Rows[0].ItemArray[index];
                return value == null || value == DBNull.Value ? "" : value.ToString();
            }
        }
    }
}
