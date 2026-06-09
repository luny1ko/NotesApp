using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using NotesApp.ViewModels;
using NotesApp.Models;
using NotesApp.Data;
using NotesApp.Views; // Подключили наши кастомные окна
using System.ComponentModel;
using System.Windows.Threading;
using Microsoft.Win32;

namespace NotesApp
{
    public partial class MainWindow : Window
    {
        private bool _isDirty = false;
        private bool _isUpdatingText = false;
        public bool IsLoggingOut = false; // Флаг: выходим ли мы из аккаунта?
        private TaskItem? _editingTask = null;

        // ПЕРЕМЕННЫЕ ДЛЯ ТРЕЯ И ДЕДЛАЙНОВ
        private System.Windows.Forms.NotifyIcon _notifyIcon;
        private DispatcherTimer _deadlineTimer;

        public MainWindow()
        {
            InitializeComponent();
            DataContext = new MainViewModel();

            // 1. НАСТРАИВАЕМ ЗНАЧОК В ТРЕЕ
            _notifyIcon = new System.Windows.Forms.NotifyIcon();
            _notifyIcon.Icon = System.Drawing.SystemIcons.Information; // Системная иконка
            _notifyIcon.Text = "Управление проектами (Работает)";
            _notifyIcon.Visible = true;

            // Клик по значку в трее - развернуть приложение
            _notifyIcon.DoubleClick += (s, args) =>
            {
                this.Show();
                this.WindowState = WindowState.Normal;
            };

            // Меню по правой кнопке мыши на значке в трее
            var contextMenu = new System.Windows.Forms.ContextMenuStrip();
            contextMenu.Items.Add("Развернуть", null, (s, e) => { this.Show(); this.WindowState = WindowState.Normal; });
            contextMenu.Items.Add("Выход", null, (s, e) => { _notifyIcon.Dispose(); System.Windows.Application.Current.Shutdown(); });
            _notifyIcon.ContextMenuStrip = contextMenu;

            // 2. НАСТРАИВАЕМ ТАЙМЕР ДЕДЛАЙНОВ (Проверяет раз в минуту)
            _deadlineTimer = new DispatcherTimer();
            _deadlineTimer.Interval = System.TimeSpan.FromMinutes(1);
            _deadlineTimer.Tick += DeadlineTimer_Tick;
            _deadlineTimer.Start();
        }

        // Метод принудительного закрытия в обход трея и проверок сохранения
        public void ForceClose()
        {
            this.Closing -= Window_Closing; // 1. Отписываемся от события закрытия!
            _notifyIcon?.Dispose();         // 2. Сразу уничтожаем иконку в трее, чтобы не висела
            this.Close();                  // 3. Закрываем окно окончательно
        }

        // ЛОГИКА ПРОВЕРКИ ДЕДЛАЙНОВ
        private void DeadlineTimer_Tick(object? sender, System.EventArgs e)
        {
            if (Session.CurrentUserId == 0) return;

            using var db = new AppDbContext();

            // Расширяем диапазон: от 00:00:00 СЕГОДНЯ до 00:00:00 ПОСЛЕЗАВТРА
            var todayStart = System.DateTime.Now.Date;        // 21.05.2026 00:00:00
            var limitEnd = todayStart.AddDays(2);             // 23.05.2026 00:00:00

            var urgentTasks = db.Tasks.Where(t =>
                t.Project.UserId == Session.CurrentUserId &&
                t.Deadline.HasValue &&
                t.Deadline.Value >= todayStart &&
                t.Deadline.Value < limitEnd).ToList();

            if (urgentTasks.Any())
            {
                _notifyIcon.ShowBalloonTip(5000, "🔥 Горят дедлайны!",
                    $"У вас {urgentTasks.Count} задач(и) со сроком сдачи сегодня или завтра!",
                    System.Windows.Forms.ToolTipIcon.Warning);
            }
        }

