using NotesApp.Data;
using NotesApp.Models;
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
    public partial class LoginWindow : Window
    {
        public LoginWindow()
        {
            InitializeComponent();
        }

        private void BtnLogin_Click(object sender, RoutedEventArgs e)
        {
            string user = TxtUsername.Text;
            string pass = TxtPassword.Password;
            string hashedPass = DatabaseHelper.HashPassword(pass);

            using (var db = new AppDbContext())
            {
                // Ищем пользователя в PostgreSQL
                var dbUser = db.Users.FirstOrDefault(u => u.Username == user && u.PasswordHash == hashedPass);

                // Найди место, где мы проверяем dbUser:
                if (dbUser != null)
                {
                    Session.CurrentUserId = dbUser.Id;
                    Session.CurrentUserName = dbUser.Username;
                    Session.CurrentFullName = dbUser.FullName;
                    Session.CurrentPasswordHash = dbUser.PasswordHash; // <-- ЗАПОМИНАЕМ ХЭШ ПАРОЛЯ

                    MainWindow main = new MainWindow();
                    main.Show();
                    this.Close();
                }
                else
                {
                    System.Windows.MessageBox.Show("Неверный логин или пароль!");
                }
            }
        }
        private void BtnRegister_Click(object sender, RoutedEventArgs e)
        {
            this.Hide(); // Прячем окно входа
            var regWindow = new RegisterWindow();
            regWindow.ShowDialog();
            this.Show(); // Показываем окно входа снова, когда регистрация закрылась
        }

        private void BtnExit_Click(object sender, RoutedEventArgs e)
        {
            System.Windows.Application.Current.Shutdown();
        }

        private void Window_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Enter)
            {
                BtnLogin_Click(this, new RoutedEventArgs()); // Имитируем клик по войти
            }
        }
    }
}
