using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using NotesApp.Data;
using NotesApp.Models;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using MaterialDesignThemes.Wpf;

namespace NotesApp.ViewModels
{
    public partial class MainViewModel : ObservableObject
    {
        [ObservableProperty] private string _searchQuery = string.Empty;

        // НОВЫЕ СВОЙСТВА ДЛЯ 4-Х ПАНЕЛЕЙ
        [ObservableProperty] private Project? _selectedProject;
        [ObservableProperty] private TaskItem? _selectedTask;
        [ObservableProperty] private object? _selectedItem;
        [ObservableProperty] private bool _showOnlyUrgent = false;

        public ObservableCollection<Project> Projects { get; set; } = new();
        public ObservableCollection<TaskItem> FilteredTasks { get; set; } = new(); // Задачи выбранного проекта
        public SnackbarMessageQueue Notifications { get; } = new SnackbarMessageQueue(System.TimeSpan.FromSeconds(3));

        public ObservableCollection<DatabaseConfigEntry> PersonalDbs { get; set; } = new();
        public ObservableCollection<DatabaseConfigEntry> SharedDbs { get; set; } = new();
        public string LoggedInUser => Session.CurrentFullName;

        // ВИДИМОСТЬ ЭЛЕМЕНТОВ
        public System.Windows.Visibility PlaceholderVisibility => SelectedTask == null ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        public System.Windows.Visibility EditorVisibility => SelectedTask != null ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

        public MainViewModel()
        {
            LoadDataFromDb();
            LoadMenuDatabases();
        }

        // КОГДА МЕНЯЕТСЯ СТРОКА ПОИСКА - ИЩЕМ СРАЗУ
        partial void OnSearchQueryChanged(string value)
        {
            LoadDataFromDb(value);
        }

        // КОГДА КЛИКАЕМ НА ПРОЕКТ - ЗАГРУЖАЕМ ЕГО ЗАДАЧИ
        partial void OnSelectedProjectChanged(Project? value)
        {
            SelectedTask = null;
            FilteredTasks.Clear();
            if (value != null && value.Tasks != null)
            {
                foreach (var t in value.Tasks) FilteredTasks.Add(t);
            }
        }

        // КОГДА КЛИКАЕМ НА ЗАДАЧУ - ПРЯЧЕМ ПЛЕЙСХОЛДЕР, ПОКАЗЫВАЕМ РЕДАКТОР
        partial void OnSelectedTaskChanged(TaskItem? value)
        {
            OnPropertyChanged(nameof(PlaceholderVisibility));
            OnPropertyChanged(nameof(EditorVisibility));
        }

