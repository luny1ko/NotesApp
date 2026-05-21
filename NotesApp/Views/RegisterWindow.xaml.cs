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
using NotesApp.Data;

namespace NotesApp.Views
{
    public partial class RegisterWindow : Window
    {
        public RegisterWindow()
        {
            InitializeComponent();
        }

        private void BtnConfirmRegister_Click(object sender, RoutedEventArgs e)
        {
            string fullName = TxtFullName.Text; // Получаем ФИО
            string user = TxtNewUser.Text;
            string pass = TxtNewPass.Password;

            if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(pass) || string.IsNullOrWhiteSpace(fullName))
            {
                System.Windows.MessageBox.Show("Заполните все поля!");
                return;
            }

            using (var db = new AppDbContext())
            {
                if (db.Users.Any(u => u.Username == user))
                {
                    System.Windows.MessageBox.Show("Этот логин уже занят!");
                    return;
                }

                var newUser = new NotesApp.Models.User
                {
                    FullName = fullName, // Сохраняем ФИО в базу
                    Username = user,
                    PasswordHash = DatabaseHelper.HashPassword(pass)
                };

                db.Users.Add(newUser);
                db.SaveChanges();
                var successDialog = new ConfirmDialog("Успешная регистрация! Теперь войдите с вашими данными.", "Успех", showOkOnly: true);
                successDialog.ShowDialog();

                this.Close();
            }
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }
    }
}