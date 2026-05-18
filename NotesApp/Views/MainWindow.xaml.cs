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

namespace NotesApp
{
    public partial class MainWindow : Window
    {
        private bool _isDirty = false;
        private bool _isUpdatingText = false;
        private TaskItem? _editingTask = null;

        public MainWindow()
        {
            InitializeComponent();
            DataContext = new MainViewModel();
        }

        private void TextEditor_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isUpdatingText)
            {
                _isDirty = true;
            }
        }

        private void TreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            // 1. Проверка перед переключением
            if (_isDirty && _editingTask != null)
            {
                var result = MessageBox.Show($"Сохранить изменения в задаче '{_editingTask.Title}'?",
                    "Несохраненные изменения", MessageBoxButton.YesNo, MessageBoxImage.Warning);

                if (result == MessageBoxResult.Yes)
                {
                    SaveTaskToDb(_editingTask);
                }
            }

            var vm = (MainViewModel)this.DataContext;
            vm.SelectedItem = e.NewValue;

            if (e.NewValue is TaskItem selectedTask)
            {
                vm.SelectedTask = selectedTask;
                _editingTask = selectedTask;

                SetRtfToEditor(selectedTask.ContentRtf);
                _isDirty = false;
            }
            else
            {
                vm.SelectedTask = null;
                _editingTask = null;
                _isUpdatingText = true;
                TextEditor.Document.Blocks.Clear();
                _isUpdatingText = false;
                _isDirty = false;
            }
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            if (_editingTask == null) return;

            SaveTaskToDb(_editingTask);
            MessageBox.Show("Успешно сохранено!");
        }

        // ВЫНЕСЛИ СОХРАНЕНИЕ В ОТДЕЛЬНЫЙ МЕТОД ДЛЯ НАДЕЖНОСТИ
        private void SaveTaskToDb(TaskItem task)
        {
            string rtf = GetRtfFromEditor();
            task.ContentRtf = rtf; // Обновляем в памяти

            using (var db = new AppDbContext())
            {
                db.Tasks.Update(task);
                db.SaveChanges();
            }
            _isDirty = false;
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            if (_isDirty && _editingTask != null)
            {
                var result = MessageBox.Show($"У вас остались несохраненные изменения в задаче '{_editingTask.Title}'. Сохранить перед выходом?",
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
        }

        private string GetRtfFromEditor()
        {
            TextRange range = new TextRange(TextEditor.Document.ContentStart, TextEditor.Document.ContentEnd);
            using (MemoryStream ms = new MemoryStream())
            {
                range.Save(ms, DataFormats.Rtf);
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
                        range.Load(ms, DataFormats.Rtf);

                        // ЖЕСТКИЙ ФИКС:
                        // Берем текущий цвет текста из темы (белый или черный) и насильно применяем ко всему документу
                        var themeForeground = FindResource("MaterialDesignBody");
                        range.ApplyPropertyValue(TextElement.ForegroundProperty, themeForeground);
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
    }
}