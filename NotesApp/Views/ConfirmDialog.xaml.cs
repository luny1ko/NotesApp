using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace NotesApp.Views
{
    public partial class ConfirmDialog : Window
    {
        public enum DialogResultType { Yes, No, Cancel, Ok }
        public DialogResultType Result { get; private set; } = DialogResultType.Cancel;

        public ConfirmDialog(string message, string title = "Подтверждение", bool showOkOnly = false, bool hideCancel = false)
        {
            InitializeComponent();
            this.Title = title;
            TxtMessage.Text = message;

            if (showOkOnly)
            {
                BtnYes.Visibility = Visibility.Collapsed;
                BtnNo.Visibility = Visibility.Collapsed;
                BtnCancel.Visibility = Visibility.Collapsed;
                BtnOk.Visibility = Visibility.Visible;
            }
            else if (hideCancel)
            {
                BtnCancel.Visibility = Visibility.Collapsed;
            }
        }

        private void BtnYes_Click(object sender, RoutedEventArgs e)
        {
            Result = DialogResultType.Yes;
            DialogResult = true;
        }

        private void BtnNo_Click(object sender, RoutedEventArgs e)
        {
            Result = DialogResultType.No;

            // БЫЛО: DialogResult = false;
            // СТАЛО (ФИКС):
            DialogResult = true; // Говорим программе, что выбор сделан успешно!
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            Result = DialogResultType.Cancel;
            DialogResult = false;
        }

        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            Result = DialogResultType.Ok;
            DialogResult = true;
        }
    }
}
