using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.IO;
using System.Text.Json;

namespace NotesApp.Models
{
    public class DatabaseConfigEntry
    {
        public string Name { get; set; } = string.Empty;
        public string Path { get; set; } = string.Empty;
        public string OwnerUsername { get; set; } = string.Empty;
        public bool IsShared { get; set; }
        // НОВОЕ ПОЛЕ: Флаг строгой приватности (запрет шаринга)
        public bool IsPrivate { get; set; }

    }

    public class DbConfig
    {
        public List<DatabaseConfigEntry> Databases { get; set; } = new();
    }

    public static class Session
    {
        public static int CurrentUserId { get; set; }
        public static string CurrentUserName { get; set; } = string.Empty;
        public static string CurrentFullName { get; set; } = string.Empty;
        public static string CurrentPasswordHash { get; set; } = string.Empty; // Храним хэш пароля для синхронизации!

        public static string CurrentDbPath { get; set; } = "notes.db";

        // === НАШ ШАГ 1 (ЗАМЕНИЛИ СТАРУЮ СТРОКУ "private const string ConfigFile..." НА ЭТИ ДВЕ) ===
        public static readonly string ConfigFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "db_config.json");
        public static readonly string DbPathFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "db_path.json");

        public static List<DatabaseConfigEntry> LoadDatabases()
        {
            if (File.Exists(ConfigFile)) // Использовали абсолютный путь ConfigFile
            {
                try
                {
                    string json = File.ReadAllText(ConfigFile);
                    // Настройка: игнорировать регистр букв в JSON
                    var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                    var config = JsonSerializer.Deserialize<DbConfig>(json, options);
                    return config?.Databases ?? new List<DatabaseConfigEntry>();
                }
                catch { }
            }
            return new List<DatabaseConfigEntry>();
        }

        public static void SaveDatabases(List<DatabaseConfigEntry> databases)
        {
            try
            {
                var config = new DbConfig { Databases = databases };
                string json = JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(ConfigFile, json); // Использовали абсолютный путь ConfigFile
            }
            catch { }
        }
    }
}