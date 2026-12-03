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
            // УБИРАЕМ ЛАГИ КЛАВИАТУРЫ И ВВОДА
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
            AppContext.SetSwitch("Switch.System.Windows.Input.Stylus.DisableStylusAndTouchSupport", true);

            base.OnStartup(e);

            // ВОССТАНАВЛИВАЕМ ТЕМУ ПРИ ЗАПУСКЕ
            if (System.IO.File.Exists("theme.config"))
            {
                string savedTheme = System.IO.File.ReadAllText("theme.config");

                var paletteHelper = new MaterialDesignThemes.Wpf.PaletteHelper();
                var theme = paletteHelper.GetTheme();

                theme.SetBaseTheme(savedTheme == "Dark" ? MaterialDesignThemes.Wpf.BaseTheme.Dark : MaterialDesignThemes.Wpf.BaseTheme.Light);
                paletteHelper.SetTheme(theme);
            }

            Data.DatabaseHelper.InitializeDatabase();
        }
    }
}
