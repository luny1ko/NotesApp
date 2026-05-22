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

        public string LoggedInUser => Session.CurrentFullName;

        // ВИДИМОСТЬ ЭЛЕМЕНТОВ
        public System.Windows.Visibility PlaceholderVisibility => SelectedTask == null ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        public System.Windows.Visibility EditorVisibility => SelectedTask != null ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

        public MainViewModel()
        {
            LoadDataFromDb();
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

            var allProjects = db.Projects.Include(p => p.Tasks)
                                         .Where(p => p.UserId == Session.CurrentUserId)
                                         .ToList();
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
                           (t.ContentRtf != null && t.ContentRtf.ToLower().Contains(f!)) ||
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
        private void Rename()
        {
            using var db = new AppDbContext();

            if (SelectedTask != null)
            {
                var dialog = new Views.InputDialog("Введите новое название задачи:", SelectedTask.Title);
                if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.Answer))
                {
                    string titleInput = dialog.Answer.Trim();

                    // ФИКС: Проверка в памяти C#
                    var existingTitles = db.Tasks
                                           .Where(t => t.ProjectId == SelectedTask.ProjectId && t.Id != SelectedTask.Id)
                                           .Select(t => t.Title)
                                           .ToList();

                    bool exists = existingTitles.Any(title => string.Equals(title.Trim(), titleInput, System.StringComparison.OrdinalIgnoreCase));

                    if (exists)
                    {
                        Notifications.Enqueue("Ошибка: Задача с таким названием уже есть в проекте!");
                        return;
                    }

                    var t = db.Tasks.Find(SelectedTask.Id);
                    if (t != null)
                    {
                        t.Title = titleInput;
                        db.SaveChanges();
                        Notifications.Enqueue("Задача переименована!");
                    }
                }
            }
            else if (SelectedProject != null)
            {
                var dialog = new Views.InputDialog("Введите новое имя проекта:", SelectedProject.Name);
                if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.Answer))
                {
                    string nameInput = dialog.Answer.Trim();

                    // ФИКС: Проверка в памяти C#
                    var existingNames = db.Projects
                                          .Where(p => p.UserId == Session.CurrentUserId && p.Id != SelectedProject.Id)
                                          .Select(p => p.Name)
                                          .ToList();

                    bool exists = existingNames.Any(name => string.Equals(name.Trim(), nameInput, System.StringComparison.OrdinalIgnoreCase));

                    if (exists)
                    {
                        Notifications.Enqueue("Ошибка: Проект с таким названием уже существует!");
                        return;
                    }

                    var p = db.Projects.Find(SelectedProject.Id);
                    if (p != null)
                    {
                        p.Name = nameInput;
                        db.SaveChanges();
                        Notifications.Enqueue("Проект переименован!");
                    }
                }
            }
            LoadDataFromDb(SearchQuery);
        }

        [RelayCommand]
        private void Delete()
        {
            using var db = new AppDbContext();

            if (SelectedTask != null)
            {
                // Заменили на кастомное окно
                var dialog = new Views.ConfirmDialog($"Удалить задачу '{SelectedTask.Title}'?", "Удаление задачи", hideCancel: true);
                if (dialog.ShowDialog() == true && dialog.Result == Views.ConfirmDialog.DialogResultType.Yes)
                {
                    var t = db.Tasks.Find(SelectedTask.Id);
                    if (t != null) db.Tasks.Remove(t);
                    Notifications.Enqueue("Задача удалена!");
                }
            }
            else if (SelectedProject != null)
            {
                // Заменили на кастомное окно
                var dialog = new Views.ConfirmDialog($"Удалить проект '{SelectedProject.Name}' и ВСЕ его задачи?", "Удаление проекта", hideCancel: true);
                if (dialog.ShowDialog() == true && dialog.Result == Views.ConfirmDialog.DialogResultType.Yes)
                {
                    var pToDelete = db.Projects.Include(x => x.Tasks).FirstOrDefault(x => x.Id == SelectedProject.Id);
                    if (pToDelete != null) db.Projects.Remove(pToDelete);
                    Notifications.Enqueue("Проект удален!");
                }
            }

            db.SaveChanges();
            SelectedTask = null;
            LoadDataFromDb(SearchQuery);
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
            LoadDataFromDb(ShowOnlyUrgent ? "---URGENT---" : SearchQuery);
        }

        [RelayCommand]
        private void Logout()
        {
            var dialog = new Views.ConfirmDialog("Вы уверены, что хотите выйти из аккаунта?", "Выход из аккаунта", hideCancel: true);

            if (dialog.ShowDialog() == true && dialog.Result == Views.ConfirmDialog.DialogResultType.Yes)
            {
                Session.CurrentUserId = 0;
                Session.CurrentUserName = string.Empty;
                Session.CurrentFullName = string.Empty;
                var login = new Views.LoginWindow();
                login.Show();

                // 3. И ТОЛЬКО ПОТОМ ЖЕСТКО ЗАКРЫВАЕМ ГЛАВНОЕ ОКНО
                foreach (System.Windows.Window window in System.Windows.Application.Current.Windows)
                {
                    if (window is MainWindow main)
                    {
                        main.ForceClose(); 
                        break;
                    }
                }
            }
        }
    }
}