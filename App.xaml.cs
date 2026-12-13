using System.Windows;

namespace FitnessClub
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            try
            {
                Database.EnsureDemoAccounts();
            }
            catch
            {
                // Initialization is retried after a successful connection from the main window.
            }
        }
    }
}
