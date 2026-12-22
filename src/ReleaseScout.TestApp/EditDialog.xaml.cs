using System.Globalization;
using System.Windows;

namespace ReleaseScout.TestApp;

public partial class EditDialog
{
    private readonly Appointment original;

    public EditDialog(Appointment appointment)
    {
        InitializeComponent();
        original = Result = appointment;
        PersonText.Text = appointment.Person;
        DayBox.Text = appointment.DayText;
        MinutesBox.Text = appointment.Minutes.ToString(CultureInfo.InvariantCulture);
    }

    public Appointment Result { get; private set; }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (!DateOnly.TryParseExact(DayBox.Text, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            || !int.TryParse(MinutesBox.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
            || minutes is < 5 or > 480)
        {
            ErrorText.Text = "Bitte ein gültiges Datum und eine Dauer von 5 bis 480 Minuten eingeben.";
            return;
        }

        Result = original.ChangeTo(day, minutes);
        DialogResult = true;
    }
}
