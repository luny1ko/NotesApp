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
        // ТОЛЬКО ОДИН РАЗ!
        [ObservableProperty] private string _searchQuery = string.Empty;

        [ObservableProperty] private TaskItem? _selectedTask;
        [ObservableProperty] private object? _selectedItem;


        public ObservableCollection<Project> Projects { get; set; } = new();

        public MainViewModel()
        {
            LoadDataFromDb();
        }

        // Команда для поиска по Enter
        [RelayCommand]
        private void Search()
        {
            LoadDataFromDb(SearchQuery);
        }

        public void LoadDataFromDb(string? filter = null)
        {
            using var db = new AppDbContext();

            // ЗАПОМИНАЕМ ОТКРЫТЫЕ ПАПКИ
            var expandedProjectIds = Projects.Where(p => p.IsExpanded).Select(p => p.Id).ToList();

            bool isSearching = !string.IsNullOrWhiteSpace(filter);
            string? f = isSearching ? filter!.ToLower() : null;

            var allProjects = db.Projects.Include(p => p.Tasks)
                                         .Where(p => p.UserId == Session.CurrentUserId)
                                         .ToList();
            Projects.Clear();

            foreach (var proj in allProjects)
            {
                var filteredTasks = proj.Tasks.Where(t =>
                    !isSearching ||
                    t.Title.ToLower().Contains(f!) ||
                    (t.ContentRtf != null && t.ContentRtf.ToLower().Contains(f!))
                ).ToList();

                bool projectMatches = isSearching && proj.Name.ToLower().Contains(f!);

                if (!isSearching || projectMatches || filteredTasks.Any())
                {
                    proj.Tasks = filteredTasks;

                    // ВОССТАНАВЛИВАЕМ СОСТОЯНИЕ ПАПОК
                    if (isSearching) proj.IsExpanded = true;
                    else if (expandedProjectIds.Contains(proj.Id)) proj.IsExpanded = true;

                    Projects.Add(proj);
                }
            }
        }

        [RelayCommand]
        private void Save(object? parameter)
        {
            if (SelectedTask == null) return;

            // parameter — это будет наша RTF строка из редактора
            if (parameter is string rtfText)
            {
                SelectedTask.ContentRtf = rtfText;
            }

            using var db = new AppDbContext();
            db.Tasks.Update(SelectedTask);
            db.SaveChanges();
            System.Windows.MessageBox.Show("Успешно сохранено в PostgreSQL!");
        }

        [RelayCommand]
        private void AddProject()
        {
            // 1. Открываем наше новое красивое окно
            var dialog = new Views.InputDialog("Введите название нового проекта:");

            // 2. Если пользователь нажал ОК и ввел текст
            if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.Answer))
            {
                using var db = new AppDbContext();

                // 3. Создаем проект, привязанный к текущему пользователю
                var newProject = new Project
                {
                    Name = dialog.Answer,
                    UserId = Session.CurrentUserId
                };

                db.Projects.Add(newProject);
                db.SaveChanges();

                // 4. Обновляем дерево (память раскрытых папок сработает)
                LoadDataFromDb();
            }
        }

        [RelayCommand]
        private void Rename()
        {
            if (SelectedItem == null) return;
            using var db = new AppDbContext();

            if (SelectedItem is Project project)
            {
                var dialog = new Views.InputDialog("Введите новое имя проекта:", project.Name);
                if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.Answer))
                {
                    var p = db.Projects.Find(project.Id);
                    if (p != null) { p.Name = dialog.Answer; db.SaveChanges(); }
                }
            }
            else if (SelectedItem is TaskItem task)
            {
                var dialog = new Views.InputDialog("Введите новое название задачи:", task.Title);
                if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.Answer))
                {
                    var t = db.Tasks.Find(task.Id);
                    if (t != null) { t.Title = dialog.Answer; db.SaveChanges(); }
                }
            }
            LoadDataFromDb();
        }

        [RelayCommand]
        private void AddTask()
        {
            using var db = new AppDbContext();

            // 1. Пытаемся понять, куда добавлять задачу
            int targetProjectId = 0;
            if (SelectedItem is Project p) targetProjectId = p.Id;
            else if (SelectedItem is TaskItem t) targetProjectId = t.ProjectId;

            // 2. Если проект не выбран, создаем или находим папку "Без проекта" (Inbox)
            if (targetProjectId == 0)
            {
                // Стало (правильно):
                var inbox = db.Projects.FirstOrDefault(x => x.Name == "Входящие" && x.UserId == Session.CurrentUserId);
                if (inbox == null)
                {
                    inbox = new Project { Name = "Входящие", UserId = Session.CurrentUserId };
                    db.Projects.Add(inbox);
                    db.SaveChanges();
                }
                targetProjectId = inbox.Id;
            }

            // 3. Вызываем наше НОВОЕ красивое окно вместо InputBox
            var dialog = new Views.InputDialog("Введите заголовок новой задачи:");

            // Если пользователь нажал ОК и ввел текст
            if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.Answer))
            {
                var newTask = new TaskItem
                {
                    Title = dialog.Answer,
                    ProjectId = targetProjectId,
                    ContentRtf = ""
                };

                db.Tasks.Add(newTask);
                db.SaveChanges();

                LoadDataFromDb(); // Обновляем дерево (память раскрытых папок сработает)
            }
        }

        [RelayCommand]
        private void Delete()
        {
            if (SelectedItem == null) return;

            using var db = new AppDbContext();

            if (SelectedItem is TaskItem task)
            {
                if (System.Windows.MessageBox.Show($"Удалить задачу '{task.Title}'?", "Удаление", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                {
                    db.Tasks.Remove(db.Tasks.Find(task.Id));
                }
            }
            else if (SelectedItem is Project project)
            {
                if (System.Windows.MessageBox.Show($"Удалить проект '{project.Name}' и ВСЕ его задачи?", "Удаление проекта", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                {
                    // Находим проект в базе со всеми его задачами и удаляем
                    var pToDelete = db.Projects.Include(x => x.Tasks).FirstOrDefault(x => x.Id == project.Id);
                    if (pToDelete != null) db.Projects.Remove(pToDelete);
                }
            }

            db.SaveChanges();
            SelectedItem = null;
            LoadDataFromDb();
        }

        [RelayCommand]
        private void Logout()
        {
            var result = System.Windows.MessageBox.Show("Вы уверены, что хотите выйти из аккаунта?", "Выход",
                System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question);

            if (result == System.Windows.MessageBoxResult.Yes)
            {
                // 1. Очищаем сессию
                NotesApp.Models.Session.CurrentUserId = 0;
                NotesApp.Models.Session.CurrentUserName = string.Empty;

                // 2. Открываем окно входа
                var login = new Views.LoginWindow();
                login.Show();

                // 3. Жестко ищем Главное окно и закрываем его
                foreach (System.Windows.Window window in System.Windows.Application.Current.Windows)
                {
                    // Ищем окно по его типу (MainWindow)
                    if (window is MainWindow)
                    {
                        window.Close();
                        break;
                    }
                }
            }
        }

        [RelayCommand]
        private void ToggleTheme()
        {
            var paletteHelper = new PaletteHelper();
            var theme = paletteHelper.GetTheme();
            theme.SetBaseTheme(theme.GetBaseTheme() == BaseTheme.Dark ? BaseTheme.Light : BaseTheme.Dark);
            paletteHelper.SetTheme(theme);

            // Оповещаем редактор, что надо обновить цвет (необязательно, если DynamicResource сработал)
        }

        public string LoggedInUser => NotesApp.Models.Session.CurrentFullName;
    }
}