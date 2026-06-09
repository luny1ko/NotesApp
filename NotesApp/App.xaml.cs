using MaterialDesignThemes.Wpf;
using NotesApp.Data;
using System.Configuration;
using System.Data;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace NotesApp
{
    public partial class App : System.Windows.Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
            AppContext.SetSwitch("Switch.System.Windows.Input.Stylus.DisableStylusAndTouchSupport", true);
            base.OnStartup(e);

            // ЧИТАЕМ ТЕМУ
            if (System.IO.File.Exists("theme.config"))
            {
                string savedTheme = System.IO.File.ReadAllText("theme.config");
                var paletteHelper = new MaterialDesignThemes.Wpf.PaletteHelper();
                var theme = paletteHelper.GetTheme();
                theme.SetBaseTheme(savedTheme == "Dark" ? MaterialDesignThemes.Wpf.BaseTheme.Dark : MaterialDesignThemes.Wpf.BaseTheme.Light);
                paletteHelper.SetTheme(theme);
            }


            // ЧИТАЕМ ПУТЬ К БАЗЕ ИЗ КОНФИГА ПО АБСОЛЮТНОМУ ПУТИ
            string dbPathFile = System.IO.Path.Combine(System.AppDomain.CurrentDomain.BaseDirectory, "db_path.json");
            if (System.IO.File.Exists(dbPathFile))
            {
                NotesApp.Models.Session.CurrentDbPath = System.IO.File.ReadAllText(dbPathFile);
            }

            Data.DatabaseHelper.InitializeDatabase();
        }
    }
}
