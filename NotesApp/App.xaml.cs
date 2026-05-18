using NotesApp.Data;
using System.Configuration;
using System.Data;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace NotesApp
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            // УБИРАЕМ ЛАГИ КЛАВИАТУРЫ И ВВОДА
            RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
            AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

            base.OnStartup(e);
            Data.DatabaseHelper.InitializeDatabase();
        }
    }
}
