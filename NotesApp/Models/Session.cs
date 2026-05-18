using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace NotesApp.Models
{
    public static class Session
    {
        public static int CurrentUserId { get; set; }
        public static string CurrentUserName { get; set; } = string.Empty;

        // Добавляем память для ФИО
        public static string CurrentFullName { get; set; } = string.Empty;
    }
}