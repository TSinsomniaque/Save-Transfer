using System.Windows;

namespace SaveTransfer
{
    public partial class App : Application
    {
        public App()
        {
            DispatcherUnhandledException += (_, e) =>
            {
                NeonDialog.Show(Current.MainWindow, "Oups", "Une erreur inattendue est arrivée :\n" + e.Exception.Message, "OK");
                e.Handled = true;
            };
        }
    }
}