        public void LoadDataFromDb(string? filter = null)
        {
            using var db = new AppDbContext();

            // 1. ЗАПОМИНАЕМ ТЕКУЩИЙ ПРОЕКТ И ЗАДАЧУ ПЕРЕД СБРОСОМ
            int? selectedProjectId = SelectedProject?.Id;
            int? selectedTaskId = SelectedTask?.Id;

            bool isSearching = !string.IsNullOrWhiteSpace(filter);

            // Проверяем, не включен ли быстрый фильтр по дедлайнам (для пункта 9)
            bool isUrgentMode = filter == "---URGENT---" || ShowOnlyUrgent;
            string? f = isSearching && !isUrgentMode ? filter!.ToLower() : null;

            // ФИКС МГНОВЕННОГО ПЕРЕКЛЮЧЕНИЯ И ПРАВ АДМИНА
            bool isSharedDb = Session.CurrentDbPath != "notes.db";
            bool isAdmin = Session.CurrentUserName == "admin"; // Проверяем, админ ли вошел?

            IQueryable<Project> query = db.Projects.Include(p => p.Tasks);

            // Фильтруем по UserId только если база личная и зашел НЕ админ
            // (Админ в любой личной базе видит проекты всех пользователей!)
            if (!isSharedDb && !isAdmin)
            {
                query = query.Where(p => p.UserId == Session.CurrentUserId);
            }

            var allProjects = query.ToList();
            Projects.Clear();

            foreach (var proj in allProjects)
            {
                var tasks = proj.Tasks.Where(t =>
                {
                    if (isUrgentMode)
                    {
                        // Показываем только задачи на сегодня и завтра (для пункта 9)
                        return t.Deadline.HasValue &&
                               t.Deadline.Value.Date <= System.DateTime.Now.Date.AddDays(1) &&
                               t.Deadline.Value.Date >= System.DateTime.Now.Date;
                    }
                    return !isSearching ||
                        t.Title.ToLower().Contains(f!) ||
                        (t.ContentPlain != null && t.ContentPlain.ToLower().Contains(f!)) || // <-- ИЩЕМ ПО ЧИСТОМУ ТЕКСТУ
                        (t.Tags != null && t.Tags.ToLower().Contains(f!));
                })
                .OrderBy(t => t.Deadline.HasValue ? 0 : 1)
                .ThenBy(t => t.Deadline)
                .ThenByDescending(t => t.UpdatedAt)
                .ToList();

                bool projectMatches = isSearching && !isUrgentMode && proj.Name.ToLower().Contains(f!);

                if (!isSearching || isUrgentMode || projectMatches || tasks.Any())
                {
                    proj.Tasks = tasks;
                    Projects.Add(proj);
                }
            }

            // 2. ВОССТАНАВЛИВАЕМ ВЫДЕЛЕНИЕ ПРОЕКТА И ЗАДАЧИ (чтобы папки не закрывались!)
            if (selectedProjectId.HasValue)
            {
                SelectedProject = Projects.FirstOrDefault(p => p.Id == selectedProjectId.Value);
                if (SelectedProject != null && selectedTaskId.HasValue)
                {
                    SelectedTask = SelectedProject.Tasks.FirstOrDefault(t => t.Id == selectedTaskId.Value);
                }
            }


            if (isSearching && SelectedProject == null && Projects.Any())
            {
                SelectedProject = Projects.FirstOrDefault();
            }
        }
        // МЕТОД ФИЛЬТРАЦИИ И ЗАГРУЗКИ СПИСКОВ БАЗ НА ЭКРАН
        public void LoadMenuDatabases()
        {
            PersonalDbs.Clear();
            SharedDbs.Clear();

            var allDbs = Session.LoadDatabases();

            // Проверяем, является ли текущий пользователь супер-админом
            bool isAdmin = Session.CurrentUserName == "admin";

            // 1. Показываем дефолтную базу "Мои проекты" как первую личную
            PersonalDbs.Add(new DatabaseConfigEntry
            {
                Name = isAdmin ? "Основная база (Системная)" : "Основная база",
                Path = "notes.db",
                IsShared = false,
                OwnerUsername = Session.CurrentUserName
            });

            // 2. Загружаем личные базы
            if (isAdmin)
            {
                // АДМИН видит личные базы вообще всех пользователей из конфига!
                var personal = allDbs.Where(db => !db.IsShared);
                foreach (var db in personal)
                {
                    PersonalDbs.Add(new DatabaseConfigEntry
                    {
                        // Красиво подписываем владельца для админа
                        Name = $"{db.Name} [{db.OwnerUsername}]",
                        Path = db.Path,
                        IsShared = false,
                        OwnerUsername = db.OwnerUsername
                    });
                }
            }
            else
            {
                // Обычный пользователь видит только свои личные базы
                var personal = allDbs.Where(db => !db.IsShared && db.OwnerUsername == Session.CurrentUserName);
                foreach (var db in personal) PersonalDbs.Add(db);
            }

            // 3. Добавляем общие базы (видны всем всегда)
            var shared = allDbs.Where(db => db.IsShared);
            foreach (var db in shared) SharedDbs.Add(db);
        }

