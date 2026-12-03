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
            string fullName = TxtFullName.Text;
            string user = TxtNewUser.Text;
            string pass = TxtNewPass.Password;

            // 1. ЗАМЕНИЛИ АЛЕРТ: Проверка на пустые поля
            if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(pass) || string.IsNullOrWhiteSpace(fullName))
            {
                var errorDialog = new ConfirmDialog("Пожалуйста, заполните все поля для регистрации!", "Ошибка", showOkOnly: true);
                errorDialog.ShowDialog();
                return;
            }

            using (var db = new AppDbContext())
            {
                // 2. ЗАМЕНИЛИ АЛЕРТ: Проверка занятого логина (ТО, ЧТО НА СКРИНЕ!)
                if (db.Users.Any(u => u.Username == user))
                {
                    var existDialog = new ConfirmDialog("Этот логин уже занят! Пожалуйста, придумайте другой.", "Логин занят", showOkOnly: true);
                    existDialog.ShowDialog();
                    return;
                }

                var newUser = new NotesApp.Models.User
                {
                    FullName = fullName,
                    Username = user,
                    PasswordHash = DatabaseHelper.HashPassword(pass)
                };

                db.Users.Add(newUser);
                db.SaveChanges();

                // 3. Красивый алерт успешной регистрации (уже заменили ранее)
                var successDialog = new ConfirmDialog("Успешная регистрация! Теперь войдите со своими данными.", "Успех", showOkOnly: true);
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