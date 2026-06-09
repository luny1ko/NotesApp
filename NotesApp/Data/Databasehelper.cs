using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using NotesApp.Models;

namespace NotesApp.Data
{
    public static class DatabaseHelper
    {
        public static void InitializeDatabase()
        {
            // Сбрасываем пулы подключений перед инициализацией
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

            // КРИТИЧЕСКИЙ ФИКС СЕНЬОРА:
            // Если файл пустой (0 байт) после диалогов - удаляем его
            if (File.Exists(Session.CurrentDbPath))
            {
                var fileInfo = new FileInfo(Session.CurrentDbPath);
                if (fileInfo.Length == 0)
                {
                    File.Delete(Session.CurrentDbPath);
                }
            }

            using (var context = new AppDbContext())
            {
                context.Database.EnsureCreated();

                // === МАГИЯ САМОВОССТАНОВЛЕНИЯ ===
                try
                {
                    // Проверяем, реально ли существует таблица Users в файле
                    _ = context.Users.Any();
                }
                catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.Message.Contains("no such table"))
                {
                    // Если таблицы нет — значит файл базы битый или пустой. 
                    // Стираем его и создаем заново с чистой структурой!
                    context.Database.EnsureDeleted();
                    context.Database.EnsureCreated();
                }

                // Сидирование админа (если его еще нет)
                if (!context.Users.Any(u => u.Username == "admin"))
                {
                    var adminUser = new User
                    {
                        FullName = "Главный Администратор",
                        Username = "admin",
                        PasswordHash = HashPassword("admin")
                    };

                    var testProject = new Project
                    {
                        Name = "Учебный проект",
                        User = adminUser
                    };

                    var task1 = new TaskItem { Title = "Задача 1", ContentRtf = "", Project = testProject };
                    var task2 = new TaskItem { Title = "Задача 2", ContentRtf = "", Project = testProject };

                    context.Users.Add(adminUser);
                    context.Projects.Add(testProject);
                    context.Tasks.AddRange(task1, task2);

                    context.SaveChanges();
                }
            }
        }

        // ВЕРНУЛИ МЕТОД ШИФРОВАНИЯ НА МЕСТО!
        public static string HashPassword(string password)
        {
            using var sha256 = SHA256.Create();
            var bytes = Encoding.UTF8.GetBytes(password);
            var hash = sha256.ComputeHash(bytes);
            return string.Concat(hash.Select(b => b.ToString("x2")));
        }
    }
}