        private void TextEditor_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isUpdatingText)
            {
                _isDirty = true;
            }
        }

        private void ListBox_SelectedTaskChanged(object sender, SelectionChangedEventArgs e)
        {
            var vm = (MainViewModel)this.DataContext;
            var selectedTask = vm.SelectedTask;

            // ФИКС ПАДЕНИЯ: Если задача удалена (стала null) — просто сбрасываем флаги изменений БЕЗ вопросов!
            if (selectedTask == null)
            {
                _editingTask = null;
                _isDirty = false;
                _isUpdatingText = true;
                TextEditor.Document.Blocks.Clear();
                _isUpdatingText = false;
                return;
            }

            // ПРОВЕРКА: Несохраненные изменения при переключении
            if (_isDirty && _editingTask != null && _editingTask.Id != selectedTask.Id)
            {
                // ИСПОЛЬЗУЕМ КРАСИВОЕ ОКНО ПОДТВЕРЖДЕНИЙ
                var resultDialog = new ConfirmDialog($"Сохранить изменения в задаче '{_editingTask.Title}'?", "Несохраненные изменения", hideCancel: true);
                if (resultDialog.ShowDialog() == true && resultDialog.Result == ConfirmDialog.DialogResultType.Yes)
                {
                    SaveTaskToDb(_editingTask);
                }
            }

            _editingTask = selectedTask;
            SetRtfToEditor(selectedTask.ContentRtf);
            _isDirty = false;

            // ФИКС СКРЕПКИ: Если файла нет — скрываем кнопку, если есть — показываем!
            if (string.IsNullOrEmpty(selectedTask.AttachedFileName))
            {
                BtnOpenFile.Visibility = Visibility.Collapsed;
            }
            else
            {
                BtnOpenFile.Visibility = Visibility.Visible;
            }
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            if (_editingTask == null) return;
            SaveTaskToDb(_editingTask);
        }

        // ВЫНЕСЛИ СОХРАНЕНИЕ В ОТДЕЛЬНЫЙ МЕТОД ДЛЯ НАДЕЖНОСТИ
        private void SaveTaskToDb(TaskItem task)
        {
            task.ContentRtf = GetRtfFromEditor();
            task.ContentPlain = GetPlainTextFromEditor(); // СОХРАНЯЕМ ЧИСТЫЙ ТЕКСТ ДЛЯ ПОИСКА
            task.UpdatedAt = System.DateTime.Now;

            using (var db = new AppDbContext())
            {
                db.Tasks.Update(task);
                db.SaveChanges();
            }
            _isDirty = false;
            var vm = (MainViewModel)this.DataContext;
            vm.Notifications.Enqueue("Изменения успешно сохранены!");
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            // ЖЕСТКИЙ ФИКС: Если мы выходим из аккаунта — трей не спрашиваем вообще!
            if (IsLoggingOut)
            {
                _notifyIcon.Dispose();
                return;
            }

            // 1. Проверка несохраненного текста
            if (_isDirty && _editingTask != null)
            {
                // ИСПОЛЬЗУЕМ КРАСИВОЕ ОКНО ПОДТВЕРЖДЕНИЙ
                var resultDialog = new ConfirmDialog($"У вас остались несохраненные изменения в задаче '{_editingTask.Title}'. Сохранить перед выходом?", "Внимание", hideCancel: true);

                if (resultDialog.ShowDialog() == true && resultDialog.Result == ConfirmDialog.DialogResultType.Yes)
                {
                    SaveTaskToDb(_editingTask);
                }
            }

            // 2. ВОПРОС: ЗАКРЫТЬ ИЛИ СВЕРНУТЬ В ТРЕЙ? (Из правок Шефа)
            // ИСПОЛЬЗУЕМ КРАСИВОЕ ОКНО ПОДТВЕРЖДЕНИЙ
            var trayDialog = new ConfirmDialog("Свернуть приложение в системный трей?\n(Нажмите 'Нет', чтобы выйти полностью)", "Выход");
            trayDialog.ShowDialog();

            if (trayDialog.Result == ConfirmDialog.DialogResultType.Cancel)
            {
                e.Cancel = true; // Отменяем закрытие
            }
            else if (trayDialog.Result == ConfirmDialog.DialogResultType.Yes)
            {
                e.Cancel = true; // Отменяем закрытие окна
                this.Hide();     // Прячем окно
                _notifyIcon.ShowBalloonTip(3000, "WorkNotes", "Приложение свернуто и следит за дедлайнами", System.Windows.Forms.ToolTipIcon.Info);
            }
            else if (trayDialog.Result == ConfirmDialog.DialogResultType.No)
            {
                // Если 'Нет' - полностью закрываем
                _notifyIcon.Dispose(); // Убираем значок из трея
                System.Windows.Application.Current.Shutdown();
            }
        }

        private string GetRtfFromEditor()
        {
            TextRange range = new TextRange(TextEditor.Document.ContentStart, TextEditor.Document.ContentEnd);
            using (MemoryStream ms = new MemoryStream())
            {
                range.Save(ms, System.Windows.DataFormats.Rtf);
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        private void SetRtfToEditor(string rtfString)
        {
            try
            {
                _isUpdatingText = true;
                TextEditor.Document.Blocks.Clear();

                if (!string.IsNullOrEmpty(rtfString))
                {
                    var byteArray = Encoding.UTF8.GetBytes(rtfString);
                    using (MemoryStream ms = new MemoryStream(byteArray))
                    {
                        TextRange range = new TextRange(TextEditor.Document.ContentStart, TextEditor.Document.ContentEnd);
                        range.Load(ms, System.Windows.DataFormats.Rtf);

                        // МАГИЯ ЗДЕСЬ: Пробегаемся по загруженному документу и убиваем жесткие цвета!
                        ClearHardcodedColors(TextEditor.Document);
                    }
                }
            }
            catch { }
            finally
            {
                _isUpdatingText = false;
            }
        }

        private void Tree_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            TreeViewItem treeViewItem = VisualUpwardSearch(e.OriginalSource as DependencyObject);
            if (treeViewItem != null)
            {
                treeViewItem.Focus();
                treeViewItem.IsSelected = true;
                e.Handled = true;
            }
        }

        static TreeViewItem VisualUpwardSearch(DependencyObject source)
        {
            while (source != null && !(source is TreeViewItem))
                source = VisualTreeHelper.GetParent(source);
            return source as TreeViewItem;
        }

        // Логика для кнопки H1 (Крупный шрифт)
        private void BtnH1_Click(object sender, RoutedEventArgs e)
        {
            if (TextEditor.Selection != null && !TextEditor.Selection.IsEmpty)
            {
                var currentSize = TextEditor.Selection.GetPropertyValue(TextElement.FontSizeProperty);

                if (currentSize is double size && size == 24.0)
                {
                    TextEditor.Selection.ApplyPropertyValue(TextElement.FontSizeProperty, 16.0);
                    TextEditor.Selection.ApplyPropertyValue(TextElement.FontWeightProperty, FontWeights.Normal);
                }
                else
                {
                    TextEditor.Selection.ApplyPropertyValue(TextElement.FontSizeProperty, 24.0);
                    TextEditor.Selection.ApplyPropertyValue(TextElement.FontWeightProperty, FontWeights.Bold);
                }
                _isDirty = true;
            }
        }

        // Логика для кнопки H2 (Средний шрифт)
        private void BtnH2_Click(object sender, RoutedEventArgs e)
        {
            if (TextEditor.Selection != null && !TextEditor.Selection.IsEmpty)
            {
                var currentSize = TextEditor.Selection.GetPropertyValue(TextElement.FontSizeProperty);

                if (currentSize is double size && size == 18.0)
                {
                    TextEditor.Selection.ApplyPropertyValue(TextElement.FontSizeProperty, 16.0);
                    TextEditor.Selection.ApplyPropertyValue(TextElement.FontWeightProperty, FontWeights.Normal);
                }
                else
                {
                    TextEditor.Selection.ApplyPropertyValue(TextElement.FontSizeProperty, 18.0);
                    TextEditor.Selection.ApplyPropertyValue(TextElement.FontWeightProperty, FontWeights.Bold);
                }
                _isDirty = true;
            }
        }

        // Клик по кнопке "Горящие дедлайны"
        private void ToggleUrgent_Click(object sender, MouseButtonEventArgs e)
        {
            var vm = (MainViewModel)this.DataContext;
            vm.ToggleUrgentFilter();
        }
        // --- МЕТОДЫ ДЛЯ СБРОСА ЖЕСТКИХ ЦВЕТОВ RTF ---
        private void ClearHardcodedColors(FlowDocument doc)
        {
            foreach (var block in doc.Blocks)
            {
                ClearElementColors(block);
            }
        }

        private void ClearElementColors(TextElement element)
        {
            if (element == null) return;

            element.ClearValue(TextElement.ForegroundProperty);
            element.ClearValue(TextElement.BackgroundProperty);

            if (element is Paragraph p)
            {
                foreach (var inline in p.Inlines) ClearElementColors(inline);
            }
            else if (element is Span span) // Underline наследуется от Span, так что он тоже очистится!
            {
                // Если RTF жестко задал цвет самой линии подчеркивания - стираем и его
                if (span is Underline) span.ClearValue(Inline.TextDecorationsProperty);

                foreach (var inline in span.Inlines) ClearElementColors(inline);
            }
            else if (element is List list)
            {
                foreach (var listItem in list.ListItems)
                {
                    foreach (var block in listItem.Blocks) ClearElementColors(block);
                }
            }
        }
        private string GetPlainTextFromEditor()
        {
            return new TextRange(TextEditor.Document.ContentStart, TextEditor.Document.ContentEnd).Text;
        }
        // === ЛОГИКА ФАЙЛОВ ===
        private void BtnAttach_Click(object sender, RoutedEventArgs e)
        {
            if (_editingTask == null) return;

            // Явно указали Microsoft.Win32.
            var dlg = new Microsoft.Win32.OpenFileDialog();

            if (dlg.ShowDialog() == true)
            {
                string targetDir = System.IO.Path.Combine(System.AppDomain.CurrentDomain.BaseDirectory, "Attachments");
                if (!System.IO.Directory.Exists(targetDir)) System.IO.Directory.CreateDirectory(targetDir);

                string fileName = System.IO.Path.GetFileName(dlg.FileName);
                string newPath = System.IO.Path.Combine(targetDir, System.Guid.NewGuid().ToString().Substring(0, 8) + "_" + fileName);

                System.IO.File.Copy(dlg.FileName, newPath);

                _editingTask.AttachedFileName = fileName;
                _editingTask.AttachedFilePath = newPath;
                _isDirty = true;

                System.Windows.MessageBox.Show($"Файл '{fileName}' успешно прикреплен!"); // Явно указали System.Windows.

                // ХИТРЫЙ СЕНЬОР-ФИКС ОБХОДА OnPropertyChanged:
                // Мы просто переприсваиваем задачу саму себе, чтобы WPF увидел изменения и обновил интерфейс!
                var vm = (MainViewModel)this.DataContext;
                var currentTask = vm.SelectedTask;
                // Показываем кнопку файла на экране сразу после прикрепления
                BtnOpenFile.Visibility = Visibility.Visible;
                vm.SelectedTask = null;
                vm.SelectedTask = currentTask;
            }
        }

        private void BtnOpenFile_Click(object sender, RoutedEventArgs e)
        {
            if (_editingTask != null && !string.IsNullOrEmpty(_editingTask.AttachedFilePath))
            {
                if (System.IO.File.Exists(_editingTask.AttachedFilePath))
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_editingTask.AttachedFilePath) { UseShellExecute = true });
                }
                else System.Windows.MessageBox.Show("Файл не найден на диске!"); // Явно указали System.Windows.
            }
        }

        // === ЛОГИКА ОБЩИХ БАЗ ДАННЫХ ===
        private void SharedDb_Click(object sender, MouseButtonEventArgs e)
        {
            // Здесь мы используем наше новое крутое окно подтверждений!
            var resultDialog = new Views.ConfirmDialog("Подключиться к существующей Общей БД (ДА)\nили создать новую (НЕТ)?", "Общие проекты", hideCancel: false);
            resultDialog.ShowDialog();

            string newDbPath = "";
            if (resultDialog.Result == Views.ConfirmDialog.DialogResultType.Yes)
            {
                // Явно указали Microsoft.Win32.
                var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "База SQLite (*.db)|*.db" };
                if (dlg.ShowDialog() == true) newDbPath = dlg.FileName;
            }
            else if (resultDialog.Result == Views.ConfirmDialog.DialogResultType.No)
            {
                // Явно указали Microsoft.Win32.
                var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "База SQLite (*.db)|*.db", FileName = "SharedNotes.db" };
                if (dlg.ShowDialog() == true) newDbPath = dlg.FileName;
            }

            if (!string.IsNullOrEmpty(newDbPath))
            {
                System.IO.File.WriteAllText("db_path.json", newDbPath);
                Session.CurrentDbPath = newDbPath;

                Data.DatabaseHelper.InitializeDatabase();

                System.Windows.MessageBox.Show("База данных изменена! Пожалуйста, авторизуйтесь заново."); // Явно указали System.Windows.

                Session.CurrentUserId = 0;
                var login = new Views.LoginWindow();
                login.Show();
                this.ForceClose();
            }
        }
    }
}