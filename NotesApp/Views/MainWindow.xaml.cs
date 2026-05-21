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
using System.ComponentModel;
using System.Windows.Threading; // Для таймера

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
            _notifyIcon.Icon = System.Drawing.SystemIcons.Information; // Системная иконка (можно свою .ico)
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
            if (Session.CurrentUserId == 0) return; // Если не авторизован - не проверяем

            using var db = new AppDbContext();

            // Ищем задачи, дедлайн которых наступает ЗАВТРА (остался 1 день)
            var tomorrow = System.DateTime.Now.Date.AddDays(1);

            var urgentTasks = db.Tasks.Where(t =>
                t.Project.UserId == Session.CurrentUserId &&
                t.Deadline.HasValue &&
                t.Deadline.Value.Date == tomorrow).ToList();

            if (urgentTasks.Any())
            {
                // Показываем стандартное всплывающее уведомление Windows
                _notifyIcon.ShowBalloonTip(5000, "🔥 Горят дедлайны!",
                    $"У вас {urgentTasks.Count} задач(и), которые нужно сдать завтра!",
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
                var result = System.Windows.MessageBox.Show($"Сохранить изменения в задаче '{_editingTask.Title}'?",
                    "Несохраненные изменения", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (result == MessageBoxResult.Yes) SaveTaskToDb(_editingTask);
            }

            _editingTask = selectedTask;
            SetRtfToEditor(selectedTask.ContentRtf);
            _isDirty = false;
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            if (_editingTask == null) return;

            SaveTaskToDb(_editingTask);
            
        }

        // ВЫНЕСЛИ СОХРАНЕНИЕ В ОТДЕЛЬНЫЙ МЕТОД ДЛЯ НАДЕЖНОСТИ
        private void SaveTaskToDb(TaskItem task)
        {
            string rtf = GetRtfFromEditor();
            task.ContentRtf = rtf;
            task.UpdatedAt = System.DateTime.Now;

            using (var db = new AppDbContext())
            {
                db.Tasks.Update(task);
                db.SaveChanges();
            }
            _isDirty = false;

            // ВМЕСТО MESSAGEBOX ВЫЗЫВАЕМ СНЭКБАР (ТОСТ)
            var vm = (MainViewModel)this.DataContext;
            vm.Notifications.Enqueue("Изменения успешно сохранены!");
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            // 1. Проверка несохраненного текста
            if (_isDirty && _editingTask != null)
            {
                if (IsLoggingOut)
                {
                    _notifyIcon.Dispose(); // Убиваем иконку в трее
                    return; // Закрываем окно СРАЗУ без лишних вопросов!
                }
                var result = System.Windows.MessageBox.Show($"У вас остались несохраненные изменения в задаче '{_editingTask.Title}'. Сохранить перед выходом?",
                    "Внимание", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);

                if (result == MessageBoxResult.Cancel)
                {
                    e.Cancel = true;
                    return;
                }
                else if (result == MessageBoxResult.Yes)
                {
                    SaveTaskToDb(_editingTask);
                }
            }

            // 2. ВОПРОС: ЗАКРЫТЬ ИЛИ СВЕРНУТЬ В ТРЕЙ? (Из правок Шефа)
            var trayResult = System.Windows.MessageBox.Show("Свернуть приложение в системный трей? (Нажмите 'Нет', чтобы выйти полностью)",
                "Выход", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);

            if (trayResult == MessageBoxResult.Cancel)
            {
                e.Cancel = true; // Отменяем закрытие
            }
            else if (trayResult == MessageBoxResult.Yes)
            {
                e.Cancel = true; // Отменяем закрытие окна
                this.Hide();     // Прячем окно
                _notifyIcon.ShowBalloonTip(3000, "WorkNotes", "Приложение свернуто и следит за дедлайнами", System.Windows.Forms.ToolTipIcon.Info);
            }
            else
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
                // ДОБАВИЛИ System.Windows.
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
                        // ДОБАВИЛИ System.Windows.
                        range.Load(ms, System.Windows.DataFormats.Rtf);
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
        // Логика для кнопки H1 (Крупный жирный шрифт)
        private void BtnH1_Click(object sender, RoutedEventArgs e)
        {
            if (TextEditor.Selection != null && !TextEditor.Selection.IsEmpty)
            {
                // Проверяем текущий размер выделенного текста
                var currentSize = TextEditor.Selection.GetPropertyValue(TextElement.FontSizeProperty);

                if (currentSize is double size && size == 24.0)
                {
                    // ВЫКЛЮЧАЕМ заголовок (возвращаем размер 16 и обычный шрифт)
                    TextEditor.Selection.ApplyPropertyValue(TextElement.FontSizeProperty, 16.0);
                    TextEditor.Selection.ApplyPropertyValue(TextElement.FontWeightProperty, FontWeights.Normal);
                }
                else
                {
                    // ВКЛЮЧАЕМ заголовок H1
                    TextEditor.Selection.ApplyPropertyValue(TextElement.FontSizeProperty, 24.0);
                    TextEditor.Selection.ApplyPropertyValue(TextElement.FontWeightProperty, FontWeights.Bold);
                }
                _isDirty = true;
            }
        }

        private void BtnH2_Click(object sender, RoutedEventArgs e)
        {
            if (TextEditor.Selection != null && !TextEditor.Selection.IsEmpty)
            {
                var currentSize = TextEditor.Selection.GetPropertyValue(TextElement.FontSizeProperty);

                if (currentSize is double size && size == 18.0)
                {
                    // ВЫКЛЮЧАЕМ заголовок H2
                    TextEditor.Selection.ApplyPropertyValue(TextElement.FontSizeProperty, 16.0);
                    TextEditor.Selection.ApplyPropertyValue(TextElement.FontWeightProperty, FontWeights.Normal);
                }
                else
                {
                    // ВКЛЮЧАЕМ заголовок H2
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
            vm.ToggleUrgentFilter(); // Вызываем метод напрямую без посредников!
        }
    }
}