using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;

namespace ReleaseScout.TestApp;

public partial class MainWindow
{
    private readonly ObservableCollection<Appointment> appointments =
    [
        new("Testperson Alpha", new(2030, 1, 7), 45),
        new("Testperson Beta", new(2030, 1, 8), 30),
        new("Testperson Gamma", new(2030, 1, 9), 60),
    ];

    public MainWindow()
    {
        InitializeComponent();
        var build = FileVersionInfo.GetVersionInfo(Environment.ProcessPath!).FileVersion;
        // Rekorderprofil und Testnachweis verlassen sich auf diesen Titel.
        Title = $"Scout Test-App {build} [TESTSYSTEM]";
        AppointmentList.ItemsSource = appointments;
        AppointmentList.SelectedIndex = 0;
    }

    private void OnEdit(object sender, RoutedEventArgs e)
    {
        var index = AppointmentList.SelectedIndex;
        if (index < 0)
        {
            StatusText.Text = "Bitte zuerst einen Termin auswählen.";
            return;
        }

        var dialog = new EditDialog(appointments[index]) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            appointments[index] = dialog.Result;
            AppointmentList.SelectedIndex = index;
            StatusText.Text = "Termin gespeichert.";
        }
    }
}