        // СОЗДАНИЕ ЛИЧНОЙ БД (С ЗАЩИТОЙ ОТ ДУБЛИКАТОВ ПУТИ)
        [RelayCommand]
        private void CreatePersonalDb()
        {
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "База SQLite (*.db)|*.db", FileName = "MyNotes.db" };
            if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.FileName))
            {
                var allDbs = Session.LoadDatabases();

                if (allDbs.Any(db => db.Path.ToLower() == dlg.FileName.ToLower()))
                {
                    Notifications.Enqueue("Эта база данных уже добавлена в список!");
                    return;
                }

                var nameDialog = new Views.InputDialog("Введите имя для личной БД:", "Моя база");
                if (nameDialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(nameDialog.Answer))
                {
                    // СПРАШИВАЕМ ПРО СТРОГУЮ ПРИВАТНОСТЬ (Пункт из твоих новых правок!)
                    var privateDialog = new Views.ConfirmDialog("Сделать эту базу строго приватной?\n(Её будет нельзя сделать общей)", "Защита конфиденциальности", hideCancel: true);
                    bool isPrivate = false;

                    if (privateDialog.ShowDialog() == true && privateDialog.Result == Views.ConfirmDialog.DialogResultType.Yes)
                    {
                        isPrivate = true;
                    }

                    var newDb = new DatabaseConfigEntry
                    {
                        Name = nameDialog.Answer.Trim(),
                        Path = dlg.FileName,
                        IsShared = false,
                        OwnerUsername = Session.CurrentUserName,
                        IsPrivate = isPrivate // Сохраняем флаг
                    };

                    allDbs.Add(newDb);
                    Session.SaveDatabases(allDbs);

                    LoadMenuDatabases();
                    SwitchDb(newDb);
                }
            }
        }


        // ДОБАВЛЕНИЕ/СОЗДАНИЕ ОБЩЕЙ БД (С ЗАЩИТОЙ ОТ ДУБЛИКАТОВ ПУТИ)
        [RelayCommand]
        private void CreateSharedDb()
        {
            var resultDialog = new Views.ConfirmDialog("Подключиться к существующей БД (ДА)\nили создать новую (НЕТ)?", "Добавить общую БД", hideCancel: false);
            if (resultDialog.ShowDialog() != true) return;

            string newDbPath = "";
            if (resultDialog.Result == Views.ConfirmDialog.DialogResultType.Yes)
            {
                var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "База данных SQLite (*.db)|*.db" };
                if (dlg.ShowDialog() == true) newDbPath = dlg.FileName;
            }
            else if (resultDialog.Result == Views.ConfirmDialog.DialogResultType.No)
            {
                var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "База SQLite (*.db)|*.db", FileName = "SharedNotes.db" };
                if (dlg.ShowDialog() == true) newDbPath = dlg.FileName;
            }

            if (!string.IsNullOrEmpty(newDbPath))
            {
                var allDbs = Session.LoadDatabases();

                var existingDb = allDbs.FirstOrDefault(db => db.Path.ToLower() == newDbPath.ToLower());

                if (existingDb != null)
                {
                    // КРИТИЧЕСКИЙ ФИКС БЕЗОПАСНОСТИ (Пункт из твоих новых правок!):
                    // Если база была создана как строго приватная - блокируем перенос в Общие!
                    if (existingDb.IsPrivate)
                    {
                        var errorDialog = new Views.ConfirmDialog("Ошибка доступа: эта база данных помечена как строго приватная.\nСовместный доступ запрещен!", "Нарушение безопасности", showOkOnly: true);
                        errorDialog.ShowDialog();
                        return;
                    }

                    if (!existingDb.IsShared)
                    {
                        existingDb.IsShared = true;
                        existingDb.OwnerUsername = string.Empty;

                        Session.SaveDatabases(allDbs);
                        LoadMenuDatabases();
                        SwitchDb(existingDb);

                        Notifications.Enqueue($"База '{existingDb.Name}' перенесена в Общие проекты!");
                    }
                    else
                    {
                        Notifications.Enqueue("Эта база данных уже добавлена в общий список!");
                    }
                    return;
                }

                var nameDialog = new Views.InputDialog("Введите имя для общей БД:", "Общая база");
                if (nameDialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(nameDialog.Answer))
                {
                    var newDb = new DatabaseConfigEntry { Name = nameDialog.Answer.Trim(), Path = newDbPath, IsShared = true };
                    allDbs.Add(newDb);
                    Session.SaveDatabases(allDbs);

                    LoadMenuDatabases();
                    SwitchDb(newDb);
                }
            }
        }

        // МГНОВЕННОЕ ПЕРЕКЛЮЧЕНИЕ НА ЛЮБУЮ БД (С АВТО-ПЕРЕНОСОМ ПОЛЬЗОВАТЕЛЯ!)
        [RelayCommand]
        private void SwitchDb(DatabaseConfigEntry selectedDb)
        {
            if (selectedDb == null) return;

            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

            Session.CurrentDbPath = selectedDb.Path;

            // ЗАПИСЫВАЕМ ТЕКУЩИЙ ПУТЬ В КОНФИГ
            System.IO.File.WriteAllText(Session.DbPathFile, selectedDb.Path);

            DatabaseHelper.InitializeDatabase();

            // СИНХРОНИЗАЦИЯ: Копируем пользователя с его РЕАЛЬНЫМ хэшем пароля
            using (var db = new AppDbContext())
            {
                var userInNewDb = db.Users.FirstOrDefault(u => u.Username == Session.CurrentUserName);
                if (userInNewDb == null)
                {
                    userInNewDb = new User
                    {
                        Username = Session.CurrentUserName,
                        FullName = Session.CurrentFullName,
                        PasswordHash = Session.CurrentPasswordHash // <-- ТЕПЕРЬ КОПИРУЕМ НАСТОЯЩИЙ ПАРОЛЬ!
                    };
                    db.Users.Add(userInNewDb);
                    db.SaveChanges();
                }
                Session.CurrentUserId = userInNewDb.Id;
            }

            LoadDataFromDb(SearchQuery);
            Notifications.Enqueue($"Успешно открыта база: {selectedDb.Name}");
        }

        [RelayCommand]
        private void AddProject()
        {
            var dialog = new Views.InputDialog("Введите название нового проекта:");
            if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.Answer))
            {
                using var db = new AppDbContext();

                string nameInput = dialog.Answer.Trim();

                // ФИКС РУССКИХ БУКВ В SQLITE (Загружаем имена в память C#)
                var existingNames = db.Projects
                                      .Where(p => p.UserId == Session.CurrentUserId)
                                      .Select(p => p.Name)
                                      .ToList();

                // Сравниваем средствами C# (он на 100% понимает русский регистр)
                bool exists = existingNames.Any(name => string.Equals(name.Trim(), nameInput, System.StringComparison.OrdinalIgnoreCase));

                if (exists)
                {
                    Notifications.Enqueue("Ошибка: Проект с таким названием уже существует!");
                    return;
                }

                db.Projects.Add(new Project { Name = nameInput, UserId = Session.CurrentUserId });
                db.SaveChanges();
                Notifications.Enqueue("Проект успешно создан!");
                LoadDataFromDb(SearchQuery);
            }
        }

        [RelayCommand]
        private void AddQuickTask(Project proj)
        {
            if (proj == null) return;
            var dialog = new Views.InputDialog($"Новая задача для '{proj.Name}':");
            if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.Answer))
            {
                using var db = new AppDbContext();

                string titleInput = dialog.Answer.Trim();

                // ФИКС РУССКИХ БУКВ В SQLITE (Загружаем заголовки задач проекта в память C#)
                var existingTitles = db.Tasks
                                       .Where(t => t.ProjectId == proj.Id)
                                       .Select(t => t.Title)
                                       .ToList();

                bool exists = existingTitles.Any(title => string.Equals(title.Trim(), titleInput, System.StringComparison.OrdinalIgnoreCase));

                if (exists)
                {
                    Notifications.Enqueue("Ошибка: Задача с таким названием уже есть в этом проекте!");
                    return;
                }

                db.Tasks.Add(new TaskItem { Title = titleInput, ProjectId = proj.Id, ContentRtf = "", UpdatedAt = System.DateTime.Now });
                db.SaveChanges();
                Notifications.Enqueue("Задача успешно создана!");
                LoadDataFromDb(SearchQuery);
            }
        }

        [RelayCommand]
        private void RenameProject()
        {
            if (SelectedProject == null) return;
            var dialog = new Views.InputDialog("Введите новое имя проекта:", SelectedProject.Name);
            if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.Answer))
            {
                using var db = new AppDbContext();
                string nameInput = dialog.Answer.Trim();
                var existingNames = db.Projects.Where(p => p.UserId == Session.CurrentUserId && p.Id != SelectedProject.Id).Select(p => p.Name).ToList();
                if (existingNames.Any(name => string.Equals(name.Trim(), nameInput, System.StringComparison.OrdinalIgnoreCase)))
                {
                    Notifications.Enqueue("Ошибка: Проект с таким названием уже существует!");
                    return;
                }
                var p = db.Projects.Find(SelectedProject.Id);
                if (p != null) { p.Name = nameInput; db.SaveChanges(); Notifications.Enqueue("Проект переименован!"); }
            }
            LoadDataFromDb(SearchQuery);
        }

        [RelayCommand]
        private void DeleteProject()
        {
            if (SelectedProject == null) return;
            var dialog = new Views.ConfirmDialog($"Удалить проект '{SelectedProject.Name}' и ВСЕ его задачи?", "Удаление проекта", hideCancel: true);
            if (dialog.ShowDialog() == true && dialog.Result == Views.ConfirmDialog.DialogResultType.Yes)
            {
                using var db = new AppDbContext();
                var pToDelete = db.Projects.Include(x => x.Tasks).FirstOrDefault(x => x.Id == SelectedProject.Id);
                if (pToDelete != null) { db.Projects.Remove(pToDelete); db.SaveChanges(); Notifications.Enqueue("Проект удален!"); }
                SelectedProject = null;
                LoadDataFromDb(SearchQuery);
            }
        }

        [RelayCommand]
        private void RenameTask()
        {
            if (SelectedTask == null) return;
            var dialog = new Views.InputDialog("Введите новое название задачи:", SelectedTask.Title);
            if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.Answer))
            {
                using var db = new AppDbContext();
                string titleInput = dialog.Answer.Trim();
                var existingTitles = db.Tasks.Where(t => t.ProjectId == SelectedTask.ProjectId && t.Id != SelectedTask.Id).Select(t => t.Title).ToList();
                if (existingTitles.Any(title => string.Equals(title.Trim(), titleInput, System.StringComparison.OrdinalIgnoreCase)))
                {
                    Notifications.Enqueue("Ошибка: Задача с таким названием уже есть в проекте!");
                    return;
                }
                var t = db.Tasks.Find(SelectedTask.Id);
                if (t != null) { t.Title = titleInput; db.SaveChanges(); Notifications.Enqueue("Задача переименована!"); }
            }
            LoadDataFromDb(SearchQuery);
        }

        [RelayCommand]
        private void DeleteTask()
        {
            if (SelectedTask == null) return;
            var dialog = new Views.ConfirmDialog($"Удалить задачу '{SelectedTask.Title}'?", "Удаление задачи", hideCancel: true);
            if (dialog.ShowDialog() == true && dialog.Result == Views.ConfirmDialog.DialogResultType.Yes)
            {
                using var db = new AppDbContext();
                var t = db.Tasks.Find(SelectedTask.Id);
                if (t != null) { db.Tasks.Remove(t); db.SaveChanges(); Notifications.Enqueue("Задача удалена!"); }
                SelectedTask = null;
                LoadDataFromDb(SearchQuery);
            }
        }

        [RelayCommand]
        private void ToggleTheme()
        {
            var paletteHelper = new PaletteHelper();
            var theme = paletteHelper.GetTheme();

            bool isCurrentlyDark = theme.GetBaseTheme() == BaseTheme.Dark;
            var newTheme = isCurrentlyDark ? BaseTheme.Light : BaseTheme.Dark;

            theme.SetBaseTheme(newTheme);
            paletteHelper.SetTheme(theme);

            // СОХРАНЯЕМ ВЫБОР В ФАЙЛ
            System.IO.File.WriteAllText("theme.config", newTheme == BaseTheme.Dark ? "Dark" : "Light");
        }

        public void ToggleUrgentFilter()
        {
            ShowOnlyUrgent = !ShowOnlyUrgent;

            // Если включили фильтр - ищем дедлайны. Если выключили - возвращаем обычный список.
            if (ShowOnlyUrgent)
            {
                LoadDataFromDb("---URGENT---");
            }
            else
            {
                LoadDataFromDb(SearchQuery); // Возвращаем список с учетом текущего текста в поиске
            }
        }

        [RelayCommand]
        private void Logout()
        {
            var result = System.Windows.MessageBox.Show("Вы уверены, что хотите выйти из аккаунта?", "Выход",
                System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question);

            if (result == System.Windows.MessageBoxResult.Yes)
            {
                // 1. СБРАСЫВАЕМ ПОДКЛЮЧЕНИЕ НА ДЕФОЛТНОЕ
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                Session.CurrentDbPath = "notes.db";

                // 2. Очищаем сессию полностью
                Session.CurrentUserId = 0;
                Session.CurrentUserName = string.Empty;
                Session.CurrentFullName = string.Empty;
                Session.CurrentPasswordHash = string.Empty;

                // 3. Открываем окно входа
                var login = new Views.LoginWindow();
                login.Show();

                // 4. ЖЕСТКО ЗАКРЫВАЕМ ВСЕ ОТКРЫТЫЕ ГЛАВНЫЕ ОКНА (Убиваем призраков!)
                var mainWindows = System.Windows.Application.Current.Windows.OfType<MainWindow>().ToList();
                foreach (var main in mainWindows)
                {
                    main.ForceClose();
                }
            }
        }
        [RelayCommand]
        private void SwitchToLocal()
        {
            if (Session.CurrentDbPath == "notes.db") return;

            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

            Session.CurrentDbPath = "notes.db";

            // ЗАПИСЫВАЕМ ТЕКУЩИЙ ПУТЬ В КОНФИГ (сбрасываем на дефолт)
            System.IO.File.WriteAllText(Session.DbPathFile, "notes.db");

            DatabaseHelper.InitializeDatabase();
            // ... дальше твой код восстановления пользователя и LoadData ...

            // Восстанавливаем ID текущего пользователя из локальной базы
            using (var db = new AppDbContext())
            {
                var localUser = db.Users.FirstOrDefault(u => u.Username == Session.CurrentUserName);
                if (localUser != null)
                {
                    Session.CurrentUserId = localUser.Id;
                }
            }

            // Мгновенно возвращаем личные проекты
            LoadDataFromDb(SearchQuery);
            Notifications.Enqueue("Вы вернулись в личные проекты");
        }
    }

}
