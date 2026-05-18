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
    public partial class InputDialog : Window
    {
        public string Answer { get; private set; } = string.Empty;

        public InputDialog(string prompt, string defaultAnswer = "")
        {
            InitializeComponent();
            TxtPrompt.Text = prompt;
            TxtInput.Text = defaultAnswer;
            TxtInput.Focus();
        }

        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            Answer = TxtInput.Text;
            DialogResult = true; // Окно закрывается с результатом "Успех"
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false; // Окно закрывается с отменой
        }
    }
}
